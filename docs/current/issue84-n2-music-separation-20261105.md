# #84 N2「动画/移动/战斗音乐分开」：Meduzi 原生只有一段战斗曲（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N2 行「动画/移动/战斗音乐分开；实际播放、重复与停止待验」。

## 票面这一格在问什么

「动画 / 移动 / 战斗音乐**分开**」——即这三段是否各有各的音乐、彼此不串。
如果一个 boss 只有一段战斗曲，那就不存在「分开」这件事，该格应按「不适用」处理，
但必须证明「真的只有一段」，不能靠没听到就说没有。

## 证据一：Meduzi 自己的代码里没有任何音乐事件

`decompiled/Meduzi*.cs` 共 12 个文件，检索 `Play_MUS` / `AkSoundEngine.PostEvent` / `music`：

```
零命中
```

对照：`GatlingGullIntroDoer.cs:215`、`MetalGearRatIntroDoer.cs:115/146` 这类 boss
是**显式**写死自己的主题曲的。Meduzi 没有这一类调用。

## 证据二：它的入场音乐走通用默认值，而那正是战斗曲

`MeduziIntroDoer` 不覆盖 `BossMusicEvent`，也不覆盖 `OverrideBossMusicEvent`，
所以走 `GenericIntroDoer.cs:555-565`：

```csharp
string text = BossMusicEvent;
if (m_specificIntroDoer && m_specificIntroDoer.OverrideBossMusicEvent != null)
    text = m_specificIntroDoer.OverrideBossMusicEvent;
GameManager.Instance.DungeonMusicController.SwitchToBossMusic(
    string.IsNullOrEmpty(text) ? "Play_MUS_Boss_Theme_Beholster" : text, base.gameObject);
```

也就是说：**入场那一刻切进去的曲子，就是整场战斗的曲子**，中间没有第二次切换的入口。

## 证据三：活体两端读数一致

窗口 `native84bar2-20261104-104500`：

```
A  musicStarted=True  musicTrack=Play_MUS_Boss_Theme_Beholster  musicStarts=1  musicStopped=True
B  musicStarted=True  musicTrack=Play_MUS_Boss_Theme_Beholster  musicStarts=1  musicStopped=True
```

两端曲目相同、只发起一次、最后都停了。再加上「重复」那一半已验的
`native84music2-20261104-030643`（两端 `count=1`），三段证据同向。

## 结论

对 Meduzi 而言，「动画/移动/战斗音乐分开」**不适用**：它只有一段战斗曲，
入场即切入、战斗期间不再切换、死亡时停止。不是「分开了没验」，而是「没有三段可分」。

## 为什么仍然要小心

「没有事件」与「我没找到事件」在形式上一样。这里的区分靠两点：

1. 检索覆盖了 Meduzi 的全部 12 个行为文件，而不是抽样；
2. 有**对照组**——同仓其他 boss 的 intro doer 里确实存在显式的 `SwitchToBossMusic("Play_MUS_…")`，
   说明这个检索方式能命中这类调用，不是检索本身失效。

## 边界

- 只判 Meduzi 这一具。其他 boss 是否有分段音乐，不在本票范围。
- 不声称「原版就是这样设计」；只说「这一具的代码与活体读数都没有第二段音乐」。
