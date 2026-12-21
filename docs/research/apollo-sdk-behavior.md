# Apollo 官方客户端 SDK 真实网络行为与接入契约调研

> 目的：为 SiNan（司南）兼容层提供「Apollo 官方客户端 SDK 不改代码即可接入」所需的精确契约。
> 所有结论均给出源码依据。**未在源码中直接确认的内容标注「推断」或「未验证」。**

## 0. 调研基线与路径约定

| 代号 | 仓库 | 版本 / commit | 用途 |
| --- | --- | --- | --- |
| `NET/` | `.research/apollo.net` | tag `v3.0.0`，commit `e81d542ed3bde91245ea3294957716709b61913b` | **重点**：官方 .NET 客户端真实行为 |
| `JAVA/` | `.research/apollo-java` | `2.6.0-SNAPSHOT`（HEAD `c5d58307a1ec8b146ca6840a9afeedd1aa22099c`，无 tag） | 对照基线 |
| `SRV/` | `.research/apollo` | tag `v3.1.0`，commit `5849bdc9edc45a1323eafba5ee022ffdb5f32d91` | 服务端交叉验证 |

版本确认依据：
- `NET/`：git `tag: v3.0.0` 指向 HEAD；`NET/src/Directory.Build.props:7` `<ApolloVersion>3.0</ApolloVersion>`；`NET/src/Apollo/Apollo.csproj:16` `<Version>$(ApolloVersion).0</Version>`。
- `JAVA/`：`JAVA/pom.xml:63` `<revision>2.6.0-SNAPSHOT</revision>`；`JAVA/CHANGES.md:5` 标题为 `Apollo Java 2.6.0`。
- `SRV/`：git `tag: v3.1.0` 指向 HEAD。

**引用格式**：`仓库代号/相对路径:行号`。行号基于上述 commit。

---

# 1. 官方 .NET 客户端（apollo.net v3.0.0）—— 重点

## 1.1 NuGet 包、TargetFramework 与依赖

| NuGet PackageId | TargetFrameworks | 关键依赖 |
| --- | --- | --- |
| `Com.Ctrip.Framework.Apollo` | `net471;net8.0;net11.0` | 见下 |
| `Com.Ctrip.Framework.Apollo.Configuration` | `net471;net8.0` | `Microsoft.Extensions.Configuration` 8.0.0、`Microsoft.Extensions.Configuration.Binder` 8.0.0、`Microsoft.Extensions.Logging.Abstractions` 8.0.0 |
| `Com.Ctrip.Framework.Apollo.ExtensionsHosting` | `net471;net8.0` | `Microsoft.Extensions.Hosting.Abstractions` 8.0.0 |
| `Com.Ctrip.Framework.Apollo.AspNetCoreHosting` | `net8.0` | `FrameworkReference Microsoft.AspNetCore.App` |
| `Com.Ctrip.Framework.Apollo.ConfigAdapter.Yaml` | `net471;net8.0` | `YamlDotNet` 16.3.0 |
| `Com.Ctrip.Framework.Apollo.ConfigurationManager` | `net471` | `System.Configuration` / `System.Web` 程序集引用 |
| `Com.Ctrip.Framework.Apollo.OpenApi` | `net471;net8.0;net11.0` | `Microsoft.Extensions.Http`、`System.Net.Http.Json` |

依据：
- `NET/src/Apollo/Apollo.csproj:8`（AssemblyName `Com.Ctrip.Framework.Apollo`）、`:14`（`<TargetFrameworks>net471;net8.0;net11.0</TargetFrameworks>`）、`:16`。
- `NET/src/Apollo.Configuration/Apollo.Configuration.csproj:4`、`:14`、`:26-28`。
- `NET/src/Apollo.ExtensionsHosting/Apollo.ExtensionsHosting.csproj:4`、`:14`、`:23`。
- `NET/src/Apollo.AspNetCoreHosting/Apollo.AspNetCoreHosting.csproj:4`、`:14`、`:23`。
- `NET/src/Apollo.ConfigAdapter.Yaml/Apollo.ConfigAdapter.Yaml.csproj:4`、`:11`、`:18`。
- `NET/src/Apollo.ConfigurationManager/Apollo.ConfigurationManager.csproj:4`、`:15`。
- `NET/src/Apollo.OpenApi/Apollo.OpenApi.csproj:4`、`:7`、`:17-25`。
- 表格与 `NET/MIGRATION-3.0.md:9-15` 完全一致。

### 依赖细节（核心包）

- **不使用 Newtonsoft.Json**。JSON 全部走 `System.Text.Json`：
  - `NET/src/Apollo/Apollo.csproj:39-40`（`Using System.Net.Http.Json` / `Using System.Text.Json`）。
  - `NET/src/Apollo/Util/Http/JsonUtil.cs:1-13`（`JsonSerializerOptions`）。
  - `NET/src/Apollo/Core/Utils/Properties.cs:15-16,49`（缓存文件读写用 `System.Text.Json`）。
- `net471`：`System.Net.Http.Json` **8.0.0** + `Reference System.Web`（`NET/src/Apollo/Apollo.csproj:42-45`）。
- `net8.0` / `net11.0`：`Microsoft.Extensions.Primitives` 与 `System.Net.Http.Json`，版本 = `$(_TargetFrameworkVersionWithoutV)`，即 **8.0 / 11.0**（`NET/src/Apollo/Apollo.csproj:46-49`）。
  - `Microsoft.Extensions.Primitives` 的实际用途：`NET/src/Apollo/Util/Http/HttpUtil.cs:46` 的 `StringSegment`。
  - ⚠️ **未验证**：`Microsoft.Extensions.Primitives 11.0` 与 `System.Net.Http.Json 11.0` 在 NuGet 上是否已发布需实测确认；`NET/CHANGELOG.md:20` 声明「适配目标框架选择对应版本」。
- 编译期要求：`NET/global.json:2-7`（SDK `10.0.100`，`rollForward: latestMajor`），`NET/Directory.Build.props:11`（`LangVersion 14.0`）。
- **.NET 11 引用可行性**：核心包 `Com.Ctrip.Framework.Apollo` 有原生 `net11.0` 资产（`NET/src/Apollo/Apollo.csproj:14`），可直接被 .NET 11 项目引用。但 `Com.Ctrip.Framework.Apollo.Configuration` **没有** `net11.0` 资产，只有 `net471;net8.0`（`NET/src/Apollo.Configuration/Apollo.Configuration.csproj:14`），在 .NET 11 项目中会回落到 `net8.0` 资产（NuGet 兼容性解析），并拖入 `Microsoft.Extensions.*` 8.0.0 依赖 —— **需要实测验证**该组合在 .NET 11 下是否无冲突。

## 1.2 初始化流程与配置项

### 1.2.1 三种接入入口

| 入口 | 代码位置 | 说明 |
| --- | --- | --- |
| `builder.AddApollo(IConfiguration apolloConfiguration)` | `NET/src/Apollo.Configuration/ApolloConfigurationExtensions.cs:11-12` | 从 `IConfiguration` 绑定 `ApolloOptions` |
| `builder.AddApollo(string appId, string metaServer)` | 同上 `:14-15` | 最小手工配置 |
| `builder.AddApollo(IApolloOptions options)` | 同上 `:17-31` | 直接传选项对象；重复调用抛 `InvalidOperationException("Do not repeat init apollo.")` |
| `hostBuilder.AddApollo(bool fromAppConfiguration = true, string key = "apollo")` | `NET/src/Apollo.ExtensionsHosting/HostingBuilderExtensions.cs:21-26` | `true` = 从 `appsettings*.json`（`builder.Build().GetSection(key)`）；`false` = 从环境变量/命令行（`context.Configuration.GetSection(key)`） |
| `hostBuilder.AddApollo(Action<ApolloOptions> configure)` | 同上 `:31-40` | 代码配置 |
| `manager.AddApollo(string key = "apollo")`（`IConfigurationManager` 扩展） | `NET/src/Apollo.Configuration/ApolloConfigurationExtensions.cs:39-44` | .NET 8+ `IConfigurationManager` |

### 1.2.2 配置项全表（`ApolloOptions`）

来源：`NET/src/Apollo.Configuration/ApolloOptions.cs`（实现 `IApolloOptions`，`NET/src/Apollo/IApolloOptions.cs:6-58`）。

| 配置项（`apollo:` 节下） | 类型 | 默认值 | 代码依据 | 是否随请求发送 |
| --- | --- | --- | --- | --- |
| `AppId` | `string` | `ApolloNoAppIdPlaceHolder` | `ApolloOptions.cs:11-22`；`NET/src/Apollo/Core/ConfigConsts.cs:9` | 是（路径 / query） |
| `MetaServer` | `string?` | `http://localhost:8080` | `ApolloOptions.cs:74-85`；`ConfigConsts.cs:10` | 是（作为 base url） |
| `Meta` | `Dictionary<string,string>`（`OrdinalIgnoreCase`） | 空 | `ApolloOptions.cs:99`；查找逻辑 `:80-82` | 否（本地选路） |
| `ConfigServer` | `IReadOnlyCollection<string>?` | null | `ApolloOptions.cs:89` | 是（跳过 meta 发现） |
| `Env` | `Env` 枚举 | `Env.Dev` | `ApolloOptions.cs:49`；枚举 `NET/src/Apollo/Enums/Env.cs:3-14` | **否**（仅本地选 Meta + `Env.Local` 判定） |
| `Cluster` | `string` | `default`；未设置时回退 `DataCenter` | `ApolloOptions.cs:44`、`:35-37`；`ConfigConsts.cs:6` | 是（路径 / query） |
| `DataCenter` | `string?` | null | `ApolloOptions.cs:28-38` | 是（query `dataCenter`） |
| `Namespaces` | `IEnumerable<string>?` | null | `ApolloOptions.cs:46`；消费点 `ApolloConfigurationExtensions.cs:25-26` | 是（路径） |
| `LocalCacheDir` | `string?` | `C:\opt\data\{AppId}`（Windows）/ `/opt/data/{AppId}`（Unix） | `ApolloOptions.cs:16`、`:97`；`ConfigConsts.cs:14-16` | 否 |
| `Secret` | `string?` | null | `ApolloOptions.cs:87` | 是（`Authorization` 头） |
| `Label` | `string?` | null | `ApolloOptions.cs:71` | 是（仅 `/configs` 的 `label`） |
| `Timeout` | `int`（ms） | `5000` | `ApolloOptions.cs:92` | 否（本地超时） |
| `RefreshInterval` | `int`（ms） | `300000`（5 分钟） | `ApolloOptions.cs:95` | 否 |
| `StartupTimeout` | `int`（ms） | `30000` | `ApolloOptions.cs:117` | 否 |
| `LocalIp` | `string` | `NetworkInterfaceManager.HostIp` | `ApolloOptions.cs:65-69`；`NET/src/Apollo/Foundation/NetworkInterfaceManager.cs:16-33` | 是（query `ip`） |
| `PreferSubnet` | `IReadOnlyCollection<string>?` | null | `ApolloOptions.cs:54-63`；`NetworkInterfaceManager.cs:35-50,52-84` | 否（影响 `LocalIp`） |
| `SpecialDelimiter` | `IReadOnlyCollection<string>?` | null | `ApolloOptions.cs:119`；`NET/src/Apollo/Core/Utils/Properties.cs:18-36` | 否 |
| `HttpMessageHandler` | `HttpMessageHandler` | `new HttpClientHandler()` | `ApolloOptions.cs:101-112` | 否 |
| `CacheFileProvider` | `ICacheFileProvider` | `LocalPlaintextCacheFileProvider` | `ApolloOptions.cs:114`；`NET/src/Apollo/ICacheFileProvider.cs:12-35` | 否 |

日志：不走 `Microsoft.Extensions.Logging`。`LogManager.LogFactory` 默认 no-op，需显式 `LogManager.UseConsoleLogging(level)`（`NET/src/Apollo/Logging/LogManager.cs:8-20`；`NET/README.md:17-24`）。

### 1.2.3 配置项优先级（重要）

**核心包本身不读环境变量、不读 appsettings、不读启动参数。** 优先级完全由调用方传入的 `IConfiguration` 决定（即 `Microsoft.Extensions.Configuration` 的 provider 顺序：命令行 > 环境变量 > `appsettings.{Environment}.json` > `appsettings.json`，取决于宿主如何构建）。

依据：
- `NET/src/Apollo.Configuration/ApolloConfigurationExtensions.cs:11-12`：`apolloConfiguration.Get<ApolloOptions>()`。
- `NET/src/Apollo.ExtensionsHosting/HostingBuilderExtensions.cs:19-26`：注释明确说明 `fromAppConfiguration` 的语义 —— `false`: environment variables / commandline；`true`: appsettings.json。
- `NET/src/Apollo.Configuration/README.md:168-184`：两种接入方式的对照。

唯一例外是 `Apollo.ConfigurationManager`（仅 `net471`），它有独立的优先级逻辑：
- 键名尝试 `Apollo.{Key}`、`Apollo:{Key}`、`Apollo__{Key}`（`NET/src/Apollo.ConfigurationManager/Util/ConfigUtil.cs:44-46`）。
- 默认顺序：`appSettings["Apollo.X"]` → `appSettings["Apollo:X"]` → 环境变量 `Apollo.X` → `Apollo:X` → `Apollo__X`（`ConfigUtil.cs:64-73`）。
- 若 `Apollo.EnvironmentVariablePriority` = `1`/`true`，环境变量优先（`ConfigUtil.cs:42,51-62`）。
- `Cluster` 回退链：`Apollo.Cluster` → `Apollo.DataCenter` → `default`（`ConfigUtil.cs:104-116`）。
- `MetaServer` 回退：`Apollo.MetaServer` → `MetaDomainHelper.GetDomain(Env)`（`ConfigUtil.cs:136`）。

### 1.2.4 初始化时序

