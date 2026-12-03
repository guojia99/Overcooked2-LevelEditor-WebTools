# Horde 与 Dynamic 原生模式指南

适用基线：用户提供的上游九提交已同步至 `4d6cdb2`，本仓库对应 cherry-pick 末端 `77e644a45`（dynamic template scene）。本指南描述当前后端/模式适配契约，不把上游同步、离线编译或 mock 测试视为真机验收。

## 选择模式

| 模式 | 原生数据/控制器 | 编辑入口 |
|---|---|---|
| Campaign | CampaignFlowController，原有 recipes / scriptedRecipes | 原有菜谱流程 |
| Dynamic | DynamicFlowController，recipeListSOs + roundTimes，有效原生转场 | 模式配置 phases[] |
| Horde | HordeFlowController，1P–4P 独立 HordeLevelConfigSO 与波次/菜单 SO | 模式配置 hordeConfigs[4]、生命与修复参数 |
| Web 分 P | partLevel、布局归属/动画、独立 sidecar | 原有分 P 编辑器；不是第四种原生 gameMode |

新建优先选择正确原生模板。REST `POST /api/level/create` 接收 `{setName,levelId,levelName?,levelNameZH?,gameMode?}`；gameMode 缺省 Campaign，可选 Dynamic/Horde。模板分别位于 `Assets/Template/campaign|dynamic|horde`。MCP 使用 `oc2_create_level` 并显式 confirm=true，自动从列表取得真实资产路径后读回。

创建会完整复制所选目录的私有 YAML 资产并重映射引用，私有材质与 Dynamic controller/clip 保存在本关 `data/<level>/template_assets/`，不再共享模板动画/材质；外部公共依赖保留。Campaign 默认菜谱、Dynamic 默认阶段/时长/parenting/respawn 继承所选模板。Horde 保留四人数波次结构，仅新建时将可能最先生成的事件设为单菜面包 `unbread_a`、其余默认设为苹果 `unbread_c`、城堡 `kitchenHealth=200`，并初始化显式 `hordeSuper` 默认设置；读取、保存旧图及普通模式切换不应用这些新关默认值。上游 Dynamic levelinfo 的四个 config 错指 Horde，在副本计划中按 Dynamic 文件名纠正，源模板不修改，也不复制 Horde 依赖。Horde store 完成独立图后删除被替代的本次中间 config/波次/菜单，避免根 config 残留。

新建前由服务端自动保存已打开、有文件路径的修改场景和资源：先校验全部待保存场景，再严格 Prepare 并保存，避免把临时预览物体直接写盘。保存失败立即中止创建；没有文件路径的新场景仍需先在 Unity 选择保存位置，多伪预制体场景的既有保存保护保留。自动保存不会回滚已保存的原场景。打开副本后重新加载本关 LevelInfoSO，再验证 Manager 的绑定非空且一致，避免沿用导入／场景切换前失效的 Unity 资源句柄。

复制前校验所选目录、配置、引用及唯一 LevelInfo 场景绑定；不打开源模板。新场景打开前完成本关 GUID 绑定、模式 SO 初始化和 bundle 标签清理，非场景资产继承集 info，场景单独打包。缺失/不支持格式/跨模式私有引用会拒绝创建，关卡集根 bundle 须为 `<set>/info_<set>`；发生后续错误则恢复列表并清理新路径，清理失败会在错误中列明残留，不能因收到失败就直接重试。

Web 入口：画布顶栏「关卡配置」→「模式」；管理页关卡详情顶栏「关卡模式」直接打开相同页签。模式页签使用其内部的保存/切换按钮，底部通用「保存全部」在此页签隐藏。画布或其它配置页签有未保存修改时阻止模式切换，成功后重新加载当前场景，避免旧画布覆盖新模式。

敌群道具在画布「核心层」→「核心 · 敌群」独立分类，收录 Horde 服务窗口和 Horde 铁门，不再分散在出餐/加工及普通门分类。敌人波次在模式面板选择，不作为可直接摆放的装饰物。

敌人下拉选项同时标注每个普通敌人需要吃的菜数：饼干、糖果、辣椒、面包各 1 道，布丁、苹果各 2 道；目录未识别时显示「菜数未知」。超级门规则替换的敌人按「超级苹果送菜次数」计算，不使用原敌人的菜数。

