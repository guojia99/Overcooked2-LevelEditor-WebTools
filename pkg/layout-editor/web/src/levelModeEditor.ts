import { changeLevelMode, fetchLayout as fetchSceneLayout, fetchLevelModeConfig, fetchRecipeCatalog, updateLevelModeConfig } from "./api";
import type { HordeDoorQueue, HordeWave, LevelDetail, LevelGameMode, LevelModeConfig, RecipeEntry } from "./types";
import { HORDE_SUPER_DEFAULTS, compileHordeDoorQueues, copyHordeWave, hordeEnemyDishCount, hordeOpeningIssues, hordeQueueEnemyGuids, hordeWaveDishCount, hordeWaveSignature, nineWaveHordePreset, previewHordeWave,
  sameModeReadback, sceneHordeDoors, validateHordeSuper, inspectHordeSmartProfile } from "./hordeModeLogic";
import type { HordeSceneDoor } from "./hordeModeLogic";
import { openHordeSmartConfigDialog } from "./hordeSmartConfig";
import { mBtnHtml } from "./ui/views/button";
import { openRecipesDialog } from "./editor/ui/recipesDialogs";
import "./styles/levelModeEditor.css";

function esc(value: unknown): string {
  return String(value ?? "").replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
}

/** Native mode authoring only. Web layout parts keep their own data and controls. */
export async function mountLevelModeEditor(
  host: HTMLElement, setName: string, assetPath: string, detail: LevelDetail,
  refreshDetail: () => Promise<void>,
  options?: { isLayoutDirty?: () => boolean; standaloneHorde?: boolean; onSaved?: () => void }
): Promise<void> {
  const modeNames = { Campaign: "普通 Campaign", Dynamic: "原生 Dynamic", Horde: "敌群 Horde" };
  let dirty = false;
  let saving = false;
  let switching = false;
  let loading = detail.gameMode !== "Campaign";
  host.classList.add("level-mode-editor");
  const intro = `<div${options?.standaloneHorde ? " hidden" : ""}><h3>关卡模式：${esc(modeNames[detail.gameMode] ?? detail.gameMode)}</h3>
    <p class="modal-hint">Web 分 P 仅控制布局，与原生 Dynamic 阶段及 Horde 的 1P–4P 配置独立。</p>
    <details class="mode-switch-panel"><summary>切换关卡模式与重新加载</summary><div class="mode-section-body">
    <div class="m-form"><label class="m-field">目标模式<select data-mode-target>
      ${(Object.keys(modeNames) as LevelGameMode[]).map(mode => `<option value="${mode}" ${mode === detail.gameMode ? "selected" : ""}>${modeNames[mode]}</option>`).join("")}
    </select></label></div>
    <p class="modal-hint">切换会修改原生控制器、UI 绑定和模式配置。请先保存本页及 Web 布局修改，在 Unity 打开并激活目标场景，保存所有场景并关闭其他伪预制体场景。</p>
    <ul class="modal-hint"><li>Web 分 P 启用时，后端拒绝转为 Dynamic 或 Horde。</li>
      <li>转为 Horde：可勾选下方选项转换普通交付窗；交付门布置由作者配置，不作为切换或保存的前置条件。</li>
      <li>离开 Horde：先删除金币门并保存；勾选下方选项可在切换时转换交付窗，无需预删最后一个服务门。</li>
      <li>转为 Dynamic：N 个原生阶段须有 N−1 个有效 native transition；缺失时切换失败。</li></ul>
    <label class="modal-check"><input type="checkbox" data-mode-convert> 同时转换受支持的普通/Horde 交付窗（改变外观和组件，保留位置、名称及回收绑定；不转换金币门或未知物件）</label>
    <p class="modal-hint">也可按目标模式新建模板关卡。</p>
    <div class="m-actions-row">${mBtnHtml("确认切换模式", "default", { "data-mode-switch": "" })}
      ${mBtnHtml("放弃模式编辑并重新加载", "default", { "data-mode-reload": "" })}</div>
    </div></details><p data-switch-status role="status" aria-live="polite"></p></div>`;
  host.innerHTML = `${intro}<div data-mode-body></div>`;
  const body = host.querySelector<HTMLElement>("[data-mode-body]")!;
  const target = host.querySelector<HTMLSelectElement>("[data-mode-target]")!;
  const switchButton = host.querySelector<HTMLButtonElement>("[data-mode-switch]")!;
  const reloadButton = host.querySelector<HTMLButtonElement>("[data-mode-reload]")!;
  const switchStatus = host.querySelector<HTMLElement>("[data-switch-status]")!;
  const page = host.closest<HTMLElement>(".modal-body") ?? host.parentElement!;
  const pageInputs = Array.from(page.querySelectorAll<HTMLInputElement | HTMLSelectElement>("input, select"))
    .filter(input => !host.contains(input));
  const inputValue = (input: HTMLInputElement | HTMLSelectElement): string =>
    input instanceof HTMLInputElement && input.type === "checkbox" ? String(input.checked) : input.value;
  const initialValues = new Map(pageInputs.map(input => [input, inputValue(input)]));
  const pageIsDirty = (): boolean => {
    // Audio controls are mounted asynchronously after this editor. Include them
    // when checking other tabs instead of relying only on the initial snapshot.
    for (const input of page.querySelectorAll<HTMLInputElement | HTMLSelectElement>("input, select")) {
      if (host.contains(input) || initialValues.has(input)) continue;
      const initial = input instanceof HTMLInputElement
        ? input.type === "checkbox" ? String(input.defaultChecked ?? input.hasAttribute("checked"))
          : input.defaultValue ?? input.getAttribute("value") ?? ""
        : Array.from(input.options).find(option => option.defaultSelected)?.value ?? input.options[0]?.value ?? "";
      initialValues.set(input, initial);
      pageInputs.push(input);
    }
    return pageInputs.some(input => input.isConnected && inputValue(input) !== initialValues.get(input));
  };
  const switchMessage = (message: string, error = false): void => {
    switchStatus.textContent = message;
    switchStatus.classList.toggle("err", error);
    switchStatus.setAttribute("role", error ? "alert" : "status");
  };
  const updateSwitch = (): void => {
    host.dataset.saving = saving || switching ? "1" : "0";
    switchButton.disabled = loading || saving || switching || target.value === detail.gameMode;
    target.disabled = saving || switching;
    reloadButton.disabled = saving || switching;
    const save = host.querySelector<HTMLButtonElement>('[data-action="save"]');
    if (save) save.disabled = loading || saving || switching;
  };
  target.addEventListener("change", updateSwitch);
  reloadButton.addEventListener("click", () => {
    if ((dirty || pageIsDirty()) && !confirm("重新加载会放弃本页所有未保存修改，确定继续？")) return;
    void refreshDetail().catch(error => switchMessage(`重新加载失败：${error instanceof Error ? error.message : error}`, true));
  });
  switchButton.addEventListener("click", () => void (async () => {
    if (loading || saving || switching || target.value === detail.gameMode) return;
    if (dirty || pageIsDirty() || options?.isLayoutDirty?.()) {
      switchMessage("有未保存修改，已阻止切换。请先保存模式配置和基础信息，或点击「放弃模式编辑并重新加载」后再切换。", true);
      return;
    }
    const mode = target.value as LevelGameMode;
    const convertHordeObjects = host.querySelector<HTMLInputElement>("[data-mode-convert]")!.checked;
    if (!confirm(`将「${modeNames[detail.gameMode]}」切换为「${modeNames[mode]}」？\n\n切换会保存原生控制器、UI 绑定及模式资产。${convertHordeObjects ? "同时转换交付窗外观和组件，保留位置、名称和回收绑定；不转换金币门或未知物件。" : "不转换场景道具。"}请确认已阅读上述场景、分 P、服务门和 native transition 限制。`)) return;
    switching = true;
    updateSwitch();
    const editor = body.querySelector<HTMLFieldSetElement>("[data-mode-fields]");
    if (editor) editor.disabled = true;
    const inputDisabled = new Map(pageInputs.map(input => [input, input.disabled]));
    pageInputs.forEach(input => input.disabled = true);
    const originalDisabled = new Map<HTMLButtonElement, boolean>();
    page.querySelectorAll<HTMLButtonElement>("button").forEach(button => {
      if (!host.contains(button)) { originalDisabled.set(button, button.disabled); button.disabled = true; }
    });
    switchMessage("正在切换原生模式并回读详情…");
    try {
      await changeLevelMode(assetPath, mode, convertHordeObjects);
      switchMessage("模式切换已回读确认，正在刷新关卡详情…");
      if (host.isConnected) await refreshDetail();
    } catch (error) {
      switchMessage(`切换未完成：${error instanceof Error ? error.message : error}。请按后端提示处理后重试；如请求中断，请先重新加载核实当前模式。`, true);
    } finally {
      switching = false;
      if (editor) editor.disabled = false;
      inputDisabled.forEach((disabled, input) => input.disabled = disabled);
      originalDisabled.forEach((disabled, button) => button.disabled = disabled);
      updateSwitch();
    }
  })());
  updateSwitch();
  if (detail.gameMode === "Campaign") {
    body.innerHTML = '<p class="muted">普通模式继续使用现有菜谱、订单及人数配置。</p>';
    return;
  }
  if (detail.gameMode === "Horde" && !options?.standaloneHorde) {
    loading = false;
    updateSwitch();
    body.innerHTML = `<section class="mode-section"><h4>Horde 独立编辑器</h4>
      <p class="modal-hint">在独立大弹窗中编辑全部 1P–4P 波次、菜谱、敌人事件、逐门队列、超级门和共用参数。</p>
      ${mBtnHtml("打开 Horde 编辑器", "primary", { "data-open-horde": "" })}</section>`;
    body.querySelector("[data-open-horde]")!.addEventListener("click", () => {
      void import("./hordeEditor").then(({ openHordeEditorDialog }) => openHordeEditorDialog(detail, setName, () => {
        for (const [selector, value] of [["#cfg-minOrderCount, #f-minOrderCount", detail.minOrderCount], ["#cfg-maxOrderCount, #f-maxOrderCount", detail.maxOrderCount]] as const) {
          const input = page.querySelector<HTMLInputElement>(selector);
          if (input && inputValue(input) === initialValues.get(input)) {
            input.value = String(value);
            initialValues.set(input, inputValue(input));
          }
        }
      })).catch(error => switchMessage(`Horde 编辑器加载失败：${error instanceof Error ? error.message : error}`, true));
    });
    return;
  }
  body.innerHTML = '<p role="status">正在加载模式配置与菜谱目录…</p>';
  let config: LevelModeConfig;
  let recipes: RecipeEntry[];
  try {
    [config, recipes] = await Promise.all([fetchLevelModeConfig(assetPath), fetchRecipeCatalog(setName)]);
    if (!config || config.gameMode !== detail.gameMode) throw new Error("模式配置与关卡类型不一致，请重新加载关卡。");
    if (config.gameMode === "Horde" && config.hordeConfigs?.length !== 4) throw new Error("Horde 配置必须包含独立的 1P 到 4P 四份数据。");
  } catch (error) {
    if (!host.isConnected) return;
    body.innerHTML = `<p role="alert">加载失败：${esc(error instanceof Error ? error.message : error)}</p>
      ${mBtnHtml("重新加载模式配置", "default", { "data-mode-retry": "" })}`;
    loading = false;
    updateSwitch();
    body.querySelector("[data-mode-retry]")?.addEventListener("click", () => {
      reloadButton.click();
    });
    return;
  }
  if (!host.isConnected) return;
  const catalog = new Map(recipes.filter(r => r.guid && !r.intermediate).map(r => [r.guid, r]));
  const enemies = config.enemies ?? [];
  const enemyCatalog = new Map(enemies.map(e => [e.guid, e]));
  const defaultEnemy = enemies.find(enemy => enemy.id === "unbread_c");
  const queueEnemyGuids = hordeQueueEnemyGuids(enemies);
  const queueCatalogReady = Boolean(queueEnemyGuids.breadGuid && queueEnemyGuids.appleGuid);
  const singleDishEnemy = enemies.find(enemy => /^(?:unbread_a|unbread_b|horde_biscuit_a|horde_candy_b)$/.test(enemy.id));
  let sharedRecipeGuids = [...(config.hordeConfigs?.[0]?.waves[0]?.recipeGuids ?? [])];
  const superDraft = { ...(config.hordeSuper ?? HORDE_SUPER_DEFAULTS) };
  let sceneDoors: string[] | null = null;
  let allSceneDoors: HordeSceneDoor[] | null = null;
  const queueEditing = new Set<string>();
  const queueDrafts = new Map<string, HordeDoorQueue[]>();
  const presetBindings = new Map<number, string[]>();
  const waveKey = (wave: HordeWave): string => `${playerIndex}:${wave.id}`;
  const queueMode = (wave: HordeWave): boolean => Boolean(wave.doorQueues?.length) || queueEditing.has(waveKey(wave));
  let sceneDoorStatus = "";
  async function loadSceneDoors(): Promise<void> {
    try {
      if (!detail.sceneAssetPath) throw new Error("缺少目标场景路径");
      const layout = await fetchSceneLayout(detail.sceneAssetPath);
      if (layout.sceneAssetPath !== detail.sceneAssetPath) throw new Error("返回的场景路径与目标不一致");
      allSceneDoors = sceneHordeDoors(layout.items);
      sceneDoors = allSceneDoors.filter(door => door.isSuper).map(door => door.doorPath);
      sceneDoorStatus = `已读取目标场景：${allSceneDoors.length - sceneDoors.length} 个普通门、${sceneDoors.length} 个超级门。`;
    } catch (error) {
      sceneDoors = null;
      allSceneDoors = null;
      sceneDoorStatus = `场景门列表不可用：${error instanceof Error ? error.message : error}。可手输完整路径，保存时由后端校验。`;
    }
  }
  if (config.gameMode === "Horde") await loadSceneDoors();
  if (!host.isConnected) return;
  const searches = new Map<string, string>();
  const expanded = new Map<string, boolean>();
  let hordeTab = "waves";
  let waveTab = "setup";
  const activeWaveIds = new Map<number, string>();
  // Keep the original wave objects and IDs; grouping is only an editing view.
  const waveGroups: HordeWave[][][] = (config.hordeConfigs ?? []).map(player => {
    const groups: HordeWave[][] = [];
    for (const wave of player.waves) {
      const previous = groups[groups.length - 1];
      if (previous && hordeWaveSignature(previous[0]) === hordeWaveSignature(wave)) previous.push(wave);
      else groups.push([wave]);
    }
    return groups;
  });
  let playerIndex = 0;
  loading = false;
  updateSwitch();
  body.innerHTML = `<form data-mode-form novalidate>
    <fieldset data-mode-fields style="border:0;padding:0;min-width:0"></fieldset>
    <div class="mode-save-bar">
      <div class="m-actions-row">${mBtnHtml("保存模式配置", "primary", { "data-action": "save" })}
        <span class="muted small">${config.gameMode === "Horde" ? "保存全部 1P–4P 配置" : "保存全部阶段"}，并回读确认</span></div>
      <p data-mode-status role="status" aria-live="polite"></p>
    </div></form>`;
  const form = host.querySelector<HTMLFormElement>("[data-mode-form]")!;
  const fields = form.querySelector<HTMLFieldSetElement>("[data-mode-fields]")!;
  const status = form.querySelector<HTMLElement>("[data-mode-status]")!;
  const saveButton = form.querySelector<HTMLButtonElement>('[data-action="save"]')!;
  saveButton.addEventListener("click", () => void save());
  const say = (message: string, error = false): void => {
    status.textContent = message;
    status.classList.toggle("err", error);
    status.setAttribute("role", error ? "alert" : "status");
  };
  const markDirty = (): void => {
    dirty = true;
    host.dataset.dirty = "1";
    say("有未保存的模式修改；保存将提交全部人数配置。");
  };
  const numberField = (label: string, key: string, value: number, min = 0, max = 86400, step = "1"): string =>
    `<label class="m-field">${esc(label)}<input type="number" data-number="${esc(key)}" value="${Number.isFinite(value) ? value : ""}"
      min="${min}" max="${max}" step="${step}" required></label>`;
  const action = (text: string, command: string, attrs: Record<string, string> = {}, disabled = false): string =>
    mBtnHtml(text, "default", { "data-action": command, ...attrs, ...(disabled ? { disabled: "" } : {}) });
  const moveButtons = (kind: string, index: number, length: number, extra: Record<string, string> = {}): string =>
    `${action("上移", `${kind}-up`, { "data-index": String(index), ...extra }, index === 0)}
     ${action("下移", `${kind}-down`, { "data-index": String(index), ...extra }, index === length - 1)}`;

  function menuHtml(guids: string[], key: string): string {
    if (config.gameMode === "Horde") {
      return `<section data-menu="${esc(key)}" class="mode-menu">
        <div class="mode-section-heading"><h4>菜谱菜单（已选 <span data-menu-count>${guids.length}</span> 道）</h4>
          ${action("选择菜谱", "menu-edit", { "data-menu-key": key })}</div>
        <div class="mode-selected-recipes">${guids.map(guid => `<span>${esc(catalog.get(guid)?.nameZh || catalog.get(guid)?.nameEn || catalog.get(guid)?.id || guid)}</span>`).join("") || '<span class="muted">尚未选择菜谱</span>'}</div>
        <p class="modal-hint">使用与原菜谱弹窗相同的选择、分组、筛选及已选视图；确认应用到本组所有波次，保存 Horde 配置后生效。</p>
      </section>`;
    }
    const selected = new Set(guids);
    const entries = [...new Set([...guids, ...catalog.keys()])];
    return `<details data-menu="${esc(key)}" data-expand="${esc(`menu:${key}`)}" class="mode-menu" ${(expanded.get(`menu:${key}`) ?? config.gameMode === "Dynamic") ? "open" : ""}>
      <summary>菜谱菜单（已选 <span data-menu-count>${guids.length}</span> 道）<span class="mode-selected-recipes"></span></summary>
      <div class="mode-menu-picker">
      <label class="m-field">搜索菜谱
        <input type="search" data-recipe-search="${esc(key)}" value="${esc(searches.get(key) ?? "")}" placeholder="中文名 / 英文名 / ID / GUID" autocomplete="off">
      </label>
      <div class="m-actions-row">${action("选择搜索结果", "recipes-select", { "data-menu-key": key })}
        ${action("取消搜索结果", "recipes-clear", { "data-menu-key": key })}</div>
      <div class="mode-recipe-grid">
        ${entries.map(guid => {
          const r = catalog.get(guid);
          const name = r?.nameZh || r?.nameEn || r?.id || `目录未收录：${guid}`;
          const search = `${name} ${r?.nameEn ?? ""} ${r?.id ?? ""} ${guid}`.toLowerCase();
          return `<label class="modal-check" data-recipe-row data-search="${esc(search)}" title="${esc(`${r?.id ?? "未收录"} · ${guid}`)}">
            <input type="checkbox" data-recipe value="${esc(guid)}" ${selected.has(guid) ? "checked" : ""}> ${esc(name)}</label>`;
        }).join("")}
      </div><p class="muted small" data-recipe-result></p></div>
    </details>`;
  }

  function eventHtml(wave: HordeWave, w: number): string {
    const count = Math.max(wave.enemyGuids.length, wave.spawnTimes.length);
    return `<div class="mode-events"><div class="mode-section-heading"><h4>敌人生成事件表（${count} 条）</h4></div>
      <p class="modal-hint">按列表顺序保存敌人及对应生成时间（秒）。可重复添加同种敌人，也可使用相同时间。</p>
      <p class="modal-hint">选项标注每个普通敌人需要吃的菜数；被超级门规则替换的敌人按「超级苹果送菜次数」计算。</p>
      ${count ? `<div class="mode-table-scroll" tabindex="0" aria-label="逐只编辑敌人和出怪时间，可横向滚动"><table class="mode-door-table mode-event-table"><thead><tr><th>事件顺序</th><th>怪物</th><th>生成时间（秒）</th><th>调整顺序／删除</th></tr></thead><tbody>${Array.from({ length: count }, (_, e) => {
        const guid = wave.enemyGuids[e] ?? "";
        const known = enemyCatalog.has(guid);
        return `<tr data-event="${e}" class="mode-event-row"><th scope="row">第 ${e + 1} 个</th><td>
          <label class="m-field mode-event-enemy"><select data-enemy aria-label="事件 ${e + 1} 的怪物" required>
            <option value="">请选择敌人</option>
            ${!known && guid ? `<option value="${esc(guid)}" selected>目录未收录：${esc(guid)}（菜数未知）</option>` : ""}
            ${enemies.map(enemy => {
              const dishes = hordeEnemyDishCount(enemy.id);
              return `<option value="${esc(enemy.guid)}" ${guid === enemy.guid ? "selected" : ""}>${esc(enemy.nameZh || enemy.nameEn || enemy.id)}（${dishes === null ? "菜数未知" : `每个吃 ${dishes} 道菜`}）</option>`;
            }).join("")}
          </select></label></td><td>${numberField("生成时间（秒）", `spawn-${w}-${e}`, wave.spawnTimes[e])}</td>
          <td><div class="m-actions-row">${moveButtons("event", e, count, { "data-wave": String(w) })}
            ${action("删除事件", "event-remove", { "data-index": String(e), "data-wave": String(w) })}</div></td></tr>`;
      }).join("")}</tbody></table></div>` : '<p class="muted">尚无事件，请添加至少一条生成事件。</p>'}
      ${!defaultEnemy ? '<p class="modal-hint">目录缺少默认苹果敌人 unbread_c，无法新增事件，请重新加载目录。</p>' : ""}
      ${action("添加生成事件", "event-add", { "data-wave": String(w) }, count >= 256 || !defaultEnemy)}
      <div class="mode-event-batch" data-batch="${w}">
        ${numberField("批量数量", `batch-count-${w}`, 1, 1, 256)}
        ${numberField("起始时间（秒）", `batch-start-${w}`, wave.spawnTimes.at(-1) ?? 0)}
        ${numberField("时间间隔（秒）", `batch-interval-${w}`, 1)}
        ${action("批量新增苹果事件", "event-batch", { "data-wave": String(w) }, count >= 256 || !defaultEnemy)}
      </div>
    </div>`;
  }

  function superSettingsHtml(): string {
    return `<section class="mode-section"><div class="mode-section-heading"><h4>超级门与超级苹果</h4>
      <label class="modal-check"><input type="checkbox" data-super-enable ${config.hordeSuper != null ? "checked" : ""}> 启用超级参数</label></div>
      <p class="modal-hint">旧图缺失或 null 时保持关闭。逐门队列需要启用此运行支持；自动适配或切为逐门队列时会启用保留的参数草稿。关闭会暂停随机模式的超级周期规则，保留绑定和波次草稿；已有逐门队列须重新启用后才能保存。Service_Window_Super 永久占格 4×2，平常出小怪；随机普通苹果原版需送菜 2 次，超级苹果默认 5 次、体型 2 倍。</p>
      ${config.hordeSuper != null ? `<div class="mode-stats-grid">
        ${numberField("超级门血量", "super-targetHealth", superDraft.targetHealth, 1, 1000000)}
        ${numberField("超级门修理费用", "super-repairCost", superDraft.repairCost, 0, 1000000)}
        ${numberField("超级苹果送菜次数", "super-recipeCount", superDraft.recipeCount, 1, 256)}
        ${numberField("超级苹果体型倍率", "super-scale", superDraft.scale, 0.01, 100, "any")}
        ${numberField("超级苹果对门伤害", "super-targetDamage", superDraft.targetDamage, 0, 1000000, "any")}
        ${numberField("超级苹果对厨房伤害", "super-kitchenDamage", superDraft.kitchenDamage, 0, 1000000, "any")}
      </div>` : '<p class="muted small">当前未启用；启用后可编辑血量、费用、送菜次数、体型和伤害。</p>'}</section>`;
  }

  function doorRulesHtml(): string {
    const rules = config.hordeConfigs[playerIndex].superDoorRules ?? [];
    return `<section class="mode-section"><div class="mode-section-heading"><h4>${playerIndex + 1}P 每门周期规则</h4>
      ${action("刷新场景门列表", "door-refresh")}</div><p class="modal-hint">${esc(sceneDoorStatus)}</p>
      <p class="modal-hint">先在场景摆放 Service_Window_Super 并保存布局。规则按 doorPath 排序，依次取事件列表前 K 条替换为超级苹果（每门 K 条），总事件数不变。同门依序排队，间隔为最早生成间隔，前怪未离门时可能继续等待。修改绑定须在 Unity 打开目标场景。</p>
      ${rules.map((rule, r) => `<div class="mode-door-rule" data-door-rule="${r}">
        <div class="mode-door-path"><label class="m-field">场景真实超级门<select data-door-choice="${r}">
          <option value="">手输路径 / 请选择场景门</option>
          ${(sceneDoors ?? []).map(path => `<option value="${esc(path)}" ${path === rule.doorPath ? "selected" : ""}>${esc(path)}</option>`).join("")}
        </select></label><label class="m-field">完整层级路径<input type="text" data-door-path value="${esc(rule.doorPath)}" placeholder="Design/Service_Window_Super" required></label></div>
        ${sceneDoors && !sceneDoors.includes(rule.doorPath) ? '<p class="mode-warning">该路径不在当前场景超级门列表中，请刷新或重新选择。</p>' : ""}
        <div class="mode-stats-grid">
          ${numberField("首次命中波号", `door-first-${r}`, rule.firstWave, 1, 128)}
          ${numberField("每 N 波", `door-every-${r}`, rule.everyNWaves, 1, 128)}
          ${numberField("每门替换数量", `door-count-${r}`, rule.count, 1, 256)}
          ${numberField("最早间隔（秒）", `door-interval-${r}`, rule.intervalSeconds)}
        </div>${action("删除门规则", "door-remove", { "data-index": String(r) })}
      </div>`).join("")}
      ${!rules.length ? '<p class="muted small">尚未绑定超级门；启用参数仍会增强场景中的超级门，但不会触发超级敌人。</p>' : ""}
      ${action("添加超级门规则", "door-add", {}, rules.length >= 256)}</section>`;
  }

  function waveSuperHtml(wave: HordeWave, w: number): string {
    const value = wave.superEnemyCount ?? 0;
    return `<div class="mode-super-wave"><label class="m-field">本组每波超级数量<select data-super-mode="${w}">
      <option value="inherit" ${value === 0 ? "selected" : ""}>继承每门周期（0）</option>
      <option value="disabled" ${value === -1 ? "selected" : ""}>本波禁用（-1）</option>
      <option value="override" ${value > 0 ? "selected" : ""}>指定每个绑定门的数量</option>
      </select></label>${numberField("指定数量（每门）", `super-count-${w}`, value > 0 ? value : 1, 1, 256)}
      <p class="modal-hint">指定值覆盖所有绑定门，忽略首波和周期；总超级数 = 每门指定值 × 绑定门数。禁用优先于周期命中。</p></div>`;
  }

  function queueHtml(wave: HordeWave, w: number): string {
    const queues = (wave.doorQueues ?? []).map(queue => ({ ...queue, enabled: true }));
    for (const door of allSceneDoors ?? []) {
      if (!queues.some(queue => queue.doorPath === door.doorPath)) queues.push({ doorPath: door.doorPath,
        normalCount: 0, level2Count: 0, superCount: 0, intervalSeconds: 5, startTimeSeconds: 0, enabled: false });
    }
    return `<div class="mode-queue-panel" data-queue-panel="${w}">
      <div class="mode-section-heading"><h4>上菜窗口逐门配置</h4>${action("刷新场景窗口", "door-refresh")}</div>
      <p class="modal-hint">${esc(sceneDoorStatus)} 列出全部窗口；勾选或填写数量即加入本波，未勾选的窗口不出怪。1 级面包 / 2 级苹果 / 超级苹果分别需 1 / 2 / <span data-queue-recipe-count></span> 道菜；超级仅限超级窗口。每门按三档顺序生成，间隔仍需等待前怪退场。</p>
      <p class="modal-hint">${wave.spawnAfterIntro ? "本波从标题动画结束后开始计时；各门首怪按实际首出时间保留配置错峰，卡顿可延后出怪。" : "本波沿用原有波次时钟，标题动画等待时间也计入起始时间。"} 起始时间为最早出怪时间，门未空闲时会继续等待。</p>
      <p class="mode-warning" data-queue-reference></p>
      <div class="mode-table-scroll" tabindex="0" aria-label="上菜窗口配置表，可横向滚动"><table class="mode-door-table">
        <thead><tr><th scope="col">本波启用</th><th scope="col">上菜窗口 / 场景路径</th><th scope="col">1 级面包</th><th scope="col">2 级苹果</th><th scope="col">超级苹果</th><th scope="col">起始（秒）</th><th scope="col">间隔（秒）</th><th scope="col">总怪 / 总菜</th></tr></thead>
        <tbody>${queues.map((queue, q) => {
          const door = allSceneDoors?.find(door => door.doorPath === queue.doorPath);
          return `<tr data-queue="${q}"><td><input type="checkbox" data-queue-enabled ${queue.enabled ? "checked" : ""} aria-label="启用窗口 ${esc(queue.doorPath)}"></td>
          <th scope="row"><span class="mode-badge">${door ? door.isSuper ? "超级窗口" : "普通窗口" : "未匹配窗口"}</span>
            <input data-queue-path aria-label="窗口完整路径" value="${esc(queue.doorPath)}" ${door ? "readonly" : ""} required>
            ${!door ? action("移除此行", "queue-remove", { "data-wave": String(w), "data-index": String(q) }) : ""}</th>
          <td>${numberField("普通数量", `queue-normal-${w}-${q}`, queue.normalCount, 0, 256)}</td>
          <td>${numberField("二级数量", `queue-level2-${w}-${q}`, queue.level2Count, 0, 256)}</td>
          <td>${numberField("超级数量", `queue-super-${w}-${q}`, queue.superCount, 0, 256)}</td>
          <td>${numberField("起始时间", `queue-start-${w}-${q}`, queue.startTimeSeconds)}</td>
          <td>${numberField("最小间隔", `queue-interval-${w}-${q}`, queue.intervalSeconds)}</td>
          <td data-queue-total></td></tr>`;
        }).join("") || '<tr><td colspan="8">暂无窗口，请刷新场景列表或手动添加完整路径。</td></tr>'}</tbody>
      </table></div>
      ${action("手动添加窗口路径", "queue-add", { "data-wave": String(w) }, (wave.doorQueues?.length ?? 0) >= 256)}
    </div>`;
  }

  function presetHtml(): string {
    const bindings = presetBindings.get(playerIndex) ?? ["", "", "", "", ""];
    const enough = (allSceneDoors?.filter(door => !door.isSuper).length ?? 0) >= 4 && (sceneDoors?.length ?? 0) >= 1;
    return `${autoPresetHtml()}<details class="mode-section mode-nine-preset" data-expand="preset:${playerIndex}"><summary>高级：九波精确设计预设（仅当前 ${playerIndex + 1}P 草稿）</summary>
      <p class="modal-hint">请选择 4 个不同普通门和 1 个超级门。确认后覆盖当前人数全部波次；每波复制当前第一波菜单，保留对应波次间隔（新波默认 5 秒）。不自动保存，可随后复制到其他人数。</p>
      ${!enough ? '<p class="mode-warning">场景门不足或列表不可用：需要至少 4 个普通门 + 1 个超级门。请先摆放并保存布局后刷新；不会自动修改场景。</p>' : ""}
      <div class="mode-queue-grid">${bindings.map((path, i) => `<label class="m-field">${i < 4 ? `普通门 ${i + 1}` : "超级门"}<select data-preset-door="${i}">
        <option value="">请选择真实${i < 4 ? "普通" : "超级"}门</option>
        ${(allSceneDoors ?? []).filter(door => door.isSuper === (i === 4)).map(door => `<option value="${esc(door.doorPath)}" ${path === door.doorPath ? "selected" : ""}>${esc(door.doorPath)}</option>`).join("")}
      </select></label>`).join("")}</div>
      <p class="modal-hint">预设参考（普通/二级/超级送菜次数为 1/2/5）：总怪：17 / 22 / 29 / 31 / 35 / 43 / 54 / 67 / 65<br>总菜：19 / 29 / 41 / 38 / 47 / 64 / 78 / 100 / 141。各普通门先出单菜怪。</p>
      <p class="mode-warning" data-queue-reference></p>
      ${action("应用九波预设到当前人数", "nine-preset", {}, !enough || !queueCatalogReady)}</details>`;
  }

  function autoPresetHtml(): string {
    const ready = Boolean(allSceneDoors?.length && queueCatalogReady);
    const profile = inspectHordeSmartProfile(config.hordeSmartConfig);
    return `<section class="mode-section mode-auto-preset"><div class="mode-section-heading"><div><h4>智能配置全部 1P–4P</h4>
      <p class="modal-hint">设置 3 / 6 / 9 波、各人数难度、首怪延迟与门间错峰，再生成独立候选。按人数及波次 Tab 检查，确认应用后保存。</p></div>${action("刷新场景窗口", "auto-door-refresh")}</div>
      <p class="modal-hint">${esc(sceneDoorStatus)} 全部场景窗口参与；每门先出单菜怪。默认标题动画结束后 5 秒出首怪，相邻门错峰 2–5 秒。菜量按当前普通 / 二级 / 超级实际需求计算。</p>
      <div class="m-actions-row">${action("智能配置", "smart-config", {}, !ready)}${action("配置统一菜谱", "shared-menu-open")}</div>
      <p class="modal-hint">候选中可拖动人数整体难度并逐波微调；参数与最终波次随关卡保存。已手工调整的波次会在重新生成时提示覆盖，预览和取消均不写入资产。</p>
      ${profile.kind === "valid" ? `<p class="modal-hint">已保存智能参数：${config.hordeSmartConfig!.waveCount} 波；人数难度 ${config.hordeSmartConfig!.players.map((p, i) => `${i + 1}P ${p.difficulty}`).join(" / ")}。手工改表不会反推这些参数。</p>` : profile.kind === "invalid" || profile.kind === "future" ? `<p class="mode-warning" role="alert">${esc(profile.error)}</p>` : ""}
      ${!ready ? '<p class="mode-warning">至少需要一个已保存的 Horde 窗口以及面包和苹果敌人目录；请保存布局并刷新窗口。</p>' : ""}
    </section>`;
  }

  function sharedMenuHtml(): string {
    const waves = config.hordeConfigs.flatMap(player => player.waves);
    const matches = waves.filter(wave => JSON.stringify(wave.recipeGuids) === JSON.stringify(sharedRecipeGuids)).length;
    const issues = config.hordeConfigs.reduce((count, player) => count + player.waves.reduce((sum, wave) => sum + hordeOpeningIssues(wave, enemyCatalog, player, config.hordeSuper).length, 0), 0);
    return `<section class="mode-section mode-shared-menu"><div class="mode-section-heading"><div><h4>统一菜谱 · 所有窗口 / 全部人数 / 全部波次</h4>
      <p class="modal-hint">统一菜单已选 <span data-shared-menu-count>${sharedRecipeGuids.length}</span> 道，${matches} / ${waves.length} 波与其一致。每扇门共用本波菜单，每只怪随机抽取要吃的菜；多次送菜也逐次随机。</p></div><span class="mode-badge">1P–4P 共用入口</span></div>
      <div class="mode-selected-recipes">${sharedRecipeGuids.map(guid => `<span>${esc(catalog.get(guid)?.nameZh || catalog.get(guid)?.nameEn || catalog.get(guid)?.id || guid)}</span>`).join("") || '<span class="muted">尚未选择菜谱</span>'}</div>
      <div class="m-actions-row">${action("选择统一菜谱并应用全部波次", "shared-menu-edit")}
      ${action("将此菜单重新应用全部波次", "shared-menu-apply", {}, !sharedRecipeGuids.length)}</div>
      <p class="modal-hint">选择确认后覆盖 1P–4P 所有现有波次的菜单；重复菜谱保留为抽取权重。之后智能配置新增波次也沿用此菜单。仍可在单个波次的「菜谱菜单」中另行覆盖。所有修改在保存模式配置后统一写入。</p>
      <hr><h4>首怪检查</h4><p class="modal-hint">每波第一个出场的怪不能吃两道菜。当前有 ${issues} 个双菜开场候选；修正会把这些候选改为单菜怪，保留总怪数和出怪时间。原生随机事件按列表扫描，可能首发的前缀事件也一并检查。</p>
      ${action("修正所有波次的双菜首怪", "opening-fix", {}, issues === 0)}
    </section>`;
  }

  function refreshPreviews(): void {
    if (config.gameMode !== "Horde") return;
    const recipeCount = config.hordeSuper?.recipeCount ?? 5;
    fields.querySelectorAll<HTMLElement>("[data-queue-panel]").forEach(panel => {
      const w = panel.dataset.queuePanel!;
      panel.querySelectorAll<HTMLElement>("[data-queue]").forEach(row => {
        const q = row.dataset.queue!;
        const value = (kind: string) => fields.querySelector<HTMLInputElement>(`[data-number="queue-${kind}-${w}-${q}"]`)!.valueAsNumber;
        const on = row.querySelector<HTMLInputElement>("[data-queue-enabled]")!.checked;
        const normal = value("normal"), level2 = value("level2"), superCount = value("super");
        row.querySelector("[data-queue-total]")!.textContent = on ? `${normal + level2 + superCount} / ${normal + level2 * 2 + superCount * recipeCount}` : "未启用";
        row.classList.toggle("mode-door-row-inactive", !on);
      });
    });
    fields.querySelectorAll<HTMLElement>("[data-queue-recipe-count]").forEach(node => node.textContent = String(recipeCount));
    fields.querySelectorAll<HTMLElement>("[data-queue-reference]").forEach(node => {
      node.textContent = recipeCount === 5 ? "" : `当前超级苹果需送菜 ${recipeCount} 次，已偏离九波预设 1/2/5 参考；实际总菜按当前设置计算，敌人数量和生成时间不变。`;
      node.hidden = recipeCount === 5;
    });
    const player = config.hordeConfigs[playerIndex];
    fields.querySelectorAll<HTMLElement>("[data-wave-row]").forEach(updateWaveSummary);
    fields.querySelectorAll<HTMLElement>("[data-opening-warning]").forEach(node => {
      const wave = player.waves[Number(node.dataset.openingWarning)];
      const issues = hordeOpeningIssues(wave, enemyCatalog, player, config.hordeSuper);
      node.hidden = !issues.length;
      node.textContent = issues.length ? "本波存在双菜首怪，保存前请在「统一菜谱」中修正首怪，或调整出怪顺序 / 超级菜数。" : "";
    });
    fields.querySelectorAll<HTMLElement>("[data-wave-preview]").forEach(container => {
      const group = waveGroups[playerIndex][Number(container.dataset.wavePreview)];
      const start = player.waves.indexOf(group[0]);
      container.innerHTML = `<h4>按实际波号预览</h4>${group.map((wave, offset) => {
        if (queueMode(wave)) {
          try {
            const compiled = compileHordeDoorQueues(wave, queueEnemyGuids, allSceneDoors, recipeCount);
            return `<div class="mode-preview-wave" data-preview-wave="${start + offset + 1}"><strong>第 ${start + offset + 1} 波 · 逐门队列（周期不参与）</strong>
              <p>普通 ${compiled.normalCount} / 二级 ${compiled.level2Count} / 超级 ${compiled.superCount}；总怪 ${compiled.totalCount}；总菜 ${compiled.totalDeliveries}（${compiled.normalCount} + ${compiled.level2Count * 2} + ${compiled.superCount * recipeCount}）</p>
              ${compiled.doorQueues.map(queue => `<p class="small mode-preview-path">${esc(queue.doorPath)}：普通 ${queue.normalCount} / 二级 ${queue.level2Count} / 超级 ${queue.superCount}；起始 ${queue.startTimeSeconds}s，最小间隔 ${queue.intervalSeconds}s，等待退场离门后依次生成。</p>`).join("")}</div>`;
          } catch (error) {
            return `<div class="mode-preview-wave" data-preview-wave="${start + offset + 1}"><strong>第 ${start + offset + 1} 波 · 逐门队列</strong><p role="alert" class="mode-warning">${esc(error instanceof Error ? error.message : error)}</p></div>`;
          }
        }
        const preview = previewHordeWave(wave, start + offset + 1, player, config.hordeSuper, enemyCatalog);
        const mode = !config.hordeSuper ? "超级参数未启用" : (wave.superEnemyCount ?? 0) < 0 ? "本波禁用" : (wave.superEnemyCount ?? 0) > 0 ? "每门指定覆盖" : "继承周期";
        return `<div class="mode-preview-wave" data-preview-wave="${start + offset + 1}"><strong>第 ${start + offset + 1} 波 · ${mode}</strong>
          <p>${preview.shortage ? `超级请求 ${preview.superCount}（无法分配）` : `普通 ${preview.ordinaryCount} / 超级 ${preview.superCount}`} / 总事件 ${wave.enemyGuids.length}；送菜次数：普通 ${preview.ordinaryDeliveries ?? "未知"} + 超级 ${preview.shortage ? "待修正" : preview.superDeliveries} = ${preview.shortage ? "待修正" : preview.totalDeliveries ?? "未知（目录未识别敌人）"}</p>
          ${preview.shortage ? `<p role="alert" class="mode-warning">多门共需替换 ${preview.superCount} 条，只有 ${wave.enemyGuids.length} 条普通事件，缺 ${preview.shortage} 条；保存将拒绝，不会增加总量。</p>` : ""}
          ${preview.doors.map(door => `<p class="small"><span class="mode-preview-path">${esc(door.doorPath || "未填门路径")}</span>：周期${door.periodicHit ? "命中" : "未命中"}；${door.count ? `触发 ${door.count} 个超级苹果${preview.shortage ? "（事件不足，无法分配）" : `，替换事件 ${door.eventIndices.map(i => i + 1).join("、")}；最早出门 ${door.earliestTimes.map(time => `${time}s`).join("、")}`}` : "不触发"}</p>`).join("") || '<p class="muted small">无绑定门</p>'}
        </div>`;
      }).join("")}`;
    });
  }

  function draw(): void {
    if (config.gameMode === "Dynamic") {
      fields.innerHTML = `<p class="modal-hint">原生阶段按顺序运行，每阶段使用自己的时长与菜单。至少 2 阶段，最多 64 阶段。</p>
        ${config.phases.map((phase, i) => `<fieldset data-phase="${i}" style="margin:12px 0;min-width:0">
          <legend>阶段 ${i + 1}</legend><p class="muted small">ID：${esc(phase.id)}</p>
          ${numberField("阶段时长（秒）", `phase-${i}`, phase.durationSeconds, 1)}
          ${menuHtml(phase.recipeGuids, phase.id)}
          <div class="m-actions-row">${moveButtons("phase", i, config.phases.length)}
            ${action("删除阶段", "phase-remove", { "data-index": String(i) }, config.phases.length <= 2)}</div>
        </fieldset>`).join("")}
        <div class="m-actions-row">${action("添加阶段", "phase-add", {}, config.phases.length >= 64)}</div>`;
    } else {
      const player = config.hordeConfigs[playerIndex];
      const groups = waveGroups[playerIndex];
      if (!groups.some(group => group[0].id === activeWaveIds.get(playerIndex))) activeWaveIds.set(playerIndex, groups[0]?.[0].id ?? "");
      let start = 0;
      let tabStart = 0;
      fields.innerHTML = `<nav class="mode-editor-tabs" role="tablist" aria-label="Horde 编辑分类">${[["waves", "波次配置"], ["menus", "统一菜谱"], ["settings", "全局参数"], ["rules", "人数与周期"], ["presets", "智能配置与预设"]].map(([tab, label]) => action(label, "horde-tab", { "data-horde-tab": tab, role: "tab", "aria-selected": String(hordeTab === tab), "aria-controls": `horde-pane-${tab}`, id: `horde-tab-${tab}` })).join("")}</nav>
      <section data-horde-pane="menus" id="horde-pane-menus" role="tabpanel" aria-labelledby="horde-tab-menus" ${hordeTab !== "menus" ? "hidden" : ""}>${sharedMenuHtml()}</section>
      <section data-horde-pane="settings" id="horde-pane-settings" role="tabpanel" aria-labelledby="horde-tab-settings" ${hordeTab !== "settings" ? "hidden" : ""}>
      <section class="mode-section"><div class="mode-section-heading"><div><span class="mode-eyebrow">HORDE SETTINGS</span><h4>全人数共用参数</h4></div><span class="mode-badge">1P–4P 共用</span></div><div class="mode-stats-grid">
        ${options?.standaloneHorde ? numberField("最少同时订单", "minOrderCount", config.minOrderCount, 1, 10) + numberField("最多同时订单", "maxOrderCount", config.maxOrderCount, 1, 10) : ""}
        ${numberField("目标血量", "targetHealth", config.targetHealth, 1, 1000000)}
        ${numberField("修门速度", "targetRepairSpeed", config.targetRepairSpeed, 0, 1000000, "any")}
        ${numberField("单次修门阈值", "targetRepairThreshold", config.targetRepairThreshold, 0, 1000000, "any")}
        ${numberField("厨房血量", "kitchenHealth", config.kitchenHealth, 1, 1000000)}
      </div></section>${superSettingsHtml()}</section>
      <div class="mode-player-config" data-horde-player="${playerIndex + 1}" ${hordeTab === "settings" || hordeTab === "menus" ? "hidden" : ""}>
      <div class="mode-player-heading"><strong>人数方案</strong><span>先选游玩人数，再配置该人数下的波次</span></div>
      <div class="mode-player-tabs" role="tablist" aria-label="Horde 人数配置">
        ${config.hordeConfigs.map((_, i) => action(`${i + 1}人（${i + 1}P）`, "player", {
          "data-player": String(i), "data-horde-player": String(i + 1), role: "tab", "aria-selected": String(i === playerIndex),
          "aria-controls": "horde-player-panel", id: `horde-player-tab-${i}`,
        })).join("")}
      </div><section id="horde-player-panel" role="tabpanel" aria-labelledby="horde-player-tab-${playerIndex}">
        <div class="mode-player-context"><strong>正在编辑：${playerIndex + 1}人（${playerIndex + 1}P）方案</strong><span>${player.waves.length} 波 · ${groups.length} 个波次组 · 各人数独立配置</span></div>
        <section data-horde-pane="rules" id="horde-pane-rules" role="tabpanel" aria-labelledby="horde-tab-rules" ${hordeTab !== "rules" ? "hidden" : ""}>
        <section class="mode-section"><div class="mode-section-heading"><div><span class="mode-eyebrow">PLAYER ${playerIndex + 1}</span><h4>${playerIndex + 1}P 独立配置</h4></div><span class="mode-badge">${player.waves.length} 波 / ${groups.length} 组</span></div>
        ${numberField("修门花费上限", "repairCost", player.targetRepairCostMax, 0, 1000000)}
        <details class="mode-player-copy"><summary>复制到其他人数</summary><div class="m-actions-row"><span>复制当前人数到：</span>
          ${config.hordeConfigs.map((_, i) => i === playerIndex ? "" : `<label class="modal-check"><input type="checkbox" data-copy-player="${i}"> ${i + 1}P</label>`).join("")}
          ${action("复制并覆盖所选人数", "player-copy")}</div>
        <p class="modal-hint">复制包含修门花费、超级门规则、全部波次（含超级数量和逐门队列）、菜单及生成事件。其他人数配置独立保存。</p></details></section>
        ${doorRulesHtml()}</section><section data-horde-pane="presets" id="horde-pane-presets" role="tabpanel" aria-labelledby="horde-tab-presets" ${hordeTab !== "presets" ? "hidden" : ""}>${presetHtml()}</section>
        <section data-horde-pane="waves" id="horde-pane-waves" role="tabpanel" aria-labelledby="horde-tab-waves" ${hordeTab !== "waves" ? "hidden" : ""}>
        ${!enemies.length ? '<p role="alert">后端未返回 common04 敌人目录，无法新增或保存敌人，请重新加载关卡。</p>' : ""}
        <div class="mode-section-heading"><div><h4>波次选择 · ${playerIndex + 1}P 方案</h4><p class="modal-hint">下方仅切换当前人数的波次。相同的连续波次合为一组，单独编辑时可先拆分。</p></div></div>
        <nav class="mode-wave-tabs" role="tablist" aria-label="波次分组">${groups.map((group, g) => {
          const first = tabStart + 1; tabStart += group.length;
          return action(first === tabStart ? `第 ${first} 波` : `第 ${first}–${tabStart} 波`, "wave-tab", { "data-group": String(g), role: "tab", "aria-selected": String(activeWaveIds.get(playerIndex) === group[0].id), "aria-controls": `horde-wave-panel-${g}`, id: `horde-wave-tab-${g}` });
        }).join("")}</nav>
        <div class="mode-wave-list">${groups.map((group, g) => {
          const w = start;
          start += group.length;
          const wave = group[0];
          const key = `${playerIndex}:${wave.id}`;
          const label = group.length === 1 ? `第 ${w + 1} 波` : `第 ${w + 1}–${start} 波`;
          return `<section class="mode-wave-card" data-wave-row="${w}" data-group="${g}" id="horde-wave-panel-${g}" role="tabpanel" aria-labelledby="horde-wave-tab-${g}" ${activeWaveIds.get(playerIndex) !== wave.id ? "hidden" : ""}>
            <header class="mode-wave-summary"><span class="mode-wave-title"><span class="mode-badge mode-player-badge">${playerIndex + 1}P 方案</span>${label}<span class="mode-badge">共 ${group.length} 波</span></span>
              <span class="mode-wave-meta" data-wave-summary>${wave.intervalSeconds} 秒间隔 · ${wave.recipeGuids.length} 道菜谱 · ${wave.enemyGuids.length} 条事件 · 本波需 ${hordeWaveDishCount(wave, w + 1, player, config.hordeSuper, enemyCatalog) ?? "未知"} 道菜</span>
              <p class="mode-warning" data-opening-warning="${w}" hidden></p></header>
            <div class="mode-wave-content">
            <nav class="mode-wave-subtabs" role="tablist" aria-label="${label}配置分类">${[["setup", "窗口与出怪"], ["menu", "菜谱菜单"], ["preview", "波次预览"], ["manage", "分组管理"]].map(([tab, title]) => action(title, "wave-section", { "data-wave-section": tab, role: "tab", "aria-selected": String(waveTab === tab), "aria-controls": `horde-wave-${g}-${tab}`, id: `horde-wave-${g}-tab-${tab}` })).join("")}</nav>
            <section data-wave-pane="setup" id="horde-wave-${g}-setup" role="tabpanel" aria-labelledby="horde-wave-${g}-tab-setup" ${waveTab !== "setup" ? "hidden" : ""}>
             ${numberField("波次间隔（秒）", `wave-${w}`, wave.intervalSeconds)}
            <label class="m-field">本组生成方式<select data-wave-kind="${w}">
              <option value="random" ${!queueMode(wave) ? "selected" : ""}>随机事件 / 周期规则</option>
              <option value="queues" ${queueMode(wave) ? "selected" : ""}>逐门精确队列</option>
            </select></label>
            <p class="modal-hint">随机事件模式可在下方逐只选择怪物和时间；逐门精确队列按 1 级面包、2 级苹果、超级苹果的数量编译。</p>
            ${group.length > 1 ? `<p class="modal-hint mode-wave-group-edit">当前设置会同步应用到第 ${w + 1}–${start} 波。要只改第 ${w + 1} 波，请先${action("拆分本波并单独编辑", "group-split-current", { "data-group": String(g), "data-wave": String(w) })}。</p>` : ""}
            ${!queueMode(wave) && queueDrafts.has(waveKey(wave)) ? '<p class="mode-warning">已关闭逐门队列，沿用编译后的面包与苹果事件。随机模式下苹果需送 2 道菜，周期规则重新生效。</p>' : ""}
            ${!queueMode(wave) ? waveSuperHtml(wave, w) : ""}
            ${queueMode(wave) ? queueHtml(wave, w) : eventHtml(wave, w)}</section>
            <section data-wave-pane="menu" id="horde-wave-${g}-menu" role="tabpanel" aria-labelledby="horde-wave-${g}-tab-menu" ${waveTab !== "menu" ? "hidden" : ""}>${menuHtml(wave.recipeGuids, key)}</section>
            <section data-wave-pane="preview" id="horde-wave-${g}-preview" role="tabpanel" aria-labelledby="horde-wave-${g}-tab-preview" ${waveTab !== "preview" ? "hidden" : ""}><div class="mode-wave-preview" data-wave-preview="${g}" aria-live="polite"></div></section>
            <section data-wave-pane="manage" id="horde-wave-${g}-manage" role="tabpanel" aria-labelledby="horde-wave-${g}-tab-manage" ${waveTab !== "manage" ? "hidden" : ""}>
            <div class="mode-range-bar"><span>第 ${w + 1} 波至</span>
              <label class="m-field">结束波<input type="text" inputmode="numeric" data-range-end="${g}" value="${start}" aria-label="${esc(label)}的结束波"></label>
              ${action("应用范围", "group-resize", { "data-group": String(g) })}<span class="muted small">调整组内波数，后续波次顺延</span></div>
            <div class="mode-split-bar"><label class="m-field">单独编辑第几波<input type="text" inputmode="numeric" data-split-wave="${g}" value="${w + 1}" aria-label="从${esc(label)}拆出的波次"></label>
              ${action("拆出这一波", "group-split", { "data-group": String(g) }, group.length === 1)}</div>
            <div class="m-actions-row mode-wave-actions">${moveButtons("group", g, groups.length)}
              ${action("复制整组", "group-copy", { "data-group": String(g) }, player.waves.length + group.length > 128)}
              ${action("删除整组", "group-remove", { "data-group": String(g) }, groups.length <= 1)}</div>
            </section></div></section>`;
        }).join("")}</div>
        <div class="mode-section mode-new-group"><div><h4>新增波次组</h4><p class="modal-hint">从第 ${player.waves.length + 1} 波开始，填结束波即可一次添加多波。</p></div>
          <label class="m-field">结束波<input type="text" inputmode="numeric" data-new-end value="${Math.min(128, player.waves.length + 1)}" aria-label="新增波次组的结束波"></label>
          ${action("添加波次组", "wave-add", {}, player.waves.length >= 128)}</div>
      </section></section></div>`;
    }
    fields.insertAdjacentHTML("beforeend", `<p class="modal-hint">${options?.standaloneHorde ? "同时订单上下限与全部人数配置一起保存。" : "同时订单上下限使用本页「基础信息」中的当前值，一并保存。"}每份菜单须选 1–256 道菜谱。</p>`);
    if (config.gameMode !== "Horde") fields.querySelectorAll<HTMLElement>("[data-menu]").forEach(filterMenu);
    fields.querySelectorAll<HTMLDetailsElement>("[data-expand]").forEach(card => {
      card.addEventListener("toggle", () => expanded.set(card.dataset.expand!, card.open));
    });
    fields.querySelectorAll<HTMLSelectElement>("[data-super-mode]").forEach(select => {
      fields.querySelector<HTMLInputElement>(`[data-number="super-count-${select.dataset.superMode}"]`)!.disabled = select.value !== "override";
    });
    refreshPreviews();
  }

  function filterMenu(menu: HTMLElement): void {
    const query = menu.querySelector<HTMLInputElement>("[data-recipe-search]")!.value.trim().toLowerCase();
    let visible = 0;
    menu.querySelectorAll<HTMLElement>("[data-recipe-row]").forEach(row => {
      row.hidden = !row.dataset.search!.includes(query);
      if (!row.hidden) visible++;
    });
    menu.querySelector("[data-recipe-result]")!.textContent = `匹配 ${visible} 道；搜索不会取消已选菜谱。`;
    const waveRow = menu.closest<HTMLElement>("[data-wave-row]");
    const phaseRow = menu.closest<HTMLElement>("[data-phase]");
    const previous = waveRow ? config.hordeConfigs[playerIndex].waves[Number(waveRow.dataset.waveRow)].recipeGuids
      : config.phases[Number(phaseRow!.dataset.phase)].recipeGuids;
    const guids = menuSelection(menu, previous);
    menu.querySelector("[data-menu-count]")!.textContent = String(guids.length);
    menu.querySelector(".mode-selected-recipes")!.innerHTML = guids.length
      ? guids.map(guid => `<span>${esc(catalog.get(guid)?.nameZh || catalog.get(guid)?.nameEn || catalog.get(guid)?.id || guid)}</span>`).join("")
      : '<span class="muted">尚未选择菜谱，展开添加</span>';
  }

  function menuSelection(row: Element, previous: string[]): string[] {
    if (config.gameMode === "Horde") return [...previous];
    const selected = Array.from(row.querySelectorAll<HTMLInputElement>("[data-recipe]:checked"), input => input.value);
    // Checkbox rendering must not silently remove ordered duplicate menu entries.
    return [...previous.filter(guid => selected.includes(guid)), ...selected.filter(guid => !previous.includes(guid))];
  }

  // Flush every visible form before changing indexes or replacing DOM nodes.
  function collect(): void {
    const number = (key: string): number => fields.querySelector<HTMLInputElement>(`[data-number="${key}"]`)!.valueAsNumber;
    fields.querySelectorAll<HTMLDetailsElement>("[data-expand]").forEach(card => expanded.set(card.dataset.expand!, card.open));
    fields.querySelectorAll<HTMLInputElement>("[data-recipe-search]").forEach(input => searches.set(input.dataset.recipeSearch!, input.value));
    if (config.gameMode === "Dynamic") {
      fields.querySelectorAll<HTMLElement>("[data-phase]").forEach(row => {
        const i = Number(row.dataset.phase);
        config.phases[i].durationSeconds = number(`phase-${i}`);
        config.phases[i].recipeGuids = menuSelection(row, config.phases[i].recipeGuids);
      });
    } else {
      const presetInputs = Array.from(fields.querySelectorAll<HTMLSelectElement>("[data-preset-door]"));
      if (presetInputs.length) presetBindings.set(playerIndex, presetInputs.map(input => input.value));
      config.targetHealth = number("targetHealth");
      config.targetRepairSpeed = number("targetRepairSpeed");
      config.targetRepairThreshold = number("targetRepairThreshold");
      config.kitchenHealth = number("kitchenHealth");
      if (options?.standaloneHorde) {
        config.minOrderCount = number("minOrderCount");
        config.maxOrderCount = number("maxOrderCount");
      }
      if (fields.querySelector('[data-number="super-targetHealth"]')) {
        for (const key of Object.keys(HORDE_SUPER_DEFAULTS) as (keyof typeof HORDE_SUPER_DEFAULTS)[]) {
          superDraft[key] = number(`super-${key}`);
        }
      }
      if (fields.querySelector<HTMLInputElement>("[data-super-enable]")!.checked) config.hordeSuper = { ...superDraft };
      else if (config.hordeSuper != null) config.hordeSuper = null;
      const player = config.hordeConfigs[playerIndex];
      player.targetRepairCostMax = number("repairCost");
      const ruleRows = Array.from(fields.querySelectorAll<HTMLElement>("[data-door-rule]"));
      if (ruleRows.length || player.superDoorRules != null) player.superDoorRules = ruleRows.map(row => {
        const r = row.dataset.doorRule!;
        return { doorPath: row.querySelector<HTMLInputElement>("[data-door-path]")!.value,
          firstWave: number(`door-first-${r}`), everyNWaves: number(`door-every-${r}`),
          count: number(`door-count-${r}`), intervalSeconds: number(`door-interval-${r}`) };
      });
      fields.querySelectorAll<HTMLElement>("[data-wave-row]").forEach(row => {
        const w = Number(row.dataset.waveRow);
        const wave = player.waves[w];
        wave.intervalSeconds = number(`wave-${w}`);
        wave.recipeGuids = menuSelection(row, wave.recipeGuids);
        if (row.querySelector("[data-queue-panel]")) {
          wave.doorQueues = Array.from(row.querySelectorAll<HTMLElement>("[data-queue]")).filter(queueRow => queueRow.querySelector<HTMLInputElement>("[data-queue-enabled]")!.checked).map(queueRow => {
            const q = queueRow.dataset.queue!;
            return { doorPath: queueRow.querySelector<HTMLInputElement>("[data-queue-path]")!.value,
              normalCount: number(`queue-normal-${w}-${q}`), level2Count: number(`queue-level2-${w}-${q}`),
              superCount: number(`queue-super-${w}-${q}`), startTimeSeconds: number(`queue-start-${w}-${q}`),
              intervalSeconds: number(`queue-interval-${w}-${q}`) };
          });
          wave.superEnemyCount = 0;
          try {
            const compiled = compileHordeDoorQueues(wave, queueEnemyGuids, allSceneDoors);
            wave.enemyGuids = compiled.enemyGuids; wave.spawnTimes = compiled.spawnTimes;
          } catch { /* Invalid drafts stay editable; save validates before submitting. */ }
          shareGroup(waveGroups[playerIndex][Number(row.dataset.group)]);
          return;
        }
        const superMode = row.querySelector<HTMLSelectElement>("[data-super-mode]")!.value;
        const superCount = superMode === "disabled" ? -1 : superMode === "override" ? number(`super-count-${w}`) : 0;
        // Preserve legacy missing/null fields on no-op edits.
        if (superCount !== (wave.superEnemyCount ?? 0)) wave.superEnemyCount = superCount;
        wave.recipeGuids = menuSelection(row, wave.recipeGuids);
        const events = Array.from(row.querySelectorAll<HTMLElement>("[data-event]"));
        wave.enemyGuids = events.map(event => event.querySelector<HTMLSelectElement>("[data-enemy]")!.value);
        wave.spawnTimes = events.map(event => number(`spawn-${w}-${event.dataset.event}`));
        shareGroup(waveGroups[playerIndex][Number(row.dataset.group)]);
      });
    }
  }

  function shareGroup(group: HordeWave[]): void {
    const explicit = queueMode(group[0]);
    for (const wave of group) {
      if (explicit) queueEditing.add(waveKey(wave));
      else queueEditing.delete(waveKey(wave));
    }
    for (const wave of group.slice(1)) {
      wave.intervalSeconds = group[0].intervalSeconds;
      wave.recipeGuids = [...group[0].recipeGuids];
      wave.enemyGuids = [...group[0].enemyGuids];
      wave.spawnTimes = [...group[0].spawnTimes];
      if ((wave.spawnAfterIntro ?? false) !== (group[0].spawnAfterIntro ?? false)) wave.spawnAfterIntro = group[0].spawnAfterIntro ?? false;
      if (group[0].doorQueues != null) wave.doorQueues = group[0].doorQueues.map(queue => ({ ...queue }));
      else if (wave.doorQueues != null) wave.doorQueues = group[0].doorQueues;
      if ((wave.superEnemyCount ?? 0) !== (group[0].superEnemyCount ?? 0)) wave.superEnemyCount = group[0].superEnemyCount;
    }
  }

  function updateWaveSummary(row: HTMLElement | null): void {
    if (!row) return;
    const interval = row.querySelector<HTMLInputElement>(`[data-number="wave-${row.dataset.waveRow}"]`)!.value;
    const menu = row.querySelector<HTMLElement>("[data-menu]")!;
    const wave = config.hordeConfigs[playerIndex].waves[Number(row.dataset.waveRow)];
    const dishes = hordeWaveDishCount(wave, Number(row.dataset.waveRow) + 1, config.hordeConfigs[playerIndex], config.hordeSuper, enemyCatalog);
    row.querySelector<HTMLElement>("[data-wave-summary]")!.textContent = `${interval || "—"} 秒间隔 · ${menu.querySelector("[data-menu-count]")!.textContent} 道菜谱 · ${row.querySelector("[data-queue-panel]") ? `${wave.enemyGuids.length} 条队列事件` : `${row.querySelectorAll("[data-event]").length} 条事件`} · 本波需 ${dishes ?? "未知"} 道菜`;
  }

  function validate(): void {
    const integer = (value: number, min: number, max: number): boolean => Number.isInteger(value) && value >= min && value <= max;
    if (!integer(config.minOrderCount, 1, 10) || !integer(config.maxOrderCount, config.minOrderCount, 10)) {
      throw new Error("基础信息的订单数量须满足 1 ≤ 最少订单 ≤ 最多订单 ≤ 10。");
    }
    for (const [name, value] of [["目标血量", config.targetHealth], ["厨房血量", config.kitchenHealth]] as const) {
      if (!integer(value, 1, 1000000)) throw new Error(`${name}须为 1–1000000 的整数。`);
    }
    for (const value of [config.targetRepairSpeed, config.targetRepairThreshold]) {
      if (!Number.isFinite(value) || value < 0 || value > 1000000) throw new Error("修门参数须在 0–1000000 之间。");
    }
    let total = 0;
    const checkMenu = (guids: string[], label: string): void => {
      if (!guids.length || guids.length > 256) throw new Error(`${label}：请选择 1–256 道菜谱。`);
      total += guids.length;
    };
    if (config.gameMode === "Dynamic") {
      if (config.phases.length < 2 || config.phases.length > 64) throw new Error("Dynamic 须有 2–64 个阶段。");
      config.phases.forEach((phase, i) => {
        if (!integer(phase.durationSeconds, 1, 86400)) throw new Error(`阶段 ${i + 1}：时长须为 1–86400 秒的整数。`);
        checkMenu(phase.recipeGuids, `阶段 ${i + 1}`);
      });
    } else {
      validateHordeSuper(config, sceneDoors);
      config.hordeConfigs.forEach((player, p) => {
        if (!integer(player.targetRepairCostMax, 0, 1000000)) throw new Error(`${p + 1}P：修门花费上限须为 0–1000000 的整数。`);
        if (!player.waves.length || player.waves.length > 128) throw new Error(`${p + 1}P：须有 1–128 波。`);
        player.waves.forEach((wave, w) => {
          const label = `${p + 1}P 第 ${w + 1} 波`;
          if (wave.doorQueues?.length || queueEditing.has(`${p}:${wave.id}`)) {
            if (!config.hordeSuper) throw new Error(`${label}：逐门队列需要启用「全局参数」中的超级参数后再保存。`);
            try {
              const compiled = compileHordeDoorQueues(wave, queueEnemyGuids, allSceneDoors);
              wave.doorQueues = compiled.doorQueues; wave.enemyGuids = compiled.enemyGuids; wave.spawnTimes = compiled.spawnTimes;
            } catch (error) { throw new Error(`${label}：${error instanceof Error ? error.message : error}`); }
          }
          if (!integer(wave.intervalSeconds, 0, 86400)) throw new Error(`${label}：间隔须为 0–86400 秒的整数。`);
          checkMenu(wave.recipeGuids, label);
          if (!wave.enemyGuids.length || wave.enemyGuids.length > 256 || wave.enemyGuids.length !== wave.spawnTimes.length) throw new Error(`${label}：须有 1–256 条完整生成事件。`);
          wave.enemyGuids.forEach((guid, e) => {
            if (!enemyCatalog.has(guid)) throw new Error(`${label} 事件 ${e + 1}：请选择 common04 目录中的敌人。`);
            if (!integer(wave.spawnTimes[e], 0, 86400)) throw new Error(`${label} 事件 ${e + 1}：生成时间须为 0–86400 秒的整数。`);
          });
          if (hordeOpeningIssues(wave, enemyCatalog, player, config.hordeSuper).length) throw new Error(`${label}：首怪不能吃两道菜，请在「统一菜谱」中修正首怪，或调整出怪顺序 / 超级菜数。`);
          total += wave.enemyGuids.length;
        });
      });
    }
    if (total > 32768) throw new Error("全部菜谱与敌人条目合计不能超过 32768 条。");
  }

  const newId = (prefix: string, rows: { id: string }[]): string => {
    let n = 1;
    while (rows.some(row => row.id === `${prefix}_${n}`)) n++;
    return `${prefix}_${n}`;
  };
  const move = <T,>(values: T[], index: number, next: number): void => {
    [values[index], values[next]] = [values[next], values[index]];
  };
  function handleInput(event: Event): void {
    const input = event.target;
    if (input instanceof HTMLInputElement && input.matches("[data-recipe-search]")) {
      searches.set(input.dataset.recipeSearch!, input.value);
      filterMenu(input.closest<HTMLElement>("[data-menu]")!);
    } else if (!(input instanceof HTMLInputElement && input.matches("[data-copy-player], [data-range-end], [data-split-wave], [data-new-end]"))
      && !(input instanceof Element && input.matches("[data-preset-door]"))
      && !(input instanceof Element && input.closest("[data-batch]"))) {
      if (input instanceof HTMLInputElement && input.closest("[data-queue]") && !input.matches("[data-queue-enabled]")) {
        input.closest("[data-queue]")!.querySelector<HTMLInputElement>("[data-queue-enabled]")!.checked = true;
      }
      markDirty();
      if (input instanceof HTMLInputElement && input.matches("[data-recipe]")) filterMenu(input.closest<HTMLElement>("[data-menu]")!);
      if (input instanceof Element) updateWaveSummary(input.closest<HTMLElement>("[data-wave-row]"));
      collect();
      if (input instanceof HTMLInputElement && input.matches("[data-super-enable]")) draw();
      else {
        if (input instanceof Element) updateWaveSummary(input.closest<HTMLElement>("[data-wave-row]"));
        refreshPreviews();
      }
    }
  }
  function handleChange(event: Event): void {
    const input = event.target;
    if (input instanceof HTMLSelectElement) {
      if (input.matches("[data-preset-door]")) {
        presetBindings.set(playerIndex, Array.from(fields.querySelectorAll<HTMLSelectElement>("[data-preset-door]"), input => input.value));
        return;
      }
      if (input.matches("[data-wave-kind]")) {
        const wave = config.hordeConfigs[playerIndex].waves[Number(input.dataset.waveKind)];
        collect(); // The old panel still exists: flush it before changing mode.
        const group = waveGroups[playerIndex][Number(input.closest<HTMLElement>("[data-group]")!.dataset.group)];
        if (input.value === "queues") {
          config.hordeSuper ??= { ...superDraft };
          queueEditing.add(waveKey(wave));
          wave.doorQueues = queueDrafts.get(waveKey(wave))?.map(queue => ({ ...queue })) ?? [{
            doorPath: allSceneDoors?.[0]?.doorPath ?? "", normalCount: 1, level2Count: 0, superCount: 0, intervalSeconds: 5, startTimeSeconds: 0,
          }];
          wave.superEnemyCount = 0;
          try {
            const compiled = compileHordeDoorQueues(wave, queueEnemyGuids, allSceneDoors);
            wave.enemyGuids = compiled.enemyGuids; wave.spawnTimes = compiled.spawnTimes;
          } catch { /* The queue preview explains incomplete door bindings. */ }
        } else {
          queueDrafts.set(waveKey(wave), (wave.doorQueues ?? []).map(queue => ({ ...queue })));
          wave.doorQueues = [];
          if (wave.spawnAfterIntro) wave.spawnAfterIntro = false;
          group.forEach(value => queueEditing.delete(waveKey(value)));
        }
        shareGroup(group);
        markDirty(); draw();
        if (input.value === "random") say("已回到随机模式：沿用编译后的敌人和时间。苹果需送 2 道菜，门分配随机，周期规则重新生效。尚未保存。");
        return;
      }
      markDirty();
      if (input.matches("[data-door-choice]")) {
        input.closest<HTMLElement>("[data-door-rule]")!.querySelector<HTMLInputElement>("[data-door-path]")!.value = input.value;
      }
      if (input.matches("[data-super-mode]")) {
        fields.querySelector<HTMLInputElement>(`[data-number="super-count-${input.dataset.superMode}"]`)!.disabled = input.value !== "override";
      }
      collect();
      updateWaveSummary(input.closest<HTMLElement>("[data-wave-row]"));
      refreshPreviews();
    }
  }
  for (const [type, handler] of [["input", handleInput], ["change", handleChange], ["click", handleAction]] as const) {
    fields.addEventListener(type, event => {
      try { handler(event); }
      catch (error) { say(`操作失败，${error instanceof Error ? error.message : error}。请检查当前输入后重试。`, true); }
    });
  }
  form.addEventListener("submit", event => event.preventDefault());
  fields.addEventListener("keydown", event => {
    if (!["ArrowLeft", "ArrowRight", "Home", "End"].includes(event.key)) return;
    const target = event.target instanceof Element ? event.target.closest<HTMLButtonElement>('button[role="tab"]') : null;
    if (!target) return;
    const tabs = Array.from(target.parentElement!.querySelectorAll<HTMLButtonElement>('button[role="tab"]'));
    const i = tabs.indexOf(target);
    const next = event.key === "Home" ? 0 : event.key === "End" ? tabs.length - 1 : (i + (event.key === "ArrowRight" ? 1 : -1) + tabs.length) % tabs.length;
    event.preventDefault();
    const id = tabs[next].id;
    tabs[next].click();
    fields.querySelector<HTMLButtonElement>(`#${id}`)?.focus();
  });
  function handleAction(event: Event): void {
    const button = event.target instanceof Element ? event.target.closest<HTMLButtonElement>("[data-action]") : null;
    if (!button || button.disabled || saving) return;
    const command = button.dataset.action!;
    if (command.startsWith("recipes-")) {
      const menu = button.closest<HTMLElement>("[data-menu]")!;
      menu.querySelectorAll<HTMLInputElement>("[data-recipe-row]:not([hidden]) [data-recipe]").forEach(input => input.checked = command === "recipes-select");
      filterMenu(menu);
      updateWaveSummary(menu.closest<HTMLElement>("[data-wave-row]"));
      markDirty();
      collect();
      refreshPreviews();
      return;
    }
    collect();
    if (command === "horde-tab" || command === "wave-tab" || command === "wave-section" || command === "shared-menu-open") {
      if (command === "horde-tab") hordeTab = button.dataset.hordeTab!;
      if (command === "shared-menu-open") hordeTab = "menus";
      if (command === "wave-tab") activeWaveIds.set(playerIndex, waveGroups[playerIndex][Number(button.dataset.group)][0].id);
      if (command === "wave-section") waveTab = button.dataset.waveSection!;
      draw();
      return;
    }
    if (command === "shared-menu-edit" || command === "shared-menu-apply") {
      const apply = (guids: string[]): void => {
        sharedRecipeGuids = [...guids];
        config.hordeConfigs.forEach(player => player.waves.forEach(wave => wave.recipeGuids = [...guids]));
        markDirty();
        draw();
        say(`已将统一菜单（${guids.length} 道）应用到全部 1P–4P、所有窗口与波次；保存模式配置后写入。`);
      };
      if (command === "shared-menu-apply") {
        if (!sharedRecipeGuids.length) return say("请先选择统一菜谱，再应用到全部波次。", true);
        if (!confirm("将统一菜单覆盖到全部 1P–4P 的所有波次草稿？")) return;
        apply(sharedRecipeGuids);
      } else {
        void openRecipesDialog({ setName, menu: {
          title: "统一菜谱 · 应用到全部 1P–4P / 所有窗口 / 所有波次", recipes, recipeGuids: [...sharedRecipeGuids],
          onConfirm: apply,
        } }).catch(error => say(`菜谱弹窗加载失败：${error instanceof Error ? error.message : error}`, true));
      }
      return;
    }
    if (command === "opening-fix") {
      try {
        const changes: { wave: HordeWave; enemyGuids: string[]; spawnTimes: number[]; doorQueues?: HordeDoorQueue[] }[] = [];
        config.hordeConfigs.forEach((player, p) => player.waves.forEach((wave, w) => {
          const issues = hordeOpeningIssues(wave, enemyCatalog, player, config.hordeSuper);
          if (!issues.length) return;
          if (wave.doorQueues?.length) {
            const copy = copyHordeWave(wave);
            for (const i of issues) {
              const queue = copy.doorQueues![i];
              queue.normalCount++;
              if (queue.level2Count) queue.level2Count--;
              else queue.superCount--;
            }
            const compiled = compileHordeDoorQueues(copy, queueEnemyGuids, allSceneDoors);
            changes.push({ wave, ...compiled });
          } else {
            const preview = previewHordeWave(wave, w + 1, player, config.hordeSuper, enemyCatalog);
            if (preview.doors.some(door => door.eventIndices.some(i => issues.includes(i)))) {
              throw new Error(`${p + 1}P 第 ${w + 1} 波的周期首怪使用两道菜的超级苹果，请在「全局参数」修改超级送菜次数，或调整本波超级数量。`);
            }
            if (!singleDishEnemy) throw new Error("目录缺少单菜敌人 unbread_a / unbread_b，请刷新敌人目录后重试。");
            const enemyGuids = [...wave.enemyGuids];
            issues.forEach(i => enemyGuids[i] = singleDishEnemy.guid);
            changes.push({ wave, enemyGuids, spawnTimes: [...wave.spawnTimes] });
          }
        }));
        changes.forEach(({ wave, enemyGuids, spawnTimes, doorQueues }) => {
          wave.enemyGuids = enemyGuids;
          wave.spawnTimes = spawnTimes;
          if (doorQueues) wave.doorQueues = doorQueues;
        });
        // Periodic replacement can make only some waves in an otherwise equal
        // editing group need a fix. Preserve those differences on the next collect.
        waveGroups.forEach((groups, p) => {
          waveGroups[p] = groups.flatMap(group => {
            const parts: HordeWave[][] = [];
            for (const wave of group) {
              const previous = parts.at(-1);
              if (previous && hordeWaveSignature(previous[0]) === hordeWaveSignature(wave)) previous.push(wave);
              else parts.push([wave]);
            }
            return parts;
          });
        });
        if (changes.length) markDirty();
        draw();
        say(`已修正 ${changes.length} 波的双菜首怪；总怪数和出怪时间保留，实际总菜量已更新。保存模式配置后写入。`);
      } catch (error) { say(error instanceof Error ? error.message : String(error), true); }
      return;
    }
    if (command === "smart-config") {
      if (!sharedRecipeGuids.length) { say("请先在「统一菜谱」选择至少一道菜，再执行智能配置。", true); return; }
      openHordeSmartConfigDialog(config, sharedRecipeGuids, candidate => {
        config.hordeConfigs = candidate.hordeConfigs;
        config.hordeSuper = candidate.hordeSuper;
        config.hordeSmartConfig = candidate.hordeSmartConfig;
        if (config.hordeSuper) Object.assign(superDraft, config.hordeSuper);
        queueEditing.clear(); queueDrafts.clear();
        config.hordeConfigs.forEach((player, p) => {
          waveGroups[p] = player.waves.map(wave => [wave]);
          activeWaveIds.set(p, player.waves[0].id);
        });
        hordeTab = "waves"; waveTab = "setup";
        markDirty(); draw();
        say("智能候选已应用到编辑草稿；可继续逐门微调，点击「保存模式配置」后统一写入并回读确认。");
      }, playerIndex, allSceneDoors);
      return;
    }
    if (command === "menu-edit") {
      const row = button.closest<HTMLElement>("[data-wave-row]")!;
      const group = waveGroups[playerIndex][Number(row.dataset.group)];
      const wave = group[0];
      const waveLabel = row.querySelector(".mode-wave-title")!.textContent!;
      void openRecipesDialog({ setName, menu: {
        title: `${playerIndex + 1}P · ${waveLabel} · 菜谱`, recipes, recipeGuids: [...wave.recipeGuids],
        onConfirm: guids => {
          wave.recipeGuids = [...guids];
          shareGroup(group);
          markDirty();
          draw();
        },
      } }).catch(error => say(`菜谱弹窗加载失败：${error instanceof Error ? error.message : error}`, true));
      return;
    }
    const index = Number(button.dataset.index);
    const waveIndex = Number(button.dataset.wave);
    if (command === "door-refresh" || command === "auto-door-refresh") {
      button.disabled = true;
      say("正在重新读取目标场景的门列表…");
      void loadSceneDoors().then(() => {
        if (!host.isConnected) return;
        // Read again after the request so edits made while it was pending survive.
        collect();
        draw();
        say(sceneDoorStatus, allSceneDoors === null);
      }).catch(error => {
        say(`刷新场景门失败，${error instanceof Error ? error.message : error}。可再次点击刷新。`, true);
      }).finally(() => { button.disabled = false; });
      return;
    }
    if (command === "player") {
      playerIndex = Number(button.dataset.player);
      draw();
      return;
    }
    if (command === "nine-preset") {
      const player = config.hordeConfigs[playerIndex];
      const bindings = presetBindings.get(playerIndex) ?? [];
      let waves: HordeWave[];
      try {
        waves = nineWaveHordePreset(bindings.slice(0, 4), bindings[4], player.waves[0]?.recipeGuids ?? [], queueEnemyGuids,
          allSceneDoors, player.waves.map(wave => wave.intervalSeconds));
      } catch (error) { return say(error instanceof Error ? error.message : String(error), true); }
      if (!confirm(`用九波逐门预设覆盖当前 ${playerIndex + 1}P 的全部波次草稿？将保留第一波菜单并复制到九波。其他人数波次不变；若未启用超级参数，将启用参数草稿供队列运行，不会自动保存。`)) return;
      config.hordeSuper ??= { ...superDraft };
      player.waves.forEach(wave => { queueEditing.delete(waveKey(wave)); queueDrafts.delete(waveKey(wave)); });
      player.waves = waves;
      waveGroups[playerIndex] = waves.map(wave => [wave]);
      activeWaveIds.set(playerIndex, waves[0].id);
      hordeTab = "waves";
      waveTab = "setup";
      waves.forEach((wave, i) => expanded.set(waveKey(wave), i === 0));
    } else if (command === "queue-add" || command === "queue-remove") {
      const wave = config.hordeConfigs[playerIndex].waves[waveIndex];
      const queues = wave.doorQueues ?? [];
      if (command === "queue-add") {
        if (queues.length >= 256) return say("每波最多配置 256 条逐门队列。", true);
        wave.doorQueues = [...queues, { doorPath: "",
          normalCount: 1, level2Count: 0, superCount: 0, intervalSeconds: 5, startTimeSeconds: 0 }];
      } else {
        const queueRow = button.closest<HTMLElement>("[data-queue]")!;
        const enabled = Array.from(button.closest<HTMLElement>("[data-queue-panel]")!.querySelectorAll<HTMLInputElement>("[data-queue-enabled]:checked"));
        const queueIndex = enabled.indexOf(queueRow.querySelector<HTMLInputElement>("[data-queue-enabled]")!);
        if (queueIndex >= 0) queues.splice(queueIndex, 1);
      }
      queueEditing.add(waveKey(wave));
    } else if (command === "door-add") {
      const player = config.hordeConfigs[playerIndex];
      const rules = player.superDoorRules ?? [];
      if (rules.length >= 256) return say("每个人数最多配置 256 条超级门规则。", true);
      const doorPath = sceneDoors?.find(path => !rules.some(rule => rule.doorPath === path)) ?? "";
      player.superDoorRules = [...rules, { doorPath, firstWave: 1, everyNWaves: 1, count: 1, intervalSeconds: 0 }];
    } else if (command === "door-remove") {
      config.hordeConfigs[playerIndex].superDoorRules?.splice(index, 1);
    } else if (command === "player-copy") {
      const targets = Array.from(fields.querySelectorAll<HTMLInputElement>("[data-copy-player]:checked"), input => Number(input.dataset.copyPlayer));
      if (!targets.length) return say("请先选择要覆盖的目标人数。", true);
      if (!confirm(`将当前 ${playerIndex + 1}P 的完整配置覆盖到 ${targets.map(p => `${p + 1}P`).join("、")}？`)) return;
      targets.forEach(p => {
        config.hordeConfigs[p].waves.forEach(wave => { queueEditing.delete(`${p}:${wave.id}`); queueDrafts.delete(`${p}:${wave.id}`); });
        config.hordeConfigs[p] = JSON.parse(JSON.stringify(config.hordeConfigs[playerIndex]));
        // Copied player waves are manual copies, not outputs of the target player's profile.
        if (inspectHordeSmartProfile(config.hordeSmartConfig).kind === "valid") config.hordeSmartConfig!.players[p].waves = [];
        config.hordeConfigs[playerIndex].waves.forEach(wave => {
          if (queueMode(wave)) queueEditing.add(`${p}:${wave.id}`);
        });
        let start = 0;
        waveGroups[p] = waveGroups[playerIndex].map(group => {
          const copy = config.hordeConfigs[p].waves.slice(start, start + group.length);
          start += group.length;
          return copy;
        });
        activeWaveIds.delete(p);
      });
    } else if (command === "phase-add") {
      config.phases.push({ id: newId("phase", config.phases), durationSeconds: 240, recipeGuids: [] });
    } else if (command === "wave-add") {
      const waves = config.hordeConfigs[playerIndex].waves;
      const end = Number(fields.querySelector<HTMLInputElement>("[data-new-end]")!.value.trim());
      if (!Number.isInteger(end) || end <= waves.length || end > 128) return say(`新增结束波须为 ${waves.length + 1}–128 的整数。`, true);
      const group: HordeWave[] = [];
      while (waves.length < end) {
        const wave: HordeWave = { id: newId("wave", waves), intervalSeconds: 5, recipeGuids: [], enemyGuids: [], spawnTimes: [] };
        waves.push(wave);
        group.push(wave);
      }
      waveGroups[playerIndex].push(group);
      activeWaveIds.set(playerIndex, group[0].id);
      waveTab = "manage";
      expanded.set(`${playerIndex}:${group[0].id}`, true);
    } else if (command.startsWith("group-")) {
      const groups = waveGroups[playerIndex];
      const g = Number(button.dataset.group ?? button.dataset.index);
      const group = groups[g];
      const waves = config.hordeConfigs[playerIndex].waves;
      const start = groups.slice(0, g).reduce((sum, item) => sum + item.length, 0);
      if (command === "group-split-current") {
        const selected = Number(button.dataset.wave);
        const offset = selected - start;
        if (!Number.isInteger(offset) || offset < 0 || offset >= group.length) return say("找不到要独立编辑的波次。", true);
        const parts = [group.slice(0, offset), group.slice(offset, offset + 1), group.slice(offset + 1)].filter(part => part.length);
        groups.splice(g, 1, ...parts);
        activeWaveIds.set(playerIndex, group[offset].id);
        waveTab = "setup";
        for (const part of parts) expanded.set(`${playerIndex}:${part[0].id}`, part[0] === group[offset]);
      } else if (command === "group-resize") {
        const end = Number(fields.querySelector<HTMLInputElement>(`[data-range-end="${g}"]`)!.value.trim());
        const max = 128 - waves.length + start + group.length;
        if (!Number.isInteger(end) || end < start + 1 || end > max) return say(`结束波须为 ${start + 1}–${max} 的整数；每个人数最多 128 波。`, true);
        const count = end - start;
        if (count === group.length) return say("范围没有变化。");
        if (!confirm(`将第 ${start + 1}–${start + group.length} 波调整为第 ${start + 1}–${end} 波？\n本组${count > group.length ? "新增波次继承当前配置" : "末尾波次将被删除"}；总波数变为 ${waves.length + count - group.length}，后续波次编号顺延。`)) return;
        while (group.length < count) {
          const copy = copyHordeWave(group[0], newId("wave", waves));
          if (queueMode(group[0])) queueEditing.add(waveKey(copy));
          group.push(copy);
          waves.push(copy);
        }
        group.splice(count).forEach(wave => { queueEditing.delete(waveKey(wave)); queueDrafts.delete(waveKey(wave)); });
      } else if (command === "group-split") {
        const split = Number(fields.querySelector<HTMLInputElement>(`[data-split-wave="${g}"]`)!.value.trim());
        if (!Number.isInteger(split) || split < start + 1 || split > start + group.length) return say(`请选择本组内第 ${start + 1}–${start + group.length} 波。`, true);
        const offset = split - start - 1;
        const parts = [group.slice(0, offset), group.slice(offset, offset + 1), group.slice(offset + 1)].filter(part => part.length);
        groups.splice(g, 1, ...parts);
        activeWaveIds.set(playerIndex, group[offset].id);
        for (const part of parts) expanded.set(`${playerIndex}:${part[0].id}`, part[0] === group[offset]);
      } else if (command === "group-copy") {
        if (waves.length + group.length > 128) return say("复制后超过 128 波，请缩小波次组。", true);
        const copies = group.map(wave => {
          const copy = copyHordeWave(wave, newId("wave", waves));
          if (queueMode(wave)) queueEditing.add(waveKey(copy));
          waves.push(copy);
          return copy;
        });
        groups.splice(g + 1, 0, copies);
        activeWaveIds.set(playerIndex, copies[0].id);
        expanded.set(`${playerIndex}:${copies[0].id}`, true);
      } else if (command === "group-remove") {
        if (groups.length <= 1 || !confirm(`删除第 ${start + 1}–${start + group.length} 波（共 ${group.length} 波）？后续波次编号将顺延。`)) return;
        groups.splice(g, 1);
        activeWaveIds.set(playerIndex, groups[Math.min(g, groups.length - 1)][0].id);
        group.forEach(wave => { queueEditing.delete(waveKey(wave)); queueDrafts.delete(waveKey(wave)); });
      } else {
        const next = g + (command.endsWith("up") ? -1 : 1);
        if (next < 0 || next >= groups.length) return;
        move(groups, g, next);
      }
      config.hordeConfigs[playerIndex].waves = groups.flat();
    } else if (command === "event-add" || command === "event-batch") {
      const wave = config.hordeConfigs[playerIndex].waves[waveIndex];
      if (!defaultEnemy) return say("目录缺少默认苹果敌人 unbread_c，无法新增事件。", true);
      const number = (key: string): number => fields.querySelector<HTMLInputElement>(`[data-number="${key}-${waveIndex}"]`)!.valueAsNumber;
      const count = command === "event-add" ? 1 : number("batch-count");
      const start = command === "event-add" ? wave.spawnTimes.at(-1) ?? 0 : number("batch-start");
      const interval = command === "event-add" ? 0 : number("batch-interval");
      if (!Number.isInteger(count) || count < 1 || wave.enemyGuids.length + count > 256
        || !Number.isInteger(start) || start < 0 || !Number.isInteger(interval) || interval < 0
        || interval > 86400 || start + (count - 1) * interval > 86400) {
        return say("批量新增须使用非负整数时间和正整数数量；每波最多 256 条，最后生成时间不得超过 86400 秒。", true);
      }
      for (let i = 0; i < count; i++) {
        const time = start + i * interval;
        const couldOpen = !wave.spawnTimes.length || time < Math.min(...wave.spawnTimes);
        wave.enemyGuids.push(couldOpen && singleDishEnemy ? singleDishEnemy.guid : defaultEnemy.guid);
        wave.spawnTimes.push(time);
      }
    } else {
      const rows = command.startsWith("phase-") ? config.phases : config.hordeConfigs[playerIndex].waves;
      if (command.startsWith("event-")) {
        const wave = config.hordeConfigs[playerIndex].waves[waveIndex];
        if (command.endsWith("remove")) {
          wave.enemyGuids.splice(index, 1);
          wave.spawnTimes.splice(index, 1);
        } else {
          const next = index + (command.endsWith("up") ? -1 : 1);
          move(wave.enemyGuids, index, next);
          move(wave.spawnTimes, index, next);
        }
      } else if (command.endsWith("remove")) rows.splice(index, 1);
      else {
        const next = index + (command.endsWith("up") ? -1 : 1);
        if (command.startsWith("phase-")) move(config.phases, index, next);
        else move(config.hordeConfigs[playerIndex].waves, index, next);
      }
    }
    if (config.gameMode === "Horde") {
      waveGroups[playerIndex].forEach(shareGroup);
      config.hordeConfigs[playerIndex].waves = waveGroups[playerIndex].flat();
      if (inspectHordeSmartProfile(config.hordeSmartConfig).kind === "valid") {
        config.hordeSmartConfig!.players.forEach((player, p) => {
          const ids = new Set(config.hordeConfigs[p].waves.map(wave => wave.id));
          player.waves = player.waves.filter(wave => ids.has(wave.waveId));
        });
      }
    }
    markDirty();
    draw();
  }

  async function save(): Promise<void> {
    if (loading || saving || switching) return;
    let writeStarted = false;
    let writeAcknowledged = false;
    try {
      collect();
      const min = page.querySelector<HTMLInputElement>("#cfg-minOrderCount, #f-minOrderCount");
      const max = page.querySelector<HTMLInputElement>("#cfg-maxOrderCount, #f-maxOrderCount");
      if (!options?.standaloneHorde) {
        config.minOrderCount = min ? min.valueAsNumber : detail.minOrderCount;
        config.maxOrderCount = max ? max.valueAsNumber : detail.maxOrderCount;
      }
      validate();
      saving = true;
      updateSwitch();
      fields.disabled = true;
      saveButton.disabled = true;
      saveButton.textContent = "正在保存…";
      form.setAttribute("aria-busy", "true");
      say("正在保存全部模式配置并同步原生资产…");
      writeStarted = true;
      await updateLevelModeConfig(config);
      writeAcknowledged = true;
      say("原生资产已写入，正在回读核对…");
      const saved = await fetchLevelModeConfig(assetPath);
      for (const key of ["gameMode", "phases", "hordeConfigs", "hordeSuper", "hordeSmartConfig", "targetHealth", "targetRepairSpeed", "targetRepairThreshold", "kitchenHealth", "minOrderCount", "maxOrderCount"] as const) {
        if (!sameModeReadback(saved[key], config[key], key)) throw new Error("模式配置回读不一致。");
      }
      detail.minOrderCount = config.minOrderCount;
      detail.maxOrderCount = config.maxOrderCount;
      detail.targetHealth = config.targetHealth;
      detail.targetRepairSpeed = config.targetRepairSpeed;
      detail.targetRepairThreshold = config.targetRepairThreshold;
      detail.kitchenHealth = config.kitchenHealth;
      if (config.gameMode === "Horde") detail.configs.forEach((p, i) => p.targetRepairCostMax = config.hordeConfigs[i].targetRepairCostMax);
      for (const input of [min, max]) if (input) initialValues.set(input, inputValue(input));
      dirty = false;
      host.dataset.dirty = "0";
      options?.onSaved?.();
      say("模式配置已保存并回读确认，原生资产已同步。可继续编辑并再次保存。");
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      if (writeAcknowledged) {
        say(`保存已提交，回读未确认。当前编辑已保留，请先核对已保存配置。 ${message}`, true);
      } else if (writeStarted && (error instanceof TypeError || (error instanceof DOMException && error.name === "TimeoutError"))) {
        say("未收到保存确认。当前编辑已保留，Unity 可能仍在处理，请先核对已保存配置再决定是否重试。", true);
      } else {
        say(`保存失败。当前编辑已保留。 ${message}`, true);
      }
    } finally {
      saving = false;
      fields.disabled = false;
      saveButton.disabled = false;
      saveButton.textContent = "保存模式配置";
      form.setAttribute("aria-busy", "false");
      updateSwitch();
    }
  }
  draw();
}