1. `AddApollo(options)` 构造 `ConfigRepositoryFactory`（`ApolloConfigurationExtensions.cs:22`）。
   - `ConfigRepositoryFactory` ctor 立即创建 `HttpUtil`、`ConfigServiceLocator`、`RemoteConfigLongPollService`（`NET/src/Apollo/Internals/ConfigRepositoryFactory.cs:15-21`）。
   - `ConfigServiceLocator` ctor：若 `ConfigServer` 非空则直接固定服务列表且**不启动定时刷新**；否则 `new Timer(SchedulePeriodicRefresh, null, 0, RefreshInterval)` —— **dueTime=0，即构造时立刻发起一次 `/services/config`**（`NET/src/Apollo/Internals/ConfigServiceLocator.cs:28-34`）。
2. `AddNamespace(ns)` → `ConfigRepositoryFactory.GetConfigRepository(ns)`，按 namespace 缓存（`ConfigRepositoryFactory.cs:23-24`）。
   - 非 `Env.Local`：`LocalFileConfigRepository(ns, options, new RemoteConfigRepository(...))`（`:28-31`）。
   - `Env.Local`：仅 `LocalFileConfigRepository`（无上游），并打警告日志（`:33-36`）。
3. `new ApolloConfigurationSource(sectionKey, configRepository)` —— **字段初始化器里就调用 `configRepository.Initialize()`**（`NET/src/Apollo.Configuration/ApolloConfigurationSource.cs:12`）。
4. `IConfigurationBuilder.Build()` 时 `ApolloConfigurationSource.Build()` 用 `GetAwaiter().GetResult()` **同步阻塞**等待初始化完成（`ApolloConfigurationSource.cs:14-19`）。
5. `LocalFileConfigRepository.Initialize()`（`NET/src/Apollo/Internals/LocalFileConfigRepository.cs:46-66`）：
   1. 读本地缓存文件 → `_fileProperties`（失败仅 warn）；
   2. `await _upstream.Initialize()`（触发首次远程拉取）；
   3. `_upstream.AddChangeListener(this)`；
   4. `await TrySyncFromUpstream()`。
6. `RemoteConfigRepository.Initialize()`（`NET/src/Apollo/Internals/RemoteConfigRepository.cs:45-52`）：
   1. `await SchedulePeriodicRefresh(isFirst: true)` —— 首次同步，**只跑 1 轮**（见 1.4）；
   2. `_timer.Change(RefreshInterval, RefreshInterval)` 启动 5 分钟兜底刷新；
   3. `_remoteConfigLongPollService.Submit(Namespace, this)` —— **首次拉取完成后才注册长轮询**。
7. 启动失败兜底：`TrySyncFromUpstream` 失败且 `_fileProperties == null` 时，用 `TaskCompletionSource` + `Task.Delay(StartupTimeout)` 等待「首次成功加载」或 30s 超时（`LocalFileConfigRepository.cs:116-132`）。
   - ⚠️ 语义差异（v3.0 新增）：**缺失的缓存文件不再被视为「已缓存的空 Namespace」**；只有缓存文件真实存在且为空时才立即返回（`NET/MIGRATION-3.0.md:53`；测试 `NET/test/Apollo.Tests/RepositoryChangeListenerTest.cs:39-75`）。

> **对 SiNan 的含义**：应用启动会同步阻塞在第一次 `GET /configs` 上。若 SiNan 不可达且无本地缓存，宿主启动最多卡 `StartupTimeout`（默认 30s）。

## 1.3 Meta Server 交互（`/services/config`）

实现：`NET/src/Apollo/Internals/ConfigServiceLocator.cs`。

### 1.3.1 请求构造

- URL：`{MetaServer 去尾斜杠}/services/config?appId={AppId}[&ip={LocalIp}]`
  - `ConfigServiceLocator.cs:128`（`uri?.TrimEnd('/') + "/services/config"`）。
  - query 只放 `appId`（`:135`）与 `ip`（`:137`，仅当 `LocalIp` 非空）。
  - **不发送** `cluster` / `dataCenter` / `label` / `env`。
- 多 MetaServer：`MetaServer` 按 `,` 或 `;` 分隔（`ConfigServiceLocator.cs:13`），非法绝对 URI 被丢弃，全非法则回退 `http://localhost:8080`（`:120-125`），随后**随机打乱顺序**（`:145`）。
- 方法：`GET`（`NET/src/Apollo/Util/Http/HttpUtil.cs:23`）。
- 头：仅当 `Secret` 非空白时加 `Authorization` + `Timestamp`（`HttpUtil.cs:19-21`）；无 `Accept`、无自定义 `X-Apollo-*` 头。
- 超时：`options.Timeout`（默认 5000ms）（`HttpUtil.cs:7-8,16`）。

### 1.3.2 响应解析

- 仅接受 `200`（必须 JSON Content-Type）与 `304`；其他状态码抛 `ApolloConfigStatusCodeException`（`HttpUtil.cs:25-40`）。
- 反序列化目标：`IList<ServiceDto>?`，`System.Text.Json` + **camelCase**（`JsonUtil.cs:7-11`）。
  - `ServiceDto` 字段：`AppName`、`HomepageUrl`（默认 `http://localhost:8080`）、`InstanceId`（`NET/src/Apollo/Core/Dto/ServiceDTO.cs:3-10`）。
  - ⚠️ `JsonSerializerOptions.PropertyNameCaseInsensitive` **未开启**（默认 `false`），因此服务端**必须**返回 `appName` / `homepageUrl` / `instanceId` 小驼峰键名；返回 `HomepageUrl` 将无法绑定。
- 空数组 / null → 视为失败，继续尝试下一个 URL（`ConfigServiceLocator.cs:102`）。

### 1.3.3 失败回退与刷新周期

- `UpdateConfigServices(int times = 3, ...)`：循环次数 = `Math.Max(url.Count, 3)`，轮询 `url[index % url.Count]`（`ConfigServiceLocator.cs:91-116`）。
- 全部失败 → 抛 `ApolloConfigException("Get config services failed from \"...\"")`（`:115`）。
- `GetConfigServices()`：若内存列表为空则 `await UpdateConfigServices()`（**并发去重**：`_updateConfigServicesTask` 双检锁，`:75-89`）；仍为空则抛 `ApolloConfigException("No available config service")`（`:58`）。
- 定时刷新：`Timer` 周期 = `RefreshInterval`（默认 5 分钟），`async void`，异常仅 warn（`:61-73`）。
- **配置了 `ConfigServer` 时完全跳过 meta server**：`GetCustomizedConfigService` 把每个 URL 包成 `ServiceDto{HomepageUrl=url, InstanceId=url, AppName="apollo-configservice"}`，且**不创建 Timer**（`:28-44`）。
- 客户端**不会**因为 meta 失败而退回到某个硬编码地址（除 `http://localhost:8080` 默认值外）。

### 1.3.4 服务端交叉验证（`SRV/` v3.1.0）

- 路由：`@RestController @RequestMapping("/services")` + `@RequestMapping("/config")`（**不限 HTTP 方法**），参数 `appId`（`defaultValue = ""`）、`ip`（`required = false`）—— **两个参数都不参与逻辑**，直接返回 `discoveryService.getServiceInstances("apollo-configservice")`（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/metaservice/controller/ServiceController.java:28-52`）。
- 返回体：`ServiceDTO{appName, instanceId, homepageUrl}`，其中 `homepageUrl == instanceId == serviceInstance.getUri().toString()`（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/metaservice/service/DatabaseDiscoveryService.java:46-62`）。
- **鉴权**：`ClientAuthenticationFilter` 的 URL pattern 只覆盖 `/configs/*`、`/configfiles/*`、`/notifications`、`/notifications/*`、`/notifications/v2`、`/notifications/v2/*`，**不含 `/services/*`**（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/ConfigServiceAutoConfiguration.java:91-106`）。即 meta 发现接口不带鉴权。
- ⚠️ v3.1.0 的 meta 发现已改为数据库注册表（`apollo.service.discovery.enabled`，默认 `false`；`SRV/apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/registry/configuration/support/ApolloServiceDiscoveryProperties.java:29-43`），`/services/meta` 已废弃并恒返回空列表（`ServiceController.java:41-45`）。**SiNan 必须自行实现 `/services/config`。**

## 1.4 配置拉取（`/configs/{appId}/{cluster}/{namespace}`）

实现：`NET/src/Apollo/Internals/RemoteConfigRepository.cs`。

### 1.4.1 URL 拼接规则（精确）

`AssembleQueryConfigUrl`（`RemoteConfigRepository.cs:252-291`）：

```
{configService.HomepageUrl 去尾斜杠}/configs/{appId}/{cluster}/{namespaceName}
  ?[releaseKey={previous.ReleaseKey}]
  &[dataCenter={DataCenter}]
  &[label={Label}]
  &[ip={LocalIp}]
  &[messages={JSON}]
```

- path 段用**字符串插值直接拼接**，未做显式 URL 编码（`:262-263`）。`UriBuilder` 会做部分规范化。Java 客户端则用 `urlPathSegmentEscaper` 显式转义（对比见 §3）。
- query 参数**按上述固定顺序**插入（`HttpUtility.ParseQueryString` 保序）：
  - `releaseKey`：**仅当 `_configCache != null`** 时发送（`:270-271`）。
  - `dataCenter`：非空才发（`:273-274`）。
  - `label`：非空才发（`:276-277`）。
  - `ip`：`LocalIp` 非空才发（`:279-281`）。
  - `messages`：**仅当 `_remoteMessages != null`**（即长轮询曾返回过带 `messages` 的通知）时发送，值为 `JsonUtil.Serialize(remoteMessages)`（`:283-284`）。
- `net471` 走 `QueryUtils.Build`（`NET/src/Apollo/Util/QueryUtils.cs:5-15`，`WebUtility.UrlEncode`）；.NET 走 `HttpUtility.ParseQueryString(...).ToString()`（`RemoteConfigRepository.cs:264-289`）。
- **不发送**：`env`、`cluster`（cluster 在 path 中）、任何 `X-Apollo-*` 头、`Accept` 头。
- 方法：`GET`（`HttpUtil.cs:23`）。超时 `options.Timeout`（默认 5000ms）（`HttpUtil.cs:7-8`）。

### 1.4.2 HTTP 头

| 头 | 条件 | 值 | 依据 |
| --- | --- | --- | --- |
| `Authorization` | `Secret` 非空白 | `Apollo {appId}:{Base64(HMACSHA1(UTF8(timestamp + "\n" + url.PathAndQuery), UTF8(secret)))}` | `NET/src/Apollo/Util/Http/HttpUtil.cs:19-21`；`NET/src/Apollo/Util/Http/Signature.cs:8-29` |
| `Timestamp` | 同上 | `DateTimeOffset.Now.ToUnixTimeMilliseconds()` 的字符串 | `Signature.cs:10,18` |

- 签名原文 = `timestamp + "\n" + url.PathAndQuery`（`Signature.cs:15`），即**客户端最终 Uri 的转义后 path+query**。
- 算法 HMAC-SHA1 + Base64（`Signature.cs:23-29`）。
- 客户端**不会**发送任何 `X-Apollo-*` 头；`X-Forwarded-For` 由网络层/代理决定。

服务端校验（`SRV/`）：
- `ClientAuthenticationFilter` 从 `/configs/{appId}` path 或 `/notifications` 的 `appId` query 提取 appId，空白则 `400 InvalidAppId`（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/AccessKeyUtil.java:59-72`；`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/filter/ClientAuthenticationFilter.java:67-71`）。
- 时间戳容差 `accessKeyAuthTimeDiffTolerance` 默认 60s，超出 → `401 RequestTimeTooSkewed`（`ClientAuthenticationFilter.java:102-113,138-149`；`SRV/apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/config/BizConfig.java:55`）。
- 签名用 `request.getRequestURI()` + `"?"` + `request.getQueryString()`（**原始未解码串**）重建（`ClientAuthenticationFilter.java:116-117`；`AccessKeyUtil.java:74-81`）。
- appId 没有任何 enabled secret 时**不校验**（向后兼容），仅有「observable secret」预检告警（`ClientAuthenticationFilter.java:73-84`）。
- 官方 .NET 集成测试已验证 `401`（无签名 / 错误 secret）与 `200`（正确 secret）行为（`NET/test/Apollo.Tests/AccessKeyCompatibilityTest.cs:24-38`）。

### 1.4.3 响应解析

反序列化目标 `ApolloConfig?`（`NET/src/Apollo/Core/Dto/ApolloConfig.cs:3-18`），camelCase：

| JSON 字段 | .NET 属性 | 类型 | 备注 |
| --- | --- | --- | --- |
| `appId` | `AppId` | `string?` | 客户端不校验 |
| `cluster` | `Cluster` | `string?` | 客户端不校验 |
| `namespaceName` | `NamespaceName` | `string?` | 客户端不校验 |
| `releaseKey` | `ReleaseKey` | `string?` | 下一轮作为 `releaseKey` 回传 |
| `configurations` | `Configurations` | `IDictionary<string,string>?` | **值必须是 JSON string** |
| `configSyncType` | `ConfigSyncType` | `string?` | 空或 `"FullSync"` = 全量 |
| `configurationChanges` | `ConfigurationChanges` | `IList<ConfigurationChange>?` | `key` / `newValue` / `configurationChangeType`（`NET/src/Apollo/Core/Dto/ConfigurationChange.cs:3-10`） |

- 200 响应必须带 JSON Content-Type，否则抛 `ApolloConfigException("Response content type is not json: ...")`（`HttpUtil.cs:27-31,42-48`；测试 `NET/test/Apollo.Tests/HttpResponseCompatibilityTest.cs:13-29`）。判定逻辑：取 `MediaType` 按 `/` 切分后的最后一段，大小写不敏感等于 `json`。
- 200 但 body 为 null → `ApolloConfigException("Config server returned an empty response for {ns}")`（`RemoteConfigRepository.cs:146`）。

### 1.4.4 错误处理（404 / 304 / 500 各自行为）

