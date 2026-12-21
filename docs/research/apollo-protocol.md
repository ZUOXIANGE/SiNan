# Apollo 服务端协议调研（v3.1.0 / commit 5849bdc）

调研对象：`D:\Code\SiNan\.research\apollo`（tag v3.1.0）。下文所有 `文件:行号` 均相对 `.research/apollo`，
除非显式标注 `../apollo-java/`（`apollo-core` / `apollo-client` 来自独立仓库 apollo-java，HEAD `c5d5830`，
本仓库仅以 maven 依赖引入，见 `pom.xml:109`）。

## 0. 与任务描述不一致的关键结论（先看）

| 项 | 任务描述 | 实际源码 |
|---|---|---|
| 长轮询方法 | `POST /notifications/v2`，请求体为 `Notifications` 列表 | **是 `GET /notifications/v2`**，`notifications` 以 query 参数（URL-encoded JSON 数组）传入，无请求体。`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java:101-106`；官方文档一致：`docs/zh/client/other-language-client-user-guide.md:133-148` |
| `/configs` 的 `format` 参数 | 存在 format 变体 | **不存在**。format 变体只在 `/configfiles/{json,raw}/...`；`/configs` 由 namespace 后缀决定格式。`ConfigController.java:94-102`、`ConfigFileController.java:122/140/158` |
| 长轮询默认挂起 | 60 秒 | 60 秒，来自 `long.polling.timeout`（**不是** `apollo.long.polling.*`），取值被钳制到 1..90 秒。`apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/config/BizConfig.java:105-111`、`:60` |
| `/services/config` 按 ip/port 变体 | 有 | 只有 `appId`、`ip` 两个 query 参数，且服务端**未用于任何筛选**。`apollo-configservice/src/main/java/com/ctrip/framework/apollo/metaservice/controller/ServiceController.java:47-52` |

## 1. 通用约定

### 1.1 字符集 / Content-Type / 压缩
- 全局注册 `CharacterEncodingFilter`（encoding=UTF-8，未开 `forceEncoding`）：`apollo-common/src/main/java/com/ctrip/framework/apollo/common/controller/CharacterEncodingFilterConfiguration.java:29-40`。
- `/configs`、`/notifications/v2` 走 Spring MVC 默认 JSON 转换器（`application/json`）。长轮询「推送」路径显式设置
  `application/json; charset=UTF-8`：`NotificationControllerV2.java:286-288`。
- `/configfiles` 三个路由显式设置响应头：properties/raw 默认 `text/plain;charset=UTF-8`，json 为 `application/json;charset=UTF-8`，
  raw 还会按 namespace 后缀返回 `application/yaml` / `application/xml`：`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/ConfigFileController.java:107-115`、`:173-190`。
- **gzip**：ConfigService / AdminService 的 `application.yml` 未配置 `server.compression`（默认关闭）；仅 Portal 开启
  `server.compression.enabled: true`（`apollo-portal/src/main/resources/application.yml:34-35`）。结论：兼容层不要假设客户端会收到 gzip。
- 无 `Cache-Control` / `ETag` 头；缓存语义完全靠 `releaseKey` + 304。

### 1.2 客户端 IP 提取
`ip` query 缺失时服务端取 `X-FORWARDED-FOR` 第一个值，否则 `remoteAddr`：
`apollo-common/src/main/java/com/ctrip/framework/apollo/common/utils/WebUtils.java:34-40`。灰度规则与实例审计都依赖该 IP。

### 1.3 错误响应体
`@ControllerAdvice` 统一处理：`apollo-common/src/main/java/com/ctrip/framework/apollo/common/controller/GlobalDefaultExceptionHandler.java:60-128`。
- `Throwable` → 500；`HttpRequestMethodNotSupportedException` / `HttpMediaTypeException` → 400；
  `NoResourceFoundException` / `NoHandlerFoundException` → 404；`MissingServletRequestParameterException` /
  `MethodArgumentTypeMismatchException` → 400；`AccessDeniedException` → 403；
  `AbstractApolloHttpException` → 其自带状态码（`BadRequestException` = 400，见 `apollo-common/src/main/java/com/ctrip/framework/apollo/common/exception/BadRequestException.java:27-30`）。
- 响应体（JSON，`Content-Type: application/json`）：`{"status":<int>,"message":"<含 root cause>","timestamp":"<ISO_LOCAL_DATE_TIME>","exception":"<类名>"}`（`:161-172`）。
  若异常是 `HttpStatusCodeException`（Portal 透传 Admin 错误），则**原样透传**下游 body 与状态码（`:148-159`）。
- `/configs` 的 404 用 `response.sendError(404, msg)`（`ConfigController.java:139-142`），走容器 error dispatch，
  body 由 Boot `/error` 生成（`{timestamp,status,error,path}`，`message` 默认被隐藏）——**推断，未实测**。

