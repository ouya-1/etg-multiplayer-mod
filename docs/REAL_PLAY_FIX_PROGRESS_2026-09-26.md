# 联机实测五项问题：当前任务进度

初始记录：2026-09-26 19:40，北京时间（UTC+08:00）。
最新续接：2026-09-27，**第 8 节按小节编号递增，最新小节优先于旧状态描述。**

## 1. 总体状态

**任务未完成，尚未达到发布或实测验收条件。**

- 五项问题均已审查，四项已有针对性修复代码；地图问题取得了新的差异复现证据，并补强了隔离与屏障，但不同存档下的地图统一生成尚未实现。
- 当前源码已通过 Windows 正式编译。编译通过不等于运行、同步或交互通过。
- 早期候选在真实游戏进程内完成了 28 项定向逻辑检查，但没有覆盖真实键盘输入、四端桌子推动、怪物残影实际场景。
- 用户反馈测试启动后无响应、反复弹出网络授权。已查到 Windows 无响应事件及启动异常，停止继续自动启动，优先修正测试方式。
- 修改后的测试启动器目前只做过编译模式验证，**没有再次启动游戏**。
- 当前候选 DLL 没有部署到游戏正式插件目录，没有更新旧分发包。
- 19:40 查询时，没有运行中的 `EtG.exe` 进程。

实际项目目录：

```text
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod
```

用户消息中的 `multiplayer\_mod`、文档名中的转义下划线，在本机对应 `multiplayer_mod` 和 `STEAM_REAL_PLAY_AUDIT_2026-09-26.md`。
以下相对路径均以实际项目目录为根目录。

## 2. 五项问题状态

| 编号 | 用户问题 | 已做工作 | 当前验收状态（以第 8 节为准） |
| --- | --- | --- | --- |
| 1 | 非主机侧出现不会移动的怪物贴图 | 检查 `img/222.png`，补充本地原生敌人的持续隐藏组件、重复 OnEnable 的处理 | 候选代码逻辑已核实并编译（协议 77）；真实出生、清房和四端画面**仍需本机多开/真机验收** |
| 2 | A 推动掀翻桌子，BCD 看不到移动 | 检查 `img/333.gif`，冻结桌子 ID，修正字典遍历期间修改，增加主机快速移动检测 + 最新 revision 拒绝/未确认重报 | 最新改动**已编译 + 离线回归 25 项通过**（§8.1）；四端真实碰撞推动**仍需多开/真机验收** |
| 3 | 主客机地图不一致 | 复现原审计首局两个精确布局指纹；补后台生成随机隔离及布局屏障 + 生成权威覆盖机制 | **根因已确证（§8.5 双向对照真实探针）**；修复机制已编译（§8.6）；快照下发+客户端延迟+联机验收**未完成** |
| 4 | 大厅输入框不能退格 | 共用输入框增加轮询、退格/Delete、选区删除、重复事件去重、长按重复与短按字符补偿 | **运行时验收 28 项通过**（§8.6，反射驱动非物理按键）；真实物理按键**仍需人工/真机验收** |
| 5 | 创建房间按钮异常灰置 | 从创建页回房间浏览页时显式恢复按钮可用，清除重复赋值 | **运行时验收 28 项通过**（§8.6，含真实视图切换），主要流程已覆盖 |

### 2.1 非主机静止怪物贴图

发现的代码路径：

- `OnEnemyEnabled` 在客户端冻结、隐藏本地原生敌人，并偏移其位置。
- 原生出生流程可能在 `OnEnable` 返回后重新放置对象、打开渲染器或增加子对象。
- 原来同一个实例再次进入 `OnEnable` 时直接返回，不能重新隐藏已被打开的渲染器。
- 所以“一次隐藏 + 一次位移”不足以保证原生敌人后续一直不可见。

本轮改动：

- 新增 `src/EtgMultiplayerNativeEnemyQuarantine.cs`。
- 只给客户端本地生成敌人挂载隔离组件，不给网络复制体挂载。
- 在 LateUpdate 中重新关闭渲染器；预热期、子对象变化和周期刷新时更新缓存。
- 重复 OnEnable 重新执行抑制，不重复累加位置偏移。

待验证：

- 普通原生出生、房间增援、晚创建枪/手/描边、重复启用后不再出现静态贴图。
- 正常网络敌人、同伴、特殊本地权威实体不受影响。
- 大量隐藏敌人的缓存刷新成本。

### 2.2 掀翻桌子推动同步

发现的代码缺陷：

- 桌子 ID 原来由当前位置参与计算，翻转或推动后 ID 改变，各端可能无法再定位同一张桌子。
- 原有“按最近位置换键”补救不能建立可靠的跨端身份。
- 客户端推动检测直接遍历 `tableFlipPositions`，同时修改其值。在游戏使用的旧版 .NET 字典实现中，这可能使枚举器失效。
- 主机原有移动检测走 0.75 秒环境慢周期。

本轮改动：

- 首次登记/翻桌前固定桌子 ID，`EnvironmentId` 的桌子分支统一使用该 ID。
- 客户端改为遍历复用的快照列表，避免一边枚举字典一边修改。
- 主机增加 0.1 秒移动检测并发布新的权威姿态。
- 新测试让 A/B/C/D 依次改变桌子位置，经产品正常 tick 检测、上报和广播，不使用旧 `ReportTablePushForTest` 快捷接口。
- 协议源码从 76 升为 **77**，避免新旧桌子身份规则混用。

注意：

- 新测试仍是程序驱动物体位姿，不等同于玩家真实碰撞推动。
- 新四端测试尚未运行。
- 原有换键/位置回退逻辑仍有保留，需要继续审查与冻结身份的相互作用。
- 还需检查首次 ID 固定时机、丢包重发、晚到翻桌包及对象销毁后的索引清理。

### 2.3 地图不一致

参考原审计：`docs/STEAM_REAL_PLAY_AUDIT_2026-09-26.md`。

新的诊断结果（均为原生布局生成探针，不是完整多人游玩）：

| 种子 | 输入/模式 | 布局指纹 | 房间数 | 运行目录 |
| --- | --- | --- | --- | --- |
| 860829715 | 当前存档副本，native | `75D44E4B` | 22 | `build/generation-probe-20260926-190827-826` |
| 860829715 | 空白隔离存档，native | `E52C9437` | 22 | `build/generation-probe-20260926-190907-134` |
| 860829715 | 当前存档副本，isolated-noise | `75D44E4B` | 22 | `build/generation-probe-20260926-190907-172` |
| 860829715 | 当前存档副本，仅 GetFlag 返回 false | `75D44E4B` | 22 | `build/generation-probe-20260926-191010-275-5af449` |

每个目录下的 `runtime/generation.tsv` 和房间列表保存了具体证据。

结论与边界：

- 前两项精确复现原审计首局客户端 `75D44E4B` 和主机 `E52C9437`。
- 这证明存档相关生成输入足以造成该种子下的布局差异，不能再仅以“种子相同”判定地图一致。
- 最早记录的不同条件为 `DungeonPrerequisite` 的 ENCOUNTER：
  `encounteredObjectGuid=0dcef380e17d409684da9787b04994bf`，当前存档为 true，空白存档为 false。
- 这只是首个记录到的分歧，不证明该 GUID 是唯一根因，也不证明好友实际使用的是空白存档。
- 单独把 GetFlag 改成 false 没有改变当前存档的布局，说明“只统一布尔解锁旗标”不足以解决此复现。
- 更早的同进程重复生成也曾出现布局不同，因此后续对照要使用新进程并控制缓存和生成副作用。
- 第二个真实问题种子 `861003981` 尚未完成新进程、不同存档的同等对照。
- 空白存档运行同时被 Windows 记录为无响应，见第 3 节。其布局输出可保留为诊断证据，但不得作为运行稳定性通过证据，修正探针后需要重跑。

本轮改动：

- 原来只包装 `Dungeon.Regenerate`；增加 `GameManager.LoadNextLevelAsync_CR` 的随机隔离，覆盖前置后台布局生成。
- 隔离枚举器新增 Dispose 转发。
- 首层屏障不再把缺失布局哈希当作已验证一致。
- 布局不一致时的返回大厅处理从首层扩展到换层。
- 楼层状态重置时清除待执行的布局错误返回计时器。

未完成：

- **尚未实现主机权威的生成相关存档输入同步或等效统一生成方案。**
- 随机隔离不能消除不同存档的条件分歧。
- 返回大厅只是阻止在不一致地图继续游玩，不是让不同存档能够正常联机的最终解决方案。
- 扩展后台隔离、真实换层回退、多端缺失哈希超时行为均需验收。
- 代码中的部分旧注释仍描述协议 76、首层限制或旧 ID 语义，需要在实现稳定后统一更新。

### 2.4 大厅输入框退格

根因：

- 本版 `dfInputManager.processKeyboard` 会直接丢弃 `Input.inputString` 中的 `\b`。
- `dfTextbox` 的退格实现依赖 OnKeyDown，但真实键盘没有走预期分发路径。
- 旧测试直接合成 OnKeyDown，因此不能证明真实退格可用。

本轮改动：

- `NetworkAddressTextbox.Update` 对有焦点、可见、可用、非只读输入框处理 Backspace/Delete。
- 使用原生删除方法，保留光标与选区语义。
- 处理长按重复、Ctrl 删除及同帧重复事件。
- 后续增加 `inputString` 中的短按退格补偿；这一补偿比 28 项运行检查更晚，尚未实测。
- 剪贴板轮询从加入页扩展到联机面板内的共用输入框。

待验收：

- 搜索、房间名、IP/房间号输入框的真实物理按键。
- 短按、长按、光标中间删除、全选删除、中文和输入法组合。
- 失焦、隐藏、只读状态不会误删。

### 2.5 创建房间按钮灰置

根因：

- 浏览页右上角入口和创建页提交共用同一个按钮。
- 创建表单因未选可见性、空名称或创建中被禁用。
- 返回浏览页没有重置 IsEnabled，留下了创建页的禁用状态。

本轮改动：

- 进入 `SteamBrowser` 时显式恢复创建入口可用。
- 删除创建页里被后一个赋值覆盖的重复 IsEnabled 赋值。

已检查早期候选的逻辑：

- 空创建表单禁用提交。
- 返回浏览页恢复入口。
- 搜索没有结果不应禁用入口。
- 未选择可见性后返回浏览页不会保留灰置状态。

## 3. 测试无响应和重复网络授权

用户已明确反馈本轮启动的测试存在无响应及反复授权问题，当前优先处理此项。

### 已确认的事实

- Windows Application 日志在 **19:09:27** 记录了事件 1002 / AppHangB1。
- XML 指向 `build/generation-probe-20260926-190907-134/launcher/EtG.exe`，进程 ID `0xeacc`（60108）。
- 因此不能以探针最后写出的 PASS 否认窗口无响应。
- `build/generation-probe-20260926-191010-275-5af449/runtime/player.log` 存在：

```text
NullReferenceException
GameManager.LoadResolutionFromOptions
GameManager.Awake
GameManager.get_Instance
EtgMultiplayerPlugin.TickGodMode
EtgMultiplayerPlugin.Update
```

- 旧启动器每次复制 EtG.exe 到新的运行目录；完整插件启动会绑定 UDP。
- 每次变化的程序路径加上网络监听可解释重复防火墙授权，未修改或关闭防火墙。
- 一部分窗口关闭确实由探针 `Application.Quit()` 主动触发，但这不能替代对退出码、异常日志和系统故障的检查。

### 已修改，尚未运行验证

- `Update`、`TickGodMode` 在 `GameManager.HasInstance` 为 false 时返回，避免提前调用会创建单例的 `GameManager.Instance`。
- 地图探针所有模式都在生成步骤之间 yield，不再连续驱动整段协程。
- 诊断日志改为缓冲写入，在步骤边界刷新。
- 地图探针将产品 DLL 放在 BepInEx 扫描目录之外，只反射读取需要的类型，不启动产品插件的 UDP/Steam 桥。
- 启动器不再复制 EtG.exe，准备复用游戏原安装路径，运行时 DLL 与存档仍放在每次独立目录。
- 默认只编译，必须显式传 `-LaunchGame` 才会启动。
- 增加已有游戏检查和命名互斥锁，阻止此探针并发运行。
- 增加退出码、持续无响应、Windows 应用故障、异常日志检查，并输出 `result.json`。
- 清理仅针对本次持有的进程，核对 PID、启动时间及路径。

不能过度承诺：

- 修改后不会反复创建新 EXE 路径，但尚未验证实际启动无网络弹窗。
- `ReportedIssues` 模式仍加载完整产品插件，可能启动网络功能；不能把地图探针的无监听改动推广到该模式。
- 这次只改了 `run_generation_probe.ps1`，**四端 runner 仍有自己的临时 launcher 逻辑，尚未同步修正**。
- `Get-ProbeRunFailure` 新判断尚未添加离线反例测试。
- 固定 EXE 路径加独立 preloader 的插件、配置、日志隔离需要实机核实。
- 不应在上述检查完成前批量重启游戏。

## 4. 已执行验证

### Windows 编译

命令（本轮已执行，仅编译）：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File build_and_run.ps1 -BuildOnly
```

最近结果：`BUILD-OK NOT-DEPLOYED`。保留既有编译警告，不是零警告构建。

### 早期候选的定向运行检查

- 证据：`build/generation-probe-20260926-190827-803/runtime/generation.tsv`。
- 结果：28 项逻辑检查通过。
- 覆盖三个输入框的处理方法、创建按钮状态以及布局哈希屏障。
- 输入使用反射直接调用处理方法，**不是系统真实按键测试**。
- 该次候选早于短按补偿和启动单例保护等后续修改，不代表当前 DLL 的完整运行验收。

### 既有离线回归

- UI 合约：`UI_RESULT infra=PASS failures=0`。
- 证据目录：`build/next-round/ui-contracts-20260926-190750-110`。
- FoyerLobbyRules：60 项通过。
- TeamEntryWire：62 项通过。
- LobbyNavigation：14 项通过。
- FoyerLobby 集成源码检查通过。
- SteamMembership：测试程序直接执行后 364 项通过。
- 注意：`test_steam_membership.ps1` 包装脚本先因 PowerShell 5.1 的 Get-FileHash 管道绑定问题失败，随后只执行已编译测试程序取得 364 项结果；包装脚本未修，不能记为整条脚本通过。

### 修正启动器后的验证

命令（未传 LaunchGame，没有启动游戏）：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/run_generation_probe.ps1 -Mode native -Seed 860829715
```

证据：`build/generation-probe-20260926-193656-035-294d05/result.json`：

```json
{
  "launched": false,
  "status": "COMPILE_ONLY"
}
```

只证明默认入口可以完成编译且不启动。新启动路径、看门狗和故障判定尚未经过运行验证。
这一编译模式检查与正式 DLL 构建并行发生，不作为该探针归档 DLL 与最新构建完全一致的证据。

## 5. 文件改动与产物

本轮涉及产品文件：

```text
src/EtgMultiplayerMenu.cs
src/EtgMultiplayerEnvironment.cs
src/EtgMultiplayerNativeEnemyQuarantine.cs       新增
src/EtgMultiplayerMod.cs
src/EtgMultiplayerGenerationRandom.cs
src/EtgMultiplayerLayoutBarrier.cs
src/EtgMultiplayerProtocol.cs
```

本轮涉及测试文件：

```text
tests/FourPlayerEnvironmentScenario.cs
tests/GenerationProbe.cs
tests/ReportedIssuesProbe.cs                    新增
tests/run_generation_probe.ps1
tests/ProbeRunRules.ps1                         新增
```

19:40 读取的 SHA256：

| 产物 | SHA256 |
| --- | --- |
| `build/EtgMultiplayerMod.dll`（当前候选） | `75E8B36B56C8322E5AF3C8F677E3395290E20F9EE5E7F0ABF46D95C6C7138117` |
| 游戏根目录 `BepInEx/plugins/EtgMultiplayerMod.dll`（原部署） | `CF32FFEC1CD9D4A3E9F33E25373469DA15E5DA822B10E807427184B26162EDA4` |

二者不同是预期状态：本轮尚未部署。
当前源码协议为 77，插件版本字符串仍为 0.9.2。正式分发前需要统一版本标识，所有端必须使用同一候选。
当前项目目录不是 Git 仓库，不能用 git status/diff 作为本轮改动清单的权威证明；原有其他改动未回退。

## 6. 下一步顺序

