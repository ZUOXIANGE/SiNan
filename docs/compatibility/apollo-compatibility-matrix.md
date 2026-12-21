# Apollo 兼容性矩阵

兼容基线：**Apollo v3.1.0**（tag `v3.1.0`，commit `5849bdc9edc45a1323eafba5ee022ffdb5f32d91`）；同时跟踪 v3.0.0。
客户端验证 SDK：官方 `Com.Ctrip.Framework.Apollo` **3.0.0**（`apolloconfig/apollo.net` tag `v3.0.0`）。
兼容等级：L1 协议/API、L2 核心功能、L3 行为。
状态：已实测（真实 SDK 或真实 HTTP）/ 部分支持 / 未实现 / 不支持。

## 1. 客户端协议（Phase 4 已实现并实测）

| 能力 | 接口/机制 | 等级 | 状态 | 证据 |
| --- | --- | --- | --- | --- |
| Meta Server | `GET /services/config?appId=&ip=` → `[{appName,instanceId,homepageUrl}]`（非空） | L1 | **已实测**（官方 SDK 通过 MetaServer 发现并成功加载配置） | `ApolloSdkTests` |
| 配置读取 | `GET /configs/{appId}/{cluster}/{namespace}`（`releaseKey`/`messages`/`label`/`ip`/`dataCenter`） | L1–L3 | **已实测**（200 全量、`releaseKey` 命中 304、未知 namespace 404） | `ApolloProtocolTests` |
| 长轮询通知 v2 | `GET /notifications/v2`（URL-encoded JSON `notifications`；先注册后检查；超时 304；有变更立即 200） | L1–L3 | **已实测**（参数缺失/非法 JSON 400；`messages.details` 非空；发布后推送新 id） | `ApolloProtocolTests`、`ApolloSdkTests` |
| 长轮询通知 v1（deprecated） | `GET /notifications`（单 namespace、30s、单个对象响应） | L1 | 已实现（未单独实测） | `ApolloEndpoints` |
| 发布与通知 | 发布写版本 + 发布 + 历史 + Outbox 事件，并通知订阅者 | L2 | **已实测**（官方 SDK 在发布后收到新值） | `ApolloSdkTests` |
| 集群回退链 | 指定 cluster → dataCenter → `default` | L2 | **已实测** | `ApolloProtocolTests` |
| 公共 namespace | 命名空间不属于本应用时解析公共 namespace（公共 appId 的 watch key 变体） | L2 | **已实测** | `ApolloProtocolTests` |
| 灰度发布 | 分支 + 规则（appId 匹配且 IP 或 label 命中，OR 关系），灰度优先于正式，放弃灰度后回落正式 | L2–L3 | **已实测**（协议测试 + 官方 SDK 按 label 取灰度值） | `ApolloProtocolTests`、`ApolloSdkTests` |
| 回滚与历史 | 回滚生成指向历史版本的新发布，历史记录 `Rollback` | L2 | **已实测**（官方 SDK 收到回滚后的值） | `ApolloSdkTests` |
| 缺失 namespace | 404（客户端不重试） | L3 | **已实测** | `ApolloProtocolTests` |

## 2. 管理面

| 能力 | 状态 | 说明 |
| --- | --- | --- |
| Admin Service 子集 | **部分支持** | 已实现 apps、namespaces、items（列表/创建/更新/删除）、releases（发布含灰度分支、latest、all、histories）、`PUT /releases/{id}/rollback`、branches（创建/列表/规则查询与更新/放弃） |
| Admin 鉴权 | **差异** | Apollo 使用 `admin-service.access.tokens`；SiNan 使用统一身份（Bearer）或显式配置的静态管理令牌，并强制 `config:*` 权限与资源授权 |
| OpenAPI（`/openapi/v1/**`） | 未实现 | 后续阶段评估 |
| Portal API | 不支持 | SiNan 使用自有统一管理控制台 |
| AccessKey 签名（`Authorization: Apollo {appId}:{sig}`） | 未实现 | 未启用密钥的应用完全兼容；启用密钥的应用需等待后续阶段 |
| 增量同步（`configSyncType=IncrementalSync`） | 不支持 | 始终返回全量；官方客户端会按 `configSyncType` 自动回退全量 |
| 数据库结构 | 不等价 | SiNan 使用自有 PostgreSQL 模型（`config` schema），不复制 Apollo MySQL 表结构 |

## 3. 与 Apollo 的有意差异（必须写入产品文档）

1. **环境路由**：Apollo 每个环境部署独立的 Config Service；SiNan 单主机承载多环境，客户端通过 `/apollo/{env}` 前缀寻址（Meta 返回的 `homepageUrl` 已包含该前缀），根路径端点使用默认环境。
2. **notificationId**：Apollo 使用全局 `ReleaseMessage.Id`；SiNan 使用作用域的发布版本号（单调递增），同一命名空间的比较语义一致。
3. **灰度分支条目**：灰度分支复用作用域当前草稿条目，未实现分支独立条目集。
4. **增量同步未实现**：始终全量返回。
5. **AccessKey 签名未实现**：仅未启用密钥的场景兼容。
6. **Admin API 为子集**且鉴权模型不同（见上表）。

## 4. 客户端行为约束（实现必须保持）

1. 长轮询 200 响应必须包含非空 `messages.details`，否则 .NET 客户端会静默丢弃整批通知。
2. 200 响应 `Content-Type` 必须为 JSON，键名小驼峰。
3. 首次请求（无 `releaseKey`）不得返回 304。
4. 响应 `namespaceName` 必须回写客户端传入的原始大小写。

## 5. 升级基线时的检查项

- 运行 `dotnet test`（含 `ApolloProtocolTests` 与 `ApolloSdkTests`，需要 `SINAN_TEST_DATABASE`）。
- 重新运行 `tests/verification/apollo-net-probe`（对真实 Apollo 3.x 抓取报文）。
- 复核 `docs/research/apollo-protocol.md` 的接口参数与长轮询语义是否变化。
- 更新本矩阵与 `docs/project/compatibility-matrix.md`。
