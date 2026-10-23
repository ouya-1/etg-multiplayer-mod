# 枪龙 High Dragun 表现夹具（#92，tests-only）

票面测试 ID：`boss-presentation/dragun-normal` ｜ instance：`boss-presentation-dragun`
驱动：`tests/RealPlayBossPresentationDragun.cs` ｜ wrapper：`tests/test_boss_presentation_dragun_native.ps1`
离线复算：`tests/analyze_dragun_receipts.py`（`--self-test` 正负控在本目录 `golden/`）

## 判据来源（只读核对，不入库）

| 阶段 | 原生来源 | 产品通道 |
| --- | --- | --- |
| N1 入场 | `decompiled/DraGunIntroDoer.cs:44-120`；入口 `decompiled/GenericIntroDoer.cs:532-638`（`m_room` 只由 `:512-516` ConfigureOnPlacement 绑定） | 0xBB `src/EtgMultiplayerDragunIntroWire.cs:10`（Capture:52-108 / Sampler:33-109 / Resources:27-45 / Visual:48-155 / Transport:33-178）；0x70 `src/EtgMultiplayerBosses.cs:194-236/:521-561`；0xAD `src/EtgMultiplayerBossChildren.cs:59-71` |
| N2 战斗 | `decompiled/DraGunController.cs:178-264/:322-405/:526-551` | 0x70 同左；0xAD 全子精灵+裂纹材质 `:281-344/:492-577` |
| N3 濒死 | `decompiled/DraGunController.cs:204-472`；`decompiled/DraGunNearDeathBehavior.cs:67-149`；`decompiled/DragunCracktonMap.cs:36-98` | 0xAD 材质字段 `_CharAmount/_CrackAmount/_CrackBaseColor/_CracksTex`（`src/EtgMultiplayerBossChildren.cs:332-344`） |
| N4 死亡 | `decompiled/DraGunDeathController.cs:24-181` | DV 流式死亡：`src/EtgMultiplayerWorld.cs:906` → `src/EtgMultiplayerMod.cs:3787` → `src/EtgMultiplayerBossChildren.cs:79-114`；客机 0xAF `src/EtgMultiplayerBossDeathViewWire.cs:7-30` / `src/EtgMultiplayerBossDeathView.cs:22-145` |
| N5 退场 | `decompiled/DraGunDeathController.cs:121-130`；`decompiled/DraGunRoomPlaceable.cs:95-101` | 环境态 kind=7 `src/EtgMultiplayerDragunBridge.cs:10-79` |

## 收据契约

- 每端每 launch 一份 `dragun-evidence.json`（见 `receipt.schema.json`）＋每 case 一份 `receipts/receipt-<case>.json`。
- runner 的端目录是 `<launch>/A`、`<launch>/B`（没有 `native/` 一层）；analyzer 同时接受 `<launch>/native/<peer>` 旧布局。
- `cases.json` 列出每 case 的 A/B cells 与判据；analyzer 从 cells **独立重算**，不照抄驱动 conclusions。
- `measurement` 必须等于 argv 的 `-etgm-projectile-observation`（大小写不敏感；驱动发布 `Motion`/`Performance` 规范拼写）；缺 `-cin` 转发时一律 INVALID（#84 教训）。
- 客户端 replica 由产品 `Instantiate(real prefab)` 得到，靠 `DraGunIntroDoer`/`DraGunController`/Dragun sprite collection 识别；权威端必须等两端都进 ready barrier 后再 spawn，否则一次性的 spawn 广播会在客户端加载完成前丢失（window w1 的 `enemyStates=0` 成因）。

## 未覆盖（原样发布，不折进通过）

- `UNCOVERED(product-gap:client-boss-intro-gull-only)`：`src/EtgMultiplayerBosses.cs:199-233/:588/:791`。
- `UNCOVERED(fixture:dragun-death-bridge-not-simulated)`：冻结 arena 原生没有 `DraGunRoomPlaceable`，而入场与死亡协程都按 `[0]` 索引它（`decompiled/DraGunIntroDoer.cs:70`、`decompiled/DraGunDeathController.cs:121`）。夹具**只补**一个原生 `DraGunRoomPlaceable` 组件（不克隆 prefab、不复制任何视觉字段、不加 `MovingPlatform` 子物体），并用夹具自己的房间调用 `ConfigureOnPlacement`：入场 `RunEmbers`/死亡 `DraGunKilled` 因此可达并断言；`ExtendDeathBridge` 仍需要 `MovingPlatform` 子物体（`decompiled/DraGunRoomPlaceable.cs:95-101`），所以桥延伸、kind=7 复放与实体退休流**仍然不可达**，只声明不判。
- `UNCOVERED(near-death-phase-not-a-wire)`、`UNCOVERED(native-audio)`、`UNCOVERED(lighting-and-screenshake)`、`UNCOVERED(arena-trigger-route)`、`UNCOVERED(performance-axis-not-required-by-ticket)`、`UNCOVERED(steam-four-peer)`。

## 离线门

```
python tests/analyze_dragun_receipts.py --self-test
pwsh -NoProfile -File tests/test_boss_presentation_dragun_native.ps1 -ProductPath <candidate>\EtgMultiplayerMod.dll -Out build/lane-92-a1/compile-1 -CompileOnly
pwsh -NoProfile -File tests/test_boss_presentation_dragun_native.ps1 -ProductPath <candidate>\EtgMultiplayerMod.dll -ValidateOnly   # scratch 目录，不建目标 out
```
