# MCP 场景预览说明

导出准备阶段域重载会保留同一个 `exportId` 自动续跑（levels/all，最多3次、总恢复窗口30分钟，单次导入/编译等待5分钟）。无需改关卡集版本或预打包；断线后先查询状态，继续轮询至 restore 收尾及 done/error，不重复提交启动请求。build/package/zip 不自动重放。无新增工具、参数或 schema，恢复与读回步骤见[异步任务与导出](../docs/mcp/07-异步任务与导出.md)。

自定义订单图标补齐及 Optional 重复项整理沿用现有保存/写回/导出接口，无新增 MCP 工具或 schema。读回步骤见[菜谱接口](../docs/mcp/06-菜谱接口.md#自定义订单图标保存联动2026-11-23)，不能用资产读回代替游戏内验收。

`oc2_get_scene_layout` 返回场景对象数据；对象存在不代表预览存在，缺图也不等于对象不存在。需读取 `GET /api/web-assets/decor/manifest.json`，按源 guid 对应预览与 `missing[]`，不能为真正无 mesh 的资源伪造模型。

缺失条目为 `{id,guid,nameZh,assetPath,reason,message}`；reason 包括 `no_visual`、`load_failed`、`empty_render`、`unsafe_prefab`、`exception`。取消导出不覆盖已有完整 manifest。

补导出沿用 `POST /api/web-assets/export`，请求体 `{"force":false,"categories":["decor"]}`；每 2 秒轮询 `GET /api/web-assets/export/status`，最长 30 分钟。超时或断线先查状态，不盲重试；完成后重新读取 manifest 并按源 guid 核对。8 项运行时生成的食物外观已补临时预览，源 prefab 不变；粒子代表帧只用于预览。诊断 message 包含网格及粒子计数，空渲染不等于加载失败。

本次仅同步中文名、装饰预览与网页 3D 高度修复说明，无新增 MCP 工具、API 或 API schema。详见[场景编辑接口：装饰预览与缺失诊断](../docs/mcp/05-场景编辑接口.md#装饰预览与缺失诊断)及[素材库定向同步规则](../docs/04-素材库-Assets-common系列.md#21c-中文名装饰预览与实测高度修复)。


## Horde 智能配置

`oc2_preview_horde_smart_config` 使用与 Web 同一后端只读生成器，支持 all/player/wave/inspect。先读取完整 mode-config 与场景门，设置四人数难度和逐波覆盖，预览返回候选、统计、警告和全表输入指纹；确认后才调用 `oc2_save_level_mode_config`（confirm=true）保存并GET读回。预览不切场景、不保存，可重试；保存结果不确定时只读核对，禁止自动重发。作者参数 `hordeSmartConfig` 与波次 `spawnAfterIntro` 已同步Web、stdio/HTTP类型与schema。完整参数和时间语义见 `../docs/mcp/10-原生模式接口.md` 的「智能预览契约」。
