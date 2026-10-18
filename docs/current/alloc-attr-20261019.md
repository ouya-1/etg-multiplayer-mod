# ALLOC-ATTR 实测：分配不在插件 Update 里（2026-10-19）

冻结身份：head `1c2b7471c83c90ee8351b849d8cd49bcbecd3428`；
候选 `79ACF16A2BD35D0C64B489F1BDD3F39347F3727DDC53C7556D06A3C855EBDEB4`（run11）；
夹具 `& ./tests/test_floor_progression_native.ps1 -ProductPath ./build/EtgMultiplayerMod.dll -Out build/allocattr-run11-20261019-0430 -Floors 2 -Seconds 240`。

## 1. 口径（先说清楚测的是什么）

运行时**没有**"本线程已分配字节"计数器：mscorlib 2.0.50727.1433 的 `System.GC` 共 16 个 MethodDef，名含
`AllocatedBytes` 的为 0，`AppDomain` 无任何 `Monitoring*` 方法（子代理核实，见
[alloc-attr-design-20261019.md](alloc-attr-design-20261019.md)）。

唯一可用信号是 `GC.GetTotalMemory(false)`（Boehm 堆大小，4 KB 页粒度）。本仪器每帧取 4 个点：

| 标记 | 位置 | 含义 |
| --- | --- | --- |
| A | `Update` 第一行 | 帧首 |
| B | `ProfileMark("session")` 之后 | 会话段结束 |
| C | `ProfileMark("tail")` 之后 | 尾部段结束 |
| D | `Update` 最后一行 | 帧尾 |

- `modKB/f` = Σmax(0, D−A)/帧 ⇒ **本插件整个 Update 的净堆增长**；
- `otherKB/f` = Σmax(0, A(本帧)−D(上一帧))/帧 ⇒ **其余 MonoBehaviour 与本帧间隙**；
- `pre/mid/tail` = 插件内部三段；
- 回收帧的负增量按 0 截断，负帧数单独计 `negFrames`；`gc` = 窗口内 `GC.CollectionCount(0)` 增量。

⇒ 这是**净增长份额**，不是 Profiler 的 GC Alloc。回收帧按 0 截断后，正增量之和接近窗口内的**毛分配量**。

## 2. 成本自检（不污染帧耗时的前提）

```
ALLOC-ATTR probe self-test: nsPerCall=84 callsPerFrame=4 costUsPerFrame=0.34   (client)
ALLOC-ATTR probe self-test: nsPerCall=83 callsPerFrame=4 costUsPerFrame=0.33   (host)
```

对照：run9（无本仪器）客机 `FRAME-STATS` p95 = 56.45 / 64.79 / 86.08 / 85.21 ms；
run10（含本仪器）p95 = 45.75 / 55.09 / 60.18 / 55.73 ms ⇒ **本仪器没有可测到的帧耗时代价**
（两轮差在 run 间波动内，且含仪器的那轮更快）。

## 3. 读数（run11，两端同 `t` 对齐）

| t (s) | 客机 frames/10s | 客机 otherKB/f | 客机 modKB/f | 主机 frames/10s | 主机 otherKB/f | 主机 modKB/f |
| --- | --- | --- | --- | --- | --- | --- |
| ~146（boss 战窗） | 975 | 841.0 | 27.5 | 672 | 1731.8 | 23.0 |
| ~156 | 174 | 25655.2 | 23.4 | 899 | 129.7 | 24.4 |
| ~196 | 176 | 22425.9 | 27.6 | 233 | 13191.9 | 28.2 |
| ~216 | 180 | 23470.5 | 32.5 | 221 | 14720.8 | 26.6 |
| ~227（回稳） | 1028 | 523.4 | 23.6 | 558 | 3072.5 | 20.1 |

全部 23 个客机窗口与 24 个主机窗口里：

- `modKB/f` 客机 2.8~42.6（中位 ~23），主机 2.4~110.8（中位 ~24）；
- `otherKB/f` 客机 79~25795，主机 48~14721；
- **插件 Update 占总数比例：客机 0.1%~5%，重负载窗口里不到 1%**（例：t≈196，27.6 / 22453）。

⇒ 结论一：**"客机每帧 2.5~3.0MB 的分配"不可能来自插件 Update 自己的代码**，插件每帧只产生 20~30KB 净增长。
⇒ 结论二：t≈157~217 客机 50 秒停在 **17~20 fps、每帧 20~26MB、`gc` 15~19 次/10s**，而同一时刻主机还在 90fps——
这才是"卡"的形状：分配速率把 Boehm 全堆回收打到 ~1.7 次/秒，每收一次 100~177ms。

## 4. 这条结论改变了修法方向

原先的假设是"插件分配上限 0.6MB/帧、实测 2.5~3.0MB/帧差一个数量级"，暗示插件里有未知的大分配点。
现在把插件 Update 整段圈起来量了：**它只占 0.1%~5%**。要找的那 95% 在插件 Update **之外**，
最可能是客户端多出来的那些副本 GameObject 自己的组件（它们的 MonoBehaviour 不在我们的 Update 里跑），
或原生自身在该时段的重负载。

## 5. 下一步（未开始）

- 需要一个**客机副本 A/B 开关**（现在没有这项能力）：把客户端副本的表现体整组关掉，
  同夹具再跑一次，看 `otherKB/f` 是否随之下降。这是判定"多出来的对象是不是分配源头"的唯一直接实验。
- `needs: 新配置项 + 1 次原生跑测`。

## 6. 未验证

- 主机在 t≈196~216 也进同样的重负载（13~15MB/帧、22fps），但客机提前 40 秒进入、持续 50 秒：
  **两端进入重负载的时刻为什么错开 40 秒，未验证**（可能是客机追进度，也可能是客机自己的加载）。
- `otherKB/f` 包含"其余 MonoBehaviour + 帧间隙"，无法再往下拆；拆它需要别的口径。
- 本轮只有一次跑测样本（run11），未做重复测量；t≈157~217 那段现象需要第二轮复现才能当基线。