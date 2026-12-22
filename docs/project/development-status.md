# 开发状态

## 当前阶段

**Phase 9（MCP、AI 和高级能力）已完成**；Phase 0–8 已交付并提交。设计文档 Phase 0–9 全部交付。

完整验收报告（含截图与证据）：`docs/acceptance/acceptance-report.md`。

## 已交付（Phase 0）

### 调研文档（`docs/research/`）

| 文件 | 内容 |
| --- | --- |
| `apollo-analysis.md` | Apollo 服务端架构、链路、ReleaseMessage、灰度、回滚 |
| `apollo-protocol.md` | Apollo 服务端接口（实现级）：Meta/Config/长轮询/Admin/OpenAPI |
| `apollo-database.md` | ApolloConfigDB / ApolloPortalDB 表结构与等价性判断 |
| `apollo-sdk-behavior.md` | 官方 .NET 客户端行为（含长轮询精确语义与风险） |
| `nacos-analysis.md` | Nacos 3.3.1 模块、3.x 变化、存储与一致性、AI 范围 |
| `nacos-client-api.md` | Client/Admin/Console/AI API 边界与端点清单 |
| `nacos-grpc-protocol.md` | proto、type 常量、连接、监听/订阅时序、鉴权传递 |
| `nacos-config.md` | 配置模型、查询/发布/监听语义、缓存与一致性 |
| `nacos-naming.md` | 服务/实例模型、临时与持久、订阅推送、健康检查 |
| `nacos-authentication.md` | 默认鉴权、登录、首启管理员、身份传递、失败行为 |
| `rednb-nacos-analysis.md` | RedNb.Nacos 源码分析、能力缺口、实测清单 |
| `rednb-nacos-compatibility.md` | RedNb → Nacos 3.3.1 实测兼容性报告 |
| `dotnet11-compatibility.md` | .NET 11 工具链与依赖 TFM 验证 |
| `architecture-options.md` | 架构方案对比与推荐 |
| `technical-decisions.md` | 决策日志摘要 |
| `verification-summary.md` | 真实验证汇总与复现方式 |

### 兼容性矩阵（`docs/compatibility/`）

`apollo-compatibility-matrix.md`、`nacos-compatibility-matrix.md`、`dependency-compatibility-matrix.md`。

### 架构决策（`docs/adr/`）

ADR-0001 ~ ADR-0010（模块化单体、协议隔离、存储策略、Nacos/Apollo 基线、RedNb 定位、.NET 11 策略、鉴权、通知机制、MCP）。

### 真实验证工程与结果

| 工程 | 用途 | 结果 |
| --- | --- | --- |
| `tests/verification/rednb-nacos-probe` | RedNb.Nacos 2.3.0 → Nacos 3.3.1（默认鉴权） | 15 pass / 0 fail / 2 info |
| `tests/verification/apollo-net-probe` | 官方 Apollo .NET SDK 3.0.0 → Apollo 3.1.0（含 HTTP 报文抓取） | 5 pass / 0 fail / 2 info |
| `deploy/compose/nacos-3.3.1.yml` | Nacos 测试依赖（固定 tag/digest） | 可复现 |
| `deploy/compose/apollo-3.1.0.yml` + `apollo-sql/` | Apollo 测试依赖（固定 tag/digest + 官方 SQL） | 可复现 |

结果文件：`docs/research/verification/rednb-nacos-3.3.1-results.json`、`docs/research/verification/apollo-net-3.1.0-results.json`。

## Phase 1 已交付

