# ADR-0022：可观测性 instrumentation 注册范围

- 状态：已接受
- 日期：2026-12-21

## 背景

此前只注册了 ASP.NET Core 与 HttpClient 两类 instrumentation，导致：

- Trace 缺少数据库与 gRPC 客户端维度；
- 指标只有 ASP.NET Core 与运行时指标，看不到进程资源与数据库连接池。

## 决策

在 `AddSiNanObservability` 中注册以下 instrumentation（版本对齐 OpenTelemetry 1.22.0）：

| Instrumentation | 包 | Trace | Metrics | 产出 |
| --- | --- | --- | --- | --- |
| ASP.NET Core | `OpenTelemetry.Instrumentation.AspNetCore` | ✅ | ✅ | 请求 span 与 `http.server.*` |
| HttpClient | `OpenTelemetry.Instrumentation.Http` | ✅ | ✅ | 出站请求 span 与 `http.client.*` |
| gRPC Client | `OpenTelemetry.Instrumentation.GrpcNetClient` | ✅ | — | 客户端调用 span |
| SqlClient | `OpenTelemetry.Instrumentation.SqlClient` | ✅ | — | 当前无数据（平台使用 Npgsql） |
| Entity Framework Core | `OpenTelemetry.Instrumentation.EntityFrameworkCore` | ✅ | — | 每个数据库命令一个 span，携带 `db_statement` |
| Npgsql | `Npgsql.OpenTelemetry` | ✅ | ✅ | `postgresql` span 与 `db_client_*` 连接池/操作指标 |
| Runtime | `OpenTelemetry.Instrumentation.Runtime` | — | ✅ | GC、线程池、程序集 |
| Process | `OpenTelemetry.Instrumentation.Process` | — | ✅ | `process_cpu_time`、`process_memory_usage`、`process_thread_count` 等 |
| 平台活动源 | `SiNan.Platform`（ADR-0021） | ✅ | — | 业务语义 span |

说明：

1. **gRPC 服务端**没有对应的官方 instrumentation 包（`OpenTelemetry.Instrumentation.Grpc` 只针对已废弃的 Grpc.Core）。
   服务端由 ASP.NET Core instrumentation 覆盖 HTTP/2 请求，方法级语义由 ADR-0021 的
   `nacos.request` / `nacos.connection.setup` span 提供。
2. **SqlClient 已注册但不产出数据**：平台使用 Npgsql，保留它是为了将来引入 SqlClient 存储时开箱可用。
3. **EF Core 与 Npgsql 会同时产生数据库 span**（EF Core 以数据库名命名并携带参数化 SQL，
   Npgsql 提供协议级 span）。两者信息互补；若 span 量成为问题，可只保留 EF Core。
4. **日志**继续走 Serilog 的 OTLP sink，不再额外注册 `WithLogging`，避免同一日志双写。
5. **不注册 Prometheus 导出器**：按用户要求，指标统一进入 OpenObserve（ADR-0012）。

## 版本注意事项

- `OpenTelemetry.Instrumentation.Process` 上游**只发布过 RC 版本**（最新 `1.22.0-rc.1`），已固定该版本。
- `OpenTelemetry.Instrumentation.EntityFrameworkCore` 与 `OpenTelemetry.Instrumentation.GrpcNetClient`
  仍是 beta（`1.22.0-beta.1`），已固定版本。

## 验证证据

指标名（OpenObserve Prometheus 兼容 API，共 98 个指标）：

- 进程：`process_cpu_time`、`process_memory_usage`、`process_memory_virtual`、`process_thread_count`、
  `process_uptime`、`process_windows_handle_count`
- 数据库：`db_client_connection_count`、`db_client_connection_max`、
  `db_client_connection_npgsql_create_time`、`db_client_operation_duration`、
  `db_client_operation_npgsql_bytes_read`、`db_client_operation_npgsql_bytes_written`、
  `db_client_operation_npgsql_executing`、`db_client_operation_npgsql_prepared_ratio`

Trace：出现 `postgresql` span（Npgsql）与以数据库名命名的 span（EF Core，携带 `db_statement` 与父 span 关联）。
