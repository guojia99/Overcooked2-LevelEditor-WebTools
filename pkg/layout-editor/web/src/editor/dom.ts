import { navHtml } from "../nav";
import { migrateLegacyUrl, parseRoute, type ParsedRoute } from "../route";
import { S } from "./state";

migrateLegacyUrl();
const _route = parseRoute();

/** 当前路由解析结果（模块加载时按 URL 计算一次；带 id 的页面从这里读取目标）。 */
export const ROUTE: ParsedRoute = _route;

/** 布局视图路由标记（由 URL pathname 决定，模块加载时计算）。 */
export const MANAGE_ACTIVE = _route.page === "manage";
export const DEPENDENCIES_ACTIVE = _route.page === "dependencies";
export const ASSIGNMENT_ACTIVE = _route.page === "assignment";
export const CUSTOM_RECIPES_ACTIVE = _route.page === "custom-recipes";
export const CUSTOM_CONTENT_ACTIVE = _route.page === "custom-content";
export const BURGER_MAKER_ACTIVE = _route.page === "burger-maker";
export const FILLING_MAKER_ACTIVE = _route.page === "filling-maker";
export const SANDWICH_MAKER_ACTIVE = _route.page === "sandwich-maker";
export const GUIDE_ACTIVE = _route.page === "guide";
export const GUIDE_PAGE_ID = _route.guidePageId;

/** 全部 DOM 引用（buildLayoutDom 在布局视图填充；各模块禁止顶层访问 DOM，只在函数体内使用）。
 *  与拆分前 `document.getElementById(...) as HTMLCanvasElement` 等价：视为非空，直接使用。 */
export const dom = {
  app: null as unknown as HTMLElement,
  sceneSelect: null as unknown as HTMLSelectElement,
  paletteCats: null as unknown as HTMLElement,
  canvas: null as unknown as HTMLCanvasElement,
  ctx: null as unknown as CanvasRenderingContext2D,
  /** 3D 视口画布（与 #canvas 同容器叠放，由 viewMode 决定谁可见）。 */
  canvas3d: null as unknown as HTMLCanvasElement,
  detailEl: null as unknown as HTMLElement,
  ctxMenuEl: null as unknown as HTMLElement,
  /** 装饰物右键时的画布右上角缩略图。 */
  decorCtxPreviewEl: null as unknown as HTMLElement,
  pickTipEl: null as unknown as HTMLElement,
  animPickBar: null as unknown as HTMLElement,
  floorBar: null as unknown as HTMLElement,
  /** 底部「动画与联动编排台」停靠面板与其内容容器（非模态，取代旧全屏弹窗）。 */
  animDock: null as unknown as HTMLElement,
  animDockBody: null as unknown as HTMLElement,
};

