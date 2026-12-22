export interface CatalogStackMeta {
  /** Vertical local Y when parented under Design/Utensils (plate ≈ 1, pot ≈ 0.6). */
  y: number;
  hostRule:
    | "counter_standard"
    | "cooker"
    | "frying_station"
    | "mixer"
    | "blender"
    | "barbeque"
    | "campfire";
}

export interface CatalogItem {
  id: string;
  guid: string;
  assetPath: string;
  category: string;
  theme: string | null;
  nameZh: string;
  nameEn: string;
  defaultParent: string;
  footprint: { cellsX: number; cellsZ: number; sizeY?: number };
  /** core = gameplay; decor = art / NPC props; floor = floor/background surfaces */
  layoutTier?: "core" | "decor" | "floor";
  /** Floor-layer classification (set for floor/background catalog items). */
  surfaceTier?: "floor" | "background";
  surfaceKind?:
    | "solid"
    | "raft"
    | "ice"
    | "snow"
    | "sand"
    | "alien"
    | "walkway"
    | "carpet"
    | "section"
    | "ground"
    | "conveyor"
    | "decal"
    | "airwall"
    | "background";
  stack?: CatalogStackMeta;
  /** Intrinsic model height (measured renderer bounds size Y, world units).
   *  Flat floor tiles ~0.1; tall pieces (ice cliffs, blocks) 1+. Used by the
   *  floor palette's height-range filter and the 3D view's box extrusion.
   *  Undefined when not measured. */
  height?: number;
  /** Bottom face offset from the pivot (world units), from the full-prefab
   *  bounds dump. 0/undefined for base-pivoted props (counters), negative for
   *  centre-pivoted ones (pots). 3D draws the box from localPosition.y + baseY
   *  upwards by `height`; without it centre-pivoted props float or sink. */
  baseY?: number;
  /** True when an extracted icon PNG exists under web/public/icons/catalog/<id>.png. */
  icon?: boolean;
  /** Catalog flag: decor/food wrapper prefab (icon from ingredients/). */
  ingredientDecor?: boolean;
  /** Referenced ingredient PseudoPrefabSO guid (from wrapper prefab). */
  ingredientGuid?: string;
  /** Catalog flag: decor/recipes wrapper prefab (icon from recipes/). */
  recipeDecor?: boolean;
  /** Referenced visual PseudoPrefabSO guid (from wrapper prefab). */
  recipeGuid?: string;
  bundleName?: string;
  prefabName?: string;
  /** 需要 CustomStub runtime（Stub_<set>）才能完整运行的道具（随机箱/火锅家族/
   *  可移动火锅/dlc09 大炮/dlc08 map_* 装饰等）。导出时由 Unity 场景扫描兜底。 */
  needsStub?: boolean;
  /** 动态自定义内容：放置后应使用的 stubKind（如 CookingUtensil）。 */
  customStubKind?: string;
  customKind?: string;
  /** 装饰层「按类型」分组（build-catalog.mjs 关键词规则打标）：建筑构件/地面铺装/
   *  植被/山石/家具陈设/灯具光源/水体/特效粒子/角色生物/食材成品菜模型/其他。 */
  typeKind?: string;
  /** 装饰层「按用途」分组：铺地/围合砌墙/环境点缀/大型地标/氛围特效/水域造景/角色生物。 */
  usage?: string;
}

export interface CatalogTaxonomyEntry {
  key: string;
  zh: string;
}

export interface CatalogTaxonomy {
  typeKind: CatalogTaxonomyEntry[];
  usage: CatalogTaxonomyEntry[];
}

export interface CatalogPaletteGroup {
  key: string;
  labelZh: string;
  labelEn: string;
  layoutTier: "core" | "decor" | "floor";
  itemCount: number;
}

export interface Catalog {
  generatedAt: string;
  schemaVersion?: number;
  gridCellSize: number;
  itemCount: number;
  items: CatalogItem[];
  byCategory: Record<string, CatalogItem[]>;
  paletteGroups?: CatalogPaletteGroup[];
  /** 装饰层双维度分组标签表（typeKind / usage → 中文）。 */
  taxonomy?: CatalogTaxonomy;
}

export interface LayoutVector3 {
  x: number;
  y: number;
  z: number;
}

export interface LayoutDispenserStub {
  spawnerItemPrefabGuid?: string;
  /** 随机食材箱：候选食材 guid（空 = 普通固定食材箱）。烘焙到关卡集 stub 程序集的
   * CustomStub.RandomCrate 组件，代码随关卡包分发（<set>/runtime bundle）。 */
  randomItemGuids?: string[];
  /** 与 randomItemGuids 一一对应的每轮保底份数（整数 ≥1，缺省 5）。
   * 洗牌袋队列语义：每 sum 份取用恰好出齐各份数（v7+）。 */
  randomWeights?: number[];
  /** 空气份数（≥1 启用，0/未设=禁用）：空气作为虚拟候选同样进袋参与权重管理
   * 与保底；取出时不产出食材（Harmony 前缀拦截，RandomCrate v8）。 */
  airWeight?: number;
  /** 问号图标样式 guid（Assets/commonW1/question_mark/，空 = 默认 question_mark_chef_hat）。 */
  questionMarkGuid?: string;
}

export interface LayoutWebBackpackStub {
  /** 1 | 2 | 4 | 6 | 9 | 12 | 16 | 20 | 25 | 30（宫格列多行少；30 为线上协议上限内） */
  capacity?: number;
  /** @deprecated 3.8.10 起取出恒 FIFO（保留字段仅为旧场景 JSON 兼容，值恒 "fifo"） */
  pickMode?: string;
  /** 开局预设填充（顺序槽，长度 ≤ capacity；食材/中间产物/菜谱/自定义菜谱 guid 混排） */
  initialFillGuids?: string[];
}

export interface LayoutWebKillerGhostStub {
  /** 触碰致死触发球半径（米，0.15–2） */
  hitRadius?: number;
  /** false = 不击杀 */
  enabled?: boolean;
  /** npc_ghost | npc_keep | ghost_chef */
  style?: string;
}

export interface LayoutFoodSpawnerStub {
  spawnInOrder?: boolean;
  attachmentPrefabGuids?: string[];
  weights?: number[];
  triggerTime?: number;
  triggerAtStart?: boolean;
  /** 按钮批次触发：true = 原生自动循环停用，每按一次按钮送出一批 batchCount 个
   *  （第 1 个立刻、之后每隔 triggerTime 1 个；批次完成后冷却 buttonCooldown 秒）。
   *  权威 = CustomStub.ButtonSpawnerBatch（Design/Speed Logic/SpnB_ helper +
   *  tag "SpawnerBatch|..."）；触发源 = switchLinks 直连本生成器的开关。 */
  startByButton?: boolean;
  /** 每批数量（1~50）。 */
  batchCount?: number;
  /** 批次完成后冷却秒数（期间按压无效）。 */
  buttonCooldown?: number;
}

export interface LayoutConveyorStub {
  conveySpeed?: number;
  /** 可上菜传送带：运动方向正前方（≤1m 高度差）的上菜口会把物品接住——
   *  盘子正常上菜，非盘子按无效上菜处理。权威 = CustomStub.ConveyorServe 组件 +
   *  tag "ConveyorServe|" / "ConveyorServe|dir"。 */
  serve?: boolean;
  /** 由按钮动画组旋转时刷新服务端实际传送目标。 */
  buttonControlled?: boolean;
  /** 按钮控速（缺省 = 未配置）。权威 = CustomStub.ButtonSpeedControl
   *  （Design/Speed Logic/SpdCtl_ helper + tag "SpeedCtl|..."）；触发源 =
   *  switchLinks 直连本传送带的开关（每按一次切下一档）。 */
  speedControl?: LayoutSpeedControl;
}

export interface LayoutSpeedControl {
  /** false = 配置保留但不生效 */
  enabled: boolean;
  /** 速度档位（≥2；负值 = 反向；尾档回卷首档） */
  levels: number[];
}

export interface LayoutTeleportalStub {
  /** 本门的出口（另一扇传送门的 instanceId）。
   *  exitOnly=true 时是【回指入口的占位】——宿主/真机 mod 的 LateSetup 对空出口
   *  会 NRE，真正的方向由运行时把 Teleportal.m_exitPortal 清回 null 实现。 */
  exitPortalInstanceId?: string;
  portalColor?: number;
  /** 双面【外观】：背面也显示门框（宿主只克隆视觉），不影响进出方向。 */
  doubleSided?: boolean;
  /** true = 仅作为出口（单向传送的出口侧，本门不发送）。
   *  权威 = CustomStub.TeleportalExitOnly 组件，载体 = tag "TeleportalExitOnly|<1|0>"；
   *  依赖包过旧时 fail-open 退化为双向。 */
  exitOnly?: boolean;
}

export interface LayoutCookingUtensilStub {
  capacity?: number;
  allowedIngredientGuids?: string[];
  /** 允许的站台类型（PseudoPrefabCookingUtensilStub.CookingStationType 名称）。 */
  stationTypes?: string[];
  /** 锅内食材展示模型（GameObject prefab guid，与额外食材顺序对应）。 */
  modelGuids?: string[];
  /** 锅内食材展示模型（PseudoPrefabSO guid，与额外食材顺序对应）。 */
  modelSoGuids?: string[];
  /** 烹饪类锅具：煮熟秒数（写 CookingHandler.m_cookingtime；空 = prefab 默认） */
  cookTime?: number;
  /** 烹饪类锅具：煮糊秒数（空 = 默认 2×cookTime；配置后由 CustomStub.UtensilTiming + Harmony 生效） */
  burnTime?: number;
  /** 搅拌类锅具：混合完成秒数（写 MixingHandler.m_mixingTime；空 = prefab 默认） */
  mixTime?: number;
  /** 搅拌类锅具：过度混合秒数（空 = 默认 2×mixTime） */
  overMixTime?: number;
}

export interface LayoutTravelatorStub {
  speed?: number;
  /** 定时反转配置（缺省 = 恒正向）。权威 = CustomStub.TravelatorReverser 组件。 */
  timedReverse?: LayoutTravelatorReverse;
  /** 按钮控速（缺省 = 未配置；与定时反转可共存——反转只动朝向、控速只动速度）。
   *  权威 = CustomStub.ButtonSpeedControl（Design/Speed Logic/SpdCtl_ helper）。 */
  speedControl?: LayoutSpeedControl;
}

export interface LayoutTravelatorReverse {
  /** false = 配置保留但不生效（保持正向） */
  enabled: boolean;
  /** 正向期秒数（最小 1） */
  forwardSeconds: number;
  /** 反向期秒数（最小 1） */
  backwardSeconds: number;
  /** 初始相位为反向 */
  startReversed: boolean;
  /** 反向相位转角（度，绕 Y；180 = 掉头，+90/-90 = 转角） */
  turnAngle: number;
}

export interface LayoutFlamethrowerStub {
  cookingRate?: number;
}

export interface LayoutCleanPlateStackStub {
  plateCount?: number;
  platePrefabGuid?: string;
}

/** 燃烧弹射器单波落点（世界坐标格心，1.2 的倍数）。 */
export interface BurnerWavePosition {
  x: number;
  z: number;
}

/** 燃烧弹射器波次：intervalSeconds = 距上一波间隔（首波 = 距开局），默认 30s；
 *  positions 允许跨波重叠、波内重复。 */
export interface BurnerWave {
  intervalSeconds?: number;
  positions?: BurnerWavePosition[];
}

export interface LayoutBurnerStub {
  fireMode?: number;
  airTime?: number;
  randomTargetOrder?: boolean;
  hideVisual?: boolean;
  /** 开局延迟（秒，默认 10）：开局 N 秒后发射第一波；后续波按各波间隔顺延。 */
  startDelaySeconds?: number;
  /** 波内发射方式：false/缺省 = 齐射（整波同刻）；true = 顺序逐发——波内落点按
   *  阅读顺序（从上到下、从左到右）依次延迟 fireStaggerSeconds 发射。 */
  sequentialFire?: boolean;
  /** 顺序逐发的逐发间隔（秒，默认 0.35）：第 i 个落点在波时刻 + i×间隔发射。 */
  fireStaggerSeconds?: number;
  /** 波次化落点编排（独立弹窗编辑器维护；写回 flatten 进 stub.targetPositions，
   *  时序由后端 BurnerScheduleBakery 烘焙 TriggerTimer）。有 waves 时顺序发射。
   *  时间模型：第 0 波 t = startDelaySeconds；第 k 波 = 前一波 t + interval[k]。 */
  waves?: BurnerWave[];
}

