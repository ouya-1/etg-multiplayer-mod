# #389 右上角白色碎块：控件枚举定案为原生钥匙图标，时钟与角标改为避让（2026-10-30）

票面「下一步」给了两条路：枚举 dfGUI 控件定位来源，或关掉时钟角标再拍一张。本轮两条都做了，
并加了第三条更硬的判据——**把候选控件隐藏一帧再拍**。结论是：碎块是**原生**元素，不是 Mod 画的。

## 判据一：控件枚举（`tests/RealPlayUiControlScan.cs`）

`ETGM_PROBE_UI_SCAN=1` 时，在前厅与暂停这两个时刻枚举全部 dfControl，把每个可见控件的四角经
`dfControl.GetCorners()`（世界坐标）用所属 `dfGUIManager.RenderCamera` 投到屏幕像素，取包围盒，
再和票面的观察区（1920x1080 下 x≥1500、y 12..87）求交。读数逐控件一行（`UI-SCAN-VISIBLE` 全量 + `HIT=1` 标记）。

命中（`native-389i` 前厅，1920x1080）：

| 控件 | 类型 | 屏幕矩形 | 内容 | 父链 |
|---|---|---|---|---|
| `KeySprite` | dfSprite | 1776,12 56x76 | `sprite=hbux_icon_001` | `MetaCurrencyPanel/UI Root` |
| `KeyLabel` | dfLabel | 1840,4 74.7x44 | `text=3` | `MetaCurrencyPanel/UI Root` |
| `MetaCurrencyPanel` | dfPanel | 1788,0 128x160 | — | `UI Root` |
| `HeartPanel` / `Ammonomicon Bottom` / `Core` | 全屏或极宽 | — | 见下 | — |

后三者是覆盖面基大的底图（Ammonomicon Bottom/Core 为 1920x1080 全屏；HeartPanel 为 12,12 1653.3x64
的横条），它们和观察区相交属于「大面积相交」，不是碎块的形状。**形状对得上的是前两行**：
`KeySprite` 的 56x76 与 `KeyLabel` 的 74.7x44 合起来正好是截图里 x 1784..1823、y 12..87 的竖条 + 方块。

960x540 同一轮：`KeySprite` 888,6 28x38、`KeyLabel` 920,2 37.3x22，等比减半，和 540p 截图一致。

## 判据二：对照截图（隐藏候选控件）

`ETGM_PROBE_UI_HIDE=KeySprite,KeyLabel` 时，同一时刻把这两个控件 `IsVisible=false` 一帧、另拍一张，
拍完原样恢复（`UINET-HIDE phase=... count=2 names=KeyLabel+KeySprite` / `restored count=0`）。

右上区域（x≥0.9×宽、y<0.12×高）的纯白像素：

| 截图 | 白像素范围 | 个数 |
|---|---|---|
| `ui-foyer.png`（1080，隐藏前） | x 1784..1908, y 12..87 | 911 |
| `ui-foyer-hide.png`（1080，隐藏后） | x 1841..1908, y 12..19 | 22 |
| `ui-foyer.png`（540，隐藏前） | x 881..946, y 12..27 | 45 |
| `ui-foyer-hide.png`（540，隐藏后） | x 881..946, y 12..19 | 28 |

隐藏后剩下的 22/28 个像素全部在 y 12..19 —— 那是系统时钟的数字本身（时钟带 y 6..26）。
碎块整体消失，没有第三个来源。暂停页 `ui-pause.png` 与 `ui-pause-hide.png` 的差别相同。

## 定案：原生，不是 Mod

- 两个控件的父链终点是原生的 `UI Root`（`GameUIRoot`），不是 Mod 的任何面板。
- 原生代码里这块属于 `PauseMenuController.metaCurrencyPanel`：前厅时 `Start()` 直接
  `metaCurrencyPanel.IsVisible = true`；非前厅时挂进 motion group，暂停页 `ShwoopOpen()` 再移回屏内
  （`decompiled/PauseMenuController.cs:74-80, 297-303`）。也就是说**前厅与暂停页它本来就该在**。