## 编辑 Dynamic

先读取 `GET /api/level/mode-config?assetPath=<LevelInfoSO>`，在完整 DTO 上编辑 phases。每阶段包含稳定 Web ID、整数时长和菜谱 GUID 菜单，顺序即运行顺序；2–64 阶段，每阶段 1–86400 秒、1–256 道菜。菜单保存会同步为本关专属 RecipeListSO 与 roundTimes，不改共享模板。

N 个阶段需要 N−1 个有效原生 AnimatedDynamicTransition。修改阶段数不会凭空生成地形转场；必须检查本场景 FlowManager 下的原生 Animator/trigger/IsTransitioning 绑定。Web 分 P transition 或普通 Web 动画组不能替代这些原生组件。MCP 参数、限额和读回步骤见[原生模式接口](mcp/10-原生模式接口.md)。

## 编辑 Horde

Web 画布顶栏及 Horde 关卡管理详情提供独立「Horde 编辑器」大弹窗；「关卡配置 → 模式」保留模式切换，Horde 配置入口打开同一个独立弹窗。弹窗包含同时订单上下限、生命与修复参数、超级门六项参数、1P–4P 独立配置与复制、逐门周期、9/6/3 轮全人数自动适配、统一菜谱、波次范围/拆分/复制/排序、敌人事件/批量新增、逐门队列及逐波预览。关闭有未保存修改时确认放弃，保存期间不能关闭。

编辑器按「波次配置 / 全局参数 / 人数与周期 / 设计预设」Tab 切换；波次组也各有 Tab，只显示当前组，按人数记住当前组。组内进一步分为「窗口与出怪 / 菜谱菜单 / 波次预览 / 分组管理」，切换前收集草稿；拆分后定位拆出的波次，复制/新增后定位新组，删除后定位相邻组。Tab 支持方向键、Home/End。

逐门精确队列使用表格，列出全部真实 Horde 上菜窗口及旧配置中的失效/手动路径；每行含本波启用、窗口类型/路径、普通/二级/超级数量、起始秒、间隔秒及总怪/总菜。未配置窗口显示未启用且数量为零，查看或切换 Tab 不会自动加入；编辑行内数值自动启用，取消勾选即移出本波，勾选的全零行保留。保存仍验证整波至少一只、超级仅可放真实超级门。窄屏仅表格内部横向滚动，表头和标签仍可读。随机事件模式保持原生语义。

每组「选择菜谱」直接复用原 `openRecipesDialog` 的选择/已选视图：卡片、中文名、图标、菜谱类型、烹饪方式、锅具、分数、原料筛选、DLC 去重、自定义菜谱及分组全选均共用实现。每组入口确认仅更新该人数该组草稿；统一菜谱入口可将同一菜单一次应用到全部 1P–4P 的所有波次。两种入口均保留菜单顺序与重复 GUID，重复项仍参与随机权重；取消返回原 Horde 弹窗并保留其它编辑。Horde 波次选择不提供 Campaign 的订单顺序等写入页签。点击「保存模式配置」后提交全部四人数并 GET 回读；保存失败保留草稿。本次仅改前端交互，无新 API、DTO 或 MCP 工具。

按 1P、2P、3P、4P 顺序分别配置 hordeConfigs，不能只写当前人数那一项。每份含 targetRepairCostMax 和 1–128 波；每波需 ID、intervalSeconds、recipeGuids、enemyGuids、spawnTimes。敌人与生成时间按下标一一配对，可让多个同种敌人在同一秒出现，不要对数组去重。

敌人只从 GET 返回的 common04 六种 SO 目录选择：horde_biscuit_a、horde_candy_b、horde_puddin_c、unbread_a/b/c。关卡级 targetHealth、targetRepairSpeed、targetRepairThreshold、kitchenHealth 和 min/maxOrderCount 也在完整 DTO 保存。保存上限 2 MiB；MCP `oc2_save_level_mode_config({config,confirm:true})` 会自动 GET 逐字段核对。

