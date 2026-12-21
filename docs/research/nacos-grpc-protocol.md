# Nacos 3.3.1 gRPC 协议（服务端实现级）

研究基线：`alibaba/nacos` tag **3.3.1**，commit `a82b95acd29f0a69c6701b4c7d9e68d423c58458`。
结论均给出源码依据（路径相对 `.research/nacos`）；标注「实测」的条目来自 `tests/verification/rednb-nacos-probe` 对真实 `nacos/nacos-server:v3.3.1` 的运行结果（`docs/research/verification/rednb-nacos-3.3.1-results.json`）。

## 1. 传输层定义（proto）

文件：`api/src/main/proto/nacos_grpc_service.proto`（整文件）

```proto
syntax = "proto3";
import "google/protobuf/any.proto";
import "google/protobuf/timestamp.proto";
option java_multiple_files = true;
option java_package = "com.alibaba.nacos.api.grpc.auto";

message Metadata {
  string type = 3;                    // 请求/响应简单类名
  string clientIp = 8;
  map<string, string> headers = 7;    // 业务头（含鉴权身份）
}

message Payload {
  Metadata metadata = 2;
  google.protobuf.Any body = 3;       // JSON 字节，type_url 为空
}

service Request {
  rpc request (Payload) returns (Payload);                        // 全部业务请求（unary）
}

service BiRequestStream {
  rpc requestBiStream (stream Payload) returns (stream Payload);  // 连接建立 + 推送 + ACK
}
```

关键事实与依据：

| 事实 | 依据 |
| --- | --- |
| 无 proto package，服务全名即 `Request` / `BiRequestStream` | `api/src/main/proto/nacos_grpc_service.proto` |
| 业务请求只有 unary `/Request/request`；双向流只承载连接建立、服务端推送与 ACK | 同上；实测 RedNb.Nacos 2.3.0 行为一致 |
| `metadata.type` = 请求/响应简单类名 | `common/src/main/java/com/alibaba/nacos/common/remote/PayloadRegistry.java:48-51` |
| `body` 是 JSON 字节放入 `Any.value`，不设置 `type_url` | `common/src/main/java/com/alibaba/nacos/common/remote/client/grpc/GrpcUtils.java:67,87,104` |
| `metadata.clientIp` = 客户端本机 IP；`metadata.headers` = 请求头 | `GrpcUtils.convert(Request)` |
| 请求体 JSON 不含 headers（序列化前清空、序列化后恢复） | `GrpcUtils.convertRequestToByte` |
| 服务端按 `metadata.type` 反查类并反序列化 | `PayloadRegistry.java:36-51` |

SiNan 结论：gRPC 表面只有 2 个方法，但必须实现完整的 `metadata.type` 分派；`type_url` 必须留空（SDK 依赖此约定）。

## 2. 请求/响应基类

| 类型 | 字段 | 依据 |
| --- | --- | --- |
| `Request`（抽象） | `headers`（`TreeMap`，大小写不敏感）、`requestId` | `api/src/main/java/com/alibaba/nacos/api/remote/request/Request.java` |
| `Response`（抽象） | `resultCode`（默认 200）、`errorCode`、`message`、`requestId`；`isSuccess()` 即 `resultCode == 200` | `api/src/main/java/com/alibaba/nacos/api/remote/response/Response.java` |
| `ResponseCode` | `SUCCESS(200)`、`FAIL(500)` | `api/src/main/java/com/alibaba/nacos/api/remote/response/ResponseCode.java` |
| `ServerRequest` | 服务端主动下发请求基类（含 `module`） | `api/src/main/java/com/alibaba/nacos/api/remote/request/ServerRequest.java` |
| `InternalRequest` | 内部请求基类（`ConnectionSetupRequest`、`PushAckRequest` 继承） | `api/src/main/java/com/alibaba/nacos/api/remote/request/InternalRequest.java` |

## 3. 连接建立与生命周期

### 3.1 建连

