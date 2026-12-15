// Run the existing source-extraction UI suite without editing its shared file.
// Its VM strips imports, so provide the new pure helper imports as globals.
// Keep grouping fixtures single-dish; expose a separate apple for added events.
import fs from "node:fs";
import vm from "node:vm";
import { createRequire } from "node:module";
import ts from "../node_modules/typescript/lib/typescript.js";

const suiteUrl = new URL("../../scripts/check-level-mode-ui.mjs", import.meta.url);
const helpers = { exports: {} };
vm.runInNewContext(ts.transpileModule(fs.readFileSync(new URL("../src/hordeModeLogic.ts", import.meta.url), "utf8"), {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
}).outputText, helpers);
const suite = fs.readFileSync(suiteUrl, "utf8")
  .replaceAll("import.meta.url", JSON.stringify(suiteUrl.href))
  .replace("const domGlobals = { Element, HTMLInputElement: Input, HTMLSelectElement: Select };",
    "const domGlobals = { Element, HTMLInputElement: Input, HTMLSelectElement: Select, ...helperGlobals, fetchSceneLayout: async () => { throw new Error('fixture scene unavailable'); } };")
  .replaceAll('guid: "enemy", id: "enemy"', 'guid: "enemy", id: "unbread_a" }, { guid: "apple", id: "unbread_c"')
  .replaceAll('guid: "other-enemy", id: "other-enemy"', 'guid: "other-enemy", id: "unbread_b"')
  .replace('"5 秒间隔 · 3 道菜谱 · 3 条事件"', '"5 秒间隔 · 3 道菜谱 · 3 条事件 · 本波需 3 道菜"')
  .replace('enemyGuids: ["enemy", "other-enemy", "other-enemy", "enemy"]', 'enemyGuids: ["enemy", "other-enemy", "other-enemy", "apple"]');
const compiled = ts.transpileModule(suite, {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022, esModuleInterop: true },
}).outputText;
vm.runInNewContext(compiled, { exports: {}, require: createRequire(suiteUrl), helperGlobals: { ...helpers.exports, DOMException },
  URL, setImmediate, console }, { filename: suiteUrl.pathname });
