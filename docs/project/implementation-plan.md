# 实施计划（Phase 1 起）

前置条件：Phase 0 报告（`docs/project/phase0-report.md`）与 ADR-0001~0010 评审通过。

## Phase 1：项目基础设施

### 目标

建立可编译、可测试、可观测、可容器化的模块化单体骨架，并完成第三方依赖的 .NET 11 兼容性验证。

### 任务拆分（按顺序执行，每项可独立验证）

| # | 任务 | 交付物 | 验证方式 |
| --- | --- | --- | --- |
| 1.1 | 仓库骨架：`global.json`（SDK 11）、`Directory.Build.props`、`Directory.Packages.props`（CPM）、`.editorconfig`、解决方案与项目结构（按设计文档 `src/`、`tests/` 划分） | 可编译的空骨架 | `dotnet build` 全绿 |
| 1.2 | 依赖验证：逐个引入 EF Core、Npgsql、StackExchange.Redis、Grpc.AspNetCore、Google.Protobuf、Serilog、OpenTelemetry、FluentValidation、xUnit 等 | 依赖兼容性矩阵更新 | 每包记录资产 TFM + 构建/运行结果 |
| 1.3 | 基础设施容器：PostgreSQL 19、Redis 的 compose（含健康检查与数据卷） | `deploy/compose/` | `docker compose up` 后健康检查通过 |
| 1.4 | 数据访问：EF Core DbContext、迁移、连接与重试策略 | 迁移脚本 + 文档 | 迁移可重复执行；连接失败有明确错误 |
| 1.5 | 横切能力：Serilog 日志、统一异常处理、FluentValidation、配置绑定 | 中间件与扩展 | 单元测试 + 手动请求验证 |
| 1.6 | 可观测性：OpenTelemetry traces/metrics/logs、Prometheus 端点、健康检查（liveness/readiness） | 指标端点 + 文档 | `/metrics`、`/health/live`、`/health/ready` 可用 |
| 1.7 | 模块化组合：模块注册约定、依赖方向约束、架构测试（禁止跨模块引用、禁止适配器访问 DbContext） | 架构测试 | `dotnet test` 架构测试通过 |
| 1.8 | CI：GitHub Actions（build + test + 依赖审计） | `.github/workflows/` | PR 流水线通过 |
| 1.9 | 文档：更新 `development-status.md`、依赖矩阵、必要 ADR | 文档 | 评审 |

### 验收标准（来自设计文档）

- 所有项目能够正常编译。
- 测试能够运行。
- Docker Compose 正常启动（SiNan + PostgreSQL + Redis）。
- 数据库迁移正常。
- OpenTelemetry 能采集基础数据。

### 风险与对策

| 风险 | 对策 |
| --- | --- |
| 依赖缺少 net11 资产 | 逐包实测；必要时选择替代库或锁定到可用版本 |
| PostgreSQL 19 与 Npgsql 兼容性 | 用真实容器做读写与迁移验证 |
| 指标高基数 | 架构测试/评审禁止 AppId/DataId/ServiceName 进入指标标签 |

### 不在 Phase 1 范围

业务领域（Configuration/Registry/Identity）、协议兼容层、前端、MCP。

## Phase 2：Identity 与 Governance（概要）

- 用户/组织/团队/角色/权限/AccessKey/Token；登录与刷新；RBAC；资源授权（namespace/group/app）。
- 首次管理员初始化流程（对齐 Nacos 3.3 行为）。
- 审计基础能力（操作人、时间、资源、前后数据、TraceId、结果）。
- 验收：角色权限隔离；未授权请求被拒；管理操作可审计。

## Phase 3：Configuration 领域（概要）

- Namespace/配置项/版本/发布/发布历史/回滚；配置变更事件；配置缓存；配置订阅。
- 明确「发布 → 可见」一致性语义（ADR-0003）。
- 验收：配置 CRUD、版本管理、发布与回滚、事件通知、持久化、并发访问测试。

## Phase 4：Apollo 兼容（概要）

- Meta/Config/Notification（长轮询）/Release/ReleaseHistory/灰度；Admin 与 OpenAPI 兼容范围决策。
- 使用官方 `Com.Ctrip.Framework.Apollo` 做真实 SDK 集成测试（复用 `tests/verification/apollo-net-probe` 思路，纳入正式测试工程）。
- 验收：官方 SDK 无需修改即可接入；核心功能通过集成测试；兼容性报告完整。

## Phase 5：Registry 领域（概要）

- Namespace/Service/Cluster/Instance/心跳/健康检查/订阅/发现/实例变更事件；临时与持久实例；服务级 ephemeral 约束。
- 临时实例状态：Redis + TTL + 定时持久化；订阅推送：首次全量 + 变更 + 断线重同步。
- 验收：注册/注销/续约/过期/发现/订阅/推送/多节点状态同步。

## Phase 6：Nacos 兼容（概要）

- 3.x Config/Naming Client API（gRPC + HTTP）、鉴权、监听、订阅、注册、心跳、实例变更推送。
- 使用 RedNb.Nacos 做真实 SDK 集成测试；补测 CAS/加密/灰度/Fuzzy Watch/持久实例心跳。
- 验收：目标版本连接成功；默认鉴权通过；Config/Naming 核心通过；gRPC 与订阅推送通过；断线恢复通过。

## Phase 7：Web Portal（概要）

- Overview/Configuration/Service Discovery/Governance/Audit/Observability/Settings；React + TS + Vite + AntD + TanStack Query + Zustand + ECharts + Axios；国际化（中文/英文）。

## Phase 8：Cloud Native（概要）

- Docker 镜像、Compose、K8s（Deployment/Service/ConfigMap/Secret/SA/RBAC/HPA/PDB/探针/资源限制）、Helm（单节点/多节点/独立 Worker/外部 PG/外部 Redis/自定义资源与副本）。
- 多节点测试：配置同步、通知、实例状态、订阅推送、节点宕机恢复、客户端重连。

## Phase 9：MCP / AI（概要）

- MCP Server 只读工具 + 资源级权限 + 审计；受控写操作 + 审批；AI Assistant（配置解释、差异分析、依赖分析、故障排查、风险分析）。
