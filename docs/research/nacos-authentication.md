# Nacos 3.3.1 鉴权（Authentication / Authorization）

研究基线：`alibaba/nacos` tag **3.3.1**，commit `a82b95acd29f0a69c6701b4c7d9e68d423c58458`。
「实测」条目来自真实 `nacos/nacos-server:v3.3.1`（默认配置、standalone）运行结果。

## 1. 默认鉴权行为（3.3.x）

| 配置项 | 默认值 | 作用 | 依据 |
| --- | --- | --- | --- |
| `nacos.core.auth.enabled` | `true` | SDK 与 gRPC 请求鉴权（3.3 起默认开启） | `bootstrap/src/main/resources/application.properties:403`；`distribution/conf/application.properties:403` |
| `nacos.core.auth.admin.enabled` | `true` | `/v3/admin/**` HTTP 鉴权 | `distribution/conf/application.properties:405-406` |
| `nacos.core.auth.console.enabled` | `true` | `/v3/console/**` HTTP 鉴权 | `distribution/conf/application.properties:407-408` |
| `nacos.plugin.auth.type` | `nacos` | 鉴权插件类型（nacos/ldap/oidc/自定义） | `distribution/conf/application.properties:395` |
| `nacos.core.auth.server.identity.key/value` | 空 | 服务端间身份白名单 | `distribution/conf/application.properties:371-372` |
| `nacos.plugin.auth.nacos.token.secret.key` | 空 | JWT 密钥（Base64，解码后需 ≥32 字节） | `distribution/conf/application.properties:388` |
| `nacos.plugin.auth.nacos.token.expire.seconds` | `18000` | token 有效期（5 小时） | `distribution/conf/application.properties`（token expire 段） |
| `nacos.plugin.auth.nacos.caching.enabled` | `true` | 鉴权信息缓存（更新可能有 15s 延迟） | 同上 |
| `nacos.plugin.visibility.nacos.enabled` | `true` | 可见性插件（复用 nacos 用户体系） | `distribution/conf/application.properties`（visibility 段） |

容器镜像要求（`nacos/nacos-server:v3.3.1` 的 `bin/docker-startup.sh`）：
必须提供 `NACOS_AUTH_TOKEN`（Base64）、`NACOS_AUTH_IDENTITY_KEY`、`NACOS_AUTH_IDENTITY_VALUE`，否则启动脚本 `exit 255`；
镜像内 `conf/application.properties` 将其映射为
`nacos.plugin.auth.nacos.token.secret.key=${NACOS_AUTH_TOKEN:}` 与
`nacos.core.auth.server.identity.key/value=${NACOS_AUTH_IDENTITY_KEY:}/${NACOS_AUTH_IDENTITY_VALUE:}`。

## 2. 用户与首次管理员

- schema **不预置用户/角色**：`plugin-default-impl/nacos-datasource-plugin-postgresql/src/main/resources/META-INF/pg-schema.sql:239`
  注释说明「No seed rows: MySQL schema also leaves `roles` empty so the console can run first-time admin setup」。
- 首次管理员创建：`POST /nacos/v3/auth/user/admin`（form 参数 `password` 可选，为空则服务端随机生成）。
  - 仅当不存在全局管理员时可用；已存在则返回 `409 CONFLICT`。
  - 用户名固定为默认用户（`nacos`），并自动绑定管理员角色。
  - 依据：`plugin-default-impl/nacos-default-auth-plugin/src/main/java/com/alibaba/nacos/plugin/auth/impl/controller/v3/UserControllerV3.java:124`（`createAdminUser`）；远程实现 `.../users/NacosUserServiceRemoteImpl.java:132,151`。
  - 实测：`POST /nacos/v3/auth/user/admin`（`password=nacos`）→ HTTP 200 `{"code":0,"data":{"password":"nacos","username":"nacos"},"message":"success"}`。
- 用户管理接口基路径 `AuthConstants.USER_PATH`（`/v3/auth/user`），参考 `test/openapi-test/src/test/java/com/alibaba/nacos/test/openapi/auth/AuthITCase.java:86`。

## 3. 登录与 token

| 项 | 内容 | 依据/实测 |
| --- | --- | --- |
| 登录接口 | `POST /nacos/v3/auth/user/login`（form：`username`、`password`） | `client-basic/src/test/java/com/alibaba/nacos/client/auth/impl/process/HttpLoginProcessorTest.java:84`；实测 |
| 成功响应 | 扁平对象 `{"globalAdmin":true,"tokenTtl":18000,"accessToken":"<jwt>","username":"nacos"}`（**不是** `{"code","data"}` 包装） | 实测 |
| 失败响应 | HTTP 403 + 纯文本 `User not found! Please check user exist or password is right!` | 实测 |
| token 有效期 | `tokenTtl`（默认 18000s） | 配置项 + 实测 |
| token 刷新 | 客户端在过期前刷新（RedNb 提前 2 分钟） | `rednb-nacos-analysis.md` |