export interface LayoutRatHeistStub {
  /** 出洞间隔（秒，≥2；缺省 20）。权威 = CustomStub.RatHeist 组件，
   *  载体 = tag "RatHeist|<interval>,<radius>,<speed>,<skin>,<raw>,<plated>,<utensil>"。 */
  interval?: number;
  /** 偷取半径（格，CELL=1.2m；0 = 全厨房）。 */
  radius?: number;
  /** 移动速度倍率（基速 4.5 m/s）。 */
  speed?: number;
  /** 皮肤：retro（默认）/ dlc08（官方 h18 同款贴图换肤）/ cockroach（commonW3 蟑螂低模）。 */
  skin?: string;
  /** 偷原材料（台面自由食材，切没切好都算；正在被切的在容器内部天然偷不到）。 */
  stealRaw?: boolean;
  /** 偷盘子（含盘中菜）。 */
  stealPlated?: boolean;
  /** 偷锅具厨具（正在加热/搅拌台上的仍排除）。 */
  stealUtensil?: boolean;
}

export interface LayoutPlayerStub {
  playerID?: number;
}

export interface LayoutPlateReturnStub {
  /** True = return clean plates/glasses directly; false (default) = dirty ones. */
  returnClean?: boolean;
}

export interface LayoutServingStationStub {
  /** 原生 Horde 服务窗口的订单、血条 UI 局部偏移。 */
  orderUIOffset?: LayoutVector3;
  healthUIOffset?: LayoutVector3;
  /** Legacy single binding (one PlateReturn). Kept for back-compat; superseded
   *  by plateReturnInstanceIds. */
  plateReturnInstanceId?: string;
  /** One-to-many binding to return stations (PlateReturn 脏盘台 and/or
   *  GlassReturn 脏杯台 — they share the same stub type). A serving station may
   *  bind to many returns; a return belongs to at most one serving station. */
  plateReturnInstanceIds?: string[];
}

export interface LayoutSwitchStub {
  startEnabled?: boolean;
  activeMaterialGuid?: string;
  inactiveMaterialGuid?: string;
  /** 未按下颜色（hex，乘法染色；未设置=不覆盖）。 */
  idleColor?: string;
  /** 按下颜色（hex，乘法染色；未设置=不覆盖）。 */
  pressedColor?: string;
}

export interface LayoutPressureSwitchStub {
  occupiedMaterialGuid?: string;
  unoccupiedMaterialGuid?: string;
  /** 未受压颜色（hex，乘法染色；未设置=不覆盖）。 */
  idleColor?: string;
  /** 受压颜色（hex，乘法染色；未设置=不覆盖）。 */
  pressedColor?: string;
}

export interface LayoutMeshWithMaterialStub {
  pseudoPrefabGuid?: string;
  materialGuid?: string;
}

export interface LayoutSOArrayStub {
  pseudoPrefabGuids?: string[];
}

export interface LayoutTerminalStub {
  pilotableObjectInstanceId?: string;
}

/** 摇杆灯（ControlTerminal_Marker）绑定：灯 → 摇杆（Terminal 物品）。
 *  持久化 = 伪根上的 WebCustomStubRuntime.JoystickMarkerLink 组件；运行时
 *  灯色跟随绑定摇杆的占用状态（有人驾驶 = 绿灯亮）。 */
export interface LayoutMarkerLightStub {
  joystickInstanceId?: string;
}

/** 石炉台（oven_furnace_medieval）热源绑定：上游 PseudoPrefabHeatedOvenStub
 *  heatedStation 指向热源伪根（如 workstation_furnace_01 熔炉工作台）。 */
export interface LayoutHeatedOvenStub {
  heatedStationInstanceId?: string;
}

/** 大炮（dlc08/dlc09 cannon）参数。freeRotation=true → 360° 自由旋转（±180°）；
 *  缺省/未配置 = 固定小角度模式（±45°）。 */
export interface LayoutCannonStub {
  freeRotation?: boolean;
}

/** 火锅灶台定时开关（开局自动循环：开 onSeconds 秒 → 关 offSeconds 秒）。
 *  仅 enabled===true 时生效（默认关闭）；开启后关闭期灶台不加热、锅具不烹饪、火焰熄灭。 */
export interface LayoutTimedSwitchStub {
  enabled?: boolean;
  onSeconds?: number;
  offSeconds?: number;
  startOn?: boolean;
}

/** 热水器（web_kettle_hotwater）：烧水秒数与联动开关（展示；权威在 switchLinks）。 */
export interface LayoutKettleStub {
  heatSeconds?: number;
  switchInstanceId?: string;
}

export interface LayoutItem {
  instanceId: string;
  hierarchyPath: string;
  prefabGuid: string;
  prefabAssetPath: string;
  parentPath: string;
  displayName: string;
  localPosition: LayoutVector3;
  worldPosition?: LayoutVector3;
  /** Euler X in degrees — quad-based floor tiles lie flat via x=90. */
  localRotationX?: number;
  localRotationY: number;
  localRotationZ?: number;
  /** 空气墙碰撞盒中心（局部坐标）。 */
  colliderCenter?: LayoutVector3;
  localScale?: LayoutVector3;
  footprint?: { cellsX: number; cellsZ: number };
  walkable?: boolean;
  stubKind?: string;
  /** 空气墙：隐形碰撞块。 */
  airWall?: boolean;
  /** 空气斜坡（v9）：可行走斜坡。Unity 侧 = Ground 层隐形阶梯（Col_AirSlope 根 +
   *  Step 子级，每级挂游戏原生 Steppable 上步组件，逐级 ≤0.3m），玩家可沿坡行走。 */
  airSlope?: boolean;
  /** 斜坡参数（airSlope=true 时有效；Unity 导出时从场景几何精确反推）。 */
  slope?: LayoutAirSlopeStub;
  dispenser?: LayoutDispenserStub;
  webBackpack?: LayoutWebBackpackStub;
  webKillerGhost?: LayoutWebKillerGhostStub;
  conveyor?: LayoutConveyorStub;
  teleportal?: LayoutTeleportalStub;
  ratHeist?: LayoutRatHeistStub;
  foodSpawner?: LayoutFoodSpawnerStub;
  cookingUtensil?: LayoutCookingUtensilStub;
  travelator?: LayoutTravelatorStub;
  flamethrower?: LayoutFlamethrowerStub;
  cleanPlateStack?: LayoutCleanPlateStackStub;
  burner?: LayoutBurnerStub;
  player?: LayoutPlayerStub;
  servingStation?: LayoutServingStationStub;
  /** 原生 Horde 铁门解锁费用（0..2147483647）。 */
  lockable?: { unlockCost?: number };
  plateReturn?: LayoutPlateReturnStub;
  switchStub?: LayoutSwitchStub;
  pressureSwitch?: LayoutPressureSwitchStub;
  terminal?: LayoutTerminalStub;
  /** 摇杆灯（ControlTerminal_Marker）→ 摇杆绑定。 */
  markerLight?: LayoutMarkerLightStub;
  /** 石炉台热源绑定（oven_furnace_medieval）。 */
  heatedOven?: LayoutHeatedOvenStub;
  cannon?: LayoutCannonStub;
  /** Counter/Dispenser etc. appearance SO guid (base PseudoPrefabStub.pseudoPrefabSO). */
  pseudoPrefabGuid?: string;
  /** 写回时把外观恢复为预制件自带皮肤（切回「默认」）。JsonUtility 缺省为 false，不影响其它物品。 */
  resetAppearance?: boolean;
  meshWithMaterial?: LayoutMeshWithMaterialStub;
  soArray?: LayoutSOArrayStub;
  /** 火锅灶台定时开关（cooking_region_floorburner / dlc10 变体）。 */
  timedSwitch?: LayoutTimedSwitchStub;
  /** 热水器（web_kettle_hotwater；CustomStub.Kettle）。 */
  kettle?: LayoutKettleStub;
  /** @deprecated 旧版食材装饰字段；载入时迁移为 commonW1 decor/food prefab。 */
  ingredientDecor?: LayoutIngredientDecorStub;
  /** 分 P：物件所属阶段 id。"base" = 基础层（全程常驻），"p1".."pN" = 对应阶段
   *  slot。仅 partLevel.enabled 时有意义（普关忽略）；真源 = 桥侧
   *  part_level~/part_level.json（GET 按 hierarchyPath 合并盖章）。 */
  partId?: string;
  /** 分 P：是否随阶段切换被替换（P 层内新建默认 true，base 层默认 false）。
   *  M1 数据占位，M2 写回生效。 */
  partScoped?: boolean;
  /** 分 P：离场保护（PartSlotGuard 退场时按世界位姿改挂常驻根，不随 slot 下沉）。
   *  M4 生效，M1 数据占位。 */
  survivesPartSwitch?: boolean;
}

export interface LayoutIngredientDecorStub {
  ingredientGuid: string;
}

/** 空气斜坡参数（v9）：高度+长度+手动角度模型。startY=坡道低端顶面高度（米）。 */
export interface LayoutAirSlopeStub {
  /** 坡角（度，0.5~58；GroundCast 硬上限 58，>45 提醒偏陡）。 */
  angleDeg: number;
  /** 坡道水平投影长度（格，沿 localRotationY 朝向）。 */
  lengthCells: number;
  /** 坡道宽度（格，垂直朝向）。 */
  widthCells: number;
  /** 起点顶面高度（世界 Y，米）。 */
  startY: number;
  /** 调试显示色（"#RRGGBB"，空/未设 = 隐藏）：写回后游戏内生成半透明薄板可见坡面。 */
  debugColor?: string;
}

// ---------- Animation Groups (Animated Objects groups) ----------

export interface AnimGroupWaypoint {
  id: string;
  /** World XZ of the waypoint. */
  x: number;
  z: number;
  /** Keyframe time in seconds inside the event clip (imported levels only). */
  hasTime?: boolean;
  t?: number;
  /** Dwell seconds after arriving at this waypoint before continuing (hold). */
  wait?: number;
  /** Seconds to travel from this waypoint to the next (default: event interval). */
  segmentSeconds?: number;
  /** 二次贝塞尔控制点（本路点→下一路点的段）：缺省 = 直线段。 */
  ctrlHas?: boolean;
  /** 控制点世界 X（ctrlHas=true 时有效）。 */
  ctrlX?: number;
  /** 控制点世界 Z（ctrlHas=true 时有效）。 */
  ctrlZ?: number;
}

export type AnimEventEasing =
  | "linear"
  | "easeIn"
  | "easeOut"
  | "easeInOut"
  | "easeOutBounce"
  | "easeInOutBack";

export interface AnimGroupEvent {
  id: string;
  /** "move" | "wait" | "lift" | "drop" | "rotate" — lift/drop are pure Y clips
   *  (no route); rotate spins each member around its own Y axis.
   *  "shake" | "flash" — 全屏特效（仅特效组 groupKind="fx"）：
   *  shake = 相机抖动一次，flash = 闪电灯明暗交替一次。
   *  "scale" — 缩放（scaleTo 倍率；0=缩没消失、>1=放大，loop=脉冲）。
   *  "tilt" — 翻转/倾斜（绕自身 X/Z 轴 tiltDegrees 度）。
   *  "orbit" — 公转（成员绕 orbitCenterX/Z 圆心转 orbitDegrees 度）。
   *  "fade" — 淡入淡出（fadeTo 透明度：0=隐身、1=显型；材质 alpha 渐变，
   *  运行时 CustomStub.FadeDriver 驱动）。 */
  type: "move" | "wait" | "lift" | "drop" | "rotate" | "shake" | "flash" | "scale" | "tilt" | "orbit" | "fade";
  /** Auto-generated by the backend when empty ("Move1".."MoveN"). */
  triggerName?: string;
  /** 时间轴绝对开始时间（秒，相对组队列启动，0.1 对齐）。事件时间区间
   *  [startTime, startTime+时长] 重叠即并行播放（烘焙为同一组合 clip）。
   *  undefined = 旧顺序数据，加载时按 delay 链自动迁移。 */
  startTime?: number;
  /** @deprecated 旧顺序模型的触发间隔（queue delays[i]）；迁移后由 startTime
   *  差值派生，仅用于迁移计算与旧档兼容。 */
  delay: number;
  /** wait 事件：停顿时长（秒，默认 1，0.1 对齐）。 */
  duration?: number;
  /** rotate 事件：旋转角度（0~360）。 */
  rotateDegrees?: number;
  /** rotate 事件：方向（"cw" 顺时针俯视 / "ccw" 逆时针，默认 cw）。 */
  rotateDirection?: "cw" | "ccw";
  /** rotate 事件：旋转用时（秒，默认 2，0.1 对齐）。 */
  rotateSeconds?: number;
  /** Seconds per waypoint segment inside this event's move clip. */
  intervalSeconds?: number;
  /** Ordered route (contiguous slice of the group waypoint list). */
  waypointIds?: string[];
  /** Loop the clip itself (loopTime=1, no exit transition) — scrolling patterns.
   *  move/rotate 通用；仅在组内最后一个时间簇的唯一事件上生效。 */
  loop?: boolean;
  /** Ping-pong loop: move to the end of the route, then back (wrapMode=PingPong).
   *  Mutually exclusive with loop. Only honored on the last move event. */
  pingpong?: boolean;
  /** lift/drop: 相对位移量 Δy —— 每个成员从自身当前高度上升/下降该量
   *  （lift 默认 1；drop 0 = 落回原高度）。非绝对目标高度。 */
  yTo?: number;
  /** Vertical motion seconds: lift/drop clip duration, or the move event's rise time. */
  liftSeconds?: number;
  /** move events: lift height above the base before moving (0 = no lift). */
  liftHeight?: number;
  /** move events: seconds to lower back at the end (0 = stays up). */
  dropSeconds?: number;
  /** shake 事件：抖动幅度（米，默认 0.15）——相机 localPosition 抖动的半幅。 */
  shakeAmplitude?: number;
  /** flash 事件：闪电峰值光照强度（默认 4，对齐 oc1 4-2 的 day 灯峰值）。 */
  flashIntensity?: number;
  /** flash 事件：闪电颜色（"#rrggbb"，默认淡蓝白 #DEE1FF）。 */
  flashColor?: string;
  /** flash 事件：雷声 AudioTrigger 事件名（默认 DynamicStage01Thunder，空 = 无声）。 */
  soundCue?: string;
  /** scale 事件：目标比例（相对初始尺寸倍率；0=缩没隐身、1=原尺寸、>1=放大，默认 0）。 */
  scaleTo?: number;
  /** scale 事件：过渡用时（秒，默认 1）。 */
  scaleSeconds?: number;
  /** tilt 事件：倾斜角度（带符号 -180~180；正=绕轴正向翻转）。 */
  tiltDegrees?: number;
  /** tilt 事件：旋转轴（"x" 俯仰 | "z" 侧倾，默认 x）。 */
  tiltAxis?: "x" | "z";
  /** tilt 事件：翻转用时（秒，默认 1）。 */
  tiltSeconds?: number;
  /** orbit 事件：公转圆心世界 X（成员半径=各自初始位到圆心距离）。 */
  orbitCenterX?: number;
  /** orbit 事件：公转圆心世界 Z。 */
  orbitCenterZ?: number;
  /** orbit 事件：公转角度（度，默认 360=整圈；loop=持续公转）。 */
  orbitDegrees?: number;
  /** orbit 事件：公转用时（秒，默认 8）。 */
  orbitSeconds?: number;
  /** orbit 事件：方向（默认 cw，同 rotate 约定）。 */
  orbitDirection?: "cw" | "ccw";
  /** fade 事件：目标透明度（0=隐身、1=显型，默认 0；跨事件绝对目标）。 */
  fadeTo?: number;
  /** fade 事件：过渡用时（秒，默认 1）。 */
  fadeSeconds?: number;
  /** 进度缓动（move/scale/lift/drop/rotate/tilt/orbit/fade 通用；烘焙与预览同名同公式）。 */
  easing?: AnimEventEasing;
}

