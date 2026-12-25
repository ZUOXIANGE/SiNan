# 已知问题与限制

## 协议兼容（必须在产品文档中声明）

| # | 问题 | 影响 | 状态 |
| --- | --- | --- | --- |
| 1 | Nacos 3.3.0 起 `ConfigQueryResponse` 支持 304（md5 未变） | 旧 SDK 可能不识别 | Phase 6 决策：SiNan 不返回 304，配置不存在返回 `errorCode=300`（已实测 RedNb 2.3.0 正常处理） |
| 2 | Nacos 心跳参数名 `heartBeat`（服务端）与部分 SDK 的 `beat` 不一致 | HTTP 心跳可能失效 | Phase 6 已实现 `heartBeat` 并实测（实例不存在返回 `21003`） |
| 3 | Nacos HTTP 不支持配置监听与服务订阅（与官方一致） | 仅 gRPC 可用 | 已在矩阵标注 |
| 4 | Nacos 临时服务拒绝持久实例注册 | 需服务级 ephemeral 约束 | 已实测；Phase 5 实现 |
| 5 | Nacos 持久实例初始 `healthy=false`，需主动健康检查 | 需实现健康检查 | Phase 5 |
| 6 | 配置发布后读后写存在可见性窗口（实测 120–140ms） | 客户端可能读到旧值或空值 | 需定义一致性语义（Phase 3） |
| 7 | Apollo 长轮询 200 响应必须含非空 `messages.details`，否则 .NET 客户端静默丢弃通知（延迟至 5 分钟） | 兼容层必须精确实现 | 已在 ADR-0009 记录 |
| 8 | Apollo 首次请求（无 releaseKey）返回 304 会导致客户端致命异常 | 兼容层必须避免 | Phase 4 |
| 9 | Apollo AccessKey 签名必须使用未解码原始 query string | 签名校验失败 | Phase 4 |
| 10 | Apollo 增量同步依赖历史 Release，而 3.0 起历史 Release 会被物理删除 | 增量同步可能不可用 | Phase 4 决策 |
| 11 | Apollo 官方仅支持 MySQL，SiNan 使用 PostgreSQL | 数据模型不等价，需要迁移工具 | **已解决**：`tools/SiNan.Migration` + `docs/migration/configuration-migration.md` |
| 12 | 不实现 Nacos 1.x/2.x、不实现 Console API、不实现 AI Registry | 部分客户端或工具不可用 | 设计文档要求，已在矩阵标注 |

## 环境相关

| # | 问题 | 说明 |
| --- | --- | --- |
| E1 | 宿主机 `localhost` 可能先解析到 `::1`，而容器端口仅 IPv4 可达 | 客户端与探针应使用可达地址（如 `127.0.0.1`）；部分 SDK 的 HTTP 传输 `ConnectTimeout=Infinite`，会一直挂到超时 |
| E2 | Docker 宿主机端口 9848 曾出现残留占用 | 测试环境改用 18848/19848/18080 映射 |
| E3 | PostgreSQL 18+ 官方镜像要求数据卷挂载在 `/var/lib/postgresql` | 挂载 `/var/lib/postgresql/data` 会导致容器启动失败；`docker-compose.yml` 已按新约定配置 |
| E4 | OpenObserve 只提供 OTLP HTTP 端点（无 OTLP gRPC） | Collector 与 SDK 必须使用 OTLP/HTTP，并显式指定信号路径（`/v1/logs`、`/v1/traces`、`/v1/metrics`） |
| E5 | OpenTelemetry .NET 的 OTLP 导出器默认使用 gRPC，且不保证自动补信号路径 | 代码中显式设置 `OtlpExportProtocol.HttpProtobuf` 与完整信号 URL，否则数据会静默丢失 |

## 可观测性

