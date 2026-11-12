# 踢击音频发送暂拒

2026-11-12，refs #859。基线 `2c5e744a`，隔离候选仅Audio产品partial及来源/暂拒测试。没有改World/Mod/AuthoredAudio或协议，最新主线组合另核。

## 当前接收

2026-11-12，PR871已合入并关#859/原865，保3/3(+0)、源码已合入实机未验。完成origin三生成物/重复logs、audio重复streams及旧473 DLL来源清理，保Git原文、当前859/回退Wire与真实ParserRoot依赖，不碰local/旧拒绝/正式资源。基线已接受PR870/main `943e55b2`，正常merge原PR865为`d77b32cd`，产品与三个测试路径无冲突，兼容263/wire255保。非编辑实际完整460源/63PNG/18refs、compiler0/0diag/100warnings；暂拒四case26Check/0fail、compile/run0且无timeout/三CS0649；旧来源26Check/0fail、compile/test0/15warnings，各一次。控制区暂拒runner仅current循环/显式Output/fixture路径/BaselineExecuted=false，完整提取/断言/flags/超时/清理保。限定源码/适配与当前数值原文分别独立核完；Git/物理清理保执行者来源。旧negative/CS1061不重跑。旧Wire实际参与局部编译，旧hash/全套wiring未跑不冒通过。见[当前执行](evidence-weaknet859-20261112/current-r1/execution.md)。

## 修改与统计

原AudioTick先消费queue、正常BroadcastWorldPacket包装成功就计sent；逐peer SDK拒绝不能靠Reliable恢复一条从未被接受的事件。

保一个pending批次及尚未接受的目标，复用TrySendWorldPacketToPeer。仅Sent/BufferConsumed退休该目标，已接受者不重发，旧批未完不发后批，保持接收eventSeq高水位顺序。pending记录计入原容量32，满时仍淘汰最旧待发事件；会话/楼层变更退休旧内容。GunSoul原新批交既有worldPackets暂存，已有部分接受pending在屏障内暂停，不对全peer重播。

`sent`与`attempts`改为**事件×目标**；`buffered`是GunSoul交接事件数，不是SDK接受。无连接/容量丢弃仍按事件记录，不将不同单位相加当功能成功量。无ACK/globaloutbox/永久事件表。

## 实际执行

编辑者只实现及语法/源码切片；主编排非编辑者冻结四namedstaged后执行，前后Git HEAD/输入相同，无其他unstaged/untracked。外层每命令120000ms、新runner child30000ms、完整编译90秒。

- 暂拒r1：四候选组通过、26检查，修前四组各首错失败、5条已执行断言；两侧compile0/3warnings、test0/1。修前的runner `Passed=true`只是期望红灯合同，不是原产品通过。
- 旧Wire45检查通过（原PowerShell工具stdout，入口没保存结果文件，不造raw收据）；旧接线静态结果通过。
- 旧来源r1编译两处CS1061缺KickableObject.timerVFX，行为未运行。编辑者仅Origin fixture补3行activeSelf/timerVFX原生依赖，未改产品/runner/原断言；旧失败保留。
- 来源桩是暂拒输入，因此r2重跑实际暂拒候选和来源。暂拒仍正4组26/0、原4组失败/5已执行断言；来源compile0/run0、26检查。产品未变，不把r1结果替换为r2。
- 完整产品458源/63PNG/18refs、compiler0/0诊断100warnings。r2只fixture原生声明变化，产品集相同；完整compiler原文/rsp自清，仅结构摘要，不冒全文warning审计。
- 正控覆盖部分Sent/WouldBlock/BufferConsumed、只未接受目标恢复、后批顺序、容量32、会话/楼层退休、离开目标、GunSoul已有缓冲和部分pending屏障、原接收去重。单组首错后负控其余断言未运行，不虚称26项全红。

真实Audio整类、World包装/广播、实际Protocol scope/constants/EnvelopeCodec及完整Wire切片；SendTo/TrySendTo是SDK接受边界桩，Unity/Wwise与GunSoul阶段/ready协程显式桩。来源回归也不是游戏/Wwise实机证据。

[精确命令与原始结果](evidence-weaknet859-20261112/result.json)保r1来源失败、r2raw及编译结构结果。[独立核验](evidence-weaknet859-20261112/verification.md)已完成，限源码/实际切片机制范围confirmed，不代表整体正确或SDK/native验收。verifier亲读暂拒r2原始正负输出、来源r2与完整编译结构结果；来源26项raw、旧Wire工具stdout及接线结果未亲读，由main执行报告。完整compiler/rsp不可全文重核。同基线3way应用交付且四受检文件一致由main实际核，不冒verifier执行；最新主线组合另核。

## 边界与清理

没有实际Steam拥塞频率、native bridge、可听声音或公网收益证据；GunSoul原phaseflush在fixture手动驱动现产品Broadcast调用，不声称原生完整生命周期验过。只修这条音效发送暂拒，不泛化全部可靠广播。

TEMP局部生成slice/exe和完整DLL/scratch已自清；旧来源/wire入口无自清，main核绝对path/所有权/祖先与叶reparse/实际consumer后退役确认生成文件，留失败/成功原文，不改判旧未运行。含tracked历史local的worktree暂保，不force清理。未部署发行/WINDOW，正式插件/资源/存档配置/.codegraph不碰，不统计回收字节；子票不关父音频总表或洗#629旧验收。
