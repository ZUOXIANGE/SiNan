# RedNb.Nacos 2.3.0 对 Nacos 3.3.1 的实测兼容性报告

## 1. 结论（先说结果）

**RedNb.Nacos 2.3.0 可以在 .NET 11 上构建并运行，且能完整驱动真实 Nacos 3.3.1（默认鉴权开启）完成 Config 与 Naming 的核心流程**：
15 项通过、0 项失败、2 项信息项（见 `docs/research/verification/rednb-nacos-3.3.1-results.json`）。
因此它可以作为 SiNan 的 **Nacos 测试客户端**；但存在若干能力缺口与差异，**不得**作为 SiNan 服务端实现依赖。

## 2. 测试环境（固定基线）

| 项 | 值 |
| --- | --- |
| Nacos 镜像 | `nacos/nacos-server:v3.3.1` |
| 镜像 digest | `sha256:f37c5f42e99156229e765d9881c12f41af6d6bbf0a61b1ff69357658879c1cd8` |
| Nacos git tag / commit | `3.3.1` / `a82b95acd29f0a69c6701b4c7d9e68d423c58458` |
| 运行模式 | standalone（内嵌 Derby），**鉴权默认全开** |
| 端口映射 | API `18848→8848`、gRPC `19848→9848`、Console `18080→8080` |
| SDK | `RedNb.Nacos` / `.Grpc` / `.Http` **2.3.0**（git tag `v2.3.0`，commit `124c2a24bfe98de09fc3cb00a857b682ef491f94`） |
| 客户端运行时 | .NET **11.0.1**（probe TFM `net11.0`；SDK 资产 TFM `net10.0`） |
| 探针工程 | `tests/verification/rednb-nacos-probe` |
| 环境 compose | `deploy/compose/nacos-3.3.1.yml` |

复现步骤：

```powershell
docker compose -f deploy/compose/nacos-3.3.1.yml up -d
# 首次需要创建管理员（3.3.1 不预置用户）
curl -X POST "http://127.0.0.1:18848/nacos/v3/auth/user/admin" -d "password=nacos"
$env:NACOS_SERVER='127.0.0.1:18848'; $env:NACOS_CONSOLE='127.0.0.1:18080'
dotnet run --project tests/verification/rednb-nacos-probe -c Release -- docs/research/verification/rednb-nacos-3.3.1-results.json
# 可选：验证断线重连
$env:PROBE_RESTART_CONTAINER='sinan-verify-nacos'
```

## 3. 逐项结果

| 步骤 | 结果 | 证据摘要 |
| --- | --- | --- |
| environment | PASS | runtime=.NET 11.0.1；sdk=RedNb.Nacos 2.3.0；sdkAssetTFM=net10.0；probeTFM=net11.0 |
| auth_anonymous_rejected | PASS | 匿名访问被拒：`Code: 401, Message: User not found!` |
| auth_wrong_password_rejected | PASS | 错误口令登录失败 |
| grpc_connect | PASS | configStatus=UP，namingStatus=UP |
| config_publish_and_get | PASS | 发布后读后写 **124ms 收敛** |
| config_get_missing_returns_null | PASS | 不存在的 dataId 返回 null |
| config_listener_push | PASS | 发布后 **138ms** 收到推送；回调含 md5；`type=text`（发布时用 properties） |
| config_delete_notify | PASS | 删除推送 **80ms**；回调 `content=null`；删除后读取为 null |
| naming_register_and_query | PASS | 临时实例注册成功；`ephemeral=True, healthy=True, weight=1, cluster=DEFAULT` |
| naming_subscribe_push | PASS | 订阅推送 **559ms**，`added=1` |
| naming_deregister_push | PASS | 注销推送 **554ms**，`removed=1`，列表不再包含该实例 |
| naming_persistent_on_ephemeral_service | INFO | 服务端拒绝：`errCode: 400 ... is ephemeral service, can't register persistent instance` |
| naming_persistent_instance | PASS | 独立服务上注册成功；`ephemeral=False`，**`healthy=False`** |
| http_client_config | PASS | HTTP 发布+读取 **135ms** 收敛；**HTTP 监听抛 `NotSupportedException`** |
| grpc_connection_evidence | INFO | 集群节点接口 200；v3 客户端配置接口对缺失资源返回 `code:20004`；Prometheus 存在 `grpc_server_executor{type="grpcSdkServer"}` 流量 |
| reconnect_after_restart | PASS | 容器重启后：配置监听 **11.9s** 恢复；命名订阅 **5ms** 恢复 |
| cleanup | PASS | 实例/配置/监听清理完成 |

