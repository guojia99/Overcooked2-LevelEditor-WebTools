using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using LevelEditorStub;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CustomStub
{
    /// <summary>
    /// CustomStub 运行时入口（新增 stub 组件的统一安装器）。
    ///
    /// 两条安装路径：
    ///  - 游戏侧：OC2LevelRuntimeLoader 在 Assembly.Load(Stub_&lt;set&gt;) 后反射调用
    ///    CustomStub.EntryPoint.Install()；
    ///  - 编辑器 Play：[RuntimeInitializeOnLoadMethod(AfterSceneLoad)] 自动安装
    ///    （Stub_&lt;set&gt; 程序集在编辑器内由 Unity 编译，进入 Play 时触发）。
    ///
    /// 逐关卡清单闸门（v16 / 3.5.0 零介入铁律）：
    ///  - 权威数据 = 导出器逐场景扫描写出的 levels/&lt;set&gt;/stub_levels.txt
    ///    （每行 "&lt;关卡&gt;|&lt;特征,...&gt;"），loader 汇总为 WebManifest 注入；
    ///    本类反射读取（镜像 StubLog→LogFromCrate 桥方向，解决「程序集加载即
    ///    Install」的时序环）。loader 不在场（编辑器 Play）= null = 无约束模式，
    ///    维持探测 + tag 自愈的旧行为。
    ///  - sceneLoaded 按 scene.path 解析 (集,关卡) 查清单：精确命中按清单特征挂载
    ///    （KillPlane 仅 pushable、ticker 子系统轮询各按特征）；**旧版导出集
    ///    （"集|*|legacy" 兼容条目，loader 兼容期 3.5.0≤v&lt;4.0.0 生成）= v3.4
    ///    行为（探测+自愈）——已分发旧集无需重导出**；未命中（官方图/未用
    ///    CustomStub 的 web 关卡/主菜单/世界地图）直接休眠归零——零扫描、零探测、
    ///    零补丁。TickProbe 30 秒探测通道在无约束模式与旧版兼容分支保留。
    ///
    /// 幂等性：多个关卡集各有一份同名程序集（CustomStub.* 类重复定义），用
    /// 哨兵 GameObject（"CustomStub.Runtime"，DontDestroyOnLoad）保证全套
    /// ticker / Harmony 补丁 / 场景自愈只装一次。
    ///
    /// 职责：
    ///  1. Harmony 补丁（触发区占用联机同步 + fallPad 清理，TriggerZoneOccupancySync，
    ///     随核心装；KillPlane 跳过 + 玩家脱离，HarmonyPatches，仅 pushable 特征；
    ///     锅具时间/空气取出/大炮/相机/实体扫描锚点按需）；
    ///  2. HotPot / PushableVoidFall / UtensilTiming（锅具时间）/ TerminalGuard
    ///     （未绑定终端防线）常驻 ticker（各分支按清单特征开关）；
    ///  3. sceneLoaded 场景自愈：按 SpecificPseudoPrefabTag 载体还原组件——
    ///     TimedSwitch| / PushablePot| / SwitchReenable| / WorldMapDressing|
    ///     / UtensilTiming| / TravelatorReverse| / TeleportalExitOnly|
    ///     / CameraOffset|（相机偏移注册+按需补丁；RandomCrate| 统一收编于此）；
    ///     无 tag 通道：动画组成员格子换装（Design/Animated Objects）、初始关闭
    ///     开关闭色（PseudoPrefabSwitchStub.startEnabled）——均在 HealScene 内，
    ///     随逐关卡闸门一并归零。
    /// </summary>
    public static class EntryPoint
    {
        /// <summary>版本金丝雀：真机日志确认 bundle 内 DLL 新鲜度看这一行。
        ///  v2：TimedSwitch 自愈竞态修复（AddComponent 先禁用→Parse→再启用，
        ///  startOn=false 不再被 OnEnable 默认相位吃掉）。
        ///  v3：防御性日志体系（StubLog 统一 [Stub:程序集] 前缀 + GameApi 反射自检
        ///  汇总 + 安装/自愈明细；RandomCrate v6）。
        ///  v4：EntryPoint ticker 降频 + HotPot region 缓存 + UtensilTiming 早停。
        ///  v5：性能优化——4 ticker 合并为 1；FindObjectsOfType 全场景扫描改为
        /// ~1s 缓存/探测（无对应内容的关卡零扫描）；锅具时间 Harmony 补丁按需
        /// 安装 + 前缀快速放行；TimedSwitch 逐帧压相降为相位边界+每 10 帧再压。
        ///  v6：空气候（RandomCrate v8）——HandlePickup 前缀按需安装 +
        /// HasAnyAirPending 快速放行；ResetSceneTickers 挂 RandomCrate.OnSceneChanged。
        ///  v7：相机出发点偏移（CameraAuthoredOffset）——接替 loader v1.7.0 全局补丁
        /// （拖全场景帧率，已移除）；CameraOffset|<x>,<z> tag 自愈时按需安装
        /// GetIdealLocation postfix + s_activeCount 首行快速放行。
        ///  v8：自愈跨程序集去重（2026-09-12 双装配事故：编辑器多关卡集 stub 程序集
        /// 共存，安装权归先到程序集，其 HealObject 的 GetComponent&lt;本程序集类型&gt;
        /// 判不到场景里其它程序集烘焙的同名组件 → 重复挂载 → 可移动火锅双锅叠装、
        /// 食材被两口锅分流；统一按 FullName 判定）+ PushablePot 装配竞态收口
        /// （LoadPotPrefab 耗时期间晚到者复查标记）。
        ///  v9：相机偏移编辑器 Play 也改由 CameraAuthoredOffset 承担（2026-09-12）——
        /// 删除 Assembly-CSharp-Patch/MultiplayerCamera.cs 整文件补丁镜像（违反
        /// 「新功能归 CustomStub」条例），EnsurePatches 不再跳过编辑器。
        ///  v10：触发区占用联机同步 + fallPad 清理（TriggerZoneOccupancySync，
        /// 2026-09-12）——接替 Assembly-CSharp-Patch ServerTriggerZone/ClientTriggerZone
        /// 源码覆盖补丁（同条例移除，文件已还原原版）：OnTriggerEnter/Exit 后缀广播
        /// TriggerZoneMessage（接通原版死通道，联机踏板外观）、基类 ApplyServerEvent
        /// 后缀写 m_occupied、UpdateSynchronising 前缀先正确清理 fallPad 占用列表
        /// （规避原版正序 Remove 跳元素/销毁 collider 抛异常）。
        ///  v11（2.0.0）：统一单程序集 WebCustomStubRuntime（母本搬出 Editor 目录、
        /// 全平台编译，取代每集 Stub_&lt;set&gt; 副本 + GUID 无损迁移）；版本号收敛到
        /// StubVersion.Value 单锚点；关卡级 tag 门控（HealScene 无 web stub tag 时
        /// 跳过安装 ticker/补丁——普通关卡零副作用）；退关运行时状态全量清零。
        ///  v12：ticker 三态门控（2026-09-14 性能审查）——v11 的 tag 门控是
        /// 「一次激活、永不复位」的静态锁，导致 ①同 session 进过一张 web 图后，
        /// 之后所有官方图/世界地图继续跑全套扫描，且 HotPot 会改写官方图灶台的
        /// m_gridIndex.y 与触发盒尺寸；②只放静态 web 火锅（无任何 stub tag）的关卡
        /// 永不激活 → 抬格层/扩触发盒/直驱烹饪全失效 → 静态火锅不加热。
        /// 现改为按场景重评估的 Dormant/Probing/Active 三态：
        ///  - 每次 sceneLoaded 进入 Probing（~30s 窗口，每 2s 只做 1 次单类型扫描）；
        ///  - 扫到 stub tag（HealScene）或探测命中「web 大锅 / 未绑定终端」→ Active；
        ///  - 窗口内无命中 → Dormant（ticker.enabled=false，官方图零开销）。
        /// 哨兵与已装 Harmony 补丁保持常驻（卸载补丁风险大于收益），只切 ticker 开关。
        ///  v13：传送门单向（TeleportalExitOnly，2026-09-15）——游戏侧传送门本就是
        /// 单向（Teleportal.m_exitPortal 唯一方向源），但编辑器无法表达「出口为空」
        /// （宿主/mod 的 LateSetup 对 null exitPortal 无判空即 NRE），出口门的 stub
        /// 保留回指占位、由 TeleportalExitOnly| tag 自愈挂组件在运行时清回 null。
        /// 不挂 ticker（组件自带低频协程），无该 tag 的图零开销。
        ///  v14：可移动火锅装配时机锚定 + 联机实体诊断（2026-09-15 联机 ID 错位事故）。
        /// 根因：实体 ID 是 EntitySerialisationRegistry 按【扫描命中顺序】发放的自增
        /// FIFO，而 LinkAllEntitiesToSynchronisationScripts 每 0.1s yield 一帧、
        /// 逐类型现场 GetComponentsInChildren——PushablePot 在扫描窗口期 Instantiate
        /// 大锅，主客机插入点不同 ⇒ 从该点起全部实体 ID 整体错位 ⇒ 客机完全不能
        /// 操作、双方厨师原地不动、生成物无模型（全程零报错）；单机侧则表现为
        /// 「其中一口锅开局就有汤且丢不进食材」（该锅漏挂同步组件）。
        /// 三件套修复：① EnsurePotAssemblyPatches 给 ScanEntities 打前缀，在发令
        /// 时刻同步装配全部大锅（两机唯一确定性锚点）；② PushablePot 协程加
        /// 「扫描期硬闸」（IsEntityScanActive 时绝不 Instantiate）；③ NetDiagnostics
        /// 在 StartSynchronisation 前缀输出【实体指纹 + 分段指纹 + 逐锅注册自检】，
        /// 主客机两行一比即可判定 ID 是否对齐。
        /// 顺带修好三处常年落空的反射（GameApi.Find 加命名空间候选+兜底扫描）：
        /// ClientSynchroniserBase/ServerSynchroniserBase/Serialisable 命名空间缺失
        /// （=触发区占用联机同步的收发两端补丁从未真正装上）、ContainerCapacityField
        /// 读错组件（汤面重摆从未生效）、IsLocallyControlled 反射了不存在的接口。
        ///  v15（2.4.0）：大炮防线（CannonGuard，2026-09-19 真机事故）——①空炮发射
        /// 拦截：ServerCannon.OnTrigger 前缀（m_loadedObject 为空或玩家已脱离
        /// AttachPoint 即跳过原方法；原版此路径会让 m_flying 永久 true + 客户端
        /// LaunchProjectile(null) NRE，大炮从此拒入）；②按钮占用门控：StubTicker
        /// 按「炮内是否有人」迁移时发 Disable/Reset（走原版 ServerTriggerDisableScript
        /// 网络通道，双端变灰/点亮），空炮不再常亮可按；③SwitchReenable 复查跳过
        /// 大炮按钮 + 烘焙侧不再给 CannonSwitch 烤自动复位（存量场景写回摘除）。
        /// 只认 SetupCannonStub 根的 web 大炮，官方 dlc08/09 图零影响。
        ///  v16（3.5.0 零介入铁律 · 逐关卡清单闸门）：只有「web 导出且实际使用
        /// CustomStub」的关卡才挂载对应监听——权威数据 = 导出器逐场景特征扫描
        /// 写出的 levels/&lt;set&gt;/stub_levels.txt（loader 汇总注入 WebManifest，
        /// 本类反射读取；null=无约束=编辑器 Play 维持旧行为）。清单未命中的场景
        /// （官方图/未用 CustomStub 的 web 关卡/主菜单/世界地图）直接休眠归零：
        /// HealScene/无 tag 扫描（AnimGridMemberSync/SwitchStartVisual）/TickProbe
        /// 探测全部不跑。命中场景按特征挂载：KillPlane 补丁仅 pushable；ticker
        /// 子系统轮询各按特征（HotPot←hotpot|pushable、VoidFall←pushable、
        /// UtensilTiming←timing、TerminalGuard←terminal、CannonGuard←cannon）；
        /// 触发区占用同步 + 联机诊断随核心（清单命中即装）。**兼容期（3.5.0≤
        /// 版本&lt;4.0.0，用户决策）：旧版导出集（如 3.2.1，无 stub_levels.txt）
        /// 由 loader 生成 "集|*|legacy" 兼容条目，本类对其维持 v3.4 行为（探测+
        /// 自愈+特征全开），已分发旧集无需重导出；4.0.0 起严格按清单。**
        /// TickProbe 30 秒探测通道在无约束模式与旧版兼容分支保留（新导出集的
        /// 真机路径不再依赖名字子串探测）。
        ///  v17（3.9.0）：RandomTrigger 随机触发器（信号输入/按钮直连 → 按权重
        /// 随机选一个候选发出；信号名+分隔符+可编程参数值；冷却限流；服务端
        /// 权威掷骰）。纯自治组件（事件驱动 + 可选低频轮询协程），不计入 ticker
        /// 激活票数（TeleportalExitOnly 同款豁免），自愈挂载走 tag
        /// RandomTrigger|I:..|C:..|S:..|N:..|E:..（%,;&gt;|/@ 转义）。
        ///  v19（4.0.0.11（原 4.1.0））：多镜头分屏 SplitScreenCamera（SplitScreen|1 tag 自愈；
        ///  原版镜头屏蔽、按本地厨师数量自动 1/2/3/4 镜头、单目标复用
        ///  MultiplayerCamera 运镜；分屏时忽略 CameraOffset|）。</summary>
        public const string Version = "v19(" + StubVersion.Value + ")";

        private const string SentinelName = "CustomStub.Runtime";
        private const string HarmonyId = "oc2.customstub";

        // Ticker 帧间隔（@60fps 调参集中在此）。
        // 相位偏移（v12）：原实现全部用 frame % N == 0，而 60 能整除 3/4/15/30/60
        // ——每 60 帧 7 个分支在同一帧集中爆发（每秒一次固定尖峰）。改为
        // (frame + 偏移) % N == 0，偏移取互不相同的常数把各分支摊到不同帧上。
        private const int HotPotCookIntervalFrames = 3;
        private const int HotPotCookPhase = 0;
        private const int HotPotMaintenanceIntervalFrames = 30;
        private const int HotPotMaintenancePhase = 7;
        private const int HotPotFlameIntervalFrames = 15;
        private const int HotPotFlamePhase = 2;
        private const int VoidFallIntervalFrames = 4;
        private const int VoidFallPhase = 1;
        private const int UtensilTimingIntervalFrames = 30;
        private const int UtensilTimingPhase = 19;
        private const int TerminalGuardDiscoverIntervalFrames = 60;
        private const int TerminalGuardDiscoverPhase = 29;
        private const int TerminalGuardRefreshIntervalFrames = 30;
        private const int TerminalGuardRefreshPhase = 11;
        private const int CannonGuardDiscoverIntervalFrames = 60;
        private const int CannonGuardDiscoverPhase = 41;
        private const int CannonGuardRefreshIntervalFrames = 30;
        private const int CannonGuardRefreshPhase = 23;
        // 杯盘容量/Glass 碰撞体调校（移植自被禁改的 Plate.Awake 补丁）：容量被
        // Server/ClientIngredientContainer 实时读取，30 帧扫描延迟语义等价。
        private const int PlateCupTuningIntervalFrames = 30;
        private const int PlateCupTuningPhase = 13;
        // 茶杯水槽脏杯模型显隐校正（SinkDirtyPlateVisibility）：30 帧一扫。
        private const int SinkVisibilityIntervalFrames = 30;
        private const int SinkVisibilityPhase = 27;

        private static bool s_installedThisAssembly;
        private static GameObject s_host;

        // ---- ticker 三态门控（v12） ----
        private const int StateDormant = 0;
        private const int StateProbing = 1;
        private const int StateActive = 2;

        /// <summary>无 tag 探测窗口（秒）：宿主/模组的伪 prefab 子物体在 sceneLoaded
        /// 之后才实例化，单次判断会漏，需要一段有界的探测期。</summary>
        private const float ProbeWindowSeconds = 30f;

        /// <summary>探测间隔（秒）：每次只做 1 种类型的 FindObjectsOfType，4 个槽位轮转。
        /// 开局前 ProbeFastCount 次用 ProbeFastSeconds 快速轮转——宿主的伪 prefab 子物体
        /// 在 sceneLoaded 之后才实例化，静态 web 火锅要尽快命中（否则开局若干秒不加热）；
        /// 快速期后放慢到 ProbeSlowSeconds 直到窗口结束。整个探测期的均摊开销远低于
        /// v11 的 7 次全场景扫描/秒。</summary>
        private const float ProbeFastSeconds = 0.5f;
        private const float ProbeSlowSeconds = 2f;
        private const int ProbeFastCount = 8;

        private static int s_state = StateDormant;
        private static float s_probeDeadline;
        private static float s_nextProbeAt;
        private static int s_probeCursor;
        private static StubTicker s_ticker;
        private static bool s_corePatchesInstalled;
        private static bool s_activationLogged;

        // ---- 逐关卡清单闸门（v16 / 3.5.0 零介入铁律） ----
        // 权威数据 = 导出器逐场景扫描写出的 levels/<set>/stub_levels.txt，由 loader
        // 汇总为 WebManifest（"集|关卡|特征,..."）注入；本类经反射读取（loader 先于
        // 本程序集加载，字段在 Install 前已就绪；镜像 StubLog→LogFromCrate 桥方向，
        // 解决「程序集一加载就 Install、来不及先注字段」的时序环）。
        // null = 无约束（编辑器 Play，无 loader）——维持 v12 探测+tag 激活行为。

        private static string[] s_manifest;
        private static bool s_manifestProbed;
        private static bool s_scenePathWarned;
        private static readonly HashSet<string> s_manifestMissReported = new HashSet<string>();
        private static readonly string[] NoFeatures = new string[0];
        /// <summary>当前场景的清单特征（无约束模式恒 null = 全部允许）。</summary>
        private static string[] s_activeFeatures = NoFeatures;

        // ticker 子系统特征闸（RefreshFeatureFlags 缓存，Update 每帧只读 bool）。
        private static bool s_fHotPot;
        private static bool s_fVoidFall;
        private static bool s_fTiming;
        private static bool s_fTerminal;
        private static bool s_fCannon;

        /// <summary>解析（至多一次）loader 注入的 web stub 关卡清单。</summary>
        private static string[] ResolveManifest()
        {
            if (s_manifestProbed)
                return s_manifest;
            s_manifestProbed = true;
            try
            {
                var loaderType = FindLoaderType();
                if (loaderType != null)
                {
                    var f = loaderType.GetField("WebManifest",
                        BindingFlags.Public | BindingFlags.Static);
                    if (f != null)
                        s_manifest = f.GetValue(null) as string[];
                }
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] stub 清单读取失败（回落无约束模式，行为同旧版）: " + ex.Message);
            }
            if (s_manifest == null)
                StubLog.Dbg("[CustomStub] loader 清单不可用（编辑器 Play 或旧版 loader）——无约束模式");
            else if (s_manifest.Length == 0)
                StubLog.Dbg("[CustomStub] loader 清单为空（无 stub 关卡）——运行时将全程零介入");
            return s_manifest;
        }

        private static Type FindLoaderType()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType("OC2LevelRuntimeLoader.LevelRuntimeLoader", false);
                if (t != null)
                    return t;
            }
            return null;
        }

        /// <summary>场景路径 → (集, 关卡)：只认 assets/levelsets/&lt;set&gt;/scenes/&lt;level&gt;.unity
        /// （bundle 场景 = 内部资产路径；编辑器场景同款相对路径，大小写不敏感）。
        /// 解析不出 = 非 web 关卡场景（官方图/主菜单/世界地图）。</summary>
        private static bool ParseSceneLevelPath(string path, out string set, out string level)
        {
            set = null;
            level = null;
            if (string.IsNullOrEmpty(path))
                return false;
            const string marker = "/levelsets/";
            var lower = path.ToLowerInvariant();
            var idx = lower.IndexOf(marker, StringComparison.Ordinal);
            if (idx < 0)
                return false;
            var rest = path.Substring(idx + marker.Length);
            var slash = rest.IndexOf('/');
            if (slash <= 0)
                return false;
            set = rest.Substring(0, slash);
            rest = rest.Substring(slash + 1);
            if (rest.ToLowerInvariant().StartsWith("scenes/", StringComparison.Ordinal))
                rest = rest.Substring("scenes/".Length);
            if (rest.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                rest = rest.Substring(0, rest.Length - ".unity".Length);
            if (rest.Length == 0 || rest.IndexOf('/') >= 0)
                return false; // 关卡名必须是 scenes/ 下单段文件名
            level = rest;
            return true;
        }

        /// <summary>查清单三态。LevelExact：features=该关特征（可为空数组=仅自愈类）；
        /// LevelLegacy：旧版导出集兼容条目 "集|*|legacy"（loader 仅在兼容期
        /// 3.5.0 ≤ 版本 &lt; 4.0.0 生成）——该集按 v3.4 行为探测+自愈，特征全开；
        /// LevelMiss：零介入。条目格式 "集|关卡|特征1,特征2,..."。</summary>
        private const int LevelMiss = 0;
        private const int LevelExact = 1;
        private const int LevelLegacy = 2;

        private static int LookupManifestLevel(string[] manifest, string set, string level, out string[] features)
        {
            features = null;
            var wanted = set + "|" + level + "|";
            var legacy = set + "|*|";
            for (int i = 0; i < manifest.Length; i++)
            {
                var e = manifest[i];
                if (e == null)
                    continue;
                if (e.StartsWith(legacy, StringComparison.OrdinalIgnoreCase))
                    return LevelLegacy;
                if (!e.StartsWith(wanted, StringComparison.OrdinalIgnoreCase))
                    continue;
                var lastBar = e.LastIndexOf('|');
                var csv = lastBar >= 0 ? e.Substring(lastBar + 1) : "";
                var raw = csv.Split(',');
                var feats = new List<string>();
                for (int j = 0; j < raw.Length; j++)
                {
                    var f = raw[j].Trim();
                    if (f.Length > 0)
                        feats.Add(f);
                }
                features = feats.ToArray();
                return LevelExact;
            }
            return LevelMiss;
        }

        /// <summary>当前场景是否具备某特征（无约束模式恒 true）。</summary>
        private static bool HasFeature(string feature)
        {
            var f = s_activeFeatures;
            if (f == null)
                return true;
            for (int i = 0; i < f.Length; i++)
            {
                if (string.Equals(f[i], feature, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>按当前场景特征刷新 ticker 子系统开关（缓存 bool，Update 零分配）。</summary>
        private static void RefreshFeatureFlags()
        {
            // Play has no manifest; selected recipes supply this feature's gate.
            var recipeManager = s_activeFeatures == null
                ? UnityEngine.Object.FindObjectOfType<PseudoPrefabManagerStub>() : null;
            var playInfo = recipeManager == null ? null : recipeManager.levelInfo;
            SushiPrawnCombos.SetSceneActive(HasFeature("web"));
            SaladSauceRuntime.SetSceneActive(s_activeFeatures, playInfo);
            try { UnifiedSaladPlating.ResetForLevel(); }
            catch (Exception e) { StubLog.LogWarn("[CustomStub] 沙拉装盘兼容未启用: " + e.Message); }
            UnifiedHotdogVisuals.SetSceneActive(s_activeFeatures != null && HasFeature("unifiedhotdog"), playInfo);
            MixedBatterCooking.SetSceneActive(HasFeature("mixedbatter") || HasFeature("web") || HasFeature("setupcustom"));
            s_fHotPot = HasFeature("hotpot") || HasFeature("pushable");
            s_fVoidFall = HasFeature("pushable");
            s_fTiming = HasFeature("timing");
            s_fTerminal = HasFeature("terminal");
            s_fCannon = HasFeature("cannon");
        }

        private static string JoinFeatures(string[] features)
        {
            return features != null && features.Length > 0 ? string.Join(",", features) : "无";
        }

        /// <summary>核心激活：安装常驻 Harmony 补丁（一次）并启用 ticker。幂等。
        /// v16：核心组 = 触发区占用同步 + 联机诊断（冷方法/事件驱动）；KillPlane
        /// 拆到 EnsureKillPlanePatches（仅 pushable 特征，按需）。</summary>
        private static void ActivateCore(string reason)
        {
            if (s_state == StateActive)
                return;
            s_state = StateActive;
            if (!s_corePatchesInstalled)
            {
                s_corePatchesInstalled = true;
                InstallTriggerZoneSyncPatches();
            }
            // 联机诊断打点随核心一起装（冷方法，未激活场景因零介入而零影响）
            EnsureNetDiagPatches();
            if (s_fTerminal || AnimPilotFloorDrive.ProbeHasAnimPilotFloor())
                EnsureAnimPilotFloorPatches();
            SetTickerEnabled(true);
            if (!s_activationLogged)
            {
                s_activationLogged = true;
                StubLog.Log("[CustomStub " + Version + "] 核心激活（" + reason + "）"
                    + "：触发区占用同步/联机诊断已装，Stub ticker 已启用（子系统按特征开关）");
            }
            else
            {
                StubLog.Dbg("[CustomStub] 核心激活（" + reason + "）");
            }
        }

        /// <summary>进入探测态（仅无约束模式使用）。本场景若有 stub tag，
        /// 紧随其后的 HealScene 会立即提升为 Active。</summary>
        private static void BeginProbe()
        {
            s_state = StateProbing;
            s_probeDeadline = Time.unscaledTime + ProbeWindowSeconds;
            s_nextProbeAt = 0f;
            s_probeCursor = 0;
            SetTickerEnabled(true);
        }

        /// <summary>休眠：本场景确认不含任何 web stub 内容——ticker 停跑，
        /// 官方图/主菜单/世界地图零开销（哨兵与已装补丁保留）。</summary>
        private static void GoDormant()
        {
            if (s_state == StateDormant)
                return;
            s_state = StateDormant;
            SetTickerEnabled(false);
            StubLog.Dbg("[CustomStub] 本场景无 web stub 内容，ticker 已休眠");
        }

        private static void SetTickerEnabled(bool enabled)
        {
            if (s_ticker == null)
                return;
            if (s_ticker.enabled != enabled)
                s_ticker.enabled = enabled;
        }

    /// <summary>无 tag 通道探测（每次只做 1 次单类型全场景扫描，5 槽轮转）：
    ///  - 槽 0~2：web 大锅（ServerCookingHandler / WokEffects / ContentsCosmetic，
    ///    三者轮转——客机没有 Server* 同步器，只认单一类型会漏判）；
    ///  - 槽 3：未绑定可操控对象的 Terminal（写回降级残留，同样无 tag）；
    ///  - 槽 4：web 大炮（CannonGuard——SetupCannonStub 根，无专属 tag）。
    /// 窗口结束仍无命中 ⇒ Dormant。
    /// v16：真机由 stub_levels.txt 清单权威化（编辑器导出扫描比运行时名字子串
    /// 探测可靠），本通道仅在无约束模式（编辑器 Play）保留。</summary>
        private static void TickProbe()
        {
            var now = Time.unscaledTime;
            if (now < s_nextProbeAt)
                return;
            var cursor = s_probeCursor++;
            s_nextProbeAt = now + (cursor < ProbeFastCount ? ProbeFastSeconds : ProbeSlowSeconds);
            // 5 槽轮转（v15）：0~2 web 大锅（三者轮转——客机没有 Server* 同步器）；
            // 3 未绑定可操控对象的 Terminal；4 web 大炮（CannonGuard，无 tag 通道）。
            var slot = cursor % 5;
            bool hit;
            if (slot < 3)
                hit = HotPot.ProbeHasLargePot(slot);
            else if (slot == 3)
                hit = TerminalGuard.ProbeHasUnboundTerminal();
            else
                hit = CannonGuard.ProbeHasCannon();
            if (hit)
            {
                ActivateCore(slot < 3 ? "探测到 web 大锅（无 tag 通道）"
                    : (slot == 3 ? "探测到未绑定可操控对象的终端" : "探测到 web 大炮"));
                return;
            }
            if (now >= s_probeDeadline)
                GoDormant();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInstall()
        {
            // 统一单程序集 WebCustomStubRuntime：编辑器 Play 与真机同一份程序集，
            // AutoInstall 一律执行（真机 loader 反射再调 Install 冗余但无害，哨兵幂等）。
            StubLog.Dbg("[CustomStub " + Version + "] AutoInstall（编辑器 Play/场景启动自动安装路径）");
            Install();
        }

        /// <summary>安装入口（loader 反射调用；幂等）。返回是否由本次调用完成安装。</summary>
        public static bool Install()
        {
            if (s_installedThisAssembly)
                return false;
            s_installedThisAssembly = true;

            try
            {
                // 跨程序集幂等：另一关卡集的程序集已装过全套（同名类重复定义，
                // 重复装 = 双 ticker + 双 Harmony 前缀）
                var existing = GameObject.Find(SentinelName);
                if (existing != null)
                {
                    StubLog.Log("[CustomStub " + Version + "] 已由其他程序集安装，跳过（sentinel 存在）");
                    return false;
                }

                var host = new GameObject(SentinelName);
                UnityEngine.Object.DontDestroyOnLoad(host);
                host.AddComponent<CustomStubMarker>();
                s_host = host;

                // ticker 随哨兵一次性挂载，但初始禁用——由三态门控（BeginProbe /
                // ActivateCore / GoDormant）逐场景开关，避免反复 AddComponent/Destroy。
                s_ticker = AddTicker<StubTicker>(host, "Stub");
                SetTickerEnabled(false);

                SceneManager.sceneLoaded += OnSceneLoadedHeal;
                // v16：不再无条件探测/自愈当前场景——ProcessScene 按清单闸门决定：
                // 真机（清单可用）启动时当前场景=主菜单 → 休眠归零，待 sceneLoaded
                // 逐关判定；编辑器 Play（无约束）→ 探测态起步，行为同旧版。
                ProcessScene(SceneManager.GetActiveScene());

                // 双 stub 自愈补丁（2026-10-06 真机卡加载事故）：必须在任何 web 关卡
                // 场景加载之前安装（PseudoPrefabManagerStub.Awake 在场景加载窗口内跑）。
                // 目标方法只在 OC2DIYLevel 加载 web 关卡时被调用，官方图零介入。
                EnsureDualStubHealPatches();
                // 脏茶杯合并 + 单只脏杯直接入洗杯水槽：无条件安装（此前只在场景扫到
                // DirtyTeacup| tag 时才装，没放单杯的关卡洗杯台会退回"只手堆叠"的行为）。
                EnsureDirtyTeacupPatches();
                // 堆完整性守卫（2026-10-27 茶杯堆拾取/脏堆渲染崩溃）：无条件安装——
                // 宿主 ServerStack/DirtyPlateStackCosmetics 对失效引用无防护，web 关卡
                // 预览杯的销毁时序必然触发；补丁=宿主入口先剔除失效项，无特征依赖。
                EnsureStackIntegrityPatches();
                // 2026-10-27 同日事故组（移植自被禁改的 Assembly-CSharp-Patch 源码补丁）：
                // 附着站悬空 m_item 清理（21:55 放置即崩）、高亮失效子项/渲染缓存剔除
                // （21:39/21:41 靠近工作台卡死）、杯盘半成品回落（空杯放牛奶/蜂蜜弹回）。
                // 均为宿主级缺陷/玩法修正，无条件安装，失败各自退回原版行为。
                EnsureAttachStationIntegrityPatches();
                EnsureHighlightIntegrityPatches();
                EnsurePlatePortionPatches();
                EnsurePseudoPrefabDispenserSetupPatches();
                // 锅/勺内容物空烹饪步骤守卫（2026-11-12）：宿主 CookedCompositeAssembledNode.IsMatch
                // 对 m_cookingStep=null 无防护（DLC 烹饪步骤未登记时必触发），无条件安装。
                EnsureCookedStepGuardPatch();
                RecipeWidgetTileFollowInstaller.Install();
                // 屏幕点探针（2026-11-08 真机排障，仅 Verbose）：原生
                // "Screen position out of view frustum" 类错误无托管堆栈——
                // 探针把越界相机调用的调用方堆栈报到日志（只观察不拦截）。
                if (StubLog.Verbose)
                    ScreenPointProbe.EnsureInstalled();
                // Dynamically loaded DLLs do not receive Unity's startup callbacks.
                try { SushiPrawnCombos.Install(); }
                catch (Exception e) { StubLog.LogWarn("[CustomStub] 寿司模型补全未启用: " + e.Message); }
                try { UnifiedMealDealTray.Install(); }
                catch (Exception e) { StubLog.LogWarn("[CustomStub] 套餐托盘未启用: " + e.Message); }
                InstallRuntimeModules();
                if (Type.GetType("LevelEditorStub.SetupCustomPrefabStub, LevelEditorStub") == null)
                    StubLog.LogWarn("[CustomStub] 当前 LevelEditorStub.dll 较旧（缺 SetupCustomPrefabStub）——"
                        + "自定义食材/锅具/工作台/分料机的真机字段可能不可用；请使用本轮导出的依赖包。");

                // 反射自检汇总：列出游戏 AppDomain 里未命中的反射目标（直接定位
                // 「反射了游戏侧不存在的类型」类事故）。
                GameApi.DumpReflectionSelfCheck();

                StubLog.Log("[CustomStub " + Version + "] EntryPoint 安装完成"
                    + "（哨兵已就位；逐关卡清单闸门生效，ticker/补丁按特征惰性启停）");
                return true;
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub " + Version + "] 安装异常: " + ex);
                return false;
            }
        }

        /// <summary>上游模块引导（IngredientSplitterRuntime 等，独立 DLL 由 loader 加载）。
        /// 反射调用，缺失时完全跳过（旧依赖包/未启用模块零影响）。</summary>
        private static void InstallRuntimeModules()
        {
            try
            {
                var type = GameApi.Find("IngredientSplitterRuntime.Bootstrap");
                if (type == null)
                {
                    var asms = AppDomain.CurrentDomain.GetAssemblies();
                    for (int i = 0; i < asms.Length && type == null; i++)
                        type = asms[i].GetType("IngredientSplitterRuntime.Bootstrap");
                }
                if (type == null)
                    return;
                var install = type.GetMethod("Install", BindingFlags.Public | BindingFlags.Static);
                if (install != null)
                {
                    install.Invoke(null, null);
                    StubLog.Log("[CustomStub] 已引导运行时模块 IngredientSplitterRuntime");
                }
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 运行时模块引导失败: " + ex.Message);
            }
        }

        /// <summary>逐个挂 ticker 并报明细——某一类 stub 功能整体失效时，从这里
        /// 能看出是「没挂上」还是「挂上但没扫到目标」。</summary>
        private static T AddTicker<T>(GameObject host, string label) where T : Component
        {
            try
            {
                var c = host.AddComponent<T>();
                StubLog.Dbg("[CustomStub] ticker 已挂: " + label);
                return c;
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] ticker 挂载失败 " + label + ": " + ex.Message);
                return null;
            }
        }

        /// <summary>KillPlane 补丁（可移动火锅/落水重生安全网，2026-09-04 事故：
        /// 编辑器 Play 里 HarmonyLib.Harmony 静态构造抛异常 → 前缀缺失 → 玩家挂锅
        /// 落水被宿主原生重生卡死。无前缀时的安全网见 PushableVoidFall.BeginPotFall/
        /// 松手路径的主动脱离）。
        /// v16 起按特征挂载：仅 pushable 特征关卡（清单特征或 PushablePot| tag）
        /// 安装，纯随机箱等关卡不再挂该 detour。幂等；独立 Harmony id。</summary>
        private static bool s_killPlanePatched;
        private static bool s_killPlanePatchFailed;

        internal static void EnsureKillPlanePatches()
        {
            if (s_killPlanePatched || s_killPlanePatchFailed)
                return;
            try
            {
                var target = GameApi.RespawnObjectAddedMethod;
                var prefixMethod = HarmonyPatches.RespawnColliderObjectAddedPrefixMethod;
                if (target == null || prefixMethod == null)
                {
                    s_killPlanePatchFailed = true;
                    StubLog.LogWarn("[CustomStub] KillPlane 反射/前缀缺失，补丁未装（无前缀安全网生效）");
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".killplane");
                harmony.Patch(target, new HarmonyMethod(prefixMethod));
                s_killPlanePatched = true;
                StubLog.Log("[CustomStub] KillPlane 补丁已装（按需·pushable）: "
                    + target.DeclaringType.Name + "." + target.Name);
            }
            catch (Exception ex)
            {
                s_killPlanePatchFailed = true;
                // ex.Message 只有外层一句话（TypeInitializationException 不含真因），
                // 必须打全量（含 InnerException）才能定位（HarmonyLib.Harmony 静态构造
                // 在 Unity 2017.4 编辑器 Mono 上初始化失败，2026-09-04 待查真因）。
                StubLog.LogWarn("[CustomStub] KillPlane 安装失败（可移动火锅落水走无前缀安全网）: " + ex);
            }
            // 锅具时间补丁不在此列：目标方法是宿主「每帧×每锅具」的热方法，
            // 由 EnsureUtensilTimingPatches() 按需触发（场景自愈扫到 UtensilTiming| tag /
            // UtensilTiming.ApplyValues 遇到 burn/over>0）。
        }

        /// <summary>触发区占用联机同步 + fallPad 清理（TriggerZoneOccupancySync）：
        /// 事件驱动（OnTriggerEnter/Exit）+ 基类消息分发后缀（GetType 首行门控）+
        /// UpdateSynchronising 前缀（字段门控），均非重热路径，随装不按需。
        /// 与 KillPlane/锅具时间/相机补丁相互独立——任一失败不影响其他组。</summary>
        private static bool s_triggerZoneSyncPatched;

        private static void InstallTriggerZoneSyncPatches()
        {
            if (s_triggerZoneSyncPatched)
                return;
            try
            {
                var harmony = new Harmony(HarmonyId + ".triggerzone");
                int ok = 0, skip = 0;
                ok += PatchPair(harmony, GameApi.ServerTriggerZoneOnTriggerEnterMethod,
                    null, TriggerZoneOccupancySync.SyncOccupiedPostfixMethod, ref skip);
                ok += PatchPair(harmony, GameApi.ServerTriggerZoneOnTriggerExitMethod,
                    null, TriggerZoneOccupancySync.SyncOccupiedPostfixMethod, ref skip);
                ok += PatchPair(harmony, GameApi.ServerTriggerZoneUpdateSynchronisingMethod,
                    TriggerZoneOccupancySync.FallPadPrunePrefixMethod, null, ref skip);
                ok += PatchPair(harmony, GameApi.ClientApplyServerEventMethod,
                    null, TriggerZoneOccupancySync.ApplyServerEventPostfixMethod, ref skip);
                s_triggerZoneSyncPatched = ok > 0;
                StubLog.Log("[CustomStub] 触发区占用同步补丁: 已装 " + ok + " 个"
                    + (skip > 0 ? "，反射缺失跳过 " + skip + " 个" : ""));
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 触发区占用同步补丁安装失败（踏板联机外观/fallPad 清理退化为原版行为）: " + ex);
            }
            InstallContainerTransferPatches();
        }

        private static bool s_containerTransferPatched;

        private static void InstallContainerTransferPatches()
        {
            if (s_containerTransferPatched)
                return;
            try
            {
                var harmony = new Harmony(HarmonyId + ".containertransfer");
                int ok = 0, skip = 0;
                ok += PatchPair(harmony, GameApi.ServerPlateCanTransferMethod,
                    HarmonyPatches.ServerPlateCanTransferPrefixMethod, null, ref skip);
                ok += PatchPair(harmony, GameApi.ServerPrepCanTransferMethod,
                    HarmonyPatches.ServerPrepCanTransferPrefixMethod, null, ref skip);
                ok += PatchPair(harmony, GameApi.ServerPrepTransferMethod,
                    HarmonyPatches.ServerPrepTransferPrefixMethod, null, ref skip);
                // 上游备餐容器补丁（2+ 已烹饪食材完整转移 + Empty 清空）
                ok += PatchPair(harmony, GameApi.PrepGetOrderDefinitionMethod,
                    HarmonyPatches.PrepGetOrderDefinitionPrefixMethod, null, ref skip);
                ok += PatchPair(harmony, GameApi.ServerPrepHandlePlacementMethod,
                    null, HarmonyPatches.ServerPrepHandlePlacementPostfixMethod, ref skip);
                s_containerTransferPatched = ok > 0;
                ContainerTransferSync.LogTransferPatchState();
                if (ok > 0)
                    StubLog.Log("[CustomStub] 容器转移补丁: 已装 " + ok + " 个（盘子/手持料 → 锅碗，含备餐容器 2+ 食材）");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 容器转移补丁安装失败: " + ex.Message);
            }
        }

        /// <summary>锅具时间补丁（煮糊/过度混合 ≠ 2× 时的阈值接管）：与 KillPlane
        /// 相互独立——任一失败不影响另一组。按需安装（v5 起），幂等；安装后前缀
        /// 自身还有 UtensilTiming.HasAnyActive 静态字段快速放行双保险。</summary>
        private static bool s_utensilTimingPatched;

        /// <summary>双 stub 自愈补丁（2026-10-06 真机卡加载事故）：前缀挂在
        /// OC2DIYLevel.PseudoPrefabManager.ResetAllPseudoPrefabs——在其 AddComponent
        /// 循环前移除「基础 stub + 派生 stub 共存」物体上的基础 stub，否则派生
        /// Setup 强转命中基础 stub 抛 InvalidCastException 中断初始化链（关卡永久
        /// 卡加载；编辑器侧因基础 Setup 空操作而从未暴露）。Install 时无条件安装：
        /// 目标方法只在 web 关卡场景加载（PseudoPrefabManagerStub.Awake）时被调用，
        /// 官方图/主菜单零调用零开销。反射不到目标（OC2DIYLevel 缺失/改名）时
        /// 静默跳过（存量坏包需重导出，不炸宿主）。幂等；独立 Harmony id。</summary>
        private static bool s_dualStubHealPatched;

        private static bool s_dispenserSetupPatched;

        /// <summary>饮料/酱料机等无箱盖组件时跳过宿主 PseudoPrefabDispenser.Setup 的 UV 逻辑。</summary>
        internal static void EnsurePseudoPrefabDispenserSetupPatches()
        {
            if (s_dispenserSetupPatched)
                return;
            try
            {
                var targetType = GameApi.Find("LevelEditor.PseudoPrefabDispenser");
                if (targetType == null)
                {
                    StubLog.Dbg("[CustomStub] PseudoPrefabDispenser.Setup: 未找到类型（跳过）");
                    s_dispenserSetupPatched = true;
                    return;
                }
                var target = targetType.GetMethod("Setup",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null);
                if (target == null)
                {
                    StubLog.Dbg("[CustomStub] PseudoPrefabDispenser.Setup: 未找到方法（跳过）");
                    s_dispenserSetupPatched = true;
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".dispensersetup");
                harmony.Patch(target, new HarmonyMethod(HarmonyPatches.PseudoPrefabDispenserSetupPrefixMethod));
                s_dispenserSetupPatched = true;
                StubLog.Log("[CustomStub] PseudoPrefabDispenser.Setup 前缀已装（饮料/酱料机 NRE 兜底）");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] PseudoPrefabDispenser.Setup 补丁安装失败: " + ex.Message);
            }
        }

        internal static void EnsureDualStubHealPatches()
        {
            if (s_dualStubHealPatched)
                return;
            try
            {
                var targetType = GameApi.Find("OC2DIYLevel.PseudoPrefabManager");
                if (targetType == null)
                {
                    StubLog.Dbg("[CustomStub] 双 stub 自愈: 未找到 OC2DIYLevel.PseudoPrefabManager（跳过）");
                    s_dualStubHealPatched = true;
                    return;
                }
                var target = targetType.GetMethod("ResetAllPseudoPrefabs",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (target == null)
                {
                    StubLog.Dbg("[CustomStub] 双 stub 自愈: 未找到 ResetAllPseudoPrefabs（跳过）");
                    s_dualStubHealPatched = true;
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".dualstubheal");
                harmony.Patch(target, new HarmonyMethod(HarmonyPatches.DualStubHealPrefixMethod));
                s_dualStubHealPatched = true;
                StubLog.Log("[CustomStub] 双 stub 自愈补丁已装: "
                    + targetType.Name + "." + target.Name + "（存量坏包卡加载修复）");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 双 stub 自愈补丁安装失败（存量坏包需重导出）: " + ex.Message);
            }
        }

        internal static void EnsureUtensilTimingPatches()
        {
            if (s_utensilTimingPatched)
                return;
            try
            {
                var harmony = new Harmony(HarmonyId + ".utensiltiming");
                int ok = 0, skip = 0;
                ok += PatchPair(harmony, GameApi.CookingHandlerGetCookedStateMethod,
                    HarmonyPatches.CookingGetCookedStatePrefixMethod, null, ref skip);
                ok += PatchPair(harmony, GameApi.MixingHandlerGetMixedStateMethod,
                    HarmonyPatches.MixingGetMixedStatePrefixMethod, null, ref skip);
                ok += PatchPair(harmony, GameApi.HandlerIsBurningMethod,
                    HarmonyPatches.ServerCookingIsBurningPrefixMethod, null, ref skip);
                ok += PatchPair(harmony, GameApi.ClientCookingIsBurningMethod,
                    HarmonyPatches.ClientCookingIsBurningPrefixMethod, null, ref skip);
                ok += PatchPair(harmony, GameApi.ServerMixingIsOverMixedMethod,
                    HarmonyPatches.ServerMixingIsOverMixedPrefixMethod, null, ref skip);
                ok += PatchPair(harmony, GameApi.ClientMixingIsOverMixedMethod,
                    HarmonyPatches.ClientMixingIsOverMixedPrefixMethod, null, ref skip);
                ok += PatchPair(harmony, GameApi.ServerCookingSetProgressMethod,
                    null, HarmonyPatches.ServerCookingSetProgressPostfixMethod, ref skip);
                ok += PatchPair(harmony, GameApi.ServerMixingSetProgressMethod,
                    null, HarmonyPatches.ServerMixingSetProgressPostfixMethod, ref skip);
                ok += PatchPair(harmony, GameApi.ClientCookingApplyUpdateMethod,
                    null, HarmonyPatches.ClientCookingApplyUpdatePostfixMethod, ref skip);
                ok += PatchPair(harmony, GameApi.ClientMixingApplyUpdateMethod,
                    null, HarmonyPatches.ClientMixingApplyUpdatePostfixMethod, ref skip);
                s_utensilTimingPatched = ok > 0;
                StubLog.Log("[CustomStub] 锅具时间补丁: 已装 " + ok + " 个（按需安装）" + (skip > 0 ? "，反射缺失跳过 " + skip + " 个" : ""));
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 锅具时间补丁安装失败（未配置煮糊/过混的锅具不受影响）: " + ex);
            }
        }

        /// <summary>节点环步数对账补丁（3.6.0 联机偶发丢步修复）：postfix 把
        /// TimedQueue 消息/SetTrigger 执行转发给组根 NodeRingSync 对账（网络突刺
        /// 把两次 BLPress 挤进同一帧会被 Mecanim 单值 Trigger 合并丢步，客户端
        /// 永久差 90°）。消息驱动非热路径、非节点环实体首行早退；与锅具时间
        /// 补丁相互独立——任一失败不影响其他组。按需安装（HealNodeRingSync
        /// 挂到节点环组才触发），幂等。</summary>
        private static bool s_nodeRingAuditPatched;

        internal static void EnsureNodeRingAuditPatches()
        {
            if (s_nodeRingAuditPatched)
                return;
            try
            {
                var harmony = new Harmony(HarmonyId + ".nodering");
                int ok = 0, skip = 0;
                ok += PatchPair(harmony, GameApi.ClientTimedQueueApplyServerEventMethod,
                    null, HarmonyPatches.ClientTimedQueueApplyServerEventPostfixMethod, ref skip);
                ok += PatchPair(harmony, GameApi.ClientTriggerQueueDoEventMethod,
                    null, HarmonyPatches.ClientTriggerQueueDoEventPostfixMethod, ref skip);
                s_nodeRingAuditPatched = ok > 0;
                StubLog.Log("[CustomStub] 节点环对账补丁: 已装 " + ok + " 个（按需安装·联机丢步校正）"
                    + (skip > 0 ? "，反射缺失跳过 " + skip + " 个" : ""));
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 节点环对账补丁安装失败（联机丢步不校正，本体行为不受影响）: " + ex);
            }
        }

        private static int PatchPair(Harmony harmony, MethodInfo target, MethodInfo prefix, MethodInfo postfix, ref int skip)
        {
            if (target == null || (prefix == null && postfix == null))
            {
                skip++;
                return 0;
            }
            try
            {
                if (prefix != null)
                    harmony.Patch(target, new HarmonyMethod(prefix));
                if (postfix != null)
                    harmony.Patch(target, null, new HarmonyMethod(postfix));
                return 1;
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 时间补丁单个绑定失败 " + target.DeclaringType.Name + "." + target.Name + ": " + ex.Message);
                skip++;
                return 0;
            }
        }

        /// <summary>可移动火锅「扫描前预装配」补丁（v14，2026-09-15 联机 ID 错位事故）：
        /// 给 MultiplayerController.ScanEntities 打前缀，在网络实体扫描发令时刻把
        /// 场景里所有大锅【同步】装配完；顺带给 StartSynchronisation 打前缀输出
        /// 实体指纹与逐锅注册自检。两者都是每关一次的冷方法，无热路径开销。
        ///
        /// 为什么必须有：实体 ID 是按扫描命中顺序发放的自增 FIFO，扫描窗口期内
        /// Instantiate 出的对象会插进序列的随机位置——主客机插入点不同就会让
        /// 【从该点起的所有实体 ID 整体错位】，表现为客机完全不能动、双方厨师原地
        /// 不动、生成物没模型，而日志里一条报错都没有（2026-09-15 实测）。
        /// 按需安装（扫到 PushablePot| tag 或 PushablePot.Start），幂等；
        /// 独立 Harmony id，与其它补丁组互不影响。</summary>
        private static bool s_potAssemblyPatched;
        private static bool s_potAssemblyPatchFailed;

        internal static void EnsurePotAssemblyPatches()
        {
            if (s_potAssemblyPatched || s_potAssemblyPatchFailed)
                return;
            try
            {
                var harmony = new Harmony(HarmonyId + ".potassembly");
                int ok = 0, skip = 0;
                ok += PatchPair(harmony, GameApi.ScanEntitiesMethod,
                    HarmonyPatches.MultiplayerScanEntitiesPrefixMethod, null, ref skip);
                s_potAssemblyPatched = ok > 0;
                s_potAssemblyPatchFailed = ok == 0;
                if (ok > 0)
                    StubLog.Log("[CustomStub] 实体扫描锚点补丁: 已装 " + ok + " 个"
                        + (skip > 0 ? "，反射缺失跳过 " + skip + " 个" : "")
                        + "（可移动火锅将在扫描前完成装配）");
                else
                    StubLog.LogWarn("[CustomStub] 实体扫描锚点补丁未装（反射缺失）——"
                        + "可移动火锅退化为协程装配 + 扫描期硬闸，联机请核对实体指纹");
            }
            catch (Exception ex)
            {
                s_potAssemblyPatchFailed = true;
                StubLog.LogWarn("[CustomStub] 实体扫描锚点补丁安装失败（退化为协程装配 + 扫描期硬闸）: " + ex);
            }
            // 诊断补丁与锚点补丁解耦：锚点装不上时更需要诊断日志
            EnsureNetDiagPatches();
        }

        /// <summary>联机诊断补丁（v14）：实体指纹 + 关卡网络时序打点。
        /// 三个目标都是每关一次的冷方法（StartSynchronisation / ClientKitchenLoader
        /// 的 ScannedEntities、StartEntities），无热路径开销。
        /// 随 ActivateCore 安装 = 只有 web stub 关卡才打点，官方图零影响。
        ///
        /// 为什么值得常开：联机 ID 错位这类事故【全程零报错】，此前唯一的线索只有
        /// 玩家口述。有了 `[Net] 实体扫描结果 ... 指纹=XXXXXXXX`，主客机两行一比
        /// 就能当场定性，不必再靠猜。</summary>
        private static bool s_netDiagPatched;
        private static bool s_netDiagPatchFailed;

        internal static void EnsureNetDiagPatches()
        {
            if (s_netDiagPatched || s_netDiagPatchFailed)
                return;
            try
            {
                var harmony = new Harmony(HarmonyId + ".netdiag");
                int ok = 0, skip = 0;
                ok += PatchPair(harmony, GameApi.StartSynchronisationMethod,
                    HarmonyPatches.MultiplayerStartSynchronisationPrefixMethod, null, ref skip);
                ok += PatchPair(harmony, GameApi.KitchenScannedEntitiesMethod,
                    HarmonyPatches.KitchenScannedEntitiesPrefixMethod, null, ref skip);
                ok += PatchPair(harmony, GameApi.KitchenStartEntitiesMethod,
                    HarmonyPatches.KitchenStartEntitiesPrefixMethod, null, ref skip);
                s_netDiagPatched = ok > 0;
                s_netDiagPatchFailed = ok == 0;
                if (ok > 0)
                    StubLog.Log("[CustomStub] 联机诊断补丁: 已装 " + ok + " 个"
                        + (skip > 0 ? "，反射缺失跳过 " + skip + " 个" : "")
                        + "（实体指纹 + 关卡网络时序打点）");
                else
                    StubLog.LogWarn("[CustomStub] 联机诊断补丁全部未装（反射缺失）——联机排障将缺少实体指纹");
            }
            catch (Exception ex)
            {
                s_netDiagPatchFailed = true;
                StubLog.LogWarn("[CustomStub] 联机诊断补丁安装失败（不影响玩法，仅少日志）: " + ex.Message);
            }
        }

        /// <summary>空气取出补丁（ServerPickupItemSpawner.HandlePickup 前缀，见
        /// HarmonyPatches.ServerPickupHandlePickupPrefix）：与 KillPlane/锅具时间补丁
        /// 相互独立。按需安装（首个空气候掷出时由 RandomCrate.SetAirPending 触发），
        /// 幂等；安装后前缀自身还有 RandomCrate.HasAnyAirPending 静态快速放行双保险
        /// ——无空气待取的原版箱子只多一次静态 bool 读取。</summary>
        private static bool s_airPickupPatched;
        private static bool s_airPickupPatchFailed;

        private static bool s_webBackpackPatched;
        private static bool s_webBackpackPatchFailed;

        private static bool s_cookedStepGuardPatched;
        private static bool s_cookedStepGuardFailed;

        /// <summary>锅/勺内容物空烹饪步骤守卫（2026-11-12）：宿主
        /// CookedCompositeAssembledNode.IsMatch 对 m_cookingStep=null 无防护，
        /// DLC 烹饪步骤（火锅 HotPot uID=20069 等）未登记时客户端反序列化必得 null
        /// → IsMatch 空引用（大勺连续取放火锅内容物实证）。守卫只拦截空步骤，
        /// 数据正常时零影响。无条件安装（任何锅具/夹心内容物都可能触发）。</summary>
        internal static void EnsureCookedStepGuardPatch()
        {
            if (s_cookedStepGuardPatched || s_cookedStepGuardFailed)
                return;
            try
            {
                var type = GameApi.CookedCompositeAssembledNodeType;
                var subject = GameApi.AssembledDefinitionNodeType;
                var target = type != null && subject != null
                    ? type.GetMethod("IsMatch",
                        System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.NonPublic
                        | System.Reflection.BindingFlags.Public,
                        null, new[] { subject }, null)
                    : null;
                var prefix = HarmonyPatches.CookedCompositeIsMatchPrefixMethod;
                if (target == null || prefix == null)
                {
                    s_cookedStepGuardFailed = true;
                    StubLog.LogWarn("[CustomStub] 内容物烹饪步骤守卫未安装（找不到 CookedCompositeAssembledNode.IsMatch，type="
                        + (type != null) + " subject=" + (subject != null) + " prefix=" + (prefix != null) + "）");
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".cookedstep");
                harmony.Patch(target, new HarmonyMethod(prefix));
                s_cookedStepGuardPatched = true;
                StubLog.Dbg("[CustomStub] 内容物烹饪步骤守卫已安装");
            }
            catch (Exception ex)
            {
                s_cookedStepGuardFailed = true;
                StubLog.LogWarn("[CustomStub] 内容物烹饪步骤守卫安装失败: " + ex.Message);
            }
        }

        internal static void EnsureWebBackpackPatches()
        {
            if (s_webBackpackPatched || s_webBackpackPatchFailed)
                return;
            try
            {
                var harmony = new Harmony(HarmonyId + ".webbackpack");
                var disp = GameApi.ServerBackpackDispenserHandlePickupMethod;
                var dispPre = HarmonyPatches.ServerBackpackDispenserHandlePickupPrefixMethod;
                var place = GameApi.ServerPlacementHandlePlacementMethod;
                var placePre = HarmonyPatches.ServerPlacementHandlePlacementPrefixMethod;
                var canPlace = GameApi.ServerPlacementContainerType != null
                    ? GameApi.ServerPlacementContainerType.GetMethod("CanHandlePlacement",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                    : null;
                var canPlacePre = HarmonyPatches.ServerPlacementCanHandlePlacementPrefixMethod;

                bool dispOk = disp != null && dispPre != null;
                if (dispOk)
                    harmony.Patch(disp, new HarmonyMethod(dispPre));
                bool placeOk = place != null && placePre != null;
                if (placeOk)
                    harmony.Patch(place, new HarmonyMethod(placePre));
                bool canOk = canPlace != null && canPlacePre != null;
                if (canOk)
                    harmony.Patch(canPlace, new HarmonyMethod(canPlacePre));

                s_webBackpackPatched = true;
                StubLog.Log("[CustomStub] WebBackpack 补丁: 取出前缀=" + dispOk
                    + " 放置前缀=" + placeOk + " 放置判定覆盖=" + canOk
                    + "（任一 false = 对应交互失效，需查反射）");
                if (!dispOk || !placeOk || !canOk)
                    StubLog.LogWarn("[CustomStub] WebBackpack 补丁不全（disp=" + (disp != null)
                        + " place=" + (place != null) + " canPlace=" + (canPlace != null) + "）——对应交互将不可用");
            }
            catch (Exception ex)
            {
                s_webBackpackPatchFailed = true;
                StubLog.LogWarn("[CustomStub] WebBackpack 补丁安装失败: " + ex.Message);
            }
        }

        internal static void EnsureAirPickupPatches()
        {
            if (s_airPickupPatched || s_airPickupPatchFailed)
                return;
            try
            {
                var target = GameApi.ServerPickupHandlePickupMethod;
                var prefixMethod = HarmonyPatches.ServerPickupHandlePickupPrefixMethod;
                if (target == null || prefixMethod == null)
                {
                    s_airPickupPatchFailed = true;
                    StubLog.LogWarn("[CustomStub] ServerPickupItemSpawner.HandlePickup 反射/前缀缺失，"
                        + "空气取出补丁未装（空气箱将退化为取出兜底食材）");
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".airpickup");
                harmony.Patch(target, new HarmonyMethod(prefixMethod));
                s_airPickupPatched = true;
                StubLog.Dbg("[CustomStub] 空气取出补丁已装（按需）: "
                    + target.DeclaringType.Name + "." + target.Name);
            }
            catch (Exception ex)
            {
                s_airPickupPatchFailed = true;
                StubLog.LogWarn("[CustomStub] 空气取出补丁安装失败（空气箱将退化为取出兜底食材）: " + ex);
            }
        }

        /// <summary>热水器接水门禁（ServerPlacementItemSpawner.CanHandlePlacement 前缀 +
        /// HandlePlacement 后缀 + ClientPlacementItemSpawner.ApplyServerEvent 后缀，
        /// 见 HarmonyPatches「热水器接水门禁」节）：目标均为交互触发才走的冷方法，
        /// 无热路径开销。按需安装（HealScene 扫到 Kettle| tag / Kettle 组件时触发），
        /// 幂等；失败仅损失门禁（原版行为 = 随时可接水），独立 Harmony id。</summary>
        private static bool s_kettlePatched;
        private static bool s_kettlePatchFailed;

        internal static void EnsureKettlePatches()
        {
            if (s_kettlePatched || s_kettlePatchFailed)
                return;
            try
            {
                var canHandle = GameApi.ServerPlacementCanHandleMethod;
                var handle = GameApi.ServerPlacementHandleMethod;
                var applyEvent = GameApi.ClientPlacementApplyEventMethod;
                var canPrefix = HarmonyPatches.ServerPlacementCanHandlePrefixMethod;
                var handlePostfix = HarmonyPatches.ServerPlacementHandlePostfixMethod;
                var applyPostfix = HarmonyPatches.ClientPlacementApplyEventPostfixMethod;
                if (canHandle == null || handle == null || applyEvent == null
                    || canPrefix == null || handlePostfix == null || applyPostfix == null)
                {
                    s_kettlePatchFailed = true;
                    StubLog.LogWarn("[CustomStub] PlacementItemSpawner 反射/补丁缺失，热水器门禁未装"
                        + "（can=" + (canHandle != null) + " handle=" + (handle != null)
                        + " apply=" + (applyEvent != null) + "）——退化为随时可接水");
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".kettle");
                harmony.Patch(canHandle, new HarmonyMethod(canPrefix));
                harmony.Patch(handle, null, new HarmonyMethod(handlePostfix));
                harmony.Patch(applyEvent, null, new HarmonyMethod(applyPostfix));
                s_kettlePatched = true;
                StubLog.Dbg("[CustomStub] 热水器门禁补丁已装（按需）: " + canHandle.DeclaringType.Name
                    + ".CanHandlePlacement/HandlePlacement + Client.ApplyServerEvent");
            }
            catch (Exception ex)
            {
                s_kettlePatchFailed = true;
                StubLog.LogWarn("[CustomStub] 热水器门禁补丁安装失败（退化为随时可接水）: " + ex);
            }
        }

        /// <summary>可上菜传送带的「非盘子无效上菜」补丁（ServerPlateStation.OnItemAdded
        /// 前缀，见 HarmonyPatches「可上菜传送带」节）：仅在 ConveyorServe.TransportInProgress
        /// 时接管，普通玩家放置/普通上菜台不受影响。按需安装（ConveyorServe| tag），幂等；
        /// 安装失败时 ConveyorServe.PatchesReady=false，非盘子不再送入上菜台（留在传送带上），
        /// 以免触发宿主 OnItemAdded 的空引用。</summary>
        private static bool s_conveyorServePatched;
        private static bool s_conveyorServePatchFailed;

        internal static void EnsureConveyorServePatches()
        {
            if (s_conveyorServePatched || s_conveyorServePatchFailed)
                return;
            try
            {
                var type = GameApi.Find("ServerPlateStation");
                var prefix = HarmonyPatches.ServerPlateStationItemAddedPrefixMethod;
                if (type == null || prefix == null)
                {
                    s_conveyorServePatchFailed = true;
                    StubLog.LogWarn("[CustomStub] ServerPlateStation 反射/补丁缺失，可上菜传送带非盘子拦截未装");
                    return;
                }
                var target = type.GetMethod("OnItemAdded",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (target == null)
                {
                    s_conveyorServePatchFailed = true;
                    StubLog.LogWarn("[CustomStub] 未找到 ServerPlateStation.OnItemAdded，可上菜传送带非盘子拦截未装");
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".conveyorserve");
                harmony.Patch(target, new HarmonyMethod(prefix));
                s_conveyorServePatched = true;
                ConveyorServe.PatchesReady = true;
                StubLog.Dbg("[CustomStub] 可上菜传送带无效上菜补丁已装（按需）: "
                    + target.DeclaringType.Name + ".OnItemAdded");
            }
            catch (Exception ex)
            {
                s_conveyorServePatchFailed = true;
                StubLog.LogWarn("[CustomStub] 可上菜传送带补丁安装失败（非盘子仍会被消耗，但不断小费）: " + ex);
            }
        }

        /// <summary>脏茶杯合并补丁（ServerDirtyPlateStack.CanHandlePlacement /
        /// HandlePlacement 前缀，见 HarmonyPatches「脏茶杯合并」节）：单个脏茶杯
        /// 放上脏茶杯堆时合并入堆。按需安装（DirtyTeacup| tag），幂等；失败仅损失
        /// 单杯入堆（原版行为 = 单杯放不上堆）。</summary>
        private static bool s_dirtyTeacupPatched;
        private static bool s_dirtyTeacupWarned;
        private static float s_nextDirtyTeacupPatchTry;
        private const float DirtyTeacupPatchRetrySeconds = 5f;

        internal static void EnsureDirtyTeacupPatches()
        {
            if (s_dirtyTeacupPatched)
                return;
            // 安装早期若游戏类型尚未就绪（反射未命中），不要永久放弃：茶杯 sink
            // ticker/HealScene 会周期性再调本方法，5s 一次重试直到成功。
            if (Time.realtimeSinceStartup < s_nextDirtyTeacupPatchTry)
                return;
            s_nextDirtyTeacupPatchTry = Time.realtimeSinceStartup + DirtyTeacupPatchRetrySeconds;
            try
            {
                var t = GameApi.Find("ServerDirtyPlateStack");
                var canHandle = t != null ? t.GetMethod("CanHandlePlacement",
                    BindingFlags.Public | BindingFlags.Instance) : null;
                var handle = t != null ? t.GetMethod("HandlePlacement",
                    BindingFlags.Public | BindingFlags.Instance) : null;
                var canPrefix = HarmonyPatches.DirtyStackCanHandlePrefixMethod;
                var handlePrefix = HarmonyPatches.DirtyStackHandlePrefixMethod;
                if (canHandle == null || handle == null || canPrefix == null || handlePrefix == null)
                {
                    if (!s_dirtyTeacupWarned)
                    {
                        s_dirtyTeacupWarned = true;
                        StubLog.LogWarn("[CustomStub] ServerDirtyPlateStack 反射/补丁缺失，脏茶杯合并未装（5s 后重试）");
                    }
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".dirtyteacup");
                harmony.Patch(canHandle, new HarmonyMethod(canPrefix));
                harmony.Patch(handle, new HarmonyMethod(handlePrefix));
                // 单只脏茶杯直接放入洗杯水槽（CanHandle/Handle 前缀，见
                // HarmonyPatches「单只脏茶杯直接洗」节）。取不到类型时静默跳过。
                var sinkCanPrefix = HarmonyPatches.WashingCanHandlePrefixMethod;
                var sinkHandlePrefix = HarmonyPatches.WashingHandlePrefixMethod;
                var serverWashing = GameApi.Find("ServerWashingStation");
                var clientWashing = GameApi.Find("ClientWashingStation");
                var sinkCan = serverWashing != null ? serverWashing.GetMethod("CanHandlePlacement",
                    BindingFlags.Public | BindingFlags.Instance) : null;
                var sinkHandle = serverWashing != null ? serverWashing.GetMethod("HandlePlacement",
                    BindingFlags.Public | BindingFlags.Instance) : null;
                var clientSinkCan = clientWashing != null ? clientWashing.GetMethod("CanHandlePlacement",
                    BindingFlags.Public | BindingFlags.Instance) : null;
                if (sinkCanPrefix != null && sinkHandlePrefix != null)
                {
                    if (sinkCan != null)
                        harmony.Patch(sinkCan, new HarmonyMethod(sinkCanPrefix));
                    if (sinkHandle != null)
                        harmony.Patch(sinkHandle, new HarmonyMethod(sinkHandlePrefix));
                    if (clientSinkCan != null)
                        harmony.Patch(clientSinkCan, new HarmonyMethod(sinkCanPrefix));
                }
                // 禁止脏茶杯先挂到茶杯水槽台面（AttachStation）：必须整堆进洗涤计数。
                var attachCanPrefix = HarmonyPatches.TeacupAttachCanHandlePrefixMethod;
                var attachHandlePrefix = HarmonyPatches.TeacupAttachHandlePrefixMethod;
                var serverAttach = GameApi.Find("ServerAttachStation");
                var clientAttach = GameApi.Find("ClientAttachStation");
                var attachCan = serverAttach != null ? serverAttach.GetMethod("CanHandlePlacement",
                    BindingFlags.Public | BindingFlags.Instance) : null;
                var attachHandle = serverAttach != null ? serverAttach.GetMethod("HandlePlacement",
                    BindingFlags.Public | BindingFlags.Instance) : null;
                var clientAttachCan = clientAttach != null ? clientAttach.GetMethod("CanHandlePlacement",
                    BindingFlags.Public | BindingFlags.Instance) : null;
                if (attachCanPrefix != null && attachHandlePrefix != null)
                {
                    if (attachCan != null)
                        harmony.Patch(attachCan, new HarmonyMethod(attachCanPrefix));
                    if (clientAttachCan != null)
                        harmony.Patch(clientAttachCan, new HarmonyMethod(attachCanPrefix));
                    if (attachHandle != null)
                        harmony.Patch(attachHandle, new HarmonyMethod(attachHandlePrefix));
                }
                // 玩家放置动作直达茶杯水槽：不依赖目标最终选中哪个放置处理器。
                var controlsHelper = GameApi.Find("PlayerControlsHelper");
                var placePrefix = HarmonyPatches.PlaceHeldItemServerPrefixMethod;
                System.Reflection.MethodInfo placeMethod = null;
                if (controlsHelper != null)
                {
                    var placeMethods = controlsHelper.GetMethods(BindingFlags.Public | BindingFlags.Static);
                    for (int i = 0; i < placeMethods.Length; i++)
                    {
                        if (placeMethods[i].Name == "PlaceHeldItem_Server"
                            && placeMethods[i].GetParameters().Length == 2)
                        {
                            placeMethod = placeMethods[i];
                            break;
                        }
                    }
                }
                if (placeMethod != null && placePrefix != null)
                    harmony.Patch(placeMethod, new HarmonyMethod(placePrefix));
                // 诊断补丁：AddPlates 后打权威计数；客户端 ApplyServerEvent 确认消息送达。
                // 只对茶杯水槽打点（InteractionState 进度消息不记），失败不影响主链路。
                var addPlatesTrace = HarmonyPatches.AddPlatesTracePostfixMethod;
                System.Reflection.MethodInfo addPlatesMethod = null;
                if (serverWashing != null)
                {
                    var srvMethods = serverWashing.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                        | BindingFlags.Instance);
                    for (int i = 0; i < srvMethods.Length; i++)
                    {
                        if (srvMethods[i].Name == "AddPlates" && srvMethods[i].GetParameters().Length == 1)
                        {
                            addPlatesMethod = srvMethods[i];
                            break;
                        }
                    }
                }
                if (addPlatesMethod != null && addPlatesTrace != null)
                    harmony.Patch(addPlatesMethod, null, new HarmonyMethod(addPlatesTrace));
                var clientEventPrefix = HarmonyPatches.ClientWashingEventPrefixMethod;
                System.Reflection.MethodInfo clientEventMethod = null;
                if (clientWashing != null)
                {
                    var cliMethods = clientWashing.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                        | BindingFlags.Instance);
                    for (int i = 0; i < cliMethods.Length; i++)
                    {
                        if (cliMethods[i].Name == "ApplyServerEvent"
                            && cliMethods[i].GetParameters().Length == 1)
                        {
                            clientEventMethod = cliMethods[i];
                            break;
                        }
                    }
                }
                if (clientEventMethod != null && clientEventPrefix != null)
                    harmony.Patch(clientEventMethod, new HarmonyMethod(clientEventPrefix));
                var clientEventPostfix = HarmonyPatches.ClientWashingEventPostfixMethod;
                if (clientEventMethod != null && clientEventPostfix != null)
                    harmony.Patch(clientEventMethod, null, new HarmonyMethod(clientEventPostfix));
#if UNITY_EDITOR
                int scanPatchSkipped = 0;
                PatchPair(harmony, GameApi.ScanEntitiesMethod,
                    TeacupSinkRebuilder.RebuildBeforeEntityScanMethod, null, ref scanPatchSkipped);
                if (scanPatchSkipped > 0)
                    StubLog.LogWarn("[TeacupSinkRebuilder] 无法安装实体扫描前重建补丁");
#endif
                s_dirtyTeacupPatched = true;
                StubLog.Dbg("[CustomStub] 脏茶杯合并 + 单杯入洗杯台补丁已装（按需）");
            }
            catch (Exception ex)
            {
                if (!s_dirtyTeacupWarned)
                {
                    s_dirtyTeacupWarned = true;
                    StubLog.LogWarn("[CustomStub] 脏茶杯合并补丁安装失败（5s 后重试）: " + ex);
                }
            }
        }

        /// <summary>堆完整性守卫（ServerStack.GetSize/InspectTopOfStack/AddToStack/
        /// RemoveFromStack 剔除前缀 + ServerCleanPlateStack.HandlePickup 空堆门禁 +
        /// DirtyPlateStackCosmetics.Update 渲染缓存自愈前缀，见 HarmonyPatches「堆
        /// 完整性守卫」节）：修 2026-10-27 编辑器 Play 拾取杯堆 MissingReferenceException
        /// 与脏堆 SetPropertyBlock 崩溃。无条件安装（宿主缺陷，web 关卡预览杯时序
        /// 必然触发），幂等；失败仅损失守卫（退回原版行为）。</summary>
        private static bool s_stackIntegrityPatched;
        private static bool s_stackIntegrityPatchFailed;

        internal static void EnsureStackIntegrityPatches()
        {
            if (s_stackIntegrityPatched || s_stackIntegrityPatchFailed)
                return;
            try
            {
                var tStack = GameApi.Find("ServerStack");
                var tClean = GameApi.Find("ServerCleanPlateStack");
                var tCos = GameApi.Find("DirtyPlateStackCosmetics");
                var purgePrefix = HarmonyPatches.ServerStackPurgePrefixMethod;
                var pickupGuard = HarmonyPatches.CleanStackHandlePickupGuardPrefixMethod;
                var cosPrefix = HarmonyPatches.DirtyCosmeticsPurgeRenderersPrefixMethod;
                if (tStack == null || tClean == null || purgePrefix == null || pickupGuard == null)
                {
                    s_stackIntegrityPatchFailed = true;
                    StubLog.LogWarn("[CustomStub] ServerStack/ServerCleanPlateStack 反射/补丁缺失，堆完整性守卫未装");
                    return;
                }
                const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var getSize = tStack.GetMethod("GetSize", F);
                var inspectTop = tStack.GetMethod("InspectTopOfStack", F);
                var addTo = tStack.GetMethod("AddToStack", F);
                var removeFrom = tStack.GetMethod("RemoveFromStack", F);
                var handlePickup = tClean.GetMethod("HandlePickup", F);
                if (getSize == null || inspectTop == null || addTo == null || removeFrom == null || handlePickup == null)
                {
                    s_stackIntegrityPatchFailed = true;
                    StubLog.LogWarn("[CustomStub] ServerStack/ServerCleanPlateStack 目标方法反射缺失，堆完整性守卫未装");
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".stackintegrity");
                harmony.Patch(getSize, new HarmonyMethod(purgePrefix));
                harmony.Patch(inspectTop, new HarmonyMethod(purgePrefix));
                harmony.Patch(addTo, new HarmonyMethod(purgePrefix));
                harmony.Patch(removeFrom, new HarmonyMethod(purgePrefix));
                harmony.Patch(handlePickup, new HarmonyMethod(pickupGuard));
                // 脏堆渲染缓存自愈：类型缺失时静默跳过（仅影响脏堆洗进度渐变）。
                if (tCos != null && cosPrefix != null)
                {
                    var cosUpdate = tCos.GetMethod("Update", F);
                    if (cosUpdate != null)
                        harmony.Patch(cosUpdate, new HarmonyMethod(cosPrefix));
                }
                s_stackIntegrityPatched = true;
                StubLog.Dbg("[CustomStub] 堆完整性守卫补丁已装（ServerStack 剔除 + 空堆拾取门禁 + 脏堆渲染自愈）");
            }
            catch (Exception ex)
            {
                s_stackIntegrityPatchFailed = true;
                StubLog.LogWarn("[CustomStub] 堆完整性守卫补丁安装失败（退回原版行为）: " + ex);
            }
        }

        /// <summary>附着站悬空引用守卫（Server/ClientAttachStation 读 m_item 的公共
        /// 入口 + Server 每帧 UpdateSynchronising 统一前缀清理失效引用，见
        /// HarmonyPatches「附着站悬空引用守卫」节）：修 2026-10-27 21:55 放置时
        /// ServerAttachStation.CanHandlePlacement MissingReferenceException
        /// （移植自被禁改的 ServerAttachStation/ClientAttachStation HasLiveItem
        /// 源码补丁）。无条件安装，幂等；失败仅损失守卫（退回原版行为）。</summary>
        private static bool s_attachIntegrityPatched;
        private static bool s_attachIntegrityPatchFailed;

        internal static void EnsureAttachStationIntegrityPatches()
        {
            if (s_attachIntegrityPatched || s_attachIntegrityPatchFailed)
                return;
            try
            {
                var tServer = GameApi.Find("ServerAttachStation");
                var tClient = GameApi.Find("ClientAttachStation");
                var prefix = HarmonyPatches.AttachStationPurgePrefixMethod;
                if (tServer == null || prefix == null)
                {
                    s_attachIntegrityPatchFailed = true;
                    StubLog.LogWarn("[CustomStub] ServerAttachStation 反射/补丁缺失，附着站守卫未装");
                    return;
                }
                const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var harmony = new Harmony(HarmonyId + ".attachintegrity");
                // 服务端：每帧兜底清扫 + 全部读 m_item 的公共入口
                string[] serverTargets = new string[]
                {
                    "UpdateSynchronising",
                    "CanHandlePickup", "HandlePickup",
                    "CanHandlePlacement", "HandlePlacement",
                    "TakeItem", "InspectItem", "HasItem",
                    "CanHandleCatch", "HandleCatch",
                };
                int patchedCount = 0;
                for (int i = 0; i < serverTargets.Length; i++)
                {
                    var m = tServer.GetMethod(serverTargets[i], F);
                    if (m != null)
                    {
                        harmony.Patch(m, new HarmonyMethod(prefix));
                        patchedCount++;
                    }
                }
                if (patchedCount == 0)
                {
                    s_attachIntegrityPatchFailed = true;
                    StubLog.LogWarn("[CustomStub] ServerAttachStation 目标方法全部缺失，附着站守卫未装");
                    return;
                }
                if (tClient != null)
                {
                    string[] clientTargets = new string[]
                    {
                        "ApplyServerEvent", "CanHandlePickup", "CanHandlePlacement",
                        "HasItem", "InspectItem",
                    };
                    for (int i = 0; i < clientTargets.Length; i++)
                    {
                        var m = tClient.GetMethod(clientTargets[i], F);
                        if (m != null)
                        {
                            harmony.Patch(m, new HarmonyMethod(prefix));
                            patchedCount++;
                        }
                    }
                }
                s_attachIntegrityPatched = true;
                StubLog.Dbg("[CustomStub] 附着站悬空引用守卫补丁已装（" + patchedCount + " 个入口）");
            }
            catch (Exception ex)
            {
                s_attachIntegrityPatchFailed = true;
                StubLog.LogWarn("[CustomStub] 附着站守卫补丁安装失败（退回原版行为）: " + ex);
            }
        }

        /// <summary>高亮失效引用守卫（ClientAnticipateInteractionHighlight 的
        /// m_children/m_renderers 失效项「用时剔除」+ m_highlight 假 null 跳过 +
        /// attachment 假 null 拦截，见 HarmonyPatches「高亮失效引用守卫」节）：
        /// 修 2026-10-27 21:39/21:41 靠近工作台 IncrementHighlight 递归进已销毁
        /// 子物体 MissingReferenceException（移植自被禁改的
        /// ClientAnticipateInteractionHighlight 源码补丁）。无条件安装，幂等；
        /// 失败仅损失守卫。</summary>
        private static bool s_highlightIntegrityPatched;
        private static bool s_highlightIntegrityPatchFailed;

        internal static void EnsureHighlightIntegrityPatches()
        {
            if (s_highlightIntegrityPatched || s_highlightIntegrityPatchFailed)
                return;
            try
            {
                var t = GameApi.Find("ClientAnticipateInteractionHighlight");
                var childPurge = HarmonyPatches.AntHighlightChildPurgePrefixMethod;
                var rendererPurge = HarmonyPatches.AntHighlightRenderersPurgePrefixMethod;
                var attachGuard = HarmonyPatches.AntHighlightAttachmentGuardPrefixMethod;
                if (t == null || childPurge == null || rendererPurge == null || attachGuard == null)
                {
                    s_highlightIntegrityPatchFailed = true;
                    StubLog.LogWarn("[CustomStub] ClientAnticipateInteractionHighlight 反射/补丁缺失，高亮守卫未装");
                    return;
                }
                const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var harmony = new Harmony(HarmonyId + ".highlightintegrity");
                int patchedCount = 0;
                string[] childTargets = new string[] { "IncrementHighlight", "DecrementHighlight" };
                for (int i = 0; i < childTargets.Length; i++)
                {
                    var m = t.GetMethod(childTargets[i], F);
                    if (m != null)
                    {
                        harmony.Patch(m, new HarmonyMethod(childPurge));
                        patchedCount++;
                    }
                }
                string[] rendererTargets = new string[] { "Highlight", "Unhighlight", "RebuildHighlightMaterials" };
                for (int i = 0; i < rendererTargets.Length; i++)
                {
                    var m = t.GetMethod(rendererTargets[i], F);
                    if (m != null)
                    {
                        harmony.Patch(m, new HarmonyMethod(rendererPurge));
                        patchedCount++;
                    }
                }
                string[] attachTargets = new string[] { "OnItemAttachmentAdded", "OnItemAttachmentRemoved" };
                for (int i = 0; i < attachTargets.Length; i++)
                {
                    var m = t.GetMethod(attachTargets[i], F);
                    if (m != null)
                    {
                        harmony.Patch(m, new HarmonyMethod(attachGuard));
                        patchedCount++;
                    }
                }
                if (patchedCount == 0)
                {
                    s_highlightIntegrityPatchFailed = true;
                    StubLog.LogWarn("[CustomStub] 高亮目标方法全部缺失，高亮守卫未装");
                    return;
                }
                s_highlightIntegrityPatched = true;
                StubLog.Dbg("[CustomStub] 高亮失效引用守卫补丁已装（" + patchedCount + " 个入口）");
            }
            catch (Exception ex)
            {
                s_highlightIntegrityPatchFailed = true;
                StubLog.LogWarn("[CustomStub] 高亮守卫补丁安装失败（退回原版行为）: " + ex);
            }
        }

        /// <summary>杯盘半成品回落（Plate.CanPlaceOnPlate 前后缀：配方精确匹配失败
        /// 且已发生内容转移时，回落「同 step 配方真子集」判定，见 HarmonyPatches
        /// 「杯盘半成品回落」节与 PlatePartialOrderFallback）：移植自被禁改的
        /// Plate/GameUtils 源码补丁，修「空杯放牛奶/蜂蜜被弹回」。容量=100 与
        /// Glass 碰撞体调校走 PlateCupTuning 周期扫描（StubTicker），不在此处。
        /// 无条件安装，幂等；失败仅损失回落（退回原版严格匹配）。</summary>
        private static bool s_platePortionPatched;
        private static bool s_platePortionPatchFailed;

        internal static void EnsurePlatePortionPatches()
        {
            if (s_platePortionPatched || s_platePortionPatchFailed)
                return;
            try
            {
                var t = GameApi.Find("Plate");
                var pre = HarmonyPatches.CanPlaceOnPlateFallbackPrefixMethod;
                var post = HarmonyPatches.CanPlaceOnPlateFallbackPostfixMethod;
                if (t == null || pre == null || post == null)
                {
                    s_platePortionPatchFailed = true;
                    StubLog.LogWarn("[CustomStub] Plate 反射/补丁缺失，半成品回落未装");
                    return;
                }
                const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var canPlace = t.GetMethod("CanPlaceOnPlate", F);
                if (canPlace == null)
                {
                    s_platePortionPatchFailed = true;
                    StubLog.LogWarn("[CustomStub] Plate.CanPlaceOnPlate 反射缺失，半成品回落未装");
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".plateportion");
                harmony.Patch(canPlace, new HarmonyMethod(pre), new HarmonyMethod(post));
                s_platePortionPatched = true;
                StubLog.Dbg("[CustomStub] 杯盘半成品回落补丁已装（CanPlaceOnPlate 前后缀）");
            }
            catch (Exception ex)
            {
                s_platePortionPatchFailed = true;
                StubLog.LogWarn("[CustomStub] 半成品回落补丁安装失败（退回原版行为）: " + ex);
            }
        }

        /// <summary>大炮空炮发射拦截（ServerCannon.OnTrigger 前缀，v15，见
        /// HarmonyPatches.ServerCannonOnTriggerPrefix / CannonGuard.AllowLaunch）：
        /// 目标是按钮按压/联动触发才走的冷方法，无热路径开销。按需安装
        /// （CannonGuard 发现 web 大炮时触发），幂等；失败仅损失拦截防线
        /// （按钮门控不受影响），独立 Harmony id 与其它补丁组互不影响。</summary>
        private static bool s_cannonPatched;
        private static bool s_cannonPatchFailed;

        private static bool s_animPilotPatched;
        private static bool s_animPilotPatchFailed;

        /// <summary>摇杆遥控地板组：ServerPilotMovement / ClientPilotMovement Harmony
        /// （占格释放、会话前冻结、厨师随动）。按需安装；失败仅损失布局 pilot 修复。</summary>
        internal static void EnsureAnimPilotFloorPatches()
        {
            if (s_animPilotPatched || s_animPilotPatchFailed)
                return;
            try
            {
                var upd = GameApi.PilotUpdateSynchronisingMethod;
                var updPre = HarmonyPatches.ServerPilotMovementUpdatePrefixMethod;
                var updPost = HarmonyPatches.ServerPilotMovementUpdatePostfixMethod;
                if (upd == null || updPre == null || updPost == null)
                {
                    s_animPilotPatchFailed = true;
                    StubLog.LogWarn("[CustomStub] 摇杆地板补丁反射缺失，未装（ServerPilotMovement）");
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".animpilot");
                harmony.Patch(upd, new HarmonyMethod(updPre), new HarmonyMethod(updPost));

                var start = GameApi.PilotStartSynchronisingMethod;
                var startPost = HarmonyPatches.ServerPilotMovementStartPostfixMethod;
                if (start != null && startPost != null)
                    harmony.Patch(start, null, new HarmonyMethod(startPost));

                var assign = GameApi.PilotAssignPlayerMethod;
                var assignPost = HarmonyPatches.ServerPilotMovementAssignPostfixMethod;
                if (assign != null && assignPost != null)
                    harmony.Patch(assign, null, new HarmonyMethod(assignPost));

                var clientAssign = GameApi.ClientPilotAssignAvatarMethod;
                var clientPost = HarmonyPatches.ClientPilotMovementAssignAvatarPostfixMethod;
                if (clientAssign != null && clientPost != null)
                    harmony.Patch(clientAssign, null, new HarmonyMethod(clientPost));

                s_animPilotPatched = true;
                StubLog.Log("[CustomStub] 摇杆遥控地板补丁已装（AnimPilotFloorDrive·驾驶/随动）");
                PatchAnimPilotInteractionHooks(harmony);
            }
            catch (Exception ex)
            {
                s_animPilotPatchFailed = true;
                StubLog.LogWarn("[CustomStub] 摇杆遥控地板补丁安装失败: " + ex);
            }
        }

        /// <summary>摇杆邻近交互补丁（CanInteract / SetInteractionObjects / 按键兜底）。
        /// 与驾驶核心分拆：真机 HarmonyX 对参数名严格，此处失败不拖垮 PilotMovement。</summary>
        private static void PatchAnimPilotInteractionHooks(Harmony harmony)
        {
            try
            {
                var clientCan = GameApi.ClientInteractableCanInteractMethod;
                var clientCanPost = HarmonyPatches.ClientInteractableCanInteractPostfixMethod;
                if (clientCan != null && clientCanPost != null)
                    harmony.Patch(clientCan, null, new HarmonyMethod(clientCanPost));
                var serverCan = GameApi.ServerInteractableCanInteractMethod;
                var serverCanPost = HarmonyPatches.ServerInteractableCanInteractPostfixMethod;
                if (serverCan != null && serverCanPost != null)
                    harmony.Patch(serverCan, null, new HarmonyMethod(serverCanPost));

                var sessionCan = GameApi.ServerSessionInteractableCanInteractMethod;
                var sessionCanPost = HarmonyPatches.ServerSessionInteractableCanInteractPostfixMethod;
                if (sessionCan != null && sessionCanPost != null)
                    harmony.Patch(sessionCan, null, new HarmonyMethod(sessionCanPost));

                var setIo = GameApi.PlayerControlsSetInteractionObjectsMethod;
                var setIoPost = HarmonyPatches.PlayerControlsSetInteractionObjectsPostfixMethod;
                if (setIo != null && setIoPost != null)
                    harmony.Patch(setIo, null, new HarmonyMethod(setIoPost));

                var updInteract = GameApi.ClientPlayerControlsUpdateInteractMethod;
                var updInteractPost = HarmonyPatches.ClientPlayerControlsUpdateInteractPostfixMethod;
                if (updInteract != null && updInteractPost != null)
                    harmony.Patch(updInteract, null, new HarmonyMethod(updInteractPost));

                StubLog.Log("[CustomStub] 摇杆邻近交互补丁已装（AnimPilotJoystick/MemberInteract）");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 摇杆邻近交互补丁安装失败（驾驶补丁仍有效）: " + ex);
            }
        }

        internal static void EnsureCannonPatches()
        {
            if (s_cannonPatched || s_cannonPatchFailed)
                return;
            try
            {
                var target = GameApi.ServerCannonOnTriggerMethod;
                var prefixMethod = HarmonyPatches.ServerCannonOnTriggerPrefixMethod;
                if (target == null || prefixMethod == null)
                {
                    s_cannonPatchFailed = true;
                    StubLog.LogWarn("[CustomStub] ServerCannon.OnTrigger 反射/前缀缺失，"
                        + "空炮发射拦截未装（真机空炮发射仍会拒入软锁）");
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".cannon");
                harmony.Patch(target, new HarmonyMethod(prefixMethod));
                s_cannonPatched = true;
                StubLog.Log("[CustomStub] 大炮空炮发射拦截补丁已装（按需）: "
                    + target.DeclaringType.Name + "." + target.Name);
            }
            catch (Exception ex)
            {
                s_cannonPatchFailed = true;
                StubLog.LogWarn("[CustomStub] 大炮空炮发射拦截补丁安装失败: " + ex);
            }
        }

        private static bool s_orderSequencePatched;

        /// <summary>订单顺序补丁（4.0.0.18（原 4.7.0））：RoundData.GetNextRecipe 前缀接管出单
        /// 序列。按需安装（场景激活 OrderSequenceDirector 成功才装），幂等；
        /// 前缀首行静态放行（Director.Active=false 零开销），安装失败 = 原版随机。</summary>
        internal static void EnsureOrderSequencePatches()
        {
            if (s_orderSequencePatched)
                return;
            try
            {
                var target = GameApi.RoundDataGetNextRecipeMethod;
                var prefixMethod = HarmonyPatches.RoundDataGetNextRecipePrefixMethod;
                if (target == null || prefixMethod == null)
                {
                    StubLog.LogWarn("[CustomStub] RoundData.GetNextRecipe 反射/前缀缺失，"
                        + "订单顺序接管未装（维持原版随机出单）");
                    return;
                }
                var harmony = new Harmony(HarmonyId + ".orderseq");
                harmony.Patch(target, new HarmonyMethod(prefixMethod));
                s_orderSequencePatched = true;
                StubLog.Log("[CustomStub] 订单顺序补丁已装（按需）: "
                    + target.DeclaringType.Name + "." + target.Name);
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 订单顺序补丁安装失败（维持原版随机出单）: " + ex);
            }
        }

        private static void OnSceneLoadedHeal(Scene scene, LoadSceneMode mode)
        {
            s_tickWarned.Clear();
            // 附加场景加载（UI/覆盖层等）不重估闸门——防止关卡中途被非 stub 附加
            // 场景误休眠；除非附加加载的本身就是清单命中（精确或旧版兼容）的场景。
            if (mode == LoadSceneMode.Additive)
            {
                var manifest = ResolveManifest();
                string set, level;
                string[] feats;
                if (manifest != null && ParseSceneLevelPath(scene.path, out set, out level)
                    && LookupManifestLevel(manifest, set, level, out feats) != LevelMiss)
                    ProcessScene(scene);
                return;
            }
            ProcessScene(scene);
        }

        /// <summary>逐场景处理入口（sceneLoaded 与 Install 首跑共用）。
        /// v16 逐关卡清单闸门：
        ///  - 无约束模式（清单不可用 = 编辑器 Play / 旧版 loader）：维持 v12 行为
        ///    ——探测态起步，HealScene 扫到 stub tag 立即激活，~30s 无命中休眠；
        ///  - 清单模式（真机）：scene.path 解析 (集,关卡) 查 stub_levels 清单——
        ///    精确命中按清单特征挂载（KillPlane 仅 pushable、ticker 子系统各按特征）；
        ///    旧版导出集（"集|*|legacy" 兼容条目，loader 兼容期 &lt;4.0.0 生成）=
        ///    v3.4 行为（探测+自愈+特征全开）；未命中（官方图/旧集*/未用 CustomStub
        ///    的 web 关卡/主菜单/世界地图）一切监听归零（仅保留 ResetSceneTickers
        ///    纯托管清场，防跨场景引用泄漏，零场景查询）。
        /// 这条是「玩过 web 图后官方图仍被扫描/灶台被改写」的根治点（v12 修复的
        /// 强化版：官方图连 30s 探测窗口都不再有）。*旧集在兼容期内走 legacy 分支；
        /// 4.0.0 后 loader 不再生成兼容条目，旧集同样归零（需重新导出）。</summary>
        private static void ProcessScene(Scene scene)
        {
            PlatePartialOrderFallback.ResetForLevel();
            SushiPrawnCombos.OnSceneChanged(scene);
            PastaOriginalModels.OnSceneChanged(scene);
            HordeOrderUIRuntime.OnSceneChanged();
            // Clear before HealScene: it activates the next scene's baked config.
            HordeSuperRuntime.OnSceneChanged();
            var manifest = ResolveManifest();
            if (manifest == null)
            {
                // 无约束模式：特征全开（null = HasFeature 恒 true）
                s_activeFeatures = null;
                RefreshFeatureFlags();
                BeginProbe();
                HealScene(scene);
                ResetSceneTickers();
                OrderSequenceDirector.ActivateFromScene();
                return;
            }

            string set, level;
            if (!ParseSceneLevelPath(scene.path, out set, out level))
            {
                if (!s_scenePathWarned)
                {
                    s_scenePathWarned = true;
                    StubLog.Dbg("[CustomStub] 场景路径非 levelsets（官方图/菜单/世界地图，零介入）: "
                        + scene.name + " path=" + scene.path);
                }
                s_activeFeatures = NoFeatures;
                RefreshFeatureFlags();
                GoDormant();
                ResetSceneTickers();
                return;
            }

            string[] features;
            var lookup = LookupManifestLevel(manifest, set, level, out features);
            if (lookup == LevelMiss)
            {
                // 诊断：清单未命中＝该关不适用 stub 运行时（未导出特征/导出器漏项/
                // 关卡不在清单）。Info 只报一次，正常关卡不受影响；出现「进图卡加载」
                // 时先看这一行，确认是不是「本关该有 stub 但清单漏了」。
                var missKey = set + "/" + level;
                if (s_manifestMissReported.Add(missKey))
                    StubLog.Log("[CustomStub] 关卡未命中 stub 清单，零介入: " + missKey
                        + "（该关未导出 stub 特征，或导出器漏扫；如本关应有自定义玩法请重新导出该集）");
                StubLog.Dbg("[CustomStub] 关卡未命中 stub 清单，零介入: " + set + "/" + level);
                s_activeFeatures = NoFeatures;
                RefreshFeatureFlags();
                GoDormant();
                ResetSceneTickers();
                return;
            }
            if (lookup == LevelLegacy)
            {
                // 兼容期（<4.0.0）：旧版导出集维持 v3.4 行为——探测态起步 + tag 自愈，
                // 特征全开（旧集无逐关卡清单，无从按特征挂载）。
                StubLog.Dbg("[CustomStub] 旧版导出集（兼容模式，探测+自愈）: " + set + "/" + level);
                s_activeFeatures = null;
                RefreshFeatureFlags();
                BeginProbe();
                HealScene(scene);
                ResetSceneTickers();
                OrderSequenceDirector.ActivateFromScene();
                return;
            }

            s_activeFeatures = features;
            RefreshFeatureFlags();
            ActivateCore("stub 清单命中 " + set + "/" + level + " 特征=" + JoinFeatures(features));
            if (s_fVoidFall)
                EnsureKillPlanePatches();
            if (s_fTerminal || AnimPilotFloorDrive.ProbeHasAnimPilotFloor())
                EnsureAnimPilotFloorPatches();
            HealScene(scene);
            ResetSceneTickers();
            OrderSequenceDirector.ActivateFromScene();
        }

        private static void ResetSceneTickers()
        {
            HotPot.OnSceneChanged();
            PushableVoidFall.OnSceneChanged();
            PushablePot.OnSceneChanged();
            UtensilTiming.OnSceneChanged();
            TerminalGuard.OnSceneChanged();
            CannonGuard.OnSceneChanged();
            RandomCrate.OnSceneChanged();
            WebBackpackStorage.OnSceneChanged();
            RatHeist.OnSceneChanged();
            UpstreamPseudoHeal.OnSceneChanged();
            NetDiagnostics.OnSceneChanged();
            ScreenPointProbe.OnSceneChanged();
            OrderSequenceDirector.OnSceneChanged();
        }

        private static bool s_hordeUIEditorWarning;

        // Add temporary UI markers to the Play copy of an authored scene.
        // The optional editor assembly is absent from distributed runtimes.
        private static void PrepareHordeOrderUIForEditorPlay(Scene scene)
        {
            if (!Application.isEditor || !Application.isPlaying) return;
            try
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var type = assembly.GetType("LayoutEditorHordeOrderUIBake", false);
                    if (type == null) continue;
                    var prepare = type.GetMethod("PrepareSceneForPlay", BindingFlags.Public | BindingFlags.Static);
                    if (prepare != null) prepare.Invoke(null, new object[] { scene });
                    return;
                }
            }
            catch (System.Threading.ThreadAbortException) { throw; }
            catch (Exception ex)
            {
                if (s_hordeUIEditorWarning) return;
                s_hordeUIEditorWarning = true;
                StubLog.LogWarn("[HordeOrderUI] Editor Play preparation failed: " + ex.Message);
            }
        }

        /// <summary>场景自愈：按 tag 载体补挂缺失组件并还原参数（组件为权威，
        /// 已存在的不动）。</summary>
        internal static void HealScene(Scene scene)
        {
            if (!scene.isLoaded)
                return;
            try
            {
                PrepareHordeOrderUIForEditorPlay(scene);
                if (HasFeature("web"))
                    PastaOriginalModels.PrepareForScene(scene);
                if (HasFeature("hordeui")) HordeOrderUIRuntime.RegisterScene(scene);
                // 相机偏移注册表随场景清场：清掉上一场注册（本场景若配置相机，下方
                // 扫描会重新注册）。不挂 ResetSceneTickers——该链在 HealScene 之后
                // 跑，会把刚注册的相机清掉。
                CameraAuthoredOffset.OnSceneChanged();
                SplitScreenCamera.OnSceneChanged();
                UpstreamPseudoHeal.OnSceneChanged();
                if (HasFeature("hordesuper"))
                    HordeSuperRuntime.Activate(scene);
                var tags = UnityEngine.Object.FindObjectsOfType<SpecificPseudoPrefabTag>();
                var stubTags = 0;
                var tickerTags = 0;
                var healed = 0;
                var alreadyOk = 0;
                var sawUtensilTiming = false;
                var sawPushablePot = false;
                var sawWebBackpack = false;
                for (int i = 0; i < tags.Length; i++)
                {
                    var tag = tags[i];
                    if (tag == null || string.IsNullOrEmpty(tag.prefabTag))
                        continue;
                    if (!IsStubTag(tag.prefabTag))
                        continue; // 普通伪 prefab 的载体 tag 与 stub 无关，不计入汇总
                    stubTags++;
                    // 传送门单向是「自带低频协程、不用 ticker」的自治组件：不计入
                    // 激活票数，否则只放单向门的关卡会白跑全套 HotPot/VoidFall 扫描
                    // （v12 三态门控的同一条性能约定）。RandomTrigger 同款豁免
                    //（事件驱动 + 可选低频轮询，零 ticker 零补丁）。订单顺序
                    // OrderSeq| 同款（纯数据组件 + 按需冷补丁，激活走
                    // ProcessScene 末尾 ActivateFromScene，不经 ticker）。
                    if (!tag.prefabTag.StartsWith(TeleportalExitOnly.TagPrefix, StringComparison.Ordinal)
                        && !tag.prefabTag.StartsWith(RandomTrigger.TagPrefix, StringComparison.Ordinal)
                        && !tag.prefabTag.StartsWith(SwitchTint.TagPrefix, StringComparison.Ordinal)
                        && !tag.prefabTag.StartsWith(SplitScreenCamera.TagPrefix, StringComparison.Ordinal)
                        && !tag.prefabTag.StartsWith(HordeOrderUIRuntime.TagPrefix, StringComparison.Ordinal)
                        && !tag.prefabTag.StartsWith(OrderSequenceSettings.TagPrefix, StringComparison.Ordinal))
                        tickerTags++;
                    if (tag.prefabTag.StartsWith(UtensilTimingConfig.TagPrefix, StringComparison.Ordinal))
                        sawUtensilTiming = true;
                    if (tag.prefabTag.StartsWith(PushablePot.TagPrefix, StringComparison.Ordinal))
                        sawPushablePot = true;
                    if (tag.prefabTag.StartsWith(WebBackpackStorage.TagPrefix, StringComparison.Ordinal))
                        sawWebBackpack = true;
                    try
                    {
                        var before = CountStubComponents(tag.gameObject);
                        HealObject(tag.gameObject, tag.prefabTag);
                        if (CountStubComponents(tag.gameObject) > before)
                            healed++;
                        else
                            alreadyOk++;
                    }
                    catch (Exception ex)
                    {
                        StubLog.LogWarn("[CustomStub] 自愈单对象失败 " + tag.gameObject.name + ": " + ex.Message);
                    }
                }
                // 锅具时间补丁按需安装：扫到 UtensilTiming| tag 才 patch 宿主热方法
                if (sawUtensilTiming)
                {
                    EnsureUtensilTimingPatches();
                    UtensilTiming.Tick();
                }
                // 实体扫描锚点 + KillPlane 按需安装：本场景有可移动火锅才 patch
                // （v14 锚点；v16 KillPlane 拆出核心组，pushable 关卡专属）。
                // 时序上安全——HealScene 跑在 sceneLoaded，而 ScanEntities 要等
                // ClientKitchenLoader 收到 GameState.ScanNetworkEntities（更晚）。
                if (sawPushablePot)
                {
                    EnsurePotAssemblyPatches();
                    EnsureKillPlanePatches();
                }
                if (sawWebBackpack)
                {
                    EnsurePotAssemblyPatches();
                    EnsureWebBackpackPatches();
                    // 落水清空（穿戴者/背包本体 KillPlane）依赖同组前缀
                    EnsureKillPlanePatches();
                }
                // 关卡级门控（无约束模式的主通道；清单模式下此处恒已 Active）：
                // 本场景确实用到需要 ticker 的 web stub 才激活核心 ticker/补丁组。
                if (tickerTags > 0)
                    ActivateCore("扫到 web stub tag × " + tickerTags);
                // 动画组 + 摇杆组成员格子换装器：Design/Animated Objects 与
                // Design/Pilot Objects 下各组直系成员补挂 AnimGridMemberSync（零配置、
                // 免 tag；编辑器烘焙件在场则跳过）。真机 Missing Script 须运行时补挂。
                HealAnimGridMembers();
                // fade 淡入淡出驱动器（4.0.0.15（原 4.3.0））：动画组成员补挂 FadeDriver（幂等、
                // 惰性——alpha 恒 1 零开销；fade clip 绑定其字段才生效）。真机
                // 场景序列化件是 Missing Script，运行时补挂（AnimGridMemberSync
                // 同模式；运行时无法枚举曲线绑定，故不判定全挂）。
                HealFadeDrivers();
                // 节点环步数对账校正器（3.6.0 联机丢步修复）：Design/Animated Objects
                // 组根补挂 NodeRingSync（免 tag，组件内按 BLPress 参数判定是否节点环）。
                HealNodeRingSync();
                // 分 P 道具重生守卫（3.10.0）：场景含 Design/PartSlots 才安装
                // CanRespawnOnStation 后缀——锅/盘/脏盘叠/灭火器重生不选非在场
                // slot 站台（旧 P 道具跨 P 携带到下一 P 的空闲站台，而非重生回
                // 沉没/停泊站台）。免 tag，普通关卡 s_sceneHasSlots=0 首行放行。
                var hasPartSlots = GameObject.Find("Design/PartSlots") != null;
                PartSlotRespawnGuard.OnSceneChanged(hasPartSlots);
                if (hasPartSlots)
                    PartSlotRespawnGuard.EnsurePatches();
                // 初始关闭开关开局关闭色（v3.4.0）：真机烘焙件是 Missing Script，
                // 按 PseudoPrefabSwitchStub.startEnabled 扫描补挂（stub 组件随
                // 场景序列化，sceneLoaded 时已在；child 实例化由组件内协程等待）。
                HealSwitchStartVisuals();
                var pilotMarkers = AnimPilotFloorDrive.HealPilotFloorMarkersInScene();
                if (pilotMarkers > 0)
                    StubLog.Log("[CustomStub] 自愈 AnimPilotFloorMarker × " + pilotMarkers
                        + "（摇杆遥控地板组）");
                if (AnimPilotFloorDrive.ProbeHasAnimPilotFloor())
                    EnsureAnimPilotFloorPatches();
                // 上游 PseudoPrefab 新标签（TriggerOnChild/Bellows/cobble）与
                // DestroyComponentOfChildStub：游戏侧没有 LevelEditor.PseudoPrefab，
                // 由运行时重放最小行为；无对应标签时仅一次 FindObjectsOfType。
                if (HasFeature("upstreampseudo") || HasFeature("destroychild"))
                    UpstreamPseudoHeal.Apply(scene);
                if (HasFeature("setupcustom"))
                    CustomSetupRuntime.Apply(scene);
                if (stubTags > 0)
                {
                    // 汇总：只在有 stub tag 的场景打（普通场景不打，避免刷屏）
                    StubLog.Log("[CustomStub] 场景自愈汇总 [" + scene.name + "]: stub tag " + stubTags
                        + " 个，补挂 " + healed + " 个，已就位/非本类 " + alreadyOk + " 个");
                }
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 场景自愈失败 [" + scene.name + "]: " + ex.Message);
            }
        }

        /// <summary>本类负责自愈的 tag 前缀（统一单程序集后 RandomCrate| 亦收编于此，
        /// 不再由 loader 自愈）。</summary>
        private static bool IsStubTag(string prefabTag)
        {
            return prefabTag.StartsWith(RandomCrate.TagPrefix, StringComparison.Ordinal)
                || prefabTag.StartsWith(HordeOrderUIRuntime.TagPrefix, StringComparison.Ordinal)
                || prefabTag.StartsWith(TimedCookingSwitch.TagPrefix, StringComparison.Ordinal)
                || prefabTag.StartsWith(PushablePot.TagPrefix, StringComparison.Ordinal)
                || prefabTag.StartsWith(SwitchReenable.TagPrefix, StringComparison.Ordinal)
                || prefabTag.StartsWith(WorldMapDressing.TagPrefix, StringComparison.Ordinal)
                || prefabTag.StartsWith(UtensilTimingConfig.TagPrefix, StringComparison.Ordinal)
                || prefabTag.StartsWith(CameraAuthoredOffset.TagPrefix, StringComparison.Ordinal)
                || prefabTag.StartsWith(SplitScreenCamera.TagPrefix, StringComparison.Ordinal)
                || prefabTag.StartsWith(TravelatorReverser.TagPrefix, StringComparison.Ordinal)
                || prefabTag.StartsWith(TeleportalExitOnly.TagPrefix, StringComparison.Ordinal)
                 || prefabTag.StartsWith(RatHeist.TagPrefix, StringComparison.Ordinal)
                 || prefabTag.StartsWith(ConveyorDirectionSync.TagPrefix, StringComparison.Ordinal)
                 || prefabTag.StartsWith(ConveyorServe.TagPrefix, StringComparison.Ordinal)
                 || prefabTag.StartsWith("BLRelay|", StringComparison.Ordinal)
                 || prefabTag.StartsWith(CoaxialButtonGroup.TagPrefix, StringComparison.Ordinal)
                 || prefabTag.StartsWith(RandomTrigger.TagPrefix, StringComparison.Ordinal)
                || prefabTag.StartsWith(ButtonSpeedControl.TagPrefix, StringComparison.Ordinal)
                || prefabTag.StartsWith(ButtonSpawnerBatch.TagPrefix, StringComparison.Ordinal)
                 || prefabTag.StartsWith(WebBackpackStorage.TagPrefix, StringComparison.Ordinal)
                 || prefabTag.StartsWith(WebKillerGhost.TagPrefix, StringComparison.Ordinal)
                  || prefabTag.StartsWith(Kettle.TagPrefix, StringComparison.Ordinal)
                  || prefabTag.StartsWith(DirtyTeacupMergeWatcher.TagPrefix, StringComparison.Ordinal)
                  || prefabTag.StartsWith(SwitchTint.TagPrefix, StringComparison.Ordinal)
                  || prefabTag.StartsWith(OrderSequenceSettings.TagPrefix, StringComparison.Ordinal);
        }

        /// <summary>统计对象上 CustomStub 命名空间组件数（自愈前后对比用）。</summary>
        private static int CountStubComponents(GameObject go)
        {
            var count = 0;
            foreach (var c in go.GetComponents<Component>())
            {
                if (c != null && c.GetType().Namespace == "CustomStub")
                    count++;
            }
            return count;
        }

        /// <summary>对象上是否已有任一程序集的同名 CustomStub 组件。编辑器里多个
        /// 关卡集 stub 程序集共存（Stub_a/Stub_b 同名类不同类型）：安装权归先到程序集，
        /// 其 HealObject 用 GetComponent&lt;本程序集类型&gt; 判不到场景里其它程序集
        /// 烘焙的同名组件 → 重复挂载（2026-09-12 可移动火锅双锅叠装事故）。
        /// 按 GetType().FullName 判定，跨程序集幂等。</summary>
        private static bool HasStubComponentNamed(GameObject go, string className)
        {
            if (go == null)
                return false;
            var full = "CustomStub." + className;
            var comps = go.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
            {
                var c = comps[i];
                if (c != null && c.GetType().FullName == full)
                    return true;
            }
            return false;
        }

        private static void HealObject(GameObject go, string prefabTag)
        {
            if (prefabTag.StartsWith(HordeOrderUIRuntime.TagPrefix, StringComparison.Ordinal))
            {
                if (HasFeature("hordeui")) HordeOrderUIRuntime.RegisterFromTag(go);
                return;
            }
            if (prefabTag.StartsWith(RandomCrate.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "RandomCrate"))
                    return;
                HealRandomCrate(go, prefabTag);
                return;
            }
            if (prefabTag.StartsWith(WebBackpackStorage.TagPrefix, StringComparison.Ordinal))
            {
                HealWebBackpack(go, prefabTag);
                return;
            }
            if (prefabTag.StartsWith(WebKillerGhost.TagPrefix, StringComparison.Ordinal))
            {
                HealWebKillerGhost(go, prefabTag);
                return;
            }
            if (prefabTag.StartsWith(OrderSequenceSettings.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "OrderSequenceSettings"))
                    return;
                // 纯数据组件（无生命周期逻辑），tag 可无损重建（uID 全标量编码）；
                // disabled→Parse→enable 仍是统一竞态范式
                var seq = go.AddComponent<OrderSequenceSettings>();
                seq.enabled = false;
                ParseOrderSeq(prefabTag.Substring(OrderSequenceSettings.TagPrefix.Length), seq);
                seq.enabled = true;
                StubLog.Dbg("[CustomStub] 自愈 OrderSequenceSettings: " + go.name);
                return;
            }
            if (prefabTag.StartsWith(TimedCookingSwitch.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "TimedCookingSwitch"))
                    return;
                // 竞态修复（2026-09-07 真机日志实证）：AddComponent 在 active 物体上会
                // 同帧执行 OnEnable——TimedCookingSwitch.OnEnable 以【默认值】固化
                // m_phaseOn 并立即开火，之后 Parse 补写的 m_startOn 无法回滚相位
                // （现象：startOn=false 配置开局仍为开启）。统一先禁用、写完配置再
                // 启用，让 OnEnable 以最终配置启动。
                var sw = go.AddComponent<TimedCookingSwitch>();
                sw.enabled = false;
                ParseTimedSwitch(prefabTag.Substring(TimedCookingSwitch.TagPrefix.Length), sw);
                sw.enabled = true;
                StubLog.Dbg("[CustomStub] 自愈 TimedSwitch: " + go.name);
            }
            else if (prefabTag.StartsWith(PushablePot.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "PushablePot"))
                    return;
                var pot = go.AddComponent<PushablePot>();
                ParsePushablePot(prefabTag.Substring(PushablePot.TagPrefix.Length), pot);
                StubLog.Dbg("[CustomStub] 自愈 PushablePot: " + go.name);
            }
            else if (prefabTag.StartsWith(SwitchReenable.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "SwitchReenable"))
                    return;
                var re = go.AddComponent<SwitchReenable>();
                ParseSwitchReenable(prefabTag.Substring(SwitchReenable.TagPrefix.Length), re);
                StubLog.Dbg("[CustomStub] 自愈 SwitchReenable: " + go.name);
            }
            else if (prefabTag.StartsWith(WorldMapDressing.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "WorldMapDressing"))
                    return;
                go.AddComponent<WorldMapDressing>();
                StubLog.Dbg("[CustomStub] 自愈 WorldMapDressing: " + go.name);
            }
            else if (prefabTag.StartsWith(UtensilTimingConfig.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "UtensilTimingConfig"))
                    return;
                var cfg = go.AddComponent<UtensilTimingConfig>();
                ParseUtensilTiming(prefabTag.Substring(UtensilTimingConfig.TagPrefix.Length), cfg);
                StubLog.Dbg("[CustomStub] 自愈 UtensilTimingConfig: " + go.name);
            }
            else if (prefabTag.StartsWith(TravelatorReverser.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "TravelatorReverser"))
                    return;
                // AddComponent 竞态修复同 TimedSwitch：OnEnable 以默认值固化初始相位，
                // 统一先禁用、Parse 写完配置再启用。
                var rev = go.AddComponent<TravelatorReverser>();
                rev.enabled = false;
                ParseTravelatorReverse(prefabTag.Substring(TravelatorReverser.TagPrefix.Length), rev);
                rev.enabled = true;
                StubLog.Dbg("[CustomStub] 自愈 TravelatorReverse: " + go.name);
            }
            else if (prefabTag.StartsWith(TeleportalExitOnly.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "TeleportalExitOnly"))
                    return;
                // AddComponent 竞态同 TimedSwitch/TravelatorReverse：OnEnable 会以默认值
                // 立刻启动压制协程，先禁用、Parse 写完配置再启用（m_enabled=0 的
                // 「配置保留但不生效」才不会被默认 true 吃掉）。
                var exitOnly = go.AddComponent<TeleportalExitOnly>();
                exitOnly.enabled = false;
                ParseTeleportalExitOnly(prefabTag.Substring(TeleportalExitOnly.TagPrefix.Length), exitOnly);
                exitOnly.enabled = true;
                StubLog.Dbg("[CustomStub] 自愈 TeleportalExitOnly: " + go.name);
            }
            else if (prefabTag.StartsWith(RatHeist.TagPrefix, StringComparison.Ordinal))
            {
                EnsurePotAssemblyPatches();
                if (HasStubComponentNamed(go, "RatHeist"))
                    return;
                // 老鼠状态机在 Start 协程里自行等待同步，OnEnable 无副作用，无需
                // 先禁用再启用。
                var rat = go.AddComponent<RatHeist>();
                ParseRatHeist(prefabTag.Substring(RatHeist.TagPrefix.Length), rat);
                StubLog.Dbg("[CustomStub] 自愈 RatHeist: " + go.name);
            }
            else if (prefabTag.StartsWith(ConveyorDirectionSync.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "ConveyorDirectionSync"))
                    return;
                var sync = go.AddComponent<ConveyorDirectionSync>();
                sync.enabled = false;
                sync.m_enabled = true;
                sync.enabled = true;
                StubLog.Dbg("[CustomStub] 自愈 ConveyorDirectionSync: " + go.name);
            }
            else if (prefabTag.StartsWith(ConveyorServe.TagPrefix, StringComparison.Ordinal))
            {
                // ConveyorServe| / ConveyorServe|dir（无 payload；dir 同时补方向同步组件）。
                EnsureConveyorServePatches();
                if (!HasStubComponentNamed(go, "ConveyorServe"))
                {
                    var serve = go.AddComponent<ConveyorServe>();
                    serve.enabled = false;
                    serve.m_enabled = true;
                    serve.enabled = true;
                }
                if (prefabTag.StartsWith("ConveyorServe|dir", StringComparison.Ordinal)
                    && !HasStubComponentNamed(go, "ConveyorDirectionSync"))
                {
                    var dirSync = go.AddComponent<ConveyorDirectionSync>();
                    dirSync.enabled = false;
                    dirSync.m_enabled = true;
                    dirSync.enabled = true;
                }
                StubLog.Dbg("[CustomStub] 自愈 ConveyorServe: " + go.name);
            }
            else if (prefabTag.StartsWith("BLRelay|", StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "ButtonLogicRelay"))
                    return; // 编辑器烘活的组件在场（编辑器 Play）；真机烘焙件为
                            // Missing Script（GetType 非 CustomStub.*），下方补挂。
                HealButtonLogicRelay(go, prefabTag);
            }
            else if (prefabTag.StartsWith(CoaxialButtonGroup.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "CoaxialButtonGroup"))
                    return; // 同上：编辑器烘活组件在场则跳过，真机 Missing Script 补挂。
                HealCoaxialButtonGroup(go, prefabTag);
            }
            else if (prefabTag.StartsWith(RandomTrigger.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "RandomTrigger"))
                    return; // 同上：编辑器烘活组件在场则跳过，真机 Missing Script 补挂。
                HealRandomTrigger(go, prefabTag);
            }
            else if (prefabTag.StartsWith(ButtonSpeedControl.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "ButtonSpeedControl"))
                    return; // 同上：编辑器烘活组件在场则跳过，真机 Missing Script 补挂。
                HealButtonSpeedControl(go, prefabTag);
            }
            else if (prefabTag.StartsWith(ButtonSpawnerBatch.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "ButtonSpawnerBatch"))
                    return; // 同上：编辑器烘活组件在场则跳过，真机 Missing Script 补挂。
                HealButtonSpawnerBatch(go, prefabTag);
            }
            else if (prefabTag.StartsWith(Kettle.TagPrefix, StringComparison.Ordinal))
            {
                // Kettle|（无 payload；配置权威在组件字段，prefab 默认值即自愈值）。
                // 门禁补丁随首个热水器按需安装。
                EnsureKettlePatches();
                if (HasStubComponentNamed(go, "Kettle"))
                    return;
                go.AddComponent<Kettle>();
                StubLog.Dbg("[CustomStub] 自愈 Kettle: " + go.name + " v" + Kettle.Version);
            }
            else if (prefabTag.StartsWith(DirtyTeacupMergeWatcher.TagPrefix, StringComparison.Ordinal))
            {
                // DirtyTeacup|（无 payload）：合并补丁按需安装；watcher 组件
                // prefab 已内嵌（编辑器），真机 Missing Script 时补挂。
                EnsureDirtyTeacupPatches();
                if (HasStubComponentNamed(go, "DirtyTeacupMergeWatcher"))
                    return;
                go.AddComponent<DirtyTeacupMergeWatcher>();
                StubLog.Dbg("[CustomStub] 自愈 DirtyTeacupMergeWatcher: " + go.name
                    + "（Start 时从已加载脏茶杯堆资产恢复 m_stackPrefab）");
            }
            else if (prefabTag.StartsWith(SwitchTint.TagPrefix, StringComparison.Ordinal))
            {
                if (HasStubComponentNamed(go, "SwitchTint"))
                    return;
                var tint = go.AddComponent<SwitchTint>();
                tint.enabled = false;
                ParseSwitchTint(prefabTag, tint);
                tint.enabled = true;
                StubLog.Dbg("[CustomStub] 自愈 SwitchTint: " + go.name
                    + "（目标 " + tint.m_targetPath + "｜未按下 " + tint.m_idleColor
                    + "｜按下 " + tint.m_pressedColor + "）");
            }
            else if (prefabTag.StartsWith(CameraAuthoredOffset.TagPrefix, StringComparison.Ordinal))
            {
                // CameraOffset|<x>,<z>（invariant 浮点 = 相机根节点摆放位世界 XZ，
                // tag payload 即权威通道）。不挂组件：注册进静态表 + 按需装补丁即可。
                var payload = prefabTag.Substring(CameraAuthoredOffset.TagPrefix.Length);
                var parts = payload.Split(',');
                if (parts.Length < 2)
                {
                    StubLog.LogWarn("[CustomStub] CameraOffset tag 格式非法（应为 CameraOffset|<x>,<z>）: "
                        + go.name);
                    return;
                }
                CameraAuthoredOffset.RegisterFromTag(go,
                    ParseFloat(parts[0], 0f), ParseFloat(parts[1], 0f));
            }
            else if (prefabTag.StartsWith(SplitScreenCamera.TagPrefix, StringComparison.Ordinal))
            {
                // 多镜头分屏：不挂组件，登记相机根并启动分屏驱动。
                SplitScreenCamera.ActivateFromTag(go, prefabTag);
            }
        }

        /// <summary>SwitchTint|T:&lt;目标路径&gt;|I:&lt;未按下色&gt;|P:&lt;按下色&gt;
        /// （%,;&gt;| 做 %XX 转义；颜色段空 = 该状态不染色）。</summary>
        private static void ParseSwitchTint(string prefabTag, SwitchTint tint)
        {
            try
            {
                var parts = prefabTag.Split('|');
                string t = null, i = null, p = null;
                for (int k = 1; k < parts.Length; k++)
                {
                    var seg = parts[k];
                    if (seg.StartsWith("T:", StringComparison.Ordinal)) t = seg.Substring(2);
                    else if (seg.StartsWith("I:", StringComparison.Ordinal)) i = seg.Substring(2);
                    else if (seg.StartsWith("P:", StringComparison.Ordinal)) p = seg.Substring(2);
                }
                tint.m_targetPath = UnescTag(t ?? "");
                tint.m_idleColor = UnescTag(i ?? "");
                tint.m_pressedColor = UnescTag(p ?? "");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] SwitchTint tag 解析失败 " + prefabTag + ": " + ex.Message);
            }
        }

        /// <summary>与 PilotGroupBakery.WalkBoxName 一致；摇杆组 rig 行走面非玩法成员。</summary>
        private const string PilotFloorWalkBoxName = "PilotFloor";

        /// <summary>动画组 / 摇杆组成员补挂 AnimGridMemberSync（Static→DynamicGridLocation
        /// 换装，占格随组移动）。幂等（按组件名判重，编辑器烘焙件优先）。</summary>
        private static void HealAnimGridMembers()
        {
            try
            {
                int animatedHealed = HealAnimGridMembersUnder("Design/Animated Objects", null);
                if (animatedHealed > 0)
                    StubLog.Log("[CustomStub] 自愈 AnimGridMemberSync × " + animatedHealed +
                        "（Animated Objects，占格将随移动跟随）");
                int pilotHealed = HealAnimGridMembersUnder("Design/Pilot Objects",
                    IsPilotFloorRigMember);
                if (pilotHealed > 0)
                    StubLog.Log("[CustomStub] 自愈 AnimGridMemberSync × " + pilotHealed +
                        "（Pilot Objects，摇杆地板成员占格将随移动跟随）");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] AnimGridMemberSync 扫描失败: " + ex.Message);
            }
        }

        private static bool IsPilotFloorRigMember(Transform member)
        {
            return member != null && member.name == PilotFloorWalkBoxName;
        }

        /// <summary>fade 淡入淡出驱动器补挂（4.0.0.15（原 4.3.0））：Design/Animated Objects 下
        /// 各组直系成员挂 FadeDriver（幂等按组件名判重；FadeDriver 惰性——无
        /// fade 曲线绑定的成员 alpha 恒 1，Update 零开销）。</summary>
        private static void HealFadeDrivers()
        {
            try
            {
                var container = GameObject.Find("Design/Animated Objects");
                if (container == null)
                    return;
                int healed = 0;
                var containerTr = container.transform;
                for (int g = 0; g < containerTr.childCount; g++)
                {
                    var groupRoot = containerTr.GetChild(g);
                    for (int m = 0; m < groupRoot.childCount; m++)
                    {
                        var member = groupRoot.GetChild(m);
                        if (HasStubComponentNamed(member.gameObject, "FadeDriver"))
                            continue;
                        member.gameObject.AddComponent<FadeDriver>();
                        healed++;
                    }
                }
                if (healed > 0)
                    StubLog.Log("[CustomStub] 自愈 FadeDriver × " + healed +
                        "（fade 淡入淡出驱动，无 fade 事件的成员零开销）");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] FadeDriver 扫描失败: " + ex.Message);
            }
        }

        /// <summary>组根容器下直系成员 wrapper 补挂 AnimGridMemberSync；skipMember 为 true 时跳过。</summary>
        private static int HealAnimGridMembersUnder(string designChildPath,
            Func<Transform, bool> skipMember)
        {
            var container = GameObject.Find(designChildPath);
            if (container == null)
                return 0;
            int healed = 0;
            var containerTr = container.transform;
            for (int g = 0; g < containerTr.childCount; g++)
            {
                var groupRoot = containerTr.GetChild(g);
                for (int m = 0; m < groupRoot.childCount; m++)
                {
                    var member = groupRoot.GetChild(m);
                    if (skipMember != null && skipMember(member))
                        continue;
                    if (HasStubComponentNamed(member.gameObject, "AnimGridMemberSync"))
                        continue;
                    member.gameObject.AddComponent<AnimGridMemberSync>();
                    healed++;
                }
            }
            return healed;
        }

        /// <summary>节点环步数对账校正器补挂（3.6.0 联机偶发丢步修复）：Design/
        /// Animated Objects 下有 Animator 的组根挂 NodeRingSync——组件内按
        /// controller 参数表是否含 BLPress 判定节点环（非节点环自禁用零开销），
        /// 免 tag 载体（判定信号由烘焙器 AnimGroupBakery 保证：BLPress 参数
        /// 只加给 press 节点环）。特征闸遵循 3.5.0 零介入铁律：仅按钮动画/
        /// 传送带类关卡挂载（无约束模式恒通过）。挂到即触发对账补丁安装。</summary>
        private static void HealNodeRingSync()
        {
            if (!(HasFeature("blrelay") || HasFeature("animgrid") || HasFeature("conveyor")))
                return;
            try
            {
                var animatedRoot = GameObject.Find("Design/Animated Objects");
                if (animatedRoot == null)
                    return;
                int healed = 0;
                for (int g = 0; g < animatedRoot.transform.childCount; g++)
                {
                    var groupRoot = animatedRoot.transform.GetChild(g);
                    var go = groupRoot.gameObject;
                    if (go.GetComponent<Animator>() == null)
                        continue;
                    if (HasStubComponentNamed(go, "NodeRingSync"))
                        continue;
                    go.AddComponent<NodeRingSync>();
                    healed++;
                }
                if (healed > 0)
                {
                    StubLog.Log("[CustomStub] 自愈 NodeRingSync × " + healed +
                        "（联机节点环步数对账·丢步瞬跳校正）");
                    EnsureNodeRingAuditPatches();
                }
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] NodeRingSync 扫描失败: " + ex.Message);
            }
        }

        /// <summary>初始关闭开关及专用机器按钮补挂 SwitchStartVisual。
        /// 真机场景里编辑器烘焙的本组件是 Missing Script 死件；权威数据 = 同物体
        /// PseudoPrefabSwitchStub.startEnabled（LevelEditorStub 随包分发，可直接
        /// 扫描）——无 tag 载体。编辑器 Play 侧烘焙组件在场则跳过。</summary>
        private static void HealSwitchStartVisuals()
        {
            try
            {
                var stubs = UnityEngine.Object.FindObjectsOfType<LevelEditorStub.PseudoPrefabSwitchStub>();
                int healed = 0;
                foreach (var stub in stubs)
                {
                    if (stub == null || (stub.startEnabled && !SwitchStartVisual.IsMachineButton(stub))) continue;
                    var go = stub.gameObject;
                    if (go == null || HasStubComponentNamed(go, "SwitchStartVisual")) continue;
                    go.AddComponent<SwitchStartVisual>();
                    healed++;
                }
                if (healed > 0)
                    StubLog.Log("[CustomStub] 自愈 SwitchStartVisual × " + healed +
                        "（初始关闭色 / 机器输出指示）");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] SwitchStartVisual 自愈失败: " + ex.Message);
            }
        }

        /// <summary>BLRelay 自愈：从 tag payload 还原 ButtonLogicRelay 全部接线配置。
        /// 格式（烘焙侧 ButtonLinkBakery.WriteRelayTag 对称编码，字段内 %,;>| 转 %XX）：
        ///   BLRelay|P:按压名,..|B:封禁1;封禁2|E:状态>触发>目标;..|D:完成名,..|N:按钮根名,..|X:A,B</summary>
        private static void HealButtonLogicRelay(GameObject go, string prefabTag)
        {
            try
            {
                var parts = prefabTag.Split('|');
                string p = null, b = null, e = null, d = null, n = null, x = null;
                for (int i = 1; i < parts.Length; i++)
                {
                    if (parts[i].StartsWith("P:", StringComparison.Ordinal)) p = parts[i].Substring(2);
                    else if (parts[i].StartsWith("B:", StringComparison.Ordinal)) b = parts[i].Substring(2);
                    else if (parts[i].StartsWith("E:", StringComparison.Ordinal)) e = parts[i].Substring(2);
                    else if (parts[i].StartsWith("D:", StringComparison.Ordinal)) d = parts[i].Substring(2);
                    else if (parts[i].StartsWith("N:", StringComparison.Ordinal)) n = parts[i].Substring(2);
                    else if (parts[i].StartsWith("X:", StringComparison.Ordinal)) x = parts[i].Substring(2);
                }
                if (string.IsNullOrEmpty(e) && string.IsNullOrEmpty(n) && string.IsNullOrEmpty(x))
                {
                    StubLog.LogWarn("[CustomStub] BLRelay tag 缺少有效条目，跳过自愈: " + go.name);
                    return;
                }
                var relay = go.AddComponent<ButtonLogicRelay>();
                relay.enabled = false;
                relay.m_pressTriggers = SplitUnesc(p, ',');
                relay.m_pressBlockedStates = SplitUnesc(b, ';');
                var entryParts = e.Split(';');
                var states = new System.Collections.Generic.List<string>();
                var gos = new System.Collections.Generic.List<string>();
                var targets = new System.Collections.Generic.List<string>();
                for (int i = 0; i < entryParts.Length; i++)
                {
                    if (entryParts[i].Length == 0) continue;
                    var f = entryParts[i].Split('>');
                    if (f.Length < 3) continue;
                    states.Add(UnescTag(f[0]));
                    gos.Add(UnescTag(f[1]));
                    targets.Add(UnescTag(f[2]));
                }
                relay.m_stateNames = states.ToArray();
                relay.m_goTriggers = gos.ToArray();
                relay.m_targetNames = targets.ToArray();
                relay.m_doneTriggers = SplitUnesc(d, ',');
                relay.m_buttonRootNames = SplitUnesc(n, ',');
                if (!string.IsNullOrEmpty(x))
                {
                    var sides = SplitUnesc(x, ',');
                    relay.m_interlockPair = sides != null && sides.Length >= 2;
                    relay.m_interlockSideA = sides != null && sides.Length > 0 ? sides[0] : null;
                    relay.m_interlockSideB = sides != null && sides.Length > 1 ? sides[1] : null;
                }
                relay.RebuildHashes();
                relay.enabled = true;
                // 互锁字段单列：真机排查「互锁退化为共轭」时先看这行有没有 A=/B=——
                // 没有 = 场景 tag 未含 |X:（旧烘焙，重新写回即可修复）。
                string interlockInfo = string.Empty;
                if (relay.m_interlockPair)
                    interlockInfo = "，互锁 A=" + relay.m_interlockSideA +
                        " B=" + relay.m_interlockSideB;
                StubLog.Log("[CustomStub] 自愈 ButtonLogicRelay: " + go.name + "（" +
                    states.Count + " 条分发" + interlockInfo + "）");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] BLRelay 自愈失败 " + go.name + ": " + ex.Message);
            }
        }

        /// <summary>同轴按钮组自愈：从 tag payload 还原 CoaxialButtonGroup 全部配置。
        /// 格式（烘焙侧 CoaxialButtonBakery 对称编码，字段内 %,;>| 转 %XX）：
        ///   Coaxial|W:&lt;window&gt;|N:&lt;按钮根名,..&gt;|T:&lt;目标名&gt;,&lt;触发&gt;;..</summary>
        private static void HealCoaxialButtonGroup(GameObject go, string prefabTag)
        {
            try
            {
                var parts = prefabTag.Split('|');
                string w = null, n = null, t = null;
                for (int i = 1; i < parts.Length; i++)
                {
                    if (parts[i].StartsWith("W:", StringComparison.Ordinal)) w = parts[i].Substring(2);
                    else if (parts[i].StartsWith("N:", StringComparison.Ordinal)) n = parts[i].Substring(2);
                    else if (parts[i].StartsWith("T:", StringComparison.Ordinal)) t = parts[i].Substring(2);
                }
                var buttons = SplitUnesc(n, ',');
                if (buttons.Length < 2)
                {
                    StubLog.LogWarn("[CustomStub] Coaxial tag 成员不足 2 个，跳过自愈: " + go.name);
                    return;
                }
                var grp = go.AddComponent<CoaxialButtonGroup>();
                grp.enabled = false;
                grp.m_buttonRootNames = buttons;
                grp.m_windowSeconds = Mathf.Clamp(
                    ParseFloat(w, 1f),
                    CoaxialButtonGroup.MinWindowSeconds, CoaxialButtonGroup.MaxWindowSeconds);
                var names = new System.Collections.Generic.List<string>();
                var trigs = new System.Collections.Generic.List<string>();
                var entries = (t ?? "").Split(';');
                for (int i = 0; i < entries.Length; i++)
                {
                    if (entries[i].Length == 0) continue;
                    var f = entries[i].Split(',');
                    if (f.Length < 2) continue;
                    names.Add(UnescTag(f[0]));
                    trigs.Add(UnescTag(f[1]));
                }
                grp.m_targetNames = names.ToArray();
                grp.m_targetTriggers = trigs.ToArray();
                grp.enabled = true;
                StubLog.Log("[CustomStub] 自愈 CoaxialButtonGroup: " + go.name + "（" +
                    buttons.Length + " 按钮｜窗口 " + grp.m_windowSeconds.ToString("0.##") +
                    "s｜目标 " + names.Count + " 个）");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] Coaxial 自愈失败 " + go.name + ": " + ex.Message);
            }
        }

        private static string[] SplitUnesc(string joined, char sep)
        {
            if (string.IsNullOrEmpty(joined))
                return new string[0];
            var parts = joined.Split(sep);
            for (int i = 0; i < parts.Length; i++)
                parts[i] = UnescTag(parts[i]);
            return parts;
        }

        /// <summary>RandomTrigger 自愈：tag 还原全配置（RandomTriggerBakery 编码对称）。
        /// 格式（字段内 %,;&gt;|/@ 转 %XX，RandomTrigger 专用扩展集——比 BLRelay
        /// 的 %,;&gt;| 多 '/' 与 '@'，因参数 spec 以二者做结构分隔）：
        ///   RandomTrigger|I:&lt;输入&gt;|C:&lt;冷却&gt;|S:&lt;分隔符&gt;|N:&lt;按钮,..&gt;
        ///   |E:&lt;信号&gt;,&lt;权重&gt;,&lt;目标&gt;[,&lt;参数spec&gt;];..
        /// 参数 spec：f 固定 / p候选/候选 / s长度[@字符集] / d位数 / r最小/最大/小数位。</summary>
        private static void HealRandomTrigger(GameObject go, string prefabTag)
        {
            try
            {
                var rt = go.AddComponent<RandomTrigger>();
                rt.enabled = false;
                ParseRandomTrigger(prefabTag.Substring(RandomTrigger.TagPrefix.Length), rt);
                rt.enabled = true;
                StubLog.Log("[CustomStub] 自愈 RandomTrigger: " + go.name + "（候选 " +
                    (rt.m_entries != null ? rt.m_entries.Length : 0) + " 个｜按钮直连 " +
                    (rt.m_buttonRootNames != null ? rt.m_buttonRootNames.Length : 0) +
                    " 个｜冷却 " + rt.m_cooldownSeconds.ToString("0.##", CultureInfo.InvariantCulture) + "s）");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] RandomTrigger 自愈失败 " + go.name + ": " + ex.Message);
            }
        }

        /// <summary>SpeedCtl|E:&lt;1|0&gt;|T:&lt;目标名&gt;|N:&lt;按钮名,..&gt;|L:&lt;s1,s2,..&gt;
        /// （%,;&gt;| %XX 转义；speeds 段内逗号分隔 invariant）。</summary>
        private static void HealButtonSpeedControl(GameObject go, string prefabTag)
        {
            try
            {
                var parts = prefabTag.Split('|');
                string e = null, t = null, n = null, l = null;
                for (int i = 1; i < parts.Length; i++)
                {
                    if (parts[i].StartsWith("E:", StringComparison.Ordinal)) e = parts[i].Substring(2);
                    else if (parts[i].StartsWith("T:", StringComparison.Ordinal)) t = parts[i].Substring(2);
                    else if (parts[i].StartsWith("N:", StringComparison.Ordinal)) n = parts[i].Substring(2);
                    else if (parts[i].StartsWith("L:", StringComparison.Ordinal)) l = parts[i].Substring(2);
                }
                var sc = go.AddComponent<ButtonSpeedControl>();
                sc.enabled = false;
                sc.m_enabled = e != "0";
                sc.m_targetPath = UnescTag(t ?? "");
                sc.m_buttonPaths = SplitUnesc(n, ',');
                if (!string.IsNullOrEmpty(l))
                {
                    var speeds = new System.Collections.Generic.List<float>();
                    var segs = l.Split(',');
                    for (int i = 0; i < segs.Length; i++)
                    {
                        if (segs[i].Trim().Length == 0) continue;
                        speeds.Add(ParseFloat(segs[i], 1f));
                    }
                    if (speeds.Count > 0)
                        sc.m_speeds = speeds.ToArray();
                }
                sc.enabled = true;
                StubLog.Log("[CustomStub] 自愈 ButtonSpeedControl: " + go.name + "（目标 " +
                    sc.m_targetPath + "｜档位 " +
                    (sc.m_speeds != null ? sc.m_speeds.Length : 0) + " 个｜按钮 " +
                    (sc.m_buttonPaths != null ? sc.m_buttonPaths.Length : 0) + " 个）");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] ButtonSpeedControl 自愈失败 " + go.name + ": " + ex.Message);
            }
        }

        /// <summary>SpawnerBatch|E:&lt;1|0&gt;|T:&lt;目标名&gt;|N:&lt;按钮名,..&gt;|C:&lt;count&gt;
        /// |I:&lt;interval&gt;|D:&lt;cooldown&gt;（%,;&gt;| %XX 转义；invariant）。</summary>
        private static void HealButtonSpawnerBatch(GameObject go, string prefabTag)
        {
            try
            {
                var parts = prefabTag.Split('|');
                string e = null, t = null, n = null, c = null, iv = null, d = null;
                for (int i = 1; i < parts.Length; i++)
                {
                    if (parts[i].StartsWith("E:", StringComparison.Ordinal)) e = parts[i].Substring(2);
                    else if (parts[i].StartsWith("T:", StringComparison.Ordinal)) t = parts[i].Substring(2);
                    else if (parts[i].StartsWith("N:", StringComparison.Ordinal)) n = parts[i].Substring(2);
                    else if (parts[i].StartsWith("C:", StringComparison.Ordinal)) c = parts[i].Substring(2);
                    else if (parts[i].StartsWith("I:", StringComparison.Ordinal)) iv = parts[i].Substring(2);
                    else if (parts[i].StartsWith("D:", StringComparison.Ordinal)) d = parts[i].Substring(2);
                }
                var sb = go.AddComponent<ButtonSpawnerBatch>();
                sb.enabled = false;
                sb.m_enabled = e != "0";
                sb.m_targetPath = UnescTag(t ?? "");
                sb.m_buttonPaths = SplitUnesc(n, ',');
                sb.m_count = ParseInt(c, 1);
                sb.m_intervalSeconds = ParseFloat(iv, 5f);
                sb.m_cooldownSeconds = ParseFloat(d, 5f);
                sb.enabled = true;
                StubLog.Log("[CustomStub] 自愈 ButtonSpawnerBatch: " + go.name + "（目标 " +
                    sb.m_targetPath + "｜每批 " + sb.m_count + " 个｜间隔 " +
                    sb.m_intervalSeconds.ToString("0.##", CultureInfo.InvariantCulture) +
                    "s｜冷却 " + sb.m_cooldownSeconds.ToString("0.##", CultureInfo.InvariantCulture) +
                    "s｜按钮 " + (sb.m_buttonPaths != null ? sb.m_buttonPaths.Length : 0) + " 个）");
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] ButtonSpawnerBatch 自愈失败 " + go.name + ": " + ex.Message);
            }
        }


        private static void ParseRandomTrigger(string payload, RandomTrigger rt)
        {
            if (string.IsNullOrEmpty(payload))
                return;
            var parts = payload.Split('|');
            string i = null, c = null, s = null, n = null, e = null;
            for (int k = 0; k < parts.Length; k++)
            {
                if (parts[k].StartsWith("I:", StringComparison.Ordinal)) i = parts[k].Substring(2);
                else if (parts[k].StartsWith("C:", StringComparison.Ordinal)) c = parts[k].Substring(2);
                else if (parts[k].StartsWith("S:", StringComparison.Ordinal)) s = parts[k].Substring(2);
                else if (parts[k].StartsWith("N:", StringComparison.Ordinal)) n = parts[k].Substring(2);
                else if (parts[k].StartsWith("E:", StringComparison.Ordinal)) e = parts[k].Substring(2);
            }
            rt.m_inputTrigger = UnescRt(i);
            rt.m_cooldownSeconds = Mathf.Max(0f, ParseFloat(c, 0f));
            rt.m_separator = string.IsNullOrEmpty(s) ? ":" : UnescRt(s);
            rt.m_buttonRootNames = SplitUnescRt(n, ',');
            var entries = new List<RandomTrigger.Entry>();
            var segs = (e ?? "").Split(';');
            for (int k = 0; k < segs.Length; k++)
            {
                if (segs[k].Length == 0) continue;
                var f = segs[k].Split(',');
                if (f.Length < 1 || f[0].Length == 0) continue;
                var entry = new RandomTrigger.Entry();
                entry.triggerName = UnescRt(f[0]);
                if (f.Length > 1) entry.weight = ParseFloat(f[1], 1f);
                if (f.Length > 2) entry.targetName = UnescRt(f[2]);
                if (f.Length > 3 && f[3].Length > 0)
                    entry.param = ParseParamSpecRt(f[3]);
                if (!string.IsNullOrEmpty(entry.triggerName))
                    entries.Add(entry);
            }
            rt.m_entries = entries.ToArray();
        }

        /// <summary>解析参数 spec（结构字符先切分、值后解码；输入为已转义串）。</summary>
        private static RandomTrigger.ParamSpec ParseParamSpecRt(string spec)
        {
            if (string.IsNullOrEmpty(spec))
                return null;
            var mode = spec[0];
            var rest = spec.Length > 1 ? spec.Substring(1) : "";
            var p = new RandomTrigger.ParamSpec();
            switch (mode)
            {
                case 'f':
                    p.mode = RandomTrigger.ParamFixed;
                    p.fixedValue = UnescRt(rest);
                    return p;
                case 'p':
                    {
                        p.mode = RandomTrigger.ParamPick;
                        var cands = rest.Split('/');
                        var list = new List<string>();
                        for (int i = 0; i < cands.Length; i++)
                        {
                            var v = UnescRt(cands[i]);
                            if (v.Length > 0) list.Add(v);
                        }
                        p.candidates = list.ToArray();
                        return p;
                    }
                case 's':
                    {
                        p.mode = RandomTrigger.ParamRandomString;
                        int at = rest.IndexOf('@');
                        if (at >= 0)
                        {
                            p.stringLength = ParseInt(rest.Substring(0, at), 4);
                            p.charset = UnescRt(rest.Substring(at + 1));
                        }
                        else
                        {
                            p.stringLength = ParseInt(rest, 4);
                        }
                        return p;
                    }
                case 'd':
                    p.mode = RandomTrigger.ParamDigits;
                    p.digits = ParseInt(rest, 1);
                    return p;
                case 'r':
                    {
                        p.mode = RandomTrigger.ParamRange;
                        var f = rest.Split('/');
                        if (f.Length > 0) p.minValue = ParseFloat(f[0], 0f);
                        if (f.Length > 1) p.maxValue = ParseFloat(f[1], 1f);
                        if (f.Length > 2) p.decimals = ParseInt(f[2], 0);
                        return p;
                    }
            }
            return null;
        }

        private static string[] SplitUnescRt(string joined, char sep)
        {
            if (string.IsNullOrEmpty(joined))
                return new string[0];
            var parts = joined.Split(sep);
            for (int i = 0; i < parts.Length; i++)
                parts[i] = UnescRt(parts[i]);
            return parts;
        }

        /// <summary>RandomTrigger tag 字段解码（与 RandomTriggerBakery.EscRt 对称；
        /// 转义集 = BLRelay 的 %,;&gt;| + '/' '@'）。</summary>
        private static string UnescRt(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('%') < 0)
                return s;
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '%' && i + 2 < s.Length)
                {
                    var hex = s.Substring(i + 1, 2);
                    if (hex == "25") { sb.Append('%'); i += 2; continue; }
                    if (hex == "2C") { sb.Append(','); i += 2; continue; }
                    if (hex == "3B") { sb.Append(';'); i += 2; continue; }
                    if (hex == "3E") { sb.Append('>'); i += 2; continue; }
                    if (hex == "7C") { sb.Append('|'); i += 2; continue; }
                    if (hex == "2F") { sb.Append('/'); i += 2; continue; }
                    if (hex == "40") { sb.Append('@'); i += 2; continue; }
                }
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        /// <summary>tag 字段解码（与 ButtonLinkBakery.EscTag 对称）。</summary>
        private static string UnescTag(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('%') < 0)
                return s;
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '%' && i + 2 < s.Length)
                {
                    var hex = s.Substring(i + 1, 2);
                    if (hex == "25") { sb.Append('%'); i += 2; continue; }
                    if (hex == "2C") { sb.Append(','); i += 2; continue; }
                    if (hex == "3B") { sb.Append(';'); i += 2; continue; }
                    if (hex == "3E") { sb.Append('>'); i += 2; continue; }
                    if (hex == "7C") { sb.Append('|'); i += 2; continue; }
                }
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        /// <summary>RandomCrate 自愈（统一单程序集后由 EntryPoint 承担，取代 loader
        /// 反射版）：组件缺失时挂载 + 从同物体 PseudoPrefabSOArray 回填候选 + 从 tag
        /// 解析权重（v3: RandomCrate|&lt;iconGuid&gt;|&lt;w1,w2,...&gt;|air=&lt;w&gt;；兼容 v2/旧两段式）。
        /// 问号贴图无法从 guid 反查（游戏侧无 AssetDatabase），留空→回落原版图标。</summary>
        private static void HealRandomCrate(GameObject go, string prefabTag)
        {
            RandomCrate crate;
            try
            {
                crate = go.AddComponent<RandomCrate>();
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 自愈 RandomCrate AddComponent 失败 " + go.name + ": " + ex.Message);
                return;
            }

            // 候选：同物体 PseudoPrefabSOArray.pseudoPrefabSOs 直接回填
            var carrier = go.GetComponent<PseudoPrefabSOArray>();
            if (carrier != null && carrier.pseudoPrefabSOs != null)
                crate.m_itemSOs = carrier.pseudoPrefabSOs;

            // 权重 + 空气：从 tag 解析
            var payload = prefabTag.Substring(RandomCrate.TagPrefix.Length);
            var csv = payload;
            var airWeight = 0f;
            if (payload.StartsWith("|", StringComparison.Ordinal))
            {
                var seg = payload.Substring(1).Split('|');
                csv = seg.Length > 0 ? seg[0] : "";
            }
            else if (payload.IndexOf('|') >= 0)
            {
                var seg = payload.Split('|');
                csv = seg.Length > 1 ? seg[1] : "";
            }
            // air=<w> 段（任意位置）
            var allSegs = payload.Split('|');
            for (int i = 0; i < allSegs.Length; i++)
            {
                var s = allSegs[i].Trim();
                if (s.StartsWith("air=", StringComparison.Ordinal))
                    airWeight = ParseFloat(s.Substring(4), 0f);
            }
            crate.m_airWeight = airWeight >= 1f ? airWeight : 0f;

            var parts = csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var count = crate.m_itemSOs != null ? crate.m_itemSOs.Length : parts.Length;
            var weights = new float[count];
            for (int i = 0; i < count; i++)
            {
                weights[i] = 5f;
                if (i < parts.Length)
                {
                    float w;
                    if (float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out w) && w >= 1f)
                        weights[i] = w;
                }
            }
            crate.m_weights = weights;
            crate.m_questionMarkTexture = null;
            StubLog.Dbg("[CustomStub] 自愈 RandomCrate: " + go.name
                + "（候选 " + count + (crate.m_airWeight >= 1f ? "，空气=" + crate.m_airWeight : "") + "）");
        }

        /// <summary>WebBackpack|&lt;capacity&gt;|fifo|（3.8.10 起取出恒 FIFO，mode 段
        /// 仅作格式兼容；初填数据在组件 m_initialFillSOs / m_initialFillCustomUids）</summary>
        private static void HealWebKillerGhost(GameObject go, string prefabTag)
        {
            WebKillerGhost kg;
            try
            {
                kg = go.GetComponent<WebKillerGhost>();
                if (kg == null)
                    kg = go.AddComponent<WebKillerGhost>();
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 自愈 WebKillerGhost AddComponent 失败 " + go.name + ": " + ex.Message);
                return;
            }

            var payload = prefabTag.Length > WebKillerGhost.TagPrefix.Length
                ? prefabTag.Substring(WebKillerGhost.TagPrefix.Length)
                : "";
            var parts = payload.Split('|');
            float radius = WebKillerGhost.DefaultHitRadius;
            if (parts.Length >= 1)
            {
                float r;
                if (float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out r) && r >= 0.15f)
                    radius = r;
            }
            kg.m_hitRadius = radius;
            kg.m_enabled = parts.Length < 2 || parts[1].Trim() != "0";
            if (parts.Length >= 3 && !string.IsNullOrEmpty(parts[2].Trim()))
                kg.m_style = parts[2].Trim();
            kg.ApplyConfig();
            StubLog.Dbg("[CustomStub] 自愈 WebKillerGhost: " + go.name + " r=" + radius + " on=" + kg.m_enabled
                + " style=" + kg.m_style);
        }

        private static void HealWebBackpack(GameObject go, string prefabTag)
        {
            WebBackpackStorage wb;
            try
            {
                wb = go.GetComponent<WebBackpackStorage>();
                if (wb == null)
                    wb = go.AddComponent<WebBackpackStorage>();
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[CustomStub] 自愈 WebBackpack AddComponent 失败 " + go.name + ": " + ex.Message);
                return;
            }

            var payload = prefabTag.Length > WebBackpackStorage.TagPrefix.Length
                ? prefabTag.Substring(WebBackpackStorage.TagPrefix.Length)
                : "";
            var segs = payload.Split('|');
            int cap = 4;
            if (segs.Length > 0)
                cap = WebBackpackStorage.NormalizeCapacity(ParseInt(segs[0], 4));
            wb.m_capacity = cap;
            // segs[1]（fifo|random）3.8.10 起忽略：取出恒 FIFO

            var carrier = go.GetComponent<PseudoPrefabSOArray>();
            if (carrier != null && carrier.pseudoPrefabSOs != null && carrier.pseudoPrefabSOs.Length > 0)
                wb.m_initialFillSOs = carrier.pseudoPrefabSOs;
            else
                wb.m_initialFillSOs = new PseudoPrefabSO[0];

            WebBackpackStorage.PrepareOnWrapper(go, wb);
            StubLog.Log("[CustomStub] 自愈 WebBackpack: " + go.name + " cap=" + cap
                + "（初填 SO=" + (wb.m_initialFillSOs != null ? wb.m_initialFillSOs.Length : 0)
                + "，子背包=" + (go.GetComponentInChildren(GameApi.Find("Backpack"), true) != null ? "已在场景" : "未实例化（等待运行时）")
                + "）");
        }

        private static int ParseInt(string s, int fallback)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        /// <summary>UtensilTiming|&lt;cook&gt;,&lt;burn&gt;,&lt;mix&gt;,&lt;over&gt;（invariant 浮点，
        /// 0 = 未配置）。组件为权威，已存在的不动。</summary>
        private static void ParseUtensilTiming(string payload, UtensilTimingConfig cfg)
        {
            if (string.IsNullOrEmpty(payload))
                return;
            var parts = payload.Split(',');
            if (parts.Length < 4)
                return;
            cfg.m_cookTime = ParseFloat(parts[0], 0f);
            cfg.m_burnTime = ParseFloat(parts[1], 0f);
            cfg.m_mixTime = ParseFloat(parts[2], 0f);
            cfg.m_overMixTime = ParseFloat(parts[3], 0f);
        }

        /// <summary>TimedSwitch|&lt;1|0&gt;,&lt;on&gt;,&lt;off&gt;,&lt;1|0&gt;</summary>
        private static void ParseTimedSwitch(string payload, TimedCookingSwitch sw)
        {
            if (string.IsNullOrEmpty(payload))
                return;
            var parts = payload.Split(',');
            if (parts.Length < 4)
                return;
            sw.m_enabled = parts[0].Trim() == "1";
            sw.m_onSeconds = ParseFloat(parts[1], 30f);
            sw.m_offSeconds = ParseFloat(parts[2], 30f);
            sw.m_startOn = parts[3].Trim() == "1";
        }

        /// <summary>OrderSeq|e=loop|m=0,1|s=3,2|b=0,6|u=101,202,...（4.0.0.18（原 4.7.0） 订单顺序
        /// 载体；全标量可无损重建，语义见 OrderSequenceSettings 类头）。</summary>
        private static void ParseOrderSeq(string payload, OrderSequenceSettings seq)
        {
            if (string.IsNullOrEmpty(payload) || seq == null)
                return;
            var modes = new List<int>();
            var sizes = new List<int>();
            var batches = new List<int>();
            var uids = new List<int>();
            var end = "loop";
            var segs = payload.Split('|');
            for (int i = 0; i < segs.Length; i++)
            {
                var seg = segs[i];
                var eq = seg.IndexOf('=');
                if (eq <= 0)
                    continue;
                var key = seg.Substring(0, eq);
                var val = seg.Substring(eq + 1);
                if (key == "e")
                {
                    end = val;
                }
                else
                {
                    var target = key == "m" ? modes : (key == "s" ? sizes : (key == "b" ? batches : (key == "u" ? uids : null)));
                    if (target == null)
                        continue;
                    var items = val.Split(',');
                    for (int j = 0; j < items.Length; j++)
                    {
                        int v;
                        if (int.TryParse(items[j], NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                            target.Add(v);
                    }
                }
            }
            seq.m_endBehavior = end;
            seq.m_groupModes = modes.ToArray();
            seq.m_groupSizes = sizes.ToArray();
            seq.m_groupBatches = batches.ToArray();
            seq.m_recipeUids = uids.ToArray();
        }

        /// <summary>TravelatorReverse|&lt;1|0&gt;,&lt;fwd&gt;,&lt;back&gt;,&lt;1|0&gt;[,&lt;angle&gt;]
        /// （angle 缺省 180，兼容 4 段旧载体）</summary>
        private static void ParseTravelatorReverse(string payload, TravelatorReverser rev)
        {
            if (string.IsNullOrEmpty(payload))
                return;
            var parts = payload.Split(',');
            if (parts.Length < 4)
                return;
            rev.m_enabled = parts[0].Trim() == "1";
            rev.m_forwardSeconds = ParseFloat(parts[1], 10f);
            rev.m_backwardSeconds = ParseFloat(parts[2], 10f);
            rev.m_startReversed = parts[3].Trim() == "1";
            if (parts.Length >= 5)
                rev.m_turnAngle = ParseFloat(parts[4], 180f);
        }

        /// <summary>PushablePot|&lt;bundle&gt;:&lt;path&gt;;&lt;bundle&gt;:&lt;path&gt;;...
        /// 第一项=大锅 prefab，其余=食材 OrderDefinitionNode。</summary>
        private static void ParsePushablePot(string payload, PushablePot pot)
        {
            if (string.IsNullOrEmpty(payload))
                return;
            var entries = payload.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            var bundles = new System.Collections.Generic.List<string>();
            var paths = new System.Collections.Generic.List<string>();
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i].Trim();
                var sep = entry.IndexOf(':');
                if (sep <= 0 || sep >= entry.Length - 1)
                    continue;
                var bundle = entry.Substring(0, sep);
                var path = entry.Substring(sep + 1);
                if (i == 0)
                {
                    pot.m_potBundle = bundle;
                    pot.m_potPath = path;
                }
                else
                {
                    bundles.Add(bundle);
                    paths.Add(path);
                }
            }
            pot.m_extraIngredientBundles = bundles.ToArray();
            pot.m_extraIngredientPaths = paths.ToArray();
        }

        /// <summary>SwitchReenable|&lt;delay&gt;（可空）</summary>
        private static void ParseSwitchReenable(string payload, SwitchReenable re)
        {
            if (string.IsNullOrEmpty(payload))
                return;
            re.m_resetDelay = ParseFloat(payload, 0.35f);
        }

        /// <summary>TeleportalExitOnly|&lt;1|0&gt;（1 = 仅作为出口，0 = 配置保留但不生效）。
        /// 空 payload 按启用处理（向前兼容只写前缀的载体）。</summary>
        private static void ParseTeleportalExitOnly(string payload, TeleportalExitOnly exitOnly)
        {
            if (string.IsNullOrEmpty(payload))
                return;
            exitOnly.m_enabled = payload.Trim() != "0";
        }

        /// <summary>RatHeist|&lt;interval&gt;,&lt;radius&gt;,&lt;speed&gt;,&lt;skin&gt;,&lt;raw 1|0&gt;,&lt;plated 1|0&gt;,&lt;utensil 1|0&gt;
        /// （interval 秒 / radius 格 0=全图 / speed 倍率 / skin retro|dlc08；
        /// 段缺省回落组件默认值）。</summary>
        private static void ParseRatHeist(string payload, RatHeist rat)
        {
            if (string.IsNullOrEmpty(payload))
                return;
            var parts = payload.Split(',');
            if (parts.Length < 1)
                return;
            if (parts.Length >= 1)
                rat.m_interval = Mathf.Max(2f, ParseFloat(parts[0], rat.m_interval));
            if (parts.Length >= 2)
                rat.m_radius = Mathf.Max(0f, ParseFloat(parts[1], rat.m_radius));
            if (parts.Length >= 3)
                rat.m_speed = Mathf.Max(0.1f, ParseFloat(parts[2], rat.m_speed));
            if (parts.Length >= 4 && !string.IsNullOrEmpty(parts[3].Trim()))
                rat.m_skin = parts[3].Trim();
            if (parts.Length >= 5)
                rat.m_stealRaw = parts[4].Trim() != "0";
            if (parts.Length >= 6)
                rat.m_stealPlated = parts[5].Trim() == "1";
            if (parts.Length >= 7)
                rat.m_stealUtensil = parts[6].Trim() == "1";
        }

        private static float ParseFloat(string s, float fallback)
        {
            if (string.IsNullOrEmpty(s))
                return fallback;
            float v;
            if (float.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return v;
            return fallback;
        }

        // ============ 哨兵与 ticker 宿主 ============

        /// <summary>安装标记（供排查：场景里的常驻对象是什么）。</summary>
        public class CustomStubMarker : MonoBehaviour
        {
        }

        /// <summary>统一 ticker（v5 起 4 合 1：减少 Unity Update 回调次数，空场景每帧
        /// 只剩 1 次 Update + 帧取模判断）。各子系统内部另有对象缓存/按需探测，
        /// 无对应内容的关卡实际开销≈0：
        ///  - HotPot Cook 每 3 帧累积 delta；火焰每 15 帧；维护每 30 帧；
        ///  - VoidFall 每 4 帧；
        ///  - UtensilTiming 每 30 帧（全部应用后早停）；
        ///  - TerminalGuard 发现每 60 帧，已 guard 刷新每 30 帧。
        /// v12：① 三态门控——Probing 态只跑低频探测，Dormant 态组件直接 disable
        /// （本 Update 根本不会被调用）；② 各分支加互异相位偏移，消除 v11 里
        /// 「每 60 帧 7 个分支同帧爆发」的每秒固定尖峰。</summary>
        private class StubTicker : MonoBehaviour
        {
            private float m_cookAccum;

            /// <summary>休眠→再启用时清空累积（跨场景/跨门控状态不得把上一段的
            /// deltaTime 补给新场景的锅）。</summary>
            private void OnEnable()
            {
                m_cookAccum = 0f;
            }

            private void Update()
            {
                try
                {
                    if (s_state != StateActive)
                    {
                        if (s_state == StateProbing)
                            TickProbe();
                        return;
                    }
                    var frame = Time.frameCount;
                    m_cookAccum += Time.deltaTime;
                    // v16 特征闸：各子系统按当前关卡的清单特征开关（无约束模式
                    // 恒 true，编辑器 Play 行为不变）——纯随机箱等关卡不再有
                    // HotPot/TerminalGuard/CannonGuard 的 ~1-2s 惰性空扫。
                    if (s_fHotPot)
                    {
                        if ((frame + HotPotCookPhase) % HotPotCookIntervalFrames == 0)
                        {
                            if (m_cookAccum > 0f)
                            {
                                HotPot.CookPotsOverBurner(m_cookAccum);
                                m_cookAccum = 0f;
                            }
                        }
                        if ((frame + HotPotFlamePhase) % HotPotFlameIntervalFrames == 0)
                            HotPot.TickWokFlame();
                        if ((frame + HotPotMaintenancePhase) % HotPotMaintenanceIntervalFrames == 0)
                            HotPot.TickMaintenance();
                    }
                    if (s_fVoidFall && (frame + VoidFallPhase) % VoidFallIntervalFrames == 0)
                        PushableVoidFall.Tick();
                    if (s_fTiming && (frame + UtensilTimingPhase) % UtensilTimingIntervalFrames == 0
                        && !UtensilTiming.IsScanComplete())
                        UtensilTiming.Tick();
                    if (s_fTerminal)
                    {
                        if ((frame + TerminalGuardDiscoverPhase) % TerminalGuardDiscoverIntervalFrames == 0)
                            TerminalGuard.TickDiscover();
                        if ((frame + TerminalGuardRefreshPhase) % TerminalGuardRefreshIntervalFrames == 0)
                            TerminalGuard.TickRefreshGuarded();
                    }
                    if (s_fCannon)
                    {
                        if ((frame + CannonGuardDiscoverPhase) % CannonGuardDiscoverIntervalFrames == 0)
                            CannonGuard.TickDiscover();
                        if ((frame + CannonGuardRefreshPhase) % CannonGuardRefreshIntervalFrames == 0)
                            CannonGuard.TickRefresh();
                    }
                    // 杯盘调校（Plate.Awake 补丁的移植：容量=100 + Glass 碰撞体放大）：
                    // 任意关卡都可能有 Plate，无特征闸；30 帧一扫，无盘关卡成本≈
                    // 每 30 帧一次 FindObjectsOfType（未找到 Plate 类型时更早退）。
                    if ((frame + PlateCupTuningPhase) % PlateCupTuningIntervalFrames == 0)
                        PlateCupTuning.Tick();
                    // 茶杯水槽脏杯模型按待洗数量显隐（对齐原版水槽 UpdateCosmetics）
                    if ((frame + SinkVisibilityPhase) % SinkVisibilityIntervalFrames == 0)
                        SinkDirtyPlateVisibility.Tick();
                    if (s_fTerminal || s_animPilotPatched)
                        AnimPilotFloorDrive.TickPositionLocks();
                }
                catch (Exception ex)
                {
                    WarnTickOnce(ex);
                }
            }
        }

        // ---- tick 异常去重（v12）：原实现在 catch 里无条件 LogWarn，持续性异常
        // = 每帧一条日志（60 行/秒 × 反射 Invoke × 磁盘写），本身就会把帧率打垮。
        // 现按「异常类型 + 消息」去重，最多报 TickWarnLimit 条不同的，之后静默。
        private const int TickWarnLimit = 3;
        private static readonly System.Collections.Generic.HashSet<string> s_tickWarned =
            new System.Collections.Generic.HashSet<string>();

        private static void WarnTickOnce(Exception ex)
        {
            if (s_tickWarned.Count >= TickWarnLimit)
                return;
            var key = ex.GetType().Name + "|" + ex.Message;
            if (!s_tickWarned.Add(key))
                return;
            StubLog.LogWarn("[CustomStub.StubTicker] tick skipped: " + ex.Message
                + (s_tickWarned.Count >= TickWarnLimit ? "（已达上报上限，同类异常后续静默）" : ""));
        }
    }
}
