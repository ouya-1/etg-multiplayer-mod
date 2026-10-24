# GO 参数自检器（离线，发原生 GO 前必跑）

日期：2026-10-24　入口：`tools/go_precheck.ps1`

## 为什么有这个东西

本批出现 **三次「GO 参数错 → 白烧窗口」**：

1. #298 `-Case intro-off` vs analyzer 要求 `suiteParts=3`（每路径一次发射）⇒ 窗口 35 s 判 `FIXTURE_ERROR`；
2. #91 wrapper 找 `<out>/cycle-N/native/<role>`，runner 写 `<out>/cycle-N/<role>` ⇒ 只跑 1/2 周期、analyzer 从未执行；
3. #88 直跑 runner 的 argv 漏 `-SaveProtectionWaived` ⇒ 5 s 被 `NATIVE_STORAGE_ISOLATION_UNVERIFIED` 拦（`launched=0`）。

这三次都不是产品问题、也不是 lane 的错，**全是调度侧参数**。因此把检查做成脚本，GO 模板第一行就是它。

## 五项检查（全部离线，不启动游戏）

1. **三旗齐全**：`LaunchGame` / `UserAuthorizedLive` / `SaveProtectionWaived`（缺 `-SaveProtectionWaived` 会被存储隔离门拦）；
2. **候选身份**：文件存在 + SHA256 与期望值逐字相等，并记录字节数；
3. **out 不存在**：避免 `INVALID(out:exists)` / 被别人的运行抢占；
4. **case 范围与 analyzer 需求一致**：声明 `-SuiteParts N` 时 `-CaseScope` 必须为 `all`；
5. **布局 canonical = direct `<run>/<role>`**：可选 `-AnalysisDir` 时实测角色目录；wrapper 侧的 10 秒预演（正/负控）由各票 wrapper 自己跑。

附带记录 wrapper sha 与 `src` 树摘要，供收据对账。

## 用法

```
pwsh -NoProfile -File tools/go_precheck.ps1 `
  -Out <OUT绝对路径> -Candidate <DLL绝对路径> -CandidateSha <期望SHA256> `
  -Wrapper <wrapper绝对路径> [-CaseScope all] [-SuiteParts 3] [-AnalysisDir <out下analyzer目录>] [-Json]
```

- 通过：`exit 0` + `GO-PRECHECK PASS`（或 `-Json` 的 `status=PASS`）；
- 不通过：`exit 1` + 每条 `NO-GO(go-params:<item>) <detail>`，**任一项不过就不发 GO**。

## 当前接线状态

- 首次实跑（#89 w3，2026-10-24）：`status=PASS`，`flags=LaunchGame,UserAuthorizedLive,SaveProtectionWaived`、`candidateSha256=4B41B945…1001`（4,365,824 B）、`wrapperSha256=1757D355…`、`out` 不存在。
- 下一步（下一批入口）：把本脚本设为 GO 模板的第一行，并在 HANDOFF 的派单清单里标注「未跑 = 不许发 GO」。
