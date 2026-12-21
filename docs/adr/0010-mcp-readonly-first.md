# ADR-0010：MCP 独立模块，首版只读工具

- 状态：已接受（Phase 0）
- 日期：2026-12-21

## 背景

设计文档要求从架构层面预留 MCP Server，独立 `SiNan.Mcp` 模块，首阶段以只读工具为主，并要求认证、资源级权限、审计、默认只读、写操作显式授权。

## 决策

1. `SiNan.Mcp` 作为独立模块（可独立部署），不与 Web API 控制器混写。
2. 首版只暴露只读工具：`get_application`、`list_namespaces`、`get_config`、`get_config_history`、`compare_config`、`list_services`、`get_service`、`list_instances`、`get_instance_health`、`get_service_subscriptions`、`get_recent_changes`、`get_platform_health`。
3. 每次调用必须：身份认证 → 资源级权限检查 → 审计记录 → 携带可追踪调用上下文。
4. 写操作（`update_config`、`publish_config`、`rollback_config`、`register_instance`、`deregister_instance`）需显式授权 + 高风险审批，Phase 9 实现。
5. AI 不能直接访问数据库，只能通过应用层接口。
6. 不实现 Nacos AI Registry（`/v3/client/ai/**`），在兼容性矩阵标注不支持。

## 后果

- 正面：安全边界清晰，AI 能力可增量演进。
- 负面：需要为每个工具定义权限与审计模型（Phase 9 工作量）。

## 关联

`docs/research/nacos-client-api.md`（AI Registry 范围决策）