- Mod 侧只在 `src/EtgMultiplayerHud.cs:105-110` **读**过这两个控件（用于队伍血条下沿定位），
  从不写它们的可见性或位置。

## 处理：原生元素 → 时钟与角标避让

票面第二个分支。没有去改原生面板：它的进出由原生自己的协程与 motion group 管，Mod 抢过来改位置
会和打开/关闭动画互相打架，而且属于「改原生行为」。

实现（只读原生矩形，不改它）：

- `src/EtgMultiplayerHudCorner.cs`（纯函数，可离线编译）：保留带判据 `HudCornerCrowded` 与下移量
  `HudCornerShiftFor`。保留带 = 时钟 + 角标那一块（顶部 6..26 与 28..46），横向自 `Screen.width-126` 起。
- `src/EtgMultiplayerHudCornerAvoidance.cs`：每帧读 `PauseMenuController.metaCurrencyPanel` 这一组
  可见控件的屏幕矩形，落在保留带里就把整块下移到「遮挡元素下沿 + 6 px」。**只读，不写原生控件。**
- `src/EtgMultiplayerClock.cs` / `src/EtgMultiplayerVersionBadge.cs`：位置由常量改为常量 + `hudCornerShift`。
  `hudCornerShift == 0` 时与原实现逐像素相同——地牢、主菜单这些原生不占右上角的画面上，
  用户 2026-10-06 接受的位置一个像素都不动。

顺带修掉一个**既有红灯**：`PluginVersion` 一直是 `0.143.1`，而 #369/#370/#371 把协议推到了
`Revision = 147`，`tests/test_version_badge.ps1` 在 HEAD 上就是失败的，角标会显示
「v0.143.1 · 协议 147」这种自相矛盾的组合。按该测试声明的规则改成 `0.147.0`（DeploySeq 归零 = 未正式部署）。

## 离线

| 测试 | 结果 |
|---|---|
| `tests/test_hud_corner.ps1` | `checks=26 failures=0`（读数取自 native-389e 实测矩形） |
| `tests/test_system_clock.ps1` | `checks=16 failures=0` |
| `tests/test_version_badge.ps1` | `checks=42 failures=0`（HEAD 上原本是红的，见上） |
| `build_and_run.ps1 -BuildOnly` | exit 0 |

## 实机（四轮，修正了两处我自己引入的缺陷）

| 轮次 | DLL | 结果 |
|---|---|---|
| `native-389f` | `742F5454…` | 避让生效，但**多推了 78 px**：把 `MetaCurrencyPanel` 容器自己的矩形（y 0..160）当成遮挡物，而它下半部不画任何东西；时钟被推到 y 166，离图标隔出一大段空白。 |
| `native-389g` | `93D2D6B3…` | 改成只量**可见叶子**后间距正确；但避让**漏到主菜单与五个大厅页**：这些页面上原生把 UI 相机整个关掉（`decompiled/GameUIRoot.cs:680-684`，`Foyer.DoMainMenu` 时 `Manager.RenderCamera.enabled = false`），控件矩形照样算得出来却不画一个像素，于是时钟被凭空推下去（1920 档 y 12..19 → 100..107）。 |
| `native-389h` | `77C0DC69…` | 加上「UI 相机未启用就不避让」的判据后结果正确；随后只改了一行注释措辞，候选身份随之重绑。 |
| `native-389i` | **`469C702B51FF5BB1…`** | **接受候选**：与 389h 行为一致，逐画面读数相同；退出码 0、`afterVerified=true`、正式存档 0 变化。 |
| `native-389j` | 同 389i | 同一 DLL，大窗换到 B 端，补 960x540 的暂停页读数；退出码 0、正式存档 0 变化。 |

最终读数（`native-389i`，1920x1080 A 端；逐个画面与**改动前**的 `native-389e` 逐像素对照）：

