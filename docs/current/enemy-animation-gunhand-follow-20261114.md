# #960 GunHand 手持续跟随挂点（2026-11-14）

父审查 #928；发现基线为 #939 合入后的 `667053d2`。

## 问题与最小实现

`decompiled/PlayerHandController.cs:53-64/88`：`LateUpdate` 每帧贴合 `attachPoint`，挂点存在且激活时写 `QuantizeVector(attachPoint.position, 16f)`，否则 `ToggleRenderers(false)` 并回 `m_cachedStartPosition`；两条分支末尾都 `sprite.UpdateZDepth()`。副本的手组件被冻结，`#939` 只在创建那一刻设了一次世界位置，此后枪转动、手不跟；且稳定显隐早退把它整个跳过。

最小实现只在本文件 `GunHandController` 那一路：
- `ReplicaGunHandStack` 记手 transform、挂点、初始 local 位置和这只手自己的 renderer（本体 + 描边）；
- `PrepareReplicaGunHands` 在绑定时按手分别截取 renderer 段，不重查 outline；
- `ApplyReplicaGunHandControllers` 每拍按原生两条分支跟随/复位/隐藏，末句补 `UpdateZDepth`；
- `TickReplicaStackBody` 把该调用提到稳定态早退之前（显隐不变、枪仍在转的帧必须继续跟随），并从 `ApplyReplicaWeaponStack` 移除，避免重复。

不改协议/版本、AIShooter、瞄准/开火、HealthHaver、对象生命周期；不新增 helper。普通 `AIShooter` 枪角度/翻转/挂点/枪高度仍不进 0x10 根快照（见“未覆盖”）。

## 实际检查

- 回归 runner 仍抽取真实 `ReplicaGunHandStack`/`PrepareReplicaGunHands`/`ApplyReplicaGunHandControllers` 编译；Unity 桩补齐 `Vector3`、`Mathf.Round`、`BraveUtility.QuantizeVector`、`Transform.position/localPosition`（父子联动）与 `tk2dSprite.UpdateZDepth` 计数。
- 修后 211 PASS / 0 FAIL，exit0；保留原 #939 判据（2 controller、4 组合、12 次 Apply、4 次 outline 查询、一次绑定查询）。
- 判别力：9 条 mutation 全部被捕获（未量化、被显隐变更门跳过、挂点失活仍画、误关其它手、不复位、用世界位置复位、跳过深度刷新、运行期不调用、移除整段跟随 = 修前语义）。
- 修前对照（只把跟随移回显隐门内）在顺序判据处 FAIL 退出；不动源码的 HEAD 旧文件因缺新字段无法编译，保留为“不可作为断言对照”。
- `git -c core.whitespace=cr-at-eol diff --check` exit0；默认配置会把文件既有 CRLF 行报成 trailing whitespace，属仓库 `* -text` 的既有约定，不改换行。
- 完整私有编译一次：482 源码、63 PNG、18 依赖，0 error，101 warnings（与 #939 同一基线）；产物未保留。
- diff 为 1 产品文件 + 2 测试文件修改、1 测试脚本新增；未提交他人 WIP。

## 证据边界

离线源码/桩测试，不是原生执行，不证明像素/材质/层级验收；`PlayerHandController.LateUpdate` 的 `OnlyUsesIdleInWeaponBox` 高度分支未复刻（`GunHandController` 那一路的 `m_ownerPlayer` 为 null，原生也不会进该分支）。未实机、未部署、未发行，未用 WINDOW。

### 今天改的是合同一致性，不是可见像素

客机上 `GunHandController`/`AIShooter` 的 `Update` 都在副本冻结段被禁用，没有任何代码写枪的 `m_attachTransform.localRotation`（`src/EtgMultiplayerEnemyVisuals.cs` 内无 `localRotation`/`Quaternion` 写入），所以枪与 `PrimaryHandAttachPoint` 相对控制器的位置目前是静止的；手节点又是 `controller.transform` 的子级，控制器/本体移动时手本来就会随父级移动。

因此本次补齐 `LateUpdate` 合同后，**不能声称产生了新的连续跟随画面**：能确定的是行为与原生两条分支一致（含挂点未激活时隐藏本手、两条分支后刷新深度），且这套每拍调用是将来把枪角度/枪高复制过来时的必要前置。真正的持续跟随要等枪旋转进入复制（普通 `AIShooter`/`GunHandController` 枪角度那一线，仍未做）。不把本票当像素或实机验收，也不据此声称 #369/#370 的挂点项完成。
