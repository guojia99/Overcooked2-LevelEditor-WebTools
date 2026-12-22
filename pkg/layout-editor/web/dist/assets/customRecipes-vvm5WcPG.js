const __vite__mapDeps=(i,m=__vite__mapDeps,d=(m.f||(m.f=["assets/textureEditor-B02OhOi2.js","assets/editor-shared-2ic_jXT1.js","assets/recipeModelPreview-C8K5Zhz9.js","assets/editor-render-YDECZnaI.js","assets/modelPreview-BmVmhvma.js","assets/three-renderer-Bkj0TvkN.js","assets/three-core-Zmqq_Fiv.js","assets/three-addons-BFhbHlxD.js","assets/modelUnits-CUc3aYlU.js"])))=>i.map(i=>d[i]);
import{s as _,c3 as it}from"./editor-render-YDECZnaI.js";import{bA as fn,cE as gn,ch as bn,cF as $t,cg as Qe,aM as Dn,c4 as yn,cG as Yn,m as C,cH as jn,bK as Hn,c7 as je,bO as sn,bP as Xn,bZ as On,b_ as An,c8 as Fn,cI as Un,cJ as qn,bN as Wn,cK as Gn,cL as Vn,cM as Kn,cN as Je,o as ue,c0 as Oe,bL as kt,q,cO as vn,ce as ht,cf as Jn,c6 as Qn,cP as es,cQ as ts,bE as ns,cR as ss,cd as an,cS as as,cT as hn,cU as os,cV as is,cW as cs,r as $n,cX as ls,ca as ds,cy as rs,cY as ms,cZ as us,c_ as ps,c$ as fs,ct as on,d0 as gs}from"./editor-shared-2ic_jXT1.js";import{w as Ve,s as Me,h as he}from"./editor-scene-DjRbGgUQ.js";import{r as In,g as En}from"./domSvgExport-DOySKuEK.js";import{n as wn}from"./main-Cs3aww6r.js";import{a as te,u as ne,f as cn,b as bs}from"./modelUnits-CUc3aYlU.js";import{sanitizeUploadFileName as ys}from"./fbxTextureRename-CZchYSrG.js";import{renameMtlTextureRefs as vs,ensureObjMtllib as hs}from"./mtlTextureRename-vGs99CsZ.js";import{openRecipeModelPreview as kn}from"./recipeModelPreview-C8K5Zhz9.js";const xn="crDeveloperMode";function Sn(){return localStorage.getItem(xn)==="1"}function $s(s){localStorage.setItem(xn,s?"1":"0")}const Bn=[{id:"commonW2",title:"commonW2 · Burger大全 / 炸物 / 意面",desc:"全关卡集共用的汉堡、炸物与意面扩展菜谱库。修改会影响所有引用该库的关卡集。"},{id:"commonW3",title:"commonW3 · 沙拉 / 果汁 / 炒饭 / 汤粥 / 冰淇淋 / 布丁 / 牛奶冰沙",desc:"Web 扩展共享菜谱库（沙拉、果汁、炒饭、汤粥、冰淇淋、布丁、牛奶冰沙）。修改会影响所有引用该库的关卡集。"},{id:"commonW5",title:"commonW5 · 卷饼 / 奶茶",desc:"Web 共享菜谱库（卷饼及中间备料、奶茶四件套与热水中间产物）。修改会影响所有引用该库的关卡集。"},{id:"commonW6",title:"commonW6 · 统一菜谱",desc:"统一食材新增的成品和备料，沿用原菜谱分类。修改会影响所有引用该库的关卡集。"}];function It(s){var t;return((t=Bn.find(o=>o.id===s))==null?void 0:t.title)??s}function Ln(s,t){return s.replace(/\\/g,"/").includes(`/${t}/custom_recipes/`)}function Is(s){return s.kind==="set"?s.setName:It(s.libraryId)}function i(s){return String(s??"").replace(/&/g,"&amp;").replace(/</g,"&lt;").replace(/>/g,"&gt;").replace(/"/g,"&quot;")}const pt=/^[A-Za-z_][A-Za-z0-9_]*$/;let Ke="";function xt(s,t){return document.body.classList.add("manage-bg"),s.innerHTML=`
    ${On("custom-recipes")}
    <div class="manage-bar">
      <h1 class="m-title">${i(t)}</h1>
      <span style="flex:1"></span>
    </div>
    <div class="manage-content" id="cr-content"></div>
  `,An(),document.getElementById("cr-content")}function Et(s){location.pathname!==s&&history.pushState(null,"",s)}let ln=!1;function dt(s){return{kind:"set",setName:s}}function Cn(s){return{kind:"library",libraryId:s}}function ct(s,t){if(s.kind==="set"){Et(t?qn(s.setName,t):Wn(s.setName));return}Et(t?Gn(s.libraryId,t):Vn(s.libraryId))}async function dn(s){const t=Hn();if(t.page==="custom-recipes"&&t.libraryId){if(!Sn()){await mt(s),_("请先开启开发者模式以编辑共享菜谱库。",!1);return}const o=Cn(t.libraryId);if(t.recipeId){await rn(s,o,t.recipeId);return}await xe(s,o);return}if(t.page==="custom-recipes"&&t.setId&&t.recipeId){await rn(s,dt(t.setId),t.recipeId);return}if(t.page==="custom-recipes"&&t.setId){await xe(s,dt(t.setId));return}await mt(s)}async function rt(s){return s.kind==="set"?Fn(s.setName):Un(s.libraryId)}async function rn(s,t,o){if(o==="new"){if(t.kind==="library"){await xe(s,t),_("共享菜谱库不支持新建，仅可编辑已有菜谱。",!1);return}await ut(s,t,null);return}let r=[];try{r=await rt(t)}catch(p){et(p);return}const w=t.kind==="set"?r.find(p=>p.id===o&&!Bt(p))??r.find(p=>p.id===o)??r.find(p=>p.assetPath.replace(/\\/g,"/").endsWith("/"+o+".asset")):r.find(p=>p.id===o)??r.find(p=>p.assetPath.replace(/\\/g,"/").endsWith("/"+o+".asset"));if(!w){await xe(s,t),_(`未找到菜谱「${o}」，已返回列表。`,!1);return}await ut(s,t,w.assetPath)}async function Hs(s){ln||(ln=!0,window.addEventListener("popstate",()=>void dn(s))),await dn(s)}async function mt(s){var p;Et("/custom-recipes");const t=xt(s,"自定义菜谱管理");St("加载关卡集…");let o=[];try{o=await ns()}catch(y){et(y);return}_(`共 ${o.length} 个关卡集`),t.innerHTML=`
    <div class="m-section-title">选择关卡集</div>
    <p class="modal-hint">选择要管理自定义菜谱的关卡集。首次进入会自动初始化配置。</p>
    <div class="m-grid">${o.map(y=>`
      <div class="m-card">
        <h3>${i(y.levelSetNameZH||y.setName)} <span class="muted">(${i(y.levelSetName||y.setName)})</span></h3>
        <div class="m-meta">
          标识：${i(y.setName)} · 关卡数：${y.levelCount}<br>
          作者：${i(y.author||"—")} · 版本：${i(y.version||"—")}
        </div>
        <div class="m-actions">
          ${C("管理菜谱","primary",{"data-open":i(y.setName)})}
        </div>
      </div>`).join("")||'<p class="muted">暂无关卡集</p>'}
    </div>
  `,t.querySelectorAll("[data-open]").forEach(y=>y.addEventListener("click",()=>void xe(s,dt(y.dataset.open))));const r=Sn(),w=`
    <details class="cc-advanced" ${r?"open":""}>
    <summary>高级：开发者模式与共享菜谱库</summary>
    <p class="modal-hint">
      <label class="cr-dev-toggle">
        <input type="checkbox" id="cr-dev-mode" ${r?"checked":""}>
        开启开发者模式（直接修改 commonW2 / commonW3 / commonW5 / commonW6 已有菜谱；<b>影响全关卡集</b>，不支持新建/删除）
      </label>
    </p>
    ${r?`<div class="m-grid">${Bn.map(y=>`
      <div class="m-card cr-dev-card">
        <h3>${i(y.title)}</h3>
        <div class="m-meta">${i(y.desc)}</div>
        <div class="m-actions">
          ${C("编辑共享库","primary",{"data-open-lib":i(y.id)})}
        </div>
      </div>`).join("")}</div>`:""}
    </details>
  `;t.insertAdjacentHTML("beforeend",w),(p=document.getElementById("cr-dev-mode"))==null||p.addEventListener("change",y=>{$s(y.target.checked),mt(s)}),t.querySelectorAll("[data-open-lib]").forEach(y=>y.addEventListener("click",()=>void xe(s,Cn(y.dataset.openLib))))}function St(s){const t=document.getElementById("cr-content");t&&(t.innerHTML=`<p class="muted">${i(s)}</p>`),_(s)}function et(s){const t=s instanceof Error?s.message:String(s);_(t,!1);const o=document.getElementById("cr-content");o&&(o.innerHTML=`<div class="m-block"><h3>出错</h3><p>${i(t)}</p></div>`)}function lt(s){return`/api/custom-recipes/icon?assetPath=${encodeURIComponent(s.assetPath)}`}function Bt(s){const t=s.assetPath.replace(/\\/g,"/");return t.includes("/commonW2/")||t.includes("/commonW3/")||t.includes("/commonW5/")||t.includes("/commonW6/")}function wt(s,t){return`<img class="food-icon" loading="lazy" src="${t?`/icons/${s}/${encodeURIComponent(t)}.png`:"/icons/_placeholder.png"}" alt="" onerror="this.onerror=null;this.src='/icons/_placeholder.png'">`}function Es(s){return wn(s)}async function xe(s,t){var Ze,tt,be,Ae,Fe,nt;const o=t.kind==="library",r=t.kind==="set"?t.setName:"";ct(t);const w=xt(s,o?`开发者 · ${i(It(t.libraryId))}`:`自定义菜谱 · ${i(r)}`);St("加载菜谱配置…");let p,y,E=[],P=new Map,Y=new Map,A=[];try{[p,y]=await Promise.all([o?$t(t.libraryId):Qe(r),rt(t)]);const h=o?await gn(t.libraryId).catch(()=>null):await bn(r).catch(()=>null);for(const M of(h==null?void 0:h.platingContainers)??[])Y.set(M.id,M.nameZh||M.id);let g=!1;const[m,c]=await Promise.all([fn(t.kind==="set"?t.setName:void 0).catch(()=>(g=!0,[])),yn(r).catch(()=>[])]);E=c;for(const M of m)P.set(M.id,M.nameZh);g&&_("⚠️ 食材数据加载失败（/api/catalog/ingredients），卡片可能缺少食材图标")}catch(h){et(h);return}const O=(h,g)=>En(h,g,P.get(h));function u(){return o?y:y.filter(h=>!Bt(h))}_(`${u().length} 个菜谱 · UID前缀：${p.uidPrefix}`);const a=p.categories??[],ce=o?a:a.filter(h=>h.id!=="burger");function pe(h){return h.zh||Je(h.id)}let j=ce.some(h=>h.id===Ke)?Ke:"",J="";const $e=p.subcategories??[];function x(h,g){const m=$e.find(c=>c.parent===h&&c.id===g);return(m==null?void 0:m.zh)||g}function D(h,g){const m=$e.find(c=>c.parent===h&&c.id===g);return(m==null?void 0:m.order)??999}let se="",le="all",R=!1,U=!1,fe=!1;function ge(h){const g=Es(h);return!g.ingredients&&g.compositionIds&&(g.ingredients=g.compositionIds.filter(m=>P.has(m))),g}A=Pn(y,E,null,o?void 0:r,o?t.libraryId:void 0).allRecipeLikes;function Ie(){const h=u();let g=j?h.filter(c=>c.category===j):h;if(j&&J&&(g=g.filter(c=>(c.subcategory??"")===J)),R&&(g=g.filter(c=>c.score<=0)),U&&(g=g.filter(c=>c.type==="Mixed")),fe&&(g=g.filter(c=>c.score>0)),le!=="all"){const c=[0,20,40,60,80,100,120];g=g.filter(M=>le==="other"?!c.includes(M.score??0):(M.score??0)===le)}const m=se.trim().toLowerCase();return m&&(g=g.filter(c=>{const M=(c.ingredients??[]).flatMap(Pe=>[Pe,P.get(Pe)??"",O(Pe,c)]);return[c.nameZh,c.nameEn??"",c.id,...M].join(" ").toLowerCase().includes(m)})),g}function Q(){const h=Ie();if(h.length===0)return o&&u().length===0?`<div class="m-block"><h3>共享库为空</h3><p class="muted">${i(t.libraryId)} 下未扫描到任何菜谱资产。</p></div>`:u().length===0&&se===""&&j===""?((async()=>{const m=document.getElementById("cr-grid");if(!(!m||m.dataset.diag)){m.dataset.diag="1";try{const c=await ss(r).catch(()=>null);if(!c){m.innerHTML=`<div class="m-block">
                <h3>暂无菜谱</h3>
                <p class="muted">桥接不支持诊断接口（旧版本）。若磁盘 <code>Assets/LevelSets/${i(r)}/custom_recipes/</code> 下已有菜谱，请：
                <b>在 Unity 中 Tools → Layout Editor → 停止服务 → 启动服务</b>（或重启 Unity 重新编译），再刷新本页。</p>
              </div>`;return}const M=c.dirExists?`磁盘上检测到 <b>${c.fsAssets.length}</b> 个 .asset 文件，扫描命中 <b>${c.scannedCount}</b> 个自定义菜谱，成功加载 <b>${c.loadedCount}</b> 个。`:"目录不存在，尚未创建任何菜谱。",H=c.scannedCount>0&&c.loadedCount===0?'<p class="mp-status err">⚠️ 文件存在但资产加载失败（CustomRecipeSO 类型未加载）。请重启 Unity 并确认 Console 无编译错误。</p>':c.scannedCount===0&&c.fsAssets.length>0?'<p class="mp-status err">⚠️ 文件系统有资产但脚本 guid 不匹配（可能是旧版脚本/副本）。</p>':"";m.innerHTML=`<div class="m-block">
              <h3>暂无菜谱</h3>
              <p class="muted">${M}</p>
              ${H}
              <p class="muted small" style="margin-top:8px">点击右上角「+ 新建菜谱」开始创建；若已创建但未显示，请重启 Unity 桥（Tools → Layout Editor → 停止服务 → 启动服务）后刷新。</p>
            </div>`}catch{m.innerHTML='<div class="m-block"><h3>暂无菜谱</h3><p class="muted">点击右上角「+ 新建菜谱」开始创建。</p></div>'}}})(),'<p class="muted">加载中…</p>'):o?'<p class="muted">没有匹配的菜谱。</p>':'<p class="muted">没有匹配的菜谱。点击右上角「+ 新建菜谱」开始创建。</p>';const g=m=>{let c;try{const ee=ge(m);c=In(ee,{allRecipes:A,ingredientName:Ue=>O(Ue,ee),iconSrc:()=>lt(m)})}catch(ee){c=`<div class="m-card"><h3>${i(m.nameZh)}</h3><p class="muted">卡片渲染失败：${i(ee.message)}</p></div>`}const M=a.find(ee=>ee.id===m.category),H=m.platingStepId?Y.get(m.platingStepId):"",Pe=(m.compositionIds??[]).length,st=m.optionalKind==="burger"||m.optionalKind==="pizza"||m.optionalKind==="sandwich",V=!!m.isFinishedBurger,Se=st||V;return`
      <div class="cr-card-wrap">
        <div class="cr-card-inner">${c}</div>
        <div class="cr-card-foot">
          <span class="cr-cat-tag">${i(pe(M??{id:m.category,zh:Je(m.category),en:m.category}))}</span>
          ${H?`<span class="cr-cat-tag cr-plate-tag" title="装盘容器">🍽 ${i(H)}</span>`:""}
          <span class="muted small">${m.optionalKind==="sandwich"?"三明治组装":st?"组装定义":V?"成品汉堡":"菜谱"} · 组成 ${Pe} 项</span>
          <details class="cc-advanced"><summary>高级：编号</summary><span class="muted small">UID ${m.uID}</span></details>
          <span style="flex:1"></span>
          ${m.previewable??m.hasModel?C("👁","small",{"data-preview":i(m.assetPath),title:"3D 模型在线预览"}):""}
          ${o?C("编辑","small",{"data-edit":i(m.assetPath)}):m.optionalKind==="sandwich"?C("🥪 工作台","small",{"data-goto-sandwich":i(m.id),title:"在三明治工作台编辑 toast/夹心/酱料"}):Se?C("🍔 工作台","small",{"data-goto-burger":"",...V?{"data-burger-product":i(m.id)}:{},title:V?"在汉堡工作台载入并编辑此成品汉堡":"组装定义的可选夹心与堆叠模型在汉堡工作台中管理"}):C("编辑","small",{"data-edit":i(m.assetPath)})}
          ${o?"":C("删除","small",{"data-del":i(m.assetPath)},"danger")}
        </div>
      </div>`};return`<div class="rl-grid">${h.map(g).join("")}</div>`}function W(){const h=u();return`
      ${je("全部",j==="",{"data-cat":""},"cr-cat-chip",` <span class="rl-cnt">${h.length}</span>`)}
      ${ce.map(g=>{const m=h.filter(c=>c.category===g.id).length;return je(`${i(pe(g))} `,j===g.id,{"data-cat":i(g.id)},"cr-cat-chip",`<span class="rl-cnt">${m}</span>`)}).join("")}
      ${o?"":`<span class="cr-cat-tools">
        ${C("+ 新建分类","default",{id:"cr-new-cat"})}
        ${ce.length>0?C("管理分类","default",{id:"cr-manage-cat"}):""}
      </span>`}`}function Te(){if(!j)return"";const h=u().filter(M=>M.category===j),g=new Map;for(const M of h){const H=M.subcategory??"";H&&g.set(H,(g.get(H)??0)+1)}if(g.size===0)return"";const m=h.filter(M=>!(M.subcategory??"")).length,c=[...g.entries()].sort((M,H)=>D(j,M[0])-D(j,H[0])||M[0].localeCompare(H[0]));return`
      ${je("全部",J==="",{"data-sub":""},"cr-sub-chip",` <span class="rl-cnt">${h.length}</span>`)}
      ${c.map(([M,H])=>je(`${i(x(j,M))} `,J===M,{"data-sub":i(M)},"cr-sub-chip",`<span class="rl-cnt">${H}</span>`)).join("")}
      ${m>0?`<span class="muted small">未分子类 ${m}</span>`:""}`}const Ee=o?`<div class="m-block cr-dev-banner"><b>⚠️ 开发者模式</b>：正在编辑 <b>${i(It(t.libraryId))}</b>。保存会立即影响所有引用该库的关卡集；仅支持修改已有菜谱，不支持新建或删除。</div>`:"",He=o?"":`
      ${C("🍞 统一面包皮","default",{id:"cr-unify-bun",title:"把本关卡集自定义菜谱里的汉堡面包皮统一换成同一种"})}
      ${C("📦 资产瘦身","default",{id:"cr-optimize-assets",title:"只调 .meta 导入参数（贴图分辨率/网格精度）缩小导出包；不改源 FBX/PNG"})}
      ${C("🥩 夹心工作台","default",{id:"cr-new-filling",title:"夹心 = 0 分自定义菜谱，做好后可在汉堡工作台选用"})}
      ${C("🥪 三明治工作台","default",{id:"cr-new-sandwich",title:"CustomRecipeOptionalSandwichSO：toast + 夹心 + 酱料"})}
      ${C("🍔 新增汉堡菜谱","default",{id:"cr-new-burger"})}
      ${C("+ 新建菜谱","primary",{id:"cr-new-recipe"})}`;w.innerHTML=`
    ${Ee}
    <div class="m-actions-row">
      ${C(`← ${o?"返回":"返回关卡集列表"}`,"default",{id:"cr-back"})}
      <span class="muted">${o?`共享库：<b>${i(t.libraryId)}</b>`:`当前关卡集：<b>${i(r)}</b>`}</span>
      <span style="flex:1"></span>
      ${He}
    </div>
    <div class="cr-toolbar">
      <input type="search" id="cr-search" class="rl-search" placeholder="搜索菜名 / ID / 食材…" autocomplete="off">
      <select id="cr-score-filter" class="rl-select" title="按分数过滤">
        <option value="all">全部分数</option>
        <option value="0">0 分</option>
        <option value="20">20 分</option>
        <option value="40">40 分</option>
        <option value="60">60 分</option>
        <option value="80">80 分</option>
        <option value="100">100 分</option>
        <option value="120">120 分</option>
        <option value="other">其他分数</option>
      </select>
      ${je("🧩 中间产物",R,{"data-state":"intermediate",title:"只看 0 分半成品（可与其他状态叠加 = 交集）"},"cr-state-chip")}
      ${je("🥣 搅拌物",U,{"data-state":"mixed",title:"只看 Mixed 搅拌类菜谱（可与其他状态叠加 = 交集）"},"cr-state-chip")}
      ${je("🍽 成品",fe,{"data-state":"finished",title:"只看可点单的成品菜（score>0，可与其他状态叠加 = 交集）"},"cr-state-chip")}
    </div>
    <div class="cr-toolbar cr-cat-bar" id="cr-cat-chips">${W()}</div>
    <div class="cr-toolbar cr-sub-bar" id="cr-sub-chips">${Te()}</div>
    <div id="cr-grid">${Q()}</div>
  `;function f(){(async()=>{Me("加载…");try{[p,y]=await Promise.all([o?$t(t.libraryId):Qe(r),rt(t)])}catch(h){et(h);return}finally{he()}_(`${u().length} 个菜谱 · UID前缀：${p.uidPrefix}`),document.getElementById("cr-cat-chips").innerHTML=W(),de(),ae(),document.getElementById("cr-grid").innerHTML=Q(),G()})()}function N(){var h,g;(h=document.getElementById("cr-search"))==null||h.addEventListener("input",m=>{se=m.target.value,document.getElementById("cr-grid").innerHTML=Q(),G()}),(g=document.getElementById("cr-score-filter"))==null||g.addEventListener("change",m=>{const c=m.target.value;le=c==="all"?"all":c==="other"?"other":Number(c),document.getElementById("cr-grid").innerHTML=Q(),G()}),document.querySelectorAll(".cr-state-chip").forEach(m=>{m.addEventListener("click",()=>{m.dataset.state==="intermediate"?R=!R:m.dataset.state==="mixed"?U=!U:m.dataset.state==="finished"&&(fe=!fe),m.classList.toggle("active"),document.getElementById("cr-grid").innerHTML=Q(),G()})})}function ae(){const h=document.getElementById("cr-sub-chips");h&&(h.innerHTML=Te(),h.style.display=h.innerHTML.trim()?"":"none",ze())}function ze(){document.querySelectorAll(".cr-sub-chip").forEach(h=>{h.addEventListener("click",()=>{J=h.dataset.sub??"",ae(),document.getElementById("cr-grid").innerHTML=Q(),G()})})}function de(){var h,g;document.querySelectorAll(".cr-cat-chip").forEach(m=>{m.addEventListener("click",()=>{j=m.dataset.cat??"",Ke=j,J="",document.getElementById("cr-cat-chips").innerHTML=W(),de(),ae(),document.getElementById("cr-grid").innerHTML=Q(),G()})}),o||((h=document.getElementById("cr-new-cat"))==null||h.addEventListener("click",()=>Cs(r,m=>{Ke=m??"",xe(s,t)})),(g=document.getElementById("cr-manage-cat"))==null||g.addEventListener("click",()=>Rn(r,p.categories,()=>void xe(s,t))))}function G(){var h;(h=document.getElementById("cr-new-sandwich"))==null||h.addEventListener("click",()=>{location.assign(an(r))}),document.querySelectorAll("[data-goto-sandwich]").forEach(g=>g.addEventListener("click",()=>location.assign(an(r,g.dataset.gotoSandwich||void 0)))),document.querySelectorAll("[data-goto-burger]").forEach(g=>g.addEventListener("click",()=>{const m=g.dataset.burgerProduct;location.assign(sn(r,m||void 0))})),document.querySelectorAll("[data-edit]").forEach(g=>g.addEventListener("click",()=>{const m=g.dataset.edit,c=y.find(H=>H.assetPath===m),M=(c==null?void 0:c.id)??(m.split("/").pop()??"").replace(/\.asset$/,"");ct(t,M||"new"),ut(s,t,m)})),document.querySelectorAll("[data-preview]").forEach(g=>g.addEventListener("click",()=>{const m=g.dataset.preview,c=y.find(H=>H.assetPath===m),M=c&&c.modelScale>0?c.modelScale:1;kn(m,m.split("/").pop()??m,{readonly:o?!1:void 0,fitTarget:(c==null?void 0:c.platingStepId)==="Glass"?"cup":"plate",scale:(c==null?void 0:c.modelScale)??1,rotationX:(c==null?void 0:c.modelRotationX)??0,rotationY:(c==null?void 0:c.modelRotationY)??0,rotationZ:(c==null?void 0:c.modelRotationZ)??0,positionX:(c==null?void 0:c.modelPositionX)??0,positionY:(c==null?void 0:c.modelPositionY)??0,positionZ:(c==null?void 0:c.modelPositionZ)??0,pivotX:(c==null?void 0:c.modelPivotX)??0,pivotY:(c==null?void 0:c.modelPivotY)??0,pivotZ:(c==null?void 0:c.modelPivotZ)??0,unitySize:c&&c.boundsSizeX!=null&&c.boundsSizeY!=null&&c.boundsSizeZ!=null?{x:c.boundsSizeX/M,y:c.boundsSizeY/M,z:c.boundsSizeZ/M,minY:((c.boundsMinY??0)-(c.modelPositionY??0))/M}:void 0,boundsMinY:c==null?void 0:c.boundsMinY})})),o||document.querySelectorAll("[data-del]").forEach(g=>g.addEventListener("click",()=>Ls(s,t,g.dataset.del,f)))}N(),de(),ae(),G(),(Ze=document.getElementById("cr-back"))==null||Ze.addEventListener("click",()=>void mt(s)),o||((tt=document.getElementById("cr-unify-bun"))==null||tt.addEventListener("click",()=>ks(r,f)),(be=document.getElementById("cr-optimize-assets"))==null||be.addEventListener("click",()=>void Bs(r)),(Ae=document.getElementById("cr-new-burger"))==null||Ae.addEventListener("click",()=>{location.assign(sn(r))}),(Fe=document.getElementById("cr-new-filling"))==null||Fe.addEventListener("click",()=>{location.assign(Xn(r))}),(nt=document.getElementById("cr-new-recipe"))==null||nt.addEventListener("click",()=>{ct(t,"new"),ut(s,t,null,j?{category:j}:void 0)}))}function ws(s){return s===hn?"Burger大全规范面皮；与核心面包 IngredientOrderNode uID 同为 16088，订单匹配等价。":s===us?"主线核心面包，不引入额外 DLC 依赖；与 DLC8 面皮 uID 16088 等价。":s===ps?"⚠️ 未经 uID 实测，不在核心面包/DLC8 面皮的等价组内 —— 已有食材箱可能接不上订单。":""}function mn(s){const t=new Map;for(const o of s){let r=t.get(o.assetPath);r||(r={assetPath:o.assetPath,id:o.id,nameZh:o.nameZh,isAssembly:o.isAssembly,isFinishedBurger:o.isFinishedBurger,bunIds:[],layers:0},t.set(o.assetPath,r)),r.bunIds.includes(o.bunId)||r.bunIds.push(o.bunId),r.layers++}return[...t.values()].sort((o,r)=>o.nameZh.localeCompare(r.nameZh,"zh"))}async function ks(s,t){var U,fe,ge,Ie,Q,W,Te,Ee,He;Me("扫描面包皮…");let o;try{o=await as(s)}catch(f){_(f instanceof Error?f.message:String(f),!1);return}finally{he()}const r=mn(o.usages),w=mn(o.sharedUsages),p=new Map(o.buns.map(f=>[f.id,f])),y=f=>{var N;return((N=p.get(f))==null?void 0:N.nameZh)??f};if(r.length===0){ue("🍞 统一面包皮",`<p class="modal-hint">关卡集 <b>${i(s)}</b> 的 <code>custom_recipes/</code> 里没有引用汉堡面包皮的自定义菜谱，无需统一。</p>
       ${w.length>0?`<p class="muted small">（commonW2 共享库里有 ${w.length} 道含面包的汉堡，属全关卡集共用资产，本工具不会修改。）</p>`:""}`,C("关闭","default",{"data-close":""})),(U=document.querySelector("[data-close]"))==null||U.addEventListener("click",q);return}const E=o.buns.filter(f=>f.bundleAvailable!==!1);let P=((fe=E.find(f=>f.id===hn))==null?void 0:fe.id)??((ge=E[0])==null?void 0:ge.id)??((Ie=o.buns[0])==null?void 0:Ie.id)??"";const Y=new Set,A=f=>f.bunIds.length===1&&f.bunIds[0]===P,O=()=>r.filter(f=>!A(f)),u=()=>O().filter(f=>!Y.has(f.assetPath)),a=()=>o.buns.map(f=>{const N=f.bundleAvailable===!1,ae=ws(f.id);return`<label class="bs-target${N?" disabled":""}${f.id===P?" active":""}">
          <input type="radio" name="bs-target" value="${i(f.id)}" ${f.id===P?"checked":""} ${N?"disabled":""}>
          ${wt("ingredients",f.id)}
          <span class="bs-target-text">
            <b>${i(f.nameZh)}</b> <span class="muted small">${i(f.id)}${f.bundleName?` · ${i(f.bundleName)}`:""}</span>
            ${N?'<span class="mp-status err">bundle 未就绪，不可选</span>':""}
            ${ae?`<span class="muted small bs-note">${i(ae)}</span>`:""}
          </span>
        </label>`}).join(""),ce=()=>r.map(f=>{const N=A(f),ae=!N&&!Y.has(f.assetPath),ze=f.isAssembly?"组装定义":f.isFinishedBurger?"成品汉堡":"菜谱",de=f.bunIds.map(G=>i(y(G))).join(" / ");return`<label class="bs-row${N?" done":""}">
          <input type="checkbox" class="bs-cb" value="${i(f.assetPath)}" ${ae?"checked":""} ${N?"disabled":""}>
          <span class="bs-row-main">
            <b>${i(f.nameZh)}</b>
            <span class="muted small">${i(f.id)} · ${ze} · ${f.layers} 层面包</span>
          </span>
          <span class="bs-row-swap">${N?`<span class="muted">已是 ${i(y(P))}</span>`:`${de} <b>→</b> ${i(y(P))}`}</span>
        </label>`}).join(""),pe=()=>w.length===0?"":`<details class="bs-shared">
      <summary>不可修改的 ${w.length} 项（commonW2 共享库）</summary>
      <p class="muted small">commonW2「🍔 Burger大全」是<b>全关卡集共用</b>的共享库，改它会污染所有关卡集，后端会硬拒。
      官方汉堡（Burger_Plain_SO 等）的面包锁死在游戏 bundle 内是 DLC2 面皮，同样无法更改。</p>
      <div class="bs-shared-list">${w.map(f=>`<div class="muted small">${i(f.nameZh)} <span>${i(f.bunIds.map(y).join(" / "))}</span></div>`).join("")}</div>
    </details>`,j=`
    <p class="modal-hint">把关卡集 <b>${i(s)}</b> 的 <code>custom_recipes/</code> 内自定义菜谱的汉堡面包皮统一换成同一种（成品汉堡的组成层 + 本地组装定义的 bunSO）。</p>
    <div class="m-section-title">目标面包皮</div>
    <div class="bs-targets" id="bs-targets">${a()}</div>
    <div class="m-section-title bs-head">受影响的菜谱 <span class="muted small" id="bs-count"></span>
      <span style="flex:1"></span>
      ${C("全选","small",{id:"bs-all"})}
      ${C("全不选","small",{id:"bs-none"})}
    </div>
    <div class="bs-rows" id="bs-rows">${ce()}</div>
    ${pe()}
    <div class="bs-remind">
      <b>替换后需要你自己做的两件事（本工具不联动）：</b>
      <ol>
        <li>对<b>引用了这些菜谱的关卡</b>各重存一次菜谱 —— 才会重算 <code>BurgerOptional.bunSO</code>、补全 DLC 匹配表、重建 bundle 依赖。</li>
        <li>检查这些关卡场景里的<b>食材箱</b>是否还给着旧面包皮，需要的话自行替换。</li>
      </ol>
    </div>
    <p class="mp-status" id="bs-status"></p>
  `;ue("🍞 统一面包皮",j,`${C("取消","default",{id:"bs-cancel"})}${C("执行替换","primary",{id:"bs-apply"})}`,{closeOnBackdrop:!1}),(Q=document.querySelector(".modal-panel"))==null||Q.classList.add("wide");const J=document.getElementById("bs-rows"),$e=document.getElementById("bs-count"),x=document.getElementById("bs-apply"),D=document.getElementById("bs-status");function se(){const f=u().length,N=r.length-O().length;$e.textContent=`已选 ${f} / 待替换 ${O().length}${N>0?` · ${N} 项已是目标`:""}`,x.disabled=f===0,x.textContent=f>0?`执行替换（${f} 道）`:"执行替换"}function le(){J.querySelectorAll(".bs-cb").forEach(f=>f.addEventListener("change",()=>{f.checked?Y.delete(f.value):Y.add(f.value),se()}))}function R(){J.innerHTML=ce(),le(),se()}(W=document.getElementById("bs-targets"))==null||W.addEventListener("change",f=>{const N=f.target;N.name==="bs-target"&&(P=N.value,document.getElementById("bs-targets").innerHTML=a(),R())}),(Te=document.getElementById("bs-all"))==null||Te.addEventListener("click",()=>{Y.clear(),R()}),(Ee=document.getElementById("bs-none"))==null||Ee.addEventListener("click",()=>{for(const f of O())Y.add(f.assetPath);R()}),(He=document.getElementById("bs-cancel"))==null||He.addEventListener("click",q),x.addEventListener("click",()=>{(async()=>{const f=u();if(f.length!==0){x.disabled=!0,D.textContent="替换中…",D.className="mp-status";try{const N=await os({setName:s,targetBunId:P,assetPaths:f.map(de=>de.assetPath)});q();const ae=N.warnings.length>0?` · ${N.warnings.join(" ")}`:"",ze=N.skipped.length>0?` · 跳过 ${N.skipped.length} 项`:"";_(`已把 ${N.changed} 道菜谱的 ${N.layers} 个面包层换成「${y(P)}」${ze}${ae}`,!0),t()}catch(N){x.disabled=!1,D.textContent=N instanceof Error?N.message:String(N),D.className="mp-status err"}}})()}),R()}const xs=[128,256,512,1024],Ss=[{id:"off",label:"关闭（体积最大）"},{id:"low",label:"Low（轻度量化）"},{id:"medium",label:"Medium（推荐）"},{id:"high",label:"High（体积最小）"}];function un(s){return s.map(t=>`${t.key}×${t.count}`).join("、")}async function Bs(s){var J,$e;Me("扫描资产…");let t;try{t=await is(s)}catch(x){_(x instanceof Error?x.message:String(x),!1);return}finally{he()}if(!t.dirExists||t.textures.length===0&&t.models.length===0){ue("📦 资产瘦身",`<p class="modal-hint">关卡集 <b>${i(s)}</b> 的 <code>custom_recipes/</code> 里没有可调整的贴图或模型。</p>`,C("关闭","default",{"data-close":""})),(J=document.querySelector("[data-close]"))==null||J.addEventListener("click",q);return}const o=t.textures.filter(x=>x.isIcon),r=t.textures.filter(x=>!x.isIcon),w=new Map;for(const x of t.textures)w.set(x.maxTextureSize,(w.get(x.maxTextureSize)??0)+1);const p=un([...w.entries()].sort((x,D)=>D[0]-x[0]).map(([x,D])=>({key:String(x),count:D}))),y=new Map;for(const x of t.models)y.set(x.meshCompression,(y.get(x.meshCompression)??0)+1);const E=un([...y.entries()].map(([x,D])=>({key:x,count:D}))),P=t.models.reduce((x,D)=>x+Math.max(D.triangles,0),0),Y=t.models.filter(x=>x.triangles<0).length,A=t.models.length===0?"":`合计约 ${(P/1e3).toFixed(1)}k 三角形${Y>0?`（${Y} 个已关读写不可读）`:""}`,O=x=>xs.map(D=>`<option value="${D}"${D===x?" selected":""}>${D}</option>`).join(""),u=x=>Ss.map(D=>`<option value="${D.id}"${D.id===x?" selected":""}>${D.label}</option>`).join(""),a=(x,D,se)=>`
    <label style="display:flex;align-items:center;gap:12px;margin:8px 0">
      <span style="flex:1">${D}</span>
      <select id="${x}" class="rl-select" style="min-width:160px">${se}</select>
    </label>`,ce=`
    <p class="modal-hint">只调整 <b>${i(s)}</b> 的 <code>custom_recipes/</code> 内资产的<b>导入参数（.meta）</b>：源 FBX/PNG 不动、GUID 不变、引用不受影响；<b>重新导出关卡集</b>后产物体积变小。已达标的资产不会被重导入。</p>
    <div class="m-section-title">当前资产</div>
    <div class="muted small" style="margin-bottom:4px">贴图 ${t.textures.length} 张（材质 ${r.length} + 图标 ${o.length}）· 当前档位：${i(p)}</div>
    ${t.models.length>0?`<div class="muted small">模型 ${t.models.length} 个 · ${i(A)} · 精度：${i(E)}</div>`:""}
    <div class="m-section-title">目标档位</div>
    ${a("ao-tex","材质贴图（base_color / normal / roughness / metallic …）",O(256))}
    ${a("ao-icon","图标（_Icon.png，游戏内点单 UI）",O(256))}
    ${a("ao-mesh","模型网格精度（顶点量化 + 关读写副本 + 网格优化）",u("medium"))}
    <p class="muted small">提示：贴图是体积大头（2048→256 约缩小 98%）；Unity 导入参数没有真正的「减面」，网格只做顶点数据量化。压缩后编辑器内贴图会变糊，属正常现象。</p>
    <p class="mp-status" id="ao-status"></p>
  `;ue("📦 资产瘦身",ce,`${C("取消","default",{id:"ao-cancel"})}${C("执行瘦身","primary",{id:"ao-apply"})}`,{closeOnBackdrop:!1}),($e=document.getElementById("ao-cancel"))==null||$e.addEventListener("click",q);const pe=document.getElementById("ao-apply"),j=document.getElementById("ao-status");pe.addEventListener("click",()=>{(async()=>{var le;const x=Number(document.getElementById("ao-tex").value),D=Number(document.getElementById("ao-icon").value),se=document.getElementById("ao-mesh").value;pe.disabled=!0,j.textContent="瘦身中（贴图/模型重导入，可能需要几十秒）…",j.className="mp-status";try{const R=await cs({setName:s,textureMaxSize:x,iconMaxSize:D,meshCompression:se});q();const U=R.skipped.length>0?` · 跳过 ${R.skipped.length} 项`:"",fe=R.details.length>0?`<details style="margin-top:8px"><summary>查看逐项变更（${R.details.length}）</summary>
               <div style="max-height:240px;overflow:auto">${R.details.map(W=>`<div class="muted small" style="font-family:monospace;word-break:break-all">${i(W)}</div>`).join("")}</div></details>`:"",ge=R.skipped.length>0?`<details style="margin-top:8px"><summary>跳过 ${R.skipped.length} 项（含原因）</summary>
               <div style="max-height:160px;overflow:auto">${R.skipped.map(W=>`<div class="muted small" style="font-family:monospace;word-break:break-all">${i(W)}</div>`).join("")}</div></details>`:"",Ie=R.texturesChanged===0&&R.modelsChanged===0&&R.skipped.length===0,Q=Ie?"全部资产已达标，无需调整。":`已调整 ${R.texturesChanged} 张贴图、${R.modelsChanged} 个模型的导入参数${U}。<b>重新导出关卡集</b>后产物体积变小。`;ue(Ie?"📦 资产瘦身":"📦 资产瘦身完成",`<p class="modal-hint">${Q}</p>${fe}${ge}`,C("关闭","default",{"data-close":""})),(le=document.querySelector("[data-close]"))==null||le.addEventListener("click",q),_(Ie?"资产瘦身：全部资产已达标。":`资产瘦身完成：贴图 ×${R.texturesChanged}，模型 ×${R.modelsChanged}${U}`,!0)}catch(R){pe.disabled=!1,j.textContent=R instanceof Error?R.message:String(R),j.className="mp-status err"}})()})}function pn(s){const t=/custom_recipes\/([^/]+)\/[^/]+\.asset$/i.exec(s.replace(/\\/g,"/"));return t?t[1]:""}function Mn(s,t){return t?s.replace(/\\/g,"/").includes(`/LevelSets/${t}/custom_recipes/`):!1}function Pn(s,t,o,r,w){const p=[],y=new Set,E=new Set,P=u=>{Bt(u)&&(!w||!Ln(u.assetPath,w))||o&&u.assetPath===o||y.has(u.id)||(y.add(u.id),E.add(u.id),p.push({id:u.id,nameZh:u.nameZh,nameEn:u.nameEn,score:u.score,cookingStepId:u.cookingStepId,hasIcon:u.hasIcon,assetPath:u.assetPath,source:"levelset",recipeType:u.type||"custom",category:u.category||pn(u.assetPath),ingredients:u.ingredients}))},Y=u=>{if(o&&u.assetPath===o||y.has(u.id))return;y.add(u.id),E.add(u.id);const a=!!(u.isCustom&&u.group==="levelset"&&(!r||Mn(u.assetPath,r)));p.push({id:u.id,nameZh:u.nameZh,nameEn:u.nameEn,score:u.score??0,cookingStepId:u.cookingStep??"",hasIcon:u.icon!==!1,assetPath:u.assetPath,source:a?"levelset":"official",recipeType:u.type??(a?"custom":"other"),category:a?pn(u.assetPath):"",ingredients:u.ingredients??[]})};for(const u of s)P(u);for(const u of Kn(t))Y(u);const A=s.filter(u=>!o||u.assetPath!==o).map(wn),O=new Set(A.map(u=>u.assetPath));for(const u of t)o&&u.assetPath===o||O.has(u.assetPath)||A.push(u);return p.sort((u,a)=>(u.source==="levelset"?0:1)-(a.source==="levelset"?0:1)||u.score-a.score||u.nameZh.localeCompare(a.nameZh,"zh")),{subItems:p,recipeIdSet:E,allRecipeLikes:A,scopeSetName:r,scopeLibraryId:w}}async function ut(s,t,o,r){var Nt,Dt,Yt,jt,Ht,Xt,Ot,At,Ft,Ut,qt,Wt,Gt,Vt,Kt,Jt,Qt,en,tn;const w=typeof t=="string"?dt(t):t,p=w.kind==="library",y=w.kind==="set"?w.setName:"",E=o!=null;if(p&&!E){await xe(s,w),_("共享菜谱库不支持新建。",!1);return}const P=(r==null?void 0:r.mode)==="filling",Y=xt(s,p?`开发者 · 编辑 ${i(Is(w))}`:E?P?"编辑夹心":"编辑菜谱":P?"🥩 新建夹心":"新建菜谱");St("加载参考数据…");let A=[],O,u,a,ce=[],pe=[];const j={cookingSteps:[],platingSteps:[],platingContainers:[],icons:[],reusableModels:[],ingredients:[]};try{[A,O,u]=await Promise.all([fn(w.kind==="set"?w.setName:void 0).catch(()=>[]),p?gn(w.libraryId).catch(()=>j):bn(y).catch(()=>j),p?$t(w.libraryId):Qe(y)]),A=Dn(A),[ce,pe]=await Promise.all([rt(w).catch(()=>[]),yn(y).catch(()=>[])]),E&&(a=ce.find(e=>e.assetPath===o),a&&ct(w,a.id))}catch(e){et(e),he();return}he();const J=Pn(ce,pe,E?o:null,p?void 0:y,p?w.libraryId:void 0),{subItems:$e,recipeIdSet:x,allRecipeLikes:D,scopeSetName:se,scopeLibraryId:le}=J,R=new Map,U=new Map;for(const e of(a==null?void 0:a.compositionIds)??[]){const n=x.has(e)?U:R;n.set(e,(n.get(e)??0)+1)}const fe=!E,ge=(a==null?void 0:a.recipeName)??"",Ie=(a==null?void 0:a.nameZh)??"",Q=(a==null?void 0:a.nameEn)??"",W=(a==null?void 0:a.category)??(r==null?void 0:r.category)??(P?"burger_filling":((Nt=u.categories)==null?void 0:Nt.length)>0?u.categories[0].id:""),Te=(a==null?void 0:a.score)??(r==null?void 0:r.score)??0,Ee=(a==null?void 0:a.type)??(P||(r==null?void 0:r.score)===0?"Cooked":"Composite"),He=(a==null?void 0:a.cookingStepId)??"",f=(a==null?void 0:a.cookingStepIconId)??"",N=(a==null?void 0:a.platingStepId)??(P?"Plate":""),ae=(a==null?void 0:a.mixingIconId)??"",ze="",de=p?u.categories??[]:(u.categories??[]).filter(e=>e.id!=="burger"),G=new Map;for(const e of A)G.set(e.id,e);const Ze=e=>{var n;return En(e,a,(n=G.get(e))==null?void 0:n.nameZh)},tt=A.length===0,be=new Map;for(const e of $e)be.set(e.id,e);function Ae(e){return e.zh||Je(e.id)}function Fe(){if(!a||a.boundsSizeX==null||a.boundsSizeY==null||a.boundsSizeZ==null)return;const e=a.modelScale>0?a.modelScale:1;return{x:a.boundsSizeX/e,y:a.boundsSizeY/e,z:a.boundsSizeZ/e,minY:((a.boundsMinY??0)-(a.modelPositionY??0))/e}}function nt(){let e=de.map(b=>`<option value="${i(b.id)}" ${b.id===W?"selected":""}>${i(Ae(b))}</option>`).join("");return!de.some(b=>b.id===W)&&W&&(e+=`<option value="${i(W)}" selected>${i(Je(W))}</option>`),`<select id="cr-type-cat" class="m-select"${p?" disabled":""}>${e}</select>`}function h(e,n,b){const d=new Map;for(const l of e)d.has(l.id)||d.set(l.id,l.nameZh||l.id);return`<select id="${b}" class="m-select">
      <option value="">— 不设置 —</option>
      ${[...d.entries()].map(([l,v])=>`<option value="${i(l)}" ${l===n?"selected":""}>${i(v)} (${i(l)})</option>`).join("")}
    </select>`}function g(){const e=[];for(const[n,b]of R)for(let d=0;d<b;d++)e.push(n);for(const[n,b]of U)for(let d=0;d<b;d++)e.push(n);return e}function m(e,n,b){const d=b>0,l=d?`<div class="cp-count">
          <button type="button" class="cp-step" data-cpdec data-cpid="${i(e)}" data-cpsub="${n?1:0}">−</button>
          <span class="cp-num">${b}</span>
          <button type="button" class="cp-step" data-cpinc data-cpid="${i(e)}" data-cpsub="${n?1:0}">＋</button>
        </div>`:"";if(n){const S=be.get(e);if(!S)return"";const F=S.score<=0?'<span class="cr-badge-inter">中间产物</span>':'<span class="cr-badge-done">成品菜</span>',K=S.source==="levelset"?lt(S):`/icons/recipes/${encodeURIComponent(S.id)}.png`,ke=S.source==="levelset"?"本关卡集":"官方";return`<div class="pick-card cp-card${d?" selected":""}" data-cpid="${i(e)}" data-cpsub="1" title="${i(S.id)}">
        <span class="pc-head"><img class="food-icon" loading="lazy" src="${i(K)}" alt="" onerror="this.onerror=null;this.src='/icons/_placeholder.png'" /><span class="pc-name">${i(S.nameZh)}${F}${S.nameEn?` <span class="muted pc-en">${i(S.nameEn)}</span>`:""}</span></span>
        <span class="muted small">${S.cookingStepId?i(S.cookingStepId):"无烹饪步骤"} · ${(S.ingredients??[]).length} 种食材 · ${ke}</span>
        ${l}
      </div>`}const v=G.get(e);if(!v)return"";const B=v.group&&v.group!=="core"?` <span class="pc-badge">${rs(v.group)}</span>`:"",X=v.nameEn&&v.nameEn.trim()||"";return`<div class="pick-card cp-card${d?" selected":""}" data-cpid="${i(e)}" data-cpsub="0" title="${i(v.id)}">
      <span class="pc-head">${wt("ingredients",v.id)}<span class="pc-name">${i(Ze(v.id))}${B}${X?` <span class="muted pc-en">${X}</span>`:""}</span></span>
      ${l}
    </div>`}function c(){var ye,oe;const e=new Map;for(const[I,$]of R)e.set(I,$);for(const[I,$]of U)e.set(I,$);let n="all",b="";const d=I=>{const $=de.find(L=>L.id===I);return $?Ae($):Je(I)};function l(I){return n==="sub"?I.source==="official"&&I.score>0:n==="inter"?I.source==="official"&&I.score<=0:n==="levelset"?le?I.source==="levelset"&&Ln(I.assetPath,le):I.source==="levelset"&&(!se||Mn(I.assetPath,se)):!0}function v(I,$){const L=b.trim().toLowerCase();if(!L)return!0;if(!$){const T=G.get(I);return T?Ze(T.id).toLowerCase().includes(L)||T.nameZh.toLowerCase().includes(L)||(T.nameEn??"").toLowerCase().includes(L)||T.id.toLowerCase().includes(L):!1}const Z=be.get(I);return Z?Z.nameZh.toLowerCase().includes(L)||(Z.nameEn??"").toLowerCase().includes(L)||Z.id.toLowerCase().includes(L):!1}function B(){const I=[];if(n==="all"||n==="ing")for(const $ of A)v($.id,!1)&&I.push({id:$.id,isSub:!1});if(n==="all"||n==="sub"||n==="inter"||n==="levelset")for(const $ of $e)l($)&&v($.id,!0)&&I.push({id:$.id,isSub:!0});return I}function X(I){return I.map($=>m($.id,$.isSub,e.get($.id)??0)).join("")}function S(I,$){return $.length?`<div class="cp-section">
        <div class="cp-section-title">${i(I)}</div>
        <div class="pick-grid">${X($)}</div>
      </div>`:""}function F(I){var Z;const $=new Map;for(const T of I){const k=((Z=be.get(T.id))==null?void 0:Z.recipeType)??"other";$.has(k)||$.set(k,[]),$.get(k).push(T)}const L=T=>{const k=fs.indexOf(T);return k<0?99:k};return[...$.entries()].sort((T,k)=>L(T[0])-L(k[0]))}function K(I){var Z;const $=new Map;for(const T of I){const k=((Z=be.get(T.id))==null?void 0:Z.category)??"";$.has(k)||$.set(k,[]),$.get(k).push(T)}const L=de.map(T=>T.id);return[...$.entries()].sort((T,k)=>{const z=L.indexOf(T[0]),me=L.indexOf(k[0]);return(z<0?99:z)-(me<0?99:me)})}function ke(I){if(!I.length)return"";if(n==="sub")return F(I).map(([$,L])=>S(on($),L)).join("");if(n==="inter")return F(I).map(([$,L])=>S(on($),L)).join("");if(n==="levelset"){const $=I.filter(k=>k.isSub),L=$.filter(k=>{var z;return(((z=be.get(k.id))==null?void 0:z.score)??0)>0}),Z=$.filter(k=>{var z;return(((z=be.get(k.id))==null?void 0:z.score)??0)<=0});let T="";return L.length&&(T+='<div class="cp-section-band">成品菜</div>',T+=K(L).map(([k,z])=>S(d(k),z)).join("")),Z.length&&(T+='<div class="cp-section-band">中间产物</div>',T+=K(Z).map(([k,z])=>S(d(k),z)).join("")),T}return`<div class="pick-grid">${X(I)}</div>`}function Re(){const I=B(),$=[`<button type="button" class="cr-comp-chip${n==="all"?" active":""}" data-filter="all">全部</button>`,`<button type="button" class="cr-comp-chip${n==="ing"?" active":""}" data-filter="ing">食材</button>`,`<button type="button" class="cr-comp-chip${n==="sub"?" active":""}" data-filter="sub">成品菜</button>`,`<button type="button" class="cr-comp-chip${n==="inter"?" active":""}" data-filter="inter">中间产物</button>`,`<button type="button" class="cr-comp-chip${n==="levelset"?" active":""}" data-filter="levelset">本关卡集</button>`].join(""),L=tt&&(n==="all"||n==="ing")?'<p class="mp-status err">⚠️ 未加载到食材数据（桥接 /api/catalog/ingredients 异常），请刷新重试或检查 Unity 桥。</p>':"",Z=ke(I);return`
        <div class="cr-comp-toolbar">
          <input type="search" id="cp-search" class="ing-search" placeholder="搜索名称 / ID…" autocomplete="off">
          <div class="ing-groups">${$}</div>
        </div>
        ${L}
        <div class="modal-scroll" id="cp-scroll">
          <div id="cp-grid">${Z}</div>
          ${I.length?"":'<p class="muted">没有匹配的项</p>'}
        </div>`}ue("添加食材 / 菜谱",`<p class="modal-hint">点击卡片加入（默认 1 份），再次点击 − / ＋ 调整数量。<b>官方成品菜按类型分组；本关卡集自定义菜谱单独一页</b>（含成品与中间产物）。</p>
       <div id="cp-body">${Re()}</div>`,`${Oe()}${kt()}`);const Le=document.querySelector(".modal-panel");Le&&(Le.classList.add("wide"),Le.classList.add("cp-panel"));const Ye=document.getElementById("cp-body");function re(){Ye.innerHTML=Re(),Ce()}function Ce(){var I,$;(I=document.getElementById("cp-search"))==null||I.addEventListener("input",L=>{b=L.target.value;const Z=document.getElementById("cp-grid");if(Z){const T=B();Z.innerHTML=ke(T);const k=document.getElementById("cp-scroll");if(k){const z=k.querySelector("p.muted");z&&z.remove(),T.length===0&&k.insertAdjacentHTML("beforeend",'<p class="muted">没有匹配的项</p>')}}}),document.querySelectorAll("#cp-body .cr-comp-chip").forEach(L=>{L.addEventListener("click",()=>{n=L.dataset.filter??"all",re()})}),($=document.getElementById("cp-grid"))==null||$.addEventListener("click",L=>{const Z=L.target,T=Z.closest(".cp-step"),k=Z.closest(".cp-card");if(!k)return;const z=k.dataset.cpid,me=k.dataset.cpsub==="1";let ie=e.get(z)??0;if(T){const ot=T.dataset.cpinc!==void 0?1:-1;ie=Math.max(0,ie+ot)}else ie=ie>0?0:1;ie<=0?e.delete(z):e.set(z,ie),k.outerHTML=m(z,me,ie)})}Ce(),(ye=document.querySelector("[data-cancel]"))==null||ye.addEventListener("click",q),(oe=document.querySelector("[data-ok]"))==null||oe.addEventListener("click",()=>{R.clear(),U.clear();for(const[I,$]of e)(x.has(I)?U:R).set(I,$);q(),M(),V()})}function M(){const e=document.getElementById("cr-comp-list");if(!e)return;const n=[];for(const[l,v]of R){const B=G.get(l);n.push(`<div class="cr-comp-row" data-rowid="ing:${i(l)}">
        ${wt("ingredients",l)}
        <span class="cr-row-name">${i(B?Ze(l):l)}</span>
        <span class="cr-row-stepper">
          <button type="button" class="cr-step" data-rowdec="ing:${i(l)}">−</button>
          <span class="cr-step-num">${v}</span>
          <button type="button" class="cr-step" data-rowinc="ing:${i(l)}">＋</button>
        </span>
        <button type="button" class="cr-step-del" data-rowdel="ing:${i(l)}" title="移除">×</button>
      </div>`)}for(const[l,v]of U){const B=be.get(l),X=B&&B.score<=0?'<span class="cr-chip-tag cr-chip-inter">中间产物</span>':'<span class="cr-chip-tag cr-chip-done">成品菜</span>',S=(B==null?void 0:B.source)==="levelset"?'<span class="cr-chip-tag cr-chip-levelset">本关卡集</span>':'<span class="cr-chip-tag">官方</span>';n.push(`<div class="cr-comp-row cr-comp-row-sub" data-rowid="sub:${i(l)}">
        ${B?`<img class="food-icon" loading="lazy" src="${i(B.source==="levelset"?lt(B):`/icons/recipes/${encodeURIComponent(B.id)}.png`)}" alt="" onerror="this.onerror=null;this.src='/icons/_placeholder.png'" />`:""}
        <span class="cr-row-name">${i((B==null?void 0:B.nameZh)??l)}${S}${X}</span>
        <span class="cr-row-stepper">
          <button type="button" class="cr-step" data-rowdec="sub:${i(l)}">−</button>
          <span class="cr-step-num">${v}</span>
          <button type="button" class="cr-step" data-rowinc="sub:${i(l)}">＋</button>
        </span>
        <button type="button" class="cr-step-del" data-rowdel="sub:${i(l)}" title="移除">×</button>
      </div>`)}e.innerHTML=n.length?n.join(""):'<p class="muted small" style="margin:4px 0">尚未选择。点击下方「添加」选择食材或菜谱。</p>';const b=g().length,d=document.getElementById("cr-comp-hint");d&&(d.textContent=n.length?`共 ${b} 份组成（食材 ${[...R.values()].reduce((l,v)=>l+v,0)} · 菜谱 ${[...U.values()].reduce((l,v)=>l+v,0)}）`:""),e.querySelectorAll("[data-rowinc], [data-rowdec], [data-rowdel]").forEach(l=>{l.addEventListener("click",()=>{const v=l.dataset.rowinc??l.dataset.rowdec??l.dataset.rowdel??"",[B,X]=v.split(":"),S=B==="ing"?R:U,F=S.get(X)??0;l.dataset.rowdel!==void 0?S.delete(X):l.dataset.rowinc!==void 0?S.set(X,F+1):F<=1?S.delete(X):S.set(X,F-1),M(),V()})})}let H=null;const Pe={assetPath:(a==null?void 0:a.assetPath)??"",group:p?a==null?void 0:a.group:"levelset"},{byId:st}=Yn(Pe,D);function V(){var F,K,ke,Re,Le,Ye,re,Ce;const e=document.getElementById("cr-preview");if(!e)return;const n=((F=document.getElementById("cr-rec-name"))==null?void 0:F.value.trim())??"",b=((K=document.getElementById("cr-zh"))==null?void 0:K.value.trim())??"",d=((ke=document.getElementById("cr-en"))==null?void 0:ke.value.trim())??"",l=Number((Re=document.getElementById("cr-score"))==null?void 0:Re.value)||0,v=((Le=document.getElementById("cr-type"))==null?void 0:Le.value)??"Composite",B=v==="Composite"||v==="Ingredient"||v==="Item"?"":((Ye=document.getElementById("cr-cook-step"))==null?void 0:Ye.value)??"",X=g(),S={...Pe,guid:"",id:n||"preview",nameZh:b||n||"未命名菜谱",nameEn:d||void 0,isCustom:!0,mixing:v==="Mixed",score:l,intermediate:!1,ingredients:X.flatMap(ye=>{var I;const oe=st.get(ye);return(I=oe==null?void 0:oe.ingredients)!=null&&I.length?oe.ingredients:[ye]}),compositionIds:X,cookingStep:B||void 0,platingStep:(re=document.getElementById("cr-plate-step"))==null?void 0:re.value,category:(Ce=document.getElementById("cr-type-cat"))==null?void 0:Ce.value,type:"custom"};e.innerHTML=In(S,{allRecipes:D,ingredientName:Ze,iconSrc:H?()=>H:E&&(a!=null&&a.hasIcon)&&a.assetPath?()=>lt(a):void 0})}Y.innerHTML=`
    ${p?`<div class="m-block cr-dev-banner"><b>⚠️ 开发者模式</b>：修改将写入共享库 <b>${i(w.libraryId)}</b>，影响全关卡集。仅支持更新已有菜谱。</div>`:""}
    <div class="m-actions-row">
      ${C("← 返回菜谱列表","default",{id:"cr-form-back"})}
      <span class="muted">${p?`共享库：<b>${i(w.libraryId)}</b>`:`关卡集：<b>${i(y)}</b>`} · ${E?`编辑 ${i(ge)}`:"新建菜谱"}</span>
      <span style="flex:1"></span>
      ${C("💾 保存","primary",{id:"cr-form-save"})}
    </div>
    <div class="cr-form">
      ${P?'<p class="modal-hint cr-filling-hint">夹心是 0 分中间产物，不单独点单。保存模型后可在汉堡工作台选用；无模型的夹心不会进入候选。</p>':""}
      <div class="cr-section">
        <div class="m-section-title">组装效果（实时预览）</div>
        <div id="cr-preview" class="cr-preview"></div>
      </div>
      <div class="cr-section">
        <div class="m-section-title">基本信息</div>
        <label class="m-field">标识符 recipeName（仅字母/数字/下划线，创建后不可修改）
          <input type="text" id="cr-rec-name" value="${i(ge)}" ${E?"disabled":""} placeholder="MyRecipe">
        </label>
        <div class="cr-form-grid">
          <label class="m-field">中文名<input type="text" id="cr-zh" value="${i(Ie)}" placeholder="我的菜谱"></label>
          <label class="m-field">英文名<input type="text" id="cr-en" value="${i(Q)}" placeholder="My Recipe"></label>
          <label class="m-field">分类 ${nt()}
            ${p?"":C("+ 新建分类","default",{id:"cr-new-cat-inline",style:"margin-top:6px"})}
          </label>
          <label class="m-field">菜谱图标（PNG，卡片图）<input type="file" id="cr-icon-upload" accept="image/png">
            <span class="muted small">上传后立即在组装预览中显示</span></label>
        </div>
      </div>
      <div class="cr-section">
        <div class="m-section-title">组成（食材 / 菜谱）</div>
        <div class="cr-comp-list" id="cr-comp-list"></div>
        <div class="cr-comp-toolbar" style="margin-top:10px">
          ${C("＋ 添加食材 / 菜谱","primary",{id:"cr-add-comp"})}
          <span class="muted small" id="cr-comp-hint" style="margin-left:auto"></span>
        </div>
      </div>
      <div class="cr-section">
        <div class="m-section-title">烹饪与装盘</div>
        <div class="cr-form-grid">
          <label class="m-field">类型
            <select id="cr-type" class="m-select">
              <option value="Composite" ${Ee==="Composite"?"selected":""}>组合（Composite）</option>
              <option value="Cooked" ${Ee==="Cooked"?"selected":""}>烹饪（Cooked）</option>
              <option value="Mixed" ${Ee==="Mixed"?"selected":""}>搅拌（Mixed）</option>
              <option value="Ingredient" ${Ee==="Ingredient"?"selected":""}>食材（Ingredient）</option>
              <option value="Item" ${Ee==="Item"?"selected":""}>道具（Item）</option>
            </select>
          </label>
          <label class="m-field">分数<input type="number" id="cr-score" value="${Te}" min="0">
            <span class="muted small">${P?"夹心一般保持 <b>0 分</b>：0 分 = 中间产物，不进订单、只作为组成层":"菜谱分值（卡片展示）"}</span>
          </label>
          <label class="m-field" id="cr-cook-step-field">烹饪步骤 ${h(O.cookingSteps,He,"cr-cook-step")}</label>
          <label class="m-field" id="cr-cook-prog-field">烹饪程度
            <select id="cr-cook-prog" class="m-select">
              <option value="0">生（Raw）</option>
              <option value="1" selected>熟（Cooked）</option>
              <option value="2">焦（Burnt）</option>
            </select>
          </label>
          <label class="m-field" id="cr-plate-field">装盘容器 ${h((Dt=O.platingContainers)!=null&&Dt.length?O.platingContainers:(O.platingSteps??[]).filter(e=>e.id==="Plate"||e.id==="Glass"),N,"cr-plate-step")}
            <span class="muted small">决定上桌容器（盘子/杯子）</span>
          </label>
          <label class="m-field" id="cr-mix-prog-field">搅拌程度
            <select id="cr-mix-prog" class="m-select">
              <option value="0">未搅拌（Unmixed）</option>
              <option value="1" selected>已搅拌（Mixed）</option>
              <option value="2">过度搅拌（OverMixed）</option>
            </select>
          </label>
        </div>
      </div>
      <div class="cr-section">
        <div class="m-section-title">模型（3D）</div>
        <div class="cr-model-block">
          <div class="cr-model-upload">
            <label class="m-field">上传 3D 模型（FBX / OBJ，可多选 .mtl 与贴图）<input type="file" id="cr-model-file" accept=".fbx,.obj,.mtl" multiple></label>
            <label class="m-field">复用已有模型 ${h(O.reusableModels,ze,"cr-model-ref")}</label>
          </div>
          <div class="m-field cr-tex-field">补充贴图（点击格子选择/替换）
            <div class="cr-tex-slots">
              <button type="button" class="cr-tex-slot" data-tex="base_color">
                <span class="cr-tex-thumb" id="cr-tex-thumb-base_color">＋</span>
                <span class="cr-tex-name">base_color <b>必传</b></span>
              </button>
              <button type="button" class="cr-tex-slot" data-tex="roughness">
                <span class="cr-tex-thumb" id="cr-tex-thumb-roughness">＋</span>
                <span class="cr-tex-name">roughness</span>
              </button>
              <button type="button" class="cr-tex-slot" data-tex="metallic">
                <span class="cr-tex-thumb" id="cr-tex-thumb-metallic">＋</span>
                <span class="cr-tex-name">metallic</span>
              </button>
              <button type="button" class="cr-tex-slot" data-tex="normal">
                <span class="cr-tex-thumb" id="cr-tex-thumb-normal">＋</span>
                <span class="cr-tex-name">normal</span>
              </button>
            </div>
            <input type="file" id="cr-model-texture" accept=".png,.jpg,.jpeg,image/png,image/jpeg" hidden>
          </div>
          <details class="cr-model-template cc-advanced" ${P?"open":""}>
            <summary>使用模板网格与自制贴图</summary>
            <p class="muted small">选择网格并制作 1024×1024 贴图；保存时复制到本菜谱目录。已上传 FBX/OBJ 时优先使用上传模型。</p>
            <div class="cr-form-grid">
              <label class="m-field">模板网格
                <select id="cr-tpl-mesh" class="m-select"><option value="">（不使用模板）</option></select>
              </label>
              <label class="m-field">贴图
                ${C("🎨 编辑贴图","default",{id:"cr-tpl-tex"})}
                <span class="muted small" id="cr-tpl-tex-state">未设置</span>
              </label>
              <label class="m-field">预览
                ${C("🔍 预览模板效果","default",{id:"cr-tpl-preview"})}
                <span class="muted small">用当前贴图实时渲染，不写盘</span>
              </label>
            </div>
          </details>
          <div class="cr-model-tools">
            <label class="m-field">在线预览${C("👁 预览并调整方向/大小","default",{id:"cr-preview-model"})}</label>
          </div>
        </div>
      </div>
      <details class="cr-section cc-advanced">
        <summary>高级：唯一编号、引擎图标与模型诊断</summary>
        <div class="cr-form-grid">
          <label class="m-field">UID（自动生成）<input type="text" value="${(a==null?void 0:a.uID)??(fe?u.uidPrefix*1e3+u.nextSequence:"—")}" disabled></label>
          <label class="m-field" id="cr-cook-icon-field">烹饪图标 ${h(O.icons,f,"cr-cook-icon")}</label>
          <label class="m-field" id="cr-mix-icon-field">搅拌图标 ${h(O.icons,ae,"cr-mix-icon")}</label>
          <label class="m-field">模型诊断${C("🔍 检查装盘链路","default",{id:"cr-diagnose"})}</label>
        </div>
      </details>
    </div>
    <div class="cr-form-footer">
      ${C("← 返回菜谱列表","default",{id:"cr-form-back2"})}
      <span style="flex:1"></span>
      ${C("💾 保存","primary",{id:"cr-form-save2"})}
    </div>
  `,V(),M();let Se="",ee="",Ue="#c06205";const qe=document.getElementById("cr-tpl-mesh");qe&&(jn().then(e=>{var b;if(e.length===0)return;const n=(r==null?void 0:r.templateMeshId)??((b=e.find(d=>d.isDefault))==null?void 0:b.id)??e[0].id;qe.innerHTML='<option value="">（不使用模板）</option>'+e.map(d=>`<option value="${i(d.id)}">${i(d.id)}${d.isDefault?"（默认）":""}</option>`).join(""),P&&(qe.value=n,Se=n)}).catch(()=>{}),qe.addEventListener("change",()=>{Se=qe.value}));const Lt=document.getElementById("cr-tpl-tex-state"),Ct=()=>{Lt&&(Lt.textContent=ee?`已设置（${Ue}）`:"未设置（用模板自带贴图）")};Ct(),(Yt=document.getElementById("cr-tpl-tex"))==null||Yt.addEventListener("click",()=>{var n;const e=((n=document.getElementById("cr-rec-name"))==null?void 0:n.value.trim())||ge||"Filling";it(()=>import("./textureEditor-B02OhOi2.js"),__vite__mapDeps([0,1,2,3])).then(b=>b.openTextureEditor({fileName:`${e}_Tex.png`,templateId:Se||(r==null?void 0:r.templateMeshId)||"FriedFishCake",initialColor:Ue,onDone:d=>{ee=d.base64,Ue=d.color,Ct(),_("贴图已设置，保存时会随模板网格一起写入。")}}))}),(jt=document.getElementById("cr-tpl-preview"))==null||jt.addEventListener("click",()=>{(async()=>{var n;const e=Se||(r==null?void 0:r.templateMeshId)||"FriedFishCake";try{const[{fetchTemplateMeshBuffer:b,previewLocalModel:d}]=await Promise.all([it(()=>import("./recipeModelPreview-C8K5Zhz9.js"),__vite__mapDeps([2,3,1]))]),l=await b(e),v=[];if(ee){const B=atob(ee),X=new Uint8Array(B.length);for(let S=0;S<B.length;S++)X[S]=B.charCodeAt(S);v.push(new File([X],"tex.png",{type:"image/png"}))}await d({title:`模板模型预览 · ${e}`,buffer:l,fileName:`${e}.fbx`,textures:v,fitTarget:((n=document.getElementById("cr-plate-step"))==null?void 0:n.value)==="Glass"?"cup":"plate"})}catch(b){_(b.message||"模板预览失败。",!1)}})()});function Mt(){var d,l;const e=((d=document.getElementById("cr-type"))==null?void 0:d.value)??"Composite",n=e==="Ingredient"||e==="Item";for(const v of["cr-cook-step-field","cr-cook-icon-field","cr-cook-prog-field","cr-mix-icon-field","cr-mix-prog-field"])(l=document.getElementById(v))==null||l.classList.toggle("hidden",n);const b=document.getElementById("cr-comp-hint");b&&n&&(b.textContent="Ingredient / Item 只能选择 1 个组成节点"),V()}(Ht=document.getElementById("cr-add-comp"))==null||Ht.addEventListener("click",()=>c());const _e=document.getElementById("cr-model-file"),Ne=document.getElementById("cr-model-texture"),Pt={scale:(a==null?void 0:a.modelScale)??1,rotationX:(a==null?void 0:a.modelRotationX)??0,rotationY:(a==null?void 0:a.modelRotationY)??0,rotationZ:(a==null?void 0:a.modelRotationZ)??0,positionX:(a==null?void 0:a.modelPositionX)??0,positionY:(a==null?void 0:a.modelPositionY)??0,positionZ:(a==null?void 0:a.modelPositionZ)??0,pivotX:(a==null?void 0:a.modelPivotX)??0,pivotY:(a==null?void 0:a.modelPivotY)??0,pivotZ:(a==null?void 0:a.modelPivotZ)??0};let ft=null;const at=()=>({...Pt}),Rt=e=>{Object.assign(Pt,e)},Tt=()=>Fe();let Be=null,Xe="",De=null,We=[];const we={};let gt=null;const zt=e=>{Rt(e)},zn=(e,n,b)=>{const d=/\.([^.]+)$/.exec(b);let l=d?"."+d[1].toLowerCase():".png";return l!==".png"&&l!==".jpg"&&l!==".jpeg"&&(l=".png"),`${e}_${n}${l}`},bt=()=>{var b;const e=((b=document.getElementById("cr-rec-name"))==null?void 0:b.value.trim())||"texture",n={};for(const d of Object.keys(we)){const l=we[d];l&&(n[d]=zn(e,d,l.file.name))}return n},Zn=e=>{if(!e||e.length===0)return;const n=Array.from(e),b=n.find(l=>/\.(fbx|obj)$/i.test(l.name)),d=n.find(l=>/\.mtl$/i.test(l.name));if(!b){_("请选择 FBX 或 OBJ 模型文件。",!1);return}Ve("正在读取模型文件…",async()=>{Be=new Uint8Array(await b.arrayBuffer()),Xe=b.name,De=d?new TextDecoder("utf-8").decode(await d.arrayBuffer()):null,We=[];for(const l of n){if(l===b||l===d||!/\.(png|jpg|jpeg)$/i.test(l.name))continue;const v=ys(l.name);v&&We.push({orig:l.name,disk:v,bytes:new Uint8Array(await l.arrayBuffer()),file:l})}yt()})},_n=async()=>{var X;if(!Be)return null;const e=/\.fbx$/i.test(Xe),n=bt();if(e){const{renameFbxTextureRefs:S}=await it(async()=>{const{renameFbxTextureRefs:K}=await import("./fbxTextureRename-CZchYSrG.js");return{renameFbxTextureRefs:K}},[]),F=S(Be,n);return{bytes:F.bytes,mtlText:null,renamed:F.renamed,fbx:!0}}const b=((X=document.getElementById("cr-rec-name"))==null?void 0:X.value.trim())||"texture";let d=De??null,l=0;if(d!=null){const S={};for(const K of We)S[K.orig]=K.disk;const F=vs(d,n,S);d=F.mtl,l+=F.renamed}const v=new TextDecoder("utf-8").decode(Be),B=De!=null?hs(v,b+".mtl"):v;return B!==v&&(l+=1),{bytes:new TextEncoder().encode(B),mtlText:d,renamed:l,fbx:!1}},yt=()=>{const e=Be;e&&Ve("正在加载 3D 预览…",async()=>{const n=we.base_color,{openModelPreview:b}=await it(async()=>{const{openModelPreview:v}=await import("./modelPreview-BmVmhvma.js");return{openModelPreview:v}},__vite__mapDeps([4,5,6,7,1,8])),d=[...n?[n.file]:[],...We.map(v=>v.file)],l=document.getElementById("cr-plate-step");b({title:Xe,resourceBase:"",modelFileName:Xe,localBuffer:e.buffer.slice(e.byteOffset,e.byteOffset+e.byteLength),localMtl:De??void 0,localTextures:d.length>0?d:void 0,fitTarget:(l==null?void 0:l.value)==="Glass"?"cup":"plate",...at(),unitySize:Tt(),boundsMinY:a==null?void 0:a.boundsMinY,onAdjust:zt})})};_e==null||_e.addEventListener("change",()=>Zn(_e.files)),document.querySelectorAll(".cr-tex-slot").forEach(e=>{e.addEventListener("click",()=>{gt=e.dataset.tex??null,!(!gt||!Ne)&&(Ne.value="",Ne.click())})}),Ne==null||Ne.addEventListener("change",()=>{var b;const e=(b=Ne.files)==null?void 0:b[0],n=gt;!e||!n||Ve("正在加载贴图…",async()=>{const d=we[n];d&&URL.revokeObjectURL(d.url);const l=URL.createObjectURL(e);we[n]={file:e,bytes:new Uint8Array(await e.arrayBuffer()),url:l};const v=document.getElementById("cr-tex-thumb-"+n);v&&(v.innerHTML=`<img src="${l}" alt="${n}">`),Be&&yt()})}),(Xt=document.getElementById("cr-preview-model"))==null||Xt.addEventListener("click",()=>{var n;if((n=_e==null?void 0:_e.files)!=null&&n[0]){yt();return}if(!o)return;const e=document.getElementById("cr-plate-step");Ve("正在加载 3D 预览（首次加载较慢）…",async()=>{await kn(o,ge||(o.split("/").pop()??o),{readonly:p?!1:void 0,fitTarget:(e==null?void 0:e.value)==="Glass"?"cup":"plate",...at(),unitySize:Tt(),boundsMinY:a==null?void 0:a.boundsMinY,onAdjust:zt})})}),(Ot=document.getElementById("cr-diagnose"))==null||Ot.addEventListener("click",()=>{if(!o){alert("保存菜谱后才能诊断。");return}Ve("正在诊断…",async()=>{try{const e=await gs(o),n=[];if(e.error&&n.push(`错误：${e.error}`),n.push(`模型引用：${e.modelDirect?"model 直引 ✓":"无直引"}${e.modelSOBased?"（另有 modelSO）":""}`),n.push(`模型路径：${e.modelPath||"—"}${e.modelPath?`（${e.modelType}）`:""}`),n.push(`模型结构：${e.modelStructure||"—"}`),n.push(`渲染器 ${e.rendererCount} 个 · 含网格 ${e.meshCount} 个 · 含材质 ${e.materialCount} 个（网格/材质齐全才可见）`),e.boundsSizeX||e.boundsSizeY||e.boundsSizeZ){const d=[...[["X",e.boundsSizeX],["Y",e.boundsSizeY],["Z",e.boundsSizeZ]]].sort((l,v)=>l[1]-v[1])[0];n.push(`Unity 内模型包围盒（含变换）：X ${te(ne(e.boundsSizeX))} cm · Y ${te(ne(e.boundsSizeY))} cm · Z ${te(ne(e.boundsSizeZ))} cm`),n.push(`薄轴 = ${d[0]}（${te(ne(d[1]))} cm）：${d[0]==="Y"?"模型平躺 ✓":"模型竖立 ✗，需在预览中用「旋转 90°」或手动设 X/Z 旋转摆平"}；底面 Y = ${te(ne(e.boundsMinY))} cm`)}n.push(`组成：${e.compositionCount} 项（≥1 才可装盘匹配）`),n.push(`烹饪步骤：${e.cookingStepSet?"已配置 ✓":"未配置"} · 装盘步骤：${e.platingStepSet?"已配置 ✓":"未配置"}`),n.push(`装盘模型 GetModel：${e.platingPrefabSet?"非空 ✓":"为空 ✗（游戏中会显示空盘子）"}`),n.push(`变换：缩放 ${cn(e.modelScale)} · 旋转 X/Y/Z ${e.modelRotationX}°/${e.modelRotationY}°/${e.modelRotationZ}° · 位置 ${te(ne(e.modelPositionX))}/${te(ne(e.modelPositionY))}/${te(ne(e.modelPositionZ))} cm（1 单位 = 100 cm）`),Zt(n)}catch(e){Zt([`诊断失败：${e.message||String(e)}`])}})});function Zt(e){var l;const n=e.join(`
`),b=`<div class="diag-scroll"><pre class="diag-text">${i(n)}</pre></div>`;ue("装盘链路诊断",b,`${C("📋 复制链路数据","default",{id:"diag-copy"})}${C("关闭","primary",{"data-cancel":""})}`),(l=document.querySelector("[data-cancel]"))==null||l.addEventListener("click",q);const d=document.getElementById("diag-copy");d==null||d.addEventListener("click",async()=>{let v=!1;try{await navigator.clipboard.writeText(n),v=!0}catch{try{const B=document.createElement("textarea");B.value=n,B.style.position="fixed",B.style.opacity="0",document.body.appendChild(B),B.select(),v=document.execCommand("copy"),document.body.removeChild(B)}catch{v=!1}}d.textContent=v?"已复制 ✓":"复制失败",setTimeout(()=>{d&&(d.textContent="📋 复制链路数据")},2e3)})}(At=document.getElementById("cr-type"))==null||At.addEventListener("change",Mt),(Ft=document.getElementById("cr-score"))==null||Ft.addEventListener("input",V),(Ut=document.getElementById("cr-zh"))==null||Ut.addEventListener("input",V),(qt=document.getElementById("cr-en"))==null||qt.addEventListener("input",V),(Wt=document.getElementById("cr-rec-name"))==null||Wt.addEventListener("input",V);for(const e of["cr-cook-step","cr-plate-step","cr-type-cat"])(Gt=document.getElementById(e))==null||Gt.addEventListener("change",V);(Vt=document.getElementById("cr-icon-upload"))==null||Vt.addEventListener("change",e=>{var b;H&&(URL.revokeObjectURL(H),H=null);const n=(b=e.target.files)==null?void 0:b[0];n&&(H=URL.createObjectURL(n)),V()}),Mt(),p||(Kt=document.getElementById("cr-new-cat-inline"))==null||Kt.addEventListener("click",()=>Ms(y,async e=>{u=await Qe(y);const n=document.getElementById("cr-type-cat");n&&e&&(n.innerHTML=u.categories.map(b=>`<option value="${i(b.id)}">${i(b.zh||b.id)}</option>`).join(""),n.value=e)}));const vt=()=>{r!=null&&r.onBack?r.onBack():xe(s,w)};(Jt=document.getElementById("cr-form-back"))==null||Jt.addEventListener("click",vt),(Qt=document.getElementById("cr-form-back2"))==null||Qt.addEventListener("click",vt);const _t=async()=>{var B,X,S,F,K,ke,Re,Le,Ye;const e=document.getElementById("cr-rec-name").value.trim();if(!e)return alert("请填写标识符");if(!pt.test(e))return alert("标识符仅允许英文字母/数字/下划线，且不能以数字开头");const n=document.getElementById("cr-type").value,b=g();if((n==="Ingredient"||n==="Item")&&b.length!==1)return alert("Ingredient / Item 类型必须且只能选择 1 个食材/道具组成节点");const d=at(),l={setName:E?void 0:y,assetPath:E?o:void 0,recipeName:e,nameZh:document.getElementById("cr-zh").value.trim(),nameEn:document.getElementById("cr-en").value.trim(),category:document.getElementById("cr-type-cat").value,score:Number(document.getElementById("cr-score").value)||0,type:n,compositionIds:b,cookingStepId:n==="Composite"||n==="Ingredient"||n==="Item"?"":((B=document.getElementById("cr-cook-step"))==null?void 0:B.value)??"",cookingStepIconId:((X=document.getElementById("cr-cook-icon"))==null?void 0:X.value)??"",platingStepId:((S=document.getElementById("cr-plate-step"))==null?void 0:S.value)??"",mixingIconId:((F=document.getElementById("cr-mix-icon"))==null?void 0:F.value)??"",modelPrefabId:((K=document.getElementById("cr-model-ref"))==null?void 0:K.value)??"",cookingProgress:Number(((ke=document.getElementById("cr-cook-prog"))==null?void 0:ke.value)??"1")||1,mixingProgress:Number(((Re=document.getElementById("cr-mix-prog"))==null?void 0:Re.value)??"1")||1,modelScale:d.scale,modelRotationX:d.rotationX,modelRotationY:d.rotationY,modelRotationZ:d.rotationZ,modelPositionX:d.positionX,modelPositionY:d.positionY,modelPositionZ:d.positionZ,modelPivotX:d.pivotX,modelPivotY:d.pivotY,modelPivotZ:d.pivotZ};Me("保存中…");const v=p?"":y;try{if(p){if(!E)throw new Error("共享菜谱库不支持新建。");await ht(l)}else E?await ht(l):await Jn(l);const re=o||(p?"":`Assets/LevelSets/${y}/custom_recipes/${l.category}/${e}.asset`),Ce=(Le=document.getElementById("cr-icon-upload").files)==null?void 0:Le[0];if(Ce&&re){const $=await Nn(Ce);await Qn(v,re,Ce.name,$)}const ye=document.getElementById("cr-model-file").files,oe=ye&&ye.length>0?Array.from(ye).find($=>/\.(fbx|obj)$/i.test($.name)):void 0;if(!oe&&Se){const $=[];ee&&$.push({fileName:`${e}_Tex.png`,base64:ee});const L=bt();for(const T of Object.keys(we)){const k=we[T],z=L[T];k&&z&&$.push({fileName:z,base64:await Ge(k.bytes)})}const Z=await es(v,re,Se,$);Z&&Z.rawSizeX!=null&&Z.rawSizeZ!=null&&(ft={x:Z.rawSizeX,y:Z.rawSizeY??0,z:Z.rawSizeZ}),_(`已用模板网格「${Se}」生成模型${ee?"（含自制贴图）":""}。`)}if(oe){const $=/\.fbx$/i.test(oe.name);if(!Be||!Xe){Be=new Uint8Array(await oe.arrayBuffer()),Xe=oe.name;const z=ye?Array.from(ye).find(me=>/\.mtl$/i.test(me.name)):void 0;De=z?new TextDecoder("utf-8").decode(await z.arrayBuffer()):null}if($&&!we.base_color){_("请先在 base_color 格子中选择彩色贴图。",!1);return}const L=await _n()??{bytes:Be,mtlText:De,renamed:0,fbx:$};L.renamed===0&&($||De)&&alert($?"警告：FBX 中未找到可改写的贴图引用（可能不是二进制 FBX 或不含贴图引用），贴图引用名未修改。":"警告：OBJ/MTL 中未找到可改写的贴图引用，贴图引用名未修改。");const Z=[{fileName:e+($?".fbx":".obj"),base64:await Ge(L.bytes)}];!$&&L.mtlText!=null&&Z.push({fileName:e+".mtl",base64:await Ge(new TextEncoder().encode(L.mtlText))});const T=bt();for(const z of Object.keys(we)){const me=we[z],ie=T[z];me&&ie&&Z.push({fileName:ie,base64:await Ge(me.bytes)})}for(const z of We)Z.push({fileName:z.disk,base64:await Ge(z.bytes)});const k=await ts(v,re,Z);if(k&&k.rawSizeX!=null&&k.rawSizeZ!=null){ft={x:k.rawSizeX,y:k.rawSizeY??0,z:k.rawSizeZ};const z=Math.max(Math.abs(k.rawSizeX),Math.abs(k.rawSizeZ))||1,me=((Ye=document.getElementById("cr-plate-step"))==null?void 0:Ye.value)==="Glass",ie=me?.37:.85,ot=Math.max(1e-6,ie/z),nn=0,ve={...d,scale:ot,positionX:0,positionY:nn,positionZ:0};Rt(ve),await ht({...l,setName:void 0,assetPath:re,modelScale:ve.scale,modelRotationX:ve.rotationX,modelRotationY:ve.rotationY,modelRotationZ:ve.rotationZ,modelPositionX:ve.positionX,modelPositionY:ve.positionY,modelPositionZ:ve.positionZ,modelPivotX:ve.pivotX,modelPivotY:ve.pivotY,modelPivotZ:ve.pivotZ}),_(`已按 Unity 实际尺寸自动校准：尺寸 ${te(ne(ie))} cm（缩放 ${cn(ot)}）· 位置Y ${te(ne(nn))} cm（${me?"杯子":"盘子"}参照；可重新打开预览微调，游戏内直接生效）`)}}const I=at();_(`${E?"已更新菜谱":"已创建菜谱"} · 模型变换已保存：足迹 ${te(ne((bs(ft??Fe()??{x:1,y:1,z:1})||1)*I.scale))} cm · 旋转 ${I.rotationX}°/${I.rotationY}°/${I.rotationZ}° · 位置 ${te(ne(I.positionX))}/${te(ne(I.positionY))}/${te(ne(I.positionZ))} cm（重新打开可回显，游戏内直接生效）`),Ke=l.category,vt()}catch(re){_(re.message,!1)}finally{he()}};(en=document.getElementById("cr-form-save"))==null||en.addEventListener("click",()=>void _t()),(tn=document.getElementById("cr-form-save2"))==null||tn.addEventListener("click",()=>void _t());function Nn(e){return new Promise((n,b)=>{const d=new FileReader;d.onload=()=>{const l=d.result,v=l.indexOf(",");n(v>=0?l.substring(v+1):l)},d.onerror=b,d.readAsDataURL(e)})}function Ge(e){let n="";for(let d=0;d<e.length;d+=32768)n+=String.fromCharCode(...e.subarray(d,d+32768));return Promise.resolve(btoa(n))}}function Ls(s,t,o,r){var p,y;const w=o.split("/").pop()??o;ue(`删除菜谱 · ${i(w)}`,"<p>将永久删除菜谱资源及其模型文件夹，且<b>不可恢复</b>。若其他菜谱引用了它作为子菜谱，组成将失效。</p>",`${Oe()}${$n("确认删除",{"data-ok":""})}`),(p=document.querySelector("[data-cancel]"))==null||p.addEventListener("click",q),(y=document.querySelector("[data-ok]"))==null||y.addEventListener("click",async()=>{Me("删除中…");try{await ds(o),q(),_("已删除菜谱"),r()}catch(E){_(E.message,!1)}finally{he()}})}function Cs(s,t){ue("新建分类",`<label class="m-field">分类ID（仅字母/数字/下划线，用于目录名）<input type="text" id="cr-cat-id" placeholder="MyCategory"></label>
     <label class="m-field">中文名<input type="text" id="cr-cat-zh" placeholder="我的分类"></label>
     <label class="m-field">英文名<input type="text" id="cr-cat-en" placeholder="My Category"></label>`,`${Oe()}${kt("创建")}`),Tn(q,async()=>{const o=document.getElementById("cr-cat-id").value.trim();if(!o)return alert("请填写分类ID");if(!pt.test(o))return alert("分类ID仅允许英文字母/数字/下划线");const r=document.getElementById("cr-cat-zh").value.trim(),w=document.getElementById("cr-cat-en").value.trim();Me("创建分类…");try{await vn(s,o,r||o,w||o),q(),_("已创建分类"),t(o)}catch(p){_(p.message,!1)}finally{he()}})}function Ms(s,t){const o=prompt("分类ID（仅字母/数字/下划线）：");if(!o||!pt.test(o)){alert("ID非法");return}const r=prompt("分类中文名：")||o,w=prompt("分类英文名：")||o;Me("创建分类…"),vn(s,o,r,w).then(()=>{_("已创建分类"),t(o)}).catch(p=>_(p.message,!1)).finally(()=>he())}function Rn(s,t,o){var y;function r(E){return`${E.zh||E.id}${E.en?` (${E.en})`:""}`}const w=t.map(E=>`
    <div class="m-row" style="margin-bottom:8px">
      <span style="flex:1">${i(r(E))} <span class="muted">[${i(E.id)}]</span></span>
      ${C("重命名","default",{"data-rename":i(E.id)})}
      ${C("删除","danger",{"data-delcat":i(E.id)})}
    </div>`).join(""),p=async()=>{try{const E=await Qe(s);Rn(s,E.categories,o)}catch(E){_(E.message,!1)}};ue("管理分类",`<div class="modal-scroll">${w||'<p class="muted">暂无分类</p>'}</div>`,Oe("关闭"),{id:"category-manager"}),(y=document.querySelector("[data-cancel]"))==null||y.addEventListener("click",q),document.querySelectorAll("[data-rename]").forEach(E=>{E.addEventListener("click",()=>{const P=E.dataset.rename,Y=t.find(A=>A.id===P);Ps(s,P,(Y==null?void 0:Y.zh)??P,(Y==null?void 0:Y.en)??P,()=>{p(),o()})})}),document.querySelectorAll("[data-delcat]").forEach(E=>{E.addEventListener("click",()=>{var A,O;const P=E.dataset.delcat,Y=t.find(u=>u.id===P);ue(`删除分类 · ${i((Y==null?void 0:Y.zh)||P)}`,"<p>将检查关卡使用情况。如果有关卡正在使用该分类的菜谱，则不允许删除。</p>",`${Oe()}${$n("确认删除",{"data-ok":""})}`),(A=document.querySelector("[data-cancel]"))==null||A.addEventListener("click",q),(O=document.querySelector("[data-ok]"))==null||O.addEventListener("click",async()=>{Me("检查中…");try{await ls(s,P),q(),_("已删除分类"),p(),o()}catch(u){_(u.message,!1),he()}})})})}function Ps(s,t,o,r,w){ue(`重命名分类 · ${i(o||t)}`,`<label class="m-field">分类ID（仅字母/数字/下划线）<input type="text" id="cr-rename-id" value="${i(t)}"></label>
     <label class="m-field">中文名<input type="text" id="cr-rename-zh" value="${i(o)}"></label>
     <label class="m-field">英文名<input type="text" id="cr-rename-en" value="${i(r)}"></label>`,`${Oe()}${kt("确认")}`),Tn(q,async()=>{const p=document.getElementById("cr-rename-id").value.trim();if(!p)return alert("请填写分类ID");if(!pt.test(p))return alert("分类ID仅允许英文字母/数字/下划线");const y=document.getElementById("cr-rename-zh").value.trim(),E=document.getElementById("cr-rename-en").value.trim();Me("重命名…");try{await ms(s,t,p,y||p,E||p),q(),_("已重命名分类"),w()}catch(P){_(P.message,!1)}finally{he()}})}function Tn(s,t){var o,r;(o=document.querySelector("[data-cancel]"))==null||o.addEventListener("click",s),(r=document.querySelector("[data-ok]"))==null||r.addEventListener("click",t)}export{Hs as renderCustomRecipesView,ut as renderRecipeForm};
