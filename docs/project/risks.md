# 风险清单（Phase 0）

| # | 风险 | 类别 | 影响 | 概率 | 缓解措施 | 责任阶段 |
| --- | --- | --- | --- | --- | --- | --- |
| R1 | 第三方依赖缺少 net11 资产或存在隐藏不兼容 | 技术 | 构建失败或运行时异常 | 中 | CPM + 逐包实测 + 依赖矩阵（ADR-0007） | Phase 1 |
| R2 | Nacos 3.3.1 协议细节（304、Fuzzy Watch、推送重试）实现偏差导致 SDK 行为异常 | 协议 | 客户端无法接入或数据不一致 | 中 | 以官方源码 + 真实 SDK 探针为准；Phase 6 集成测试 | Phase 6 |
| R3 | Apollo 长轮询语义实现偏差（`messages.details`、304、releaseKey）导致客户端静默丢通知 | 协议 | 配置更新延迟（最长 5 分钟） | 中 | 精确实现 ADR-0009；用官方 SDK 探针回归 | Phase 4 |
| R4 | 读后写可见性窗口导致客户端读到旧值 | 一致性 | 业务读到过期配置 | 中 | 定义版本号 + 缓存失效 + 客户端校验（ADR-0003） | Phase 3 |
| R5 | 临时实例状态放 Redis，Redis 故障导致实例丢失 | 可用性 | 服务发现不完整 | 中 | 定时持久化 + 客户端重注册 + 降级策略 + 监控 | Phase 5/8 |
| R6 | 多节点推送与订阅一致性（节点宕机、网络分区） | 分布式 | 订阅者长期不一致 | 中 | Outbox + 广播 + 全量重同步 + 多节点测试 | Phase 8 |
| R7 | 持久实例健康检查机制不明确 | 领域 | 实例健康状态错误 | 中 | Phase 5 决策并写 ADR；补实测 | Phase 5 |
| R8 | Apollo 数据模型（MySQL）与 SiNan（PostgreSQL）不等价，迁移困难 | 迁移 | 迁移成本与数据风险 | 中 | 提供迁移工具与映射文档；不追求表结构等价 | Phase 3/4 |
| R9 | 鉴权默认开启 + 首次管理员流程实现不当导致 SDK 无法登录 | 安全/兼容 | 客户端接入失败 | 低 | 精确复刻登录响应结构与首启流程；实测验证 | Phase 2/6 |
| R10 | 兼容层与核心同进程，兼容层流量影响管理面 | 性能 | 管理面不稳定 | 低 | 限流/配额；Phase 8 评估拆分 | Phase 8 |
| R11 | 高频路径（心跳/长轮询）资源占用过高 | 性能 | 节点过载 | 中 | 连接/订阅上限、背压、指标监控 | Phase 5/6 |
| R12 | 指标标签高基数（AppId/DataId/ServiceName）导致 Prometheus 爆炸 | 可观测性 | 监控系统不可用 | 低 | 禁止高基数标签；用日志/追踪承载维度 | Phase 1 |
| R13 | 文档与实现漂移（协议升级后未更新矩阵） | 流程 | 错误兼容声明 | 中 | 每次基线升级重跑探针并更新矩阵 | 持续 |

## 缓解措施落地状态

| 风险 | 落地状态与证据 |
| --- | --- |
| R5 | **已落地**：`EphemeralInstancePersistenceHostedService` 定时写入 PostgreSQL 快照，`ResilientEphemeralInstanceStore` 在 Redis 故障时降级到快照并在恢复后回放；`EphemeralInstancePersistenceTests` 覆盖降级/恢复 |
| R6 | **已落地**：Outbox + Redis 广播 + `IFullResyncSignal` 全量重同步（通道重连后重放当前状态）；`CrossNodeNotificationTests`、`CrossNodeNacosPushTests`、`MultiNodeRecoveryTests` |
| R8 | **已落地**：`tools/SiNan.Migration`（Apollo MySQL / Nacos 导出只读导入、幂等与报告）+ `docs/migration/configuration-migration.md` 映射文档 |
| R10 | **已落地**：`RateLimitingSetup` 分区限流（认证 / 兼容流量 / 长连接各自配额），`RateLimitingTests` 覆盖 429；核心管理面不限流 |
| R11 | **已落地**：`ApolloLongPollingLimiter` 限制长轮询并发，`NacosConnectionRegistry` 限制连接数/订阅数/监听数，每连接有界推送队列（DropOldest 背压）与 `SiNanMetrics` 拒绝/丢弃计数；`NacosConnectionQuotaTests` |
| R12 | **已落地**：`SiNanMetrics` 仅使用低基数维度，`SiNanMetrics` 调用点覆盖配置发布、心跳、通知与连接拒绝（详见技术债 41） |

## 阻塞项（需要决策）

- 无阻塞项。Phase 0 结论可支撑进入 Phase 1。
