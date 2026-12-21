# Nacos 3.3.1 API 边界：Client / Admin / Console / AI

研究基线：`alibaba/nacos` tag **3.3.1**，commit `a82b95acd29f0a69c6701b4c7d9e68d423c58458`。
「实测」条目来自真实 `nacos/nacos-server:v3.3.1` 运行结果。

## 1. 四类 API 的边界（必须区分）

| 类别 | 用途 | 是否客户端 SDK 协议 | 基路径 | 依据 |
| --- | --- | --- | --- | --- |
| **Client API** | SDK 读写配置、注册发现、订阅、鉴权 | **是**（兼容核心） | gRPC：`Request.request` / `BiRequestStream.requestBiStream`；HTTP：`/v3/client/**`、`/v3/auth/**` | `api/src/main/proto/nacos_grpc_service.proto`；`config/.../constant/Constants.java:156`；`naming/.../misc/UtilsAndCommons.java:98,100` |
| **Admin API** | 运维/管理（配置、命名、核心、命名空间、插件） | 否（SiNan 用统一管理 API 覆盖） | `/v3/admin/cs/**`、`/v3/admin/ns/**`、`/v3/admin/core/**` | `config/.../constant/Constants.java:120-156`；`naming/.../UtilsAndCommons.java:59`；`core/.../utils/Commons.java:40` |
| **Console API** | 控制台 UI 专用 | 否（**不得**当作客户端协议） | `/v3/console/**` | `console/src/main/java/.../controller/v3/*.java` |
| **AI Registry API** | MCP/A2A/Prompt/Skill/AgentSpec 等 | 否（首版不实现） | `/v3/client/ai/**`、`/v3/console/ai/**` | `auth/src/test/.../AiHttpResourceParserTest.java:425,490,506`；`test/openapi-test/.../ModuleAuthorizationITCase.java:254-278` |

设计文档明确要求「Console API 与 Client API 必须区分」「AI API 不得与 Config/Naming 核心兼容混为一谈」，本文件即范围决策依据。

## 2. Client API：HTTP 端点清单（3.3.1 实际存在）

所有路径均带 context path `/nacos`（实测）。

| 方法 | 路径 | 参数 | 响应 | 依据/实测 |
| --- | --- | --- | --- | --- |
| GET | `/nacos/v3/client/cs/config` | `dataId`、`groupName`、`namespaceId`（`group` 不是合法参数） | `{"code":0,"data":{...}}`；资源不存在返回 `{"code":20004,"data":null,"message":"resource not found"}`（HTTP 200） | `config/.../controller/v3/ConfigOpenApiController.java:70,81-84`；实测 |
| POST | `/nacos/v3/client/ns/instance` | 实例表单；`heartBeat=true` 表示心跳 | `Result<String>`；心跳时实例不存在返回错误码 `21003`（提示重新注册） | `naming/.../controllers/v3/InstanceOpenApiController.java:94` |
| DELETE | `/nacos/v3/client/ns/instance` | 实例表单 | `Result<String>`（不存在也返回成功） | 同上 :121 |
| GET | `/nacos/v3/client/ns/instance/list` | 服务/分组/集群等 | `Result<List<Instance>>`（不含 `enabled=false` 实例） | 同上 :154 |
| POST | `/nacos/v3/auth/user/login` | form `username`、`password` | 扁平对象 `{accessToken, tokenTtl, globalAdmin, username}` | 实测；`client-basic/.../HttpLoginProcessorTest.java:84` |
| POST | `/nacos/v3/auth/user/admin` | form `password`（可选） | `{"code":0,"data":{"username","password"},"message":"success"}`；已有管理员返回 409 | 实测；`UserControllerV3.java:124` |
| GET | `/nacos/serverList` | — | 地址服务器模式下的服务列表 | `address/src/test/.../ServerListControllerTest.java:91` |

明确**不存在**的客户端能力（3.3.1）：

- 客户端 HTTP **不能发布/删除配置**（`ConfigOpenApiController` 只有 `@GetMapping`）。
- 客户端 HTTP **不能订阅服务**（`InstanceOpenApiController` 类注释明确要求用 gRPC 订阅）。
- 客户端 HTTP **不能监听配置变更**（实测 RedNb HTTP 客户端抛 `NotSupportedException`）。

## 3. Client API：gRPC 表面

业务请求全部走 unary `Request.request`；双向流 `BiRequestStream.requestBiStream` 承载连接建立、服务端推送与 ACK。
完整 type 清单与字段见 `nacos-grpc-protocol.md` 第 4 节。

