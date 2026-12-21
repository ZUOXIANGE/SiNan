# 兼容性矩阵索引

本文件是兼容性结论的统一入口，细节见各专项矩阵。

| 矩阵 | 文件 | 基线 |
| --- | --- | --- |
| Apollo | `docs/compatibility/apollo-compatibility-matrix.md` | Apollo v3.1.0（客户端：官方 `Com.Ctrip.Framework.Apollo` 3.0.0） |
| Nacos | `docs/compatibility/nacos-compatibility-matrix.md` | Nacos 3.3.1（客户端：RedNb.Nacos 2.3.0） |
| 第三方依赖与基础设施 | `docs/compatibility/dependency-compatibility-matrix.md` | .NET 11（SDK 11.0.101 / 运行时 11.0.1） |

## 状态定义

| 状态 | 含义 |
| --- | --- |
| 已实测 | 用真实服务端 + 真实客户端 SDK 运行验证，并有结果文件 |
| 已调研 | 源码级确认协议/行为，但未运行验证 |
| 未验证 | 既未实测也未充分调研，不得宣称兼容 |
| 部分支持 | 已实现但存在明确差异或限制 |
| 不支持 | 明确不实现（需在产品文档声明） |

## 当前总体结论

- Apollo：客户端必经接口（`/services/config`、`/configs/{appId}/{cluster}/{namespace}`、`GET /notifications/v2`）已实现级调研，其中配置读取与长轮询已用官方 SDK 实测通过。
- Nacos：Config 与 Naming 的 gRPC 核心流程、HTTP Client API、默认鉴权与首启管理员均已用 RedNb.Nacos 实测通过；CAS、加密、灰度、Fuzzy Watch、持久实例心跳、多节点一致性为未验证。
- 依赖：两个客户端 SDK 与 .NET 11 的组合已实测；Phase 1 依赖待逐一验证。