敌群交付门使用 `items[].servingStation.orderUIOffset/healthUIOffset` 两个 xyz 向量调整订单/血条 UI；金币门使用 `items[].lockable.unlockCost` 非负整数。保留门的原始 prefab/stub 类型，不能把普通交付口仅加两个 offset 字段当作 Horde 门。场景写回后另 GET 布局核对这些字段；模式配置保存不会替代场景写回。

交付门布置由作者控制。进入 Horde、保存、场景写回和导出均不因门数量、激活状态、混入普通交付口、门的原生 SO 或 PlateStation/Interactable 等组件识别而阻断；`NativeModeValidation` 不调用 Horde 门具检查。其他原生结构与配置约束仍保留，放行不保证 Play 或真机可玩。

### 超级门与周期替换

新增超级门目录 ID 为 `Service_Window_Super`，来源 `commonW6`，占格 **4×2**；普通门保持 **2×1**。从实际目录 GUID/路径创建超级门，不把普通门缩放改名后冒充该 ID。普通苹果需要 2 道菜，超级门默认需要 5 道；只有分配给超级门的怪应用 `scale`，普通门怪保持原尺寸。

沿用 `GET/POST /api/level/mode-config` 和 MCP `oc2_get_level_mode_config` / `oc2_save_level_mode_config`，不新增工具或端点。`hordeSuper` 是 Horde 专用的可省略、可空对象：旧图缺省或 null 保持原行为，GET 不补写、不自动升级；显式启用时发送完整六字段。默认值与有效范围：

| 字段 | 默认 | 有效范围 |
|---|---|---|
| `targetHealth` | 300 | 整数 1–1000000 |
| `repairCost` | 450 | 整数 0–1000000 |
| `recipeCount` | 5 | 整数 1–256 |
| `scale` | 2 | 有限数 0.01–100 |
| `targetDamage` | 90 | 有限数 0–1000000 |
| `kitchenDamage` | 14 | 有限数 0–1000000 |

每份 `hordeConfigs[0..3].superDoorRules` 可省略、null 或空数组；每份最多 256 条 `{doorPath,firstWave,everyNWaves,count,intervalSeconds}`。`doorPath` 是目标超级门的完整场景层级路径，每份内唯一、至多 2048 字符，不含空段、`.`、`..`、反斜杠、控制字符或首尾空白段。首波/周期为 1–128 整数，数量 1–256，间隔 0–86400 整数秒。新增或修改绑定前先打开目标场景，后端检查路径唯一、存在且确为超级门；未打开场景只允许保留原有绑定。无规则的超级门仍应用显式 `hordeSuper` 的门属性增强。

`waves[].superEnemyCount` 可省略（按 0）：0 继承各门周期规则；-1 禁用本波超级替换；1–256 为本波**每个绑定门**的覆盖数量，即使不在该门周期也覆盖。波号从 1 起算，周期命中条件为 `wave >= firstWave && (wave-firstWave) % everyNWaves == 0`。先按 `doorPath` 的 ordinal 顺序排列各门，再按各门所需数量依次分配原列表前 K 个事件，按规则间隔调度这些替换；不会追加敌人、重排原始 `enemyGuids/spawnTimes` 或改变事件总数，剩余事件保持原行为。所需 K 大于本波原事件数量时拒绝，不能自动补怪或截断。例如 B、A 两门各需 1 个时，原列表第 1 个事件归 A，第 2 个归 B；正数覆盖 2 时共需 4 个原事件。

