import { S } from "../state";
import { setStatus } from "../status";

/** 打开某 fileKey 的 3D 模型预览（Unity 导出 OBJ/MTL + 材质贴图，只读）。 */
export async function previewCounter3d(fileKey: string, title: string): Promise<void> {
  const entry = S.counter3d?.items[fileKey];
  if (!entry) {
    setStatus("该皮肤没有 3D 模型数据（先在 Unity 菜单运行「导出桌台皮肤 3D 模型与俯视图」）", false);
    return;
  }
  try {
    const { openModelPreview } = await import("../../modelPreview");
    openModelPreview({
      title: `3D 预览 · ${title}`,
      resourceBase: "/api/counter-skins/3d/",
      modelFileName: entry.obj,
      // 注意：mtlUrl 必须传相对文件名——MTLLoader.load 内部会再拼 setPath(resourceBase)，
      // 传绝对 URL 会双拼成坏地址；版本防陈旧由路由的 no-cache 响应头兜底。
      mtlUrl: entry.mtl,
      readonly: true,
      readonlyReason: "皮肤模型由 Unity 导出，只读预览",
      unitySize: { x: entry.size.x, y: entry.size.y, z: entry.size.z, minY: entry.minY },
    });
  } catch (error) {
    setStatus(`3D 预览加载失败：${error instanceof Error ? error.message : String(error)}`, false);
  }
}
