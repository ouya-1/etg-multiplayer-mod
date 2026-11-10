# #430 普通锻造锤主线整合

## 范围与候选

- 基线：main `6fd91669df567079a69384f917518185ba08da08`（PR731）；原PR431 `a3f3e3c5d733891c9bda48aea3aad20fed08f3e7`。
- 受检候选：`993df6a76bf34aaa576a26631bbd8b0a11ed297b`，位于 `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-integ-1110`（下称C）。执行方前后核clean、无源码修改，六项各执行一次、无超时。
- 保普通Base_Forge/FORGEGEON锤的六态、四动画/目标/危险体、同impact弹丸身份；保原Start后登记与ForceStop清理。不扩前三层HammerTime或个人震屏。
- 合并公共入口，协议/角标统一238/0.238.0；0xDD与0xDE晶体共存，保52B/22条弹丸快照。测试从当前协议提取revision，独立创建切片仅补kind常量。
- 当前进度：已勾 **2/4（本轮 +0）**。按用户要求，源码合入后关闭功能票；旧S1/S2、失败与R1/R2缺证保留，不把离线通过或行政关闭当实机验收。

## 本轮执行

公共前缀：`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile -NonInteractive -WorkingDirectory C`。表内C和T均为路径缩写，T=`C:\Users\17559\AppData\Local\Temp`。主日志为 `C\build\issue430-{名称}-r1.log`，运行命令和输入均来自独立执行方交接。

| 名称 | 实际参数（前缀之后） | 限时ms | 结果 |
|---|---|---:|---|
| build | `-File C\tools\build_review_candidate.ps1 -RetainCandidate -SourceDirectory C\src -OutputDirectory T\etgm-430-build-20261111-r1 -CompileTimeoutSeconds 120` | 180000 | exit0；427源、63PNG、18引用，0错误/73警告，保留候选DLL |
| product | `-File C\tests\test_forge_hammer_product.ps1 -OutputDirectory T\etgm-430-product-20261111-r1` | 120000 | exit0；正向compile/run0，64/0；最终status=completed、mutationsCaught=5 |
| static | `-Command`内运行 `python -I -B -X utf8 C\tests\test_forge_hammer_static.py -v` | 120000 | exit0；6/0，仅源码合同 |
| opcode | `-File C\tests\test_opcode_reachability.ps1 -SourceDirectory C\src -Detailed` | 120000 | exit0；185值可达、0不可达；184分类/1未分类、88 policy delta；不是零差异 |
| creation | `-File C\tests\test_projectile_creation.ps1 -Out C\build\hammer430-creation-r1 -Case all` | 120000 | 顶层/compile/test均0，39/0 |
| badge | `-File C\tests\test_version_badge.ps1 -Root C -Out T\etgm-430-badge-20261111-r1` | 120000 | exit0；42/0，visual pending |

opcode汇总及0xDD/0xDE的Event/ReliableNoNagle登记由主控另读原日志191–193、366–367行。full仅引用游戏程序集编译，不启动或执行游戏。

### 五种负控的实际失败

五种均编译成功后实际运行非零；入口未保存各变体的**数值**退出码，保持未记录，不补造1。执行方读全量负控日志，不仅依据`MUTATION-CAUGHT`。

| 变体 | checks/failures | 全部实际FAIL断言 |
|---|---|---|
| repeated-impact | 64/1 | same impact preserves once only owner damage and native knockback |
| no-danger-body | 64/1 | client no enemy damage blink exemption real danger body retained |
| replay-native-events | 64/1 | all four exact animation sprite visibility without events |
| wrong-projectile-kind | 64/2 | actual 0x30 writer retains hammer identity movement and normal player damage；hammer named bank kind resolves independent of turret content index |
| lose-impact-identities | 64/1 | same impact carries exact twelve 0x30 projectile identities |

入口门只检查非零及Expected文本，不强制精确红集；本次归因依赖独立checker实际读出的1/1/1/2/1红集。中间positive-only不算完成，本轮最终result已为completed。

## 独立核验与边界

- 测试核验：独立只读verifier确认有限离线证据，保留fake Harmony/引擎/注册边界；它未执行命令，本轮结果取自独立checker交接。
- 产品静态：独立verifier读5个候选源文件及原生`ForgeHammerController.cs`，确认有限整合链：Rooms安装/清理、Start后FORGEGEON登记、实际hostProjectileIds关联、kind3解析及Mod接收/Tick入口，未形成具体反例。原生`:9–17、127–140、227–360、374–424`与产品`ForgeHammer.cs:123–171、358–387`对照确认六态顺序一致；State先写m_state再BeginState，PreSwing替换不漏状态；Grounded原生bank启动脚本，客户端新Impact一次扫描的0.5伤害、blink排除、击退及ghost exceptions调用相符。首次缺原生参考的unverifiable已由单文件对照补充，不追溯改写为原生执行通过。Controller未含具体BulletScript/资源，**每批恰好12发及全捕获、多player/owner唯一性、真实Harmony与实机表现仍unverifiable**；Impact门只证明每批一次扫描，不扩大为多端owner伤害验收。
- 模型含真实锤产品/Wire及真实0x30 writer，但原生Coroutine、引擎碰撞与注册端有桩；owner只构造单player，不能证明多端各自所有权或实际0.5伤害。
- offset48零值断言对新零数组不能独立检出漏写零，不冒非零停尾编码证据；此前PR731运动模型的非零停尾用例仍单独记账。
- 本轮未做实机、Steam、听感、像素、自然落点或严格时序验收，未用WINDOW，N/T不适用；未部署或发行。

## 证据与清理

保留六主日志及各输出根的result、原编译/运行日志；正向和五负控生成源/EXE已在核绝对路径、祖先/子项重解析点、所有权及活进程后清理。full候选DLL保留供当前基线；创建入口已自清生成源/EXE。只清本轮自有生成物，不触碰local、正式插件、游戏资源、存档配置或.codegraph；不因旧失败保留无用途的整套运行副本。
