// URP 前向钻石材质，切面数据对应 Diamond.obj 的局部坐标。
// 网格光栅化给出眼睛看到的第一个表面点。此后的光路在片元着色器内计算：
// 把钻石看作多个平面围成的凸体，沿折射方向寻找下一个切面，再判断出射或全反射。
// 最终颜色来自内部光路采到的环境、背景或摄影棚灯光，以及入射面本身的反射。
// 材质在透明队列绘制，Blend Off、输出 alpha=1。背景透视来自 URP 的不透明颜色纹理。
// 更换切工或在建模软件中改变模型比例时，内部平面的法线和偏移也需要与新网格匹配。

Shader "GlassCrystal/Diamond Forward"
{
    Properties
    {
        [Enum(Sector Search,0,All Facets,1)] _FacetSearch ("Facet Search", Float) = 0
        [IntRange] _FacetSteps ("Sector Refinement Steps", Range(1,4)) = 2
        [IntRange] _MaxBounces ("Maximum Internal Hits", Range(1,8)) = 3
        [Enum(Shared Ray,0,Independent RGB,1)] _RayMode ("Dispersion Path", Float) = 0
        _Tint ("Crystal Tint", Color) = (1,1,1,1)
        _IOR ("Index of Refraction", Range(1.01, 2.8)) = 2.417
        _Distortion ("Screen Refraction", Range(0, 0.2)) = 0.065
        _Dispersion ("Dispersion", Range(0, 0.3)) = 0.06
        _Brilliance ("Internal Reflection", Range(0, 2)) = 1.15
        _Smoothness ("Smoothness", Range(0, 1)) = 0.99
        _Studio ("Studio Lighting", Range(0,1)) = 1
        _Rotation ("Studio Rotation", Range(-180,180)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "DiamondForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite Off
            Blend Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _FacetSearch, _FacetSteps, _MaxBounces, _RayMode;
                float4 _Tint;
                float _Studio, _Rotation;
                float _IOR, _Distortion, _Dispersion, _Brilliance, _Smoothness;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            // 将网格顶点变换到裁剪空间以供光栅化，同时传递世界位置与切面法线。
            // Diamond.obj 的相邻切面使用独立法线，因此高光在棱边处发生跳变。
            Varyings Vert(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(normalOS);
                return o;
            }

            // 局部空间中，切面满足 dot(n,x)=h，钻石内部满足 dot(n,x)<=h，n 为单位外法线。
            // 将射线 x=p+t*ray 代入平面方程，得到 t=(h-dot(n,p))/dot(n,ray)。
            // 只接受朝外且在起点前方的交点。两个阈值分别排除近平行方向和刚命中的自身平面。
            // hit.xyz 保存最近命中面的外法线，hit.w 保存沿单位 ray 的局部距离。
            void TestFacet(float3 p, float3 ray, float3 n, float h, inout float4 hit)
            {
                float speed = dot(ray,n);
                float t = (h - dot(p,n)) / max(speed, 1e-6);
                hit = (speed > 1e-5 && t > 1e-5 && t < hit.w) ? float4(n,t) : hit;
            }

            // 完整求交：先测试台面，再绕 Y 轴旋转八个扇区，每区测试 3+2×3 个面，共 73 次。
            // 常数来自模型切工（腰围半径 1，上下边界 y=±0.02）。从凸体内部出发，最近的正向交点就是出界面。
            // 初始距离 4 大于模型直径，完整遍历后若仍为 4，表示没有有效命中。
            float4 FindAllFacets(float3 p, float3 ray)
            {
                float4 hit = float4(0,1,0,4);
                TestFacet(p,ray,float3(0,1,0),0.328,hit);
                float3 axis = float3(1,0,0);
                [loop] for (int i=0; i<8; ++i)
                {
                    float3 side = float3(-axis.z,0,axis.x);
                    float3 mid = 0.92387953*axis + 0.38268343*side;
                    TestFacet(p,ray,0.57346234*axis + float3(0,0.81923192,0),0.589847,hit);
                    TestFacet(p,ray,0.4107723*mid + float3(0,0.91173797,0),0.51157236,hit);
                    TestFacet(p,ray,0.65636548*axis - float3(0,0.75444308,0),0.671454,hit);
                    [unroll] for (int j=-1; j<=1; j+=2)
                    {
                        float3 edge = 0.98078528*mid + j*0.19509032*float3(-mid.z,0,mid.x);
                        TestFacet(p,ray,edge,0.98078528,hit);
                        TestFacet(p,ray,0.686961*edge + float3(0,0.72669415,0),0.688295,hit);
                        TestFacet(p,ray,0.67437384*edge - float3(0,0.73839009,0),0.676184,hit);
                    }
                    axis = (axis+side)*0.70710678;
                }
                return hit;
            }


            // 近似求交：先取台面交点与包围球远端交点中较近者，作为候选距离的上界。
            // 球心在局部原点，半径平方为 1.002。单位射线的远端根为 -b+sqrt(b²+R²-dot(p,p))。
            // 将候选点的 XZ 方位折叠进 45° 扇区，分别选择最朝向该点的 axis、mid、edge 法线方向，
            // 再恢复原象限，检查对应的六个平面。缩短 hit.w 后重新选择扇区，可校正第一次的方位误差。
            // 每次查询测试 1+6×_FacetSteps 个平面。低步数时，棱边附近可能选到相邻切面。
            float4 FindSectorFacet(float3 p, float3 ray)
            {
                float4 hit = float4(0,1,0,4);
                TestFacet(p,ray,float3(0,1,0),0.328,hit);
                float b = dot(p,ray);
                hit.w = min(hit.w,-b + sqrt(max(0, b*b + 1.002 - dot(p,p))));
                int steps = (int)clamp(round(_FacetSteps),1,4);
                [loop] for (int stepIndex=0; stepIndex<steps; ++stepIndex)
                {
                    float2 q = p.xz + hit.w*ray.xz;
                    float2 signXZ = float2(q.x<0 ? -1:1, q.y<0 ? -1:1);
                    float2 a = abs(q);
                    bool swapAxes = a.y>a.x;
                    float2 u = swapAxes ? a.yx : a;
                    float2 axis = u.y > 0.41421356*u.x ? float2(0.70710678,0.70710678) : float2(1,0);
                    float2 mid = float2(0.92387953,0.38268343);
                    float2 edge = u.y > 0.41421356*u.x ? float2(0.83146961,0.55557023) : float2(0.98078528,0.19509032);
                    axis = (swapAxes ? axis.yx : axis)*signXZ;
                    mid = (swapAxes ? mid.yx : mid)*signXZ;
                    edge = (swapAxes ? edge.yx : edge)*signXZ;
                    TestFacet(p,ray,float3(axis*0.57346234,0.81923192).xzy,0.589847,hit);
                    TestFacet(p,ray,float3(mid*0.4107723,0.91173797).xzy,0.51157236,hit);
                    TestFacet(p,ray,float3(axis*0.65636548,-0.75444308).xzy,0.671454,hit);
                    TestFacet(p,ray,float3(edge,0).xzy,0.98078528,hit);
                    TestFacet(p,ray,float3(edge*0.686961,0.72669415).xzy,0.688295,hit);
                    TestFacet(p,ray,float3(edge*0.67437384,-0.73839009).xzy,0.676184,hit);
                }
                return hit;
            }


            // 把世界方向旋转到观察空间，再按 _Rotation（度）绕观察空间 Y 轴旋转。
            // 摄影棚灯板因此随相机取向变化；这里只变换方向，无需相机平移量。
            float3 StudioDirection(float3 direction)
            {
                float3 d = mul((float3x3)UNITY_MATRIX_V,direction);
                float sn, cs;
                sincos(radians(_Rotation),sn,cs);
                d.xz = float2(cs*d.x-sn*d.z,sn*d.x+cs*d.z);
                return d;
            }

            // distance 是方向相对灯板边界的有符号标量，正值在亮侧，blur 控制过渡宽度。
            // 给 R/G/B 边界分别加上 -spread、0、+spread，生成彩边；spread 为零时三通道重合。
            float3 StudioBands(float distance, float blur, float spread)
            {
                return smoothstep(-blur,blur,distance + float3(-spread,0,spread));
            }

            // 根据采样方向生成虚拟灯板亮度。abs(d.x) 使布局左右对称，min 取区域交集，max 合并灯板。
            // _Smoothness 越高，明暗边界越窄；副灯带使用相反的色散偏移，最后叠加灰色补光。
            float3 StudioLight(float3 direction, float spread)
            {
                float3 d = StudioDirection(direction);
                float x = abs(d.x);
                float y = d.y;
                float blur = 0.005 + (1-_Smoothness)*0.12;
                float key = min(0.32-abs(x-0.65),0.29-abs(y-0.46));
                float strip = min(0.077-abs(y+0.38),x-0.16);
                float rim = min(x-0.91,0.34-abs(y));
                float top = y-0.9;
                float lightEdge = max(max(key,strip),max(rim,top));
                float3 white = StudioBands(lightEdge,blur,spread);
                float3 accent = StudioBands(0.026-abs(y+0.13+0.19*x),blur,-spread);
                float fill = min(0.28-abs(y+0.72),0.32-abs(x-0.36));
                float grey = smoothstep(-blur,blur,fill);
                return 0.002 + 0.009*x*x + grey*0.29 + accent*0.78 + white*(1.04+0.28*d.z);
            }

            // 从可见表面沿一条光路估算内部颜色。p 为局部位置，v 是指向相机的世界方向，n 是世界外法线。
            // 假定空气折射率为 1：入射方向为 -v，空气进入钻石时折射率比为 1/ior。
            // 求交用局部空间，折射和反射用世界空间。distanceInside 累积局部长度，供染色和近似色散使用。
            float3 Trace(float3 p, float3 v, float3 n, float2 uv, float ior, float approximateSpread, float trappedLight)
            {
                float3 outgoing = refract(-v,n,rcp(ior));
                float distanceInside = 0;
                float escape = 0;
                int maxHits = (int)clamp(round(_MaxBounces),1,8);
                [loop] for (int bounce=0; bounce<maxHits; ++bounce)
                {
                    float3 ray = TransformWorldToObjectDir(outgoing);
                    float4 hit;
                    [branch] if (_FacetSearch > 0.5) hit = FindAllFacets(p,ray);
                    else hit = FindSectorFacet(p,ray);
                    if (hit.w >= 4) break;
                    p += ray*hit.w;
                    distanceInside += hit.w;
                    float3 wall = TransformObjectToWorldNormal(hit.xyz);
                    // 钻石向空气出射时使用内向法线 -wall 和折射率比 ior。全反射时 refract 返回零向量；
                    // 有有效出射方向就结束追踪，否则沿反射方向继续。_MaxBounces 也计入最后一次出射面命中。
                    float3 exitRay = refract(outgoing,-wall,ior);
                    if (dot(exitRay,exitRay)>0.01)
                    {
                        outgoing = exitRay;
                        escape = 1;
                        break;
                    }
                    outgoing = reflect(outgoing,wall);
                }

                // 共用光路时，传播距离控制灯板彩边宽度；独立 RGB 光路传入的 approximateSpread 为零。
                // 达到追踪上限时，trappedLight 降低摄影棚项的亮度，近似未能出射的暗面。
                float spread = approximateSpread * min(distanceInside, 2.0) * 0.42;
                float3 light = StudioLight(outgoing,spread)*lerp(trappedLight,1.0,escape);
                [branch] if (_Studio < 1)
                {
                    // 用出射方向与原始入射方向之差估算背景 UV 偏移，并在屏幕边缘衰减，减少越界拖影。
                    // 颜色来自当前像素附近的不透明背景；光线转向相机时，提高反射探针的权重。
                    float2 offset = mul((float3x3)UNITY_MATRIX_V,outgoing+v).xy * _Distortion;
                    offset.x *= _ScreenParams.y/_ScreenParams.x;
                    float2 border = min(uv,1-uv);
                    offset *= saturate(min(border.x,border.y)*10);
                    float2 center = uv+offset;
                    float2 split = offset * approximateSpread;
                    float3 scene;
                    scene.r = SampleSceneColor(saturate(center-split)).r;
                    scene.g = SampleSceneColor(saturate(center)).g;
                    scene.b = SampleSceneColor(saturate(center+split)).b;
                    float3 env = GlossyEnvironmentReflection(outgoing,1-_Smoothness,1);
                    light = lerp(lerp(scene,env,smoothstep(-0.25,0.5,dot(outgoing,v))),light,_Studio);
                }
                // 以逐通道幂函数近似吸收：局部路径越长，小于 1 的色调分量衰减越强。
                return light * pow(max(_Tint.rgb,0.001),0.35*distanceInside);
            }

            // 逐像素组合内部颜色与表面反射。独立 RGB 模式用三个折射率分别追踪，因而可能命中不同切面。
            // 共用模式只追踪一次，通过灯板边界及背景采样偏移模拟色散。两者共用相同的求交与反弹代码。
            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 p = TransformWorldToObject(i.positionWS);
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float3 body;
                [branch] if (_RayMode > 0.5)
                {
                    float delta = min(_Dispersion*0.12,(_IOR-1)*0.9);
                    body.r = Trace(p,v,n,uv,_IOR-delta,0,0.12).r;
                    body.g = Trace(p,v,n,uv,_IOR,0,0.12).g;
                    body.b = Trace(p,v,n,uv,_IOR+delta,0,0.12).b;
                }
                else
                {
                    body = Trace(p,v,n,uv,_IOR,_Dispersion,0.19);
                }
                float3 reflected = reflect(-v,n);
                float3 surface = 0.29*StudioLight(reflected,0);
                [branch] if (_Studio < 1)
                    surface = lerp(GlossyEnvironmentReflection(reflected,1-_Smoothness,1),surface,_Studio);
                Light sun = GetMainLight();
                surface += sun.color * 4 * pow(saturate(dot(reflected,sun.direction)),exp2(4+7*_Smoothness));
                // Schlick 近似：正视反射率 F0=((ior-1)/(ior+1))²，掠射时反射权重趋近 1。
                // surface 包含环境或灯板反射和主光源高光，_Brilliance 只调节内部光路的亮度。
                float f0 = (_IOR-1)/(_IOR+1);
                float fresnel = lerp(f0*f0,1.0,pow(1-saturate(dot(n,v)),5));

                return half4(lerp(body * _Brilliance,surface,fresnel),1);
            }
            ENDHLSL
        }
    }
}
