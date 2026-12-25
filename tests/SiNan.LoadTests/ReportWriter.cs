using System.Runtime.InteropServices;
using Npgsql;

namespace SiNan.LoadTests;

public static class ReportWriter
{
    public static string Render(
        LoadTestOptions options,
        IReadOnlyList<ScenarioResult> scenarios,
        EnvironmentSummary environment,
        long completedSubscriptions)
    {
        var lines = new List<string>
        {
            "# 性能压测基线（12.6）",
            "",
            "> 本文件由 `tests/SiNan.LoadTests` 实测生成，未手工填写任何指标。重新运行：",
            "> `dotnet run --project tests/SiNan.LoadTests -c Release -- --users 16 --warmup 2 --duration 10 --report docs/acceptance/load-test-baseline.md`",
            "",
            "## 1. 测试环境与方法",
            "",
            $"- 时间：{DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss} UTC",
            $"- 运行时：{RuntimeInformation.FrameworkDescription}，OS {RuntimeInformation.OSDescription}",
            $"- CPU 逻辑核心：{Environment.ProcessorCount}；进程：{Environment.ProcessId}",
            $"- PostgreSQL：{new NpgsqlConnectionStringBuilder(options.PostgresConnectionString) { Password = "***" }.ConnectionString}（独立新建数据库，压测后清理）",
            $"- Redis：{options.RedisConnectionString}",
            $"- 并发虚拟用户：{options.Users}；预热：{options.WarmupSeconds}s；单场景计时：{options.DurationSeconds}s",
            "- 服务端运行方式：进程内 Kestrel（真实 HTTP/1.1 + HTTP/2 gRPC 套接字），与压测客户端共享进程",
            "- 为避免限流与 OTLP 导出干扰容量基线，压测时将限流配额调高并关闭 `Observability` 导出；实际部署能力需按 guardrail 配置复核",
            "- 计数口径：QPS = 总请求数 / 场景计时；P50/P95/P99 为单次请求端到端耗时；Error Rate = 非预期状态或失败请求占比",
            "- CPU / Memory / GC 为**同进程**（服务端 + 压测客户端）采样，属于服务端资源占用的保守上界，不等同于独立部署进程的精确值",
            "- Database Connections 来自 `pg_stat_activity`（当前库 client backend 峰值）；Redis Throughput 来自 `INFO stats` 的 `total_commands_processed` 增量换算（Commands Delta）",
            "",
            "## 2. 场景结果（8 个场景）",
            "",
            "| 场景 | 并发 | 时长(s) | QPS | P50(ms) | P95(ms) | P99(ms) | Error Rate | 失败数 |",
            "| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |"
        };

        lines.AddRange(scenarios.Select(scenario => scenario.ToMarkdownRow()));

        lines.AddRange(new[]
        {
            "",
            "### 场景定义",
            "",
            "1. **Config Fetch**：Apollo 协议 `GET /configs/{appId}/default/application`，命中已发布配置缓存与读路径。",
            "2. **Config Long Polling**：Apollo 协议 `GET /notifications/v2`，携带当前版本号保持 2s 长轮询（200/304 视为成功）。",
            "3. **Config Publish**：管理 API `PUT .../items/loadKey` + `POST .../publish`，含版本写入、Outbox 事件与通知。",
            "4. **Naming Register**：管理 API `POST .../instances`，写入 Redis/PostgreSQL 临时实例状态。",
            "5. **Naming Heartbeat**：管理 API `POST .../instances/heartbeat`，续期临时实例 TTL。",
            "6. **Naming Discovery**：管理 API `GET .../discovery`，读取服务实例列表。",
            "7. **Naming Subscription**：Nacos gRPC `INamingService.SubscribeAsync` 建立订阅（16 个常驻订阅 + 并发新建订阅）。",
            "8. **Instance Change Push**：每 100ms 注册一次实例，通过 Nacos gRPC 订阅回调测量端到端变更推送延迟与投递率。",
            "",
            "## 3. 资源与基础设施指标（全程采样）",
            "",
            "| CPU 峰值/均值 | WorkingSet/Private 峰值(MB) | 分配增量(MB) | GC Gen0/1/2 | DB 连接峰值 | Redis 峰值 ops/s | Redis 命令增量 |",
            "| --- | --- | ---: | --- | ---: | ---: | ---: |",
            environment.ToMarkdownRow(),
            "",
            $"- 已建立的常驻/并发订阅总数：{completedSubscriptions}",
            "",
            "## 4. 解读与限制",
            "",
            "- 本基线是在单机开发机上测得，用于发现回归与确定容量量级，不是生产环境 SLA。",
            "- `Config Long Polling` 的耗时主要由配置的 2s 长轮询超时决定，QPS 反映可同时维持的连接轮询密度，而非纯计算吞吐。",
            "- `Instance Change Push` 的生产速率固定为 10 次/秒，QPS 为实际推送投递速率，Error Rate 包含未匹配到推送的注册次数。",
            "- 若需生产级基线，应在与生产同规格的隔离节点上分别部署服务端与压测端，并开启 OTLP 采集服务端进程指标。"
        });

        return string.Join('\n', lines) + '\n';
    }
}
