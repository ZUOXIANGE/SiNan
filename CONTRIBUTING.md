# 贡献指南

## 工作方式

本项目按 [实施计划](docs/project/implementation-plan.md) 与 [验收报告](docs/acceptance/acceptance-report.md) 记录的阶段推进，每次任务遵循：

```
Understand → Research → Design → Implement → Test → Review → Document → Report
```

## 基本要求

1. 先读后写：修改前先理解现有实现与文档；协议相关改动必须先核对 `docs/research/` 的协议结论与 `docs/compatibility/` 矩阵。
2. 协议兼容必须用真实 SDK 验证：
   - Apollo：官方 `Com.Ctrip.Framework.Apollo`（参考 `tests/verification/apollo-net-probe`）。
   - Nacos：RedNb.Nacos（参考 `tests/verification/rednb-nacos-probe`）。
   - 未验证的能力不得标记为兼容。
3. 不得用测试 SDK 实现服务端：`src/**` 禁止引用 RedNb.Nacos。
4. 依赖必须验证 .NET 11 兼容性：新增依赖需在 `docs/compatibility/dependency-compatibility-matrix.md` 记录版本、资产 TFM 与实测结果。
5. 架构约束：
   - 协议适配器不得直接访问数据库。
   - `Compatibility.Apollo` 与 `Compatibility.Nacos` 互不引用。
   - 配置事件与实例事件类型独立。
   - 指标标签禁止高基数（AppId、DataId、ServiceName 等）。
6. 测试：领域逻辑需单元测试；跨模块与协议行为需集成测试；关键协议需真实 SDK 回归。
7. 文档：关键决策写 ADR；每个阶段更新 `docs/project/development-status.md`、`known-issues.md`、`technical-debt.md`。

## 提交与评审

- 小步提交，避免无关重构。
- PR 需说明：变更范围、验证方式（命令与结果）、兼容性影响、是否需要更新矩阵或 ADR。
- CI 必须通过（build + test）。

## 本地验证环境

```powershell
docker compose -f deploy/compose/nacos-3.3.1.yml up -d
docker compose -f deploy/compose/apollo-3.1.0.yml up -d
dotnet build
dotnet test
```

注意：宿主机 `localhost` 可能解析到 `::1`，请使用 `127.0.0.1`。
