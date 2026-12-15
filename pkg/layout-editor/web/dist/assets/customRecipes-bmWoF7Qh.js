const __vite__mapDeps=(i,m=__vite__mapDeps,d=(m.f||(m.f=["assets/textureEditor-CeT_vd0e.js","assets/editor-shared-9DcN35R3.js","assets/recipeModelPreview-CVLqwdxj.js","assets/editor-render-c1UPZTNB.js","assets/modelPreview-DIhFm25D.js","assets/three-renderer-Bkj0TvkN.js","assets/three-core-Zmqq_Fiv.js","assets/three-addons-BFhbHlxD.js","assets/modelUnits-CUc3aYlU.js"])))=>i.map(i=>d[i]);
import{s as Z,c2 as ot}from"./editor-render-c1UPZTNB.js";import{bx as pn,cu as fn,cd as gn,cv as ht,cc as Qe,aI as Nn,c1 as bn,m as L,cw as Dn,bH as Yn,c4 as je,bL as nn,bM as Hn,bW as jn,bX as Xn,c5 as On,cx as An,cy as Fn,bK as Un,cz as qn,cA as Wn,cB as Gn,cC as Je,o as ue,bZ as Fe,bI as wt,l as W,cD as vn,ca as yt,cb as Vn,c3 as Kn,cE as Jn,cF as Qn,bB as es,cG as ts,c9 as sn,cH as ns,cI as yn,cJ as ss,cK as as,cL as os,n as hn,cM as is,c6 as cs,cs as ls,cN as ds,cO as rs,cP as ms,cQ as us,co as an,cR as ps}from"./editor-shared-9DcN35R3.js";import{w as Ve,s as Ce,h as ve}from"./editor-scene-Bkekmk7h.js";import{r as $n,a as fs,i as gs}from"./domSvgExport-DwzW19PJ.js";import{n as In}from"./main-CqsS7d5M.js";import{a as ee,u as te,f as on,b as bs}from"./modelUnits-CUc3aYlU.js";import{sanitizeUploadFileName as vs}from"./fbxTextureRename-CZchYSrG.js";import{renameMtlTextureRefs as ys,ensureObjMtllib as hs}from"./mtlTextureRename-vGs99CsZ.js";import{openRecipeModelPreview as En}from"./recipeModelPreview-CVLqwdxj.js";const wn="crDeveloperMode";function kn(){return localStorage.getItem(wn)==="1"}function $s(o){localStorage.setItem(wn,o?"1":"0")}const xn=[{id:"commonW2",title:"commonW2 · Burger大全 / 炸物 / 意面",desc:"全关卡集共用的汉堡、炸物与意面扩展菜谱库。修改会影响所有引用该库的关卡集。"},{id:"commonW3",title:"commonW3 · 沙拉 / 果汁 / 炒饭 / 汤粥 / 冰淇淋 / 布丁 / 牛奶冰沙",desc:"Web 扩展共享菜谱库（沙拉、果汁、炒饭、汤粥、冰淇淋、布丁、牛奶冰沙）。修改会影响所有引用该库的关卡集。"},{id:"commonW5",title:"commonW5 · 卷饼 / 奶茶",desc:"Web 共享菜谱库（卷饼及中间备料、奶茶四件套与热水中间产物）。修改会影响所有引用该库的关卡集。"},{id:"commonW6",title:"commonW6 · 统一菜谱",desc:"统一食材新增的成品和备料，沿用原菜谱分类。修改会影响所有引用该库的关卡集。"}];function $t(o){var n;return((n=xn.find(a=>a.id===o))==null?void 0:n.title)??o}function Sn(o,n){return o.replace(/\\/g,"/").includes(`/${n}/custom_recipes/`)}function Is(o){return o.kind==="set"?o.setName:$t(o.libraryId)}function i(o){return String(o??"").replace(/&/g,"&amp;").replace(/</g,"&lt;").replace(/>/g,"&gt;").replace(/"/g,"&quot;")}const ut=/^[A-Za-z_][A-Za-z0-9_]*$/;let Ke="";function kt(o,n){return document.body.classList.add("manage-bg"),o.innerHTML=`
    ${jn("custom-recipes")}
    <div class="manage-bar">
      <h1 class="m-title">${i(n)}</h1>
      <span style="flex:1"></span>
    </div>
    <div class="manage-content" id="cr-content"></div>
  `,Xn(),document.getElementById("cr-content")}function It(o){location.pathname!==o&&history.pushState(null,"",o)}let cn=!1;function lt(o){return{kind:"set",setName:o}}function Bn(o){return{kind:"library",libraryId:o}}function Ln(o,n,a){const r=a&&fs(a,"unified")?"unified":"all";return gs(o,a??{},r,n)}function it(o,n){if(o.kind==="set"){It(n?Fn(o.setName,n):Un(o.setName));return}It(n?qn(o.libraryId,n):Wn(o.libraryId))}async function ln(o){const n=Yn();if(n.page==="custom-recipes"&&n.libraryId){if(!kn()){await rt(o),Z("请先开启开发者模式以编辑共享菜谱库。",!1);return}const a=Bn(n.libraryId);if(n.recipeId){await dn(o,a,n.recipeId);return}await ke(o,a);return}if(n.page==="custom-recipes"&&n.setId&&n.recipeId){await dn(o,lt(n.setId),n.recipeId);return}if(n.page==="custom-recipes"&&n.setId){await ke(o,lt(n.setId));return}await rt(o)}async function dt(o){return o.kind==="set"?On(o.setName):An(o.libraryId)}async function dn(o,n,a){if(a==="new"){if(n.kind==="library"){await ke(o,n),Z("共享菜谱库不支持新建，仅可编辑已有菜谱。",!1);return}await mt(o,n,null);return}let r=[];try{r=await dt(n)}catch(g){et(g);return}const E=n.kind==="set"?r.find(g=>g.id===a&&!St(g))??r.find(g=>g.id===a)??r.find(g=>g.assetPath.replace(/\\/g,"/").endsWith("/"+a+".asset")):r.find(g=>g.id===a)??r.find(g=>g.assetPath.replace(/\\/g,"/").endsWith("/"+a+".asset"));if(!E){await ke(o,n),Z(`未找到菜谱「${a}」，已返回列表。`,!1);return}await mt(o,n,E.assetPath)}async function js(o){cn||(cn=!0,window.addEventListener("popstate",()=>void ln(o))),await ln(o)}async function rt(o){var g;It("/custom-recipes");const n=kt(o,"自定义菜谱管理");xt("加载关卡集…");let a=[];try{a=await es()}catch(b){et(b);return}Z(`共 ${a.length} 个关卡集`),n.innerHTML=`
    <div class="m-section-title">选择关卡集</div>
    <p class="modal-hint">选择要管理自定义菜谱的关卡集。首次进入会自动初始化配置。</p>
    <div class="m-grid">${a.map(b=>`
      <div class="m-card">
        <h3>${i(b.levelSetNameZH||b.setName)} <span class="muted">(${i(b.levelSetName||b.setName)})</span></h3>
        <div class="m-meta">
          标识：${i(b.setName)} · 关卡数：${b.levelCount}<br>
          作者：${i(b.author||"—")} · 版本：${i(b.version||"—")}
        </div>
        <div class="m-actions">
          ${L("管理菜谱","primary",{"data-open":i(b.setName)})}
        </div>
      </div>`).join("")||'<p class="muted">暂无关卡集</p>'}
    </div>
  `,n.querySelectorAll("[data-open]").forEach(b=>b.addEventListener("click",()=>void ke(o,lt(b.dataset.open))));const r=kn(),E=`
    <details class="cc-advanced" ${r?"open":""}>
    <summary>高级：开发者模式与共享菜谱库</summary>
    <p class="modal-hint">
      <label class="cr-dev-toggle">
        <input type="checkbox" id="cr-dev-mode" ${r?"checked":""}>
        开启开发者模式（直接修改 commonW2 / commonW3 / commonW5 / commonW6 已有菜谱；<b>影响全关卡集</b>，不支持新建/删除）
      </label>
    </p>
    ${r?`<div class="m-grid">${xn.map(b=>`
      <div class="m-card cr-dev-card">
        <h3>${i(b.title)}</h3>
        <div class="m-meta">${i(b.desc)}</div>
        <div class="m-actions">
          ${L("编辑共享库","primary",{"data-open-lib":i(b.id)})}
        </div>
      </div>`).join("")}</div>`:""}
    </details>
  `;n.insertAdjacentHTML("beforeend",E),(g=document.getElementById("cr-dev-mode"))==null||g.addEventListener("change",b=>{$s(b.target.checked),rt(o)}),n.querySelectorAll("[data-open-lib]").forEach(b=>b.addEventListener("click",()=>void ke(o,Bn(b.dataset.openLib))))}function xt(o){const n=document.getElementById("cr-content");n&&(n.innerHTML=`<p class="muted">${i(o)}</p>`),Z(o)}function et(o){const n=o instanceof Error?o.message:String(o);Z(n,!1);const a=document.getElementById("cr-content");a&&(a.innerHTML=`<div class="m-block"><h3>出错</h3><p>${i(n)}</p></div>`)}function ct(o){return`/api/custom-recipes/icon?assetPath=${encodeURIComponent(o.assetPath)}`}function St(o){const n=o.assetPath.replace(/\\/g,"/");return n.includes("/commonW2/")||n.includes("/commonW3/")||n.includes("/commonW5/")||n.includes("/commonW6/")}function Et(o,n){return`<img class="food-icon" loading="lazy" src="${n?`/icons/${o}/${encodeURIComponent(n)}.png`:"/icons/_placeholder.png"}" alt="" onerror="this.onerror=null;this.src='/icons/_placeholder.png'">`}function Es(o){return In(o)}async function ke(o,n){var Ze,tt,le,Ue,qe,nt;const a=n.kind==="library",r=n.kind==="set"?n.setName:"";it(n);const E=kt(o,a?`开发者 · ${i($t(n.libraryId))}`:`自定义菜谱 · ${i(r)}`);xt("加载菜谱配置…");let g,b,I=[],C=new Map,Y=new Map,O=[];try{[g,b]=await Promise.all([a?ht(n.libraryId):Qe(r),dt(n)]);const y=a?await fn(n.libraryId).catch(()=>null):await gn(r).catch(()=>null);for(const M of(y==null?void 0:y.platingContainers)??[])Y.set(M.id,M.nameZh||M.id);let f=!1;const[m,c]=await Promise.all([pn(n.kind==="set"?n.setName:void 0).catch(()=>(f=!0,[])),a?Promise.resolve([]):bn(r).catch(()=>[])]);I=c;for(const M of m)C.set(M.id,M.nameZh);f&&Z("⚠️ 食材数据加载失败（/api/catalog/ingredients），卡片可能缺少食材图标")}catch(y){et(y);return}const X=(y,f)=>Ln(y,C.get(y),f);function N(){return a?b:b.filter(y=>!St(y))}Z(`${N().length} 个菜谱 · UID前缀：${g.uidPrefix}`);const t=g.categories??[],A=a?t:t.filter(y=>y.id!=="burger");function pe(y){return y.zh||Je(y.id)}let H=A.some(y=>y.id===Ke)?Ke:"",J="";const ye=g.subcategories??[];function k(y,f){const m=ye.find(c=>c.parent===y&&c.id===f);return(m==null?void 0:m.zh)||f}function D(y,f){const m=ye.find(c=>c.parent===y&&c.id===f);return(m==null?void 0:m.order)??999}let ne="",ie="all",R=!1,q=!1,fe=!1;function ge(y){const f=Es(y);return!f.ingredients&&f.compositionIds&&(f.ingredients=f.compositionIds.filter(m=>C.has(m))),f}O=Mn(b,I,null,a?void 0:r,a?n.libraryId:void 0).allRecipeLikes;function he(){const y=N();let f=H?y.filter(c=>c.category===H):y;if(H&&J&&(f=f.filter(c=>(c.subcategory??"")===J)),R&&(f=f.filter(c=>c.score<=0)),q&&(f=f.filter(c=>c.type==="Mixed")),fe&&(f=f.filter(c=>c.score>0)),ie!=="all"){const c=[0,20,40,60,80,100,120];f=f.filter(M=>ie==="other"?!c.includes(M.score??0):(M.score??0)===ie)}const m=ne.trim().toLowerCase();return m&&(f=f.filter(c=>{const M=(c.ingredients??[]).flatMap(de=>[de,C.get(de)??"",X(de,c)]);return[c.nameZh,c.nameEn??"",c.id,...M].join(" ").toLowerCase().includes(m)})),f}function Q(){const y=he();if(y.length===0)return a&&N().length===0?`<div class="m-block"><h3>共享库为空</h3><p class="muted">${i(n.libraryId)} 下未扫描到任何菜谱资产。</p></div>`:N().length===0&&ne===""&&H===""?((async()=>{const m=document.getElementById("cr-grid");if(!(!m||m.dataset.diag)){m.dataset.diag="1";try{const c=await ts(r).catch(()=>null);if(!c){m.innerHTML=`<div class="m-block">
                <h3>暂无菜谱</h3>
                <p class="muted">桥接不支持诊断接口（旧版本）。若磁盘 <code>Assets/LevelSets/${i(r)}/custom_recipes/</code> 下已有菜谱，请：
                <b>在 Unity 中 Tools → Layout Editor → 停止服务 → 启动服务</b>（或重启 Unity 重新编译），再刷新本页。</p>
              </div>`;return}const M=c.dirExists?`磁盘上检测到 <b>${c.fsAssets.length}</b> 个 .asset 文件，扫描命中 <b>${c.scannedCount}</b> 个自定义菜谱，成功加载 <b>${c.loadedCount}</b> 个。`:"目录不存在，尚未创建任何菜谱。",F=c.scannedCount>0&&c.loadedCount===0?'<p class="mp-status err">⚠️ 文件存在但资产加载失败（CustomRecipeSO 类型未加载）。请重启 Unity 并确认 Console 无编译错误。</p>':c.scannedCount===0&&c.fsAssets.length>0?'<p class="mp-status err">⚠️ 文件系统有资产但脚本 guid 不匹配（可能是旧版脚本/副本）。</p>':"";m.innerHTML=`<div class="m-block">
              <h3>暂无菜谱</h3>
              <p class="muted">${M}</p>
              ${F}
              <p class="muted small" style="margin-top:8px">点击右上角「+ 新建菜谱」开始创建；若已创建但未显示，请重启 Unity 桥（Tools → Layout Editor → 停止服务 → 启动服务）后刷新。</p>
            </div>`}catch{m.innerHTML='<div class="m-block"><h3>暂无菜谱</h3><p class="muted">点击右上角「+ 新建菜谱」开始创建。</p></div>'}}})(),'<p class="muted">加载中…</p>'):a?'<p class="muted">没有匹配的菜谱。</p>':'<p class="muted">没有匹配的菜谱。点击右上角「+ 新建菜谱」开始创建。</p>';const f=m=>{let c;try{const Ie=ge(m);c=$n(Ie,{allRecipes:O,ingredientName:_e=>X(_e,Ie),iconSrc:()=>ct(m)})}catch(Ie){c=`<div class="m-card"><h3>${i(m.nameZh)}</h3><p class="muted">卡片渲染失败：${i(Ie.message)}</p></div>`}const M=t.find(Ie=>Ie.id===m.category),F=m.platingStepId?Y.get(m.platingStepId):"",de=(m.compositionIds??[]).length,ae=m.optionalKind==="burger"||m.optionalKind==="pizza"||m.optionalKind==="sandwich",re=!!m.isFinishedBurger,xe=ae||re;return`
      <div class="cr-card-wrap">
        <div class="cr-card-inner">${c}</div>
        <div class="cr-card-foot">
          <span class="cr-cat-tag">${i(pe(M??{id:m.category,zh:Je(m.category),en:m.category}))}</span>
          ${F?`<span class="cr-cat-tag cr-plate-tag" title="装盘容器">🍽 ${i(F)}</span>`:""}
          <span class="muted small">${m.optionalKind==="sandwich"?"三明治组装":ae?"组装定义":re?"成品汉堡":"菜谱"} · 组成 ${de} 项</span>
          <details class="cc-advanced"><summary>高级：编号</summary><span class="muted small">UID ${m.uID}</span></details>
          <span style="flex:1"></span>
          ${m.previewable??m.hasModel?L("👁","small",{"data-preview":i(m.assetPath),title:"3D 模型在线预览"}):""}
          ${a?L("编辑","small",{"data-edit":i(m.assetPath)}):m.optionalKind==="sandwich"?L("🥪 工作台","small",{"data-goto-sandwich":i(m.id),title:"在三明治工作台编辑 toast/夹心/酱料"}):xe?L("🍔 工作台","small",{"data-goto-burger":"",...re?{"data-burger-product":i(m.id)}:{},title:re?"在汉堡工作台载入并编辑此成品汉堡":"组装定义的可选夹心与堆叠模型在汉堡工作台中管理"}):L("编辑","small",{"data-edit":i(m.assetPath)})}
          ${a?"":L("删除","small",{"data-del":i(m.assetPath)},"danger")}
        </div>
      </div>`};return`<div class="rl-grid">${y.map(f).join("")}</div>`}function G(){const y=N();return`
      ${je("全部",H==="",{"data-cat":""},"cr-cat-chip",` <span class="rl-cnt">${y.length}</span>`)}
      ${A.map(f=>{const m=y.filter(c=>c.category===f.id).length;return je(`${i(pe(f))} `,H===f.id,{"data-cat":i(f.id)},"cr-cat-chip",`<span class="rl-cnt">${m}</span>`)}).join("")}
      ${a?"":`<span class="cr-cat-tools">
        ${L("+ 新建分类","default",{id:"cr-new-cat"})}
        ${A.length>0?L("管理分类","default",{id:"cr-manage-cat"}):""}
      </span>`}`}function Te(){if(!H)return"";const y=N().filter(M=>M.category===H),f=new Map;for(const M of y){const F=M.subcategory??"";F&&f.set(F,(f.get(F)??0)+1)}if(f.size===0)return"";const m=y.filter(M=>!(M.subcategory??"")).length,c=[...f.entries()].sort((M,F)=>D(H,M[0])-D(H,F[0])||M[0].localeCompare(F[0]));return`
      ${je("全部",J==="",{"data-sub":""},"cr-sub-chip",` <span class="rl-cnt">${y.length}</span>`)}
      ${c.map(([M,F])=>je(`${i(k(H,M))} `,J===M,{"data-sub":i(M)},"cr-sub-chip",`<span class="rl-cnt">${F}</span>`)).join("")}
      ${m>0?`<span class="muted small">未分子类 ${m}</span>`:""}`}const $e=a?`<div class="m-block cr-dev-banner"><b>⚠️ 开发者模式</b>：正在编辑 <b>${i($t(n.libraryId))}</b>。保存会立即影响所有引用该库的关卡集；仅支持修改已有菜谱，不支持新建或删除。</div>`:"",Xe=a?"":`
      ${L("🍞 统一面包皮","default",{id:"cr-unify-bun",title:"把本关卡集自定义菜谱里的汉堡面包皮统一换成同一种"})}
      ${L("📦 资产瘦身","default",{id:"cr-optimize-assets",title:"只调 .meta 导入参数（贴图分辨率/网格精度）缩小导出包；不改源 FBX/PNG"})}
      ${L("🥩 夹心工作台","default",{id:"cr-new-filling",title:"夹心 = 0 分自定义菜谱，做好后可在汉堡工作台选用"})}
      ${L("🥪 三明治工作台","default",{id:"cr-new-sandwich",title:"CustomRecipeOptionalSandwichSO：toast + 夹心 + 酱料"})}
      ${L("🍔 新增汉堡菜谱","default",{id:"cr-new-burger"})}
      ${L("+ 新建菜谱","primary",{id:"cr-new-recipe"})}`;E.innerHTML=`
    ${$e}
    <div class="m-actions-row">
      ${L(`← ${a?"返回":"返回关卡集列表"}`,"default",{id:"cr-back"})}
      <span class="muted">${a?`共享库：<b>${i(n.libraryId)}</b>`:`当前关卡集：<b>${i(r)}</b>`}</span>
      <span style="flex:1"></span>
      ${Xe}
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
      ${je("🥣 搅拌物",q,{"data-state":"mixed",title:"只看 Mixed 搅拌类菜谱（可与其他状态叠加 = 交集）"},"cr-state-chip")}
      ${je("🍽 成品",fe,{"data-state":"finished",title:"只看可点单的成品菜（score>0，可与其他状态叠加 = 交集）"},"cr-state-chip")}
    </div>
    <div class="cr-toolbar cr-cat-bar" id="cr-cat-chips">${G()}</div>
    <div class="cr-toolbar cr-sub-bar" id="cr-sub-chips">${Te()}</div>
    <div id="cr-grid">${Q()}</div>
  `;function p(){(async()=>{Ce("加载…");try{[g,b]=await Promise.all([a?ht(n.libraryId):Qe(r),dt(n)])}catch(y){et(y);return}finally{ve()}Z(`${N().length} 个菜谱 · UID前缀：${g.uidPrefix}`),document.getElementById("cr-cat-chips").innerHTML=G(),ce(),se(),document.getElementById("cr-grid").innerHTML=Q(),V()})()}function _(){var y,f;(y=document.getElementById("cr-search"))==null||y.addEventListener("input",m=>{ne=m.target.value,document.getElementById("cr-grid").innerHTML=Q(),V()}),(f=document.getElementById("cr-score-filter"))==null||f.addEventListener("change",m=>{const c=m.target.value;ie=c==="all"?"all":c==="other"?"other":Number(c),document.getElementById("cr-grid").innerHTML=Q(),V()}),document.querySelectorAll(".cr-state-chip").forEach(m=>{m.addEventListener("click",()=>{m.dataset.state==="intermediate"?R=!R:m.dataset.state==="mixed"?q=!q:m.dataset.state==="finished"&&(fe=!fe),m.classList.toggle("active"),document.getElementById("cr-grid").innerHTML=Q(),V()})})}function se(){const y=document.getElementById("cr-sub-chips");y&&(y.innerHTML=Te(),y.style.display=y.innerHTML.trim()?"":"none",ze())}function ze(){document.querySelectorAll(".cr-sub-chip").forEach(y=>{y.addEventListener("click",()=>{J=y.dataset.sub??"",se(),document.getElementById("cr-grid").innerHTML=Q(),V()})})}function ce(){var y,f;document.querySelectorAll(".cr-cat-chip").forEach(m=>{m.addEventListener("click",()=>{H=m.dataset.cat??"",Ke=H,J="",document.getElementById("cr-cat-chips").innerHTML=G(),ce(),se(),document.getElementById("cr-grid").innerHTML=Q(),V()})}),a||((y=document.getElementById("cr-new-cat"))==null||y.addEventListener("click",()=>Cs(r,m=>{Ke=m??"",ke(o,n)})),(f=document.getElementById("cr-manage-cat"))==null||f.addEventListener("click",()=>Rn(r,g.categories,()=>void ke(o,n))))}function V(){var y;(y=document.getElementById("cr-new-sandwich"))==null||y.addEventListener("click",()=>{location.assign(sn(r))}),document.querySelectorAll("[data-goto-sandwich]").forEach(f=>f.addEventListener("click",()=>location.assign(sn(r,f.dataset.gotoSandwich||void 0)))),document.querySelectorAll("[data-goto-burger]").forEach(f=>f.addEventListener("click",()=>{const m=f.dataset.burgerProduct;location.assign(nn(r,m||void 0))})),document.querySelectorAll("[data-edit]").forEach(f=>f.addEventListener("click",()=>{const m=f.dataset.edit,c=b.find(F=>F.assetPath===m),M=(c==null?void 0:c.id)??(m.split("/").pop()??"").replace(/\.asset$/,"");it(n,M||"new"),mt(o,n,m)})),document.querySelectorAll("[data-preview]").forEach(f=>f.addEventListener("click",()=>{const m=f.dataset.preview,c=b.find(F=>F.assetPath===m),M=c&&c.modelScale>0?c.modelScale:1;En(m,m.split("/").pop()??m,{readonly:a?!1:void 0,fitTarget:(c==null?void 0:c.platingStepId)==="Glass"?"cup":"plate",scale:(c==null?void 0:c.modelScale)??1,rotationX:(c==null?void 0:c.modelRotationX)??0,rotationY:(c==null?void 0:c.modelRotationY)??0,rotationZ:(c==null?void 0:c.modelRotationZ)??0,positionX:(c==null?void 0:c.modelPositionX)??0,positionY:(c==null?void 0:c.modelPositionY)??0,positionZ:(c==null?void 0:c.modelPositionZ)??0,pivotX:(c==null?void 0:c.modelPivotX)??0,pivotY:(c==null?void 0:c.modelPivotY)??0,pivotZ:(c==null?void 0:c.modelPivotZ)??0,unitySize:c&&c.boundsSizeX!=null&&c.boundsSizeY!=null&&c.boundsSizeZ!=null?{x:c.boundsSizeX/M,y:c.boundsSizeY/M,z:c.boundsSizeZ/M,minY:((c.boundsMinY??0)-(c.modelPositionY??0))/M}:void 0,boundsMinY:c==null?void 0:c.boundsMinY})})),a||document.querySelectorAll("[data-del]").forEach(f=>f.addEventListener("click",()=>Ls(o,n,f.dataset.del,p)))}_(),ce(),se(),V(),(Ze=document.getElementById("cr-back"))==null||Ze.addEventListener("click",()=>void rt(o)),a||((tt=document.getElementById("cr-unify-bun"))==null||tt.addEventListener("click",()=>ks(r,p)),(le=document.getElementById("cr-optimize-assets"))==null||le.addEventListener("click",()=>void Bs(r)),(Ue=document.getElementById("cr-new-burger"))==null||Ue.addEventListener("click",()=>{location.assign(nn(r))}),(qe=document.getElementById("cr-new-filling"))==null||qe.addEventListener("click",()=>{location.assign(Hn(r))}),(nt=document.getElementById("cr-new-recipe"))==null||nt.addEventListener("click",()=>{it(n,"new"),mt(o,n,null,H?{category:H}:void 0)}))}function ws(o){return o===yn?"Burger大全规范面皮；与核心面包 IngredientOrderNode uID 同为 16088，订单匹配等价。":o===rs?"主线核心面包，不引入额外 DLC 依赖；与 DLC8 面皮 uID 16088 等价。":o===ms?"⚠️ 未经 uID 实测，不在核心面包/DLC8 面皮的等价组内 —— 已有食材箱可能接不上订单。":""}function rn(o){const n=new Map;for(const a of o){let r=n.get(a.assetPath);r||(r={assetPath:a.assetPath,id:a.id,nameZh:a.nameZh,isAssembly:a.isAssembly,isFinishedBurger:a.isFinishedBurger,bunIds:[],layers:0},n.set(a.assetPath,r)),r.bunIds.includes(a.bunId)||r.bunIds.push(a.bunId),r.layers++}return[...n.values()].sort((a,r)=>a.nameZh.localeCompare(r.nameZh,"zh"))}async function ks(o,n){var q,fe,ge,he,Q,G,Te,$e,Xe;Ce("扫描面包皮…");let a;try{a=await ns(o)}catch(p){Z(p instanceof Error?p.message:String(p),!1);return}finally{ve()}const r=rn(a.usages),E=rn(a.sharedUsages),g=new Map(a.buns.map(p=>[p.id,p])),b=p=>{var _;return((_=g.get(p))==null?void 0:_.nameZh)??p};if(r.length===0){ue("🍞 统一面包皮",`<p class="modal-hint">关卡集 <b>${i(o)}</b> 的 <code>custom_recipes/</code> 里没有引用汉堡面包皮的自定义菜谱，无需统一。</p>
       ${E.length>0?`<p class="muted small">（commonW2 共享库里有 ${E.length} 道含面包的汉堡，属全关卡集共用资产，本工具不会修改。）</p>`:""}`,L("关闭","default",{"data-close":""})),(q=document.querySelector("[data-close]"))==null||q.addEventListener("click",W);return}const I=a.buns.filter(p=>p.bundleAvailable!==!1);let C=((fe=I.find(p=>p.id===yn))==null?void 0:fe.id)??((ge=I[0])==null?void 0:ge.id)??((he=a.buns[0])==null?void 0:he.id)??"";const Y=new Set,O=p=>p.bunIds.length===1&&p.bunIds[0]===C,X=()=>r.filter(p=>!O(p)),N=()=>X().filter(p=>!Y.has(p.assetPath)),t=()=>a.buns.map(p=>{const _=p.bundleAvailable===!1,se=ws(p.id);return`<label class="bs-target${_?" disabled":""}${p.id===C?" active":""}">
          <input type="radio" name="bs-target" value="${i(p.id)}" ${p.id===C?"checked":""} ${_?"disabled":""}>
          ${Et("ingredients",p.id)}
          <span class="bs-target-text">
            <b>${i(p.nameZh)}</b> <span class="muted small">${i(p.id)}${p.bundleName?` · ${i(p.bundleName)}`:""}</span>
            ${_?'<span class="mp-status err">bundle 未就绪，不可选</span>':""}
            ${se?`<span class="muted small bs-note">${i(se)}</span>`:""}
          </span>
        </label>`}).join(""),A=()=>r.map(p=>{const _=O(p),se=!_&&!Y.has(p.assetPath),ze=p.isAssembly?"组装定义":p.isFinishedBurger?"成品汉堡":"菜谱",ce=p.bunIds.map(V=>i(b(V))).join(" / ");return`<label class="bs-row${_?" done":""}">
          <input type="checkbox" class="bs-cb" value="${i(p.assetPath)}" ${se?"checked":""} ${_?"disabled":""}>
          <span class="bs-row-main">
            <b>${i(p.nameZh)}</b>
            <span class="muted small">${i(p.id)} · ${ze} · ${p.layers} 层面包</span>
          </span>
          <span class="bs-row-swap">${_?`<span class="muted">已是 ${i(b(C))}</span>`:`${ce} <b>→</b> ${i(b(C))}`}</span>
        </label>`}).join(""),pe=()=>E.length===0?"":`<details class="bs-shared">
      <summary>不可修改的 ${E.length} 项（commonW2 共享库）</summary>
      <p class="muted small">commonW2「🍔 Burger大全」是<b>全关卡集共用</b>的共享库，改它会污染所有关卡集，后端会硬拒。
      官方汉堡（Burger_Plain_SO 等）的面包锁死在游戏 bundle 内是 DLC2 面皮，同样无法更改。</p>
      <div class="bs-shared-list">${E.map(p=>`<div class="muted small">${i(p.nameZh)} <span>${i(p.bunIds.map(b).join(" / "))}</span></div>`).join("")}</div>
    </details>`,H=`
    <p class="modal-hint">把关卡集 <b>${i(o)}</b> 的 <code>custom_recipes/</code> 内自定义菜谱的汉堡面包皮统一换成同一种（成品汉堡的组成层 + 本地组装定义的 bunSO）。</p>
    <div class="m-section-title">目标面包皮</div>
    <div class="bs-targets" id="bs-targets">${t()}</div>
    <div class="m-section-title bs-head">受影响的菜谱 <span class="muted small" id="bs-count"></span>
      <span style="flex:1"></span>
      ${L("全选","small",{id:"bs-all"})}
      ${L("全不选","small",{id:"bs-none"})}
    </div>
    <div class="bs-rows" id="bs-rows">${A()}</div>
    ${pe()}
    <div class="bs-remind">
      <b>替换后需要你自己做的两件事（本工具不联动）：</b>
      <ol>
        <li>对<b>引用了这些菜谱的关卡</b>各重存一次菜谱 —— 才会重算 <code>BurgerOptional.bunSO</code>、补全 DLC 匹配表、重建 bundle 依赖。</li>
        <li>检查这些关卡场景里的<b>食材箱</b>是否还给着旧面包皮，需要的话自行替换。</li>
      </ol>
    </div>
    <p class="mp-status" id="bs-status"></p>
  `;ue("🍞 统一面包皮",H,`${L("取消","default",{id:"bs-cancel"})}${L("执行替换","primary",{id:"bs-apply"})}`,{closeOnBackdrop:!1}),(Q=document.querySelector(".modal-panel"))==null||Q.classList.add("wide");const J=document.getElementById("bs-rows"),ye=document.getElementById("bs-count"),k=document.getElementById("bs-apply"),D=document.getElementById("bs-status");function ne(){const p=N().length,_=r.length-X().length;ye.textContent=`已选 ${p} / 待替换 ${X().length}${_>0?` · ${_} 项已是目标`:""}`,k.disabled=p===0,k.textContent=p>0?`执行替换（${p} 道）`:"执行替换"}function ie(){J.querySelectorAll(".bs-cb").forEach(p=>p.addEventListener("change",()=>{p.checked?Y.delete(p.value):Y.add(p.value),ne()}))}function R(){J.innerHTML=A(),ie(),ne()}(G=document.getElementById("bs-targets"))==null||G.addEventListener("change",p=>{const _=p.target;_.name==="bs-target"&&(C=_.value,document.getElementById("bs-targets").innerHTML=t(),R())}),(Te=document.getElementById("bs-all"))==null||Te.addEventListener("click",()=>{Y.clear(),R()}),($e=document.getElementById("bs-none"))==null||$e.addEventListener("click",()=>{for(const p of X())Y.add(p.assetPath);R()}),(Xe=document.getElementById("bs-cancel"))==null||Xe.addEventListener("click",W),k.addEventListener("click",()=>{(async()=>{const p=N();if(p.length!==0){k.disabled=!0,D.textContent="替换中…",D.className="mp-status";try{const _=await ss({setName:o,targetBunId:C,assetPaths:p.map(ce=>ce.assetPath)});W();const se=_.warnings.length>0?` · ${_.warnings.join(" ")}`:"",ze=_.skipped.length>0?` · 跳过 ${_.skipped.length} 项`:"";Z(`已把 ${_.changed} 道菜谱的 ${_.layers} 个面包层换成「${b(C)}」${ze}${se}`,!0),n()}catch(_){k.disabled=!1,D.textContent=_ instanceof Error?_.message:String(_),D.className="mp-status err"}}})()}),R()}const xs=[128,256,512,1024],Ss=[{id:"off",label:"关闭（体积最大）"},{id:"low",label:"Low（轻度量化）"},{id:"medium",label:"Medium（推荐）"},{id:"high",label:"High（体积最小）"}];function mn(o){return o.map(n=>`${n.key}×${n.count}`).join("、")}async function Bs(o){var J,ye;Ce("扫描资产…");let n;try{n=await as(o)}catch(k){Z(k instanceof Error?k.message:String(k),!1);return}finally{ve()}if(!n.dirExists||n.textures.length===0&&n.models.length===0){ue("📦 资产瘦身",`<p class="modal-hint">关卡集 <b>${i(o)}</b> 的 <code>custom_recipes/</code> 里没有可调整的贴图或模型。</p>`,L("关闭","default",{"data-close":""})),(J=document.querySelector("[data-close]"))==null||J.addEventListener("click",W);return}const a=n.textures.filter(k=>k.isIcon),r=n.textures.filter(k=>!k.isIcon),E=new Map;for(const k of n.textures)E.set(k.maxTextureSize,(E.get(k.maxTextureSize)??0)+1);const g=mn([...E.entries()].sort((k,D)=>D[0]-k[0]).map(([k,D])=>({key:String(k),count:D}))),b=new Map;for(const k of n.models)b.set(k.meshCompression,(b.get(k.meshCompression)??0)+1);const I=mn([...b.entries()].map(([k,D])=>({key:k,count:D}))),C=n.models.reduce((k,D)=>k+Math.max(D.triangles,0),0),Y=n.models.filter(k=>k.triangles<0).length,O=n.models.length===0?"":`合计约 ${(C/1e3).toFixed(1)}k 三角形${Y>0?`（${Y} 个已关读写不可读）`:""}`,X=k=>xs.map(D=>`<option value="${D}"${D===k?" selected":""}>${D}</option>`).join(""),N=k=>Ss.map(D=>`<option value="${D.id}"${D.id===k?" selected":""}>${D.label}</option>`).join(""),t=(k,D,ne)=>`
    <label style="display:flex;align-items:center;gap:12px;margin:8px 0">
      <span style="flex:1">${D}</span>
      <select id="${k}" class="rl-select" style="min-width:160px">${ne}</select>
    </label>`,A=`
    <p class="modal-hint">只调整 <b>${i(o)}</b> 的 <code>custom_recipes/</code> 内资产的<b>导入参数（.meta）</b>：源 FBX/PNG 不动、GUID 不变、引用不受影响；<b>重新导出关卡集</b>后产物体积变小。已达标的资产不会被重导入。</p>
    <div class="m-section-title">当前资产</div>
    <div class="muted small" style="margin-bottom:4px">贴图 ${n.textures.length} 张（材质 ${r.length} + 图标 ${a.length}）· 当前档位：${i(g)}</div>
    ${n.models.length>0?`<div class="muted small">模型 ${n.models.length} 个 · ${i(O)} · 精度：${i(I)}</div>`:""}
    <div class="m-section-title">目标档位</div>
    ${t("ao-tex","材质贴图（base_color / normal / roughness / metallic …）",X(256))}
    ${t("ao-icon","图标（_Icon.png，游戏内点单 UI）",X(256))}
    ${t("ao-mesh","模型网格精度（顶点量化 + 关读写副本 + 网格优化）",N("medium"))}
    <p class="muted small">提示：贴图是体积大头（2048→256 约缩小 98%）；Unity 导入参数没有真正的「减面」，网格只做顶点数据量化。压缩后编辑器内贴图会变糊，属正常现象。</p>
    <p class="mp-status" id="ao-status"></p>
  `;ue("📦 资产瘦身",A,`${L("取消","default",{id:"ao-cancel"})}${L("执行瘦身","primary",{id:"ao-apply"})}`,{closeOnBackdrop:!1}),(ye=document.getElementById("ao-cancel"))==null||ye.addEventListener("click",W);const pe=document.getElementById("ao-apply"),H=document.getElementById("ao-status");pe.addEventListener("click",()=>{(async()=>{var ie;const k=Number(document.getElementById("ao-tex").value),D=Number(document.getElementById("ao-icon").value),ne=document.getElementById("ao-mesh").value;pe.disabled=!0,H.textContent="瘦身中（贴图/模型重导入，可能需要几十秒）…",H.className="mp-status";try{const R=await os({setName:o,textureMaxSize:k,iconMaxSize:D,meshCompression:ne});W();const q=R.skipped.length>0?` · 跳过 ${R.skipped.length} 项`:"",fe=R.details.length>0?`<details style="margin-top:8px"><summary>查看逐项变更（${R.details.length}）</summary>
               <div style="max-height:240px;overflow:auto">${R.details.map(G=>`<div class="muted small" style="font-family:monospace;word-break:break-all">${i(G)}</div>`).join("")}</div></details>`:"",ge=R.skipped.length>0?`<details style="margin-top:8px"><summary>跳过 ${R.skipped.length} 项（含原因）</summary>
               <div style="max-height:160px;overflow:auto">${R.skipped.map(G=>`<div class="muted small" style="font-family:monospace;word-break:break-all">${i(G)}</div>`).join("")}</div></details>`:"",he=R.texturesChanged===0&&R.modelsChanged===0&&R.skipped.length===0,Q=he?"全部资产已达标，无需调整。":`已调整 ${R.texturesChanged} 张贴图、${R.modelsChanged} 个模型的导入参数${q}。<b>重新导出关卡集</b>后产物体积变小。`;ue(he?"📦 资产瘦身":"📦 资产瘦身完成",`<p class="modal-hint">${Q}</p>${fe}${ge}`,L("关闭","default",{"data-close":""})),(ie=document.querySelector("[data-close]"))==null||ie.addEventListener("click",W),Z(he?"资产瘦身：全部资产已达标。":`资产瘦身完成：贴图 ×${R.texturesChanged}，模型 ×${R.modelsChanged}${q}`,!0)}catch(R){pe.disabled=!1,H.textContent=R instanceof Error?R.message:String(R),H.className="mp-status err"}})()})}function un(o){const n=/custom_recipes\/([^/]+)\/[^/]+\.asset$/i.exec(o.replace(/\\/g,"/"));return n?n[1]:""}function Cn(o,n){return n?o.replace(/\\/g,"/").includes(`/LevelSets/${n}/custom_recipes/`):!1}function Mn(o,n,a,r,E){const g=[],b=new Set,I=new Set,C=[],Y=new Set,O=t=>{St(t)&&(!E||!Sn(t.assetPath,E))||a&&t.assetPath===a||b.has(t.id)||(b.add(t.id),I.add(t.id),g.push({id:t.id,nameZh:t.nameZh,nameEn:t.nameEn,score:t.score,cookingStepId:t.cookingStepId,hasIcon:t.hasIcon,assetPath:t.assetPath,source:"levelset",recipeType:t.type||"custom",category:t.category||un(t.assetPath),ingredients:t.ingredients}))},X=t=>{if(a&&t.assetPath===a||b.has(t.id))return;b.add(t.id),I.add(t.id);const A=!!(t.isCustom&&t.group==="levelset"&&(!r||Cn(t.assetPath,r)));g.push({id:t.id,nameZh:t.nameZh,nameEn:t.nameEn,score:t.score??0,cookingStepId:t.cookingStep??"",hasIcon:t.icon!==!1,assetPath:t.assetPath,source:A?"levelset":"official",recipeType:t.type??(A?"custom":"other"),category:A?un(t.assetPath):"",ingredients:t.ingredients??[]})},N=t=>{!t.id||Y.has(t.id)||(Y.add(t.id),C.push(t))};for(const t of o)O(t),(!a||t.assetPath!==a)&&N(In(t));for(const t of Gn(n))X(t),(!a||t.assetPath!==a)&&N(t.isCustom?{...t,isCustom:!0,intermediate:!1}:t);return g.sort((t,A)=>(t.source==="levelset"?0:1)-(A.source==="levelset"?0:1)||t.score-A.score||t.nameZh.localeCompare(A.nameZh,"zh")),{subItems:g,recipeIdSet:I,allRecipeLikes:C,scopeSetName:r,scopeLibraryId:E}}async function mt(o,n,a,r){var _t,Nt,Dt,Yt,Ht,jt,Xt,Ot,At,Ft,Ut,qt,Wt,Gt,Vt,Kt,Jt,Qt,en;const E=typeof n=="string"?lt(n):n,g=E.kind==="library",b=E.kind==="set"?E.setName:"",I=a!=null;if(g&&!I){await ke(o,E),Z("共享菜谱库不支持新建。",!1);return}const C=(r==null?void 0:r.mode)==="filling",Y=kt(o,g?`开发者 · 编辑 ${i(Is(E))}`:I?C?"编辑夹心":"编辑菜谱":C?"🥩 新建夹心":"新建菜谱");xt("加载参考数据…");let O=[],X,N,t,A=[],pe=[];const H={cookingSteps:[],platingSteps:[],platingContainers:[],icons:[],reusableModels:[],ingredients:[]};try{[O,X,N]=await Promise.all([pn(E.kind==="set"?E.setName:void 0).catch(()=>[]),g?fn(E.libraryId).catch(()=>H):gn(b).catch(()=>H),g?ht(E.libraryId):Qe(b)]),O=Nn(O),[A,pe]=await Promise.all([dt(E).catch(()=>[]),bn(b).catch(()=>[])]),I&&(t=A.find(e=>e.assetPath===a),t&&it(E,t.id))}catch(e){et(e),ve();return}ve();const J=Mn(A,pe,I?a:null,g?void 0:b,g?E.libraryId:void 0),{subItems:ye,recipeIdSet:k,allRecipeLikes:D,scopeSetName:ne,scopeLibraryId:ie}=J,R=new Map,q=new Map;for(const e of(t==null?void 0:t.compositionIds)??[]){const s=k.has(e)?q:R;s.set(e,(s.get(e)??0)+1)}const fe=!I,ge=(t==null?void 0:t.recipeName)??"",he=(t==null?void 0:t.nameZh)??"",Q=(t==null?void 0:t.nameEn)??"",G=(t==null?void 0:t.category)??(r==null?void 0:r.category)??(C?"burger_filling":((_t=N.categories)==null?void 0:_t.length)>0?N.categories[0].id:""),Te=(t==null?void 0:t.score)??(r==null?void 0:r.score)??0,$e=(t==null?void 0:t.type)??(C||(r==null?void 0:r.score)===0?"Cooked":"Composite"),Xe=(t==null?void 0:t.cookingStepId)??"",p=(t==null?void 0:t.cookingStepIconId)??"",_=(t==null?void 0:t.platingStepId)??(C?"Plate":""),se=(t==null?void 0:t.mixingIconId)??"",ze="",ce=g?N.categories??[]:(N.categories??[]).filter(e=>e.id!=="burger"),V=new Map;for(const e of O)V.set(e.id,e);const Ze=e=>{var s;return Ln(e,(s=V.get(e))==null?void 0:s.nameZh,t)},tt=O.length===0,le=new Map;for(const e of ye)le.set(e.id,e);function Ue(e){return e.zh||Je(e.id)}function qe(){if(!t||t.boundsSizeX==null||t.boundsSizeY==null||t.boundsSizeZ==null)return;const e=t.modelScale>0?t.modelScale:1;return{x:t.boundsSizeX/e,y:t.boundsSizeY/e,z:t.boundsSizeZ/e,minY:((t.boundsMinY??0)-(t.modelPositionY??0))/e}}function nt(){let e=ce.map(u=>`<option value="${i(u.id)}" ${u.id===G?"selected":""}>${i(Ue(u))}</option>`).join("");return!ce.some(u=>u.id===G)&&G&&(e+=`<option value="${i(G)}" selected>${i(Je(G))}</option>`),`<select id="cr-type-cat" class="m-select"${g?" disabled":""}>${e}</select>`}function y(e,s,u){const d=new Map;for(const l of e)d.has(l.id)||d.set(l.id,l.nameZh||l.id);return`<select id="${u}" class="m-select">
      <option value="">— 不设置 —</option>
      ${[...d.entries()].map(([l,v])=>`<option value="${i(l)}" ${l===s?"selected":""}>${i(v)} (${i(l)})</option>`).join("")}
    </select>`}function f(){const e=[];for(const[s,u]of R)for(let d=0;d<u;d++)e.push(s);for(const[s,u]of q)for(let d=0;d<u;d++)e.push(s);return e}function m(e,s,u){const d=u>0,l=d?`<div class="cp-count">
          <button type="button" class="cp-step" data-cpdec data-cpid="${i(e)}" data-cpsub="${s?1:0}">−</button>
          <span class="cp-num">${u}</span>
          <button type="button" class="cp-step" data-cpinc data-cpid="${i(e)}" data-cpsub="${s?1:0}">＋</button>
        </div>`:"";if(s){const x=le.get(e);if(!x)return"";const U=x.score<=0?'<span class="cr-badge-inter">中间产物</span>':'<span class="cr-badge-done">成品菜</span>',K=x.source==="levelset"?ct(x):`/icons/recipes/${encodeURIComponent(x.id)}.png`,we=x.source==="levelset"?"本关卡集":"官方";return`<div class="pick-card cp-card${d?" selected":""}" data-cpid="${i(e)}" data-cpsub="1" title="${i(x.id)}">
        <span class="pc-head"><img class="food-icon" loading="lazy" src="${i(K)}" alt="" onerror="this.onerror=null;this.src='/icons/_placeholder.png'" /><span class="pc-name">${i(x.nameZh)}${U}${x.nameEn?` <span class="muted pc-en">${i(x.nameEn)}</span>`:""}</span></span>
        <span class="muted small">${x.cookingStepId?i(x.cookingStepId):"无烹饪步骤"} · ${(x.ingredients??[]).length} 种食材 · ${we}</span>
        ${l}
      </div>`}const v=V.get(e);if(!v)return"";const S=v.group&&v.group!=="core"?` <span class="pc-badge">${ls(v.group)}</span>`:"",j=v.nameEn&&v.nameEn.trim()||"";return`<div class="pick-card cp-card${d?" selected":""}" data-cpid="${i(e)}" data-cpsub="0" title="${i(v.id)}">
      <span class="pc-head">${Et("ingredients",v.id)}<span class="pc-name">${i(Ze(v.id))}${S}${j?` <span class="muted pc-en">${j}</span>`:""}</span></span>
      ${l}
    </div>`}function c(){var Re,Pe;const e=new Map;for(const[$,h]of R)e.set($,h);for(const[$,h]of q)e.set($,h);let s="all",u="";const d=$=>{const h=ce.find(B=>B.id===$);return h?Ue(h):Je($)};function l($){return s==="sub"?$.source==="official"&&$.score>0:s==="inter"?$.source==="official"&&$.score<=0:s==="levelset"?ie?$.source==="levelset"&&Sn($.assetPath,ie):$.source==="levelset"&&(!ne||Cn($.assetPath,ne)):!0}function v($,h){const B=u.trim().toLowerCase();if(!B)return!0;if(!h){const P=V.get($);return P?Ze(P.id).toLowerCase().includes(B)||P.nameZh.toLowerCase().includes(B)||(P.nameEn??"").toLowerCase().includes(B)||P.id.toLowerCase().includes(B):!1}const z=le.get($);return z?z.nameZh.toLowerCase().includes(B)||(z.nameEn??"").toLowerCase().includes(B)||z.id.toLowerCase().includes(B):!1}function S(){const $=[];if(s==="all"||s==="ing")for(const h of O)v(h.id,!1)&&$.push({id:h.id,isSub:!1});if(s==="all"||s==="sub"||s==="inter"||s==="levelset")for(const h of ye)l(h)&&v(h.id,!0)&&$.push({id:h.id,isSub:!0});return $}function j($){return $.map(h=>m(h.id,h.isSub,e.get(h.id)??0)).join("")}function x($,h){return h.length?`<div class="cp-section">
        <div class="cp-section-title">${i($)}</div>
        <div class="pick-grid">${j(h)}</div>
      </div>`:""}function U($){var z;const h=new Map;for(const P of $){const w=((z=le.get(P.id))==null?void 0:z.recipeType)??"other";h.has(w)||h.set(w,[]),h.get(w).push(P)}const B=P=>{const w=us.indexOf(P);return w<0?99:w};return[...h.entries()].sort((P,w)=>B(P[0])-B(w[0]))}function K($){var z;const h=new Map;for(const P of $){const w=((z=le.get(P.id))==null?void 0:z.category)??"";h.has(w)||h.set(w,[]),h.get(w).push(P)}const B=ce.map(P=>P.id);return[...h.entries()].sort((P,w)=>{const T=B.indexOf(P[0]),me=B.indexOf(w[0]);return(T<0?99:T)-(me<0?99:me)})}function we($){if(!$.length)return"";if(s==="sub")return U($).map(([h,B])=>x(an(h),B)).join("");if(s==="inter")return U($).map(([h,B])=>x(an(h),B)).join("");if(s==="levelset"){const h=$.filter(w=>w.isSub),B=h.filter(w=>{var T;return(((T=le.get(w.id))==null?void 0:T.score)??0)>0}),z=h.filter(w=>{var T;return(((T=le.get(w.id))==null?void 0:T.score)??0)<=0});let P="";return B.length&&(P+='<div class="cp-section-band">成品菜</div>',P+=K(B).map(([w,T])=>x(d(w),T)).join("")),z.length&&(P+='<div class="cp-section-band">中间产物</div>',P+=K(z).map(([w,T])=>x(d(w),T)).join("")),P}return`<div class="pick-grid">${j($)}</div>`}function Me(){const $=S(),h=[`<button type="button" class="cr-comp-chip${s==="all"?" active":""}" data-filter="all">全部</button>`,`<button type="button" class="cr-comp-chip${s==="ing"?" active":""}" data-filter="ing">食材</button>`,`<button type="button" class="cr-comp-chip${s==="sub"?" active":""}" data-filter="sub">成品菜</button>`,`<button type="button" class="cr-comp-chip${s==="inter"?" active":""}" data-filter="inter">中间产物</button>`,`<button type="button" class="cr-comp-chip${s==="levelset"?" active":""}" data-filter="levelset">本关卡集</button>`].join(""),B=tt&&(s==="all"||s==="ing")?'<p class="mp-status err">⚠️ 未加载到食材数据（桥接 /api/catalog/ingredients 异常），请刷新重试或检查 Unity 桥。</p>':"",z=we($);return`
        <div class="cr-comp-toolbar">
          <input type="search" id="cp-search" class="ing-search" placeholder="搜索名称 / ID…" autocomplete="off">
          <div class="ing-groups">${h}</div>
        </div>
        ${B}
        <div class="modal-scroll" id="cp-scroll">
          <div id="cp-grid">${z}</div>
          ${$.length?"":'<p class="muted">没有匹配的项</p>'}
        </div>`}ue("添加食材 / 菜谱",`<p class="modal-hint">点击卡片加入（默认 1 份），再次点击 − / ＋ 调整数量。<b>官方成品菜按类型分组；本关卡集自定义菜谱单独一页</b>（含成品与中间产物）。</p>
       <div id="cp-body">${Me()}</div>`,`${Fe()}${wt()}`);const Be=document.querySelector(".modal-panel");Be&&(Be.classList.add("wide"),Be.classList.add("cp-panel"));const He=document.getElementById("cp-body");function Le(){He.innerHTML=Me(),Ae()}function Ae(){var $,h;($=document.getElementById("cp-search"))==null||$.addEventListener("input",B=>{u=B.target.value;const z=document.getElementById("cp-grid");if(z){const P=S();z.innerHTML=we(P);const w=document.getElementById("cp-scroll");if(w){const T=w.querySelector("p.muted");T&&T.remove(),P.length===0&&w.insertAdjacentHTML("beforeend",'<p class="muted">没有匹配的项</p>')}}}),document.querySelectorAll("#cp-body .cr-comp-chip").forEach(B=>{B.addEventListener("click",()=>{s=B.dataset.filter??"all",Le()})}),(h=document.getElementById("cp-grid"))==null||h.addEventListener("click",B=>{const z=B.target,P=z.closest(".cp-step"),w=z.closest(".cp-card");if(!w)return;const T=w.dataset.cpid,me=w.dataset.cpsub==="1";let oe=e.get(T)??0;if(P){const at=P.dataset.cpinc!==void 0?1:-1;oe=Math.max(0,oe+at)}else oe=oe>0?0:1;oe<=0?e.delete(T):e.set(T,oe),w.outerHTML=m(T,me,oe)})}Ae(),(Re=document.querySelector("[data-cancel]"))==null||Re.addEventListener("click",W),(Pe=document.querySelector("[data-ok]"))==null||Pe.addEventListener("click",()=>{R.clear(),q.clear();for(const[$,h]of e)(k.has($)?q:R).set($,h);W(),M(),ae()})}function M(){const e=document.getElementById("cr-comp-list");if(!e)return;const s=[];for(const[l,v]of R){const S=V.get(l);s.push(`<div class="cr-comp-row" data-rowid="ing:${i(l)}">
        ${Et("ingredients",l)}
        <span class="cr-row-name">${i(S?Ze(l):l)}</span>
        <span class="cr-row-stepper">
          <button type="button" class="cr-step" data-rowdec="ing:${i(l)}">−</button>
          <span class="cr-step-num">${v}</span>
          <button type="button" class="cr-step" data-rowinc="ing:${i(l)}">＋</button>
        </span>
        <button type="button" class="cr-step-del" data-rowdel="ing:${i(l)}" title="移除">×</button>
      </div>`)}for(const[l,v]of q){const S=le.get(l),j=S&&S.score<=0?'<span class="cr-chip-tag cr-chip-inter">中间产物</span>':'<span class="cr-chip-tag cr-chip-done">成品菜</span>',x=(S==null?void 0:S.source)==="levelset"?'<span class="cr-chip-tag cr-chip-levelset">本关卡集</span>':'<span class="cr-chip-tag">官方</span>';s.push(`<div class="cr-comp-row cr-comp-row-sub" data-rowid="sub:${i(l)}">
        ${S?`<img class="food-icon" loading="lazy" src="${i(S.source==="levelset"?ct(S):`/icons/recipes/${encodeURIComponent(S.id)}.png`)}" alt="" onerror="this.onerror=null;this.src='/icons/_placeholder.png'" />`:""}
        <span class="cr-row-name">${i((S==null?void 0:S.nameZh)??l)}${x}${j}</span>
        <span class="cr-row-stepper">
          <button type="button" class="cr-step" data-rowdec="sub:${i(l)}">−</button>
          <span class="cr-step-num">${v}</span>
          <button type="button" class="cr-step" data-rowinc="sub:${i(l)}">＋</button>
        </span>
        <button type="button" class="cr-step-del" data-rowdel="sub:${i(l)}" title="移除">×</button>
      </div>`)}e.innerHTML=s.length?s.join(""):'<p class="muted small" style="margin:4px 0">尚未选择。点击下方「添加」选择食材或菜谱。</p>';const u=f().length,d=document.getElementById("cr-comp-hint");d&&(d.textContent=s.length?`共 ${u} 份组成（食材 ${[...R.values()].reduce((l,v)=>l+v,0)} · 菜谱 ${[...q.values()].reduce((l,v)=>l+v,0)}）`:""),e.querySelectorAll("[data-rowinc], [data-rowdec], [data-rowdel]").forEach(l=>{l.addEventListener("click",()=>{const v=l.dataset.rowinc??l.dataset.rowdec??l.dataset.rowdel??"",[S,j]=v.split(":"),x=S==="ing"?R:q,U=x.get(j)??0;l.dataset.rowdel!==void 0?x.delete(j):l.dataset.rowinc!==void 0?x.set(j,U+1):U<=1?x.delete(j):x.set(j,U-1),M(),ae()})})}function F(e){const s=[];for(const u of e){const d=le.get(u);d&&(d.ingredients??[]).length>0?s.push(...d.ingredients):s.push(u)}return s}let de=null;function ae(){var U,K,we,Me,Be,He;const e=document.getElementById("cr-preview");if(!e)return;const s=((U=document.getElementById("cr-rec-name"))==null?void 0:U.value.trim())??"",u=((K=document.getElementById("cr-zh"))==null?void 0:K.value.trim())??"",d=((we=document.getElementById("cr-en"))==null?void 0:we.value.trim())??"",l=Number((Me=document.getElementById("cr-score"))==null?void 0:Me.value)||0,v=((Be=document.getElementById("cr-type"))==null?void 0:Be.value)??"Composite",S=v==="Composite"||v==="Ingredient"||v==="Item"?"":((He=document.getElementById("cr-cook-step"))==null?void 0:He.value)??"",j=f(),x={guid:"",id:s||"preview",nameZh:u||s||"未命名菜谱",nameEn:d||void 0,assetPath:"",isCustom:!0,mixing:v==="Mixed",group:"levelset",score:l,intermediate:!1,ingredients:F(j),compositionIds:j,cookingStep:S||void 0,type:"custom"};e.innerHTML=$n(x,{allRecipes:D,ingredientName:Ze,iconSrc:de?()=>de:I&&(t!=null&&t.hasIcon)&&t.assetPath?()=>ct(t):void 0})}Y.innerHTML=`
    ${g?`<div class="m-block cr-dev-banner"><b>⚠️ 开发者模式</b>：修改将写入共享库 <b>${i(E.libraryId)}</b>，影响全关卡集。仅支持更新已有菜谱。</div>`:""}
    <div class="m-actions-row">
      ${L("← 返回菜谱列表","default",{id:"cr-form-back"})}
      <span class="muted">${g?`共享库：<b>${i(E.libraryId)}</b>`:`关卡集：<b>${i(b)}</b>`} · ${I?`编辑 ${i(ge)}`:"新建菜谱"}</span>
      <span style="flex:1"></span>
      ${L("💾 保存","primary",{id:"cr-form-save"})}
    </div>
    <div class="cr-form">
      ${C?'<p class="modal-hint cr-filling-hint">夹心是 0 分中间产物，不单独点单。保存模型后可在汉堡工作台选用；无模型的夹心不会进入候选。</p>':""}
      <div class="cr-section">
        <div class="m-section-title">组装效果（实时预览）</div>
        <div id="cr-preview" class="cr-preview"></div>
      </div>
      <div class="cr-section">
        <div class="m-section-title">基本信息</div>
        <label class="m-field">标识符 recipeName（仅字母/数字/下划线，创建后不可修改）
          <input type="text" id="cr-rec-name" value="${i(ge)}" ${I?"disabled":""} placeholder="MyRecipe">
        </label>
        <div class="cr-form-grid">
          <label class="m-field">中文名<input type="text" id="cr-zh" value="${i(he)}" placeholder="我的菜谱"></label>
          <label class="m-field">英文名<input type="text" id="cr-en" value="${i(Q)}" placeholder="My Recipe"></label>
          <label class="m-field">分类 ${nt()}
            ${g?"":L("+ 新建分类","default",{id:"cr-new-cat-inline",style:"margin-top:6px"})}
          </label>
          <label class="m-field">菜谱图标（PNG，卡片图）<input type="file" id="cr-icon-upload" accept="image/png">
            <span class="muted small">上传后立即在组装预览中显示</span></label>
        </div>
      </div>
      <div class="cr-section">
        <div class="m-section-title">组成（食材 / 菜谱）</div>
        <div class="cr-comp-list" id="cr-comp-list"></div>
        <div class="cr-comp-toolbar" style="margin-top:10px">
          ${L("＋ 添加食材 / 菜谱","primary",{id:"cr-add-comp"})}
          <span class="muted small" id="cr-comp-hint" style="margin-left:auto"></span>
        </div>
      </div>
      <div class="cr-section">
        <div class="m-section-title">烹饪与装盘</div>
        <div class="cr-form-grid">
          <label class="m-field">类型
            <select id="cr-type" class="m-select">
              <option value="Composite" ${$e==="Composite"?"selected":""}>组合（Composite）</option>
              <option value="Cooked" ${$e==="Cooked"?"selected":""}>烹饪（Cooked）</option>
              <option value="Mixed" ${$e==="Mixed"?"selected":""}>搅拌（Mixed）</option>
              <option value="Ingredient" ${$e==="Ingredient"?"selected":""}>食材（Ingredient）</option>
              <option value="Item" ${$e==="Item"?"selected":""}>道具（Item）</option>
            </select>
          </label>
          <label class="m-field">分数<input type="number" id="cr-score" value="${Te}" min="0">
            <span class="muted small">${C?"夹心一般保持 <b>0 分</b>：0 分 = 中间产物，不进订单、只作为组成层":"菜谱分值（卡片展示）"}</span>
          </label>
          <label class="m-field" id="cr-cook-step-field">烹饪步骤 ${y(X.cookingSteps,Xe,"cr-cook-step")}</label>
          <label class="m-field" id="cr-cook-prog-field">烹饪程度
            <select id="cr-cook-prog" class="m-select">
              <option value="0">生（Raw）</option>
              <option value="1" selected>熟（Cooked）</option>
              <option value="2">焦（Burnt）</option>
            </select>
          </label>
          <label class="m-field" id="cr-plate-field">装盘容器 ${y((Nt=X.platingContainers)!=null&&Nt.length?X.platingContainers:(X.platingSteps??[]).filter(e=>e.id==="Plate"||e.id==="Glass"),_,"cr-plate-step")}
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
            <label class="m-field">复用已有模型 ${y(X.reusableModels,ze,"cr-model-ref")}</label>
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
          <details class="cr-model-template cc-advanced" ${C?"open":""}>
            <summary>使用模板网格与自制贴图</summary>
            <p class="muted small">选择网格并制作 1024×1024 贴图；保存时复制到本菜谱目录。已上传 FBX/OBJ 时优先使用上传模型。</p>
            <div class="cr-form-grid">
              <label class="m-field">模板网格
                <select id="cr-tpl-mesh" class="m-select"><option value="">（不使用模板）</option></select>
              </label>
              <label class="m-field">贴图
                ${L("🎨 编辑贴图","default",{id:"cr-tpl-tex"})}
                <span class="muted small" id="cr-tpl-tex-state">未设置</span>
              </label>
              <label class="m-field">预览
                ${L("🔍 预览模板效果","default",{id:"cr-tpl-preview"})}
                <span class="muted small">用当前贴图实时渲染，不写盘</span>
              </label>
            </div>
          </details>
          <div class="cr-model-tools">
            <label class="m-field">在线预览${L("👁 预览并调整方向/大小","default",{id:"cr-preview-model"})}</label>
          </div>
        </div>
      </div>
      <details class="cr-section cc-advanced">
        <summary>高级：唯一编号、引擎图标与模型诊断</summary>
        <div class="cr-form-grid">
          <label class="m-field">UID（自动生成）<input type="text" value="${(t==null?void 0:t.uID)??(fe?N.uidPrefix*1e3+N.nextSequence:"—")}" disabled></label>
          <label class="m-field" id="cr-cook-icon-field">烹饪图标 ${y(X.icons,p,"cr-cook-icon")}</label>
          <label class="m-field" id="cr-mix-icon-field">搅拌图标 ${y(X.icons,se,"cr-mix-icon")}</label>
          <label class="m-field">模型诊断${L("🔍 检查装盘链路","default",{id:"cr-diagnose"})}</label>
        </div>
      </details>
    </div>
    <div class="cr-form-footer">
      ${L("← 返回菜谱列表","default",{id:"cr-form-back2"})}
      <span style="flex:1"></span>
      ${L("💾 保存","primary",{id:"cr-form-save2"})}
    </div>
  `,ae(),M();let re="",xe="",Ie="#c06205";const _e=document.getElementById("cr-tpl-mesh");_e&&(Dn().then(e=>{var u;if(e.length===0)return;const s=(r==null?void 0:r.templateMeshId)??((u=e.find(d=>d.isDefault))==null?void 0:u.id)??e[0].id;_e.innerHTML='<option value="">（不使用模板）</option>'+e.map(d=>`<option value="${i(d.id)}">${i(d.id)}${d.isDefault?"（默认）":""}</option>`).join(""),C&&(_e.value=s,re=s)}).catch(()=>{}),_e.addEventListener("change",()=>{re=_e.value}));const Bt=document.getElementById("cr-tpl-tex-state"),Lt=()=>{Bt&&(Bt.textContent=xe?`已设置（${Ie}）`:"未设置（用模板自带贴图）")};Lt(),(Dt=document.getElementById("cr-tpl-tex"))==null||Dt.addEventListener("click",()=>{var s;const e=((s=document.getElementById("cr-rec-name"))==null?void 0:s.value.trim())||ge||"Filling";ot(()=>import("./textureEditor-CeT_vd0e.js"),__vite__mapDeps([0,1,2,3])).then(u=>u.openTextureEditor({fileName:`${e}_Tex.png`,templateId:re||(r==null?void 0:r.templateMeshId)||"FriedFishCake",initialColor:Ie,onDone:d=>{xe=d.base64,Ie=d.color,Lt(),Z("贴图已设置，保存时会随模板网格一起写入。")}}))}),(Yt=document.getElementById("cr-tpl-preview"))==null||Yt.addEventListener("click",()=>{(async()=>{var s;const e=re||(r==null?void 0:r.templateMeshId)||"FriedFishCake";try{const[{fetchTemplateMeshBuffer:u,previewLocalModel:d}]=await Promise.all([ot(()=>import("./recipeModelPreview-CVLqwdxj.js"),__vite__mapDeps([2,3,1]))]),l=await u(e),v=[];if(xe){const S=atob(xe),j=new Uint8Array(S.length);for(let x=0;x<S.length;x++)j[x]=S.charCodeAt(x);v.push(new File([j],"tex.png",{type:"image/png"}))}await d({title:`模板模型预览 · ${e}`,buffer:l,fileName:`${e}.fbx`,textures:v,fitTarget:((s=document.getElementById("cr-plate-step"))==null?void 0:s.value)==="Glass"?"cup":"plate"})}catch(u){Z(u.message||"模板预览失败。",!1)}})()});function Ct(){var d,l;const e=((d=document.getElementById("cr-type"))==null?void 0:d.value)??"Composite",s=e==="Ingredient"||e==="Item";for(const v of["cr-cook-step-field","cr-cook-icon-field","cr-cook-prog-field","cr-mix-icon-field","cr-mix-prog-field"])(l=document.getElementById(v))==null||l.classList.toggle("hidden",s);const u=document.getElementById("cr-comp-hint");u&&s&&(u.textContent="Ingredient / Item 只能选择 1 个组成节点"),ae()}(Ht=document.getElementById("cr-add-comp"))==null||Ht.addEventListener("click",()=>c());const Ne=document.getElementById("cr-model-file"),De=document.getElementById("cr-model-texture"),Mt={scale:(t==null?void 0:t.modelScale)??1,rotationX:(t==null?void 0:t.modelRotationX)??0,rotationY:(t==null?void 0:t.modelRotationY)??0,rotationZ:(t==null?void 0:t.modelRotationZ)??0,positionX:(t==null?void 0:t.modelPositionX)??0,positionY:(t==null?void 0:t.modelPositionY)??0,positionZ:(t==null?void 0:t.modelPositionZ)??0,pivotX:(t==null?void 0:t.modelPivotX)??0,pivotY:(t==null?void 0:t.modelPivotY)??0,pivotZ:(t==null?void 0:t.modelPivotZ)??0};let pt=null;const st=()=>({...Mt}),Rt=e=>{Object.assign(Mt,e)},Pt=()=>qe();let Se=null,Oe="",Ye=null,We=[];const Ee={};let ft=null;const Tt=e=>{Rt(e)},Tn=(e,s,u)=>{const d=/\.([^.]+)$/.exec(u);let l=d?"."+d[1].toLowerCase():".png";return l!==".png"&&l!==".jpg"&&l!==".jpeg"&&(l=".png"),`${e}_${s}${l}`},gt=()=>{var u;const e=((u=document.getElementById("cr-rec-name"))==null?void 0:u.value.trim())||"texture",s={};for(const d of Object.keys(Ee)){const l=Ee[d];l&&(s[d]=Tn(e,d,l.file.name))}return s},zn=e=>{if(!e||e.length===0)return;const s=Array.from(e),u=s.find(l=>/\.(fbx|obj)$/i.test(l.name)),d=s.find(l=>/\.mtl$/i.test(l.name));if(!u){Z("请选择 FBX 或 OBJ 模型文件。",!1);return}Ve("正在读取模型文件…",async()=>{Se=new Uint8Array(await u.arrayBuffer()),Oe=u.name,Ye=d?new TextDecoder("utf-8").decode(await d.arrayBuffer()):null,We=[];for(const l of s){if(l===u||l===d||!/\.(png|jpg|jpeg)$/i.test(l.name))continue;const v=vs(l.name);v&&We.push({orig:l.name,disk:v,bytes:new Uint8Array(await l.arrayBuffer()),file:l})}bt()})},Zn=async()=>{var j;if(!Se)return null;const e=/\.fbx$/i.test(Oe),s=gt();if(e){const{renameFbxTextureRefs:x}=await ot(async()=>{const{renameFbxTextureRefs:K}=await import("./fbxTextureRename-CZchYSrG.js");return{renameFbxTextureRefs:K}},[]),U=x(Se,s);return{bytes:U.bytes,mtlText:null,renamed:U.renamed,fbx:!0}}const u=((j=document.getElementById("cr-rec-name"))==null?void 0:j.value.trim())||"texture";let d=Ye??null,l=0;if(d!=null){const x={};for(const K of We)x[K.orig]=K.disk;const U=ys(d,s,x);d=U.mtl,l+=U.renamed}const v=new TextDecoder("utf-8").decode(Se),S=Ye!=null?hs(v,u+".mtl"):v;return S!==v&&(l+=1),{bytes:new TextEncoder().encode(S),mtlText:d,renamed:l,fbx:!1}},bt=()=>{const e=Se;e&&Ve("正在加载 3D 预览…",async()=>{const s=Ee.base_color,{openModelPreview:u}=await ot(async()=>{const{openModelPreview:v}=await import("./modelPreview-DIhFm25D.js");return{openModelPreview:v}},__vite__mapDeps([4,5,6,7,1,8])),d=[...s?[s.file]:[],...We.map(v=>v.file)],l=document.getElementById("cr-plate-step");u({title:Oe,resourceBase:"",modelFileName:Oe,localBuffer:e.buffer.slice(e.byteOffset,e.byteOffset+e.byteLength),localMtl:Ye??void 0,localTextures:d.length>0?d:void 0,fitTarget:(l==null?void 0:l.value)==="Glass"?"cup":"plate",...st(),unitySize:Pt(),boundsMinY:t==null?void 0:t.boundsMinY,onAdjust:Tt})})};Ne==null||Ne.addEventListener("change",()=>zn(Ne.files)),document.querySelectorAll(".cr-tex-slot").forEach(e=>{e.addEventListener("click",()=>{ft=e.dataset.tex??null,!(!ft||!De)&&(De.value="",De.click())})}),De==null||De.addEventListener("change",()=>{var u;const e=(u=De.files)==null?void 0:u[0],s=ft;!e||!s||Ve("正在加载贴图…",async()=>{const d=Ee[s];d&&URL.revokeObjectURL(d.url);const l=URL.createObjectURL(e);Ee[s]={file:e,bytes:new Uint8Array(await e.arrayBuffer()),url:l};const v=document.getElementById("cr-tex-thumb-"+s);v&&(v.innerHTML=`<img src="${l}" alt="${s}">`),Se&&bt()})}),(jt=document.getElementById("cr-preview-model"))==null||jt.addEventListener("click",()=>{var s;if((s=Ne==null?void 0:Ne.files)!=null&&s[0]){bt();return}if(!a)return;const e=document.getElementById("cr-plate-step");Ve("正在加载 3D 预览（首次加载较慢）…",async()=>{await En(a,ge||(a.split("/").pop()??a),{readonly:g?!1:void 0,fitTarget:(e==null?void 0:e.value)==="Glass"?"cup":"plate",...st(),unitySize:Pt(),boundsMinY:t==null?void 0:t.boundsMinY,onAdjust:Tt})})}),(Xt=document.getElementById("cr-diagnose"))==null||Xt.addEventListener("click",()=>{if(!a){alert("保存菜谱后才能诊断。");return}Ve("正在诊断…",async()=>{try{const e=await ps(a),s=[];if(e.error&&s.push(`错误：${e.error}`),s.push(`模型引用：${e.modelDirect?"model 直引 ✓":"无直引"}${e.modelSOBased?"（另有 modelSO）":""}`),s.push(`模型路径：${e.modelPath||"—"}${e.modelPath?`（${e.modelType}）`:""}`),s.push(`模型结构：${e.modelStructure||"—"}`),s.push(`渲染器 ${e.rendererCount} 个 · 含网格 ${e.meshCount} 个 · 含材质 ${e.materialCount} 个（网格/材质齐全才可见）`),e.boundsSizeX||e.boundsSizeY||e.boundsSizeZ){const d=[...[["X",e.boundsSizeX],["Y",e.boundsSizeY],["Z",e.boundsSizeZ]]].sort((l,v)=>l[1]-v[1])[0];s.push(`Unity 内模型包围盒（含变换）：X ${ee(te(e.boundsSizeX))} cm · Y ${ee(te(e.boundsSizeY))} cm · Z ${ee(te(e.boundsSizeZ))} cm`),s.push(`薄轴 = ${d[0]}（${ee(te(d[1]))} cm）：${d[0]==="Y"?"模型平躺 ✓":"模型竖立 ✗，需在预览中用「旋转 90°」或手动设 X/Z 旋转摆平"}；底面 Y = ${ee(te(e.boundsMinY))} cm`)}s.push(`组成：${e.compositionCount} 项（≥1 才可装盘匹配）`),s.push(`烹饪步骤：${e.cookingStepSet?"已配置 ✓":"未配置"} · 装盘步骤：${e.platingStepSet?"已配置 ✓":"未配置"}`),s.push(`装盘模型 GetModel：${e.platingPrefabSet?"非空 ✓":"为空 ✗（游戏中会显示空盘子）"}`),s.push(`变换：缩放 ${on(e.modelScale)} · 旋转 X/Y/Z ${e.modelRotationX}°/${e.modelRotationY}°/${e.modelRotationZ}° · 位置 ${ee(te(e.modelPositionX))}/${ee(te(e.modelPositionY))}/${ee(te(e.modelPositionZ))} cm（1 单位 = 100 cm）`),zt(s)}catch(e){zt([`诊断失败：${e.message||String(e)}`])}})});function zt(e){var l;const s=e.join(`
`),u=`<div class="diag-scroll"><pre class="diag-text">${i(s)}</pre></div>`;ue("装盘链路诊断",u,`${L("📋 复制链路数据","default",{id:"diag-copy"})}${L("关闭","primary",{"data-cancel":""})}`),(l=document.querySelector("[data-cancel]"))==null||l.addEventListener("click",W);const d=document.getElementById("diag-copy");d==null||d.addEventListener("click",async()=>{let v=!1;try{await navigator.clipboard.writeText(s),v=!0}catch{try{const S=document.createElement("textarea");S.value=s,S.style.position="fixed",S.style.opacity="0",document.body.appendChild(S),S.select(),v=document.execCommand("copy"),document.body.removeChild(S)}catch{v=!1}}d.textContent=v?"已复制 ✓":"复制失败",setTimeout(()=>{d&&(d.textContent="📋 复制链路数据")},2e3)})}(Ot=document.getElementById("cr-type"))==null||Ot.addEventListener("change",Ct),(At=document.getElementById("cr-score"))==null||At.addEventListener("input",ae),(Ft=document.getElementById("cr-zh"))==null||Ft.addEventListener("input",ae),(Ut=document.getElementById("cr-en"))==null||Ut.addEventListener("input",ae),(qt=document.getElementById("cr-rec-name"))==null||qt.addEventListener("input",ae),(Wt=document.getElementById("cr-cook-step"))==null||Wt.addEventListener("change",ae),(Gt=document.getElementById("cr-icon-upload"))==null||Gt.addEventListener("change",e=>{var u;de&&(URL.revokeObjectURL(de),de=null);const s=(u=e.target.files)==null?void 0:u[0];s&&(de=URL.createObjectURL(s)),ae()}),Ct(),g||(Vt=document.getElementById("cr-new-cat-inline"))==null||Vt.addEventListener("click",()=>Ms(b,async e=>{N=await Qe(b);const s=document.getElementById("cr-type-cat");s&&e&&(s.innerHTML=N.categories.map(u=>`<option value="${i(u.id)}">${i(u.zh||u.id)}</option>`).join(""),s.value=e)}));const vt=()=>{r!=null&&r.onBack?r.onBack():ke(o,E)};(Kt=document.getElementById("cr-form-back"))==null||Kt.addEventListener("click",vt),(Jt=document.getElementById("cr-form-back2"))==null||Jt.addEventListener("click",vt);const Zt=async()=>{var S,j,x,U,K,we,Me,Be,He;const e=document.getElementById("cr-rec-name").value.trim();if(!e)return alert("请填写标识符");if(!ut.test(e))return alert("标识符仅允许英文字母/数字/下划线，且不能以数字开头");const s=document.getElementById("cr-type").value,u=f();if((s==="Ingredient"||s==="Item")&&u.length!==1)return alert("Ingredient / Item 类型必须且只能选择 1 个食材/道具组成节点");const d=st(),l={setName:I?void 0:b,assetPath:I?a:void 0,recipeName:e,nameZh:document.getElementById("cr-zh").value.trim(),nameEn:document.getElementById("cr-en").value.trim(),category:document.getElementById("cr-type-cat").value,score:Number(document.getElementById("cr-score").value)||0,type:s,compositionIds:u,cookingStepId:s==="Composite"||s==="Ingredient"||s==="Item"?"":((S=document.getElementById("cr-cook-step"))==null?void 0:S.value)??"",cookingStepIconId:((j=document.getElementById("cr-cook-icon"))==null?void 0:j.value)??"",platingStepId:((x=document.getElementById("cr-plate-step"))==null?void 0:x.value)??"",mixingIconId:((U=document.getElementById("cr-mix-icon"))==null?void 0:U.value)??"",modelPrefabId:((K=document.getElementById("cr-model-ref"))==null?void 0:K.value)??"",cookingProgress:Number(((we=document.getElementById("cr-cook-prog"))==null?void 0:we.value)??"1")||1,mixingProgress:Number(((Me=document.getElementById("cr-mix-prog"))==null?void 0:Me.value)??"1")||1,modelScale:d.scale,modelRotationX:d.rotationX,modelRotationY:d.rotationY,modelRotationZ:d.rotationZ,modelPositionX:d.positionX,modelPositionY:d.positionY,modelPositionZ:d.positionZ,modelPivotX:d.pivotX,modelPivotY:d.pivotY,modelPivotZ:d.pivotZ};Ce("保存中…");const v=g?"":b;try{if(g){if(!I)throw new Error("共享菜谱库不支持新建。");await yt(l)}else I?await yt(l):await Vn(l);const Le=a||(g?"":`Assets/LevelSets/${b}/custom_recipes/${l.category}/${e}.asset`),Ae=(Be=document.getElementById("cr-icon-upload").files)==null?void 0:Be[0];if(Ae&&Le){const h=await _n(Ae);await Kn(v,Le,Ae.name,h)}const Re=document.getElementById("cr-model-file").files,Pe=Re&&Re.length>0?Array.from(Re).find(h=>/\.(fbx|obj)$/i.test(h.name)):void 0;if(!Pe&&re){const h=[];xe&&h.push({fileName:`${e}_Tex.png`,base64:xe});const B=gt();for(const P of Object.keys(Ee)){const w=Ee[P],T=B[P];w&&T&&h.push({fileName:T,base64:await Ge(w.bytes)})}const z=await Jn(v,Le,re,h);z&&z.rawSizeX!=null&&z.rawSizeZ!=null&&(pt={x:z.rawSizeX,y:z.rawSizeY??0,z:z.rawSizeZ}),Z(`已用模板网格「${re}」生成模型${xe?"（含自制贴图）":""}。`)}if(Pe){const h=/\.fbx$/i.test(Pe.name);if(!Se||!Oe){Se=new Uint8Array(await Pe.arrayBuffer()),Oe=Pe.name;const T=Re?Array.from(Re).find(me=>/\.mtl$/i.test(me.name)):void 0;Ye=T?new TextDecoder("utf-8").decode(await T.arrayBuffer()):null}if(h&&!Ee.base_color){Z("请先在 base_color 格子中选择彩色贴图。",!1);return}const B=await Zn()??{bytes:Se,mtlText:Ye,renamed:0,fbx:h};B.renamed===0&&(h||Ye)&&alert(h?"警告：FBX 中未找到可改写的贴图引用（可能不是二进制 FBX 或不含贴图引用），贴图引用名未修改。":"警告：OBJ/MTL 中未找到可改写的贴图引用，贴图引用名未修改。");const z=[{fileName:e+(h?".fbx":".obj"),base64:await Ge(B.bytes)}];!h&&B.mtlText!=null&&z.push({fileName:e+".mtl",base64:await Ge(new TextEncoder().encode(B.mtlText))});const P=gt();for(const T of Object.keys(Ee)){const me=Ee[T],oe=P[T];me&&oe&&z.push({fileName:oe,base64:await Ge(me.bytes)})}for(const T of We)z.push({fileName:T.disk,base64:await Ge(T.bytes)});const w=await Qn(v,Le,z);if(w&&w.rawSizeX!=null&&w.rawSizeZ!=null){pt={x:w.rawSizeX,y:w.rawSizeY??0,z:w.rawSizeZ};const T=Math.max(Math.abs(w.rawSizeX),Math.abs(w.rawSizeZ))||1,me=((He=document.getElementById("cr-plate-step"))==null?void 0:He.value)==="Glass",oe=me?.37:.85,at=Math.max(1e-6,oe/T),tn=0,be={...d,scale:at,positionX:0,positionY:tn,positionZ:0};Rt(be),await yt({...l,setName:void 0,assetPath:Le,modelScale:be.scale,modelRotationX:be.rotationX,modelRotationY:be.rotationY,modelRotationZ:be.rotationZ,modelPositionX:be.positionX,modelPositionY:be.positionY,modelPositionZ:be.positionZ,modelPivotX:be.pivotX,modelPivotY:be.pivotY,modelPivotZ:be.pivotZ}),Z(`已按 Unity 实际尺寸自动校准：尺寸 ${ee(te(oe))} cm（缩放 ${on(at)}）· 位置Y ${ee(te(tn))} cm（${me?"杯子":"盘子"}参照；可重新打开预览微调，游戏内直接生效）`)}}const $=st();Z(`${I?"已更新菜谱":"已创建菜谱"} · 模型变换已保存：足迹 ${ee(te((bs(pt??qe()??{x:1,y:1,z:1})||1)*$.scale))} cm · 旋转 ${$.rotationX}°/${$.rotationY}°/${$.rotationZ}° · 位置 ${ee(te($.positionX))}/${ee(te($.positionY))}/${ee(te($.positionZ))} cm（重新打开可回显，游戏内直接生效）`),Ke=l.category,vt()}catch(Le){Z(Le.message,!1)}finally{ve()}};(Qt=document.getElementById("cr-form-save"))==null||Qt.addEventListener("click",()=>void Zt()),(en=document.getElementById("cr-form-save2"))==null||en.addEventListener("click",()=>void Zt());function _n(e){return new Promise((s,u)=>{const d=new FileReader;d.onload=()=>{const l=d.result,v=l.indexOf(",");s(v>=0?l.substring(v+1):l)},d.onerror=u,d.readAsDataURL(e)})}function Ge(e){let s="";for(let d=0;d<e.length;d+=32768)s+=String.fromCharCode(...e.subarray(d,d+32768));return Promise.resolve(btoa(s))}}function Ls(o,n,a,r){var g,b;const E=a.split("/").pop()??a;ue(`删除菜谱 · ${i(E)}`,"<p>将永久删除菜谱资源及其模型文件夹，且<b>不可恢复</b>。若其他菜谱引用了它作为子菜谱，组成将失效。</p>",`${Fe()}${hn("确认删除",{"data-ok":""})}`),(g=document.querySelector("[data-cancel]"))==null||g.addEventListener("click",W),(b=document.querySelector("[data-ok]"))==null||b.addEventListener("click",async()=>{Ce("删除中…");try{await cs(a),W(),Z("已删除菜谱"),r()}catch(I){Z(I.message,!1)}finally{ve()}})}function Cs(o,n){ue("新建分类",`<label class="m-field">分类ID（仅字母/数字/下划线，用于目录名）<input type="text" id="cr-cat-id" placeholder="MyCategory"></label>
     <label class="m-field">中文名<input type="text" id="cr-cat-zh" placeholder="我的分类"></label>
     <label class="m-field">英文名<input type="text" id="cr-cat-en" placeholder="My Category"></label>`,`${Fe()}${wt("创建")}`),Pn(W,async()=>{const a=document.getElementById("cr-cat-id").value.trim();if(!a)return alert("请填写分类ID");if(!ut.test(a))return alert("分类ID仅允许英文字母/数字/下划线");const r=document.getElementById("cr-cat-zh").value.trim(),E=document.getElementById("cr-cat-en").value.trim();Ce("创建分类…");try{await vn(o,a,r||a,E||a),W(),Z("已创建分类"),n(a)}catch(g){Z(g.message,!1)}finally{ve()}})}function Ms(o,n){const a=prompt("分类ID（仅字母/数字/下划线）：");if(!a||!ut.test(a)){alert("ID非法");return}const r=prompt("分类中文名：")||a,E=prompt("分类英文名：")||a;Ce("创建分类…"),vn(o,a,r,E).then(()=>{Z("已创建分类"),n(a)}).catch(g=>Z(g.message,!1)).finally(()=>ve())}function Rn(o,n,a){var b;function r(I){return`${I.zh||I.id}${I.en?` (${I.en})`:""}`}const E=n.map(I=>`
    <div class="m-row" style="margin-bottom:8px">
      <span style="flex:1">${i(r(I))} <span class="muted">[${i(I.id)}]</span></span>
      ${L("重命名","default",{"data-rename":i(I.id)})}
      ${L("删除","danger",{"data-delcat":i(I.id)})}
    </div>`).join(""),g=async()=>{try{const I=await Qe(o);Rn(o,I.categories,a)}catch(I){Z(I.message,!1)}};ue("管理分类",`<div class="modal-scroll">${E||'<p class="muted">暂无分类</p>'}</div>`,Fe("关闭"),{id:"category-manager"}),(b=document.querySelector("[data-cancel]"))==null||b.addEventListener("click",W),document.querySelectorAll("[data-rename]").forEach(I=>{I.addEventListener("click",()=>{const C=I.dataset.rename,Y=n.find(O=>O.id===C);Rs(o,C,(Y==null?void 0:Y.zh)??C,(Y==null?void 0:Y.en)??C,()=>{g(),a()})})}),document.querySelectorAll("[data-delcat]").forEach(I=>{I.addEventListener("click",()=>{var O,X;const C=I.dataset.delcat,Y=n.find(N=>N.id===C);ue(`删除分类 · ${i((Y==null?void 0:Y.zh)||C)}`,"<p>将检查关卡使用情况。如果有关卡正在使用该分类的菜谱，则不允许删除。</p>",`${Fe()}${hn("确认删除",{"data-ok":""})}`),(O=document.querySelector("[data-cancel]"))==null||O.addEventListener("click",W),(X=document.querySelector("[data-ok]"))==null||X.addEventListener("click",async()=>{Ce("检查中…");try{await is(o,C),W(),Z("已删除分类"),g(),a()}catch(N){Z(N.message,!1),ve()}})})})}function Rs(o,n,a,r,E){ue(`重命名分类 · ${i(a||n)}`,`<label class="m-field">分类ID（仅字母/数字/下划线）<input type="text" id="cr-rename-id" value="${i(n)}"></label>
     <label class="m-field">中文名<input type="text" id="cr-rename-zh" value="${i(a)}"></label>
     <label class="m-field">英文名<input type="text" id="cr-rename-en" value="${i(r)}"></label>`,`${Fe()}${wt("确认")}`),Pn(W,async()=>{const g=document.getElementById("cr-rename-id").value.trim();if(!g)return alert("请填写分类ID");if(!ut.test(g))return alert("分类ID仅允许英文字母/数字/下划线");const b=document.getElementById("cr-rename-zh").value.trim(),I=document.getElementById("cr-rename-en").value.trim();Ce("重命名…");try{await ds(o,n,g,b||g,I||g),W(),Z("已重命名分类"),E()}catch(C){Z(C.message,!1)}finally{ve()}})}function Pn(o,n){var a,r;(a=document.querySelector("[data-cancel]"))==null||a.addEventListener("click",o),(r=document.querySelector("[data-ok]"))==null||r.addEventListener("click",n)}export{js as renderCustomRecipesView,mt as renderRecipeForm};