`HttpUtil`（`NET/src/Apollo/Util/Http/HttpUtil.cs:25-40`）：
- `200` → 解析 body；
- `304` → 返回 `HttpResponse{StatusCode=304, Body=default}`（**不读 body**）；
- 其他（含 400/401/404/500）→ 抛 `ApolloConfigStatusCodeException(statusCode, $"Get operation failed for {url}")`。

`RemoteConfigRepository.LoadApolloConfig`（`RemoteConfigRepository.cs:107-198`）：

| 场景 | 行为 | 依据 |
| --- | --- | --- |
| `304` | 记 Debug 日志，返回 `_configCache`；若 `_configCache == null` → 抛 `ApolloConfigException("Config server returned 304 without a cached configuration for {ns}")` | `:140-144` |
| `404` | 置 `notFound = true`，包一层带「please check whether the configs are released in Apollo!」的异常并 warn；**不立即返回**，继续尝试其它 config service | `:165-181` |
| 其它状态码 / 异常 | warn 后继续下一个 service | `:178-187` |
| 全部尝试失败且 `notFound == true` | **返回 `null`**（视为「空配置」，不是错误） | `:193-194` |
| 全部尝试失败且 `notFound == false` | 抛 `ApolloConfigException("Load Apollo Config failed - appId: ..., url: ...")` | `:195-197` |
| 重试轮数 | `isFirst ? 1 : 2`（首次加载只跑 1 轮，之后 2 轮），两轮之间固定 `Task.Delay(1000)` | `:120,190` |
| 服务选择 | 每轮对 `configServices` 随机打乱；把「上次长轮询通知来源」插到队首优先访问 | `:122-127` |

`Sync`（`RemoteConfigRepository.cs:80-105`）对 `null`（404）的处理：
```csharp
var previous = _configCache;
var current = await LoadApolloConfig(...);
if (ReferenceEquals(previous, current)) { _syncException = null; return; }  // 304 或「null→null」
_configCache = current; _syncException = null;
await FireRepositoryChange(Namespace, GetConfig());
```
- 首次加载即 404：`previous == null && current == null` → 引用相等 → 不触发变更，`GetConfig()` 返回空 `Properties`（`:293-294`）。
- 曾有配置后变 404：`_configCache` 被置为 `null`，**触发变更事件且内容清空**。

> **关键语义**：`404` = 「该 namespace 没有已发布配置」，客户端当作空配置处理（不是致命错误）；`500`/`401`/网络异常 = 致命错误，会记入 `_syncException` 并在 `GetConfig()` 时重抛（`:54-59`）。

### 1.4.5 增量同步（v3.0 新增，重要）

`ApplyConfiguration`（`RemoteConfigRepository.cs:200-238`）：
- `configSyncType` 为空或 `"FullSync"` → 要求 `configurations != null`，否则抛 `ApolloConfigException("Full sync response has no configurations")`。
- `configSyncType == "IncrementalSync"` → 要求 `previous?.Configurations != null` 且 `configurationChanges != null`，否则抛 `ApolloConfigException("Invalid incremental config response: ...")`。
- 变更类型（`Trim().ToUpperInvariant()`）：`ADDED` / `MODIFIED` → `merged[key] = newValue`（`newValue == null` 抛异常）；`DELETED` → `merged.Remove(key)`；其它 → 抛 `ApolloConfigException("Invalid incremental config change type: ...")`。
- 合并基于 `previous.Configurations` 的**新字典**（不修改 previous 快照）（`:214`；测试 `NET/test/Apollo.Tests/IncrementalSyncTest.cs:35-61`）。
- **大小写冲突校验**：`ValidateConfigurations` 用 `new Properties(configurations)`（内部 `Dictionary` 用 `StringComparer.OrdinalIgnoreCase`，`NET/src/Apollo/Core/Utils/Properties.cs:9-11`），出现仅大小写不同的重复键会抛 `ArgumentException` → 包装为 `ApolloConfigException("Config response contains conflicting keys")`（`RemoteConfigRepository.cs:240-250`）。
  - ⚠️ **SiNan 约束**：同一 namespace 的 `configurations` 中不得出现仅大小写不同的键（`a` 与 `A`）。
- **自动回退全量**：当 `ApplyConfiguration` 抛 `ApolloConfigException` 且 `_configCache != null` 时，客户端**去掉 `releaseKey` 再发一次全量请求**（`RemoteConfigRepository.cs:147-159`），成功后 `ApplyConfiguration(result, null)`。测试：`NET/test/Apollo.Tests/IncrementalSyncTest.cs:202-263`、`NET/test/Apollo.Tests/LabelSyncTest.cs:43-52`。
- 服务端开关：`config-service.incremental.change.enabled`（默认 `false`）（`SRV/apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/config/BizConfig.java:291-293`；`NET/demo/Apollo.TestServer/ApolloTestServer.cs:30-34`）。
- 服务端增量逻辑：仅当 `releaseKey` 能反查到历史 Release 时才返回 `IncrementalSync`，且**不返回 `configurations`**；异常时 fallback 到全量（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/ConfigController.java:161-214`）。
- **SiNan 建议**：默认只返回全量（`configurations` + `releaseKey`，不带 `configSyncType`），即可完全兼容；不要返回 `IncrementalSync` 除非能保证 `releaseKey` 可回溯。

### 1.4.6 服务端 `/configs` 契约（`SRV/` v3.1.0）

`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/ConfigController.java`：
- `@GetMapping("/{appId}/{clusterName}/{namespace:.+}")`（`:94`），query：`dataCenter`（可选）、`releaseKey`（**默认 `-1`**）、`ip`（可选）、`label`（可选）、`messages`（可选）（`:97-101`）。
- namespace 处理：先剥离 `.properties` 后缀（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/NamespaceUtil.java:35-42`），再按 appId 规范化大小写（`:44-57`）。**只有 `.properties` 会被剥离**，`.json` / `.xml` / `.yml` 等后缀是 namespace 名的一部分。
- `releaseKey` 命中（合并后 releaseKey 与客户端一致）→ `304`（`ConfigController.java:150-159`）。
- 无任何 Release → `404`（`response.sendError(404, ...)`）（`:138-146`）。
- `releaseKey` 合并规则：多个 Release（自身 + 公共 namespace）的 `releaseKey` 用 `+` 拼接（`:150-151`）。⚠️ 因此 `releaseKey` **可能包含 `+`**，客户端原样回传。
- 集群查找顺序：指定 cluster → dataCenter → `default`（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/service/config/AbstractConfigService.java:39-65`）。
- 公共 namespace：若 namespace 不属于该 appId，则尝试加载公共 namespace 的 Release 并合并，自身优先级更高（`ConfigController.java:129-136,258-264`）。
- `messages` 参数：反序列化为 `ApolloNotificationMessages`（`ConfigController.java:286-297`），传给 `ConfigServiceWithCache.findLatestActiveRelease`，用于**在服务端缓存过期判断中主动失效缓存**（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/service/config/ConfigServiceWithCache.java:124-130`）。若忽略该参数，最坏结果是服务端缓存未失效导致返回旧 Release。
- 客户端 IP：优先 `ip` query，否则 `X-FORWARDED-FOR` 第一个值，否则 `remoteAddr`（`ConfigController.java:109-111`；`SRV/apollo-common/src/main/java/com/ctrip/framework/apollo/common/utils/WebUtils.java:34-40`）。

## 1.5 本地缓存文件

- 目录：`{LocalCacheDir ?? (DefaultLocalCacheDir + "/" + AppId)}/config-cache`（`NET/src/Apollo/Internals/LocalFileConfigRepository.cs:16,202-216`）。
  - 默认根：`C:\opt\data`（Windows）/ `/opt/data`（Unix），判定方式 `Environment.CurrentDirectory[0] == '/'`（`NET/src/Apollo/Core/ConfigConsts.cs:14-16`）—— ⚠️ 脆弱实现。
  - 目录不存在时自动 `Directory.CreateDirectory`，失败仅 warn（`LocalFileConfigRepository.cs:218-232`）。
- 文件名：`{appId}+{cluster}+{namespace}.json`（`LocalFileConfigRepository.cs:234-240`，分隔符 `+` 来自 `ConfigConsts.cs:7`）。
- **内容格式：扁平 JSON 对象 `{"key":"value", ...}`**，用 `System.Text.Json` 读写（`NET/src/Apollo/ICacheFileProvider.cs:14-35`；`NET/src/Apollo/Core/Utils/Properties.cs:15-16,49`）。
  - 读：`JsonSerializer.DeserializeAsync<IDictionary<string,string>>`。
  - 写：`JsonSerializer.SerializeAsync(stream, _dict)`（`FileMode.Create`，整体覆盖）。
  - `NET/README.md:59-75` 与之一致。
- 写入时机：`UpdateFileProperties` 中当新旧 `Properties` 不等时落盘（`LocalFileConfigRepository.cs:145-162`）；失败仅 warn（`:192-199`）。
- 读取失败（文件不存在返回 `null`；JSON 损坏抛 `ApolloConfigException`）→ `Initialize` 中仅 warn（`:48-56,164-183`）。
- 非 `.properties` 格式（`json`/`xml`/`yml`…）由 namespace 扩展名推断（`:34-41`），缓存中存的是**原始 `content` 键**，`GetConfig()` 时经 `IConfigAdapter` 展开（`:68-83`；`NET/src/Apollo/IConfigAdapter.cs:14-48`）。
- ⚠️ **与 Java 客户端缓存不兼容**：Java 写的是 `{appId}+{cluster}+{namespace}.properties`（`java.util.Properties` 格式，见 §3）。
- ⚠️ **灰度标签与缓存冲突**：不同 `Label` 的实例共用机器时应配置不同 `LocalCacheDir`（`NET/CHANGELOG.md:38`；`NET/MIGRATION-3.0.md:49-51`；`NET/src/Apollo.Configuration/README.md:102-104`）。

## 1.6 长轮询（`/notifications/v2`）—— 精确语义

实现：`NET/src/Apollo/Internals/RemoteConfigLongPollService.cs`。

### 1.6.1 请求

- 方法：**`GET`**（`NET/src/Apollo/Util/Http/HttpUtil.cs:23`；`RemoteConfigLongPollService.cs:90-92`）。服务端也只支持 GET（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java:101`）。
- URL（`AssembleLongPollRefreshUrl`，`:191-214`）：
  ```
  {configService.HomepageUrl 去尾斜杠}/notifications/v2
    ?appId={AppId}
    &cluster={Cluster}
    &notifications={URL-encoded JSON 数组}
    [&dataCenter={DataCenter}]
    [&ip={LocalIp}]
  ```
  - 参数顺序固定：`appId`、`cluster`、`notifications`、`dataCenter`、`ip`。
  - **不发送** `label`、`messages`、`env`。
- `notifications` 参数 = `JsonUtil.Serialize(_notifications.Select(kvp => new ApolloConfigNotification{NamespaceName=kvp.Key, NotificationId=kvp.Value ?? -1}))`（`:216-221`）。
  - 序列化设置：camelCase + 忽略 null（`NET/src/Apollo/Util/Http/JsonUtil.cs:7-11`），因此 `messages` 字段被省略。
  - 实际形态：`[{"namespaceName":"application","notificationId":-1},{"namespaceName":"foo.json","notificationId":123}]`
  - `notificationId` 初始值 `-1`（`InitNotificationId = -1`，`:19`）。
- 请求体：**无**（GET 无 body）。
- 头：仅 `Secret` 非空时加 `Authorization` + `Timestamp`（`HttpUtil.cs:19-21`）。
- **超时：硬编码 `600000` ms（10 分钟）**（`RemoteConfigLongPollService.cs:90-92`）。⚠️ 不可配置，且远大于服务端默认 60s。

### 1.6.2 循环与退避

`DoLongPollingRefresh`（`:68-129`）：

```
while (!cancelled):
    sleepTime = 50                                  // 默认 50ms
    try:
        if lastServiceDto == null: 从 ConfigServiceLocator 随机挑一个
        url = assemble(...)
        response = GET(url, timeout=600000)
        if response.StatusCode == 200 && response.Body != null:
            UpdateNotifications(body)                 // 更新 notificationId
            UpdateRemoteNotifications(body)           // 合并 messages
            await Notify(lastServiceDto, body)        // 触发仓库同步
            _longPollSuccessSchedulePolicyInMs.Success()   // 重置为 0
        else:
            sleepTime = _longPollSuccessSchedulePolicyInMs.Fail()   // 100 → 200 → 400 → 800 → 1000(上限)
        if response.StatusCode == 304 && random.NextDouble() >= 0.5:
            lastServiceDto = null                     // 50% 概率换服务实例做负载均衡
        _longPollFailSchedulePolicyInSecond.Success()
    catch:
        lastServiceDto = null
        sleepTimeInSecond = _longPollFailSchedulePolicyInSecond.Fail()  // 1 → 2 → 4 → ... → 120(上限)
        sleepTime = sleepTimeInSecond * 1000
    finally:
        await Task.Delay(sleepTime)
