# Gitea 协作与同步

仓库：<http://192.168.5.4:51873/admin/etg-multiplayer-mod>，默认main，Git根为multiplayer_mod。有效交付/授权/清理规则见根AGENTS；本文只说明实际工具，不重复历史接续。

## 开场读取

检查本地未提交工作，fetch但不自动pull/reset/rebase：

```powershell
git status --short
git fetch origin
git show origin/main:docs/current/PROJECT_STATUS.md
git show origin/main:docs/current/NEXT_GOAL.md
```

用现役Python助手和已保存的安全凭据读取本项目API（禁交互/不输出凭据）：

```powershell
python -I -B -X utf8 tools/gitea_api.py GET 'repos/admin/etg-multiplayer-mod/commits?sha=main&limit=10&page=1'
python -I -B -X utf8 tools/gitea_api.py GET 'repos/admin/etg-multiplayer-mod/issues?state=open&type=issues&limit=50&page=1'
python -I -B -X utf8 tools/gitea_api.py GET 'repos/admin/etg-multiplayer-mod/milestones?state=all&limit=50&page=1'
```

列表翻页至末尾；读取当前相关Issue正文和全部分页评论，不只看标题、状态或最后一条。按任务需要读发行记录和专题证据；不在开场下载全仓/展开全部历史。NAS不可用说明未读到最新状态。

## 票面和提交

每轮结束更新正文进度与真实勾选，评论≤300字，失败/partial/缺证不改成功。2026-11-11新口径：PR合入后直接关闭对应功能Issue，不做实机测试；写明代码合入、实机未验，未验项不补勾。父总表不因单个子PR合入关闭；子范围提交用 `refs #N`。

直接使用 `tools/gitea_sync.py`，不要经过会把路径数组拼坏的 `-File`包装：

```powershell
# main上提交并推送明确审过的路径；该命令是真提交，不是预览
python -I -B -X utf8 tools/gitea_sync.py sync --message '修改说明，refs #N' --paths docs/current/PROJECT_STATUS.md
# 检查暂存内容或某个待推提交
python -I -B -X utf8 tools/gitea_sync.py check --revision :index
python -I -B -X utf8 tools/gitea_sync.py check --revision <commit>
# 已提交的main正常推送；检查所有待推提交并核远端
python -I -B -X utf8 tools/gitea_sync.py push
```

`sync`仅支持main且拒已有暂存工作；先审diff，不为迁就入口清掉他人index。分支可明确路径提交、检查后正常PR合并，或合法快进main再用现役push。不强推、不整库暂存、不把二进制/个人数据带入Git；同步失败记UNSYNCED及待推commit。

`check` 检查指定提交的完整文件树，`push` 对每个待推提交执行检查。`etg-test-lab` 是唯一允许的测试根，实验室源码、脚本、文档和目录数据仍须通过通用路径、内容和大小检查。新增顶层目录时同步审查清单，运行 `python -I -B -X utf8 etg-test-lab/offline/Diagnostics/test_gitea_sync.py` 和完整树检查。

`check` 和 `push` 在内容去重前按路径读取候选 Git 对象的实际字节数。`docs/current/NEXT_GOAL.md` 上限 4096 B，`PROJECT_STATUS.md` 上限 8192 B，UTF-8 中文、换行及 BOM 均计入。超限时精简摘要并保留专题链接、旧失败与缺证；不要用工作区字符数代替暂存区或提交大小。

JSON写操作用助手的 `--body-file`；改标签使用专用 `PUT /issues/N/labels`，Issue PATCH的labels字段不可靠。API仅本仓库、凭据来自用户级安全存储，禁止写进URL/文件/报告；当前HTTP仅可信局域网使用。

## 发行、历史与收尾

发行按需读 [RELEASING.md](RELEASING.md)：绑定commit/tag、插件包和整包、上一版以来累计说明、实际上传/回读。发行不等正式部署或产品验收；不用旧V47迁移工具认证新包。

每轮结束清理已无用途的下载/编译/运行副本，保必要输入和轻量结果，BLOCKED不绕过。Git历史检索见[历史入口](../history/INDEX.md)；旧内容不恢复成当前任务。无后台监听、无人值守上传或自动同步保证。