export interface AnimGroupMemberOffset {
  instanceId: string;
  x: number;
  z: number;
  /** Phase shift in seconds (looping scroll members, time-shifted route). */
  t?: number;
  /** Bind this member to a specific waypoint: it holds at that point (+ offset)
   *  for the whole sequence instead of riding the route. */
  followWaypointId?: string;
  /** Plain-object member display name (imported levels; web display only). */
  displayName?: string;
  /** Full scene hierarchy path of the member (web shows its child items). */
  hierarchyPath?: string;
}

export interface AnimGroupMember {
  instanceId: string;
  /** Plain-object member display name (imported levels; web display only). */
  displayName?: string;
  /** Full scene hierarchy path of the member (web shows its child items). */
  hierarchyPath?: string;
}

/** A named container grouping some of the move group's members together.
 *  Organizational only — the flat member lists remain the bake's source of truth. */
export interface AnimGroupMemberGroup {
  id: string;
  name: string;
  /** Instance ids of members in this group (subset of item/floor/object ids). */
  memberInstanceIds: string[];
}

/** 按住式门组内的单门旋转覆盖（门参数放门自身；未配置的门沿用组事件默认值）。 */
export interface AnimGroupDoorMotion {
  instanceId: string;
  direction: "cw" | "ccw";
  angleDegrees: number;
  durationSeconds: number;
}

export interface AnimGroup {
  id: string;
  displayName: string;
  /** 组类型："members"（默认，驱动物品/地板成员）| "fx"（全屏特效组，无成员，
   *  事件仅 shake/flash/wait，单一特效类型——shake 驱动相机、flash 驱动
   *  Lights/FX_Lightning 专用方向光，宿主不同故不允许混排）| "pilot"
   *  （摇杆操控组：整组成员（地板+核心层+装饰）烘成原版 PilotMovement 刚体，
   *  由 terminalInstanceId 指向的摇杆驾驶；无路线/事件，waypoints/events
   *  恒空，相对位置运行时保持不变）。 */
  groupKind?: "members" | "fx" | "pilot";
  /** groupKind="pilot"：绑定的摇杆 item instanceId（绑定权威：
   *  组 → 终端；终端条目级 terminal.pilotableObjectInstanceId 保持为空）。 */
  terminalInstanceId?: string;
  /** groupKind="pilot"：驾驶移速（米/秒，原版 PilotMovement.MoveSpeed；缺省
   *  2.5）。松开摇杆后自动吸附最近网格中心（原版行为）。 */
  moveSpeed?: number;
  /** 自动播放或仅由按钮序列触发。缺省 = auto，兼容旧关卡。 */
  triggerMode?: "auto" | "button";
  /** 按钮组的节点推进语义：timeline = 每次按压整组按时间轴连播（一组=一个节点）；
   *  press = 组内每个事件一个节点，每次按压只推进一个事件（节点环控制器，
   *  用于「同一物体往返翻转」等一个成员进不了两个组的场景）；
   *  hold = 压力开关按住式：事件 1 = 站上、事件 2 = 离开，Enter/Exit 直连组根
   *  Animator（仅支持压力开关 + 两个 rotate 事件）。缺省 = timeline。 */
  advanceMode?: "timeline" | "press" | "hold";
  /** Unity instance ids ("u:xxx"/"new:xxx") of the items driven by this group. */
  itemInstanceIds: string[];
  /** Unity instance ids of the floor (Plane/Quad) objects driven by this group. */
  floorInstanceIds: string[];
  /** Unity instance ids of plain scene objects driven by this group (imported). */
  objectInstanceIds: string[];
  /** Per-member local offset from the route (parallel tracks; imported levels). */
  memberOffsets?: AnimGroupMemberOffset[];
  /** Members that hold still while the route moves. */
  memberStatic?: AnimGroupMember[];
  /** Seconds after round start before the queue begins (TriggerTimer). */
  startDelay: number;
  /** Loop the whole trigger queue (loopWhenFinished + loopDelay). */
  loop: boolean;
  loopDelay: number;
  /** Queue waits for the animator's finished trigger before advancing. */
  waitForFinished?: boolean;
  /** External trigger name that starts the queue (empty = auto start). */
  startTrigger?: string;
  /** External trigger name that cancels the queue. */
  cancelTrigger?: string;
  /** Trigger broadcast when the whole queue finishes (target = group root). */
  endTrigger?: string;
  /** Trigger name the animator emits on clip completion (default "AnimationFinished"). */
  finishedTrigger?: string;
  /** Animator.applyRootMotion. */
  applyRootMotion?: boolean;
  waypoints: AnimGroupWaypoint[];
  events: AnimGroupEvent[];
  /** 按住式组：按门实例覆盖开门方向/角度/时长（缺省沿用 events 的 rotate 默认值）。 */
  doorMotions?: AnimGroupDoorMotion[];
  /** User-created member groups (organizational containers; baked as sub-roots). */
  memberGroups?: AnimGroupMemberGroup[];
  /** Backend-owned: hierarchy path of the created "Animated Objects" group root. */
  groupHierarchyPath?: string;
  /** 分 P 动画角色：缺省/"gameplay" = 普通关卡动画；"partTransition" = 分 P 槽位
   *  转场组（成员 = slot 根，按 slot 组织，M3 烘焙生效）；"partStable" = 某 P
   *  稳定期环境动画（预留）。随 AnimGroupSource 嵌入 JSON 往返。 */
  animRole?: "gameplay" | "partTransition" | "partStable";
  /** 分 P：组所属阶段 id；带 partId 的普通动画组烘焙时组根强制迁入
   *  Design/PartSlots/<pid>/AnimGroups/（M3）。 */
  partId?: string;
}

export interface AnimControlData {
  groups: AnimGroup[];
}

export interface LayoutDocument {
  sceneAssetPath: string;
  /** KitchenLoaderManager Ceiling Height; absent means keep the scene default. */
  hasCeilingHeight?: boolean;
  ceilingHeight?: number;
  /** Chefs 下每位出生点的头灯（对齐 OC1_Story_4_2）；写回时由 ChefHeadLightBakery 烘焙。 */
  chefHeadLightsEnabled?: boolean;
  /** Spot Light range；缺省 10（与 OC1 4-2 一致）。 */
  chefHeadLightRange?: number;
  items: LayoutItem[];
  /** Editable floor/background plane objects (scene-embedded). */
  floors?: FloorObject[];
  /** Read-only walkable collision rectangles. */
  walkable?: WalkableRect[];
  /** Read-only death configuration. */
  deathInfo?: DeathInfo;
  /** 动画组（装饰 + 物品层的移动/旋转等动画；写回时烘焙为原生 Animator 动画）。 */
  animControls?: AnimControlData;
  /** @deprecated 旧键名（moveControls），仅读取兼容旧文档；写入一律用 animControls。 */
  moveControls?: AnimControlData;
  /** 开关联动（按钮 → 断头台/饮料机/酱料机等目标）。
   *  id 约定同传送门："u:<instanceID>"（既有场景对象）或文档 instanceId（"new:..."）。 */
  switchLinks?: SwitchLink[];
  /** 按钮/压力开关 ↔ 动画组联动（顺序触发 / 运行期锁定 / 共轭 / 互锁）。
   *  仅全量保存携带（引用动画组，与 animControls 同策略）。 */
  buttonLinks?: ButtonLinkData;
  /** 按钮 ↔ 事件组联动（顺序广播多事件组 / 完成门控）。
   *  仅全量保存携带（引用场景物品）。 */
  buttonEvents?: ButtonEventData;
  /** 同轴按钮组（≥2 按钮时间窗内集齐才触发目标）。
   *  仅全量保存携带（引用场景物品）。 */
  coaxialLinks?: CoaxialLinkData;
  randomTriggers?: RandomTriggerData;
  /** 分 P（多阶段布局）配置；缺省或 enabled:false = 普通单阶段关卡。
   *  enabled 后不可逆（后端拒绝降级）。真源 = 桥侧 part_level~/part_level.json。 */
  partLevel?: PartLevelConfig;
  /** 游戏相机（背景色 / FOV；仅全量写回携带）。 */
  cameraInfo?: CameraInfo | null;
  /** Art/Lights 非 prefab 灯光（颜色/强度/范围/启用；仅全量写回携带）。 */
  lights?: LightInfo[];
}

// ---------- 分 P（多阶段布局，docs/10-分P关卡功能规格.md） ----------

/** slot 根停放方向：down/up = ∓Y，left/right = ∓X（世界轴）。入场恒从自身 park
 *  回零、退场恒 0 → park（clip 关键帧绝对坐标，每 P 单一 park → 拷贝式循环无漂移）。 */
export interface PartParkConfig {
  axis: "down" | "up" | "left" | "right";
  /** 停放偏移量（米，默认 30，合法 5~200）。 */
  offset: number;
}

/** 一个阶段（P）。时长不在此（唯一权威 = transitions[].stableSeconds，决策 D4）。 */
export interface PartConfig {
  /** "p1".."pN"（稳定 id，创建后不变）。 */
  id: string;
  /** 作者可读名（如「开局」「一分钟后」）。 */
  label?: string;
  /** 退场去向（缺省 down/30）：P2+ 兼作停放/入场位；P1 初始在场偏移恒 0，
   *  其 park 仅作 Exit 目的地。 */
  park?: PartParkConfig;
  /** 背景层是否随本 P 替换（默认 false）。 */
  replaceBackground?: boolean;
}

/** 一段转场（线性链第 k 段：pk → pk+1）。preset 只定义节奏与演出；
 *  方向由各 P 的 park 决定（决策 Q1）。M3 烘焙生效，M1 仅数据。 */
export interface PartTransitionConfig {
  id: string;
  fromPartId: string;
  toPartId: string;
  /** 恒为 "partTransition"。 */
  kind: "partTransition";
  /** "sink_then_rise"（先后）| "slide_cross"（并行）。
   *  wave_wipe（海浪拍击）已下架（v3.4，以后再做）：旧档残留按 slide_cross 归一。 */
  preset: "sink_then_rise" | "slide_cross";
  /** fromPart 的稳定时长（秒，唯一权威，>0）。 */
  stableSeconds: number;
  /** 转场总时长（秒，= out/in 编排结果）。 */
  totalSeconds: number;
  outSeconds: number;
  inSeconds: number;
  /** 可选 fx 组 id（shake/flash，M3 绑定）。 */
  fxGroupId?: string;
  /** 下一 P 上浮完成（Stable）后清理旧 P 内容物（默认 true）：散落食材销毁；
   *  锅/盘/脏盘/灭火器等带重生行为的道具走原版重生、落到新 P 空闲站台
   *  （跨 P 携带，v3.4/D16）。 */
  cleanupContents?: boolean;
  /** Stable（新 P 就位）后延迟 N 秒再清理（默认 0）。 */
  cleanupDelaySeconds?: number;
  /** @deprecated v3.4（D15）废除：Design 根大扫除整段移除，base 层任何东西不清扫。
   *  字段保留仅为旧档反序列化兼容，烘焙一律忽略。 */
  killLooseEverywhere?: boolean;
  /** @deprecated v3.4（D15）同 killLooseEverywhere，烘焙一律忽略。 */
  killAttachedEverywhere?: boolean;
}

