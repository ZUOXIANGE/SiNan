# SiNan 路线图

目标：打造一个基于现代 .NET 技术栈的统一配置管理和服务注册发现平台，兼容 Apollo 和 Nacos 生态。

## 阶段总览

| 阶段 | 名称 | 状态 | 关键交付物 |
| --- | --- | --- | --- |
| Phase 0 | 技术调研与可行性验证 | 已完成 | 调研报告、协议/数据库/SDK 文档、兼容性矩阵、ADR、真实验证工程与结果 |
| Phase 1 | 项目基础设施 | 未开始 | Solution/项目结构、DI、配置、日志、异常、校验、OTel、健康检查、PostgreSQL/Redis、Compose、CI |
| Phase 2 | Identity 与 Governance | 未开始 | 用户/角色/权限/登录/Token/RBAC/资源授权/审计基础 |
| Phase 3 | Configuration 领域 | 未开始 | Namespace/配置项/版本/发布/历史/回滚/事件/缓存/订阅 |
| Phase 4 | Apollo 兼容 | 未开始 | Config/Admin/Meta/Notification/长轮询/Release/灰度；官方 SDK 集成测试 |
| Phase 5 | Registry 领域 | 未开始 | Namespace/Service/Cluster/Instance/心跳/健康检查/订阅/发现/事件/临时与持久实例 |
| Phase 6 | Nacos 兼容 | 未开始 | 3.x Config/Naming Client API、gRPC、HTTP、鉴权、监听、订阅、注册、心跳、推送；RedNb 集成测试 |
| Phase 7 | Web Portal | 未开始 | Overview/Configuration/Service Discovery/Governance/Audit/Observability/Settings |
| Phase 8 | Cloud Native | 未开始 | Docker 镜像、Compose、K8s、Helm、多节点、HPA/PDB、健康检查、升级回滚 |
| Phase 9 | MCP / AI 与高级能力 | 未开始 | MCP Server（只读工具）、AI Assistant、配置/服务分析、受控写操作、审批 |

## 里程碑验收原则

- 每个阶段必须交付：代码、测试、文档、ADR、验收结果、已知问题、后续任务。
- 协议兼容必须用真实 SDK 验证（Apollo 官方 .NET SDK；Nacos 用 RedNb.Nacos）。
- 未验证的能力不得标记为兼容。

## 后续演进方向（Phase 9+）

服务治理、配置变更审批、配置灰度发布、服务流量治理、AI Assistant、MCP Server、AI Agent 工具调用、运维自动化。