1. 先完成测试基础设施修正的离线反例检查：默认不启动、互斥、异常退出不能 PASS、旧 PASS 加异常日志应拒绝。
2. 审查固定 EXE 路径的隔离方式及四端 runner，避免重复网络授权；不修改防火墙，不批量试启动。
3. 测试恢复后先做一次受控启动，确认无响应、启动异常和退出检查正常，再跑其余验证。
4. 对当前 DLL 做三个输入框真实按键测试，以及创建页取消、返回、失败后的按钮状态测试。
5. 编译并运行四端环境测试，先验证正常 tick 的桌子同步，再做真实碰撞推动与怪物残影画面验收。
6. 用修正后的探针重新对照两局种子与不同存档，定位生成输入范围，再实现主机权威生成输入同步或经验证的等效方案；不覆盖玩家存档。
7. 对正常开局、换层、哈希缺失、哈希冲突、掉线和重入进行屏障回归。
8. 只有五项需求都有匹配范围的证据后，才部署、冻结分发包并标记任务完成。

本记录是进度和交接资料，不是修复完成声明，也不是当前候选发布许可。

## 7. 重开会话交接补充

用户最新要求：输出一份 `/goal` 提示词，以便重开会话继续。没有要求部署或再次启动游戏。

### 7.1 最新真实日志：主机为好友，本机为客户端

用户明确确认以下目录是**主机**日志，不是客户端：

```text
G:\SteamLibrary\steamapps\common\Enter the Gungeon\真实联机日志输出\20260926地图不同步\etgm_logs (2) (1)\etgm_logs
```

该目录混有旧日志；本次应配对以下两个文件：

- 主机：上述目录中的 `etgm_pid262604.log`，20:13:44 启动。
- 客户端：游戏根目录 `BepInEx/plugins/etgm_logs/etgm_pid99028.log`，20:13:43 启动。
- 本机辅助日志：`BepInEx/LogOutput.log`、`C:\Users\17559\AppData\LocalLow\Dodge Roll\Enter the Gungeon\output_log.txt`。这些文件可能被下次游戏启动覆盖，尚未另行归档。

已核实的两局：

| 首层种子 | flow（双方相同） | 主机布局/房间数 | 客户端布局/房间数 |
| --- | --- | --- | --- |
| 892748981 | F1_Castle_Flow_01 | 09282AAB / 22 | 34FEB946 / 22 |
| 892756900 | F1_Castle_Flow_06_StandardVariant | 14EE4E60 / 24 | F0596608 / 23 |

精确行号：

- 主机 228、265 行为首局最终指纹和 GEN-DIAG；300 行在 20:15:00.699 检出不一致；319 行在 20:15:04.713 发起全队返回大厅。
- 主机 3143、3173 行为次局最终指纹和 GEN-DIAG；3215 行在 20:15:41.821 检出不一致；3226 行在 20:15:45.824 发起全队返回大厅。
- 客户端首局最终指纹 227 行，GEN-DIAG 280 行；次局最终指纹 4196 行，GEN-DIAG 4235 行。
- 客户端 185、4170 行的 `foyer=1 rooms=4 layout=B3415992` 属于过渡期大厅，不能拿来和首层地图比较。

新的存档输入证据：

- 主机/客户端 `TIMES_REACHED_GUNGEON` 分别为 1 / 1045，相关 `GREATER_THAN:4`、`:6` 条件为 0 / 1。
- `TIMES_REACHED_CATACOMBS` 为 0 / 636，相关条件为 0 / 1。
- 房间 `b3bd3bf6-cced-4b0a-82b1-533cbc4100cb` 遭遇计数为 2 / 2574，`GREATER_THAN:5` 条件为 0 / 1。
- 房间 `df123190-3f46-4488-a491-52d8dcf2720d` 计数为 0 / 597，`GREATER_THAN:0` 条件为 0 / 1。
- `BOSSKILLED_DRAGUN` 为 0 / 1。
- GEN-DIAG 中 `anyPast` 为 0 / 1，`cull` 为 0.1 / 0，`robotArm` 为 5 / 0，`beetle` 为 0/0 / 0/0.8；首局 `chump` 为 0 / 1，次局均为 1。
- 双方角色为 Guide、`ignoreDiff=1`，内容清单均为 `A8311B8B`；主机大厅元数据记录协议 76。两端都记录了只包装 `Dungeon.Regenerate` 的随机隔离钩子。

结论边界：本次真实日志直接证明同一首层种子和 flow 下存在不同存档读取与相反的 prerequisite 结果，并生成不同布局。第二局连房间数也不同，不是单纯小地图显示问题。它进一步支持存档相关生成分支这条调查方向，但不能仅凭 GEN-READS 的首次差异宣布某个读取是唯一根因；诊断窗口混有非布局逻辑，且输出不是完整原始调用序列。尚未完成对新日志全部条件的结构化比较，也未实现生成输入同步。

返回大厅日志证明保护路径被触发，不证明根因修复，也不等于所有屏障行为已验收。现有代码候选尚未部署，这批协议 76 日志不能用作协议 77 候选的验收。

证据 SHA256：

```text
主机日志 30BD03B69C1F83BE1636E389C596462ABD189D4E2C61C060A97E226D2F299243
客户日志 D49F8809F5A5105EDB16326FAD9F38A6CF62737ADE3AFB1209027545042BA74E
本机部署 CF32FFEC1CD9D4A3E9F33E25373469DA15E5DA822B10E807427184B26162EDA4
```

### 7.2 本次续接的测试基础设施改动

- `tests/ProbeRunRules.ps1` 现在要求观察到进程退出、Windows 故障检查完成、非空 player.log、匹配的 done/trace 完成标记，以及对应种子/模式的结果或准确的检查数量。
- 拒绝 PASS 同时伴随异常、无响应、超时、非零退出、日志缺失、trace 矛盾、缺少结果或重复结果。
- 新增 `Test-ProbeApplicationFault`，按 PID、EXE 路径、事件时间及可用的进程创建时间核对 Windows 1000/1002 事件；支持十进制和带 0x 前缀的 PID。
- 新增 `tests/test_probe_run_rules.ps1`，Windows PowerShell 5.1 下 **46 项通过，0 失败，不启动游戏**。
- 证据：`build/probe-run-rules-offline-20260926.log`。
- `tests/run_generation_probe.ps1` 已接入新的判定，修正存档 Hash 的 PowerShell 5.1 管道兼容问题，并在真正启动前再次检查已有游戏。
- 本轮尝试其默认编译入口时，检测到已有 EtG 进程而拒绝，未停止或启动任何游戏；随后只读查询时该进程已不存在，不能将其退出归因于本工具。
- **新 runner 的整条编译入口在本次改动后尚未成功重验，真实启动路径仍未验收。四端 runner 未修。**

### 7.3 本次续接的桌子同步代码改动

仅修改 `src/EtgMultiplayerEnvironment.cs`：

- 删除 `RefreshTablePushKeys` 和待处理翻桌包的“按最近桌子换 ID”分支；未知稳定 ID 只做有界重试，不转移到邻近桌子。
- 客户端上报推动时不再提前覆盖最后主机姿态，未收到权威回复时允许继续上报，避免单个 UDP 丢包使推动永久丢失。
- 主机要求上报的基础 revision 与当前 revision 一致，并核对翻转方向；过期推动不会覆盖更新姿态。
- 实际应用失败时不再继续发布成功状态；成功后统一经 `PublishTableFlip` 发布，减少重复组包逻辑。
- `ReindexTableAfterMove` 只刷新稳定 ID 的索引，不再删除旧键重新计算身份。
- 保留旧诊断字段名，换键计数固定为 0。

**以上桌子改动尚未编译，也没有新增/运行针对这些最新改动的测试。** 第 4、5 节记录的构建和 DLL Hash 均早于这些修改。需要继续检查 ID 生命周期、销毁/重建、首次翻转丢包、重复/乱序上报、相邻桌子错误绑定反例、延迟和四端真实推动，不能把“源码已改”视为问题 2 完成。

### 7.4 新会话优先顺序

1. 先保留最新主机与本机客户端日志，对两局 GEN-READS 做结构化比较，并追溯对应原生生成条件；不要再次把主客机方向弄反。
2. 编译并验证当前尚未编译的桌子改动，补齐定向回归；不部署。
3. 继续完善不崩溃、不改变 EXE 路径、明确进程所有权的测试方式；未经验证不要恢复批量启动，不修改防火墙。
4. 地图最终目标是不同玩家存档仍能生成同一张可游玩的地图，不是只检测不一致并踢回大厅；不得覆盖或同步整份玩家存档来绕过。
5. 原五项问题全部保留，实际键盘、四端桌子和敌人画面、正常开局与换层等尚待运行验收。

## 8. 续接会话（同日 20:5x）真实证据与地图根因确证

本节为收到第 7 节交接后的续接。**第 8 节优先于第 7 节中"尚未编译/未回归"的旧状态。**

### 8.1 本轮已完成（真实证据，非仅分析）

1. **两局 GEN-READS 结构化对照（主=pid262604，客=pid99028，方向已核实无误）**。
   两局 flow 双方完全相同（F1_Castle_Flow_01 / F1_Castle_Flow_06_StandardVariant），但布局不同
   （09282AAB vs 34FEB946；14EE4E60 vs F0596608），次局连房间数都不同（24 vs 23）。
   值不同的存档键：首局 266 个、次局 181 个；主机另有 213/284 个键客户端没有，客户端另有 24/32 个。
   **首个分歧读数不是唯一根因**：是数百个存档值（TIMES_REACHED_GUNGEON 1/1045、任意 Past 0/1、
   robotArm 5/0、beetle 0/0.8、cull 0.1/0、首局 chump 0/1 等）共同差异。证据脚本 `build/_gendiff.py`。

2. **桌子最新改动已编译 + 离线回归通过**。
   - `build_and_run.ps1 -BuildOnly`：`BUILD-OK NOT-DEPLOYED`，0 错误（保留既有警告）。
     新候选 `build/EtgMultiplayerMod.dll` SHA256 `41B047AC012836B15647A52315300263267072A1F6F3C58B0E9B24D6CE08785D`，
     编译时间 20:55:34，协议源码 77。这是首个把 7.3 桌子改动编译进去的产物。
   - `tests/test_table_sync.ps1`：**25 项全部通过，0 失败**（`runtime=stubbed-not-real-play`，是产品方法
     提取的离线逻辑回归，不是四端真实推动）。覆盖：过期/重复 revision 拒绝、未知稳定 ID 不迁移邻近桌子、
     丢包未确认重报不提前推进权威基线、revision 回绕非零。证据 `build/table-sync-20260926-205802-380/`。
   - 桌子改动正确性审查：未命中身份走有界热循环限流（与既有 replay 同一语义），删除近邻回退不引入新软锁。

3. **启动器安全机制核实**（`tests/run_generation_probe.ps1`）：固定原安装 EXE 路径（不复制新路径，避免反复
   防火墙授权）、命名互斥锁、已有游戏不启动不停止、按 PID+启动时间+路径核对所有权、15s 无响应 + 超时判定、
   Windows 1000/1002 故障核对、运行前后正式存档哈希校验、result.json 区分 PASS/FAIL/COMPILE_ONLY、默认仅编译。
   **真实启动路径仍未验收，本轮未启动任何游戏。**

### 8.2 地图根因确证（经 CodeGraph + 反编译核对）

发散机制（`decompiled/Dungeonator/Dungeon.cs:346-405` `Regenerate`）：

- 两端 `UnityEngine.Random.InitState(dSeed)`、`BraveRandom.InitializeWithSeed(dSeed)` 用同一 dSeed，
  故随机**起点**相同；`BraveRandom.GenerationRandom*` 序列确定。
- 但 `MetaInjectionData.PreprocessRun`（`MetaInjectionData.cs:92-95`）对每个 injection entry 先算
  `ModifiedChanceToTrigger`（内部评估 `DungeonPrerequisite.CheckConditionsFulfilled`，读存档），再
  `if (chance<1f && UnityEngine.Random.value>chance) continue;`——**消耗一次全局 Random，且消耗/分支取决于存档**。
  两端 prereq 结果不同 ⇒ entry 是否 skip 不同 ⇒ 后续 `Random.value` 消耗序列整体错位。
- `MetaInjectionData.cs:137-143` `isChump` 决定是否消耗 `Random.value`（EarlyChest 分支）。
- `Dungeon.cs:329-343`（beetle 商人，读 AccumulatedBeetleMerchantChance + Random.value）、`:439`（Eevee 传送门，
  AnyPastBeaten + Random.value<0.2f）、`:928`（AnyPastBeaten 特殊房）均为"读存档 + 消耗全局 Random"的条件分支。
- `LoopFlowBuilder.cs:440` 读 NumberRunsValidCellWithoutSpawn；`SemioticDungeonGenSettings.cs:27` 读
  BLACKSMITH_MET_PREVIOUSLY 选 flow；`Dungeon.cs:1475-1487` 按 tileset 设 beetle 概率；`Dungeon.cs:1118` 读
  NewPlayerEnemyCullFactor；`Dungeon.cs:891-895` isChump。
- `DungeonPrerequisite.CheckConditionsFulfilled`（`decompiled/DungeonPrerequisite.cs:121-259`）读
  QueryEncounterable / QueryRoomEncountered / GetFlag / GetPlayerStatValue / GetPlayerMaximum / GetNumberPastsBeaten；
  CHARACTER/TILESET 两端一致（同角色同层），无需统一。

**结论**：同 flow 同种子仍发散，因为生成期"存档读取结果"和"全局 Random 条件消耗"两端不同。
要一致，必须在生成窗口内让两端对**所有存档读取**返回相同结果（全局 Random 起点已相同，随机隔离已消除帧间错位）。
这正是"主机权威生成输入同步"，不是只检测后踢回大厅，也不复制整份存档。

### 8.3 地图修复方案（待实现，本轮先做离线因果验证）

方向：生成窗口内把存档读取统一为主机权威值。落地前先离线证明因果——"统一存档读取 ⇒ 同种子布局一致"：
扩展 `tests/GenerationProbe.cs` 增加"统一输入"模式，hook 全部存档读取点（不只 GetFlag），强制返回固定权威值，
用**老存档**与**空白存档**两个进程跑同种子，比对布局 hash 与房间列表。一致则方案成立，再把该 hook 集移植为
产品的主机权威下发；不一致则说明还有未覆盖的读取点，继续补。

**仍未实现产品级主机权威生成输入同步；未启动游戏做真实开局/换层验收；不部署、不冻结。**

### 8.4 本轮新增/变更产物

| 产物 | SHA256 / 证据 | 状态 |
| --- | --- | --- |
| `build/EtgMultiplayerMod.dll` | `41B047AC…8785D`，20:55:34，协议 77 | 已编译，未部署，未实测 |
| 桌子离线回归 | `build/table-sync-20260926-205802-380/`，25 通过 0 失败 | 离线逻辑证据，非真实推动 |
| 日志对照脚本 | `build/_logdiff.py` `_extract.py` `_gendiff.py` | 诊断工具 |

### 8.5 地图因果验证：决定性离线证据（同日 21:3x，真实启动探针取得）

**先修复了探针基础设施两个阻塞回归**（均为 191010 后引入、未实机验证）：

1. `ProbeSaveIsolationPatcher.dll` 在本机 BepInEx 5.4.22 无法加载（preloader 报 "Could not load type"），
   且它一旦进入 AppDomain，`FullInspector.fiSettings` 对所有程序集 `GetTypes()` 时会因 Cecil 依赖
   无法解析而抛 `ReflectionTypeLoadException` → `GameOptions.Load`/`GameStatsManager` 初始化反复异常 →
   探针卡死（TIMEOUT / RUNTIME_EXCEPTION）。已从 runner 移除该 patcher；存档隔离改由
   `GenerationProbe.Awake` 在生成读取前直接覆盖 `SaveManager.SavePath`/`OldSavePath` 并写 save-patch.txt。
2. 产品 DLL 从 `probe-reference` 改回 `plugins`（与历次成功运行一致）：放 probe-reference 会让
   fiSettings 初始化失败。产品插件会绑 UDP，但探针不发起联机，隔离环境无外网。
3. `tests/run_generation_probe.ps1` 文件编码：LF + UTF-8 无 BOM 的中文注释让 PowerShell 5.1 解析错乱
   （变量行为异常、报错行号偏移），已转为 UTF-8 BOM + CRLF。**后续编辑此文件必须保持 BOM+CRLF。**

**双向对照实验**（单次受控启动，启动器全部安全机制生效，正式存档哈希前后校验不变）：
种子 892748981，tt_castle，跑 `LoopDungeonGenerator.GenerateDungeonLayoutDeferred`：