| 项 | 内容 |
| --- | --- |
| 解决方案与项目结构 | `SiNan.slnx` + 16 个 `src` 项目 + 3 个测试项目 + 2 个验证探针 |
| 工程约定 | `global.json`（SDK 11.0.101）、`Directory.Build.props`、`Directory.Packages.props`（CPM）、`NuGet.config`（单包源）、`.editorconfig`、依赖锁定文件（ADR-0011） |
| 基础设施 | EF Core 11 + Npgsql 11 + PostgreSQL 19、Redis 8、Outbox + 事件总线、健康检查、可开关依赖 |
| 可观测性 | OpenTelemetry（traces/metrics）+ Serilog OTLP（logs），统一进入 OpenObserve（ADR-0012） |
| 宿主 | `SiNan.WebApi`（健康检查、平台信息端点、异常处理中间件）、`SiNan.Worker`（Outbox 调度） |
| 协议骨架 | Nacos gRPC proto（`Request`/`BiRequestStream`）已在 .NET 11 上编译通过 |
| 测试 | 单元 10、架构 6、集成 2，全部通过；构建 0 警告 0 错误 |
| 迁移 | 初始迁移已应用到真实 PostgreSQL 19（`platform.outbox_messages`） |
| CI | `.github/workflows/ci.yml`（restore/build/test） |
| 文档 | `docs/development/getting-started.md`、ADR-0011、ADR-0012、依赖矩阵更新 |

运行时验证（真实容器）：`/health/live`、`/health/ready`、`/api/v1/platform/info` 返回 200；Outbox 记录从 `Pending` 被调度为 `Processed`；日志、Trace、指标均可在 OpenObserve 中检索。

## Phase 2 已交付

| 项 | 内容 |
| --- | --- |
| 领域模型 | `User`、`Role`（含 `RolePermission`）、`UserRole`、`AccessKey`、`ResourceGrant`、`AuditEntry` |
| 应用层 | `IdentityService`（bootstrap/login/用户/角色/访问密钥）、`GovernanceService`（资源授权）、`AuditService`（查询）、`AuthorizationEvaluator`（全局权限 + 资源授权） |
| 基础设施 | identity/governance/audit 三套 schema 与迁移、EF 存储实现、PBKDF2 密码哈希、JWT 签发、数据库禁用时的显式失败实现 |
| 管理 API | `/api/v1/auth/{bootstrap,login,me}`、`/api/v1/users`、`/api/v1/roles`、`/api/v1/grants`、`/api/v1/audit` |
| 强制点 | `RequirePermissionFilter`（401/403）、`AuditEndpointFilter`（成功/失败/被拒均记录，含前后数据、来源、TraceId） |
| 测试 | 单元 29、架构 6、集成 3（其中 1 个基于真实 PostgreSQL 的身份与审计全流程），全部通过 |
| 文档 | ADR-0013、CI 增加 PostgreSQL 服务与 `SINAN_TEST_DATABASE` |

验收结果（设计文档 Phase 2）：

1. **不同角色权限隔离**：viewer 角色访问身份管理接口返回 403；`Edit` 授权不蕴含 `Publish`（单元 + 集成测试）。
2. **未授权请求被拒绝**：未认证返回 401，权限不足返回 403。
3. **管理操作能够被审计**：审计包含 bootstrap、login、用户创建、角色分配以及被拒绝的请求。

## Phase 3 已交付

| 项 | 内容 |
| --- | --- |
| 领域模型 | `ConfigScope`（协议判别 + Apollo/Nacos 原样坐标）、`ConfigItem`、`ConfigVersion`、`ConfigRelease`、`ConfigReleaseHistory` |
| 应用层 | `ConfigService`（作用域、条目、草稿内容、发布、回滚、历史、缓存）、`IConfigChangeNotifier`、`IConfigCache`、`IConfigStore` |
| 基础设施 | `config` schema 五张表与迁移、`xmin` 乐观并发、进程内通知器与缓存、跨节点配置事件订阅（Redis） |
| 管理 API | `/api/v1/config/scopes/**`（作用域、条目、内容、发布、回滚、发布列表、历史），按 `config:view/edit/publish/rollback/delete` 与资源授权强制 |
| 测试 | 单元 39、架构 6、集成 7（含 4 个基于真实 PostgreSQL 的配置流程），全部通过 |
| 文档 | ADR-0014 |

验收结果（设计文档 Phase 3）：

