# 技术决策汇总（Phase 0）

本文件是 Phase 0 的决策日志摘要；每条决策的完整背景见 `docs/adr/`。

| # | 决策 | 结论 | 理由 | ADR |
| --- | --- | --- | --- | --- |
| 1 | 架构形态 | 模块化单体 + 独立 Worker/Host；兼容层与核心同进程（Phase 8 再评估拆分） | 符合 Modular Monolith First；协议未验证前不引入分布式复杂度 | ADR-0001 |
| 2 | 协议适配 | Apollo 与 Nacos 适配器完全隔离，不共享协议模型；仅共享鉴权上下文、审计、可观测性与事件基础设施 | 设计文档强制要求；两种协议语义差异大（AppId/Env/Cluster/Namespace vs namespaceId/Group/DataId） | ADR-0002 |
| 3 | 存储与状态 | PostgreSQL 19（配置/注册/身份/审计）+ Redis（临时实例状态、缓存、订阅广播、分布式锁）+ Outbox 事件 | 高频路径不能每次写 DB；需要强一致与审计 | ADR-0003 |
| 4 | Nacos 基线 | 只支持 **Nacos 3.3.1**（最新 GA）；不实现 1.x/2.x；固定镜像 tag/digest/commit | 设计文档明确要求；实测已固定基线 | ADR-0004 |
| 5 | Apollo 基线 | 兼容基线 **Apollo v3.1.0**（最新 GA，含 3.0.x 语义）；客户端验证使用官方 `Com.Ctrip.Framework.Apollo` 3.0.0 | 官方 .NET 客户端存在且已实测；服务端协议已源码级调研 | ADR-0005 |
| 6 | 测试客户端 | RedNb.Nacos 2.3.0 仅作 Nacos 测试客户端；SiNan 服务端独立实现协议 | 设计文档强制要求；实测确认可用且存在缺口 | ADR-0006 |
| 7 | 运行时与依赖 | 目标 `net11.0`；依赖必须逐一验证（net11 资产或可靠回落）；使用 CPM 统一版本 | 设计文档要求不得假设兼容 | ADR-0007 |
| 8 | 鉴权模型 | 统一 Identity + RBAC；协议侧分别映射；**默认开启鉴权**并提供首次管理员初始化 | Nacos 3.3 默认鉴权；Apollo 客户端鉴权需求不同 | ADR-0008 |
| 9 | 通知机制 | Apollo：HTTP 长轮询（GET `/notifications/v2` + ReleaseMessage 版本）；Nacos：gRPC 双向流推送 + ACK | 必须与官方协议一致，禁止用 WebSocket/普通轮询替代 | ADR-0009 |
| 10 | MCP/AI | 独立 `SiNan.Mcp` 模块；首版只读工具 + 资源级权限 + 审计；不实现 Nacos AI Registry | 设计文档要求独立模块与安全边界 | ADR-0010 |
| 11 | 可观测性 | OpenTelemetry + Prometheus；指标标签禁止高基数（AppId/DataId/ServiceName 不入标签） | 设计文档强制要求 | ADR-0003（基础设施部分） |
| 12 | 前端 | React + TypeScript + Vite + Ant Design + TanStack Query + Zustand + ECharts + Axios；与 API 解耦 | 设计文档指定技术栈 | — |

## 关键实测输入（影响决策）

- Nacos 3.3.1 默认鉴权全开，且 schema 不预置用户 → 必须实现首次管理员初始化（ADR-0008）。
- 配置发布后读后写不立即可见（约 120–140ms）→ 必须定义发布可见性语义与版本号（ADR-0003）。
- 临时服务拒绝持久实例、持久实例初始 `healthy=false` → 必须实现服务级 ephemeral 约束与健康检查（ADR-0002/0003）。
- 官方 Apollo .NET 客户端长轮询为 GET + URL-encoded JSON `notifications`，releaseKey 命中返回 304 → 兼容层必须精确实现（ADR-0009）。
- 客户端 SDK 的 gRPC 业务请求全部走 unary `/Request/request`，`Any.type_url` 为空 → 服务端必须按 `metadata.type` 分派（ADR-0002）。

## 未解决问题 / 待验证项

- 兼容层是否独立进程（Phase 8 压测后决策）。
- 持久实例健康检查机制与 Distro 等价实现需在 Phase 5/8 验证。
- Apollo Admin/OpenAPI 兼容范围需在 Phase 4 明确。
