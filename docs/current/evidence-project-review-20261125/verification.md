# 联机项目审查验证

2026-11-26，第十四轮。基线`2b66ee87`，实际[PR1686](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1686)已合`08e1f118`，产品组合`d797f459`、最终夹具集成`d01cacea`，compat371/plugin0.371.0、wire255。本轮限定离线交付完成，全项目审查未完成。

PowerShell7/NoProfile，执行仅离线编译、CLR替身及被动资源/程序集读取。不运行游戏、Unity、Wwise或Steam，不部署、不发行。作者、独立静核与执行分开记；未用WINDOW，N/T不适用。前十三轮完整记录固定在[2b66ee87原验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/2b66ee872c72a065c6ddda2f5f93f5edc0aa204d/docs/current/evidence-project-review-20261125/verification.md)，旧失败/清理拒绝不改写。

## 实际结果

| 子范围 | 独立执行 | 限制与静核 |
|---|---|---|
| #1685 Goop等待 | Anscombe503/0，丢投影字段503/15、旧800payload535/218；负控均先编译成功 | 真实capture/codec/RLE/restore和提取原生自燃分支，含0.1/.125及原生推进.075/.025、重复安装、2560独立run；原电化168项保。Huygens发现并复核容量修正。不是实机计时或伤害 |
| 相邻Goop S3 | 旧/当前均67检查2失败，无新增失败 | P301_install_withheld_on_dropped_cell、R1_claim_lifecycle保。首轮模式只执行旧输入，随后候选缺外围桩编译失败；补Clear字段后才可执行，未改断言，不称全绿 |
| #519 Rage | Anscombe118/0，五独立负控NoCapture8/2、ReferenceOnly110/16、InventoryOnly110/6、KeepTerminal118/6、NoUiPose118/4，均编译0、行为1；作者另有ForgetOnReject108/8 | 提取完整RagePassiveItem/SmartOverhead及真实PlayEffectOnActor/动画退休/深度，执行实际产品采集、队列和消费。Unity调度/Transform/SDK为替身，不是原生双端。Huygens有限接受来源、out尾部、Drop与池复借 |
| #483 Jetpack | Anscombe独立30/0，NoCapture4/1、DoubleDepth30/1、NoHeartbeat30/1；均compile0、指定行为失败，无ERROR，scratch清 | James对integration静核有限接受真实source/三层固定资源、最终body挂点与clipper保留，Bohr复核夹具阻断消除；裁剪几何/像素、真实运输/调度未验 |
| 组合构建 | Anscombe626源/63PNG/18引用、0错48警，compiler0、cleanup DELETED | `d797f459`含Goop880、Rage、Jetpack及共享接线；候选DLL不保留。只作离线构建 |
| 协议 | Anscombe opcode236/236，policy233行/233audited/reasons0，11parser与7policy负控捕获，SelfTest退出0；Hello compat371为30/0 | opcode只留当次命令输出，无独立结果文件；Hello compile/test均0、生成物已清 |
| 相邻退休回归 | Anscombe Event41/0，旧基线20预期失败全部命中；Reconnect45/0、抽取32成员 | 两套编译通过，源/断言未改；新模块仅范围外stub。这些结果不证明新模块或完整网络/引擎恢复通过 |

## 更正与负控

- Goop19→21B使原800B分片40→36run，2560run需72片超过64；改`40*(1+CellRecordSize)`为880，含envelope954≤1200。缺字段负控与容量负控分开，后者检查数更多来自多part。旧schema文字比较不冒旧源码行为执行。
- Rage初独立34/2为夹具错把firstEND/secondOUT/thirdBirth三事件写成两包及在5帧out取Frame5；修fixture后118/0。为不可能END10后State11加的instance高水位已撤，真实迟到State9沿原event序号门拒绝，不留永久墓碑。
- Rage作者有效负控：NoCapture8/2、ReferenceOnly110/16、InventoryOnly110/6、KeepTerminal118/6、NoUiPose118/4、ForgetOnReject108/8。首ForgetOnReject语法错不能算行为负控；首KeepTerminal未命中而118/0也不能算有效负控。真实资源9项只读成立，clip25/26及固定collection，不运行引擎。
- Jetpack首fixture手置instance/空send/错误Magic/clipper布尔计数不能成立来源与几何验收，已改实际JetpackItem完整类、PC附着/深度及clipper方法提取与实际采发收链。clipper底层tile几何明确替身；不把原函数调用当真实裁剪输出。独核曾误读clip与frame，已撤回，产品未作错误修改。
- Jetpack a轮旧compiler不支持langversion7.3；b/c编译缺桩保留，d轮23/1为旋转后浮点直接等于，改Near后作者e轮24/0。后加场景有未定义Ghost、never-active在activate后，以及按NoCapture参数人工+1但runner不传参数的无效逻辑；主线执行前全修。现负控由真实Check自然失败，不依变异名作假；Bohr独立有限接受。主线完整30/0及NoCapture4/1、DoubleDepth30/1、NoHeartbeat30/1均compile0，scratch清；并非作者初24重跑。

## 可追溯输出

以下位于`C:/Users/admin/AppData/Local/Temp/`，仅保轻量结果与必要日志；摘取反编译文本、生成C#/EXE/DLL不提交Git。

