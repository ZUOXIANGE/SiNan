# ADR-0008：统一身份与权限模型，协议侧分别映射，默认开启鉴权

- 状态：已接受（Phase 0）
- 日期：2026-12-21

## 背景

Nacos 3.3.1 默认对 SDK/gRPC、Admin、Console 全部开启鉴权，且 schema 不预置用户；Apollo 客户端鉴权需求（AccessKey 签名/无鉴权）与管理后台不同。设计文档要求客户端认证与管理后台认证必须区分。

## 决策

1. 统一 Identity 领域：用户、组织/团队、角色、权限、AccessKey、Token；提供 RBAC 与资源级授权（namespace/group/app 级）。
2. 协议侧映射：
   - Nacos：登录 `POST /v3/auth/user/login`（**扁平响应** `accessToken`/`tokenTtl`/`globalAdmin`/`username`）；HTTP 用 `accessToken` query/header 或 `Authorization: Bearer`；gRPC 用 payload `metadata.headers`。
   - Apollo：客户端按官方约定（AccessKey 签名或无鉴权）；管理面使用 SiNan 统一鉴权。
3. **默认开启鉴权**，并提供「首次管理员初始化」流程（等价 `POST /v3/auth/user/admin`，仅当无全局管理员时可用）。
4. 鉴权失败的可观察行为需与实测一致（HTTP 403 + `code:10001` + 内嵌 401 文案；错误口令 403 纯文本）。
5. 匿名访问仅限显式标记资源，默认关闭。

## 后果

- 正面：与 Nacos 3.3 默认行为一致，SDK 可直接接入。
- 负面：必须实现首启流程与权限模型，增加 Phase 2 工作量。

## 关联

`docs/research/nacos-authentication.md`、`docs/research/apollo-protocol.md`
