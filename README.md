# SiNan（司南）

[![CI](https://img.shields.io/github/actions/workflow/status/ZUOXIANGE/SiNan/ci.yml?branch=main&label=CI&logo=githubactions&logoColor=white&style=flat-square)](https://github.com/ZUOXIANGE/SiNan/actions/workflows/ci.yml)
[![Stars](https://img.shields.io/github/stars/ZUOXIANGE/SiNan?style=flat-square&logo=github&logoColor=white)](https://github.com/ZUOXIANGE/SiNan/stargazers)
[![Forks](https://img.shields.io/github/forks/ZUOXIANGE/SiNan?style=flat-square&logo=github&logoColor=white)](https://github.com/ZUOXIANGE/SiNan/forks)
[![Last Commit](https://img.shields.io/github/last-commit/ZUOXIANGE/SiNan?style=flat-square&logo=git&logoColor=white)](https://github.com/ZUOXIANGE/SiNan/commits/main)

[![License](https://img.shields.io/badge/License-Apache--2.0-blue?style=flat-square)](LICENSE)
[![.NET](https://img.shields.io/badge/.NET-11-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![React](https://img.shields.io/badge/React-19-61DAFB?style=flat-square&logo=react&logoColor=black)](https://react.dev/)
[![TypeScript](https://img.shields.io/badge/TypeScript-7-3178C6?style=flat-square&logo=typescript&logoColor=white)](https://www.typescriptlang.org/)
[![Vite](https://img.shields.io/badge/Vite-8-646CFF?style=flat-square&logo=vite&logoColor=white)](https://vite.dev/)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-19-4169E1?style=flat-square&logo=postgresql&logoColor=white)](https://www.postgresql.org/)
[![Redis](https://img.shields.io/badge/Redis-8-DC382D?style=flat-square&logo=redis&logoColor=white)](https://redis.io/)

**Cloud Native Configuration & Service Discovery Platform**
云原生配置管理与服务注册发现平台 —— 基于 .NET 11，兼容 Apollo 与 Nacos 生态，提供统一配置、统一服务发现、统一权限、统一审计与统一可观测性。

SiNan 不是 Apollo / Nacos 的简单复刻，而是一个可逐步整合企业现有配置中心与服务注册发现系统的统一平台：现有客户端**零改动**接入，管理面与治理能力统一收敛。

## 核心能力

- **协议兼容优先**：Apollo Config / Meta / Notification（真实长轮询）与 Nacos 3.3.x Client API（HTTP + gRPC、默认鉴权），由真实官方 SDK 集成测试验证。
- **统一配置域**：Apollo（AppId/Environment/Cluster/Namespace）与 Nacos（NamespaceId/Group/DataId）语义独立建模；支持版本、发布、回滚、灰度分支、发布对比与 Outbox 事务事件。
- **统一注册中心**：服务/实例/集群/元数据、临时实例心跳与过期、持久实例 TCP 健康检查、服务发现与 gRPC 实例变更推送；Redis 主存 + PostgreSQL 定时快照降级恢复 + 断线全量重同步。
- **统一治理**：登录与 RBAC、资源级授权、1–5 人顺序审批（高风险操作最终通过后执行）、全量管理操作审计（前后快照、来源、TraceId）。
- **稳定性护栏**：分区限流、长轮询并发上限、Nacos 连接/监听/订阅/实例配额与有界推送队列背压；`ApolloLongPollingLimiter` 与 `SiNanMetrics` 低基数指标。
- **可观测性**：OpenTelemetry Traces/Metrics + Serilog OTLP Logs 统一进入 OpenObserve（ADR-0012），无需额外 Prometheus/Grafana。
- **AI 原生**：带认证、资源级授权与审计的 MCP Server，配合门户 AI 助手进行配置/服务风险分析。
- **平滑迁移**：`tools/SiNan.Migration`（`sinan-migrate`）支持从 Apollo MySQL 或 Nacos 导出只读导入，见 [迁移映射文档](docs/migration/configuration-migration.md)。

## 系统界面截图

门户采用 React + TypeScript + Vite + Ant Design，支持中英文与深色主题。以下截图由 `web/e2e/screenshots.spec.ts` 自动采集，完整证据见 [验收报告](docs/acceptance/acceptance-report.md)。

### 总览

![SiNan 平台总览](docs/acceptance/screenshots/02-overview.png)

### 配置管理与服务发现

<table>
  <tr>
    <td width="50%" align="center"><b>配置作用域</b><br /><img src="docs/acceptance/screenshots/03-configuration.png" alt="配置管理" width="100%" /></td>
    <td width="50%" align="center"><b>作用域详情（配置项 / 全文 / 发布记录 / 历史 / 灰度）</b><br /><img src="docs/acceptance/screenshots/04-scope-detail.png" alt="作用域详情" width="100%" /></td>
  </tr>
  <tr>
    <td width="50%" align="center"><b>服务发现</b><br /><img src="docs/acceptance/screenshots/05-discovery.png" alt="服务发现" width="100%" /></td>
    <td width="50%" align="center"><b>服务详情与实例列表</b><br /><img src="docs/acceptance/screenshots/06-service-detail.png" alt="服务详情" width="100%" /></td>
  </tr>
</table>

### 治理、审计、可观测性与 AI 助手

<table>
  <tr>
    <td width="50%" align="center"><b>统一治理（用户 / 角色 / 资源授权）</b><br /><img src="docs/acceptance/screenshots/07-governance.png" alt="统一治理" width="100%" /></td>
    <td width="50%" align="center"><b>审计中心</b><br /><img src="docs/acceptance/screenshots/08-audit.png" alt="审计中心" width="100%" /></td>
  </tr>
  <tr>
    <td width="50%" align="center"><b>可观测性（节点 / 运行时 / 健康 / 适配器 / 订阅关系）</b><br /><img src="docs/acceptance/screenshots/09-observability.png" alt="可观测性" width="100%" /></td>
    <td width="50%" align="center"><b>AI 助手（配置与服务风险分析）</b><br /><img src="docs/acceptance/screenshots/10-assistant.png" alt="AI 助手" width="100%" /></td>
  </tr>
</table>

### 深色主题

![深色主题](docs/acceptance/screenshots/12-dark-theme.png)

### 可观测性后端（OpenObserve）

![配置发布链路 Trace 瀑布流](docs/acceptance/screenshots/25-openobserve-platform-spans.png)

更多截图（登录、发布记录、OpenObserve 日志/指标/Trace）位于 [`docs/acceptance/screenshots/`](docs/acceptance/screenshots/)。

## 兼容性与验证基线

| 项 | 结论 |
| --- | --- |
| Apollo 基线 | v3.1.0（commit `5849bdc9edc45a1323eafba5ee022ffdb5f32d91`） |
| Nacos 基线 | 3.3.1（commit `a82b95acd29f0a69c6701b4c7d9e68d423c58458`） |
| 官方 Apollo .NET SDK 3.0.0 | 5 pass / 0 fail（.NET 11，真实 Apollo 3.1.0） |
| RedNb.Nacos 2.3.0 | 15 pass / 0 fail（.NET 11，真实 Nacos 3.3.1，默认鉴权） |
| 架构 | 模块化单体 + 独立 Worker；协议适配器隔离；PostgreSQL 19 + Redis 8 + Outbox |
| 测试 | 67 单元 + 6 架构 + 70 集成 = 143 通过，0 失败 |
| 性能基线 | 12.6 八场景实测：[load-test-baseline.md](docs/acceptance/load-test-baseline.md) |

详细范围与差异见 [Apollo 兼容性矩阵](docs/compatibility/apollo-compatibility-matrix.md)、[Nacos 兼容性矩阵](docs/compatibility/nacos-compatibility-matrix.md) 与 [已知问题](docs/project/known-issues.md)。

## 快速开始

前置条件：.NET SDK 11（`global.json` 固定 `11.0.101`）、Docker / Docker Compose、Node.js（门户）。

```powershell
docker compose up -d                                       # PostgreSQL 19 / Redis 8 / OTel Collector / OpenObserve
dotnet tool restore
dotnet dotnet-ef database update --project src/SiNan.Infrastructure
dotnet run --project src/SiNan.WebApi                       # http://localhost:5080
dotnet run --project src/SiNan.Worker
```

门户：

```powershell
cd web
npm install
npm run dev                                                # http://127.0.0.1:5173，/api 代理到 5080
```

首次访问在登录页切换到「初始化管理员」创建首个账号，或通过 API 初始化：

```powershell
curl -X POST http://127.0.0.1:5080/api/v1/auth/bootstrap `
  -H "Content-Type: application/json" `
  -d '{"username":"root","password":"Root#Password1","displayName":"Root","email":"root@example.com"}'
```

API 文档：`http://localhost:5080/api-reference`（Scalar UI）与 `/openapi/v1.json`。
健康检查：`/health/live`、`/health/ready`。
OpenObserve：`http://127.0.0.1:15080`（开发账号见 [本地开发指南](docs/development/getting-started.md)）。

宿主机 `localhost` 可能解析到 `::1`，连接容器服务请使用 `127.0.0.1`。

## 构建与测试

```powershell
dotnet build SiNan.slnx -c Release
$env:SINAN_TEST_DATABASE='Host=127.0.0.1;Port=5432;Database=postgres;Username=sinan;Password=sinan'
dotnet test SiNan.slnx -c Release                          # 单元 / 架构 / 集成（含真实 SDK 与多节点容器测试）

cd web
npm run typecheck && npm run build
```

复现 12.6 八场景压测基线：

```powershell
dotnet run --project tests/SiNan.LoadTests -c Release -- `
  --users 16 --warmup 2 --duration 10 --report docs/acceptance/load-test-baseline.md
```

## 部署

- **Docker Compose**：`docker-compose.yml` 提供运行依赖与 OpenObserve。
- **容器镜像**：`.github/workflows/images.yml` 构建并推送 `webapi` / `worker` / `portal` 到 GHCR，输出固定 digest；生产部署请按 digest 引用，见 [运维指南](docs/operations/operations-guide.md)。
- **Kubernetes / Helm**：`deploy/helm/sinan/` 包含 Deployment、Service、ConfigMap、Secret、RBAC、HPA、PDB 与数据库迁移 Job；已在 kind 双节点集群验证部署、扩缩容与节点故障恢复。

## 仓库结构

```
SiNan/
├── README.md / CONTRIBUTING.md / LICENSE
├── SiNan.slnx                    # .NET 11 SDK 格式解决方案
├── global.json / Directory.Build.props / Directory.Packages.props / NuGet.config
├── docker-compose.yml            # 开发基础设施
├── .github/workflows/            # CI（build / test / Playwright e2e）与 GHCR 镜像推送
├── src/                          # 平台源码（模块化单体）
│   ├── SiNan.Shared / Domain / Application / Infrastructure / Observability
│   ├── SiNan.Identity / Governance / Audit / Configuration / Registry
│   ├── SiNan.Compatibility(.Apollo/.Nacos) / SiNan.Mcp
│   └── SiNan.WebApi / SiNan.Worker
├── web/                          # Web Portal（React + TypeScript + Vite + Ant Design）
│   ├── src/api / src/pages / src/components / src/i18n
│   └── e2e/                      # Playwright 冒烟与截图采集
├── tools/SiNan.Migration/        # 配置迁移 CLI（sinan-migrate）
├── deploy/
│   ├── compose/                  # Nacos 3.3.1 / Apollo 3.1.0 测试依赖
│   ├── docker/                   # webapi / worker / portal Dockerfile
│   ├── helm/sinan/               # Helm Chart
│   └── observability/            # OTel Collector 配置
├── docs/                         # 调研、ADR、兼容性矩阵、开发/运维/验收/项目文档
└── tests/                        # Unit / Integration / Architecture / LoadTests / verification
```

## 文档索引

| 主题 | 路径 |
| --- | --- |
| 快速上手与首次管理员 | [getting-started.md](docs/development/getting-started.md) |
| 架构与决策记录 | [docs/adr/](docs/adr/)、[docs/architecture/](docs/architecture/) |
| Phase 0 调研与真实验证 | [docs/research/](docs/research/) |
| 兼容性矩阵 | [docs/compatibility/](docs/compatibility/) |
| 迁移工具与字段映射 | [configuration-migration.md](docs/migration/configuration-migration.md) |
| 验收报告与界面截图 | [acceptance-report.md](docs/acceptance/acceptance-report.md)、[screenshots/](docs/acceptance/screenshots/) |
| 性能压测基线 | [load-test-baseline.md](docs/acceptance/load-test-baseline.md) |
| 运维、升级、备份与故障排查 | [operations-guide.md](docs/operations/operations-guide.md) |
| 开发状态、路线图、风险与技术债 | [docs/project/](docs/project/) |

## 许可与贡献

Apache License 2.0，见 [LICENSE](LICENSE)。贡献方式见 [CONTRIBUTING.md](CONTRIBUTING.md)。