```

- 退避策略：`ExponentialSchedulePolicy(lower, upper)`，`Fail()` = 首次返回 `lower`，之后 `min(last << 1, upper)`；`Success()` 归零（`NET/src/Apollo/Core/Schedule/ExponentialSchedulePolicy.cs:3-9`）。
- 两条策略：`fail` = `(1, 120)` 秒（`:20`）；`success/非200` = `(100, 1000)` 毫秒（`:21`）。
- **稳态节奏**：服务端 60s 超时返回 304 → 客户端 sleep 100→200→400→800→1000ms 封顶 → **约每 1 秒重连一次**（每次长轮询挂起约 60s）。SiNan 必须能承受该连接/请求速率。
- **异常**（含 400/401/500、非 JSON Content-Type、超时、JSON 解析失败）→ 走 fail 退避，1s 起指数增长到 120s 封顶（`:114-123`）。
- ⚠️ `HttpUtil` 对 `200` 强制要求 JSON Content-Type，长轮询 200 响应**必须**带 `application/json`（`HttpUtil.cs:27-31`）。

### 1.6.3 304 与 200 的处理

| 状态码 | 行为 | 依据 |
| --- | --- | --- |
| `304` | 不更新通知、不触发同步；进入 100~1000ms 退避；50% 概率重选 config service | `:105-110` |
| `200` + body 非 null | 更新 notificationId、合并 messages、触发同步、重置退避 | `:96-104` |
| `200` + body 为 null | 走 else 分支（等同非 200） | `:96,105-106` |
| 其它 | 抛 `ApolloConfigStatusCodeException` → catch → 指数退避（1s~120s） | `HttpUtil.cs:40`；`:114-123` |

### 1.6.4 收到通知后的行为（重新拉取哪些 namespace）

`Notify`（`:131-164`）：

```csharp
foreach (var notification in notifications)
{
    var namespaceName = notification.NamespaceName;
    if (namespaceName == null) continue;

    var toBeNotified = new List<RemoteConfigRepository>();
    if (_longPollNamespaces.TryGetValue(namespaceName, out var registries)) toBeNotified.AddRange(registries);
    if (_longPollNamespaces.TryGetValue($"{namespaceName}.properties", out registries)) toBeNotified.AddRange(registries);

    if (!_remoteNotificationMessages.TryGetValue(namespaceName, out var originalMessages)) return;   // ⚠️ return 而非 continue

    var remoteMessages = originalMessages.Clone();
    await Task.WhenAll(toBeNotified.Select(r => r.OnLongPollNotified(lastServiceDto, remoteMessages)));
}
```

- 触发对象：注册在 `_longPollNamespaces` 中、namespace 名**精确等于** `notification.namespaceName` 的仓库，**加上**名为 `{namespaceName}.properties` 的仓库（`:142-148`）。
  - 即：服务端返回 `application` 时，客户端同时通知 `application` 与 `application.properties` 两个仓库。
  - ⚠️ 服务端返回的 `namespaceName` 必须是客户端注册时使用的名字。服务端会剥离 `.properties` 并规范化大小写，但在有大小写差异时会通过 `DeferredResultWrapper` 还原成**客户端原始 namespace 名**（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/wrapper/DeferredResultWrapper.java:47-54,83-107`）。
- ⚠️⚠️ **致命约束（SiNan 必须满足）**：若该 namespace 在 `_remoteNotificationMessages` 中没有条目，`Notify` 会 **`return`（直接放弃整批通知，包括后续 namespace）**。而 `_remoteNotificationMessages` 只在通知的 `messages.details` **非空**时才创建条目（`UpdateRemoteNotifications`，`:183-189`）。
  - 由于 `UpdateNotifications` 已经把 notificationId 更新了（`:98`），客户端**不会**再收到同一变更的通知，只能等 5 分钟兜底刷新。
  - **结论：`/notifications/v2` 的 200 响应中，每个 notification 必须带 `messages` 且 `details` 至少 1 项。**
  - 官方服务端始终满足此条件：初始检查路径只在 `latestId > clientSideId` 时产生通知，此时必有 watch key 命中（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java:236-254`）；推送路径显式 `addMessage(content, message.getId())`（`:283-285`）。
  - Java 客户端此处是 `originalMessages == null ? null : clone()`，**不会**跳过（`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/RemoteConfigLongPollService.java:254-267`）—— 这是 .NET 客户端的偏离点。
- `OnLongPollNotified`（`NET/src/Apollo/Internals/RemoteConfigRepository.cs:296-310`）：
  1. 记录 `_longPollServiceDto`（下次拉取优先访问该实例）与 `_remoteMessages`；
  2. `await Sync(false, ...)` —— 立即拉取，**只针对被通知的 namespace 仓库**；
  3. 异常仅 warn（不重试，等下一轮长轮询或 5 分钟兜底）。

### 1.6.5 notificationId 的维护方式

- 存储：`_notifications`：`ConcurrentDictionary<string, long?>`，key = 客户端注册的 namespace 名（`:23`）。
- 初始化：`Submit` 时 `TryAdd(namespaceName, -1)`（`:37`）。⚠️ `TryAdd` 不会覆盖已有值。
- 更新（`UpdateNotifications`，`:166-181`）：
  - 仅当 `_notifications` **已包含**该 key 时才更新为 `notification.NotificationId`；
  - 同时尝试更新 `{namespaceName}.properties` 变体；
  - **不做「只增不减」校验**（直接覆盖）；不做跨 namespace 校验。
- `messages` 合并（`UpdateRemoteNotifications`，`:183-189` + `NET/src/Apollo/Core/Dto/ApolloNotificationMessages.cs:7-14`）：
  - 仅当 `notification.Messages is { Details.Count: >= 1 }` 才 `GetOrAdd` 条目并 `MergeFrom`；
  - `MergeFrom` 保证 **notificationId 单调不减**（`!TryGetValue || value < entry.Value` 才覆盖）。
  - `Clone()` 复制 `Details` 字典，避免与仓库共享可变状态（`:16`）。
- **服务端 notificationId 语义**：`ReleaseMessage.id`（DB 自增主键）。服务端对每个 namespace 取其所有 watch key 的最新 `ReleaseMessage.id` 的**最大值**，只有 `latestId > clientSideId` 才推送（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java:231-254`）。watch key 格式 = `appId+cluster+namespace`（`SRV/apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/utils/ReleaseMessageKeyGenerator.java:37-39`），包含指定 cluster / dataCenter / `default` 三类（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/WatchKeysUtil.java:102-123`），公共 namespace 额外使用公共 appId 的 key（`:82-100`）。
- **服务端 `messages.details` 的 key 必须是 `configAppId+cluster+namespace`**（公共 namespace 用公共 appId），因为服务端缓存失效判断用 `generate(appId, clusterName, namespaceName)` 精确匹配（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/service/config/ConfigServiceWithCache.java:113,125-126`）。大小写需保持一致（.NET 客户端序列化时保留原样，测试 `NET/test/Apollo.Tests/IncrementalSyncTest.cs:19-32`）。

### 1.6.6 服务端长轮询契约（`SRV/` v3.1.0）

`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java`：
- `@RequestMapping("/notifications/v2")` + `@GetMapping`（`:69,101`）。参数：`appId`（必填）、`cluster`（必填）、`notifications`（必填）、`dataCenter`（可选）、`ip`（可选，**声明但未使用**，`:106`）。
- `notifications` 解析失败或过滤后为空 → `BadRequestException.invalidNotificationsFormat` → **400**（`:107-124`）。
- 挂起时长：`bizConfig.longPollingTimeoutInMilli()` = `long.polling.timeout`（秒，默认 **60**，clamp 到 `[1, 90]`）× 1000（`SRV/apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/config/BizConfig.java:60,105-111`）。注释明确「java client's long polling timeout is 90 seconds, so server side must be less than 90」。
- **超时返回 `304`**：`DeferredResultWrapper` 用 `new DeferredResult<>(timeoutInMilli, NOT_MODIFIED_RESPONSE_LIST)`，`NOT_MODIFIED_RESPONSE_LIST = new ResponseEntity<>(HttpStatus.NOT_MODIFIED)`（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/wrapper/DeferredResultWrapper.java:36-45`）。
- **有变更返回 `200`**：body = `[{namespaceName, notificationId, messages:{details:{watchKey: id}}}]`；推送路径显式设置 `Content-Type: application/json;charset=UTF-8`（`NotificationControllerV2.java:286-288`），初始检查路径走 `new ResponseEntity<>(notifications, HttpStatus.OK)`（`DeferredResultWrapper.java:106`）。
- namespace 过滤：剥离 `.properties` 后缀 + 按 appId 规范化大小写；同 namespace 大小写冲突时**保留 notificationId 较小者**（`:198-224`）。
- 大量客户端时批量通知（`releaseMessageNotificationBatch` 默认 100，间隔 100ms）（`:291-309`；`SRV/apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/config/BizConfig.java:58-59,241-251`）。
- 鉴权：`/notifications/v2` 在 `ClientAuthenticationFilter` 覆盖范围内，appId 取自 query 参数（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/ConfigServiceAutoConfiguration.java:100-103`；`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/AccessKeyUtil.java:67-69`）。

## 1.7 配置变更回调 / 监听 API 与线程模型

### 1.7.1 v3.0 已移除原生监听 API

- `NET/CHANGELOG.md:41`、`NET/MIGRATION-3.0.md:30-32`、`NET/src/Apollo.Configuration/README.md:186-188`：**「本项目不再提供原生 Apollo 配置变更通知接口」**，需用 `IConfiguration` 的 `ChangeToken.OnChange` / `IOptionsMonitor.OnChange`。
- 仍存在但为**内部**契约的监听接口：
  - `IRepositoryChangeListener.OnRepositoryChange(string namespaceName, Properties newProperties) → Task`（**异步**，`NET/src/Apollo/Internals/IRepositoryChangeListener.cs:5-12`）。
  - `IConfigRepository.AddChangeListener / RemoveChangeListener`（`NET/src/Apollo/Internals/IConfigRepository.cs:5-23`）。
  - 均为 `public` 接口但位于 `Internals` 命名空间，实现类 `internal`（`AbstractConfigRepository`、`LocalFileConfigRepository`、`RemoteConfigRepository`）。

### 1.7.2 事件链

```
RemoteConfigRepository.Sync
  → FireRepositoryChange(Namespace, GetConfig())        // RemoteConfigRepository.cs:99
      → LocalFileConfigRepository.OnRepositoryChange    // LocalFileConfigRepository.cs:136-143
          → UpdateFileProperties(new Properties(...))   // 落盘
          → FireRepositoryChange(namespaceName, GetConfig())
              → ApolloConfigurationProvider.OnRepositoryChange  // ApolloConfigurationProvider.cs:38-45
                  → SetData(newProperties); OnReload()  // IConfiguration 变更令牌
                      → ChangeToken.OnChange / IOptionsMonitor.OnChange
```

- `AbstractConfigRepository.FireRepositoryChange`（`NET/src/Apollo/Internals/AbstractConfigRepository.cs:49-75`）：
  - 先在 `_waitHandle`（`SemaphoreSlim(1,1)`）保护下**快照**监听器列表，再 `Task.WhenAll` 并发调用；
  - 单个监听器抛异常只记 Error 日志，不影响其它监听器（测试 `NET/test/Apollo.Tests/RepositoryChangeListenerTest.cs:11-22`）；
  - 监听器可在通知过程中安全注销（快照语义，测试 `:24-36`）。
- `AddChangeListener` / `RemoveChangeListener` 是**同步阻塞**（`_waitHandle.Wait()`）（`AbstractConfigRepository.cs:20-47`）。

### 1.7.3 线程模型

- 定时刷新：`Timer` + `async void`（`RemoteConfigRepository.cs:22,42,61-62`；`ConfigServiceLocator.cs:18,31,61`）。
- 长轮询：单循环 `Task`，`ExecutionContext.SuppressFlow()` 后 fire-and-forget（`RemoteConfigLongPollService.cs:42-66`）。
- 同步入口：`RemoteConfigRepository.Sync` 用 `SemaphoreSlim(1,1)` 串行化（`RemoteConfigRepository.cs:24,82,101-104`），并发刷新会排队并使用**最新** `_configCache.ReleaseKey`（测试 `NET/test/Apollo.Tests/IncrementalSyncTest.cs:96-154`）。
- `ApolloConfigurationProvider.OnRepositoryChange` 在长轮询/定时任务线程上**同步**执行 `SetData` + `OnReload()`（`ApolloConfigurationProvider.cs:38-45`），因此 `IConfiguration` 的变更回调运行在 SDK 后台线程。
- `IConfiguration` 键名大小写不敏感（`Dictionary<string,string?>(StringComparer.OrdinalIgnoreCase)`，`ApolloConfigurationProvider.cs:25`）；`sectionKey` 存在时加前缀 `{sectionKey}:`（`:32`）。

## 1.8 灰度规则：客户端上报 IP / 标签

### 1.8.1 客户端上报内容

| 参数 | 出现位置 | 条件 | 依据 |
| --- | --- | --- | --- |
| `ip` | `/services/config` query | `LocalIp` 非空 | `ConfigServiceLocator.cs:137` |
| `ip` | `/configs` query | `LocalIp` 非空 | `RemoteConfigRepository.cs:279-281` |
| `ip` | `/notifications/v2` query | `LocalIp` 非空 | `RemoteConfigLongPollService.cs:206-207` |
| `label` | **仅 `/configs` query** | `Label` 非空 | `RemoteConfigRepository.cs:276-277` |
| `dataCenter` | `/configs`、`/notifications/v2` query | 非空 | `RemoteConfigRepository.cs:273-274`；`RemoteConfigLongPollService.cs:204` |

- `LocalIp` 默认取「有网关的、非回环 IPv4 网卡」的第一个地址（按网关数量降序），失败回退 `127.0.0.1`（`NET/src/Apollo/Foundation/NetworkInterfaceManager.cs:16-33`）。`PreferSubnet` 支持 CIDR 匹配（`:52-84`）。
- **`label` 不参与长轮询**，因此标签灰度只能在配置拉取阶段生效；长轮询仍会因 namespace 有新 Release 而被唤醒。
- ⚠️ **`.NET` 目标下的 `Label` 接口陷阱**：`IApolloOptions` 在 `#if NET` 下把 `Label` 声明为**默认接口成员** `string? Label => default;`（`NET/src/Apollo/IApolloOptions.cs:54-58`）。`ApolloOptions` 类显式声明了 `public string? Label { get; set; }`（`ApolloOptions.cs:71`），按 C# 隐式实现规则会覆盖默认实现 —— **推断**：`ApolloOptions` 路径下 label 正常发送。但**任何自定义 `IApolloOptions` 实现**（在 net8.0/net11.0 下）若不显式声明 `Label`，将始终得到 `null`，即**不发 label**。`net471` 下 `Label` 是抽象成员，必须实现。
  - 官方测试用 `Mock<IApolloOptions>` 显式 `SetupGet(o => o.Label)`，绕过了该问题（`NET/test/Apollo.Tests/LabelSyncTest.cs:28-29,88-89`）。
