# 当前联机审查验证记录

2026-11-26，第十一轮；基线`2a504029`，实际修复PR1680，关联#1677/#1678/#1679/#662。兼容代368、wire255。所有命令用PowerShell7、禁profile；生成物在独占TEMP目录。实现、独立静态核验和命令执行分开；编译/CLR/被动IL不代Unity、真实网络、像素和全流程。未实机、未部署、未发行，未用WINDOW，N/T不适用。

前十轮完整结果、历史失败及清理BLOCKED原文固定在[2a504029验证记录](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/2a50402969c582c6dfc63c00e5abbe5cdc852bc9/docs/current/evidence-project-review-20261125/verification.md)，不复制为另一套当前计划、不改写原结果。当前概要见[审查台账](../project-review-20261125.md)。

## 独立执行

| 范围 | 实际入口与结果 | 范围和限制 |
|---|---|---|
| #1677实际位置 | `test_companion_position.ps1`193/0 | 真实采样/Send/shape/Handle/Apply/Drive；折线、停驻、19+1、缺包、Ends、binding和非法float。Unity、建模、传输为边界桩 |
| 同伴回归 | source_flip147/0、lute_buff50/0、orbital_lute192/0、audit4-enemy-companion-clock28/0 | 原翻转/鲁特/暂停及hover判据保留，orbital内嵌50项不重复计入192项专项 |
| #1678存心 | `test_heart_storage_native_transaction.ps1`当前50/0、旧36项26败 | 实际存心partial、原生分配器/空瓶/存入方法体、实际drop/ACK及PickupState编解码；实际Unity/Harmony分发、生成、网络为边界 |
| #1679 Meduzi | `test_meduzi_corpse.ps1`57/0；`test_meduzi_corpse_native_il.ps1`6项匹配 | 实际原生控制器/奖励台重叠段及产品捕获、播放、台账、广播跳过/定向补发；碰撞/调度/网络为边界，IL只读 |
| #662首香烟候选 | `PlayerCigaretteOffline.ps1 -Mutation None`197/0 | 实际捕获/wire/Visual闭包和候选类型绑定；尚不覆盖随后独核发现的落坑材质、批量断连缺陷 |
| 首组合 | `build_review_candidate.ps1 -SourceDirectory <integration>/src -RetainCandidate` | `abb8a8e0`607源/63PNG/18引用，0错48警，compiler/tool0；不是最终香烟接受候选 |
| 协议 | `test_opcode_reachability.ps1 -SelfTest`228/228可达、policy reasons0、20条selftest目标捕获；Hello30/0 | 政策225行排除外层0x0F与退休接收only0x04/05，三条计数差不是新增通道漏登记 |

五个同伴入口均明确传候选SourceDirectory，不传CompileOnly；编译/行为/入口exit均0。汇总在`%TEMP%/etgm-1677-worker-position-20261126-033354-0731883a4cff46ff9cde5990d72026de/batch-summary.json`，包含各独占输出、长任务及清理记录。通用runner原independentExecution=false字段已移除，执行独立性由实际执行者报告说明，旧输出不改。

首组合及后三产品/协议的独立命令、逐项结果、输出路径、进程终态和清理汇总在`%TEMP%/etgm-r11-final-worker-build-20261126-034415-ce1a119d2db741748a1a402beb0a7139/independent-verification.json`。该DLL暂按RetainCandidate保留为必要输入，其它scratch均清，未将Retained构建原报告改成Deleted。

## 独立静核与退回

同伴与存心由Carson独立静核，C7共享接线及香烟由Herschel独立静核，命令由Harvey执行。存心确认setter扣款号→实际延迟产物→drop/ACK、乱序等待、全层去重、namespace清理、同层活进程恢复和journal过滤均无新增阻断。默认false；进程重启丢失未确认心事务/drop未修，不称完整持久恢复。

C7确认flush、只接合法主机终点、12B shape、楼层白名单、Event/ReliableNoNagle及FloorReady/恢复握手定向补发；客户端完成握手不会清刚收到的终点。Meduzi专用分支不启动6秒watchdog，3秒旧兜底只查已移除的活体表，退休台账没有独立TTL。源码核验不是实机时序通过。

香烟独核报告：`%TEMP%/etgm-r11-enemy-static-review-20261126-a1/review.md`，当前两项阻断：

1. 本机真实DebrisObject.FallIntoPit IL确认实例化材质、切`Brave/DebrisPitfallShader`、renderQueue2450、`_OverrideColor`渐黑和延迟Destroy。首候选材质索引65535在应用smoke前返回，正常落坑导致整帧冻结；首197/0未覆盖。
2. 客机DropConnection调用ClearRemotePlayers/ClearGhosts，批量清表绕过逐槽烟迹退休。源在失联期已结束、退表后，旧暂停粒子无法靠后包纠正，可残留至换层。待补实际批量入口回归。