1. **配置 CRUD**：作用域创建（重复返回 409）、条目增删改、草稿内容设置。
2. **版本管理**：每次发布生成不可变版本，版本号单调递增。
3. **发布和回滚**：发布生成 Release 与历史；回滚生成指向历史版本的新发布并记录 `Rollback`。
4. **事件通知**：发布写入 Outbox 事件（`configuration.published`）并即时通知进程内订阅者；跨节点通过 Redis 事件通道转发。
5. **数据持久化**：真实 PostgreSQL 19，迁移已应用（`config` schema）。
6. **并发访问**：两个并发更新同一作用域时，后者返回并发冲突（`xmin` 乐观并发）。

## Phase 4 已交付

| 项 | 内容 |
| --- | --- |
| 客户端端点 | `/services/config`（Meta）、`/configs/{appId}/{cluster}/{namespace}`、`/notifications/v2`、`/notifications`（v1），均提供 `/apollo/{env}` 前缀与默认环境根路径 |
| 语义实现 | 集群回退链、公共 namespace 解析与合并、灰度分支与规则（IP/label OR）、`releaseKey` 304、未知命名空间 404、先注册后检查的长轮询（1..90s 钳制） |
| 管理兼容子集 | apps、namespaces、items、releases（发布含灰度分支、latest、all、histories）、`PUT /releases/{id}/rollback`、branches（创建/列表/规则/放弃） |
| 领域扩展 | `ConfigScope.IsPublic`、`ConfigRelease.BranchName`、`ConfigGrayRule`（分支状态与规则匹配），迁移已应用 |
| 测试 | 单元 47、架构 6、集成 15（含 5 个 Apollo 协议测试与 3 个官方 SDK 测试），全部通过 |
| 文档 | ADR-0015、Apollo 兼容性矩阵更新 |

验收结果（设计文档 Phase 4）：

1. **官方 SDK 无需修改即可接入**：`Com.Ctrip.Framework.Apollo` 3.0.0 通过 ConfigServer 与 MetaServer 两种方式成功加载配置。
2. **核心功能通过集成测试**：发布后长轮询推送、回滚、按 label 命中灰度、集群回退、公共 namespace、304/404/400 语义。
3. **兼容性报告完整**：`docs/compatibility/apollo-compatibility-matrix.md` 标注已实测、部分支持、未实现与有意差异。

## Phase 5 已交付

| 项 | 内容 |
| --- | --- |
| 领域模型 | `ServiceDefinition`（命名空间/分组/服务名、服务级 ephemeral、健康保护阈值）、`ServiceInstance`（权重、启停、健康、集群、元数据、Nacos 风格实例 ID）、`InstanceChangeEvent` |
| 应用层 | `RegistryService`（服务 CRUD、实例注册/注销/心跳/更新、实例列表、服务发现）、`InstanceChangePublisher`、状态存储与通知端口 |
| 状态策略 | 临时实例：Redis（hash + 过期 sorted set）/内存实现，心跳只刷新 TTL；持久实例：PostgreSQL + 主动 TCP 健康探测，仅状态变化时写库（ADR-0016） |
| 事件与订阅 | 进程内按服务键通知器 + Outbox/Redis `registry` 事件通道（节点标识防回环）；过期清理与健康变化均发布变更 |
| 管理 API | `/api/v1/registry/services/**`（服务、实例注册/注销/心跳/更新、实例列表、发现），按 `registry:view/manage` 与命名空间资源授权强制 |
| 测试 | 单元 61、架构 6、集成 19（含 4 个 registry 流程），全部通过 |
| 文档 | ADR-0016 |

验收结果（设计文档 Phase 5）：

1. **实例注册 / 注销**：注册返回 201，注销后实例从发现结果消失。
2. **心跳续约**：仅续约的实例存活，未续约实例到期被清理。
3. **实例过期**：TTL 到期后由后台任务移除并发布 `Expired` 变更。
4. **服务发现**：发现排除禁用实例；持久实例经主动探测后转为健康。
5. **服务订阅与变更推送**：订阅者实时收到 `Registered` / `Deregistered` 变更。
6. **多节点状态同步**：状态存于共享 Redis，变更经事件通道广播；自动化多节点验证在 Phase 8。

## Phase 6 已交付

