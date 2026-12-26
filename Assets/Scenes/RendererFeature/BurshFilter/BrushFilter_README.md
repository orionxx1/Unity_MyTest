# BurshFilter（笔刷滤镜）

URP 全屏后处理：按键在「原画面」与「多层笔刷叠涂」之间过渡。笔触形状来自遮罩，颜色来自当前帧画面的局部重采样（不是单纯涂黑）。

视觉参数全部在 **材质** 上调；Volume 只负责开关和淡入淡出。

## 文件

| 文件 | 说明 |
|------|------|
| `BurshFilter.cs` | Renderer Feature、Pass、Volume、输入 Hook |
| `BurshFilter.shader` | `Hidden/Custom/BurshFilter` |
| `BurshFilter.mat` | Feature 引用的材质（笔刷 / Packed / Debug） |
| `BurshFilter.unity` | 示例场景 |
| `BurshFilter/Global Volume Profile.asset` | Volume：启用、按键、时长 |
| `CellUVPackBaker.cs` | Packed 格子离线装箱 |
| `Editor/CellUVPackBakerWindow.cs` | 菜单 **Tools / BurshFilter / Bake Packed Cell UV** |
| `CellUVPacked.png`（或 `.asset`） | 烘培：局部 UV + 图章中心 |
| `CellUVPackPreview.shader` / `.mat` | 单独预览烘培图（Quad） |

本项目 Feature 挂在 `Assets/Settings/Defferred/Universal Render Pipeline Asset_Defferred.asset`，**Material** 槽指向 `BurshFilter.mat`。插入点默认 `AfterRenderingTransparents`。

## 使用

1. URP Renderer 添加 **BurshFilter**，指定 `BurshFilter.mat`。
2. Volume Override：**Custom / Bursh Filter**，勾选 **启用**。
3. 在材质上设笔刷遮罩、**Cell Source**（Grid 或 Packed）。
4. **Play** 后按 Volume 里的触发键（默认 `B`）切换效果。

**Debug Mode ≠ Off** 时：不依赖 Fade，Scene 视图也可看格子；Preview / Overlay 相机始终不跑。

## Volume（只控制播放）

| 参数 | 说明 |
|------|------|
| 启用 | 正式效果开关（Debug 开着时可不依赖它） |
| 触发按键 | 按一下进入，再按恢复 |
| 变黑时长 / 恢复时长 | `_FadeAmount` 0↔1 的时间（秒） |
| 平滑过渡 | 对 Fade 做 SmoothStep |

按键在 `BurshFilterInputHook` 的 `Update` 里读（Pass 里读 `GetKeyDown` 会错过）。Pass 每帧只写 `_FadeAmount`，不覆盖材质上的笔刷参数。

## 材质

### 笔刷

| 参数 | 说明 |
|------|------|
| Brush Mask | R 通道为笔触形状 |
| Brush Angle Range | Grid：笔触朝向半幅；Packed：取色随机旋转半幅。180=任意方向 |
| Brush Content Size | Grid：遮罩白区占 UV 宽高，用于把笔触塞进格子 |
| Cell Color Scale | 格内重采样原图的缩放（越小越「糊成一块颜料」） |
| Layer Overlap | 多层 Fade 窗口重叠。0=上一层走完再开下一层；加大则两次循环穿插、中间不停顿 |

### Cell Source（关键字）

| 模式 | 含义 |
|------|------|
| **Grid** | 运行时规则格网 + `BrushSample`：每格随机旋转/缩放/偏移 |
| **Packed** | 采样烘培图。局部 UV 采遮罩；中心在 CellUV 的 BA。取色角由中心哈希，幅度用 Brush Angle Range |

Packed 指定 **Packed Cell UV** → `CellUVPacked`（**Point + Repeat**）。

### Debug

`Off` / `UVColor` / `Checker` / `Center`。`Debug Layer` 选第几层格子。Packed：`UVColor` 为章内 RG；`Center` 为 `packed.ba`（烘培中心）。空洞用 **Hole / Out Of Range**（默认蓝）。

## 多层 Fade

Shader 里有 7 套错开的 `scale / offset / seed`。循环层数由材质 **step count** 决定。

Packed 把 **整段 `_FadeAmount` 0→1** 分给各层，相邻层重叠 `1 / BRUSH_APPEAR_DURATION`（默认 duration=3，重叠 1/3 的本层时间）。第一层从 fade=0 起笔，最后一层在 fade=1 写满，回退时立刻动、开头没有空等。