/** 分 P 顶层配置。运行时无循环（决策 Q2）——循环体验用「拷贝分 P」手动延长链。 */
export interface PartLevelConfig {
  enabled: boolean;
  parts: PartConfig[];
  /** 线性 N−1 段（pk → pk+1），校验器保证连贯。 */
  transitions: PartTransitionConfig[];
  /** 向导默认 preset（仅 UI 默认值）。 */
  defaultTransitionPreset?: PartTransitionConfig["preset"];
}

/** 游戏相机信息：背景色与 FOV 可编辑，transform 为只读快照（绘制视野用）。 */
export interface CameraInfo {
  /** "#rrggbb" — 相机 clear 色（空洞主题下即游戏背景色）。 */
  backgroundColor: string;
  fieldOfView: number;
  /** 主相机 MultiplayerCamera.m_minDistance（分屏单目标默认跟随距离；缺省用 5）。 */
  minDistance?: number;
  /** 只读：主相机世界位置与欧拉角快照（度）。 */
  position: LayoutVector3;
  pitch: number;
  yaw: number;
  roll: number;
  nearClip: number;
  farClip: number;
  /** 出发点位置是否被编辑过（true 时写回 X/Z，Y 永不写；缺省 false → 后端 no-op）。 */
  positionEdited?: boolean;
  /** 多镜头分屏：按场景内本地厨师数量自动 1/2/3/4 镜头。
   *  开启后运行时单向生效（原版镜头屏蔽、忽略「出发点位置」偏移）。 */
  splitScreen?: boolean;
  /** 分屏每镜头参考（按镜头 1..4 顺序）：各自相对玩家的 offset / FOV / 大小 / 显示。 */
  splitScreenCameras?: SplitScreenCameraSetting[];
  /** 进场动画（null = 未配置，写回不动场景；vanilla = 恢复原版 PullBackIntro）。 */
  intro?: CameraIntroSetting;
}

/** 进场动画配置：自定义模式写回时烘焙专属 clip + 两态 controller 整替 Animator，
 *  结束画面恒为最终镜头。raft/space 为官方变体（同时改变待机行为）。
 *  分屏开启时原版镜头被屏蔽，进场动画不可见（前端禁用配置）。 */
export interface CameraIntroSetting {
  /** vanilla | none | pullBack | rotateLeft | rotateRight | focus | tour
   *  | dollyIn | dive | orbit | raft | space */
  mode:
    | "vanilla"
    | "none"
    | "pullBack"
    | "rotateLeft"
    | "rotateRight"
    | "focus"
    | "tour"
    | "dollyIn"
    | "dive"
    | "orbit"
    | "raft"
    | "space";
  /** 时长秒（自定义模式，0.5–6，默认 2）。 */
  duration?: number;
  /** 起始沿视轴拉近米数（pullBack/dollyIn/dive/rotate 默认 5；orbit = 环绕半径
   *  默认 8；focus/tour 水平平移不使用）。 */
  startDistance?: number;
  /** 起始偏航幅度度（rotateLeft/rotateRight，5–90，默认 30）。 */
  rotateAngle?: number;
  /** 聚焦目标（focus 模式）：X/Z 均生效（相机水平全向平移到目标上方，高度/朝向不变）。 */
  focusTarget?: { x: number; z: number };
  /** 巡回路径点 A/B（tour 模式）：仅 X 生效（Z 恒为主相机 Z）。相机在 A、B 的
   *  X 轴上方水平巡航（A → B → 归位），高度/朝向与主相机完全一致。 */
  tourA?: { x: number; z: number };
  tourB?: { x: number; z: number };
  /** dive 起始抬升米数（默认 10，2–40）。 */
  diveHeight?: number;
  /** orbit 环绕角度（90–360，默认 180）。 */
  orbitAngle?: number;
  /** orbit 方向（默认 right）。 */
  orbitDirection?: "left" | "right";
}

export interface SplitScreenCameraSetting {
  /** false = 编辑器不画该参考，且运行时该玩家画面不生成（保留黑框）。 */
  visible?: boolean;
  /** 相对玩家位置：玩家 + offset*size = 相机初始位。 */
  offset?: LayoutVector3;
  /** <=0 沿用主相机 FOV。 */
  fieldOfView?: number;
  /** 相机距离倍率（1=默认，>1 更远，<1 更近）。 */
  size: number;
}

/** Art/Lights 子树中非 prefab instance 的灯光（prefab 灯作为普通 item 往返）。 */
export interface LightInfo {
  /** 场景层级路径（如 "Art/Lights/day"），写回按路径匹配。 */
  hierarchyPath: string;
  displayName: string;
  /** LightType 枚举值（0=Spot 1=Directional 2=Point 3=Area）。 */
  lightType: number;
  color: string;
  intensity: number;
  range: number;
  spotAngle: number;
  enabled: boolean;
  /** 世界位置；positionEdited 为 true 时写回 Unity。 */
  position?: LayoutVector3;
  positionEdited?: boolean;
  /** 世界欧拉角（度）；rotationEdited 为 true 时写回 Unity。 */
  eulerAngles: LayoutVector3;
  rotationEdited?: boolean;
  /** LightShadows：0=None 1=Hard 2=Soft */
  shadows?: number;
  shadowStrength?: number;
  bounceIntensity?: number;
  innerSpotAngle?: number;
  /** LightmapBakeType 枚举整型 */
  lightmapping?: number;
}

export interface SwitchLink {
  /** 开关对象（按钮/Switch stub 所在物品）。 */
  switchId: string;
  /** 被触发的目标对象。 */
  targetId: string;
  /** 触发消息名（TriggerOnObject.m_triggerToFire；缺省后端按 "Switch" 处理）。 */
  trigger?: string;
}

// ---------- Button ↔ AnimGroup links（按钮/压力开关 联动动画组） ----------

/** 按钮/压力开关 → 动画组联动。
 *  顺序触发：每按一次按 groupNames 顺序启动下一组（最后一组后循环回第一组）；
 *  lockUntilFinished：组运行期间忽略按压（组完成后才接受下一次）。
 *  共轭（sharedSourceIds）：多按钮共享同一序列，同时开/关，按任一等同推进。
 *  互锁（pairId）：两个 link 共享 pairId（一对一），各绑独立动画组——
 *  仅一方可按，本侧各组全部完成后对方抬起（反之亦然）。 */
export interface ButtonLink {
  id: string;
  /** 触发源物品 instanceId（Switch / PressureSwitch）。 */
  sourceId: string;
  /** 共轭按钮 instanceId 列表：与主源接线到同一动画组序列，同时开/关。 */
  sharedSourceIds?: string[];
  /** 按顺序触发的动画组 displayName 列表（displayName 是跨保存的稳定键）。 */
  groupNames: string[];
  /** loop = A-B-C-A；pingpong = A-B-C-B-A。缺省 = loop。 */
  sequenceMode?: "loop" | "pingpong";
  /** true = 动画组运行期间忽略按压（完成后才接受下一次按压）。 */
  lockUntilFinished: boolean;
  /** 同按模式：一次按压同时启动全部绑定组（各组独立推进，最快组完成即解锁）。 */
  simultaneous?: boolean;
  /** 互锁对 id（两个 link 共享；空/缺省 = 非互锁）。 */
  pairId?: string;
  /** 互锁对中本按钮初始为抬起（可按）状态。 */
  pairStartsUp?: boolean;
}


export interface ButtonLinkData {
  links: ButtonLink[];
}

// ---------- 按钮事件组（按钮 → 多事件组顺序广播） ----------

/** 事件组内单条事件：按下按钮时对目标物品广播 trigger；
 *  doneTrigger 非空时目标完成该事件会广播 doneTrigger，组内全部事件完成后按钮才可再按。 */
export interface ButtonEvent {
  /** 目标物品 instanceId（"u:<instanceID>" 或文档 instanceId）。 */
  targetId: string;
  /** 广播给目标的触发消息（如 switch_dlc08_drink_machine_1）。 */
  trigger: string;
  /** 目标完成事件时广播的触发消息（可选；不配 = 该事件立即视为完成）。 */
  doneTrigger?: string;
}

export interface ButtonEventGroup {
  id: string;
  events: ButtonEvent[];
}

/** 按钮 ↔ 事件组联动：每次按压按顺序广播下一事件组的全部事件（最后一组后循环回第一组）；
 *  组内全部事件完成（doneTrigger 或立即完成）后才接受下一次按压。 */
export interface ButtonEventLink {
  id: string;
  /** 触发源物品 instanceId（Switch / PressureSwitch）。 */
  sourceId: string;
  groups: ButtonEventGroup[];
}

export interface ButtonEventData {
  links: ButtonEventLink[];
}

// ---------- 同轴按钮组（多按钮时间窗内集齐 → 目标广播） ----------

/** 同轴按钮组：全部成员按钮在窗口时间内（从第一个按下起计时，0.35~5s，默认 1s）
 *  先后按下才向全部目标广播触发消息（断头台 Chop 等）；超时未集齐自动弹回已按
 *  按钮且不触发；成功后全组锁定 0.35s 再弹回（可立刻下一轮）。一只按钮只属一组。 */
export interface CoaxialLink {
  id: string;
  /** 成员按钮 instanceId 列表（≥2；Switch / PressureSwitch）。 */
  sourceIds: string[];
  /** 同按窗口（秒，0.35~5）。 */
  windowSeconds: number;
  /** 目标物品 instanceId 列表（可空 = 纯同轴组，事后在右键菜单接目标）。 */
  targetIds: string[];
  /** 与 targetIds 平行的触发消息（空串 = 按目标机器原生名：断头台 Chop /
   *  饮料酱料机 Next / 大炮 Launch）。 */
  triggers: string[];
}

export interface CoaxialLinkData {
  links: CoaxialLink[];
}

// ---------- 随机触发器（信号/按钮输入 → 按权重随机选一候选发出） ----------

/** 可编程参数值：mode 0=无参数（只发信号名） 1=固定字符串 fixedValue
 *  2=候选列表 candidates 随机选一 3=随机字符串（stringLength 位 + 可选 charset）
 *  4=随机 digits 位整数 5=数值区间 [minValue,maxValue]（decimals 位小数，0=整数）。 */
export interface RandomTriggerParam {
  mode: number;
  fixedValue?: string;
  candidates?: string[];
  stringLength?: number;
  charset?: string;
  digits?: number;
  minValue?: number;
  maxValue?: number;
  decimals?: number;
}

/** 候选输出：信号名 + 参数规则 + 权重 + 目标。 */
export interface RandomTriggerEntry {
  /** 信号名（非空；发出的最终信号 = 信号名 + 分隔符 + 参数值）。 */
  trigger: string;
  /** 参数规则（null / mode=0 = 无参数）。 */
  param?: RandomTriggerParam | null;
  /** 权重（≥0；全 0 视为等权）。 */
  weight: number;
  /** 目标引用：""（或缺省）= 发给节点自身物体；"u:<instanceID>" = 场景物品；
   *  "rt:<linkId>" = 其他随机触发器节点。 */
  targetRef?: string;
}

/** 随机触发器节点：一个信号输入（或任一源按钮按下）→ 按权重随机选一个候选
 *  发出；冷却限流 N 秒内只触发一次（0=不限）。烘焙为 Design/RandomTrigger
 *  Logic（CustomStub.RandomTrigger，文档级，仅全量保存携带）。 */
export interface RandomTriggerLink {
  id: string;
  /** 源按钮 instanceId 列表（可空 = 纯信号输入模式；任一按下即掷骰）。 */
  sourceIds?: string[];
  /** 输入信号名（空 = 匹配任意输入信号）。 */
  inputTrigger?: string;
  /** 冷却限流秒数（≥0；0 = 不限流）。 */
  cooldownSeconds?: number;
  /** 参数分隔符（默认 ":"）。 */
  separator?: string;
  /** 候选列表（≥2）。 */
  entries: RandomTriggerEntry[];
}

export interface RandomTriggerData {
  links: RandomTriggerLink[];
}

export type SurfaceKind =
  | "solid"
  | "ice"
  | "snow"
  | "sand"
  | "alien"
  | "walkway"
  | "carpet"
  | "section"
  | "conveyor"
  | "background";

