# #1077 恢复期未birth目标积压夹具

产品提交 `6dc005e8`，真实修前基线 `3333de2a`；修复PR1080由lead整合。产品只改PlayerShotProduction，复用accepted表、计数、扫描和发送预算。独立r1已完成候选21/0、真基线16指定失败/5通过；独核后仅补两项RecoveryDelta并另跑候选2/0、真基线2指定失败，不重复其余19项。均零ERROR、两侧compile0/各31warnings、test0/1、runner0，实际边界见本文及证据台账。#1068/#1069及PR1070旧结果保留，不重跑、不追改。

lead已回报原夹具 `2aace103` 的r1执行结束：候选21/0，真 `3333de2a` 精确16FAIL／5PASS，两次compile均0／各31warnings，runner0。该结果只属于原r1输入，保留不改。独核随后指出容量释放后健康peer实际birth、模型None恢复补回两项缺证；本差量只补原21项中的 `local-same-tuple-rejoin` 与 `capacity-multiple-scans`，未执行差量，不将r1结果扩称为新断言已通过。

## 独立入口与预期

复用runner新增互斥的 `-Recovery` 模式，默认基线 `3333de2a`。此模式只运行21个1077 case；不执行旧production178、model16或relay20。共享ProductionTests入口通过编译符号选择1077主入口；候选和基线使用完全相同的测试文件、符号及提取规则，没有给基线注入产品修复。

当前差量只需独立executor在确认新目录不存在后运行两项正反控，不重复另外19项：

```powershell
pwsh -NoProfile -File tests/test_player_shot_production_temp.ps1 -Recovery -RecoveryDelta -BaselineRevision 3333de2a -Out (Join-Path $env:TEMP 'etgm-shotrecovery1077-delta-20261115-r2')
```

也可省略 `-Out`，runner会使用明确打印的独占 `TEMP/etgm-shotproduction-1077-<随机目录名>`。输出必须是尚不存在的TEMP直接子目录。使用 `-Recovery` 时不可同时选择Relay／Admission或旧NoRecordFilter变异；不会顺带调用已结束套件。

`-RecoveryDelta`必须搭配 `-Recovery`，向候选和基线编译共同传入 `PLAYER_SHOT_RECOVERY1077_DELTA`。共享Case入口在计数、Reset和执行body之前只放行上述两项，其他19项不执行、不输出PASS。runner同步收窄case集合、计数和精确负控消息，并在result记录 `recoveryDelta` 和实际预期case集合。差量预期：候选2PASS／0FAIL／0ERROR、退出0；真基线0PASS／2指定FAIL／0ERROR、退出1，runner0。两条原负控消息不变。不带差量开关仍保持完整21项模式，本轮不要求重跑。

冻结预期：候选21 PASS、0 FAIL、0 ERROR，退出0；真实基线5 PASS、16指定FAIL、0 ERROR，退出1。两次compile都必须退出0。case集合必须恰好21且无缺失／重复，候选与基线一致，汇总计数吻合。每条负控必须完整匹配 `FAIL <case> :: InvalidOperationException: <message>`；别的消息、异常、编译失败、超时或未完成都不能充当产品反例。runner成功判定的总退出码为0，不等于基线程序退出0。

| 修前指定失败case（前缀均为 `recovery1077-`） | 精确消息 |
|---|---|
| `local-capture-recovery`、`local-capture-transport` | Local capture retained a recovery recipient before birth. |
| `relay-capture-recovery`、`relay-capture-transport` | Relay capture retained a recovery recipient before birth. |
| `local-live-admission-recovery`、`local-live-admission-transport` | Fresh local sampling admitted a recovery recipient. |
| `relay-live-admission-recovery`、`relay-live-admission-transport` | Fresh relay ingress admitted a recovery recipient. |
| `local-unborn-end-recovery`、`local-unborn-end-transport` | Unborn local End remained reserved behind recovery. |
| `relay-unborn-end-recovery`、`relay-unborn-end-transport` | Unborn relay End remained reserved behind recovery. |
| `local-same-tuple-rejoin` | Local recovery did not replace the retired same-tuple target on fresh sampling. |
| `relay-same-tuple-rejoin` | Relay recovery did not replace the retired same-tuple target on fresh ingress. |
| `capacity-multiple-scans` | Recovery-only unborn entries exhausted local capacity across normal production scans. |
| `mixed-target-ending` | Unborn recovery recipient pinned a completed healthy target. |

双方应通过的5个对照：`born-local-end`、`born-relay-end`、`client-scope`、`wouldblock-keeps-end`、`disconnect-rebind`，前缀同上。已birth的目标在恢复门关闭时保留待发End，开门后实际发送并走原1秒结束窗口；普通WouldBlock没有恢复门时仍保留重试；真实Drop／Release／Hello重绑保持旧tuple退役。

## 实际路径与桩边界

