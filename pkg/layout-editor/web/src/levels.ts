import * as api from "./api";
import {
  cancelBtnHtml,
  dangerBtnHtml,
  linkBtnHtml,
  mBtnHtml,
  mCancelBtnHtml,
  mPrimaryBtnHtml,
  primaryBtnHtml,
} from "./ui/views/button";
import type {
  AudioDirectoryEntry,
  AudioExportManifest,
  AudioExportSfxDir,
  AudioItemRule,
  AudioKnowledge,
  CustomMusicEntry,
  CustomRecipeConfig,
  CustomRecipeSummary,
  DeathEffectEntry,
  DepsManifestEntry,
  DirectoryEvent,
  IngredientEntry,
  LevelAssignmentData,
  LevelDetail,
  LevelResourceUsage,
  LevelSetInfo,
  LevelSummary,
  MusicEntry,
  PerPlayerConfig,
  RecipeEntry,
  SetExportStatus,
  SetLibSummary,
  WriteBackHistoryDetail,
  WriteBackDiffEntry,
  WriteBackHistoryItem,
} from "./types";
import { closeModal, openModal } from "./modals";
import { mountLevelModeEditor } from "./levelModeEditor";
import { mountNativeScriptedRecipes } from "./nativeScriptedRecipes";
import { openDepsCheckModal } from "./editor/ui/depsCheck";
import { showBusy, hideBusy, setBusyMessage, setBusyStages, setBusyResult } from "./busy";
import { suspendBridgeWatch, resumeBridgeWatch } from "./editor/sceneIO";
import { navHtml, wireNav } from "./nav";
import { navigateTo, depsPath, layoutPath, manageLevelListPath, manageLevelDetailPath, manageLevelSummaryPath, parseRoute } from "./route";
import {
  BGM_PRESETS,
  BGM_MAX_BYTES,
  BGM_WARN_SECONDS,
  decodeAudioFile,
  encodeBgm,
  estimateSizeBytes,
  formatBytes,
  formatDuration,
  type BgmPreset,
} from "./audio/encode";

function goDependenciesPage(setName?: string, levelInfoAssetPath?: string): void {
  // 严格路由：/dependencies/{set}/{levelId}（levelId = LevelInfo 资产所在数据目录名）
  if (setName && levelInfoAssetPath) {
    const parts = levelInfoAssetPath.replace(/\\/g, "/").split("/");
    const levelId = parts.length >= 2 ? parts[parts.length - 2] : "";
    location.assign(depsPath(setName, levelId || undefined));
    return;
  }
  if (setName) {
    location.assign(depsPath(setName));
    return;
  }
  location.assign("/manage");
}
import { applyRatio, computeAutoScores, ORDER_INTERVAL_SEC, PLATE_RETURN_SEC, round5, RATIO_MAX, RATIO_MIN, RATIO_STEP } from "./autoScore";
import { analyzeKitchen, kitchenChips, kitchenWarnings } from "./kitchenAnalysis";
import { modelParamsSummary } from "./autoScoreKnowledge";
import { rlCardHtml, rlSectionHtml, type RecipeWithGroups } from "./recipeCard";
import { exportNodePng, exportScaleSelectHtml, resolveExportScale, wireExportScaleSelects } from "./domSvgExport";
import { exportLevelShotsPng, type LevelShotExportData } from "./levelShotExport";
import { customRecipeIconUrl, levelSetFromScenePath } from "./editor/catalog";
import { normalizeCustomRecipeCard } from "./recipeCardCustom";
import { screenshotPaneHtml, wireScreenshotPane } from "./editor/ui/screenshotModal";
import { setStatus } from "./editor/status";
import { mountWorkloadEditor } from "./editor/workloadModal";
import { buildSummaryGroups } from "./summaryRecipes";
import { inRecipeScope, ingredientNameForRecipe as resolveRecipeIngredientName } from "../../scripts/lib/recipe-scope.mjs";
import {
  ASSIGNMENT_MODES,
  ASSIGNMENT_MODE_LABEL_ZH,
  assignmentHasAny,
  assignmentOverviewHtml,
  goAssignment,
  levelIdFromAssetPath,
  modeHasAssignments,
  resolveLevelAssetPath,
  type AssignmentCardSource,
} from "./levelAssignment";
import { openReadmeEditorModal, sanitizeRichTextHtml } from "./richText";

export function goLayout(sceneAssetPath?: string): void {
  // 严格路由：/layout/{set}/{sceneName}；无法解析或未提供时走裸 /layout（回关卡管理）
  if (sceneAssetPath) {
    const set = levelSetFromScenePath(sceneAssetPath);
    const scene = (sceneAssetPath.replace(/\\/g, "/").split("/").pop() ?? "").replace(/\.unity$/i, "");
    if (set && scene) {
      location.assign(layoutPath(set, scene));
      return;
    }
  }
  location.assign("/layout");
}

export function goManage(): void {
  location.assign("/manage");
}

/** 跨页整页跳转到某关汇总页（严格路由 /manage/{set}/{levelId}/summary，可刷新/分享）；
 *  levelId 或集合解析失败时回 /manage。 */
export function goManageSummary(setName: string, levelInfoAssetPath: string): void {
  const levelId = levelIdFromAssetPath(levelInfoAssetPath);
  if (setName && levelId) {
    location.assign(manageLevelSummaryPath(setName, levelId));
    return;
  }
  location.assign("/manage");
}

/** 把 URL 同步到当前 manage 子视图（pushState；深链初载时路径已一致则不动）。 */
function syncManagePath(path: string): void {
  if (location.pathname !== path) history.pushState(null, "", path);
}

let managePopstateWired = false;

/** /manage 路由分发（与自定义菜谱同款严格路由）：
 *  集列表（/manage）/ 关卡列表（/manage/{set}）/ 详细编辑（/manage/{set}/{levelId}）/
 *  汇总页（/manage/{set}/{levelId}/summary）。 */
async function renderManageRoute(app: HTMLElement): Promise<void> {
  const r = parseRoute();
  if (r.page !== "manage") return;
  if (r.setId && r.levelId) {
    const assetPath = await resolveLevelAssetPath(r.setId, r.levelId);
    if (!assetPath) {
      await renderLevelList(app, r.setId);
      setStatus(`未找到关卡「${r.levelId}」，已返回列表。`, false);
      return;
    }
    if (r.manageView === "summary") await renderLevelSummary(app, r.setId, assetPath);
    else await renderLevelDetail(app, r.setId, assetPath);
    return;
  }
  if (r.setId) {
    await renderLevelList(app, r.setId);
    return;
  }
  await renderSetList(app);
}

export async function renderManageView(app: HTMLElement): Promise<void> {
  if (!managePopstateWired) {
    managePopstateWired = true;
    window.addEventListener("popstate", () => void renderManageRoute(app));
  }
  await renderManageRoute(app);
}

const IDENT_RE = /^[a-z0-9_]+$/;

function wireIdentInput(id: string): void {
  const el = document.getElementById(id) as HTMLInputElement | null;
  el?.addEventListener("input", () => {
    const v = el.value.toLowerCase().replace(/[^a-z0-9_]/g, "");
    if (v !== el.value) el.value = v;
  });
}

function esc(s: unknown): string {
  return String(s ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");
}

function setBusy(msg: string): void {
  const el = document.getElementById("manage-content");
  if (el) el.innerHTML = `<p class="muted">${esc(msg)}</p>`;
}

function showError(e: unknown): void {
  const msg = e instanceof Error ? e.message : String(e);
  setStatus(msg, false);
  const el = document.getElementById("manage-content");
  if (el) el.innerHTML = `<div class="m-block"><h3>出错</h3><p>${esc(msg)}</p></div>`;
}

function shell(app: HTMLElement, title: string, backLabel?: string, onBack?: () => void): HTMLElement {
  document.body.classList.add("manage-bg");
  app.innerHTML = `
    ${navHtml("manage")}
    <div class="manage-bar">
      ${backLabel ? mBtnHtml(`← ${esc(backLabel)}`, "default", { id: "m-back" }) : ""}
      <h1 class="m-title">${esc(title)}</h1>
      <span style="flex:1"></span>
      ${mBtnHtml("↻ Reload", "default", { id: "m-reload", title: "触发 Unity Reload Pseudo Assets" })}
    </div>
    <div class="manage-content" id="manage-content"></div>
  `;
  wireNav((target) => {
    if (target === "layout") goLayout();
    else navigateTo(target);
  });
  const back = document.getElementById("m-back");
  if (back && onBack) back.addEventListener("click", onBack);
  document.getElementById("m-reload")?.addEventListener("click", async () => {
    try {
      await api.reloadPseudo();
      setStatus("已触发 Unity Reload");
    } catch (e) {
      setStatus((e as Error).message, false);
    }
  });
  return document.getElementById("manage-content")!;
}

// ==================== Set list ====================

async function renderSetList(app: HTMLElement): Promise<void> {
  syncManagePath("/manage");
  const content = shell(app, "关卡集管理");
  setBusy("加载关卡集…");
  let sets: LevelSetInfo[] = [];
  try {
    sets = await api.fetchSets();
  } catch (e) {
    showError(e);
    return;
  }
  setStatus(`共 ${sets.length} 个关卡集`);

  const cards = sets
    .map(
      (s) => `
      <div class="m-card">
        <div class="m-card-head">
          <h3 title="${esc((s.levelSetNameZH || "") + " " + (s.levelSetName || s.setName))}">${esc(s.levelSetNameZH || s.setName)} <span class="muted">(${esc(s.levelSetName || s.setName)})</span></h3>
          <label class="m-card-check" title="勾选 ≥2 个关卡集后可合并导出为一个 zip">
            <input type="checkbox" data-check="${esc(s.setName)}">
            <span>合并导出</span>
          </label>
        </div>
        <div class="m-meta">
          作者：${esc(s.author || "—")}<br>
          版本：${esc(s.version || "—")} · 关卡数：${s.levelCount}<br>
          <span class="muted">${esc(s.setName)}</span>
        </div>
        <div class="m-actions">
          ${mBtnHtml("打开", "primary", { "data-open": esc(s.setName) })}
          ${mBtnHtml("编辑信息", "default", { "data-edit": esc(s.setName) })}
          ${mBtnHtml("导出", "default", { "data-export": esc(s.setName) })}
          ${mBtnHtml("删除", "danger", { "data-del": esc(s.setName) })}
        </div>
      </div>`
    )
    .join("");

  content.innerHTML = `
    <div class="m-actions-row">
      ${mBtnHtml("+ 新建关卡集", "primary", { id: "new-set" })}
      ${mBtnHtml(
        "📦 合并导出所选 (",
        "default",
        {
          id: "export-multi",
          disabled: "",
          title: "勾选 ≥2 个关卡集后合并导出为一个 zip（OC2DIYLevel/levels/ 下各集目录并列，依赖包只带一份）",
        },
        "",
        `<span id="export-multi-count">0</span>)`
      )}
      ${mBtnHtml("导出依赖包", "default", { id: "export-deps", title: "单独导出 OC2DIYLevelRuntimeWLoader 依赖包" })}
    </div>
    <div class="m-section-title">关卡集列表</div>
    <div class="m-grid">${cards || '<p class="muted">暂无关卡集</p>'}</div>
  `;

  const setMap = new Map(sets.map((s) => [s.setName, s]));
  document.getElementById("new-set")?.addEventListener("click", () => openCreateSetModal(app));
  document.getElementById("export-deps")?.addEventListener("click", () => confirmExportDeps(sets));
  // 合并导出所选：勾选数 ≥2 时可用（按关卡集列表顺序收集）。
  const multiBtn = document.getElementById("export-multi") as HTMLButtonElement | null;
  const multiCount = document.getElementById("export-multi-count");
  const syncMultiBtn = (): void => {
    const n = content.querySelectorAll<HTMLInputElement>("[data-check]:checked").length;
    if (multiCount) multiCount.textContent = String(n);
    if (multiBtn) multiBtn.disabled = n < 2;
  };
  content.querySelectorAll<HTMLInputElement>("[data-check]").forEach((c) =>
    c.addEventListener("change", syncMultiBtn)
  );
  multiBtn?.addEventListener("click", () => {
    const checked = Array.from(content.querySelectorAll<HTMLInputElement>("[data-check]:checked"))
      .map((c) => setMap.get(c.dataset.check!))
      .filter((s): s is LevelSetInfo => !!s);
    if (checked.length < 2) return;
    confirmExportMultiSet(app, checked);
  });
  syncMultiBtn();
  content.querySelectorAll<HTMLButtonElement>("[data-open]").forEach((b) =>
    b.addEventListener("click", () => void renderLevelList(app, b.dataset.open!))
  );
  content.querySelectorAll<HTMLButtonElement>("[data-edit]").forEach((b) =>
    b.addEventListener("click", () => {
      const s = setMap.get(b.dataset.edit!);
      if (s) openEditSetModal(app, s);
    })
  );
  content.querySelectorAll<HTMLButtonElement>("[data-del]").forEach((b) =>
    b.addEventListener("click", () => {
      const s = setMap.get(b.dataset.del!);
      if (s) confirmDeleteSet(app, s);
    })
  );
  content.querySelectorAll<HTMLButtonElement>("[data-export]").forEach((b) =>
    b.addEventListener("click", () => {
      const s = setMap.get(b.dataset.export!);
      if (s) confirmExportSet(app, s);
    })
  );
}

function confirmDeleteSet(app: HTMLElement, s: LevelSetInfo): void {
  const setName = s.setName;
  const display = s.levelSetNameZH || s.levelSetName || setName;
  openModal(
    `删除关卡集 · ${esc(display)}`,
    `<p>将永久删除关卡集 <b>${esc(display)}</b>（目录 <code>${esc(setName)}</code>）及其所有关卡、场景、资源与 AssetBundle 引用，且<b>不可恢复</b>。</p>
     <p class="modal-hint">为防止误删，请输入关卡集标识 <b>${esc(setName)}</b> 以确认：</p>
     <label class="m-field">确认标识 <input type="text" id="del-set-confirm" autocomplete="off" placeholder="${esc(setName)}"></label>`,
    `${mCancelBtnHtml()}${dangerBtnHtml("确认删除", { "data-ok": "", disabled: "" })}`
  );
  const input = document.getElementById("del-set-confirm") as HTMLInputElement | null;
  const okBtn = document.querySelector("[data-ok]") as HTMLButtonElement | null;
  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  const sync = () => {
    if (okBtn) okBtn.disabled = (input?.value.trim() ?? "") !== setName;
  };
  input?.addEventListener("input", sync);
  input?.addEventListener("change", sync);
  sync();
  okBtn?.addEventListener("click", async () => {
    if ((input?.value.trim() ?? "") !== setName) return;
    showBusy("删除关卡集…");
    try {
      await api.deleteSet(setName);
      closeModal();
      setStatus("已删除关卡集");
      await renderSetList(app);
    } catch (e) {
      setStatus((e as Error).message, false);
    } finally {
      hideBusy();
    }
  });
}

// ==================== Set export（打包 AssetBundle + zip 下载） ====================

/** 导出各阶段的提示（后端 message 已足够描述时优先用后端的）。 */
const EXPORT_PHASE_HINT: Record<string, string> = {
  queued: "任务已排队…",
  starting: "Unity 已执行 delayCall，正在启动导出…",
  compile: "统一运行时源码已更新，自动编译中（完成后自动继续导出）…",
  preflight: "自动预检空可选包…",
  "orphan-clean": "检查场景孤儿脚本引用…",
  "dual-stub-clean": "修复双 Stub 道具…",
  prepare: "准备场景（逐个保存并清除临时物体）…",
  clean: "清理旧构建产物…",
  build: "构建 AssetBundle，请保持 Unity 打开…",
  package: "按本次构建清单收集文件（保留缓存 manifest）…",
  zip: "生成 zip 压缩包…",
  restore: "恢复导出前场景、levelInfos 与预览…",
};

/** 排队 / 等编译超过此时长仍无进展，按阶段显示排查提示。 */
const QUEUE_NUDGE_AFTER_MS = 12_000;

function queueFocusNote(state: { phase: string; since: number }, phase: string): string {
  const waiting = phase === "queued" || phase === "compile";
  if (!waiting) {
    state.phase = phase;
    state.since = Date.now();
    return "";
  }
  if (state.phase !== phase) {
    state.phase = phase;
    state.since = Date.now();
  }
  if (Date.now() - state.since < QUEUE_NUDGE_AFTER_MS) return "";
  return phase === "queued"
    ? "等待Unity编辑器执行任务；若长时间不动检查编译/资源导入/模态弹窗"
    : "等待统一运行时编译与域重载完成后自动续跑；若长时间不动，请检查 Unity Console 编译错误与编译进度。";
}

function fmtElapsed(ms: number): string {
  const sec = Math.floor(ms / 1000);
  const m = Math.floor(sec / 60);
  return `${m}:${(sec % 60).toString().padStart(2, "0")}`;
}

/** 按实测校准（15 关约 1+3+1 分钟）：
 *  排队约 1 分钟（与关卡数无关）；
 *  准备场景约 12 秒/关（15 关约 3 分钟）；
 *  逐关打包约 4 秒/关（15 关约 1 分钟）。
 *  勾选依赖包再加重打 commonW 的约 1 分钟。 */
function estimateExportDuration(levelCount: number, withDeps = false): string {
  const n = Math.max(0, Math.floor(levelCount));
  if (n <= 0) return "请先勾选关卡";
  const queueSec = 60;
  const prepareSec = n * 12;
  const packSec = n * 4;
  let totalSec = queueSec + prepareSec + packSec;
  if (withDeps) totalSec += 60;
  if (totalSec < 90) {
    const sec = Math.max(20, Math.round(totalSec / 10) * 10);
    return `约 ${sec} 秒`;
  }
  const minutes = Math.max(1, Math.round(totalSec / 60));
  return `约 ${minutes} 分钟`;
}

let activeExportId = "";

/** idle 可能来自域重载；只接受当前任务的有效快照，恢复期间不清除已知行。 */
function updateExportStages(st: SetExportStatus, expectedKey: string, mode: NonNullable<SetExportStatus["mode"]>): boolean {
  if (activeExportId && st.exportId && st.exportId !== activeExportId)
    throw new Error("导出任务已被其他任务替换，请检查当前任务状态。");
  if (activeExportId && !st.exportId) return false;
  if (st.status === "idle" || st.setName !== expectedKey || (st.mode && st.mode !== mode)) {
    setBusyMessage("等待当前导出状态恢复…", "Unity 可能正在域重载；保留最近一次阶段进度，尚未确认完成。");
    return false;
  }
  setBusyStages(st.stages, st.phase);
  if (st.status === "error") {
    const message = st.error || st.message || "导出失败（详见 Unity Console）。";
    setBusyResult(message);
    throw new Error(message);
  }
  return true;
}

/** 轮询导出进度直至完成并下载 zip（单集 / 多集合并导出共用）。
 *  expectedKey：与后端状态 setName 匹配的标识（单集 = 集名；多集 = "+" 连接串）。 */