- 配置来源：`Apollo:Label`（`NET/src/Apollo.Configuration/README.md:102-104`）；`net471` 的 `Apollo.Label`（`NET/src/Apollo.ConfigurationManager/Util/ConfigUtil.cs:134`）。

### 1.8.2 服务端灰度匹配（`SRV/`）

- `GrayReleaseRulesHolder.findReleaseIdFromGrayReleaseRule(clientAppId, clientIp, clientLabel, configAppId, configCluster, configNamespace)`（`SRV/apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/grayReleaseRule/GrayReleaseRulesHolder.java:137-155`）。
- 规则项匹配：`(appIdMatches && ipMatches) || (appIdMatches && labelMatches)`（`SRV/apollo-common/src/main/java/com/ctrip/framework/apollo/common/dto/GrayReleaseRuleItemDTO.java:64-79`）：
  - `appIdMatches`：`equalsIgnoreCase`；
  - `ipMatches`：`clientIpList` 含 `*` 或含客户端 IP；
  - `labelMatches`：`clientLabelList` 含 `*` 或含客户端 label（`ALL_IP = ALL_Label = "*"`，`:29-30`）。
- 命中且分支 `ACTIVE` → 返回灰度 `releaseId`，用 `findActiveOne(grayReleaseId)` 取 Release；否则回退到最新活跃 Release（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/service/config/AbstractConfigService.java:79-97`）。
- 规则缓存大小写不敏感（`TreeMultimap` + `CASE_INSENSITIVE_ORDER`），`label` 灰度只在 `clientLabel` 非空时才可能命中（`GrayReleaseRulesHolder.java:81-87,162-179`）。
- 官方 .NET 集成测试已用真实 Apollo 3.0 验证 label 灰度（含 `canary &/+` 这类需转义的 label、JSON namespace 灰度）（`NET/test/Apollo.Tests/LabelSyncTest.cs:74-125`）。

## 1.9 已知限制、已知 bug、未实现功能

| # | 问题 | 依据 | 影响 |
| --- | --- | --- | --- |
| 1 | **长轮询通知缺少 `messages` 时整批被丢弃**（`return` 而非 `continue`） | `RemoteConfigLongPollService.cs:150` | 服务端必须返回非空 `messages.details`，否则配置更新最长延迟 5 分钟 |
| 2 | 长轮询超时硬编码 600000ms，不可配置 | `RemoteConfigLongPollService.cs:90-92` | 服务端挂起 > 10 分钟会导致客户端超时并进入 1~120s 退避 |
| 3 | 每次 HTTP 请求 `new HttpClient(handler, disposeHandler: false)` 且**从不 Dispose** | `HttpUtil.cs:14-23` | HttpClient 实例泄漏（靠 GC），高频率长轮询下有资源压力 |
| 4 | 长轮询无 QPS 限流（Java 有 `RateLimiter`） | `RemoteConfigLongPollService.cs:74-128` vs `JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/RemoteConfigLongPollService.java:112,169-175` | 大量 namespace 时可能产生突发请求 |
| 5 | `LocalFileConfigRepository` 变更时不校验 namespace 是否匹配（`OnRepositoryChange(namespaceName, ...)` 直接用上游给的 namespace） | `LocalFileConfigRepository.cs:136-143` | 潜在串扰（未验证实际触发条件） |
| 6 | `ConfigConsts.IsUnix` 用 `Environment.CurrentDirectory[0] == '/'` 判定平台 | `ConfigConsts.cs:14` | 工作目录异常时缓存根路径错误 |
| 7 | 首次加载只重试 1 轮（`isFirst ? 1 : 2`），且两轮之间无条件 `Task.Delay(1000)`（含最后一轮之后） | `RemoteConfigRepository.cs:120,190` | 启动更慢；与 Java 相反（Java 首次 `maxRetries=2`） |
| 8 | 404 被当作「空配置」而非错误 | `RemoteConfigRepository.cs:170-177,193-194` | 与 Java 抛异常的行为不一致 |
| 9 | 增量同步无「releaseKey 不匹配」校验，直接信任服务端 | `RemoteConfigRepository.cs:200-238` | 若服务端返回的增量基于不同基线，会静默产生错误配置 |
| 10 | `Properties` 用 `OrdinalIgnoreCase`，仅大小写不同的键会抛异常 | `Properties.cs:9-11`；`RemoteConfigRepository.cs:240-250` | SiNan 不能返回仅大小写不同的键 |
| 11 | `Apollo.Configuration` / `ExtensionsHosting` / `ConfigAdapter.Yaml` 无 `net11.0` 资产 | `Apollo.Configuration.csproj:14` 等 | .NET 11 项目需回落到 `net8.0` 资产 |
| 12 | 无原生变更监听 API（v3.0 移除） | `NET/CHANGELOG.md:41` | 只能用 `IConfiguration` 变更令牌 |
| 13 | 缓存文件格式与 Java 不兼容（`.json` vs `.properties`） | `LocalFileConfigRepository.cs:234-240` vs `JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/LocalFileConfigRepository.java:298-303` | 双语言客户端不能共享离线缓存 |
| 14 | 缺失缓存文件会触发 `StartupTimeout` 等待（v3.0 行为变更） | `NET/MIGRATION-3.0.md:53`；`RepositoryChangeListenerTest.cs:39-58` | 首次部署/缓存丢失时启动最多卡 30s |

---

# 2. 官方 Java 客户端（apollo-java 2.6.0-SNAPSHOT）—— 对照基线

## 2.1 版本与模块

- 版本：`2.6.0-SNAPSHOT`（`JAVA/pom.xml:63`）；CHANGES 标题 `Apollo Java 2.6.0`（`JAVA/CHANGES.md:5`）。
- Maven 模块（`JAVA/pom.xml:83-88`）：`apollo-core`、`apollo-client`、`apollo-client-config-data`、`apollo-mockserver`、`apollo-openapi`、`apollo-plugin`。
- 关键依赖：`slf4j-api 1.7.21`、`guava 33.7.1-jre`、`gson 2.8.9`、`guice 5.0.1`（`JAVA/pom.xml:111-131`）。**JSON 用 Gson，不是 Jackson。**

## 2.2 初始化与配置项

- 注入器：`ApolloInjector` / `DefaultInjector`（`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/DefaultInjector.java`）。
- 配置项集中在 `ConfigUtil`（`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/util/ConfigUtil.java`）：

| 配置项 | 默认值 | 依据 |
| --- | --- | --- |
| `apollo.refreshInterval` | `5`（`TimeUnit.MINUTES`） | `:53-54,218-227` |
| `apollo.connectTimeout` | `1000` ms | `:55,188-201` |
| `apollo.readTimeout` | `5000` ms | `:56,203-216` |
| `apollo.discoveryQPS` | `1` | `:47,263-267` |
| `apollo.discoveryConnectTimeout` / `ReadTimeout` | `1000` / `1000` ms | `:49-51,251-261` |
| `apollo.loadConfigQPS` | `2` | `:58,270-274` |
| `apollo.longPollQPS` | `2` | `:59,276-281` |
| `apollo.longPollingInitialDelayInMills` | `2000` ms | `:67,467-482` |
| `apollo.cluster` | `System.getProperty("apollo.cluster")` → `DataCenter` → `default` | `:147-160`；`JAVA/apollo-core/src/main/java/com/ctrip/framework/apollo/core/ConfigConsts.java:24` |
| `apollo.cache-dir` / `APOLLO_CACHE_DIR` | `C:\opt\data\{appId}` / `/opt/data/{appId}` | `:312-354`；常量 `JAVA/apollo-core/src/main/java/com/ctrip/framework/apollo/core/ApolloClientSystemConsts.java:57-74` |
| `apollo.config-service` / `APOLLO_CONFIG_SERVICE` | 无（配置后跳过 meta 发现） | `JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/ConfigServiceLocator.java:103-143` |
| `apollo.meta` / `APOLLO_META` | `http://apollo.meta` | `JAVA/apollo-core/src/main/java/com/ctrip/framework/apollo/core/MetaDomainConsts.java:61,79-86` |
| `apollo.label` / `APOLLO_LABEL` | 无 | `JAVA/apollo-core/src/main/java/com/ctrip/framework/apollo/core/ApolloClientSystemConsts.java:32,42`；`JAVA/apollo-core/src/main/java/com/ctrip/framework/foundation/internals/provider/DefaultApplicationProvider.java:159-189` |
| `apollo.access-key.secret` / `APOLLO_ACCESS_KEY_SECRET` | 无 | `ApolloClientSystemConsts.java:91-103`；`DefaultApplicationProvider.java:191-227` |
| `app.id` / `APP_ID` | `ApolloNoAppIdPlaceHolder` | `ConfigUtil.java:108-118`；`DefaultApplicationProvider.java:128-157` |

- 优先级（appId / label / secret）：`System Property` → `OS 环境变量` → `classpath:/META-INF/app.properties`（`JAVA/apollo-core/src/main/java/com/ctrip/framework/foundation/internals/provider/DefaultApplicationProvider.java:128-227`）。
- 缓存目录优先级：`System Property` → 环境变量 → `server.properties` → `app.properties` → 废弃键（`ConfigUtil.java:334-393`）。
- `Env` 只用于选 meta server 与 `Env.LOCAL` 判定（`ConfigUtil.java:176-186,427-434`）。

## 2.3 Meta Server 交互

- URL：`{metaDomain}/services/config?appId={appId}[&ip={localIp}]`（`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/ConfigServiceLocator.java:291-303`）。
- 超时：`discoveryConnectTimeout` / `discoveryReadTimeout`（默认各 1000ms）（`:247-248`）。
- 重试：`maxRetries = 2`，失败间 sleep `onErrorRetryInterval`（1s）（`:250-280`）。
- 空响应 → `continue`（换下一次重试）（`:260-263`）。
- 全部失败 → 抛 `ApolloConfigException("Get config services failed from ...")`（`:282-283`）。
- `getConfigServices()`：列表为空时**立即抛异常**（quick fail）并异步触发一次更新（`:200-210`）—— 与 .NET 的 `await` 行为不同。
- 定时刷新：周期 = `refreshInterval`（默认 5 分钟）（`:222-232`）。
- 限流：`RateLimiter(discoveryQPS)`，`tryAcquire()` 失败直接返回不等待（`:234-242`）。
- 多 meta 地址：按 `,` 拆分，随机打乱后用 `NetUtil.pingUrl(address + "/services/config")` 选第一个可用，60s 刷新（`JAVA/apollo-core/src/main/java/com/ctrip/framework/apollo/core/MetaDomainConsts.java:67,153-230`）。
- 配置了 `apollo.config-service` 时直接 mock `ServiceDTO` 列表且不刷新（`ConfigServiceLocator.java:89-101,129-142`）。

## 2.4 配置拉取

`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/RemoteConfigRepository.java`：
- URL（`:321-360`）：
  ```
  {homepageUrl}/configs/{appId}/{cluster}/{namespace}
    ?[releaseKey][&dataCenter][&ip][&label][&messages]
  ```
  - path 段用 `UrlEscapers.urlPathSegmentEscaper()` 转义（`:74,325-326`）；query 用 `urlFormParameterEscaper()`。
  - `releaseKey` 仅当 `previousConfig != null`（`:329-331`）。
  - `label` 来自 `m_configUtil.getApolloLabel()`（`:342-345`）。
  - `messages` = `GSON.toJson(remoteMessages)`（`:347-349`）。
  - **query 参数顺序不固定**（`HashMap` + `Joiner`）—— 与 .NET 的固定顺序不同。
- 限流：`RateLimiter(loadConfigQPS)`（`:113,193-199`）。
- 重试：`maxRetries = m_configNeedForceRefresh ? 2 : 1`（**首次/强制刷新 2 轮**，普通 1 轮）（`:205`）；错误间 sleep = 强制刷新用 `onErrorRetryInterval`（1s），否则用 `ExponentialSchedulePolicy(onErrorRetryInterval, onErrorRetryInterval * 8)`（`:310-311`）。
- `304` → 返回缓存（`:255-258`）。
- `404` → `break retryLoopLabel` 后**抛 `ApolloConfigException`**（`:282-300,315-318`）—— 与 .NET 返回 `null` 不同。
- 增量同步：`ConfigSyncType.fromString`；`INCREMENTAL_SYNC` → `mergeConfigurations`；`UNKNOWN` → 抛 `ApolloConfigException`（`:262-277`；`:388-416`）。**没有「去掉 releaseKey 重拉全量」的自动回退**（与 .NET 不同）。
- `ConfigSyncType` 枚举值：`FullSync` / `IncrementalSync` / `Unknown`（`JAVA/apollo-core/src/main/java/com/ctrip/framework/apollo/core/enums/ConfigSyncType.java:27`）；空字符串 → `FULL_SYNC`（`:41-51`）。
- 变更类型非法 → `Preconditions.checkArgument` 抛 `IllegalArgumentException`（`JAVA/apollo-core/src/main/java/com/ctrip/framework/apollo/core/enums/ConfigurationChangeType.java:30-36`）。
- 定时刷新：`scheduleAtFixedRate(refreshInterval)`（`:142-155`）；`onLongPollNotified` 设 `m_configNeedForceRefresh = true` 后异步 `trySync()`（`:366-377`）。
- HTTP 层：`HttpURLConnection`，`GET`，仅 200/304 正常返回，其它抛 `ApolloConfigStatusCodeException`；**不校验 Content-Type**（`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/util/http/DefaultHttpClient.java:89-183`）。
- 签名：`Authorization: Apollo {appId}:{HMAC-SHA1(timestamp + "\n" + pathWithQuery)}` + `Timestamp`，`pathWithQuery` 由 `new URL(url)` 的 `getPath()` + `"?"` + `getQuery()` 得到（`JAVA/apollo-core/src/main/java/com/ctrip/framework/apollo/core/signature/Signature.java:33-70`）。

