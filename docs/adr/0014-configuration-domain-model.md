# ADR-0014：配置领域模型（协议中立核心 + 协议特定坐标与双表示）

- 状态：已接受（Phase 3）
- 日期：2026-12-21

## 背景

设计文档要求 Apollo 与 Nacos 不能共用一个强行抽象的协议模型，协议语义不能在转换中丢失；同时 Phase 3 需要独立的配置领域核心能力（Namespace、配置项、版本、发布、历史、回滚、事件、缓存、订阅）。

## 决策

1. **协议判别 + 原样坐标**：`ConfigScope` 带 `Protocol` 判别，并原样保存两套坐标：
   - Apollo：`AppId` / `Environment` / `Cluster` / `NamespaceName`。
   - Nacos：`NamespaceId`（tenant）/ `Group` / `DataId`。
   每套坐标有各自的**部分唯一索引**，互不干扰。
2. **双表示，禁止有损转换**：
   - Apollo 作用域使用**键值条目**（草稿 `config.items`），发布时生成 `configurations` 映射。
   - Nacos 作用域使用**原始内容 + 类型 + md5**，条目接口对其返回 400。
   - `ConfigVersion` 同时保留条目快照与内容，二者按协议择一使用。
3. **版本不可变，发布是原子操作**：一次发布在同一事务内写入 `ConfigVersion`、`ConfigRelease`、`ConfigReleaseHistory` 与 Outbox 事件，并递增作用域版本号。
4. **回滚**：回滚生成**新的发布**（指向历史版本），历史记录 `Operation=Rollback`；不修改或删除历史发布。
5. **并发**：`ConfigScope` 使用 `xmin` 乐观并发令牌（Npgsql 将 `uint` 并发令牌映射到 `xmin`）；冲突返回 409。
6. **一致性与可见性**（ADR-0003）：提交后本节点缓存立即失效并写入最新发布，进程内订阅者立即收到通知；其他节点通过配置事件通道收到同一事件后转发到本地订阅者。事件带节点标识，避免回环重复通知。
7. **订阅键**：Apollo 使用发布消息键（集群变体 + `default` 变体），Nacos 使用 group key（`dataId+group+tenant`）。订阅是**连接绑定**的内存状态，不落库（长轮询与 gRPC 推送连接本身就是订阅载体）。
8. **授权**：Apollo 作用域按 `App` 资源、Nacos 作用域按 `Namespace` 资源做资源级授权；全局权限码与资源授权任一满足即可，且 `Edit` 不蕴含 `Publish`（ADR-0013）。

## 后果

- 正面：两套协议语义零丢失，适配器只需做坐标映射；发布/回滚/历史/事件语义清晰且可测试。
- 负面：实体字段较多（两套坐标）；灰度（Apollo gray rule、Nacos tag/beta）尚未建模，留到 Phase 4/6。

## 验证证据

- 单元测试：坐标与订阅键、md5、条目排序、通知器、缓存。
- 集成测试（真实 PostgreSQL）：Apollo 条目→发布→变更通知→回滚→历史；Nacos 内容发布与 md5；权限与资源授权；并发冲突；Outbox 事件。
