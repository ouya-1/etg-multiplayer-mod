# 枪灯与Mask对白真实来源

第十五轮基线`d031d299`，实际PR1687已合`ae3a2636`，compat372/plugin0.372.0、wire255。按#374说明重开原#219/#233交付实际修复，原六条验收不换分母，两票0/6（+0）行政关，父#374仍0/2（+0）开放。本轮不实机/部署/发行，未用WINDOW；旧native失败/作废预跑/OBSERVED/UNCOVERED均保留。

## 实际资源与原生关系

`tests/GunEffectResources.py`被动读取当前brave_resources_001/shared_auto_001/shared_auto_002，扫描PickupObjectDatabase824槽；实际Gun.light非空恰15：36、125、336、444、617–624、698、722、748。均Point Light、无cookie/flare、无阴影、renderMode2；444的intensity/range为3/3，其余约5.28/1.64，baseLightIntensity全部1。light物体组件为Transform/Light/ObjectHeightController，heightOffGround=-0.8，原Update把worldZ写成worldY+0.8。因此常亮不能用base1、深度不能直接复制prefab局部Z。

338真实TalkingGunModifier.roomsToRankUp=3、ChanceToGainFriendship=.5，talkPoint=(.875,1.3125,0)、world rotation原Update置identity。源码字段默认10不能代prefab3；首次主线资源checker猜10失败，实际JSON字段已是3，修期待后六项成立，旧失败文件保留。独立Archimedes从资源重读824/15及338六项均成立，未执行引擎。

主线另被动读取11份语言TextAsset中的三个MASKGUN_ROOMCLEAR键，各6条，共198条；唯一替换token为`%INSULT`，按同语种13/14条`#INSULT_NAME`穷举替换（无嵌套token）后最长UTF-8仍95B，当前46B消息头+36B envelope为177B，小于1200预算。只记录长度/键，不提交游戏文本；本地化实际查表/揭字/GPU仍未执行，不以此宣称像素通过。

## #219 真实枪灯

从本人CurrentGun/CurrentSecondaryGun实际Light采强度、颜色、启停、姿态及worldZ-worldY残差；帧末读取ObjectHeightController更新后的状态。0x2B State沿已有envelope、同slot/hand/revision传输，远端在最终枪根重建纯Light，不复制原生脚本。连续强度沿原快照间隔发送，身份/启停变化立即更新，终点后沿既有heartbeat重述，从未有灯不空包洪泛。

原Gun.ToggleRenderers只关枪mesh/outline/laser/chargeVFX，未切light.enabled。首稿remote灯错误乘最终gun renderer可见，主线发现后改只用真实Light状态；隐藏枪体不会额外灭灯。原充能singleModule、常亮、EndChargeIntensity均留源端原玩法，不在remote猜曲线。

作者最终167/0；独立167/0，BaseIntensity167/21、NoDepth167/16、NoHeartbeat163/1均编译0、指定行为失败、无异常。168→167只删`oldPrimary!=null`前提检查，未删产品行为。共享helper后补两条pending anchor实际判据，主线及最终独立均169/0；已完成且未受helper返回值影响的三个负控未重复。具体提取与模型见[夹具](../../tests/GunLightOffline.md)。

## #233 真实对白

在真实DoAmbientTalk调用范围内后钩ShowTextBox，获取已选中的原文、实际talkPoint、真实登记框Instance；只认当前主/副手338与实际本机owner。0x2D State携当前存在/登记、序号、实例、每拍重读的equipmentRevision、相对枪根位置和Show偏移。观察端用原TextBoxManager显示原文，duration=-1、空audioTag、instant=false；既有Instance只更新挂点，不重选文本/概率/四整数、不重建框。

原TextBoxLifespanCR先等揭字完再等duration，不能从Show时刻硬倒四秒；源Registered消失驱动原ClearTextBox缩退，实际Box消失/切枪/Drop/OnDisable/owner或Vitals缺失发空状态。原Gun renderer隐藏也不触OnDisable，故不因隐藏枪体额外停对白。没有新增SDK确认或可靠事件框架，短于采样间隔的完整出现/消失以及实际网络延迟相位仍未验。

独立Halley发现同一框在descriptor暂等时被Clear，恢复后重播揭字。修复`f54033bc`令共享helper在匹配gunId且drawReady时提供当前根，再报告descriptor就绪；Visual同root/同Instance保已有Point并继续处理位置/Registered，换root/Instance清旧，未ready不建新。不要加`visual.origin.equipmentRevision`门：该origin在创建时赋，正常副枪变化会推进总revision但复用主枪visual。Halley复核有限接受，未发现新增正常流程阻断。

作者340/0、NoCapture63/16、NoClear340/22、RestartBox340/12；独立旧候选340/0仅阶段，不代新修复。新主线345/0、RestartOnWait345/25。首该负控345/12虽然测到恢复重播，却没命中“等待期间保框”标签：fixture的Unity销毁对象等号使null与旧销毁point相等。已补point存活+ReferenceEquals，旧失败保。最终独立345/0，NoCapture63/16、NoClear345/23、RestartBox345/37、RestartOnWait345/25，均先编译成功再命中指定行为；生成物清。[提取与边界](../../tests/TalkingGunSources.md)。

## 共同范围

共享源代码接安装、World allow/shape、双向路由、TickGhosts最终枪更新后消费，以及slot/连接/会话/楼层退休。真实descriptor身份门由既有实现承接，helper只复用最终枪与当前描述，不改枪体/动画/双持/恢复合同。旧相邻fixture仅补新模块外围清理桩，原断言不改。

阶段GunLight组合630源/63PNG/18引用、0错48警，候选DLL/scratch清；最终两项组合633源/63PNG/18引用、0错48警。opcode238/238、policy235行/reasons0、Hello30/0；相邻Event41/0与Reconnect45/0，生成物全清。真实照明/字体像素、同tick误差、Steam、异地四端和全流程均未验。两票按规则行政关闭并注明源码已合入、实机未验，原0/6不变；父总表继续。
