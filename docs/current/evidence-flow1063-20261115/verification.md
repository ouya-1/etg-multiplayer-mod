# #1063 传送原型源码与离线验证

基线`976abf19`，PR1067；已融合NPC PR1071/1075、武器PR1070及流程PR1074，compat299/wire255/host14/CJ13。PR1067合入`c16488dc`，#1063按源码已合入、实机未验关闭，独立树已快进并核HEAD=origin/main。当前4/4（+4）只限源码/离线；主机制、旧回归、最终编译与独立静态核验完成。未发行/部署，安装271不变；未用WINDOW，N/T不适用。

## 产品范围

原客机profile7整段替换原生DoEffect，却只保普通房。现由主机按真实字段和原else-if顺序一次抽签，保非战斗眼球房、特殊/秘密房、Boss前厅、下一层及原隐藏分支代码；不改Forge/Hell抽中Next无动作、目标缺失不重抽。原实际item449的Boss阈值0.17覆盖隐藏阈值0.13，现资源隐藏入口不可达，已纠正路线参考中的旧“1%隐藏层”说法；不是改变原版概率。

同层使用原生EscapeRoom、开锁/秘密门、延迟telefrag及本人实际冷却；原Reset保护仍保源房/依赖房留守队友。原伤害调用显式归属使用者；实例化点经真实Harmony捕获到Poof下行，白闪仅真实全房telefrag向使用者发送，不退原目的地pending/ACK。现Poof与Flash不新增持久化重传，沿原传输，不能宣称弱网特效必达。

眼球房用真实24×24资源，经Drill有序历史/ACK/replay新增独立创建op，不虚构Chest/Participant。主机本地原入口同样登记；客机按主机坐标创建，等0.25秒再warp，原眼球Start/Entered及15秒自回保持。重启恢复先装journal、后到动态房时，保事务坐标待办并在匹配FLOOR/parentRoom创建后补一次定位；等待中XY变化即取消，纯Z显示深度不取消，同事务重复调用不丢待办。ACK立即写盘时保未消费目标；不重放背包、不新增通用恢复屏障、不改布局hash。

Next/Sewer/Cathedral由主机现Floors/checkpoint驱动；旧层0x5E和Control描述符跨channel无到达顺序保证，描述符可先退休旧答复。0x5E仅承担可丢的过渡效果，不锁输入；不会据此声称原生过渡画面已验。

## 已执行与失败保留

