# 595 连续口焰状态恢复夹具

refs #374；产品准备提交 `861a2ee4`、`52169c29`、`2f3f6c37`。实际隔离树正常合并 main `81d2bfea` 为 `3c2239bb`，合并后内容与该 main 相同。未执行编译、测试、API；子票及 PR 由 lead 在产品独核后处理。

## 实际消费者与模型边界

`test_dual_wield_operation_temp.ps1 -Suite ContinuousMuzzle` 仅 AST 读取历史 `test_weapon_presentation.ps1` 的成员清单，不执行其 hash runner。沿用既有 TEMP 输出、明确 System/System.Core 引用、超时和清理实现。

抽取完整实际 `WriteWeaponFooter`／`GunPhase`／`UpdateOperation`／`DrainGunVfxEvents`、`BuildWeaponDescriptor`／两种 Ingest、`UpdateRemoteGunVisual`／primary visual、`TickRemoteGunPresentation`／`StartRemoteGunPresentation`／退休、`CreateRemoteMuzzlePool`、`RemotePoseFresh`、prune/dispose。没有复制被测的资格、去重、捕获锁存或补建算法。

继承 Presentation 的 Unity、资源 DB、native module、Wwise、协程和其他表现模型。新编译符号 `CONTINUOUS_MUZZLE` 下的 Wwise／VFX 方法仅记录产品调用次数、池实例、父变换及销毁；无模拟连续口焰算法。旧 Presentation 104 项断言保持，未启用该符号时不增加其记录行为。

资源输入按 Carson 独核事实构造：595 两个 Beam 模块、continuous=true、normal Single 池 `VFX_Life_Orb_Gun_Muzzleflash`。实际资源的 8 帧／10fps／Loop 是外部资源证据，本夹具不运行原生动画或证明像素。旧 #222 的非连续池多枪结果不作为本票反例，#220 音频同步不在本票验收内。

漏首 edge 与描述迟到使用实际 footer writer 的连续样本；flags3 来自实际 reload→fire 转换。传输是字节直送 Ingest，非真实网络。captured 场景以接收边界字节驱动，不假称运行捕获 hook 或 captured VFX 重放。

过期场景先调用实际 `RemotePoseFresh` 判定 3.1 秒过期，再由 harness 删除 ghost 表项，调用实际 prune→dispose→retire，恢复身体后使用同 op 的实际新 footer 重建。没有抽取整个 TickGhosts，删身体是明确边界，不冒真实 Unity 延迟销毁时序。显式同 op/flags 修订、缺缓存、资源池迟到和空池是边界反例输入，不宣称均为 595 固定资源的常态。

## 固定判据与真负控

28 个具名检查，runner 固定完整名称集合及精确失败集合；编译失败、CASE_ERROR、缺项或额外失败均不算行为负控。

- candidate 静态预期 28 pass／0 fail。
- 用户指定真基线 `2fe41037fb6c1cf4316b78ee65d1ab21ee225966` 静态预期 14 指定 fail／14 pass，覆盖漏 edge、描述迟到、flags3 重复绘制、同 op 视觉重建、captured 锁存和活动音频时补池等。其本套被测方法与实现树合并的 main `81d2bfea` 相同。
- 第一版产品 `861a2ee49cac4828c5a94910261d41d8c7451be2` 静态预期 10 指定 fail／18 pass，定位普通枪／无 continuous／空池逐帧重试，以及本次没新建却错误累计 no-effect。

成本判据观察每次完整 draw 本就有的单次 `ResolveGunVisual` DB 查询；要求补建层没有额外 DB 查询、池创建、日志或 ineligible 计数。不声称消除了整个 draw 的资源读取、GC 或 FPS 收益。缺缓存反例直接调用实际 Tick，要求零 DB 查询。

旧 op 拒绝、当前 idle 退休、origin 失效和 source pool 未被调用为对照。starts 只随实际新建池／音频增加；单纯 draw、保留已有池和纯 captured 让位不加 starts。记录音频调用仅限本文件入口，不代整体缺音验收。

## 交给 executor 的入口

新套件使用 `tests/test_dual_wield_operation_temp.ps1 -Suite ContinuousMuzzle -Out <新建绝对TEMP直接子目录>`，一次执行 candidate／真基线／第一版回归。相邻 `-Suite Presentation` 仍为原 104 项，是否执行由 lead 指定；DualWield、ChargeStats 及历史 mutations 不新增为本票执行清单。

不更改旧日志。清理仅登记的本轮 TEMP 直接子目录生成源码／exe，检查绝对路径、祖先重解析点、owner、活动消费者与每个文件边界后使用 PowerShell Remove-Item，无递归；保留编译／用例日志、spans、result。未使用 WINDOW。
