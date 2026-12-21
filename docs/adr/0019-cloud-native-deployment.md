# ADR-0019：Cloud Native 部署（镜像、Helm、迁移 Job 与多节点）

- 状态：已接受（Phase 8）
- 日期：2026-12-21

## 背景

Phase 8 要求提供 Docker 镜像、Docker Compose、Kubernetes 清单、Helm Chart、多节点部署、HPA、PDB、
健康检查与升级/回滚能力（设计文档 13.1–13.4）。

## 决策

1. **一个 Dockerfile，多目标**：`deploy/docker/Dockerfile` 在同一还原层上构建 `webapi` 与 `worker`；
   门户使用 `deploy/docker/Dockerfile.portal`（Node 构建 + nginx）。
2. **门户与 API 同源**：nginx 托管 `web/dist` 并反代 `/api`、`/health`，上游通过环境变量
   `SINAN_API_UPSTREAM` 注入（官方 nginx 镜像的 envsubst 模板机制），因此换上游无需重建镜像。
3. **容器安全基线**：非 root（uid 1654）、只读根文件系统、丢弃全部 capability、仅 `/tmp` 为 `emptyDir`；
   nginx 需要可写缓存目录，因此门户使用单独的 securityContext。
4. **迁移作为独立 Job**：`SiNan.Worker --migrate` 应用迁移后退出，Chart 以 `pre-install`/`pre-upgrade`
   hook 运行；API 副本统一 `Infrastructure:Database:MigrateOnStartup=false`，避免多副本并发迁移。
5. **Helm Chart 为主要交付**（`deploy/helm/sinan`）：覆盖设计文档 13.2 要求的全部对象
   （Deployment、Service、ConfigMap、Secret、ServiceAccount、RBAC、HPA、PDB、探针、资源请求与限制），
   并支持 13.3 的单节点/多节点、独立 Worker、独立 Web/API、外部 PostgreSQL/Redis、自定义资源限制与副本数。
6. **不内置有状态组件**：Chart 期望外部 PostgreSQL 与 Redis；SiNan 自身不在本地文件系统保存状态。
7. **可观测性后端为 OpenObserve**（用户明确要求，ADR-0012）：不部署设计文档 13.1 提到的 Prometheus 与 Grafana，
   指标、日志、Trace 统一经 OTLP 进入 OpenObserve。

## 多节点验证中发现并修复的两个缺陷

用 Docker Compose 启动两个 API 节点后做跨节点验证，暴露了两个真实缺陷：

1. **跨节点配置事件只携带协议键**：Outbox 载荷只有 `scope.NotificationKey`（Apollo 为协议键），
   而 Apollo 长轮询订阅的是环境前缀的**内部键**，导致「在节点 A 发布、节点 B 的长轮询」永远不会被唤醒。
   修复：载荷增加 `notificationKeys`（`ConfigScope.GetNotificationKeys()`），
   `ConfigurationEventSubscriberHostedService` 对每个键各发一次通知。
2. **长轮询请求内读到过期实体**：长轮询的生命周期远长于普通请求，请求作用域的 `SiNanDbContext`
   已跟踪该作用域实体，重新查询会返回**已跟踪的旧实例**，因此即使收到通知也判定为「无变更」，
   客户端只能等到超时（304）。修复：长轮询收到通知后通过 `IServiceScopeFactory` 创建**新作用域**重新查询
   （v1 与 v2 端点均已修复）。

两个缺陷都已补充回归测试（`ApolloProtocolTests.Long_poll_wakes_on_a_publish_that_happens_after_the_poll_started`）。

## 后果

- 正面：镜像可构建、Chart 可 lint 与渲染、多节点行为（共享状态 + 跨节点通知）已实测。
- 正面：Kubernetes 运行时验证已在本地 kind 双节点集群完成（部署、扩容、节点排空与故障恢复）。
- 负面：迁移是前向的，回滚应用镜像不能回滚数据库结构，升级前必须备份（已写入运维指南）。

## Kubernetes 验证中发现并修复的两个 Chart 缺陷

1. **pre-install hook 引用了尚未创建的资源**：迁移 Job 作为 `pre-install`/`pre-upgrade` hook 运行，
   但它引用了 release 的 ServiceAccount、ConfigMap 与 Secret，而 Helm 在 hook 之后才创建它们，
   导致 Job 一直 `CreateContainerConfigError`。修复：迁移 Job 不使用 release ServiceAccount
   （`automountServiceAccountToken: false`），并直接从 values 注入最小配置（仅数据库连接串）。
2. **门户容器丢弃全部 capability 后无法启动**：nginx 官方入口脚本需要 `CHOWN`、`SETUID`、`SETGID`
   来准备缓存目录并降权。修复：为门户容器单独补回这三个 capability。

## 验证证据

- `docker build` 成功：`sinan-webapi`、`sinan-portal`（Worker 目标同一 Dockerfile）。
- `helm lint` 通过；`helm template` 渲染出 ConfigMap、Secret、ServiceAccount、Role、RoleBinding、
  3 个 Deployment、2 个 Service、PDB、迁移 Job；`values-multi-node.yaml` 额外渲染 HPA（3–8 副本）。
- Docker Compose 双节点：两个 API 节点同时启动并完成迁移；跨节点发布后节点 B 的长轮询返回 200 且 `notificationId` 递增。
- kind 双节点集群：Chart 安装成功，迁移 Job `Completed`，webapi/worker/portal 全部 Ready；
  门户反代 `/api/v1/platform/info` 正常，`/health/ready` 返回 `Healthy`。
- 扩缩容与故障恢复：webapi 扩容到 3 副本并按 `topologySpreadConstraints` 分布到两个节点；
  排空一个节点后全部 Pod 重新调度到存活节点并恢复 Ready，服务与就绪探针恢复正常。
- HPA 未验证：kind 集群无法拉取 metrics-server 镜像（已知问题 K1）。
- 后端测试：单元 61、架构 6、集成 28，全部通过；Release 构建 0 警告。
