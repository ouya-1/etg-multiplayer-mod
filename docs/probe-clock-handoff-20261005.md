# 普通时钟与测试时钟交接

状态：仅离线验证，未启动游戏或部署正式插件；LOG1003-01仍开放。

## 现有实现与本轮修改

普通版本已有`src/EtgMultiplayerClock.cs`，产品`OnGUI`在面板分支前绘制系统时间。
本轮没有重复添加产品时钟，也没有修改产品DLL。

此前夹具在`Awake`早期设置`suppressSystemClock`，没有相应的生命周期恢复。
现在仅在夹具初始化完成并取得有效时间样本后接管显示，记录被接管实例及其原值。
停用、销毁、正常结束或实例替换时释放原实例；重复清理不再次覆盖它的状态。
重新启用后由新样本恢复测试时钟，不展示停用前的旧标签。

`CloseProbeLogs`先停止测试时钟再关闭日志。因此日志释放回调或释放异常发生时，
普通时钟的原值已经恢复。帧日志与测试标签仍使用同一次墙钟采样。

## 验证证据

| 检查 | 冻结批次 | 结果 |
| --- | --- | --- |
| 实际测试时钟方法及生命周期 | `build/probe-clock-20261005-082314-850` | 23项，8种定向变异检出 |
| 普通时钟绘制及接线 | `build/system-clock-20261005-082315-071` | 16项通过 |
| 实际日志关闭与时钟释放方法 | `build/probe-log-lifetime-20261005-082905-266` | 16项，7种定向变异检出 |
| 现有Abbey入口 | `build/real-play-20261005-082905-520` | COMPILE_ONLY，launched=0 |

时钟与日志关闭批次各5个冻结输入均已逐项复核SHA256，并与当前文件一致。
日志关闭测试使用真实的接管／释放／停止方法；原生Unity对象及GUI仍由边界桩替代。
变异明确覆盖缺少释放、原值丢失、实例替换、停用旧标签和日志关闭顺序等问题，
不以编译失败或无关异常充当检出。

| 当前文件 | SHA256 |
| --- | --- |
| tests/RealPlayClock.cs | E17F91D892F2305A9B78AB22B4934321477D9F8791550177F6B6F650D859DAD6 |
| tests/RealPlayProbe.cs | 3ABFB9F1382D6995A2FA2C177718FEE2E99E25E0BFE3C74CA76DFBE4E33969B1 |
| tests/ProbeClockTests.cs | 4B2AFA10B7919C6DDBC8B8FBF89C02223E2A756BF3BA410447EF7924416EA02C |
| tests/test_probe_clock.ps1 | 4C4F62086FC8C0E8771CB9AAAF6FA38F7705D097CA7D71FC8E7A9AF65D12A660 |
| tests/ProbeLogLifetimeTests.cs | 6A7CDDDE5E2F2F2C843A7FEF3B84F3139D3B82B726DA0D784FC2901F46246FCC |
| tests/test_probe_log_lifetime.ps1 | DF57901495DD3A88C00D2AC10E8F4E92DEF386ED1C9CEFCF350ED97FFDFF5EB4 |

当前产品p101仍为`9C98B2701ED7DDBF28B56FB5813F8566587109BE347AE860BB799F0407F86D45`；
编译回执的正式插件哈希仍为
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`。

## 尚未证明

未执行Unity生命周期或实际GUI渲染，边界桩不模拟Unity已销毁对象的全部语义。
不同分辨率、HUD、菜单、原生过场及真实停用／重新启用时的遮挡与重复显示仍待验证。
本次体验报告没有FPS、网络、GC或稳定性实测数据；76项全量报告均为未覆盖，
不能由编译或上述离线检查推导整项通过。提前实机取证尚未获单独批准，本轮没有启动。
