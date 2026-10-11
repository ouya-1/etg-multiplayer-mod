# Gitea 协作与同步规则

仓库：<http://192.168.5.4:51873/admin/etg-multiplayer-mod>，私有，默认分支 `main`。
这次建立的是现存代码的首次 Git 基线；此前数周进展通过原始文档、台账和归档保留，
不伪造几周前的 Git 提交。

## Gitea 与 Orca 的分工

- Git 管理代码与文档；Gitea Issue 管理当前工作、证据和范围；里程碑管理验收阶段；
  Release 保存已审核的发行包、校验值和边界。
- 当前 Orca CLI 没有 Gitea Issue/Release 的直接接口，因此用 Git 与 Gitea API
  完成这些操作。Mod 仓库另行登记到 Orca，原游戏目录及当前终端保留。
- 不把整个游戏安装目录初始化成 Git，也不让 Gitea 代替本地原始审计存储。

## 每次开始

1. 读取本仓库和父目录 `AGENTS.md`，再读本目录状态与接续目标。
2. 检查 `git status`、`git remote -v`、`git fetch origin` 和对应 Issue。
   先了解本地未提交工作及远端新增提交，不擅自 reset、rebase 或覆盖。
3. 核对最新已接受检查点的源码、协议、DLL 和部署/包身份。
   本文编写时为 V47，但以后应继承更晚、证据成立的版本。
4. 选择范围明确的 Issue 或子任务，写清前置状态和验收条件。
   已确认的历史根因、用户接受与失败边界继续保留。

## 每次完成

1. 保留源绑定的前后对照、失败样本、测试结果及未覆盖范围。
2. 更新 Issue；涉及状态改变时更新 `docs/current/PROJECT_STATUS.md` 和适用台账。
3. 审查 diff，只提交明确审核过的文件：

```powershell
.\tools\sync_gitea.ps1 -Message "修复说明，refs #实际编号" -Paths @(
    "src/实际修改.cs",
    "tests/对应测试",
    "docs/current/PROJECT_STATUS.md"
)
```

4. 记录返回的 `SYNCED` 提交号及 Issue 链接；必要时再读取 `origin/main` 核对。
   完成的是子范围时使用 `refs #N`，不能用 `fixes #N` 误关闭整个大任务。
5. 清理本轮确认可再生的临时物，遵守既有审计保留政策。

只推送此前已经提交的工作：

```powershell
.\tools\sync_gitea.ps1 -PushOnly
```

仅检查暂存区：

```powershell
.\tools\sync_gitea.ps1 -Check
```

脚本拒绝意外远端、非 main 分支、预先暂存的其他工作、整库/通配符暂存、
被禁止的路径及敏感内容，并检查每个待推送提交，不只检查最终 HEAD。
它不会强推或自动合并；遇到远端分叉应人工审查后处理。
检测规则不能证明绝对不存在秘密，人工审阅和明确路径仍然必要。

没有后台文件监听或无人值守上传。NAS 不可用时标记 `UNSYNCED`、记录待推送提交，
保留本地工作，网络恢复后补推；不能宣称“后续任意修改都会自动上传”。

## Issue 操作

任务正文应有：完整范围、原编号/历史出处、当前状态、已实现内容、验收条件、
原始证据位置、失败和未覆盖项。评论按提交记录实际增量，不能用新断言数量覆盖旧缺口。
历史导入记录使用“历史记录”标签，关闭它只表示完成记录迁移，不表示其中全部需求已完成。

可在网页操作，也可复用安全存储中的凭据：

```powershell
.\tools\gitea_api.ps1 -ApiPath 'repos/admin/etg-multiplayer-mod/issues?state=open'
.\tools\gitea_api.ps1 -Method POST `
    -ApiPath 'repos/admin/etg-multiplayer-mod/issues/实际编号/comments' `
    -Body @{ body = '本次提交、测试结果、失败边界和下一步。' }
```

API 助手只允许本仓库路径，不回显令牌。凭据保存在当前 Windows 用户的
Credential Manager，不在远端 URL、脚本或报告中。当前服务是局域网 HTTP，
只在可信局域网使用；未来启用 HTTPS/SSH 时应同时更新远端白名单和连接说明。

## 历史、产物与恢复

- [历史目录](../history/INDEX.md)保留此前全部专题进展；[83 项快照](../history/requirements-20261008.md)
  和 [V47 台账](../../local/sync-implementation-20261009-084000/)保留不同阶段的口径。
- 游戏/BepInEx 程序集、SDK 165 私有头文件、个人配置/存档、原始游戏日志、
  大型审计库/源冻结和生成缓存不入 Git。克隆后构建仍需要匹配的合法环境。
- V47 发行 ZIP 通过 Release 上传，保持原始字节；发行标签绑定首次导入的源码基线。
  不能声称整个 Git 提交就是当时的原始构建提交。
- 新发布须完成当次构建/源绑定/测试/部署/打包核验，再建立版本标签与 Release。
  不覆盖旧资产来隐藏版本差异。
- 旧 root-status 文档内的相对路径按原仓库根解释；历史复放在新 scratch 恢复原路径。
  不在冻结审计中重建或覆写缓存。

## 当前追踪入口

本次迁移完成后，实际 Issue、里程碑、Release 和 Orca 登记结果统一记录在
[迁移与整理记录](MIGRATION_REPORT.md)，不在多份文档重复维护一套任务状态。
