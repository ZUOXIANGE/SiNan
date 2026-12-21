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

## 2. Phase 1 必须验证（尚未验证）

| 依赖 | 用途 | 待验证点 |
| --- | --- | --- |
| Entity Framework Core | ORM | net11 资产；与 Npgsql 组合行为 |
| Npgsql | PostgreSQL 驱动 | 与 PostgreSQL 19 的兼容性 |
| StackExchange.Redis | 缓存/实例状态/广播 | net11 兼容；连接池与超时行为 |
| Grpc.AspNetCore | Nacos gRPC 服务端 | proto3、无 package、`Any` 空 type_url 处理 |
| Google.Protobuf | Payload 编解码 | JSON body + 空 type_url |
| Serilog | 日志 | net11 兼容 |
| OpenTelemetry SDK / Exporter | traces/metrics/logs | 稳定性与 Prometheus 导出 |
| FluentValidation | 校验 | net11 兼容 |
| xUnit | 测试框架 | net11 兼容（设计文档指定） |
| Microsoft.Extensions.*（Hosting/DI/Options/HealthChecks） | 基础 | 11.0.x 对齐 |

## 3. 基础设施（Phase 1/8 验证）

| 组件 | 目标版本 | 状态 |
| --- | --- | --- |
| PostgreSQL | 19 | 待验证（Phase 1 用真实容器） |
| Redis | 7.x/8.x | 待验证 |
| Docker / Compose | 已用 27.5.1 / v5.8.1 | Phase 0 已用于 Nacos/Apollo 环境 |
| Kubernetes + Helm | — | Phase 8 |
| Prometheus / Grafana / OTel Collector | — | Phase 1/8 |
| Nacos 测试服务 | 3.3.1 | **已固定并实测**（`deploy/compose/nacos-3.3.1.yml`） |
| Apollo 测试服务 | 3.1.0 | **已固定并实测**（`deploy/compose/apollo-3.1.0.yml`） |

## 4. 风险

| 风险 | 影响 | 对策 |
| --- | --- | --- |
| 依赖缺少 net11 资产 | 运行时不可预期 | CPM + 逐包实测 + 记录资产 TFM |
| 只声明支持 net8/net10 的包 | 隐藏不兼容 | 必须实际运行集成测试 |
| C# 14 语言特性依赖 | 编译器版本约束 | 全仓 `LangVersion=latest` + SDK 11 |
| AOT/trim | 首版不涉及 | Phase 8 后评估 |
