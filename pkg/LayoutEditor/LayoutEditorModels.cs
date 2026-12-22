using System;
using System.Collections.Generic;

[Serializable]
public class LayoutVector3
{
    public float x;
    public float y;
    public float z;

    public static LayoutVector3 From(UnityEngine.Vector3 v)
    {
        return new LayoutVector3 { x = v.x, y = v.y, z = v.z };
    }

    public UnityEngine.Vector3 ToVector3()
    {
        return new UnityEngine.Vector3(x, y, z);
    }
}

[Serializable]
public class LayoutFootprint
{
    /// <summary>格数（1 格 = 1.2m；半格小型厨具/工具为 0.5）。</summary>
    public float cellsX = 1f;
    public float cellsZ = 1f;
}

[Serializable]
public class LayoutDispenserStubDto
{
    public string spawnerItemPrefabGuid;

    /// <summary>随机食材箱：候选食材 guid 列表（空/未设 = 普通固定食材箱）。
    /// 烘焙到关卡集 stub 程序集（Stub_&lt;set&gt;）的 CustomStub.RandomCrate 组件。
    /// 启用随机模式时固定食材参数（spawnerItemPrefabGuid）对外清空。</summary>
    public string[] randomItemGuids;

    /// <summary>随机食材箱：与 randomItemGuids 一一对应的每轮保底份数（缺省 5）。
    /// 洗牌袋队列语义：每 sum 份取用恰好出齐各份数（v7+）。</summary>
    public float[] randomWeights;

    /// <summary>随机食材箱：空气份数（≥1 启用，0/未设=禁用）。空气作为虚拟候选
    /// 同样进袋参与权重管理与保底；取出时不产出食材（Harmony 前缀拦截，
    /// 见 CustomStub.RandomCrate v8）。</summary>
    public float airWeight;

    /// <summary>随机食材箱：问号图标样式（Assets/commonW1/question_mark/*.png 的 guid；
    /// 空 = 默认样式 question_mark_chef_hat）。</summary>
    public string questionMarkGuid;
}

[Serializable]
public class LayoutWebBackpackStubDto
{
    /// <summary>1 | 2 | 4 | 6 | 9 | 12 | 16 | 20 | 25 | 30（宫格列多行少；30 为线上协议上限内）</summary>
    public int capacity = 4;
    /// <summary>fifo | random</summary>
    public string pickMode = "fifo";
    /// <summary>开局预设填充（顺序槽，长度 ≤ capacity）。</summary>
    public string[] initialFillGuids;
}

[Serializable]
public class LayoutWebKillerGhostStubDto
{
    /// <summary>触碰致死触发球半径（米）。载体 tag WebKillerGhost|&lt;radius&gt;|&lt;1|0&gt;。</summary>
    public float hitRadius = 0.45f;

    /// <summary>false = 保留物件但不击杀。</summary>
    public bool enabled = true;

    /// <summary>视觉样式：npc_ghost | npc_keep | ghost_chef（见 web-killer-ghost-styles.json）。</summary>
    public string style = "npc_ghost";
}

[Serializable]
public class QuestionMarkStyleDto
{
    public string name;
    public string guid;
    public bool isDefault;
}

[Serializable]
public class QuestionMarkStyleListDto
{
    public QuestionMarkStyleDto[] items;
}

[Serializable]
public class LayoutConveyorStubDto
{
    public float conveySpeed = 0.5f;
    /** 可上菜传送带：运动方向正前方（≤1m 高度差）的上菜口会把物品接住——
     *  盘子正常上菜，非盘子按无效上菜处理。权威 = CustomStub.ConveyorServe 组件，
     *  载体 = tag "ConveyorServe|" / "ConveyorServe|dir"。 */
    public bool serve;
    /** 按钮动画旋转后刷新 ServerConveyorStation 的相邻接收器。 */
    public bool buttonControlled;
    /** 按钮控速（null = 未配置）。权威=CustomStub.ButtonSpeedControl 组件 + tag
     * "SpeedCtl|E:<1|0>|T:<目标路径>|N:<按钮路径,..>|L:<s1,s2,..>"；
     * 触发源=switchLinks 直连本传送带的开关（vanilla 触发通道不用于 stub 目标）。 */
    public LayoutSpeedControlDto speedControl;
}

[Serializable]
public class LayoutSpeedControlDto
{
    public bool enabled;
    /** 速度档位（每按一次按钮切下一档，尾档回卷首档；负值=反向）。≥2 档才有意义。 */
    public float[] levels;
}

[Serializable]
public class LayoutTeleportalStubDto
{
    /** "u:<instanceID>" of the paired Teleportal's GameObject, or empty.
     *  exitOnly=true 时该字段是【回指入口的占位】（宿主/mod 的 LateSetup 对 null
     *  exitPortal 无判空即 NRE），运行时会被 CustomStub.TeleportalExitOnly 清回 null。 */
    public string exitPortalInstanceId;
    /** PortalColor enum value (int). */
    public int portalColor;
    /** 双面【外观】：背面也显示门框（宿主只克隆视觉），不影响进出方向。 */
    public bool doubleSided;
    /** true = 仅作为出口（单向传送的出口侧，本门不发送）。
     *  权威 = CustomStub.TeleportalExitOnly 组件，载体 = tag "TeleportalExitOnly|<1|0>"。 */
    public bool exitOnly;
}

[Serializable]
public class LayoutRatHeistStubDto
{
    /** 出洞间隔（秒，≥2）。权威 = CustomStub.RatHeist 组件，载体 = tag
     *  "RatHeist|<interval>,<radius>,<speed>,<skin>,<raw>,<plated>,<utensil>"。 */
    public float interval = 20f;

    /** 偷取半径（格，CELL=1.2m；0 = 全厨房）。 */
    public float radius;

    /** 移动速度倍率（GridNavigator 基速 4.5 m/s）。 */
    public float speed = 1f;

    /** 皮肤：retro（默认）/ dlc08（官方 h18 同款贴图换肤）/ cockroach（commonW3 蟑螂低模）。 */
    public string skin = "retro";

    /** 偷原材料（台面自由食材，切没切好都算；正在被切的在容器内部天然偷不到）。 */
    public bool stealRaw = true;

    /** 偷盘子（含盘中菜）。 */
    public bool stealPlated;

    /** 偷锅具厨具（正在加热/搅拌台上的仍排除）。 */
    public bool stealUtensil;
}

[Serializable]
public class LayoutFoodSpawnerStubDto
{
    public bool spawnInOrder = true;
    public string[] attachmentPrefabGuids;
    public float[] weights;
    public float triggerTime = 5f;
    public bool triggerAtStart = true;
    /** 按钮批次触发（2026-10-14）：true = 原生 TriggerTimer 自动循环停用，
     *  由 CustomStub.ButtonSpawnerBatch 接管——每按一次按钮送出一批 batchCount 个
     *  （第 1 个立刻、之后每隔 triggerTime 1 个；批次完成后冷却 buttonCooldown 秒，
     *  期间按压无效）。权威=组件 + tag "SpawnerBatch|E:<1|0>|T:<目标路径>|N:<按钮路径,..>
     *  |C:<count>|I:<interval>|D:<cooldown>"；触发源=switchLinks 直连本生成器的开关。 */
    public bool startByButton;
    /** 每批数量（1~50；1=纯按钮单发）。 */
    public int batchCount = 1;
    /** 批次完成后冷却秒数（默认 5；期间按压无效）。 */
    public float buttonCooldown = 5f;
}

[Serializable]
public class LayoutCookingUtensilStubDto
{
    public int capacity;
    public string[] allowedIngredientGuids;
    /** 允许的站台类型（PseudoPrefabCookingUtensilStub.CookingStationType 名称数组，保序）。
     *  例：Hob / Oven / DeepFatFryer / FirePit / Flamethrower / Barbeque / Invalid_FloorBurner
     *  （Invalid_FloorBurner = 宿主 CookingStationType.FloorBurner，火锅站台）。 */
    public string[] stationTypes;
    /** 锅内食材展示模型（GameObject prefab guid，与 allowedIngredientGuids 顺序对应）。 */
    public string[] modelGuids;
    /** 锅内食材展示模型（PseudoPrefabSO guid，与 allowedIngredientGuids 顺序对应）。 */
    public string[] modelSoGuids;
    /** 烹饪类：煮熟秒数（0 = 未配置，保持 prefab 默认）。写 CookingHandler.m_cookingtime。 */
    public float cookTime;
    /** 烹饪类：煮糊秒数（0 = 默认 2×cookTime）。特殊值由 CustomStub.UtensilTiming + Harmony 生效。 */
    public float burnTime;
    /** 搅拌类：混合完成秒数（0 = 未配置）。写 MixingHandler.m_mixingTime。 */
    public float mixTime;
    /** 搅拌类：过度混合秒数（0 = 默认 2×mixTime）。 */
    public float overMixTime;
}

[Serializable]
public class LayoutTravelatorStubDto
{
    public float speed = 2.5f;
    /** 定时反转配置（null = 未配置，步道恒正向）。权威=CustomStub.TravelatorReverser 组件。 */
    public LayoutTravelatorReverseDto timedReverse;
    /** 按钮控速（null = 未配置）。权威=CustomStub.ButtonSpeedControl 组件 + tag
     * "SpeedCtl|E:<1|0>|T:<目标路径>|N:<按钮路径,..>|L:<s1,s2,..>"；
     * 与 timedReverse 可共存（反转只动朝向、控速只动 m_speed/材质 _speed，互不干扰）。 */
    public LayoutSpeedControlDto speedControl;
}

[Serializable]
public class LayoutTravelatorReverseDto
{
    public bool enabled = true;
    /** 正向期秒数（最小 1）。 */
    public float forwardSeconds = 10f;
    /** 反向期秒数（最小 1）。 */
    public float backwardSeconds = 10f;
    /** 初始相位为反向。 */
    public bool startReversed;
    /** 反向相位转角（度，绕 Y；180 = 掉头，+90/-90 = 转角）。 */
    public float turnAngle = 180f;
}

[Serializable]
public class LayoutFlamethrowerStubDto
{
    public float cookingRate = 4f;
}

[Serializable]
public class LayoutCleanPlateStackStubDto
{
    public int plateCount;
    public string platePrefabGuid;
}

[Serializable]
public class LayoutBurnerWavePositionDto
{
    /** 落点世界坐标 XZ（格心，1.2 的倍数）。 */
    public float x;
    public float z;
}

[Serializable]
public class LayoutBurnerWaveDto
{
    /** 距上一波的间隔秒数（首波 = 距开局时间）；缺省 30。 */
    public float intervalSeconds = 30f;
    /** 该波全部落点（世界坐标格心；允许跨波重叠、波内重复）。 */
    public LayoutBurnerWavePositionDto[] positions;
}

[Serializable]
public class LayoutBurnerStubDto
{
    /** ProjectileSpawner.FireMode enum value (int). */
    public int fireMode;
    public float airTime;
    public bool randomTargetOrder;
    public bool hideVisual;
    /** 开局延迟（秒）：开局 N 秒后发射第一波（默认 10）；后续波按各波间隔顺延。 */
    public float startDelaySeconds = 10f;
    /** 波内发射方式：false = 齐射（整波同刻，默认）；true = 顺序逐发——波内落点按
     *  阅读顺序（从上到下、从左到右）依次延迟 fireStaggerSeconds 发射。 */
    public bool sequentialFire;
    /** 顺序逐发的逐发间隔（秒，默认 0.35）：第 i 个落点在波时刻 + i×间隔发射。 */
    public float fireStaggerSeconds = 0.35f;
    /** 波次化落点编排（web 编辑权威数据）：写回时 flatten 进 stub.targetPositions，
     *  时序由 BurnerScheduleBakery 烘焙 TriggerTimer 承载；有 waves 时
     *  randomTargetOrder 强制为 false（波次语义依赖顺序发射）。
     *  时间模型：第 0 波 t = startDelaySeconds；第 k 波 t = 前一波 t + interval[k]
     *  （waves[0].intervalSeconds 不参与计时）。 */
    public LayoutBurnerWaveDto[] waves;
}

[Serializable]
public class LayoutPlayerStubDto
{
    /** PseudoPrefabPlayerStub.Player enum value (int). 11 = Count (auto). */
    public int playerID = 11;
}

[Serializable]
public class LayoutPlateReturnStubDto
{
    /** True = the station returns clean plates/glasses; false = dirty ones. */
    public bool returnClean;
}

[Serializable]
public class LayoutServingStationStubDto
{
    /** "u:<instanceID>" of the bound PlateReturn's GameObject, or empty. (Legacy
     *  single binding; superseded by plateReturnInstanceIds.) */
    public string plateReturnInstanceId;
    /** One-to-many binding: "u:<instanceID>" (or doc instanceId) of each bound
     *  return station (PlateReturn / GlassReturn). */
    public string[] plateReturnInstanceIds;
    public LayoutVector3 orderUIOffset;
    public LayoutVector3 healthUIOffset;
}

[Serializable]
public class LayoutLockableStubDto
{
    public int unlockCost;
}

[Serializable]
public class LayoutSwitchStubDto
{
    public bool startEnabled = true;
    public string activeMaterialGuid;
    public string inactiveMaterialGuid;
    /** 未按下颜色（hex，纯色覆盖；空=不覆盖）。 */
    public string idleColor;
    /** 按下颜色（hex，纯色覆盖；空=不覆盖）。 */
    public string pressedColor;
}