export interface FloorObject {
  instanceId: string;
  hierarchyPath: string;
  parentPath: string;
  displayName: string;
  surfaceKind: string;
  meshType: "plane" | "quad" | "prefab";
  meshFileId?: number;
  materialGuid?: string;
  materialAssetPath?: string;
  materialName?: string;
  localPosition: LayoutVector3;
  worldPosition: LayoutVector3;
  localRotationY: number;
  localScale: LayoutVector3;
  widthUnits: number;
  depthUnits: number;
  widthCells: number;
  depthCells: number;
  prefabGuid?: string;
  prefabAssetPath?: string;
  /** Themed floor: exact prefab-instance scale/rotation captured at merge time,
   *  reused on write-back while the rect size is unchanged (official scenes use
   *  non-cell-aligned scales like 4×2.5m — quantizing them would shift visuals). */
  prefabScale?: LayoutVector3;
  prefabScaleCellsW?: number;
  prefabScaleCellsD?: number;
  /** Euler X of the source prefab instance (default 90 for flat quads). */
  prefabRotX?: number;
  /** Optional manual tint color (hex) for a solid floor — a user-driven recolor
   *  feature independent of the floor's material / surface kind. */
  tintColor?: string;
  /** Whether the tint is active. When false the floor uses its real material
   *  even if tintColor is set (so you can switch materials without the tint
   *  overriding). */
  tintEnabled?: boolean;
  /** Image floor: a solid Plane textured by an image uploaded into the level's
   *  data dir (Assets/LevelSets/<set>/data/). Set together with imageMode. */
  imageTexturePath?: string;
  /** Image tiling mode: "tile" repeats the image once per cell; "stretch"
   * stretches one copy across the whole floor rect; "warp" perspective-fits the
   * image to the game camera frustum so it shows undistorted on screen (mesh
   * is baked per camera; the floor's w/d cells only size its walk collider). */
  imageMode?: "tile" | "stretch" | "warp";
  /** Image opacity 0..1 (default 1 = fully opaque). */
  imageOpacity?: number;
  /** Image rotation in degrees, snapped to 90° steps (0/90/180/270, clockwise
   *  viewed from above). Default 0. */
  imageRotation?: number;
  /** Material floor texture tiling in grid cells (repeat count along width/depth).
   *  Defaults to widthCells/depthCells when unset. */
  materialTilingW?: number;
  materialTilingD?: number;
  /** PBR override for plain material floors. false = keep the material's own
   *  values (write-back then uses the base/tiling material as before). */
  pbrOverride?: boolean;
  /** Metalness 0..1, baked into the variant material's _Metallic on write-back.
   *  Without override holds the source material's actual value (display baseline
   *  filled by SceneFloorExporter). */
  metallic?: number;
  /** Smoothness 0..1, baked into the variant material's _Glossiness on
   *  write-back. Without override = source material baseline. */
  smoothness?: number;
  /** Unity Standard rendering mode override (plain material floors).
   *  false = keep the material's own mode. */
  renderModeOverride?: boolean;
  /** 0=Opaque 1=Cutout 2=Fade 3=Transparent, baked via the Standard
   *  render-mode recipe (blend/ZWrite/keywords/queue) on write-back.
   *  Without override = source material _Mode baseline. */
  renderMode?: number;
  /** 空气地板：不可见，仅可行走。 */
  airFloor?: boolean;
  /** 分 P：地板所属阶段 id（"base" | "p1".."pN"）。同 LayoutItem.partId。 */
  partId?: string;
}

export interface WalkableRect {
  surfaceType: "solid" | "ice";
  cx: number;
  cz: number;
  sx: number;
  sz: number;
  sourcePath?: string;
}

export interface KillPlaneInfo {
  hierarchyPath: string;
  respawnType: string;
  deathEffectName: string;
  cx: number;
  cz: number;
  sx: number;
  sz: number;
}

export interface DeathInfo {
  deathType: "water" | "goo" | "fall";
  deathEffectName: string;
  killPlanes: KillPlaneInfo[];
}

export interface FloorMaterial {
  guid: string;
  id: string;
  assetPath: string;
  nameZh: string;
  nameEn?: string;
  sizeTag?: string;
  /** Level set name or "common01"/"common02" (static floor-materials.json only). */
  source?: string;
  /** 贴图缩略图存在（web/public/icons/floor-materials/<id>.png）——选择器展示材质球图。 */
  icon?: boolean;
}

export interface FloorMaterialCatalog {
  materials: FloorMaterial[];
}

export interface GridInfo {
  found: boolean;
  worldPosition: LayoutVector3;
  cellSize: LayoutVector3;
  gridHalfSizeX: number;
  gridHalfSizeY: number;
  gridHalfSizeZ: number;
  origin: number;
}

export interface LevelSetScene {
  assetPath: string;
  levelSet: string;
  sceneName: string;
}

/** 食材/菜谱来源组（后端 LayoutEditorCatalogApi.FoodGroupOf）。
 *  commonW2 共享库分两组：`burger`=custom_recipes/burger/ 子树（🍔 Burger大全）、
 *  `commonw2`=库内其余分类（fry/ 炸物、pasta/ 意面…，📚 扩展菜谱）。
 *  commonW3 Web 扩展菜谱（沙拉大全 + Web 果汁大全，Web 前缀命名）。 */
export type FoodGroup =
  | "core"
  | "custom"
  | "dlc02"
  | "dlc05"
  | "levelset"
  | "web"
  | "burger"
  | "commonw2"
  | "commonw3"
  | string;

export interface IngredientEntry {
  guid: string;
  id: string;
  nameZh: string;
  nameEn?: string;
  assetPath: string;
  group?: FoodGroup;
  icon?: boolean;
  /** custom_content 自定义食材：图标直链（带 updatedAt 防缓存）；优先于静态图标目录。 */
  iconUrl?: string;
  /** node 型食材（SO 目标是 bundle 内 OrderDefinitionNode 而非 .prefab）：
   *  无实体 prefab，食材箱/食材生成器无法生成，只能经加工或专属机器产出。 */
  nodeOnly?: boolean;
}

export interface RecipeEntry {
  guid: string;
  id: string;
  nameZh: string;
  nameEn?: string;
  assetPath: string;
  cookingStep?: string;
  /** 装盘容器 id（Plate / Glass / …），用于关卡编辑器推断容器堆。 */
  platingStep?: string;
  ingredients?: string[];
  /** Direct composition ids for custom recipes (sub-recipe ids and/or ingredient ids). */
  compositionIds?: string[];
  /** 工序分组（构建期生成；web/custom 菜谱用于菜谱卡与锅具装填）。 */
  cookingGroups?: RecipeCookingGroup[];
  ingredientCount?: number;
  cookingStepCount?: number;
  score?: number;
  /** Order appearance weight from the active level recipe list. */
  weight?: number;
  isCustom?: boolean;
  group?: FoodGroup;
  /** Recipe family: burger / pizza / sushi / kebab / smoothie / … */
  type?: string;
  /** 二级分类（仅 Burger大全 group==="burger" 有值）：
   *  assembly / classic / deluxe / mega / breakfast / seafood / veggie / filling。 */
  subtype?: string;
  /** 内置沙拉：剧情食材及其酱扩展独占 non_dlc11_official；其余为互斥酱料组 + 可交叉官方来源组。旧目录由前端计算。 */
  saladSubgroups?: import("./recipeGroups").SaladSubgroup[];
  /** score-0 半成品（面糊/炸物部件/自选披萨部件），不可作为关卡菜谱 */
  intermediate?: boolean;
  /** Mixed 类型自定义菜谱：先搅拌（MixingBowl）再烹饪（卡片显示双步骤）。 */
  mixing?: boolean;
  /** 组装定义子类标记："burger" / "pizza" / ""（普通菜谱；Optional tab 与清单过滤用）。 */
  optionalKind?: string;
  /** 自定义菜谱一级分类 id（关卡集 CustomRecipeConfig 或 commonW2 的 "burger"）；仅 isCustom 有值，
   *  汇总页/分工页按它给自定义菜谱做子分组。 */
  category?: string;
  /** 自定义菜谱二级分类（分类目录下的子目录名，""=直接放在分类目录下）。 */
  subcategory?: string;
  icon?: boolean;
}

export type WorkloadMode = "2p" | "3p" | "4p";

export interface WorkloadModeData {
  players: Array<{ cells: string[] }>;
}

export interface WorkloadSnapshot {
  algorithmVersion: number;
  savedAt: string;
  layout: LayoutDocument;
  recipes: RecipeEntry[];
  configs: PerPlayerConfig[];
  parameters: { washSec: number; walkSpeed: number };
}

export interface LevelWorkloadData {
  schemaVersion: number;
  modes: Partial<Record<WorkloadMode, WorkloadModeData>>;
  calculationSnapshot?: WorkloadSnapshot;
}

export interface WorkloadResult {
  exists: boolean;
  json: string;
}

export interface CookingStepEntry {
  guid: string;
  id: string;
  nameZh: string;
  nameEn?: string;
  kind: "cooking" | "plating";
  assetPath: string;
  bundleName?: string;
  group?: FoodGroup;
}

export interface CookingStepCatalog {
  cookingSteps: CookingStepEntry[];
}

export interface DirectoryEvent {
  id: string;
  eventsZh: string[];
  desc: string;
}

export interface AudioTheme {
  key: string;
  directories: string[];
  ambiences: string[];
  bgm: string[];
  deathTheme: string;
}

export interface DeathTheme {
  key: string;
  effectIdHint: string;
  note: string;
}

export interface AmbienceLabel {
  name: string;
  zh: string;
}

export interface AudioItemRule {
  items: string[];
  theme?: string;
  directories?: string[];
  ambiences?: string[];
  labelZh: string;
}

export interface AudioKnowledge {
  baseBundles: string[];
  alwaysLoadedBundles: string[];
  mandatoryDirectoryIds: string[];
  /** 实际存在于至少一个 AudioDirectoryData 的 GameLoopingAudioTag；其余枚举值无音频资源，选了运行时会崩溃 */
  availableAmbiences?: string[];
  directoryEvents: DirectoryEvent[];
  themes: AudioTheme[];
  deathThemes: DeathTheme[];
  ambienceLabels: AmbienceLabel[];
  itemAudioRules: AudioItemRule[];
}

export interface AudioCatalog extends AudioKnowledge {
  music: MusicEntry[];
  audioDirectories: AudioDirectoryEntry[];
  deathEffects: DeathEffectEntry[];
}

export interface BundleAnalysis {
  base: string[];
  alwaysLoaded: string[];
  required: string[];
  current: string[];
  missing: string[];
  extras: string[];
}

export interface LevelRecipes {
  gameMode?: LevelGameMode;
  /** 原生订单、阶段或波次的需求并集，不含可编辑的 Campaign 普通菜单。 */
  nativeRecipeGuids?: string[];
  levelInfoAssetPath: string;
  levelName: string;
  recipeGuids: string[];
  /** 与 recipeGuids 对应的菜谱 id（文件名），前端据此按 id 兜底匹配勾选状态。 */
  recipeIds?: string[];
  /** optionalRecipeMatchListItems 回显（菜谱管理 Optional tab）。 */
  optionalItems?: LevelOptionalItem[];
  /** includeRecipeMatchLists 回显（菜谱管理 Matchlist tab）。 */
  matchlists?: LevelMatchlistRef[];
}

// ---------- 订单顺序（关卡 data 目录 order_seq~/order_seq.json；写回/导出时
// ---------- LayoutEditorOrderSequenceBake 烘焙进场景，运行时接管出单） ----------

export interface OrderSequenceGroup {
  /** 0 = 按序出（recipeGuids 保序、可重复）；1 = 随机批（原版防重复随机）。 */
  mode: 0 | 1;
  /** 随机组抽菜数 N：0 = 整池（组内去重菜谱数）；N > 池大小时有放回补足到 N 条。 */
  batchSize: number;
  /** 组内菜谱 guid 列表（建议 ⊆ 本关 recipes；失效条目烘焙/运行时跳过）。 */
  recipeGuids: string[];
}

export interface LevelOrderSequence {
  enabled: boolean;
  /** loop = 循环；pingpong = 钟摆倒序（A B C D C B A…）；stop = 播完停止出单。 */
  endBehavior: "loop" | "pingpong" | "stop";
  groups: OrderSequenceGroup[];
}

export interface OrderSequenceResult {
  exists: boolean;
  json: string;
}

// ---------- Optional / Matchlist 手动管理（菜谱管理两个 tab） ----------

export interface LevelOptionalItem {
  guid: string;
  id: string;
  group?: string;
  kind?: string;
}

export interface LevelMatchlistRef {
  key: string;
  guid: string;
  bundleName?: string;
}

/** 服务端 DLC 匹配表推断结果（GET /api/level/matchlists/suggest）。 */
export interface MatchlistSuggestion {
  /** 按资产引用推断出的全部 DLC key。 */
  required: string[];
  /** LevelInfo 当前已有的 key。 */
  current: string[];
  /** 还缺、且包装与 bundle 都可用（保存菜谱时会自动补入）。 */
  missing: string[];
  /** 无法补入的（无包装资产 / bundle 未构建），含原因文本。 */
  skipped: string[];
}

export interface OptionalPresetItem {
  guid: string;
  id: string;
  group?: string;
  kind?: string;
  nameZh?: string;
}

