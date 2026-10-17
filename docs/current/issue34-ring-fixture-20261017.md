# #34 Chancebulon ring 独立夹具交付

用户要求：“若需要新写测试夹具，你先写好一份。”
本轮因此先补#34的独立入口，而不是只在恢复方案里写“以后新增”。

## 范围

实现基于main `2aad627f60da2f1144b943f6fbcb7c2e9d75fd80`及已有#35夹具。
只有测试/接线/用例配置和文档变化，没有产品源码修改、游戏启动、永久部署或发布。

本票开发范围已登记于Gitea评论3946；恢复明细为评论4020。独立核验结果见下节。
交付提交为`23a38481dc8cdba0e54bc6af3880309a7c5330ea`，已同步origin/main。
本票交付评论4037已逐字回读，正文SHA256为
`D9AFCCBB28EEAB78531C25B4A996B6C9A6FB60B4D29BCD79D288A32D34A8A3BE`。
这是本轮开发交付身份，接手跑原生时仍须重新冻结源绑定产品候选。

| 文件 | 改动 |
| --- | --- |
| `tests/RealPlayChancebulonInstance.cs` | 复用原版根/bank，增加ring模式及独立检查/证据 |
| `tests/test_chancebulon_ring_native.ps1` | 新增#34独立Motion/Performance入口 |
| `tests/test_chancebulon_ring_options.ps1` | 新增参数、路由、资源/ID结果及序列化离线检查 |
| `tests/projectile-instances/chancebulon-ring.json` | 独立准入、命令和未覆盖，仍要求native+performance |
| `tests/RealPlayProbe.cs` | 本票最小模式路由 |
| `tests/RealPlayProjectileInstanceArena.cs` | ring独立场地准入，不改变场地尺寸 |
| `tests/run_real_play_probe.ps1` | 本票最小参数透传/准入 |

每组仍是18环点+2侧点+1mouth，共21发。真实`ChancebulonBouncingRing1`、bank、原生伤害碰撞
与完整弹组不裁剪；mouth原命令/验收保留。ring的资源、尺寸、身份、源端期望轨迹、终止和客机可见
单独记录。Motion输出两端LateUpdate刚体逐ID同机Stopwatch轨迹，Performance不采逐弹轨迹。

## 独立核验

实现方Franklin只做实现/静态自查；独立核验者McClintock实际运行离线检查与完整开发编译，
未发现需退回实现者的确定缺陷。主协调已回读实际命令/输出，复算七文件SHA并核对清理。
结论为`PASS_DEVELOPMENT_REVIEW_ONLY`，不是原生、同时间几何或性能通过。

| 实际检查 | 结果 |
| --- | --- |
| ring options | 35项，0失败，exit 0 |
| mouth options兼容回归 | 7项，0失败，exit 0 |
| 共用FullSerializer归一化小程序 | 真实C#5编译/CLR执行均exit 0；嵌套mouth载荷保持 |
| 完整RealPlayProbe开发编译 | 49编译单元、18引用，exit 0；2条既有CS0252警告 |
| 七文件输入/清理复核 | SHA全部一致，无剩余生成C#/EXE/DLL |

实际输出目录为`build/issue34-independent-20261017-114809-723/`。
`review-result.json`的SHA256为
`6A5A48C1F56B1B3966AE4381940D32113F0853B244ECD13AAF23426410E5B8CD`。
同目录保留`review.md`、options实际命令/输出、`compile/compiler-command.txt`、
`compiler-raw.txt`及输入、引用、清理回执；大型本机审计和生成物不提交Git。

实际执行：

```powershell
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$r = '.\build\issue34-independent-20261017-114809-723'
& $pwsh -NoProfile -File .\tests\test_chancebulon_ring_options.ps1 -Out "$r\ring-options"
& $pwsh -NoProfile -File .\tests\test_chancebulon_mouth_options.ps1 -Out "$r\mouth-options"
& "$r\compile-probe.ps1"
```

