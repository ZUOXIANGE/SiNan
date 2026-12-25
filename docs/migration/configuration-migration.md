# 配置迁移工具与映射文档

对应风险 R8（Apollo 数据模型与 SiNan 不等价）与技术债 36（缺少批量迁移路径）。
工具位置：`tools/SiNan.Migration`（命令名 `sinan-migrate`）。

设计原则：**不追求表结构等价**，只迁移「业务配置语义」，所有写入走 SiNan 的管理 API，因此鉴权、审计、发布版本、事件通知与跨节点同步全部与人工操作一致。源库只读。

## 1. 快速开始

```bash
dotnet run --project tools/SiNan.Migration -c Release -- \
  apollo-mysql \
  --mysql "Server=127.0.0.1;Port=3306;Database=ApolloConfigDB;User=root;Password=..." \
  --api http://127.0.0.1:5080 \
  --token "<Bearer Token>" \
  --environment DEV \
  --dry-run \
  --report apollo-migration.json
```

```bash
dotnet run --project tools/SiNan.Migration -c Release -- \
  nacos-export \
  --input ./nacos-config-export \
  --api http://127.0.0.1:5080 \
  --token "<Bearer Token>" \
  --namespace public \
  --group DEFAULT_GROUP \
  --dry-run
```

| 参数 | 说明 |
| --- | --- |
| `--api` | SiNan WebApi 地址，默认 `http://127.0.0.1:5080` |
| `--token` | 具有 `config:view/edit/publish` 权限的 Bearer Token（必填） |
| `--dry-run` | 只读取源数据并输出将迁移的条目，不写入目标 |
| `--update-existing` | 目标 scope 已存在时更新条目并重新发布；默认跳过 |
| `--report <path>` | 输出 JSON 报告（包含每条的 `created`/`skipped`/`dry-run`/`failed` 与原因） |
| `--environment` | `apollo-mysql` 模式映射到 SiNan 的 `Environment`，默认 `DEV` |
| `--namespace`、`--group` | `nacos-export` 模式的默认值，可被 `metadata.json` 覆盖 |

退出码：全部成功为 `0`，存在失败条目为 `1`。

## 2. Apollo MySQL → SiNan 映射

源表来自 Apollo 3.x `ApolloConfigDB`（只读查询 `Namespace`、`Item`、`Release`）。

| Apollo | SiNan | 说明 / 有意差异 |
| --- | --- | --- |
| `Namespace.AppId` + `Environment` + `ClusterName` + `NamespaceName` | `ConfigScope`（`Protocol=Apollo`，`AppId`、`Environment`、`Cluster`、`NamespaceName`） | Apollo 每个环境独立部署 Config Service；SiNan 单实例多环境，`--environment` 显式指定 |
| `Namespace.Format`（`properties`/`yaml`/`json`/`xml`/`txt`） | `ConfigFormat`（`Properties`/`Yaml`/`Json`/`Xml`/`Text`/`Toml`） | 未知值回退 `Properties` |
| `Namespace.IsPublic` | `ConfigScope.IsPublic` | 公共 namespace 语义一致 |
| `Item.Key`、`Item.Value`（`IsDeleted=0`，按 `LineNum`） | `ConfigItem`（草稿态） | 注释 `Item.Comment` 不迁移；SiNan 草稿与发布分离 |
| `Release.Configurations`（JSON 对象） | 发布版本的条目快照 | 按 `NamespaceId` 取最新 `Release`；无发布记录时仅保留草稿、不发布 |
| `Release.ReleaseKey` | 发布名称 `migrated-{ReleaseKey}` | 保留可追溯性；SiNan 的 `notificationId` 是作用域版本号，不是 Apollo 的全局 `ReleaseMessage.Id` |
| `ReleaseMessage`、`Audit`、`ServerConfig`、权限表、集群/灰度表 | **不迁移** | 表结构不等价；灰度规则需在 SiNan 中按分支重新配置 |

执行顺序：先写草稿 `Item`，再补齐仅在发布快照中出现的条目，最后触发发布。这样既保留编辑态，又让客户端读到与 Apollo 一致的已发布值。

## 3. Nacos 导出 → SiNan 映射

支持 Nacos 控制台导出的目录或 ZIP 包；`metadata.json`（数组或 `{ "configs": [...] }`）可显式声明 `path`/`dataId`、`namespaceId`、`group`、`type`。

| Nacos | SiNan | 说明 |
| --- | --- | --- |
| `namespaceId`（默认 `public`） | `ConfigScope.NamespaceId` | 可由 `metadata.json` 逐文件覆盖 |
| `group`（默认 `DEFAULT_GROUP`，或从父目录推断） | `ConfigScope.Group` | `metadata.json` 优先 |
| `dataId` | `ConfigScope.DataId` | 取文件名 |
| 文件扩展名 / `metadata.json` 的 `type` | `ConfigFormat` | 支持 `properties`、`yaml`/`yml`、`json`、`xml`、`txt` |
| 文件内容 | 草稿内容 + 立即发布 | SiNan 对 Nacos 作用域使用整份内容模型 |

## 4. 幂等与回滚

- 目标以 `(protocol, 业务键)` 查重；已存在且未指定 `--update-existing` 时标记 `skipped`，不会覆盖线上配置。
- 使用 `--update-existing` 重复执行是幂等的（重跑产生新的发布版本，内容不变）。
- 迁移不删除目标既有 scope；如需回滚，使用 SiNan 的发布回滚功能（`POST /api/v1/config/scopes/{id}/rollback`），或暂停兼容层入口后逐 scope 清理。
- 灰度分支、权限、AccessKey 等需在迁移后在统一管理控制台重新配置，不自动继承。

## 5. 验证清单

1. 先用 `--dry-run --report` 核对条目数量与映射结果。
2. 正式导入后，用官方 Apollo / Nacos SDK 读取配置并核对值与格式。
3. 确认发布事件已送达（订阅方收到变更、门户可看到新发布版本）。
4. 对照 `docs/compatibility/apollo-compatibility-matrix.md` 与 `docs/compatibility/nacos-compatibility-matrix.md` 复核差异项。
