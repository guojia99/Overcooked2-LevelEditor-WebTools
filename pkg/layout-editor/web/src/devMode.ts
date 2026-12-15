/** 共享菜谱库开发者模式（localStorage 开关 + 作用域类型）。 */

export type SharedLibraryId = "commonW2" | "commonW3" | "commonW5" | "commonW6";

export type RecipeAdminScope =
  | { kind: "set"; setName: string }
  | { kind: "library"; libraryId: SharedLibraryId };

const DEV_MODE_KEY = "crDeveloperMode";

export function isDeveloperModeEnabled(): boolean {
  return localStorage.getItem(DEV_MODE_KEY) === "1";
}

export function setDeveloperModeEnabled(on: boolean): void {
  localStorage.setItem(DEV_MODE_KEY, on ? "1" : "0");
}

export const SHARED_LIBRARIES: { id: SharedLibraryId; title: string; desc: string }[] = [
  {
    id: "commonW2",
    title: "commonW2 · Burger大全 / 炸物 / 意面",
    desc: "全关卡集共用的汉堡、炸物与意面扩展菜谱库。修改会影响所有引用该库的关卡集。",
  },
  {
    id: "commonW3",
    title: "commonW3 · 沙拉 / 果汁 / 炒饭 / 汤粥 / 冰淇淋 / 布丁 / 牛奶冰沙",
    desc: "Web 扩展共享菜谱库（沙拉、果汁、炒饭、汤粥、冰淇淋、布丁、牛奶冰沙）。修改会影响所有引用该库的关卡集。",
  },
  {
    id: "commonW5",
    title: "commonW5 · 卷饼 / 奶茶",
    desc: "Web 共享菜谱库（卷饼及中间备料、奶茶四件套与热水中间产物）。修改会影响所有引用该库的关卡集。",
  },
  {
    id: "commonW6",
    title: "commonW6 · 统一菜谱",
    desc: "统一食材新增的成品和备料，沿用原菜谱分类。修改会影响所有引用该库的关卡集。",
  },
];

export function libraryLabel(libraryId: SharedLibraryId): string {
  return SHARED_LIBRARIES.find((x) => x.id === libraryId)?.title ?? libraryId;
}

/** 资产是否属于指定共享库 custom_recipes 目录。 */
export function isInLibraryCustomRecipes(assetPath: string, libraryId: SharedLibraryId): boolean {
  const p = assetPath.replace(/\\/g, "/");
  return p.includes(`/${libraryId}/custom_recipes/`);
}

export function scopeTitle(scope: RecipeAdminScope): string {
  return scope.kind === "set" ? scope.setName : libraryLabel(scope.libraryId);
}
