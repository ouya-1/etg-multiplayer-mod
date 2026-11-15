# #1038 LifeOrb真实释放候选交接

2026-11-15。实现`c5ba9e89`，正常合并main `e1e97d57`后推进compat289/plugin0.289.0；wire byte255与primary footer长度不变。候选在`C:/Users/admin/AppData/Local/Temp/etgm-player-homing-20261115`、分支`fix/player-homing-targets-20261115`。当前进度：已勾0/3（本轮+0）。实施者只做源码静态检查，未执行测试/编译/实机/API、未推送，待独立review/executor及修复PR；不能把本文件的预期写成通过。

## 产品范围

`LifeOrbSoulClearedPostfix`从Harmony注入的真实`m_gun`捕获本地主手595的`ClearSoul(false)`，禁用不入队。现有`Queue<GunVfxEvent>`新增release kind，非fire样本最多发布一次595专属phaseFlags bit7，保队列预算/容量/旧枪丢弃；fire计数占位时延期，不推进operation。595从Shovel bit7分派排除。consumer移除reload阶段推断和awaitClear，按peer的accepted pose序号去重；空间reset/visual重建不清水位，仅实际session/binding namespace reset清除。release后最新level仍为1时显示新魂，未见旧level也能消费真实release。

#1036的`while (entry.holder != null)`及NPC PR1040保留。#1041负责`RemoteGunVfxLease`的spawn/dig去重字段和helper签名，#1038不改这些字段/helper；lead组合后处理fixture接线冲突并执行整合focused。#1042反射修改亦不在本候选。

资源595的既有只读结果：LifeOrbGunModifier enabled=1，OverheadVFX为VFX_LifeOrbOverhead，OnBurstGunVFX为VFX_LifeOrbReloadBurst，无ShovelGunModifier/SpawnObjectOnReloadPressed；故595非fire bit7无正常资源冲突。state byte bit6仍为魂level，其bit7仍未使用，不能混淆两个字节。

## 离线边界与负控

runner将外部完整`LifeOrbGunModifier.cs`仅复制至TEMP，以真实Harmony安装从`InstallActiveItemHooks`提取的ClearSoul postfix语句。产品的clear hook、queue/drain、UpdateOperation、primary footer写读语句、pose gate、namespace/spatial reset和LifeOrb/reload分派均来自实际源码。未复制原生源码入Git。

Gun.Reload/PlayerController按键顺序、Unity/room伤害、level-set观察、信封准入/payload fingerprint与VFX创建退休端点是stub；绘制直接调用提取的consumer，不声称完整接收/渲染驱动、真实资源生成或Unity效果已验。同序号修订用fixture的不同payload标记进入实际pose gate，不新增文件hash身份断言。

10个既定case：满弹释放；同reload二次释放；采样前两次释放；无魂/disable/foreign/secondary/session外；两种入队顺序混fire延期；重复pose/同序号修订/重复绘制/重建；release后再获魂；session/binding reset；预算/旧枪/容量/Shovel排除；丢包及渲染前覆盖边界。operation未推进和reload效果未重复包含在前述case内。

正控预期10 PASS、0 FAIL、0 ERROR。`OldRelease`仅以`7f304cc9`的旧clear postfix、RemoteLifeOrbState和ReplayRemoteLifeOrb替换当前成员，保当前drain/footer/pose代码，是旧释放路径变异，不是整份基线build。预期8个指定断言FAIL、2个控制PASS、0 ERROR，具体名称/消息在runner中固定；编译错、Harmony安装错、异常、缺case或任意crash均使runner失败，不能计产品反例。基线与旧失败历史不重写。

pulse丢包、同frame后续pose在绘制前覆盖、切枪/容量丢弃仍可能漏视觉，不是exactly-once送达。peer水位只防已接纳pose内的重复消费；不新增可靠通道、累计或pending系统。房间ApplyAction缺replica的伤害/逐敌效果、既有level归属缺口不在此票。未用WINDOW，无N/T。

## 独立执行输入（尚未执行）

在本候选树使用PowerShell 7 `-NoProfile`运行。下列两个Out须为尚不存在的TEMP直属绝对路径，重跑使用新名字，不覆盖旧结果。

```powershell
$lifeOrbArgs = @{
    NativeSource = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled\LifeOrbGunModifier.cs'
    CoreDirectory = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\BepInEx\core'
    ParserDirectory = 'C:\Program Files\PowerShell\7'
}
& .\tests\test_life_orb_release_temp.ps1 @lifeOrbArgs -Out 'C:\Users\admin\AppData\Local\Temp\etgm-lifeorb1038-current-20261115-r1'
& .\tests\test_life_orb_release_temp.ps1 @lifeOrbArgs -Out 'C:\Users\admin\AppData\Local\Temp\etgm-lifeorb1038-oldrelease-20261115-r1' -Mutation OldRelease -ExpectRegression
```

输入还需Framework64 v4.0.30319 csc与CoreDirectory中的0Harmony、Mono.Cecil、MonoMod.RuntimeDetour、MonoMod.Utils。本轮仅只读确认输入路径，未加载/运行测试。独立执行者先完成focused正反控，lead整合#1041/#1042后按组合范围做focused和一次完整build，不在实现树重复执行。

## TEMP生成物登记

每个Out中生成LifeOrbProduct.cs、外部LifeOrbGunModifier.cs副本、fixture副本、四个Harmony依赖副本和LifeOrbReleaseTests.exe。runner以本次生成清单逐文件清理，先核绝对路径/TEMP直属范围、全部祖先和文件无重解析、目录/文件owner未变、活跃进程路径/命令行无生成物消费者；拒绝时保留并报BLOCKED，不停止他人进程或改删法。

保留最小证据compile.log、test.log（执行到对应阶段时存在）、spans.json、result.json；不删外部输入、不递归删目录、不触碰local、安装插件、资源或存档。此次实施尚未生成测试输出，无测试产物待清。
