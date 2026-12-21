# ADR-0001：采用模块化单体 + 独立 Worker/Host

- 状态：已接受（Phase 0）
- 日期：2026-12-21

## 背景

设计文档要求 Modular Monolith First，但模块必须可独立扩展；同时协议兼容（Apollo/Nacos）尚未实现，跨服务一致性成本高。

## 决策

1. 采用模块化单体：单一可部署单元承载 Identity、Configuration、Registry、Governance、Audit 与两个协议适配器。
2. 后台任务（Outbox 投递、过期清理、健康检查、dump）放在独立 `SiNan.Worker` 进程，可与 Web/API 分别部署与扩容。
3. 模块间只通过应用层接口与事件通信；用架构测试禁止跨模块直接引用。
4. 兼容层与核心同进程；是否拆分为独立进程推迟到 Phase 8，用压测数据决策。

## 后果

- 正面：交付快、事务简单、边界可在代码层强制。
- 负面：需要严格约束依赖方向；兼容层流量可能影响管理面（需限流/配额）。

## 替代方案

- 早期微服务：否决（复杂度与一致性成本过高）。
- 协议适配器独立进程：暂不采用（内部 API 会成为新的协议面）。

## 关联

`docs/research/architecture-options.md`
