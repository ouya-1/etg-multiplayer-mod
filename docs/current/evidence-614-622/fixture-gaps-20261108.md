# #616 / #621 / #622 第 3 项：夹具覆盖缺口（2026-11-08）

第 3 项要的是「真实双端」，但现有夹具不覆盖这三票各自的判据。这不是环境问题（环境已能跑，
见 `native-20261108-blocked.md`），而是**夹具能力缺口**。

## #619 / #620：夹具存在，但**被原生过场锁挡住**

| 票 | 夹具 | 状态 |
|---|---|---|
| #619 Pilot Past | `boss-presentation-pilot-past-room`（issue 108，`fs_pilot`） | 能加载、能双端入场，但打不动（见下） |
| #620 Marine Past | `boss-presentation-hunter-past-room`（issue 110，`fs_guide`） | 同为 Past 场景，需先验证是否同病 |

本轮 `build/native-619-w3` 首次让 #619 真的跑起来（绕过启动环境缺陷后），
但跑到战斗期实测：

```
BOSS-FIXTURE gun combat gun=狙击步枪 hp=5200.0 … vulnerable=1
  gone=1 shots=0 hits=0 liveShots=0 input=NoInput
```

`input=NoInput` / `shots=0` —— 玩家输入被原生过场锁禁掉，枪开不出去，Boss 血量恒为 5200。
这与 `docs/current/past-fixtures-instantbossfight-timing-20261105.md` 第五节逐字一致，
该文已定性：「驱动玩家开枪击杀」这个夹具模型对 `fs_pilot` / `fs_robot`不成立，
要判死亡演出必须改成**过场驱动的推进路径**。

**没有**去锁掉 `"past"` 输入覆盖来把枪打开——那是改动原生过场去制造本不存在的战斗，属伪造测试条件。
详见 `native-619-w3-20261108.md`。

## #621 Robot Past：夹具存在但**不覆盖关机**

`tests/fixtures/boss-presentation-robot-past-room/RealPlayBossPresentationRobotPast.cs`
（issue 112，`fs_robot`，`BossFinalRobot`）覆盖死亡剪辑帧数、身体消失、freeze、time-tube、
胜利页与 `KILLED_PAST`。但它对机器人关机**一个字段都不读**：

```
$ grep -c 'extantRobots\|EmperorBot\|RobotsOff' tests/fixtures/boss-presentation-robot-past-room/RealPlayBossPresentationRobotPast.cs
0
```

而 #621 第 3 项的判据是「正常 Past 全段表现和结局」，包含关机。
用这个夹具跑出来的窗口不能证明关机呈现，**不能据此勾**。

要勾需要给该驱动补上对 `RobotPastController.m_extantRobots` / `EmperorBot.sprite.renderer.enabled`
的双端读数（主机侧读原生字段、客机侧读产品 Past-scene 视图对象的 `renderer.enabled`）。

## #622 Bullet Past：**没有夹具**

```
$ ls tests/fixtures/boss-presentation-bullet-past-room/
no bullet-past fixture
```

现有 `tests/fixtures/*`（pilot / hunter / robot / convict 四个 `*-past-room`）不含 Bullet Past。
`grep -rln 'Agunim\|BulletPast' tests/fixtures/*/*.cs` 只命中
`boss-presentation-gunon-room/RealPlayBossPresentationGunon.cs`（那是 Gunon 本体，不是 Past 场景）。
第 3 项要求「正常 Past 全段及后继 Boss 衔接」，需要新写一套 `fs_bullet` 夹具
（fixture.json + route.json + run.ps1 + 驱动源），属新建工作，不是既有夹具能复用。

## #616 双体：**没有双 Lich 夹具**

同样没有 Lich / Megalich / Infinilich 的 Past 场景夹具（`ls tests/fixtures | grep -i lich` 为空）。
第 3 项要「真实双端双体外观和最终生命周期/结局」，需要新写夹具。

## 本轮结论

- 第 3 项在三票上都**不因本轮工作而可勾**：一票夹具不覆盖判据，两票没有夹具。
- 补夹具是独立工作量，本轮不假称已完成；也不把「跑了某个窗口」当作三票的证据。