| # | 问题 | 说明 |
| --- | --- | --- |
| O1 | 未提供 Prometheus 抓取端点（设计文档要求） | 有意偏离：指标通过 OTLP 进入 OpenObserve（ADR-0012） |
| O2 | 开发环境凭据为明文 | `docker-compose.yml` 与 Collector 配置中的 OpenObserve 账号仅用于本地开发，禁止用于生产 |
| O3 | 部分 instrumentation 仍为预发布版本 | `OpenTelemetry.Instrumentation.Process` 只有 RC（`1.22.0-rc.1`）；EF Core 与 gRPC Client instrumentation 为 beta；版本已固定，升级时需复核（ADR-0022） |
| O4 | EF Core 与 Npgsql 同时产生数据库 span | 每个数据库命令会有两个 span（EF Core 携带 SQL，Npgsql 提供协议级信息）；若 span 量成为问题可只保留 EF Core |
| O5 | SqlClient instrumentation 无数据 | 平台使用 Npgsql；注册它只是为将来引入 SqlClient 存储预留 |

## 身份与治理

| # | 问题 | 说明 |
| --- | --- | --- |
| A1 | 开发环境 JWT 签名密钥写在 `appsettings.Development.json` | 仅用于本地开发；生产必须通过配置或密钥管理注入 |
| A2 | 令牌在过期前无法主动撤销 | 权限与资源授权每次请求实时评估，用户禁用立即生效；如需强制登出需引入令牌黑名单（后续阶段） |
| A3 | 每次请求查询权限 | Phase 2 未做缓存；高并发场景需在后续阶段加入缓存与失效策略 |

## 配置领域

| # | 问题 | 说明 |
| --- | --- | --- |
| C1 | 灰度发布未实现 | Apollo gray rule 与 Nacos tag/beta 留到 Phase 4/6；当前 `GrantAction` 与权限模型已为其预留动作 |
| C2 | 订阅不持久化 | 订阅与长轮询/推送连接绑定；节点通道重连后由 `IFullResyncSignal` 全量重放当前状态（R6），节点重启后客户端重连重建 |
| C3 | 跨节点通知依赖 Redis 事件通道 | 单节点可用进程内通知；跨节点链路已由 `CrossNodeNotificationTests` 与 `CrossNodeNacosPushTests` 验证 |

## Apollo 兼容

| # | 问题 | 说明 |
| --- | --- | --- |
| P1 | 环境路由与 Apollo 不同 | Apollo 每环境独立 Config Service；SiNan 用 `/apollo/{env}` 前缀，根路径使用默认环境 |
| P2 | notificationId 语义不同 | 使用作用域发布版本号而非全局 `ReleaseMessage.Id` |
| P3 | 增量同步未实现 | 始终返回全量配置；官方客户端会自动回退全量 |
| P4 | AccessKey 签名未实现 | 未启用访问密钥的应用完全兼容 |
| P5 | Admin API 为子集且鉴权不同 | 使用统一身份或显式静态管理令牌，并强制 `config:*` 权限 |
| P6 | 灰度分支共享草稿条目 | 分支发布使用作用域当前草稿，未实现分支独立条目 |

## Nacos 兼容

| # | 问题 | 说明 |
| --- | --- | --- |
| N1 | 连接按客户端回传的 `connectionId` 关联 | 客户端不回传该 header 时退化为按 HTTP/2 传输 ID 建键，跨传输推送依赖「同主体回退投递」（ADR-0017） |
| N2 | 同主体回退投递可能造成多余推送 | 同一账号下的其他连接也会收到该推送；客户端按类型分派，未命中本地缓存即忽略 |
| N3 | 监听与订阅为连接绑定的内存状态 | 节点重启后由客户端重连重建；通道重连后的全量重同步已实现（`NacosFullResyncHostedService`） |
| N4 | Fuzzy Watch、Admin API、Console API、AI Registry 未实现 | 首版范围外，已在兼容性矩阵标注 |
| N5 | CAS（`casMd5`）、加密配置（`encryptedDataKey`）未实现 | 请求字段已解析但未生效；发布始终按最后写入者生效 |
| N6 | tag / beta / gray 配置未实现 | 灰度仅覆盖 Apollo；Nacos 客户端使用 tag 时将读取不到对应配置 |
| N7 | 服务端推送无重试/重传 | 推送失败仅记录日志；依赖客户端重连后重新监听/订阅 |

## Web Portal

