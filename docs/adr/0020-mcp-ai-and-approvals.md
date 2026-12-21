# ADR-0020：MCP Server、AI 助手、分析与审批

- 状态：已接受（Phase 9）
- 日期：2026-12-21

## 背景

Phase 9 要求实现 MCP Server、只读工具、AI 助手、配置分析、服务分析、风险识别、受控写操作与审批流程集成，
并满足「MCP 工具可以正常调用、权限控制有效、审计完整、写操作具备安全保护」。

ADR-0010 已确定 MCP 为独立模块、首版只读、写操作需显式授权与高风险审批。本 ADR 记录实现决策。

## 决策

1. **MCP 使用官方 SDK**：`ModelContextProtocol.AspNetCore 2.5.0`（已在 .NET 11 上验证还原与编译），
   Streamable HTTP 传输，挂在 `/mcp` 并 `RequireAuthorization()`，与 REST API 共用同一 Bearer 令牌与授权模型。
2. **工具类型由 DI 解析**：`SiNanReadTools` / `SiNanWriteTools` 注册为 scoped，SDK 按请求解析，
   因此工具可以直接使用应用层服务，但**不接触数据库**（ADR-0010 第 5 条）。
3. **每个工具都经过 `McpToolGuard`**：认证 → 资源级授权（`AuthorizationEvaluator`）→ 审计 → 才执行工具体；
   拒绝与失败同样写审计（`operationType` 形如 `mcp.list_namespaces`）。
4. **写工具一律不落库**：ADR-0010 列出的 `update_config`、`publish_config`、`rollback_config`、
   `register_instance`、`deregister_instance` 只创建**审批请求**并返回 `approvalId` 与 `status=Pending`，
   由第二个人在 `POST /api/v1/approvals/{id}/approve` 批准后才执行。
5. **审批的四眼原则**：请求人不能批准自己的请求；已决定的请求不能再次决定；批准时仍校验批准人是否持有该操作所需权限，
   因此审批不会授予超出批准人自身的权限。
6. **确定性分析优先于模型**：`PlatformAnalysisService` 产出配置 / 服务 / 风险三类可复现的发现项（规则码 + 级别 + 说明），
   AI 助手与 MCP 工具都建立在它之上，因此**没有配置模型时助手依然可用**。
7. **AI 助手降级策略**：`POST /api/v1/assistant/ask` 先返回确定性分析；仅当配置了 OpenAI 兼容端点
   （`Assistant:Endpoint` + `Assistant:ApiKey`）时附加一次模型总结，模型不可达时自动降级，不影响平台可用性。
8. **智能体调用工具走 MCP，不走助手端点**：助手端点不做工具循环，避免自引用与不可控的写路径。
9. **分析端点按权限过滤**：风险报告混合授权、配置与注册中心三类数据，因此调用者必须同时持有
   `governance:view`、`config:view` 与 `registry:view`。

## 后果

- 正面：MCP 工具可调用、权限有效、审计完整、写操作有审批保护，均由集成测试覆盖。
- 正面：AI 能力不依赖外部模型，确定性分析可复现、可解释。
- 负面：`get_service_subscriptions` 无法实现——订阅是连接绑定的内存状态，平台没有对外 API；工具显式返回不支持说明。
- 负面：写工具必须经过人工审批，自动化场景下无法完全无人值守（这是有意的安全取舍）。

## 验证证据

- `McpToolTests`：匿名访问被拒；认证客户端可列出并调用工具；只读工具返回数据；
  写工具只创建审批且**未发布**；每次调用与每次拒绝都有审计记录。
- `ApprovalFlowTests`：自批准被拒绝（409）；第二人批准后操作恰好执行一次；已决定请求不可再决定；
  拒绝不执行；无 `governance:view` 的账号无法列出审批。
- 后端测试：单元 61、架构 6、集成 30，全部通过；Release 构建 0 警告。
