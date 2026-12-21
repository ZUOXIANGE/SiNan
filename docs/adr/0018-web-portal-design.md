# ADR-0018：Web Portal 设计（技术栈、权限裁剪与可观测性边界）

- 状态：已接受（Phase 7）
- 日期：2026-12-21

## 背景

Phase 7 要求提供可用 Web Portal，覆盖总览、配置管理、服务发现、统一治理、审计中心、可观测性与设置，并满足「前后端接口完整、权限控制正常、核心功能可通过 UI 操作、页面具备基本可用性」。

设计文档 2.2 指定前端技术栈：React、TypeScript、Vite、Ant Design、TanStack Query、Zustand、React Router、ECharts、Axios，并要求组件化、页面与 API 模块解耦、支持响应式与中英文国际化。

## 决策

1. **独立前端工程 `web/`**：与后端解耦，只通过 `/api/v1` 通信。开发期由 Vite 代理 `/api` 与 `/health` 到宿主（`SINAN_API`，默认 `http://127.0.0.1:5080`），生产构建产物为 `web/dist`，由 Phase 8 的容器镜像承载。
2. **页面与 API 模块解耦**：`src/api/*` 只暴露类型化函数与 DTO（`types.ts` 镜像后端契约），页面不得直接使用 axios；`describeError` 统一把 ProblemDetails 转成可展示的文案。
3. **权限控制双层**：
   - 服务端是唯一安全边界（端点过滤器实时评估，撤销立即生效）；
   - 前端依据 `/api/v1/auth/me` 返回的 `permissions` 与 `globalAdmin` 隐藏导航、页面与操作按钮，仅用于体验。
   - 权限码不硬编码在页面里，角色编辑器使用 `GET /api/v1/permissions` 的服务端目录。
4. **总览按权限裁剪**：`GET /api/v1/overview` 返回 `sections` 标记，只填充调用者可见的域数据；不可见域的计数为 0、列表为空，而不是返回 403。
5. **国际化自建轻量字典**（`src/i18n`，zh/en）+ Ant Design locale 与 dayjs locale；不引入 i18next，减少依赖面。字典键由 `zh.ts` 推导，`en.ts` 必须覆盖全部键（类型约束）。
6. **可观测性页面只呈现节点自身能廉价给出的事实**：健康检查、进程运行时、Nacos 适配器连接统计与 OpenObserve 深链。QPS、延迟、错误率、日志与 Trace 的查询交给 OpenObserve（ADR-0012），Portal 不重复实现查询与聚合。
7. **路由级代码分割**：`React.lazy` + `Suspense`，首屏只加载外壳；主包约 1.1 MB（gzip 约 357 KB）。
8. **端到端冒烟测试用 Playwright 驱动本机已安装的浏览器**（`channel: 'chrome'`），不下载浏览器，因此在受限网络环境也能运行。

## 后果

- 正面：RedNb/Apollo 之外，运维与开发有了统一操作面；新增的管理端点（总览、可观测性、权限目录、作用域删除）都有集成测试覆盖。
- 正面：端到端测试已经捕获过一次真实缺陷（`ObservabilityOptions` 未在 DI 中绑定，导致 OpenObserve 地址为空）。
- 负面：总览的实例计数按服务逐个读取（存储为 scoped，不可并发），服务数量很大时开销明显，已登记为技术债。
- 负面：审批流与订阅关系视图没有后端模型，Portal 首版不提供（见下方「未实现」）。

## 未实现（已在兼容性矩阵与已知问题中标注）

- **审批流**（设计文档 8.4）：后端无审批模型，Portal 仅提供风险操作二次确认（`Popconfirm`）。
- **订阅关系视图**（设计文档 8.3）：注册中心订阅为连接绑定的内存状态，没有对外 API。
- **AI Assistant**：Phase 9。
- **配置对比**：仅支持两次发布内容的行级 diff，不支持跨作用域对比。

## 验证证据

- `npm run typecheck`（TypeScript strict，含 `noUnusedLocals`）通过。
- `npm run build` 通过，页面按路由拆分。
- Playwright 冒烟测试（`web/e2e/portal.spec.ts`）：登录 → 新建 Nacos 作用域并打开详情 → 新建服务并注册实例 → 治理 / 审计 / 可观测性 / 设置页面渲染，全程无页面错误。
- 后端集成测试新增 `PortalApiTests`：匿名 401、权限目录、总览计数与权限裁剪、可观测性摘要、作用域删除。