两项发现时均登记#662正文+0，首607源构建或197项绿测不冒作整体通过。随后修补`2eba14df`集成为`2b72f9bc`：body160承载真实落坑shader位、queue、浮点OverrideColor及texture ST；root资源拒绝不再阻断独立smoke和完整帧序列；ClearRemotePlayers清表前逐旧slot清view，保本机source。Herschel最终定点报告`etgm-r11-enemy-static-review-20261126-a1/smoke-twofix-final-review.md`确认两项静态阻断解除。ItemCollection五个材质虽共atlas，实际203初始及四帧basis均0，正常落坑匹配仍为0，不据理论歧义增加guard。

最终独立香烟正常All235/0；LegacyPitfall39/6、RootRejectBlocksSmoke39/1、PitfallTextureOff39/1、BulkClearOff19/2全部先编译成功再运行exit1并命中各自目标，入口均0、cleanup passed。输出为`%TEMP%/etgm-r11-cigarette-662-worker-None-All-20261126-040709-1560a23ec9f247019cf0daa124a162fd`及同前缀四mutation目录。原生FallIntoPit/渐黑和批量ClearRemotePlayers是提取的真实方法，Unity材质/协程/渲染/网络仍是边界替身，R1/R2不勾。未重跑无改动的同伴、存心、Meduzi及协议已过检查。

最终源码`2b72f9bc`独立完整构建在`%TEMP%/etgm-r11-662-worker-build-20261126-040618-d70c4abe27524062b2bf9995aa8ebbdf/result.json`：607源/63PNG/18引用、0错48警、compiler/tool0、ok=true；同目录`summary.json`汇总最终独立235/0和四新负控。原构建仍记RETAINED，退出用途清理单列，不覆写原结果。

## 原失败与作者证据

- 同伴首独立编译目录`etgm-r11-1677-worker-fullbuild-20261126-031935-07bc4d574c0a47519e4a3ad62537b708`：600源1错5警，误删BabyDragun转换消费的sineMotion。恢复字段及SpecialID采集后，`etgm-r11-1677-worker-rebuild-20261126-032201-a4631b0b092e4e75b79be6f70dad2cab`600源0错48警，cleanup DELETED。首次失败保留。
- [存心作者记录](../../../tests/review_heart_storage_transaction_20261126.md)：首夹具缺基类成员编译失败、未模拟新层Awake的31/1；原31/0只证本地消费，后续发现客机吐心未登记并扩到50项真实drop链。旧结果不回写。
- [Meduzi作者记录](../../../tests/MeduziCorpseReview.md)：旧主动Shatter定向反例中6项实际行为失败、4项受销毁桩影响，不能称同夹具10→0。早期测试254只作历史，生产固定C7；45/0未覆盖失联漏发，补实际广播/重放后57/0。原编译/桩失败均保留。
- [香烟作者记录](../../../tests/PlayerCigaretteSources.md)：实际安装资源16项成立，1000粒子上限有真实资源依据；九mutation均编译成功并产生具名行为失败。初139/3含浮点及销毁桩问题，异常exit2负控不算有效。后续197/0不覆盖本轮新增两阻断。

反编译方法与安装程序集只作为本机/临时输入，不提交游戏源码、资源或二进制。旧带哈希的owned-presentation入口未执行，不绕旧BLOCKED；新同伴夹具覆盖当前真实产品方法链。

## 清理

生成物结束后核绝对路径、祖先/后代reparse、实际owner及活跃消费者；本机BUILTIN\Administrators是合法owner，不要求私人SID。存心、同伴测试、敌人、香烟及最终集成五工作树已clean、提交归档且无活跃消费者，核后移除；Git提交与最小外部结果保留。

本轮拒绝路径：`%TEMP%/etgm-r11-cigarette-build-20261126-a`、`-b`、`-c`三过期DLL删除被自动审批以`blocked by policy`拒绝，命令未执行、不换方式续删。说明在`etgm-r11-cigarette-build-20261126-d/cleanup.json`。最终新组合核验后，主线尝试清理已退出用途的`etgm-r11-cigarette-original-20261126-a`、`etgm-r11-cigarette-build-20261126-d`、`etgm-r11-cigarette-return-build-20261126-a`中的DLL，同样整条前检/删除命令被策略拒绝、未执行；另记`etgm-review11-20261126/candidate-cleanup-blocked-20261126.json`，这三处亦不重试。

独立执行者清理首组合`etgm-r11-final-worker-build-20261126-034415-ce1a119d2db741748a1a402beb0a7139`及最终`etgm-r11-662-worker-build-20261126-040618-d70c4abe27524062b2bf9995aa8ebbdf`两DLL也被同一策略拒绝，命令未执行、不重试；最终目录`candidate-cleanup.json`记BLOCKED_POLICY_NOT_EXECUTED，原RETAINED不改。本轮合计八候选DLL保留，五个fixture scratch正常清理。

PR1680已合入`b30e9f80`，四功能Issue分别2/3、2/3、2/3、2/4（本轮均+2）回读关闭，注明源码已合入、实机未验；父总表仍open。当前摘要及历史导航已更新，旧结果保留在不可变提交，不重复追加历史全文。

前十轮被拒或锁定的TEMP路径保持原BLOCKED，完整范围见固定历史入口；没有因为旧pin/引用重新尝试删除。未触local、正式插件、游戏资源、存档配置或.codegraph，不统计回收字节。清理后未运行的检查不补记通过。
