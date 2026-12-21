# 架构方案对比与推荐（Phase 0）

## 1. 决策背景

硬性约束（来自设计文档）：

- Modular Monolith First，但模块必须可独立扩展。
- Apollo 与 Nacos 不能共用一个强行抽象的协议模型；可以共享底层通用能力。
- Configuration 与 Registry 领域独立；配置事件与实例事件类型独立。
- 协议适配器不能直接操作数据库；Controller 只做协议解析与响应。
- 高频路径（心跳、长轮询、配置拉取）不能每次写 DB；需要内存缓存与异步处理。
- 多节点一致性与故障恢复必须明确。

## 2. 候选方案

| 方案 | 描述 | 优点 | 缺点 | 结论 |
| --- | --- | --- | --- | --- |
| A. 早期微服务 | Identity/Config/Registry/Compatibility 各自独立服务与数据库 | 边界清晰、独立扩容 | 协议兼容尚未验证即引入分布式复杂度；跨服务一致性与事务成本高；与 Modular Monolith First 冲突 | 否决 |
| B. 模块化单体（单进程多模块） | 单一可部署单元，内部按领域模块划分，模块间通过应用层接口与事件通信 | 交付快、边界可演进、事务简单 | 需严格约束模块依赖，否则退化为大泥球 | 采用（Phase 1–7） |
| C. 模块化单体 + 独立 Worker/Host | 在 B 基础上把后台任务（Outbox 投递、过期清理、健康检查、dump）拆到独立进程；Web/API 与 Worker 可分别部署 | 满足可独立扩展与高频任务隔离 | 部署单元变多 | 采用（Phase 1 起） |
| D. 单体 + 协议适配器独立进程 | Apollo/Nacos 兼容层独立进程，通过内部 API 调用核心 | 兼容层可单独扩容 | 内部 API 成为新的协议面，延迟与一致性成本高 | 暂不采用（Phase 8 后按压测评估） |

推荐：**B + C**，并保留 D 作为后续演进选项（当兼容层流量与核心管理流量差异显著时）。

## 3. 推荐分层与依赖方向

```
SiNan.WebApi / SiNan.Worker / SiNan.Mcp        (Host)
        |
SiNan.Compatibility.Apollo / .Nacos            (协议适配器：协议解析/响应 + 调用应用层)
        |
SiNan.Application (用例编排、权限校验、事务边界、事件发布)
        |
SiNan.Domain (Configuration / Registry / Identity / Governance / Audit)
        |
SiNan.Infrastructure (EF Core/PostgreSQL、Redis、Outbox、事件总线、缓存)
```

依赖规则：

- 协议适配器 → Application 接口；禁止引用 DbContext / Repository 实现。
- Application → Domain；Infrastructure 实现 Application 定义的端口。
- Compatibility.Apollo 与 Compatibility.Nacos 互不引用，只共享 `SiNan.Shared` 的基础类型（错误、TraceContext、鉴权上下文）。
- 事件：配置事件与注册中心事件使用独立类型与独立通道。

## 4. 关键子系统方案

| 子系统 | 方案 | 理由 |
| --- | --- | --- |
| 配置存储 | PostgreSQL（配置、版本、发布、历史）+ Redis 缓存与失效广播 | 版本化与审计需要强一致；高频读取走缓存 |
| 配置通知 | Apollo：HTTP 长轮询（挂起 + ReleaseMessage 版本比对 + 跨节点广播）；Nacos：gRPC 双向流推送 + 客户端 ACK | 必须与官方协议一致，不能用 WebSocket 或普通轮询替代 |
| 实例状态 | 临时实例：Redis（TTL + 连接绑定）+ 定时持久化；持久实例：PostgreSQL + 主动健康检查 | 心跳高频，禁止每次写 DB；必须区分临时/持久 |
| 订阅推送 | 订阅上下文（连接维度）+ 版本号；首次全量、变更推送、断线全量重同步 | 保证客户端最终一致 |
| 事件 | Outbox 表 + 投递器；配置事件与实例事件分通道；幂等键 + 重试 | 避免双写与丢失 |
| 鉴权 | 统一 Identity（用户/角色/权限/AccessKey）；协议侧分别映射：Apollo（AccessKey 签名/客户端无鉴权）、Nacos（登录 token + gRPC header） | 客户端认证与管理后台认证必须区分 |
| 审计 | 所有管理操作写审计（操作人、时间、资源、前后数据、TraceId、结果） | 设计文档强制要求 |
| 可观测性 | OpenTelemetry traces/metrics/logs + Prometheus 端点；指标标签禁止高基数（AppId/DataId/ServiceName 不入标签） | 设计文档强制要求 |
| 网关 | Phase 1–7 由 WebApi 直接承载多端点；Phase 8 视需要引入 API Gateway | 避免过早引入基础设施 |
| MCP | 独立 `SiNan.Mcp` 模块，首版只读工具 + 资源级权限 + 审计 | 设计文档要求独立模块 |

## 5. 多节点一致性策略

| 场景 | 策略 |
| --- | --- |
| 配置发布 | 写 DB（版本号）→ Outbox 事件 → 各节点缓存失效 + 推送；客户端以 `releaseKey`/`md5` 校验 |
| 配置长轮询 | 节点本地挂起请求；变更事件到达（Redis pub/sub 或 DB 轮询兜底）后按 watchKey 匹配返回 |
| 临时实例 | Redis 状态 + TTL；节点间通过事件/Redis 广播同步；连接断开清理 |
| 订阅推送 | 订阅者按连接记录；实例变更事件广播到各节点，节点对本地订阅者推送；失败重试 + 客户端重连全量同步 |
| 节点故障 | 客户端重连到其他节点后重建监听/订阅；服务端以 DB/Redis 为准恢复状态 |

## 6. 取舍与风险

| 取舍 | 风险 | 缓解 |
| --- | --- | --- |
| 单进程多模块 | 模块边界被破坏 | 架构测试（禁止跨模块引用）+ 代码审查 |
| Redis 承载实例状态 | Redis 故障导致实例状态丢失 | 定时持久化 + 客户端重注册 + 明确降级策略 |
| 兼容层与核心同进程 | 兼容层流量影响管理面 | 独立限流/配额；Phase 8 评估拆分（方案 D） |
| 不实现 Nacos 1.x/2.x | 部分老客户端无法接入 | 写入兼容性矩阵；提供迁移路径 |
| Apollo 管理面延后 | 迁移期需要双写/工具 | Phase 4 实现 OpenAPI 兼容；提供数据迁移工具 |

## 7. 未解决问题 / 待验证项

- 兼容层是否需要独立进程（方案 D）需 Phase 8 压测数据支撑。
- Redis 集群方案（哨兵/Cluster）对实例状态与订阅广播的影响需在多节点测试中验证。
- Outbox 投递延迟与积压监控指标需在 Phase 1 定义。
