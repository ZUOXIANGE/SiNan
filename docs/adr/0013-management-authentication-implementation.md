# ADR-0013：管理认证实现（JWT、首次管理员、权限过滤器与审计过滤器）

- 状态：已接受（Phase 2）
- 日期：2026-12-21

## 背景

ADR-0008 定义了统一身份与权限模型。Phase 2 需要可运行的实现，并满足验收：角色权限隔离、未授权请求被拒绝、管理操作可审计。

## 决策

1. **令牌**：管理 API 使用 HS256 JWT（`Microsoft.AspNetCore.Authentication.JwtBearer` 校验，`System.IdentityModel.Tokens.Jwt` 签发）。令牌携带用户与角色；权限与资源授权**每次请求在服务端评估**，保证撤权立即生效。
2. **登录响应形状**：与 Nacos 3.3 一致的扁平对象 `{"accessToken","tokenTtl","globalAdmin","username"}`（ADR-0008）。
3. **首次管理员**：`POST /api/v1/auth/bootstrap`，仅当系统内没有任何用户时可用，否则返回 409；创建用户同时初始化系统角色（`super-admin`、`auditor`、`operator`、`viewer`）。
4. **权限模型**：
   - 全局权限码目录（`PermissionCodes`）由代码维护，角色引用权限码。
   - 资源级授权使用 `ResourceGrant`（主体：用户/角色；资源：namespace/group/app/service；动作：View/Edit/Publish/Rollback/Delete/Manage）。
   - **Edit 不蕴含 Publish/Rollback/Delete**，仅 `Manage` 覆盖全部动作（设计文档 6.4）。
5. **强制点**：`RequirePermissionFilter` 在端点上校验认证与权限码（401/403）；`AuditEndpointFilter` 为每个管理端点写审计（操作人、时间、操作类型、资源、前后数据、来源、TraceId、结果、失败原因），被拒绝的请求同样记录。
6. **审计不可删**：审计为 append-only，只有查询接口。
7. **密码**：PBKDF2-HMAC-SHA256（210000 次迭代，16 字节盐，32 字节密钥），校验为常量时间；登录对未知用户做等时校验以避免用户枚举。

## 后果

- 正面：验收标准可由自动化测试覆盖；权限与审计集中在过滤器中，端点保持薄。
- 负面：每次请求查询权限（后续可加缓存）；令牌无法在过期前撤销（依赖权限实时评估与用户禁用）。

## 验证证据

- 单元测试：密码哈希、令牌签发与校验、授权评估矩阵、资源授权语义。
- 集成测试（真实 PostgreSQL）：未认证 401、bootstrap 201/409、错误口令 401、viewer 被拒 403、审计含成功与被拒记录。
- 运行时验证：开发库上 bootstrap → login → me → audit 全链路通过。