## 2.5 本地缓存

- 目录：`{defaultLocalCacheDir}/config-cache`，`defaultLocalCacheDir` = `{cacheRoot}/{appId}`，默认 `C:\opt\data\{appId}` / `/opt/data/{appId}`；目录不可写时回退到 classpath（`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/LocalFileConfigRepository.java:53,88-103`；`ConfigUtil.java:312-332`）。
- **文件名：`{appId}+{cluster}+{namespace}.properties`**，内容为 `java.util.Properties.store()` 格式（带 `#Persisted by DefaultConfig` 注释头）（`LocalFileConfigRepository.java:242-274,298-303`）。
- **与 .NET 的 `.json` 完全不兼容。**
- 读取失败（文件不存在/不可读）→ 抛 `ApolloConfigException`，`m_sourceType = NONE`（`:205-240,174-177`）。
- 变更时若新旧 `Properties` 相等则跳过落盘（`:195-203`）。

## 2.6 长轮询

`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/RemoteConfigLongPollService.java`：
- 方法：**`GET`**（`:198` `m_httpClient.doGet(request, m_responseType)`）。
- URL（`:322-344`）：
  ```
  {homepageUrl}/notifications/v2?appId=..&cluster=..&notifications=..[&dataCenter=..][&ip=..]
  ```
  - `notifications` = `GSON.toJson(List<ApolloConfigNotification>)`，字段 `namespaceName` / `notificationId`（`messages` 为 null 时 Gson 省略）（`:346-354`）。
  - **不发送 `label`**。
- 读超时：**`LONG_POLLING_READ_TIMEOUT = 90 * 1000`**，注释「should be longer than server side's long polling timeout, which is now 60 seconds」（`:74-75,189`）。
- 初始 notificationId：`ConfigConsts.NOTIFICATION_ID_PLACEHOLDER = -1`（`:73`；`JAVA/apollo-core/src/main/java/com/ctrip/framework/apollo/core/ConfigConsts.java:30`）。
- 限流：`RateLimiter(longPollQPS)`，`tryAcquire(5, SECONDS)`（`:112,169-175`）。
- 初始延迟：`longPollingInitialDelayInMills` 默认 2000ms（`:137-148`）。
- 退避：`ExponentialSchedulePolicy(1, 120)` 秒（`:100`）；**304 不做退避**（只 50% 概率换实例）（`:208-211`）—— 与 .NET 的 100~1000ms 退避不同。
- 200 + body 非 null → `updateNotifications` + `updateRemoteNotifications` + `notify`（`:201-206`）。
- `notify`（`:239-269`）：**`originalMessages == null ? null : clone()`，不会跳过**；会通知 `{namespaceName}` 与 `{namespaceName}.properties` 两个 key 的仓库。
- `updateNotifications`：仅更新已注册的 key + `.properties` 变体（`:271-290`）。
- `updateRemoteNotifications`：仅当 `messages` 非 null 且非空才合并（`:292-311`）；`mergeFrom` 保证 id 单调不减（`JAVA/apollo-core/src/main/java/com/ctrip/framework/apollo/core/dto/ApolloNotificationMessages.java:62-74`），`details` 用 `TreeMap`（**有序**）（`:30-32`）。
- 服务实例选择：`ConfigServiceLoadBalancerClient` SPI，默认 `RandomConfigServiceLoadBalancerClient`（`:93-94,356-359`；`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/spi/RandomConfigServiceLoadBalancerClient.java`）。

## 2.7 变更监听 API 与线程模型

- 公开 API：`Config.addChangeListener(ConfigChangeListener)` / `(listener, interestedKeys)` / `(listener, interestedKeys, interestedKeyPrefixes)`、`removeChangeListener`（`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/AbstractConfig.java:91-120`）。
- 事件对象：`ConfigChangeEvent`（含 `changedKeys`、`isChanged(key)`）、`ConfigChange{propertyName, oldValue, newValue, changeType}`（`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/model/ConfigChange.java`、`ConfigChangeEvent.java`）。
- 通知线程：全局 `Executors.newCachedThreadPool(ApolloThreadFactory.create("Config", true))`，`notifyAsync` 提交任务，异常只记日志（`AbstractConfig.java:56,79-81,489-509`）。
- 变更计算：`calcPropertyChanges` 逐键比较，产出 `ADDED` / `DELETED` / `MODIFIED`（`:569-609`）。
- 仓库层：`AbstractConfigRepository.fireRepositoryChange` 同步遍历 `CopyOnWriteArrayList` 监听器，单个异常只记日志（`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/AbstractConfigRepository.java:37,67-76`）。
- **与 .NET 的差异**：Java 仍保留原生 `ConfigChangeListener` + 键级过滤；.NET v3.0 已移除，只能用 `IConfiguration` 变更令牌。

---

# 3. .NET 与 Java 客户端行为差异清单

| # | 维度 | apollo.net v3.0.0 | apollo-java 2.6.0-SNAPSHOT | 对 SiNan 的影响 |
| --- | --- | --- | --- | --- |
| 1 | 长轮询方法 | `GET`（`RemoteConfigLongPollService.cs:90-92`） | `GET`（`RemoteConfigLongPollService.java:198`） | 一致 |
| 2 | 长轮询读超时 | 硬编码 600s（`:90-92`） | 90s（`:74-75`） | SiNan 挂起上限建议 ≤ 60s（服务端默认），兼容两者 |
| 3 | 长轮询 304 后 | 100→1000ms 退避（`:105-106,21`） | 无退避，仅 50% 换实例（`:208-211`） | .NET 稳态约 1 req/s；SiNan 需承受 |
| 4 | 长轮询失败退避 | 1→120s（`:20,118-122`） | 1→120s（`:100,220-229`） | 一致 |
| 5 | **通知无 `messages` 时** | **整批 `return`，不触发同步**（`:150`） | 传 `null`，仍触发同步（`:254-267`） | ⚠️ SiNan **必须**返回非空 `messages.details` |
| 6 | 配置拉取重试轮数 | 首次 1 轮，之后 2 轮（`RemoteConfigRepository.cs:120`） | 强制刷新 2 轮，普通 1 轮（`:205`） | SiNan 需容忍 404 后仍被重试 |
| 7 | **404 语义** | 返回 `null` = 空配置，不抛异常（`:170-177,193-194`） | 抛 `ApolloConfigException`（`:285-300,315-318`） | SiNan 对「无发布配置」应返回 404 |
| 8 | 增量同步非法响应 | 自动去掉 `releaseKey` 重拉全量（`:147-159`） | 抛异常，无回退（`:271-275`） | SiNan 建议只返回全量 |
| 9 | 配置 URL query 顺序 | 固定：`releaseKey,dataCenter,label,ip,messages`（`:270-284`） | `HashMap` 无序（`:327-355`） | 签名校验必须用**原始 query 串**，不能依赖顺序 |
| 10 | path 段转义 | 未显式转义（`:262-263`） | `urlPathSegmentEscaper`（`:74,325-326`） | SiNan 需同时容忍转义/未转义 namespace |
| 11 | Content-Type 校验 | **200 必须 JSON**，否则抛异常（`HttpUtil.cs:27-31,42-48`） | 不校验（`DefaultHttpClient.java:152-158`） | ⚠️ SiNan 所有 200 响应必须 `application/json` |
| 12 | 缓存文件名/格式 | `{appId}+{cluster}+{namespace}.json`，扁平 JSON（`LocalFileConfigRepository.cs:234-240`；`Properties.cs:15-16,49`） | `{appId}+{cluster}+{namespace}.properties`，`java.util.Properties`（`LocalFileConfigRepository.java:298-303`） | 不兼容；SiNan 若需预置离线缓存要按语言区分 |
| 13 | 缓存目录回退 | 无回退（仅 warn，`LocalFileConfigRepository.cs:218-232`） | 不可写时回退 classpath（`LocalFileConfigRepository.java:88-103`） | — |
| 14 | 变更监听 API | 无原生 API，用 `IConfiguration`（`NET/CHANGELOG.md:41`） | `ConfigChangeListener` + 键/前缀过滤（`AbstractConfig.java:91-120`） | — |
| 15 | 监听线程 | SDK 后台线程同步 `OnReload()`（`ApolloConfigurationProvider.cs:38-45`） | 独立 cached thread pool 异步（`AbstractConfig.java:489-509`） | — |
| 16 | 服务发现空列表 | `await` 更新后仍空才抛异常（`ConfigServiceLocator.cs:50-59`） | 立即 quick fail 抛异常（`:200-210`） | SiNan 需保证 `/services/config` 快速返回非空 |
| 17 | 服务实例选择 | 随机（`RemoteConfigRepository.cs:122`；`RemoteConfigLongPollService.cs:83`） | SPI `ConfigServiceLoadBalancerClient`（`:93-94,356-359`） | — |
| 18 | 限流 | 无 | discovery/loadConfig/longPoll QPS 限流（`ConfigUtil.java:47-59`） | — |
| 19 | `messages.details` 顺序 | `Dictionary` 插入序（`ApolloNotificationMessages.cs:5`） | `TreeMap` 有序（`ApolloNotificationMessages.java:30-32`） | SiNan 生成 `details` 时建议按 key 排序，便于比对 |
| 20 | label 上报 | 仅 `/configs`（`RemoteConfigRepository.cs:276-277`） | 仅 `/configs`（`RemoteConfigRepository.java:342-345`） | 一致 |
| 21 | `ip` 上报 | 三个接口都发 | 三个接口都发 | 一致 |
| 22 | 启动阻塞 | `StartupTimeout` 30s（`LocalFileConfigRepository.cs:116-132`） | `initialize()` 同步 `sync()`，失败抛异常（`AbstractConfigRepository.java:78-81`） | SiNan 需快速响应首次 `/configs` |

---

# 4. SiNan 兼容层实现要求（结论）

## 4.1 最小接口集

SiNan 必须实现以下 3 个 HTTP 接口。**全部为 `GET`，全部在 200 时返回 `Content-Type: application/json`（可带 `charset`），全部 JSON 键名为小驼峰。**

### 接口 1：Meta Server 服务发现

| 项 | 要求 |
| --- | --- |
| Path | `/services/config` |
| Method | `GET`（.NET 用 GET；Apollo 服务端不限方法，`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/metaservice/controller/ServiceController.java:47`） |
| Query | `appId`（必填，.NET 总会发）、`ip`（可选） |
| 200 Body | JSON 数组：`[{"appName":"apollo-configservice","instanceId":"http://host:port/","homepageUrl":"http://host:port/"}]` |
| 语义 | `homepageUrl` **必须**是绝对 URI，客户端会 `TrimEnd('/')` 后拼路径（`NET/src/Apollo/Internals/ConfigServiceLocator.cs:128`；`NET/src/Apollo/Internals/RemoteConfigRepository.cs:263`；`NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:193`） |
| 空数组 | 客户端视为失败并继续重试（`ConfigServiceLocator.cs:102`），最终抛异常 → 应用启动失败 |
| 鉴权 | 官方服务端**不**对 `/services/*` 做客户端鉴权（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/ConfigServiceAutoConfiguration.java:98-103`）。.NET 仍会带 `Authorization`/`Timestamp`（若配了 `Secret`），SiNan 可忽略或可选校验 |
| SDK 依据 | `NET/src/Apollo/Internals/ConfigServiceLocator.cs:118-146`；`NET/test/Apollo.Tests/ConfigServiceLocatorTest.cs:80-115`（断言 `appName == "apollo-configservice"`、`homepageUrl` 可解析为绝对 URI） |

### 接口 2：配置拉取

| 项 | 要求 |
| --- | --- |
| Path | `/configs/{appId}/{cluster}/{namespace}` |
| Method | `GET` |
| Path 参数 | `namespace` 可能是 `application`、`application.properties`、`foo.json`、`foo.xml`、`foo.yml`…；`.properties` 后缀需剥离，其余后缀是 namespace 名的一部分（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/NamespaceUtil.java:35-42`） |
| Query | `releaseKey`（可选，缺省视为 `-1`）、`dataCenter`（可选）、`label`（可选）、`ip`（可选）、`messages`（可选，`{"details":{"appId+cluster+namespace":id}}`） |
| 200 Body | `{"appId":"...","cluster":"...","namespaceName":"...","releaseKey":"...","configurations":{"k":"v"}}`（全量；`configSyncType` 与 `configurationChanges` 可省略） |
| 304 | `releaseKey` 与客户端一致时返回 `304`，**无 body** |
| 404 | 该 namespace 无已发布配置（客户端视为空配置） |
| 其它 | 4xx/5xx 会被客户端当作致命错误并重试其它实例 |
| 约束 | ① `configurations` 的**值必须是 JSON string**；② 同一 namespace 内**不得有仅大小写不同的键**；③ `releaseKey` 可能含 `+`（多 Release 合并，`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/ConfigController.java:150-151`），需原样回传比对；④ `releaseKey` 必须稳定且能唯一标识配置版本 |
| SDK 依据 | `NET/src/Apollo/Internals/RemoteConfigRepository.cs:252-291`（URL）、`:107-198`（错误处理）、`:200-250`（校验）；`NET/src/Apollo/Core/Dto/ApolloConfig.cs:3-18` |

### 接口 3：长轮询通知

