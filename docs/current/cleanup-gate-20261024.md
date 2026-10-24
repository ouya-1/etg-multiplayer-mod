# 清理硬门 `tools/cleanup_gate.ps1` 为什么存在

日期：2026-10-24　入口：`tools/cleanup_gate.ps1`（源 `build/cleanup-gate.ps1`，sha `3C7DFECF…22C45E` / 6,799 B）

## 两次证据灭失（同一类缺陷的两次复发）

| # | 时间 | 缺陷 | 后果 |
|---|---|---|---|
| 1 | 2026-10-24 11:06 | keep 规则用行首锚定 `^projectile-instance\.json$`、`^wrapper-result\.json$`，只匹配目录顶层 | 收据在 `<out>/<role>/` 子目录 ⇒ **全部窗口的 `wrapper-result.json`**、`#89w3` 6 份、`#91w2` 4 份 nested 收据、`#93` 的 `result.json`、`build/issue91/` 整目录被删 |
| 2 | 2026-10-24 11:28 | 修正后把前缀写成 `(.*/)?`（正斜杠），而 Windows 相对路径是 `\` | `#94 w1` 的 2 份 summary（`A|B/projectile-instance.json`）与 **6 份 case 收据**被删（`rat-analysis.json/.txt`、`wrapper-result.json`、`result.json` 幸存） |

两次都是**「保留规则靠人眼」**这个设计的缺陷，不是手滑。清理脚本本身也留档（`build/batch-cleanup.ps1`、`build/audit-cleanup2.ps1`、`build/cleanup-gate.ps1`）。

## 门做了什么

1. **先归一化分隔符**：所有相对路径 `-replace "\\","/"`，从根本上消灭第 2 次那类 bug；
2. **keep 集用 `/` 写死**：`projectile-instance.json`、`receipts/**/*.json`、`wrapper-result.json`、`*analysis*.json|csv|txt`、`live-authorization.json`、`result.json`、`source-hashes.json`、`process-finalization.json`、`network-result.json`、`receipt-native*.json`、`save-backup-*.manifest.json`；`inputs/` 永远排除；
3. ** 삭제前逐条反查**：期望路径 `exists` + `matched` ⇒ `survives`；
4. **任一条不存活或期望列表为空 ⇒ `GATE=ABORT`、`exit 2`、一个文件都不删**；
5. **默认 dry-run**（不给 `-Apply` 绝不删）；`-Apply` 删除后逐条 `POSTCHECK`，任何一条丢失 ⇒ `exit 3`。

## 正负控（负控用今晚真实被删坏的 out 当靶子）

负控：`EXPECT_TOTAL=7`、`KEEP_MATCH=4/7`、`GATE=ABORT expected_not_kept=3`、`WOULD_LOSE A/projectile-instance.json`、`… B/projectile-instance.json`、`… A/receipts/cycle-1/dialogue.json`、`NOTHING_DELETED=True`、`EXIT=2`；用 10 条期望跑时 `KEEP_MATCH=4/10`，**6 条 `WOULD_LOSE` 恰好等于当天被删的 6 份 case 收据**。
正控（TEMP 合成夹具）：dry `KEEP_MATCH=11/11 GATE=PASS`；`-Apply` 后 `APPLIED=True POSTCHECK=ok expected=11 all_present=True`，幸存 12 个、删除 5 个运行副本。

## 硬流程（w2 起执行）

```
窗口收窗 → 生成回执 → cleanup_gate 干跑（不带 -Apply，输出落 cleanup-dryrun-<nonce>.txt 并记 sha）
          → KEEP_MATCH=n/n 与逐条 EXPECT 报我 → 点头 → -Apply → POSTCHECK=ok 才算清理完成
```

## LESSON

**keep 规则必须归一化分隔符 + 删除前逐条反查，任一不存活就 abort。** 不许用行首锚定、不许假设路径分隔符、不许「我会小心」。