| # | 问题 | 说明 |
| --- | --- | --- |
| W1 | 门户审批流已接入 | 后端支持 1–5 人顺序审批（`RequiredApprovals` / `ApprovalDecisions`），门户有审批页；并行审批未建模 |
| W2 | 订阅关系视图仅显示本节点 | 可观测性页展示 `GET /api/v1/registry/subscriptions` 的实时快照（连接、配置监听、服务订阅、注册实例）；订阅与连接绑定，多节点需分别查看 |
| W3 | 可观测性页面不查询时序指标 | 只展示节点自身能廉价给出的事实与 OpenObserve 深链；QPS / 延迟 / 错误率需在 OpenObserve 中查看（ADR-0012、ADR-0018） |
| W4 | 配置对比仅支持发布内容行级 diff | 不支持跨作用域对比，也不做语义级比较 |
| W5 | 前端权限隐藏不是安全边界 | 页面与按钮按权限隐藏，服务端仍实时强制；撤销立即生效 |
| W6 | 端到端浏览器来源 | 本机默认 `channel: 'chrome'`；CI 设置 `PLAYWRIGHT_CHANNEL=chromium` 并由 Playwright 安装浏览器 |

## Cloud Native

| # | 问题 | 说明 |
| --- | --- | --- |
| K1 | HPA 自动扩缩未验证 | kind 集群无法拉取 metrics-server 镜像；手动扩缩容、节点排空与故障恢复均已在双节点集群验证 |
| K2 | 数据库迁移是前向的 | 回滚应用镜像不会回滚表结构；升级前必须备份（运维指南第 5 节） |
| K3 | Chart 不内置有状态组件 | 需要外部 PostgreSQL 与 Redis；SiNan 自身不在本地磁盘保存状态 |
| K4 | 外部配置数据导入已实现 | `sinan-migrate` 支持 Apollo MySQL 与 Nacos 导出只读导入，带 `--dry-run` 与 JSON 报告 |
| K5 | 镜像推送流水线已接入 | `.github/workflows/images.yml` 推送 GHCR 镜像并输出固定 digest；生产应按 digest 部署 |

## MCP 与 AI

| # | 问题 | 说明 |
| --- | --- | --- |
| M1 | `get_service_subscriptions` 返回本节点订阅快照 | 通过 `ISubscriptionSnapshotProvider` 读取连接绑定订阅；多节点部署时只覆盖当前节点 |
| M2 | 写工具必须人工审批 | 写工具只创建审批请求，自动化场景无法无人值守（有意取舍，见 ADR-0020） |
| M3 | AI 助手默认没有模型 | 未配置 `Assistant:Endpoint`/`ApiKey` 时只返回确定性分析；模型不可达时自动降级 |
| M4 | 仅提供 Streamable HTTP 传输 | 不提供 stdio 传输；智能体需通过 HTTP 接入 `/mcp` |
| M5 | 助手端点不做工具循环 | 智能体调用工具必须走 MCP Server，避免自引用与不可控写路径 |

## 注册中心

| # | 问题 | 说明 |
| --- | --- | --- |
| R1 | 临时实例依赖 Redis TTL | 心跳刷新过期时间；Redis 故障时由 PostgreSQL 定时快照降级并在恢复后回放（R5），极端情况下仍可能丢失最近一个快照周期内的变更 |
| R2 | 内存状态存储仅限开发与测试 | 生产必须启用 Redis（`Infrastructure:Redis:Enabled=true`） |
| R3 | 持久实例健康检查为 TCP 探测 | 注册后初始 `healthy=false`，需探测通过；不支持应用层健康语义 |
| R4 | 订阅为连接绑定的内存状态 | 节点重启后由客户端重连重建；通道重连后全量重同步（R6） |
| R5 | 跨节点同步自动化多节点测试 | **已验证**：`CrossNodeNotificationTests`、`CrossNodeNacosPushTests`、`MultiNodeRecoveryTests` |

## 未验证项（不得宣称兼容）

- Nacos：CAS、加密配置、tag/beta/gray、Fuzzy Watch、Admin/Console/AI Registry。
- Apollo：Admin/OpenAPI 全集、AccessKey 签名、增量同步。
