import { fetchHealthInfo, previewHordeSmartConfig } from "./api";
import { closeModal, openModal } from "./modals";
import { cancelBtnHtml, mBtnHtml, primaryBtnHtml } from "./ui/views/button";
import { compileHordeDoorQueues, hordeQueueEnemyGuids, inspectHordeSmartProfile } from "./hordeModeLogic";
import type { HordeSceneDoor } from "./hordeModeLogic";
import type { HordeSmartConfig, HordeSmartPreviewRequest, HordeSmartPreviewResponse, HordeSmartScope,
  HordeSmartWaveOverride, HordeWave, LevelModeConfig } from "./types";

const clone = <T,>(value: T): T => structuredClone(value);
const esc = (value: unknown): string => String(value ?? "").replace(/&/g, "&amp;")
  .replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");

export function defaultHordeSmartConfig(): HordeSmartConfig {
  return { version: 1, waveCount: 9, firstSpawnDelaySeconds: 5, staggerMinSeconds: 2, staggerMaxSeconds: 5,
    players: [70, 80, 90, 100].map(difficulty => ({ difficulty, waves: [] })) };
}

/** An isolated candidate editor. No parent draft or asset is touched before onApply. */
export function openHordeSmartConfigDialog(original: LevelModeConfig, recipeGuids: string[],
  onApply: (candidate: LevelModeConfig) => void, initialPlayerIndex = 0, sceneDoors: readonly HordeSceneDoor[] | null = null): void {
  const profile = inspectHordeSmartProfile(original.hordeSmartConfig);
  const queueEnemyGuids = hordeQueueEnemyGuids(original.enemies ?? []);
  const hasSavedProfile = profile.kind === "valid";
  let settings = clone(hasSavedProfile ? original.hordeSmartConfig! : defaultHordeSmartConfig());
  let candidate: HordeSmartPreviewResponse | null = null;
  let lastRequest: HordeSmartPreviewRequest | null = null;
  let selectedPlayer = Number.isInteger(initialPlayerIndex) && initialPlayerIndex >= 0 && initialPlayerIndex < 4 ? initialPlayerIndex : 0;
  let selectedWave = 0;
  let busy = false;
  let closed = false;
  let available = false;
  // Only newly generated waves must remain fresh as a batch. Inspected historical
  // waves may intentionally stay hand-authored while a single different wave changes.
  const generatedThisSession = new Set<string>();
  const manuallyEditedThisSession = new Set<string>();
  const generatedKey = (player: number, waveId: string): string => `${player}:${waveId}`;
  const staleGenerated = (result: HordeSmartPreviewResponse): boolean => result.stats.some(stats =>
    generatedThisSession.has(generatedKey(stats.playerIndex, stats.waveId)) && stats.sourceChanged);
  let serial = 0;
  let message = "正在检查 Bridge 智能配置能力…";
  let isError = false;
  let pending: { scope: HordeSmartScope; player: number; waveId: string } | null = { scope: "all", player: 0, waveId: "" };
  const root = openModal("确认智能配置", '<div class="horde-smart" data-horde-smart></div>',
    `<div class="horde-smart-footer"><div class="m-actions-row">${cancelBtnHtml("取消")}${primaryBtnHtml("直接覆盖到编辑草稿", { "data-smart-apply": "", disabled: "" })}</div>
      <p data-smart-status role="status" aria-live="polite"></p></div>`, {
      panelClass: "wide horde-smart-modal", closeOnBackdrop: false,
      beforeClose: () => { closed = true; serial++; return true; },
    });
  const backdrop = root.querySelector<HTMLElement>("[data-modal-backdrop]")!;
  const body = backdrop.querySelector<HTMLElement>("[data-horde-smart]")!;
  const applyButton = backdrop.querySelector<HTMLButtonElement>("[data-smart-apply]")!;
  backdrop.querySelector("[data-cancel]")!.addEventListener("click", closeModal);
  if (profile.kind === "invalid" || profile.kind === "future") {
    body.innerHTML = `<p class="mode-warning" role="alert" data-smart-profile-error>${esc(profile.error)}</p>
      <p class="modal-hint">当前配置没有被修改。请先修复或升级已有智能参数，再执行智能生成；关闭后仍可查看原有波次。</p>
      <details><summary>查看保留的原始智能参数</summary><pre class="horde-smart-raw">${esc(JSON.stringify(original.hordeSmartConfig, null, 2))}</pre></details>`;
    return;
  }
  const live = (): boolean => !closed && backdrop.isConnected;
  const currentConfig = (): LevelModeConfig => candidate?.config ?? original;
  const currentWave = () => currentConfig().hordeConfigs[selectedPlayer]?.waves[selectedWave];
  const button = (label: string, action: string, attrs: Record<string, string> = {}, disabled = false): string =>
    mBtnHtml(label, "default", { "data-smart-action": action, ...attrs, ...(disabled ? { disabled: "" } : {}) });
  const number = (label: string, key: string, value: number, min: number, max: number): string =>
    `<label class="m-field">${label}<input type="number" data-smart-number="${key}" value="${value}" min="${min}" max="${max}" step="1" required></label>`;
  const slider = (label: string, key: string, value: number, min: number, max: number, tone: "overall" | "wave"): string =>
    `<div class="horde-smart-slider is-${tone}" data-slider-tone="${tone}"><label>${label}<input type="range" aria-label="${label}" data-smart-range="${key}" min="${min}" max="${max}" step="1" value="${value}"></label>${number(label, key, value, min, max)}</div>`;
  const row = (create = false): HordeSmartWaveOverride | undefined => {
    const wave = currentWave();
    if (!wave) return undefined;
    const rows = settings.players[selectedPlayer].waves;
    let value = rows.find(value => value.waveId === wave.id);
    if (!value && create) {
      value = { waveId: wave.id, difficultyOffset: 0, overrideTiming: false,
        firstSpawnDelaySeconds: settings.firstSpawnDelaySeconds, staggerMinSeconds: settings.staggerMinSeconds,
        staggerMaxSeconds: settings.staggerMaxSeconds, authoringHash: "", sourceHash: "" };
      rows.push(value);
    }
    return value;
  };
  const effectiveDifficulty = (playerIndex: number, waveIndex: number): number => {
    const player = settings.players[playerIndex];
    const waves = currentConfig().hordeConfigs[playerIndex]?.waves ?? [];
    let effective = -1;
    for (let index = 0; index <= waveIndex; index++) {
      const record = player.waves.find(value => value.waveId === waves[index]?.id);
      effective = Math.max(effective, Math.max(0, Math.min(100,
        player.difficulty + (record?.difficultyOffset ?? 0) + index * 5)));
    }
    return effective < 0 ? player.difficulty : effective;
  };
  function invalidate(scope: HordeSmartScope): void {
    const waveId = currentWave()?.id ?? "";
    if (!pending) pending = { scope, player: selectedPlayer, waveId };
    else if (scope === "all" || pending.scope === "all" || pending.player !== selectedPlayer) pending.scope = "all";
    else if (scope === "player" || pending.scope === "player" || pending.waveId !== waveId) pending.scope = "player";
    message = "参数已更改，待确认重新生成；表中仍显示上次生成结果。";
    isError = false;
    refreshStatus();
  }
  function covers(scope: HordeSmartScope): boolean {
    return !pending || scope === "all" || pending.scope !== "all" && pending.player === selectedPlayer
      && (scope === "player" || pending.scope === "wave" && pending.waveId === currentWave()?.id);
  }
  function refreshStatus(): void {
    body.dataset.pending = pending ? "1" : "0";
    const status = backdrop.querySelector<HTMLElement>("[data-smart-status]");
    if (status) { status.textContent = message; status.classList.toggle("err", isError); status.setAttribute("role", isError ? "alert" : "status"); }
    applyButton.disabled = busy || !available || !candidate || Boolean(pending);
    applyButton.title = busy ? "正在核对候选，请稍候。"
      : !available ? "当前 Bridge 尚未提供 Horde 智能配置能力。"
      : !candidate ? "请先生成波次表或等待现有候选读取完成。"
      : pending ? "参数已更改，请按提示重新生成后再应用。"
      : "重新核对当前候选并覆盖到编辑草稿。";
    body.querySelectorAll<HTMLButtonElement>("[data-smart-scope]").forEach(element => {
      const scope = element.dataset.smartScope as HordeSmartScope;
      element.disabled = busy || !available || !covers(scope) || scope !== "all" && !candidate;
    });
  }
  function summaryHtml(stats: HordeSmartPreviewResponse["stats"][number] | undefined,
    wave: HordeWave | undefined, playerIndex: number, waveIndex: number): string {
    if (!stats || !wave) return "";
    const manuallyEdited = manuallyEditedThisSession.has(generatedKey(playerIndex, wave.id));
    return `<section class="horde-smart-summary" data-smart-summary aria-label="本波生成概览">
      <header class="horde-smart-summary-header" data-smart-summary-header><div><span class="horde-smart-eyebrow">波次概览</span><h4>${playerIndex + 1}P · 第 ${waveIndex + 1} 波</h4></div>
      <span class="horde-smart-difficulty-badge" data-smart-summary-difficulty>难度 ${stats.difficulty}</span>
        ${stats.manualAdjusted ? '<span class="horde-smart-state-badge is-edited">已手动调整</span>' : ""}
        ${stats.sourceChanged ? '<span class="horde-smart-state-badge is-stale">依据已变化</span>' : ""}</header>
      <div class="horde-smart-metrics">
        <article class="horde-smart-metric" data-metric="monsters"><span class="horde-smart-metric-label">怪物总数 · ${stats.doorCount ?? wave.doorQueues?.length ?? 0} 门</span><strong>${stats.totalCount}<small>只</small></strong><span class="horde-smart-metric-detail">普通 ${stats.normalCount} · 二级 ${stats.level2Count} · 超级 ${stats.superCount}</span></article>
        <article class="horde-smart-metric" data-metric="dishes"><span class="horde-smart-metric-label">送菜工作量</span><strong>${stats.totalDeliveries}<small>道</small></strong><span class="horde-smart-metric-detail">人均 ${(stats.totalDeliveries / (playerIndex + 1)).toFixed(1)} 道</span></article>
        <article class="horde-smart-metric" data-metric="schedule"><span class="horde-smart-metric-label">出怪节奏</span><strong>${stats.firstSpawnSeconds}<small>s 首出</small></strong><span class="horde-smart-metric-detail">计划至 ${stats.lastSpawnSeconds}s · 同门间隔 ${stats.minSpawnIntervalSeconds}s</span></article>
        <article class="horde-smart-metric" data-metric="rest"><span class="horde-smart-metric-label">波间恢复</span><strong>${stats.intervalSeconds}<small>s 休息</small></strong><span class="horde-smart-metric-detail">${manuallyEdited ? "手调后重新生成可刷新估时" : `参考通关 ${Math.ceil(stats.estimatedSeconds)}s`}</span></article>
      </div>
    </section>`;
  }
  function draw(): void {
    const config = currentConfig();
    const waves = config.hordeConfigs[selectedPlayer]?.waves ?? [];
    selectedWave = Math.min(selectedWave, Math.max(0, waves.length - 1));
    const wave = currentWave();
    const override = row();
    const stats = candidate?.stats.find(value => value.playerIndex === selectedPlayer && value.waveId === wave?.id);
    const difficulty = settings.players[selectedPlayer]?.difficulty ?? 50;
    const effective = effectiveDifficulty(selectedPlayer, selectedWave);
    const unsupported = settings.version !== 1;
    body.innerHTML = `<p class="horde-smart-intro">生成候选后可逐波检查和手调；应用会覆盖编辑草稿，最后使用「保存模式配置」写入关卡。</p>
      ${unsupported ? '<p class="mode-warning">保存的智能配置版本暂不支持。实际波次仍保留；请更新编辑器后再生成。</p>' : ""}
      <fieldset class="horde-smart-controls" ${busy || unsupported ? "disabled" : ""}>
      <section class="mode-section horde-smart-setup-section"><div class="horde-smart-section-heading"><div><span class="horde-smart-eyebrow">生成规则</span><h3>统一生成参数</h3></div><span class="horde-smart-section-note">应用到当前人数的所有波次</span></div><div class="horde-smart-grid horde-smart-settings-grid">
      <label class="m-field">波数<select data-smart-wave-count>${[3, 6, 9].map(count => `<option value="${count}" ${settings.waveCount === count ? "selected" : ""}>${count} 波</option>`).join("")}</select></label>
      ${number("标题动画结束后首怪延迟（秒）", "firstSpawnDelaySeconds", settings.firstSpawnDelaySeconds, 0, 86400)}
      ${number("相邻门首怪最小错峰（秒）", "staggerMinSeconds", settings.staggerMinSeconds, 1, 86400)}
      ${number("相邻门首怪最大错峰（秒）", "staggerMaxSeconds", settings.staggerMaxSeconds, 1, 86400)}</div>
      </section>
      <nav class="mode-player-tabs horde-smart-player-tabs" role="tablist" aria-label="智能配置人数">${settings.players.map((player, p) => button(`${p + 1}P · 难度 ${player.difficulty}`, "player", { "data-smart-player": String(p), role: "tab", "aria-selected": String(p === selectedPlayer), id: `smart-player-${p}`, "aria-controls": "smart-player-panel" })).join("")}</nav>
      <section id="smart-player-panel" class="horde-smart-section horde-smart-player-section" role="tabpanel" aria-labelledby="smart-player-${selectedPlayer}">
      <div class="horde-smart-section-heading"><div><span class="horde-smart-eyebrow">人数配置</span><h3>${selectedPlayer + 1}P 整体难度</h3></div><span class="horde-smart-section-note">调节本人数的总体压力基准</span></div>
      ${slider(`${selectedPlayer + 1}P 整体难度`, "difficulty", difficulty, 0, 100, "overall")}
      <p class="horde-smart-section-hint">整体难度影响所有波次；波次难度随进度递增，可在单波区域微调。</p>
      ${candidate ? `<nav class="mode-wave-tabs" role="tablist" aria-label="智能配置波次">${waves.map((_value, w) => button(`第 ${w + 1} 波`, "wave", { "data-smart-wave": String(w), role: "tab", "aria-selected": String(w === selectedWave), id: `smart-wave-${w}`, "aria-controls": "smart-wave-panel" })).join("")}</nav>` : '<p class="modal-hint">点击「生成波次表」后按 Tab 查看逐波候选，并可单波微调。</p>'}
      ${candidate && wave ? `<section id="smart-wave-panel" class="horde-smart-section horde-smart-wave-section" role="tabpanel" aria-labelledby="smart-wave-${selectedWave}">
        <div class="horde-smart-section-heading"><div><span class="horde-smart-eyebrow">单波配置</span><h3>第 ${selectedWave + 1} 波</h3></div><span class="horde-smart-section-note">当前有效难度 ${effective}</span></div>
        ${slider(`第 ${selectedWave + 1} 波难度微调`, "difficultyOffset", override?.difficultyOffset ?? 0, -25, 25, "wave")}
        <p class="horde-smart-section-hint" data-smart-effective>有效难度 = 整体难度 + 逐波递增 + 本波微调，且不会低于前一波。</p>
        <div class="horde-smart-timing-section"><label class="modal-check"><input type="checkbox" data-smart-override-timing ${override?.overrideTiming ? "checked" : ""}> 本波覆盖统一时间设置</label>
        <div class="horde-smart-grid horde-smart-timing-grid" data-smart-timing ${override?.overrideTiming ? "" : "hidden"}>
          ${number("本波首怪延迟（秒）", "wave-firstSpawnDelaySeconds", override?.firstSpawnDelaySeconds ?? settings.firstSpawnDelaySeconds, 0, 86400)}
          ${number("本波最小错峰（秒）", "wave-staggerMinSeconds", override?.staggerMinSeconds ?? settings.staggerMinSeconds, 1, 86400)}
          ${number("本波最大错峰（秒）", "wave-staggerMaxSeconds", override?.staggerMaxSeconds ?? settings.staggerMaxSeconds, 1, 86400)}
        </div></div>
        ${summaryHtml(stats, wave, selectedPlayer, selectedWave)}
        <div class="horde-smart-door-section"><div class="horde-smart-section-heading"><div><span class="horde-smart-eyebrow">逐门配置</span><h3>出怪数量与时间</h3></div><span class="horde-smart-section-note">表格中的数值可直接调整</span></div>
        <div class="mode-table-scroll" tabindex="0" aria-label="智能配置逐门候选表，可横向滚动"><table class="mode-door-table horde-smart-table"><thead><tr><th>窗口完整路径（场景绑定）</th><th>1 级面包</th><th>2 级苹果</th><th>超级苹果</th><th>最早首出（秒）</th><th>最小间隔（秒）</th><th>总怪／总菜</th></tr></thead><tbody>${(wave.doorQueues ?? []).map((queue, index) => {
          const field = (name: string, value: number, min: number, max: number, label: string): string =>
            `<input type="number" data-smart-queue-field="${name}" data-smart-queue-index="${index}" aria-label="${esc(`${queue.doorPath} ${label}`)}" value="${value}" min="${min}" max="${max}" step="1" required>`;
          const total = queue.normalCount + queue.level2Count + queue.superCount;
          const dishes = queue.normalCount + queue.level2Count * 2 + queue.superCount * (config.hordeSuper?.recipeCount ?? 5);
          return `<tr data-smart-queue-row="${index}"><th scope="row">${esc(queue.doorPath)}</th><td>${field("normalCount", queue.normalCount, 0, 256, "普通怪数量")}</td><td>${field("level2Count", queue.level2Count, 0, 256, "二级怪数量")}</td><td>${field("superCount", queue.superCount, 0, 256, "超级怪数量")}</td><td>${field("startTimeSeconds", queue.startTimeSeconds, 0, 86400, "最早首出时间")}</td><td>${field("intervalSeconds", queue.intervalSeconds, 0, 86400, "同门最小间隔")}</td><td data-smart-queue-total>${total}／${dishes}</td></tr>`;
        }).join("")}</tbody></table></div>
        <label class="m-field horde-smart-wave-rest">清波后休息（秒）<input type="number" data-smart-wave-interval aria-label="清波后休息（秒）" value="${wave.intervalSeconds}" min="0" max="86400" step="1" required></label></div>
        </section>` : ""}</section>
      <div class="m-actions-row horde-smart-generate">${button(candidate ? "确认重新生成全部人数" : "生成波次表", "generate", { "data-smart-scope": "all" })}
      ${candidate ? `${button("确认重新生成当前人数", "generate", { "data-smart-scope": "player" })}${button("确认重新生成本波", "generate", { "data-smart-scope": "wave" })}` : ""}</div>
      </fieldset>
      ${candidate?.warnings.length ? `<ul class="mode-warning horde-smart-warnings">${candidate.warnings.map(warning => `<li>${esc(warning)}</li>`).join("")}</ul>` : ""}`;
    refreshStatus();
  }
  function validateInputs(): void {
    for (const input of body.querySelectorAll<HTMLInputElement>("input[type=number]")) {
      if (input.closest("[hidden]")) continue;
      if (!input.checkValidity() || !Number.isInteger(input.valueAsNumber)) throw new Error("请输入范围内的整数参数。");
    }
    if (settings.staggerMinSeconds > settings.staggerMaxSeconds) throw new Error("最小错峰不能大于最大错峰。");
    for (const player of settings.players) for (const wave of player.waves) {
      if (wave.overrideTiming && wave.staggerMinSeconds > wave.staggerMaxSeconds) throw new Error("本波最小错峰不能大于最大错峰。");
    }
  }
  async function generate(scope: HordeSmartScope): Promise<void> {
    if (busy || !available || !covers(scope)) return;
    try {
      validateInputs();
      const request: HordeSmartPreviewRequest = { config: clone(currentConfig()), settings: clone(settings), scope,
        playerIndex: selectedPlayer, waveId: currentWave()?.id, recipeGuids: [...recipeGuids] };
      busy = true; message = "正在生成候选波次表…"; isError = false; draw();
      const token = ++serial;
      const result = await previewHordeSmartConfig(request);
      if (!live() || token !== serial) return;
      if (inspectHordeSmartProfile(result.config?.hordeSmartConfig).kind !== "valid" || !Array.isArray(result.stats)
        || result.config?.hordeConfigs?.length !== 4 || result.config.hordeConfigs.some(player => !Array.isArray(player.waves))
        || result.generatorVersion !== 1 || !result.sourceHash) throw new Error("Bridge 返回了不完整或不兼容的智能候选，请更新 Bridge 后重试。");
      candidate = clone(result);
      settings = clone(result.config.hordeSmartConfig!);
      lastRequest = request;
      if (scope === "all") generatedThisSession.clear();
      else if (scope === "player") {
        for (const key of generatedThisSession) if (key.startsWith(`${request.playerIndex}:`)) generatedThisSession.delete(key);
      }
      result.stats.filter(stats => scope === "all" || stats.playerIndex === request.playerIndex
        && (scope === "player" || stats.waveId === request.waveId))
        .forEach(stats => generatedThisSession.add(generatedKey(stats.playerIndex, stats.waveId)));
      if (scope === "all") manuallyEditedThisSession.clear();
      else if (scope === "player") for (const key of manuallyEditedThisSession) if (key.startsWith(`${request.playerIndex}:`)) manuallyEditedThisSession.delete(key);
      else manuallyEditedThisSession.delete(generatedKey(request.playerIndex, request.waveId ?? ""));
      if (staleGenerated(result)) {
        pending = { scope: "all", player: selectedPlayer, waveId: "" };
        message = "本会话先前生成的其它候选已因菜谱、厨房或参数变化而过期，请确认重新生成全部人数后再应用。";
      } else {
        pending = null;
        message = "候选已生成，可按人数和波次 Tab 检查。确认应用后仍需保存模式配置。";
      }
    } catch (error) {
      if (!live()) return;
      message = `生成失败：${error instanceof Error ? error.message : error}。原草稿和上次候选均已保留。`;
      isError = true;
      pending ??= { scope, player: selectedPlayer, waveId: currentWave()?.id ?? "" };
    } finally { busy = false; if (live()) draw(); }
  }
  body.addEventListener("input", event => {
    const input = event.target;
    if (!(input instanceof HTMLInputElement) || busy) return;
    if (input.matches("[data-smart-queue-field], [data-smart-wave-interval]")) return;
    if (input.matches("[data-smart-override-timing]")) {
      const override = row(true)!;
      if (input.checked && (!Number.isInteger(override.staggerMinSeconds) || override.staggerMinSeconds < 1
        || !Number.isInteger(override.staggerMaxSeconds) || override.staggerMaxSeconds < override.staggerMinSeconds)) {
        // JsonUtility records may contain zero placeholders while inheritance is on.
        override.firstSpawnDelaySeconds = settings.firstSpawnDelaySeconds;
        override.staggerMinSeconds = settings.staggerMinSeconds;
        override.staggerMaxSeconds = settings.staggerMaxSeconds;
      }
      override.overrideTiming = input.checked;
      invalidate("wave"); draw(); return;
    }
    const key = input.dataset.smartNumber ?? input.dataset.smartRange;
    if (!key) return;
    const value = input.valueAsNumber;
    body.querySelectorAll<HTMLInputElement>(`[data-smart-number="${key}"], [data-smart-range="${key}"]`).forEach(peer => {
      if (peer !== input) peer.value = Number.isFinite(value) ? String(value) : "";
    });
    if (key === "difficulty") settings.players[selectedPlayer].difficulty = value;
    else if (key === "difficultyOffset") row(true)!.difficultyOffset = value;
    else if (key.startsWith("wave-")) {
      const field = key.slice(5) as "firstSpawnDelaySeconds" | "staggerMinSeconds" | "staggerMaxSeconds";
      row(true)![field] = value;
    } else settings[key as "firstSpawnDelaySeconds" | "staggerMinSeconds" | "staggerMaxSeconds"] = value;
    const effective = body.querySelector("[data-smart-effective]");
    if (effective) effective.textContent = `本波有效难度 ${effectiveDifficulty(selectedPlayer, selectedWave)}（整体＋微调＋逐波递增，且不低于前波，限制为 0–100）。`;
    invalidate(key === "difficulty" ? "player" : key === "difficultyOffset" || key.startsWith("wave-") ? "wave" : "all");
  });
  body.addEventListener("change", event => {
    const target = event.target;
    if (target instanceof HTMLInputElement && target.matches("[data-smart-queue-field], [data-smart-wave-interval]")) {
      if (!candidate || !target.checkValidity() || !Number.isInteger(target.valueAsNumber)) {
        const wave = currentWave();
        if (target.matches("[data-smart-wave-interval]")) target.value = String(wave?.intervalSeconds ?? 0);
        else {
          const index = Number(target.dataset.smartQueueIndex);
          const key = target.dataset.smartQueueField as "normalCount" | "level2Count" | "superCount" | "startTimeSeconds" | "intervalSeconds";
          target.value = String(wave?.doorQueues?.[index]?.[key] ?? 0);
        }
        message = "请填写范围内的非负整数；上次候选保持不变。"; isError = true; refreshStatus(); return;
      }
      const wave = currentWave();
      const stat = candidate.stats.find(value => value.playerIndex === selectedPlayer && value.waveId === wave?.id);
      if (!wave || !stat) return;
      try {
        if (target.matches("[data-smart-wave-interval]")) {
          wave.intervalSeconds = target.valueAsNumber;
          stat.intervalSeconds = target.valueAsNumber;
        } else {
          const index = Number(target.dataset.smartQueueIndex);
          const key = target.dataset.smartQueueField as "normalCount" | "level2Count" | "superCount" | "startTimeSeconds" | "intervalSeconds";
          if (!Number.isInteger(index) || !wave.doorQueues?.[index] || !["normalCount", "level2Count", "superCount", "startTimeSeconds", "intervalSeconds"].includes(key))
            throw new Error("找不到要编辑的场景门队列。");
          const edited = clone(wave);
          edited.doorQueues![index][key] = target.valueAsNumber;
          const compiled = compileHordeDoorQueues(edited, queueEnemyGuids, sceneDoors, candidate.config.hordeSuper?.recipeCount ?? 5);
          edited.doorQueues = compiled.doorQueues;
          edited.enemyGuids = compiled.enemyGuids;
          edited.spawnTimes = compiled.spawnTimes;
          candidate.config.hordeConfigs[selectedPlayer].waves[selectedWave] = edited;
          stat.doorCount = edited.doorQueues.filter(queue => queue.normalCount + queue.level2Count + queue.superCount > 0).length;
          stat.normalCount = compiled.normalCount;
          stat.level2Count = compiled.level2Count;
          stat.superCount = compiled.superCount;
          stat.totalCount = compiled.totalCount;
          stat.totalDeliveries = compiled.totalDeliveries;
          const active = edited.doorQueues.filter(queue => queue.normalCount + queue.level2Count + queue.superCount > 0);
          stat.firstSpawnSeconds = active.length ? Math.min(...active.map(queue => queue.startTimeSeconds)) : 0;
          stat.lastSpawnSeconds = active.length ? Math.max(...active.map(queue => queue.startTimeSeconds + (queue.normalCount + queue.level2Count + queue.superCount - 1) * queue.intervalSeconds)) : 0;
          stat.minSpawnIntervalSeconds = active.length ? Math.min(...active.map(queue => queue.intervalSeconds)) : 0;
          const queueRow = body.querySelector<HTMLElement>(`[data-smart-queue-row="${index}"]`);
          if (queueRow) {
            const editedQueue = edited.doorQueues[index];
            const doorTotal = editedQueue.normalCount + editedQueue.level2Count + editedQueue.superCount;
            const doorDishes = editedQueue.normalCount + editedQueue.level2Count * 2
              + editedQueue.superCount * (candidate.config.hordeSuper?.recipeCount ?? 5);
            queueRow.querySelector<HTMLElement>("[data-smart-queue-total]")!.textContent = `${doorTotal}／${doorDishes}`;
          }
        }
        stat.manualAdjusted = true;
        manuallyEditedThisSession.add(generatedKey(selectedPlayer, wave.id));
        message = "本波表格已手动更新；保存前仍可继续调整或重新生成。"; isError = false;
      } catch (error) {
        message = `表格修改未应用：${error instanceof Error ? error.message : error}；原候选保持不变。`; isError = true;
        const wave = currentWave();
        if (target.matches("[data-smart-wave-interval]")) target.value = String(wave?.intervalSeconds ?? 0);
        else {
          const index = Number(target.dataset.smartQueueIndex);
          const key = target.dataset.smartQueueField as "normalCount" | "level2Count" | "superCount" | "startTimeSeconds" | "intervalSeconds";
          target.value = String(wave?.doorQueues?.[index]?.[key] ?? 0);
        }
      }
      const summary = body.querySelector<HTMLElement>("[data-smart-summary]");
      const updatedWave = currentWave();
      const updatedStat = candidate.stats.find(value => value.playerIndex === selectedPlayer && value.waveId === updatedWave?.id);
      if (summary) summary.outerHTML = summaryHtml(updatedStat, updatedWave, selectedPlayer, selectedWave);
      refreshStatus(); return;
    }
    const select = target;
    if (!(select instanceof HTMLSelectElement) || !select.matches("[data-smart-wave-count]")) return;
    const next = Number(select.value) as 3 | 6 | 9;
    if (next === settings.waveCount) return;
    if (!confirm("改变总波数将重建全部人数的波次并清除单波微调与时间覆盖，确认继续？")) { select.value = String(settings.waveCount); return; }
    settings.waveCount = next;
    settings.players.forEach(player => player.waves = []);
    selectedWave = 0; invalidate("all"); draw();
  });
  body.addEventListener("click", event => {
    const target = event.target instanceof Element ? event.target.closest<HTMLButtonElement>("[data-smart-action]") : null;
    if (!target || target.disabled || busy) return;
    if (target.dataset.smartAction === "player") { selectedPlayer = Number(target.dataset.smartPlayer); selectedWave = 0; draw(); }
    if (target.dataset.smartAction === "wave") { selectedWave = Number(target.dataset.smartWave); draw(); }
    if (target.dataset.smartAction === "generate") void generate(target.dataset.smartScope as HordeSmartScope);
  });
  body.addEventListener("keydown", event => {
    if (!["ArrowLeft", "ArrowRight", "Home", "End"].includes(event.key)) return;
    const target = event.target instanceof Element ? event.target.closest<HTMLButtonElement>('button[role="tab"]') : null;
    if (!target) return;
    const tabs = Array.from(target.parentElement!.querySelectorAll<HTMLButtonElement>('button[role="tab"]'));
    const i = tabs.indexOf(target);
    const next = event.key === "Home" ? 0 : event.key === "End" ? tabs.length - 1 : (i + (event.key === "ArrowRight" ? 1 : -1) + tabs.length) % tabs.length;
    event.preventDefault(); const id = tabs[next].id; tabs[next].click(); body.querySelector<HTMLButtonElement>(`#${id}`)?.focus();
  });
  applyButton.addEventListener("click", () => void (async () => {
    if (busy || pending || !candidate || !lastRequest) return;
    busy = true; message = "正在重新核对场景门、菜谱与生成依据…"; isError = false; draw();
    const token = ++serial;
    try {
      const verified = await previewHordeSmartConfig(clone(lastRequest));
      if (!live() || token !== serial) return;
      if (verified.sourceHash !== candidate.sourceHash || staleGenerated(verified)) {
        pending = { scope: "all", player: selectedPlayer, waveId: currentWave()?.id ?? "" };
        throw new Error("生成依据已变化，候选已过期，请确认重新生成后再应用");
      }
      const applied = clone(candidate.config);
      onApply(applied);
      closeModal();
    } catch (error) {
      if (live()) { message = `应用候选失败，${error instanceof Error ? error.message : error}。请检查后重试。`; isError = true; }
    } finally { busy = false; if (live()) draw(); }
  })());
  draw();
  void fetchHealthInfo().then(async health => {
    if (!live()) return;
    available = (health.hordeSmartConfigVersion ?? 0) >= 1 && settings.version === 1;
    message = available ? `${profile.kind === "empty" ? "检测到旧版空白智能配置，当前使用完整默认参数预览；原配置未修改。" : ""}设置参数后点击「生成波次表」。所有计算均为预览，不保存资产。`
      : "当前 Bridge 不支持此版本智能配置，请等待 Unity 编译并重启 Bridge 后重试。原波次未改变。";
    isError = !available; refreshStatus();
    if (!available || !hasSavedProfile) return;
    // Inspect persisted authoring without re-generating or replacing any hand-edited wave.
    busy = true; message = "正在读取现有波次并检查手调与生成依据…"; draw();
    const token = ++serial;
    try {
      const inspectRequest: HordeSmartPreviewRequest = { config: clone(original), settings: clone(settings),
        scope: "inspect", playerIndex: selectedPlayer, recipeGuids: [...recipeGuids] };
      const inspected = await previewHordeSmartConfig(inspectRequest);
      if (!live() || token !== serial) return;
      if (inspectHordeSmartProfile(inspected.config?.hordeSmartConfig).kind !== "valid" || !Array.isArray(inspected.stats)
        || inspected.config?.hordeConfigs?.length !== 4 || inspected.config.hordeConfigs.some(player => !Array.isArray(player.waves))
        || inspected.generatorVersion !== 1 || !inspected.sourceHash) throw new Error("Bridge 返回了不完整的现有波次检查结果");
      candidate = clone(inspected);
      settings = clone(inspected.config.hordeSmartConfig!);
      lastRequest = inspectRequest;
      pending = null;
      message = "已恢复保存的参数和现有波次；可直接应用到编辑草稿，也可只重生成本波或当前人数。";
    } catch (error) {
      if (live()) { message = `现有波次检查失败：${error instanceof Error ? error.message : error}。原草稿已保留，可取消后重试。`; isError = true; }
    } finally { busy = false; if (live()) draw(); }
  }).catch(error => { if (live()) { message = `无法检查 Bridge：${error instanceof Error ? error.message : error}`; isError = true; refreshStatus(); } });
}
