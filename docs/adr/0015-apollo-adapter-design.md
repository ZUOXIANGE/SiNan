# ADR-0015：Apollo 适配器设计（环境前缀、通知键、灰度与公共 namespace）

- 状态：已接受（Phase 4）
- 日期：2026-12-21

## 背景

Phase 4 要求官方 Apollo SDK 不改代码即可接入，并覆盖 Config API、Meta API、Notification 长轮询、Release 与灰度发布。Phase 0 已完成协议与 SDK 行为调研（`docs/research/apollo-*.md`），并用真实 Apollo 3.1.0 抓取过报文。

## 决策

1. **适配器只做协议映射**：所有读写经由应用层（`ConfigService`、`ApolloConfigQueryService`），适配器不接触数据库（ADR-0002）。
2. **环境路由**：Apollo 每个环境独立部署 Config Service；SiNan 单主机多环境，因此提供 `/apollo/{env}` 前缀端点，根路径端点使用配置的默认环境。Meta 返回的 `homepageUrl` 包含环境前缀，官方 SDK 可直接发现。
3. **通知键双轨**：
   - 协议键 `{appId}+{cluster}+{namespace}`（含 `default` 变体）用于长轮询响应的 `messages.details`。
   - 内部键 `apollo:{env}:{appId}+{cluster}+{namespace}` 用于进程内通知与跨节点事件，避免不同环境的同名应用互相唤醒。
4. **notificationId**：使用作用域发布版本号（单调递增），替代 Apollo 的全局 `ReleaseMessage.Id`；仅当作用域存在发布（版本 > 0）时才产生通知。
5. **长轮询**：先订阅再检查（防漏通知），默认 60s 并钳制到 1..90s；超时返回 304，有变更立即返回 200；参数缺失或 `notifications` 非法返回 400；响应回写客户端原始命名空间大小写。
6. **读取语义**：集群回退链 `cluster → dataCenter → default`；命名空间不属于本应用时解析公共 namespace；自身发布覆盖公共发布；`releaseKey` 命中返回 304；未知命名空间返回 404。
7. **灰度**：分支 + 规则（appId 忽略大小写匹配，IP 与 label 为 OR，支持 `*`），灰度发布优先于正式发布；灰度发布与正式发布使用同一通知键（等价于 Apollo 用父 cluster 发消息）；放弃灰度后回落正式。
8. **全量同步**：不实现增量同步（`configSyncType`），始终返回全量 `configurations`；官方客户端会按 `configSyncType` 自动回退全量。
9. **Admin 兼容子集**：`/apps`、`/apps/{appId}/clusters/{cluster}/namespaces`、`.../items`、`.../releases`、`/releases/{id}/rollback`、`.../branches`；鉴权使用统一身份（Bearer）或显式配置的静态管理令牌，并强制 `config:*` 权限与资源授权。

## 后果

- 正面：官方 SDK 零改动接入（已实测）；协议语义与 Phase 0 调研一致。
- 负面：与 Apollo 存在有意差异（环境路由、notificationId 语义、灰度分支共享草稿、无增量同步、无 AccessKey 签名、Admin 为子集），均已写入兼容性矩阵。

## 验证证据

- 协议测试：Meta、配置读取（200/304/404）、长轮询（400/304/200）、集群回退、公共 namespace、灰度。
- 官方 SDK 测试：加载配置、发布后长轮询更新、回滚、按 label 命中灰度、通过 MetaServer 发现服务。
