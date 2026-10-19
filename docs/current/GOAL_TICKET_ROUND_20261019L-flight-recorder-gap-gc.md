# 轮次记录 2026-10-19 L：飞行记录仪修好之后——GAP 与 GC（#23 / #245）

候选 DLL：build/EtgMultiplayerMod.dll，构建时间 18:10:15，SHA256 = DF716B869097D8312D6C2D9B396FC871F134DBD6A01075D349A97980E20890ED，
源码基线 92c28d1 + 本轮补丁。运行目录 build/flowrun-20261019-1845-gap2（-Floors 2 -Seconds 180，WRAPPER-EXIT 0，
两个角色进程都已退出，remainingGamePids 为空，case-result 状态 NATIVE_OBSERVED_REVIEW_REQUIRED）。

## 1. 这一轮修掉的三处“记录仪自身错误”

上一轮没有 METHOD-PATCHES、没有 GAP 行、managedMs 恒为 0.0。原因不是“没有数据”，而是三处代码错误：

1. **空 key 异常**（src/EtgMultiplayerMethodTimers.cs）：哨兵 `allocTimedMethods.Add(null)` 追加在表尾，
   而登记循环从下标 1 开始，于是最后一个真实方法占据的是合法下标、表尾的 null 成了
   `allocTimedIndex[null]` 的 key，抛 `ArgumentNullException(key)`（日志里那句
   `PATCH-FAIL ex=ArgumentNullException msg=Argument cannot be null.` 后面跟着 `Parameter name: key`）。
   改为 `Insert(0, null)`，槽 0 重新成为“未登记”。
2. **清零早于读取**（src/EtgMultiplayerAllocRecorder.cs）：帧首先 `AllocResetMethodCounters/GapReset/HookReset`，
   再结算上一帧，于是 managedMs、hookMsTotal、GAP 三样读到的永远是空表/空环。改为先结算、末尾清零。
3. **GAP 名字表越界**（src/EtgMultiplayerGapHooks.cs）：相机回调成对埋点用 `markId + 10`（13/14/15），
   名字表只有 6 项，一旦真出 GAP 就会在 `GapSummary()` 里越界。名字表补到 16 项并加越界兜底。

另外给 `Application.onBeforeRender` 的自己探针加了 beforeRender-in/out 两个 mark，
GAP 链路现在是：update-end → beforeRender-in/out → preRender → preRender-out → postRender → postRender-out。

## 2. 已验证（本轮实测）

- `METHOD-PATCHES update=442 late=103 failed=2215`（failed 含“没有无参 Update/LateUpdate”“返回非 void”“泛型”等情况）。
- `HOOKS-LIST count=0/0/1/1`：引擎侧 `Application.onBeforeRender` 与 `Camera.onPreCull` 订阅者为 0，
  `onPreRender`/`onPostRender` 各 1 个且都是本插件自己的探针——所以“0 第三方订阅者”是真实结论，不是没接上。
- GAP 行开始出现，例（客户端，wallMs=477.5 的帧）：
  `GAP ms=463 from=update-end to=beforeRender-in`、`GAP ms=1 from=beforeRender-out to=preRender cam=Minimap`。
  也就是说 `late` 这一段的墙钟时间几乎全部落在“我们的 Update 结束 → Application.onBeforeRender”之间，
  而不是相机渲染回调里（相机三回调合计 0.1–4 ms）。
- 方法级 top（客户端同一帧）：`RealPlayProbe.LateUpdate 217.7 ms / PlayerController.Update 47.1 ms /
  dfGUIManager.LateUpdate 8.5 ms / dfInputManager.Update 1.2 ms`，其余都在 1 ms 以下。

## 3. 本轮最重要的两个发现

### 3.1 卡顿的主群体是托管 GC 停顿（不是渲染，不是脚本）

客户端 204.7 s / 12006 帧（其中游戏内 11882 帧）：

| 指标 | 客户端 | 主机 |
| --- | --- | --- |
| p50 / p90 / p99 / p99.9 | 12.5 / 29.3 / 138.5 / 473.9 ms | — |
| 触发完整回收的帧数 | 125 | 106 |
| 停顿中位数 / p90 / 最大 | 141 / 190 / 1242 ms | 123 / 136 / 1296 ms |
| 停顿合计占整轮墙钟 | 19.7 s = **9.6%** | 14.5 s = 6.7% |

- 122 帧做到 gen0/gen1/gen2 三个计数器同时 +1（Boehm 一次性全量回收），这些帧平均 159.7 ms，
  其余帧平均 15.2 ms——慢帧和 GC 帧几乎是一一对应。
- 停滞帧的“秒内小数部分”分布近似均匀（0.0–0.9 各 12–24 帧），**排除**了“每秒一次的文件/心跳 I/O 周期性卡顿”。
- 堆（`GC.GetTotalMemory(false)`＝Boehm 堆大小，不是分配字节）从 172 MB 涨到峰值 1218 MB，
  20 s 桶的 p99 随堆一起走高：0–20 s 堆 293 MB 时 p99 17.5 ms，160–200 s 堆约 1 GB 时 p99 242–293 ms。
  也就是说**停顿长度随堆大小增长**，压小常驻堆是唯一能直接缩短停顿的杠杆。

### 3.2 但最慢的 20 帧不是 GC，而是测试夹具自己的探针

记录仪按 wallMs 存的 top-20 帧里，`RealPlayProbe.LateUpdate` 稳定吃掉 206–370 ms，
而这些帧匹配到 frame-times.tsv 后 `gcDelta` 大多为 0。所以存在第二类停顿，落点是夹具探针本身
（`tests/RealPlayProbe.LateUpdate` 每帧跑 ~25 个观察器 + 每帧一行 TSV + 每秒一次心跳文件写入）。
结论：**纯夹具开销，不是产品缺陷**；但它污染了所有“late 里到底是谁”的判断，必须先拆开再谈产品优化。

## 4. 未验证 / 尚未回答

- 堆涨到 1 GB 是模组侧常驻对象造成的，还是游戏本身（含双实例夹具）的分配churn 造成的——没有分配回调、
  没有 heap profiler，本轮**不猜**。已知的是：模组自身 Update 窗口的堆增量只有 20–34 KB/帧。
- 探针那 200–370 ms 是探针代码自己写的（磁盘/序列化），还是它在替同一帧里别的东西背锅——需要把探针
  LateUpdate 分块计时才能定论。
- 真实对局（无探针）是否同样每 1.7 s 一次 150 ms 停顿——本轮夹具带双实例+记录仪，不能直接外推。

## 5. 清理

- 本轮新增 build/flowrun-20261019-1845-gap2（184 MB），作为本轮证据暂时保留；同批 20261019 的
  guard2 / guard2b / recorder2b / recorder2c / subseg2 / subseg3 / mt2 / mt3 / gap1 等已被后续轮次取代。
