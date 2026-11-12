# 项目审查

日期：2026-11-11。用户要求通读项目，修复可信的损坏、不一致、低效与过时内容并交付Issue/PR。反编译源码仅作行为对照，不提交或修改。审查起点`16ef5c3d`，首个交付候选基于`6db9c5fd`。其他会话的主线增量与用户未提交文件保留；不并发合main。

## 已核验与交付

| Issue | 确认范围 | 当前结论 |
|---|---|---|
| [#744](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/744) | Gitea非GET请求在不确定写入结果后自动重发 | 修复仅GET保留重试，写失败提示回读；独立API离线6个test方法通过，独立静态核验confirmed，提交PR。没有NAS曾重复记录的实测主张 |
| [#745](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/745) | 同一连接身份/世界代的普通主动道具拒绝未确认，32条后阻止后续请求 | 独立静态confirmed，修复中。换代/身份重绑会清表，不是跨会话永久失效 |
| [#818](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/818) | 根开发说明仍要求旧SHA身份绑定，与现役指南冲突 | 保文件改短导航，2/2（本轮+2），实际目标/限定diff检查及源码、命令raw分核完成；实际消费者影响未证，无产品/实机验收。[轻量证据](evidence-rootdev818-20261112/summary.md) |

### #744当前整合

原PR746交付`ac06bbd2`，在PR748基线`458b5d9a`上正常合入组合`6e5ba254`；两源文件相对原交付无差异。execute-715在组合再次独立执行API6test，exit0；verify-534-product回读真实api.log与代码确认限定修复。当前3/3（本轮+0），按授权合入后关工具票，不把工具通过当游戏验收。记录在`%TEMP%\etgm-triage-20261110\integrated-474-534-744-build-r1/checks.json`及`api.log`；未跑相邻sync套件，旧BLOCKED保留。

### #744原执行证据

冻结候选：`6db9c5fd`上的`tools/gitea_api.py`、`tests/test_gitea_api.py`；编辑与执行检查分离。执行命令（`<candidate>`为受检工作树）：

```powershell
& "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" -NoProfile -NonInteractive -Command 'python -I -B -X utf8 -m unittest discover -s "<candidate>\tests" -p "test_gitea_api.py" -v; exit $LASTEXITCODE'
```

- timeout120000ms，exit0，`Ran 6 tests in 0.005s / OK`。测试载入该候选真实`call()`，只mock网络opener与sleep，无NAS/凭据访问。
- 覆盖POST副作用后504/URLError不重发、四种写方法不重发、GET错误后重试、五次预算、501不重试、JSON/空响应与请求正文。
- 首次checker未执行测试，结果BLOCKED保留；明确冻结后的窄跟进才产生上述API通过。相邻`test_gitea_sync.py`依旧BLOCKED：自身在`local/`创建并直接清理临时repo，与现行清理合同冲突，未执行也未改成通过。
- `git diff --cached --check`、工作树与暂存差异检查通过。仓库安全检查通过。原始API stderr保留在本机TEMP的`check-744-api-followup-20261111-odktj0zg/api-unittest.stderr`。
- 没有游戏/Unity/Steam运行，无实机/像素/性能验收，无部署/发行，未使用WINDOW。

## 实际覆盖与边界

已完成一次按子系统的只读广度扫描和部分深入阅读：会话/恢复/楼层就绪、敌人与Boss生命周期、主动道具/拾取/统计镜像、玩家播放/弹丸生产与渲染、构建和Gitea工具。不是全库逐行覆盖，也不是全测试通过。

- 会话：深入Session、Floors、Reconnect、RecoveryReadiness/Completion、SteamLobby/Transport/SocketsTransport主体；UDP适配器、Sockets尾部、native桥与完整codec未覆盖。本轮移交另一Steam专项会话核验网络原始候选，不重复写。
- 敌人：深入移除/tick/宽限/清理、EnemyReplicaLifecycle、BossPresentationLifetime、BossDeath/Children、EnemyChildPlayback；专用Boss驱动、全部资源/wire仍未逐个审查。
- 世界：深入ActiveEffects请求/回执、Pickups延迟结果/重置、Stats镜像；Currency、商店、Shrine与全部恢复未全读。拾取原始候选移交金币/拾取专项会话独立核验。
- 表现：完整读Playout/SampleHistory/ProjectilePresentation及PlayoutTests；Weapons、PlayerShots/Production、Meshes、Goop/Projectiles只读相关片段；beam、反射和多数材质链未完整覆盖。
- 工具：读build_review_candidate、build_and_run、gitea_api/sync及相邻测试；其他工具/历史文档/生成物不因年代或名字直接删除。

未核验候选不按已确认缺陷对外定案，不随意扩展现有Issue验收。后续沿未覆盖范围继续；现有功能票、真实失败、未验项不被本审查覆盖或洗绿。

## 清理

API单测用`-B`禁Python缓存，未生成游戏副本。保留本轮补丁、最小测试日志与开放候选；旧用户WIP、local、.codegraph、正式插件、资源/存档未触碰。含历史tracked local的worktree不绕prune入口删除；待按真实依赖核准后退役。不统计回收字节。