/// <summary>开关 → 目标对象的联动（断头台/果汁机/酱料机的按钮触发）。
///  id 约定同 Teleportal："u:<instanceID>"（既有场景对象）或文档 instanceId（"new:..."）。</summary>
/// <summary>启动环境一次性自检（/api/env/status）：前端启动时拉取一次，
///  据此判断各依赖是否可用（common03 / 音频导出 / 游戏 bundle / dump 清单等）。</summary>
[Serializable]
public class EnvStatusDto
{
    public bool ok;
    public int port;
    /** web 静态页面（dist）就绪。 */
    public bool staticDist;
    public int schemaVersion;
    /** recipe-knowledge 已加载。 */
    public bool knowledgeLoaded;
    /** 手册词典已加载。 */
    public bool dictionaryLoaded;
    /** 音频导出清单（exports/audio/audio-exports.json）存在。 */
    public bool audioExports;
    /** 已导出的 ogg/wav 数量（无导出时为 0）。 */
    public int audioExportClips;
    /** 装饰双视图清单（exports/decor/manifest.json）存在且正面图可用。 */
    public bool decorExports;
    /** 装饰正面图数量。 */
    public int decorExportFront;
    /** 装饰背面图数量。 */
    public int decorExportBack;
    /** 桌台皮肤图标清单（exports/counter-skins/icons/manifest.json）存在。 */
    public bool counterSkinIcons;
    /** 桌台皮肤图标数量。 */
    public int counterSkinIconCount;
    /** 桌台皮肤 3D 清单（exports/counter-skins/manifest.json）存在。 */
    public bool counterSkin3d;
    /** 桌台皮肤 3D 条目数量。 */
    public int counterSkin3dCount;
    /** 游戏 bundle 目录（StreamingAssets/Windows）存在。 */
    public bool gameBundles;
    /** 游戏 bundle 数量（不含 .meta）。 */
    public int gameBundleCount;
    /** dump_bundle/manifest.json（bundle 分析依赖）存在。 */
    public bool dumpManifest;
}

[Serializable]
public class WebAssetsManifestDto
{
    public string version;
    public string generatedAt;
    public WebAssetCategoryDto audio;
    public WebAssetCategoryDto counterSkins;
    public WebAssetCategoryDto decor;
    public WebAssetCategoryDto foodIcons;
}

[Serializable]
public class WebAssetCategoryDto
{
    public bool available;
    public string manifest;
    public string baseUrl;
    public int count;
    public int backCount;
    public int iconCount;
    public string version;
}

[Serializable]
public class WebAssetExportStartDto
{
    /** 强制重导（装饰默认只补缺失视图）。 */
    public bool force;
    /** 可选类别：audio / counter-icons / counter-3d / decor / food-icons；空 = 全部。 */
    public List<string> categories;
}

[Serializable]
public class LayoutSwitchLinkDto
{
    /** 开关对象（PseudoPrefabSwitchStub 所在对象；缺失时导入端自动补组件）。 */
    public string switchId;
    /** 被触发的目标对象（如断头台/饮料机/酱料机）。 */
    public string targetId;
    /** 触发消息名（TriggerOnObject.m_triggerToFire；空时导入端默认 "Switch"）。 */
    public string trigger;
}

[Serializable]
public class LayoutPressureSwitchStubDto
{
    public string occupiedMaterialGuid;
    public string unoccupiedMaterialGuid;
    /** 未受压颜色（hex，纯色覆盖；空=不覆盖）。 */
    public string idleColor;
    /** 受压颜色（hex，纯色覆盖；空=不覆盖）。 */
    public string pressedColor;
}

/// <summary>按钮/压力开关 → 动画组联动（ButtonLinkBakery 烘焙为 Design/Button Logic
///  下的隐藏 Animator 逻辑物体）。
///  顺序触发：每次按压按 groupNames 顺序启动下一组（循环）；
///  lockUntilFinished：组运行期间忽略按压（组完成后才接受下一次）；
///  共控/共轭按钮（sharedSourceIds）：多个按钮共用同一条 link，任一按压推进同一
///  动画组序列，运行期同锁、完成后同解锁（「同时开/关」）；
///  互锁对（pairId，一对一，各方最多 4 组）：按下时本方各组同时启动，
///  全部完成后对方按钮抬起、本方按下（反之亦然）——两按钮中始终只有一个可按。</summary>
[Serializable]
public class LayoutButtonLinkDto
{
    public string id;
    /** 触发源物品 id（Switch / PressureSwitch；"u:<instanceID>" 或 "new:..."）。 */
    public string sourceId;
    /** 共控触发源 id 列表（与 sourceId 同款接线到同一 helper：任一按钮按压都推进
     *  同一动画组序列；如「双按钮共控传送带阵同时旋转」）。回导时重建。 */
    public string[] sharedSourceIds;
    /** 按顺序触发的动画组 displayName 列表（displayName 为跨保存稳定键）。 */
    public string[] groupNames;
    /** loop = A-B-C-A；pingpong = A-B-C-B-A。缺省 = loop。 */
    public string sequenceMode;
    /** true = 组运行期间忽略按压（完成后才接受下一次按压）。 */
    public bool lockUntilFinished = true;
    /** 同按模式：一次按压同时启动全部绑定组（各组独立推进/回环，最快组完成即解锁；
     *  缺省 false = 顺序环（每次按压进下一组）。用于「多组同时旋转/同时动作」。 */
    public bool simultaneous;
    /** 互锁对 id（两条 link 共享；空 = 非互锁）。 */
    public string pairId;
    /** 互锁对中本按钮初始为抬起（可按）状态。 */
    public bool pairStartsUp;
}

[Serializable]
public class LayoutButtonLinkDataDto
{
    public LayoutButtonLinkDto[] links;
}

/// <summary>按钮 ↔ 事件组联动（ButtonEventBakery 烘焙为 Design/Button Logic 下的
///  隐藏 Animator 逻辑物体）。
///  顺序广播：每次按压向下一事件组广播全部事件（最后一组后循环回第一组）；
///  组内全部事件完成（doneTrigger，未配置 = 立即完成）后才接受下一次按压。</summary>
[Serializable]
public class LayoutButtonEventDto
{
    /** 目标物品 id（"u:<instanceID>" 或 "new:..."）。 */
    public string targetId;
    /** 广播给目标的触发消息（如 switch_dlc08_drink_machine_1）。 */
    public string trigger;
    /** 目标完成事件时广播的触发消息（空 = 该事件立即视为完成）。 */
    public string doneTrigger;
}

[Serializable]
public class LayoutButtonEventGroupDto
{
    public string id;
    public LayoutButtonEventDto[] events;
}

[Serializable]
public class LayoutButtonEventLinkDto
{
    public string id;
    /** 触发源物品 id（Switch / PressureSwitch）。 */
    public string sourceId;
    public LayoutButtonEventGroupDto[] groups;
}

[Serializable]
public class LayoutButtonEventDataDto
{
    public LayoutButtonEventLinkDto[] links;
}

/// <summary>同轴按钮组（CoaxialButtonBakery 烘焙为 Design/Coaxial Logic 下的隐藏
///  逻辑物体，运行时 CustomStub.CoaxialButtonGroup）。
///  组内全部按钮在窗口时间内（从第一个按下起计时，默认 1s，可调 0.35~5s）先后
///  按下才向全部目标广播触发消息（双断头台 = 两台齐落 Chop）；窗口超时未集齐则
///  已按按钮自动弹回且不触发任何事件；成功触发后全组锁定 0.35s 再弹回。</summary>
[Serializable]
public class LayoutCoaxialLinkDto
{
    public string id;
    /** 成员按钮 id 列表（≥2；"u:<instanceID>" 或 "new:..."；一只按钮只属一组）。 */
    public string[] sourceIds;
    /** 同按窗口（秒，0.35~5；写回/烘焙两端 clamp）。 */
    public float windowSeconds = 1f;
    /** 目标机器 id 列表（可空 = 纯同轴组，事后在右键菜单接目标）。 */
    public string[] targetIds;
    /** 与 targetIds 平行的触发消息名（空 = 按目标机器原生名：断头台 Chop /
     *  饮料酱料机 Next / 大炮 Launch）。 */
    public string[] triggers;
}

[Serializable]
public class LayoutCoaxialLinkDataDto
{
    public LayoutCoaxialLinkDto[] links;
}

/// <summary>RandomTrigger 参数值规则（可编程参数）。mode：0=无参数（只发信号名）
///  1=固定字符串 fixedValue；2=候选列表 candidates 随机选一；3=随机字符串
///  （stringLength 位 + 可选 charset，空=大小写字母+数字）；4=随机 digits 位整数；
///  5=数值区间 [minValue,maxValue]（decimals 位小数，0=整数）。
///  运行时对称：CustomStub.RandomTrigger.ParamSpec。</summary>
[Serializable]
public class LayoutRandomTriggerParamDto
{
    public int mode;
    public string fixedValue;
    public string[] candidates;
    public int stringLength = 4;
    public string charset;
    public int digits = 1;
    public float minValue;
    public float maxValue = 1f;
    public int decimals;
}

/// <summary>RandomTrigger 候选输出：信号名 + 参数规则 + 权重 + 目标。</summary>
[Serializable]
public class LayoutRandomTriggerEntryDto
{
    /** 信号名（非空；机器目标留空可由前端填原生触发名 Chop/Next/Launch）。 */
    public string trigger;
    /** 参数规则（null / mode=0 = 无参数，只发信号名）。 */
    public LayoutRandomTriggerParamDto param;
    /** 权重（≥0；全 0 视为等权）。 */
    public float weight = 1f;
    /** 目标引用："" = 发给节点自身物体；"u:&lt;instanceID&gt;" / "new:..." = 场景物品
     *  伪根；"rt:&lt;linkId&gt;" = 其他随机触发器节点。 */
    public string targetRef;
}

/// <summary>随机触发器（RandomTriggerBakery 烘焙为 Design/RandomTrigger Logic 下
///  的隐藏逻辑物体，运行时 CustomStub.RandomTrigger）：一个信号输入（或源按钮
///  按下）→ 按权重随机选一个候选发出；最终信号 = 信号名 + 分隔符（默认 ":"）
///  + 可编程参数值；冷却限流 N 秒内只触发一次。</summary>
[Serializable]
public class LayoutRandomTriggerLinkDto
{
    public string id;
    /** 源按钮 id 列表（可空 = 纯信号输入模式；任一按下即掷骰）。 */
    public string[] sourceIds;
    /** 输入信号名（空 = 匹配任意输入信号）。 */
    public string inputTrigger;
    /** 冷却限流秒数（≥0；0 = 不限流）。 */
    public float cooldownSeconds;
    /** 参数分隔符（默认 ":"；信号名与参数值之间的连接）。 */
    public string separator = ":";
    /** 候选列表（≥2 由前后端双校验）。 */
    public LayoutRandomTriggerEntryDto[] entries;
}

[Serializable]
public class LayoutRandomTriggerDataDto
{
    public LayoutRandomTriggerLinkDto[] links;
}

[Serializable]
public class LayoutTerminalStubDto
{
    /** "u:<instanceID>" of the pilotable GameObject, or empty. */
    public string pilotableObjectInstanceId;
}

/// <summary>摇杆灯（ControlTerminal_Marker）绑定：灯 → 摇杆（Terminal 物品）。
/// 持久化 = 伪根上的 WebCustomStubRuntime.JoystickMarkerLink 组件（序列化
/// GameObject 引用，随场景往返；运行时灯色跟随该摇杆的占用状态亮/灭）。</summary>
[Serializable]
public class LayoutMarkerLightStubDto
{
    /** "u:<instanceID>" of the joystick (Terminal) wrapper GameObject, or empty. */
    public string joystickInstanceId;
}

/// <summary>石炉台（oven_furnace_medieval）热源绑定：上游
/// PseudoPrefabHeatedOvenStub.heatedStation 指向热源伪根（如 workstation_furnace_01），
/// 宿主 LateSetup 解析 child 的 HeatedStation 写入 HeatedCookingStation.m_heatSource。</summary>
[Serializable]
public class LayoutHeatedOvenStubDto
{
    /** "u:<instanceID>" of the heat-source GameObject, or empty. */
    public string heatedStationInstanceId;
}

/// <summary>大炮参数（dlc08/dlc09 cannon）。
/// freeRotation=true → PilotRotation 限位写为 ±180°（360° 自由旋转）；
/// 缺省/未配置 = 不改动 prefab 自带限位（固定小角度 ±45°）。</summary>
[Serializable]
public class LayoutCannonStubDto
{
    public bool freeRotation;
}

[Serializable]
public class LayoutMeshWithMaterialStubDto
{
    public string pseudoPrefabGuid;
    public string materialGuid;
}

[Serializable]
public class LayoutSOArrayStubDto
{
    public string[] pseudoPrefabGuids;
}

/// <summary>火锅灶台定时开关（开局自动循环：开 onSeconds 秒 → 关 offSeconds 秒；
/// 关闭期 CookingRegion.enabled=false，锅具不烹饪、火焰熄灭）。
/// 组件随场景烘焙到灶台伪根（LayoutRuntimeTimedCookingSwitch，游戏程序集）。</summary>
[Serializable]
public class LayoutTimedSwitchDto
{
    /** false = 配置保留但不生效（灶台常开）。默认 false：定时循环须显式勾选启用。 */
    public bool enabled = false;
    /** 开启期秒数（最小 3）。 */
    public float onSeconds = 30f;
    /** 关闭期秒数（最小 3）。 */
    public float offSeconds = 30f;
    /** 初始相位为开启。 */
    public bool startOn = true;
}

/// <summary>热水器（web_kettle_hotwater，CustomStub.Kettle）：按开关烧水 heatSeconds
/// 秒（vanilla TriggerTimer 同步进度 UI + 三态动画 Cold/Heating/Hot）→ 才能接一杯
/// 热水（Node_HotWater，uID 100000004）→ 冷却复位开关。权威 = 组件，
/// 载体 = tag "Kettle|"；联动开关 = 文档 switchLinks（目标为本热水器，触发名 Switch）。</summary>
[Serializable]
public class LayoutKettleStubDto
{
    /** 烧水秒数（≥1，默认 5）。 */
    public float heatSeconds = 5f;
    /** 联动开关实例引用（u:&lt;instanceID&gt;，导出展示；权威在 switchLinks）。 */
    public string switchInstanceId;
}

