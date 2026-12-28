# UnityFile

个人 Unity TA 技术的练习项目（管线、材质、后处理、工具）。

## 目录说明

基于 **URP（Universal Render Pipeline）**，各模块按 `Assets` 下目录拆分，便于单独打开场景验证效果。

### `Assets/Assets`

通用资产库，供各测试场景复用：

| 子目录       | 内容                              |
| --------- | ------------------------------- |
| `Texture` | 漫反射/法线、CubeMap、噪声、MatCap 等贴图    |
| `Mesh`    | 模型（Suzanne、植被 LOD、测试用几何体等）      |
| `shader`  | 基础 Shader（如 `MuBan_PBR`）及简单测试场景 |
| `Mat`     | 基于 Lit / 自定义 Shader 的常用材质球      |
| `Perfab`  | 预制体（如 Suzanne）                  |

### `Assets/Settings`

URP **管线与 Renderer 资源**，按渲染路径分目录存放：

| 目录 | 说明 |
|------|------|
| `Forward` | 前向渲染管线资产（`Universal Render Pipeline Asset_Forward` 等） |
| `Defferred` | 延迟渲染管线资产（`Universal Render Pipeline Asset_Defferred` 等）；部分 Renderer Feature 示例挂在此 Renderer 上 |
| `Default` | 默认/通用 URP 配置 |
| 根目录 | `SampleSceneProfile` 等 Volume 配置 |

切换项目渲染路径时，在 **Project Settings → Graphics / Quality** 中指定对应的 URP Asset 即可。

### `Assets/Editor`

编辑器扩展与 TA 小工具：

- **`ShaderGUI`**：自定义 `ShaderGUI`、布局与示例 Shader（见同目录 `README.md`）。
- **`Tools/RampEditor`**：Ramp 渐变编辑与贴图导出。
- **[`Tools/TextureTools`](Assets/Editor/Tools/TextureTools/README.md)**：单选 `Texture2D`，在 Inspector 原生预览区用滚轮围绕中心缩放、拖动平移，点击「1:1」检查像素细节。
- **`Tools/SmoothNormalTools`**：模型平滑法线烘焙工具。
- **`Tools/MeshAttributeTransfer`**：网格顶点属性迁移。

### `Assets/RendererLibrary`

跨场景复用的 HLSL 头文件（`Shaders/HLSLInclude/`）：

- **`Math.hlsl` / `Node.hlsl`**：常用数学与节点式运算片段。
- **`Noise.hlsl` / `Hash.hlsl`**：噪声与哈希。
- **`Color.hlsl`**：颜色空间与调色相关。
- **`Wind.hlsl`**：风力摆动等顶点动画。
- **`VS_InstancedIndirect.hlsl`**：Indirect GPU Instancing 顶点入口示例。

### `Assets/Scripts`

- **`FlyCamera.cs`**：场景漫游用简易飞行相机。


### `Assets/Scenes/RendererFeature`

各 **URP Renderer Feature**（及配套 Shader、Volume、Compute）的独立示例，每个子文件夹通常含测试场景与实现代码：

- **RF_Default**：Renderer Feature 模板：Pass 注入、材质参数、Volume 联调的起步工程
- **BurshFilter**：全屏笔刷滤镜后处理（按键淡入淡出，支持 Grid / Packed 笔刷 UV）
- **HBAO**：Horizon-Based Ambient Occlusion 屏幕空间环境光遮蔽
- **RadialBlur**：屏幕模糊 / 径向模糊；含景深（Depth of Field）相关实现
- **PerObjectShadow**：R逐物体阴影（Caster + 屏幕空间阴影 Pass）
- **ShallowWater**：R浅水 / 海岸浅滩（Compute + 深度与水面的 Renderer Feature）
- **Hiz**：层级深度缓冲（Hi-Z）构建与采样示例
- **SSPR**：屏幕空间平面反射（Screen Space Planar Reflection）

部分效果在对应子目录下有更细的 `README`（例如 `BurshFilter/BrushFilter_README.md`）。

### `Assets/Scenes/Shader_test`

材质与 Shader 单点实验，各子目录自带场景与资源：

- **`Alpha`**：Alpha 裁剪 / 抖动透明（`AlphaDither`）。
- **`Distortion`**：屏幕扭曲、Grab 类效果与 Volume 联调。
- **`Math`**：Shader 内数学与 Ramp 可视化（`MathRamp`）。
- **`PBR`**：PBR 光照与材质写法练习。
- **`QuadrilateralContinuity`**：四边形连续 / 地形类着色（QC Terrain）。
- **`Rain`**：地面与墙面雨水、BRDF 与 lighting 拆分（`RianOnFloor` / `RianOnWall`）。
- **`Rim`**：边缘光（Rim Light）示例。
- **`Sdf`**：SDF 生成、混合与编辑器烘焙流程。
- **`xcp`**：综合场景（水体、全息、建筑等资源与 Shader）。
- **`八面体法线压缩`**：八面体法线编码 / 解码与压缩存储。
- **`头发高光`**：各向异性高光（Anisotropic Hair）。
- **`拼图`**：拼图相关 Shader / 场景实验。
- **`描边`**：描边（Outline）多种实现对比。
- **`深度模板测试`**：深度与模板缓冲测试场景。
- **`混合模式`**：混合模式（Blend Mode）对照。
- **`转场`**：画面转场效果。

### `Assets/Scenes/LookDev`

色彩与观感校准：

- **`LookDev.unity`**：LookDev 主场景。
- **`ColorCalinrator.prefab`**：色卡 / 灰阶校准预制体。
- **`Mat` / `Tex`**：校准用材质与 Diffuse、ColorChecker 等贴图。

### `Assets/Scenes/UnityTest`

Unity 渲染与管线相关的基础验证（非 Feature 封装）：

- **`SampDepthNormal`**：深度 / 法线采样与配套 Renderer Feature。
- **`Deffered`**：延迟路径与光照烘焙对照场景。
- **`Batch`**：Static / Dynamic / GPU Instancing / SRP Batcher 等合批对比。
- **`LightMap_test`**：光照贴图烘焙与查看。
- **`Fog`**：雾效与 Volume 配置。
- **`Fx_test`**：简单特效材质与发光贴图测试。



---

## 使用建议

1. 先确认 **Graphics** 使用的 URP Asset 与目标场景一致（前向 / 延迟）。
2. Renderer Feature 类效果：打开 `Scenes/RendererFeature/<效果名>/` 下 `.unity` 场景，并检查对应 URP Renderer 是否已添加该 Feature。
3. 材质类实验：直接在 `Scenes/Shader_test` 下按主题打开场景。
