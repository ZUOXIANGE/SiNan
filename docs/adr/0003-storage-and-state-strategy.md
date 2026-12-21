# ADR-0003：存储与状态策略（PostgreSQL + Redis + Outbox）

- 状态：已接受（Phase 0）
- 日期：2026-12-21

## 背景

高频路径（配置拉取、长轮询、实例心跳、订阅推送）不能每次写数据库；配置需要版本化与审计；多节点需要最终一致。

## 决策

1. PostgreSQL 19：配置（配置项/版本/发布/历史）、注册中心持久数据、Identity、Governance、Audit。
2. Redis：临时实例状态（TTL + 连接绑定）、配置缓存与失效广播、订阅广播、分布式锁。
3. Outbox 表 + 投递器：配置事件与实例事件分通道，幂等键 + 重试 + 死信。
4. 临时实例状态定时持久化到 PostgreSQL（用于恢复与审计），不作为心跳写入路径。
5. 明确「发布 → 可见」一致性语义：写路径同步落库 + 版本号；缓存按版本失效；客户端以 releaseKey/md5 校验。

## 后果

- 正面：高频路径无 DB 压力；审计与版本可追溯。
- 负面：Redis 故障会影响实例状态与推送（需降级策略与监控）；一致性模型需要在文档与测试中明确。

## 实测依据

- Nacos 3.3.1 发布后读后写约 120–140ms 才收敛 → 必须显式定义可见性语义。
- 持久实例注册后 `healthy=false` → 必须有主动健康检查机制。

## 关联

`docs/research/nacos-config.md`、`docs/research/nacos-naming.md`、`docs/research/rednb-nacos-compatibility.md`