[Serializable]
public class LayoutItemDto
{
    public string instanceId;
    public string hierarchyPath;
    public string prefabGuid;
    public string prefabAssetPath;
    public string parentPath;
    public string displayName;
    public LayoutVector3 localPosition;
    public LayoutVector3 worldPosition;
    /** Euler X in degrees — needed for quad-based floor tiles that lie flat via x=90. */
    public float localRotationX;
    public float localRotationY;
    public float localRotationZ;
    public LayoutVector3 localScale;
    /** 空气墙碰撞盒中心（局部坐标）。空气墙导出时携带，写回时还原 col.center。 */
    public LayoutVector3 colliderCenter;
    public LayoutFootprint footprint;
    /** True for surface-floor prefabs (raft planks, ice_floor, ...) → generate a walkable Col_Floor under them. */
    public bool walkable;
    /** 空气墙（隐形碰撞块）：应用为 1×1×1.132 的 BoxCollider（1.132 为魔法数，导出据此识别），不生成 Col_Floor。 */
    public bool airWall;
    /** Dispenser | AttachingFoodSpawner | Conveyor | Teleportal | CookingUtensil | Travelator | Flamethrower | CleanPlateStack | Burner | Player | ServingStation | PlateReturn | GlassReturn | Switch | CannonSwitch | PressureSwitch | Terminal | HeatedOven | RatHeist | empty */
    public string stubKind;
    /** Counter/Dispenser etc. appearance SO guid (base PseudoPrefabStub.pseudoPrefabSO). */
    public string pseudoPrefabGuid;
    /** 为 true 时写回把外观恢复为预制件自带皮肤（切回默认）。缺省 false。 */
    public bool resetAppearance;
    public LayoutCannonStubDto cannon;
    public LayoutDispenserStubDto dispenser;
    public LayoutWebBackpackStubDto webBackpack;
    public LayoutWebKillerGhostStubDto webKillerGhost;
    public LayoutConveyorStubDto conveyor;
    public LayoutTeleportalStubDto teleportal;
    public LayoutRatHeistStubDto ratHeist;
    public LayoutFoodSpawnerStubDto foodSpawner;
    public LayoutCookingUtensilStubDto cookingUtensil;
    public LayoutTravelatorStubDto travelator;
    public LayoutFlamethrowerStubDto flamethrower;
    public LayoutCleanPlateStackStubDto cleanPlateStack;
    public LayoutBurnerStubDto burner;
    public LayoutPlayerStubDto player;
    public LayoutServingStationStubDto servingStation;
    public LayoutLockableStubDto lockable;
    public LayoutPlateReturnStubDto plateReturn;
    public LayoutSwitchStubDto switchStub;
    public LayoutPressureSwitchStubDto pressureSwitch;
    public LayoutTerminalStubDto terminal;
    /** 摇杆灯绑定（ControlTerminal_Marker → 摇杆 Terminal 物品）。 */
    public LayoutMarkerLightStubDto markerLight;
    /** 石炉台热源绑定（oven_furnace_medieval，上游 PseudoPrefabHeatedOvenStub）。 */
    public LayoutHeatedOvenStubDto heatedOven;
    public LayoutMeshWithMaterialStubDto meshWithMaterial;
    public LayoutSOArrayStubDto soArray;
    /** 火锅灶台定时开关（cooking_region_floorburner / dlc10 变体）。 */
    public LayoutTimedSwitchDto timedSwitch;
    /** 热水器（web_kettle_hotwater；CustomStub.Kettle 门禁 + 三态动画）。 */
    public LayoutKettleStubDto kettle;
    /** 空气斜坡（可行走斜坡）：v9。场景应用为 Ground 层隐形阶梯（根节点
     *  Col_AirSlope + Step 子级，每级 ≤0.3m 且挂游戏原生 Steppable 上步组件），
     *  玩家可沿坡在不同高度地板间行走。 */
    public bool airSlope;
    /** 斜坡参数（airSlope=true 时有效；导出时从场景几何精确反推）。 */
    public LayoutAirSlopeDto slope;
    /** 分 P（多阶段布局）：物件所属阶段 id。"base" = 基础层（全程常驻），
     *  "p1".."pN" = 对应阶段 slot。仅 partLevel.enabled 时有意义；普关缺省 null。
     *  编辑器侧真源 = 关卡数据目录 part_level~/part_level.json（scene 内无载体），
     *  GET 导出时按 hierarchyPath 合并、POST 写回成功后按写回结果重盖章。 */
    public string partId;
    /** 分 P：是否随阶段切换被替换（true = partScoped 物件随 slot 根转场移动）。
     *  P 层内新建默认 true，base 层默认 false。M1 仅作数据透传，M2 写回生效。 */
    public bool partScoped;
    /** 分 P：离场保护标记（true = PartSlotGuard 在退场时按世界位姿改挂常驻根，
     *  不随 slot 下沉；如被玩家推走的可推动火锅）。M4 生效，M1 数据占位。 */
    public bool survivesPartSwitch;
}

[Serializable]
public class LayoutAirSlopeDto
{
    /** 坡角（度，0 < angle <= 58；GroundCast c_maxGroundAngle=58 硬上限，
     *  原版矿洞斜坡 40~46.5°）。 */
    public float angleDeg = 30f;

    /** 坡道水平投影长度（格，沿 localRotationY 朝向）。 */
    public float lengthCells = 3f;

    /** 坡道宽度（格，垂直于朝向）。 */
    public float widthCells = 1f;

    /** 起点顶面高度（世界 Y，米）= 坡道低端顶面与低端地板对齐的高度。 */
    public float startY = 0f;

    /** 调试显示色（"#RRGGBB"，空 = 隐藏）：非空时场景生成半透明薄板（DebugVis
     *  子节点），游戏内可见，用于排查坡向/衔接；正式导出前建议关闭。 */
    public string debugColor;
}

[Serializable]
public class AnimGroupWaypointDto
{
    public string id;
    /** World XZ of the waypoint. The bakery converts to per-item local curve keys. */
    public float x;
    public float z;
    /** Keyframe time in seconds inside the event clip (imported levels only;
     * web-authored routes use uniform intervals). */
    public bool hasTime;
    public float t;
    /** Dwell seconds after arriving at this waypoint before continuing (hold). */
    public float wait;
    /** Seconds to travel from this waypoint to the next (default: event interval). */
    public float segmentSeconds;
    /** 二次贝塞尔控制点（本路点→下一路点的段）：ctrlHas=false = 直线段。 */
    public bool ctrlHas;
    /** 控制点世界 X。 */
    public float ctrlX;
    /** 控制点世界 Z。 */
    public float ctrlZ;
}

[Serializable]
public class AnimGroupEventDto
{
    public string id;
    /** "move" | "wait" | "lift" | "drop" | "rotate" — lift/drop are pure-Y clips
     *  (no route); rotate spins each member around its own Y axis.
     *  "shake" | "flash" — 全屏特效（仅特效组 groupKind="fx"）：
     *  shake = 相机抖动一次，flash = 闪电灯明暗交替一次。 */
    public string type;
    /** Auto-generated when empty ("Move1".."MoveN"), matching original level naming. */
    public string triggerName;
    /** 时间轴绝对开始时间（秒，相对组队列启动；<0 = 旧顺序数据，烘焙时按
     *  delay 链自动迁移）。时间区间重叠的事件并行播放（烘焙为同一组合 clip）。 */
    public float startTime = -1f;
    /** 旧顺序模型：Seconds between the previous trigger and this one (TriggerQueue
     *  delays[i])。迁移后由 startTime 差值派生；仅用于迁移与旧档兼容。 */
    public float delay;
    /** wait 事件：停顿时长（秒，<=0 用默认 1）。 */
    public float duration;
    /** rotate 事件：旋转角度（0~360）。 */
    public float rotateDegrees;
    /** rotate 事件：方向（"cw" 顺时针俯视 / "ccw" 逆时针，默认 cw）。 */
    public string rotateDirection;
    /** rotate 事件：旋转用时（秒，<=0 用默认 2）。 */
    public float rotateSeconds;
    /** Seconds per waypoint segment inside this event's move clip (uniform routes). */
    public float intervalSeconds;
    /** Ordered waypoint route (contiguous slice of the group waypoint list). */
    public string[] waypointIds;
    /** scale 事件：目标比例（相对成员初始尺寸的倍率；0=缩没隐身、1=原尺寸、
     *  >1=放大；缺省 0）。跨事件为绝对目标（第 N 个 scale 从上一 scale 终态起）。 */
    public float scaleTo;
    /** scale 事件：过渡用时（秒，<=0 用默认 1）。 */
    public float scaleSeconds;
    /** tilt 事件：倾斜角度（带符号 -180~180；正=绕轴正向翻转）。 */
    public float tiltDegrees;
    /** tilt 事件：旋转轴（"x" 俯仰 | "z" 侧倾，默认 x）。 */
    public string tiltAxis;
    /** tilt 事件：翻转用时（秒，<=0 用默认 1）。 */
    public float tiltSeconds;
    /** orbit 事件：公转圆心世界 X（成员半径=各自初始位到圆心的距离）。 */
    public float orbitCenterX;
    /** orbit 事件：公转圆心世界 Z。 */
    public float orbitCenterZ;
    /** orbit 事件：本次公转角度（度，缺省 360=整圈；loop 时每圈一周期）。 */
    public float orbitDegrees;
    /** orbit 事件：公转用时（秒，<=0 用默认 8）。 */
    public float orbitSeconds;
    /** orbit 事件：方向（"cw" 顺时针俯视 / "ccw" 逆时针，默认 cw，同 rotate 约定）。 */
    public string orbitDirection;
    /** fade 事件：目标透明度（0=全透明隐身、1=不透明显型；缺省 0）。跨事件为
     *  绝对目标；运行时由 CustomStub.FadeDriver 驱动子树材质 alpha。 */
    public float fadeTo;
    /** fade 事件：过渡用时（秒，<=0 用默认 1）。 */
    public float fadeSeconds;
    /** 进度缓动（move/scale/lift/drop/rotate/tilt/orbit 通用：
     *  "linear"|"easeIn"|"easeOut"|"easeInOut"|"easeOutBounce"|"easeInOutBack"，
     *  缺省 linear；烘焙与 web 预览同名同公式）。 */
    public string easing;
    /** Loop the clip itself (self-transition replay) — scrolling patterns like
     *  3_4/6_3 Islands 或持续旋转。move/rotate 通用；仅在最后一个单事件时间簇生效。 */
    public bool loop;
    /** Ping-pong loop: move to the end of the route, then back (wrapMode=PingPong).
     *  Mutually exclusive with loop; only honored on the last move event. */
    public bool pingpong;
    /** lift/drop: 相对位移量 Δy —— 每个成员从自身当前高度上升/下降该量
     *  （lift 默认 1；drop 0 = 落回原高度）。非绝对目标高度。 */
    public float yTo;
    /** Vertical motion seconds: lift/drop clip duration, or move event rise time. */
    public float liftSeconds;
    /** move events: lift height above the base before moving (0 = no lift). */
    public float liftHeight;
    /** move events: seconds to lower back at the end (0 = stays up). */
    public float dropSeconds;
    /** shake 事件：抖动幅度（米，<=0 用默认 0.15）——相机 localPosition 抖动半幅。 */
    public float shakeAmplitude;
    /** flash 事件：闪电峰值光照强度（<=0 用默认 4）。 */
    public float flashIntensity;
    /** flash 事件：闪电颜色（"#rrggbb"，空用默认淡蓝白）。 */
    public string flashColor;
    /** flash 事件：雷声 AudioTrigger 事件名（空 = 无声）。 */
    public string soundCue;
}

[Serializable]
public class AnimGroupMemberOffsetDto
{
    public string instanceId;
    public float x;
    public float z;
    /** Phase shift in seconds (looping scroll patterns: the member follows the same
     * route shifted in time, e.g. 3_4/6_3 islands). Exclusive with x/z. */
    public float t;
    /** Bind this member to a specific waypoint id: it holds at that point (+ offset)
     * for the whole sequence instead of riding the route. */
    public string followWaypointId;
    /** Plain-object member display name (imported levels; web display only). */
    public string displayName;
    /** Full scene hierarchy path of the member (web shows its child items). */
    public string hierarchyPath;
}

[Serializable]
public class AnimGroupMemberDto
{
    public string instanceId;
    /** Plain-object member display name (imported levels; web display only). */
    public string displayName;
    /** Full scene hierarchy path of the member (web shows its child items). */
    public string hierarchyPath;
}

[Serializable]
public class AnimGroupMemberGroupDto
{
    public string id;
    public string name;
    /** Instance ids of the members in this group (subset of item/floor/object ids). */
    public string[] memberInstanceIds;
}

[Serializable]
public class AnimGroupDoorMotionDto
{
    /** 门 item instanceId ("u:xxx"/"new:xxx")。 */
    public string instanceId;
    /** 开门方向：cw / ccw。 */
    public string direction;
    /** 开门角度（度）。 */
    public float angleDegrees;
    /** 开门时长（秒）；关门使用同角度/时长、反方向。 */
    public float durationSeconds;
}

