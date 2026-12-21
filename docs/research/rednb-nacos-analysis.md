# RedNb.Nacos SDK 源码级调研（v2.3.0 / Nacos 3.2.4 基线）

| 项 | 值 |
| --- | --- |
| 调研对象 | RedNb.Nacos（github.com/yinghongzhen/RedNb.Nacos） |
| 本地源码 | `D:\Code\SiNan\.research\rednb-nacos`（只读） |
| tag / commit | v2.3.0 / `124c2a24bfe98de09fc3cb00a857b682ef491f94` |
| 调研方式 | 纯静态源码阅读，**未做任何运行时实测**（实测由主 agent 负责） |
| 结论定位 | 该 SDK 只作为 SiNan 的**测试客户端 / 兼容性验证工具**；SiNan 服务端需独立实现 Nacos 3.x 协议 |
| 引用约定 | 所有结论给出 `仓库相对路径:行号`；无法从源码确认的一律标注「未验证/推断」 |

---

## 0. 结论速览

1. **协议分工**：Config 与 Naming 的运行时能力走 **gRPC**；AI Registry 的元数据管理走 **HTTP**（MCP/A2A 走 console 端口 8080，Prompt/Skill/AgentSpec 走 API 端口 8848）；命名空间管理走 **HTTP v3 Admin**；原生锁走 **gRPC**。
2. **gRPC 形态与 Java SDK 不同的关键点**：所有客户端→服务端的业务请求（含 ServerCheck、Config CRUD、Naming CRUD、HealthCheck）都走 **unary 方法 `/Request/request`（无 proto package）**；双向流 `/BiRequestStream/requestBiStream` **只承载** `ConnectionSetupRequest` 与客户端的推送 ACK。业务请求走双向流会被 3.2.4 服务端丢弃（`NacosGrpcClient.cs:32-47`、`Protos/nacos_grpc.proto:39-57`）。
3. **payload 编码**：`Payload.body` 是 `google.protobuf.Any`，但**只填 `value`（UTF-8 JSON 字节），不填 `type_url`**；服务端必须按 `Payload.metadata.type` 字符串分派，而不是按 Any 的 type_url（`NacosGrpcClient.cs:712-728`）。
4. **鉴权**：gRPC 把 JWT 放在 **payload 内的 `metadata.headers["accessToken"]`**（不是 gRPC call metadata）；HTTP 放在 **`accessToken` 请求头**；登录固定 `POST {base}/v3/auth/user/login`（`NacosGrpcClient.cs:730-738`、`NacosHttpClientBase.cs:437-444`、`SecurityProxy.cs:118-164`）。
5. **连接就绪信号**：客户端在 `ConnectionSetupRequest` 里带**非 null 但为空**的 `abilityTable`，并**必须**收到服务端推送的 `SetupAckRequest` 才认为连接已注册，超时 3s 视为失败（`NacosGrpcClient.cs:437-461`、`ConfigRpcModels.cs:412-420`）。
6. **版本假设**：代码里**没有任何 Nacos 版本探测或 2.x/3.x 分支**；全部路径硬编码 `/v3/**`，异常信息硬编码 "Nacos 3.2.4"。3.3.1 的行为变化会直接命中。
7. **最重要的 5 个风险**见 §5.1；**实测 checklist** 见 §5.3。

---

## 1. 仓库与包

### 1.1 仓库快照

| 项 | 值 | 依据 |
| --- | --- | --- |
| 包版本 | `2.3.0`（仅对非测试项目生效） | `Directory.Build.targets:2-11` |
| License | Apache-2.0 | `Directory.Build.targets:5` |
| 语言/编译 | `LangVersion=latest`、`Nullable=enable`、`ImplicitUsings=enable`、`Deterministic=true` | `Directory.Build.props:3-6` |
| SDK 锁定 | `10.0.100` + `rollForward: latestFeature` | `global.json:3-4` |
| 依赖管理 | 中央包版本管理（CPM）开启 | `Directory.Packages.props:2` |
| 验收基线 | Nacos **3.2.4**，.NET 8 / .NET 10；**明确不支持 Nacos 2.x** | `README.md`、`docs/CAPABILITIES.md:1-3`、`docs/MIGRATION.md:1-3` |
| 部署镜像 | `nacos/nacos-server:v3.2.4` | `deploy/docker-compose/docker-compose.yml:8` |

### 1.2 仓库文档实际内容摘要

| 文档 | 实际内容（摘要） |
| --- | --- |
| `README.md` | 定位为「面向 Nacos 3.2.4 的 .NET 8 / .NET 10 SDK」。Config/服务发现默认 gRPC；AI 与管理操作按服务器实际能力选 HTTP Client / Admin / Console 通道。给出 6 个 NuGet 包分工、`AddNacos` 推荐用法、NativeAOT（2.1.0）说明、能力边界（纯 HTTP 配置监听与 Fuzzy Watch 明确不支持；MCP/Agent Console 操作在 3.2.4 限定 public 空间；旧 Maintainer 只保留迁移错误提示；原生锁无 fencing/可重入）。默认端口：API 8848、客户端 gRPC 9848、控制台 8080。 |
| `docs/CAPABILITIES.md` | 「Nacos 3.2.4 能力与验证矩阵」，明确「2.x 不支持，其他 3.x 版本未经本次矩阵认证」。逐行给出能力 → 推荐通道 → 验证范围；约束小节写明 MCP/A2A Console 限定 public、AI pipeline 可能要求审核（测试仅用 ForcePublish）、原生 mutex 无 fencing token、TLS/反代/多节点集群/极端并发不在认证范围。 |
| `docs/TEST_REPORT.md` | 标题为「2.0.0 改进与集成测试报告」（2026-09-13）。本地 1356 个测试实例全通过、云端 110 通过 2 跳过；环境为 Docker `rednb-nacos-324-test`（Nacos 3.2.4 standalone + 内置库 + **启用鉴权**）与用户提供的云端 3.2.4。第 5 节列出 17 条「实施过程中发现并修复的问题」（含 gRPC 配置旧缓存、HTTP 监听失效、模糊监听字段与 3.2.4 不符、AK/SK 登录分支不存在、旧锁请求类型不符等）。第 8 节明确未认证范围：不兼容 2.x、其他 3.x 小版本未自动认证、TLS/反代/集群/压力未测。 |
| `docs/RELEASE_2.3.0.md` | 2026-10-23，基线 `f400c0c` / 已发布 2.2.0。逐条修复 issue #10–#19（多地址健康检查、订阅恢复、批量注销 redo、Naming 缓存按集群隔离、HTTP 缓存键碰撞、无效 JSON 不覆盖、首次加载失败清理、optional 删除 reload、认证共享超时预算、PEM 私有 CA / mTLS）。发布验收：本地 Nacos 3.2.4 套件 1634 次通过（0 失败 0 跳过），HTTP 套件 .NET 8/10 各 212 次。明确「本轮不认证 ARM64、生产代理、完整 Nacos gRPC 私有 CA 组合部署、生产集群和外部 LLM」。 |
| `CHANGELOG.md` | 2.3.0（**标注「待发布」**）→ 2.2.0（2026-10-17，CI 1534 测试 / 11 检查）→ 2.1.1（xUnit v3 迁移）→ 2.1.0（NativeAOT + 客户端级 JSON Context）→ 2.0.0（Nacos 3.2.4 基线、停止 2.x 兼容）。 |
| `docs/MIGRATION.md` | 1.x→2.0.0 的命名空间/入口映射表；行为变化：普通 `GetConfigAsync` 不再永久返回旧缓存、HTTP 监听/Fuzzy Watch 抛 `NotSupportedException`、默认命名空间统一为 public、AK/SK-only 明确拒绝、旧 Maintainer 停止发旧协议、原生锁改用 `LockOperationRequest`/`NACOS_LOCK` 且 `Reentrant=true` 拒绝。 |
| `docs/NATIVEAOT.md` | SDK 协议模型用源生成 JSON 元数据；用户类型通过 `NacosClientOptions.JsonTypeInfoResolver` 注册；JIT 下保留反射回退，NativeAOT/禁用反射时未注册类型明确报错。给出生产路径 → 元数据来源 → 验证入口对照表。未认证：ARM64、macOS、linux-musl、TLS/代理、多节点集群、外部 LLM。 |
| `docs/HEALTH_TLS.md` | 健康检查模式（ClientConnections / Console / Server / ServerAndConsole，Any/All，ProbeAll，并发与总预算）；TLS/mTLS 选项语义；2.3.0 缓存格式迁移（Naming 磁盘缓存 `nacos/naming/v2/<identity>`、HTTP `snapshot/v2/<hash>`、`failover/v2/<hash>`，**旧缓存不自动迁移**）。 |
| `docs/AI_API_ROUTES.md` | 逐方法路由清单（约 100 个方法）。MCP/A2A 元数据与订阅 = HTTP Console（public）；Prompt/Skill/AgentSpec = HTTP Client/Admin；`RegisterMcpServerEndpointAsync` / `RegisterAgentEndpointAsync` / `Deregister*` = gRPC；`GetMcpToolAsync` / `UpdateMcpToolAsync` / `DeleteMcpToolAsync` / `RefreshMcpToolAsync` = 「不支持独立 tool 操作」。 |
| `docs/SDK_COMPLETENESS_*.md` | 两份都只剩一句「已合并到 CAPABILITIES.md / TEST_REPORT.md」，旧的百分比完成度已废弃。 |
| `docs/IMPROVEMENT_PLAN.md` | 历史审查基线 + 分阶段任务（P0–P7）与实施记录。是判断「哪些能力是刻意不做」的主要依据（例如旧 Maintainer 全部运维端点不重写）。 |
| `docs/archive/superpowers/specs/2026-09-10-nacos-v3-migration-design.md` | **注意：这是实现前的设计稿，与最终代码不一致**。例如设计稿写「Config 全部走双向流」「心跳用 `heartBeat=true` 查询参数」「服务列表用 `/nacos/v3/console/ns/service/list`」，而实际代码分别改成了 unary `Request/request`、表单字段 `beat=true`、`/v3/admin/ns/service/list`。**不要把 archive 下的文档当作协议依据。** |

### 1.3 NuGet 包与 TargetFramework

| NuGet 包 | 用途 | TargetFrameworks | AOT/Trim 标记 | 依据 |
| --- | --- | --- | --- | --- |
| `RedNb.Nacos` | 接口、模型、选项、公共功能 | `net8.0;net10.0` | `IsAotCompatible=true`、`IsTrimmable=true` | `src/RedNb.Nacos/RedNb.Nacos.csproj:10-12` |
| `RedNb.Nacos.Http` | 显式 HTTP 客户端 + v3 管理接口 | `net8.0;net10.0` | 同上 | `src/RedNb.Nacos.Http/RedNb.Nacos.Http.csproj:3-5` |
| `RedNb.Nacos.Grpc` | 配置/服务发现/原生锁/AI 组合客户端 | `net8.0;net10.0` | 同上 | `src/RedNb.Nacos.Grpc/RedNb.Nacos.Grpc.csproj:3-5` |
| `RedNb.Nacos.DependencyInjection` | 推荐 DI 注册入口、命名客户端 | `net8.0;net10.0` | 同上 | `src/RedNb.Nacos.DependencyInjection/RedNb.Nacos.DependencyInjection.csproj:3-5` |
| `RedNb.Nacos.AspNetCore` | IConfiguration 热更新、健康检查、服务注册 | `net8.0;net10.0` | 同上 | `src/RedNb.Nacos.AspNetCore/RedNb.Nacos.AspNetCore.csproj:3-5` |
| `RedNb.Nacos.All` | 纯依赖聚合包（`IncludeBuildOutput=false`，无 lib/ref 程序集） | `net8.0;net10.0` | **未标记** | `src/RedNb.Nacos.All/RedNb.Nacos.All.csproj:3-9` |

**关键结论：全部 6 个包只有 `net8.0` 与 `net10.0`，没有任何 `netstandard2.x` / `net9.0` / `net11.0` 目标。**

### 1.4 依赖与版本

来自 `Directory.Packages.props`（CPM）：

| 依赖 | net8.0 | net10.0 | 使用方 | 依据 |
| --- | --- | --- | --- | --- |
| `Google.Protobuf` | 3.33.3 | 3.33.3 | Grpc | `Directory.Packages.props:10-11`；`RedNb.Nacos.Grpc.csproj:19` |
| `Grpc.Net.Client` | 2.76.0 | 2.76.0 | Grpc | `Directory.Packages.props:12-13`；`RedNb.Nacos.Grpc.csproj:18` |
| `Grpc.Tools` | 2.76.0 | 2.76.0 | Grpc（`PrivateAssets=All`，仅编译期生成 stub） | `Directory.Packages.props:14-15`；`RedNb.Nacos.Grpc.csproj:20` |
| `Microsoft.Extensions.Logging.Abstractions` | 8.0.2 | 10.0.1 | Core | `Directory.Packages.props:29-30`；`RedNb.Nacos.csproj:21,25` |
| `Microsoft.Extensions.Options` | 8.0.2 | 10.0.1 | Core | `Directory.Packages.props:33-34`；`RedNb.Nacos.csproj:22,26` |
| `Microsoft.Extensions.Http` | 8.0.1 | 10.0.1 | Http | `Directory.Packages.props:27-28`；`RedNb.Nacos.Http.csproj:17,20` |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | 8.0.2 | 10.0.1 | DI | `Directory.Packages.props:24-25`；`RedNb.Nacos.DependencyInjection.csproj:19,22` |
| `YamlDotNet` | 16.3.0 | 16.3.0 | Core（仅 `YamlChangeParser`） | `Directory.Packages.props:44-45`；`RedNb.Nacos.csproj:29` |
| `Microsoft.AspNetCore.App` | FrameworkReference | FrameworkReference | AspNetCore | `RedNb.Nacos.AspNetCore.csproj:19` |

**不在 SDK 依赖中的包**（只在 samples/tests）：Aspire.Hosting.AppHost/Testing 13.6.1、MessagePack 2.5.303、Microsoft.Agents.AI 1.21.0、ModelContextProtocol 2.2.0、Swashbuckle、WireMock.Net、xunit.v3.mtp-off 4.0.1、FluentAssertions、Moq、coverlet（`Directory.Packages.props:4-56`）。`README.md` 明确「Aspire 仅用于示例，安装 SDK 无需引入它」。

### 1.5 AOT / trimming 友好度