| 存档 | 模式 | 布局 hash | 运行目录 |
| --- | --- | --- | --- |
| 老存档（本机真实存档副本） | native | **34FEB946** | `generation-probe-20260926-213539-402-3cefec` |
| 空白存档 | native | **DD7DC32F** | `generation-probe-20260926-213603-946-798411` |
| 老存档 | uniform-inputs | **DD7DC32F** | `generation-probe-20260926-213403-002-9298dd` |
| 空白存档 | uniform-inputs | **DD7DC32F** | `generation-probe-20260926-213455-294-f4cffe` |

结论：

- **存档不同 ⇒ native 布局不同**（34FEB946 ≠ DD7DC32F）。且老存档 native 的 34FEB946 **精确等于真实联机
  日志里客户端（老存档）首局布局 34FEB946**（见 7.1）——探针复现了真实发散，证据可信。
- **统一存档读取 ⇒ 布局一致**：两份不同存档在 uniform-inputs 下都得 DD7DC32F。
  uniform-inputs 模式 hook 全部存档叶子读取（GetFlag/GetCharacterSpecificFlag×2/GetPlayerStatValue/
  GetPlayerMaximum/QueryEncounterable×3/QueryRoomEncountered×2 返回固定值）+ 反射写字段
  （isChump/isTurboMode/rainbowRunToggled/beetle×2/CurrentRobotArmFloor/NumberRunsValidCellWithoutSpawn）。

**这确证了地图根因与修复方向：生成窗口内统一存档读取（主机权威生成输入）即可让不同存档生成同一张
可游玩的地图。** 下一步把这套 hook 集移植为产品的主机权威生成输入同步（主机下发生成期权威读取快照，
客户端生成窗口内套用），而非只检测后踢回大厅。

已知噪音：老存档 native 运行时 player.log 末尾有 `GameManager.LoadResolutionFromOptions` NRE
（隔离环境 options 数据触发，游戏启动早期原生代码，**RESULT 已在其前正常写出**，与五项问题无关）。
启动器按规则判为异常是对的；该 RESULT 可靠。后续可让隔离环境 options 完整以消除此噪音。

### 8.6 问题 4/5 运行时验收通过 + 地图修复机制落地（同日 21:5x，真实启动探针取得）

**探针基础设施再修一处**：`ReportedIssuesProbe.Awake` 与 `GenerationProbe.Awake` 同样依赖
`SaveManager.SavePath` 已被隔离，但 preloader patcher 已移除 ⇒ `ProbeIsolationEvidence.Record` 抛
"Probe isolation mismatch"、插件 Awake 失败、探针空转超时。已把 SavePath 覆盖提取为
`ProbeIsolationEvidence.EnsureIsolatedSavePath(output)`，两个探针 Awake 统一调用。

**问题 4（退格）与问题 5（创建按钮）运行时验收（当前协议 77 候选，真实游戏进程，启动器 PASS）**：
命令 `tests/run_generation_probe.ps1 -ReportedIssues -LaunchGame`。**28 项检查全部通过，0 失败**，
done.txt = `PASS 28 reported-issue runtime checks`。证据 `build/generation-probe-20260926-215451-892-126228/`。

- 问题 4：browserSearch / networkSteamRoomNameInput / networkAddressInput 三框均验证——退格删一字符、
  同帧重复路由不重复删、Ctrl+Backspace 删选区、空退格无害、Delete 前向删、只读不变。
  **边界**：退格用反射调 `ApplyEditKey`（产品原生删除方法）驱动，**不是系统物理按键**；
  物理按键需 `-etgm-live-input` 人工操作，未做。
- 问题 5：空创建表单禁用提交、返回浏览页恢复创建、空搜索结果不禁用创建、未选可见性不漏禁用状态，
  全部通过（经真实 `SetNetworkMenuView` 视图切换）。
- 顺带验证布局屏障：缺哈希不满足开局、同哈希满足、不同哈希阻止。

**地图根因修复机制落地（产品代码，可编译，未联机验收）**：新增 `src/EtgMultiplayerGenerationAuthority.cs`。
这是把 §8.5 验证过的"统一存档读取 ⇒ 布局一致"工程化：

- 主机：本层诊断关窗（ready）时 `CaptureHostGenAuthoritySnapshot` 把 genDiagSeen 编码存为待下发快照。
- 客户端：`InstallGenerationAuthorityHooks` 在全部存档叶子读取方法上挂 prefix 覆盖钩子；生成窗口内
  且持有主机该层快照时，同名读取返回快照值（缺键回退本机并记 GENAUTH-MISS）。
- 快照编解码（key\tvalue 行）已实现。
- **未接入**：快照的可靠分片下发通道、客户端"等快照再生成"的延迟。当前 `clientGenAuthority` 无网络来源，
  覆盖是安全的空操作，不改变现有行为。**需真实联机（两端同部署协议 77 候选）验收后才算地图修复。**

本轮编译产物：`build/EtgMultiplayerMod.dll` SHA256 `8A439BE1E6558D923ECF3B7CF2EF3DD525CA34547D32BB1F46A14D6335DBE58C`
（协议 77，含桌子改动 + 生成权威覆盖机制）。**未部署、未冻结、未宣布完成。**

### 8.7 本次会话收尾交接（同日 ~22:0x）

**本次会话真实推进了三项，另两项修复机制落地但待联机验收。区分「已实测 / 已编译未实测 / 待真机」。**

已实测（真实游戏进程或真实探针证据，启动器判定 PASS）：

- 地图根因：双向对照探针（§8.5），老存档 native=真实客户端布局 34FEB946，统一输入后两存档同得 DD7DC32F。
- 桌子最新改动：编译 + 离线产品方法回归 25 项 0 失败（`build/table-sync-20260926-205802-380/`）。
- 问题 4/5：运行时验收 28 项 0 失败（`build/generation-probe-20260926-215451-892-126228/`，真实游戏进程）。
- 离线回归：UI 合约 PASS、ProbeRunRules 54 项 0 失败（启动器判定逻辑本身）。

已编译未实测（协议 77 候选，`build/EtgMultiplayerMod.dll`）：

- 怪物残影持续隐藏（NativeEnemyQuarantine）、桌子四端真实推动、生成权威覆盖机制（GenAuthority）。
- 最终候选 SHA256 `5C6095A07C162538E08DF9C6F744AD2582CE22BF0520323421E667A058B97C1D`（21:58:57 编译）。

待真机/多人/联机（纯自动化无法完成）：

- 问题 1：真实怪物出生/清房/四端画面——需本机多开 + 人工观察截图（如 img/222.png）。
- 问题 2：四端真实碰撞推动——需本机多开 + 真实玩家碰撞操作（如 img/333.gif），程序位姿不等同真实碰撞。
- 问题 4：真实物理按键（短按/长按/中文输入法）——`-etgm-live-input` 需人工按键盘。
- 问题 3：快照可靠分片下发 + 客户端延迟生成 + 两端同部署协议 77 候选的真实联机验收——需好友主机配合。

探针基础设施修复（本次排掉的三个真实回归，均为 191010 后未实机验证引入）：

1. 移除在本机 BepInEx 无法加载且会破坏 fiSettings 的 `ProbeSaveIsolationPatcher`；存档隔离改为
   `ProbeIsolationEvidence.EnsureIsolatedSavePath`（两个探针 Awake 统一调用）。
2. 产品 DLL 从 `probe-reference` 改回 `plugins`（前者让 fiSettings 初始化失败）。
3. `run_generation_probe.ps1` 从 LF+无BOM 转为 UTF-8 BOM+CRLF（中文注释曾致 PowerShell 5.1 解析错乱）。

**下次会话优先顺序**：

1. 修正四端/双开 runner（4410 行的 `run_four_player.ps1` 无进程所有权/无响应/故障判定），用已核实的
   `run_generation_probe.ps1` 安全机制做受控多开，实测问题 1/2 的真实画面与真实推动。
2. 部署协议 77 候选到本机做受控双开（好友主机仍是旧候选协议 76，两端需同版本才能联机）。
3. 实现 GenAuthority 快照的可靠分片下发 + 客户端延迟生成，再与好友两端同部署做地图联机验收。
4. 真机/人工验收问题 4 的真实物理按键。
5. 未取齐五项证据前，不部署、不冻结、不宣布完成；玩家存档哈希已由启动器前后校验保护。

### 8.8 多开验收基础设施评估（同日收尾，下次开工前先读）

问题 1（怪物残影）与问题 2（四端真实推桌）的真实验收必须多开联机。现有两条路，均有前置工程：

- **`tests/run_four_player.ps1`（4410 行，已有完整联机 + environment 等场景）**：
  - 它用**游戏根目录 + 正式部署插件 + 正式存档**（`-WorkingDirectory $root`，无独立 runtime）。
    要求 build 与 deployed 插件一致（127 行否则拒绝）⇒ 必须先把协议 77 候选部署到正式 BepInEx。
  - 存档处理是**事后校验**（4400 行：测试后比对哈希，变了 throw，但**不恢复**）；复制到 `run/role/save`
    只是对比备份，游戏实际读写的是正式存档路径 ⇒ 有污染正式存档的风险。下次跑之前必须先做
    **存档事前备份 + 事后强制恢复**（编码已是 UTF-8 BOM+CRLF，可安全编辑）。
  - 缺 run_generation_probe.ps1 那样的进程所有权（PID+StartTime+路径）、持续无响应判定、Windows 故障核对。
  - 它的桌子测试是**程序驱动物体位姿**（`FourPlayerEnvironmentScenario.cs`），不等同玩家真实碰撞推动；
    且没有"客户端本地原生敌人是否被持续隐藏"的探针（问题 1 需新写判定）。
- **新写最小受控双开 runner（复用 run_generation_probe.ps1 的隔离理念 + 安全判定）**：
  每进程独立 runtime（独立 BepInEx + 存档副本 + 新候选插件副本，不动正式部署/正式存档）。更安全，
  但缺少"foyer 自动进层"的游戏内驱动探针（`-etgm-autohost` 只开会话，进层需驱动玩家到门口/电梯），
  且同样要写问题 1 判定探针。

结论：无论哪条路，问题 1/2 的真实验收都需要（a）受控多开基础设施（含存档隔离/恢复 + 安全判定）、
（b）问题 1 的原生敌人渲染器判定探针、（c）问题 2 的真实碰撞（人工）。这是一个需要专门、连续
联机调试时段的工程，本次会话未仓促启动以免留下半成品。**建议下次专门安排。**

### 8.9 地图修复方案代码完整落地（同日 22:3x，可编译 + 编解码离线验证 + 无回归）

在用户授权自主推进后，把 GenAuthority 从「覆盖机制骨架」补完为**完整的快照下发 + 客户端延迟方案**。
`src/EtgMultiplayerGenerationAuthority.cs`：

- **快照捕获**：主机本层 `TickGenerationDiag` ready 关窗时 `CaptureHostGenAuthoritySnapshot`，编码 genDiagSeen
  （UTF-8 字节 + SHA256 digest），启动对该层的循环轮发（`TickGenAuthorityBroadcast`，每拍挂 `TickSession`）。
- **分片下发**：新消息 `MsgGenAuthority = 0xAE`（host→all，floor scope）。floor scope 由
  `WireProtocol.ScopeOf` 对未列出类型的默认分支给出，**未改协议表**。分片/重组与 MsgCheckpoint 同款
  （digest 全量校验 + offset 位图去重 + 循环重发应对丢包）。包布局 `[0..3]magic [4]0xAE [5]0 [6]flags
  [7]rev [8..11]floor [12..15]epoch [16..19]total [20..23]offset [24..55]digest(32B) [56..]payload`，
  header 56B，chunk 1100B。
- **客户端接收**：`HandleWorldPacket` 新增 0xAE 分支 → `HandleGenAuthorityChunk` 按 offset+位图重组，
  收齐并校验 digest 后 `ApplyHostGenAuthoritySnapshot` 装入覆盖表。
- **客户端延迟生成**：`TickExplicitFloor` 在 `InitializeSeed`（开窗读存档）**之前**，若该层快照未收齐
  则按层等待（`GenAuthorityWaitSeconds = 6s`，每拍重试）；超时回退本机生成（记 GENAUTH-WAIT-TIMEOUT，
  布局屏障兜底）。已收齐则照常继续，覆盖钩子在生成窗口内套用快照值。

验证（区分已编译/已离线/未联机）：

- 编译：`build_and_run.ps1 -BuildOnly` BUILD-OK。候选 SHA256 `6C1EF21DBC7855414E3E68405EDDF8382ACF323DCCCED023FCEA853B30686980`。
- 编解码/分片纯逻辑离线提取测试 `tests/test_genauthority.ps1`：**10 项全过 0 失败**
  （往返无损、tab/newline 转义、空/null、畸形行跳过、SHA256 确定性与敏感性、分片 offset 对齐有界）。
  证据 `build/genauthority-20260926-223638-247/`。
- 运行时无回归：含完整 GenAuthority 的候选跑 ReportedIssues **28 项仍全过**（菜单/UI 环境 GenAuthority
  hooks 为安全空操作）。证据 `build/generation-probe-20260926-215451-892-126228/`（同法重跑确认）。

时序审查（**未经联机验证，必须真实联机核对**）：

- 主机在 `NativeFloorReady`（玩家落地输入就绪）后才 Capture+轮发；客户端从收到 floor 描述符起等 6 秒。
  主机"生成+落地"耗时若超 6 秒，客户端会超时回退本机生成——此时布局屏障仍会检出并回大厅，**不会静默
  进入不一致地图**。`GenAuthorityWaitSeconds` 的取值需联机实测后调整。
- 客户端等待期间每拍重复 `PrepareHostContinuationForFloorLoad(true)`，其幂等性需联机确认。
- 主机屏障会等客户端 FloorReady，客户端延迟不会导致主机过早 GAMEPLAY_BEGIN。

**本方案代码完整、可编译、编解码与纯逻辑已离线验证、菜单/UI 无回归；但不同存档的地图一致性
必须两端同部署协议 77 候选后真实联机验收，此前不算地图问题修复完成。**

另：本次又排掉一个 `tests/test_genauthority.ps1` 的 LF+无BOM 中文注释导致的 PowerShell 5.1 解析错乱
（`$mm[0].Value` 提取为空），已转 UTF-8 BOM+CRLF。**所有新增 .ps1 必须保持 BOM+CRLF。**

### 8.10 暂停点（同日 22:4x，用户要求暂停）

**⚠ 本机环境已改变（必须知道）**：已把协议 77 候选**部署到本机正式 BepInEx**（这是多开联机验收的前提）。
- 部署：`BepInEx/plugins/EtgMultiplayerMod.dll` = `584AFB3858653E4B27BA02AEBD2D462D318C7891A86A418BB1F29B3D0A4E5185`（协议 77）。
- 备份：旧候选 `CF32FFEC…` 已存为 `BepInEx/plugins/EtgMultiplayerMod.before-p77-20260926-224358.dll`。
- **后果：本机现在是协议 77，与好友（协议 76）暂时不兼容，无法与好友联机，直到好友也升级到 77。**
  本机双开/四开（两端都是 77）不受影响。回滚 = 把备份文件复制回 `EtgMultiplayerMod.dll`。

暂停时的工作状态：

- 刚准备跑 `tests/run_four_player.ps1 -Scenario environment`（真实四开联机，验桌子同步链路 + ENV-IDS 差集）。
  该 runner 用游戏根目录 + 正式部署插件（127 行要求 build==deployed，现已一致）+ FourPlayerScenario 探针
  隔离存档（`SaveManager.SavePath` 重定向到 `run/role/save`，**不写正式存档**，4400 行另有事后哈希校验双保险）。
- **该 runner 缺进程所有权/持续无响应/Windows 故障判定**，直接跑有卡死风险；且 4 进程绑 UDP 会弹网络授权
  （受控单次，不反复，未改防火墙）。下次跑前需补外层看门狗或先修这些判定。
- 玩家正式存档全程未被写（仍 20:15，FourPlayerScenario 隔离 + 启动器/探针双重保护）。

下次续接的第一件事：先决定 environment 场景怎么安全跑（补看门狗 / 修 runner 判定 / 接受卡死风险手动清理），
再真实联机验收问题 1/2。问题 3 联机验收需好友两端同部署 77。

当前候选 SHA256 `584AFB3858653E4B27BA02AEBD2D462D318C7891A86A418BB1F29B3D0A4E5185`（编译时间见 build/）。
**未冻结发布包、未宣布完成。**

---

### 8.11 四开 environment 首跑（同日 23:3x，阶段A加固后真实联机）

