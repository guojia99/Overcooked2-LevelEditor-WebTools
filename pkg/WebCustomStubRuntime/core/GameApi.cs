using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CustomStub
{
    /// <summary>
    /// Assembly-CSharp（宿主程序集）类型的共享反射缓存。
    ///
    /// 铁律（2026-09-02 真机事故教训）：新增反射目标前先确认
    /// 「vanilla 游戏 + OC2DIYLevel 模组的 AppDomain 里真的存在这类型」——
    /// LevelEditor.* / PseudoPrefab 系列只存在于编辑器宿主，游戏侧没有，
    /// 绝不反射它们。本文件列出的类型均已逐一在 vanilla 源码里核验过。
    ///
    /// 所有静态字段初始化一律 Safe 包裹（GetMethod types 数组含 null 元素会抛
    /// ArgumentNullException，静态构造抛异常 = TypeInitializationException =
    /// 协程无声死亡）。
    /// </summary>
    internal static class GameApi
    {
        // ---- 基础工具 ----
        public static readonly Type GameObjectUtilsType = Find("GameObjectUtils");
        public static readonly MethodInfo SendTriggerMethod = Safe(delegate
        {
            return GameObjectUtilsType != null
                ? GameObjectUtilsType.GetMethod("SendTrigger", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(GameObject), typeof(string) }, null)
                : null;
        });

        // ---- 同步状态 / 服务端判定（游戏标准 API） ----
        public static readonly Type MultiplayerControllerType = Find("MultiplayerController");
        public static readonly MethodInfo IsSyncActiveMethod = Safe(delegate
        {
            return MultiplayerControllerType != null
                ? MultiplayerControllerType.GetMethod("IsSynchronisationActive",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly Type ConnectionStatusType = Find("ConnectionStatus");
        public static readonly MethodInfo IsHostMethod = Safe(delegate
        {
            return ConnectionStatusType != null
                ? ConnectionStatusType.GetMethod("IsHost", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo IsInSessionMethod = Safe(delegate
        {
            return ConnectionStatusType != null
                ? ConnectionStatusType.GetMethod("IsInSession", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null, Type.EmptyTypes, null)
                : null;
        });

        // ---- 节点环步数对账（3.6.0 联机偶发丢步修复：ClientTimedQueue 一帧连发
        //      两次 DoEvent 时两次 SetTrigger(BLPress) 被 Mecanim 单值 Trigger 合并
        //      → 该端少转一步/差 90°。postfix 只做注册表寻址+转发，非节点环实体
        //      首行早退零开销） ----
        public static readonly Type TimedQueueMessageType = Find("TimedQueueMessage");
        public static readonly FieldInfo TimedQueueMsgTypeField = Safe(delegate
        {
            return TimedQueueMessageType != null
                ? TimedQueueMessageType.GetField("m_msgType", BindingFlags.Public | BindingFlags.Instance)
                : null;
        });
        public static readonly FieldInfo TimedQueueMsgIndexField = Safe(delegate
        {
            return TimedQueueMessageType != null
                ? TimedQueueMessageType.GetField("m_index", BindingFlags.Public | BindingFlags.Instance)
                : null;
        });
        public static readonly Type ClientTimedQueueType = Find("ClientTimedQueue");
        /// <summary>ClientTimedQueue.ApplyServerEvent(Serialisable)——TimedQueue 家族
        /// 的消息入口（ClientTriggerQueue 继承基类实现），节点环权威步数来源。</summary>
        public static readonly MethodInfo ClientTimedQueueApplyServerEventMethod = Safe(delegate
        {
            return ClientTimedQueueType != null
                ? ClientTimedQueueType.GetMethod("ApplyServerEvent", BindingFlags.Public | BindingFlags.Instance)
                : null;
        });
        public static readonly Type ClientTriggerQueueType = Find("ClientTriggerQueue");
        /// <summary>ClientTriggerQueue.DoEvent(int)——到点 SetTrigger 的实际执行点
        /// （protected override；计数用于诊断同帧合并丢步）。</summary>
        public static readonly MethodInfo ClientTriggerQueueDoEventMethod = Safe(delegate
        {
            return ClientTriggerQueueType != null
                ? ClientTriggerQueueType.GetMethod("DoEvent", BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });

        // ---- 网络实体扫描窗口（2026-09-15 v14，联机 ID 错位事故） ----
        //
        // 背景铁律：EntitySerialisationRegistry 的实体 ID 是【按扫描命中顺序递增的
        // FIFO】（EntitySerialisationRegistry.cs:123-129 填 1..1022，:439-442 Dequeue），
        // 与对象身份无关。主客机各自本地跑一遍 LinkAllEntitiesToSynchronisationScripts，
        // 靠「两边遍历出的对象序列一致」保证 ID 对齐。而该链接循环【每 0.1 秒 yield
        // 一帧】（:197-201 / :228-232）、每个类型现场 GetComponentsInChildren——
        // 扫描窗口期内 Instantiate 出来的对象会插进序列的随机位置，两台机器插入点不同
        // ⇒ 从该点起全部实体 ID 整体错位 ⇒ 客机完全不能动、模型丢失。
        //
        // 因此运行时新建网络实体（目前只有 PushablePot 的大锅）必须满足：
        //   扫描开始【前】完成，或扫描彻底结束【后】再做（后者只影响该对象自身）。
        public static readonly MethodInfo ScanEntitiesMethod = Safe(delegate
        {
            return MultiplayerControllerType != null
                ? MultiplayerControllerType.GetMethod("ScanEntities",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(Action) }, null)
                : null;
        });
        public static readonly MethodInfo StartSynchronisationMethod = Safe(delegate
        {
            return MultiplayerControllerType != null
                ? MultiplayerControllerType.GetMethod("StartSynchronisation",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        /// <summary>MultiplayerController.ScanActive（扫描协程是否在跑，:50-56）。</summary>
        public static readonly PropertyInfo ScanActiveProperty = Safe(delegate
        {
            return MultiplayerControllerType != null
                ? MultiplayerControllerType.GetProperty("ScanActive",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });

        // ---- 实体注册表（诊断：实体指纹 / 单对象注册自检） ----
        public static readonly Type EntityRegistryType = Find("EntitySerialisationRegistry");
        /// <summary>链接循环进行中标志（EntitySerialisationRegistry.cs:41/165/235）——
        /// 比 ScanActive 更精确地圈出「正在分配实体 ID」的致命窗口，两者取或。</summary>
        public static readonly FieldInfo EntityLinkingFlagField = Safe(delegate
        {
            return EntityRegistryType != null
                ? EntityRegistryType.GetField("s_bLinkingEntities",
                    BindingFlags.NonPublic | BindingFlags.Static)
                : null;
        });
        public static readonly MethodInfo EntityGetEntryMethod = Safe(delegate
        {
            return EntityRegistryType != null
                ? EntityRegistryType.GetMethod("GetEntry", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(GameObject) }, null)
                : null;
        });
        public static readonly MethodInfo EntityGetIdMethod = Safe(delegate
        {
            return EntityRegistryType != null
                ? EntityRegistryType.GetMethod("GetId", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(GameObject) }, null)
                : null;
        });
        public static readonly FieldInfo EntitiesByGameObjectField = Safe(delegate
        {
            return EntityRegistryType != null
                ? EntityRegistryType.GetField("m_EntitiesByGameObject",
                    BindingFlags.Public | BindingFlags.Static)
                : null;
        });
        public static readonly MethodInfo EntityServerRegisterMethod = Safe(delegate
        {
            return EntityRegistryType != null
                ? EntityRegistryType.GetMethod("ServerRegisterObject",
                    BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(GameObject) }, null)
                : null;
        });
        public static readonly Type ComponentCacheRegistryType = Find("ComponentCacheRegistry");
        public static readonly MethodInfo ComponentCacheUpdateMethod = Safe(delegate
        {
            return ComponentCacheRegistryType != null
                ? ComponentCacheRegistryType.GetMethod("UpdateObject",
                    BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(GameObject) }, null)
                : null;
        });

        // ---- 关卡网络时序打点（诊断：主客机状态机对比） ----
        // ClientKitchenLoader 的状态机是所有联机时序问题的主干（LoadedKitchen →
        // ScanNetworkEntities → ScannedNetworkEntities → StartSynchronising →
        // StartEntities），但它一条日志都不打。这两个私有无参方法是其中两个
        // 关键节点，用无参前缀打点最安全（不依赖宿主参数名/类型）。
        public static readonly Type ClientKitchenLoaderType = Find("ClientKitchenLoader");
        public static readonly MethodInfo KitchenScannedEntitiesMethod = Safe(delegate
        {
            return ClientKitchenLoaderType != null
                ? ClientKitchenLoaderType.GetMethod("ScannedEntities",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo KitchenStartEntitiesMethod = Safe(delegate
        {
            return ClientKitchenLoaderType != null
                ? ClientKitchenLoaderType.GetMethod("StartEntities",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });

        // ---- 火锅：灶台 / 锅 ----
        public static readonly Type CookingRegionType = Find("CookingRegion");
        public static readonly FieldInfo RegionTriggerAreaField = Field(CookingRegionType, "m_TriggerArea");
        public static readonly FieldInfo RegionFlameEffectsField = Field(CookingRegionType, "m_flameEffects");
        public static readonly FieldInfo RegionGlowEffectField = Field(CookingRegionType, "m_glowEffect");
        public static readonly FieldInfo RegionBurnerRendererField = Field(CookingRegionType, "m_burnerRenderer");

        public static readonly Type ServerCookingRegionType = Find("ServerCookingRegion");
        public static readonly Type ClientCookingRegionType = Find("ClientCookingRegion");
        public static readonly FieldInfo ServerGridIndexField = Field(ServerCookingRegionType, "m_gridIndex");
        public static readonly FieldInfo ClientGridIndexField = Field(ClientCookingRegionType, "m_gridIndex");

        public static readonly Type ServerCookingHandlerType = Find("ServerCookingHandler");
        public static readonly MethodInfo HandlerIsCookedMethod = Safe(delegate
        {
            return ServerCookingHandlerType != null
                ? ServerCookingHandlerType.GetMethod("IsCooked", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo HandlerIsBurningMethod = Safe(delegate
        {
            return ServerCookingHandlerType != null
                ? ServerCookingHandlerType.GetMethod("IsBurning", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo HandlerCookMethod = Safe(delegate
        {
            return ServerCookingHandlerType != null
                ? ServerCookingHandlerType.GetMethod("Cook", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(float) }, null)
                : null;
        });

        // ---- 锅具时间参数（UtensilTiming + HarmonyPatches 共用；全部 vanilla 类型） ----
        public static readonly Type CookingHandlerType = Find("CookingHandler");
        public static readonly FieldInfo CookingTimeField = Field(CookingHandlerType, "m_cookingtime");
        public static readonly Type MixingHandlerType = Find("MixingHandler");
        public static readonly FieldInfo MixingTimeField = Field(MixingHandlerType, "m_mixingTime");

        public static readonly Type ClientCookingHandlerType = Find("ClientCookingHandler");
        public static readonly Type ServerMixingHandlerType = Find("ServerMixingHandler");
        public static readonly Type ClientMixingHandlerType = Find("ClientMixingHandler");

        // ---- 客户端「锅在灶台上」标志（IClientCookingRegionNotified 实现，
        //      ClientCookingHandler.m_isInCookingRegion）----
        // vanilla 只由 ClientCookingRegion 经 GridManager.GetGridOccupant(m_gridIndex)
        // + 同格复核来驱动（ClientCookingRegion.UpdateSynchronising）——可移动火锅的
        // 动态格子过不了这道判定，标志恒为 false。而 ClientCookingHandler.ApplyServerUpdate
        // 在标志为 false 时会把「即将烧糊」(OverDoing) 等非 Progressing 状态强制显示成
        // Idle（图标被吞）。HotPot 按触发区直接驱动这两个方法补上该标志。
        public static readonly MethodInfo ClientCookingEnterRegionMethod = Safe(delegate
        {
            return ClientCookingHandlerType != null
                ? ClientCookingHandlerType.GetMethod("EnterCookingRegion", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo ClientCookingExitRegionMethod = Safe(delegate
        {
            return ClientCookingHandlerType != null
                ? ClientCookingHandlerType.GetMethod("ExitCookingRegion", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });

        public static readonly MethodInfo ServerGetCookingProgressMethod = Safe(delegate
        {
            return ServerCookingHandlerType != null
                ? ServerCookingHandlerType.GetMethod("GetCookingProgress", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo ServerGetMixingProgressMethod = Safe(delegate
        {
            return ServerMixingHandlerType != null
                ? ServerMixingHandlerType.GetMethod("GetMixingProgress", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo ClientGetCookingProgressMethod = Safe(delegate
        {
            return ClientCookingHandlerType != null
                ? ClientCookingHandlerType.GetMethod("GetCookingProgress", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo ClientGetMixingProgressMethod = Safe(delegate
        {
            return ClientMixingHandlerType != null
                ? ClientMixingHandlerType.GetMethod("GetMixingProgress", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });

        // 同步消息字段（CookingStateMessage / MixingStateMessage 全 public）
        public static readonly FieldInfo ServerCookingDataField = Field(ServerCookingHandlerType, "m_ServerData");
        public static readonly Type CookingStateMessageType = Find("CookingStateMessage");
        public static readonly FieldInfo CookingMsgProgressField = Field(CookingStateMessageType, "m_cookingProgress");
        public static readonly FieldInfo CookingMsgStateField = Field(CookingStateMessageType, "m_cookingState");
        public static readonly FieldInfo ServerMixingDataField = Field(ServerMixingHandlerType, "m_serverData");
        public static readonly Type MixingStateMessageType = Find("MixingStateMessage");
        public static readonly FieldInfo MixingMsgProgressField = Field(MixingStateMessageType, "m_mixingProgress");
        public static readonly FieldInfo MixingMsgStateField = Field(MixingStateMessageType, "m_mixingState");

        // 状态变更回调（ServerCookingHandler 私有事件 / ServerMixingHandler 公有字段）
        public static readonly FieldInfo ServerCookingStateChangedField = Field(ServerCookingHandlerType, "m_cookingStateChangedCallback");
        public static readonly FieldInfo ServerMixingStateChangedField = Field(ServerMixingHandlerType, "m_stateChangedCallback");

        // 嵌套枚举（CookedCompositeOrderNode.CookingProgress / MixedCompositeOrderNode.MixingProgress /
        // CookingUIController.State）——按名取值，勿依赖枚举数值顺序以外的信息。
        public static readonly Type CookingProgressEnum = Safe(delegate
        {
            var owner = Find("CookedCompositeOrderNode");
            return owner != null ? owner.GetNestedType("CookingProgress") : null;
        });
        public static readonly Type MixingProgressEnum = Safe(delegate
        {
            var owner = Find("MixedCompositeOrderNode");
            return owner != null ? owner.GetNestedType("MixingProgress") : null;
        });
        public static readonly Type UIStateEnum = Safe(delegate
        {
            var owner = Find("CookingUIController");
            return owner != null ? owner.GetNestedType("State") : null;
        });

        // Harmony 目标：阈值判定与 UI 换算（vanilla 硬编码 煮糊=2×煮熟 / 过混=2×混合）
        public static readonly MethodInfo CookingHandlerGetCookedStateMethod = Safe(delegate
        {
            return CookingHandlerType != null
                ? CookingHandlerType.GetMethod("GetCookedOrderState", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(float) }, null)
                : null;
        });
        public static readonly MethodInfo MixingHandlerGetMixedStateMethod = Safe(delegate
        {
            return MixingHandlerType != null
                ? MixingHandlerType.GetMethod("GetMixedOrderState", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(float) }, null)
                : null;
        });
        public static readonly MethodInfo ServerMixingIsOverMixedMethod = Safe(delegate
        {
            return ServerMixingHandlerType != null
                ? ServerMixingHandlerType.GetMethod("IsOverMixed", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo ClientCookingIsBurningMethod = Safe(delegate
        {
            return ClientCookingHandlerType != null
                ? ClientCookingHandlerType.GetMethod("IsBurning", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo ClientMixingIsOverMixedMethod = Safe(delegate
        {
            return ClientMixingHandlerType != null
                ? ClientMixingHandlerType.GetMethod("IsOverMixed", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo ServerCookingSetProgressMethod = Safe(delegate
        {
            return ServerCookingHandlerType != null
                ? ServerCookingHandlerType.GetMethod("SetCookingProgress", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(float) }, null)
                : null;
        });
        public static readonly MethodInfo ServerMixingSetProgressMethod = Safe(delegate
        {
            return ServerMixingHandlerType != null
                ? ServerMixingHandlerType.GetMethod("SetMixingProgress", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(float) }, null)
                : null;
        });
        public static readonly MethodInfo ClientCookingApplyUpdateMethod = Safe(delegate
        {
            var serialisable = Find("Team17.Online.Multiplayer.Messaging.Serialisable");
            return serialisable != null && ClientCookingHandlerType != null
                ? ClientCookingHandlerType.GetMethod("ApplyServerUpdate", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { serialisable }, null)
                : null;
        });
        public static readonly MethodInfo ClientMixingApplyUpdateMethod = Safe(delegate
        {
            var serialisable = Find("Team17.Online.Multiplayer.Messaging.Serialisable");
            return serialisable != null && ClientMixingHandlerType != null
                ? ClientMixingHandlerType.GetMethod("ApplyServerUpdate", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { serialisable }, null)
                : null;
        });

        // 客户端进度 UI（ClientCookingHandler.m_gui / ClientMixingHandler.m_progressUI）
        public static readonly FieldInfo ClientCookingGuiField = Field(ClientCookingHandlerType, "m_gui");
        public static readonly FieldInfo ClientMixingUiField = Field(ClientMixingHandlerType, "m_progressUI");
        public static readonly MethodInfo UiSetOverDoingMethod = Safe(delegate
        {
            var ui = Find("CookingUIController");
            return ui != null
                ? ui.GetMethod("SetOverDoingAmount", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(float) }, null)
                : null;
        });
        public static readonly MethodInfo ClampedRemapMethod = Safe(delegate
        {
            var mathUtils = Find("MathUtils");
            return mathUtils != null
                ? mathUtils.GetMethod("ClampedRemap", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(float), typeof(float), typeof(float), typeof(float), typeof(float) }, null)
                : null;
        });

        public static readonly Type ServerIngredientContainerType = Find("ServerIngredientContainer");
        public static readonly Type ServerPlateType = Find("ServerPlate");
        public static readonly Type ServerPreparationContainerType = Find("ServerPreparationContainer");
        public static readonly Type ServerMixableContainerType = Find("ServerMixableContainer");
        public static readonly Type ServerCookableContainerType = Find("ServerCookableContainer");
        public static readonly Type PreparationContainerType = Find("PreparationContainer");
        public static readonly Type AssembledNodeTransferType = Find("AssembledNodeTransfer");
        public static readonly Type IngredientAssembledNodeType = Find("IngredientAssembledNode");
        public static readonly Type IIngredientContentsType = Find("IIngredientContents");
        public static readonly Type ICarrierPlacementType = Find("ICarrierPlacement");
        public static readonly Type ICarrierType = Find("ICarrier");
        public static readonly Type IBaseCookableType = Find("IBaseCookable");
        public static readonly Type ContainerTransferBehaviourType = Find("IContainerTransferBehaviour");
        public static readonly MethodInfo ICarrierInspectCarriedMethod = Safe(delegate
        {
            return ICarrierPlacementType != null
                ? ICarrierPlacementType.GetMethod("InspectCarriedItem", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo PrepGetOrderDefinitionMethod = Safe(delegate
        {
            return PreparationContainerType != null && IIngredientContentsType != null && IBaseCookableType != null
                ? PreparationContainerType.GetMethod("GetOrderDefinitionOfCarriedItem",
                    BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(GameObject), IIngredientContentsType, IBaseCookableType }, null)
                : null;
        });
        public static readonly MethodInfo ServerPrepHandlePlacementMethod = Safe(delegate
        {
            var placementContextType = Find("PlacementContext");
            return ServerPreparationContainerType != null && ICarrierPlacementType != null && placementContextType != null
                ? ServerPreparationContainerType.GetMethod("HandlePlacement",
                    BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { ICarrierPlacementType, typeof(Vector2), placementContextType }, null)
                : null;
        });
        public static readonly MethodInfo ClientIngredientHasContentsMethod = Safe(delegate
        {
            var t = Find("ClientIngredientContainer");
            return t != null
                ? t.GetMethod("HasContents", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo ClientCookableGetOrderCompositionMethod = Safe(delegate
        {
            var t = Find("ClientCookableContainer");
            return t != null
                ? t.GetMethod("GetOrderComposition", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo ClientContainerCanTransferMethod = Safe(delegate
        {
            return ContainerTransferBehaviourType != null && IIngredientContentsType != null
                ? ContainerTransferBehaviourType.GetMethod("CanTransferToContainer",
                    BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { IIngredientContentsType }, null)
                : null;
        });

        public static readonly FieldInfo ServerPlateIngredientField = Field(ServerPlateType, "m_ingredientContainer");
        public static readonly MethodInfo ServerPlateIsReservedMethod = Safe(delegate
        {
            return ServerPlateType != null
                ? ServerPlateType.GetMethod("IsReserved", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly FieldInfo ServerPrepItemContainerField =
            Field(ServerPreparationContainerType, "m_itemContainer");
        public static readonly FieldInfo ServerPrepContainerField =
            Field(ServerPreparationContainerType, "m_preparationContainer");
        public static readonly FieldInfo PrepIngredientOrderNodeField =
            Field(PreparationContainerType, "m_ingredientOrderNode");

        public static readonly MethodInfo ServerPlateCanTransferMethod = Safe(delegate
        {
            return ServerPlateType != null && IIngredientContentsType != null
                ? ServerPlateType.GetMethod("CanTransferToContainer", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { IIngredientContentsType }, null)
                : null;
        });
        public static readonly MethodInfo ServerPrepCanTransferMethod = Safe(delegate
        {
            return ServerPreparationContainerType != null && IIngredientContentsType != null
                ? ServerPreparationContainerType.GetMethod("CanTransferToContainer",
                    BindingFlags.Public | BindingFlags.Instance, null, new[] { IIngredientContentsType }, null)
                : null;
        });
        public static readonly MethodInfo ServerPrepTransferMethod = Safe(delegate
        {
            return ServerPreparationContainerType != null && ICarrierPlacementType != null
                && IIngredientContentsType != null
                ? ServerPreparationContainerType.GetMethod("TransferToContainer",
                    BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { ICarrierPlacementType, IIngredientContentsType, typeof(bool) }, null)
                : null;
        });

        public static readonly MethodInfo IngredientGetContentsCountMethod = Safe(delegate
        {
            return ServerIngredientContainerType != null
                ? ServerIngredientContainerType.GetMethod("GetContentsCount",
                    BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo IngredientGetContentsMethod = Safe(delegate
        {
            return ServerIngredientContainerType != null
                ? ServerIngredientContainerType.GetMethod("GetContents",
                    BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo IngredientGetContentsElementMethod = Safe(delegate
        {
            return ServerIngredientContainerType != null
                ? ServerIngredientContainerType.GetMethod("GetContentsElement",
                    BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(int) }, null)
                : null;
        });
        public static readonly MethodInfo IngredientAddIngredientMethod = Safe(delegate
        {
            var nodeType = Find("AssembledDefinitionNode");
            return ServerIngredientContainerType != null && nodeType != null
                ? ServerIngredientContainerType.GetMethod("AddIngredient",
                    BindingFlags.Public | BindingFlags.Instance, null, new[] { nodeType }, null)
                : null;
        });
        public static readonly MethodInfo IngredientRemoveIngredientMethod = Safe(delegate
        {
            return ServerIngredientContainerType != null
                ? ServerIngredientContainerType.GetMethod("RemoveIngredient",
                    BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(int) }, null)
                : null;
        });
        public static readonly MethodInfo IngredientCanAddIngredientMethod = Safe(delegate
        {
            var nodeType = Find("AssembledDefinitionNode");
            return ServerIngredientContainerType != null && nodeType != null
                ? ServerIngredientContainerType.GetMethod("CanAddIngredient",
                    BindingFlags.Public | BindingFlags.Instance, null, new[] { nodeType }, null)
                : null;
        });
        public static readonly Type PlacementContainerType = Find("PlacementContainer");
        public static readonly Type ServerPlacementContainerType = Find("ServerPlacementContainer");
        public static readonly Type NetworkUtilsType = Find("NetworkUtils");
        public static readonly MethodInfo ServerSpawnPrefabMethod = Safe(delegate
        {
            return NetworkUtilsType != null
                ? NetworkUtilsType.GetMethod("ServerSpawnPrefab", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(GameObject), typeof(GameObject) }, null)
                : null;
        });
        public static readonly MethodInfo GetPrefabForNodeMethod = Safe(delegate
        {
            // 不能引用后置声明的 OrderToPrefabLookupType（静态初始化按文本顺序，
            // 初始化期必为 null——曾致本字段永久 null、节点→prefab 全灭）；此处自查。
            var lookupType = Find("OrderToPrefabLookup");
            return lookupType != null
                ? lookupType.GetMethod("GetPrefabForNode",
                    BindingFlags.Public | BindingFlags.Instance, null, new[] { Find("AssembledDefinitionNode") }, null)
                : null;
        });
        public static readonly MethodInfo ServerBackpackDispenserHandlePickupMethod = Safe(delegate
        {
            var t = Find("ServerBackpackDispenser");
            return t != null
                ? t.GetMethod("HandlePickup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });
        public static readonly MethodInfo ServerPlacementHandlePlacementMethod = Safe(delegate
        {
            return ServerPlacementContainerType != null
                ? ServerPlacementContainerType.GetMethod("HandlePlacement",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });
        public static readonly MethodInfo IngredientCanTakeContentsMethod = Safe(delegate
        {
            var nodeType = Find("AssembledDefinitionNode");
            return IIngredientContentsType != null && nodeType != null
                ? IIngredientContentsType.GetMethod("CanTakeContents",
                    BindingFlags.Public | BindingFlags.Instance, null, new[] { nodeType.MakeArrayType() }, null)
                : null;
        });

        public static readonly ConstructorInfo IngredientAssembledNodeCtor = Safe(delegate
        {
            var orderNodeType = Find("IngredientOrderNode");
            return IngredientAssembledNodeType != null && orderNodeType != null
                ? IngredientAssembledNodeType.GetConstructor(new[] { orderNodeType })
                : null;
        });
        public static readonly MethodInfo AssembledCanCombineMethod = Safe(delegate
        {
            return AssembledNodeTransferType != null && IIngredientContentsType != null
                ? AssembledNodeTransferType.GetMethod("CanCombineWithContents",
                    BindingFlags.Public | BindingFlags.Static,
                    null, new[] { Find("AssembledDefinitionNode"), IIngredientContentsType }, null)
                : null;
        });
        public static readonly MethodInfo AssembledCombineMethod = Safe(delegate
        {
            return AssembledNodeTransferType != null && IIngredientContentsType != null
                ? AssembledNodeTransferType.GetMethod("CombineWithContents",
                    BindingFlags.Public | BindingFlags.Static,
                    null, new[] { Find("AssembledDefinitionNode"), IIngredientContentsType, typeof(bool) }, null)
                : null;
        });
        public static readonly MethodInfo AssembledSimplifyMethod = Safe(delegate
        {
            var nodeType = Find("AssembledDefinitionNode");
            return nodeType != null
                ? nodeType.GetMethod("Simpilfy", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo CarrierDestroyCarriedMethod = Safe(delegate
        {
            return ICarrierPlacementType != null
                ? ICarrierPlacementType.GetMethod("DestroyCarriedItem",
                    BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null)
                : null;
        });

        public static readonly MethodInfo HasContentsMethod = Safe(delegate
        {
            // 定义在 IngredientContainer 基类上（public），按声明类型查找。
            var owner = ServerIngredientContainerType != null ? ServerIngredientContainerType.BaseType : null;
            if (owner != null && owner.Name == "IngredientContainer")
                return owner.GetMethod("HasContents", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null);
            return ServerIngredientContainerType != null
                ? ServerIngredientContainerType.GetMethod("HasContents", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });

        public static readonly Type WokEffectsType = Find("ClientWokEffectsCosmeticDecisions");
        public static readonly MethodInfo WokEnterMethod = Safe(delegate
        {
            return WokEffectsType != null
                ? WokEffectsType.GetMethod("EnterCookingRegion", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo WokExitMethod = Safe(delegate
        {
            return WokEffectsType != null
                ? WokEffectsType.GetMethod("ExitCookingRegion", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });

        // ---- 火锅：汤面高度兜底（ContentsCosmeticDecisions / 容器容量 / 内容物，
        //      2026-09-03 从旧 LayoutRuntimeHotPot.FixSoupLevel 移植） ----
        public static readonly Type ContentsCosmeticType = Find("ContentsCosmeticDecisions");
        public static readonly FieldInfo ContentsObjectField = Field(ContentsCosmeticType, "m_contentsObject");
        public static readonly FieldInfo ContentsYEmptyField = Field(ContentsCosmeticType, "m_contentsYPositionWhenEmpty");
        public static readonly FieldInfo ContentsYFullField = Field(ContentsCosmeticType, "m_contentsYPositionWhenFull");
        public static readonly FieldInfo ContentsGameObjectField = Field(ContentsCosmeticType, "m_gameObject");
        public static readonly Type ClientIngredientContainerType = Find("ClientIngredientContainer");
        // 仅用于 v14 的「大锅实体注册自检」：这两个同步器是否挂上，直接对应
        // 「食材能不能丢进去」与「汤面会不会一开局就显示」（ClientContentsCosmetic
        // Decisions.StartSynchronising 的 m_contentsObject.SetActive(false) 是汤面
        // 唯一的隐藏点，没挂 = 开局就有汤）。
        public static readonly Type ClientCookableContainerType = Find("ClientCookableContainer");
        public static readonly Type ClientContentsCosmeticType = Find("ClientContentsCosmeticDecisions");
        // 可移动锅烧糊视觉兜底（2026-10-26）：ClientCookingHandler 的
        // IClientCookingNotifed 通知在装配锅上偶发未到达 ContentsCosmetic，
        // HotPot 直接调用这两个公开回调（幂等；vanilla 正常时结果一致）。
        public static readonly Type ClientCookingEffectsType = Find("ClientCookingEffectsCosmeticDecisions");
        public static readonly MethodInfo ClientContentsCookingPropChangedMethod = Safe(delegate
        {
            return ClientContentsCosmeticType != null
                ? ClientContentsCosmeticType.GetMethod("OnCookingPropChanged", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(float) }, null)
                : null;
        });
        public static readonly MethodInfo ClientCookingEffectsPropChangedMethod = Safe(delegate
        {
            return ClientCookingEffectsType != null
                ? ClientCookingEffectsType.GetMethod("OnCookingPropChanged", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(float) }, null)
                : null;
        });
        public static readonly MethodInfo GetContentsMethod = Safe(delegate
        {
            return ClientIngredientContainerType != null
                ? ClientIngredientContainerType.GetMethod("GetContents", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });

        // ---- 火锅：锅内视觉残留兜底（2026-09-14） ----
        // WokCosmeticDecisions（漂浮食材模型）实例由 ClientCookableContainer 挂在锅视觉根下，
        // m_container 是其生成内容物的父节点（基类 MealCosmeticDecisions protected 字段）。
        // IClientOrderDefinition 用于沿父级找回所属锅（镜像 FindOrderDefinition 上溯）。
        public static readonly Type MealCosmeticType = Find("MealCosmeticDecisions");
        public static readonly FieldInfo MealContainerField = Field(MealCosmeticType, "m_container");
        public static readonly Type ClientOrderDefinitionType = Find("IClientOrderDefinition");
        // 注：容量字段统一走 IngredientCapacityField（声明于 IngredientContainer，见下方
        // 「锅具容量」段）。此处曾有一个 ContainerCapacityField，按
        // ServerIngredientContainer.BaseType 找 m_capacity——而 ServerIngredientContainer
        // 是 ServerSynchroniserBase 的子类、只【持有】IngredientContainer 引用
        // （ServerIngredientContainer.cs:41-45），基类名判断永远不成立 ⇒ 常年为 null
        // ⇒ HotPot.RelayoutContents 每次早退（汤面高度重摆从未生效）。已删除（2026-09-15）。

        // ---- 火锅：煮熟提示音 ----
        public static readonly Type GameUtilsType = Find("GameUtils");
        public static readonly Type GameOneShotAudioTagType = Find("GameOneShotAudioTag");
        public static readonly MethodInfo TriggerAudioMethod = Safe(delegate
        {
            return GameUtilsType != null && GameOneShotAudioTagType != null
                ? GameUtilsType.GetMethod("TriggerAudio", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { GameOneShotAudioTagType, typeof(int) }, null)
                : null;
        });
        public static readonly object ImCookedTag = Safe(delegate
        {
            return GameOneShotAudioTagType != null ? Enum.Parse(GameOneShotAudioTagType, "ImCooked") : null;
        });

        // ---- 锅具/火锅内容物：CookedCompositeAssembledNode 空烹饪步骤守卫 ----
        // 关卡 RecipeMatchList 未登记 DLC 烹饪步骤（如火锅 HotPot uID=20069）时，
        // 客户端反序列化得到的节点 m_cookingStep = null，宿主 IsMatch 直接读
        // .m_uID → NRE（2026-11-12 大勺连续取放火锅内容物实证）。
        public static readonly Type CookedCompositeAssembledNodeType = Find("CookedCompositeAssembledNode");
        public static readonly FieldInfo CookedCompositeStepField =
            Field(CookedCompositeAssembledNodeType, "m_cookingStep");

        // ---- 火锅：DLC04 循环音兜底（Client 同步器缺失时由 HotPot 接管）----
        // 真机上宿主 ClientCookingRegion / ClientWokEffectsCosmeticDecisions 负责
        // StartAudio/StopAudio（Embers/Flames）。若材质化的锅灶 child 未被网络实体
        // 扫描纳入，这两个同步器不会挂载 → 全程静音。此时由 HotPot 按同一门控直接
        // 驱动循环音；宿主同步器存在时整段跳过，不会双播。
        public static readonly Type GameLoopingAudioTagType = Find("GameLoopingAudioTag");
        public static readonly MethodInfo StartAudioMethod = Safe(delegate
        {
            return GameUtilsType != null && GameLoopingAudioTagType != null
                ? GameUtilsType.GetMethod("StartAudio", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { GameLoopingAudioTagType, typeof(object), typeof(int) }, null)
                : null;
        });
        public static readonly MethodInfo StopAudioMethod = Safe(delegate
        {
            return GameUtilsType != null && GameLoopingAudioTagType != null
                ? GameUtilsType.GetMethod("StopAudio", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { GameLoopingAudioTagType, typeof(object) }, null)
                : null;
        });
        public static readonly object Dlc04EmbersTag = Safe(delegate
        {
            return GameLoopingAudioTagType != null ? Enum.Parse(GameLoopingAudioTagType, "DLC_04_Embers") : null;
        });

        // 自带音源走原版 AudioSourceMixerAssignment 的取法。只缓存反射信息，不跨场景持有混音器。
        public static readonly Type AudioManagerType = Find("AudioManager");
        public static readonly MethodInfo RequestAudioManagerMethod = Safe(delegate
        {
            if (GameUtilsType == null || AudioManagerType == null)
                return null;
            var request = GameUtilsType.GetMethod("RequestManager", BindingFlags.Public | BindingFlags.Static,
                null, Type.EmptyTypes, null);
            return request != null ? request.MakeGenericMethod(AudioManagerType) : null;
        });
        public static readonly FieldInfo AudioMixerField = Field(AudioManagerType, "m_audioMixer");

        /// <summary>GameUtils.InstantiateUIController(GameObject, string)（热水器进度条用）。</summary>
        public static readonly MethodInfo InstantiateUIControllerMethod = Safe(delegate
        {
            return GameUtilsType != null
                ? GameUtilsType.GetMethod("InstantiateUIController", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(GameObject), typeof(string) }, null)
                : null;
        });
        // ---- 脏茶杯合并（DirtyTeacupMergeWatcher 用；NetworkUtilsType 见前文） ----
        public static readonly MethodInfo NetworkUtilsSpawnPrefabMethod = Safe(delegate
        {
            return NetworkUtilsType != null
                ? NetworkUtilsType.GetMethod("ServerSpawnPrefab", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(GameObject), typeof(GameObject), typeof(Vector3), typeof(Quaternion) }, null)
                : null;
        });
        public static readonly MethodInfo NetworkUtilsDestroyObjectMethod = Safe(delegate
        {
            return NetworkUtilsType != null
                ? NetworkUtilsType.GetMethod("DestroyObject", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(GameObject) }, null)
                : null;
        });

        // ---- 可移动火锅：载具 / 会话 / 网格 ----
        public static readonly Type PushableObjectType = Find("PushableObject");
        public static readonly Type PilotMovementType = Find("ServerPilotMovement");
        public static readonly FieldInfo PilotGridTargetField = Field(PilotMovementType, "m_gridTarget");
        public static readonly FieldInfo PilotGridManagerField = Field(PilotMovementType, "m_gridManager");
        public static readonly FieldInfo PilotMinField = Field(PilotMovementType, "m_min");
        public static readonly FieldInfo PilotMaxField = Field(PilotMovementType, "m_max");
        public static readonly FieldInfo PilotExtentsField = Field(PilotMovementType, "m_extents");
        public static readonly FieldInfo PilotColliderField = Field(PilotMovementType, "m_collider");

        public static readonly Type RigidbodyMotionType = Find("RigidbodyMotion");
        public static readonly MethodInfo SetKinematicMethod = Safe(delegate
        {
            return RigidbodyMotionType != null
                ? RigidbodyMotionType.GetMethod("SetKinematic", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(bool) }, null)
                : null;
        });

        public static readonly Type ServerSessionInteractableType = Find("ServerSessionInteractable");
        public static readonly FieldInfo SessionField = Field(ServerSessionInteractableType, "m_session");
        public static readonly MethodInfo ServerSessionOnEndedMethod = Safe(delegate
        {
            return ServerSessionInteractableType != null
                ? ServerSessionInteractableType.GetMethod("OnSessionEnded",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });

        // ---- 摇杆灯（JoystickMarkerLink）：Terminal 会话半组件（占用状态轮询） ----
        public static readonly Type ServerTerminalType = Find("ServerTerminal");
        public static readonly Type ClientTerminalType = Find("ClientTerminal");
        public static readonly Type ClientSessionInteractableType = Find("ClientSessionInteractable");
        public static readonly FieldInfo ClientSessionField = Field(ClientSessionInteractableType, "m_session");

        public static readonly Type ServerPushableObjectType = Find("ServerPushableObject");

        // PushableObject 成员（会话判定 / 抓取点）
        public static readonly FieldInfo PushableUseAttachPointsField = Field(PushableObjectType, "m_UseAttachPoints");
        public static readonly FieldInfo PushableAttachPointsField = Field(PushableObjectType, "m_AttachPoints");
        public static readonly FieldInfo PushableCentrePointField = Field(PushableObjectType, "m_CentrePoint");
        public static readonly FieldInfo PushableFakeColliderField = Field(PushableObjectType, "m_fakePlayerCollider");
        public static readonly MethodInfo PushableIsAttachedMethod = Safe(delegate
        {
            return PushableObjectType != null
                ? PushableObjectType.GetMethod("IsAttached", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(Transform) }, null)
                : null;
        });
        public static readonly Type ParentableInterfaceType = Safe(delegate
        {
            // 接口也走 Find（按名可寻）
            var t = Type.GetType("IParentable, Assembly-CSharp");
            if (t != null)
                return t;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm == null)
                    continue;
                t = asm.GetType("IParentable", false);
                if (t != null)
                    return t;
            }
            return null;
        });
        public static readonly MethodInfo GetAttachPointMethod = Safe(delegate
        {
            return ParentableInterfaceType != null
                ? ParentableInterfaceType.GetMethod("GetAttachPoint", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(GameObject) }, null)
                : null;
        });
        public static readonly Type DynamicLandscapeParentingType = Find("DynamicLandscapeParenting");
        public static readonly MethodInfo IsLocallyControlledMethod = Safe(delegate
        {
            // 具体类 PlayerIDProvider 上的公共方法（PlayerIDProvider.cs:40）。
            // 曾错写成反射 "IPlayerIDProvider" 接口——宿主根本没有这个接口
            //（PlayerControls.PlayerIDProvider 属性返回的就是具体类，PlayerControls.cs:392），
            // 于是常年为 null，PushableVoidFall 的本地玩家判定一直走兜底分支。
            var t = Find("PlayerIDProvider");
            return t != null
                ? t.GetMethod("IsLocallyControlled", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });

        public static readonly Type ContentsDisposalType = Find("ServerContentsDisposalBehaviour");
        public static readonly Type IDisposerInterfaceType = Find("IDisposer");
        public static readonly MethodInfo AddToDisposerMethod = Safe(delegate
        {
            return ContentsDisposalType != null && IDisposerInterfaceType != null
                ? ContentsDisposalType.GetMethod("AddToDisposer",
                    BindingFlags.Public | BindingFlags.Instance, null,
                    new[] { IDisposerInterfaceType }, null)
                : null;
        });
        public static readonly Type RespawnColliderType = Find("RespawnCollider");
        public static readonly MethodInfo PilotAssignPlayerMethod = Safe(delegate
        {
            return PilotMovementType != null
                ? PilotMovementType.GetMethod("AssignPlayer", BindingFlags.Public | BindingFlags.Instance)
                : null;
        });
        public static readonly FieldInfo PilotControlSchemeField = Field(PilotMovementType, "m_controlScheme");
        public static readonly FieldInfo PilotMovementObjField = Field(PilotMovementType, "m_pilotMovement");
        public static readonly MethodInfo PilotUpdateSynchronisingMethod = Safe(delegate
        {
            return PilotMovementType != null
                ? PilotMovementType.GetMethod("UpdateSynchronising",
                    BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo PilotStartSynchronisingMethod = Safe(delegate
        {
            return PilotMovementType != null
                ? PilotMovementType.GetMethod("StartSynchronising",
                    BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(Component) }, null)
                : null;
        });

        public static readonly Type PilotMovementVanillaType = Find("PilotMovement");
        public static readonly PropertyInfo PilotRigidbodyMotionProperty =
            Prop(PilotMovementVanillaType, "RigidbodyMotion");
        public static readonly MethodInfo RigidbodySetVelocityMethod = Safe(delegate
        {
            return RigidbodyMotionType != null
                ? RigidbodyMotionType.GetMethod("SetVelocity", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(Vector3) }, null)
                : null;
        });

        public static readonly Type ControlSchemeDataType = Safe(delegate
        {
            var pc = Find("PlayerControls");
            return pc != null ? pc.GetNestedType("ControlSchemeData", BindingFlags.Public) : null;
        });
        public static readonly FieldInfo ControlSchemeControlsField = Field(ControlSchemeDataType, "m_controls");

        public static readonly Type ClientPilotMovementType = Find("ClientPilotMovement");
        public static readonly MethodInfo ClientPilotAssignAvatarMethod = Safe(delegate
        {
            return ClientPilotMovementType != null
                ? ClientPilotMovementType.GetMethod("AssignAvatar",
                    BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(GameObject) }, null)
                : null;
        });

        public static readonly Type GridManagerType = Find("GridManager");
        public static readonly Type GridIndexType = Find("GridIndex");
        public static readonly MethodInfo GridDeoccupyMethod = Safe(delegate
        {
            return GridManagerType != null
                ? GridManagerType.GetMethod("DeoccupyGridRegion", BindingFlags.Public | BindingFlags.Instance, null,
                    new[] { GridIndexType, GridIndexType }, null)
                : null;
        });
        public static readonly MethodInfo GridTryOccupyMethod = Safe(delegate
        {
            return GridManagerType != null
                ? GridManagerType.GetMethod("TryOccupyGridRegion", BindingFlags.Public | BindingFlags.Instance, null,
                    new[] { GridIndexType, GridIndexType, typeof(GameObject) }, null)
                : null;
        });
        public static readonly MethodInfo GridLocationFromPosMethod = Safe(delegate
        {
            return GridManagerType != null
                ? GridManagerType.GetMethod("GetGridLocationFromPos", BindingFlags.Public | BindingFlags.Instance, null,
                    new[] { typeof(Vector3) }, null)
                : null;
        });
        public static readonly MethodInfo GridNearestPositionMethod = Safe(delegate
        {
            return GridManagerType != null
                ? GridManagerType.GetMethod("GetNearestGridPosition", BindingFlags.Public | BindingFlags.Instance, null,
                    new[] { typeof(Vector3) }, null)
                : null;
        });

        // ---- 可移动火锅：玩家脱离恢复 ----
        public static readonly Type PlayerControlsType = Find("PlayerControls");
        public static readonly FieldInfo PlayerGroundCastField = Field(PlayerControlsType, "m_groundCast");
        public static readonly FieldInfo PlayerApplyGravityField = Field(PlayerControlsType, "m_bApplyGravity");
        public static readonly PropertyInfo PlayerIDProviderProperty = Prop(PlayerControlsType, "PlayerIDProvider");
        public static readonly Type GroundCastType = Find("GroundCast");
        public static readonly MethodInfo GroundCastClearMethod = Safe(delegate
        {
            return GroundCastType != null
                ? GroundCastType.GetMethod("ClearGround", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly MethodInfo GroundCastForceUpdateMethod = Safe(delegate
        {
            return GroundCastType != null
                ? GroundCastType.GetMethod("ForceUpdateNow", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });

        // ---- 世界地图装饰 ----
        public static readonly Type WorldMapOptimizerType = Find("WorldMapSceneryOptimizer");
        public static readonly PropertyInfo OptimizerMeshProperty = Prop(WorldMapOptimizerType, "Mesh");
        public static readonly MethodInfo OptimizerEndMethod = Safe(delegate
        {
            return WorldMapOptimizerType != null
                ? WorldMapOptimizerType.GetMethod("End", BindingFlags.Public | BindingFlags.Instance, null,
                    new[] { Find("FlipDirection") }, null)
                : null;
        });
        public static readonly object FlipUnfold = Safe(delegate
        {
            var t = Find("FlipDirection");
            return t != null ? Enum.Parse(t, "Unfold") : null;
        });

        // ---- 按钮复位（TriggerDisableScript 数据 + Interactable 状态轮询） ----
        public static readonly Type TriggerDisableType = Find("TriggerDisableScript");
        public static readonly FieldInfo DisableScriptField = Field(TriggerDisableType, "m_script");
        public static readonly FieldInfo DisableEnableTriggerField = Field(TriggerDisableType, "m_enableTrigger");
        public static readonly FieldInfo DisableDisableTriggerField = Field(TriggerDisableType, "m_disableTrigger");

        // ---- 热水器（Kettle；vanilla 类型，2026-10-26） ----
        //  TriggerTimer.m_CookingUIPrefab：prefab 留空（无法直引 bundle 资产），
        //  运行时由 Kettle 组件经 CookingUI 供给 SO（common04 _supplies）注入。
        /// <summary>Harmony 目标：热水器接水门禁。ServerPlacementItemSpawner.
        /// CanHandlePlacement（bool，参数含 ICarrier/PlacementContext 宿主类型，
        /// 编译期不可引用，按名取方法）；前缀按 Kettle.AllowFill 拦截。</summary>
        public static readonly MethodInfo ServerPlacementCanHandleMethod = Safe(delegate
        {
            var t = Find("ServerPlacementItemSpawner");
            return t != null
                ? t.GetMethod("CanHandlePlacement", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });
        public static readonly MethodInfo ServerPlacementHandleMethod = Safe(delegate
        {
            var t = Find("ServerPlacementItemSpawner");
            return t != null
                ? t.GetMethod("HandlePlacement", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });
        public static readonly MethodInfo ClientPlacementApplyEventMethod = Safe(delegate
        {
            var t = Find("ClientPlacementItemSpawner");
            return t != null
                ? t.GetMethod("ApplyServerEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });

        // ---- 自动步道定时反转（TravelatorReverser；vanilla 类型） ----
        public static readonly Type TravelatorType = Find("Travelator");

        // ---- 按钮控速（ButtonSpeedControl；vanilla 类型，2026-10-14） ----
        //  Travelator.m_speed（public）+ 私有 SetSpeedOnMaterial()（改速后必须重写
        //  材质 _speed，否则皮带纹理滚动与推人速度脱节）；ConveyorStation.
        //  m_conveySpeed（public，ServerConveyorStation.RefreshStartConveying 每次
        //  投递开始时读取 1/速度 为时长——运行时改写对在途投递零影响）。
        public static readonly FieldInfo TravelatorSpeedField = Field(TravelatorType, "m_speed");
        public static readonly MethodInfo TravelatorSetSpeedOnMaterialMethod = Safe(delegate
        {
            return TravelatorType != null
                ? TravelatorType.GetMethod("SetSpeedOnMaterial",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly Type ConveyorStationType = Find("ConveyorStation");
        public static readonly FieldInfo ConveyorSpeedField = Field(ConveyorStationType, "m_conveySpeed");

        // ---- 按钮生成器批次（ButtonSpawnerBatch；vanilla 类型，2026-10-14） ----
        //  守卫镜像 ServerTriggerAttachedSpawn.OnTrigger(:42)：落点站 HasItem() 或
        //  IConveyenceReceiver.IsReceiving() 时不送。m_trigger 名从 TriggerAttachedSpawn
        //  实例读（原生 prefab 默认值，绝不硬编码）。
        public static readonly Type TriggerAttachedSpawnType = Find("TriggerAttachedSpawn");
        public static readonly FieldInfo AttachedSpawnTriggerField = Field(TriggerAttachedSpawnType, "m_trigger");
        public static readonly Type ServerTriggerAttachedSpawnType = Find("ServerTriggerAttachedSpawn");
        public static readonly FieldInfo ServerAttachedSpawnStationField =
            Field(ServerTriggerAttachedSpawnType, "m_attachStation");
        public static readonly FieldInfo ServerAttachedSpawnReceiverField =
            Field(ServerTriggerAttachedSpawnType, "m_conveyenceReceiver");
        public static readonly Type ServerAttachStationType = Find("ServerAttachStation");
        public static readonly MethodInfo AttachStationHasItemMethod = Safe(delegate
        {
            return ServerAttachStationType != null
                ? ServerAttachStationType.GetMethod("HasItem",
                    BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly Type ConveyenceReceiverInterface = Find("IConveyenceReceiver");
        public static readonly MethodInfo ConveyenceIsReceivingMethod = Safe(delegate
        {
            return ConveyenceReceiverInterface != null
                ? ConveyenceReceiverInterface.GetMethod("IsReceiving")
                : null;
        });
        //  TriggerTimer 三个公开序列化字段：ButtonSpawnerBatch 绑定时停用原生
        //  自动循环（防双送；见组件注释——写回烘焙不可行，Reload 会重建 child）。
        public static readonly Type TriggerTimerType = Find("TriggerTimer");
        public static readonly FieldInfo TriggerTimerStartTimingField = Field(TriggerTimerType, "m_startTiming");
        public static readonly FieldInfo TriggerTimerStartTriggerField = Field(TriggerTimerType, "m_startTrigger");
        public static readonly FieldInfo TriggerTimerAtStartField = Field(TriggerTimerType, "m_triggerAtStart");
        /// <summary>TriggerTimer.m_CookingUIPrefab：热水器 prefab 留空（无法直引
        /// bundle 资产），运行时由 CustomStub.Kettle 经供给 SO 注入 bundle47 CookingUI。</summary>
        public static readonly FieldInfo TriggerTimerCookingUiField = Field(TriggerTimerType, "m_CookingUIPrefab");

        // ---- 传送门单向（TeleportalExitOnly；全部 vanilla 类型） ----
        //  Teleportal.m_exitPortal 是方向的唯一来源（public 字段）；
        //  Server/ClientTeleportal 在 StartSynchronising 里把出口的 receivers
        //  缓存进私有 m_exitReceivers（ServerTeleportal.cs:60-63 / ClientTeleportal.cs:51-54），
        //  清 m_exitPortal 若晚于握手则必须同时清缓存，否则该门仍会发送。
        public static readonly Type TeleportalType = Find("Teleportal");
        public static readonly FieldInfo TeleportalExitPortalField = Field(TeleportalType, "m_exitPortal");
        public static readonly Type ServerTeleportalType = Find("ServerTeleportal");
        public static readonly FieldInfo ServerTeleportalExitReceiversField = Field(ServerTeleportalType, "m_exitReceivers");
        public static readonly Type ClientTeleportalType = Find("ClientTeleportal");
        public static readonly FieldInfo ClientTeleportalExitReceiversField = Field(ClientTeleportalType, "m_exitReceivers");

        // ---- Web 储物背包（WebBackpack，3.8.10）：spawnable 双端注册 / 订单节点
        //      解析 / uID 识别 / 食材箱-切分链。字段一律引用本段之前声明的类型
        //      （NetworkUtilsType/ServerIngredientContainerType/GameUtilsType 等），
        //      静态初始化按文本顺序，禁止上移。 ----
        public static readonly MethodInfo RegisterSpawnableMethod = Safe(delegate
        {
            return NetworkUtilsType != null
                ? NetworkUtilsType.GetMethod("RegisterSpawnablePrefab", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(GameObject), typeof(GameObject) }, null)
                : null;
        });
        public static readonly Type OrderDefinitionNodeType = Find("OrderDefinitionNode");
        public static readonly MethodInfo NodeConvertMethod = Safe(delegate
        {
            return OrderDefinitionNodeType != null
                ? OrderDefinitionNodeType.GetMethod("Convert", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly FieldInfo NodeUidField = Field(OrderDefinitionNodeType, "m_uID");
        public static readonly MethodInfo GetAllOrderNodesMethod = Safe(delegate
        {
            return GameUtilsType != null
                ? GameUtilsType.GetMethod("GetAllOrderNodes", BindingFlags.NonPublic | BindingFlags.Static,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly Type WorkableItemType = Find("WorkableItem");
        public static readonly FieldInfo WorkableNextPrefabField = Field(WorkableItemType, "m_nextPrefab");
        public static readonly Type PickupItemSpawnerType = Find("PickupItemSpawner");
        public static readonly FieldInfo PickupItemPrefabField = Field(PickupItemSpawnerType, "m_itemPrefab");
        public static readonly Type IngredientPropertiesType = Find("IngredientPropertiesComponent");
        public static readonly MethodInfo IngredientEmptyMethod = Safe(delegate
        {
            return ServerIngredientContainerType != null
                ? ServerIngredientContainerType.GetMethod("Empty", BindingFlags.Public | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        // IngredientAssembledNode 包裹的订单侧节点（宿主字段名即此拼写）与其 icon。
        public static readonly FieldInfo IngredientAssembledOrderField =
            Field(IngredientAssembledNodeType, "m_ingriedientOrderNode");
        public static readonly Type IngredientOrderNodeType = Find("IngredientOrderNode");
        public static readonly FieldInfo IngredientOrderIconField = Field(IngredientOrderNodeType, "m_iconSprite");
        // 组合节点（成品菜/中间产物）的子节点数组（宫格图标回落用）。
        public static readonly Type CompositeAssembledType = Find("CompositeAssembledNode");
        public static readonly FieldInfo CompositeCompositionField = Field(CompositeAssembledType, "m_composition");
        public static readonly FieldInfo CompositeOptionalField = Field(CompositeAssembledType, "m_optional");
        public static readonly Type AssembledDefinitionNodeType = Find("AssembledDefinitionNode");
        // ---- Web 背包宫格（vanilla 锅具 IngredientsContentsUI 驱动，3.8.11）----
        public static readonly Type IngredientContentsUIContainerType = Find("IngredientContentsUIContainer");
        // 盘族判定（盘子/杯子/马克杯/托盘共用 Plate 组件；面包皮/锅等非盘族容器
        // 不得走「空X接」分支，否则会把背包节点注入面包皮拼成汉堡——2026-10-12 实测）。
        public static readonly Type PlateType = Find("Plate");
        public static readonly MethodInfo UiContainerSetOrderMethod = Safe(delegate
        {
            return IngredientContentsUIContainerType != null && AssembledDefinitionNodeType != null
                ? IngredientContentsUIContainerType.GetMethod("SetOrder",
                    BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { AssembledDefinitionNodeType }, null)
                : null;
        });
        public static readonly MethodInfo UiContainerSetMinimumSizeMethod = Safe(delegate
        {
            return IngredientContentsUIContainerType != null
                ? IngredientContentsUIContainerType.GetMethod("SetMinimumSize",
                    BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(int) }, null)
                : null;
        });
        // 宫格布局（原版 UI 序列化为固定 2 列——16 格会排成 2×8；按容量重设列数/格宽）
        public static readonly Type AnchorGridLayoutGroupType =
            Find("UnityEngine.UI.AnchorGridLayoutGroup");
        public static readonly FieldInfo GridConstraintField = Safe(delegate
        {
            return AnchorGridLayoutGroupType != null
                ? AnchorGridLayoutGroupType.GetField("m_Constraint",
                    BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });
        public static readonly FieldInfo GridConstraintCountField = Safe(delegate
        {
            return AnchorGridLayoutGroupType != null
                ? AnchorGridLayoutGroupType.GetField("m_ConstraintCount",
                    BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });
        public static readonly FieldInfo GridCellSizeField = Safe(delegate
        {
            return AnchorGridLayoutGroupType != null
                ? AnchorGridLayoutGroupType.GetField("m_CellSize",
                    BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });

        // ---- 锅具食材许可表（CookableContainer.m_approvedContentsList） ----
        public static readonly Type CookableContainerType = Find("CookableContainer");
        public static readonly FieldInfo ApprovedContentsField = Field(CookableContainerType, "m_approvedContentsList");
        public static readonly Type OrderToPrefabLookupType = Find("OrderToPrefabLookup");
        public static readonly Type ContentPrefabLookupType = Safe(delegate
        {
            return OrderToPrefabLookupType != null
                ? OrderToPrefabLookupType.GetNestedType("ContentPrefabLookup", BindingFlags.Public)
                : null;
        });
        public static readonly FieldInfo LookupArrayField = Field(OrderToPrefabLookupType, "m_lookupArray");
        public static readonly FieldInfo LookupContentField = Field(ContentPrefabLookupType, "m_content");
        public static readonly FieldInfo LookupPrefabField = Field(ContentPrefabLookupType, "m_prefab");
        public static readonly FieldInfo LookupCacheFlagField = Field(OrderToPrefabLookupType, "m_cachedAssembledOrderNodes");
        public static readonly MethodInfo LookupCacheMethod = Safe(delegate
        {
            return OrderToPrefabLookupType != null
                ? OrderToPrefabLookupType.GetMethod("CacheAssembledOrderNodes",
                    BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null)
                : null;
        });

        // ---- 火锅：锅内漂浮食材视觉表（WokCosmeticDecisions.m_prefabLookups，
        //      许可表合并重建后把 extras 并入视觉表，否则额外食材进锅不显示。
        //      均为 vanilla 类型；m_prefabLookups 是 WokCosmeticDecisions 的
        //      private 嵌套 struct（PrefabLookups），装箱后读两个 lookup SO 引用） ----
        public static readonly FieldInfo CookableCosmeticsPrefabField = Field(CookableContainerType, "m_cosmeticsPrefab");
        public static readonly Type WokCosmeticType = Find("WokCosmeticDecisions");
        public static readonly FieldInfo WokPrefabLookupsField = Field(WokCosmeticType, "m_prefabLookups");
        public static readonly Type WokPrefabLookupsType = Safe(delegate
        {
            return WokCosmeticType != null
                ? WokCosmeticType.GetNestedType("PrefabLookups", BindingFlags.NonPublic)
                : null;
        });
        public static readonly FieldInfo WokRawLookupField = Field(WokPrefabLookupsType, "m_rawPrefabLookup");
        public static readonly FieldInfo WokCookedLookupField = Field(WokPrefabLookupsType, "m_cookedPrefabLookup");

        // ---- 可移动火锅：容量（IngredientContainer.m_capacity；装配时写，
        //      >0 才覆盖真实 prefab 原版值） ----
        public static readonly Type IngredientContainerType = Find("IngredientContainer");
        public static readonly FieldInfo IngredientCapacityField = Field(IngredientContainerType, "m_capacity");

        // ---- 锅上需要剥掉的游戏组件（可推动载具独占物理/交互） ----
        public static readonly Type InteractableType = Find("Interactable");
        public static readonly Type ClientInteractableType = Find("ClientInteractable");
        public static readonly Type ServerInteractableType = Find("ServerInteractable");
        public static readonly MethodInfo ClientInteractableCanInteractMethod = Safe(delegate
        {
            return FindCanInteractMethod(ClientInteractableType);
        });
        public static readonly MethodInfo ServerInteractableCanInteractMethod = Safe(delegate
        {
            return FindCanInteractMethod(ServerInteractableType);
        });
        public static readonly MethodInfo ServerSessionInteractableCanInteractMethod = Safe(delegate
        {
            return FindCanInteractMethod(ServerSessionInteractableType);
        });
        public static readonly Type ClientAnticipateInteractionHighlightType =
            Find("ClientAnticipateInteractionHighlight");
        public static readonly MethodInfo ClientAnticipateCanHighlightMethod = Safe(delegate
        {
            return FindBoolMethodWithArity(ClientAnticipateInteractionHighlightType, "CanHighlight", 1, null);
        });
        public static readonly Type InteractionObjectsType = Find("InteractionObjects");
        public static readonly FieldInfo InteractionObjectsInteractableField =
            Field(InteractionObjectsType, "m_interactable");
        public static readonly FieldInfo InteractionObjectsPickupField =
            Field(InteractionObjectsType, "m_iHandlePickup");
        public static readonly FieldInfo InteractionObjectsPlacementField =
            Field(InteractionObjectsType, "m_iHandlePlacement");
        public static readonly Type ClientPlateStackBaseType = Find("ClientPlateStackBase");
        public static readonly MethodInfo PlayerControlsSetInteractionObjectsMethod = Safe(delegate
        {
            return PlayerControlsType != null
                ? PlayerControlsType.GetMethod("SetInteractionObjects",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { InteractionObjectsType }, null)
                : null;
        });
        public static readonly Type ClientPlayerControlsImplType = Find("ClientPlayerControlsImpl_Default");
        public static readonly MethodInfo ClientPlayerControlsUpdateInteractMethod = Safe(delegate
        {
            return ClientPlayerControlsImplType != null
                ? ClientPlayerControlsImplType.GetMethod("Update_Interact",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(float), typeof(bool), typeof(bool) }, null)
                : null;
        });
        public static readonly MethodInfo ClientTriggerInteractableMethod = Safe(delegate
        {
            return FindInstanceMethodByArity(ClientPlayerControlsImplType, "TriggerInteractable", 1);
        });
        public static readonly MethodInfo ClientGetCurrentlyInteractingMethod = Safe(delegate
        {
            return FindInstanceMethodByArity(ClientPlayerControlsImplType, "GetCurrentlyInteracting", 0);
        });
        public static readonly Type EditorGridSnapType = Find("EditorGridSnap");
        public static readonly Type AttachStationType = Find("AttachStation");

        // ---- 终端防线（未绑定可操控对象的降级终端防 NRE） ----
        public static readonly Type TerminalType = Find("Terminal");
        public static readonly FieldInfo TerminalPilotableField = Field(TerminalType, "m_pilotableObject");
        public static readonly Type ClientTerminalCosmeticType = Find("ClientTerminalCosmeticDecisions");
        public static readonly Type ForwardTriggerToTargetType = Find("ForwardTriggerToTarget");

        // ---- 大炮防线（CannonGuard：空炮发射拦截 + 按钮占用门控，2026-09-19）。
        //      Cannon/ServerCannon 均 vanilla 类型（Assembly-CSharp，编辑器宿主与
        //      真机同在）；SetupCannonStub 在编辑器宿主属 Assembly-CSharp
        //      （LevelEditorStub 命名空间）、真机属 LevelEditorStub.dll——简单名
        //      两级解析均能命中（命名空间候选表已补 "LevelEditorStub."）。 ----
        public static readonly Type CannonType = Find("Cannon");
        public static readonly Type ServerCannonType = Find("ServerCannon");
        public static readonly Type SetupCannonStubType = Find("SetupCannonStub");
        public static readonly FieldInfo CannonButtonField = Field(CannonType, "m_button");
        public static readonly FieldInfo CannonAttachPointField = Field(CannonType, "m_attachPoint");
        public static readonly FieldInfo CannonLaunchTriggerField = Field(CannonType, "m_launchTrigger");
        public static readonly FieldInfo CannonEnableTriggerField = Field(CannonType, "m_enableTrigger");
        public static readonly FieldInfo CannonDisableTriggerField = Field(CannonType, "m_disableTrigger");
        public static readonly FieldInfo ServerCannonCannonField = Field(ServerCannonType, "m_cannon");
        public static readonly FieldInfo ServerCannonLoadedObjectField = Field(ServerCannonType, "m_loadedObject");
        public static readonly MethodInfo ServerCannonOnTriggerMethod = Safe(delegate
        {
            return ServerCannonType != null
                ? ServerCannonType.GetMethod("OnTrigger",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(string) }, null)
                : null;
        });

        // ---- Harmony 目标：宿主 KillPlane ----
        public static readonly MethodInfo RespawnObjectAddedMethod = Safe(delegate
        {
            var t = Find("ServerRespawnCollider");
            return t != null
                ? t.GetMethod("ObjectAdded", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(GameObject) }, null)
                : null;
        });

        // ---- Harmony 目标：相机出发点偏移（CameraAuthoredOffset；vanilla 类型） ----
        public static readonly Type MultiplayerCameraType = Find("MultiplayerCamera");
        public static readonly MethodInfo MultiplayerCameraGetIdealLocationMethod = Safe(delegate
        {
            return MultiplayerCameraType != null
                ? MultiplayerCameraType.GetMethod("GetIdealLocation",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        // ---- 多镜头分屏（SplitScreenCamera；vanilla 类型均反射） ----
        /// <summary>分屏镜头复用主相机 MultiplayerCamera，只把 m_avatars 限定为
        /// 单个厨师（默认跟随/高度比例与原版主相机一致）。</summary>
        public static readonly MethodInfo MultiplayerCameraSetupAvatarsMethod = Safe(delegate
        {
            return MultiplayerCameraType != null
                ? MultiplayerCameraType.GetMethod("SetupAvatars",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly FieldInfo MultiplayerCameraAvatarsField = Field(MultiplayerCameraType, "m_avatars");
        public static readonly FieldInfo MultiplayerCameraBasePosField = Field(MultiplayerCameraType, "m_basePos");
        public static readonly FieldInfo MultiplayerCameraGradientLimitField =
            Field(MultiplayerCameraType, "m_gradientLimit");
        public static readonly FieldInfo MultiplayerCameraTimeToMaxField =
            Field(MultiplayerCameraType, "m_timeToMax");

        // 物品上方浮动 UI（进度条/图标）用 Camera.main.WorldToViewportPoint 定位；
        // 分屏时把它映射到对应镜头 viewport，避免图标偏到屏幕外。
        public static readonly Type HoverIconUIControllerType = Find("HoverIconUIController");
        public static readonly FieldInfo HoverIconFollowTransformField =
            Field(HoverIconUIControllerType, "m_followTransform");
        public static readonly FieldInfo HoverIconFollowOffsetField =
            Field(HoverIconUIControllerType, "m_followOffset");
        public static readonly MethodInfo HoverIconGetScreenPosMethod = Safe(delegate
        {
            return HoverIconUIControllerType != null
                ? HoverIconUIControllerType.GetMethod("GetScreenPos",
                    BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        // 对局开始/结束：ClientFlowControllerBase.SetRoundBehaviourActivation(bool)
        // 与 InRound 属性；结束进结算时暂停分屏并恢复主镜头，重开后再恢复。
        public static readonly Type ClientFlowControllerBaseType = Find("ClientFlowControllerBase");
        public static readonly PropertyInfo ClientInRoundProperty =
            Prop(ClientFlowControllerBaseType, "InRound");
        public static readonly MethodInfo ClientSetRoundBehaviourActivationMethod = Safe(delegate
        {
            return ClientFlowControllerBaseType != null
                ? ClientFlowControllerBaseType.GetMethod("SetRoundBehaviourActivation",
                    BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(bool) }, null)
                : null;
        });
        public static readonly Type OverheadIconGUIType = Find("OverheadIconGUI");
        public static readonly MethodInfo OverheadIconOnGUIMethod = Safe(delegate
        {
            return OverheadIconGUIType != null
                ? OverheadIconGUIType.GetMethod("OnGUI",
                    BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly Type PlayerIDProviderType = Find("PlayerIDProvider");
        public static readonly FieldInfo PlayerIDProviderAllProvidersField = Safe(delegate
        {
            return PlayerIDProviderType != null
                ? PlayerIDProviderType.GetField("s_AllProviders",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                : null;
        });
        public static readonly MethodInfo PlayerIDProviderGetIDMethod = Safe(delegate
        {
            return PlayerIDProviderType != null
                ? PlayerIDProviderType.GetMethod("GetID",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        public static readonly Type FixedAspectRatioCameraType = Find("FixedAspectRatioCamera");
        public static readonly Type CameraCanvasUpdaterType = Find("CameraCanvasUpdater");
        public static readonly Type CameraAudioListenerType = Find("CameraAudioListener");
        public static readonly Type CameraShakerType = Find("CameraShaker");
        public static readonly Type CanvasCameraAssignmentType = Find("CanvasCameraAssignment");
        public static readonly Type PostProcessingBehaviourType = Find("PostProcessingBehaviour");

        // ---- Harmony 目标：触发区占用联机同步 + fallPad 清理（TriggerZoneOccupancySync；
        // 接替 Assembly-CSharp-Patch ServerTriggerZone/ClientTriggerZone 源码覆盖补丁。
        // 全部 vanilla 类型，游戏 AppDomain 均存在） ----
        public static readonly Type ServerTriggerZoneType = Find("ServerTriggerZone");
        public static readonly Type TriggerZoneType = Find("TriggerZone");
        public static readonly Type TriggerZoneMessageType = Find("TriggerZoneMessage");
        public static readonly Type ClientTriggerZoneType = Find("ClientTriggerZone");
        public static readonly Type ClientSynchroniserBaseType = Find("ClientSynchroniserBase");
        public static readonly FieldInfo ServerTriggerZoneTriggerField = Field(ServerTriggerZoneType, "m_triggerZone");
        public static readonly FieldInfo ServerTriggerZoneDataField = Field(ServerTriggerZoneType, "m_data");
        public static readonly FieldInfo ServerTriggerZoneCollidersField = Field(ServerTriggerZoneType, "m_collidersOccupying");
        public static readonly FieldInfo FallPadField = Field(TriggerZoneType, "m_fallPad");
        public static readonly FieldInfo TriggerZoneMsgOccupiedField = Field(TriggerZoneMessageType, "m_occupied");
        public static readonly FieldInfo ClientTriggerZoneOccupiedField = Field(ClientTriggerZoneType, "m_occupied");
        public static readonly MethodInfo TriggerZoneMsgInitialiseMethod = Safe(delegate
        {
            return TriggerZoneMessageType != null
                ? TriggerZoneMessageType.GetMethod("Initialise",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(bool) }, null)
                : null;
        });
        public static readonly MethodInfo SendServerEventMethod = Safe(delegate
        {
            var st = Find("ServerSynchroniserBase");
            var serialisable = Find("Serialisable");
            return st != null && serialisable != null
                ? st.GetMethod("SendServerEvent",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { serialisable }, null)
                : null;
        });
        public static readonly MethodInfo ServerTriggerZoneOnTriggerEnterMethod = Safe(delegate
        {
            return ServerTriggerZoneType != null
                ? ServerTriggerZoneType.GetMethod("OnTriggerEnter",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(Collider) }, null)
                : null;
        });
        public static readonly MethodInfo ServerTriggerZoneOnTriggerExitMethod = Safe(delegate
        {
            return ServerTriggerZoneType != null
                ? ServerTriggerZoneType.GetMethod("OnTriggerExit",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(Collider) }, null)
                : null;
        });
        public static readonly MethodInfo ServerTriggerZoneUpdateSynchronisingMethod = Safe(delegate
        {
            return ServerTriggerZoneType != null
                ? ServerTriggerZoneType.GetMethod("UpdateSynchronising",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null)
                : null;
        });
        /// <summary>ClientSynchroniserBase.ApplyServerEvent(Serialisable)——vanilla
        /// ClientTriggerZone 不 override 该虚方法，补丁打在基类上+类型门控。</summary>
        public static readonly MethodInfo ClientApplyServerEventMethod = Safe(delegate
        {
            var serialisable = Find("Serialisable");
            return ClientSynchroniserBaseType != null && serialisable != null
                ? ClientSynchroniserBaseType.GetMethod("ApplyServerEvent",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { serialisable }, null)
                : null;
        });

        // ---- Harmony 目标：随机箱空气取出拦截（ServerPickupItemSpawner.HandlePickup，
        // 参数 (ICarrier, Vector2)——ICarrier 为宿主接口，编译期不可引用，仅按名取方法） ----
        public static readonly MethodInfo ServerPickupHandlePickupMethod = Safe(delegate
        {
            var t = Find("ServerPickupItemSpawner");
            return t != null
                ? t.GetMethod("HandlePickup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });

        // ---- Harmony 目标：分 P 道具重生守卫（PartSlotRespawnGuard；vanilla 类型） ----
        public static readonly Type ServerPlateReturnStationType = Find("ServerPlateReturnStation");
        public static readonly Type CleanPlateUtensilRespawnType = Find("ServerCleanPlateUtensilRespawnBehaviour");
        /// <summary>ServerUtensilRespawnBehaviour 及 4 个派生类各自声明的
        /// CanRespawnOnStation（DeclaredOnly——派生类均 override，取继承方法会对
        /// 同一基类方法重复补丁）。锅/净盘/脏盘叠/灭火器重生选台全经此虚方法，
        /// 基类扫描循环与脏盘叠的 IdealSpawnLocation 短路均调用它。</summary>
        public static readonly MethodInfo[] UtensilCanRespawnOnStationMethods = Safe(delegate
        {
            if (ServerAttachStationType == null)
                return null;
            var names = new[]
            {
                "ServerUtensilRespawnBehaviour",
                "ServerCookingUtensilRespawnBehaviour",
                "ServerCleanPlateUtensilRespawnBehaviour",
                "ServerDirtyPlateStackUtensilRespawnBehaviour",
                "ServerAvoidStationUtensilRespawnBehaviour"
            };
            var list = new List<MethodInfo>();
            for (int i = 0; i < names.Length; i++)
            {
                var t = Find(names[i]);
                if (t == null)
                    continue;
                var m = t.GetMethod("CanRespawnOnStation",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly,
                    null, new[] { ServerAttachStationType }, null);
                if (m != null)
                    list.Add(m);
            }
            return list.Count > 0 ? list.ToArray() : null;
        });

        /// <summary>GetStationRespawnPriority 的声明方法集（基类 + 锅具派生各自
        /// 声明；净盘/脏盘叠/灭火器未 override，虚拟分发回落基类）。分 P 守卫
        /// 给净盘补「归还台优先」惩罚用。</summary>
        public static readonly MethodInfo[] UtensilStationPriorityMethods = Safe(delegate
        {
            if (ServerAttachStationType == null)
                return null;
            var names = new[]
            {
                "ServerUtensilRespawnBehaviour",
                "ServerCookingUtensilRespawnBehaviour"
            };
            var list = new List<MethodInfo>();
            for (int i = 0; i < names.Length; i++)
            {
                var t = Find(names[i]);
                if (t == null)
                    continue;
                var m = t.GetMethod("GetStationRespawnPriority",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly,
                    null, new[] { ServerAttachStationType }, null);
                if (m != null)
                    list.Add(m);
            }
            return list.Count > 0 ? list.ToArray() : null;
        });

        // ---- 订单顺序（4.0.0.18（原 4.7.0）：RoundData.GetNextRecipe 接管；类型均在 vanilla
        //      Assembly-CSharp 核验过：RoundData / RecipeList / RecipeList.Entry；
        //      OrderDefinitionNodeType / NodeUidField 复用上方既有反射组） ----
        public static readonly Type RoundDataType = Find("RoundData");
        public static readonly Type RecipeListType = Find("RecipeList");
        public static readonly Type RecipeListEntryType = Safe(delegate
        {
            return RecipeListType != null
                ? RecipeListType.GetNestedType("Entry", BindingFlags.Public | BindingFlags.NonPublic)
                : null;
        });
        /// <summary>RoundData.GetNextRecipe(RoundInstanceDataBase)——按名匹配
        /// （参数类型为 protected 嵌套类，types 数组不可用）；public virtual，
        /// 本类唯一该名方法。</summary>
        public static readonly MethodInfo RoundDataGetNextRecipeMethod = Safe(delegate
        {
            return RoundDataType != null
                ? RoundDataType.GetMethod("GetNextRecipe",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });
        /// <summary>RoundData.m_recipes（RecipeList）。</summary>
        public static readonly FieldInfo RoundDataRecipesField = Safe(delegate
        {
            return RoundDataType != null
                ? RoundDataType.GetField("m_recipes", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });
        /// <summary>RecipeList.m_recipes（RecipeList.Entry[]）。</summary>
        public static readonly FieldInfo RecipeListRecipesField = Safe(delegate
        {
            return RecipeListType != null
                ? RecipeListType.GetField("m_recipes", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });
        /// <summary>RecipeList.Entry.m_order（OrderDefinitionNode）。</summary>
        public static readonly FieldInfo EntryOrderField = Safe(delegate
        {
            return RecipeListEntryType != null
                ? RecipeListEntryType.GetField("m_order", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
        });

        // ============ 运行时辅助（不缓存，静态只读之外的部分） ============

        /// <summary>网络实体扫描+链接+StartSynchronising 是否全部完成。
        /// 反射失败（API 缺失）按 true 处理，保持旧行为兼容。</summary>
        private static bool s_syncInvokeFailLogged;

        internal static bool IsSynchronisationActive()
        {
            if (IsSyncActiveMethod == null)
                return true;
            try
            {
                return (bool)IsSyncActiveMethod.Invoke(null, null);
            }
            catch (Exception ex)
            {
                // 调用失败=「等同步」永不完成 → 随机箱/装配链全卡死，必须可见（只报一次）
                if (!s_syncInvokeFailLogged)
                {
                    s_syncInvokeFailLogged = true;
                    StubLog.LogWarn("[GameApi] IsSynchronisationActive 调用异常（按 false 处理，同步等待可能卡死）: " + ex.Message);
                }
                return false;
            }
        }

        /// <summary>本机是否服务端：ConnectionStatus.IsHost() || !IsInSession()。
        /// 反射失败按 true（单机场景为主）。</summary>
        private static bool s_isServerInvokeFailLogged;

        internal static bool IsServerMachine()
        {
            if (IsHostMethod == null || IsInSessionMethod == null)
                return true;
            try
            {
                return (bool)IsHostMethod.Invoke(null, null)
                    || !(bool)IsInSessionMethod.Invoke(null, null);
            }
            catch (Exception ex)
            {
                if (!s_isServerInvokeFailLogged)
                {
                    s_isServerInvokeFailLogged = true;
                    StubLog.LogWarn("[GameApi] IsServerMachine 调用异常（按 true=服务端处理）: " + ex.Message);
                }
                return true;
            }
        }

        /// <summary>本机角色（日志用）：主机 / 客机 / 单机。</summary>
        internal static string RoleLabel()
        {
            if (IsHostMethod == null || IsInSessionMethod == null)
                return "未知";
            try
            {
                if (!(bool)IsInSessionMethod.Invoke(null, null))
                    return "单机";
                return (bool)IsHostMethod.Invoke(null, null) ? "主机" : "客机";
            }
            catch (Exception)
            {
                return "未知";
            }
        }

        /// <summary>是否处于联机会话中（非单机）。反射失败按 false。</summary>
        internal static bool IsInSession()
        {
            if (IsInSessionMethod == null)
                return false;
            try
            {
                return (bool)IsInSessionMethod.Invoke(null, null);
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ---- 网络实体扫描窗口判定（v14） ----

        private static Component s_multiplayerController;

        /// <summary>场景里的 MultiplayerController 实例（缓存；Unity 假 null 自动失效后重找）。</summary>
        internal static Component GetMultiplayerController()
        {
            if (s_multiplayerController != null)
                return s_multiplayerController;
            if (MultiplayerControllerType == null)
                return null;
            s_multiplayerController = UnityEngine.Object.FindObjectOfType(MultiplayerControllerType) as Component;
            return s_multiplayerController;
        }

        private static bool s_scanActiveFailLogged;

        /// <summary>网络实体扫描/链接是否正在进行（= 正在分配实体 ID 的致命窗口）。
        /// 取 MultiplayerController.ScanActive 与 EntitySerialisationRegistry
        /// .s_bLinkingEntities 的【或】：前者覆盖整段扫描协程（更宽、更安全），
        /// 后者即便前者反射失败也能圈住真正分配 ID 的循环。
        /// 反射全失败时返回 false（保持旧行为：不阻塞装配）。</summary>
        internal static bool IsEntityScanActive()
        {
            try
            {
                if (EntityLinkingFlagField != null)
                {
                    var linking = EntityLinkingFlagField.GetValue(null);
                    if (linking is bool && (bool)linking)
                        return true;
                }
                if (ScanActiveProperty != null)
                {
                    var mc = GetMultiplayerController();
                    if (mc != null)
                    {
                        var active = ScanActiveProperty.GetValue(mc, null);
                        if (active is bool && (bool)active)
                            return true;
                    }
                }
            }
            catch (Exception ex)
            {
                if (!s_scanActiveFailLogged)
                {
                    s_scanActiveFailLogged = true;
                    StubLog.LogWarn("[GameApi] 实体扫描状态查询异常（按「未在扫描」处理）: " + ex.Message);
                }
            }
            return false;
        }

        /// <summary>晚于实体扫描生成的对象补注册（ServerRegisterObject + 组件缓存刷新）。
        /// 仅在同步已激活且本机为服务端时执行；失败返回 false。</summary>
        internal static bool ServerRegisterObject(GameObject go)
        {
            if (go == null || EntityServerRegisterMethod == null || !IsSynchronisationActive())
                return false;
            if (!IsServerMachine())
                return false;
            try
            {
                EntityServerRegisterMethod.Invoke(null, new object[] { go });
                if (ComponentCacheUpdateMethod != null)
                    ComponentCacheUpdateMethod.Invoke(null, new object[] { go });
                return HasEntityEntry(go);
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[GameApi] ServerRegisterObject 异常: " + ex.Message);
                return false;
            }
        }

        /// <summary>对象是否已在实体注册表里（= 拿到了网络实体 ID 与同步组件）。
        /// 反射缺失时返回 true（不误报，诊断用途宁可漏报不可错报）。</summary>
        internal static bool HasEntityEntry(GameObject go)
        {
            if (go == null || EntityGetEntryMethod == null)
                return true;
            try
            {
                return EntityGetEntryMethod.Invoke(null, new object[] { go }) != null;
            }
            catch (Exception)
            {
                return true;
            }
        }

        /// <summary>对象的网络实体 ID（0 = 未注册 / 反射缺失）。</summary>
        internal static uint GetEntityId(GameObject go)
        {
            if (go == null || EntityGetIdMethod == null)
                return 0u;
            try
            {
                var raw = EntityGetIdMethod.Invoke(null, new object[] { go });
                return raw is uint ? (uint)raw : 0u;
            }
            catch (Exception)
            {
                return 0u;
            }
        }

        /// <summary>实体注册表的 GameObject → entry 字典（诊断指纹用；失败返回 null）。</summary>
        internal static System.Collections.IDictionary GetEntitiesByGameObject()
        {
            if (EntitiesByGameObjectField == null)
                return null;
            try
            {
                return EntitiesByGameObjectField.GetValue(null) as System.Collections.IDictionary;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>反射自检汇总：枚举全部缓存字段，列出为 null 的（=反射目标在
        /// 游戏 AppDomain 不存在或签名不匹配）。由 EntryPoint.Install 末尾调一次——
        /// 「反射了游戏侧不存在的类型」类事故的直接证据。</summary>
        internal static void DumpReflectionSelfCheck()
        {
            try
            {
                var missing = new List<string>();
                var total = 0;
                foreach (var f in typeof(GameApi).GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    total++;
                    object v;
                    try
                    {
                        v = f.GetValue(null);
                    }
                    catch (Exception)
                    {
                        missing.Add(f.Name + "(读取异常)");
                        continue;
                    }
                    if (v == null)
                        missing.Add(f.Name);
                }
                if (missing.Count == 0)
                    StubLog.Dbg("[GameApi] 反射自检: 全部命中（" + total + " 项）");
                else
                    StubLog.LogWarn("[GameApi] 反射自检: " + total + " 项中 " + missing.Count
                        + " 项未命中: " + string.Join(", ", missing.ToArray()));
                if (s_fallbackResolved != null && s_fallbackResolved.Count > 0)
                    StubLog.LogWarn("[GameApi] 以下类型靠【简单名暴力扫描】兜底命中（请把命名空间补进 NamespaceCandidates）: "
                        + string.Join(", ", s_fallbackResolved.ToArray()));
                if (s_findFailures != null && s_findFailures.Count > 0)
                    StubLog.LogWarn("[GameApi] 类型解析过程中吞掉了异常（已按未命中处理）: "
                        + string.Join(", ", s_findFailures.ToArray()));
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[GameApi] 反射自检自身异常: " + ex.Message);
            }
        }

        /// <summary>按名找已加载的 AssetBundle（bundleName 即 bundle 文件名，如 bundle226）。</summary>
        internal static AssetBundle GetAssetBundle(string bundleName)
        {
            if (string.IsNullOrEmpty(bundleName))
                return null;
            foreach (var b in AssetBundle.GetAllLoadedAssetBundles())
            {
                if (b == null)
                    continue;
                if (string.Equals(b.name, bundleName, StringComparison.OrdinalIgnoreCase))
                    return b;
            }
            return null;
        }

        /// <summary>PseudoPrefabSO.asset 直引（common04 / 关卡集 custom_content 的
        /// embedded/standalone SO 常见形态）。用反射读取，兼容旧版 LevelEditorStub
        /// （旧 DLL 没有 asset 字段时返回 null，回落 bundleName/assetPath）。</summary>
        internal static UnityEngine.Object GetPseudoPrefabDirectAsset(LevelEditorStub.PseudoPrefabSO so)
        {
            if (so == null)
                return null;
            try
            {
                var f = so.GetType().GetField("asset",
                    BindingFlags.Public | BindingFlags.Instance);
                return f != null ? f.GetValue(so) as UnityEngine.Object : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>加载 PseudoPrefabSO 指向的 GameObject：优先 asset 直引，其次 bundle。</summary>
        internal static GameObject LoadPseudoPrefabObject(LevelEditorStub.PseudoPrefabSO so)
        {
            if (so == null)
                return null;
            var direct = GetPseudoPrefabDirectAsset(so) as GameObject;
            if (direct != null)
                return direct;
            if (string.IsNullOrEmpty(so.bundleName) || string.IsNullOrEmpty(so.assetPath))
                return null;
            var bundle = GetAssetBundle(so.bundleName);
            return bundle != null ? bundle.LoadAsset<GameObject>(so.assetPath) : null;
        }

        /// <summary>加载 PseudoPrefabSO 指向的任意类型资产（asset 直引优先）。</summary>
        internal static UnityEngine.Object LoadPseudoPrefabAsset(LevelEditorStub.PseudoPrefabSO so, Type type)
        {
            if (so == null || type == null)
                return null;
            var direct = GetPseudoPrefabDirectAsset(so);
            if (direct != null && type.IsInstanceOfType(direct))
                return direct;
            if (string.IsNullOrEmpty(so.bundleName) || string.IsNullOrEmpty(so.assetPath))
                return null;
            var bundle = GetAssetBundle(so.bundleName);
            return bundle != null ? bundle.LoadAsset(so.assetPath, type) : null;
        }

        /// <summary>GameObjectUtils.SendTrigger 等价（编译期不可引用扩展方法）。
        /// 异常加 once-flag（v12）：调用方 SwitchReenable 在轮询路径上，
        /// 持续性失败原本会逐次刷屏。</summary>
        private static bool s_sendTriggerFailLogged;

        internal static void SendTrigger(GameObject target, string trigger)
        {
            if (target == null || string.IsNullOrEmpty(trigger) || SendTriggerMethod == null)
                return;
            try
            {
                SendTriggerMethod.Invoke(null, new object[] { target, trigger });
            }
            catch (Exception ex)
            {
                if (!s_sendTriggerFailLogged)
                {
                    s_sendTriggerFailLogged = true;
                    StubLog.LogWarn("[GameApi] SendTrigger 失败 " + trigger + " → " + target.name + ": " + ex.Message);
                }
            }
        }

        /// <summary>场景里某游戏类型的全部实例（含未激活）。</summary>
        internal static UnityEngine.Object[] FindAll(Type type)
        {
            if (type == null)
                return new UnityEngine.Object[0];
            return (UnityEngine.Object[])UnityEngine.Object.FindObjectsOfType(type);
        }

        /// <summary>按类型在对象上取组件（类型为反射 Type）。</summary>
        internal static Component GetComponent(GameObject go, Type type)
        {
            if (go == null || type == null)
                return null;
            return go.GetComponent(type);
        }

        internal static Component GetComponentInChildren(GameObject go, Type type)
        {
            if (go == null || type == null)
                return null;
            return go.GetComponentInChildren(type);
        }

        internal static Component[] GetComponentsInChildren(GameObject go, Type type, bool includeInactive)
        {
            if (go == null || type == null)
                return new Component[0];
            return go.GetComponentsInChildren(type, includeInactive);
        }

        internal static Component GetComponentInParent(Component c, Type type)
        {
            if (c == null || type == null)
                return null;
            return c.GetComponentInParent(type);
        }

        /// <summary>变换祖先链上任一对象带指定类型组件。</summary>
        internal static bool HasComponentInParent(Transform t, Type type)
        {
            while (t != null)
            {
                if (t.GetComponent(type) != null)
                    return true;
                t = t.parent;
            }
            return false;
        }

        private static MethodInfo FindCanInteractMethod(Type interactableSyncType)
        {
            return FindBoolMethodWithArity(interactableSyncType, "CanInteract", 1, Find("PlayerControls"));
        }

        internal static MethodInfo FindInstanceMethodByArity(Type declaringType, string methodName, int arity)
        {
            if (declaringType == null)
                return null;
            var methods = declaringType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance);
            for (int i = 0; i < methods.Length; i++)
            {
                var m = methods[i];
                if (m == null || m.Name != methodName)
                    continue;
                if (m.GetParameters().Length != arity)
                    continue;
                return m;
            }
            return null;
        }

        private static MethodInfo FindBoolMethodWithArity(Type declaringType, string methodName, int arity,
            Type requiredFirstParamType)
        {
            if (declaringType == null)
                return null;
            var methods = declaringType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance);
            for (int i = 0; i < methods.Length; i++)
            {
                var m = methods[i];
                if (m == null || m.Name != methodName)
                    continue;
                if (m.ReturnType != typeof(bool))
                    continue;
                var ps = m.GetParameters();
                if (ps.Length != arity)
                    continue;
                if (requiredFirstParamType != null && arity >= 1)
                {
                    var p0 = ps[0].ParameterType;
                    if (p0 != requiredFirstParamType && !p0.IsAssignableFrom(requiredFirstParamType)
                        && !requiredFirstParamType.IsAssignableFrom(p0))
                        continue;
                }
                return m;
            }
            return null;
        }

        // ============ 反射基础 ============

        internal static T Safe<T>(Func<T> f) where T : class
        {
            try
            {
                return f();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>命名空间候选表（2026-09-15 v14）：宿主把网络消息层类型放在
        /// Team17.Online.Multiplayer.Messaging 下，而本文件历来按【简单名】反射——
        /// ClientSynchroniserBase / ServerSynchroniserBase / Serialisable /
        /// EntitySerialisationRegistry 全部因此落空（真机自检常年报 5 项未命中，
        /// 直接后果是「触发区占用联机同步」的收发两端补丁从未真正装上）。
        /// 新增 type 时若简单名查不到，优先往这张表里补前缀，别依赖下面的暴力兜底。
        ///
        /// ⚠ 必须懒初始化（2026-09-15 实机事故）：Find 会被本类【静态字段初始化器】
        /// 调用，而静态字段严格按【文本顺序】初始化——本表声明在文件底部，
        /// 写成 `static readonly string[] X = {...}` 时，文件顶部那些 `= Find("…")`
        /// 执行时它还是 null → for 循环 NRE → 静态构造抛
        /// TypeInitializationException → GameApi 整个类永久不可用 → 全部 stub 功能
        /// 连同可移动火锅模型一起消失。凡是 Find 依赖的状态，一律懒初始化。</summary>
        private static string[] s_namespaceCandidates;

        private static string[] GetNamespaceCandidates()
        {
            if (s_namespaceCandidates == null)
                s_namespaceCandidates = new[]
                {
                    "Team17.Online.Multiplayer.Messaging.",
                    "Team17.Online.Multiplayer.",
                    "Team17.Online.",
                    "Team17.",
                    "BitStream.",
                    "LevelEditorStub.",
                };
            return s_namespaceCandidates;
        }

        /// <summary>类型解析缓存（含解析失败的 null，避免每次重跑暴力兜底）。
        /// 懒初始化：Find 会被本类【静态字段初始化器】调用，而静态字段按文本顺序
        /// 初始化——若写成字段初始化器且声明在后面，前面的 Find 调用会读到 null
        /// 字典并抛 NRE，被 Safe 吞掉后表现为「所有反射目标全 null」。</summary>
        private static Dictionary<string, Type> s_typeCache;

        /// <summary>走了「暴力按简单名扫描」兜底才找到的类型名（诊断用，由
        /// DumpReflectionSelfCheck 汇总上报——提醒把命名空间补进候选表）。
        /// 同理不能用字段初始化器（见 s_typeCache 注释）。</summary>
        private static List<string> s_fallbackResolved;

        internal static Type Find(string typeName)
        {
            // 绝不抛（2026-09-15 事故防线）：Find 跑在静态字段初始化器里，任何异常
            // 都会变成 TypeInitializationException 把整个 GameApi 永久毒化——
            // 届时所有 stub 组件全灭，且日志只剩一句看不出真因的类型初始化失败。
            // 宁可返回 null（该反射目标退化为「未命中」，自检会报出来）。
            try
            {
                if (string.IsNullOrEmpty(typeName))
                    return null;
                if (s_typeCache == null)
                    s_typeCache = new Dictionary<string, Type>();
                Type cached;
                if (s_typeCache.TryGetValue(typeName, out cached))
                    return cached;
                var resolved = FindUncached(typeName);
                s_typeCache[typeName] = resolved;
                return resolved;
            }
            catch (Exception ex)
            {
                RecordFindFailure(typeName, ex);
                return null;
            }
        }

        /// <summary>Find 内部异常记录（不能在静态初始化期打日志——StubLog 的桥接
        /// 反射可能尚未就绪；统一攒着由 DumpReflectionSelfCheck 报出）。</summary>
        private static List<string> s_findFailures;

        private static void RecordFindFailure(string typeName, Exception ex)
        {
            try
            {
                if (s_findFailures == null)
                    s_findFailures = new List<string>();
                if (s_findFailures.Count < 10)
                    s_findFailures.Add(typeName + "(" + ex.GetType().Name + ": " + ex.Message + ")");
            }
            catch (Exception)
            {
                // 记日志都失败就彻底放弃，绝不把异常传回静态初始化器
            }
        }

        private static Type FindUncached(string typeName)
        {
            // 1) 简单名 + Assembly-CSharp（绝大多数宿主类型走这条）
            var t = Type.GetType(typeName + ", Assembly-CSharp");
            if (t != null)
                return t;
            // 2) 简单名 + 全 AppDomain
            t = ProbeAllAssemblies(typeName);
            if (t != null)
                return t;
            // 3) 已知命名空间前缀重试
            var candidates = GetNamespaceCandidates();
            for (int i = 0; i < candidates.Length; i++)
            {
                var full = candidates[i] + typeName;
                t = Type.GetType(full + ", Assembly-CSharp");
                if (t != null)
                    return t;
                t = ProbeAllAssemblies(full);
                if (t != null)
                    return t;
            }
            // 4) 兜底：逐程序集按【简单名】暴力匹配（Assembly-CSharp 优先，避免
            //    与其它模组的同名类型撞车）。命中会记进 s_fallbackResolved 上报。
            t = ProbeBySimpleName(typeName);
            if (t != null)
            {
                if (s_fallbackResolved == null)
                    s_fallbackResolved = new List<string>();
                s_fallbackResolved.Add(typeName + "→" + t.FullName);
            }
            return t;
        }

        private static Type ProbeAllAssemblies(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm == null)
                    continue;
                Type t;
                try
                {
                    t = asm.GetType(fullName, false);
                }
                catch (Exception)
                {
                    continue; // 动态/残缺程序集的 GetType 可能抛异常，跳过
                }
                if (t != null)
                    return t;
            }
            return null;
        }

        /// <summary>简单名 → 类型 的全量索引（暴力兜底用，整个会话只建一次）。
        /// 不建索引而每次重扫的话，每个未命中的名字都要把所有程序集 GetTypes()
        /// 跑一遍（Assembly-CSharp 上万类型），静态初始化期会被拖慢一大截。</summary>
        private static Dictionary<string, Type> s_simpleNameIndex;

        private static Type ProbeBySimpleName(string simpleName)
        {
            if (s_simpleNameIndex == null)
                s_simpleNameIndex = BuildSimpleNameIndex();
            Type t;
            return s_simpleNameIndex.TryGetValue(simpleName, out t) ? t : null;
        }

        private static Dictionary<string, Type> BuildSimpleNameIndex()
        {
            var index = new Dictionary<string, Type>();
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            // 两轮：先 Assembly-CSharp（宿主优先，避免与其它模组的同名类型撞车），
            // 再其余程序集；先到的不被覆盖。
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var asm in assemblies)
                {
                    if (asm == null)
                        continue;
                    bool isHost;
                    try
                    {
                        isHost = asm.GetName().Name == "Assembly-CSharp";
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    if ((pass == 0) != isHost)
                        continue;
                    Type[] types;
                    try
                    {
                        types = asm.GetTypes();
                    }
                    catch (ReflectionTypeLoadException ex)
                    {
                        types = ex.Types; // 部分可用，含 null 项
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    if (types == null)
                        continue;
                    for (int i = 0; i < types.Length; i++)
                    {
                        var t = types[i];
                        if (t == null || index.ContainsKey(t.Name))
                            continue;
                        index[t.Name] = t;
                    }
                }
            }
            return index;
        }

        internal static FieldInfo Field(Type type, string fieldName)
        {
            // 同 Find：跑在静态初始化器里，绝不抛
            try
            {
                return type != null
                    ? type.GetField(fieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    : null;
            }
            catch (Exception ex)
            {
                RecordFindFailure((type != null ? type.Name : "<null>") + "." + fieldName, ex);
                return null;
            }
        }

        internal static PropertyInfo Prop(Type type, string propName)
        {
            try
            {
                return type != null
                    ? type.GetProperty(propName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    : null;
            }
            catch (Exception ex)
            {
                RecordFindFailure((type != null ? type.Name : "<null>") + "." + propName, ex);
                return null;
            }
        }

        internal static GameObject ServerSpawnPrefab(GameObject spawner, GameObject prefab)
        {
            if (spawner == null || prefab == null || ServerSpawnPrefabMethod == null)
                return null;
            try
            {
                return ServerSpawnPrefabMethod.Invoke(null, new object[] { spawner, prefab }) as GameObject;
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[GameApi] ServerSpawnPrefab 异常: " + ex.Message);
                return null;
            }
        }

        /// <summary>NetworkUtils.RegisterSpawnablePrefab(spawner, prefab)——幂等
        /// （SpawnableEntityCollection 内部 Contains 判重）。WebBackpack 双端取出
        /// 前注册；失败返回 false 由调用方降级。</summary>
        internal static bool RegisterSpawnable(GameObject spawner, GameObject prefab)
        {
            if (spawner == null || prefab == null || RegisterSpawnableMethod == null)
                return false;
            try
            {
                RegisterSpawnableMethod.Invoke(null, new object[] { spawner, prefab });
                return true;
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[GameApi] RegisterSpawnable 异常: " + ex.Message);
                return false;
            }
        }

        /// <summary>GameUtils.GetAllOrderNodes()（private static）——关卡菜谱匹配表
        /// 的全部订单侧节点（含自定义菜谱经 optionalRecipeMatchListItems 注入的
        /// 运行时转换结果）。按 uID 反查自定义初填节点用。</summary>
        internal static object[] GetAllOrderNodes()
        {
            if (GetAllOrderNodesMethod == null)
                return null;
            try
            {
                return GetAllOrderNodesMethod.Invoke(null, null) as object[];
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[GameApi] GetAllOrderNodes 异常: " + ex.Message);
                return null;
            }
        }

        internal static object GetGlobalOrderToPrefabLookup()
        {
            var gu = Find("GameUtils");
            if (gu == null)
                return null;
            var prop = gu.GetProperty("s_orderToPrefabLookup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (prop == null)
                prop = gu.GetProperty("OrderToPrefabLookup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (prop == null)
                return null;
            try
            {
                return prop.GetValue(null, null);
            }
            catch
            {
                return null;
            }
        }
    }
}
