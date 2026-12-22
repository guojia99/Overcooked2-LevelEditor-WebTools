using System;
using System.Collections.Generic;
using System.Text;
using LevelEditor;
using LevelEditorStub;
using UnityEditor;
using UnityEngine;

public static class LayoutEditorStubIO
{
    private const string IngredientSplitterCookingUI = "Assets/common04/_supplies/CookingUI.asset";
    private const string HordeSuperDoorAssetPath = "Assets/commonW6/prefabs/horde/Service_Window_Super.prefab";
    private const string HordeSuperDoorTag = "HordeSuperDoor|";

    /// <summary>开关/压力地板调色 helper 根（独立于 Button Logic，避免清理误删）。</summary>
    public const string SwitchTintRootPath = "Design/Switch Tint Logic";
    private const string SwitchTintHelperPrefix = "Tint_";
    public const string SwitchTintTagPrefix = "SwitchTint|";

    /// <summary>链路金丝雀：写回/导出后若 logs/layout_editor.log 无此行，说明编辑器
    /// 还在跑旧程序集（新代码未编译），一切“数据丢失”先查这条。</summary>
    static LayoutEditorStubIO()
    {
        LayoutEditorLog.Log("[随机箱链路] StubIO 已加载（随机食材箱追踪 v3）");
        foreach (var kv in WebKillerGhostStyleAssetPaths)
        {
            var guid = AssetDatabase.AssetPathToGUID(kv.Value);
            if (!string.IsNullOrEmpty(guid))
                WebKillerGhostGuidToStyle[guid] = kv.Key;
        }
        // 旧场景可能仍引用 common02 装饰鬼魂 SO
        WebKillerGhostGuidToStyle["dfb9fa6b9c902584b95ff5c0e917e3d2"] = "npc_ghost";
        WebKillerGhostGuidToStyle["b58a7826efd65334ba909d466a5bc38a"] = "npc_keep";
    }

    public static void ExportStub(GameObject go, LayoutItemDto item)
    {
        if (go == null || item == null)
            return;

        item.stubKind = null;
        item.dispenser = null;
        item.foodSpawner = null;
        item.conveyor = null;
        item.teleportal = null;
        item.cookingUtensil = null;
        item.travelator = null;
        item.flamethrower = null;
        item.cleanPlateStack = null;
        item.burner = null;
        item.player = null;
        item.servingStation = null;
        item.plateReturn = null;
        item.switchStub = null;
        item.pressureSwitch = null;
        item.terminal = null;
        item.markerLight = null;
        item.cannon = null;
        item.pseudoPrefabGuid = null;
        item.meshWithMaterial = null;
        item.soArray = null;
        item.timedSwitch = null;
        item.ratHeist = null;
        item.lockable = null;

        var playerStub = go.GetComponent<PseudoPrefabPlayerStub>();
        if (playerStub != null)
        {
            item.stubKind = "Player";
            item.player = new LayoutPlayerStubDto { playerID = (int)playerStub.playerID };
            return;
        }

        var hordeServing = go.GetComponent<PseudoPrefabServingStationHordeStub>();
        var serving = hordeServing != null ? hordeServing : go.GetComponent<PseudoPrefabServingStationStub>();
        if (serving != null)
        {
            RestoreHordeSuperDoorIdentity(go, item);
            item.stubKind = "ServingStation";
            var sdto = new LayoutServingStationStubDto();
            if (hordeServing != null)
            {
                sdto.orderUIOffset = LayoutVector3.From(hordeServing.orderUIOffset);
                sdto.healthUIOffset = LayoutVector3.From(hordeServing.healthUIOffset);
            }
            if (serving.plateReturn != null)
                sdto.plateReturnInstanceId = "u:" + serving.plateReturn.gameObject.GetInstanceID();

            // Collect all bound returns (array + legacy single), de-duplicated.
            var ids = new System.Collections.Generic.List<string>();
            foreach (var station in go.GetComponents<PseudoPrefabServingStationStub>())
            {
                if (station == null) continue;
                if (station.plateReturns != null)
                {
                    foreach (var pr in station.plateReturns)
                        if (pr != null)
                        {
                            var pid = "u:" + pr.gameObject.GetInstanceID();
                            if (!ids.Contains(pid)) ids.Add(pid);
                        }
                }
                if (station.plateReturn != null)
                {
                    var pid = "u:" + station.plateReturn.gameObject.GetInstanceID();
                    if (!ids.Contains(pid)) ids.Add(pid);
                }
            }
            if (!string.IsNullOrEmpty(sdto.plateReturnInstanceId) && !ids.Contains(sdto.plateReturnInstanceId))
                ids.Add(sdto.plateReturnInstanceId);
            sdto.plateReturnInstanceIds = ids.ToArray();

            item.servingStation = sdto;
            // 提前 return 的分支须自行导出外观皮肤 guid（否则回读丢失）。
            ExportPseudoPrefabGuidIfPresent(go, item);
            ExportSoArrayIfPresent(go, item);
            return;
        }

        var lockable = go.GetComponent<PseudoPrefabLockableStub>();
        if (lockable != null)
        {
            item.stubKind = "Lockable";
            item.lockable = new LayoutLockableStubDto { unlockCost = Math.Max(0, lockable.unlockCost) };
            ExportPseudoPrefabGuidIfPresent(go, item);
            ExportSoArrayIfPresent(go, item);
            return;
        }

        if (ExportWebBackpackIfPresent(go, item))
            return;

        if (ExportWebKillerGhostIfPresent(go, item))
            return;

        // 热水器（Kettle）：组件优先，tag/预制 id 兜底（镜像 RatHeist 模式）。
        var kettlePrefabId = !string.IsNullOrEmpty(item.prefabAssetPath)
            ? System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath)
            : "";
        if (FindComp(go, "Kettle") != null || HasKettleTag(go) || kettlePrefabId == KettlePrefabId)
        {
            item.stubKind = "Kettle";
            item.kettle = new LayoutKettleStubDto();
            ExportKettle(go, item.kettle);
            return;
        }

        var dispenser = go.GetComponent<PseudoPrefabDispenserStub>();
        if (dispenser != null)
        {
            item.stubKind = "Dispenser";
            item.dispenser = new LayoutDispenserStubDto();
            LayoutEditorLog.Log("[随机箱链路] ExportStub Dispenser: " + go.name
                + " 单食材=" + (dispenser.spawnerItemPrefabSO != null ? dispenser.spawnerItemPrefabSO.name : "<空>"));
            if (dispenser.spawnerItemPrefabSO != null)
            {
                var path = AssetDatabase.GetAssetPath(dispenser.spawnerItemPrefabSO);
                item.dispenser.spawnerItemPrefabGuid = AssetDatabase.AssetPathToGUID(path);
            }
            // 饮料机/酱料机的多选循环列表（PseudoPrefabSOArray）必须在此导出：
            // 本分支提前 return，走不到方法末尾的通用 soArray 导出——
            // 漏掉时 web 重新加载看不到机器配置的饮料/酱料。
            ExportSoArrayIfPresent(go, item);
            // 外观皮肤 guid 同理须在此导出（食材箱有多款皮肤可换）。
            ExportPseudoPrefabGuidIfPresent(go, item);
            // 随机食材箱（若已烘焙 CustomStub.RandomCrate 组件）读回 DTO。
            ExportRandomCrate(go, item.dispenser);
            return;
        }

