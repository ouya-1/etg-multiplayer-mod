# R1 交付后的继续开发提示词

以下正文可直接作为下一次任务提示词。执行状态以交付记录为准，本文件自身不授权当前 R1 任务提前进入 R2。

---

继续增量开发当前《Enter the Gungeon》IP 四人联机 Mod，从已交付的 R1 测试基础继续后续实施步骤。

工作区：`G:\SteamLibrary\steamapps\common\Enter the Gungeon`
项目：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`
执行依据：`docs/next-round-implementation-plan-2026-09-13.md`，按第 2 节依赖推进 R2-R14。
遵守 AGENTS.md；只有仓库根已存在 `.codegraph/` 才使用 CodeGraph，不自行建立索引。

## 先确认接续点

按顺序读取并核对：

1. `docs/currency-enemy-goop-implementation-plan-2026-09-12.md` 第 12 节的既有实施与 R1 接续。
2. `PROGRESS.md` 顶部及原始证据、`PROJECT_STATUS.md` 顶部。
3. `build/b10-round-summary.txt` 全文、`build/manifests/round-manifest-20260913-002403.csv`。
4. `docs/r1-delivery-2026-09-13.md`、`docs/r1-test-authoring.md`，以及交付记录引用的 run/result/manifest。
5. 新实施计划第 1、2、3、5、18、19、21 节，随后读取 R2 相关现有产品源码和测试。

R1 期间的冻结产品是 protocol 17 / recovery 2，build/deployed SHA256：
`0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`。
先比对当前源码、构建、部署及最新候选 manifest。差异先记录、归档；不要覆盖用户新改动或通过重建凑旧基线。
676/676、18/21 是历史结果，不能当作新一轮重跑。既有 IP/B0/H1/H2/C/E1/G1/G2-lite 不能重写成未开发。

## R1 不要重新展开

R1 的目标是九房测试场地、写用例的合同/模板和可复用执行工具，不是完成每一种玩法测试。
以 `R1-INFRA-READY` 交付记录作为 R2 入口；公共 DoD 未关闭不等于 R1 场地未开发。
若实际记录还未达到设施入口，只处理记录中的具体设施阻塞，不重新规划或重做地图。
catalog 的 draft 是后续功能测试草稿，不是 PASS，也不是必须全部填完才进入 R2 的前置条件。

后续新增或迁移测试一律复用：

- `tests/assets/test-dungeon/` 的 T01-T09、固定锚点、原生门/出口和 manifest。
- `tests/templates/R1Case.cs.template`、`TestCaseCatalog`、`TestCaseActions` 和显式编译列表。
- `Prepare -> AllReady -> Execute -> Observe -> Quiesce -> Reset`、逐事件基线屏障、独立原生 oracle。
- 房间/case 子集重跑、固定 seed、真实 UDP 故障计划、逐端原生证据与清理检查。

## 从 R2 实施

现在授权按计划实施后续批次所需的产品源码、协议/恢复格式、候选构建及受控部署变更。
这项授权只对本次后续任务生效，不回溯改变 R1 的产品只读记录。
先完成 R2 身份/时序/可靠事务及其真实专项验证，再按前置关系继续后续批次。
不要先做 Steam，也不要从零重写已有联机实现，不要只交审查报告、泛泛计划或待办列表。

R1 runner 当前主动锁定旧产品。新候选测试前先把候选验证和观察适配扩展为版本化输入：
保留旧基线的严格验证入口，按新 manifest 校验新候选；不能简单删掉 SHA/协议检查使任意 DLL 通过。
协议和恢复格式采用经实际代码验证的版本/指纹，拟议的 18/3 不能写成已经实施。
候选源码、DLL、fixture、codec、资产、配置必须绑定到同一新 manifest；不覆盖历史固定输出。

每批新增测试围绕本批机制，先在旧候选形成真实反例，再在新候选验证；不用随机枪数量冒充覆盖。
保留 R1 记录的产品 FAIL，包括死 owner 迟到弹和故障下领取检查；按所属批次查明或修复，不改成 SKIP。
钱包/HP、准确 body/collider、门、实体、墓碑、Goop、装备/恢复应读真实原生状态。
不能直接写钱包、HP、统计、ledger、水位来通过断言；影子、枪、三角形或 counter 上升不能代替真实结果。

## 安全和收尾

每次实开前检查已有 EtG 进程、正式配置和 Slot 存档；只管理 runner 创建的隔离测试实例。
保留固定 launcher、cursor guard、Job 回收和 watchdog，不关闭用户游戏，不放宽安全阈值掩盖挂起。
不修改系统防火墙，不擅自安装/升级依赖；日志、DLL、manifest、失败 attempt 只追加归档。
正常退出、装载失败和异常路径都要检查本测试的 hook、配置、资源和输入清理。

分别报告 infraResult/productResult 和 Host/Client1/Client2/Client3 的独立证据。
每批达到下一批入口后更新四份进度文档并继续，不以公共 DoD 暂未关闭为由停止所有可推进工作。
但不能绕过真实前置、把未实测写成通过，或把 stub/单机四开说成真实四机/公网/Steam 验收。
外部账号、SDK、四机或公网条件缺失时给出具体证据、最小阻塞及所需授权，继续不受其影响的步骤。
最终明确已实现、已实测、真实失败、未测和外部条件缺失；发布和公共 G 门槛必须另有实际证据才能关闭。

现在开始读取接续记录和源码，简短确认已有基础，然后实施和验证，不停在“建议下一步”。