每枚章用 `centerId` 的 `brushSeed` 错开：`wipe` 从 duration 降到 0，再减去 `(duration-1)*seed`，`mask - revealGap`。seed 大的先写满，seed=0 的在本层窗口结束时才写满。

## 两种方式的原理

两种路径要做的事相同：**给每个像素找到所属图章 → 用图章局部 UV 采 Brush Mask → 绕图章中心从原画面取一块颜色 → 按 Fade 混合。** 差别只在格子怎么来。

取色都围着图章中心从原画面收一块颜色。Grid 转到笔触轴再乘 `stampScale`；Packed 用 cell 中心哈希出随机角（`Brush Angle Range`），再乘 `CellTexScale`。

```text
Grid:   colorUV = Rotate(uv - center, -angle) * CellTexScale * stampScale + center
Packed: colorUV = Rotate(uv - center, -hash(center)) * CellTexScale + center
```

---

### 1. Grid（运行时格网）

屏幕 UV 乘层 `scale` 再加 `offset`，得到无限规则方格：`cell = floor(baseUV)`，`fracUV` 是格内 0–1。

每格用哈希得到随机 **角、缩放、格内偏移**。旋转后的笔触 AABB 必须塞进单位格，因此：

```text
sMax = 0.9 / AABB边长
stampScale = lerp(sMin, sMax, 随机)
```

细长笔刷一转，AABB 变大，`stampScale` 被压小 → **格内大量像素 `brushUV` 出界，mask=0，格子之间出现缝**。多层错位格网就是用来补这些缝。

遮罩：把 `fracUV` 相对图章中心旋转、除以 `stampScale` 和 Content Size，得到 `brushUV`，采 Mask 的 R。

取色：中心 `stampCenterSS` 由格子中心 + 格内偏移变回屏幕 UV，再用上面的共用公式。

**特点**：全解析、可调角度/白区；代价是每像素算格网，且单层覆盖差。

---

### 2. Packed（离线装箱图）

离线在环面画布上从大到小盖**互不重叠**的旋转矩形，把章内 UV 和中心写进一张贴图。运行时 Point + Repeat 采样即可，不再现场算格网。

**CellUV**

| 通道 | 含义 |
|------|------|
| RG | 该像素在所属图章里的 0–1（已含旋转），直接当 `brushUV` 采 Mask |
| BA | 图章中心，相对这一格，不做环面折返。大约在 [-1, 2]，存进贴图前映射到 [0, 1] |

运行时：`packUV` 采 CellUV → Mask 用 RG。中心把 BA 从 [0, 1] 还原到 [-1, 2]，再加上 `floor(packUV)`（当前这一张平铺图的左下角），得到这一格自己的中心。取色角用该中心做哈希，幅度为 **Brush Angle Range**。贴图重复多少次，原图就被采多少个不同位置。跨边的两半不再共用一个环面中心，所以相邻两张图的接缝上，原来绕过去的那一笔会拆开。

装箱故意不重叠，旋转矩形铺不满平面，所以会有空洞（Debug 里蓝色）。多层用不同 scale/offset 重复同一张图补洞。覆盖率到不了 100%。

菜单 **Tools → BurshFilter → Bake Packed Cell UV**；分辨率可选 **128 / 256 / 512 / 1024**。默认 **Export As PNG**（线性 RGBA8、无压缩、Point + Repeat）；取消勾选可写 **RGBAHalf .asset**（精度更高）。窗口里还有半尺寸、长宽比、尝试次数等说明。改通道布局后需重新 Bake，材质引用路径不变时可覆盖同名 PNG。

**特点**：格子形状、大小、朝向在烘培时已经铺开，运行便宜，单层覆盖通常优于 Grid；改布局需要重新烘培。

---

### 对比

| | Grid | Packed |
|--|------|--------|
| 格子来源 | 每帧 `floor` + 哈希 | 一张烘培图 |
| 笔触朝向 | 运行时随机，再 AABB 塞进方格 | 烘培时矩形已旋转，局部 UV 已含角 |
| 空隙 | 塞格导致图章缩小，缝大 | 章与章不重叠，缝是装箱剩余 |
| 取色 | 解析中心，绕笔触轴旋转再缩放 | 烘培中心，中心哈希随机旋转再缩放 |
| 改布局 | 改材质参数即可 | 重新 Bake |

## 烘培流程：格子怎么放、cellUV 怎么定

画布是 `res × res` 的**环面**（左右、上下相接）。每个像素最多属于一枚图章（不重叠）。空像素保持 B=0，运行时当空洞。

