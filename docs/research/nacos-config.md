# Nacos 3.3.1 配置（Config）语义

研究基线：`alibaba/nacos` tag **3.3.1**，commit `a82b95acd29f0a69c6701b4c7d9e68d423c58458`。
「实测」条目来自 `tests/verification/rednb-nacos-probe` 对真实 `nacos/nacos-server:v3.3.1` 的运行结果。

## 1. 配置模型

| 概念 | 说明 | 依据 |
| --- | --- | --- |
| namespace（tenant） | 配置隔离维度；客户端传 `tenant`/`namespaceId`；`public` 为默认命名空间 | `api/.../config/remote/request/AbstractConfigRequest.java:30,32,34` |
| group | 分组，默认 `DEFAULT_GROUP` | 同上 |
| dataId | 配置标识 | 同上 |
| content / contentType | 内容与类型（properties/json/yaml/xml/text 等） | `api/.../config/remote/response/ConfigQueryResponse.java` |
| md5 | 内容摘要，监听与增量判断的核心 | `ConfigQueryResponse.java`（`md5`）；`ConfigQueryRequest.java:40`（`localMd5`） |
| encryptedDataKey | 加密配置的数据密钥 | `ConfigQueryResponse.java`（`encryptedDataKey`） |
| tag / beta / gray | 灰度维度：`tag`、`isBeta`、管理端 gray 接口 | `ConfigQueryResponse.java`；`ConfigControllerV3.java:400,435,462,509,536` |
| 历史版本 | 配置历史（管理端接口） | `config/.../controller/v3/ConfigControllerV3.java` |

## 2. 客户端可用的读写路径（3.3.1）

| 操作 | gRPC | HTTP（Client API） | 说明 |
| --- | --- | --- | --- |
| 查询配置 | `ConfigQueryRequest` → `ConfigQueryResponse` | `GET /nacos/v3/client/cs/config` | Client HTTP API **只有 GET**（`config/.../controller/v3/ConfigOpenApiController.java:70,81-84`） |
| 发布配置 | `ConfigPublishRequest`（`casMd5`、`additionMap`） | 无（Client API 不提供） | 发布走 Admin API 或 gRPC |
| 删除配置 | `ConfigRemoveRequest` | 无 | 同上 |
| 监听变更 | `ConfigBatchListenRequest` + 推送 `ConfigChangeNotifyRequest` | 无（HTTP 不支持监听） | 实测：RedNb HTTP 客户端监听抛 `NotSupportedException` |
| 管理/运维 | — | `/v3/admin/cs/config/**`（`ConfigControllerV3`） | 见 `nacos-client-api.md` |

Client API 路径常量：`config/src/main/java/com/alibaba/nacos/config/server/constant/Constants.java:156`（`CONFIG_V3_CLIENT_API_PATH = "/v3/client/cs/config"`）。

## 3. 查询语义（服务端必须一致）

1. `localMd5` 与服务端 md5 一致 → `errorCode = CONFIG_NOT_MODIFIED(304)`，**不返回 content**（3.3.0 起）。
2. 配置不存在 → `errorCode = CONFIG_NOT_FOUND(300)`。
3. tag 指定的配置不存在 → `SPECIAL_TAG_CONFIG_NOT_FOUND`。
4. 无权限 → `NO_RIGHT(403)`；参数冲突 → `CONFIG_QUERY_CONFLICT(400)`。

依据：`api/.../config/remote/response/ConfigQueryResponse.java`（常量）；
`config/src/main/java/com/alibaba/nacos/config/server/remote/ConfigQueryRequestHandler.java:108,121-125,141,169,182,234,250,265,274`。

注意：HTTP 侧**不支持**条件查询（304）——`config/src/main/java/com/alibaba/nacos/config/server/service/query/DefaultChainRequestExtractor.java:71-74` 明确说明 `localMd5` 不会从 HTTP 请求提取。

## 4. 发布语义

- gRPC `ConfigPublishRequest`：`dataId`/`group`/`tenant` + `content` + `casMd5`（CAS）+ `additionMap`（扩展参数）。
  依据：`api/.../config/remote/request/ConfigPublishRequest.java:28-34`。
