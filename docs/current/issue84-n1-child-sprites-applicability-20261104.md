# #84 N1「双枪/头发/子精灵」的适用性核实（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N1 行「双枪/头发/子精灵：未逐项终验」。

## 结论：对 Gorgun/Meduzi 不适用

票面这一格的措辞是三个 Boss 族通用的（双枪指 Gull 一类、头发指别的族），
具体到 Meduzi 先说清楚它有什么。

### 原生侧

`decompiled/Meduzi*.cs` 全部 12 个文件：

| 检索项 | 命中 |
|---|---|
| `attachPoint` / `AttachPoint` | **0** |
| `gunSprite` / `handSprite` / `hairSprite` / `secondarySprite` | **0** |
| `ChildAnimator` / `GetComponentsInChildren<tk2d` | **0** |

即 Meduzi 没有挂点、没有独立的枪/手/头发精灵、没有子动画器。

### 产品侧

`src/EtgMultiplayerBossChildren.cs:229-230` 对 Meduzi 走的是专用分支：

```csharp
tk2dBaseSprite crawl = FindMeduziCrawl(actor);
return crawl == null ? new List<tk2dBaseSprite>() : new List<tk2dBaseSprite> { crawl };
```

**只有 crawl 一个子对象**，不是通用扫描。路径标识也印证这点
（`:276-277` 把 crawl 映射成 `"$etgm-meduzi/crawl/"`）。

### 所以

Meduzi 的全部「附属对象」就是它自己的 crawl 化身，而 crawl 已经在
**N2 与 N3 两格勾过**（创建/移动/退出、`activeFrames=331`、`bodyHidden=True`、
`quantizeBad=0`、`velocityBad=0`）。

N1 这一格问的「双枪/头发/子精灵」在 Meduzi 身上**没有对应物**，
再往前查只会重复 crawl 已有的读数。

## 边界

- 纯静态核实，未跑原生窗，产品与夹具均未改动。
- 这格记的是**不适用**，不是「已验证」。按票面「静态不算产品验收」，
  不勾任何格，只在票面写明依据。

## 与其它格的关系

- crawl 的三段（创建/移动/退出、爬行期读、材质）分属 N2 与 N3，已勾。
- 若将来 Meduzi 之外的同族 Boss（Gull 的双枪等）要验这一格，
  那是**另一张票**的事，不能用 Meduzi 的不适用去代证。
