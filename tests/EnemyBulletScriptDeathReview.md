# #1320 霰弹兵原生死亡burst选支复核

基线 `5cee9af8`（基于eb77029b，含#1317–#1319死亡链候选），工作树与分支见 `EnemyDeathR3Review.md`。主控已明确授权本项仅编辑Mod的AssembleHostDeath死亡专属块；其他共享区域未改。#1320正文和全部评论已回读（0评论），票面范围与本候选一致。明确路径提交 refs #1320、不push；主控负责最终组合、票面进度与PR，Kant独立核验。

## 确证与最小方案

`HealthHaver.Die:849` 在主机依据spawnBulletScript/概率决定flag；先将适用的CorpseObject清空，`:891` 成功则选overrideDeathAnimBulletScript，否则普通overrideDeathAnimation。原生通过AIAnimator播放，再取实际spriteAnimator.CurrentClip并订阅DeathAnimationComplete。产品原来只转发伤害方向和普通variant，Resolve只选普通override/death，故主机burst、客机普通die。

新增 `EnemyDeathProfiles.FlagBulletScriptDeath=64`，在现有14字节记录的flags中携带。AssembleHostDeath仅在原variantNormal、声明启用bullet script、override非空且实际CurrentClip与GetClipByName返回**同一剪辑对象**时设置；不看Playing、不重抽随机、不新增hook/表/租约。Resolve按该位选择原HealthHaver资源字段，DeathFx现有调用透传flags；wire写入和读取本来就保留整byte，无需扩包。无该位时原分支不变。

主控随本轮兼容代升级到328禁止旧版混连；本支线未改共享版本。缺描述符仍沿原fallback，无新增推测选支。

## 六族实际资源

UnityPy1.25.4只读 `enemies_base_001/shared_auto_001/shared_auto_002/shared_base_001`，脚本 `inspect_enemy_bullet_script_death.py`。四包带非空bullet-script override的HealthHaver只命中下列六族，override均为`burst`、noCorpseWhenSelected均为1。完整轻量读数在 `%TEMP%/etgm-r3-death-burst-il-20261120-r2/assets.json`。

| prefab | 原概率 | burst帧数/fps | AIAnimator绑定 | fire零基帧 |
| --- | --- | --- | --- | --- |
| BulletShotgunMan | 0.3 | 12/10 | Single，Prefix=burst，AnimNames=[空]，Flip=None | 7 |
| BulletShotgunMan_Blue | 0.5 | 12/10 | 同上 | 7 |
| BulletShotgunMan_Pirate | 0.3 | 8/10 | 同上 | 4 |
| BulletShotgunMan_West | 1 | 6/10 | 同上 | 5 |
| BulletShotgunMan_SawedOff | 1 | 14/10 | 同上 | 9 |
| BulletShotgunExecutionerMan | 0.5 | 12/10 | 无burst方向绑定，直接同名clip | 7 |

所有库均真实存在名为`burst`的Once剪辑；`DirectionalAnimation.GetInfo:343` 对Single/index0直接返回Prefix，因此五种Single绑定最终解析也恰为同名burst，不是只能由AIAnimator解析的多方向别名。本补丁不预先支持未发现的多方向/随机同名分支，不在客机调用随机方向表解析。

## 终帧、falling与重复Play

