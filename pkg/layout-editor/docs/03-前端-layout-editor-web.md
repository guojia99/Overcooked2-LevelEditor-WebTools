# 03 · 前端 layout-editor

**菜谱加载优化（2026-11-23）**：`api.fetchRecipeCatalog` 按关卡集共享进行中的请求，动态接口成功后缓存 30 秒，最多保留 6 集；每位调用方取得独立深拷贝。静态降级结果不保留，下一次重试动态接口。本关已选菜谱不缓存。菜谱、相关素材、组装定义和场景写回的请求开始及结束（包括失败）均清缓存；窗口重新获得焦点、pageshow 和页面恢复可见也清缓存，Unity/其他窗口改动最多受短期缓存影响。选择菜谱默认页不预取其他标签；Optional/已选共享预设，Matchlist 建议和订单顺序首次进入各标签时加载，旧弹窗请求不会重绘新弹窗。保存意面时按需等待预设，订单顺序读取中禁止保存，避免未加载数据覆盖磁盘配置。锅具管理先检查当前阶段是否有锅具，再通过同一目录缓存读取。行为回归：`node --test layout-editor/scripts/check-recipe-catalog-cache.mjs layout-editor/scripts/check-recipe-dialog-loading.mjs`。

**模式菜单与自动填充（2026-11-25）**：锅具管理「按菜谱自动填充」及随机箱/生成器的本关需求读取共用 `levelRecipeUsage.fetchLevelRecipeUsage`。先由原始菜谱 GET 解析 LevelInfo 路径，再读取模式：Horde 汇总全部 1P–4P 所有波次，Dynamic 汇总全部阶段，Campaign 沿用后端普通菜单与四人数原生序列的并集。并集仅供食材/设备需求推导，不修改原菜单、重复权重或人数/波次配置；Horde/Dynamic 不读取休眠普通菜单及其 ID。锅具填充读取失败、目录缺菜或读取期间场景切换时保留原锅具；空 Horde 菜单提示先在 Horde 编辑器保存。筛选仍作用于该有效菜单，填充仍只改当前前端锅具草稿，写回后读回 `cookingUtensil.allowedIngredientGuids` 确认。回归见 `web/tests/level-recipe-usage.test.mjs`、`utensil-mode-fill.test.mjs`、`recipe-usage-consumer.test.mjs`。

> 目录：`layout-editor/`（主体在 `web/`，Vite + TypeScript；配套 `scripts/` 资源工具链）
> 一句话定位：Overcooked2 关卡编辑器的 Web 前端——俯视图画布编排 + 关卡管理 + 菜谱清单 + 自定义菜谱工作台，由 Unity 桥（:8765）托管静态资源并提供 API。
> 返回 [00-架构总览.md](00-架构总览.md)

---

## 1. 目录结构

### 1.1 顶层

```
layout-editor/
├── README.md               # 总说明：使用流程、目录生成、API 速查（18KB，维护者必读）
├── UPDATE_LOG.md           # 版本更新日志（/changelog 页面数据源，构建时拷入 public/）
├── plan_20260816.md        # web 端功能适配待办盘点
├── 菜单列表.md             # 194 个菜谱的静态清单（人工核对用）
├── docs/                   # 本文档目录
├── layout-editor/          # 误嵌套的残留目录（仅一个缓存文件，可忽略）
├── scripts/                # 资源目录生成/图标提取/关卡生成 工具链（见 §7）
└── web/                    # ★ 前端主体
```

### 1.2 web/

```
web/
├── index.html              # 主 SPA 入口（/layout /manage /dependencies /custom-recipes /guide /changelog 共用）
├── recipes.html            # 第二入口：菜谱清单页（/recipes）
├── package.json            # 依赖仅 three；dev: vite/typescript/@types/three
├── vite.config.ts          # 双入口构建 + SPA fallback 中间件 + /api 代理 → 127.0.0.1:8765
├── tsconfig.json           # ES2022 / strict / noEmit / bundler 解析
├── SKILL.md                # 开发规范（禁改 dist/、改 src 后必须 npm run build）
├── public/                 # 静态数据（构建时复制到 dist/，桥离线时的回退数据源）
│   ├── catalog.json + catalog/items.0~12.json    # 物件目录（小索引 + 13 分块）
│   ├── recipes.json + recipes/{core,custom,dlc02~11}.json
│   ├── ingredients.json / cooking-steps.json / counter-appearances.json
│   ├── floor-materials.json / switch-materials.json / bundle-manifest.json
│   ├── audio-catalog.json
│   ├── icons/{ingredients,recipes,catalog,steps}/   # 提取的 PNG 图标
│   ├── recipe-ui/          # 菜谱卡片背景图
│   ├── models/             # 3D 预览参考模型（预留）
│   ├── OC2LevelRuntimeLoader.dll   # 随关卡包分发的加载器（手动与 BepInExPlugins 构建产物同步）
│   └── UPDATE_LOG.md
├── dist/                   # 构建产物（已提交 Git，供无 Node 环境使用；禁手改）
└── src/                    # TypeScript 源码（见 §4）
```

---

## 2. 技术栈

| 维度 | 选型 |
|---|---|
| 框架 | **无框架**（原生 DOM + innerHTML 模板字符串）；页面视图 = `render*View(app)` 函数 |
| 语言 | TypeScript 5.6（strict、noUnusedLocals、noEmit——转译交给 Vite） |
| 构建 | Vite 5 双入口；自定义 `spaFallback` 中间件镜像 Unity 侧 `TryServeStatic` 行为；`define` 注入 `__APP_BUILD_TIME__` |
| 3D | three.js 0.185（唯一运行时依赖，仅自定义菜谱 3D 模型预览；画布是 Canvas 2D） |
| 状态 | 单例可变状态对象 `S`（`editor/state.ts`），下划线前缀运行时派生字段 |
| 撤销 | 自写 `HistoryStack<T>`（限 20 步快照） |
| 部署 | 静态 dist/ 提交 Git，由 Unity 内嵌 HTTP 服务器（8765）伺服；开发时 Vite 5173 + `/api` 代理 |

**启动与路由**：`index.html` 内联脚本 + `route.ts migrateLegacyUrl()` 规范化 URL（旧 hash / `index.html` / 旧版 query 深链 `?scene=`、`?set=` 自动迁移）→ `editor/dom.ts` 解析路由（`parseRoute`，导出 `ROUTE`）→ `main.ts` 按路由懒加载页面视图或走编辑器 `init()`。**严格路由约定（2026-09-16）**：页面目标一律写进路径（`/xxxx/{集合ID}/{目标ID}`），页面加载按 URL id 自行请求数据，不再经 sessionStorage 交接（仅「工具与历史」一次性动作键保留）。整页跳转用 `location.assign`；同页子视图（custom-recipes 列表↔表单、deps 三级、guide 翻页）用 `history.pushState` + `popstate` 重分发；切集/载入目标等状态平移用 `replaceState`（不产生历史）。路由表：`/layout/{set}/{sceneName}`（裸 `/layout` → `/manage`）、`/manage[/{set}[/{levelId}[/summary]]]`（集列表 → 关卡列表 → 详细编辑；`/summary` 段 = 汇总页；与 custom-recipes 同款 popstate 重分发 + pushState 子视图，levelId = 关卡数据目录名，`summary` 为保留字）、`/dependencies[/{set}[/{levelId}]]`、`/assignment/{set}/{levelId}`（菜谱分工，关卡级；裸路径 → `/manage`）、`/custom-recipes`（选集）、`/custom-content[/{set}[/{kind}[/{id|new}]]]`（自定义食材/锅具/工作台/水槽/托盘/备餐/分料机）、`/custom-recipes/{set}`（列表）、`/custom-recipes/{set}/recipe/{id|new}`（编辑表单）、`/custom-recipes/burger-maker/{set}[/{burgerId}]`、`/custom-recipes/filling-maker/{set}[/{fillingId|new}]`、`/recipes`（独立 HTML）、`/guide/{id}`、`/changelog`；根 `/` 恒跳 `/manage`。编辑器顶栏「📋 汇总」与分工页「返回汇总」均整页跳转 `/manage/{set}/{levelId}/summary`。

**数据流**：