| 项 | 内容 |
| --- | --- |
| gRPC 表面 | unary `Request/request`（全部业务请求）+ 双向流 `BiRequestStream.requestBiStream`（SetupAck、服务端推送、客户端 ACK）；`metadata.type` 分派、JSON body、`Any.type_url` 留空 |
| 连接管理 | `ServerCheck` 分配连接 ID 并由客户端回传，连接注册表按该 ID 建键（ADR-0017）；连接关闭时清理其注册的临时实例 |
| 鉴权 | payload `metadata.headers` 与 HTTP query/header 的 `accessToken` / `Authorization: Bearer`；未认证返回与 Nacos 一致的失败语义 |
| 配置能力 | 查询、发布、删除、批量监听与 md5 比对、服务端 `ConfigChangeNotifyRequest` 推送（删除推送 `content=null`） |
| 命名能力 | 实例注册/注销/批量/持久实例、服务查询、服务列表、订阅与 `NotifySubscriberRequest` 推送 |
| HTTP Client API | `/nacos/v3/client/cs/config`、`/nacos/v3/client/ns/instance`（POST/DELETE、`heartBeat`、`/list`）、`/nacos/v3/auth/user/login`、`/nacos/v3/auth/user/admin` |
| 应用层扩展 | `ConfigService` 的 Nacos 读写与作用域删除、`IConfigStore` 移除能力、`IAccessTokenValidator`、`IConfigChangeNotifier.SubscribeAllAsync`、`IInstanceChangeNotifier.SubscribeAllAsync` |
| 宿主 | `SiNanWebHost.Build` 可复用宿主；`AddGrpc` + `MapGrpcService` + `MapNacosHttpEndpoints` |
| 测试 | 单元 61、架构 6、集成 26（含 8 项 Nacos：协议级 1、HTTP 3、真实 SDK 3、配置流程 1），全部通过；Release 构建 0 警告 |
| 文档 | ADR-0017、Nacos 兼容性矩阵实现状态、`nacos-grpc-protocol.md` 第 10 节实现补充 |

验收结果（设计文档 Phase 6）：

1. **Nacos 客户端无需修改即可接入**：RedNb.Nacos 2.3.0 在默认鉴权下完成建连、配置读写与实例注册。
2. **核心功能通过集成测试**：配置监听推送、服务订阅推送、实例注册/查询/注销、HTTP Client API 与鉴权端点。
3. **协议可脱离 SDK 验证**：协议级测试手工构造 gRPC 报文，验证 SetupAck 与服务端推送。
4. **兼容性报告完整**：`docs/compatibility/nacos-compatibility-matrix.md` 区分「与 Nacos 的一致性」与「SiNan 实现状态」，并标注 Fuzzy Watch、Admin API、Console API、AI Registry、CAS/加密、tag/beta 未实现。

实现中确认的三条协议细节（详见 ADR-0017 与 `docs/research/nacos-grpc-protocol.md` 第 10 节）：

- 连接必须按客户端回传的 `connectionId` 关联，而非 HTTP/2 传输 ID；
- 租户（`tenant`）与集群串（`clusters`）必须原样回显，否则客户端查不到本地缓存条目且静默丢弃通知；
- 客户端会因订阅响应触发一次初始事件，验证推送时不能只等待第一个事件。

## Phase 7 已交付

| 项 | 内容 |
| --- | --- |
| 前端工程 | `web/`：React 19、TypeScript、Vite 8、Ant Design 6、TanStack Query、Zustand、React Router 7、ECharts、Axios；路由级代码分割 |
| 页面 | 总览、配置管理（作用域列表 / 详情：配置项、全文内容、发布记录、变更历史、灰度分支、配置对比）、服务发现（服务 / 实例 / 服务发现视图）、统一治理（用户 / 角色 / 资源授权）、审计中心、可观测性、设置 |
| API 层 | `src/api/*` 类型化模块 + `types.ts` 契约镜像；统一错误文案；401 自动清理会话并跳转登录 |
| 权限 | 服务端强制；前端按 `/api/v1/auth/me` 隐藏导航、页面与操作；角色编辑器使用服务端权限目录 |
| 国际化 | 中英文词典（键由 `zh.ts` 推导，`en.ts` 类型约束）+ Ant Design 与 dayjs locale；语言与主题持久化 |
| 新增后端端点 | `GET /api/v1/overview`、`GET /api/v1/observability/summary`、`GET /api/v1/permissions`、`DELETE /api/v1/config/scopes/{id}` |
| 测试 | 单元 61、架构 6、集成 27（含 `PortalApiTests`）；前端 `npm run typecheck` + `npm run build` + Playwright 冒烟测试 |
| 文档 | ADR-0018、开发指南新增门户章节 |

