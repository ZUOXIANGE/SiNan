# ADR-0005：Apollo 兼容基线固定为 v3.1.0，并使用官方 .NET 客户端验证

- 状态：已接受（Phase 0）
- 日期：2026-12-21

## 背景

设计文档要求选择一个明确的 Apollo 官方稳定版本作为兼容基线（默认 3.0.x 系列），固定 Git Tag/Commit，并建立真实 SDK 集成测试。

## 决策

1. 兼容基线：**Apollo v3.1.0**（最新 GA，2026-12-06 发布；3.0.0 为 2026-10-03）。
   - git tag：`v3.1.0`；commit：`5849bdc9edc45a1323eafba5ee022ffdb5f32d91`
   - 镜像：`apolloconfig/apollo-configservice:3.1.0`（digest `sha256:5feceece749fdc05f763d47172339d53fabbc8896b60794956809e3c94eaa941`）
2. 真实客户端验证使用**官方** `Com.Ctrip.Framework.Apollo` 3.0.0（`apolloconfig/apollo.net`，tag `v3.0.0`，commit `e81d542ed3bde91245ea3294957716709b61913b`）。
3. 客户端必经接口（L1）：`GET /services/config`、`GET /configs/{appId}/{cluster}/{namespace}`、`GET /notifications/v2`；长轮询为 GET + URL-encoded JSON `notifications`。
4. 3.0.0 与 3.1.0 同时列入兼容性矩阵，升级基线需重跑探针。

## 后果

- 正面：基线明确，官方 SDK 实测通过（配置加载、长轮询、缓存、304 语义）。
- 负面：Apollo 官方仅支持 MySQL，SiNan 需自行映射到 PostgreSQL（数据模型不等价，需迁移工具）。

## 实测依据

`docs/research/verification/apollo-net-3.1.0-results.json`（5 pass / 0 fail）。

## 关联

`docs/research/apollo-protocol.md`、`docs/research/apollo-sdk-behavior.md`、`docs/research/apollo-database.md`
