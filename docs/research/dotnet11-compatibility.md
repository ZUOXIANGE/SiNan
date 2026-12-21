# .NET 11 兼容性验证（Phase 0）

## 1. 本机工具链（实测）

| 项 | 值 |
| --- | --- |
| SDK | `11.0.101`（另有 `10.0.405`） |
| 运行时 | `Microsoft.NETCore.App 11.0.1`、`Microsoft.AspNetCore.App 11.0.1` |
| 其他 | .NET 8/9/10 运行时并存；Docker 27.5.1；Git 2.56.1 |
| 探针目标框架 | `net11.0` |

## 2. 已验证的第三方依赖

| 包 | 版本 | 包资产 TFM | 在 net11.0 上的结果 | 证据 |
| --- | --- | --- | --- | --- |
| `RedNb.Nacos` / `.Grpc` / `.Http` | 2.3.0 | `net8.0;net10.0` | **构建 0 警告、运行正常**（使用 net10.0 资产） | `docs/research/verification/rednb-nacos-3.3.1-results.json`（`environment` 步骤） |
| `Com.Ctrip.Framework.Apollo` | 3.0.0 | `net471;net8.0;net11.0` | **构建/运行正常** | `docs/research/verification/apollo-net-3.1.0-results.json` |
| `Com.Ctrip.Framework.Apollo.Configuration` | 3.0.0 | `net471;net8.0` | **可被 net11.0 消费**（回落 net8.0 资产），构建 0 警告、运行正常 | 同上（`environment` 步骤显示 assetTFM=net8.0） |
| `Microsoft.Extensions.Configuration` | 11.0.1 | `net11.0` | 正常 | 探针工程 |
| `MySqlConnector` | 2.6.2 | 多 TFM | 正常（用于 Apollo 探针播种数据） | 探针工程 |

## 3. 关键结论

1. **net11.0 项目可以消费 net10.0 / net8.0 资产**：NuGet 会选择最高兼容资产，运行期在 .NET 11 上正常加载。
2. **官方 Apollo .NET 客户端的核心包已提供 `net11.0` 资产**；集成包（`Configuration`）仍只有 `net8.0`，需在 Phase 4 记录该事实并在必要时使用核心包 API。
3. `Com.Ctrip.Framework.Apollo.Configuration` 使用 **C# 14 extension members**（`extension(IConfigurationBuilder builder)`），要求消费方编译器支持（C# 14 / SDK 11 满足）。
4. RedNb.Nacos 源码仓库 `global.json` 固定 SDK `10.0.100`（`rollForward: latestFeature`）；SiNan 只消费其 NuGet 包，不受此影响。

## 4. Phase 1 必须逐一验证的依赖（尚未验证）

设计文档要求「第三方依赖必须验证 .NET 11 的兼容性，不得假设」。以下依赖将在 Phase 1 建立解决方案时逐个验证并记录：

| 依赖 | 用途 | 待验证点 |
| --- | --- | --- |
| Entity Framework Core + Npgsql | PostgreSQL 访问 | 是否有 net11.0 资产或可靠回落；Npgsql 与 PG 19 兼容性 |
| StackExchange.Redis | 缓存/分布式状态 | net11 兼容性与连接池行为 |
| Grpc.AspNetCore | Nacos gRPC 服务端 | 与 `nacos_grpc_service.proto` 的兼容（proto3、无 package） |
| Google.Protobuf | Payload/Any 编解码 | JSON body + 空 `type_url` 的处理 |
| Serilog | 日志 | net11 兼容 |
| OpenTelemetry SDK/Exporter | 可观测性 | metrics/traces 稳定性 |
| FluentValidation | 校验 | net11 兼容 |
| xUnit | 测试 | net11 兼容（设计文档指定 xUnit） |
| Microsoft.Extensions.* | DI/配置/托管 | 11.0.x 对齐 |

## 5. 风险与对策

| 风险 | 影响 | 对策 |
| --- | --- | --- |
| 依赖缺少 net11 资产 | 运行时行为不可预期 | 使用 CPM 统一版本；Phase 1 建立「依赖兼容性矩阵」，每个包记录资产 TFM 与实测结果 |
| 只声明支持 net8/net10 的 SDK | 潜在隐藏不兼容 | 不假设兼容；必须实际构建 + 运行 + 集成测试 |
| 反射/裁剪相关问题 | AOT/trim 场景失败 | 首版不做 AOT；Phase 8 之后再评估 |
| C# 14 语言特性依赖 | 编译器版本约束 | 全仓统一 `LangVersion=latest` + SDK 11 |

## 6. 未解决问题 / 待验证项

- 上述 Phase 1 依赖清单尚未验证（Phase 0 范围仅覆盖两个真实客户端 SDK）。
- PostgreSQL 19 与 Npgsql 的兼容性需要在 Phase 1 用真实容器验证。
