// Fill missing catalog Y bounds from Unity-exported, pivot-relative OBJ vertices.
// Run after decor export; --apply writes measured-bounds.json and both catalog mirrors.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const repo = fileURLToPath(new URL("../../", import.meta.url));
const apply = process.argv.includes("--apply");
const read = name => JSON.parse(fs.readFileSync(path.join(repo, name), "utf8"));
const boundsPath = "layout-editor/scripts/data/measured-bounds.json";
const boundsText = fs.readFileSync(path.join(repo, boundsPath), "utf8");
const bounds = JSON.parse(boundsText);
const byId = new Map(bounds.items.map(item => [item.id, item]));
const manifest = read("exports/decor/manifest.json");
const additions = new Map();
const writes = [];
for (const mirror of ["public", "dist"]) {
  const base = `layout-editor/web/${mirror}/`;
  const index = read(base + "catalog.json");
  for (const chunkName of index.itemChunks) {
    if (!/^catalog\/items\.\d+\.json$/.test(chunkName)) throw new Error("Invalid chunk: " + chunkName);
    const name = base + chunkName;
    const original = fs.readFileSync(path.join(repo, name), "utf8");
    const chunk = JSON.parse(original);
    let dirty = false;
    for (const item of chunk.items) {
      if (item.layoutTier !== "decor" || item.height > 0) continue;
      let entry = additions.get(item.guid) || byId.get(item.id);
      if (entry && entry.guid !== item.guid) continue;
      if (!entry) {
        const model = manifest.files[item.guid]?.model?.obj;
        if (!model || model !== `models/${item.guid}/model.obj`) continue;
        const text = fs.readFileSync(path.join(repo, "exports/decor", model), "utf8");
        let minY = Infinity, maxY = -Infinity, count = 0;
        for (const line of text.split(/\r?\n/)) {
          if (!line.startsWith("v ")) continue;
          const vertex = line.trim().split(/\s+/).slice(1).map(Number);
          if (vertex.length !== 3 || !vertex.every(Number.isFinite)) throw new Error("Invalid vertex: " + model);
          minY = Math.min(minY, vertex[1]);
          maxY = Math.max(maxY, vertex[1]);
          count++;
        }
        if (!count || maxY - minY <= 0.0001) continue;
        entry = { id: item.id, guid: item.guid, sizeY: maxY - minY, minY };
        additions.set(item.guid, entry);
      }
      item.height = Math.round(entry.sizeY * 1000) / 1000;
      if (Math.abs(entry.minY) > 0.005) item.baseY = Math.round(entry.minY * 1000) / 1000;
      dirty = true;
    }
    if (dirty) writes.push({ name, original, text: JSON.stringify(chunk, null, 2) + (original.endsWith("\n") ? "\n" : "") });
  }
}
if (additions.size) {
  const end = boundsText.lastIndexOf("\n    ]");
  if (end < 0) throw new Error("Expected measured-bounds items array");
  const rows = [...additions.values()].map(entry => JSON.stringify(entry, null, 4).split("\n").map(line => "        " + line).join("\n"));
  const text = (boundsText.slice(0, end) + ",\n" + rows.join(",\n") + boundsText.slice(end))
    .replace(/"generatedAt": "[^"]*"/, `"generatedAt": "${new Date().toISOString()}"`);
  writes.push({ name: boundsPath, original: boundsText, text });
}
for (const { name, original } of writes) {
  if (fs.readFileSync(path.join(repo, name), "utf8") !== original) throw new Error("Changed during bounds sync: " + name);
}
if (apply) for (const { name, text } of writes) fs.writeFileSync(path.join(repo, name), text);
console.log(JSON.stringify({ applied: apply, measuredAdditions: additions.size, files: writes.length,
  ladder: additions.get("1fe82e104ba55edb8e17b70d3edca6b9") }));
