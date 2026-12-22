# 本地开发指南

## 前置条件

- .NET SDK 11（`global.json` 固定 `11.0.101`，`rollForward: latestFeature`）
- Docker 与 Docker Compose
- 宿主机 `localhost` 可能解析到 `::1`：连接容器服务时请使用 `127.0.0.1`

## 1. 启动基础设施

```powershell
docker compose up -d
docker compose ps
```

包含：PostgreSQL 19、Redis 8、OpenTelemetry Collector、OpenObserve（指标、日志、Trace 的统一后端，见 ADR-0012）。
兼容性测试依赖（Nacos 3.3.1、Apollo 3.1.0）单独启动：

```powershell
docker compose -f deploy/compose/nacos-3.3.1.yml up -d
docker compose -f deploy/compose/apollo-3.1.0.yml up -d
```

## 2. 数据库迁移

```powershell
dotnet tool restore
dotnet dotnet-ef database update --project src/SiNan.Infrastructure
```

设计时工厂 `SiNanDbContextFactory` 从环境变量 `SINAN_DATABASE_CONNECTION` 读取连接串；
未设置时使用本地开发默认值（`Host=127.0.0.1;Port=5432;Database=sinan;Username=sinan;Password=sinan`）。

新增迁移：

```powershell
dotnet dotnet-ef migrations add <Name> --project src/SiNan.Infrastructure --output-dir Persistence/Migrations
```

## 3. 运行

```powershell
dotnet run --project src/SiNan.WebApi
dotnet run --project src/SiNan.Worker
```

WebApi 默认监听 `http://localhost:5080`（见 `src/SiNan.WebApi/Properties/launchSettings.json`）。

| 端点 | 说明 |
| --- | --- |
| `GET /health/live` | 存活探针（不检查依赖） |
| `GET /health/ready` | 就绪探针（PostgreSQL、Redis） |
| `GET /api/v1/platform/info` | 平台与模块信息 |

## 4. 构建与测试

```powershell
dotnet build SiNan.slnx
dotnet test SiNan.slnx
```

测试包含：单元测试、架构测试（模块依赖约束）、集成测试（WebApplicationFactory 冒烟）。

基于真实 PostgreSQL 的身份与审计集成测试需要设置连接串（未设置时自动跳过）：

```powershell
$env:SINAN_TEST_DATABASE='Host=127.0.0.1;Port=5432;Database=postgres;Username=sinan;Password=sinan'
dotnet test tests/SiNan.IntegrationTests
```

每个测试类会创建独立数据库、应用迁移并在结束时删除。

另有 8 项集成测试使用 **Testcontainers** 启动真实 Redis 容器（`tests/SiNan.IntegrationTests/Containers`），
用于验证 Redis 临时实例存储、事件通道隔离与跨节点行为。它们需要 Docker 端点；
缺少 `SINAN_TEST_DATABASE` 或 Docker 时自动跳过，不会让默认测试运行失败。

## 4.1 首次管理员与登录

```powershell
# 仅当系统内没有任何用户时可用
curl -X POST http://127.0.0.1:5080/api/v1/auth/bootstrap `
  -H "Content-Type: application/json" `
  -d '{"username":"root","password":"Root#Password1","displayName":"Root","email":"root@example.com"}'

curl -X POST http://127.0.0.1:5080/api/v1/auth/login `
  -H "Content-Type: application/json" `
  -d '{"username":"root","password":"Root#Password1"}'
```

登录响应为扁平对象（`accessToken`、`tokenTtl`、`globalAdmin`、`username`），与 Nacos 3.3 一致。
开发环境的签名密钥来自 `appsettings.Development.json`，生产环境必须通过配置或密钥管理注入。

## 4.2 Web Portal

Portal 是独立的前端工程（`web/`），通过 `/api/v1` 与运行中的宿主通信。

```powershell
cd web
npm install
npm run dev        # http://127.0.0.1:5173，/api 与 /health 代理到 http://127.0.0.1:5080
```

代理目标可用环境变量覆盖：`$env:SINAN_API='http://127.0.0.1:6000'; npm run dev`。

首次访问在登录页切换到「初始化管理员」创建第一个账号，随后即可登录。

| 命令 | 说明 |
| --- | --- |
| `npm run typecheck` | TypeScript 严格模式类型检查 |
| `npm run build` | 类型检查 + 生产构建，产物在 `web/dist` |
| `npm run preview` | 预览生产构建（同样带 `/api` 代理） |
| `npm run e2e` | Playwright 冒烟测试，需要门户与宿主同时运行 |

端到端测试驱动本机已安装的 Chrome（`channel: 'chrome'`），不下载浏览器；
门户地址可用 `PORTAL_URL` 覆盖（默认 `http://127.0.0.1:5173`）。

## 5. 可观测性

- 三类信号（logs、traces、metrics）统一走 OTLP/HTTP：`Observability:OtlpEndpoint`（默认 `http://127.0.0.1:4318`）。
- Collector 转发到 OpenObserve：`http://127.0.0.1:15080`（开发账号 `root@example.com` / `Complexpass#123`）。
- 验证数据是否入库：

```powershell
$auth = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes('root@example.com:Complexpass#123'))
curl -H "Authorization: Basic $auth" "http://127.0.0.1:15080/api/default/streams"
```

注意事项（实测踩坑）：

- OpenObserve 只提供 OTLP **HTTP** 端点（`/api/{org}/v1/{logs,traces,metrics}`），没有 OTLP gRPC 监听。
- OTLP 导出器默认是 gRPC，且不保证自动补信号路径，因此代码里显式设置 `HttpProtobuf` 与完整路径。
- SiNan 不再提供 Prometheus `/metrics` 端点（ADR-0012）。

## 6. 关闭依赖开关

`Infrastructure:Database:Enabled`、`Infrastructure:Redis:Enabled`、`Infrastructure:Outbox:Enabled`
可分别关闭，使宿主与测试在无外部依赖时运行（集成测试即如此）。
