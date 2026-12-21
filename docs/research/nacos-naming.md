# Nacos 3.3.1 命名（Naming / 服务注册发现）语义

研究基线：`alibaba/nacos` tag **3.3.1**，commit `a82b95acd29f0a69c6701b4c7d9e68d423c58458`。
「实测」条目来自 `tests/verification/rednb-nacos-probe` 对真实 `nacos/nacos-server:v3.3.1` 的运行结果。

## 1. 服务模型

| 概念 | 说明 | 依据 |
| --- | --- | --- |
| namespace | 隔离维度（`namespace` 字段） | `api/.../naming/remote/request/AbstractNamingRequest.java:30` |
| groupName | 分组，默认 `DEFAULT_GROUP` | 同上 :34 |
| serviceName | 服务名；与 group 组成 `groupedServiceName` | 同上 :32；`SubscribeServiceRequestHandler.java:93` |
| cluster | 集群名（`clusterName` / `clusters`） | `Instance.java:86`；`SubscribeServiceRequest.java:28` |
| instance | `instanceId`、`ip`、`port`、`weight`、`healthy`、`enabled`、`ephemeral`、`clusterName`、`serviceName`、`metadata` | `api/src/main/java/com/alibaba/nacos/api/naming/pojo/Instance.java:40-96` |
| ServiceInfo | `name`、`groupName`、`clusters`、`cacheMillis`、`hosts`、`lastRefTime`、`checksum`、`allIps`、`reachProtectionThreshold` | `api/src/main/java/com/alibaba/nacos/api/naming/pojo/ServiceInfo.java:38-74` |

## 2. 临时实例 vs 持久化实例

| 维度 | 临时实例（ephemeral=true） | 持久化实例（ephemeral=false） |
| --- | --- | --- |
| 注册方式 | gRPC `InstanceRequest{type=registerInstance}`（连接绑定） | gRPC `PersistentInstanceRequest` / `InstanceRequest`（ephemeral=false）；HTTP `POST /v3/client/ns/instance` |
| 生命周期 | 与 gRPC 连接绑定；连接断开即注销 | 持久化存储，需主动健康检查或心跳 |
| 一致性 | Distro（AP，最终一致） | 持久层一致性（Raft/DB） |
| 过期剔除 | 连接断开触发 `ClientEvent.ClientDisconnectEvent` → 清理实例 | 由健康检查/心跳决定 |
| 实测 | 注册后 `healthy=true`；服务端重启后临时实例消失 | 注册后 `healthy=false`（需健康检查通过） |

依据：

- 连接事件：`core/src/main/java/com/alibaba/nacos/core/remote/ConnectionManager.java:121,166`；
  Distro 处理断开：`naming/src/main/java/com/alibaba/nacos/naming/consistency/ephemeral/distro/v2/DistroClientDataProcessor.java:97,129`。
- **服务级 ephemeral 约束（实测）**：在已存在临时实例的服务上注册持久实例会被拒绝：
  `errCode: 400, errMsg: Current service DEFAULT_GROUP@@<name> is ephemeral service, can't register persistent instance.`
  → SiNan 必须实现同样的服务级 ephemeral 属性约束。

## 3. 客户端 API（注册/注销/查询/订阅）

### 3.1 gRPC（客户端主路径）

| 操作 | 请求 | 响应 | 依据 |
| --- | --- | --- | --- |
| 注册实例 | `InstanceRequest{type=registerInstance, instance}` | `InstanceResponse{type}` | `api/.../naming/remote/request/InstanceRequest.java:26-30`；`naming/.../remote/rpc/handler/InstanceRequestHandler.java:50,63-104` |
| 注销实例 | `InstanceRequest{type=deregisterInstance, instance}` | `InstanceResponse` | 同上 |
| 批量注册/注销 | `BatchInstanceRequest{type, instances[]}` | `BatchInstanceResponse` | `api/.../naming/remote/request/BatchInstanceRequest.java:28-35` |
| 持久实例 | `PersistentInstanceRequest{type, instance}` | `InstanceResponse` | `api/.../naming/remote/request/PersistentInstanceRequest.java:26-30` |
| 查询服务 | `ServiceQueryRequest{cluster, healthyOnly, udpPort}` | `QueryServiceResponse{serviceInfo}` | `api/.../naming/remote/request/ServiceQueryRequest.java:24-30` |
| 订阅/取消订阅 | `SubscribeServiceRequest{subscribe, clusters}` | `SubscribeServiceResponse{serviceInfo}` | `api/.../naming/remote/request/SubscribeServiceRequest.java:24-28` |
| 服务列表 | `ServiceListRequest{pageNo, pageSize, selector}` | `ServiceListResponse` | `api/.../naming/remote/request/ServiceListRequest.java:24-30` |

`NamingRemoteConstants`（`api/.../naming/remote/NamingRemoteConstants.java`）：
`registerInstance`、`batchRegisterInstance`、`deregisterInstance`、`queryService`、`subscribeService`、`notifySubscriber`、`listService`、`forwardInstance`、`forwardHeartBeat`。

### 3.2 HTTP（Client API，仅注册/注销/查询）

路径常量：`naming/src/main/java/com/alibaba/nacos/naming/misc/UtilsAndCommons.java:98,100`
（`V3_CLIENT_API_PATH = "/v3/client"`，`INSTANCE_V3_CLIENT_API_PATH = "/v3/client/ns/instance"`）。

控制器：`naming/src/main/java/com/alibaba/nacos/naming/controllers/v3/InstanceOpenApiController.java`

