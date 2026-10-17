# 弹幕实例批量驱动 — 家族分组与首批合同（#49–#76）

## 一、按共享源文件分组（可同批实现，各票独立验收）

| 批 | 票 | 共享源 | 张数 |
| --- | --- | --- | ---: |
| **W1** | #53 #54 #55 #56 | `WizardPurpleHomingShots1.cs` | 4 | **进行中** |
| **W2** | #61 #62 #63 | `ResourcefulRatCheeseWheel1.cs` | 3 |
| **W3** | #50 #51 | `ShotgrubManAttack1.cs` | 2 |
| **W4** | #75 #76 | `BossDoorMimicPuke1.cs` | 2 |
| **W5** | #66 #67 | `DraGunRocket1.cs` | 2 |
| **W6** | #64 #65 | `DraGunNegativeSpace1.cs` | 2 |
| **W7** | #49 #52 #57 #58 #59 #60 #68 #69 #70 #71 #72 #73 #74 | 各自独占源 | 13 |

⇒ **28 张 = 6 个多票批（15 张）+ 13 个单票**。

## 二、每批必须遵守的同一套约束

W1 的合同 `docs/current/purple-wizard-driver-contract-20261017.md` 里的
第 2/3/4/5/6/7/8 节**逐条适用于后续每一批**，只替换：
- 源脚本与派生类
- 票面各自的独立验收点
- bank 键（不用四键同时命中时，改成该批真实需要的键）

**不可复用 W1 的结论当通过**：W1 只证明紫色枪巫那一条路径。

## 三、W1 之后立刻要做的事（不等别的批）

W1 实现完成 → Opus 审核 → 编译 + `_options.ps1` 全绿 → **冻结身份** → 实机一次一张。
冻结身份：候选提交、产品 DLL SHA256、`-ProductPath`、全新 build 子目录，事后一项都不许变。

## 四、特别注意（票面已写但不是每批都一样）

| 票 | 特殊要求 |
| --- | --- |
| #57 | 死亡时 32 发环 —— 必须先让真实 boss 走死亡路径，不能直接 Fire |
| #58 | `SkyRocket` 是 `AttackBehavior` 不是 BulletScript；升空/预警/落地三段 |
| #59 | 抛射后**转为敌人**（MineBullet 变 Mine）—— 生命周期跨类型 |
| #61 #62 #63 | 三票共用 CheeseWheel1，但 #63 是**三波四壁拼合 + Boss 阶段**，宏观模式票 |
| #64 #65 | NegativeSpace1 是**安全圈弹幕墙**，几何优先，注意 arena 净空上界 ≈23.6 |
| #72 | `CircleBurstChallengeModifier` 是**挑战改造器**，不是敌人脚本 |
| #73 | `ProjectileTrapController` 是**机关**，非敌人 |
| #74 | `ForgeFlamePipeController` 是**受击激活的接触区**，非弹体 |

⇒ #72/#73/#74 三条不是「敌人弹幕」，实现入口可能不在 `AIBulletBank` 路径上，
**开工前必须先核它们的真实生成点**，核不到就记 FAIL_HARNESS + 原因，不许硬套。

## 五、进度记账

每完成一批（实现 + 审核 + 编译 + options 全绿），把该批票号、状态、被测身份、
证据指针、未覆盖项写进 `docs/current` 并同步 Gitea；每 5 张一次。
