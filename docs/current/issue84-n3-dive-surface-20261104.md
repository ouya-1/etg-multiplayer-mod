# #84 N3「dive/surface 与组合状态一起」补两端判据（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N3 行「dive/surface 已有连续真实帧；仍须和组合状态一起终验」。

## 缺口

客机侧一直有 `bossPresentationGorgunReplicaClips`（经产品的 `clipIndex` 读全族剪辑名），
**主机侧没有任何剪辑读数**。票面说「已有连续真实帧」时，那份读数只有一端。

更深一层的缺口：即使两端各有剪辑集合，**集合成员关系也证不了「和组合状态一起」**。
「出现过 dive」和「dive 落在 Disappear 状态里」是两个命题。

## 改法（三轮修正后的最终形态）

### 主机：同帧 `状态/剪辑` 配对

`BossPresentationGorgunSampleCrawl` 每帧读同一具 `MeduziUnderwaterBehavior` 的
`m_state` 与本体 `spriteAnimator.CurrentClip.name`，累加 `stateClipFrames["Disappear/dive"]`
这类键。判据要求 `Disappear/<diveClip>` 与 `Reappear/<surfaceClip>` 都 > 0 帧。

### 客机：战斗阶段集合 + 顺序

这一段是本轮返工最多的地方，两次都是**判据可被默认值白送**：

1. **不能用全集。** Meduzi 剪辑库 index 0 就叫 `dive`，副本生成当帧的默认剪辑也是它
   （实测 `native84dive5` B 端第 1492 帧 = 入场起帧、`clipIndex=0`）。
   用 `ReplicaClips` 判「集合里有 dive」等于「默认剪辑存在即通过」。
   改为只收 `stage >= crawl` 且非死亡剪辑的 `ReplicaFightClips`。
2. **顺序也要判。** 只有集合相等时，客机反过来先 surface 后 dive 也满足。
   `ReplicaClipRuns` 记连续段，判 `diveRun > 0 && surfaceRun > diveRun`。
   `> 0` 而不是 `>= 0`：若 dive 是第 0 段，就分不清它是不是进入 crawl 时还没换掉的
   生成默认剪辑（见下面「实测」小节的残余风险说明）。

### 剪辑名一律读实例

`MeduziUnderwaterBehavior` 的字段默认值是：

```
:45  public string disappearAnim = "teleport_out";
:48  public string reappearAnim  = "teleport_in";
```

prefab 覆盖成了 `dive`/`surface`。所以判据读**这具实例**上的
`behavior.disappearAnim` / `reappearAnim`，不用字面量。
主机的实际值也一并发布到收据 `crawl.diveClip` / `crawl.surfaceClip`，
供分析器做跨端比较——否则分析器要么写死字面量、要么无从取值。

### 跨端在分析器里做

夹具进程里拿不到对端的集合，所以跨端由 `tests/analyze_gorgun.py` 读主机收据的
`crawl.diveClip`/`surfaceClip`，要求同样出现在客机收据的 `replica.fightClips` 里。
主机收据缺这两个字段时判 `FAIL_NATIVE(cross-peer-clip-unbound)`，**不静默通过**。

（此前夹具注释写着「跨端相等由 analyze_gorgun.py 复算」，但分析器里根本没有这段逻辑。
本轮补上时才发现：注释描述的是意图，不是既有实现。）

## 实测

窗口 `native84dive9-20261104-040050`（候选 `local/issue4-20261104-023516648-1478f5f1`），
两端 `status=PASS`，`analyze_gorgun.py` 复算 `PASS_OFFLINE 34 checks / 0 failed / 0 incomplete`。

主机侧状态-剪辑同帧配对：

```
A transitions  = Disappear(3490) → Gone(3570) → Reappear(3901) → None(3956)
A stateClipFrames = Disappear/dive: 80, Gone/dive: 331, Reappear/surface: 55, None/idle_gun: 1
A diveClip=dive  surfaceClip=surface      （读自这具实例，非字面量）
```

客机侧战斗阶段剪辑序列（`clipIndex` 是产品复制的字节）：

```
B firstFrame = 1522   stage crawl = 2141
B clipRuns   = idle_gun@2142(idx 3) → dive@2144(idx 0) → surface@2558(idx 1) → eye@2614(idx 7) …
B fightClips = idle_gun, dive, surface, eye, burst
```

`dive` 不是第一段（前面有 `idle_gun`），且落在 crawl 段（2141 之后）而不是入场默认帧，
`surface` 紧随其后。

### 判据为什么要求 `diveRun > 0` 而不是 `>= 0`

审阅时留了一个残余风险并确认它真实存在：如果进入 crawl 的那一帧，副本身上恰好还是**生成时的
默认剪辑**，它就会作为第 0 段记进 `clipRuns`，于是 `diveRun >= 0` 会被这个默认值满足。
Meduzi 剪辑库 index 0 正好就是 `dive`（见上），所以这条不是假想。
要求 `diveRun > 0`（dive 前面至少有一段别的剪辑）才排除它。
本窗口实测 `diveRun = 1`，前一段是 `idle_gun@2142`。

## 边界

- 夹具与分析器改动，**产品源码一行未动**。
- 这一格补的是「dive/surface 与组合状态」的两端证据。N3 行其余格
  （水下材质、灯光/屏幕、转阶段音效）不受影响，**整行仍不勾**。
- `Gone/dive` 那 331 帧是原作 `ContinuousUpdate` 在 Gone 期间不换剪辑所致
  （`decompiled/MeduziUnderwaterBehavior.cs:163-177` 只动 crawl 精灵），
  不是缺陷，判据也没要求它是别的值。
- 跨端那一步只覆盖 dive/surface 两支剪辑名，不是整族剪辑的相等性。