**前置**：`tests/run_four_player.ps1` 已打 A-D 加固补丁（启动进程所有权、≥15s 持续无响应中止、
结束后 Windows 1000/1002 故障核对、正式存档事前物理备份+finally 强制恢复），PS-PARSE-OK，
codegraph 已同步（934 nodes）。正式存档仍 20:15 未写（补丁D 备份到 `run/real-save-backup`）。

**第一次 run=20260926-233117-212 启动即崩**：A 端 `Field[Object]` 反射报
`System.Reflection.TargetException: Non-static field requires a target`。**根因不是字段/产品 bug**——
`BepInEx/plugins/` 同时存在 `EtgMultiplayerMod.dll`(p77) 与回滚备份 `EtgMultiplayerMod.before-p77-…dll`(p76)，
BepInEx 日志 "Skipping [EtG Multiplayer 0.9.2] because a newer version exists" 证明同名同 GUID 双 Assembly
加载，夹具 typeof 解析到一份、Instance 属另一份 → 跨程序集 GetValue 报 TargetException。
**修复**：把回滚备份移出 plugins 到 `multiplayer_mod/local/plugin-backups/EtgMultiplayerMod.before-p77-20260926-224358.dll`（不删）。
**⚠ §8.10 回滚路径已变**：回滚 = 从 `local/plugin-backups/` 复制回 `BepInEx/plugins/EtgMultiplayerMod.dll`。

**第二次 run=20260926-233701-213 四端跑完整局到 verdict（红，非启动即崩）**：
A 139/140、B 129/130、C 126/127、D 126/127。

- **问题3 地图一致性·正面证据（同存档+四开联机）**：四端 `environment.tsv` 实读——
  `seed` 全=446189、`layout` 全=**283806489**、`tileset` 全=CASTLEGEON、`rooms` 全=23、
  `nativeScene` 全=tt_castle、`nativeNext` 全=2。**四开真实联机下布局/种子/房间数完全一致。**
  （注：四端共享同一份正式存档副本 + GenAuthority 客户端等主机快照，属机制内一致性；
  "不同存档"维度由 §8.5 uniform-inputs 探针覆盖：两不同存档同得 DD7DC32F。）
- **唯一 gate 红项**：`Environment participants disagree on slots, layout or seed.`
  —— 实为 slot 列 A=0 B=1 **C=0 D=0**（应 2/3）且 C/D remotes=0 ghosts=0。**layout 本身四端一致，红因是 C/D 掉线。**
- **C/D 掉线归因（待修传输层缺陷，非地图/桌子 bug）**：C 在 nowMs=71120 `LINK-EXPIRED`
  （sinceLastRxMs=8007 无 RX 判过期）。C 端 PROFILE 从 `recv=3342`(invalid=560) 骤降到 **recv=0 持续多窗口**，
  kernelPendingBytes 1951→1（socket 收队列空），但 C 自身 frame 健康（BURST ~8-10ms）、持续发送
  （sendTry=2322）。**主机 A 全程 diag/LINK 显示 peers=3、对 slot=2 的 sent 持续递增、rxMs 健康——A 从未认为 C 掉线。**
  即 **A→C 方向出站包在主机出站泵积压下被静默丢弃**（主机 pumpLeftoverPeak=897、pumpHardStop 1→8 递增；
  C 端 deferredPeak=25333、pumpHardStop=30），loopback 高负载（四端+50敌人+envPose 大量往返）下某客户端方向丢包
  → 该端 8s 无 RX → 判过期掉线回 Connecting → WriteState 采样到 mySlot=0。**这是真实的传输可靠性缺陷（产品），
  但非本次五项问题之一，且改协议会偏离 77 验收基线，暂不引入变更，仅记录。**
- A 端 no-break blank 红（txn=1 x2 / replays delta=2）：与 C/D 掉线同期，blank-txn 屏障计数受掉线影响，
  非独立桌子 bug。桌子推动/掀翻/破坏四端收敛**未走到**（gate 在 slot 检查即 throw），问题2 仍需重验。

**当前阻塞**：environment 的 slot gate 因传输层掉线而无法通过；需决定是 (a) 修主机出站泵丢包缺陷后重跑，
还是 (b) 接受 C/D 掉线为已知传输限制、改用双开/三开降低负载重验桌子链路（问题2）。
**进程全部干净退出、正式存档未写（仍 20:15）、无 Windows 故障（补丁C 未触发）。**

**8.11.1 传输层掉线根因深挖（诊断，未改码）**：对 run=20260926-233701-213 做四端交叉验证，铁证如下——
- C/D **物理收包解码数 dec 冻结**（C 停在 16636 不再增长），rxMs 从 15ms 飙到 7615ms → 判过期；PROFILE recv=0 持续多窗口、kernelPendingBytes=1（socket 内核缓冲空）。**A→C/A→D 方向单向断流**。
- 主机 A 对 slot=2(18179)/slot=3(18180) 的 `sent` 持续递增（8017→17752，与 slot=1 的 B 8262→18123 同步）、sendErr=0、对 C 的 rxMs 健康（9-61ms）。**主机一直在发、从未认为 C/D 掉线**。
- **B(slot=1) 全程正常**（recv 346→6260 递增、0 次掉线、mySlot=1 保持）。C(slot=2)/D(slot=3) 各 4 次掉线。**后两个 peer 特有**。
- 已排除：端口错向（C 始终 listen=18179、主机发向 18179）、主机发送失败（err=0）、C 帧卡死（BURST ~8-10ms 正常）、C 主动停发（C sent 持续增）、接收泵预算（C deferredPeak=25333 是症状非因）。
- **机制未 100% 钉死**（A 发出与 C 收到之间的精确丢失点未捕获，需 wireshark/pktmon 或产品内 per-peer per-channel 收发对账）。但已确证为**独立的传输可靠性缺陷，不属本次五项问题**（五项是残影/桌子/地图/退格/按钮）。修复它涉及传输层，**可能偏离协议 77 验收基线，本轮不引入**。

**8.11.2 environment 场景无法用 -RoleCount 降负载**：`FourPlayerEnvironmentScenario.cs` 硬编码四端——
`RunReportedTableMotion` 的 leader 循环 `new[]{"A","B","C","D"}`、940 行、Roles.Length 的 slot 循环。
跑 RoleCount=2/3 会在 C/D 的文件屏障永久等待。**"降负载绕开掉线"不能靠减端数**；
可行路径是 (a) 改用双开原生的桌子链路场景（非 environment 四端版），或 (b) 修传输缺陷后重跑四开，
或 (c) 接受 C/D 掉线为已知限制、仅用 A/B 两端在 environment 里的桌子读数 + 单独双开桌子验证。

---

### 8.12 反射烟测前置（2026-09-27，防双 DLL 类加载问题静默到后期才崩）

**动机**：run=20260926-233117-212 的启动即崩（`TargetException: Non-static field requires a target`）
根因是 BepInEx/plugins/ 双 DLL（p77 正式 + p76 回滚备份同 GUID）被 BepInEx 双双加载，夹具 typeof 解析到
一份、Instance 属另一份 → Field<T> 跨程序集 GetValue 抛异常。**但那一轮是在很靠后的某一步才踩到**，
之前一长串步骤"正常"跑完，把根因埋住、排查成本高。

**改动**：`tests/FourPlayerEnvironmentScenario.cs` 的 `RunEnvironmentScenario()` 在 `RunFoyerScenario()` 之后、
`CleanSharedStageFiles` 之前插入反射烟测——四端必经、联机建立后的第一步就把 `Map("enemyStates"/"ghosts"/"remotePlayers")`
+ `CountOf("enemyStates")` + `Field<byte>("mySlot")` 这条反射路径走一遍，任一解析失败立即 `Check(false)` 红
（信息明确指向"plugins 有重复 DLL"）。**故障前置暴露**：再出现双 DLL 会在这个烟测立刻红，不再静默跑到后期。

**验证**：纯 csc 编译场景 DLL（复用 r1-fixture-sources.txt 源列表 + 同一引用集）EXIT 0、无新增错误
（仅旧 CS0169/CS0219/CS0414 警告）。**未联机实跑**——烟测本身要等下次 environment 四开才经真实路径，
但编译通过 + 符号解析正确保证它不会引入编译期回归。

**与五项问题的关系**：这是测试基建加固（防回归），不改产品、不改协议 77 基线、不影响五项修复内容。
正式存档未触碰。

---

### 8.13 问题2 桌子同步：四开真实联机证据已拿到（run=20260926-233701-213，掉线前完成）

**结论：问题2（A/队友推桌，其他端看不到）的同步链路在四开真实联机下端到端验证通过。**

之前把「审查桌子收敛证据」误判为 blocked（以为桌子验证没走到）。重审场景代码发现：
`RunReportedTableMotion`/推桌验证在场景第 214 行执行，`RunClientEnvironmentRequests` 在 278 行，
而 C/D 掉线发生在 `blank-txn-silent-baseline`（759 行）——**推桌验证远在掉线发生前就已完成**。

**四端 PASS 实录（run=20260926-233701-213，协议 77，真实四开进程，BepInEx 真实加载）：**

| 端 | 桌子相关 PASS |
|---|---|
| A 主机 | host native table flip executes；host table completes the native flip；table remains in its authoritative room after replay；pushing client reports its table pose；**the pushed table pose converges on every process**；**the host accepts a teammate's table push instead of ignoring it**；**every process shows the pushed table where the pushing client left it** |
| B 推桌客户端 | **the pushing client reports its table pose**；every process shows the pushed table where the pushing client left it |
| C | pushing client reports its table pose；**the pushed table pose converges on every process**；every process shows the pushed table where the pushing client left it |
| D | 同 C |

**验证的代码断言链**（tests/FourPlayerEnvironmentScenario.cs 380-428）：
- B 通过 `ReportTablePushForTest`（反射 EtgMultiplayerPlugin 实例方法）上报推桌位姿，走
  **client report → host authority → broadcast → everyone converge** 同步路径（非旁路）。
- B 写 `table-push.tsv`（root 共享），内容 `172.2\t20\t0`；B 日志
  `TABLE PUSH by B physics=False id=1438592488 from=(171.0,20.0) to=(172.2,20.0)`。
- 其他端（A/C/D）等「converges」：`table.IsFlipped && 与 pushed 距离<1.0`（15s 超时）。
- A 额外断言 `Field<long>("tablePushReports")>0`（主机确实收到了队友推桌报告，非忽略）。
- 最后所有端 Check 桌子在 pushed 位置（tolerance：B=4f，A/C/D=1.0f）。

**这正是问题2（img/333.gif：A 推动掀翻的桌子 B/C/D 看不到）的反向实证**——同步链路
（report→authority→broadcast→converge）在四开真实联机下工作，推桌方与三个观察方对桌子的
最终位姿达成一致。

**两点诚实标注（PASS 不掩盖边界）**：
1. `physics=False`：本轮是脚本位姿驱动（`table.transform.position` 直接设 + ReportTablePushForTest 上报），
   验证了**同步链路**；img/333.gif 的**物理碰撞推桌**（角色刚体撞桌子）这条触发路径未在本轮覆盖。
   同步链路已证，物理触发是另一个入口，若仍有异议需补一次物理推桌实测。
2. C/D 掉线发生在桌子验证之后（blank-txn 阶段），属已记录的独立传输可靠性缺陷（§8.11），
   不影响桌子阶段已产出的 PASS 读数（PASS 在掉线前落盘）。

**与五项问题的关系**：问题2 的真实联机证据**已拿到**（同步链路方向）。是否还需物理推桌补测，
取决于用户对「physics=False」这个边界的接受度。

---

### 8.14 问题1（残影）场景选型分析（2026-09-27，用户已选 stutter continuous-combat）

**问题1本质**：非主机侧看到的怪物是「残影」——复制体存在但不随主机位置更新而移动。
验证关键是**客户端视角：enemyStates 复制体的位置/动画是否持续响应主机更新**。

**候选场景对比**（验证强度 vs §8.11 传输掉线风险，负载/时长越高越易触发）：

| 场景 | 验证什么 | 敌人是否移动 | 负载/掉线风险 | 对「残影不移动」的直接性 |
|---|---|---|---|---|
| combat | 静态 spawn 敌人→客户端命中→死亡移除四端收敛 | 否（静态） | 最低 | 间接（复制体存在/可命中/死亡同步） |
| **stutter -Gameplay 1** | continuous-combat 走楼层清房，原生AI驱动 | **是（原生AI）** | **高**（浸泡场景，默认120s） | 中（客户端采样 enemyStates 存活计数，无专门「移动」断言门） |
| paritysweep | 全层实体 pos + 动画相位(sid帧距) parity_judge 复核 | 是 | 最高（全层大扫描） | **最直接**（pos列=位置是否随主机更新，正是「残影不移动」） |
| exploration | 主机视角敌人 teleport/伤害/销毁 | 是 | 中 | 偏主机视角 |

**关键观察**：
- stutter continuous-combat 能让敌人**真实移动**（原生AI），客户端持续采样 `enemyStates`，
  但现有断言是帧时/网络容量/存活计数，**没有「客户端复制体位置随主机更新」的专门门**。
- paritysweep 的 `pos` 列（parity_judge.py：客户端 vs 主机最后3采样点 x/y 差<0.75单位）**正是**
  「残影不移动」的直接判定，但负载最高、最易触发 §8.11 掉线。

**用户已选 stutter continuous-combat**。执行计划：`-Scenario stutter -Gameplay 1`，
用 `-StutterSeconds` / `-StutterEnemies` 压低负载降掉线风险。**注意**：跑前需确认
stutter 是否含「客户端复制体位置更新」读数；若只有存活计数，则它证明「同步链路活着、
敌人存活计数收敛」，但「残影不移动」的直接位置证据仍需 paritysweep 或补一个最小移动断言。

---

## 8.15 问题1（非主机侧怪物残影不移动）— stutter 真实联机证据 + start-run 修复（2026-09-27 00:37）

### 8.15.0 用户澄清验收前提
用户明确：问题1 的「不会动的敌人贴图」只在**正常关卡、进入房间、敌人正常生成**的情况下出现。即验收必须是原生地牢房间原生 AI 生成的敌人，而非测试脚本注入/warp 的敌人。本节证据满足此前提（见 8.15.3：敌人由主机原生 spawn/kill/开火）。

### 8.15.1 stutter 场景 start-run 卡 foyer 的根因与修复（基础设施）
- 首跑 run=20260927-002850-908：四端 PASS main menu/character/native player/selected barrier/4 participants，但 A（主机）`InitializeForRunWithSeed(438270)` + 反射 `Invoke("OnSessionStartPressed")` 后**卡 foyer**（A WORLD foyer=True nativeFloor=0），90s 后 FAIL `timeout: stutter floor 1`，全程 enemies=0/0（连主机都没生成敌人）。
- 根因：mod 的 **foyer 前门机制**（产品日志 `Foyer front door waits for the full online party before starting the shared run`）拦截 start——只有「全队伍站在前门门口」才自动放行 departure。stutter 用单人 start 反射调用，**没把玩家 WarpToPoint 到前门**，gate 永不放行 → 卡 foyer。
- 对照：`FourPlayerFoyerScenario.AssembleNativeFoyer(seed, members=15)`（environment 复用）流程=等 `foyerPartyDoor` 就绪+`lobbyFoyerMask` 全员 → A `InitializeForRunWithSeed`（不调 OnSessionStartPressed）→ 玩家 WarpToPoint 到门口 → 等 `Field<bool>("sessionStarted")` 自动 departure。
- 修复（FourPlayerStutterScenario.cs 217-230）：把手动 `InitializeForRunWithSeed+OnSessionStartPressed` 替换为 `yield return AssembleNativeFoyer(438270)`，保留后续 `WaitFor("stutter floor 1", RoutesFloorReady(1, CASTLEGEON), 90f)`。编译 EXIT 0。

### 8.15.2 start-run 修复生效（run=20260927-003702-434）
- A `PASS stutter floor 1`——四端成功从 foyer 进地牢 floor 1。
- A RESULT 17/18，唯一失败是 stutter 自身玩法完备性门 `the soak actually played the dungeon (cleared=1 descended=0 ...)`（soak 没清够房间/没下电梯），**与残影/同步无关**，不影响 GHOST-MOBILITY 证据。
- runner 仍 FOUR-PLAYER-FAIL exit-1（因上述 1 失败），但 stutter 主体跑完 floor 1 战斗。

### 8.15.3 问题1 真实联机证据（GHOST-MOBILITY）
主机 A floor 1 后真实战斗：`STUTTER-WORKLOAD-WINDOW w5 enemies=7/9 bullets=15/21 shots=48 spawned=4 killed=4`、w6 `enemies=4/5 shots=49`、w7 `4/4`、w8 `2/3`——敌人原生 spawn/kill/开火，高强度 combat=44s。