| 方法 | 路径 | 语义 | 行号 |
| --- | --- | --- | --- |
| POST | `/nacos/v3/client/ns/instance` | 注册实例；**带 `heartBeat=true` 时表示心跳**（实例不存在返回 `21003` 提示重新注册） | :94 |
| DELETE | `/nacos/v3/client/ns/instance` | 注销实例（不存在也返回成功） | :121 |
| GET | `/nacos/v3/client/ns/instance/list` | 查询实例列表（**不返回 `enabled=false` 实例**） | :154 |

控制器类注释明确：**HTTP 不支持订阅**，订阅必须走 gRPC（`InstanceOpenApiController.java` 类注释）。

心跳参数名是 **`heartBeat`**（不是 `beat`）。这与 RedNb HTTP 客户端使用的 `beat=true` 不一致（见 `rednb-nacos-analysis.md` 风险 ⑤），是已确认的兼容缺口。

## 4. 订阅与推送

1. 客户端发 `SubscribeServiceRequest{subscribe=true, clusters}`。
2. 服务端注册 `Subscriber`，返回**首次全量** `serviceInfo`（经 `selectInstancesWithHealthyProtection` 处理，含健康保护阈值）。
   依据：`naming/src/main/java/com/alibaba/nacos/naming/remote/rpc/handler/SubscribeServiceRequestHandler.java:56-101`。
3. 实例变更时，服务端经双向流推送 `NotifySubscriberRequest{namespace, serviceName, groupName, serviceInfo}`。
   依据：`naming/src/main/java/com/alibaba/nacos/naming/push/v2/executor/PushExecutorRpcImpl.java:48,57`。
4. 客户端回 `PushAckRequest`；断线后客户端重新订阅（redo）。

实测：

- 订阅推送延迟约 550–620ms，事件包含 `added`/`removed` 实例列表。
- 注销实例后推送 `removed=1`，实例列表不再包含该实例。
- 服务端容器重启后，命名订阅约 5ms 内恢复（订阅恢复机制有效）。

## 5. 权重、启停、集群与元数据

| 能力 | 语义 | 依据 |
| --- | --- | --- |
| weight | 负载均衡权重（默认 1.0），注册/更新可改 | `Instance.java:64` |
| enabled | `enabled=false` 表示下线；HTTP `/list` 不返回该类实例 | `Instance.java:74`；`InstanceOpenApiController.java:154` 注释 |
| healthy | 健康状态；持久实例初始为 false，需健康检查 | `Instance.java:69`；实测 |
| clusterName | 集群隔离；订阅可按 `clusters` 过滤 | `Instance.java:86`；`SubscribeServiceRequest.java:28` |
| metadata | 扩展键值；参与实例比较与路由 | `Instance.java:96` |
| 健康保护阈值 | `reachProtectionThreshold` / `allIps`，防止全量不健康导致空列表 | `ServiceInfo.java:72,74`；`SubscribeServiceRequestHandler.java:98-101` |

## 6. 多节点一致性（对 SiNan 的启示）

- 临时实例：Distro 协议（AP），实例状态随客户端连接在节点间传播；连接断开触发清理。
  依据：`naming/.../consistency/ephemeral/distro/v2/DistroClientDataProcessor.java:97,129`。
- 持久实例：走持久层一致性（`naming/.../consistency/persistent/**`）。
- SiNan 要求：
  - 临时实例**不能**每次心跳写 PostgreSQL；应使用 Redis/内存 + 定时持久化 + 过期清理，并明确多节点传播与故障恢复策略。
  - 订阅推送必须支持「首次全量 + 增量/全量推送 + 版本校验 + 断线重连全量重同步」。
  - 节点宕机后，订阅者必须最终拿到正确实例列表（避免长期不一致）。

## 7. Admin / Console 边界

- Admin（运维）：`/v3/admin/ns/**`（`InstanceControllerV3`、`ServiceControllerV3`、`ClusterControllerV3`、`HealthControllerV3`、`ClientControllerV3`、`OperatorControllerV3`）。
- Console（控制台）：`/v3/console/ns/**`（`ConsoleServiceController`、`ConsoleInstanceController`）。
- 客户端协议只涉及 `InstanceOpenApiController` 与 gRPC 表面；Admin/Console 属于管理能力，SiNan 可用统一管理 API 实现并单独映射。

## 8. SiNan 实现要点与风险

1. 必须实现服务级 ephemeral 约束（临时服务拒绝持久实例）。
2. 必须实现 gRPC 订阅 + `NotifySubscriberRequest` 推送 + `PushAckRequest`，且 HTTP 不提供订阅。
3. 心跳参数名必须与客户端一致（`heartBeat`）；对使用 `beat` 的 SDK 需明确兼容策略（记录差异）。
4. 持久实例健康检查必须有明确机制（主动探测或心跳），并解释初始 `healthy=false`。
5. 健康保护阈值（`reachProtectionThreshold`）会影响客户端拿到的实例列表，必须实现或明确标注差异。
6. 权重/启停/集群/元数据语义需与 `Instance` 字段一一对应。

## 9. 未解决问题 / 待验证项

- 持久实例健康检查的具体机制（探测方式、周期、失败阈值）需在实现前确认。
- Distro 在多节点下的传播细节（批量、延迟、冲突处理）需在多节点测试阶段验证。
- `ServiceListRequest.selector` 的选择器语义需在实现服务列表接口前确认。
- Fuzzy Watch（`NamingFuzzyWatch*`）首版范围待定。
