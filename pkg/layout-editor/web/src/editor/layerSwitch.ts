import type { LayerKey } from "./state";

export const LAYER_LABEL: Record<LayerKey, string> = {
  items: "核心层",
  decor: "装饰层",
  floor: "地板层",
  background: "背景层",
  anim: "动画层",
  lights: "灯光层",
};

// 场景加载、分 P 和动画向导需要同步切层，避免它们反向依赖整个编辑器入口。
type LayerSwitch = (layer: LayerKey) => void;
let switchLayer: LayerSwitch | undefined;

export function registerLayerSwitch(handler: LayerSwitch): void {
  switchLayer = handler;
}

export function setLayer(layer: LayerKey): void {
  if (!switchLayer) throw new Error("编辑器尚未注册图层切换处理器");
  switchLayer(layer);
}
