# INI 系统 — 使用 INI 文件构建客户端 UI



本文档是使用 INI 文件构建客户端用户界面的权威参考。内容基于客户端源码逐项核对生成；下文列出的每个键均由紧邻的实现代码解析。

## 目录

1. INI 文件的解析方式
2. 常量
3. 数据类型
4. 从 INI 创建控件
5. 基础控件属性
6. 客户端控件属性
7. 动态控件属性与表达式
8. 晚期属性（控件联动）
9. 特殊控件
10. 窗口
11. 全局配置文件
12. 文本格式化代码

---

## INI 文件的解析方式



每个由 INI 驱动的控件都会从 INI 文件中读取自己的段 `[ControlName]`。段名**必须**与控件的 `Name` 一致（`Name` 由代码或 `$CC` 机制设置，参见从 INI 创建控件）。

客户端存在两种不同的初始化模型：

| 模型 | 类 | INI 查找方式 | 额外控件支持 |
|---|---|---|---|
| 窗口模型 | [`XNAWindow`](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAWindow.cs)（继承自 [`XNAWindowBase`](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAWindowBase.cs)） | 活动主题资源目录下的 `{Name}.ini`，其次是 `Resources/Themes`、客户端全局目录、基础资源目录，最后回退到 `GenericWindow.ini` 的 `[GenericWindow]` 段 | `[Name]ExtraControls`（通过 `EnabledExtraControls` 启用） |
| INItializable 模型 | [`INItializableWindow`](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/INItializableWindow.cs)（继承自 `XNAPanel`） | `{Name}.ini`，按相同的"主题优先、共享次之、基础最后"顺序解析；无通用回退 | `$CC` 子控件与 `[$ExtraControls]` 段 |

关键实现说明：