| 方面 | 结论 | 依据 |
| --- | --- | --- |
| 项目级标记 | 5 个实现包 `IsAotCompatible=true` + `IsTrimmable=true`；`All` 无（纯依赖包） | 各 csproj |
| JSON 序列化 | 全部走 `System.Text.Json` **源生成 metadata**（`GenerationMode = Metadata`，camelCase + `WhenWritingNull` + 大小写不敏感读） | `src/RedNb.Nacos.Grpc/Serialization/NacosGrpcJsonContext.cs:14-67`、`NacosGrpcInternalJsonContext.cs:12-35`、`src/RedNb.Nacos.Http/Serialization/NacosHttpJsonContext.cs`、`NacosHttpAiJsonContext.cs` |
| 反射边界 | 唯一反射回退在 `NacosJsonResolver`，用 `RuntimeFeature.IsDynamicCodeSupported` + `JsonSerializer.IsReflectionEnabledByDefault` 双重门控，并带 `[UnconditionalSuppressMessage("Trimming","IL2026")]` / `IL3050`（仅 NET8_0） | `src/RedNb.Nacos/Serialization/NacosJsonResolver.cs:13-31` |
| SDK 类型保护 | `ContainsSdkType` 阻止用户 resolver 覆盖 SDK 协议类型；未注册类型抛带类型名的 `NotSupportedException` | `NacosJsonResolver.cs:33-53` |
| `object` / `Dictionary<string,object>` | 自定义 AOT-safe converter（读为 `JsonElement`，写支持数值/字符串/日期/Guid/byte[]/嵌套容器），不依赖反射 | `src/RedNb.Nacos/Serialization/JsonObjectConverters.cs:13-45` |
| YAML | 改用 `YamlStream` / `RepresentationModel`（**无反射**），注释明确说明「unlike the DeserializerBuilder path used in 2.0.0」 | `src/RedNb.Nacos/Config/Parser/YamlChangeParser.cs:29-48` |
| native/unsafe | **全仓 `src` 下未发现** `unsafe`、`DllImport`、`LibraryImport`、`Marshal.`、`stackalloc`、`Fixed(` | `rg` 全量扫描无命中 |
| 官方验收 | 2.1.0 报告称 .NET 8/10 × win-x64/linux-x64 原生 SDK + Minimal API 通过；ARM64/macOS/linux-musl/TLS+代理/多节点集群/外部 LLM **未认证** | `docs/NATIVEAOT.md`、`docs/NATIVEAOT_TEST_REPORT.md` |

---

## 2. 架构与配置

### 2.1 项目依赖方向

```
RedNb.Nacos.All ──► AspNetCore ──► DependencyInjection ──► Grpc ──► Http ──► Core
                              └──► Core                    └──► Core
```

（`src/RedNb.Nacos.All/RedNb.Nacos.All.csproj:15-19`；`AspNetCore.csproj:14-16`；`DependencyInjection.csproj:14-16`；`Grpc.csproj:14-15`；`Http.csproj:14`）

注意 `Grpc → Http` 是**真实运行时依赖**：gRPC 客户端复用 HTTP 侧的 `SecurityProxy` 做登录（`NacosGrpcClient.cs:30,145`），且 `NacosGrpcAiService` 内部直接 new `NacosHttpClient` 服务 Prompt/Skill/AgentSpec（`NacosGrpcAiService.cs:62-65`）。

### 2.2 主要类 / 接口

| 领域 | 公开接口 | gRPC 实现 | HTTP 实现 |
| --- | --- | --- | --- |
| 配置中心 | `IConfigService`（`src/RedNb.Nacos/Config/IConfigService.cs:9-175`） | `NacosGrpcConfigService`（`src/RedNb.Nacos.Grpc/Config/NacosGrpcConfigService.cs:16`） | `NacosConfigService`（`src/RedNb.Nacos.Http/Config/NacosConfigService.cs:17`） |
| 服务注册发现 | `INamingService`（`src/RedNb.Nacos/Naming/INamingService.cs:9`） | `NacosGrpcNamingService`（`src/RedNb.Nacos.Grpc/Naming/NacosGrpcNamingService.cs:19`） | `NacosNamingService`（`src/RedNb.Nacos.Http/Naming/NacosNamingService.cs:21`） |
| AI Registry | `IAiService` + `IA2aService` / `IPromptService` / `ISkillService` / `IAgentSpecService`（`src/RedNb.Nacos/Ai/*.cs`） | `NacosAiClient`（facade，`src/RedNb.Nacos.Grpc/Ai/NacosAiClient.cs:17`）、`NacosGrpcAiService`（`NacosGrpcAiService.cs:15/44`） | `NacosAiService`（`src/RedNb.Nacos.Http/Ai/NacosAiService.cs`）+ `NacosPromptService` / `NacosSkillService` / `NacosAgentSpecService` |
| 原生锁 | `ILockService`（`src/RedNb.Nacos/Lock/ILockService.cs:7`） | `NacosGrpcLockService`（`src/RedNb.Nacos.Grpc/Lock/NacosGrpcLockService.cs:6`） | `NacosLockService`（**全部抛 NotSupportedException**，`src/RedNb.Nacos.Http/Lock/NacosLockService.cs:8-14`） |
| 命名空间管理 | `IAdministrationService`（`src/RedNb.Nacos/Administration/IAdministrationService.cs`） | — | `NacosAdministrationService`（`src/RedNb.Nacos.Http/Administration/NacosAdministrationService.cs:11`） |
| 旧运维 API | `IMaintainerService` + 9 个子接口 | `NacosGrpcMaintainerService`（138 行） | `NacosMaintainerService`（**全部方法抛 NotSupportedException**，`src/RedNb.Nacos.Http/Administration/NacosMaintainerService.cs:13-171`） |
| 工厂 | `INacosFactory`（`src/RedNb.Nacos/INacosFactory.cs`） | `NacosGrpcFactory`（`src/RedNb.Nacos.Grpc/NacosGrpcFactory.cs:20`） | `NacosFactory`（`src/RedNb.Nacos.Http/NacosFactory.cs:19`） |
| ASP.NET Core | `NacosConfigurationProvider` / `NacosConfigurationSource` / `NacosHealthCheck` / `NacosServiceRegistryExtensions` | 配置提供器**内部固定使用 gRPC**（`NacosConfigurationProvider.cs:35`） | 健康检查走 HTTP 探测 |

辅助组件：`ConfigFilterChainManager` + `AesEncryptionConfigFilter`（配置加解密过滤器链）、`ConfigChangeParserFactory` + `Json/Properties/Yaml` 解析器、`MetricsMonitor`（Counter/Gauge/Histogram）、`ClientAbilityControlManager`（**注意：见 §3.11，属于未接线的死代码**）、`FailoverReactor` / `NamingFailoverReactor` / `DiskNamingFailoverDataSource` / `LocalDiskFailoverDataSource<T>`、`NamingSelector` 体系（`ClusterSelector` / `LabelSelector` / `CompositeSelector`）。

### 2.3 `NacosClientOptions` 全集（含「是否真的被消费」）

文件：`src/RedNb.Nacos/NacosClientOptions.cs`

| 属性 | 类型 | 默认值 | 行号 | 是否被运行时代码消费 |
| --- | --- | --- | --- | --- |
| `JsonTypeInfoResolver` | `IJsonTypeInfoResolver?` | `null` | 13 | ✅ gRPC/HTTP JSON options 均消费（`NacosGrpcClient.cs:143`、`ConfigRpcTransportClient.cs:36`、`NamingRpcTransportClient.cs:41`、4 个 AI HTTP 服务） |
| `ServerAddresses` | `string` | `"localhost:8848"` | 18 | ✅ gRPC 连接、HTTP server list、登录、健康检查 |
| `Namespace` | `string` | `""` | 23 | ✅ 但**三条路径语义不一致**（见 §3.12） |
| `AccessKey` / `SecretKey` | `string?` | `null` | 28 / 33 | ⚠️ 只用于**拒绝**：AK/SK 登录直接抛 `NotSupportedException`（`SecurityProxy.cs:99-100`） |
| `Username` / `Password` | `string?` | `null` | 38 / 43 | ✅ 唯一可用登录方式 |
| `Endpoint` | `string?` | `null` | 48 | ❌ **仅参与缓存目录身份哈希与 `Validate()`，没有任何地址服务器（address-server）拉取实现**（`CacheIdentity.cs:13`、`NacosClientOptions.cs:246`） |
| `ConsoleAddresses` | `string` | `""` | 62 | ✅ Console 客户端与健康检查（`GetConsoleAddressList()`，`:170-188`） |
| `ContextPath` | `string` | `"nacos"` | 67 | ✅ API 端口 URL 拼接（`GetBaseUrl()`，`:159-163`） |
| `ClusterName` | `string` | `"DEFAULT"` | 72 | ❌ **src 下无任何读取点**（各服务用 `NacosConstants.DefaultClusterName` 硬编码） |
| `DefaultTimeout` | `int` | `3000`（`NacosConstants.cs:114`） | 77 | ✅ unary deadline、HTTP 单次预算、登录 HttpClient.Timeout |
| `LongPollTimeout` | `int` | `30000`（`NacosConstants.cs:119`） | 82 | ⚠️ **仅**用作 `ConfigBatchListenRequest` 的 unary deadline（`ConfigRpcTransportClient.cs:124-127`） |
| `RetryCount` | `int` | `3` | 87 | ❌ **src 下无任何读取点**；HTTP 重试次数实际由 `maxRetry = max(1, servers.Count)` 决定（`NacosHttpClientBase.cs:202`） |
| `EnableLogging` | `bool` | `true` | 92 | ❌ **src 下无任何读取点**（日志完全由注入的 `ILogger` 决定） |
| `NamingLoadCacheAtStart` | `bool` | `false` | 97 | ✅ gRPC/HTTP 两个 `ServiceInfoHolder` 构造时读盘 |
| `NamingPushEmptyProtection` | `bool` | `false` | 102 | ✅ 仅 gRPC holder（`NamingServiceInfoHolder.cs:84-93`） |
| `EnableGrpc` | `bool` | `true` | 107 | ❌ **src 下无任何读取点**（通道选择由「用哪个 Service 类」决定，不是这个开关） |
| `GrpcPortOffset` | `int` | `1000` | 112 | ✅ `GetGrpcAddress()`（`:227-235`） |
| `EnableTls` | `bool` | `false` | 117 | ✅ 仅决定裸 `host:port` 的默认 scheme（`:198-209`）与 gRPC scheme（`NacosGrpcClient.cs:199`） |
| `TlsCertPath` / `TlsKeyPath` | `string?` | `null` | 122 / 127 | ✅ mTLS，必须成对（`NacosTransport.cs:52-63`；`Validate()` `:242-243`） |
| `TlsCaPath` | `string?` | `null` | 132 | ✅ 自定义信任根，仍校验主机名/有效期/链（`NacosTransport.cs:30-51`） |
| `AppName` | `string?` | `null` | 137 | ❌ **src 下无任何读取点** |

派生方法：

| 方法 | 行为 | 行号 |
| --- | --- | --- |
| `GetServerAddressList()` | 按 `,` 拆分 + Trim + 去空 | 142-154 |
| `GetBaseUrl(addr)` | `GetConsoleBaseUrl(addr)` + `/{ContextPath}` → 例如 `http://h:8848/nacos` | 159-163 |
| `GetConsoleAddressList()` | 显式 `ConsoleAddresses` 原样使用；否则把 `ServerAddresses` 的端口替换为 **8080**（IPv6 字面量不替换） | 170-222 |
| `GetConsoleBaseUrl(addr)` | **不加 ContextPath**；显式 `http://`/`https://` 优先于 `EnableTls` | 198-209 |
| `GetGrpcAddress(addr)` | `host:port` → `host:(port + GrpcPortOffset)`；**只识别恰好 1 个冒号**，IPv6 或带 scheme 的地址原样返回（潜在缺陷） | 227-235 |
| `Validate()` | TLS 成对校验；`ServerAddresses`/`ConsoleAddresses`/`Endpoint` 至少一个非空；Username/Password 必须成对且需要 `ServerAddresses`；AK/SK 必须成对且需要 `ServerAddresses` | 240-290 |

### 2.4 DI 注册方式（实际命名）

推荐入口在 `RedNb.Nacos.DependencyInjection` 包，命名空间 `RedNb.Nacos.DependencyInjection`：

| 扩展方法 | 注册内容 | 依据 |
| --- | --- | --- |
| `AddNacos(configure)` | `IOptions<NacosClientOptions>`（`ValidateOnStart`）+ `INacosFactory`→`NacosGrpcFactory` + `IConfigService`→`NacosGrpcConfigService` + `INamingService`→`NacosGrpcNamingService`（全部 `TryAddSingleton`，**延迟创建**） | `NacosServiceCollectionExtensions.cs:19-40` |
| `AddNacosConfig(configure)` | 只注册 `IConfigService`（gRPC） | `:43-46` |
| `AddNacosNaming(configure)` | 只注册 `INamingService`（gRPC） | `:48-52` |
| `AddNacosAi(configure)` | `IAiService`→`NacosAiClient`，并把 `IA2aService`/`IPromptService`/`ISkillService`/`IAgentSpecService` 全部指向**同一个** `IAiService` 单例 | `:55-64` |
| `AddNacosAdministration(configure)` | `IAdministrationService`→`NacosAdministrationService`（HTTP v3 Admin） | `:67-72` |
| `AddNacos(name, configure)` | 命名客户端：`AddOptions<NacosClientOptions>(name)` + `AddKeyedSingleton<IConfigService/INamingService/IAiService>(name, ...)`，用 `GetRequiredKeyedService<T>(name)` 取 | `:75-84` |
| `AddNacos(serverAddresses, username, password, @namespace)` | 便捷重载 | `:87-93` |

**注意**：任务描述中提到的 `INacosConfigService` / `INacosNamingService` **在本仓库中不存在**；真实接口名是 `IConfigService`、`INamingService`、`IAiService`、`ILockService`、`IAdministrationService`、`IMaintainerService`、`INacosFactory`。

旧式（不推荐但仍存在）入口在 `RedNb.Nacos.Grpc` 包：`AddNacosGrpc` / `AddNacosGrpcConfig` / `AddNacosGrpcNaming` / `AddNacosGrpcLock` / `AddNacosGrpcMaintainer`（`NacosGrpcServiceCollectionExtensions.cs:25-146`）。它们**在注册时立即执行 configure 并 `options.Validate()`，再 `AddSingleton(options)`**（`:29-33`），与 `AddNacos` 的 `IOptions` + `ValidateOnStart` 语义不同，且会同时注册 AI/Lock/Maintainer。

