# ADR-0021：平台级 Trace 埋点

- 状态：已接受（Phase 9 之后）
- 日期：2026-12-21

## 背景

验收时发现 OpenObserve 的 Trace 视图只有 `GET /health/ready` 一种 span：平台只注册了
`AddAspNetCoreInstrumentation` 与 `AddHttpClientInstrumentation`，没有任何业务级活动源，
因此一次配置发布、一次实例注册、一次 MCP 工具调用在 Trace 里都只是「一个 HTTP 请求」，
既看不到领域语义，也无法按业务维度检索。

同时 `span_status` 全部是 `UNSET`：OpenTelemetry 规范在成功时不设置状态，
这让「成功的操作」与「根本没跑完的 span」无法区分。

## 决策

1. **新增平台活动源**：`SiNan.Shared.Diagnostics.SiNanActivities`（`SiNan.Platform`），
   由 `AddSiNanObservability` 通过 `AddSource` 订阅。没有订阅者时 `StartActivity` 返回 null，
   所有辅助方法都是空操作，关闭 tracing 时零成本。
2. **显式状态**：`Outcome(success, error)` 统一设置 `Ok` 或 `Error`；
   业务失败（`Result.IsFailure`）与异常都会标记为 `Error` 并带上错误信息，
   因此可以在 OpenObserve 中直接筛选失败操作。
3. **Result 感知的包装器**：`TraceResultAsync` / `TraceAsync` 把「起 span、记录结果、异常重抛」收敛到一处，
   业务方法保持薄封装（公开方法 → 私有 `...CoreAsync`）。
4. **埋点范围**（均为平台语义，不是 HTTP 语义）：
   - 配置：`config.scope.create`、`config.item.upsert`、`config.content.set`、`config.publish`、
     `config.rollback`、`config.scope.delete`、`config.nacos.get/publish/remove`
   - 注册中心：`registry.instance.register/deregister/heartbeat/list`、`registry.discovery`
   - 审批：`approval.create`、`approval.decide`、`approval.execute`
   - Nacos：`nacos.request`（Server，携带 payload type）、`nacos.connection.setup`、
     `nacos.push.config`、`nacos.push.service`（Producer）
   - Apollo：`apollo.config.get`、`apollo.long_poll`（Server，覆盖整个长轮询等待）
   - MCP：`mcp.tool.{name}`（Server）
5. **标签用领域维度**，例如 `config.scope_id`、`config.data_id`、`registry.service`、
   `apollo.app_id`、`mcp.tool`、`approval.operation`；不使用高基数的用户输入作为标签。

## 后果

- 正面：Trace 从「只有健康探针」变为可检索的业务调用链，失败操作直接可见并带错误信息。
- 正面：`SiNanActivitiesTests` 与 `TracingFlowTests` 固化「标签 + 显式状态」契约，防止回归。
- 负面：每个业务操作多一个 span，采样关闭时开销可忽略，采样开启时按采样率计入。
- 遗留：`SiNanMetrics` 中定义的计数器仍无人调用，指标视图只有运行时与 ASP.NET Core 指标（见技术债）。

## 验证证据

- 单元测试 4 项：成功/失败/异常/普通值四种情况的状态与标签。
- 集成测试 1 项：通过管理 API 创建作用域、写内容、发布，断言 `config.scope.create`、
  `config.content.set`、`config.publish` 三个 span 的标签与 `Ok` 状态。
- OpenObserve：Trace 列表出现 `registry.instance.list` 等平台 span 且状态为 `OK`；
  详情页显示父子关系（`reference_parent_span_id`）与领域标签；
  错误 span 带业务错误信息（如 `Permission 'config:view' is required (no-permission)`）。
