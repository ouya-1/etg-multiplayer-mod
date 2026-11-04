# #84 N1「双枪/头发/子精灵」不适用：补活体证据（2026-11-05）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N1 行「双枪/头发/子精灵：适用性待核」。

## 静态：五个检索词全零命中

`decompiled/Meduzi*.cs` 共 12 个文件：

```
attachPoint      -> 0 个文件
gunSprite        -> 0
handSprite       -> 0
hairSprite       -> 0
ChildAnimator    -> 0
```

对照组证明检索有效：同仓 `decompiled/DraGunArmController.cs` 等确实使用 `handSprite`，
说明这类 API 名能被检索到。Meduzi 一个都不用。

## 产品侧：对 Meduzi 只走专用分支返回 crawl

`src/EtgMultiplayerBossChildren.cs:225-231`：

```csharp
if (actor.EnemyGuid == "c367f00240a64d5d9f3c26484dc35833")
{
    // Only the authored underwater image. Ordinary shadow, guns and
    // arbitrary descendants remain on their existing presentation paths.
    tk2dBaseSprite crawl = FindMeduziCrawl(actor);
    return crawl == null ? new List<tk2dBaseSprite>() : new List<tk2dBaseSprite> { crawl };
}
```

这个 GUID 与真 boss 房窗口里 `bossGuidMatches=1` 读到的是同一个
（`native84roomw5` / `native84exit4` 的 `room.bossGuid`）。

子对象路径也固定为 `$etgm-meduzi/crawl/`（`:276-277`），与活体读数里的 `path` 一致。

## 活体：真 boss 房客机侧确实只收到 crawl 一条

窗口 `native84warm1-20261105-060000`：

```
B  childSeen=True  childPathRows=3377  childSamples=3377  childVisibleFrames=692
A  childSeen=False childPathRows=0     （主机不跑 0xAD 镜像通路，符合设计）
```

`childSamples == childPathRows`（3377 == 3377）说明**每一个采样到的子对象都是 crawl 路径**，
没有第二条别的子对象混进来。如果真有双枪/头发在同步，这个等式会不成立。

## 结论

N1「双枪/头发/子精灵」对 Meduzi 判**不适用**：

- 静态：五个相关 API 零命中（有对照组）；
- 产品：专用分支只返回 crawl 一个；
- 活体：客机侧 3377 次采样全部落在 crawl 路径上。

三条独立证据同向。

## 边界

- 判的是「Meduzi 没有双枪/头发/第二子精灵要同步」。
- crawl 那一支本身已在 N2/N3 两格验收过，不在此重复计。
- 只对这一具；其他 boss 的子对象同步不在本票。
- 主机侧没有 0xAD 镜像读数（设计如此），所以这一格的活体证据只有客机侧。
