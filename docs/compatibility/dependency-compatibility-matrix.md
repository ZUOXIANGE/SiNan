# 第三方依赖与基础设施兼容性矩阵

目标框架：`net11.0`（SDK 11.0.101，运行时 11.0.1）。
原则：不假设兼容，必须实测（构建 + 运行 + 集成测试）。

## 1. 已验证（Phase 0 实测）

| 依赖 | 版本 | 资产 TFM | 用途 | 结果 | 证据 |
| --- | --- | --- | --- | --- | --- |
| RedNb.Nacos / .Grpc / .Http | 2.3.0 | net8.0;net10.0 | Nacos 测试客户端 | 构建 0 警告；.NET 11 运行正常（15 pass） | `verification/rednb-nacos-3.3.1-results.json` |
| Com.Ctrip.Framework.Apollo | 3.0.0 | net471;net8.0;net11.0 | Apollo 测试客户端（核心） | 构建/运行正常 | `verification/apollo-net-3.1.0-results.json` |
| Com.Ctrip.Framework.Apollo.Configuration | 3.0.0 | net471;net8.0 | Apollo 测试客户端（集成） | 回落 net8.0 资产；.NET 11 运行正常 | 同上 |
| Microsoft.Extensions.Configuration | 11.0.1 | net11.0 | 探针配置 | 正常 | 探针工程 |
| MySqlConnector | 2.6.2 | 多 TFM | Apollo 探针播种数据 | 正常 | 探针工程 |

## 2. Phase 1 已验证（真实运行）

| 依赖 | 版本 | 用途 | 结果 | 证据 |
| --- | --- | --- | --- | --- |
| Microsoft.EntityFrameworkCore（含 Relational/Design） | 11.0.1 | ORM 与迁移 | 构建通过；迁移已应用到 PostgreSQL 19（`platform.outbox_messages`） | `src/SiNan.Infrastructure/Persistence/Migrations` |
| Npgsql / Npgsql.EntityFrameworkCore.PostgreSQL | 11.0.0 | PostgreSQL 驱动 | 构建与运行正常（健康检查、Outbox 读写） | 运行时验证 |
| StackExchange.Redis | 3.6.0 | 缓存与事件广播 | 连接成功；Outbox 事件发布到 Redis 成功（记录被标记 `Processed`） | 运行时验证 |
| Grpc.AspNetCore / Google.Protobuf / Grpc.Tools | 2.85.0 / 3.37.1 / 2.85.0 | Nacos gRPC 服务端 | proto 编译通过，生成 `Request` 与 `BiRequestStream` 服务基类 | `src/SiNan.Compatibility.Nacos/obj/**/NacosGrpcServiceGrpc.cs` |
| Serilog.AspNetCore / Serilog.Extensions.Hosting / Serilog.Settings.Configuration / Serilog.Sinks.Console | 11.0.1 / 11.0.1 / 11.0.1 / 6.1.2 | 日志 | 构建与运行正常 | 运行时验证 |
| Serilog.Sinks.OpenTelemetry | 4.3.1 | 日志 OTLP 导出 | 日志成功进入 OpenObserve（可检索，含 `trace_id` 与 `span_id`） | 运行时验证 |
| OpenTelemetry.Extensions.Hosting / Exporter.OpenTelemetryProtocol / Instrumentation.* | 1.22.0 | Trace 与指标 | Trace、指标成功进入 OpenObserve（可检索） | 运行时验证 |
| FluentValidation.DependencyInjectionExtensions | 12.2.0 | 校验 | 构建通过 | 构建 |
| xunit / xunit.runner.visualstudio / Microsoft.NET.Test.Sdk | 2.9.3 / 4.0.2 / 18.13.0 | 测试 | 18 个测试通过（单元 10、架构 6、集成 2） | `dotnet test` |
| Microsoft.AspNetCore.Mvc.Testing | 11.0.1 | 集成测试宿主 | 通过 | `dotnet test` |
| Microsoft.AspNetCore.Authentication.JwtBearer | 11.0.1 | 管理 API 令牌校验 | 构建与运行正常（登录、鉴权、401/403） | 运行时验证 |
| System.IdentityModel.Tokens.Jwt | 8.25.0 | 令牌签发 | 单元测试覆盖签发与校验 | `SiNan.UnitTests` |

构建状态：`dotnet build SiNan.slnx` 为 0 警告 / 0 错误（NU1507 通过仓库内 `NuGet.config` 单包源消除；EF Core 版本冲突通过显式引用 `Microsoft.EntityFrameworkCore.Relational` 消除）。

## 3. 已移除的依赖

| 依赖 | 原因 |
| --- | --- |
| OpenTelemetry.Exporter.Prometheus.AspNetCore（1.22.0-beta.1，预发布） | 可观测后端改为 OpenObserve，指标走 OTLP；顺带消除预发布依赖（ADR-0012） |

## 4. 基础设施（Phase 1 已验证）

| 组件 | 版本 | 状态 |
| --- | --- | --- |
| PostgreSQL | `postgres:19.0` | 已验证（迁移、读写、健康检查） |
| Redis | `redis:8.12.2` | 已验证（连接、发布） |
| OpenTelemetry Collector | `opentelemetry-collector-contrib:0.159.0` | 已验证（logs/traces/metrics 三条流水线转发） |
| OpenObserve | `openobserve/openobserve:v1.2.0` | 已验证（三类信号均可检索） |
| Docker / Compose | 27.5.1 / v5.8.1 | Phase 0 与 Phase 1 均已使用 |
| Kubernetes + Helm | — | Phase 8 |
| Nacos 测试服务 | 3.3.1 | 已固定并实测（`deploy/compose/nacos-3.3.1.yml`） |
| Apollo 测试服务 | 3.1.0 | 已固定并实测（`deploy/compose/apollo-3.1.0.yml`） |

## 5. 待验证（后续阶段）

| 依赖/组件 | 用途 | 阶段 |
| --- | --- | --- |
| Kubernetes / Helm | 部署 | Phase 8 |
| 前端工具链（React/Vite/AntD/TanStack Query/Zustand/ECharts/Axios） | Web Portal | Phase 7 |

## 6. 风险

| 风险 | 影响 | 对策 |
| --- | --- | --- |
| 依赖缺少 net11 资产 | 运行时不可预期 | CPM + 逐包实测 + 记录资产 TFM |
| 只声明支持 net8/net10 的包 | 隐藏不兼容 | 必须实际运行集成测试 |
| C# 14 语言特性依赖 | 编译器版本约束 | 全仓 `LangVersion=latest` + SDK 11 |
| OTLP 导出配置错误 | 数据静默丢失 | 显式协议与信号路径 + 端到端查询验证（ADR-0012） |
| AOT/trim | 首版不涉及 | Phase 8 后评估 |