async function awaitExportAndDownload(
  expectedKey: string,
  startAt: number,
  levelCount = 0,
  withDeps = false
): Promise<void> {
  // 状态端点由桥接监听线程直答，构建期间仍可响应。
  const deadline = Date.now() + 30 * 60 * 1000;
  const queueWait = { phase: "", since: Date.now() };
  for (;;) {
    if (Date.now() > deadline) throw new Error("导出超时（30 分钟），请查看 Unity Console。");
    await new Promise((r) => setTimeout(r, 2000));
    let st: SetExportStatus;
    try {
      st = await api.fetchSetExportStatus();
    } catch {
      setBusyMessage("连接恢复中，正在重新获取导出进度…", "保留最近一次阶段进度；网络或 Unity 域重载恢复后自动继续。");
      continue;
    }
    if (!updateExportStages(st, expectedKey, withDeps ? "all" : "levels")) continue;
    if (st.status === "done" && st.setName === expectedKey) {
      setBusyMessage("导出完成，正在下载 zip…");
      const res = await api.downloadSetExportZip(expectedKey, st.zipFileName);
      const url = URL.createObjectURL(res.blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = res.fileName;
      a.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
      setStatus(`已导出 ${res.fileName}（${st.fileCount} 个文件），已开始下载`);
      return;
    }
    let hint = st.message || EXPORT_PHASE_HINT[st.phase] || "导出中…";
    if ((st.phase === "prepare" || st.phase === "build") && levelCount > 0 && hint.indexOf("约") < 0)
      hint = `${hint} ${estimateExportDuration(levelCount, withDeps)}`;
    setBusyMessage(
      `${hint}（已进行 ${fmtElapsed(Date.now() - startAt)}）`,
      queueFocusNote(queueWait, st.phase || "")
    );
  }
}

function confirmExportSet(app: HTMLElement, s: LevelSetInfo): void {
  const display = s.levelSetNameZH || s.levelSetName || s.setName;
  const prevVersion = (s.version || "").trim();
  openModal(
    `导出关卡集 · ${esc(display)}`,
    `<p>打包 <b>${esc(display)}</b>（勾选 <span id="exp-sel-count">${s.levelCount}</span> 个关卡），<span id="exp-eta">${estimateExportDuration(s.levelCount)}</span>。</p>
     <label class="m-field">版本号（当前 v${esc(prevVersion || "0")}）<input type="text" id="exp-set-version" autocomplete="off" placeholder="${esc(prevVersion || "0.1")}" value="${esc(prevVersion)}"></label>
     <label class="m-field" style="flex-direction:row;align-items:center;gap:8px;">
        <input type="checkbox" id="exp-with-deps" style="width:auto;">
        <span>同时携带依赖包</span>
      </label>
     <p class="modal-hint" id="exp-deps-hint"></p>
     <div class="m-section-title">导出关卡</div>
     <p class="modal-hint" id="exp-level-status">正在获取关卡列表…</p>
     <div class="m-actions-row" id="exp-level-actions" style="display:none;">
        ${mBtnHtml("全选", "default", { id: "exp-sel-all" })}
        ${mBtnHtml("仅已完成（有截图）", "default", { id: "exp-sel-done" })}
     </div>
     <div class="exp-level-list" id="exp-level-list"></div>
     <div class="m-section-title">CustomStub 统一运行时</div>
     <p class="modal-hint" id="exp-stub-status">正在查询状态…</p>
     <div class="m-actions-row">
        ${mBtnHtml("编译 Runtime DLL", "default", { id: "exp-stub-compile" })}
      </div>`,
    `${mCancelBtnHtml()}${mPrimaryBtnHtml("开始导出")}`,
    { panelClass: "export-set" }
  );
  wireExportStubTools(s.setName);
  void wireExportLevelSelection(s.setName);
  const depsChk = document.getElementById("exp-with-deps") as HTMLInputElement | null;
  const depsHint = document.getElementById("exp-deps-hint");
  const updateDepsHint = (): void => {
    if (!depsHint) return;
    depsHint.textContent = (depsChk?.checked ?? false)
      ? "zip = 关卡 + 依赖包（Loader/运行时/commonW），新玩家一步到位。"
      : "zip 只含关卡，适合已装依赖包的玩家。";
    const countEl = document.getElementById("exp-sel-count");
    const raw = countEl?.textContent ?? "";
    const selected = parseInt(raw.split("/")[0] ?? "", 10);
    const etaEl = document.getElementById("exp-eta");
    if (etaEl && Number.isFinite(selected))
      etaEl.textContent = estimateExportDuration(selected, depsChk?.checked ?? false);
  };
  depsChk?.addEventListener("change", updateDepsHint);
  updateDepsHint();
  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  document.querySelector("[data-ok]")?.addEventListener("click", async () => {
    const okBtn = document.querySelector("[data-ok]") as HTMLButtonElement | null;
    if (okBtn) okBtn.disabled = true;
    // 逐关卡选择：未勾选任何关卡直接拦截；全部勾选 = 全量导出（不传 selectedLevels）。
    const boxes = Array.from(document.querySelectorAll<HTMLInputElement>(".exp-level-check"));
    const checkedScenes = boxes
      .filter((b) => b.checked && !b.disabled && b.dataset.scene)
      .map((b) => b.dataset.scene!);
    if (boxes.length > 0 && checkedScenes.length === 0) {
      setStatus("请至少勾选一个要导出的关卡（可在下方关卡列表中勾选）。", false);
      if (okBtn) okBtn.disabled = false;
      return;
    }
    const selectedLevels =
      boxes.length > 0 && checkedScenes.length < boxes.length ? checkedScenes : undefined;
    const versionInput = document.getElementById("exp-set-version") as HTMLInputElement | null;
    const newVersion = (versionInput?.value ?? "").trim();
    const withDeps = (document.getElementById("exp-with-deps") as HTMLInputElement | null)?.checked ?? false;
    const mode: "all" | "levels" = withDeps ? "all" : "levels";
    const startAt = Date.now();
    suspendBridgeWatch(); // 构建会阻塞 Unity 主线程泵，健康探测会误报掉线
    showBusy("正在启动导出…");
    try {
      if (newVersion && newVersion !== prevVersion) {
        setBusyMessage("保存版本号…");
        await api.updateSetInfo({
          setName: s.setName,
          levelSetName: s.levelSetName,
          levelSetNameZH: s.levelSetNameZH,
          author: s.author,
          version: newVersion,
        });
      }
      activeExportId = await api.startSetExport([s.setName], mode, undefined, selectedLevels);
      closeModal();

      const exportCount = boxes.length > 0 ? checkedScenes.length : s.levelCount;
      await awaitExportAndDownload(s.setName, startAt, exportCount, withDeps);
      await renderSetList(app);
    } catch (e) {
      setBusyResult((e as Error).message);
      setStatus((e as Error).message, false);
      if (okBtn) okBtn.disabled = false; // 允许重试（弹窗此时可能仍打开）
    } finally {
      resumeBridgeWatch();
      hideBusy();
    }
  });
}

/** 导出弹窗「导出关卡」勾选区（单集导出专用）：拉取关卡列表渲染复选行，
 *  默认勾选 = 已上传截图且场景存在（未完成关卡默认不导出，可手动勾选）。
 *  列表获取失败时降级为提示（导出走全量）。 */
async function wireExportLevelSelection(setName: string): Promise<void> {
  const listEl = document.getElementById("exp-level-list");
  const statusEl = document.getElementById("exp-level-status");
  const actionsEl = document.getElementById("exp-level-actions");
  if (!listEl || !statusEl) return;
  try {
    const levels = await api.fetchLevels(setName);
    if (!levels || levels.length === 0) {
      statusEl.textContent = "关卡集没有关卡，将导出空关卡集。";
      return;
    }
    statusEl.textContent = "无截图的关卡默认不勾选，可手动勾选。";
    if (actionsEl) actionsEl.style.display = "";
    listEl.innerHTML = levels
      .map((lv, idx) => {
        const shot = lv.screenshotPath ? api.imageFloorUrl(lv.screenshotPath) : "";
        const name = lv.levelNameZH || lv.levelName || lv.sceneName;
        const badge = !lv.hasScene
          ? '<span class="exp-level-badge danger">场景缺失</span>'
          : lv.hasScreenshot
            ? ""
            : '<span class="exp-level-badge warn">未上传截图</span>';
        return `
      <label class="exp-level-row${lv.hasScene ? "" : " no-scene"}">
        <input type="checkbox" class="exp-level-check" data-scene="${esc(lv.sceneName)}" data-shot="${lv.hasScreenshot ? "1" : "0"}"${lv.hasScene ? "" : " disabled"}${lv.hasScreenshot && lv.hasScene ? " checked" : ""}>
        <span class="exp-level-shot">${shot ? `<img src="${esc(shot)}" alt="" loading="lazy">` : '<span class="empty-note">无截图</span>'}</span>
        <span class="exp-level-meta">
          <span class="exp-level-name">${idx + 1}. ${esc(name)}</span>
          <span class="exp-level-scene">${esc(lv.sceneName)}</span>
        </span>
        ${badge}
      </label>`;
      })
      .join("");
    const syncCount = (): void => {
      const boxes = Array.from(listEl.querySelectorAll<HTMLInputElement>(".exp-level-check"));
      const checked = boxes.filter((b) => b.checked).length;
      const countEl = document.getElementById("exp-sel-count");
      if (countEl) countEl.textContent = `${checked}/${boxes.length}`;
      const etaEl = document.getElementById("exp-eta");
      const withDeps = (document.getElementById("exp-with-deps") as HTMLInputElement | null)?.checked ?? false;
      if (etaEl) etaEl.textContent = estimateExportDuration(checked, withDeps);
      const okBtn = document.querySelector("[data-ok]") as HTMLButtonElement | null;
      if (okBtn) okBtn.disabled = checked === 0;
    };
    listEl.querySelectorAll<HTMLInputElement>(".exp-level-check").forEach((b) =>
      b.addEventListener("change", syncCount)
    );
    document.getElementById("exp-sel-all")?.addEventListener("click", () => {
      listEl.querySelectorAll<HTMLInputElement>(".exp-level-check").forEach((b) => {
        if (!b.disabled) b.checked = true;
      });
      syncCount();
    });
    document.getElementById("exp-sel-done")?.addEventListener("click", () => {
      listEl.querySelectorAll<HTMLInputElement>(".exp-level-check").forEach((b) => {
        if (!b.disabled) b.checked = b.dataset.shot === "1";
      });
      syncCount();
    });
    syncCount();
  } catch (e) {
    statusEl.textContent = `关卡列表获取失败（${(e as Error).message}），将按全量导出。`;
  }
}

/** 多集合并导出：一次打包多个关卡集到同一 zip（OC2DIYLevel/levels/&lt;set1&gt;/、
 *  &lt;set2&gt;/… 并列，依赖包勾选时整包只带一份）。弹窗内可逐集改版本号
 *  （导出前逐个保存，写入 LevelSetInfo 与 zip 文件名）。 */
function confirmExportMultiSet(app: HTMLElement, sets: LevelSetInfo[]): void {
  const joinedKey = sets.map((s) => s.setName).join("+");
  const totalLevels = sets.reduce((n, s) => n + (s.levelCount || 0), 0);
  const displayName = (s: LevelSetInfo): string => s.levelSetNameZH || s.levelSetName || s.setName;
  const versionRows = sets
    .map(
      (s) => `
      <label class="m-field">版本号 · ${esc(displayName(s))}（${esc(s.setName)}，${s.levelCount} 关，当前 v${esc((s.version || "").trim() || "0")}）
        <input type="text" class="exp-multi-version" data-set="${esc(s.setName)}" autocomplete="off"
               placeholder="${esc((s.version || "").trim() || "0.1")}" value="${esc((s.version || "").trim())}">
      </label>`
    )
    .join("");
  openModal(
    `合并导出 ${sets.length} 个关卡集`,
    `<p>打包 <b>${sets.map((s) => esc(displayName(s))).join("、")}</b> 到同一个 zip（各集目录并列，共 ${totalLevels} 关），<span id="exp-eta">${estimateExportDuration(totalLevels)}</span>。</p>
     <p class="modal-hint">合并导出包含各集全部关卡（跳过关卡请用单集导出）。各集版本号（不改则沿用）：</p>
     ${versionRows}
     <label class="m-field" style="flex-direction:row;align-items:center;gap:8px;">
        <input type="checkbox" id="exp-with-deps" style="width:auto;">
        <span>同时携带依赖包（整包只带一份）</span>
      </label>
     <p class="modal-hint" id="exp-deps-hint"></p>
     <div class="m-section-title">CustomStub 统一运行时</div>
     <p class="modal-hint" id="exp-stub-status">正在查询状态…</p>
     <div class="m-actions-row">
       ${mBtnHtml("编译 Runtime DLL", "default", { id: "exp-stub-compile" })}
     </div>`,
    `${mCancelBtnHtml()}${mPrimaryBtnHtml("开始导出")}`
  );
  wireExportStubTools(sets[0].setName); // 统一运行时与集无关，任取一个集名查询即可
  const depsChk = document.getElementById("exp-with-deps") as HTMLInputElement | null;
  const depsHint = document.getElementById("exp-deps-hint");
  const updateDepsHint = (): void => {
    if (!depsHint) return;
    depsHint.textContent = (depsChk?.checked ?? false)
      ? "zip = 各集关卡 + 一份依赖包，新玩家一步到位。"
      : "zip 只含各集关卡，适合已装依赖包的玩家。";
    const etaEl = document.getElementById("exp-eta");
    if (etaEl) etaEl.textContent = estimateExportDuration(totalLevels, depsChk?.checked ?? false);
  };
  depsChk?.addEventListener("change", updateDepsHint);
  updateDepsHint();
  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  document.querySelector("[data-ok]")?.addEventListener("click", async () => {
    const okBtn = document.querySelector("[data-ok]") as HTMLButtonElement | null;
    if (okBtn) okBtn.disabled = true;
    const withDeps = (document.getElementById("exp-with-deps") as HTMLInputElement | null)?.checked ?? false;
    const mode: "all" | "levels" = withDeps ? "all" : "levels";
    const startAt = Date.now();
    suspendBridgeWatch(); // 构建会阻塞 Unity 主线程泵，健康探测会误报掉线
    showBusy("正在启动合并导出…");
    try {
      // 逐集保存有变化的版本号（与单集导出弹窗同链路）。
      const inputs = document.querySelectorAll<HTMLInputElement>(".exp-multi-version");
      for (const inp of Array.from(inputs)) {
        const s = sets.find((x) => x.setName === (inp.dataset.set || ""));
        if (!s) continue;
        const newVersion = inp.value.trim();
        const prevVersion = (s.version || "").trim();
        if (newVersion && newVersion !== prevVersion) {
          setBusyMessage(`保存版本号（${s.setName}）…`);
          await api.updateSetInfo({
            setName: s.setName,
            levelSetName: s.levelSetName,
            levelSetNameZH: s.levelSetNameZH,
            author: s.author,
            version: newVersion,
          });
        }
      }
      activeExportId = await api.startSetExport(sets.map((s) => s.setName), mode);
      closeModal();

      await awaitExportAndDownload(joinedKey, startAt, totalLevels, withDeps);
      await renderSetList(app);
    } catch (e) {
      setBusyResult((e as Error).message);
      setStatus((e as Error).message, false);
      if (okBtn) okBtn.disabled = false; // 允许重试（弹窗此时可能仍打开）
    } finally {
      resumeBridgeWatch();
      hideBusy();
    }
  });
}

/** 依赖包打包版本输入规范化（镜像后端 NormalizeDepsVersion）：trim → 去前导 v →
 *  非法字符替换为 '-'；空返回 null（由调用方阻断）。 */
function normalizeDepsVersionInput(raw: string): string | null {
  let v = raw.trim();
  if (/^v/i.test(v)) v = v.replace(/^v/i, "").trim();
  if (!v) return null;
  return v.replace(/[^\w.-]/g, "-");
}

/** 依赖包清单渲染：逐条目（文件名 + 说明 + 状态 + 大小）。 */
function renderDepsManifestRows(entries: DepsManifestEntry[]): string {
  return entries
    .map((e) => {
      const stateHtml =
        e.state === "ok" || e.state === "fresh"
          ? `<span class="deps-m-state ok" title="将打包">✓</span>`
          : e.state === "stale"
            ? `<span class="deps-m-state warn" title="过期：先「编译 Runtime DLL」">●</span>`
            : `<span class="deps-m-state err" title="缺失">✗</span>`;
      const size = e.sizeBytes > 0 ? formatBytes(e.sizeBytes) : "—";
      return `<div class="deps-m-row">
        <div class="deps-m-file"><code>${esc(e.label)}</code><span class="deps-m-note">${esc(e.note)}</span></div>
        <div class="deps-m-meta">${stateHtml}<span class="deps-m-size">${size}</span></div>
      </div>`;
    })
    .join("");
}

/** 清单端点失败时的静态兜底（条目与后端 AddDependencyEntries 一致，不带实时状态）。 */
const DEPS_MANIFEST_FALLBACK: DepsManifestEntry[] = [
  { zipPath: "OC2DIYLevelRuntimeWLoader/Loader.dll", label: "Loader.dll", state: "ok", sizeBytes: 0, note: "BepInEx 插件：加载依赖与统一运行时" },
  { zipPath: "OC2DIYLevelRuntimeWLoader/version.txt", label: "version.txt", state: "ok", sizeBytes: 0, note: "Loader/debugLog 构建版本记录" },
  { zipPath: "OC2DIYLevelRuntimeWLoader/debugLog.dll", label: "debugLog.dll", state: "ok", sizeBytes: 0, note: "会话日志插件（可选）" },
  { zipPath: "OC2DIYLevelRuntimeWLoader/log_config.txt", label: "log_config.txt", state: "ok", sizeBytes: 0, note: "debugLog 配置（可选）" },
  { zipPath: "OC2DIYLevelRuntimeWLoader/readme.txt", label: "readme.txt", state: "ok", sizeBytes: 0, note: "安装与使用说明" },
  { zipPath: "OC2DIYLevelRuntimeWLoader/webcustomstub_runtime", label: "webcustomstub_runtime", state: "stale", sizeBytes: 0, note: "统一运行时 bundle——需先「编译 Runtime DLL」" },
  { zipPath: "OC2DIYLevelRuntimeWLoader/commonW1", label: "commonW1", state: "ok", sizeBytes: 0, note: "编辑器增量素材（必备；导出时删旧重打，此处大小为当前产物仅供参考）" },
  { zipPath: "OC2DIYLevelRuntimeWLoader/commonW2", label: "commonW2", state: "ok", sizeBytes: 0, note: "汉堡菜谱素材（依赖包通用，无条件携带；导出时删旧重打）" },
  { zipPath: "OC2DIYLevelRuntimeWLoader/commonW3", label: "commonW3", state: "ok", sizeBytes: 0, note: "扩展素材包（源目录存在即导出时删旧重打并携带；导出前无产物故大小显示 —，可随时用 Unity 菜单「重新打包 commonW 素材包」单独重打）" },
  { zipPath: "OC2DIYLevelRuntimeWLoader/commonW5", label: "commonW5", state: "ok", sizeBytes: 0, note: "Web 增量包：OC1/AYCE BGM + 桌台皮肤 + 食材 + 卷饼菜谱（源目录存在即导出时删旧重打并携带）" },
  { zipPath: "OC2DIYLevelRuntimeWLoader/commonW6", label: "commonW6", state: "ok", sizeBytes: 0, note: "统一菜谱与 oc2_dlc_story 造景/地板补充包（bundle 引用 SO + 空壳 wrapper；源目录存在即携带）" },
  { zipPath: "OC2DIYLevelRuntimeWLoader/package_version.txt", label: "package_version.txt", state: "ok", sizeBytes: 0, note: "导出时自动生成：打包版本/时间/环境 + 文件 MD5" },
];

/** 单独导出依赖包 OC2DIYLevelRuntimeWLoader（Loader.dll + 统一运行时 + commonW1/W2/W3…）。
 *  导出按钮始终可点：统一运行时非 fresh 时后端闸口自动编译并挂起续跑（前端仅展示
 *  状态），commonW 产物缺失由后端校验阻断并报错——前端不做检测拦截。 */
function confirmExportDeps(sets: LevelSetInfo[]): void {
  if (!sets || sets.length === 0) {
    setStatus("请先创建至少一个关卡集（依赖包导出需要一个已存在的关卡集做路径校验）。", false);
    return;
  }
  // 依赖包不含任何关卡；后端需要一个已存在的关卡集名做路径校验。
  const anchorSet = sets[0].setName;
  openModal(
    "导出依赖包 · OC2DIYLevelRuntimeWLoader",
    `<div class="m-section-title">打包清单</div>
     <div class="deps-manifest" id="exp-deps-manifest"><p class="modal-hint">正在获取打包清单…</p></div>
     <label class="m-field">打包版本 version<input type="text" id="exp-deps-version" autocomplete="off" placeholder="与运行时 SSOT 一致（如 v3.9.1）" value=""></label>
      <p class="modal-hint" id="exp-deps-version-hint">打包版本用于 zip 文件名，不影响 Loader 与关卡的版本门控。</p>
     <p class="modal-hint" id="exp-deps-zipname"></p>
     <div class="m-section-title">CustomStub 统一运行时</div>
     <p class="modal-hint" id="exp-stub-status">正在查询状态…</p>
     <div class="m-actions-row">
      ${mBtnHtml("编译 Runtime DLL", "default", { id: "exp-stub-compile" })}
     </div>`,
    `${mCancelBtnHtml()}${mPrimaryBtnHtml("导出依赖包")}`
  );

  const okBtn = document.querySelector("[data-ok]") as HTMLButtonElement | null;
  const manifestEl = document.getElementById("exp-deps-manifest");
  const versionInput = document.getElementById("exp-deps-version") as HTMLInputElement | null;
  const zipnameEl = document.getElementById("exp-deps-zipname");

  // 状态仅展示：DLL 非 fresh 时后端导出闸口会自动编译并续跑（无需手动点「编译」）。
  wireExportStubTools(anchorSet);

  // zip 文件名实时预览（日期戳与后端 yyyyMMdd 一致）。
  const now = new Date();
  const stamp = `${now.getFullYear()}${String(now.getMonth() + 1).padStart(2, "0")}${String(now.getDate()).padStart(2, "0")}`;
  const updateZipPreview = (): void => {
    const norm = normalizeDepsVersionInput(versionInput?.value ?? "");
    if (zipnameEl)
      zipnameEl.textContent = norm
        ? `zip 文件名：OC2DIYLevelRuntimeWLoader_v${norm}_${stamp}.zip`
        : "请输入依赖包打包版本";
  };
  versionInput?.addEventListener("input", updateZipPreview);
  updateZipPreview();

  // 实时清单 + 上次打包版本预填（失败回落静态清单）。
  const loadManifest = async (): Promise<void> => {
    if (!manifestEl) return;
    try {
      const m = await api.fetchDepsExportManifest();
      manifestEl.innerHTML = renderDepsManifestRows(m.entries);
      if (versionInput) {
        const prefill = m.lastDepsVersion || m.runtimeVersion;
        if (prefill) versionInput.value = `v${prefill}`;
      }
      updateZipPreview();
    } catch (e) {
      manifestEl.innerHTML = `<p class="modal-hint">实时清单获取失败（${esc((e as Error).message)}），以下为默认打包内容：</p>${renderDepsManifestRows(DEPS_MANIFEST_FALLBACK)}`;
    }
  };
  void loadManifest();

  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  document.querySelector("[data-ok]")?.addEventListener("click", async () => {
    if (okBtn) okBtn.disabled = true;
    const norm = normalizeDepsVersionInput(versionInput?.value ?? "");
    if (!norm) {
      setStatus("请输入依赖包打包版本。", false);
      if (okBtn) okBtn.disabled = false;
      return;
    }
    const startAt = Date.now();
    suspendBridgeWatch();
    showBusy("正在导出依赖包…");
    try {
      // DLL 新鲜度交给后端导出闸口：非 fresh 自动编译并续跑（无需手动点「编译」）。
      activeExportId = await api.startSetExport([anchorSet], "deps", norm);
      closeModal();
      const deadline = Date.now() + 15 * 60 * 1000;
      const queueWait = { phase: "", since: Date.now() };
      for (;;) {
        if (Date.now() > deadline) throw new Error("导出超时（15 分钟），请查看 Unity Console。");
        await new Promise((r) => setTimeout(r, 2000));
        let st2: SetExportStatus;
        try {
          st2 = await api.fetchSetExportStatus();
        } catch {
          setBusyMessage("连接恢复中，正在重新获取依赖包导出进度…", "保留最近一次阶段进度；网络或 Unity 域重载恢复后自动继续。");
          continue;
        }
        if (!updateExportStages(st2, anchorSet, "deps")) continue;
        if (st2.status === "done") {
          setBusyMessage("导出完成，正在下载 zip…");
          const res = await api.downloadSetExportZip(anchorSet, st2.zipFileName);
          const url = URL.createObjectURL(res.blob);
          const a = document.createElement("a");
          a.href = url;
          a.download = res.fileName;
          a.click();
          setTimeout(() => URL.revokeObjectURL(url), 1000);
          setStatus(`已导出依赖包 ${res.fileName}（${st2.fileCount} 个文件），已开始下载`);
          break;
        }
        const hint = st2.message || EXPORT_PHASE_HINT[st2.phase] || "导出中…";
        setBusyMessage(
          `${hint}（已进行 ${fmtElapsed(Date.now() - startAt)}）`,
          queueFocusNote(queueWait, st2.phase || "")
        );
      }
    } catch (e) {
      setBusyResult((e as Error).message);
      setStatus((e as Error).message, false);
      if (okBtn) okBtn.disabled = false; // 允许重试（弹窗此时可能仍打开）
    } finally {
      resumeBridgeWatch();
      hideBusy();
    }
  });
}

/** 导出弹窗内的 CustomStub 统一运行时工具（仅「编译 Runtime DLL」）。
 *  统一单程序集重构后不再有「拷贝到关卡集/同步更新」（每集副本链已废除），
 *  只需编译打包唯一的 WebCustomStubRuntime。写盘会触发 Unity 重编译与域重载
 *  （HTTP 连接重置属预期），故先容忍断连、再轮询 health 恢复、等 DLL 新鲜。
 *  onStateChange（可选）：dllState 变化回调（"fresh"|"stale"|"missing"|
 *  "noStub"|"error"）——仅作状态展示；DLL 新鲜度由导出闸口自动处理。 */
function wireExportStubTools(setName: string, onStateChange?: (dllState: string) => void): void {
  const statusEl = document.getElementById("exp-stub-status");
  const compileBtn = document.getElementById("exp-stub-compile") as HTMLButtonElement | null;
  if (!statusEl || !compileBtn) return;

  const setBusyState = (busy: boolean): void => {
    compileBtn.disabled = busy;
  };

  const refreshStatus = async (): Promise<void> => {
    try {
      const st = await api.fetchSetStubStatus(setName);
      statusEl.textContent =
        st.dllState === "fresh" ? `统一运行时 ${st.asmName} 已就绪（DLL fresh）`
        : st.dllState === "stale" ? "统一运行时 DLL 过期（导出时将自动编译）"
        : st.dllState === "missing" ? "统一运行时 DLL 未编译（导出时将自动编译）"
        : "统一运行时状态未知";
      if (onStateChange) onStateChange(st.dllState);
    } catch (e) {
      statusEl.textContent = `CustomStub 工具不可用：${(e as Error).message}（不影响普通关卡导出）`;
      compileBtn.disabled = true;
      if (onStateChange) onStateChange("error");
    }
  };

  /** 等域重载结束（health 恢复）后再等 DLL 变 fresh。 */
  const waitSettled = async (): Promise<void> => {
    const deadline = Date.now() + 3 * 60 * 1000;
    for (;;) {
      if (Date.now() > deadline) throw new Error("等待 Unity 编译超时（3 分钟），请查看 Unity Console。");
      await new Promise((r) => setTimeout(r, 1500));
      if (!(await api.fetchHealth())) continue; // 域重载中，连接重置属预期
      try {
        const st = await api.fetchSetStubStatus(setName);
        if (st.dllState === "fresh") return;
      } catch {
        // 服务尚未完全就绪，继续等
      }
    }
  };

  const run = async (): Promise<void> => {
    setBusyState(true);
    suspendBridgeWatch(); // 域重载期间健康探测会误报掉线
    statusEl.textContent = "编译 Runtime DLL 中（Unity 编译 → 打包 webcustomstub_runtime，稍候自动刷新）…";
    try {
      let msg = "";
      try {
        msg = await api.stubCompileDll(setName);
      } catch (e) {
        if (!(e instanceof TypeError)) throw e; // 仅容忍域重载造成的网络中断
      }
      await waitSettled();
      statusEl.textContent = msg ? `完成：${msg}` : "完成";
    } catch (e) {
      statusEl.textContent = `失败：${(e as Error).message}`;
    } finally {
      resumeBridgeWatch();
      setBusyState(false);
      await refreshStatus();
    }
  };

  compileBtn.addEventListener("click", () => void run());
  void refreshStatus();
}

function openCreateSetModal(app: HTMLElement): void {  openModal(
    "新建关卡集",
    `
    <label class="m-field">关卡集标识（目录名，仅小写字母/数字/下划线，大写自动转小写）<input type="text" id="set-name" placeholder="my_set"></label>
    <label class="m-field">英文名 levelSetName<input type="text" id="set-en" placeholder="My Set"></label>
    <label class="m-field">中文名 levelSetNameZH<input type="text" id="set-zh" placeholder="我的关卡集"></label>
    <label class="m-field">作者 author<input type="text" id="set-author"></label>
    <p class="modal-hint">将在 Assets/LevelSets/&lt;标识&gt;/ 下创建 data/、scenes/ 目录与 LevelSetInfo.asset。</p>
    `,
    `${mCancelBtnHtml()}${mPrimaryBtnHtml("创建")}`
  );
  wireIdentInput("set-name");
  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  document.querySelector("[data-ok]")?.addEventListener("click", async () => {
    try {
      const setName = (document.getElementById("set-name") as HTMLInputElement).value.trim();
      if (!setName) return setStatus("请填写关卡集标识", false);
      if (!IDENT_RE.test(setName)) return setStatus("关卡集标识仅允许小写字母/数字/下划线", false);
      showBusy("创建关卡集…");
      await api.createSet({
        setName,
        levelSetName: (document.getElementById("set-en") as HTMLInputElement).value.trim(),
        levelSetNameZH: (document.getElementById("set-zh") as HTMLInputElement).value.trim(),
        author: (document.getElementById("set-author") as HTMLInputElement).value.trim(),
      });
      closeModal();
      setStatus("已创建关卡集");
      await renderSetList(app);
    } catch (e) {
      setStatus((e as Error).message, false);
    } finally {
      hideBusy();
    }
  });
}

function openEditSetModal(app: HTMLElement, s: LevelSetInfo): void {
  openModal(
    `编辑关卡集 · ${s.setName}`,
    `
    <label class="m-field">英文名 levelSetName<input type="text" id="se-en" value="${esc(s.levelSetName)}"></label>
    <label class="m-field">中文名 levelSetNameZH<input type="text" id="se-zh" value="${esc(s.levelSetNameZH)}"></label>
    <label class="m-field">作者 author<input type="text" id="se-author" value="${esc(s.author)}"></label>
    <label class="m-field">版本 version<input type="text" id="se-version" value="${esc(s.version)}"></label>
    <p class="modal-hint">修改 version 会自动重算 uid（街机大厅检索用）。如需删除整个关卡集，请在列表卡片点击「删除」。</p>
    `,
    `${mCancelBtnHtml()}${mPrimaryBtnHtml("保存")}`
  );
  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  document.querySelector("[data-ok]")?.addEventListener("click", async () => {
    try {
      showBusy("保存关卡集信息…");
      await api.updateSetInfo({
        setName: s.setName,
        levelSetName: (document.getElementById("se-en") as HTMLInputElement).value.trim(),
        levelSetNameZH: (document.getElementById("se-zh") as HTMLInputElement).value.trim(),
        author: (document.getElementById("se-author") as HTMLInputElement).value.trim(),
        version: (document.getElementById("se-version") as HTMLInputElement).value.trim(),
      });
      closeModal();
      setStatus("已保存关卡集信息");
      await renderSetList(app);
    } catch (e) {
      setStatus((e as Error).message, false);
    } finally {
      hideBusy();
    }
  });
}

// ==================== Level list ====================

/** 依赖统计来源库显示名（custom = 本集自定义内容，其余原样）。 */
function depLibLabel(lib: string): string {
  if (lib === "custom") return "自定义";
  return lib;
}

/** 单关依赖徽标行（other 归入内置资源不展示；无统计或无依赖时为空）。 */
function depBadgesHtml(usage: LevelResourceUsage | undefined): string {
  if (!usage || !usage.libs) return "";
  const shown = usage.libs.filter((l) => l.library !== "other");
  if (shown.length === 0) return "";
  return `
        <div class="m-deps">
          ${shown
            .map(
              (l) =>
                `<span class="m-badge dep" title="${esc(depLibLabel(l.library))}：本关引用 ${l.distinctAssets} 个资源">${esc(depLibLabel(l.library))}×${l.distinctAssets}</span>`
            )
            .join(" ")}
        </div>`;
}

/** 整集依赖汇总条（各库：使用关卡数 / 整集去重资产数）。 */
function depSummaryHtml(summary: SetLibSummary[] | undefined): string {
  if (!summary || summary.length === 0) return "";
  const shown = summary.filter((s) => s.library !== "other");
  if (shown.length === 0) return "";
  return `
    <div class="m-deps-summary">
      <span class="muted">本集依赖：</span>
      ${shown
        .map(
          (s) =>
            `<span class="m-badge dep" title="${esc(depLibLabel(s.library))}：${s.levelCount} 个关卡使用，整集去重 ${s.distinctAssets} 个资源">${esc(depLibLabel(s.library))} ${s.levelCount}关/${s.distinctAssets}资源</span>`
        )
        .join(" ")}
    </div>`;
}

/** 分组名 → 稳定展示色（仅用于 UI 配色，同名同色）。 */
function groupAccentColor(name: string): string {
  let h = 0;
  for (let i = 0; i < name.length; i++) h = (h * 31 + name.charCodeAt(i)) % 360;
  return `hsl(${h}, 70%, 55%)`;
}

async function renderLevelList(app: HTMLElement, setName: string): Promise<void> {
  syncManagePath(manageLevelListPath(setName));
  const content = shell(app, `关卡列表 · ${setName}`, "返回关卡集", () => void renderSetList(app));
  setBusy(`加载 ${setName} 的关卡…`);
  let levels: LevelSummary[] = [];
  let statsByPath = new Map<string, LevelResourceUsage>();
  let statsSummary: SetLibSummary[] | undefined;
  try {
    // 依赖统计失败不阻断关卡列表（降级为不显示徽标）
    const [lv, stats] = await Promise.all([
      api.fetchLevels(setName),
      api.fetchResourceStats(setName).catch(() => null),
    ]);
    levels = lv;
    if (stats) {
      statsByPath = new Map((stats.levels ?? []).map((s) => [s.assetPath, s]));
      statsSummary = stats.summary;
    }
  } catch (e) {
    showError(e);
    return;
  }
  setStatus(`共 ${levels.length} 个关卡`);

  let setInfo: LevelSetInfo | undefined;
  try {
    setInfo = (await api.fetchSets()).find((s) => s.setName === setName);
  } catch {
    /* 忽略：回退为仅显示 ID */
  }
  let setDisplay = esc(setName);
  if (setInfo?.levelSetNameZH) setDisplay = esc(setInfo.levelSetNameZH);
  if (setInfo?.levelSetName) setDisplay += ` <span class="muted">(${esc(setInfo.levelSetName)})</span>`;
  setDisplay += ` <span class="muted">[${esc(setName)}]</span>`;

  const levelIds = levels.map((lv, idx) => lv.dataDir.split("/").pop() || `level${idx}`);

  const cardHtml = (lv: LevelSummary, idx: number): string => {
    const id = levelIds[idx];
    const shot = lv.screenshotPath ? api.imageFloorUrl(lv.screenshotPath) : "";
    const title = lv.levelNameZH || lv.levelName || id;
    const enName = lv.levelNameZH && lv.levelName ? lv.levelName : "";
    return `
      <div class="m-card m-level-card">
        ${levels.length > 1 ? `<label class="m-level-pick" title="选择此关卡（可批量删除）"><input type="checkbox" data-pick="${esc(id)}" aria-label="选择关卡 ${esc(title)}"></label>` : ""}
        <div class="m-level-shot${shot ? "" : " empty"}">
          ${shot ? `<img src="${esc(shot)}" alt="截图" loading="lazy">` : '<span class="muted">无截图</span>'}
        </div>
        <h3 title="${esc(title)}">${esc(title)}${enName ? ` <span class="muted">(${esc(enName)})</span>` : ""}</h3>
        <div class="m-meta">
          ${lv.hasScene ? '<span class="m-badge ok">场景</span>' : '<span class="m-badge warn">缺场景</span>'}
          <span class="muted">第 ${idx + 1} 关 · ${esc(lv.sceneName)} · ${esc(id)}</span>
        </div>
${depBadgesHtml(statsByPath.get(lv.assetPath))}
        <div class="m-actions">
          ${mBtnHtml("编辑", "primary", { "data-edit": esc(lv.assetPath) })}
          ${mBtnHtml("📋 汇总", "default", { "data-summary": esc(lv.assetPath) })}
          ${mBtnHtml("打开布局", "default", { "data-layout": esc(lv.sceneAssetPath) })}
          ${mBtnHtml("✏️ 重命名", "default", { "data-rename": esc(id), "data-rename-scene": esc(lv.sceneName) })}
          ${mBtnHtml("删除", "danger", { "data-del": esc(id) })}
        </div>
      </div>`;
  };

  // 分组展示：组顺序 = 各组在关卡序列中首次出现先后；组内 = 关卡原顺序（游戏顺序不变）。
  const groupOrder: string[] = [];
  const groupMembers = new Map<string, number[]>();
  levels.forEach((lv, idx) => {
    const g = (lv.group ?? "").trim();
    if (!g) return;
    let arr = groupMembers.get(g);
    if (!arr) {
      arr = [];
      groupMembers.set(g, arr);
      groupOrder.push(g);
    }
    arr.push(idx);
  });
  const ungroupedIdx = levels.map((_, i) => i).filter((i) => !(levels[i].group ?? "").trim());

  let gridHtml: string;
  if (groupOrder.length > 0) {
    const sections = groupOrder.map((g) => {
      const idxs = groupMembers.get(g)!;
      return `
      <div class="m-group-section">
        <div class="m-group-head"><span class="m-group-dot" style="--grp-color: ${groupAccentColor(g)}"></span><span class="m-group-title">${esc(g)}</span><span class="m-group-count">${idxs.length} 关</span></div>
        <div class="m-grid m-level-grid">${idxs.map((i) => cardHtml(levels[i], i)).join("")}</div>
      </div>`;
    });
    if (ungroupedIdx.length > 0) {
      sections.push(`
      <div class="m-group-section">
        <div class="m-group-head"><span class="m-group-dot muted"></span><span class="m-group-title muted">未分组</span><span class="m-group-count">${ungroupedIdx.length} 关</span></div>
        <div class="m-grid m-level-grid">${ungroupedIdx.map((i) => cardHtml(levels[i], i)).join("")}</div>
      </div>`);
    }
    gridHtml = sections.join("");
  } else {
    gridHtml = `<div class="m-grid m-level-grid">${levels.map((lv, i) => cardHtml(lv, i)).join("") || '<p class="muted">暂无关卡</p>'}</div>`;
  }

  content.innerHTML = `
    <div class="m-actions-row m-sticky-toolbar">
      ${mBtnHtml("+ 新建关卡", "primary", { id: "new-level" })}
      ${levels.length > 1 ? mBtnHtml("⇅ 调整顺序", "default", { id: "reorder-levels" }) : ""}
      ${levels.length > 1 ? mBtnHtml("全选", "default", { id: "levels-select-all", title: "勾选全部关卡" }) : ""}
      ${levels.length > 1 ? mBtnHtml("批量删除所选 (", "danger", { id: "batch-del", disabled: "", title: "删除勾选的关卡（先预览待删文件）" }, "", `<span id="batch-del-count">0</span>)`) : ""}
      ${levels.length > 0 ? mBtnHtml("🖼 一键导出关卡截图", "default", { id: "shots-export" }) : ""}
      ${mBtnHtml("📦 依赖管理", "default", { id: "set-deps", title: "Bundle 依赖分析与 LevelInfoSO.dependencies 编辑" })}
      <span class="muted">当前关卡集：<b>${setDisplay}</b></span>
    </div>
${depSummaryHtml(statsSummary)}
    <div class="m-section-title">关卡</div>
${gridHtml}
  `;

  document.getElementById("new-level")?.addEventListener("click", () => openCreateLevelModal(app, setName));
  document.getElementById("set-deps")?.addEventListener("click", () => goDependenciesPage(setName));
  document.getElementById("reorder-levels")?.addEventListener("click", () => openReorderModal(app, setName, levels));
  document.getElementById("shots-export")?.addEventListener("click", async () => {
    const btn = document.getElementById("shots-export") as HTMLButtonElement | null;
    if (btn) btn.disabled = true;
    setStatus("正在合成关卡截图…");
    try {
      const grid = content.querySelector<HTMLElement>(".m-level-grid");
      const exportData: LevelShotExportData = {
        title: setInfo?.levelSetNameZH || setInfo?.levelSetName || setName,
        sub: `${setInfo?.levelSetName || setName} · 共 ${levels.length} 关`,
        // 仅中英文名 + 截图：不带关卡标识/序号元信息与按钮（无名的关卡回退为「第 N 关」）
        cards: levels.map((lv, idx) => ({
          screenshotUrl: lv.screenshotPath ? api.imageFloorUrl(lv.screenshotPath) : "",
          nameZh: lv.levelNameZH || lv.levelName || `第 ${idx + 1} 关`,
          nameEn: lv.levelNameZH && lv.levelName ? lv.levelName : "",
        })),
      };
      const width = grid ? grid.getBoundingClientRect().width : 1200;
      const fileName = `${exportData.title}_关卡截图.png`;
      await exportLevelShotsPng(exportData, width, fileName);
      setStatus(`已导出 ${fileName}（${levels.length} 关）`);
    } catch (e) {
      setStatus((e as Error).message, false);
    } finally {
      if (btn) btn.disabled = false;
    }
  });

  content.querySelectorAll<HTMLButtonElement>("[data-edit]").forEach((b) =>
    b.addEventListener("click", () => void renderLevelDetail(app, setName, b.dataset.edit!))
  );
  content.querySelectorAll<HTMLButtonElement>("[data-summary]").forEach((b) =>
    b.addEventListener("click", () => void renderLevelSummary(app, setName, b.dataset.summary!))
  );
  content.querySelectorAll<HTMLButtonElement>("[data-layout]").forEach((b) =>
    b.addEventListener("click", () => goLayout(b.dataset.layout!))
  );
  content.querySelectorAll<HTMLButtonElement>("[data-del]").forEach((b) =>
    b.addEventListener("click", () => confirmDeleteLevel(app, setName, b.dataset.del!))
  );
  content.querySelectorAll<HTMLButtonElement>("[data-rename]").forEach((b) =>
    b.addEventListener("click", () =>
      openRenameLevelModal(setName, b.dataset.rename!, b.dataset.renameScene ?? "", () =>
        renderLevelList(app, setName)
      )
    )
  );

  // 批量删除：卡片勾选 + 工具栏全选/删除（勾选状态仅当前列表渲染周期内有效）。
  const picked = new Set<string>();
  const pickBoxes = Array.from(content.querySelectorAll<HTMLInputElement>("[data-pick]"));
  const batchBtn = document.getElementById("batch-del") as HTMLButtonElement | null;
  const batchCount = document.getElementById("batch-del-count");
  const selectAllBtn = document.getElementById("levels-select-all") as HTMLButtonElement | null;
  const syncPick = (): void => {
    if (batchCount) batchCount.textContent = String(picked.size);
    if (batchBtn) batchBtn.disabled = picked.size === 0;
    pickBoxes.forEach((b) => b.closest(".m-level-card")?.classList.toggle("picked", b.checked));
    if (selectAllBtn) {
      const all = pickBoxes.length > 0 && pickBoxes.every((b) => b.checked);
      selectAllBtn.textContent = all ? "取消全选" : "全选";
      selectAllBtn.title = all ? "取消勾选全部关卡" : "勾选全部关卡";
    }
  };
  pickBoxes.forEach((b) =>
    b.addEventListener("change", () => {
      const id = b.dataset.pick!;
      if (b.checked) picked.add(id);
      else picked.delete(id);
      syncPick();
    })
  );
  selectAllBtn?.addEventListener("click", () => {
    const all = pickBoxes.length > 0 && pickBoxes.every((b) => b.checked);
    pickBoxes.forEach((b) => {
      b.checked = !all;
      const id = b.dataset.pick!;
      if (b.checked) picked.add(id);
      else picked.delete(id);
    });
    syncPick();
  });
  batchBtn?.addEventListener("click", () => {
    const ids = levelIds.filter((id) => picked.has(id));
    if (ids.length === 0) return;
    void confirmDeleteLevels(app, setName, ids, levels);
  });
  syncPick();
}

