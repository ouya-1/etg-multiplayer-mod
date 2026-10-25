# #114 Gunon 原生双端夹具登记

- test_id：`boss-presentation-gunon-room`
- Issue：#114；Goal：#329
- 候选路线：`past-scene`，主机原生 `LoadCustomLevel("fs_bullet")`，客机只跟随产品楼层同步。
- 严格实体：`39dca963ae2b4688b016089d926308ab`；禁止 Agunim fallback。
- 固定 run seed：`892748981`，仅作运行输入；Gunon 不属于主线 Boss seed 三选一表，seedBaseline=`not-applicable`。
- 继承 #84 的真实角色射击、伤害、100 HP 夹具上限与双端收据。
- 编译/启动成功不等于演出通过；原生结局、双端表现、回收和性能分别验收。

## 2026-10-25 R32 实测边界（候选 C012770B…，Derringer 378）

- 整轮：`result.json status=PASS`，`GUNON_FIXTURE_STATUS NATIVE_OBSERVED_REVIEW_REQUIRED`，退出码 0。
- 双端观测：A `deathFrames=1629`、B `deathFrames=1665`，`endingObjects=2`；
  B `exits=1 endingFailures=0`，`retiring disposed=1 mismatches=0 active=0`。
- 击杀耗时：Derringer 378 为 24.1s（R28 26.5s / R30 24.1s / R31 25.4s）；
  旧 Mask_Gun 338 为 10–12s，压不住约 14.9s 的原生死亡演出，故夹具改用可配置枪参数。
- `postdeath` clip 在原生动画库中不存在（R28 双端库转储），N1 只要求 death 族；
  不得以 postdeath 帧数判定产品缺陷。
- 主机不跑 replay lease，其 N4 是「原生身体已回收」；客机 N4 是「replay 退出 + 账本恰好回收一次」。
- N3 材质/拖尾、N5 可听性仍 UNOBSERVED，需要逐帧画面与音频证据；本夹具不作通过结论。
- 性能（R32，loading 行剔除）：整局中位 5.5ms，p95 A 8.1ms / B 9.3ms；
  死亡演出窗口中位 7.2/7.1ms，p95 9.2/8.9ms，各 1 帧 >33ms。未启用 mod 开/关对照臂，
  因此这些是绝对帧时，不是性能回归对比。
- R31 同候选曾报 `RUNTIME_EXCEPTION A`：原生 `AgunimIntroDoer.OnDestroy -> ModifyCamera`
  在退出销毁时解引用 `cameraPoint.gameObject`（decompiled/AgunimIntroDoer.cs:135-153）。
  R32 同一候选未复现。该异常属 Past 场景原生 teardown，runner 门槛未放宽，R31 仍记为整轮 FAIL。
