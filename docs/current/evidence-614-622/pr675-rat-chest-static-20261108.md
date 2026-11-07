# #673 / PR #675 静态核验：三行改动语义正确（2026-11-08）

## 被核对象

PR #675 `fix/673-rat-chest-gold`，commit `ca8bf8ab`，base `main`，
`src/EtgMultiplayerEnvironment.cs` +3 行：

```csharp
if (chest.ChestIdentifier == Chest.SpecialChestIdentifier.RAT)
    foreach (tk2dSpriteAnimator subAnimator in chest.SubAnimators)
        subAnimator.Play();
```

## 原生语义核对

`decompiled/Chest.cs:1169-1174`（`HandleOpen` 内）：

```csharp
if (SubAnimators != null && SubAnimators.Length > 0)
    for (int i = 0; i < SubAnimators.Length; i++)
        SubAnimators[i].Play();
```

PR 的 `foreach + Play()` 忠实复刻这段（`SubAnimators[i].Play()` 是零参重载，
等价于 `Play(default)`）。

## 那个 `== RAT` 收窄是否多余？——不，是必要的

本轮直读 bundle `shared_auto_001` 的全部 Chest prefab（UnityPy），
`SubAnimators` 非空的只有两个：

| GameObject | ChestIdentifier | SubAnimators |
|---|---|---|
| `Chest_Synergy` | 0 (NORMAL) | **1** |
| `Chest_Rat` | **1 (RAT)** | **1** |
| `Chest_Green` / `Chest_Black` / `TruthChest` / `Chest_Rainbow` / `Chest_Red` / `Chest_Wood_Two_Items` / `Chest_Silver` | 0 | 0 |
| `HighDragunfire_Chest_Red`（`shared_auto_002`） | 0 | 0 |

若不加 RAT 判断，`Chest_Synergy` 也会被零参 `Play()`，但它在原生里**不这么走**：

`Chest.cs:1152-1155`：

```csharp
if (lootTable.CompletesSynergy)
{
    StartCoroutine(HandleSynergyGambleChest(player));
    return;                       // ← 早退
}
```

`HandleSynergyGambleChest`（`:1180-1190`）用的是**带参**重载
`SubAnimators[0].Play("synergy_chest_open_gamble_vfx")`，并先
`gameObject.SetActive(true)`，最后在 `:1189` 显式播那个 gamble VFX 剪辑。

所以：`== RAT` 收窄使客机行为与原生**一致**；不加反而会让合成箱播错剪辑。

## 结论

**静态核验通过**（S1 级别）：
- 三行改动与 PR 描述一致（实际 diff 已 fetch 核对，不是只读描述）；
- 复刻的原生语义逐行对得上（`Chest.cs:1169-1174`）；
- `== RAT` 收窄有 bundle 直读与原生早退两条独立依据支撑，不是多余防御。

## 边界

- 这是**静态核验**，不是原生验收、不是像素验收。
- 未验证：客机实际画面里 gold 子动画是否真的出现、时序是否对。
  这需要原生双端窗口，本轮因 #695 的 EtG 进程占用运行槽未跑。
- 未验证：`chest.SubAnimators` 为 null 时 `foreach` 是否抛异常。
  原生 `Chest.cs:1169` 有 `!= null` 判断，PR 没有。
  但 `SubAnimators` 是 `public tk2dSpriteAnimator[]` 且由 prefab 序列化，
  上述 9 个 prefab 全都是非 null 数组（含空数组），
  且 PR 所在的 `TryReplayChestOpen` 本身已被外层 `catch (Exception e)` 包住
  （`src/EtgMultiplayerEnvironment.cs:1723` 附近）。**按项目规则不为
  「理论上更稳」加判空**，此处记录为已知差异而非缺陷。
- **#673 第 2/3 项不因此勾选**；仅记录静态核验通过。
