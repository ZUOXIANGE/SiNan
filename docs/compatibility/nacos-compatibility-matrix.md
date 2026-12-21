# Nacos 兼容性矩阵

兼容基线：**Nacos 3.3.1**（镜像 `nacos/nacos-server:v3.3.1`，digest `sha256:f37c5f42...1cd8`，tag `3.3.1`，commit `a82b95acd29f0a69c6701b4c7d9e68d423c58458`）。
客户端验证 SDK：**RedNb.Nacos 2.3.0**（tag `v2.3.0`）。
兼容等级：L1 协议/API、L2 核心功能、L3 行为。

| 能力 | 接口/机制 | 等级 | 状态 | 证据/说明 |
| --- | --- | --- | --- | --- |
| gRPC 传输 | unary `/Request/request` + bidi `BiRequestStream.requestBiStream`；`metadata.type` 分派；`Any.type_url` 为空；body 为 JSON | L1 | **已实测**（SDK 连接与全部核心流程） | `nacos-grpc-protocol.md`；`verification/rednb-nacos-3.3.1-results.json` |
| 连接建立 | `ConnectionSetupRequest`（clientVersion/tenant/labels/abilityTable）→ `SetupAckResponse` | L1 | 已调研 + 间接实测（连接成功） | `nacos-grpc-protocol.md` |
| 配置查询 | `ConfigQueryRequest`（含 `localMd5`/`tag`）→ `ConfigQueryResponse` | L1–L2 | **已实测** | 同上 |
| 配置 md5 / 304 | `localMd5` 命中 → `errorCode=304`（3.3.0 起） | L2 | 已调研；未直接实测 | `nacos-config.md` |
| 配置发布/删除 | `ConfigPublishRequest`（`casMd5`/`additionMap`）/ `ConfigRemoveRequest` | L2 | **已实测**（发布、删除） | 实测结果 |
| 配置监听与推送 | `ConfigBatchListenRequest` → `ConfigChangeNotifyRequest` → `PushAckRequest` | L1–L3 | **已实测**（推送 80–140ms；删除推送 content=null） | 实测结果 |
| 读后写一致性 | 发布后可见性窗口 | L3 | **已实测**（约 120–140ms 收敛） | 实测结果；SiNan 需定义语义 |
| 命名注册/注销 | `InstanceRequest`（`registerInstance`/`deregisterInstance`） | L1–L2 | **已实测**（临时实例） | 实测结果 |
| 命名查询 | `ServiceQueryRequest` → `QueryServiceResponse{serviceInfo}` | L2 | **已实测** | 实测结果 |
| 命名订阅与推送 | `SubscribeServiceRequest` → `NotifySubscriberRequest` + ACK | L1–L3 | **已实测**（推送 550–620ms；含 added/removed） | 实测结果 |
| 服务级 ephemeral 约束 | 临时服务拒绝持久实例 | L3 | **已实测**（`errCode: 400`） | 实测结果 |
| 持久实例 | `PersistentInstanceRequest`；健康检查 | L2 | **部分实测**（需独立服务；初始 `healthy=false`；健康检查未验证） | 实测结果 |
| 断线重连/订阅恢复 | 连接断开 → 重连 → 重新监听/订阅 | L3 | **已实测**（配置监听 11.9s、命名订阅 5ms 恢复） | 实测结果 |
| HTTP Client API（配置） | `GET /nacos/v3/client/cs/config`（`dataId`/`groupName`/`namespaceId`） | L1 | **已实测**（缺失资源返回 `code:20004`） | `nacos-client-api.md`；实测 |
| HTTP Client API（实例） | `POST/DELETE /nacos/v3/client/ns/instance`、`GET .../list` | L1 | 已调研（注册/注销/列表；**不支持订阅**） | `nacos-client-api.md` |
| HTTP 心跳 | `POST /nacos/v3/client/ns/instance?heartBeat=true`（实例不存在返回 `21003`） | L2 | 已调研；**存在 SDK 参数差异（`beat` vs `heartBeat`）** | `nacos-naming.md`；`rednb-nacos-analysis.md` |
| 登录与 token | `POST /nacos/v3/auth/user/login`（扁平响应） | L1 | **已实测** | `nacos-authentication.md`；实测 |
| 首次管理员 | `POST /nacos/v3/auth/user/admin`（仅当无全局管理员） | L1 | **已实测** | 同上 |
| 鉴权默认开启 | SDK/gRPC、Admin、Console 全开 | L1 | **已实测**（未认证 403 + `code:10001`） | 同上 |
| gRPC 身份传递 | payload `metadata.headers`（`accessToken`/`Authorization`/`username`/`password`） | L1 | **已实测** | 同上 |
| RBAC / 资源权限 | 用户/角色/权限（namespace/group 级） | L2 | 已调研；Phase 2/6 | `nacos-authentication.md` |
| Fuzzy Watch | `ConfigFuzzyWatch*` / `NamingFuzzyWatch*` | L2 | 未验证；首版标记部分支持 | `nacos-grpc-protocol.md` |
| Admin API | `/v3/admin/**` | — | 非客户端协议；SiNan 自有管理面（路径可对齐） | `nacos-client-api.md` |
| Console API | `/v3/console/**` | — | **不兼容**（仅保留健康检查端点） | 同上 |
| AI Registry | `/v3/client/ai/**`、`/v3/console/ai/**` | — | **不支持**（首版） | 同上 |
| Nacos 1.x / 2.x | 旧 HTTP OpenAPI、旧协议分支 | — | **不支持**（设计文档要求） | ADR-0004 |
| 多节点一致性 | Distro / 配置传播 | L3 | 未验证；Phase 8 | `nacos-analysis.md` |

