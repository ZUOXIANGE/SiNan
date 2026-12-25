# SiNan 运维指南

本文覆盖设计文档 13.4 要求的安装、升级、回滚、备份恢复、故障排查、扩缩容、配置迁移、数据迁移与安全配置。

## 0. 组件与端口

| 组件 | 镜像 | 端口 | 说明 |
| --- | --- | --- | --- |
| Web/API | `sinan-webapi` | 8080 | 管理 API、Apollo 兼容端点、Nacos HTTP 端点、Nacos gRPC（`端口 + 1000`） |
| Worker | `sinan-worker` | 无 | Outbox 派发、临时实例过期清理、持久实例健康探测 |
| Portal | `sinan-portal` | 8080 | nginx 托管前端并反向代理 `/api`、`/health` |

探针：`GET /health/live`（进程存活）与 `GET /health/ready`（PostgreSQL、Redis）。

## 1. 构建镜像

```bash
docker build -f deploy/docker/Dockerfile --target webapi -t sinan-webapi:1.0.0 .
docker build -f deploy/docker/Dockerfile --target worker -t sinan-worker:1.0.0 .
docker build -f deploy/docker/Dockerfile.portal --target portal -t sinan-portal:1.0.0 .
```

镜像以非 root 用户（uid 1654）运行；Web/API 与 Worker 使用只读根文件系统，仅 `/tmp` 为 `emptyDir`。

CI 通过 `.github/workflows/images.yml` 构建并推送 `ghcr.io/<owner>/<repo>/{webapi,worker,portal}`，同时上传 `digest-<name>` 制品。生产部署应使用固定的 `@sha256:...` digest（取制品中 `artifacts/digests.txt` 的值），避免标签漂移：

```bash
# 固定到 CI 推送的不可变 digest（示例：sha256:abcd...）
helm upgrade --install sinan deploy/helm/sinan \
  --set image.webapi.repository=ghcr.io/<owner>/<repo>/webapi \
  --set image.worker.repository=ghcr.io/<owner>/<repo>/worker \
  --set image.portal.repository=ghcr.io/<owner>/<repo>/portal \
  --set image.webapi.tag="sha256:<digest>" \
  --set image.worker.tag="sha256:<digest>" \
  --set image.portal.tag="sha256:<digest>"
```



## 2. 安装

### 2.1 Kubernetes（Helm）

```bash
helm install sinan deploy/helm/sinan \
  --namespace sinan --create-namespace \
  --set jwt.signingKey="$(openssl rand -base64 48)" \
  --set postgresql.connectionString="Host=<pg>;Port=5432;Database=sinan;Username=<user>;Password=<pwd>" \
  --set redis.connectionString="<redis>:6379"
```

单节点为默认值；多节点：

```bash
helm upgrade --install sinan deploy/helm/sinan \
  --namespace sinan -f deploy/helm/sinan/values-multi-node.yaml \
  --set jwt.signingKey="..." --set postgresql.connectionString="..." --set redis.connectionString="..."
```

Chart 提供：Deployment、Service、ConfigMap、Secret、ServiceAccount、Role/RoleBinding、HPA、PDB、
就绪与存活探针、资源请求与限制、迁移 Job（`pre-install`/`pre-upgrade` hook）。

可配置项见 `deploy/helm/sinan/values.yaml`：独立 Worker（`worker.enabled`）、独立 Web/API（`webapi.enabled`）、
外部 PostgreSQL/Redis 连接串、副本数、HPA 阈值、PDB、自定义资源限制、Ingress。

首次部署后创建管理员：

```bash
kubectl -n sinan port-forward svc/sinan-sinan-webapi 8080:8080
curl -X POST http://127.0.0.1:8080/api/v1/auth/bootstrap \
  -H "Content-Type: application/json" \
  -d '{"username":"root","password":"<strong-password>"}'
```

### 2.2 Docker Compose（开发）

```bash
docker compose up -d                      # PostgreSQL / Redis / OTel Collector / OpenObserve
docker compose --profile app up -d        # 追加 Web/API、Worker、Portal
```

- Web/API：`http://127.0.0.1:5080`（第二个节点 `5081`，用于多节点验证）
- Portal：`http://127.0.0.1:5173`

可观测性后端为 **OpenObserve**（`http://127.0.0.1:15080`）。设计文档 13.1 提到的 Prometheus 与 Grafana
由 OpenObserve 取代（ADR-0012，用户明确要求），三类信号统一经 OTLP 进入 OpenObserve。

## 3. 升级

```bash
helm upgrade sinan deploy/helm/sinan --namespace sinan -f my-values.yaml --set image.webapi.tag=1.1.0
```