/** 布局视图的完整 DOM 模板 + 元素引用填充（仅 layout 视图调用；manage/custom-recipes 返回空）。 */
export function buildLayoutDom(): void {
  dom.app = document.getElementById("app")!;
  if (MANAGE_ACTIVE || DEPENDENCIES_ACTIVE || ASSIGNMENT_ACTIVE || CUSTOM_RECIPES_ACTIVE || CUSTOM_CONTENT_ACTIVE || BURGER_MAKER_ACTIVE || FILLING_MAKER_ACTIVE || SANDWICH_MAKER_ACTIVE || GUIDE_ACTIVE) return;
  document.body.classList.remove("manage-bg");
  dom.app.innerHTML = `
  ${navHtml("layout")}
  <div class="toolbar">
    <div class="toolbar-row">
      <div class="toolbar-write-group" role="group" aria-label="场景写回">
        <button type="button" id="btn-reload" class="toolbar-btn-ghost" title="重新加载当前场景">🔄 重新加载</button>
        <button type="button" id="btn-save" class="toolbar-btn-save-full" title="全量写回：物品、地板、背景、装饰、动画与场景参数">💾 写回 Unity</button>
        <button type="button" id="btn-save-items" class="toolbar-btn-save-scope" title="仅写回核心物品（不修改地板、背景、装饰）">🎯 仅核心物品</button>
      </div>
      <span class="toolbar-sep"></span>
      <button id="btn-recipes" type="button" title="查看所有可用菜谱">📖 菜谱</button>
      <button id="btn-utensils" type="button" title="查看所有锅具参数，一键同步给相同锅具">🍳 锅具管理</button>
      <button id="btn-counters" type="button" title="按桌台类型统一皮肤（如木纹·中秋），也可单独修改">🪵 桌台管理</button>
      <button id="btn-level-config" type="button" title="关卡模式、分数、环境、分 P、音频与截图">📊 关卡配置</button>
      <button id="btn-horde-editor" type="button" title="独立编辑 Horde 的全部人数、波次、菜谱与门队列">Horde 编辑器</button>
      <button id="btn-camera-light" type="button" title="修改游戏相机背景色、FOV 与出发点位置">🎥 相机</button>
      <button id="btn-tools-history" type="button" title="关卡工具、工作量推测与最近 15 次写回历史">🧰 工具与历史</button>
      <button id="btn-web-assets-export" type="button" title="导出音频 / 桌台图标与 3D / 装饰双视图与高清详情 / 菜谱与食材原图到 exports/（Web 前端经后端接口读取）">🌐 导出web预览资源依赖</button>
      <button id="btn-part-level" type="button" class="hidden" title="分 P 管理：阶段 / 退场去向 / 转场节奏与清理">🔀 分P管理</button>
    </div>
    <div class="part-bar hidden" id="part-bar"></div>
    <div class="toolbar-row">
      <div class="layer-tabs" id="layer-tabs">
        <button type="button" data-layer="decor" class="layer-tab">🎀 装饰层</button>
        <button type="button" data-layer="items" class="layer-tab active">📦 核心层</button>
        <button type="button" data-layer="floor" class="layer-tab">🗺️ 地板层</button>
        <button type="button" data-layer="background" class="layer-tab">🌊 背景层</button>
        <button type="button" data-layer="anim" class="layer-tab">🎬 动画层</button>
        <button type="button" data-layer="lights" class="layer-tab">💡 灯光层</button>
      </div>
      <span class="toolbar-sep"></span>
      <div class="view-tabs" id="view-tabs" title="2D 俯视平面 / 3D 立体视口（共享同一份数据，随时切换）">
        <button type="button" data-view="2d" class="view-tab${S.viewMode === "2d" ? " active" : ""}">🗺️ 2D 平面</button>
        <button type="button" data-view="3d" class="view-tab${S.viewMode === "3d" ? " active" : ""}">🧊 3D 立体</button>
      </div>
      <button type="button" id="btn-y-drag" class="view3d-only${S.yAxisDrag ? " active" : ""}" title="开启后在 3D 里拖动 = 沿 Y 轴升降（XZ 锁死，避免误拖）；关闭则沿地面平移">⬆ Y 轴</button>
      <button type="button" id="btn-rot-gizmo" class="view3d-only${S.rotGizmo ? " active" : ""}" title="选中物件时显示旋转环（红=X 轴倾斜 / 绿=Y 轴朝向 / 蓝=Z 轴侧倾），拖拽旋转，Shift 吸附 15°">⟳ 旋转</button>
      <label class="toolbar-check view3d-only" title="3D 地板板厚。真实 0.4 = 与 Unity 烘焙的 Col_Floor 碰撞体完全一致；自适应 = 贴着下层收缩，台地更清晰；薄片 = 最接近 2D 平面观感">🧱 板厚
        <select id="floor-slab-mode">
          <option value="real">真实 0.4</option>
          <option value="auto">自适应</option>
          <option value="thin">薄片</option>
        </select>
      </label>
      <button type="button" id="btn-fit-3d" class="view3d-only" title="把整关框进视野">🎯 居中</button>
      <span class="toolbar-sep"></span>
      <div class="vis-wrap">
        <button type="button" id="btn-visibility" title="控制当前层显示哪些类别的内容">👁 图层显示</button>
        <div id="vis-popover" class="vis-popover hidden">
          <div class="vis-title">当前层显示：</div>
          <label><input type="checkbox" data-vcat="items" checked /> 🎯 核心物品</label>
          <label><input type="checkbox" data-vcat="decor" checked /> 🎀 装饰</label>
          <label><input type="checkbox" data-vcat="floors" checked /> 🗺️ 地板</label>
          <label><input type="checkbox" data-vcat="background" checked /> 🌊 背景 / 水面</label>
          <div class="vis-note">关闭的类别将不显示、也不可点选（仅影响当前层）</div>
        </div>
      </div>
      <div class="grid-align-wrap">
        <button type="button" id="btn-grid-align" title="一键把当前层全部物件对齐到最近的格子、填满整格（如 1×1 中心落 6.00/-1.20 整格点而非 6.60/-1.80 半格位；可 Ctrl+Z 撤回）">🧭 一键对齐</button>
      </div>
      <div class="vis-wrap config-wrap">
        <button type="button" id="btn-view-config" title="吸附、网格、桌台皮肤、相机视野、场景灯光、坐标系、重叠、自动中间产物与 Unity 实时画面">显示配置</button>
        <div id="view-config-popover" class="vis-popover view-config-popover hidden">
          <label title="距半格网格 0.1 内自动吸附到网格，其余位置按所选精度自由摆放"><input type="checkbox" id="snap-grid" checked /> 🧲 吸附格子</label>
          <label><input type="checkbox" id="show-grid" checked /> 👁 显示网格</label>
          <label title="画布桌台按所选皮肤材质主色着色（默认皮肤保持原配色；需先运行 Unity 菜单提取材质球）"><input type="checkbox" id="counter-skin-paint" /> 🎨 桌台皮肤</label>
          <label title="在画布上显示游戏相机视野的大致范围（FOV 视锥与地面的交线，16:9 估算）"><input type="checkbox" id="show-camera-fov" ${S.showCameraFov ? "checked" : ""} /> 🎥 相机视野</label>
          <label title="在画布上显示 Art/Lights 灯光位置与朝向（灯光层编辑时建议开启）"><input type="checkbox" id="show-scene-lights" ${S.showSceneLights ? "checked" : ""} /> 💡 场景灯光</label>
          <label title="右下角悬浮 Unity 游戏相机实时画面：进关加载完 / 写回后自动抓取，🔄 手动刷新，点击图片放大"><input type="checkbox" id="show-unity-preview" ${S.showUnityPreview ? "checked" : ""} /> 🎮 Unity 实时画面</label>
          <label><input type="checkbox" id="show-coords" checked /> 📏 坐标系</label>
          <label title="勾选后允许工作台重叠时仍然写回"><input type="checkbox" id="allow-ws-overlap" /> ⚠ 允许工作台重叠</label>
          <label title="补齐锅具时自动分配中间产物（煎肉排/面糊/炸物等）到对应锅具的 allowedIngredientSOs"><input type="checkbox" id="chk-auto-intermediates" ${S.autoIntermediates ? "checked" : ""} /> 🧩 自动中间产物</label>
        </div>
      </div>
      <label class="toolbar-check">🎯 精度
        <select id="snap-free-step" title="自由摆放 / 微移的精度">
          <option value="1">1.0</option>
          <option value="0.6">0.6（半格）</option>
          <option value="0.5">0.5</option>
          <option value="0.1" selected>0.1</option>
          <option value="0.01">0.01</option>
          <option value="0.001">0.001</option>
        </select>
      </label>
    </div>
  </div>
  <div class="main">
    <aside class="palette" id="palette-panel">
      <div class="palette-header">
        <input type="search" id="palette-search" placeholder="搜索 prefab…" />
        <div class="palette-filter-row hidden" id="palette-filter-row">
          <select id="decor-size-filter" class="decor-size-filter hidden" title="按装饰物实测尺寸筛选（小 / 中 / 大 / 特大）">
            <option value="all">尺寸：全部</option>
            <option value="small">尺寸：小</option>
            <option value="medium">尺寸：中</option>
            <option value="large">尺寸：大</option>
            <option value="xl">尺寸：特大</option>
          </select>
          <select id="palette-group-mode" class="palette-group-mode hidden" title="装饰分组方式：按 DLC 主题 / 按物品类型 / 按物品用途">
            <option value="theme">分组：主题</option>
            <option value="type">分组：类型</option>
            <option value="usage">分组：用途</option>
          </select>
          <select id="decor-preview-size" class="decor-preview-size hidden" title="装饰预览尺寸（无 / 小 / 中 / 大）：控制左侧装饰卡片大图大小">
            <option value="none">预览：无</option>
            <option value="small">预览：小</option>
            <option value="medium">预览：中</option>
            <option value="large">预览：大</option>
          </select>
          <div class="decor-source-filter hidden" id="decor-source-filter">
            <button type="button" id="decor-source-btn" class="decor-source-btn" title="按素材库多选过滤。不选 = 全部。可选 common01–04 与 commonW1–W6" aria-haspopup="listbox" aria-expanded="false">来源：全部</button>
            <div id="decor-source-pop" class="decor-source-pop hidden" role="listbox" aria-label="素材库">
              <button type="button" class="decor-source-all" id="decor-source-all">全部</button>
              <label><input type="checkbox" value="common01" /> common01</label>
              <label><input type="checkbox" value="common02" /> common02</label>
              <label><input type="checkbox" value="common03" /> common03</label>
              <label><input type="checkbox" value="common04" /> common04</label>
              <div class="decor-source-sep"></div>
              <label><input type="checkbox" value="commonW1" /> commonW1</label>
              <label><input type="checkbox" value="commonW2" /> commonW2</label>
              <label><input type="checkbox" value="commonW3" /> commonW3</label>
              <label><input type="checkbox" value="commonW4" /> commonW4</label>
              <label><input type="checkbox" value="commonW5" /> commonW5</label>
              <label><input type="checkbox" value="commonW6" /> commonW6</label>
            </div>
          </div>
        </div>
        <div class="palette-group-actions" id="palette-group-actions">
          <button type="button" id="palette-expand-all" title="展开左侧全部分组">展开全部</button>
          <button type="button" id="palette-collapse-all" title="收起左侧全部分组">收起全部</button>
        </div>
      </div>
      <div class="palette-cats" id="palette-cats"></div>
    </aside>
    <div class="panel-resizer" id="palette-resizer" title="拖动调整宽度"></div>
    <button type="button" class="panel-collapse" id="btn-collapse-palette" title="收起 / 展开物品栏">◀</button>
    <div class="canvas-wrap">
      <div class="canvas-stage" id="canvas-stage">
        <canvas id="canvas"></canvas>
        <canvas id="canvas3d" class="canvas3d hidden"></canvas>
        <div id="item-detail" class="item-detail hidden" role="dialog"></div>
        <div id="ctx-menu" class="ctx-menu hidden" role="dialog"></div>
        <div id="decor-ctx-preview" class="decor-ctx-preview hidden" aria-hidden="true"></div>
        <div id="pick-tip" class="pick-tip hidden" role="dialog"></div>
        <div id="anim-pick-bar" class="anim-pick-bar hidden" role="dialog"></div>
        <div id="floor-bar" class="floor-bar hidden"></div>
        <button type="button" id="fhf-toggle" class="fhf-toggle hidden" title="高度层过滤：按行走面高度分层显示（地板/核心/装饰层可用）">📐</button>
        <div id="floor-height-filter" class="floor-height-filter floating hidden">
          <div class="fhf-row">
            <span class="fhf-title">📐 高度层</span>
            <label class="fhf-thickness" title="每层的高度带宽（如 0.2 = 0~0.2 一层、0.2~0.4 一层）">层厚 <input type="number" id="fhf-thickness" min="0.05" max="2" step="0.05" value="0.2" /></label>
            <button type="button" id="fhf-reset" class="fhf-reset" title="显示全部高度">全部</button>
          </div>
          <div id="fhf-layers" class="fhf-layers"></div>
          <div class="fhf-sliders" title="自由高度区间（与上方层列表联动：点层=设为该层区间，拖滑块=自定义区间）">
            <div class="fhf-dual">
              <input type="range" id="fhf-min" min="-2" max="2" step="0.05" value="0" />
              <input type="range" id="fhf-max" min="-2" max="2" step="0.05" value="2" />
            </div>
            <div class="fhf-range-vals"><span class="fhf-val" id="fhf-min-val">0.00</span> ~ <span class="fhf-val" id="fhf-max-val">2.00</span></div>
          </div>
        </div>
        <div class="hint hint-2d">拖拽空白框选 · Shift 加选 · Ctrl+C/V/X 复制/粘贴/裁切 · Ctrl+Z 撤回 · Ctrl+Shift+Z 重做 · 重叠点击弹出选择 · 空格+拖动平移 · 右键微移/旋转/改参数 · Del 删除 · R/Shift+R 旋转90° · 滚轮缩放</div>
        <div class="hint hint-3d">左键拖空白=框选 · 左键拖物体=移动 · 右键拖=旋转视角 · 中键/空格+左键拖=平移（或用右下方向盘） · 滚轮=以鼠标位置为准缩放 · 右键点击=菜单 · Shift 加选 · ⬆Y轴=升降 · 角柄拖拽=改尺寸 · Ctrl+C/V/X · Ctrl+Z · Del · R 旋转90°</div>
        <div id="unity-preview" class="unity-preview hidden" role="region" aria-label="Unity 实时画面">
          <div class="unity-preview-head">
            <span class="unity-preview-title" title="Unity 游戏相机实时画面：进关加载完 / 写回后自动抓取一张，🔄 手动刷新，点击图片放大">🎮 Unity 实时画面</span>
            <button type="button" id="unity-preview-refresh" title="重新抓取 Unity 游戏相机画面（1920×1080）">🔄</button>
            <button type="button" id="unity-preview-collapse" title="收起预览面板">➖</button>
          </div>
          <div class="unity-preview-body">
            <img id="unity-preview-img" class="hidden" alt="Unity 游戏相机画面" title="点击放大">
            <div id="unity-preview-empty" class="unity-preview-empty">尚未获取画面，点 🔄 抓取</div>
          </div>
        </div>
        <button type="button" id="unity-preview-restore" class="unity-preview-restore hidden" title="展开 Unity 实时画面">🎮</button>
      </div>
      <div id="anim-dock" class="anim-dock hidden" role="region" aria-label="动画与联动编排台">
        <div class="anim-dock-grip" id="anim-dock-grip" title="拖动调整编排台高度"></div>
        <div class="anim-dock-body" id="anim-dock-body"></div>
      </div>
    </div>
    <button type="button" class="panel-collapse" id="btn-collapse-items" title="收起 / 展开物品清单">▶</button>
    <div class="panel-resizer" id="panel-resizer" title="拖动调整宽度（最长占一半）"></div>
    <aside class="scene-items" id="items-panel">
      <div class="scene-items-header">
        <div class="panel-tabs" id="panel-tabs">
          <button type="button" data-tab="items" class="panel-tab active">📋 物品清单</button>
          <button type="button" data-tab="anim" class="panel-tab">🎬 动画组 <span id="anim-control-count" class="anim-control-count"></span></button>
          <button type="button" data-tab="triggers" class="panel-tab">🔘 触发源 <span id="triggers-count" class="anim-control-count"></span></button>
        </div>
        <span id="layer-vis-bulk" class="layer-vis-bulk hidden" title="本层分组可见性">
          <button type="button" id="layer-vis-show-all" class="layer-vis-bulk-btn">👁 全开</button>
          <button type="button" id="layer-vis-hide-all" class="layer-vis-bulk-btn">👁‍🗨 全关</button>
        </span>
        <span id="scene-items-count" class="scene-items-count"></span>
      </div>
      <div id="scene-list-tools" class="scene-list-tools">
        <input type="search" id="scene-items-search" placeholder="搜索名称 / ID" aria-label="搜索本层物品名称或 ID" />
        <div class="scene-list-group-actions">
          <button type="button" id="scene-groups-collapse-all" class="layer-vis-bulk-btn">全部收起</button>
          <button type="button" id="scene-groups-expand-all" class="layer-vis-bulk-btn">全部展开</button>
        </div>
      </div>
      <div class="scene-items-body" id="scene-items-body"></div>
    </aside>
  </div>
`;
  dom.sceneSelect = document.getElementById("scene-select") as HTMLSelectElement;
  dom.paletteCats = document.getElementById("palette-cats")!;
  dom.canvas = document.getElementById("canvas") as HTMLCanvasElement;
  dom.ctx = (dom.canvas && dom.canvas.getContext("2d")) as CanvasRenderingContext2D;
  dom.canvas3d = document.getElementById("canvas3d") as HTMLCanvasElement;
  dom.detailEl = document.getElementById("item-detail")!;
  dom.ctxMenuEl = document.getElementById("ctx-menu")!;
  dom.decorCtxPreviewEl = document.getElementById("decor-ctx-preview")!;
  dom.pickTipEl = document.getElementById("pick-tip")!;
  dom.animPickBar = document.getElementById("anim-pick-bar")!;
  dom.floorBar = document.getElementById("floor-bar")!;
  dom.animDock = document.getElementById("anim-dock")!;
  dom.animDockBody = document.getElementById("anim-dock-body")!;
}