验收结果（设计文档 Phase 7）：

1. **前后端接口完整**：Portal 所需的总览、可观测性、权限目录与作用域删除端点已补齐并有集成测试。
2. **权限控制正常**：匿名访问返回 401；无权限账号的总览只返回可见域（计数为 0、列表为空），页面与按钮按权限隐藏。
3. **核心功能可通过 UI 操作**：Playwright 冒烟测试完成登录、新建 Nacos 作用域、打开作用域详情、新建服务、注册实例，并渲染治理 / 审计 / 可观测性 / 设置页面，全程无页面错误。
4. **页面具备基本可用性**：响应式侧边栏、加载 / 错误 / 空态、表格分页、详情抽屉与二次确认。

端到端测试捕获并修复的真实缺陷：`ObservabilityOptions` 未在 DI 中绑定，导致可观测性页面的 OpenObserve 地址为空。

## Phase 8 已交付

| 项 | 内容 |
| --- | --- |
| 镜像 | `deploy/docker/Dockerfile`（webapi / worker 双目标）、`deploy/docker/Dockerfile.portal`（Node 构建 + nginx）、`.dockerignore` |
| Docker Compose | 根 compose 增加 `app` profile：webapi、webapi2（多节点验证用）、worker、portal |
| Helm Chart | `deploy/helm/sinan`：Deployment、Service、ConfigMap、Secret、ServiceAccount、Role/RoleBinding、HPA、PDB、探针、资源请求与限制、迁移 Job、Ingress；`values-multi-node.yaml` |
| 迁移 | `SiNan.Worker --migrate` 一次性入口；Chart 以 `pre-install`/`pre-upgrade` hook 运行，API 副本关闭启动迁移 |
| 安全基线 | 非 root、只读根文件系统、丢弃全部 capability、仅 `/tmp` 为 emptyDir |
| 运维文档 | `docs/operations/operations-guide.md`（安装、升级、回滚、备份恢复、故障排查、扩缩容、配置迁移、数据迁移、安全配置） |
| 测试 | 单元 61、架构 6、集成 28（含长轮询回归测试），Release 构建 0 警告 |
| 文档 | ADR-0019 |

验收结果（设计文档 Phase 8）：

1. **镜像与编排**：`docker build` 成功（webapi、portal；worker 同一 Dockerfile）；Chart 通过 `helm lint`，`helm template` 渲染出全部要求对象，多节点 values 额外渲染 HPA。
2. **多节点工作正常**：Docker Compose 双 API 节点同时启动并完成迁移；节点 B 的长轮询被节点 A 的发布唤醒（`notificationId` 递增）。
3. **Kubernetes 部署成功**：在本地 kind 双节点集群安装 Chart，迁移 Job 完成，webapi/worker/portal 全部 Ready，门户反代与 `/health/ready` 正常。
4. **节点扩缩容正常**：webapi 扩容到 3 副本并全部 Ready；Pod 按 `topologySpreadConstraints` 分布到两个节点。
5. **节点故障恢复正常**：排空一个节点后，全部 Pod 重新调度到存活节点并恢复 Ready，服务与就绪探针恢复正常。

K8s 验证中发现并修复了两个 Chart 缺陷：迁移 Job 作为 pre-install hook 引用了尚未创建的 ServiceAccount 与 ConfigMap/Secret；
门户容器丢弃全部 capability 后 nginx 入口脚本无法 chown 缓存目录。两者均已修复并重新验证。

HPA 自动扩缩未验证：kind 集群无法拉取 metrics-server 镜像。手动扩缩容已验证。