## SiNan 实现状态（Phase 6）

上表描述「SiNan 与 Nacos 3.3.1 的行为一致性」；下表描述「SiNan 是否已实现该能力」。验证方式：`tests/SiNan.IntegrationTests/Nacos/`（协议级 + HTTP + 真实 RedNb.Nacos 2.3.0）。

| 能力 | 状态 | 证据 |
| --- | --- | --- |
| gRPC unary `Request/request` 分派 | **已实现 + 已实测** | `NacosProtocolTests`、`NacosSdkTests` |
| gRPC 双向流 `requestBiStream`（SetupAck、ACK、推送） | **已实现 + 已实测** | 同上 |
| 连接关联（`ServerCheck` 分配 ID，客户端回传） | **已实现 + 已实测** | ADR-0017 §2 |
| 鉴权（`accessToken` / `Authorization: Bearer`，未认证拒绝） | **已实现 + 已实测** | `NacosSdkTests.Unauthenticated_clients_are_rejected` |
| 配置查询 / 发布 / 删除 | **已实现 + 已实测** | `NacosSdkTests`、`NacosHttpTests` |
| 配置批量监听 + 服务端推送（`ConfigChangeNotifyRequest`） | **已实现 + 已实测** | `NacosProtocolTests`、`NacosSdkTests` |
| 实例注册 / 注销 / 批量 / 持久实例 | **已实现 + 已实测** | `NacosSdkTests`、`NacosHttpTests` |
| 服务查询 / 服务列表 | **已实现 + 已实测** | `NacosSdkTests` |
| 服务订阅 + 服务端推送（`NotifySubscriberRequest`） | **已实现 + 已实测** | `NacosSdkTests` |
| `ServerCheck` / `HealthCheck` | **已实现 + 已实测** | SDK 建连与保活 |
| 连接断开清理临时实例 | **已实现** | `NacosBiStreamService` 清理逻辑 |
| HTTP Client API（配置、实例、心跳、列表） | **已实现 + 已实测** | `NacosHttpTests` |
| 登录与首次管理员（`/v3/auth/user/login`、`/v3/auth/user/admin`） | **已实现 + 已实测** | `NacosHttpTests` |
| Fuzzy Watch（`ConfigFuzzyWatch*` / `NamingFuzzyWatch*`） | **未实现** | 首版范围外 |
| Nacos Admin API（`/v3/admin/**`） | **未实现** | 使用 SiNan 自有管理面 |
| Console API（`/v3/console/**`） | **不兼容**（仅健康检查） | 设计文档要求 |
| AI Registry | **未实现** | 首版范围外 |
| CAS（`casMd5`）、加密配置（`encryptedDataKey`） | **未实现** | 请求字段已解析但未生效 |
| tag / beta / gray 配置 | **未实现** | Phase 3/4 灰度仅覆盖 Apollo |
| 多节点一致性（Distro / 配置传播） | **未实现** | Phase 8 |

## 已知限制与差异（必须写入产品文档）

1. 3.3.0 起 `ConfigQueryResponse` 支持 304，旧 SDK 可能不识别 → 需要兼容策略。
2. 心跳参数名 `heartBeat`（服务端）与部分 SDK 的 `beat` 不一致。
3. HTTP 不支持配置监听与服务订阅（与 Nacos 一致）。
4. 持久实例需主动健康检查，初始 `healthy=false`。
5. 读后写存在可见性窗口。

## 升级基线时的检查项

- 重跑 `tests/verification/rednb-nacos-probe`（含容器重启重连）。
- 复核 `nacos-grpc-protocol.md` 的 type 清单与字段。
- 更新本矩阵与 `docs/project/compatibility-matrix.md`。
