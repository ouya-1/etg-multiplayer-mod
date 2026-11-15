# #1078 charge muzzle override 夹具

实现基线 `3333de2a`。产品提交 `921b35ca`，后续 `1c76cccf` 恢复原 pose hash 合同：整个 weapon footer 不参与同 seq 修订判定。集成版本由 lead 管理；本夹具不读取 compat 值作为通过条件。

## 入口与实际抽取

现役 `test_gun_vfx_batch.ps1 -Suite ChargeMuzzle`，默认真基线 `3333de2a`。需 `-OutputDirectory` 指定全新 TEMP 子目录、`-NativeSourceDirectory` 指向只读 decompiled 目录，Harmony 依赖来自 `-CoreDirectory`。与 Batch / ReloadSceneDedupe 共用抽取、编译、结果与清理流程，不执行旧 hash runner。

- 原生 `Gun.HandleEndGunShoot(ProjectileVolleyData)`、`HandleSpecificEndGunShoot`、`HandleShootEffects`、`ProjectileModule.GetChargeProjectile` 原方法只提取到 TEMP；另提取原 `ShootStyle`、`ChargeProjectileProperties` 与三个属性 getter。End 内原字符串插值不改写，新 suite 用 Roslyn C#7.2、显式 .NET Framework mscorlib/System/System.Core/Harmony 引用生成 CLR exe；旧 Batch/Dedupe 沿用 csc。真实选择覆盖 final / critical 后 charge override 优先；输入与 runtime chargeTime 由模型设置，非原生输入时序。
- 真实 `InstallGunPresentationHooks` 内 pool postfix 安装 try 块，真实 Harmony 安装到 CLR pool 方法；测试不直接调用捕获 postfix。pool 方法保原参数类型与禁止内联；四个运行库在 TEMP 使用，退出后清理。
- 真实 `CaptureGunPoolCall`、分类、运行时 pool 引用查找、DB canonical `TryGunShotModule`、完整配置匹配、queue/drain、replay/fire/reload 与原 pose gate。新增方法在旧基线缺失时不注入假实现。
- footer 使用实际 writer 的 drain、地址/phase/op/flags 写语句和实际 reader 的对应读语句；不是完整 `WriteWeaponFooter` / `IngestWeaponFooter`。完整 footer 回归由 DualWield/Presentation 的现有抽取覆盖。
- 完整 `RoomFootprintWire`、实际 `PayloadHash` / `PosePayloadHash`。地址只改且 seq 不变应被 gate 拒绝；新 accepted seq 可让相同 op/flags 的另一地址参与 fire token。

## 固定检查与真基线

47 项，runner 固定名称全集及真基线精确失败集合；任何编译失败、异常、缺检查不算预期负控。独立r2已执行 candidate 47/0，真3333基线38 fail / 9 pass、零ERROR；r1缺System using的编译失败另保。编译Roslyn.Emit成功，warnings28/29、零hidden，test0/1、runner0；资源/实际方法边界保持。

基线预期失败分两类，不以断言数冒充机制数：

- 布局新增合同：`muzzle-pose-layout-91`、`muzzle-footprint-offset-74`、`muzzle-hash-excludes-new-address`、`muzzle-address-only-same-seq-rejected`。旧布局 70..73 本属 room footprint，因此后二项是旧布局差异，不是要求旧 hash 改为接纳或排除其旧 room 字段。
- 其余 34 项是捕获分类、地址传递/解析、源枪候选、重放/防回采、批次/去重、配置差异拒绝的指定断言。配置 15 项通过真实捕获→映射→drain，修改模型输入，不复制产品比较算法。outer groups null/empty 改 DB 一侧，保证 runtime capture 自身合法可达。

9 个对照为副手 offset56、原生 charge 优先、重复 draw 不再播、整个当前 footer 不入 hash、room 仍入 hash、footprint 精确长度，以及274的原生属性48、不足阈值无事件、End第二模块effects可达。完整失败名与检查名在 runner 中固定。