多节点验证中发现并修复了两个真实缺陷（详见 ADR-0019）：

- 跨节点配置事件只携带协议键，Apollo 监听使用内部键 → 跨节点长轮询永不唤醒；修复为载荷携带全部路由键并逐键通知。
- 长轮询请求内复用已跟踪实体 → 收到通知后仍判定无变更；修复为通过新作用域重新查询（v1/v2 均已修复）。

两者均有回归测试。

## Phase 9 已交付

| 项 | 内容 |
| --- | --- |
| MCP Server | `ModelContextProtocol.AspNetCore 2.5.0`（.NET 11 已验证），Streamable HTTP，挂在 `/mcp` 并要求 Bearer 令牌 |
| 只读工具 | `get_application`、`list_namespaces`、`get_config`、`get_config_history`、`compare_config`、`list_services`、`get_service`、`list_instances`、`get_instance_health`、`get_service_subscriptions`、`get_recent_changes`、`get_platform_health` |
| 受控写工具 | `update_config`、`publish_config`、`rollback_config`、`register_instance`、`deregister_instance`——只创建审批请求，不改变状态 |
| 工具护栏 | `McpToolGuard`：认证 → 资源级授权 → 审计 → 执行；拒绝与失败同样审计 |
| 审批流程 | `ApprovalRequest` 聚合、迁移、`ApprovalService`、`ApprovalExecutor`、`/api/v1/approvals`；四眼原则，批准时仍校验权限 |
| 分析 | `PlatformAnalysisService`：配置分析、服务分析、风险识别；`/api/v1/analysis/{configuration,services,risks}` |
| AI 助手 | `/api/v1/assistant/{analysis,ask}`（确定性分析 + 可选模型总结）+ Portal「AI 助手」页面 |
| 测试 | 单元 65、架构 6、集成 40（含 `McpToolTests`、`ApprovalFlowTests` 与 8 项 Testcontainers 用例），Release 构建 0 警告 |
| 文档 | ADR-0020 |

验收结果（设计文档 Phase 9）：

1. **MCP 工具可以正常调用**：认证客户端可列出并调用只读工具，返回真实数据。
2. **权限控制有效**：匿名访问 `/mcp` 被拒绝；无权限账号调用工具返回 `ok=false` 且拒绝被审计。
3. **审计完整**：`mcp.list_namespaces`、`mcp.publish_config` 等操作与被拒记录都写入审计。
4. **写操作具备安全保护**：写工具只产生 `Pending` 审批且**未发布**；自批准被拒绝；第二人批准后恰好执行一次；拒绝不执行。

已知边界：`get_service_subscriptions` 无法实现（订阅为连接绑定的内存状态，无对外 API），工具显式返回不支持说明。

## Phase 9 之后的增强

| 项 | 内容 |
| --- | --- |
| 平台级 Trace 埋点 | 活动源 `SiNan.Platform`，覆盖配置、注册中心、审批、Nacos gRPC、Apollo 长轮询与 MCP 工具；显式 `Ok`/`Error` 状态（ADR-0021） |
| 可观测性 instrumentation | gRPC Client、SqlClient、Entity Framework Core、Npgsql、Process（ADR-0022） |
| Testcontainers 集成测试 | 8 项基于真实 Redis 容器的用例：临时实例存储、事件通道隔离、TTL 端到端过期、跨节点 Apollo 长轮询 / 注册中心订阅 / Nacos gRPC 推送、节点不重复收到自身事件 |
| 验收报告 | `docs/acceptance/acceptance-report.md`（含 18 张截图与 3 份终端证据） |

跨节点行为此前只由 Docker Compose 脚本验证，现已自动化为 `tests/SiNan.IntegrationTests/Containers` 下的集成测试；
缺少 `SINAN_TEST_DATABASE` 或 Docker 端点时自动跳过。

## 未开始

无。设计文档 Phase 0–9 已全部交付。

## 下一步

后续迭代：Kubernetes 运行时验证、外部配置数据导入、镜像流水线、订阅关系视图（见 `docs/project/technical-debt.md`）。
