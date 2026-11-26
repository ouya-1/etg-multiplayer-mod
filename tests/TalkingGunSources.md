# #233 Mask Gun 对白源绑定离线核

隔离工作树 `review/r15-mask-talk-20261126`，基线 `d031d299`。产品源码先交付 `dae0da59`，枪体 renderer 与对白独立修正 `d1e2e08b`，owner/Vitals 缺失终点修正 `82fa356f`。主线负责共享 Mod/World/Protocol/Session/Weapons 接线、最终枪锚点 helper、资源核与票面/台账；本分支只新增独立源码与夹具。

## 产品落点

- `src/EtgMultiplayerTalkingGun.cs`：真实 `TalkingGunModifier.DoAmbientTalk` 的调用范围中，后钩 `TextBoxManager.ShowTextBox`，采已经选中的文本、真实 talkPoint、已登记的真实框实例。只接 338、当前本机拥有者及实际主/副手的 TalkingGunModifier。
- `src/TalkingGunWire.cs`：仅 `0x2D` State，未使用 `0x2E`，未改 `0x2C`。字段为 slot、双手标识、sequence、文本 instance、338 ID、每次采样重读的 localEquipmentRevision、相对真实枪根位置、ShowTextBox offset 与 UTF-8 原文；Present 表示真实框仍存在且 talkPoint 激活，Registered 表示原生 HasTextBox 仍登记。入口一次校验，接收和转发不重复解码校验。
- `src/TalkingGunVisual.cs`：经主线 `TryGetRemoteGunEffectAnchor` 匹配 slot/hand/338/revision，挂在最终 gun visual；talkPoint 世界 rotation 恒 identity。gun renderer 的隐藏不隐藏对白。未到 descriptor 的帧保留，后续按当前 revision 重述。
- 接收第一次用原 `TextBoxManager.ShowTextBox` 建框，duration=-1、原文、空 audioTag、instant=false；同 instance 后续只更新锚点，不重建、不重启寿命。原生 Registered 消失用 ClearTextBox 跟随缩框，真实 Box 销毁或失去手持/parent/owner/Vitals 后发空状态并立即清；空状态心跳补述可能丢失的终点。没有四秒硬截、重选文本、重掷概率或改动友情四整数。

主线应调用六个入口 `InstallTalkingGunHooks`、`TickTalkingGun`、`ReceiveTalkingGun`、`HandleTalkingGunUplink`、`ClearTalkingGunSlot`、`ClearTalkingGun`，共享入口使用 `TalkingGunWire.Valid`。compat372/wire255 由主线统一修改，本分支不改共享文件。

## 实际执行与输入

`pwsh -NoProfile -File tests/TalkingGunOffline.ps1 -ResourceEvidence '<独立生成的资源JSON绝对路径>'`；独立负控各加 `-Mutation NoCapture`、`NoClear`、`RestartBox`。可通过 `-SourceDirectory` 指定待核源码；`-ResourceEvidence` 必传，无历史文件默认绑定。独立执行者使用本轮独立资源JSON，缺输入时阻断，不以源码默认10构造通过。

runner 用 Roslyn 读取当前反编译源码，完整提取 `TalkingGunModifier`，以及 TextBoxManager 的 ShowTextBox/ShowBoxInternal、登记字段、HasTextBox、ClearTextBoxImmediate/ClearTextBox、HandleLifespan/TextBoxLifespanCR、HandleScaleUp/HandleScaleDown。仅把一处反编译新版命名参数语法改为位置参数以适配 C#5。不把反编译实现收进Git。

真实资源为 roomsToRankUp=3、ChanceToGainFriendship=.5、point=(.875,1.3125,0)、rotation identity；边界0、2、3、5、6、9实际走原生分段。作者执行时读取的首份 `TEMP/etgm-review15-20261126/gun-resources.json` 含正确实际字段，但其旧checker猜10使 `threeFriendshipRanges=false`；该失败文件原样保留。随后主线 `gun-resources-database.json` 六项checks为true。定稿只将资源改为显式必传，按用户要求未原样重跑；下述green/mutants是已执行记录。旧按10/20配置的历史样本与主线旧checker失败不回写。

CLR直接安装实际Harmony钩子，执行原生调用与完整新增产品源码的采集、编码、接收、转发、展示与清理。覆盖主客拥有者与主副手、三区间、左右瞄准与世界rotation、隐藏gun renderer、同instance不重建、当前revision补述与迟到descriptor、双手同时对白、切枪/Drop/OnDisable/战斗hard clear、真实parent停用、揭字结束后等待duration及0.06秒scaleDown、故意丢终点后的空状态恢复、floor/binding/recovery清理、owner=null/Vitals未就绪和排除任意HUD。接收未再选词、重掷概率或推进友情四整数。

作者定稿正控 `340 checks / 0 failures`。三负控均编译成功、实际测试 exit1 且命中特定断言，无异常当成功：NoCapture 为16处，NoClear 为22处，RestartBox 为12处。runner正常识别后返回0，含义仅为检出了所注入缺陷。首版正控298/0与三负控14/13/12为扩展用例前结果，保留原记录。

集成独立静核另发现同Instance等待descriptor时Clear后重新开框，主线`f54033bc`保同root/Instance已有Point，真实Registeredclear仍处理，新root或Instance等合法descriptor再建。追加等待不重播、等待中clear、新root退休及`RestartOnWait`负控；主线345/0，负控345/25。首负控345/12未命中等待标签，原因是fixture的Unity销毁对象等号把null与销毁point视同，已用存活判断和ReferenceEquals修正，旧结果保留。最终独立结果见[第十五轮专题](../docs/current/gun-light-mask-dialogue-20261126.md)。

输出均是本轮新独占 TEMP `etgm-r15-talking-gun-*`：最终正控目录 `etgm-r15-talking-gun-b1fe18b8683f4a0d885f95ab4c975767`，负控目录分别 `66b6b40fd82644f48264d717dbf2f171`、`a4ece7bf2e3e46c899ca0182ab32a1a6`、`b90b3308e424421084fbd6cefab168b7`（同前缀）。每轮 finally 复用 OfflineFixture.ps1 核绝对路径、祖先/重解析点、所有权和进程消费者后删除scratch；只留 compile.log/test.log/result.json 最小结果。未写local/、正式插件、资源或配置，未清理其他会话产物。

## 证据边界

Unity对象/变换、协程时钟、文字mesh/揭示、StringTableManager本地化文本、最终descriptor helper及网络收发端点均是CLR模型；调用原生所选分支，但不执行真实资源的本地化查表或像素渲染。0.06秒原生scale方法执行不等于原生帧时序验收。共享接线及全产品游戏引用构建由主线整合后检查，独立核另安排。

未运行Unity/Wwise/Steam、实机、同机多进程或真实网络，未部署、发行、推送或改关票状态。旧原生Owner三区间有对白、Receiver无消费者及全部旧FAIL/OBSERVED/UNCOVERED保留；离线数量不代产品验收。未用WINDOW，无N/T回填。
