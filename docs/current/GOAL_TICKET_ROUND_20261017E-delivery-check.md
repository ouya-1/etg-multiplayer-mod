# 合并后候选的交付前检查（2026-10-17）

**被测身份（新冻结）**

| 项 | 值 |
| --- | --- |
| 候选目录 | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-batch-int` |
| 候选提交 | `03298eba9a4ebe24996b8097f5a2f002ebe446a3` |
| 上游干净基线 | `a330223aad9c6513fa71424255c12bfd1b059e0b` |
| 候选规模 | 43 文件 / +17534 / −29（相对基线） |
| 本次并入 | 12 文件 / +3039 / −48（相对上一冻结 `9e5da04`） |

## 一、整夹子夹具编译

**`CSC_EXIT=0`**，58 个源，仅 warning（`CS0252`×2 既有、`CS0649`×1 新增未赋值字段提示）。

命令（复刻 `tests/run_real_play_probe.ps1:465-528` 的 csc 调用与源清单）：
```
scripts\compile_fixture_only.ps1 -Root <etgm-batch-int> -Out <新 build 子目录> `
    -ProductPath <冻结的 EtgMultiplayerMod.dll>
```
产品引用 SHA256 `631935319FAE897FEF38FBC2B6FEB12FE02F1F571AB8E21FBB6DC32C88C60C53`（与冻结身份一致）。
产出 `RealPlayProbe.dll` SHA256 `48DC6B9304BC11F0E987CA619EE176646A628900802773CCB67DB6042AD3695F`。

⇒ 三个编辑器的交付物 + #45 的 6 处共享接线**合并后能编过**，符号齐全（#45 的文件引用的批次内符号都存在）。

## 二、offline wrapper

| 组 | 结果 |
| --- | --- |
| 带 `-Out` 的 options wrapper | **12 / 12 exit=0** |
| 无参数的 options wrapper | **2 / 5 exit=0**（3 张失败，见下） |

带 `-Out` 的 12 张（含本批 #36/#37/#41/#45 对应的 4 张）：

```
black_hole_base_field      34    boomerang_return       12
chancebulon_mouth           8    grenade_height_bounce  14
input_guided_owner_aim     20    instant_room_damage    16
instant_single_target      14    raiden_multitarget_beam 18
red_shotgun_spread         60    robotech_lock_countercurve 18
tachyon_endpoint_reverse   15    trail_zone_delayed_hit 23
```

### 3 张失败的 wrapper 是**先前既有**，与本轮合并无关

失败的 3 张 `param()` 无参数，直接跑：

| wrapper | FAIL 文案 |
| --- | --- |
| `test_bashellisk_side_wave_native_options.ps1` | `static wiring: the probe runs the instance branch` |
| `test_projectile_case_options.ps1` | `Real childExit FAIL throw boundary exists once` |
| `test_projectile_case_wave_options.ps1` | `runner admission overlap-with-instance: admitted=False` |

**隔离验证**：另建 `9e5da04`（合并前）的独立 worktree，跑同样 3 张，得到**逐字相同**的 FAIL 文案。

⇒ 这 3 张在**合并前就已经失败**，**不是**本轮合并引入的。属既有缺口，单独记，不在本轮修。
（`test_projectile_case_arena_options` 与 `test_teammate_projectile_case_options` 无参数、exit=0，101 / 29 checks 全过。）

## 三、未覆盖（本文件不宣称通过）

- **实机未跑**：本批 #40–#48 的原生证据**尚无**。offline 绿**不等于**原生通过。
- 上表 3 张失败 wrapper 的**根因未查**（只证明不是本合并引入）。
- **首次冻结身份仍待生成**：#40 那轮用的 DLL（`631935319FAE897F...`）是**合并前**候选编译出来的；
  合并后必须**重新编译并冻结**新 DLL，才能作为本批实机的被测身份。
- **6 张夹具的 `rowsDropped` 缺陷未修**（见 `GOAL_TICKET_ROUND_20261017E-rowsdropped-mechanism.md`）。
- 扫描 workflow 的验证阶段**未回**。