### 1.4 客户端鉴权（AccessKey，ConfigService）
过滤器注册路径：`/configs/*`、`/configfiles/*`、`/notifications`、`/notifications/*`、`/notifications/v2`、`/notifications/v2/*`
（`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/ConfigServiceAutoConfiguration.java:92-106`）。
逻辑：`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/filter/ClientAuthenticationFilter.java:62-169`。
- appId 提取（**必须与 MVC 路由绑定一致**）：`/configs/{appId}/...` 取第 2 段；`/configfiles/...` 走严格路径规范化
  （去 matrix 参数、拒绝 `%2F`/`%5C`、解码后按 3/4 段匹配）；`/notifications*` 取 **query `appId`**。
  `apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/AccessKeyUtil.java:59-72`、`:127-160`。
- appId 非法（`InputValidator.isValidClusterNamespace` 不通过）→ **400 `InvalidAppId`**（`ClientAuthenticationFilter.java:67-71`）。
- 该 appId 存在 `Mode=0(filter)` 的启用密钥时强制校验：
  - Header `Timestamp`（毫秒）与服务器时间差需 `< apollo.access-key.auth-time-diff-tolerance` 秒
    （默认 60s，`BizConfig.java:55,206-211`），否则 **401 `RequestTimeTooSkewed`**（`ClientAuthenticationFilter.java:103-112`）。
  - Header `Authorization: Apollo {appId}:{signature}`，signature = `HMAC-SHA1(secret, timestamp + "\n" + pathWithQuery)`
    （`../apollo-java/apollo-core/src/main/java/com/ctrip/framework/apollo/core/signature/Signature.java:33-41`）；
    服务端用 `req.getRequestURI()` + `req.getQueryString()` 拼串（`AccessKeyUtil.java:74-81`、`ClientAuthenticationFilter.java:116-117`），
    不匹配 → **401 `Unauthorized`**。
  - 注意：**签名用的是原始（未解码）query string**，客户端必须按最终 URL 的 path+query 计算。
- 仅有 `Mode=1(observer)` 密钥时只做预检日志，不拦截（`ClientAuthenticationFilter.java:78-84`）。

### 1.5 服务端内部 key 约定
- watch key / ReleaseMessage 内容 = `{appId}+{cluster}+{namespace}`（分隔符 `+`）：
  `apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/utils/ReleaseMessageKeyGenerator.java:33-49`。
- `application` 命名空间、`default` 集群、无 appId 占位符 `ApolloNoAppIdPlaceHolder`、notificationId 占位符 `-1`：
  `../apollo-java/apollo-core/src/main/java/com/ctrip/framework/apollo/core/ConfigConsts.java:19-31`。

## 2. Meta Server（同进程于 ConfigService，端口 8080）

`apollo-configservice/src/main/java/com/ctrip/framework/apollo/metaservice/controller/ServiceController.java:28-57`

| 方法 | 路径 | Query | 响应 |
|---|---|---|---|
| ANY | `/services/config` | `appId`（默认 `""`）、`ip`（可选） | `List<ServiceDTO>`，`200` |
| ANY | `/services/admin` | 无 | `List<ServiceDTO>` |
| ANY | `/services/meta` | 无 | **空数组**（`@Deprecated`） |
| GET | `/` | 无 | ConfigService + AdminService 实例列表（仅非 Eureka profile） |

`ServiceDTO` 字段（`../apollo-java/apollo-core/src/main/java/com/ctrip/framework/apollo/core/dto/ServiceDTO.java:21-25`）：
`appName`、`instanceId`、`homepageUrl`。客户端只用 `homepageUrl`，且要求非空列表，否则抛 `No available config service`
（`../apollo-java/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/ConfigServiceLocator.java:200-210`、`:260-264`）。

发现实现按 profile 分支：
- **Eureka（`github`）**：`apollo-configservice/src/main/java/com/ctrip/framework/apollo/metaservice/service/DefaultDiscoveryService.java:35-54`，
  `@ConditionalOnMissingProfile({kubernetes,nacos-discovery,consul-discovery,zookeeper-discovery,custom-defined-discovery,database-discovery})`；
  无实例时返回空列表并打点 `Apollo.Discovery.NotFound`。
- **database-discovery（3.0 起官方包默认，见 `apollo-configservice/src/main/resources/application.properties:17-23`）**：
  `metaservice/service/DatabaseDiscoveryService.java:30-62`，数据源为 `ServiceRegistry` 表；`instanceId = homepageUrl = uri`。
- **kubernetes / custom-defined-discovery（静态配置）**：`metaservice/service/KubernetesDiscoveryService.java:41-78`，
  读 `apollo.config-service.url` / `apollo.admin-service.url`（逗号分隔），`instanceId = "{serviceId}:{url}"`。
- **nacos / consul / zookeeper**：`metaservice/service/SpringCloudInnerDiscoveryService.java:35-45`。
- 非 Eureka profile 额外提供 `GET /`：`metaservice/controller/HomePageController.java:32-50`。

客户端行为：`GET {meta}/services/config?appId=..&ip=..`（`ConfigServiceLocator.java:291-303`），失败重试 2 次，
并按 `apollo.refreshInterval` 周期刷新（`:222-232`）。也可用 `apollo.config-service` 静态指定并跳过 Meta（`:103-143`）。

## 3. Config Service — `GET /configs/{appId}/{clusterName}/{namespace}`

源码：`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/ConfigController.java`