| 项 | 要求 |
| --- | --- |
| Path | `/notifications/v2` |
| Method | `GET`（服务端也是 `@GetMapping`，`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java:101`） |
| Query | `appId`（必填）、`cluster`（必填）、`notifications`（必填，URL-encoded JSON 数组）、`dataCenter`（可选）、`ip`（可选，服务端当前忽略） |
| `notifications` 解析 | `[{"namespaceName":"...","notificationId":-1}]`；空数组或全部 `namespaceName` 为空 → `400`（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java:107-124`） |
| 挂起 | 有变更立即 `200`；无变更**挂起**至超时后返回 `304`（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/wrapper/DeferredResultWrapper.java:36-45`） |
| 200 Body | `[{"namespaceName":"...","notificationId":123,"messages":{"details":{"appId+cluster+namespace":123}}}]` |
| **硬性要求** | 每个 notification **必须**带 `messages.details` 且**至少 1 项**，否则 .NET 客户端整批丢弃通知（`NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:150`） |
| `namespaceName` | 必须是**客户端注册时使用的名字**（含大小写、含 `.properties` 变体处理），否则 .NET 找不到对应仓库（`:142-148`） |
| 304 | 无 body；客户端进入 100~1000ms 退避后重连（`:105-106`） |
| SDK 依据 | `NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:191-221`（URL）、`:68-129`（循环）、`:131-189`（通知处理） |

### 可选接口（非 SDK 必需，但官方服务端存在）

- `/notifications`（v1，`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationController.java`）—— 两个官方客户端都不用。
- `/configfiles/{appId}/{cluster}/{namespace}`、`/configfiles/json/...`、`/configfiles/raw/...` —— 两个官方客户端都不用。

## 4.2 必须保证的行为语义

### 4.2.1 长轮询

| 语义 | 要求 | 依据 |
| --- | --- | --- |
| 挂起时长 | **60 秒**（官方默认 `long.polling.timeout = 60`，clamp `[1,90]`）。必须 **< 90s**（Java 客户端读超时）且 **< 600s**（.NET 客户端硬编码超时） | `SRV/apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/config/BizConfig.java:60,105-111`；`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/RemoteConfigLongPollService.java:74-75`；`NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:90-92` |
| 304 何时返回 | 挂起超时且期间无变更 → `304`，**无 body** | `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/wrapper/DeferredResultWrapper.java:36-45` |
| 200 何时返回 | 存在 `latestNotificationId > clientNotificationId` 的 namespace → 立即 `200`，只返回**发生变更的** namespace | `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java:188-193,236-254` |
| notificationId 比对规则 | 服务端取该 namespace 全部 watch key（`appId+cluster`、`appId+dataCenter`、`appId+default`，公共 namespace 用公共 appId）最新 `ReleaseMessage.id` 的**最大值** `latestId`；仅当 `latestId > clientSideId` 才推送 | `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java:236-254`；`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/WatchKeysUtil.java:102-123`；`SRV/apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/utils/ReleaseMessageKeyGenerator.java:37-39` |
| 初始 notificationId | 客户端首轮发 `-1`；服务端「无 Release」时 `latestId = -1`，`-1 > -1` 为假 → 不推送（挂起至超时） | `NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:19,216-221`；`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java:238-247` |
| notificationId 单调性 | 必须**全局单调递增**（客户端 `mergeFrom` 只接受更大的值）；不能复用已用过的 id | `NET/src/Apollo/Core/Dto/ApolloNotificationMessages.cs:7-14`；`JAVA/apollo-core/src/main/java/com/ctrip/framework/apollo/core/dto/ApolloNotificationMessages.java:62-74` |
| `messages.details` 的 key | 必须是 `configAppId+cluster+namespace`（公共 namespace 用公共 appId，namespace 用服务端规范化后的名字），大小写需与客户端缓存失效判断一致 | `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/service/config/ConfigServiceWithCache.java:113,125-126`；`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java:249-251` |
| namespace 名还原 | 若客户端用了与服务端不同的大小写，响应中必须还原成**客户端原始名** | `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/wrapper/DeferredResultWrapper.java:47-54,83-107`；`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/NotificationControllerV2.java:198-224` |
| `.properties` 变体 | 客户端会为 `application` 同时注册 `application.properties`；服务端剥离 `.properties` 后按 `application` 处理，客户端自行映射 | `NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:146-148,177-179`；`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/NamespaceUtil.java:35-42` |
| 重连节奏 | .NET 稳态约 **1 req/s**（304 后 100→1000ms 退避）；SiNan 必须能承受 | `NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:21,105-106`；`NET/src/Apollo/Core/Schedule/ExponentialSchedulePolicy.cs:7-9` |

### 4.2.2 配置拉取

| 语义 | 要求 | 依据 |
| --- | --- | --- |
| `releaseKey` 的作用 | ① 客户端缓存命中判据：服务端合并后的 releaseKey 与客户端一致 → `304`；② 增量同步的基线（SiNan 若不做增量可忽略）；③ 客户端原样回传，可能含 `+` | `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/ConfigController.java:150-159,167-199`；`NET/src/Apollo/Internals/RemoteConfigRepository.cs:270-271` |
| `releaseKey` 稳定性 | 同一配置版本必须返回**完全相同**的 releaseKey，否则客户端每次都全量拉取 | `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/ConfigController.java:153` |
| 304 语义 | `304` 表示「客户端已是最新」；.NET 客户端在**无缓存**时收到 304 会抛异常 → SiNan 对首次请求（无 `releaseKey`）**绝不能**返回 304 | `NET/src/Apollo/Internals/RemoteConfigRepository.cs:140-144` |
| 404 语义 | 「该 appId+cluster+namespace 无已发布配置」。.NET 视为空配置（不抛异常）；Java 视为异常 | `NET/src/Apollo/Internals/RemoteConfigRepository.cs:170-177,193-194`；`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/RemoteConfigRepository.java:285-300` |
| 集群回退顺序 | 指定 `cluster` → `dataCenter` → `default`；公共 namespace 额外合并公共 Release（自身优先） | `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/service/config/AbstractConfigService.java:39-65`；`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/ConfigController.java:129-136,258-264` |
| 灰度 | `ip` 与 `label` 参与灰度规则匹配：`(appId && ip) \|\| (appId && label)`，`*` 通配 | `SRV/apollo-common/src/main/java/com/ctrip/framework/apollo/common/dto/GrayReleaseRuleItemDTO.java:64-79`；`SRV/apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/grayReleaseRule/GrayReleaseRulesHolder.java:137-155` |
| `messages` 参数 | 用于让服务端缓存失效（`clientMessages.get(key) > cacheEntry.notificationId`）；SiNan 若有缓存层应实现同等失效逻辑 | `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/service/config/ConfigServiceWithCache.java:124-130` |
| 增量同步 | **建议不实现**（只返回全量）。若实现，必须保证：非法响应被客户端拒绝后，客户端会**去掉 `releaseKey` 再请求一次全量**，SiNan 必须能正确响应无 `releaseKey` 的请求 | `NET/src/Apollo/Internals/RemoteConfigRepository.cs:147-159,200-238` |

### 4.2.3 响应格式与传输

| 语义 | 要求 | 依据 |
| --- | --- | --- |
| Content-Type | 所有 `200` 响应必须 `application/json`（可带 `;charset=UTF-8`）。判定是取 `MediaType` 按 `/` 切分的最后一段大小写不敏感等于 `json` | `NET/src/Apollo/Util/Http/HttpUtil.cs:27-31,42-48` |
| JSON 键名 | **必须小驼峰**（`PropertyNamingPolicy = CamelCase` 且未开 `PropertyNameCaseInsensitive`）：`appName`/`homepageUrl`/`instanceId`、`appId`/`cluster`/`namespaceName`/`releaseKey`/`configurations`/`configSyncType`/`configurationChanges`（`key`/`newValue`/`configurationChangeType`）、`namespaceName`/`notificationId`/`messages`/`details` | `NET/src/Apollo/Util/Http/JsonUtil.cs:7-11`；各 DTO 定义 |
| 值类型 | `configurations` 的值必须是 string；`notificationId` 必须是 JSON number（long）；`details` 的值必须是 number | `NET/src/Apollo/Core/Dto/ApolloConfig.cs:13`；`NET/src/Apollo/Core/Dto/ApolloConfigNotification.cs:7`；`NET/src/Apollo/Core/Dto/ApolloNotificationMessages.cs:5` |
| 编码 | UTF-8；query 参数由客户端 `HttpUtility` / `WebUtility` 编码（空格 → `+`），SiNan 需按标准 query 解码 | `NET/src/Apollo/Internals/RemoteConfigRepository.cs:268,288`；`NET/src/Apollo/Util/QueryUtils.cs:12` |
| 缓存文件格式 | **不需要兼容**（缓存由客户端自行读写，SiNan 不参与）。若需预置离线缓存：.NET 为 `{appId}+{cluster}+{namespace}.json`（扁平 JSON），Java 为 `.properties` | `NET/src/Apollo/Internals/LocalFileConfigRepository.cs:234-240`；`JAVA/apollo-client/src/main/java/com/ctrip/framework/apollo/internals/LocalFileConfigRepository.java:298-303` |

### 4.2.4 鉴权（若 SiNan 启用访问密钥）

| 语义 | 要求 | 依据 |
| --- | --- | --- |
| 头 | `Authorization: Apollo {appId}:{base64(HMAC-SHA1(timestamp + "\n" + pathWithQuery, secret))}`、`Timestamp: {unixMillis}` | `NET/src/Apollo/Util/Http/Signature.cs:8-29` |
| 签名原文 | `pathWithQuery` = **客户端最终 Uri 的转义后 path + query**；服务端用 `getRequestURI() + "?" + getQueryString()`（原始串）重建 | `NET/src/Apollo/Util/Http/Signature.cs:15`；`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/filter/ClientAuthenticationFilter.java:116-117`；`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/AccessKeyUtil.java:74-81` |
| 时间容差 | 默认 60s；超出 → `401 RequestTimeTooSkewed` | `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/filter/ClientAuthenticationFilter.java:102-113,138-149`；`SRV/apollo-biz/src/main/java/com/ctrip/framework/apollo/biz/config/BizConfig.java:55` |
| 失败码 | 签名不匹配 → `401 Unauthorized`；appId 缺失/非法 → `400 InvalidAppId` | `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/filter/ClientAuthenticationFilter.java:67-71,125-127` |
| 覆盖范围 | 官方仅覆盖 `/configs/*`、`/configfiles/*`、`/notifications*`，**不含 `/services/config`** | `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/ConfigServiceAutoConfiguration.java:98-103` |
| **SiNan 注意事项** | **绝不能**在验签前对 query 做重排、重新编码或规范化；否则签名必然失败 | 客户端签名与实际请求行同源（`NET/src/Apollo/Util/Http/HttpUtil.cs:20-23`） |

## 4.3 兼容性风险与实测验证清单

### 4.3.1 风险（按严重度）

| # | 风险 | 严重度 | 说明 |
| --- | --- | --- | --- |
| R1 | **长轮询 200 响应缺 `messages.details`** | 🔴 致命 | .NET 客户端 `Notify` 直接 `return`，整批通知被丢弃，配置更新最长延迟 5 分钟且**无任何错误日志**（`NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:150`） |
| R2 | **200 响应 Content-Type 非 JSON** | 🔴 致命 | `HttpUtil` 抛 `ApolloConfigException`；配置拉取会重试并最终失败，长轮询会进入 1~120s 退避（`NET/src/Apollo/Util/Http/HttpUtil.cs:27-31`） |
| R3 | **JSON 键名非小驼峰** | 🔴 致命 | `PropertyNameCaseInsensitive` 未开启，`homepageUrl` 等绑定失败 → 服务发现结果为空 / 配置为空（`NET/src/Apollo/Util/Http/JsonUtil.cs:7-11`） |
| R4 | **首次请求（无 `releaseKey`）返回 304** | 🔴 致命 | .NET 抛 `ApolloConfigException("Config server returned 304 without a cached configuration")`（`NET/src/Apollo/Internals/RemoteConfigRepository.cs:143`） |
| R5 | **签名验签时重排/重编码 query** | 🔴 致命（启用密钥时） | 客户端签名基于自身最终 Uri；服务端必须用原始 query 串 |
| R6 | **`configurations` 含仅大小写不同的键** | 🟠 高 | `ValidateConfigurations` 抛异常 → 客户端回退全量 → 仍失败 → 配置拉取彻底失败（`NET/src/Apollo/Internals/RemoteConfigRepository.cs:240-250`） |
| R7 | **`releaseKey` 不稳定 / 含未转义 `+`** | 🟠 高 | 每次都全量拉取（浪费）；`+` 在 query 中可能被误解为空格 |
| R8 | **namespace 名大小写/后缀处理不一致** | 🟠 高 | 长轮询通知找不到对应仓库 → 收不到变更（`NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:142-148`） |
| R9 | **长轮询挂起 > 600s 或 > 90s** | 🟠 高 | .NET 10 分钟硬超时、Java 90s 读超时；超时后进入指数退避（1→120s），配置更新显著延迟 |
| R10 | **404 语义误用**（如对未初始化 appId 返回 404） | 🟠 高 | .NET 会把已有配置清空并触发变更事件（`NET/src/Apollo/Internals/RemoteConfigRepository.cs:89-99`） |
| R11 | **`notificationId` 回退/复用** | 🟡 中 | 客户端 `mergeFrom` 只接受更大值；id 回退会导致永久收不到通知 |
| R12 | **404/500 响应慢** | 🟡 中 | .NET 首次加载阻塞启动（最长 `StartupTimeout` 30s）；且每次失败后无条件 `Task.Delay(1000)`（`NET/src/Apollo/Internals/RemoteConfigRepository.cs:190`） |
| R13 | **`/services/config` 返回空数组或过慢** | 🟡 中 | 客户端最多重试 `max(urlCount, 3)` 次；全部失败抛异常 → 应用启动失败（`NET/src/Apollo/Internals/ConfigServiceLocator.cs:91-116`） |
| R14 | **长轮询连接数与 1 req/s 重连风暴** | 🟡 中 | .NET 无 QPS 限流；单实例 1 个长连接 + 约 1 req/s（`NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:74-128`） |
| R15 | **.NET 11 + `Apollo.Configuration` 回落 `net8.0` 资产** | 🟡 中 | 需实测 `Microsoft.Extensions.*` 8.0.0 与 .NET 11 的兼容性（`NET/src/Apollo.Configuration/Apollo.Configuration.csproj:14,26-28`） |
| R16 | **`Microsoft.Extensions.Primitives` / `System.Net.Http.Json` 11.0 包可用性** | 🟡 中 | 版本由 `$(_TargetFrameworkVersionWithoutV)` 推导为 `11.0`，需确认 NuGet 上存在（`NET/src/Apollo/Apollo.csproj:46-49`） |
| R17 | **增量同步实现不当** | 🟡 中 | 非法增量响应会触发「去掉 releaseKey 重拉全量」，若全量也不正确则彻底失败（`NET/src/Apollo/Internals/RemoteConfigRepository.cs:147-159`） |
| R18 | **公共 namespace 合并顺序错误** | 🟡 中 | 自身 Release 应覆盖公共 Release（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/ConfigController.java:258-264`） |
| R19 | **灰度规则匹配与 `ip`/`label` 传递** | 🟢 低 | `ip` 缺失时服务端回退 `X-Forwarded-For` / `remoteAddr`（`SRV/apollo-common/src/main/java/com/ctrip/framework/apollo/common/utils/WebUtils.java:34-40`） |
| R20 | **`dataCenter` 未参与 watch key** | 🟢 低 | 服务端会为 `dataCenter` 额外生成 watch key（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/util/WatchKeysUtil.java:115-117`） |

