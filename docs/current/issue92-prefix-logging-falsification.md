# GO-92d `prefix` 日志可证伪判据（预注册，独立文件）

- **性质**：预注册判据，**先于窗产物**落盘；本文件**不取代** `docs/current/issue92-dragun-prereg.md`（该文件保持原样、本次不改）。
- **时间锚**：落盘于父提交 `b76694c8`（其后为本提交）；提交时间戳即证据，早于 GO-92d 窗产物归档。
- **产品身份**：`src` 树 `3312b24a`（post-#324）；#324 戳 `199a274a@82bae9e8`、plan `30cdfedf`；本提交为 **docs-only**（`-- src tests` 0 字节）。

## 1. 被检验的产品侧结论（#324 签章依据）
> `prefix` 路径**每次真 `DoDeparture` 尝试必打一行** `Exit gate eval: … source=prefix …`（`src/EtgMultiplayerExits.cs` 的 `LogExitGateDecision(__instance, allowed, "prefix")` 不在任何 `if` 内）。

## 2. 证伪条件（出现即判产品侧结论被证伪）
- 窗口里**确有离场尝试**，却**没有对应的 `source=prefix` 行**。
- 上报方式：**原样上报**，票面记 `BLOCKED(product:prefix-log-missing)` 并附「尝试次数 vs prefix 行数」。
- **不接受**的解释：「日志没存到」「被别的分支/别的 lane 吃掉」「过滤掉了」——这些属观察链断裂，按证伪处理。

## 3. 不算证伪的例外（预期行为，禁止据此判红）
- `tick` 行缺 `allow`：`src/EtgMultiplayerExits.cs:135` 对**同 verdict 去重**，`source=tick` 不保证每次尝试都有行。
- `mismatch=` 出现：原样上报作为诊断信息，**不当通过、也不当证伪**（它表示观察器/夹具与日志对同一实例的读数不一致，须单独判读）。
- `missing=[slot:cause]` 出现：属 `readings-missing:position` 的明细，按该 reason 归类，不单独升级为证伪。
- `unobserved(reason:unknown)`：是**哨兵**，不是闭集第 16 个 reason；出现即说明有表外取值，按「闭集违规」单独上报。

## 4. 判读顺序（先验观察链完整性，再验观察内容）
1. 数「离场尝试次数」与「`source=prefix` 行数」；**两者不等 ⇒ 按 §2 证伪处理，不再往下判**。
2. 相等后，逐行读 `verdict=allow|veto:<reason>`，核 `reason` 是否落在 15 值闭集。
3. 读 `mismatch=`（原样上报）与 `missing=[slot:cause]`。
4. 最后做交叉验证：观察器 `instance=` vs 夹具 fallback `target=`。

## 5. 窗产物留存（与本判据配套，缺一不可）
- `WINDOW-START main=<sha> src=<40 位全串> product=post-#324 stamp=199a274a@82bae9e8 plan=30cdfedf`
- `WINDOW-PREREG <本文件 §1–§4 摘要>`（**必须在第一条读数行之前**）
- DLL 四值：`sha256=<lower>/<UPPER> bytes=<n> mtime=<iso> rsp=<sha256>`（只有 sha8 ⇒ 写「未取全串」）
- `COMPILE_ONLY_SOURCES` 清单原文（或区段 sha；本地实测 `9cd3c62f4d73d4c0482d56fc7b015be5811764fd0ad8205bb4137f06793a70ba`）
- **完整日志不过滤**（含所有 `Exit gate eval:` / `Exit gate blocked:` 行）
- `DRAGUN-WINDOW-PHASES` 全行（含 `verdict=` / `n5=` / `fields=43` 分母）

## 6. 边界
- 本文件**不改** `issue92-dragun-prereg.md`（收据 `plan=30cdfedf` 不受影响），也不触 `src`/`tests`。
- 窗后可在 #92 PREREG 加一行交叉引用（`判据见 issue92-prefix-logging-falsification.md`），仍属 docs-only。