1. server 列表来源：静态配置 / 地址服务器（`address` 模块提供 `GET /nacos/serverList`，见 `address/src/test/java/com/alibaba/nacos/address/controller/ServerListControllerTest.java:91`）。
2. gRPC 端口 = 主端口 + 1000（8848 → 9848）。实测：RedNb `NacosClientOptions.GrpcPortOffset` 默认 1000。
3. 客户端在双向流上发送 `ConnectionSetupRequest`：`clientVersion`、`tenant`、`labels`（`Map<string,string>`）、`abilityTable`（`Map<string,bool>`），并继承 `headers`/`requestId`。
   依据：`api/src/main/java/com/alibaba/nacos/api/remote/request/ConnectionSetupRequest.java`。
4. 服务端回 `SetupAckResponse`；客户端另有 `SetupAckRequest`。
   依据：`api/src/main/java/com/alibaba/nacos/api/remote/response/SetupAckResponse.java`、`.../request/SetupAckRequest.java`。
   实测：RedNb 对 SetupAck 有约 3s 超时（见 `rednb-nacos-analysis.md`）。

### 3.2 保活与健康检查

| 机制 | 说明 | 依据 |
| --- | --- | --- |
| `HealthCheckRequest` / `HealthCheckResponse` | 客户端与服务端均可发起 | `common/src/test/java/com/alibaba/nacos/common/remote/client/RpcClientTest.java:412,1147` |
| `ServerCheckRequest` / `ServerCheckResponse` | 客户端探测服务端 | `api/src/main/java/com/alibaba/nacos/api/remote/request/ServerCheckRequest.java` |
| `ClientDetectionRequest` / `ClientDetectionResponse` | 服务端探测客户端 | `api/src/main/java/com/alibaba/nacos/api/remote/request/ClientDetectionRequest.java` |
| `ConnectResetRequest` / `ConnectResetResponse` | 服务端要求客户端重连 | `api/src/main/java/com/alibaba/nacos/api/remote/request/ConnectResetRequest.java` |
| 连接事件 | `notifyClientConnected` / `notifyClientDisConnected` | `core/src/main/java/com/alibaba/nacos/core/remote/ConnectionManager.java:121,166` |

### 3.3 推送与 ACK

- 服务端推送使用 `ServerRequest` 子类（`ConfigChangeNotifyRequest`、`NotifySubscriberRequest`），经双向流下发。
- 客户端回 `PushAckRequest`：`PushAckRequest.build(requestId, success)`（`api/src/main/java/com/alibaba/nacos/api/remote/request/PushAckRequest.java:39`）。
- 实测：配置监听推送约 80–140ms；命名订阅推送约 550–620ms；容器重启后配置监听约 11.9s 恢复、命名订阅约 5ms 恢复。

## 4. 必须支持的 type 常量（SiNan 服务端表面）

### 4.1 连接/通用

`ConnectionSetupRequest`、`SetupAckRequest`、`SetupAckResponse`、`HealthCheckRequest`、`HealthCheckResponse`、`ServerCheckRequest`、`ServerCheckResponse`、`ClientDetectionRequest`、`ClientDetectionResponse`、`ConnectResetRequest`、`ConnectResetResponse`、`PushAckRequest`、`ErrorResponse`。
依据：`api/src/main/java/com/alibaba/nacos/api/remote/{request,response}/*.java`。

### 4.2 Config