- **资源路径优先级** — 客户端先在 *主题专用* 资源路径（`ProgramConstants.GetResourcePath()`）中查找 INI，然后依次是 `Resources/Themes`、客户端全局目录，最后是 *基础* 资源路径（`GetBaseResourcePath()`）。详见 [共享资源目录](#共享资源目录)。
- **`IniNameOverride`**（仅代码可设置，protected）— 设置后窗口改为读取 `{IniNameOverride}.ini`，当该文件不存在时回退到 `{Name}.ini`。
- **`ExternalIniFile`**（仅代码可设置）— 当 `INItializableWindow` 被注册为另一窗口的额外控件时，它直接从宿主窗口的 INI 文件初始化，从而可以在同一个文件中声明它的 `[Name]` 段与 `$CC` 子控件。
- **大小写敏感** — INI 键由解析器不区分大小写地匹配；但在控件树中查找时，段名与控件名是大小写敏感的，请保持一致。

### 共享资源目录

窗口 INI 可以放在多个主题共用的目录里：

| 目录 | 用途 |
|---|---|
| `Resources/Themes` | 所有主题共享的资源。 |
| `Resources/ClientGlobals` | 整个客户端共享的资源，不区分主题和语言。 |

为兼容已有客户端包，`Resources/ClientGlobal`、`Resources/Client Globals` 和 `Resources/Client Global` 也会作为 `ClientGlobals` 的别名被搜索。

`INItializableWindow` 与 `XNAWindow` 实际使用的 INI 查找顺序（通过 `ProgramConstants.GetResourceIniPath`）：

1. 活动主题目录（`Resources/<主题>`）
2. `Resources/Themes`
3. `Resources/ClientGlobals`
4. `Resources/ClientGlobal`
5. `Resources/Client Globals`
6. `Resources/Client Global`
7. `Resources`（基础资源目录）

先找到的文件优先。如果活动主题目录中存在同名 INI，共享目录里的副本会被忽略。

该机制适用于各窗口自身的 INI，例如 `MainMenu.ini`、`OptionsWindow.ini`、`CnCNetGameLobby.ini`、`GenericWindow.ini`。核心配置文件（`ClientDefinitions.ini`、`GameOptions.ini`、`DTACnCNetClient.ini`、`NetworkDefinitions.ini`、`UserDefaults.ini`、`KeyboardCommands.ini`、`Renderers.ini`、`FHCConfig.ini`、`GameCollectionConfig.ini`）、翻译文件以及游戏侧 INI 仍从固定位置读取。

`$Include` 与 `[INISystem] BasedOn` 的路径仍按所在 INI 文件目录解析（或通过 `$THEME_DIR$`），不会回退到共享目录。

贴图、声音等通过 `AssetLoader` 加载的资源也使用同一组共享目录，翻译目录插在 `Resources/Themes` 之后。

---

## INI 继承

客户端使用的 INI 文件支持两种形式的继承。

### 段继承 — `BaseSection` / `$BaseSection`

任何段都可以从**同一文件**中的另一个段继承键。继承段中未定义的键会从基础段复制；继承段自己定义的键保持不变。

- **`BaseSection=<段名>`** — 由 INI 预处理器（`IniPreprocessor`）应用，用于窗口布局文件。递归工作；基础段不存在时该段保持原样。
- **`$BaseSection=<段名>`** — 由 `CCIniFile`（客户端的 INI 类）在加载时应用的同一机制。基础段缺失只记录警告日志。

```ini
[lbChatMessages_Player]
BaseSection=lbChatMessages
```

### 文件继承 — `[INISystem] BasedOn`

基于 `CCIniFile` 的文件可以通过 `[INISystem]` 段链式合并其他文件：

```ini
[INISystem]
BasedOn=GameLobbyBase.ini,MoreSettings.ini
```

列出的每个文件都会被加载，其段合并进包含它的文件；包含文件中已有的段优先。相对路径相对于包含文件的目录解析，
`$THEME_DIR$` 令牌解析为资源路径。基础文件缺失只产生警告。

窗口布局文件同时使用这两种机制：例如 `MultiplayerGameLobby.ini` 声明 `[INISystem] BasedOn=GameLobbyBase.ini`，
其中的控件段通过 `BaseSection` 复用其他段。

### 后台预处理 — `INI/Base`

启动时客户端运行一个后台任务，预处理 `INI/Base`（游戏目录）中的每个 `*.ini` 文件：应用 `BaseSection` 继承后把结果
写入 `INI/<name>.ini`。`ProcessedIniInfo.ini`（用户文件目录）保存源文件与处理后文件的 SHA1 哈希，因此只重新处理过期的
文件。`desktop.ini` 被忽略。

> **运行时禁止访问 `desktop.ini`。** 除上面预处理跳过之外，客户端在启动时（`PreStartup.cs`）会将 `IniFile.DisallowDesktopIni` 置为 `true`：任何解析或写入名为 `desktop.ini` 的文件（任意目录、不区分大小写）都会抛出 `InvalidOperationException`。这也意味着 `$Include` 或 `[INISystem] BasedOn` 的值若指向 `desktop.ini`，将以异常失败，而不是仅记录一条警告。

---

## 常量



常量是**整数**，可在动态控件属性中引用。它们在窗口初始化时由表达式 `Parser`（`ClientGUI/Parser.cs`）解析。

### 定义

常量定义在 `DTACnCNetClient.ini` 的 `[ParserConstants]` 段中（或 `DTACnCNetClient.ini` 包含的任何主题文件，例如 `GlobalThemeSettings.ini`）：

```ini
; DTACnCNetClient.ini
[ParserConstants]
MY_EXAMPLE_CONSTANT=15
```

此外，同一文件的 `[SameNameConstants]` 段定义**别名**。别名将一个常量名映射到另一个常量名，支持链式定义（`A=B`、`B=C`）；循环别名定义会在解析时被检测并拒绝：

```ini
[SameNameConstants]
ALIAS_OF_WIDTH=RESOLUTION_WIDTH
```

### 预定义系统常量

| 常量 | 值 |
|---|---|
| `RESOLUTION_WIDTH` | 游戏窗口初始化时的渲染分辨率宽度。 |
| `RESOLUTION_HEIGHT` | 游戏窗口初始化时的渲染分辨率高度。 |

### 使用方法

```ini
[MyExampleControl]
$X=MY_EXAMPLE_CONSTANT
$Width=RESOLUTION_WIDTH/2
```

> [!NOTE]
> 常量（以及表达式）**只能**用于动态控件属性（以 `$` 开头的键）。基础控件属性（如 `X=`、`Width=`）按普通值解析，不支持常量。

### 查找顺序

1. `[ParserConstants]`（规范定义优先）。
2. `[SameNameConstants]` 别名链 — 未知名先通过别名表解析，失败才报错。错误信息会提示你检查 `DTACnCNetClient.ini`（或其依赖文件）中的 `[ParserConstants]` 段。

### 算术表达式



动态属性的值按算术表达式解析，支持 `+`、`-`、`*`、`/`、括号 `( )`、常量以及下面的函数。空白字符会被忽略。

| 函数 | 说明 |
|---|---|
| `getX(ControlName)` / `getY(ControlName)` | 返回指定控件的 X/Y 坐标。 |
| `getWidth(ControlName)` / `getHeight(ControlName)` | 返回指定控件的宽/高。 |
| `getBottom(ControlName)` | 返回指定控件的 `Y + Height`（`XNAOptionsPanel` 使用其可滚动区域的底部）。 |
| `getRight(ControlName)` | 返回指定控件的 `X + Width`（`XNAOptionsPanel` 使用其可滚动区域的右侧）。 |
| `horizontalCenterOnParent()` | 将正在解析的控件在其父控件上水平居中，并返回结果 X。 |

特殊参数名：

| 参数 | 含义 |
|---|---|
| `$Self` | 正在解析动态属性的控件本身。 |
| `$ParentControl` | 正在解析控件的逻辑父控件（跳过 `XNAScrollPanel` 及其内容面板内部结构，因此解析到真正的容器，如 `XNAOptionsPanel`）。 |

表达式参数中控件的查找规则：主（窗口）控件本身 → 主控件的后代 → 祖先及其**直接**子控件（主控件的兄弟控件）。兄弟子树中的深层嵌套控件永远无法遮蔽同名的窗口级控件。

示例：

```ini
[lblHeader]
$X=horizontalCenterOnParent()
$Y=getY(btnBack)+10
$Width=getWidth(btnBack)
```

---

## 数据类型



| 类型 | 语法 / 说明 |
|---|---|
| `text` | `@` 表示换行（在控件的 `Text` 属性解析时替换，`XNAControl.cs`）。`\@` 与 `\semicolon` 转义**只**在翻译系统（`FromIniString`）中生效；**不**适用于控件 INI 文件，其中裸 `;` 始终表示注释。 |
| `color` | `R,G,B` 或 `R,G,B,A`。所有分量必须在 `0` 到 `255` 之间。示例：`255,255,255`、`255,255,255,128`。 |
| `boolean` | 按首字符解析：`t`、`y`、`1`、`a`、`e` ⇒ `true`；`n`、`f`、`0` ⇒ `false`。其他字符回退到控件的默认值。`true`/`false`、`yes`/`no`、`1`/`0` 均被接受。 |
| `integer` | `System.Int32`。 |
| `float` | `System.Single`。 |
| `N integers` / `N floats` | 对应类型的 `N` 个值，用逗号**不带空格**分隔，例如 `0,0` 或 `0.0,0.0`。 |
| `comma-separated strings` | 用逗号不带空格分隔的字符串，例如 `one,two,three`。 |
| `string:type` | 用冒号分隔的两部分；用于 `$CC` 与 `ColumnX` 等键（参见各自章节）。 |

---

## 从 INI 创建控件



### `$CC` 子控件（INItializableWindow）



控件段中任何以 `$CC` 开头的键都会创建一个子控件。值格式为 `ControlName:ControlType`：

```ini
[MyWindow]
$CC00=btnOk:XNAClientButton
$CC01=pnlContent:XNAPanel

[btnOk]
Text=OK
X=100

[pnlContent]
BackgroundTexture=content.png
```

规则：

- 子控件自己的段（以 `ControlName` 命名）随后会被递归解析，因此子控件也可以拥有自己的 `$CC` 子控件。
- `ControlType` 必须是已注册的控件类型名（参见下方的控件类型）。类型通过 `Type.Name` 查找。
- **子控件名只能包含字母、数字和下划线。** 任何其他字符都会抛出 `INIConfigException`。
- `XNAScrollPanel` 的子控件会自动挂载到它的内容面板上。
- `$CC` 子控件的 `DrawOrder` 被设置为 `-Children.Count`（负数），因此由 INI 创建的控件绘制在代码创建的控件之前。

### `$Include` 指令（INItializableWindow）



控件段可以通过 `$Include` 指令合并另一个 INI 文件中的键。键名为 `$Include` 后跟任意文本；值为被包含文件的路径。被包含的键**覆盖**段中已存在的同名键：

```ini
[MyWindow]
$Include00=SpawnGameOptions.ini

; MyWindow.ini
```

路径解析：

- 值中的 `$THEME_DIR$` 会被替换为主题专用资源路径。
- 否则路径相对于当前 INI 文件所在目录解析。

处理完成后，`$Include` 键会从段中移除。如果被包含的文件不存在，或其中没有与当前控件同名的段，则记录一条错误并继续解析。

> **可以包含任意文件。** 路径不限于 `.ini` 文件，也不限于当前 INI 所在目录：值可以使用相对路径（包括 `..`）或绝对路径，任何存在的文件都会被当作 INI 解析（与扩展名无关）。只有存在且包含与当前控件同名段的文件才会被合并；其他情况跳过并记录错误。由于 INI 文件可能来自 mod 或下载的内容，请注意：精心构造的 INI 可以用此指令读取本机其他文件——客户端不会对路径做沙箱限制。（底层 `IniFile` 解析器还支持独立的 `[$Include]` *段* 形式，会在解析时合并被包含文件的**所有**段；本文档介绍的窗口系统使用上面这种逐控件形式。）

### 额外控件



有两种机制可以添加未在宿主段中声明的控件：

1. **`[$ExtraControls]` 段（INItializableWindow）** — 以 `$CC` 开头的键按相同的 `Name:Type` 格式定义额外控件。仅当没有同名子控件存在时才创建。

```ini
[MyWindow]
; ...

[$ExtraControls]
$CC00=pnlExtra:XNAClientPanel
```

2. **`[Name]ExtraControls` 段（XNAWindowBase / XNAOptionsPanel）** — 由 `XNAWindow` 派生窗口与 `XNAOptionsPanel` 使用。键是任意的（值为 `Name:Type`）。额外控件支持递归：作为额外控件创建的控件，只要设置了 `EnabledExtraControls`，就可以通过它自己的 `[Name]ExtraControls` 段再托管额外控件。

```ini
[GameOptionsPanel]
; ...

[GameOptionsPanelExtraControls]
pnlModOptions=XNAPanel

[pnlModOptions]
EnabledExtraControls=Yes

[pnlModOptionsExtraControls]
chkModOption=SettingCheckBox
```

- `EnabledExtraControls`（boolean，`XNAWindowBase` 默认为 `false`；**`XNAOptionsPanel` 默认为 `true`**）控制控件自身是否托管额外控件。
- 当 `INItializableWindow` 作为额外控件创建时，它的 `ExternalIniFile` 会被设为宿主窗口的 INI 文件，以便从同一文件初始化。

### 控件类型



可通过 INI 创建的控件按其 `Type.Name` 注册（参见 `DXMainClient/DXGUI/GameClass.cs`）。已注册的名称如下：

`XNAControl`、`XNAButton`、`XNAInteractionButton`、`XNAClientButton`、`XNAClientCheckBox`、`XNAClientDropDown`、`XNALinkButton`、`XNAExtraPanel`、`XNACheckBox`、`XNADropDown`、`XNAClientTabControl`、`XNATabControl`、`XNALabel`、`XNALinkLabel`、`XNAClientLinkLabel`、`XNAListBox`、`XNAMultiColumnListBox`、`XNAPanel`、`XNAScrollPanel`、`XNAClientScrollPanel`、`XNAProgressBar`、`XNASuggestionTextBox`、`XNATextBox`、`XNATextBlock`、`XNATrackbar`、`XNAChatTextBox`、`ChatListBox`、`INItializableWindow`、`GameLobbyCheckBox`、`GameLobbyDropDown`、`CampaignCheckBox`、`CampaignDropDown`、`SettingCheckBox`、`SettingDropDown`、`FileSettingCheckBox`、`FileSettingDropDown`，以及单例窗口（`LoadingScreen`、`TopBar`、`OptionsWindow`、`PrivateMessagingWindow`、`PrivateMessagingPanel`、`LANLobby`、`CnCNetLobby`、`CnCNetGameLobby`、`CnCNetGameLoadingLobby`、`SkirmishLobby`、`MainMenu`、`MapPreviewBox`、`GameLaunchButton`、`PlayerExtraOptionsPanel`、`PlayerAIQuickOptionsPanel`、`PlayerNameOptionsPanel`、`CampaignTagSelector`、`GameLoadingWindow`、`GameInProgressWindow`、`StatisticsWindow`、`UpdateQueryWindow`、`ManualUpdateQueryWindow`、`UpdateWindow`、`ExtrasWindow`）。

完整清单（注册名、基类、源码位置、单例/瞬时、对应文档章节）见 [RegisteredControls.md](RegisteredControls.md)。

---

## 基础控件属性



> [!WARNING]
> 不要不修改就复制粘贴下面的代码片段 — 它们仅用于说明每个属性的用法。例如 `X`/`Y` 与 `Location` 冲突，`BackgroundTexture` 与 `SolidColorBackgroundTexture` 冲突，等等。

> [!NOTE]
> **属性顺序很重要。** 依赖控件尺寸的属性（如 `DistanceFromRightBorder`、`FillWidth`）必须写在设置该尺寸的属性（`Width`/`Height`/`Size`）**之后**。INI 键按文件中的顺序依次应用。

### [XNAControl](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNAControl.cs)



所有控件元素的基类。

```ini
[SOMECONTROL]                      ; XNAControl
X=                                 ; integer,    控件相对于其父控件的 X 坐标。
Y=                                 ; integer,    控件相对于其父控件的 Y 坐标。
Location=                          ; 2 integers, 控件的 X 与 Y 坐标。
Width=                             ; integer,    控件的宽度。
Height=                            ; integer,    控件的高度。
Size=                              ; 2 integers, 控件的宽度与高度。
Text=                              ; text,       要显示的文本（按钮、标签等）。`@` 变成换行。
Visible=true                       ; boolean,    控件默认是否可见。设置 `Visible` 会把 `Enabled` 设为相同值。
Enabled=true                       ; boolean,    控件默认是否可交互。
DistanceFromRightBorder=0          ; integer,    控件右边缘与父控件右边缘的距离。
                                   ;             必须有父控件；无父控件时静默忽略。
DistanceFromBottomBorder=0         ; integer,    控件底边缘与父控件底边缘的距离。
                                   ;             必须有父控件；无父控件时静默忽略。
FillWidth=0                        ; integer,    将宽度设为 `Parent.Width - X - value`（无父控件时用窗口的
                                   ;             渲染分辨率宽度）。
FillHeight=0                       ; integer,    将高度设为 `Parent.Height - Y - value`（无父控件时用窗口的
                                   ;             渲染分辨率高度）。
DrawOrder=0                        ; integer,    父控件子控件之间的层级顺序。用 `int.Parse` 解析；无效值抛异常。
UpdateOrder=0                      ; integer,    父控件子控件之间的更新顺序（更大的先更新）。
RemapColor=255,255,255             ; color,      应用到控件纹理的主题 remap 颜色。
ControlDrawMode=UniqueRenderTarget ; string,     只有精确值 `UniqueRenderTarget` 有效：将控件绘制到自己的
                                   ;             渲染目标上。任何其他值（包括 `Normal`）都会被忽略，控件保持
                                   ;             默认行为——绘制到与父控件相同的目标上。
```

### [XNAPanel](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNAPanel.cs)



_（继承自 [XNAControl](#xnacontrol)）_

```ini
[SOMEPANEL]                  ; XNAPanel
BorderColor=196,196,196      ; color,      边框颜色。
AlphaRate=0.01               ; float,      每 100 毫秒的透明度变化率；透明面板会以此速率变为不透明。
BackgroundTexture=           ; string,     按文件名（含扩展名）加载的纹理。如果在任何资源搜索路径中都找不到，
                             ;             则返回一个占位纹理。
SolidColorBackgroundTexture= ; color,      用拉伸的纯色纹理替换背景。
DrawBorders=true             ; boolean,    启用/禁用边框绘制。边框默认启用。
Padding=                     ; 4 integers, CSS 风格内边距 `left,top,right,bottom`：扩大控件矩形，并按 left/top
                             ;             偏移所有现有子控件。
DrawMode=Stretched           ; enum (Tiled | Centered | Stretched),
                             ;             背景纹理绘制模式（默认 Stretched）。
```

### [XNAExtraPanel](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAExtraPanel.cs)



_（继承自 [XNAPanel](#xnapanel)）_

```ini
[SOMEEXTRAPANEL]   ; XNAExtraPanel
BackgroundTexture= ; string, 与 XNAPanel 的 BackgroundTexture 相同。当面板宽度/高度为 0 时，
                   ;         自动调整为纹理尺寸。
```

### [XNATextBlock](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNATextBlock.cs)



_（继承自 [XNAPanel](#xnapanel)）_

```ini
[SOMETEXTBLOCK]       ; XNATextBlock
TextColor=196,196,196 ; color, 文本颜色。
```

### [XNAIndicator](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNAIndicator.cs)



_（继承自 [XNAControl](#xnacontrol)）_

```ini
[SOMEINDICATOR]            ; XNAIndicator
FontIndex=0                ; integer, 字体列表中加载的字体索引。默认 `0`。
HighlightColor=255,255,255 ; color,   光标悬停在指示器上方时的文本颜色。
AlphaRate=0.1              ; float,   每 100 毫秒的透明度变化率。
```

### [XNALabel](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNALabel.cs)



_（继承自 [XNAControl](#xnacontrol)）_

```ini
[SOMELABEL]            ; XNALabel
RemapColor=255,255,255 ; color,   TextColor 的别名 — `RemapColor` 键会被拦截并设置文本颜色。
TextColor=196,196,196  ; color,   文本颜色。
FontIndex=0            ; integer, 字体列表中加载的字体索引。
AnchorPoint=0.0,0.0    ; 2 floats, 文本起始绘制点。
TextShadowDistance=1.0 ; float,   文本与其阴影之间的距离（默认 1.0）。
TextAnchor=            ; enum (NONE | LEFT | RIGHT | HORIZONTAL_CENTER | TOP | BOTTOM | VERTICAL_CENTER | CENTER),
                       ;          标签绘制框内的文本锚点。`CENTER` = HORIZONTAL_CENTER | VERTICAL_CENTER。
```

### [XNAButton](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNAButton.cs)



_（继承自 [XNAControl](#xnacontrol)）_

```ini
[SOMEBUTTON]               ; XNAButton
TextColorIdle=255,255,255  ; color,  光标不在按钮上方时的文本颜色。
TextColorHover=255,255,255 ; color,  光标在按钮上方时的文本颜色。
HoverSoundEffect=          ; string, 悬停时播放的音效文件。
ClickSoundEffect=          ; string, 点击时播放的音效文件。
AdaptiveText=true          ; boolean, 客户端是否调整文本起始位置以填满所有空闲空间。默认 `true`。
AlphaRate=0.01             ; float,  每 100 毫秒的透明度变化率。
FontIndex=0                ; integer, 字体列表中加载的字体索引。
IdleTexture=               ; string,  空闲状态纹理文件名。纹理加载成功后，按钮的 ClientRectangle 会被调整为
                           ;          纹理尺寸。
HoverTexture=              ; string,  悬停状态纹理文件名。
TextShadowDistance=1.0     ; float,   文本与其阴影之间的距离（默认 1.0）。
```

### [XNAProgressBar](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNAProgressBar.cs)



_（继承自 [XNAPanel](#xnapanel)）_

`XNAProgressBar` 没有定义任何 INI 专属属性；它只使用继承的面板/基础属性。

### [XNALinkLabel](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNALinkLabel.cs)



_（继承自 [XNALabel](#xnalabel)）_

```ini
[SOMELINKLABEL]     ; XNALinkLabel
IdleColor=          ; color,  光标不在标签上方时的文本颜色（默认：主题文本颜色）。
HoverColor=         ; color,  光标在标签上方时的文本颜色（默认：主题备用颜色）。
DrawUnderline=true  ; boolean, 在文本下方绘制下划线。默认 `true`。
```

### [XNACheckBox](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNACheckBox.cs)



_（继承自 [XNAControl](#xnacontrol)）_

```ini
[SOMECHECKBOX]             ; XNACheckBox
FontIndex=0                ; integer, 字体列表中加载的字体索引。
IdleColor=196,196,196      ; color,   光标不在复选框上方时的文本颜色。
HighlightColor=255,255,255 ; color,   光标在复选框上方时的文本颜色。
AlphaRate=0.1              ; float,   每 100 毫秒的透明度变化率。
AllowChecking=true         ; boolean, 允许用户勾选/取消勾选复选框。
Checked=true               ; boolean, 默认勾选状态。
TextPadding=5              ; integer, 复选框与其文本之间的水平距离。默认 `5`。
CheckedTexture=            ; string,  勾选状态的复选框纹理。默认加载 `checkBoxChecked.png`。
ClearTexture=              ; string,  未勾选状态的复选框纹理。默认加载 `checkBoxClear.png`。
DisabledCheckedTexture=    ; string,  禁用且勾选状态的复选框纹理。默认加载 `checkBoxCheckedD.png`。
DisabledClearTexture=      ; string,  禁用且未勾选状态的复选框纹理。默认加载 `checkBoxClearD.png`。
```

> [!NOTE]
> 未显式设置 `Height` 时，复选框高度默认为默认勾选纹理（`checkBoxChecked.png`）的高度，以便布局初始化。

### [XNADropDown](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNADropDown.cs)



_（继承自 [XNAControl](#xnacontrol)）_

```ini
[SOMEDROPDOWN]                  ; XNADropDown
OpenUp=false                    ; boolean, 定义下拉框是否向上展开。默认 `false`。
DropDownTexture=                ; string,  下拉框关闭时使用的纹理。
DropDownOpenTexture=            ; string,  下拉框打开时使用的纹理。
ItemHeight=                     ; integer, 每个选项的像素高度。默认为主题值
                                ;          （UISettings.DropDownDefaultItemHeight）或选项文本高度 + 1。
ClickSoundEffect=               ; string,  打开下拉框时播放的音效文件。
FontIndex=0                     ; integer, 字体列表中加载的字体索引。
BorderColor=196,196,196         ; color,   打开状态下拉框的边框颜色。
FocusColor=64,64,64             ; color,   光标所在选项的背景颜色。
BackColor=0,0,0                 ; color,   打开状态下拉框的背景颜色。
DisabledItemColor=169,169,169   ; color,   禁用选项的文本颜色。
ShowEllipsisOnOverflow=false    ; boolean, 为超出下拉框的选项文本追加省略号。默认 `false`。
EnableScrollBar=true            ; boolean, 当选项列表长于下拉框时显示滚动条。默认 `true`。
ScrollBarWidth=12               ; integer, 滚动条的像素宽度。默认 `12`。
ScrollBarThumbColor=            ; color,   滚动条滑块颜色（默认：主题值）。
ScrollBarTrackColor=            ; color,   滚动条轨道颜色（默认：主题值）。
ScrollBarBorderColor=           ; color,   滚动条边框颜色（默认：主题值）。
ScrollBarThumbPadding=2         ; integer, 滑块与滚动条边框之间的内边距。默认 `2`。
ScrollStep=3                    ; integer, 每次滚动步进的像素数。默认 `3`。
MaxVisibleItems=5               ; integer, 出现滚动条前可见的选项数量。默认 `5`。
OptionX=                        ; string,  添加一个给定文本的选项。`X` 是任意文本，例如 `Option_FirstOption`。
; Option_FirstOption=1
; Option_SecondOption=two
; Option_ThirdOption=33333
```

### [XNATabControl](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNATabControl.cs)



_（继承自 [XNAControl](#xnacontrol)）_

```ini
[SOMETABCONTROL]              ; XNATabControl
RemapColor=255,255,255        ; color,   标签文本颜色（TextColor 的别名）。
TextColor=255,255,255         ; color,   标签文本颜色。
TextColorDisabled=169,169,169 ; color,   禁用标签的文本颜色。
DisabledTabIndexN=false       ; boolean, 禁用索引为 `N` 的标签（`N` 必须是数字）。如果当前选中的标签
                              ;          被禁用，选择会移动到下一个可选的标签。
RemoveTabIndexN=false         ; boolean, 移除索引为 `N` 的标签（`N` 必须是有效的标签索引）。值为 `false`
                              ;          时不执行移除。
SetTabCount=3                 ; integer, 创建/移除占位标签，使控件恰好有 `N` 个标签。
TabDirection=Horizontal       ; enum (Horizontal | Vertical), 标签布局方向。默认 `Horizontal`。
ClickSoundEffect=             ; string,  标签的默认点击音效（单个标签的音效会覆盖它）。
IdleTexture=                  ; string,  标签的默认空闲纹理。
ClickTexture=                 ; string,  标签的默认按下纹理（别名：PressedTexture）。
PressedTexture=               ; string,  ClickTexture 的别名。
FontIndex=0                   ; integer, 默认标签字体索引。
TabText=                      ; text,    没有单独文本的标签使用的默认文本。
; DisabledTabIndex0=true
; RemoveTabIndex0=true
```

每个标签的属性使用点分隔形式 `Tab{N}.{Property}`（如果索引不存在，标签会被按需创建）：

```ini
[SOMETABCONTROL]
Tab0.Text=First Tab
Tab0.IdleTexture=tab0idle.png
Tab0.ClickTexture=tab0click.png
Tab0.FontIndex=1
Tab0.ClickSoundEffect=tabclick.wav
Tab0.Selectable=true
Tab1.Text=Second Tab
```

支持的逐标签属性：`ClickSoundEffect`、`IdleTexture`、`ClickTexture`/`PressedTexture`、`FontIndex`、`Text`/`TabText`、`Selectable`（boolean，默认 `true`）。

INI 定义的标签控件在没有显式选中项时，默认选中第一个可选标签（把靠前的标签设为 `TabN.Selectable=false` 可跳过它）。

标签文本可以通过翻译系统本地化（仅 `XNAClientTabControl` 支持）：默认文本使用 `INI:Controls:<父控件名>:<控件名>:TabText`，单个标签使用 `INI:Controls:<父控件名>:<控件名>:Tab{N}.Text`（也接受 `Tab{N}.TabText`）。详见[翻译](Translation.md)。

### [XNATextBox](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNATextBox.cs)



_（继承自 [XNAControl](#xnacontrol)）_

```ini
[SOMETEXTBOX]                ; XNATextBox
MaximumTextLength=2147483647 ; integer, 最大输入长度（字符数）（默认为 int.MaxValue）。
```

### [XNASuggestionTextBox](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNASuggestionTextBox.cs)



_（继承自 [XNATextBox](#xnatextbox)）_

```ini
[SOMESUGGESTIONTEXTBOX] ; XNASuggestionTextBox
Suggestion=             ; string, 文本框为空时显示的背景提示文本。
```

### [XNAListBox](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNAListBox.cs)



_（继承自 [XNAPanel](#xnapanel)）_

```ini
[SOMELISTBOX]                   ; XNAListBox
EnableScrollbar=true            ; boolean, 显示内置滚动条。默认 `true`。
DrawSelectionUnderScrollbar=false ; boolean, 在滚动条区域下方绘制选中项的高亮。默认 `false`。
AllowMultiLineItems=true        ; boolean, 为 `false` 时长选项只显示第一行。仅影响新添加的选项。
AllowRightClickUnselect=true    ; boolean, 允许右键取消选中当前选中项。默认 `true`。
FontIndex=0                     ; integer, 字体列表中加载的字体索引。
LineHeight=                     ; integer, 单个选项行的像素高度（最小 1）。
TextBorderDistance=3            ; integer, 选项文本与列表框边框之间的水平距离。默认 `3`。
```

### [XNAMultiColumnListBox](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNAMultiColumnListBox.cs)



_（继承自 [XNAPanel](#xnapanel)）_

```ini
[SOMEMULTICOLUMNLISTBOX]         ; XNAMultiColumnListBox
FontIndex=0                      ; integer,        字体列表中加载的字体索引。
LineHeight=                      ; integer,        单个选项行的像素高度（最小 1）。
HeaderHeight=                    ; integer,        每个列标题的像素高度，标题文本会居中显示。
                                 ;                 默认取最高的列标题高度。
DrawSelectionUnderScrollbar=yes  ; boolean,        在滚动条区域下方绘制最后一列选中项的高亮。
ColumnWidthN=                    ; integer,        索引为 `N` 的列的像素宽度（N 从 0 开始）。
ColumnX=                         ; HeaderText:Width, 定义一列；`X` 是任意文本。值为 `HeaderText` + `:` + 宽度，
                                 ;                 例如 `Column0=Player:100`（分隔符是冒号，不是逗号）。
ListBoxYAttribute:Attrname=Value ; string,         旨在为内部单列列表框 `Y` 设置属性 `Attrname`
                                 ;                 （例如 `ListBox0Attribute:LineHeight=20`）。`Attrname`
                                 ;                 由 XNAListBox 解析。[已知问题] 当前的前缀检查比较了错误的
                                 ;                 子串（`"Attribute:"` 对 `":Attribute"`）且永不匹配，因此
                                 ;                 该键当前不可用。
```

### [XNATrackbar](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNATrackbar.cs)



_（继承自 [XNAPanel](#xnapanel)）_

```ini
[SOMETRACKBAR] ; XNATrackbar
MinValue=0     ; integer, 最小值。
MaxValue=10    ; integer, 最大值。
Value=0        ; integer, 默认值。
ClickSound=    ; string,  点击轨道条时播放的音效文件。
```

### [XNAScrollPanel](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNAScrollPanel.cs)



_（继承自 [XNAPanel](#xnapanel)）_

```ini
[SOMESCROLLPANEL]       ; XNAScrollPanel
AllowKeyboardInput=true ; boolean, 允许使用方向键滚动。默认 `true`。
AllowMouseWheelScroll=true ; boolean, 允许使用鼠标滚轮滚动面板。默认 `true`。滚轮落在下拉框上时
                        ;          （含右键进入的输入框编辑模式），面板让出滚轮事件，由下拉框自己处理
                        ;          （含数字输入框的滚轮改值）；设为 `false` 则面板完全不用滚轮。
AllowScroll=true,true   ; 2 booleans, 允许在 X 和 Y 轴上滚动（`X,Y`）。
AllowScrollX=true       ; boolean, 允许水平滚动。默认 `true`。
AllowScrollY=true       ; boolean, 允许垂直滚动。默认 `true`。
ScrollStep=             ; integer, 每次滚动的像素距离。
OverscrollMargin=0,0    ; 2 integers, 内容在 X 和 Y 方向上可以超出面板边界的距离。
OverscrollMarginX=0     ; integer, 水平方向的可越界边距。
OverscrollMarginY=0     ; integer, 垂直方向的可越界边距。
DrawBorders=true        ; boolean, 启用/禁用边框绘制。
; 该控件会故意忽略 Padding。
```

键盘焦点在文本框上时（含下拉框右键进入的输入框编辑模式），方向键归文本框使用（移动光标、调整整数值），面板既不滚动也不抢占焦点。

在 `INItializableWindow`（`$CC` 子控件或额外控件）中请使用复合控件 `XNAClientScrollPanel`：它把内容面板与滚动条作为子控件注册，避免它们被初始化两次；其余 INI 键与 `XNAScrollPanel` 相同。

### [XNAContextMenu](https://github.com/Rampastring/Rampastring.XNAUI/blob/master/XNAControls/XNAContextMenu.cs)



_（继承自 [XNAPanel](#xnapanel)）_

```ini
[SOMECONTEXTMENU]        ; XNAContextMenu
ItemHeight=              ; integer, 每个选项的像素高度。默认为主题值
                         ;          （UISettings.ContextMenuDefaultItemHeight）或选项文本高度 + 1。
FontIndex=0              ; integer, 选项文本的字体索引。
HintFontIndex=0          ; integer, 选项提示文本的字体索引。
TextHorizontalPadding=1  ; integer, 选项内部的水平文本内边距。
TextVerticalPadding=1    ; integer, 选项内部的垂直文本内边距。
```

### XNAClientTabControl

_（继承自 [XNATabControl](#xnatabcontrol)）_ — `XNAClientTabControl`（ClientGUI）增加了标签文本的本地化；它没有额外的 INI 键。

其 `AddTab(text, width)` 辅助方法按请求宽度解析标签贴图：先查找 `{width}pxtab.png`/`{width}pxtab_c.png`，再回退到 `{width}pxbtn.png`/`{width}pxbtn_c.png`。使用其他宽度时，主题（或 `Resources`）中必须提供对应贴图，否则缺失的贴图会被替换为粉色占位方块。随附的默认主题包含 `78` 与 `133` 像素的标签贴图，以及 `75`、`92`、`121`、`133`、`160` 像素的按钮贴图。

### XNAPasswordBox / XNATimerControl

这些控件没有定义任何 INI 专属属性（它们继承各自基控件的属性）。

---

## 客户端控件属性



客户端控件（`ClientGUI/`）在上述 XNAUI 控件的基础上增加客户端专属属性。

### [XNAClientButton](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAClientButton.cs)



_（继承自 [XNAButton](#xnabutton)）_

```ini
[SOMECLIENTBUTTON] ; XNAClientButton
MatchTextureSize=  ; boolean, 将按钮的宽度和高度设置为与纹理尺寸一致。
ToolTip=           ; text,    悬停按钮时显示的提示文本。
```

### [XNAClientToggleButton](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAClientToggleButton.cs)



_（继承自 [XNAButton](#xnabutton)）_

```ini
[SOMECLIENTTOGGLEBUTTON] ; XNAClientToggleButton
CheckedTexture=          ; string, 切换按钮被勾选时显示的纹理。
UncheckedTexture=        ; string, 切换按钮未被勾选时显示的纹理。
CheckedHoverTexture=     ; string, 可选，勾选状态下光标悬停时的纹理。
UncheckedHoverTexture=   ; string, 可选，未勾选状态下光标悬停时的纹理。
ToolTip=                 ; text,   提示文本。
```

### [XNALinkButton](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNALinkButton.cs)



_（继承自 [XNAClientButton](#xnaclientbutton)）_

```ini
[SOMELINKBUTTON] ; XNALinkButton
URL=             ; string, 点击时由操作系统 Shell 打开的 URL（Windows，以及未设置 UnixURL 的其他系统）。
UnixURL=         ; string, Unix 类系统上打开的 URL（覆盖 URL）。
Arguments=       ; string, 传给 Shell 的参数，以空格分隔。
```

### [XNAClientLinkLabel](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAClientLinkLabel.cs)



_（继承自 [XNALinkLabel](#xnalinklabel)）_

```ini
[SOMECLIENTLINKLABEL] ; XNAClientLinkLabel
ToolTip=              ; text,   提示文本。
URL=                  ; string, 点击时由操作系统 Shell 打开的 URL。
UnixURL=              ; string, Unix 类系统上打开的 URL（覆盖 URL）。
HoverSoundEffect=     ; string, 光标进入标签时播放的音效文件。
ClickSoundEffect=     ; string, 点击标签时播放的音效文件。
```

### [XNAClientCheckBox](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAClientCheckBox.cs)



_（继承自 [XNACheckBox](#xnacheckbox)）_

```ini
[SOMECLIENTCHECKBOX] ; XNAClientCheckBox
ToolTip=             ; text, 提示文本。
```

### [XNAClientDropDown](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAClientDropDown.cs)



_（继承自 [XNADropDown](#xnadropdown)）_

```ini
[SOMECLIENTDROPDOWN] ; XNAClientDropDown
ToolTip=            ; text, 提示文本。下拉框打开时提示被抑制。
```

### [XNAClientColorDropDown](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAClientColorDropDown.cs)



_（继承自 [XNAClientDropDown](#xnaclientdropdown)）_

```ini
[SOMECOLORDROPDOWN] ; XNAClientColorDropDown
ItemsDrawMode=TextAndIcon         ; enum (Text | Icon | TextAndIcon),
                                  ;         用于渲染选项的纹理与文本组合方式。默认 TextAndIcon。
RandomColorTexture=randomicon.png ; string,  随机颜色选项（选项 0）的纹理。
DisabledItemTexture=              ; string,  禁用选项的纹理；默认由 DisabledItemColor 生成纹理。
ColorTextureHeight=               ; int,     颜色图标的像素高度。
ColorTextureWidth=                ; int,     颜色图标的像素宽度。
```

### [XNAClientPreferredItemDropDown](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAClientPreferredItemDropDown.cs)



_（继承自 [XNAClientDropDown](#xnaclientdropdown)）_

```ini
[SOMEPREFERREDITEMDROPDOWN] ; XNAClientPreferredItemDropDown
PreferredItemLabel=         ; string, 追加到首选选项文本后的标签。
```

### [XNAInteractionButton](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAInteractionButton.cs)



_（继承自 [XNAClientButton](#xnaclientbutton)）_

与本地文件系统上的文件和进程交互的按钮。

```ini
[SOMEINTERACTIONBUTTON]               ; XNAInteractionButton
OpenFiles=                            ; 逗号/分号分隔的字符串，点击时用操作系统 Shell 打开的文件列表。
ExitProcess=                          ; 逗号/分号分隔的字符串，点击时终止的进程名列表。
TargetSuffixes=                       ; 逗号/分号分隔的字符串，OpenFiles 允许的文件扩展名
                                      ;          （也可写作 TargetSuffixs，两种拼写等价）；
                                      ;         缺少的前导点会自动补上。
                                      ;         默认为 `.exe,.bat,.txt,.ini,.log`。
OpenDisableButtonTime=0               ; integer, 打开文件后按钮保持禁用的秒数。默认 `0`。
ExitDisableButtonTime=0               ; integer, 退出进程后按钮保持禁用的秒数。默认 `0`。
ProcessExists.AllowedButtonChecks=    ; 逗号分隔的字符串，仅当这些进程至少有一个在运行时按钮才可用。
ProcessExists.DisableButtonChecks=    ; 逗号分隔的字符串，只要这些进程至少有一个在运行按钮就被禁用。
TextColorDisabled=                    ; color,   按钮禁用状态的文本颜色。
```

### [XNAOptionsPanel](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAOptionsPanel.cs)



_（继承自 [XNAScrollPanel](#xnascrollpanel)）_

```ini
[SOMEOPTIONSPANEL]  ; XNAOptionsPanel
EnableScrolling=true ; boolean, 为 `false` 时移除内部滚动容器，子控件直接托管在面板上。
```

`XNAOptionsPanel` 默认解析 `[Name]ExtraControls`，并将 INI 属性处理转发给其可滚动内容中的控件，因此 XNAOptionsPanel 控件下列出的 `Setting*` 控件可以声明为 `$CC` 子控件或额外控件。

---

## 动态控件属性与表达式



动态控件属性**可以**使用常量与算术表达式。任何使用 INItializable 或表达式启用模型的窗口中的控件都可以使用它们（参见INI 文件的解析方式）。

```ini
$X=10            ; integer, 控件的 X 坐标。值按表达式解析。
$Y=20            ; integer, 控件的 Y 坐标。
$Width=50        ; integer, 控件的宽度。
$Height=10       ; integer, 控件的高度。
$TextAnchor=LEFT ; enum (NONE | LEFT | RIGHT | HORIZONTAL_CENTER | TOP | BOTTOM | VERTICAL_CENTER),
                 ;         XNALabel 绘制框的文本锚点。
$AnchorPoint=0,0 ; 2 expressions, XNALabel 的文本起始绘制点。每个分量都按表达式解析。
$LeftClickAction=Disable ; 左键点击时执行的动作。唯一支持的动作是 `Disable`，它会禁用并隐藏控件。
$OverscrollMargin=0,0   ; 2 expressions, 滚动面板内容在 X/Y 方向允许超出边界的距离（仅 INItializableWindow）。
$OverscrollMarginX=0    ; expression, 水平越界边距（仅 INItializableWindow）。
$OverscrollMarginY=0    ; expression, 垂直越界边距（仅 INItializableWindow）。
```

带常量的示例：

```ini
[lblExample]
$X=MY_X_CONSTANT
$Y=MY_Y_CONSTANT
$Width=MY_WIDTH_CONSTANT
$Height=MY_HEIGHT_CONSTANT
```

> [!IMPORTANT]
> `$` 属性与普通对应属性的交互方式取决于窗口模型：
> - **XNAWindowBase 模型**（例如 `XNAWindow`、`XNAOptionsPanel`）：表达式处理在基础属性处理**之后再次运行**，因此 `$X`/`$Y`/`$Width`/`$Height` 总是胜过 `X=`/`Y=`/`Width=`/`Height=`。
> - **INItializableWindow 模型**：键按它们在 INI 文件中出现的顺序应用，因此同一属性的最后一次出现生效。
>
> `$OverscrollMargin` / `$OverscrollMarginX` / `$OverscrollMarginY` 只由 INItializableWindow 模型解析，值按表达式计算。普通（非 `$`）的 `OverscrollMargin*` 键在两种模型中都能直接使用，但只接受整数。

---

## 晚期属性（控件联动）



晚期属性在整棵控件树创建完成后将控件彼此关联，因此控件可以引用 INI 文件中**定义在其之后**的控件。它们由 `ClientGUI/INIControlLinkHelper.cs` 处理，适用于 `INItializableWindow` 与所有 `XNAWindowBase` 派生窗口。

### 按钮与复选框 — `$Toggles` / `$Opens` / `$Exits`



```ini
[btnToggle]        ; XNAButton / XNACheckBox
$Toggles=pnlExtra,btnSecondary   ; 逗号分隔的控件名。
$Opens=pnlDetail                 ; 逗号分隔的控件名，状态激活期间显示（Visible+Enabled）。
$Exits=pnlHint                   ; 逗号分隔的控件名，状态激活期间隐藏。
```

行为：

- **复选框**：复选框状态变化时触发 `CheckedChanged`。`$Toggles` 翻转每个列出控件的 `Visible`/`Enabled`；勾选时 `$Opens` 显示列出的控件、`$Exits` 隐藏列出的控件（反之亦然）。初始状态由复选框的初始 `Checked` 值应用。
- **按钮**：每次点击时 `$Toggles` 翻转 `Visible`/`Enabled`；点击时 `$Opens` 显示、`$Exits` 隐藏。
- 查找在控件所在的窗口/面板内递归进行，因此窗口内任何位置定义的目标都能被找到。

### 标签页控件 — `$ToggleN` / `$OpenN` / `$ExitN`



```ini
[tabOptions]         ; XNATabControl
$Toggle0=pnlTab0     ; 仅当选中的是标签 0 时可见/可用。
$Toggle1=pnlTab1
$Open0=pnlCommon     ; 选中的是标签 0 时强制可见。
$Exit0=pnlLegacy     ; 选中的是标签 0 时强制隐藏。
; 简单顺序形式（索引 0、1、2、...）：
$Toggles=pnlTab0,pnlTab1,pnlTab2
```

当选中标签变化时，所有映射的控件都会被更新：只有列在当前选中标签（`$ToggleN`/`$OpenN`）下的控件可见/可用，列在 `$ExitN` 中的控件对该标签额外隐藏。

### 下拉框 — `$ToggleN` / `$OpenN` / `$ExitN`



同样的机制适用于 `XNADropDown`，只是使用选中选项的索引而不是标签索引：

```ini
[ddMode]             ; XNADropDown
$Toggle0=pnlMode0
$Toggle1=pnlMode1
$Toggles=pnlMode0,pnlMode1
```

### 文本框 — `NextControl` / `PreviousControl`



```ini
[tbUsername]   ; XNATextBox
NextControl=tbPassword

[tbPassword]
PreviousControl=tbUsername
NextControl=btnLogin
```

按 `Tab` 将焦点移到 `NextControl`；按 `Shift+Tab` 将焦点移到 `PreviousControl`。

---

## 特殊控件



有些控件只在特定条件下可用。

### [CoopBriefingBox](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Multiplayer/GameLobby/CoopBriefingBox.cs)



_（继承自 [XNAPanel](#xnapanel)）_ — 游戏大厅的联合作战任务简报面板。

```ini
; GameLobbyBase.ini
[MapPreviewBox_CoopBriefingBox]
FontIndex=0 ; integer, 字体列表中加载的字体索引。
```

### MapPreviewBox

游戏大厅的地图预览框。其段定义在 `GameLobbyBase.ini` 中。

```ini
[MapPreviewBox]
CornerButtonLayout=Row ; enum (Row | Column), 右上角收藏与额外图标切换按钮的排列方式。
                       ; 默认 `Row`。
```

### GameLobbyBase 控件



以下控件只能作为 `GameLobbyBase` 及其派生控件的子控件使用。

此外，大厅窗口本身（`[GameLobbyBase]` / `[SkirmishLobby]` / `[MultiplayerGameLobby]` / `[CnCNetGameLobby]` 段，
它们通过 `[INISystem] BasedOn` 链到 `GameLobbyBase.ini`）支持以下布局键——直接从窗口自身 INI 段用
`ConfigIni.GetIntValue` 读取（并非控件属性解析器）：

```ini
[LOBBY_WINDOW]                 ; GameLobbyBase
PlayerOptionLocationX=25       ; integer, 玩家选项控件的 X 坐标。
PlayerOptionLocationY=24       ; integer, 玩家选项控件的 Y 坐标。
PlayerOptionVerticalMargin=    ; integer, 玩家选项行之间的垂直间距。
PlayerOptionHorizontalMargin=  ; integer, 玩家选项控件之间的水平间距。
PlayerOptionCaptionLocationY=6 ; integer, 选项标题的 Y 坐标。
PlayerNameWidth=136            ; integer, 玩家名称控件的宽度。
SideWidth=91                   ; integer, 阵营选择器的宽度。
ColorWidth=79                  ; integer, 颜色选择器的宽度。
StartWidth=49                  ; integer, 起始位置选择器的宽度。
TeamWidth=46                   ; integer, 队伍选择器的宽度。
PlayerStatusIndicatorX=3       ; integer, 玩家状态指示器的 X 偏移（`[MultiplayerGameLobby]`）。
PlayerStatusIndicatorY=0       ; integer, 玩家状态指示器的 Y 偏移（`[MultiplayerGameLobby]`）。
```

#### 难度下拉框（可选）

```ini
; GameLobbyBase.ini
[ddDifficulty] ; XNAClientDropDown
; 项目由客户端自动填充为本地化的 Easy/Medium/Hard，请不要在 INI 中添加项目。
[lblDifficulty] ; XNALabel
; 可选的文本标签，仅在启用难度下拉框时使用正常文本颜色。
```

仅当当前游戏模式在 `MPMaps.ini` 中设置 `UseDifficultyDropDown=true` 且 `ddDifficulty` 存在时才可用；完整行为与 `CoopDifficultyINIPaths` 见 [MPMaps.ini](#mpmapsini) 的“联合作战难度下拉框”。

#### [GameSessionCheckBox](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Generic/GameSessionCheckBox.cs)



_（继承自 [XNAClientCheckBox](#xnaclientcheckbox)）_

用于游戏大厅的游戏选项复选框。支持向 CnCNet 大厅广播游戏选项，并在游戏列表与过滤器中显示。

```ini
[SOMEGAMESESSIONCHECKBOX]                  ; GameSessionCheckBox
OptionName=                                ; string,  该选项的显示名称（用于游戏信息面板）。
SpawnIniOption=                            ; string,  复选框状态变化时写入的 spawn INI 选项。支持带索引的
                                           ;          变体 `SpawnIniOption0`、`SpawnIniOption1`、...
SpawnIniProject=Settings                   ; string,  选项写入的 spawn INI 段。默认 `Settings`。支持带索引的
                                           ;          变体 `SpawnIniProjectN`。
EnabledSpawnIniValue=True                  ; string,  勾选时写入的 spawn INI 值。默认为 `True`。支持带索引的
                                           ;          变体 `EnabledSpawnIniValueN`。
DisabledSpawnIniValue=False                ; string,  未勾选时写入的 spawn INI 值。默认为 `False`。支持带索引的
                                           ;          变体 `DisabledSpawnIniValueN`。
CustomIniPath=                             ; string,  地图专属设置的自定义 INI 路径（支持带索引的变体）。
MapCodeModePath=                           ; string,  `CustomIniPath`/`CustomIniPathN` 的基础目录前缀。配置后
                                           ;          实际路径 = `MapCodeModePath + "/" + CustomIniPath`（个别项
                                           ;          可用 `../` 前缀跳出基础目录）。默认为空（不拼接，路径即
                                           ;          完整相对路径，兼容旧写法）。
SpawnWriteCustom=false                     ; boolean, 将选项写入地图 INI（spawnmap.ini）而不是 spawn.ini。
                                           ;          支持带索引的变体 `SpawnWriteCustomN`。
CustomWriteSpawn=false                     ; boolean, SpawnWriteCustom 的反义（为兼容保留）。支持带索引的
                                           ;          变体 `CustomWriteSpawnN`。
SpawnIniValueCheck=false                   ; boolean, 为 `true` 时空值不会写入 spawn.ini。支持带索引的
                                           ;          变体 `SpawnIniValueCheckN`。
Reversed=false                             ; boolean, 反转复选框行为。
Checked=false                              ; boolean, 初始勾选状态。
MapScoringMode=Irrelevant                  ; enum (Irrelevant | DenyWhenChecked | DenyWhenUnchecked),
                                           ;          控制该设置是否影响地图评分。
BroadcastToLobby=false                     ; boolean, 将该复选框包含在发送到 CnCNet 大厅的 GAME 广播中。
ShowInGameList=false                       ; boolean, 在游戏列表中显示图标/文本。
ShowInGameListOnRight=false                ; boolean, 在游戏列表的右侧显示图标。仅当 `ShowInGameList`
                                           ;          为 `true` 时生效。
ShowInGameInformationPanel=false           ; boolean, 在游戏信息面板中显示图标/文本。
ShowInGameInformationPanelAsIconOnly=false ; boolean, 在游戏信息面板中只显示图标。仅当
                                           ;          `ShowInGameInformationPanel` 为 `true` 时生效。
ShowIconInGameLobby=false                  ; boolean, 在游戏大厅控件中显示图标。
ShowInFilters=false                        ; boolean, 在过滤器面板中显示该设置。
EnabledIcon=                               ; string,  设置启用时图标的纹理名。
DisabledIcon=                              ; string,  设置禁用时图标的纹理名。
SortOrder=0                                ; integer, 游戏信息面板与游戏列表中图标的显示顺序。
                                           ;          值越小越靠前。
ParentControlName=                         ; string,  父控件名（单一父形式）。父控件可为 CheckBox 或 DropDown。
ParentControlName=chkA,chkB                ; 逗号分隔的父控件名列表：全部成员归入组 0（组内按 All 方向求值）。
                                           ;          注意：这是"一个组、多个成员"，与 Name0=chkA + Name1=chkB
                                           ;          （两个独立组、组间 AND）语义不同。
ParentControlNameN=                        ; string,  索引形式（组）：索引 `N`（N = 0、1、2、...）定义一个独立的
                                           ;          父控件组。值支持逗号列表，每一项是组 `N` 的一个成员
                                           ;          （`ParentControlName0=chkA,chkB` = 组 0 含 chkA、chkB 两个成员）。
                                           ;          组间索引互不重叠，组内展开不占用其它组的索引。
ParentControlRequiredValue=True            ; boolean/string, 父控件需满足的状态。CheckBox 父：`True`/`False`
                                           ;          （默认 `True`）。DropDown 父：整数（SelectedIndex == N）或项
                                           ;          Tag 字符串（非整数按项 Tag 匹配；未配置默认要求索引 0）。
                                           ;          需要 Tag/Text/区间等更丰富匹配时，改用下方 DropDown 专用
                                           ;          键族（ParentDropDownMode/Value/Compare），两者互不干扰。
                                           ;          逗号列表按索引映射（单个值复制给全部；最后一个值
                                           ;          补齐缺失项）；也可使用带索引的键 `ParentControlRequiredValueN`
                                           ;          （作用于组 `N` 的全部成员，键序无关）。
ParentDropDownMode=Index                   ; enum (Index | Tag | Text), DropDown 父专用：比较模式。`Index`
                                           ;          （默认）按 `SelectedIndex`（槽位索引）数值比较；`Tag` 按选中项
                                           ;          的 Tag（值语义：Tag 可解析为整数时按数值比较、支持全部比较
                                           ;          方式，否则字符串 == / !=；父启用右键自定义输入时自定义槽位
                                           ;          取玩家输入的值）；`Text` 按选中项显示文本（仅 == / !=）。
                                           ;          也可用带索引的键 `ParentDropDownModeN` 作用于组 `N`。
ParentDropDownValue=                       ; string,  DropDown 父专用：比较目标值（按 ParentDropDownMode 解释）。
                                           ;          本键对某组配置后，该组的 DropDown 父控件改用
                                           ;          Mode/Value/Compare 三键判定（优先于 RequiredValue）。
                                           ;          也可用带索引的键 `ParentDropDownValueN`。
ParentDropDownCompare="=="                   ; enum (== | != | > | >= | < | <= | *), DropDown 父专用：比较方式
                                           ;          （默认 `==`）。`*` = 任意选择即满足；区间比较在 `Index` 与
                                           ;          `Tag`（Tag 可解析为整数）模式可用，`Text` 模式视为不满足；
                                           ;          非法取值视为不满足。
                                           ;          英文单词 Equals/NotEquals/Greater/GreaterOrEqual/Less/
                                           ;          LessOrEqual/Any 保留为兼容别名。也可用带索引的键
                                           ;          `ParentDropDownCompareN`。
ParentControlLockedValue=False             ; string,  本控件被父依赖禁用时显示的状态。CheckBox 子项：勾选状态
                                           ;          （默认 `False`）；DropDown 子项：整数索引或项 Tag（锁定时
                                           ;          切换到该项；Tag 未匹配时按索引 0 处理；未配置则保持当前选择）。
ParentControlMatchMode=All                 ; enum (All | Any), All（默认）= 全部父控件都不满足各自 Required 时
                                           ;          禁用（任一满足即可编辑）；Any = 任一父控件不满足即禁用
                                           ;          （全部满足才可编辑）。单父控件时两种模式等价。全局默认值，
                                           ;          可被 ParentControlMatchModeN 按组覆盖。
ParentControlMatchModeN=All                ; enum (All | Any), 索引形式：为索引 `N` 的 Name 键所定义的整组父控件
                                           ;          单独指定匹配方向（"各管各的"）。多组并存时组间为 AND：
                                           ;          任一组不满足 → 本控件禁用；全部组满足 → 可编辑。
ParentCheckBoxTexture=checkedTex,uncheckedTex ; string, 仅 CheckBox 子项："选中纹理,未选中纹理" 纹理对（或单一
                                           ;          纹理同时用于两种状态），在本复选框被父依赖禁用时显示。
                                           ;          也可使用带索引的键 `ParentCheckBoxTextureN`。DropDown 子项
                                           ;          的禁用视觉由控件自动处理（隐藏下拉箭头并置灰），无纹理键。
```

父依赖语义：

- **按组求值，组间 AND（"各管各的"）**：每个 `ParentControlNameN`（含逗号展开）定义一个组；每组按该组的匹配方向独立求值，**任一组不满足 → 本控件禁用**，全部组满足 → 可编辑。
- **组内方向**：`All`（默认）= 组内任一父控件满足即该组满足；`Any` = 组内全部父控件满足该组才满足。单父组两种方向等价。组方向默认取全局 `ParentControlMatchMode`，可用 `ParentControlMatchModeN` 按组覆盖。
- **约束判定**：CheckBox 父控件 `RequiredValue=True` 表示父勾选为"满足"，`False` 表示父未勾选为"满足"；DropDown 父控件整数值与 `SelectedIndex` 比较、非整数值按项 `Tag` 精确匹配（未配置默认要求索引 0）。**DropDown 专用键族**（`ParentDropDownMode` / `ParentDropDownValue` / `ParentDropDownCompare`）：对某组配置 `ParentDropDownValue` 后，该组的 DropDown 父控件按 `Mode`（Index/Tag/Text）× `Compare`（`==`/`!=`/`>`/`>=`/`<`/`<=`/`*`）判定，Tag/Text 模式不受选项顺序影响；未配置 DropDownValue 的组继续用 RequiredValue。父控件尚未找到/绑定时施加约束（可编辑），绑定成功后自动生效。
- **锁定行为**：CheckBox 子项不可点击，勾选状态强制为 `ParentControlLockedValue`，并显示 `ParentCheckBoxTexture` 纹理（未配置则回退默认禁用纹理）；DropDown 子项禁止下拉（箭头隐藏、已展开列表收起），边框与文字自动转为标准禁用色，右键输入框编辑入口禁用。
- **父控件查找**：从本控件所在容器开始沿父层级逐级向上（就近容器优先）；每级先查直接子级再广度优先查后代容器；同级同名取添加顺序第一个；始终跳过本控件自身。
- **N 式（组模型）**：每个 `ParentControlNameN` 定义独立的组 `N`，逗号列表即组内成员（组间索引互不重叠）；`ParentControlRequiredValueN` / `ParentControlLockedValueN` / `ParentCheckBoxTextureN` / `ParentControlMatchModeN` 作用于组 `N` 的全部成员（键序无关）。

#### [CampaignCheckBox](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Campaign/CampaignCheckBox.cs)



_（继承自 [GameSessionCheckBox](#gamesessioncheckbox)）_

在 `CampaignSelector.ini` 中为战役复选框使用此控件类型。继承 `GameSessionCheckBox` 的全部属性。注意：当 `ClientDefinitions.ini` 禁用 `CopyMissionsToSpawnmapINI` 时，战役复选框上的 `CustomIniPath` 会抛出异常。

```ini
[SOMECAMPAIGNCHECKBOX]                  ; CampaignCheckBox
ResetToDefaultOnGameExit=false          ; boolean, 游戏退出时将该复选框重置为其默认值。
```

#### [GameLobbyCheckBox](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Multiplayer/GameLobby/GameLobbyCheckBox.cs)



_（继承自 [GameSessionCheckBox](#gamesessioncheckbox)）_

在 `GameLobbyBase.ini` 中为游戏大厅复选框使用此控件类型。继承 `GameSessionCheckBox` 的全部属性。

```ini
[SOMEGAMELOBBYCHECKBOX]           ; GameLobbyCheckBox
CheckedMP=false                   ; boolean, 专门应用于多人游戏的勾选状态。
DisallowedSideIndex=0,1           ; 逗号分隔的整数，此复选框勾选时不能选择的阵营索引。
                                  ;          别名：DisallowedSideIndices。
```

#### [GameSessionDropDown](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Generic/GameSessionDropDown.cs)



_（继承自 [XNAClientDropDown](#xnaclientdropdown)）_

用于游戏大厅的游戏选项下拉框。支持向 CnCNet 大厅广播游戏选项，并在游戏列表与过滤器中显示；可通过 `EnableRightInputBox` 配置自定义值输入（InputBox）槽位。

```ini
[SOMEGAMESESSIONDROPDOWN]                  ; GameSessionDropDown
Items=                                     ; 逗号分隔的字符串，下拉框的选项值（tag）。
ItemLabels=                                ; 逗号分隔的字符串，选项的可选显示标签。
Icons=                                     ; 逗号分隔的字符串，选项图标的纹理名。数量应与选项数一致。
DefaultIcons=                              ; string,  未为某项配置 `Icons`（或该索引图标缺失）时，应用到
                                           ;          该项/全部选项的统一默认图标。
IconN=                                     ; string,  索引为 `N` 的选项的图标（覆盖 `Icons` 中同索引条目
                                           ;          与 `DefaultIcons`）。
ItemN=                                     ; string, 索引为 `N` 的选项的 tag（覆盖 Items 条目）。
ItemLabelN=                                ; string, 索引为 `N` 的选项的显示标签。
SpawnIniOption=                            ; string,  根据选中项写入的 spawn INI 选项。支持带索引的
                                           ;          变体 `SpawnIniOption0`、...
SpawnIniProject=Settings                   ; string,  选项写入的 spawn INI 段。默认 `Settings`。支持带索引的
                                           ;          变体 `SpawnIniProjectN`。
SpawnWriteCustom=false                     ; boolean, 将选项写入地图 INI（spawnmap.ini）而不是 spawn.ini。
                                           ;          支持带索引的变体 `SpawnWriteCustomN`。
SpawnIniValueCheck=false                   ; boolean, 为 `true` 时空值不会写入 spawn.ini。支持带索引的
                                           ;          变体 `SpawnIniValueCheckN`。
DefaultIndex=0                             ; integer, 默认选中的选项索引。
DataWriteMode=BOOLEAN                      ; enum (INDEX | BOOLEAN | STRING | MAPCODE),
                                           ;          值写入 spawn INI 的方式：
                                           ;          INDEX - 选中的索引，BOOLEAN - `SelectedIndex > 0`，
                                           ;          STRING - 选中项的 tag，MAPCODE - 将选中项的 tag 作为
                                           ;          地图代码 INI 名交给 MapCodeHelper 应用。默认 `BOOLEAN`。
MapCodeModePath=                           ; string,  `DataWriteMode=MAPCODE` 时选中项 tag 的基础目录前缀。
                                           ;          配置后实际路径 = `MapCodeModePath + "/" + tag`（个别项
                                           ;          可用 `../` 前缀跳出基础目录）。默认为空（不拼接，tag 即
                                           ;          完整相对路径，兼容旧写法）。
OptionName=                                ; string,  该选项的显示名称。
BroadcastToLobby=false                     ; boolean, 将该下拉框包含在发送到 CnCNet 大厅的 GAME 广播中。
ShowInGameList=false                       ; boolean, 在游戏列表中显示图标/文本。
ShowInGameListOnRight=false                ; boolean, 在游戏列表的右侧显示图标。仅当 `ShowInGameList`
                                           ;          为 `true` 时生效。
ShowInGameInformationPanel=false           ; boolean, 在游戏信息面板中显示图标/文本。
ShowInGameInformationPanelAsIconOnly=false ; boolean, 在游戏信息面板中只显示图标。仅当
                                           ;          `ShowInGameInformationPanel` 为 `true` 时生效。
ShowIconInGameLobby=false                  ; boolean, 在游戏大厅控件中显示图标。
ShowInFilters=false                        ; boolean, 在过滤器面板中显示该设置。
SortOrder=0                                ; integer, 游戏信息面板与游戏列表中图标的显示顺序。
                                           ;          值越小越靠前。
EnableRightInputBox=false                  ; boolean, 添加一个右键点击下拉框时打开的自定义值输入框。
                                           ;          为 `true` 时自定义选项会被追加到选项列表。
InputBoxDataMode=INTEGER                   ; enum (INTEGER | STRING), 自定义输入框的数据模式。
InputBoxIntegerScroll=true                 ; boolean, 输入框中整数滚动的总开关（鼠标与键盘）。
InputBoxIntegerScroll.Mouse=true           ; boolean, 启用鼠标滚轮滚动整数。
InputBoxIntegerScroll.KeyBoard=true        ; boolean, 启用上/下方向键滚动整数。
InputBoxIntegerScroll.Integer=1            ; integer, 滚动步进（鼠标与键盘）。
InputBoxIntegerScroll.MouseInteger=1       ; integer, 鼠标滚轮滚动步进。
InputBoxIntegerScroll.KeyBoardInteger=1    ; integer, 键盘滚动步进。
InputBoxIntegerStrict=false                ; boolean, 为 `true` 时输入过程中超出 [MinInputBoxInteger,
                                           ;          MaxInputBoxInteger] 范围的输入会被拒绝。
InputBoxIntegerRange=                      ; string,  接受整数的符号范围。值包含 `-` 允许负数，包含 `+`
                                           ;          允许正数；例如 `-+` 两者都允许，`-` 只允许负数，
                                           ;          `+` 只允许正数。
InputBoxIntegerRangeShow.Positive=false    ; boolean, 为正的自定义值显示 `+` 前缀。
InputBoxIntegerRangeShow.Negative=true     ; boolean, 为负的自定义值显示 `-` 前缀。
MinInputBoxInteger=                        ; integer, 接受的最小整数（确认时夹紧）。默认 int.MinValue。
MaxInputBoxInteger=                        ; integer, 接受的最大整数（确认时夹紧）。默认 int.MaxValue。
InputBoxCustomItems=1                      ; integer, 追加到选项列表的自定义值槽位数量。
InputBoxCustomItemsLabels=                 ; 逗号分隔的字符串，自定义槽位的标签（可用 `{0}` 表示值）。
InputBoxCustomDefaultItems=                ; 逗号分隔的字符串，自定义槽位的默认值。
InputBoxCustomIcons=                       ; 逗号分隔的字符串，自定义槽位的图标纹理名。数量应与
                                           ;          `InputBoxCustomItems` 一致；缺失的槽位回退到
                                           ;          `InputBoxCustomDefaultIcons`。
InputBoxCustomDefaultIcons=                ; string,  未配置 `InputBoxCustomIcons`（或某槽位图标缺失）时，
                                           ;          应用到全部自定义槽位的统一默认图标。
InputBoxCustomIconN=                       ; string,  索引为 `N` 的自定义槽位的图标（覆盖
                                           ;          `InputBoxCustomIcons` 中同索引条目）。
ParentControlName=                         ; string,  父控件约束（与 GameSessionCheckBox 共用引擎）。父控件可为
ParentControlRequiredValue=True            ;           CheckBox 或 DropDown；语法与取值详见 GameSessionCheckBox 的
ParentControlLockedValue=                  ;           父依赖语义说明。锁定时本下拉框禁止下拉（箭头隐藏）、
                                           ;           边框与文字自动置灰、右键输入框编辑入口禁用；
                                           ;           `ParentControlLockedValue` 可为整数索引或项 Tag（锁定时
                                           ;           切换到该项，未配置则保持当前选择）。
ParentControlMatchMode=All                 ; enum (All | Any), 默认 `All`。单父控件时两种模式等价。
ParentDropDownMode=Index                   ; enum (Index | Tag | Text), DropDown 父专用：当本下拉框作为"父控件"
ParentDropDownValue=                       ;           约束其它控件时，用这三个键描述匹配规则（详见
ParentDropDownCompare="=="                   ;           GameSessionCheckBox 的父依赖语义）：`Mode` 按什么匹配
                                           ;           （SelectedIndex / 项 Tag / 显示文本）、`Value` 比较目标值、
                                           ;           `Compare` 比较方式（`==`[默认] / `!=` / `>` / `>=` / `<` /
                                           ;           `<=` / `*` 任意即满足；英文单词为兼容别名）。三键均支持
                                           ;           N 式作用于组 `N`；取值支持 "…" 引号包裹（如
                                           ;           `ParentDropDownCompare="=="`，解析时剥离引号与空白）。
```

**图标与广播语义**（适用于 `GameSessionDropDown` 及其子类；代码：`GameSessionDropDown` / `GameLobbyDropDown` / `GameLobbyBase` / `CnCNetGameLobby` / `GameListBox` / `GameInformationPanel` / `GameFiltersPanel`）：

- 普通项图标优先级：`IconN` > `Icons` 列表同索引 > `DefaultIcons` > 无图标（`null`）。自定义槽位图标优先级：`InputBoxCustomIconN` > `InputBoxCustomIcons` 列表同槽 > `InputBoxCustomDefaultIcons` > 无图标。图标名非空但文件缺失时显示占位纹理（与 `Icons` 行为一致）；空值被忽略（回退到下一级）。
- `BroadcastToLobby=false`（默认）时该下拉框**不进入**大厅 GAME 广播：游戏列表、信息面板、过滤器均不会处理它（这些界面只遍历"可广播"设置）；房间内设置同步不受影响（全量设置消息广播全部下拉框）。要让选项出现在大厅房间行 / 信息面板 / 过滤器中，必须设为 `true`。
- `ShowInGameList` / `ShowInGameInformationPanel`（及其 `ShowInGameListOnRight` / `ShowInGameInformationPanelAsIconOnly` 变体）与 `SortOrder` 仅对 `BroadcastToLobby=true` 的下拉框生效；且下拉框在游戏列表 / 信息面板中的展示**必须有图标**（见上优先级）——图标缺失时即使文本模式也不会显示该项。
- `ShowIconInGameLobby` 目前仅对复选框（`GameLobbyCheckBox`）生效；下拉框侧尚未实现绘制，设置后不会产生效果。
- 自定义（InputBox）槽位文本的跨端同步：房间成员由 host 的全量设置消息 + 自定义值消息恢复（文本与所选槽位一致，槽位由全量消息携带的绝对选中索引决定）；大厅中的观察者（未加入房间者）通过 GAME 广播 options 字段的**尾随 base64 文本**获得房主输入的自定义值（普通选项或旧版本客户端回退为观察者本地项文本）。图标始终取自观察者本地 INI（各端配置应保持一致）。

#### [CampaignDropDown](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Campaign/CampaignDropDown.cs)



_（继承自 [GameSessionDropDown](#gamesessiondropdown)）_

在 `CampaignSelector.ini` 中为战役下拉框使用此控件类型。继承 `GameSessionDropDown` 的全部属性。战役任务不支持 `DataWriteMode=MAPCODE`。

#### [GameLobbyDropDown](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Multiplayer/GameLobby/GameLobbyDropDown.cs)



_（继承自 [GameSessionDropDown](#gamesessiondropdown)）_

在 `GameLobbyBase.ini` 中为游戏大厅下拉框使用此控件类型。继承 `GameSessionDropDown` 的全部属性；`DefaultIndex` 额外在主机与客户端用户之间同步。

联机自定义（InputBox）值的同步机制（无需额外 INI 键，host/成员双端使用同一份大厅 INI）：

- 房间内成员：host 每次修改选项都会广播**全量设置消息**（携带每个下拉框当前选中的绝对索引，含自定义槽位）与**自定义值消息**（携带每个下拉框的自定义槽位文本串）。成员端恢复后，所选槽位与文本均与 host 一致（槽位来自全量消息中的绝对索引，因此多槽 `InputBoxCustomItems` 也正确对齐）。
- 大厅观察者（未加入房间）：房间行与信息面板显示的选项来自 host 周期性发送的大厅 `GAME` 广播（默认约每 30 秒一次；host 修改选项后会加速至约 10 秒内刷新）。该广播在选项 CSV 的尾部携带每个可广播下拉框的当前显示文本（base64 编码；仅自定义槽位非空）。旧版本客户端/普通选项不受影响（回退为观察者本地项文本）。
- 依赖关系：要让下拉框出现在大厅房间行、信息面板或过滤器中，必须 `BroadcastToLobby=true` 且按上节图标优先级配置图标；房间内同步不受 `BroadcastToLobby` 影响。

#### [GameSessionTrackbar](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Generic/GameSessionTrackbar.cs)

_（继承自 [XNATrackbar](#xnatrackbar)）_

游戏大厅/战役用的滑动条游戏选项。将滑动条的值（可加偏移）写入 spawn INI。`MinValue`、`MaxValue`、`Value`、`ClickSound` 继承自 `XNATrackbar`；`Value` 键还会被记录为默认值。

```ini
[SOMEGAMESESSIONTRACKBAR]                  ; GameSessionTrackbar
OptionName=                                ; string,  选项显示名称。
DefaultValue=                              ; integer, 默认（初始）滑动条值。
SpawnIniOption=                            ; string,  滑动条值写入的 spawn INI 键名。
SpawnIniProject=Settings                   ; string,  写入的 spawn INI 段名。默认 `Settings`。
SpawnIniValueOffset=0                      ; integer, 实际写入值 = 滑动条值 + 偏移。默认 `0`。
SpawnWriteCustom=false                     ; boolean, 为 true 时写入地图 INI（spawnmap.ini）而非 spawn.ini。
DataWriteMode=INDEX                        ; enum (INDEX | BOOLEAN | STRING | MAPCODE)，值的写入形式：
                                           ;          INDEX - 滑动条值加 `SpawnIniValueOffset`，
                                           ;          BOOLEAN - 值非零写 `1`，否则写 `0`，
                                           ;          STRING - 滑动条值原样作为文本，
                                           ;          MAPCODE - 不写值；滑动条值非零期间改为应用
                                           ;          `CustomIniPath` 指向的 INI 文件。
CustomIniPath=                             ; string,  相对游戏根目录的 INI 文件，滑动条值非零时应用到
                                           ;          spawnmap.ini（配置 `CustomWriteSpawn` 时应用到
                                           ;          spawn.ini）。与 `DataWriteMode` 无关，行为与
                                           ;          `GameSessionCheckBox` 一致。
CustomWriteSpawn=false                     ; boolean, 将 `CustomIniPath` 应用到 spawn.ini 而非 spawnmap.ini。
MapCodeModePath=                           ; string,  `CustomIniPath` 的基础目录前缀。
Step=1                                     ; integer, 每次滚轮滚动改变的值。默认 `1`。
ShowTicks=false                            ; boolean, 在轨道上绘制刻度线。纯视觉效果 - 可停留位置数仍由
                                           ;          MaxValue - MinValue + 1 决定。
TickInterval=1                             ; integer, 每隔 N 个值绘制一个刻度。默认 `1`。
ShowValueLabel=false                       ; boolean, 在滑动条下方以标签显示当前值（请在控件下方预留约 16px 空间）。
ValueFormat={0}                            ; string,  数值标签的格式字符串（{0} = 当前值）。
BroadcastToLobby=false                     ; boolean, 将此滑动条纳入发往 CnCNet 大厅的 GAME 广播。
ShowInGameList=false                       ; boolean, 在游戏列表中显示此滑动条的图标。
ShowInGameListOnRight=false                ; boolean, 图标显示在房间行右侧。仅 `ShowInGameList` 生效时有效。
ShowInGameInformationPanel=false           ; boolean, 在信息面板中显示此滑动条。
ShowInGameInformationPanelAsIconOnly=false ; boolean, 信息面板仅显示图标；否则图标连同选项名与值一起显示。
EnabledIcon=                               ; string,  滑动条值非零时显示的图标。
DisabledIcon=                              ; string,  滑动条值为零时显示的图标。
SortOrder=0                                ; integer, 图标在游戏列表与信息面板中的排序，值越小越靠前。默认 `0`。
ShowInFilters=false                        ; boolean, 在游戏列表过滤器窗口中为该滑动条提供"全部/开启/关闭"筛选
                                           ;          （"开启"匹配任意非零值）。
```

滑动条被锁定时（`AllowChanges` 为 false，例如多人大厅中本机玩家不是主机），拖动、点击与滚轮输入均被忽略。滑动条值可通过 `MPMaps.ini` / `GameOptions.ini` 的 `[ForcedOptions]` 段按地图或游戏模式强制（整数值按控件名匹配；强制后控件锁定）。

#### [CampaignTrackbar](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Campaign/CampaignTrackbar.cs)

_（继承自 [GameSessionTrackbar](#gamesessiontrackbar)）_

在 `CampaignSelector.ini` 中为战役滑动条使用此控件类型。继承 `GameSessionTrackbar` 的全部属性。值持久化到战役设置 INI 的 `[GameOptions]` 段（键名 = 控件名）。`SpawnWriteCustom`、`DataWriteMode=MAPCODE` 与 `CustomIniPath` 在 `ClientDefinitions.ini` 中 `CopyMissionsToSpawnmapINI` 被禁用时会在战役滑动条上抛出异常。

```ini
[SOMECAMPAIGNTRACKBAR]                 ; CampaignTrackbar
ResetToDefaultOnGameExit=false         ; boolean, 游戏退出时将滑动条重置为默认值。
```

#### [GameLobbyTrackbar](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Multiplayer/GameLobby/GameLobbyTrackbar.cs)

_（继承自 [GameSessionTrackbar](#gamesessiontrackbar)）_

在 `GameLobbyBase.ini` 中为游戏大厅滑动条使用此控件类型。继承 `GameSessionTrackbar` 的全部属性。多人大厅中仅主机可修改值；主机每次修改都会广播给房间成员（全量设置消息），观察者通过游戏列表/信息面板看到并收到"游戏主机已将 {0} 设为 {1}"提示。滑动条值可保存到并从游戏选项预设加载（`GameOptionsPresets.ini` 的 `TrackbarValues` 条目），换图时从主机定义值恢复。

#### [GameSessionTextBox](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Generic/GameSessionTextBox.cs)

_（继承自 [XNATextBox](#xnatextbox)）_

游戏大厅/战役用的文本框游戏选项。将输入的文本（配置 `IntegerOnly` 时为解析后的整数值）写入 spawn INI。

```ini
[SOMEGAMESESSIONTEXTBOX]                   ; GameSessionTextBox
OptionName=                                ; string,  选项显示名称。
DefaultValue=                              ; string,  默认（初始）文本。`Text` 键同样会被记录为默认文本。
SpawnIniOption=                            ; string,  值写入的 spawn INI 键名。
SpawnIniProject=Settings                   ; string,  写入的 spawn INI 段名。默认 `Settings`。
SpawnIniValueCheck=false                   ; boolean, 为 true 时空值不写入。
SpawnWriteCustom=false                     ; boolean, 为 true 时写入地图 INI（spawnmap.ini）而非 spawn.ini。
DataWriteMode=STRING                       ; enum (STRING | INDEX | BOOLEAN | MAPCODE)，值的写入形式：
                                           ;          STRING - 输入的文本，
                                           ;          INDEX - 解析后的整数值，
                                           ;          BOOLEAN - 值非零写 `1`，否则写 `0`，
                                           ;          MAPCODE - 不写值；文本非空期间改为应用
                                           ;          `CustomIniPath` 指向的 INI 文件。
                                           ;          配置 `IntegerOnly` 且未指定 `DataWriteMode` 时
                                           ;          自动使用 `INDEX`。
IntegerOnly=false                          ; boolean, 限制只能输入整数值。
MinValue=0                                 ; integer, `IntegerOnly` 时的最小值（写入值会被限制在范围内）。
                                           ;          默认 `0`。
MaxValue=100                               ; integer, `IntegerOnly` 时的最大值。默认 `100`。
BroadcastToLobby=false                     ; boolean, 将此文本框纳入发往 CnCNet 大厅的 GAME 广播。
                                           ;          必须 `IntegerOnly`（值以整数形式同步）。
CustomIniPath=                             ; string,  相对游戏根目录的 INI 文件，文本非空时应用到
                                           ;          spawnmap.ini（配置 `CustomWriteSpawn` 时应用到
                                           ;          spawn.ini）。与 `DataWriteMode` 无关，行为与
                                           ;          `GameSessionCheckBox` 一致。
CustomWriteSpawn=false                     ; boolean, 将 `CustomIniPath` 应用到 spawn.ini 而非 spawnmap.ini。
MapCodeModePath=                           ; string,  `CustomIniPath` 的基础目录前缀。
MaximumTextLength=                         ; 继承自 `XNATextBox`。
ShowInGameList=false                       ; boolean, 在游戏列表中显示此文本框的图标。图标按解析后的值选择
                                           ;          （非零用 `EnabledIcon`，零用 `DisabledIcon`），与
                                           ;          `GameSessionTrackbar` 相同。
ShowInGameListOnRight=false                ; boolean, 图标显示在房间行右侧。
ShowInGameInformationPanel=false           ; boolean, 在信息面板中显示此文本框。
ShowInGameInformationPanelAsIconOnly=false ; boolean, 信息面板仅显示图标。
EnabledIcon=                               ; string,  解析后的值非零时显示的图标。
DisabledIcon=                              ; string,  解析后的值为零时显示的图标。
SortOrder=0                                ; integer, 图标排序，值越小越靠前。
ShowInFilters=false                        ; boolean, 在游戏列表过滤器窗口中为该文本框提供"全部/开启/关闭"筛选
                                           ;          （"开启"匹配任意非零值）。
```

输入过程中即时校验整数格式（符号、数字、前导零）；最小/最大范围在写入值时强制，而不是在输入过程中。文本框值可通过 `MPMaps.ini` / `GameOptions.ini` 的 `[ForcedOptions]` 段按地图或游戏模式强制（整数值按控件名匹配；强制后控件锁定）。

#### [CampaignTextBox](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Campaign/CampaignTextBox.cs)

_（继承自 [GameSessionTextBox](#gamesessiontextbox)）_

在 `CampaignSelector.ini` 中为战役文本框使用此控件类型。继承 `GameSessionTextBox` 的全部属性。输入文本持久化到战役设置 INI 的 `[GameOptions]` 段（键名 = 控件名）。`SpawnWriteCustom`、`DataWriteMode=MAPCODE` 与 `CustomIniPath` 在 `ClientDefinitions.ini` 中 `CopyMissionsToSpawnmapINI` 被禁用时会在战役文本框上抛出异常。战役设置不需要在玩家之间同步，因此允许自由文本（不配 `IntegerOnly`）。

```ini
[SOMECAMPAIGNTEXTBOX]                  ; CampaignTextBox
ResetToDefaultOnGameExit=false         ; boolean, 游戏退出时将文本框重置为默认文本。
```

#### [GameLobbyTextBox](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Multiplayer/GameLobby/GameLobbyTextBox.cs)

_（继承自 [GameSessionTextBox](#gamesessiontextbox)）_

在 `GameLobbyBase.ini` 中为游戏大厅文本框使用此控件类型。继承 `GameSessionTextBox` 的全部属性。多人大厅内强制要求 `IntegerOnly=true`（值以整数形式在玩家之间同步），缺失时启动即抛出异常；遭遇战大厅允许自由文本。多人大厅中仅主机可编辑值；仅 `IntegerOnly` 文本框会保存到游戏选项预设（`GameOptionsPresets.ini` 的 `TextBoxValues` 条目）。

### XNAOptionsPanel 控件



以下控件只能作为 `XNAOptionsPanel` 及其派生控件的子控件使用。它们将自身状态持久化到客户端的设置 INI（`SettingsFile`，默认 `Settings.ini`）。

#### [SettingCheckBox](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DTAConfig/Settings/SettingCheckBox.cs)



_（继承自 [XNAClientCheckBox](#xnaclientcheckbox)）_

```ini
[SOMESETTINGCHECKBOX]            ; SettingCheckBox
Checked=false                    ; boolean, 初始勾选状态（优先于 DefaultValue）。
DefaultValue=false               ; boolean, 复选框的默认状态。未设置 `Checked` 时使用。
SettingSection=CustomSettings    ; string,  设置保存到的设置 INI 段。默认 `CustomSettings`。
SettingKey=                      ; string,  设置保存到的设置 INI 键。默认在设置 `WriteSettingValue`
                                 ;          时为 `CONTROLNAME_Value`，否则为 `CONTROLNAME_Checked`。
WriteSettingValue=false          ; boolean, 写入特定字符串值而不是勾选状态。
EnabledSettingValue=             ; string,  设置 `WriteSettingValue` 且勾选时写入的值。
DisabledSettingValue=            ; string,  设置 `WriteSettingValue` 且未勾选时写入的值。
RestartRequired=false            ; boolean, 应用该设置是否需要重启客户端。
ParentCheckBoxName=              ; string,  必须处于所需状态的父复选框名（同一父控件下），本复选框才可用。
ParentCheckBoxRequiredValue=true ; boolean, 父复选框所需的状态。
ResetToDefaultOnGameExit=false   ; boolean, 游戏退出时将该设置重置为默认值。
```

#### [FileSettingCheckBox](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DTAConfig/Settings/FileSettingCheckBox.cs)



_（继承自 [XNAClientCheckBox](#xnaclientcheckbox)）_

状态变化时复制文件的文件设置复选框。

```ini
[SOMEFILESETTINGCHECKBOX]        ; FileSettingCheckBox
Checked=false                    ; boolean, `DefaultValue` 的别名；两个键写入同一个默认状态属性
                                 ;          （无优先级——INI 中最后出现的键生效）。
DefaultValue=false               ; boolean, 复选框的默认状态，在设置没有已存值时使用。
SettingSection=CustomSettings    ; string,  设置保存到的设置 INI 段。默认 `CustomSettings`。
SettingKey=                      ; string,  设置保存到的设置 INI 键。默认在设置 `WriteSettingValue`
                                 ;          时为 `CONTROLNAME_Value`，否则为 `CONTROLNAME_Checked`。
RestartRequired=false            ; boolean, 应用该设置是否需要重启客户端。
ParentCheckBoxName=              ; string,  门控本复选框的父复选框名（同一父控件下）。
ParentCheckBoxRequiredValue=true ; boolean, 父复选框所需的状态。
CheckAvailability=false          ; boolean, 复选框能否（取消）勾选取决于要复制的文件是否实际存在。
ResetUnavailableValue=false      ; boolean, 与 `CheckAvailability` 一起设置时，被设为不可用值的复选框
                                 ;          会重置回 `DefaultValue`。
Reversed=false                   ; boolean, 反转复选框行为（为兼容保留）。
EnabledFileN=                    ; 逗号分隔的字符串，勾选时要复制的文件。`N` 从 0 开始递增，直到没有值。
                                 ;          格式：相对于游戏根目录的源路径、相对于游戏根目录的目标路径，
                                 ;          以及可选的文件操作选项。源与目标可以省略由 `CopyFilePath` /
                                 ;          `PasteFilePath` 提供的共享前缀。
DisabledFileN=                   ; 逗号分隔的字符串，未勾选时要复制的文件。格式与 `EnabledFileN` 相同。
CopyFilePath=                    ; string,  基准源路径（相对于游戏根目录），会前置到本段每条文件条目
                                 ;          （`EnabledFileN`、`DisabledFileN`、旧式 `FileN`）的源路径。
                                 ;          默认：无。
PasteFilePath=                   ; string,  基准目标路径（相对于游戏根目录），会前置到本段每条文件条目的
                                 ;          目标路径。与 `CopyFilePath` 相互独立，可只设其一。默认：无。
```

#### [SettingDropDown](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DTAConfig/Settings/SettingDropDown.cs)



_（继承自 [XNAClientDropDown](#xnaclientdropdown)）_

```ini
[SOMESETTINGDROPDOWN]  ; SettingDropDown
Items=                 ; 逗号分隔的字符串，下拉框显示的选项。
DefaultValue=0         ; integer, 默认选项索引。
SettingSection=        ; string,  设置保存到的设置 INI 段。默认 `CustomSettings`。
SettingKey=            ; string,  设置保存到的设置 INI 键。默认在设置 `WriteItemValue` 时为
                       ;          `CONTROLNAME_Value`，否则为 `CONTROLNAME_SelectedIndex`。
WriteItemValue=false   ; boolean, 将选中项的值（tag）写入设置 INI 键而不是索引。
RestartRequired=false  ; boolean, 应用该设置是否需要重启客户端。
```

#### [FileSettingDropDown](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DTAConfig/Settings/FileSettingDropDown.cs)



_（继承自 [XNAClientDropDown](#xnaclientdropdown)）_

```ini
[SOMEFILESETTINGDROPDOWN]            ; FileSettingDropDown
Items=                               ; 逗号分隔的字符串，下拉框显示的选项。
DefaultValue=0                       ; integer, 默认选项索引。
SettingSection=CustomSettings        ; string,  设置保存到的设置 INI 段。
SettingKey=CONTROLNAME_SelectedIndex ; string,  设置保存到的设置 INI 键。
RestartRequired=false                ; boolean, 应用该设置是否需要重启客户端。
CheckAvailability=false              ; boolean, 能否选择某个选项取决于要复制的文件是否存在。
ResetUnavailableValue=false          ; boolean, 当前值变为不可用时自动调整设置值。
ItemXFileN=                          ; 逗号分隔的字符串，选中下拉框选项 `X` 时要复制的文件。
                                     ;          `N` 从 0 开始递增，直到没有值。格式与 `EnabledFileN`
                                     ;          相同（参见文件操作选项）。
CopyFilePath=                        ; string,  基准源路径（相对于游戏根目录），会前置到每条 `ItemXFileN`
                                     ;          条目的源路径（所有选项共享同一基准）。默认：无。
PasteFilePath=                       ; string,  基准目标路径（相对于游戏根目录），会前置到每条 `ItemXFileN`
                                     ;          条目的目标路径。默认：无。
```

#### [SettingTrackbar](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/Settings/SettingTrackbar.cs)

_（继承自 [XNATrackbar](#xnatrackbar)）_

用于在用户设置 INI 中设置整数值的滑动条。

```ini
[SOMESETTINGTRACKBAR]            ; SettingTrackbar
DefaultValue=0                   ; integer, 默认滑动条值；作为初始值应用。
SettingSection=CustomSettings    ; string,  设置保存到设置 INI 的段名。默认 `CustomSettings`。
SettingKey=                      ; string,  设置保存到设置 INI 的键名。默认为 `控件名_Value`。
RestartRequired=false            ; boolean, 应用此设置是否需要重启客户端。
ResetToDefaultOnGameExit=false   ; boolean, 游戏退出时将设置重置为默认值。
```

#### [SettingTextBox](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/Settings/SettingTextBox.cs)

_（继承自 [XNATextBox](#xnatextbox)）_

用于在用户设置 INI 中设置字符串值的文本框。

```ini
[SOMESETTINGTEXTBOX]             ; SettingTextBox
DefaultValue=                    ; string,  默认文本；作为初始文本应用。
MaximumTextLength=               ; 继承自 `XNATextBox`。
SettingSection=CustomSettings    ; string,  设置保存到设置 INI 的段名。默认 `CustomSettings`。
SettingKey=                      ; string,  设置保存到设置 INI 的键名。默认为 `控件名_Value`。
RestartRequired=false            ; boolean, 应用此设置是否需要重启客户端。
ResetToDefaultOnGameExit=false   ; boolean, 游戏退出时将设置重置为默认文本。
```

#### 附录：文件操作选项



`FileSettingCheckBox` 与 `FileSettingDropDown` 定义的文件可用的文件操作选项（枚举 `FileOperationOption`，位于 `FileSourceDestinationInfo.cs`）：

| 选项 | 行为 |
|---|---|
| `AlwaysOverwrite` | 始终用源文件覆盖目标文件。 |
| `OverwriteOnMismatch` | 仅当两个文件不同时覆盖目标文件。 |
| `DontOverwrite` | 目标文件已存在时绝不覆盖。 |
| `KeepChanges` | 缓存目标文件，使玩家做的修改在关闭并重新启用该选项后仍然保留。 |
| `AlwaysOverwrite_LinkAsReadOnly` | 尝试创建指向源文件的硬链接（共享内容），链接失败时回退为复制。推荐用于 `opengl32.dll`、`d3d9.dll`、`dxgi.dll` 等二进制文件；不建议用于文本文件。链接存在期间，源与目标都会被标记为只读。 |

可选的 `CopyFilePath` 与 `PasteFilePath` 键用于在多个条目共享同一目录时减少重复：它们在段落级定义基准路径（相对于游戏根目录），分别前置到每条条目的源路径与目标路径，条目格式中只需写剩余的路径部分。示例：

```ini
[ReShadeSelection]
CopyFilePath=Resources/ReShade Files
Item0File0=dxgi.dll,dxgi.dll,AlwaysOverwrite_LinkAsReadOnly
Item1File0=d3d9.dll,d3d9.dll,AlwaysOverwrite_LinkAsReadOnly
```

上例中 `Item0File0` 的源路径解析为 `Resources/ReShade Files/dxgi.dll`，目标路径为 `dxgi.dll`（游戏根目录）。两个键都可选、对段落内所有文件条目生效、且相互独立。

---

## 窗口



定义了自己 INI 段的 [XNAWindow](https://github.com/CnCNet/xna-cncnet-client/blob/develop/ClientGUI/XNAWindow.cs) 子类。

各窗口 INI 中的控件清单（段名、控件类型、创建方式、继承关系）见 [WindowControls.md](WindowControls.md)。

### [LoadingScreen](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Generic/LoadingScreen.cs)



```ini
; LoadingScreen.ini
[LoadingScreen]
RandomBackgroundTextures=  ; 逗号分隔的字符串列表，
                           ; 用作 BackgroundTexture 随机选择的文件路径。
RandomBackgroundTexturesPath= ; string, 随机背景纹理的可选子路径前缀。为空或字面 `Resources` 时不加前缀；
                           ;          否则前缀会被拼接到路径前（例如 `Themes/MyTheme`）。
```

默认加载画面纹理从 `loadingscreen.png` 加载；当 `RandomBackgroundTextures` 非空时，随机选择其中一个纹理并覆盖
默认值。`[LoadingScreen]` 段缺失时窗口回退到 `GenericWindow.ini` 的 `[GenericWindow]` 段。

### [MainMenu](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Generic/MainMenu.cs)



背景视频设置（仅 Windows 引擎）。所有键都从 `MainMenu.ini` 的 `[MainMenu]` 段读取。

```ini
[MainMenu]
BackgroundVideo=                 ; string,  背景视频文件的路径，解析优先级与主菜单主题相同
                                 ;          （[MainMenu] 键 > [General] MainMenuThemePath > 默认
                                 ;          MainMenu/mainmenubg.mp4）。该键只决定视频文件——功能的启用/禁用
                                 ;          由用户设置 `Settings.ini` `[Video]` `EnableBackgroundVideo`
                                 ;          （默认 `No`）控制：该设置为 `No` 时，`MainMenu` 不会启动视频，
                                 ;          与本键无关。此外还需硬门控 `AllowMainMenuBackgroundVideo`
                                 ;          （`ClientDefinitions.ini` `[Settings]`，默认 `No`）开启。
BackgroundVideoLooping=true      ; boolean, 视频是否循环（默认 true）。
BackgroundVideoMuted=false       ; boolean, 主题视频是否没有音轨。为 true 时视频永远不能
                                 ;          在音频优先级上超过菜单音乐。
BackgroundVideoVolume=100        ; float,   视频音量百分比，再乘以客户端音量设置（默认 100）。
BackgroundVideoFrameInterval=33  ; integer, 捕获帧之间的最小毫秒数；更小更流畅但更耗 CPU
                                 ;          （默认 33 = 约 30fps）。
BackgroundMusic=                 ; string,  菜单音乐文件的路径，解析优先级与 BackgroundVideo 相同。
BackgroundVideoHotkeys=true      ; boolean, 下面视频快捷键的总开关（默认 true）。
BackgroundVideoPauseHotkey=P     ; key,     主菜单为活动窗口时切换视频暂停/恢复状态（默认 P）。
                                 ;          设为 None 以禁用。
BackgroundVideoMuteHotkey=V      ; key,     切换视频音频静音状态（默认 V）。设为 None 以禁用。
```

> [!NOTE]
> `BackgroundVideoAlpha` 与 `BackgroundVideoAutoPlay` 会从本段解析但**当前未被使用** — 视频背景构造时不接收
> 透明度或自动播放参数，因此设置它们没有效果。视频是否播放由用户设置 `EnableBackgroundVideo` 控制（见下）。

音频优先级由两个**用户设置**驱动（通过 `UserINISettings` 持久化在 `Settings.ini` 中，**不在** `MainMenu.ini` 中）：

- `PlayMainMenuMusic` — `[Audio]` 段，默认 `true`。
- `EnableBackgroundVideoSound` — `[Video]` 段，默认 `false`。为 `false` 时视频按静音处理。
- `EnableBackgroundVideo` — `[Video]` 段，默认 `false`。背景视频本身的总开关。

说明：

- 暂停与静音快捷键是普通按键（无需修饰键，与主菜单按钮快捷键一致），并且只在主菜单是聚焦输入窗口且没有游戏运行时生效。避免使用主菜单按钮已占用的值（`C`、`L`、`S`、`M`、`N`、`O`、`E`、`T`、`R`、`X`）或 `TopBar` 占用的值（`F1`-`F4`、`F12`）。
- 游戏运行时，背景视频会自动暂停（其音频淡出）以节省资源；返回主菜单时恢复。用快捷键手动暂停的状态会被记住，不会被自动恢复覆盖。
- 用快捷键静音视频音频会让菜单音乐接管（视频让出优先级）；取消静音会再次淡出菜单音乐。该选择会一直记住，直到 `EnableBackgroundVideoSound` 或 `PlayMainMenuMusic` 设置被更改。

### [CampaignSelector](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Campaign/CampaignSelector.cs)



#### 任务属性



`Battle.ini` 的任务段以及自定义任务地图文件的 `[ClientMissionConfig]` 段支持以下键：

```ini
[MISSION_SECTION]                    ; Mission
CD=0                                 ; integer, CD 编号。
Side=0                               ; integer, 任务的阵营索引。
Scenario=                            ; string,  地图文件的相对路径。
Description=Undefined mission        ; string,  任务显示名称。支持本地化。
SideName=                            ; string,  任务图标资源前缀，不是完整路径。客户端加载时会追加
                                     ;          `icon.png`（例如 `SideName=GDI` 加载 `GDIicon.png`）。
LongDescription=                     ; string,  任务描述文本。支持本地化，用 `@` 换行。
FinalMovie=none                      ; string,  任务完成后播放的影片。
RequiredAddon=false                  ; boolean, 任务是否要求资料片。默认：YR/Ares 客户端为 `true`
                                     ;          （该值取反后写入 `Ra2Mode`），否则为 `false`
                                     ;          （TS 写入 `Firestorm`）。
Enabled=true                         ; boolean, 任务是否可选。
BuildOffAlly=false                   ; boolean, 玩家能否在盟军建筑上建造。
PlayerAlwaysOnNormalDifficulty=false ; boolean, 无论难度滑块如何，强制人类玩家为普通难度。
Tags=                                ; 逗号分隔的字符串，用于战役标签选择器过滤的标签。自定义任务
                                     ;          始终带有 `CUSTOM` 标签。
PreviewImage=                        ; string,  任务预览图片相对于 `Resources/Mission Previews/` 的路径。
ScenarioMapINI=                      ; string,  按布尔值解析；为此任务覆盖客户端配置
                                     ;          `CopyMissionsToSpawnmapINI`。空值（默认）回退到配置值。
Supplement=                          ; boolean, 为此任务覆盖 `CustomMissionSupplementEnable.Battle`。默认：
                                     ;          `CustomMissionSupplementEnable.Battle` 配置值（自定义任务为
                                     ;          `CustomMissionSupplementEnable.Custom`）。
MissionIniOptions=Spawn:A1:S1,Map:A2:S2 ; string, 逗号分隔的 `方向:源段:目标段` 映射。每项会将 `[源段]` 中的所有
                                        ;          键值对复制到 `[目标段]`，键名和值均保持不变。`Spawn` 写入
                                        ;          spawn.ini，`Map` 写入生成的 spawnmap.ini；两种方向可混合配置，
                                        ;          数量不限；方向名称不区分大小写。源段从 `INI/Battle.ini` 查找。
                                        ;          自定义任务从 `[ClientMissionConfig]` 读取此键，但源段仍来自
                                        ;          `Battle.ini`。场景路径有效时，有效的 `Map` 映射会强制将任务地图
                                        ;          复制为 spawnmap.ini，即使 `CopyMissionsToSpawnmapINI` 或
                                        ;          `ScenarioMapINI` 禁用了复制。格式错误或源段缺失会记日志并跳过。
                                        ;          默认：空（不应用映射）。
```

例如，在 `INI/Battle.ini` 中：

```ini
[MISSION_SECTION]
MissionIniOptions=Spawn:A1:S1,Map:A2:S2

[A1]
223=y

[A2]
114=n
```

生成的 `spawn.ini` 会包含 `[S1]` 段及 `223=y`；`spawnmap.ini` 会包含 `[S2]` 段及 `114=n`。

映射按配置顺序应用；多个映射写入同一目标段的同一键时，后项覆盖前项。战役的 `Spawn` 映射
先于战役复选框、下拉框及 `CampaignForcedSpawnIniOptions` 应用，因此后续同名写入可能覆盖映射值。
战役的 `Map` 映射则在复选框和下拉框的地图代码之后应用。

`Battle.ini` 的 `[Battles]` 段把列表条目映射到任务段：

```ini
[Battles]
0=MISSION_SECTION
1=ANOTHER_MISSION
```

#### 自定义任务地图文件

放置在 `CustomMissionPath` 目录（参见 ClientDefinitions.ini）中的自定义任务 `.map` 文件会扫描两个 INI 段：

- **`[ClientMissionConfig]`** — **必需**，地图才会被识别为自定义任务。支持任务属性中的客户端侧键，但对自定义任务而言 `Scenario` 由 `.map` 文件名/路径派生，`Tags` 始终为 `CUSTOM`。
- **`[GameMissionConfig]`** — **可选**。键值对在启动时写入 `spawn.ini`。用于加载画面配置及其他引擎级设置。空的 `LS640BkgdName`/`LS800BkgdName`/`LS800BkgdPal` 值会被跳过，存在加载画面键时设置 `Settings.ReadMissionSection=Yes`。

```ini
; 在自定义任务 .map 文件中

[ClientMissionConfig]
Description=My Custom Mission
Side=0
Enabled=true

[GameMissionConfig]
; 可选。启动时写入 spawn.ini。
; 如果存在加载画面键，spawn.ini 中会设置 ReadMissionSection=Yes。
```

如果 `[GameMissionConfig]` 不存在或没有指定加载画面键，客户端会自动查找 `.shp` 和 `.pal` 补充文件作为加载画面资源的回退。

注意：补充任务文件必须在 `ClientDefinitions.ini` 中使用 `CustomMissionPath` 配合 `CustomMissionSupplementFileNExtension` 与 `CustomMissionSupplementFileNCopyAs` 配置为顺序的 `(extension, copy-as filename)` 对，其中 `N` 是顺序编号。

#### [pnlMissionPreview](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Campaign/CampaignSelector.cs)



_（继承自 [XNAPanel](#xnapanel)）_

你可以为战役选择器中的每个任务设置预览图片，即任务预览面板。

要启用此功能，请在 `Resources` 文件夹内创建 `Mission Previews` 文件夹，放入你想要的图片并将其重命名为 `Default.png`。

要调整面板大小和位置，请修改 `CampaignSelector.ini` 中的 `pnlMissionPreview`。它继承 `XNAPanel` 的全部属性。

```ini
[pnlMissionPreview]          ; XNAPanel
...
```

要配置每个任务在 `Resources/Mission Previews` 文件夹中使用哪张预览图，请在 `Battle.ini` 的任务段（或自定义任务的 `[ClientMissionConfig]`）中添加 `PreviewImage` 属性，并将其值设为图片文件相对于 `Resources/Mission Previews` 文件夹的路径：

```ini
[YourMissionSection]
PreviewImage= ; string, 图片文件相对于 `Resources/Mission Previews` 的路径。
```

如果任务未设置 `PreviewImage`，默认使用 `Resources/Mission Previews/Default.png`。

#### [tbMissionDescription](https://github.com/CnCNet/xna-cncnet-client/blob/develop/DXMainClient/DXGUI/Campaign/CampaignSelector.cs)



_（继承自 [XNATextBlock](#xnatextblock)）_

此控件在战役选择器中显示任务描述。注意，当任务预览面板激活时，任务描述文本块的*默认*大小会自动改变。

要调整文本块的大小和位置，请修改 `CampaignSelector.ini` 中的 `tbMissionDescription`。它继承 `XNATextBlock` 的全部属性。

```ini
[tbMissionDescription]       ; XNATextBlock
...
```

#### 战役标签选择器

当 `ClientDefinitions.ini` 中 `CampaignTagSelectorEnabled=true` 时，标签选择器窗口会出现在战役选择器之前。它允许玩家按任务的 `Tags` 属性过滤任务。

使用命名模式 `ButtonTag_{TagName}` 在 `CampaignTagSelector.ini` 中定义标签按钮：

```ini
[CampaignTagSelector]
$CC00=ButtonTag_Story:XNAClientButton
$CC01=ButtonTag_Challenge:XNAClientButton
$CC02=btnShowAllMission:XNAClientButton
$CC03=btnCancel:XNAClientButton

[ButtonTag_Story]
; 按钮属性...

[ButtonTag_Challenge]
; 按钮属性...

[btnShowAllMission]
; "显示所有任务" 按钮 - 无论标签如何都显示所有任务。
```

`ButtonTag_{TagName}` 中的标签名会与任务的 `Tags` 值匹配。自定义任务自动获得 `CUSTOM` 标签。

#### 战役游戏选项与强制 Spawn 选项

可以将 `CampaignCheckBox` 与 `CampaignDropDown` 控件添加到 `CampaignSelector.ini`，为战役任务提供玩家可选选项。参见 [GameSessionCheckBox](#gamesessioncheckbox) 与 [GameSessionDropDown](#gamesessiondropdown)。

`GameOptions.ini` 中的 `[CampaignForcedSpawnIniOptions]` 段定义了对战役任务始终写入 `spawn.ini` 的键，与 UI 选项无关。这与多人游戏的 `[ForcedSpawnIniOptions]` 段是分开的。参见 GameOptions.ini。

这些选项在开始新任务与读取战役存档两种情况下都会应用。在修复之前，`[CampaignForcedSpawnIniOptions]` 中的键只在开始任务时写入，因此从主菜单读取的战役存档（经由 `GameLoadingWindow`）会静默丢失这些选项。

---

## 全局配置文件



### ClientDefinitions.ini



`ClientDefinitions.ini` 定义客户端的全局设置：游戏类型、推荐分辨率、启动游戏的可执行文件等。由 `ClientCore/ClientConfiguration.cs` 读取。

#### `[Settings]`

```ini
[Settings]
ClientGameType=                      ; string,  用于游戏专属行为的客户端类型。自 v2.12 起为必填；缺失或
                                     ;          取值未知时会抛出异常并要求迁移配置。允许的取值：`TD`
                                     ;          （Tiberian Dawn，自 2.14.0 起支持）、`RA`、`D2K`
                                     ;          （Dune 2000，自 2.14.0 起支持）、`TS`、`YR`、`Ares`。
LocalGame=                           ; string,  游戏标识（默认 "DTA"）。
WindowTitle=                         ; string,  游戏窗口标题。支持本地化。
GameExecutableNames=Game.exe         ; 逗号分隔的字符串，要查找的游戏可执行文件。
GameLauncherExecutableName=          ; string,  启动游戏客户端的可执行文件。
UnixGameExecutableName=wine-dta.sh   ; string,  Linux/macOS 上使用的游戏可执行文件。
LauncherExe=                         ; string,  选择正确主客户端可执行文件的程序。
ModMode=false                        ; boolean, 启用模组专属行为。
RegistryInstallPath=TiberianSun      ; string,  存储游戏安装路径的注册表键。
LongGameName=Tiberian Sun            ; string,  游戏的完整显示名称。
MaxNameLength=16                     ; integer, 玩家名称的最大长度。
RequiredFiles=                       ; 逗号分隔的字符串，进行游戏必须存在的文件。
ForbiddenFiles=                      ; 逗号分隔的字符串，阻止游戏运行的文件。
MapFileExtension=map                 ; string,  主地图文件的扩展名。
SupplementalMapFileExtensions=       ; 逗号分隔的字符串（不带点号），创建 spawnmap.ini 时要随地图一起复制的
                                     ;          配套文件扩展名（例如 bin,mix）。默认：无（不复制任何文件）。
                                     ;          机制：开局时客户端扫描地图所在目录，找出与地图同基名、且扩展名
                                     ;          在此列表中的文件，复制到游戏根目录并重命名为 `spawnmap.<扩展名>`，
                                     ;          再记录到生成的 spawnmap.ini 的 `[Basic]` → `SupplementalFiles`
                                     ;          （逗号分隔）。下一局开始前会删除残留的 `spawnmap.*` 配套文件。
AllowMainMenuBackgroundVideo=No   ; boolean, 主菜单背景视频功能的硬门控。默认 `No`。为 `No` 时，`MainMenu`
                                 ;          不会启动背景视频（无论 `Settings.ini` `[Video]` `EnableBackgroundVideo`
                                 ;          或 `[MainMenu]` `BackgroundVideo` 如何设置），显示选项面板中的
                                 ;          "Enable Background Video" / "Enable Background Video Sound" 复选框
                                 ;          也会被隐藏。
DiscordAppId=                        ; string,  用于 Rich Presence 的 Discord 应用 ID。为空时禁用。
DisableDiscordIntegration=false      ; boolean, （NetworkDefinitions.ini）禁用 Discord 集成。
SendSleep=2500                       ; integer, 网络发送休眠毫秒数。
LoadingScreenCount=2                 ; integer, 轮换的加载画面数量。
SidebarHack=false                    ; boolean, 启用侧边栏兼容性补丁。
UseIsometricCells=true               ; boolean, 地图预览是否使用等距格子。
WaypointCoefficient=128              ; integer, 路径点坐标系数。
MapCellSizeX=48                      ; integer, 地图预览的格子宽度。
MapCellSizeY=24                      ; integer, 地图预览的格子高度。
UseBuiltStatistic=false              ; boolean, 将建造的建筑写入统计日志。
StatisticsLogFileName=DTA.LOG        ; string,  统计日志文件名。
WindowedModeKey=Video.Windowed      ; string,  切换游戏窗口模式的 INI 键。
MinimumRenderWidth=1280              ; integer, 客户端最小渲染宽度。
MinimumRenderHeight=768              ; integer, 客户端最小渲染高度。
MaximumRenderWidth=1280              ; integer, 客户端最大渲染宽度。
MaximumRenderHeight=800              ; integer, 客户端最大渲染高度。
MinimumClientWidth=800               ; integer, 客户端分辨率选择中提供的最小客户端分辨率宽度。
MinimumClientHeight=600              ; integer, 客户端分辨率选择中提供的最小客户端分辨率高度。
AllowClientMinimumRenderIndefinitely=false ; boolean, 系统无法处理最大尺寸时保持客户端在最小渲染尺寸。
RecommendedResolutions=              ; 逗号分隔的字符串，显示选项中展示的分辨率。默认为
                                     ;          `{MinimumRenderWidth}x{MinimumRenderHeight},{MaximumRenderWidth}x{MaximumRenderHeight}`。
MinimumIngameWidth=640               ; integer, 游戏内最小分辨率宽度。
MinimumIngameHeight=480              ; integer, 游戏内最小分辨率高度。
MaximumIngameWidth=                  ; integer, 游戏内最大分辨率宽度（默认 int.MaxValue）。
MaximumIngameHeight=                 ; integer, 游戏内最大分辨率高度（默认 int.MaxValue）。
CustomIngameResolutions=             ; 逗号分隔的字符串，额外的游戏内分辨率。
CopyResolutionDependentLanguageDLL=true ; boolean, 复制与分辨率相关的语言 DLL。
SettingsFile=Settings.ini            ; string,  设置控件写入的设置 INI 文件名。
MPMapsPath=INI/MPMaps.ini            ; string,  多人游戏地图 INI 的路径。
CoopDifficultyINIPaths=              ; 逗号分隔的字符串，联合作战难度下拉框各选项对应的地图代码 INI
                                     ;          路径（按选项顺序）。留空时默认为
                                     ;          `INI/Map Code/Coop Difficulty Easy.ini`、
                                     ;          `INI/Map Code/Coop Difficulty Medium.ini`、
                                     ;          `INI/Map Code/Coop Difficulty Hard.ini`。路径相对于
                                     ;          游戏目录；仅在游戏模式设置 `UseDifficultyDropDown=true`
                                     ;          时使用。
UseMapsTranslationSyncSpawnIni=true  ; boolean, 把本地化的游戏模式名与地图名写入 spawn.ini 的 `UIGameMode`
                                     ;          与 `UIMapName`。取值来源为 MPMaps.ini 中游戏模式段的 `UIName`
                                     ;          与地图段的 `Description`，经 `INI:GameModes` / `INI:Maps`
                                     ;          翻译键翻译后得到。spawner 读取这两个值并在游戏内显示，而游戏
                                     ;          内没有翻译表，所以启用后游戏内的地图描述、外交对话框中的游戏
                                     ;          模式名也会是本地化的。设为 `No` 则写入未翻译名称，由客户端在
                                     ;          显示时翻译（游戏内保持原文），**同时不再写**
                                     ;          `UIGameMode.$Original` / `UIMapName.$Original`
                                     ;          （此时主键本身就是未翻译名，旁挂键多余）。默认 `true`。
UseCustomNameSyncSpawnIni=true       ; boolean, 把游戏大厅里配置的「自定义玩家名」写入 spawn.ini 的
                                     ;          `Name` 与 `[OtherN] Name`，使玩家在游戏内显示为自定义名。
                                     ;          设为 `No` 则写入大厅名，并**完全忽略**自定义名——包括重名
                                     ;          检测（此时校验的是真正会写进 spawn.ini 的大厅名，避免因
                                     ;          "用不到的冲突"阻止开局），**同时不再写** `Name.$Original`
                                     ;          / `[OtherN] Name.$Original`（此时 `Name` 本身就是大厅名）。
                                     ;          默认 `true`。
KeyboardINI=Keyboard.ini             ; string,  热键配置写入的游戏键盘 INI 文件。
KeyboardHotkeySection=               ; string,  热键使用的键盘 INI 段。RA 类型客户端默认为 "WinHotKeys"，
                                     ;          其他为 "Hotkey"。
ExtraCommandLineParams=              ; string,  传给游戏可执行文件的额外命令行参数。
BattleFSFileName=BattleFS.ini        ; string,  战斗文件系统 INI 的名称。
IgnoreBattleIni=false                ; boolean, 跳过 `INI/Battle.ini`，始终改为读取 `BattleFSFileName`
                                     ;          指定的文件。默认 `false`。适用于 `Battle.ini` 被挪作他用
                                     ;          的情况。
MapEditorExePath=FinalSun/FinalSun.exe ; string, 地图编辑器可执行文件路径（Windows）。
UnixMapEditorExePath=                ; string,  地图编辑器可执行文件路径（Unix）。默认为 MapEditorExePath。
FSIniPath=FinalSun/FinalSun.ini      ; string,  地图编辑器设置 INI 的路径。
TrustedDomains=                      ; 逗号分隔的字符串，无需确认对话框即可在默认浏览器中打开的域名。
                                     ;          示例：cncnet.org,github.com,moddb.com。
LongSupportURL=                      ; string,  支持页面 URL。
ShortSupportURL=                     ; string,  短支持页面 URL。
ChangelogURL=                        ; string,  更新日志 URL。
CreditsURL=                          ; string,  制作人员 URL。
ManualDownloadURL=                   ; string,  手册下载 URL。
ShowDevelopmentBuildWarnings=false   ; boolean, 显示开发版构建警告（标题的“开发版本”后缀、大厅红字与
                                     ;          开发版版本行）。默认 `false`。
ShowGameIconInGameList=true          ; boolean, 在游戏列表中显示游戏图标。
SaveSkirmishGameOptions=false        ; boolean, 跨会话保存上次使用的遭遇战游戏选项。
SaveCampaignGameOptions=false        ; boolean, 跨会话保存上次使用的战役游戏选项。
CreateSavedGamesDirectory=false      ; boolean, 创建存档目录。
ReplaySupport=false                  ; boolean, 为带兼容 spawner 的游戏包启用录像录制与回放。当前实现面向
                                     ;          RA2/YR，默认关闭。
ReplaysDirectory=Replays             ; string,  录像存放与读取的目录，相对于游戏目录。
ReplayFileExtension=yrrp             ; string,  录像文件的扩展名（不带前导点）。
ReleasesURL=                         ; string,  玩家下载该游戏包其他版本的页面。对无法播放或在其他版本
                                     ;          录制的录像，回放面板会提供该链接。为空时不会显示该下载链接。
DisableMultiplayerGameLoading=false  ; boolean, 禁用多人游戏加载画面。
DisplayPlayerCountInTopBar=false     ; boolean, 在顶栏显示玩家数量。
ReturnToMainMenuOnMissionLaunch=true ; boolean, 启动任务时返回主菜单。
CampaignTagSelectorEnabled=false     ; boolean, 启用战役标签选择器窗口。
CampaignGameSpeedControlEnable=false ; boolean, 在战役选择器中启用游戏速度滑块（1-7）。
UseNetPlayerSameNameRecognition=true ; boolean, 为网络玩家启用同名识别。
UseIndependentPlayerPanelINIs=false  ; boolean, 让 PlayerNameOptionsPanel / PlayerAIQuickOptionsPanel /
                                     ;          PlayerExtraOptionsPanel 各自读取独立 INI（`PlayerNameOptionsPanel.ini`
                                     ;          等）作为基础配置。默认 `false`（不读取独立文件）。
                                     ;          无论开关如何，`GameLobbyBase.ini` 都仍可配置这三个面板：
                                     ;          面板自身的段使用面板名（如 `[PlayerAIQuickOptionsPanel]`），
                                     ;          子控件段使用"面板名_控件名"前缀（如
                                     ;          `[PlayerNameOptionsPanel_btnClose]`、
                                     ;          `[PlayerAIQuickOptionsPanel_lblAIDifficulty]`），避免与大厅控件
                                     ;          重名；大厅 INI 中的设置会覆盖独立文件里的同名设置。
CustomMissionPath=Maps/CustomMissions ; string, 存放玩家自制地图的文件夹。
CustomMissionSupplementEnable=true   ; boolean, 复制自定义任务补充文件的总开关。
CustomMissionSupplementEnable.Battle=true ; boolean, Battle.ini 任务的开关。默认为 CustomMissionSupplementEnable。
CustomMissionSupplementEnable.Custom=true  ; boolean, 自定义任务的开关。默认为 CustomMissionSupplementEnable。
CustomMissionSupplementFile0Extension=csf ; string, 补充文件 0 的扩展名。
CustomMissionSupplementFile0CopyAs=stringtable99.csf ; string, 补充文件 0 的目标文件名（存在
                                     ;          Extension 键时必填）。
CustomMissionSupplementFile1Extension=pal ; ...
CustomMissionSupplementFile1CopyAs=custommission.pal ; ...
CustomMissionSupplementFile2Extension=shp ; ...
CustomMissionSupplementFile2CopyAs=custommission.shp ; ...
; 补充文件在游玩自定义任务时复制到游戏文件夹。
; 编号缺失时迭代停止；每个 Extension 值必须唯一，
; 存在 Extension 时 CopyAs 必填（缺少 CopyAs 或
; 扩展名重复会抛出 ClientConfigurationException）。
CopyMissionsToSpawnmapINI=true       ; boolean, 将任务的 `[GameMissionConfig]` 写入 spawnmap.ini。
CopyMissionsToSpawnmapINI.Battle=true  ; boolean, Battle.ini 任务的逐任务覆盖。
CopyMissionsToSpawnmapINI.Custom=true  ; boolean, 自定义任务的逐任务覆盖。
AllowedCustomGameModes=Standard,Custom Map ; 逗号分隔的字符串，允许出现自定义（非官方）地图的游戏模式。
                                     ;          官方地图不受影响。
InactiveHostWarningMessageSeconds=0  ; integer, 警告挂机房主之前的秒数。
InactiveHostKickSeconds=0            ; integer, 踢出挂机房主之前的额外秒数（总计 = 踢出 + 警告）。
SkillLevelOptions=Any,Beginner,Intermediate,Pro ; 逗号分隔的字符串，难度等级选项。
DefaultSkillLevelIndex=0             ; integer, 默认难度等级索引（夹紧到选项列表范围）。
CompatibilityCheckExecutables=       ; 逗号分隔的字符串，检查 DirectDraw 兼容模式问题的可执行文件。
                                     ;          示例：CnCNetYRLauncher.exe,gamemd.exe,gamemd-spawn.exe。
DisallowJoiningIncompatibleGames=false ; boolean, 阻止加入不同游戏版本的房间。
UseClientRandomStartLocations=false  ; boolean, 让客户端随机化起始位置。
AllowedAllAspectsWindow.INItializable=true ; boolean, 在窗口上启用表达式属性（$X、$Y、...）。
UselbMissionDescription=false        ; boolean, 让战役选择器中的任务描述可滚动。
DefaultFrameSendRate=7               ; integer, 写入 spawn.ini 的默认 FrameSendRate。
DefaultProtocolVersion=2             ; integer, 写入 spawn.ini 的默认 Protocol。
DefaultMaxAhead=0                    ; integer, 写入 spawn.ini 的默认 MaxAhead。
CnCNetLiveStatusIdentifier=cncnet5_ts ; string, 用于 CnCNet 在线状态的身份标识。
```

#### `[AutoMapOverlays]`

`[AutoMapOverlays]` 定义地图预览上的自动建筑图标：客户端读取地图文件中的建筑数据，为匹配的建筑在预览图上绘制图标（例如油井、科技建筑）。该段可选，缺失时不会生成任何自动图标。

```ini
[AutoMapOverlays]
0=CAOILD,oilderrick.png,Neutral,0,0,true
1=TECH*,techbuilding.png,,0,0
```

每个条目的键名任意（通常使用 `0`、`1`、`2`…），值的格式为：

`BuildingID,ImageFile,OwnerFilter,CellOffsetX,CellOffsetY[,Toggleable]`

- `BuildingID` — 地图 `[Structures]` 段中的建筑类型 ID（如 `CAOILD`），不区分大小写；以 `*` 结尾时按前缀匹配（`TECH*` 匹配所有以 `TECH` 开头的建筑 ID）。
- `ImageFile` — 绘制到预览图上的图标文件名，按客户端资源搜索路径加载（通常放在 `Resources` 或主题目录）。
- `OwnerFilter` — 仅匹配该拥有者的建筑（不区分大小写，如 `Neutral`）；留空表示匹配任意拥有者。
- `CellOffsetX`、`CellOffsetY` — 放置前加到建筑单元格坐标上的偏移，用于让图标与建筑更好对齐。
- `Toggleable` — 可选，默认 `false`。为 `true` 时图标受用户设置 `Settings.ini` `[Video]` `DisplayToggleableExtraTextures` 与地图预览右上角的图标切换按钮控制。

实现细节：

- 目前仅支持 Tiberian Sun / Red Alert 2 地图格式：地形高度从 `[IsoMapPack5]` 读取，建筑从 `[Structures]` 读取；图标按建筑所在单元格的地形高度绘制，因此高台上的建筑位置正确。
- 地图文件大小或修改时间变化时会重新读取；解析结果带缓存，无法读取的地图只记录日志，不影响地图列表加载。
- 自动图标与 `MPMaps.ini` 中手动定义的 `ExtraTextureN` 图标会合并绘制，两者的 `Toggleable` 图标共享同一个显示开关。
- 等距预览的格子尺寸由 `[Settings]` 的 `UseIsometricCells`、`MapCellSizeX`/`MapCellSizeY` 控制。

#### `[Translations]`

```ini
[Translations]
TranslationIniName=Translation.ini    ; string, 翻译 INI 文件名（支持逗号分隔的列表）。
TranslationsFolder=Resources/Translations ; string, 存放翻译文件的文件夹。
GameFileX=path/to/source.file,path/to/destination.file[,checked] ; 翻译游戏文件。`X` 是任意文本。
                                     ;          `checked` 必须字面为 `CHECKED`。语法无效会抛出
                                     ;          IniParseException。
```

#### `[Themes]`

```ini
[Themes]
0=ThemeName,Themes/ThemePath ; 索引 -> 主题名称与相对路径。
```

#### `[UserDefaults]`

```ini
[UserDefaults]
BorderlessWindowedClient=true ; boolean, 无边框窗口模式的默认值。
IntegerScaledClient=false     ; boolean, 整数缩放选项的默认值。
WriteInstallationPathToRegistry=true ; boolean, 将安装路径写入注册表。
```

### DTACnCNetClient.ini



客户端逐用户设置文件（`ClientCore/ClientConfiguration.cs`），位于资源目录。它定义 UI 颜色、提示行为、音频冷却时间以及常量表。

#### `[General]`

```ini
[General]
MainMenuThemePath=               ; string,  主菜单资源的前缀子路径，例如 "Themes/MyriaDimensionTheme"。
MainMenuTheme=mainmenu           ; string,  空格分隔的主菜单主题列表；随机选择一个。
AlphaRate=0.005                  ; float,   控件默认每 100 毫秒的透明度变化率。
CheckBoxAlphaRate=0.05           ; float,   复选框默认每 100 毫秒的透明度变化率。
IndicatorAlphaRate=0.05          ; float,   指示器默认每 100 毫秒的透明度变化率。
UILabelColor=0,0,0               ; color,   标签默认文本颜色。
HintTextColor=128,128,128        ; color,   提示文本颜色。
DisabledButtonColor=108,108,108  ; color,   禁用按钮的文本颜色。
AltUIColor=255,255,255           ; color,   备用 UI 颜色。
ButtonHoverColor=255,192,192     ; color,   按钮悬停颜色。
AltUIBackgroundColor=196,196,196 ; color,   备用 UI 背景颜色。
WindowBorderColor=128,128,128    ; color,   窗口边框颜色。
PanelBorderColor=255,255,255     ; color,   面板边框颜色。
ListBoxHeaderColor=255,255,255   ; color,   列表框表头文本颜色。
ListBoxFocusColor=64,64,168      ; color,   列表框焦点/高亮颜色。
HoverOnGameColor=32,32,84        ; color,   游戏列表中游戏的悬停颜色。
DefaultChatColor=0,255,0         ; color,   默认聊天消息颜色。
AdminNameColor=255,0,0           ; color,   聊天中管理员名称颜色。
PrivateMessageOtherUserColor=196,196,196 ; color, 收到的私信颜色。
PrivateMessageColor=128,128,128  ; color,   发送的私信颜色。
DefaultPersonalChatColorIndex=0  ; integer, 默认个人聊天颜色索引。
MapPreviewNameBackgroundColor=0,0,0,144 ; color, 地图预览名称背景。
MapPreviewNameBorderColor=128,128,128,128 ; color, 地图预览名称边框。
StartingLocationHoverColor=255,255,255,128 ; color, 起始位置悬停 remap 颜色。
StartingLocationsUsePlayerRemapColor=false ; boolean, 起始位置使用玩家的 remap 颜色。
DropDownScrollBarThumbColor=     ; color,   下拉框滚动条滑块颜色。默认：空（未设置），回退到 `AltUIColor`；
                                 ;          拖动滑块时使用 `ListBoxFocusColor`。控件级覆盖：下拉框上的
                                 ;          `ScrollBarThumbColor`。
DropDownScrollBarTrackColor=     ; color,   下拉框滚动条轨道颜色。默认：空（未设置），回退到下拉框控件自身的
                                 ;          `BackColor`。控件级覆盖：`ScrollBarTrackColor`。
DropDownScrollBarBorderColor=    ; color,   下拉框滚动条边框颜色。默认：空（未设置），回退到下拉框控件自身的
                                 ;          `BorderColor`。控件级覆盖：`ScrollBarBorderColor`。
ToolTipFontIndex=0               ; integer, 提示使用的字体索引。
ToolTipOffsetX=0                 ; integer, 提示的水平偏移。
ToolTipOffsetY=0                 ; integer, 提示的垂直偏移。
ToolTipMargin=4                  ; integer, 提示的像素边距。
ToolTipDelay=0.67                ; float,   提示出现前的秒数。
ToolTipAlphaRate=4.0             ; float,   提示每秒淡入速度。
```

#### `[Audio]`

```ini
[Audio]
SoundGameLobbyJoinCooldown=0.25     ; float, 游戏大厅加入音效之间的最小秒数。
SoundGameLobbyLeaveCooldown=0.25    ; float, 离开音效之间的最小秒数。
SoundMessageCooldown=0.25           ; float, 大厅聊天消息音效之间的最小秒数。
SoundPrivateMessageCooldown=0.25    ; float, 私信音效之间的最小秒数。
SoundGameLobbyGetReadyCooldown=5.0  ; float, "准备就绪" 音效之间的最小秒数。
SoundGameLobbyReturnCooldown=1.0    ; float, "返回" 音效之间的最小秒数。
```

#### `[ParserConstants]` / `[SameNameConstants]`

参见常量。

### Settings.ini（UserINISettings）

逐用户设置文件（`ClientCore/Settings/UserINISettings.cs`），写入 `SettingsFile`（默认 `Settings.ini`，
键为 `ClientDefinitions.ini` `[Settings]` 中的 `SettingsFile`）**位于游戏目录**（`ProgramConstants.GamePath`）。
它持久化用户选项，也是 `Setting*` 控件（参见 XNAOptionsPanel 控件）使用的存储。当资源目录存在
`UserDefaults.ini` 时，会先加载它作为基础，再在其上合并用户文件（用户值优先）。重要键：

```ini
[Audio]
PlayMainMenuMusic=true             ; boolean, 播放主菜单音乐。默认 `true`。
ScoreVolume=0.7                    ; float,   分数音量。默认 `0.7`。RA 读取 `[Options] ScoreVolume`。
SoundVolume=0.7                    ; float,   音效音量。默认 `0.7`。RA 读取 `[Options] Volume`。
VoiceVolume=0.7                    ; float,   语音音量。默认 `0.7`。
IsScoreShuffle=true                ; boolean, 随机播放分数音乐。默认 `true`。
ClientVolume=1.0                   ; float,   客户端音量倍率。默认 `1.0`。
StopMusicOnMenu=true               ; boolean, 返回主菜单时停止音乐。默认 `true`。
StopGameLobbyMessageAudio=true     ; boolean, 游戏大厅消息时停止音频。默认 `true`。
ChatMessageSound=true              ; boolean, 聊天消息时播放提示音。默认 `true`。

[Video]
EnableBackgroundVideo=false        ; boolean, 主菜单背景视频的总开关。默认 `false`。`MainMenu` 在启动播放前
                                   ;          会检查该值，为 `No` 时整个功能禁用。由显示选项面板中的
                                   ;          "Enable Background Video" 复选框读写；修改后需要重启客户端。
                                   ;          仅在硬门控 `AllowMainMenuBackgroundVideo`（`ClientDefinitions.ini`
                                   ;          `[Settings]`，默认 `No`）启用时生效。
EnableBackgroundVideoSound=false   ; boolean, 启用背景视频的音轨。默认 `false`。
WindowedMode=                      ; boolean, 窗口模式（键名来自 `WindowedModeKey`，默认 `Video.Windowed`）。
NoWindowFrame=                     ; boolean, 无边框窗口模式。
BorderlessWindowedClient=true      ; boolean, 无边框窗口客户端选项的默认值。
IntegerScaledClient=false          ; boolean, 整数缩放选项的默认值。
ScreenWidth=1024                   ; integer, 游戏内屏幕宽度。默认 `1024`。RA 使用 `[Options] Width`。
ScreenHeight=768                   ; integer, 游戏内屏幕高度。默认 `768`。RA 使用 `[Options] Height`。
ClientFPS=60                       ; integer, 客户端帧率。默认 `60`。
DisplayToggleableExtraTextures=true; boolean, 显示可切换的额外纹理。默认 `true`。
ForceLowestDetailLevel=false       ; boolean, 强制最低细节等级。默认 `false`。
UseGraphicsPatch=true              ; boolean,（仅 TS）使用图形补丁。默认 `true`。
VideoBackBuffer=false              ; boolean,（非 TS）渲染到视频后台缓冲。默认 `false`。

[Fonts]
UseTTFFonts=true                   ; boolean, 启用来自 `Fonts.ini` 的 TrueType（TTF）字体渲染。默认 `true`。
                                   ;          为 `false` 时，客户端跳过 `Fonts.ini`，回退使用旧式 `SpriteFontN.xnb`
                                   ;          资源（降低内存/渲染开销）。由显示选项面板中的 "Use TrueType Fonts"
                                   ;          复选框切换；需要重启客户端。

[Options]
GameSpeed=1                        ; integer, 游戏内速度设置。
DetailLevel=2                      ; integer, 细节等级。默认 `2`。
Translation=                       ; string,  翻译语言代码。默认：内置语言代码。
TranslationGameFilesVersion=       ; string,  翻译游戏文件的版本标记。默认空。
ScrollRate=3                       ; integer, 地图滚动速率。默认 `3`。
DragDistance=4                     ; integer, 拖拽距离。默认 `4`。
CustomDragDistance=0               ; integer, 固定拖拽距离覆盖（像素，0 = 自动缩放）。默认 `0`。
DoubleTapInterval=30               ; integer, 双击间隔（毫秒）。默认 `30`。
Win8Compat=No                      ; string,  Windows 8 兼容模式。默认 `No`。
CheckforUpdates=true               ; boolean, 启动时检查更新。默认 `true`。
PrivacyPolicyAccepted=false        ; boolean, 是否已接受隐私政策。默认 `false`。
IsFirstRun=true                    ; boolean, 是否为首次运行。默认 `true`。
CustomComponentsDenied=false       ; boolean, 是否拒绝了安装自定义组件。默认 `false`。
Difficulty=1                       ; integer, 战役难度。默认 `1`。
ScrollDelay=4                      ; integer, 滚动延迟。默认 `4`。
MinimizeWindowsOnGameStart=true    ; boolean, 游戏启动时最小化其他窗口。默认 `true`。
AutoRemoveUnderscoresFromName=true ; boolean, 从玩家名称中移除下划线。默认 `true`。
GenerateTranslationStub=false      ; boolean, 生成翻译 stub 文件。默认 `false`。
GenerateOnlyNewValuesInTranslationStub=false ; boolean, 仅向翻译 stub 写入新值。默认 `false`。
TranslationStubNotificationLevel=1 ; integer, 生成的翻译 stub 中写入哪些缺失键。
                                   ;          1 = 仅默认可本地化值（默认），2 = verbose，额外包含尺寸/位置等
                                   ;          低优先级值。
WriteInstallationPathToRegistry=   ; boolean, 把安装路径写入注册表。

[MultiPlayer]
Theme=                             ; string,  客户端主题名称。默认：第一个可用主题。
Handle=                            ; string,  玩家昵称/名称。默认空。
CustomPlayerName=                  ; string,  玩家的自定义游戏内名称，在游戏大厅玩家名称选项
                                   ;          （[PlayerNameOptions]）启用自定义名称时使用。
ChatColor=-1                       ; integer, 聊天颜色。默认 `-1`。
LANChatColor=-1                    ; integer, LAN 聊天颜色。默认 `-1`。
PingCustomTunnels=true             ; boolean, 检测非官方（自定义）隧道。默认 `true`。
PlaySoundOnGameHosted=true         ; boolean, 主持游戏时播放提示音。默认 `true`。
SkipConnectDialog=false            ; boolean, 跳过连接对话框。默认 `false`。
PersistentMode=false               ; boolean, 持久模式。默认 `false`。
AutomaticCnCNetLogin=false         ; boolean, 自动登录 CnCNet。默认 `false`。
DiscordIntegration=true            ; boolean, 启用 Discord 集成。默认 `true`。
SteamIntegration=true              ; boolean, 启用 Steam 集成。默认 `true`。
AllowGameInvitesFromFriendsOnly=false ; boolean, 只允许好友的游戏邀请。默认 `false`。
NotifyOnUserListChange=true        ; boolean, 用户列表变化时通知。默认 `true`。
DisablePrivateMessagePopups=false  ; boolean, 禁用私聊消息弹窗。默认 `false`。
DisableMainMenuHotkeys=true        ; boolean, 禁用主菜单快捷键。默认 `true`。
AllowPrivateMessagesFromState=1    ; integer, 允许谁发来私聊消息。1 = 所有人（默认）、2 = 仅好友、
                                   ;          3 = 无人、4 = 仅当前频道。
EnableMapSharing=true              ; boolean, 启用地图共享。默认 `true`。
AlwaysDisplayTunnelList=false      ; boolean, 始终显示隧道列表。默认 `false`。
PreferredCnCNetTunnel=             ; string,  偏好的 CnCNet 隧道地址（由"保存为默认"隧道按钮写入）。
TunnelMode=1                       ; integer, 隧道模式。0 = Static (V3)、1 = Dynamic (V3，默认)、
                                   ;          2 = Legacy (V2)。
EnableP2P=false                    ; boolean, 是否允许把动态 V3 隧道升级为玩家之间的直接
                                   ;          P2P 连接。默认 `false`。
MapSortState=0                     ; integer, 地图列表排序状态。默认 `0`。
SearchAllGameModes=false           ; boolean, 在所有游戏模式中搜索。默认 `false`。

[Compatibility]
Renderer=                          ; string,  渲染器覆盖。默认空。

[Phobos]
CampaignDefaultGameSpeed=4         ; integer, 默认战役游戏速度。默认 `4`。

[ClientLogs]
MaxKeptLogFiles=20                 ; integer, 保留的带时间戳旧客户端日志文件数量上限。默认 `20`；
                                   ;          0 = 不限。
MaxLogFolderSizeMB=50              ; integer, 旧客户端日志文件的合计大小上限（MB）。默认 `50`；0 = 不限。

[GameLogs]
MaxGameLogAgeDays=7                ; integer, 删除超过这么多天未写入的游戏日志条目。默认 `7`；
                                   ;          0 = 不按时间删除。
MaxGameLogFolderSizeMB=0           ; integer, 游戏自身 `debug` 文件夹的合计大小上限（MB），
                                   ;          最旧的优先删除。默认 `0`（不限）。

[SavedGames]
MaxKeptSavedGames=0                ; integer, 单人存档数量上限。默认 `0`（不限）。
MaxSavedGameFolderSizeMB=0         ; integer, 单人存档的合计大小上限（MB）。默认 `0`（不限）。

[Replays]                          ; 仅在 ClientDefinitions.ini 中 `ReplaySupport=true` 时使用。
RecordReplays=true                 ; boolean, 把玩家的对局录制为录像。默认 `true`。
MaxKeptReplays=50                  ; integer, 录像数量上限。默认 `50`；0 = 不限。
MaxReplayFolderSizeMB=2048         ; integer, 录像的合计大小上限（MB），最旧的优先删除。
                                   ;          默认 `2048`；0 = 不限。
ReplayKeyframeStorageLimitMB=512   ; integer, 回放时写入的跳转关键帧大小上限（MB）。默认 `512`；0 = 不限。
PlaybackShroudEnabled=false        ; boolean, 隐藏被观看玩家视野之外的区域（启用黑幕）。默认 `false`。
PlaybackFollowCamera=true          ; boolean, 保持镜头在录像中的视角，而不允许玩家自由移动。
                                   ;          默认 `true`。
PlaybackShowSelections=true        ; boolean, 高亮被观看玩家当时选中的单位。默认 `true`。
PlaybackSpectator=true             ; boolean, 以旁观者身份观看（可见全图），而非透过某位玩家的视角。
                                   ;          默认 `true`。
PlaybackShowChatAndBeacons=true    ; boolean, 播放聊天消息、信标与嘲讽。默认 `true`。
PlaybackGameSpeed=0                ; integer, 播放速率（FPS，取自速度档位表）；0 = 按录制速度。
                                   ;          默认 `0`。
PlaybackKeyframeInterval=750       ; integer, 跳转检查点之间的帧数，用于加快拖动定位
                                   ;          （值越小越好）；0 = 不设检查点。默认 `750`。

[GameFilters]
SortState=0                        ; integer, 游戏列表排序状态。默认 `0`。
ShowFriendGamesOnly=false          ; boolean, 只显示好友游戏。默认 `false`。
HideLockedGames=false              ; boolean, 隐藏锁定的游戏。默认 `false`。
HidePasswordedGames=false          ; boolean, 隐藏带密码的游戏。默认 `false`。
HideIncompatibleGames=false        ; boolean, 隐藏不兼容的游戏。默认 `false`。
MaxPlayerCount=8                   ; integer, 最大玩家数过滤（2-8）。默认 `8`。

[GameOptionFilters]
ControlName=1                      ; integer, 按选项过滤（键 = 游戏大厅控件名）。复选框 0 = 关、1 = 开；
                                   ;          下拉框为所选选项索引。键缺失表示"全部"（不过滤）。

[Channels]
ChannelName=Yes                    ; boolean, 该频道/游戏是否被关注（键 = 频道名）。

[FavoriteMaps]
0=MAPSHA1:GAMEMODE                 ; string,  收藏地图条目（`mapSHA1:gameMode`）。旧式基于名称的条目
                                   ;          在使用时会迁移为基于 SHA1 的条目。
```

游戏日志指游戏自身的 `debug` 文件夹（Ares、Phobos、spawner 的日志，以及崩溃和不同步的快照文件夹），当 `ClientGameType` 为 `Ares` 时在客户端启动时清理。每个日志文件或快照文件夹都整体保留或整体删除，应用大小上限时始终保留最新的。游戏包可以在 `Resources/UserDefaults.ini` 中提供初始值；已有的用户设置优先。

`SettingCheckBox`/`SettingDropDown` 控件按 `SettingSection`（见 `[CustomSettings]`）保存，键名为
`CONTROLNAME_Checked` / `CONTROLNAME_Value` / `CONTROLNAME_SelectedIndex`，取决于写入模式。

游戏类型差异：RA 的屏幕尺寸键（`Width`/`Height`）与音量键（`ScoreVolume`/`Volume`）位于 `[Options]` 而非
`[Video]`/`[Audio]`，保存时还会额外写入 `[Options] MultiplayerScoreVolume` 镜像；TS 的后台缓冲键为
`UseGraphicsPatch` 而非 `VideoBackBuffer`。`[GameFilters]`、`[GameOptionFilters]`、`[Channels]` 与
`[FavoriteMaps]` 段由游戏列表与大厅过滤界面使用。

**隧道设置**

`[MultiPlayer]` 段的隧道设置（`TunnelMode` / `EnableP2P`）用于选择房间使用的隧道模式：

- **Dynamic (V3)**（默认）：客户端自动为每对玩家协商出最佳隧道，主持人不需手动选择隧道。
- **Static (V3)**：使用一条由主持人手动选择的 V3 隧道。
- **Legacy (V2)**：保留旧版手动 V2 隧道选择行为——这是 2.14.0 之前版本唯一的行为。

玩家可以在开房窗口的"隧道模式"下拉框中为单局游戏选择模式，或在选项窗口的 CnCNet 选项页中通过"主持时的隧道模式"更改自己的默认模式。启用直接 P2P 连接会把每位玩家的 IP 地址分享给游戏会话内的其他玩家，因此启用该选项时客户端会显示警告。相关协议调参见 [NetworkDefinitions.ini](#networkdefinitionsini) 的 `[V3TunnelNegotiation]` 与 `[V3Matchmaking]`。

### Renderers.ini

管理客户端可供选择的游戏渲染器（DirectDraw 包装器）。文件位于客户端资源目录。设置界面中的渲染器下拉列表由此文件驱动，用户选择写入 `Settings.ini` 的 `Renderer` 键（值为渲染器内部名）。切换渲染器时，客户端会清理旧渲染器放入游戏目录的文件，再应用新渲染器的文件（`ddraw.dll`、配置文件、附加文件等）。相关代码：`DXMainClient/Domain/DirectDrawWrapperManager.cs`、`DirectDrawWrapper.cs`。

```ini
[Renderers]            ; 声明可用的渲染器。键名本身无意义，值为渲染器内部名（internalName）；
0=CnC-DDRAW            ; 每个条目必须存在同名的渲染器配置段。
1=Default

[DefaultRenderer]      ; 按操作系统指定默认渲染器。键 = OSVersion 枚举名，值 = 内部名。
UNKNOWN=Default
WINXP=Default
WINVISTA=CnC-DDRAW
WIN7=CnC-DDRAW
WIN810=CnC-DDRAW
UNIX=Default

[CnC-DDRAW]            ; 渲染器配置段，段名 = 内部名。
UIName=CnC-DDRAW       ; string,  设置界面显示的渲染器名称。默认 "Unnamed renderer"。
DLLName=cnc-ddraw.dll  ; string,  资源目录中要作为游戏目录 `ddraw.dll` 使用的文件。空 = 不使用包装器。
ResConfigFileName=cnc-ddraw.ini ; string, 配置文件的源文件名（资源目录）。默认取 `ConfigFileName`。
ConfigFileName=ddraw.ini       ; string, 复制到游戏目录的配置文件名。若目标文件已存在则不覆盖。
AdditionalFiles=       ; 逗号分隔的附加文件列表（一并复制到游戏目录；切换渲染器时一并清理）。
UseQres=true           ; boolean, 是否使用 qres.dat 将桌面分辨率设为 16 位色。默认 `true`。
SingleCoreAffinity=true; boolean, 是否给游戏进程设置单核 CPU 亲和性。默认 `true`。
Hidden=false           ; boolean, 为 `true` 时从渲染器选择列表隐藏该项。
WindowedModeSection=   ; string,  若设置，窗口化设置将写入该渲染器配置文件中的此段（而不是游戏常规
                       ;          设置 INI）。
WindowedModeKey=       ; string,  与 `WindowedModeSection` 配合的窗口化设置键名。
BorderlessWindowedModeKey=  ; string, 与 `WindowedModeSection` 配合的无边框窗口设置键名。
IsBorderlessWindowedModeKeyReversed=false ; boolean, 反转无边框设置的布尔含义（"false"=开启）。
IsDxWnd=false          ; boolean, 兼容旧版客户端的简写：等价于
                       ;          WindowedModeSection=DxWnd、WindowedModeKey=RunInWindow、
                       ;          BorderlessWindowedModeKey=NoWindowFrame。
DisallowedOperatingSystems= ; 逗号分隔的 OSVersion 枚举名，声明此渲染器不兼容的操作系统（这些系统
                       ;          的选择列表中不显示该项）。
```

> 说明：`DLLName` / `ResConfigFileName` / `AdditionalFiles` 支持资源目录下的子路径（如 `DLLName=Renderers\my.dll` → 从 `Resources\Renderers\my.dll` 读取，复制后仍放入游戏根目录）。`OSVersion` 枚举取值：`UNKNOWN | WINXP | WINVISTA | WIN7 | WIN810 | UNIX`。若资源目录缺少 `[Renderers]` 段或当前操作系统缺少默认渲染器，客户端启动时会抛出配置异常。

### NetworkDefinitions.ini

如果资源目录存在 `NetworkDefinitions.local.ini`，则它会被用来**取代** `NetworkDefinitions.ini`（用户覆盖；日志会确认加载了哪一个）。



```ini
[Settings]
CnCNetTunnelListURL=      ; string, CnCNet 隧道列表的 URL。
CnCNetPlayerCountURL=     ; string, CnCNet 玩家数量 API 的 URL。
CnCNetMapDBDownloadURL=   ; string, 地图数据库下载 API 的 URL。
CnCNetMapDBUploadURL=     ; string, 地图数据库上传 API 的 URL。
DisableDiscordIntegration=false ; boolean, 禁用 Discord 集成。
P2PStunServers=                 ; 逗号分隔的 STUN 服务器列表，用于 P2P 候选收集
                                ; （仅当 [MultiPlayer] `EnableP2P=true` 时使用）。默认空。

[IRCServers]
0=irc.server.example ; IRC 服务器地址；每个非空值都会被添加。
```

**V3 隧道协商（[V3TunnelNegotiation]）与配对（[V3Matchmaking]）调参**

`NetworkDefinitions.ini` 中的以下两段用于调节 V3 隧道协商协议（dynamic V3 / 静态 V3 的隧道选择与保活）与配对（matchmaking，候选房间/对端挑选）行为。默认值已按官方服务器与常见网络调优，通常无需修改；仅在自建网络环境或排查联机问题时按需调整。代码：`ClientCore/ClientConfiguration.cs`（各属性名 = 键名），消费方为 `TunnelHandler`、`NegotiationDataManager`、`CnCNetGameLobby`。

```ini
[V3TunnelNegotiation]
NonDeciderTotalTimeoutMs=20000          ; integer, 非决策方整体协商超时（毫秒）。默认 20000。
ConnectedPhaseTimeoutMs=15000           ; integer, 已连接阶段的超时。默认 15000。
ConnectedPhaseTimeoutSyncedMs=5000      ; integer, 已连接（已同步）阶段的超时。默认 5000。
DeciderPingPhaseTimeoutMs=12000         ; integer, 决策方测速阶段的超时。默认 12000。
PingsPerTunnel=10                       ; integer, 每个隧道在各阶段的 ping 次数。默认 10。
PingTimeoutMs=1000                      ; integer, 单次隧道 ping 超时。默认 1000。
P2PPingsPerTunnel=6                     ; integer, P2P 阶段每隧道的 ping 次数。默认 6。
P2PPingTimeoutMs=1000                   ; integer, P2P ping 超时。默认 1000。
NonDeciderConnectedIntervalMs=500       ; integer, 非决策方已连接状态的确认间隔。默认 500。
P2PCandidateExchangeTimeoutMs=3000      ; integer, P2P 候选交换超时。默认 3000。
P2PCandidateSendCount=3                 ; integer, 每轮发送的 P2P 候选数量。默认 3。
P2PCandidateSendIntervalMs=150          ; integer, P2P 候选发送间隔。默认 150。
P2PUpgradeNonDeciderTimeoutMs=10000     ; integer, 非决策方等待 P2P 升级的超时。默认 10000。
P2PUpgradeConnectedTimeoutMs=3000       ; integer, 已连接方等待 P2P 升级的超时。默认 3000。
TunnelChoiceRetryIntervalMs=1000        ; integer, 隧道选择失败后的重试间隔。默认 1000。
NonDeciderAckLingerRetries=3            ; integer, 非决策方 ACK 停留重试次数。默认 3。
TunnelChoiceMaxRetries=10               ; integer, 隧道选择的最大重试次数。默认 10。
EarlySelectionThreshold=0.8             ; double,  早期选择的得分阈值（0-1）。默认 0.8。
PacketLossWeight=10                     ; integer, 分数计算中的丢包权重。默认 10。
CurrentTunnelPingIntervalSeconds=20.0   ; double,  当前隧道的常规 ping 间隔（秒）。默认 20.0。
CyclesPerTunnelListRefresh=3            ; integer, 每 N 个周期刷新一次隧道列表。默认 3。
TunnelFailedPingAmountMs=2000           ; integer, 判定隧道失败的 ping 阈值时长（毫秒）。默认 2000。
TunnelFailedConsecutivePings=2          ; integer, 判定隧道失败所需的连续失败次数。默认 2。
RetainedPingFailures=2                  ; integer, 保留的 ping 失败计数。默认 2。
KeepAliveIntervalSeconds=15.0           ; double,  保活消息间隔（秒）。默认 15.0。
KeepAliveTickSeconds=5.0                ; double,  保活计时器滴答间隔（秒）。默认 5.0。
KeepAliveMaxMisses=3                    ; integer, 保活最大未响应次数（超过判定失联）。默认 3。
ProbeReplyCacheSeconds=5.0              ; double,  探测应答缓存时长（秒）。默认 5.0。

[V3Matchmaking]
Enabled=true                    ; boolean, 启用 V3 配对。默认 `true`。
CandidateCount=6                ; integer, 候选数量。默认 6。
DiversitySlots=1                ; integer, 多样性槽位数（强制不同隧道的候选数）。默认 1。
CapacityThreshold=0.85          ; double,  容量阈值（0-1），超过则不再加入候选。默认 0.85。
ExchangeTimeoutMs=10000         ; integer, 配对信息交换超时。默认 10000。
RetryIntervalMs=400             ; integer, 配对重试间隔。默认 400。
FallbackCandidateCount=8        ; integer, 回退候选数量。默认 8。
FallbackDeterministicSlots=4    ; integer, 回退确定性槽位数。默认 4。
HandshakeFailureThreshold=2     ; integer, 握手失败阈值。默认 2。
```

### MPMaps.ini



游戏模式在 `MPMaps.ini` 的 `[GameModes]` 段中定义。每个游戏模式都可以有一个同名配置段。

```ini
[GameModes]
0=Standard
1=No Bases
2=Infantry Only

[Standard]
UIName=Standard
; 游戏模式属性...
```

多人游戏地图列表与别名在另外两个段中定义：

```ini
[MultiMaps]
0=Maps/MyMap          ; 地图条目：N = 地图文件相对于游戏根目录的路径（不含扩展名）。
1=Maps/AnotherMap

[GameModeAliases]
MyAlias=Standard,Infantry Only ; 别名 -> 逗号分隔的真实游戏模式名列表。别名在 UI 中作为一个模式，
                                ;          实际展开为所列模式。
```

- **`[MultiMaps]`** — 官方多人游戏地图列表的入口。每个值都是相对于游戏根目录的地图路径，不含 `.map` 扩展名
  （扩展名由 `ClientDefinitions.ini` `[Settings]` 的 `MapFileExtension` 追加）。缺少该段则官方地图列表加载失败。
  每个地图条目也可以用同名段定义任意[地图属性](#地图属性)。
- **`[GameModeAliases]`** — 把别名映射到一个或多个真实游戏模式名（逗号分隔）。在 UI 中选择该别名等同于选择所列模式。

#### 游戏模式属性



```ini
[GAME_MODE_NAME]                       ; GameMode
UIName=                                ; string,  显示名称。默认为段名。
MinPlayersOverride=                    ; integer, 最小玩家数的覆盖值。
MaxPlayersOverride=                    ; integer, 最大玩家数的覆盖值。
DisallowedPlayerSides=                 ; 逗号分隔的整数，任何玩家都不能选择的阵营索引。
DisallowedHumanPlayerSides=            ; 逗号分隔的整数，人类玩家不能选择的阵营索引。
DisallowedComputerPlayerSides=         ; 逗号分隔的整数，AI 玩家不能选择的阵营索引。
DisallowedPlayerColors=                ; 逗号分隔的整数，任何玩家都不能选择的颜色索引。
DisallowedPlayerSides.StartN=          ; 逗号分隔的整数，按起始位置的阵营限制（与全局列表取并集）。
DisallowedPlayerColors.StartN=         ; 逗号分隔的整数，按起始位置的颜色限制。
ForcedOptions=                         ; string,  一个 INI 段的名称，其键成为强制的复选框/下拉框值。
ForcedSpawnIniOptions=                 ; string,  一个 INI 段的名称，其键值对写入 spawn.ini 的
                                       ;          [Settings]。默认为 `{Name}ForcedSpawnIniOptions`。
MapCodeIniName=                        ; string,  `INI/Map Code/` 中地图代码 INI 文件的名称。默认为
                                       ;          `{Name}.ini`。别名：MapCodeININame。
RandomizedMapCodeIniNames=             ; 逗号分隔的字符串，额外的随机化地图代码 INI 名称。别名：
                                       ;          RandomizedMapCodeININames。
RandomizedMapCodesCount=1              ; integer, 要挑选的随机化地图代码数量。
MissionIniOptions=Spawn:A1:S1,Map:A2:S2 ; 逗号分隔的 `方向:源段:目标段` 映射。将 MPMaps.ini 中源段的全部键值对复制到
                                        ;          spawn.ini（`Spawn`）或 spawnmap.ini（`Map`）的目标段。默认：无。
```

#### GameModeMapBase 属性



以下属性由地图（`MPMaps.ini` 的地图段）与游戏模式共用。当地图和游戏模式同时定义同一属性时，除非另有说明，地图值优先。

`MissionIniOptions` 可以同时配置在游戏模式段和 `MPMaps.ini` 地图段中。优先级从低到高为：**`MPMaps.ini` 中的 GameMode 段 < `MPMaps.ini` 地图段 < 自定义 `.map` 文件的 `[Basic]` 段**。所有已配置的映射都会按此顺序应用；高优先级映射只有在写入相同目标段、相同键时才覆盖低优先级映射，其他键会保留。源段从定义该映射的同一文件读取：GameMode 段和 `MPMaps.ini` 地图段使用 `MPMaps.ini`，`[Basic]` 使用 `.map` 文件。

```ini
; 地图段键：
[MAP_NAME]
ClientMinPlayer=                      ; integer,  最小玩家数（客户端侧）。备用键名：`MinPlayers`、`MinPlayer`。
ClientMaxPlayer=                      ; integer,  最大玩家数（客户端侧）。备用键名：`MaxPlayers`、`MaxPlayer`。
EnforceMinPlayers=                    ; boolean,  是否强制最小玩家数。
EnforceMaxPlayers=                    ; boolean,  是否强制最大玩家数。
AllowedStartingLocations=             ; 逗号分隔的整数，允许的起始位置。从 0 开始。未设置时
                                      ;          所有起始位置都允许（最多 8 个）。
IsCoopMission=                        ; boolean,  将地图标记为联合作战任务。
ClientMultiplayerOnly=                ; boolean,  地图是否不能在遭遇战中使用（自定义地图）。
MultiplayerOnly=                      ; boolean,  该模式的地图是否不能在遭遇战中使用（游戏模式）。
HumanPlayersOnly=                     ; boolean,  是否禁止 AI 玩家。
ForceRandomStartLocations=            ; boolean,  强制随机起始位置。
RequireStartingLocationForSideSelection= ; boolean, 玩家必须先选择起始位置才能更改阵营。默认：false。
AllowCoopSpectators=                  ; boolean, 允许真人玩家在合作任务中作为观察者。默认：false。
ForceNoTeams=                         ; boolean,  强制不分队。
CoopDifficultyLevel=                  ; integer,  联合作战难度覆盖（地图值优先于游戏模式值；
                                      ;          仅在未启用难度下拉框时用于 AI 难度）。0 = 困难、1 = 中等、2 = 简单。

; 游戏模式段键：
[GAME_MODE]
MinPlayersOverride=                   ; integer,  最小玩家数。优先级高于 Map.ClientMinPlayer。
MaxPlayersOverride=                   ; integer,  最大玩家数。优先级高于 Map.ClientMaxPlayer。
EnforceMinPlayers=                    ; boolean,  是否强制最小玩家数。
EnforceMaxPlayers=                    ; boolean,  是否强制最大玩家数。
AllowedStartingLocations=             ; 逗号分隔的整数，允许的起始位置。
IsCoopMission=                        ; boolean,  将模式标记为联合作战。
MultiplayerOnly=                      ; boolean,  该模式的地图是否不能在遭遇战中使用。
HumanPlayersOnly=                     ; boolean,  是否禁止 AI 玩家。
ForceRandomStartLocations=            ; boolean,  强制随机起始位置。
RequireStartingLocationForSideSelection= ; boolean, 玩家必须先选择起始位置才能更改阵营。默认：false。
AllowCoopSpectators=                  ; boolean, 允许真人玩家在合作任务中作为观察者。默认：false。
ForceNoTeams=                         ; boolean,  强制不分队。
CoopDifficultyLevel=                  ; integer,  联合作战难度覆盖（未启用难度下拉框时用于 AI 难度）。
UseDifficultyDropDown=                ; boolean,  在大厅显示联合作战难度下拉框（Easy/Medium/Hard），
                                      ;          并用所选难度对应的地图代码 INI 与 AI 难度。

玩家数量的优先级解析：
- `MaxPlayers`：`GameMode.MaxPlayersOverride` > `Map.ClientMaxPlayer` > `Map.MaxPlayer`
- `MinPlayers`：`GameMode.MinPlayersOverride` > `Map.ClientMinPlayer` > `Map.MinPlayer`

#### 联合作战难度下拉框

联合作战模式可以启用大厅难度下拉框，让房主在 Easy / Medium / Hard 三档之间选择，并为每档应用不同的地图代码 INI：

```ini
; MPMaps.ini（游戏模式段）
[COOP_MODE]
IsCoopMission=Yes
UseDifficultyDropDown=true

; ClientDefinitions.ini
[Settings]
CoopDifficultyINIPaths=INI/Map Code/Coop Difficulty Easy.ini,INI/Map Code/Coop Difficulty Medium.ini,INI/Map Code/Coop Difficulty Hard.ini

; GameLobbyBase.ini
[ddDifficulty] ; XNAClientDropDown
[lblDifficulty] ; XNALabel（可选）
```

行为：

- 大厅窗口的控件树中需要存在名为 `ddDifficulty` 的 `XNAClientDropDown`（可在任意嵌套层级，通常定义在 `GameLobbyBase.ini` 或其派生窗口的 INI 中）；`lblDifficulty`（`XNALabel`）可选。下拉项由客户端固定填充为本地化的 Easy/Medium/Hard，INI 中定义的项会被清空，因此不要自定义项目。
- 选中的索引按顺序对应 `CoopDifficultyINIPaths`：Easy（索引 0）→ 第一个路径，Medium（索引 1）→ 第二个，Hard（索引 2）→ 第三个。生成多人 `spawnmap.ini` 时，难度 INI 在地图自身/额外 INI、游戏模式地图代码、`GlobalCode.ini`、`MissionIniOptions` 和 `MultiplayerGlobalCode.ini` 之后应用，在大厅复选框/下拉框的地图代码之前应用；单人遭遇战不会应用 `MultiplayerGlobalCode.ini`。
- `CoopDifficultyINIPaths` 留空时使用默认的三个路径（相对于游戏目录）。列表应至少有三个条目；索引越界时会记录缺少路径的日志，客户端不会自动补齐路径。路径对应的文件不存在时，INI 读取结果为空，因此该文件不会提供地图代码改动。
- AI handicap 与难度地图代码是两件独立的事：Easy/Medium/Hard 分别令客户端把 `2/1/0` 写入 spawn.ini 的 `[HouseHandicaps]`（`0` = 最强）；难度 INI 本身不会设置这个值。未启用 `UseDifficultyDropDown` 时，AI handicap 使用 `CoopDifficultyLevel`（地图值 > 游戏模式值，默认 0）。
- 已选难度会写入 `spawnSG.ini` 的 `[Settings] CoopDifficultyLevel`，用于游戏加载大厅在地图名后显示难度。
- 遭遇战会通过 `SkirmishSettings.ini` 的 `[Settings] Difficulty` 记住上次选择；多人游戏中该选择只保留在当前大厅会话内。

##### 难度 INI 文件写什么

这些路径指向**普通地图代码 INI**，不是一种带固定字段的专用难度格式。客户端不会解析 `Difficulty=Easy` 之类的键；它会把所选文件作为地图代码并入当前地图，再输出为 `spawnmap.ini`。文件应使用游戏/模组地图格式支持的段和键，只需写该难度想改变的内容。同名段中的同名键由后应用的难度 INI 覆盖，文件没有提到的键仍保留原值。例如，普通地图代码可以这样覆盖 `[General]` 中的值：

```ini
[General]
BaseUnit=MHQ
```

上例的键值也出现在 `DXMainClient/Resources/INI/Map Code/Survivor.ini` 中，仅用于展示普通地图代码写法，不代表具体的难度平衡建议。若要调整地图里的单位，可使用 `[ReplaceMapAircraft]`、`[ReplaceMapInfantry]`、`[ReplaceMapUnits]`、`[ReplaceMapStructures]` 或 `[ReplaceMapTerrain]`：键为地图对象的旧类型 ID，值为替换后的类型 ID；值留空会删除匹配对象。客户端会先处理这些段，再合并其余内容。

需要通过地图触发器改变玩法时，可参考仓库中的战役地图代码 `DXMainClient/Resources/INI/Map Code/Difficulty Easy.ini`：它用 `[Events]`、`[Actions]`、`[Triggers]` 和 `[Tags]` 定义开局触发器。该文件是战役难度示例，并不会由联合作战下拉框自动使用；联合作战 AI handicap 仍由客户端单独写入 spawn.ini。另请注意，`[GameModeIncludes]` 不会在应用所选难度 INI 时解析；该段只由带游戏模式参数的地图代码加载路径处理。

当前仓库提供了上述战役难度示例，但没有提供 `Coop Difficulty Easy.ini`、`Coop Difficulty Medium.ini` 或 `Coop Difficulty Hard.ini` 的具体内容。它们只是空配置时使用的默认路径；要让难度地图代码生效，需要在游戏目录的对应路径提供文件，或在 `ClientDefinitions.ini` 中改为自己的路径。

#### 地图属性



地图段支持的额外键：

```ini
[MAP_NAME]
BaseSection=                           ; string,  要继承键的另一地图段名称（先合并）。
Description=Unnamed map                ; string,  地图描述。
Author=Unknown author                 ; string,  地图作者。
GameModes=Default                      ; string,  该地图出现的游戏模式。
PreviewImage=                          ; string,  地图预览图片路径。
Briefing=                              ; string,  联合作战简报文本。
SpawnIniBriefing=                      ; string,  写入 spawn.ini 的简报。
CooperativeLoadScreenSettings=false    ; boolean, 启用联合作战加载画面设置。
CooperativeLoadScreen=                 ; string,  联合作战加载画面文件。
CooperativeLoadScreenPallet=           ; string,  联合作战加载画面调色板文件。
Credits=-1                             ; integer, 初始资金（-1 = 默认）。
UnitCount=-1                           ; integer, 初始单位数量（-1 = 默认）。
NeutralColor=-1                        ; integer, 中立颜色索引（-1 = 默认）。
SpecialColor=-1                        ; integer, 特殊颜色索引（-1 = 默认）。
Bases=                                 ; boolean, 玩家是否以基地开局。
ExtraTextureN=name,x,y[,level[,toggleable]] ; 地图预览的额外纹理放置。
LocalSize=X,Y,WIDTH,HEIGHT            ; 4 integers, 预览用地图尺寸（等距地图）；默认 "0,0,0,0"。非等距地图
                                      ;          改用独立的 `X`/`Y`/`Width`/`Height` 键，而非 `LocalSize`/`Size`。
WaypointN=CELL[,LEVEL]                ; string,  路径点坐标（0 基，从 `Waypoint0` 起读）。非等距游戏用单个
                                      ;          单元格值；等距游戏用 `cell[,level]`。
TeamStartMappingN=A,B,C,D             ; 逗号分隔的队伍代码，队伍起始映射预设。位置序号 + 1 即起始位置；
                                      ;          `x` = 无玩家（阻挡），`-` = 无队伍，`A`-`D` = 队伍字母。
                                      ;          `N` 从 0 开始。
TeamStartMappingNName=                 ; string,  队伍起始映射名称。
ForcedOptions=                         ; 逗号分隔的字符串，其键成为强制的复选框/下拉框值的 INI 段名。默认：无。
ForcedSpawnIniOptions=                 ; 逗号分隔的字符串，其键值对写入 spawn.ini 的 INI 段名。默认：无。
MissionIniOptions=Spawn:A1:S1,Map:A2:S2 ; 逗号分隔的 `方向:源段:目标段` 映射。每项会将 `[源段]` 中的所有键值对复制
                                        ;          到 `[目标段]`，键名和值均不变。`Spawn` 写入 spawn.ini，`Map` 写入
                                        ;          生成的游戏地图 INI（spawnmap.ini）。两种方向可混合配置，数量不限；
                                        ;          方向名称不区分大小写。源段从 `MPMaps.ini` 查找。格式错误或源段缺失
                                        ;          会记日志并跳过。默认：无。
ExtraIniName=MyExtraCode.ini           ; string,  游戏启动时合并进地图 INI 的文件名（位于 `INI/Map Code/`）。
                                       ;          别名：ExtraININame。
```

例如，在 `MPMaps.ini` 中：

```ini
[MAP_NAME]
MissionIniOptions=Spawn:A1:S1,Map:A2:S2

[A1]
223=y

[A2]
114=n
```

生成的 `spawn.ini` 会包含 `[S1]` 段及 `223=y`；`spawnmap.ini` 会包含 `[S2]` 段及 `114=n`。

不同配置层的优先级从低到高为：`MPMaps.ini` 的 GameMode 段 < `MPMaps.ini` 地图段 < `.map` 文件
`[Basic]` 段。同一目标段和键发生冲突时，高优先级项覆盖低优先级项；其他键仍保留。`Spawn` 映射在保存
`spawn.ini` 前应用。`Map` 映射在游戏模式地图规则和 `GlobalCode.ini` 之后应用。多人游戏随后
还会应用 `MultiplayerGlobalCode.ini`；难度地图代码和大厅控件也在其后处理，因此这些后续写入
可能覆盖同名键。

**`ExtraTextureN` 地图预览图标**

格式为 `ImageFile,X,Y[,Level][,Toggleable]`：

- `X`、`Y` — 图标所在的单元格坐标（等距地图同样使用单元格坐标，而不是像素）。
- `Level` — 可选，默认 `0`。等距地图中当图标位于高台/有高度的地形上时设置该值，预览位置才会正确。
- `Toggleable` — 可选，默认 `false`。为 `true` 时图标受 `Settings.ini` `[Video]` `DisplayToggleableExtraTextures` 与地图预览右上角的图标切换按钮控制。
- 键从 `ExtraTexture0` 开始按顺序读取，遇到缺失或空白的编号即停止，因此编号必须连续；格式无效（不是 3 到 5 个字段）的条目会记录日志并跳过。
- 图标按客户端资源搜索路径加载；与 `ClientDefinitions.ini` `[AutoMapOverlays]` 自动生成的建筑图标会合并绘制。

#### 合作任务地图属性

对于合作任务地图（`IsCoopMission=Yes`），地图段还支持敌/友军所属方定义，以及与游戏模式相同的禁用阵营/颜色列表：

```ini
[MAP_NAME]
EnemyHouseN=side,color,startingLocation   ; 旧格式，固定的游戏内部阵营索引、游戏内颜色 ID 和起始位置路径点，槽位 `N`。
                                         ;          对应槽位未启用扩展时使用。
AllyHouseN=side,color,startingLocation    ; 友军槽位的旧格式，字段含义与 `EnemyHouseN` 相同。
EnableEnemyHouseExpands=false            ; boolean, 开启槽位 0–7 的扩展敌军所属方定义。默认：false。
EnableEnemyHouseExpandN=                ; boolean, 敌军槽位 `N` 的单项开关；存在时优先于总开关，`N` 为 0–7。
EnableAllyHouseExpands=false             ; boolean, 开启槽位 0–7 的扩展友军所属方定义。默认：false。
EnableAllyHouseExpandN=                 ; boolean, 友军槽位 `N` 的单项开关；存在时优先于总开关，`N` 为 0–7。
EnemyHouseN.SideRandoms=                 ; 逗号分隔的游戏内部阵营索引；槽位 `N` 将从列表中随机选择。
EnemyHouseN.ColorRandoms=                ; 逗号分隔的游戏内部颜色 ID；槽位 `N` 将从列表中随机选择。
EnemyHouseN.StartingLocation=            ; integer, 槽位 `N` 的起始位置路径点。
AllyHouseN.SideRandoms=                  ; 逗号分隔的游戏内部阵营索引；槽位 `N` 将从列表中随机选择。
AllyHouseN.ColorRandoms=                 ; 逗号分隔的游戏内部颜色 ID；槽位 `N` 将从列表中随机选择。
AllyHouseN.StartingLocation=             ; integer, 槽位 `N` 的起始位置路径点。
DisallowedPlayerSides=                   ; 逗号分隔的整数，任何玩家都不可选的阵营索引（地图段同样有效，
                                         ;          不仅限于游戏模式）。
DisallowedPlayerColors=                  ; 逗号分隔的整数，任何玩家都不可选的颜色索引。
DisallowedPlayerSides.StartN=            ; 逗号分隔的整数，按起始位置区分的阵营限制。
DisallowedPlayerColors.StartN=           ; 逗号分隔的整数，按起始位置区分的颜色限制。
```

`EnemyHouseN`/`AllyHouseN` 仅在 `IsCoopMission=Yes` 时解析。旧的三值格式仍受支持：对应槽位未启用扩展时，使用旧值；索引大于 7 的旧格式也会继续解析，以保持兼容。
总开关开启时，槽位 0–7 默认全部启用扩展。如果存在单项 `EnableEnemyHouseExpandN` 或
`EnableAllyHouseExpandN`，其值优先于相应总开关：设为 `no` 可关闭单个槽位并回退使用该槽位的旧值；总开关关闭时
设为 `yes` 可单独启用槽位扩展。扩展启用时，该槽位的旧三值将被忽略。每个启用扩展的槽位都必须提供非空的
`SideRandoms`、`ColorRandoms` 列表及整数 `StartingLocation`。客户端使用本局共享随机种子分别从两个列表中选取
阵营和颜色。阵营值为游戏国家/所属方索引；颜色值为游戏内颜色 ID（`GameOptions.ini` `[MPColors]` 每项的第四个字段）。

例如，下面的配置启用所有敌军槽位，但槽位 2 回退使用旧格式；友军总开关关闭时，单独启用友军槽位 0：

```ini
EnableEnemyHouseExpands=yes
EnableEnemyHouseExpand2=no
EnemyHouse2=0,3,5
EnemyHouse0.SideRandoms=0,1
EnemyHouse0.ColorRandoms=2,3,4
EnemyHouse0.StartingLocation=4

EnableAllyHouseExpand0=yes
AllyHouse0.SideRandoms=0
AllyHouse0.ColorRandoms=1,5
AllyHouse0.StartingLocation=2
```

#### 自定义多人地图文件

自定义多人 `.map` 文件（放在自定义地图文件夹或由 `[MultiMaps]` 引用）可以在自身 INI 段内携带客户端侧设置，地图加载时读取：

```ini
; 在 .map 文件内部
[Basic]
Name=My Map                           ; string,  地图显示名称（回退到 Description）。
GameModes=Standard                    ; string,  该地图出现的游戏模式（回退到 [Map] GameModes）。
GameMode=Standard                     ; string,  旧式单一游戏模式键。
Author=Author Name                    ; string,  地图作者。
Briefing=                             ; string,  合作任务简报文本。
SpawnIniBriefing=                     ; string,  写入 spawn.ini 的简报。
CooperativeLoadScreenSettings=false    ; boolean, 启用合作加载画面设置。
CooperativeLoadScreen=                ; string,  合作加载画面文件。
CooperativeLoadScreenPallet=          ; string,  合作加载画面调色板文件。
Credits=-1                            ; integer, 初始资金（-1 = 默认）。
UnitCount=-1                          ; integer, 初始单位数量（-1 = 默认）。
NeutralColor=-1                       ; integer, 中立颜色索引（-1 = 默认）。
SpecialColor=-1                       ; integer, 特殊颜色索引（-1 = 默认）。
Bases=                                ; boolean, 玩家是否以基地开局。
MissionIniOptions=Spawn:A1:S1,Map:A2:S2 ; 逗号分隔的 `方向:源段:目标段` 映射。源段从当前 `.map` 文件查找；`Spawn` 写入
                                        ;          spawn.ini，`Map` 写入 spawnmap.ini。格式错误或源段缺失会记日志并跳过。默认：无。
ExtraIniName=                         ; string,  要合并的额外地图代码 INI（别名：ExtraININame）。

[Map]
LocalSize=0,0,0,0                     ; 4 integers, 等距地图尺寸。非等距地图使用 [Map] X/Y/Width/Height。
X=0                                   ; integer,（非等距地图）地图 X 原点。
Y=0                                   ; integer,（非等距地图）地图 Y 原点。
Width=0                               ; integer,（非等距地图）地图宽度。
Height=0                              ; integer,（非等距地图）地图高度。

[Waypoints]
0=118035                              ; 路径点坐标，键为 `0`-`7`。非等距：单个单元格值；等距：`cell[,level]`。

[ForcedOptions]
; 键成为强制的复选框/下拉框值（固定段名）。
; 整数值同时会强制游戏大厅滑动条与文本框（按控件名匹配）：值应用到
; `GameLobbyTrackbar.Value` / `GameLobbyTextBox.Value` 并锁定该控件。
; 布尔值仅对复选框生效。

[ForcedSpawnIniOptions]
; 键写入 spawn.ini（固定段名）。

[A1]
223=y

[A2]
114=n
```

上述 `[Basic]` 映射会使生成的 `spawn.ini` 包含 `[S1]` 段及 `223=y`，`spawnmap.ini` 包含 `[S2]` 段及 `114=n`。源段 `[A1]` 和 `[A2]` 必须位于同一个 `.map` 文件中。如果该地图也在 `MPMaps.ini` 中配置，地图段映射会先于 `[Basic]` 映射应用。

这些内部段同样可以定义客户端侧键（`ClientMinPlayer`、`ClientMaxPlayer`、`AllowedStartingLocations` 等），而不仅限于 `MPMaps.ini`。

#### 地图代码 INI

`INI/Map Code/` 中的文件（参见 `MapCodeIniName`）除了普通的段合并外，还可以定义额外行为：

```ini
[GameModeIncludes]
Standard=ExtraStandardCode.ini         ; 键 = 游戏模式名，值 = 仅在该游戏模式激活时额外应用的地图代码
                                      ;          INI 文件。该段在使用后被清除。

[ReplaceMapAircraft]
OLD_ID=NEW_ID                         ; 重命名地图对象：键 = 旧对象 ID，值 = 新对象 ID（空值删除该对象）。
                                      ;          每个类别一个段：ReplaceMapAircraft、ReplaceMapInfantry、
                                      ;          ReplaceMapUnits、ReplaceMapStructures、ReplaceMapTerrain。
```

### GameOptions.ini



`GameOptions.ini` 定义阵营、随机选择器、多人游戏颜色与强制 spawn 选项。

```ini
[General]
Sides=GDI,Nod,Allies,Soviet            ; 逗号分隔的字符串，可玩的阵营。代码默认为
                                       ;          "GDI,Nod,Allies,Soviet"；随附文件使用 "GDI,Nod"。
InternalSideIndices=                   ; 逗号分隔的整数，内部阵营索引。
SpectatorInternalSideIndex=            ; integer, 观众使用的内部阵营索引。
StartingLocationAngularVelocity=0.015  ; float,   起始位置旋转速度。代码默认 `0.015`
                                       ;          （随附文件使用 0.0075）。
ReservedStartingLocationAngularVelocity=-0.0075 ; float, 预留起始位置旋转速度。代码默认
                                       ;          `-0.0075`（随附文件使用 0.05）。
RandomColor=255,255,255                ; color,   随机颜色条目。代码默认 "255,255,255"
                                       ;          （随附文件使用 168,168,168）。

[MPColors]
Gold=255,223,94,0                      ; name=R,G,B,gameColorIndex - 多人游戏颜色。颜色名称是键名
                                       ;          （不是索引）；gameColorIndex 是游戏内颜色 ID。

[RandomSelectors]
Name=0,1,2                             ; 选择器名称 -> 逗号分隔的阵营索引。超出有效阵营范围的索引会被
                                       ;          忽略；选择器需要多于一个有效阵营索引才会注册。

[ForcedSpawnIniOptions]
FogOfWar=no                            ; 多人游戏始终写入 spawn.ini [Settings] 的键。

[CampaignForcedSpawnIniOptions]
AutoSaveInterval=0                     ; 战役任务始终写入 spawn.ini [Settings] 的键
                                       ; （读取存档时同样应用）。
```

#### 玩家 AI 快捷选项

`[PlayerAIQuickOptions]` 定义游戏大厅 AI 快捷选项面板（`PlayerAIQuickOptionsPanel`）的默认状态。所有复选框键接受 `Yes`/`No`。下拉框键存储的是下拉框选项索引**减一**（`SelectedIndex - 1`）的值，因为索引 0 永远是"Don't Set"占位项。

```ini
[PlayerAIQuickOptions]
cmbAIQuickDifficultyLevel=2 ; integer, AI 难度：-1 = 不设置，0 = 简单，1 = 中等，2 = 困难。
                            ;          缺键时代码默认 `2`（困难）。
cmbAIQuickSide=0            ; integer, AI 阵营：-1 = 不设置，0 = 随机，然后是随机选择器 / 阵营索引
                            ;          （选项顺序：不设置、随机、选择器、阵营）。代码默认 `0`（随机）。
cmbAIQuickColor=0           ; integer, AI 颜色：-1 = 不设置，0 = 随机，然后是多人游戏颜色索引
                            ;          （选项顺序：不设置、随机、颜色）。代码默认 `0`（随机）。
cmbAIQuickTeam=0            ; integer, AI 队伍：-1 = 不设置，0 = 无队伍，然后是队伍索引
                            ;          （选项顺序：不设置、-、队伍）。代码默认 `0`（无队伍）。
chkRandomAIDifficulty=No    ; boolean, 随机化 AI 难度。默认 No。
chkRandomAISide=No          ; boolean, 随机化 AI 阵营。默认 No。
chkRandomAIColor=No         ; boolean, 随机化 AI 颜色。默认 No。
chkRandomAITeam=No          ; boolean, 随机化 AI 队伍。默认 No。
chkAutoAssignAIStarts=No    ; boolean, 自动为 AI 玩家分配起始位置。默认 No。
chkAIPlayerN=No             ; boolean, 格式刷对 AI 玩家 `N`（`N` = 0-7）的默认勾选。默认 No。

; 为 AI 阵营/颜色选择"随机"时，下列各组是否纳入随机池：
Side.RandomAISelection=Yes           ; boolean, 包含可玩阵营。默认 Yes。
SideRandom.RandomAISelection=Yes     ; boolean, 包含"随机"阵营项。默认 Yes。
SideSelectors.RandomAISelection=Yes  ; boolean, 包含随机选择器。默认 Yes。
Color.RandomAISelection=Yes          ; boolean, 包含多人游戏颜色。默认 Yes。
ColorRandom.RandomAISelection=Yes    ; boolean, 包含"随机"颜色项。默认 Yes。
```

#### 玩家名称选项

`[PlayerNameOptions]` 定义游戏大厅玩家名称选项面板（`PlayerNameOptionsPanel`）的默认状态。值接受 `Yes`/`No`。

```ini
[PlayerNameOptions]
chkAllowCustomNames=No ; boolean, 房主总开关：允许玩家使用自定义游戏内名称。默认 No。
chkEnableCustomName=No ; boolean, 启用本地玩家的自定义名称（仅在房主允许自定义名称时生效）。默认 No。
```

自定义名称文本本身不存储在这里：它持久化在 `Settings.ini` 的 `[MultiPlayer]` → `CustomPlayerName`（参见 Settings.ini）。

#### 玩家额外选项

`[PlayerExtraOptions]` 定义游戏大厅额外玩家选项面板（`PlayerExtraOptionsPanel`）的默认状态。值接受 `Yes`/`No`，全部默认 `No`。

```ini
[PlayerExtraOptions]
chkBoxForceRandomSides=No     ; boolean, 强制所有玩家随机阵营。
chkBoxForceNoTeams=No         ; boolean, 强制无队伍。
chkBoxForceRandomColors=No    ; boolean, 强制所有玩家随机颜色。
chkBoxForceRandomStarts=No    ; boolean, 强制随机起始位置。
chkBoxUseTeamStartMappings=No ; boolean, 通过队伍起始映射启用自动结盟。
```

这些只是大厅默认值；房主可在会话中更改，实时状态通过联网消息而非 INI 同步给其他玩家。

#### ForcedSpawnIniOptions

强制 spawn 选项定义无论 UI 设置如何都始终写入 `spawn.ini` 的键。它们可以在多个层级定义：

1. **全局** — `GameOptions.ini` 中的 `[ForcedSpawnIniOptions]`：应用于所有多人游戏。
2. **战役** — `GameOptions.ini` 中的 `[CampaignForcedSpawnIniOptions]`：仅应用于战役任务。
3. **按游戏模式** — `MPMaps.ini` 中的每个游戏模式段都可以指定 `ForcedSpawnIniOptions=SectionName`，指向一个键会写入 `spawn.ini` 的段。
4. **按地图** — `MPMaps.ini` 中的地图可以指定 `ForcedSpawnIniOptions=SectionName`（多个段用逗号分隔）。

多人游戏的 spawn.ini 写入顺序：
1. 游戏大厅复选框/下拉框
2. 来自 `GameOptions.ini` 的全局 `[ForcedSpawnIniOptions]`
3. 游戏模式专属的强制选项
4. 地图专属的强制选项

在 `MPMaps.ini` 中：

```ini
[MyGameMode]
ForcedSpawnIniOptions=MyModeForcedOptions

[MyModeForcedOptions]
; 该游戏模式激活时，这里的键会写入 spawn.ini。
SomeOption=value

[MyMap]
ForcedSpawnIniOptions=MyMapForcedOptions

[MyMapForcedOptions]
; 游玩这张特定地图时，这里的键会写入 spawn.ini。
AnotherOption=value
```

### GameOptionsPresets.ini

`GameOptionsPresets.ini` 存储游戏选项预设（游戏大厅的保存/载入预设功能）。它位于用户文件目录，由客户端读写。

```ini
[Presets]
0=My Preset                      ; N = 预设名。

[My Preset]
CheckBoxValues=chkCrates:1,chkShortGame:1    ; 逗号分隔的 `控件名:值` 对（0 = 未勾选，1 = 勾选）。
DropDownValues=ddTechLevel:7,ddStartingCredits:5 ; 逗号分隔的 `控件名:索引` 对（所选选项索引）。
DropDownCustomValues=ddTechLevel:100|200,ddStartingCredits: ; 逗号分隔的 `控件名:值` 对（自定义值）。
TrackbarValues=trbMyOption:5000              ; 逗号分隔的 `控件名:值` 对（滑动条值）。
TextBoxValues=tbMyOption:100                 ; 逗号分隔的 `控件名:值` 对（解析后的整数值；
                                             ;          仅 `IntegerOnly` 文本框会保存到预设）。
```

### GameCollectionConfig.ini

`GameCollectionConfig.ini`（位于基础资源目录）向 CnCNet 游戏选择窗口添加自定义游戏。

```ini
[CustomGames]
0=MyGame                          ; N = 游戏段名。

[MyGame]
InternalName=MYGAME               ; string,  唯一内部游戏 ID（转小写，有长度限制）。
IconFilename=MYGAMEicon.png       ; string,  图标纹理文件。默认 `{InternalName}icon.png`。
UIName=My Game                    ; string,  显示名称。默认：内部 ID 的大写形式。
ChatChannel=#mygame               ; string,  IRC 聊天频道名。
GameBroadcastChannel=#mygame-broadcast ; string,  IRC 游戏广播频道名。
ClientExecutableName=             ; string,  为自定义游戏启动的可执行文件。默认空。
RegistryInstallPath=HKCU\Software\MYGAME ; string,  保存安装路径的注册表键。默认
                                  ;          `HKCU\Software\{INTERNALNAME}`。
```

### UpdaterConfig.ini

位于客户端**资源目录**（`Resources\`）。控制更新器（`ClientUpdater/Updater.cs`）的下载镜像与自定义组件。文件缺失时回退读取旧的 `updateconfig.ini`（游戏目录，legacy 格式）。

```ini
[Settings]
IgnoreMasks=.rtf,.txt,Theme.ini,gui_settings.xml ; 逗号/空格分隔的文件名或扩展名掩码，更新校验时忽略这些
                                   ;          文件。默认 `.rtf,.txt,Theme.ini,gui_settings.xml`。

[DownloadMirrors]
0=https://mirror.example.com/files,Main mirror,EU ; 每个键定义一个更新下载镜像，键名任意、可重复追加：
                                   ;          <URL>,<Name>[,<Location>]。URL 末尾斜杠会被去除并补一个；
                                   ;          少于两段（无 Name）的条目被忽略。

[CustomComponents]
0=附加补丁,mycomp,https://host/files/mycomp.zip,extra,false ; 每个键定义一个可安装的自定义组件：
                                   ;          <Name>,<ID>,<DownloadPath>,<LocalPath>[,<noArchiveExtension>]。
                                   ;          ID 用于去重；DownloadPath 为绝对 URL 时按绝对地址下载，
                                   ;          否则相对地址会追加到当前下载镜像 URL；下载完成后
                                   ;          解压/安装到 <LocalPath>（相对游戏目录）。第 5 段可选布尔
                                   ;          （默认 false）控制是否不以归档扩展名方式处理下载路径。
```

### FHCConfig.ini

位于客户端**资源目录**（`Resources\`）。控制客户端文件完整性哈希（File Hash Calculator，`DXMainClient/Online/FileHashCalculator.cs`）：把一组关键文件（`spawner.xdp`、`rules.ini`/`ai.ini`/`art.ini` 等——按游戏类型不同有内置清单）组合计算成一个 SHA1 哈希。CnCNet / 局域网游戏大厅在开始加载时将该哈希通过 `FILE_HASH` 消息发送给房主，房主与自身哈希比对以检测客户端文件不一致（完整性/反篡改校验）。

```ini
[Settings]
CalculateGameExeHash=true ; boolean, 是否把游戏主程序（如 gamemd.exe）也纳入哈希计算。默认 `true`。

[FilenameList]
0=spawner.xdp            ; 覆盖内置的文件名清单（键名任意；值留空时用键名本身作为文件名）。
1=INI/Rules.ini
```

> 文本类扩展名（`.txt` / `.ini` / `.json` / `.xml`）的文件会先归一化行尾（CRLF → LF）并去除首尾空白后再哈希，使换行符差异不改变哈希值。

### SkirmishSettings.ini

`Client/SkirmishSettings.ini`（位于游戏目录）在会话之间持久化单人遭遇战大厅状态。保存时写入、进入时读取；文件不存在时使用默认设置。

```ini
[Player]
Info=                             ; string,  人类玩家定义（序列化的玩家信息）。

[AIPlayers]
0=                                ; string,  AI 玩家定义，键为 `0`-`7`。

[Settings]
Map=                              ; string,  所选地图的 SHA1。
GameModeMapFilter=                ; string,  所选的游戏模式/地图过滤器名。旧式别名：`GameMode`。

[GameOptions]
ControlName=0                     ; 按大厅选项的值（键 = 控件名）。下拉框存所选索引，复选框存
                                  ;          `True`/`False`。仅在 `ClientDefinitions.ini` 启用
                                  ;          `SaveSkirmishGameOptions` 时写入。
```

### CampaignSettings.ini

`Client/CampaignSettings.ini`（位于游戏目录）在会话之间持久化战役大厅选项。仅在 `ClientDefinitions.ini`
启用 `SaveCampaignGameOptions` 时写入与读取。

```ini
[GameOptions]
ControlName=0                     ; 按选项的值（键 = 控件名）。下拉框存所选索引，复选框存
                                  ;          `True`/`False`。
```

### spawnSG.ini

`Saved Games/spawnSG.ini`（位于游戏目录）存储上次存档的元数据，用于游戏大厅的"载入游戏"功能；它由客户端运行时生成，载入存档时复制到 `spawn.ini`。

```ini
[Settings]
Name=                             ; string,  本地玩家的游戏内名称（启用自定义名称时为自定义名）。
Name.$Original=                   ; string,  本地玩家的大厅名称。仅当 `UseCustomNameSyncSpawnIni`
                                  ;          为 `Yes`（即 `Name` 可能是自定义名）时写入。大厅名才是
                                  ;          跨端身份：客户端用它判断存档是否属于自己、在大厅中匹配
                                  ;          玩家；缺失时回退 `Name`（兼容旧 spawnSG.ini）。
GameID=0                          ; integer, 唯一游戏 ID。
MapSHA1=                          ; string,  地图的 SHA1。
BroadcastedGameOptionValues=      ; string,  序列化的广播游戏选项值。
UIMapName=                        ; string,  地图显示名称（启用 `UseMapsTranslationSyncSpawnIni`
                                  ;          时为本地化后的名称）。
UIMapName.$Original=              ; string,  未翻译的地图名。仅当 `UseMapsTranslationSyncSpawnIni`
                                  ;          为 `Yes` 时写入（为 `No` 时主键本身就是未翻译名）。
                                  ;          供游戏列表广播使用（跨语言匹配地图靠它）。
MapID=                            ; string,  用于本地化的地图 ID。
UIGameMode=                       ; string,  游戏模式显示名称（启用 `UseMapsTranslationSyncSpawnIni`
                                  ;          时为本地化后的名称）。
UIGameMode.$Original=             ; string,  未翻译的游戏模式名。仅当 `UseMapsTranslationSyncSpawnIni`
                                  ;          为 `Yes` 时写入。
PlayerCount=0                     ; integer, 玩家数量。
Color=0                           ; integer, 本地玩家的游戏颜色索引。

[OtherN]
Name=                             ; string,  槽位 `N`（N = 1、2、...）其他玩家的游戏内名称。
Name.$Original=                   ; string,  该玩家的大厅名称。仅在 `UseCustomNameSyncSpawnIni`
                                  ;          为 `Yes` 时写入。加载大厅据此匹配在场玩家、判断
                                  ;          "未到场"状态并回填 IP/端口。
Color=0                           ; integer, 该玩家的游戏颜色索引。
```

> 命名约定：凡被客户端改写为「展示名」的字段，都旁挂同名的 `.<原键>.$Original` 保存身份值，
> **仅在该字段的同步开关为 `Yes` 时写入**——开关为 `No` 时主键本身就是身份值，旁挂键不再写入。
> 读取方一律 `.$Original` 优先、回退主键，因此两种设置都能正确工作。

**`Name` 与 `Name.$Original` 的分工**（`UIMapName` / `UIGameMode` 与 `UIMapName.$Original` / `UIGameMode.$Original` 完全同理）：

| 键 | 含义 | 谁读它 |
|---|---|---|
| `Name` / `[OtherN] Name` | 游戏内**展示名**（启用自定义名时为自定义名，否则为大厅名） | **只有 spawner / 游戏进程读**：写入引擎的 `NodeNameType::Name`，决定玩家在游戏内显示的名字。从不读 `.$Original` |
| `Name.$Original` / `[OtherN] Name.$Original` | **跨端身份名**（大厅名） | 客户端读取：`GameCreationWindow` / `LANGameCreationWindow` 的 `AllowLoadingGame()` 用它判断存档是否属于本机；读档大厅用它匹配在场玩家、显示"未到场"并回填 IP/端口；存档局的聊天频道游戏列表广播与 Discord 状态也用它 |

**读取规则与兼容性**：

- 每个读取点都写成"`.$Original` 优先、回退主键"，因此**键不存在不会异常**，只会走回退分支。
- 回退到的主键在开关为 `No` 时**本来就是身份值**，所以 `No` 配置下行为与旧版一致；本功能加入**之前生成的旧存档**同样走回退分支——若旧存档里的 `Name` 是自定义名，读档大厅会显示"未到场"（这是旧数据的历史状态，重新开一局即恢复），不会抛异常或崩溃。
- `.$Original` 是**纯增量键**：客户端与 spawner 都只读取自己认识的键，未知键被解析器忽略，因此不会破坏旧版客户端或 spawner。
- 默认 `Yes` 对未启用自定义名、也没有地图翻译条目的 mod 而言，写入内容与上游一致；两个开关都设 `No` 时与上游逐字节相同。
- 注意：`.$Original` 只用于**匹配与标识**，游戏内玩家名的显示只由 `Name` 决定；两者语义不同，不要混用。

### KeyboardCommands.ini



`KeyboardCommands.ini` 定义客户端写入游戏键盘 INI 文件的游戏内热键命令，该文件名由 `ClientDefinitions.ini` 的 `[Settings]` 中的 `KeyboardINI` 定义。每个段代表一个游戏命令及其默认键位绑定。

该文件位于 `Resources` 目录，由热键配置窗口读取。

```ini
[CommandName]
UIName=Display name       ; string,  热键配置 UI 中命令的显示名称。
Category=CategoryName     ; string,  热键配置 UI 下拉框中使用的分组类别。
Description=Description   ; string,  热键配置 UI 中显示的描述文本。
DefaultKey=0              ; integer, 默认的 TS 编码键值（低字节 = 键码，高字节 = 修饰键标志）。
                          ;          没有默认热键的命令使用 0。
DisableModifierKeys=false ; boolean, 阻止修饰键（Ctrl、Shift、Alt）与此命令组合。
                          ;          为 true 时只能分配单个按键。默认为 false。
```

命令属性：

- **`UIName`** — 命令的显示名称。支持通过 `INI:Hotkeys:{CommandName}:UIName` 本地化。
- **`Category`** — 用于在热键配置下拉框中分组命令的类别。支持通过 `INI:HotkeyCategories:{Category}` 本地化。
- **`Description`** — 选中命令时显示的描述文本。支持通过 `INI:Hotkeys:{CommandName}:Description` 本地化。
- **`DefaultKey`** — TS 编码整数格式 `(modifier << 8) + key` 的默认键位。修饰键标志：0 = 无，1 = Shift，2 = Ctrl，4 = Alt。命令没有默认热键时设为 `0`。
- **`DisableModifierKeys`** — 为 `true` 时，热键配置窗口不允许为此命令组合修饰键。只能分配一个不带 Ctrl、Shift 或 Alt 的按键。这对某些不支持修饰键组合的命令很有用。

示例：

```ini
[PlanningMode]
UIName=Waypoint Mode
Category=Interface
Description=Enable waypoint mode.
DefaultKey=90
DisableModifierKeys=true
```

配置好的热键会写回游戏键盘 INI（`KeyboardINI`，写入 `KeyboardHotkeySection` 定义的段）。如果 `SettingsFile` 等于 `KeyboardINI`，则改用设置 INI，以便未保存的更改可以被取消。

---

## 文本格式化代码

客户端渲染的任何文本值都可以包含 Minecraft 风格的格式化代码。分节符号（`§`，U+00A7）用于引导代码，其后可以是一个单字符颜色代码，或一个可读的颜色名/格式名。格式化代码本身不占宽度：文本测量、自动换行、居中与截断都会忽略它们。

```ini
[btnLaunch]
Text=§red启动§yel游戏
```

> [!TIP]
> 在 Windows 中输入 `§`：按住 `Alt`，在小键盘输入 `0167`（或 `Alt` + `41445`）；在 macOS 中按 `Option` + `6`。请将 INI 文件保存为 UTF-8，以免该字符丢失。

### 颜色代码

| 代码 | 可读名称 | 颜色 |
|---|---|---|
| `§0` | `black`、`blk` | `#000000` |
| `§1` | `darkblue`、`dblu`、`navy` | `#0000AA` |
| `§2` | `darkgreen`、`dgrn` | `#00AA00` |
| `§3` | `darkaqua`、`darkcyan`、`daqua`、`dcya` | `#00AAAA` |
| `§4` | `darkred`、`dred` | `#AA0000` |
| `§5` | `darkpurple`、`darkmagenta`、`dpur`、`dmag` | `#AA00AA` |
| `§6` | `gold`、`orange`、`org` | `#FFAA00` |
| `§7` | `gray`、`grey`、`gry` | `#AAAAAA` |
| `§8` | `darkgray`、`darkgrey`、`dgry` | `#555555` |
| `§9` | `blue`、`blu` | `#5555FF` |
| `§a` | `green`、`grn` | `#55FF55` |
| `§b` | `aqua`、`cyan`、`aqu`、`cya` | `#55FFFF` |
| `§c` | `red` | `#FF5555` |
| `§d` | `lightpurple`、`lightmagenta`、`lightpurp`、`magenta`、`purple`、`pink`、`lpurple` | `#FF55FF` |
| `§e` | `yellow`、`yel`、`ylw` | `#FFFF55` |
| `§f` | `white`、`wht`、`whi` | `#FFFFFF` |
| `§x§R§R§G§G§B§B` | - | 任意 RGB 颜色 |

颜色名不区分大小写。匹配时会优先检查可读颜色名，再检查单字符代码，因此 `§red` 表示红色，而不是“重置代码 `§r` + 文本 `ed`”。

### 格式代码

| 代码 | 名称 | 效果 |
|---|---|---|
| `§l` | `bold` | 粗体（通过向右偏移一像素重绘字形来近似实现）。 |
| `§n` | `underline` | 下划线。 |
| `§m` | `strike` | 删除线。 |
| `§k` | `obfuscated` | 乱码效果，每帧重新随机。 |
| `§o` | `italic` | 会被解析并移除，但不会实际渲染（字体后端不支持逐次绘制的斜体效果）。 |
| `§r` | `reset` | 清除颜色与所有格式。 |

### 顺序与状态

格式是有状态的，会一直作用于后续文本，直到被更改。颜色代码会重置在它之前生效的所有格式。因此，写在颜色代码之后的格式代码只能持续到下一个颜色代码为止：

```ini
[lblExample1]
Text=§cX§nY                ; X 为红色，Y 为红色并带下划线

[lblExample2]
Text=§nX§cY                ; X 为默认颜色并带下划线，Y 为普通红色
```

同时使用颜色与格式时，请先写颜色，并在每次更换颜色后重新写一遍格式代码：

```ini
Text=§red§l红色粗体§yellow§l黄色粗体
```

`§§` 会渲染为字面量 `§`。未知代码会被移除且不产生效果。格式化代码可用于任何被客户端渲染的文本，包括标签、按钮、复选框、下拉框选项、选项卡标题、列表项、工具提示、任务描述、聊天消息以及来自 `Sides.ini` 或翻译文件的国家/阵营名称。请避免在可编辑文本框中写入格式化代码（编辑时代码不可见，但仍会被当作字符计数）。

---

## 完整示例



下面是一个把上文机制组合起来的完整可用示例。它声明了一个小型的 INItializable 窗口，包含一个面板、一个标签、一个切换另一面板的复选框、一个在两个选项面板间切换的下拉框，以及一个打开 URL 的按钮。

```ini
; ExampleWindow.ini

[ExampleWindow]                        ; INItializableWindow
HasCloseButton=true
$X=horizontalCenterOnParent()
$Y=100
$Width=400
$Height=300
$CC00=pnlRoot:XNAPanel
$CC01=lblTitle:XNALabel
$CC02=chkAdvanced:XNAClientCheckBox
$CC03=pnlAdvanced:XNAPanel
$CC04=ddMode:XNAClientDropDown
$CC05=pnlModeA:XNAPanel
$CC06=pnlModeB:XNAPanel
$CC07=btnMore:XNALinkButton

[pnlRoot]
SolidColorBackgroundTexture=32,32,32
Padding=10,10,10,10
$X=0
$Y=0
$Width=400
$Height=300

[lblTitle]
Text=Example Window
TextColor=255,255,255
FontIndex=1
$X=0
$Y=0

[chkAdvanced]
Text=Show advanced panel
Checked=false
$X=10
$Y=40
; 复选框状态变化时切换 pnlAdvanced 的可见性
$Toggles=pnlAdvanced

[ddMode]
Option_ModeA=Mode A
Option_ModeB=Mode B
$X=10
$Y=70
$Width=180
; 选中选项 0 时显示 pnlModeA，选中选项 1 时显示 pnlModeB
$Toggle0=pnlModeA
$Toggle1=pnlModeB

[pnlAdvanced]
BackgroundTexture=panel_adv.png
$X=200
$Y=40
$Width=180
$Height=60
; 在 chkAdvanced 勾选前保持隐藏

[pnlModeA]
BackgroundTexture=panel_a.png
$X=10
$Y=110
$Width=180
$Height=120

[pnlModeB]
BackgroundTexture=panel_b.png
$X=10
$Y=110
$Width=180
$Height=120
; 在 ddMode 选中选项 1 前保持隐藏（由 $Toggle1 控制）

[btnMore]
Text=More information
URL=https://cncnet.org
$X=10
$Y=250
$Width=120
```