function openReorderModal(app: HTMLElement, setName: string, levels: LevelSummary[]): void {
  const ids0 = levels.map((lv, idx) => lv.dataDir.split("/").pop() || `level${idx}`);
  const infoById = new Map<string, LevelSummary>();
  const assetPathById = new Map<string, string>();
  const initialGroupById = new Map<string, string>();
  ids0.forEach((id, i) => {
    infoById.set(id, levels[i]);
    assetPathById.set(id, levels[i].assetPath);
    initialGroupById.set(id, (levels[i].group ?? "").trim());
  });

  // 分组初始顺序 = 各组在关卡序列中首次出现先后。
  const groupOrder: string[] = [];
  const seenGroups = new Set<string>();
  ids0.forEach((id) => {
    const g = initialGroupById.get(id) ?? "";
    if (g && !seenGroups.has(g)) {
      seenGroups.add(g);
      groupOrder.push(g);
    }
  });


  const shotFor = (lv: LevelSummary): string => {
    const shot = lv.screenshotPath ? api.imageFloorUrl(lv.screenshotPath) : "";
    return shot
      ? `<img class="m-reorder-shot" src="${esc(shot)}" alt="" loading="lazy">`
      : '<span class="m-reorder-shot empty"><span class="muted">无截图</span></span>';
  };

  const cardHtml = (id: string): string => {
    const lv = infoById.get(id)!;
    const title = lv.levelNameZH || lv.levelName || id;
    const enName = lv.levelNameZH && lv.levelName ? lv.levelName : "";
    return `
      <div class="m-reorder-card" draggable="true" data-id="${esc(id)}">
        <div class="m-reorder-card-head">
          <span class="m-reorder-handle" title="拖拽卡片排序 / 拖进分组" aria-hidden="true">⋮⋮</span>
          <span class="m-reorder-num">1</span>
          <div class="m-reorder-title">${esc(title)}${enName ? ` <span class="muted">(${esc(enName)})</span>` : ""}</div>
        </div>
        <div class="m-reorder-shot-wrap">${shotFor(lv)}</div>
        <div class="m-reorder-meta">
          <span class="m-reorder-scene">${esc(lv.sceneName)}</span>
          <span class="m-reorder-id">${esc(id)}</span>
        </div>
        <span class="m-reorder-btns">
          ${mBtnHtml("↑", "default", { "data-rup": "", title: "上移一位", "aria-label": "上移一位" })}
          ${mBtnHtml("↓", "default", { "data-rdown": "", title: "下移一位", "aria-label": "下移一位" })}
        </span>
      </div>`;
  };

  const groupActionsHtml = (): string => `
          <span class="m-group-board-actions">
            ${mBtnHtml("↑", "default", { "data-gup": "", title: "分组上移", "aria-label": "分组上移" })}
            ${mBtnHtml("↓", "default", { "data-gdown": "", title: "分组下移", "aria-label": "分组下移" })}
            ${mBtnHtml("✏️", "default", { "data-grename": "", title: "重命名分组" })}
            ${mBtnHtml("✕", "default", { "data-gdel": "", title: "删除分组（卡片移到未分组）" })}
          </span>`;

  const sectionHtml = (name: string, cardIds: string[], plain: boolean): string => {
    const isUngrouped = !name;
    const style = name ? ` style="--grp-color: ${groupAccentColor(name)}"` : "";
    const cards = cardIds.length
      ? cardIds.map(cardHtml).join("")
      : '<div class="m-group-empty">拖拽关卡到这里</div>';
    return `
      <section class="m-group-board${isUngrouped ? " ungrouped" : " has-group"}${plain ? " plain" : ""}" data-group="${esc(name)}"${style}>
        <header class="m-group-board-head">
          <span class="m-group-dot"></span>
          <span class="m-group-board-title" data-gtitle>${isUngrouped ? "未分组" : esc(name)}</span>
          <span class="m-group-board-count">${cardIds.length} 关</span>
          ${isUngrouped ? "" : groupActionsHtml()}
        </header>
        <div class="m-group-cards" data-dropzone>${cards}</div>
      </section>`;
  };

  const byGroup = new Map<string, string[]>();
  groupOrder.forEach((g) => byGroup.set(g, []));
  byGroup.set("", []);
  ids0.forEach((id) => {
    const g = initialGroupById.get(id) ?? "";
    const arr = byGroup.get(g);
    if (arr) arr.push(id);
    else byGroup.set(g, [id]);
  });

  const plain = groupOrder.length === 0;
  const sectionsHtml =
    groupOrder.map((g) => sectionHtml(g, byGroup.get(g) ?? [], false)).join("") +
    sectionHtml("", byGroup.get("") ?? [], plain);

  openModal(
    `调整顺序与分组 · ${esc(setName)}`,
    `
    <div class="m-reorder-head">
      <p class="modal-hint m-reorder-hint">拖拽卡片排序；把卡片拖进下方分组区块即归入该组（也可拖回「未分组」）。保存后顺序 = 分区从上到下、区间内从左到右。</p>
      <span class="m-reorder-count">共 <b>${levels.length}</b> 关</span>
    </div>
    <div class="m-reorder-tools">
      <input type="text" id="reorder-newgroup" class="m-reorder-newgroup" placeholder="新分组名（如 第一章）">
      ${mBtnHtml("＋ 新建分组", "primary", { id: "reorder-addgroup" })}
      <span class="muted m-reorder-groupnote">组标题可改名 ✏️、上下移动 ↑↓ 或删除 ✕（卡片会移回未分组）。</span>
    </div>
    <div class="modal-scroll m-reorder-scroll"><div class="m-reorder-board" id="reorder-board">${sectionsHtml}</div></div>
    `,
    `${cancelBtnHtml()} ${primaryBtnHtml("保存")}`,
    { panelClass: "wide reorder-levels has-groups", closeOnBackdrop: false }
  );

  const board = document.getElementById("reorder-board")!;
  const newGroupInput = document.getElementById("reorder-newgroup") as HTMLInputElement | null;
  let dragCard: HTMLElement | null = null;

  const ungroupedSection = (): HTMLElement => board.querySelector<HTMLElement>(".m-group-board.ungrouped")!;

  function clearDropMarks(): void {
    board.querySelectorAll(".m-group-board.drag-over").forEach((s) => s.classList.remove("drag-over"));
    board.querySelectorAll(".m-reorder-card.drop-before, .m-reorder-card.drop-after").forEach((c) => {
      c.classList.remove("drop-before", "drop-after");
    });
  }

  function syncSection(sec: HTMLElement): void {
    const zone = sec.querySelector<HTMLElement>("[data-dropzone]");
    if (!zone) return;
    const cards = zone.querySelectorAll<HTMLElement>(".m-reorder-card");
    const count = sec.querySelector(".m-group-board-count");
    if (count) count.textContent = `${cards.length} 关`;
    const empty = zone.querySelector(".m-group-empty");
    if (cards.length === 0 && !empty) {
      const d = document.createElement("div");
      d.className = "m-group-empty";
      d.textContent = "拖拽关卡到这里";
      zone.appendChild(d);
    } else if (cards.length > 0 && empty) {
      empty.remove();
    }
  }

  function renumber(): void {
    let n = 0;
    board.querySelectorAll<HTMLElement>(".m-group-board").forEach((sec) => {
      syncSection(sec);
      sec.querySelectorAll<HTMLElement>(".m-reorder-card").forEach((card) => {
        n += 1;
        const num = card.querySelector(".m-reorder-num");
        if (num) num.textContent = String(n);
      });
    });
  }

  function moveCardInSection(card: HTMLElement, delta: number): void {
    const zone = card.closest(".m-group-cards");
    if (!zone) return;
    const cards = Array.from(zone.querySelectorAll<HTMLElement>(".m-reorder-card"));
    const idx = cards.indexOf(card);
    const to = idx + delta;
    if (idx < 0 || to < 0 || to >= cards.length) return;
    if (delta < 0) zone.insertBefore(card, cards[to]);
    else zone.insertBefore(card, cards[to].nextSibling);
    renumber();
  }

  function wireCard(card: HTMLElement): void {
    card.addEventListener("dragstart", (e) => {
      dragCard = card;
      card.classList.add("dragging");
      if (e.dataTransfer) {
        e.dataTransfer.effectAllowed = "move";
        e.dataTransfer.setData("text/plain", card.dataset.id ?? "");
      }
    });
    card.addEventListener("dragend", () => {
      card.classList.remove("dragging");
      clearDropMarks();
      dragCard = null;
      renumber();
    });
    card.addEventListener("dragover", (e) => {
      e.preventDefault();
      e.stopPropagation();
      if (!dragCard || dragCard === card) return;
      clearDropMarks();
      card.closest(".m-group-board")?.classList.add("drag-over");
      const rect = card.getBoundingClientRect();
      const before = e.clientX < rect.left + rect.width / 2;
      card.classList.add(before ? "drop-before" : "drop-after");
      const zone = card.parentElement;
      if (!zone) return;
      if (before) zone.insertBefore(dragCard, card);
      else zone.insertBefore(dragCard, card.nextSibling);
      renumber();
    });
  }

  function namedSections(): HTMLElement[] {
    return Array.from(board.querySelectorAll<HTMLElement>(".m-group-board.has-group"));
  }

  function groupExists(name: string): boolean {
    return namedSections().some((s) => (s.dataset.group ?? "") === name);
  }

  function moveGroup(sec: HTMLElement, delta: number): void {
    const groups = namedSections();
    const idx = groups.indexOf(sec);
    const to = idx + delta;
    if (idx < 0 || to < 0 || to >= groups.length) return;
    if (delta < 0) board.insertBefore(sec, groups[to]);
    else board.insertBefore(sec, groups[to].nextSibling);
  }

  function startGroupRename(sec: HTMLElement): void {
    if (sec.classList.contains("ungrouped")) return;
    const titleEl = sec.querySelector<HTMLElement>("[data-gtitle]");
    if (!titleEl) return;
    const oldName = sec.dataset.group ?? "";
    const input = document.createElement("input");
    input.className = "m-group-rename";
    input.type = "text";
    input.value = oldName;
    titleEl.replaceWith(input);
    input.focus();
    input.select();
    let settled = false;
    const commit = (): void => {
      if (settled) return;
      settled = true;
      const next = input.value.trim();
      if (!next || next === oldName || groupExists(next)) {
        if (next && next !== oldName) setStatus(`分组「${next}」已存在`, false);
        input.replaceWith(titleEl);
        return;
      }
      sec.dataset.group = next;
      sec.style.setProperty("--grp-color", groupAccentColor(next));
      titleEl.textContent = next;
      input.replaceWith(titleEl);
    };
    input.addEventListener("keydown", (e) => {
      if (e.key === "Enter") {
        e.preventDefault();
        commit();
      } else if (e.key === "Escape") {
        settled = true;
        input.replaceWith(titleEl);
      }
    });
    input.addEventListener("blur", commit);
  }

  function deleteGroup(sec: HTMLElement): void {
    const zone = ungroupedSection().querySelector<HTMLElement>("[data-dropzone]");
    if (zone) sec.querySelectorAll<HTMLElement>(".m-reorder-card").forEach((c) => zone.appendChild(c));
    sec.remove();
    if (namedSections().length === 0) ungroupedSection().classList.add("plain");
    renumber();
  }

  function createGroup(rawName: string): void {
    const name = rawName.trim();
    if (!name) return;
    if (groupExists(name)) {
      setStatus(`分组「${name}」已存在`, false);
      return;
    }
    const sec = document.createElement("section");
    sec.className = "m-group-board has-group";
    sec.dataset.group = name;
    sec.style.setProperty("--grp-color", groupAccentColor(name));
    sec.innerHTML = `
        <header class="m-group-board-head">
          <span class="m-group-dot"></span>
          <span class="m-group-board-title" data-gtitle>${esc(name)}</span>
          <span class="m-group-board-count">0 关</span>
          ${groupActionsHtml()}
        </header>
        <div class="m-group-cards" data-dropzone><div class="m-group-empty">拖拽关卡到这里</div></div>`;
    board.insertBefore(sec, ungroupedSection());
    ungroupedSection().classList.remove("plain");
    wireSection(sec);
    if (newGroupInput) newGroupInput.value = "";
    newGroupInput?.focus();
  }

  function wireSection(sec: HTMLElement): void {
    sec.addEventListener("dragover", (e) => {
      if (!dragCard) return;
      const target = e.target as Element | null;
      if (!target || target.closest(".m-reorder-card")) return;
      // 仅在卡片网格区域内响应（含空占位），避免经过标题时误把卡片移到末尾。
      if (!target.closest("[data-dropzone]")) return;
      e.preventDefault();
      clearDropMarks();
      const zone = sec.querySelector<HTMLElement>("[data-dropzone]");
      if (!zone) return;
      zone.appendChild(dragCard);
      renumber();
      sec.classList.add("drag-over");
    });
    sec.addEventListener("dragleave", (e) => {
      const related = e.relatedTarget as Node | null;
      if (!related || !sec.contains(related)) sec.classList.remove("drag-over");
    });
    sec.querySelector<HTMLButtonElement>("[data-gup]")?.addEventListener("click", () => moveGroup(sec, -1));
    sec.querySelector<HTMLButtonElement>("[data-gdown]")?.addEventListener("click", () => moveGroup(sec, 1));
    sec.querySelector<HTMLButtonElement>("[data-grename]")?.addEventListener("click", () => startGroupRename(sec));
    sec.querySelector<HTMLButtonElement>("[data-gdel]")?.addEventListener("click", () => deleteGroup(sec));
    sec.querySelectorAll<HTMLButtonElement>("[data-rup]").forEach((b) =>
      b.addEventListener("click", () => {
        const card = b.closest(".m-reorder-card") as HTMLElement | null;
        if (card) moveCardInSection(card, -1);
      })
    );
    sec.querySelectorAll<HTMLButtonElement>("[data-rdown]").forEach((b) =>
      b.addEventListener("click", () => {
        const card = b.closest(".m-reorder-card") as HTMLElement | null;
        if (card) moveCardInSection(card, 1);
      })
    );
    sec.querySelectorAll<HTMLElement>(".m-reorder-card").forEach(wireCard);
    syncSection(sec);
  }

  // 初始基线 = 分区视图的阅读序；未改动时不写回顺序，避免仅查看就把顺序重排。
  const readBoard = (): Array<{ id: string; group: string }> => {
    const out: Array<{ id: string; group: string }> = [];
    board.querySelectorAll<HTMLElement>(".m-group-board").forEach((sec) => {
      const g = sec.dataset.group ?? "";
      sec.querySelectorAll<HTMLElement>(".m-reorder-card").forEach((c) => out.push({ id: c.dataset.id ?? "", group: g }));
    });
    return out;
  };
  const baseline = readBoard();

  board.querySelectorAll<HTMLElement>(".m-group-board").forEach(wireSection);
  renumber();

  document.getElementById("reorder-addgroup")?.addEventListener("click", () => createGroup(newGroupInput?.value ?? ""));
  newGroupInput?.addEventListener("keydown", (e) => {
    if (e.key === "Enter") {
      e.preventDefault();
      createGroup(newGroupInput.value);
    }
  });

  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  document.querySelector("[data-ok]")?.addEventListener("click", async () => {
    const collected = readBoard();
    const ids = collected.map((x) => x.id);
    const orderChanged = ids.join("\n") !== baseline.map((x) => x.id).join("\n");
    const groupChanges = collected.filter((x) => x.group !== (initialGroupById.get(x.id) ?? ""));

    if (!orderChanged && groupChanges.length === 0) {
      closeModal();
      setStatus("顺序与分组均未变化");
      return;
    }

    const okBtn = document.querySelector<HTMLButtonElement>("[data-ok]");
    if (okBtn) okBtn.disabled = true;
    try {
      showBusy("保存关卡顺序与分组…");
      if (orderChanged) await api.reorderLevels(setName, ids);
      if (groupChanges.length > 0) {
        await api.saveLevelGroups(
          setName,
          groupChanges.map((x) => ({
            levelId: x.id,
            assetPath: assetPathById.get(x.id) ?? "",
            group: x.group,
          }))
        );
      }
      closeModal();
      setStatus("已保存关卡顺序与分组");
      await renderLevelList(app, setName);
    } catch (e) {
      setStatus((e as Error).message, false);
      if (okBtn) okBtn.disabled = false;
    } finally {
      hideBusy();
    }
  });
}

function openCreateLevelModal(app: HTMLElement, setName: string): void {
  openModal(
    `新建关卡 · ${setName}`,
    `
    <label class="m-field">关卡标识（仅小写字母/数字/下划线，用于目录与场景名，不再自动加 s_ 前缀）<input type="text" id="lv-id" placeholder="level_1"></label>
    <label class="m-field">英文名 levelName<input type="text" id="lv-en" placeholder="Level 1"></label>
    <label class="m-field">中文名 levelNameZH<input type="text" id="lv-zh" placeholder="第一关"></label>
    <label class="m-field">关卡模式
      <select id="lv-mode"><option value="Campaign">普通</option><option value="Dynamic">原生 Dynamic</option><option value="Horde">敌群 Horde</option></select>
    </label>
    <label class="m-field">分组（可选，展示用，不改关卡顺序）<input type="text" id="lv-group" list="lv-group-list" placeholder="留空 = 未分组"><datalist id="lv-group-list"></datalist></label>
    <p class="modal-hint">创建前会自动保存 Unity 中已打开且有文件路径的场景和资源，再按所选模式复制模板并创建配置。Web 分 P 是布局编辑功能，与原生 Dynamic 阶段菜谱相互独立。</p>
    `,
    `${mCancelBtnHtml()}${mPrimaryBtnHtml("创建")}`,
    { closeOnBackdrop: false }
  );
  wireIdentInput("lv-id");
  // 已有分组作为输入建议（可选）。
  void api
    .fetchLevels(setName)
    .then((ls) => {
      const names = new Set<string>();
      ls.forEach((l) => {
        const g = (l.group ?? "").trim();
        if (g) names.add(g);
      });
      const dl = document.getElementById("lv-group-list");
      if (dl) dl.innerHTML = Array.from(names).map((n) => `<option value="${esc(n)}"></option>`).join("");
    })
    .catch(() => {
      /* 建议失败不阻断创建 */
    });
  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  document.querySelector("[data-ok]")?.addEventListener("click", async () => {
    try {
      const levelId = (document.getElementById("lv-id") as HTMLInputElement).value.trim();
      if (!levelId) return setStatus("请填写关卡标识", false);
      if (!IDENT_RE.test(levelId)) return setStatus("关卡标识仅允许小写字母/数字/下划线", false);
      const group = (document.getElementById("lv-group") as HTMLInputElement).value.trim();
      const gameMode = (document.getElementById("lv-mode") as HTMLSelectElement).value as "Campaign" | "Dynamic" | "Horde";
      showBusy("自动保存当前场景并创建关卡（生成配置、复制场景）…");
      await api.createLevel({
        setName,
        levelId,
        levelName: (document.getElementById("lv-en") as HTMLInputElement).value.trim(),
        levelNameZH: (document.getElementById("lv-zh") as HTMLInputElement).value.trim(),
        gameMode,
      });
      if (group) {
        try {
          const ls = await api.fetchLevels(setName);
          const created = ls.find((l) => (l.dataDir.split("/").pop() || "") === levelId);
          if (created) await api.saveLevelGroups(setName, [{ levelId, assetPath: created.assetPath, group }]);
        } catch {
          /* 分组失败不阻断创建 */
        }
      }
      closeModal();
      setStatus("已创建关卡");
      await renderLevelList(app, setName);
    } catch (e) {
      setStatus((e as Error).message, false);
    } finally {
      hideBusy();
    }
  });
}

async function confirmDeleteLevel(app: HTMLElement, setName: string, levelId: string): Promise<void> {
  showBusy("读取待删文件…");
  let paths: string[] = [];
  try {
    paths = await api.fetchDeletePreview(setName, levelId);
  } catch (e) {
    setStatus((e as Error).message, false);
  } finally {
    hideBusy();
  }

  const fileList = paths.length
    ? paths.map((p) => `<div class="del-file">${esc(p)}</div>`).join("")
    : `<div class="muted">（无文件，可能已不存在）</div>`;

  openModal(
    `删除关卡 · ${esc(levelId)}`,
    `<p>将永久删除以下 <b>${paths.length}</b> 个文件/资源（含场景、LevelInfo、分数配置及关卡目录内自定义菜谱/模型），且<b>不可恢复</b>：</p>
     <div class="del-file-list">${fileList}</div>
     <p class="modal-hint">关卡集本身不会被删除。如该关卡已分配 AssetBundle，删除后请重新构建 AssetBundle。</p>`,
    `${mCancelBtnHtml()}${dangerBtnHtml("确认删除", { "data-ok": "" })}`
  );
  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  document.querySelector("[data-ok]")?.addEventListener("click", async () => {
    showBusy("删除中…");
    try {
      await api.deleteLevel(setName, levelId);
      closeModal();
      setStatus("已删除关卡");
      await renderLevelList(app, setName);
    } catch (e) {
      setStatus((e as Error).message, false);
    } finally {
      hideBusy();
    }
  });
}

