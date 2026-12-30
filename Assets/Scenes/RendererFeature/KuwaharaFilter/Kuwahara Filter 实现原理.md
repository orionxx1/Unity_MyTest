
**怎样把花叶合成大块颜色，同时保住屋檐那条细斜线？**
Kuwahara 在每个像素周围比较几组样本。组内颜色越接近，这一组对结果的影响就越大。三种模式的区别在于怎样分组，以及怎样用各组的均色算出最终颜色。

![同一机位的 Unity 渲染局部，左上关闭、右上 Classic、左下 Generalized、右下 Anisotropic](PrincipleFigures/KuwaharaUnityComparison.png)

| 左列                                    | 右列                                      |
| ------------------------------------- | --------------------------------------- |
| **左上 · 关闭**看花叶间的亮点和招牌小字               | **右上 · Classic**花叶并成方块，招牌下方的细线被大幅简化     |
| **左下 · Generalized**花朵呈圆形色斑，屋檐边缘有小段起伏 | **右下 · Anisotropic**看右上方的屋脊，深色笔触沿斜线连接起来 |


## 一、效果原理与方案比较

### 1.1 一条明暗边界为什么会被抹掉

深色屋瓦紧挨白云。要抹平瓦面上的小亮点，最简单的做法是取周围像素的平均色。可窗口一旦越过屋檐，白云就会把暗瓦提亮，边界也随之变宽。

**先判断哪些邻居适合一起平均**
跨过屋檐的区域既有亮云又有暗瓦，颜色起伏大。只覆盖瓦面的区域颜色更均匀，它的均色更适合代表瓦面上的像素。

这种判断只依赖局部颜色。招牌上的小字和瓦面上的纹理都可能被抹掉。

### 1.2 Classic · 从四个区域中选一个

![半径为 1 时，中心像素与左上、右上、左下、右下四个重叠窗口的亮度统计|955](PrincipleFigures/KuwaharaQuadrants.png)

**比较四个区域**
左上、右上、左下、右下四个窗口都包含中心像素。均值代表区域的颜色，亮度方差衡量区域内的明暗起伏。

**选取亮度方差最小的区域**
用它的平均颜色替换中心像素，让边界同一侧的像素保持相近的颜色。图中选中左上区域，中心灰度仍为 **0.2**。

四个方窗计算简单，也容易留下方块感。两个区域的方差相近、均色却相差很大时，轻微扰动就可能让选区换边。斜线因此出现台阶，运动时还可能闪烁。

### 1.3 Generalized · 让八个方向共同决定颜色

如果左上和左下都覆盖了颜色均匀的暗瓦，两个区域就可以一起提供颜色。Generalized 将这个思路推广到八个方向，让颜色更均匀的方向占更大比重。

![论文图 3：同一列比较同一种局部结构，三行依次是四象限、固定方向与随结构变形的方向窗口|471](PrincipleFigures/KuwaharaWindows2009.png)

