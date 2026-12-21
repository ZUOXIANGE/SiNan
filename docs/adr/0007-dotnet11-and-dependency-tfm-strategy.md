# ADR-0007：目标 .NET 11，依赖必须逐一验证 TFM 兼容性

- 状态：已接受（Phase 0）
- 日期：2026-12-21

## 背景

设计文档要求所有项目优先使用 .NET 11，并明确「不得因为某个第三方 SDK 只声明支持 .NET 8 或 .NET 10，就直接假设其在 .NET 11 上没有问题」。

## 决策

1. 所有项目 `TargetFramework=net11.0`，`LangVersion=latest`，使用 SDK 11（本机 11.0.101）。
2. 依赖版本用 Central Package Management（`Directory.Packages.props`）统一管理。
3. 每个第三方依赖必须在依赖兼容性矩阵中记录：版本、资产 TFM、实测构建与运行结果。
4. 允许消费 `net10.0`/`net8.0` 资产，但必须实测（构建 + 运行 + 集成测试），不得仅凭声明。
5. 首版不做 AOT/trim；Phase 8 后再评估。

## 已验证（Phase 0）

| 包 | 资产 TFM | 结果 |
| --- | --- | --- |
| RedNb.Nacos 2.3.0（.Grpc/.Http） | net8.0;net10.0 | 构建 0 警告，.NET 11 运行正常 |
| Com.Ctrip.Framework.Apollo 3.0.0 | net471;net8.0;net11.0 | 正常 |
| Com.Ctrip.Framework.Apollo.Configuration 3.0.0 | net471;net8.0 | 回落 net8.0 资产，.NET 11 运行正常 |

## 后果

- 正面：避免「声明支持但运行异常」的隐患。
- 负面：Phase 1 需要额外验证工作量（EF Core/Npgsql/Redis/gRPC/OTel/xUnit 等）。

## 关联

`docs/research/dotnet11-compatibility.md`