| 画面 | 改动前 | 389h | 判定 |
|---|---|---|---|
| 地牢 | 时钟 y 12..19 | 同 | 不变 |
| 主菜单 | 时钟 y 12..19 | 同 | 不变（389g 曾错推到 100..107） |
| 大厅五页 | 时钟 y 12..19 | 同 | 不变 |
| F9 面板 | 时钟 y 12..19 | 同 | 不变 |
| 结算 | — | 同 | 不变 |
| **前厅** | 时钟 y 12..19 / 角标 26..27 压在图标上 | **图标 y 12..87 完整可见；时钟 y 100..107、角标 y 121..128 整体让到下方** | 票面验收条件成立 |
| **暂停页** | 同上 | 同上 | 票面验收条件成立 |

960x540（B 端）：前厅图标 y 6..43 完整可见，时钟与角标落到 y 56..63 / 77..84；主菜单/地牢/面板与改动前一致。

票面要求「两档的分厅与暂停页」，而暂停页只在 A 端拍，所以再加一轮 `native-389j`（同一 DLL，
把大窗换到 B 端）补 960x540 的暂停页：

| 画面（389j） | 尺寸 | 图标 | 时钟 / 角标 |
|---|---|---|---|
| 前厅 | 960x540 | y 6..43 完整可见 | y 56..63 / 77..84 |
| 暂停 | 960x540 | y 6..43 完整可见 | y 56..63 / 77..84 |
| 前厅 | 1920x1080 | y 12..87 完整可见 | y 100..107 / 121..128 |
| 暂停 | 1920x1080 | 同 389i | 同 389i |

两档 × 两画面共四个组合都成立。

`native-389i` 退出码 0、`afterVerified=true`、正式存档对象 0 变化；控件枚举在三处照常输出
（A 前厅 `visible=37 hits=6`、A 暂停页 `visible=72 hits=11`、B 前厅 `visible=37 hits=6`）。

## 未覆盖

- 铁律仍是「静止截图不能证明动画期无遮挡」：本轮的判据是两个时刻（前厅 idle、暂停页打开动画结束后）
  的像素与控件矩形，没有逐帧覆盖暂停页打开动画的整个过程。
- 只测了 1920x1080 与 960x540 两档，与票面一致；没有测 4:3 或其它比例。
- 时钟本体的内容（系统时间）与角标文本未改动，避让只动 y。

## 本轮清理（2026-10-30）

| 范围 | 数量 | 回收 |
|---|---|---|
| `etgm-370/build/native-389{a..j}` | 10 个运行目录 | 698,713,416 B |
| `etgm-370/build/probe389{a..e}` | 5 个 CompileOnly 目录 | 27,998,354 B |
| `multiplayer_mod/build/{hud-corner,system-clock,version-badge}-*` 旧轮次 | 26 个 | 11,572,768 B |
| `goal-20261030/issue389/save{A,B}` 私有存档副本（两轮各 2） | 4 | 1,397,832 B |
| `goal-20261030/` 下被取代的逐轮回执 | 60 个文件 | 386,516 B |
| `goal-20261030/` 下被取代的对照裁图 | 4 张 | 157,187 B |
| **合计** | | **740,226,073 B** |

保留：

- `build/goal-20261030/issue389/`：`389-candidate-identities.json`（九轮候选身份合成一份）+ 三份逐画面读数
  JSON（含 `UI-SCAN`/`UINET-HIDE` 原始行）+ 5 张裁图（改动前/改动后 1080 与 540、对照隐藏），共 90,236 B。
- 三套离线测试各自**最新一轮**的输出目录，其余轮次按其自身「只留轻量结论」的约定删除。
- 轻量回执 `docs/current/issue389-hud-corner-evidence-20261030.json`（入库）。

未清理/未触碰：正式插件 `BepInEx/plugins`、游戏资源、存档与配置、`.codegraph`、游戏自带程序集。
删除前逐项核对了绝对路径、无重解析点、无 `EtG.exe` 存活进程，且全部目标目录都在 `build/` 下、被 `.gitignore` 忽略。

`native-389a` 那轮相对最终候选无独立价值（根本没启动），其余各轮是被后续轮次直接取代的过程态；
需要的判据都已在上面逐条转写为数字或裁图。
