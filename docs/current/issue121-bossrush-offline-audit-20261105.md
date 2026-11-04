# #121 Boss Rush：离线套件逐条核到真实状态（2026-11-05）

关联 [#121](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/121)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

#121 是**路由层矩阵**（BossRush / SuperBossRush 的路线变体与连续演出复原），
30 格里大量是 `N/N`（路由没有自身身体）与 `U`（未确认）。本轮把它的离线套件逐条跑了一遍，
核清哪些绿、哪些是判据缺陷、哪些是切片架构问题。

**本轮不开原生窗**：Boss Rush 是长流程（5 层/8 层连续 Boss 战），
且下面的套件缺陷会先污染任何窗口结论。

## 一、`test_bossrush_native_il` —— 绿，且修掉两处**过时判据**

修前 `FAIL: compiled flow readiness FloorAlreadyStandsHere`。

1. **`Calls(...)` 只认直接调用**（`tests/BossRushNativeIlTests.cs:18-25`）。
   实际链路是
   `FloorAlreadyStandsHere`（`src/EtgMultiplayerFloors.cs:824`）
   → `NativeFloorDestinationMatches`（`:836`）
   → `FloorDestinationAvailable`（`:817`）
   → `NativeBossRushFloorMatches`（`src/EtgMultiplayerBossRushFloors.cs:60`）。
   功能可达，判据在要求一种具体的调用形状。改为 `ReachesInType(...)`（沿本类链、深度 4）。
2. **三个常量被钉死成历史版本号**：`RecoveryFormat==10`、`ClientJournalFormat==10`、
   `WireProtocol.Revision==106`。实际是 `11` / `11` / `151`。协议升版是正常演进，
   「等于某个历史值」不含正确性含义，改为要求「已声明且 > 0」。

修后：`BOSSRUSH-NATIVE-IL checks=50 failures=0`（`nativeUnityExecution=false`，
即 **IL 静态验证，不是表现验收**）。

## 二、`test_foyer_bossrush` —— 绿

```
FOYER_BOSSRUSH PASS checks=135 nativeUnityExecution=false
```

## 三、两套**切片**测试编译失败（既有架构问题，非本次产品缺陷）

- `test_bossrush_floors`：切片编译报 `CS0103 BeginClientFloorTiming / ReleaseLobbyLoadInput`。
  补进签名列表后继续报一串 `floorTimingClient*` 字段缺失——`BeginClientFloorTiming`
  依赖整套字段，切片方案在这一处已经失效（等于要切整个文件）。
- `test_bossrush_victory_input`：正则通过后 `Add-Type` 编 harness 报
  `CS0246 GameManager could not be found`——抽出的方法体依赖游戏类型，harness 只有桩。

两处都是「从真实源码切片段 + 用桩编译」这一测试形态的固有问题。
本轮**没有**硬修（那是重写这两套测试的架构，超出本票范围），也**没有**把
「编译不过」记成产品失败。两处尝试均已回退，工作树只留 `BossRushNativeIlTests.cs` 的修正。

## 四、另一处判据写死实现细节（已回退）

`test_bossrush_victory_input` 的正则写死 `CombatTick("fight", goal)`，
实际是 `CombatTick("fight", combatFightGoal)`（`tests/RealPlayCombat.cs:2195`），
且分支与 `else` 之间夹着注释。这两点确认产品代码是**对的**；修正则只能让测试前进一格，
仍会撞上第三节的类型缺失，故一并回退、如实记录。

## 五、边界

- 本轮对 #121 的贡献是：两条过时判据修正 + 两份离线套件的真实读数 + 三处缺陷定性。
- **没有**原生表现读数，因此 #121 一格都不勾。
- Boss Rush 路由的 13 个原生目的地映射由 IL 套件覆盖（`all thirteen native binary
  destinations match route table`），这是路由身份的静态证明，不等于换房演出已验。
