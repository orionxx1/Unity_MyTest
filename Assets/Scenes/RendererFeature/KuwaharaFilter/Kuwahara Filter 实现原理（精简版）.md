# Kuwahara Filter 实现原理

怎样把花叶合成大块颜色，同时保住屋檐的细斜线
Kuwahara 比较像素周围的区域，让颜色更均匀的区域对结果有更大影响
三种模式的区别是分区形状和混色方式

![同一机位左上关闭、右上 Classic、左下 Generalized、右下 Anisotropic](PrincipleFigures/KuwaharaUnityComparison.png)

## 一、效果原理与方案比较

普通均值会混合屋瓦与白云，使屋檐变宽
Kuwahara 优先使用颜色变化小的区域，减少跨边界混色，但小字和纹理也可能被当作噪声抹掉

### 1.1 Classic：选一个最平坦的象限

![半径为 1 时四个重叠窗口的亮度统计](PrincipleFigures/KuwaharaQuadrants.png)

四个方窗都包含中心，分别计算均色和亮度方差，再选方差最小的均色
图中左上方差最小，中心灰度仍为 0.2
方窗容易产生块感
方差接近时选区可能突然换边，斜线出现台阶，运动时可能闪烁

### 1.2 Generalized：混合八个方向

八个重叠扇区分别统计均色和方差，颜色越均匀，对输出的贡献越大
这样可以缓和选区跳变，但固定窗口仍可能跨过斜边，八组统计也更昂贵

![论文图 3：行依次为四象限、固定方向和随结构变形的窗口；列依次为平坦区域、直角和斜边](PrincipleFigures/KuwaharaWindows2009.png)