### 3.1 请求
- `@GetMapping("/{appId}/{clusterName}/{namespace:.+}")`（`:94`），namespace 可含 `.`（如 `datasources.json`）。
- Query 参数（`:97-101`）：

| 参数 | 必填 | 默认 | 实际处理 |
|---|---|---|---|
| `releaseKey` | 否 | `-1` | 与服务端「合并后 releaseKey」比较，相等 → 304（`:153-159`）。客户端首次不传（`../apollo-java/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/RemoteConfigRepository.java:329-331`） |
| `messages` | 否 | 无 | JSON 字符串 `{"details":{"app+cluster+ns":id}}`；Gson 解析失败仅记日志并当作 null（`:286-297`）。**仅在开启 config-service 缓存时生效**：让服务端发现本地缓存过期并强制回源（`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/service/config/ConfigServiceWithCache.java:124-130`） |
| `label` | 否 | 无 | 参与灰度规则匹配（`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/service/config/AbstractConfigService.java:79-97` → `apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/grayReleaseRule/GrayReleaseRulesHolder.java:137-155`） |
| `ip` | 否 | 无 | 同上；缺失时回退 `X-FORWARDED-FOR` / `remoteAddr`（`:109-111`） |
| `dataCenter` | 否 | 无 | 集群回退链的第二级（`AbstractConfigService.java:53-60`） |
| `format` | — | — | **不存在** |

- namespace 预处理：去掉 `.properties` 后缀（`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/NamespaceUtil.java:35-42`），
  再用 AppNamespace 表做大小写归一（`FX.apollo` → `fx.apollo`，`NamespaceUtil.java:44-57`）；但响应 `namespaceName` 返回**客户端原始值**（`:162`）。

### 3.2 读取链路（实现级）
1. 若 `appId != ApolloNoAppIdPlaceHolder`：`configService.loadConfig(appId, ip, label, appId, cluster, namespace, dataCenter, messages)`（`:119-120`）；
   返回的 `Release.clusterName` 会**覆盖**响应中的 `cluster` 字段（`:125`、`:162`）。
2. 若该 namespace 不属于该 appId（`namespaceBelongsToAppId`，`:217-231`：`application` 恒属于，否则查 AppNamespace），
   再查公共 namespace：`findPublicConfig` 用公共 namespace 的 `appId` 再 load 一次（`:238-252`）；公共 namespace 的 appId 等于客户端 appId 时跳过。
3. `loadConfig` 集群回退链（`AbstractConfigService.java:40-65`）：**指定 cluster → dataCenter（若非空且 ≠ cluster）→ `default`**。
4. 每个 cluster 内部（`:79-97`）：先按灰度规则取 `releaseId` 并 `findActiveOne`；命中则用灰度 Release，否则取该 cluster 最新 active Release。
5. active 判定 = `IsAbandoned = false` 且 `IsDeleted = false`（`apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/repository/ReleaseRepository.java:35-50`）。
6. 合并：`mergeReleaseConfigurations` 逆序 `putAll`，**列表中靠前的 Release 覆盖靠后的**（`:258-264`），
   即「自身 app 的 Release 覆盖公共 namespace 的 Release」。
7. `releaseKey` = 各 Release 的 releaseKey 用 `+` 拼接（`:150-151`）；单个 releaseKey 格式 `yyyyMMddHHmmss-<16位hex>`
   （`apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/utils/ReleaseKeyGenerator.java:26-37` +
   `apollo-common/src/main/java/com/ctrip/framework/apollo/common/utils/UniqueKeyGenerator.java:30-43`）。
8. 副作用：`auditReleases`（clientIp 非空时）异步写 `Instance` / `InstanceConfig`（`:274-284`、
   `apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/InstanceConfigAuditUtil.java:80-135`）。

### 3.3 响应
- **200**：`ApolloConfig`（`../apollo-java/apollo-core/src/main/java/com/ctrip/framework/apollo/core/dto/ApolloConfig.java:25-104`）
  `{"appId","cluster","namespaceName","configurations":{k:v},"releaseKey"}`；Gson 省略 null 字段。
- **304**：`releaseKey` 与服务端一致，body 为空（`:153-159`）。客户端把 304 视为「引用相等」，继续用本地缓存
  （`RemoteConfigRepository.java:165-166`、`:255-258`）。
- **404**：`sendError(404, "Could not load configurations with appId: %s, clusterName: %s, namespace: %s")`（`:138-146`）。
  客户端对 404 **不重试**，直接抛 `ApolloConfigStatusCodeException`（`RemoteConfigRepository.java:284-300`）。
- **200 + 增量同步**（仅当 ServerConfig `config-service.incremental.change.enabled=true`，默认 false，脚本默认值见
  `scripts/sql/src/apolloconfigdb.sql:495`）：响应**不含** `configurations`，改为
  `{"appId","cluster","namespaceName","releaseKey","configSyncType":"IncrementalSync","configurationChanges":[{key,newValue,configurationChangeType}]}`，
  `configurationChangeType ∈ {ADDED, DELETED, MODIFIED}`（`ConfigController.java:166-208`、
  `apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/service/config/DefaultIncrementalSyncService.java:59-99`、
  `../apollo-java/apollo-core/src/main/java/com/ctrip/framework/apollo/core/enums/ConfigSyncType.java:26-47`）。
  增量计算失败会静默回退全量（`ConfigController.java:205-208`）；客户端按 `configSyncType` 自行合并（`RemoteConfigRepository.java:262-277`）。