ASP.NET Core 侧：

| 入口 | 说明 | 依据 |
| --- | --- | --- |
| `NacosConfigurationProvider` | `IConfiguration` 提供器，**内部 `new NacosGrpcConfigService(...)`**（不走 DI），支持 `ReloadOnChange`、多 `ConfigItems`、JSON/properties/text 解析、原子提交（`pending` staging + revision 校验）、失败清理 | `NacosConfigurationProvider.cs:30-36, 39-102, 104-120` |
| `AddNacos(...)` 健康检查 | `NacosHealthCheck`，模式 `ClientConnections` / `Console` / `Server` / `ServerAndConsole`，策略 `Any` / `All`，`ProbeAll`、`MaxConcurrency`、`EndpointTimeout`、`TotalTimeout` | `NacosHealthCheck.cs:29-100`、`NacosHealthCheckOptions.cs` |
| `UseNacosServiceRegistry(...)` | `IApplicationBuilder` 扩展：`ApplicationStarted` 时注册实例、`ApplicationStopping` 时注销（**同步阻塞 `.GetAwaiter().GetResult()`**） | `NacosServiceRegistryExtensions.cs:26-92` |

### 2.5 非 DI 工厂

| 工厂 | 关键方法 | 依据 |
| --- | --- | --- |
| `NacosGrpcFactory` | 静态异步：`CreateConfigServiceAsync(options)` / `CreateNamingServiceAsync(options)` / `CreateAiServiceAsync(options)` / `CreateLockServiceAsync(options)`（都会 `Validate()` + `InitializeAsync()`）；静态同步 `CreateMaintainerServiceStatic`；实例方法 `CreateConfigService(options)` 等**不调用 InitializeAsync**，注释明确要求调用方自行初始化 | `NacosGrpcFactory.cs:35-146, 149-229` |
| `NacosFactory`（HTTP） | 全部同步创建，无初始化概念 | `NacosFactory.cs:31-196` |

---

## 3. 协议实现（最关键）

### 3.1 gRPC vs HTTP 分工总表

| 操作 | 通道 | 具体方法/路径 | 依据 |
| --- | --- | --- | --- |
| ServerCheck（取 connectionId） | gRPC unary | `/Request/request`，type=`ServerCheckRequest` | `NacosGrpcClient.cs:404-423` |
| ConnectionSetup | gRPC **双向流** | `/BiRequestStream/requestBiStream`，type=`ConnectionSetupRequest` | `NacosGrpcClient.cs:425-462` |
| 服务端推送接收 | gRPC 双向流 | `SetupAckRequest` / `ClientDetectionRequest` / `ConfigChangeNotifyRequest` / `ConfigFuzzyWatchChangeNotifyRequest` / `ConfigFuzzyWatchSyncRequest` / `NotifySubscriberRequest` / `NamingFuzzyWatchNotifyRequest` / AI `McpServerNotification` / `AgentCardNotification` | `NacosGrpcClient.cs:519-564`；`ConfigRpcTransportClient.cs:187-213`；`NamingRpcTransportClient.cs:333-368`；`NacosGrpcAiService.cs:688-705` |
| 推送 ACK | gRPC 双向流 | type = 原 type 把 `Request` 换成 `Response`；body `{"success":true,"requestId":<echo>}` | `NacosGrpcClient.cs:559-563, 578-584`；`PushAckResponse.cs:12-19` |
| Config 读/写/删/CAS/监听/FuzzyWatch | gRPC unary | `ConfigQueryRequest` / `ConfigPublishRequest` / `ConfigRemoveRequest` / `ConfigBatchListenRequest` / `ConfigFuzzyWatchRequest` | `ConfigRpcTransportClient.cs:50-185` |
| Naming 注册/注销/批量/持久化/查询/订阅/列表/FuzzyWatch | gRPC unary | `InstanceRequest` / `BatchInstanceRequest` / `PersistentInstanceRequest` / `ServiceQueryRequest` / `SubscribeServiceRequest` / `ServiceListRequest` / `NamingFuzzyWatchRequest` | `NamingRpcTransportClient.cs:57-327` |
| 命名健康检查（keepalive） | gRPC unary | `HealthCheckRequest` | `NacosGrpcClient.cs:669-694` |
| 原生锁 | gRPC unary | `LockOperationRequest` | `NacosGrpcLockService.cs:71-89` |
| AI 端点注册/注销 | gRPC unary | `McpServerEndpointRequest` / `AgentEndpointRequest` / `BatchAgentEndpointRequest` | `NacosGrpcAiService.cs:157-158, 183-184, 454-455, 514-515, 563-564` |
| AI MCP/Agent 查询与发布（gRPC 侧） | gRPC unary | `QueryMcpServerRequest` / `ReleaseMcpServerRequest` / `QueryAgentCardRequest` / `ReleaseAgentCardRequest` | `NacosGrpcAiService.cs:103-104, 129-130, 378-379, 410-411` |
| 登录 | HTTP | `POST {base}/v3/auth/user/login` | `SecurityProxy.cs:128` |
| Config 读（HTTP 客户端） | HTTP | `GET {base}/v3/client/cs/config` | `NacosConfigService.cs:34, 68` |
| Config 写/删（HTTP admin） | HTTP | `POST` / `DELETE {base}/v3/admin/cs/config` | `NacosConfigService.cs:35, 175, 248` |
| Naming 实例注册/心跳/注销 | HTTP | `POST` / `DELETE {base}/v3/client/ns/instance` | `NamingApiPaths.cs:11`；`NacosNamingService.cs:151, 247, 753` |
| Naming 实例列表 | HTTP | `GET {base}/v3/client/ns/instance/list` | `NamingApiPaths.cs:14`；`NacosNamingService.cs:797` |
| Naming 服务列表 | HTTP | `GET {base}/v3/admin/ns/service/list` | `NamingApiPaths.cs:17`；`NacosNamingService.cs:625, 658` |
| 命名空间 CRUD | HTTP | `{base}/v3/admin/core/namespace[/list]` | `NacosAdministrationService.cs:13, 22-34` |
| MCP / A2A 元数据、订阅、导入 | HTTP **Console**（8080，无 `/nacos`） | `{console}/v3/console/ai/{mcp,a2a}`、`/v3/console/ai/import/{validate,execute}` | `NacosAiService.cs:51-52, 365, 410`；`NacosConsoleHttpClient.cs:53` |
| Prompt / Skill / AgentSpec | HTTP **API**（8848，含 `/nacos`） | `{base}/v3/{client,admin}/ai/{prompt,skills,agentspecs}[/...]` | `NacosPromptService.cs:48-49`；`NacosSkillService.cs:48-49`；`NacosAgentSpecService.cs:49-50`；`NacosAiService.cs:62-73` |
| 健康探测 | HTTP | Server: `{base}/v3/admin/core/state/readiness`；Console: `{console}/v3/console/health/readiness` | `NacosHealthCheck.cs:61-65` |

### 3.2 gRPC：proto 与生成代码

`src/RedNb.Nacos.Grpc/Protos/nacos_grpc.proto`（仅 50 行，**故意极简**）：

```proto
syntax = "proto3";
import "google/protobuf/any.proto";
// 无 package 指令 —— 服务端注册的是裸名 Request / BiRequestStream
option csharp_namespace = "RedNb.Nacos.Grpc.Protos";

message Metadata {
  string type = 3;                      // 请求类型名，如 ConfigQueryRequest
  string clientIp = 8;
  map<string, string> headers = 7;
}
message Payload {
  Metadata metadata = 2;                // 注意：metadata 在 field 2
  google.protobuf.Any body = 3;         // 注意：body 在 field 3
}
service BiRequestStream {
  rpc requestBiStream(stream Payload) returns (stream Payload);
}
```

关键实现事实（proto 注释 `:5-17` 明确说明「已对活服务器验证」）：

| 事实 | 依据 |
| --- | --- |
| **没有 `package`**：线上全名是 `Request/request` 与 `BiRequestStream/requestBiStream`；加 package 会导致服务端返回 `UNIMPLEMENTED "Method not found"` | `nacos_grpc.proto:9-13` |
| `Payload.body` 必须是 field 3、`Metadata` 必须是 field 2、`Metadata.type=3 / clientIp=8 / headers=7`；字段号错会被服务端解码成空类型并丢弃（`"Unknown payload type: "`） | `nacos_grpc.proto:14-17, 22-37` |
| 双向流**只允许**两种 payload：客户端的 `ConnectionSetupRequest`，以及 type 为 `*Response` 的推送 ACK。业务请求走双向流会被 `GrpcBiStreamRequestAcceptor` 丢弃（`"unknown payload receive"`） | `nacos_grpc.proto:39-46` |
| unary `Request/request` **没有写在 proto 里**（Grpc.Tools 对小写开头的方法名会生成无法编译的 stub，CS0149），而是手写 `Method<Payload,Payload>` | `nacos_grpc.proto:52-57`；`NacosGrpcClient.cs:33-47` |
| 编译期生成：`Grpc.Tools` + `<Protobuf Include="Protos\*.proto" GrpcServices="Client" />` | `RedNb.Nacos.Grpc.csproj:20, 23` |

手写 unary method（`NacosGrpcClient.cs:42-47`）：

```csharp
private static readonly Method<Payload, Payload> RequestMethod = new(
    MethodType.Unary, "Request", "request",
    Marshallers.Create<Payload>(p => p.ToByteArray(), b => Payload.Parser.ParseFrom(b)),
    Marshallers.Create<Payload>(p => p.ToByteArray(), b => Payload.Parser.ParseFrom(b)));
```

### 3.3 gRPC：连接建立流程

`NacosGrpcClient.ConnectInternalAsync`（`NacosGrpcClient.cs:183-246`）严格按顺序：

1. `CleanupConnectionAsync()` —— 先退役上一代连接（取消 + 等待 2s + 释放 stream/channel），避免旧 channel 的接收循环把新连接标记为丢失（`:185-189`、`:761-826`）。
2. 遍历 `options.GetServerAddressList()`，**顺序尝试**（无并发、无随机、无健康权重）：`address = {scheme}://{GetGrpcAddress(server)}`，`scheme` 由 `EnableTls` 决定（`:191-200`）。
3. `GrpcChannel.ForAddress(address, new GrpcChannelOptions { HttpHandler = NacosTransport.CreateHandler(options, grpc: true), DisposeHttpClient = true })`（`:207-211`）。
4. 先把 generation 发布到 `_current`，再发 `ServerCheckRequest`（unary，deadline = `ConnectionTimeoutMs` = **3000ms 硬编码**）取得 `ServerCheckResponse.connectionId`（`:217-222`、`:404-423`、`:116`）。
5. 启动双向流 `requestBiStream`，**先启动接收任务再写 setup**，避免漏掉 `SetupAckRequest`（`:427-431`）。
6. 写 `ConnectionSetupRequest`（`:437-450`）：

```json
{
  "clientVersion": "RedNb.Nacos/<assembly 3-part version>",
  "abilities": null,
  "tenant": "<options.Namespace>",
  "labels": { "source": "sdk", "module": "config|naming|lock" },
  "abilityTable": {}
}
```

7. `Task.WhenAny(SetupAck.Task, Task.Delay(ConnectionTimeoutMs=3000))`；**超时即抛 `NacosException(ClientDisconnect, "Nacos did not acknowledge the gRPC connection setup")`**（`:455-461`）。
8. 启动 `KeepAliveLoopAsync`；置 `_connected = true`；首次连接时启动 `ReconnectLoopAsync`（`:226-230`）。

**每条连接独立**：Config / Naming / Lock / AI 各自 `new NacosGrpcClient(...)`，因此一个进程同时用 Config+Naming 会有**两条独立 gRPC 连接**（`NacosGrpcConfigService.cs:51`、`NacosGrpcNamingService.cs:59`、`NacosGrpcLockService.cs:14`、`NacosGrpcAiService.cs:45`）。

**module label 必须正确**（`NacosGrpcClient.cs:128-134` 注释）：Nacos 3.2.4 只有 `module=naming` 的连接才会被 naming 的 `ConnectionBasedClientManager` 跟踪，用 `config` label 的连接注册实例会被拒（`"Client [id] connection already disconnect"`）。当前取值：Config→`"config"`、Naming→`"naming"`、Lock→`"lock"`、AI→`"naming"`。

### 3.4 gRPC：payload 构造与序列化

`CreatePayloadAsync`（`NacosGrpcClient.cs:696-741`）：

```csharp
var typeInfo = _jsonOptions.GetTypeInfo(request.GetType());   // 未注册类型 → NotSupportedException
var json = JsonSerializer.Serialize(request, typeInfo);
var body = ByteString.CopyFromUtf8(json);

var payload = new Payload {
    Metadata = new ProtoMetadata {
        Type = type,
        ClientIp = GetLocalIp(),                              // 第一个非回环 IPv4，失败回退 127.0.0.1
        Headers = { { "connectionId", generation.ConnectionId ?? _clientId },
                    { "clientId", _clientId } }
    },
    Body = new Any { Value = body }                           // ← 只设 value，不设 type_url
};

var token = await _securityProxy.GetAccessTokenAsync(ct);
if (!string.IsNullOrEmpty(token)) payload.Metadata.Headers["accessToken"] = token;
```

要点：

| 项 | 值 | 依据 |
| --- | --- | --- |
| 序列化 | `System.Text.Json` 源生成 metadata；camelCase 属性名（`[JsonPropertyName]` 显式覆盖）、`WhenWritingNull`、大小写不敏感读 | `NacosGrpcJsonOptions.cs:13-26`；`ConfigRpcModels.cs` / `NamingRpcModels.cs` 的 `[JsonPropertyName]` |
| `Any.type_url` | **空**。服务端必须按 `metadata.type` 分派 | `NacosGrpcClient.cs:724-727` |
| `requestId` | Config/Naming 请求在发送前被覆写为新 GUID（`Guid.NewGuid().ToString("N")`） | `NacosGrpcClient.cs:300-309` |
| `module` 字段 | Config 请求恒为 `"config"`，Naming 请求恒为 `"naming"`（`[JsonPropertyName("module")]` 只读属性） | `ConfigRpcModels.cs:21-22`；`NamingRpcModels.cs:21-22` |
| unary 调用 | `channel.CreateCallInvoker().AsyncUnaryCall(RequestMethod, null, new CallOptions(deadline, ct), payload)`，`using` 释放 | `NacosGrpcClient.cs:321-322` |
| 超时 | `RequestAsync` → `DefaultTimeout`（3000ms）；`ConfigBatchListenRequest` → `LongPollTimeout`（30000ms）；`ServerCheck`/Setup → 硬编码 3000ms | `NacosGrpcClient.cs:256-257`；`ConfigRpcTransportClient.cs:124-127`；`NacosGrpcClient.cs:116, 412` |

