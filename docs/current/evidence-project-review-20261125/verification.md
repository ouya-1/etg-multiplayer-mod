# 当前联机审查验证记录

2026-11-26，第十二轮已交付；基线`ad2bced5`，实际修复PR1681合入`8b91fa18`。compat369/plugin0.369.0、wire255。PowerShell7禁profile，独占TEMP输出；实现、独立静核与命令执行分开。未游戏/Unity/Wwise/Steam执行、未部署/发行，未用WINDOW，N/T不适用。源码或离线绿测不代像素、真实网络和全流程。

第十一轮已接受结果、首失败及八DLL清理拒绝保留在[不可变ad2bced5记录](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/ad2bced576abf7c11553610a07b7b06d2d1f4321/docs/current/evidence-project-review-20261125/verification.md)，该文继续链接前十轮。历史结果不改写、不续删被拒目录。

## 当前独立执行

执行者Ramanujan；输入为集成工作树实际源码，测试脚本也取本轮候选。原生反编译仅作只读提取输入，生成编译片段不入Git。

| 范围 | 结果 | 实际边界 |
|---|---|---|
| #502 TableSync | 307/0；3负控拒绝 | 实际翻桌/推桌产收，模型物理/传输；负控以未处理CLR断言异常退出，不是正常exit1 |
| #502 MicroBlank | 54/0；混合基线及5突变拒绝 | 实际请求/ACK/重试/队列消费者，ForceBlank为调用桩；不代Rage核心 |
| #502 Rage核心 | 51/0；不门控负控51/4、推桌者冒首来源51/6 | 原生Flip两重载、TableFlipItem方法与实际生产/消费；物理、协程调度、资源为模型，六程序集签名被动核对 |
| #1682音乐 | 当前11/0；旧ad2bced5为11/3失败 | 完整BossMusic/Wire、实际GunSoulRoomShouldReset及原生EndBossState；房间复位、controller和传输模型，未跑原生协程/Wwise |
| #1683 Goop | 最终168/0、漏首次清零168/2；旧155/21失败、无条件清0 155/11失败保留 | 实际capture→codec→conversion→RestoreBatch/write及原生电粒子分支，含到期残正冷却再电化；模型新格/随机，不代实际基线调度 |
| #637资源/codec | 资源54/0→140/0→163/0，codec12/0 | 9常规角色、2飞船、Eevee随机库及160/607/667三覆盖库，按实际GUID精确绑定；无GUID prefab注册；只读资源与codec不代生命周期 |
| #637来源/生命周期 | 当前30/0；深度重算30/1、inactive误销毁30/2 | 提取完整原生DownwellBoots/AfterImage方法，执行实际产品capture/codec/receive/visual；Unity对象/渲染/调度/资源及传输为明确模型边界 |
| 首完整编译 | 608源0错50警 | 仅#502首源码；后续两处object比较改ReferenceEquals，不能沿用首结果 |
| 最终四产品组合 | 611源/63PNG/18引用，0错48警 | `89f009f2`现役入口独立编译exit0；无保留DLL，scratch已清，编译不代残影行为 |
| 协议/握手 | opcode230/230、policy reasons0、20负控命中；Hello30/0 | 首检查因C8未加audit delta失败，补登记后独立重跑，原失败保留；227政策行排除外层0F及退休接收only04/05 |

### 最小输出路径

以下均在`%TEMP%`，保`result.json`及必要日志；scratch/生成源码/EXE已由各入口清理。

