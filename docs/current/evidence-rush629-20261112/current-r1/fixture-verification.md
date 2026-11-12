# 付款夹具维护核验

`verify-rush629-fixed-fixtures`独立Opus静态核：6次Read，5源码+1维护diff（含最终SendMessage为7工具调用），无shell/执行/写入。`confirmed`限维护结构；本核未读执行调用，因此“本轮实际外传255/262/0.262.0”单独`unverifiable`，由执行证据核接续，不将静态当实跑。

候选`4792d5e2fd06e1088c3150b8516e9817b020db71`，修前`a334bb47`；身份/clean/editor停止由编排方提供。对照主控导出的`rush629-fixture-maintenance.diff`，不以new file代原对照。

1. `tests/BossRushPaymentTests.cs:194–305`保2接线+8×5客户端+12原host/free/旁路/发车Check=54。27–41记录ShowInfoBox；186–192用非零XYZ；224–233查恰一调用、原中英实参、同transform、XZ不变/+2Y/5f。付款/host/free逻辑保留，提示观测从列表迁移为调用。真实Harmony仅作用于fake电梯/账户。
2. `tests/test_bossrush_payment.ps1:22–49`引真实0Harmony并编完整产品FoyerBossRush，不是切片；28–38两个mutation仅改Out副本且要求唯一目标。49要求compile0，53–56要求54条检查及完整summary。61–76保原两具名FAIL；新增2phase×4余额的8提示FAIL要求run1且恰8失败。编译异常不能充负控通过；19–20保调用不等像素。
3. `tests/BossRushPaymentNativeIlTests.cs:46–90`原9 native检查未改，94–166共13 candidate，总22；114–156以InfoBox文本/相对索引局部参数IL代旧退役列表检查。128–137只排除列出的直接调用，不证明传递无副作用。35–42接独立expected参数，162–166与候选常量比较，非候选自比；167–168保两条UNVERIFIABLE。
4. `tests/test_bossrush_payment_il.ps1:5–7`三个expected必填，22–24记参数及非CFG边界，38–39实际传入程序。旧无expected调用不再满足合同，不能说向后兼容。
5. `tests/FoyerBossRushTests.cs:20–32/86`只补Vector3/Unity Transform/InfoBox fake/elevator.transform，旧断言不改；本轮不声称该fixture已实跑。

未发现维护范围相矛盾的具体改动。本核没有独立读旧foyer runner的hash段；其不运行及真实结果由checker记录。编译、54/22实际通过、原生付款、CFG及可见像素不属此静态结论。