### 3.5 gRPC：请求 / 响应 type 常量全表

**Config**（`src/RedNb.Nacos.Grpc/Config/ConfigRpcPaths.cs:10-24`，与 `ConfigRpcModels.cs` 的 `TYPE` 常量一致）：

| type | 方向 | 关键字段 | 依据 |
| --- | --- | --- | --- |
| `ServerCheckRequest` / `ServerCheckResponse` | C→S / S→C | 响应含 `connectionId` | `ConfigRpcModels.cs:504`；`NacosGrpcClient.cs:406, 420-421` |
| `ConnectionSetupRequest` | C→S（双向流） | `clientVersion` / `abilities` / `tenant` / `labels` / `abilityTable` | `ConfigRpcModels.cs:396-421` |
| `SetupAckRequest` | S→C（推送，**无需 ACK**） | 连接注册就绪信号 | `NacosGrpcClient.cs:524-529, 571` |
| `HealthCheckRequest` / `HealthCheckResponse` | C→S / S→C | 响应 `isSuccess` | `ConfigRpcModels.cs:473`；`NacosGrpcClient.cs:673-676` |
| `ClientDetectionRequest` / `ClientDetectionResponse` | S→C / C→S | 客户端必须回 `{success:true, requestId}` | `ConfigRpcModels.cs:488, 496`；`NacosGrpcClient.cs:532-543` |
| `ConfigQueryRequest` / `ConfigQueryResponse` | C→S / S→C | 请求 `dataId, group, tenant, tag`；响应 `content, encryptedDataKey, contentType, md5, lastModified, isBeta, tag` | `ConfigRpcModels.cs:73-115` |
| `ConfigPublishRequest` / `ConfigPublishResponse` | C→S / S→C | 请求 `dataId, group, tenant, content, casMd5, type, encryptedDataKey, additionMap` | `ConfigRpcModels.cs:124-161` |
| `ConfigRemoveRequest` / `ConfigRemoveResponse` | C→S / S→C | `dataId, group, tenant, tag` | `ConfigRpcModels.cs:170-192` |
| `ConfigBatchListenRequest` / `ConfigBatchListenResponse` | C→S / S→C | 请求 `listen(bool) + configListenContexts[{dataId, group, tenant, md5}]`；响应 `changedConfigs[]` | `ConfigRpcModels.cs:201-246` |
| `ConfigChangeNotifyRequest` / `...Response` | S→C（推送） | `dataId, group, tenant, contentPush, content, md5, type, encryptedDataKey, lastModified` | `ConfigRpcModels.cs:255-293` |
| `ConfigFuzzyWatchRequest` / `...Response` | C→S / S→C | `watchType`(`WATCH`/`CANCEL_WATCH`)、`groupKeyPattern`、`receivedGroupKeys`、`initializing`；响应 `matchedGroupKeys` | `ConfigRpcModels.cs:314-350` |
| `ConfigFuzzyWatchChangeNotifyRequest` / `...Response` | S→C（推送） | `dataId, group, tenant, changedType, syncType` | `ConfigRpcModels.cs:355-387` |
| `ConfigFuzzyWatchSyncRequest` | S→C（推送，**代码里额外识别**） | 与上面同构处理 | `ConfigRpcTransportClient.cs:200-202` |
| `ErrorResponse` | S→C | body `{errorCode, message}`；`errorCode == 301` → 客户端标记断开 | `NacosGrpcClient.cs:325-332` |

**Naming**（`src/RedNb.Nacos.Grpc/Naming/NamingRpcModels.cs`）：

| type | 方向 | 关键字段 | 依据 |
| --- | --- | --- | --- |
| `InstanceRequest` / `InstanceResponse` | C→S / S→C | `namespace, serviceName, groupName, type("registerInstance"/"deregisterInstance"), instance` | `:79-102`；`InstanceOperationType` `:528-533` |
| `BatchInstanceRequest` / `BatchInstanceResponse` | C→S / S→C | `type("batchRegisterInstance"), instances[]` | `:107-130` |
| `PersistentInstanceRequest` | C→S | 与 `InstanceRequest` 同构，走持久化实例通道 | `:394-409` |
| `ServiceQueryRequest` / `ServiceQueryResponse` | C→S / S→C | 请求 `cluster, healthyOnly, udpPort`；响应 `serviceInfo`。**注意响应 TYPE 常量写的是 `"QueryServiceResponse"`** | `:139-168` |
| `SubscribeServiceRequest` / `SubscribeServiceResponse` | C→S / S→C | `clusters, subscribe(bool)`；响应 `serviceInfo` | `:177-203` |
| `ServiceListRequest` / `ServiceListResponse` | C→S / S→C | `groupName, pageNo, pageSize, selector`；响应 `count, serviceNames[]` | `:212-241` |
| `NotifySubscriberRequest` / `...Response` | S→C（推送） | `namespace, serviceName, groupName, serviceInfo` | `:250-270` |
| `NamingFuzzyWatchRequest` / `...Response` | C→S / S→C | `groupKeyPattern`（`{ns}>>{groupPattern}>>{servicePattern}`）、`watchType`、`initializing`、`receivedGroupKeys`；响应 `finishedPattern, serviceChangedList` | `:279-331` |
| `NamingFuzzyWatchCancelRequest` | C→S | **TYPE 常量复用 `"NamingFuzzyWatchRequest"`**，靠 `watchType="CANCEL_WATCH"` 区分 | `:336-349` |
| `NamingFuzzyWatchNotifyRequest` / `...Response` | S→C（推送） | `namespace, serviceName, groupName, changedType, syncType` | `:362-385` |

**Lock / AI**：

| type | 方向 | 关键字段 | 依据 |
| --- | --- | --- | --- |
| `LockOperationRequest` / `LockOperationResponse` | C→S / S→C | `lockOperationEnum("ACQUIRE"/"RELEASE")`、`lockInstance{key, expiredTime, lockType("NACOS_LOCK"), params}`；响应 `resultCode, errorCode, message, result`。**`resultCode != 200` 直接抛异常** | `LockWireModels.cs:12-52`；`NacosGrpcLockService.cs:71-89` |
| `QueryMcpServerRequest` / `ReleaseMcpServerRequest` / `McpServerEndpointRequest` | C→S | `namespaceId, mcpName, version, serverSpecification, toolSpecification, endpointSpecification, address, port, type("register")` | `NacosGrpcAiService.cs:103, 129, 157, 183`；`NacosGrpcAiWireModels.cs:10-44` |
| `QueryAgentCardRequest` / `ReleaseAgentCardRequest` / `AgentEndpointRequest` / `BatchAgentEndpointRequest` | C→S | `namespaceId, agentName, version, registrationType, agentCard, setAsLatest, endpoint(s), type("register")` | `NacosGrpcAiService.cs:378, 410, 454, 514, 563`；`NacosGrpcAiWireModels.cs:53-95` |
| `McpServerListRequest` | — | **无 3.2.4 gRPC handler，代码明确抛错要求改用 HTTP console** | `NacosGrpcAiService.cs:256` |

**通用响应判定**：所有 Config/Naming 响应的 `IsSuccess => Success || ResultCode == 200`（`ConfigRpcModels.cs:63`、`NamingRpcModels.cs:69`）。Nacos 3.x gRPC 成功时 `resultCode` 是 **200**（不是 0），这一点在 AI 批量端点注释里有抓包说明（`NacosGrpcAiWireModels.cs:97-114`）。

### 3.6 HTTP：路径、参数与鉴权

**鉴权**（`NacosHttpClientBase.cs:437-444`）：`request.Headers.Add("accessToken", token)`（header 名来自 `NacosConstants.AccessToken`，`NacosConstants.cs:124`）。默认头：`Client-Version: RedNb.Nacos/<ver>`、`User-Agent: RedNb.Nacos.Http`（`NacosHttpClientBase.cs:63-64`）。

**登录**（`SecurityProxy.cs:118-164`）：

```
POST {scheme}://{host:8848}/nacos/v3/auth/user/login
Content-Type: application/x-www-form-urlencoded
body: username=...&password=...
→ 200 + {"accessToken":"<JWT>","tokenTtl":<seconds>}
```

Token 缓存与刷新：`_lastRefreshTime + tokenTtl*1000 - TokenRefreshWindow(120000ms)` 之前视为有效（`SecurityProxy.cs:28, 76-86`）；`SemaphoreSlim(1,1)` 串行化登录（`:21, 58-73`）。**登录与业务请求共享同一个超时预算**（2.3.0 issue #18）。AK/SK 直接抛 `NotSupportedException`（`:99-100`）。

**URL 与重试**（`NacosHttpClientBase.cs:186-288` / `:295-422`）：

- `maxRetry = Math.Max(1, servers.Count)`（**重试次数 = 服务器数，与 `RetryCount` 无关**）；每轮 `GetNextServer()`（健康优先 round-robin，`ServerListManager.cs:58-81`）。
- 整体单次超时预算 `CancellationTokenSource(effectiveTimeout)`，**不因换节点重置**（`:198-199, 306-307`）。
- 状态码映射：`403` → `NacosException.NoRight`（不重试）；`404` → `NotFound`（不重试）；其他非 2xx → `NacosException((int)status)`（`:244-254`）；`304` 在 raw 路径正常返回（`:358`）。
- **只有路径包含 `/ai/` 的响应才做 v3 envelope 校验**（`NacosEnvelope.ThrowIfFailed`，`:239, 360-362`）；Config/Naming 路径依赖各自服务内部校验。
- v3 envelope：`{"code":0,"message":"success","data":...}`；`code==0` 成功；`401/403` → `NoRight`；`20004` → `NotFound`（`NacosEnvelope.cs:49-105`；`NacosConstants.cs:139-149`）。

**HTTP 路径与参数明细**：

| 操作 | 方法 + 路径 | 参数 | 依据 |
| --- | --- | --- | --- |
| Config 读 | `GET {base}/v3/client/cs/config` | query: `dataId`, `groupName`, `namespaceId` | `NacosConfigService.cs:61-68` |
| Config 发布 | `POST {base}/v3/admin/cs/config` | form body: `dataId`, `groupName`, `namespaceId`, `content`, `type`, [`encryptedDataKey`] | `NacosConfigService.cs:157-176` |
| Config 删除 | `DELETE {base}/v3/admin/cs/config` | query: `dataId`, `groupName`, `namespaceId` | `NacosConfigService.cs:239-249` |
| 实例注册 | `POST {base}/v3/client/ns/instance` | form body: `serviceName`, `groupName`, `namespaceId`, `ip`, `port`, `weight`, `enabled`, `healthy`, `ephemeral`, `clusterName`, [`metadata`(JSON)] | `NacosNamingService.cs:151` + `BuildRegisterParameters` `:947-969` |
| 实例心跳 | `POST {base}/v3/client/ns/instance` | **同一组参数 + `beat=true`（form 字段，不是 query）** | `NacosNamingService.cs:742-754` |
| 实例注销 | `DELETE {base}/v3/client/ns/instance` | query: `serviceName`, `groupName`, `namespaceId`, `ip`, `port`, `clusterName`, `ephemeral` | `NacosNamingService.cs:236-248` |
| 实例列表 | `GET {base}/v3/client/ns/instance/list` | query: `serviceName`, `groupName`, `namespaceId`, **`clusterName`（单数，逗号分隔）**, `healthyOnly=false` | `NacosNamingService.cs:785-798`（注释明确：发 `clusters` 会被 3.2.4 静默忽略并返回所有集群） |
| 服务列表 | `GET {base}/v3/admin/ns/service/list` | — | `NamingApiPaths.cs:17`；`NacosNamingService.cs:625, 658` |
| 命名空间列表 | `GET {base}/v3/admin/core/namespace/list` | — | `NacosAdministrationService.cs:22` |
| 命名空间创建/更新 | `POST` / `PUT {base}/v3/admin/core/namespace` | form body: `namespaceId`, `namespaceName`, `namespaceDesc` | `NacosAdministrationService.cs:26-29, 36-40` |
| 命名空间删除 | `DELETE {base}/v3/admin/core/namespace` | query: `namespaceId`（`public` 拒绝删除） | `NacosAdministrationService.cs:30-35` |
| Server readiness | `GET {base}/v3/admin/core/state/readiness` | — | `NacosHealthCheck.cs:64` |
| Console readiness | `GET {console}/v3/console/health/readiness` | — | `NacosHealthCheck.cs:65` |
| MCP / A2A | `{console}/v3/console/ai/{mcp,a2a}[/list,/version/list]` | Console 端口，**无 `/nacos` 前缀** | `NacosAiService.cs:51-52, 101, 171, 315, 521, 577, 778, 826` |
| MCP 导入校验/执行 | `{console}/v3/console/ai/import/{validate,execute}` | — | `NacosAiService.cs:365, 410` |
| Prompt | `{base}/v3/{client,admin}/ai/prompt[/search,/list,/metadata,/versions,/version,/draft,/publish]` | — | `NacosPromptService.cs:48-49, 101-545` |
| Skill | `{base}/v3/{client,admin}/ai/skills[/search,/list,/version,/upload,/draft]` | ZIP 上传走 multipart | `NacosSkillService.cs:48-49, 103-540` |
| AgentSpec | `{base}/v3/{client,admin}/ai/agentspecs[/search,/list,/version,/upload,/draft]` | manifest + AGENTS.md multipart | `NacosAgentSpecService.cs:49-50, 102-574` |
| `X-Nacos-Namespace-Id` header | — | 仅用于 Prompt/Skill/AgentSpec 的 multipart 上传等遗留端点；v3 client/admin API 用 `namespaceId` 参数 | `NacosConstants.cs:151-159` |

**没有 address-server 支持**：`ServerListManager` 的服务器列表在构造时一次性固定（`ServerListManager.cs:14-19`），无任何 `/nacos/serverlist` 或 `Endpoint` 拉取/刷新逻辑（全仓 `rg serverlist` 无命中）。

### 3.7 配置监听（listener）实现机制

**注册**（`NacosGrpcConfigService.AddListenerAsync`，`:178-213`）：