| TEMP输出 | 结果 | 证据边界 |
|---|---|---|
| `etgm-flow1063-assets-r1` | UnityPy只读实际449，Next/Eye/Special/Boss/Secret=1/1/10/5/1%，Goreburst，伤害冷却450 | 原资源字段，不是游戏执行；[字段与阈值](assets-r1.json) |
| `etgm-flow1063-full-r1` | 497源/0错/102警告 | 196cef5d+当时dirty核心，未含后续表现/恢复 |
| `etgm-flow1063-full-r2` | 497源/0错/102警告 | e687b764 |
| `etgm-flow1063-full-r3` | 编译失败CS0136局部position重名 | 2c7cedf4，真实产品编译失败保留；a22dc2bd改名journalCell |
| `etgm-flow1063-full-r4` | 499源/0错/102警告 | a22dc2bd，含NPC融合/眼房恢复 |
| `etgm-flow1063-full-r5` | 499源/0错/102警告 | 6063c9f2，含69a3ef81的XY与重复事务修正；工具/编译器exit0 |
| `etgm-flow1063-full-r6` | 501源/0错/102警告 | ea2e9bfe，融合Jail/武器；工具/编译器exit0 |
| `etgm-flow1063-full-r7` | 501源/0错/102警告 | dd34cad8，已含回厅/NPC最终组合；其后仅测试/文档，工具/编译器exit0 |
| `etgm-flow1063-prototype-r1` | runner创建输出前null错误，未编译/执行 | Roslyn位置读取修正；结果由执行者独立记录，未冒充runner产物 |
| `etgm-flow1063-prototype-r2` | 编译失败CS0619 Harmony.UnpatchAll(string)过时 | 改UnpatchSelf，未记业务失败 |
| `etgm-flow1063-prototype-r3` | 246/0，compile0/test0/runner0 | 真实原版/产品方法与Harmony、固定RNG，17负控均compile0/test1/runner0 |
| `etgm-flow1063-eye-r1` | 夹具CS0117缺GameManager.HasInstance | 补替身依赖，不改产品/预期 |
| `etgm-flow1063-eye-r2` | 245/0，compile0/test0/runner0 | 32负控均compile0/test1/runner0，指定业务FAIL |
| `etgm-flow1063-eye-r3` | 246/0，compile0/test0/runner0 | 新增ACK发送当刻的初始化次序断言、Jail依赖替身 |
| `etgm-flow1063-eye-neg-ack-before-eye-initialization-r1` | compile0/test1，runner误判FAIL | 实际命中期望业务FAIL，stderr为ErrorRecord导致精确字符串比较失败；修转换后仅该负控重跑，原32组不重复 |
| `etgm-flow1063-eye-neg-ack-before-eye-initialization-r2` | compile0/test1/runner0，精确匹配true | 完成string转换后有效业务负控 |
| `etgm-flow1063-authority-r1` | 旧runner缺Roslyn依赖，输出前失败 | 未执行测试；不把依赖缺失算产品失败 |
| `etgm-flow1063-authority-r2` | 328/0，compile0/test0/runner0 | 改PSHOME Roslyn，cleanup CLEANED |
| `etgm-flow1063-submit-r1` | BLOCKED，旧runner未执行 | 仍要求已取消SHA断言/回收统计，维护现役入口后再验，不绕保护 |
| `etgm-flow1063-submit-r2` | runner写入失败，未编译 | File.Open六参数无重载，scratch正常清；执行者保原错误，非runner生成结果 |
| `etgm-flow1063-submit-r3` | 夹具编译失败，未测试 | 缺WireProtocol真实revision依赖 |
| `etgm-flow1063-submit-r4` | 夹具编译失败，未测试 | 缺Drill类型/常量、旧调用参数类型与Vector3新增字段初始化，继续修依赖 |
| `etgm-flow1063-submit-r5` | 65/1，compile0/test1 | 原NewOwner辅助函数把“另一玩家”设成Primary，非primary预期失真；产品未改 |
| `etgm-flow1063-submit-r6` | 66/0，compile0/test0/runner0 | other改无副作用构造，新增真实身份区分断言；cleanup CLEANED |

主套真实执行原CanBeUsed/DoEffect/AfterCooldown、ApplyCooldown/DidDamage、EscapeRoom/Respawn/DelayedRoomReset、Shuffle与产品请求/缓存结果/ACK/应用。其它profile分支为具名投影删去，完整PlayerItem.Use没有执行；基类CanBeUsed与原版恒真，冷却门只在明确的Use外壳替身。已按独核修正“漏主机占位的无人房”、Flash接收人/单体零发送和CanBeUsed冷却误归属。

眼房套真实执行完整AddRuntimeRoom(IntVector2,GameObject)并通过安装器/Harmony替换首个IntVector2构造和扩容调用；完整CreepyEyeController Start/Entered/AutoWarp/LateUpdate、产品Tick/codec/history/ACK/clear与CaptureClientJournal执行。恢复事务入口只投影到Capture前，位置块/成功挂待办和ACK清引用各为具名投影；完整库存安装、回滚、所有权服务与握手不执行。Start/Entered由夹具按顺序调用、WaitForSeconds由手动推进验证参数，非Unity时序。r2“初始化先于ACK”仅终态断言的限制保留，r3才在发送当刻观察；原32负控由执行者逐项核对应业务失败，后续runner已补目标绑定，未倒填原结果。

原生世界生成、装备资源、物理Warp/Telefrag伤害落地、Poof网络编解码与远端像素、Steam/四人及完整恢复编排未验。源方法计数不当实机或全流程验收。

最终独核确认回厅先ClearDrillRooms清眼房待办再退休恢复引用；已有Foyer早返回由session=false使tick/延迟协程取消。Jail按保存锁/NPC身份恢复不依赖玩家位置，不移动玩家，全部事务成功后才挂眼房待办；采样时保存待办目标与Jail状态互不覆盖。未据完整编译替代这些路径的静态结论。

## 清理

各执行runner按fresh TEMP目录、祖先/重解析/所有权与进程消费者核验后清抽取源、依赖DLL、EXE/RSP，保轻量日志/result；完整编译未Retain。资源读取只留字段JSON。活跃隔离树保留用于当前实现/验证，不触local、正式插件、游戏资源或个人存档。