- 原生tk2d `UpdateAnimation:898` 的Once结束先清Playing位，再ProcessEvents和OnAnimationCompleted，**不清currentClip**。`OnAnimationCompleted:1070` 将同一clip传给回调；HealthHaver.FinalizeDeath调用OnDeath/请求Destroy，不改动画器。AIAnimator的UntilCancelled完成也不换回idle。因此扫描途中及Finalize后都可以准确观察已选clip；不用会在末帧返回false的IsPlaying。
- 原生Die最初选择bullet script的条件明确排除已经IsFalling的actor；六族普通override均为空，该路径不会选burst。若当前确已是burst、后来进入falling，本补丁保持实际已选结果，不补理论guard；尸体策略独立按原IsFalling返回None。测试分别输入两个阶段，后者不声称新增原生实机触发证据。
- `FreezeOnDeath.OnPreDeath` 设置ManualDeathHandling并选专用冻结剪辑，HealthHaver随后不再选普通/burst；erase沿既有VariantDissolve。现有variant优先于此普通选支，测试保freeze/shatter/dissolve，不因残留burst改掉原variant。
- Resolve和DeathFx后续原逻辑**会调用Play两次**。原生四参Play在clipStartTime=0且同clip正在播放时只更新fps并返回；不会重置phase。本次测试抽取完整原生Play方法执行，也抽取DeathFx两处真实调用，验证2次调用、1次起播，以及已走到phase=7后重调仍为7。没有声称只有一次Play调用。
- 客机不调用HealthHaver.Die，不订阅BulletScriptEventTriggered、不再随机生成死亡子弹；实际弹幕仍沿既有权威弹丸通道。本补丁只选择表现剪辑，未验证声音/粒子逐像素或原生发弹。

## 运行与验收

最小验收：主机实际已选剪辑可在活跃与终帧阶段捕获；flags64经过现有14B可靠死亡记录到客户端；概率成功/未选、相反的客户端概率、普通override、freeze/shatter/erase和尸体策略不互相污染；重复Play保相位；组合编译、独立核验和对应PR另由主控收口。

主回归命令：

```powershell
pwsh -NoProfile -File tests/test_enemy_corpse_presentation.ps1 -BulletScript -NativeAnimatorSource '<主仓>/decompiled/tk2dSpriteAnimator.cs' -OutputDirectory '<fresh TEMP child>'
```

同一夹具红例加 `-Revision 5cee9af8`。最终200项旧37败→0；红 `%TEMP%/etgm-r3-death-burst-red-20261120-r4`，绿 `...-green-20261120-r3`。执行真实AssembleHostDeath、Finalize捕获、BroadcastEnemySnap、构包/ParseDeathRecords、完整EnemyDeathProfiles.Resolve、实际DeathFx resolve/后续Play块以及完整原生Play方法。Unity对象/销毁、HealthHaver的已选输入、物理/网络出口仍为CLR边界；未执行完整Die随机流程，未把六族名字参数化用例当六种原生游戏实测。包括概率1未选的反例只是验证“不能按配置推测”，不是声称West正常会随机不选。

历史迭代保留：首跑缺BraveTime边界导致编译失败，不算产品红；补现有#1308双时钟接口后191项36败→0；加入freeze/shatter为195项36败→0；最终增加真实Native Play及falling阶段输入为上述200项37败→0。

原生IL：`EnemyBulletScriptDeathNativeIlTests.cs` 用Mono.Cecil读取实际Assembly-CSharp.dll，8项通过，验证选支/播放/CurrentClip/回调顺序、Playing清位、clip保留与Finalize不改动画器；输出 `etgm-r3-death-burst-il-20261120-r2/test.log`。只读IL，不是游戏执行。首个IL编译因相对源路径解析失败，未运行，保留失败记录。

邻接回归：`test_enemy_corpse_presentation.ps1 -TerminalCapture` 为221/0（含169初始化），`test_enemy_death_lifecycle.ps1 -CorpseTimeline` 为161/0（含原99/137），目录分别 `etgm-r3-death-burst-terminal-20261120-r1`、`etgm-r3-death-burst-timeline-20261120-r1`。545源完整编译0错误100警告：`etgm-r3-death-burst-build-20261120-r1`。最终测试边界扩充后终局再次221/0，目录 `etgm-r3-death-burst-terminal-20261120-r2`；产品源码在完整编译后未变。

所有产品回归runner已清其本次生成源/EXE，保日志/结果。两次IL输出的Cecil依赖及r2 helper作为当前独立复核输入保留；既有五目录清理BLOCKED不改写、不重试。没有提交游戏程序集/反编译文本、原始日志、二进制或哈希回执。未游戏、未部署、未发行，未用WINDOW，N/T不适用。
