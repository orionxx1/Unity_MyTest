# ShaderGUI_XUX

自定义材质面板。Shader 末尾写：

```
CustomEditor "ShaderGUI_XUX"
```

预览示例：`M_ShaderGUI_XUX.shader`（菜单 `Custom/ShaderGUI_XUX_Preview`）。

相关脚本：

| 文件 | 作用 |
|------|------|
| `ShaderGUI_XUX.cs` | 面板入口：画属性、底部 Queue/Instancing/GI |
| `Layout/ShaderGUILayout.cs` | 解析 `[Main]` / `[Sub]` / `[ShowIf]` 等并绘制 |
| `ShaderGUISurfaceSetup.cs` | 根据 `_BlendPreset` 写入混合、ZWrite、Queue、Keyword |

---

## 基本规则

- **没写布局 Attribute 的属性**会按 Properties 顺序用默认控件显示（Float / Range / Color / Texture 等）。
- **`[HideInInspector]`**：永远不显示。
- **`[Hidden]`**：默认隐藏，面板勾选「显示 Hidden 属性」后出现。
- Attribute **参数不要写中文**（ShaderLab 会解析失败）。中文可以写在显示名的引号里，或写在 `//` 注释里。
- 一个属性只能有一个「主 Drawer」类 Attribute（如不要同时 `[Enum]` 和 Unity 其它 Drawer 冲突）；`[Sub]` / `[ShowIf]` / `[Helpbox]` 等可叠在同一属性上。

---

## 布局 Attribute

### `[Main(组名, Keyword, 默认展开, 显示Toggle)]`

折叠组标题条。对应一个 Float 属性：`>0` 为开。

| 参数 | 默认 | 说明 |
|------|------|------|
| 组名 | 属性名 | 与 `[Sub(组名)]` 对应 |
| Keyword | 空或 `__` → `属性名_ON` | `_` 表示不写 Keyword |
| 默认展开 | `off` | `on` / `off` |
| 显示 Toggle | `on` | `off` 则只折叠、没有勾选框 |

点击条折叠；点左边勾选切换 Keyword。

### `[Sub(组名)]`

进入对应 Main 组，组折叠时隐藏。

### `[Sub(组名_KEYWORD)]`

组名后面跟上 Keyword。该 Keyword **开启**时才显示。Keyword 一般由同组 Main 的第 2 个参数写入，例如：

```
[Main(KeywordGroup, _KEYA, off)] _KeywordGroup(...)
[Sub(KeywordGroup_KEYA)] _OnlyWhenKeyword(...)
```

### `[Title(标题)]` / `[Title(组名, 标题, 高度)]`

画在该属性上方的粗体标题。高度默认 22。`_` 或 `SpaceLine` 表示空标题。

### `[SubTitle(组名, 标题)]`

组内小标题，组折叠时一起隐藏。

### `[ShowIf(_属性名, 比较符, 数值)]`

按另一 Float 属性决定显示。比较符：

`Less`/`L` · `Equal`/`E` · `LessEqual`/`LE` · `Greater`/`G` · `NotEqual`/`NE` · `GreaterEqual`/`GE`

多条默认为 **And**。第二条起可写 `[ShowIf(Or, _Prop, Equal, 1)]`。

### `[Advanced]` / `[Advanced(标题)]`

收到 Advanced 折叠块。换标题会开新块。

### `[AdvancedHeaderProperty]`

用当前属性当 Advanced 块的标题行。

### `[Hidden]` / `[ReadOnly]`

隐藏（可被面板开关打开）/ 只读灰显。

### `[Tooltip(文本)]` / `[Helpbox(文本)]`

鼠标悬停提示 / 属性上方 Helpbox。也可用显示名：`"名字#Tooltip%Helpbox"`（`#` `%` 在显示名引号内）。

### `[Enum(...)]` / `[ToggleUI]`

在 `[Sub]` 下仍按下拉 / 开关绘制。

```
[Enum(A, 0, B, 1)]
[Enum(UnityEngine.Rendering.BlendMode)]
[Enum(UnityEngine.Rendering.CullMode)]
[Enum(UnityEngine.Rendering.CompareFunction)]
[ToggleUI]
```

### `[Space(像素)]`

该属性上方留空。

---

## Blend Preset（Surface Options）

`_BlendPreset` 取值须与 `ShaderGUISurfaceSetup.BlendPreset` 一致：

| 值 | 名称 | 效果摘要 |
|----|------|----------|
| 0 | Opaque | One/Zero，ZWrite 开，Queue Geometry |
| 1 | Cutout | 不透明 + Alpha Clip，Queue AlphaTest |
| 2 | Alpha | SrcAlpha / OneMinusSrcAlpha，ZWrite 关 |
| 3 | Premultiply | One / OneMinusSrcAlpha |
| 4 | Additive | SrcAlpha / One |
| 5 | Multiply | DstColor / Zero |
| 6 | Custom | **不改写** Src/Dst/ZWrite，可手调 |

只有改 **Blend Preset / Alpha Clip / Preserve Specular** 才会套用预设。之后手改 SrcBlend、ZWrite 等不会被冲掉；再选一次其它预设会重新套用。

Pass 里用材质属性驱动状态，例如：

```
Blend [_SrcBlend] [_DstBlend], [_SrcBlendAlpha] [_DstBlendAlpha]
ZWrite [_ZWrite]
ZTest [_ZTest]
Cull [_Cull]
ColorMask [_ColorMask]
AlphaToMask [_AlphaToMask]
```

增删预设时改三处：shader 的 `[Enum]`、`ShaderGUISurfaceSetup` 的 enum、`Apply` 里的 `switch`。

---

## 面板其它

- 顶部「显示 Hidden 属性」：显示 `[Hidden]`。
- 底部 Render Queue / GPU Instancing / Double Sided GI。
- Main 的 Keyword 在绘制时同步到材质；`_ALPHATEST_ON` 由 `_AlphaClip` 控制。

未包含：PassSwitch、Ramp 编辑器（独立工具：`Tools/Ramp 编辑器`）。
