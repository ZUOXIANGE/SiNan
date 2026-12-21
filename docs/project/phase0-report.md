# Phase 0 调研报告（可评审）

日期：2026-12-21
范围：按设计文档「当前立即执行的任务」完成 Phase 0（技术调研与可行性验证），未进入大规模业务开发。

## 1. 结论摘要

1. **可行性结论：可行**。SiNan 可以基于 .NET 11 独立实现 Apollo 与 Nacos 的服务端协议兼容层：
   - 官方 Apollo .NET 客户端（3.0.0）在 .NET 11 上驱动真实 Apollo 3.1.0 通过全部探针（5 pass / 0 fail）。
   - RedNb.Nacos 2.3.0 在 .NET 11 上驱动真实 Nacos 3.3.1（默认鉴权）通过全部探针（15 pass / 0 fail）。
2. **基线已固定**：Apollo v3.1.0（commit `5849bdc9...`）、Nacos 3.3.1（commit `a82b95ac...`），含镜像 tag 与 digest。
3. **协议边界已明确**：Apollo 客户端必经接口 3 个（Meta/Config/长轮询），长轮询为 `GET /notifications/v2` + URL-encoded JSON；Nacos 客户端以 gRPC 为主（unary `/Request/request` + 双向流推送/ACK），HTTP Client API 仅覆盖配置查询与实例注册/注销/列表。
4. **架构方案已确定**：模块化单体 + 独立 Worker；协议适配器完全隔离；PostgreSQL + Redis + Outbox（ADR-0001~0003）。
5. **主要风险已登记**：304 新语义、读后写可见性、持久实例健康检查、多节点一致性、依赖 TFM（见 `docs/project/risks.md`）。

## 2. 交付物清单

| 类别 | 路径 | 说明 |
| --- | --- | --- |
| Apollo 调研 | `docs/research/apollo-analysis.md`、`apollo-protocol.md`、`apollo-database.md`、`apollo-sdk-behavior.md` | 架构/协议/数据库/SDK 行为 |
| Nacos 调研 | `docs/research/nacos-analysis.md`、`nacos-client-api.md`、`nacos-grpc-protocol.md`、`nacos-config.md`、`nacos-naming.md`、`nacos-authentication.md` | 架构/API 边界/gRPC/配置/命名/鉴权 |
| SDK 与兼容性 | `docs/research/rednb-nacos-analysis.md`、`rednb-nacos-compatibility.md`、`dotnet11-compatibility.md` | 源码分析 + 实测报告 |
| 架构与决策 | `docs/research/architecture-options.md`、`technical-decisions.md`、`docs/adr/0001~0010` | 方案对比、决策日志、ADR |
| 验证 | `docs/research/verification-summary.md`、`docs/research/verification/*.json`、`tests/verification/*` | 可复现工程与原始结果 |
| 矩阵 | `docs/compatibility/*.md`、`docs/project/compatibility-matrix.md` | Apollo/Nacos/依赖矩阵 |
| 项目管理 | `docs/project/{roadmap,development-status,technical-debt,known-issues,risks}.md` | 进度、债务、问题、风险 |
| 测试环境 | `deploy/compose/nacos-3.3.1.yml`、`deploy/compose/apollo-3.1.0.yml` + `apollo-sql/` | 固定版本的测试依赖 |

## 3. 关键协议结论

### 3.1 Apollo（基线 v3.1.0）

- 客户端必经（L1）：
  - `GET /services/config?appId=&ip=` → `[{appName,instanceId,homepageUrl}]`（空数组视为不可用）。
  - `GET /configs/{appId}/{cluster}/{namespace}`（`releaseKey`/`messages`/`label`/`ip`/`dataCenter`）→ 200 全量 / 304 空体 / 404 客户端不重试。
  - `GET /notifications/v2`（`notifications` 为 URL-encoded JSON 数组，无请求体）。
- 长轮询语义：默认挂起 60s（钳制 1–90s），无变更返回 304；有变更立即 200，仅含变更 namespace；`notificationId` = 该 namespace 全部 watch key（`{appId}+{cluster}+{ns}` 及 dataCenter/default/公共变体）最新 `ReleaseMessage.Id` 的最大值；客户端初始值 -1。
- 灰度：`GrayReleaseRule`，命中条件为 `ACTIVE` 且 `(appId && (ip∈list 或 "*")) || (appId && (label∈list 或 "*"))`（IP 与 label 为 OR）；灰度优先于正式；集群回退链 cluster → dataCenter → default。
- 实测证据（官方 .NET SDK）：抓取到完整报文序列（首次拉取 → 长轮询 → 变更后带 `releaseKey`+`messages` 重拉 → 再次长轮询 → 304），发布后 35ms 内客户端拿到新值；本地缓存文件 `{appId}+{cluster}+{namespace}.json` 存在。

### 3.2 Nacos（基线 3.3.1）