export interface OptionalPresets {
  items: OptionalPresetItem[];
  pizzaFillGuids: string[];
  pizzaMushroomGuids: string[];
  hotdogFillGuidsDlc08: string[];
  hotdogFillGuidsDlc11: string[];
  /** Web 意面家族（commonW5/pasta）煎寿司鱼/虾中间产物——注册后可单独装盘上菜。 */
  pastaToppingGuids: string[];
}

// ---------- Level admin (sets / levels / audio) ----------

export interface MusicEntry {
  guid: string;
  id: string;
  assetPath: string;
  bundleName: string;
  nameZh: string;
}

export interface MusicCatalog {
  music: MusicEntry[];
}

export interface AudioDirectoryEntry {
  guid: string;
  id: string;
  assetPath: string;
  bundleName: string;
  nameZh: string;
}

export interface AudioDirectoryCatalog extends AudioKnowledge {
  audioDirectories: AudioDirectoryEntry[];
}


export interface AmbienceCatalog {
  ambiences: string[];
  ambienceLabels: AmbienceLabel[];
}

export interface DeathEffectEntry {
  guid: string;
  id: string;
  assetPath: string;
  nameZh: string;
}

export interface DeathEffectCatalog {
  deathEffects: DeathEffectEntry[];
}

// ---------- Audio export manifest ----------

export interface AudioExportManifest {
  generatedAt: string;
  bgm: AudioExportBgm[];
  sfx: AudioExportSfxDir[];
  ambiences: AudioExportAmbience[];
}

export interface AudioExportBgm {
  guid: string;
  id: string;
  nameZh: string;
  filename: string;
}

export interface AudioExportSfxDir {
  id: string;
  nameZh: string;
  clips: AudioExportSfxClip[];
}

export interface AudioExportSfxClip {
  tag: string;
  type: "oneshot" | "looping" | "looping_start" | "looping_end";
  filename: string;
}

export interface AudioExportAmbience {
  tag: string;
  found: boolean;
  filename?: string;
  dirId?: string;
}

export interface LevelSetInfo {
  setName: string;
  assetPath: string;
  dataDir: string;
  levelSetName: string;
  levelSetNameZH: string;
  author: string;
  version: string;
  uid: string;
  levelCount: number;
}

export interface LevelSetList {
  sets: LevelSetInfo[];
}

export interface SetExportStage {
  phase: string;
  state: "waiting" | "running" | "done" | "error" | "skipped";
  elapsedMs: number;
  completed: number;
  total: number;
  message: string;
}

/** 关卡集导出任务状态（GET /api/set/export/status，构建期间由桥接监听线程直答）。 */
export interface SetExportStatus {
  exportId?: string;
  status: "idle" | "running" | "done" | "error";
  mode?: "levels" | "all" | "deps";
  stages?: SetExportStage[];
  /** 导出标识：单集 = 集名；多集合并导出 = 各集名 "+" 连接（如 "setA+setB"）。 */
  setName: string;
  /** queued | starting（delayCall 已执行）| compile | preflight（空可选包预检）| orphan-clean | dual-stub-clean | prepare | clean | build | package | zip | restore | done */
  phase: string;
  message: string;
  error: string;
  zipFileName: string;
  fileCount: number;
}

/** 依赖包清单条目（GET /api/set/export/deps-manifest）。 */
export interface DepsManifestEntry {
  /** zip 内路径（OC2DIYLevelRuntimeWLoader/ 前缀）。 */
  zipPath: string;
  /** 展示名（zip 路径末段）。 */
  label: string;
  /** ok = 将打包 | missing = 源文件缺失 | stale = 运行时过期（需先编译） */
  state: "ok" | "missing" | "stale" | string;
  /** 源文件字节数（缺失/导出时生成 = 0）。 */
  sizeBytes: number;
  note: string;
}

/** 依赖包清单（GET /api/set/export/deps-manifest，deps 导出弹窗展示用）。 */
export interface DepsExportManifest {
  ok: boolean;
  /** 统一运行时 DLL 状态：fresh | stale | missing（非 fresh 时弹窗硬门控）。 */
  runtimeState: "fresh" | "stale" | "missing" | string;
  /** 统一运行时 SSOT 版本（requires.txt 门控用；与打包版本无关）。 */
  runtimeVersion: string;
  /** web/public/Loader.dll 的 PluginVersion。 */
  loaderVersion: string;
  /** Loader.PluginVersion 与 runtimeVersion 一致。 */
  versionsAligned: boolean;
  /** 上次依赖包导出使用的打包版本（空 = 无记录，前端回落 runtimeVersion）。 */
  lastDepsVersion: string;
  entries: DepsManifestEntry[];
}

/** CustomStub 状态（GET /api/set/stub/status?set=）。 */
export interface SetStubStatus {
  ok: boolean;
  /** stub 目录 + Stub_<set>.asmdef 已就位（首次「拷贝到关卡集」完成） */
  configured: boolean;
  /** 副本与母本内容漂移（需「同步更新」） */
  drifted: boolean;
  /** noStub | missing（未编译） | stale（源码比 DLL 新） | fresh（就绪） */
  dllState: "noStub" | "missing" | "stale" | "fresh";
  asmName: string;
  error?: string;
}

export interface LevelSummary {
  assetPath: string;
  dataDir: string;
  levelName: string;
  levelNameZH: string;
  gameMode?: "Campaign" | "Dynamic" | "Horde";
  sceneName: string;
  sceneAssetPath: string;
  hasScreenshot: boolean;
  /** Asset path of the screenshot texture ("" when none), serve via api.imageFloorUrl. */
  screenshotPath?: string;
  hasScene: boolean;
  /** 分组名（展示覆盖层，data/<level>/group~/group.json；"" = 未分组）。 */
  group?: string;
}

export interface LevelList {
  levels: LevelSummary[];
}

/** 每关依赖统计：来源库 + 去重资产数（common01…commonW4 / custom / other）。 */
export interface LevelLibUsage {
  library: string;
  distinctAssets: number;
}

/** 单关依赖统计（场景 guid 引用 + LevelInfoSO 菜谱/食材引用，按来源库去重计数）。 */
export interface LevelResourceUsage {
  assetPath: string;
  sceneName: string;
  levelName: string;
  levelNameZH: string;
  libs: LevelLibUsage[];
}

/** 整集依赖汇总：各库整集去重资产数（并集）与使用关卡数。 */
export interface SetLibSummary {
  library: string;
  distinctAssets: number;
  levelCount: number;
}

export interface SetResourceStats {
  levels: LevelResourceUsage[];
  summary: SetLibSummary[];
}

export interface PerPlayerConfig {
  exists: boolean;
  orderLifeTime: number;
  timeBetweenOrders: number;
  plateReturnTime: number;
  survivalTimeMultiplier: number;
  roundTime: number;
  oneStarScore: number;
  twoStarScore: number;
  threeStarScore: number;
  fourStarScore: number;
  targetRepairCostMax?: number;
  /** Campaign native sequence: omitted/null POST preserves, [] clears; duplicates/order retained.
   * GET returns "" for a missing GUID slot and diagnostics instead of filtering it out. */
  scriptedRecipes?: string[] | null;
  /** Read-only, entry positions are 1-based. */
  scriptedRecipeErrors?: string[];
}

export type LevelGameMode = "Campaign" | "Dynamic" | "Horde";

export interface LevelModeRecipePhase {
  id: string;
  durationSeconds: number;
  recipeGuids: string[];
}

export interface HordeWave {
  id: string;
  intervalSeconds: number;
  recipeGuids: string[];
  enemyGuids: string[];
  spawnTimes: number[];
  /** Missing/null/0 inherits periodic rules; -1 disables; positive overrides each bound door. */
  superEnemyCount?: number | null;
  /** Nonempty queues replace random events/periodic rules; null/[]/missing means random mode. */
  doorQueues?: HordeDoorQueue[] | null;
  /** Explicit queues only. Start the schedule after the wave title; preserve actual opening gaps. */
  spawnAfterIntro?: boolean;
}

export interface HordeSmartWaveOverride {
  waveId: string;
  difficultyOffset: number;
  overrideTiming: boolean;
  firstSpawnDelaySeconds: number;
  staggerMinSeconds: number;
  staggerMaxSeconds: number;
  authoringHash: string;
  sourceHash: string;
}

export interface HordeSmartPlayer {
  difficulty: number;
  waves: HordeSmartWaveOverride[];
}

/** Authoring settings only; applied with waves, persisted by the existing mode save. */
export interface HordeSmartConfig {
  version: number;
  waveCount: 3 | 6 | 9;
  firstSpawnDelaySeconds: number;
  staggerMinSeconds: number;
  staggerMaxSeconds: number;
  players: HordeSmartPlayer[];
}

export type HordeSmartScope = "all" | "player" | "wave";
export interface HordeSmartPreviewRequest {
  config: LevelModeConfig;
  settings: HordeSmartConfig;
  scope: HordeSmartScope | "inspect";
  playerIndex: number;
  waveId?: string;
  recipeGuids?: string[];
  expectedSourceHash?: string;
}

export interface HordeSmartWaveStats {
  playerIndex: number;
  waveId: string;
  waveNumber: number;
  difficulty: number;
  normalCount: number;
  level2Count: number;
  superCount: number;
  totalCount: number;
  totalDeliveries: number;
  doorCount: number;
  firstSpawnSeconds: number;
  lastSpawnSeconds: number;
  intervalSeconds: number;
  minSpawnIntervalSeconds: number;
  estimatedSeconds: number;
  authoringHash: string;
  sourceHash: string;
  manualAdjusted: boolean;
  sourceChanged: boolean;
}

export interface HordeSmartPreviewResponse {
  config: LevelModeConfig;
  stats: HordeSmartWaveStats[];
  warnings: string[];
  sourceHash: string;
  generatorVersion: number;
}

export interface HordeDoorQueue {
  doorPath: string;
  normalCount: number;
  level2Count: number;
  superCount: number;
  intervalSeconds: number;
  startTimeSeconds: number;
}

export interface HordeSuperConfig {
  targetHealth: number;
  repairCost: number;
  recipeCount: number;
  scale: number;
  targetDamage: number;
  kitchenDamage: number;
}

export interface HordeSuperDoorRule {
  doorPath: string;
  firstWave: number;
  everyNWaves: number;
  count: number;
  intervalSeconds: number;
}

export interface HordePlayerConfig {
  targetRepairCostMax: number;
  waves: HordeWave[];
  /** Missing/null/[] means no bindings. Preserved even while hordeSuper is disabled. */
  superDoorRules?: HordeSuperDoorRule[] | null;
}

export interface LevelModeConfig {
  assetPath: string;
  gameMode: LevelGameMode;
  targetHealth: number;
  targetRepairSpeed: number;
  targetRepairThreshold: number;
  kitchenHealth: number;
  minOrderCount: number;
  maxOrderCount: number;
  phases: LevelModeRecipePhase[];
  hordeConfigs: HordePlayerConfig[];
  /** Missing/null opts legacy levels out; enabling requires an explicit object. */
  hordeSuper?: HordeSuperConfig | null;
  /** Missing/null means this level has not applied a smart plan. */
  hordeSmartConfig?: HordeSmartConfig | null;
  /** Read-only common04 enemy catalog; spawn events live in each wave. */
  enemies: IngredientEntry[];
}

export interface AudioConfig {
  inLevelMusicGuid: string;
  inLevelMusicId: string;
  /** 自定义 BGM 文件名（data/bgm/ 下，含扩展名）；"" = 未使用直引。 */
  customMusicFile?: string;
  /** 自定义 BGM 显示名（去扩展名）。 */
  customMusicName?: string;
  /** 自定义 BGM 时长（秒）。 */
  customMusicSec?: number;
  ambiences: string[];
  audioDirectoryGuids: string[];
  audioDirectoryIds: string[];
  onDeathEffectGuid: string;
  onDeathEffectId: string;
}

/** 关卡集 data/bgm/ 下的自定义 BGM 条目。 */
export interface CustomMusicEntry {
  fileName: string;
  name: string;
  sizeBytes: number;
  lengthSec: number;
  /** 是否已被关卡集内至少一关引用。 */
  used: boolean;
}

export interface CustomMusicUploadResult {
  fileName: string;
  assetPath: string;
  guid: string;
  sizeBytes: number;
  lengthSec: number;
}