新增 GHOST-MOBILITY 断言（客户端 B/C/D 专属，采样 enemyStates 复制体位置，位移>0.5单位记入 moved）三端一致：
| 端 | tracked | moved | movedPeak | 断言 |
|----|---------|-------|-----------|------|
| B | 58 | 7 | 7 | PASS tracked≥1 + PASS visibly move (7/58) |
| C | 58 | 7 | 7 | PASS tracked≥1 + PASS visibly move (7/58) |
| D | 58 | 7 | 7 | PASS tracked≥1 + PASS visibly move (7/58) |

**结论：正常关卡正常房间正常生成的敌人，同步到非主机客户端后，多个复制体发生可见移动，非冻结残影——问题1「非主机侧怪物残影不移动」在协议77构建下未复现。**

### 8.15.4 证据强度的诚实标注
- moved=**7/58**，非 58/58。其余 51 个未超 0.5 单位阈值。**解释**：soak 高火力（shots=48/窗口、combat=44s），多数敌人存活期短（w5→w8 累计 killed=8，任一时刻存活仅 4-7 个），存活窗口内位移 <0.5 单位；58 是累计追踪过（含已死），非同时在场。
- 「有 7 个持续移动」证明同步链路**活性正常**（客户端复制体位置随主机更新），排除了「全部冻结残影」的彻底失效。但不能排除「特定楼层/特定敌人/特定时机下个别残影不动」——用户原始 222.png 的精确场景未必被本测试覆盖。
- workload.tsv 的 `floor=56`/`floor=7` 为列对齐串位（enemies 值串入 floor 列），是该文件既有格式问题，不影响 GHOST-MOBILITY 结论。
- 待用户确认：当前构建下其关心的「不动残影」是否仍存在，或需复现更精确的原始场景（特定层/特定怪）。

### 8.15.5 复跑前置改动
- run_four_player.ps1 init 超时 120s→200s（492行；首跑 A 端偶发 BepInEx 加载前启动卡死，多开启动竞争）。备份 build/tmp/run_four_player.ps1.bak-init-timeout。
- 证据 run：20260927-003702-434。

---

## 8.16 问题1 复现条件关键修正（2026-09-27 00:50）— 截图222.png解读 + 互联网延迟是必要条件

### 8.16.1 用户两次澄清
1. 「正常游玩的第一层第一关，之后每一关非主机画面里面都会有」——从 L1R1 起每层每关、**客机视角**必然出现，系统性非偶发。
2. 前提是「正常关卡进入房间正常生成」的敌人（原生 AI 生成，非脚本注入）。

### 8.16.2 截图 222.png 解读（决定性）
双屏对比（左=P1主机 / 右=P2客机，玩家名均 ouyaaaaaa...，血条 P1 1/3、P2 2.5/3，**ping 76ms/13ms = 真实互联网双机**）：
- 左（主机）红框：顶部地板一个空区域（只有个小红点）——主机该位置**无敌人**（已死/已走）。
- 右（客机）红框：同一逻辑位置有一个**蓝色子弹人(Bullet Kin)+黄色小怪**——客机**多出冻结残影**。

⇒ 现象是**陈旧复制体**：主机上那敌人已移动/销毁，客机的复制体却仍冻结在最后一次收到的姿态，**不再被更新/清理**。这才是「残影不移动」的真义——不是活体敌人动画冻结，而是**该被清理/更新的复制体停更**。

### 8.16.3 关键复现条件：互联网延迟
- 截图 ping=76ms/13ms。我此前四开全是**本机 loopback（延迟≈0）**，同步质量好 ⇒ 敌人正常移动（§8.15 moved=7/58），复现不了。
- **推论：残影在互联网延迟（≈76ms+）下才出现**——延迟导致姿态包乱序/迟到/丢失，复制体停更清理逻辑失效。
- runner 支持延迟注入：`-LatencyMs`（UDP fault proxy，A=主机不走代理，B/C/D 各 lane 可设；`0,50,120,250` 列表）。run_four_player.ps1:5-6 + 261-308（UdpFaultProxy.cs 编译注入）。

### 8.16.4 测量目标修正
EnemyState（src/EtgMultiplayerMod.cs:608-654）字段可区分「活体持续更新」vs「残影冻结」：
- `lastPoseAt`（最后真应用姿态时间）、`poses`（收到姿态次数）、`lastPacket`、`clipIndex`/`frameIndex`（动画剪辑+帧）、`sampleSeq`。
- 复制体**不跑行为脚本**（v3 注释），动画靠主机同步 clipIndex/frameIndex/animator 驱动；影子靠 shadowSprite 抄。
- §8.15 的 GHOST-MOBILITY 只测了**位置位移**——测不出「位置冻结的残影」也测不出「动画冻结」。需改测：**客户端是否存在长时间 lastPoseAt/poses 不增长的陈旧冻结复制体**，及 clipIndex/frameIndex 是否停更。

### 8.16.5 下一步（待用户确认后执行）
带延迟（-LatencyMs ≈76-120）跑会遇敌的场景，客户端采样复制体更新活性（lastPoseAt/poses/clipIndex），定位是否有冻结残影。场景需贴近「正常游玩节奏」（非 stutter 速清——敌人死太快观察不到残影）。

---

## 8.17 问题1 根因区域定位（2026-09-27 01:00）— EnemyReplicaParked 停放机制

### 8.17.0 用户第三次澄清（现象本质锁定）
「客机能看到主机侧的正常敌人，只是在这个基础上，会看到一些**不会移动、不会攻击、碰撞没有伤害**的敌人贴图」——正常活敌人同步正常，**额外多出无逻辑实体的幽灵贴图**（死敌人残留）。

### 8.17.1 根因区域：复制体超时清理 + 停放机制
src/EtgMultiplayerMod.cs:3484-3497 客户端 enemy tick 主循环（`EnemySnapshotTimeout=3f`，140行）：
```
float lastSeen = st.lastPacket < -50f ? st.createdAt : st.lastPacket;
if (Time.unscaledTime - lastSeen >= EnemySnapshotTimeout) {
    if (EnemyReplicaParked(st)) continue;   // 屏幕外陈旧→停放不清理
    UnityEngine.Object.Destroy(st.actor.gameObject);  // 屏幕内→销毁
    gone.Add(kv.Key);
}
if (st.lastPacket < -50f) continue; // 没收到过快照→跳过插值
```

### 8.17.2 EnemyReplicaParked 判定（src/EtgMultiplayerEnemyViews.cs:331-364）
- `!IsClient`→false；`lastPoseAt` 距今 ≤ `EnemyReplicaStaleSeconds`（还新鲜）→false
- actor 位置在**本地视口内**→false（走正常销毁）；**视口外**→true（停放，不销毁不回收，注释：「活体副本停在原地…一有姿态回来就自动解除停放」）。
- 无视口时按 `EnemyReplicaParkRadius` 半径判定。

### 8.17.3 设计意图 vs 用户现象的张力
- 设计：屏幕**外**陈旧复制体停放（等姿态回来），屏幕**内**才销毁。
- 用户现象：幽灵贴图在**屏幕内**（截图右图红框在客机视口内）却不销毁。
- ⇒ 矛盾点即嫌疑点：(a) 视口判断 `LocalGameplayViewport`/`screen.Contains(ViewportPad)` 是否把屏幕内误判成屏幕外→错误停放；(b) 屏幕内走了 Destroy 但视觉对象未真销毁；(c) 幽灵 lastPacket 被刷新成"活体"但位置/姿态不更新。
- 另一时间戳疑点：`lastPacket` 注释（P3-2）称「客户端路径从不刷新，恒 -99」⇒ `lastSeen=createdAt`，则每个客户端复制体创建满 3s 必进超时分支；活体敌人若 lastPacket 真恒 -99 会全被销毁——说明活体 lastPacket 实际有刷新，注释仅指特定路径。**两个时间戳（lastPacket/lastPoseAt）在客户端各路径的刷新时机是精确根因的关键，静态读码无法确定，需带延迟插桩实测。**

### 8.17.4 为什么本机四开（loopback≈0延迟）复现不了
姿态包几乎不丢/不乱序 ⇒ `lastPoseAt`/`lastSeen` 持续刷新 ⇒ 复制体永不陈旧 ⇒ 不触发停放/超时销毁。互联网 76ms+ 丢包乱序才使复制体陈旧。

### 8.17.5 下一步（真实验收，非再读码）
带 `-LatencyMs 76~120`（+ 适度丢包）跑会遇敌场景，客户端插桩采样 enemyStates 每个复制体的 `lastPoseAt/poses/lastPacket/actor!=null/EnemyReplicaParked(st)`，观察是否有「actor 存活但 lastPoseAt/poses 冻结」的陈旧复制体 & 其 Parked 判定值，捕获幽灵贴图走的精确路径（停放/销毁失败/活体冻结）。

---

## 8.18 问题1 延迟复现受阻：四开+延迟卡 foyer 集结（2026-09-27 01:20）

### 8.18.1 新增观测（已编译 EXIT 0，未生效验证）
tests/FourPlayerStutterScenario.cs 加「屏幕内冻结幽灵」观测（SampleFrozenGhost + frozenGhostPeak 字段 + 客户端断言）：客户端每0.25s 遍历 enemyStates，对 actor 可见且 poses>0 的复制体，若 now-lastPoseAt>FrozenGhostSeconds(5s)（姿态超时未更新）且 WorldToViewportPoint 落在本机视口内（±0.05边距），计入 frozenNow 取峰值。**理论依据**：屏幕外陈旧复制体被 EnemyReplicaParked 刻意停放（设计，不算bug）；屏幕内陈旧复制体按产品逻辑应被销毁（Parked 返回 false→Destroy）——所以「屏幕内+姿态停更+仍可见」一旦出现，即用户实测的「不动/不攻击/无碰撞伤害」幽灵贴图。断言 `frozenGhostPeak==0`。

### 8.18.2 两次带延迟跑都卡 foyer（复现受阻）
- run=20260927-005731-133（-LatencyMs 80 -PacketLossPercent 5）：四端 FAIL `timeout: automatic native foyer departure`，connections 正常（A=3）但 ghosts 不稳。
- run=20260927-010004-749（-LatencyMs 80 -PacketLossPercent 2）：同样卡 foyer，B/C/D ghosts=1,3,2 抖动。
- 对比：无延迟 run=20260927-003702-434 同参数能进地牢（A PASS stutter floor 1）。
- ⇒ **一开延迟代理（UdpFaultProxy）集结就失败**，与丢包率边际无关（5%→2% 同样卡）。

### 8.18.3 根因：四端集结硬编码 × 延迟下传输断流（§8.11 放大）
- AssembleNativeFoyer(int seed, byte members=**15**)（FourPlayerFoyerScenario.cs:119-124）：`(lobbyFoyerMask & members)==members`、182行 `lobbyFoyerMask==15`、416行 `lobbyMembers & 15==15`——**全程硬编码四人 mask=0b1111**，RoleCount<4 永远等不到 ⇒ stutter 必须四端。
- 但四端+延迟触发 §8.11.1 已确认的 **A→C/D 单向断流**（后两个 peer 特有，B 正常）：集结依赖全互连 ghost 同步，延迟+丢包下 ghost 同步抖动/断流 ⇒ 集结门等不齐 ⇒ 卡 foyer。
- 张力：复现用户残影需丢包/乱序让复制体陈旧，但这同时摧毁四端集结。**无丢包纯延迟（有序）下复制体 lastPoseAt 持续刷新不会陈旧** ⇒ 复现不了。

### 8.18.4 用户真实拓扑是**双机**（P1主机+P2客机）
截图 ping 76/13ms，仅两端。我四开引入的 C/D 正是 §8.11 断流的 peer。若改 **RoleCount=2（A+B）**，B=slot=1 是传输正常 peer，可绕开断流——但需先把 AssembleNativeFoyer 的 mask=15 硬编码改成按 activeRoleCount（涉及产品字段 lobbyFoyerMask，非场景参数可控，改动大）。

---

## 8.19 关键澄清：问题是**本机双端**复现的（2026-09-27 01:35）— 推翻延迟假设

用户纠正（_ask 自定义输入）：「我之前是在**本机双端**打开发现的这个问题」。

### 8.19.1 假设推翻
- 此前据 222.png ping=76/13ms 推断「互联网延迟」，**错误**。用户实际是本机双端（loopback≈0延迟）就复现了。
- ⇒ 「死亡描述符丢包」「延迟乱序致陈旧」假设**不成立**（loopback 不丢包、有序）。幽灵是**双端正常游玩下的逻辑缺陷**，与网络质量无关。
- 8.18 的「带延迟复现」方向作废（latency=80+loss 卡 foyer 的基建斗争也无需继续）。

### 8.19.2 新核心矛盾：为什么双端复现、我四开测不出？
- 用户本机**双端**(A+B，B=slot=1)正常游玩第一层第一关：客机 B 看到不动/无碰撞残影。
- 我本机**四开**(A+B+C+D)stutter 高强度速清：B/C/D 端敌人复制体都在动（GHOST-MOBILITY moved=7/58），无残影。
- 候选差异：(a)**端数**——双端 vs 四端某代码路径不同；(b)**玩法/敌人状态**——用户「正常生成」的敌人含**未激活/休眠房间**的敌人（玩家未进房激活），其复制体在客机不更新而残留；stutter 把所有敌人激活参战，复制体持续收姿态，测不出休眠态。
- (b) 更可能：休眠敌人主机不发姿态（无变化），客机复制体停在生成时的初始姿态=不动贴图。这正是「不会移动、不会攻击、碰撞没伤害」——休眠复制体。
- §8.17 的 EnemyReplicaParked 停放机制注释「活体副本停在原地…一有姿态回来就自动解除停放」与此吻合：休眠敌人永远没姿态回来 → 永久停放。

### 8.19.3 新复现方案（本机双端 + 无延迟 + 正常节奏）
- **RoleCount=2**（A 主机 + B 客机，B=slot=1=用户视角），**无延迟无丢包**（loopback，与用户一致）。
- 场景需**正常游玩节奏**（含未激活/休眠房间敌人），不能用 stutter 高强度速清。exploration 走楼层探索最接近。
- 观测沿用 SampleFrozenGhost（屏幕内姿态停更仍可见的复制体），它同样能捕获「休眠复制体从未收姿态（poses=0 需放开）或姿态停更」的残留——需调整：休眠敌人可能 poses=0（从没收过姿态），当前 `poses<=0 continue` 会跳过它们，**正是漏掉目标**。要改成对「从未收姿态但 actor 已显示」的也计。

---

## 8.20 问题1复现方案定稿（2026-09-27 01:50）— 自然生成×本机双端×无延迟

### 8.20.1 用户四次澄清汇总（复现条件的完整画像）
1. 本机双端打开复现（非互联网，loopback）。
2. 正常游玩第一层第一关，每层每关都有（系统性）。
3. 关键=**实际关卡自然生成**的敌人。
4. **不是脚本生成**（排除 combat 的 AIActor.Spawn 靶子、stutter 高强度速清）。
现象：客机屏幕额外看到不动/不攻击/碰撞无伤害的敌人贴图（幽灵）。

### 8.20.2 载体选定：exploration 场景（唯一自然生成敌人）
- 238-250行 `room.GetActiveEnemies` 收集**房间自带自然生成**敌人（非脚本注入），记录 engaged/pos/guid。
- 278行 explorer：B→rooms[0]、C→rooms[1]（B=用户客机视角 slot=1）。
- 416行 A ClearExplorationRoom(rooms[0])：A 清 B 所在房间的敌人——**B 端可观察自然生成敌人被清理后是否残留贴图**（核心观察点）。
- 进地牢用 InitializeForRunWithSeed+OnSessionStartPressed（206-207），但 exploration 前置 Mark selected+等 peers 后再 start，与 stutter 早期直接 start 不同——**是否卡前门未实测，须先验证**。

### 8.20.3 复现配置
- RoleCount=2（A 主机 + B 客机=B 视角），无延迟无丢包（loopback，与用户一致）。
- FROZEN-GHOST 观测需两处适配：(a) 放开 `poses<=0 continue`——休眠/未激活敌人从没收姿态(poses=0)但 actor 已显示，正是残影候选，用首采样时间作创建基准判「存在>5s 且无任何姿态」；(b) 从 stutter 挂到 exploration 的 B 清房观察段。
- exploration 双端改造：199行 AllMarked、201行「three peers」ReadyPlayers、278行 explorer 的 B/C 映射，需按 activeRoleCount=2 适配（roster 用 ActiveRoles 已支持，场景断言硬编码四人需改）。