- 传输：`Request.request`（unary，承载全部业务请求）+ `BiRequestStream.requestBiStream`（连接建立/推送/ACK）；`metadata.type` = 简单类名；`body` 为 JSON 且 `Any.type_url` 为空。
- 配置：查询（`localMd5` 命中 → `errorCode=304`，3.3.0 起）、发布（含 `casMd5`）、删除、批量监听（md5 比对）→ `ConfigChangeNotifyRequest` 推送 → `PushAckRequest` → 客户端重拉。
- 命名：注册/注销（`InstanceRequest.type`）、查询、订阅（首次全量 `serviceInfo`）→ `NotifySubscriberRequest` 推送；HTTP 仅注册/注销/列表，**不支持订阅**。
- 鉴权：默认全开（SDK/gRPC、Admin、Console）；登录 `POST /nacos/v3/auth/user/login` 返回**扁平对象**；首次管理员 `POST /nacos/v3/auth/user/admin`；身份可从 HTTP query/header 或 gRPC `metadata.headers` 传递（`accessToken`/`Authorization`/`username`/`password`）。
- 实测证据（RedNb.Nacos）：配置监听推送 80–140ms、订阅推送 550–620ms、容器重启后配置监听 11.9s / 命名订阅 5ms 恢复；持久实例需独立服务且初始 `healthy=false`；HTTP 客户端不支持监听。

## 4. 兼容性结论（详见矩阵）

| 对象 | 已实测 | 已调研未实测 | 未验证 | 不支持 |
| --- | --- | --- | --- | --- |
| Apollo | 配置读取、长轮询、发布感知、本地缓存、缺失 namespace 行为 | Meta Server、灰度、回滚、Release History、Admin/OpenAPI、AccessKey 签名、增量同步、公共 namespace、多环境/集群回退 | 上述未实测项的端到端行为 | Portal API（SiNan 自有控制台） |
| Nacos | gRPC Config/Naming 核心流程、推送与 ACK、HTTP Client API、登录与首启管理员、默认鉴权、断线重连 | md5/304 直接验证、CAS、加密配置、tag/beta/gray、Fuzzy Watch、持久实例心跳、RBAC 细节 | 多节点一致性 | 1.x/2.x、Console API、AI Registry |

## 5. 架构与技术决策（摘要）

- 模块化单体 + 独立 Worker；兼容层与核心同进程（Phase 8 评估拆分）。
- Apollo 与 Nacos 适配器完全隔离，仅共享鉴权上下文/审计/可观测性/事件基础设施。
- PostgreSQL（配置/注册/身份/审计）+ Redis（临时实例状态、缓存、广播、锁）+ Outbox 事件；明确「发布 → 可见」一致性语义。
- 默认开启鉴权 + 首次管理员初始化 + RBAC（namespace/group 级）。
- 通知机制严格遵循各自官方协议（Apollo HTTP 长轮询；Nacos gRPC 推送 + ACK）。
- MCP 独立模块，首版只读工具。

## 6. 已知限制（必须写入产品文档）

1. 不支持 Nacos 1.x/2.x、不实现 Console API、不实现 AI Registry。
2. Nacos 3.3.0 起的 304 语义需要兼容策略；心跳参数名 `heartBeat` 与部分 SDK 的 `beat` 不一致。
3. 配置发布后存在可见性窗口（实测 120–140ms）。
4. 持久实例需要主动健康检查，初始 `healthy=false`。
5. Apollo 官方仅支持 MySQL，SiNan 使用 PostgreSQL，需要迁移工具。
6. Apollo 长轮询响应必须包含非空 `messages.details`，否则 .NET 客户端会静默丢弃通知。

## 7. 验收结果

| 验收项（设计文档 Phase 0） | 结果 |
| --- | --- |
| 1. 检查当前仓库状态 | 完成（空仓库，已 `git init`，仅含设计文档） |
| 2. 明确 Apollo 兼容基线 | 完成（v3.1.0，固定 tag/commit/镜像 digest） |
| 3. 研究 Apollo 官方实现 | 完成（架构/协议/数据库/SDK 四份文档） |
| 4. 研究 Nacos 3.3.1 官方 API | 完成（六份文档） |
| 5. 研究 RedNb.Nacos 实际能力 | 完成（源码分析 + 能力缺口 + 实测清单） |
| 6. 使用真实 Nacos 3.3.1 验证 RedNb.Nacos | 完成（15 pass / 0 fail） |
| 7. 验证 RedNb.Nacos 在 .NET 11 的构建与运行 | 完成（0 警告，运行正常） |
| 8. 形成 Apollo 与 Nacos 兼容性矩阵 | 完成（`docs/compatibility/`） |
| 9. 形成系统架构方案 | 完成（`architecture-options.md` + ADR） |
| 10. 输出技术风险和 ADR | 完成（`risks.md` + ADR-0001~0010） |
| 额外：Apollo 官方 SDK 真实集成测试 | 完成（5 pass / 0 fail，含 HTTP 报文抓取） |
| 额外：第三方依赖兼容性矩阵 | 完成（`dependency-compatibility-matrix.md`） |

## 8. 后续任务

1. 评审本报告与 ADR；确认后进入 Phase 1（见 `docs/project/implementation-plan.md`）。
2. Phase 1 需逐包验证依赖 TFM，并建立 Solution/项目结构与 CI。
3. Phase 4 补齐 Apollo Admin/Portal 测试环境与 OpenAPI 兼容验证。
4. Phase 6 补测 Nacos 未验证项（CAS/加密/灰度/Fuzzy Watch/持久实例心跳）。
5. Phase 8 多节点一致性与故障恢复测试。
