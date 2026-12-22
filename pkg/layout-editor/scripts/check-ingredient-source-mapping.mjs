#!/usr/bin/env node
// Read-only regression for source-specific burger buns and pizza dough.
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import { createRequire } from "node:module";
import path from "node:path";
import vm from "node:vm";
import ts from "../web/node_modules/typescript/lib/typescript.js";

const root = path.resolve(new URL("../..", import.meta.url).pathname);
const readJson = file => JSON.parse(fs.readFileSync(path.join(root, file), "utf8"));
const groupsSource = fs.readFileSync(path.join(root, "layout-editor/web/src/recipeGroups.ts"), "utf8");
const compiled = ts.transpileModule(groupsSource, {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
});
const context = { exports: {}, require: createRequire(new URL("../web/src/recipeGroups.ts", import.meta.url)) };
vm.runInNewContext(compiled.outputText, context);
const { crateIngredientId, equivalentCrateIds } = context.exports;

const mappingCheck = [
  "import importlib.util, json, sys",
  "spec = importlib.util.spec_from_file_location('recipe_knowledge', sys.argv[1])",
  "module = importlib.util.module_from_spec(spec); spec.loader.exec_module(module)",
  "print(json.dumps({source: module.map_ingredient_name('Bun', {}, source) for source in ('core', 'dlc02', 'dlc08')}))",
].join("; ");
const sourceBuns = JSON.parse(execFileSync("python3", ["-c", mappingCheck,
  path.join(root, "layout-editor/scripts/update-recipe-knowledge.py")], { encoding: "utf8" }));
assert.deepEqual(sourceBuns, {
  core: "ChoppedBunSO",
  dlc02: "DLC02_ChoppedBun",
  dlc08: "DLC08_ChoppedBun",
});

for (const id of ["ChoppedBunSO", "DLC02_ChoppedBun", "DLC08_ChoppedBun", "DoughSO", "DLC05_Dough"]) {
  assert.equal(crateIngredientId(id), id, `${id} must keep its source-specific ID`);
  assert.deepEqual(Array.from(equivalentCrateIds(id)), [id], `${id} must not be covered by another crate source`);
}

const knowledge = readJson("layout-editor/scripts/data/recipe-knowledge.json");
const knownRecipes = new Map(knowledge.recipes.map(recipe => [recipe.id, recipe]));
assert.equal(knownRecipes.get("Burger_Hawaiian").ingredients[0], "DLC02_ChoppedBun");
for (const id of ["Burger_Plain_SO", "Burger_Cheese_SO", "Burger_LettuceTomato_SO", "Burger_CheeseLettuce_SO"]) {
  assert.equal(knownRecipes.get(id).ingredients[0], "DLC02_ChoppedBun", `${id} retains its reviewed bun source`);
}
assert.equal(knownRecipes.get("Pizza_Chicken_SO").ingredients[0], "DLC05_Dough");
assert.equal(knownRecipes.get("Pizza_Peperoni_SO").ingredients[0], "DLC05_Dough");
assert.equal(knownRecipes.get("Pizza_Plain_SO").ingredients[0], "DLC05_Dough");
assert.equal(knownRecipes.get("Pizza_Olives").ingredients[0], "DoughSO");
assert.equal(knownRecipes.get("DLC08_chickenburger").ingredients[0], "DLC08_ChoppedBun");

for (const file of ["layout-editor/web/public/recipes/dlc02.json", "layout-editor/web/dist/recipes/dlc02.json"]) {
  const recipe = readJson(file).recipes.find(item => item.id === "Burger_Hawaiian");
  assert.ok(recipe, `${file} must contain the Hawaiian burger`);
  assert.equal(recipe.ingredients[0], "DLC02_ChoppedBun");
  const ingredientGroup = recipe.cookingGroups.find(group => group.ingredients.includes("DLC02_ChoppedBun"));
  assert.ok(ingredientGroup, `${file} cooking groups must use the DLC02 bun ID`);
}

console.log("PASS: source-aware bun mapping, exact bun/dough crate IDs, and shipped recipe catalogs");