[Serializable]
public class AnimGroupDto
{
    public string id;
    public string displayName;
    /** 组类型："members"（默认，驱动物品/地板成员）| "fx"（全屏特效组，无成员，
     *  事件仅 shake/flash/wait，单一特效类型——shake 驱动相机、flash 驱动
     *  Lights/FX_Lightning 专用方向光，宿主不同故不允许混排）| "pilot"（摇杆
     *  操控组：整组成员（地板+核心层+装饰）烘成原版 PilotMovement 刚体组根，
     *  由 terminalInstanceId 指向的控制终端（摇杆）驾驶移动；无路线/事件，
     *  waypoints/events 恒空）。 */
    public string groupKind;
    /** auto = 开局/自身触发；button = 专供按钮顺序联动。缺省 = auto。 */
    public string triggerMode;
    /** 按钮组的节点推进语义：timeline = 每次按压整组按时间轴连播（一组=一个节点）；
     *  press = 组内每个事件一个节点，每次按压只推进一个事件（节点环控制器，
     *  用于「同一物体往返翻转」等一个成员进不了两个组的场景）；
     *  hold = 压力开关按住式：事件 1 = 站上、事件 2 = 离开，Enter/Exit 直连组根
     *  Animator（仅支持两个 rotate 事件）。缺省 = timeline。仅 triggerMode == "button" 时生效。 */
    public string advanceMode;
    /** Unity instance ids ("u:xxx"/"new:xxx") of the items driven by this group. */
    public string[] itemInstanceIds;
    /** Unity instance ids of the floor (Plane/Quad) objects driven by this group. */
    public string[] floorInstanceIds;
    /** Unity instance ids of plain scene objects driven by this group (imported
     * original levels: island roots, lorry parts, ...). */
    public string[] objectInstanceIds;
    /** Per-member local offset from the route (parallel tracks; imported levels). */
    public AnimGroupMemberOffsetDto[] memberOffsets;
    /** Member ids that hold still while the route moves (6_3 duplicate-cover trick). */
    public AnimGroupMemberDto[] memberStatic;
    /** User-created member groups (organizational; baked as named sub-roots under
     *  the group root so a later scene import can reconstruct them). */
    public AnimGroupMemberGroupDto[] memberGroups;
    /** Seconds after round start before the queue begins (TriggerTimer). */
    public float startDelay;
    /** Loop the whole trigger queue (loopWhenFinished + loopDelay). */
    public bool loop;
    public float loopDelay;
    /** Queue waits for the animator's finished trigger before advancing. */
    public bool waitForFinished;
    /** External trigger name that starts the queue (empty = auto start). */
    public string startTrigger;
    /** External trigger name that cancels the queue. */
    public string cancelTrigger;
    /** Trigger broadcast when the whole queue finishes (target = group root). */
    public string endTrigger;
    /** Trigger name the animator emits on clip completion (default "AnimationFinished"). */
    public string finishedTrigger;
    /** Animator.applyRootMotion. */
    public bool applyRootMotion;
    public AnimGroupWaypointDto[] waypoints;
    public AnimGroupEventDto[] events;
    /** 按住式组：单门旋转覆盖（门参数放门自身；缺省沿用 events 的 rotate 默认值）。 */
    public AnimGroupDoorMotionDto[] doorMotions;
    /** Backend-owned: hierarchy path of the created "Animated Objects" group root. */
    public string groupHierarchyPath;
    /** 分 P 动画角色：缺省/"gameplay" = 普通关卡动画（按钮、自动循环等）；
     *  "partTransition" = 分 P 槽位转场组（成员 = slot 根，按 slot 组织，
     *  烘焙产物挂 Design/PartTransitions/，M3 生效）；
     *  "partStable" = 某 P 稳定期内的环境动画（预留）。
     *  随 AnimGroupSource 嵌入 JSON 一并往返（JsonUtility 新字段，旧档缺省 gameplay）。 */
    public string animRole;
    /** 分 P：组所属阶段 id（"base" | "p1".."pN"）。带 partId 的普通动画组
     *  烘焙时组根强制迁入 Design/PartSlots/<pid>/AnimGroups/（M3）。 */
    public string partId;
    /** groupKind="pilot"：绑定的控制终端（摇杆）item instanceId。绑定权威在本
     *  字段（组指向终端）；终端条目级 terminal.pilotableObjectInstanceId 保持
     *  为空，由 PilotGroupBakery 在烘焙时直写 stub.pilotableObject = 组根。 */
    public string terminalInstanceId;
    /** groupKind="pilot"：驾驶移速（米/秒，原版 PilotMovement.MoveSpeed；
     *  缺省 2.5）。松开摇杆后自动吸附最近网格中心（原版行为）。 */
    public float moveSpeed;
}

[Serializable]
public class AnimControlDataDto
{
    public AnimGroupDto[] groups;
}

// ---------- 分 P（多阶段布局，docs/10-分P关卡功能规格.md） ----------

/** slot 根停放方向：down/up = ±Y，left/right = ∓X（世界轴）。入场恒从自身 park 回零，
 *  退/入互为反向 —— clip 关键帧为绝对坐标，每 P 单一 park 保证循环拷贝无漂移。 */
[Serializable]
public class PartParkDto
{
    /** "down"（默认）| "up" | "left" | "right" */
    public string axis;
    /** 停放偏移量（米，默认 30，合法 5~200）。 */
    public float offset;
}

/** 一个阶段（P）。时长不在此（唯一权威 = transitions[].stableSeconds）。 */
[Serializable]
public class PartDto
{
    /** "p1".."pN"（稳定 id，创建后不变；编辑器显示用 label）。 */
    public string id;
    /** 作者可读名（如「开局」「一分钟后」）。 */
    public string label;
    /** 停放方向（缺省 down/60，≈50 格——v3.4 由 30 上调，太近开局可见/转场穿模）
     *  ＝本阶段退场去向：入场恒 park→0、退场恒 0→park。
     * P1 初始在场偏移恒 0（默认态 Idle_Active），其 park 仅作 Exit 目的地。 */
    public PartParkDto park;
    /** 背景层是否随本 P 替换（默认 false：仅换桌台/地形时保持天空/海面不变）。 */
    public bool replaceBackground;
}

/** 一段转场（线性链第 k 段：pk → pk+1）。preset 只定义节奏与演出；
 *  方向由各 P 的 park 决定（决策 Q1）。 */
[Serializable]
public class PartTransitionDto
{
    public string id;
    public string fromPartId;
    public string toPartId;
    /** 恒为 "partTransition"（与普通机关动画区分）。 */
    public string kind;
    /** "sink_then_rise"（先后：out 完成后 in 开始）| "slide_cross"（并行）。
     *  wave_wipe 已下架（v3.4，以后再做）：烘焙按非 sink 即 slide 处理，
     *  旧档残留值天然按 slide_cross 行为运行。 */
    public string preset;
    /** fromPart 的稳定时长（秒，唯一权威；>0）。 */
    public float stableSeconds;
    /** 转场总时长（秒）= out/in 的编排结果（校验用）。 */
    public float totalSeconds;
    public float outSeconds;
    public float inSeconds;
    /** 可选 fx 组 id（shake/flash，M3 绑定）。 */
    public string fxGroupId;
    /** 下一 P 上浮完成（Stable）后是否清理旧 P 内容物（TriggerKillAttachments，
     *  默认 true）。v3.4/D16：散落食材销毁；锅/盘/脏盘/灭火器等带重生行为的道具
     *  走原版重生、落到新 P 空闲站台（跨 P 携带，PartSlotRespawnGuard 拦停非在场
     *  slot 站台）。 */
    public bool cleanupContents;
    /** Stable（新 P 就位）后延迟 N 秒再执行清理（默认 0，烘焙按 0.1s 下限兜底——
     *  ServerTriggerTimer 仅 m_timer>0 倒计时）。 */
    public float cleanupDelaySeconds;
    /** 已废弃（v3.4/D15）：Design 根大扫除整段移除，base 层任何东西不清扫。
     *  字段保留仅为旧档反序列化兼容，烘焙一律忽略。 */
    public bool killLooseEverywhere;
    /** 已废弃（v3.4/D15）：同 killLooseEverywhere，烘焙一律忽略（D14 作废）。 */
    public bool killAttachedEverywhere;
}

/** 分 P 顶层配置。运行时无循环（决策 Q2）——循环体验用「拷贝分 P」手动延长链。 */
[Serializable]
public class PartLevelDto
{
    public bool enabled;
    /** 至少 1 个（1 个仅作占位，编辑器警告「至少 2 个 P 才有意义」）。 */
    public PartDto[] parts;
    /** 线性 N−1 段（pk → pk+1），校验器保证连贯。M1 仅数据占位，M3 烘焙生效。 */
    public PartTransitionDto[] transitions;
    /** 向导默认 preset（仅 UI 默认值，可不填）。 */
    public string defaultTransitionPreset;
}

/** part_level~/part_level.json 落盘结构（JsonUtility 无字典 → 平行数组）。
 *  key = 场景 hierarchyPath（跨会话稳定；u: InstanceID 仅会话内有效——
 *  对齐 AnimGroupSource 的 hierarchyPath 重盖章范式）。 */
[Serializable]
public class PartLevelStoreDto
{
    public int schemaVersion;
    public PartLevelDto partLevel;
    public string[] itemPaths;
    public string[] itemParts;
    public string[] floorPaths;
    public string[] floorParts;
}


[Serializable]
public class LayoutDocumentDto
{
    public string sceneAssetPath;
    /** CampaignGameEnvironment/KitchenLoaderManager ceiling height. */
    public bool hasCeilingHeight;
    public float ceilingHeight;
    /** Chefs/Player N Container + HeadLight（对齐 s_oc1_story_4_2）；由 ChefHeadLightBakery 写回。 */
    public bool chefHeadLightsEnabled;
    /** 厨师头灯 Spot Light.range（缺省/0 = 10，与 OC1 4-2 一致）。 */
    public float chefHeadLightRange;
    public LayoutItemDto[] items;
    /** Editable floor/background objects (plane floors + themed floor prefabs). */
    public FloorDto[] floors;
    /** Read-only walkable collision rectangles (Col_Floor / Col_Ice). */
    public WalkableRectDto[] walkable;
    /** Read-only death configuration (water / goo / fall). */
    public DeathInfoDto deathInfo;
    /** 分 P（多阶段布局）配置。null/缺省 = 普通单阶段关卡（现行为完全一致）；
     *  enabled=true 后不可逆（后端拒绝降级）。真源 = part_level~/part_level.json，
     *  GET 导出合并、POST 成功后按写回结果重盖章落盘（LayoutEditorPartLevelStore）。 */
    public PartLevelDto partLevel;
    /** 动画组（装饰 + 物品层的移动/旋转等动画；烘焙为原生 Animator 动画）。 */
    public AnimControlDataDto animControls;
    /** 旧键名（moveControls），仅读取兼容旧文档；写入一律用 animControls。 */
    public AnimControlDataDto moveControls;
    /** Effective animation control data (new key wins; legacy key as fallback). */
    public AnimControlDataDto AnimControls { get { return animControls ?? moveControls; } }
    /** 开关联动（按钮 → 断头台/饮料机/酱料机等目标）。 */
    public LayoutSwitchLinkDto[] switchLinks;
    /** 按钮/压力开关 ↔ 动画组联动（仅全量写回携带）。 */
    public LayoutButtonLinkDataDto buttonLinks;
    /** 按钮 ↔ 事件组联动（仅全量写回携带）。 */
    public LayoutButtonEventDataDto buttonEvents;
    /** 同轴按钮组（≥2 按钮时间窗内集齐才触发；仅全量写回携带）。 */
    public LayoutCoaxialLinkDataDto coaxialLinks;
    /** 随机触发器（信号/按钮输入 → 按权重随机选一候选发出；仅全量写回携带）。 */
    public LayoutRandomTriggerDataDto randomTriggers;
    /** 游戏相机（背景色 / FOV；仅全量写回携带）。 */
    public CameraInfoDto cameraInfo;
    /** Art/Lights 下非 prefab 灯光（颜色/强度/范围/启用；仅全量写回携带）。 */
    public LightInfoDto[] lights;
}

/** 游戏相机信息：背景色 / FOV / 出发点位置（X/Z，需 positionEdited）可编辑，其余为只读快照供前端绘制视野。 */
[Serializable]
public class CameraInfoDto
{
    /** "#rrggbb" — 运行时相机 clear 色（空洞主题无背景 prefab，即游戏背景色）。 */
    public string backgroundColor;
    public float fieldOfView;
    /** 主相机 MultiplayerCamera.m_minDistance（分屏单目标默认跟随距离，供前端
     *  画布镜头参考使用；缺省/<=0 时前端用 5）。 */
    public float minDistance;
    /** 主相机世界位置快照；X/Z 可编辑（positionEdited=true 时写回，Y 永不写）。 */
    public LayoutVector3 position;
    /** 前端出发点位置编辑标记：true 才写回 position.x/z（防旧文档/默认快照误移相机）。 */
    public bool positionEdited;
    /** 多镜头分屏：按场景内本地厨师数量自动 1/2/3/4 镜头。写回时在 Camera 子物体
     *  烘焙 SplitScreen|2|C0:...|C1:... tag（与根节点 CameraOffset| 分离）；运行时
     *  单向生效（原版镜头屏蔽，忽略相机出发点偏移）。 */
    public bool splitScreen;
    /** 分屏每镜头参考（按镜头 1..4 顺序）：各自相对玩家的 offset / FOV / 大小 /
     *  编辑器显示开关。 */
    public SplitScreenCameraDto[] splitScreenCameras;
    /** 进场动画（CameraIntroBakery 写回/读回）。null = 不动（旧文档/MCP 精简
     *  写回保护，防误清已有配置）；mode="vanilla" 显式恢复原版 PullBackIntro。 */
    public CameraIntroDto intro;
    public float pitch;
    public float yaw;
    public float roll;
    public float nearClip;
    public float farClip;
}

