# #2135 恢复场景过滤子范围

基线 `f7915040`；隔离树 `C:/workbase/etgm-third-recovery`，分支 `fix/three-player-recovery-scenes`。仅本地源码交付，未推送、未游戏、未部署。Issue 票面由主控统一更新，本子任务未访问 Gitea。

七个产品文件：DoctorPresentation、GunslingTaskRecovery、OxJournal、OxRecovery、ShopRecovery、WinchesterRecovery、GunSoulRecovery。16 处原先只接受 Dungeon 主场景的过滤改用共享 `FloorScenes.Contains`；保留 FSM 名称、房间、拾取物持有者和玩家 ID 判据，保留店铺与其附属区之间的同场景约束。

`EtgMultiplayerRecoveryScenes.cs` 为这些消费者共用缓存。首次访问订阅静态场景加载事件；换 Dungeon 或 `sceneLoaded` 后首次访问才创建 FloorScenes，同层每个目标只读缓存，不调用 Find、不分配。加载事件本身只使缓存失效。`FloorScenes` 来自主控的 `C:/workbase/etgm-third-batch1/src/EtgMultiplayerFloorScenes.cs`，本树临时副本不提交；集成必须同时带入主控共享文件。

## 本轮验证

执行环境为 PowerShell 7.6.5、`-NoProfile`，所有命令在隔离树运行。

```powershell
./tests/test_recovery_scenes_2135.ps1
./tests/test_recovery_scenes_2135.ps1 -NegativeControl main-only
./tests/test_recovery_scenes_2135.ps1 -NegativeControl stale-scenes
./tests/test_recovery_scenes_2135.ps1 -NegativeControl per-target-find
./tools/build_and_run.ps1 -BuildOnly -BuildGameRoot 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon'
```

- 正控 81 项通过；16 个真实场景表达式与 `f7915040` 对照，旧表达式的 16 个增量场景用例均拒绝，主场景仍接受。
- 完整抽取运行五个方法：BindDoctorTents、FindNpcGunslingMachine、FindNpcWinchesterMachine、FindNpcWinchesterController、HasLiveGunSoulRecoveryPile。覆盖两个场景、无关场景、房间/名称/玩家筛选、医生重复绑定和枪魂防重复。
- 实际 FloorScenes 与缓存一起执行；新 Dungeon、同一 Dungeon 的加载事件、`_Doors` 回退、单场景均覆盖；100,000 次稳定查询新增 Find=0、CLR 分配=0 B。
- 三个负控均编译成功，并分别命中增量场景遗漏、加载不失效、每次重新 Find 的指定断言。
- 完整 C#5 BuildOnly：0 错误、48 警告，`BUILD-OK NOT-DEPLOYED`。
- 原始最小输出在本树 `build/recovery-scenes-*.log` 与各 `build/recovery-scenes-2135-*/result.json`。前两次新夹具因 Windows 路径和模型成员/表达式生成错误未编译，保留原 compile.log，不作为负控。

专项只执行场景表达式、五个完整消费者方法与实际缓存；Unity 场景、资源和组件为替身。其余恢复副作用、磁盘恢复、原生表现未执行。未用 WINDOW。

## 旧综合夹具边界

七个相关 runner 已接入新增缓存依赖，保留原单场景模型；`RecoveryScenesFixture.ps1` 的 Find 返回 null、Root 读取为空是明确模型边界，不承担增量场景验收，后者由上述专项承担。

Doctor、OxRecovery、OxSources、ShopRecovery、WinchesterRecovery、GunslingTaskRecovery、GunSoulPersonalWorld 的综合尝试均在编译阶段阻断，不计通过。首个错误分别为医生 collider override 可见性、RecoveryPickupRefs（Ox/Shop/Winchester）、CrestRecoverySnapshot（Gunsling）、IsPendingPersonalLoot（GunSoul）。Doctor、Winchester、Gunsling 另用原 `f7915040` 产品重验，复现相同首个编译阻断；其余未独立做原基线对照，不外推为基线已证。

组合时 `test_scene_assets_2105.ps1` 须额外编译 `EtgMultiplayerRecoveryScenes.cs`，或抽取 recoverySceneDungeon、recoverySceneEventsBound、recoveryScenes、CurrentRecoveryScenes、RecoveryScenesLoaded；提供 SceneManager.sceneLoaded / LoadSceneMode 替身。此脚本、NpcJailKeyTests、NpcJailRecovery、HiddenFloorSceneCache、Environment 均由主控负责，本分支未修改。

清理范围仅本轮专项生成的 Product/缓存/共享源码副本和测试 DLL；保留 compile/result/运行摘要。保留本树 BuildOnly DLL 供本次组合审查及 src 下临时 FloorScenes 输入；原综合 runner 按自身流程清理生成物，保留失败日志。未触及 local、正式插件、游戏资源或存档。
