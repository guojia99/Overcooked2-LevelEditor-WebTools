using System.Collections.Generic;

public static class LayoutEditorCatalogLookup
{
    public const float GridCellSize = 1.2f;

    private static readonly Dictionary<string, LayoutFootprint> Footprints = new Dictionary<string, LayoutFootprint>
    {
        { "ServingStation", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        { "Service_Window", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        { "Service_Window_Super", new LayoutFootprint { cellsX = 4, cellsZ = 2 } },
        { "gate", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        // 所有水槽 2×1（含洗茶杯水槽 / 洗杯槽 / 各 DLC 水槽）
        { "Sink", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        { "SinkMug", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        { "SinkTray", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        // 上游 common04 自定义模板
        { "custom_counter", new LayoutFootprint { cellsX = 1, cellsZ = 1 } },
        { "custom_counter_chopping", new LayoutFootprint { cellsX = 1, cellsZ = 1 } },
        { "custom_counter_sink", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        { "custom_utensil_plate", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "custom_utensil_tray", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "custom_utensil_clean_plate_stack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "web_teacup", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "web_teacup_stack_clean", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "web_teacup_dirty", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "web_teacup_stack_dirty", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        // 洗茶杯水槽 2×1（commonW5/prefabs/counters/）；茶杯回收台 1×1 默认
        { "web_sink_teacup", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        { "custom_utensil_dirty_plate", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "custom_utensil_dirty_plate_stack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "custom_utensil_clean_tray_stack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "custom_utensil_dirty_tray", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "custom_utensil_dirty_tray_stack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "custom_counter_ingredient_splitter", new LayoutFootprint { cellsX = 1, cellsZ = 1 } },
        { "Pushable_Object", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        { "SinkGlass", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        { "workstation_sink_mug_01_wood", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        { "dlc09_workstation_sink_mug_01_wood", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        // 脏茶杯台（茶杯回收台）：1×1 工作台
        { "workstation_mug_return", new LayoutFootprint { cellsX = 1, cellsZ = 1 } },
        { "dlc09_workstation_mug_return_winter", new LayoutFootprint { cellsX = 1, cellsZ = 1 } },
        { "dlc13_workstation_sink_01_wood", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        { "workstation_sink_01_summer", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        // 洗餐盘水槽（DLC8 马戏团，3 款皮肤同占地）
        { "dlc08_workstation_01_tray_sink_circus", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        { "dlc08_workstation_02_tray_sink_circus", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        { "dlc08_workstation_03_tray_sink_circus", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        // 压力开关默认 2×2（2.4m×2.4m）；大莲花压力开关同为 2×2；火锅灶台铺满 2×2（大锅 2×2 锅沿外架其上）
        { "PressureSwitch", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        { "cooking_region_floorburner", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        { "web_cooking_region_floorburner", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        { "web_dlc10_cooking_region_floorburner", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        { "dlc13_lotuspressureswitch_large", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        // 火锅大锅 2×2（与火锅灶台同占地，铺满）
        { "utensil_large_pot_01", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        // Web 火锅专区（commonW1 web/hotpot/，CustomStub 轨道；与 common03 原版并存）
        { "web_utensil_large_pot_01", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        { "web_utensil_dlc10_large_pot_01", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        // 可推动方块 = 可推动的大火锅，2×2
        { "pushable_object", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        { "web_utensil_large_pot_01_pushable", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        { "web_dlc10_pushable_object", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        // 断头台 2×1（切菜台）；大炮 2×2
        { "workstation_guillotine_01", new LayoutFootprint { cellsX = 2, cellsZ = 1 } },
        { "dlc08_cannon", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        { "dlc09_cannon", new LayoutFootprint { cellsX = 2, cellsZ = 2 } },
        // 半格小型厨具/工具 + 餐具（盘/杯/马克杯/餐盘）+ 锅具 + 喷火器：0.9 格。
        // 与 layout-editor/scripts/build-catalog.mjs FOOTPRINT_OVERRIDES、
        // layout-editor/web/src/editor/state.ts FOOTPRINT_BY_ID 三处镜像，修改须同步。
        { "utensil_bellows_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "Bellows", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "utensil_water_gun_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "WaterGun", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "FireExtinguisher", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "utensil_fire_extinguisher_02", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc08_utensil_fire_extinguisher", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "ToastingFork", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "utensil_toasting_fork_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "Skewer", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "utensil_skewer_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "MixerBowl", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        // 搅拌杯（可放置容器）0.9；仅搅拌机机身 Blender 保持 1×1
        { "BlenderCup", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "utensil_blender_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc02_utensil_mixer", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc03_utensil_mixer", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc05_utensil_mixer", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc07_utensil_mixer_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc08_utensil_mixer_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc09_utensil_mixer", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc13_utensil_mixer_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "FryPan", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc02_utensil_frying_pan", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc05_utensil_frying_pan", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc07_utensil_frying_pan_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc08_utensil_frying_pan", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc09_utensil_frying_pan", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "utensil_griddlepan", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "GriddlePan", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "utensil_big_ol_spoon", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "utensil_dlc10_big_ol_spoon", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "utensil_coalbucket_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "p_dlc7_coal_bucket_coal_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "utensil_ingredient_spray_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc09_utensil_ingredient_spray", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        // 盘子/杯子/马克杯/餐盘（含堆叠/脏净/DLC 变体）：0.9 格
        { "Plate", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "CleanPlateStack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "Glass", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "CleanGlassStack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "cleanglassstack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc11_cleanglassstack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dirtyglassstack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc11_dirtyglass", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc11_dirtyglassstack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "equipment_glass_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc11_equipment_glass_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "cleanmugstack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dirtymug", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dirtymugstack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc09_cleanmugstack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc09_dirtymug", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc09_dirtymugstack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "equipment_mug_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc09_equipment_mug_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc08_cleantraystack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc08_dirtytray", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc08_dirtytraystack", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc08_equipment_tray", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        // 烤盘（roasting tray）：0.9 格
        { "utensil_roasting_tray", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc09_utensil_roasting_tray", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        // 锅具（汤锅/蒸笼/炸篮，含 DLC 变体）：0.9 格
        { "Pot", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc03_utensil_pot", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc07_utensil_pot_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc08_utensil_pot_01", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc09_utensil_pot", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "Steamer", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "FrierBasket", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        { "dlc08_frierbasket", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
        // 特殊道具：喷火器 0.9 格
        { "Flamethrower", new LayoutFootprint { cellsX = 0.9f, cellsZ = 0.9f } },
    };

    public static LayoutFootprint GetFootprint(string prefabId)
    {
        LayoutFootprint fp;
        if (Footprints.TryGetValue(prefabId, out fp))
            return new LayoutFootprint { cellsX = fp.cellsX, cellsZ = fp.cellsZ };
        return new LayoutFootprint { cellsX = 1, cellsZ = 1 };
    }

    /** True when prefabId has an explicit (hand-authored) footprint entry. */
    public static bool TryGetFootprint(string prefabId, out LayoutFootprint fp)
    {
        LayoutFootprint found;
        if (Footprints.TryGetValue(prefabId, out found))
        {
            fp = new LayoutFootprint { cellsX = found.cellsX, cellsZ = found.cellsZ };
            return true;
        }
        fp = null;
        return false;
    }

    public static string DefaultParentForAssetPath(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return "Art";

        if (assetPath == "Assets/common04/game_environment/horde/prefabs/Service_Window.prefab"
            || assetPath == "Assets/commonW6/prefabs/horde/Service_Window_Super.prefab"
            || assetPath == "Assets/common04/game_environment/horde/prefabs/gate.prefab")
            return "Design/Counters";

        // 可推动方块 = 可推动大火锅，归入锅具目录
        if (assetPath.EndsWith("pushable_object.prefab", System.StringComparison.OrdinalIgnoreCase)
            || assetPath.EndsWith("web_utensil_large_pot_01_pushable.prefab", System.StringComparison.OrdinalIgnoreCase)
            || assetPath.EndsWith("web_dlc10_pushable_object.prefab", System.StringComparison.OrdinalIgnoreCase))
            return "Design/Utensils";
        // Web 火锅专区（commonW1/prefabs/web/hotpot/）
        if (assetPath.Contains("/prefabs/web/hotpot/"))
            return "Design/Counters";
        // 热水器（commonW5/prefabs/kettle/）：站台类，归 Design/Counters
        if (assetPath.Contains("/commonW5/prefabs/kettle/"))
            return "Design/Counters";
        // 茶杯 / 茶杯堆（commonW5/prefabs/teacups/）：餐具类
        if (assetPath.Contains("/commonW5/prefabs/teacups/"))
            return "Design/Utensils";
        // 上游 common04 自定义模板 / 模块分料机
        if (assetPath.Contains("/common04/custom_counter/")
            || assetPath.Contains("/Modules/IngredientSplitter/"))
            return "Design/Counters";
        if (assetPath.Contains("/common04/custom_utensil/"))
            return "Design/Utensils";
        // 关卡集自定义内容（custom_content/{counters|sinks|modules|utensils|trays}/）
        if (assetPath.Contains("/custom_content/counters/")
            || assetPath.Contains("/custom_content/counter/")
            || assetPath.Contains("/custom_content/sinks/")
            || assetPath.Contains("/custom_content/sink/")
            || assetPath.Contains("/custom_content/modules/")
            || assetPath.Contains("/custom_content/module/")
            || assetPath.Contains("/custom_content/splitter/"))
            return "Design/Counters";
        if (assetPath.Contains("/custom_content/utensils/")
            || assetPath.Contains("/custom_content/utensil/")
            || assetPath.Contains("/custom_content/trays/")
            || assetPath.Contains("/custom_content/tray/"))
            return "Design/Utensils";

        // 兼容两代目录结构：prefabs/{category}/（common01/02）与
        // prefabs/{dlcXX|core}/{category}/（common03 通用内容按 dlc 分目录）。
        var cat = System.Text.RegularExpressions.Regex.Match(assetPath,
            @"/prefabs/(?:[^/]+/)?(counters|utensils|mechanisms)/");
        if (cat.Success)
        {
            if (cat.Groups[1].Value == "counters")
                return "Design/Counters";
            if (cat.Groups[1].Value == "utensils")
                return "Design/Utensils";
            return "Design/Counters"; // mechanisms
        }
        if (assetPath.Contains("/prefabs/Player"))
            return "Chefs";
        return "Art";
    }
}