1. `EnsureInitializedAsync()`（首次会 `ConnectAsync`）。
2. `_configCache.GetOrAdd(cacheKey, new ConfigCacheData(dataId, group, tenant))` + `AddListener(listener)`。
3. 若 `Md5` 为空，先 `GetConfigAsync` 拉一次内容并 `Md5 = NacosUtils.GetMd5(content)`（失败仅记 warning，不抛）。
4. `SendListenRequestAsync([cacheData], listen: true)` → `ConfigBatchListenRequest { listen: true, configListenContexts: [{dataId, group, tenant, md5}] }`，unary deadline = `LongPollTimeout`（默认 30s）。

**批量监听响应处理**（`:502-533`）：`ConfigBatchListenResponse.changedConfigs` **会被消费** —— 对每个 changed 找到本地 cacheData 并 `RefreshConfigAsync`（这是 2.0.0 修的 bug，见 `TEST_REPORT.md` §5.3）。

**推送处理**（`ConfigRpcTransportClient.HandlePushMessage`，`:187-213`）：

- `ConfigChangeNotifyRequest` → `OnConfigChanged` → `NacosGrpcConfigService.HandleConfigChangeNotify`（`:548-567`）：
  - `contentPush == true && content != null` → `ProcessContentPushAsync`（**不重新查询**，直接用推送内容 + `md5`）；
  - 否则 → `RefreshConfigAsync`（发 `ConfigQueryRequest` 重新拉）。
- 两条路径都做 **md5 比对**：`oldMd5 != newMd5` 才更新缓存、落盘并回调（`:582-595`、`:629-645`）。
- 配置被删除（`errorCode` 300/404）→ 清空 content/md5、删本地快照、若之前有内容则发一次 `content=null` 的通知（`:611-619`）。
- `ConfigFuzzyWatchChangeNotifyRequest` / `ConfigFuzzyWatchSyncRequest` → `HandleFuzzyWatchChangeNotify`（`:233-258`），兼容三种 JSON 形状：带 `contexts[]`、带 `groupKey`、标准形状。

**回调线程模型（重要）**：

- 推送在双向流接收循环中**同步**分派给所有已注册 handler（`NacosGrpcClient.cs:546-556`），**然后才发 ACK**（`:559-563`）。
- Config 的 `HandleConfigChangeNotify` 用 `_ = RefreshConfigAsync(...)` / `_ = ProcessContentPushAsync(...)` **fire-and-forget**，因此不阻塞接收循环；`NotifyListeners` 在这些异步续体（线程池线程）上执行（`:655-681`），逐个 `listener.OnReceiveConfigInfo(configInfo)`，异常仅记日志。
- Fuzzy watch 事件按 `watcher.Scheduler` 派发（`Task.Factory.StartNew(..., scheduler)`），无 Scheduler 时同步调用（`:717-737`）。
- **风险**：Naming 的订阅回调是**同步在接收循环里**执行的（见 §3.8），慢回调会延迟推送 ACK。

**保底重注册循环**（`ListenConfigLoopAsync`，`:464-500`）：每 `ListenCheckIntervalMs = 30000`（硬编码）执行一次 `ConnectAsync`；若 `ConnectionId` 变化则重发所有 fuzzy watch；然后对所有 `HasListeners` 的 cacheData **重发一次 `ConfigBatchListenRequest`**。这是「服务端推送丢失」的兜底，但代价是每 30s 一次全量重注册。

### 3.8 命名订阅（subscribe）实现机制

**订阅**（`NacosGrpcNamingService.SubscribeAsync`，`:521-557`）：

1. 本地 `_subscribeCallbacks[key]` 追加 listener（`key = group@@service@@clusters`）。
2. 发 `SubscribeServiceRequest { namespace, serviceName, groupName, clusters, subscribe: true }`（unary），响应 `serviceInfo` 直接喂给 `NamingServiceInfoHolder.ProcessServiceInfo`。
3. `_redoService.CacheSubscribedService(serviceName, groupName, clusterString)` 记入重放表。
4. Selector 版本（`:565-625`）在本地包一层过滤 lambda，`clusters` 传 `null`。

**推送处理**：`NotifySubscriberRequest` → `NamingRpcTransportClient.HandleNotifySubscriber`（`:370-386`）→ `OnServiceChanged` → `NacosGrpcNamingService.HandleServiceChangeNotify`（`:990-999`）→ `NamingServiceInfoHolder.ProcessServiceInfo`。类型匹配除精确 `NotifySubscriberRequest.TYPE` 外，还有 `type.Contains("NotifySubscriber") || type.Contains("ServiceChanged")` 的**宽松兜底**（`NamingRpcTransportClient.cs:347-361`）。

**本地缓存与变更检测**（`NamingServiceInfoHolder`）：

- 内存 `ConcurrentDictionary<string, NamingServiceInfo>`，`key = group@@name[@@clusters]`（`:18`、`:503-518`）。
- `IsChanged`：优先比 `checksum`；否则比 host 数量与 `ip:port:weight:healthy:enabled:clusterName` 集合（`:128-162`）。
- `ComputeChanges`：按 `ip:port` diff 出 added/removed/modified（modified 判据：weight/healthy/enabled/clusterName/metadata 变化）（`:167-224`）。
- `NamingPushEmptyProtection` 开启时忽略「把非空变成空」的推送（`:84-93`）。
- 变更才落盘 + 触发 `OnServiceInfoChanged`（`:97-109`）。
- **回调在推送接收循环线程上同步执行**：`ProcessServiceInfo` → `OnServiceInfoChanged` → `HandleServiceInfoChanged`（`:1001-1022`）→ `NotifySubscribers`（`:1024-1048`）→ 逐个 `listener(changeEvent)`。慢 listener 会阻塞该连接的推送处理与 ACK。

**磁盘缓存（failover 快照）**：

