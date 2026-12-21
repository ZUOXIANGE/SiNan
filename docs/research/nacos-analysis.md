# Nacos 3.3.1 整体分析（架构、版本差异、对 SiNan 的启示）

研究基线：`alibaba/nacos` tag **3.3.1**，commit `a82b95acd29f0a69c6701b4c7d9e68d423c58458`。
「实测」条目来自真实 `nacos/nacos-server:v3.3.1`（standalone、默认鉴权）运行结果。

## 1. 模块结构与职责

| 模块 | 职责（与 SiNan 的关系） |
| --- | --- |
| `server` / `bootstrap` | 启动装配、端口（主端口 8848、console 8080）、配置加载 |
| `core` | 连接管理（`ConnectionManager`）、远程请求分发、鉴权入口、命名空间、集群、插件 |
| `api` | 协议定义：proto（`nacos_grpc_service.proto`）、Request/Response 基类、Config/Naming RPC 类型、`Instance`/`ServiceInfo` |
| `common` | `PayloadRegistry`、gRPC 客户端（`GrpcUtils`/`RpcClient`）、序列化 |
| `config` | 配置读写、缓存（`ConfigCacheService`）、监听上下文、dump、v3 控制器 |
| `naming` | 服务/实例模型、Distro（临时实例一致性）、持久一致性、订阅与推送、v3 控制器 |
| `auth` | 鉴权框架、身份上下文（HTTP/gRPC）、资源解析器 |
| `plugin` / `plugin-default-impl` | 鉴权（nacos/ldap/oidc）、数据源（MySQL/PostgreSQL/Derby/H2）、可见性、控制 |
| `console` / `console-ui` / `console-ui-next` | 控制台 API 与前端（**非客户端协议**） |
| `client` / `client-basic` | 官方 Java 客户端（SiNan 不依赖，但可作为协议参考） |
| `ai` / `ai-registry-adaptor` | AI Registry（MCP/A2A/Prompt/Skill/AgentSpec），首版不实现 |
| `lock` | 分布式锁（RedNb 有对应能力，SiNan 首版不实现） |
| `maintainer-client` | 运维 SDK（管理端能力） |
| `persistence` / `consistency` | 持久层抽象与一致性协议（Raft/Distro） |
| `address` | 地址服务器（`GET /nacos/serverList`） |
| `istio` / `k8s-sync` / `dns` / `cmdb` | 生态同步适配，非首版范围 |
| `prometheus` / `logger-adapter-impl` | 指标与日志适配 |

## 2. 3.x 相对 2.x 的关键变化（对客户端协议的影响）

| 变化 | 影响 | 依据/实测 |
| --- | --- | --- |
| **默认开启鉴权**（SDK/gRPC、Admin、Console 全开） | 客户端必须携带身份；未认证请求被拒 | `distribution/conf/application.properties:403-408`；实测未认证读取返回 403 + `code:10001` |
| **schema 不预置用户** | 必须走「首次管理员创建」流程 | `pg-schema.sql:239`；实测 `POST /v3/auth/user/admin` |
| **API 路径统一到 `/v3`** | 客户端/管理/控制台路径分离（`/v3/client`、`/v3/admin`、`/v3/console`） | 见 `nacos-client-api.md` |
| **端口拆分** | 主端口（8848）+ console 端口（8080）；gRPC = 主端口 + 1000 | 实测；`bootstrap/.../application.properties` |
| **Client HTTP API 收缩** | 配置仅 GET；命名仅注册/注销/列表；订阅与监听只能走 gRPC | `ConfigOpenApiController.java:81`；`InstanceOpenApiController.java` 类注释；实测 |
| **`ConfigQueryResponse` 新增 304**（3.3.0） | md5 未变时返回 `CONFIG_NOT_MODIFIED`，旧 SDK 可能不识别 | `ConfigQueryResponse.java`；`ConfigQueryRequestHandler.java:121-125` |
| **命名参数名变化** | 配置 HTTP 用 `groupName`（不是 `group`）；实例心跳用 `heartBeat`（不是 `beat`） | 实测；`InstanceOpenApiController.java:94` |
| **服务级 ephemeral 约束** | 临时服务拒绝持久实例注册 | 实测错误：`errCode: 400 ... is ephemeral service, can't register persistent instance` |
| **统一权限校验器**（`unifiedPermissionValidator`） | 管理端权限模型变化（Apollo 侧同理，见 `apollo-protocol.md`） | — |
| **Fuzzy Watch（3.0+）** | 新增 `ConfigFuzzyWatch*` / `NamingFuzzyWatch*` 协议面 | `api/.../config/remote/request/ConfigFuzzyWatch*.java` |