*原图节选自 Kyprianidis、Kang、Döllner（2009），[Image and Video Abstraction by Anisotropic Kuwahara Filtering，图 3，PDF 第 3 页](https://www.kyprianidis.com/p/pg2009/jkyprian-pg2009.pdf#page=3)。红色标出示例中采用或偏重的区域。*

- **横着比较同一种方法**
  从左到右依次是平坦区域、直角和斜边。观察采样窗口怎样随轮廓变化

- **竖着比较同一条斜边**
  第一行只选一块矩形，第二行混合多个方向的均色，第三行还让窗口沿斜边拉长

论文用圆盘说明方向分区。本项目的 Generalized 在**正方形窗口**内计算八个方向的权重

#### 1.3.1 八个方向在哪里

以当前像素 **C** 为中心，每隔 45° 画一根指针，分别指向八个扇区的中心。八个扇区彼此重叠，同一个像素可以按不同权重参与多个扇区的计算。

![八张对齐的 7×7 方向权重图，依次标明左上、上、右上、左、右、左下、下、右下及 Shader 下标|915](PrincipleFigures/SectorMap.png)

**对齐黄点 C，比较同一个像素的颜色深浅**
C 位于正中心，八个方向各分得 12.5%。再看红框 P，右下方向的颜色最深，说明 P 对这个扇区的贡献最大。

**按位置读编号**
图中向右为 +x，向下为 +y。从正下方转向右下，依次是 **0 下 → 1 右下 → 6 右 → 7 右上 → 4 上 → 5 左上 → 2 左 → 3 左下**。

编号对应项目中 [AxisWeights](KuwaharaSectorFilter.hlsl) 的数组下标。查相反方向时可以成对看，例如 2 和 6 左右相对，0 和 4 上下相对。

#### 1.3.2 先给样本分配方向，再给扇区分配贡献

| 阶段   | 解决的问题         | 例子                                         |
| ---- | ------------- | ------------------------------------------ |
| 样本分配 | 这个邻居应当影响哪些方向？ | 正好落在两个扇区交界的花瓣可同时影响两边越靠近中心，通常越重要。       |
| 扇区混合 | 哪些方向的均色更可信？   | 同时覆盖花瓣和暗叶的扇区颜色起伏大，贡献降低主要覆盖花瓣的扇区获得更大比重。 |

把窗口扩成 7 × 7，左边四列灰度为 0.2，右边三列为 0.8。C 位于暗侧最后一列，向右、向下各走一步就是亮像素 P。

![左侧标出 C 和亮样本 P，中间显示 P 分到八个扇区的几何比例，右侧显示八个扇区最终混色占比|906](PrincipleFigures/TwoVotes.png)

1. **先看 P 的位置**
P 位于 C 的右下方，对右下扇区的贡献最大。

2. **比较各扇区内的颜色变化**
   右下扇区横跨明暗边界，颜色起伏大。左侧扇区主要覆盖暗区，颜色最均匀。

3. **混合各扇区的均色**
   左侧扇区对 C 的最终颜色贡献最大。C 的灰度从 0.2 变为 **0.222**，仍接近暗侧原色。

**青色条和橙色条怎么看？**
青色条表示 P 对各扇区的贡献，橙色条表示各扇区对 C 的贡献。两列刻度不同，各自合计为 100%。

本图沿用第 2.3 节的离线示例参数，基础半径为 3，完整采样一次，强度为 1。三个 RGB 通道取相同的灰度值。

混合多个方向能缓和选区突然换边的问题，让花叶形成圆润的色块。代价是需要维护八组颜色统计。细线和小字周围的背景通常更平坦，容易盖住这些细节。固定的窗口还会跨过倾斜的屋檐。

### 1.4 Anisotropic · 让窗口跟着轮廓转动

沿着屋檐走几步，多半仍是深色瓦片。横穿屋檐走同样的距离，就可能采到白云。Anisotropic 让窗口沿轮廓拉长、垂直于轮廓收窄，八个扇区也跟着旋转和伸缩。

#### 1.4.1 先找跨过边界的方向，再沿边界取样

![平面、竖直边、斜屋檐和交叉纹理的数值示意，橙色梯度横穿边缘，青色切线沿着边缘，金色椭圆表示覆盖范围|944](PrincipleFigures/EdgeDirection.png)

**橙色箭头指向颜色变化最快的方向**
第二格中，向右越过竖边会迅速变亮。这个方向叫梯度方向。与它垂直的青线沿着轮廓，叫切线。第三格换成斜屋檐，金色椭圆的长轴也跟着青线转动。

**怎样判断附近的轮廓是否走向一致？**
滤镜把横向、纵向的变化强度和两者的关联记录在**结构张量**里，再对邻域做平滑。这样，细线两侧方向相反的梯度也能共同指示同一条轮廓。

根据这份统计，滤镜得到切线方向和方向一致程度 **A**。A 越接近 1，椭圆越长。第一格的平墙几乎没有变化，第四格的交叉纹理有多个方向竞争。两者都缺少主导方向，A 接近 0，窗口接近圆形。

#### 1.4.2 椭圆怎样决定哪些像素能进来

![同一组格点上的广义正方形、各向异性圆形与斜椭圆，比较暗亮两侧的 B 和 E 两个位置|829](PrincipleFigures/Footprints.png)

固定斜边、中心 C 和基础半径 3，关闭交错采样，Alpha 沿用第 2.3 节的示例值。中图和右图分别将 A 设为 0 和 0.934，观察哪些格点进入窗口。

| 跟踪的点 | 左图 · 广义方窗 | 中图 · 圆窗 | 右图 · 沿斜边的椭圆 |
| --- | --- | --- | --- |
| **B** 右移 2、下移 2，跨到亮侧 | 采到 | 采到 | 越过短轴，被排除 |
| **E** 右移 4、上移 4，沿屋檐走 | 超出窗口 | 超出窗口 | 落在长轴上，参与计算 |
| 实际覆盖 | 49 个位置 | 29 个位置 | 31 个位置 |

**哪些像素进出了窗口？**
从圆窗到椭圆窗，格点总数只增加了两个。沿屋檐的远处瓦片进入窗口，短轴方向的亮云被排除。A 为 0 时窗口恢复为圆形，四角仍在采样范围外。

#### 1.4.3 椭圆内的八个方向在哪里

![论文图 3，左侧是随轮廓旋转的椭圆，右侧为映射后的单位圆盘](PrincipleFigures/KuwaharaMap2010.png)

*原图节选自 Kyprianidis、Semmo、Kang、Döllner（2010），[Anisotropic Kuwahara Filtering with Polynomial Weighting Functions，图 3，PDF 第 2 页](https://www.kyprianidis.com/p/tpcg2010/jkyprian-tpcg2010.pdf#page=2)。*

**从屏幕上的椭圆找到所属扇区**
先把采样点绕中心转回局部坐标，再按长、短半轴分别缩放。斜椭圆就映射到半径为 0.5 的参考圆盘上，再计算八个方向的权重。

下图反过来演示每个扇区在屏幕上的位置。

![项目扇区编号从局部圆盘旋转到斜屋檐再拉伸，2 和 6 沿切线延伸，0 和 4 沿法线收缩|878](PrincipleFigures/LocalAxes.png)


![论文图 5 的八个方向权重曲面和对应的椭圆权重热图，上下对齐观察同一扇区|981](PrincipleFigures/KuwaharaWeights2010.png)

*原图节选自 Kyprianidis 等（2010），[多项式权重论文，图 5，PDF 第 3 页](https://www.kyprianidis.com/p/tpcg2010/jkyprian-tpcg2010.pdf#page=3)。上排是各方向的权重曲面，下排是相应的椭圆权重。论文图按作者的顺序排列，项目下标以本节彩色编号图为准。*

**沿同一列看权重峰**
上排曲面最高的部分，对应下排椭圆里的红黄色区域
横向看，八个峰围着同一个中心依次换位
峰值表示样本对扇区的几何权重
扇区对最终颜色的贡献还取决于内部颜色是否均匀

沿屋檐取样能让色块顺着轮廓连起来，代价是每个像素都要先估计方向
拐角处若把两条边误判成同一方向，笔触就可能越界
可以对照第 2.3.3 节的方向场，先检查切线，再检查笔触长度

### 1.5 用同一块屋檐做选择

![屋檐局部放大，依次为原图、经典、广义和各向异性滤波|745](PrincipleFigures/KuwaharaDetail.png)

三张结果都只滤波一次。沿屋檐从左下看向右上，检查轮廓是否连续。再看左侧花叶能合成多大的色块，以及招牌上的字还剩多少笔画。

| 方案 | 需要的输入 | 采样和决策 | 常见代价与局限 | 适合优先尝试的画面 |
| --- | --- | --- | --- | --- |
| Classic | 颜色 | 四块重叠矩形，取最平坦区域 | 半径增大时样本数按面积增长，方向切换容易露出方块 | 想要硬边、块面感，或先建立性能基线 |
| Generalized | 颜色 | 多方向软分区，按区域稳定性混合 | 每个样本要参与多组统计，微小纹理容易合并 | 花叶、云团和连续的圆润色块 |
| Anisotropic | 颜色及由它提取的方向场 | 旋转椭圆内做方向加权 | 额外的方向估计、缓存和随轮廓变化的循环范围 | 屋脊、发丝、枝条等有明确走向的内容 |

如果读者只想复现开头的画面，可以直接跳到[第三章](#usage)
下面跟着黄圈里的一个像素，看看三种做法在本项目中具体读了什么、写了什么

<a id="implementation"></a>

## 二、项目方案与验证

本场景使用 **Unity 2022.3.62f3、URP 14.0.12**，渲染包嵌入项目。版本见 [ProjectVersion.txt](../../../../ProjectSettings/ProjectVersion.txt) 和 [packages-lock.json](../../../../Packages/packages-lock.json)。

**场景当前使用 Anisotropic**
[KuwaharaProfile.asset](KuwaharaProfile.asset) 开启半分辨率、交错采样和对称权重复用。
Classic 方便观察选区切换，Generalized 用来对照固定窗口与方向自适应窗口的区别。复现过程图用第 2.3 节的参数，查看场景保存值用第 3.3 节。

| 接入时遇到的问题 | 项目中的处理 | 怎样验证 |
| --- | --- | --- |
| 下载的三个相机脚本通过 `OnRenderImage` 和 `Graphics.Blit` 驱动 | [Renderer Feature](KuwaharaRendererFeature.cs) 负责调度，三种材质共用全屏输入与强度混合 | Scene 中选择 Global Volume 切换 Mode，检查相机上的组件和最终画面 |
| 原有参数散落在三个脚本里 | [Volume 组件](KuwaharaVolume.cs) 统一提供设置，按模式向选中的材质传参 | 把 Intensity 设为 0，确认滤镜退出，再恢复为 1 |
| 各向异性模式需要有符号的方向数据 | 采用半精度浮点纹理，最后一次平滑时同时生成方向场 | 查看交叉项和方向角能否保留负值，观察两侧斜边 |
| 迭代期间要读上一遍结果，又要保留可用的相机颜色 | 全分辨率在相机与临时颜色间交替读写。半分辨率在两张缩小纹理之间迭代，最后放大一次 | 对照第 2.5 节核查 1、2、3、4 次迭代的目标纹理 |

### 2.1 共用渲染流程

Feature 在 `BeforeRenderingPostProcessing` 读取相机颜色
此时透明物体通常已绘制完成，滤波结果会交给 URP 内置后处理。方向也从颜色变化中估计
全屏绘制方式见 [URP 14 全屏 Blit 示例](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@14.0/manual/renderer-features/how-to-fullscreen-blit.html)。

```text
当前相机的 Volume Stack ──── 模式、强度、核大小、迭代次数
                              ↓
滤镜输入 ──┬─ Classic / Generalized ───────────────┐
           │                                      ↓
           └─ Anisotropic → 张量 → 模糊 → 方向场 → 颜色滤波
                                                  ↓
                          滤镜输入 ⇄ 临时颜色，交替写入
                                                  ↓
                              必要时复制回相机 → URP 后处理
```

[KuwaharaRendererFeature.cs](KuwaharaRendererFeature.cs) 的 `Create` 创建材质和渲染 Pass，`AddRenderPasses` 逐相机判断是否入队。入队后，`OnCameraSetup` 准备纹理，`Execute` 提交绘制。

```text
若相机不是 Game 或 SceneView，或未开启后处理，或不负责最终输出 → 跳过
从当前 Volume Stack 取 KuwaharaVolume
若组件未激活、强度为零或选中模式缺少材质 → 跳过
将混合后的参数写入材质
input = Half Resolution 开启时，将相机颜色缩小到 reduced；否则直接用 camera
若为 Anisotropic → 从未滤波的 input生成一次方向场，选 Shader Pass 3
否则 → 选该模式的 Shader Pass 0

source = input
重复 Passes 次：
    destination = source 是 input 时选 color，否则选 input
    filtered = 对 source 执行选中的滤波算法
    destination.rgb = lerp(source.rgb, filtered.rgb, Intensity)
    destination.a = source.a
    source = destination
若 source 不是 camera → 半分辨率时双线性放大回 camera，全分辨率时直接复制
```

**两次迭代怎样传递颜色？**
全分辨率下，第一遍从相机颜色 `camera` 读取，写入临时纹理 `color`（`_KuwaharaColor`）
第二遍读取完整的第一遍结果，写回相机
每一遍都会按 Intensity 混合，因此调整强度也会改变下一遍的输入

#### Half Resolution · 只缩小滤镜的工作纹理
在 **Global Volume → Kuwahara Filter → Half Resolution** 勾选左侧覆盖框，用右侧开关切换。场景 Profile 已开启，组件初始值为关。
开启后，先用双线性采样把相机颜色的宽高各减半，奇数向上取整。三种模式都在小图上滤波，Anisotropic 的结构张量和方向场也使用小图。最后双线性放大，写回原尺寸的相机颜色目标。

```text
以 1920 × 1080、Passes = 2 为例
关    camera → color → camera                       两次全尺寸滤波
开    camera → reduced → color → reduced → camera    缩小、两次小图滤波、放大
                 └───── 960 × 540 ─────┘
```

![相同机位及参数下，左边全分辨率，右边半分辨率，注意招牌红圈和细字|690](PrincipleFigures/KuwaharaHalfComparison.png)

**比较屋檐和招牌红圈**
左右两图取自 1080p 输出的同一块 520 × 286 像素区域，按原尺寸显示。
半分辨率下，一个采样步长对应约两个屏幕像素。
核大小相同时，花叶更容易合成大块。

**保留原有笔触大小**
开启 Half Resolution 后，Kernel Size 沿用原值。
以 Generalized 的 6 为例，可先试 4，再试 2。两档放大后的半径分别约为 4 和 2 个屏幕像素，原来的半径 3 介于两者之间。

**检查小字和透明边缘**
每遍都在小图上混合颜色。只要强度大于零，缩放就会平滑细节并重采样 Alpha。强度为零时跳过整个滤镜。

### 2.2 跟踪黄圈像素的三条计算路径

**跟踪黄圈里的像素**
从图像左上角起算，屋檐上的黄圈位于 **(127, 30)**。下面依次看哪个象限被选中、哪个扇区贡献最大，以及椭圆为何接近水平。

**过程图怎样生成？**
CPU 按三个 Shader 的公式离线计算。将 [Back.mat](Back.mat) 引用的 [场景背景](../../../Assets/Texture/wallhaven-9odpg8.jpg) 居中裁成 16:9，缩到 **192 × 108**，在线性 RGB 中滤波，再转回 sRGB 显示。越界时取最近的有效像素。第 1.5 节取其中 96 × 54 像素，用最近邻放大。

| 对照项                       | 离线演示设置                                                                                    |
| ------------------------- | ----------------------------------------------------------------------------------------- |
| Classic                   | Kernel Size = 3                                                                           |
| Generalized 与 Anisotropic | Kernel Size = 6，基础半径 3，Sharpness = 11.52，Hardness = 4.8，Zero Crossing = 1.656，Use Zeta 关闭 |
| Anisotropic               | Alpha = 0.92，方向由原图计算                                                                      |
| 混合与迭代                     | Intensity = 1。模式对照用一遍，广义模式额外展示第二遍                                                         |

#### 2.3.1 Classic · 一次 Pass 怎样选出最平坦的象限

在 [KuwaharaRendererFeature.cs](KuwaharaRendererFeature.cs) 的 `KuwaharaPass.Execute` 中，Classic 每次迭代都用 `classic` 材质执行 [Kuwahara.shader](Kuwahara.shader) 的 **Pass 0**。下面跟踪第一遍绘制，关闭 Half Resolution，看相机颜色 `camera` 中的黄圈像素怎样写入临时纹理 `color`。

```hlsl
// Pass 0 的片元入口。每个输出像素执行一次 fp，i.texcoord 指向输入纹理的对应位置。
float4 fp(Varyings i) : SV_Target {
    // ① 固定半径。_KernelSize = 3，每个象限包含中心像素。
    float windowSize = 2.0 * _KernelSize + 1;          // 整个窗口宽 7 像素
    int quadrantSize = int(ceil(windowSize / 2.0));    // 每个象限宽 4 像素
    int numSamples = quadrantSize * quadrantSize;      // 每个象限采样 16 次

    // ② SampleQuadrant 统计一个象限，返回值的 rgb 存均色，a 存亮度方差。
    // 参数依次为中心 UV、横向起止偏移、纵向起止偏移、样本数。偏移以像素为单位。
    float4 q1 = SampleQuadrant(i.texcoord, -_KernelSize, 0, -_KernelSize, 0, numSamples); // 左上
    float4 q2 = SampleQuadrant(i.texcoord, 0, _KernelSize, -_KernelSize, 0, numSamples);  // 右上
    float4 q3 = SampleQuadrant(i.texcoord, 0, _KernelSize, 0, _KernelSize, numSamples);   // 右下
    float4 q4 = SampleQuadrant(i.texcoord, -_KernelSize, 0, 0, _KernelSize, numSamples);  // 左下

    // ③ 标记所有方差最小的象限。匹配的分量为 1，其余为 0。
    float minstd = min(q1.a, min(q2.a, min(q3.a, q4.a)));
    int4 q = float4(q1.a, q2.a, q3.a, q4.a) == minstd;

    // ④ q 中每个 1 表示对应象限达到了最小方差。dot(q, 1) 统计这样的象限有几个。
    float3 rgb;
    if (dot(q, 1) > 1)  // 至少两个象限并列最小，源码在这里平均全部四个象限的均色
        rgb = (q1.rgb + q2.rgb + q3.rgb + q4.rgb) / 4.0;
    else
        rgb = q1.rgb * q.x + q2.rgb * q.y + q3.rgb * q.z + q4.rgb * q.w;

    // 按强度混合并保留输入 Alpha。这里合并了源码中两处相同的返回操作。
    return BlendKuwahara(i.texcoord, saturate(float4(rgb, 1.0)));
}
```

![Classic 从输入到均值对照、象限选择和最终输出|697](PrincipleFigures/KuwaharaClassicSteps.png)

**图 01 · 输入图像**
看黄圈上方的屋檐斜线。对照图 02 和图 04，观察深色屋檐与浅色墙面之间的边界。

**图 02 · 同半径的方框均值**
“同半径”指它和 Classic 都从中心像素向上下左右各取 3 个像素
“方框均值”就是把这个 7 × 7 方框内的 49 个像素等权平均
屋檐和墙面的颜色混在一起，斜线变模糊了

**图 03 · 方差最小的象限**
每个像素的颜色标出哪个象限的亮度方差最小。黄圈对应的位置是金黄色，表示选中了右下象限。白色表示有多个象限并列。

**图 04 · Classic 输出**
黄圈位置取右下象限的 16 个像素的均色。沿屋檐看，深浅两侧的分界比图 02 更清楚。


**① 确定本次绘制的采样范围**
`SetParameters()` 把 Kernel Size 的值 3 写入 `_KernelSize`，Classic 将它用作采样半径。以黄圈像素为中心，`fp` 沿水平和竖直方向分别取偏移 −3 到 +3 的像素，得到 7 × 7 的采样窗口。

沿穿过黄圈的中心行和中心列划分窗口，四个象限都包含中心像素。以右下象限为例，从中心向右、向下各走 3 格，连同起点，每边都有 4 个像素。四个 4 × 4 象限合计采样 64 次，覆盖 49 个位置，其中中心像素读了四次。

**② 进入 SampleQuadrant，分别计算选区依据和候选颜色**
以右下象限 `q3` 为例，横纵偏移都从 0 取到 3。下面展开这一次调用，看看同一个样本怎样参与两种统计。

```hlsl
float4 SampleQuadrant(float2 uv, int x1, int x2, int y1, int y2, float n) {
    float luminance_sum = 0, luminance_sum2 = 0;
    float3 col_sum = 0;
    for (int x = x1; x <= x2; ++x) {
        for (int y = y1; y <= y2; ++y) {
            // 用工作纹理的单像素 UV 步长，把偏移换成采样坐标。
            float3 pixel = SampleSource(uv + float2(x, y) * _KuwaharaTexelSize.xy).rgb;
            float l = luminance(pixel);  // 用原始 RGB 与 (0.299, 0.587, 0.114) 做点积
            luminance_sum += l;
            luminance_sum2 += l * l;
            col_sum += saturate(pixel);  // 每个通道先限制到 [0, 1]，再累加
        }
    }

    float mean = luminance_sum / n;
    float std = abs(luminance_sum2 / n - mean * mean);  // 亮度方差，计算到这里没有开平方
    return float4(col_sum / n, std);                    // 把方差暂存在 a 分量，交给 fp 比较
}
```

第 1.2 节的灰度样本只要统计一个数。换成彩色输入后，Shader 仍只比较亮度方差，省去了分别计算三个通道方差的开销。两种颜色即使色相差异很大，只要亮度接近，也可能被选进同一块平坦区域。

选区和输出对高亮像素的处理也有区别。超过 1 的通道值会影响亮度方差，但计算均色时最多按 1 累加。因此即使选中了高亮区域，滤波得到的均色也会丢失超出 1 的亮度信息。

**③ 回到 fp，比较四个象限的亮度方差**
按源码调用顺序排列，黄圈像素的四个候选值如下。

| 返回值 | 区域 | 亮度方差（`.a`） | 选中标记 | 图 03 图例色（PNG 的 8 位 RGB） |
| --- | --- | ---: | --- | --- |
| `q1` | 左上 | 0.012773 | `q.x = 0` | 青绿 (30, 127, 128) |
| `q2` | 右上 | 0.018985 | `q.y = 0` | 橙红 (220, 113, 65) |
| **`q3`** | **右下** | **0.005055** | **`q.z = 1`** | **金黄 (227, 181, 71)** |
| `q4` | 左下 | 0.006740 | `q.w = 0` | 蓝紫 (90, 108, 190) |

黄圈处只有 `q3.a` 等于最小方差 `minstd`，因此图 03 标成金黄。沿屋檐看，边界两侧的像素往往选中不同的象限。

**④ 处理并列，再把结果写入 color**
例如四个方差依次为 0.01、0.01、0.03、0.04，前两个都等于最小值 0.01，于是标记 `q = (1, 1, 0, 0)`。标记之和为 2，满足 `dot(q, 1) > 1`。图 03 用灰白色 (240, 240, 240) 标出并列，图 04 按源码取**全部四个象限**的均色再平均，后两个象限也参与混色。

黄圈只有一个象限入选，`fp` 把右下象限的均色 `q3.rgb` 装入 `filtered`，调用 [KuwaharaBlit.hlsl](KuwaharaBlit.hlsl) 中的 `BlendKuwahara(float2 uv, float4 filtered)`。它再读一次中心像素，按 `_Intensity` 混合输入与滤波颜色，并沿用输入的 Alpha。


#### 2.3.2 Generalized · 同一个样本怎样影响八个方向

[KuwaharaRendererFeature.cs](KuwaharaRendererFeature.cs) 的 `KuwaharaPass.Execute` 每迭代一遍就绘制一次 [GeneralizedKuwahara.shader](GeneralizedKuwahara.shader) 的 **Pass 0**
关闭 Half Resolution 时，第一遍从 `camera` 读、向 `color` 写，第二遍从 `color` 读、写回 `camera`
下面关闭 Sparse Sampling 和 Symmetric Weights，跟踪第一遍中屋檐黄圈处的像素 (127, 30)

```hlsl
// Pass 0 的片元入口。Kernel Size = 6，整数右移一位得到半径 3。
float4 fp(Varyings i) : SV_Target {
    int radius = max(1, _KernelSize >> 1);
    float invRadius = rcp(float(radius));
    float2x2 scale = float2x2(invRadius, 0, 0, invRadius);
    // 传入中心 UV、横纵搜索半径，以及把像素偏移换成扇区坐标的矩阵。
    return FilterSectors(i.texcoord, int2(radius, radius), scale);
}

// 两个优化开关关闭时的路径。stats 为每个扇区保存颜色、权重和颜色平方的加权统计量。
float4 FilterSectors(float2 uv, int2 bounds, float2x2 transform) {
    float sine = sin(_ZeroCrossing);
    float eta = (_Zeta + cos(_ZeroCrossing)) / (sine * sine);
    SectorMoments stats = (SectorMoments)0;

    // ① 遍历整个方窗。offset 用来读颜色，p 用来分配方向权重。
    int firstRow = -bounds.y;
    const int strideX = 1;
    for (int y = firstRow; y <= bounds.y; ++y) {
        int firstColumn = -bounds.x;
        for (int x = firstColumn; x <= bounds.x; x += strideX) {
            int2 offset = int2(x, y);
            float2 p = mul(transform, float2(offset));
            AddSample(stats, uv, offset, p, eta);  // ② 将这个样本计入八个扇区
        }
    }

    // ③ 每个扇区各算一次均色和方差，再按权重 h 混色。
    float4 result = 0;
    for (int k = 0; k < 8; ++k) {
        float4 m = stats.color[k];     // rgb 是加权颜色和，w 是样本权重和
        float3 mean = m.rgb / m.w;
        float3 variance = abs(stats.square[k] / m.w - mean * mean);
        float sigma2 = variance.r + variance.g + variance.b;
        float h = 1.0 / (1.0 + pow(abs(_Hardness * 1000.0 * sigma2), 0.5 * _Q));
        result += float4(mean * h, h);
    }
    if (result.w <= 0) return SampleSource(uv);  // 总权重为零时保留输入
    return BlendKuwahara(uv, saturate(result / result.w));  // ④ 按强度写出本遍结果
}
```

![01 输入图像、02 最强扇区的贡献占比、03 Generalized · 第一次、04 Generalized · 第二次|672](PrincipleFigures/KuwaharaSectors.png)

**① 图 01 · 输入图像**
以黄圈为中心，`FilterSectors` 在横纵两个方向都遍历 −3 到 +3，共覆盖 49 个位置。即使在方窗四角，Shader 也会调用 `AddSample`。这里的 `scale` 只把偏移除以半径，取色仍用原来的像素位置。

**② 进入 AddSample，计算一个样本在八个扇区内各占多少权重**
[KuwaharaSectorFilter.hlsl](KuwaharaSectorFilter.hlsl) 中的 `AddSample` 只读一次这个位置的颜色，再用两次 `AxisWeights` 计算八个方向的权重。第一次计算四个正交方向，第二次把坐标旋转 45°，补上四个斜向。

```hlsl
void AddSample(inout SectorMoments stats, float2 uv, int2 offset, float2 p, float eta) {
    float2 delta = offset * _KuwaharaTexelSize.xy;  // 像素偏移换成 UV 偏移
    float3 c = saturate(SampleSource(uv + delta).rgb);
    float4 even = AxisWeights(p, _Zeta, eta);  // 扇区 0、2、4、6
    float2 diagonal = (sqrt(2.0) * 0.5) * float2(p.x - p.y, p.x + p.y);
    float4 odd = AxisWeights(diagonal, _Zeta, eta);  // 扇区 1、3、5、7
    float weights[8] = {even.x, odd.x, even.y, odd.y, even.z, odd.z, even.w, odd.w};
    float sum = even.x + even.y + even.z + even.w + odd.x + odd.y + odd.z + odd.w;
    // 先归一化八个方向的权重，再让远离中心的样本衰减。
    float g = exp(-3.125 * dot(diagonal, diagonal)) / max(sum, 1e-8);
    for (int k = 0; k < 8; ++k) {
        float w = weights[k] * g;
        stats.color[k] += float4(c * w, w);
        stats.square[k] += c * c * w;
    }
}

float4 AxisWeights(float2 p, float zeta, float eta) {
    float2 axis = zeta - eta * p.xy * p.xy;
    float4 w = max(0.0, axis.xyxy + float4(p.y, -p.x, -p.y, p.x));
    return w * w;  // 负值截为零，正值平方后参与分配
}
```

黄圈中心的偏移为零，八个扇区各分到这个样本的 1/8。周围样本分给哪些扇区，由 `p` 和扇区的重叠范围决定。Zero Crossing 控制扇区权重在哪个角度降到零。这里关闭 Use Zeta，`SetParameters()` 给 Generalized 设置 `_Zeta = 4 / 6`，再由 Zero Crossing 和 `_Zeta` 共同算出控制权重曲线的 `eta`。

**③ 图 02 · 最强扇区的贡献占比**
49 个位置统计完后，`FilterSectors` 用各扇区内的 RGB 方差之和 `sigma2` 算出混色权重 `h`。图 02 离线显示 `max(h) / sum(h)`，浅金色表示最强扇区占比高，深色表示多个扇区共同影响输出。这个占比只用于读图，Pass 0 直接输出混合后的颜色。

黄圈处，扇区 0 内的颜色最均匀，最终占比达到 **75.04%**。这个比例衡量整个扇区对输出的影响，中心样本的 1/8 则是它分给单个扇区的权重。

| 扇区编号 | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 对输出的贡献 | **75.04%** | 9.73% | 0.49% | 6.62% | 5.10% | 1.58% | 0.48% | 0.96% |

Hardness 决定权重降到一半时的方差。取 4.8 时，`sigma2` 约为 0.000208 就会得到 `h = 0.5`。增大 Hardness 会降低这个阈值。Sharpness 传给 `_Q`，值越大，阈值两侧的权重差距越明显。

**④ 图 03 · Generalized · 第一次与图 04 · Generalized · 第二次**
[BlendKuwahara](KuwaharaBlit.hlsl) 按 Intensity 混合本遍输入与滤波色，并保留输入的 Alpha。图 03 的强度为 1，写入 `color` 的就是八个扇区加权后的颜色。第二遍以图 03 为输入，重新统计均色和方差。看图 04 屋檐下的招牌，第一遍残留的细字进一步融进底色。

#### 2.3.3 Anisotropic · 先求方向，再决定从哪里取色

[KuwaharaRendererFeature.cs](KuwaharaRendererFeature.cs) 的 `KuwaharaPass.Execute` 先用 [AnisotropicKuwahara.shader](AnisotropicKuwahara.shader) 的 **Pass 0 → 1 → 2** 从未滤波的 `input` 生成方向纹理，再用 **Pass 3** 读方向和颜色。下面跟踪屋檐上 (127, 30) 这个像素，关闭 Half Resolution，取 Kernel Size = 6、Alpha = 0.92。

```csharp
// Execute 中的绘制顺序。这里省略命令缓冲区的申请和提交。
RTHandle input = reduced ?? camera;
if (reduced != null)
    Blitter.BlitCameraTexture(cmd, camera, reduced, 0f, true);  // 半分辨率时先缩小输入

Blitter.BlitCameraTexture(cmd, input, tensor, material, 0);  // 颜色 → 梯度乘积
Blitter.BlitCameraTexture(cmd, tensor, blur, material, 1);   // 横向平滑
Blitter.BlitCameraTexture(cmd, blur, tensor, material, 2);   // 纵向平滑后求方向，复用 tensor
material.SetTexture("_TFM", tensor.rt);                      // 后面每一遍都读这张方向纹理

int filterPass = 3;
RTHandle source = input;
for (int i = 0; i < settings.passes.value; i++) {
    RTHandle destination = source == input ? color : input;
    Blitter.BlitCameraTexture(cmd, source, destination, material, filterPass);
    source = destination;  // 下一遍用新的颜色，方向仍由最初的 input 决定
}
if (source != camera)
    Blitter.BlitCameraTexture(cmd, source, camera, 0f, reduced != null);
```

![从梯度能量到方向纹理，再到第一次各向异性滤波输出|729](PrincipleFigures/KuwaharaDirection.png)

图 01–03 用 `sqrt(Jxx + Jyy)` 显示梯度能量，每张图各按第 98 百分位拉伸亮度。金色越亮，局部变化越强。沿屋檐看亮带往哪里扩展。图 03–05 分别展示 Pass 2 内的平滑结果、方向一致程度和切线，这三项计算在同一次绘制中完成。

**Pass 0 · 图 01 梯度能量**
`fp` 读取 `input` 中心周围的八个像素，用 3 × 3 Sobel 算出横向和纵向的 RGB 变化量。下面用采样位置的偏移简写 `SampleSource` 调用，横纵偏移都以工作纹理的像素为单位。

```hlsl
float4 fp(Varyings i) : SV_Target {
    float2 d = _KuwaharaTexelSize.xy;
    // L、R 分别代表左、右列，U、D 代表 y 偏移为 −1、+1 的两行。
    // 例如左上角 LU = SampleSource(i.texcoord + float2(-d.x, -d.y)).rgb。
    float3 Sx = (LU + 2 * L + LD - RU - 2 * R - RD) / 4.0;
    float3 Sy = (LU + 2 * U + RU - LD - 2 * D - RD) / 4.0;
    return float4(dot(Sx, Sx), dot(Sy, Sy), dot(Sx, Sy), 1.0);
}
```

`tensor.rgb` 依次保存结构张量的三个分量 `Jxx、Jyy、Jxy`。前两项记录横纵变化有多强，交叉项 `Jxy` 保留两者的相对符号。两条倾斜方向相反的屋檐可以同样亮，后续求方向还要用到这个带符号的交叉项。

**Pass 1 · 图 02 横向平滑后的能量**
从 `tensor` 沿 X 轴读取 11 个位置，用 `gaussian(float sigma, float pos)` 按距离分配权重。这里的标准差固定为 2 个工作像素，平滑半径固定为 5。图 02 中的亮线横向铺开，写入 `blur` 的三个张量分量都经过了平滑。

```hlsl
float4 fp(Varyings i) : SV_Target {
    int kernelRadius = 5;
    float4 col = 0;
    float kernelSum = 0;
    for (int x = -kernelRadius; x <= kernelRadius; ++x) {
        float4 c = SampleSource(i.texcoord + float2(x, 0) * _KuwaharaTexelSize.xy);
        float gauss = gaussian(2.0, x);  // sigma 为 2，pos 为横向像素偏移
        col += c * gauss;
        kernelSum += gauss;
    }
    return col / kernelSum;
}
```

**Pass 2 · 图 03 双向平滑后的能量**
从 `blur` 沿 Y 轴再取 11 个位置，得到平滑后的张量 `g`。屋檐附近的短线和孤立亮点已经连成较宽的亮带。`fp` 直接用 `g` 求方向，复用 `tensor` 存放结果。

```hlsl
float4 fp(Varyings i) : SV_Target {
    int kernelRadius = 5;
    float4 col = 0;
    float kernelSum = 0;
    for (int y = -kernelRadius; y <= kernelRadius; ++y) {
        float4 c = SampleSource(i.texcoord + float2(0, y) * _KuwaharaTexelSize.xy);
        float gauss = gaussian(2.0, y);
        col += c * gauss;
        kernelSum += gauss;
    }
    float3 g = col.rgb / kernelSum;  // 图 03 用 g.x 和 g.y 显示能量
    float delta = length(float2(g.y - g.x, 2.0 * g.z));
    float lambda1 = 0.5 * (g.y + g.x + delta);
    float lambda2 = 0.5 * (g.y + g.x - delta);
    float2 v = float2(lambda1 - g.x, -g.z);
    float2 t = length(v) > 0.0 ? normalize(v) : float2(0, 1);  // 退化时用竖直切线
    float phi = -atan2(t.y, t.x);  // 把采样偏移转到切线坐标系，单位为弧度
    float A = (lambda1 + lambda2 > 0.0) ? (lambda1 - lambda2) / (lambda1 + lambda2) : 0.0;
    return float4(t, phi, A);  // RG 存切线，B 存旋转角，Alpha 通道存各向异性
}
```

**图 04 · 各向异性 A**
`lambda1` 和 `lambda2` 是张量的两个特征值，分别表示变化最强和最弱方向的能量。两者差得越多，图 04 越亮，采样椭圆越扁。两者相等或总能量为零时，`A = 0`，窗口恢复为圆形。

**图 05 · 切线方向与强度**
离线图每隔 6 个像素画一条金色短线，朝向取自 `t`，长度随 `A` 增大。看屋檐下沿靠近招牌中央的位置，短线接近水平。这里的 `A ≈ 0.934`。下一遍直接读取 `_TFM` 的 B 和 Alpha 通道，得到旋转角和拉伸程度。

**Pass 3 · 图 06 Anisotropic · 第一次**
第一遍从 `camera` 读取颜色，从 `_TFM` 读取方向，向 `color` 写入结果。这个 Pass 定义了 `KUWAHARA_ELLIPSE`，让 [FilterSectors](KuwaharaSectorFilter.hlsl) 在取色前先剔除椭圆外的样本。

```hlsl
float4 fp(Varyings i) : SV_Target {
    float alpha = _Alpha;  // Volume 的 Alpha 控制拉伸程度
    float4 t = tex2Dlod(_TFM, float4(i.texcoord, 0, 0));  // t.z 是角度，t.w 是各向异性 A
    int kernelRadius = max(1, _KernelSize >> 1);
    float a = kernelRadius * clamp((alpha + t.w) / alpha, 0.1, 2.0);  // 沿切线的半轴
    float b = kernelRadius * clamp(alpha / (alpha + t.w), 0.1, 2.0);  // 垂直切线的半轴

    float cos_phi = cos(t.z);
    float sin_phi = sin(t.z);
    float2x2 R = {cos_phi, -sin_phi, sin_phi, cos_phi};
    float2x2 S = {0.5 / a, 0, 0, 0.5 / b};
    float2x2 SR = mul(S, R);  // 先旋转像素偏移，再把椭圆映射到半径 0.5 的圆

    // 旋转后椭圆的横纵搜索半径，截去不足一个像素的部分。
    int max_x = int(sqrt(a * a * cos_phi * cos_phi + b * b * sin_phi * sin_phi));
    int max_y = int(sqrt(a * a * sin_phi * sin_phi + b * b * cos_phi * cos_phi));
    return FilterSectors(i.texcoord, int2(max_x, max_y), SR);
}

// FilterSectors(float2 uv, int2 bounds, float2x2 transform) 内层循环节选
int2 offset = int2(x, y);
float2 p = mul(transform, float2(offset));
if (dot(p, p) > 0.25) continue;  // 在椭圆外，跳过这次取色
AddSample(stats, uv, offset, p, eta);
```

黄圈处的基础半径为 3，Alpha 为 0.92。沿屋檐的半轴 `a` 达到上限 **6.00 像素**，垂直屋檐的半轴 `b` 约为 **1.49 像素**。这两个数描述连续椭圆的边界，实际取色只用落在椭圆内或边界上的整数格点。

`AddSample` 用原始偏移 `offset` 读取屋檐颜色，用变换后的 `p` 分配八个扇区的权重。这样，沿屋檐相距较远的瓦片仍能参与统计，跨过屋檐的墙面样本更容易被剔除。图 06 中，屋顶两侧的笔触顺着斜坡延伸，门框附近则接近竖直。

关闭 Use Zeta 时，Anisotropic 采用 `_Zeta = 2 / 6`，比相同核大小下 Generalized 的 `4 / 6` 小一半。减小 Alpha 会让椭圆进一步拉长，长半轴最多为基础半径的两倍。

每遍结束时，`BlendKuwahara` 按 Intensity 混合本遍源颜色与八个扇区的加权均色。再迭代一遍时，只有 Pass 3 重绘，颜色来自上一遍，椭圆仍沿用第一遍之前求出的方向。

#### 2.3.4 两个优化开关怎样配合

两个开关作用于 Generalized 和 Anisotropic 共用的 [KuwaharaSectorFilter.hlsl](KuwaharaSectorFilter.hlsl)。Classic 使用独立的象限采样，Anisotropic 的方向预计算也单独执行。

在 **Global Volume → Custom → Kuwahara Filter** 勾选左侧覆盖框，用右侧开关逐项对比。新建组件时两项都关，场景 Profile 中两项都开。

- **Sparse Sampling（交错采样）**
  只保留相对中心偏移 `x + y` 为偶数的格点。相邻行错开一格，中心始终保留。椭圆还会裁掉边界外的点。样本减少会改变颜色统计，移动镜头时重点看细线和重复纹理。

- **Symmetric Weights（对称权重复用）**
  中心两侧的样本各读一次颜色，共用一组几何权重。正侧的扇区 k 对应反侧的 `(k + 4) mod 8`。椭圆坐标变换后两点仍然相对，因此同样可以复用。两侧颜色分别参与统计，浮点累加顺序可能引入微小差异。

| Generalized，半径 3，每遍每像素 | 邻域取色位置 | 需要计算的非中心方向权重组 | 中心 |
| --- | ---: | ---: | --- |
| 两项关闭 | 49 | 48 | 走通用权重计算 |
| 仅对称 | 49 | 24 | 直接取每扇区 1/8 |
| 仅交错 | 25 | 24 | 走通用权重计算 |
| 两项开启 | 25 | 12 | 直接取每扇区 1/8 |

**两个开关一起打开时**
7 × 7 窗口保留 12 对样本和中心点。两遍共读 50 次邻域颜色，每遍混合强度时另读一次源颜色。表中按 Shader 逻辑计数。对称复用参考 [Blender 的对称扇区处理](https://github.com/blender/blender/blob/main/source/blender/compositor/shaders/compositor_kuwahara_anisotropic.glsl#L122-L217)，颜色方差和混合规则沿用本项目实现。

### 2.3 关键细节与容易误判的现象

| 现象 | 实现原因 | 如何验证或调整 |
| --- | --- | --- |
| 把 Generalized 的 Kernel Size 从 6 改成 7，结果稍有变化 | 整数半径仍为 3，自动 Zeta 却会随核大小改变。Classic 直接按半径采样；另外两种模式最小核大小按 2 处理，再右移一位得到半径 | 打开 Use Zeta，固定相同 Zeta，比对 6 和 7。再改到 8，观察窗口扩大 |
| A 接近 0 时，两种八扇区模式看起来仍有差异 | Generalized 用正方形和偏移除以半径；Anisotropic 用椭圆裁切和半轴缩放。自动 Zeta 分别为 4 / 有效核大小和 2 / 有效核大小 | 把半径和 Zeta 都固定，比较方形四角是否参与采样 |
| 把方向中间图改成普通无符号颜色格式后，部分斜边方向异常 | 张量交叉项和角度都可能小于零。`_KuwaharaTensor` 与 `_KuwaharaBlur` 在此用 RGBA16F | 检查正负斜率两侧的交叉项。显示时可把带符号值映射到可见色域，计算时保留原值 |
| 增加迭代后方向稳定，细字却越来越少 | Pass 0–2 每次执行只算一次。Pass 3 沿用原方向场，在新颜色上重新统计扇区 | 先看第一遍，再看第二遍。想保留招牌细节可先降低 Passes 或 Intensity |
| 强度拉满后 HDR 高亮变暗 | Classic 累计均色、另两种模式累计颜色统计时都用 `saturate` 将样本限制在 [0,1]。该步骤发生在内置后处理前 | 用大于 1 的亮块比较滤镜前后线性值。降低强度可让一部分原高亮参与混合，完整保留 HDR 需要另行调整颜色统计 |
| 同样的设置在更高分辨率下笔触变细 | 采样步长由滤镜工作纹理宽高决定。半径 3 在 192 像素宽时占画宽 1.56%，在 1920 像素宽时只占 0.16% | 对比时固定实际渲染分辨率与 Render Scale。放大静态演示图不会放大运行中的滤波核 |

### 2.5 GPU 实测、资源开销与取舍

**原版 Generalized 在 1080p 下的耗时**
滤波两遍约占 60 FPS 单帧预算的四分之一。只滤波一遍，耗时约减半，还能多保留一些招牌笔画。画面差异见第 2.3.2 节。

下表记录优化前的完整采样结果。评估两个开关的收益请用同版 Shader 的 [开关复测](#sampling-results)。

#### 测试条件与计时范围

- **测试环境**
  Windows，GeForce RTX 3060 Ti，Direct3D 11，Unity 2022.3.62f3 批处理编辑器，URP 14.0.12，Linear。将场景、相机、背景、Profile 和嵌入包复制到独立工程。Deferred 配置副本只启用 Kuwahara，隔离 HBAO 等其他 Feature 的开销。

- **渲染输入**
  固定 Main Camera，手动渲染到 960 × 540 和 1920 × 1080 的 RGBA16F 目标。Render Scale = 1，单采样。按第 2.3 节的参数对齐基础半径，实际样本数随模式变化。

- **采集方法**
  每帧调用一次 `Camera.Render()`，读回一个像素同步。GPU 只计 `Kuwahara Filter` 事件。切换模式后预热 60 帧，避开延迟读数。每组收集 180 帧，每帧只接受单个有效 GPU 样本块的正值。中位数取中间两项的平均，P95 取升序第 171 项。[Unity Recorder 计时说明](https://docs.unity3d.com/kr/2022.3/ScriptReference/Profiling.Recorder-gpuElapsedNanoseconds.html)

- **关闭效果的基线**
  首次关闭时没有滤镜事件，末次关闭时计时器仍保留上一组读数。表中用“—”标记缺失事件。两次关闭时，同一分辨率的 RGBA8 输出逐像素一致。计时范围限于滤镜 GPU 命令。

| 模式 | 迭代 | 全屏绘制 | 960 × 540 GPU 中位 / P95（ms） | 1920 × 1080 GPU 中位 / P95（ms） |
| --- | ---: | ---: | ---: | ---: |
| 关闭 | — | 0 | — | — |
| Classic | 1 | 2 | 0.151 / 0.151 | 0.571 / 0.578 |
| Generalized | 1 | 2 | 0.626 / 0.627 | 2.117 / 2.358 |
| Anisotropic | 1 | 5 | 0.938 / 0.955 | 2.203 / 2.619 |
| Classic | 2 | 2 | 0.435 / 0.650 | 0.928 / 1.282 |
| Generalized | 2 | 2 | 1.111 / 1.718 | 4.194 / 4.702 |
| Anisotropic | 2 | 5 | 1.053 / 1.483 | 4.110 / 4.706 |

**复测中哪些差异值得关注？**
Classic 在两个分辨率下都更快。两种八扇区算法的快慢顺序会随测试轮次变化。同一模式、同一分辨率下，两轮的 RGBA8 输出逐像素一致。

| 两遍滤波复测中位数 | Classic | Generalized | Anisotropic |
| --- | ---: | ---: | ---: |
| 1080p | 0.928 ms | 4.149 ms | 4.066 ms |
| 540p | 0.238 ms | 1.054 ms | 1.104 ms |

**为什么一次和两次迭代的绘制数相同？**
全分辨率下，一次迭代要把临时颜色复制回相机。两次迭代用第二遍滤波替代这次复制，所以绘制数相同，采样成本却增加了。Anisotropic 还要固定执行三次方向预计算。

**下表按全分辨率统计**
开启 Half Resolution 后，首尾各做一次缩放。Classic 和 Generalized 共绘制 Passes + 2 次，Anisotropic 共绘制 Passes + 5 次。

| Volume Passes | Classic / Generalized | Anisotropic | 最后需要复制吗 |
| ---: | ---: | ---: | --- |
| 1 | 2 | 5 | 需要 |
| 2 | 2 | 5 | 无需复制 |
| 3 | 4 | 7 | 需要 |
| 4 | 4 | 7 | 无需复制 |

<a id="sampling-results"></a>

#### 交错采样与对称复用的 GPU 复测

沿用 1080p 隔离工程和计时方法。Kernel Size = 6，Passes = 2，每组预热 60 帧、采集 180 个有效样本。新版 Shader 固定八扇区并展开累加循环，以首行两项都关为基准。表内为 **中位数 / P95**，单位 ms。

| 设置 | Generalized | Anisotropic（包含方向场） |
| --- | ---: | ---: |
| 两项关闭 | 3.388 / 4.211 | 3.457 / 4.165 |
| 仅 Symmetric Weights | 2.760 / 3.554 | 2.526 / 3.148 |
| 仅 Sparse Sampling | 1.875 / 2.499 | 2.135 / 2.748 |
| 两项开启 | **1.470 / 2.074** | **1.468 / 1.994** |

| 两项开启相对同版完整采样 | Generalized | Anisotropic |
| --- | ---: | ---: |
| GPU 中位数降幅 | 57% | 58% |
| 任一 RGB 通道相差超过 8 个码值的像素占比 | 1.12% | 1.10% |

**两项优化一起开启能省多少时间？**
两种模式的耗时都下降了近六成。Generalized 换到第二台同机位相机复测仍为 1.470 ms。Anisotropic 的采样范围随轮廓变化，换场景后要重新计时。

**细线出现颗粒时先关交错采样**
与两项都关的同机位 RGBA8 输出比较，单开对称复用时，各 RGB 通道最大只差 1 个码值。两项都开时，约 1.1% 的像素至少有一个通道相差超过 8 个码值。移动画面还需沿同一路线复测。

#### Half Resolution 开关实测

沿用本节独立 Deferred 工程、设备和静态相机，输出固定为 1920 × 1080、RGBA16F。强度为 1，Classic 核大小为 3。两种八扇区模式核大小为 6，两个采样优化都开。

每组预热 60 帧，采集 180 个有效 GPU 样本，计时包含缩小和放大。表内为 **中位数 / P95**，单位 ms。

| 模式 | Passes | 关闭 · 1920 × 1080 滤波 | 开启 · 960 × 540 滤波 | 中位数降幅 |
| --- | ---: | ---: | ---: | ---: |
| Classic | 1 | 0.497 / 0.887 | 0.256 / 0.272 | 48% |
| Generalized | 1 | 0.770 / 1.268 | 0.270 / 0.637 | 65% |
| Generalized | 2 | 1.474 / 2.160 | 0.427 / 0.676 | 71% |
| Anisotropic | 2 | 1.355 / 2.050 | 0.406 / 0.659 | 70% |

**为什么 Classic 节省得少？**
内部像素降到四分之一，最后仍要全屏放大。Classic 的滤波循环较轻，缩放在总耗时中占比更大。

**反复切换能否恢复全分辨率的滤波结果？**
Generalized 两遍再次开启半分辨率时中位数为 0.584 ms，切回全分辨率为 1.476 ms。切换前后的全分辨率 RGBA8 输出逐像素一致。另测 853 × 481 时内部为 427 × 241，1 × 1 目标也能完成绘制。

#### 临时显存与带宽估算

颜色临时纹理沿用相机颜色格式，关闭深度，MSAA 设为 1。下表按全分辨率、单层 RGBA16F、每像素 8 字节、无额外 mip 估算。统计范围限于 Feature 持有的纹理。相机颜色、深度、URP 额外复制、内存对齐和驱动占用另计。

| 当前需要的纹理 | 960 × 540 | 1920 × 1080 |
| --- | ---: | ---: |
| Classic / Generalized 只需 color | 3.96 MiB | 15.82 MiB |
| Anisotropic 使用 color、tensor、blur | 11.87 MiB | 47.46 MiB |

**开启 Half Resolution 后要分配哪些纹理？**
两张半尺寸颜色图分别用于缩小输入和交替写入。Anisotropic 另需两张半尺寸方向中间图。下次执行全分辨率滤镜时，会释放额外的 `_KuwaharaReduced` 句柄。

| 1080p 相机 | 半分辨率临时纹理估算 |
| --- | ---: |
| Classic / Generalized | 7.91 MiB |
| Anisotropic | 15.82 MiB |

**切换模式后为什么显存占用没有立即下降？**
`ReAllocateIfNeeded` 会复用兼容的句柄。从 Anisotropic 切回 Generalized 后，Feature 会继续持有两张方向中间图，直到释放或重建。Intensity 归零会停止绘制，已分配的纹理可能仍驻留。

**估算每帧逻辑读写量**
以 1080p 全分辨率、半径 3 的 Generalized 为例。每遍除邻域采样外，还要读一次源颜色、写一次结果。按两遍、每次访问 8 字节、十进制 GB 估算。

| 采样方式 | 每遍邻域读取数 | 每帧逻辑读写量 | 60 FPS 逻辑吞吐量 |
| --- | ---: | ---: | ---: |
| 完整采样 | 49 | 1.69 GB | 101.5 GB/s |
| 交错采样 | 25 | 0.90 GB | 53.75 GB/s |

**外部显存读写带宽仍待测**
表中每次采样按一个像素计。双线性过滤、缓存复用、压缩、编译器优化与片上数据都会影响实际流量。用目标 GPU 的性能工具在同一滤镜事件内采集外部读写字节数，除以该事件耗时并记录计数器名称。

#### 在自己的项目中复测

1. **固定输入并记录基线**
   固定相机、分辨率、渲染比例、颜色格式、MSAA 和画质档。先用强度 0 测整帧基线，再切到 1。比较模式时记录半径和核大小。

2. **核对绘制顺序**
   在 **Window → Analysis → Frame Debugger** 中找到 `Kuwahara Filter`，按上表核对绘制次数和读写目标。结束逐事件调试后再计时。[Unity 2022.3 Frame Debugger](https://docs.unity3d.com/2022.3/Documentation/Manual/FrameDebugger.html)

3. **采集 GPU 时间**
   用 GPU Profiler 或平台计时工具记录滤镜事件。预热后采集等长的帧序列，保存设备、API、运行方式和输出图。评估实际帧率时，另测开关效果的整帧差值。


## 三、项目文件管理与使用

### 3.1 最小接入与验收

**先确认相机实际使用的管线**
全局管线、Default 和 Forward 画质档都指向 Forward，项目保存的当前画质档为延迟渲染档。测试相机的 Renderer 索引是 -1，跟随生效管线的默认 Renderer。运行时切换过画质时，以生效档位为准。[GraphicsSettings.asset](../../../../ProjectSettings/GraphicsSettings.asset) · [QualitySettings.asset](../../../../ProjectSettings/QualitySettings.asset)

**直接看测试场景**

1. **找到场景参数**
   打开 [KuwaharaFilter.unity](KuwaharaFilter.unity)，进入 Game 视图。选中 **Global Volume**，展开 Profile 里的 **Kuwahara Filter**。Volume 位于 Default 层，权重为 1。Main Camera 的 Volume Mask 包含该层，Post Processing 已开启。

2. **确认效果生效**
   复制 Profile 并把副本赋给测试 Volume。勾选 Intensity 的覆盖框，在 0 和 1 之间切换，观察屋檐、花叶和招牌。取消覆盖勾选会让其他 Volume 或默认值接管。

3. **复现开头的三种模式对照**
   使用 960 × 540、Render Scale = 1、Intensity = 1、Passes = 2。关闭 Half Resolution、Sparse Sampling 和 Symmetric Weights。核大小和各模式的形状参数按第 2.3 节离线演示表设置。场景中的其他 Renderer Feature 也会影响最终画面。

4. **恢复场景设置**
   将 Global Volume 切回原来的 Profile。

**接入另一个 URP 14 项目**

1. **迁移运行时文件**
   复制第 3.2 节列出的脚本、三个 Shader、两个共用 HLSL 和对应的 `.meta`。复用参数时带上 Profile，复现演示时再带上场景、材质和背景图，保留资源 GUID。

2. **定位相机使用的 Renderer Data**
   先看目标画质档的 **Render Pipeline Asset**，再看相机的 **Renderer**。若选 Default，按管线资产的默认 Renderer 索引查找。本项目的 [Forward Renderer](../../../Settings/Forward/Universal%20Render%20Pipeline%20Asset_Forward.asset) 和 [Deferred Renderer](../../../Settings/Defferred/Universal%20Render%20Pipeline%20Asset_Defferred.asset) 都已挂载滤镜。

3. **挂载 Renderer Feature**
   在缺少滤镜的 Renderer Data 上选择 **Add Renderer Feature → Kuwahara Renderer Feature**。启用后，将三份 Shader 分别拖入 Classic Shader、Generalized Shader 和 Anisotropic Shader 槽位。

4. **关联相机与 Volume**
   给最终输出相机开启 **Post Processing**。创建 Global Volume，所在层要包含在相机的 Volume Mask 中，Weight 设为 1。指定已有 Profile，或新建 Profile 后选择 **Add Override → Custom → Kuwahara Filter**。

5. **逐个模式验收**
   勾选 Intensity、Mode、Kernel Size 和 Passes 的覆盖框。先用强度 1、Classic、核大小 3、迭代 1 次验证，再切换另外两种模式。确认三种模式都能改变画面，强度归零后恢复原画，Console 中没有相关 Shader 或引用错误。

### 3.2 目录、入口与依赖

根目录为 `Assets/Scenes/RendererFeature/KuwaharaFilter/`。下表按调用关系组织，同名 `.meta` 保存 Unity 资源标识。迁移时连同资源一起复制。

| 文件 | 职责与依赖 |
| --- | --- |
| [KuwaharaFilter.unity](KuwaharaFilter.unity) · [Back.mat](Back.mat) | 主相机、平面、光源和全局 Volume。背景贴图在本目录之外，见第 2.3 节的输入链接 |
| [KuwaharaProfile.asset](KuwaharaProfile.asset) · [KuwaharaVolume.cs](KuwaharaVolume.cs) | 前者保存场景覆盖，后者定义菜单、模式枚举、范围和激活条件 |
| [KuwaharaRendererFeature.cs](KuwaharaRendererFeature.cs) | Renderer Data 引用此脚本。嵌套的 `KuwaharaPass` 分配资源、绑定参数、执行绘制 |
| [KuwaharaSectorFilter.hlsl](KuwaharaSectorFilter.hlsl) | 两个八扇区模式的共享采样、权重、统计与输出。迁移时和两个 Shader 一起复制 |
| [KuwaharaBlit.hlsl](KuwaharaBlit.hlsl) | 三个 Shader 的共享全屏顶点入口、纹理读取和强度混合。URP 材质启用 `KUWAHARA_URP`，从 `_BlitTexture` 取色 |
| [Kuwahara.shader](Kuwahara.shader) · [GeneralizedKuwahara.shader](GeneralizedKuwahara.shader) · [AnisotropicKuwahara.shader](AnisotropicKuwahara.shader) | 三个运行时 Shader，分别处理象限、八扇区和方向场。第三个还从 `_TFM` 获取方向 |
| [Kuwahara.cs](Kuwahara.cs) · [GeneralizedKuwahara.cs](GeneralizedKuwahara.cs) · [AnisotropicKuwahara.cs](AnisotropicKuwahara.cs) | 下载代码中的相机组件，保留供对照。URP 测试场景使用上面的 Feature，迁移 URP 路径时可省略这三个组件 |
| [KuwaharaHalfComparison.png](KuwaharaHalfComparison.png) | 同一相机全分辨率与半分辨率的局部对照，见第 2.2 节 |
| `KuwaharaUnityComparison.png`、`KuwaharaDetail.png`、`KuwaharaQuadrants.png`、`KuwaharaClassicSteps.png`、`KuwaharaSectors.png`、`KuwaharaDirection.png` | 依次为相机渲染对照、离线局部、四象限示意、选择图、扇区贡献、方向场。Markdown 通过相对路径引用 |

### 3.3 关键接口和调参次序

**先确认相机读到的参数**
新建组件的强度为 0，场景 Profile 将它覆盖为 1。Feature 读取当前相机混合后的 Volume Stack。多个 Volume 重叠时，检查相机位置、层、权重、优先级和各参数的覆盖框。

| 入口 | 谁调用、何时使用 | 输入、输出和资源归属 |
| --- | --- | --- |
| `KuwaharaVolume.IsActive()` | Feature 决定是否入队时 | 组件有效且强度大于 0 时通过。相机与材质检查在 Feature 中完成 |
| `Create / Dispose` | URP 创建、重建或释放 Feature 时 | 创建并销毁三份运行时材质。相机颜色归渲染器所有，Pass 只释放自己申请的 RTHandle，半分辨率时会多用一张临时颜色图 |
| `AddRenderPasses / Setup` | URP 逐相机调用 | 从 Stack 取设置、选材质、声明颜色输入并入队。切换 Mode 时检查对应材质 |
| `OnCameraSetup / SetParameters` | 每次绘制前 | 按目标描述符分配颜色和可选方向纹理，传入像素步长及模式参数 |
| `Execute / BlendKuwahara` | 录制全屏命令和最终颜色输出时 | 读取各遍颜色，执行第 2.2 节调度；在每遍颜色滤波中保留源 Alpha |

**按调试顺序查参数**
初始值来自组件声明，场景值来自第 3.1 节的 Global Volume。复现过程图时使用第 2.3 节的离线参数。

| Inspector 字段 | 范围与初始值 | 场景值 | 用途及观察方法 |
| --- | --- | --- | --- |
| Mode | Classic / Generalized / Anisotropic，初始 Classic | Anisotropic | 选择算法。先固定其他参数，观察同一处屋檐 |
| Intensity | 0–1，初始 0 | 1 | 每遍的滤波混合比例。大于 0 时每遍仍需完整计算，降到 0 才跳过 |
| Kernel Size | 1–20，初始 4 | 5 | Classic 为像素半径，另两种取一半向下取整且至少为 1。优先用它控制单次笔触尺度 |
| Half Resolution | 开关，初始关 | 开 | 三种模式共用。仅滤镜内部宽高减半，和另两个采样开关独立。先固定核大小对照，再按第 2.2 节缩小笔触 |
| Passes | 1–4，初始 1 | 2 | 控制迭代。笔触大小合适但纹理仍碎时再增加，注意第 2.5 节耗时 |
| Sparse Sampling | 开关，初始关 | 开 | Generalized 和 Anisotropic 交错取样。小核下样本较少，细节可能跳变 |
| Symmetric Weights | 开关，初始关 | 开 | 两种八扇区模式对向复用几何权重，可独立于交错采样开启 |
| Hardness / Sharpness | 1–100、1–18，初始 8、8 | 90.4、18 | 八扇区模式的方差阈值与过渡陡度，见第 2.3.2 节 |
| Zero Crossing | 0.01–2 弧度，初始 0.58 | 2 | 改变扇区边界。靠近零时正弦很小，方向权重容易集中，建议小步调整 |
| Use Zeta / Zeta | 关、0.01–3，初始 1 | 关、1.33 | 开启后手工指定。关闭时按有效核大小自动计算，Generalized 取 4 除以核大小，Anisotropic 取 2 除以核大小 |
| Alpha | 0.01–2，初始 1 | 2 | 仅 Anisotropic 有效。固定同一条边，减小它可加强沿边拉伸。它与输出透明度无关 |

**运行时切换示例**
把方法放进持有 Volume 引用的脚本，传入场景的 Global Volume。`volume.profile` 按需创建该 Volume 的实例副本。示例覆盖四个设置，其余参数沿用已有 Profile。

```csharp
using UnityEngine.Rendering;

public static class KuwaharaExample
{
    public static void SetBrush(Volume volume, bool enabled)
    {
        if (!volume.profile.TryGet<KuwaharaVolume>(out var filter))
            return;

        filter.active = true;
        filter.mode.Override(KuwaharaMode.Anisotropic);
        filter.kernelSize.Override(6);
        filter.passes.Override(1);
        filter.intensity.Override(enabled ? 1f : 0f);
    }
}
```

### 3.4 按症状排查和扩展

| 现象 | 先查哪里 | 处理与复验 |
| --- | --- | --- |
| 效果完全没出现 | Game 视图、相机 Post Processing、当前 Renderer Data、Volume 层和 Intensity 覆盖 | 选用当前画质档实际引用的 Renderer，设强度 1，用 Frame Debugger 查 `Kuwahara Filter` |
| 移动时细线闪烁或花叶出现颗粒 | Sparse Sampling、核大小、相机移动速度 | 保留 Symmetric Weights，关闭 Sparse Sampling，按相同路线再观察细线 |
| 只有一种模式失效 | 对应 Shader 引用、Console 的编译错误 | 补齐该槽位，检查 [KuwaharaBlit.hlsl](KuwaharaBlit.hlsl) 是否一起迁移。切换三个模式各看一遍 |
| 相机堆叠后没效果 | 哪台相机最终输出，哪台相机开启后处理 | 确认同一台相机满足两个条件，并能从其 Volume Mask 读到 Profile |
| Scene 视图与 Game 结果不同 | Scene 视图的后处理开关和实际渲染尺寸 | 打开 Scene 后处理，在固定尺寸的 Game 视图做最终对比 |
| 笔触有方向但招牌糊掉 | 图 05 的切线、Passes、Kernel Size | 先把 Passes 降到 1，再缩小核。若目标包含清晰 UI，检查 UI 是在滤镜前还是滤镜后绘制 |
| 添加第四种模式 | `KuwaharaMode` 枚举、材质创建与释放、参数绑定、Pass 选择和两套 Renderer 引用 | 在枚举末尾追加值，避免旧 Profile 的数字映射改变。先用强度 0 和 1 验证，再测奇偶迭代、切换模式与资源释放 |


