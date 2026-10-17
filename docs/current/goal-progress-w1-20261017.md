# Goal 逐票收口进度（每 5 张一记）

本轮从 `batch-int` tip `7fcb89e` 起收口 W1（紫色枪巫家族 #53/#54/#55/#56）。产品 `src/` 全程未改，改动只在 `tests/`（驱动 + wrapper + 夹具记录）与 `docs/`。

## 已收口

### #53 紫色枪巫 KnightBullet — **通过（closed）**

| 项 | 值 |
|---|---|
| 结论 | 通过。Motion 与 Performance 两种测量在**同一被测身份**各自 exit 0，四组结论全真，`unobserved`/`uncovered` 均 0 |
| 被测身份 | 候选 `ea55fab5a00a46ad36456a5114783d31bbad2631`（分支 `w1-53-obs`，已推 origin） |
| 产品身份 | DLL SHA256 `D8DC4BF6DFB9EE09B4376937C32A7535CF2084C0882287E20B73483968342D9A`，源码 `7fcb89e11274a0a15f0edd3fc190f014728b4657`（跑前跑后一致） |
| 其余身份 | 夹具记录 `E597E821…4EC5`、wrapper `A05ED7D1…429B`、runner `7E399D7B…FB88`、驱动 blob `d52ec7aa…f64a` |
| 命令（原文） | `pwsh -NoProfile -File tests\test_purple_wizard_knight_native.ps1 -ProductPath …\EtgMultiplayerMod.dll -Out …\build\w1-53-obs-20261017-6 -Measurement Motion -Groups 1 -Seconds 30`；Performance 同形，`…-5`、`-Measurement Performance -Groups 2` |
| 证据指针 | 回执 `docs/current/issue53-knight-receipt-20261017.md`；缺口核对 `docs/current/issue53-observation-gap-20261017.md`；原始产物 `build/w1-53-obs-20261017-6/native/{A,B}/`（Motion）、`…-5/`（Performance）；Gitea comment id 4529 |
| 开火期画面 | A `purple-wizard-fire-A-round00-01.png`(393061B)/`round01-02.png`(396328B)；B `tail-01.png`(389691B)/`tail-02.png`(400441B)（Motion）；Performance 另有 4 张。均已逐张查看：全房间取景、枪巫与弹丸实心可见 |
| 未覆盖项 | ①**逐 ID 跨端「轨迹逐点相等」未做**（本轮做的是出生/可见/伤害/结束 + 各端各自对原版脚本规则的校验）。②`-CameraView room` 在实例票上仅此一票；整房夹具约 1.44×/1.77× 视口，四边各切掉一些，**不是**「整个房间装进屏幕」。③逐 tick `motion` 落盘上界 400 行。④`Groups=2` 未对 3-4 人规模做压力结论。⑤末端最大帧尖峰（Motion A 326ms / B 318ms、Perf B 322ms）未归因 |
| 修掉的本轮失败 | 夹具自身：`Bullet.DoTick` 后置钩子此前只在 Motion 安装，而它是 `RefreshPurpleWizardId` 唯一逐 tick 调用点；Performance 只在终止时读一次 id，产品此时可能已把该弹移出 `hostProjectileIds`，回读落空发布 0。修法 8 增 4 删，不动容差与判定。**注意 `0` 非 knight 专属**（同轮 mage/bard 亦 0） |
| 静态复核 | `verify-perffix`（Opus，只读）对实质各项确认；身份/整树范围一项原标 `unverifiable`，已由独立 checker 回执补齐（HEAD/父提交/blob/唯一改动文件/`src/` diff 空/8-4/CRLF=0 十项相符） |

## 进行中 / 待办

- #54 → #55 → #56（同文件共享驱动，逐票各自 Motion→Performance）
- W2 (#61/#62/#63)、W3 (#50/#51)、W4 (#75/#76)、W5 (#66/#67)、W6 (#64/#65)、W7（13 张单票）

## 环境与清理

- `build/` 被 `.gitignore:35` 忽略，运行产物不污染候选；`local/` 只经 `tools/prune_local.ps1`。
- 跑测跑前跑后 `EtG` 进程数均为 0；`process-finalization.json` `failures: []`、两端 `disposed: true`、`auditsReadOnly: true`；存档全量备份 16089684 B。
- 同步：`tools/sync_gitea.ps1 -Check` PASS（2356 files / 77599470 blob bytes）；`-PushOnly` 已把 `fb1cbb6` 推到 origin/main；候选分支 `w1-53-obs` 另行推送，`ea55fab` 可从 origin 取回。
