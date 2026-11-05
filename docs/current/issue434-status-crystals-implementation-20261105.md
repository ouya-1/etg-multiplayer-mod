# #434 / PR435：状态动态晶体实际实现候选

## 范围与状态

隔离工作树 `etgm-434-audit`，分支 `audit/434-status-crystals`，起点 `77797cae`；真实产品与公共接线补在原PR435，不改主树。候选协议162、插件版本0.162.0。只处理主机上存活普通敌人的 Freeze / Cheese 动态晶体集合、原生选中的资源和最终姿态、挂接、自然脱落及实例消失。Boss、尸体/死亡附属物、Goop、伤害、冻结玩法和碎裂音效不扩入本票。

旧版本的「3正控＋4红例、产品0改动」结论保留在 Git 历史。本轮真实代码、公共接线和私有全构建已完成，S1–S3经源测试与独立静态复核验收：当前进度：已勾 3/5（本轮 +3）。PR保持open/unmerged，未上线，R1/R2仍未验收。

## 产品闭环

- `EtgMultiplayerStatusCrystals.cs` 只在两种原生 `EffectTick` 的四参数 `SpawnManager.SpawnVFX` 调用点换成观察包装：原 prefab、位置、旋转和 ignoresPools 原封不动交给原生方法，随后登记原对象；不接管随机、不拦原生出生。资源 index 用实际选中的 prefab 引用在 Cold45 / Elimentaler 三种资源中定位，不按对象名或状态重抽。
- 原 `EffectTick` 执行完后，从同一个 `RuntimeGameActorEffectData.vfxObjects` 取实例，并按真实 `actor.IsFrozen` / `actor.IsCheezen` 发布。位置/旋转取原生已完成径向摆放后的局部变换，记录敌人 id、晶体 floor 级实例 id、kind、资源 index、spriteId、颜色、可见性、高度、比例及 transform / renderer 挂接。积量未满不产生产品记录；两类、同资源多个实例互不替换。
- `DestroyCrystals` postfix 在原生完成父节点转移、`DebrisObject.Trigger` 和 `vfxObjects.Clear()` 后读同一批已登记对象。脱落后仍追踪原对象，发世界位置/旋转、真实贴片和高度，直至原对象消失；掉坑或敌人退场不抹去已经变成 debris 的对象。未脱落而实体退出则给 `Gone`，不销毁或修改主机对象。
- 客机按资源 index `Instantiate` 自己的游戏 prefab，只保留绘图 sprite，禁用并移除 animator / MinorBreakable 等行为，不留下可被其他游戏逻辑调用的易碎物组件。`Attached` 挂正确敌人的 transform 和 renderer；`Debris` 将同一绘图对象移到 `SpawnManager.Instance.VFX`，继续应用主机实际运动样本，包括原生落地时改变的 SortingOrder / layer；`Gone` 解挂并销毁该绘图对象。客机不 `ApplyEffect`、不 `DebrisObject.Trigger`、不跑本地随机/物理/Goop，且不借用死亡族模块。
- 重复/旧序号不重造、不回滚；实体定义尚未到时只留该实例的最新 typed 记录，下一拍建立挂接。`Gone` 水位保到楼层结束，旧出生不能复活已终止实例；每0.05秒重播当前实物状态，支持后加入取得仍存在的集合。楼层/会话统一清理只销毁客机绘图，主机清观察账不动原生对象。

自然脱落不是立即 `Destroy`，也不是客机重新模拟一遍随机力：最低闭环忠实复制主机 debris 的可见姿态与最终消失。落地碎裂音效/额外碎片仍按原票边界另记；这个源码候选不宣称帧差、像素或原生副作用已经验收。

## 0xDE 合同

`StatusCrystalsWire.Message=0xDE`，本轮读取主仓和 `origin/main` 未发现冲突；本树 `WireProtocol.Revision` 已改为候选协议 **162**。

8字节头：`magic:u32 / opcode:u8 / count:u8 / reserved:u8 / revision:u8`。每条74字节，最多15条（1164内层预算；8+74×15=1118）。记录偏移：

| offset | 字段 |
|---:|---|
| 0 | enemyId u16，0合法 |
| 2 / 3 | kind u8：1 Freeze、2 Cheese / resource u8：三种真实定义 index |
| 4 / 8 | instance u32 / sequence u32 |
| 12 / 13 | phase u8：1 Attached、2 Debris、3 Gone / flags u8 |
| 14 / 16 | spriteId u16 / hostFrame u32 |
| 20 | position f32×3：Attached为local，Debris为world |
| 32 | rotation quaternion f32×4：Attached为local，Debris为world |
| 48 / 60 | scale f32×3 / HeightOffGround f32 |
| 64 | RGBA u8×4 |
| 68 / 72 | sortingLayerId i32 / SortingOrder i16 |

flags：`1 Visible / 2 FlipX / 4 FlipY / 8 RendererAttached / 16 Perpendicular / 32 ActiveSelf`。实例集合由逐条出生和终态组成，不设置人数/晶体数量截断。

网络包在公共 `IsCompletePacket` 的 `StatusCrystalsWire.Validate(data, ProtocolRevision)` 单次校验形状/枚举/数值；handler 只 `Read` 成 typed 记录。真实资源 sprite 范围在接收资源边界核一次。内部 build/read/apply 不重复 packet 校验，没有 SHA、身份回执、额外容错框架或 try/catch。

## 已完成公共接线

以下接线已经落在本候选树；锚点按方法/邻接语句，不依赖其他会话可能移动的行号。

