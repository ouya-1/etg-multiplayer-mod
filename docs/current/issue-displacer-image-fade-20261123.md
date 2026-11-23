# Displacer 镜像伤害淡化

基线 `origin/main` `a101ab4f`（compat335/wire255）。关联完整目标 #4、复合表现组 #13、附属动画总表 #369；#167 只验 Displacer 的子动画与挂点，不重复其范围。

## 范围与静态依据

只同步 DisplacerBeast 真身与原生 `DisplaceBehavior.SpawnImage()` 独立生成的镜像各自的受击淡化。房间敌人注册钩子会分别给真身和镜像分配 `EnemyState`，两者继续使用现有 0x10 身体/位置同步；本项扩展 0xD4 形态通道，逐实体发送实际材质 fade、影子 alpha、override-material 及轮廓状态。客机仅镜像渲染，不运行第二套行为或战斗逻辑。

本机只读资源 `DisplacerBeast` GUID `45192ff6d6cb43ed8f1a874ab6bef316` 将 `DisplaceBehavior` 配置在 `BehaviorSpeculator.AttackBehaviors`，Probability=1.0。Wiki 落地函数图列出 `DisplaceBehavior::Update/ContinuousUpdate`、`DisplacedImageController::SetHost/Update/OnEitherDamaged/OnFadeChange`。原生 `Fade` 按真身或镜像受伤共享；真身 shader 值为 `1-Fade`，镜像 shader 值为 `Clamp(Fade,0,0.85)`，两者影子 alpha 分别为 `Fade`/`1-Fade`，故镜像材质钳制不等于影子钳制。`OnImagePreDeath` 将镜像 fade/影子复位后由原生死亡 clip 推进影子淡出；宿主死亡会解除控制器关联。现有 0x10 不承载这些表现值，0xD4 没有 Displacer 适配器。

## 验收

- [x] 主机真身与镜像逐实体的材质 fade、独立影子 alpha、override-material 和轮廓采样/量化通过绑定生产方法的离线回归；含 ID 0、未生成镜像及非 Displacer 负控。
- [x] 客机对两具实体分别应用采样状态；覆盖镜像 0.85 材质 clamp、影子 alpha 差异、宿主清除及死亡终态、新状态/刷新、旧序号拒收，绑定生产接收路径通过回归且完整产品编译通过。

## 本轮结果

当前分支产品源已实现：0xD4记录仍8B，传fade/材质覆盖/轮廓/image身份及shadowAlpha；死亡描述符复用现有flags位传镜像身份，0x11终端bit3兜底；Erase钩子在原生销毁前缓存角色，并随TTL与楼层生命周期清理。compat336 / version0.336.0、wire byte255。收发173/0、wire94/0、快照刷新36/0（8变异检出）、Keybullet Fade133/0、死亡时序103/0、生命周期141/0、corpse timeline165/0、终端回放227/0、Erase钩子/终态172/0、伙伴移除312/0（22变异检出）、Boss子件退休454/0（11变异检出）、兼容37/0、角标42/0。BuildOnly 551源码/63 PNG/18引用，0错101警。

上述为静态源码、CLR离线夹具及编译证据，不含Unity材质像素或运行端点观察。未运行游戏/Steam/实机，未用WINDOW。上轮TEMP清理被保护策略拒绝；本轮不重试、不换方法绕过，保留的 `etgm-issue1406-*` TEMP结果用于记录夹具输出。BuildOnly已清其编译中间物；专用离线夹具目录仍保留结果/负控记录，companion runner输出保留以供回看，无游戏/测试进程占用。

本项不创建或运行客机AI；不改变敌人/镜像血量、碰撞、弹幕、0x10身体轨迹或#167子动画判据。PR#1407已合入，v0.336.0测试版（Release15/tag`v0.336.0`）已发；实机未验，完整敌人同步审查继续。

当前进度：已勾 2/2（本轮 +2）