### 4.3.2 需用真实 SDK 实测验证的 checklist

**A. 基础连通性**
- [ ] A1 用 `Com.Ctrip.Framework.Apollo` 3.0.0（`net11.0` 资产）+ `Com.Ctrip.Framework.Apollo.Configuration` 3.0.0 构建一个最小 .NET 11 控制台程序，验证 NuGet 还原成功（`Microsoft.Extensions.Primitives 11.0`、`System.Net.Http.Json 11.0`、`Microsoft.Extensions.Configuration 8.0.0` 组合无冲突）。
- [ ] A2 同一程序分别用 `ConfigServer`（跳过 meta）与 `MetaServer`（走 `/services/config`）两种方式接入 SiNan，验证均能启动。
- [ ] A3 验证 `ApolloOptions` 从 `appsettings.json`、环境变量、命令行三种来源绑定 `AppId`/`MetaServer`/`Secret`/`Label`/`Namespaces` 的行为。

**B. Meta Server**
- [ ] B1 `GET /services/config?appId=X&ip=Y` 返回 1 个实例，验证客户端能解析并使用 `homepageUrl`。
- [ ] B2 返回多个实例，验证客户端随机打乱 + 长轮询 304 后 50% 概率换实例（`NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:109-110`）。
- [ ] B3 返回**空数组**，验证客户端重试 3 次后抛 `No available config service`。
- [ ] B4 返回**非 JSON Content-Type**（如 `text/plain`），验证客户端抛 `Response content type is not json`。
- [ ] B5 返回 `HomepageUrl`（大驼峰），验证绑定失败（预期：应使用小驼峰）。
- [ ] B6 `MetaServer` 配置多个地址（`,` / `;` 分隔）时，验证失败切换。

**C. 配置拉取**
- [ ] C1 首次 `GET /configs/{appId}/{cluster}/{namespace}`（无 `releaseKey`）返回 200 全量，验证 `releaseKey` / `configurations` 被正确解析。
- [ ] C2 第二次带 `releaseKey` 请求，SiNan 返回 `304`（无 body），验证客户端不触发变更事件。
- [ ] C3 首次请求**故意**返回 304，验证客户端抛 `Config server returned 304 without a cached configuration`。
- [ ] C4 namespace 不存在 → 返回 `404`，验证 .NET 客户端拿到空配置且**不抛异常**、缓存文件被写成 `{}`。
- [ ] C5 曾有配置后改返回 `404`，验证 .NET 触发变更事件且配置被清空。
- [ ] C6 返回 `500`，验证客户端重试其它实例并最终抛 `Load Apollo Config failed`。
- [ ] C7 返回 `configurations` 含 `a` 与 `A`，验证客户端抛 `Config response contains conflicting keys`。
- [ ] C8 返回 `configurations` 的值为 number（非 string），验证客户端解析失败行为。
- [ ] C9 验证 query 参数 `releaseKey` / `dataCenter` / `label` / `ip` / `messages` 全部能被 SiNan 正确接收（含 `releaseKey` 含 `+` 的场景）。
- [ ] C10 验证 `label` 灰度：同一 namespace 不同 `label` 返回不同配置（对照 `NET/test/Apollo.Tests/LabelSyncTest.cs:74-125`）。
- [ ] C11 验证 `ip` 灰度：`ip` query 命中规则时返回灰度 Release。
- [ ] C12 验证公共 namespace 合并：自身 Release 覆盖公共 Release。
- [ ] C13 验证集群回退：指定 cluster 无配置 → dataCenter → `default`。

**D. 长轮询（最高优先级）**
- [ ] D1 `GET /notifications/v2?appId=..&cluster=..&notifications=[...]` 挂起 60s 后返回 `304`（无 body），验证客户端在 100~1000ms 退避后重连（用抓包统计请求频率）。
- [ ] D2 有变更时立即返回 `200` + `[{namespaceName, notificationId, messages:{details:{...}}}]`，验证客户端**立即**重新拉取配置并触发 `IConfiguration` 变更。
- [ ] D3 **回归 R1**：返回 `200` 但**故意省略 `messages`**，验证 .NET 客户端**不会**重新拉取（预期复现「5 分钟延迟」缺陷），确认 SiNan 必须带 `messages`。
- [ ] D4 返回 `200` 但 `messages.details` 为**空对象**，验证同上。
- [ ] D5 一次返回多个 namespace 的通知，验证**全部**仓库都被同步（若第一个缺 `messages`，预期后续全被丢弃）。
- [ ] D6 `notifications` 参数为空数组或非法 JSON → 返回 `400`，验证客户端进入 1→120s 指数退避。
- [ ] D7 验证 `notificationId` 语义：客户端发 `-1`、服务端返回 `N`，下一轮客户端发 `N`，服务端不再推送（挂起至 304）。
- [ ] D8 验证 `notificationId` 必须单调递增：返回比客户端更小的 id 时，客户端不会更新（`mergeFrom` 语义）。
- [ ] D9 验证 namespace 名大小写：客户端注册 `FX.apollo`，服务端规范化成 `fx.apollo`，响应必须还原成 `FX.apollo`（对照 `SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/wrapper/DeferredResultWrapper.java:83-107`）。
- [ ] D10 验证 `.properties` 变体：客户端注册 `application.properties`，服务端返回 `application` 时客户端能正确映射（`NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:146-148`）。
- [ ] D11 验证 SiNan 挂起时长上限：分别用 60s / 89s / 91s / 601s 挂起测试，确认 .NET（600s）与 Java（90s）客户端均不超时。
- [ ] D12 验证长轮询响应 `Content-Type` 为 `application/json;charset=UTF-8` 时客户端正常（非 `application/json` 时应失败）。
- [ ] D13 压测：N 个客户端 × 1 req/s 重连，验证 SiNan 连接/线程资源可承受。

**E. 鉴权**
- [ ] E1 开启密钥后，无 `Authorization` 头 → 客户端收到 `401` 并重试/失败（对照 `NET/test/Apollo.Tests/AccessKeyCompatibilityTest.cs:24-38`）。
- [ ] E2 正确 `Secret` → `200`；错误 `Secret` → `401`。
- [ ] E3 `Timestamp` 偏移 > 60s → `401 RequestTimeTooSkewed`。
- [ ] E4 验证签名覆盖**原始 query 串**：用带特殊字符的 `label`（如 `canary &/+`）、`messages` JSON、含 `+` 的 `releaseKey` 做端到端验签。
- [ ] E5 验证 `/services/config` 是否需要鉴权（官方不需要），并确认客户端仍会带签名头时 SiNan 的处理。
- [ ] E6 验证 SiNan 前置反向代理是否会改写 query（会破坏签名）。

**F. 本地缓存与启动**
- [ ] F1 验证缓存文件路径 `{LocalCacheDir}/config-cache/{appId}+{cluster}+{namespace}.json` 与内容格式（扁平 JSON）。
- [ ] F2 SiNan 不可达 + 有缓存 → 应用正常启动并使用缓存值。
- [ ] F3 SiNan 不可达 + 无缓存 → 启动阻塞 `StartupTimeout`（默认 30s）后继续（对照 `NET/test/Apollo.Tests/RepositoryChangeListenerTest.cs:39-58`）。
- [ ] F4 验证缓存文件存在但为空 `{}` 时**不**等待（对照 `NET/test/Apollo.Tests/RepositoryChangeListenerTest.cs:60-75`）。
- [ ] F5 验证 `Env.Local` 模式完全不访问 SiNan。
- [ ] F6 验证缓存文件被写坏（非法 JSON）时客户端仅 warn 并继续。

**G. 变更通知与线程**
- [ ] G1 用 `ChangeToken.OnChange` / `IOptionsMonitor.OnChange` 验证变更回调被触发，且回调线程为 SDK 后台线程。
- [ ] G2 验证多个 namespace 同时变更时各自独立触发。
- [ ] G3 验证 `sectionKey` 前缀（`AddNamespace(ns, sectionKey)`）行为。
- [ ] G4 验证监听器在回调中注销自身不抛异常（对照 `NET/test/Apollo.Tests/RepositoryChangeListenerTest.cs:24-36`）。

**H. 增量同步（可选）**
- [ ] H1 SiNan 只返回全量（无 `configSyncType`）时，客户端行为正常（**推荐默认**）。
- [ ] H2 若实现增量：验证非法 `configurationChangeType` → 客户端去掉 `releaseKey` 重拉全量（对照 `NET/test/Apollo.Tests/IncrementalSyncTest.cs:202-263`）。
- [ ] H3 验证增量响应 `configurations` 为 null、`configSyncType=IncrementalSync`、`configurationChanges` 非空时的合并正确性。

---

# 5. 未解决问题 / 待验证项

1. **`.NET` 下 `IApolloOptions.Label` 默认接口成员的实际行为**：`ApolloOptions` 显式声明了 `Label`，按 C# 隐式实现规则应覆盖 DIM（**推断**）。需实测确认：① `ApolloOptions` 路径下 label 确实被发送；② 自定义 `IApolloOptions` 实现不声明 `Label` 时确实不发 label。
2. **`Microsoft.Extensions.Primitives 11.0` / `System.Net.Http.Json 11.0` 是否已在 NuGet 发布**：版本由 `$(_TargetFrameworkVersionWithoutV)` 推导（`NET/src/Apollo/Apollo.csproj:46-49`），未联网验证。
3. **.NET 11 项目引用 `Com.Ctrip.Framework.Apollo.Configuration`（仅 `net471;net8.0`）的兼容性**：需实测 NuGet 资产回落与 `Microsoft.Extensions.*` 8.0.0 依赖解析。
4. **`LocalFileConfigRepository.OnRepositoryChange` 未校验 namespace**：潜在串扰，触发条件未验证（`NET/src/Apollo/Internals/LocalFileConfigRepository.cs:136-143`）。
5. **`HttpClient` 每请求新建且不 Dispose 的实际资源影响**：未实测（`NET/src/Apollo/Util/Http/HttpUtil.cs:14-23`）。
6. **`Uri`/`UriBuilder` 对 path 段与 query 的规范化细节**：.NET 未显式转义 path 段（`NET/src/Apollo/Internals/RemoteConfigRepository.cs:262-263`），`Uri` 是否会对 namespace 中的特殊字符（如 `?`、`#`、`%`、空格）做二次转义或截断，需实测。这直接影响签名与路由匹配。
7. **`HttpUtility.ParseQueryString().ToString()` 的具体编码规则**（空格 → `+`、非 ASCII → UTF-8 百分号）需与 SiNan 的 query 解码实现逐字节对齐验证。
8. **服务端 v3.1.0 的 `/services/config` 在 `apollo.service.discovery.enabled=false`（默认）时的实际返回内容**：源码显示存在 `DefaultDiscoveryService` / `KubernetesDiscoveryService` / `SpringCloudInnerDiscoveryService`（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/metaservice/service/`），本次未逐一阅读，**未验证**默认 profile 下返回的实例列表来源。
9. **apollo.net 官方集成测试使用的服务端是 `nobodyiam/apollo-quick-start:3.0.0`**（`NET/demo/Apollo.TestServer/ApolloTestServer.cs:44`），而本次交叉验证用的是 `v3.1.0` 源码。两者在 `/services/config`、`/notifications/v2`、`/configs` 上是否完全一致，需实测对齐。
10. **`releaseKey` 的具体生成规则**：服务端 `Release.releaseKey` 的生成逻辑（`ReleaseService`）本次未阅读，SiNan 需自行设计稳定的 releaseKey 生成方案。
11. **`InstanceConfigAuditUtil` 审计副作用**：服务端在 `ip` 非空时会对每个 Release 做实例配置审计（`SRV/apollo-configservice/src/main/java/com/ctrip/framework/apollo/configservice/controller/ConfigController.java:274-284`），SiNan 是否需要等价行为未确认（对 SDK 行为无影响）。
12. **apollo-java HEAD 无 tag**：`2.6.0-SNAPSHOT` 与已发布 `2.6.0` 的差异未核对（`JAVA/CHANGES.md:5` 标题为 2.6.0，但 `JAVA/pom.xml:63` 为 SNAPSHOT）。
13. **`.NET` 长轮询 `_notifications` 使用 `TryAdd`**：同一 namespace 重复 `Submit` 不会重置 id（`NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:37`）。当前 `ConfigRepositoryFactory` 按 namespace 缓存仓库不会重复 Submit，但若 SiNan 侧有重连/重置需求需注意（未验证实际触发场景）。
14. **`RemoteConfigLongPollService` 单实例跨 namespace 共享**：`notifications` 参数会包含该 app 下**所有**已注册 namespace（`NET/src/Apollo/Internals/RemoteConfigLongPollService.cs:202,216-221`），SiNan 需按「一次请求含多 namespace」设计。

