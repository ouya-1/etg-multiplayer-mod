# 敌人血量 Wire 编码分配复核（2026-11-22）

关联 #1381，基线 `origin/main` `588749ec`（compat335/wire255）。#240已解决血量同步语义；本范围只审0xC2编码成本，不改布局、模式、接收时序或兼容号。

旧 `EnemyHealthWire.Build` 对magic和每条记录的id/current/max/seq共分配5个临时 `GetBytes` 数组，再复制到返回包。候选改为现有 `ProjectileWire` 小端写入器，包形状仍为8B头、14B记录、每包82条。

## 验证

`tests/test_enemy_presentation_wire_allocations.ps1` 对实际产品codec与writer执行。敌人血量夹具以固定0xC2常量/字段偏移为锚，单条和82条三种mode均逐字节对照原 `BitConverter.GetBytes` 编码；检查合法id 0及边界、字段位模式、严格长度、错误版本/magic/type/mode/count、尾随字节、NaN/Infinity和越界读取。血量codec 3663项、laser 194项、VFX 73项均无语义失败。

同一x64 Framework CLR、4096次：

| 调用 | `origin/main` | 候选 | 返回包基线 |
|---|---:|---:|---:|
| 血量单条 | 851,968 B | 196,608 B | 196,608 B |
| 血量满批82条 | 47,972,352 B | 4,849,664 B | 4,849,664 B |
| 血量Validate满批 | 0 B | 0 B | 0 B |

同一夹具在origin/main语义0失败、分配2项失败；候选语义0失败、分配0项失败。分配包含返回包，不声称网络整链零分配或实机帧时收益。

完整候选编译：551源、63 PNG、18引用，0错误99警告，生成物由入口清理。未启动游戏、未部署或发行。未用WINDOW，N/T不适用。

## 边界

#240原实机证据与历史失败保留；本候选只减少编码临时数组。不是敌人血量双端时序、健康条绘制或全敌人同步验收。