## 4. 客户端建连与服务发现（服务端视角）

1. server 列表来源：静态配置 / 地址服务器（`GET /nacos/serverList`）/ 控制台下发。
2. gRPC 端口 = 主端口 + 1000（默认 8848 → 9848）。实测：RedNb `GrpcPortOffset=1000`。
3. 连接建立：双向流上发 `ConnectionSetupRequest`（`clientVersion`、`tenant`、`labels`、`abilityTable`），服务端回 `SetupAckResponse`。
4. 保活/健康：`HealthCheckRequest`、`ServerCheckRequest`、`ClientDetectionRequest`、`ConnectResetRequest`。
5. 服务端必须提供：连接管理、订阅上下文、推送与 ACK 处理、连接断开后的清理（临时实例注销、监听上下文释放）。

## 5. Admin API（运维面，非客户端协议）

| 域 | 基路径 | 控制器 |
| --- | --- | --- |
| 配置 | `/v3/admin/cs/config`、`/history`、`/listener`、`/metrics`、`/ops`、`/capacity` | `config/.../controller/v3/ConfigControllerV3.java` 等 |
| 命名 | `/v3/admin/ns/service`、`/instance`、`/cluster`、`/health`、`/ops`、`/client` | `naming/.../controllers/v3/*.java` |
| 核心 | `/v3/admin/core/state`、`/ops`、`/cluster`、`/namespace`、`/plugin` | `core/.../controller/v3/*.java`（基路径常量 `core/.../utils/Commons.java:40`） |
| 鉴权 | `/v3/auth/user`、`/role`、`/permission`、`/visibility` | `plugin-default-impl/.../controller/v3/*` |

Admin API 鉴权由 `nacos.core.auth.admin.enabled` 控制（默认 true）。

## 6. Console API（控制台专用）

| 路径 | 控制器 |
| --- | --- |
| `/v3/console/health/{liveness,readiness}` | `ConsoleHealthController.java:40`（**注意在 console 端口 8080**） |
| `/v3/console/server` | `ConsoleServerStateController.java:43` |
| `/v3/console/core/namespace` | `ConsoleNamespaceController.java:53` |
| `/v3/console/core/cluster` | `ConsoleClusterController.java:44` |
| `/v3/console/plugin` | `ConsolePluginController.java:54` |
| `/v3/console/cs/config` | `ConsoleConfigController.java:81` |
| `/v3/console/cs/history` | `ConsoleHistoryController.java:53` |
| `/v3/console/ns/service` | `ConsoleServiceController.java:73` |
| `/v3/console/ns/instance` | `ConsoleInstanceController.java:55` |

Console API 鉴权由 `nacos.core.auth.console.enabled` 控制（默认 true）。

## 7. AI Registry（首版范围决策）

- 存在 `/v3/client/ai/**`（skills、agents、agentspecs、prompt、mcp、resources、resources-extra）与 `/v3/console/ai/**` 两套接口。
- 依据：`auth/src/test/.../AiHttpResourceParserTest.java:425,490,506`；`test/openapi-test/.../ModuleAuthorizationITCase.java:254-278`。
- **决策**：SiNan 首版（Phase 1–8）**不实现** AI Registry；仅在架构上预留 `SiNan.Mcp`/AI 模块边界，并在兼容性矩阵中标注「不支持」。

## 8. SiNan 兼容范围结论

| 能力 | 兼容等级 | 说明 |
| --- | --- | --- |
| gRPC Config（查询/发布/删除/监听/推送/ACK） | L1–L3 目标 | 核心，必须实现 |
| gRPC Naming（注册/注销/查询/订阅/推送/ACK） | L1–L3 目标 | 核心，必须实现 |
| HTTP Client API（配置查询、实例注册/注销/列表、登录、首启管理员） | L1–L2 目标 | 必须实现 |
| Admin API | L1（协议存在）| 用 SiNan 统一管理 API 覆盖，路径可对齐但不承诺逐字段一致 |
| Console API | 不兼容 | SiNan 自有控制台；仅保留健康检查端点 |
| AI Registry | 不支持 | 首版不实现 |

## 9. 未解决问题 / 待验证项

- `/v3/admin/core` 基路径常量值需在实现管理端时再核对（当前确认常量位置与拼接方式）。
- Client API 是否存在其他 3.3.1 新增端点（如 metrics/诊断）需在实现前用 `test/openapi-test` 用例清单复核。
- 地址服务器模式（`/nacos/serverList`）是否仍被官方客户端使用，需在 SDK 侧确认。
