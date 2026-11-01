# 发布流程（RELEASING）— 正式部署与测试版分开记录

## 2026-11-01 当前测试版发布

- 用户要求“先发布一版”，当前以`0.151.0 / Rev151`发布测试版，tag `v0.151.0`绑定`a6b4111103817348d1b7cee723641901bd6ad894`。Release id6已发布，`draft=false`、`prerelease=true`；不据此永久替换本机插件或增加DeploySeq。
- 本轮只提供需要已有BepInEx5的升级ZIP，含联机DLL、现有原生桥DLL/build stamp与中文README；不含游戏文件、存档、个人配置或凭据，不声称独立安装整包。
- 当前源码编译exit0，审核包内文件和说明；先建草稿、上传、下载回读并独立检查ZIP结构/包内版本协议，再发布测试版。回读不是哈希/逐字节比较，也不是安装或产品验收。
- 按AGENTS.md顶部的2026-11-01修订，停止新发行测试身份哈希/manifest回执；候选用commit/PR/tag。既有产品原生桥的build stamp防护不删除，旧历史校验记录不改写。
- 发布说明必须保留已知partial、失败与未覆盖范围；本次#318/#332仍+0，缺最终死亡帧与同序列取证。不把测试版发布、编译或部分读数当整体功能通过。
- 发布后回读Release/tag/附件元数据，更新[发布台账](RELEASES-LEDGER.md)与相关Issue正文、短评论；清理本轮下载副本/编译临时文件，保发行ZIP和必要结果，不绕过local或旧清理阻断。
- 以下是以前正式部署版的历史流程。哈希/回执/固定双包等与当前修订冲突的条款不再作为本次测试版前置，历史结果仍保持原样。

适用：每次**正式插件部署**（`BepInEx/plugins/EtgMultiplayerMod.dll` 被替换）后，跟一个 Gitea Release。
最近实践：v0.143.1（2026-10-28，首个 143 正式版；脚本与回执在 `build/release-0143-0/`）。

## 0. 版本规则

- 版本号 `0.<WireGen>.<DeploySeq>`：`WireGen = 协议 Rev`（当前 **143**），`DeploySeq` 为该 Rev 内正式部署序号（从 1 开始）。
- tag：`v0.<WireGen>.<DeploySeq>`（例 `v0.138.1`）；tag 指向当时 `origin/main` 的版本号 commit。
- 标题：`v<版本> — YYYY-MM-DD`；正式版**不勾 pre-release**（历史 V47 归档除外的 pre-release 保持原样）。

## 1. 前置（缺一不发）

- [ ] 部署回执：`build/release-<版本>/DEPLOY-RECEIPT-*.md`（含 HEAD、构建命令、BUILD_EXIT、sources/png/refs、部署前后 sha、备份路径、smoke、存档审计）。
- [ ] 正式插件 sha/字节与回执一致（独立 `Get-FileHash` 复算）。
- [ ] `origin/main` 含版本号 commit；`git status --porcelain -- src` 为空。
- [ ] 备份存在：新备份 `.bak-pre<版本>-<时间戳>` = 部署前值；保留上一版备份路径供回滚说明。
- [ ] 里程碑/总票仍 open 的（如 #23/#248/#272）不得写成“已修复/全通过”。

## 2. 打包

```powershell
# build/release/assets/：EtgMultiplayerMod.dll（部署件）+ SHA256SUMS.txt
Compress-Archive -Path build/release/assets/EtgMultiplayerMod.dll,build/release/assets/SHA256SUMS.txt `
  -DestinationPath build/release/assets/EtG-Multiplayer-v<版本>-<stamp>.zip -CompressionLevel Optimal