/** 关卡进场动画配置。自定义模式（pullBack/rotateLeft/rotateRight/focus/tour/
 *  dollyIn/dive/orbit）写回时烘焙专属 clip（Camera 子物体 localPosition/
 *  localRotation 曲线，首帧=起始位姿、末帧=最终位姿）+ 两态 controller
 *  （Intro→Idle 常持）整替 Animator；raft/space 切换 common01 官方变体（同时
 *  改变待机行为）；none 禁用 Animator；vanilla 恢复原版。参数 JSON 以
 *  IntroSource TextAsset 子资产嵌入 controller 供导出往返。 */
[Serializable]
public class CameraIntroDto
{
    /** vanilla | none | pullBack | rotateLeft | rotateRight | focus | tour |
     *  dollyIn | dive | orbit | raft | space */
    public string mode;
    /** 时长秒（自定义模式，默认 2，0.5–6）。 */
    public float duration;
    /** 起始沿视轴拉近米数（pullBack/dollyIn/dive/rotate 默认 5；orbit = 环绕
     *  半径默认 8；focus/tour 水平平移不使用）。 */
    public float startDistance;
    /** 旋转幅度度（rotateLeft/rotateRight 默认 30，5–90）。 */
    public float rotateAngle;
    /** 聚焦目标世界坐标（focus 模式；X/Z 均生效，水平全向平移）。 */
    public CameraIntroTargetDto focusTarget;
    /** 巡回路径点 A/B（tour 模式，仅 X 生效；Z 恒取主相机 Z）。 */
    public CameraIntroTargetDto tourA;
    public CameraIntroTargetDto tourB;
    /** dive 起始抬升米数（默认 10，2–40）。 */
    public float diveHeight;
    /** orbit 环绕角度（90–360，默认 180）。 */
    public float orbitAngle;
    /** orbit 方向："left" | "right"（默认 right）。 */
    public string orbitDirection;
}

/** focus 模式聚焦目标（世界 XZ）。 */
[Serializable]
public class CameraIntroTargetDto
{
    public float x;
    public float z;
}

/** 分屏单镜头参考：offset 相对玩家位置（玩家 + offset*size = 相机初始位），
 *  fieldOfView<=0 = 沿用主相机 FOV，visible=false = 编辑器不画参考且运行时
 *  不生成该玩家画面。 */
[Serializable]
public class SplitScreenCameraDto
{
    public bool visible = true;
    public LayoutVector3 offset;
    public float fieldOfView;
    public float size = 1f;
}

/** Art/Lights 子树中非 prefab instance 的灯光（prefab 灯作为普通 item 往返，不在此列）。 */
[Serializable]
public class LightInfoDto
{
    /** 场景层级路径（如 "Art/Lights/day"），写回时按路径匹配。 */
    public string hierarchyPath;
    public string displayName;
    /** LightType 枚举值（0=Spot 1=Directional 2=Point 3=Area）。 */
    public int lightType;
    /** "#rrggbb" */
    public string color;
    public float intensity;
    public float range;
    public float spotAngle;
    public bool enabled;
    /** 世界位置快照；positionEdited=true 时写回 transform.position。 */
    public LayoutVector3 position;
    /** true 才写回 position（防旧文档误移灯）。 */
    public bool positionEdited;
    /** 世界欧拉角快照（度）；rotationEdited=true 时写回 transform.eulerAngles。 */
    public LayoutVector3 eulerAngles;
    /** true 才写回 eulerAngles。 */
    public bool rotationEdited;
    /** LightShadows：0=None 1=Hard 2=Soft。 */
    public int shadows;
    public float shadowStrength;
    public float bounceIntensity;
    public float innerSpotAngle;
    /** LightmapBakeType 枚举整型（0=Realtime 1=Baked 2=Mixed 等）。 */
    public int lightmapping;
}

/** A floor/background surface object in the scene. */
[Serializable]
public class FloorDto
{
    public string instanceId;
    public string hierarchyPath;
    public string parentPath;
    public string displayName;
    /** solid | ice | snow | sand | alien | walkway | carpet | section | conveyor | background */
    public string surfaceKind;
    /** plane | quad | prefab (prefab = themed floor tile / travelator / sky, footprint only) */
    public string meshType;
    /** Built-in mesh fileID when meshType is plane/quad (10209/10210), else 0. */
    public int meshFileId;
    public string materialGuid;
    public string materialAssetPath;
    public string materialName;
    public LayoutVector3 localPosition;
    public LayoutVector3 worldPosition;
    public float localRotationY;
    public LayoutVector3 localScale;
    /** World-space width / depth in units (computed from mesh + scale). */
    public float widthUnits;
    public float depthUnits;
    /** Same in grid cells (divided by 1.2). */
    public int widthCells;
    public int depthCells;
    /** For prefab-typed floors, the prefab guid/assetPath. */
    public string prefabGuid;
    public string prefabAssetPath;
    /** Optional manual tint color (html hex, e.g. "#88aabb") for a solid floor —
     *  a user-driven recolor feature independent of the floor's material. */
    public string tintColor;
    /** Whether the tint is active. When false the floor keeps its real material
     *  even if tintColor is set. */
    public bool tintEnabled;
    /** Image floor: asset path of an uploaded texture in the level's data dir. */
    public string imageTexturePath;
    /** Image tiling mode: "tile" (repeat per cell) or "stretch" (fill the rect). */
    public string imageMode;
    /** Image opacity 0..1 (0 = transparent, 1 = opaque). */
    public float imageOpacity;
    /** Image rotation in degrees (0/90/180/270, clockwise viewed from above). */
    public int imageRotation;
    /** Material floor texture tiling in grid cells (repeat along width/depth).
     *  Defaults to widthCells/depthCells when unset. */
    public int materialTilingW;
    public int materialTilingD;
    /** PBR override flag for plain material floors; false = keep the material's
     *  own values (write-back then behaves exactly as before, no variant). */
    public bool pbrOverride;
    /** Metalness 0..1, baked into the variant material's _Metallic when
     *  pbrOverride is true. Without override holds the source material's
     *  actual value as a display baseline. */
    public float metallic;
    /** Smoothness 0..1, baked into the variant material's _Glossiness when
     *  pbrOverride is true. Without override holds the source material's
     *  actual value as a display baseline. */
    public float smoothness;
    /** Unity Standard rendering mode override for plain material floors;
     *  false = keep the material's own mode (write-back unchanged). */
    public bool renderModeOverride;
    /** 0=Opaque 1=Cutout 2=Fade 3=Transparent, baked via the Standard
     *  render-mode recipe (blend/ZWrite/keywords/queue) when
     *  renderModeOverride is true. Without override holds the source
     *  material's _Mode as a display baseline. */
    public int renderMode;
    /** 空气地板：仅有可行走 Col_AirFloor 碰撞盒（Ground 层，几何与普通 Col_Floor
     *  相同），无可见 Plane。导出时按名称 Col_AirFloor 识别，写回时不创建可见面。 */
    public bool airFloor;
    /** 分 P：地板所属阶段 id（"base" | "p1".."pN"）。同 LayoutItemDto.partId，
     *  真源在 part_level~/part_level.json（按 hierarchyPath 匹配）。 */
    public string partId;
}

[Serializable]
public class WalkableRectDto
{
    /** solid | ice */
    public string surfaceType;
    public float cx;
    public float cz;
    public float sx;
    public float sz;
    public string sourcePath;
}

[Serializable]
public class KillPlaneInfoDto
{
    public string hierarchyPath;
    public string respawnType;
    public string deathEffectName;
    /** World-space XZ bounds of the kill plane collider (the actual fall zone). */
    public float cx;
    public float cz;
    public float sx;
    public float sz;
}

[Serializable]
public class DeathInfoDto
{
    /** water | goo | fall */
    public string deathType;
    public string deathEffectName;
    public KillPlaneInfoDto[] killPlanes;
}

[Serializable]
public class FloorMaterialDto
{
    public string guid;
    public string id;
    public string assetPath;
    public string nameZh;
    /** Parsed dimension tag if name matches *_<W>x<H> (e.g. "12x8"), else empty. */
    public string sizeTag;
    /** 贴图缩略图存在（layout-editor/web/public/icons/floor-materials/<id>.png，
     *  由 extract-floormat-icons.py 生成）——材质选择器展示材质球图。 */
    public bool icon;
}

[Serializable]
public class FloorMaterialCatalogDto
{
    public FloorMaterialDto[] materials;
}

[Serializable]
public class GridInfoDto
{
    public bool found;
    public LayoutVector3 worldPosition;
    public LayoutVector3 cellSize;
    public int gridHalfSizeX;
    public int gridHalfSizeY;
    public int gridHalfSizeZ;
    public float origin;
}

[Serializable]
public class LevelSetSceneDto
{
    public string assetPath;
    public string levelSet;
    public string sceneName;
}

[Serializable]
public class LevelSetSceneListDto
{
    public LevelSetSceneDto[] scenes;
}

[Serializable]
public class ApiErrorDto
{
    public string error;
}

/// <summary>POST 成功回执（message = 给前端展示的结果说明，可空）。</summary>
public class ApiOkDto
{
    public bool ok;
    public string message;
}

public class ApiApplyResultDto
{
    public bool ok = true;
    // 本次写回的绑定丢弃等告警（透传给 web 状态栏；空数组 = 无）。
    public string[] warnings = new string[0];
}

[Serializable]
public class IngredientEntryDto
{
    public string guid;
    public string id;
    public string nameZh;
    public string nameEn;
    public string assetPath;
    /** "core" / "dlc02" / "dlc05" — matches ingredients.json. */
    public string group;
    /** custom_content 自定义食材专用：图标直链（/api/custom-content/icon?…&v=updatedAt 防缓存）；
     *  其余条目为空——沿用静态 /icons/ingredients/<id>.png。 */
    public string iconUrl;
}

[Serializable]
public class IngredientCatalogDto
{
    public IngredientEntryDto[] ingredients;
}

[Serializable]
public class RecipeEntryDto
{
    public string guid;
    public string id;
    public string nameZh;
    public string nameEn;
    public string assetPath;
    public string cookingStep;
    /** 装盘容器 id（Plate / Glass / …；"" = 无），用于关卡编辑器推断容器堆（盘子堆/杯子堆）。 */
    public string platingStep;
    public string[] ingredients;
    /** Direct composition ids (ingredient ids and/or sub-recipe ids).
     *  Custom recipes: from compositionSOs; original recipes: from recipe-knowledge.json
     *  composition[]（如 md_* 套餐 = 面包+煎肉排+炸物节点），null = 无组成信息。
     *  Used by the composition-aware grouping branch and 锅具装填的中间产物双填。 */
    public string[] compositionIds;
    public int ingredientCount;
    public int cookingStepCount;
    public int score;
    public bool isCustom;
    /** "core" / "custom" / "dlc02" / "dlc05" — matches recipes.json. */
    public string group;
    /** Recipe family: burger / pizza / sushi / kebab / smoothie … — matches recipes.json. */
    public string type;
    /** 二级分类（仅 group=="burger" 的 commonW2 汉堡大全有值）：
     *  assembly / classic / deluxe / mega / breakfast / seafood / veggie / filling。
     *  来源 = commonW2/custom_recipes/burger/&lt;子目录&gt;/，菜谱清单列表据此在「汉堡」组内二级分组。 */
    public string subtype;
    /** Built-in salads: one exclusive sauce group plus independent official provenance.
     *  mustard_only / ketchup_only / both_sauces / no_sauce; optional official. */
    public string[] saladSubgroups;
    /** True for score-0 half-finished products (batter, fried parts, optional pizza parts) — not orderable. */
    public bool intermediate;
    /** Mixed 类型自定义菜谱：先搅拌（MixingBowl）再烹饪（卡片显示双步骤）。 */
    public bool mixing;
    /** 组装定义：burger | pizza（CustomRecipeOptional*SO）。 */
    public string optionalKind;
    /** Ingredient cooking groups for the recipe-list UI (recipe book grouping rules):
     *  raw group first (step = ""), then per-step groups, optional final-step marker last. */
    public RecipeCookingGroupDto[] cookingGroups;
}

/** One ingredient group of a recipe for the recipe-list UI: ingredients cooked
 *  together in the same step (step = "" means a raw group with no utensil),
 *  plus the utensils/workstations used by that step. */
[Serializable]
public class RecipeCookingGroupDto
{
    /** CookingSteps asset id, "" = no cooking (raw ingredients). */
    public string step;
    /** Utensil / workstation ids for the step (e.g. "Cooker","FryPan"). */
    public string[] utensils;
    /** Ingredient asset ids in this group. */
    public string[] ingredients;
    /** 食材级步骤角标（JsonUtility 不支持 Dictionary，用 pair 数组）：
     *  如炒饭的米 → Pot 煮锅角标。 */
    public RecipeIngredientStepDto[] ingredientSteps;
}

[Serializable]
public class RecipeIngredientStepDto
{
    /** 食材 asset id。 */
    public string ingredient;
    /** 该食材的步骤角标（如 "Pot"）。 */
    public string[] steps;
}

[Serializable]
public class IconStatusItemDto
{
    public string id;
    public string nameZh;
    public string nameEn;
    public bool hasIcon;
    public string group;
    public string type;
}

[Serializable]
public class IconStatusListDto
{
    public IconStatusItemDto[] missingRecipes;
    public IconStatusItemDto[] missingIngredients;
    public int totalRecipes;
    public int totalIngredients;
    public int recipesWithIcon;
    public int ingredientsWithIcon;
}

[Serializable]
public class RecipeCatalogDto
{
    public RecipeEntryDto[] recipes;
}

[Serializable]
public class LevelRecipesDto
{
    // 仅用于依赖分析，不混入可编辑的普通菜单。
    public string gameMode;
    public string[] nativeRecipeGuids;
    public string levelInfoAssetPath;
    public string levelName;
    public string[] recipeGuids;
    /** 与 recipeGuids 对应的菜谱 id（文件名），前端据此按 id 兜底匹配勾选状态。 */
    public string[] recipeIds;
    /** optionalRecipeMatchListItems 回显（菜谱管理 Optional tab）。 */
    public LevelOptionalItemDto[] optionalItems;
    /** includeRecipeMatchLists 回显（菜谱管理 Matchlist tab）。 */
    public LevelMatchlistDto[] matchlists;
}