export interface LevelDetail {
  levelInfoAssetPath: string;
  levelName: string;
  levelNameZH: string;
  gameMode: LevelGameMode;
  targetHealth: number;
  targetRepairSpeed: number;
  targetRepairThreshold: number;
  kitchenHealth: number;
  dynamicRecipeListGuids: string[];
  dynamicRoundTimes: number[];
  sceneName: string;
  sceneAssetPath: string;
  hasScreenshot: boolean;
  /** Asset path of the screenshot texture ("" when none), serve via api.imageFloorUrl. */
  screenshotPath?: string;
  /** 汇总页导出背景图（Assets/LevelSets/<set>/data/<level>/summary_bg~/bg.*，
   *  Unity 忽略的目录 → 不进 AssetBundle）；"" = 未设置。走 api.imageFloorUrl 读取。 */
  summaryBgPath?: string;
  /** 背景图暗色遮罩浓度（0-0.9）。 */
  summaryBgDim?: number;
  debugRecipeCount: number;
  disableDynamicParenting: boolean;
  enableRespawnBounds: boolean;
  minOrderCount: number;
  maxOrderCount: number;
  /** 主网格（CampaignGameEnvironment/GridManager）半宽格数；0 = 不调整（保持场景当前值）。Y 默认 1。 */
  gridHalfSizeX: number;
  gridHalfSizeY: number;
  gridHalfSizeZ: number;
  dependencies: string[];
  configs: PerPlayerConfig[];
  audio: AudioConfig;
}

// ---------- 关卡 data 目录数据文件（菜谱分工 / readme 说明，`~` 目录不进包） ----------

export type AssignmentMode = "2p" | "3p" | "4p";

export interface AssignmentPlayer {
  /** 分配给该玩家的菜谱 guid 列表（可与其他玩家重复 = 可多派）。 */
  recipes: string[];
}

/** 分工配置（data/&lt;level&gt;/assignment~/assignment.json，前端唯一读写方）。
 *  modes 中未出现的模式 = 未配置；players 数组长度 = 模式人数（2p→2、3p→3、4p→4）。 */
export interface LevelAssignmentData {
  schemaVersion: number;
  modes: Partial<Record<AssignmentMode, { players: AssignmentPlayer[] }>>;
}

export interface AssignmentResult {
  exists: boolean;
  json: string;
}

export interface LevelReadmeResult {
  exists: boolean;
  html: string;
}

// ---------- Custom Recipe Management ----------

export interface CustomRecipeCategory {
  id: string;
  zh: string;
  en: string;
}

/** 二级分类（分类目录下的子目录）：归属以目录为准，本表只给显示名与排序。 */
export interface CustomRecipeSubcategory {
  id: string;
  /** 一级分类 id（如 "burger"）。 */
  parent: string;
  zh: string;
  en: string;
  order: number;
}

export interface CustomRecipeConfig {
  uidPrefix: number;
  nextSequence: number;
  categories: CustomRecipeCategory[];
  subcategories?: CustomRecipeSubcategory[];
}

export interface CustomRecipeSummary {
  guid: string;
  id: string;
  assetPath: string;
  recipeName: string;
  nameZh: string;
  nameEn: string;
  uID: number;
  score: number;
  category: string;
  /** 二级分类 = 分类目录下的子目录名（""=直接放在分类目录下）。 */
  subcategory?: string;
  type: string;
  /** 组装定义子类标记："burger" / "pizza" / ""（普通菜谱）。 */
  optionalKind?: string;
  /** 成品汉堡（Composite + 组成含面包），在汉堡工作台编辑。 */
  isFinishedBurger?: boolean;
  /** Direct composition ids (ingredient ids and/or sub-recipe ids). */
  compositionIds: string[];
  /** Leaf ingredients, recursively expanded through sub-recipes. */
  ingredients: string[];
  /** Composition-aware cooking groups for the recipe-card UI. */
  cookingGroups?: RecipeCookingGroup[];
  /** True when score <= 0 (半成品), used for badges and the sub-recipe picker. */
  intermediate: boolean;
  /** "core" / "custom" / "dlc02" / "dlc05" / "levelset". */
  group?: string;
  cookingStepId: string;
  cookingStepIconId?: string;
  platingStepId: string;
  mixingIconId?: string;
  hasIcon: boolean;
  /** 图标状态：own（专属）/ generic（一图多用的占位图，需降级）/ none。 */
  iconState?: "own" | "generic" | "none";
  hasModel: boolean;
  /** modelSO（游戏 bundle 模型指针）非空：有模型但网页无法预览。 */
  hasModelSO?: boolean;
  /** 有可供网页 3D 预览的本地网格。 */
  previewable?: boolean;
  /** 模型在游戏中的缩放/旋转/位置。 */
  modelScale: number;
  modelRotationY: number;
  modelRotationX: number;
  modelRotationZ: number;
  modelPositionX: number;
  modelPositionY: number;
  modelPositionZ: number;
  /** 模型原点偏移（模型节点 localPosition，Unity 单位）：旋转/缩放绕偏移后的原点。 */
  modelPivotX?: number;
  modelPivotY?: number;
  modelPivotZ?: number;
  /** Unity 导入后的模型包围盒（含配置变换；minY 为底面高度），
   *  用于按 Unity 实际尺寸校准自动适配（three.js 预览尺寸可能与 Unity 不一致）。 */
  boundsMinY?: number;
  boundsSizeX?: number;
  boundsSizeY?: number;
  boundsSizeZ?: number;

  // ---- Sandwich 回显（optionalKind == "sandwich"）----
  toastId?: string;
  fillingIds?: string[];
  sauceIds?: string[];
  sandwichCapacity?: number;
  ingredientModelIds?: string[];
  ingredientModelSoIds?: string[];
  sauceInPlateModelIds?: string[];
  sauceOnToastModelIds?: string[];
  wrongSauceInPlateId?: string;
  wrongSauceOnToastId?: string;
}

/** One ingredient group of a recipe card: ingredients cooked together in the
 *  same step (step = "" means a raw group with no utensil). */
export interface RecipeCookingGroup {
  step: string;
  utensils: string[];
  ingredients: string[];
}

export interface CustomRecipeEdit {
  setName?: string;
  assetPath?: string;
  recipeName: string;
  nameZh: string;
  nameEn: string;
  category: string;
  score: number;
  type: string;
  compositionIds: string[];
  cookingStepId: string;
  cookingStepIconId: string;
  platingStepId: string;
  mixingIconId: string;
  modelPrefabId: string;
  cookingProgress: number;
  mixingProgress: number;
  modelScale: number;
  modelRotationY: number;
  modelRotationX: number;
  modelRotationZ: number;
  modelPositionX: number;
  modelPositionY: number;
  modelPositionZ: number;
  modelPivotX: number;
  modelPivotY: number;
  modelPivotZ: number;
  /** "" = 普通菜谱；"sandwich" = CustomRecipeOptionalSandwichSO。 */
  optionalKind?: string;
  toastGuid?: string;
  fillingGuids?: string[];
  sauceGuids?: string[];
  ingredientContainerCapacity?: number;
  ingredientModelSoGuids?: string[];
  ingredientModelGuids?: string[];
  sauceInPlateModelGuids?: string[];
  sauceOnToastModelGuids?: string[];
  wrongSauceInPlateGuid?: string;
  wrongSauceOnToastGuid?: string;
}

export interface CustomRecipeReferenceEntry {
  guid: string;
  id: string;
  /** Source recipe id owning this model ("" for standalone entries). */
  recipeId?: string;
  nameZh: string;
  nameEn: string;
  assetPath: string;
}

export interface CustomRecipeReferences {
  cookingSteps: CustomRecipeReferenceEntry[];
  platingSteps: CustomRecipeReferenceEntry[];
  /** 装盘容器（盘子/杯子等）。 */
  platingContainers: CustomRecipeReferenceEntry[];
  icons: CustomRecipeReferenceEntry[];
  reusableModels: CustomRecipeReferenceEntry[];
  ingredients: string[];
}

// ---------- Counter Appearance ----------

export interface CounterAppearanceOption {
  guid: string;
  id: string;
  assetPath: string;
  nameZh: string;
  nameEn: string;
  theme: string;
  themeName: string;
  /** 外观 prefab 所在游戏 bundle；写回 Unity 时会自动并入 LevelInfoSO.dependencies */
  bundleName?: string;
  /** 材质球均色（Unity 提取工具生成，如 "#a86b3f"）；画布「桌台皮肤」开关着色用 */
  color?: string;
  /** 缩略图文件名（不含扩展；位于 exports/counter-skins/icons，经 /api/counter-skins/icon/ 读取） */
  icon?: string;
}

export interface CounterAppearanceCatalog {
  generatedAt: string;
  schemaVersion?: number;
  typeNames: Record<string, string>;
  themeNames: Record<string, string>;
  byType: Record<string, CounterAppearanceOption[]>;
}

/** 桌台皮肤 3D 资产（Unity 菜单导出 → exports/counter-skins/ → /api/counter-skins/3d/ 只读路由）。 */
export interface Counter3dMat {
  tex: string;
}

export interface Counter3dEntry {
  /** 俯视渲染图（透明背景，宽高比 ≈ 模型 X:Z） */
  top: string;
  obj: string;
  mtl: string;
  mats: Counter3dMat[];
  /** 模型包围盒尺寸（米）与底面高度（3D 预览 unitySize 用） */
  size: { x: number; y: number; z: number };
  minY: number;
}

export interface Counter3dManifest {
  generatedAt: string;
  items: Record<string, Counter3dEntry>;
  failures?: Record<string, string>;
}

export interface SwitchMaterialOption {
  guid: string;
  id: string;
  assetPath: string;
  /** 引用的真实材质资产路径（.mat）；旧目录可能缺省。 */
  materialAssetPath?: string;
  nameZh: string;
  nameEn: string;
}

export interface SwitchMaterialCatalog {
  generatedAt: string;
  schemaVersion?: number;
  materials: SwitchMaterialOption[];
}

// ---------- Icon status ----------

export interface IconStatusItem {
  id: string;
  nameZh: string;
  nameEn: string;
  hasIcon: boolean;
  group: string;
  type: string;
}

export interface IconStatusList {
  missingRecipes: IconStatusItem[];
  missingIngredients: IconStatusItem[];
  totalRecipes: number;
  totalIngredients: number;
  recipesWithIcon: number;
  ingredientsWithIcon: number;
}

// ---------- Write-back History (关卡管理「工具与历史」) ----------

export interface WriteBackHistoryItem {
  record: string;
  beginTime: string;
  finalizeTime: string;
  endpoints: string[];
  semanticAvailable: boolean;
  itemsBefore: number;
  itemsAfter: number;
  floorsBefore: number;
  floorsAfter: number;
  itemsAdded: number;
  itemsRemoved: number;
  itemsMoved: number;
  itemsChanged: number;
  floorsAdded: number;
  floorsRemoved: number;
  floorsChanged: number;
  cameraChanged: boolean;
  infoMissing: boolean;
  sceneBytesBefore: number;
  sceneBytesAfter: number;
  infoBytesBefore: number;
  infoBytesAfter: number;
}

export interface WriteBackHistoryList {
  items: WriteBackHistoryItem[];
}

export interface WriteBackDiffEntry {
  id: string;
  name: string;
  /** 变更分类（config | prefab | hierarchy；reid 条目为 ["reid"]）。 */
  kinds?: string[];
  /** 变更明细（前 3 条「字段: 旧 → 新」）。 */
  detail?: string;
}

export interface WriteBackItemMove {
  id: string;
  name: string;
  /** moved | rotated | scaled。 */
  kind?: string;
  fromPosition: string;
  toPosition: string;
}

export interface WriteBackInfoDiff {
  missing: boolean;
  recipesAdded: string[];
  recipesRemoved: string[];
  ingredientsAdded: string[];
  ingredientsRemoved: string[];
  dependenciesAdded: string[];
  dependenciesRemoved: string[];
  audioAdded: string[];
  audioRemoved: string[];
  ambiencesAdded: string[];
  ambiencesRemoved: string[];
  optionalItemsAdded: string[];
  optionalItemsRemoved: string[];
  matchlistsAdded: string[];
  matchlistsRemoved: string[];
  configsBefore: string[];
  configsAfter: string[];
  screenshotBefore: string;
  screenshotAfter: string;
  deathEffectBefore: string;
  deathEffectAfter: string;
  levelNameBefore: string;
  levelNameAfter: string;
  minMaxOrdersBefore: string;
  minMaxOrdersAfter: string;
}

export interface WriteBackDiff {
  recordedAt: string;
  scenePath: string;
  semanticAvailable: boolean;
  itemsAdded: WriteBackDiffEntry[];
  itemsRemoved: WriteBackDiffEntry[];
  itemsMoved: WriteBackItemMove[];
  itemsChanged: WriteBackDiffEntry[];
  /** 重编号：仅 id 变（恢复→写回后全量换 id），内容未变，不计入变动。 */
  itemsReid?: WriteBackDiffEntry[];
  itemsUnchanged: number;
  floorsAdded: WriteBackDiffEntry[];
  floorsRemoved: WriteBackDiffEntry[];
  floorsChanged: WriteBackDiffEntry[];
  floorsUnchanged: number;
  cameraChanged: boolean;
  cameraDetail?: string;
  lightsAdded: WriteBackDiffEntry[];
  lightsRemoved: WriteBackDiffEntry[];
  lightsChanged: WriteBackDiffEntry[];
  lightsUnchanged: number;
  info: WriteBackInfoDiff | null;
  sceneBytesBefore: number;
  sceneBytesAfter: number;
  infoBytesBefore: number;
  infoBytesAfter: number;
}

