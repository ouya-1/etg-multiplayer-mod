# Boss 表现票归并表（2026-10-27）

输入：`local/_research/{81,83,84,87,91,93,94,95,96,97,98,99,100,101,102,103,104,105,106,107,108,109,110,111,112,113,115,116,117,118,119,120,121}.md`
（33 份，逐票读 `decompiled/` + `src/`，每个结论带行号；#85 已于同日收口，不在表内）。

**这不是验收结论。** 归并只回答「哪些缺口是同一套机制」，不降低任何票的验收标准。

## 1. 归并结果：9 条共享机制覆盖 33 张票

| ID | 共享机制 | 票数 | 涉及票 | 合并后是几次改动 |
| --- | --- | --- | --- | --- |
| **M1** | 手动死亡白名单 `HasManualDeathShow` | 21 | 87 91 94 96 97 98 99 100 101 102 103 106 107 108 109 110 111 112 113 117 121 | ~~1 次~~ **已更正**：逐控制器审查后 `safe`=0，见 `m1-death-admission-20261027.md`。必须逐 Boss 专用重放，不是一次扩名单 |
| **M2** | 0xAD 子件白名单 | 22 | 84 87 93 97 98 99 100 101 103 105 106 107 108 109 110 111 112 113 116 117 120 121 | **1 次**（白名单 + 采样规则） |
| **M3** | 0x70 BossFrame 准入与字段 | 26 | 87 91 93 94 96 97 98 99 100 101 102 103 105 106 107 108 109 110 111 112 113 117 118 119 120 121 | **1 次协议扩展**（104 B 已满，需升 revision） |
| **M5** | 镜头/震屏无承载字段 | 23 | 91 93 94 95 96 97 98 99 100 101 102 103 105 106 108 109 110 112 113 115 117 118 121 | 与 M3 同一次扩展 |
| **M6** | 音频 callsite / 脚本直发 | 16 | 96 97 98 100 101 102 103 105 106 107 108 111 112 117 120 121 | **不在本次范围，转 #334** |
| **M7** | 非 AIActor / 场景字段 | 9 | 96 98 99 103 106 107 111 115 119 | **1 次**（新增实体通道） |
| **M8** | 存档进度写入隔离 | 5 | 99 109 111 112 115 | **1 次**（Gunon 式模式，已有模板） |
| **M9** | Goop 通道 | 6 | 84 91 109 117 118 119 | **1 次**（`TimedAddGoopRect` 等未挂点原语） |
| **M4** | 通用反射重放的副作用 | 2 | 98 102 | **1 次**（专用分支化） |

**M4 只有 2 票，但它是最高风险的一条** —— 见 §3。

## 2. 真正的独立缺口（不合并）

每张 Boss 自己的死亡导演、自己的 prefab 结构。这些按票分别实现、分别验收：

- **#93 Advanced Dragun**：金化换体的 3 秒 UI/镜头/输入接管、`DragunCracktonMap.ConvertToGold()` 的 3.83 秒裂纹反向过渡、Unity 传统 `Animation` 驱动的臂/手
- **#96 Punchout**：整条通路挂在 `BraveBehaviour` 而非 `AIActor`，进不了 Boss 通道
- **#101 Door Lord**：真实门 `Renderer` 隐藏/复原 + phantom blocker
- **#103 Blockner**：随从待命/唤起相位
- **#105 Fusebomb**：`TrapSpawnerController` 入场长 4 地刺、死亡同灭（票面全篇未提）
- **#110 BossFinalGuide**：Boss 主题下落曲线（1 秒 +14→0，`Quantize(0.0625f)`）
- **#120 Rage Dragun**：`LocalTimeScale` 1.25/1.5/1.7 的**每帧**值

## 3. 必须先做的两条（否则合并会引入新 bug）

### 3.1 M4 —— 通用反射重放会执行 Boss 自己的导演

`src/EtgMultiplayerBossDeath.cs:126-158` 按方法名反射调 `OnBossDeath`/`OnDeath`/`StartDeathSequence`。
这在多数 Boss 上没问题，但有两票明确证明它会**篡改本端状态**：

