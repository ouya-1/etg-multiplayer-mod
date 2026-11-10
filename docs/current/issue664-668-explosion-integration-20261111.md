# #664/#668 爆炸尾段整合

基线`0336f931`，原PR #666 `5c704eee`、#669 `c88e2593`；整合产品/模型`18bef002`，焦痕checker修正`a362e5d3`。保留#654的scorch，同一次SpawnVFX返回实例依次承接默认声、原child Launcher、焦痕层处理；不再调用Exploder，不改协议231。声源取返回VFX的(x,y,y)、原event及Destroy(5)；Launcher沿terminalCollision normal分定向/径向，不传逐碎屑随机身份。

## 实际检查

独立执行方使用指定PowerShell 7 `-NoProfile -NonInteractive`；候选根C=`G:/SteamLibrary/steamapps/common/Enter the Gungeon/etgm-integ-1110`。r1全部针对clean `18bef002`，命令各一次。下表命令路径相对C；TEMP为用户临时目录。

| 检查及实际参数 | timeout / exit | 结果 |
|---|---|---|
| `tools/build_review_candidate.ps1 -RetainCandidate -SourceDirectory C/src -OutputDirectory TEMP/etgm-664-668-build-20261111-r1 -CompileTimeoutSeconds 120` | 180000ms / 0 | 420源63资源18引用，0错误73警告 |
| `tests/test_projectile_creation.ps1 -Out C/build/explosion-664-668-creation-r1` | 120000ms / 0 | compile/test均0，39项通过 |
| `tests/test_arc_marker_retirement.ps1 -OutputDirectory TEMP/etgm-664-668-arc-20261111-r1` | 120000ms / 0 | compile/test均0，7项通过 |
| `tests/test_projectile_scorch.ps1 -SourceDirectory C/src -OutputDirectory TEMP/etgm-664-668-scorch-20261111-r1` | 120000ms / **1** | 7项中2失败，见下文 |
| `tests/test_projectile_explosion_debris.ps1 -SourceDirectory C/src -BaselineRevision 0336f931 -OutputDirectory TEMP/etgm-664-static-20261111-r1` | 120000ms / 0 | 7项静态通过；未执行Baseline变体 |
| `tests/test_projectile_explosion_sound.ps1 -SourceDirectory C/src -BaselineRevision 0336f931 -OutputDirectory TEMP/etgm-668-static-20261111-r1` | 120000ms / 0 | 8项静态通过 |
| 同声音命令，`-Variant NoDefaultGate -OutputDirectory TEMP/etgm-668-gate-negative-20261111-r1` | 120000ms / 1（预期） | 8项中唯一`returned-visual-and-default-sound-gate`失败 |

creation编译真实产品方法/完整presentation与假Unity边界，新增三个case具体核prefab和返回实例不同、碰撞法线、径向、声源位置7/8/8、独立emitter及5秒参数、焦痕、重复Stop与null返回。Arc同样为真实产品切片/完整文件加模型边界，不是Unity实机。另三种静态入口只有CSharp5 Parse/AST，不等类型绑定、CLR或原生。

## 焦痕失败与修正

r1真实失败是`returned-visual-scoped-to-existing-effect`和`no-added-gameplay-or-random-launch`。独立静态核验确认：旧字符串要求visual判空后立刻出现scorch，且无条件禁止全部Launch，与本次合法SFX/child消费者冲突；产品仍只有一次SpawnVFX且保留scorch。没有据此豁免失败或改产品。

`a362e5d3`只修改checker：AST限定同一effect/返回visual作用域及声明顺序；仅允许该visual直接枚举ExplosionDebrisLauncher的原两overload分支，保留Exploder/伤害/死亡/Random禁令。三个原层级负控不改。独立静态确认此兼容修正；它不证明所有中间语句可达，也不独自要求必有且唯一一个Launcher循环，相关行为由debris/creation另核。

r2四次均运行`tests/test_projectile_scorch.ps1 -SourceDirectory C/src -Variant <组> -OutputDirectory TEMP/etgm-664-668-scorch-<目录名>-20261111-r2`，各timeout120000ms，clean `a362e5d3`：

| 组 / 目录名 | exit | 实际7项红集 |
|---|---|---|
| Candidate / candidate | 0 | 无 |
| NoLayer / nolayer | 1（预期） | native-scorch-child-background-layer |
| WrongLayer / wronglayer | 1（预期） | native-scorch-child-background-layer |
| WrongObject / wrongobject | 1（预期） | 上项及no-root-or-prefab-layer-write |

执行方直接读取每份result核精确红集。r1失败不回写；r2只改checker，未重跑未改动的完整编译/creation/Arc/debris/sound。完整编译及Arc的result由主控直接读，其他执行证据由独立执行方交接，源审由独立只读核验方完成。

## 结算边界

两票均保留**1/4（本轮+0）**：未在整合候选重做S2全部baseline/变体，不因当前相关检查通过补勾。按用户最新要求合入后关闭直接功能Issue与原PR重复入口，不关闭总表。源码合入不等实机通过，R1/R2、Wwise听感、碎屑像素/寿命、双端相位仍未验；未用WINDOW，N/T不适用；未部署或发行。

r1日志`C/build/issue664-668-{build,creation,arc,scorch,debris,sound,gate}-r1.log`，r2为`issue664-668-scorch-{candidate,nolayer,wronglayer,wrongobject}-r2.log`；各输出保原result与必要编译/test日志。creation与Arc入口已清生成源/程序，静态入口未生成程序；保当前完整候选DLL作本轮基线，未触碰local、旧拒绝范围、游戏资源/配置或他人输入。
