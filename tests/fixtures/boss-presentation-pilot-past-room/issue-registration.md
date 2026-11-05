## 原生 Boss 过去场景测试夹具登记

- 关联 Issue：#108（飞行员过去 BossFinalMarine）
- `test_id`：`boss-presentation-pilot-past-room`
- 专属夹具目录：`tests/fixtures/boss-presentation-pilot-past-room/`
- 专属观察器：`RealPlayBossPresentationPilotPast.cs`
- 目标楼层：0（过去场景）；场景 `fs_pilot`；
  Boss GUID：`dc3cd41623d447aeba77c77c99598426`（BossFinalMarine）。
- 路线：`past-scene`，主机 `LoadCustomLevel("fs_pilot")`，客机跟随产品层描述符。
- wrapper：`tests/fixtures/boss-presentation-pilot-past-room/run.ps1`
- 回执：`boss-presentation-pilot-past-room.json`、`boss-presentation-pilot-past-room.trace.log`、
  `A/projectile-instance.json`、`B/projectile-instance.json`、`wrapper-result.json`。
- 默认 INCOMPLETE。N1 死亡剪辑族、N2 credits 与团队结算、N3 fade/shake/zeroScale/freeze、
  N4 身体退役与客机副本退役、N5 音乐起停，均需双端证据。
- 客机运行原生 `HandleBossKilled` 表现协程；其持久化写入（`KILLED_PAST`、
  `BOSSKILLED_ROGUE_PAST`、`TIMES_KILLED_PAST`）只能由主机产生。
- 夹具血量上限 100 是测试输入，不代表正常难度验收；不能伪造入场、死亡或退场。
- 本目录只登记一次，后续证据追加到同一 Issue。

## 运行参数与读数口径

- **开场跳过**：`PilotPastController.InstantBossFight` 是**原版自己的**公开开关
  （`decompiled/PilotPastController.cs:8`，`:48` 用它跳过 HegemonyShip 开场），
  prefab 上默认 `0`（UnityPy 直读 `dungeons/EndingRoom_Pilot`）。
  夹具把它置 1，是复用原版既有路径，不是传送、不是伪造入场。
- **结局窗口**：`HandleBossKilled`（`:282-326`）依次跑 FriendTalker 对话、
  `Pixelator.FreezeFrame` + `BraveTime` 0 倍率保持 `ConvictPastController.FREEZE_FRAME_DURATION`、
  完整 time-tube credits，最后 `OpenAmmonomicon(isDeath, isVictory)`。
  `observationSeconds=180`、`postKillHoldSeconds=420` 覆盖整段。
- 客机副本按**主机分配的 wire id** 记账（遍历 `enemyStates` 找同一 actor），
  不使用 `GetInstanceID()`——那是进程内的，两端必然不同。
- Past 路线在观察结束后**两端各自**调用 `Application.Quit()`；
  只让一端退出会被 runner 判 `EARLY_EXIT_OR_INCOMPLETE`。
- 音频只判「本方是否发生」，不做跨端音量/位置配对（Wwise 位置查询需
  `AK_EnableGetSourcePlayPosition` 标志位，产品未设，见 `issue329-gunon-native-20261105.md`）。
