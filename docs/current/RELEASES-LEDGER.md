# 发布台账（RELEASES）

- 仓库：http://192.168.5.4:51873/admin/etg-multiplayer-mod
- 版本规则：`0.<WireGen=Rev>.<DeploySeq>`；tag `v0.<Rev>.<Seq>`。
- 口径：每次正式插件部署跟一个增量 Release；tag 指向当时 `origin/main`；附件含校验值与验收边界。

| 版本 | tag | 日期 | 插件 SHA256 | 字节 | 目标 commit | Release | 附件 | 增量说明 |
|---|---|---|---|---|---|---|---|---|
| 0.9.6 / p131 (V47 归档) | `v0.9.6-p131-v47` | 2026-10-11 | `28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4` | — | `9704a0c4a0f9bc972b071b27a895171dac84c642` | [id=1](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.9.6-p131-v47)（pre-release） | ZIP 2,344,878B + `.sha256` | V47 既有发行物归档，非新修复；协议 131 |
| 0.138.1 / p138 | `v0.138.1` | 2026-10-22 | `72A06BB4DBAC13C739478ED53210D0A177FFACADC66620801E669414BD5CDE5C` | 4,315,136 | `333b06226c0cee8c86104b04be2241ce16b38f8a` | [id=2](http://192.168.5.4:51873/admin/etg-multiplayer-mod/releases/tag/v0.138.1)（正式） | 插件包 `F3F750B3…` / 1,849,606B；整包 `DF5B14D4…` / 2,564,139B；各配 `.sha256` | 版本规则首个 Release；wire 未变；累计 84 条已关闭票；部署 2026-10-22 12:51:40 |

## 备注

- 回滚点（2026-10-22）：`.bak-pre138-1-20261022-125140` = `F1E92CD2…`（0.9.6 前次 #280 部署件）；更早 `.bak-pre280-20261022-122752` = `9C2A8FB0…`。
- v0.138.1 正文记录：`build/release/RELEASE-BODY-v0.138.1.md`（`FC39836C…`/21,704B，与线上正文同源；首版 20,644B 已加整包附件说明）。
- 整包固定 23 条清单见 `docs/current/RELEASING.md` §2b。
- 本地 tag `lane223-fs-fix`（`e47f7a9`）未推远端，不用于 Release。