- Goop green `etgm-goop-electrified-7a25a15e36bf4e1385c7388ea9db3d6a`；字段负控`etgm-goop-electrified-6abd3f2338f343dc92c4ffff6b8a102e`；容量负控`etgm-goop-electrified-b2b971747b1047d29bda07b698c338c4`。scratch均清。
- S3旧`etgm-goop853-r14-cb8c03dfc8ab490bba776527985392fd`；缺桩编译失败`etgm-goop853-r14-candidate-6a976cc29c0345188b3ce1ad30155702`；补桩后当前`etgm-goop853-r14-candidate-c4ff92b9c0d6445598d5834bdb31d95e`。生成物已清，保两旧失败。
- 首Goop构建`issue4-candidate-build-953e0575cc2145d1a3ad4ff97f8a49c2`（PlanOnly）与`issue4-candidate-build-35c9f16d72f943dfb0bf6dad867826c8`（full619/0错48警）；早于容量修正，不能代最终构建。
- 最终组合`issue4-candidate-build-b2f0a6b40cbb498fb7ec37038cf3a17c/result.json`，626源；scratch/DLL已清。
- Rage首失败`etgm-r14-rage-4f6ecc240d094aa68a727b7b6e210ae4`；独立green `etgm-r14-rage-72384d92a8f64c3ba75834cc7bababe6`。作者green `etgm-r14-rage-author-green4`，负控`etgm-r14-rage-neg-{nocapture,reference,inventory2,terminal2,uipose,reject2}`，均保result/日志、scratch已清。
- Rage独立五负控依次为`etgm-r14-rage-daef1d349cd74a49bb8b8f8ad84c7748`、`etgm-r14-rage-7cc3494067714e3db01d5ebdf924db0a`、`etgm-r14-rage-385a4354617144b298c042b3b8e50687`、`etgm-r14-rage-c5124bd51e4a4137abb8fe5238029c4e`、`etgm-r14-rage-91f5631b2f4b41e4a0c426abed7dad3a`；均有result/日志、cleanup passed。
- Hello：`etgm-r14-hello-compat371-0c6509b4f150427195171444efe756e0/result.json`，30/0。
- 相邻退休：`etgm-r14-adjacent-event-456b9a640a8949bbbfd5168447eea55c/result.json`与`etgm-r14-adjacent-reconnect-59fbd636706344c097cb484b1b7f763c/result.json`。两旧runner不自清，清理请求被策略拒绝，生成物保留不重试，详见下节。
- Jetpack作者构建`etgm-r14-jetpack-build-full-20261126-a/result.json`，622源；组合最终构建另记。首旧夹具`etgm-r14-jetpack-offline-20261126-a`早于finally完善、无result仅compile.log；主线核明确本轮来源/绝对TEMP/owner并调用现役OfflineFixture的祖先/后代/消费者核验后清scratch，日志保留。b/c/d/e的scratch由runner清。
- Jetpack主线完整`etgm-r14-jetpack-offline-main-green-39cd2cec632a49f69f3399e58c8423df`；负控NoCapture `etgm-r14-jetpack-offline-main-nocapture-882d3eb2a6aa4706a55e28ab87aecc80`、DoubleDepth `etgm-r14-jetpack-offline-main-depth-d2b2adcebb4c4fce85e0f0e3a7e951e4`、NoHeartbeat `etgm-r14-jetpack-offline-main-heartbeat-f77e3c33620a4efeae0309e1334ae10b`，均有result/日志、REMOVED_SCRATCH。
- Jetpack独立green `etgm-r14-jetpack-offline-85d294edc1c54d8abd7cebf215abd7c2`；NoCapture `etgm-r14-jetpack-offline-1cb49b337c7b4fd2aad81421cc888bb8`；DoubleDepth `etgm-r14-jetpack-offline-30a3e7862ba549ee80fca8af611dd113`；NoHeartbeat `etgm-r14-jetpack-offline-e596d00128b44d378c966a61278cbd07`。每轮有result/日志，均REMOVED_SCRATCH并核scratch不存在。

## 清理与交付边界

本轮rage/goop-tests/jetpack/integration四工作树已在代码集成、clean、worker关闭及绝对TEMP/祖先后代无reparse/owner/无消费者核后移除。已结束Goop、Rage、Jetpack与组合构建的scratch由现役runner清理。相邻旧runner不自清：执行者首个event运行加清理的复合命令在启动前被策略拒绝，后仅执行测试、没有重试删除。只读盘点确认event12个与reconnect4个生成文件、直属TEMP/祖先后代无reparse/所有权匹配/无消费者。初报告误将reconnect也列为已拒，核实其从未请求清理后，主线首次只对reconnect四明确文件提交核验加删除命令，仍在CreateProcess前被策略拒绝；该命令的核验与删除均未执行。工具仅报blocked by policy，无更具体原因。现在两处生成物均保留，不再尝试。

冻结范围为TEMP下event根`etgm-r14-adjacent-event-456b9a640a8949bbbfd5168447eea55c`，以及reconnect根`etgm-r14-adjacent-reconnect-59fbd636706344c097cb484b1b7f763c`内`ProductMembers.cs`、`EtgMultiplayerIdentityAnnouncements.cs`、`EtgMultiplayerProjectileWire.cs`、`ReconnectIdentityRetirementTests.exe`。event的current/baseline各含ItemPoof与KickableKickAudio产品/wire四文件、SessionProduct.cs及PlayerEventRetirementTests.exe；保result/log不代表这些副本仍是产品依赖。前十三轮七输出根、前十二轮14桌技文件、前十一轮八DLL和更早拒绝均未重试，精确范围沿上述不可变历史链接；不绕保护、不触local/正式插件/资源/存档配置/.codegraph。unitypy_site13是当前只读资源依赖。

当前#1685为2/3（+2）、#519历史3/4（+0）、#483为2/4（+2）。三票正文和≤300字结论评论已更新，PR实际合入后行政关闭，注明源码已合入、实机未验，原R项不补勾；父总表继续开放。逐提交安全检查与正常同步，主仓快进后核HEAD=origin/main，历史未跟踪工具未动。整体Goal保持active。
