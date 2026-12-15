/** Standalone, read-only overview for the small axis-aligned unified test kitchens. */
import { labels } from './recipe-scope.mjs';

const escape = text => String(text).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const roleNames = { serve: '上菜 ↑', return: '返还', plates: '餐具', sink: '水槽', bin: '垃圾',
  chop_1: '切菜', chop_2: '切菜', button: '按钮', kettle: '热水', drinks: '汽水' };
const short = { BurritoChickenSO: '鸡块', DLC08_ChoppedBun: '面包', TortillaSO: '饼皮', hotdogbun: '面包' };

export function renderPreview(plans, stock, prefix, cell) {
  const names = new Map(stock.map(i => [i.guid, i.nameZh || i.id]));
  function card({ id, title, doc, dishes, crates }) {
    // Render the top object of a stack, keeping its base in the equipment list.
    const tiles = new Map(), tools = [];
    for (const item of doc.items) {
      const { x, z } = item.worldPosition;
      const width = Math.round(item.footprint.cellsX), height = Math.round(item.footprint.cellsZ);
      const column = Math.round(x / cell - (width - 1) / 2) + 1, row = Math.round(-z / cell - (height - 1) / 2) + 1;
      const role = item.displayName.slice(prefix.length), name = names.get(item.prefabGuid);
      const ingredient = role.startsWith('crate_') ? role.slice(6) : null;
      const player = item.stubKind === 'Player';
      const device = /^(host_|tool_|button|drinks|kettle)/.test(role);
      if (device && name !== '工作台') tools.push(name);
      const label = player ? item.displayName.replace('Player ', 'P') : ingredient ? short[ingredient] ?? labels[ingredient]
        : roleNames[role] ?? (device ? name.split('（')[0] : '');
      const kind = player ? 'player' : ingredient ? 'crate' : device ? 'device' : role === 'serve' ? 'serve' : label ? 'station' : 'wall';
      tiles.set(`${column},${row}`, `<span class="${kind}" style="grid-area:${row}/${column}/span ${height}/span ${width}" title="${escape(ingredient ? labels[ingredient] : name)}">${escape(label)}</span>`);
    }
    const menu = dishes.map(d => `<li><b>${escape(d.nameZh)}</b>　${escape(d.ingredients.map(i => labels[i]).join('、'))}</li>`).join('');
    return `<article id="${id}"><h2>${escape(title)}<a href="#top">目录 ↑</a></h2>
      <div class="map">${[...tiles.values()].join('')}</div>
      <ul>${menu}</ul><p>下方食材箱　${escape(crates.map(i => labels[i]).join('、'))}</p>
      <p>右侧设备　${escape(tools.join('、') || '无需加热或搅拌')}</p></article>`;
  }
  return `<!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>统一菜谱测试 · 离线预览</title><style>
*{box-sizing:border-box}body{max-width:1160px;margin:auto;padding:24px 4%;font:15px/1.65 system-ui,sans-serif;color:#203b37;background:#f6f6f0}
h1,h2,p,ul{margin:0}h1{font-size:26px}h2{font-size:19px;margin-bottom:12px}h2 a{float:right;font-weight:400;font-size:14px}a{color:#17615b;text-decoration:none}a:hover,a:focus{text-decoration:underline}
nav{display:flex;flex-wrap:wrap;gap:6px;margin:20px 0}nav a{background:white;border:1px solid #ccdcd7;border-radius:5px;padding:3px 8px;font-size:14px}
main{display:grid;gap:20px;grid-template-columns:repeat(auto-fit,minmax(min(100%,410px),1fr))}article{padding:16px;background:white;border:1px solid #d5dfdc;border-radius:12px;break-inside:avoid;scroll-margin:12px;container-type:inline-size}article:target{border-color:#138978}
ul{list-style:none;padding:10px 0;border-bottom:1px solid #e6ecea;margin-bottom:8px}article p{color:#445f58;font-size:14px}
.map{display:grid;grid-template:repeat(7,1fr)/repeat(10,1fr);aspect-ratio:10/7;gap:2px;background:#f3f3ea;border-radius:6px;overflow:hidden}
.map span{display:grid;place-items:center;text-align:center;font-size:3cqw;font-weight:600;line-height:1.1;min-width:0;overflow-wrap:anywhere}
.wall{background:#d7dfda}.station{background:#c7dfe8}.crate{background:#fbe3a7}.device{background:#d8d0ee}.serve{background:#157162;color:white}.player{background:#f7c1a7;border-radius:50%;margin:8%}
@media print{nav,h2 a{display:none}*{print-color-adjust:exact}main{grid-template-columns:1fr 1fr}}
</style><body id="top"><header><h1>统一菜谱测试 · ${plans.length} 关</h1>
<p>10 × 7 格，四人共用。下方取料，左侧切菜，右侧加工，向上上菜。返还的餐具可以直接使用。</p>
<p>离线布局预演，包含 30 个分类和 3 关混合测试。实际写入进度以 Unity 工程为准。</p></header>
<nav>${plans.map(l => `<a href="#${l.id}">${escape(l.title)}</a>`).join('')}</nav>
<main>${plans.map(card).join('\n')}</main></body></html>\n`;
}