升级流程：

1. `pre-upgrade` hook 运行 `SiNan.Worker --migrate`（Job），在滚动发布前应用数据库迁移。
2. Web/API 与 Portal 滚动更新（默认策略 `RollingUpdate`），就绪探针通过后才切流量。
3. Worker 独立滚动更新。

**必须先备份数据库再升级**（见第 5 节）。迁移是前向的，EF Core 不提供自动降级。

## 4. 回滚

应用回滚：

```bash
helm history sinan --namespace sinan
helm rollback sinan <REVISION> --namespace sinan
```

注意事项：

- 镜像回滚只回滚应用代码。若新版本已应用**破坏性**迁移，旧镜像可能无法读写新结构；
  因此升级前必须备份，必要时从备份恢复数据库。
- 若迁移是纯新增（新增表/列），旧镜像通常仍可运行。

## 5. 备份与恢复

PostgreSQL 是唯一需要备份的有状态组件（配置、发布历史、审计、持久实例）。

```bash
# 备份
kubectl -n sinan exec deploy/postgres -- pg_dump -U sinan -d sinan -Fc > sinan-$(date +%F).dump

# 恢复
kubectl -n sinan exec -i deploy/postgres -- pg_restore -U sinan -d sinan --clean --if-exists < sinan-2026-12-21.dump
```

Redis 只保存**临时实例**状态（TTL 心跳），不需要备份；Redis 故障时客户端会重新注册（已知问题 R1）。

## 6. 故障排查

| 现象 | 排查 |
| --- | --- |
| `/health/ready` 返回 503 | 检查 PostgreSQL / Redis 连通性与凭据；`kubectl describe pod` 查看探针事件 |
| 迁移 Job 失败 | `kubectl logs job/sinan-sinan-migrate`；常见原因是数据库不可达或并发迁移 |
| Apollo 客户端收不到变更 | 确认长轮询端点可达；跨节点依赖 Redis 事件通道；查看节点日志中的 `Subscribed to configuration events` |
| Nacos 客户端连不上 gRPC | gRPC 端口 = 服务端口 + 1000，需同时放行；仅 HTTP/2（h2c） |
| 客户端读到旧配置 | 读后写存在可见性窗口；确认 `Infrastructure:Database:MigrateOnStartup=false` 且迁移 Job 已成功 |
| Portal 报 401 | 令牌过期或用户被禁用；权限与资源授权每次请求实时评估 |

## 7. 扩容与缩容

```bash
# 手动
kubectl -n sinan scale deploy/sinan-sinan-webapi --replicas=4

# 自动（HPA，已在 values-multi-node.yaml 中启用）
kubectl -n sinan get hpa
```

- Web/API 可水平扩展：状态在 PostgreSQL/Redis，跨节点变更通过 Redis 事件通道传播。
- PDB 保证滚动更新与节点排空时至少保留 `minAvailable` 个 API 副本。
- Worker 通常 1 个即可；Outbox 派发与过期清理是幂等的。
- 缩容时连接会被关闭，客户端会重连并重新监听/订阅（订阅为连接绑定的内存状态）。

## 8. 配置迁移

SiNan **不会自动导入**现有 Apollo / Nacos 数据。迁移方式：

1. 在 Portal 或通过管理 API 创建对应协议的作用域（Apollo：`appId/environment/cluster/namespace`；Nacos：`namespaceId/group/dataId`）。
2. 写入条目或全文内容，发布。
3. 将客户端的 Config Server / Nacos Server 地址切换到 SiNan，**客户端无需改代码**（Phase 4/6 已实测）。

灰度切换建议：先切只读流量验证，再切写流量。

## 9. 数据迁移

- 平台自身：`dotnet dotnet-ef database update --project src/SiNan.Infrastructure`（生产由 Helm 迁移 Job 执行）。
- 外部数据导入（Apollo MySQL / Nacos 配置）**未实现**，需按第 8 节通过 API 迁移。

## 10. 安全配置

- `Jwt:SigningKey` 必须通过 Secret 注入，禁止写入镜像或 Git；可用 `jwt.existingSecret` 引用外部 Secret。
- 数据库与 Redis 凭据存放在 Secret 中。
- 容器以非 root 运行，根文件系统只读，丢弃全部 Linux capability。
- 生产必须启用 TLS（Ingress 或网关），并限制 `/api/v1/**` 的访问来源。
- 审计默认记录所有管理操作（含被拒绝的请求），审计表只追加。
- 开发环境中的明文凭据（`docker-compose.yml`、`appsettings.Development.json`）**禁止**用于生产。
