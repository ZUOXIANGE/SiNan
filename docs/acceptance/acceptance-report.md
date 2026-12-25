# SiNan（司南）项目验收报告

- 报告日期：2026-12-21
- 需求来源：初始设计文档（已移除；阶段范围与验收结论见本报告与 `docs/project/implementation-plan.md`）
- 项目目标：打造一个基于现代 .NET 技术栈的统一配置管理和服务注册发现平台，兼容 Apollo 和 Nacos 生态，
  帮助企业逐步整合现有配置中心、服务注册发现系统以及相关基础设施。
- 结论：**设计文档 Phase 0–9 全部交付，各阶段验收标准均已验证通过**；已知缺口与有意偏离见第 9 章。

---

## 1. 验收环境

| 项 | 值 |
| --- | --- |
| .NET SDK | 11.0.101（`global.json` 固定，`rollForward: latestFeature`） |
| 数据库 / 缓存 | PostgreSQL 19.0、Redis 8.12.2 |
| 可观测后端 | OpenObserve v1.2.0（OTLP/HTTP，指标、日志、Trace 统一接入） |
| 前端 | React 19、Ant Design 6、Vite 8、TypeScript 7、TanStack Query、Zustand、ECharts |
| MCP | ModelContextProtocol 2.5.0（已在 .NET 11 上验证） |
| Kubernetes | kind v0.30.0，Kubernetes v1.34.0，双节点 |
| Helm | v3.16.3 |
| 浏览器自动化 | Playwright（驱动本机 Chrome） |

## 2. 交付物总览

仓库共 16 次提交，按设计文档阶段划分：

| 提交 | 内容 |
| --- | --- |
| `e0d9a59` | Phase 0：协议调研、真实验证、ADR、兼容性矩阵 |
| `2806e1a` | Phase 1：解决方案骨架、基础设施、Outbox、OpenObserve 可观测性 |
| `db87798` | Phase 2：Identity、Governance、RBAC、审计 |
| `55e87d6` | Phase 3：Configuration 领域 |
| `42338c5` | Phase 4：Apollo 兼容（官方 SDK 零改动实测） |
| `54251e4` | Phase 5：Registry 领域 |
| `5fa4d5d` | Phase 6：Nacos 兼容（RedNb.Nacos 零改动实测） |
| `1e33f3c` | Phase 7a：门户所需管理 API |
| `cf1912c` | Phase 7：Web Portal |
| `d4c64ad` | Phase 8：镜像、Helm Chart、多节点验证 |
| `b5f374d` | Phase 9a：审批流 |
| `f06f84c` | Phase 9：MCP Server、确定性分析、AI 助手 |
| `e4186ca` | OpenAPI 文档、数据库设计文档、修复偶发测试 |
| `4b92b9d` | 修复容器健康检查 |
| `b0e4fc7` | Kubernetes 集群验证与两个 Chart 缺陷修复 |
| `4b710d9` | 平台级 Trace 埋点与验收报告刷新 |

## 3. 测试结果

```
单元测试   65 通过 / 0 失败
架构测试    6 通过 / 0 失败
集成测试   40 通过 / 0 失败
Release 构建 0 警告 0 错误
```

完整输出见 [evidence/test-results.txt](evidence/test-results.txt)。

其中 8 项集成测试基于 **Testcontainers** 启动真实 Redis，与 PostgreSQL 一起构成双节点共享状态：
Redis 临时实例存储（写入/续约/过期扫描/移除）、配置与注册中心事件通道隔离、
临时实例 TTL 端到端过期，以及三项跨节点验证（Apollo 长轮询、注册中心订阅、Nacos gRPC 推送）
和「节点不会重复收到自己的事件」。这些用例在缺少 `SINAN_TEST_DATABASE` 或 Docker 端点时自动跳过。

架构测试强制：适配器不得引用 `SiNan.Infrastructure`；Apollo 与 Nacos 适配器互不引用；
`src` 不得引用 RedNb.Nacos / Com.Ctrip.Framework.Apollo（仅测试工程可用）。

前端：`npm run typecheck`（strict + `noUnusedLocals`）通过，`npm run build` 通过，
Playwright 端到端冒烟测试通过。

---

## 4. 分阶段验收

### Phase 0：技术调研和可行性验证

调研文档位于 `docs/research/`（Apollo / Nacos 协议、SDK 行为、鉴权、数据库、.NET 11 兼容性等），
并用真实容器做过验证：

| 验证工程 | 结果 |
| --- | --- |
| `tests/verification/rednb-nacos-probe`（RedNb.Nacos 2.3.0 → Nacos 3.3.1） | 15 pass / 0 fail |
| `tests/verification/apollo-net-probe`（官方 Apollo .NET SDK 3.0.0 → Apollo 3.1.0） | 5 pass / 0 fail |

