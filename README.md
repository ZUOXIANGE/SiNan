# SiNan（司南）

Cloud Native Configuration & Service Discovery Platform
云原生配置管理与服务注册发现平台。

**愿景**：打造一个基于现代 .NET 技术栈的统一配置管理和服务注册发现平台，兼容 Apollo 和 Nacos 生态，帮助企业逐步整合现有配置中心、服务注册发现系统以及相关基础设施。

## 当前状态

**设计文档 Phase 0–9 已全部交付。** 官方 Apollo .NET SDK 与 RedNb.Nacos 客户端均可零改动接入（已实测），
提供 Web Portal、容器镜像、Docker Compose、Helm Chart、运维文档，以及带权限、审计与审批保护的 MCP Server 和 AI 助手。

- 开发状态：`docs/project/development-status.md`
- 调研报告：`docs/project/phase0-report.md`
- 实施计划：`docs/project/implementation-plan.md`
- 兼容性矩阵：`docs/project/compatibility-matrix.md`
- 本地开发：`docs/development/getting-started.md`

## Phase 0 关键结论

| 项 | 结论 |
| --- | --- |
| Apollo 基线 | v3.1.0（commit `5849bdc9edc45a1323eafba5ee022ffdb5f32d91`） |
| Nacos 基线 | 3.3.1（commit `a82b95acd29f0a69c6701b4c7d9e68d423c58458`） |
| 官方 Apollo .NET SDK 实测 | 5 pass / 0 fail（.NET 11，真实 Apollo 3.1.0） |
| RedNb.Nacos 实测 | 15 pass / 0 fail（.NET 11，真实 Nacos 3.3.1，默认鉴权） |
| 架构 | 模块化单体 + 独立 Worker；协议适配器隔离；PostgreSQL + Redis + Outbox |
| 可观测性 | OpenTelemetry + Serilog OTLP → Collector → **OpenObserve**（指标、日志、Trace 统一后端，ADR-0012） |

## 仓库结构（当前）

```
SiNan/
├── 司南.md                       # 设计文档（需求来源）
├── README.md
├── SiNan.slnx                    # 解决方案（.NET 11 SDK 格式）
├── global.json / Directory.Build.props / Directory.Packages.props / NuGet.config
├── docker-compose.yml            # 开发基础设施：PostgreSQL 19、Redis 8、OTel Collector、OpenObserve
├── .github/workflows/ci.yml      # CI：restore / build / test
├── src/                          # 平台源码（模块化单体）
│   ├── SiNan.Shared / Domain / Application / Infrastructure / Observability
│   ├── SiNan.Identity / Governance / Audit / Configuration / Registry
│   ├── SiNan.Compatibility(.Apollo/.Nacos) / SiNan.Mcp
│   └── SiNan.WebApi / SiNan.Worker
├── web/                          # Web Portal（React + TypeScript + Vite + Ant Design）
│   ├── src/api/                  # 类型化 API 模块与契约镜像
│   ├── src/pages/                # 总览 / 配置 / 服务发现 / 治理 / 审计 / 可观测性 / 设置
│   ├── src/components/           # 布局、权限守卫、图表与通用视图
│   ├── src/i18n/                 # 中英文词典
│   └── e2e/                      # Playwright 冒烟测试
├── deploy/
│   ├── compose/                  # 测试依赖环境（固定版本）：nacos-3.3.1.yml、apollo-3.1.0.yml、apollo-sql/
│   ├── docker/                   # Dockerfile（webapi / worker / portal）与 nginx 模板
│   ├── helm/sinan/               # Helm Chart（Deployment/Service/ConfigMap/Secret/RBAC/HPA/PDB/迁移 Job）
│   └── observability/            # OTel Collector 配置
├── docs/
│   ├── research/                 # Phase 0 调研与验证结果
│   ├── compatibility/            # Apollo / Nacos / 依赖兼容性矩阵
│   ├── adr/                      # 架构决策记录（ADR-0001~0020）
│   ├── architecture/             # 系统架构
│   ├── development/              # 本地开发指南
│   ├── operations/               # 运维指南（安装/升级/回滚/备份/扩缩容/安全）
│   └── project/                  # 路线图、状态、风险、债务、报告、计划
└── tests/
    ├── SiNan.UnitTests / SiNan.IntegrationTests / SiNan.ArchitectureTests
    └── verification/             # Phase 0 真实验证探针（RedNb.Nacos、官方 Apollo SDK）
```

## 本地开发

```powershell
docker compose up -d                     # PostgreSQL / Redis / OTel Collector / OpenObserve
dotnet tool restore
dotnet dotnet-ef database update --project src/SiNan.Infrastructure
dotnet run --project src/SiNan.WebApi    # http://localhost:5080
dotnet test SiNan.slnx
```

Web Portal：

```powershell
cd web
npm install
npm run dev                             # http://127.0.0.1:5173（/api 代理到 5080）
```

可观测性：三类信号统一进入 OpenObserve（`http://127.0.0.1:15080`，开发账号见 `docs/development/getting-started.md`）。

## 复现 Phase 0 验证

需要：.NET SDK 11、Docker。

```powershell
# Nacos 3.3.1（默认鉴权）
docker compose -f deploy/compose/nacos-3.3.1.yml up -d
curl -X POST "http://127.0.0.1:18848/nacos/v3/auth/user/admin" -d "password=nacos"
$env:NACOS_SERVER='127.0.0.1:18848'; $env:NACOS_CONSOLE='127.0.0.1:18080'
dotnet run --project tests/verification/rednb-nacos-probe -c Release -- docs/research/verification/rednb-nacos-3.3.1-results.json

# Apollo 3.1.0
docker compose -f deploy/compose/apollo-3.1.0.yml up -d
$env:APOLLO_CONFIG_SERVER='http://127.0.0.1:18081'; $env:APOLLO_MYSQL='127.0.0.1:13306'
dotnet run --project tests/verification/apollo-net-probe -c Release -- docs/research/verification/apollo-net-3.1.0-results.json
```

说明：宿主机 `localhost` 可能解析到 `::1`，请使用 `127.0.0.1`。

## 文档索引

| 主题 | 路径 |
| --- | --- |
| Apollo 协议/数据库/SDK | `docs/research/apollo-*.md` |
| Nacos 协议/API/配置/命名/鉴权 | `docs/research/nacos-*.md` |
| RedNb.Nacos 分析与实测 | `docs/research/rednb-nacos-*.md` |
| .NET 11 兼容性 | `docs/research/dotnet11-compatibility.md` |
| 架构方案与决策 | `docs/research/architecture-options.md`、`docs/research/technical-decisions.md`、`docs/adr/` |
| 真实验证汇总 | `docs/research/verification-summary.md` |
| 兼容性矩阵 | `docs/compatibility/` |
| 验收报告 | `docs/acceptance/acceptance-report.md`（含截图与证据） |
| 项目管理 | `docs/project/` |

## 许可

Apache License 2.0，见 `LICENSE`。

## 贡献

见 `CONTRIBUTING.md`。
