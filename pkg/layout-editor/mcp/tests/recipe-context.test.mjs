import assert from "node:assert/strict";
import { createServer } from "node:http";
import { test } from "node:test";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";

test("recipe context preserves raw empty and dormant flat menus without mode aggregation or writes", async (t) => {
  const scenePath = "Assets/LevelSets/test/scenes/one.unity";
  const infoPath = "Assets/LevelSets/test/data/one/LevelInfo_one.asset";
  const a = "a".repeat(32), b = "b".repeat(32);
  const catalog = { recipes: [{ guid: a, id: "ActiveModeRecipe", cookingStep: "GriddlePan" }, { guid: b, id: "DormantFlatRecipe" }] };
  const orderSequence = { exists: false, json: "" };
  const requests = [];
  let raw;
  const server = createServer((req, res) => {
    const url = new URL(req.url, "http://127.0.0.1");
    requests.push([req.method, url.pathname, url.searchParams.get("readOnly")]);
    res.setHeader("Content-Type", "application/json");
    if (req.method !== "GET") {
      res.statusCode = 405;
      res.end('{"error":"recipe context must stay read-only"}');
    } else if (url.pathname === "/api/level-recipes") {
      assert.equal(url.searchParams.get("assetPath"), scenePath);
      res.end(JSON.stringify(raw));
    } else if (url.pathname === "/api/recipes") {
      res.end(JSON.stringify(catalog));
    } else if (url.pathname === "/api/level/order-sequence") {
      res.end(JSON.stringify(orderSequence));
    } else {
      res.statusCode = 500;
      res.end('{"error":"mode or detail must be read explicitly by the caller"}');
    }
  });
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  t.after(() => { server.closeAllConnections(); server.close(); });
  const transport = new StdioClientTransport({
    command: process.execPath,
    args: [new URL("../dist/server.js", import.meta.url).pathname],
    env: { ...process.env, OC2_EDITOR_BRIDGE_URL: `http://127.0.0.1:${server.address().port}` },
    stderr: "pipe",
  });
  const client = new Client({ name: "raw-recipe-context-test", version: "1" });
  t.after(() => client.close());
  await client.connect(transport);

  // Mode-specific menus and scripted overrides are deliberately not available
  // through this context. Empty and dormant flat data must remain distinguishable.
  for (const guids of [[], [b], [a, a, b]]) {
    raw = { levelInfoAssetPath: infoPath, levelName: "Raw fixture", recipeGuids: guids,
      recipeIds: guids.map((guid) => guid === a ? "ActiveModeRecipe" : "DormantFlatRecipe"),
      optionalItems: [], matchlists: [] };
    const before = structuredClone(raw);
    const response = await client.callTool({ name: "oc2_get_level_recipe_context", arguments: { assetPath: scenePath, levelSet: "test" } });
    assert.equal(response.structuredContent.ok, true);
    assert.deepEqual(response.structuredContent.data, { levelRecipes: before, catalog, orderSequence });
    assert.deepEqual(raw, before);
  }
  assert.equal(requests.length, 9);
  assert(requests.every(([method, path]) => method === "GET" && ["/api/level-recipes", "/api/recipes", "/api/level/order-sequence"].includes(path)));

  await t.test("utensil usage reads only the effective mode menu and catalog", async () => {
    raw = { gameMode: "Horde", recipeGuids: [b], nativeRecipeGuids: [a, a] };
    const response = await client.callTool({ name: "oc2_get_recipe_utensil_usage", arguments: { assetPath: scenePath, levelSet: "test" } });
    const { total, cookware } = response.structuredContent.data;
    assert.equal(total, 1);
    assert.deepEqual(cookware, [{ id: "GriddlePan", name: "煎盘", count: 1, recipes: [{ id: "ActiveModeRecipe", name: "ActiveModeRecipe" }] }]);
    assert.deepEqual(requests.slice(9).sort(), [["GET", "/api/level-recipes", "true"], ["GET", "/api/recipes", "true"]]);
  });
});