- 实测：以 `type=properties` 发布后，监听回调的 `type` 字段为 `text`（服务端对类型有归一化/回填行为）。
- 实测：发布后**读后写不立即可见**（gRPC 与 HTTP 均短暂返回空内容，轮询约 120–140ms 收敛）。
  SiNan 必须明确「发布成功」的可见性语义（建议写路径同步落库 + 版本号，客户端可按版本校验）。

## 5. 监听语义

- 客户端发送 `ConfigBatchListenRequest{listen, configListenContexts[{dataId,group,tenant,md5}]}`。
- 服务端逐 context：`listen=true` → 注册监听并用 `ConfigCacheService.isUptodate(groupKey, md5, clientIp, tag, appLabels)` 判断是否立即返回变更；`listen=false` → 取消监听。
- 立即返回 `ConfigChangeBatchListenResponse{changedConfigs[{dataId,group,tenant}]}`（只标识「哪些变了」，不含内容）。
- 后续变更由服务端在双向流推送 `ConfigChangeNotifyRequest{dataId,group,tenant}`，客户端回 `PushAckRequest`，再自行 `ConfigQueryRequest` 拉取。
- 依据：`config/src/main/java/com/alibaba/nacos/config/server/remote/ConfigChangeBatchListenRequestHandler.java:49-99`。
- 实测：推送延迟约 80–140ms；删除配置推送 `content=null`；服务端重启后监听约 11.9s 恢复。

## 6. 变更传播与缓存（为什么读后写不立即可见）

- 服务端存在多层缓存与异步链路：`ConfigCacheService`（内存缓存 + dump）、`ConfigChangeListenContext`（监听上下文）、事件总线（`ConfigDataChangeEvent`）、异步 dump/通知。
- 查询经 `ConfigQueryChainService` + handler 链（`ConfigChainEntryHandler`、`ConfigContentTypeHandler` 等）完成，缓存刷新与持久层写入之间存在异步窗口。
- 依据：`config/src/main/java/com/alibaba/nacos/config/server/service/query/**`、`config/.../remote/ConfigQueryRequestHandler.java`。
- SiNan 设计要求：定义清晰的「发布 → 可见」一致性模型（建议：同步落库 + 版本号，缓存按版本失效，监听推送以版本号为准），避免「发布成功但读不到」的窗口，或明确记录该窗口并提供版本校验。

## 7. 容量与配额

- 存在 group / namespace 维度的容量限制（`config/.../controller/v3/CapacityControllerV3.java:72-86`），超限拒绝发布。
- SiNan 首版可实现简化配额，但需在兼容性矩阵中标注差异。

## 8. 管理端接口（Admin，非客户端协议）

`config/src/main/java/com/alibaba/nacos/config/server/controller/v3/ConfigControllerV3.java`（`@RequestMapping(Constants.CONFIG_ADMIN_V3_PATH)`，:117）：

| 方法 | 相对路径 | 行号 |
| --- | --- | --- |
| GET | `/`（查询配置详情） | :162 |
| POST | `/`（发布/新增） | :191 |
| PUT | `/metadata` | :244 |
| DELETE | `/`（删除） | :272 |
| DELETE | `/batch` | :295 |
| GET | `/listener`（查询监听） | :331 |
| GET | `/list`（分页列表） | :356 |
| DELETE/GET/POST/GET/DELETE | `/beta`、`/gray` | :400,435,462,509,536 |
| POST | `/import` | :578 |
| GET | `/export` | :740 |
| POST | `/clone` | :790 |

## 9. SiNan 实现要点与风险

1. 必须支持 md5 比对与 `304`/`300` 错误码语义（含 HTTP 侧不支持条件查询的差异）。
2. 必须实现「监听注册 + 变更推送 + 客户端拉取」三段式，而不是把内容直接塞进推送。
3. 必须定义发布可见性语义并做多节点传播（版本号 + 事件）。
4. 类型（`contentType`）的存储与回填需与客户端预期一致（实测存在归一化差异）。
5. 灰度（tag/beta/gray）首版可标记「部分支持」，但必须在兼容性矩阵中写明。

## 10. 未解决问题 / 待验证项

- `additionMap` 中与类型/加密相关的具体键名需在实现发布接口前逐一核对（当前仅确认字段存在）。
- beta/gray 的完整语义（规则结构、命中优先级、与 tag 的关系）需在 Phase 6 前补充调研。
- 历史版本与回滚的服务端语义（保留策略、版本号规则）需在实现管理端时确认。
