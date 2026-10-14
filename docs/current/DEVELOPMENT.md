# 开发与验证入口

仓库位于合法游戏安装目录下的 `multiplayer_mod`。源码和测试由 Git 管理，
游戏/BepInEx 程序集、SDK 165、个人配置与存档不随克隆分发。
先读 [当前状态](PROJECT_STATUS.md)和 [接续 Goal](NEXT_GOAL.md)，不要执行旧接续中的授权。

## 实机长期授权

2026-10-15用户已授权本项目所有Issue及后续会话按需直接实机测试，
不再逐轮询问。详见[授权原话与执行边界](NATIVE_TEST_AUTHORIZATION.md)。
该授权覆盖旧禁止游戏/Unity/Wwise运行的历史限制；当前存档豁免、必要备份/改动审计、
进程归属、候选身份及每轮即时清理仍有效，不把豁免当成隔离证明。
测试目录加载候选与正式插件永久部署、对外发布分开核验。

## 构建

使用 PowerShell 7，禁 profile。C# 编译依赖本地游戏环境；原生桥另需匹配的 MSVC/SDK。
仅编译，不部署或启动游戏：

```powershell
New-Item -ItemType Directory -Path build -Force | Out-Null
.\build_and_run.ps1 -BuildOnly
```

正式部署和原生运行是另外的动作，须先核对当前有效授权、源码身份、备份及审计。
不能把 V47 已结束的一次性部署授权用于后续版本。

## 按修改范围验证

- 产品测试保存在 `tests/`，审计工具单元测试保存在 `tests/sync_audit/`。
  先读相应脚本参数与依赖，选择匹配本次改动的反例、回归和变异，不盲跑全部脚本。
  审计工具使用已安装 `UnityPy 1.25.4` 的 Python 3.13：
  `py -3.13 -B -m unittest discover -s tests/sync_audit`。
- `tests/run_real_play_probe.ps1` 是原生运行入口，不是普通无副作用的单元测试。
  测试需要当前源冻结、运行依赖与用户有效授权，本次迁移未启动它。
- `tools/sync_implementation.ps1` 是增量审计入口。创建新审计前核对输入；
  已退役输出不再保证历史整链重放，不能把缺输入的跳过记成 PASS。
- 旧 `GOAL.md`、验收细则及 19 份引用文档只在
  `tests/fixtures/legacy-goal-20261008/` 作为固定输入；83 项不是当前待办或完成率分母。
  `tests/test_goal_audit.ps1` 与 `tests/test_fullrun_coverage.ps1` 验证兼容行为，
  不代表当前 p131 全流程终验。
- `tools/update_document_index.ps1 -Check` 校验已删除旧文的 Git 恢复映射和 fixture 身份；
  无参数执行只更新短历史入口，禁止重新初始化旧任务。

## 反射运动恢复验证

[#17 本轮记录](issue17-motion-restore-20261012.md)及同名 JSON 绑定当前消费者和构建输入。
`tests/test_projectile_reflection_native.ps1 -Out <全新 local 子目录>` 直接编译 17 个产品文件，
另抽取世界弹丸成员原文；当前普通套件 225/0，包含运动水位、停模、父 scope、
延迟实例化、重复租约及 Agunim 恢复/拒绝组合。Unity 和原生方法体仍是替身。
`-ReviewRetirement -ExpectFailure` 本轮为 231/4，包装成功不改变测试失败；
不能删除这四个旧反例来宣布客户端授权完成。
300 源码全量 BuildOnly 的 383 项输入及响应集合一致，编译退出 0、有 50 项警告，
没有部署。正式 V47 插件与原生接受边界保持不变。

## 每轮测试清理

这与本轮约 226 GiB 的清理采用同一标准，是每轮测试的必要收尾，不等到整个 Goal 结束。

1. 测试前明确该轮输出目录和必需输入，避免把整份游戏或旧测试树反复复制进来。
2. 记录命令、版本、源身份、结果和未覆盖范围，保留轻量结果与输入身份清单。
3. 只留下继续开发确实需要的输入、当前基线、必要回退、活跃候选及问题的最小证据。
   测试失败本身不构成整目录永久保留理由；复现仍需要的输入则不能误删。
4. 测试进程结束后核验绝对路径、重解析点及真实依赖，实际删除临时运行目录、
   重复源码/程序集、可再生数据库和缓存，不另建整套压缩历史。
5. 复测占用，记录本轮新增、删除及剩余容量；仍保留的大文件写明用途。
   清理受阻、进程仍运行或占用异常增长时，单独记录 BLOCKED 及残留，
   不以测试通过冒充清理完成，不绕过执行策略。

旧 manifest 保持原样；退役输出不能用伪造回执补齐。
`tools/migrations/retire_test_outputs.ps1` 及其日期策略是本次一次性迁移工具，
不能把旧删除清单当作未来新测试的自动清理任务。
当前 `finish-audit-storage.ps1` 只提示策略，不代表已经实际清理。
执行细节与本轮实测见[存储清理](STORAGE_CLEANUP.md)。

local 的唯一入口是 `tools/prune_local.ps1`。经 [#20 执行验收](issue20-execution-20261012.md)，
旧 schema 1/2 和只读盘点仍不可执行；独立 schema 3 使用
`-PrepareManifest` 后核对计划，再以 `-ApplyPlan`、精确 `-ApprovePlanSha256`、
`-ConfirmQuiescent` 执行。不得绕过入口、重新尝试已消费计划或重试旧策略拒绝。
逐文件来源/当前用途、同一排他句柄与祖先身份、刷盘回执均必须成立。
新增 runner 参考 `tests/test_projectile_reflection_native.ps1`，在生成前接入
`tools/prune_local_outputs.ps1`，最终结果落盘后记录完成；只有本轮全新可再生产物可申报，
不能收编旧目录。失败仍保留原 FAIL，未获准清理的残留说明实际原因和用途。
操作及边界见 [存储清理](STORAGE_CLEANUP.md)。
执行回归 `tests/PruneLocalExecution.ps1` 为 99 项，包含真实 NTFS 句柄及中断；
`tests/test_prune_local.ps1` 的 43 项只验证旧只读/拒绝边界，
`tests/PruneLocalAdmission.ps1` 的 137 项验证只读来源合同，不混为游戏原生验收。

## 同步收尾

按 [Gitea 协作流程](GITEA_WORKFLOW.md)更新 Issue、提交明确路径、推送并核对远端。
每次测试的清理范围、前后容量与必要保留项一并记录，不把大体积原始输出上传到 Git。