async function confirmDeleteLevels(
  app: HTMLElement,
  setName: string,
  levelIds: string[],
  levels: LevelSummary[]
): Promise<void> {
  if (levelIds.length === 0) return;
  showBusy("读取待删文件…");
  let preview: api.LevelDeletePreviewItem[] = [];
  try {
    preview = await api.fetchDeletePreviewBatch(setName, levelIds);
  } catch (e) {
    setStatus((e as Error).message, false);
  } finally {
    hideBusy();
  }

  const pathsById = new Map(preview.map((item) => [item.levelId, item.paths]));
  const titles = new Map<string, string>();
  levels.forEach((lv, idx) => {
    const id = lv.dataDir.split("/").pop() || `level${idx}`;
    titles.set(id, lv.levelNameZH || lv.levelName || id);
  });

  let total = 0;
  const groups = levelIds
    .map((id) => {
      const paths = pathsById.get(id) ?? [];
      total += paths.length;
      const fileList = paths.length
        ? paths.map((p) => `<div class="del-file">${esc(p)}</div>`).join("")
        : `<div class="muted">（无文件，可能已不存在）</div>`;
      return `<div class="del-file-group">
        <div class="del-file-group-title">${esc(titles.get(id) || id)} <span class="muted">${esc(id)} · ${paths.length} 个</span></div>
        ${fileList}
      </div>`;
    })
    .join("");
  const allHint =
    levelIds.length === levels.length
      ? '<p class="modal-hint">已选中<b>全部关卡</b>：删除后关卡集将保留为空集。</p>'
      : "";

  openModal(
    `批量删除关卡 · ${esc(setName)}`,
    `<p>将永久删除以下 <b>${levelIds.length}</b> 个关卡、共 <b>${total}</b> 个文件/资源（含场景、LevelInfo、分数配置及关卡目录内自定义菜谱/模型），且<b>不可恢复</b>：</p>
     <div class="del-file-list">${groups}</div>
     ${allHint}
     <p class="modal-hint">关卡集本身不会被删除。如相关关卡已分配 AssetBundle，删除后请重新构建 AssetBundle。</p>`,
    `${mCancelBtnHtml()}${dangerBtnHtml("确认删除", { "data-ok": "" })}`
  );
  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  document.querySelector("[data-ok]")?.addEventListener("click", async () => {
    const okBtn = document.querySelector<HTMLButtonElement>("[data-ok]");
    if (okBtn) okBtn.disabled = true;
    showBusy(`删除 ${levelIds.length} 个关卡…`);
    try {
      await api.deleteLevels(setName, levelIds);
      closeModal();
      setStatus(`已删除 ${levelIds.length} 个关卡`);
      await renderLevelList(app, setName);
    } catch (e) {
      setStatus((e as Error).message, false);
      if (okBtn) okBtn.disabled = false;
    } finally {
      hideBusy();
    }
  });
}

/** 与后端 FolderIdForRename 同口径：s_+目录 或 场景名=目录 时，新目录去掉一层开头的 s_。 */
function folderIdForRename(oldFolderId: string, oldSceneName: string, newSceneName: string): string {
  const scene = oldSceneName || "";
  const historical = scene.toLowerCase() === ("s_" + oldFolderId).toLowerCase();
  const unified = scene.toLowerCase() === oldFolderId.toLowerCase();
  if (!historical && !unified) return oldFolderId;
  if (newSceneName.startsWith("s_") && newSceneName.length > 2) return newSceneName.slice(2);
  return newSceneName;
}

function renamePreviewHtml(
  setName: string,
  levelId: string,
  oldSceneName: string,
  newSceneName: string
): string {
  const currentScene = oldSceneName || levelId;
  const nextFolder = newSceneName ? folderIdForRename(levelId, oldSceneName, newSceneName) : levelId;
  const folderSame = nextFolder.toLowerCase() === levelId.toLowerCase();
  const sceneSame = newSceneName === currentScene;
  const unrelated = !!oldSceneName
    && oldSceneName.toLowerCase() !== ("s_" + levelId).toLowerCase()
    && oldSceneName.toLowerCase() !== levelId.toLowerCase();
  const bundleFrom = `${setName}/${currentScene}`;
  const bundleTo = `${setName}/${newSceneName || "?"}`;
  const lines = [
    `场景文件与 sceneName：<b>${esc(currentScene)}</b> → <b>${esc(newSceneName || "（未填）")}</b>`,
    `AssetBundle：<b>${esc(bundleFrom)}</b> → <b>${esc(bundleTo)}</b>`,
    folderSame
      ? `数据目录保持 <b>${esc(levelId)}</b>${unrelated ? "（与场景名不是同一套标识，这次只改场景和打包名）" : ""}`
      : `数据目录：<b>${esc(levelId)}</b> → <b>${esc(nextFolder)}</b>`,
  ];
  const anim = sceneSame
    ? ""
    : `动画资产前缀 <b>${esc(currentScene)}_</b> 会改成 <b>${esc(newSceneName)}_</b>。`;
  const note = sceneSame
    ? "场景名未改。确认后会把打包名核对成上面的目标名（已经一致则不动文件）。"
    : "去掉或保留开头的 <b>s_</b> 都会写进场景文件和打包名，不会再自动删掉。";
  return `${lines.join("<br>")}<br>${anim}${anim ? "<br>" : ""}${note} 已导出的玩家分发包需重新导出。`;
}

/** 重命名场景名（可含 s_）：同步场景文件、sceneName、AssetBundle、动画前缀；
 *  目录在「场景名 = s_+目录」或「场景名 = 目录」时跟着去掉一层 s_。 */
function openRenameLevelModal(
  setName: string,
  levelId: string,
  oldSceneName: string,
  onDone: () => Promise<void>
): void {
  const currentScene = oldSceneName || levelId;
  openModal(
    `重命名关卡 · ${esc(currentScene)}`,
    `
    <p class="modal-hint">当前场景名 <b>${esc(currentScene)}</b>，数据目录 <b>${esc(levelId)}</b>，打包名 <b>${esc(setName + "/" + currentScene)}</b>。</p>
    <label class="m-field">新场景名（仅小写字母/数字/下划线，可保留 s_）<input type="text" id="lv-new-id" placeholder="s_level_2" value="${esc(currentScene)}"></label>
    <p class="modal-hint" id="lv-rename-hint"></p>
    `,
    `${mCancelBtnHtml()}${mPrimaryBtnHtml("确认重命名")}`,
    { closeOnBackdrop: false }
  );
  wireIdentInput("lv-new-id");
  const input = document.getElementById("lv-new-id") as HTMLInputElement;
  const hint = document.getElementById("lv-rename-hint");
  const refreshHint = () => {
    if (hint) hint.innerHTML = renamePreviewHtml(setName, levelId, oldSceneName, input.value.trim());
  };
  input.addEventListener("input", refreshHint);
  refreshHint();
  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  document.querySelector("[data-ok]")?.addEventListener("click", async () => {
    const newScene = input.value.trim();
    if (!newScene) return setStatus("请填写新场景名", false);
    if (!IDENT_RE.test(newScene)) return setStatus("场景名仅允许小写字母/数字/下划线", false);
    const okBtn = document.querySelector<HTMLButtonElement>("[data-ok]");
    if (okBtn) okBtn.disabled = true;
    try {
      showBusy("重命名关卡（场景 / 打包名 / 动画前缀同步）…");
      await api.renameLevel(setName, levelId, newScene);
      closeModal();
      const bundle = `${setName}/${newScene}`;
      setStatus(
        newScene === currentScene
          ? `已核对场景名与打包名 ${bundle}`
          : `已改为场景 ${newScene}，打包名 ${bundle}（如需分发请重新导出关卡集）`
      );
      await onDone();
    } catch (e) {
      setStatus((e as Error).message, false);
      if (okBtn) okBtn.disabled = false;
    } finally {
      hideBusy();
    }
  });
}

// ==================== Level detail ====================

async function renderLevelDetail(app: HTMLElement, setName: string, assetPath: string): Promise<void> {
  const detailLevelId = levelIdFromAssetPath(assetPath);
  if (detailLevelId) syncManagePath(manageLevelDetailPath(setName, detailLevelId));
  const content = shell(app, `关卡编辑 · ${setName}`, "返回关卡列表", () => void renderLevelList(app, setName));
  setBusy("加载关卡数据…");
  let detail: LevelDetail;
  try {
    detail = await api.fetchLevelDetail(assetPath);
  } catch (e) {
    showError(e);
    return;
  }
  if (!detail) {
    content.innerHTML = '<p class="muted">未找到该关卡。</p>';
    return;
  }
  setStatus(`已加载：${detail.levelName}`);

  content.innerHTML = `
    <div class="m-actions-row">
      ${mBtnHtml("打开关卡编辑器", "default", { id: "btn-layout" })}
      ${mBtnHtml("✏️ 重命名", "default", { id: "btn-rename" })}
      ${mBtnHtml("📊 关卡配置", "default", { id: "btn-level-config" })}
      ${mBtnHtml("关卡模式", "default", { id: "btn-level-mode" })}
      ${detail.gameMode === "Horde" ? mBtnHtml("Horde 编辑器", "default", { id: "btn-horde-editor" }) : ""}
      ${mBtnHtml("📦 依赖管理", "default", { id: "btn-deps" })}
      ${mBtnHtml("📋 汇总", "default", { id: "btn-summary" })}
      ${mBtnHtml("🧰 工具与历史", "default", { id: "btn-tools-history", title: "修复损坏 / 依赖检查 / 测试布局 / 同步布局 + 写回历史对比" })}
    </div>

    <div class="m-block">
      <h3>基础信息 (LevelInfoSO)</h3>
      <div class="m-form">
        <label class="m-field">英文名 levelName<input type="text" id="f-levelName" value="${esc(detail.levelName)}"></label>
        <label class="m-field">中文名 levelNameZH<input type="text" id="f-levelNameZH" value="${esc(detail.levelNameZH)}"></label>
        <label class="m-field">场景名 sceneName（与 AssetBundle 名一致，用「✏️ 重命名」修改，可含 s_）<input type="text" value="${esc(detail.sceneName)}" readonly></label>
        <label class="m-field">调试菜谱数 debugRecipeCount<input type="number" id="f-debugRecipeCount" value="${detail.debugRecipeCount}"></label>
        <label class="m-field">最少同时订单 minOrderCount<input type="number" id="f-minOrderCount" min="1" max="10" step="1" value="${detail.minOrderCount}"></label>
        <label class="m-field">最多同时订单 maxOrderCount<input type="number" id="f-maxOrderCount" min="1" max="10" step="1" value="${detail.maxOrderCount}"></label>
        <label class="m-field">动态父挂载 disableDynamicParenting
          <label class="modal-check"><input type="checkbox" id="f-disableDynamicParenting" ${detail.disableDynamicParenting ? "checked" : ""}> 勾选=禁用（含移动/升降平台、可移动火锅的关卡应取消；写回时检测到可移动火锅会自动取消）</label>
        </label>
        <p class="modal-hint">Bundle 依赖（<code>dependencies</code>）请在本页 <b>📦 依赖管理</b> 按钮中编辑。当前共 ${(detail.dependencies || []).length} 项。</p>
      </div>
      <div class="m-actions-row">
        ${mBtnHtml("保存基础信息", "primary", { id: "save-info" })}
      </div>
    </div>

    <div class="m-block">
      <h3>汇总导出背景图</h3>
      <p class="modal-hint">
        「📋 汇总」页与其一键导出 PNG 的整页背景（cover 铺满裁切，可叠暗色遮罩保证文字可读）。
        图片存放在关卡 data 目录的 <code>summary_bg~/</code> —— Unity 忽略 <code>~</code> 结尾目录，
        因此<b>不会被打进 info bundle / 玩家分发包</b>，但会随仓库版本管理。
      </p>
      <div class="sumbg-row">
        <div class="sumbg-preview" id="sumbg-preview"></div>
        <div class="sumbg-ctrl">
          <label class="m-field">选择图片
            <input type="file" id="sumbg-file" accept="image/png,image/jpeg,image/webp">
          </label>
          <label class="m-field">暗色遮罩 <span id="sumbg-dim-val">${Math.round((detail.summaryBgDim ?? 0.35) * 100)}%</span>
            <input type="range" id="sumbg-dim" min="0" max="90" step="5" value="${Math.round((detail.summaryBgDim ?? 0.35) * 100)}">
          </label>
          <div class="m-actions-row">
            ${mBtnHtml("保存背景图", "primary", { id: "sumbg-save" })}
            ${mBtnHtml(
              "清除",
              "default",
              detail.summaryBgPath ? { id: "sumbg-clear" } : { id: "sumbg-clear", disabled: "" }
            )}
            <span class="status" id="sumbg-status"></span>
          </div>
        </div>
      </div>
    </div>
  `;

  wireDetailActions(app, setName, assetPath, detail);
}

function wireDetailActions(app: HTMLElement, setName: string, assetPath: string, detail: LevelDetail): void {
  document.getElementById("save-info")?.addEventListener("click", async () => {
    try {
      showBusy("保存基础信息…");
      await api.updateLevelInfo({
        assetPath,
        levelName: (document.getElementById("f-levelName") as HTMLInputElement).value.trim(),
        levelNameZH: (document.getElementById("f-levelNameZH") as HTMLInputElement).value.trim(),
        debugRecipeCount: Number((document.getElementById("f-debugRecipeCount") as HTMLInputElement).value || 0),
        disableDynamicParenting: (document.getElementById("f-disableDynamicParenting") as HTMLInputElement).checked,
        minOrderCount: Number((document.getElementById("f-minOrderCount") as HTMLInputElement).value || 2),
        maxOrderCount: Number((document.getElementById("f-maxOrderCount") as HTMLInputElement).value || 5),
        gridHalfSizeX: detail.gridHalfSizeX ?? 0,
        gridHalfSizeY: detail.gridHalfSizeY ?? 1,
        gridHalfSizeZ: detail.gridHalfSizeZ ?? 0,
        dependencies: detail.dependencies || [],
      });
      setStatus("基础信息已保存（已 reload）");
      await renderLevelDetail(app, setName, assetPath);
    } catch (e) {
      setStatus((e as Error).message, false);
    } finally {
      hideBusy();
    }
  });

  document.getElementById("btn-layout")?.addEventListener("click", () => goLayout(detail.sceneAssetPath));
  document.getElementById("btn-rename")?.addEventListener("click", () =>
    openRenameLevelModal(setName, levelIdFromAssetPath(assetPath), detail.sceneName, () =>
      renderLevelList(app, setName)
    )
  );
  document.getElementById("btn-deps")?.addEventListener("click", () => goDependenciesPage(setName, assetPath));
  document.getElementById("btn-summary")?.addEventListener("click", () => void renderLevelSummary(app, setName, assetPath));
  document.getElementById("btn-tools-history")?.addEventListener("click", () => openToolsHistoryModal(detail));
  document.getElementById("btn-level-mode")?.addEventListener("click", () =>
    void openConfigTabsModal(detail, setName, () => {
      void renderLevelDetail(app, setName, assetPath);
    }, undefined, "mode")
  );
  document.getElementById("btn-horde-editor")?.addEventListener("click", async () => {
    const inputs = ["minOrderCount", "maxOrderCount"].map(key => {
      const input = document.getElementById(`f-${key}`) as HTMLInputElement;
      return { key: key as "minOrderCount" | "maxOrderCount", input, value: input.value };
    });
    try {
      const { openHordeEditorDialog } = await import("./hordeEditor");
      await openHordeEditorDialog(detail, setName, () => {
        for (const { key, input, value } of inputs) {
          if (input.value === value) input.value = String(detail[key]);
        }
      });
    } catch (error) {
      setStatus((error as Error).message, false);
    }
  });
  document.getElementById("btn-level-config")?.addEventListener("click", () =>
    void (async () => {
      let sceneConfig: SceneConfigOptions | undefined;
      try {
        const doc = await api.fetchLayout(detail.sceneAssetPath);
        sceneConfig = {
          ceilingHeight: Math.max(0, Math.min(10, doc.ceilingHeight ?? 2)),
          hasCeilingHeight: doc.hasCeilingHeight ?? true,
          chefHeadLightsEnabled: doc.chefHeadLightsEnabled === true,
          chefHeadLightRange: Math.max(0.01, Math.min(100, doc.chefHeadLightRange ?? 10)),
          ceilingReadOnly: true,
        };
      } catch {
        /* 无布局快照时仍打开分数/音频/截图 */
      }
      await openConfigTabsModal(detail, setName, () => {
        void renderLevelDetail(app, setName, assetPath);
      }, sceneConfig);
    })()
  );

  wireSummaryBgPane(assetPath, detail);
}

/** 关卡编辑页「汇总导出背景图」区块：选图 → 本地预览 → 保存到关卡 data 目录的
 *  summary_bg~/；遮罩浓度实时预览。汇总页与导出 PNG 读同一份数据。 */
function wireSummaryBgPane(assetPath: string, detail: LevelDetail): void {
  const preview = document.getElementById("sumbg-preview");
  const fileInput = document.getElementById("sumbg-file") as HTMLInputElement | null;
  const dimInput = document.getElementById("sumbg-dim") as HTMLInputElement | null;
  const dimVal = document.getElementById("sumbg-dim-val");
  const saveBtn = document.getElementById("sumbg-save") as HTMLButtonElement | null;
  const clearBtn = document.getElementById("sumbg-clear") as HTMLButtonElement | null;
  const st = document.getElementById("sumbg-status");
  if (!preview || !fileInput || !dimInput) return;

  let pendingDataUrl = "";
  let pendingName = "";

  const say = (msg: string, ok = true): void => {
    if (!st) return;
    st.textContent = msg;
    st.classList.toggle("err", !ok);
  };

  const paint = (): void => {
    const dim = Number(dimInput.value) / 100;
    const url = pendingDataUrl || (detail.summaryBgPath ? api.imageFloorUrl(detail.summaryBgPath) : "");
    if (dimVal) dimVal.textContent = `${dimInput.value}%`;
    if (url) {
      preview.style.backgroundImage =
        `linear-gradient(rgba(0,0,0,${dim}),rgba(0,0,0,${dim})),url('${url}')`;
      preview.innerHTML = "";
    } else {
      preview.style.backgroundImage = "";
      preview.innerHTML = '<span class="sumbg-empty">（未设置背景图）</span>';
    }
    if (clearBtn) clearBtn.disabled = !detail.summaryBgPath;
  };
  paint();

  dimInput.addEventListener("input", paint);

  fileInput.addEventListener("change", () => {
    const file = fileInput.files && fileInput.files[0];
    if (!file) return;
    const fr = new FileReader();
    fr.onload = () => {
      pendingDataUrl = String(fr.result ?? "");
      pendingName = file.name;
      paint();
      say("已选择图片，点「保存背景图」写入关卡");
    };
    fr.onerror = () => say("读取图片失败", false);
    fr.readAsDataURL(file);
  });

  saveBtn?.addEventListener("click", async () => {
    if (saveBtn) saveBtn.disabled = true;
    try {
      say("保存中…");
      const dim = Number(dimInput.value) / 100;
      if (!pendingDataUrl && !detail.summaryBgPath) {
        say("请先选择一张背景图", false);
        return;
      }
      const res = await api.saveSummaryBg(assetPath, dim, pendingName, pendingDataUrl);
      detail.summaryBgPath = res.path;
      detail.summaryBgDim = res.dim;
      pendingDataUrl = "";
      pendingName = "";
      fileInput.value = "";
      paint();
      say("已保存");
    } catch (e) {
      say((e as Error).message, false);
    } finally {
      if (saveBtn) saveBtn.disabled = false;
    }
  });

  clearBtn?.addEventListener("click", async () => {
    if (clearBtn) clearBtn.disabled = true;
    try {
      say("清除中…");
      await api.clearSummaryBg(assetPath);
      detail.summaryBgPath = "";
      pendingDataUrl = "";
      pendingName = "";
      fileInput.value = "";
      paint();
      say("已清除背景图");
    } catch (e) {
      say((e as Error).message, false);
      if (clearBtn) clearBtn.disabled = false;
    }
  });
}

// ==================== Level recipe summary (汇总页) ====================

// ==================== Level tools & write-back history (🧰 工具与历史) ====================

const AUTO_ACTION_KEY = "layoutAutoAction";

/** 从关卡管理跳转布局编辑器时携带的自动动作（编辑器加载场景完成后触发一次）。 */
export function setLayoutAutoAction(action: string): void {
  sessionStorage.setItem(AUTO_ACTION_KEY, action);
}

export function consumeLayoutAutoAction(): string | null {
  const v = sessionStorage.getItem(AUTO_ACTION_KEY);
  if (v) sessionStorage.removeItem(AUTO_ACTION_KEY);
  return v;
}

/** 与后端 LayoutEditorWriteBackHistory.LevelDirFor 同口径：场景文件名去掉 s_ 前缀。 */
function writeBackLevelId(sceneAssetPath: string): string {
  const fileName = (sceneAssetPath.split("/").pop() ?? "").replace(/\.unity$/, "");
  return fileName.startsWith("s_") && fileName.length > 2 ? fileName.slice(2) : fileName || "_unknown";
}

function writeBackSet(sceneAssetPath: string): string {
  const parts = sceneAssetPath.replace(/\\/g, "/").split("/");
  return parts.length > 2 && parts[1] === "LevelSets" ? parts[2] : "_misc";
}

function fmtBytes(n: number): string {
  return n > 0 ? `${(n / 1024).toFixed(0)}KB` : "—";
}

function endpointBadge(ep: string): string {
  const zh: Record<string, string> = {
    layout: "布局",
    death: "死亡主题",
    killplane: "坠落区",
    repair: "修复损坏",
    "level-info": "基础信息",
    "level-config": "关卡配置",
    "level-audio": "音频",
    "level-recipes": "菜谱",
    "optional-items": "可选清单",
    matchlists: "匹配表",
    screenshot: "截图",
  };
  return `<span class="wb-badge">${zh[ep] ?? ep}</span>`;
}

/** 工具与历史弹窗的可选上下文：编辑器内打开时直接执行（关弹窗后原地触发）；
 *  关卡管理页打开时缺省 —— 测试布局/同步布局退化为跳转编辑器 + 自动动作，
 *  恢复快照仅在编辑器内提供（关卡管理页显示提示）。 */
export interface ToolsHistoryOptions {
  /** 布局编辑态：提供关卡集名以显示「工作量推测」Tab（需当前画布已加载场景）。 */
  workloadSetName?: string;
  onTestLayout?: () => void;
  onSyncLayout?: () => void;
  /** 编辑器内修复成功后的后续（重载场景等）；n = 移除数量。 */
  onRepaired?: (n: number) => void;
  /** 把一条历史快照恢复到编辑器画布（仅前端状态，用户手动写回生效）。 */
  onRestore?: (record: string, side: "before" | "after", label?: string) => void;
}

export function openToolsHistoryModal(detail: LevelDetail, opts?: ToolsHistoryOptions): void {
  const wbSet = writeBackSet(detail.sceneAssetPath);
  const levelId = writeBackLevelId(detail.sceneAssetPath);
  const title = detail.levelNameZH || detail.levelName || levelId;
  const workloadTab = opts?.workloadSetName
    ? `<button type="button" class="wb-tab" data-wb-tab="workload">📈 工作量推测</button>`
    : "";
  openModal(
    `🧰 工具与历史 · ${esc(title)}`,
    `
    <div class="wb-tabs">
      <button type="button" class="wb-tab active" data-wb-tab="tools">🧰 工具</button>
      ${workloadTab}
      <button type="button" class="wb-tab" data-wb-tab="history">🕘 写回历史</button>
    </div>
    <div id="wb-tools" class="wb-pane">
      <div class="wb-tool-row">
        ${mBtnHtml("🔧 修复损坏", "default", { id: "wb-repair" })}
        <div class="muted">移除该关卡场景中源预制件缺失的损坏实例（pseudoPrefabSO 空引用报错）。</div>
      </div>
      <div class="wb-tool-row">
        ${mBtnHtml("🩺 依赖检查", "default", { id: "wb-deps" })}
        <div class="muted">检查后端服务 / Web 构建 / 菜谱库 / bundle / 音频等环境依赖是否就绪。</div>
      </div>
      <div class="wb-tool-row">
        ${mBtnHtml("🧪 测试布局", "default", { id: "wb-test" })}
        <div class="muted">打开布局编辑器并一键生成 30×16 测试沙盘（全部食材箱 + 核心层道具，写回后生效）。</div>
      </div>
      <div class="wb-tool-row">
        ${mBtnHtml("📥 同步布局", "default", { id: "wb-sync" })}
        <div class="muted">打开布局编辑器，从其他关卡复制道具、地板与背景主题（写回后生效）。</div>
      </div>
      <p class="modal-hint" id="wb-tool-status"></p>
    </div>
    ${
      opts?.workloadSetName
        ? `<div id="wb-workload" class="wb-pane wb-workload-pane" style="display:none">
      <div id="wb-workload-mount" class="wb-workload-mount"><p class="muted">加载工作量推测…</p></div>
    </div>`
        : ""
    }
    <div id="wb-history" class="wb-pane" style="display:none">
      <div class="wb-hist-toolbar">
        ${mBtnHtml("↻ 刷新", "small", { id: "wb-refresh" })}
        <span class="muted">每次写回自动缓存最近 15 条记录（场景/Info 前后快照 + 变动差异）</span>
      </div>
      <div id="wb-hist-body" class="modal-scroll"><p class="muted">加载中…</p></div>
    </div>`,
    `${cancelBtnHtml("关闭")}`
  );
  // 大弹窗：宽幅 + 高占满（modal-body 自身滚动）。
  const panel = document.querySelector("#modal-root .modal-panel");
  panel?.classList.add("wide", "wb-xl");

  let workloadHandle: { dispose: () => void; isDirty: () => boolean } | null = null;
  let workloadLoading = false;

  const showWbTab = (tab: string): void => {
    const tools = document.getElementById("wb-tools");
    const hist = document.getElementById("wb-history");
    const wl = document.getElementById("wb-workload");
    if (tools) tools.style.display = tab === "tools" ? "" : "none";
    if (hist) hist.style.display = tab === "history" ? "" : "none";
    if (wl) wl.style.display = tab === "workload" ? "" : "none";
    panel?.classList.toggle("workload-modal", tab === "workload");
  };

  const ensureWorkload = async (): Promise<void> => {
    if (!opts?.workloadSetName || workloadHandle || workloadLoading) return;
    const mount = document.getElementById("wb-workload-mount");
    if (!mount || mount.dataset.loaded === "1") return;
    workloadLoading = true;
    try {
      workloadHandle = await mountWorkloadEditor(mount, detail, opts.workloadSetName, true);
      mount.dataset.loaded = "1";
    } catch (e) {
      mount.innerHTML = `<p class="modal-hint err">${esc((e as Error).message)}</p>`;
    } finally {
      workloadLoading = false;
    }
  };

  // data-cancel 无全局委托，须在此绑定关闭（与项目其他弹窗一致）。
  document.querySelector("#modal-root [data-cancel]")?.addEventListener("click", () => {
    if (workloadHandle?.isDirty() && !window.confirm("工作量区域尚未保存，确定关闭吗？")) return;
    workloadHandle?.dispose();
    closeModal();
  });

  document.querySelectorAll<HTMLButtonElement>("[data-wb-tab]").forEach((btn) => {
    btn.addEventListener("click", () => {
      document.querySelectorAll<HTMLButtonElement>("[data-wb-tab]").forEach((b) => b.classList.toggle("active", b === btn));
      const tab = btn.dataset.wbTab ?? "tools";
      showWbTab(tab);
      if (tab === "history") void loadHistoryList(wbSet, levelId, opts);
      if (tab === "workload") void ensureWorkload();
    });
  });

  document.getElementById("wb-repair")?.addEventListener("click", async () => {
    const status = document.getElementById("wb-tool-status");
    try {
      status!.textContent = "修复中…";
      const n = await api.repairBrokenPrefabs(detail.sceneAssetPath);
      if (n > 0 && opts?.onRepaired) {
        opts.onRepaired(n);
        closeModal();
        return;
      }
      status!.textContent =
        n > 0 ? `已移除 ${n} 个损坏的预制件实例（重新加载场景后生效）。` : "未发现损坏的预制件实例。";
    } catch (e) {
      status!.textContent = (e as Error).message;
    }
  });

  document.getElementById("wb-deps")?.addEventListener("click", () => openDepsCheckModal());

  document.getElementById("wb-test")?.addEventListener("click", () => {
    // 不先关本弹窗：确认框成为子弹窗，取消后「工具与历史」自动唤回（弹窗栈）。
    if (opts?.onTestLayout) {
      opts.onTestLayout();
      return;
    }
    setLayoutAutoAction("test-layout");
    goLayout(detail.sceneAssetPath);
  });

  document.getElementById("wb-sync")?.addEventListener("click", () => {
    // 同上：确认框成为子弹窗，取消后自动唤回本弹窗。
    if (opts?.onSyncLayout) {
      opts.onSyncLayout();
      return;
    }
    setLayoutAutoAction("sync-layout");
    goLayout(detail.sceneAssetPath);
  });

  document.getElementById("wb-refresh")?.addEventListener("click", () => void loadHistoryList(wbSet, levelId, opts));
}

async function loadHistoryList(wbSet: string, levelId: string, opts?: ToolsHistoryOptions): Promise<void> {
  const body = document.getElementById("wb-hist-body");
  if (!body) return;
  body.innerHTML = '<p class="muted">加载中…</p>';
  let items: WriteBackHistoryItem[];
  try {
    items = await api.fetchWriteBackHistory(wbSet, levelId);
  } catch (e) {
    body.innerHTML = `<p class="modal-hint err">${esc((e as Error).message)}</p>`;
    return;
  }
  if (items.length === 0) {
    body.innerHTML = '<p class="muted">暂无写回历史 —— 在布局编辑器中对本关写回一次即可生成。</p>';
    return;
  }
  body.innerHTML = items
    .map((it) => {
      const time = (it.beginTime || it.record).slice(0, 19);
      return `
    <div class="wb-rec" data-record="${esc(it.record)}" title="${esc(it.record)}">
      <div class="wb-rec-head">
        <b>${esc(time)}</b>
        ${(it.endpoints ?? []).map(endpointBadge).join("")}
        ${it.semanticAvailable ? "" : '<span class="wb-badge wb-badge-warn">仅快照</span>'}
      </div>
      <div class="wb-rec-stats">
        物品 <span class="wb-add">+${it.itemsAdded}</span> <span class="wb-del">-${it.itemsRemoved}</span>
        <span class="wb-mov">↔${it.itemsMoved}</span> <span class="wb-chg">✎${it.itemsChanged}</span>
        · 地板 +${it.floorsAdded}/-${it.floorsRemoved}
        · 快照 ${fmtBytes(it.sceneBytesBefore)} → ${fmtBytes(it.sceneBytesAfter)}
      </div>
    </div>`;
    })
    .join("");
  body.querySelectorAll<HTMLElement>(".wb-rec").forEach((row) => {
    row.addEventListener("click", () => void showHistoryDetail(wbSet, levelId, row.dataset.record ?? "", opts));
  });
}

