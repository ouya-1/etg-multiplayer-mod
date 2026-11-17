# 死亡流程独立验证与审查

最终产品候选 `f649c2ee`，文档后继不修改产品。关联#1212–#1219及#413。编辑工作者、命令执行者、静态反驳核验者分开；未游戏、部署、发布、使用WINDOW。

| 范围 | 独立执行结果文件 | 结论 |
|---|---|---|
| 死亡入口 | death-entry.json | 36/0；真旧36/21，无异常；真实原生IL只读，Harmony执行受控对象。 |
| 猪续命 | hero-protection.json | 最终1436/0；Hero恢复保护不断档。 |
| 生命状态 | life-state.json / life-state-before.json | 13场景65断言通过；真旧6场景失败。Join/网络/原生复活是端点。 |
| 保护/状态/坑键 | revival-state.json / revival-state-before.json | 185/0，真旧36业务失败；真实产品组合，原生对象与烟雾事件模型为端点。 |
| 特殊复活 | recovery-completion.json | 320/0；五项合成 observation 不计通过。专用原生协程仅验证被正确分派，不执行Unity。 |
| 装备 | ghost-equipment.json / ghost-equipment-before.json | 43/0、真旧43/13。原生双持切片及实际产品钩子；光束端点不证明真实伤害已停止。 |
| 呈现 | death-presentation.json / death-presentation-before.json | 43/0、真旧33/17；旧版10项未执行。资源、材质、渲染是受控边界，不是像素验收。 |
| 相邻呈现 | presentation-adjacent.json | 弹丸残影35/0、footprint子段35/0；外包96字节门另验。 |
| 矿车 | minecart.txt | 34场景774项通过，真旧144目标失败、0异常；完整Tick与释放方法，真实物理未验。 |
| 最终构建 | final-build.json | 528源、0错103警告，compile scratch已清。 |

独立静态核查否决并促成两次修正：坑死 `pitfall` 枪/手键遗漏；保护释放时必须保留同一玩家仍持有的另一层保护。后续核准原生死亡插入点、原续命/事件顺序、槽位水位与救援取消、特殊回执、双持/宠物、hollow/尸体及矿车乘客修改。静态不记玩法通过。

旧失败：`recovery-integration-failed.json`为副枪停止间缺原validate；`recovery-ordinary-fixture-failed.json`为普通用例未释放recovery owner。两次均320/1，现已纠正并重跑，旧记录保留。`recovery-old-special.json`、`recovery-missing-kind.json`包含当时组合额外失败，负控只证明所列目标能被拒绝，不冒精确缺陷数量。`recovery-before-development.json`是开发者真旧320/25，来源与独立结果分开。

每个runner命令和输入路径在轻结果中。入口分别为 `test_player_death_entry.ps1`、`test_player_revival_state.ps1`、`test_player_life_state.ps1`、`test_recovery_completion.ps1`、`test_ghost_equipment.ps1`、`test_death_presentation.ps1`、`test_death_presentation_adjacent.ps1`、`test_minecart_death.ps1`；完整编译用主仓 `tools/build_review_candidate.ps1 -SourceDirectory <候选src> -OutputDirectory <新TEMP>`。无新增哈希门。

结果只支持当前有界源码修复。真实双端死亡→幽灵→正常救援后的操控、相机、伤害、碰撞、像素、Steam及全流程均未实机验；#413原3/6等旧缺证不补勾。开发初次死亡入口scratch的所有者拒绝保持BLOCKED，其余本轮生成源码/二进制已由来源入口清理，仅保轻量结果。
