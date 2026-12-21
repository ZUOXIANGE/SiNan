# SiNan 系统架构（Phase 0 结论）

## 1. 总体视图

```
                    ┌──────────────────────────────┐
                    │        SiNan Web Portal       │  (React + TS + Vite + AntD)
                    └──────────────┬───────────────┘
                                   │ REST/JSON
                    ┌──────────────▼───────────────┐
                    │        SiNan.WebApi           │  统一管理 API + 兼容端点宿主
                    └──┬───────────┬───────────┬───┘
                       │           │           │
        ┌──────────────▼──┐  ┌─────▼──────┐  ┌─▼────────────────┐
        │ Compatibility   │  │ Compatibility│  │ SiNan.Mcp        │
        │ .Apollo (HTTP)  │  │ .Nacos      │  │ (只读工具)        │
        │ 长轮询/Config   │  │ gRPC + HTTP │  └─────────┬────────┘
        └──────┬──────────┘  └─────┬──────┘            │
               └───────────┬───────┴───────────────────┘
                           │ 应用层接口（禁止直连 DB）
                    ┌──────▼───────────────────────────┐
                    │        SiNan.Application          │
                    └──────┬───────────────────────────┘
                           │
        ┌──────────────────┼───────────────────────────┐
        │                  │                           │
┌───────▼────────┐ ┌───────▼────────┐ ┌────────────────▼───────┐
│ Configuration  │ │   Registry     │ │ Identity / Governance  │
│ Domain         │ │   Domain       │ │ / Audit Domain         │
└───────┬────────┘ └───────┬────────┘ └────────────────┬───────┘
        └──────────────────┼───────────────────────────┘
                           │
                    ┌──────▼───────────────────────────┐
                    │      SiNan.Infrastructure        │
                    │  EF Core / Redis / Outbox / 事件  │
                    └──────┬───────────────────────────┘
                           │
             ┌─────────────┼─────────────┐
        ┌────▼────┐   ┌────▼────┐   ┌────▼──────────┐
        │PostgreSQL│  │  Redis  │   │ SiNan.Worker  │
        │   19     │  │         │   │ (Outbox/清理) │
        └──────────┘  └─────────┘   └───────────────┘
```

## 2. 模块边界与依赖规则

| 模块 | 职责 | 允许依赖 |
| --- | --- | --- |
| `SiNan.Domain` | 领域模型与业务规则（Configuration / Registry / Identity / Governance / Audit） | 无基础设施依赖 |
| `SiNan.Application` | 用例编排、权限校验、事务边界、事件发布、端口定义 | Domain |
| `SiNan.Infrastructure` | EF Core/PostgreSQL、Redis、Outbox、事件总线、缓存实现 | Application、Domain |
| `SiNan.Compatibility.Apollo` | Apollo 协议适配（Meta/Config/长轮询/Admin/OpenAPI） | Application、Shared |
| `SiNan.Compatibility.Nacos` | Nacos 协议适配（gRPC + HTTP Client API + 鉴权端点） | Application、Shared |
| `SiNan.Identity` / `.Governance` / `.Audit` / `.Observability` | 身份、治理、审计、可观测性 | Application、Domain |
| `SiNan.WebApi` / `SiNan.Worker` / `SiNan.Mcp` | 宿主 | 上述模块 |
| `SiNan.Shared` | 基础类型（错误、TraceContext、鉴权上下文） | 无 |

强制规则（用架构测试守护）：

1. 协议适配器不得引用 DbContext / Repository 实现。
2. `Compatibility.Apollo` 与 `Compatibility.Nacos` 互不引用。
3. 配置事件与实例事件使用独立类型与通道。
4. Controller 与适配器只做协议解析与响应，不承载业务逻辑。

## 3. 关键数据流

### 3.1 配置发布（Apollo 语义）

```
管理端/Admin → Application.PublishConfig
   → 写 PostgreSQL（配置版本 + Release + ReleaseMessage）
   → Outbox 事件（配置变更）
   → 各节点：缓存失效 + 广播
   → Apollo 长轮询挂起请求按 watchKey 匹配 → 返回 200（notificationId = ReleaseMessage.Id）
   → 客户端 GET /configs/{appId}/{cluster}/{namespace}?releaseKey=... → 200 或 304
```

### 3.2 配置变更（Nacos 语义）

```
管理端/gRPC ConfigPublishRequest → Application
   → 写 PostgreSQL（版本）→ Outbox → 节点缓存失效
   → 监听上下文匹配（groupKey + md5）
   → 双向流推送 ConfigChangeNotifyRequest → 客户端 PushAckRequest
   → 客户端 ConfigQueryRequest（localMd5）→ 200 或 errorCode=304
```

### 3.3 实例注册与订阅

```
客户端 InstanceRequest(registerInstance) → Application
   → 临时实例：Redis（TTL + 连接绑定）+ 定时持久化
   → 实例变更事件 → 订阅者匹配
   → 双向流 NotifySubscriberRequest(serviceInfo) → PushAckRequest
   → 连接断开：清理该连接的临时实例与订阅
```

## 4. 多节点与一致性

| 场景 | 策略 |
| --- | --- |
| 配置发布 | DB 版本号 + Outbox + Redis 广播；DB 轮询兜底 |
| 长轮询 | 节点本地挂起；事件到达后匹配 watchKey 返回 |
| 临时实例 | Redis 状态 + TTL；节点间广播；连接断开清理 |
| 订阅 | 按连接记录订阅；变更广播到各节点后本地推送；失败重试；客户端重连全量重同步 |
| 节点故障 | 客户端重连其他节点；服务端以 DB/Redis 恢复状态 |

## 5. 部署拓扑（目标）

- 单节点：WebApi + Worker + PostgreSQL + Redis（Compose）。
- 多节点：WebApi（多副本）+ Worker（多副本）+ 外部 PostgreSQL/Redis；K8s Deployment/Service/HPA/PDB + Helm。
- 可观测性：OpenTelemetry Collector + OpenObserve（指标、日志、Trace 统一后端，见 ADR-0012）。

## 6. 相关文档

- `docs/research/architecture-options.md`（方案对比）
- `docs/adr/`（决策记录）
- `docs/research/apollo-protocol.md`、`docs/research/nacos-grpc-protocol.md`（协议细节）
