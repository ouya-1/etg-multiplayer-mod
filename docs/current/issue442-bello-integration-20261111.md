# #442 Bello反应主线整合

## 候选与范围

- 基线PR737 main `8330afb99bdbea873f63a6a0b8899fa8224bbda3`，原PR443 `b9b28bf5e9e86333992415c988a40076d142c4f5`。
- 产品整合 `1344aa2947cca7cf9fb9b6c9e39a1bb7dafbc860`；最终受检 `25eb330da2b043328f0fc8ba71e0724ff63d2d1a`仅增加普通弹丸创建夹具的Bello归属空接口。C=`G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`。
- 普通Bello：owner真实PlayerController.IsFiring与店身份→主机原PlayerFired三阶段→client警告/FSM、价格/锁货、敌对目标/bank、Gone/猫及未来空店。0xDF floor/Event/ReliableNoNagle，协议242/0.242.0；不改买卖/偷窃事务。
- 公共冲突保DD/DE/E0、Forge/Grip tick与安装/清理、52B/22弹丸。Session移槽后加RemoveBelloParticipant；项目状态保现役摘要，不采用原topic旧整页。模型/API固定163改从实际Protocol生成同一partial常量242，保TrapBulletKindBank=0与Magic-only WireProtocol。
- 当前进度：已勾 **2/4（本轮 +0）**。N1/N2实机未验。源码合入后行政关闭，保原TEXT红例、旧pose硬门5FAIL与旧0xD6 checker失败，不用本轮结果改写旧轮。

## 本轮实际执行

独立执行方对冻结C运行 `C:\Users\17559\AppData\Local\Temp\etgm-triage-20261110\scripts\check_442.ps1` 一次，外限600000ms。shell为指定 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -NonInteractive -File`，工作目录C。T=`C:\Users\17559\AppData\Local\Temp`。

| 检查 | 实际入口/参数 | 限时ms | 结果 |
|---|---|---:|---|
| 产品 | `C\tools\build_review_candidate.ps1 -RetainCandidate -OutputDirectory T\etgm-442-build-20261111-r1 -CompileTimeoutSeconds 150` | 180000 | exit0；432源/63PNG/18引用，compile0、诊断0、73警告 |
| Bello | `C\tests\test_bello_reaction.ps1 -OutputDirectory T\etgm-442-bello-20261111-r1` | 120000 | 顶层0；compile0/test0/APIcompile0，75/0；生成BelloProtocol实读242 |
| 被动IL | `C\tests\test_bello_native_il.ps1 -OutputDirectory T\etgm-442-il-20261111-r1` | 120000 | 顶层0；compile0/test0，9/0 |
| 创建回归 | `C\tests\test_projectile_creation.ps1 -Out C\build\issue442-creation-r1` | 120000 | 顶层0；compile0/test0，39/0，PASS_OFFLINE |
| 通道 | `C\tests\test_opcode_reachability.ps1 -SourceDirectory C\src -Detailed` | 120000 | exit0；187可达/0不可达，186分类/1未分类，88 delta |
| 角标 | `C\tests\test_version_badge.ps1 -Root C -Out T\etgm-442-badge-20261111-r1` | 120000 | exit0；42/0，视觉待验 |

前后 `git -C C diff --check` 各一次、限120000ms、exit0；共8入口各一次，无超时，HEAD前后25eb330d/pending空。通道DF有2处dispatch，DD/DE/E0各1/1/2，四行均Event/ReliableNoNagle；不把88 delta或1未分类写成零。现役creation保固定140的孤立模型值，不宣称该模型测跨242握手。

精确命令/开始时刻/退出码/原stdout与stderr在 `T\etgm-triage-20261110\checks-442-r1\checks.json`，同根product/bello/il/creation/opcode/badge及前后diffcheck.log；四TEMP与creation输出保原result。没有运行游戏或探针，没有测试原生音画/伤害。

## 独立静态与证据强度

- 机制核验9调用/4源：原生PlayerFired的严格>2秒/warning/双价GunDrawn/Hostile对应；client按结果应用、不自启Hostile AI；presence/目标/bank登记有源码路径。两个handler先TryRead、上行另核connection slot/seq，下行按shop seq；具体运行由模型有限覆盖，非真实安装。
- 公共核验12调用/6源：tick、client dispatch、长度门、World上行/白名单、policy、安装/清理与移槽保持；CreateRemoteProjectileCore在1986先赋state.projectile，再2037调用归属逻辑，未丢原碰撞/伤害设定。DF为floor依据主控实际读Protocol完整run/control表及ScopeOf默认floor转交，不冒称第7源由该核验方亲读。
- ApplyBelloProjectileOwner只在TrapOwner、projectile非空且资源集合命中时写OwnerName；不是逐发bank身份，不能夸成所有非Bello实例绝不改名。没有具体共享资源反例，不据理论新增guard。
- 模型核验5文件：真实两产品配手写BaseShop/Fire/State/BeginState及空Harmony.Patch，不能证明原生FSM、价格、退休或安装副作用。RealApi接口throw，仅用真实游戏/Harmony引用编译，不执行。普通creation空Bello接口不代实际归属，Bello模型自身另有归属断言。
- IL9项只证明anchor、调用存在、常量/分支模式、签名、字段次数、嵌套参数及Harmony方法存在。`Player.Update`含HandlePlayerInput不能证明“两遍输入后postfix”；6处set_IsFiring不能证明各分支运行；未将产品transpiler应用于实际原生IL。SetFrame不写clipTime是原生事实，但Apply每新帧都SetFrame，不能由CurrentFrame不动推成画面不播，完整播放调度仍未证。
- 各独立核验未形成需修具体缺陷；执行receipt经主控转交，非静态核验方执行或亲读全部日志。静态不算测试通过。本轮不实机、不用WINDOW，N/T不适用；不部署发行。

## 清理

结束后核三TEMP模型根绝对路径、祖先/后代重解析点、所有权、result依赖及活消费者，清Bello生成Protocol/EXE/API DLL、IL EXE/Cecil副本、角标复制源/脚本/EXE；保原结果/日志。creation入口已自清生成源/EXE；当前full DLL保。旧PR733/734/735/736四份full DLL已被PR737基线替代后退役，历史result/日志及Git不改，完整重放需重建；#457活跃partial候选另保。旧拒绝/local、正式插件、资源、存档不触碰。