完整编译沿用runner的实际C#5命令、完整引用和guard截取规则，但不执行原生runner。
三份本轮C#取下表磁盘输入，其余46项取固定基线HEAD，明确排除
`RealPlayProjectileInstance.cs`、`RealPlayBashelliskPressure.cs`的#33 WIP。
引用的既有`build/EtgMultiplayerMod.dll` SHA256为
`875E430304E17379407DC0AB0BF8E3FE09DACB1B598A08F9D03833399C35088D`；
本轮未重建产品，不把该引用称为新冻结的源绑定原生候选。
生成探针989184字节，SHA256为
`59269CEE346A5CE4845E3873956730FBF19049008A23C976666329BED08993EA`，记录后已删除。
警告位于HEAD既有`RealPlayPickupHotfix.cs:79`和`RealPlayFullRun.cs:4046`；
中文警告文本经本机管道解码有乱码，保留实际收到文本，不补造原始字节。

| 被核验的文件 | SHA256 |
| --- | --- |
| `tests/RealPlayChancebulonInstance.cs` | `F78ED8186BB83738464871A33FD8611EB261EB74D931C360F202746B2A75B12A` |
| `tests/test_chancebulon_ring_native.ps1` | `60B2FDA8BAA9B78ABE93670DD3CF1BAEB2D22178A012A94267697D68974FF336` |
| `tests/test_chancebulon_ring_options.ps1` | `DDC70030899C7B5D9E458155F3DF6F0F08E26923C761613DF7AA697F5573841E` |
| `tests/projectile-instances/chancebulon-ring.json` | `96FB5BD8D6796CFF444EA593C43314113494A8086C33AF8A63F4B4C3AEE5087A` |
| `tests/RealPlayProbe.cs` | `04324DF4B8F48746DFD4E9FF4176BB12D7E2324EEF70A186BE21704C5894A8E0` |
| `tests/RealPlayProjectileInstanceArena.cs` | `AF37DA15FF5D6F5FE8F73D6C1F0D2689AE988B3F39D77CECEB70383F4243EEB2` |
| `tests/run_real_play_probe.ps1` | `8891795580A8C762377CF0B7703D75FAB5068D3C22F0A5BD5EE750EA1DFF8479` |

case文件的`wired_not_run`仍表示尚未原生；其中接线时“未编译/离线/原生验收”的文字是
实现阶段边界，本节追加真实开发核验，不改写被冻结输入或将准入字段当验收。

## 清理

mouth临时C#/EXE为9307 -> 0字节；完整编译50份复制/生成C#及1份DLL为2493171 -> 0字节，
合计2502478 -> 0字节。清理前核绝对路径、祖先重解析点、进程及实际消费者，只处理本次build子树。
主协调复核51个编译删除路径均不存在，整个输出树无生成C#/EXE/DLL。
保留身份、脚本、必要实际输出/轻量回执及两份合计2120字节的合成TSV，总留存1011335字节。
没有操作local、游戏资源、正式插件、存档或配置；未启动游戏，核验结束无本轮游戏/编译器进程。
两个后台代理交付接受后已正常关闭。

## 接手命令

以下三条命令分别使用不同的全新build子目录。`$ProductPath`必须是接手方重新冻结的源绑定候选，
不是本次文档盘点时的旧DLL；本轮没有执行下面两条原生命令。

```powershell
& .\tests\test_chancebulon_ring_options.ps1 -Out $Out
& .\tests\test_chancebulon_ring_native.ps1 -Measurement Motion -Groups 1 -Seconds 20 -ProductPath $ProductPath -Out $Out
& .\tests\test_chancebulon_ring_native.ps1 -Measurement Performance -Groups 16 -Seconds 20 -ProductPath $ProductPath -Out $Out
```

夹具增血为测试场景内1000，记录并恢复角色原值，不改正式角色配置；增血诊断不是正常难度验收。

## 未覆盖

- 本入口的真实双端原生运行、实际伤害/特效观感及流畅性尚未验收。
- 尚未实现同时间主客几何比较器；ID集合一致、每ID有轨迹不等于同时间几何一致。
- 原生提前终止的弹丸，其后续展开/起伏/压缩阶段必须明确未观察，不能算三次都已完成。
- Performance的实际负载和p50/p95/p99/max、>50ms帧、GC仍待后续原生采样与接受判断。
- ring解析器正负控使用合成记录；FullSerializer小程序不是Unity实时对象图或原生资源样本。

`NATIVE_OBSERVED_REVIEW_REQUIRED`不等于通过；`issueClosureEligible=false`与
`closure_requires=["native","performance"]`保持。本轮不关闭#34，也不以#35通过代替本票。