[Serializable]
public class LevelRecipesUpdateDto
{
    public string levelInfoAssetPath;
    public string[] recipeGuids;
}

// ---------- Optional / Matchlist 手动管理（菜谱管理两个 tab，替代旧自动填充） ----------

/// <summary>LevelInfoSO.optionalRecipeMatchListItems 单条回显。
///  kind: recipe(DLC原始菜谱) | custom-recipe | hotdog-optional | condiment |
///        boiledfrankfurter | pizza-optional | node(其他 node 型 SO)</summary>
[Serializable]
public class LevelOptionalItemDto
{
    public string guid;
    public string id;
    public string group;
    public string kind;
}

/// <summary>LevelInfoSO.includeRecipeMatchLists 单条回显（key = dlc02…dlc13/combineddlc）。</summary>
[Serializable]
public class LevelMatchlistDto
{
    public string key;
    public string guid;
    public string bundleName;
}

[Serializable]
public class LevelOptionalItemsUpdateDto
{
    public string levelInfoAssetPath;
    /** 覆盖写入的全部条目 guid（整体覆盖，空数组 = 清空）。 */
    public string[] guids;
}

[Serializable]
public class LevelMatchlistsUpdateDto
{
    public string levelInfoAssetPath;
    /** 覆盖写入的 matchlist key（dlc02…dlc13 / combineddlc，白名单校验）。 */
    public string[] keys;
}

/// <summary>一键填充候选条目（guid 与旧自动填充逻辑同源）。</summary>
[Serializable]
public class OptionalPresetItemDto
{
    public string guid;
    public string id;
    public string group;
    public string kind;
    public string nameZh;
}

[Serializable]
public class OptionalPresetsDto
{
    public OptionalPresetItemDto[] items;
    /** stock 自选披萨部件（手动添加面板候选；🍕 一键填充已改为 compute-pizza-optionals
     *  生成浇头扩容的本关 PizzaOptional_*，见 LayoutEditorCatalogApi.ComputePizzaOptionalFill）。 */
    public string[] pizzaFillGuids;
    public string[] pizzaMushroomGuids;
    /** Hotdog 一键填充（按 DLC 两套：可选菜谱+酱料+水煮香肠）。 */
    public string[] hotdogFillGuidsDlc08;
    public string[] hotdogFillGuidsDlc11;
    /** Web 意面家族（commonW5/pasta）煎寿司鱼/虾中间产物——注册后可单独装盘上菜
     *  （recipeMatchList optional 通道）。 */
    public string[] pastaToppingGuids;
}

[Serializable]
public class BurgerOptionalComputeRequestDto
{
    public string levelInfoAssetPath;
    /** 一键填充请求复用（汉堡/披萨）：所选菜谱 guid。 */
    public string[] recipeGuids;
}

[Serializable]
public class BurgerOptionalComputeResultDto
{
    public string[] guids;
    /** 与 guids 对应的回显元数据（id / kind / group），供 Optional tab 渲染徽章与名称。 */
    public LevelOptionalItemDto[] items;
}

// ---------- 通用内容菜谱库（内置菜谱管理，已废弃：改为 common03 直接引用 + 静态 JSON） ----------

[Serializable]
public class WebRecipeEntryDto
{
    /** 源库 guid（原 Import 源库；现 common03 资产）。 */
    public string guid;
    public string id;
    public string nameZh;
    public string nameEn;
    public string assetPath;
    public string cookingStep;
    /** 去重后的叶食材 id 列表。 */
    public string[] ingredients;
    /** 难度估算分（20×食材+加成，20~120）。 */
    public int score;
    public string type;
    /** 去重键（规范化中文名，去 DLC 后缀）。 */
    public string dupKey;
    /** 是否为本菜组代表（同组内取最高 DLC）。 */
    public bool representative;
    /** 本关卡集 custom_web 是否已有副本。 */
    public bool installed;
    /** 已装副本 guid（未装为空）。 */
    public string installedGuid;
    /** 是否被本关卡集任一关卡引用。 */
    public bool referenced;
    /** 引用它的关卡名列表。 */
    public string[] referencedBy;
}

[Serializable]
public class WebRecipeLibraryDto
{
    public string setName;
    public WebRecipeEntryDto[] recipes;
}

[Serializable]
public class WebRecipeInstallDto
{
    public string setName;
    public string[] ids;
}

[Serializable]
public class WebRecipeUninstallDto
{
    public string setName;
    public string[] ids;
}

[Serializable]
public class WebRecipeUninstallResultDto
{
    public bool ok;
    public string error;
    /** 被引用时列出使用关卡（此时拒绝移除）。 */
    public string[] usedByLevels;
}

// ---------- Audio catalogs ----------

[Serializable]
public class MusicEntryDto
{
    public string guid;
    public string id;
    public string assetPath;
    public string bundleName;
    public string nameZh;
}

[Serializable]
public class MusicCatalogDto
{
    public MusicEntryDto[] music;
}

[Serializable]
public class AudioDirectoryEntryDto
{
    public string guid;
    public string id;
    public string assetPath;
    public string bundleName;
    public string nameZh;
}

[Serializable]
public class AudioDirectoryCatalogDto
{
    public AudioDirectoryEntryDto[] audioDirectories;
    public string[] baseBundles;
    public string[] alwaysLoadedBundles;
    public string[] mandatoryDirectoryIds;
    public string[] availableAmbiences;
    public DirectoryEventDto[] directoryEvents;
    public AudioThemeDto[] themes;
    public AudioDeathThemeDto[] deathThemes;
    public AmbienceLabelDto[] ambienceLabels;
    public AudioItemRuleDto[] itemAudioRules;
}

[Serializable]
public class DirectoryEventDto
{
    public string id;
    public string[] eventsZh;
    public string desc;
}

[Serializable]
public class AudioThemeDto
{
    public string key;
    public string[] directories;
    public string[] ambiences;
    public string[] bgm;
    public string deathTheme;
}

[Serializable]
public class AudioDeathThemeDto
{
    public string key;
    public string effectIdHint;
    public string note;
}

[Serializable]
public class BundleAnalysisDto
{
    public string[] @base;
    public string[] alwaysLoaded;
    public string[] required;
    public string[] current;
    public string[] missing;
    public string[] extras;
}

[Serializable]
public class BundleManifestEntryDto
{
    public string name;
    public string[] deps;
}

[Serializable]
public class BundleManifestDto
{
    public BundleManifestEntryDto[] dependencies;
}

[Serializable]
public class AmbienceLabelDto
{
    public string name;
    public string zh;
}

[Serializable]
public class AudioItemRuleDto
{
    public string[] items;
    public string theme;
    public string[] directories;
    public string[] ambiences;
    public string labelZh;
}

[Serializable]
public class AmbienceCatalogDto
{
    public string[] ambiences;
    public AmbienceLabelDto[] ambienceLabels;
}

[Serializable]
public class DeathEffectEntryDto
{
    public string guid;
    public string id;
    public string assetPath;
    public string nameZh;
}

[Serializable]
public class DeathEffectCatalogDto
{
    public DeathEffectEntryDto[] deathEffects;
}

// ---------- Sets ----------

[Serializable]
public class LevelSetInfoDto
{
    public string setName;
    public string assetPath;
    public string dataDir;
    public string levelSetName;
    public string levelSetNameZH;
    public string author;
    public string version;
    public string uid;
    public int levelCount;
}

[Serializable]
public class LevelSetListDto
{
    public LevelSetInfoDto[] sets;
}

[Serializable]
public class LevelSetCreateDto
{
    public string setName;
    public string levelSetName;
    public string levelSetNameZH;
    public string author;
}

[Serializable]
public class LevelSetInfoUpdateDto
{
    public string setName;
    public string levelSetName;
    public string levelSetNameZH;
    public string author;
    public string version;
}

[Serializable]
public class SetExportStatusDto
{
    public string exportId;
    /** idle | running | done | error */
    public string status;
    public string setName;
    /** 当前阶段；终态为 done | error。 */
    public string phase;
    public string mode;
    public List<SetExportStageDto> stages;
    public string message;
    public string error;
    public string zipFileName;
    public int fileCount;
}

[Serializable]
public class SetExportStageDto
{
    public string phase;
    /** waiting | running | done | error | skipped */
    public string state;
    public long elapsedMs;
    public int completed;
    /** 0 = 不可计数，显示不确定进度。 */
    public int total;
    public string message;
}

[Serializable]
public class SetExportStartDto
{
    public string setName;
    /** 多集合并导出（≥1 个，与 setName 二选一，非空时优先）。 */
    public List<string> setNames;
    /** 导出模式：levels（仅关卡集）| deps（仅依赖包）| all（全部一起，默认）。 */
    public string mode;
    /** deps 模式：依赖包打包版本（默认 = StubVersion.Value；建议与 runtimeVersion 一致）。
     *  用于 zip 命名与 package_version.txt；关卡 requires.txt 仍写 runtimeVersion 门控。 */
    public string depsVersion;
    /** 逐关卡选择性导出（v1 仅单集导出有效；元素 = 场景名，即 LevelInfoSO.sceneName /
     *  scenes/ 下文件名去扩展）。null/空 = 全量导出（与历史行为一致）。部分导出时
     *  info_<set> 内 levelInfos 会被临时过滤为入选关卡并在构建后自动还原。 */
    public List<string> selectedLevels;
}

[Serializable]
public class McpRpcRequestDto
{
    public string jsonrpc;
    public string method;
    public McpRpcParamsDto @params;
}

[Serializable]
public class McpRpcParamsDto
{
    public string name;
    public McpArgumentsDto arguments;
}

[Serializable]
public class McpArgumentsDto
{
    public bool convertHordeObjects;
    public string operation;
    public string setName;
    public string levelSet;
    public string assetPath;
    public string gameMode;
    public string levelId;
    public string levelName;
    public string levelNameZH;
    public LevelModeConfigDto config;
    public string record;
    public string mode;
    public string depsVersion;
    public string only;
    public bool confirm;
    public bool syncWalkable;
    public float snap;
    public int timeoutMs;
    public List<string> setNames;
    public List<string> selectedLevels;
    public LayoutDocumentDto document;
}

// ---------- 依赖包清单（GET /api/set/export/deps-manifest） ----------

[Serializable]
public class DepsManifestEntryDto
{
    /** zip 内路径（OC2DIYLevelRuntimeWLoader/ 前缀）。 */
    public string zipPath;
    /** 展示名（zip 路径末段）。 */
    public string label;
    /** ok=将打包 | missing=源文件缺失 | stale=运行时过期（需先编译 Runtime DLL）。 */
    public string state;
    /** 源文件字节数（缺失/导出时生成=0）。 */
    public long sizeBytes;
    public string note;
}

[Serializable]
public class DepsManifestDto
{
    public bool ok;
    /** 统一运行时 DLL 状态：fresh | stale | missing（LayoutStubDllBuilder.GetRuntimeStageState）。 */
    public string runtimeState;
    /** 统一运行时 SSOT 版本（StubVersion.Value，requires.txt 门控用；与打包版本无关）。 */
    public string runtimeVersion;
    /** web/public/Loader.dll 的 PluginVersion（version.txt 或 Loader.cs）。 */
    public string loaderVersion;
    /** Loader.PluginVersion 与 runtimeVersion 一致（不一致时导出会阻断）。 */
    public bool versionsAligned;
    /** 上次依赖包导出使用的打包版本（无记录 = ""，前端回落 runtimeVersion）。 */
    public string lastDepsVersion;
    public List<DepsManifestEntryDto> entries;
}

// ---------- Levels ----------

[Serializable]
public class LevelSummaryDto
{
    public string assetPath;
    public string dataDir;
    public string levelName;
    public string levelNameZH;
    public string gameMode;
    public string sceneName;
    public string sceneAssetPath;
    public bool hasScreenshot;
    /** Asset path of the screenshot texture ("" when none), for the web UI to preview. */
    public string screenshotPath;
    public bool hasScene;
    /** 分组名（显示用覆盖层，data/&lt;level&gt;/group~/group.json；"" = 未分组）。 */
    public string group;
}

[Serializable]
public class LevelListDto
{
    public LevelSummaryDto[] levels;
}

// ---------- Resource usage stats（关卡列表依赖统计：按素材来源库分组去重计数） ----------

[Serializable]
public class LevelLibUsageDto
{
    /** 来源库标识：common01…common04 / common / commonW1…commonW4 / custom（本集 custom_content）/ other（内置或非依赖资产）。 */
    public string library;
    /** 该库被本关直接引用的去重资产数（场景 guid 引用 + LevelInfoSO 菜谱/食材 SO 引用闭包）。 */
    public int distinctAssets;
}

[Serializable]
public class LevelResourceUsageDto
{
    public string assetPath;
    public string sceneName;
    public string levelName;
    public string levelNameZH;
    public LevelLibUsageDto[] libs;
}

[Serializable]
public class SetLibSummaryDto
{
    public string library;
    /** 整集去重资产数（各关并集，跨关共享素材只计一次）。 */
    public int distinctAssets;
    /** 引用了该库的关卡数。 */
    public int levelCount;
}

[Serializable]
public class SetResourceStatsDto
{
    public LevelResourceUsageDto[] levels;
    /** 整集汇总（按库排序）。 */
    public SetLibSummaryDto[] summary;
}

