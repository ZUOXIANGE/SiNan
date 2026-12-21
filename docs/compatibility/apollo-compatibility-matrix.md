# Apollo 兼容性矩阵

兼容基线：**Apollo v3.1.0**（tag `v3.1.0`，commit `5849bdc9edc45a1323eafba5ee022ffdb5f32d91`）；同时跟踪 v3.0.0。
客户端验证 SDK：官方 `Com.Ctrip.Framework.Apollo` **3.0.0**（`apolloconfig/apollo.net` tag `v3.0.0`）。
兼容等级：L1 协议/API、L2 核心功能、L3 行为。
状态：已实测 / 已调研（源码）/ 未验证 / 部分支持 / 不支持 / 计划（阶段）。

| 能力 | 接口/机制 | 等级 | 状态 | 证据/说明 |
| --- | --- | --- | --- | --- |
| Meta Server | `GET /services/config?appId=&ip=`（返回 `[{appName,instanceId,homepageUrl}]`） | L1 | 已调研；未实测（探针用 ConfigServer 直连） | `apollo-protocol.md`；Phase 4 实测 |
| 配置读取 | `GET /configs/{appId}/{cluster}/{namespace}`（`releaseKey`/`messages`/`label`/`ip`/`dataCenter`） | L1–L3 | **已实测**（200 全量、304 空体） | `verification/apollo-net-3.1.0-results.json` |
| 长轮询通知 | `GET /notifications/v2`（URL-encoded JSON `notifications`；60s 挂起；304/200） | L1–L3 | **已实测**（notificationId=ReleaseMessage.Id；`messages.details`） | 同上；`apollo-protocol.md` |
| 发布与 ReleaseMessage | `Release` + `ReleaseMessage`（消息键 `{appId}+{cluster}+{namespace}`） | L2 | **已实测**（探针以 SQL 模拟发布，客户端 35ms 内感知） | 同上 |
| 客户端本地缓存 | `{appId}+{cluster}+{namespace}.json` | L3 | **已实测**（文件存在且含配置键） | 同上 |
| 缺失 namespace 行为 | 404 → 客户端不重试、值为 null | L3 | **已实测** | 同上 |
| 灰度发布 | `GrayReleaseRule`（IP/label 命中，OR 关系；灰度优先于正式） | L2–L3 | 已调研；未实现/未验证 | `apollo-protocol.md`、`apollo-analysis.md`；Phase 4 |
| 回滚与 Release History | `ReleaseHistory`（Operation 0–7）、回滚 | L2 | 已调研；Phase 4 | `apollo-database.md` |
| 增量同步 | `configSyncType=IncrementalSync`（按 releaseKey 反查历史 Release；3.0 起历史 Release 会被物理删除） | L3 | 已调研；需实现或明确不支持 | `apollo-protocol.md`（风险 ④） |
| 公共 namespace / 关联继承 | 公共 AppId watchKey 变体 | L2 | 已调研；Phase 4 | `apollo-analysis.md` |
| 多环境 / 集群回退链 | cluster → dataCenter → default | L2 | 已调研；Phase 4 | `apollo-analysis.md` |
| AccessKey 签名 | `Authorization: Apollo {appId}:{HMAC-SHA1}` + `Timestamp`（使用未解码原始 query） | L1 | 已调研；Phase 4 验证 | `apollo-protocol.md`（风险 ⑤） |
| Admin Service API | Item/Namespace/Cluster/App/Release/ReleaseHistory | L1 | 已调研；Phase 4 | `apollo-protocol.md` |
| OpenAPI | `/openapi/v1/**`（3.x 采用 `unifiedPermissionValidator` + UserToken） | L1 | 已调研；Phase 4 | `apollo-protocol.md` |
| Portal API | 登录/会话/CSRF | — | **不兼容**（SiNan 自有控制台） | 设计文档要求统一管理入口 |
| 数据库结构 | ApolloConfigDB / ApolloPortalDB（MySQL） | — | 仅作语义参考；SiNan 用 PostgreSQL 自有模型 | `apollo-database.md` |

## 已知限制（必须写入产品文档）

1. 长轮询 200 响应必须包含非空 `messages.details`，否则 .NET 客户端会静默丢弃整批通知（配置更新延迟至 5 分钟）。
2. 200 响应 `Content-Type` 必须为 JSON；JSON 键名必须小驼峰。
3. 首次请求（无 `releaseKey`）返回 304 会导致客户端致命异常。
4. 启用密钥时签名必须基于未解码的原始 query string。

## 升级基线时的检查项

- 重新运行 `tests/verification/apollo-net-probe`（含 HTTP 报文抓取）。
- 复核 `apollo-protocol.md` 中的接口参数与长轮询语义是否变化。
- 更新本矩阵与 `docs/project/compatibility-matrix.md`。