- 目录：`{LocalApplicationData}/nacos/naming/v2/{CacheIdentity.ForNaming(options)}`（`NamingServiceInfoHolder.cs:31-38`）。
- 身份 = 规范化+排序去重后的服务器 URL 集合 + `Endpoint` + namespace（空→`public`）+ `Username`，做带长度边界的 SHA-256（`CacheIdentity.cs:8-22`）。2.3.0 issue #13 修复了「同 namespace 不同集群共用缓存」。
- 文件名 = key 把 `@@`、`/`、`\`、`:` 换成 `_`（`:341-348`）——**仍有碰撞可能**（例如 group 名本身含 `_`）。
- `NamingLoadCacheAtStart=true` 时构造即读盘（`:41-44`、`:273-307`）。

**真正的 failover reactor 未接入 gRPC**：`NamingFailoverReactor` / `DiskNamingFailoverDataSource`（`src/RedNb.Nacos/Failover/*`）只在 **HTTP** `NacosNamingService` 中被装配，且**默认不传 data source**（`NacosNamingService.cs:54-78`；`NacosFactory.cs:49-54` 调 `new NacosNamingService(options, logger)` → `failoverDataSource: null`）。gRPC 侧只有「磁盘快照 + `NamingLoadCacheAtStart`」，没有 failover 开关文件机制。

**Fuzzy Watch**（`NamingRpcTransportClient.FuzzyWatchAsync`，`:261-286`）：

- `groupKeyPattern = "{ns}>>{groupPattern}>>{servicePattern}"`（ns 空 → `public`），`watchType="WATCH"`，`initializing=true`，`receivedGroupKeys`。
- 初始同步靠 `FuzzyInitializationTracker`：等推送里 `syncType`/`notifyType == "FINISH_FUZZY_WATCH_INIT_NOTIFY"` 收尾，最多等 **30s**（`FuzzyInitializationTracker.cs:16-29`；`NamingRpcTransportClient.cs:275-285`）。
- 推送形状兼容 `contexts[]` / `serviceKey`（按 `@@` 拆 3 段）/ 标准形状（`:388-413`、`:430-443`）。
- 取消用 `NamingFuzzyWatchCancelRequest`（TYPE 仍是 `NamingFuzzyWatchRequest`，`watchType=CANCEL_WATCH`）（`:312-327`；`NamingRpcModels.cs:336-349`）。

**后台更新循环**（`UpdateServiceInfoLoopAsync`，`:931-988`）：每 `UpdateIntervalMs = 10000`（硬编码）一次；`ConnectionId` 变化 → 持 `_registrationLock` 执行 `RedoAsync` + 重发所有 fuzzy watch；然后对所有已订阅服务发 `ServiceQueryRequest` 刷新（`:957-975`）。

### 3.9 心跳

| 通道 | 机制 | 依据 |
| --- | --- | --- |
| **gRPC（临时实例）** | **无实例级 beat**。实例与连接绑定，靠连接保活：`KeepAliveLoopAsync` 每 5000ms 检查一次，若 `DateTime.UtcNow - _lastActiveTime > 5000ms` 则发 `HealthCheckRequest`（unary）；失败或 `isSuccess != true` → `_connected = false` 触发重连。底层 HTTP/2 另有 `KeepAlivePingDelay=60s` / `KeepAlivePingTimeout=30s` | `NacosGrpcClient.cs:111, 639-694`；`NacosTransport.cs:21-25` |
| **gRPC（持久化实例）** | 走 `PersistentInstanceRequest`，**无心跳**（持久化实例由服务端管理） | `NamingRpcTransportClient.cs:120-157`；`NacosGrpcNamingService.cs:154-163` |
| **HTTP（临时实例）** | `BeatReactor`：1s tick 循环，对每个 `BeatInfo` 若 `now - LastBeatTime >= Period` 则 `SendBeatAsync`；`Period = instance.GetInstanceHeartBeatInterval()`，默认 **5000ms**，可由 metadata `preserved.heart.beat.interval` 覆盖 | `BeatReactor.cs:65-112, 35-53`；`Instance.cs:106-128`；`NacosConstants.cs:34-44` |
| **HTTP beat 请求** | `POST /v3/client/ns/instance`，参数 = 注册参数 + **`beat=true`**；响应按 v3 envelope 判定，被拒只记 warning 不抛 | `NacosNamingService.cs:742-774` |
| 注销时 | 仅在服务端确认成功（envelope code==0）后才 `RemoveBeatInfo` | `NacosNamingService.cs:250-255` |

**注意**：归档设计稿写的是「心跳用 `heartBeat=true` 查询参数 + BeatInfo JSON 表单字段」，实际实现是「`beat=true` 表单字段、无 BeatInfo JSON」。以代码为准。

### 3.10 重连 / 断线恢复策略

| 层次 | 机制 | 参数 | 依据 |
| --- | --- | --- | --- |
| 连接状态判定 | `_connected` 由以下事件置 false：unary `RpcException(Unavailable)`、`RpcException(DeadlineExceeded)`、`ErrorResponse.errorCode == 301`、接收循环异常/结束、keepalive 健康检查失败 | — | `NacosGrpcClient.cs:329, 345-368, 502-516, 676-692` |
| 重连循环 | `ReconnectLoopAsync`：`Task.Delay(3000)` → `if (!_connected) ConnectAsync()`，异常仅记 warning 后继续 | `ReconnectDelayMs = 3000`（硬编码） | `NacosGrpcClient.cs:121, 625-637` |
| 连接代次（generation） | 每次重连新建 `ConnectionGeneration`（独立 channel/stream/CTS/SetupAck），旧代次先 `CleanupConnectionAsync` 退役；`IsCurrent(generation)` 保证**退役代次的循环不能污染新连接状态** | 等待旧循环最多 2s | `NacosGrpcClient.cs:52-106, 375-378, 761-826` |
| 请求侧惰性重连 | `EnsureConnectedAsync()`：`!_connected` 时同步 `ConnectAsync` | — | `NacosGrpcClient.cs:743-754` |
| Naming 重放 | `NamingGrpcRedoService.RedoAsync`：重放实例注册（按 `Ephemeral` 选普通/持久化请求）、批量注册、订阅；**任一失败即抛异常并保留状态**（下次循环再试） | 由 `UpdateServiceInfoLoopAsync` 在 `ConnectionId` 变化时触发 | `NamingGrpcRedoService.cs:140-251`；`NacosGrpcNamingService.cs:946-954` |
| Naming 重放状态表 | `CacheRegisteredInstance` / `RemoveRegisteredInstance`（2.3.0 issue #12：部分注销只删自己的条目）/ `CacheBatchRegisteredInstances` / `CacheSubscribedService` / `IsSubscribed`（issue #11：缓存命中后仍能重新订阅） | — | `NamingGrpcRedoService.cs:42-131` |
| Config 重放 | `ListenConfigLoopAsync` 每 30s 重发全部 `ConfigBatchListenRequest`；`ConnectionId` 变化时重发全部 fuzzy watch | 30s / 30s | `NacosGrpcConfigService.cs:464-500` |
| AI 端点重放 | `NacosAiClient.RecoverEndpointsAsync`：每 3s 检查 `ConnectionId`，变化则重放所有 MCP 端点与 Agent 端点；`NacosException`/`RpcException` 保留状态下次再试 | 3s | `NacosAiClient.Recovery.cs:17-21, 71-95` |
| 服务端切换 | gRPC：顺序遍历 `ServerAddresses`，首个成功即用（**无健康记忆、无随机、无并发**）；HTTP：`ServerListManager` 记 healthy/unhealthy + round-robin | — | `NacosGrpcClient.cs:191-242`；`ServerListManager.cs:58-113` |

### 3.11 它面向的 Nacos 版本假设

| 检查项 | 结论 | 依据 |
| --- | --- | --- |
| 是否有版本探测 | **无**。`ServerCheckResponse` 只读 `connectionId`，版本字段被忽略 | `NacosGrpcClient.cs:417-422` |
| 是否有 2.x / 3.x 分支 | **无**。所有路径硬编码 `/v3/**`；旧 v1/v2 请求一律不发（Maintainer 全部抛异常） | `NamingApiPaths.cs:11-17`；`NacosConfigService.cs:34-35`；`NacosAdministrationService.cs:13`；`NacosMaintainerService.cs:13-171` |
| 是否有 3.2.4 与其他 3.x 的区分 | **无**。异常文案与注释硬编码 "Nacos 3.2.4" | `NacosConfigService.cs:131, 295`；`NacosNamingService.cs:704`；`SecurityProxy.cs:96-100` |
| 是否有能力协商（ability negotiation） | **名义上有类，实际未接线**：`ClientAbilityControlManager` / `AbilityKey` / `AbilityStatus` / `AbilityMode` 定义齐全（`src/RedNb.Nacos/Ability/*`），但 `src` 下除 Ability 目录外**无任何引用**；`ConnectionSetupRequest.Abilities`（`remoteAbility`）从未被赋值；`abilityTable` 恒为**空字典** | `NacosGrpcClient.cs:437-447`；`ConfigRpcModels.cs:403-420`；`ClientAbilityControlManager.cs:138` |
| 是否有 3.3.x 相关代码/文档 | **无**。全仓 `rg '3\.3'` 只命中测试里的 IP `3.3.3.3` 与章节号 | 全仓扫描 |
| 官方声明的支持范围 | 「2.x 不支持，其他 3.x 版本未经本次矩阵认证」 | `docs/CAPABILITIES.md:3`；`docs/TEST_REPORT.md` §8 |

### 3.12 Namespace / Tenant 语义不一致（SiNan 服务端必须兼容）

| 位置 | 空 `Namespace` 时发送的值 | 依据 |
| --- | --- | --- |
| gRPC Config（`tenant`） | **`null`** | `NacosGrpcConfigService.cs:806-809` |
| gRPC Naming（`namespace`） | **`"public"`** | `NacosGrpcNamingService.cs:1147-1153` |
| gRPC Config FuzzyWatch `groupKeyPattern` | **`"public"`** | `ConfigRpcTransportClient.cs:159` |
| gRPC Naming FuzzyWatch `groupKeyPattern` | **`"public"`** | `NamingRpcModels.cs:290, 346` |
| HTTP Config（`namespaceId`） | `null` | `NacosConfigService.cs:65`（`GetTenant()`） |
| HTTP Naming（`namespaceId`） | `null` | `NacosNamingService.cs:976-979` |
| gRPC AI（`namespaceId`） | `"public"` | `NacosGrpcAiService.cs:58` |

`docs/MIGRATION.md` 声称「默认命名空间统一为 public（配置接口的空 tenant 由服务器规范化）」——即**依赖服务端把 `null`/`""` 规范化成 public**。

---

## 4. 能力清单与缺口

### 4.1 Config

| API | gRPC（`NacosGrpcConfigService`） | HTTP（`NacosConfigService`） |
| --- | --- | --- |
| `GetConfigAsync` | ✅ `ConfigQueryRequest`（`:102-168`） | ✅ `GET /v3/client/cs/config`（`:53-118`） |
| `GetConfigAndSignListenerAsync` | ✅（`:170-176`） | ⚠️ 会因 `AddListenerAsync` 抛异常（`:120-126` → `:131`） |
| `AddListenerAsync` | ✅ `ConfigBatchListenRequest`（`:178-213`） | ❌ **`NotSupportedException`**（`:128-132`） |
| `RemoveListener` | ✅（`:215-234`） | ⚠️ 只删本地 listener manager，无网络动作（`:134-140`） |
| `PublishConfigAsync` | ✅（`:236-262`） | ✅ `POST /v3/admin/cs/config`（`:142-197`） |
| `PublishConfigCasAsync` | ✅ `casMd5`（`:264-290`） | ❌ `[Obsolete]` + `casMd5` 非空即抛（`:204-226`） |
| `RemoveConfigAsync` | ✅（`:292-313`） | ✅ `DELETE /v3/admin/cs/config`（`:231-271`） |
| `GetServerStatus` | ✅ `"UP"/"DOWN"`（`:315-318`） | ✅（`:273-276`） |
| `AddConfigFilter` | ✅（`:320-324`） | ✅（`:278-282`） |
| `FuzzyWatchAsync` / `WithGroupKeys` / `Cancel` | ✅（`:330-450`） | ❌ **`NotSupportedException`**（`:292-296`） |
| `tag` 查询 | ⚠️ 模型有 `tag` 字段，但服务层从不传（恒 `null`） | ❌ 无 |
| Beta / 灰度配置 | ❌ 仅反序列化 `isBeta` 字段（`ConfigRpcModels.cs:110-111`），无任何处理逻辑 | ❌ |
| 配置历史 / 克隆 / 导入导出 / 监听者查询 | ❌（Maintainer 全部 `NotSupportedException`，`NacosMaintainerService.cs:53-109, 91-95`） | ❌ |
| 配置本地快照（failover） | ✅ `{LocalAppData}/nacos/config/{CacheIdentity.For(options)}/{group}@@{dataId}`（`ConfigSnapshotStore.cs:13-78`） | ✅ `LocalConfigCache`（`snapshot/v2/<hash>`、`failover/v2/<hash>`） |
| 配置读取失败回退 | ✅ 回退本地快照；**但 401/403 不回退**（`:152`） | ✅ 同（`:89-98`） |

### 4.2 Naming

| API | gRPC（`NacosGrpcNamingService`） | HTTP（`NacosNamingService`） |
| --- | --- | --- |
| `RegisterInstanceAsync`（临时） | ✅ `InstanceRequest`（`:140-179`） | ✅ `POST /v3/client/ns/instance`（`:143-170`） |
| `RegisterInstanceAsync`（持久化） | ✅ `PersistentInstanceRequest`（`:154-163`） | ⚠️ 走同一 HTTP 端点 + `ephemeral=false`（`:143-170`） |
| `BatchRegisterInstanceAsync` | ✅ `BatchInstanceRequest`（`:181-210`） | ⚠️ **循环单个注册**（`:172-179`） |
| `BatchDeregisterInstanceAsync` | ⚠️ **逐个注销**（无批量协议，`:212-227`） | ⚠️ 循环单个（`:181-188`） |
| `DeregisterInstanceAsync` | ✅（`:271+`） | ✅ `DELETE`（`:231-262`） |
| `GetAllInstancesAsync` | ✅ `ServiceQueryRequest` + 本地缓存（`:357+`） | ✅ `GET /v3/client/ns/instance/list`（`:310-349`） |
| `SelectInstancesAsync` / `SelectOneHealthyInstanceAsync` | ✅ 本地过滤 + 随机权重（`:443-502`、`:1116+`） | ✅（`:393-447`、`:921+`） |
| `SubscribeAsync` / `UnsubscribeAsync` | ✅ `SubscribeServiceRequest` + 服务端推送（`:521-557`、`:627+`） | ⚠️ **10s 轮询，无服务端推送**（`:843-888`） |
| `SubscribeAsync(selector)` | ✅ 本地 selector 过滤（`:565-625`） | ✅ 本地过滤 |
| `GetServicesOfServerAsync` | ✅ `ServiceListRequest`（`:722+`） | ✅ `GET /v3/admin/ns/service/list`（`:625, 658`） |
| `GetSubscribeServicesAsync` | ✅（`:776+`） | ✅（`:664-675`） |
| `FuzzyWatchAsync` / `WithGroupKeys` / `Cancel` | ✅（`:816+`） | ❌ **`NotSupportedException`**（`:701-705`） |
| 临时实例心跳 | ✅ 连接保活 + `HealthCheckRequest`（无实例级 beat） | ✅ `BeatReactor` + `beat=true`（`:742-774`） |
| 断线重放（redo） | ✅ `NamingGrpcRedoService`（注册/批量/订阅） | ❌ 无 |
| 磁盘缓存 | ✅ `nacos/naming/v2/<identity>`（`NamingServiceInfoHolder.cs:31-38`） | ✅ `ServiceInfoHolder` |
| Failover reactor（开关文件） | ❌ **未接入** | ⚠️ 有类但**默认不传 data source**（`NacosNamingService.cs:54-78`） |
| 实例 metadata 批量更新 / 部分更新 | ❌（Maintainer 抛异常，`NacosMaintainerService.cs:161-169`） | ❌ |
| 服务/集群运维（列表、集群成员、Leader、节点状态） | ❌（`NacosMaintainerService.cs:111-151`） | ❌ |

### 4.3 AI Registry

| 能力 | 状态 | 通道 | 依据 |
| --- | --- | --- | --- |
| MCP server 元数据：查询 / 发布(创建+更新) / 删除 / 列表 / 版本 | ✅ | HTTP Console（`public` 空间限定） | `NacosAiService.cs:51, 101, 171, 315`；`NacosAiClient.cs:33-57` |
| MCP 订阅 / 退订 | ✅ **10s 轮询**（`PollingIntervalMs = 10000`），非推送 | HTTP Console | `NacosAiService.cs:55, 875`；`NacosAiClient.cs:47-53` |
| MCP 端点登记 / 注销（单个） | ✅ | gRPC `McpServerEndpointRequest` | `NacosGrpcAiService.cs:157-158, 183-184`；`NacosAiClient.cs:41-45` |
| MCP 端点断线重放 | ✅ | gRPC + 3s 恢复循环 | `NacosAiClient.Recovery.cs:22-39, 71-95` |
| MCP 导入校验 / 执行 | ✅ | HTTP Console | `NacosAiService.cs:365, 410` |
| MCP **独立 tool CRUD**（`GetMcpToolAsync` / `UpdateMcpToolAsync` / `DeleteMcpToolAsync` / `RefreshMcpToolAsync`） | ❌ **无对应 3.2.4 能力**（facade 仍路由到 HTTP，但服务端不提供） | — | `docs/AI_API_ROUTES.md`（标注「不支持独立 tool 操作」）；`docs/CAPABILITIES.md`；`NacosAiClient.cs:63-69` |
| MCP 列表 gRPC（`McpServerListRequest`） | ❌ 明确抛错 | — | `NacosGrpcAiService.cs:256` |
| A2A AgentCard：查询 / 发布 / 删除 / 列表 / 版本 | ✅ | HTTP Console（`public` 限定） | `NacosAiService.cs:52, 521, 577, 778, 826` |
| A2A 订阅 / 退订 | ✅ 10s 轮询 | HTTP Console | `NacosAiClient.cs:97-103` |
| A2A 端点登记（单个 / 批量）/ 注销 | ✅ | gRPC `AgentEndpointRequest` / `BatchAgentEndpointRequest` | `NacosGrpcAiService.cs:454-455, 514-515, 563-564`；`NacosAiClient.cs:85-95` |
| Prompt：查询 / 标签 / 搜索 / 列表 / 元数据 / 版本 / 草稿 / 提交审核 / 发布 / 强制发布 / 重拟 / 上下线 / 标签与描述与 bizTags / 删除 / 订阅 | ✅ | HTTP `{client,admin}/ai/prompt` | `NacosPromptService.cs:48-49, 101-604`；`NacosAiClient.cs:113-140` |
| Skill：搜索 / 列表 / 详情 / 元数据 / 版本 / ZIP 上传 / 草稿 / 审核 / 发布 / 强制发布 / 下载 ZIP / MD5 / 上下线 / 标签 / scope / 删除 / 订阅 | ✅ | HTTP `{client,admin}/ai/skills` | `NacosSkillService.cs:48-49, 103-540` |
| AgentSpec：搜索 / 列表 / 详情 / 元数据 / 版本 / manifest+AGENTS.md 上传 / 草稿 / 审核 / 发布 / 强制发布 / 资源保留 / 上下线 / 标签 / scope / 删除 / 订阅 | ✅ | HTTP `{client,admin}/ai/agentspecs` | `NacosAgentSpecService.cs:49-50, 102-574` |
| AI gRPC 推送监听（`McpServerNotification` / `AgentCardNotification`） | ⚠️ **实现在 `NacosGrpcAiService`，但推荐 facade `NacosAiClient` 的订阅方法全部路由到 HTTP**，该推送路径在默认用法下不会被使用 | gRPC 双向流 | `NacosGrpcAiService.cs:68, 688-754` vs `NacosAiClient.cs:47-53, 97-103` |
| AI 命名空间限制 | ⚠️ Console 操作在 3.2.4 **限定 public**，SDK 不做静默映射 | — | `docs/CAPABILITIES.md` 约束小节 |
| 审核流 | ⚠️ 默认 pipeline 可能要求审核；测试仅用 `ForcePublish`，SDK 不伪造审批成功 | — | `docs/CAPABILITIES.md` |

### 4.4 Lock / Administration / 其他

| 能力 | 状态 | 依据 |
| --- | --- | --- |
| 原生互斥锁 ACQUIRE / RELEASE（gRPC） | ✅ `LockOperationRequest` + `NACOS_LOCK` | `NacosGrpcLockService.cs:71-89`；`LockWireModels.cs:12-52` |
| 锁 `TryLockAsync(timeout)` | ✅ 客户端 100ms 轮询重试（**非服务端阻塞等待**） | `NacosGrpcLockService.cs:18-29` |
| 锁可重入 | ❌ `Reentrant=true` 抛 `NotSupportedException` | `NacosGrpcLockService.cs:35` |
| 锁 fencing token / 跨进程所有权 / 租约续期 / 自动重获 | ❌ 明确不做（本地 `_leases` 仅为客户端自检） | `NacosGrpcLockService.cs:11, 46, 61-62`；`docs/CAPABILITIES.md` |
| HTTP 锁 | ❌ 全部抛 `NotSupportedException` | `src/RedNb.Nacos.Http/Lock/NacosLockService.cs:8-14` |
| 命名空间 list / create / update / delete | ✅ v3 Admin | `NacosAdministrationService.cs:20-35` |
| 集群成员 / Leader / 节点状态 / 开关 / metrics / Prometheus / Raft | ❌ 全部 `NotSupportedException` | `NacosMaintainerService.cs:121-151` |
| 客户端连接列表 / 详情 / 订阅 / 发布 / 监听配置 | ❌ | `NacosMaintainerService.cs:31-45` |
| 配置 Beta / 灰度 | ❌ | `NacosMaintainerService.cs:13-29` |
| 配置历史 / 克隆 / 导入 / 导出 | ❌ | `NacosMaintainerService.cs:53-109` |
| 实例 metadata 批量更新 / 部分更新 | ❌ | `NacosMaintainerService.cs:161-169` |
| 健康检查（多组件 / 多节点 / Any-All / 并发与总预算 / 诊断） | ✅ | `NacosHealthCheck.cs:29-147`；`docs/HEALTH_TLS.md` |
| `IConfiguration` 热更新（含删除键、整配置删除、原子提交） | ✅ | `NacosConfigurationProvider.cs:39-120` |
| ASP.NET Core 自动注册 / 注销 | ✅（同步阻塞） | `NacosServiceRegistryExtensions.cs:26-92` |
| Metrics（Counter/Gauge/Histogram） | ✅ 进程内 `MetricsMonitor.Default` 单例 | `src/RedNb.Nacos/Monitor/MetricsMonitor.cs` |
| 配置加解密过滤器（AES） | ✅ `AesEncryptionConfigFilter` + `ConfigFilterChainManager` | `src/RedNb.Nacos/Config/Filter/*.cs` |

---

## 5. 对 Nacos 3.3.1 的风险评估

### 5.1 最关键的 5 个风险

| # | 风险 | 源码依据 | 为什么 3.2.4 → 3.3.1 容易命中 |
| --- | --- | --- | --- |
| **R1** | **无版本探测 + 全量硬编码 `/v3/**` 路径**：任何 3.3.1 的路径/参数重命名都会直接失败，且失败形态是 `NotFound`/`ServerError`，不会提示「版本不匹配」 | `NamingApiPaths.cs:11-17`；`NacosConfigService.cs:34-35`；`NacosAdministrationService.cs:13`；`SecurityProxy.cs:128`；`NacosHealthCheck.cs:64-65`；无任何版本判断（§3.11） | 3.x 小版本仍在演进 admin/console 路径；SDK 没有 fallback，也没有版本协商 |
| **R2** | **鉴权默认开启 + token 只走单一通道**：gRPC 把 JWT 放 `metadata.headers["accessToken"]`，HTTP 放 `accessToken` header；若 3.3.1 改用 `Authorization: Bearer`、或要求 gRPC call metadata、或收紧 token TTL，SDK 全部失效且无配置开关 | `NacosGrpcClient.cs:730-738`；`NacosHttpClientBase.cs:437-444`；`SecurityProxy.cs:76-86`（`TokenRefreshWindow=120000ms` 硬编码）；`SecurityProxy.cs:96-100`（AK/SK 硬拒） | 鉴权是 3.x 变化最频繁的子系统；SDK 只有一个登录端点、一种携带方式、无 401 自动重登 |
| **R3** | **proto 契约极窄且字段号/形状被写死**：`Payload{metadata=2, body=3}`、`Metadata{type=3, clientIp=8, headers=7}`、无 package、`Any.type_url` 恒空、`abilityTable` 恒空字典、必须回 `SetupAckRequest` | `Protos/nacos_grpc.proto:9-17, 22-37`；`NacosGrpcClient.cs:42-47, 437-461, 712-728` | 3.3.1 若给 `Payload`/`Metadata` 加字段、改 `SetupAck` 语义、或要求 `abilities.remoteAbility`/`type_url`，客户端会静默失败（"Unknown payload type"、连接永不 ready） |
| **R4** | **Fuzzy Watch 依赖 3.2.4 特定协议形状**：`groupKeyPattern` 拼接格式、`watchType` 枚举、初始同步靠 `FINISH_FUZZY_WATCH_INIT_NOTIFY` + `contexts[]`/`groupKey`/`serviceKey` 三种形状的启发式解析 | `ConfigRpcModels.cs:314-338`；`NamingRpcModels.cs:279-349`；`ConfigRpcTransportClient.cs:148-185, 233-285`；`NamingRpcTransportClient.cs:261-286, 388-443`；`FuzzyInitializationTracker.cs:16-29` | 3.3.1 若改 `groupKeyPattern` 分隔符、`watchType` 取值或 init-notify 收尾信号，fuzzy watch 会「订阅成功但永远收不到初始列表」或 30s 超时返回空集 |
| **R5** | **HTTP 心跳参数名与 v3 规范可能不一致**：实现用表单字段 `beat=true`，而 v3 OpenAPI 与归档设计稿用 `heartBeat=true` | `NacosNamingService.cs:742-754`（`parameters["beat"] = "true"`）；对比 `docs/archive/.../2026-09-10-nacos-v3-migration-design.md:157-163` | 若 3.3.1 只认 `heartBeat`，HTTP 通道的临时实例会在服务端超时后被摘除，而 SDK 只记 warning（`NacosNamingService.cs:756-764`），**故障静默** |

### 5.2 其他值得关注的 3.3.1 风险点

| # | 风险 | 依据 |
| --- | --- | --- |
| R6 | **Naming 命名空间硬编码 `"public"`、Config 硬编码 `null`**，依赖服务端规范化；若 3.3.1 严格区分 `null` 与 `"public"`，会出现「注册到 public 但配置读写到另一个空间」 | `NacosGrpcNamingService.cs:1147-1153` vs `NacosGrpcConfigService.cs:806-809`（§3.12） |
| R7 | **module label 硬编码**（`config` / `naming` / `lock`），服务端若改 label 语义或新增校验，注册会被拒 | `NacosGrpcClient.cs:128-134, 441-445`；`NacosGrpcAiService.cs:41-45` |
| R8 | **`ServiceQueryRequest.udpPort` 恒为 0**（2.x 时代字段）；若 3.3.1 校验或移除该字段会有偏差 | `NamingRpcModels.cs:155-156`；`NamingRpcTransportClient.cs:169-176`（从不设置） |
| R9 | **`resultCode == 200` 判定成功**（不是 0）；若 3.3.1 统一为 0 或改 `success` 语义，所有 Config/Naming 响应会被判失败 | `ConfigRpcModels.cs:63`；`NamingRpcModels.cs:69`；`NacosGrpcAiWireModels.cs:97-114` |
| R10 | **`ErrorResponse.errorCode == 301` → 标记断开**；若 3.3.1 改用其他错误码表达连接失效，客户端会一直重试无效连接 | `NacosGrpcClient.cs:325-332` |
| R11 | **HTTP 重试次数 = 服务器数**（与 `RetryCount` 无关），多节点时失败会被放大 | `NacosHttpClientBase.cs:202, 310`；`NacosClientOptions.cs:87` |
| R12 | **`RetryCount` / `EnableGrpc` / `EnableLogging` / `AppName` / `ClusterName` / `Endpoint` 是死配置**（无读取点），照抄这些选项名会得到「配了没效果」 | §2.3 表格 |
| R13 | **gRPC 服务器列表无健康记忆、无并发、无随机**，多节点集群下会长期钉在第一个可用节点；节点恢复后不会回切 | `NacosGrpcClient.cs:191-242` |
| R14 | **命名订阅回调同步阻塞推送接收循环与 ACK**，3.3.1 若加强 ACK 超时判定会暴露 | `NacosGrpcClient.cs:546-563`；`NacosGrpcNamingService.cs:990-1048` |
| R15 | **`GetGrpcAddress` 只识别单冒号**，IPv6 / 带 scheme 地址原样返回（会被当 gRPC 地址） | `NacosClientOptions.cs:227-235` |
| R16 | **磁盘缓存文件名仅替换 `@@ / \ :`**，含 `_` 的 group/service 名仍可能碰撞；跨版本缓存目录已变（`nacos/naming/v2`），旧缓存不迁移 | `NamingServiceInfoHolder.cs:341-348`；`docs/HEALTH_TLS.md` |
| R17 | **`weight` 用 `double.ToString()`（当前区域性）**，非不变文化环境下可能发出 `0,5` 这类非法小数 | `NacosNamingService.cs:956` |
| R18 | **AI 订阅是 10s 轮询**（不是推送），3.3.1 若调整 Console API 频率/分页语义会影响时序 | `NacosAiService.cs:55, 875`；`NacosPromptService.cs:50` |
| R19 | **能力协商未接线**（`abilityTable` 恒空、`abilities` 恒 null），若 3.3.1 要求客户端声明能力才启用某特性，会静默降级 | `NacosGrpcClient.cs:437-447`；`ConfigRpcModels.cs:403-420` |
| R20 | **原生锁要求 `resultCode == 200`**，且 `lockType` 仅在 `instance.LockType == "nacos"` 时映射为 `NACOS_LOCK` | `NacosGrpcLockService.cs:80, 86-88` |

### 5.3 主 agent 实测 checklist（逐条可执行）

**A. 连接与握手**

1. 用 `NacosGrpcFactory.CreateConfigServiceAsync` 连接 3.3.1，验证 `ServerCheckRequest` 返回的 `connectionId` 非空（`NacosGrpcClient.cs:404-423`）。
2. 验证服务端在收到 `ConnectionSetupRequest{clientVersion, tenant, labels{source=sdk,module=config}, abilityTable={}}` 后**必须**推送 `SetupAckRequest`；若 3s 内没有，客户端会抛 `NacosException(ClientDisconnect, "Nacos did not acknowledge the gRPC connection setup")`（`NacosGrpcClient.cs:437-461`）。
3. 抓包确认线上全名是 `/Request/request` 与 `/BiRequestStream/requestBiStream`（**无 package 前缀**），且业务请求确实走 unary（`nacos_grpc.proto:9-13`；`NacosGrpcClient.cs:42-47`）。
4. 验证 `Payload.body` 的 `Any.type_url` 为空时服务端仍能按 `metadata.type` 正确分派（`NacosGrpcClient.cs:724-727`）。
5. 验证 `metadata.headers` 中的 `connectionId` / `clientId` / `accessToken` 被服务端接受（`NacosGrpcClient.cs:718-738`）。
6. 验证 `module=naming` 与 `module=config` 两条独立连接都能建立；用 `module=config` 的连接注册实例应被拒（`NacosGrpcClient.cs:128-134`）。

**B. 鉴权**

7. `POST {base}/v3/auth/user/login`（form `username`/`password`）在 3.3.1 上返回 200 且 body 含 `accessToken` + `tokenTtl`（`SecurityProxy.cs:128-149`）。
8. 在鉴权开启下，验证 gRPC 的 `metadata.headers["accessToken"]`（**payload 内**，非 gRPC call metadata）被接受（`NacosGrpcClient.cs:730-738`）。
9. 在鉴权开启下，验证 HTTP 的 `accessToken` **请求头**被接受（`NacosHttpClientBase.cs:437-444`）。
10. 验证 401/403 时：Config 读取**不回退本地快照**而是抛 `NoRight`（`NacosGrpcConfigService.cs:152`；`NacosConfigService.cs:89-98`）。
11. 验证 token 过期后自动重登：`tokenTtl` 缩短到 < 120s 时 `TokenRefreshWindow` 逻辑是否仍能工作（`SecurityProxy.cs:28, 76-86`）——若 3.3.1 返回的 `tokenTtl` 语义变化（毫秒 vs 秒）会直接破坏。
12. 确认 3.3.1 是否仍**不提供** AK/SK 登录（SDK 会抛 `NotSupportedException`，`SecurityProxy.cs:99-100`）。

**C. Config**

13. `ConfigQueryRequest{dataId, group, tenant=null, tag=null}` 在 public 空间返回正确 `content`/`md5`/`contentType`/`lastModified`（`ConfigRpcModels.cs:73-115`）。
14. `ConfigPublishRequest` 成功时响应的 `success==true` **或** `resultCode==200`（两者之一即可，`ConfigRpcModels.cs:63`）。
15. CAS：`casMd5` 正确 → 成功；旧 md5 → 被拒且**不覆盖**内容（`ConfigRpcTransportClient.cs:68-88`；`TEST_REPORT.md` §4）。
16. `ConfigBatchListenRequest{listen:true, configListenContexts:[{dataId,group,tenant,md5}]}` 返回 `changedConfigs`，并验证客户端会消费它（`NacosGrpcConfigService.cs:502-533`）。
17. 服务端推送 `ConfigChangeNotifyRequest`（`contentPush=true` + `content` + `md5`）时，客户端**不再回查**且仅在 md5 变化时回调（`NacosGrpcConfigService.cs:548-602`）。
18. 服务端推送 `contentPush=false` 时，客户端发 `ConfigQueryRequest` 回查（`NacosGrpcConfigService.cs:561-565`）。
19. 配置被外部删除 → 推送后客户端收到一次 `content=null` 的通知且本地快照被清（`NacosGrpcConfigService.cs:604-619`）。
20. 验证 30s 全量重注册 `ConfigBatchListenRequest` 在 3.3.1 上是幂等的（`NacosGrpcConfigService.cs:464-500`）。
21. Config Fuzzy Watch：`ConfigFuzzyWatchRequest{watchType="WATCH", groupKeyPattern="public>><groupPattern>><dataIdPattern>", receivedGroupKeys=[], initializing=true}` 能收到初始同步，并在 `syncType`/`notifyType == "FINISH_FUZZY_WATCH_INIT_NOTIFY"` 时收尾（`ConfigRpcModels.cs:314-338`；`FuzzyInitializationTracker.cs:16-29`）。
22. 验证 3.3.1 是否仍发送 `ConfigFuzzyWatchChangeNotifyRequest` 与 `ConfigFuzzyWatchSyncRequest` 两种 type（客户端两种都认，`ConfigRpcTransportClient.cs:193-202`）。
23. 验证 `changedType` 取值仍是 `ADD_CONFIG` / `DELETE_CONFIG`（`ConfigFuzzyWatchChangeNotifyRequest` 注释 `:369`；`NacosGrpcConfigService.cs:690-697`）。
24. 验证 HTTP `GET /nacos/v3/client/cs/config?dataId&groupName&namespaceId` 与 `POST/DELETE /nacos/v3/admin/cs/config` 在 3.3.1 上仍有效（`NacosConfigService.cs:34-35`）。
25. 验证 HTTP CAS 仍被服务端忽略（SDK 已标 Obsolete 并抛异常，`NacosConfigService.cs:204-226`）。

**D. Naming**

26. `InstanceRequest{namespace="public", serviceName, groupName, type="registerInstance", instance{ip,port,weight,healthy,enabled,ephemeral,clusterName,metadata}}` 注册成功（`NamingRpcModels.cs:79-94, 418-461`）。
27. `type="deregisterInstance"` 注销成功；`BatchInstanceRequest{type="batchRegisterInstance", instances[]}` 批量注册成功（`NamingRpcModels.cs:107-122`）。
28. `PersistentInstanceRequest`（`ephemeral=false`）注册成功且**不需要心跳**（`NamingRpcModels.cs:394-409`；`NamingRpcTransportClient.cs:120-157`）。
29. `SubscribeServiceRequest{subscribe:true}` 订阅成功，且服务端推送 `NotifySubscriberRequest{serviceName, groupName, serviceInfo}`（`NamingRpcModels.cs:177-203, 250-262`）。
30. 验证推送 type 精确匹配 `NotifySubscriberRequest`；若 3.3.1 改名，客户端只靠 `Contains("NotifySubscriber")||Contains("ServiceChanged")` 兜底（`NamingRpcTransportClient.cs:347-361`）。
31. `SubscribeServiceRequest{subscribe:false}` 退订后，服务端**不再**推送（客户端依赖 `IsSubscribed` 判断，`NamingGrpcRedoService.cs:130-131`）。
32. 断线重放：重启服务端后，验证实例注册与订阅被 `RedoAsync` 恢复（`NamingGrpcRedoService.cs:140-251`；`NacosGrpcNamingService.cs:946-954`）。
33. Naming Fuzzy Watch：`groupKeyPattern="{ns}>>{groupPattern}>>{servicePattern}"`、`watchType="WATCH"`、`initializing=true`；取消用**同一 type** + `watchType="CANCEL_WATCH"`（`NamingRpcModels.cs:279-349`）。
34. 验证初始同步收尾信号仍是 `FINISH_FUZZY_WATCH_INIT_NOTIFY`，且 `serviceKey` 仍是 `ns@@group@@service` 三段（`NamingRpcTransportClient.cs:280-282, 430-443`）。
35. HTTP 注册：`POST /nacos/v3/client/ns/instance`（form 参数见 §3.6 表）在 3.3.1 上成功，且 v3 envelope `code==0`（`NacosNamingService.cs:143-170`）。
36. **重点**：HTTP 心跳表单字段 `beat=true` 在 3.3.1 是否被接受；**同时**验证 `heartBeat=true` 是否才是正确参数名（`NacosNamingService.cs:742-754` vs 归档设计稿 `:157-163`）。若 `beat` 被忽略，临时实例会在服务端超时后被摘除且 SDK 只记 warning。
37. HTTP 实例列表：验证参数名必须是 `clusterName`（单数）；发 `clusters` 会被 3.2.4 静默忽略并返回全部集群——在 3.3.1 上复核（`NacosNamingService.cs:790-793`）。
38. HTTP 服务列表 `GET /nacos/v3/admin/ns/service/list` 在 3.3.1 上是否仍存在（归档设计稿写的是 `/nacos/v3/console/ns/service/list`，实际代码用 admin 路径，`NamingApiPaths.cs:17`）。
39. 验证 `ServiceListRequest{groupName, pageNo, pageSize, selector}` 与响应 `{count, serviceNames[]}` 形状未变（`NamingRpcModels.cs:212-241`）。

**E. AI Registry / Lock / 管理**

40. MCP/A2A 元数据 CRUD 在 **console 端口（8080、无 `/nacos` 前缀）** 上仍可用，且仍限定 `public` 空间（`NacosAiService.cs:51-52, 62-73`）。
41. Prompt/Skill/AgentSpec 在 **API 端口（8848、含 `/nacos`）** 的 `{client,admin}/ai/...` 路径仍可用（`NacosPromptService.cs:48-49` 等）。
42. MCP 端点登记 `McpServerEndpointRequest{namespaceId, mcpName, address, port, version, type="register"}` 与 Agent 端点 `AgentEndpointRequest` / `BatchAgentEndpointRequest` 在 3.3.1 上成功（`NacosGrpcAiService.cs:157, 454, 514`）。
43. 验证 AI 批量端点响应仍带 `success` + `resultCode==200`（`NacosGrpcAiWireModels.cs:97-121`）。
44. 确认 3.3.1 是否仍**没有**独立 MCP tool CRUD（SDK 侧标注不支持，`docs/AI_API_ROUTES.md`）。
45. 原生锁：`LockOperationRequest{lockOperationEnum="ACQUIRE"/"RELEASE", lockInstance{key, expiredTime, lockType="NACOS_LOCK", params}}` 成功，且响应 `resultCode==200`（`NacosGrpcLockService.cs:71-89`）。
46. 验证两个独立客户端竞争同一 key：仅一个成功；**未持有者不能通过 SDK 释放**（本地 lease 校验，`NacosGrpcLockService.cs:61-62`）。
47. 命名空间：`GET /nacos/v3/admin/core/namespace/list` + `POST/PUT/DELETE /nacos/v3/admin/core/namespace`（参数 `namespaceId`/`namespaceName`/`namespaceDesc`）在 3.3.1 上可用（`NacosAdministrationService.cs:13-40`）。
48. 健康探测：`GET {base}/v3/admin/core/state/readiness` 与 `GET {console}/v3/console/health/readiness` 在 3.3.1 上返回 200（`NacosHealthCheck.cs:61-65`）。

**F. 稳定性 / 行为**

49. 服务端重启后，**原客户端不发任何主动业务请求**，验证 Config 监听、Naming 注册/订阅、MCP 端点都自动恢复（`ConnectionRecoveryTests` 覆盖的场景，`TEST_REPORT.md` §4）。
50. 验证命名订阅回调耗时 >1s 时是否导致推送 ACK 延迟（`NacosGrpcClient.cs:546-563`）。
51. 在非英语区域性（如 `de-DE`）下验证 HTTP 注册的 `weight` 序列化（`NacosNamingService.cs:956`）。
52. 验证 3.3.1 集群多节点下，gRPC 客户端会钉在第一个可用节点且节点恢复后不回切（`NacosGrpcClient.cs:191-242`）。

---

## 6. .NET 11 兼容性静态评估

| 项 | 结论 | 依据 |
| --- | --- | --- |
| **TFM** | 6 个包全部只有 `net8.0;net10.0`，**无 netstandard、无 net11.0** | 各 csproj（§1.3） |
| **在 net11.0 项目中消费** | 可行但**只能用 `net10.0` 资产**（NuGet 按 TFM 兼容选取）。SDK 没有针对 .NET 11 编译/分析，也没有 net11 专用优化 | 推断（基于 TFM 兼容规则）；**未验证** |
| **仓库自身构建** | `global.json` 锁 `10.0.100` + `rollForward: latestFeature`。`latestFeature` 只在**同一 major.minor** 内滚动 feature band，**不会**滚动到 11.0.x。**只装 .NET 11 SDK 时 `dotnet restore/build` 会因找不到 SDK 10 失败** | `global.json:3-4` |
| **若要加 net11.0 TFM** | `Directory.Packages.props` 中所有 `PackageVersion` 都带 `Condition="'$(TargetFramework)' == 'net8.0'"` / `'net10.0'`，新增 `net11.0` 会因缺少版本定义而 CPM 报错；`Microsoft.Extensions.*` 需要新增 11.x 版本条目 | `Directory.Packages.props:10-45` |
| **已废弃 API** | `new X509Certificate2(byte[], ...)`（SYSLIB0057，.NET 9+ 废弃）**仅在 `#if NET8_0` 分支使用**；net10.0 走 `X509CertificateLoader.LoadPkcs12`（.NET 9+）。→ 现有 TFM 下无废弃 API 警告；迁到 net11.0 时该 `#if` 需保持或删除 | `src/RedNb.Nacos/Utils/NacosTransport.cs:74-87` |
| **较新 API 的最低版本要求** | `SslStreamCertificateContext.Create`（.NET 8+）、`X509ChainTrustMode.CustomRootTrust`（.NET 7+）、`SocketsHttpHandler.EnableMultipleHttp2Connections`（.NET 6+）、`CancellationTokenSource.CancelAsync`（.NET 8+）、`Random.Shared`、`Convert.ToHexString`、`SHA256.HashData` —— 均在 net8.0 可用，net11.0 无风险 | `NacosTransport.cs:37-62`；`NacosGrpcClient.cs:774, 849`；`CacheIdentity.cs:21` |
| **native / unsafe 依赖** | **无**。`src` 全量扫描无 `unsafe`、`DllImport`、`LibraryImport`、`Marshal.`、`stackalloc`、`Fixed(` | 全仓 `rg` 无命中 |
| **反射密集代码** | 仅 `NacosJsonResolver`（`Type.Assembly.GetName()`、`Type.IsGenericType`、`GetGenericArguments()` —— 只读类型元数据，不访问成员，trimming 安全）与 `JsonObjectConverters`（纯 `Utf8JsonReader/Writer`，无反射）。**唯一受 trimming 影响的路径是 `JsonSerializerOptions.Default.TypeInfoResolver` 反射回退**，已用 `RuntimeFeature.IsDynamicCodeSupported` + `JsonSerializer.IsReflectionEnabledByDefault` 双重门控并带 `IL2026`/`IL3050` 抑制 | `NacosJsonResolver.cs:13-53`；`JsonObjectConverters.cs:13-45` |
| **AOT/trim 标记** | 5 个实现包 `IsAotCompatible=true` + `IsTrimmable=true`；`All` 无（纯依赖包） | 各 csproj |
| **第三方库的 .NET 11 兼容性** | `Grpc.Net.Client 2.76.0`、`Google.Protobuf 3.33.3`、`YamlDotNet 16.3.0`、`Microsoft.Extensions.* 10.0.x` —— 均为支持 net8.0+ 的版本，在 net11.0 运行时上应可加载；**未做实测** | `Directory.Packages.props:10-45` |
| **源码级语言特性** | `LangVersion=latest` + `Nullable=enable` + `ImplicitUsings=enable`。在 .NET 11 SDK 下 `latest` 会解析为更高 C# 版本，理论上不会破坏现有源码，但**新编译器可能引入新的分析器警告**（仓库自述「全量构建仍有 XML 文档缺失和旧接口 Obsolete 等编译警告」） | `Directory.Build.props:3-5`；`docs/TEST_REPORT.md` §6 |
| **潜在 net11 行为差异（未验证）** | ① `System.Text.Json` 默认行为/源生成器版本变化可能影响 `ObjectValueConverter` 的数值语义（2.1.0 曾专门修过数值精度）；② `SocketsHttpHandler` HTTP/2 与 TLS 默认值变化可能影响 gRPC 握手；③ `X509Chain` 自定义根信任行为可能变化 | 推断，**未验证** |

**建议（给主 agent）**：

1. 不要指望在只装 .NET 11 SDK 的机器上直接构建该仓库 —— 需要 SDK 10（`global.json` 限制）。
2. 在 net11.0 测试项目里**以 NuGet 包方式**引用聚合包，验证实际解析到 `net10.0` 资产并能跑通 gRPC/HTTP 全链路。**注意版本可用性**：本地源码是 2.3.0，但 `CHANGELOG.md` 把 2.3.0 标为「待发布」，NuGet 上已发布的是 **2.2.0**（`docs/RELEASE_2.3.0.md` 自述基线为「已发布 NuGet 2.2.0」）。若要用 2.3.0 的行为（如订阅恢复、集群级缓存隔离、PEM CA/mTLS），必须从本地源码 `dotnet pack` 后用本地源，**不要假设 nuget.org 上有 2.3.0**。
3. 若需要 net11.0 原生资产，必须 fork 并同时改 `global.json`、`Directory.Packages.props`（补 11.x 版本）与各 csproj 的 `TargetFrameworks`。

---

## 7. 未解决问题 / 待验证项

1. **所有 3.3.1 相关结论都是静态推断**。本调研未运行任何 Nacos 实例、未执行 dotnet 构建、未做抓包。§5.3 的 52 条 checklist 是待执行项，不是已验证结论。
2. **Nacos 3.3.1 的实际变更内容未在本地可得**：仓库内没有任何 3.3.x 资料（`rg '3\.3'` 仅命中测试 IP 与章节号）。§5 的风险排序基于「3.x 小版本仍在演进 + SDK 零版本自适应」这一结构性判断，**具体哪条会真的断，需要实测确认**。
3. **`beat` vs `heartBeat` 心跳参数名**（R5）无法从源码单独判定哪个是 3.3.1 的正确值 —— 必须实测（checklist #36）。
4. **`abilityTable` 空字典是否仍能换来 `SetupAckRequest`**：源码注释称 3.2.4 上「非 null 即回 ack」，但这是对 3.2.4 的观察，3.3.1 未验证（checklist #2）。
5. **`Any.type_url` 为空是否被 3.3.1 接受**：3.2.4 接受（服务端按 `metadata.type` 分派），3.3.1 未验证（checklist #4）。
6. **`ClientAbilityControlManager` / `AbilityKey` 是否为彻底的死代码**：已确认 `src` 下除 `Ability/` 目录外无引用，但**未检查 tests/samples 是否引用**（不影响运行时结论）。
7. **AI gRPC 推送订阅路径（`McpServerNotification` / `AgentCardNotification`）在默认 facade 下不会被使用**（`NacosAiClient` 订阅全走 HTTP 轮询）。若 SiNan 侧要验证该推送通道，需要**直接构造 `NacosGrpcAiService`**，而不是用 `NacosAiClient` / `AddNacosAi`。
8. **`NamingFailoverReactor` / `DiskNamingFailoverDataSource` 默认未接线**（HTTP 工厂不传 data source；gRPC 完全不用）。因此「failover 文件」能力在默认用法下**不生效**，只有 `NamingLoadCacheAtStart` + 磁盘快照生效。
9. **`RetryCount` / `EnableGrpc` / `EnableLogging` / `AppName` / `ClusterName` / `Endpoint` 六个选项是死配置**（`src` 下无读取点）。若 SiNan 的测试客户端配置依赖这些选项，会得到「配了没效果」的假象。
10. **未逐行阅读的文件**（结论中未引用其细节）：`src/RedNb.Nacos.Grpc/Administration/NacosGrpcMaintainerService.cs`（138 行）、`src/RedNb.Nacos.Http/Ai/AiListenerManager.cs`、`src/RedNb.Nacos.Http/Config/ConfigListenerManager.cs`、`src/RedNb.Nacos.Http/Config/FuzzyWatchManager.cs`、`src/RedNb.Nacos.Http/Config/LocalConfigCache.cs`、`src/RedNb.Nacos.Http/Naming/ServiceInfoHolder.cs`、`src/RedNb.Nacos.Http/Naming/InstancesChangeNotifier.cs`、`src/RedNb.Nacos/Failover/*`（部分）、`src/RedNb.Nacos/Monitor/*`、`src/RedNb.Nacos/Ability/*`（部分）、`src/RedNb.Nacos/Ai/Utils/AgentIdCodec.cs`。这些不影响 §3 协议结论与 §4 能力清单的主干判断。
11. **测试工程未逐一阅读**：`tests/` 下 6 个项目（Tests / Http.Tests / Grpc.Tests / IntegrationTests / Sample.AI.Tests / Sample.AppHost.Tests）。§5.3 checklist 参考了 `tests/RedNb.Nacos.IntegrationTests/*.cs` 的文件名（`ConfigContractTests`、`ConfigListenerPushTests`、`ConnectionRecoveryTests`、`FuzzyWatchTests`、`NamingSubscribePushTests`、`LockIntegrationTests`、`HealthDiagnosticsIntegrationTests`、`AdministrationTests`、`AiFacadeTests`、`AiRegistryLifecycleTests`），但**未阅读其断言内容**。
12. **文档与代码不一致处**（以代码为准）：归档设计稿声称 Config 全走双向流、心跳用 `heartBeat=true`、服务列表用 `/nacos/v3/console/ns/service/list` —— 三项均与最终实现不同（见 §1.2 末行、§3.6、§3.9）。**不要把 `docs/archive/**` 当作协议依据。**