- **500**：任何未捕获异常（`GlobalDefaultExceptionHandler.java:69-72`）。

### 3.4 灰度分流（IP / label）
- 规则缓存 key = `{configAppId}+{configCluster}+{configNamespace}` → `GrayReleaseRuleCache` 列表（`GrayReleaseRulesHolder.java:67-68`、`:137-155`）。
- 命中条件：branch 状态必须为 `ACTIVE(1)`（`apollo-common/src/main/java/com/ctrip/framework/apollo/common/constants/NamespaceBranchStatus.java:19-27`），
  且任一 ruleItem 匹配：`(clientAppId 忽略大小写相等 && (clientIpList 含 "*" 或含 clientIp)) || (clientAppId 相等 && (clientLabelList 含 "*" 或含 clientLabel))`
  （`apollo-common/src/main/java/com/ctrip/framework/apollo/common/dto/GrayReleaseRuleItemDTO.java:29-30,64-79`、
  `apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/grayReleaseRule/GrayReleaseRuleCache.java:78-85`）。
  注意：**IP 与 label 是 OR 关系**；label 为空时只能靠 `*` 命中。
- 规则刷新：DB 定时扫描（`apollo.gray-release-rule-scan.interval`，默认 60s，批 500；`BizConfig.java:51,99-103`、
  `GrayReleaseRulesHolder.java:91-98,181-197`）+ ReleaseMessage 事件即时刷新（`:100-120`）。
- 命中灰度 → 用灰度 Release；否则回落正式最新 Release（`AbstractConfigService.java:87-94`）。**灰度优先于正式**。
- `Rules` 列是 `Set<GrayReleaseRuleItemDTO>` 的 JSON（`apollo-common/src/main/java/com/ctrip/framework/apollo/common/utils/GrayReleaseRuleItemTransformer.java:32-47`），
  v3.1.0 起列类型为 `TEXT`（`scripts/sql/src/delta/v300-v310/apolloconfigdb-v300-v310.sql:17-22`）。

## 4. 长轮询 `GET /notifications/v2`（重点）

源码：`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java`

### 4.1 请求
- `@GetMapping`（无路径后缀），类级 `@RequestMapping("/notifications/v2")`（`:68-70`、`:101`）。
- Query（`:102-106`）：

| 参数 | 必填 | 说明 |
|---|---|---|
| `appId` | **是** | 缺失 → 400（`MissingServletRequestParameterException`） |
| `cluster` | **是** | 同上 |
| `notifications` | **是** | URL-encoded JSON **数组**：`[{"namespaceName":"application","notificationId":100}]` |
| `dataCenter` | 否 | 参与 watch key 组装 |
| `ip` | 否 | **服务端接收但完全未使用**（`:106` 声明后无引用）——灰度不在长轮询阶段判定 |

- 客户端实际拼装（`../apollo-java/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/RemoteConfigLongPollService.java:322-354`）：
  `notifications/v2?appId=..&cluster=..&notifications=<escaped json>&dataCenter=..&ip=..`，初始 `notificationId = -1`（`:73`、`:120`）。
- `notifications` 解析失败或过滤后为空 → `BadRequestException.invalidNotificationsFormat` → **400**（`:107-124`）。
- 过滤规则（`:198-224`）：丢弃 `namespaceName` 为空项；去 `.properties` 后缀；做大小写归一；
  **同一归一化 namespace 保留 notificationId 较小者**（`:216-219`）。

### 4.2 响应
- **200** + JSON 数组 `[{namespaceName, notificationId, messages?}]`
  （`ApolloConfigNotification`，`../apollo-java/apollo-core/src/main/java/com/ctrip/framework/apollo/core/dto/ApolloConfigNotification.java:22-64`）；
  `messages` 结构 `{"details":{"app+cluster+ns":id}}`（`.../dto/ApolloNotificationMessages.java:27-79`）。
- **304**：挂起超时且期间无变更，body 为空（`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/wrapper/DeferredResultWrapper.java:36-45`）。
- 命名空间大小写还原：若客户端传的大小写与服务端归一化结果不同，响应**回写客户端原始名**
  （`NotificationControllerV2.java:138-141` → `DeferredResultWrapper.java:47-54,83-107`）。

### 4.3 挂起与通知时序
1. 先注册后检查（防漏通知）：`DeferredResultWrapper` 超时 = `bizConfig.longPollingTimeoutInMilli()`（默认 60s，钳制 1..90s）
   （`:126-127`、`BizConfig.java:105-111`）；注册 `onTimeout` / `onCompletion`（`:154-163`），再把所有 watch key 注册进
   `CaseInsensitiveMultimapWrapper`（**key 小写归一**，`:72-73`、
   `apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/wrapper/CaseInsensitiveMultimapWrapper.java:52-85`）。