1. `EtgMultiplayerMod.cs` 的 Harmony 安装区，邻接 `InstallEnemyVfxHooks(h)`：调用 `InstallStatusCrystalHooks(h);`，用已有安装错误报告口径；不新增模块自己的 catch。
2. `Update()` 中 `TickEnemyStatus(dt);` 后，在 host/client 每帧公共路径调用 **一次** `TickStatusCrystals(dt);`。不要再在 `TickEnemySync` 内各加一处，避免双采样/双发。
3. `ProcessPacket` 的具名VFX/状态分发邻接：`else if (type == StatusCrystalsWire.Message) { if (IsClient) HandleStatusCrystals(data); }`。只允许主机世界下行，仍经过现有 envelope sender/session/floor 边界。
4. `IsCompletePacket` 的 switch：`case StatusCrystalsWire.Message: return StatusCrystalsWire.Validate(data, ProtocolRevision);`。handler 不再二次 Validate。
5. `EtgMultiplayerWorld.cs` 的 `IsWorldPayload` 白名单添加 `|| type == StatusCrystalsWire.Message`。沿用默认 **Floor** scope，不加 Run/Control scope 记录。
6. `EtgMultiplayerTransportPolicy.cs` 表添加 `Row(0xDE, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgStatusCrystals")`。出生/脱落/终点用同一可靠通道，现态重播沿这条线；不复用8B颜色或死亡族opcode。
7. `ClearEnemies()` 在 `enemyStates.Clear()` 前调用 `ClearStatusCrystals();`，它就是楼层/会话生命周期出口；无需逐尸体/每效果再加专属清理钩。共享协议版本由主线程统一改162，插件版本同步按统一候选处理。

集成源文件只需新增两个 `.cs`；现役构建枚举 src，不需要另加 csproj 包含项。资源从本端游戏 PickupObjectDatabase 只读解析，不提交/安装游戏资源。

独立审查另发现漏收Gone后的同层重连残留。最小修正在现役Session的 `sessionChanged || bindingChanged` 边界清旧客机绘图与记录，由周期实物快照重建当前集合；不新增历史Gone账本或备用协议。相应丢终态/重建回归及独立静态复核通过。

## 实际验证

最终定向离线输出：`%TEMP%/etgm434-reconnect-tests-116c5575f663490baff1d6491c146663/result.json`。

- `tests/test_status_crystals_product.ps1 -OutputDirectory <fresh TEMP>`：完整两份产品源＋现有真实Protocol/ReliableStream，使用stand-ins运行，**60检查/0失败**。覆盖门限、原资源/姿态、多实例/分包、两类共存、挂接、旧帧/定义晚到、脱落排序、掉坑/实体退出、终态、断发与楼层清理，新增重连清旧集合/仅重建活物。不是复制产品函数到测试里。
- 同一入口只编译这两份产品源＋已有Protocol/ReliableStream＋plugin集成签名桩，绑定真实 `Assembly-CSharp / firstpass / UnityEngine / 0Harmony`：**exit0，0错误**，4条 warning 只来自编译桩的未赋值字段；DLL未加载执行。不冒充全量PR417构建。
- Mono.Cecil **只读**当前游戏 IL：两种 `EffectTick` 各恰好一个四参SpawnVFX，参数是GameActor/RuntimeGameActorEffectData；两种DestroyCrystals均原生Trigger在Clear之前，**4检查通过**。未调用游戏、Unity、Wwise方法体。
- `python -I -B -X utf8 tests/test_status_crystals_static.py`：**7/7，0failure/0error**；保留三条既有通道正控，新增四条产品路由静态核。旧红例结果不改写，源文本测试不替代行为/原生验收。
- `git diff --check` 通过。根/`src`/`tests`/`docs` AGENTS核过，无更深规则文件。
- 额外 UnityPy只读核 six prefab：Freeze三资源带默认disabled MinorBreakable，Cheese三资源没有；都带sprite/animator、比例1，默认动画Once、5fps、3–5帧，全在同一原生sprite collection。这支持直接同步真实spriteId，不需要新资源表/本地动画随机。未导出、修改或提交资源。

首两次定向编译因新测试入口缺System.Core/System引用而失败，仅改专属测试脚本，旧输出保留；扩展掉坑回归曾因夹具人为推进接收seq导致一例失败，已改成客户端Tick恢复而非伪造主机序号并重跑，旧FAIL不洗成PASS。最终结果只指上述新目录。

## 未验与交接

R1 Cold45自然积冻 / R2 Elimentaler自然奶酪、双端实际集合/可见性/脱落、时间门限和像素 **均未验**。不启动游戏、不部署、不停止任何进程、不合并/推main。未用WINDOW，没有N/T采样依据，不倒填旧窗口。

最终修正后 **PR417** PlanOnly及私有全编译391源、0错误、73警告，结果 `%TEMP%/etgm434-review-final-build-d2cda8e0e7cc4797b5274bf74d54c0d3/result.json`。工具自清scratch/DLL；只保轻量结果、活跃候选和必要输入。旧TEMP拒绝不重试，local旧SHA门保持BLOCKED，不以worktree remove绕过。

收尾实际：指定integrated-tests/reconnect-tests临时API DLL/EXE已核绝对路径、祖先/后代无重解析、所有者与无活跃消费者；删除命令在CreateProcess前被策略拒绝，未执行。生成副本受阻保留，result/log作最小证据；不改入口重试，也不改变静态3/5或原生未验结论。
