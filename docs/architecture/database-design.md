# SiNan 数据库设计

SiNan 使用 **PostgreSQL 19** 作为唯一的有状态存储，按领域划分 schema；**Redis 8** 只保存高频、可重建的状态
（临时实例 TTL、跨节点事件通道）。SiNan 自身不在本地文件系统保存任何状态。

映射由 EF Core 11 的 `IEntityTypeConfiguration` 定义（`src/SiNan.Infrastructure/Persistence/Configurations`），
迁移位于 `src/SiNan.Infrastructure/Persistence/Migrations`，由 `dotnet dotnet-ef database update` 或
`SiNan.Worker --migrate` 应用。

## Schema 总览

| Schema | 表 | 领域 |
| --- | --- | --- |
| `platform` | `outbox_messages` | 事务性 Outbox（跨节点事件） |
| `identity` | `users`、`roles`、`role_permissions`、`user_roles`、`access_keys` | 身份与 RBAC |
| `governance` | `resource_grants`、`approval_requests` | 资源授权与审批 |
| `audit` | `audit_entries` | 只追加审计 |
| `config` | `scopes`、`items`、`versions`、`releases`、`release_history`、`gray_rules` | 配置领域 |
| `registry` | `services`、`instances` | 服务与**持久**实例 |

## platform.outbox_messages

事务性 Outbox：业务写入与事件入队在同一事务提交，调度器（`OutboxDispatcherHostedService`）随后至少一次投递到
`IEventBus`（Redis pub/sub）。列：`Id`、`EventId`、`EventType`、`Namespace`、`ResourceId`、`Version`、
`Timestamp`、`Source`、`CorrelationId`、`Payload`、`Status`（Pending/Processed/Failed）、`Attempts`、
`NextAttemptAt`、`ProcessedAt`、`LastError`、`CreatedAt`。

`Source` 形如 `SiNan.Configuration@{nodeId}`，订阅端据此忽略本节点事件，避免回环。

## identity.*

- `users`：`Id`、`Username`（唯一）、`PasswordHash`（PBKDF2，带版本前缀与唯一盐）、`DisplayName`、`Email`、`Enabled`、时间戳。
- `roles`：`Id`、`Name`（唯一）、`Description`、`IsSystem`（内置角色不可删除）。
- `role_permissions`：`RoleId` + `PermissionCode`（权限码来自 `PermissionCodes` 目录）。
- `user_roles`：`UserId` + `RoleId`。
- `access_keys`：`Id`、`UserId`、`Key`、`SecretHash`、`Description`、时间戳。

内置角色：`super-admin`、`auditor`、`operator`、`viewer`（`IdentityService.EnsureSystemRolesAsync`）。

## governance.*

- `resource_grants`：`Id`、`SubjectType`（User/Role）、`SubjectId`、`ResourceType`（Global/Namespace/Group/App/Service）、
  `ResourceId`（`*` 表示全部）、`Actions`（View/Edit/Publish/Rollback/Delete/Manage 的位标志）、
  `CreatedBy`、`CreatedAt`。**Edit 不蕴含 Publish/Rollback/Delete**，只有 `Manage` 覆盖全部动作。
- `approval_requests`：`Id`、`Operation`、`ResourceType`、`ResourceId`、`PayloadJson`、`RequestedBy`、
  `RequestedByName`、`Reason`、`Status`（Pending/Approved/Rejected/Executed/Failed）、`CreatedAt`、
  `DecidedBy`、`DecidedByName`、`DecidedAt`、`DecisionComment`、`ResultJson`。
  约束：请求人不能批准自己的请求；已决定的请求不可再次决定。

## audit.audit_entries

只追加。每条记录：`Id`、`OccurredAt`、`ActorId`、`ActorName`、`OperationType`、`ResourceType`、`ResourceId`、
`BeforeJson`、`AfterJson`、`Source`、`TraceId`、`Result`（Success/Failure/Denied）、`FailureReason`、
`RequestMethod`、`RequestPath`。管理操作、MCP 工具调用与被拒绝的请求都会记录。

## config.*

- `scopes`：一个作用域对应一个 Apollo 命名空间或一个 Nacos `dataId`。列：`Id`、`Protocol`、`AppId`、`Environment`、
  `Cluster`、`NamespaceName`、`NamespaceId`、`Group`、`DataId`、`Format`、`IsPublic`、`LatestVersion`、
  `DraftContent`、时间戳。并发控制使用 `xmin` 乐观锁。
- `items`：键值条目（仅 Apollo 作用域使用）。`ScopeId`、`Key`、`Value`、`Type`、`Comment`、`LineNumber`、`UpdatedBy`、`UpdatedAt`。
- `versions`：不可变版本快照，`ItemsJson` 保存条目数组。
- `releases`：发布记录，`Version`、`ReleaseKey`、`Name`、`Comment`、`Content`、`Md5`、`BranchName`、`IsAbandoned`、`PublishedBy`、`PublishedAt`。
- `release_history`：操作流水（Publish/Rollback/GrayPublish/GrayRuleUpdate/GrayMerge/Abandon）。
- `gray_rules`：灰度分支与规则（`ClientAppId`、`ClientIpList`、`ClientLabelList`），状态 Active/Deleted。

通知键（进程内与跨节点）：

- Apollo 内部键 `apollo:{env}:{appId}+{cluster}+{namespace}`（含环境前缀，避免跨环境唤醒）；
- Apollo 协议键 `{appId}+{cluster}+{namespace}`（用于长轮询响应 `messages.details`）；
- Nacos 键 `{dataId}+{group}+{namespaceId}`。

## registry.*

- `services`：`Id`、`NamespaceId`、`GroupName`、`ServiceName`、`IsEphemeral`、`ProtectionThreshold`、`CreatedAt`；
  服务键为 `{namespaceId}@@{groupName}@@{serviceName}`。
- `instances`：**仅持久实例**落库。`Id`、`ServiceId`、`Ip`、`Port`、`Weight`、`Healthy`、`Enabled`、
  `ClusterName`、`Metadata`、`CreatedAt`。持久实例由 `InstanceHealthCheckHostedService` 主动探测。

## Redis 状态（不落库）

| 键 | 内容 |
| --- | --- |
| `sinan:registry:ephemeral:{serviceKey}` | 临时实例 hash（心跳只刷新过期时间） |
| `sinan:registry:ephemeral:expiry` | 过期 sorted set（score 为过期时间戳） |
| `sinan.events.configuration` | 配置事件 pub/sub 通道 |
| `sinan.events.registry` | 注册中心事件 pub/sub 通道 |

Redis 故障时临时实例会丢失，客户端重新注册即可恢复（已知问题 R1）。

## 迁移与回滚

- 迁移是**前向**的，EF Core 不提供自动降级；升级前必须备份（运维指南第 5 节）。
- 生产由 Helm 的 `pre-install`/`pre-upgrade` Job 运行 `SiNan.Worker --migrate`，API 副本关闭启动迁移，避免并发迁移。