编译完整实际PlayerShots／Lease／Production／协议／编解码／模型文件，沿现有Roslyn提取实际Hello、assignment、Bind／Release、DropConnection／DiscardConnectionWork及包／槽位方法。额外从Reconnect提取完整 `BuildRecoveryHandshake`、`HandleRecoveryHandshake` 及3个协议常量，从Vitals提取实际偏移常量。所有源码快照与提取产物只写入TEMP。

初始恢复接收者由真实Hello准入，再真实DropConnection释放旧binding，使用同participant、新process的Hello重新准入；断言真实assignment携带恢复标志、新binding和accepted记录。local／relay首次捕获及晚准入各自检查未留下恢复target。恢复放行由实际主机kind=1握手完成，断言kind=2 ACK回显nonce、原binding及同一accepted登记仍在；期间不再Hello。随后只有新的有效本地采样／relay非terminal ingress才允许补birth，直接Flush缓存不应先发。

扫描退休和同tuple重纳入用例先通过真实Hello取得当前target，再让实际Flush获得传输桩WouldBlock，明确确认从未成功birth。随后显式设置peer恢复门以隔离扫描合同；这不冒充“真实正常协议会把同一已birth tuple置为恢复”。transportRecoveryPending也是显式边界输入，不运行真实SDK故障升级。transport断开对照使用实际Drop／Discard／Release和新Hello，而不把transport门手动清false冒充正常重连。

同tuple补回对照要求旧target retired、新target是不同对象但同tuple，并成功发送最新位置；只去掉同tuple条件中的 `!retired` 会使候选用例失败。local／relay End对照正常调用实际End／编码／ingest／Tick；恢复后不得把已退休terminal重新补成birth。混合目标对照让健康目标先成功birth、另一个得到WouldBlock，再核健康End不被未birth恢复目标占位拖住。

差量把本地同tuple用例改为正常模型路径：健康peer先实际birth并完成两次预热，弹丸速度10且位置按0.051秒步长匀速推进；第二peer真实Hello接纳，实际Flush得到WouldBlock且未birth，再显式恢复门与正常Tick退休，实际主机握手开门，不追加Hello。下一次匀速采样明确断言 `sendDecision == None`、warmup为0且版本增加，再核新target的同tuplebirth和最新样本；健康peer无额外发送、发送记录不变，共享模型锚点／lastSent／warmup不变而成功帧计数加1。没有直接写模型、due、target退休或birth字段。修前在原精确消息处失败，不能把模型准备失败当有效负控。

容量用例以12波、每波128枚共1536枚实际Capture／ForgetLocalPlayerShot输入，每波正常Step，末尾32次正常Step；不调用清表、RemovePlayerShotProduction或手动降低计数，不改256扫描预算、128捕获预算或1024本地容量。断言全部1536枚曾被捕获、没有capacity drop、结束后reserved与production归零，并能再捕获一枚live。允许各波存在尚未扫到或处于0.2秒末态窗口的条目，不要求当帧清空。修前会在同namespace持续占位，到1024后拒绝后续捕获。

差量在原归零断言之后真实 `AdmitShotRecipient(102)` 接纳健康peer，再Capture／Step／RequireAdmissionFrame验证健康peer收到下一枚实际birth及其当前样本，并核原恢复peer仍在门内且没有任何shot发送。修前仍在原容量断言和原消息处失败，不改变r1负控归因。

`born-local-end`／`born-relay-end`用实际成功发送建立birth，再显式切门，验证本票不扩大已birth终态退休范围。共享旧case `target-recovery-pauses-not-drops`也修正为先实际发送birth，再暂停／续发；仅改变后续运行的夹具输入，不改旧1070冻结结果。

Unity对象、资源、Peer DTO、内容／Steam名单及物理发送仍为桩。死亡补播和Drill回调是无关副作用桩；client completion和vitals恢复分支设显式throw边界，本模式不进入。client-scope仅验证真实production上下文在显式ClientRecoveryBlocked输入下清理及恢复，不验证原生客机恢复提交。编译共享Owner夹具满足旧代码依赖，但1077入口不安装或执行Harmony owner测试，不声称本模式验了原生钩子、接包泵、Steam网络或实际游戏。无WINDOW判定。

## 输出与清理

依赖PowerShell7、其Roslyn库、Framework64 v4 csc和显式System／System.Core引用；沿旧共享fixture从指定GameDirectory的BepInEx/core复制Harmony／MonoMod／Cecil库。旧HitHistory占位从int改为具实际读取字段的DTO，只闭合提取握手的静态依赖，不替产品实现恢复。

runner开始验证TEMP绝对路径及重解析祖先，拒绝复用输出目录，打印输出位置。每个新增源快照、提取C#、fixture、库及exe都登记到本次generated列表。finally沿既有规则再核绝对路径归属、重解析祖先／文件、ACL所有者及活跃消费者，只移除本次登记文件；保留各命令stdout／stderr、成员行号JSON和result.json。清理受阻将整个runner标blocked，不删除他人进程、目录或历史结果。不新增hash或身份回执检查。