2. watch key 组装（`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/WatchKeysUtil.java:62-135`）：
   对每个 namespace 生成 `{appId}+{cluster}+{ns}`（cluster ≠ default 时）+ `{appId}+{dataCenter}+{ns}`（dataCenter 非空且 ≠ cluster）
   + `{appId}+default+{ns}`；若 namespace 不属于本 appId，则**追加公共 namespace 所属 appId 的同构 key**（`:82-100`）。
   `appId == ApolloNoAppIdPlaceHolder` 时返回空集（`:104-106`）。
3. 立即检查：`releaseMessageService.findLatestReleaseMessagesGroupByMessages(watchedKeys)`（内存缓存，`:177-178`）；
   随后**手动关闭 EntityManager**，避免长轮询期间占住 DB 连接（`:180-186`）。
4. 对每个 namespace 取其所有 watch key 中**最大** notificationId（`latestId`），若 `latestId > clientSideId` 则加入响应，
   并把命中 key 的明细写进 `messages`（`:226-257`）。有结果则立即 `setResult`（`:191-193`），否则继续挂起。
5. 变更推送：`handleMessage` 只处理 `apollo-release` topic（`:259-267`），从 message 解析 namespace（取 `keys.get(2)`，`:320-330`），
   构造 `[{namespaceName, notificationId: message.Id, messages:{details:{message: id}}}]` 并**预先序列化复用**（`:283-288`）。
6. 大批量降级：命中客户端数 > `apollo.release-message.notification.batch`（默认 100）时，改由单线程 executor 分批推送，
   每批间隔 `apollo.release-message.notification.batch.interval`（默认 100ms）（`:291-310`、`BizConfig.java:58-59,241-252`）。
   **没有「最大挂起数」限制**——挂起数只受 Servlet 容器线程/连接数限制。

### 4.4 服务端配置项（全部来自 ApolloConfigDB.ServerConfig）

| key | 默认 | 位置 |
|---|---|---|
| `long.polling.timeout`（秒） | 60，范围 1..90 | `BizConfig.java:105-111`、`:60` |
| `apollo.message-scan.interval`（ms） | 1000，范围 ≥100 | `BizConfig.java:235-239`、`:57` |
| `apollo.release-message-cache-scan.interval`（秒） | 1 | `BizConfig.java:225-229`、`:56` |
| `apollo.release-message.notification.batch` | 100 | `BizConfig.java:241-245`、`:58` |
| `apollo.release-message.notification.batch.interval`（ms） | 100，范围 ≥10 | `BizConfig.java:247-252`、`:59` |
| `apollo.gray-release-rule-scan.interval`（秒） | 60 | `BizConfig.java:99-103`、`:51` |

> 结论：**不存在 `apollo.long.polling.*` 前缀的配置项**；长轮询超时只有 `long.polling.timeout`。

### 4.5 客户端重连与服务端行为
- 客户端读超时 90s（必须 > 服务端 60s）：`RemoteConfigLongPollService.java:74-75`、`:189`。
- 200 → 更新本地 notifications map、`messages` 合并（只增不减，`ApolloNotificationMessages.java:62-74`），再触发各 namespace 的
  `RemoteConfigRepository` 拉取（`:201-206`、`:239-311`）。
- 304 → 立刻重发；并以 50% 概率清空 `lastServiceDto` 以便重新负载均衡到其他 ConfigService 节点（`:209-211`）。
- 异常 → 指数退避 1..120s（`ExponentialSchedulePolicy(1,120)`，`:100`、`:216-232`），并清空 service dto 重新发现。
- 服务端无「会话」概念：每个请求独立挂起，客户端断开即 `onCompletion` 注销全部 watch key（`:157-163`）。

### 4.6 v1 兼容接口 `GET /notifications`（`@Deprecated`）
`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationController.java:52-57,88-141`：
单 namespace，参数 `appId` / `cluster` / `namespace`（默认 `application`）/ `dataCenter` / `notificationId`（默认 -1）/ `ip`；
**超时硬编码 30s**（`:57`）；响应为单个 `ApolloConfigNotification`（非数组）。

## 5. Config Service — `/configfiles`（带缓存，供非 SDK 场景）

`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/ConfigFileController.java`

| 方法 | 路径 | 响应 Content-Type | 响应体 |
|---|---|---|---|
| GET | `/configfiles/{appId}/{clusterName}/{namespace:.+}` | `text/plain;charset=UTF-8` | properties 文本（`:122-138`） |
| GET | `/configfiles/json/{appId}/{clusterName}/{namespace:.+}` | `application/json;charset=UTF-8` | `configurations` 的 JSON（`:140-156`） |
| GET | `/configfiles/raw/{appId}/{clusterName}/{namespace:.+}` | 按 namespace 后缀 json/yaml/xml/plain | 非 properties namespace 返回 `content` 原值（`:158-191`、`:286-294`） |

- Query：`dataCenter`、`ip`、`label`（`:125-127`）；内部调用 `ConfigController.queryConfig(..., releaseKey="-1", messages=null)`（`:257-262`），
  因此**没有 304**，未发布/不存在 → 404（`NOT_FOUND_RESPONSE`，`:115`、`:133-135`）。