### Phase 1：项目基础设施

模块化单体 + Worker；EF Core 11 + Npgsql + PostgreSQL 19、Redis 8、Outbox + 事件总线；
健康检查与可开关依赖；OpenTelemetry（traces/metrics）+ Serilog OTLP（logs）统一进入 OpenObserve。

### Phase 2：Identity 和 Governance

领域模型、应用层、基础设施、管理 API、强制点与审计。验收：

1. 不同角色权限隔离：viewer 访问身份管理返回 403；`Edit` 授权不蕴含 `Publish`。
2. 未授权请求被拒绝：未认证 401，权限不足 403。
3. 管理操作能够被审计：含 bootstrap、login、用户创建、角色分配与被拒绝的请求。

### Phase 3：Configuration Domain

验收（设计文档 Phase 3）：配置 CRUD、版本管理（单调递增、不可变）、发布与回滚、事件通知、
真实 PostgreSQL 持久化、并发冲突（`xmin` 乐观锁）——均由集成测试覆盖。

### Phase 4：Apollo Compatibility

验收：**官方 SDK 无需修改即可接入**。`Com.Ctrip.Framework.Apollo` 3.0.0 通过 ConfigServer 与 MetaServer
两种方式加载配置；核心功能（长轮询推送、回滚、灰度、集群回退、公共 namespace、304/404/400）通过集成测试。

### Phase 5：Registry Domain

验收：实例注册/注销、心跳续约、TTL 过期清理、服务发现（排除禁用实例）、
持久实例主动健康探测、订阅与变更推送。

### Phase 6：Nacos Compatibility

验收：**Nacos 客户端无需修改即可接入**。RedNb.Nacos 2.3.0 在默认鉴权下完成建连、配置读写、
配置监听推送、服务订阅推送、实例注册与注销。协议级测试手工构造 gRPC 报文独立验证服务端行为。

实现中确认的三条协议细节记录在 [ADR-0017](../adr/0017-nacos-adapter-design.md)：
连接按客户端回传的 `connectionId` 关联；租户与集群串必须原样回显；客户端会因订阅响应触发一次初始事件。

### Phase 7：Web Portal

验收：前后端接口完整、权限控制正常、核心功能可通过 UI 操作、页面具备基本可用性。

端到端冒烟测试完成：登录 → 新建 Nacos 作用域 → 打开作用域详情 → 新建服务 → 注册实例 →
治理 / 审计 / 可观测性 / AI 助手 / 设置页面渲染，全程无页面错误。

![登录](screenshots/01-login.png)

![总览](screenshots/02-overview.png)

![配置管理](screenshots/03-configuration.png)

![作用域详情](screenshots/04-scope-detail.png)

![发布记录](screenshots/04b-scope-releases.png)

![服务发现](screenshots/05-discovery.png)

![服务详情与实例](screenshots/06-service-detail.png)

![统一治理](screenshots/07-governance.png)

![审计中心](screenshots/08-audit.png)

![可观测性](screenshots/09-observability.png)

![AI 助手](screenshots/10-assistant.png)

![设置](screenshots/11-settings.png)

响应式与主题：

![深色主题](screenshots/12-dark-theme.png)

![移动端](screenshots/13-mobile.png)

### Phase 8：Cloud Native

验收（设计文档 Phase 8）：Kubernetes 部署成功、多节点工作正常、节点扩缩容正常、节点故障恢复正常。

**镜像**：`deploy/docker/Dockerfile`（webapi / worker 双目标）、`deploy/docker/Dockerfile.portal`
（Node 构建 + nginx），非 root、只读根文件系统、仅 `/tmp` 为 `emptyDir`。

**Helm Chart**：`deploy/helm/sinan`，提供 Deployment、Service、ConfigMap、Secret、ServiceAccount、
Role/RoleBinding、HPA、PDB、就绪与存活探针、资源请求与限制、迁移 Job、Ingress；
`values-multi-node.yaml` 提供多节点示例。

**Kubernetes 实测**（kind 双节点集群，完整输出见 [evidence/kubernetes.txt](evidence/kubernetes.txt)）：

- 安装成功：迁移 Job `Completed`，webapi / worker / portal 全部 Ready。
- 扩容：webapi 扩容到 3 副本并按 `topologySpreadConstraints` 分布到两个节点。
- 节点故障恢复：排空一个节点后，全部 Pod 重新调度到存活节点并恢复 Ready。
- Pod 故障恢复：删除一个 API Pod 后新 Pod 12 秒内就绪，Deployment 保持 3/3。
- 就绪探针：`/health/ready` 返回 `Healthy`。

