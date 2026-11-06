# #613 合体后幼龙纯表现候选

关联 #332 / #93。基线 `54c65059`，独立工作树；不修改 Claude Code 会话 `7ce0d51c-08e6-417f-9a71-7b478333f34a` 的主工作区，不合并、不部署、不启动原生游戏。

## 产品范围

原生 `BabyDragunController.BecomeEnemy` 先把 `PlayerOrbital` 脱离玩家，再启用飞行、攻击与分段路径。这个附属体没有 `AIActor` / `HealthHaver`，旧登记到 `enemyStates` 的路径不能生成其复制体。

- 转换前读取真实 orbital 与已有 `companionLocalLive` target 匹配的 itemId / key，转换后发送 birth、head+segments 的绝对世界姿态、sprite/flip/scale/HeightOffGround/Z 和最终 terminal。
- 不写死物品 450，不按角色猜 owner slot；只采用既有持有者 `CompanionOwnerSlot`。已有 source-less entry 可供真实 itemId/key，但缺 entry 不猜身份。
- 客机只创建 `tk2dSprite`，不实例化原生幼龙 prefab、不启动幼龙 AI；转换 birth 按实际 slot/key 退休旧同伴副本，合体前 `0x9E` 保持。
- birth 用真实 `DraGunController.ParentRoom.area.basePosition` 绑定观看域，离房隐藏、回房显示。主机不因幼龙飞出合法 Dungeon cell 或主玩家离房发送 terminal；只按原生 controller 销毁、换层/会话清表终止。
- 候选 `0xF4`、协议 202 / `0.202.0`，State / ReliableNoNagle。birth 36 字节，姿态 24+32×部件数，最多 21 部件；各独立候选不能混装，最终整合重新核号。

## 证据与未验

独立静态核验与独立命令验证分开。最终 baby-4 的 wire 33 项、capture 32 项实际通过，退出码 0；全产品 compile-only 391 个源、63 个资源、退出码 0。capture 夹具编译真实产品 partial，不以禁词检查、复制实现或只跑 wire 代替产品执行。

静态复核指出并修正过真实缺陷：按飞行坐标查房会误退休/隐藏、首次同房 birth 的 root 保持 inactive、prefix 尚未设置原生 Parent 时误取房间。现在 postfix 读取实际 `baby.Parent`，没有查找 fallback。旧静态反驳不改写成实机失败或通过。专项旧失败也保留：PowerShell if 缺 block、编译输入缺 ReliableStream、已取消量级上限的旧断言未更新；最终实际 CLR 后才记录通过。

本轮只覆盖主机实际转换且能关联到现有真 orbital entry 的源码路径。remote-owned 幼龙与 BabyGoodMimic 创建者是否及时有正确的 key/owner、真正合体/金化、分段材质和原生副作用、离房/换层与四人回归仍缺原生证据。不能把新增纯表现通道当作整票或全同伴同步完成。

未用 WINDOW，无虚构 N/T 或双端配对记录。所有输出仅本工作树独占 `build/`，不触碰 `local/`、游戏资源、正式插件、存档配置、他人进程或 `.codegraph/`。