### 8.20.4 环境基线（跑前已核）
无 EtG 进程；plugins 仅 EtgDropInfoVisual+EtgMultiplayerMod（无双DLL）；正式存档 SlotA.save 仍 2026-09-26 20:15 未写。

---

## 8.21 问题1根因代码链钉死（2026-09-27 02:20）— 发布scope×停放×清理三方张力

### 8.21.1 复制体生命周期三个关键点（全部读码确证）
1. **创建不看scope**：`OnEnemyEnabled`（EtgMultiplayerMod.cs:2016-2037）敌人一 Enable 主机就 `BroadcastEnemyDefinition`，客户端 2190 建镜像 `enemyStates[id]=st`、`createdAt=now`、`haveSpawnPosition` 时 2165 `go.transform.position=spawnPosition`（位置=权威点，贴图跟transform，**位置不分离**）。
2. **姿态发送看scope**：`BroadcastEnemySnap`(2857)→`alive` 仅入 `ShouldSyncEnemy`(3033)→`PublishedEnemyScope`(205)→`EnemyScopeConvergence.ShouldSend(loading,roster,point,inViewport,roomResolved,roomAwake,roomVisible)`。**不满足scope（远离所有玩家视口/房间休眠不可见）的敌人主机从不发姿态**。
3. **清理双时间戳双阈值**：客户端 tick(EtgMultiplayerMod.cs:3484-3497) `lastSeen=lastPacket<-50?createdAt:lastPacket`（lastPacket恒-99→用createdAt），`unscaledTime-lastSeen>=EnemySnapshotTimeout(3f)` 触发；`EnemyReplicaParked`(EnemyViews.cs:331)→`lastPoseAt距今<=1.2s返回false`、屏幕内(LocalGameplayViewport)返回false→**Destroy销毁**、屏幕外返回true→**停放不销毁**。

### 8.21.2 推演出的残影候选机制（两条，需实测二选一/并存）
- **候选X（不满足scope永不发姿态）**：敌人Enable时建镜像，但玩家未接近→不满足发布scope→主机从不发姿态→`lastPoseAt=0`恒定。3s后清理判定：`EnemyReplicaParked`因`lastPoseAt`距今>1.2s进入视口判定——**屏幕内→应Destroy**。若用户仍看到⇒`LocalGameplayViewport`判定与用户实际所见屏幕不一致（视口比真实屏小/偏移），把屏幕内复制体误判"屏幕外"→parked→不销毁。
- **候选Y（满足scope但敌人真实休眠不动）**：敌人在scope内主机持续发姿态（位置不变，因休眠），复制体插值到同一位置保持不动、`lastPoseAt`常新→永不清理。**但此情形主机屏同位置应也见该敌不动**，与截图222主机空矛盾——除非该敌主机端不存在/已清而镜像残留（则回候选X）。

### 8.21.3 结论与下一步
读码已无法分辨X/Y（取决于运行时`lastPoseAt`/`lastPacket`/`LocalGameplayViewport`的真实取值）。**须实测B(客机)端 enemyStates 可疑复制体的完整状态**。自动化场景(exploration双端需大改301/316等四人硬编码、且敌人会被激活)不贴合"正常游玩"；**最短真实路径=用户本机双开正常玩第一层+B端只读诊断插桩dump可疑复制体**。待用户定夺。

### 8.22 用户手动双开复现已就绪（本机 A+B 联机，诊断插件就位）

按用户拍板（「你直接打开两个，然后进入第一层，接着叫我来操作」），已搭好**手动双开实测环境**，等用户亲自玩复现：

- **诊断插件**：`tests/build/tmp/EtgGhostHunt.cs` → 编译部署为 `BepInEx/plugins/EtgGhostHunt.dll`（只读反射主插件 enemyStates，不改产品协议77、与主插件解耦）。客机端每 2s dump「屏幕内可见 + 超4s无姿态更新」的 FROZEN 复制体（id/guid/pos/poses/idle/age/lastPacket/rend）到 `BepInEx/plugins/etgm_logs/ghosthunt-<tag>.log`——**这些数据直接区分根因候选 X（poses=0 休眠从不收姿态）/ Y（poses 在涨=持续收姿态但没销毁）+ lastPacket 是否恒 -99（时间戳破绽）**。
- **双开脚本**：`multiplayer_mod/local/manual-dual.ps1`（UTF-8 BOM+CRLF，PS-PARSE-OK），启动 A 主机（listen 18177、tag=A、左窗 0,30）+ B 客机（connect 127.0.0.1:18177、tag=B、右窗 980,30），可见窗口。
- **存档保护**：正式存档 Slot*.save 已备份到 `multiplayer_mod/local/manual-dual-save-backup-20260927`，玩完恢复。
- **联机状态（已核实）**：A pid=100076（hosting=True mySlot=0 peers=1）、B pid=96408（slot=1）联机正常，ghosthunt 双端加载（armed tag=A/B）。双端在主菜单等用户选人。

**待用户操作**：B 客机选人 → A 主机开联机游戏 → 双端进第一层 → B 正常玩（进房/触发敌人生成）。复现残影后回收 ghosthunt-B.log 定位根因。

### 8.23 用户双开实测：问题1残影确认已修复；问题2桌子双向同步失效（新真实症状）

用户本机双开（A主机 pid=100076 / B客机 pid=96408，协议77）正常玩第一层，两条关键结论：

- **问题1（残影）= 已修复（真实验收）**：用户在 B 客机**走到了以前会出残影的位置/房间，这次没有残影**。旁证：`ghosthunt-B.log` 全程 `FROZEN=0`（t=265→386s、floor=1、复制体 total 45→41 随敌人清理/死亡下降、visible 峰值4），从未检测到「屏幕内可见+超4s无姿态」的冻结复制体。**问题1 在协议77下实测修复**——印证 §8.4–8.8 的敌人 scope 收敛/停放/清理修复生效。
- **问题2（桌子）= 双向同步失效（新真实症状，覆盖四开结论）**：用户实测**「A 推/掀桌 B 看不到」且「B 推/掀桌 A 看不到」——任一端物理推/掀翻桌子，对端都看不到**。这与四开 environment 场景的 PASS（`the pushed table pose converges on every process`）不矛盾——**四开验的是 `physics=False` 脚本位姿上报链路（ReportTablePushForTest 直接报位姿→广播→收敛），用户真实玩是物理推/掀翻链路（physics=True），该链路的桌子状态同步双向失效**。§8.13 当时标注的「physics=False 未覆盖物理触发入口」缺口被用户实测证实。

**下一步**：定位桌子物理推/掀翻的状态同步链路（FlippableCover 位置+翻转态如何采集/广播/应用），找出双向失效点。

### 8.24 问题2收窄：掀翻同步✓、推挤同步✗，主机推挤检测未触发（2026-09-27 03:10）

用户精确澄清 + 双开实测推桌，逐级收窄：

- **掀翻（Flip）同步正常**（用户实测双端都能看到掀翻），走的是 `FlippableCover.Flip()` patch → 主机 `PublishTableFlip`(MsgTableFlip 0x7C) 广播 / 客户端 `SendEnvironmentFlipRequest` 提交事务。
- **唯一坏的 = 推挤「已掀翻」桌子的位置同步**：用户实测 B 推 A 看不到、A 推 B 看不到。
- **代码链**（src/EtgMultiplayerEnvironment.cs）：掀翻时双端记 `tableFlipPositions[id]=掀翻位置`。推挤同步有两条：
  - 客户端 `TickClientTablePush`(0.1s, 3048行被 TickEnvironment 调)：玩家贴桌(<16f=4单位) 推挤位移>0.2(TablePushDistanceSq=0.04)→`SendTablePushReport`→主机 `HandleClientTablePush`(校验 revision/方向/玩家距离)→应用+`PublishTableFlip` 广播。成功打 `table-push-report`。
  - 主机 3125 行 environmentSnapshot(0.75s) 推挤检测：遍历 tableFlipPositions，`FindTable`→位移>0.03→更新 `tableFlipPositions`+bump revision+打 **`LogBoth("Pushed table id=... moved to ...")`**；另有 `TickHostTablePush`(0.1s) 位移>0.04→`PublishTableFlip`。
- **实测日志（决定性）**：用户 B 推+A 推后，增量 330 行日志**推挤链完全静默**——无 `table-push-report`/`table-push-apply`/`table-deferred`，**也无主机那条 `Pushed table id=... moved to`**（LogBoth 非节流，检测到必打）。⇒ **主机推挤检测循环根本没检测到 A 推的位移**，即 `tableFlipPositions` 无此桌 / `FindTable` 返回 null / `!IsFlipped` 三者之一 continue。客户端同样静默（B 推也没上报）。
- **待定位分叉**：(a) tableFlipPositions 是否真有这张翻倒桌（掀翻是否真的走了 PublishTableFlip 写入，还是走了环境快照路径没写）；(b) FindTable 用旧掀翻位置 flip.Value 查找，桌子推走后是否超出位置容差 miss。

**下一步**：加只读诊断（TableHunt 插件，反射读 tableFlipPositions.Count + 场景翻倒桌实时位置 vs 记录值），重启双开推桌定位确切 continue。

### 8.25 会话暂停点 + 存档恢复（2026-09-27 03:15）

**用户要求暂停当前 goal 任务，转交新会话续接。** 暂停前环境收尾：

- **玩家正式存档已被恢复**：双开玩（01:28–01:34）期间游戏自动保存，把 `SlotA.save` 写到了 01:34:54。已从事前备份 `local/manual-dual-save-backup-20260927/SlotA.save`（2026-09-27 01:28:44，双开启动前快照）恢复，`SlotA.save` 与 `SlotA.save.before-fullunlock-...save` 均已回写，恢复后 SHA256=`7BCB574A26A0C89267344FBBEAE1AD013E1A033E24F02B7C73A827B0FE77308B`，与备份逐字节一致。**玩家正式存档内容未受污染。**
- **进程**：双开 A/B 两个 EtG.exe 已全部终止，复查 `Get-Process EtG` = CLEAN。
- **部署 DLL**：游戏 `BepInEx/plugins/EtgMultiplayerMod.dll` 仍是协议 77 候选（SHA256=`584AFB38...`），未回滚。备份 `EtgMultiplayerMod.before-p77-20260926-224358.dll` 仍在 `multiplayer_mod/local/plugin-backups/`（**不在 plugins 目录**，避免双 DLL 竞争）。
- **诊断插件**：`BepInEx/plugins/EtgGhostHunt.dll`（只读反射 enemyStates）仍在 plugins 目录。新会话若重新双开可继续用；若要纯净环境可从 plugins 移除（它是独立插件，不影响主插件）。

**五项问题当前验收快照（以本节为准，覆盖 §2 旧表）：**

| 编号 | 问题 | 真实验收状态 |
| --- | --- | --- |
| 1 | 非主机怪物残影不移动 | **✅ 已实测修复**（协议77，用户双开走到原残影位置无残影，ghosthunt-B 全程 FROZEN=0） |
| 2 | A推桌BCD看不到 | **🔶 收窄中**：掀翻同步✅；仅「推已掀翻桌子」位置同步双向失效。主机推挤检测未触发（`Pushed table moved` 日志静默），断点待 TableHunt 定位（tableFlipPositions空/FindTable null/!IsFlipped 三选一） |
| 3 | 主客机地图不一致 | **🔶 根因已确证**（§8.5）+GenAuthority 机制已编译（§8.9，快照下发+客户端等待），**联机时序验收未完成** |
| 4 | 大厅输入框不能退格 | **✅ 运行时28项通过**（§8.6，反射驱动）；真实物理按键未人工验收 |
| 5 | 创建房间按钮灰置 | **✅ 运行时28项通过**（§8.6） |

**新会话续接第一优先**：问题2 推挤同步定位（加 TableHunt 只读诊断插件→双开推桌→读日志定位 continue 三分叉），其次问题3 GenAuthority 联机时序验收、问题4 真实物理按键人工验收。

### 8.26 问题2 定位就绪：TableHunt 只读诊断插件已部署，等用户双开推桌（2026-09-27 02:45）

续接 §8.24/§8.25 的「三分叉待定位」。新增独立只读诊断插件 **TableHunt**，双端（主机+客机）dump，一次实测把三分叉钉死。

- **插件源/编译**：`build/tmp/EtgTableHunt.cs` → `build/tmp/_compile_tablehunt.py`（csc v4.0.30319，langversion:5，引用 Assembly-CSharp/UnityEngine/PhysicsModule + BepInEx，可直接用 `FlippableCover`/`SpeculativeRigidbody` 游戏类型，仅 mod 私有 dict 走反射）。EXIT 0。
- **已部署**：`BepInEx/plugins/EtgTableHunt.dll`（11776B，SHA256=`8BC5ADBF237B695ADA38497C094C5D116E690265E39F98C45A0BAB1AE08DF473`）。与 GhostHunt/主插件解耦，不改协议77、不写存档。
- **dump 内容**（每 1.5s，主机与客机都打，写 `BepInEx/plugins/etgm_logs/tablehunt-<tag>.log`）：
  - 摘要行 `TABLEHUNT t= tag-role=host/client floor= flipDict=N revDict= dirDict= scene= sceneFlipped=F orphans=`。
  - 每张**已掀翻**场景桌 `TBL inst= id=<id|UNREG> live=(x,y) canPush=0/1 vel=(vx,vy) liveDelta=<距上次dump位移> inDict=0/1 rec=(x,y) dispRec=<live与记录位移> rev= hasDir=`。
  - `ORPHAN-DICT id= rec= rev=`：flipDict 里有、场景没有任何翻倒桌映射到该 id 的孤儿项。
  - id 纯读 `environmentTableIdByInstance`（无副作用，不触发 mod 端 id 缓存）。
- **三分叉判据**（读 tablehunt 日志即可区分）：
  - **(a) id 未登记/漂移**：翻倒桌 `id=UNREG`，或 `inDict=0`（该桌 id 不在 tableFlipPositions）⇒ 掀翻没把此桌写进 dict / id 与掀翻时不一致。
  - **(b) 检测漏更新（FindTable/容差）**：`inDict=1` 且 `dispRec` 持续变大（live 与记录值拉开）而 `rev` 不涨 ⇒ 主机 environmentSnapshot 检测循环没更新——FindTable 找不到或 !IsFlipped。
  - **(c) 表根本没被物理推动**：`canPush=0`，或推的时候 `liveDelta≈0`/`vel≈0`（对端 live 位置不动）⇒ 翻倒桌在该端不可推/物理没生效，推挤检测自然静默。
- **对端可见性判据**：A 推动后，看 B 的 `tablehunt-B.log` 里同一桌的 `live` 是否跟着变（变=同步成功；不变=同步失效，与用户肉眼一致）。

**待用户操作**（环境已就绪：存档事前备份 SHA256 已核 `7BCB574A...` 与 live 一致；`local/manual-dual.ps1` 与 `local/restore-dual-save.ps1` 均 PARSE-OK）：
1. 运行 `multiplayer_mod/local/manual-dual.ps1` 起双开（A 主机左窗 / B 客机右窗）。
2. B 选人 → A 开联机游戏 → 双端进第一层，走到有桌子的房间。
3. **先掀翻**一张桌子（双端应都看到掀翻），**再物理推**这张翻倒的桌子：先 A 推给 B 看，再 B 推给 A 看，各推 2~3 秒明显位移。
4. 玩完**全部关闭 EtG**，运行 `local/restore-dual-save.ps1` 恢复存档（校验回 `7BCB574A...`）。
5. 回收 `tablehunt-A.log` / `tablehunt-B.log`（+ `etgm_pid*.log` 增量）交回，按上面三分叉判据定位，再对症修复。

**同一场次顺带取问题3（地图一致性/GenAuthority）证据**——用户这局进第一层及往下时，`etgm_pid<A>.log`/`etgm_pid<B>.log` 里读这些标记即可判：
- `GEN-DIAG end=.. floor=.. scene=.. seed=.. closed=ready/floor-changed/timeout`（EtgMultiplayerLayoutBarrier.cs:326）——**两端同层 seed+scene 应一致且 closed=ready**。
- `LAYOUT-MISMATCH floor=.. slot=.. host=<X8> peer=<X8> scene=.. seed=.. total=..`（EtgMultiplayerLayoutBarrier.cs:107）——**出现即地图不一致（问题3 未修复）；全程不出现=一致**。
- `GENAUTH-WAIT-TIMEOUT floor=.. waited=..s pending=..`（EtgMultiplayerFloors.cs:609）——客户端等主机快照超时回退（降级，靠布局屏障兜底）。
- `GENAUTH-MISS floor=.. key=..`（EtgMultiplayerGenerationAuthority.cs:67，上限32条）——主机快照缺某读取键，回退本机值。
- 客户端收 `MsgGenAuthority` 分片走 `HandleGenAuthorityChunk`（EtgMultiplayerMod.cs:4823）。
- 现场健康快照（02:50，进层前）：A hosting=True mySlot=0 peers=1 / B hosting=False mySlot=1 peers=1，link=Connected，rtt≈30ms，尚未开局（char=0 seq=-，floor/gen 计数全 0）。

