# #614 Lich 阶段衔接：当前核验边界

更新：2026-11-09。当前源码基线 `4dbd0b90`。第 3 项「真实双端正常 P1→P2→P3 输入/镜头/房间/生命周期衔接成立」仍缺原生证据，保持 **2/3（本轮 +0）**。

## 更正：不能从拒绝名单或房间名搜索推断缺陷

此前 `b089915e`、`4dbd0b90` 中关于「无跨房同步」「客机会运行 Lich 本地死亡导演」的推导，已由独立静态核验 **refuted**。旧提交保留；不把它们继续作为修改产品的依据。

实际调用链有两处被遗漏的前置分流：

- `src/EtgMultiplayerMod.cs:4274,4296`：`TryRetainPastSceneTerminal` 的结果计入 `streamedDeath`，仅未被接管时才调用 `ReplayBossDeathShow`。
- `src/EtgMultiplayerPastScene.cs:99-107,389-403`：Lich/Megalich/Infinilich 均在 Past 类型表内；正常客机移除路径保留场景终态载体并停用本地副本，不进入通用反射死亡导演。
- 同文件 `:165-170`：已安装的 `PastSceneDeathPrefix` 对开始会话后的客机返回 `false`。仅看到 `MethodInfo.Invoke` 也不能推断绕过该目标方法的 Harmony 前缀。

因此，`DeathDirectorUnsafeOnReplica` 没写 Lich，不证明客机会运行它的 `OnBossDeath`；正常 Past 分流也不是通过 Megalich 拒绝名单执行的。

## 现有通用承载

没有 `LichRoom02/03` 字面词，不等于没有搬人和镜头同步：

- `EtgMultiplayerPastScene.cs:141-144,418-435` 捕获主机原生 `WarpToPoint`/`DoSpinfallSpawn`，`:503-513` 发布，`:910-923,1027-1046` 在客机分发和应用。
- `:762-795,835-869` 发布 View 与受控 Player 状态；`:1234-1261` 应用镜头、淡入淡出和输入锁。
- 客机按主机状态设置/清除的是产品键 `etgm-host-past-scene`（`:13,1240-1246`），不是把原版字符串 `lich transition` 原样复制过去。

这些是源码承载证据，不是完整 P1→P2→P3 原生验收。

## 临时改动已撤回

此前曾临时将 Lich 加入拒绝名单，并运行构建；随后已撤回，当前没有保留该产品改动。原先的「6 秒看门狗打断演员上的协程」推理也不成立：原版 `LichDeathController.cs:104` 将协程挂在 `GameManager.Instance`，不是 actor。

不再用 `m_megalich` 的未知运行值追加一个替代性缺陷：上述客机本地死亡协程入口前提已被反驳。构建成功只对应当时实际构建的候选；撤回源码后不得直接把旧 DLL 当作当前产物。

## 下一步

在明确绑定的源码候选上，通过正常伤害与原生阶段流观察 P1→P2→P3：两端玩家房间/位置、输入恢复、镜头、P2/P3 可见性与前体退休。原生只跑一票，不手动搬人、强杀或清锁制造衔接通过。

第 6 层路线是否可被现役入口完整驱动，还需实际核对；参数允许 `1–8` 本身不是可达性证明。当前未使用 WINDOW，也没有原生阶段时序结论。

核验来源：`verify614-callpath` 独立只读检查 4 个源文件及本文；CodeGraph 主仓索引不覆盖本分支增量，未用其不相关结果作证明，未重建索引。核验没有执行编译或游戏，不能替代它们。