- 本地缓存：Guava `maximumWeight=50MB`、`expireAfterWrite=30min`（`:69-70`、`:91-106`）；
  cacheKey = `{format}+{appId}+{cluster}+{namespace}[+{dataCenter}]`（`:296-304`）；收到 ReleaseMessage 即失效（`:317-337`）；
  命中缓存后若该客户端可能命中灰度规则，则**二次回源**避免缓存污染（`:230-236`）。
- 官方文档口径一致：`docs/zh/client/other-language-client-user-guide.md:17-51`。

## 6. 其它 Config Service 端点
- `GET /apollo/net`、`/apollo/server`、`/apollo/version`（`apollo-common/src/main/java/com/ctrip/framework/apollo/common/controller/ApolloInfoController.java:24-41`）。
- Spring Boot Actuator（`apollo-common/pom.xml:42`）：`/health`、`/info`（Eureka 用 `status-page-url-path: /info`、
  `health-check-url-path: /health`，见 `apollo-configservice/src/main/resources/application.yml:44-46`）。**实际暴露端点集合未验证**。
- **没有独立的实例上报接口**：实例信息由 `/configs` 的审计副作用写入（`InstanceConfigAuditUtil.java:80-135`）。

## 7. Admin Service（端口 8090）

认证：Header `Authorization: <token>`，token 来自 ApolloConfigDB.ServerConfig `admin-service.access.tokens`（逗号分隔），
仅当 `admin-service.access.control.enabled=true`（默认 false）启用；未配置 token 时默认放行。
`apollo-adminservice/src/main/java/com/ctrip/framework/apollo/adminservice/filter/AdminServiceAuthenticationFilter.java:57-97`、
`BizConfig.java:295-301`。过滤路径：`/apollo/audit/*`、`/apps/*`、`/appnamespaces/*`、`/instances/*`、`/items/*`、`/items-search/*`、
`/namespaces/*`、`/releases/*`、`/server/*`（`apollo-adminservice/src/main/java/com/ctrip/framework/apollo/adminservice/AdminServiceAutoConfiguration.java:35-48`）。
失败 → **401 `Unauthorized`**。

### 7.1 App / AppNamespace / Cluster

| 方法 | 路径 | 参数 / 请求体 |
|---|---|---|
| POST | `/apps` | body `AppDTO`（`apollo-adminservice/src/main/java/com/ctrip/framework/apollo/adminservice/controller/AppController.java:66-67`） |
| PUT | `/apps/{appId:.+}` | body `App`（`:112-113`） |
| DELETE | `/apps/{appId:.+}` | `?operator=`（`:103-104`） |
| GET | `/apps` | `?name=`（`:121-122`） |
| GET | `/apps/{appId:.+}`、`/apps/{appId}/unique` | —（`:133-134`、`:142-143`） |
| POST | `/apps/{appId}/appnamespaces` | body `AppNamespaceDTO` + `?silentCreation=false`（`AppNamespaceController.java:52-54`） |
| DELETE | `/apps/{appId}/appnamespaces/{namespaceName:.+}` | `?operator=&appNamespaceId=`（`:77-80`） |
| DELETE | `/apps/{appId}/appnamespaces` | `?namespaceName=&appNamespaceId=&operator=`（`:99-102`） |
| GET | `/apps/{appId}/appnamespaces`、`/{namespaceName:.+}`、`/appnamespaces/{public}/namespaces`、`.../associated-namespaces/count` | 分页 `Pageable`（`:106-136`） |
| POST | `/apps/{appId}/clusters` | body `ClusterDTO` + `?autoCreatePrivateNamespace=`（`ClusterController.java:46-50`） |
| DELETE | `/apps/{appId}/clusters/{clusterName:.+}` | `?operator=`（`:66-68`） |
| GET | `/apps/{appId}/clusters`、`/{clusterName:.+}`、`/apps/{appId}/cluster/{clusterName}/unique` | —（`:83-101`） |

### 7.2 Namespace / Item

| 方法 | 路径 | 说明 |
|---|---|---|
| POST | `/apps/{appId}/clusters/{clusterName}/namespaces` | body `NamespaceDTO`（`NamespaceController.java:50-52`） |
| DELETE | `/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName:.+}` | `?operator=`（`:65-68`） |
| GET | `/apps/{appId}/clusters/{clusterName}/namespaces` | 列表（`:77-79`） |
| GET | `/namespaces/{namespaceId}`、`/namespaces/find-by-item?itemKey=` | 分页（`:84-97`） |
| GET | `/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName:.+}` | 单个（`:106-109`） |
| GET | `.../{namespaceName}/associated-public-namespace` | 关联的公共 namespace（`:117-119`） |
| GET | `/apps/{appId}/namespaces/publish_info` | `Map<String,Boolean>`（`:133-134`） |
| POST | `.../{namespaceName}/items` | body `ItemDTO`；**namespaceId 由 URL 决定，忽略 body**；重复 key → 400（`ItemController.java:75-112`） |
| POST | `.../{namespaceName}/comment_items` | 注释项，key/value 必须为空（`:114-138`） |
| PUT | `.../{namespaceName}/items/{itemId}` | 只允许改 `type` / `value` / `comment` / `lastModifiedBy`（`:142-180`） |
| DELETE | `/items/{itemId}?operator=` | （`:183-197`） |
| GET | `.../items`、`.../items/deleted`、`/items/{itemId}`、`.../items/{key:.+}`、`.../encodedItems/{key:.+}`、`/items-search/key-and-value?key=&value=` | （`:199-273`） |
| POST | `.../{namespaceName}/itemset` | body `ItemChangeSets` 批量（`ItemSetController.java:39-41`） |
| GET | `.../{namespaceName}/commit?key=` | 变更集历史（`CommitController.java:42-44`） |
| GET | `.../{namespaceName}/lock` | 编辑锁（`NamespaceLockController.java:45-47`） |