说明：本次调研**不实现** Nacos 1.x/2.x 兼容层（设计文档明确要求），因此旧路径（`/v1`、`/v2`）不在兼容范围内。

## 3. 部署形态、存储与一致性

- standalone：默认内嵌 Derby（`distribution/conf/application.properties` 注释说明默认内嵌引擎为 Derby，H2 为可选）。
- cluster：需要外部数据库（MySQL / PostgreSQL 插件），并启用集群一致性。
- 数据源插件：`nacos-datasource-plugin-postgresql` 存在（`plugin-default-impl/nacos-datasource-plugin-postgresql`），说明 Nacos 支持 PostgreSQL。
- 一致性：
  - 配置：DB + 本地缓存 + dump + 事件通知；多节点靠 DB 与事件传播。
  - 命名临时实例：Distro（AP，最终一致），连接断开即清理。
  - 命名持久实例：持久层一致性。
- 对 SiNan 的启示：
  - SiNan 选 PostgreSQL + Redis 是可行的（与 Nacos 的 PostgreSQL 插件方向一致）。
  - 临时实例状态必须走「内存/Redis + 定时持久化 + 过期清理」，不能每次心跳写 DB。
  - 配置变更传播需要「版本号 + 事件（Outbox）+ 多节点缓存失效」，避免长期不一致。

## 4. AI Registry 范围与首版取舍

- 存在 `/v3/client/ai/**` 与 `/v3/console/ai/**`（skills、agents、agentspecs、prompt、mcp、resources 等）。
- RedNb.Nacos 也实现了 AI Registry（`IAiService` 等），但**不得**作为 SiNan 服务端依赖。
- **决策**：首版（Phase 1–8）不实现 AI Registry；架构上预留 `SiNan.Mcp` 与 AI 模块边界，兼容性矩阵标注「不支持」。

## 5. SiNan 必须自研的部分（不得依赖 RedNb.Nacos）

1. gRPC 服务端（`Request.request` / `BiRequestStream.requestBiStream`）与 `metadata.type` 分派。
2. 配置：存储、版本、缓存、监听上下文、推送与 ACK、md5/304 语义。
3. 命名：实例状态（临时/持久）、订阅、推送、健康检查、Distro 等价的多节点传播。
4. 鉴权：默认开启、首次管理员、token、RBAC（namespace/group 级）。
5. HTTP Client API（`/v3/client/**`）与登录/首启管理员端点。
6. 多节点一致性与故障恢复。

RedNb.Nacos 仅用于**测试与兼容性验证**（见 `rednb-nacos-compatibility.md`）。

## 6. 关键风险（来自源码与实测）

1. 3.3.0 起的 `304` 语义可能与旧 SDK 不兼容 → 需要兼容策略与版本探测。
2. 心跳参数名（`heartBeat` vs `beat`）存在 SDK 侧不一致 → 必须明确兼容策略。
3. 读后写可见性窗口（实测约 120–140ms）→ 必须定义一致性模型。
4. 持久实例健康检查机制必须明确（实测注册后 `healthy=false`）。
5. Fuzzy Watch 协议面较大（分批同步、初始通知），首版建议标记部分支持。
6. 服务级 ephemeral 约束、enabled/healthy/权重语义必须与 `Instance` 字段一一对应。

## 7. 未解决问题 / 待验证项

- 多节点（cluster）模式下配置与实例传播的实测数据需在 Phase 8 多节点测试中补齐。
- 持久实例健康检查的具体探测机制需在实现前确认。
- 3.3.1 相对 3.2.4 的行为差异（RedNb 面向 3.2.4）需在兼容性矩阵中持续跟踪。
