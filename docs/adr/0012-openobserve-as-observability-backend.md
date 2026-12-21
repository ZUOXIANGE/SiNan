# ADR-0012：可观测后端使用 OpenObserve（指标、日志、Trace 全量接入）

- 状态：已接受（Phase 1）
- 日期：2026-12-21
- 来源：用户明确要求

## 背景

设计文档要求 OpenTelemetry + Prometheus 指标端点 + Grafana 看板。用户明确指定可观测后端使用 **OpenObserve**，并且指标、日志、Trace 都要接入它；OpenObserve 还提供 MCP 能力。

## 决策

1. **后端**：开发环境使用 `openobserve/openobserve:v1.2.0`（最新稳定 GA），不再部署 Prometheus 与 Grafana。
2. **传输**：SiNan 通过 OTLP/HTTP（`http://127.0.0.1:4318`）把三类信号发给 OpenTelemetry Collector，Collector 再用 OTLP/HTTP 转发到 OpenObserve：
   - 日志：Serilog + `Serilog.Sinks.OpenTelemetry`（HTTP/protobuf）。
   - Trace 与指标：OpenTelemetry SDK 的 OTLP exporter，**显式指定 `OtlpExportProtocol.HttpProtobuf` 与完整信号路径**（`/v1/traces`、`/v1/metrics`）。
3. **OpenObserve 接入约束（实测）**：
   - 只暴露 OTLP **HTTP**（`/api/{org}/v1/{logs,traces,metrics}`），没有 OTLP gRPC 监听。
   - 需要 Basic 鉴权（root 邮箱 + 密码），由 Collector 统一附加 `Authorization` 头。
4. **不再提供 Prometheus 抓取端点**（`/metrics`）：这是对设计文档「Prometheus Metrics Endpoint」要求的有意偏离，指标通过 OTLP 进入 OpenObserve。
5. **OpenObserve MCP**：作为运维/AI 侧的观测数据查询能力使用；SiNan 自身的 `SiNan.Mcp`（ADR-0010）与之独立，SiNan 运行时**不依赖** OpenObserve MCP。

## 后果

- 正面：三类信号统一在一个后端，结构化日志自带 `trace_id`/`span_id`，可直接与 Trace 关联；减少组件数量。
- 负面：与设计文档的 Prometheus/Grafana 描述不一致（已在文档与已知限制中声明）；OTLP HTTP 需要显式信号路径与协议，否则数据会静默丢失。

## 验证证据

- 日志：`POST /api/default/_search?type=logs` 返回 `service_name=SiNan.WebApi` 的结构化日志。
- Trace：`?type=traces` 返回 `GET /api/v1/platform/info`、`GET /health/ready`、`GET /health/live` 等 span。
- 指标：`?type=metrics` 在 `http_server_request_duration_count` 等数据流中可查询。

## 关联

`docs/development/getting-started.md`、`deploy/observability/otel-collector.yaml`、`docker-compose.yml`
