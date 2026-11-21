# 八项反馈：离线与独立核验

2026-11-21。基线9193331a，PowerShell7 / NoProfile。所有游戏原生代码只从现有decompiled只读提取，未提交反编译源码或程序集。下表不等价于Unity、Steam、双端像素或实机全流程验收；本轮未实机、未部署、未使用WINDOW。

| 子范围 | 实际验证与结果 | 独立性和边界 |
|---|---|---|
| #1342黑暗r4 | 完整547源0错100警告；Integration32、Enumerator18、Transport26、静态wiring5、Visual原控制30/复用978，旧复用负控exit42 | 产品由主检实现，Gibbs/Pasteur分别指出并复核本地阻挡/多房抢占/主机全局污染，Avicenna独立执行。r1/r2不是最终证据；r4四机制runner因清理BLOCKED exit1，compile/run均0 |
| #1343/#1344碰撞375f7e15 | 完整549源0错100警告；桶196与3负控，翻滚78与6负控 | Hubble实现，Pasteur独核发现并复核非桶pre副作用补修，Avicenna独立执行。负控命中指定失败run1且runner0。冻结镜像冻碎未修；实际碰撞/像素未验。纯常量c55410fc升compat331后待最终整合编译 |
| #1345个人补弹61404d8b | 原生补弹48/0、实际outcome316/0、548源0错100警告 | Russell实现，主检独立执行并对照原生/调用链；网络为SINGLE_PLAYER，删除实际D21赠弹，不新增理论coop补丁。PR1347已合，2/3行政关闭 |
| #1346延后亡语1b3d776f | 捕获21/0、548源0错100警告；实现者修前8败 | Fermat实现，Hubble独核普通亡语/死GUID消费，主检独立执行。新增ordinary夹具不覆盖Meduzi特殊资源，原生调度与像素未验。PR1348已合，2/3行政关闭 |

## 可定位的执行记录

所有目录位于`C:/Users/admin/AppData/Local/Temp/`，是本轮预先独占输出；`result.json`为命令结果，源码和二进制不入Git。

- 黑暗r4：`etgm-darkness-independent-build-r4-20261121-a837c6d2`；`etgm-light892-independent-darkness-r4-{integration,normal,transport,enumerator}-20261121-a837c6d2`。
- 黑暗首版/第二版及真实旧基线负控：`etgm-1342-independent-evidence-20261121-4c763a59/verification.md`。负控命中`client room event cannot mutate global lighting before host state`；仅证明该旧缺陷，不能替代r4新host场景反例。
- 碰撞：`etgm-collision-independent-build-375f7e15-20261121-b9a6c731`、`etgm-collision-independent-kickable-375f7e15-20261121-b9a6c731/build`、`etgm-collision-independent-roll-375f7e15-{None,Collision,Duplicate,Source,DeathFlag,Freeze,Mask}-20261121-b9a6c731`。
- 补弹：`etgm1345-independent-native-ammo`、`etgm1345-independent-outcome`、`etgm1345-independent-build`。
- 亡语：`etgm1346-independent-capture`、`etgm1346-independent-build`。

## 清理与失败

完整编译由现役build_review_candidate完成输入/DLL清理，仅留轻量报告。灯光与碰撞局部输出因owner与当前SID不一致被现役入口拒清，记录BLOCKED；曾发生的自动策略拒绝同样保留，不改ACL、不搬移、不换入口重试。库存及亡语旧拒清记录也保留。未操作local、正式插件、资源、存档、配置或.codegraph。

测试中的Unity/Harmony/物理/收发桩及提取的原生方法各有范围；计数仅说明覆盖断言执行，不是产品完成率。结算与剩余丢弃/幽灵最终结果另待本专题更新，不能据已合两票宣布八项全部完成。