| type | 关键字段 | 依据 |
| --- | --- | --- |
| `ConfigQueryRequest` | 继承 `dataId`/`group`/`tenant`；新增 `tag`、`localMd5` | `api/.../config/remote/request/AbstractConfigRequest.java:30,32,34`；`ConfigQueryRequest.java:27,29,40` |
| `ConfigQueryResponse` | `content`、`encryptedDataKey`、`contentType`、`md5`、`lastModified`、`isBeta`、`tag`；常量 `CONFIG_NOT_FOUND=300`、`CONFIG_NOT_MODIFIED=304`（3.3.0 新增）、`CONFIG_QUERY_CONFLICT=400`、`NO_RIGHT=403` | `api/.../config/remote/response/ConfigQueryResponse.java` |
| `ConfigPublishRequest` | 继承三元组 + `content`、`casMd5`、`additionMap` | `api/.../config/remote/request/ConfigPublishRequest.java:28-34` |
| `ConfigRemoveRequest` | 继承三元组 | `api/.../config/remote/request/ConfigRemoveRequest.java:25` |
| `ConfigPublishResponse` / `ConfigRemoveResponse` | 继承 `Response` | `api/.../config/remote/response/*` |
| `ConfigBatchListenRequest` | `listen`（默认 true）、`configListenContexts[] = {group, md5, dataId, tenant}` | `api/.../config/remote/request/ConfigBatchListenRequest.java:28,33,35,90` |
| `ConfigChangeBatchListenResponse` | `changedConfigs[] = {group, dataId, tenant}` | `api/.../config/remote/response/ConfigChangeBatchListenResponse.java:31,84` |
| `ConfigChangeNotifyRequest`（推送） | `dataId`、`group`、`tenant` | `api/.../config/remote/request/ConfigChangeNotifyRequest.java:28-36` |
| `ConfigChangeNotifyResponse` | 继承 `Response` | `api/.../config/remote/response/ConfigChangeNotifyResponse.java:26` |
| `ConfigFuzzyWatchRequest` | `groupKeyPattern`、`receivedGroupKeys`、`watchType`、`isInitializing` | `api/.../config/remote/request/ConfigFuzzyWatchRequest.java:33-50` |
| `ConfigFuzzyWatchChangeNotifyRequest` | `groupKey`、`changeType` | `api/.../config/remote/request/ConfigFuzzyWatchChangeNotifyRequest.java:27-37` |
| `ConfigFuzzyWatchSyncRequest` | `groupKeyPattern`、`contexts[{changedType,...}]`、`syncType`、`totalBatch`、`currentBatch` | `api/.../config/remote/request/ConfigFuzzyWatchSyncRequest.java:32-51,144,152` |
| `ConfigFuzzyWatchResponse` / `ConfigFuzzyWatchSyncResponse` / `ConfigFuzzyWatchChangeNotifyResponse` | 继承 `Response` | `api/.../config/remote/response/*` |
| `ConfigChangeClusterSyncRequest` / `Response`、`ClientConfigMetricRequest` / `Response` | 集群内部同步与客户端指标 | `api/.../config/remote/**` |

### 4.3 Naming

| type | 关键字段 | 依据 |
| --- | --- | --- |
| `AbstractNamingRequest` | `namespace`、`serviceName`、`groupName` | `api/.../naming/remote/request/AbstractNamingRequest.java:30,32,34` |
| `InstanceRequest` | `type`（`registerInstance` / `deregisterInstance`）、`instance` | `api/.../naming/remote/request/InstanceRequest.java:26-30` |
| `BatchInstanceRequest` | `type`（`batchRegisterInstance` / `batchDeregisterInstance`）、`instances[]` | `api/.../naming/remote/request/BatchInstanceRequest.java:28-35` |
| `PersistentInstanceRequest` | `type`、`instance` | `api/.../naming/remote/request/PersistentInstanceRequest.java:26-30` |
| `InstanceResponse` / `BatchInstanceResponse` | `type` 回显 | `api/.../naming/remote/response/InstanceResponse.java:26-28` |
| `ServiceQueryRequest` | `cluster`、`healthyOnly`、`udpPort` | `api/.../naming/remote/request/ServiceQueryRequest.java:24-30` |
| `QueryServiceResponse` | `serviceInfo` | `api/.../naming/remote/response/QueryServiceResponse.java:28-30` |
| `SubscribeServiceRequest` | `subscribe`、`clusters` | `api/.../naming/remote/request/SubscribeServiceRequest.java:24-28` |
| `SubscribeServiceResponse` | `serviceInfo` | `api/.../naming/remote/response/SubscribeServiceResponse.java:27-29` |
| `NotifySubscriberRequest`（推送） | `namespace`、`serviceName`、`groupName`、`serviceInfo` | `api/.../naming/remote/request/NotifySubscriberRequest.java:29-37` |
| `ServiceListRequest` | `pageNo`、`pageSize`、`selector` | `api/.../naming/remote/request/ServiceListRequest.java:24-30` |
| `NamingFuzzyWatch*`（3 项） | Nacos 3.0 Fuzzy Watch | `api/.../naming/remote/request/*` |

`NamingRemoteConstants`（`api/.../naming/remote/NamingRemoteConstants.java`）取值：
`registerInstance`、`batchRegisterInstance`、`deregisterInstance`、`queryService`、`subscribeService`、`notifySubscriber`、`listService`、`forwardInstance`、`forwardHeartBeat`。

### 4.4 负载结构

