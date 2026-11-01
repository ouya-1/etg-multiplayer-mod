# #370：合法零号死亡附属物检查点

更新：2026-11-02。当前仍为 **5/11（本轮 +0）**。本轮只接纳经独立核验的条件性源码检查点 `c657728c`；实际提交候选的同机双端操作/换层回归通过，但合法零号死亡 debris、原相位/数量/像素仍缺证，不接受整票。

## 当前子范围

- 从实时 fetch 核对的 main `28e45d9e` 接续；已读 #369/#370/#371/#318/#332 正文及全部评论，小怪/Boss 仍优先。
- PR407 已合入的头盔零号修复保留。本轮只把 `EndDebrisCapture` 的 `id <= 0` 改为 `id < 0`，不改协议、原生伤害、发送/重放、其它 guard 或 helper。
- 复用 `tests/test_enemy_helmet_capture.ps1` / `tests/EnemyHelmetCaptureTests.cs`，新增真实 Begin/End、来源枚举/匹配的零号 debris 回归；取消该 runner 的 SHA/输入前后核对。没有新身份回执工程。
- 编辑候选在 `.claude/worktrees/agent-a401c6641c0b4a9cd`，三交付路径经 r4 checker 冻结并由独立 Opus 反驳核验；随后干净应用到功能分支，安全检查后仅提交这三路径为 `c657728c`。未收录历史 untracked；后续正常同步另记，不预填远端成功。

## 本轮实际检查

输出与原始日志：`.claude/checker-outs/issue370-20261102/`。各离线命令一次、timeout 120000ms，编辑、执行检查、独立静态核验分离。

| 检查 | 实际结果 | 边界 |
|---|---|---|
| r1 整插件 | exit1，固定编译命令把两条 core 引用合成一条；无 DLL | 检查入口失败，不是候选源码编译结论 |
| r1 候选 / 修前 suite | exit1 / exit1，路径参数被源码正文覆盖 | 未进入 C# 编译、断言 0 次；红控无效 |
| r1 0xD3 wire | exit0，80 checks | 离线布局/量化，不是原生 |
| r2 整插件 | exit0，385 源 / 18 引用 / 63 资源，未部署 | 独立真实游戏引用编译；保留警告 |
| r2 候选 / 修前 suite | compile1 / compile1，CS0246 HashSet | 未执行断言，红控无效 |
| r3 候选 / 修前 suite | compile1 / compile1，CS0012 ISet/System | 未执行断言，红控仍无效 |
| r4 候选 / 修前 suite | compile0/run0，63/0；compile0/run1，59/1 | 唯一断言失败 `debris-id0-captured-once`，有效修前红控；仍仅离线 |

- 两处 r1 入口归因与 r2 缺 `System.Core.dll` 已分别独立静态确认；只做变量改名与编译参数修正，不把静态核验当修后通过。
- r3 缺 `System.dll` 已独立静态确认，r4 仅补该引用后两 suite 达到预期；没有新增 mscorlib 引用或改容器。r2→r3 连续无进展为 1，r4 失败集合严格缩小，fix loop 已结束；r1/r2/r3 的 failed 和无效红控不改写。当前实际提交候选的 `main-product` DLL 保留为必要输入；此前重复 r2 DLL 已退役，不能借旧编译当新的 loaded 证明。
- 切片使用显式观测桩，不模拟 Unity SpawnDebris/Trigger、发包或客机回放。力/高度与实例 ID 的桩只满足编译形状；Source/Record 回归不代替资源数量、相位、同实例或像素证据。

## 原生与原验收边界

- 默认 `RunEnemyRoster` 会对仍存活身体注入百万点 Unstoppable 伤害；独立核验确认，本轮不能单凭该自动死亡步骤新增正常死亡验收。这不是否认旧原生调用发生，也不改写旧失败或已接受范围。
- 实际提交 `c657728c` 由另一 checker 重编译（385源/18引用/63资源，exit0、未部署），然后调用现役 `run_real_play_probe.ps1` 进行同机双端常规走路/枪击回归，原生实际 exit0。输出 `build/issue370-20261102-normal-native/`：A/B 都到第2层、各一次换层，shots309/315、hits151/156、移动763.323/760.756；实际诊断血量为100、原生 Mask_Gun338，directFloorLoads/fixtureWarps=false。
- PID A21336/B16764 均由本轮 runner 拥有并已结束，finalization failures为空；未停止他人游戏。存档豁免、isolation仍unverified；不是正常难度、真实Steam、异地四端或全流程验收。
- 独立只读核验确认上述执行证据边界；两端产品已记录 DEATH-DROP 摘要为0，没有 `[death-drop] tx/rx` 事实行，故合法id0+KindDebris专项仍unverifiable。不能把摘要当连续全程观测、推断能力不存在或修复无效；captureEnv未记trace开关也不等于确认环境丢失。
- 主编排已看 A/B `combat-live-10.png`，同机内嵌时刻01:22:46.496/.520可见真实房间、角色及战斗；只证明画面可见，不代替同实例相位或像素一致。checker最初给的enemy-visuals子路径不存在，实际图位于A/B根目录；没有重跑为补图造通过。native checker实际13/10工具调用超预算保留。
- 下一步另开目标合法零号死亡launcher的正常攻击双端观察，先取得同一事实主机发收/客机重放，再按原数量、30帧/500ms与像素判据验收；不重跑本轮旧输入或使用强杀补出样本。
- 原票判据不变：客机在主机 OnPreDeath 后 30 帧/500ms 内进入脱落阶段，碎片数量依资源卡，通用 deathEffect 不计。没有原专项判据的新验收，不新增勾选。
- #135/#149/#151/#154/#205/#212 的 failed/partial/缺证保留；墙拟态旧迟到、拟态拔枪误当死亡、无剪辑终局观测及 FORMAL_SAVE_CHANGED 等更正不撤销。

## 旧检查点与证据退役

- PR407 只接纳有限头盔源码修复；旧 r1 六门 1/1/0/0/0/0 为 failed、无效红控。旧 r2 真实候选绿控/准确修前断言红控不改变原汇总回执仍 failed（CRLF 分类误拒）的事实，后续分类不是重跑通过。
- 修订前完整专题与原身份记录保存在 [不可变 Git 提交 28e45d9e](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/28e45d9e1a130e680ebb5a1572aa4ac358c92e92/docs/current/issue370-helmet-wirezero-20261101.md)。冻结回执与历史 manifest 未修改；已退役原始输入需重新生成，不能补记未运行检查为通过。
- 旧 native-370a/d/e/f/w/z2/z3/z4 等结束窗口不重新启动。既有含 local 的旧工作树保护仍保留，不成为当前产品开发前置。

## 即时清理

- r1 生成切片、wire 桩/测试程序、失败编译 rsp 及空目录已删除；r2/r3 失败切片、r4 用完的切片/测试程序、重复 r2 DLL/rsp 也已退役。原生输入副本、体验报告副本、A/B测试 core/patchers/cache/config、运行插件DLL、根生成工具及重复顶层截图已删除；删除前核绝对路径、所有者、普通文件/稳定祖先、活跃消费者及真实依赖。
- 保留一份当前 `main-product` DLL/rsp、原 checker 日志、A/B 实际产品日志/关键JSON及已看同刻截图，源码基线由Git提交保存；不统计回收量。原生 `inputs` 与运行副本已退役，下一次验证需重新生成，原 result/manifest 未篡改，未补记原样回放通过。
- 新编辑 worktree 含 385 份 tracked `local/` 输入，不通过 `git worktree remove` 替代现役 prune 入口。未删除它或正式插件、游戏资源、存档配置、`.codegraph`。