export interface WriteBackMeta {
  beginTime: string;
  finalizeTime: string;
  sceneAssetPath: string;
  infoAssetPath: string;
  endpoints: string[];
  itemsBefore: number;
  itemsAfter: number;
  floorsBefore: number;
  floorsAfter: number;
  semanticAvailable: boolean;
}

export interface WriteBackHistoryDetail {
  record: string;
  meta: WriteBackMeta | null;
  diff: WriteBackDiff | null;
  /** 完整布局文档是否存在（旧记录只有轻量语义快照，不可恢复到画布）。 */
  canRestoreBefore: boolean;
  canRestoreAfter: boolean;
}

// ---------- Burger大全 组装工作台（commonW2 共享汉堡库） ----------

export interface BurgerLayer {
  guid: string;
  id: string;
  nameZh: string;
  /** "custom"（自定义中间产物）/ "official-recipe" / "ingredient" */
  kind: string;
  /** 堆叠模型 PseudoPrefabSO 文件名（"" = 未绑定，运行时回退官方 lookup）。 */
  modelId: string;
  modelAssetPath: string;
  hasDirectModel: boolean;
}

export interface BurgerDefinition {
  assetPath: string;
  guid: string;
  id: string;
  nameZh: string;
  bunId: string;
  /** ingredientContainerCapacity：单个汉堡最多夹心层数。 */
  capacity: number;
  /** optionalSOs（含重复，重复 = 同种允许叠多层）。 */
  layers: BurgerLayer[];
  /** true = 关卡集本地副本，false = commonW2 共享定义。 */
  isLocal: boolean;
}

export interface BurgerCandidate {
  guid: string;
  id: string;
  nameZh: string;
  nameEn: string;
  /** "bun" / "custom" / "official-recipe" / "ingredient" */
  kind: string;
  assetPath: string;
  /** 堆叠模型状态：bound（commonW2 已绑定）/ own（菜谱自带模型）/ none（无模型，该层不可见）。 */
  modelState?: "bound" | "own" | "none";
  /** 图标状态：own（专属图标）/ generic（共享占位图，需降级）/ none。 */
  iconState?: "own" | "generic" | "none";
  /** 叶食材 id（递归展开）：iconState !== "own" 时按序回退取食材图标。 */
  iconFallbackIds?: string[];
  /** 所属 DLC 匹配表 key（dlc05 等；"" = 本传）。保存菜谱时后端会自动补入。 */
  matchlistKey?: string;
  bundleName?: string;
  /** false = bundle 不在 StreamingAssets，选用会导致运行时崩溃（后端硬拒）。 */
  bundleAvailable?: boolean;
  /** 在 commonW2 汉堡大全既有夹心白名单内（推荐项，列表置顶）。 */
  recommended?: boolean;
  score?: number;
  /** 有本地模型文件，可在网页 3D 预览。 */
  previewable?: boolean;
}

export interface BurgerDefinitionList {
  definitions: BurgerDefinition[];
  candidates: BurgerCandidate[];
  /** 汉堡面包（各 DLC ChoppedBun 等）。 */
  buns: BurgerCandidate[];
  models: BurgerModel[];
  products: BurgerProduct[];
}

// ---------- 一键统一面包皮（自定义菜谱页 🍞） ----------

/** 一处面包层引用（一道菜谱可能有多条）。 */
export interface BunUsage {
  assetPath: string;
  guid: string;
  /** 菜谱资产文件名。 */
  id: string;
  nameZh: string;
  /** 成品汉堡（Composite + 组成含面包）。 */
  isFinishedBurger: boolean;
  /** 组装定义子类（CustomRecipeOptionalBurgerSO）。 */
  isAssembly: boolean;
  /** 当前面包皮 id（ChoppedBunSO / DLC02_ChoppedBun / DLC08_ChoppedBun）。 */
  bunId: string;
  bunGuid: string;
  /** compositionSOs 下标；-1 = 组装定义的 bunSO 字段。 */
  layerIndex: number;
}

export interface BunUsageReport {
  /** 可选目标面包皮（复用汉堡工作台候选池，带 bundleName / bundleAvailable）。 */
  buns: BurgerCandidate[];
  /** 本关卡集 custom_recipes 内的面包层（可替换）。 */
  usages: BunUsage[];
  /** commonW2 共享库内的面包层（只读展示，后端硬拒替换）。 */
  sharedUsages: BunUsage[];
}

export interface BunReplaceResult {
  /** 实际改动的菜谱数。 */
  changed: number;
  /** 实际改动的面包层数（一道菜谱可能有多层）。 */
  layers: number;
  recipes: string[];
  /** 被跳过的条目（含原因），路径闸门拦下的也在这里。 */
  skipped: string[];
  warnings: string[];
}

// ---------- 资产瘦身（自定义菜谱页 📦） ----------

/** 一张贴图的当前导入状态（瘦身扫描）。 */
export interface AssetTextureUsage {
  path: string;
  isIcon: boolean;
  /** importer 当前 maxTextureSize（未显式设置 = Unity 默认 2048）。 */
  maxTextureSize: number;
  /** 导入后实际宽高（0 = 加载失败）。 */
  width: number;
  height: number;
}

/** 一个模型（FBX/OBJ）的当前导入状态。 */
export interface AssetModelUsage {
  path: string;
  vertices: number;
  /** 三角形合计；-1 = 读写已关无法读取。 */
  triangles: number;
  subMeshes: number;
  isReadable: boolean;
  /** Off / Low / Medium / High。 */
  meshCompression: string;
}

export interface AssetOptimizeUsage {
  setName: string;
  recipesDir: string;
  dirExists: boolean;
  textures: AssetTextureUsage[];
  models: AssetModelUsage[];
}

export interface AssetOptimizeResult {
  texturesChanged: number;
  modelsChanged: number;
  /** 逐资产 变更前→后 摘要。 */
  details: string[];
  /** 被跳过的条目（含原因）。 */
  skipped: string[];
}

export interface BurgerCreateRequest {
  /** 目标关卡集（产出归属：该关卡集的普通自定义菜谱）。 */
  setName: string;
  /** 关卡集内分类 id（空 = burger_local）。 */
  category?: string;
  /** 参考的共享组装定义（首次使用时复制为本集本地副本）。 */
  definitionAssetPath: string;
  recipeName: string;
  nameZh: string;
  nameEn: string;
  score: number;
  layerIds: string[];
  iconBase64?: string;
  /** 非空 = 更新已有成品汉堡。 */
  updateAssetPath?: string;
}

export interface BurgerCreateResult {
  ok: boolean;
  error?: string;
  assetPath?: string;
  guid?: string;
  uID?: number;
  addedToDefinition?: string[];
  updated?: boolean;
  iconError?: string;
  /** 非阻断告警（无堆叠模型 / 需要 DLC 匹配表等）。 */
  warnings?: string[];
}

export interface BurgerDefinitionUpdate {
  assetPath: string;
  capacity?: number;
  addLayerIds?: string[];
  removeLayerGuids?: string[];
  modelBindings?: { layerGuid: string; modelId: string; modelKind?: "pseudo" | "local" }[];
}

export interface BurgerModel {
  id: string;
  /** 包装 SO 路径；"" = 池条目尚未生成包装（选用时后端按需生成）。 */
  assetPath: string;
  prefabName: string;
  bundleName: string;
  /** "local" = commonW2/models 已有包装；"pool" = dump_bundle 提取的原版模型池。 */
  source?: "local" | "pool";
  /** bundle 内实路径（池条目才有），大小写敏感。 */
  bundleAssetPath?: string;
  dlc?: string;
  /** 名字含 plated/prep/recipe —— 通常最适合当堆叠层。 */
  stackable?: boolean;
}

export interface BurgerProduct {
  guid: string;
  id: string;
  assetPath?: string;
  recipeName: string;
  nameZh: string;
  /** names.json 里的英文名（缺失时回退 recipeName）。 */
  nameEn?: string;
  score: number;
  /** compositionSOs 的资产 id 列表（含面包底）。 */
  compositionIds: string[];
}

// ---------- Custom Content Management ----------

export interface CustomContentTemplate {
  id: string;
  kind: string;
  labelZh: string;
  labelEn: string;
  assetPath: string;
  nodePath?: string;
}

export interface CustomContentLookupRow {
  readOnly?: boolean;
  recipeGuid: string;
  modelGuid?: string;
  modelSoGuid?: string;
  amountAllowed: number;
  restrictedRecipeGuids?: string[];
}

export interface CustomContentLookupSlot {
  rows: CustomContentLookupRow[];
}

export interface CustomContentItem {
  id: string;
  kind: string;
  nameZh: string;
  nameEn: string;
  templateId: string;
  assetPath: string;
  guid: string;
  nodePath?: string;
  iconUrl?: string;
  updatedAt?: string;
  bundleName?: string;
  warnings?: string[];
  orderUid?: number;
  capacity?: number;
  splitNum?: number;
  allowedIngredientGuids?: string[];
  stationTypes?: string[];
  modelGuids?: string[];
  modelSoGuids?: string[];
  platingStepId?: string;
  restrictionsGuid?: string;
  cosmeticsPrefabGuid?: string;
  nextPrefabGuid?: string;
  progressUiGuid?: string;
  fireEffectGuid?: string;
  chopPfxGuid?: string;
  tutorialIconGuid?: string;
  ingredientContentUiGuid?: string;
  sludgeGuid?: string;
  spawnEffectGuid?: string;
  washingPartPath?: string;
  dryingPartPath?: string;
  cleanPlateStackGuid?: string;
  traySlotGuid?: string;
  traySlots?: CustomContentLookupSlot[];
  lookupRows?: CustomContentLookupRow[];
  lookupGuid?: string;
  cosmeticsLookupGuid?: string;
  inputRecipeGuid?: string;
  outputPrefabGuid?: string;
  splitAudioTag?: string;
  hasModel?: boolean;
  modelScale?: number;
  modelPositionX?: number;
  modelPositionY?: number;
  modelPositionZ?: number;
  modelRotationX?: number;
  modelRotationY?: number;
  modelRotationZ?: number;
  modelPivotX?: number;
  modelPivotY?: number;
  modelPivotZ?: number;
}

export interface CustomContentMeta {
  stationTypes: { name: string; labelZh: string; labelEn: string }[];
}

export interface CustomContentEdit {
  setName?: string;
  kind: string;
  id?: string;
  assetPath?: string;
  nameZh: string;
  nameEn: string;
  templateId?: string;
  orderUid?: number;
  platingStepId?: string;
  restrictionsGuid?: string;
  cosmeticsPrefabGuid?: string;
  nextPrefabGuid?: string;
  capacity?: number;
  allowedIngredientGuids?: string[];
  stationTypes?: string[];
  modelGuids?: string[];
  modelSoGuids?: string[];
  washingPartPath?: string;
  dryingPartPath?: string;
  cleanPlateStackGuid?: string;
  traySlotGuid?: string;
  traySlots?: CustomContentLookupSlot[];
  lookupRows?: CustomContentLookupRow[];
  progressUiGuid?: string;
  fireEffectGuid?: string;
  chopPfxGuid?: string;
  tutorialIconGuid?: string;
  sludgeGuid?: string;
  spawnEffectGuid?: string;
  ingredientContentUiGuid?: string;
  inputRecipeGuid?: string;
  /** 分料机输出 PseudoPrefabSO guid（wire 名称沿用 outputPrefabGuid；2026-11 上游字段改名）。 */
  outputPrefabGuid?: string;
  splitNum?: number;
  splitAudioTag?: string;
  /** 引用字段显式清除名单（仅 update 生效），如 ["fireEffectGuid", "platingStepId"] */
  clearFields?: string[];
  iconBase64?: string;
  modelFiles?: { fileName: string; base64: string }[];
  modelScale?: number;
  modelPositionX?: number;
  modelPositionY?: number;
  modelPositionZ?: number;
  modelRotationX?: number;
  modelRotationY?: number;
  modelRotationZ?: number;
  modelPivotX?: number;
  modelPivotY?: number;
  modelPivotZ?: number;
}

export interface CustomContentCatalogItem {
  id: string;
  guid: string;
  assetPath: string;
  category: string;
  nameZh: string;
  nameEn: string;
  defaultParent: string;
  footprint: { cellsX: number; cellsZ: number };
  needsStub?: boolean;
  customKind?: string;
  customStubKind?: string;
}

export interface CustomContentModelSource {
  dirAssetPath: string;
  modelFile: string;
  files: string[];
}

export interface CustomContentRef {
  id: string;
  nameZh: string;
  nameEn?: string;
  guid: string;
  assetPath: string;
  kind?: string;
}

export interface CustomContentOptions {
  setName: string;
  prefabs: CustomContentRef[];
  soRefs: CustomContentRef[];
  modelPrefabs: CustomContentRef[];
  modelSOs: CustomContentRef[];
  orderLists: CustomContentRef[];
  lookups: CustomContentRef[];
  recipes: CustomContentRef[];
  plating: CustomContentRef[];
  audioTags: string[];
}

export interface CustomContentHierarchy {
  assetPath: string;
  paths: string[];
}