/** 变更分类 → 徽章（图标/中文标签/颜色类）。 */
const WB_KINDS: Record<string, { icon: string; label: string; cls: string }> = {
  moved: { icon: "↔", label: "移动", cls: "wb-mov" },
  rotated: { icon: "⟳", label: "旋转", cls: "wb-rot" },
  scaled: { icon: "⤢", label: "缩放", cls: "wb-scale" },
  config: { icon: "✎", label: "参数", cls: "wb-chg" },
  prefab: { icon: "🎨", label: "外观", cls: "wb-pfb" },
  hierarchy: { icon: "⇄", label: "层级", cls: "wb-hier" },
  reid: { icon: "🆔", label: "重编号", cls: "wb-reid" },
};

function kindBadges(kinds: string[] | null | undefined): string {
  return (kinds ?? [])
    .map((k) => {
      const m = WB_KINDS[k];
      return m ? `<span class="wb-kind ${m.cls}">${m.icon} ${m.label}</span>` : "";
    })
    .join("");
}

function wbLegend(): string {
  return `
    <div class="wb-legend">
      <span class="wb-kind wb-add">＋ 新增</span>
      <span class="wb-kind wb-del">－ 删除</span>
      ${kindBadges(["moved"])}
      ${kindBadges(["rotated"])}
      ${kindBadges(["scaled"])}
      ${kindBadges(["config"])}
      ${kindBadges(["prefab"])}
      ${kindBadges(["hierarchy"])}
      <span class="muted">（明细仅列前 3 条字段变化）</span>
    </div>`;
}

function diffEntryRows(entries: { id: string; name: string }[] | null | undefined, sign: string, cls: string): string {
  if (!entries || entries.length === 0) return "";
  return entries
    .map(
      (e) => `<div class="wb-diff-row"><span class="wb-sign ${cls}">${sign}</span><span class="wb-name">${esc(
        e.name || e.id
      )}</span></div>`
    )
    .join("");
}

/** 变更行（✎ 参数 / 🎨 外观 / ⇄ 层级）：kinds 多色徽章 + 前 3 条字段明细。 */
function changedEntryRows(entries: WriteBackDiffEntry[] | null | undefined, sign: string, cls: string): string {
  if (!entries || entries.length === 0) return "";
  return entries
    .map((e) => {
      const detail = e.detail ? `<span class="wb-val muted">${esc(e.detail)}</span>` : "";
      return `<div class="wb-diff-row"><span class="wb-sign ${cls}">${sign}</span><span class="wb-name">${esc(
        e.name || e.id
      )}</span>${kindBadges(e.kinds)}${detail}</div>`;
    })
    .join("");
}

function stringDiffRows(label: string, added: string[] | null | undefined, removed: string[] | null | undefined): string {
  const a = added ?? [];
  const r = removed ?? [];
  if (a.length === 0 && r.length === 0) return "";
  const parts: string[] = [];
  if (a.length) parts.push(`<span class="wb-add">+${a.map(esc).join("、")}</span>`);
  if (r.length) parts.push(`<span class="wb-del">-${r.map(esc).join("、")}</span>`);
  return `<div class="wb-diff-row"><span class="wb-name">${label}</span><span class="wb-val">${parts.join(
    " "
  )}</span></div>`;
}

function renderHistoryDetail(detail: WriteBackHistoryDetail): string {
  const d = detail.diff;
  const m = detail.meta;
  if (!d) {
    return '<p class="modal-hint err">该记录缺少 diff 数据（可能来自早期版本记录）。</p>';
  }
  const reid = d.itemsReid ?? [];
  const itemSection = d.semanticAvailable
    ? `
      ${wbLegend()}
      <h4>物品（${d.itemsUnchanged} 个未变${reid.length ? `、${reid.length} 个重编号` : ""}）</h4>
      ${diffEntryRows(d.itemsAdded, "＋", "wb-add") || '<p class="muted">无新增</p>'}
      ${diffEntryRows(d.itemsRemoved, "－", "wb-del") || ""}
      ${(d.itemsMoved ?? [])
        .map((mv) => {
          const kind = WB_KINDS[mv.kind ?? "moved"] ?? WB_KINDS.moved;
          return `<div class="wb-diff-row"><span class="wb-sign ${kind.cls}">${kind.icon}</span><span class="wb-name">${esc(
            mv.name || mv.id
          )}</span><span class="wb-kind ${kind.cls}">${kind.icon} ${kind.label}</span><span class="wb-val muted">${esc(
            mv.fromPosition
          )} → ${esc(mv.toPosition)}</span></div>`;
        })
        .join("")}
      ${changedEntryRows(d.itemsChanged, "✎", "wb-chg") || ""}
      ${
        reid.length
          ? `<div class="wb-reid-block">${reid
              .map(
                (e) =>
                  `<span class="wb-reid-chip">${kindBadges(["reid"])}${esc(e.name || e.id)}</span>`
              )
              .join("")}</div>
             <p class="modal-hint muted">🆔 重编号 = 仅实例 id 变化（如「恢复到画布→写回」后重新盖章），内容未变，不计入变动。</p>`
          : ""
      }
      <h4>地板（${d.floorsUnchanged} 个未变）</h4>
      ${diffEntryRows(d.floorsAdded, "＋", "wb-add") || '<p class="muted">无新增</p>'}
      ${diffEntryRows(d.floorsRemoved, "－", "wb-del") || ""}
      ${changedEntryRows(d.floorsChanged, "✎", "wb-chg") || ""}
      <h4>相机 / 场景灯光</h4>
      <div class="wb-diff-row"><span class="wb-name">相机</span><span class="wb-val">${
        d.cameraChanged
          ? `<span class="wb-chg">有变化</span>${d.cameraDetail ? `<span class="muted"> ${esc(d.cameraDetail)}</span>` : ""}`
          : '<span class="muted">未变</span>'
      }</span></div>
      <div class="wb-diff-row"><span class="wb-name">灯光</span><span class="wb-val"><span class="wb-add">+${
        (d.lightsAdded ?? []).length
      }</span> <span class="wb-del">-${(d.lightsRemoved ?? []).length}</span> <span class="wb-chg">✎${
        (d.lightsChanged ?? []).length
      }</span>（${d.lightsUnchanged} 个未变）</span></div>
      ${changedEntryRows(d.lightsChanged, "✎", "wb-chg") || ""}`
    : '<p class="modal-hint">该记录无语义对比数据（semanticAvailable=false，仅文件快照）。</p>';

  const info = d.info;
  const infoSection = !info
    ? ""
    : info.missing
      ? '<h4>关卡信息 (LevelInfoSO)</h4><p class="muted">该记录无 info 摘要（关卡可能未绑定 LevelInfo）。</p>'
      :       `
      <h4>关卡信息 (LevelInfoSO)</h4>
      ${stringDiffRows("菜谱", info.recipesAdded, info.recipesRemoved)}
      ${stringDiffRows("食材", info.ingredientsAdded, info.ingredientsRemoved)}
      ${stringDiffRows("依赖", info.dependenciesAdded, info.dependenciesRemoved)}
      ${stringDiffRows("音频目录", info.audioAdded, info.audioRemoved)}
      ${stringDiffRows("环境音", info.ambiencesAdded, info.ambiencesRemoved)}
      ${stringDiffRows("可选清单", info.optionalItemsAdded, info.optionalItemsRemoved)}
      ${stringDiffRows("匹配表", info.matchlistsAdded, info.matchlistsRemoved)}
      ${
        (info.configsBefore ?? []).some((c, i) => c !== (info.configsAfter ?? [])[i])
          ? (info.configsBefore ?? [])
              .map((c, i) =>
                c !== (info.configsAfter ?? [])[i]
                  ? `<div class="wb-diff-row"><span class="wb-name">配置 ${i + 1}p</span><span class="wb-val">${esc(
                      c || "未配置"
                    )} → <b>${esc((info.configsAfter ?? [])[i] || "未配置")}</b></span></div>`
                  : ""
              )
              .join("")
          : ""
      }
      ${
        info.screenshotBefore !== info.screenshotAfter
          ? `<div class="wb-diff-row"><span class="wb-name">截图</span><span class="wb-val">${esc(
              info.screenshotBefore || "无"
            )} → <b>${esc(info.screenshotAfter || "无")}</b></span></div>`
          : ""
      }
      ${
        info.deathEffectBefore !== info.deathEffectAfter
          ? `<div class="wb-diff-row"><span class="wb-name">死亡特效</span><span class="wb-val">${esc(
              info.deathEffectBefore || "无"
            )} → <b>${esc(info.deathEffectAfter || "无")}</b></span></div>`
          : ""
      }
      ${
        info.minMaxOrdersBefore !== info.minMaxOrdersAfter
          ? `<div class="wb-diff-row"><span class="wb-name">同单订单数</span><span class="wb-val">${esc(
              info.minMaxOrdersBefore
            )} → <b>${esc(info.minMaxOrdersAfter)}</b></span></div>`
          : ""
      }`;

  return `
    <div class="wb-detail-head">
      <b>${esc((d.recordedAt || detail.record).slice(0, 19))}</b>
      ${(m?.endpoints ?? []).map(endpointBadge).join("")}
      <span class="muted">定稿 ${esc((m?.finalizeTime ?? "").slice(0, 19))}</span>
    </div>
    <p class="modal-hint muted">${esc(d.scenePath)}</p>
    ${
      m
        ? `<p class="modal-hint">物品数 ${m.itemsBefore} → ${m.itemsAfter} · 地板数 ${m.floorsBefore} → ${m.floorsAfter} · 参与写回：${(
            m.endpoints ?? []
          ).join(" + ")}</p>`
        : ""
    }
    ${itemSection}
    ${infoSection}
    <h4>文件快照</h4>
    <div class="wb-diff-row"><span class="wb-name">场景 .unity</span><span class="wb-val">${fmtBytes(
      d.sceneBytesBefore
    )} → ${fmtBytes(d.sceneBytesAfter)}</span></div>
    <div class="wb-diff-row"><span class="wb-name">关卡 Info .asset</span><span class="wb-val">${fmtBytes(
      d.infoBytesBefore
    )} → ${fmtBytes(d.infoBytesAfter)}</span></div>`;
}

async function showHistoryDetail(
  wbSet: string,
  levelId: string,
  record: string,
  opts?: ToolsHistoryOptions
): Promise<void> {
  const body = document.getElementById("wb-hist-body");
  if (!body || !record) return;
  body.innerHTML = '<p class="muted">加载记录…</p>';
  let detail: WriteBackHistoryDetail;
  try {
    detail = await api.fetchWriteBackHistoryDetail(wbSet, levelId, record);
  } catch (e) {
    body.innerHTML = `<p class="modal-hint err">${esc((e as Error).message)}</p>`;
    return;
  }
  // 恢复操作条：仅编辑器入口（opts.onRestore）提供；无完整快照的侧位禁用（旧记录/仅信息变更）。
  const restoreBar = opts?.onRestore
    ? `
    <div class="wb-restore-bar">
      ${mBtnHtml(
        "↩️ 撤销这次操作",
        "small",
        detail.canRestoreBefore
          ? {
              "data-restore": "before",
              title: "回到这次操作开始之前的状态（相当于撤销这次修改）",
            }
          : {
              "data-restore": "before",
              disabled: "",
              title: "这条记录没有这一侧的完整布局（旧版记录或纯信息修改），无法恢复",
            }
      )}
      ${mBtnHtml(
        "🕘 回到操作完成时",
        "small",
        detail.canRestoreAfter
          ? {
              "data-restore": "after",
              title: "回到这次操作刚完成时的样子（之后又改过的话，可用来找回当时的状态）",
            }
          : {
              "data-restore": "after",
              disabled: "",
              title: "这条记录没有这一侧的完整布局（旧版记录或纯信息修改），无法恢复",
            }
      )}
      <span class="muted">恢复 = 把当时的关卡布局放回画布（属于未保存修改，Ctrl+Z 可撤回）；再点「💾 写回 Unity」才会写入场景</span>
    </div>`
    : "";
  const manageHint = !opts?.onRestore
    ? '<p class="modal-hint muted">如需把该快照恢复到画布，请在布局编辑器工具栏的「🧰 工具与历史」中操作。</p>'
    : "";
  body.innerHTML = `
    ${mBtnHtml("← 返回列表", "small", { id: "wb-back" })}
    ${restoreBar}
    ${renderHistoryDetail(detail)}
    ${manageHint}`;
  document.getElementById("wb-back")?.addEventListener("click", () => void loadHistoryList(wbSet, levelId, opts));
  body.querySelectorAll<HTMLButtonElement>("[data-restore]").forEach((btn) => {
    if (btn.disabled) return;
    let armed = false;
    btn.addEventListener("click", () => {
      if (!armed) {
        // 两步确认：首点布防防误触，再点执行。
        armed = true;
        btn.classList.add("danger");
        btn.dataset.label = btn.textContent ?? "";
        btn.textContent = "确认覆盖画布？";
        window.setTimeout(() => {
          if (armed && btn.isConnected) {
            armed = false;
            btn.classList.remove("danger");
            btn.textContent = btn.dataset.label ?? btn.textContent ?? "";
          }
        }, 4000);
        return;
      }
      const side = btn.dataset.restore === "before" ? "before" : "after";
      const label = (detail.meta?.beginTime ?? detail.diff?.recordedAt ?? record).slice(0, 19);
      closeModal();
      opts?.onRestore?.(record, side, label);
    });
  });
}

/** 汇总页：中文名 → 作者 → 关卡截图 → readme 说明 → 按菜系分类的菜谱卡片
 *  （自定义菜谱独立区块，按 category→subcategory 子分类）→ 菜谱分工（有配置才展示），
 *  支持按实际渲染大小一键导出 PNG。分组/子分类内部默认按分数升序。 */
/** 汇总页当前视图（纯客户端状态不进 URL，与 /recipes 页双视图同款惯例；
 *  模块级保存 → readme 保存后整页重渲染仍停留在原视图）。 */
let summaryView: "all" | "assignment" = "all";

export async function renderLevelSummary(app: HTMLElement, setName: string, assetPath: string): Promise<void> {
  const summaryLevelId = levelIdFromAssetPath(assetPath);
  if (summaryLevelId) syncManagePath(manageLevelSummaryPath(setName, summaryLevelId));
  const content = shell(app, `汇总 · ${setName}`, "返回关卡列表", () => void renderLevelList(app, setName));
  setBusy("加载汇总…");
  let detail: LevelDetail;
  let sets: LevelSetInfo[];
  try {
    [sets, detail] = await Promise.all([api.fetchSets(), api.fetchLevelDetail(assetPath)]);
  } catch (e) {
    showError(e);
    return;
  }
  if (!detail) {
    content.innerHTML = '<p class="muted">未找到该关卡。</p>';
    return;
  }

  let level: { recipeGuids: string[]; recipeIds?: string[] };
  let recipes: RecipeWithGroups[];
  let ingredients: IngredientEntry[];
  let customRecipes: CustomRecipeSummary[] = [];
  let customConfig: CustomRecipeConfig;
  let assignment: LevelAssignmentData | null = null;
  let readmeRaw = "";
  try {
    [level, recipes, ingredients, customRecipes, customConfig, assignment, readmeRaw] = await Promise.all([
      api.fetchLevelRecipes(detail.sceneAssetPath),
      api.fetchRecipeCatalog(setName),
      api.fetchIngredients().catch(() => [] as IngredientEntry[]),
      api.fetchCustomRecipes(setName).catch(() => [] as CustomRecipeSummary[]),
      api.fetchCustomRecipeConfig(setName).catch(
        () => ({ uidPrefix: 0, nextSequence: 1, categories: [], subcategories: [] }) as CustomRecipeConfig
      ),
      api.fetchLevelAssignment(assetPath).catch(() => null),
      api.fetchLevelReadme(assetPath).catch(() => ""),
    ]);
  } catch (e) {
    showError(e);
    return;
  }

  const set = sets.find((s) => s.setName === setName);
  /** 成品图标：自定义菜谱经专用端点从 CustomRecipeSO.icon 读取；其余用静态菜谱图标。 */
  const recipeIconUrl = (r: RecipeEntry): string =>
    customRecipeIconUrl(r) ?? `/icons/recipes/${encodeURIComponent(r.id)}.png`;

  const byGuid = new Map(recipes.map((r) => [r.guid, r]));
  // 关卡集自定义菜谱：用与自定义菜谱列表一致的形式覆盖目录条目
  // （normalizeCustomRecipeCard：cookingStep=cookingStepId、mixing=type==="Mixed"、
  //  intermediate=false、不携带后端 cookingGroups），保证汇总卡片与列表卡片完全一致。
  const customByGuid = new Map(customRecipes.map((c) => [c.guid, normalizeCustomRecipeCard(c) as RecipeWithGroups]));
  for (const [g, c] of customByGuid) byGuid.set(g, c);
  const selected = (level.recipeGuids ?? [])
    .map((g) => byGuid.get(g))
    // 自定义菜谱（含 Composite/Mixed，score 可能为 0 被标 intermediate）也计入汇总
    .filter((r): r is RecipeEntry => !!r && (!r.intermediate || !!r.isCustom));

  // 分组：官方按类型；自定义独立区块按 category→subcategory 子分类；组内分数升序。
  const groups = buildSummaryGroups(selected, customConfig);
  const ingredientNameForRecipe = (recipe: RecipeEntry, id: string): string =>
    resolveRecipeIngredientName(
      id,
      recipe,
      inRecipeScope(recipe, "unified") ? "unified" : "all",
      ingredients.find((i) => i.id === id)?.nameZh,
    );
  const cardOf = (r: RecipeEntry): string =>
    rlCardHtml(r, {
      allRecipes: recipes,
      ingredientName: (id) => ingredientNameForRecipe(r, id),
      extraBadge: r.group === "levelset" ? "本关" : undefined,
      iconSrc: recipeIconUrl,
    });
  const officialSections = groups.official
    .map((g) => rlSectionHtml(g.key, g.recipes.map(cardOf).join(""), g.recipes.length))
    .join("");
  const customTotal = groups.custom.reduce((n, g) => n + g.recipes.length, 0);
  const customBlock =
    groups.custom.length > 0
      ? `<section class="rl-section sum-custom">
      <h2 class="rl-section-title">自定义菜谱<span class="rl-section-count">${customTotal}</span></h2>
      ${groups.custom
        .map((cat) => {
          const body = cat.subs
            ? cat.subs
                .map(
                  (s) => `<h4 class="sum-sub-title">${esc(s.label)}<span class="rl-section-count">${s.recipes.length}</span></h4>
              <div class="rl-grid">${s.recipes.map(cardOf).join("")}</div>`
                )
                .join("")
            : `<div class="rl-grid">${cat.recipes.map(cardOf).join("")}</div>`;
          return `<div class="sum-cat">
          <h3 class="sum-cat-title">${esc(cat.label)}<span class="rl-section-count">${cat.recipes.length}</span></h3>
          ${body}
        </div>`;
        })
        .join("")}
    </section>`
      : "";

  const shotSrc = detail.screenshotPath ? api.imageFloorUrl(detail.screenshotPath) : "";
  const shotHtml = shotSrc
    ? `<img class="sum-shot-img" src="${esc(shotSrc)}" alt="关卡截图">`
    : '<div class="sum-shot-empty">（未上传关卡截图）</div>';

  // readme 说明（富文本 HTML，白名单净化；空 = 不展示区块）。位于截图之后、菜谱之前，
  // 渲染进 #sum-node → 随「一键导出图片」一起进汇总 PNG。
  const readmeHtml = sanitizeRichTextHtml(readmeRaw ?? "");
  const readmeBlock = readmeHtml ? `<div class="sum-readme" id="sum-readme">${readmeHtml}</div>` : "";

  // 菜谱分工区块：任一模式（2p/3p/4p）有配置才展示；空配置返回 ""。
  // 卡片与菜谱区块同款（rlCardHtml，含工序分组与徽章），玩家条目内部按分组做子分类。
  const asGroupLabelByGuid = new Map<string, string>();
  const asGroupOrder: string[] = [];
  for (const g of groups.official) {
    asGroupOrder.push(g.label);
    for (const r of g.recipes) asGroupLabelByGuid.set(r.guid, g.label);
  }
  for (const cat of groups.custom) {
    if (cat.subs) {
      for (const s of cat.subs) {
        const label = `${cat.label} › ${s.label}`;
        asGroupOrder.push(label);
        for (const r of s.recipes) asGroupLabelByGuid.set(r.guid, label);
      }
    } else {
      const label = `自定义 · ${cat.label}`;
      asGroupOrder.push(label);
      for (const r of cat.recipes) asGroupLabelByGuid.set(r.guid, label);
    }
  }
  const asSrc: AssignmentCardSource = {
    card: (g) => {
      const r = byGuid.get(g);
      return r
        ? cardOf(r)
        : `<div class="sum-as-card"><span>${esc(g)}（菜谱已移除）</span></div>`;
    },
    groupOf: (g) => asGroupLabelByGuid.get(g) ?? "未分组",
    groupOrder: asGroupOrder,
  };
  const assignmentBlock = assignmentOverviewHtml(assignment, asSrc);

  // 导出背景图：内联在汇总页节点上 —— 网页所见即导出所得（DOM 快照导出引擎
  // 直接读这层 background）。遮罩用同色双停 linear-gradient 叠在图片之上。
  // has-bg 作用域类：让卡片摘掉深色渐变底与边框，直接浮在背景图上。
  const bgStyle = summaryBgStyle(detail);

  // 双视图 switch：共用页头/截图/readme/背景图，内容互斥——「全部菜谱」= 官方分组 +
  //  自定义区块（纯菜谱）；「分工模式」= 按模式（双人/三人/四人）→ 玩家分组的分工卡。
  content.innerHTML = `
    <div class="m-actions-row">
      <div class="rl-view-switch" id="sum-view-switch">
        ${mBtnHtml("📋 全部菜谱", "default", { "data-sum-view": "all" }, `rl-view-btn${summaryView === "all" ? " active" : ""}`)}
        ${mBtnHtml("🧑‍🍳 分工模式", "default", { "data-sum-view": "assignment" }, `rl-view-btn${summaryView === "assignment" ? " active" : ""}`)}
      </div>
      ${mBtnHtml("🖼 一键导出图片", "primary", { id: "sum-export" })}
      ${exportScaleSelectHtml("sum-export-scale")}
      ${mBtnHtml(`📝 ${readmeHtml ? "编辑说明" : "添加说明"}`, "default", { id: "sum-readme-edit" })}
      ${mBtnHtml("✏️ 编辑分工", "default", { id: "sum-assignment-open", title: "在分工模式页编辑双人/三人/四人的菜谱分配" })}
      <span class="status" id="sum-status"></span>
    </div>
    <div class="sum-page${bgStyle ? " has-bg" : ""}" id="sum-node"${bgStyle ? ` style="${esc(bgStyle)}"` : ""}></div>
  `;
  wireExportScaleSelects();

  const sumHeadHtml = `
      <header class="sum-head">
        <h1 class="sum-title">${esc(detail.levelNameZH || detail.levelName || "未命名")}</h1>
        <div class="sum-sub">${esc(detail.levelName)} · ${esc(detail.sceneName)}</div>
        <div class="sum-author">作者：${esc(set?.author || "—")}</div>
      </header>
      <div class="sum-shot">${shotHtml}</div>
      ${readmeBlock}`;

  // 分工视图空态（未配置任何模式时）：引导去分工模式页。
  const assignmentEmptyHtml = `
    <section class="sum-assignment" id="sum-assignment">
      <h2 class="sum-as-title">🧑‍🍳 菜谱分工</h2>
      <p class="muted">尚未配置分工。可在分工模式页为双人/三人/四人分别分配菜谱。</p>
      <div class="m-actions-row">${mBtnHtml("🧑‍🍳 去分工模式", "primary", { id: "sum-as-empty-go" })}</div>
    </section>`;

  const statusLine = (): string => {
    if (summaryView !== "assignment") {
      const parts = [`共 ${selected.length} 道菜谱`, `关卡截图${shotSrc ? "" : "缺失"}`];
      if (readmeHtml) parts.push("说明 ✓");
      if (assignmentHasAny(assignment)) parts.push("分工 ✓");
      return parts.join(" · ");
    }
    const configured = ASSIGNMENT_MODES.filter((m) => modeHasAssignments(assignment?.modes[m]));
    if (!configured.length) return "分工视图 · 尚未配置分工";
    return (
      "分工视图 · " +
      configured
        .map((m) => {
          const total = (assignment?.modes[m]?.players ?? []).reduce((n, p) => n + (p?.recipes?.length ?? 0), 0);
          return `${ASSIGNMENT_MODE_LABEL_ZH[m]} ${total} 道`;
        })
        .join(" · ")
    );
  };

  /** 按当前视图重写 #sum-node（重渲染而非 CSS 隐藏 → 「一键导出图片」DOM 快照所见即所得）。 */
  const renderSumNode = (): void => {
    const node = document.getElementById("sum-node");
    if (!node) return;
    const body =
      summaryView === "assignment"
        ? assignmentBlock || assignmentEmptyHtml
        : `
      <div class="sum-recipes">
        ${officialSections || ""}
        ${customBlock || ""}
        ${officialSections || customBlock ? "" : '<p class="muted">该关卡尚未配置菜谱</p>'}
      </div>`;
    node.innerHTML = sumHeadHtml + body;
    document.querySelectorAll<HTMLButtonElement>("#sum-view-switch .rl-view-btn").forEach((b) =>
      b.classList.toggle("active", b.dataset.sumView === summaryView)
    );
    document.getElementById("sum-as-empty-go")?.addEventListener("click", () => goAssignment(setName, assetPath));
    setStatus(statusLine());
  };

  renderSumNode();

  document.querySelectorAll<HTMLButtonElement>("#sum-view-switch .rl-view-btn").forEach((b) =>
    b.addEventListener("click", () => {
      const v = b.dataset.sumView === "assignment" ? "assignment" : "all";
      if (v === summaryView) return;
      summaryView = v;
      renderSumNode();
    })
  );

  document.getElementById("sum-export")?.addEventListener("click", async () => {
    const btn = document.getElementById("sum-export") as HTMLButtonElement | null;
    const st = document.getElementById("sum-status")!;
    if (btn) btn.disabled = true;
    st.classList.remove("err");
    st.textContent = "正在生成图片…";
    try {
      const node = document.getElementById("sum-node");
      if (!node) throw new Error("汇总节点不存在");
      const fileName = `${detail.levelNameZH || detail.levelName || "level"}_${summaryView === "assignment" ? "分工汇总" : "汇总"}.png`;
      const scale = resolveExportScale();
      const used = await exportNodePng(node as HTMLElement, fileName, { scale });
      st.textContent = used < scale ? `已导出 PNG（超画布上限，自动降至 ${used}x）` : "已导出 PNG";
    } catch (e) {
      st.textContent = (e as Error).message;
      st.classList.add("err");
    } finally {
      if (btn) btn.disabled = false;
    }
  });

  // 📝 readme 编辑：净化 → 空内容走 clear 接口（区块消失），否则保存后整页重载。
  document.getElementById("sum-readme-edit")?.addEventListener("click", () => {
    openReadmeEditorModal(readmeHtml, async (html) => {
      const st = document.getElementById("sum-status");
      try {
        if (html.trim()) await api.saveLevelReadme(assetPath, html);
        else await api.clearLevelReadme(assetPath);
        void renderLevelSummary(app, setName, assetPath);
      } catch (e) {
        st?.classList.add("err");
        if (st) st.textContent = (e as Error).message;
      }
    });
  });

  // ✏️ 编辑分工：跳分工模式编辑页（关卡级严格路由 /assignment/{set}/{levelId}，URL 可
  //  刷新/分享；返回时回到汇总页刷新分工视图）。
  document.getElementById("sum-assignment-open")?.addEventListener("click", () => {
    goAssignment(setName, assetPath);
  });
}

