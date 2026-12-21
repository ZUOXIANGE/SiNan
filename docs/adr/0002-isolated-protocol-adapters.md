# ADR-0002：Apollo 与 Nacos 协议适配器完全隔离

- 状态：已接受（Phase 0）
- 日期：2026-12-21

## 背景

设计文档明确：Apollo 和 Nacos 不能共用一个强行抽象出来的协议模型；协议层的语义不能在转换中丢失。

## 决策

1. `SiNan.Compatibility.Apollo` 与 `SiNan.Compatibility.Nacos` 互不引用，各自保留原生语义：
   - Apollo：AppId / Env / Cluster / Namespace / Release / ReleaseMessage / GrayReleaseRule。
   - Nacos：namespaceId(tenant) / Group / DataId / md5 / type / tag / ServiceInfo / Instance。
2. 两者只共享 `SiNan.Shared` 的基础设施类型：鉴权上下文、错误模型、TraceContext、审计与可观测性接口。
3. 适配器只做协议解析与响应，业务逻辑通过应用层接口调用；**禁止**直接访问 DbContext/Repository。
4. 配置事件与实例事件使用独立事件类型与独立通道。

## 后果

- 正面：语义不丢失，兼容层可独立演进与测试。
- 负面：存在少量重复代码（映射、错误处理），需要通过共享工具类而非共享协议模型来收敛。

## 关联

`docs/research/nacos-grpc-protocol.md`、`docs/research/apollo-protocol.md`、`docs/research/apollo-database.md`