**多节点功能实测**（Docker Compose 双 API 节点，输出见 [evidence/cross-node.txt](evidence/cross-node.txt)）：
在节点 A 发布后，节点 B 的长轮询被唤醒并返回递增的 `notificationId`。

多节点验证中发现并修复了两个真实缺陷（[ADR-0019](../adr/0019-cloud-native-deployment.md)）：
跨节点配置事件只携带协议键；长轮询请求内复用已跟踪实体导致看不到新版本。两者均有回归测试。

K8s 验证中修复了两个 Chart 缺陷：迁移 hook 引用了尚未创建的资源；门户容器丢弃全部 capability 后 nginx 无法启动。

### Phase 9：MCP、AI 和高级能力

验收（设计文档 Phase 9）：MCP 工具可以正常调用、权限控制有效、审计完整、写操作具备安全保护。

**MCP Server**：`/mcp`（Streamable HTTP，要求 Bearer 令牌），12 个只读工具 + 5 个受控写工具。
每个工具经 `McpToolGuard`：认证 → 资源级授权 → 审计 → 执行。

**受控写操作**：写工具只创建审批请求（返回 `approvalId` 与 `status=Pending`），不改变状态；
由第二个人在 `POST /api/v1/approvals/{id}/approve` 批准后才执行。请求人不能自批准，已决定的请求不可再决定，
批准时仍校验批准人是否持有该操作所需权限。

**分析**：`PlatformAnalysisService` 产出配置 / 服务 / 风险三类可复现发现项（规则码 + 级别 + 说明）。

**AI 助手**：先返回确定性分析；配置 OpenAI 兼容端点后附加模型总结，模型不可达时自动降级。

集成测试覆盖：匿名访问 `/mcp` 被拒；认证客户端可列出并调用工具；写工具只产生审批且未发布；
每次调用与每次拒绝都写入审计。

---

## 5. 可观测性证据（OpenObserve）

按要求，指标、日志、Trace 三类信号统一经 OTLP 进入 OpenObserve。

![OpenObserve 首页](screenshots/20-openobserve-home.png)

日志（`SiNan.WebApi` / `SiNan.Worker`，含 `HTTP GET /health/ready responded 200`）：

![OpenObserve 日志](screenshots/21-openobserve-logs.png)

指标（共 98 个指标名，含 `aspnetcore_*`、`dotnet_*`、`kestrel_*`、`http_server`，
以及进程指标 `process_cpu_time` / `process_memory_usage` / `process_thread_count`
与数据库连接池指标 `db_client_connection_count` / `db_client_operation_duration`）：

![OpenObserve 指标](screenshots/22-openobserve-metrics.png)

数据库与进程维度来自 [ADR-0022](../adr/0022-observability-instrumentation.md) 注册的
Entity Framework Core、Npgsql、Process 与 gRPC Client instrumentation。

Trace（`SiNan.WebApi` 的 `GET /health/ready` span）：

![OpenObserve Trace](screenshots/23-openobserve-traces.png)

平台级 span 树（`POST /api/v1/config/scopes/{id}/publish` 的完整瀑布流：HTTP 根 span 下嵌套
平台 `config.publish` span，以及 Entity Framework Core 与 Npgsql 产生的数据库 span，共 20 个 span）：

![OpenObserve 平台 span 树](screenshots/25-openobserve-platform-spans.png)

数据库 span 详情（Npgsql instrumentation 携带 `db_query_text`、`db_npgsql_data_source` 等属性，
OpenObserve 识别为数据库 span 并提供 Database 页签）：

![OpenObserve 数据库 span](screenshots/24-openobserve-db-span.png)

Trace 埋点范围与约定见 [ADR-0021](../adr/0021-platform-tracing.md)：平台活动源 `SiNan.Platform`，
覆盖配置、注册中心、审批、Nacos gRPC、Apollo 长轮询与 MCP 工具；
业务失败与异常统一标记为 `Error` 并带错误信息，因此可直接筛选失败操作。

---

## 6. 协议兼容性摘要

完整矩阵见 [nacos-compatibility-matrix.md](../compatibility/nacos-compatibility-matrix.md) 与
[apollo-compatibility-matrix.md](../compatibility/apollo-compatibility-matrix.md)。

| 能力 | 状态 |
| --- | --- |
| Apollo 官方 SDK 接入 | 已实测（零改动） |
| Nacos gRPC（unary + 双向流） | 已实现 + 已实测（RedNb.Nacos 2.3.0） |
| Nacos HTTP Client API、鉴权端点 | 已实现 + 已实测 |
| 配置监听推送、服务订阅推送 | 已实现 + 已实测 |
| Nacos Fuzzy Watch / Admin API / Console API / AI Registry | 未实现（首版范围外） |
| CAS、加密配置、tag/beta | 未实现（首版范围外） |

