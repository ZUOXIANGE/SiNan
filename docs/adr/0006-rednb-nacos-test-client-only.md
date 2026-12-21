# ADR-0006：RedNb.Nacos 仅作为 Nacos 测试客户端

- 状态：已接受（Phase 0）
- 日期：2026-12-21

## 背景

设计文档指定使用 RedNb.Nacos 作为 Nacos 客户端集成测试 SDK，并明确「SiNan 服务端运行时不能依赖 RedNb.Nacos 实现自己的 Nacos 服务端协议」。

## 决策

1. RedNb.Nacos 2.3.0（tag `v2.3.0`，commit `124c2a24bfe98de09fc3cb00a857b682ef491f94`）**只**出现在测试工程（`tests/verification/rednb-nacos-probe`、后续 `tests/SiNan.NacosSdkTests`）。
2. 服务端（`src/**`）禁止引用 RedNb.Nacos 任何包；用架构测试强制。
3. Nacos 服务端协议由 SiNan 独立实现（gRPC + HTTP），以官方源码与实测行为为依据。

## 后果

- 正面：服务端实现不受第三方 SDK 假设影响；协议边界清晰。
- 负面：需要自行维护协议实现与兼容性测试。

## 实测依据

`docs/research/rednb-nacos-compatibility.md`（15 pass / 0 fail）与 `docs/research/rednb-nacos-analysis.md`（能力缺口与 52 条实测清单）。
