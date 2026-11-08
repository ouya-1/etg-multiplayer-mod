## 最小联机射击夹具登记

- 关联 Issue：#619
- `test_id`：`boss-presentation-ship-shot-room`
- 专属夹具目录：`tests/fixtures/boss-presentation-ship-shot-room/`
- 专属观察器：`RealPlayShipShotSync.cs`
- 目标楼层：0（过去场景）；场景 `fs_pilot`；
  Boss GUID：`b98b10fca77d469e80fb45f3c5badec5`（BossFinalRogue）。
- 路线：`past-scene`，与 `boss-presentation-pilot-past-room` 相同的进场景方式。

## 这个夹具回答什么

只回答一件事：**客机发出的弹丸有没有进入 0x77 玩家射击通道、主机有没有收到。**

完整 Past 夹具要等 boss 出场 + 打完 5200 血才读得出这件事，
一轮 10 分钟以上，中途任何窗口扰动都白跑（w63/w67/w68 三窗都栽在这上面）。
本夹具进 `fs_pilot` 后不集结、不登船、不击杀：客机反射调用
`PlayerSpaceshipController.FireBullet` 30 秒，直接读产品自己的
`playerShotFramesSent` / `teammateShotsCreated`。

## 判据

四条一起报，缺一条不算通过：

```
clientSend   客机 playerShotFramesSent
hostRecv     主机 teammateShotsCreated
hostSend     主机 playerShotFramesSent
clientRecv   客机 teammateShotsCreated
```

`status=PASS` 要求 `clientSend > 0 && hostRecv > 0`。
只看「主机发的能到客机」会把客机上行不通判成健康 —— 那是 w63 的教训。

## 边界

- 本夹具**不**验收 boss 表现、死亡演出或结局；那些仍归完整 Past 夹具。
- 反射调用 `FireBullet` 只替代输入层（`PlayerSpaceshipController.Update` 的
  `m_isFiring` 只读真实按键、不看 `forceFire`），弹丸生成与发包走的是产品真路径。
- `damageEnabled: false`：本夹具不打 boss，只测通道。