- `etgm-table-sync-r12-independent-926ddbd2ceeb4523901dfacca3a78bdc`
- `etgm-table-microblank-r12-independent-208ab7c059e54f98ae737f15ee411858`
- `etgm-table-rage-r12-independent-f4a7109b2a4443379378dd5c312c5075`
- 音乐绿：`etgm-boss-music-lifecycle-r12-independent-green-36becd32b0544657b67bff9f5f992aec`；旧红：`etgm-boss-music-lifecycle-r12-independent-red-0d372a3012cc480bb13aefccc89e58bf`
- Goop绿：`etgm-goop-electrified-r12-independent-green-c06a826b5f434705911d127fa3ee73dd`；旧红：`etgm-goop-electrified-r12-independent-red-5839b36368904e77aad61eac59bfc566`；负控：`etgm-goop-electrified-r12-independent-mutant-557693b8872b4a0f990a73b3da42ae44`
- 资源扩展：`etgm-r12-downwell-resources-independent-dbb8ea3e90774af8b6260e9a96b7eaa6`；初范围：`etgm-r12-downwell-resources-independent-0450b35109834f33980e9f029ad8835b`
- 首编译：`etgm-r12-independent-build-20261126-b78ee8b9574747f7971f4b4df4e5fc25`，未保留DLL。
- 四产品组合：`etgm-r12-integrated-build-f77f8e5c505c4e8e8c8412d0d3252bae`，未保留DLL，cleanup=DELETED。
- Goop补例绿：`etgm-goop-electrified-r12-reentry-independent-green-8a97d306c9e94332bcf28e252420e0e0`；漏首次清冷却负控：`etgm-goop-electrified-r12-reentry-independent-keep-cooldown-ac5d1ee612ad4c1086b991cf6b82272b`，168/0与168/2，scratch已清。
- 最终资源163：`etgm-r12-downwell-resources-independent-562f59fb24084a70a9f217182d2890f8`；wire12：`etgm-r12-afterimage-wire-independent-fc59dc748c1d42e0b33ff117b0562071`。
- 完整编译/codec/协议/握手命令与退出码：`etgm-r12-independent-command-summary-21a512374ebb47a7b4645db74610315e/summary.json`；Hello结果在`etgm-r12-admission-compatibility-independent-ca93ce4e6ef143299e2906d0b085651b`，生成物已清。
- 残影行为：`etgm-r12-downwell-native-independent-845cec2425e04ce08a3f74cac29fb81f`，三变体均编译exit0，候选exit0、两负控exit1，cleanup=REMOVED_SCRATCH。

## 已见反例与当前限制

- 音乐最初金化NoVictory因果撤回。高级体先注册且存活，原EndBossState会提前return。正控改为现役主机枪魂同层复位单Boss房，再挑战后胜利。最终旧源仅dropped/same-pump/loading三种漏中间播放失败；手置状态6/0及早期房型/端切换模型错误不充当完整证据，详见[来源记录](../boss-music-victory-review-20261126.md)。
- Goop无条件清0首候选局部72/0仍被退回：0.5秒重复写入负控发射4对2，最终保冷却为2对2；1秒组负控冷却仍被重置，发射次数恰同4对4。0.5/1秒为压力用例，**不是实测安装间隔**；fresh-cut节流2秒不等安装周期。独立静核Leibniz接受产品最小修法，指出已过期正冷却再电化的测试盲点，正在补该用例。详见[来源记录](../issue1683-goop-electric-cooldown.md)。
- #502核心夹具独立执行51/0及两目标负控，Ohm独立静核确认请求来源不会被替身flipper覆盖，Flocking/DoEffect嵌套作用域正常恢复，漏首包后push保首来源。无动画FlipCompleted先于IsFlipped赋值，原null animator异常照实保留，不为夹具改正常顺序或修原生代码。
- #637最初LoadResourceByGUID无实际注册，改从真实角色library、随机库和三覆盖库按GUID解析。普通controller禁用不丢绑定，角色替换不改旧shadow资源，Drop只销毁controller不意味着影子已销毁。最终30/0及两负控独立成立；首编译缺Rat桩已修。首行为因PS第101行-or续行解析失败，编译/行为NOT_RUN且未创建输出；修语法后新目录完整执行，原错误命令日志保留。

## 交付与清理

实际PR1681已合入四产品及共享入口。各待推提交分别安全检查，明确路径暂存；没有整库暂存、强推或后台同步。四票正文更新并按“源码已合入、实机未验”关闭：#502/#637各2/4，#1682/#1683各2/3，本轮均+2，原生项不补勾。结论评论分别150/162/130/132字；父票回读保持开放。

本轮五工作树均已在clean、提交已集成、worker关闭后核绝对路径/owner/无reparse/无消费者移除。Goop20个作者输出仅留结果日志；音乐最早手写fixture及audio副本已清生成C#/EXE/DLL，保原日志/轻量IL。Downwell四作者输出也只留日志，均无新增拒绝。unitypy_site13为现役只读依赖。

桌技作者清理另有策略拒绝：`C:/Users/admin/AppData/Local/Temp/etgm-table-rage-r12-check-20261126-{a,b,c,e,f,g,h,i,j,k}`中每个`TableRageTests.cs`，以及仅c/h/j/k中的`TableRageTests.exe`，共10源/4EXE。worker回报删除被自动执行策略以`blocked by policy`拒绝，主线只登记，不重试、不改方式；不含d、日志、目录整体或已移除工作树。第十一轮八DLL及更早拒绝也不续删，清理不改变功能判定，不触local、正式插件、资源、存档配置或.codegraph。
