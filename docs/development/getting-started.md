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