- `ServiceInfo`（`api/src/main/java/com/alibaba/nacos/api/naming/pojo/ServiceInfo.java:38-74`）：
  `name`、`groupName`、`clusters`、`cacheMillis`、`hosts: List<Instance>`、`lastRefTime`、`checksum`、`allIps`、`reachProtectionThreshold`。
- `Instance`（`api/src/main/java/com/alibaba/nacos/api/naming/pojo/Instance.java:40-96`）：
  `instanceId`、`ip`、`port`、`weight`、`healthy`、`enabled`、`ephemeral`、`clusterName`、`serviceName`、`metadata`。

## 5. 配置监听时序（服务端必须实现）

```
Client                                        Server
  |  (bidi) ConnectionSetupRequest  --------->  |
  |  <------------------------- SetupAckResponse
  |  (unary) ConfigBatchListenRequest{listen, contexts[{dataId,group,tenant,md5}]} ->
  |  <----------- ConfigChangeBatchListenResponse{changedConfigs[]}
  |  (unary) ConfigQueryRequest{dataId,group,tenant,tag,localMd5} ->
  |  <----------- ConfigQueryResponse{content,md5,contentType,lastModified,...}
  |                                              | 配置变更事件
  |  <---- (bidi) ConfigChangeNotifyRequest{dataId,group,tenant}
  |  (bidi) PushAckRequest{requestId, success} ->
  |  (unary) ConfigQueryRequest(localMd5=旧) ->   | md5 相同 -> errorCode 304
```

服务端语义依据：

- 批量监听：逐 context 计算 `groupKey = GroupKey2.getKey(dataId, group, namespaceId)`；`listen=true` → `addListen(groupKey, md5, connectionId, ...)`，并用 `ConfigCacheService.isUptodate(groupKey, md5, clientIp, tag, appLabels)` 决定是否返回变更；`listen=false` → `removeListen`。
  依据：`config/src/main/java/com/alibaba/nacos/config/server/remote/ConfigChangeBatchListenRequestHandler.java:49-99`。
- 查询：`localMd5` 与服务端 md5 一致 → `CONFIG_NOT_MODIFIED(304)` 且不返回内容；不存在 → `CONFIG_NOT_FOUND(300)`；tag 场景 → `SPECIAL_TAG_CONFIG_NOT_FOUND`。
  依据：`config/src/main/java/com/alibaba/nacos/config/server/remote/ConfigQueryRequestHandler.java:108,121-125,141,169,182,234,250,265,274`。
- 监听接口带 `@Secured(action=READ, signType=CONFIG)` 与 `@TpsControl(pointName="ConfigListen")`（同上 :57-59）。
- 实测：删除配置推送 `content=null`；发布后读后写需轮询约 120–140ms 才收敛。

## 6. 命名订阅时序（服务端必须实现）

```
Client                                        Server
  |  ConnectionSetupRequest ->                  |
  |  SubscribeServiceRequest{namespace,serviceName,groupName,subscribe,clusters} ->
  |  <-- SubscribeServiceResponse{serviceInfo}   | 首次全量（含健康保护阈值）
  |  <-- (bidi) NotifySubscriberRequest{serviceInfo} | 实例变更推送
  |  PushAckRequest ->
  |  ServiceQueryRequest{cluster,healthyOnly,udpPort} ->
  |  <-- QueryServiceResponse{serviceInfo}
```

依据：`naming/src/main/java/com/alibaba/nacos/naming/remote/rpc/handler/SubscribeServiceRequestHandler.java:56-101`（注册 `Subscriber`，返回 `selectInstancesWithHealthyProtection` 结果）；推送实现 `naming/src/main/java/com/alibaba/nacos/naming/push/v2/executor/PushExecutorRpcImpl.java:48,57`。
实测：订阅推送含 `added`/`removed` 实例；服务端重启后订阅可自动恢复。

## 7. 鉴权在 gRPC 上的传递

- 身份参数取自请求 headers（即 `Payload.metadata.headers`），服务端按鉴权插件 `identityNames()` 过滤。
- 默认插件身份名：`Authorization`、`accessToken`、`username`、`password`。
  依据：`plugin-default-impl/nacos-default-auth-plugin/src/main/java/com/alibaba/nacos/plugin/auth/impl/AbstractNacosAuthPluginService.java:64-66` 及 `IDENTITY_NAMES`。
