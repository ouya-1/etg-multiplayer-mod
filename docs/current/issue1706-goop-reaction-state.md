# #1706 Goop恢复的传播与退场状态

2026-11-26，第十九轮，基线`49986576`，父票#9。候选`0ce9a5cb`，compat376/plugin0.376.0、wire255；只做安装资源/程序集只读核验及CLR，不实机、不部署、不发行，未用WINDOW。

## 原生缺口

原生GoopPositionData.totalOnFireTime同时供火、冰传播比较使用，并非旧适配器注释所说的仅视觉值。现役完整读取有该字段，但轻量cut读取、两种wire投影、RLE比较和接收转换均遗漏；RestoreBatch最终把0写回。快照安装会推迟已经达到原生门槛的传播。hasBeenFrozen在冰期结束设1，邻格传播以其为0作为条件；恢复会丢失这个门控。

HasPlayedFireOutro也是有玩家可见结果的已消费状态。既存格原生AddGoopedPosition可能清false，随后恢复又把缺字段的默认false写回；本已播完的退场分支可以再次发射。只保客机本地值也不正确：真实重新加Goop时host清false，新的baseline需要覆盖客机旧true。现役已经传输source remainingFireTimer，传输对应Outro状态保留快照时刻的分支消费状态，后续仍使用各端原生随机数；不宣称随机粒子相位同步。

独立Cecil核安装版38800方法体：totalFrozenTime只有赋零、无读取，不增传；elecTriggerSemaphore配管理器计数器用于局部电击BFS，不作为跨端持久标志。现有这两字段适配不在本轮回头重写。独核最初认为Outro只视觉可免同步，主线用现役fireTimer与重加路径反证后已修正结论。

## 候选

GoopCellRecord 21→26B：offset21保存原生float totalOnFireTime，offset25 bit0保存hasBeenFrozen、bit1保存hasPlayedFireOutro。原生冻结历史仅0/1，读出转布尔、还原为0/1；累计时间直接保float，不再增加原有50Hz剩余计时器量化误差。完整/轻量capture、Encode/Decode、SameCell与GoopWireCellToNative均接入，沿原GoopNativeWrite恢复。入口拒绝新增字段的非有限/负计时和未知flag，不在内部叠加校验。

现役每片40个独立run的公式保持，payload为40×27=1080B；chunk头34+校验4+封套36后1154B，小于1200。2560不同run仍应64片，MaxChunkParts不扩大。兼容号376隔开旧21B记录，wire字节继续255。

## 资源、证据与边界

只读三包成功绑定15个GoopDefinition，4个脚本引用未解析，不称全量资源完备。8个可燃定义igniteSpreadTime约0.01–0.20秒，唯一可冻Water Goop为0.10秒；Oil Goop为0.01秒。原生threshold在安装程序集已独核。资源最小快照位于TEMP/etgm-goop-resource-r19/goop-resource-fields-20261126-162036-270515.json，可重生入口正在制作。

初始timer/history阶段完整构建640源0错48警；此阶段不含Outro。最终源编译、实际原生分支CLR与负控、容量及旧电化/自燃回归待补。原#1685的503/0与两负控固定在历史提交，不重写；S3原67项2旧失败保持，不伪装全绿。

当前#1706 0/3（本轮+0），父#9 0/2（本轮+0）。没有实机、像素、接触伤害、网络年龄或全Goop通过结论。按现行规则最终源码合入后仅行政关闭子票，保实机R1未验。