[Serializable]
public class PerPlayerConfigDto
{
    public bool exists;
    public int orderLifeTime;
    public int timeBetweenOrders;
    public int plateReturnTime;
    public float survivalTimeMultiplier;
    public int roundTime;
    public int oneStarScore;
    public int twoStarScore;
    public int threeStarScore;
    public int fourStarScore;
    /** Read-only here; write Horde repair costs through LevelModeConfigDto.hordeConfigs. */
    public int targetRepairCostMax;
    /** Native Campaign sequence. POST null/omitted preserves; [] clears; order and duplicates survive.
     * GET keeps one slot per reference ("" for missing/unrepresentable references; see errors). */
    public string[] scriptedRecipes;
    /** GET-only diagnostics with 1-based entry positions; never silently drop broken references. */
    public string[] scriptedRecipeErrors;
}

[Serializable]
public class LevelModeRecipePhaseDto
{
    public string id;
    public int durationSeconds;
    public string[] recipeGuids;
}

[Serializable]
public class HordeWaveDto
{
    public string id;
    public int intervalSeconds;
    public string[] recipeGuids;
    public string[] enemyGuids;
    public int[] spawnTimes;
    /** Explicit opt-in: count spawn times after the wave-title intro and preserve actual door-head spacing. */
    public bool spawnAfterIntro;
    /** 0: periodic rules; -1: disable this wave; positive: per-bound-door override. */
    public int superEnemyCount;
    /** Optional exclusive per-door schedule; null/empty retains the legacy wave schedule.
     * Each door emits normal (1 recipe), level2 (native 2 recipes), then super (5 recipes).
     * start + index * interval is a lower bound; runtime also spaces actual spawns. */
    public HordeDoorQueueDto[] doorQueues;
}

[Serializable]
public class HordeDoorQueueDto
{
    public string doorPath;
    public int normalCount;
    public int level2Count;
    public int superCount;
    public int intervalSeconds;
    public int startTimeSeconds;
}

[Serializable]
public class HordeSuperConfigDto
{
    public int targetHealth = 300;
    public int repairCost = 450;
    public int recipeCount = 5;
    public float scale = 2f;
    public float targetDamage = 90f;
    public float kitchenDamage = 14f;
}

[Serializable]
public class HordeSuperDoorRuleDto
{
    public string doorPath;
    public int firstWave;
    public int everyNWaves;
    public int count;
    public int intervalSeconds;
}

[Serializable]
public class HordeSmartWaveOverrideDto
{
    public string waveId;
    public int difficultyOffset;
    public bool overrideTiming;
    public int firstSpawnDelaySeconds;
    public int staggerMinSeconds;
    public int staggerMaxSeconds;
    public string authoringHash;
    public string sourceHash;
}

[Serializable]
public class HordeSmartPlayerDto
{
    public int difficulty;
    public HordeSmartWaveOverrideDto[] waves;
}

[Serializable]
public class HordeSmartConfigDto
{
    public int version = 1;
    public int waveCount = 9;
    public int firstSpawnDelaySeconds = 5;
    public int staggerMinSeconds = 2;
    public int staggerMaxSeconds = 5;
    public HordeSmartPlayerDto[] players;
}

[Serializable]
public class HordePlayerConfigDto
{
    public int targetRepairCostMax;
    public HordeWaveDto[] waves;
    public HordeSuperDoorRuleDto[] superDoorRules;
}

[Serializable]
public class LevelModeChangeDto
{
    public string assetPath;
    public string gameMode;
    /** Explicit consent to replace native serving-station visuals/components in this transaction.
     *  Defaults to false. Never converts/removes coin gates, full-game objects or unknown subtypes. */
    public bool convertHordeObjects;
}

[Serializable]
public class LevelModeConfigDto
{
    public string assetPath;
    public string gameMode;
    /** Dynamic only. Web IDs survive in the sidecar; native RecipeListSO assets drive runtime. */
    public LevelModeRecipePhaseDto[] phases;
    /** Horde only: exactly four entries, ordered 1P through 4P, with distinct native graphs. */
    public HordePlayerConfigDto[] hordeConfigs;
    /** Null preserves legacy levels. Enhancement also applies to super doors without rules. */
    public HordeSuperConfigDto hordeSuper;
    /** Authoring-only last-applied smart parameters and compact per-wave provenance. Missing/null stays legacy. */
    public HordeSmartConfigDto hordeSmartConfig;
    public int targetHealth;
    public float targetRepairSpeed;
    public float targetRepairThreshold;
    public int kitchenHealth;
    public int minOrderCount;
    public int maxOrderCount;
    /** Read-only six-entry upstream enemy catalog; never used as the saved spawn list. */
    public IngredientEntryDto[] enemies;
}

[Serializable]
public class AudioConfigDto
{
    public string inLevelMusicGuid;
    public string inLevelMusicId;
    /** 自定义 BGM 文件名（Assets/LevelSets/<set>/data/bgm/ 下，含扩展名），"" = 未使用直引。 */
    public string customMusicFile;
    /** 自定义 BGM 显示名（去扩展名）。 */
    public string customMusicName;
    /** 自定义 BGM 时长（秒）。 */
    public float customMusicSec;
    public string[] ambiences;
    public string[] audioDirectoryGuids;
    public string[] audioDirectoryIds;
    public string onDeathEffectGuid;
    public string onDeathEffectId;
}

[Serializable]
public class CustomMusicEntryDto
{
    public string fileName;
    public string name;
    public long sizeBytes;
    public float lengthSec;
    /** 是否已被该关卡集内至少一个 LevelInfoSO 引用。 */
    public bool used;
}

[Serializable]
public class CustomMusicListDto
{
    public CustomMusicEntryDto[] files;
}

[Serializable]
public class CustomMusicUploadResultDto
{
    public string fileName;
    public string assetPath;
    public string guid;
    public long sizeBytes;
    public float lengthSec;
}

[Serializable]
public class LevelDetailDto
{
    public string levelInfoAssetPath;
    public string levelName;
    public string levelNameZH;
    public string gameMode;
    public int targetHealth;
    public float targetRepairSpeed;
    public float targetRepairThreshold;
    public int kitchenHealth;
    public string[] dynamicRecipeListGuids;
    public int[] dynamicRoundTimes;
    public string sceneName;
    public string sceneAssetPath;
    public bool hasScreenshot;
    /** Asset path of the screenshot texture ("" when none), for the web UI to preview. */
    public string screenshotPath;
    /** 汇总页导出背景图（关卡 data 目录下 summary_bg~/bg.*，Unity 忽略的目录，
     *  不进 AssetBundle）。"" = 未设置。走 /api/level/data-file 读取。 */
    public string summaryBgPath;
    /** 背景图暗色遮罩浓度（0-0.9）。 */
    public float summaryBgDim;
    public int debugRecipeCount;
    public bool disableDynamicParenting;
    public bool enableRespawnBounds;
    public int minOrderCount;
    public int maxOrderCount;
    public int gridHalfSizeX;
    public int gridHalfSizeY;
    public int gridHalfSizeZ;
    public string[] dependencies;
    public PerPlayerConfigDto[] configs;
    public AudioConfigDto audio;
}

[Serializable]
public class LevelCreateDto
{
    public string setName;
    public string levelId;
    public string levelName;
    public string levelNameZH;
    public string gameMode;
}

[Serializable]
public class LevelRenameDto
{
    public string setName;
    /** 旧关卡标识（= data/ 目录名）。 */
    public string levelId;
    /** 旧客户端：新目录名，且在 newSceneName 为空时同时当作新场景名。 */
    public string newLevelId;
    /** 新场景名（场景文件、LevelInfoSO.sceneName、AssetBundle 名 &lt;set&gt;/&lt;场景名&gt;）。
     *  可保留 s_ 前缀。为空时回退为 newLevelId。 */
    public string newSceneName;
}

[Serializable]
public class LevelInfoUpdateDto
{
    public string assetPath;
    public string levelName;
    public string levelNameZH;
    // sceneName 已移除直改入口（不挪文件的直改会导致场景失联），改名统一走 LevelRenameDto。
    public int debugRecipeCount;
    public bool disableDynamicParenting;
    /** Only updateEnableRespawnBounds=true writes this bool; legacy POSTs preserve the stored value. */
    public bool enableRespawnBounds;
    public bool updateEnableRespawnBounds;
    public int minOrderCount;
    public int maxOrderCount;
    public int gridHalfSizeX;
    public int gridHalfSizeY;
    public int gridHalfSizeZ;
    public string[] dependencies;
}

[Serializable]
public class LevelConfigUpdateDto
{
    public string assetPath;
    public PerPlayerConfigDto config_1p;
    public PerPlayerConfigDto config_2p;
    public PerPlayerConfigDto config_3p;
    public PerPlayerConfigDto config_4p;
}

[Serializable]
public class LevelAudioUpdateDto
{
    public string sceneAssetPath;
    public string inLevelMusicGuid;
    /** 自定义 BGM 文件名（data/bgm/ 下，含扩展名）。非空时优先于 inLevelMusicGuid：
     *  inLevelMusic 直引 clip、inLevelMusicSO 置空。 */
    public string customMusicFile;
    public string[] ambiences;
    public string[] audioDirectoryGuids;
    public string onDeathEffectGuid;
}

[Serializable]
public class CustomMusicDeleteDto
{
    public string setName;
    public string fileName;
}

[Serializable]
public class LevelDeleteDto
{
    public string setName;
    public string levelId;
}

[Serializable]
public class LevelDeleteBatchDto
{
    public string setName;
    /** 待删除的关卡 data 目录名列表（≤0 条时拒绝）。 */
    public string[] levelIds;
}

[Serializable]
public class LevelDeletePreviewItemDto
{
    public string levelId;
    public string[] paths;
}

[Serializable]
public class LevelDeletePreviewBatchDto
{
    public LevelDeletePreviewItemDto[] levels;
}

[Serializable]
public class LevelReorderDto
{
    public string setName;
    /** 期望的新顺序（关卡 data 目录名列表，须恰好覆盖该集全部关卡）。 */
    public string[] levelIds;
}

[Serializable]
public class DeathThemeDto
{
    public string sceneAssetPath;
    /** void | water | lava | sky | goo */
    public string theme;
}

[Serializable]
public class KillPlaneBoundsDto
{
    public string sceneAssetPath;
    public float cx;
    public float cz;
    public float sx;
    public float sz;
}

[Serializable]
public class ImageUploadDto
{
    public string setName;
    public string fileName;
    /** Base64-encoded image bytes (no data: prefix). */
    public string base64;
}

[Serializable]
public class ImageUploadResultDto
{
    public string texturePath;
}

[Serializable]
public class ScreenshotUploadDto
{
    /** LevelInfoSO asset path, e.g. Assets/LevelSets/my_set/data/my_level/LevelInfo_my_level.asset */
    public string assetPath;
    public string fileName;
    /** Base64-encoded image bytes (no data: prefix). */
    public string base64;
}

[Serializable]
public class ScreenshotUploadResultDto
{
    public string texturePath;
}

[Serializable]
public class ScreenshotCaptureDto
{
    /** LevelInfoSO asset path; the active Unity scene/camera is captured. */
    public string assetPath;
    public int width;
    public int height;
    public int quality;
}

[Serializable]
public class ScreenshotCaptureResultDto
{
    public string base64;
    public int width;
    public int height;
}

// ---------- 汇总页导出背景图（关卡 data 目录 summary_bg~/） ----------

[Serializable]
public class SummaryBgUploadDto
{
    /** LevelInfoSO asset path. */
    public string assetPath;
    /** 空文件名 = 只改遮罩浓度，不换图。 */
    public string fileName;
    /** Base64-encoded image bytes（可带 data: 前缀）。 */
    public string base64;
    /** 暗色遮罩浓度 0-0.9。 */
    public float dim;
}

[Serializable]
public class SummaryBgResultDto
{
    /** 背景图资源路径（走 /api/level/data-file 读取）；"" = 无。 */
    public string path;
    public float dim;
}

/** summary_bg~/meta.json 的落盘结构。 */
[Serializable]
public class SummaryBgMetaDto
{
    public float dim;
}

// ---------- 菜谱分工配置（关卡 data 目录 assignment~/） ----------

[Serializable]
public class AssignmentResultDto
{
    /** assignment.json 是否存在。 */
    public bool exists;
    /** assignment.json 原文（后端不解析内部结构，前端唯一读写方）；exists=false 时为 ""。 */
    public string json;
}

[Serializable]
public class AssignmentSaveDto
{
    /** LevelInfoSO asset path. */
    public string assetPath;
    /** 完整 assignment.json 文本。 */
    public string json;
}

// ---------- 订单顺序（关卡 data 目录 order_seq~/，4.0.0.18（原 4.7.0）） ----------

/** order_seq.json 结构（后端解析校验 + 烘焙LayoutEditorOrderSequenceBake 消费；
 *  字段名与前端 types.ts LevelOrderSequence 对齐）。 */
[Serializable]
public class OrderSequenceConfigDto
{
    /** 总开关；false/缺文件 = 原版随机出单（场景载体清理）。 */
    public bool enabled;
    /** loop（循环）/ pingpong（钟摆倒序）/ stop（停止出单）。 */
    public string endBehavior;
    /** 组序列（至少 1 组）。 */
    public OrderSequenceGroupDto[] groups;
}

[Serializable]
public class OrderSequenceGroupDto
{
    /** 0 = ordered（按序，recipeGuids 保序可重复）；1 = random（原版防重复随机批）。 */
    public int mode;
    /** random 组抽菜数 N（0 = 整池 = 组内去重菜谱数；N > 池大小时有放回补足）。 */
    public int batchSize;
    /** 组内菜谱 GUID（须属于 CollectAllRecipes 的本关有效菜谱；保留重复与顺序）。 */
    public string[] recipeGuids;
}

[Serializable]
public class OrderSequenceResultDto
{
    /** order_seq.json 是否存在。 */
    public bool exists;
    /** order_seq.json 原文；exists=false 时为 ""。 */
    public string json;
}