| 票 | 后果 | 出处 |
| --- | --- | --- |
| #102 Helicopter | `HandleBigExplosionsCR` 末尾 `Dungeon.StartCoroutine(HandleFlightPitfall())` 对**本机** `AllPlayers` 设 `LevelToLoadOnPitfall = "tt_forge"` | `decompiled/HelicopterDeathController.cs:106-` |
| #98 Megalich | `MegalichDeathController.OnBossDeath` 内的 P2→P3 导演会改客机玩家位置与相机 | `local/_research/98.md` N98-g |

⇒ **M1 扩名单之前必须先把 M4 修好**，否则每加一个 Boss 就多一个"客机被搬走"的风险。

**2026-10-27 追加更正**：M4 已在 `bfe04f3c` 落地。随后对 14 个候选控制器的完整协程体审查
（见 `m1-death-admission-20261027.md`）推翻了 M1 的「1 次」估计：
`safe` = 0（没有任何候选可以直接走通用反射），`needs-special-replay` = 4，`unsafe` = 6，
4 个 agent 失败未审查。真实工作量是**逐 Boss 专用重放分支**，不是一次名单扩展。
另外发现 `OnBossDeath` 返回 void、协程内部自启 ⇒ 通用反射拿不到 IEnumerator，
看门狗根本管不住那条协程，这比副作用更基础。
已有正确范式：`ReplayMeduziDeathShow` / `ReplayGunonDeathShow`（专用分支，只重放表现段）。

### 3.2 M3 —— 0x70 已满 104 B

`src/EtgMultiplayerBosses.cs:421-449` 的帧结构已经满了。26 张票都要求往这里加字段
（时标、震屏、镜头锁、同伴 actor id、根位置…）。这不是"加几个字节"，是**一次协议 revision 升级**，
且必须一次性把 26 张票的字段一起设计，否则会陷入连升 26 次 revision。

## 4. 票面纠错汇总（调研直接推翻了 8 处票面前提）

| 票 | 票面说法 | 反证 |
| --- | --- | --- |
| #105 | 「Fuselier」 | 实为 **Fusebomb**（guid `39de9bd6…`）；且 `bossHealthBar=6(SubbossBar)` 使 `HasHealthBar=false`，0x70 准入直接挡掉 |
| #111 | 「Black Stache」 | 反编译树**没有** BlackStache，Boss 是 `BossFinalConvict`；车/车灯是 `ConvictPastController` 的序列化场景字段，不是 AIActor |
| #109 | 「Interdimensional Horror」 | 反编译树**没有**这个类，资产名是 `Otherworldly Terror` |
| #100 | 「宇宙黑化体」是独立类 | 不存在独立类；`LichIntroDoer.cs:29` 用主巫妖自己的 guid Spawn 第二体，宇宙感只来自 shader + `_EeveeTex` |
| #93 | 票面 bossGuid | 填的是**普通枪龙**的 guid |
| #110 | 「两个 Boss」 | 实为 **1 个 Boss**（`BossFinalGuide`）+ 1 只非 Boss 的 Dr. Wolf |
| #91 | 「移动房墙是附属对象」 | 墙**就是 AIActor 本体**，走 0x10 通道 |
| #101 | lane-blocked 根因是「1/75 掷点」 | 更硬：`RealPlayBossRoomEntry.cs:178-189` 的 `Resolve` 只遍历 `BossFloorData`，而门之王只挂在 `OverrideBosses` ⇒ 即使选中也只会 `match=none` |

## 5. 尺寸

| 项 | 值 |
| --- | --- |
| 调研文件 | 33 份 |
| 总行数 | 约 5,300 行 |
| 带行号结论 | 每份 §1/§2 逐条带 `decompiled/` 或 `src/` 行号 |
| §3 缺口条目 | 约 230 条（含合并前的重复） |
| 合并后机制数 | 9 条共享 + 7 条独立 |

## 6. 边界

- 调研是**静态**的：没有跑原生、没有读 bundle、没有实机。所有「未确认」项都原样保留在各票 §6。
- 音频：16 张票涉及音频缺口，全部**转 #334**，不进入本次实现。
- 归并不降低验收：#97/#98/#99 即使共用 M1/M2，也要三次独立双端窗读数。
