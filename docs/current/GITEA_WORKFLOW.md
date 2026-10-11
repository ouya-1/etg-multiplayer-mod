# Gitea 协作与同步规则

仓库：<http://192.168.5.4:51873/admin/etg-multiplayer-mod>，私有，默认分支 `main`。
这次建立的是现存代码的首次 Git 基线；此前数周进展通过原始文档、台账和归档保留，
不伪造几周前的 Git 提交。

## Gitea 与 Orca 的分工

- Git 管理代码与文档；Gitea Issue 管理当前工作、证据和范围；里程碑管理验收阶段；
  Release 保存已审核的发行包、校验值和边界。
- 当前 Orca CLI 没有 Gitea Issue/Release 的直接接口，因此用 Git 与 Gitea API
  完成这些操作。Mod 仓库已登记到 Orca，原游戏目录及当前终端保留。
- 不把整个游戏安装目录初始化成 Git，也不让 Gitea 代替本地原始审计存储。

## 新会话入口

在 Orca 的 `multiplayer_mod` 项目中选择现有 `main` 工作树，再打开 Codex。
该主工作树路径已核实为：

```text
G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod
```

仓库登记 ID 为 `34e1840b-035f-4b8c-894e-bd8404e89279`，新工作树默认基线为
`origin/main`。主工作树目录本身不需要再修改，也没有搬动游戏文件。
旧 `Enter the Gungeon` 项目只保留旧会话与游戏环境。

不要把“设置默认基线”理解成“任意新工作树已经具有游戏运行依赖”。
现有构建脚本仍使用项目父目录定位游戏程序集。将来需要独立工作树时，
先明确其合法游戏依赖和本地审计输入如何提供，不把游戏/SDK复制进 Git，也不盲目启动构建部署。
当前可直接使用的入口是上述现有 `main`，接续提示词见 [NEXT_GOAL.md](NEXT_GOAL.md)。
该提示词可在每个新会话重复使用，接续点由下面的实时查询确定，不绑定 V47 或某个候选。

## 每次开始

1. 读取本仓库和父目录 `AGENTS.md`，再读本目录状态与接续目标。
2. 检查 `git status`、`git remote -v`、`git fetch origin` 和对应 Issue。
   先了解本地未提交工作及远端新增提交，不擅自 reset、rebase 或覆盖。
3. 核对最新已接受检查点的源码、协议、DLL 和部署/包身份。
   本文编写时为 V47，但以后应继承更晚、证据成立的版本。
4. 选择范围明确的 Issue 或子任务，写清前置状态和验收条件。
   已确认的历史根因、用户接受与失败边界继续保留。

### 主动读取远端进度

新会话不能只看本地文档或首次导入快照。先 fetch，再读取远端主分支文档：

```powershell
git status --short
git fetch origin
git show origin/main:docs/current/PROJECT_STATUS.md
git show origin/main:docs/current/NEXT_GOAL.md
```

使用现有安全 API 助手，不向用户索要已经安全保存的凭据，也不输出凭据：

```powershell
.\tools\gitea_api.ps1 -ApiPath 'repos/admin/etg-multiplayer-mod/commits?limit=10&page=1'
.\tools\gitea_api.ps1 -ApiPath 'repos/admin/etg-multiplayer-mod/issues?state=open&limit=50&page=1'
.\tools\gitea_api.ps1 -ApiPath 'repos/admin/etg-multiplayer-mod/milestones?state=all&limit=50&page=1'
.\tools\gitea_api.ps1 -ApiPath 'repos/admin/etg-multiplayer-mod/releases?limit=50&page=1'
```

列表逐页读取至末尾；对主目标及相关未完成任务，再读取
`repos/admin/etg-multiplayer-mod/issues/实际编号/comments?limit=50&page=1` 的全部评论。
Issue 正文与评论、最新状态文档和源绑定证据共同确定真实接续点，
不能只看标题、最后更新时间或最后一次 Git 提交。
已有本地未提交工作需保留并比较，不自动用远端覆盖。
NAS 不可用时明确说明尚未读取最新进度，不能假装远端没有更新。

## 每次完成