### 1. 怎么决定「下一枚章放哪」

1. 尺寸从 **Max Half Size** 按 **Size Step** 缩小到 **Min Half Size**。大章先占空地，剩下的缝给小章。
2. 每一档随机试放多次（**Attempts / Level**）：
   - 在尚未占用的像素上取中心（先随机探，失败再扫空位）。中心用像素中心 `(cx+0.5, cy+0.5)`。
   - **Aspect Range**：X 乘局部半宽，Y 乘局部半高（相对当前档 `half`）。再随机角（**Angle Range**）。
   - **试放**：把旋转矩形盖到的每个像素（跨边则 wrap 到对侧）查占用表。只要碰到已占用像素，整枚丢弃。
   - 能放下才真正写入。半尺寸限制在 `res/4` 以内，避免环面上和自己重叠。

旋转矩形无法无缝铺满平面，所以最后一定有空隙。

### 2. 怎么确定每个像素的 cellUV（局部 0–1）

对落在图章里的像素 `p = (x+0.5, y+0.5)`，相对中心 `c` 做**环面最短向量**（折到 `[-res/2, res/2]`），再乘 **R(-θ)** 转到图章局部轴：

```text
d     = WrapToHalf(p - c)          // 环面位移，单位：像素
(lx, ly) = R(-θ) · d
u     = lx / (2·hx) + 0.5
v     = ly / (2·hy) + 0.5
```

`u,v ∈ [0,1]` 才算在矩形内。这就是 CellUV 的 **RG**：图章局部坐标，**已经含旋转**。中心对应 `(0.5, 0.5)`，沿局部 x 走到边是 `u=0` 或 `1`。跨贴图边的同一枚章，左右两半用同一套 `Wrap` 位移，局部 UV 连续，不要对 RG 再 `frac`。

写入：

- CellUV：`(u, v, encode(centerLocal))`。`centerLocal` 是中心相对这一格的坐标，不折回 [0, 1]。格子内部就是 `cx/res`；像素是从左边绕进来的，中心写成 `cx/res + 1`（落在本格右边外面）；从右边绕进来则是 `cx/res - 1`。半尺寸最大约 `res/4`，所以范围大约是 (-1, 2)，用 `(centerLocal + 1) / 3` 存进 [0, 1]。

### 3. 和运行时的对应

Shader 用 Point+Repeat 采 `packUV`。Mask 直接用 RG 当 `brushUV`。取色需要屏幕上的图章中心：

```text
centerLocal   = CellUV.ba * 3 - 1            // 还原 [-1, 2]
centerPack    = floor(packUV) + centerLocal  // 当前这张图的左下角
dPack         = packUV - centerPack
stampCenterSS = uv - dPack / packScale       // packScale 与查找 UV 的缩放一致
```

取色位移用 `centerPack`（含平铺格左下角）。取色角**不要**哈希 `centerPack` 或 `floor(packUV)`，只哈希 `frac(centerLocal)` 量化后的 8bit id，幅度为 Brush Angle Range：

```text
centerId = round(frac(centerLocal) * 255)
angle    = (hash(centerId, layerSeed) * 2 - 1) * BrushAngleRange
colorUV  = Rotate(uv - stampCenterSS, -angle) * CellTexScale + stampCenterSS
```

所以 **CellUV.RG 回答「章内哪一点」；CellUV.BA 回答「中心相对这一格在哪」；平铺序号只加在位移上，不加进取色角。**

#### 取色角 seed 的精度

PNG 是 8bit，BA 解成 `centerLocal = ba * 3 - 1` 后章边上会有一点点误差。`centerPack` 当颜色看是齐的，但：

- **`round(centerPack * 4096)`**：误差被放大，轮廓上会跳到隔壁整数，同一章出现两种角（接缝）。
- **seed 里加 `floor(packUV)` / `tile * N`**：一枚章只要跨过 packUV 的整数线（平铺格边界），`floor` 会变，同一章又被切成两种角。

因此 seed 只用 `frac(centerLocal) * 255`（和贴图量化一致，跨边两半差整数、`frac` 后相同），层与层的差异交给 `layerSeed`。`floor(packUV)` 只用于 `stampCenterSS`，保证每格采到原图不同位置。

## 相关调试资源

- `CellUVPackPreview`：Quad 上看烘培图（Packed / Mask / Seed / Repeat2x2）。
- 旧的 `CellUVDebug.shader` 仅用于研究顶点抖动，不是主效果路径。

