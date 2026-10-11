# 敌人原生存在状态与普通通关复测

## 已观测事实

第八轮证据：`build/real-play-20261005-111601-216`，p102，普通Mainline。
最终失败为主机在Meduzi房死亡：`Combat bot downed; survival not passed`。
没有女巫掉落、二层至三层或终局验收；全部76项仍开放。

- A/realplay.log:2345至2348：Gungeon_Brent_Hub_02的key39、40存活且gone=False，
  血量33.6963043／16.5457325。
- B/realplay.log:2177至2180：同两个网络key和匹配位置，收到hittable=True、
  visible=True及持续姿态，但原生gone=True，血量39且非死亡，故测试目标被排除。
- A/realplay.log:4012与B/realplay.log:3958还记录Meduzi相反方向：
  主机gone=True，客机收到hittable=False但原生gone=False。
- 原生GameActor.IsValid也排除IsGone，不只是测试过滤器。
  AIActor.Start可设置IsGone，正常AI更新会恢复；客机冻结AI后不能依赖该更新。
- 客机枪520由250弹降至0、主机使用枪208的事实保留，
  尚未证明具体耗弹机制或将死亡归因于武器；不从普通弹丸计数推断Beam停止伤害。

## 候选实现

协议103新增独立标志32，定义掩码63。主机编码原生IsGone；
解码、晚生成排队、生成采用与当前实例均携带该字段。
客机在收到当前楼层有效样本后应用，逐帧修复原生延迟初始化的覆盖。
不依据hittable取反，因为碰撞体关闭或不可碰撞并不唯一表示IsGone。
不更改生命、伤害、权威死亡或原生AI推进；没有样本时不改原生状态。

产品SHA256：
`87CBCCFC51BB0485BACAAF557AB2CE47E7D183A7CA4739B8474A4B534A70A50F`。
正式插件未部署，仍为
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`。

## 离线与原生编译

- `build/enemy-presence-20261005-113333-985`：
  实际编码段、完整接收方法、状态类型、晚生成采用与应用方法，
  216项／14变异；覆盖独立位、乱序、重复、回绕、墓碑、未知位、
  主客机／楼层／无样本边界及原生Start后状态再次覆盖。
- `build/room-admission-20261005-113417-797`：276项／50变异。
- `build/boss-walls-20261005-113417-835`：40项／14变异。
- `build/pressure-door-wire-20261005-113602-819`：1834项；
  `build/pressure-door-state-None-20261005-113603-055`：193项；
  `build/environment-terminal-replay-20261005-113603-271`：41项。
- BuildOnly通过，未部署；上述均不是Unity实机执行。

## 测试武器连续性

保留原先授权的初始生命／原生枪338增强，仅在每层台座展示、领取收据、
准确库存及3秒留存检查全部完成后，选择库存中唯一的已有测试枪。
使用当前绑定的GunDownAction按下／释放，原生控制器自行切枪。
核验存档世界、玩家、生命、输入锁、封房、库存锁与确切枪实例，
拒绝缺失、重复、属性不符；有界重试，finally释放按键。
不直接设置CurrentGun，不额外授予、补弹、强制装填或改变战斗伤害。

`build/fullrun-gun-selection-20261005-114133-244`：31项／7变异；
`build/fullrun-pedestals-20261005-113924-599`：47项／15变异。
首次原生编译拦住误写的HasInputOverride，修正为项目现用IsInputOverridden；
失败保留于`build/real-play-20261005-113924-437`。
修正后普通入口编译通过：
`build/real-play-20261005-114133-361`，launched=0、76项UNCOVERED，
帧率、网络与CPU均未采集，不能作为玩法或性能通过。

## 统一实机配置

下一轮普通Mainline FullRun，seed892748981，原首轮启动前主机存档、新客机，
主显示器、整房镜头、原生过场、默认D3D11及线程、
GenerationTrace／PerfCounters和窗口截图。不代替Abbey隐藏路线或Boss专项。
共同复测此前环境、台座、Boss、加载候选及本轮状态／测试修正，
不将主机生存、清房或跨层的变化归因单一修改；逐项保留失败和未覆盖。
