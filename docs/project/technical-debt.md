# 技术债

Phase 1 结束时登记的技术债（后续阶段逐步清偿）。

| # | 债务 | 影响 | 计划 |
| --- | --- | --- | --- |
| 1 | Apollo 探针通过 MySQL 直接播种/发布配置，未使用 Admin/OpenAPI | Phase 4 需要管理面兼容时，测试夹具需扩展 | Phase 4 增加 Portal/Admin 容器与 OpenAPI 测试 |
| 2 | Apollo 测试环境缺少 Admin Service 与 Portal | 管理面兼容无法端到端验证 | Phase 4 补齐 |
| 3 | Nacos 探针未覆盖 CAS、加密配置、tag/beta/gray、Fuzzy Watch、持久实例心跳 | 兼容性矩阵中这些项为「未验证」 | **部分清偿**：Phase 6 已实现并实测 gRPC 核心流程与 HTTP Client API；CAS、加密、tag/beta、Fuzzy Watch 仍为未实现（矩阵已标注），后续阶段按需补齐 |
| 4 | 两个探针均为单节点验证 | 多节点一致性未验证 | **已清偿**：`CrossNodeNotificationTests`、`CrossNodeNacosPushTests`、`MultiNodeRecoveryTests` 覆盖双节点容器测试 |
| 5 | Phase 1 依赖未验证 | 可能在 Phase 1 暴露 TFM 问题 | **已清偿**：全部依赖已实测，见 `docs/compatibility/dependency-compatibility-matrix.md` |
| 6 | 探针使用临时目录与固定端口映射 | 复现性依赖本机环境 | Phase 1 迁移到 Testcontainers 或固定脚本 |
| 7 | 部分文档源码引用未逐条记录行号 | 评审时可能需要复核 | Phase 4/6 实现前补齐精确引用 |
| 8 | 持久实例健康检查机制未确定 | 影响 Registry 领域设计 | Phase 5 决策并写入 ADR |
| 9 | Outbox 调度器每秒轮询数据库（空轮询） | 无谓的数据库压力与日志噪音 | Phase 3 引入通知驱动（Redis 或 PostgreSQL NOTIFY）或自适应轮询间隔 |
| 10 | Redis 连接在 DI 中同步阻塞创建（`GetAwaiter().GetResult()`） | 启动期潜在阻塞 | Phase 5 改为异步预热与失败降级 |
| 11 | `SiNan.slnx` 需手工维护（当前 SDK 的 `dotnet sln add` 行为不稳定） | 新增项目时需手工编辑 | 每次新增项目后用 `dotnet sln list` 校验 |
| 12 | 可观测性缺少统一看板与告警规则 | 运维可见性不足 | Phase 8 结合 OpenObserve 补充 |
| 13 | 未提供 Prometheus 抓取端点（设计文档要求） | 与设计文档描述不一致 | 已在 ADR-0012 记录为有意偏离（指标改走 OTLP 进入 OpenObserve） |
| 14 | 权限评估每次请求访问数据库 | 高并发下有额外开销 | Phase 3+ 引入按用户/角色的权限缓存与失效（用户角色变更、授权变更时失效） |
| 15 | 令牌无法主动撤销 | 只能等待过期或禁用用户 | 后续阶段评估令牌黑名单或短令牌 + 刷新令牌 |
| 16 | 审计写入与业务操作非同一事务 | 审计失败时业务仍成功（审计过滤器保证不阻断业务） | Phase 3 评估将关键操作审计并入业务事务 |
| 17 | 跨节点配置通知（Redis 事件订阅）尚无自动化多节点测试 | 跨节点链路未被回归覆盖 | **已清偿**：`CrossNodeNotificationTests` |
| 18 | 配置灰度尚未建模（Apollo gray rule、Nacos tag/beta） | 兼容矩阵中灰度仍为未实现 | Apollo 灰度已在 Phase 4 完成；Nacos tag/beta 仍未实现（见债务 27） |
| 19 | 配置订阅为连接绑定的内存状态，不落库 | 节点重启后订阅需由客户端重建 | Phase 6 维持连接绑定；服务端侧重连自动重订阅（redo）未实现（见债务 28） |
| 27 | Nacos tag/beta/gray、CAS（`casMd5`）、加密配置（`encryptedDataKey`）未实现 | 使用这些能力的客户端无法完整接入 | 后续阶段按需补齐；发布与读取语义需先在领域层建模 |
| 28 | Nacos 监听/订阅未实现服务端侧 redo（重连后自动恢复） | 客户端重连后需自行重新监听/订阅 | **已清偿**：`IFullResyncSignal` + `NacosFullResyncHostedService` 在通道重连后向活跃监听/订阅重放当前状态（R6） |
| 29 | Nacos 适配器缺少 Fuzzy Watch（`ConfigFuzzyWatch*` / `NamingFuzzyWatch*`） | 依赖模糊监听的客户端不可用 | 后续阶段评估；需先补齐分批同步语义调研 |
| 30 | 总览的实例计数按服务逐个读取 | 服务数量很大时总览刷新开销明显（存储为 scoped，不可并发） | **已清偿**：`IServiceStore.CountPersistentInstancesAsync` 与 `IEphemeralInstanceStore.CountAsync` 提供聚合计数 |
| 31 | Portal 缺少审批流 | 设计文档 8.4 的审批没有后端模型 | **已清偿**：治理域审批模型、审批端点与门户审批页（`ApprovalFlowTests`） |
| 32 | Portal 缺少订阅关系视图 | 设计文档 8.3 的订阅关系无对外 API | **已清偿**：`GET /api/v1/registry/subscriptions`、MCP `get_service_subscriptions` 与可观测性页「订阅关系（本节点）」视图 |
| 33 | Portal 首屏主包约 1.1 MB（gzip 约 357 KB） | 首次加载偏慢 | **部分清偿**：ECharts（约 186 KB gzip）改为首屏后懒加载；Ant Design 主包仍需按功能继续瘦身 |
| 34 | 端到端测试未纳入 CI | 门户回归依赖人工执行 | **已清偿**：`.github/workflows/ci.yml` 的 `portal` 作业启动真实主机并运行 Playwright 冒烟 |
| 35 | Kubernetes 运行时验证缺失 | 部署、扩缩容、节点故障恢复未被回归覆盖 | **已清偿**：在本地 kind 双节点集群完成部署、扩容、节点排空与故障恢复验证；HPA 仍待 metrics-server 可用的环境 |
| 36 | 外部配置数据导入未实现 | 现有 Apollo / Nacos 配置需要逐个通过 API 迁移 | **已清偿**：`tools/SiNan.Migration`（`sinan-migrate`）+ `docs/migration/configuration-migration.md` 映射文档（R8） |
| 37 | 镜像未推送到镜像仓库 | 部署依赖手工构建 | **已清偿**：`.github/workflows/images.yml` 构建并推送 GHCR 镜像，输出 digest 供固定引用 |
| 38 | 订阅关系无对外 API | `get_service_subscriptions` 只能返回不支持 | **已清偿**：`ISubscriptionSnapshotProvider` + `GET /api/v1/registry/subscriptions` + MCP `get_service_subscriptions` |
| 39 | AI 助手未实现工具调用循环 | 智能体只能通过 MCP Server 调用工具 | 后续阶段评估在助手端点内接入 MCP 客户端 |
| 40 | 审批仅支持单人批准 | 多级审批与并行审批未建模 | **已清偿**：`RequiredApprovals`（1–5）与 `ApprovalDecisions`，多人顺序审批，最后一人通过后执行；并行审批仍需扩展 |
| 41 | `SiNanMetrics` 中定义的计数器无人调用 | 指标视图只有运行时与 ASP.NET Core 指标，看不到配置发布、实例心跳、订阅数等业务指标 | **已清偿**：业务操作上递增计数器（见 `SiNanMetrics` 调用点） |
| 20 | Apollo 增量同步未实现 | 客户端每次拉取全量 | 后续阶段评估（需保留历史发布） |
| 21 | Apollo AccessKey 签名未实现 | 启用访问密钥的应用无法接入 | 需引入可解密存储的密钥管理后实现 |
| 22 | Apollo Admin 兼容为子集且鉴权模型不同 | 部分运维工具需改造 | 后续阶段按需补齐（appnamespaces、instances、server config、itemset、lock 等） |
| 23 | 灰度分支复用作用域草稿条目 | 无法在分支上独立编辑条目 | 后续阶段评估分支独立条目集 |
| 24 | 临时实例状态依赖 Redis，Redis 故障会丢失实例 | 服务发现可能短时缺实例 | **已清偿**：PostgreSQL 定时快照 + `ResilientEphemeralInstanceStore` 降级与恢复回放（R5），见 `EphemeralInstancePersistenceTests` |
| 25 | 持久实例健康检查为 TCP 探测 | 不支持 HTTP/gRPC 级别健康语义 | 后续阶段支持自定义健康检查器 |
| 26 | 注册中心多节点一致性尚无自动化测试 | 跨节点订阅与状态同步未被回归覆盖 | **已清偿**：`CrossNodeNacosPushTests`、`MultiNodeRecoveryTests`（节点恢复、客户端重连、长期状态一致性） |