/** 汇总页导出背景（cover 铺满 + 可调暗色遮罩）的内联 style；未设置背景图时返回 ""。 */
function summaryBgStyle(detail: LevelDetail): string {
  if (!detail.summaryBgPath) return "";
  const url = api.imageFloorUrl(detail.summaryBgPath);
  const dim = Math.max(0, Math.min(0.9, detail.summaryBgDim ?? 0.35));
  return (
    `background-image:linear-gradient(rgba(0,0,0,${dim}),rgba(0,0,0,${dim})),url('${url}');` +
    "background-size:cover;background-position:center;background-repeat:no-repeat;"
  );
}

// ==================== Config tab modal (1P/2P/3P/4P) ====================

const RHYTHM_FIELDS: Array<[keyof PerPlayerConfig, string, string]> = [
  ["orderLifeTime", "订单超时(秒)", "1"],
  ["timeBetweenOrders", "订单间隔(秒)", "1"],
  ["plateReturnTime", "回盘间隔(秒)", "1"],
  ["roundTime", "关卡时长(秒)", "1"],
  ["survivalTimeMultiplier", "生存倍率", "0.1"],
];

const STAR_FIELDS: Array<[keyof PerPlayerConfig, string]> = [
  ["oneStarScore", "1★"],
  ["twoStarScore", "2★"],
  ["threeStarScore", "3★"],
  ["fourStarScore", "4★"],
];

const PLAYER_TABS = ["1p", "2p", "3p", "4p"] as const;
const PLAYER_ROW_LABELS = ["1P", "2P", "3P", "4P"];

export interface SceneConfigOptions {
  ceilingHeight: number;
  hasCeilingHeight: boolean;
  onCeilingHeightChange?: (value: number) => void;
  chefHeadLightsEnabled?: boolean;
  chefHeadLightRange?: number;
  onChefHeadLightsChange?: (enabled: boolean) => void;
  onChefHeadLightRangeChange?: (range: number) => void;
  /** 关卡管理页：仅展示场景内当前值，须在布局编辑器中修改并写回。 */
  ceilingReadOnly?: boolean;
  isLayoutDirty?: () => boolean;
  onNativeModeChanged?: () => Promise<void>;
  partLevel?: {
    canEdit: boolean;
    active: boolean;
    partCount: number;
    onManage: () => void;
    onApplyEnable?: (count: number, assign: "base" | "p1") => void;
    /** 布局编辑态：同步读取画布主题信号（管理页用 themeSignalsForScene）。 */
    getThemeSignals?: () => ThemeSignals | Promise<ThemeSignals>;
  };
}

function prefabIdFromLayoutPath(path: string): string {
  const base = path.split("/").pop() ?? "";
  return base.replace(/\.prefab$/i, "");
}

/** 从布局 JSON 推断音频主题信号（关卡管理页等无画布状态时使用）。 */
export async function themeSignalsForScene(sceneAssetPath: string): Promise<ThemeSignals> {
  const themes = new Set<string>();
  const itemIds = new Set<string>();
  let raft = false;
  let deathTheme = "";
  try {
    const [doc, catalog] = await Promise.all([api.fetchLayout(sceneAssetPath), api.loadCatalog()]);
    const byGuid = new Map(catalog.items.map((c) => [c.guid, c]));
    for (const it of doc.items ?? []) {
      const cat = byGuid.get(it.prefabGuid);
      if (cat?.theme) themes.add(cat.theme);
      const id = cat?.id ?? prefabIdFromLayoutPath(it.prefabAssetPath ?? "");
      if (id) itemIds.add(id);
    }
    raft = (doc.floors ?? []).some((f) => f.surfaceKind === "raft");
    const dt = doc.deathInfo?.deathType;
    deathTheme = dt === "water" ? "water" : dt === "goo" ? "goo" : "";
  } catch {
    /* 离线或布局缺失时仍允许打开音频窗（仅无主题推荐） */
  }
  return { themes, raft, deathTheme, itemIds };
}

function ceilingEnvPaneHtml(sceneConfig: SceneConfigOptions): string {
  const h = Math.max(0, Math.min(10, sceneConfig.ceilingHeight));
  const ro = sceneConfig.ceilingReadOnly;
  const dis = ro ? " disabled" : "";
  const hlOn = sceneConfig.chefHeadLightsEnabled === true;
  const hlRange = Math.max(0.01, Math.min(100, sceneConfig.chefHeadLightRange ?? 10));
  const rangeDis = ro || !hlOn ? " disabled" : "";
  return `<p class="modal-hint">空气斜坡 · 天花板高度（KitchenLoaderManager）</p>
        <div class="cfg-ceiling-card">
          <div class="cfg-ceiling-row">
            <input type="range" id="cfg-ceiling-slider" min="0" max="10" step="1" value="${h}"${dis} aria-label="天花板高度滑杆" />
            <input type="number" id="cfg-ceilingHeight" class="cfg-ceiling-num" min="0" max="10" step="1" value="${h}"${dis} />
            <span class="cfg-ceiling-val" id="cfg-ceiling-display">${h} m</span>
          </div>
          <div class="cfg-ceiling-presets">
            <button type="button" class="m-btn" data-ceiling-preset="2"${dis}>默认 2</button>
            <button type="button" class="m-btn" data-ceiling-preset="3"${dis}>3 m</button>
            <button type="button" class="m-btn" data-ceiling-preset="4"${dis}>4 m</button>
            <button type="button" class="m-btn" data-ceiling-preset="5"${dis}>5 m</button>
          </div>
          <p class="muted small">立体关卡与空气斜坡需足够高度才能正常行走。建议「最高坡顶向上取整 + 1」，上限 10。${
            ro
              ? "此处为场景只读快照；修改请进入布局编辑并在「保存全部」后「写回 Unity」。"
              : "在「保存全部」后仍会写入画布状态，须再点「写回 Unity」才落盘场景。"
          }</p>
        </div>
        <p class="modal-hint" style="margin-top:14px">厨师头灯（对齐 OC1 4-2 暗关）</p>
        <div class="cfg-headlight-card">
          <label class="cfg-switch-row" for="cfg-chefHeadLights">
            <span class="cfg-switch-label">为每位厨师出生点启用头灯（Container + HeadLight）</span>
            <span class="cfg-switch">
              <input type="checkbox" id="cfg-chefHeadLights" class="cfg-switch-input" role="switch"
                aria-checked="${sceneConfig.chefHeadLightsEnabled ? "true" : "false"}"
                ${sceneConfig.chefHeadLightsEnabled ? "checked" : ""}${dis} />
              <span class="cfg-switch-track" aria-hidden="true"></span>
            </span>
          </label>
          <label class="m-field cfg-headlight-range">
            <span>灯光距离 Range</span>
            <input type="number" id="cfg-chefHeadLightRange" class="cfg-ceiling-num" min="0.01" max="100" step="0.5"
              value="${hlRange}"${rangeDis}${dis} aria-label="厨师头灯照射距离" />
          </label>
        </div>
        <p class="muted small">参考关 <code>OC1_Story_4_2</code>：开启后写回同时套用暗关环境（环境光近黑、太阳光 <code>Art/Lights/day</code> 强度 0）；聚光灯随编辑预览中的厨师移动，Range 对应 Unity Light「范围」。关闭头灯时恢复模板环境与 Chefs 直下 Player 占位。${
          ro
            ? "此处为场景只读快照。"
            : "修改后须「写回 Unity」才落盘场景。"
        }</p>`;
}

function partLevelTabPaneHtml(part: NonNullable<SceneConfigOptions["partLevel"]>): string {
  if (part.active) {
    return `<div class="cfg-part-doc">
        <div class="cfg-part-status dep-ok">已开启分 P · ${part.partCount} 个阶段</div>
        <p class="muted small">写回 Unity 保存后<b>不可逆</b>。顶栏会出现阶段 Tab（基础层 / P1…）与「分P管理」；物件用右键「移到分 P」划分各阶段内容。</p>
        <ul class="cfg-part-list muted small">
          <li><b>基础层</b>：全程常驻的壳（墙体、通道等），不参与 P 替换。</li>
          <li><b>P1、P2…</b>：按时间轴切换的可玩布局；转场演出期间玩家仍可移动。</li>
          <li><b>背景层</b>：仅基础层可编辑（背景全程常驻，不随 P 替换）。</li>
        </ul>
        ${mBtnHtml("打开分 P 管理", "primary", { id: "cfg-part-manage" })}
      </div>`;
  }
  return `<div class="cfg-part-doc">
      <div class="part-warn cfg-part-warn">
        <span class="part-warn-icon">⚠</span>
        <span><b>不可逆</b>：开启并<b>写回保存</b>后，本关卡永久成为分 P 关卡，无法恢复为普通单阶段关卡（只能靠写回历史或副本关卡回退）。</span>
      </div>
      <p class="modal-hint">什么是分 P？</p>
      <p class="muted small">同一关卡在一条时间轴上自动切换多套布局（P1 → P2 → …）。适合「前半段厨房 A、后半段厨房 B」一类关卡；场景结构、转场动画与时间轴由写回时自动烘焙。</p>
      <ul class="cfg-part-list muted small">
        <li>开启后现有物件默认归入<b>基础层</b>（推荐：全程常驻），或归入 <b>P1</b>（作为开局布局）。</li>
        <li>各阶段玩法内容请分别移入 P1…Pn（右键「移到分 P」）；转场节奏、退场去向、清理策略在「分 P 管理」中调整。</li>
        <li>默认转场：每段稳定 60s + 下沉再上浮 5s，可在管理面板修改。</li>
      </ul>
      <p class="modal-hint">启用参数</p>
      <div class="part-form cfg-part-form">
        <label class="m-field">阶段数量
          <input type="number" id="cfg-part-count" min="2" max="8" value="3" />
        </label>
        <label class="m-field">现有物件归入
          <select id="cfg-part-assign">
            <option value="base" selected>基础层（推荐：现有物件 = 全程常驻）</option>
            <option value="p1">P1（现有物件 = 开局布局）</option>
          </select>
        </label>
      </div>
      ${mBtnHtml("开启分 P", "primary", { id: "cfg-part-enable" })}
    </div>`;
}

export async function openConfigTabsModal(
  detail: LevelDetail,
  setName: string,
  onSaved: () => void,
  sceneConfig?: SceneConfigOptions,
  initialTab: "score" | "mode" = "score"
): Promise<void> {
  let scoreSaving = false;
  const hasScriptedDraft = (): boolean => document.getElementById("cfg-scripted-pane")?.dataset.dirty === "1";
  const canCloseConfig = (): boolean => {
    if (scoreSaving || document.getElementById("cfg-scripted-pane")?.dataset.saving === "1") {
      setStatus("正在保存配置，请等待读回完成后关闭。", false); return false;
    }
    if (!hasScriptedDraft()) return true;
    setStatus("原生序列有未保存草稿；请先保存，或在原生序列页显式放弃修改后关闭。", false);
    return false;
  };
  const starHead = STAR_FIELDS.map(([, label]) => `<th>${label}</th>`).join("");
  const matrixRows = PLAYER_TABS.map((t, ti) => {
    const cfg = detail.configs[ti] ?? ({ exists: false } as PerPlayerConfig);
    const cells = STAR_FIELDS.map(([key]) => {
      const val = (cfg[key] as number) ?? 0;
      return `<td><input type="number" ${detail.gameMode === "Campaign" ? 'step="1"' : 'step="5" min="0"'} class="cfg-star-input" id="cfg-${t}-${key}" value="${val}"></td>`;
    }).join("");
    return `<tr>
      <td class="cfg-row-label">${PLAYER_ROW_LABELS[ti]}</td>${cells}
      <td class="cfg-ratio-cell">
        <input type="range" id="cfg-ratio-${t}" min="${RATIO_MIN}" max="${RATIO_MAX}" step="${RATIO_STEP}" value="1">
        <span class="cfg-ratio-val" id="cfg-ratio-val-${t}">1.0x</span>
      </td>
    </tr>`;
  }).join("");

  const rhythmHead = RHYTHM_FIELDS.map(([, label]) => `<th>${label}</th>`).join("");
  const rhythmRows = PLAYER_TABS.map((t, ti) => {
    const cfg = detail.configs[ti] ?? ({ exists: false } as PerPlayerConfig);
    const cells = RHYTHM_FIELDS.map(([key, , step]) => {
      const defaults = { orderLifeTime: 181, timeBetweenOrders: 10, plateReturnTime: 10, roundTime: 240, survivalTimeMultiplier: 1 };
      const val = cfg.exists ? (cfg[key] as number) ?? 0 : defaults[key as keyof typeof defaults];
      return `<td><input type="number" step="${step}" class="cfg-star-input" id="cfg-${t}-${key}" value="${val}"></td>`;
    }).join("");
    return `<tr><td class="cfg-row-label">${PLAYER_ROW_LABELS[ti]}</td>${cells}</tr>`;
  }).join("");
  const defaultRoundTime = detail.configs[0]?.roundTime || 240;

  const envPane = sceneConfig
    ? `<div data-lpane="env" style="display:none">${ceilingEnvPaneHtml(sceneConfig)}</div>`
    : "";
  const partPane =
    sceneConfig?.partLevel?.canEdit
      ? `<div data-lpane="part" style="display:none">${partLevelTabPaneHtml(sceneConfig.partLevel!)}</div>`
      : "";
  const audioPane = `<div data-lpane="audio" style="display:none" id="cfg-audio-pane"><p class="muted small">加载音频资源…</p></div>`;

  openModal(
    `关卡配置 · ${detail.levelName || detail.levelNameZH}`,
     `<div class="cfg-ltabs">
        <button type="button" class="cfg-ltab-btn active" data-ltab="score">📊 分数</button>
        <button type="button" class="cfg-ltab-btn" data-ltab="mode">模式</button>
        <button type="button" class="cfg-ltab-btn" data-ltab="scripted">原生序列</button>
        ${envPane ? `<button type="button" class="cfg-ltab-btn" data-ltab="env">🌤 环境</button>` : ""}
        ${partPane ? `<button type="button" class="cfg-ltab-btn" data-ltab="part">🔀 分 P</button>` : ""}
        <button type="button" class="cfg-ltab-btn" data-ltab="audio">🔊 音频</button>
        <button type="button" class="cfg-ltab-btn" data-ltab="shot">📷 截图</button>
     </div>
     <div data-lpane="score">
       <div class="cfg-ai-bar">
          ${mBtnHtml("✨ 一键定分", "primary", { id: "cfg-ai-fill" })}
          <label class="m-field cfg-round-all">关卡时长(秒)<input type="number" id="cfg-roundTime-all" step="10" min="30" value="${defaultRoundTime}"></label>
          <span class="muted small">修改时长后点击「一键定分」按当前关卡时长修订星级分数；不改动订单超时（间隔 / 回盘仍会按官方默认填入，可再在下方节奏表中修改）</span>
       </div>
       <p class="modal-hint">订单数量（LevelInfoSO）</p>
        <div class="cfg-order-count">
         <label class="m-field">最少同时订单 minOrderCount<input type="number" id="cfg-minOrderCount" min="1" max="10" step="1" value="${detail.minOrderCount ?? 2}"></label>
         <label class="m-field">最多同时订单 maxOrderCount<input type="number" id="cfg-maxOrderCount" min="1" max="10" step="1" value="${detail.maxOrderCount ?? 5}"></label>
       </div>
       <p class="modal-hint">核心参数 · 工作台网格（CampaignGameEnvironment/GridManager）</p>
       <label class="m-field"><span><input type="checkbox" id="cfg-enableRespawnBounds" ${detail.enableRespawnBounds ? "checked" : ""}>启用重生边界 enableRespawnBounds</span></label>
       <div class="cfg-order-count">
         <label class="m-field">网格半宽 X gridHalfSizeX<input type="number" id="cfg-gridHalfX" min="0" max="50" step="1" value="${detail.gridHalfSizeX ?? 0}"></label>
         <label class="m-field">网格半宽 Y gridHalfSizeY<input type="number" id="cfg-gridHalfY" min="0" max="50" step="1" value="${detail.gridHalfSizeY ?? 1}"></label>
         <label class="m-field">网格半宽 Z gridHalfSizeZ<input type="number" id="cfg-gridHalfZ" min="0" max="50" step="1" value="${detail.gridHalfSizeZ ?? 0}"></label>
          <span class="muted small">默认显示场景当前生效值；0 = 不调整（保持场景现值）。X/Z 为水平半宽（2N+1 格），Y 默认 1。需覆盖全部工作台，超出的工作台无法交互。保存时场景须在 Unity 中打开。</span>
        </div>
       <p class="modal-hint">星级分数（按人数）</p>
       <table class="cfg-matrix">
         <thead><tr><th>人数</th>${starHead}<th>难度系数</th></tr></thead>
         <tbody>${matrixRows}</tbody>
       </table>
       <div id="cfg-ai-detail"></div>
       <p class="modal-hint">节奏参数（按人数）</p>
       <table class="cfg-matrix">
         <thead><tr><th>人数</th>${rhythmHead}</tr></thead>
         <tbody>${rhythmRows}</tbody>
       </table>
     </div>
       <div data-lpane="mode" style="display:none"><div id="cfg-mode-pane"></div></div>
       <div data-lpane="scripted" style="display:none" id="cfg-scripted-pane"></div>
      ${envPane}
     ${partPane}
     ${audioPane}
     <div data-lpane="shot" style="display:none">
       ${screenshotPaneHtml(detail)}
     </div>`,
    `${mCancelBtnHtml()}${mPrimaryBtnHtml("保存分数与基础配置")}`,
    { beforeClose: canCloseConfig }
  );
  document.querySelector(".modal-panel")?.classList.add("wide");

  let audioSave: ((closeOnSave: boolean) => Promise<void>) | null = null;
  const syncCfgSaveBtn = (): void => {
    const tab = document.querySelector<HTMLButtonElement>(".cfg-ltab-btn.active")?.dataset.ltab ?? "score";
    const ok = document.querySelector<HTMLButtonElement>("[data-ok]");
    if (!ok) return;
    if (tab === "shot" || tab === "mode" || tab === "scripted") {
      ok.style.display = "none";
      return;
    }
    ok.style.display = "";
    ok.textContent = tab === "audio" ? "保存音频" : "保存分数与基础配置";
  };

  // 顶层 tab：分数/环境/分P →「保存全部」；音频 →「保存音频」；截图 → 无底部保存
  document.querySelectorAll<HTMLButtonElement>(".cfg-ltab-btn").forEach((btn) =>
    btn.addEventListener("click", () => {
      document.querySelectorAll(".cfg-ltab-btn").forEach((b) => b.classList.toggle("active", b === btn));
      const tab = btn.dataset.ltab ?? "score";
      document.querySelectorAll<HTMLElement>("[data-lpane]").forEach((p) => {
        p.style.display = p.dataset.lpane === tab ? "" : "none";
      });
      syncCfgSaveBtn();
    })
  );
  syncCfgSaveBtn();

  const scriptedPane = document.getElementById("cfg-scripted-pane");
  if (scriptedPane) void mountNativeScriptedRecipes(scriptedPane, detail, setName);

  const modePane = document.getElementById("cfg-mode-pane");
  if (modePane) {
    void mountLevelModeEditor(modePane, setName, detail.levelInfoAssetPath, detail, async () => {
      if (!canCloseConfig()) return;
      closeModal();
      if (sceneConfig?.onNativeModeChanged) await sceneConfig.onNativeModeChanged();
      onSaved();
    }, { isLayoutDirty: scriptedPane
      ? () => scoreSaving || !!sceneConfig?.isLayoutDirty?.() || scriptedPane.dataset.dirty === "1" || scriptedPane.dataset.saving === "1"
      : sceneConfig?.isLayoutDirty });
  }
  if (initialTab === "mode") {
    document.querySelector<HTMLButtonElement>('.cfg-ltab-btn[data-ltab="mode"]')?.click();
  }

  const loadEmbeddedAudio = async (): Promise<void> => {
    const pane = document.getElementById("cfg-audio-pane");
    if (!pane || pane.dataset.audioLoaded === "1") return;
    pane.innerHTML = `<p class="muted small">加载音频资源…</p>`;
    try {
      const sig = sceneConfig?.partLevel?.getThemeSignals
        ? await Promise.resolve(sceneConfig.partLevel.getThemeSignals())
        : await themeSignalsForScene(detail.sceneAssetPath);
      const inner = document.createElement("div");
      inner.className = "cfg-audio-inner";
      pane.innerHTML = "";
      pane.appendChild(inner);
      const { save } = await wireAudioEditor(inner, detail, sig, onSaved);
      audioSave = save;
      pane.dataset.audioLoaded = "1";
    } catch (e) {
      pane.innerHTML = `<p class="modal-hint err">${esc((e as Error).message)}</p>`;
    }
  };
  void loadEmbeddedAudio();
  wireScreenshotPane(detail);

  const syncCeilingUi = (v: number): void => {
    const c = Math.max(0, Math.min(10, Math.round(v)));
    const num = document.getElementById("cfg-ceilingHeight") as HTMLInputElement | null;
    const slider = document.getElementById("cfg-ceiling-slider") as HTMLInputElement | null;
    const disp = document.getElementById("cfg-ceiling-display");
    if (num) num.value = String(c);
    if (slider) slider.value = String(c);
    if (disp) disp.textContent = `${c} m`;
  };
  if (sceneConfig && !sceneConfig.ceilingReadOnly) {
    document.getElementById("cfg-ceiling-slider")?.addEventListener("input", (e) =>
      syncCeilingUi(Number((e.target as HTMLInputElement).value))
    );
    document.getElementById("cfg-ceilingHeight")?.addEventListener("change", (e) =>
      syncCeilingUi(Number((e.target as HTMLInputElement).value))
    );
    document.querySelectorAll<HTMLButtonElement>("[data-ceiling-preset]").forEach((b) =>
      b.addEventListener("click", () => syncCeilingUi(Number(b.dataset.ceilingPreset ?? 2)))
    );
    const syncHeadlightRangeDisabled = (): void => {
      const sw = document.getElementById("cfg-chefHeadLights") as HTMLInputElement | null;
      const rng = document.getElementById("cfg-chefHeadLightRange") as HTMLInputElement | null;
      if (!rng || sceneConfig.ceilingReadOnly) return;
      rng.disabled = !(sw != null && sw.checked);
    };
    document.getElementById("cfg-chefHeadLights")?.addEventListener("change", syncHeadlightRangeDisabled);
    syncHeadlightRangeDisabled();
  }
  document.getElementById("cfg-part-manage")?.addEventListener("click", () => sceneConfig?.partLevel?.onManage());
  document.getElementById("cfg-part-enable")?.addEventListener("click", () => {
    const countEl = document.getElementById("cfg-part-count") as HTMLInputElement | null;
    const assignEl = document.getElementById("cfg-part-assign") as HTMLSelectElement | null;
    const count = Math.max(2, Math.min(8, Number(countEl?.value ?? 3) || 3));
    const assign = assignEl?.value === "p1" ? "p1" : "base";
    sceneConfig?.partLevel?.onApplyEnable?.(count, assign);
  });

  // 顶部统一关卡时长：修改后广播到 1P~4P 四行（行内仍可单独微调）
  document.getElementById("cfg-roundTime-all")?.addEventListener("change", (e) => {
    const v = (e.target as HTMLInputElement).value;
    PLAYER_TABS.forEach((t) => {
      (document.getElementById(`cfg-${t}-roundTime`) as HTMLInputElement).value = v;
    });
  });

  const baseStars: number[][] = PLAYER_TABS.map((_t, ti) => {
    const cfg = detail.configs[ti] ?? ({ exists: false } as PerPlayerConfig);
    return STAR_FIELDS.map(([key]) => (cfg[key] as number) ?? 0);
  });

  const starInput = (t: string, j: number) =>
    document.getElementById(`cfg-${t}-${STAR_FIELDS[j][0]}`) as HTMLInputElement;
  const ratioSlider = (t: string) => document.getElementById(`cfg-ratio-${t}`) as HTMLInputElement;
  const ratioLabel = (t: string) => document.getElementById(`cfg-ratio-val-${t}`)!;
  const resetRatio = (t: string) => {
    ratioSlider(t).value = "1";
    ratioLabel(t).textContent = "1.0x";
  };

  PLAYER_TABS.forEach((t, ti) => {
    ratioSlider(t).addEventListener("input", () => {
      const ratio = parseFloat(ratioSlider(t).value);
      ratioLabel(t).textContent = ratio.toFixed(1) + "x";
      applyRatio(baseStars[ti], ratio).forEach((v, j) => {
        starInput(t, j).value = String(v);
      });
    });
    STAR_FIELDS.forEach(([,], j) => {
      starInput(t, j).addEventListener("change", () => {
        const entered = parseInt(starInput(t, j).value || "0", 10) || 0;
        const v = detail.gameMode === "Campaign" ? entered : round5(entered);
        starInput(t, j).value = String(v);
        baseStars[ti] = STAR_FIELDS.map((_, k) => parseInt(starInput(t, k).value || "0", 10) || 0);
        resetRatio(t);
      });
    });
  });

  document.getElementById("cfg-ai-fill")?.addEventListener("click", async () => {
    const detailEl = document.getElementById("cfg-ai-detail")!;
    try {
      showBusy("推算星级分数…");
      const [catalog, level, layoutDoc] = await Promise.all([
        api.fetchRecipeCatalog(setName),
        api.fetchLevelRecipes(detail.sceneAssetPath),
        api.fetchLayout(detail.sceneAssetPath).catch(() => null),
      ]);
      const byGuid = new Map(catalog.map((r) => [r.guid, r]));
      const selected = (level.recipeGuids ?? [])
        .map((g) => byGuid.get(g))
        .filter((r): r is RecipeEntry => !!r);
      if (!selected.length) {
        detailEl.innerHTML = `<p class="modal-hint err">该关卡尚未配置菜谱，请先在详情页点击「菜谱…」选择菜谱。</p>`;
        return;
      }
      const topRoundTime =
        parseInt((document.getElementById("cfg-roundTime-all") as HTMLInputElement).value || "240", 10) || 240;
      const kitchen = analyzeKitchen(layoutDoc);
      const result = computeAutoScores(selected, PLAYER_TABS.map(() => topRoundTime), kitchen);
      if (!result) {
        detailEl.innerHTML = `<p class="modal-hint err">所选菜谱缺少价格信息，无法推算。</p>`;
        return;
      }
      PLAYER_TABS.forEach((t, ti) => {
        baseStars[ti] = result.stars[ti].slice();
        result.stars[ti].forEach((v, j) => {
          starInput(t, j).value = String(v);
        });
        resetRatio(t);
        const setVal = (key: string, v: number) => {
          (document.getElementById(`cfg-${t}-${key}`) as HTMLInputElement).value = String(v);
        };
        setVal("roundTime", topRoundTime);
        setVal("timeBetweenOrders", ORDER_INTERVAL_SEC[ti]);
        setVal("plateReturnTime", PLATE_RETURN_SEC);
      });
      const rows = result.details
        .map(
          (d) =>
            `<tr><td>${esc(d.name)}</td><td>${esc(d.groupLabel)}</td><td>${d.ingredientCount}</td><td>${
              d.cookingStepCount > 0 ? "✓" : "—"
            }</td><td>${d.fetchSec > 0 ? d.fetchSec.toFixed(1) : "—"}</td><td>${
              d.prepSec > 0 ? d.prepSec.toFixed(1) : "—"
            }</td><td>${d.cookSec > 0 ? d.cookSec.toFixed(1) : "—"}</td><td>${
              d.serveSec > 0 ? d.serveSec.toFixed(1) : "—"
            }</td><td>${d.score}</td><td>${d.timeSec.toFixed(0)}s</td></tr>`
        )
        .join("");
      const modelTag =
        result.model === "kitchen"
          ? `按图定分（设备感知 · 风险×${result.hazardMult.toFixed(2)}）`
          : "通用线性模型（未读取到场景布局）";
      const chips = kitchenChips(kitchen);
      const chipsHtml = chips.length
        ? `<div class="cfg-kitchen-chips">${chips.map((c) => `<span class="cfg-chip">${esc(c)}</span>`).join("")}</div>`
        : "";
      const warns = kitchenWarnings(kitchen, selected);
      const warnsHtml = warns.length
        ? `<div class="cfg-kitchen-warns">${warns.map((w) => `<p class="modal-hint err">⚠ ${esc(w)}</p>`).join("")}</div>`
        : "";
      const paramsHtml = `
        <details class="cfg-params">
          <summary>模型参数（只读）</summary>
          <table class="cfg-ai-table">
            <tbody>${modelParamsSummary()
              .map((p) => `<tr><td>${esc(p.key)}</td><td>${esc(p.value)}</td></tr>`)
              .join("")}</tbody>
          </table>
        </details>`;
      detailEl.innerHTML = `
        <p class="modal-hint ok">已按 ${result.details.length} 道菜谱推算（${esc(modelTag)}）：平均单菜约 ${result.avgTimeSec.toFixed(
        0
      )} 秒 · 平均菜价 ${result.avgPrice.toFixed(0)} 分 · 已修订星级分数（关卡时长 ${topRoundTime} 秒；订单超时未改动）</p>
        ${chipsHtml}
        ${warnsHtml}
        <table class="cfg-ai-table">
          <thead><tr><th>菜谱</th><th>来源</th><th>食材数</th><th>需烹饪</th><th>取材s</th><th>切配s</th><th>烹饪s</th><th>装上s</th><th>菜价</th><th>估时</th></tr></thead>
          <tbody>${rows}</tbody>
        </table>
        ${paramsHtml}`;
    } catch (e) {
      detailEl.innerHTML = `<p class="modal-hint err">${esc((e as Error).message)}</p>`;
    } finally {
      hideBusy();
    }
  });

  document.querySelector("[data-cancel]")?.addEventListener("click", () => { if (canCloseConfig()) closeModal(); });
  document.querySelector("[data-ok]")?.addEventListener("click", async () => {
    const activeTab = document.querySelector<HTMLButtonElement>(".cfg-ltab-btn.active")?.dataset.ltab;
    if (activeTab === "mode" || activeTab === "scripted") return;
    if (scoreSaving) return;
    if (activeTab === "audio") {
      if (!audioSave) {
        setStatus("音频尚未加载完成，请稍候", false);
        return;
      }
      await audioSave(false);
      return;
    }
    const keepScriptedDraft = detail.gameMode === "Campaign" && hasScriptedDraft();
    if (scriptedPane?.dataset.saving === "1") {
      setStatus("正在保存原生序列，请等待读回完成。", false);
      return;
    }
    if (!keepScriptedDraft && !canCloseConfig()) return;
    let configConfirmed = false;
    let infoStarted = false;
    scoreSaving = true;
    if (scriptedPane) scriptedPane.dataset.parentSaving = "1";
    try {
      const build = (t: string): PerPlayerConfig => {
        const getNum = (key: string) =>
          parseInt((document.getElementById(`cfg-${t}-${key}`) as HTMLInputElement).value || "0", 10);
        const getFloat = (key: string) =>
          Number((document.getElementById(`cfg-${t}-${key}`) as HTMLInputElement).value || 0);
        const getScore = (key: string) => detail.gameMode === "Campaign" ? getNum(key) : round5(getNum(key));
        const roundTime = getNum("roundTime");
        return {
          exists: true,
          orderLifeTime: getNum("orderLifeTime"),
          timeBetweenOrders: getNum("timeBetweenOrders"),
          plateReturnTime: getNum("plateReturnTime"),
          roundTime: roundTime > 0 ? Math.max(30, roundTime) : 240,
          survivalTimeMultiplier: getFloat("survivalTimeMultiplier"),
          oneStarScore: getScore("oneStarScore"),
          twoStarScore: getScore("twoStarScore"),
          threeStarScore: getScore("threeStarScore"),
          fourStarScore: getScore("fourStarScore"),
          targetRepairCostMax: detail.configs[PLAYER_TABS.indexOf(t as typeof PLAYER_TABS[number])]?.targetRepairCostMax,
        };
      };
      showBusy("保存关卡配置…");
      const minOrderCount = Number((document.getElementById("cfg-minOrderCount") as HTMLInputElement).value || 2);
      const maxOrderCount = Number((document.getElementById("cfg-maxOrderCount") as HTMLInputElement).value || 5);
      const gridHalfSizeX = Number((document.getElementById("cfg-gridHalfX") as HTMLInputElement).value || 0);
      const gridHalfSizeY = Number((document.getElementById("cfg-gridHalfY") as HTMLInputElement).value || 1);
      const gridHalfSizeZ = Number((document.getElementById("cfg-gridHalfZ") as HTMLInputElement).value || 0);
      // Score requests omit scriptedRecipes so existing sequences do not block Campaign saves.
      // These endpoints remain separate commits: report/read back partial success explicitly.
      const configs: api.LevelConfigUpdateBody = {
        assetPath: detail.levelInfoAssetPath,
        config_1p: build("1p"), config_2p: build("2p"), config_3p: build("3p"), config_4p: build("4p"),
      };
      await api.updateLevelConfig(configs);
      configConfirmed = true;
      const current = await api.fetchLevelDetail(detail.levelInfoAssetPath);
      infoStarted = true;
      await api.updateLevelInfo({
        assetPath: detail.levelInfoAssetPath,
        levelName: current.levelName,
        levelNameZH: current.levelNameZH,
        debugRecipeCount: current.debugRecipeCount,
        disableDynamicParenting: current.disableDynamicParenting,
        updateEnableRespawnBounds: true,
        enableRespawnBounds: (document.getElementById("cfg-enableRespawnBounds") as HTMLInputElement).checked,
        minOrderCount, maxOrderCount, gridHalfSizeX, gridHalfSizeY, gridHalfSizeZ,
        dependencies: current.dependencies,
      });
      const saved = await api.fetchLevelDetail(detail.levelInfoAssetPath);
      for (const [p, key] of (["config_1p", "config_2p", "config_3p", "config_4p"] as const).entries()) {
        const expected = configs[key]!;
        const actual = saved.configs[p];
        for (const field of [...STAR_FIELDS.map(([field]) => field), ...RHYTHM_FIELDS.map(([field]) => field)]) {
          if (!actual || !Number.isFinite(Number(actual[field])) || Math.abs(Number(actual[field]) - Number(expected[field])) > 0.0001) throw new Error(`${p + 1}P ${field} 读回不一致。`);
        }
      }
      if (saved.minOrderCount !== minOrderCount || saved.maxOrderCount !== Math.max(minOrderCount, maxOrderCount)) throw new Error("订单数量读回不一致。");
      const ceilingInput = document.getElementById("cfg-ceilingHeight") as HTMLInputElement | null;
      if (ceilingInput && sceneConfig) {
        const ceilingHeight = Math.max(0, Math.min(10, Number(ceilingInput.value || 2)));
        sceneConfig.onCeilingHeightChange?.(ceilingHeight);
      }
      const headLightInput = document.getElementById("cfg-chefHeadLights") as HTMLInputElement | null;
      if (headLightInput && sceneConfig && !sceneConfig.ceilingReadOnly) {
        sceneConfig.onChefHeadLightsChange?.(headLightInput.checked);
      }
      const headLightRangeInput = document.getElementById("cfg-chefHeadLightRange") as HTMLInputElement | null;
      if (headLightRangeInput && sceneConfig && !sceneConfig.ceilingReadOnly) {
        const r = Math.max(0.01, Math.min(100, Number(headLightRangeInput.value || 10)));
        sceneConfig.onChefHeadLightRangeChange?.(r);
      }
      Object.assign(detail, saved);
      scoreSaving = false;
      if (keepScriptedDraft || hasScriptedDraft()) {
        setStatus("分数与基础配置已保存并读回确认；原生序列草稿已保留，尚未提交。");
        return;
      }
      closeModal();
      setStatus("分数与基础配置已分步保存并读回确认");
      onSaved();
    } catch (e) {
      const stage = configConfirmed
        ? "人数配置已保存；基础配置" + (infoStarted ? "可能已写入" : "尚未提交")
        : "人数配置未得到成功确认；基础配置尚未提交";
      try {
        const actual = await api.fetchLevelDetail(detail.levelInfoAssetPath);
        setStatus(`${stage}。${(e as Error).message} 当前读回：1P 时长 ${actual.configs[0]?.roundTime}，订单 ${actual.minOrderCount}-${actual.maxOrderCount}，重生边界 ${actual.enableRespawnBounds}。表单保留，请核实后重试。`, false);
      } catch (readError) {
        setStatus(`${stage}。${(e as Error).message}；详情读回也失败：${(readError as Error).message}。请先重新加载核实，勿假定全部回滚。`, false);
      }
    } finally {
      scoreSaving = false;
      if (scriptedPane) scriptedPane.dataset.parentSaving = "0";
      hideBusy();
    }
  });
}