---

## 7. 文档交付

| 类别 | 位置 |
| --- | --- |
| README | `README.md` |
| 架构 | `docs/architecture/system-architecture.md`、`docs/architecture/database-design.md` |
| 架构决策 | `docs/adr/`（ADR-0001 ~ ADR-0021） |
| 架构决策 | `docs/adr/`（ADR-0001 ~ ADR-0022） |
| 可观测性 instrumentation | 见 [ADR-0022](../adr/0022-observability-instrumentation.md) |
| API 文档 | OpenAPI：`/openapi/v1.json` |
| 兼容性矩阵 | `docs/compatibility/`、`docs/project/compatibility-matrix.md` |
| 部署指南 | `deploy/helm/sinan/`、`docker-compose.yml` |
| 运维指南 | `docs/operations/operations-guide.md` |
| 开发指南 | `docs/development/getting-started.md` |
| 故障排查 | 运维指南第 6 节 |

---

## 8. 复现方式

```powershell
# 后端测试（需要 PostgreSQL）
$env:SINAN_TEST_DATABASE='Host=127.0.0.1;Port=5432;Database=postgres;Username=sinan;Password=sinan'
dotnet test SiNan.slnx -c Release

# 门户
cd web; npm install; npm run typecheck; npm run build

# 端到端与截图（需要宿主与门户运行）
$env:PORTAL_URL='http://127.0.0.1:5174'; npx playwright test

# Kubernetes
kind create cluster --name sinan --config deploy/verify/kind-multi.yaml
kind load docker-image sinan-webapi:dev sinan-worker:dev sinan-portal:dev postgres:19.0 redis:8.12.2 --name sinan
kubectl apply -f deploy/verify/k8s-deps.yaml
helm install sinan deploy/helm/sinan --namespace sinan --set webapi.replicaCount=3 `
  --set image.webapi.tag=dev --set image.worker.tag=dev --set image.portal.tag=dev `
  --set image.webapi.pullPolicy=Never --set image.worker.pullPolicy=Never --set image.portal.pullPolicy=Never `
  --set jwt.signingKey=<key> `
  --set postgresql.connectionString='Host=postgres;Port=5432;Database=sinan;Username=sinan;Password=sinan' `
  --set redis.connectionString='redis:6379'

# 多节点长轮询验证（需要两个 API 节点）
powershell -File deploy/verify/cross-node.ps1
```

---

## 9. 已知缺口与有意偏离

| 项 | 说明 |
| --- | --- |
| HPA 自动扩缩未验证 | kind 集群无法拉取 metrics-server 镜像；Chart 中的 HPA 已渲染验证，手动扩缩容与故障恢复已实测 |
| Prometheus 指标端点未提供 | **按用户明确要求**，指标、日志、Trace 统一进 OpenObserve（ADR-0012）；与设计文档 13.1 的 Prometheus/Grafana 有意偏离 |
| 订阅关系视图按节点展示 | 订阅与连接绑定，门户可观测性页展示本节点 `GET /api/v1/registry/subscriptions` 快照；多节点部署需分别查看各节点 |
| 性能基线为单机开发机实测 | 12.6 八场景（QPS/P50/P95/P99/CPU/Memory/GC/DB 连接/Redis 吞吐/错误率）基线见 [load-test-baseline.md](./load-test-baseline.md)；生产 SLA 需同规格隔离环境复测 |
| Nacos Fuzzy Watch / Admin / Console / AI Registry / CAS / 加密 / tag-beta | 设计文档首版范围外，已在兼容性矩阵标注 |

完整清单见 [known-issues.md](../project/known-issues.md) 与 [technical-debt.md](../project/technical-debt.md)。

---

## 10. 证据文件索引

| 文件 | 内容 |
| --- | --- |
| `screenshots/01-13*.png` | 门户各页面、深色主题与移动端 |
| `screenshots/20-23*.png` | OpenObserve 首页、日志、指标、Trace |
| `screenshots/24-openobserve-db-span.png` | Npgsql 数据库 span 详情 |
| `screenshots/25-openobserve-platform-spans.png` | 发布流程的完整 span 瀑布流 |
| `evidence/test-results.txt` | 后端单元 / 架构 / 集成测试完整输出 |
| `load-test-baseline.md` | 12.6 八场景压测基线（由 `tests/SiNan.LoadTests` 实测生成） |
| `evidence/cross-node.txt` | 双节点长轮询（本节点与跨节点）验证输出 |
| `evidence/kubernetes.txt` | kind 集群节点、Helm 发布、Deployment、Pod、故障恢复与就绪探针 |

截图由 `web/e2e/screenshots.spec.ts` 与 `web/e2e/openobserve.spec.ts` 自动生成，可重复采集。