## 4. 客户端如何携带身份

| 通道 | 方式 | 依据 |
| --- | --- | --- |
| HTTP | query 参数 `accessToken` 或请求头 `Authorization: Bearer <token>` | `plugin-default-impl/nacos-default-auth-plugin/src/main/java/com/alibaba/nacos/plugin/auth/impl/AbstractNacosAuthPluginService.java`（`resolveToken`）；`api/src/main/java/com/alibaba/nacos/api/common/Constants.java:92` |
| gRPC | `Payload.metadata.headers` 中的 `accessToken`（或 `Authorization`） | `auth/src/main/java/com/alibaba/nacos/auth/context/GrpcIdentityContextBuilder.java`；实测 RedNb 行为 |
| 身份参数白名单 | `Authorization`、`accessToken`、`username`、`password` | `AbstractNacosAuthPluginService.java:64-66`（`IDENTITY_NAMES`） |
| 远端 IP | `X-Real-IP` 头 | `GrpcIdentityContextBuilder.getRemoteIp` |

服务端校验流程（默认插件）：

1. `validateIdentity(identityContext, resource)`：优先取 token（`Authorization: Bearer` > `accessToken`），否则用 `username`/`password` 认证。
2. 认证失败 → `AuthResult.failureResult(401, msg)`；仅当资源带 `TAG_ALLOW_ANONYMOUS` 且插件开启匿名时才降级为匿名用户（当前仅 AI 相关资源）。
3. `validateAuthority(identityContext, permission)`：基于角色与资源权限判定，失败 → `403`。

依据：`plugin-default-impl/nacos-default-auth-plugin/src/main/java/com/alibaba/nacos/plugin/auth/impl/AbstractNacosAuthPluginService.java`。

## 5. 鉴权失败的可观察行为

| 场景 | 观察到的响应 | 依据 |
| --- | --- | --- |
| 未认证的客户端配置读取（HTTP） | HTTP 403，body `{"code":10001,"message":"access denied","data":"Code: 401, Message: User not found! ..."}` | 实测 |
| 错误口令登录 | HTTP 403 + 纯文本 | 实测 |
| 客户端 SDK（gRPC）未带凭证 | 连接或首个请求失败，异常含 `Code: 401, Message: User not found!...` | 实测（RedNb） |
| 权限不足 | HTTP 403 / gRPC 对应错误码 | `AbstractNacosAuthPluginService.validateAuthority` |

## 6. 服务端间身份（server identity）

- `nacos.core.auth.server.identity.key/value` 用于识别「来自其他 Nacos 节点」的请求（白名单）。
- 依据：`distribution/conf/application.properties:371-372`；`auth/src/main/java/com/alibaba/nacos/auth/serveridentity/`。
- SiNan 多节点内部通信需自研等价机制（建议 mTLS 或内部签名 + 白名单），并在文档中说明与 Nacos 的差异。

## 7. 权限模型

- 主体：用户（`Users`）、角色（`Role`）、权限（`Permission`，含 `PermissionType` + `TargetId`）、绑定（`UserRoles`/`RolePermission`/`ConsumerRole`）。
- 全局管理员：登录响应字段 `globalAdmin`；`hasGlobalAdminRole()` 用于判定是否允许创建首个管理员。
- 资源粒度：namespace / group / 具体资源（由 `Resource` 与 `Permission` 决定），并区分 action（READ/WRITE）。
- 依据：`plugin-default-impl/nacos-default-auth-plugin/**`；`AbstractNacosAuthPluginService.validateAuthority`。

## 8. SiNan 设计要求与风险

1. 必须默认开启鉴权（与 3.3 一致），并提供「首次管理员初始化」流程（等价于 `POST /v3/auth/user/admin`）。
2. 登录响应必须是扁平对象（`accessToken`/`tokenTtl`/`globalAdmin`/`username`），否则 SDK 解析失败。
3. 必须同时支持 HTTP（query/header）与 gRPC（payload metadata headers）两种身份传递。
4. 鉴权失败的 HTTP 状态码与错误体需与实测一致（403 + `code:10001` + 内嵌 401 文案），否则 SDK 错误处理与日志会偏差。
5. 权限模型需支持 namespace/group 级资源授权，并区分 READ/WRITE。
6. 匿名访问仅限显式标记的资源（AI 相关），默认关闭。

## 9. 未解决问题 / 待验证项

- 权限资源命名规则（`TargetId` 的具体格式）需在实现 RBAC 前确认。
- 鉴权缓存（15s 延迟）对「即时撤权」的影响需在安全设计中说明。
- OIDC/LDAP 插件首版不支持，需在兼容性矩阵标注。
