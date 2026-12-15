// 仅在装饰物预览切到 3D 时加载，保留 Three.js 的按需导出。
export {
  AmbientLight, Box3, Color, DirectionalLight, GridHelper, LoadingManager,
  PerspectiveCamera, Scene, Vector3, WebGLRenderer,
} from "three";
export { OrbitControls } from "three/examples/jsm/controls/OrbitControls.js";
export { OBJLoader } from "three/examples/jsm/loaders/OBJLoader.js";
export { MTLLoader } from "three/examples/jsm/loaders/MTLLoader.js";