# 生成 <zip>.sha256（sha256sum 格式）
```

- **ZIP 必须**：`tools/gitea_api.ps1 -UploadFile` 只允许 `.zip`/`.sha256`（项目根内、非重解析点）；**DLL 不能直传**。不要为此放宽脚本，除非有明确授权与复核。
- 附件 = 插件包 ZIP + 同名 `.sha256`；另出整包 ZIP + 同名 `.sha256`（见 2b）。插件包内含 DLL + `SHA256SUMS.txt`。

## 2b. 双附件规则（2026-10-22 起）

每个正式部署发布**两个包**，二者插件 DLL 必须是同一文件（本批 `72A06BB4…`）：

| 包 | 条目 | 用途 | 内容 |
|---|---|---|---|
| 插件包 `EtG-Multiplayer-v<版本>-<stamp>.zip` | 2 | 只替换 DLL | `EtgMultiplayerMod.dll` + `SHA256SUMS.txt` |
| 整包 `EtG-Multiplayer-v<版本>-full.zip` | **23（固定）** | 可直接安装 | 见下 |

**整包固定 23 条清单**（沿 V47 形态）：

- `BepInEx/core/` **12 个 DLL**：`0Harmony`、`0Harmony20`、`BepInEx`、`BepInEx.Harmony`、`BepInEx.Preloader`、`HarmonyXInterop`、`Mono.Cecil`、`Mono.Cecil.Mdb`、`Mono.Cecil.Pdb`、`Mono.Cecil.Rocks`、`MonoMod.RuntimeDetour`、`MonoMod.Utils`（BepInEx 5.4.22；与 V47 包逐字节相同）；
- `winhttp.dll`、`doorstop_config.ini`；
- `BepInEx/plugins/EtgMultiplayerMod.dll`（本批部署件）；
- `BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll` + `.build.txt`（本批与 V47 相同 `948E0D45…`；若变更须在 BUILD-INFO 注明）；
- `README.txt`、`KNOWN-ISSUES.txt`、`BUILD-INFO.txt`（含版本/协议/构建源/校验值/未覆盖声明）、`SHA256SUMS.txt`（覆盖除自身外全部 22 个文件）、`RESOURCE-SHA256SUMS.txt`（63 个 PNG 资源，取自构建清单）、`SOURCE-SHA256SUMS.txt`（335 个源文件，取自构建清单）。

规则：

- **不改游戏目录**：整包只从部署目录/构建清单**读取**文件到 `build/release/full-package/`，再压缩；不回写、不替换游戏文件。
- 运行库/桥若与上一版逐字节相同，BUILD-INFO 记 `nativeBridgeNote=unchanged`；若不同必须写清差异与 sha。
- 两个 ZIP 各配同名 `.sha256`（sha256sum 格式）；Release 正文必须写“整包=可直接安装 / 插件包=只替换 DLL”。
- 插件包与整包必须同源同 DLL：打包后核对两包内 `EtgMultiplayerMod.dll` 的 sha256 一致。

## 3. 建 tag 与 Release（API）

```powershell
# tag（target=版本号 commit 的完整 sha）
./tools/gitea_api.ps1 -Method POST -ApiPath 'repos/admin/etg-multiplayer-mod/tags' `
  -Body @{ tag_name='v0.138.1'; target='<full sha>' }

# release
./tools/gitea_api.ps1 -Method POST -ApiPath 'repos/admin/etg-multiplayer-mod/releases' `
  -Body @{ tag_name='v0.138.1'; target_commitish='<full sha>'; name='v0.138.1 — 2026-10-22'; body=$body; draft=$false; prerelease=$false }

# 附件（Gitea 用上传文件名作资产名；不要加 ?name= —— 助手白名单不允许查询串）
./tools/gitea_api.ps1 -Method POST -ApiPath 'repos/admin/etg-multiplayer-mod/releases/<id>/assets' -UploadFile '<zip 路径>'
./tools/gitea_api.ps1 -Method POST -ApiPath 'repos/admin/etg-multiplayer-mod/releases/<id>/assets' -UploadFile '<zip>.sha256'
```

## 4. 正文五段（缺一不发）

1. **版本/协议**：`0.138.1`、`p138 / Rev 138`、**wire 是否变更**（零 wire 时明确“旧端仍可解析”）。
2. **安装与回滚**：DLL 放到 `BepInEx/plugins/`；回滚=覆盖 `.bak-pre<版本>-<stamp>`（给出完整命令）。
3. **校验值**：DLL sha256/字节、ZIP sha256/字节、构建源 `main=<sha>`、构建方式与 sources/png/refs。
4. **累计修复清单**：自上一个 Release（当前基线 `v0.9.6-p131-v47`）以来全部已关闭票，按主题/票号归类，标题+一句话结果；总票仍 open 的不计入“已修复”。
5. **验收边界与 UNCOVERED**：单 run、未覆盖轴、已知缺口与另票修复关系；再列本批 native 证据指针（路径/评论号/回执 sha）。

## 5. 发布后

- [ ] 回读 release：`tag_name/name/draft/prerelease/assets(name,size)` 与正文 `bytes/sha256`。
- [ ] 更新 `docs/current/RELEASES.md`（台账）并随文档提交入库；`docs/current/RELEASING.md`（本文件）同步。
- [ ] 在相关票（如被修复票/主线总票）只做“版本已含”注记，不强关仍 open 的总票。
- [ ] 失败时：不删除已上传资产以外的东西；若正文/附件有误，优先 PATCH 正文或补发勘误评论，保留审计痕迹。
