# #334 勾选复核（2026-11-03）

关联 [#372](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/372) 子项 #334。
文档本体已在 2026-10-25 提交（`49e648cd docs: add original audio mechanisms and multiplayer sync
guide refs #334`），本轮**逐条核对验收条件**，不是只看规模。

## 验收条件逐条核对

| 条件 | 证据 | 结论 |
|---|---|---|
| 覆盖 Wwise/Unity 生命周期、定位与监听者、音乐状态机、动画音频、角色/武器/弹丸、敌人/Boss、环境/UI | 七份文档 80 KB；`06-源码索引.md` 的第 2–7 节正好是这张表：核心 API / 音乐控制器地图 / 动画事件地图 / 枪弹丸与敌人 / 世界声 UI 与本地设置 / 当前 Mod 文件索引 | 成立 |
| 区分一次性事件、循环/停止、Switch/State/RTPC、音乐回调与资源生命周期，给出**文件及行号证据** | **173 处行号锚点**（`AkSoundEngine.cs#L1037-L1043` 形式） | 成立 |
| 说明哪些由已有游戏状态自然驱动、哪些需要网络事件，哪些已有实现及其验收边界 | `04-联机同步设计.md` 开篇判定流程树（只服务本机 → 客机已有重放 → 状态驱动 → 才补事件通道）；`2.1` 末段「不能推定的覆盖」逐项列出未覆盖面 | 成立 |
| 提供后续 Issue 可直接使用的定位索引与同步设计边界；不把静态探索写成实机验收 | `06-源码索引.md` 九节含「可复现的静态检索」与「检索不能回答什么」；`README.md §2` 明写「不声称可听性验收通过」 | 成立 |

## 关于行号统计口径

用 `grep -oE '\.cs:[0-9]+'` 统计会得到 **0 命中**，因为这些文档用的是 GitHub 式锚点
（`[AkSoundEngine.cs](../../decompiled/AkSoundEngine.cs#L1037-L1043)`），不是 `AkSoundEngine.cs:1037`。
本轮抽查两处：

```
decompiled/AkSoundEngine.cs:1037-1043  →  public static uint PostEvent(string in_pszEventName, GameObject in_gameObjectID)
decompiled/AkSoundEngine.cs:1900-1911  →  public static AKRESULT SetState(string, string) 等
```

两处都精确落在对应重载上。统计口径问题不代表缺证据。

## 边界

- 文档明确标注的「覆盖」范围是**反编译 C# 可发现的全部发声 API 族**，不等于逐个解析
  prefab / 动画资源 / SoundBank 容器 / 音频波形 / 运行时混音。
- 文档基线为 `01b72f01`；其中引用的 0xCF 公共 Boss 音乐通道当时在 `feature/...-329`
  分支，已明确标注「不在主基线中」。该通道现已在 main（`f857b2be`），文档标注未改，
  属于历史事实记录，不影响本票验收。
- 本票是文档票，**没有实机验收含义**；相关实机边界由 #372 其他子项承担。

## 本轮产物清理

只新增本文，无运行副本。本轮其他窗口见
`issue332-gorgun-six-dimension-20261103.md` 的清理节。