// ==================== Audio modal ====================

export interface ThemeSignals {
  /** art theme keys present in the scene (e.g. "wizard", "space", "raft"). */
  themes: Set<string>;
  /** true when a raft/water floor is present. */
  raft: boolean;
  /** "" | "water" | "goo" — inferred death theme. */
  deathTheme: string;
  /** catalog ids of items placed on canvas, for item→audio rule matching. */
  itemIds: Set<string>;
}

interface AudioRec {
  dirIds: Set<string>;
  ambiences: Set<string>;
  bgmId: string;
  deathTheme: string;
}

function detectAudioRecommendations(
  signals: ThemeSignals,
  knowledge: AudioKnowledge
): AudioRec {
  const dirIds = new Set<string>();
  const ambiences = new Set<string>();
  const bgmCandidates: string[] = [];
  let deathTheme = "";

  const active = new Set<string>(signals.themes);
  if (signals.raft) active.add("raft");

  for (const t of knowledge.themes) {
    if (!active.has(t.key)) continue;
    t.directories.forEach((d) => dirIds.add(d));
    t.ambiences.forEach((a) => ambiences.add(a));
    t.bgm.forEach((b) => bgmCandidates.push(b));
    if (t.deathTheme) deathTheme = t.deathTheme;
  }
  if (signals.deathTheme) deathTheme = signals.deathTheme;
  return { dirIds, ambiences, bgmId: bgmCandidates[0] ?? "", deathTheme };
}

/** Expand itemAudioRules for the items present on canvas. */
function detectItemAudioRequirements(
  itemIds: Set<string>,
  knowledge: AudioKnowledge
): {
  hits: { rule: AudioItemRule; itemIds: string[] }[];
  dirIds: Set<string>;
  ambiences: Set<string>;
} {
  const hits: { rule: AudioItemRule; itemIds: string[] }[] = [];
  const dirIds = new Set<string>();
  const ambiences = new Set<string>();
  const themeMap = new Map(knowledge.themes.map((t) => [t.key, t]));
  for (const rule of knowledge.itemAudioRules) {
    const matched = rule.items.filter((id) => itemIds.has(id));
    if (matched.length === 0) continue;
    hits.push({ rule, itemIds: matched });
    if (rule.theme) {
      const t = themeMap.get(rule.theme);
      if (t) {
        t.directories.forEach((d) => dirIds.add(d));
        t.ambiences.forEach((a) => ambiences.add(a));
      }
    }
    if (rule.directories) rule.directories.forEach((d) => dirIds.add(d));
    if (rule.ambiences) rule.ambiences.forEach((a) => ambiences.add(a));
  }
  return { hits, dirIds, ambiences };
}

/** 独立音频弹窗（保留给外部调用）；关卡配置内嵌使用 wireAudioEditor。 */
export async function openAudioModal(
  detail: LevelDetail,
  themeSignals: ThemeSignals,
  onSaved: () => void
): Promise<void> {
  if (!detail.sceneAssetPath) {
    setStatus("该关卡缺少场景路径，无法编辑音频", false);
    return;
  }
  openModal(
    `音频配置 · ${detail.levelName || detail.levelNameZH}`,
    `<div id="au-editor-mount" class="cfg-audio-inner"></div>`,
    `${mCancelBtnHtml()}${mPrimaryBtnHtml("保存")}`
  );
  document.querySelector(".modal-panel")?.classList.add("wide");
  const mount = document.getElementById("au-editor-mount")!;
  const { save } = await wireAudioEditor(mount, detail, themeSignals, onSaved);
  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  document.querySelector("[data-ok]")?.addEventListener("click", () => void save(true));
}

