# w64：客机判据生效，但暴露「客机本地玩家不是飞船」（2026-11-08）

## 窗口

`build/native-619-w64`，夹具两处修正后的第一扇窗（去掉重复 hold + 客机改读 PAST-SCENE）。
`result.json: status=FAIL failure=EARLY_EXIT_OR_INCOMPLETE B exit=0`。

## 判据读数（两端都成立了）

```
A  PILOT-OBSERVE status=NATIVE_OBSERVED_REVIEW_REQUIRED  deathFrames=0  drifted=1  pastNewViews=0  credits=1
B  PILOT-OBSERVE status=NATIVE_OBSERVED_REVIEW_REQUIRED  deathFrames=0  drifted=0  pastNewViews=9  credits=1
```

- A 端仍用 `drifted=1`（`Drift()` 位移），`pastNewViews=0` 是主机不登记 pastSceneViews（设计如此）；
- B 端新判据 `pastNewViews=9`：boss 退役之后 PAST-SCENE 通道新登记了 9 条 view，
  这是客机侧死亡表现的直接读数。w63 时该值为 0（那时判据还在读被停用的 replica）。

## `EARLY_EXIT_OR_INCOMPLETE B` 的原因（夹具，不是产品）

`Finish("PASS real play")`（`tests/RealPlayProbe.cs:1498`）是唯一写 `done.txt` 的路径。
Past 路线的收尾是夹具协程里的 `Application.Quit()`（`RealPlayBossPresentationFixture.cs` 两处），
它直接结束进程，`Run()` 协程被打断，`Finish` 永远不跑 ⇒ 没有 `done.txt` ⇒ runner 判 EARLY_EXIT。

这是既有架构，不是本轮改动引入的（w63 同样是这个形状，只是当时没读到这一步）。
`Application.Quit()` 之前需要把结果交回 `Run()`，否则窗口永远拿不到 PASS marker。

## 用户新报的缺陷：客机飞机无法攻击

### 客机本地玩家能开火，但不是飞船

w64 客机侧 `client wait` 读数连续 9 条：

```
boss=1 alive=1 hp=1892.0 … gun=49 held=1 forceFire=1 …
boss=1 alive=1 hp=1708.0 … gun=49 held=1 forceFire=1 …
…
boss=1 alive=1 hp=76.0   … gun=49 held=1 forceFire=1 …
```

`gun=49`、`held=1`、`forceFire=1`，boss 血量 1892 → 76 连续下降 ⇒ **客机本地角色确实在开火**，
伤害也生效了。但他手里拿的是普通枪，不是飞船激光。

### 为什么客机本地玩家没有变成飞船

原版 `decompiled/Dungeonator/Dungeon.cs:1596-1601`：

```csharp
if (GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER)
{
    if (GameManager.Instance.AllPlayers.Length < 2 || ForceRegenerationOfCharacters)
    {
        GameObject original2 = …ResourceCache.Acquire("PlayerCoopCultist")…;
        if (…CHARACTER_PAST && PrimaryPlayer.characterIdentity == Pilot && !GameManager.IsCoopPast)
            original2 = BraveResources.Load("PlayerCoopShip") as GameObject;
        GameObject gameObject3 = UnityEngine.Object.Instantiate(original2, …);
        …
    }
    else if (StripPlayerOnArrival) { … }
}
```

这条转换只发生在**生成 P2 的那一刻**。客机进 Past 时 2 个玩家都已存在
（`AllPlayers.Length >= 2`），走的是 `else if (StripPlayerOnArrival)` 分支 ⇒ 不换飞船。

产品侧 `pastSceneIsPilot`（`src/EtgMultiplayerPastScene.cs:72`）只被 `GhostWantsShip()`
用来决定**远端 ghost** 用哪个 prefab（`src/EtgMultiplayerMod.cs:5432-5437`），
没有任何代码把客机本地玩家换成 `PlayerCoopShip`。

### 主机侧对照

w63 A 端 `PILOT-PROBE` 有 90 帧 `overridden=0 state=AllInput`（战斗期输入是自由的），
`heldBy` 时间线：

```
开场  [past] → boss 入场 [BossIntro] → 战斗期 [none] ★ → boss 死亡 [bossKillCam] → 结局 [past,time tube…]
```

主机战斗期能开火。A 端 `playerType=PlayerSpaceshipController` —— 主机自己在 Past 里**是**飞船
（原版本机玩家走 `PlayerRogueShip`），所以主机有飞船开火表现，客机没有。

## 结论

「客机飞机无法攻击」= 客机本地玩家没有换成 `PlayerCoopShip`，仍是普通地面角色。
他能开枪（gun=49 有伤害），但没有飞船形态，也就没有飞船激光/导弹那套攻击表现。

这是**产品缺陷**，需要补一条客机侧的本地玩家换船路径。