[Serializable]
public class OrderSequenceSaveDto
{
    /** LevelInfoSO asset path. */
    public string assetPath;
    /** 完整 order_seq.json 文本。 */
    public string json;
}

// ---------- 工作量推测（关卡 data 目录 workload~/） ----------

[Serializable]
public class WorkloadResultDto
{
    public bool exists;
    public string json;
}

[Serializable]
public class WorkloadSaveDto
{
    public string assetPath;
    public string json;
}

[Serializable]
public class LevelAssetPathDto
{
    /** LevelInfoSO asset path. */
    public string assetPath;
}

// ---------- 汇总页 readme 说明（关卡 data 目录 readme~/） ----------

[Serializable]
public class ReadmeResultDto
{
    /** readme~/readme.json 是否存在。 */
    public bool exists;
    /** readme HTML 原文；exists=false 时为 ""。 */
    public string html;
}

[Serializable]
public class ReadmeSaveDto
{
    /** LevelInfoSO asset path. */
    public string assetPath;
    /** 白名单净化后的 HTML（仅文字排版，无图片/脚本）。 */
    public string html;
}

/** readme~/readme.json 的落盘结构。 */
[Serializable]
public class ReadmeFileDto
{
    public int schemaVersion;
    public string html;
}

// ---------- 关卡分组（关卡 data 目录 group~/，4.0.0.19（原 4.8.0）） ----------

/** group~/group.json 的落盘结构（每关一份，仅存组名）。 */
[Serializable]
public class LevelGroupFileDto
{
    public int schemaVersion;
    public string group;
}

/** 单关分组读回（镜像 ReadmeResultDto）。 */
[Serializable]
public class LevelGroupResultDto
{
    /** group~/group.json 是否存在。 */
    public bool exists;
    /** 分组名（"" = 未分组）；exists=false 时为 ""。 */
    public string group;
}

/** 批量保存请求：一次写入若干关卡的分组（仅变更项）。 */
[Serializable]
public class LevelGroupSaveDto
{
    public string setName;
    public LevelGroupItemDto[] items;
}

[Serializable]
public class LevelGroupItemDto
{
    /** 关卡标识（data 目录名，仅用于错误提示）。 */
    public string levelId;
    /** LevelInfoSO asset path（权威，定位 group~ 目录）。 */
    public string assetPath;
    /** 分组名；"" = 取消分组（删除该关 group~ 目录）。 */
    public string group;
}

[Serializable]
public class AssetPathListDto
{
    public string[] paths;
}

// ---------- Custom Recipe Management ----------

[Serializable]
public class CustomRecipeCategoryDto
{
    public string id;
    public string zh;
    public string en;
}

[Serializable]
public class CustomRecipeSubcategoryDto
{
    public string id;
    public string parent;
    public string zh;
    public string en;
    public int order;
}

[Serializable]
public class CustomRecipeConfigDto
{
    public int uidPrefix;
    public int nextSequence;
    public CustomRecipeCategoryDto[] categories;
    /** 二级分类（分类目录下的子目录），如 Burger大全的 assembly/classic/…/filling。 */
    public CustomRecipeSubcategoryDto[] subcategories;
}

[Serializable]
public class CustomRecipeSummaryDto
{
    public string guid;
    public string id;
    public string assetPath;
    public string recipeName;
    public string nameZh;
    public string nameEn;
    public int uID;
    public int score;
    public string category;
    /** 二级分类 = 分类目录下的子目录名（""=直接放在分类目录下）。
     *  如 Burger大全：assembly / classic / deluxe / mega / breakfast / seafood / veggie / filling。 */
    public string subcategory;
    public string type;
    /** 组装定义子类标记："burger" / "pizza" / ""（普通菜谱）。 */
    public string optionalKind;
    /** 成品汉堡（Composite + 组成含面包），在汉堡工作台编辑。 */
    public bool isFinishedBurger;
    /** Direct composition ids (ingredient ids and/or sub-recipe ids). */
    public string[] compositionIds;
    /** Leaf ingredients, recursively expanded through sub-recipes. */
    public string[] ingredients;
    /** Composition-aware cooking groups for the recipe-card UI ("" when not computable). */
    public RecipeCookingGroupDto[] cookingGroups;
    /** True when score <= 0 (半成品), used for badges and the sub-recipe picker. */
    public bool intermediate;
    /** "core" / "custom" / "dlc02" / "dlc05" / "levelset" — matches recipes.json. */
    public string group;
    public string cookingStepId;
    public string cookingStepIconId;
    public string platingStepId;
    public string mixingIconId;
    public bool hasIcon;
    /** 图标状态："own"（专属图标）/ "generic"（一图多用的占位图，如 commonW2 的
     *  FriedGeneric.png 实为一整颗洋葱、被 26 个资产共用）/ "none"。
     *  前端据此决定是否跳过 /api/custom-recipes/icon 直接走食材图标回退。 */
    public string iconState;
    public bool hasModel;
    /** modelSO（指向游戏 bundle 的模型指针）非空。commonW2 的部分夹心只有它，
     *  此时 hasModel=false 但「确实有模型」，只是网页无法预览。 */
    public bool hasModelSO;
    /** 有可供网页 3D 预览的本地网格（含 model 引用共享 prefab 的情形）。 */
    public bool previewable;
    /** 模型在游戏中的缩放/旋转/位置（应用到 prefab 根节点，运行时直接生效）。 */
    public float modelScale;
    public float modelRotationY;
    public float modelRotationX;
    public float modelRotationZ;
    public float modelPositionX;
    public float modelPositionY;
    public float modelPositionZ;
    /** 模型原点偏移（模型节点 localPosition），旋转/缩放绕偏移后的原点。 */
    public float modelPivotX;
    public float modelPivotY;
    public float modelPivotZ;
    /** Unity 导入后的模型包围盒（含配置变换；minY 为底面高度，用于前端按 Unity 实际尺寸校准缩放/朝向）。 */
    public float boundsMinY;
    public float boundsSizeX;
    public float boundsSizeY;
    public float boundsSizeZ;

    // ---- Sandwich 回显（optionalKind == "sandwich"）----
    public string toastId;
    public string[] fillingIds;
    public string[] sauceIds;
    public int sandwichCapacity;
    public string[] ingredientModelIds;
    public string[] ingredientModelSoIds;
    public string[] sauceInPlateModelIds;
    public string[] sauceOnToastModelIds;
    public string wrongSauceInPlateId;
    public string wrongSauceOnToastId;
}

[Serializable]
public class CustomRecipeEditDto
{
    public string setName;
    public string assetPath;
    public string recipeName;
    public string nameZh;
    public string nameEn;
    public string category;
    public int score;
    public string type;
    public string[] compositionIds;
    public string cookingStepId;
    public string cookingStepIconId;
    public string platingStepId;
    public string mixingIconId;
    public string modelPrefabId;
    public int cookingProgress;
    public int mixingProgress;
    public float modelScale;
    public float modelRotationY;
    public float modelRotationX;
    public float modelRotationZ;
    public float modelPositionX;
    public float modelPositionY;
    public float modelPositionZ;
    public float modelPivotX;
    public float modelPivotY;
    public float modelPivotZ;

    // ---- 可选组装（2026-11 ICustomRecipeOptional / custom sandwich）----
    /** "" = 普通菜谱；"sandwich" = 创建/更新 CustomRecipeOptionalSandwichSO。 */
    public string optionalKind;
    public string toastGuid;
    public string[] fillingGuids;
    public string[] sauceGuids;
    public int ingredientContainerCapacity;
    public string[] ingredientModelSoGuids;
    public string[] ingredientModelGuids;
    public string[] sauceInPlateModelGuids;
    public string[] sauceOnToastModelGuids;
    public string wrongSauceInPlateGuid;
    public string wrongSauceOnToastGuid;
}

[Serializable]
public class CustomRecipeListDto
{
    public CustomRecipeSummaryDto[] recipes;
}

[Serializable]
public class CustomRecipeModelFileListDto
{
    public string[] files;
}

/// <summary>菜谱可预览网格来源：上传约定目录，或 CustomRecipeSO.model 所引用 prefab 的网格源文件所在目录。
///  modelFile = "" 表示没有可供网页预览的本地网格（如只有 modelSO 这种 bundle 指针）。</summary>
[Serializable]
public class CustomRecipeModelSourceDto
{
    public string dirAssetPath;
    public string modelFile;
    public string[] files;
}

/// <summary>内置模板网格（commonW2 自制模型库里的只读 FBX）：
///  「模板网格模式」拷贝其字节到目标菜谱目录并改名，配前端生成的贴图即可零建模做夹心。</summary>
[Serializable]
public class CustomRecipeModelTemplateDto
{
    public string id;
    public string assetPath;
    public bool isDefault;
    public int sizeBytes;
}

[Serializable]
public class CustomRecipeModelTemplateListDto
{
    public CustomRecipeModelTemplateDto[] templates;
}

[Serializable]
public class CustomRecipeUploadFileDto
{
    public string fileName;
    public string base64;
}

[Serializable]
public class CustomRecipeScanDiagDto
{
    public string setName;
    public string recipesDir;
    public bool dirExists;
    public int scannedCount;
    public int loadedCount;
    public string[] fsAssets;
}

/// <summary>菜谱模型/装盘链路诊断结果（只读）。</summary>
[Serializable]
public class CustomRecipeDiagnoseDto
{
    public string assetPath;
    public string error;
    public bool modelDirect;
    public bool modelSOBased;
    public string modelPath;
    public string modelType;
    /** prefab 结构：single-node（旧结构）/ root+child（新结构）/ fbx-direct。 */
    public string modelStructure;
    public int rendererCount;
    public int meshCount;
    public int materialCount;
    /** Unity 导入后的模型世界包围盒（min 与 size，用于判断实际朝向/薄轴）。 */
    public float boundsMinX;
    public float boundsMinY;
    public float boundsMinZ;
    public float boundsSizeX;
    public float boundsSizeY;
    public float boundsSizeZ;
    public int compositionCount;
    public bool cookingStepSet;
    public bool platingStepSet;
    public bool platingPrefabSet;
    public float modelScale;
    public float modelRotationY;
    public float modelRotationX;
    public float modelRotationZ;
    public float modelPositionX;
    public float modelPositionY;
    public float modelPositionZ;
    public float modelPivotX;
    public float modelPivotY;
    public float modelPivotZ;
}

[Serializable]
public class CustomRecipeUploadDto
{
    public string setName;
    public string recipeAssetPath;
    public string fileName;
    public string base64;
    /** 多文件上传（FBX/OBJ + PNG 贴图组合）：第一个模型文件作为主模型，其余为贴图等附属文件。 */
    public CustomRecipeUploadFileDto[] files;
    /** 模板网格模式：files 里没有 .fbx/.obj 时，从内置模板库**拷贝一份 FBX 字节**到本菜谱
     *  models 目录并改名为 &lt;recipeId&gt;.fbx（不拷 .meta，新文件由 Unity 生成全新 guid）。
     *  配合前端贴图编辑器（纯色/上传/画笔）即可零建模做出一个夹心模型。 */
    public bool useTemplateMesh;
    /** 模板网格 id（默认 FriedFishCake = 棱角球肉饼形）。 */
    public string templateMeshId;
}

/// <summary>模型上传结果：成功时附带 Unity 导入后的原始尺寸（不含配置变换），
///  供前端自动按 Unity 实际尺寸校准缩放/位置（three.js 预览尺寸可能与 Unity 不一致）。</summary>
[Serializable]
public class CustomRecipeUploadResultDto
{
    public bool ok;
    public string error;
    public float rawSizeX;
    public float rawSizeY;
    public float rawSizeZ;
    public float rawMinY;
}

[Serializable]
public class CustomRecipeReferenceEntryDto
{
    public string guid;
    public string id;
    /** Source recipe id owning this model ("" for standalone entries). */
    public string recipeId;
    public string nameZh;
    public string nameEn;
    public string assetPath;
}

[Serializable]
public class CustomRecipeReferencesDto
{
    public CustomRecipeReferenceEntryDto[] cookingSteps;
    public CustomRecipeReferenceEntryDto[] platingSteps;
    /** 装盘容器（盘子/杯子等 PlatingSteps 目录资产），运行时映射为 PlatingStepData。 */
    public CustomRecipeReferenceEntryDto[] platingContainers;
    public CustomRecipeReferenceEntryDto[] icons;
    public CustomRecipeReferenceEntryDto[] reusableModels;
    public string[] ingredients;
}

[Serializable]
public class CustomRecipeCategoryDeleteDto
{
    public string setName;
    public string category;
}

[Serializable]
public class CustomRecipeCategoryCreateDto
{
    public string setName;
    public string id;
    public string zh;
    public string en;
}

[Serializable]
public class CustomRecipeCategoryRenameDto
{
    public string setName;
    public string oldId;
    public string newId;
    public string newZh;
    public string newEn;
}

// ==================== Audio export manifest ====================

[Serializable]
public class AudioExportManifestDto
{
    public string generatedAt;
    public AudioExportBgmDto[] bgm;
    public AudioExportSfxDirDto[] sfx;
    public AudioExportAmbienceDto[] ambiences;
}

[Serializable]
public class AudioExportBgmDto
{
    public string guid;
    public string id;
    public string nameZh;
    public string filename;
}

[Serializable]
public class AudioExportSfxDirDto
{
    public string id;
    public string nameZh;
    public AudioExportSfxClipDto[] clips;
}

[Serializable]
public class AudioExportSfxClipDto
{
    public string tag;
    public string type; // "oneshot", "looping", "looping_start", "looping_end"
    public string filename;
}

[Serializable]
public class AudioExportAmbienceDto
{
    public string tag;
    public bool found;
    public string filename;
    public string dirId;
}
