# 技术债

Phase 0 结束时登记的技术债（Phase 1 起逐步清偿）。

| # | 债务 | 影响 | 计划 |
| --- | --- | --- | --- |
| 1 | Apollo 探针通过 MySQL 直接播种/发布配置，未使用 Admin/OpenAPI | Phase 4 需要管理面兼容时，测试夹具需扩展 | Phase 4 增加 Portal/Admin 容器与 OpenAPI 测试 |
| 2 | Apollo 测试环境缺少 Admin Service 与 Portal | 管理面兼容无法端到端验证 | Phase 4 补齐 |
| 3 | Nacos 探针未覆盖 CAS、加密配置、tag/beta/gray、Fuzzy Watch、持久实例心跳 | 兼容性矩阵中这些项为「未验证」 | Phase 6 补测并更新矩阵 |
| 4 | 两个探针均为单节点验证 | 多节点一致性未验证 | Phase 8 多节点测试 |
| 5 | Phase 1 依赖（EF Core/Npgsql/Redis/gRPC/OTel/xUnit 等）尚未验证 | 可能在 Phase 1 暴露 TFM 问题 | Phase 1 建立依赖矩阵并逐包实测 |
| 6 | 探针使用临时目录与固定端口映射 | 复现性依赖本机环境 | Phase 1 迁移到 Testcontainers 或固定脚本 |
| 7 | 部分文档源码引用未逐条记录行号 | 评审时可能需要复核 | Phase 4/6 实现前补齐精确引用 |
| 8 | 持久实例健康检查机制未确定 | 影响 Registry 领域设计 | Phase 5 决策并写入 ADR |