274独立场景按已核资源设 `rawVolley[0] SemiAutomatic / [1] Charged`、阈值1.5、UsedProperties48（不含UsesVfx），运行真实 volley End→specific End→HandleShootEffects→pool hook→footer字段→replay，指定地址 `(274,1,0)`。1.49反控不触发，1.5触发仅第二模块；End使用模型时钟DeltaTime=0固定已累积时间，发射/扣弹/冷却/动画/音频/beam端点均桩。其余单模块模型是映射对照，不能泛称274完整触发。

## 模型与边界

Gun/模块状态、DB、VFX 资源、Unity transforms、pool spawn、lease lookup/anchor 端点为 CLR 模型。274 资源形状按已独核单 group All 设置；不是读 Unity bundle 的实际资源测试。仅所列原生方法/属性真实运行于模型，其他原生行为不宣称已验。多 group RandomGroups / SequentialGroups 的选组一致性、完整 descriptor/secondary、GunChild Planet 残余、实机像素、GC/FPS 不在此验收。

原 Batch73 / Dedupe28 断言保持；共享模型补真实 resolver 所需模块/池类型，runner 读取实际 resolver。LifeOrb 抽取补 override 常量/队列字段；Presentation / DualWield 补新 footer 字段，DualWield 继续锁副手56并跟随实际 footer 长度。Mimic 的 footer 合同改42；RoomAdmission 改91及对应硬偏移，检查数不减少。Room/HasPos 的 Ingest 桩仍仅为原接纳边界，不作 override 重放证据。

独立新输入执行：ChargeMuzzle及真基线；Batch73/0、Dedupe28/0、DualWield25/0及真基线9指定失败、Presentation104/0、LifeOrb10/0均完成；未重跑OldRelease。Mimic/Room布局适配仅独立静核，不调用历史hash runner。已结束历史结果不改写，详细日志/清理见本轮证据台账。

清理只处理本 runner 新建 TEMP 目录内登记的源码、exe、依赖 DLL；查祖先重解析点、owner、活动消费者与每个文件所在目录后原生 PowerShell Remove-Item，不递归，不碰游戏资源/插件/存档/worktree。保编译/用例日志与 result。未使用 WINDOW。

## 仲裁独立差量

`test_gun_vfx_batch.ps1 -ArbitrationDelta` 自动选择 ChargeMuzzle 的实际方法抽取，只使用新增 `ChargeMuzzleArbitrationTests` 入口运行当前候选的3项固定检查，无旧baseline；若传非空 BaselineRevision 会在创建输出目录前拒绝。NativeSourceDirectory / CoreDirectory / OutputDirectory 参数沿用原入口。原47项源码与检查集合不变，不调用原 Main，不重跑 r2；本差量尚未执行。

- `muzzle-arbitration-four-captures-then-scene`：同一枪使用274双模块模型，实际 HandleShootEffects→Harmony capture 独立调用4次，地址均 `(274,1,0)`；合成 scene pending3。首footer明确4发，地址正确，pending保留；真实接收/重放不调度scene。下一非fire footer清地址并输出两scene位，实际scene分派各调度一次；重复draw不增加。4次捕获不称为一次原生burst；scene计数只表示进入模型协程，不表示生成或销毁实际物体。
- `muzzle-arbitration-release-before-override` / `muzzle-arbitration-release-after-override`：参数化两种排队顺序，在同一持枪上以实际 QueueGunVfxEvent 注入release，override仍从实际capture进入。首样本仅1发override，低于容量4，release仍留队，不能由容量满掩盖仲裁错误；下一非fire样本只有release位、地址0、队列空。

scene pending和release是合成组合输入，不声称274原资源同时带这些能力。release组只核实际 Drain/footer，不调用接收重放，不以空桩 ReplayRemoteLifeOrb 声称release消费或dig零消费；消费者证据仍属既有真实LifeOrb套。共享抽取、CLR模型、清理边界同原入口。未编译、未执行原47或本差量；r1编译失败及r2既有记录保留。