- token 解析：`Authorization: Bearer <token>` 优先，其次 `accessToken`（同文件 `resolveToken`）。
- 远端 IP 取 `X-Real-IP` 头：`auth/src/main/java/com/alibaba/nacos/auth/context/GrpcIdentityContextBuilder.java`。
- 实测：RedNb 将 JWT 放在 payload `metadata.headers["accessToken"]`。

## 8. SiNan 实现要点与风险

1. 必须精确复刻 `metadata.type` 简单类名与 JSON 字段名。
2. `Any.type_url` 必须留空，body 为 JSON。
3. 必须实现 `ConfigBatchListenRequest` 的 md5 比对、`ConfigChangeNotifyRequest` 推送与 `PushAckRequest` 处理。
4. 3.3.0 起 `ConfigQueryResponse` 支持 304（md5 未变）；旧 SDK 可能不识别，需要兼容策略。
5. Fuzzy Watch 是独立表面（`ConfigFuzzyWatch*` / `NamingFuzzyWatch*`），首版可标记「部分支持」。
6. 双向流必须支持服务端主动推送、客户端 ACK，以及连接断开后的订阅恢复（redo）。

## 9. 未解决问题 / 待验证项

- `SetupAckResponse` 字段与客户端超时策略需在实现前再核对（目前仅确认类型存在）。
- 服务端推送失败后的重试/重传策略（次数、间隔）需从推送执行器与客户端 `RpcClient` 进一步确认。
- `ConfigFuzzyWatchSyncRequest` 的分批语义与 `FINISH_FUZZY_WATCH_INIT_NOTIFY` 需在实现 Fuzzy Watch 前补齐。
- 集群内部同步请求（`ConfigChangeClusterSyncRequest`、`DistroDataRequest`）不属于客户端表面，SiNan 可自研，但必须保证多节点最终一致。

## 10. Phase 6 实现补充（对真实 SDK 验证后确认）

以下三条无法仅凭 Nacos 服务端源码得出，由 SiNan 实现并用 RedNb.Nacos 2.3.0 端到端验证后确认；详见 ADR-0017。

### 10.1 连接 ID 由服务端分配、客户端回传

- 客户端在 `ServerCheckRequest` 之后读取 `ServerCheckResponse.connectionId`，并在**之后每个** payload 的 `metadata.headers["connectionId"]` 中回传（`ServerCheckRequest` 本身携带的是客户端本地 `clientId`）。
- 双向流的 `ConnectionSetupRequest` 同样携带该 header，因此它才是关联 unary 调用与双向流的可靠键。
- 服务端必须按该 header 建连接，而不是按 HTTP/2 传输 ID：unary 与双向流可能落在不同的 HTTP/2 连接上，按传输 ID 建键会让监听/订阅注册在没有 Writer 的连接上，推送被静默丢弃。

### 10.2 租户必须原样回显

- 客户端本地缓存键为 `dataId+group`（租户为空）或 `dataId+group+tenant`（租户非空）。
- `ConfigChangeNotifyRequest.tenant` 与 `ConfigChangeBatchListenResponse.changedConfigs[].tenant` 若被服务端归一化（例如空值改成 `public`），客户端将查不到缓存条目，**既不回调也不报错**。
- 结论：服务端归一化只用于自身存储与查询，回给客户端的值必须与客户端发出的一致。

### 10.3 订阅的集群串必须原样回显

- 客户端订阅回调键为 `NamingServiceInfo.GetKey(name, groupName, clusters)`，即 `group@@service`（clusters 为空）或 `group@@service@@clusters`。
- `NotifySubscriberRequest.serviceInfo.clusters` 若填入实例集群的并集（例如 `DEFAULT`），而客户端订阅时未指定集群（键为 `group@@service`），则回调永远不会被触发。
- 结论：推送与订阅响应中的 `serviceInfo.clusters` 必须回显客户端请求里的集群串。

### 10.4 客户端会因订阅响应触发一次初始事件

- `SubscribeAsync` 会把 `SubscribeServiceResponse.serviceInfo` 交给本地 holder 做变更检测，缓存中尚无该服务时即视为变更并触发一次订阅回调。
- 因此「收到第一个订阅事件」不等于「收到服务端推送」；验证推送时必须等待包含预期新实例的事件。
