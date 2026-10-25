# 05 — 后续 Issue 的定位、同步方案与验收方法

本文是操作清单。它不替代每个 Issue 的实际场景、独立测试和证据。

## 1. 开工：先固定版本与范围

1. 读取实时 Gitea Issue、评论和最新提交；核对本地 HEAD、`origin/main` 与候选源身份。
2. 记录本票是主分支已有通道的缺口，还是未合入分支的新工作。公共 Boss 音乐 `0xCF` 的版本区别见 [02](02-音乐系统.md)。
3. 明确场景：哪个角色/武器/敌人/房间、主机还是客机触发、是否同层同房、是否重连或换层。
4. 先写“未验证”而不是“没有”：源码未命中可能只是因为字段在 prefab、动画或 Bank。

## 2. 定位原生调用链

### 2.1 从一个症状反查

按顺序搜索：

```text
事件名（保留大小写，也检查 Play_/play_/Stop_/stop_）
→ 包含该字符串的字段/方法
→ 方法调用者、协程、动画 callback、PlayMaker/AkEvent trigger
→ source/owner 与真正的 emitter
→ start 对应的 stop/action/destroy/flush
→ 当前 Mod 是否已有 hook/重放/网络消息
```

如果只有表现症状没有事件名：

- 从实体组件查 `ActorAudioEvent[]`、`AudioAnimatorListener`、`AkEvent`、`AkAmbient`。
- 从对应 Gun/Projectile/BulletBank/intro/death controller 查序列化音频字段。
- 查 `Switch`、`RTPC`、`Stop_`，不要只查 `Play_`。
- 查 Unity `AudioSource` 和 PlayMaker，避免把非 Wwise 路径误判为 Wwise 丢包。

### 2.2 记录一张最小事实表

| 字段 | 要回答的内容 |
| --- | --- |
| 业务 owner | 哪个玩家/敌人/道具/房间拥有这次事件 |
| 原生调用点 | 精确 `decompiled/file.cs:line` |
| emitter | 实际传入的 `GameObject`，包括 SoundChild/GameManager/PrimaryPlayer |
| 事件/参数 | 字面量、动态拼接或序列化字段；Switch/State/RTPC 另列 |
| 类型 | one-shot、loop、stop/action、音乐状态、Unity AudioSource |
| 生命周期 | 创建、移动、停止、死亡、禁用、换层、重连 |
| 客机原生路径 | 同一方法是否执行；若执行，为什么仍缺声 |
| 当前 Mod | 精确 `src/file.cs` 与通道；是否主基线已包含 |
| 同步决策 | 本地保留/自然重放/状态同步/事件通道 |
| 证据边界 | 静态/离线/原生调用/voice/人耳，不能混写 |

## 3. 选择最小同步方案

### A. 本机保留

适用：UI 点击、菜单导航、本地音量、焦点/暂停反馈、只与本地 HUD 有关的声音。

### B. 自然重放

适用：客机已经执行同一动画事件、真实 Gun、世界交互或 Boss 协程。要验证 emitter 与 Switch 配置也一致，并避免现有捕获再次转发。

### C. 权威状态驱动

适用：房间敌人音乐、Boss 音乐当前曲目、持续 loop、RTPC 连续状态。重连时收敛到当前状态，不补历史。

### D. 专用事件通道

适用：客机确实没有原生调用且需要一次性世界声音。带上 owner/lease、位置、事件、幂等 ID 和作用域；若未来可能持续，先设计 stop。

完整合同见 [04-联机同步设计.md](04-联机同步设计.md)。

## 4. 常见诊断反例

| 症状 | 不应立即下的结论 | 先查 |
| --- | --- | --- |
| 客机画面有动画但没声音 | “主机没发包” | 客机是否执行动画 callback、源是否被 quarantine、emitter 是否注册 |
| 收到 ACK 但没声音 | “Wwise bug” | ACK 只代表存储；查播放消费、Bank、位置、事件有效性 |
| 有 `PostEvent` 日志 | “声音通过” | native 返回、后续 voice、实际曲目/emitter、人耳 |
| 只有 loop 不停 | “start 丢失” | stop 是否迟到/缺失、owner 是否换租约、Flush/销毁是否执行 |
| 所有 Boss 都播 Gull | “Boss 曲名表错了” | 专属通道的 flags/EnemyGuid 身份门控 |
| 同一房间两端 loop 不同 | “网络丢事件” | 原生 active side 的局部随机选择 |
| 某字段叫 ambient | “环境音乐” | `customAmbient` 可能是光颜色，不是音频 |
| 字符串 hook 已安装 | “所有音频被覆盖” | 数值 AkEvent、Unity AudioSource、RTPC、脚本直发均在别处 |
| 客机移动 emitter 偏离 | “网络坐标错误” | 原版 2D 投影把 Y 映射到 Wwise Z，检查是否重复/漏做转换 |
| 换层后全静音 | “所有事件都丢了” | `FlushAudio`/`FlushMusicAudio` 的全局 Stop 与重建基线 |

## 5. 证据分层

### L0：静态源码

证明方法、字段、条件和调用关系；不证明该场景运行到达，也不证明声音可听。

### L1：离线协议/逻辑测试

可证明编码、顺序、过期拒绝、幂等、生命周期账本；不能证明真实 Unity/Wwise 接受。

### L2：真实调用点观察

证明某端真实进入 `PostEvent`/`SetSwitch`/音乐 controller。比 ACK 强，但仍不等于 voice 或可听性。

### L3：Wwise voice 观察

可结合 `GetPlayingIDsFromGameObject` 等接口观察同一 playing ID 是否持续存在。#332 的实机经验指出：本机 `GetSourcePlayPosition` 对观察样本全部返回 `AK_Fail`，所以“播放位置不推进”不能直接当无声。具体检测方法需在该 Issue 当时环境重新验证。

### L4：可听性/双端对照

人工听辨或双端录音，检查事件、曲目、起停、空间、重复、遗漏与延迟。voice 存活仍不等于人耳可听性终验。需要时按相同时刻配对，两端时钟原点不同，不能按截图/样本序号硬对齐。

## 6. Issue 验收建议

按适用范围选择，不机械要求每个本地 UI 音都做完整双端录音：

- [ ] 原版调用、emitter、事件/参数与生命周期有行号证据。
- [ ] 客机是否已有原生重放已经查清，无双播。
- [ ] 本地 UI/设置未被误同步。
- [ ] owner/池化/换层/重连/断线后的身份与清理有测试或明确未覆盖。
- [ ] start 与 stop、Switch/RTPC 的顺序被验证。
- [ ] 网络 ACK、播放尝试和实际 voice 分开记账。
- [ ] 对关键声音有真实场景的声音证据；缺样本写 `UNOBSERVED`/`NOT_REACHED`。
- [ ] 静态文档和离线测试没有被写成产品验收通过。
- [ ] 性能观察区分音频捕获、网络队列、序列化、Wwise 本机和测试探针成本。

## 7. 本文不能替代的资源级调查

如果 Issue 需要回答“这个事件到底选了哪个样本/为什么音量不同/Bank 是否有这个事件”，还需要只读 Unity 资源、SoundBank 元数据和必要的音频取证。现有 `tools/audio_inventory` 可做元数据候选清点，但其 README 明确：它不是同步覆盖、网络验证、播放验证或产品验收。

本次任务未解析 Bank 内部结构、未导出音频、未启动实机；这些都不能写成“全部声音已验证”。