保存必须提交全部四人数配置；旧波保留 ID、敌人和生成时间的顺序与重复。stdio 与内置 HTTP MCP 均 clone 后编译/校验、排序规则并比较缺省扩展，三个新增 float 字段按 float32 精度核对；不会给旧图填充启用对象。非空逐门队列是独占波计划，两项原生数组由队列生成，详见下节。写入或读回失败先只读核对，禁止自动重发 POST。[模式接口](mcp/10-原生模式接口.md#原生-http-mcp)已同步源码，在线仍需重编译并探测。

### 逐门队列

`waves[].doorQueues` 每行 `{doorPath,normalCount,level2Count,superCount,intervalSeconds,startTimeSeconds}`，非空即完整接管本波、忽略周期，要求 `hordeSuper` 启用及 `superEnemyCount=0`。每档数量 0–256 整数；允许单门三档全零，保留该行但本波不出怪，整波总数仍须 1–256。起始/间隔 0–86400 整数秒，仅非零行计算最后生成时间且不得超过 86400；零行不计算 start-interval。所有门路径须为实际 Horde 门，`superCount>0` 仅允许后端确认的超级门。新增/删除/改路径或改变超级门要求前先打开目标场景；不会自动摆门。

同一人数全部波次都有非空队列时，保留但不应用闲置周期规则；MCP 只保留其字段/字符串/int32 类型检查，不因旧路径或周期范围阻止保存或 GET。出现任何无队列波即恢复原有周期语义校验，建议保留的规则仍使用有效值。

按 path ordinal 排门，每门依次出 1 级面包、2 级苹果、超级苹果，默认分别需 1、2、5 道菜。原生数组使用面包 `unbread_a`（GUID `c9d50a79716f8c84f990d6c36c8ca5cf`）和苹果 `unbread_c`（GUID `665f525a4078ed6419ad063d67556adc`），超级档在运行时使用苹果变体。门内索引跨三档连续，`spawnTimes=startTimeSeconds+i*intervalSeconds`，不按全局时间重排。非空队列输入可只提供队列配旧数组、空数组或省略两项数组，MCP/后端在 clone 上重编译并明确替换派生值，其他旧波字段保留；原始输入不变。null/空数组/缺省队列保持旧行为。旧全苹果数组可以原样读出，重新保存会按队列更新原生数组。运行旧关卡时优先复用配置中已有的单菜面包，或从已加载的 `bundle297` 读取。仅在面包资源不可用时沿用旧单菜苹果。保存四人数后 GET 同时核对队列和实际数组。详见[队列接口契约](mcp/10-原生模式接口.md#逐门队列)。

### 9 / 6 / 3 轮自动适配与统一菜谱

当前普通入口已升级为「智能配置」：打开「确认智能配置」→设置参数→「生成波次表」→按人数和波次 Tab 检查→「确认应用到编辑草稿」→原「保存模式配置」。生成、拖动和取消不保存资产；拖动只标记待生成，显式重新生成成功后才更新候选。旧 `autoHordePreset` 函数保留兼容测试，UI 不再调用固定难度预设；高级精确九波预设仍可用。

波数保留 3/6/9，默认 9；九阶段取样仍为 9 波全阶段、6 波第 1/3/4/6/7/9 阶段、3 波第 1/5/9 阶段。1P–4P 难度各自 0–100，默认 70/80/90/100；单波相对微调 −25～＋25，有效难度限制在 0–100。默认标题动画结束后 5 秒出首怪，相邻门首怪按稳定顺序错峰 2–5 秒；统一时间和逐波时间覆盖均可调整，所有时间为整数秒。

首波和后续波都使用全部真实 Horde 门，每门至少先出一只单菜普通怪，再排二级和超级；后续波轮换起始门。同参数重复生成结果一致。普通门不放超级怪，没有超级门时按预算使用普通与二级。生成器按普通×1＋二级×2＋超级×实际 `hordeSuper.recipeCount` 计算菜量，综合难度、阶段、菜谱复杂度和厨房设备供给调整总菜量、同门间隔、档位与清波后休息。全门开场最低菜量超过所选难度预算时显示明确警告；不自动删门、摆门或修改生命/费用等参数。统一菜单的顺序和重复 GUID 权重保留；已有逐波菜单保持，新增波使用统一菜单回落。

候选显示门数、三级构成、总怪/总菜、人均菜量、最早首出、最后计划出怪、同门最小间隔和参考耗时。更改公共参数须重算全部；更改人数难度可重算当前人数；单波微调/时间可只重算本波。保存过智能参数时重开先 `inspect` 原表，不先生成或覆盖，随后可只改一波。原数字表手调不会倒推难度；生成记录指纹显示「已手动调整」和「生成依据已变化」。本会话生成过的其它候选若已过期，禁止混合应用，须重新生成；原先保留的历史手调波仍可在局部生成时保持。

计算由 `LayoutEditorHordeSmartConfig` 单一后端实现，Web 与两种 MCP 共用只读 `POST /api/level/horde-smart-preview`。参数保存在可选 `hordeSmartConfig` 作者对象内，随原 mode-config 事务保存，包含四人数设置、单波覆盖与 SHA256 指纹，不进入运行时载体。旧图缺省/null不补默认。逐门队列依赖 `hordeSuper`，生成候选时缺省会显式启用完整默认六字段，已有参数保留；仅查看/统一菜单不启用。目标场景须已打开、激活且参与门可用；可直接使用当前场景内存状态，即使尚未保存布局。预览不打开或保存场景。

智能生成波次显式带 `spawnAfterIntro:true`：标题动画结束后建立调度原点，各门首怪还受前一门实际首出时间＋配置错峰约束，避免动画/长帧后集中追赶。旧图缺省/false沿用原计时，不静默迁移；新标记只适用于非空逐门队列。卡顿和门占用可以延后生成，时间列表示最早计划时间；同门仍须等待前怪完全退场。波间 `intervalSeconds` 是清掉本波后的休息。

保存前还会拒绝可能首先生成的双菜怪。逐门队列按 `doorPath` ordinal 顺序扫描非零门首项，每当 `startTimeSeconds` 严格刷新前缀最低时间时，该门首怪都可能先出；不能只看全局最早时间，因为开场波号 UI 延迟后才开始扫描，按数组排在前方的较晚计划也可能已到时间并先出。例 A 门 2 秒双菜、Z 门 0 秒单菜仍会拒绝；A 门 0 秒单菜、Z 门同秒双菜则由 A 固定先出。后续同门项受前驱约束，即使间隔为 0 也不是首怪。随机事件按原数组顺序检查所有严格刷新前缀最小生成时间的候选，包含开场 UI 延迟/慢帧可能先生成的前项，并按周期替换后的真实超级菜数判断。此规则仅禁止需 2 道菜的首怪，不禁止 5 菜超级开场；新自动方案更保守，所有参与门均单菜开场。旧图 GET 继续可读，不在读取时改数据；既有运行包不受此保存校验影响，但旧配置重新保存或导出前须先修正，整集导出在同步任何一关之前统一预检首怪。可使用「修正所有波次首怪」显式修正草稿后保存。保存或读回失败先 GET 核对，不自动重发写入。接口及恢复细节见[原生模式接口](mcp/10-原生模式接口.md#自动适配统一菜单与首怪校验)。

### 旧九波精确预设：4普通门+1超级门

高级精确预设保留，当前普通 UI 使用上一节的智能配置。精确来源为 `web/src/hordeModeLogic.ts` 的 `nineWaveHordePreset`：需要选中 **4 个不同的真实普通门和 1 个真实超级门**，五条路径互异；门不足先在场景摆放并保存。表中普通门数量为**每扇**，不是四门合计；超级门也可排普通/二级档。每门起始时间均为 0，队列间隔如下：

| 波 | 每普通门 普通/二级 | 普通门间隔秒 | 超级门 普通/二级/超级 | 超级门间隔秒 | 全波怪数 | 全波交付道数 |
|---|---|---|---|---|---|---|
| 1 | 3/0 | 10 | 3/2/0 | 10 | 17 | 19 |
| 2 | 3/1 | 9 | 3/3/0 | 9 | 22 | 29 |
| 3 | 4/1 | 8 | 4/4/1 | 8 | 29 | 41 |
| 4 | 5/1 | 8 | 4/3/0 | 8 | 31 | 38 |
| 5 | 5/2 | 7 | 3/4/0 | 7 | 35 | 47 |
| 6 | 6/2 | 8 | 4/5/2 | 7 | 43 | 64 |
| 7 | 8/3 | 8 | 4/4/2 | 6 | 54 | 78 |
| 8 | 10/4 | 6 | 3/5/3 | 8 | 67 | 100 |
| 9 | 1/14 | 5 | 0/0/5 | 10 | 65 | 141 |

交付道数按普通×1 + 二级×2 + 超级×5 计算。波间 `wave.intervalSeconds` 保留调用提供的对应值，缺省 5 秒，与表中每门队列间隔不同；每波菜单复制调用提供的菜谱列表，ID 为 `wave_1`–`wave_9`，`superEnemyCount=0`。预设是前端展开为九条普通 DTO 的编辑操作，没有额外 MCP 工具或预设字段；保存仍必须提交全部四人数，并保留未编辑人数的完整配置。

每门间隔是相邻两次实际生成的最小间隔：同时满足计划时间、上次实际生成时间加间隔、上一只完整退场后才出下一只，不会积压后连续追赶生成。每门仍最多同时一只，表内间隔不承诺前怪未清理时强制叠怪。修改超级送菜次数后，UI 按实际参数重算总菜数，并提示偏离默认 1/2/5 参考。

旧表第九波普通门从 0/15 调整为 1/14，保持 65 只总量并修正双菜首怪，总菜由 145 改为 141；历史验收资产不会因读取而自动迁移。九波共 363 只敌人。启用 `hordesuper` 的关卡使用按场景安装的 32-bit 计分编码，避免原生 8-bit 击败数在 255 后回绕；主客双方均须使用包含该功能的统一运行时。退出场景会停用并卸载编码补丁，无此功能的关卡保持原生协议。255/256/363 边界已通过编码测试，未把此结果视为双机联机验收。

历史真实 Unity 写回、读回及首波 Play 记录见 [2026-11-20 验收报告](../reports/horde-super/2026-11-20-live-acceptance.md)。当时在独立 QA 集 `qa_hordesuper_20261120_1056`、关卡 `horde_super_qa` 写入的是当时的精确九波方案；历史首波记录为 17 只计划（15 普通、2 二级）及五门首次一菜怪生成。本次未修改该 QA 场景或其实际资产，历史报告不涵盖当前表第九波 141 菜修正、新的 9/6/3 轮全人数自动适配及本次首怪校验，不能据此视为本次 Unity/真机验收。完整通关九波、五菜超级怪完整轮换与真机联机仍待验收。

### 敌群范围卡片

范围卡片用于 Web 编辑分组，不改变逐波存储契约。

- 首次载入时，将连续且内容完全相同的波次自动归为一张卡片；比较忽略 `id`，其余字段全部相同才合并，数组按原顺序逐项比较。
- 每卡编辑统一作用于组内全部波次，保留各波原有 `id`。输入「结束波」后点击「应用范围」，经确认通过增加或减少本组波数调整范围，后续波次显示编号随之顺延或前移；显示编号变化不改写保留波次的 `id`。
- 新增组指定结束波，起始波固定为现有末尾波次 + 1；支持复制整组、上移整组、下移整组和删除整组。新增或复制产生的波次使用唯一新 ID。
- 拆分时输入组内某一波，将该波独立为一组，前后非空部分各成一组；拆分边界在当前会话保留，即使相邻内容相同也不重新合并，重新打开时再按相同内容自动归并。
- 1P–4P 的分组与编辑彼此独立；每份配置仍为 1–128 波，上限按展开后的波数计算，不按卡片数计算。
- 范围卡片保存仍提交完整 DTO 中展开的 `waves[]`，范围功能本身不增加字段、API 或 schema，也不保存会话分组边界；超级门扩展字段另按上节契约持久化，克隆/分组比较时保留 `superEnemyCount`。POST 后必须 GET 回读核对；保存或回读失败保留草稿，先按接口恢复约定核对服务端现状，不自动重试写入。MCP 同样继续发送展开后的逐波数据。

## 切换已有场景

1. 读取详情、模式配置和场景布局，确认 LevelInfoSO 路径与场景对应。
2. 保存所有已打开场景与相关资产，激活目标场景，关闭其他伪预制体场景；目标需唯一有效的 Manager/FlowManager/Debugger，不能有 Missing Script 或额外的未支持控制器引用。
3. 如需转换已支持的普通 ServingStation wrapper 与 Horde Service_Window wrapper，先取得用户明确同意，切换时传 `convertHordeObjects:true` 进行原子双向转换；保留原 GO、位置、名称和回收绑定，外观与组件改变。切出 Horde 时，可保留受支持的窗由获授权的事务转换，也可先删除并保存；残留的 Horde 原生专属对象仍拒绝切出。金币 gate 不转换，切出前须先删除并保存。进入 Horde 不按交付门布置拦截，未启用转换时保留原物件。
4. 切入 Dynamic 前配好 N−1 原生有效转场；Web partLevel.enabled 的关卡拒绝切入 Dynamic/Horde。已保存的 Web 分 P 不提供直接关闭入口，请新建独立的原生模式关卡。
5. 调用 `POST /api/level/mode`，body `{assetPath,gameMode,convertHordeObjects?}`，或 MCP `oc2_change_level_mode({assetPath,gameMode,convertHordeObjects?,confirm:true})`。该 flag 为精确布尔值、默认 false；仅用户明确同意后设 true，不因守卫报错自动开启。模式配置 POST 不切控制器。
6. 成功后 GET 模式与关卡详情；MCP 自动完成数值读回。再重新读取场景检查转换后物件类型、外观、原 GO/位置/名称和回收绑定；连接中断先 GET 核对，不能直接重复 POST。

编译/导入/导出/Play 切换期间拒绝迁移。后端负责原生事务与失败恢复，MCP 不绕过场景干净、唯一 Manager、切出 Horde 专属对象遗留、转场和分 P 守卫。

## 保存与导出

`mode_config~/mode_config.json` 保存 Web 阶段/波次 ID 等编排数据，不随 bundle；`mode_assets/r_<revision>/` 保存本关专属原生 SO 图并进入关卡 info bundle。保存、场景写回及导出需同步模式菜谱、食材、烹饪步骤、匹配表、敌人及 bundle 引用；原有订单顺序功能只适用于 Campaign，不能覆盖 Dynamic/Horde 的原生出单。

超级扩展经 `LayoutEditorHordeSuperBake` 烘焙为目标场景 `Design/Horde Super/Config` 的 `HordeSuper|` tag；保存已打开目标场景时更新，写回/导出在显式目标场景重烘后再保存。只有 sidecar 不足以交付运行时扩展；部署后仍需验证 tag、绑定路径、门属性及替换结果。`hordeSuper=null` 时不保留启用 tag。

`all/deps` 依赖交付闭包包含可达 `common01_textures`（尤其 common01 依赖的拆分贴图）；基础 `common01` 本体仍由前置外供。依赖包 `OC2DIYLevelRuntimeWLoader/bundle_dependencies.txt` 必须包含实际交付的 common01_textures，并按依赖先于引用者的顺序加载。levels 只交付关卡，需另配对应依赖包。实际构建 manifest、zip 内容、清单和 Loader 日志要一致，不能因本地旧包存在就判定通过。

## 验收记录边界

本次 MCP 离线验证可执行：

```sh
cd layout-editor/mcp
npm run build
npm test
```

2026-11-20 超级门/逐门队列 MCP 增量同步执行本地 TypeScript build、Schema/validator/深拷贝/全字段读回测试、真实 stdio→REST mock 和提取生产 HTTP/Store 方法的 C#4 替身测试；结果见[模式接口离线验证](mcp/10-原生模式接口.md#离线验证)。不据此宣称 Unity、Play、导出、真机或联机已通过；下方既有接口记录不构成本次超级门/队列验证。

接入真实 Unity 后仍需逐项执行并记录实际证据：

1. 新建 Campaign/Dynamic/Horde，重开场景核对实际控制器、Manager 和 LevelInfo 绑定。
2. Dynamic 至少两阶段改菜单/时长并保存、GET、重开；原生转场数量/绑定有效且实际 Play 切换。
3. Horde 四个人数配置独立改波次/费用，重复敌人同秒生成得以保留；保存、GET、重开，Play 检查血量、修复、UI offset 与金币门。
4. 验证脏场景、多 Manager、切出残留 Horde 原生专属对象（含金币 gate）、无效转场和 partLevel.enabled 均拒绝，且数据未被部分写入；获授权 true 时双向转换受支持 wrapper，且原 GO/位置/名称/回收绑定保留。Horde 无窗、窗未激活、混有普通交付口或门 SO/组件识别不同，不应因此阻断进入、保存、写回或导出；切出前允许删除最后一个 Horde 窗并保存。放行仍需另行验证运行时行为。
5. all/deps 构建成功并核对 common01_textures 的 zip/清单/加载顺序；安装实际依赖包后分别测试游戏单机及主客机。

这里列的是待执行验收，不代表真实 Unity 构建、游戏单机或联机已经通过。stdio 的 verified 仅证明当次 REST 数值读回，不能替代这些证据。

2026-11-19 模板复制修复的离线验证入口为 `python3 layout-editor/scripts/check-level-template-copy.py`（编译完整生产 helper，读取真实三模板 YAML，在临时目录用文件系统替身验证复制/重映射/隔离/标签/清理）、`python3 layout-editor/scripts/check-level-create-transaction.py`（执行生产 CreateLevel 方法，对 setup、backup、目录、复制、store、场景、登记后失败注入）及 `python3 layout-editor/scripts/check-template-mode-initialization.py`（执行生产 store 的原生导入/建图方法，用真实 Dynamic/Horde YAML 检查默认值和两关/四人数隔离）。本次分别通过 8735、99、82 个断言；另通过 native-mode-validation 89、level-mode-change 43、mode-recipe-consumers 27、set-bundle-ownership 28 项。完整当前源码检查 `python3 layout-editor/scripts/check-current-host-backend.py` 通过，C#4/net35 重编 firstpass 429、Stub 61、宿主 2423 和完整独立后端 137 个文件，不引用旧宿主 DLL。本轮不运行真实 Unity 创建/导出，不把替身测试结果追加为下方历史 Unity 验收记录。

### 本次 Unity 接口验证记录

2026-11-20 创建修复验证：先只读确认 `web_tester2` 列表为空，再创建原失败目标 `webtest_horde1`。日志记录自动保存已有 `tester_web/scenes/v011_mechanism.unity` 完成，之后目标场景打开、原生模式校验、严格保存和原场景恢复完成，POST 返回 `ok:true`。列表回读确认目标关卡唯一存在、gameMode=Horde、场景存在；模式 GET 确认 1P–4P 四份配置各两波及六种敌人目录。此记录不代表 Play 或真机验证。

Bridge 已刷新，health 实际返回 schemaVersion=12，`GET /api/mcp/tools` 返回四个新增原生模式工具。独立 QA 集 `qa_native_modes_20261118` 及 Horde、Dynamic 两关均已创建；Horde 首次创建超时后未重发，后续列表确认其最终登记成功，日志记录 22/22 预览 child 初始化成功。

Horde GET 返回四份、每份两波的配置与六种敌人。将 1P 修门费用改为 123、首波改为同种敌人两次及时间 `[0,7]` 后，POST 返回 ok；GET 确认 1P 修改生效、2P 保持原值、重复敌人与生成时间一一保留。Dynamic 三阶段首段时长保存为 17 秒，另外两段仍为 15 秒；POST 曾在预览 reload 阶段超时，但后续 GET 确认数据已保存。模式配置保存现已调整为先返回结果，再仅对目标活动场景延迟重建预览。

真实 deps 导出返回 done、error 为空，文件 `LayoutEditorExports/OC2DIYLevelRuntimeWLoader_v4.0.0_20261118.zip` 共 16 项。直接读取该 zip 确认 `common01_textures` 存在，加载清单第一项为它、后续为 commonW2/commonW1 等，基础 common01 本体未交付，清单中的文件均存在于包内。

真实 QA Dynamic 场景已执行 Dynamic→Campaign→Dynamic 两次切换：接口均返回 ok，详情读取分别确认 Campaign、Dynamic。历史门具守卫下，对没有原生站台的 QA Dynamic 请求转 Horde 曾被后端拒绝，未自动新增道具；该拒绝不再是当前契约。QA Horde 删除三扇可选金币门的布局写回返回 ok、warnings 为空；随后带 convertHordeObjects 的切出请求被脏场景守卫拒绝，未强制保存，因此原子交付窗转换尚未获得真实成功证据。

尚未完成：原子交付窗转换、Play、单机/主客机运行及前端视觉验收。全量 TypeScript 检查仍有既有错误；本次前端生产构建和完整当前源码 C#4/net35 编译通过。QA 资产为 Unity 工具生成，保留用于后续验收。