1. 记录源绑定的前后对照、失败、测试结果及未覆盖范围，保留继续开发需要的输入。
2. 更新 Issue；涉及状态改变时更新 `docs/current/PROJECT_STATUS.md` 和适用台账。
3. 审查 diff，只提交明确审核过的文件：

```powershell
.\tools\sync_gitea.ps1 -Message "修复说明，refs #实际编号" -Paths @(
    "src/实际修改.cs",
    "tests/对应测试",
    "docs/current/PROJECT_STATUS.md"
)
```

4. 记录返回的 `SYNCED` 提交号及 Issue 链接，必须核对远端分支与本地 HEAD 一致。
   完成的是子范围时使用 `refs #N`，不能用 `fixes #N` 误关闭整个大任务。
5. 每轮测试结束立即清理，不等到整个任务或 Goal 最后。local 只留开发必需文件，
   不要求保存全部历史产物或压缩副本。Issue 一并记录清理范围、前后容量、
   仍保留项的用途及旧回放失效边界；不改写历史结果，失败不自动保留整套目录。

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

任务正文应有：本次范围、当前基线、相关历史出处、已实现内容、验收条件、
原始证据位置、失败和未覆盖项。评论按提交记录实际增量，不能用新断言数量覆盖旧缺口。
历史导入记录使用“历史记录”标签，关闭它只表示完成记录迁移，不表示其中全部需求已完成。
九月和十月初旧计划已退役，不能用历史开放状态重新创建当前待办。
当前开发从 V47 或更晚合法检查点继续，按当前代码和机制缺口安排工作。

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

## 发行与回读

先在 Gitea 建立绑定明确提交的 Release，再上传已审核的附件。上传入口只接受本项目内
的 ZIP/SHA256 文件和本项目的 Release 附件端点，拒绝外部路径、链接及同时传入 JSON 正文：

```powershell
.\tools\gitea_api.ps1 -Method POST `
    -ApiPath 'repos/admin/etg-multiplayer-mod/releases/实际编号/assets' `
    -UploadFile 'dist/已审核的发行包.zip'
```

本次 V47 迁移还提供只读回放工具，下载远端提交归档，逐文件核对 Git blob 和本地 SHA256，
再回读两个固定的 V47 附件。它不解压覆盖工作区，临时下载缓存随核验关闭：

```powershell
python -X utf8 -B tools/verify_gitea_migration.py `
    --output local/gitea-migration-20261011/新的核验结果文件.json
```

结果路径必须未占用，父目录须已存在。此工具绑定本次 V47 发行物，不替代未来新版本的
源绑定、打包和原生验收。后续新包不能仅凭这个迁移工具的绿色结果宣布可交付。

## 历史、产物与恢复

- [历史入口](../history/INDEX.md)指向不可变 Git 提交及删除映射；
  [V47 台账](../../local/sync-implementation-20261009-084000/)保留当前接管锚点。
  83 项旧审核只在 tests/fixtures 中作为兼容输入，不是开发范围。
- 游戏/BepInEx 程序集、SDK 165 私有头文件、个人配置/存档、原始游戏日志、
  大型审计库/源冻结和生成缓存不入 Git。克隆后构建仍需要匹配的合法环境。
- V47 发行 ZIP 通过 Release 上传，保持原始字节；发行标签绑定管理迁移提交
  `9704a0c4a0f9bc972b071b27a895171dac84c642`，其中产品源码与 V47 完全匹配。
  不能声称整个 Git 提交就是当时的原始构建提交。
- 新发布须完成当次构建/源绑定/测试/部署/打包核验，再建立版本标签与 Release。
  不覆盖旧资产来隐藏版本差异。
- 旧文档可从对应 Git 提交提取到新 scratch；不恢复到当前文档树充当待办。
  已直接删除的本地大型测试产物不保证恢复。新验证需要的输入重新生成，
  不覆盖冻结 manifest 或伪造历史回放成功。

## 当前追踪入口

实际 Issue、里程碑、Release 和 Orca 登记结果统一记录在
[迁移与整理记录](MIGRATION_REPORT.md)，不在多份文档重复维护一套任务状态。
