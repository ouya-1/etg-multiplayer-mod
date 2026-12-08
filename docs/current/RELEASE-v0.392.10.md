# 挺进地牢四人联机 Mod v0.392.10 发布说明（大白话版）

> **一句话总结**：基于玩家真实实机日志与全量原版游戏资产核查，本版逐条修复 **与 Alexandria 同开启动 CMD 满屏红字报错**、**伙伴祭坛左侧图鉴误显示成“垃圾祭坛”**、**伙伴/鲜血祭坛心之容器代价文案偏差**，以及 **多处裂隙与地牢 NPC 图鉴误匹配/漏匹配**（#2234 / PR #2235、#2236 / PR #2237）。
>
> **兼容性与验证状态**：
> - 产品版本 `0.392.10`，协议兼容代保持 **`392`**（玩法内包 `wire=255`，原生网络桥接 ABI 5 / `buildId=2026120301`），**与 `v0.392.0`～`v0.392.9` 完全兼容互通**，仍与 `v0.391.x` 及更早版本不互通。
> - **验证状态**：源码已合入 `main`（tag `v0.392.10` = `063c2383e83d001d5d4ea272387d70990fa5b621`），全量编译 0 错误，`HarmonyContractChecker` 376 组补丁 0 错 0 警告，`test_version_badge`（42/0）通过；已完成与 `Mod the Gungeon API 1.9.3` + `Alexandria 0.5.14` 联合无感隔离实机 0 报错验证，以及全量 14 座原版神龛与 12 组 NPC 预制体隔离实机 0 失败回归；三包构建与上传回读复验（470 / 462 / 462）全部通过，未永久覆盖本地正式插件目录。

## 本版逐条更新明细（大白话版）

1. **修复与 Alexandria 同开时启动 CMD 满屏红字报错（#2234 / PR #2235）**
   - 以前和 `Alexandria` 等第三方 Mod 同开时，游戏启动控制台会刷出大段 `Failed to patch ArkController+<HandleClockhair>c__Iterator3::MoveNext()` / `InvalidCastException` 红字报错；原因是我们的邪教徒过去判定补丁使用了 Harmony `transpiler`，导致 HarmonyX 提前把分支 `ILLabel` 改写成底层 `Instruction`，破坏了后续 `Alexandria` 的 `ILManipulator`。
   - 现在改为直接使用 HarmonyX `ILManipulator`（`CultistArkHandleClockhairILManipulator`）原地修改两条 IL 指令并保留分支 `ILLabel` 操作数，并在 `build_and_run.ps1` 补充 `Mono.Cecil.dll` 与 `MonoMod.Utils.dll` 引用，与 `Alexandria 0.5.14` 联合启动 0 报错。
2. **修复伙伴祭坛左侧图鉴误显示为“垃圾祭坛”的问题（#2236 / PR #2237）**
   - 以前靠近伙伴祭坛时，左侧图鉴会错误显示“垃圾祭坛：献祭 1 块普通垃圾，换取 1 点护甲。”；原因是原版 `Shrine_Companion` 预制体自带 `IsJunkShrine = true`（原版顺带用于解锁 Ser Junkan），而 `ShrineRules.Classify()` 把垃圾祭坛判断排在了同伴祭坛之前。
   - 现在将 `hasCompanionBenefit` 判定提前至 `m.junk` 之前，并在队友端祈祷回放（`remoteGrantedStandardPrayer`）同步补上 `ShrineKind.Companion`，保证修正分类后队友端依然正常播放伙伴祭坛的祈祷音效与粒子特效。
3. **修正伙伴祭坛与鲜血祭坛的成本描述及规则表（#2236 / PR #2237）**
   - 核对原版 `shared_auto_001` 资产后确认，伙伴祭坛与鲜血祭坛的真实代价均为 **献祭 1 格心之容器（血量上限，机器人为 2 护甲）** 且均为一次性祭坛；已同步修正 `EtgMultiplayerInteractableInfo.cs` 中英文图鉴文案与 `EtgMultiplayerShrineRules.cs` 规则表。
4. **修复裂隙待选角色“枪手”被左侧图鉴误判为“枪王”（#2236 / PR #2237）**
   - 以前在裂隙靠近待选角色枪手（`NPC_FoyerCharacter_Gunslinger`）时，会被枪王（`gunslingking`）的宽泛短别名 `"gunsling"` 误匹配成枪王图鉴；现已移除该短别名，裂隙待选角色不再误触发地牢 NPC 图鉴。
5. **修复裂隙元商店老板娘与邪恶吞枪怪的名称回退误匹配（#2236 / PR #2237）**
   - 为元商店老板娘（`oxcadence`）补充 `"metashopkeeper"`，避免 `NPC_MetaShopkeeper` 被普通商店老板的 `"shopkeeper"` 抢匹配；为邪恶吞枪怪（`evilmuncher`）补充 `"gunbermuncherevil"`，避免 `NPC_GunberMuncher_Evil` 被普通吞枪怪 `"muncher"` 抢匹配。
6. **补齐 8 类原版与囚禁态 NPC 预制体的图鉴名称映射（#2236 / PR #2237）**
   - 为诅咒女巫（`NPC_Curse` / `NPC_Curse_Jailed`）、钥匙商人（`NPC_Key` / `NPC_Key_Jailed`）、老红（`NPC_Blank` / `NPC_Blank_Jailed`）、果冻教授（`NPC_Jellyfish` / `NPC_Jellyfish_Jailed`）、资源老鼠（`NPC_Rat`）、坑底收购商（`NPC_PitDweller`）、教程骑士（`NPC_Tutorial_Knight_Foyer`）以及裂隙守门枪骑士（`NPC_Guardian_Left/Right`）补齐预制体别名，靠近时均能准确展示对应图鉴说明。
7. **新增 Harmony 静态契约检查器（`84b71e62`）**
   - 引入基于 `Mono.Cecil` 的 `tools/check_harmony_contracts.ps1`，发版前自动校验全仓 `AccessTools` 与 Harmony 补丁签名及成员引用（本版 376 组补丁 0 错 0 警告）。

## 安装与校验

- **首次安装整包**：`EtG-Multiplayer-v0.392.10-full-20261208.zip`（`3,702,455` B，SHA256 `D4B495FA367ABD3A009417326976ED5B80C8EC0043A42B6F97FDBC5C6F7C4AE3`）
- **已有 BepInEx 升级包**：`EtG-Multiplayer-v0.392.10.zip`（`3,106,681` B，SHA256 `FA2BEF78F2F4464F7D1C56B384351A2D25740136508390F7D0DB8F90511F7B0D`）
- **Thunderstore / r2modman 标准包**：`ouya_1-EtgMultiplayerMod-0.392.10.zip`（`3,239,117` B，SHA256 `7FF262C90F8614EA87593C9FDC28385884BE5B27C1EDA8CDF8148D09D3C732EB`）
- **主程序 DLL**：`EtgMultiplayerMod.dll`（`7,192,064` B，SHA256 `D6CBB63B5E8E04369C09C55B66E51BB144B4E8DB2552393E6A41D953A40F2B56`）