```mermaid
flowchart LR
    SC["Unity 场景"] -- "桥导出 GET /api/scene/layout" --> DOC["LayoutDocument (JSON)"]
    DOC -- "applyLayoutDocument()" --> ENR["enrichItem / enrichFloor<br/>（补 _wx/_wz 派生字段）"]
    ENR --> S["S.items / S.floors"]
    S -- "draw()" --> CV["Canvas 2D 画布"]
    CV -- "编辑操作（拖拽/右键/弹窗）" --> HD["markDirty + pushHistory"]
    HD -- "写回 buildDocument(scope)" --> SAVE["saveLayout → POST /api/scene/layout"]
    SAVE -- "Unity Apply + 写回历史" --> SC
    SAVE -. "回读" .-> SC
    S -. "桥离线时回退 public/*.json 静态目录（build-catalog.mjs 产物）" .-> FB["静态数据"]
```

---

## 3. 编辑器（/layout）五大块

1. **DOM 模板**（`editor/dom.ts`）：`buildLayoutDom()` 一次性注入顶栏 + 双排工具栏 + 左调色板 + 中画布 + 右侧面板（物品清单/动画控制/按钮事件组三 Tab）。
2. **全局状态**（`editor/state.ts`）：单例 `S`（150+ 字段）；常量 `CELL=1.2`（米/格）、`PX_PER_UNIT=48`、`FOOTPRINT_BY_ID`（**三处镜像**之一）。
3. **画布渲染**（`render.ts` → `renderItems.ts`/`renderFloors.ts`）：`draw()` 按层绘制网格/物品/地板/接缝/可行走/击杀面/连线/相机视锥；支持鬼影、框选。
4. **调色板/属性面板**：`palette.ts` + `floorPalette.ts` + `panels.ts` + `ui/detailPanel.ts` + `ui/contextMenu.ts`。
5. **场景 IO**：`sceneIO.ts`（loadScene/saveToUnity/写回历史恢复/桥看门狗）+ `serialize.ts`（buildDocument 按作用域组装，含大量写回前修正）。

---

## 4. 逐文件详细说明

### 4.1 src/ 根级文件

