# 技术债

Phase 1 结束时登记的技术债（后续阶段逐步清偿）。

| # | 债务 | 影响 | 计划 |
| --- | --- | --- | --- |
| 1 | Apollo 探针通过 MySQL 直接播种/发布配置，未使用 Admin/OpenAPI | Phase 4 需要管理面兼容时，测试夹具需扩展 | Phase 4 增加 Portal/Admin 容器与 OpenAPI 测试 |
| 2 | Apollo 测试环境缺少 Admin Service 与 Portal | 管理面兼容无法端到端验证 | Phase 4 补齐 |
| 3 | Nacos 探针未覆盖 CAS、加密配置、tag/beta/gray、Fuzzy Watch、持久实例心跳 | 兼容性矩阵中这些项为「未验证」 | **部分清偿**：Phase 6 已实现并实测 gRPC 核心流程与 HTTP Client API；CAS、加密、tag/beta、Fuzzy Watch 仍为未实现（矩阵已标注），后续阶段按需补齐 |
| 4 | 两个探针均为单节点验证 | 多节点一致性未验证 | Phase 8 多节点测试 |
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
| 17 | 跨节点配置通知（Redis 事件订阅）尚无自动化多节点测试 | 跨节点链路未被回归覆盖 | Phase 8 多节点测试 |
| 18 | 配置灰度尚未建模（Apollo gray rule、Nacos tag/beta） | 兼容矩阵中灰度仍为未实现 | Apollo 灰度已在 Phase 4 完成；Nacos tag/beta 仍未实现（见债务 27） |
| 19 | 配置订阅为连接绑定的内存状态，不落库 | 节点重启后订阅需由客户端重建 | Phase 6 维持连接绑定；服务端侧重连自动重订阅（redo）未实现（见债务 28） |
| 27 | Nacos tag/beta/gray、CAS（`casMd5`）、加密配置（`encryptedDataKey`）未实现 | 使用这些能力的客户端无法完整接入 | 后续阶段按需补齐；发布与读取语义需先在领域层建模 |
| 28 | Nacos 监听/订阅未实现服务端侧 redo（重连后自动恢复） | 客户端重连后需自行重新监听/订阅 | 后续阶段实现；需结合连接事件与订阅快照 |
| 29 | Nacos 适配器缺少 Fuzzy Watch（`ConfigFuzzyWatch*` / `NamingFuzzyWatch*`） | 依赖模糊监听的客户端不可用 | 后续阶段评估；需先补齐分批同步语义调研 |
| 20 | Apollo 增量同步未实现 | 客户端每次拉取全量 | 后续阶段评估（需保留历史发布） |
| 21 | Apollo AccessKey 签名未实现 | 启用访问密钥的应用无法接入 | 需引入可解密存储的密钥管理后实现 |
| 22 | Apollo Admin 兼容为子集且鉴权模型不同 | 部分运维工具需改造 | 后续阶段按需补齐（appnamespaces、instances、server config、itemset、lock 等） |
| 23 | 灰度分支复用作用域草稿条目 | 无法在分支上独立编辑条目 | 后续阶段评估分支独立条目集 |
| 24 | 临时实例状态依赖 Redis，Redis 故障会丢失实例 | 服务发现可能短时缺实例 | 客户端重注册 + 监控告警；Phase 8 评估降级策略 |
| 25 | 持久实例健康检查为 TCP 探测 | 不支持 HTTP/gRPC 级别健康语义 | 后续阶段支持自定义健康检查器 |
| 26 | 注册中心多节点一致性尚无自动化测试 | 跨节点订阅与状态同步未被回归覆盖 | Phase 8 多节点测试 |