`ItemDTO` 字段：`id, namespaceId, key, type, value, comment, lineNum`（`apollo-common/src/main/java/com/ctrip/framework/apollo/common/dto/ItemDTO.java:20-34`）。

### 7.3 Release / 回滚 / 灰度

| 方法 | 路径 | 参数 |
|---|---|---|
| POST | `/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/releases` | `?name=&comment=&operator=&isEmergencyPublish=false`（`ReleaseController.java:116-142`） |
| POST | `.../updateAndPublish` | `?releaseName=&branchName=&deleteBranch=true&releaseComment=&isEmergencyPublish=` + body `ItemChangeSets`（`:151-180`） |
| POST | `.../gray-del-releases` | `?operator=&releaseName=&comment=&isEmergencyPublish=&grayDelKeys=`（`:205-232`） |
| PUT | `/releases/{releaseId}/rollback` | `?toReleaseId=-1&operator=`（`:183-202`） |
| GET | `/releases/{releaseId}`、`/releases?releaseIds=`、`.../releases/all`、`.../active`、`.../latest` | 分页（`:69-113`） |
| GET | `.../releases/histories`、`/releases/histories/by_release_id_and_operation`、`.../by_previous_release_id_and_operation` | 分页（`ReleaseHistoryController.java:54-78`） |
| POST | `.../{namespaceName}/branches?operator=` | 建灰度分支（`NamespaceBranchController.java:58-68`） |
| GET | `.../branches/{branchName}/rules` | `GrayReleaseRuleDTO{appId,clusterName,namespaceName,branchName,ruleItems,releaseId}`（`:70-90`） |
| PUT | `.../branches/{branchName}/rules` | body `GrayReleaseRuleDTO`；服务端强制 `branchStatus=ACTIVE` 并写 ReleaseHistory（`:93-116`） |
| DELETE | `.../branches/{branchName}?operator=` | 放弃灰度（`:119-133`） |
| GET | `.../branches` | 当前分支 namespace（`:135-144`） |

- 发布 / 回滚 / 规则变更都会 `messageSender.sendMessage(generate(appId, cluster, namespace), "apollo-release")`
  （`ReleaseController.java:138-140`、`:174-176`、`:199-201`、`:229-231`；`NamespaceBranchController.java:113-115`、`:129-131`）。
  **灰度分支发布时 message 用父 namespace 的 cluster**（`ReleaseController.java:131-137`）——这是长轮询能感知灰度的关键。
- 回滚语义：`rollback` 把当前 Release 置 `IsAbandoned=true` 并记录 `ReleaseOperation.ROLLBACK`；`rollbackTo` 把区间内 Release 批量置 abandoned
  （`apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/service/ReleaseService.java:451-534`）。
- `ReleaseOperation` 取值：`0 NORMAL_RELEASE / 1 ROLLBACK / 2 GRAY_RELEASE / 3 APPLY_GRAY_RULES / 4 GRAY_RELEASE_MERGE_TO_MASTER /
  5 MASTER_NORMAL_RELEASE_MERGE_TO_GRAY / 6 MATER_ROLLBACK_MERGE_TO_GRAY / 7 ABANDON_GRAY_RELEASE / 8 GRAY_RELEASE_DELETED_AFTER_MERGE`
  （`apollo-common/src/main/java/com/ctrip/framework/apollo/common/constants/ReleaseOperation.java:22-32`）。

### 7.4 其它
- `GET /server/config/find-all-config`、`POST /server/config`（body `ServerConfig`）、`DELETE /server/config?key=&cluster=&operator=`
  （`ServerConfigController.java:42-54`）。
- `GET /instances/by-release?releaseId=`、`/instances/by-namespace`、`/instances/by-namespace/count`、
  `/instances/by-namespace-and-releases-not-in`（`InstanceConfigController.java:69-202`）。
- AccessKey：`POST` / `GET /apps/{appId}/accesskeys`、`DELETE /apps/{appId}/accesskeys/{id}`、
  `PUT .../{id}/enable`、`PUT .../{id}/disable`（`AccessKeyController.java:47-79`）。
- `GET /`（`IndexController.java:23-28`）。