| 文件 | 职责与关键导出 |
|---|---|
| **main.ts** | 应用入口薄壳：版本徽标、重绘钩子、按路由标记懒加载页面视图或 `init()` |
| **route.ts** | URL 规范化（旧 hash/query 深链迁移）、`parseRoute`（严格路由解析，含各 id 段）、路径构造助手（`layoutPath/depsPath/assignmentPath/recipeFormPath/burgerPath/fillingPath`）、`navigateTo` |
| **nav.ts** | 顶栏导航 HTML（`navHtml/wireNav`）+ 关卡集/关卡下拉 + **主题色块选择器** + GitHub 弹窗 |
| **version.ts** | `APP_VERSION` + 版本徽标 |
| **api.ts** | ★ 全部后端通信（1078 行）：60+ 个 `fetchXxx/saveXxx/createXxx`；`readApiJson`（返回 HTML → 抛「桥过期」）；分块加载静态 JSON；`bundleClosure` |
| **types.ts** | ★ 全部数据模型（1406 行）：约 120 个接口（见 §6） |
| **theme/** | UI 主题系统：`initTheme` / `applyTheme` / `listThemes`；四套主题定义（`themes/blackGold.ts` 等）含 `publicCancelBtnViewFn` 等 ViewFn；详见 [09-前端主题系统.md](09-前端主题系统.md) |
| **ui/views/** | 结构化 UI 渲染：`button.ts`（`cancelBtnHtml` / `primaryBtnHtml` / `mBtnHtml` …）、`modal.ts`（弹窗 class 修正）、`render.ts`（ViewFn 管道） |
| **styles/tokens.css** | CSS 语义变量 `--ui-*` + `[data-theme]` 四套主题覆盖；由 `main.ts` 在 `style.css` 之前 import |
| **style.css / recipeList.css** | 全站样式（135KB）/ 菜谱卡片专用；UI 外壳颜色逐步迁移为 `var(--ui-*)`（见 09）；含汇总页 `.sum-*`；`.sum-page.has-bg` = 设了导出背景图时的作用域覆盖 |
| **levels.ts** | ★ 关卡管理页（2800+ 行）：关卡集/关卡列表（**每关依赖徽标行 + 整集汇总条**：`renderLevelList` 并行拉 `GET /api/sets/<set>/resource-stats`（失败降级为不显示，不阻断列表），卡片 `.m-deps` 徽标 `common01×23 · commonW4×2 · 自定义×1`（`depBadgesHtml`，other 不展示），工具栏下 `.m-deps-summary` 汇总 `common01 8关/56资源`（`depSummaryHtml`，整集并集去重）；关卡卡片勾选 + 工具栏「全选 / 批量删除所选 (N)」= 批量删除（先按关卡分组预览待删文件，确认后 `POST /api/level/delete-batch`，删除后重渲染列表）；**关卡分组展示**：有分组的关卡集按组分区（`m-group-section`，组顺序 = 各组在关卡序列中首次出现、组内 = 关卡顺序；无分组则维持平铺））、配置弹窗（基础/1P-4P 分数/截图）、音频弹窗（BGM/氛围/音效集/死亡特效）、关卡编辑页「汇总导出背景图」区块（上传到 `data/<level>/summary_bg~/`，Unity 忽略目录 → 不进 AssetBundle）、汇总页 + PNG 导出（DOM 快照，背景图 cover + 暗色遮罩内联在 `#sum-node` 上 → 预览与导出同源；按菜谱清单的菜系分组，缺少明确菜系的自定义菜谱按 category→subcategory 分组（`buildSummaryGroups`），组内默认分数升序；readme 说明区块（截图后、菜谱前）；**双视图 switch，内容互斥**（`#sum-view-switch`，复用 `.rl-view-switch` 样式，纯客户端状态不进 URL、模块级记忆跨重渲染）：「📋 全部菜谱」= 分组主体（**不含分工区块**）；「🧑‍🍳 分工模式」= 各已配置模式（双人/三人/四人）`assignmentModeBlockHtml` 为主体（未配置 → 空态 + 去分工模式按钮）；切换 = 重写 `#sum-node` 内层 → 导出 PNG 所见即所得（文件名带 `_分工汇总`）、「✏️ 编辑分工」按钮跳分工编辑页；导出倍率下拉 `exportScaleSelectHtml` 见 domSvgExport.ts）、工具历史弹窗（修复/依赖检查/测试布局/同步布局/写回历史 diff 恢复）。**「⇅ 调整顺序」弹窗 = 分组看板**：竖向分组区块（`openReorderModal`，每区 2~3 列卡片网格），可「＋ 新建分组」、组标题 ✏️改名 / ↑↓调整组顺序 / ✕删除（卡片移回未分组），卡片可在区内或跨区拖拽归组；「保存」按分区阅读序写入顺序（`api.reorderLevels`）与分组（`api.saveLevelGroups`，仅提交变更项，`""` = 取消）；新建关卡弹窗亦可填分组 |
| **summaryRecipes.ts** | 汇总页/分工页共用分组：原生、Web、统一版按清单 `type` 合并，遵循 `RECIPE_TYPE_ORDER`；缺少明确菜系的自定义菜谱按 `category→subcategory`；`category` 优先取 API 字段，缺失时从 `assetPath` 的 `custom_recipes/<category>[/<sub>]/` 解析（覆盖 commonW3/commonW2/LevelSets）；显示名取 `fetchCustomRecipeConfig`，缺配置回退 `CUSTOM_CATEGORY_ZH`/id 和 `CUSTOM_CATEGORY_ORDER`；每个分组/子分类内部按分数升序（`byScoreAsc`，同分稳定保持原顺序） |
| **levelAssignment.ts** | 🧑‍🍳 菜谱分工模式页（**关卡级严格路由 `/assignment/{set}/{levelId}`**，汇总页「🧑‍🍳 分工模式」经 `goAssignment` 整页跳转，可刷新/分享；标题落到具体关卡名）：左菜谱备选池（约 1/3，分组+分数排序，**条目两列网格**）+ 右玩家拖拽框（**两列网格：2P=2×1、3P=2+1、4P=2×2，固定高度+内部滚动**；HTML5 DnD：池→框 = 分配、框间 = 移动、拖回池/✕ = 移除；框内自动去重，已用菜谱池中置灰仍可拖；**落卡后显示完整菜谱卡预览** rlCardHtml + ✕ 悬浮角标）。2P/3P/4P 三套独立配置，JSON 落盘 `data/<level>/assignment~/assignment.json`（前端唯一读写方）；分工区块/导出图：玩家条目**从上到下**、每个玩家内部按汇总分组**子分类**，卡片**按宽度自适应换行（同 .rl-grid，不固定每行格数）**；导出图头部含**关卡名/场景名/作者/关卡截图**（`exportPng` 离屏 `createOffscreenStage` 1280px + `assignmentModeBlockHtml`，与汇总页分工区块共用渲染） |
| **richText.ts** | 汇总页 readme 富文本（仅文字）：`sanitizeRichTextHtml` 白名单净化（p/h2/h3/b/i/u/s/ul/ol/li/blockquote/br/a[href^=http]，未放行标签拆壳保文字、剥全部属性）+ contenteditable 编辑弹窗（execCommand 工具条、粘贴转纯文本）；存 `readme~/readme.json` |
| **dependencies.ts** | 依赖管理页：两级列表、`BundleAnalysis` 展示（缺失红/未用黄）、手动编辑原生 dependencies、依赖闭包。仅允许严格匹配 `^bundle[0-9]+$`；新提交非法项由前后端明确拒绝，后端在任何字段/网格写入前校验。历史非法项自动清理；commonW/custom_recipes/custom_content 均无例外。共享包分发清单独立管理。 |
| **customRecipes.ts** | 自定义菜谱管理页（1963 行）：卡片 + 分类侧栏、新建/编辑表单（组成多选/烹饪/装盘/图标/FBX+MTL+贴图上传/cm 校准/3D 预览）、分类管理。<br>2026-09-17：顶栏「🍞 统一面包皮」→ `openBunSwapModal`（`groupBunUsages` 把面包层按菜谱合并成行；目标三选一默认 `BUN_DLC8_ID`，切目标后整体重绘因「已是目标」行会变；调 `api.fetchBunUsage` / `api.replaceBun`）。只改本集 custom_recipes 资产，关卡 BurgerOptional/matchlist/依赖与场景食材箱不联动，弹窗底部固定提醒作者自行处理。<br>2026-09-23：顶栏「📦 资产瘦身」→ `openAssetOptimizeModal`（`api.fetchAssetOptimizeUsage` 概览贴图档位/模型面数分桶 → 材质贴图/图标各选档（128~1024，默认 256）+ 网格精度档（off~high，默认 medium）→ `api.optimizeCustomRecipeAssets` 只改 .meta 导入参数，源 FBX/PNG 不动、GUID 不变；结果弹窗逐项列 变更前→后；commonW2 后端不枚举） |
| **burgerMaker.ts** | 汉堡组装工作台（严格路由 `/custom-recipes/burger-maker/{set}[/{burgerId}]`，URL 中的 burgerId 自动载入已存成品）：顶部菜谱卡片实时预览（共用 `rlCardHtml`）+ 层层堆叠夹心（拖动排序、候选计数徽标）、夹心>32 层软上限提醒（含超规格实拍弹窗），调 `/api/burger/create`；候选面板按「面包/中间产物/成品菜/官方菜谱/官方食材」五组 + 徽标（DLC / bundle缺失 / 荐）+ 仅推荐/显示无模型筛选 + 👁 3D 预览 + 图标逐级降级（`candIconChain`）；「🥩 夹心工作台 ↗」新开一页跳 `/custom-recipes/filling-maker/{set}` |
| **sandwichMaker.ts** | 🥪 三明治组装工作台（严格路由 `/custom-recipes/sandwich-maker/{set}[/{sandwichId}]`）：toast 底层 + 夹心（optionalSOs）+ 酱料（sauceSOs）+ 容量/分数/装盘模型；保存走 `/api/custom-recipes/create|update`（`optionalKind=sandwich`），列表回显 `CustomRecipeSummary.toastId/fillingIds/sauceIds/...`。上游 2026-11 `CustomRecipeOptionalSandwichSO` / `ICustomRecipeOptional` 的编辑入口。 |
| **fillingMaker.ts** | 🥩 夹心工作台（`/custom-recipes/filling-maker/{set}[/{fillingId}]`）：关卡集选择 + 本集夹心列表 + commonW2 共享夹心只读参考 + 新建/编辑/预览/删除。**不自实现编辑逻辑**，直接调 `renderRecipeForm(..., {mode:"filling"})`，编辑器改动自动继承 |
| **textureEditor.ts** | 夹心贴图编辑器（1024×1024 canvas）：取色纯色填充 / 上传图片 / 画笔涂抹 + 撤销；「🔍 预览模型」用模板 FBX 字节 + 当前贴图 File 实时 3D 渲染（不落盘） |
| **recipeModelPreview.ts** | 菜谱 3D 模型预览共享实现（原为 customRecipes.ts 私有）：`modelResourceBase` / `openRecipeModelPreview` / `fetchTemplateMeshBuffer`（带缓存）/ `previewLocalModel`（本地 ArrayBuffer + File，零服务器往返） |
| **recipeList.ts** | /recipes 入口：全量菜谱分组陈列、筛选、双视图、PNG 长图导出 |
| **recipeCard.ts** | 菜谱卡片共享 UI：`computeCardGroups`（优先后端 cookingGroups，回退前端镜像推导） |
| **recipeGroups.ts** | 烹饪分组算法前端镜像（**三处镜像**之一）：`deriveCookingGroups/deriveCompositionGroups/STEP_UTENSILS` |
| **recipeCardCustom.ts** | 自定义菜谱卡片归一化 |
| **recipeTypes.ts** | 菜谱类型中文名与排序（`RECIPE_TYPE_ZH`） |
| **ingredientLabels.ts** | 食材来源分组徽标、可见性过滤、食材分类 |
| **autoScore.ts** | 自动评分：官方 448 星级数据点拟合（单菜耗时=食材数×9.2s+步骤×10.6s+5.1s；人数效率 1.0/1.65/2.3/2.6；星级比例 0.26/0.58/0.91/1.43） |
| **summaryExport.ts** | ~~汇总页 PNG 导出~~（2026-09-15 删除，并入 domSvgExport.ts） |
| **domSvgExport.ts** | ★ 通用「DOM → SVG 快照」PNG 导出引擎：遍历**实时渲染的 DOM**（getBoundingClientRect / getComputedStyle / Range.getClientRects）生成纯 SVG 再光栅化 —— 导出即所见，不再手抄 CSS 常量重排版。汇总页（`#sum-node` 直拍）与 /recipes 整页导出（离屏 `createOffscreenStage` 克隆 + 补页头）共用。仍坚持**不用 foreignObject**（Chrome 会污染 canvas）。文字用 `textLength+lengthAdjust="spacing"` 钉死实测行宽（消除字形步进漂移）、`text-shadow`/`filter: drop-shadow` 走 `feDropShadow`；自检页 `public/export-selftest.html`（仅 dev：三栏 DOM / SVG / difference 混合，全黑=像素级一致） |
| **levelShotExport.ts** | 关卡集截图长图导出 |
| **modals.ts** | 通用弹窗框架 + 领域选择器（食材单选/多选、FoodSpawner、随机食材箱、菜谱选择器） |
| **busy.ts** | 全局忙碌遮罩（引用计数 + withBusy） |
| **envStatus.ts** | 启动环境自检（`/api/env/status`）缓存 |
| **changelog.ts** | /changelog 页：解析 UPDATE_LOG.md 渲染时间轴 |
| **guide.ts** | /guide 页装配：侧栏+正文+搜索+pushState 翻页 |
| **history.ts** | 泛型撤销栈（undo/redo 双栈，限 20） |
| **snap.ts** | 吸附数学：footprint 边缘贴格、中心 pivot 半格奇偶格吸附 |
| **stacking.ts** | 锅具叠放规则：hostRule 匹配、盘→桌 Y≈1、锅→灶 Y≈0.6；`drawLayerForItem` |
| **raft.ts** | 木筏官方双格点拼板算法：主格 + 半格对角偏移次格点 |
| **floorColors.ts** | 地表配色、背景主题表 `BG_THEMES`、主题→水面/背景 prefab 映射、死亡类型↔主题推断 |
| **floorMaterialLabels.ts** | 地板材质中文显示名 |
| **displayLabels.ts** | 目录名兜底清理（`tidyCatalogNameZh`）；完整翻译以 `scripts/data/names-dictionary.json` 为 SSOT |
| **itemColors.ts** | 俯视图物品配色 + 透明叠放物/实色载体判定 |
| **modelPreview.ts** | three.js 3D 预览弹窗（1042 行）：FBX/OBJ+MTL、OrbitControls、参考标的物、虚拟包围盒、自动适配目标尺寸（盘 85cm/杯 37cm） |
| **modelUnits.ts** | 模型单位体系（1 单位=1m=100cm）与足迹/缩放换算 |
| **fbxTextureRename.ts** | 浏览器端二进制 FBX 贴图引用改名（+endOffset/propListLen 修正） |
| **mtlTextureRename.ts** | OBJ/MTL 贴图引用改名 + OBJ 补 mtllib 声明 |

内置沙拉的六个子组由 `recipeGroups.ts` 的 `deriveSaladSubgroups/groupSalads` 计算，镜像 `build-catalog.mjs` 与后端 `ComputeSaladSubgroups`（只读 `saladSubgroups`）。先去掉三套芥末/番茄酱 ID，非酱叶食材非空且全部属于 `LettuceSO/TomatoSO/CucumberSO` 时独占返回 `non_dlc11_official`（非DLC11官方沙拉）：剧情 3 道及其 9 道酱扩展共 12 道，不再进入其它子组。其余 `mustard_only/ketchup_only/both_sauces/no_sauce` 按芥末/番茄酱叶食材互斥分组，`official` 是官方来源（`isCustom=false`）的交叉视图；各组数量为 23/23/23/27/6，新组 12，官方 6 道仍交叉无酱，父组唯一总数 108。本关自定义沙拉不进入内置分组。菜谱清单与编辑器选择/已选弹窗复用相同规则，父组按唯一菜谱 ID 计数，重复卡片按 ID 同步勾选；搜索、分数、来源、DLC 去重仍先过滤再分组。静态扫描包含 commonW3 的 `custom_recipes/salad`，名称来自同库 `names.json`，无新 API 或版本变更。

### 4.2 src/editor/（关卡编辑器核心）

**骨架与状态**

| 文件 | 职责 |
|---|---|
| **dom.ts** | 路由标记计算；layout 页完整 DOM 模板；`dom` 11 元素引用 |
| **state.ts** | 状态单例 `S`；`EditorItem/EditorFloor`；`EditorSnapshot`；`CELL`、`AIR_WALL_BASE_Y=1.132`、`FOOTPRINT_BY_ID`（100+ 条） |
| **init.ts** | `init()`：健康检查→加载目录→构建调色板→绑定工具栏→setupCanvas→加载场景→桥看门狗；`setLayer()` |
| **status.ts** | 状态栏文案 |

**坐标与渲染**

| 文件 | 职责 |
|---|---|
| **coords.ts** | 世界↔画布换算、`COORD_ORIGIN_OFFSET {3.5,-1.5}`、吸附摆放、footprint 解析、火锅大锅换算、uuid/escHtml |
| **render.ts** | `draw()` 总入口：网格/坐标轴/按层绘制/框选/动画覆盖/相机视锥；分屏模式**强制**按玩家位置绘制最多 4 个彩色镜头参考（主镜头参考隐藏，玩家处标注镜头编号）；`computeLevelBounds` |
| **renderItems.ts** | 单物品绘制（footprint 矩形+图标+徽标）、绘制排序、`hitTestAll`、缩放手柄、传送门/开关/终端连线（传送门连线：单向单箭头 / 双向双箭头，门上「入/出/双」角标） |
| **renderFloors.ts** | 地板绘制（材质色/主题/贴图平铺/图片/着色/空气地板）、接缝、可行走区、击杀面、命中测试 |
| **labels.ts** | 画布文字/图标标签工具（换行、食材箱食材图） |
| **iconCaches.ts** | 图片缓存（异步加载回调重绘）；`loadQuestionMarks` 拉 `/api/catalog/questionmarks` |
| **ui/decor3dPreview.ts** | 打开统一预览并切到 3D 页签（模型未导出时返回 false） |
| **ui/decorPreviewLightbox.ts** | 装饰统一预览弹窗：正面/背面/3D 页签，默认正面；2D 优先 `detail` 高清图（回退 192），3D 点击时才加载 OBJ/MTL；图片/模型请求显示加载动画与进度条；2D 支持缩放/平移，3D 用 OrbitControls |
| **decorPreviewCache.ts** | 装饰缩略图缓存中枢：`/api/web-assets/decor/manifest.json`（guid→front/back + version）、后台并发预热正面图到浏览器 HTTP 缓存、按 guid+视图记录成功/失败；卡片 `<img loading=lazy>` 命中缓存，缺失时回退食材/菜谱图标或占位字 |

**中文名 / 装饰预览 / 网页 3D 高度修复**

普通物件在 `itemBounds.ts` 与 `scene3d/meshItems.ts` 中对 `height/baseY` 应用 `scale.y`；地板、surface、water、airwall 等保留专有逻辑。木梯目录高度/底偏移为 `7.798/-3.899`，不再用矮占位高度显示。中文名补齐、OBJ 实测同步及导出取景/缺失诊断规则见 [素材库 §2.1c](04-素材库-Assets-common系列.md#21c-中文名装饰预览与实测高度修复)。

场景对象与预览产物分别核对：缺图不代表对象不存在，需读取 `GET /api/web-assets/decor/manifest.json` 并与源 guid 对应；真正无 mesh 的资源不能伪造模型。8 项运行时生成的食物外观已补临时预览，源对象不变；本轮结果及剩余原因见 [装饰物清查记录](2026-11-20-装饰物显示与中文名清查.md)。

本轮既有验证：Web build 已通过，C# 4.0 / net35 编译 0 errors；真实 canvas 浏览器检查 39 项通过，四个梯子节点可见，目标 `(3)` 可拾取且坐标未变。以上为已有验证结果，文档同步无需重跑构建。无新增 API、MCP 工具或 API schema。

**交互**

| 文件 | 职责 |
|---|---|
| **input.ts** | 画布全部鼠标/键盘交互（1458 行）：拖放、点选/框选、重叠候选、平移缩放、移动/缩放、右键菜单、快捷键（含输入框焦点守卫）、动画层拾取 |
| **selection.ts / selectionTransform.ts / selectionHeight.ts / selectionAirWallHeight.ts / selectionTravelator.ts** | 选区读写 / 批量旋转/随机旋转/聚散/微移 / 高度调整 / 空气墙高度 / 传送带速度 |
| **clipboard.ts** | 复制/裁切/粘贴（网格对齐增量、批次轮转避让、地板连带 surface 物品） |
| **clipboardPaste.ts** | 同页/跨页共用的批次粘贴 helper（新 instanceId、网格偏移、物品内引用重映射） |
| **crossTabClipboard.ts** | 跨标签页素材剪贴板（localStorage + BroadcastChannel）：复制时旁路同步；`Ctrl+Shift+V` 粘贴素材 + switchLinks / coaxialLinks / buttonEvents（不含动画组） |
| **historyOps.ts** | undo/redo 与脏标记（快照含动画/联动/相机/灯光） |

**领域逻辑**

| 文件 | 职责 |
|---|---|
| **catalog.ts** | 目录查询中枢：物品分层（layoutTier/surfaceTier/theme）、背景水面判定、柜台外观候选、食材 id↔guid↔名称 |
| **items.ts** | 物品领域（802 行）：`enrichItem`、吸附移动、旋转/删除、玩家/工作台碰撞检测、空气墙、`addFromCatalog`（含 stack 吸附/组合/stub 初始化） |
| **floors.ts** | 地板领域（716 行）：`finalizeFloor`、材质名匹配修复、**载入合并**（木筏拼板→地板矩形、主题地板物品→地板对象）、`syncBackgroundForTheme` |
| **floorHeight.ts** | 行走面高度约定（镜像后端 FloorWalkY）：`floorWalkY`、高度分层索引、`floorHeightAt` |
| **floorPalette.ts** | 地板/背景层调色板 + 画布底部地板信息条 |
| **floorEditorModal.ts** | 地板详情弹窗（约 900 行）：尺寸/材质/着色/图片地板（tile/stretch/warp）/平铺/主题信息；实心材质地板另有「表面参数」两行（金属度/光滑度滑杆 + 渲染模式四态下拉 不透明/镂空/渐隐/透明，各自独立开关 + 统一重置，未启用灰显材质基线；3D 预览 `meshFloors.ts` 换 MeshStandardMaterial/alphaTest/premultipliedAlpha 实时反演） |
| **palette.ts** | 调色板构建：分组、搜索、双击武装 N 连放、变体家族归并卡片；装饰层左侧调色板「预览：无/小/中/大」四档，以及素材库多选（common01–04、commonW1–W6，空选=全部；与「尺寸」「分组」同行自适应）：卡片显示 Unity 渲染大图 + 占格/高度 + 尺寸徽标 |
| **combos.ts** | 联合组合定义（一次放置多物品+自动联动）：饮料机/酱料机/断头台/传送门成对/热源+石炉/压力地板+DLC5 自动门（按住式，`advanceMode="hold"`）。默认输出食材一律经 `ingredientGuidById()` 解析（别名感知 + 去重），**禁止 `find(i => i.id === id)` 精确匹配** |
| **itemVariants.ts** | DLC 换肤变体表：调色板只显示基础版，右键切换变体 |
| **stubControls.ts** | Stub 参数中枢（1311 行）：`STUB_KIND_BY_PREFAB_ID`、锅具计时、柜台外观/开关材质选择、开关/压力开关/莲花压力地板调色（未按下/按下双色，乘法染色并保留原贴图/原材质高光）、`wireStubControls`；按钮控速块（`speedControlBlockHtml`/`wireSpeedControl`，步带/传送带共用：档位列表增删改 + 启用开关）、生成器按钮批次块（`ctx-fs-btn/count/cooldown`）；`isButtonPollingStubTarget`（stub 轮询目标判定）并入 `isSwitchLinkTarget` 白名单——步带/传送带（已启用控速）与食材生成器（已启用按钮批次）可作直连目标，触发名自动置空 |
| **stubRefs.ts** | 物品间 stub 绑定引用的统一重映射与孤儿清理 |
| **servingLinks.ts** | 上菜台↔回收台（盘/杯/马克杯/餐盘四类）1 对多绑定 |
| **teleportalLinks.ts** | 传送门方向模型与配对改写的唯一收口：`teleportalRole`（two/entrance/exit/unbound）、`teleportalEntrancesOf`、`setTeleportalPairDirection`（对级「双向传送」开关）、`releaseExitOnlyPartner`、`computeTeleportalLabels`；方向语义 = 出口指向 + `exitOnly`（出口门回指入口只是防 NRE 的占位） |
| **buttonLinks.ts** | 按钮 ↔ 动画组联动（顺序/锁定/共轭对）、孤儿清理 |
| **buttonEvents.ts** | 按钮 → 事件组顺序广播 |
| **coaxialControls.ts** | 同轴按钮组右键编辑块（成员/时间窗 0.35~5s/目标机器，挂在开关参数面板）；`cleanOrphanedCoaxialLinks` 在 buttonLinks.ts |
| **randomTriggerControls.ts** | 随机触发器（3.9.0）：右侧「触发源」Tab 底部节点列表 + 编辑弹窗（输入信号名/冷却/分隔符/源按钮多选/候选表格=权重+信号名+目标三选[自身/物品/RT 节点]+参数模式子表单[固定/候选/随机字符串/随机 N 位整数/数值区间]）；`cleanOrphanedRandomTriggers` 失效引用清理；状态 `S.randomTriggers`（文档级 `randomTriggers`，仅全量写回） |
| **recipeKnowledge.ts** | 菜谱→道具需求（前端侧）：餐洗链、奶油喷罐/汽水机/饮料机需求判定、中间产物自动分配。**机器可输出食材清单的唯一数据源**（`DRINK/SODA/CONDIMENT_MACHINE_INGREDIENT_IDS` + `dispenserIngredientIds(prefabId)`）——各清单一律写「目录现行 id + common03 正式版 id」两代写法 |
| **cameraLight.ts** | 相机弹窗（三个顶层 tab：📷 相机视野 / 🎬 进场动画 / 🔲 多镜头分屏）。视野 tab：背景色 + FOV 即时反映、出发点位置；分屏 tab：「多镜头分屏」复选框 = `cameraInfo.splitScreen`，按厨师数量自动 1/2/3/4 镜头，开启时显示「镜头 1~4」分页独立参考（启用/隐藏、相对玩家 X/Y/Z offset、FOV、大小，含「↺ 默认」重置）；进场 tab：下拉 = `cameraInfo.intro.mode`（vanilla/none/pullBack/rotateLeft/rotateRight/focus/tour/dollyIn/dive/orbit(左/右环绕两个选项)/raft/space），自定义模式显示时长/起始距离（orbit 下标签=环绕半径）/旋转幅度/俯冲高度/环绕角度参数，`normalizeIntroConfig` 归一化默认值；focus「📍 画布选点」与 tour 的 A/B 点选按钮关闭弹窗进入一次性选点（`S.pendingCameraTargetPick`（"focus"|"tourA"|"tourB"），input.ts 消耗画布点击按吸附步长取整 → `applyCameraTargetPick` 写入并重开弹窗回进场 tab，Esc 取消；render.ts `drawCameraIntroMarkers` 在画布上画聚焦标记 / 巡回 A→B→归位虚线 / orbit 圆弧 / dive·dollyIn 远端直线）；**右栏顶部「动画演示」16:9 横向 canvas（`startIntroDemo`）**：俯视示意（厨房矩形位于相机视轴地面落点 h/tan(pitch) + 相机球带朝向线 + 目标球 + 路径虚线 + 进度条），运动公式与 `BuildPathClip` 烘焙一致（折线 = 段距比例 + 每段 easeInOut；orbit 弧 = 段内 linear + 全局 easeInOut 重映射防蠕动；dive 球大小随高度；vanilla/raft/space 固定 5m 拉近示意 + 待机摆动），rAF 循环（末尾停 0.8s，canvas 摘除自动停），参数改动即时反映；分屏开启时进场配置禁用并提示不可见 |
| **testLayout.ts** | 测试布局一键生成（30×16 地板 + 全部食材箱/核心道具/菜谱） |
| **gridAlign.ts** | 一键网格对齐（核心层/地板层，工具栏「图层显示」右侧）：`alignCurrentLayerToGrid()` 对齐当前层全部物件（无视选中状态）；物件对齐到最近的格子、填满整格——角贴可见网格线角（(k+0.5)·CELL 点阵，锚 GridInfo 原点）：奇数跨距中心落整格点（如 6.00/-1.20）、偶数跨距中心落两格之间、<1 格小件中心贴整格点、木筏拼板贴整格点；火锅灶台/大锅 stub 偏移保持；一条 undo 整体可撤回；`syncGridAlignUI`（非核心/地板层置灰）+ `wireGridAlign` |

**序列化与场景 IO**

| 文件 | 职责 |
|---|---|
| **serialize.ts** | 写回序列化：`serializeItemForDoc`（剥离编辑器字段、stubKind 补全、食材装饰迁移）、`buildRaftItemsForDoc/buildThemedItemsForDoc`、`buildDocument(scope)`（items/decor/floors 作用域裁剪） |
| **sceneIO.ts** | 场景生命周期（681 行）：`loadScene→applyLayoutDocument`（过滤/去重/主题推断）、`saveToUnity`（**三重前置校验**：玩家碰撞/工作台重叠/同位堆叠 → 作用域写回 → 死亡主题/击杀面 → 重载）、`restoreWriteBackSnapshot`、`syncLayoutFromScene`、`startBridgeWatch`（3s 轮询 3 连败弹窗） |

**动画层**

| 文件 | 职责 |
|---|---|
| **animControl.ts** | ★ 动画组编辑器（最大模块）：组/成员/路径点数据、时间轴模型（startTime 并行 + 旧 delay 迁移）、事件类型（move/wait/lift/drop/rotate/shake/flash + scale 缩放/tilt 翻转/orbit 公转/fade 淡入淡出（隐身/显型，CustomStub.FadeDriver 驱动材质 alpha）；快捷预设下拉：隐身（慢慢变淡）/显型/弹跳/晃动/自转/公转）、事件级缓动（`easeValue` 与烘焙端 `EaseValue` 同公式，含 easeOutBounce/easeInOutBack）+ waypoint 级贝塞尔控制点（右键「段弧线」拉出，画布菱形可拖拽，`clipPos` 与烘焙同公式插值）、互斥通道（lift/drop=Y 类、move/orbit=XZ 类各自避让）、前端预览模拟（play/scrub/step；`PreviewPose` 含 rotY/tiltX/tiltZ/scale/alpha 叠加通道 + orbit 接管通道）、画布覆盖层（orbit 圆心十字可拖拽+虚线圆轨道、贝塞尔曲线+控制点把手）、3D 联动（`scene3d/anim3d.ts`：orbit 圆环、曲线、ghost 缩放/翻转经 `applySceneEuler`、透明度乘 alpha） |
| **builtinAnimDecor.ts** | prefab 内嵌环境动画装饰知识表（蝴蝶/灯笼/水车等） |
| **npcAnimations.ts** | 自带动画 NPC 知识表（服务生/月亮 NPC/面包人） |

**面板与 UI**

| 文件 | 职责 |
|---|---|
| **panels.ts** | 右侧面板：物品清单（分组/点击定位）、Tab 切换、面板宽度拖拽与折叠（localStorage） |
| **ui/detailPanel.ts** | 物品点击浮动详情卡：stub 参数区 + 变体切换 + 联动摘要 |
| **ui/contextMenu.ts** | 右键菜单：微移/旋转/删除/批量高度/变体/动画控制/路径点/参数项。聚焦单个装饰物（点选或右侧列表跳转）时在画布右上角持续显示缩略图（`ui/decorContextPreview.ts`；右键菜单挡住该角时改放到不压住菜单的空位）。列表点击会把 2D/3D 镜头对准该物品。食材/成品菜用彩色图标，其余用 /api/web-assets/decor/front/<guid>.png 正面大图；详情面板左右并排显示正/背双视图；装饰物右键提供独立一行「🖼 预览」（统一弹窗） |
| **ui/overlay.ts / ui/pickTip.ts / ui/pickOverlap.ts** | 浮层隐藏 / 通用候选选择 / 重叠候选封装 |
| **ui/recipesDialogs.ts** | 菜谱管理大弹窗（六 Tab，面板已加宽至约 1560px/92vh）：select/selected/autofill（按菜谱自动补道具）/optional（含无效条目检测：重复注册/自定义菜谱残留 → 警告条 + 🧹 一键清理）/matchlist/orderseq（订单顺序 v2 卡片化 UI，4.0.0.18，原 4.7.0：**组 tab 切换/拖拽排序（→按序/🎲随机标记，圆点颜色与预览一致）**；组面板 = 模式 + 抽菜数（`全部出完 N=本组数量` 或自定义 N 1~999，每组独立）+ **与「选择菜谱」同一套完整 rl-card（角标序号、拖拽排序、✕ 移除）** + **多选添加面板（本关菜谱按一级分类/二级类型分组，沙拉保留子分组；分类头「全选本类」、类型头「全选」、顶部「全选全部 / 清空选择」，支持搜索、折叠与已选/总数统计）**；结束行为 loop 循环 / pingpong 钟摆倒序 / stop 停单 + **分组配色序列预览（每组每次最多展示 2 道菜，随机组只展示抽菜数，组号圆标同色）**；增删/切组/改模式后保留滚动位置与搜索焦点，删除非空组二次确认；存 `order_seq~/order_seq.json`（`fetchLevelOrderSequence/saveLevelOrderSequence`），随写回/导出烘焙进场景；未启用 = 原版加权随机出单；**选择菜谱批量按钮**：一级分类头「全选本类」/ 二级类型组头「全选」只勾选当前搜索/筛选/去重后可见的卡片，全部已选后切换为「取消本类 / 取消全选」，组头 已选/总数 按 recipe id 唯一统计且初次渲染即为准确值） |
| **ui/utensilManager.ts** | 锅具管理弹窗：按菜谱自动装填 allowedIngredientGuids、一键同步 |
| **ui/screenshotModal.ts** | 关卡截图：预览/选图/画布拖拽裁剪/JPEG 压缩/base64 上传 |
| **ui/depsCheck.ts** | 依赖状态检查弹窗（读 envStatus 逐项展示） |
| **ui/constants.ts** | 燃烧器火焰模式、传送门颜色名 |

**原味松饼自动装填**（`recipeKnowledge.ts` / `utensilManager.ts`）：隐式面糊仅匹配原版 `Cake_Plain_SO`（`!isCustom`、`FryingPan`、叶食材恰为 `FlourSO`+`EggSO`），使用 `Web_MixedFlourEgg`；不参与其他面粉/鸡蛋菜谱的泛化匹配，显式组成引用仍有效。锅具管理「按菜谱自动填充」按完整已选菜谱合并输入：仅原味松饼时煎锅填面糊 GUID、容量 1，搅拌碗填面粉/鸡蛋、容量 2，生面粉/鸡蛋不进煎锅。混选菜谱缺面糊、需回落原生 lookup 时，`clear` 优先清空终锅许可表，补充中间产物遍历也不会重新填回；容量按单份最大用量。普通菜谱保存另有后端安全追加，不能代替完整混选装填；写回后读回 `cookingUtensil.allowedIngredientGuids` 验证。

### 4.3 src/guide/（功能说明页）

| 文件 | 职责 |
|---|---|
| **types.ts** | `GuideBlock`（paragraph/steps/bullets/callout/table…）与 `GuideNode` 树 |
| **content.ts** | ★ 全部文档内容（1188 行）：9 章 GUIDE_TREE（总览/快速上手/顶栏/关卡编辑器/关卡管理/自定义菜谱/菜谱清单/食材图标/环境依赖） |
| **render.ts** | 页面渲染：侧栏、正文、全文搜索、事件绑定 |
| **icons.ts** | 图例动态块：代表食材/菜谱/锅具图标样例 |

---

## 5. 与后端通信清单

约定：全部 `fetch` 相对路径；`readApiJson` 统一解析（HTML → 桥过期错误）。**桥离线时目录类接口回退 `public/` 静态 JSON**（schemaVersion 对齐检查）。

### 5.1 编辑器核心（/layout）

| 方法 | URL | 说明 |
|---|---|---|
| GET | `/api/health` | 3s 轮询看门狗 |
| GET | `/api/level-sets` | 关卡场景清单（集内按 LevelSetInfo.levelInfos 游戏内顺序，未登记场景排在末尾） |
| GET | `/api/scene/layout?assetPath=` | LayoutDocument（items+floors+walkable+deathInfo+animControls+switchLinks+buttonLinks+buttonEvents+coaxialLinks+cameraInfo+lights） |
| POST | `/api/scene/layout?snap=&syncWalkable=&only=` | 写回（only=""/items/decor/floors 作用域）；返回 `{warnings}` |
| POST | `/api/scene/repair-broken?assetPath=` | 移除损坏实例 |
| GET | `/api/grid` | GridInfo |
| GET | `/api/catalog/floor-materials?levelSet=` / `ingredients` / `questionmarks` / `questionmarks/icon?guid=` | 目录 |
| GET/POST | `/api/level-recipes` | 关卡菜谱读写 |
| GET | `/api/level/optional-presets`（含 `pastaToppingGuids`：commonW5 意面料一键填充）；POST `/api/level/optional-items`、`/api/level/matchlists`、`/api/recipes/compute-burger-optionals`、`/api/recipes/compute-pizza-optionals` | 可选部件/匹配表 |
| POST | `/api/scene/death`、`/api/scene/killplane` | 死亡主题/击杀面 |
| POST | `/api/level/image-upload`；GET `/api/level/data-file?path=` | 图片地板 |
| GET | `/api/level/assignment?assetPath=`；POST `/api/level/assignment-save`、`/api/level/assignment-clear` | 菜谱分工配置（汇总页「分工模式」页读写；`assignment~/assignment.json`） |
| GET | `/api/level/readme?assetPath=`；POST `/api/level/readme-save`、`/api/level/readme-clear` | 汇总页 readme 富文本（`readme~/readme.json`，净化 HTML 仅文字） |
| GET | `/api/writeback/history`、`/detail`、`/doc?side=` | 写回历史（恢复到画布） |

### 5.2 关卡管理（/manage）

| 方法 | URL | 说明 |
|---|---|---|
| GET | `/api/sets`、`/api/sets/{set}/levels`、`/api/level?assetPath=` | 列表/详情 |
| POST | `/api/set/create / delete / info` | 关卡集 |
| POST | `/api/level/create / info / config / audio / delete / delete-batch / reorder / rename / screenshot-upload` | 关卡 |
| GET | `/api/level/group?assetPath=`；POST `/api/level/group-save` | 关卡分组（`group~/group.json`）；分组看板保存时同时写顺序 `reorderLevels` + 分组 `saveLevelGroups` |
| GET | `/api/level/delete-preview?setName=&levelId=` | 删除预览 |
| POST | `/api/level/delete-preview-batch`（`{setName, levelIds}`） | 批量删除预览（按关卡分组返回待删文件） |
| POST | `/api/reload` | 触发 Reload Pseudo Assets |
| POST | `/api/set/export`；GET `/api/set/export/status`、`/download?setName=&fileName=` | 异步导出（轮询+下载） |
| GET/POST | `/api/set/stub/status?set=`、`/api/set/stub/copy`、`/api/set/stub/compile` | CustomStub |

### 5.3 音频 / 依赖

`GET /api/catalog/music | audio-directories | ambiences | death-effects`、`/api/audio/exports`、`/api/audio/stream?path=`、`/api/level/bundles?assetPath=`（BundleAnalysis）、`/api/icons/status`、`/api/env/status`

自定义 BGM（`api.fetchCustomMusic / uploadCustomMusic / deleteCustomMusic / getCustomMusicStreamUrl`）：`GET /api/level/music/custom?set=`、`POST .../upload?set=&file=`（浏览器端压缩为 OGG/WAV 后上传）、`POST .../delete`、`GET .../stream?set=&file=`。编码在 `src/audio/encode.ts`（decodeAudioFile + encodeBgm，预设 BGM_PRESETS：OGG 7 档 VBR q-1~q8 + WAV 3 档，下拉按格式分组、`recommended` 为默认；wasm-media-encoders 内联 base64 离线可用）。静态托管（无桥）时上传区整体隐藏。

### 5.4 自定义菜谱 / 汉堡

`GET/POST /api/custom-recipes*`（config/list/references/create/update/delete/upload-icon/upload-model/model-files/diagnose/debug-scan/icon/category-*）、`GET/POST /api/custom-content*`（templates/meta/list/catalog/icon/model-source/create/update/delete）、`GET /api/burger/definitions`、`POST /api/burger/create / definition/update`

### 5.5 静态数据（桥无关）

`/catalog.json`（+items.0~12 分块）、`/recipes.json`（+分组文件）、`/ingredients.json`、`/cooking-steps.json`、`/counter-appearances.json`、`/switch-materials.json`、`/bundle-manifest.json`、`/UPDATE_LOG.md`、图标 `/icons/**`——目录 JSON 由 `scripts/build-catalog.mjs` 生成。

**Web 导出产物（不再走静态资源）**：`GET /api/web-assets/manifest`（聚合发现）、`GET /api/web-assets/decor/manifest.json`、`GET /api/web-assets/decor/front|back/<guid>.png`（192 缩略图）与 `GET /api/web-assets/decor/detail/front|back/<guid>.png`（1024/1536/2048 高清详情，查看器按需加载）、`GET /api/web-assets/decor/models/<guid>/model.obj|mtl`（3D 预览，按需加载）、`GET /api/web-assets/food-icons/manifest.json` 与 `GET /api/web-assets/food-icons/recipes|ingredients/<id>.png`（菜谱/食材订单图标原图，不放大；菜谱页导出卡片与「导出图标」使用，页面列表仍用 `/icons/`）、`GET /api/counter-skins/icon/<file>.png` 与 `/api/counter-skins/icons/manifest.json`（桌台图标）、`GET /api/counter-skins/3d/<name>`（桌台 3D）、`GET /api/audio/exports` 与 `/api/audio/stream?path=`（音频）。产物统一在 `<repo>/exports/`（git 忽略），由 Unity 导出器生成；装饰无网格/空壳资源被跳过，前端回退食材/菜谱图标或首字占位。详情面板对装饰物左右并排显示正面/背面，调色板与右键预览默认正面。

---

## 6. 数据模型（types.ts 摘要）

### 6.1 LayoutDocument

```
LayoutDocument {
  sceneAssetPath: string
  items: LayoutItem[]            // 物品（核心/装饰/surface 层）
  floors?: FloorObject[]         // 可编辑地板/背景平面
  walkable?: WalkableRect[]      // 只读可行走矩形（solid|ice）
  deathInfo?: DeathInfo          // water|goo|fall + 击杀面
  animControls?: AnimControlData // 动画组（旧键 moveControls 兼容）
  switchLinks?: SwitchLink[]     // 开关→机器
  buttonLinks?: ButtonLinkData   // 按钮→动画组
  buttonEvents?: ButtonEventData // 按钮→事件组
  coaxialLinks?: CoaxialLinkData // 同轴按钮组（≥2 按钮时间窗内集齐→目标广播）
  cameraInfo?: CameraInfo|null   // 背景色+FOV；splitScreen=多镜头分屏；splitScreenCameras[]=每镜头独立参考；intro=进场动画
  lights?: LightInfo[]           // Art/Lights 非 prefab 灯光
}
```

### 6.2 LayoutItem（编辑态 EditorItem 附 _editorKey/_wx/_wz）

核心字段：`instanceId`（`u:xxx` 场景既有 / `new:xxx` 前端新建）、`hierarchyPath/parentPath`、`prefabGuid/prefabAssetPath`、`localPosition/localRotation XYZ/localScale`、`footprint{cellsX,cellsZ}`、`walkable`、`stubKind`。

**Stub 多态**（按类型挂一个可选参数对象，对应 Unity 侧组件）：`dispenser`（含随机箱 randomItemGuids+weights+问号样式）、`foodSpawner`、`conveyor`、`teleportal`、`cookingUtensil`（容量+allowedIngredientGuids+cook/burn/mix/overMixTime）、`travelator`（speed + timedReverse 定时反转：enabled/forwardSeconds/backwardSeconds/startReversed/turnAngle 转角°（180=掉头 ±90=转弯），秒数下限 1，2026-09-13）、`flamethrower`、`cleanPlateStack`、`burner`、`player`、`servingStation`、`plateReturn`、`switchStub/pressureSwitch`、`terminal`、`heatedOven`、`cannon`、`timedSwitch`、`meshWithMaterial/soArray`、`airWall`（1×1×1.132m）。

### 6.3 FloorObject

`surfaceKind`（solid/raft/ice/snow/sand/alien/walkway/carpet/background…）、`meshType`（plane|quad|prefab）、材质 guid/名、格数、主题地板 `prefabScale*`、`tintColor/tintEnabled`、图片地板 `imageTexturePath/imageMode(tile|stretch|warp)/imageOpacity/imageRotation`、`materialTilingW/D`、实心材质地板 PBR 覆盖 `pbrOverride/metallic/smoothness` 与渲染模式覆盖 `renderModeOverride/renderMode`（0..3，后端变体材质名 `_rm#`/`_m##_s##` 后缀往返；未覆盖时数值为材质基线展示值）、`airFloor`。

### 6.4 动画组 AnimGroup（时间轴模型）

组 → 成员（item/floor/object InstanceIds + memberOffsets 平行轨道相位 + memberStatic）→ `waypoints[]`（世界 XZ + 停留/段时长）→ `events[]`（move/wait/lift/drop/rotate/shake/flash；`startTime` 绝对时间轴，重叠即并行烘焙为组合 clip；move 挂 waypointIds + loop/pingpong）。整组可循环 + 外部触发器（start/cancel/end/finishedTrigger）。写回时由 Unity 烘焙为原生 Animator。

**摇杆操控组（`groupKind: "pilot"`，v10）**：无 waypoints/events，额外两字段 `terminalInstanceId`（绑定的摇杆 item id，权威=组→终端；摇杆右键「控制目标」下拉的 🎮 选项与组 ⚙ 设置页共用 `setPilotTerminalBinding` 单一入口，与条目级 `terminal.pilotableObjectInstanceId` 互斥）+ `moveSpeed`（默认 2.5）。组编辑器仅「🧩 成员 / ⚙ 设置」两页（无时间轴/路点/预览；摇杆下拉空时禁用并提示先在「核心 · 摇杆」分组放置）；组卡片 🎮 徽标 + 未绑定摇杆/无地板告警；画布画成员包围盒虚线 + 🎮 徽标，`drawTerminalLinks`（2D/3D）画摇杆→组质心紫线。摇杆灯（ControlTerminal_Marker，`stubKind="MarkerLight"`，`STUB_KIND_BY_PREFAB_ID` 兜底新放置件）：`markerLight.joystickInstanceId` 绑到摇杆（灯/摇杆任一侧右键可设，1:1），运行时灯色跟随占用（WebCustomStubRuntime.JoystickMarkerLink）；画布/3D 绿色 💡 连线（drawMarkerLightLinks）。保存前校验（sceneIO）：未绑定摇杆/成员跨动画组与摇杆组/partId 均阻断；孤儿清理（cleanOrphanedAnimControls + cleanOrphanedStubRefs + remapAllInstanceRefs 均覆盖 terminalInstanceId / joystickInstanceId）。

### 6.5 菜谱/食材/订单

- `RecipeEntry`：guid/id/中英名/cookingStep/platingStep/`ingredients[]`/`compositionIds[]`/`cookingGroups[]`（`{step, utensils[], ingredients[]}`）/score/type/intermediate/mixing/isCustom/group。
- `IngredientEntry`：guid/id/中英名/group/`nodeOnly`。
- `LevelRecipes`：一关绑定的 recipeGuids + optionalItems + matchlists；「订单」由菜谱集合 + PerPlayerConfig 决定，`autoScore.ts` 反推星级分建议。

### 6.6 关卡管理模型

`LevelSetInfo`、`LevelSummary/LevelDetail`（configs[4]、AudioConfig、dependencies；`LevelSummary.group` = 分组名，来自 group~/group.json）、`SetExportStatus`、`WriteBackHistory*`、`CustomRecipeSummary/Edit`（含模型变换与 Unity 实测包围盒）、`BurgerDefinition`。

### 6.7 目录 Catalog

`CatalogItem`：id/guid/assetPath/category/theme/中英名/defaultParent/footprint/`layoutTier`(core|decor|floor)/`surfaceTier`/`surfaceKind`/`stack{y,hostRule}`/height/icon/bundleName/`needsStub`。`byCategory` 前端运行时重建，`paletteGroups` 为调色板预分组。

---

## 7. layout-editor 顶层（web 之外）

### 7.1 文档

| 文件 | 内容 |
|---|---|
| README.md | 权威总说明：日常使用、五层操作、维护者流程（build-catalog → npm build）、资源 JSON 一览、API 速查、Mac 开发+Windows 虚拟机代理工作流 |
| UPDATE_LOG.md | 版本日志（/changelog 数据源） |
| plan_20260816.md | 适配待办盘点 + 铁律（只能改 layout-editor/、Assets/Editor/LayoutEditor/、Assets/common_w/；C# 兼容 Unity 2017/.NET 3.5/C# 6） |
| 菜单列表.md | 194 菜谱静态参考表 |
| web/SKILL.md | 开发规范：禁改 dist/、改 src 必须 npm run build、public JSON 同步规则 |

### 7.2 scripts/ 工具链（Node .mjs + Python .py）

**核心生成器**
- `build-catalog.mjs`（2462 行）：★ 单入口扫描 `Assets/common01/02` 生成全部 public JSON；`SCHEMA_VERSION=5`；FOOTPRINT_OVERRIDES / NEEDS_STUB_PREFAB_IDS（**三处镜像**之一）
- `scaffold-dictionary.mjs`：为新 ID 生成草稿翻译

**名称与尺寸定向同步**：`node layout-editor/scripts/build-catalog.mjs --names-only [--dry-run]` 仅补无中文名条目的 `nameZh/nameEn`，其他字段不变；`node layout-editor/scripts/sync-decor-bounds.mjs [--apply]` 从 Unity 导出 OBJ 补缺失 Y 高度/底偏移，保留已有实测与 footprint，同步 measured-bounds 及 public/dist 目录数据（详见素材库 §2.1c）。

**图标提取（Python + UnityPy）**：`extract-icons.py`（三级优先：自动匹配 → ingredient-icons.json → icon-overrides.json）、`dump-all-sprites.py`、`dump-bundle-all.py`

**数据维护**：`extract-recipes.py`、`update-recipe-knowledge.py`、`migrate-burger-recipes.mjs`、`recipe-visual-resolve.mjs`、`extract_floor_materials.py`、`translate_floor_materials.py`、`extract-audio-usage.mjs`、`import-dlc-content.mjs`、`stat-matchlist-mapping.mjs`、`gen-decor-entries.py`、`repair-commonw1-pseudo-so.mjs`、`gen-commonw1-prefabs.mjs`、`gen-commonw1-decor.mjs`；`scripts/data/` 下 18 个共享 JSON

**关卡生成器（一次性）**：`gen-jia-level1_2~1_5-layout`、`gen-jia-carnival-base`、`gen-testice-layout` 等

**oc2-import/（原版关卡逆向导入）**：`scan-levels.py`（→ out/levels.json）、`gen-level-assets.py`/`gen-scenes.py`、`probe-mapping.py`/`verify-scenes.py`、`.cache/` path_id→container 映射缓存

---

## 8. 关键横切设计要点

1. **三处镜像算法**：菜谱分组、占格表、schemaVersion——修改必须三处同步（见 [00 §5](00-架构总览.md)）。
2. **instanceId 约定**：`u:`/`new:` 前缀；删除物品后需 `stubRefs.remapAllInstanceRefs` + `cleanOrphaned*` 清洗。
3. **作用域写回**：`only=items|decor|floors` 只携带对应层；动画/联动/相机/灯光仅全量保存携带。
4. **写回前置校验闭环**：玩家碰撞 → 工作台重叠（可放行）→ 同 guid 同 XYZ 堆叠阻断（Y 必须比较）。
5. **离线韧性**：动态 API 优先 → 静态 JSON 回退；桥看门狗 3 连败弹窗。
6. **两层 undo**：画布 HistoryStack（20 步）与 Unity 侧写回历史（15 条完整文档快照，可恢复到画布）。
7. **食材 id 不是稳定键，guid 才是**（2026-09-15 事故教训）：后端 `LayoutEditorCatalogApi.IngredientCatalogId` 在 prefabName 全小写且与文件名不同时取 **prefabName**（`DLC08_Drink01.asset` → id `drink01`、`DLC08_Ketchup` → `ketchup`、`DLC11_OrangeSoda` → `orangesoda`）。该规则 2026-09-10（`a9dee6027`）上线后，`stubControls` 与 `combos` 里只写 common03 正式版 id 的白名单与目录 id 全部错开 → 酱料机/饮料机/汽水机的选择弹窗静默变空列表、「机器+开关」组合也不写默认输出。规矩：
   - 任何按 id 找食材的代码一律走 `editor/catalog.ts` 的 `ingredientEntryById / ingredientGuidById`（内含 `INGREDIENT_ALIASES` + 小写兜底），**禁止 `find(i => i.id === x)`**；
   - 机器可输出清单只有一份，在 `recipeKnowledge.dispenserIngredientIds()`，条目写两代 id；
   - 过滤候选按 **guid + id 双线**放行，且解析不到任何 guid 时**退化为不过滤**（绝不给用户空列表）；
   - `editor/init.ts auditDispenserWhitelists()` 在食材目录加载后自检，白名单整组失效会 `console.warn`。
