# ADR-0004：Nacos 兼容基线固定为 3.3.1（不实现 1.x/2.x）

- 状态：已接受（Phase 0）
- 日期：2026-12-21

## 背景

设计文档要求：只支持 Nacos 最新 GA；不支持 1.x/2.x；不实现旧 HTTP OpenAPI 兼容层；必须固定版本、镜像、commit 与测试环境。

## 决策

1. 兼容基线：**Nacos 3.3.1**（最新 GA）。
2. 固定标识：
   - 镜像：`nacos/nacos-server:v3.3.1`
   - digest：`sha256:f37c5f42e99156229e765d9881c12f41af6d6bbf0a61b1ff69357658879c1cd8`
   - git tag：`3.3.1`；commit：`a82b95acd29f0a69c6701b4c7d9e68d423c58458`
3. 不实现 1.x/2.x 协议分支；不为历史版本引入抽象。
4. 后续 GA 版本升级通过版本矩阵管理（每次升级需重跑真实 SDK 探针）。

## 后果

- 正面：实现面可控，语义明确（默认鉴权、/v3 路径、gRPC 为主）。
- 负面：使用旧版本客户端的用户需先升级客户端。

## 关联

`docs/research/nacos-analysis.md`、`docs/research/nacos-client-api.md`、`docs/research/verification-summary.md`