## 8. Portal（端口 8070，概览）
- 登录 / 会话：Spring Security，`csrf().disable()`，`formLogin` 登录页 `/signin`，`httpBasic` 开启，登出 `POST /user/logout` 并 invalidate session
  （`apollo-portal/src/main/java/com/ctrip/framework/apollo/portal/spi/configuration/AuthConfiguration.java:205-220`、`:354-363`、`:452-455`）；
  会话存储 `spring.session.store-type=jdbc`（`apollo-portal/src/main/resources/application.yml:25-28`），Cookie `SESSION` + `SameSite=Lax`（`:38-43`）。
  **CSRF 关闭**，无需 token。
- 免登录白名单：`/prometheus/**`、`/metrics/**`、`/openapi/**`、`/vendor/**`、`/styles/**`、`/scripts/**`、`/views/**`、`/img/**`、
  `/i18n/**`、`/prefix-path`、`/health`、`/signin`、`/login.html`（`AuthConfiguration.java:91-93`）。
- 未配置认证实现时**启动失败**（v3.1.0 修复，`AuthConfiguration.java:98-108`）。
- OpenAPI（`/openapi/**`）：`Authorization: <consumerToken>`；未认证 → 401 JSON `{"message":"Unauthorized"}`；
  超出 `ConsumerToken.RateLimit` → **429**（`apollo-portal/src/main/java/com/ctrip/framework/apollo/openapi/filter/ConsumerAuthenticationFilter.java:79-137`）。
  另有 Bearer 用户 token 过滤器（`apollo-portal/src/main/java/com/ctrip/framework/apollo/portal/filter/UserTokenAuthenticationFilter.java:139`）。
  **OpenAPI v1 的具体路径定义在外部 `apollo-openapi` 构件的接口里（`pom.xml:144`），本仓库不可见 → 路径清单未验证。**
- Portal → Admin：按 Env 注入 `Authorization`，token 来自 ApolloPortalDB.ServerConfig `admin-service.access.tokens`，
  值为 **JSON map `{env: token}`**（`apollo-portal/src/main/java/com/ctrip/framework/apollo/portal/component/RetryableRestTemplate.java:210-220`、`:238-269`；
  `apollo-portal/src/main/java/com/ctrip/framework/apollo/portal/component/config/PortalConfig.java:336-338`）。

## 9. 客户端 SDK 必经接口清单（L1 必需）

| # | 方法 | 路径 | 用途 | 关键语义 |
|---|---|---|---|---|
| 1 | GET | `/services/config?appId=&ip=` | Meta 服务发现 | 返回非空 `[{appName,instanceId,homepageUrl}]`；空列表即客户端不可用 |
| 2 | GET | `/configs/{appId}/{cluster}/{namespace}` | 拉配置 | 200 全量 / 200 增量（`configSyncType`）/ 304 / 404 不重试 / 500 重试 |
| 3 | GET | `/notifications/v2?appId=&cluster=&notifications=&dataCenter=&ip=` | 长轮询 | 200 数组 / 304 超时（默认 60s）/ 400 参数错 |
| 4 | — | `Authorization: Apollo {appId}:{sig}` + `Timestamp` | 访问密钥 | 仅当该 app 存在启用密钥；时间偏差 < 60s |
| 5 | GET | `/notifications`（v1，deprecated） | 旧客户端 | 单 namespace、30s、响应非数组；建议兼容但可延后 |

## 10. 管理 / 运维接口（可延后）

| 分类 | 路径前缀 | 备注 |
|---|---|---|
| Admin App / AppNamespace / Cluster | `/apps`、`/appnamespaces` | CRUD + 唯一性校验 |
| Admin Namespace / Item | `/namespaces`、`/items`、`/items-search`、`/itemset`、`/commit`、`/lock` | Item CRUD、批量、变更集、编辑锁 |
| Admin Release | `/releases`、`/branches` | 发布、回滚、灰度规则 |
| Admin 运维 | `/instances`、`/server/config`、`/apps/{appId}/accesskeys`、`/apollo/audit/*` | 实例查询、ServerConfig、AccessKey、审计 |
| Config 缓存接口 | `/configfiles/**` | 非 SDK 场景，可后置 |
| Portal | `/openapi/**`、`/signin`、Portal Web API | 管理面，非客户端必经 |
| 健康检查 | `/health`、`/info`、`/apollo/version` | 探活 |

## 11. 未解决问题 / 待验证项
1. `/configs` 404 的实际响应体（`sendError` 走容器 error dispatch）未实测，`message` 是否可见取决于 `server.error.include-message`。
2. Actuator 实际暴露端点集合（`/health`、`/info`、`/prometheus`）未核对配置，需实测。
3. OpenAPI v1 的完整路径清单位于外部 `apollo-openapi` 构件，未在本仓库验证。
4. `/notifications/v2` 无最大挂起数限制；高并发行为取决于 Servlet 容器与 DB 连接池，需压测确认。
5. `messages` 参数在**未开启** `config-service.cache.enabled` 时完全无效（`apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/service/config/DefaultConfigService.java:47-56` 忽略 `clientMessages`）；
   多 ConfigService 节点下客户端必须始终携带 `messages`，否则可能读到旧缓存（官方文档 `docs/zh/client/other-language-client-user-guide.md:74`）。
6. 增量同步要求服务端能按 `releaseKey` 反查历史 Release（`ConfigController.java:168-200`）；SiNan 若不保留历史 Release 则必须关闭该开关。
