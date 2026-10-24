# 游戏父目录 `AGENTS.md` 的 Gitea 镜像

> 本文件保存 `multiplayer_mod` 的游戏父目录 `../AGENTS.md` 的共享副本。
> 本地实际生效的仍是游戏父目录原文件；此镜像不会自动覆盖它。
> 本次镜像的源文件 SHA-256：`C4D159FA681C7A29E1895915DBE5EDF1FCB8E10E13BF344501610DEC9B1EE304`。

---

# Local Agent Operations

## Windows Shell

- Use PowerShell 7 with profile loading disabled. The verified executable is
  `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`.
- Preserve the separator before `.cache` when writing worker task briefs.
  Do not substitute Windows PowerShell 5.1 or bash command pipelines.

## CodeGraph

- In a repository containing `.codegraph`, use `codegraph explore` before source
  searches or file reads for code understanding. Do not rebuild the index or
  query its SQLite database manually as a substitute for the supported command.

## Task Artifact Cleanup

- At the end of every small task, promptly remove confirmed disposable temporary
  files and regenerable caches. Do not accumulate them until the overall goal ends.
- 后续每轮测试结束都按本轮标准清理，不等到整个任务或 Goal 结束。
  测试前明确输出目录，结束后保留必要输入、当前基线、活跃问题的最小证据和轻量结果，
  删除临时运行副本、重复快照及缓存，并记录清理前后占用；失败不自动保留整套产物。
- Verify absolute paths, ownership, live processes, and evidence dependencies
  before deleting. Use native PowerShell operations within the checked workspace.
- 历史引用、曾经失败、旧检查点、pin 和旧清理映射不构成永久保留理由。
  已结束测试的原始日志、重复源码/程序集、可再生缓存和旧无损内容库可以直接删除，
  不再强制保留 baseline/最新四份/全部失败或其压缩副本。
- 保留轻量结论与身份记录，明确记录退役范围和回收字节。旧完整回放可以失效，
  但不得篡改历史 manifest 或把删除输入后的未运行检查记作通过。
- 清理不能破坏继续开发的实际输入。inventory-index.sqlite 是否保留须按当前调用
  核验，不因扩展名或旧策略机械判断。下一轮需要重建的输入应明确记录。
- 后续细则见 multiplayer_mod/AGENTS.md。正式插件、游戏资源、存档、配置、
  .codegraph 不属于本轮清理对象；产品验收标准不因存储清理而放宽。
