# #1706 Goop恢复的传播与退场状态

2026-11-26，第十九轮，基线`49986576`，父票#9，实际PR1708。最终组合`ac9ca14c`，compat376/plugin0.376.0、wire255；只做安装资源/程序集只读核验及CLR，不实机、不部署、不发行，未用WINDOW。

## 原生缺口

原生GoopPositionData.totalOnFireTime同时供火、冰传播比较使用，并非旧适配器注释所说的仅视觉值。现役完整读取有该字段，但轻量cut读取、两种wire投影、RLE比较和接收转换均遗漏；RestoreBatch最终把0写回。快照安装会推迟已经达到原生门槛的传播。

HasPlayedFireOutro也是有玩家可见结果的已消费状态。既存格原生AddGoopedPosition可能清false，随后恢复又把缺字段的默认false写回；本已播完的退场分支可以再次发射。只保客机本地值也不正确：真实重新加Goop时host清false，新的baseline需要覆盖客机旧true。现役已经传输source remainingFireTimer，传输对应Outro状态保留快照时刻的分支消费状态，后续仍使用各端原生随机数；不宣称随机粒子相位同步。

独立Cecil核安装版38800方法体：totalFrozenTime只有赋零、无读取，不增传；elecTriggerSemaphore配管理器计数器用于局部电击BFS，不作为跨端持久标志。现有这两字段适配不在本轮回头重写。独核最初认为Outro只视觉可免同步，主线用现役fireTimer与重加路径反证后已修正结论。

初稿另怀疑hasBeenFrozen丢失会允许再次冻结。主线发现IsFrozen没有原生false写入，独立全程序集确认唯一写入是FreezeCell=true；冰期结束的hasBeenFrozen=1仍伴随IsFrozen=true，邻格!IsFrozen已经拦截。故“历史1而未冻结”的合成状态不可冒充实机可达故障；本轮撤销新增历史wire字段与相关故障断言，不为冗余状态扩协议。原有字段/旧接受保持。

## 候选

GoopCellRecord 21→26B：offset21保存原生float totalOnFireTime，offset25保存0/1的hasPlayedFireOutro。累计时间直接保float，不再增加原有50Hz剩余计时器量化误差。完整/轻量capture、Encode/Decode、SameCell与GoopWireCellToNative均接入，沿原GoopNativeWrite恢复。入口拒绝新增字段的非有限/负计时和非法布尔字节，不在内部叠加校验。

现役每片40个独立run的公式保持，payload为40×27=1080B；chunk头34+校验4+封套36后1154B，小于1200。独立执行确认2560不同run仍为64片，MaxChunkParts不扩大。4096解码格与2560不同run的容量关系在基线已存在；未取得真实chunk超64片证据，不据理论多层组合追加防御或扩大本票。兼容号376隔开旧21B记录，wire字节继续255。

## 资源、证据与边界

只读三包成功绑定15个GoopDefinition，4个脚本引用未解析，不称全量资源完备。8个可燃定义igniteSpreadTime约0.01–0.20秒，唯一可冻Water Goop为0.10秒；Oil Goop为0.01秒。原生threshold在安装程序集已独核。可重生入口为tests/GoopReactionResources.py；独立重生含freezeLifespan的最小快照为TEMP/etgm-r19-goop-resources-freezelifespan-325b81a454bf4ca4ace6a4ccdb6fa71c.json。

组合ac9ca14c完整构建640源0错48警，scratch已清；含最终两个字段及并行主线。独立专项558/0，涵盖实际full/light读取、codec、RLE、RestoreBatch、原生火冰传播/火退场分支、自燃/电化和2560不同run容量。去累计值负控编译成功、7条相关断言失败；去Outro为4条；去RLE比较为2条，均测试退出1，未把编译失败算有效负控。原生累积先由摘取分支运行产生，火退场保原生寿命/fade门；冻结驱动只取冻结分支，外层循环/邻居存储、随机抽样与粒子计数仍是夹具，不称完整LateUpdate或Unity执行。

Hello兼容30/0、native-dirty47/0和opcode定向负控通过。原#1685的503/0与两负控固定在历史提交，不重写；本轮S3对4ec6c88f实际执行67项，仍是P301_install_withheld_on_dropped_cell与R1_claim_lifecycle两项旧失败。两次执行均保原结果，不伪装全绿。历史schema只作STATIC_ONLY对照，不声称旧21B基线经过新夹具行为执行。

PR1708已合`137c1915`，服务器已回读；#1706 2/3（本轮+2），S1/S2离线条件成立，按“源码已合入、实机未验”行政关闭；父#9 0/2（本轮+0）保持开放。没有实机、像素、接触伤害、网络年龄或全Goop通过结论，R1未勾。合入并行变形修复后的d8355dc4另经640源0错48警组合编译，旧独立证据不改写。

## 当前复跑入口

先用只读提取器生成新的资源JSON；随后将其传给专项夹具。输出目录必须为本次独占TEMP目录，旧记录不覆盖。`GameDirectory`为游戏父目录，`SourceDirectory`为当前候选src，`NativeDirectory`为主仓decompiled。UnityPy是只读提取依赖，不是游戏运行入口。

```powershell
python -I -B -X utf8 tests/GoopReactionResources.py --game $gameDirectory --unitypy-path $unitypyDirectory --output $resourceJson
pwsh -NoProfile -File tests/test_goop_electrified_restore.ps1 -GameDirectory $gameDirectory -SourceDirectory $sourceDirectory -NativeDirectory $nativeDirectory -ResourceJson $resourceJson -OutputDirectory $outputDirectory
```

定向负控分别使用`-DropTotalOnFireTime`、`-DropFireOutro`、`-IgnoreReactionRleComparison`；必须先编译成功，再观察对应传播、退场或RLE行为失败，编译错误不能充作有效负控。旧自燃/电化开关仍保留。
