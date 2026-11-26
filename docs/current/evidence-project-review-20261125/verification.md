# 联机项目审查验证

2026-11-26，第十四轮。基线`2b66ee87`，实际[PR1686](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1686)，组合`d797f459`，compat371/plugin0.371.0、wire255。当前Jetpack行为核验收尾，全项目审查未完成。

PowerShell7/NoProfile，执行仅离线编译、CLR替身及被动资源/程序集读取。不运行游戏、Unity、Wwise或Steam，不部署、不发行。作者、独立静核与执行分开记；未用WINDOW，N/T不适用。前十三轮完整记录固定在[2b66ee87原验证](http://192.168.5.4:51873/admin/etg-multiplayer-mod/src/commit/2b66ee872c72a065c6ddda2f5f93f5edc0aa204d/docs/current/evidence-project-review-20261125/verification.md)，旧失败/清理拒绝不改写。

## 实际结果

| 子范围 | 独立执行 | 限制与静核 |
|---|---|---|
| #1685 Goop等待 | Anscombe503/0，丢投影字段503/15、旧800payload535/218；负控均先编译成功 | 真实capture/codec/RLE/restore和提取原生自燃分支，含0.1/.125及原生推进.075/.025、重复安装、2560独立run；原电化168项保。Huygens发现并复核容量修正。不是实机计时或伤害 |
| 相邻Goop S3 | 旧/当前均67检查2失败，无新增失败 | P301_install_withheld_on_dropped_cell、R1_claim_lifecycle保。首轮模式只执行旧输入，随后候选缺外围桩编译失败；补Clear字段后才可执行，未改断言，不称全绿 |
| #519 Rage | Anscombe118/0，五独立负控NoCapture8/2、ReferenceOnly110/16、InventoryOnly110/6、KeepTerminal118/6、NoUiPose118/4，均编译0、行为1；作者另有ForgetOnReject108/8 | 提取完整RagePassiveItem/SmartOverhead及真实PlayEffectOnActor/动画退休/深度，执行实际产品采集、队列和消费。Unity调度/Transform/SDK为替身，不是原生双端。Huygens有限接受来源、out尾部、Drop与池复借 |
| #483 Jetpack | 作者三源构建622/0错48警；源绑定夹具收尾 | James对integration静核有限接受真实source/三层固定资源、最终body挂点与clipper保留；裁剪几何/像素、真实运输/调度未验 |
| 组合构建 | Anscombe626源/63PNG/18引用、0错48警，compiler0、cleanup DELETED | `d797f459`含Goop880、Rage、Jetpack及共享接线；候选DLL不保留。只作离线构建 |
| 协议 | Anscombe opcode236/236，SelfTest退出0、解析与策略负控捕获；Hello compat371为30/0 | opcode只留当次命令输出，无独立结果文件；Hello compile/test均0、生成物已清 |

## 更正与负控

- Goop19→21B使原800B分片40→36run，2560run需72片超过64；改`40*(1+CellRecordSize)`为880，含envelope954≤1200。缺字段负控与容量负控分开，后者检查数更多来自多part。旧schema文字比较不冒旧源码行为执行。
- Rage初独立34/2为夹具错把firstEND/secondOUT/thirdBirth三事件写成两包及在5帧out取Frame5；修fixture后118/0。为不可能END10后State11加的instance高水位已撤，真实迟到State9沿原event序号门拒绝，不留永久墓碑。
- Rage作者有效负控：NoCapture8/2、ReferenceOnly110/16、InventoryOnly110/6、KeepTerminal118/6、NoUiPose118/4、ForgetOnReject108/8。首ForgetOnReject语法错不能算行为负控；首KeepTerminal未命中而118/0也不能算有效负控。真实资源9项只读成立，clip25/26及固定collection，不运行引擎。
- Jetpack首fixture手置instance/空send/错误Magic/clipper布尔计数不能成立来源与几何验收，正在改实际JetpackItem完整类、PC附着/深度及clipper方法提取与实际采发收链。clipper底层tile几何明确替身；不把原函数调用当真实裁剪输出。独核曾误读clip与frame，已撤回，产品未作错误修改。

## 可追溯输出

以下位于`C:/Users/admin/AppData/Local/Temp/`，仅保轻量结果与必要日志；摘取反编译文本、生成C#/EXE/DLL不提交Git。

- Goop green `etgm-goop-electrified-7a25a15e36bf4e1385c7388ea9db3d6a`；字段负控`etgm-goop-electrified-6abd3f2338f343dc92c4ffff6b8a102e`；容量负控`etgm-goop-electrified-b2b971747b1047d29bda07b698c338c4`。scratch均清。
- S3旧`etgm-goop853-r14-cb8c03dfc8ab490bba776527985392fd`；缺桩编译失败`etgm-goop853-r14-candidate-6a976cc29c0345188b3ce1ad30155702`；补桩后当前`etgm-goop853-r14-candidate-c4ff92b9c0d6445598d5834bdb31d95e`。生成物已清，保两旧失败。
- 首Goop构建`issue4-candidate-build-953e0575cc2145d1a3ad4ff97f8a49c2`（PlanOnly）与`issue4-candidate-build-35c9f16d72f943dfb0bf6dad867826c8`（full619/0错48警）；早于容量修正，不能代最终构建。
- 最终组合`issue4-candidate-build-b2f0a6b40cbb498fb7ec37038cf3a17c/result.json`，626源；scratch/DLL已清。
- Rage首失败`etgm-r14-rage-4f6ecc240d094aa68a727b7b6e210ae4`；独立green `etgm-r14-rage-72384d92a8f64c3ba75834cc7bababe6`。作者green `etgm-r14-rage-author-green4`，负控`etgm-r14-rage-neg-{nocapture,reference,inventory2,terminal2,uipose,reject2}`，均保result/日志、scratch已清。
- Rage独立五负控依次为`etgm-r14-rage-daef1d349cd74a49bb8b8f8ad84c7748`、`etgm-r14-rage-7cc3494067714e3db01d5ebdf924db0a`、`etgm-r14-rage-385a4354617144b298c042b3b8e50687`、`etgm-r14-rage-c5124bd51e4a4137abb8fe5238029c4e`、`etgm-r14-rage-91f5631b2f4b41e4a0c426abed7dad3a`；均有result/日志、cleanup passed。
- Hello：`etgm-r14-hello-compat371-0c6509b4f150427195171444efe756e0/result.json`，30/0。
- Jetpack作者构建`etgm-r14-jetpack-build-full-20261126-a/result.json`，622源；组合最终构建另记。首旧夹具`etgm-r14-jetpack-offline-20261126-a`早于finally完善，仍需核生成物清理，未声称已清。

## 清理与交付边界

本轮专属integration/rage/goop-tests/jetpack工作树在本轮交付核验完之前保留，Jetpack仍活跃。已结束Goop、Rage与组合构建的scratch由现役runner清理。前十三轮七输出根、前十二轮14桌技文件、前十一轮八DLL和更早拒绝均未重试，精确范围沿上述不可变历史链接；不绕保护、不触local/正式插件/资源/存档配置/.codegraph。unitypy_site13是当前只读资源依赖。

当前#1685为2/3（+2）、#519历史3/4（+0）、#483暂0/4（+0）。功能票待PR实际合入后行政关闭，注明源码已合入、实机未验，原R项不补勾；父总表继续开放。整体Goal保持active。
