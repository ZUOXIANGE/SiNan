# 开发状态

## 当前阶段

**Phase 0（技术调研与可行性验证）已完成**，等待评审后进入 Phase 1。

## 已交付（Phase 0）

### 调研文档（`docs/research/`）

| 文件 | 内容 |
| --- | --- |
| `apollo-analysis.md` | Apollo 服务端架构、链路、ReleaseMessage、灰度、回滚 |
| `apollo-protocol.md` | Apollo 服务端接口（实现级）：Meta/Config/长轮询/Admin/OpenAPI |
| `apollo-database.md` | ApolloConfigDB / ApolloPortalDB 表结构与等价性判断 |
| `apollo-sdk-behavior.md` | 官方 .NET 客户端行为（含长轮询精确语义与风险） |
| `nacos-analysis.md` | Nacos 3.3.1 模块、3.x 变化、存储与一致性、AI 范围 |
| `nacos-client-api.md` | Client/Admin/Console/AI API 边界与端点清单 |
| `nacos-grpc-protocol.md` | proto、type 常量、连接、监听/订阅时序、鉴权传递 |
| `nacos-config.md` | 配置模型、查询/发布/监听语义、缓存与一致性 |
| `nacos-naming.md` | 服务/实例模型、临时与持久、订阅推送、健康检查 |
| `nacos-authentication.md` | 默认鉴权、登录、首启管理员、身份传递、失败行为 |
| `rednb-nacos-analysis.md` | RedNb.Nacos 源码分析、能力缺口、实测清单 |
| `rednb-nacos-compatibility.md` | RedNb → Nacos 3.3.1 实测兼容性报告 |
| `dotnet11-compatibility.md` | .NET 11 工具链与依赖 TFM 验证 |
| `architecture-options.md` | 架构方案对比与推荐 |
| `technical-decisions.md` | 决策日志摘要 |
| `verification-summary.md` | 真实验证汇总与复现方式 |

### 兼容性矩阵（`docs/compatibility/`）

`apollo-compatibility-matrix.md`、`nacos-compatibility-matrix.md`、`dependency-compatibility-matrix.md`。

### 架构决策（`docs/adr/`）

ADR-0001 ~ ADR-0010（模块化单体、协议隔离、存储策略、Nacos/Apollo 基线、RedNb 定位、.NET 11 策略、鉴权、通知机制、MCP）。

### 真实验证工程与结果

| 工程 | 用途 | 结果 |
| --- | --- | --- |
| `tests/verification/rednb-nacos-probe` | RedNb.Nacos 2.3.0 → Nacos 3.3.1（默认鉴权） | 15 pass / 0 fail / 2 info |
| `tests/verification/apollo-net-probe` | 官方 Apollo .NET SDK 3.0.0 → Apollo 3.1.0（含 HTTP 报文抓取） | 5 pass / 0 fail / 2 info |
| `deploy/compose/nacos-3.3.1.yml` | Nacos 测试依赖（固定 tag/digest） | 可复现 |
| `deploy/compose/apollo-3.1.0.yml` + `apollo-sql/` | Apollo 测试依赖（固定 tag/digest + 官方 SQL） | 可复现 |

结果文件：`docs/research/verification/rednb-nacos-3.3.1-results.json`、`docs/research/verification/apollo-net-3.1.0-results.json`。

## 未开始

Phase 1–9 全部未开始（按设计文档要求，Phase 0 未评审前不进入大规模业务开发）。

## 下一步

见 `docs/project/implementation-plan.md`（Phase 1 实施计划）。
