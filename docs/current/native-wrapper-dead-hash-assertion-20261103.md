# 原生 wrapper 的死哈希断言（42 个，2026-11-03 发现）

关联 [#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)、#77、#318。

## 现象

原生窗**跑完、两端证据全绿**之后，wrapper 仍抛：

```
Exception: ... throw 'Frozen input changed.'
  at test_..._native.ps1:<行> 字符: ...
+ if ($native.projectileInstanceCaseSha256 -cne $recordHash -or ...
```

即「产品全绿的窗口被判成输入漂移」。

## 根因（静态可证，不需要跑游戏）

`tests/run_real_play_probe.ps1:2060` 把该字段**恒**写成 `$null`：

```powershell
projectileInstanceCaseSha256=$null;
```

全仓检索：这是该字段唯一的赋值（`tests/test_bashellisk_side_wave_native_options.ps1:555`
只是对源码文本做正则断言，不是赋值）。没有任何代码把它填成真实哈希。

而 42 个 wrapper 仍写：

```powershell
if ($native.projectileInstanceCaseSha256 -cne $recordHash -or
    (Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
    (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash) { throw 'Frozen input changed.' }
```

`$null -cne <任意非 null 字符串>` **恒为真** ⇒ 整个条件恒真 ⇒ **每次原生成功运行后必抛**。

## 来历

`7a9556e0`「补血条嵌套JSON与取消当前测试哈希校验」把 runner 的这一项改成 `$null`
（对应 2026-11-01 用户规则「取消新增 SHA256…当前 checker 移除哈希断言，不因哈希差异判失败」），
但当时没有同步清理各 wrapper 里对它的比较。

## 影响

- 这 **42 个 wrapper 的原生窗，产品再绿也会在收尾处抛**；`$LASTEXITCODE` 非 0，
  容易被读成「产品失败」，实际是包装器残留。
- 不影响证据本身：`<run>/native/A|B/projectile-instance.json` 与日志都是完整落盘的，
  逐项读数仍可独立复算。**既有历史结论不因此改写。**

## 已处理（2026-11-03 全量修完）

全部 44 个受影响 wrapper 已按 `7a9556e0` 的同一口径修好，产品源码未动：

- **42 个 `-cne` 形态**：去掉恒真的 `$native.projectileInstanceCaseSha256 -cne $recordHash -or`
  子句，保留后面的「用例文件」与「候选 DLL」两条真实前后一致性检查。
  五种书写形态（单行 `if(` / `if (` / `$nativeReceipt.` / 跨行 `-or` 结尾 / 独立单句 throw）逐一处理。
- **2 个 `-ceq` 形态**（`test_bashellisk_side_wave_native.ps1:232`、
  `test_red_shotgun_spread_native.ps1:284`）：`$nativeReceipt.projectileInstanceCaseSha256 -ceq …`
  同样恒假，改为比**用例文件当前哈希** `(Get-FileHash -LiteralPath $instancePath).Hash -ceq $instanceCaseSha256`，
  仍然证明「窗口期间用例没有被改」。
- 每处都加了三行注释说明来历，避免以后有人按旧语义再加回来。

验证：

- 44 个 `tests/test_*_native.ps1` 全部通过 PowerShell AST 解析（`SYNTAX-OK`，0 错误）。
- 全仓残余 `projectileInstanceCaseSha256 -cne/-ceq` 比较：**0 处**。
- 保留的真实冻结检查：43 个文件仍含
  `(Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash`。
- `test_boss_presentation_bulletking_native.ps1 -ValidateOnly` exit 0。

**边界**：这是移除一条恒假的断言，不是放松校验——真正的前后一致性检查原样保留。
未逐个跑原生窗验证（本轮只做静态改写 + 语法/入口验证）；既有历史窗口的结论不因此改写。

## 清单（原受影响范围）

`black_hole_base_field`、`blue_shotgun_staggered_waves`、`boomerang_return`、
`bossintro_blobulord`、`bulletking_crazy_spin`、`bulletking_homing_ring`、
`bulletking_homing_ring_pattern`、`chaingunner_chain_spin_live`、`chaingunner_chain_spin`、
`chancebulon_mouth`、`chancebulon_ring`、`circleburst_challenge`、`demonwall_spew`、
`dragun_negative_space_pattern`、`dragun_negative_wiggle`、`dragun_rocket1_burst`、
`dragun_rocket1_shrapnel`、`forge_flame_pipe`、`gatlinggull_bigshot_death_ring`、
`grenade_height_bounce`、`helicopter_lightning`、`input_guided_owner_aim`、`instant_room_damage`、
`instant_single_target`、`leadmaiden_wall_reaim`、`meduzi_stone_eyes_wave`、`metalgearrat_laser`、
`mineflayer_seeking_mine_convert`、`projectiletrap_volley`、`purple_wizard_bard`、
`purple_wizard_knight`、`purple_wizard_mage`、`purple_wizard_rogue`、`raiden_multitarget_beam`、
`replica_hit`、`robotech_lock_countercurve`、`shotgrub_grub_wiggle`、`snake_guy_parts_pose`、
`tachyon_endpoint_reverse`、`tanktreader_area_denial_emitter`、`tarnisher_parts`、
`trail_zone_delayed_hit`、`bashellisk_side_wave`、`red_shotgun_spread`（均 `tests/test_*_native.ps1`）。

## 边界

- 本文是静态结论 + 一次实测复现（#77 窗口 `build/_77native2`：两端全绿、wrapper 抛该异常）。
- 没有跑其余 41 个 wrapper，不声称它们当前一定失败——只说明**这条断言恒真**，
  一旦走到就必抛。
- 不改写任何历史窗口的结论；既往「产品失败」的判断若源于此，需另行复核，不在本文追认。

## 2026-11-03 复核补充

- 逐文件核对：44 个改动过的 wrapper **全部**仍保有至少一条真实冻结检查
  （`recordPath` / `ProductPath` / `instancePath` 三者之一），没有一个是「删空校验」。
- `test_bulletking_presentation.ps1`：71 + 67 + 12 + 35 全 PASS。
- `test_treadnaught_presentation.ps1 -OutputDirectory build/_318off-after`：`TREADNAUGHT OFFLINE PASS`。
- 本轮未逐个跑原生窗；移除的是恒假断言，不改动任何判据阈值或证据字段。
