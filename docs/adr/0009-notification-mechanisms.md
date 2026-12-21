# ADR-0009：通知机制严格遵循各自官方协议

- 状态：已接受（Phase 0）
- 日期：2026-12-21

## 背景

设计文档要求：Apollo 必须使用符合官方协议的长轮询；Nacos 必须按 3.x Client API 实际协议实现监听与推送；两者不得混成同一种机制；不能用 WebSocket 或普通轮询替代。

## 决策

1. **Apollo**：HTTP 长轮询
   - `GET /notifications/v2`，`notifications` 为 URL-encoded JSON 数组（`namespaceName` + `notificationId`），无请求体。
   - 服务端挂起（默认 60s，钳制 1–90s），无变更返回 304 空体；有变更立即返回 200 数组（含 `messages.details`）。
   - `notificationId` 必须等于 `ReleaseMessage.Id`（单调自增）；watchKey 为 `{appId}+{cluster}+{namespace}` 及其 dataCenter/default/公共 namespace 变体。
   - 配置读取 `GET /configs/{appId}/{cluster}/{namespace}`（参数 `releaseKey`/`messages`/`label`/`ip`/`dataCenter`），releaseKey 命中最新发布返回 304。
2. **Nacos**：gRPC
   - 配置：`ConfigBatchListenRequest`（md5 比对）→ `ConfigChangeNotifyRequest` 推送 → 客户端 `PushAckRequest` → 客户端 `ConfigQueryRequest` 拉取（md5 未变返回 `errorCode=304`）。
   - 命名：`SubscribeServiceRequest` → 首次全量 `SubscribeServiceResponse{serviceInfo}` → 变更推送 `NotifySubscriberRequest` → `PushAckRequest`。
3. 事件与推送通道：配置事件与实例事件分离；跨节点通过 Outbox + Redis 广播，DB 轮询兜底。

## 后果

- 正面：官方 SDK 可直接接入（已实测）。
- 负面：必须精确实现挂起/超时/304/推送/ACK 语义，且需要多节点广播与失败重试。

## 实测依据

`docs/research/verification/apollo-net-3.1.0-results.json`、`docs/research/verification/rednb-nacos-3.3.1-results.json`。

## 关联

`docs/research/apollo-protocol.md`、`docs/research/nacos-grpc-protocol.md`
