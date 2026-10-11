# 20261004-3 老国王出口调查

调查日期：2026-10-04。状态：日志配对完成，根因未证，未修复、未实机验收。

## 输入身份

日志根目录：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\真实联机日志输出\20261004-3`。

| 输入（相对日志根目录） | SHA256 |
| --- | --- |
| `etgm_logs（主机）/etgm_pid65064.log` | `CE911CDFFB0FF071F7C20D40DF1DC2148808134A87D660F12A25B6E67DCF20F1` |
| `etgm_logs(客机)/etgm_logs/etgm_pid24840.log` | `A52C3D395B8B46F9C62F2FE94347D29FDD9BCACDA71B149D92059AD23942D4ED` |

以下 H/C 分别表示上述两个文件，行号从 1 开始。普通 `BulletKingRoom01` 不是本项证据。

## 两个独立加载代次

两次都是 world 4、`tt_cathedral`、seed `24444949`、26 房间，但布局摘要不同。
不能仅按楼层和种子把它们合并。跨机器时钟未校准，下面时间只用于各端本地排序，不计算单向网络延迟。

| 事件 | 第一次 | 第二次 |
| --- | --- | --- |
| 主机目的地 | H:17410，21:35:55.840 | H:22673，21:50:57.999 |
| 主机布局捕获 | H:17421，21:35:57.936 | H:22680，21:51:00.105 |
| 主机 ready | H:17462，21:36:00.047 | H:22715，21:51:02.218 |
| 客机布局回放 | C:24652，21:36:00.220 | C:33557，21:51:03.484 |
| 主机老国王集结提交 | H:20721，21:44:38.482 | H:25762，21:59:54.729 |
| 客机死亡演出入口 | C:30990，21:45:33.062 | C:38432，22:00:48.547 |
| 客机清房解封调用日志 | C:31013，21:45:37.009 | C:38453，22:00:52.053 |
| 客机玩家清房回调日志 | C:31014，21:45:37.009 | C:38454，22:00:52.053 |

布局摘要：

- 第一次：`2D6E46C362417ACE86C3DA9C9BF600AF2BDE0953DC2F5C753E8BD43D1EF85AF4`。
- 第二次：`863A8007157278845BBFA7769B972B1CAA3D18882D9B74605342226559D62D04`。

主机两次集结明确记录 `OldBulletKing_Room_01`、`OldBulletKing(Clone)`。
客机死亡入口为 `BulletKingDeathController.OnBossDeath`，须结合所在房间识别老国王。
第二次清房后至 C:39120（22:02:40.984），客机仍报告身在 `OldBulletKing_Room_01`。
这与用户卡关现象一致，但单凭房间停留不能识别是哪扇门或哪个碰撞体阻挡。

## 已证边界

1. 两次都不是完全没收到权威清房状态：客机进入了“未封房且敌人数为零”的处理分支。
2. `src/EtgMultiplayerRooms.cs:629` 调用 `room.UnsealRoom()` 后无条件写解封日志。
   日志没有检查门、附属门、挡板、碰撞体或真实穿越，不证明门已经可通行。
3. `decompiled/Dungeonator/RoomHandler.cs:3739` 的原生 `UnsealRoom()` 有 NPC 封锁早退和单向门规则；
   它先清除房间封锁标志，再调用门控。当前客机处理以 `room.IsSealed` 为入口，
   因而若门操作被其他门控拒绝而房间标志已清除，后续不会重进该分支。
   这是可构造的风险路径，不是本次日志已经证明的根因。
4. `src/EtgMultiplayerBossAssembly.cs:195` 的门前缀在集结 phase < 2 时阻止绑定门，
   phase 2 后只对原生 proximity `Update` 附加权威战斗条件；不能笼统断言它阻断所有战后 `DoUnseal`。
5. `decompiled/DungeonDoorController.cs:284` 的 `DoUnseal()` 涉及附属门和挡板；
   原生 `IsOpen` 对特定门类型恒真，因此也不能用 `IsOpen` 单独验收实际通行。

## 下一批验证

- 离线反例：房间封锁标志已清除但门仍封锁、NPC 封锁、单向门、附属挡板、
  集结提交前后、权威仍有敌人、相邻房间与过期楼层状态。反例须执行实际产品处理路径；
  不把手工修改房间标志或强制开门当作修复。
- 统一实机路线显式包含壁炉入口、下水道、旧纹章、修道院及老国王；
  战后保留原生碰撞、输入锁、门动画，双端分别从实际出口离房才可通过。
- 需要采集出口身份、门模式、NPC seal state、主/附属门和挡板状态、
  集结 phase、权威房间序列、玩家脚点与碰撞结果。现有日志没有这些完整证据。
- 现阶段不为单项启动游戏；若必须提前实机取证，先征求用户同意。

## 当前源码身份

下表仅绑定这次源码审查，不是本次用户日志实际运行 DLL 的身份，也不是发布凭据。

| 项目相对路径 | SHA256 |
| --- | --- |
| `src/EtgMultiplayerRooms.cs` | `715E6EDED9DC1F5EE4A0CD35EE403F37AADB3CE2835F21498A9F371DE6A07A64` |
| `src/EtgMultiplayerBossAssembly.cs` | `15517101D6F5E2B69F4586D2EA15D59AF3A0F12F7940F627B2B8D1211C66D7F0` |
| `src/EtgMultiplayerPressureDoorState.cs` | `2340601B305452B6B6C5B9F678727A61879D9064F0F877852FA45A245298B0CE` |
| `decompiled/DungeonDoorController.cs` | `F58EEAC6C6150ACD4979CCF082E0CF901DD338FD5C3CDC241F8152A317846CC5` |
| `decompiled/Dungeonator/RoomHandler.cs` | `FAB7CD7FEE5B29B8E69CD8938F65C1538BC70BF0D55F5DEF3A5F87141588CF98` |
