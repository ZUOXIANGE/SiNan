# ADR-0011：仓库工程约定（CPM、单包源、slnx、架构测试）

- 状态：已接受（Phase 1）
- 日期：2026-12-21

## 背景

Phase 1 需要一个可编译、可测试、可在 CI 复现的骨架，并满足「依赖必须验证 .NET 11 兼容性」「模块边界必须被守护」的要求。

## 决策

1. **中央包管理**：`Directory.Packages.props` 统一版本，项目内 `PackageReference` 不写版本。
2. **单一包源**：仓库内 `NuGet.config` 清除继承源并只保留 nuget.org，消除 NU1507 并保证可复现。
3. **解决方案格式**：使用 `SiNan.slnx`（.NET 11 SDK 默认格式）。当前 SDK 的 `dotnet sln add` 行为不稳定，解决方案文件纳入版本控制并手工维护。
4. **目标框架**：全仓 `net11.0`（`Directory.Build.props`），`LangVersion=latest`。
5. **架构测试**：`tests/SiNan.ArchitectureTests` 基于程序集直接引用校验模块边界（适配器不得引用基础设施、Apollo 与 Nacos 适配器互不引用、源码不得引用测试专用 SDK）。
6. **基础设施可关闭**：数据库、Redis、Outbox 均可通过配置关闭，使宿主与测试可无依赖运行。

## 后果

- 正面：构建 0 警告、测试可在无外部依赖下运行、边界由测试守护。
- 负面：解决方案文件需手工维护；Prometheus 导出器目前只有预发布版本（见技术债）。

## 关联

`docs/development/getting-started.md`、`docs/compatibility/dependency-compatibility-matrix.md`