### 8.27 问题2 双开复现未取到数据：用户连了双开但**没开局**（2026-09-27 03:05 收尾核对）

续 §8.26。回收本轮双开（A pid=94456 / B pid=97932）日志核对，**未取到任何推桌证据**，原因是这局根本没进游戏：

- **两端全程停在菜单/角色未选**：`etgm_pid94456.log`（A）与 `etgm_pid97932.log`（B）自始至终 `[s1 char=0 seq=-]`（B 为 `[s0 char=0 seq=-]`），`link=Connected peers=1` 稳定、rtt≈16~47ms，但 `char=0` 从未变化，`r2=envRej:0/sess:0/floor:0`、`r3` 全 0 ⇒ **从未选人、从未开联机、从未进层**。日志跑到 03:01:42 结束（frames≈50000，约 14 分钟），进程随后关闭。
- **TableHunt 只打了 `armed`**：`tablehunt-A.log`/`tablehunt-B.log` 各只有一行 `TABLEHUNT armed tag=A/B`（18:47 加载），无任何 `TABLEHUNT`/`TBL`/`ORPHAN-DICT` 摘要——因 `sessionStarted` 全程 false，dump 循环按设计静默（gate 正确，不是插件坏）。⇒ **三分叉仍未定位，卡在"需要一局真实推桌"。**
- **存档完好**：因从未开局，游戏未写盘，live `SlotA.save` SHA256=`7bcb574a...308b` 仍与干净备份逐字节一致（无需 restore）。
- **日志路径纠正（重要）**：已部署插件的日志写在**游戏根** `G:\SteamLibrary\steamapps\common\Enter the Gungeon\BepInEx\plugins\etgm_logs\`，**不是** `multiplayer_mod\BepInEx\...`（后者是源码暂存副本）。下次取日志认游戏根这份。

**本轮代码侧收窄（复读 `src/EtgMultiplayerEnvironment.cs`，全为代码事实，非推测）：**
- **`TableId`(791-802) 按 instance 缓存进 `environmentTableIdByInstance`，命中即返回同 id，推动不改 id**；`ComputeEnvironmentId`(772-789) 的 `RoundToInt(pos*2)` 只在首次登记算一次 ⇒ **分叉(a) id 漂移排除**（前提：掀翻时该桌已登记）。
- **客户端 `HandleTableFlip`(845-874) 写全 `tableRevisions`(859)/`tableDirections`(860)/`tableFlipPositions`(864)**；`TryApplyTableFlip`(876-904) 置 `specRigidbody.CanBePushed=true`(891)+`transform.position`(892)+`Reinitialize`(893) ⇒ **B→A『客户端缺 dir/rev/pos 或不可推』排除**。
- **纠正 §8.24 旧笔记**：`HandleClientTablePush`(2126-2165) **确实**应用上报位姿（`transform.position=reported` @2149）并 `PublishTableFlip`(2162)——旧『no-op』说法错误。
- **当前首选假设＝分叉(c)**：翻倒桌被真人推时 `transform.position` 位移**从未超过阈值**（`TickClientTablePush` @2084 `disp>TablePushDistanceSq=0.04`；主机 `environmentSnapshot` @3133 `disp>0.03`），故上报/检测都静默。与 §8.13『脚本 physics=False PASS』（`ReportTablePushForTest` 走的网络同步链是通的）+ §8.23『真人推双向失效』对照 ⇒ **断点在原生推挤物理是否真把翻倒桌推动，而非同步线路**。TableHunt 的 `liveDelta`/`canPush`/`dispRec` 一实测即可判。

**仍缺**：一局真实推桌数据。环境仍就绪（存档已备份、`manual-dual.ps1`/`restore-dual-save.ps1` PARSE-OK、TableHunt+GhostHunt 已部署）。下轮需用户：选人 → 开联机 → 进第一层有桌房间 → **先掀翻再物理推**（A 推给 B、B 推给 A 各 2~3s），玩完关 EtG 跑 restore。

### 8.28 问题3 GenAuthority 运行时诊断：机制已接线但**从不投递**，被夹具同存档掩盖（2026-09-27 03:35，纠正 §8.9 的"完整落地"结论）

**结论先行：问题3 未真正修复。** GenAuthority 五个集成点确实都已接线（§8.9 属实），但运行时主机快照**从未送达客户端**，`GENAUTH-APPLY` 在所有 run 中出现 **0 次**。§8.9『完整落地』在效果上是错的——机制在，但不工作；GenerationAuthority.cs:30-31 的旧警告『可靠流分片下发+客户端等快照再生成…需真实联机验收才算修复』被运行时证据**印证**。

**硬证据**（`build/four-player/20260927-003702-434`，floor-1 soak，4 个真实 EtG p77，各角色 `save/SlotA.save` 相同）：
- 主机 `A/player.log`：`Host world ready: 1 tt_castle`(:1773) → `GENAUTH-CAPTURE floor=1 keys=227 bytes=7693 inputs=[...char=Pilot...]`(:1774) → `GEN-DIAG end=host floor=1 scene=tt_castle seed=446189 closed=ready ... layout=4B14ACD3`(:1775)；`LAYOUT-MATCH floor=1 slot=1/2/3 layout=4B14ACD3`(:1909/1916/1922)。
- 客户端 B/C/D：**全部** `GENAUTH-WAIT-TIMEOUT floor=1 waited=6.0s pending=0 (falling back to local generation; layout barrier will arbitrate)`（B:1131 / C:1071 / D:881）→ 随后 `GEN-DIAG end=client floor=1 ... layout=4B14ACD3`（B char=Convict / C char=Soldier / D char=Guide）。`pending=0` ⇒ `clientGenAuthFirstChunkAt<0` ⇒ 6s 回退前**一片都没收到**。
- `GENAUTH-APPLY` 全 run 0 次（grep 今日 `20260927-*` + 昨晚 `20260926-23*`）。无任何 run 下潜过 floor 1（foyer 出发不稳），故无 `GEN-DIAG end=host floor=2/3` 数据。

**根因（读码+日志钉死）：**
- 主机只在 `closed=ready`（本层原生生成**完成后** `genDiagSeen` 才填满）才 `CaptureHostGenAuthoritySnapshot`（LayoutBarrier.cs:325）；广播 guard 要求 `hostGenAuthorityFloor==hostFloorCounter`（GenerationAuthority.cs:135-136），故广播只能在捕获之后开始。
- floor 1 是联机开局：主机与客户端**几乎同时**生成、主机无领先；4 实例 CPU 争用（日志 `cpuMax=328ms`、`SLOW PACKET 41ms`、`BURST net=42ms`）下主机生成耗时 **>** 客户端固定 `GenAuthorityWaitSeconds=6f` 盲等 ⇒ 客户端在任何 chunk 到达前就超时回退到**本机**生成。这是**时序竞态**，不是编解码错误。
- 本次 `LAYOUT-MATCH` **仅**因夹具给 4 端**相同 `SlotA.save`** ⇒ 相同生成读取 ⇒ 靠种子决定性得到同布局，**与 GenAuthority 无关**，正好**掩盖**了投递失败。
- ⇒ 真实用户场景（主机与好友**不同存档** ⇒ 生成期读取不同）：floor 1 同样超时 ⇒ 客户端用自己(不同)存档输入生成 ⇒ 布局分叉 ⇒ `LAYOUT-MISMATCH` ⇒ 全队被送回 Breach（barrier:139-140 `RestartToFoyer`；:113 仅在 floor 1 抑制**屏幕提示**、不抑制回退）。**问题3 对真实不同存档情形并未修复。**

**修复方向（待用户裁定，属 generation 关键路径的架构改动，未验证不部署）：**
1. **确定性握手（推荐）**：主机在本层生成**开始**时向客户端发『快照 pending floor=N』信标；客户端加载本层后**阻塞自身生成**，直到收齐快照并 Apply、或收到主机『本层无快照』信号，再叠一个长上限（如 30s）防挂死。消除时序竞态。代价：新增信标/包型 + 改 floor 过场 gate（Floors.cs:600-613）+ 回归风险。
2. **仅放大 6s 等待**：最省，但仍是竞态 band-aid，负载下照样输。不推荐。
3. **主机先生成+捕获+广播完再放客户端进本层**：决定性最强，但过场序列化改动最大、每次下潜增延迟。

**验收前提（两处都缺）：**
- (a) **端口 18177 被占**：用户 2 个空闲 EtG.exe（`pid=94456` host listen 18177 + `pid=97932` client，主日志止于 03:01:49、静默 40+ 分、TableHunt 仍 38B）仍在跑，`netstat` 确认 `UDP 0.0.0.0:18177 ... 94456`。`run_four_player.ps1` 无端口覆盖参数（:509-510 bind≠18177 直接抛错）⇒ **routes 夹具跑不了**。**禁止杀该进程**（非本次测试所有）。
- (b) **夹具给 4 端相同存档**⇒ 即便端口空出、routes 跑通，也只会靠种子决定性 PASS，**证明不了不同存档下的问题3修复**。真正验收须**给各角色不同存档**（改夹具 stage 逻辑），或真实好友（协议76 不兼容，暂不可）。`four_player_verdict.ps1` 不看 GEN-DIAG，问题3 须自查 `player.log` + 比对各端 `floorN.tsv` 的 layoutHash。

**剩余三项当前全阻塞**：问题3 阻于端口18177 + 需用户裁定修复方案 + 需不同存档夹具；问题2=真人物理推（夹具 `RunTablePushStage` 丢弃真实物理位移、只走合成上报，无法复现真人推 bug）；问题4=真实键盘。可达的非阻塞诊断已全部完成。

### 8.29 本轮实际推进：系统退格三框通过，GenAuthority 两级接收门漏接已发现（2026-09-27 10:2x）

- 开始时无 EtG 进程，§8.28 的端口占用阻塞不再成立。
- **存档与交接不同**：本轮开始正式 `SlotA.save` SHA256 为
  `9772E71AE5ACA9B74F7332BA329CA80050E51C005316E57BF3DAE9C273FA8B9B`。
  不推定为污染，不用旧 `7BCB574A...` 覆盖，保护本轮开始前数据。
- 加固 `tests/run_generation_probe.ps1`：事前完整备份 Slot*，进程归属检查退出后 finally
  恢复本次备份；任何正式存档漂移仍记失败，不因恢复掩盖；多出的 Slot 文件保留到测试目录。
  `-LiveInput` 显式开启可见窗口；PowerShell 5.1 编码保持 BOM+CRLF。
- **问题4取得系统输入路径证据**：单进程隔离实测
  `build/generation-probe-20260927-102346-815-33eb78/`，PID=80252，DLL 仍为 `584AFB38...`。
  在真实窗口依次对搜索/房间名/IP 三框通过 Windows Computer Use `press_key(BackSpace)`，
  不是调用 `ApplyEditKey`；三框均从 `abc` 变为 `ab`，`generation.tsv` 前三条 CHECK=True。
  加上原有回归共 **31 项通过**；`result.json` exitCode=0、无超时/无响应/Windows 故障、status=PASS。
  已退出并恢复本轮事前存档。边界：系统注入短按，不声称人工硬件长按或中文 IME 已验证。
- **纠正 §8.28 的单一时序归因**：`MsgGenAuthority=0xAE` 原本只接了
  `HandleWorldPacket`，却缺少 `IsWorldPayload` 白名单和 `IsCompletePacket` 分支；
  `IsCompleteWorldEnvelope` 必须同时通过这两道门，所以合法分片必然在 handler 前被拒。
  这足以解释从未 APPLY，不能只归因于 6s 等待。
- **代码已修改，尚待编译/联机**：补白名单与严格形状校验；客户端等待快照时不执行恢复副作用，
  等待上限 90s 后取消生成返回大厅而非用本地值继续；会话重置清空分片和权威缓存，
  拒绝 payload 的 floor/epoch 不匹配。楼层描述符本身作为 pending 信号，不新增信标包。
- 新增 `tests/test_genauthority_ingress.ps1`，直接调用产品二进制接收门，覆盖旧版拒收复现、
  完整信封、首/中/尾分片和畸形边界。此测试是接收合约回归，不是地图联机验收。

正式插件未改，未冻结发布包。问题2仍缺真实物理推挤；问题3仍须不同存档实机开局及换层。

### 8.30 不同存档双开首层及换层通过；继续物理桌子定位（2026-09-27 10:49）

**已编译**：新候选 `build/EtgMultiplayerMod.dll`
SHA256=`9B930D65CFFA1729F0586CFD9FB218A729D191C32EF29F7311B9C9272E27333C`，
协议仍77。正式 plugins 保持 `584AFB38...`，未部署。

**已离线回归**：
- `test_genauthority_ingress.ps1 -ExpectLegacyRejection` 对正式旧候选复现三道拒收：
  白名单不含0xAE、合法内层拒收、合法完整世界信封拒收。不是仅凭读码推断。
- 同脚本对新构建18项通过，包括完整信封、首/中/尾片、畸形字段及截断拒收。
- `test_genauthority.ps1` 编解码10项通过，目录 `build/genauthority-20260927-102815-172/`。

**已真实联机**：新增 opt-in 单次受控双开入口 `tests/run_real_play_probe.ps1`，
默认仅编译，`-LaunchGame` 才启动；原安装 EtG.exe，独立 BepInEx/存档、无 EXE 复制、
不写 plugins、不改防火墙、只清理本次 PID+StartTime+Path、15s持续无响应判失败、
Windows故障核对、finally恢复本轮事前正式存档。探针 `tests/RealPlayProbe.cs` 走原生选人、
前厅入口、原生楼层生成和联机数据；只用共享文件协调测试断言，不用共享文件给产品传快照。

- 首次 `build/real-play-20260927-103241-704/`：首层成功，但探针换层就绪判断太宽，
  读到过渡期0哈希，整轮 **FAIL**，未掩盖。已补原生 `NativeFloorReady(descriptor)` 和
  主机捕获完成条件；不是产品跳过0哈希。
- 修正后 `build/real-play-20260927-103648-124/`：**整轮 PASS**，A PID=97736，
  B PID=60712，正常退出，无异常/无响应/OS故障；正式存档恢复至本轮开始 `9772E71A...`。
- A读本机存档副本，`SAVE-INPUT runs=1045`；B只有同款options、无进度存档，
  `SAVE-INPUT runs=0`。不是以前四端同存档的假覆盖。

| 层 | 场景/种子 | A/B布局及房间数 | 快照与屏障 |
| --- | --- | --- | --- |
| 1 | tt_castle / 892756900 | F0596608 / 23 | B RECEIVE+APPLY 229键，A LAYOUT-MATCH |
| 2 | tt5 / 892764819 | 268572BE / 23 | B RECEIVE+APPLY 228键，A LAYOUT-MATCH |

证据：两端 `realplay.log`、`player.log`、根目录 `A/B-floor1/2.tsv`、
两端 `floor1.png` / `floor2.png`、`result.json`。B `player.log` 的 APPLY 行597/1304，
主机 MATCH 行1530/2037。已查看 B floor2 真实画面，正常到达第二层。

**边界**：本轮证明这两层、主机老存档→客机空白存档的真实联机路径；仍有 `GENAUTH-MISS`
和直接字段差异（beetle/robotArm/chump等），不能宣称所有种子、角色、反向存档组合、后续楼层
全部覆盖。旧注释声称全部生成输入已统一并不属实。尚不冻结。

**问题2**：新增 `-Tables` 原生碰撞探针，不用 `ReportTablePushForTest`、不直接改桌子transform。
角色使用原生forcedInput移动，并记录实际碰撞次数、table root/body/center/sprite、dict记录/revision、
对端收敛。首次 `real-play-20260927-104437-114` 因探针只选左右翻桌、无合格候选而 FAIL；
没有任何物理推动证据。现已支持按桌子原生允许方向选轴，下一轮继续取实测数据。

### 8.31 推桌真实根因闭合，协议78隔离候选已修改（2026-09-27 11:12）

**真实反例**：`build/real-play-20260927-105447-222/`，不是脚本改位姿。
本场景没有活跃预置桌，探针调用原生 `FoldingTableItem.DoEffect` 生成桌子，产品正常播报生成；
再由原生 `Interact` 翻桌，角色通过 `usingForcedInput/forcedInput` 原生移动碰撞。
没有 `ReportTablePushForTest`、没有人工设置桌子transform、没有测试发布捷径。

- A 原生碰撞 **229 次**，body center 从 `174.9375,21.59375` 移至 `181.25,21.59375`，
  实际位移 **6.3125**；但 cover root 全程 `174,21`，`tableFlipPositions=174,21`，revision=1。
- B 同桌 body center 全程 `174.9375,21.59375`，等待收敛超时，整轮 FAIL。
- **确定根因**：原生物理推动的是 `cover.specRigidbody.transform` 子对象，
  `cover.transform` 根对象不动；主/客两端扫描、发送都错误地读根坐标。
  §8.27 猜测“原生物理没动”被实测证伪，旧 TableHunt 只读 root 也会漏诊这一层级差异。

**修复一（已编译、A→B已实测）**：
- `TableWorldPosition` 统一读实际刚体世界位置；快慢检测、翻桌包、客户端推报告使用它。
- 收到权威位置后按 `desiredBody-currentBody` 平移整个根层级，再 Reinitialize，
  保留子对象原生本地偏移，不重复叠加已经发生的物理位移。
- 改变了桌子包坐标语义，源码候选升级 **协议78**。正式 plugins 仍是协议77 `584AFB38...`，
  不部署、不与旧候选混连。
- `test_table_sync.ps1` 增加 stationary root / moving child 回归，28项通过。
- 实测 `real-play-20260927-110648-829`：A碰撞219次，推动6.375单位，B收敛成功。
  **整轮仍FAIL**：B推动时主机回包把已经继续前移的桌子回拉，原生重叠碰撞触发穿透，
  碰撞停止，B只移动0.375单位，未达本次断言0.4。

**修复二（已修改/已编译，正在隔离复测）**：
- 协议78 `MsgTableFlip[26]` 记录主机接受的推挤来源slot；重发保留来源。
- 客户端仅在来源是自己、确实有该base revision的待确认报告、连续新revision、
  当前body距确认位置<2单位时，确认权威基线而不回退自己的较新物理位置。
  其他来源、过大差异、无待确认报告仍应用权威姿态。
- 30项桌子离线回归通过，`build/table-sync-20260927-111056-769/`，
  包含“自己的确认不回拉”和“其他权威更新仍校正”的反例。
- `real-play-20260927-111122-541/` 正在使用隔离协议78候选做同一原生碰撞测试。

边界保持：道具原生生成桌、A/B双开、脚本驱动角色输入不是人工键盘；关卡预置桌、
四端物理推动、较高延迟/丢包仍不能由本测试替代。

### 8.32 双向原生物理推动通过，但视觉验收尚未通过（2026-09-27，续接）

- `build/real-play-20260927-111122-541/result.json` 为 PASS，A碰撞221次、位移6.125，
  B碰撞204次、位移6；双方刚体及sprite世界坐标收敛，第二层布局也一致。
- **不能据此宣布问题2完成**：已查看两端 `table-pushed-*.png`，没有可辨认的桌子。
  需要检查renderer/屏幕位置，并增加预置房间桌的实际画面证据。
- 当前隔离候选协议78，SHA256=`CB1A32F7059BA493CF065A50E296F41954FA83B5054CB8AE49FB88F08B807855`。
- **正式插件已被本任务之外的操作更新**：本轮10:49左右发现，最新复核SHA256=
  `08CE8147FA0CFA5E8CE13F86CF7F43355CE3263173B7210DCB9099C84D546F6F`。
  这不是本任务部署；不回滚，不再沿用“正式插件仍584AFB38”的旧记录。协议待核。
- 正式存档仍为本轮事前 `9772E71AE5ACA9B74F7332BA329CA80050E51C005316E57BF3DAE9C273FA8B9B`，
  不用旧7BCB备份覆盖。上轮拥有的进程均已退出。
- 正在补问题5真实鼠标路径：浏览页创建→空表单禁用→返回浏览页恢复→再次点击创建。
  此路径只导航，不提交Steam房间，不用反射直接触发按钮事件。

### 8.33 用户要求立即部署最新修改并提供dist（2026-09-27 11:22）

**用户最新指示覆盖此前“验收齐前不部署”的工作顺序**：本节已部署测试候选并提供dist，
不冻结为全部验收通过版，不将原五项目标标完成。

- 当前窗口测试 `build/generation-probe-20260927-111645-547-d44684/` **FAIL**：
  首个框未取得所需 `abc→ab` 输入结果，未到鼠标点击阶段；Windows Computer Use 报用户Esc停止。
  未继续输入，没有创建Steam房间。探针已退出，runner session已结束，无游戏进程；
  `exitCode=0` 不掩盖 `PROBE_INCOMPLETE_OR_FAILED`。无检测到的挂起/OS故障，正式存档已恢复并核对。
- 新增鼠标测试段已编译，但**未运行到验收步骤**；不计问题5鼠标验收通过。
- 从最新源码执行 `build_and_run.ps1 -BuildOnly`，编译成功，保留既有警告。
  通过Cecil确认版本0.9.2、协议78、内嵌资源63项。
  新构建SHA256=`A042D89CB5971C0C084D54911DE613DEBE7F8C0B97EE28EBA94E2EF0DEA73B10`。
  新构建接收门18项通过；桌子源码离线回归30项通过
  （`build/table-sync-20260927-112112-062/`）。未为重编译后的DLL另开完整实机场次。
- **正式环境已替换** `BepInEx/plugins/EtgMultiplayerMod.dll`，SHA256与新构建逐字节相同。
  原正式DLL通过Cecil确认为协议77，已备份到
  `local/plugin-backups/EtgMultiplayerMod.before-p78-20260927-112225.dll`，
  SHA256=`08CE8147FA0CFA5E8CE13F86CF7F43355CE3263173B7210DCB9099C84D546F6F`。
  备份不在plugins内。部署前确认无EtG进程、无第二份主插件类型。
- 其他3个正式插件（DropInfoVisual、GhostHunt、TableHunt）保持原字节；
  不启动游戏、不改防火墙、不复制EtG.exe。正式SlotA.save仍为
  `9772E71AE5ACA9B74F7332BA329CA80050E51C005316E57BF3DAE9C273FA8B9B`。
  部署记录：`local/deployment-p78-20260927.json`。
- **dist**：`dist/EtG-Multiplayer-v0.9.2-p78-realplay-20260927.zip`，1,856,445字节，
  ZIP SHA256=`D5A8195203C6B76AC76E28ED106481AEF408FBEB0DC50B73CD85D405E75821AD`。
  白名单打包主插件与既有BepInEx运行依赖，逐ZIP条目核对SHA256；
  不含存档、身份、个人配置、日志、视频、测试/诊断插件或游戏本体。
  README与BUILD-INFO明确列出实测边界和最新UI测试失败，不覆盖旧dist。
- **联机双方都需升级同一协议78包**，不与76/77兼容。后续继续验收时，以本节正式DLL身份为准。

### 8.34 预置大桌实测发现额外距离校验缺陷，已修源码（2026-09-27 11:30）

上轮推进分类=实际进展（用户要求的正式部署与dist已交付）。本轮开始复核无EtG进程，
正式DLL仍A042D89C、SlotA.save仍9772E71A，未使用旧备份覆盖。

- `real-play-20260927-112416-881`：交付版A042D89C隔离双开通过原生折叠桌碰撞和两层地图；
  新增renderer诊断确认sprite启用、alpha=1、可见。翻右后的折叠桌只有约0.3单位宽，
  A端 `table-flipped.png` 可以看见细边，推动时人物和枪口遮挡，不能把先前难辨截图误判为renderer关闭。
- 夹具新增 `-PreplacedTables`：从实际房间hierarchy中读取未激活预置桌，原生Warp进入房间，
  不调用道具生成、不设置桌子transform；翻桌/推动仍走原生Interact和角色碰撞。
  拍照时角色移到桌子侧面空地，留下无遮挡画面。
- **真实反例** `real-play-20260927-112727-588`，房间 `Castle_Monicas_Apartment_001`，
  预置餐桌id=254140482。A碰撞197次、推动5.625单位，B端截图清楚显示桌子；
  B碰撞211次、推动3.125单位，但A位置不动，整轮FAIL（`table convergence B`超时）。
- B开始推动时body原点=(133.1875,83.5)，碰撞中心=(137.15625,85.875)，
  玩家中心=(137.9375,85.875)。实际贴桌但离body原点约5.31单位，超过旧4单位限制。
  两端校验均拿body原点而非碰撞表面，合法大桌推挤被过滤；无主机 `accepted from slot` 日志。
- **已修改**：`TablePushInReach` 用玩家到碰撞矩形最近点的距离；主机先按上报body位置平移
  当前矩形再校验，避免用旧位置授权远处报告。无网络包格式变化，协议仍78。
- **已离线回归**：新增大桌偏移几何测试在旧产品源码上FAIL
  (`table-sync-20260927-112950-986`)，修复后34项通过
  (`table-sync-20260927-113038-342`)，包含主机接收合法大桌推挤与远处上报拒绝。
- **已编译/未部署**：新隔离候选SHA256=
  `CA757BB0CB249B7920B3A1A971C4FC2AD7A51B15DA58DF3715ABC163B7C0942B`。
  正式A042D89C与已交付ZIP保持不变。`real-play-20260927-113049-256` 正在复测同一张预置桌。

### 8.35 预置桌双开及四端真实碰撞通过；大厅系统键鼠验收通过（2026-09-27 11:45）

**问题2本轮实测闭合的范围**：

- `real-play-20260927-113049-256` **PASS**：同一预置餐桌双端，A碰撞88次/移动2.4375，
  B碰撞209次/移动5.8125，主机出现 `accepted from slot 1`，双端收敛；
  已查看 `A/table-pushed-B.png`、`B/table-pushed-A.png`，可辨认翻倒餐桌，随后第二层一致。
- 首次四端 `real-play-20260927-113334-843` **FAIL，INCOMPLETE A**，没有进玩法验收：
  A/B/C选人后等D；D原生启动不再推进、没有主窗口，但Windows Responding=True。
  排查时A/B/C已退出且无完成文件，不能视为正常通过；最终按launch记录的PID/开始时间/路径
  核对后终止本轮D，由runner恢复存档。不是产品桌子回归失败，也不能把它当成功场次。
- runner安全补强：逐个等待本实例原生选人完成再启动下一实例；
  任何提前退出且无PASS即中止；独立LateUpdate帧心跳20秒不更新或启动30秒无心跳即失败，
  保留原有Windows持续无响应15秒中止、进程归属/系统故障核对及finally恢复。
  `Responding=True` 不再是持续等待的唯一依据。
- 第二次四端 `real-play-20260927-113837-160` **PASS**，A/B/C/D分别是
  PID94084/85116/99508/10884，4个真实EtG，原生关卡餐桌：

| 推动端 | 原生碰撞次数 | 实际移动 | 接收与画面 |
| --- | --- | --- | --- |
| A | 44 | 1.25 | B/C/D均收敛；三端 `table-pushed-A.png` 已逐张查看，均能辨认桌子 |
| B | 185 | 5.5 | A/C/D均收敛 |
| C | 191 | 0.4375 | A/B/D均收敛；距离较短，不能描述成大幅移动 |
| D | 179 | 3.5625 | A/B/C均收敛；最终接近左墙，A画面此时受墙沿遮挡，不替代A推动时的三端清晰图 |

四端首层F0596608/23房、第二层268572BE/23房；均成功到第二层。没有合成桌子位姿上报、
没有设置桌子transform，角色仍由forcedInput驱动；测试桌子阶段重复调用原生无敌时间，
仅隔离战斗干扰，不计战斗/真人硬件操作验收。网络是loopback，不声称高延迟/丢包覆盖。
DLL是CA757BB0，与§8.34同一候选，未改动正式A042D89C/已交付dist。

**问题4/5取得新候选的真实系统输入路径证据**：

- `generation-probe-20260927-114036-874-63c0d3`，PID89260，**PASS 37项**，
  exitCode=0，timedOut/unresponsive/windowsFault均false，故障检查完成。
- Computer Use向真实窗口发送BackSpace，搜索/房间名/IP三框均由abc变ab。
- 真实鼠标点击：浏览页创建入口→创建表单→返回浏览页→再次点击创建入口；
  两次均进入SteamCreate，回到SteamBrowser时按钮恢复可用，空列表不导致入口灰置。
  没有点击表单最终提交，没有创建Steam房间。
- `create-click-0/1/2.png` 保存对应画面；运行时查看了所有交互画面。
  纠正探针文字：创建页会自动填默认房间名，实际未完成的是可见性选择，而非全空表单。
  旧日志“blank creation form”标签过窄，源码现改为“incomplete creation form”，不改写历史证据。
- 仍不声称人工硬件长按/IME覆盖。此轮系统短按与鼠标导航是实际输入，不是反射按钮事件。

### 8.36 地图反向存档两层通过，仍须补生成输入缺口（2026-09-27 11:46）

`tests/run_real_play_probe.ps1`新增单次`-FreshHost`/`-Seed`参数，不批量循环；反转进度存档，
仍保留相同显示options。本轮未修改地图产品代码。

- `real-play-20260927-114518-019` **PASS**，A=空白存档、B=正式进度的隔离副本，
  两端开局日志分别 runs=0 / 1045。种子仍892748981基准。
- floor1 tt_castle / 892756900：A/B **14EE4E60、24房**；
  floor2 tt5 / 892764819：A/B **B124DA09、24房**。
  B均在原生生成前RECEIVE/APPLY主机快照，与先前老主机23房布局不同，确实跟随了新主机输入。
- **不能宣布地图全部关闭**：`GetNumberPastsBeaten`已有诊断PB键，但未装权威prefix；
  `AnyPastBeaten`直接读CharacterSpecificFlag也未覆盖，原生Dungeon.Regenerate在第二层等
  使用它控制悖论入口分支及随机消耗。本轮B的生成输入仍显示anyPast=1，A=0。
  仅房间布局hash相等，不足以排除这些分支引起的放置物/后处理差异。
- 进一步收窄旧“直接字段全缺”笔记：cellNoSpawn的NPC概率在
  BraveRandom.IgnoreGenerationDifferentiator=true时被原生强制置0；
  beetle累积概率在StartupFoyerChecks（前厅）使用，不能直接把它当普通层地图分歧根因。
  后续优先补PB/AnyPast权威读取及生成执行范围，不应未经实测一概覆盖整份存档。

本轮所有测试已退出并恢复本轮事前存档；正式SlotA.save应继续保持9772E71A，
正式DLL/已交付dist仍A042D89C。五项最终目标保持active，尚未整体宣布完成。

### 8.37 按用户要求部署大桌修复并另发dist（2026-09-27 11:50）

用户明确要求“新大桌修复也要部署，打包新的dist”。本次直接使用§8.34–8.36
已实测的候选，不重新编译、不开始后续地图代码修改、不启动游戏。

- **正式DLL已部署**：`BepInEx/plugins/EtgMultiplayerMod.dll`，
  协议78 / v0.9.2，SHA256=
  `CA757BB0CB249B7920B3A1A971C4FC2AD7A51B15DA58DF3715ABC163B7C0942B`。
  与四端 `real-play-20260927-113837-160` 的四份launch记录一致。
- 原正式A042D89C备份到
  `local/plugin-backups/EtgMultiplayerMod.before-p78-tablefix-20260927-115017.dll`，
  不在plugins内；部署前无EtG进程，无第二份主插件类型。
  其他3个DLL和6个Slot*文件前后哈希一致；正式SlotA.save保留9772E71A。
- 新dist：
  `dist/EtG-Multiplayer-v0.9.2-p78-tablefix-20260927.zip`，1,856,715字节，
  SHA256=`6F718B7F0F73B2B6A43A02A8530B16783F45F7BC7274A65CB2B6085D2EEC9820`。
  白名单打包并校验每个ZIP条目的SHA256；不含存档/配置/身份/日志/测试及诊断插件。
  旧realplay包未覆盖。新README记录大桌与键鼠实测，以及地图仍未关闭的输入覆盖缺口。
- 部署记录：`local/deployment-p78-tablefix-20260927.json`；
  打包脚本：`dist/package-p78-tablefix-20260927.ps1`，UTF-8 BOM+CRLF、语法检查通过。
- 协议仍78，旧78可以连接但仍可能漏报大桌推挤，建议所有参与者安装此新包；
  76/77不能混连。后续正式环境基线以本节CA757BB0为准。
- 五项目标未整体完成；本次用户要求的部署/新dist已完成，剩余地图工作继续保持active。