async function wireAudioEditor(
  mount: HTMLElement,
  detail: LevelDetail,
  themeSignals: ThemeSignals,
  onSaved: () => void
): Promise<{ save: (closeOnSave?: boolean) => Promise<void> }> {
  if (!detail.sceneAssetPath) {
    throw new Error("该关卡缺少场景路径，无法编辑音频");
  }
  setStatus("加载音频资源…");

  let music: MusicEntry[];
  let dirs: AudioDirectoryEntry[];
  let ambiances: string[];
  let deaths: DeathEffectEntry[];
  let knowledge: AudioKnowledge;
  let bundleGraph: Map<string, string[]>;
  let exports: AudioExportManifest | null;
  try {
    [music, dirs, ambiances, deaths, knowledge, bundleGraph, exports] = await Promise.all([
      api.fetchMusicCatalog(),
      api.fetchAudioDirectoryCatalog(),
      api.fetchAmbiences(),
      api.fetchDeathEffects(),
      api.fetchAudioKnowledge(),
      api.fetchBundleGraph(),
      api.fetchAudioExports(),
    ]);
  } catch (e) {
    showError(e);
    throw e;
  }

  const sfxById = new Map<string, AudioExportSfxDir>();
  if (exports) {
    for (const d of exports.sfx) sfxById.set(d.id, d);
  }

  const cur = detail.audio;
  const alwaysLoaded = new Set(knowledge.alwaysLoadedBundles);
  const baseBundles = new Set(knowledge.baseBundles);
  const mandatoryIds = new Set(knowledge.mandatoryDirectoryIds);

  const dirById = new Map<string, AudioDirectoryEntry>();
  for (const d of dirs) dirById.set(d.id, d);
  const dirByGuid = new Map<string, AudioDirectoryEntry>();
  for (const d of dirs) dirByGuid.set(d.guid, d);
  const musicByGuid = new Map<string, MusicEntry>();
  for (const m of music) musicByGuid.set(m.guid, m);
  const eventsByDir = new Map<string, DirectoryEvent>();
  for (const e of knowledge.directoryEvents) eventsByDir.set(e.id, e);

  // ---- ambience validity ----
  // 枚举里有 6 个死值（WashingUp/Sizzling 等）不存在于任何 AudioDirectoryData，
  // 选中后运行时 AudioManager.FindEntry 会对空列表取下标直接越界。仅展示/保存有音频资源的 tag。
  const ambValidSet = (knowledge.availableAmbiences || []).length
    ? new Set<string>(knowledge.availableAmbiences!)
    : null;
  const ambUniverse = ambValidSet ? ambiances.filter((a) => ambValidSet.has(a)) : ambiances;
  const droppedAmb = ambValidSet
    ? (cur.ambiences || []).filter((a) => ambiances.includes(a) && !ambValidSet.has(a))
    : [];

  // ---- mutable state ----
  const state = {
    musicGuid: cur.inLevelMusicGuid || "",
    customMusicFile: cur.customMusicFile || "",
    deathGuid: cur.onDeathEffectGuid || "",
    dirGuids: new Set<string>((cur.audioDirectoryGuids || []).filter((g) => dirByGuid.has(g))),
    ambiences: new Set<string>(
      (cur.ambiences || []).filter((a) => ambiances.includes(a) && (!ambValidSet || ambValidSet.has(a)))
    ),
  };

  // ---- custom BGM (data/bgm/) ----
  // setName 从场景路径推导；bridge 不可用（静态托管）时该区整体隐藏。
  const customSetName = levelSetFromScenePath(detail.sceneAssetPath) || "";
  let customFiles: CustomMusicEntry[] = [];
  let customAvailable = false;
  if (customSetName) {
    try {
      customFiles = await api.fetchCustomMusic(customSetName);
      customAvailable = true;
    } catch {
      customAvailable = false;
    }
  }
  const customEntryOf = (fileName: string): CustomMusicEntry | undefined =>
    customFiles.find((f) => f.fileName === fileName);
  const refreshCustomList = async (): Promise<void> => {
    if (!customAvailable) return;
    try {
      customFiles = await api.fetchCustomMusic(customSetName);
    } catch {
      /* keep stale */
    }
    renderCustomList();
    renderCustomState();
  };
  const clearCustomSelection = (): void => {
    state.customMusicFile = "";
    renderCustomState();
    renderCustomList();
  };

  // always force the mandatory directories in
  const mandatoryGuids: string[] = [];
  for (const id of knowledge.mandatoryDirectoryIds) {
    const e = dirById.get(id);
    if (e) mandatoryGuids.push(e.guid);
  }
  const effectiveDirGuids = (): string[] => {
    const out = new Set<string>(mandatoryGuids);
    state.dirGuids.forEach((g) => out.add(g));
    return [...out];
  };

  const rec = detectAudioRecommendations(themeSignals, knowledge);
  const itemReq = detectItemAudioRequirements(themeSignals.itemIds, knowledge);

  // ---- BGM options grouped by theme ----
  const themeOfMusic = new Map<string, string>();
  for (const t of knowledge.themes)
    for (const b of t.bgm) if (!themeOfMusic.has(b)) themeOfMusic.set(b, t.key);
  const themeLabelZh = (k: string): string =>
    ({
      city_sushi: "城市 / 厨房",
      raft: "木筏 / 急流",
      wizard: "魔法学校",
      space: "太空",
      air_balloon: "热气球",
      mine: "矿洞",
      camping: "露营 (DLC5)",
      dlc03_christmas: "圣诞 (DLC3)",
      throne: "王座 (DLC2)",
      circus: "马戏团 (DLC8)",
      dlc08_circus: "马戏团 (DLC8)",
      dlc07_horde: "部落 (DLC7)",
      dlc09_wonderland: "仙境 (DLC9)",
      graveyard: "墓地",
      oc1: "OC1 主题",
      ayce: "AYCE 主题",
    } as Record<string, string>)[k] || k;

  const ambLabelZh = new Map<string, string>(
    (knowledge.ambienceLabels || []).map((a) => [a.name, a.zh])
  );
  const ambZh = (name: string): string => ambLabelZh.get(name) || name;

  const bgmGroups = new Map<string, MusicEntry[]>();
  for (const m of music) {
    const tk = themeOfMusic.get(m.id) || "_other";
    if (!bgmGroups.has(tk)) bgmGroups.set(tk, []);
    bgmGroups.get(tk)!.push(m);
  }
  const bgmGroupKeys = [...bgmGroups.keys()].sort((a, b) => (a === "_other" ? 1 : a < b ? -1 : 1));
  // 当前 BGM 不在曲库时（guid 未匹配）也保留显示，避免静默显示为「(无)」导致误存覆盖
  const bgmInCatalog = musicByGuid.has(state.musicGuid);
  const bgmCurId = cur.inLevelMusicId || state.musicGuid;
  const bgmOptHtml = `<option value="" ${!state.musicGuid ? "selected" : ""}>(无)</option>` +
    (state.musicGuid && !bgmInCatalog
      ? `<option value="${esc(state.musicGuid)}" selected>当前：${esc(bgmCurId)}（不在曲库，保持不变）</option>`
      : "") +
    bgmGroupKeys
      .map((tk) => {
        const label = tk === "_other" ? "其他" : themeLabelZh(tk);
        const opts = bgmGroups
          .get(tk)!
          .map(
            (m) =>
              `<option value="${esc(m.guid)}" ${m.guid === state.musicGuid ? "selected" : ""}>${esc(m.nameZh)}${m.bundleName ? ` (${esc(m.bundleName)})` : ""}</option>`
          )
          .join("");
        return `<optgroup label="${esc(label)}">${opts}</optgroup>`;
      })
      .join("");

  // 自定义 BGM 压缩预设下拉（OGG / WAV 分组，recommended 为默认选中）
  const customPresetHtml = (["ogg", "wav"] as const)
    .map((g) => {
      const label =
        g === "ogg"
          ? "OGG Vorbis（压缩，推荐 BGM 使用）"
          : "WAV（PCM 无压缩，最兼容）";
      const opts = BGM_PRESETS.filter((p) => p.group === g)
        .map(
          (p) =>
            `<option value="${esc(p.key)}"${p.recommended ? " selected" : ""}>${esc(p.label)}</option>`
        )
        .join("");
      return `<optgroup label="${esc(label)}">${opts}</optgroup>`;
    })
    .join("");

  // ---- death options ----
  const deathOptHtml = `<option value="" ${!state.deathGuid ? "selected" : ""}>(无)</option>` +
    deaths
      .map((d) => `<option value="${esc(d.guid)}" ${d.guid === state.deathGuid ? "selected" : ""}>${esc(d.id)}</option>`)
      .join("");

  // ---- legend helper ----
  const legendHtml = (id: string): string => {
    const ev = eventsByDir.get(id);
    if (!ev) return "";
    const tag = ev.eventsZh.length ? `<span class="muted">[${ev.eventsZh.map(esc).join("／")}]</span>` : "";
    const desc = ev.desc ? `<span class="muted">${esc(ev.desc)}</span>` : "";
    return ` ${desc}${tag}`;
  };

  // ---- mandatory dirs (locked) ----
  const mandatoryHtml = mandatoryGuids
    .map((g) => {
      const d = dirByGuid.get(g);
      const id = d?.id || "";
      const hasClips = sfxById.has(id) && (sfxById.get(id)!.clips.length > 0);
      const expandBtn = hasClips
        ? ` <button type="button" class="au-expand-btn" data-au-expand="${esc(id)}" title="试听">▶ 试听</button><div class="au-clips" data-au-clips="${esc(id)}" style="display:none"></div>`
        : "";
      return `<label class="modal-check"><input type="checkbox" checked disabled data-mand value="${esc(g)}"> ${esc(d?.nameZh || id)}${legendHtml(id)}${expandBtn}</label>`;
    })
    .join("");

  // ---- themed dirs grouped ----
  const dirThemeOf = new Map<string, string>();
  for (const t of knowledge.themes) for (const d of t.directories) dirThemeOf.set(d, t.key);
  const nonMandatoryDirs = dirs.filter((d) => !mandatoryIds.has(d.id));
  const dirGroups = new Map<string, AudioDirectoryEntry[]>();
  for (const d of nonMandatoryDirs) {
    const tk = dirThemeOf.get(d.id) || "_other";
    if (!dirGroups.has(tk)) dirGroups.set(tk, []);
    dirGroups.get(tk)!.push(d);
  }
  const dirGroupKeys = [...dirGroups.keys()].sort((a, b) => (a === "_other" ? 1 : a < b ? -1 : 1));
  const isDirRecommended = (id: string) => rec.dirIds.has(id) || itemReq.dirIds.has(id);
  const dirGroupsHtml = dirGroupKeys
    .map((tk) => {
      const label = tk === "_other" ? "其他" : themeLabelZh(tk);
      const items = dirGroups
        .get(tk)!
        .map((d) => {
          const checked = state.dirGuids.has(d.guid) || isDirRecommended(d.id) ? "checked" : "";
          const rec2 = isDirRecommended(d.id) ? `<span class="rec-tag">推荐</span>` : "";
          const hasClips = sfxById.has(d.id) && (sfxById.get(d.id)!.clips.length > 0);
          const expandBtn = hasClips
            ? ` <button type="button" class="au-expand-btn" data-au-expand="${esc(d.id)}" title="试听">▶ 试听</button><div class="au-clips" data-au-clips="${esc(d.id)}" style="display:none"></div>`
            : "";
          return `<label class="modal-check"><input type="checkbox" value="${esc(d.guid)}" data-dir ${checked}> ${esc(d.nameZh)}${rec2} <span class="muted">(${esc(d.bundleName || "?")})</span>${legendHtml(d.id)}${expandBtn}</label>`;
        })
        .join("");
      return `<div class="amb-group"><div class="amb-group-title">${esc(label)}</div>${items}</div>`;
    })
    .join("");

  // ---- ambiences grouped ----
  const ambThemeOf = new Map<string, string>();
  for (const t of knowledge.themes) for (const a of t.ambiences) ambThemeOf.set(a, t.key);
  const ambGroups = new Map<string, string[]>();
  for (const a of ambUniverse) {
    const tk = ambThemeOf.get(a) || "_other";
    if (!ambGroups.has(tk)) ambGroups.set(tk, []);
    ambGroups.get(tk)!.push(a);
  }
  const ambGroupKeys = [...ambGroups.keys()].sort((a, b) => (a === "_other" ? 1 : a < b ? -1 : 1));
  const isAmbRecommended = (a: string) => rec.ambiences.has(a) || itemReq.ambiences.has(a);
  const ambGroupsHtml = ambGroupKeys
    .map((tk) => {
      const label = tk === "_other" ? "其他" : themeLabelZh(tk);
      const items = ambGroups
        .get(tk)!
        .map((a) => {
          const checked = state.ambiences.has(a) || isAmbRecommended(a) ? "checked" : "";
          const rec2 = isAmbRecommended(a) ? `<span class="rec-tag">推荐</span>` : "";
          let playBtn = "";
          if (exports) {
            const ambExp = exports.ambiences.find((x) => x.tag === a);
            if (ambExp && ambExp.found) {
              playBtn = ` <button type="button" class="au-play-btn" data-au-play="ambience" data-au-tag="${esc(a)}" title="试听">▶</button>`;
            } else if (ambExp) {
              playBtn = ` <span class="muted" title="未找到音频">🔇</span>`;
            }
          }
          return `<label class="modal-check"><input type="checkbox" value="${esc(a)}" data-amb ${checked}> ${esc(ambZh(a))}${rec2} <span class="muted">(${esc(a)})</span>${playBtn}</label>`;
        })
        .join("");
      return `<div class="amb-group"><div class="amb-group-title">${esc(label)}</div>${items}</div>`;
    })
    .join("");

  // ---- coverage check: which themed directories / ambiences are MISSING for placed decor ----
  const curDirIdSet = new Set<string>(cur.audioDirectoryIds || []);
  const curAmbSet = new Set<string>(cur.ambiences || []);
  const detectedThemeKeys = new Set<string>(themeSignals.themes);
  if (themeSignals.raft) detectedThemeKeys.add("raft");
  const gaps: { theme: string; missingDirs: string[]; missingAmb: string[] }[] = [];
  for (const t of knowledge.themes) {
    if (!detectedThemeKeys.has(t.key)) continue;
    const missingDirs = (t.directories || []).filter((id) => {
      const e = dirById.get(id);
      return e && !state.dirGuids.has(e.guid) && !curDirIdSet.has(id);
    });
    const missingAmb = (t.ambiences || []).filter((a) => !state.ambiences.has(a) && !curAmbSet.has(a));
    if (missingDirs.length || missingAmb.length)
      gaps.push({ theme: t.key, missingDirs, missingAmb });
  }
  const gapHtml = gaps.length
    ? gaps
        .map(
          (g) =>
            `<div class="amb-group"><div class="amb-group-title">${esc(themeLabelZh(g.theme))}</div>` +
            (g.missingDirs.length
              ? `<div class="dep-warn dep-miss">缺音效集：${g.missingDirs.map((id) => esc(dirById.get(id)?.nameZh || id)).join("、")}</div>`
              : "") +
            (g.missingAmb.length
              ? `<div class="dep-warn dep-miss">缺氛围音：${g.missingAmb.map((a) => esc(ambZh(a))).join("、")}</div>`
              : "") +
            `</div>`
        )
        .join("")
    : `<div class="dep-ok">已覆盖所有已放置装饰的主题音效集与氛围音。</div>`;

  // ---- item audio gaps ----
  const itemGaps: { labelZh: string; itemIds: string[]; missingDirs: string[]; missingAmb: string[] }[] = [];
  for (const { rule, itemIds: hitIds } of itemReq.hits) {
    const missingDirs: string[] = [];
    const missingAmb: string[] = [];
    const resolveDirs = (ids: string[]) => {
      for (const id of ids) {
        const e = dirById.get(id);
        if (e && !state.dirGuids.has(e.guid) && !curDirIdSet.has(id)) missingDirs.push(id);
      }
    };
    if (rule.theme) {
      const t = knowledge.themes.find((t2) => t2.key === rule.theme);
      if (t) {
        resolveDirs(t.directories);
        for (const a of t.ambiences) {
          if (!state.ambiences.has(a) && !curAmbSet.has(a)) missingAmb.push(a);
        }
      }
    }
    if (rule.directories) resolveDirs(rule.directories);
    if (rule.ambiences) {
      for (const a of rule.ambiences) {
        if (!state.ambiences.has(a) && !curAmbSet.has(a)) missingAmb.push(a);
      }
    }
    if (missingDirs.length || missingAmb.length)
      itemGaps.push({ labelZh: rule.labelZh, itemIds: hitIds, missingDirs, missingAmb });
  }
  const allGapsCount = gaps.length + itemGaps.length;
  const itemGapHtml = itemGaps.length
    ? itemGaps
        .map(
          (g) =>
            `<div class="amb-group"><div class="amb-group-title">🔧 ${esc(g.labelZh)} <span class="muted">(${g.itemIds.map(esc).join("、")})</span></div>` +
            (g.missingDirs.length
              ? `<div class="dep-warn dep-miss">缺音效集：${g.missingDirs.map((id) => esc(dirById.get(id)?.nameZh || id)).join("、")}</div>`
              : "") +
            (g.missingAmb.length
              ? `<div class="dep-warn dep-miss">缺氛围音：${g.missingAmb.map((a) => esc(ambZh(a))).join("、")}</div>`
              : "") +
            `</div>`
        )
        .join("")
    : "";

  // ---- render ----
  const detectedThemes = [...themeSignals.themes, ...(themeSignals.raft ? ["raft"] : "")].filter(Boolean);
  const recHint = detectedThemes.length
    ? `检测到主题：${detectedThemes.map((t) => esc(themeLabelZh(t))).join("、")}`
    : "未检测到明显主题（可手动选择）";
  // 已选 BGM 的关卡默认打开「音乐」tab，直接显示当前 BGM
  const defaultTab = state.musicGuid || state.customMusicFile ? "music" : "check";

  mount.innerHTML = `
    <p class="modal-hint">写入场景的 <code>PseudoPrefabManagerStub</code>。保存时会自动打开/保存场景、Reload，并<b>把所选 BGM / 音效集所需 bundle 并入 <code>LevelInfoSO.dependencies</code></b>。Bundle 分析与清理请使用关卡管理 → <b>📦 依赖管理</b>。</p>
    <div class="cfg-tabs">
      <button type="button" class="cfg-tab-btn ${defaultTab === "check" ? "active" : ""}" data-tab="check">🔍 检查</button>
      <button type="button" class="cfg-tab-btn ${defaultTab === "music" ? "active" : ""}" data-tab="music">🎵 音乐 / 特效</button>
      <button type="button" class="cfg-tab-btn" data-tab="mand">📦 强制音效集</button>
      <button type="button" class="cfg-tab-btn" data-tab="dirs">🔊 音效集</button>
      <button type="button" class="cfg-tab-btn" data-tab="amb">🌬️ 氛围音</button>
    </div>

    <!-- === TAB: 检查 === -->
    <div class="au-pane" data-pane="check" ${defaultTab === "check" ? "" : 'style="display:none"'}>
      <div class="modal-actions">${mBtnHtml("✨ 应用主题推荐", "small", { id: "au-apply-rec" })} <span class="muted small">${recHint}</span></div>

      <p class="modal-hint" style="margin-top:8px">覆盖检查${allGapsCount ? ` · <span class="dep-miss">有 ${allGapsCount} 处缺失</span>` : ""} ${linkBtnHtml("添加所有缺失", allGapsCount ? { id: "au-fix-gaps" } : { id: "au-fix-gaps", disabled: "" })}</p>
      <div class="dep-box">${gapHtml || itemGapHtml ? (gapHtml + itemGapHtml) : '<div class="dep-ok">所有主题与物品音频均已覆盖。</div>'}</div>
    </div>

    <!-- === TAB: 音乐 / 特效 === -->
    <div class="au-pane" data-pane="music" ${defaultTab === "music" ? "" : 'style="display:none"'}>
      <div class="audio-grid">
        <label class="m-field">关卡 BGM · 原版曲库 (InLevelMusicSO)<select id="au-music">${bgmOptHtml}</select></label>
        <div id="au-music-warn" class="dep-warn dep-miss" style="display:none"></div>
        <label class="m-field">死亡特效 (OnDeathEffectSO)<select id="au-death">${deathOptHtml}</select>
          <span class="muted small">快捷：${linkBtnHtml("水面", { "data-death-theme": "water" })} / ${linkBtnHtml("黏液", { "data-death-theme": "goo" })}</span>
        </label>
      </div>
      ${customAvailable ? `
      <div class="au-custom-box">
        <div class="mand-heading">🎧 自定义 BGM —— 浏览器端压缩（OGG/WAV），直引 LevelInfoSO.inLevelMusic，随关卡集 info bundle 自动打包；与原版曲库二选一</div>
        <div id="au-custom-state"></div>
        <div class="au-upload-row">
          <input type="file" id="au-custom-file" accept=".mp3,.ogg,.wav,.m4a,.mp4,.aac,.flac,.opus,.aiff,audio/*" />
          <input type="text" id="au-custom-name" class="au-name-input" placeholder="名称（字母数字下划线）" />
          <select id="au-custom-preset">${customPresetHtml}</select>
          ${mBtnHtml("⚙️ 压缩", "small", { id: "au-custom-encode" })}
        </div>
        <div id="au-custom-info" class="muted small"></div>
        <div id="au-custom-result"></div>
        <div class="mand-heading" style="margin-top:10px">已上传（关卡集 data/bgm/，集内共享）</div>
        <div class="modal-scroll au-custom-list" id="au-custom-list"></div>
      </div>` : ""}
    </div>

    <!-- === TAB: 强制音效集 === -->
    <div class="au-pane" data-pane="mand" style="display:none">
      <div class="modal-scroll">
        <div class="mand-heading">强制音效集（5，锁定）—— 全局玩法 / 脚步 / 语音 / 厨房氛围 / UI</div>
        ${mandatoryHtml || '<p class="muted">未找到强制音效集（请检查 audio-knowledge.json 与 common01 目录）</p>'}
      </div>
    </div>

    <!-- === TAB: 音效集 === -->
    <div class="au-pane" data-pane="dirs" style="display:none">
      <div class="modal-scroll">
        <div class="mand-heading">主题音效集 AudioDirectorySOs（叠加在强制 5 之上）</div>
        ${dirGroupsHtml || '<p class="muted">无</p>'}
      </div>
    </div>

    <!-- === TAB: 氛围音 === -->
    <div class="au-pane" data-pane="amb" style="display:none">
      <p class="modal-hint">氛围音 InLevelAmbiences</p>
      ${droppedAmb.length ? `<div class="dep-warn dep-miss">已移除 ${droppedAmb.length} 个无音频资源的无效氛围音（运行时会导致崩溃）：${droppedAmb.map((a) => esc(ambZh(a))).join("、")}，保存后生效。</div>` : ""}
      <div class="modal-scroll">${ambGroupsHtml || '<p class="muted">无</p>'}</div>
    </div>

    ${exports ? "" : `<div class="dep-warn dep-miss" style="margin-top:10px">🎧 原版曲库/音效试听不可用：尚未导出音频数据。请在 Unity Editor 的 Bridge 窗口（菜单 Layout Editor → Open Bridge）点击「导出音频依赖」，完成后刷新页面即可试听。自定义 BGM 的上传与试听不受影响。</div>`}
    <div class="au-player ${exports ? "" : "au-player-hidden"}" id="au-player">
      <button type="button" class="au-play-btn" id="au-player-btn" title="播放/暂停">▶</button>
      <span class="au-player-label" id="au-player-label"></span>
      <span class="au-player-time" id="au-player-time">--:-- / --:--</span>
      <input type="range" class="au-player-progress" id="au-player-progress" min="0" max="100" value="0" step="0.1" />
    </div>
    `;

  // ---- tab switching ----
  document.querySelectorAll<HTMLButtonElement>(".cfg-tab-btn").forEach((btn) =>
    btn.addEventListener("click", () => {
      document.querySelectorAll(".cfg-tab-btn").forEach((b) => b.classList.toggle("active", b === btn));
      document.querySelectorAll<HTMLElement>(".au-pane").forEach((p) => {
        p.style.display = p.dataset.pane === btn.dataset.tab ? "" : "none";
      });
    })
  );

  // ---- helpers to refresh derived UI ----
  const musicBundleMissing = (): string | null => {
    const m = musicByGuid.get(state.musicGuid);
    if (!m || !m.bundleName) return null;
    if (alwaysLoaded.has(m.bundleName) || baseBundles.has(m.bundleName)) return null;
    // accurate check: is the BGM's bundle reachable from the declared dependencies?
    const loaded = api.bundleClosure(bundleGraph, detail.dependencies || []);
    if (loaded.has(m.bundleName)) return null;
    return m.bundleName;
  };
  const refreshMusicWarn = (): void => {
    const el = document.getElementById("au-music-warn");
    if (!el) return;
    const missing = musicBundleMissing();
    if (missing) {
      el.style.display = "";
      el.innerHTML = `⚠️ 该 BGM 需要 <b>${esc(missing)}</b>，当前 dependencies 未包含——保存时会自动加入。`;
    } else {
      el.style.display = "none";
    }
  };

  // ---- wire events ----
  document.getElementById("au-music")?.addEventListener("change", (e) => {
    state.musicGuid = (e.target as HTMLSelectElement).value;
    if (state.musicGuid && state.customMusicFile) {
      state.customMusicFile = "";
      renderCustomState();
      renderCustomList();
    }
    refreshMusicWarn();
  });
  document.getElementById("au-death")?.addEventListener("change", (e) => {
    state.deathGuid = (e.target as HTMLSelectElement).value;
  });
  document.querySelectorAll<HTMLInputElement>("[data-dir]").forEach((el) =>
    el.addEventListener("change", () => {
      if (el.checked) state.dirGuids.add(el.value);
      else state.dirGuids.delete(el.value);
    })
  );
  document.querySelectorAll<HTMLInputElement>("[data-amb]").forEach((el) =>
    el.addEventListener("change", () => {
      if (el.checked) state.ambiences.add(el.value);
      else state.ambiences.delete(el.value);
    })
  );

  // death theme quick buttons
  document.querySelectorAll<HTMLButtonElement>("[data-death-theme]").forEach((btn) => {
    btn.addEventListener("click", () => {
      const themeKey = btn.dataset.deathTheme || "";
      const dt = knowledge.deathThemes.find((t) => t.key === themeKey);
      if (!dt) return;
      const hit = [...deaths].find((d) => d.id.includes(dt.effectIdHint));
      if (hit) {
        state.deathGuid = hit.guid;
        const sel = document.getElementById("au-death") as HTMLSelectElement | null;
        if (sel) sel.value = hit.guid;
        setStatus(`已选死亡特效：${hit.id}`);
      }
    });
  });

  // apply recommendations
  document.getElementById("au-apply-rec")?.addEventListener("click", () => {
    rec.dirIds.forEach((id) => {
      const e = dirById.get(id);
      if (e) {
        state.dirGuids.add(e.guid);
        const cb = document.querySelector<HTMLInputElement>(`[data-dir][value="${e.guid}"]`);
        if (cb) cb.checked = true;
      }
    });
    rec.ambiences.forEach((a) => {
      if (ambUniverse.includes(a)) {
        state.ambiences.add(a);
        const cb = document.querySelector<HTMLInputElement>(`[data-amb][value="${a}"]`);
        if (cb) cb.checked = true;
      }
    });
    if (!state.musicGuid && rec.bgmId) {
      const m = music.find((x) => x.id === rec.bgmId);
      if (m) {
        state.musicGuid = m.guid;
        const sel = document.getElementById("au-music") as HTMLSelectElement | null;
        if (sel) sel.value = m.guid;
        refreshMusicWarn();
      }
    }
    if (rec.deathTheme) {
      const dt = knowledge.deathThemes.find((t) => t.key === rec.deathTheme);
      if (dt) {
        const hit = [...deaths].find((d) => d.id.includes(dt.effectIdHint));
        if (hit) {
          state.deathGuid = hit.guid;
          const sel = document.getElementById("au-death") as HTMLSelectElement | null;
          if (sel) sel.value = hit.guid;
        }
      }
    }
    setStatus("已套用主题推荐（可继续手动调整）");
  });

  // fix all detected coverage gaps (theme + item gaps)
  document.getElementById("au-fix-gaps")?.addEventListener("click", () => {
    let n = 0;
    const fixDir = (id: string) => {
      const e = dirById.get(id);
      if (!e) return false;
      state.dirGuids.add(e.guid);
      const cb = document.querySelector<HTMLInputElement>(`[data-dir][value="${e.guid}"]`);
      if (cb) cb.checked = true;
      return true;
    };
    const fixAmb = (a: string) => {
      if (!ambUniverse.includes(a)) return false;
      state.ambiences.add(a);
      const cb = document.querySelector<HTMLInputElement>(`[data-amb][value="${a}"]`);
      if (cb) cb.checked = true;
      return true;
    };
    for (const g of gaps) {
      for (const id of g.missingDirs) if (fixDir(id)) n++;
      for (const a of g.missingAmb) if (fixAmb(a)) n++;
    }
    for (const g of itemGaps) {
      for (const id of g.missingDirs) if (fixDir(id)) n++;
      for (const a of g.missingAmb) if (fixAmb(a)) n++;
    }
    setStatus(n ? `已补齐 ${n} 项缺失音效集/氛围音` : "无缺失需要补齐");
  });

  refreshMusicWarn();

  // ---- Audio player（原版曲库试听 + 自定义 BGM 预览共用） ----
  let customBlobUrl: string | null = null;
  const playerEl = document.getElementById("au-player")!;
    const audio = document.createElement("audio");
    audio.preload = "auto";
    audio.style.display = "none";
    playerEl.appendChild(audio); // 挂在弹窗内，随弹窗一起销毁
    // 弹窗关闭（取消/保存/点背景/程序关闭）时停止播放并释放
    const disposeAudio = (): void => {
      try {
        audio.pause();
        audio.removeAttribute("src");
        audio.load();
      } catch {
        /* ignore */
      }
      audio.remove();
      if (customBlobUrl) {
        try { URL.revokeObjectURL(customBlobUrl); } catch { /* ignore */ }
        customBlobUrl = null;
      }
    };
    const modalRoot = document.getElementById("modal-root");
    if (modalRoot) {
      const observer = new MutationObserver(() => {
        if (!modalRoot.hasChildNodes()) {
          observer.disconnect();
          disposeAudio();
        }
      });
      observer.observe(modalRoot, { childList: true });
    }
    const playerBtn = document.getElementById("au-player-btn") as HTMLButtonElement;
    const playerLabel = document.getElementById("au-player-label")!;
    const playerTime = document.getElementById("au-player-time")!;
    const playerProgress = document.getElementById("au-player-progress") as HTMLInputElement;
    let currentPlaying: string | null = null;

    function formatTime(s: number): string {
      if (!isFinite(s) || s < 0) return "--:--";
      const m = Math.floor(s / 60);
      const sec = Math.floor(s % 60);
      return `${m}:${sec.toString().padStart(2, "0")}`;
    }

    function showPlayer(label: string) {
      playerEl.classList.remove("au-player-hidden");
      playerLabel.textContent = label;
      playerTime.textContent = "--:-- / --:--";
      playerProgress.value = "0";
    }

    let pendingPlayResolve: (() => void) | null = null;

    audio.addEventListener("canplay", () => {
      if (pendingPlayResolve) {
        pendingPlayResolve();
        pendingPlayResolve = null;
      }
    });

    audio.addEventListener("error", () => {
      var code = audio.error ? audio.error.code : -1;
      var msg = code === 4 ? "音频格式不支持" : code === 3 ? "音频解码失败" : code === 2 ? "网络错误" : "加载失败";
      setStatus("音频 " + msg + " (code: " + code + ")", false);
      playerBtn.textContent = "▶";
      currentPlaying = null;
      pendingPlayResolve = null;
    });

    function playUrl(url: string, label: string, key: string) {
      if (currentPlaying === key) {
        if (audio.paused) {
          audio.play().catch(function(e) { setStatus("播放失败: " + e.message, false); });
          playerBtn.textContent = "⏸";
        } else {
          audio.pause();
          playerBtn.textContent = "▶";
        }
        return;
      }
      audio.src = "";
      audio.load();
      currentPlaying = key;
      showPlayer(label);
      playerBtn.textContent = "⏸";
      pendingPlayResolve = null;
      audio.src = url;
      audio.load();
      var playPromise = audio.play();
      if (playPromise !== undefined) {
        playPromise.catch(function() {
          setStatus("自动播放被阻止，请再次点击播放", false);
        });
      }
    }

    audio.addEventListener("timeupdate", () => {
      if (!audio.duration || !isFinite(audio.duration)) return;
      const pct = (audio.currentTime / audio.duration) * 100;
      playerProgress.value = String(Math.min(pct, 100));
      playerTime.textContent = `${formatTime(audio.currentTime)} / ${formatTime(audio.duration)}`;
    });

    audio.addEventListener("ended", () => {
      playerBtn.textContent = "▶";
      currentPlaying = null;
    });

    audio.addEventListener("loadedmetadata", () => {
      playerTime.textContent = `0:00 / ${formatTime(audio.duration)}`;
    });

    playerBtn.addEventListener("click", () => {
      if (!audio.src && !currentPlaying) return;
      if (audio.paused) {
        audio.play().catch(() => {});
        playerBtn.textContent = "⏸";
      } else {
        audio.pause();
        playerBtn.textContent = "▶";
      }
    });

    playerProgress.addEventListener("input", () => {
      if (!audio.duration || !isFinite(audio.duration)) return;
      const t = (Number(playerProgress.value) / 100) * audio.duration;
      audio.currentTime = t;
    });

  // ---- Custom BGM section（上传 / 压缩 / 试听 / 应用 / 删除） ----
  const sanitizeBgmName = (raw: string): string => {
    const base = raw.replace(/\.[^.]+$/, "").replace(/[^0-9A-Za-z_]/g, "");
    return (base || "bgm").slice(0, 60);
  };
  const presetOf = (key: string): BgmPreset =>
    BGM_PRESETS.find((p) => p.key === key) || BGM_PRESETS[0];
  let customDecoded: AudioBuffer | null = null;
  let customSourceFile: File | null = null;

  const renderCustomState = (): void => {
    const el = document.getElementById("au-custom-state");
    if (!el) return;
    if (state.customMusicFile) {
      const e = customEntryOf(state.customMusicFile);
      const sec = e ? e.lengthSec : cur.customMusicSec || 0;
      el.innerHTML = `<div class="dep-ok">当前使用自定义 BGM：<b>${esc(state.customMusicFile)}</b>（${formatDuration(sec)}）
        <button type="button" class="au-play-btn small" data-custom-play-self title="试听">▶</button>
        ${linkBtnHtml("取消使用", { "data-custom-clear": "" })}</div>`;
      el.querySelector("[data-custom-play-self]")?.addEventListener("click", () => {
        playUrl(
          api.getCustomMusicStreamUrl(customSetName, state.customMusicFile),
          state.customMusicFile,
          `custom:${state.customMusicFile}`
        );
      });
      el.querySelector("[data-custom-clear]")?.addEventListener("click", () => {
        clearCustomSelection();
        setStatus("已取消自定义 BGM（保存后生效）");
      });
    } else if (state.musicGuid) {
      el.innerHTML = `<div class="muted small">当前使用原版曲库 BGM（在上方选择框修改）。</div>`;
    } else {
      el.innerHTML = `<div class="muted small">当前未设置关卡 BGM。</div>`;
    }
  };

  const renderCustomList = (): void => {
    const el = document.getElementById("au-custom-list");
    if (!el) return;
    if (!customFiles.length) {
      el.innerHTML = `<p class="muted">尚未上传自定义 BGM。选择音频文件 → 选压缩档位 → 压缩 → 试听 → 上传。</p>`;
      return;
    }
    el.innerHTML = customFiles
      .map((f) => {
        const active = f.fileName === state.customMusicFile;
        return `<div class="au-custom-row${active ? " au-custom-row-active" : ""}">
          <button type="button" class="au-play-btn small" data-cplay="${esc(f.fileName)}" title="试听">▶</button>
          <span class="au-custom-name">${esc(f.fileName)}</span>
          <span class="muted small">${formatDuration(f.lengthSec)} · ${formatBytes(f.sizeBytes)}</span>
          ${f.used ? '<span class="rec-tag">已引用</span>' : ""}
          ${mBtnHtml(active ? "✔ 使用中" : "应用", "small", { "data-capply": esc(f.fileName) }, active ? "" : "primary")}
          ${mBtnHtml("🗑", "small", { "data-cdel": esc(f.fileName), title: "删除" })}
        </div>`;
      })
      .join("");
    el.querySelectorAll<HTMLButtonElement>("[data-cplay]").forEach((b) =>
      b.addEventListener("click", () => {
        const fn = b.dataset.cplay!;
        playUrl(api.getCustomMusicStreamUrl(customSetName, fn), fn, `custom:${fn}`);
      })
    );
    el.querySelectorAll<HTMLButtonElement>("[data-capply]").forEach((b) =>
      b.addEventListener("click", () => {
        const fn = b.dataset.capply!;
        state.customMusicFile = fn;
        state.musicGuid = "";
        const sel = document.getElementById("au-music") as HTMLSelectElement | null;
        if (sel) sel.value = "";
        refreshMusicWarn();
        renderCustomState();
        renderCustomList();
        setStatus(`已选自定义 BGM：${fn}（保存后写入关卡）`);
      })
    );
    el.querySelectorAll<HTMLButtonElement>("[data-cdel]").forEach((b) =>
      b.addEventListener("click", async () => {
        const fn = b.dataset.cdel!;
        if (!confirm(`删除自定义 BGM「${fn}」？不可恢复。`)) return;
        try {
          await api.deleteCustomMusic(customSetName, fn);
          setStatus(`已删除 ${fn}`);
          if (state.customMusicFile === fn) clearCustomSelection();
          await refreshCustomList();
        } catch (e) {
          setStatus((e as Error).message, false);
        }
      })
    );
  };

  document.getElementById("au-custom-file")?.addEventListener("change", async (e) => {
    const input = e.target as HTMLInputElement;
    const file = input.files && input.files[0];
    customDecoded = null;
    customSourceFile = file || null;
    const info = document.getElementById("au-custom-info");
    const result = document.getElementById("au-custom-result");
    if (result) result.innerHTML = "";
    if (!file) {
      if (info) info.textContent = "";
      return;
    }
    const nameInput = document.getElementById("au-custom-name") as HTMLInputElement | null;
    if (nameInput && !nameInput.value) nameInput.value = sanitizeBgmName(file.name);
    if (info) info.innerHTML = `解码 ${esc(file.name)}（${formatBytes(file.size)}）…`;
    try {
      customDecoded = await decodeAudioFile(file);
      const preset = presetOf(
        (document.getElementById("au-custom-preset") as HTMLSelectElement | null)?.value || ""
      );
      const est = estimateSizeBytes(preset, customDecoded.duration);
      const durWarn =
        customDecoded.duration > BGM_WARN_SECONDS
          ? ` <span class="dep-miss">⚠ 时长超过 8 分钟，建议先裁剪</span>`
          : "";
      const sizeWarn =
        est > BGM_MAX_BYTES ? ` <span class="dep-miss">⚠ 预计超出 20MB 上限</span>` : "";
      if (info)
        info.innerHTML = `${esc(file.name)} · ${formatBytes(file.size)} · 时长 ${formatDuration(customDecoded.duration)} → 预计压缩后 ${formatBytes(est)}${durWarn}${sizeWarn}`;
    } catch (err) {
      customDecoded = null;
      if (info)
        info.innerHTML = `<span class="dep-miss">解码失败：${esc((err as Error).message || "浏览器不支持该格式")}</span>`;
    }
  });

  document.getElementById("au-custom-encode")?.addEventListener("click", async () => {
    if (!customDecoded || !customSourceFile) {
      setStatus("请先选择可解码的音频文件", false);
      return;
    }
    const preset = presetOf(
      (document.getElementById("au-custom-preset") as HTMLSelectElement | null)?.value || ""
    );
    const nameInput = document.getElementById("au-custom-name") as HTMLInputElement | null;
    const baseName = sanitizeBgmName(nameInput && nameInput.value ? nameInput.value : customSourceFile.name);
    if (nameInput) nameInput.value = baseName;
    const outName = baseName + (preset.format === "wav" ? ".wav" : ".ogg");
    const result = document.getElementById("au-custom-result");
    if (!result) return;
    showBusy(`压缩 ${outName}（${preset.format.toUpperCase()}）…`);
    try {
      const blob = await encodeBgm(customDecoded, preset);
      hideBusy();
      if (customBlobUrl) URL.revokeObjectURL(customBlobUrl);
      customBlobUrl = URL.createObjectURL(blob);
      const ratio = customSourceFile.size > 0 ? Math.round((blob.size / customSourceFile.size) * 100) : 100;
      result.innerHTML = `
        <div class="dep-ok">✅ ${esc(outName)} · ${formatBytes(customSourceFile.size)} → <b>${formatBytes(blob.size)}</b>（${ratio}%）</div>
        <div class="modal-actions">
          ${mBtnHtml("▶ 试听压缩结果", "small", { id: "au-custom-preview" })}
          ${mBtnHtml("⬆ 上传并应用", "small", { id: "au-custom-upload" }, "primary")}
        </div>`;
      document.getElementById("au-custom-preview")?.addEventListener("click", () => {
        if (customBlobUrl) playUrl(customBlobUrl, `${outName}（本地预览）`, `local:${outName}`);
      });
      document.getElementById("au-custom-upload")?.addEventListener("click", async () => {
        showBusy(`上传 ${outName}…`);
        try {
          const res = await api.uploadCustomMusic(customSetName, outName, blob);
          setStatus(`已上传自定义 BGM：${res.fileName}（${formatDuration(res.lengthSec)}）`);
          state.customMusicFile = res.fileName;
          state.musicGuid = "";
          const sel = document.getElementById("au-music") as HTMLSelectElement | null;
          if (sel) sel.value = "";
          refreshMusicWarn();
          await refreshCustomList();
          result.innerHTML = `<div class="dep-ok">已上传并应用：${esc(res.fileName)}（保存音频配置后写入关卡）</div>`;
        } catch (e) {
          setStatus((e as Error).message, false);
        } finally {
          hideBusy();
        }
      });
    } catch (e) {
      hideBusy();
      setStatus("压缩失败：" + (e as Error).message, false);
    }
  });

  renderCustomState();
  renderCustomList();

  // ---- exports-only wiring（原版曲库/音效试听依赖 exports/audio（/api/audio/*）） ----
  if (exports) {
    const bgmByGuid = new Map<string, string>();
    for (const b of exports.bgm) bgmByGuid.set(b.guid, b.filename);
    const ambByTag = new Map<string, string>();
    for (const a of exports.ambiences) if (a.found && a.filename) ambByTag.set(a.tag, a.filename);

    // ---- BGM play button ----
    // ---- BGM auto-play on selection change ----
    let lastAutoPlayedGuid = state.musicGuid;
    function tryPlayBgm() {
      const guid = state.musicGuid;
      if (!guid || guid === lastAutoPlayedGuid) return;
      lastAutoPlayedGuid = guid;
      const m = musicByGuid.get(guid);
      const filename = bgmByGuid.get(guid);
      if (!filename || !m) return;
      playUrl(api.getAudioStreamUrl(filename), m.nameZh, `bgm:${guid}`);
    }
    document.getElementById("au-music")?.addEventListener("change", () => tryPlayBgm());

    // Auto-play when switching to music tab
    document.querySelector<HTMLButtonElement>('[data-tab="music"]')?.addEventListener("click", () => {
      setTimeout(() => tryPlayBgm(), 0);
    });

    // ---- SFX expand/collapse ----
    document.querySelectorAll<HTMLElement>("[data-au-expand]").forEach((btn) => {
      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        const id = btn.dataset.auExpand!;
        const container = document.querySelector<HTMLElement>(`[data-au-clips="${id}"]`);
        if (!container) return;
        const sfx = sfxById.get(id);
        if (!sfx) return;

        const isOpen = container.style.display !== "none";
        if (isOpen) {
          container.style.display = "none";
          btn.textContent = "▶ 试听";
          return;
        }

        if (!container.innerHTML) {
          const typeLabel: Record<string, string> = {
            oneshot: "单次",
            looping: "循环",
            looping_start: "开始",
            looping_end: "结尾",
          };
          container.innerHTML = sfx.clips
            .map(
              (c) =>
                `<span class="au-clip-row"><span class="muted">[${typeLabel[c.type] || c.type}]</span> ${esc(c.tag)} <button type="button" class="au-play-btn small" data-au-play="sfx" data-au-path="${esc(c.filename)}" title="试听">▶</button></span>`
            )
            .join("");
          // wire newly created play buttons
          container.querySelectorAll<HTMLElement>("[data-au-play=\"sfx\"]").forEach((pb) => {
            pb.addEventListener("click", (ev) => {
              ev.stopPropagation();
              const path = pb.dataset.auPath!;
              playUrl(api.getAudioStreamUrl(path), path.split("/").pop() || path, `sfx:${path}`);
            });
          });
        }
        container.style.display = "";
        btn.textContent = "▲ 收起";
      });
    });

    // ---- Ambience play buttons ----
    document.querySelectorAll<HTMLElement>("[data-au-play=\"ambience\"]").forEach((btn) => {
      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        const tag = btn.dataset.auTag!;
        const filename = ambByTag.get(tag);
        if (!filename) { setStatus(`未找到 ${tag} 的音频`, false); return; }
        const label = ambZh(tag);
        playUrl(api.getAudioStreamUrl(filename), label, `ambience:${tag}`);
      });
    });
  }

  const save = async (closeOnSave = true): Promise<void> => {
    try {
      const ambiences = [...state.ambiences];
      const audioDirectoryGuids = effectiveDirGuids();

      showBusy("保存音频配置（打开并保存场景）…");
      await api.updateLevelAudio({
        sceneAssetPath: detail.sceneAssetPath,
        inLevelMusicGuid: state.musicGuid,
        customMusicFile: state.customMusicFile,
        ambiences,
        audioDirectoryGuids,
        onDeathEffectGuid: state.deathGuid,
      });
      if (closeOnSave) closeModal();
      setStatus("音频配置已保存（已 reload，所需 bundle 已自动补齐）");
      onSaved();
    } catch (e) {
      setStatus((e as Error).message, false);
    } finally {
      hideBusy();
    }
  };
  return { save };
}