图源：Kyprianidis、Kang、Döllner（2009），[Image and Video Abstraction by Anisotropic Kuwahara Filtering，图 3](https://www.kyprianidis.com/p/pg2009/jkyprian-pg2009.pdf#page=3)
论文以圆盘说明方向分区，本项目 Generalized 使用正方形窗口

![八张对齐的 7×7 权重图，黄点为中心 C，红框为样本 P](PrincipleFigures/SectorMap.png)

中心 C 对八个方向各贡献 12.5%
P 对右下扇区贡献最大
按图中向右为 +x、向下为 +y，项目下标从下方转向右下依次为 0、1、6、7、4、5、2、3

**先看一个样本的位置**
图中八张图使用同一组格点和同一个 C
比较红框 P 的深浅，颜色越深表示它在该方向的几何权重越大
一个样本可以同时属于多个扇区

![左为明暗边界与 P，中为 P 分配给各扇区的比例，右为各扇区对 C 的最终贡献](PrincipleFigures/TwoVotes.png)

青色条表示单个样本的方向分配，橙色条表示整个扇区对输出的贡献，各自合计 100%
右下扇区虽获得较多 P 的权重，却跨越边界、方差较大
均匀的左侧扇区最终贡献更大，C 的灰度由 0.2 变为 0.222
图用第 2.2 节离线参数、半径 3、完整采样一遍、强度 1

**再看整个扇区是否均匀**
左图 C 位于暗区最后一列，P 在右下方的亮区
中图只回答 P 的颜色如何分配
右图比较八组样本各自的颜色变化，两次分配的对象不同，不能直接比较两种颜色条的长度

### 1.3 Anisotropic：沿轮廓拉伸窗口

沿屋檐取样比横穿屋檐更可能留在同一块瓦面
结构张量汇总邻域的颜色变化，求出沿轮廓的切线及方向一致程度 A
A 越大，椭圆越长
平坦区域或交叉纹理没有主导方向时 A 接近 0，窗口接近圆形
代价是先计算方向场
拐角误判可能使笔触越界

![平面、竖边、斜边和交叉纹理：橙色梯度横穿边缘，青色切线沿边缘，金色椭圆表示窗口](PrincipleFigures/EdgeDirection.png)

![固定半径 3 时方窗、圆窗和斜椭圆的格点覆盖](PrincipleFigures/Footprints.png)

图中关闭交错采样，圆窗 A=0、椭圆 A=0.934
跨到亮侧的 B 在椭圆外，沿屋檐的 E 被纳入
三种窗口分别覆盖 49、29、31 个格点

**观察 B 与 E 的变化**
B 从圆窗进入椭圆短轴外，避免了亮侧对暗瓦的干扰
E 位于椭圆长轴上，让较远处同向的瓦片参与统计
A 为 0 时，圆窗仍排除方窗的四角

![论文图 3：屏幕椭圆映射到参考圆盘](PrincipleFigures/KuwaharaMap2010.png)

**图中半径为 1，项目中为什么是 0.5**
把采样点相对中心的偏移转到椭圆的长短轴上，记作 `(x, y)`，两条半轴的长度分别为 `a` 和 `b`
论文图中的圆盘坐标为 `(x / a, y / b)`，项目再把两个分量各乘 0.5，得到 `p = (0.5 * x / a, 0.5 * y / b)`
长轴端点在图中是 `(1, 0)`，在项目中是 `(0.5, 0)`
因此 Shader 用 `dot(p, p) <= 0.25` 保留椭圆内和边界上的样本，再用 `p` 计算方向权重

图源：Kyprianidis、Semmo、Kang、Döllner（2010），[Anisotropic Kuwahara Filtering with Polynomial Weighting Functions，图 3](https://www.kyprianidis.com/p/tpcg2010/jkyprian-tpcg2010.pdf#page=2)

![项目扇区从局部圆盘转到斜屋檐：2、6 沿切线，0、4 沿法线](PrincipleFigures/LocalAxes.png)

![论文图 5：上排八个权重曲面，下排相应椭圆热图](PrincipleFigures/KuwaharaWeights2010.png)

同列曲面峰值对应下方红黄色区域，表示样本的几何权重
最终混色还取决于扇区内部方差
论文顺序与项目下标不同，以前一张编号图为准
[图源：Kyprianidis 等（2010），图 5](https://www.kyprianidis.com/p/tpcg2010/jkyprian-tpcg2010.pdf#page=3)

### 1.4 如何选择

![同一屋檐局部，从左到右为原图、Classic、Generalized、Anisotropic](PrincipleFigures/KuwaharaDetail.png)

三张结果均滤波一遍
沿屋檐观察连续性，再比较花叶色块和招牌笔画

| 模式 | 输入与决策 | 局限及适用场景 |
| --- | --- | --- |
| Classic | 颜色；四方窗选最平坦者 | 方块和方向跳变；适合硬边块面或性能基线 |
| Generalized | 颜色；固定方向软分区并混色 | 统计成本高、细节易合并；适合花叶与云团 |
| Anisotropic | 颜色及其方向场；旋转椭圆内混色 | 额外方向计算、拐角可能越界；适合屋脊、发丝和枝条 |

## 二、项目方案与验证

项目使用 Unity 2022.3.62f3、URP 14.0.12
场景 [KuwaharaProfile.asset](KuwaharaProfile.asset) 选择 Anisotropic，并开启半分辨率、交错采样和对称复用
组件初始值则分别为 Classic 和关闭这些开关
[Feature](KuwaharaRendererFeature.cs) 代替原相机脚本调度，Volume 统一参数

**项目中的取舍**
原下载的三个相机组件通过 `OnRenderImage` 和 `Graphics.Blit` 驱动
URP 路径改由 Feature 统一执行全屏绘制和强度混合，三种模式仍可切换，便于观察方窗、固定方向和自适应方向的差异
参数以当前相机混合后的 Volume Stack 为准，并非总是场景 Profile 中显示的值

### 2.1 共用流程

Feature 在 `BeforeRenderingPostProcessing` 读取相机颜色
仅 Game/SceneView、开启后处理且负责最终输出的相机，且 Volume 激活、强度大于零并有对应材质时入队
透明物体通常已绘制，结果随后进入 URP 后处理
[URP 全屏 Blit 示例](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@14.0/manual/renderer-features/how-to-fullscreen-blit.html)

```text
camera → 可选缩小为 reduced → input
  Anisotropic：input → Pass 0 tensor → Pass 1 blur → Pass 2 tensor（方向场）
  每次迭代：source → 颜色滤波 Pass → destination，input 与 color 交替
  若结果不在 camera：复制；半分辨率时双线性放大
```

每遍按 Intensity 混合本遍输入与滤波色并保留源 Alpha，下一遍读取混合后的颜色
方向场只从初始 input 计算一次
半分辨率时宽高各减半、奇数向上取整
例如两遍为 `camera → reduced → color → reduced → camera`

**全分辨率的两遍怎样交替**
第一遍从 camera 读取并写入临时 color，第二遍读取 color 并写回 camera
一次滤波与一次全屏绘制对应
奇数遍结束后结果在临时纹理，还需复制回 camera
`Passes` 是颜色迭代次数，不是 Shader Pass 编号

![1080p 同机位局部：左为全分辨率，右为半分辨率；看招牌红圈和细字](PrincipleFigures/KuwaharaHalfComparison.png)

半分辨率一个采样步长约为两个屏幕像素，笔触变大，细字和透明边缘也会重采样
若要接近原笔触，可降低 Kernel Size
强度归零则整个滤镜跳过

**比较红圈内的招牌**
两图截取同一 1080p 输出的 520 × 286 区域并按原尺寸显示
半分辨率保留屋檐的大轮廓，但小字更容易被缩放和滤波合并
调整核大小后，应同时检查笔触尺度和细节

### 2.2 过程图的输入和参数

下面追踪屋檐黄圈像素 (127, 30)，坐标从左上角起
过程图由 CPU 按 Shader 公式离线计算：将 [Back.mat](Back.mat) 引用的[背景图](../../../Assets/Texture/wallhaven-9odpg8.jpg)居中裁为 16:9，缩至 192 × 108，在线性 RGB 滤波后转 sRGB 显示，越界取最近有效像素
第 1.4 节是其中 96 × 54 的最近邻放大

| 设置 | 离线参数 |
| --- | --- |
| Classic | Kernel Size 3 |
| Generalized / Anisotropic | Kernel Size 6、半径 3、Sharpness 11.52、Hardness 4.8、Zero Crossing 1.656、Use Zeta 关 |
| Anisotropic | Alpha 0.92，方向取自原图 |
| 公共 | Intensity 1、完整采样；模式对照一遍，Generalized 另展示第二遍 |

### 2.3 Classic：Pass 0

关闭半分辨率时，第一遍由 `camera` 读，写入 `color`
每次迭代执行 [Kuwahara.shader](Kuwahara.shader) Pass 0

```hlsl
float4 fp(Varyings i) : SV_Target {
    int n = int(ceil((2.0 * _KernelSize + 1) / 2.0));
    int numSamples = n * n;

    // 参数依次为 UV、横向起止、纵向起止、样本数；边界包含端点
    float4 q1 = SampleQuadrant(i.texcoord, -_KernelSize, 0, -_KernelSize, 0, numSamples);
    float4 q2 = SampleQuadrant(i.texcoord, 0, _KernelSize, -_KernelSize, 0, numSamples);
    float4 q3 = SampleQuadrant(i.texcoord, 0, _KernelSize, 0, _KernelSize, numSamples);
    float4 q4 = SampleQuadrant(i.texcoord, -_KernelSize, 0, 0, _KernelSize, numSamples);

    // 比较 .a 中的亮度方差；并列时平均全部四个象限的均色
    float3 rgb = 最小方差唯一 ? 对应均色 : 四个均色的平均;
    return BlendKuwahara(i.texcoord, float4(rgb, 1));    // 混合强度，保留输入 Alpha
}

float4 SampleQuadrant(float2 uv, int x1, int x2, int y1, int y2, float n) {
    float luminance_sum = 0, luminance_sum2 = 0;
    float3 col_sum = 0;

    for (int x = x1; x <= x2; ++x) {
        for (int y = y1; y <= y2; ++y) {
            float3 pixel = SampleSource(uv + float2(x, y) * _KuwaharaTexelSize.xy).rgb;
            float l = luminance(pixel);    // 原始 RGB 决定象限的亮度方差
            luminance_sum += l;
            luminance_sum2 += l * l;
            col_sum += saturate(pixel);    // 每个样本先截到 [0,1] 再参与均色
        }
    }

    float mean = luminance_sum / n;
    float std = abs(luminance_sum2 / n - mean * mean);    // 保存方差，未开平方
    return float4(col_sum / n, std);
}

float luminance(float3 color) {
    return dot(color, float3(0.299, 0.587, 0.114));
}
```

![图 01 输入、02 方框均值、03 最小方差象限、04 Classic 输出](PrincipleFigures/KuwaharaClassicSteps.png)

半径 3 时每象限 4 × 4，共采样 64 次、覆盖 49 个位置
图 02 的均值模糊屋檐
图 03 黄圈为金黄，代表右下象限，其方差 0.005055 为四者最小
白色表示并列
图 04 取右下 16 个像素的均色

亮度方差使用原始颜色，而均色先截到 [0,1]，因此 HDR 高亮可能变暗

**图 01 · 输入图像**
黄圈上方的屋檐斜线连接深色屋顶和浅色墙面，后面三图都观察同一个位置

**图 02 · 同半径方框均值**
以中心为起点向各方向取 3 格，把 7 × 7 的 49 个位置等权平均
屋顶和墙面的颜色混在一起，边界变模糊

**图 03 · 最小方差象限**
颜色标记每个像素的获胜象限
左上青绿 (30, 127, 128)
右上橙红 (220, 113, 65)
右下金黄 (227, 181, 71)
左下蓝紫 (90, 108, 190)
灰白 (240, 240, 240) 表示并列

黄圈四个方差按上述顺序为 0.012773、0.018985、0.005055、0.006740，故选右下

**图 04 · Classic 输出**
黄圈取右下 16 个样本的均色，深浅分界比图 02 清楚
若多个象限并列最小，源码平均的是全部四个象限的均色，而非仅平均并列项
这个分支也可能引入跨边界颜色

### 2.4 Generalized：Pass 0

[GeneralizedKuwahara.shader](GeneralizedKuwahara.shader) 每遍执行 Pass 0
第一遍 `camera → color`，第二遍 `color → camera`
[共享实现](KuwaharaSectorFilter.hlsl)在完整采样时遍历方窗，包括四角

```hlsl
float4 fp(Varyings i) : SV_Target {
    int radius = max(1, _KernelSize >> 1);
    float invRadius = rcp(float(radius));
    float2x2 scale = float2x2(invRadius, 0, 0, invRadius);
    return FilterSectors(i.texcoord, int2(radius, radius), scale);
}

float4 FilterSectors(float2 uv, int2 bounds, float2x2 transform) {
    float sine = sin(_ZeroCrossing);
    float eta = (_Zeta + cos(_ZeroCrossing)) / (sine * sine);
    SectorMoments stats = (SectorMoments)0;

    // 遍历 [-bounds.x,bounds.x] × [-bounds.y,bounds.y] 的整数偏移
    for (每个 offset) {
        float2 p = mul(transform, float2(offset));
        AddSample(stats, uv, offset, p, eta);    // 按几何权重累加颜色与平方
    }

    // 每个扇区先用样本权重 w 求均色和方差，再用扇区权重 h 混色
    float4 result = 0;
    for (int k = 0; k < 8; ++k) {
        float4 m = stats.color[k];    // RGB 存加权颜色和，w 存该扇区的样本权重和
        float3 mean = m.rgb / m.w;
        float3 variance = abs(stats.square[k] / m.w - mean * mean);
        float sigma2 = variance.r + variance.g + variance.b;

        float h = 1.0 / (1.0 + pow(abs(_Hardness * 1000.0 * sigma2), 0.5 * _Q));
        result += float4(mean * h, h);
    }

    if (result.w <= 0) return SampleSource(uv);
    return BlendKuwahara(uv, saturate(result / result.w));    // 每个扇区的最终占比为 h / sum(h)
}

void AddSample(inout SectorMoments stats, float2 uv, int2 offset, float2 p, float eta) {
    // 取色截到 [0,1]；正交和旋转 45° 的坐标分别求四个方向
    float4 even = AxisWeights(p, _Zeta, eta);
    float2 diagonal = (sqrt(2.0) * 0.5) * float2(p.x - p.y, p.x + p.y);
    float4 odd = AxisWeights(diagonal, _Zeta, eta);

    // 把两组方向交错排列，sum 是这个样本的八个方向权重之和
    float weights[8] = {even.x, odd.x, even.y, odd.y, even.z, odd.z, even.w, odd.w};
    float sum = even.x + even.y + even.z + even.w + odd.x + odd.y + odd.z + odd.w;
    float g = exp(-3.125 * dot(diagonal, diagonal)) / max(sum, 1e-8);

    float3 c = saturate(SampleSource(uv + float2(offset) * _KuwaharaTexelSize.xy).rgb);
    for (int k = 0; k < 8; ++k) {
        float w = weights[k] * g;    // 样本对扇区 k 的权重，包含距离衰减
        stats.color[k] += float4(c * w, w);
        stats.square[k] += c * c * w;
    }
}

float4 AxisWeights(float2 p, float zeta, float eta) {
    float2 axis = zeta - eta * p.xy * p.xy;
    float4 w = max(0.0, axis.xyxy + float4(p.y, -p.x, -p.y, p.x));
    return w * w;
}
```

![图 01 输入、02 最强扇区贡献占比、03 第一遍、04 第二遍](PrincipleFigures/KuwaharaSectors.png)

图 02 显示 `max(h)/sum(h)`：浅金色表示单个扇区主导，深色表示多个扇区共同影响
黄圈的扇区 0 占 75.04%
这与中心样本给每个扇区的 1/8 是两种不同权重
图 04 再次统计图 03 的颜色，招牌细字进一步融入背景

[SetParameters()](KuwaharaRendererFeature.cs) 把 Hardness 写入 `_Hardness`，把 Sharpness 写入 `_Q`
当 `sigma2 = 1 / (1000 × Hardness)` 时，扇区在归一化前的权重 `h = 0.5`
本例 Hardness 为 4.8，对应的方差之和约为 0.0002083
增大 Hardness 会降低这个阈值，增大 Sharpness 会让阈值附近的权重变化更陡

自动 Zeta 为 `4 / Kernel Size`

**图 01 · 输入与样本分配**
半径为 3 时，Pass 0 遍历 7 × 7 方窗的 49 个位置
`offset` 决定从哪里读取颜色，变换后的 `p` 决定该颜色分配给哪些扇区
中心位于各扇区交界，八个方向各分得 1/8

**图 02 · 扇区对输出的贡献**
各样本累积完后，每个扇区分别计算均色和 RGB 方差之和，再得到混色权重 `h`
黄圈处扇区 0 的颜色最均匀，对输出占 75.04%
这一步比较的是整组样本，不是单个样本的位置

**图 03、04 · 第一遍与第二遍**
图 03 是八个均色按 `h` 混合并经过 Intensity 输出的结果
第二遍把图 03 当作新的颜色输入，重新统计方差和均色
比较图 04 招牌，第一遍剩余的细字进一步消失

### 2.5 Anisotropic：Pass 0 → 1 → 2 → 3

[AnisotropicKuwahara.shader](AnisotropicKuwahara.shader) 先从初始 `input` 生成方向，再在每次迭代中执行 Pass 3
`tensor` 和 `blur` 为有符号 RGBA16F，Pass 2 复用 `tensor` 输出方向

```csharp
Blitter.BlitCameraTexture(cmd, input, tensor, material, 0);    // Sobel 张量
Blitter.BlitCameraTexture(cmd, tensor, blur, material, 1);     // 水平平滑
Blitter.BlitCameraTexture(cmd, blur, tensor, material, 2);     // 竖直平滑并求方向

material.SetTexture("_TFM", tensor.rt);

// 每遍 source 与 destination 交替；颜色更新，_TFM 保持不变
Blitter.BlitCameraTexture(cmd, source, destination, material, 3);
```

```hlsl
// Pass 0：fp(Varyings i)，以 3×3 Sobel 求 RGB 梯度 Sx、Sy
return float4(dot(Sx,Sx), dot(Sy,Sy), dot(Sx,Sy), 1);    // Jxx、Jyy、Jxy

// Pass 1：fp(Varyings i)，沿 X 取 -5 到 5，按 gaussian(2.0, x) 归一化

// Pass 2：fp(Varyings i)，沿 Y 同样平滑得到 g，再求两个特征值
float delta = length(float2(g.y - g.x, 2.0 * g.z));
float lambda1 = 0.5 * (g.y + g.x + delta), lambda2 = 0.5 * (g.y + g.x - delta);

float2 v = float2(lambda1 - g.x, -g.z);
float2 t = length(v) > 0.0 ? normalize(v) : float2(0, 1);    // 退化时竖直切线

float phi = -atan2(t.y, t.x);
float A = lambda1 + lambda2 > 0.0 ? (lambda1 - lambda2) / (lambda1 + lambda2) : 0.0;
return float4(t, phi, A);                                    // RG 切线、B 角度、A 一致程度

// Pass 3：fp(Varyings i)，从 _TFM 取角度与一致程度
float4 t = tex2Dlod(_TFM, float4(i.texcoord, 0, 0));

int kernelRadius = max(1, _KernelSize >> 1);
float a = kernelRadius * clamp((_Alpha + t.w) / _Alpha, 0.1, 2.0);
float b = kernelRadius * clamp(_Alpha / (_Alpha + t.w), 0.1, 2.0);

float cos_phi = cos(t.z), sin_phi = sin(t.z);

float2x2 R = {cos_phi, -sin_phi, sin_phi, cos_phi};
float2x2 S = {0.5 / a, 0, 0, 0.5 / b};
float2x2 SR = mul(S, R);                                     // 旋转并映射椭圆到半径 0.5 的圆盘

int max_x = int(sqrt(a*a*cos_phi*cos_phi + b*b*sin_phi*sin_phi));
int max_y = int(sqrt(a*a*sin_phi*sin_phi + b*b*cos_phi*cos_phi));

return FilterSectors(i.texcoord, int2(max_x, max_y), SR);

// FilterSectors 内先剔除 dot(p,p) > 0.25，再调用 AddSample
```

![图 01 梯度能量、02 横向平滑、03 双向平滑、04 一致程度、05 切线、06 输出](PrincipleFigures/KuwaharaDirection.png)

图 01–03 显示 `sqrt(Jxx + Jyy)`，各自按第 98 百分位拉伸，金色越亮变化越强
图 03–05 在同一次 Pass 2 中求出

图 04 越亮 A 越大
图 05 金线方向为切线、长度随 A 增大，黄圈附近 A≈0.934

图 06 的笔触沿屋顶延伸
该点半径 3、Alpha 0.92 时长短半轴约 6.00、1.49 像素
实际仅取椭圆内整数格点

自动 Zeta 为 `2 / Kernel Size`

**Pass 0 · 图 01 梯度能量**
从未滤波的 input 周围读取颜色，以 Sobel 计算横纵变化，写出张量的 `Jxx、Jyy、Jxy`
图中亮带标示颜色变化强的位置
交叉项的正负还要留给后续求方向

**Pass 1 · 图 02 横向平滑**
读取 Pass 0 的 tensor，沿 X 取 11 个位置，使用标准差为 2 个工作像素的高斯权重
平滑后的三个张量分量写入 blur，图中亮带横向展开

**Pass 2 · 图 03 双向平滑、图 04 一致程度、图 05 切线**
从 blur 沿 Y 再平滑 11 个位置，在同一次绘制中求特征值、切线、角度和 A，复用 tensor 写出方向场
图 03 的亮带更连续

图 04 越亮代表主导方向越明确

**图 05 的金色切线在 Unity 中怎样表示**
图 05 是离线示意图，每隔 6 像素画一条金线
Unity 在 Pass 2 把每个像素的方向写入 `_TFM`，金线的朝向对应 RG 中的单位切线 `t`，线长表示 Alpha 通道中的一致程度 `A`
B 通道保存旋转角 `phi`，Pass 3 用它把采样偏移转到切线坐标系

在 Unity 的 Frame Debugger 中选中 Pass 2 写回 `tensor` 的绘制，查看输出纹理的 Alpha 通道，沿屋檐对照图 04 的明暗
要复现图 05 的金线，可用调试 Shader 以采样点为中心，沿 `t` 的正反方向各画半条线，线长随 `A` 增大
切线反向时仍是同一条线，核对时看它是否顺着屋檐延伸

**Pass 3 · 图 06 第一次滤波**
读取当前颜色和 Pass 2 输出的 `_TFM`，按角度、A 和 Alpha 构造椭圆
原始偏移用于取色，变换后坐标用于裁切及分配扇区权重，最后按方差混色
后续迭代读取上一遍颜色，但继续使用最初算出的方向场

### 2.6 优化与易错点

Sparse Sampling 只取 `x+y` 为偶数的格点，改变统计结果
Symmetric Weights 将对向样本的几何权重复用到 `(k+4) mod 8`，但两侧颜色仍分别读取
半径 3 的 Generalized 从 49 次邻域读取降到 25 次
同时开启时非中心权重计算由 48 组降到 12 组
对称方法参考 [Blender 实现](https://github.com/blender/blender/blob/main/source/blender/compositor/shaders/compositor_kuwahara_anisotropic.glsl#L122-L217)

| 现象 | 原因与核对 |
| --- | --- |
| 核从 6 改 7 仍有变化 | 八扇区半径均为 3，但自动 Zeta 随核大小变化；固定 Zeta 再比较 |
| A=0 时两模式仍不同 | Generalized 是方窗，Anisotropic 是圆窗，自动 Zeta 也不同；固定半径和 Zeta 后观察四角 |
| 斜边方向异常 | 张量交叉项和角度可为负，检查中间纹理是否保留有符号值 |
| 多遍后细字消失 | 每遍重新统计颜色，方向却沿用初始方向场；降低 Passes 或 Intensity |
| 分辨率升高后笔触变细 | 半径按工作纹理像素计；比较时固定渲染尺寸和 Render Scale |

### 2.7 GPU 测试与资源

原版完整采样在 1080p 下 Generalized 两遍约占 60 FPS 单帧预算四分之一
两种八扇区模式的相对耗时随轮次变化

测试在 Windows、RTX 3060 Ti、D3D11、Unity 2022.3.62f3 批处理编辑器、URP 14.0.12、Linear
独立 Deferred 工程只启用本 Feature
固定相机，Render Scale 1、单采样，渲染到 RGBA16F，参数见第 2.2 节

每帧 `Camera.Render()` 并读回一像素同步，计时仅含 `Kuwahara Filter` GPU 事件
预热 60 帧，采 180 个有效正值，中位数取中间两项平均，P95 取第 171 项
关闭时无有效事件，记为“—”，两次关闭的 RGBA8 输出逐像素一致
[计时 API](https://docs.unity3d.com/kr/2022.3/ScriptReference/Profiling.Recorder-gpuElapsedNanoseconds.html)

| 模式 | 迭代 | 全屏绘制 | 960×540 中位/P95 ms | 1920×1080 中位/P95 ms |
| --- | ---: | ---: | ---: | ---: |
| 关闭 | — | 0 | — | — |
| Classic | 1 | 2 | 0.151 / 0.151 | 0.571 / 0.578 |
| Generalized | 1 | 2 | 0.626 / 0.627 | 2.117 / 2.358 |
| Anisotropic | 1 | 5 | 0.938 / 0.955 | 2.203 / 2.619 |
| Classic | 2 | 2 | 0.435 / 0.650 | 0.928 / 1.282 |
| Generalized | 2 | 2 | 1.111 / 1.718 | 4.194 / 4.702 |
| Anisotropic | 2 | 5 | 1.053 / 1.483 | 4.110 / 4.706 |

全分辨率下，一遍需复制回相机，两遍用第二遍替代复制
Passes 为 1、2、3、4 时，Classic/Generalized 分别绘制 2、2、4、4 次，Anisotropic 多三次方向预计算
半分辨率分别为 Passes+2 和 Passes+5 次，含缩放

新版 Shader 的 1080p 开关复测沿用上述环境和样本数，Kernel Size 6、Passes 2
结果为 GPU 中位/P95 ms，Anisotropic 含方向场

| 设置 | Generalized | Anisotropic |
| --- | ---: | ---: |
| 两项关闭 | 3.388 / 4.211 | 3.457 / 4.165 |
| 仅对称复用 | 2.760 / 3.554 | 2.526 / 3.148 |
| 仅交错采样 | 1.875 / 2.499 | 2.135 / 2.748 |
| 两项开启 | 1.470 / 2.074 | 1.468 / 1.994 |

两项同时开启中位数分别下降 57%、58%
与同版全采样 RGBA8 对比，任一 RGB 通道差超过 8 码值的像素分别为 1.12%、1.10%
单开对称时各通道最大差 1 码值
移动画面需沿同一路线复测

**如何解读优化结果**
对称复用只减少方向权重计算，交错采样还会改变参与颜色统计的位置
细线出现颗粒时先关闭交错采样，保留对称复用并比较同一画面
两项开启的 Generalized 在第二台同机位相机复测中位数仍为 1.470 ms
Anisotropic 的采样范围随轮廓变化，换场景需重新计时

半分辨率实测固定 1080p RGBA16F 输出、强度 1，Classic 核 3，其他模式核 6 且两项优化开启
预热 60 帧、采 180 样本，计时含缩放

| 模式 / Passes | 全分辨率中位/P95 ms | 半分辨率中位/P95 ms | 中位降幅 |
| --- | ---: | ---: | ---: |
| Classic / 1 | 0.497 / 0.887 | 0.256 / 0.272 | 48% |
| Generalized / 1 | 0.770 / 1.268 | 0.270 / 0.637 | 65% |
| Generalized / 2 | 1.474 / 2.160 | 0.427 / 0.676 | 71% |
| Anisotropic / 2 | 1.355 / 2.050 | 0.406 / 0.659 | 70% |

**为什么 Classic 的降幅较小**
内部像素数量降到四分之一，但最后仍要放大到全屏
Classic 的滤波循环较轻，因此缩放在总成本中占比更大
Generalized 两遍切回全分辨率后的 RGBA8 输出与切换前逐像素一致
另测 853×481 时内部为 427×241，1×1 目标也完成绘制

1080p、单层 RGBA16F（8 字节/像素）估算 Feature 临时纹理：全分辨率 Classic/Generalized 15.82 MiB，Anisotropic 47.46 MiB
半分辨率分别 7.91、15.82 MiB
不含相机颜色、深度、URP 额外复制、对齐和驱动占用
句柄可能在切换模式或强度归零后继续驻留

1080p Generalized、半径 3、两遍，按每次逻辑访问 8 字节估算：完整采样每帧 1.69 GB、60 FPS 为 101.5 GB/s
交错采样为 0.90 GB、53.75 GB/s
这不是实测外部带宽，缓存、压缩和片上存储会改变实际流量

以上性能结论受设备、画面和分辨率限制

自行复测时固定参数，先测强度 0 整帧基线，用 [Frame Debugger](https://docs.unity3d.com/2022.3/Documentation/Manual/FrameDebugger.html) 核对读写与绘制，再用 GPU Profiler 采集事件及整帧开关差值

<a id="usage"></a>

## 三、接入与使用

### 3.1 最小接入和验收

**查看示例场景**

1. 打开 [KuwaharaFilter.unity](KuwaharaFilter.unity) 的 Game 视图，选择 Global Volume
   确认相机开启 Post Processing，Volume 层包含在相机 Volume Mask 中

2. 复制 Profile 并赋给 Volume，勾选 Intensity 覆盖，在 0 和 1 间切换，观察屋檐、花叶和招牌
   结束后恢复原 Profile

3. 复现开头对照：设 960×540、Render Scale 1、Intensity 1、Passes 2，关闭半分辨率和两个采样优化
   核与形状参数见第 2.2 节
   其他 Renderer Feature 也会影响画面

**接入新的 URP 14 项目**

1. 复制运行时脚本、三个 Shader、两个 HLSL 及对应 `.meta`
   需要演示时，一并复制场景、Profile、材质和目录外背景贴图，保留资源 GUID

2. 按当前画质档的 Pipeline Asset 和相机 Renderer 找到实际 Renderer Data
   添加 **Kuwahara Renderer Feature**，将三份 Shader 分别指定到对应槽位

3. 创建 Global Volume，添加 **Custom → Kuwahara Filter**，勾选 Mode、Intensity、Kernel Size、Passes 覆盖，并确认相机能读取该层

4. 先以 Classic、强度 1、核 3、迭代 1 验证，再切换其余模式
   三种模式应改变画面，强度 0 恢复原画，Console 无相关错误

### 3.2 文件和参数

| 文件 | 职责 |
| --- | --- |
| [KuwaharaRendererFeature.cs](KuwaharaRendererFeature.cs) | 材质和 RTHandle 生命周期、相机过滤、参数绑定、绘制调度 |
| [KuwaharaVolume.cs](KuwaharaVolume.cs) · [KuwaharaProfile.asset](KuwaharaProfile.asset) | 参数定义与场景覆盖；Feature 读取相机混合后的 Volume Stack |
| [Kuwahara.shader](Kuwahara.shader) · [GeneralizedKuwahara.shader](GeneralizedKuwahara.shader) · [AnisotropicKuwahara.shader](AnisotropicKuwahara.shader) | 三种实际执行的 Shader |
| [KuwaharaSectorFilter.hlsl](KuwaharaSectorFilter.hlsl) · [KuwaharaBlit.hlsl](KuwaharaBlit.hlsl) | 八扇区计算、全屏读取及强度混合；相机颜色由渲染器所有，Feature 释放自身 RTHandle |
| [Kuwahara.cs](Kuwahara.cs) · [GeneralizedKuwahara.cs](GeneralizedKuwahara.cs) · [AnisotropicKuwahara.cs](AnisotropicKuwahara.cs) | 原下载相机组件，仅供对照，URP 路径不依赖 |
| [半分辨率对照图](PrincipleFigures/KuwaharaHalfComparison.png) | 过程图与对照图位于 `PrincipleFigures/` |

| Inspector 字段 | 初始值 / 范围 | 场景值 | 作用 |
| --- | --- | --- | --- |
| Mode | Classic / 三种模式 | Anisotropic | 选择算法 |
| Intensity | 0 / 0–1 | 1 | 每遍混合；只有 0 跳过计算 |
| Kernel Size | 4 / 1–20 | 5 | Classic 为半径；其余取一半向下取整，至少为 1 |
| Half Resolution | 关 | 开 | 内部宽高减半，影响笔触与细节 |
| Passes | 1 / 1–4 | 2 | 滤波迭代次数 |
| Sparse Sampling / Symmetric Weights | 关 / 关 | 开 / 开 | 八扇区交错取样 / 对向复用 |
| Hardness / Sharpness | 8 / 8；1–100 / 1–18 | 90.4 / 18 | 方差阈值与权重过渡 |
| Zero Crossing | 0.58 / 0.01–2 弧度 | 2 | 扇区边界 |
| Use Zeta / Zeta | 关 / 1；0.01–3 | 关 / 1.33 | 可手动指定权重形状，否则自动计算 |
| Alpha | 1 / 0.01–2 | 2 | 仅 Anisotropic；减小可增强拉伸，与透明度无关 |

新组件 Intensity 为 0，场景覆盖为 1
多个 Volume 重叠时检查相机位置、层、优先级、权重与覆盖框
`KuwaharaVolume.IsActive()` 检查组件和强度
Feature 再检查相机与材质

**运行时调整参数**
调用者可从 Volume 的 `profile` 用 `TryGet<KuwaharaVolume>` 获取组件，再对需要覆盖的参数调用 `Override`
例如 `filter.mode.Override(KuwaharaMode.Anisotropic)`、`filter.kernelSize.Override(6)`、`filter.passes.Override(1)`、`filter.intensity.Override(1f)`
关闭时将强度设为 0
`volume.profile` 按需创建该 Volume 的实例副本，其余参数沿用原 Profile

**确认当前 Renderer**
运行时切换过画质档时，先检查生效档位的 Render Pipeline Asset，再检查相机 Renderer 是否选择 Default
默认值跟随管线资产的默认 Renderer 索引
不要只检查项目中名称相近但当前未使用的 Renderer Data
本项目 Forward 和 Deferred 的 Renderer 均已挂载该 Feature

**调整顺序**
先固定分辨率和模式，用 Kernel Size 找到合适的单遍笔触
纹理仍过碎时再增加 Passes
然后对比 Half Resolution 与两个采样优化，观察细字、边缘和运动画面
强度低于 1 会改变每遍混合结果，但只要大于 0，每遍仍执行完整滤波

### 3.3 排查与扩展

| 症状 | 检查、处理和复验 |
| --- | --- |
| 完全无效果 | 检查当前画质档实际 Renderer、相机后处理、Volume 层与 Intensity 覆盖；设强度 1，在 Frame Debugger 查事件 |
| 细线闪烁或花叶颗粒 | 保留对称复用，关闭 Sparse Sampling，沿同一路线复验 |
| 只有一种模式失效 | 检查对应 Shader 槽位、Console 及共同 HLSL 是否迁移；逐个切换模式 |
| 相机堆叠无效果 | 确认最终输出相机同时开启后处理并能读到 Volume |
| 招牌模糊 | 检查方向图、Passes、核大小及 UI 绘制时序；先降至一遍再缩核 |
| Scene 与 Game 不同 | 检查 Scene 后处理开关，以固定尺寸 Game 视图验收 |

扩展模式时在 `KuwaharaMode` 枚举末尾追加，避免改变旧 Profile 数字映射
补齐材质创建释放、参数、Pass 选择与 Renderer 引用，并验证强度开关、奇偶迭代和模式切换
