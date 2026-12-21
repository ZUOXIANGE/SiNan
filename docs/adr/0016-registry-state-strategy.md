# ADR-0016：注册中心状态策略（临时实例 TTL、持久实例主动健康检查、订阅与事件）

- 状态：已接受（Phase 5）
- 日期：2026-12-21

## 背景

设计文档要求区分临时与持久实例，临时实例的心跳属于高频操作，**禁止每次心跳写 PostgreSQL**，也不能只用进程内 Dictionary 作为生产状态存储；同时需要订阅、变更推送与多节点一致性。

## 决策

1. **临时实例（ephemeral）** 存放在高频状态存储：
   - 生产：Redis（每服务一个 hash 存实例快照 + 全局 sorted set 存过期时间）。
   - 开发与 hermetic 测试：语义等价的内存实现（单节点）。
   - 心跳只刷新过期时间戳；到期由 `EphemeralInstanceExpiryHostedService` 清理并发布 `Expired` 变更。
2. **持久实例（persistent）** 存放在 PostgreSQL（`registry.instances`）：
   - 注册时 `healthy=false`，由 `InstanceHealthCheckHostedService` 主动 TCP 探测。
   - **只有健康状态发生变化时才写库**，心跳不写库。
3. **服务级 ephemeral 约束**：临时服务拒绝持久实例注册（与 Nacos 行为一致，错误信息保持一致）。
4. **变更通知**：进程内 `IInstanceChangeNotifier`（按服务键）+ Outbox/Redis `registry` 事件通道；事件带节点标识避免回环；通知只携带变更类型与实例 ID，订阅者收到后读取当前实例列表（推送小、恢复简单）。
5. **订阅**为连接绑定的内存状态，不落库；节点重启后由客户端重连重建（与配置订阅一致）。
6. **发现语义**：发现结果排除 `enabled=false` 实例；健康保护阈值（`ProtectionThreshold`，默认 0 关闭）在健康比例过低时返回全部启用实例，避免返回空列表。
7. **实例 ID** 采用 Nacos 格式 `ip#port#cluster#group@@service`。
8. **多节点**：实例状态在共享 Redis 中，变更通过事件通道广播到各节点本地订阅者；自动化多节点验证在 Phase 8。

## 后果

- 正面：心跳路径零数据库写入；实例状态跨节点一致；订阅与推送可增量演进到 gRPC。
- 负面：Redis 故障会导致临时实例状态丢失（客户端需重新注册）；内存实现仅限开发与测试；持久实例健康检查有探测延迟。

## 验证证据

- 单元测试：服务/实例不变量、临时实例 TTL 与续约、过期收集、通知器。
- 集成测试（真实 PostgreSQL）：临时实例注册/续约/过期/注销、持久实例主动健康检查（含 TCP 探测）、服务级 ephemeral 冲突、订阅变更通知、禁用实例对发现与管理列表的不同可见性。
