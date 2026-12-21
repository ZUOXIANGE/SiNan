# ADR-0017：Nacos 适配器设计（连接关联、原样回显与推送路由）

- 状态：已接受（Phase 6）
- 日期：2026-12-21

## 背景

Phase 6 要求 RedNb.Nacos 等 Nacos 客户端不改代码即可接入 SiNan，覆盖 gRPC（unary `Request/request` + 双向流 `BiRequestStream.requestBiStream`）与 HTTP Client API、默认鉴权、配置监听推送、服务订阅推送与实例注册注销。

Phase 0 已完成协议调研（`docs/research/nacos-*.md`）。实现过程中用真实 RedNb.Nacos 2.3.0 对 SiNan 做了端到端验证，并因此修正了三处仅靠阅读 Nacos 服务端源码无法发现的行为差异。

## 决策

1. **适配器只做协议映射**：所有读写经由应用层（`ConfigService`、`RegistryService`），适配器不接触数据库（ADR-0002），且不引用 `SiNan.Infrastructure`（架构测试强制）。
2. **连接关联以客户端回传的 `connectionId` 为准**：`ServerCheckRequest` 由服务端分配一个连接 ID 并在 `ServerCheckResponse.connectionId` 返回；Nacos 客户端在之后**每个** payload 的 `metadata.headers` 中回传该 ID（包括双向流的 `ConnectionSetupRequest`）。适配器以此为连接注册表的键，HTTP/2 传输 ID 仅作为兜底。
   - 原因：unary 调用与双向流可能落在不同的 HTTP/2 连接上，若按传输 ID 建键，监听/订阅会注册在没有 Writer 的连接上，推送被静默丢弃。
3. **回显客户端原样值**：监听/订阅注册时同时保存「服务端归一化值」与「客户端原样值」：
   - 配置：`tenant`（原样）与归一化后的 `public`；
   - 命名：`namespace`、`clusters`（原样）与归一化后的命名空间。

   推送与批量监听响应一律回显**原样值**。原因：Nacos 客户端用自己发出的值计算本地缓存键（`dataId+group`、`dataId+group+tenant`、`group@@service@@clusters`），服务端把空租户归一化成 `public`、或把实例集群并集填进 `serviceInfo.clusters`，都会导致客户端找不到缓存条目而**静默丢弃通知**。
4. **推送路由**：
   - 命中监听/订阅的连接若持有双向流 Writer，直接写入；
   - 若该连接没有 Writer（unary 与双向流分属不同传输），回退投递给「同一已认证主体且持有 Writer」的全部连接，并记录诊断日志；无任何可用流时记录告警而不是静默丢弃。
5. **订阅与监听为连接绑定的内存状态**（沿用 ADR-0009），连接关闭时清理该连接注册的临时实例。
6. **鉴权**：gRPC 从 `metadata.headers` 取 `accessToken` 或 `Authorization: Bearer`；HTTP 从 query/header 取同名参数。未认证一律返回与 Nacos 一致的失败语义（gRPC `ErrorResponse`，HTTP 403 + `code:10001`）。
7. **未实现范围**：Fuzzy Watch、Nacos Admin API（`/v3/admin/**`）、Console API、AI Registry、CAS、加密配置、tag/beta/gray。均已在兼容性矩阵标注。

## 后果

- 正面：RedNb.Nacos 2.3.0 零改动接入，配置监听推送与服务订阅推送均已实测通过；协议级测试可脱离 SDK 独立验证服务端行为。
- 负面：推送按主体回退投递时，同一账号下的其他连接也会收到该推送（客户端按类型分派，未命中本地缓存即忽略）。这是无 Writer 场景的兜底，正常路径不会触发。
- 负面：连接注册表以客户端回传的 ID 为键，若客户端不回传则退化为按传输 ID 建键，此时跨传输的推送依赖主体回退。

## 验证证据

- 协议级测试（`NacosProtocolTests`）：SetupAck、批量监听、服务端配置推送。
- HTTP Client API 测试（`NacosHttpTests`）：鉴权、配置读取、实例注册/列表/心跳（`heartBeat`，缺失实例 `21003`）/注销。
- 真实 SDK 测试（`NacosSdkTests`）：配置发布/读取/监听推送/删除、实例注册/查询/订阅推送/注销、匿名拒绝。
- 集成测试合计 26 项（含 8 项 Nacos），单元 61 项，架构 6 项，全部通过；Release 构建 0 警告。