## 4. 能力矩阵（已实现 / 已验证 / 部分支持 / 未验证 / 不支持 / 存在差异）

| 能力 | 状态 | 说明 |
| --- | --- | --- |
| SDK 在 .NET 11 构建与运行 | **已验证** | net10.0 资产被 net11.0 项目消费，0 警告 |
| 用户名/密码登录 + token | **已验证** | 登录走 `POST /v3/auth/user/login`；token 放 gRPC payload `metadata.headers["accessToken"]` |
| gRPC unary `/Request/request` + 双向流 | **已验证** | 业务请求全走 unary；双向流承载连接建立与推送/ACK |
| Config 查询/发布/删除 | **已验证** | 含读后写收敛窗口 |
| Config 监听与变更推送 | **已验证** | 推送 + 删除通知 |
| Config CAS（`casMd5`） | **未验证** | 接口存在（`PublishConfigCasAsync`），本轮未测 |
| Naming 注册/注销/查询 | **已验证** | 临时实例 |
| Naming 订阅与实例变更推送 | **已验证** | 含 added/removed |
| 持久实例 | **已验证（有限）** | 需独立服务；注册后 `healthy=false`；心跳/健康检查未验证 |
| 断线重连与订阅恢复 | **已验证** | 容器重启场景 |
| HTTP 客户端（配置读写） | **已验证** | 但**不支持监听**（`NotSupportedException`） |
| HTTP 心跳 | **存在差异** | 服务端参数为 `heartBeat`，RedNb 使用 `beat`（风险，未实测） |
| Fuzzy Watch（Config/Naming） | **未验证** | 3.0+ 能力，RedNb 已实现但依赖 3.2.4 特定形状 |
| AK/SK 鉴权 | **不支持** | SDK 明确抛 `NotSupportedException`（默认插件不支持） |
| AI Registry（MCP/A2A/Prompt/Skill/AgentSpec） | **未验证** | 首版不纳入 SiNan 范围 |
| 分布式锁 | **未验证** | SiNan 首版不实现 |
| 旧 Maintainer 运维端点 | **不支持** | RedNb 未实现 |

## 5. 关键发现与差异

1. **默认鉴权可用**：Nacos 3.3.1 默认开启鉴权，SDK 通过用户名/密码登录后可正常完成全部核心流程；未认证与错误口令均被拒绝。
2. **读后写不是立即可见**：gRPC 与 HTTP 都在发布后短暂返回空内容，约 120–140ms 收敛。SiNan 必须定义发布可见性语义。
3. **类型归一化**：以 `properties` 发布，监听回调 `type` 为 `text`。
4. **持久实例约束**：临时服务拒绝持久实例；持久实例需独立服务且初始 `healthy=false`。
5. **HTTP 能力收缩**：HTTP 客户端不支持配置监听；服务端也明确 HTTP 不支持服务订阅。
6. **重连恢复**：配置监听恢复明显慢于命名订阅（11.9s vs 5ms），SiNan 需为监听上下文设计快速恢复路径。
7. **环境相关（非 SDK 缺陷）**：本机 `localhost` 先解析到 `::1`，SDK 的 HTTP 传输 `ConnectTimeout=Infinite`，在 IPv6 不可达时会挂到 `HttpClient.Timeout`；改用 `127.0.0.1` 即正常。SiNan 文档需提示客户端使用可达地址。

## 6. 对 SiNan 的结论

- RedNb.Nacos 2.3.0 **可以作为** Nacos 3.3.1 的真实客户端集成测试工具（Phase 6 使用）。
- SiNan 服务端必须**独立实现** Nacos 协议（见 `nacos-grpc-protocol.md`、`nacos-config.md`、`nacos-naming.md`、`nacos-authentication.md`、`nacos-client-api.md`）。
- 兼容性验收必须包含：默认鉴权、读后写一致性、推送延迟、断线恢复、持久实例约束、HTTP 能力边界。

## 7. 未解决问题 / 待验证项

- CAS、加密配置（`encryptedDataKey`）、tag/beta/gray、Fuzzy Watch、持久实例心跳与健康检查尚未实测。
- 多节点（cluster）场景未测（Phase 8）。
- HTTP 心跳参数名差异需在 Phase 6 用真实请求验证。