        // 酱料机 / 饮料机：编辑器按食材箱处理（可绑定特定酱料/饮料）
        var dispenserPrefabId = !string.IsNullOrEmpty(item.prefabAssetPath)
            ? System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath)
            : "";
        if (IsSpecialDispenserPrefabId(dispenserPrefabId))
        {
            item.stubKind = "Dispenser";
            item.dispenser = new LayoutDispenserStubDto();
            ExportSoArrayIfPresent(go, item);
            ExportPseudoPrefabGuidIfPresent(go, item);
            return;
        }

        // 老鼠偷食材（RatHeist）：组件优先，tag 兜底（镜像 ExportRandomCrate）。
        // wrapper 无专属 PseudoPrefab stub——识别靠 CustomStub.RatHeist 组件或
        // "RatHeist|" tag 载体。
        if (FindComp(go, "RatHeist") != null || HasRatHeistTag(go))
        {
            item.stubKind = "RatHeist";
            item.ratHeist = new LayoutRatHeistStubDto();
            ExportRatHeist(go, item.ratHeist);
            ExportPseudoPrefabGuidIfPresent(go, item);
            return;
        }

        var spawner = go.GetComponent<PseudoPrefabAttachingFoodSpawnerStub>();
        if (spawner != null)
        {
            item.stubKind = "AttachingFoodSpawner";
            var dto = new LayoutFoodSpawnerStubDto
            {
                spawnInOrder = spawner.spawnInOrder,
                triggerTime = spawner.triggerTime,
                triggerAtStart = spawner.triggerAtStart
            };

            if (spawner.attachmentPrefabSOs != null && spawner.attachmentPrefabSOs.Length > 0)
            {
                var guids = new List<string>();
                var weights = new List<float>();
                for (int i = 0; i < spawner.attachmentPrefabSOs.Length; i++)
                {
                    var so = spawner.attachmentPrefabSOs[i];
                    if (so == null)
                    {
                        LayoutEditorLog.LogWarning("[LayoutEditor] ExportStub AttachingFoodSpawner: 空附件槽已跳过: " +
                            go.name + " #" + i);
                        continue;
                    }
                    var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(so));
                    if (string.IsNullOrEmpty(guid))
                        continue;
                    guids.Add(guid);
                    weights.Add(spawner.weights != null && i < spawner.weights.Length
                        ? spawner.weights[i]
                        : 1f);
                }

                if (guids.Count > 0)
                {
                    dto.attachmentPrefabGuids = guids.ToArray();
                    dto.weights = weights.ToArray();
                }
            }

            item.foodSpawner = dto;
            return;
        }

        var conveyor = go.GetComponent<PseudoPrefabConveyorStub>();
        if (conveyor != null)
        {
            item.stubKind = "Conveyor";
            item.conveyor = new LayoutConveyorStubDto
            {
                conveySpeed = conveyor.conveySpeed,
                serve = IsServeConveyorPrefab(go, null)
                    || HasCustomStubTag(go, "ConveyorServe|")
                    || FindCustomStubType(go, "ConveyorServe") != null,
                buttonControlled = HasCustomStubTag(go, "ConveyorDirectionSync|")
                    || HasCustomStubTag(go, "ConveyorServe|dir")
                    || FindCustomStubType(go, "ConveyorDirectionSync") != null
            };
            ExportPseudoPrefabGuidIfPresent(go, item);
            return;
        }

        var teleportal = go.GetComponent<PseudoPrefabTeleportalStub>();
        if (teleportal != null)
        {
            item.stubKind = "Teleportal";
            var tdto = new LayoutTeleportalStubDto
            {
                portalColor = (int)teleportal.portalColor,
                doubleSided = teleportal.doubleSided
            };
            if (teleportal.exitPortal != null)
                tdto.exitPortalInstanceId = "u:" + teleportal.exitPortal.gameObject.GetInstanceID();
            // 单向出口侧：读 CustomStub.TeleportalExitOnly（权威通道，反射；
            // 组件缺失 = 未配置 = 双向）。tag 载体只在程序集缺失时兜底（下方）。
            var exitOnlyType = FindCustomStubType(go, "TeleportalExitOnly");
            var exitOnlyComp = exitOnlyType != null ? go.GetComponent(exitOnlyType) : null;
            if (exitOnlyComp != null)
            {
                var flag = GetStubField(exitOnlyComp, "m_enabled");
                tdto.exitOnly = !(flag is bool) || (bool)flag;
            }
            else
            {
                // 程序集尚未就位（首次配置/未编译）时组件不存在，按 tag 载体还原，
                // 否则 web 往返会把刚配的单向静默抹掉。
                var tagComp = go.GetComponent<SpecificPseudoPrefabTag>();
                if (tagComp != null && !string.IsNullOrEmpty(tagComp.prefabTag)
                    && tagComp.prefabTag.StartsWith(TeleportalExitOnlyTagPrefix, StringComparison.Ordinal))
                {
                    var payload = tagComp.prefabTag.Substring(TeleportalExitOnlyTagPrefix.Length).Trim();
                    tdto.exitOnly = payload != "0";
                }
            }
            item.teleportal = tdto;
            return;
        }

        var utensil = go.GetComponent<PseudoPrefabCookingUtensilStub>();
        // 喷雾喷罐被（历史/误配）标成锅具时不作为锅具导出：保持普通道具
        // （宿主 CookingUtensil.Setup 对无容器的 child 会 NRE）。
        if (utensil != null && !LayoutEditorCookingUtensilGuard.IsIngredientSpray(utensil.pseudoPrefabSO))
        {
            item.stubKind = "CookingUtensil";
            var udto = new LayoutCookingUtensilStubDto { capacity = utensil.capacity };
            // 时间参数：读 CustomStub.UtensilTimingConfig（权威通道，反射；LevelEditorStub
            // / LevelEditor 均不改动），仅 >0 导出（0 = 未配置 = prefab 默认）。
            ExportUtensilTiming(go, udto);
            if (utensil.allowedIngredientSOs != null && utensil.allowedIngredientSOs.Length > 0)
            {
                // 跳过 null 引用（历史迁移/引用断裂残留）：不导出为空 guid，否则前端
                // 原样回传后 LoadIngredientSOs 会把它写成 None，形成「三个 none」残留。
                // 蒸笼的混合子菜谱组成食材只用于运行时 Composite 放入校验，不展示为额外食材。
                var technicalIngredientSOs = new HashSet<ScriptableObject>();
                bool isSteamer = go.name.IndexOf("steamer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (utensil.pseudoPrefabSO != null && utensil.pseudoPrefabSO.prefabName != null &&
                     utensil.pseudoPrefabSO.prefabName.IndexOf("steamer", StringComparison.OrdinalIgnoreCase) >= 0);
                if (isSteamer)
                {
                    for (int i = 0; i < utensil.allowedIngredientSOs.Length; i++)
                    {
                        var custom = utensil.allowedIngredientSOs[i] as CustomRecipeSO;
                        if (custom == null || custom.type != CustomRecipeSO.RecipeType.Mixed ||
                            custom.compositionSOs == null)
                            continue;
                        for (int j = 0; j < custom.compositionSOs.Length; j++)
                        {
                            if (custom.compositionSOs[j] != null)
                                technicalIngredientSOs.Add(custom.compositionSOs[j]);
                        }
                    }
                }
                var guids = new System.Collections.Generic.List<string>();
                for (int i = 0; i < utensil.allowedIngredientSOs.Length; i++)
                {
                    var so = utensil.allowedIngredientSOs[i];
                    if (so == null || technicalIngredientSOs.Contains(so))
                        continue;
                    guids.Add(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(so)));
                }

                udto.allowedIngredientGuids = guids.ToArray();
            }
            if (utensil.allowedCookingStationTypes != null && utensil.allowedCookingStationTypes.Length > 0)
            {
                var stations = new System.Collections.Generic.List<string>();
                for (int i = 0; i < utensil.allowedCookingStationTypes.Length; i++)
                    stations.Add(utensil.allowedCookingStationTypes[i].ToString());
                udto.stationTypes = stations.ToArray();
            }
            // 锅内模型数组与 allowedIngredientSOs 按下标对齐（PseudoPrefabCookingUtensil.
            // Setup 逐条取 models[i]/modelSOs[i]）：null 槽导出为 "" 占位而不是丢弃，
            // 否则前端回传后模型会错位到别的食材上（意面煎锅炸虾饼/煎鱼模型等）。
            if (utensil.models != null && utensil.models.Length > 0)
            {
                var guids = new System.Collections.Generic.List<string>();
                for (int i = 0; i < utensil.models.Length; i++)
                {
                    var model = utensil.models[i];
                    guids.Add(model != null
                        ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(model))
                        : "");
                }
                udto.modelGuids = guids.ToArray();
            }
            if (utensil.modelSOs != null && utensil.modelSOs.Length > 0)
            {
                var guids = new System.Collections.Generic.List<string>();
                for (int i = 0; i < utensil.modelSOs.Length; i++)
                {
                    var so = utensil.modelSOs[i];
                    guids.Add(so != null
                        ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(so))
                        : "");
                }
                udto.modelSoGuids = guids.ToArray();
            }

            item.cookingUtensil = udto;
            return;
        }

        // 可移动火锅（CustomStub.PushablePot，关卡集程序集反射读回）：stubKind 保持空，
        // 容量/时间/额外食材经 cookingUtensil 往返（与写回分支的数据通道一致；
        // 组件为权威，无组件=未配置=导出空，web 按原版默认显示）。
        if (dispenserPrefabId == "web_utensil_large_pot_01_pushable")
        {
            var ppType = FindCustomStubType(go, "PushablePot");
            var pp = ppType != null ? go.GetComponent(ppType) : null;
            if (pp != null)
            {
                var pdto = new LayoutCookingUtensilStubDto();
                var cap = GetStubField(pp, "m_capacity");
                if (cap is int && (int)cap > 0)
                    pdto.capacity = (int)cap;
                var cook = GetStubField(pp, "m_cookTime");
                if (cook is float && (float)cook > 0f)
                    pdto.cookTime = (float)cook;
                var burn = GetStubField(pp, "m_burnTime");
                if (burn is float && (float)burn > 0f)
                    pdto.burnTime = (float)burn;
                var bundles = GetStubField(pp, "m_extraIngredientBundles") as string[];
                var paths = GetStubField(pp, "m_extraIngredientPaths") as string[];
                if (bundles != null && bundles.Length > 0)
                {
                    var guids = new System.Collections.Generic.List<string>();
                    for (int i = 0; i < bundles.Length; i++)
                    {
                        var g = FindPseudoPrefabSOGuid(bundles[i],
                            paths != null && i < paths.Length ? paths[i] : null);
                        if (!string.IsNullOrEmpty(g))
                            guids.Add(g);
                    }
                    if (guids.Count > 0)
                        pdto.allowedIngredientGuids = guids.ToArray();
                }
                item.cookingUtensil = pdto;
            }
            // soArray（大锅 SO 载体，槽 0）与外观皮肤 guid 必须随分支导出：
            // 本分支提前 return，走不到方法末尾的通用导出——漏掉时 web 往返
            // 会把 soArray 当空数据回传（2026-09-12 事故：槽 0 被清空 =
            // 预览/Play 全部无锅模型；写回侧已加结构性数据守卫双保险）。
            ExportSoArrayIfPresent(go, item);
            ExportPseudoPrefabGuidIfPresent(go, item);
            return;
        }

        var travelator = go.GetComponent<PseudoPrefabTravelatorStub>();
        if (travelator != null)
        {
            item.stubKind = "Travelator";
            item.travelator = new LayoutTravelatorStubDto { speed = travelator.speed };
            // 定时反转：读 CustomStub.TravelatorReverser（权威通道，反射；
            // 组件缺失=未配置=不导出，web 按未配置显示）。
            var revType = FindCustomStubType(go, "TravelatorReverser");
            var revComp = revType != null ? go.GetComponent(revType) : null;
            if (revComp != null)
            {
                item.travelator.timedReverse = new LayoutTravelatorReverseDto
                {
                    enabled = GetStubField(revComp, "m_enabled") is bool && (bool)GetStubField(revComp, "m_enabled"),
                    forwardSeconds = GetStubField(revComp, "m_forwardSeconds") is float ? (float)GetStubField(revComp, "m_forwardSeconds") : 10f,
                    backwardSeconds = GetStubField(revComp, "m_backwardSeconds") is float ? (float)GetStubField(revComp, "m_backwardSeconds") : 10f,
                    startReversed = GetStubField(revComp, "m_startReversed") is bool && (bool)GetStubField(revComp, "m_startReversed"),
                    turnAngle = GetStubField(revComp, "m_turnAngle") is float ? (float)GetStubField(revComp, "m_turnAngle") : 180f
                };
            }
            return;
        }

        var flamethrower = go.GetComponent<PseudoPrefabFlamethrowerStub>();
        if (flamethrower != null)
        {
            item.stubKind = "Flamethrower";
            item.flamethrower = new LayoutFlamethrowerStubDto { cookingRate = flamethrower.cookingRate };
            return;
        }

        var returnStation = go.GetComponent<PseudoPrefabPlateReturnStub>();
        if (returnStation != null)
        {
            item.stubKind = !string.IsNullOrEmpty(item.prefabAssetPath) && item.prefabAssetPath.Contains("GlassReturn")
                ? "GlassReturn"
                : "PlateReturn";
            item.plateReturn = new LayoutPlateReturnStubDto { returnClean = returnStation.returnClean };
            ExportPseudoPrefabGuidIfPresent(go, item);
            return;
        }

        var plateStack = go.GetComponent<PseudoPrefabCleanPlateStackStub>();
        if (plateStack != null)
        {
            item.stubKind = "CleanPlateStack";
            var pdto = new LayoutCleanPlateStackStubDto { plateCount = plateStack.plateCount };
            if (plateStack.platePseudoPrefabSO != null)
            {
                var path = AssetDatabase.GetAssetPath(plateStack.platePseudoPrefabSO);
                pdto.platePrefabGuid = AssetDatabase.AssetPathToGUID(path);
            }

            item.cleanPlateStack = pdto;
            return;
        }

        // 完整 prefab 堆（commonW5 茶杯堆/脏茶杯堆：无 wrapper stub，写回只挂
        // CustomStub.CleanPlateStackSeeder）——按 seeder 反射回读数量，保证
        // 场景 → web 的 plateCount 往返。
        var seederType = FindCustomStubType(go, "CleanPlateStackSeeder");
        if (seederType != null)
        {
            var seeder = go.GetComponent(seederType);
            if (seeder != null)
            {
                var countField = seederType.GetField("plateCount");
                int seeded = countField != null && countField.GetValue(seeder) is int
                    ? (int)countField.GetValue(seeder) : 5;
                item.stubKind = "CleanPlateStack";
                item.cleanPlateStack = new LayoutCleanPlateStackStubDto { plateCount = seeded };
                return;
            }
        }

        var burner = go.GetComponent<PseudoPrefabBurnerStub>();
        if (burner != null)
        {
            item.stubKind = "Burner";
            item.burner = new LayoutBurnerStubDto
            {
                fireMode = (int)burner.fireMode,
                airTime = burner.airTime,
                randomTargetOrder = burner.randomTargetOrder,
                hideVisual = burner.hideVisual
            };
            return;
        }

        var switchStub = go.GetComponent<PseudoPrefabSwitchStub>();
        if (switchStub != null)
        {
            // 大炮开关（Unity 里带五角星标志的发射按钮）与普通开关共用
            // PseudoPrefabSwitchStub，按 prefabName 区分导出类型（往返不丢类型）。
            var so = switchStub.pseudoPrefabSO;
            var prefabName = so != null ? so.prefabName : string.Empty;
            item.stubKind = (prefabName == "p_dlc08_button_cannon" || prefabName == "p_dlc09_button_cannon")
                ? "CannonSwitch" : "Switch";
            var sdto = new LayoutSwitchStubDto { startEnabled = switchStub.startEnabled };
            if (switchStub.activeMaterial != null
                && !LayoutEditorSwitchMaterialRepair.IsMaterialSO(switchStub.activeMaterial))
                LayoutEditorLog.LogWarning("switch material: 场景外观 SO 不是材质，已忽略: "
                    + go.name + " activeMaterial=" + switchStub.activeMaterial.name);
            if (switchStub.inactiveMaterial != null
                && !LayoutEditorSwitchMaterialRepair.IsMaterialSO(switchStub.inactiveMaterial))
                LayoutEditorLog.LogWarning("switch material: 场景外观 SO 不是材质，已忽略: "
                    + go.name + " inactiveMaterial=" + switchStub.inactiveMaterial.name);
            sdto.activeMaterialGuid = ExportSwitchMaterialGuid(go, switchStub.activeMaterial,
                "activeMaterial", LayoutEditorSwitchMaterialRepair.DefaultActiveSoPath);
            sdto.inactiveMaterialGuid = ExportSwitchMaterialGuid(go, switchStub.inactiveMaterial,
                "inactiveMaterial", LayoutEditorSwitchMaterialRepair.DefaultInactiveSoPath);
            ApplyTintToSwitchDto(go, sdto);
            item.switchStub = sdto;
            return;
        }

        var pressureSwitch = go.GetComponent<PseudoPrefabPressureSwitchStub>();
        if (pressureSwitch != null)
        {
            item.stubKind = "PressureSwitch";
            var pdto = new LayoutPressureSwitchStubDto();
            if (pressureSwitch.occupiedMaterialSO != null
                && !LayoutEditorSwitchMaterialRepair.IsMaterialSO(pressureSwitch.occupiedMaterialSO))
                LayoutEditorLog.LogWarning("switch material: 场景外观 SO 不是材质，已忽略: "
                    + go.name + " occupiedMaterialSO=" + pressureSwitch.occupiedMaterialSO.name);
            if (pressureSwitch.unoccupiedMaterialSO != null
                && !LayoutEditorSwitchMaterialRepair.IsMaterialSO(pressureSwitch.unoccupiedMaterialSO))
                LayoutEditorLog.LogWarning("switch material: 场景外观 SO 不是材质，已忽略: "
                    + go.name + " unoccupiedMaterialSO=" + pressureSwitch.unoccupiedMaterialSO.name);
            pdto.occupiedMaterialGuid = ExportSwitchMaterialGuid(go, pressureSwitch.occupiedMaterialSO,
                "occupiedMaterialSO", LayoutEditorSwitchMaterialRepair.DefaultActiveSoPath);
            pdto.unoccupiedMaterialGuid = ExportSwitchMaterialGuid(go, pressureSwitch.unoccupiedMaterialSO,
                "unoccupiedMaterialSO", LayoutEditorSwitchMaterialRepair.DefaultInactiveSoPath);
            ApplyTintToPressureDto(go, pdto);
            item.pressureSwitch = pdto;
            return;
        }

        // 莲花压力地板（dlc13_lotuspressureswitch_*）：无 PressureSwitchStub，
        // 是 TriggerZone + Animator 驱动的特殊地板。这里标记为 PressureSwitch
        // 让前端显示颜色面板，并继续走通用 PseudoPrefabStub 导出 pseudoPrefabGuid。
        if (IsLotusPressureSwitchWrapper(go, item))
        {
            item.stubKind = "PressureSwitch";
            var lpdto = new LayoutPressureSwitchStubDto();
            ApplyTintToPressureDto(go, lpdto);
            item.pressureSwitch = lpdto;
        }

        var terminal = go.GetComponent<PseudoPrefabTerminalStub>();
        if (terminal != null)
        {
            item.stubKind = "Terminal";
            var tdto = new LayoutTerminalStubDto();
            if (terminal.pilotableObject != null)
            {
                // 摇杆组根绑定不导出 "u:" id（组根每次烘焙可重建，id 会过期成
                // 死引用 → 下次写回被误降级）；权威引用在 pilot 组的
                // terminalInstanceId（AnimGroupImporter 反查回填）。
                if (!PilotGroupBakery.IsUnderPilotRoot(terminal.pilotableObject.transform))
                {
                    // 反向映射：pilotable 已被重定向到伪 prefab child 时，上报其伪根
                    // instanceId（与前端 item id 对齐，往返不丢绑定显示）。
                    var idGo = terminal.pilotableObject;
                    var parentT = idGo.transform.parent;
                    if (parentT != null
                        && parentT.GetComponent<PilotMovement>() == null
                        && parentT.GetComponent<PseudoPrefab>() != null)
                        idGo = parentT.gameObject;
                    tdto.pilotableObjectInstanceId = "u:" + idGo.GetInstanceID();
                }
            }
            item.terminal = tdto;
            return;
        }

        // 石炉台（oven_furnace_medieval）：上游 PseudoPrefabHeatedOvenStub.heatedStation
        // 场景引用导出为 "u:<instanceID>"（反向映射伪根，同 Terminal）。
        var heatedOven = go.GetComponent<PseudoPrefabHeatedOvenStub>();
        if (heatedOven != null)
        {
            item.stubKind = "HeatedOven";
            var hdto = new LayoutHeatedOvenStubDto();
            if (heatedOven.heatedStation != null)
            {
                var idGo = heatedOven.heatedStation;
                var parentT = idGo.transform.parent;
                if (parentT != null
                    && idGo.GetComponent<HeatedStation>() != null
                    && parentT.GetComponent<PseudoPrefab>() != null)
                    idGo = parentT.gameObject;
                hdto.heatedStationInstanceId = "u:" + idGo.GetInstanceID();
            }
            item.heatedOven = hdto;
            return;
        }

        // 摇杆灯（ControlTerminal_Marker）：绑定 = 伪根上的 WebCustomStubRuntime
        // JoystickMarkerLink 组件（序列化 GameObject 引用）。未绑定的灯也标记
        // stubKind（前端右键面板/连线识别），markerLight 留空。
        var markerLightStub = go.GetComponent<PseudoPrefabMarkerStub>();
        if (markerLightStub != null)
        {
            item.stubKind = "MarkerLight";
            var mdto = new LayoutMarkerLightStubDto();
            var linkType = FindCustomStubType(go, "JoystickMarkerLink");
            if (linkType != null)
            {
                var link = go.GetComponent(linkType);
                if (link != null)
                {
                    var f = linkType.GetField("joystickWrapper");
                    var jw = f != null ? f.GetValue(link) as GameObject : null;
                    if (jw != null)
                        mdto.joystickInstanceId = "u:" + jw.GetInstanceID();
                }
            }
            item.markerLight = mdto;
            return;
        }

        // 大炮（dlc08/dlc09 cannon）：Cannon/PilotRotation 都在 bundle child 上，
        // 导出限位（±180 = 自由旋转）供前端往返。
        var cannonComp = go.GetComponentInChildren<Cannon>();
        if (cannonComp != null)
        {
            var pilotRot = cannonComp.GetComponent<PilotRotation>();
            item.stubKind = "Cannon";
            if (pilotRot != null)
            {
                item.cannon = new LayoutCannonStubDto
                {
                    freeRotation = pilotRot.m_maxLimitDegrees >= 180f || pilotRot.m_minLimitDegrees <= -180f
                };
            }
            return;
        }

        var soArray = go.GetComponent<PseudoPrefabSOArray>();
        if (soArray != null && soArray.pseudoPrefabSOs != null && soArray.pseudoPrefabSOs.Length > 0)
        {
            var guids = new string[soArray.pseudoPrefabSOs.Length];
            for (int i = 0; i < soArray.pseudoPrefabSOs.Length; i++)
                guids[i] = soArray.pseudoPrefabSOs[i] != null
                    ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(soArray.pseudoPrefabSOs[i]))
                    : string.Empty;
            item.soArray = new LayoutSOArrayStubDto { pseudoPrefabGuids = guids };
        }

        var mmStub = go.GetComponent<PseudoPrefabMeshWithMaterialStub>();
        if (mmStub != null)
        {
            item.stubKind = "MeshWithMaterial";
            var mdto = new LayoutMeshWithMaterialStubDto();
            if (mmStub.pseudoPrefabSO != null)
                mdto.pseudoPrefabGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(mmStub.pseudoPrefabSO));
            if (mmStub.materialSO != null)
                mdto.materialGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(mmStub.materialSO));
            item.meshWithMaterial = mdto;
            return;
        }

        var pseudoStub = go.GetComponent<PseudoPrefabStub>();
        if (pseudoStub != null && pseudoStub.pseudoPrefabSO != null)
        {
            item.pseudoPrefabGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(pseudoStub.pseudoPrefabSO));
        }

        // 火锅灶台定时开关：运行时组件导出（无 stub 的火锅灶台会走到此末尾；
        // 带定时组件的其它物品理论上不存在，但此导出不依赖 stubKind）。
        // 组件类型在关卡集 Stub_<set> 程序集（CustomStub.TimedCookingSwitch），
        // 反射读取（FindCustomStubType 模式）。
        var tsType = FindCustomStubType(go, "TimedCookingSwitch");
        var timedComp = tsType != null ? go.GetComponent(tsType) : null;
        if (timedComp != null)
        {
            item.timedSwitch = new LayoutTimedSwitchDto
            {
                enabled = GetStubField(timedComp, "m_enabled") is bool && (bool)GetStubField(timedComp, "m_enabled"),
                onSeconds = GetStubField(timedComp, "m_onSeconds") is float ? (float)GetStubField(timedComp, "m_onSeconds") : 30f,
                offSeconds = GetStubField(timedComp, "m_offSeconds") is float ? (float)GetStubField(timedComp, "m_offSeconds") : 30f,
                startOn = GetStubField(timedComp, "m_startOn") is bool && (bool)GetStubField(timedComp, "m_startOn")
            };
        }
    }

    /// <summary>上游分料机进度条（ClientIngredientSplitter）依赖 cookingUISO；
    /// 上游模板/旧场景未赋值时会在编辑器 Play 的空引用。写回时统一补默认 UI，
    /// 只填空值，不覆盖用户已配置的 UI。</summary>
    public static void EnsureIngredientSplitterDefaultUI(GameObject go)
    {
        if (go == null)
            return;
        var splitter = go.GetComponent("IngredientSplitter");
        if (splitter == null)
            return;
        var so = new SerializedObject(splitter);
        var p = so.FindProperty("cookingUISO");
        if (p == null || p.objectReferenceValue != null)
            return;
        var cookingUI = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(IngredientSplitterCookingUI);
        if (cookingUI == null)
            return;
        Undo.RecordObject(splitter, "Layout Editor Splitter CookingUI Default");
        p.objectReferenceValue = cookingUI;
        so.ApplyModifiedProperties();
    }

    private class DoorColliderSpec
    {
        public Vector3 size;
        public Vector3 center;
    }

    private static readonly Dictionary<string, DoorColliderSpec> DoorColliderCache =
        new Dictionary<string, DoorColliderSpec>(StringComparer.Ordinal);

    /** 门扇 prefab 识别：排除门框/门洞。 */
    private static bool IsDoorPrefabId(string prefabId)
    {
        if (string.IsNullOrEmpty(prefabId)) return false;
        string id = prefabId.ToLowerInvariant();
        if (id.IndexOf("door", StringComparison.Ordinal) < 0) return false;
        if (id.IndexOf("doorway", StringComparison.Ordinal) >= 0) return false;
        if (id.IndexOf("door_frame", StringComparison.Ordinal) >= 0) return false;
        if (id.IndexOf("doorframe", StringComparison.Ordinal) >= 0) return false;
        return true;
    }

    /// <summary>门扇碰撞盒：优先用装饰导出模型的实际 AABB（与 prefab 根同空间），
    ///  这样不同主题/尺寸的门都能贴合；缺模型时用 DLC5 实测值或通用门扇兜底。</summary>
    private static bool TryGetDoorColliderSpec(LayoutItemDto item, string prefabId,
        out DoorColliderSpec spec)
    {
        spec = null;
        if (prefabId == "p_dlc5_door_01")
        {
            spec = new DoorColliderSpec
            {
                size = new Vector3(0.208f, 1.651f, 0.934f),
                center = new Vector3(0f, 0.987f, -0.470f)
            };
            return true;
        }
        if (item == null || string.IsNullOrEmpty(item.prefabGuid))
            return false;
        DoorColliderSpec cached;
        if (DoorColliderCache.TryGetValue(item.prefabGuid, out cached))
        {
            spec = cached;
            return spec != null;
        }
        string root = System.IO.Directory.GetParent(Application.dataPath).FullName;
        string path = System.IO.Path.Combine(root,
            "exports/decor/models/" + item.prefabGuid + "/model.obj");
        if (!System.IO.File.Exists(path))
        {
            DoorColliderCache[item.prefabGuid] = null;
            return false;
        }
        bool any = false;
        float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
        float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
        try
        {
            using (var sr = new System.IO.StreamReader(path))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (!line.StartsWith("v ", StringComparison.Ordinal)) continue;
                    string[] parts = line.Split(new char[] { ' ' },
                        StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 4) continue;
                    float x, y, z;
                    if (!float.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out x)) continue;
                    if (!float.TryParse(parts[2], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out y)) continue;
                    if (!float.TryParse(parts[3], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out z)) continue;
                    any = true;
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                    if (z < minZ) minZ = z; if (z > maxZ) maxZ = z;
                }
            }
        }
        catch (Exception e)
        {
            LayoutEditorLog.LogWarning("[LayoutEditor] 门碰撞读取失败 " + path + ": " + e.Message);
        }
        if (!any)
        {
            DoorColliderCache[item.prefabGuid] = null;
            return false;
        }
        spec = new DoorColliderSpec
        {
            size = new Vector3(maxX - minX, maxY - minY, maxZ - minZ),
            center = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f,
                (minZ + maxZ) * 0.5f)
        };
        DoorColliderCache[item.prefabGuid] = spec;
        return true;
    }

    private static void ApplyDoorCollision(GameObject go, LayoutItemDto item)
    {
        if (go == null || item == null || string.IsNullOrEmpty(item.prefabAssetPath)) return;
        string prefabId = System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath);
        if (!IsDoorPrefabId(prefabId)) return;

        DoorColliderSpec spec;
        if (!TryGetDoorColliderSpec(item, prefabId, out spec))
        {
            // 无导出模型的旧门：按 1 格宽 × 2m 高 × 0.2m 厚、门轴在根原点的通用门扇兜底。
            float w = item.footprint != null && item.footprint.cellsZ > 0f
                ? Mathf.Max(0.5f, item.footprint.cellsZ * LayoutEditorCatalogLookup.GridCellSize - 0.25f)
                : 0.95f;
            spec = new DoorColliderSpec
            {
                size = new Vector3(0.2f, 2f, w),
                center = new Vector3(0f, 1f, -w * 0.5f)
            };
        }

        int walls = LayerMask.NameToLayer("Walls");
        if (walls >= 0) go.layer = walls;
        var col = go.GetComponent<BoxCollider>();
        if (col == null)
            col = Undo.AddComponent<BoxCollider>(go);
        else
            Undo.RecordObject(col, "Layout Editor Door Collision");
        col.isTrigger = false;
        col.size = spec.size;
        col.center = spec.center;
        EditorUtility.SetDirty(col);
        EditorUtility.SetDirty(go);
    }

    public static void ApplyStub(GameObject go, LayoutItemDto item)
    {
        if (go == null || item == null)
            return;

        // 管理器环境 rig 防误挂守卫：rig 物体（CheatManager/RatManager 等）绝不接受
        // 物品 stub——一旦钉上（且 baseStub 不存在 → pseudoPrefabSO 空）Play 期
        // Init 即 NRE 中断全部初始化（2026-09-28 test_juice 事故）。
        if (IsUnderManagerEnvironment(go.transform))
        {
            LayoutEditorLog.LogWarning("[LayoutEditor] ApplyStub 拒绝：目标物体 " + go.name +
                " 位于管理器环境 rig 内（物品 " + (item.displayName ?? "?") + " 的组件不得挂载于此）");
            return;
        }

        EnsureIngredientSplitterDefaultUI(go);
        var splitterComponent = go.GetComponent("IngredientSplitter") as Component;
        if (splitterComponent != null)
            LayoutEditorIngredientSplitterMigration.TryMigrate(splitterComponent, true);
        // 门扇碰撞：门 prefab 只有 MeshFilter/MeshRenderer，默认可穿过。写回时在
        // 伪根上补 BoxCollider（尺寸优先读 exports/decor/models/<guid>/model.obj，
        // DLC5 门有精确兜底），随动画组旋转——关门挡住门洞、开门旋到侧面。
        ApplyDoorCollision(go, item);

        if (item.resetAppearance)
        {
            // 切回默认：还原预制件自带 SO。还原失败（非预制实例）再尝试目录里的默认 guid。
            if (!RestorePrefabAppearance(go))
                TryAssignAppearance(go, item.pseudoPrefabGuid);
        }
        else if (!string.IsNullOrEmpty(item.pseudoPrefabGuid))
        {
            // 仅当 guid 能解析才写入；解析失败时保留 prefab 继承的 SO，
            // 避免把 pseudoPrefabSO 置空 → 宿主 PseudoPrefabManager 空引用抛异常。
            TryAssignAppearance(go, item.pseudoPrefabGuid);
        }

        // 食材箱外观防御：静态网格箱皮肤（dlc03/07/08/09/13 箱）已从外观目录移除——
        // 宿主 PseudoPrefabDispenser.Setup 的箱面图标渲染只支持「盖子节点
        // SkinnedMeshRenderer / 根节点 MeshRenderer」，静态箱两者皆无会抛
        // MissingComponentException 并中断 ResetAllPseudoPrefabs 循环（其后所有
        // 伪预制件不初始化）。若食材箱 wrapper 的 SO 是悬挂引用（皮肤资产已删/
        // guid 失效），回退默认箱 Dispenser01SO，避免运行时空引用 NRE。
        if (go.GetComponent<PseudoPrefabDispenser>() != null)
        {
            var pseudoStub = go.GetComponent<PseudoPrefabStub>();
            if (pseudoStub != null && pseudoStub.pseudoPrefabSO == null)
            {
                var baseSo = LoadPseudoPrefabSO("3085f7abbd164904dbf7ff588c076f4b"); // Dispenser01SO
                if (baseSo != null)
                {
                    Undo.RecordObject(pseudoStub, "Layout Editor Dispenser Base Skin");
                    pseudoStub.pseudoPrefabSO = baseSo;
                }
            }
        }

        if (item.soArray != null && item.soArray.pseudoPrefabGuids != null)
        {
            // 可移动火锅的 soArray 是结构性数据（prefab 烘焙的「大锅 SO 槽 0」载体，
            // 运行时 PushablePot.PotSO / 编辑器预览都靠它装配锅模型）——绝不接受
            // web 写回改写（2026-09-12 事故：web 端空列表往返把槽 0 清成
            // Array.size=0，预览与 Play 全部无锅模型）。
            var soPid = !string.IsNullOrEmpty(item.prefabAssetPath)
                ? System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath)
                : "";
            if (soPid == "web_utensil_large_pot_01_pushable")
            {
                if (item.soArray.pseudoPrefabGuids.Length > 0)
                    LayoutEditorLog.LogWarning("[LayoutEditor] 可移动火锅的 soArray 为结构性数据（大锅 SO 载体），已忽略 web 传入的 soArray: " + go.name);
            }
            else
            {
                var soArray = go.GetComponent<PseudoPrefabSOArray>();
                if (soArray == null && item.soArray.pseudoPrefabGuids.Length > 0)
                {
                    // 酱料机/饮料机的多选列表（游戏内开关循环切换，见 LayoutEditorItemSwitcherPatch）：
                    // 原 prefab 没有 PseudoPrefabSOArray 组件，写回时补加。
                    if (IsSpecialDispenserPrefabId(soPid))
                        soArray = Undo.AddComponent<PseudoPrefabSOArray>(go);
                }
                if (soArray != null)
                {
                    Undo.RecordObject(soArray, "Layout Editor SOArray");
                    soArray.pseudoPrefabSOs = LoadPseudoPrefabSOs(item.soArray.pseudoPrefabGuids);
                }
            }
        }

        // 火锅灶台定时开关：伪根烘焙 customStub 运行时循环组件（关卡集 Stub_<set>
        // 程序集，随场景保存；游戏侧由 OC2LevelRuntimeLoader 加载后解析）。
        // 必须在空 stubKind 提前 return 之前处理——火锅灶台无任何 stub 组件。
        // enabled=false 也保留组件（配置随场景往返不丢，运行时不生效）。
        // 双通道：组件为权威；tag "TimedSwitch|e,on,off,s" 供程序集缺失时自愈。
        //
        // 防污染守卫（2026-09-03 s_test12/s_test2 事故）：merge 期间脏数据曾让
        // item.timedSwitch 出现在非灶台物品上，组件+tag 被烘到全场景对象（饮料机的
        // TimedSwitch| tag 覆盖掉 prefab 自带的机器 tag → 包装 TriggerOnObject
        // 翻译层失效 → 开关无法切换饮料）。非灶台物品一律不烘，且清除已有残留。
        {
            var burnerPid = !string.IsNullOrEmpty(item.prefabAssetPath)
                ? System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath)
                : "";
            if (string.IsNullOrEmpty(burnerPid))
            {
                // 回退：以场景对象自身的伪 prefab SO 名判定（防 DTO 缺路径时误清合法灶台）
                var baseStub = go.GetComponent<PseudoPrefabStub>();
                if (baseStub != null && baseStub.pseudoPrefabSO != null)
                    burnerPid = baseStub.pseudoPrefabSO.prefabName ?? "";
            }
            bool isHotpotBurner = burnerPid == "cooking_region_floorburner"
                || burnerPid == "web_cooking_region_floorburner"
                || burnerPid == "web_dlc10_cooking_region_floorburner";
            var tsType = FindCustomStubType(go, "TimedCookingSwitch");
            var timedComp = tsType != null ? go.GetComponent(tsType) : null;
            if (item.timedSwitch != null && isHotpotBurner)
            {
                float onSec = Mathf.Max(3f, item.timedSwitch.onSeconds);
                float offSec = Mathf.Max(3f, item.timedSwitch.offSeconds);
                if (tsType == null)
                {
                    LayoutEditorLog.LogWarning("[LayoutEditor] 关卡集缺 stub 程序集，火锅灶台定时开关仅写入 tag 载体（CustomStubCopyRequested）: " + go.name);
                    var setName = LevelSetOfScenePath(go.scene.path);
                    if (!string.IsNullOrEmpty(setName) && CustomStubCopyRequested != null)
                        CustomStubCopyRequested(setName);
                }
                else
                {
                    if (timedComp == null)
                        timedComp = Undo.AddComponent(go, tsType);
                    else
                        Undo.RecordObject(timedComp, "Layout Editor Timed Cooking Switch");
                    SetStubField(timedComp, "m_enabled", item.timedSwitch.enabled);
                    SetStubField(timedComp, "m_onSeconds", onSec);
                    SetStubField(timedComp, "m_offSeconds", offSec);
                    SetStubField(timedComp, "m_startOn", item.timedSwitch.startOn);
                }
                SetCustomStubTag(go, "TimedSwitch|"
                    + (item.timedSwitch.enabled ? "1" : "0") + ","
                    + onSecondsString(onSec) + ","
                    + onSecondsString(offSec) + ","
                    + (item.timedSwitch.startOn ? "1" : "0"));
            }
            else
            {
                if (item.timedSwitch != null && !isHotpotBurner)
                    LayoutEditorLog.LogWarning("[LayoutEditor] 非火锅灶台物品携带定时开关配置，已丢弃并清除残留（防污染守卫）: " + go.name);
                if (timedComp != null)
                    Undo.DestroyObjectImmediate(timedComp);
                ClearCustomStubTag(go, "TimedSwitch|");
            }
        }

        if (string.IsNullOrEmpty(item.stubKind))
        {
            // 可移动火锅：stubKind 为空（不挂 CookingUtensil stub），但锅具管理的
            //  allowedIngredientGuids 仍要落到 customStub 装配组件上（运行时与默认许可表合并重建）。
            // 组件类型在关卡集程序集（CustomStub.PushablePot），反射写入；
            // tag 载体 "PushablePot|pot;食材节点…" 与 soArray 槽 0（prefab 自带大锅 SO）双兜底。
            var pushablePid = !string.IsNullOrEmpty(item.prefabAssetPath)
                ? System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath)
                : "";
            bool pushableHasTimes = item.cookingUtensil != null
                && (item.cookingUtensil.cookTime > 0f || item.cookingUtensil.burnTime > 0f);
            bool pushableHasCapacity = item.cookingUtensil != null && item.cookingUtensil.capacity > 0;
            if (pushablePid == "web_utensil_large_pot_01_pushable" &&
                item.cookingUtensil != null &&
                (item.cookingUtensil.allowedIngredientGuids != null || pushableHasTimes || pushableHasCapacity))
            {
                // 仅写时间（allowedIngredientGuids == null）时不清空已有食材配置：
                // 食材数组与 tag 只在 guid 列表显式到场时重建。
                bool hasIngredientList = item.cookingUtensil.allowedIngredientGuids != null;
                var bundles = new System.Collections.Generic.List<string>();
                var paths = new System.Collections.Generic.List<string>();
                if (hasIngredientList)
                {
                    foreach (var g in item.cookingUtensil.allowedIngredientGuids)
                    {
                        var so = LoadPseudoPrefabSO(g);
                        if (so == null || string.IsNullOrEmpty(so.assetPath))
                            continue;
                        bundles.Add(so.bundleName ?? "");
                        paths.Add(so.assetPath);
                    }
                }

                var ppType = FindCustomStubType(go, "PushablePot");
                if (ppType != null)
                {
                    var pushable = go.GetComponent(ppType);
                    if (pushable == null)
                        pushable = Undo.AddComponent(go, ppType);
                    if (hasIngredientList)
                    {
                        SetStubField(pushable, "m_extraIngredientBundles", bundles.ToArray());
                        SetStubField(pushable, "m_extraIngredientPaths", paths.ToArray());
                    }
                    // 时间参数（0 = 原版默认；装配时经 CustomStub.UtensilTiming 应用）
                    SetStubField(pushable, "m_cookTime", item.cookingUtensil.cookTime > 0f ? item.cookingUtensil.cookTime : 0f);
                    SetStubField(pushable, "m_burnTime", item.cookingUtensil.burnTime > 0f ? item.cookingUtensil.burnTime : 0f);
                    // 容量：未配置时写原版默认容量（大锅=4，NativeUtensilCapacityForId），
                    // 烘焙数据永不为 0——0 会被宿主 Setup 写进 IngredientContainer 导致
                    // 「吞菜」（LevelEditor 宿主文件禁改，守护只能落在数据侧；
                    // CustomStub.PushablePot 装配侧 >0 才写，与此双保险）。
                    SetStubField(pushable, "m_capacity", item.cookingUtensil.capacity > 0 ? item.cookingUtensil.capacity : NativeUtensilCapacityForId(pushablePid));
                }
                else if (hasIngredientList)
                {
                    LayoutEditorLog.LogWarning("[LayoutEditor] 关卡集缺 stub 程序集，可移动火锅食材配置仅写入 tag 载体: " + go.name);
                    var setName = LevelSetOfScenePath(go.scene.path);
                    if (!string.IsNullOrEmpty(setName) && CustomStubCopyRequested != null)
                        CustomStubCopyRequested(setName);
                }

                if (hasIngredientList)
                {
                    // tag 载体：第一项 = 大锅（soArray 槽 0 的 bundle:path），其余 = 食材节点
                    var potEntry = "";
                    var soArray = go.GetComponent<PseudoPrefabSOArray>();
                    if (soArray != null && soArray.pseudoPrefabSOs != null && soArray.pseudoPrefabSOs.Length > 0
                        && soArray.pseudoPrefabSOs[0] != null
                        && !string.IsNullOrEmpty(soArray.pseudoPrefabSOs[0].bundleName))
                        potEntry = soArray.pseudoPrefabSOs[0].bundleName + ":" + soArray.pseudoPrefabSOs[0].assetPath;
                    var payload = new System.Text.StringBuilder("PushablePot|");
                    payload.Append(potEntry);
                    for (int i = 0; i < bundles.Count && i < paths.Count; i++)
                        payload.Append(";").Append(bundles[i]).Append(":").Append(paths[i]);
                    SetCustomStubTag(go, payload.ToString());
                }
            }
            return;
        }

        if (item.stubKind == "WebBackpack" && item.webBackpack != null)
        {
            ApplyWebBackpack(go, item);
            return;
        }

        if (item.stubKind == "WebKillerGhost" && item.webKillerGhost != null)
        {
            ApplyWebKillerGhost(go, item.webKillerGhost);
            return;
        }

        if (item.stubKind == "Kettle")
        {
            ApplyKettle(go, item.kettle);
            return;
        }

        if (item.stubKind == "Dispenser" && item.dispenser != null)
        {
            var pid = !string.IsNullOrEmpty(item.prefabAssetPath)
                ? System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath)
                : "";
            var isSpecialMachine = IsSpecialDispenserPrefabId(pid);
            var dispenser = go.GetComponent<PseudoPrefabDispenserStub>();
            var baseStub = FindExactBaseStub(go);
            if (dispenser == null)
            {
                // 酱料机/饮料机原 prefab 无 PseudoPrefabDispenserStub：写回时补加（并复用基础 stub 的 pseudoPrefabSO）
                if (!isSpecialMachine)
                {
                    LayoutEditorLog.LogWarning("[随机箱链路] ApplyStub: 场景对象缺少 PseudoPrefabDispenserStub" +
                        "（多为历史降级残留的普通道具，请在 web 删除后重放）: " + go.name + " id=" + (item.instanceId ?? "?"));
                    return;
                }
                dispenser = Undo.AddComponent<PseudoPrefabDispenserStub>(go);
                if (baseStub != null && dispenser.pseudoPrefabSO == null)
                    dispenser.pseudoPrefabSO = baseStub.pseudoPrefabSO;
            }

            // 「双 stub」修复（2026-10-06 真机卡加载事故）：派生 stub 就位后移除基础组件对
            // 并保证派生运行时存在，详见 PromoteDerivedStub 注释。
            PromoteDerivedStub(go);

            // 随机食材箱：烘焙关卡集 stub 程序集的 CustomStub.RandomCrate（反射软接入；
            // 程序集缺失时写持久化数据载体并按固定箱（首候选）临时生效，不降级）
            LayoutEditorLog.Log("[随机箱链路] ApplyStub Dispenser: " + go.name
                + " 单食材guid=" + (item.dispenser.spawnerItemPrefabGuid ?? "<null>")
                + " 随机=" + (item.dispenser.randomItemGuids != null ? item.dispenser.randomItemGuids.Length.ToString() + " 种" : "null"));
            if (ApplyRandomCrate(go, dispenser, item.dispenser, isSpecialMachine))
                return;

            Undo.RecordObject(dispenser, "Layout Editor Dispenser");
            var so = LoadPseudoPrefabSO(item.dispenser.spawnerItemPrefabGuid);
            // 普通食材箱未设置生成食材：宿主 PseudoPrefabDispenser.Setup 的 LoadAsset(null)
            // 会 NRE。降级为普通道具（保留 base stub/runtime），等用户选好食材再配置。
            if (so == null && !isSpecialMachine)
            {
                // RandomDispenser（随机食材箱专属道具）未配置随机列表：保留包装内置的
                // 默认食材，不降级（等用户配置随机候选）
                if (item.prefabAssetPath != null &&
                    item.prefabAssetPath.EndsWith("RandomDispenser.prefab", StringComparison.Ordinal))
                {
                    LayoutEditorLog.LogWarning("[随机箱链路] RandomDispenser 未配置随机候选，保留包装默认食材箱: " + go.name);
                    return;
                }
                LayoutEditorLog.LogWarning("[LayoutEditor] Apply Dispenser: 食材箱未设置生成食材，" +
                    "已降级为普通道具（请先选择食材）: " + go.name);
                LayoutEditorCookingUtensilGuard.DowngradeToBase(go, dispenser.pseudoPrefabSO);
                return;
            }
            // 食材真实 prefab 无 ISpawnableItem（如 TurkeySO 原始火鸡）：宿主
            // PseudoPrefabDispenser.Setup 的 RequireInterface 得 null → GetSubTexture NRE。
            if (!isSpecialMachine && so != null && !LayoutEditorCookingUtensilGuard.RealPrefabIsSpawnableIngredient(so))
            {
                LayoutEditorLog.LogWarning("[LayoutEditor] Apply Dispenser: 食材不可从食材箱产出（真实 prefab" +
                    " 无 ISpawnableItem），已降级为普通道具: " + go.name + "（" + so.name + "）");
                LayoutEditorCookingUtensilGuard.DowngradeToBase(go, dispenser.pseudoPrefabSO);
                return;
            }
            // node 型食材（assetPath 指 .asset 匹配节点，无实体 prefab）不能进【普通食材箱】：
            // 运行时 PseudoPrefabDispenser.Setup 按 GameObject 加载得 null 而 NRE。
            // 饮料机/酱料机豁免——其输出（饮料/酱料）本身就是 node 型（机器内置列表即如此）。
            // 已知映射自动替换为整食材（沙拉洋葱节点 → 整个沙拉洋葱，切 8 刀得到匹配形态）；
            // 未知 node 型则告警并跳过赋值（保留原值，避免写回必然崩溃的配置）。
            if (!isSpecialMachine && so != null && !string.IsNullOrEmpty(so.assetPath) &&
                !so.assetPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                var mapped = so.name == "dlc11onion_salad"
                    ? AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>("Assets/common03/food/Ingredients/dlc11/dlc11_onion_salad.asset")
                    : null;
                if (mapped != null)
                {
                    Debug.LogWarning("[LayoutEditor] Apply Dispenser: node 型食材 " + so.name
                        + " 不能放入食材箱，已自动替换为整食材 " + mapped.name + "（加工后得到匹配形态）");
                    so = mapped;
                }
                else
                {
                    Debug.LogWarning("[LayoutEditor] Apply Dispenser: node 型食材 " + so.name
                        + " 无实体 prefab，放入食材箱运行时会崩溃，已跳过（请在 Web 编辑器改选 prefab 型食材）");
                    return;
                }
            }
            Debug.Log("[LayoutEditor] Apply Dispenser: guid=" + (item.dispenser.spawnerItemPrefabGuid ?? "<empty>")
                + " -> " + (so != null ? so.name : "NULL"));
            dispenser.spawnerItemPrefabSO = so;
            // 酱料机/饮料机未传单食材时回落 soArray 首项（现为派生道具挂真实运行时组件，
            // spawnerItemPrefabSO 为空会让宿主/真机 PseudoPrefabDispenser.Setup 的
            // GetIngredientPrefabForOptional(null) NRE——机器输出本就是 soArray 循环列表）。
            if (so == null && isSpecialMachine && dispenser.spawnerItemPrefabSO == null)
            {
                var machineArray = go.GetComponent<PseudoPrefabSOArray>();
                if (machineArray != null && machineArray.pseudoPrefabSOs != null && machineArray.pseudoPrefabSOs.Length > 0)
                {
                    dispenser.spawnerItemPrefabSO = machineArray.pseudoPrefabSOs[0];
                    LayoutEditorLog.LogWarning("[随机箱链路] Apply Dispenser: 机器未配置单食材，已回落 soArray 首项: "
                        + go.name + "（" + dispenser.spawnerItemPrefabSO.name + "）");
                }
            }
            return;
        }

        if (item.stubKind == "AttachingFoodSpawner" && item.foodSpawner != null)
        {
            var spawner = go.GetComponent<PseudoPrefabAttachingFoodSpawnerStub>();
            if (spawner == null)
                return;

            var dto = item.foodSpawner;
            Undo.RecordObject(spawner, "Layout Editor Food Spawner");
            spawner.spawnInOrder = dto.spawnInOrder;
            spawner.triggerTime = dto.triggerTime;
            spawner.triggerAtStart = dto.triggerAtStart;

            if (dto.attachmentPrefabGuids != null)
            {
                var validSOs = new List<PseudoPrefabSO>();
                var validWeights = new List<float>();
                var guids = dto.attachmentPrefabGuids;
                for (int i = 0; i < guids.Length; i++)
                {
                    var so = LoadPseudoPrefabSO(guids[i]);
                    if (so == null)
                    {
                        LayoutEditorLog.LogWarning("[LayoutEditor] Apply AttachingFoodSpawner: 附件食材 guid 无法解析，已剔除: " +
                            go.name + " #" + i + " (" + (guids[i] ?? "") + ")");
                        continue;
                    }
                    validSOs.Add(so);
                    validWeights.Add(dto.weights != null && i < dto.weights.Length ? dto.weights[i] : 1f);
                }

                var serialized = new SerializedObject(spawner);
                var prefabsProp = serialized.FindProperty("attachmentPrefabSOs");
                if (prefabsProp != null)
                {
                    prefabsProp.arraySize = validSOs.Count;
                    for (int i = 0; i < validSOs.Count; i++)
                        prefabsProp.GetArrayElementAtIndex(i).objectReferenceValue = validSOs[i];
                }
                var weightsProp = serialized.FindProperty("weights");
                if (weightsProp != null)
                {
                    weightsProp.arraySize = validWeights.Count;
                    for (int i = 0; i < validWeights.Count; i++)
                        weightsProp.GetArrayElementAtIndex(i).floatValue = validWeights[i];
                }
                serialized.ApplyModifiedProperties();
                EditorUtility.SetDirty(spawner);
                var prefabType = PrefabUtility.GetPrefabType(spawner);
                if (prefabType == PrefabType.PrefabInstance || prefabType == PrefabType.DisconnectedPrefabInstance)
                    PrefabUtility.RecordPrefabInstancePropertyModifications(spawner);
            }
            return;
        }

        if (item.stubKind == "Conveyor" && item.conveyor != null)
        {
            var conveyor = go.GetComponent<PseudoPrefabConveyorStub>();
            if (conveyor == null)
                return;

            Undo.RecordObject(conveyor, "Layout Editor Conveyor");
            conveyor.conveySpeed = item.conveyor.conveySpeed;
            // 按钮控速启用时，编辑态速度与运行时第 1 档保持一致（组件启动即压
            // 第 0 档；levels 由 SpeedControlBakery 烘焙 Design/Speed Logic helper）。
            if (item.conveyor.speedControl != null && item.conveyor.speedControl.enabled &&
                item.conveyor.speedControl.levels != null &&
                item.conveyor.speedControl.levels.Length > 0)
                conveyor.conveySpeed = item.conveyor.speedControl.levels[0];
            ApplyConveyorDirectionSync(go, item.conveyor.buttonControlled);
            ApplyConveyorServe(go,
                IsServeConveyorPrefab(go, item.prefabAssetPath) || item.conveyor.serve,
                item.conveyor.buttonControlled);
            return;
        }

        if (item.stubKind == "Teleportal")
        {
            // 传送门必须有出口（exitPortal）：裸传送门宿主 PseudoPrefabTeleportal.LateSetup
            // 对 null exitPortal 调用 GetComponent 抛 NRE。无出口时降级为普通道具。
            //
            // 单向（2026-09-15）：出口专用门【也带出口】——回指入口的占位，
            // 运行时由 CustomStub.TeleportalExitOnly 把 Teleportal.m_exitPortal 清回
            // null（游戏侧 m_exitPortal==null 即只收不发）。因此这里的空出口
            // 仍然只表示「未配置」，HttpServer 侧已前置校验阻断，此处保留降级兜底。
            if (item.teleportal == null || string.IsNullOrEmpty(item.teleportal.exitPortalInstanceId))
            {
                var ts = go.GetComponent<PseudoPrefabTeleportalStub>();
                LayoutEditorLog.LogWarning("[LayoutEditor] Apply Teleportal: 传送门未配置出口（exitPortal），" +
                    "已降级为普通道具: " + go.name);
                LayoutEditorCookingUtensilGuard.DowngradeToBase(go, ts != null ? ts.pseudoPrefabSO : null);
                return;
            }
            var teleportal = go.GetComponent<PseudoPrefabTeleportalStub>();
            if (teleportal == null)
                return;

            Undo.RecordObject(teleportal, "Layout Editor Teleportal");
            teleportal.portalColor = (PseudoPrefabTeleportalStub.PortalColor)item.teleportal.portalColor;
            teleportal.doubleSided = item.teleportal.doubleSided;
            // exitPortal is resolved in a second pass by SceneLayoutApplier.
            ApplyTeleportalExitOnly(go, item.teleportal.exitOnly);
            return;
        }

        if (item.stubKind == "RatHeist")
        {
            if (item.ratHeist != null)
                ApplyRatHeist(go, item.ratHeist);
            else
                RemoveRatHeist(go);
            return;
        }

        if (item.stubKind == "CookingUtensil" && item.cookingUtensil != null)
        {
            // 防御：真实 prefab 不是锅具容器（无 IngredientContainer，如喷雾/搅拌工作站被
            // 误配成锅具）时，宿主 PseudoPrefabCookingUtensil.Setup 会 NRE。跳过锅具参数，
            // 保持基础道具（与 CookingUtensilGuard 的降级逻辑一致）。喷雾喷罐按 prefabName
            // 直接排除（编辑模式 bundle 未加载时按 SO 判定，不依赖容器检查）。
            var probeSo = go.GetComponent<PseudoPrefabCookingUtensilStub>();
            var probeBase = FindExactBaseStub(go);
            var cuSo = probeSo != null && probeSo.pseudoPrefabSO != null
                ? probeSo.pseudoPrefabSO
                : (probeBase != null ? probeBase.pseudoPrefabSO : null);
            if (cuSo != null &&
                (LayoutEditorCookingUtensilGuard.IsIngredientSpray(cuSo) ||
                 !LayoutEditorCookingUtensilGuard.RealPrefabHasIngredientContainer(cuSo)))
            {
                LayoutEditorLog.LogWarning("[LayoutEditor] 跳过锅具参数：该道具的真实 prefab 不是锅具容器" +
                    "（无 IngredientContainer）: " + go.name + "（" + cuSo.name + "）。如需多食材容器请换用锅/搅拌碗/烤盘等。");
                return;
            }

            // common03 厨具变体 wrapper（火锅大锅/烤盘/DLC 锅具）只带基础 PseudoPrefabStub
            // 与基类 PseudoPrefab（Setup 空操作）：补挂派生 stub（拷贝 SO）并换派生运行时
            // 组件，否则「锅具参数/额外食材」被静默丢弃、运行时不生效——与容器堆
            // （CleanPlateStack 分支）同模式的修复。
            var utensil = go.GetComponent<PseudoPrefabCookingUtensilStub>();
            var baseStub = FindExactBaseStub(go);
            if (utensil == null)
            {
                utensil = Undo.AddComponent<PseudoPrefabCookingUtensilStub>(go);
                if (baseStub != null && baseStub.pseudoPrefabSO != null)
                    utensil.pseudoPrefabSO = baseStub.pseudoPrefabSO;
            }

            Undo.RecordObject(utensil, "Layout Editor Cooking Utensil");
            // capacity<=0（前端漏传/旧文档）不直接覆盖：写 0 会让锅具一个食材都放不进
            // （stub Setup 会把它写进 IngredientContainer.m_capacity）。
            // 已设置食材列表但容量无效时，按原版默认表兜底（bundle 实测：
            // 汤锅=3、搅拌碗/搅拌杯/烤盘=4、烤串=3、其余=1）。
            if (item.cookingUtensil.capacity > 0)
                utensil.capacity = item.cookingUtensil.capacity;
            else if (utensil.capacity <= 0 &&
                     item.cookingUtensil.allowedIngredientGuids != null &&
                     item.cookingUtensil.allowedIngredientGuids.Length > 0)
            {
                utensil.capacity = NativeUtensilCapacity(go);
            }
            // 时间参数（<=0 = 未配置 = 保持 prefab 默认；煮糊/过混默认 2× 联动）：
            // 不进 stub（LevelEditorStub / LevelEditor 禁改），烘焙关卡集程序集的
            // CustomStub.UtensilTimingConfig（权威）+ "UtensilTiming|" tag（自愈）双通道，
            // 运行时由 CustomStub.UtensilTiming ticker 应用（编辑器 Play 与真机统一）。
            ApplyUtensilTiming(go, item.cookingUtensil);
            if (item.cookingUtensil.allowedIngredientGuids != null)
            {
                var sos = LoadIngredientSOs(item.cookingUtensil.allowedIngredientGuids);
                // 必须走 SerializedObject 写数组：直接字段赋值在 prefab 实例上收缩数组时，
                // Array.size 的 property mod 会残留旧长度（Unity 2017），尾部槽位落回默认
                // null —— 搅拌碗出现「食材变 None」且无论写回多少次都无法自愈的根因。
                // SerializedObject 显式设置 arraySize 会正确更新 size mod 并清理孤儿条目。
                var serialized = new SerializedObject(utensil);
                var prop = serialized.FindProperty("allowedIngredientSOs");
                prop.arraySize = sos.Length;
                for (int i = 0; i < sos.Length; i++)
                    prop.GetArrayElementAtIndex(i).objectReferenceValue = sos[i];
                serialized.ApplyModifiedProperties();
            }
            // 站台类型（火锅=Invalid_FloorBurner / 烤盘=Oven / 煎盘=FirePit / 烤串=Barbeque…）
            // 与锅内食材模型（models/modelSOs）。统一走 SerializedObject 写数组，
            // 避免 Unity 2017 prefab 实例直接赋数组时的 Array.size 残留。
            var stationNames = item.cookingUtensil.stationTypes;
            var modelGuids = item.cookingUtensil.modelGuids;
            var modelSoGuids = item.cookingUtensil.modelSoGuids;
            if ((stationNames != null && stationNames.Length > 0)
                || (modelGuids != null && modelGuids.Length > 0)
                || (modelSoGuids != null && modelSoGuids.Length > 0))
            {
                var serialized = new SerializedObject(utensil);
                if (stationNames != null)
                {
                    var prop = serialized.FindProperty("allowedCookingStationTypes");
                    if (prop != null)
                    {
                        prop.arraySize = stationNames.Length;
                        for (int i = 0; i < stationNames.Length; i++)
                        {
                            var parsed = LevelEditorStub.PseudoPrefabCookingUtensilStub.CookingStationType.Invalid;
                            try
                            {
                                parsed = (LevelEditorStub.PseudoPrefabCookingUtensilStub.CookingStationType)
                                    System.Enum.Parse(typeof(LevelEditorStub.PseudoPrefabCookingUtensilStub.CookingStationType),
                                        stationNames[i], true);
                            }
                            catch
                            {
                            }
                            prop.GetArrayElementAtIndex(i).enumValueIndex = (int)parsed;
                        }
                    }
                }
                if (modelGuids != null)
                {
                    var prop = serialized.FindProperty("models");
                    if (prop != null)
                    {
                        prop.arraySize = modelGuids.Length;
                        for (int i = 0; i < modelGuids.Length; i++)
                        {
                            var path = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
                            prop.GetArrayElementAtIndex(i).objectReferenceValue =
                                string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
                        }
                    }
                }
                if (modelSoGuids != null)
                {
                    var prop = serialized.FindProperty("modelSOs");
                    if (prop != null)
                    {
                        prop.arraySize = modelSoGuids.Length;
                        for (int i = 0; i < modelSoGuids.Length; i++)
                            prop.GetArrayElementAtIndex(i).objectReferenceValue = LoadPseudoPrefabSO(modelSoGuids[i]);
                    }
                }
                serialized.ApplyModifiedProperties();
            }

            // 容量最终兜底：新补挂的 stub capacity 为 0，而派生 Setup() 会把它
            // 无条件写进 IngredientContainer.m_capacity——0 = 锅具什么都放不进。
            if (utensil.capacity <= 0)
                utensil.capacity = NativeUtensilCapacity(go);

            // 基础 stub 的 SO 已被派生 stub 接管：移除基础组件，保证
            // PseudoPrefab.Awake 的 GetComponent<PseudoPrefabStub>() 命中派生 stub。
            if (baseStub != null && baseStub != utensil)
                Undo.DestroyObjectImmediate(baseStub);

            // 运行时组件：基类 PseudoPrefab（Setup 空操作）换成派生 PseudoPrefabCookingUtensil
            // （Setup 把容量/额外食材写进运行时容器）。
            var runtimeUtensil = go.GetComponent<LevelEditor.PseudoPrefabCookingUtensil>();
            var baseRuntime = FindExactBaseRuntime(go);
            if (baseRuntime != null && baseRuntime != runtimeUtensil)
                Undo.DestroyObjectImmediate(baseRuntime);
            if (runtimeUtensil == null)
                Undo.AddComponent<LevelEditor.PseudoPrefabCookingUtensil>(go);
            return;
        }

        if (item.stubKind == "Travelator" && item.travelator != null)
        {
            var travelator = go.GetComponent<PseudoPrefabTravelatorStub>();
            if (travelator == null)
                return;

            Undo.RecordObject(travelator, "Layout Editor Travelator");
            travelator.speed = item.travelator.speed;
            // 按钮控速启用时，编辑态速度与运行时第 1 档保持一致（组件启动即压
            // 第 0 档；levels 由 SpeedControlBakery 烘焙 Design/Speed Logic helper）。
            if (item.travelator.speedControl != null && item.travelator.speedControl.enabled &&
                item.travelator.speedControl.levels != null &&
                item.travelator.speedControl.levels.Length > 0)
                travelator.speed = item.travelator.speedControl.levels[0];

            // 定时反转：伪根烘焙 CustomStub.TravelatorReverser 运行时相位组件（权威）
            // + tag 载体 "TravelatorReverse|e,fwd,back,s"（程序集缺失时自愈还原）。
            // 双通道与 TimedCookingSwitch 同款；timedReverse=null = 未配置，清残留。
            {
                var revType = FindCustomStubType(go, "TravelatorReverser");
                var revComp = revType != null ? go.GetComponent(revType) : null;
                if (item.travelator.timedReverse != null)
                {
                    float fwdSec = Mathf.Max(1f, item.travelator.timedReverse.forwardSeconds);
                    float backSec = Mathf.Max(1f, item.travelator.timedReverse.backwardSeconds);
                    if (revType == null)
                    {
                        LayoutEditorLog.LogWarning("[LayoutEditor] 关卡集缺 stub 程序集，步道定时反转仅写入 tag 载体（CustomStubCopyRequested）: " + go.name);
                        var setName = LevelSetOfScenePath(go.scene.path);
                        if (!string.IsNullOrEmpty(setName) && CustomStubCopyRequested != null)
                            CustomStubCopyRequested(setName);
                    }
                    else
                    {
                        if (revComp == null)
                            revComp = Undo.AddComponent(go, revType);
                        else
                            Undo.RecordObject(revComp, "Layout Editor Travelator Reverse");
                        SetStubField(revComp, "m_enabled", item.travelator.timedReverse.enabled);
                        SetStubField(revComp, "m_forwardSeconds", fwdSec);
                        SetStubField(revComp, "m_backwardSeconds", backSec);
                        SetStubField(revComp, "m_startReversed", item.travelator.timedReverse.startReversed);
                        SetStubField(revComp, "m_turnAngle", item.travelator.timedReverse.turnAngle);
                    }
                    SetCustomStubTag(go, "TravelatorReverse|"
                        + (item.travelator.timedReverse.enabled ? "1" : "0") + ","
                        + onSecondsString(fwdSec) + ","
                        + onSecondsString(backSec) + ","
                        + (item.travelator.timedReverse.startReversed ? "1" : "0") + ","
                        + onSecondsString(item.travelator.timedReverse.turnAngle));
                }
                else
                {
                    if (revComp != null)
                        Undo.DestroyObjectImmediate(revComp);
                    ClearCustomStubTag(go, "TravelatorReverse|");
                }
            }
            return;
        }

        if (item.stubKind == "Flamethrower" && item.flamethrower != null)
        {
            var flamethrower = go.GetComponent<PseudoPrefabFlamethrowerStub>();
            if (flamethrower == null)
                return;

            Undo.RecordObject(flamethrower, "Layout Editor Flamethrower");
            flamethrower.cookingRate = item.flamethrower.cookingRate;
            return;
        }

        if (item.stubKind == "ServingStation")
        {
            RestoreHordeSuperDoorIdentity(go, item);
            // 原生 subtype 优先；绝不能先补普通上菜台再补 Horde。
            var hordeServingStub = EnsureServingStationStub(go, item.prefabAssetPath) as PseudoPrefabServingStationHordeStub;
            if (hordeServingStub != null && item.servingStation != null)
            {
                Undo.RecordObject(hordeServingStub, "Layout Editor Horde Service Window");
                if (item.servingStation.orderUIOffset != null)
                    hordeServingStub.orderUIOffset = item.servingStation.orderUIOffset.ToVector3();
                if (item.servingStation.healthUIOffset != null)
                    hordeServingStub.healthUIOffset = item.servingStation.healthUIOffset.ToVector3();
                EditorUtility.SetDirty(hordeServingStub);
            }

            // 「双 stub」修复（2026-10-06）：同 Dispenser 分支——移除基础组件对 +
            // 保证派生运行时存在（详见 PromoteDerivedStub 注释）。
            PromoteDerivedStub(go);
            LayoutEditorHordeOrderUIBake.PrepareDoor(go);
            return;
        }

        if (item.stubKind == "Lockable")
        {
            var lockableStub = go.GetComponent<PseudoPrefabLockableStub>();
            if (lockableStub == null)
            {
                lockableStub = Undo.AddComponent<PseudoPrefabLockableStub>(go);
                var baseStub = go.GetComponent<PseudoPrefabStub>();
                if (baseStub != null && baseStub.pseudoPrefabSO != null)
                    lockableStub.pseudoPrefabSO = baseStub.pseudoPrefabSO;
            }
            Undo.RecordObject(lockableStub, "Layout Editor Lockable");
            if (item.lockable != null)
                lockableStub.unlockCost = Math.Max(0, item.lockable.unlockCost);
            EditorUtility.SetDirty(lockableStub);
            PromoteDerivedStub(go);
            return;
        }

        if ((item.stubKind == "PlateReturn" || item.stubKind == "GlassReturn") && item.plateReturn != null)
        {
            var returnStation = go.GetComponent<PseudoPrefabPlateReturnStub>();
            if (returnStation == null)
            {
                // 回收台 DLC 变体（workstation_mug_return / dlc13 plate_return 等）的
                // common03 wrapper 只有基础 PseudoPrefabStub——缺组件时补挂，否则
                // 上菜台绑定二阶段找不到 stub，绑定被静默丢弃。
                returnStation = Undo.AddComponent<PseudoPrefabPlateReturnStub>(go);
                var baseStub = go.GetComponent<PseudoPrefabStub>();
                if (baseStub != null && baseStub.pseudoPrefabSO != null)
                    returnStation.pseudoPrefabSO = baseStub.pseudoPrefabSO;
            }
            EnsurePlateReturnStackSOs(returnStation, go, item.stubKind == "GlassReturn");

            // 「双 stub」修复（2026-10-06）：同上，移除基础组件对 + 保证派生运行时存在。
            // 存量场景里派生 stub 可能早已存在但 SO 为空、且基础对仍在，
            // PromoteDerivedStub 会先继承 SO 再提升；只补 stub 不补运行时会继续
            // 跑基类空 Setup（茶杯回收台会返回原版盘子堆且上菜后不回流）。
            PromoteDerivedStub(go);
            if (go.GetComponent<PseudoPrefabPlateReturn>() == null)
                WarnApply("[LayoutEditor] 回收台仍缺少 PseudoPrefabPlateReturn 运行时: "
                    + go.name + "（检查派生 stub 的 pseudoPrefabSO 与基础组件对）");

            Undo.RecordObject(returnStation, "Layout Editor Plate Return");
            returnStation.returnClean = item.plateReturn.returnClean;
            return;
        }

        if (item.stubKind == "CleanPlateStack")
        {
            // 容器堆变体（餐盘堆/茶杯堆/玻璃杯堆 wrapper）只带基础 PseudoPrefabStub +
            // 基类 PseudoPrefab：补齐核心堆同款的「派生 stub + 派生运行时组件」组合。
            // 堆类游戏 prefab 本身无网格（dump 实测无 .obj），可见的盘/杯完全由
            // PseudoPrefabCleanPlateStack.Setup() 逐个实例化——基类组件的 Setup() 是
            // 空操作，缺派生运行时组件 = 写回后场景里空无一物（餐盘/马克杯不显示的根因）。
            // dto 缺失（autofill 放置未配参数）也进入：数量默认 5、容器 SO 按堆类型推断。
            var plateStack = go.GetComponent<PseudoPrefabCleanPlateStackStub>();
            var baseStub = FindExactBaseStub(go);
            if (plateStack == null)
            {
                plateStack = Undo.AddComponent<PseudoPrefabCleanPlateStackStub>(go);
                if (baseStub != null && baseStub.pseudoPrefabSO != null)
                    plateStack.pseudoPrefabSO = baseStub.pseudoPrefabSO;
                CopyPlateStackStubFromPrefabParent(go, plateStack);
            }

            Undo.RecordObject(plateStack, "Layout Editor Clean Plate Stack");
            var count = item.cleanPlateStack != null ? item.cleanPlateStack.plateCount : 0;
            plateStack.plateCount = count > 0 ? count : 5;
            if (item.cleanPlateStack != null && !string.IsNullOrEmpty(item.cleanPlateStack.platePrefabGuid))
            {
                plateStack.platePseudoPrefabSO = LoadPseudoPrefabSO(item.cleanPlateStack.platePrefabGuid);
            }
            if (plateStack.pseudoPrefabSO == null || plateStack.platePseudoPrefabSO == null)
                CopyPlateStackStubFromPrefabParent(go, plateStack);
            if (plateStack.platePseudoPrefabSO == null)
            {
                // 未指定容器 SO 时按堆类型推断（堆 → 对应容器本体 SO）
                var so = DefaultPlateSOForStack(go);
                if (so != null)
                    plateStack.platePseudoPrefabSO = so;
            }

            // 完整 prefab（茶杯堆/脏茶杯堆：根上自带游戏组件 CleanPlateStack 或
            // DirtyPlateStack）不能用 PseudoPrefabCleanPlateStack：基类 ResetChild
            // 会 LoadAsset(null) → NRE。改用 CustomStub.CleanPlateStackSeeder，直接以
            // prefab 的 m_platePrefab 做编辑预览/服务端补盘。
            // 不能用「没有基础 PseudoPrefabStub」当判据：干净盘/杯/马克杯/餐盘包装堆在
            // 双 stub 修复后同样没有基础 stub，误走 seeder 会拆掉派生运行时，根上又没有
            // Stack，编辑预览、Play 和真机都变成空堆。
            if (IsFullPlateStackPrefab(go))
            {
                EnsureFullCleanPlateStackSeeder(go, plateStack);
                // 完整 prefab 不需要 PseudoPrefabCleanPlateStackStub：它没有 wrapper 子对象，
                // 留着只会让旧运行时 PseudoPrefabCleanPlateStack 在 Setup/同步初始化时踩
                // childGameObject == null 或 LoadAsset(null)。容器本体由 seeder 负责，
                // 因此把刚补的 stub 再摘掉，避免场景里累积这个“空 stub”。
                if (plateStack != null)
                    Undo.DestroyObjectImmediate(plateStack);
                return;
            }

            // 包装堆若曾被误挂 seeder，写回时拆掉，数量仍以派生 stub 为准。
            RemoveCleanPlateStackSeeder(go);

            // 防御：盘子 SO 缺失或真实 prefab 无 EditorGridSnap 时，宿主
            // PseudoPrefabCleanPlateStack.Setup 逐盘实例化会 NRE（如脏堆的 mesh 占位）。
            // 降级为普通道具（脏堆本身是自包含 DirtyPlateStack，无需走此流程）。
            if (plateStack.platePseudoPrefabSO == null ||
                !LayoutEditorCookingUtensilGuard.PlatePrefabHasGridSnap(plateStack.platePseudoPrefabSO))
            {
                LayoutEditorLog.LogWarning("[LayoutEditor] Apply CleanPlateStack: 容器 SO 缺失或盘子" +
                    " prefab 无 EditorGridSnap，已降级为普通道具: " + go.name);
                LayoutEditorCookingUtensilGuard.DowngradeToBase(go, plateStack.pseudoPrefabSO);
                return;
            }

            // 基础 stub 的 SO 已被派生 stub 接管：移除基础组件（含旧写法残留的双 stub），
            // 保证 PseudoPrefab.Awake 的 GetComponent<PseudoPrefabStub>() 命中派生 stub，
            // 派生 Setup() 里的强转不再失败。
            if (baseStub != null && baseStub != plateStack)
                Undo.DestroyObjectImmediate(baseStub);

            // 运行时组件：基类 PseudoPrefab（Setup 空操作）换成派生 PseudoPrefabCleanPlateStack。
            var runtimeStack = go.GetComponent<LevelEditor.PseudoPrefabCleanPlateStack>();
            var baseRuntime = FindExactBaseRuntime(go);
            if (baseRuntime != null && baseRuntime != runtimeStack)
                Undo.DestroyObjectImmediate(baseRuntime);
            if (runtimeStack == null)
                Undo.AddComponent<LevelEditor.PseudoPrefabCleanPlateStack>(go);
            return;
        }

        if (item.stubKind == "Player" && item.player != null)
        {
            var playerStub = go.GetComponent<PseudoPrefabPlayerStub>();
            if (playerStub == null)
                return;

            Undo.RecordObject(playerStub, "Layout Editor Player");
            playerStub.playerID = (PseudoPrefabPlayerStub.Player)item.player.playerID;
            return;
        }

        if (item.stubKind == "Burner" && item.burner != null)
        {
            var burner = go.GetComponent<PseudoPrefabBurnerStub>();
            if (burner == null)
                return;

            Undo.RecordObject(burner, "Layout Editor Burner");
            burner.fireMode = (PseudoPrefabBurnerStub.FireMode)item.burner.fireMode;
            burner.airTime = item.burner.airTime;
            burner.randomTargetOrder = item.burner.randomTargetOrder;
            burner.hideVisual = item.burner.hideVisual;

            // 波次落点：flatten 进 targetPositions（顺序发射权威顺序）；
            // 时序（何时烧哪一波）由 BurnerScheduleBakery 的 TriggerTimer 承载。
            // 有 waves 时强制顺序发射——波次语义不允许随机打乱。
            // 顺序模式（sequentialFire）：波内按阅读顺序（从上到下、从左到右）
            // 排序后 flatten——与 BurnerScheduleBakery.SortWavePositions 共用排序，
            // 保证「第 i 发 timer → targetPositions[i]」一一对应。
            var waves = item.burner.waves;
            if (waves != null)
            {
                var flat = new List<UnityEngine.Vector3>();
                for (int w = 0; w < waves.Length; w++)
                {
                    var wave = waves[w];
                    if (wave == null || wave.positions == null) continue;
                    var ordered = item.burner.sequentialFire
                        ? BurnerScheduleBakery.SortWavePositions(wave.positions)
                        : wave.positions;
                    for (int p = 0; p < ordered.Length; p++)
                    {
                        var pos = ordered[p];
                        if (pos == null) continue;
                        flat.Add(new UnityEngine.Vector3(pos.x, 0f, pos.z));
                    }
                }
                burner.targetPositions = flat.ToArray();
                burner.randomTargetOrder = false;
            }
        }

        if ((item.stubKind == "Switch" || item.stubKind == "CannonSwitch") && item.switchStub != null)
        {
            var sw = go.GetComponent<PseudoPrefabSwitchStub>();
            if (sw == null)
                return;

            Undo.RecordObject(sw, "Layout Editor Switch");
            // 布局复用原场景实例；仅改文档 prefabGuid 并不会换掉实际加载的子物体。
            // 三种按钮共用 SwitchStub，切换 SO 可保留实例、动画和其他组件的引用。
            var requestedButton = System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath);
            var currentButton = sw.pseudoPrefabSO != null ? sw.pseudoPrefabSO.prefabName : null;
            if (currentButton != requestedButton && ButtonPrefabPath(currentButton) != null && ButtonPrefabPath(requestedButton) != null)
            {
                var wrapper = AssetDatabase.LoadAssetAtPath<GameObject>(ButtonPrefabPath(requestedButton));
                var source = wrapper != null ? wrapper.GetComponent<PseudoPrefabSwitchStub>() : null;
                if (source != null && source.pseudoPrefabSO != null) sw.pseudoPrefabSO = source.pseudoPrefabSO;
            }
            sw.startEnabled = item.switchStub.startEnabled;
            var activeSo = ResolveSwitchMaterialSO(go, item.switchStub.activeMaterialGuid,
                "activeMaterial", LayoutEditorSwitchMaterialRepair.DefaultActiveSoPath);
            if (activeSo != null)
                sw.activeMaterial = activeSo;
            var inactiveSo = ResolveSwitchMaterialSO(go, item.switchStub.inactiveMaterialGuid,
                "inactiveMaterial", LayoutEditorSwitchMaterialRepair.DefaultInactiveSoPath);
            if (inactiveSo != null)
                sw.inactiveMaterial = inactiveSo;

            // 初始关闭外观（SwitchStartVisual）：编辑器写回烘焙组件（编辑器 Play
            // 直用）；真机由 EntryPoint 按 PseudoPrefabSwitchStub.startEnabled 扫描
            // 自愈（stub 组件随场景分发，无需 tag 载体）。开局即显示关闭色，
            // 不等同步期 ClientSwitchCosmeticDecisions 轮询（宿主 Setup 先设了绿）。
            bool needsVisual = !item.switchStub.startEnabled || IsMachineButton(sw);
            var ssvType = FindCustomStubType(go, "SwitchStartVisual");
            if (ssvType != null)
            {
                var ssv = go.GetComponent(ssvType);
                if (needsVisual)
                {
                    if (ssv == null)
                    {
                        Undo.AddComponent(go, ssvType);
                        LayoutEditorLog.Log("switch start visual: " + go.name +
                            " 已烘焙 SwitchStartVisual（开局关闭色 / 机器输出指示）");
                    }
                }
                else if (ssv != null)
                {
                    Undo.DestroyObjectImmediate(ssv);
                }
            }
            else if (needsVisual)
            {
                LayoutEditorLog.LogWarning("switch start visual: 找不到 CustomStub.SwitchStartVisual" +
                    "（WebCustomStubRuntime 未编译？）——" + go.name + " 的开关外观可能不生效");
            }
            return;
        }

        if (item.stubKind == "PressureSwitch" && item.pressureSwitch != null)
        {
            var ps = go.GetComponent<PseudoPrefabPressureSwitchStub>();
            if (ps == null)
                return;

            Undo.RecordObject(ps, "Layout Editor Pressure Switch");
            var occSo = ResolveSwitchMaterialSO(go, item.pressureSwitch.occupiedMaterialGuid,
                "occupiedMaterialSO", LayoutEditorSwitchMaterialRepair.DefaultActiveSoPath);
            if (occSo != null)
                ps.occupiedMaterialSO = occSo;
            var unoccSo = ResolveSwitchMaterialSO(go, item.pressureSwitch.unoccupiedMaterialGuid,
                "unoccupiedMaterialSO", LayoutEditorSwitchMaterialRepair.DefaultInactiveSoPath);
            if (unoccSo != null)
                ps.unoccupiedMaterialSO = unoccSo;
            return;
        }

        if (item.stubKind == "Terminal")
        {
            // 终端未配置 pilotableObject：宿主 PseudoPrefabTerminal.Setup 抛
            // UnassignedReferenceException。降级为普通道具。
            // 摇杆组绑定的终端除外（绑定由 PilotGroupBakery 烘焙期直写）。
            if (item.terminal == null)
            {
                if (PilotGroupBakery.IsTerminalPilotBound(item.instanceId))
                    return;
                var ts = go.GetComponent<PseudoPrefabTerminalStub>();
                LayoutEditorLog.LogWarning("[LayoutEditor] Apply Terminal: 终端未配置可操控对象，" +
                    "已降级为普通道具: " + go.name);
                LayoutEditorCookingUtensilGuard.DowngradeToBase(go, ts != null ? ts.pseudoPrefabSO : null);
                return;
            }
            var terminal = go.GetComponent<PseudoPrefabTerminalStub>();
            if (terminal == null)
                return;

            // 绑定解析全部交给第二趟 ApplyTerminalPilotable（createdObjects 优先兜底，
            // 陈旧 "u:" id 不再被误降级为普通道具）。这里仅保留"确实未配置"的空 id
            // 降级（第二趟对空 id 不动）。
            var rid0 = item.terminal.pilotableObjectInstanceId ?? "";
            if (string.IsNullOrEmpty(rid0))
            {
                // 摇杆组绑定（组 → 终端，权威在 AnimGroupDto.terminalInstanceId）
                // 由 PilotGroupBakery 在烘焙期直写 stub 字段（晚于本首轮），
                // 不视为未配置、不降级。
                if (PilotGroupBakery.IsTerminalPilotBound(item.instanceId))
                    return;
                if (terminal.pilotableObject == null)
                {
                    LayoutEditorLog.LogWarning("[LayoutEditor] Apply Terminal: 终端未配置可操控对象，" +
                        "已降级为普通道具: " + go.name);
                    LayoutEditorCookingUtensilGuard.DowngradeToBase(go, terminal.pseudoPrefabSO);
                }
                return;
            }
            return;
        }

        if (item.stubKind == "MarkerLight")
        {
            // 摇杆灯：绑定解析在第二趟（ApplyMarkerJoystickLink，joystick 可能是
            // 本轮 new: 物品）。此处只处理「解绑」——清掉残留 link 组件。
            var mrid = item.markerLight != null ? (item.markerLight.joystickInstanceId ?? "") : "";
            if (string.IsNullOrEmpty(mrid))
                RemoveMarkerJoystickLink(go);
            return;
        }

        if (item.stubKind == "HeatedOven")
        {
            // 石炉台未配置热源：宿主 PseudoPrefabHeatedOven.LateSetup 对 null
            // heatedStation 取 childGameObject 会 NRE。降级为普通道具（同 Terminal）。
            var ho = go.GetComponent<PseudoPrefabHeatedOvenStub>();
            if (item.heatedOven == null)
            {
                LayoutEditorLog.LogWarning("[LayoutEditor] Apply HeatedOven: 石炉台未配置热源，" +
                    "已降级为普通道具: " + go.name);
                LayoutEditorCookingUtensilGuard.DowngradeToBase(go, ho != null ? ho.pseudoPrefabSO : null);
                return;
            }
            if (ho == null)
                return;

            // 绑定解析全部交给第二趟 ApplyHeatedOvenHeatSource（createdObjects 优先
            // 兜底，陈旧 "u:" id 不再被误降级为普通道具）。这里仅保留"确实未配置"的
            // 空 id 降级（第二趟对空 id 不动）。
            var hrid0 = item.heatedOven.heatedStationInstanceId ?? "";
            if (string.IsNullOrEmpty(hrid0))
            {
                if (ho.heatedStation == null)
                {
                    LayoutEditorLog.LogWarning("[LayoutEditor] Apply HeatedOven: 石炉台未配置热源，" +
                        "已降级为普通道具: " + go.name);
                    LayoutEditorCookingUtensilGuard.DowngradeToBase(go, ho.pseudoPrefabSO);
                }
                return;
            }
            return;
        }

        if (item.stubKind == "Cannon" && item.cannon != null)
        {
            // 大炮：Cannon/PilotRotation 在 bundle child 上；freeRotation=true 写 ±180°
            //（360° 自由旋转），false 恢复 prefab 默认 ±45°（固定小角度）。
            var cannonComp = go.GetComponentInChildren<Cannon>();
            var pilotRot = cannonComp != null ? cannonComp.GetComponent<PilotRotation>() : null;
            if (pilotRot == null)
                return;
            Undo.RecordObject(pilotRot, "Layout Editor Cannon");
            if (item.cannon.freeRotation)
            {
                pilotRot.m_minLimitDegrees = -180f;
                pilotRot.m_maxLimitDegrees = 180f;
            }
            else
            {
                pilotRot.m_minLimitDegrees = -45f;
                pilotRot.m_maxLimitDegrees = 45f;
            }
            return;
        }

        if (item.stubKind == "MeshWithMaterial" && item.meshWithMaterial != null)
        {
            var mm = go.GetComponent<PseudoPrefabMeshWithMaterialStub>();
            if (mm == null)
                return;

            Undo.RecordObject(mm, "Layout Editor MeshWithMaterial");
            if (!string.IsNullOrEmpty(item.meshWithMaterial.pseudoPrefabGuid))
                mm.pseudoPrefabSO = LoadPseudoPrefabSO(item.meshWithMaterial.pseudoPrefabGuid);
            if (!string.IsNullOrEmpty(item.meshWithMaterial.materialGuid))
                mm.materialSO = LoadPseudoPrefabSO(item.meshWithMaterial.materialGuid);
            return;
        }

    }

    /// <summary>大炮等伪 prefab 的 PilotMovement 在 bundle child 上，而宿主
    /// PseudoPrefabTerminal.Setup 用同对象 GetComponent&lt;PilotMovement&gt;()：
    /// pilotable 伪根拿不到组件时重定向到携带 PilotMovement 的 child。</summary>
    private static void RedirectPilotableToChild(PseudoPrefabTerminalStub terminal)
    {
        if (terminal.pilotableObject == null
            || terminal.pilotableObject.GetComponent<PilotMovement>() != null)
            return;
        var pp = terminal.pilotableObject.GetComponent<PseudoPrefab>();
        if (pp != null && pp.childGameObject != null
            && pp.childGameObject.GetComponent<PilotMovement>() != null)
            terminal.pilotableObject = pp.childGameObject;
    }

    /// <summary>Second pass: 摇杆灯 → 摇杆绑定。目标 = 摇杆（Terminal）伪根；
    /// 解析失败或空 id = 解绑（移除 link 组件）。组件为 WebCustomStubRuntime
    /// JoystickMarkerLink（反射挂载，类型缺失仅告警——灯退化为纯装饰）。</summary>
    public static void ApplyMarkerJoystickLink(GameObject go, string joystickInstanceId,
        System.Collections.Generic.Dictionary<string, GameObject> createdObjects)
    {
        if (go == null)
            return;
        var linkType = FindCustomStubType(go, "JoystickMarkerLink");
        if (linkType == null)
        {
            LayoutEditorLog.LogWarning("[LayoutEditor] Apply MarkerLight: 找不到 CustomStub.JoystickMarkerLink" +
                "（WebCustomStubRuntime 未编译？）——摇杆灯绑定跳过: " + go.name);
            return;
        }
        var target = string.IsNullOrEmpty(joystickInstanceId)
            ? null
            : ResolveRefObject(joystickInstanceId, createdObjects);
        var link = go.GetComponent(linkType);
        if (target == null)
        {
            if (link != null)
            {
                Undo.RecordObject(link, "Layout Editor Marker Light");
                Undo.DestroyObjectImmediate(link);
            }
            return;
        }
        var f = linkType.GetField("joystickWrapper");
        if (f == null)
        {
            WarnApply("[LayoutEditor] Apply MarkerLight: JoystickMarkerLink 缺少 joystickWrapper 字段: " + go.name);
            return;
        }
        if (link == null)
            link = Undo.AddComponent(go, linkType);
        else
            Undo.RecordObject(link, "Layout Editor Marker Light");
        f.SetValue(link, target);
        EditorUtility.SetDirty(link);
    }

    /// <summary>移除摇杆灯上的绑定组件（解绑 / 类型不可用时的清理）。</summary>
    private static void RemoveMarkerJoystickLink(GameObject go)
    {
        if (go == null) return;
        try
        {
            var linkType = FindCustomStubType(go, "JoystickMarkerLink");
            if (linkType == null) return;
            var link = go.GetComponent(linkType);
            if (link != null)
                Undo.DestroyObjectImmediate(link);
        }
        catch (Exception e)
        {
            LayoutEditorLog.LogWarning("marker light: 移除 JoystickMarkerLink 失败 " + go.name + ": " + e.Message);
        }
    }

    /// <summary>Second pass: resolve a Terminal's pilotable object. The id is either
    /// "u:&lt;instanceID&gt;" (existing scene object) or a document instanceId
    /// ("new:...") mapped through createdObjects (created this write pass).
    /// Unresolvable targets downgrade the terminal to a plain prop (host Setup
    /// would otherwise throw).</summary>
    public static void ApplyTerminalPilotable(GameObject go, string pilotableInstanceId, System.Collections.Generic.Dictionary<string, GameObject> createdObjects)
    {
        if (go == null || string.IsNullOrEmpty(pilotableInstanceId))
            return;

        var terminal = go.GetComponent<PseudoPrefabTerminalStub>();
        if (terminal == null)
            return;

        var target = ResolveRefObject(pilotableInstanceId, createdObjects);

        Undo.RecordObject(terminal, "Layout Editor Terminal");
        terminal.pilotableObject = target;
        RedirectPilotableToChild(terminal);
        if (terminal.pilotableObject == null)
        {
            WarnApply("[LayoutEditor] Apply Terminal: 终端可操控对象无法解析，" +
                "已降级为普通道具: " + go.name);
            LayoutEditorCookingUtensilGuard.DowngradeToBase(go, terminal.pseudoPrefabSO);
        }
    }

    /// <summary>Second pass: resolve a HeatedOven's heat source. Same id scheme as
    /// ApplyTerminalPilotable ("u:&lt;instanceID&gt;" or document instanceId via
    /// createdObjects). Unresolvable targets downgrade to a plain prop (host
    /// LateSetup would otherwise NRE on null heatedStation).</summary>
    public static void ApplyHeatedOvenHeatSource(GameObject go, string heatedStationInstanceId, System.Collections.Generic.Dictionary<string, GameObject> createdObjects)
    {
        if (go == null || string.IsNullOrEmpty(heatedStationInstanceId))
            return;

        var ho = go.GetComponent<PseudoPrefabHeatedOvenStub>();
        if (ho == null)
            return;

        var target = ResolveRefObject(heatedStationInstanceId, createdObjects);

        Undo.RecordObject(ho, "Layout Editor HeatedOven");
        ho.heatedStation = target;
        if (ho.heatedStation == null)
        {
            WarnApply("[LayoutEditor] Apply HeatedOven: 热源无法解析，" +
                "已降级为普通道具: " + go.name);
            LayoutEditorCookingUtensilGuard.DowngradeToBase(go, ho.pseudoPrefabSO);
        }
    }

    /// <summary>
    /// Second pass: resolve Teleportal.exitPortal. exitPortalInstanceId is either
    /// "u:<instanceID>" (existing scene object) or a document instanceId (e.g. "new:...")
    /// mapped through createdObjects. Empty string clears the pairing.
    /// </summary>
    public static void ApplyTeleportalExit(GameObject go, string exitPortalInstanceId, System.Collections.Generic.Dictionary<string, GameObject> createdObjects)
    {
        if (go == null || exitPortalInstanceId == null)
            return;

        var teleportal = go.GetComponent<PseudoPrefabTeleportalStub>();
        if (teleportal == null)
            return;

        var target = ResolveRefObject(exitPortalInstanceId, createdObjects);

        var exitStub = target != null ? target.GetComponent<PseudoPrefabTeleportalStub>() : null;
        if (!string.IsNullOrEmpty(exitPortalInstanceId) && target == null)
            WarnApply("[LayoutEditor] 传送门出口绑定丢弃：目标不在场景中 " + exitPortalInstanceId
                + "（传送门 " + go.name + "）");
        else if (target != null && exitStub == null)
            WarnApply("[LayoutEditor] 传送门出口绑定丢弃：目标不是传送门 " + target.name);

        Undo.RecordObject(teleportal, "Layout Editor Teleportal Exit");
        teleportal.exitPortal = exitStub;
    }

    /// <summary>传送门单向的出口侧标记（tag 载体前缀，与 CustomStub.TeleportalExitOnly
    /// 及 EntryPoint 自愈同约定）。</summary>
    public const string TeleportalExitOnlyTagPrefix = "TeleportalExitOnly|";

    /// <summary>写「仅作为出口」：伪根烘焙 CustomStub.TeleportalExitOnly 组件（权威）
    /// + tag 载体 "TeleportalExitOnly|&lt;1|0&gt;"（程序集缺失时由运行时自愈还原）。
    ///
    /// 语义提醒：出口门的 stub.exitPortal 仍保留回指入口的【占位】——宿主
    /// PseudoPrefabTeleportal.LateSetup 与真机 mod 的同源逻辑都对 null exitPortal
    /// 无判空直接 GetComponent（NRE）；真正的方向由运行时把 Teleportal.m_exitPortal
    /// 清回 null 来实现（游戏侧 m_exitPortal==null = 只收不发）。
    /// 双通道与 TravelatorReverser 同款；exitOnly=false 时清组件与 tag 残留。</summary>
    public static void ApplyTeleportalExitOnly(GameObject go, bool exitOnly)
    {
        if (go == null)
            return;

        var exitOnlyType = FindCustomStubType(go, "TeleportalExitOnly");
        var comp = exitOnlyType != null ? go.GetComponent(exitOnlyType) : null;
        if (exitOnly)
        {
            if (exitOnlyType == null)
            {
                LayoutEditorLog.LogWarning("[LayoutEditor] 关卡集缺 stub 程序集，传送门单向仅写入 tag 载体"
                    + "（CustomStubCopyRequested）: " + go.name);
                var setName = LevelSetOfScenePath(go.scene.path);
                if (!string.IsNullOrEmpty(setName) && CustomStubCopyRequested != null)
                    CustomStubCopyRequested(setName);
            }
            else
            {
                if (comp == null)
                    comp = Undo.AddComponent(go, exitOnlyType);
                else
                    Undo.RecordObject(comp, "Layout Editor Teleportal ExitOnly");
                SetStubField(comp, "m_enabled", true);
            }
            SetCustomStubTag(go, TeleportalExitOnlyTagPrefix + "1");
        }
        else
        {
            if (comp != null)
                Undo.DestroyObjectImmediate(comp);
            ClearCustomStubTag(go, TeleportalExitOnlyTagPrefix);
        }
    }

    /// <summary>
    /// Second pass: resolve a ServingStation's bound return stations (one-to-many).
    /// Each id is either "u:<instanceID>" (existing scene object) or a document
    /// instanceId (e.g. "new:...") mapped through createdObjects. Resolved stubs
    /// (PlateReturn / GlassReturn share PseudoPrefabPlateReturnStub) are written to
    /// serving.plateReturns; the first also mirrors to the legacy single field.
    /// </summary>
    public static void ApplyServingStationPlateReturns(GameObject go, string[] plateReturnInstanceIds, System.Collections.Generic.Dictionary<string, GameObject> createdObjects)
    {
        if (go == null)
            return;

        var serving = EnsureServingStationStub(go, null);
        PromoteDerivedStub(go);

        var resolved = new System.Collections.Generic.List<PseudoPrefabPlateReturnStub>();
        if (plateReturnInstanceIds != null)
        {
            foreach (var rid in plateReturnInstanceIds)
            {
                if (string.IsNullOrEmpty(rid))
                    continue;

                var target = ResolveRefObject(rid, createdObjects);

                if (target == null)
                {
                    WarnApply("[LayoutEditor] 上菜台绑定丢弃：目标不在场景中 " + rid);
                    continue;
                }
                var stub = target.GetComponent<PseudoPrefabPlateReturnStub>();
                if (stub != null)
                {
                    EnsurePlateReturnStackSOs(stub, target);
                    // 存量半损场景：派生 stub 在、派生运行时缺失。已有 stub 也必须
                    // 提升，否则绑定后的 LateSetup 仍拿到无操作的基类运行时。
                    PromoteDerivedStub(target);
                }
                if (stub == null)
                {
                    // 回收台变体 wrapper 无专属 stub（首次写回未走过 ApplyStub 分支）：
                    // 有基础 PseudoPrefabStub 即补挂，绑定不再因缺组件被丢弃。
                    var targetBase = target.GetComponent<PseudoPrefabStub>();
                    if (targetBase == null)
                    {
                        WarnApply("[LayoutEditor] 上菜台绑定丢弃：目标不是伪预制件 " + target.name);
                        continue;
                    }
                    stub = Undo.AddComponent<PseudoPrefabPlateReturnStub>(target);
                    if (targetBase.pseudoPrefabSO != null)
                        stub.pseudoPrefabSO = targetBase.pseudoPrefabSO;
                    EnsurePlateReturnStackSOs(stub, target);
                    // 「双 stub」修复（2026-10-06）：补挂派生 stub 后清理基础组件对。
                    PromoteDerivedStub(target);
                }
                // 绑定只接受真正挂了 PseudoPrefabPlateReturn 的回收台：否则
                // PseudoPrefabServingStation.LateSetup 会拿到错误/空 child 并抛 NRE，
                // 整个 PseudoPrefabManager.Init 链中断。
                if (target.GetComponent<PseudoPrefabPlateReturn>() == null)
                {
                    WarnApply("[LayoutEditor] 上菜台绑定丢弃：回收台缺少 PseudoPrefabPlateReturn 运行时 "
                        + target.name + "（请先修复双 stub）");
                    continue;
                }
                if (!resolved.Contains(stub))
                    resolved.Add(stub);
            }
        }

        Undo.RecordObject(serving, "Layout Editor ServingStation Returns");
        // 数组必须走 SerializedObject 写：直接字段赋值在 prefab 实例上收缩时
        // Array.size mod 残留旧长度，尾部槽位落回 null（同锅具食材 None 问题）。
        var serialized = new SerializedObject(serving);
        var prop = serialized.FindProperty("plateReturns");
        prop.arraySize = resolved.Count;
        for (int i = 0; i < resolved.Count; i++)
            prop.GetArrayElementAtIndex(i).objectReferenceValue = resolved[i];
        serialized.ApplyModifiedProperties();
        // Mirror the first binding to the legacy single field for older runtime paths.
        serving.plateReturn = resolved.Count > 0 ? resolved[0] : null;
    }

    /// <summary>
    /// Second pass: apply document-level switch links (断头台/饮料机/酱料机按钮触发).
    /// Both ends resolve like Teleportal ids: "u:<instanceID>" for existing scene
    /// objects, otherwise a document instanceId mapped through createdObjects.
    /// If the switch object lacks PseudoPrefabSwitchStub (e.g. bundle-backed button
    /// prefabs), the component is added so the link has somewhere to live.
    ///
    /// 数组字段必须走 SerializedObject 写：直接字段赋值在 prefab 实例上收缩时
    /// Array.size mod 残留旧长度，尾部槽位落回 null/旧值（同锅具食材 None、
    /// 上菜台回收台问题）——开关加多个断头台时第二个目标丢失的根因之一。
    ///
    /// 配了按钮事件组（buttonEvents）的开关抑制直发广播（objectToTrigger 置空，
    /// 按压只走事件组 helper），避免同一目标一次按压收到两次消息（饮料机跳档）；
    /// 事件路径由 ButtonEventBakery 的按压 helper 完成触发。仅 Setup 路径（包装带
    /// PseudoPrefabSwitch）抑制：非 Setup 按钮的直发由宿主/模组生成的 TriggerOnObject
    /// 承担。按钮 0.35s 自动复位由 customStub SwitchReenable（tag 载体 + 组件）承担。
    /// </summary>
    public static void ApplySwitchLinks(LayoutSwitchLinkDto[] links,
        System.Collections.Generic.Dictionary<string, GameObject> createdObjects,
        LayoutButtonEventDataDto buttonEvents)
    {
        // links != null 即文档对联动权威（items/decor/全量保存都携带；floors 作用域
        // 不携带 = null，不动场景）。空数组也要走清理：文档说“没有任何联动”时，
        // 场景里残留的直连痕迹必须清掉，否则下次导出会“复活”已删除/已迁移的联动
        //（传送带 Animate → 开关动画组迁移的幂等性依赖这里）。
        if (links == null)
            return;

        // Group targets per switch so multi-target buttons end up with one array write.
        var perSwitch = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<GameObject>>(StringComparer.Ordinal);
        var triggerBySwitch = new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal);
        var order = new System.Collections.Generic.List<string>();

        foreach (var link in links)
        {
            if (link == null || string.IsNullOrEmpty(link.switchId) || string.IsNullOrEmpty(link.targetId))
                continue;

            if (link.trigger == "Animate")
            {
                WarnApply("[LayoutEditor] 传送带 Animate 直连已废弃（宿主 SendTrigger 只投递 " +
                    "ITriggerReceiver，ConveyorDirectionSync 收不到）：请在触发编排中改用「开关动画组」" +
                    "（每按一次翻转 180°）。重新加载场景可自动迁移。");
            }

            var target = ResolveRefObject(link.targetId, createdObjects);
            if (target == null)
            {
                WarnApply("[LayoutEditor] 开关联动丢弃：目标不在场景中 " +
                    link.targetId + "（开关 " + link.switchId + "）");
                continue;
            }

            System.Collections.Generic.List<GameObject> targets;
            if (!perSwitch.TryGetValue(link.switchId, out targets))
            {
                targets = new System.Collections.Generic.List<GameObject>();
                perSwitch[link.switchId] = targets;
                order.Add(link.switchId);
            }
            if (!targets.Contains(target))
                targets.Add(target);
            if (!string.IsNullOrEmpty(link.trigger))
                triggerBySwitch[link.switchId] = link.trigger;
        }

        // 配了事件组（组非空，与 ButtonEventBakery.BakeLink 的跳过条件一致）的触发源。
        // 全量写回以文档为准；作用域写回不带 buttonEvents，回退按场景里上次的
        // 烘焙痕迹判定（BEP_ 前缀是事件组按压触发名；动画组联动用 BLP_，不会误判）。
        var eventSources = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        bool docCarriesEvents = buttonEvents != null && buttonEvents.links != null;
        if (docCarriesEvents)
        {
            foreach (var l in buttonEvents.links)
            {
                if (l == null || string.IsNullOrEmpty(l.sourceId))
                    continue;
                if (l.groups == null || l.groups.Length == 0)
                    continue;
                eventSources.Add(l.sourceId);
            }
        }

        foreach (var switchId in order)
        {
            var switchGo = ResolveRefObject(switchId, createdObjects);
            if (switchGo == null)
            {
                WarnApply("[LayoutEditor] 开关联动丢弃：开关不在场景中 " + switchId);
                continue;
            }

            var sw = switchGo.GetComponent<PseudoPrefabSwitchStub>();
            // ToggleSwitch（拉杆开关）用 PseudoPrefabToggleSwitchStub（同款
            // triggerOnObject/objectToTrigger 数据通道），不能误挂 SwitchStub。
            var toggleSw = sw == null ? switchGo.GetComponent<PseudoPrefabToggleSwitchStub>() : null;
            if (sw == null && toggleSw == null)
                sw = switchGo.AddComponent<PseudoPrefabSwitchStub>();
            // 实际承载联动的 stub 组件（Switch 或 ToggleSwitch 之一）。
            Component linkStub = sw != null ? (Component)sw : toggleSw;

            string trigger;
            string resolvedTrigger = triggerBySwitch.TryGetValue(switchId, out trigger) && !string.IsNullOrEmpty(trigger)
                ? trigger
                : "Switch";

            bool hasEvents = eventSources.Contains(switchId);
            if (!docCarriesEvents && sw != null)
            {
                var wiredPress = sw.triggerOnAnimator ?? "";
                hasEvents = wiredPress.StartsWith("BEP_", StringComparison.Ordinal);
            }
            else if (!docCarriesEvents && toggleSw != null)
            {
                var wiredPress = toggleSw.triggerOnAnimator ?? "";
                hasEvents = wiredPress.StartsWith("BEP_", StringComparison.Ordinal);
            }
            bool setupPath = switchGo.GetComponent<LevelEditor.PseudoPrefabSwitch>() != null;
            GameObject[] directTargets = hasEvents && setupPath
                ? new GameObject[0]
                : perSwitch[switchId].ToArray();

            Undo.RecordObject(linkStub, "Layout Editor Switch Link");
            var swSo = new SerializedObject(linkStub);
            var trigProp = swSo.FindProperty("triggerOnObject");
            if (trigProp != null)
                trigProp.stringValue = resolvedTrigger;
            var arrProp = swSo.FindProperty("objectToTrigger");
            if (arrProp != null)
            {
                arrProp.arraySize = directTargets.Length;
                for (int i = 0; i < directTargets.Length; i++)
                    arrProp.GetArrayElementAtIndex(i).objectReferenceValue = directTargets[i];
                swSo.ApplyModifiedProperties();
            }
            else if (sw != null)
            {
                // 兜底：字段改名时不至于整体丢失
                sw.triggerOnObject = resolvedTrigger;
                sw.objectToTrigger = directTargets;
            }
            else
            {
                toggleSw.triggerOnObject = resolvedTrigger;
                toggleSw.objectToTrigger = directTargets;
            }

            // 大炮发射按钮的上游数据通道：联动触发名为 Launch 且目标带
            // SetupCannonStub 时，把按钮伪根写进 stub.button —— 宿主/游戏模组的
            // SetupCannon.LateSetup 把它解析到 child 后写入 Cannon.m_button
            // （stub.button 为空 → Cannon.m_button 空 → ServerCannon.StartSynchronising
            // NRE，真机大炮整体失效）。编辑器 Play 另有 LayoutEditorSwitchLinkPatch
            // .PatchCannonLink 每帧兜底，此处烘焙随场景保存，游戏包内生效。
            bool isKettleLink = false;
            bool isCannonLaunchButton = false;
            if (resolvedTrigger == "Launch")
            {
                var cannonTargets = perSwitch[switchId];
                for (int i = 0; i < cannonTargets.Count; i++)
                {
                    var cannonStub = cannonTargets[i] != null
                        ? cannonTargets[i].GetComponent<SetupCannonStub>() : null;
                    if (cannonStub == null)
                        continue;
                    isCannonLaunchButton = true;
                    if (cannonStub.button == switchGo)
                        continue;
                    Undo.RecordObject(cannonStub, "Layout Editor Cannon Button");
                    cannonStub.button = switchGo;
                }
            }

            // 热水器目标：烘焙组件的开关反向引用（CustomStub.Kettle 轮询按压沿 +
            // 冷却时补发复位触发）。多开关指向同一热水器时以首个为准（文档校验
            // 会提示）。开关保持按下直到冷却 = 原版 DLC100 行为。
            foreach (var tgt in perSwitch[switchId])
            {
                if (tgt == null)
                    continue;
                if (FindComp(tgt, "Kettle") == null && !HasKettleTag(tgt))
                    continue;
                var kType = FindCustomStubType(tgt, "Kettle");
                if (kType != null)
                {
                    var kComp = tgt.GetComponent(kType);
                    if (kComp == null)
                        kComp = Undo.AddComponent(tgt, kType);
                    Undo.RecordObject(kComp, "Layout Editor Kettle Switch Link");
                    SetStubField(kComp, "m_switch", switchGo);
                }
                isKettleLink = true;
            }

            // 按钮 0.35s 自动复位（customStub，关卡集程序集）：tag 载体 + 反射组件。
            // 接线主链路（按钮→机器）由上游 PseudoPrefabSwitchStub.triggerOnObject /
            // objectToTrigger 承载（宿主 Setup 与游戏模组各自消费），不再烘焙
            // 运行时 linker（原 LayoutRuntimeSwitchLink 已按上游方案废弃）。
            // ToggleSwitch 是双态拉杆（开/关都有效），不能自动复位——跳过。
            // 大炮发射按钮同样不自动复位（2026-09-19 真机事故）：复位会把空炮按钮
            // 重新点亮 → 空炮可发射 → ServerCannon.m_flying 永久 true（客户端
            // LaunchProjectile(null) NRE）→ 大炮从此拒入。其可用性由 CustomStub
            // CannonGuard 按「炮内是否有人」门控；重写回时摘除旧烘焙的组件/tag。
            if (isCannonLaunchButton || isKettleLink)
            {
                // 热水器：开关保持按下直到接水冷却（CustomStub.Kettle 复位）；
                // 摘除旧烘焙的自动复位组件/tag（曾用普通联动的场景）。
                var reType = FindCustomStubType(switchGo, "SwitchReenable");
                var reComp = reType != null ? switchGo.GetComponent(reType) : null;
                if (reComp != null)
                    Undo.DestroyObjectImmediate(reComp);
                ClearCustomStubTag(switchGo, "SwitchReenable|");
            }
            else if (toggleSw == null)
            {
                var reType = FindCustomStubType(switchGo, "SwitchReenable");
                var reComp = reType != null ? switchGo.GetComponent(reType) : null;
                if (reType != null)
                {
                    if (reComp == null)
                        reComp = Undo.AddComponent(switchGo, reType);
                    SetStubField(reComp, "m_resetDelay", 0.35f);
                }
                SetCustomStubTag(switchGo, "SwitchReenable|0.35");
            }
        }

        // ---- 文档权威清理：场景里带直连烘焙痕迹（objectToTrigger 非空）但文档
        // 没有对应联动的开关，清空其 triggerOnObject/objectToTrigger。不碰
        // triggerOnAnimator/animatorToTrigger（ButtonLink 通道，由 WireSource 管理）。
        // 这保证「删除联动」「Animate 迁移为动画组」在写回后真正从场景消失，
        // 否则 CollectSwitchLinks 下次导出会把旧联动读回来（迁移重复建组）。
        ClearStaleSwitchDirectLinks(perSwitch, createdObjects);
    }

    /// <summary>清掉不在文档联动集合里的开关直连痕迹（triggerOnObject/
    /// objectToTrigger；Switch 与 ToggleSwitch 两种 stub）。文档 id 经
    /// ResolveRefObject 归一到场景 instanceId 再比对（new: 前缀新建开关）。</summary>
    private static void ClearStaleSwitchDirectLinks(
        System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<GameObject>> perSwitch,
        System.Collections.Generic.Dictionary<string, GameObject> createdObjects)
    {
        var liveIds = new System.Collections.Generic.HashSet<string>();
        foreach (var key in perSwitch.Keys)
        {
            var liveGo = ResolveRefObject(key, createdObjects);
            if (liveGo != null)
                liveIds.Add("u:" + liveGo.GetInstanceID());
        }
        var stubs = new System.Collections.Generic.List<Component>();
        foreach (var s in UnityEngine.Object.FindObjectsOfType<PseudoPrefabSwitchStub>())
            stubs.Add(s);
        foreach (var s in UnityEngine.Object.FindObjectsOfType<PseudoPrefabToggleSwitchStub>())
            stubs.Add(s);
        foreach (var stub in stubs)
        {
            if (stub == null)
                continue;
            var go = stub.gameObject;
            if (liveIds.Contains("u:" + go.GetInstanceID()))
                continue; // 文档里仍有该开关的联动
            var so = new SerializedObject(stub);
            var arr = so.FindProperty("objectToTrigger");
            var trig = so.FindProperty("triggerOnObject");
            bool hasStale = (arr != null && arr.arraySize > 0) ||
                (trig != null && !string.IsNullOrEmpty(trig.stringValue));
            if (!hasStale)
                continue;
            if (arr != null) arr.arraySize = 0;
            if (trig != null) trig.stringValue = "";
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(stub);
            WarnApply("[LayoutEditor] 已清除开关 " + go.name +
                " 的失效直连联动（文档中已不存在；Animate 直连已迁移为开关动画组则属预期）");
        }
    }

    /// <summary>
    /// 世界地图装饰展开组件烘焙（随场景保存，游戏包内生效）。
    ///
    /// 背景：dlc08 map_* 装饰（bundle 内 dressing assets/map/ 家族，如
    /// p_dlc08_map_rope_fence_* 绳栏）的 prefab 带 WorldMapSceneryOptimizer：
    /// 其 Awake() 把整个可视 Mesh 子树 SetActive(false)，只有世界地图场景的
    /// 展开流程会重新激活；关卡场景里展开永不触发——编辑器可见、Play/游戏包内
    /// 整件消失。这里按伪 prefab SO 的 bundle assetPath 含 "/map/" 识别该家族，
    /// 给伪根烘焙 LayoutRuntimeWorldMapDressing（游戏编译），运行时 child 就绪后
    /// 强制 End(Unfold)。map 家族里的纯网格件（如 p_dlc08_cloud_clump）会被一并
    /// 烘焙但运行时自然空转，无副作用。编辑器 Play 另有
    /// LayoutEditorWorldMapDressingPatch 兜底未重新烘焙的旧场景。
    /// </summary>
    public static void BakeWorldMapDressing()
    {
        int added = 0;
        foreach (var stub in UnityEngine.Object.FindObjectsOfType<PseudoPrefabStub>())
        {
            if (stub == null)
                continue;
            var so = stub.pseudoPrefabSO;
            if (so == null || string.IsNullOrEmpty(so.assetPath))
                continue;
            if (!so.assetPath.Contains("/map/"))
                continue;
            var go = stub.gameObject;
            if (go == null)
                continue;
            // customStub（关卡集程序集）双通道：tag 载体 + 反射组件
            var wmdType = FindCustomStubType(go, "WorldMapDressing");
            var wmdComp = wmdType != null ? go.GetComponent(wmdType) : null;
            if (wmdComp == null)
            {
                if (wmdType != null)
                    wmdComp = Undo.AddComponent(go, wmdType);
                else
                {
                    var setName = LevelSetOfScenePath(go.scene.path);
                    if (!string.IsNullOrEmpty(setName) && CustomStubCopyRequested != null)
                        CustomStubCopyRequested(setName);
                }
                SetCustomStubTag(go, "WorldMapDressing|");
                added++;
            }
        }
        if (added > 0)
            LayoutEditorLog.Log("[LayoutEditor] 世界地图装饰展开组件烘焙：" + added + " 个伪根");
    }

    /// <summary>写回期告警：进 Unity 日志 + 收集到本次 /api/set/layout 响应透传给
    ///  web 状态栏（绑定丢弃等此前只在 Unity 控制台可见，web 端无感知）。</summary>
    private static void WarnApply(string message)
    {
        LayoutEditorLog.LogWarning(message);
        LayoutEditorLog.RecordApplyWarning(message);
    }

    /// <summary>
    /// Second-pass 引用统一解析（上菜台→脏盘台、开关→饮料机/断头台、传送门出口、
    /// 终端可操控对象、加热炉热源共用）。优先查 createdObjects：Applier 首轮会把
    /// 每条 item 按其 instanceId 注册进去——包括携带陈旧 "u:" id 但经 hierarchyPath
    /// 兜底复用/重建的物体。Unity 重编译/域重载/进出 PlayMode/重开场景都会更换
    /// GetInstanceID，物品本体有 hierarchyPath 兜底存活，绑定若只认
    /// EditorUtility.InstanceIDToObject 会被静默丢弃（"改了点东西绑定就丢"的主根因）。
    /// 仅当 id 不在 createdObjects 且为 "u:" 前缀时才退回 InstanceIDToObject
    /// （绑定目标可以是不在本次文档 items 里的既有场景物体）；createdObjects 优先
    /// 同时规避 InstanceID 复用后指向无关物体的隐患。
    /// </summary>
    private static GameObject ResolveRefObject(string id, System.Collections.Generic.Dictionary<string, GameObject> createdObjects)
    {
        if (string.IsNullOrEmpty(id))
            return null;
        GameObject go = null;
        if (createdObjects != null)
            createdObjects.TryGetValue(id, out go);
        if (go == null && id.StartsWith("u:", StringComparison.Ordinal))
        {
            int instanceId;
            if (int.TryParse(id.Substring(2), out instanceId))
                go = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
        }
        return go;
    }

    private static PseudoPrefabSO LoadPseudoPrefabSO(string guid)
    {
        if (string.IsNullOrEmpty(guid))
            return null;
        var path = AssetDatabase.GUIDToAssetPath(guid);
        if (string.IsNullOrEmpty(path))
            return null;
        var so = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(path);
        if (so != null)
            return so;
        // common04/自定义内容常用 embedded PseudoPrefabSO（挂在 prefab 文件里）：
        // AssetDatabase.LoadAssetAtPath 只取主资产，需回退 LoadAllAssetsAtPath。
        var all = AssetDatabase.LoadAllAssetsAtPath(path);
        if (all != null)
        {
            for (int i = 0; i < all.Length; i++)
            {
                var candidate = all[i] as PseudoPrefabSO;
                if (candidate != null)
                    return candidate;
            }
        }
        return null;
    }

    /// <summary>bundle:path → PseudoPrefabSO guid 反查（可移动火锅额外食材导出回 web；
    /// 写回方向是 guid→SO→bundle:path，导出方向需要逆映射）。全量扫描结果按
    /// "bundle|path" 缓存（SO 集合编辑期基本不变；未命中返回 null 由调用方丢弃）。</summary>
    private static System.Collections.Generic.Dictionary<string, string> s_soGuidByBundlePath;

    private static string FindPseudoPrefabSOGuid(string bundleName, string assetPath)
    {
        if (string.IsNullOrEmpty(bundleName) || string.IsNullOrEmpty(assetPath))
            return null;
        if (s_soGuidByBundlePath == null)
        {
            s_soGuidByBundlePath = new System.Collections.Generic.Dictionary<string, string>();
            var roots = new[]
            {
                "Assets/common01/pseudo_prefab_so",
                "Assets/common02/pseudo_prefab_so",
                "Assets/common03/pseudo_prefab_so",
                "Assets/common04",
                "Assets/commonW1/pseudo_prefab_so",
                "Assets/commonW2/pseudo_prefab_so",
            };
            foreach (var root in roots)
            {
                if (!System.IO.Directory.Exists(root))
                    continue;
                foreach (var guid in AssetDatabase.FindAssets("t:PseudoPrefabSO", new[] { root }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    var so = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(path);
                    if (so == null || string.IsNullOrEmpty(so.bundleName) || string.IsNullOrEmpty(so.assetPath))
                        continue;
                    var key = so.bundleName + "|" + so.assetPath;
                    if (!s_soGuidByBundlePath.ContainsKey(key))
                        s_soGuidByBundlePath.Add(key, guid);
                }
            }
        }
        string found;
        return s_soGuidByBundlePath.TryGetValue(bundleName + "|" + assetPath, out found) ? found : null;
    }

    /// <summary>酱料机 / 饮料机：编辑器按食材箱处理，可绑定特定酱料/饮料。</summary>
    public static bool IsSpecialDispenserPrefabId(string prefabId)
    {
        return prefabId == "dlc08_drink_machine" || prefabId == "dlc11_drink_dispenser"
            || prefabId == "dlc08_condiment_dispenser" || prefabId == "dlc11_condiment_dispenser";
    }

    /// <summary>从场景物体名或任一 PseudoPrefabStub.pseudoPrefabSO.prefabName 判定饮料/酱料机。</summary>
    internal static bool TryGetSpecialDispenserPrefabId(GameObject go, out string prefabId)
    {
        prefabId = null;
        if (go == null)
            return false;
        var nameId = go.name.Replace("(Clone)", "").Trim();
        if (IsSpecialDispenserPrefabId(nameId))
        {
            prefabId = nameId;
            return true;
        }
        foreach (var s in go.GetComponents<PseudoPrefabStub>())
        {
            if (s == null || s.pseudoPrefabSO == null)
                continue;
            var soName = s.pseudoPrefabSO.prefabName;
            if (!string.IsNullOrEmpty(soName) && IsSpecialDispenserPrefabId(soName))
            {
                prefabId = soName;
                return true;
            }
        }
        return false;
    }

    private const string PlateReturnDirtyStackGuid = "17cfc7742db7efb48bcd648375a68bc4";
    private const string PlateReturnCleanStackGuid = "e1d53b09a4034b84e94433521c49fd06";
    private const string GlassReturnDirtyStackGuid = "7fb2a1c79d2727e42a5f7da9ccf979b0";
    private const string GlassReturnCleanStackGuid = "8105f74eeb9a9034f907302182e60bfc";
    // 茶杯回收台（web_teacup_return）：堆 SO 在 commonW5，按 guid 直读
    // （LoadStackPseudoPrefabSO 只搜 common03，且茶杯 SO 文件名≠prefab id）。
    private const string TeacupReturnDirtyStackGuid = "e35d50e0fcd6428487999c1885bb2162";
    private const string TeacupReturnCleanStackGuid = "df816765c7b86a787163110a4a80ef00";

    private enum PlateReturnStackFamily
    {
        Plate,
        Glass,
        Tray,
        Mug,
        Teacup
    }

    private struct PlateReturnStackSpec
    {
        public PlateReturnStackFamily family;
        public bool dlc09MugSkin;
    }

    /// <summary>回收台 wrapper 的 prefab 名（优先 prefab 资产根名）。
    /// 注意不能优先 stub.pseudoPrefabSO.prefabName：茶杯回收台的包装 SO 指向
    /// 原版子 prefab workstation_plate_return，按它判类型会把 web_teacup_return
    /// 误判成普通盘子回收台，堆 SO 被写成盘子堆。</summary>
    private static string ResolvePlateReturnPrefabId(GameObject go)
    {
        if (go == null)
            return string.Empty;
        var prefab = PrefabUtility.GetPrefabParent(go) as GameObject;
        if (prefab != null && !string.IsNullOrEmpty(prefab.name))
            return prefab.name.Replace("(Clone)", "").Trim();
        var stubs = go.GetComponents<PseudoPrefabStub>();
        for (int i = 0; i < stubs.Length; i++)
        {
            var s = stubs[i];
            if (s != null && s.pseudoPrefabSO != null && !string.IsNullOrEmpty(s.pseudoPrefabSO.prefabName))
                return s.pseudoPrefabSO.prefabName;
        }
        return go.name.Replace("(Clone)", "").Trim();
    }

    /// <summary>回收台 wrapper 的 PseudoPrefabSO 名（如 TeacupReturnSO）。
    /// 只用于兜底识别茶杯族；堆模板仍按 prefab 资产名/场景名判定。</summary>
    private static string ResolvePlateReturnStubSoName(GameObject go)
    {
        if (go == null)
            return string.Empty;
        var stubs = go.GetComponents<PseudoPrefabStub>();
        for (int i = 0; i < stubs.Length; i++)
        {
            var s = stubs[i];
            if (s != null && s.pseudoPrefabSO != null && !string.IsNullOrEmpty(s.pseudoPrefabSO.name))
                return s.pseudoPrefabSO.name;
        }
        return string.Empty;
    }

    private static PlateReturnStackSpec ResolvePlateReturnStackSpec(GameObject go, bool glassReturn)
    {
        var spec = new PlateReturnStackSpec();
        spec.family = PlateReturnStackFamily.Plate;
        spec.dlc09MugSkin = false;
        if (glassReturn)
        {
            spec.family = PlateReturnStackFamily.Glass;
            return spec;
        }
        var prefabId = ResolvePlateReturnPrefabId(go);
        var goName = go != null ? (go.name ?? "") : "";
        var stubSoName = ResolvePlateReturnStubSoName(go);
        if (string.IsNullOrEmpty(prefabId))
            prefabId = goName;
        // 茶杯回收台必须最先判定：其包装 SO 指向原版 workstation_plate_return，
        // 只看 prefabId 会被当成普通盘子回收台。
        if (prefabId.IndexOf("teacup_return", StringComparison.OrdinalIgnoreCase) >= 0
            || goName.IndexOf("teacup_return", StringComparison.OrdinalIgnoreCase) >= 0
            || stubSoName.IndexOf("TeacupReturn", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            // 茶杯回收台（web_teacup_return）：独立于马克杯族——虽然二者共用同一
            // PlatingStepData（Glass, uid 1740450），但回收台堆模板必须指向茶杯堆，
            // 否则绑定后 ReturnPlate 生成马克杯。
            spec.family = PlateReturnStackFamily.Teacup;
            return spec;
        }
        if (prefabId.IndexOf("tray_return", StringComparison.OrdinalIgnoreCase) >= 0
            || prefabId.Equals("dlc08_workstation_tray_return", StringComparison.OrdinalIgnoreCase))
        {
            spec.family = PlateReturnStackFamily.Tray;
            return spec;
        }
        if (prefabId.IndexOf("mug_return", StringComparison.OrdinalIgnoreCase) >= 0
            || (prefabId.IndexOf("mug", StringComparison.OrdinalIgnoreCase) >= 0
                && prefabId.IndexOf("return", StringComparison.OrdinalIgnoreCase) >= 0))
        {
            spec.family = PlateReturnStackFamily.Mug;
            spec.dlc09MugSkin = prefabId.IndexOf("dlc09", StringComparison.OrdinalIgnoreCase) >= 0;
            return spec;
        }
        if (prefabId.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0
            && prefabId.IndexOf("return", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            spec.family = PlateReturnStackFamily.Glass;
            return spec;
        }
        if (go != null && go.name.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0)
            spec.family = PlateReturnStackFamily.Glass;
        return spec;
    }

    private static string ExpectedStackPrefabId(PlateReturnStackSpec spec, bool dirty)
    {
        switch (spec.family)
        {
            case PlateReturnStackFamily.Tray:
                return dirty ? "dlc08_dirtytraystack" : "dlc08_cleantraystack";
            case PlateReturnStackFamily.Mug:
                if (spec.dlc09MugSkin)
                    return dirty ? "dlc09_dirtymugstack" : "dlc09_cleanmugstack";
                return dirty ? "dirtymugstack" : "cleanmugstack";
            case PlateReturnStackFamily.Glass:
                return dirty ? "dlc11_dirtyglassstack" : "dlc11_cleanglassstack";
            case PlateReturnStackFamily.Teacup:
                return dirty ? "web_teacup_stack_dirty" : "web_teacup_stack_clean";
            default:
                return dirty ? "dirtyplatestack" : "cleanplatestack";
        }
    }

    private static PseudoPrefabSO LoadStackPseudoPrefabSO(string stackPrefabId)
    {
        if (string.IsNullOrEmpty(stackPrefabId))
            return null;
        var absRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Assets/common03/pseudo_prefab_so"));
        if (!System.IO.Directory.Exists(absRoot))
            return null;
        var files = System.IO.Directory.GetFiles(absRoot, stackPrefabId + ".asset", System.IO.SearchOption.AllDirectories);
        if (files.Length == 0)
            return null;
        var rel = "Assets/common03/pseudo_prefab_so" + files[0].Substring(absRoot.Length).Replace('\\', '/');
        return AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(rel);
    }

    private static PseudoPrefabSO LoadPlateReturnStackSO(PlateReturnStackSpec spec, bool dirty)
    {
        if (spec.family == PlateReturnStackFamily.Plate)
            return LoadPseudoPrefabSO(dirty ? PlateReturnDirtyStackGuid : PlateReturnCleanStackGuid);
        if (spec.family == PlateReturnStackFamily.Glass)
            return LoadPseudoPrefabSO(dirty ? GlassReturnDirtyStackGuid : GlassReturnCleanStackGuid);
        if (spec.family == PlateReturnStackFamily.Teacup)
            return LoadPseudoPrefabSO(dirty ? TeacupReturnDirtyStackGuid : TeacupReturnCleanStackGuid);
        return LoadStackPseudoPrefabSO(ExpectedStackPrefabId(spec, dirty));
    }

    private static bool StackSoMatchesExpected(PseudoPrefabSO so, PlateReturnStackSpec spec, bool dirty)
    {
        if (so == null)
            return false;
        var expectedId = ExpectedStackPrefabId(spec, dirty);
        var name = so.prefabName ?? "";
        if (name.Equals(expectedId, StringComparison.OrdinalIgnoreCase))
            return true;
        var expectedSo = LoadPlateReturnStackSO(spec, dirty);
        return expectedSo != null && so == expectedSo;
    }

    /// <summary>wrapper 补挂 PseudoPrefabPlateReturnStub 时堆 SO 默认为空——宿主 Setup LoadAsset(null) NRE。
    ///  餐盘回收台须用 dlc08_dirtytraystack（与脏盘堆不可混用），否则 GetReturnStation 无法按 Tray 分流。</summary>
    private static void EnsurePlateReturnStackSOs(PseudoPrefabPlateReturnStub stub, GameObject go, bool glassReturn = false)
    {
        if (stub == null)
            return;
        var spec = ResolvePlateReturnStackSpec(go, glassReturn);
        bool dirtyOk = StackSoMatchesExpected(stub.dirtyPlateStackSO, spec, true);
        bool cleanOk = StackSoMatchesExpected(stub.cleanPlateStackSO, spec, false);
        if (dirtyOk && cleanOk)
            return;
        var goLabel = go != null ? go.name : "?";
        if (!dirtyOk)
        {
            if (stub.dirtyPlateStackSO != null)
                WarnApply("[LayoutEditor] 回收台脏堆 SO 与类型不匹配，已更正: " + goLabel
                    + " → " + ExpectedStackPrefabId(spec, true));
            stub.dirtyPlateStackSO = LoadPlateReturnStackSO(spec, true);
        }
        if (!cleanOk)
        {
            if (stub.cleanPlateStackSO != null)
                WarnApply("[LayoutEditor] 回收台净堆 SO 与类型不匹配，已更正: " + goLabel
                    + " → " + ExpectedStackPrefabId(spec, false));
            stub.cleanPlateStackSO = LoadPlateReturnStackSO(spec, false);
        }
    }

    /// <summary>导出 PseudoPrefabSOArray（饮料机/酱料机的多选循环列表）为 dto；
    ///  无组件或列表为空时不写。供 ExportStub 各提前 return 的分支复用。</summary>
    private static void ExportSoArrayIfPresent(GameObject go, LayoutItemDto item)
    {
        var soArray = go.GetComponent<PseudoPrefabSOArray>();
        if (soArray == null || soArray.pseudoPrefabSOs == null || soArray.pseudoPrefabSOs.Length == 0)
            return;
        var guids = new string[soArray.pseudoPrefabSOs.Length];
        for (int i = 0; i < soArray.pseudoPrefabSOs.Length; i++)
            guids[i] = soArray.pseudoPrefabSOs[i] != null
                ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(soArray.pseudoPrefabSOs[i]))
                : string.Empty;
        item.soArray = new LayoutSOArrayStubDto { pseudoPrefabGuids = guids };
    }

    /// <summary>把外观 SO 写到根上每一个 PseudoPrefabStub（基类与上菜台等派生类）。
    /// 只写 GetComponent 命中的第一个时，派生 stub 在前的桌台换肤不会落到 ResetChild 读取的那份。</summary>
    private static void TryAssignAppearance(GameObject go, string guid)
    {
        if (go == null || string.IsNullOrEmpty(guid))
            return;
        var so = ResolveAppearanceSo(LoadPseudoPrefabSO(guid));
        if (so == null)
            return;
        var stubs = go.GetComponents<PseudoPrefabStub>();
        if (stubs == null)
            return;
        for (int i = 0; i < stubs.Length; i++)
        {
            var stub = stubs[i];
            if (stub == null)
                continue;
            Undo.RecordObject(stub, "Layout Editor PseudoPrefab");
            stub.pseudoPrefabSO = so;
            EditorUtility.SetDirty(stub);
            if (IsPrefabInstanceObject(stub))
                PrefabUtility.RecordPrefabInstancePropertyModifications(stub);
        }
    }

    /// <summary>把实例外观恢复成预制件上的 SO。没有预制父级时返回 false。</summary>
    private static bool RestorePrefabAppearance(GameObject go)
    {
        if (go == null)
            return false;
        var parent = PrefabUtility.GetPrefabParent(go) as GameObject;
        if (parent == null)
            return false;
        var parentStubs = parent.GetComponents<PseudoPrefabStub>();
        var stubs = go.GetComponents<PseudoPrefabStub>();
        if (parentStubs == null || stubs == null || parentStubs.Length == 0 || stubs.Length == 0)
            return false;
        bool any = false;
        for (int i = 0; i < stubs.Length; i++)
        {
            var stub = stubs[i];
            if (stub == null)
                continue;
            PseudoPrefabSO src = null;
            for (int j = 0; j < parentStubs.Length; j++)
            {
                var ps = parentStubs[j];
                if (ps != null && ps.GetType() == stub.GetType())
                {
                    src = ps.pseudoPrefabSO;
                    break;
                }
            }
            if (src == null)
                continue;
            Undo.RecordObject(stub, "Layout Editor PseudoPrefab");
            stub.pseudoPrefabSO = src;
            EditorUtility.SetDirty(stub);
            if (IsPrefabInstanceObject(stub))
                PrefabUtility.RecordPrefabInstancePropertyModifications(stub);
            any = true;
        }
        return any;
    }

    private static bool IsPrefabInstanceObject(UnityEngine.Object obj)
    {
        var t = PrefabUtility.GetPrefabType(obj);
        return t == PrefabType.PrefabInstance
            || t == PrefabType.ModelPrefabInstance
            || t == PrefabType.DisconnectedPrefabInstance
            || t == PrefabType.DisconnectedModelPrefabInstance;
    }

    // prefabName（小写）→ 正斜杠 assetPath 的皮肤 SO。common01 里一批副本用了反斜杠路径，
    // 游戏 LoadAsset 对不上；同 prefabName 的 common03 副本可以替换。
    private static Dictionary<string, PseudoPrefabSO> _forwardAppearanceByName;

    private static PseudoPrefabSO ResolveAppearanceSo(PseudoPrefabSO so)
    {
        if (so == null || string.IsNullOrEmpty(so.assetPath) || so.assetPath.IndexOf('\\') < 0)
            return so;
        if (string.IsNullOrEmpty(so.prefabName))
            return so;
        var index = ForwardAppearanceIndex();
        PseudoPrefabSO alt;
        if (index.TryGetValue(so.prefabName.ToLowerInvariant(), out alt) && alt != null)
            return alt;
        return so;
    }

    private static Dictionary<string, PseudoPrefabSO> ForwardAppearanceIndex()
    {
        if (_forwardAppearanceByName != null)
            return _forwardAppearanceByName;
        _forwardAppearanceByName = new Dictionary<string, PseudoPrefabSO>();
        string[] folders = new string[]
        {
            "Assets/common01/pseudo_prefab_so/counters",
            "Assets/common02/pseudo_prefab_so/counters",
            "Assets/common03/pseudo_prefab_so/counters",
            "Assets/commonW1/pseudo_prefab_so",
            "Assets/commonW2/pseudo_prefab_so",
            "Assets/commonW5/pseudo_prefab_so/counters"
        };
        var existing = new List<string>();
        for (int i = 0; i < folders.Length; i++)
        {
            if (AssetDatabase.IsValidFolder(folders[i]))
                existing.Add(folders[i]);
        }
        if (existing.Count == 0)
            return _forwardAppearanceByName;
        var guids = AssetDatabase.FindAssets("t:PseudoPrefabSO", existing.ToArray());
        for (int i = 0; i < guids.Length; i++)
        {
            var path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (string.IsNullOrEmpty(path) || path.Replace('\\', '/').IndexOf("/counters/") < 0)
                continue;
            var candidate = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(path);
            if (candidate == null || string.IsNullOrEmpty(candidate.prefabName))
                continue;
            if (!string.IsNullOrEmpty(candidate.assetPath) && candidate.assetPath.IndexOf('\\') >= 0)
                continue;
            var key = candidate.prefabName.ToLowerInvariant();
            PseudoPrefabSO prev;
            if (!_forwardAppearanceByName.TryGetValue(key, out prev) || AppearanceRank(candidate) > AppearanceRank(prev))
                _forwardAppearanceByName[key] = candidate;
        }
        return _forwardAppearanceByName;
    }

    private static int AppearanceRank(PseudoPrefabSO so)
    {
        if (so == null)
            return 0;
        var path = AssetDatabase.GetAssetPath(so);
        if (string.IsNullOrEmpty(path))
            path = so.assetPath ?? "";
        path = path.Replace('\\', '/');
        if (path.IndexOf("/common03/") >= 0) return 3;
        if (path.IndexOf("/commonW") >= 0) return 2;
        if (path.IndexOf("/common02/") >= 0) return 1;
        return 0;
    }

    /// <summary>导出基础 PseudoPrefabStub.pseudoPrefabSO 的 guid（外观皮肤）。
    /// 本分支提前 return 的 stub 类型（Dispenser/ServingStation/PlateReturn/Conveyor 等）
    /// 走不到方法末尾的通用导出——漏掉时 web 重新加载丢失已设置的外观皮肤
    /// （写回侧 ApplyStub 的外观应用位于所有分支之前，不受影响）。</summary>
    private static void ExportPseudoPrefabGuidIfPresent(GameObject go, LayoutItemDto item)
    {
        PseudoPrefabStub pseudoStub = go.GetComponent<PseudoPrefabServingStationHordeStub>();
        if (pseudoStub == null) pseudoStub = go.GetComponent<PseudoPrefabStub>();
        if (pseudoStub != null && pseudoStub.pseudoPrefabSO != null)
            item.pseudoPrefabGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(pseudoStub.pseudoPrefabSO));
    }

    private static PseudoPrefabSO[] LoadPseudoPrefabSOs(string[] guids)
    {
        var sos = new PseudoPrefabSO[guids.Length];
        for (int i = 0; i < guids.Length; i++)
            sos[i] = LoadPseudoPrefabSO(guids[i]);
        return sos;
    }

    /// <summary>查找「恰好为基类类型」的 PseudoPrefabStub（派生类实例不算）：
    ///  common03 wrapper prefab 自带基础 stub，补挂派生 stub 后需移除基础组件，
    ///  而 GetComponent&lt;PseudoPrefabStub&gt;() 会多态命中派生实例，无法直接定位。</summary>
    private static PseudoPrefabStub FindExactBaseStub(GameObject go)
    {
        foreach (var s in go.GetComponents<PseudoPrefabStub>())
            if (s != null && s.GetType() == typeof(PseudoPrefabStub))
                return s;
        return null;
    }

    /// <summary>查找「恰好为基类类型」的 PseudoPrefab（派生类实例不算），用途同上。</summary>
    private static LevelEditor.PseudoPrefab FindExactBaseRuntime(GameObject go)
    {
        foreach (var p in go.GetComponents<LevelEditor.PseudoPrefab>())
            if (p != null && p.GetType() == typeof(LevelEditor.PseudoPrefab))
                return p;
        return null;
    }

    /// <summary>根上有游戏组件 CleanPlateStack / DirtyPlateStack 的才是完整堆 prefab
    /// （茶杯堆、脏茶杯堆）。包装堆没有这两个组件。</summary>
    private static bool IsFullPlateStackPrefab(GameObject go)
    {
        if (go == null)
            return false;
        if (go.GetComponent("CleanPlateStack") != null)
            return true;
        return go.GetComponent("DirtyPlateStack") != null;
    }

    private static Component FindCleanPlateStackSeeder(GameObject go)
    {
        if (go == null)
            return null;
        var seederType = FindCustomStubType(go, "CleanPlateStackSeeder");
        if (seederType == null)
            return null;
        return go.GetComponent(seederType);
    }

    private static void RemoveCleanPlateStackSeeder(GameObject go)
    {
        var seeder = FindCleanPlateStackSeeder(go);
        if (seeder != null)
            Undo.DestroyObjectImmediate(seeder);
    }

    /// <summary>完整 prefab 的堆初始化：移除误挂的 PseudoPrefab 运行时，补
    /// CustomStub.CleanPlateStackSeeder（读 CleanPlateStack.m_platePrefab）。</summary>
    private static void EnsureFullCleanPlateStackSeeder(GameObject go,
        PseudoPrefabCleanPlateStackStub plateStack)
    {
        if (go == null)
            return;
        var badRuntime = go.GetComponent<LevelEditor.PseudoPrefabCleanPlateStack>();
        if (badRuntime != null)
            Undo.DestroyObjectImmediate(badRuntime);
        var baseRuntime = FindExactBaseRuntime(go);
        if (baseRuntime != null)
            Undo.DestroyObjectImmediate(baseRuntime);

        var seederType = FindCustomStubType(go, "CleanPlateStackSeeder");
        if (seederType == null)
        {
            LayoutEditorLog.LogWarning("[LayoutEditor] CleanPlateStack 完整 prefab 需要 " +
                "CustomStub.CleanPlateStackSeeder（WebCustomStubRuntime 未编译？）: " + go.name);
            return;
        }
        var seeder = go.GetComponent(seederType);
        if (seeder == null)
            seeder = Undo.AddComponent(go, seederType);
        if (plateStack != null)
        {
            SetStubField(seeder, "plateCount", plateStack.plateCount);
            SetStubField(seeder, "platePseudoPrefabSO", plateStack.platePseudoPrefabSO);
        }
        seeder.SendMessage("Rebuild", SendMessageOptions.DontRequireReceiver);
        LayoutEditorLog.Log("[LayoutEditor] CleanPlateStack 完整 prefab: " + go.name
            + " 已改用 CleanPlateStackSeeder（plate=" + (plateStack != null ? plateStack.plateCount : 0) + "）");
    }

    /// <summary>场景打开/旧写回自愈。完整堆（根上有游戏 CleanPlateStack/DirtyPlateStack）
    /// 清掉误挂的 PseudoPrefabCleanPlateStack 并补 seeder；包装堆被误挂 seeder 或拆掉
    /// 派生运行时时，拆 seeder、补回 stub 与 PseudoPrefabCleanPlateStack 并 ResetChild。
    /// 有改动时把当前场景标脏。返回处理对象数。</summary>
    public static int RepairFullCleanPlateStackRuntimes()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var seen = new HashSet<GameObject>();
        int fixedCount = 0;
        var stubs = UnityEngine.Object.FindObjectsOfType<PseudoPrefabCleanPlateStackStub>();
        for (int i = 0; i < stubs.Length; i++)
        {
            var stub = stubs[i];
            if (stub == null || stub.gameObject.scene != scene)
                continue;
            var go = stub.gameObject;
            if (go == null || !seen.Add(go))
                continue;
            if (IsFullPlateStackPrefab(go))
            {
                if (RepairFullPlateStackPrefab(go, stub))
                    fixedCount++;
            }
            else if (WrapperPlateStackNeedsRestore(go))
            {
                if (RestoreWrapperCleanPlateStack(go))
                    fixedCount++;
            }
        }

        var seederType = FindCustomStubType(string.Empty, "CleanPlateStackSeeder");
        if (seederType != null)
        {
            var seeders = UnityEngine.Object.FindObjectsOfType(seederType);
            for (int i = 0; i < seeders.Length; i++)
            {
                var seeder = seeders[i] as Component;
                if (seeder == null || seeder.gameObject.scene != scene)
                    continue;
                var go = seeder.gameObject;
                if (go == null || !seen.Add(go))
                    continue;
                if (IsFullPlateStackPrefab(go))
                    continue;
                if (RestoreWrapperCleanPlateStack(go))
                    fixedCount++;
            }
        }

        if (fixedCount > 0)
        {
            LayoutEditorLog.Log("[LayoutEditor] CleanPlateStack 自愈: " + fixedCount);
            if (!Application.isPlaying)
            {
                if (scene.IsValid())
                    UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            }
        }
        return fixedCount;
    }

    /// <summary>完整堆上若仍挂着编辑器运行时、基础运行时、或还没有 seeder，换成 seeder
    /// 并摘掉派生 stub（否则下次场景打开 Promote 会把运行时补回来）。</summary>
    private static bool RepairFullPlateStackPrefab(GameObject go, PseudoPrefabCleanPlateStackStub stub)
    {
        if (go == null)
            return false;
        bool badRuntime = go.GetComponent<LevelEditor.PseudoPrefabCleanPlateStack>() != null
            || FindExactBaseRuntime(go) != null;
        bool missingSeeder = FindCleanPlateStackSeeder(go) == null;
        if (!badRuntime && !missingSeeder && stub == null)
            return false;
        if (badRuntime || missingSeeder)
            EnsureFullCleanPlateStackSeeder(go, stub);
        // 派生 stub 留在完整 prefab 上时，下次打开场景 Promote 会把编辑器运行时补回来。
        // 只有 seeder 确实挂上之后才摘 stub，避免运行时程序集缺失时把数量一起拆掉。
        bool removedStub = false;
        if (stub != null && FindCleanPlateStackSeeder(go) != null)
        {
            Undo.DestroyObjectImmediate(stub);
            removedStub = true;
        }
        return removedStub || (badRuntime && FindCleanPlateStackSeeder(go) != null);
    }

    private static bool WrapperPlateStackNeedsRestore(GameObject go)
    {
        if (go == null || IsFullPlateStackPrefab(go))
            return false;
        if (FindCleanPlateStackSeeder(go) != null)
            return true;
        return go.GetComponent<LevelEditor.PseudoPrefabCleanPlateStack>() == null;
    }

    /// <summary>包装堆恢复：拆掉误挂的 seeder，按 seeder 上已拷走的数量/容器 SO（否则
    /// 用 prefab 上的派生 stub）补回 PseudoPrefabCleanPlateStackStub 与派生运行时，
    /// 并 ResetChild 让编辑态按 plateCount 叠出预览。</summary>
    private static bool RestoreWrapperCleanPlateStack(GameObject go)
    {
        if (go == null || IsFullPlateStackPrefab(go))
            return false;

        var seeder = FindCleanPlateStackSeeder(go);
        bool removedSeeder = seeder != null;
        int seededCount = 0;
        bool haveCount = false;
        PseudoPrefabSO seededPlate = null;
        if (seeder != null)
        {
            var rawCount = GetStubField(seeder, "plateCount");
            if (rawCount is int)
            {
                seededCount = (int)rawCount;
                haveCount = true;
            }
            seededPlate = GetStubField(seeder, "platePseudoPrefabSO") as PseudoPrefabSO;
            Undo.DestroyObjectImmediate(seeder);
        }

        var stub = go.GetComponent<PseudoPrefabCleanPlateStackStub>();
        if (stub == null)
        {
            stub = Undo.AddComponent<PseudoPrefabCleanPlateStackStub>(go);
            CopyPlateStackStubFromPrefabParent(go, stub);
        }
        if (stub.pseudoPrefabSO == null)
            CopyPlateStackStubFromPrefabParent(go, stub);
        if (haveCount && seededCount > 0)
            stub.plateCount = seededCount;
        if (seededPlate != null)
            stub.platePseudoPrefabSO = seededPlate;
        else if (stub.platePseudoPrefabSO == null)
        {
            var so = DefaultPlateSOForStack(go);
            if (so != null)
                stub.platePseudoPrefabSO = so;
        }
        EditorUtility.SetDirty(stub);

        if (stub.pseudoPrefabSO == null)
        {
            LayoutEditorLog.LogWarning("[LayoutEditor] 包装堆缺少 pseudoPrefabSO，未补运行时: " + go.name);
            return removedSeeder;
        }

        var baseStub = FindExactBaseStub(go);
        if (baseStub != null && baseStub != stub)
            Undo.DestroyObjectImmediate(baseStub);
        var baseRuntime = FindExactBaseRuntime(go);
        if (baseRuntime != null)
            Undo.DestroyObjectImmediate(baseRuntime);

        var runtime = go.GetComponent<LevelEditor.PseudoPrefabCleanPlateStack>();
        if (runtime == null)
            runtime = Undo.AddComponent<LevelEditor.PseudoPrefabCleanPlateStack>(go);

        if (!Application.isPlaying)
        {
            try
            {
                runtime.ResetChild();
            }
            catch (Exception ex)
            {
                LayoutEditorLog.LogWarning("[LayoutEditor] 包装堆 ResetChild 失败: "
                    + go.name + " — " + ex.Message);
            }
        }
        LayoutEditorLog.Log("[LayoutEditor] 包装堆已恢复 PseudoPrefabCleanPlateStack: "
            + go.name + " plate=" + stub.plateCount);
        return true;
    }

    private static void CopyPlateStackStubFromPrefabParent(GameObject go,
        PseudoPrefabCleanPlateStackStub stub)
    {
        if (go == null || stub == null)
            return;
        var parent = PrefabUtility.GetPrefabParent(go) as GameObject;
        if (parent == null)
            return;
        var src = parent.GetComponent<PseudoPrefabCleanPlateStackStub>();
        if (src == null)
            return;
        if (stub.pseudoPrefabSO == null)
            stub.pseudoPrefabSO = src.pseudoPrefabSO;
        if (stub.platePseudoPrefabSO == null)
            stub.platePseudoPrefabSO = src.platePseudoPrefabSO;
        if (stub.plateCount <= 0 && src.plateCount > 0)
            stub.plateCount = src.plateCount;
    }

    [MenuItem("Layout Editor/诊断/修复 commonW5 茶杯堆（CleanPlateStack NRE）")]
    public static void RepairFullCleanPlateStackMenu()
    {
        int fixedCount = RepairFullCleanPlateStackRuntimes();
        Debug.Log("[LayoutEditor] CleanPlateStack 完整 prefab 自愈完成: " + fixedCount);
    }

    [MenuItem("Layout Editor/诊断/修复 commonW5 茶杯堆并保存当前场景")]
    public static void RepairFullCleanPlateStackAndSaveMenu()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.IsValid())
        {
            LayoutEditorPseudoReload.PrepareSceneForWrite(scene, false);
            int fixedCount = RepairFullCleanPlateStackRuntimes();
            LayoutEditorPseudoReload.SaveScenePrepared(scene, true);
            LayoutEditorLog.Log("[LayoutEditor] CleanPlateStack 自愈 " + fixedCount
                + "，已保存场景 " + scene.path);
        }
        else
        {
            LayoutEditorLog.LogWarning("[LayoutEditor] 当前没有可保存的场景");
        }
    }

    // SO is shared with the ordinary Horde window; only the wrapper/tag identifies a super door.
    private static void RestoreHordeSuperDoorIdentity(GameObject go, LayoutItemDto item)
    {
        var prefab = PrefabUtility.GetPrefabParent(go) as GameObject;
        bool marked = HasCustomStubTag(go, HordeSuperDoorTag);
        if (!marked && !string.Equals(item.prefabAssetPath, HordeSuperDoorAssetPath, StringComparison.OrdinalIgnoreCase)
            && (prefab == null || !string.Equals(AssetDatabase.GetAssetPath(prefab), HordeSuperDoorAssetPath, StringComparison.OrdinalIgnoreCase)))
            return;
        if (!marked) SetCustomStubTag(go, HordeSuperDoorTag);
        item.prefabAssetPath = HordeSuperDoorAssetPath;
        item.prefabGuid = AssetDatabase.AssetPathToGUID(HordeSuperDoorAssetPath);
        item.footprint = LayoutEditorCatalogLookup.GetFootprint("Service_Window_Super");
    }

    /// <summary>按原生身份补挂最具体的上菜台 stub，保留已有 SO 与回收绑定。</summary>
    private static PseudoPrefabServingStationStub EnsureServingStationStub(GameObject go, string assetPath)
    {
        var horde = go.GetComponent<PseudoPrefabServingStationHordeStub>();
        if (horde != null) return horde;
        var prefab = PrefabUtility.GetPrefabParent(go) as GameObject;
        bool isHorde = go.GetComponent<PseudoPrefabServingStationHorde>() != null
            || (prefab != null && prefab.GetComponent<PseudoPrefabServingStationHordeStub>() != null)
            || HasCustomStubTag(go, HordeSuperDoorTag)
            || string.Equals(assetPath, HordeSuperDoorAssetPath, StringComparison.OrdinalIgnoreCase)
            || string.Equals(assetPath, "Assets/common04/game_environment/horde/prefabs/Service_Window.prefab", StringComparison.OrdinalIgnoreCase);
        var serving = go.GetComponent<PseudoPrefabServingStationStub>();
        if (!isHorde && serving != null) return serving;
        var source = go.GetComponent<PseudoPrefabStub>();
        var result = isHorde
            ? (PseudoPrefabServingStationStub)Undo.AddComponent<PseudoPrefabServingStationHordeStub>(go)
            : Undo.AddComponent<PseudoPrefabServingStationStub>(go);
        if (source != null) result.pseudoPrefabSO = source.pseudoPrefabSO;
        if (serving != null)
        {
            result.plateReturn = serving.plateReturn;
            result.plateReturns = serving.plateReturns;
        }
        var native = prefab != null ? prefab.GetComponent<PseudoPrefabServingStationHordeStub>() : null;
        if (isHorde && native != null)
        {
            horde = (PseudoPrefabServingStationHordeStub)result;
            horde.orderUIOffset = native.orderUIOffset;
            horde.healthUIOffset = native.healthUIOffset;
            if (result.pseudoPrefabSO == null) result.pseudoPrefabSO = native.pseudoPrefabSO;
        }
        return result;
    }

    /// <summary>「双 stub」清理 + 派生晋升（2026-10-06 真机卡加载事故）：
    ///  物体上存在派生 stub 时，移除恰好为基类的基础 PseudoPrefabStub / 基础 PseudoPrefab
    ///  组件对，并保证派生 stub 对应的派生运行时组件存在。
    ///  根因：PseudoPrefab.Awake 的 GetComponent&lt;PseudoPrefabStub&gt;() 返回组件序第一的
    ///  stub——wrapper 升级路径补挂派生 stub 后基础对残留在前，真机 OC2DIYLevel 按派生
    ///  stub 分类挂派生运行时，Setup 开头强转 (派生Stub)stub 命中基础 stub →
    ///  InvalidCastException 中断 ResetAllPseudoPrefabs 全链 → 关卡永久卡加载；
    ///  编辑器侧因基础 Setup 空操作而静默。任何补挂派生 stub 的路径都必须调用本方法。
    ///  返回是否发生修改（供批量修复统计）。</summary>
    internal static bool PromoteDerivedStub(GameObject go)
    {
        if (go == null)
            return false;
        bool changed = false;
        var horde = go.GetComponent<PseudoPrefabServingStationHordeStub>();
        if (horde == null && go.GetComponent<PseudoPrefabServingStationHorde>() != null)
        {
            horde = EnsureServingStationStub(go, null) as PseudoPrefabServingStationHordeStub;
            changed = horde != null;
        }
        if (horde != null)
        {
            // 只删除恰好为普通站台的组件；GetComponent<基类> 会误命中 Horde。
            foreach (var ordinary in go.GetComponents<PseudoPrefabServingStationStub>())
                if (ordinary != null && ordinary.GetType() == typeof(PseudoPrefabServingStationStub))
                {
                    Undo.RecordObject(horde, "Layout Editor Horde Stub Recovery");
                    if (horde.pseudoPrefabSO == null) horde.pseudoPrefabSO = ordinary.pseudoPrefabSO;
                    var returns = new List<PseudoPrefabPlateReturnStub>();
                    if (horde.plateReturns != null)
                        foreach (var pr in horde.plateReturns)
                            if (pr != null && !returns.Contains(pr)) returns.Add(pr);
                    if (horde.plateReturn != null && !returns.Contains(horde.plateReturn)) returns.Add(horde.plateReturn);
                    if (ordinary.plateReturns != null)
                        foreach (var pr in ordinary.plateReturns)
                            if (pr != null && !returns.Contains(pr)) returns.Add(pr);
                    if (ordinary.plateReturn != null && !returns.Contains(ordinary.plateReturn)) returns.Add(ordinary.plateReturn);
                    var serialized = new SerializedObject(horde);
                    var prop = serialized.FindProperty("plateReturns");
                    prop.arraySize = returns.Count;
                    for (int i = 0; i < returns.Count; i++)
                        prop.GetArrayElementAtIndex(i).objectReferenceValue = returns[i];
                    serialized.ApplyModifiedProperties();
                    if (horde.plateReturn == null && returns.Count > 0) horde.plateReturn = returns[0];
                    EditorUtility.SetDirty(horde);
                    Undo.DestroyObjectImmediate(ordinary);
                    changed = true;
                }
            foreach (var runtime in go.GetComponents<PseudoPrefabServingStation>())
                if (runtime != null && runtime.GetType() == typeof(PseudoPrefabServingStation))
                {
                    Undo.DestroyObjectImmediate(runtime);
                    changed = true;
                }
        }
        var baseStub = FindExactBaseStub(go);
        var baseRuntime = FindExactBaseRuntime(go);
        var derivedStubs = GetDerivedStubs(go);
        if (baseStub == null && baseRuntime == null)
        {
            if (derivedStubs.Length > 0)
            {
                // 派生 stub 已在、基础对已不存在（旧写回只补了 stub 没补运行时）：
                // 继承 prefab 资产上的基础 SO 后补派生运行时。
                bool fixedData = EnsureDerivedStubData(go, null);
                bool fixedRuntime = EnsureDerivedRuntimeForStubs(go);
                return changed || fixedData || fixedRuntime;
            }
            // 已写坏场景：饮料/酱料机只剩 PseudoPrefabDispenser 运行时，无基础对。
            string orphanPid;
            if (TryGetSpecialDispenserPrefabId(go, out orphanPid)
                && go.GetComponent<PseudoPrefabDispenser>() != null)
            {
                return EnsureDerivedRuntimeForStubs(go);
            }
            return false; // 无基础对：正常派生成对或纯基础，不动
        }
        if (derivedStubs.Length == 0)
            return false; // 纯基础 wrapper：绝不能拆基础组件对
        // 移除基础对前先给派生 stub 补数据：基础 SO 不能丢（宿主 PseudoPrefab
        // 的 ResetChild 只读派生 stub 的 pseudoPrefabSO，空值会 LoadAsset(null)
        // NRE）；茶杯回收台还要先按真实 prefab 名补茶杯堆 SO。
        EnsureDerivedStubData(go, baseStub);
        // 分发器家族必须有生成食材（否则宿主/真机 PseudoPrefabDispenser.Setup 的
        // GetIngredientPrefabForOptional(null) NRE，酱料机/饮料机的输出本就是
        // soArray 循环列表，回落首项）。
        var dispenser = go.GetComponent<PseudoPrefabDispenserStub>();
        if (dispenser != null && dispenser.spawnerItemPrefabSO == null)
        {
            var soArray = go.GetComponent<PseudoPrefabSOArray>();
            if (soArray != null && soArray.pseudoPrefabSOs != null && soArray.pseudoPrefabSOs.Length > 0)
            {
                dispenser.spawnerItemPrefabSO = soArray.pseudoPrefabSOs[0];
                LayoutEditorLog.LogWarning("[LayoutEditor] 双 stub 修复: 分发器生成食材为空，已回落 soArray 首项: "
                    + go.name + "（" + dispenser.spawnerItemPrefabSO.name + "）");
            }
        }
        if (baseRuntime != null)
            Undo.DestroyObjectImmediate(baseRuntime);
        if (baseStub != null)
            Undo.DestroyObjectImmediate(baseStub);
        EnsureDerivedRuntimeForStubs(go);
        return true;
    }

    /// <summary>场景级批量修复：给所有带派生 stub 的伪预制件补/修派生运行时。
    /// 幂等；写回重载、场景打开、导出 prepare 前调用（修复旧场景里
    /// “只有派生 stub、没有派生运行时”的半损状态）。</summary>
    public static int PromoteAllDerivedStubsInScene()
    {
        var stubs = UnityEngine.Object.FindObjectsOfType<PseudoPrefabStub>();
        var seen = new HashSet<GameObject>();
        int changed = 0;
        for (int i = 0; i < stubs.Length; i++)
        {
            var stub = stubs[i];
            if (stub == null)
                continue;
            var go = stub.gameObject;
            if (!seen.Add(go))
                continue;
            if (PromoteDerivedStub(go))
                changed++;
        }
        if (changed > 0)
            LayoutEditorLog.Log("[LayoutEditor] 派生运行时自愈: " + changed
                + " 个物体（reload/场景打开/导出前）");
        return changed;
    }

    private static PseudoPrefabStub[] GetDerivedStubs(GameObject go)
    {
        var result = new List<PseudoPrefabStub>();
        if (go == null)
            return result.ToArray();
        var stubs = go.GetComponents<PseudoPrefabStub>();
        for (int i = 0; i < stubs.Length; i++)
        {
            var s = stubs[i];
            if (s != null && s.GetType() != typeof(PseudoPrefabStub))
                result.Add(s);
        }
        return result.ToArray();
    }

    /// <summary>把基础 stub 的 pseudoPrefabSO 继承给派生 stub，并按真实 prefab
    /// 身份补齐回收台堆 SO。返回是否发生修改。</summary>
    private static bool EnsureDerivedStubData(GameObject go, PseudoPrefabStub baseStub)
    {
        if (go == null)
            return false;
        bool changed = false;
        var fallbackSo = baseStub != null && baseStub.pseudoPrefabSO != null
            ? baseStub.pseudoPrefabSO
            : ResolvePrefabBasePseudoPrefabSO(go);
        var stubs = go.GetComponents<PseudoPrefabStub>();
        for (int i = 0; i < stubs.Length; i++)
        {
            var stubComp = stubs[i];
            if (stubComp == null || stubComp.GetType() == typeof(PseudoPrefabStub))
                continue;
            if (stubComp.pseudoPrefabSO == null && fallbackSo != null)
            {
                Undo.RecordObject(stubComp, "Layout Editor Derived Stub SO");
                stubComp.pseudoPrefabSO = fallbackSo;
                EditorUtility.SetDirty(stubComp);
                changed = true;
                LayoutEditorLog.Log("[LayoutEditor] 派生 stub 继承基础 SO: "
                    + stubComp.GetType().Name + " -> " + go.name);
            }
            var returnStub = stubComp as PseudoPrefabPlateReturnStub;
            if (returnStub != null)
            {
                var beforeDirty = returnStub.dirtyPlateStackSO;
                var beforeClean = returnStub.cleanPlateStackSO;
                EnsurePlateReturnStackSOs(returnStub, go);
                if (beforeDirty != returnStub.dirtyPlateStackSO
                    || beforeClean != returnStub.cleanPlateStackSO)
                    changed = true;
            }
            if (stubComp.pseudoPrefabSO == null)
                LayoutEditorLog.LogWarning("[LayoutEditor] 派生 stub 缺少 pseudoPrefabSO，"
                    + "先修数据再补运行时: " + stubComp.GetType().Name + " -> " + go.name);
        }
        return changed;
    }

    /// <summary>prefab 资产上的基础 stub SO（实例基础 stub 已被移除时兜底）。</summary>
    private static PseudoPrefabSO ResolvePrefabBasePseudoPrefabSO(GameObject go)
    {
        if (go == null)
            return null;
        var prefab = PrefabUtility.GetPrefabParent(go) as GameObject;
        if (prefab == null)
            return null;
        var baseStub = FindExactBaseStub(prefab);
        if (baseStub != null && baseStub.pseudoPrefabSO != null) return baseStub.pseudoPrefabSO;
        var nativeStub = prefab.GetComponent<PseudoPrefabStub>();
        return nativeStub != null ? nativeStub.pseudoPrefabSO : null;
    }

    private static Type FindRuntimeType(string runtimeName)
    {
        if (runtimeName == "PseudoPrefabServingStationHorde") return typeof(PseudoPrefabServingStationHorde);
        if (runtimeName == "PseudoPrefabLockable") return typeof(PseudoPrefabLockable);
        var type = Type.GetType("LevelEditor." + runtimeName + ", Assembly-CSharp");
        if (type != null)
            return type;
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            type = assemblies[i].GetType("LevelEditor." + runtimeName);
            if (type != null)
                return type;
        }
        return null;
    }

    /// <summary>保证物体上每个派生 stub（XxxStub）都有对应的派生运行时组件
    ///  （LevelEditor.Xxx）——基础 PseudoPrefab 的 Setup 是空操作，派生参数（食材/绑定/
    ///  容量等）必须经派生运行时才生效。按类型名约定反射匹配，找不到对应运行时的跳过。
    ///  返回是否发生修改。</summary>
    private static bool EnsureDerivedRuntimeForStubs(GameObject go)
    {
        bool changed = false;
        string specialPid;
        bool isSpecialDispenser = TryGetSpecialDispenserPrefabId(go, out specialPid);
        foreach (var stubComp in go.GetComponents<PseudoPrefabStub>())
        {
            if (stubComp == null)
                continue;
            var stubType = stubComp.GetType();
            if (stubType == typeof(PseudoPrefabStub) || !stubType.Name.EndsWith("Stub"))
                continue;
            var runtimeName = stubType.Name.Substring(0, stubType.Name.Length - 4);
            // 饮料/酱料机：保留 DispenserStub 数据，但不用宿主 PseudoPrefabDispenser.Setup（无箱盖组件会 NRE）。
            if (isSpecialDispenser && runtimeName == "PseudoPrefabDispenser")
                continue;
            var runtimeType = FindRuntimeType(runtimeName);
            if (runtimeType == null)
            {
                LayoutEditorLog.LogWarning("[LayoutEditor] 找不到派生运行时类型 LevelEditor."
                    + runtimeName + "（Assembly-CSharp 未加载？）: " + go.name);
                continue;
            }
            if (go.GetComponent(runtimeType) == null)
            {
                if (stubComp.pseudoPrefabSO == null)
                {
                    LayoutEditorLog.LogWarning("[LayoutEditor] 跳过派生运行时（stub SO 为空，先修数据）: "
                        + runtimeType.Name + " -> " + go.name);
                    continue;
                }
                Undo.AddComponent(go, runtimeType);
                changed = true;
                LayoutEditorLog.LogWarning("[LayoutEditor] 双 stub 修复: 已补派生运行时组件 "
                    + runtimeType.Name + " -> " + go.name);
            }
        }
        if (isSpecialDispenser && go.GetComponent<PseudoPrefabDispenserStub>() != null)
        {
            var badRuntime = go.GetComponent<PseudoPrefabDispenser>();
            if (badRuntime != null)
            {
                Undo.DestroyObjectImmediate(badRuntime);
                changed = true;
                LayoutEditorLog.LogWarning("[LayoutEditor] 饮料/酱料机: 已移除 PseudoPrefabDispenser 运行时（改用基础 PseudoPrefab）: "
                    + go.name);
            }
            if (go.GetComponent<PseudoPrefab>() == null)
            {
                Undo.AddComponent<PseudoPrefab>(go);
                changed = true;
                LayoutEditorLog.LogWarning("[LayoutEditor] 饮料/酱料机: 已补基础 PseudoPrefab 运行时: " + go.name);
            }
        }
        return changed;
    }

    /// <summary>容器堆 id → 容器本体 SO id（均在 common03/pseudo_prefab_so/{dlc|core}/utensils 下）。
    ///  堆道具 wrapper 补挂派生 stub 后 platePseudoPrefabSO 按堆类型推断：
    ///  同 DLC 皮肤优先（dlc09 马克杯堆 → dlc09 马克杯），脏堆 → 脏容器本体；
    ///  common03 无 dlc02 单脏杯，脏玻璃杯堆借用 dlc11 脏玻璃杯（同形网格）。</summary>
    private static readonly System.Collections.Generic.Dictionary<string, string> StackPlateSoIds =
        new System.Collections.Generic.Dictionary<string, string>
        {
            // 干净堆 → 同皮肤干净容器
            { "cleanmugstack", "equipment_mug_01" },
            { "dlc09_cleanmugstack", "dlc09_equipment_mug_01" },
            { "dlc08_cleantraystack", "dlc08_equipment_tray" },
            { "cleanglassstack", "equipment_glass_01" },
            { "dlc11_cleanglassstack", "dlc11_equipment_glass_01" },
            // 脏堆 → 脏容器
            { "dirtymugstack", "dirtymug" },
            { "dlc09_dirtymugstack", "dlc09_dirtymug" },
            { "dlc08_dirtytraystack", "dlc08_dirtytray" },
            { "dirtyglassstack", "dlc11_dirtyglass" },
            { "dlc11_dirtyglassstack", "dlc11_dirtyglass" }
        };

    private static PseudoPrefabSO LoadUtensilSo(string soId)
    {
        if (string.IsNullOrEmpty(soId))
            return null;
        // prefab/pseudo 已按 dlc 分目录（prefabs/{dlc|core}/{category}/），此处全库递归查找。
        var absRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Assets/common03/pseudo_prefab_so"));
        if (!System.IO.Directory.Exists(absRoot))
            return null;
        var files = System.IO.Directory.GetFiles(absRoot, soId + ".asset", System.IO.SearchOption.AllDirectories);
        if (files.Length == 0)
            return null;
        var rel = "Assets/common03/pseudo_prefab_so" + files[0].Substring(absRoot.Length).Replace('\\', '/');
        return AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(rel);
    }

    /// <summary>容器堆 → 对应容器本体 SO（common03/pseudo_prefab_so）。
    ///  精确表（StackPlateSoIds）优先，未知堆 id 走子串兜底（脏堆先匹配脏容器，
    ///  避免「脏杯堆里摆干净杯」）。</summary>
    private static PseudoPrefabSO DefaultPlateSOForStack(GameObject go)
    {
        var pid = !string.IsNullOrEmpty(go.name) ? go.name.Replace("(Clone)", "") : "";
        if (string.IsNullOrEmpty(pid))
            return null;

        string soId;
        if (StackPlateSoIds.TryGetValue(pid, out soId))
            return LoadUtensilSo(soId);

        if (pid.IndexOf("dirtymug", StringComparison.OrdinalIgnoreCase) >= 0)
            return LoadUtensilSo("dirtymug");
        if (pid.IndexOf("dirtytray", StringComparison.OrdinalIgnoreCase) >= 0)
            return LoadUtensilSo("dlc08_dirtytray");
        if (pid.IndexOf("dirtyglass", StringComparison.OrdinalIgnoreCase) >= 0)
            return LoadUtensilSo("dlc11_dirtyglass");
        if (pid.IndexOf("tray", StringComparison.OrdinalIgnoreCase) >= 0)
            return LoadUtensilSo("dlc08_equipment_tray");
        if (pid.IndexOf("mug", StringComparison.OrdinalIgnoreCase) >= 0)
            return LoadUtensilSo("equipment_mug_01");
        if (pid.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0)
            return LoadUtensilSo("equipment_glass_01");
        return null;
    }

    /// <summary>厨具默认容量：统一为 4。用于前端漏传 capacity 时的兜底。</summary>
    private static int NativeUtensilCapacity(GameObject go)
    {
        return 4;
    }

    private static string ButtonPrefabPath(string id)
    {
        if (id == "Switch") return "Assets/common01/prefabs/mechanisms/Switch.prefab";
        if (id == "p_dlc08_button_condiments" || id == "p_dlc08_button_drinks")
            return "Assets/common03/prefabs/mechanisms/" + id + ".prefab";
        return null;
    }

    // 与写回对称：Unity 保留原 wrapper 的 prefab parent，读回时按实际按钮 SO 回显。
    internal static GameObject ResolveButtonPrefab(GameObject go, GameObject prefab)
    {
        if (ButtonPrefabPath(prefab.name) == null) return prefab;
        var sw = go.GetComponent<PseudoPrefabSwitchStub>();
        if (sw == null || sw.pseudoPrefabSO == null || sw.pseudoPrefabSO.prefabName == prefab.name) return prefab;
        var path = ButtonPrefabPath(sw.pseudoPrefabSO.prefabName);
        return path == null ? prefab : AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? prefab;
    }

    internal static bool IsMachineButton(PseudoPrefabSwitchStub sw)
    {
        if (sw == null || sw.pseudoPrefabSO == null) return false;
        var id = sw.pseudoPrefabSO.prefabName;
        return id == "p_dlc08_button_condiments" || id == "p_dlc08_button_drinks";
    }

    /// <summary>按 prefab id 查默认容量（utensil guard 等复用）。</summary>
    public static int NativeUtensilCapacityForId(string prefabId)
    {
        return 4;
    }

    /// <summary>allowedIngredientSOs is ScriptableObject[] and may hold CustomRecipeSO
    ///  (not a PseudoPrefabSO) — load with the base type so custom recipes survive.</summary>
    private static ScriptableObject LoadIngredientSO(string guid)
    {
        if (string.IsNullOrEmpty(guid))
            return null;
        var path = AssetDatabase.GUIDToAssetPath(guid);
        return string.IsNullOrEmpty(path)
            ? null
            : AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
    }

    private static ScriptableObject[] LoadIngredientSOs(string[] guids)
    {
        if (guids == null)
            return null;
        // 空/失效 guid（前端残留、迁移断裂等）在 LoadIngredientSO 里解不出 SO：
        // 丢弃而不是写成 null，避免 allowedIngredientSOs 出现一排 None。
        var sos = new System.Collections.Generic.List<ScriptableObject>();
        for (int i = 0; i < guids.Length; i++)
        {
            var so = LoadIngredientSO(guids[i]);
            if (so == null)
            {
                if (!string.IsNullOrEmpty(guids[i]))
                    LayoutEditorLog.LogWarning("[LayoutEditor] 锅具额外食材 guid 无法解析为 ScriptableObject（已忽略）: " + guids[i]);
                continue;
            }
            sos.Add(so);
        }
        return sos.ToArray();
    }

    // -------------------------------------------------------------
    // Web 储物背包（CustomStub.WebBackpackStorage）
    // -------------------------------------------------------------

    private const string WebBackpackTagPrefix = "WebBackpack|";
    private static readonly int[] WebBackpackValidCapacities =
        new[] { 1, 2, 4, 6, 9, 12, 16, 20, 25, 30 };

    private static bool IsWebBackpackPrefabId(string pid)
    {
        return string.Equals(pid, "web_backpack_storage_01", StringComparison.Ordinal);
    }

    private static bool HasWebBackpackTag(GameObject go)
    {
        var tag = go.GetComponent<SpecificPseudoPrefabTag>();
        return tag != null && !string.IsNullOrEmpty(tag.prefabTag)
            && tag.prefabTag.StartsWith(WebBackpackTagPrefix, StringComparison.Ordinal);
    }

    private static int NormalizeWebBackpackCapacity(int cap)
    {
        for (int i = 0; i < WebBackpackValidCapacities.Length; i++)
        {
            if (WebBackpackValidCapacities[i] == cap)
                return cap;
        }
        // 历史兼容：曾支持 36（线上 >31 截断，3.8.17 收回）→ 归一到 30
        return cap > 30 ? 30 : 4;
    }

    private static bool ExportWebBackpackIfPresent(GameObject go, LayoutItemDto item)
    {
        var pid = !string.IsNullOrEmpty(item.prefabAssetPath)
            ? System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath)
            : "";
        var wbType = FindCustomStubType(go, "WebBackpackStorage");
        var hasComp = wbType != null && go.GetComponent(wbType) != null;
        if (!IsWebBackpackPrefabId(pid) && !HasWebBackpackTag(go) && !hasComp)
            return false;

        item.stubKind = "WebBackpack";
        var dto = new LayoutWebBackpackStubDto();
        dto.pickMode = "fifo"; // 3.8.10 起恒 FIFO
        var comp = hasComp ? go.GetComponent(wbType) : null;
        if (comp != null)
        {
            var capObj = GetStubField(comp, "m_capacity");
            dto.capacity = NormalizeWebBackpackCapacity(capObj is int ? (int)capObj : 4);
            var fills = GetStubField(comp, "m_initialFillSOs") as PseudoPrefabSO[];
            var customUids = GetStubField(comp, "m_initialFillCustomUids") as int[];
            if (customUids != null && customUids.Length > 0 && HasWebBackpackTag(go))
            {
                // 有自定义菜谱填充：完整顺序只在 tag guid 段（Apply 写入），
                // 优先用它回读；soArray 无法承载 CustomRecipeSO（非 PseudoPrefabSO）。
                ParseWebBackpackTag(go.GetComponent<SpecificPseudoPrefabTag>().prefabTag, dto, go);
            }
            else if (fills != null && fills.Length > 0)
            {
                var guids = new System.Collections.Generic.List<string>();
                foreach (var so in fills)
                {
                    if (so == null) continue;
                    var g = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(so));
                    if (!string.IsNullOrEmpty(g))
                        guids.Add(g);
                }
                dto.initialFillGuids = guids.ToArray();
            }
        }
        else if (HasWebBackpackTag(go))
            ParseWebBackpackTag(go.GetComponent<SpecificPseudoPrefabTag>().prefabTag, dto, go);

        item.webBackpack = dto;
        ExportPseudoPrefabGuidIfPresent(go, item);
        var dispenser = go.GetComponent<PseudoPrefabDispenserStub>();
        if (dispenser != null && dispenser.spawnerItemPrefabSO != null
            && (dto.initialFillGuids == null || dto.initialFillGuids.Length == 0))
        {
            item.dispenser = new LayoutDispenserStubDto
            {
                spawnerItemPrefabGuid = AssetDatabase.AssetPathToGUID(
                    AssetDatabase.GetAssetPath(dispenser.spawnerItemPrefabSO))
            };
        }
        return true;
    }

    private static void ParseWebBackpackTag(string prefabTag, LayoutWebBackpackStubDto dto, GameObject go)
    {
        if (string.IsNullOrEmpty(prefabTag) || !prefabTag.StartsWith(WebBackpackTagPrefix, StringComparison.Ordinal))
            return;
        var payload = prefabTag.Substring(WebBackpackTagPrefix.Length);
        var segs = payload.Split('|');
        if (segs.Length > 0)
        {
            int cap;
            dto.capacity = int.TryParse(segs[0], out cap)
                ? NormalizeWebBackpackCapacity(cap)
                : 4;
        }
        dto.pickMode = "fifo"; // segs[1] 为历史 mode 段（3.8.10 起忽略）
        // segs[2] = 初始填充 guid 顺序列表（Apply 写入；含 CustomRecipeSO guid）
        if (segs.Length > 2 && !string.IsNullOrEmpty(segs[2]))
        {
            var guids = new System.Collections.Generic.List<string>();
            foreach (var g in segs[2].Split(','))
            {
                var t = g.Trim();
                if (!string.IsNullOrEmpty(t))
                    guids.Add(t);
            }
            if (guids.Count > 0)
            {
                dto.initialFillGuids = guids.ToArray();
                return;
            }
        }
        var soArray = go.GetComponent<PseudoPrefabSOArray>();
        if (soArray != null && soArray.pseudoPrefabSOs != null && soArray.pseudoPrefabSOs.Length > 0)
        {
            var guids = new System.Collections.Generic.List<string>();
            foreach (var so in soArray.pseudoPrefabSOs)
            {
                if (so == null) continue;
                var g = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(so));
                if (!string.IsNullOrEmpty(g))
                    guids.Add(g);
            }
            dto.initialFillGuids = guids.ToArray();
        }
    }

    private static void ApplyWebBackpack(GameObject go, LayoutItemDto item)
    {
        var dto = item.webBackpack;
        if (dto == null)
            return;
        dto.capacity = NormalizeWebBackpackCapacity(dto.capacity);
        dto.pickMode = "fifo"; // 3.8.10 起取出恒 FIFO

        var dispenser = go.GetComponent<PseudoPrefabDispenserStub>();
        if (dispenser == null)
        {
            dispenser = Undo.AddComponent<PseudoPrefabDispenserStub>(go);
            var baseStub = FindExactBaseStub(go);
            if (baseStub != null && dispenser.pseudoPrefabSO == null)
                dispenser.pseudoPrefabSO = baseStub.pseudoPrefabSO;
        }
        PromoteDerivedStub(go);

        // 初填分类：PseudoPrefabSO（含菜谱/中间产物 PseudoPrefabSORecipe）走 SO 通道；
        // CustomRecipeSO（非 PseudoPrefabSO、不在游戏 bundle）走 uID 通道 + match list 注入。
        var fills = new System.Collections.Generic.List<PseudoPrefabSO>();
        var customUids = new System.Collections.Generic.List<int>();
        var orderedGuids = new System.Collections.Generic.List<string>();
        if (dto.initialFillGuids != null)
        {
            foreach (var g in dto.initialFillGuids)
            {
                if (fills.Count + customUids.Count >= dto.capacity)
                    break;
                if (string.IsNullOrEmpty(g))
                    continue;
                var so = LoadPseudoPrefabSO(g);
                if (so != null)
                {
                    fills.Add(so);
                    orderedGuids.Add(g);
                    continue;
                }
                var path = AssetDatabase.GUIDToAssetPath(g);
                var custom = string.IsNullOrEmpty(path)
                    ? null
                    : AssetDatabase.LoadAssetAtPath<CustomRecipeSO>(path);
                if (custom != null)
                {
                    customUids.Add(custom.uID);
                    orderedGuids.Add(g);
                }
                else
                {
                    LayoutEditorLog.LogWarning("[WebBackpack] 初填 guid 无法解析（非 PseudoPrefabSO/CustomRecipeSO），已跳过: " + g);
                }
            }
        }
        // 哨兵食材（PickupItemSpawner.m_itemPrefab）：只用 prefab 型初填（非
        // PseudoPrefabSORecipe——菜谱 SO 的 assetPath 是订单节点资产，装到生成器
        // 上会拿到 null prefab，炸原版 ClientBackpackCosmeticDecisions）。
        var spawnerSo = FindFirstPrefabBackedFill(fills);
        if (spawnerSo != null)
        {
            Undo.RecordObject(dispenser, "Layout Editor Web Backpack");
            dispenser.spawnerItemPrefabSO = spawnerSo;
        }
        else if (item.dispenser != null && !string.IsNullOrEmpty(item.dispenser.spawnerItemPrefabGuid))
        {
            var fallback = LoadPseudoPrefabSO(item.dispenser.spawnerItemPrefabGuid);
            if (fallback != null)
            {
                Undo.RecordObject(dispenser, "Layout Editor Web Backpack");
                dispenser.spawnerItemPrefabSO = fallback;
            }
        }

        var soArray = go.GetComponent<PseudoPrefabSOArray>();
        if (soArray == null)
            soArray = Undo.AddComponent<PseudoPrefabSOArray>(go);
        Undo.RecordObject(soArray, "Layout Editor Web Backpack");
        soArray.pseudoPrefabSOs = fills.ToArray();

        SetCustomStubTag(go, BuildWebBackpackTag(dto, orderedGuids));

        var type = FindCustomStubType(go, "WebBackpackStorage");
        if (type != null)
        {
            var comp = go.GetComponent(type);
            if (comp == null)
                comp = Undo.AddComponent(go, type);
            else
                Undo.RecordObject(comp, "Layout Editor Web Backpack");
            SetStubField(comp, "m_capacity", dto.capacity);
            SetStubField(comp, "m_initialFillSOs", fills.ToArray());
            SetStubField(comp, "m_initialFillCustomUids", customUids.ToArray());
            SetStubField(comp, "m_contentsUiSO", LoadWebBackpackContentsUiSO());
            EditorUtility.SetDirty(comp);
        }

        LayoutEditorLog.Log("[WebBackpack] Apply: " + go.name + " cap=" + dto.capacity
            + " fill=" + fills.Count + " custom=" + customUids.Count);
    }

    /// <summary>初填列表里第一个「prefab 型」SO（食材；PseudoPrefabSORecipe 的
    /// assetPath 指向订单节点资产，不能作生成器哨兵）。全部非 prefab 型返回 null。</summary>
    private static PseudoPrefabSO FindFirstPrefabBackedFill(
        System.Collections.Generic.List<PseudoPrefabSO> fills)
    {
        for (int i = 0; i < fills.Count; i++)
        {
            var so = fills[i];
            if (so != null && !(so is PseudoPrefabSORecipe))
                return so;
        }
        return null;
    }

    /// <summary>Web 背包宫格 UI SO（commonW4 → bundle47 原版 IngredientsContentsUI）。
    /// 缺失时返回 null（运行时另有 bundle47 硬兜底）。</summary>
    private const string WebBackpackContentsUiSoPath =
        "Assets/commonW4/pseudo_prefab_so/ui/web_backpack_contents_ui.asset";

    private static PseudoPrefabSO LoadWebBackpackContentsUiSO()
    {
        return AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(WebBackpackContentsUiSoPath);
    }

    private static string BuildWebBackpackTag(LayoutWebBackpackStubDto dto,
        System.Collections.Generic.List<string> orderedFillGuids)
    {
        // WebBackpack|<cap>|fifo|<fillGuid,...>（guid 段 = 完整顺序，含自定义菜谱；
        // CustomRecipeSO 无法进 soArray，导出侧靠本段回读顺序）
        var guidSeg = orderedFillGuids != null && orderedFillGuids.Count > 0
            ? string.Join(",", orderedFillGuids.ToArray())
            : "";
        return WebBackpackTagPrefix + dto.capacity + "|fifo|" + guidSeg;
    }

    // -------------------------------------------------------------
    // Web 致命鬼魂（commonW4 · CustomStub.WebKillerGhost + 原版 RespawnCollider Hit）
    // -------------------------------------------------------------

    private const string WebKillerGhostTagPrefix = "WebKillerGhost|";
    private const string WebKillerGhostDefaultStyle = "npc_ghost";

    private static readonly Dictionary<string, string> WebKillerGhostStyleAssetPaths =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "npc_ghost", "Assets/commonW4/pseudo_prefab_so/mechanisms/web_killer_ghost_01.asset" },
            { "npc_keep", "Assets/commonW4/pseudo_prefab_so/mechanisms/web_killer_ghost_visual_keep.asset" },
            { "ghost_chef", "Assets/commonW4/pseudo_prefab_so/mechanisms/web_killer_ghost_visual_chef.asset" },
        };

    private static readonly Dictionary<string, string> WebKillerGhostGuidToStyle =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private static bool IsWebKillerGhostPrefabId(string pid)
    {
        return string.Equals(pid, "web_killer_ghost_01", StringComparison.Ordinal);
    }

    private static bool HasWebKillerGhostTag(GameObject go)
    {
        var tag = go.GetComponent<SpecificPseudoPrefabTag>();
        return tag != null && !string.IsNullOrEmpty(tag.prefabTag)
            && tag.prefabTag.StartsWith(WebKillerGhostTagPrefix, StringComparison.Ordinal);
    }

    private static bool ExportWebKillerGhostIfPresent(GameObject go, LayoutItemDto item)
    {
        var pid = !string.IsNullOrEmpty(item.prefabAssetPath)
            ? System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath)
            : "";
        var kgType = FindCustomStubType(go, "WebKillerGhost");
        var hasComp = kgType != null && go.GetComponent(kgType) != null;
        if (!IsWebKillerGhostPrefabId(pid) && !HasWebKillerGhostTag(go) && !hasComp)
            return false;

        item.stubKind = "WebKillerGhost";
        var dto = new LayoutWebKillerGhostStubDto();
        if (hasComp)
        {
            var comp = go.GetComponent(kgType);
            dto.hitRadius = StubFloatOr(comp, "m_hitRadius", 0.45f);
            dto.enabled = StubBoolOr(comp, "m_enabled", true);
            var styleObj = GetStubField(comp, "m_style") as string;
            if (!string.IsNullOrEmpty(styleObj))
                dto.style = styleObj;
        }
        else if (HasWebKillerGhostTag(go))
            ParseWebKillerGhostTag(go.GetComponent<SpecificPseudoPrefabTag>().prefabTag, dto);

        ExportWebKillerGhostStyleFromScene(go, dto);
        item.webKillerGhost = dto;
        ExportPseudoPrefabGuidIfPresent(go, item);
        return true;
    }

    private static void ExportWebKillerGhostStyleFromScene(GameObject go, LayoutWebKillerGhostStubDto dto)
    {
        var npc = go.GetComponent<PseudoPrefabNPCStub>();
        if (npc == null || npc.pseudoPrefabSO == null)
            return;
        var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(npc.pseudoPrefabSO));
        if (string.IsNullOrEmpty(guid))
            return;
        string style;
        if (WebKillerGhostGuidToStyle.TryGetValue(guid, out style))
            dto.style = style;
    }

    private static void ParseWebKillerGhostTag(string prefabTag, LayoutWebKillerGhostStubDto dto)
    {
        if (string.IsNullOrEmpty(prefabTag) || !prefabTag.StartsWith(WebKillerGhostTagPrefix, StringComparison.Ordinal))
            return;
        var payload = prefabTag.Substring(WebKillerGhostTagPrefix.Length);
        var parts = payload.Split('|');
        float r;
        if (parts.Length >= 1 && float.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out r) && r >= 0.15f)
            dto.hitRadius = Mathf.Clamp(r, 0.15f, 2f);
        if (parts.Length >= 2)
            dto.enabled = parts[1].Trim() != "0";
        if (parts.Length >= 3 && !string.IsNullOrEmpty(parts[2].Trim()))
            dto.style = NormalizeWebKillerGhostStyle(parts[2].Trim());
    }

    private static string NormalizeWebKillerGhostStyle(string style)
    {
        if (string.IsNullOrEmpty(style))
            return WebKillerGhostDefaultStyle;
        style = style.Trim();
        return WebKillerGhostStyleAssetPaths.ContainsKey(style) ? style : WebKillerGhostDefaultStyle;
    }

    private static PseudoPrefabSO LoadWebKillerGhostVisualSO(string style)
    {
        string path;
        if (!WebKillerGhostStyleAssetPaths.TryGetValue(NormalizeWebKillerGhostStyle(style), out path))
            path = WebKillerGhostStyleAssetPaths[WebKillerGhostDefaultStyle];
        return AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(path);
    }

    private static void ApplyWebKillerGhostVisual(GameObject go, string style)
    {
        var so = LoadWebKillerGhostVisualSO(style);
        if (so == null)
            return;
        var npc = go.GetComponent<PseudoPrefabNPCStub>();
        if (npc == null)
            return;
        Undo.RecordObject(npc, "Layout Editor WebKillerGhost style");
        npc.pseudoPrefabSO = so;
    }

    private static void ApplyWebKillerGhost(GameObject go, LayoutWebKillerGhostStubDto dto)
    {
        if (dto == null)
            return;
        dto.hitRadius = Mathf.Clamp(dto.hitRadius, 0.15f, 2f);
        dto.style = NormalizeWebKillerGhostStyle(dto.style);
        PromoteDerivedStub(go);
        ApplyWebKillerGhostVisual(go, dto.style);

        var type = FindCustomStubType(go, "WebKillerGhost");
        if (type == null)
        {
            LayoutEditorLog.LogWarning("[WebKillerGhost] 关卡集缺 stub 程序集，仅写入 tag 载体: " + go.name);
            var setName = LevelSetOfScenePath(go.scene.path);
            if (!string.IsNullOrEmpty(setName) && CustomStubCopyRequested != null)
                CustomStubCopyRequested(setName);
        }
        else
        {
            var comp = go.GetComponent(type);
            if (comp == null)
                comp = Undo.AddComponent(go, type);
            else
                Undo.RecordObject(comp, "Layout Editor WebKillerGhost");
            SetStubField(comp, "m_hitRadius", dto.hitRadius);
            SetStubField(comp, "m_enabled", dto.enabled);
            SetStubField(comp, "m_style", dto.style);
            InvokeWebKillerGhostPrepare(comp);
            EditorUtility.SetDirty(comp);
        }

        SetCustomStubTag(go, BuildWebKillerGhostTag(dto));
        EnsureWebKillerGhostVanillaCollider(go, dto.hitRadius, dto.enabled);
        LayoutEditorLog.Log("[WebKillerGhost] Apply: " + go.name + " r=" + dto.hitRadius + " on=" + dto.enabled);
    }

    private static string BuildWebKillerGhostTag(LayoutWebKillerGhostStubDto dto)
    {
        return WebKillerGhostTagPrefix
            + dto.hitRadius.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
            + "|" + (dto.enabled ? "1" : "0")
            + "|" + NormalizeWebKillerGhostStyle(dto.style);
    }

    private static void InvokeWebKillerGhostPrepare(Component comp)
    {
        if (comp == null)
            return;
        var m = comp.GetType().GetMethod("ApplyConfig",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
        if (m != null)
            m.Invoke(comp, null);
    }

    private static void EnsureWebKillerGhostVanillaCollider(GameObject go, float radius, bool enabled)
    {
        var sphere = go.GetComponent<SphereCollider>();
        if (sphere == null)
            sphere = Undo.AddComponent<SphereCollider>(go);
        else
            Undo.RecordObject(sphere, "Layout Editor WebKillerGhost");
        sphere.isTrigger = true;
        sphere.radius = radius;
        sphere.center = new Vector3(0f, 0.6f, 0f);
        sphere.enabled = enabled;

        var rb = go.GetComponent<Rigidbody>();
        if (rb == null)
            rb = Undo.AddComponent<Rigidbody>(go);
        else
            Undo.RecordObject(rb, "Layout Editor WebKillerGhost");
        rb.isKinematic = true;
        rb.useGravity = false;

        var rc = FindVanillaMonoBehaviour(go, "RespawnCollider");
        if (rc == null)
        {
            var rcType = ResolveVanillaType("RespawnCollider");
            if (rcType != null)
                rc = Undo.AddComponent(go, rcType) as MonoBehaviour;
        }
        if (rc != null)
        {
            Undo.RecordObject(rc, "Layout Editor WebKillerGhost");
            var so = new SerializedObject(rc);
            so.Update();
            var rt = so.FindProperty("m_respawnType");
            if (rt != null)
                rt.enumValueIndex = 0;
            var mask = so.FindProperty("m_respawnFilter");
            if (mask != null)
            {
                var players = LayerMask.GetMask("Players");
                mask.intValue = players != 0 ? players : 256;
            }
            var onlyR = so.FindProperty("m_onlyRespawnables");
            if (onlyR != null)
                onlyR.boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            var beh = rc as Behaviour;
            if (beh != null)
                beh.enabled = enabled;
        }
    }

    private static MonoBehaviour FindVanillaMonoBehaviour(GameObject go, string typeName)
    {
        var comps = go.GetComponents<MonoBehaviour>();
        for (int i = 0; i < comps.Length; i++)
        {
            if (comps[i] != null && comps[i].GetType().Name == typeName)
                return comps[i];
        }
        return null;
    }

    private static System.Type ResolveVanillaType(string typeName)
    {
        foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = asm.GetType(typeName);
            if (t != null)
                return t;
        }
        return null;
    }

    // -------------------------------------------------------------
    // 随机食材箱（CustomStub.RandomCrate · 关卡集 stub 程序集 Stub_<set>）
    // 反射软接入：LayoutEditor 本体不依赖该程序集，缺失时回落普通食材箱。
    // -------------------------------------------------------------

    /// <summary>导出：把已烘焙的 RandomCrate 组件（若存在）读回 DTO。</summary>
    /// <summary>随机食材箱数据载体 tag 前缀（SpecificPseudoPrefabTag.prefabTag）：
    /// "RandomCrate|w1,w2,..."（invariant 浮点）。候选列表存 PseudoPrefabSOArray。
    /// 关卡集 stub 程序集缺失期间靠它往返 web 数据。</summary>
    private const string RandomCrateTagPrefix = "RandomCrate|";
    private const string OrderSeqTagPrefix = "OrderSeq|";

    /// <summary>问号图标库目录（多样式；PNG 均为正常方向，游戏内由
    /// RandomCrate.PaintQuestionMark 统一做左右镜像）。</summary>
    private const string RandomCrateQuestionTextureDir = "Assets/commonW1/question_mark";

    /// <summary>默认图标样式（DTO questionMarkGuid 为空时使用，厨师帽问号）。</summary>
    private const string RandomCrateDefaultQuestionTexture = RandomCrateQuestionTextureDir + "/question_mark_chef_hat.png";

    /// <summary>按 guid 装载问号图标；guid 为空/失效回落默认样式。</summary>
    private static Texture2D LoadQuestionMarkTexture(string guid)
    {
        if (!string.IsNullOrEmpty(guid))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (!string.IsNullOrEmpty(path))
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (tex != null)
                    return tex;
            }
            LayoutEditorLog.LogWarning("[随机箱链路] 问号图标 guid 失效，回落默认样式: " + guid);
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(RandomCrateDefaultQuestionTexture);
    }

    /// <summary>导出：组件优先；无组件（stub 程序集缺失/未拷贝）时读数据载体兜底，
    /// 保证 web 往返不丢随机配置。</summary>
    private static void ExportRandomCrate(GameObject go, LayoutDispenserStubDto dto)
    {
        if (dto == null)
            return;

        var type = FindRandomCrateType(go);
        if (type != null)
        {
            var comp = go.GetComponent(type);
            if (comp != null)
            {
                var sos = RandomCrateField(comp, "m_itemSOs") as PseudoPrefabSO[];
                if (sos != null && sos.Length > 0)
                {
                    dto.randomItemGuids = SosToGuids(sos);
                    var ws = RandomCrateField(comp, "m_weights") as float[];
                    if (ws != null && ws.Length == sos.Length)
                        dto.randomWeights = (float[])ws.Clone();
                    dto.airWeight = StubFloat(RandomCrateField(comp, "m_airWeight"));
                    var tex = RandomCrateField(comp, "m_questionMarkTexture") as Texture2D;
                    if (tex != null)
                        dto.questionMarkGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(tex));
                    // 随机模式下固定食材参数对外清空（场景内部仍保留首食材兜底，见 ApplyRandomCrate）
                    dto.spawnerItemPrefabGuid = "";
                    LayoutEditorLog.Log("[随机箱链路] ExportRandomCrate(组件): " + go.name + " → " + sos.Length + " 种");
                    return;
                }
                LayoutEditorLog.LogWarning("[随机箱链路] ExportRandomCrate: 组件存在但 m_itemSOs 为空: " + go.name);
            }
        }

        // 数据载体兜底：soArray（候选）+ tag（权重）
        var tag = go.GetComponent<SpecificPseudoPrefabTag>();
        if (tag == null || string.IsNullOrEmpty(tag.prefabTag) ||
            !tag.prefabTag.StartsWith(RandomCrateTagPrefix, StringComparison.Ordinal))
            return;
        var soArray = go.GetComponent<PseudoPrefabSOArray>();
        if (soArray == null || soArray.pseudoPrefabSOs == null || soArray.pseudoPrefabSOs.Length == 0)
        {
            LayoutEditorLog.LogWarning("[随机箱链路] ExportRandomCrate: 有随机 tag 但无 soArray 载体: " + go.name);
            return;
        }
        dto.randomItemGuids = SosToGuids(soArray.pseudoPrefabSOs);
        string iconGuid;
        float airWeight;
        dto.randomWeights = ParseRandomCrateWeights(tag.prefabTag, soArray.pseudoPrefabSOs.Length, out iconGuid, out airWeight);
        dto.questionMarkGuid = iconGuid;
        dto.airWeight = airWeight;
        dto.spawnerItemPrefabGuid = "";
        LayoutEditorLog.Log("[随机箱链路] ExportRandomCrate(载体兜底): " + go.name + " → "
            + soArray.pseudoPrefabSOs.Length + " 种");
    }

    private static string[] SosToGuids(PseudoPrefabSO[] sos)
    {
        var guids = new System.Collections.Generic.List<string>();
        foreach (var so in sos)
            guids.Add(so != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(so)) : "");
        return guids.ToArray();
    }

    /// <summary>解析载体 tag。v3：RandomCrate|&lt;iconGuid&gt;|&lt;w1,w2,...&gt;|air=&lt;w&gt;
    /// （air 段仅空气≥1 时追加）；v2（无空气）：RandomCrate|&lt;iconGuid&gt;|&lt;w1,w2,...&gt;
    /// （iconGuid 可空 → RandomCrate||w1,w2）；旧版（无图标）：RandomCrate|&lt;w1,w2,...&gt;。</summary>
    private static float[] ParseRandomCrateWeights(string prefabTag, int count, out string iconGuid, out float airWeight)
    {
        iconGuid = "";
        airWeight = 0f;
        var result = new float[count];
        for (int i = 0; i < count; i++)
            result[i] = 5f;
        var payload = prefabTag.Substring(RandomCrateTagPrefix.Length);
        string csv;
        var segments = payload.Split('|');
        if (payload.StartsWith("|", StringComparison.Ordinal))
        {
            // v2/v3 且 iconGuid 为空：|w1,w2,...（air 段可选尾随）
            csv = segments.Length > 1 ? segments[1] : "";
        }
        else if (payload.IndexOf('|') >= 0)
        {
            // v2/v3 带图标：iconGuid|w1,w2,...
            iconGuid = segments[0];
            csv = segments.Length > 1 ? segments[1] : "";
        }
        else
        {
            // 旧版两段式：仅权重
            csv = payload;
        }
        // v3 尾段 air=<w>（任何位置出现即识别；未配置=0 保持 v2 语义）
        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i].StartsWith("air=", StringComparison.Ordinal))
            {
                float a;
                if (float.TryParse(segments[i].Substring(4), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out a) && a >= 1f)
                    airWeight = a;
            }
        }
        var parts = csv.Split(',');
        for (int i = 0; i < count && i < parts.Length; i++)
        {
            float w;
            if (float.TryParse(parts[i], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out w) && w >= 1f)
                result[i] = w;
        }
        return result;
    }

    /// <summary>烘焙随机食材箱。返回 true = 随机配置已处理（跳过普通单食材路径，
    /// 包括「程序集缺失但数据已存载体」的临时生效态）；false = 无随机配置/无有效食材
    /// /特殊机型不支持（调用方继续原路径）。绝不因程序集缺失而降级箱子。</summary>
    private static bool ApplyRandomCrate(GameObject go, PseudoPrefabDispenserStub dispenserStub, LayoutDispenserStubDto dto, bool isSpecialMachine)
    {
        var type = FindRandomCrateType(go);
        var comp = type != null ? go.GetComponent(type) : null;

        if (dto == null || dto.randomItemGuids == null || dto.randomItemGuids.Length == 0)
        {
            LayoutEditorLog.Log("[随机箱链路] ApplyRandomCrate: 无随机配置 → 清理组件/载体: " + go.name);
            RemoveRandomCrate(go, type);
            return false;
        }
        if (isSpecialMachine)
        {
            // 饮料机/酱料机的 soArray 是其自身的循环列表，不能当随机箱载体
            LayoutEditorLog.LogWarning("[LayoutEditor] 随机食材箱不支持饮料机/酱料机，已忽略随机配置: " + go.name);
            RemoveRandomCrate(go, type);
            return false;
        }

        var sos = new System.Collections.Generic.List<PseudoPrefabSO>();
        var weights = new System.Collections.Generic.List<float>();
        for (int i = 0; i < dto.randomItemGuids.Length; i++)
        {
            var so = LoadPseudoPrefabSO(dto.randomItemGuids[i]);
            if (so == null)
            {
                Debug.LogWarning("[LayoutEditor] 随机食材箱：跳过无法解析的食材 guid: " + dto.randomItemGuids[i]);
                continue;
            }
            if (!LayoutEditorCookingUtensilGuard.RealPrefabIsSpawnableIngredient(so))
            {
                Debug.LogWarning("[LayoutEditor] 随机食材箱：跳过不可产出食材（真实 prefab 无 ISpawnableItem）: " + so.name);
                continue;
            }
            // node 型食材不能进普通食材箱（守卫与自动重映射同单食材路径）
            if (!string.IsNullOrEmpty(so.assetPath) &&
                !so.assetPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                var mapped = so.name == "dlc11onion_salad"
                    ? AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>("Assets/common03/food/Ingredients/dlc11/dlc11_onion_salad.asset")
                    : null;
                if (mapped != null)
                {
                    so = mapped;
                }
                else
                {
                    Debug.LogWarning("[LayoutEditor] 随机食材箱：跳过 node 型食材 " + so.name + "（无实体 prefab）");
                    continue;
                }
            }
            var w = dto.randomWeights != null && i < dto.randomWeights.Length ? dto.randomWeights[i] : 5f;
            sos.Add(so);
            weights.Add(w >= 1f ? w : 5f);
        }

        if (sos.Count == 0)
        {
            LayoutEditorLog.LogWarning("[随机箱链路] ApplyRandomCrate: 无有效食材（guid 全部解析/校验失败），按普通食材箱处理: " + go.name);
            RemoveRandomCrate(go, type);
            return false;
        }

        // 空气份数（≥1 启用；不进 sos 列表——独立序列化字段，杜绝与「空 SO=无效
        // 条目」语义冲突，宿主首候选兜底也永远指向真实食材）
        var airWeight = dto.airWeight >= 1f ? dto.airWeight : 0f;

        // 运行时安全兜底：单食材字段 = 首个随机食材（未装加载器/老模组回落为固定箱，
        // 也保证宿主 PseudoPrefabDispenser.Setup 不空引用）
        Undo.RecordObject(dispenserStub, "Layout Editor Random Crate");
        dispenserStub.spawnerItemPrefabSO = sos[0];

        // 持久化数据载体（组件之外的独立通道）：候选列表 + 权重/图标/空气 tag。
        // stub 程序集缺失时 web 数据靠它往返；拷贝程序集后重新写回即烘焙组件。
        WriteRandomCrateData(go, sos, weights, dto.questionMarkGuid ?? "", airWeight);
        EnsureRandomCrateDependencies(sos, type != null);

        if (type == null)
        {
            // 按需自动拷贝：钩子由 CustomStubAutoBake 订阅（拷贝母本 → 编译 → 域重载后
            // 自动补烘焙本场景）；无订阅者（解耦删除扩展文件时）退回纯告警
            var setName = LevelSetOfScenePath(go.scene.path);
            if (!string.IsNullOrEmpty(setName) && CustomStubCopyRequested != null)
            {
                CustomStubCopyRequested(setName);
                LayoutEditorLog.LogWarning("[LayoutEditor] 随机食材箱：关卡集 " + setName +
                    " 尚无 CustomStub，已自动拷贝母本（Unity 编译完成后自动烘焙随机箱；本次先按固定食材箱（首候选「" +
                    sos[0].name + "」）临时生效）: " + go.name);
            }
            else
            {
                LayoutEditorLog.LogWarning("[LayoutEditor] 随机食材箱：关卡集尚未拷贝 CustomStub（Unity 桥接窗口按钮 " +
                    "「拷贝 CustomStub 母本到关卡集…」），本次先按固定食材箱（首候选「" + sos[0].name +
                    "」）临时生效；拷贝并编译后重新写回即可启用随机。物品: " + go.name);
            }
            return true;
        }

        if (comp == null)
            comp = Undo.AddComponent(go, type);
        else
            Undo.RecordObject(comp, "Layout Editor Random Crate");
        SetRandomCrateField(comp, "m_itemSOs", sos.ToArray());
        SetRandomCrateField(comp, "m_weights", weights.ToArray());
        SetRandomCrateField(comp, "m_airWeight", airWeight);
        SetRandomCrateField(comp, "m_questionMarkTexture", LoadQuestionMarkTexture(dto.questionMarkGuid));
        EditorUtility.SetDirty(comp);

        var weightSum = 0f;
        foreach (var w in weights)
            weightSum += w;
        LayoutEditorLog.Log("[随机箱链路] ApplyRandomCrate 成功: " + go.name + " → " + sos.Count + " 种食材（每轮份数和 "
            + weightSum.ToString("0.##")
            + (airWeight > 0f ? "，空气×" + airWeight.ToString("0.##") : "")
            + "），组件=" + (comp != null ? "已烘焙" : "异常") + "，载体已写入");
        return true;
    }

    /// <summary>写随机箱数据载体：PseudoPrefabSOArray=候选，SpecificPseudoPrefabTag=v3
    /// 权重/图标/空气串（RandomCrate|&lt;iconGuid&gt;|&lt;w1,w2,...&gt;|air=&lt;w&gt;，air 段仅
    /// 空气≥1 时追加——无空气场景保持 v2 原样）。
    /// 普通食材箱的 soArray 仅由本通道使用（饮料机/酱料机不走随机路径）。</summary>
    private static void WriteRandomCrateData(GameObject go, System.Collections.Generic.List<PseudoPrefabSO> sos, System.Collections.Generic.List<float> weights, string iconGuid, float airWeight)
    {
        var soArray = go.GetComponent<PseudoPrefabSOArray>();
        if (soArray == null)
            soArray = Undo.AddComponent<PseudoPrefabSOArray>(go);
        else
            Undo.RecordObject(soArray, "Layout Editor Random Crate Data");
        soArray.pseudoPrefabSOs = sos.ToArray();
        EditorUtility.SetDirty(soArray);

        var sb = new System.Text.StringBuilder(RandomCrateTagPrefix);
        sb.Append(iconGuid ?? "").Append('|');
        for (int i = 0; i < weights.Count; i++)
        {
            if (i > 0)
                sb.Append(',');
            sb.Append(weights[i].ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
        }
        if (airWeight >= 1f)
            sb.Append("|air=").Append(airWeight.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
        var tag = go.GetComponent<SpecificPseudoPrefabTag>();
        if (tag == null)
            tag = Undo.AddComponent<SpecificPseudoPrefabTag>(go);
        else
            Undo.RecordObject(tag, "Layout Editor Random Crate Data");
        tag.prefabTag = sb.ToString();
        EditorUtility.SetDirty(tag);
    }

    /// <summary>清除随机箱组件与数据载体（tag 带 RandomCrate| 前缀时 soArray 才视为本通道所有）。</summary>
    private static void RemoveRandomCrate(GameObject go, Type type)
    {
        if (type != null)
        {
            var comp = go.GetComponent(type);
            if (comp != null)
                Undo.DestroyObjectImmediate(comp);
        }
        var tag = go.GetComponent<SpecificPseudoPrefabTag>();
        if (tag == null)
            return;
        var isOurs = !string.IsNullOrEmpty(tag.prefabTag) &&
            tag.prefabTag.StartsWith(RandomCrateTagPrefix, StringComparison.Ordinal);
        if (!isOurs)
            return;
        Undo.DestroyObjectImmediate(tag);
        var soArray = go.GetComponent<PseudoPrefabSOArray>();
        if (soArray != null)
            Undo.DestroyObjectImmediate(soArray);
    }

    /// <summary>把各食材 bundle（及问号贴图所在 commonW1，includeTextureBundle=true 即
    /// 组件已烘焙时）注册进 LevelInfoSO.dependencies。镜像 EnsureWebDependencies 的
    /// StreamingAssets 存在性守卫，防宿主 PseudoPrefabManager 对缺失 bundle 抛
    /// KeyNotFoundException。</summary>
    private static void EnsureRandomCrateDependencies(System.Collections.Generic.List<PseudoPrefabSO> sos, bool includeTextureBundle)
    {
        PseudoPrefabManagerStub managerStub = null;
        foreach (var ms in UnityEngine.Object.FindObjectsOfType<PseudoPrefabManagerStub>())
        {
            if (ms != null && ms.levelInfo != null)
            {
                managerStub = ms;
                break;
            }
        }
        if (managerStub == null)
            return;

        var info = managerStub.levelInfo;
        LayoutEditorNativeDependencies.Clean(info);
        var deps = new System.Collections.Generic.List<string>(info.dependencies ?? new string[0]);
        var changed = false;

        System.Action<string> tryAdd = delegate(string bundle)
        {
            if (!LayoutEditorNativeDependencies.IsNativeBundle(bundle) || deps.Contains(bundle))
                return;
            if (!System.IO.File.Exists(System.IO.Path.Combine(
                System.IO.Path.Combine(Application.streamingAssetsPath, "Windows"), bundle)))
            {
                Debug.LogWarning("[LayoutEditor] 随机食材箱依赖的 bundle 不存在于 StreamingAssets/Windows，暂不注册: " + bundle
                    + "（请先 Tools/Build AssetBundles 或把 bundle 拷入后重写回场景）");
                return;
            }
            deps.Add(bundle);
            changed = true;
        };

        if (includeTextureBundle)
            tryAdd("commonW1");
        foreach (var so in sos)
        {
            if (so != null)
                tryAdd(so.bundleName);
        }

        if (changed)
        {
            Undo.RecordObject(info, "Layout Editor Random Crate Dependencies");
            info.dependencies = LayoutEditorNativeDependencies.Filter(deps);
            EditorUtility.SetDirty(info);
        }
    }

    /// <summary>场景路径 → 关卡集名（"Assets/LevelSets/&lt;set&gt;/…" → &lt;set&gt;；其余 null）。</summary>
    private static string LevelSetOfScenePath(string scenePath)
    {
        if (string.IsNullOrEmpty(scenePath) || !scenePath.StartsWith("Assets/LevelSets/", StringComparison.Ordinal))
            return null;
        var rest = scenePath.Substring("Assets/LevelSets/".Length);
        var slash = rest.IndexOf('/');
        if (slash <= 0)
            return null;
        return rest.Substring(0, slash);
    }

    // ==================== 老鼠偷食材（RatHeist） ====================

    private const string RatHeistTagPrefix = "RatHeist|";
    /// <summary>复古鼠 prefab 三元组（本体包：模型 bundle34 / 动画 bundle0 / prefab bundle47）。</summary>
    private static readonly string[] RatHeistBaseBundles = { "bundle0", "bundle34", "bundle47" };
    /// <summary>dlc08 皮肤贴图所在 bundle（官方 h18 关同款：复古鼠模型 + dlc08 老鼠贴图）。</summary>
    private const string RatHeistSkinBundle = "bundle355";
    private const string RatHeistCockroachBundle = "commonW3";

    /// <summary>热水器预制 id（commonW5/prefabs/kettle/web_kettle_hotwater.prefab）。</summary>
    private const string KettlePrefabId = "web_kettle_hotwater";

    /// <summary>CookingUI 供给 SO（common04/_supplies/CookingUI.asset，bundle47
    /// cookingui.prefab 的 PseudoPrefabSO 包装——TriggerTimer.m_CookingUIPrefab
    /// 无法在 prefab 内直引 bundle 资产，由 CustomStub.Kettle 运行时注入）。</summary>
    private const string KettleCookingUiSoGuid = "14d9cc6b6f1488a4b99909100e2618fd";

    private static bool HasKettleTag(GameObject go)
    {
        var tag = go != null ? go.GetComponent<SpecificPseudoPrefabTag>() : null;
        return tag != null && !string.IsNullOrEmpty(tag.prefabTag)
            && tag.prefabTag.StartsWith("Kettle|", StringComparison.Ordinal);
    }

    /// <summary>应用：烘焙 CustomStub.Kettle（权威）+ tag 载体 "Kettle|"。
    /// m_switch 由 ApplySwitchLinks 按文档联动反查烘焙；m_cookingUiSo 常驻注入。</summary>
    private static void ApplyKettle(GameObject go, LayoutKettleStubDto dto)
    {
        var kType = FindCustomStubType(go, "Kettle");
        if (kType == null)
        {
            LayoutEditorLog.LogWarning("[LayoutEditor] 关卡集缺 stub 程序集，热水器仅写入 tag 载体: " + go.name);
            var setName = LevelSetOfScenePath(go.scene.path);
            if (!string.IsNullOrEmpty(setName) && CustomStubCopyRequested != null)
                CustomStubCopyRequested(setName);
        }
        else
        {
            var comp = go.GetComponent(kType);
            if (comp == null)
                comp = Undo.AddComponent(go, kType);
            else
                Undo.RecordObject(comp, "Layout Editor Kettle");
            var heat = 5f;
            if (dto != null && dto.heatSeconds > 0f)
                heat = Mathf.Max(1f, dto.heatSeconds);
            SetStubField(comp, "m_heatSeconds", heat);
            // 进度条 UI 供给（幂等；LoadPseudoPrefabSO 失败保留现值）
            var uiSo = LoadPseudoPrefabSO(KettleCookingUiSoGuid);
            if (uiSo != null)
                SetStubField(comp, "m_cookingUiSo", uiSo);
            // 镜像 vanilla TriggerTimer.m_time（UI 计时与门禁秒数一致）
            var timer = go.GetComponent("TriggerTimer");
            if (timer != null)
            {
                var f = timer.GetType().GetField("m_time");
                if (f != null)
                {
                    Undo.RecordObject(timer, "Layout Editor Kettle Timer");
                    f.SetValue(timer, heat);
                }
            }
        }
        SetCustomStubTag(go, "Kettle|");
    }

    /// <summary>导出：读回烧水秒数与联动开关（u: 引用，仅展示；权威在 switchLinks）。</summary>
    private static void ExportKettle(GameObject go, LayoutKettleStubDto dto)
    {
        if (dto == null)
            return;
        var comp = FindComp(go, "Kettle");
        if (comp != null)
        {
            dto.heatSeconds = StubFloatOr(comp, "m_heatSeconds", 5f);
            var sw = GetStubField(comp, "m_switch") as GameObject;
            dto.switchInstanceId = sw != null ? "u:" + sw.GetInstanceID() : "";
        }
    }

    private static bool HasRatHeistTag(GameObject go)
    {
        var tag = go != null ? go.GetComponent<SpecificPseudoPrefabTag>() : null;
        return tag != null && !string.IsNullOrEmpty(tag.prefabTag)
            && tag.prefabTag.StartsWith(RatHeistTagPrefix, StringComparison.Ordinal);
    }

    /// <summary>导出：组件优先；无组件（程序集缺失）时读 tag 载体兜底，保证 web 往返不丢。</summary>
    private static void ExportRatHeist(GameObject go, LayoutRatHeistStubDto dto)
    {
        if (dto == null)
            return;

        var comp = FindComp(go, "RatHeist");
        if (comp != null)
        {
            dto.interval = StubFloatOr(comp, "m_interval", 20f);
            dto.radius = StubFloatOr(comp, "m_radius", 0f);
            dto.speed = StubFloatOr(comp, "m_speed", 1f);
            var skin = GetStubField(comp, "m_skin") as string;
            dto.skin = !string.IsNullOrEmpty(skin) ? skin : "retro";
            dto.stealRaw = StubBoolOr(comp, "m_stealRaw", true);
            dto.stealPlated = StubBoolOr(comp, "m_stealPlated", false);
            dto.stealUtensil = StubBoolOr(comp, "m_stealUtensil", false);
            return;
        }

        var tag = go.GetComponent<SpecificPseudoPrefabTag>();
        if (tag == null || string.IsNullOrEmpty(tag.prefabTag) ||
            !tag.prefabTag.StartsWith(RatHeistTagPrefix, StringComparison.Ordinal))
            return;
        ParseRatHeistTag(tag.prefabTag, dto);
    }

    /// <summary>解析 tag 载体：
    /// RatHeist|&lt;interval&gt;,&lt;radius&gt;,&lt;speed&gt;,&lt;skin&gt;,&lt;raw 1|0&gt;,&lt;plated 1|0&gt;,&lt;utensil 1|0&gt;
    /// （与 CustomStub.EntryPoint.ParseRatHeist 同格式，段缺省回落 DTO 当前值）。</summary>
    private static void ParseRatHeistTag(string prefabTag, LayoutRatHeistStubDto dto)
    {
        var payload = prefabTag.Substring(RatHeistTagPrefix.Length);
        if (string.IsNullOrEmpty(payload))
            return;
        var parts = payload.Split(',');
        float f;
        if (parts.Length >= 1 && float.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out f) && f >= 2f)
            dto.interval = f;
        if (parts.Length >= 2 && float.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out f) && f >= 0f)
            dto.radius = f;
        if (parts.Length >= 3 && float.TryParse(parts[2], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out f) && f >= 0.1f)
            dto.speed = f;
        if (parts.Length >= 4 && !string.IsNullOrEmpty(parts[3].Trim()))
            dto.skin = parts[3].Trim();
        if (parts.Length >= 5)
            dto.stealRaw = parts[4].Trim() != "0";
        if (parts.Length >= 6)
            dto.stealPlated = parts[5].Trim() == "1";
        if (parts.Length >= 7)
            dto.stealUtensil = parts[6].Trim() == "1";
    }

    /// <summary>写回：双通道（组件权威 + tag 自愈载体）+ 皮肤依赖注册。镜像
    /// ApplyTeleportalExitOnly。dto==null 时调 RemoveRatHeist。</summary>
    private static void ApplyRatHeist(GameObject go, LayoutRatHeistStubDto dto)
    {
        var type = FindCustomStubType(go, "RatHeist");
        var comp = type != null ? go.GetComponent(type) : null;
        if (type == null)
        {
            LayoutEditorLog.LogWarning("[LayoutEditor] 关卡集缺 stub 程序集，老鼠偷食材仅写入 tag 载体"
                + "（CustomStubCopyRequested）: " + go.name);
            var setName = LevelSetOfScenePath(go.scene.path);
            if (!string.IsNullOrEmpty(setName) && CustomStubCopyRequested != null)
                CustomStubCopyRequested(setName);
        }
        else
        {
            if (comp == null)
                comp = Undo.AddComponent(go, type);
            else
                Undo.RecordObject(comp, "Layout Editor RatHeist");
            SetStubField(comp, "m_interval", Mathf.Max(2f, dto.interval));
            SetStubField(comp, "m_radius", Mathf.Max(0f, dto.radius));
            SetStubField(comp, "m_speed", Mathf.Max(0.1f, dto.speed));
            SetStubField(comp, "m_skin", string.IsNullOrEmpty(dto.skin) ? "retro" : dto.skin);
            SetStubField(comp, "m_stealRaw", dto.stealRaw);
            SetStubField(comp, "m_stealPlated", dto.stealPlated);
            SetStubField(comp, "m_stealUtensil", dto.stealUtensil);
        }
        SetCustomStubTag(go, RatHeistTagPrefix
            + Mathf.Max(2f, dto.interval).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ","
            + Mathf.Max(0f, dto.radius).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ","
            + Mathf.Max(0.1f, dto.speed).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ","
            + (string.IsNullOrEmpty(dto.skin) ? "retro" : dto.skin) + ","
            + (dto.stealRaw ? "1" : "0") + ","
            + (dto.stealPlated ? "1" : "0") + ","
            + (dto.stealUtensil ? "1" : "0"));
        EnsureRatHeistDependencies(string.IsNullOrEmpty(dto.skin) ? "retro" : dto.skin);
    }

    /// <summary>清除老鼠组件与 tag 残留（stubKind 变空/对象转普通道具时）。</summary>
    private static void RemoveRatHeist(GameObject go)
    {
        var type = FindCustomStubType(go, "RatHeist");
        if (type != null)
        {
            var comp = go.GetComponent(type);
            if (comp != null)
                Undo.DestroyObjectImmediate(comp);
        }
        ClearCustomStubTag(go, RatHeistTagPrefix);
    }

    /// <summary>注册老鼠资产依赖：本体三包（动画 bundle0 / 模型 bundle34 /
    /// prefab bundle47，StreamingAssets 原版包必有）+ dlc08 皮肤包 bundle355
    /// （仅 skin=dlc08 时）+ commonW3（仅 skin=cockroach 时）。模式镜像
    /// EnsureRandomCrateDependencies。</summary>
    private static void EnsureRatHeistDependencies(string skin)
    {
        PseudoPrefabManagerStub managerStub = null;
        foreach (var ms in UnityEngine.Object.FindObjectsOfType<PseudoPrefabManagerStub>())
        {
            if (ms != null && ms.levelInfo != null)
            {
                managerStub = ms;
                break;
            }
        }
        if (managerStub == null)
            return;

        var info = managerStub.levelInfo;
        LayoutEditorNativeDependencies.Clean(info);
        var deps = new System.Collections.Generic.List<string>(info.dependencies ?? new string[0]);
        var changed = false;

        System.Action<string> tryAdd = delegate(string bundle)
        {
            if (!LayoutEditorNativeDependencies.IsNativeBundle(bundle) || deps.Contains(bundle))
                return;
            if (!RatHeistBundleFileExists(bundle))
            {
                Debug.LogWarning("[LayoutEditor] 老鼠依赖的 bundle 不存在（StreamingAssets/Windows"
                    + " 或 Assets/AssetBundles），暂不注册: " + bundle
                    + "（请先 Build AssetBundles）");
                return;
            }
            deps.Add(bundle);
            changed = true;
        };

        foreach (var b in RatHeistBaseBundles)
            tryAdd(b);
        if (skin == "dlc08")
            tryAdd(RatHeistSkinBundle);
        if (skin == "cockroach")
            tryAdd(RatHeistCockroachBundle);

        if (changed)
        {
            Undo.RecordObject(info, "Layout Editor RatHeist Dependencies");
            info.dependencies = LayoutEditorNativeDependencies.Filter(deps);
            EditorUtility.SetDirty(info);
        }
    }

    /// <summary>老鼠 stub 依赖包是否已构建：编辑器 Play 读 StreamingAssets，
    /// 关卡集导出读 Assets/AssetBundles（二者任一侧存在即可注册）。</summary>
    private static bool RatHeistBundleFileExists(string bundleName)
    {
        if (string.IsNullOrEmpty(bundleName))
            return false;
        var lower = bundleName.ToLowerInvariant();
        var roots = new[]
        {
            System.IO.Path.Combine(Application.streamingAssetsPath, "Windows"),
            "Assets/AssetBundles",
        };
        for (int i = 0; i < roots.Length; i++)
        {
            if (System.IO.File.Exists(System.IO.Path.Combine(roots[i], bundleName)))
                return true;
            if (!string.Equals(bundleName, lower, StringComparison.Ordinal)
                && System.IO.File.Exists(System.IO.Path.Combine(roots[i], lower)))
                return true;
        }
        return false;
    }

    private static float StubFloatOr(Component c, string field, float fallback)
    {
        var v = GetStubField(c, field);
        return v is float ? (float)v : fallback;
    }

    private static bool StubBoolOr(Component c, string field, bool fallback)
    {
        var v = GetStubField(c, field);
        return v is bool ? (bool)v : fallback;
    }

    /// <summary>定位关卡集 stub 程序集（Stub_&lt;set&gt;）里的 CustomStub.RandomCrate。
    /// 程序集缺失返回 null —— LayoutEditor 本体零依赖。（公开：CustomStubAutoBake 复用）</summary>
    public static Type FindRandomCrateType(GameObject go)
    {
        return FindRandomCrateType(LevelSetOfScenePath(go.scene.path));
    }

    private static Type FindRandomCrateType(string setName)
    {
        return FindCustomStubType(setName, "RandomCrate");
    }

    /// <summary>关卡集 stub 程序集里的 CustomStub 类反射查找（FindRandomCrateType 的
    /// 泛化版）：TimedCookingSwitch / PushablePot / SwitchReenable / WorldMapDressing
    /// 等新组件统一走这里。程序集缺失返回 null（烘焙方负责发 CustomStubCopyRequested
    /// 钩子 + 写 tag 载体兜底，运行时自愈）。</summary>
    public static Type FindCustomStubType(GameObject go, string className)
    {
        return FindCustomStubType(LevelSetOfScenePath(go.scene.path), className);
    }

    // ------------------------------------------------ 管理器环境 rig 防护（2026-09-28）

    /// <summary>管理器环境 rig 根节点 id 缓存（懒建；场景切换/新建失效重建）。
    /// rig = PseudoPrefabManagerStub 引用的全部管理器物体（FlowManager/CheatManager/
    /// RatManager/...）所在层级树的根（如 CampaignGameEnvironment）——宿主管理器 rig，
    /// 与编辑器管理的 Design/Art/Chefs 根完全隔离（导出白名单也从不含它）。</summary>
    private static HashSet<int> s_managerRigRootIds;
    private static bool s_managerRigHooked;

    /// <summary>物体是否位于管理器环境 rig 内。用途：ApplyStub / 物品匹配的防误挂
    /// 守卫——历史事故（test_juice：CheatManager 被钉上盘堆组件、RatManager 被钉上
    /// 锅具组件，pseudoPrefabSO 全空）导致 Play 期 PseudoPrefabManager.Init 的
    /// ResetAllPseudoPrefabs 在 LoadAsset(null SO) NRE、整个初始化中断，其后全部
    /// 物品子物体未创建（CleanPlateStack.SetupAfterStartSynchronising 连锁 NRE）。</summary>
    public static bool IsUnderManagerEnvironment(Transform t)
    {
        if (t == null)
            return false;
        EnsureManagerRigRoots();
        if (s_managerRigRootIds.Count == 0)
            return false;
        var cur = t;
        while (cur != null)
        {
            if (s_managerRigRootIds.Contains(cur.GetInstanceID()))
                return true;
            cur = cur.parent;
        }
        return false;
    }

    private static void EnsureManagerRigRoots()
    {
        if (!s_managerRigHooked)
        {
            s_managerRigHooked = true;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (scene, mode) => s_managerRigRootIds = null;
        }
        if (s_managerRigRootIds != null)
            return;
        var ids = new HashSet<int>();
        try
        {
            foreach (var stub in UnityEngine.Object.FindObjectsOfType<PseudoPrefabManagerStub>())
            {
                if (stub == null) continue;
                AddRigRoot(ids, stub.transform);
                var fields = stub.GetType().GetFields(System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Instance);
                foreach (var f in fields)
                {
                    if (f.FieldType != typeof(GameObject)) continue;
                    var go = f.GetValue(stub) as GameObject;
                    if (go != null) AddRigRoot(ids, go.transform);
                }
            }
        }
        catch (Exception ex)
        {
            LayoutEditorLog.LogWarning("[LayoutEditor] 管理器 rig 根扫描失败（防护降级为不拦截）: " + ex.Message);
        }
        s_managerRigRootIds = ids;
    }

    private static void AddRigRoot(HashSet<int> ids, Transform t)
    {
        var root = t.root;
        if (root != null)
            ids.Add(root.GetInstanceID());
    }

    public static Type FindCustomStubType(string setName, string className)
    {
        if (string.IsNullOrEmpty(className))
            return null;
        // 统一单程序集重构后：所有 CustomStub 类型来自唯一母本程序集
        // WebCustomStubRuntime（不再有每集 Stub_<set>）。setName 参数保留仅为兼容
        // 旧调用签名，不再参与类型解析。
        const string asmName = "WebCustomStubRuntime";
        var full = "CustomStub." + className;

        var t = Type.GetType(full + ", " + asmName);
        if (t != null)
            return t;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (asm.GetName().Name != asmName)
                continue;
            t = asm.GetType(full, false);
            if (t != null)
                return t;
        }
        return null;
    }

    /// <summary>反射写 customStub 组件字段（组件类型来自关卡集程序集，编译期不可引用）。</summary>
    private static void SetStubField(Component c, string fieldName, object value)
    {
        if (c == null)
            return;
        var f = c.GetType().GetField(fieldName,
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        if (f == null)
            return;
        Undo.RecordObject(c, "Layout Editor CustomStub Field");
        f.SetValue(c, value);
        EditorUtility.SetDirty(c);
    }

    private static object GetStubField(Component c, string fieldName)
    {
        if (c == null)
            return null;
        var f = c.GetType().GetField(fieldName,
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        return f != null ? f.GetValue(c) : null;
    }

    /// <summary>写 tag 载体（SpecificPseudoPrefabTag.prefabTag）。customStub 的数据
    /// 双通道之一：组件为权威，tag 供程序集缺失时往返与运行时场景自愈还原。
    /// 单用途约定：一个对象只承载一种 customStub 标记（各类道具互斥）。
    /// fullReplace=true 时覆盖整串（含 null→写入）。</summary>
    /// <summary>停用开关的 0.35s 自动复位（组件 + tag 双清）。ButtonLink 联动源按钮的
    /// Disable/Reset 生命周期由 ButtonLogicRelay 按状态机统一投递（Run 离开 Reset /
    /// 互锁换手一升一降），SwitchReenable 的下降沿复位会把互锁按下侧 0.35s 后提前
    /// 拉回绿。返回是否有实际摘除（幂等）。</summary>
    public static bool DisarmSwitchReenable(GameObject go)
    {
        if (go == null) return false;
        bool touched = false;
        var reType = FindCustomStubType(go, "SwitchReenable");
        if (reType != null)
        {
            var reComp = go.GetComponent(reType);
            if (reComp != null)
            {
                Undo.DestroyObjectImmediate(reComp);
                touched = true;
            }
        }
        var tag = go.GetComponent<SpecificPseudoPrefabTag>();
        if (tag != null && !string.IsNullOrEmpty(tag.prefabTag) &&
            tag.prefabTag.StartsWith("SwitchReenable|", StringComparison.Ordinal))
        {
            ClearCustomStubTag(go, "SwitchReenable|");
            touched = true;
        }
        return touched;
    }

    /// <summary>编辑态预览：初始关闭（startEnabled=false）的开关 child 应用其
    /// SwitchCosmeticDecisions.m_inactiveMaterial（材质引用 bundle 自带，无需 SO
    /// 解析）。Play/真机开局外观由 CustomStub SwitchStartVisual 接管（宿主 Setup
    /// 会重设绿材质，组件随后覆盖）；本 pass 只服务 Unity 场景视图所见即所得，
    /// 在 ReloadPseudoAssetsFull（child 重建）之后调用。</summary>
    public static void ApplySwitchStartVisualsInActiveScene()
    {
        int applied = 0;
        foreach (var stub in UnityEngine.Object.FindObjectsOfType<PseudoPrefabSwitchStub>())
        {
            if (stub == null || stub.startEnabled) continue;
            var pseudo = stub.GetComponent<LevelEditor.PseudoPrefab>();
            var child = pseudo != null ? pseudo.childGameObject : null;
            if (child == null) continue;
            var cos = child.GetComponent<SwitchCosmeticDecisions>();
            if (cos == null || cos.m_buttonBit == null || cos.m_inactiveMaterial == null) continue;
            cos.m_buttonBit.sharedMaterial = cos.m_inactiveMaterial;
            applied++;
        }
        if (applied > 0)
            LayoutEditorLog.Log("switch start visual: " + applied +
                " 个初始关闭开关已应用关闭材质（编辑态预览）");
    }

    // ============ 开关 / 压力地板调色（CustomStub.SwitchTint helper） ============

    private class SwitchTintEntry
    {
        public string idleColor;
        public string pressedColor;
    }

    private static Dictionary<string, SwitchTintEntry> s_switchTintCache;
    private static string s_switchTintCacheScene;

    /** 场景重新导出/写回前调用：helper 可能已变化，缓存必须失效。 */
    public static void InvalidateSwitchTintCache()
    {
        s_switchTintCache = null;
        s_switchTintCacheScene = null;
    }

    private static Dictionary<string, SwitchTintEntry> SwitchTintCache()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
        if (s_switchTintCache != null && s_switchTintCacheScene == scene.path)
            return s_switchTintCache;

        s_switchTintCacheScene = scene.path;
        var dict = new Dictionary<string, SwitchTintEntry>(StringComparer.Ordinal);
        var rootT = LayoutEditorHierarchy.FindByPath(SwitchTintRootPath);
        if (rootT != null)
        {
            var type = FindCustomStubType(rootT.gameObject, "SwitchTint");
            foreach (Transform child in rootT)
            {
                var comp = type != null ? child.GetComponent(type) : null;
                string path = null, idle = null, pressed = null;
                if (comp != null)
                {
                    path = GetStubField(comp, "m_targetPath") as string;
                    idle = GetStubField(comp, "m_idleColor") as string;
                    pressed = GetStubField(comp, "m_pressedColor") as string;
                }
                if (string.IsNullOrEmpty(path))
                {
                    var tag = child.GetComponent<SpecificPseudoPrefabTag>();
                    if (tag == null
                        || !TryParseSwitchTintTag(tag.prefabTag, out path, out idle, out pressed))
                        continue;
                }
                if (string.IsNullOrEmpty(path))
                    continue;
                dict[path] = new SwitchTintEntry
                {
                    idleColor = idle,
                    pressedColor = pressed
                };
            }
        }
        s_switchTintCache = dict;
        return dict;
    }

    private static SwitchTintEntry GetSwitchTintEntry(GameObject go)
    {
        if (go == null)
            return null;
        var path = LayoutEditorHierarchy.GetHierarchyPath(go.transform);
        SwitchTintEntry entry;
        return SwitchTintCache().TryGetValue(path, out entry) ? entry : null;
    }

    /** 外观材质 SO 解析：DTO 为空/非法时回落 prefab 默认/标准材质，防止
    /// 宿主 LoadAsset<Material> 失败触发 DeInit/Init 重入。 */
    private static PseudoPrefabSO ResolveSwitchMaterialSO(GameObject go, string guid,
        string stubField, string defaultPath)
    {
        PseudoPrefabSO so = null;
        if (!string.IsNullOrEmpty(guid))
            so = LoadPseudoPrefabSO(guid);
        if (!LayoutEditorSwitchMaterialRepair.IsMaterialSO(so))
        {
            if (so != null)
                LayoutEditorLog.LogWarning("switch material: 忽略非材质 SO " + guid
                    + "（" + (go != null ? go.name : "?") + "），回落默认材质");
            so = LayoutEditorSwitchMaterialRepair.PrefabDefault(go, stubField);
        }
        if (!LayoutEditorSwitchMaterialRepair.IsMaterialSO(so))
            so = LayoutEditorSwitchMaterialRepair.DefaultFor(defaultPath);
        return so;
    }

    /** 外观导出：与 prefab 默认材质相同则导出空 guid（前端显示「— 默认 —」），
     *  避免把「默认外观」当成显式材质选择，也避免写回时产生无意义的 prefab 覆盖。 */
    private static string ExportSwitchMaterialGuid(GameObject go, PseudoPrefabSO so,
        string stubField, string defaultPath)
    {
        if (!LayoutEditorSwitchMaterialRepair.IsMaterialSO(so))
            return null;
        var prefabDefault = LayoutEditorSwitchMaterialRepair.PrefabDefault(go, stubField);
        if (prefabDefault == null)
            prefabDefault = LayoutEditorSwitchMaterialRepair.DefaultFor(defaultPath);
        if (prefabDefault != null && prefabDefault == so)
            return null;
        return AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(so));
    }

    private static void ApplyTintToSwitchDto(GameObject go, LayoutSwitchStubDto dto)
    {
        if (dto == null) return;
        var entry = GetSwitchTintEntry(go);
        if (entry == null) return;
        if (!string.IsNullOrEmpty(entry.idleColor)) dto.idleColor = entry.idleColor;
        if (!string.IsNullOrEmpty(entry.pressedColor)) dto.pressedColor = entry.pressedColor;
    }

    private static void ApplyTintToPressureDto(GameObject go, LayoutPressureSwitchStubDto dto)
    {
        if (dto == null) return;
        var entry = GetSwitchTintEntry(go);
        if (entry == null) return;
        if (!string.IsNullOrEmpty(entry.idleColor)) dto.idleColor = entry.idleColor;
        if (!string.IsNullOrEmpty(entry.pressedColor)) dto.pressedColor = entry.pressedColor;
    }

    private static string BuildSwitchTintTag(string path, string idleColor, string pressedColor)
    {
        return SwitchTintTagPrefix
            + "T:" + ButtonLinkBakery.EscTag(path ?? "")
            + "|I:" + ButtonLinkBakery.EscTag(idleColor ?? "")
            + "|P:" + ButtonLinkBakery.EscTag(pressedColor ?? "");
    }

    /** tag 字段解码（与 ButtonLinkBakery.EscTag / EntryPoint.UnescTag 对称）。 */
    private static string UnescapeTagText(string s)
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

    private static bool TryParseSwitchTintTag(string prefabTag,
        out string path, out string idleColor, out string pressedColor)
    {
        path = null;
        idleColor = null;
        pressedColor = null;
        if (string.IsNullOrEmpty(prefabTag)
            || !prefabTag.StartsWith(SwitchTintTagPrefix, StringComparison.Ordinal))
            return false;
        var parts = prefabTag.Split('|');
        for (int i = 1; i < parts.Length; i++)
        {
            var seg = parts[i];
            if (seg.StartsWith("T:", StringComparison.Ordinal)) path = UnescapeTagText(seg.Substring(2));
            else if (seg.StartsWith("I:", StringComparison.Ordinal)) idleColor = UnescapeTagText(seg.Substring(2));
            else if (seg.StartsWith("P:", StringComparison.Ordinal)) pressedColor = UnescapeTagText(seg.Substring(2));
        }
        return true;
    }

    /** helper 的目标路径：组件优先，组件缺失时回落 tag（Unity 未重编译时仍可往返）。 */
    private static string SwitchTintPathOf(Transform helper)
    {
        if (helper == null)
            return null;
        var type = FindCustomStubType(helper.gameObject, "SwitchTint");
        var comp = type != null ? helper.GetComponent(type) : null;
        if (comp != null)
        {
            var compPath = GetStubField(comp, "m_targetPath") as string;
            if (!string.IsNullOrEmpty(compPath))
                return compPath;
        }
        var tag = helper.GetComponent<SpecificPseudoPrefabTag>();
        string path, idle, pressed;
        if (tag != null && TryParseSwitchTintTag(tag.prefabTag, out path, out idle, out pressed))
            return path;
        return null;
    }

    /** 写回单个开关/压力地板的调色 helper（颜色都为空 = 删除残留 helper）。 */
    public static void ApplySwitchTint(GameObject go, string idleColor, string pressedColor)
    {
        if (go == null)
            return;
        var path = LayoutEditorHierarchy.GetHierarchyPath(go.transform);
        if (string.IsNullOrEmpty(path))
            return;

        var any = !string.IsNullOrEmpty(idleColor) || !string.IsNullOrEmpty(pressedColor);
        var helperName = SwitchTintHelperPrefix + ButtonLinkBakery.Hash8(path);
        Transform helper = null;
        var rootT = LayoutEditorHierarchy.FindByPath(SwitchTintRootPath);
        if (rootT != null)
            helper = rootT.Find(helperName);

        if (!any)
        {
            if (helper != null)
            {
                Undo.DestroyObjectImmediate(helper.gameObject);
                LayoutEditorLog.Log("switch tint: 清理 " + path);
            }
            return;
        }

        if (helper == null)
        {
            var root = LayoutEditorHierarchy.FindOrCreatePath(SwitchTintRootPath);
            if (root == null)
            {
                LayoutEditorLog.LogWarning("switch tint: 无法创建 helper 根 " + SwitchTintRootPath);
                return;
            }
            var goHelper = new GameObject(helperName);
            goHelper.transform.SetParent(root, false);
            Undo.RegisterCreatedObjectUndo(goHelper, "Layout Editor Switch Tint Helper");
            helper = goHelper.transform;
        }
        helper.localPosition = Vector3.zero;
        helper.localRotation = Quaternion.identity;
        helper.localScale = Vector3.one;

        SetCustomStubTag(helper.gameObject, BuildSwitchTintTag(path, idleColor, pressedColor));
        var type = FindCustomStubType(helper.gameObject, "SwitchTint");
        if (type == null)
        {
            LayoutEditorLog.LogWarning("switch tint: 找不到 CustomStub.SwitchTint"
                + "（WebCustomStubRuntime 未编译？）——tag 已写入，真机自愈仍可用；编辑器预览/Play 暂不生效");
            return;
        }
        var comp = helper.gameObject.GetComponent(type);
        if (comp == null)
            comp = Undo.AddComponent(helper.gameObject, type);
        else
            Undo.RecordObject(comp, "Layout Editor Switch Tint");
        SetStubField(comp, "m_targetPath", path);
        SetStubField(comp, "m_idleColor", idleColor ?? "");
        SetStubField(comp, "m_pressedColor", pressedColor ?? "");
        var behaviour = comp as Behaviour;
        if (behaviour != null && !behaviour.enabled)
            behaviour.enabled = true;
        EditorUtility.SetDirty(comp);
        var refresh = type.GetMethod("Refresh", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        if (refresh != null)
        {
            try { refresh.Invoke(comp, null); }
            catch (Exception ex) { LayoutEditorLog.LogWarning("switch tint: Refresh 失败 " + ex.Message); }
        }
    }

    /** 全量写回收尾：删除不在 livePaths 里的调色 helper（物品删除/改路径/清色调）。 */
    public static void CleanupSwitchTintHelpers(HashSet<string> livePaths)
    {
        var rootT = LayoutEditorHierarchy.FindByPath(SwitchTintRootPath);
        if (rootT == null)
            return;
        var remove = new List<GameObject>();
        foreach (Transform child in rootT)
        {
            var path = SwitchTintPathOf(child);
            if (string.IsNullOrEmpty(path)
                || livePaths == null
                || !livePaths.Contains(path))
                remove.Add(child.gameObject);
        }
        for (int i = 0; i < remove.Count; i++)
            Undo.DestroyObjectImmediate(remove[i]);
        if (remove.Count > 0)
            LayoutEditorLog.Log("switch tint: 清理 " + remove.Count + " 个孤儿 helper");
        if (rootT != null && rootT.childCount == 0)
            Undo.DestroyObjectImmediate(rootT.gameObject);
    }

    /** 莲花压力地板识别（wrapper 名 / PseudoPrefabSO.prefabName / 原生 prefabTag）。 */
    public static bool IsLotusPressureSwitchWrapper(GameObject go, LayoutItemDto item)
    {
        if (item != null && !string.IsNullOrEmpty(item.prefabAssetPath))
        {
            var id = System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath);
            if (!string.IsNullOrEmpty(id)
                && id.StartsWith("dlc13_lotuspressureswitch", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        if (go == null)
            return false;
        var stub = go.GetComponent<PseudoPrefabStub>();
        var so = stub != null ? stub.pseudoPrefabSO : null;
        if (so != null && !string.IsNullOrEmpty(so.prefabName)
            && so.prefabName.StartsWith("dlc13_lotuspressureswitch", StringComparison.OrdinalIgnoreCase))
            return true;
        var tag = go.GetComponent<SpecificPseudoPrefabTag>();
        return tag != null && !string.IsNullOrEmpty(tag.prefabTag)
            && tag.prefabTag.StartsWith("dlc13_lotuspressureswitch", StringComparison.OrdinalIgnoreCase);
    }

    private static void SetCustomStubTag(GameObject go, string tagValue)
    {
        if (go == null || string.IsNullOrEmpty(tagValue))
            return;
        // 2026-11-12：由「单对象单 tag」升级为「单对象单【前缀】多 tag」——
        // 火锅灶台同时承载 TriggerOnChild（原版 prefab 自带）与 TimedSwitch|
        // （web 定时开关），旧版 GetComponent 取首个会把前者整串覆盖掉。
        int bar = tagValue.IndexOf('|');
        string prefix = bar >= 0 ? tagValue.Substring(0, bar + 1) : tagValue;
        var all = go.GetComponents<SpecificPseudoPrefabTag>();
        SpecificPseudoPrefabTag tag = null;
        SpecificPseudoPrefabTag empty = null;
        for (int i = 0; i < all.Length; i++)
        {
            var t = all[i];
            if (t == null)
                continue;
            if (!string.IsNullOrEmpty(t.prefabTag)
                && t.prefabTag.StartsWith(prefix, StringComparison.Ordinal))
            {
                tag = t;
                break;
            }
            if (empty == null && string.IsNullOrEmpty(t.prefabTag))
                empty = t;
        }
        if (tag == null)
            tag = empty;
        if (tag == null)
        {
            tag = Undo.AddComponent<SpecificPseudoPrefabTag>(go);
        }
        else
        {
            Undo.RecordObject(tag, "Layout Editor CustomStub Tag");
        }
        tag.prefabTag = tagValue;
        EditorUtility.SetDirty(tag);
    }

    /// <summary>清除 customStub tag 载体（值匹配任意前缀开头即清空整串）。
    /// prefix 为空则清空任何非 RandomCrate 标记。2026-11-12 起按前缀逐组件清除，
    /// 不再触碰同对象上的其它前缀 tag（火锅灶台 TriggerOnChild + TimedSwitch|）。</summary>
    private static void ClearCustomStubTag(GameObject go, string prefix)
    {
        if (go == null)
            return;
        var all = go.GetComponents<SpecificPseudoPrefabTag>();
        for (int i = 0; i < all.Length; i++)
        {
            var tag = all[i];
            if (tag == null || string.IsNullOrEmpty(tag.prefabTag))
                continue;
            if (tag.prefabTag.StartsWith("RandomCrate|", StringComparison.Ordinal))
                continue; // 随机箱载体不属于本流程，保留
            if (string.IsNullOrEmpty(prefix) || tag.prefabTag.StartsWith(prefix, StringComparison.Ordinal))
            {
                Undo.RecordObject(tag, "Layout Editor CustomStub Tag Clear");
                tag.prefabTag = "";
                EditorUtility.SetDirty(tag);
            }
        }
    }

    /// <summary>相机出发点偏移 tag：CameraOffset|&lt;x&gt;,&lt;z&gt;（invariant 浮点 =
    /// 相机根节点摆放位世界 XZ，tag payload 即真机权威通道）。写回相机位置
    /// （positionEdited 且 X/Z 实际变化）时由 SceneLayoutApplier.ApplyCameraInfo 调用。
    /// tag 存在 ⟺ 该图配置了相机偏移 ⟺ 导出携带 runtime（CustomStubTagPrefixes
    /// 前缀表）⟺ 真机场景自愈按需安装相机补丁；无 tag 的图零影响。</summary>
    public static void SetCameraOffsetTag(GameObject rigRoot, float x, float z)
    {
        if (rigRoot == null)
            return;
        SetCustomStubTag(rigRoot, "CameraOffset|"
            + x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ","
            + z.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>清除相机偏移 tag（仅当当前值确为 CameraOffset| 前缀）。</summary>
    public static void ClearCameraOffsetTag(GameObject rigRoot)
    {
        ClearCustomStubTag(rigRoot, "CameraOffset|");
    }

    /// <summary>多镜头分屏 tag：SplitScreen|2|C0:ox,oy,oz,fov,size,vis|C1:...
    /// （优先 Camera 子物体，避免与根节点 CameraOffset| 共用同一个 tag 字符串）。
    /// offset 相对玩家位置（玩家 + offset*size = 相机初始位），fov<=0 沿用主相机。
    /// 存在 ⟺ 分屏模式开启；分屏时运行时屏蔽原版镜头并忽略 CameraOffset|。
    /// 写回由 SceneLayoutApplier.ApplyCameraInfo 调用。</summary>
    public const string SplitScreenTagPrefix = "SplitScreen|";

    public static void SetSplitScreenTag(GameObject go)
    {
        SetSplitScreenTag(go, null);
    }

    public static void SetSplitScreenTag(GameObject go, SplitScreenCameraDto[] cameras)
    {
        if (go == null)
            return;
        var sb = new StringBuilder(SplitScreenTagPrefix + "2");
        for (int i = 0; i < 4; i++)
        {
            var c = cameras != null && i < cameras.Length ? cameras[i] : null;
            var off = c != null && c.offset != null ? c.offset : null;
            var fov = c != null ? c.fieldOfView : 0f;
            var size = c != null && c.size > 0f ? c.size : 1f;
            var vis = c == null || c.visible;
            sb.Append("|C").Append(i).Append(':')
                .Append(Flt(off != null ? off.x : 0f)).Append(',')
                .Append(Flt(off != null ? off.y : 0f)).Append(',')
                .Append(Flt(off != null ? off.z : 0f)).Append(',')
                .Append(Flt(fov)).Append(',')
                .Append(Flt(size)).Append(',')
                .Append(vis ? "1" : "0");
        }
        SetCustomStubTag(go, sb.ToString());
    }

    private static string Flt(float v)
    {
        return v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>清除多镜头分屏 tag（仅当当前值确为 SplitScreen| 前缀）。</summary>
    public static void ClearSplitScreenTag(GameObject go)
    {
        ClearCustomStubTag(go, SplitScreenTagPrefix);
    }

    public static bool HasSplitScreenTag(GameObject go)
    {
        return !string.IsNullOrEmpty(GetSplitScreenTagValue(go));
    }

    /// <summary>取 SplitScreen| 载体 tag 原始字符串；无则 null。</summary>
    public static string GetSplitScreenTagValue(GameObject go)
    {
        if (go == null)
            return null;
        var tag = go.GetComponent<SpecificPseudoPrefabTag>();
        if (tag == null || string.IsNullOrEmpty(tag.prefabTag))
            return null;
        return tag.prefabTag.StartsWith(SplitScreenTagPrefix, StringComparison.Ordinal)
            ? tag.prefabTag
            : null;
    }

    /// <summary>解析 SplitScreen tag 的每镜头参考（固定返回 4 项）。兼容旧版
    /// 的 S:&lt;size,...&gt;：无 C 段时只带 size，offset 留空由前端/运行时补默认。</summary>
    public static SplitScreenCameraDto[] ParseSplitScreenCameras(string tagValue)
    {
        var cameras = new SplitScreenCameraDto[4];
        for (int i = 0; i < cameras.Length; i++)
        {
            cameras[i] = new SplitScreenCameraDto
            {
                visible = true,
                offset = null,
                fieldOfView = 0f,
                size = 1f
            };
        }
        if (string.IsNullOrEmpty(tagValue))
            return cameras;

        var parts = tagValue.Split('|');
        // v2 起 C 段 offset 是“相对主机位单目标默认跟随”的额外偏移；
        // 旧 v1 的 C offset 是主相机相对玩家平均位置的基准位，不能直接叠加，
        // 否则会双倍偏移导致相机飞走/黑屏——v1 一律按 0 额外偏移迁移。
        var version = parts.Length > 1 ? parts[1] : "1";
        var useOffset = version == "2";
        var sawC = false;
        for (int p = 0; p < parts.Length; p++)
        {
            var part = parts[p];
            if (!string.IsNullOrEmpty(part) && part.Length > 3 && part[0] == 'C'
                && part[1] >= '0' && part[1] <= '3' && part[2] == ':')
            {
                int idx = part[1] - '0';
                var vals = part.Substring(3).Split(',');
                var c = cameras[idx];
                if (vals.Length >= 5)
                {
                    if (useOffset)
                    {
                        c.offset = new LayoutVector3
                        {
                            x = FltAt(vals, 0),
                            y = FltAt(vals, 1),
                            z = FltAt(vals, 2)
                        };
                    }
                    c.fieldOfView = FltAt(vals, 3);
                    c.size = Mathf.Clamp(FltAt(vals, 4), 0.25f, 4f);
                    c.visible = vals.Length < 6 || vals[5] != "0";
                }
                sawC = true;
            }
        }
        if (sawC)
            return cameras;

        // 旧格式：SplitScreen|1|S:1,1.2,0.8,1
        for (int p = 0; p < parts.Length; p++)
        {
            var part = parts[p];
            if (string.IsNullOrEmpty(part) || part[0] != 'S' || part.Length < 3 || part[1] != ':')
                continue;
            var vals = part.Substring(2).Split(',');
            for (int i = 0; i < cameras.Length && i < vals.Length; i++)
            {
                float v;
                if (float.TryParse(vals[i], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out v))
                    cameras[i].size = Mathf.Clamp(v, 0.25f, 4f);
            }
            break;
        }
        return cameras;
    }

    private static float FltAt(string[] vals, int i)
    {
        if (vals == null || i < 0 || i >= vals.Length)
            return 0f;
        float v;
        return float.TryParse(vals[i], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0f;
    }

    /// <summary>随机箱需要但关卡集尚无 stub 程序集时发起（参数 = 关卡集名）。
    /// 解耦钩子：CustomStubAutoBake 订阅并自动拷贝母本+编译+补烘焙；无订阅者仅告警。</summary>
    public static Action<string> CustomStubCopyRequested;

    /// <summary>tag 载体浮点序列化（invariant，自愈解析端同约定）。</summary>
    private static string onSecondsString(float v)
    {
        return v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    // ============ 锅具时间参数（CustomStub.UtensilTimingConfig 双通道） ============

    /// <summary>写回：按 DTO 烘焙 UtensilTimingConfig 组件（权威）+ "UtensilTiming|" tag
    /// （自愈）。DTO 全 0 = 清理残留（防污染守卫，防历史/误配散播到非锅具物体）。
    /// 组件类型在关卡集程序集（Stub_&lt;set&gt;），反射读写（TimedCookingSwitch 同款）。</summary>
    private static void ApplyUtensilTiming(GameObject go, LayoutCookingUtensilStubDto dto)
    {
        if (go == null || dto == null)
            return;
        float cook = dto.cookTime > 0f ? dto.cookTime : 0f;
        float burn = dto.burnTime > 0f ? dto.burnTime : 0f;
        float mix = dto.mixTime > 0f ? dto.mixTime : 0f;
        float over = dto.overMixTime > 0f ? dto.overMixTime : 0f;
        bool hasAny = cook > 0f || burn > 0f || mix > 0f || over > 0f;
        var type = FindCustomStubType(go, "UtensilTimingConfig");
        var comp = type != null ? go.GetComponent(type) : null;
        if (hasAny)
        {
            if (type == null)
            {
                LayoutEditorLog.LogWarning("[LayoutEditor] 关卡集缺 stub 程序集，锅具时间参数仅写入 tag 载体: " + go.name);
                var setName = LevelSetOfScenePath(go.scene.path);
                if (!string.IsNullOrEmpty(setName) && CustomStubCopyRequested != null)
                    CustomStubCopyRequested(setName);
            }
            else
            {
                if (comp == null)
                    comp = Undo.AddComponent(go, type);
                SetStubField(comp, "m_cookTime", cook);
                SetStubField(comp, "m_burnTime", burn);
                SetStubField(comp, "m_mixTime", mix);
                SetStubField(comp, "m_overMixTime", over);
            }
            SetCustomStubTag(go, "UtensilTiming|"
                + onSecondsString(cook) + ","
                + onSecondsString(burn) + ","
                + onSecondsString(mix) + ","
                + onSecondsString(over));
        }
        else
        {
            if (comp != null)
                Undo.DestroyObjectImmediate(comp);
            ClearCustomStubTag(go, "UtensilTiming|");
        }
    }

    /// <summary>导出：读 UtensilTimingConfig 组件（>0 才写 DTO；0 = 未配置 = prefab 默认）。</summary>
    private static void ExportUtensilTiming(GameObject go, LayoutCookingUtensilStubDto udto)
    {
        var type = FindCustomStubType(go, "UtensilTimingConfig");
        if (type == null)
            return;
        var comp = go.GetComponent(type);
        if (comp == null)
            return;
        float cook = StubFloat(GetStubField(comp, "m_cookTime"));
        float burn = StubFloat(GetStubField(comp, "m_burnTime"));
        float mix = StubFloat(GetStubField(comp, "m_mixTime"));
        float over = StubFloat(GetStubField(comp, "m_overMixTime"));
        if (cook > 0f) udto.cookTime = cook;
        if (burn > 0f) udto.burnTime = burn;
        if (mix > 0f) udto.mixTime = mix;
        if (over > 0f) udto.overMixTime = over;
    }

    private static float StubFloat(object raw)
    {
        return raw is float ? (float)raw : 0f;
    }

    // 预检与实际补挂共用筛选条件。PrepareSceneForWrite 会销毁预览，之后仍须重新查找对象。
    internal static bool NeedsAutoRebakeInActiveScene()
    {
        return ProcessRandomCratesInActiveScene(true) > 0 || ProcessExitOnlyPortalsInActiveScene(true) > 0;
    }

    /// <summary>域重载后（如 stub 程序集编译完成）自动补烘焙活动场景里的随机箱：
    /// 找到数据载体（tag 前缀 + soArray）但组件缺失、且程序集现已可用的对象，
    /// 从载体烘焙组件。返回补烘焙数量（>0 时调用方应保存场景）。</summary>
    public static int RebakeRandomCratesInActiveScene()
    {
        return ProcessRandomCratesInActiveScene(false);
    }

    private static int ProcessRandomCratesInActiveScene(bool checkOnly)
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var setName = LevelSetOfScenePath(scene.path);
        var type = FindRandomCrateType(setName);
        if (type == null)
            return 0;

        var baked = 0;
        foreach (var tag in UnityEngine.Object.FindObjectsOfType<SpecificPseudoPrefabTag>())
        {
            if (tag == null || tag.gameObject.scene != scene || string.IsNullOrEmpty(tag.prefabTag) ||
                !tag.prefabTag.StartsWith(RandomCrateTagPrefix, StringComparison.Ordinal))
                continue;
            var soArray = tag.gameObject.GetComponent<PseudoPrefabSOArray>();
            if (soArray == null || soArray.pseudoPrefabSOs == null || soArray.pseudoPrefabSOs.Length == 0)
                continue;
            var comp = tag.gameObject.GetComponent(type);
            if (comp != null)
                continue;
            if (checkOnly)
                return 1;

            comp = Undo.AddComponent(tag.gameObject, type);
            string iconGuid;
            float airWeight;
            SetRandomCrateField(comp, "m_itemSOs", soArray.pseudoPrefabSOs);
            SetRandomCrateField(comp, "m_weights",
                ParseRandomCrateWeights(tag.prefabTag, soArray.pseudoPrefabSOs.Length, out iconGuid, out airWeight));
            SetRandomCrateField(comp, "m_airWeight", airWeight);
            SetRandomCrateField(comp, "m_questionMarkTexture",
                LoadQuestionMarkTexture(iconGuid));
            EditorUtility.SetDirty(comp);
            baked++;
        }
        return baked;
    }

    private static object RandomCrateField(Component comp, string fieldName)
    {
        if (comp == null)
            return null;
        var f = comp.GetType().GetField(fieldName);
        return f != null ? f.GetValue(comp) : null;
    }

    /// <summary>域重载后补烘焙「仅作为出口」的传送门：tag 载体在而组件缺失
    /// （写回时运行时程序集尚未编译出来的时序）→ 按 tag 补挂组件。
    /// 返回补挂数量。RandomCrate 补烘焙的同款兜底。</summary>
    public static int RebakeTeleportalExitOnlyInActiveScene()
    {
        return ProcessExitOnlyPortalsInActiveScene(false);
    }

    private static int ProcessExitOnlyPortalsInActiveScene(bool checkOnly)
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var type = FindCustomStubType(LevelSetOfScenePath(scene.path), "TeleportalExitOnly");
        if (type == null)
            return 0;

        var baked = 0;
        foreach (var tag in UnityEngine.Object.FindObjectsOfType<SpecificPseudoPrefabTag>())
        {
            if (tag == null || tag.gameObject.scene != scene || string.IsNullOrEmpty(tag.prefabTag) ||
                !tag.prefabTag.StartsWith(TeleportalExitOnlyTagPrefix, StringComparison.Ordinal))
                continue;
            if (tag.gameObject.GetComponent(type) != null)
                continue;
            if (checkOnly)
                return 1;
            var comp = Undo.AddComponent(tag.gameObject, type);
            var payload = tag.prefabTag.Substring(TeleportalExitOnlyTagPrefix.Length).Trim();
            SetStubField(comp, "m_enabled", payload != "0");
            EditorUtility.SetDirty(comp);
            baked++;
        }
        return baked;
    }

    private static void SetRandomCrateField(Component comp, string fieldName, object value)
    {
        if (comp == null)
            return;
        var f = comp.GetType().GetField(fieldName);
        if (f != null)
            f.SetValue(comp, value);
    }

    /// <summary>导出打包时对当前场景所有 web CustomStub 道具「组件 → tag」重写：从组件
    /// 当前字段重算并写入最新格式 tag（覆盖旧格式/补齐缺失），保证 loader 场景自愈可靠。
    ///
    /// 覆盖 9 类：
    ///  - RandomCrate：走 RebakeRandomCratesInActiveScene 确保组件/tag 就位（tag 内嵌
    ///    iconGuid 无法从 Texture2D 反查，故保留既有 tag，只补组件——组件为权威）；
    ///  - TimedSwitch / PushablePot / SwitchReenable / WorldMapDressing / UtensilTiming /
    ///    TravelatorReverse / TeleportalExitOnly / CameraOffset：组件字段完全决定 tag，直接重写。
    /// 返回重写的 tag 数（含 RandomCrate 补烘焙数）。</summary>
    public static int RefreshStubTagsInActiveScene()
    {
        var rewritten = 0;
        // RandomCrate：组件为权威，tag 保留（含 iconGuid）；补齐缺失组件。
        rewritten += RebakeRandomCratesInActiveScene();

        foreach (var tag in UnityEngine.Object.FindObjectsOfType<SpecificPseudoPrefabTag>())
        {
            if (tag == null || string.IsNullOrEmpty(tag.prefabTag))
                continue;
            var go = tag.gameObject;
            var prefab = tag.prefabTag;

            if (prefab.StartsWith("TimedSwitch|", StringComparison.Ordinal))
            {
                var c = FindComp(go, "TimedCookingSwitch");
                if (c == null) continue;
                var t = "TimedSwitch|"
                    + (StubBool(c, "m_enabled") ? "1" : "0") + ","
                    + StubFloatStr(c, "m_onSeconds", 30f) + ","
                    + StubFloatStr(c, "m_offSeconds", 30f) + ","
                    + (StubBool(c, "m_startOn") ? "1" : "0");
                if (t != prefab) { SetCustomStubTag(go, t); rewritten++; }
            }
            else if (prefab.StartsWith("TravelatorReverse|", StringComparison.Ordinal))
            {
                var c = FindComp(go, "TravelatorReverser");
                if (c == null) continue;
                var t = "TravelatorReverse|"
                    + (StubBool(c, "m_enabled") ? "1" : "0") + ","
                    + StubFloatStr(c, "m_forwardSeconds", 10f) + ","
                    + StubFloatStr(c, "m_backwardSeconds", 10f) + ","
                    + (StubBool(c, "m_startReversed") ? "1" : "0") + ","
                    + StubFloatStr(c, "m_turnAngle", 180f);
                if (t != prefab) { SetCustomStubTag(go, t); rewritten++; }
            }
            else if (prefab.StartsWith("SwitchReenable|", StringComparison.Ordinal))
            {
                var c = FindComp(go, "SwitchReenable");
                if (c == null) continue;
                var t = "SwitchReenable|" + StubFloatStr(c, "m_resetDelay", 0.35f);
                if (t != prefab) { SetCustomStubTag(go, t); rewritten++; }
            }
            else if (prefab.StartsWith(SwitchTintTagPrefix, StringComparison.Ordinal))
            {
                var c = FindComp(go, "SwitchTint");
                if (c == null) continue;
                var t = BuildSwitchTintTag(
                    GetStubField(c, "m_targetPath") as string,
                    GetStubField(c, "m_idleColor") as string,
                    GetStubField(c, "m_pressedColor") as string);
                if (t != prefab) { SetCustomStubTag(go, t); rewritten++; }
            }
            else if (prefab.StartsWith("UtensilTiming|", StringComparison.Ordinal))
            {
                var c = FindComp(go, "UtensilTimingConfig");
                if (c == null) continue;
                var t = "UtensilTiming|"
                    + StubFloatStr(c, "m_cookTime", 0f) + ","
                    + StubFloatStr(c, "m_burnTime", 0f) + ","
                    + StubFloatStr(c, "m_mixTime", 0f) + ","
                    + StubFloatStr(c, "m_overMixTime", 0f);
                if (t != prefab) { SetCustomStubTag(go, t); rewritten++; }
            }
            else if (prefab.StartsWith(SplitScreenTagPrefix, StringComparison.Ordinal))
            {
                // 仅补最简格式；SplitScreen|2|C0:...|C1:... 的 payload 必须保留（每镜头参考）。
                if (prefab == SplitScreenTagPrefix)
                {
                    SetCustomStubTag(go, SplitScreenTagPrefix + "2");
                    rewritten++;
                }
            }
            else if (prefab.StartsWith("WorldMapDressing|", StringComparison.Ordinal))
            {
                // 无 payload，格式固定；仅在与规范不一致时归一化。
                if (prefab != "WorldMapDressing|") { SetCustomStubTag(go, "WorldMapDressing|"); rewritten++; }
            }
            else if (prefab.StartsWith(TeleportalExitOnlyTagPrefix, StringComparison.Ordinal))
            {
                var c = FindComp(go, "TeleportalExitOnly");
                if (c == null) continue;
                var t = TeleportalExitOnlyTagPrefix + (StubBool(c, "m_enabled") ? "1" : "0");
                if (t != prefab) { SetCustomStubTag(go, t); rewritten++; }
            }
            else if (prefab.StartsWith(RatHeistTagPrefix, StringComparison.Ordinal))
            {
                var c = FindComp(go, "RatHeist");
                if (c == null) continue;
                var t = RatHeistTagPrefix
                    + StubFloatStr(c, "m_interval", 20f) + ","
                    + StubFloatStr(c, "m_radius", 0f) + ","
                    + StubFloatStr(c, "m_speed", 1f) + ","
                    + (GetStubField(c, "m_skin") as string ?? "retro") + ","
                    + (StubBool(c, "m_stealRaw") ? "1" : "0") + ","
                    + (StubBool(c, "m_stealPlated") ? "1" : "0") + ","
                    + (StubBool(c, "m_stealUtensil") ? "1" : "0");
                if (t != prefab) { SetCustomStubTag(go, t); rewritten++; }
            }
            else if (prefab.StartsWith("ConveyorDirectionSync|", StringComparison.Ordinal))
            {
                var c = FindComp(go, "ConveyorDirectionSync");
                if (c == null) continue;
                if (prefab != "ConveyorDirectionSync|")
                {
                    SetCustomStubTag(go, "ConveyorDirectionSync|");
                    rewritten++;
                }
            }
            else if (prefab.StartsWith("ConveyorServe|", StringComparison.Ordinal))
            {
                var c = FindComp(go, "ConveyorServe");
                if (c == null) continue;
                bool dir = FindComp(go, "ConveyorDirectionSync") != null
                    || prefab.StartsWith("ConveyorServe|dir", StringComparison.Ordinal);
                var t = dir ? "ConveyorServe|dir" : "ConveyorServe|";
                if (prefab != t) { SetCustomStubTag(go, t); rewritten++; }
            }
            else if (prefab.StartsWith("Kettle|", StringComparison.Ordinal))
            {
                // 无 payload；仅在与规范不一致时归一化（组件为权威，配置不进 tag）。
                if (prefab != "Kettle|") { SetCustomStubTag(go, "Kettle|"); rewritten++; }
            }
            else if (prefab.StartsWith("RandomTrigger|", StringComparison.Ordinal))
            {
                // 组件为权威（候选含嵌套参数 spec），整串重算；Inspector 手改后
                // tag 漂移由本分支捕捉（内部比对，仅变化时写）。
                if (RandomTriggerBakery.RefreshTagFromComponent(go))
                    rewritten++;
            }
            else if (prefab.StartsWith(OrderSeqTagPrefix, StringComparison.Ordinal))
            {
                // 订单顺序（4.0.0.18（原 4.7.0））：组件为权威（全标量字段），整串重算。
                var c = FindComp(go, "OrderSequenceSettings");
                if (c == null) continue;
                var end = GetStubField(c, "m_endBehavior") as string;
                var t = LayoutEditorOrderSequenceBake.BuildTag(
                    string.IsNullOrEmpty(end) ? "loop" : end,
                    GetStubField(c, "m_groupModes") as int[],
                    GetStubField(c, "m_groupSizes") as int[],
                    GetStubField(c, "m_groupBatches") as int[],
                    GetStubField(c, "m_recipeUids") as int[]);
                if (t != prefab) { SetCustomStubTag(go, t); rewritten++; }
            }
            // PushablePot| / CameraOffset|：payload 来自 soArray/摆放位（非组件字段），
            // 写回时已按最新格式烘焙，导出期不重算（避免误伤结构性数据）。
        }
        return rewritten;
    }

    /// <summary>判断当前传送带是否为 commonW5 的「可上菜传送带站」。
    ///  能力由 prefab 决定（不新增 DTO 字段），prefab 名或 SO 名任一命中即可。</summary>
    private static bool IsServeConveyorPrefab(GameObject go, string assetPath)
    {
        if (!string.IsNullOrEmpty(assetPath))
        {
            var path = assetPath.Replace('\\', '/');
            var name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (string.Equals(name, "web_conveyor_station_serve", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        var stub = go != null ? go.GetComponent<PseudoPrefabStub>() : null;
        var so = stub != null ? stub.pseudoPrefabSO : null;
        return so != null && string.Equals(so.name, "web_conveyor_station_serve_SO", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>可上菜传送带：写 CustomStub.ConveyorServe 组件 + 单 tag 载体。
    ///  tag 格式 ConveyorServe| 或 ConveyorServe|dir（与方向切换按钮联动共用
    ///  一个 tag，遵守「一个物体一个 stub tag」约束）。</summary>
    private static void ApplyConveyorServe(GameObject go, bool serve, bool dirSync)
    {
        var type = FindCustomStubType(go, "ConveyorServe");
        var comp = type != null ? go.GetComponent(type) : null;
        if (!serve)
        {
            if (comp != null) Undo.DestroyObjectImmediate(comp);
            if (HasCustomStubTag(go, "ConveyorServe|")) ClearCustomStubTag(go, "ConveyorServe|");
            return;
        }

        bool dir = dirSync
            || HasCustomStubTag(go, "ConveyorDirectionSync|")
            || FindCustomStubType(go, "ConveyorDirectionSync") != null;

        if (type == null)
        {
            LayoutEditorLog.LogWarning("[LayoutEditor] 关卡集缺 stub 程序集，可上菜传送带仅写入 tag 载体: " + go.name);
            var setName = LevelSetOfScenePath(go.scene.path);
            if (!string.IsNullOrEmpty(setName) && CustomStubCopyRequested != null)
                CustomStubCopyRequested(setName);
        }
        else
        {
            if (comp == null) comp = Undo.AddComponent(go, type);
            SetStubField(comp, "m_enabled", true);
        }
        SetCustomStubTag(go, dir ? "ConveyorServe|dir" : "ConveyorServe|");
    }

    private static void ApplyConveyorDirectionSync(GameObject go, bool enabled)
    {
        var type = FindCustomStubType(go, "ConveyorDirectionSync");
        var comp = type != null ? go.GetComponent(type) : null;
        if (enabled)
        {
            if (type == null)
            {
                LayoutEditorLog.LogWarning("[LayoutEditor] 关卡集缺 stub 程序集，传送带方向同步仅写入 tag 载体: " + go.name);
                var setName = LevelSetOfScenePath(go.scene.path);
                if (!string.IsNullOrEmpty(setName) && CustomStubCopyRequested != null)
                    CustomStubCopyRequested(setName);
            }
            else
            {
                if (comp == null) comp = Undo.AddComponent(go, type);
                SetStubField(comp, "m_enabled", true);
            }
            SetCustomStubTag(go, "ConveyorDirectionSync|");
        }
        else
        {
            if (comp != null) Undo.DestroyObjectImmediate(comp);
            ClearCustomStubTag(go, "ConveyorDirectionSync|");
        }
    }

    private static Component FindChildComponent(GameObject root, string typeName)
    {
        if (root == null)
            return null;
        var direct = root.GetComponent(typeName);
        if (direct != null)
            return direct;
        foreach (var component in root.GetComponentsInChildren<Component>(true))
        {
            if (component != null && component.GetType().Name == typeName)
                return component;
        }
        return null;
    }

    private static bool HasCustomStubTag(GameObject go, string prefix)
    {
        if (go == null)
            return false;
        var all = go.GetComponents<SpecificPseudoPrefabTag>();
        for (int i = 0; i < all.Length; i++)
        {
            var tag = all[i];
            if (tag != null && !string.IsNullOrEmpty(tag.prefabTag)
                && tag.prefabTag.StartsWith(prefix, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static Component FindComp(GameObject go, string className)
    {
        var type = FindCustomStubType(go, className);
        if (type == null)
            return null;
        return go.GetComponent(type);
    }

    private static bool StubBool(Component c, string field)
    {
        var v = GetStubField(c, field);
        return v is bool && (bool)v;
    }

    private static string StubFloatStr(Component c, string field, float fallback)
    {
        var v = GetStubField(c, field);
        var f = v is float ? (float)v : fallback;
        return f.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }
}
