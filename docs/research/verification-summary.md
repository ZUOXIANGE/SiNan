# Phase 0 真实验证汇总（可复现）

本文件汇总 Phase 0 中所有真实环境验证的范围、环境、结果与复现方式。
设计文档要求「不得只通过手工 curl 或仅凭接口存在就宣称兼容」，因此每项验证都保留可复现工程与原始结果文件。

## 1. 验证清单

| # | 验证 | 目标 | 工程 | 结果文件 | 结果 |
| --- | --- | --- | --- | --- | --- |
| 1 | RedNb.Nacos 2.3.0 → Nacos 3.3.1（默认鉴权） | Config + Naming + 鉴权 + 重连 | `tests/verification/rednb-nacos-probe` | `docs/research/verification/rednb-nacos-3.3.1-results.json` | 15 pass / 0 fail / 2 info |
| 2 | 官方 Apollo .NET 客户端 3.0.0 → Apollo 3.1.0 Config Service | 配置加载 + 长轮询 + 缓存 + 报文抓取 | `tests/verification/apollo-net-probe` | `docs/research/verification/apollo-net-3.1.0-results.json` | 5 pass / 0 fail / 2 info |
| 3 | Nacos 3.3.1 默认鉴权与首启管理员 | 鉴权行为基线 | curl（见第 3 节） | 本文件 | 已确认 |

## 2. 环境（固定基线）

| 组件 | 版本 | 依据 |
| --- | --- | --- |
| Nacos | `nacos/nacos-server:v3.3.1`，digest `sha256:f37c5f42e99156229e765d9881c12f41af6d6bbf0a61b1ff69357658879c1cd8`，tag `3.3.1`，commit `a82b95acd29f0a69c6701b4c7d9e68d423c58458` | `deploy/compose/nacos-3.3.1.yml` |
| Apollo | `apolloconfig/apollo-configservice:3.1.0`，digest `sha256:5feceece749fdc05f763d47172339d53fabbc8896b60794956809e3c94eaa941`，tag `v3.1.0`，commit `5849bdc9edc45a1323eafba5ee022ffdb5f32d91` | `deploy/compose/apollo-3.1.0.yml` |
| Apollo DB | `mysql:8.4` + 官方 `scripts/sql/profiles/mysql-default/*.sql`（v3.1.0） | `deploy/compose/apollo-sql/` |
| 客户端 SDK | RedNb.Nacos 2.3.0；Com.Ctrip.Framework.Apollo(.Configuration) 3.0.0 | 探针 csproj |
| 运行时 | .NET 11.0.1（probe TFM `net11.0`） | 结果文件 `environment` 步骤 |

## 3. Nacos 3.3.1 鉴权基线（curl 证据）

```
# 未认证读取 -> 403
curl "http://127.0.0.1:18848/nacos/v3/client/cs/config?dataId=probe&group=DEFAULT_GROUP"
{"code":10001,"message":"access denied","data":"Code: 401, Message: User not found! Please check user exist or password is right!."}

# 首次管理员创建 -> 200（仅当无全局管理员）
curl -X POST "http://127.0.0.1:18848/nacos/v3/auth/user/admin" -d "password=nacos"
{"code":0,"data":{"password":"nacos","username":"nacos"},"message":"success"}

# 登录 -> 200 扁平对象
curl -X POST "http://127.0.0.1:18848/nacos/v3/auth/user/login" -d "username=nacos&password=nacos"
{"globalAdmin":true,"tokenTtl":18000,"accessToken":"<jwt>","username":"nacos"}

# 错误口令 -> 403 纯文本
curl -X POST "http://127.0.0.1:18848/nacos/v3/auth/user/login" -d "username=nacos&password=wrong"
User not found! Please check user exist or password is right!
```

## 4. Apollo 官方 .NET 客户端抓取到的真实报文（节选）

来自 `docs/research/verification/apollo-net-3.1.0-results.json` 的 `httpExchanges`：

```
# 1) 首次拉取（无 releaseKey）
GET /configs/sinan-probe/default/application?ip=192.168.1.108  -> 200
{"appId":"sinan-probe","cluster":"default","namespaceName":"application",
 "configurations":{"sinan.probe":"v1-..."},"releaseKey":"sinan-probe+default+application+1797831819891"}

# 2) 长轮询（GET；notifications 为 URL-encoded JSON；初始 notificationId=-1）
GET /notifications/v2?appId=sinan-probe&cluster=default&notifications=%5b%7b%22namespaceName%22%3a%22application%22%2c%22notificationId%22%3a-1%7d%5d&ip=192.168.1.108 -> 200
[{"namespaceName":"application","notificationId":1,
  "messages":{"details":{"sinan-probe+default+application":1}}}]

# 3) 变更后拉取（带 releaseKey 与 messages）
GET /configs/sinan-probe/default/application?releaseKey=...&ip=...&messages=%7b%22details%22%3a%7b%22sinan-probe%5cu002Bdefault%5cu002Bapplication%22%3a1%7d%7d -> 200（新 releaseKey）

# 4) 再次长轮询（notificationId=1）-> 200，notificationId=2

# 5) releaseKey 已是最新 -> 304（空 body）
```

要点（与 `apollo-sdk-behavior.md`、`apollo-protocol.md` 交叉验证一致）：

- 长轮询是 GET `/notifications/v2`，`notifications` 为 URL-encoded JSON 数组，无请求体。
- `notificationId` 等于 `ReleaseMessage.Id`；`messages.details` 为 `watchKey -> id` 映射。
- `/configs` 支持 `releaseKey`、`messages`、`ip`（及 `label`/`dataCenter`）；releaseKey 命中最新发布时返回 304。
- 变更推送后客户端立即重拉；发布后 35ms 内客户端拿到新值。
- 本地缓存文件：`{appId}+{cluster}+{namespace}.json`（实测存在且含配置键）。
- 缺失 namespace：客户端不报错，值为 `null`。

## 5. 复现方式

```powershell
# Nacos 侧
docker compose -f deploy/compose/nacos-3.3.1.yml up -d
curl -X POST "http://127.0.0.1:18848/nacos/v3/auth/user/admin" -d "password=nacos"
$env:NACOS_SERVER='127.0.0.1:18848'; $env:NACOS_CONSOLE='127.0.0.1:18080'
dotnet run --project tests/verification/rednb-nacos-probe -c Release -- docs/research/verification/rednb-nacos-3.3.1-results.json

# Apollo 侧
docker compose -f deploy/compose/apollo-3.1.0.yml up -d
$env:APOLLO_CONFIG_SERVER='http://127.0.0.1:18081'; $env:APOLLO_MYSQL='127.0.0.1:13306'
dotnet run --project tests/verification/apollo-net-probe -c Release -- docs/research/verification/apollo-net-3.1.0-results.json
```

说明：

- Apollo 探针通过 MySQL 直接播种/发布配置（等价于 Admin Service 写 `Release` + `ReleaseMessage`），因此 Phase 0 不依赖 Portal/OpenAPI 鉴权。
- Apollo Admin/Portal 将在 Phase 4（需要实现 Apollo 管理面兼容时）加入测试环境。

## 6. 已知限制

- 两个探针都在单节点环境验证；多节点一致性属于 Phase 8。
- Apollo 侧未覆盖灰度发布、回滚、Release History、Admin/OpenAPI（Phase 4）。
- Nacos 侧未覆盖 CAS、加密配置、tag/beta/gray、Fuzzy Watch、持久实例心跳（Phase 6）。
