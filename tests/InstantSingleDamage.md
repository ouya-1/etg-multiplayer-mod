# #44 瞄点单目标瞬时伤害离线夹具

基线为 `c8323c85ee3c31c2bedd2147ff21b8cecc36ab4a`。`test_instant_single_damage.ps1` 从指定候选树提取 Combat、目标适配、安装入口与 ACK 处理成员；原版完整 `InstantDamageOneEnemyProjectile`（含 `Move`、`ProcessEnemy`）和 `Projectile.ModifiedDamage` / `HandleKnockback` 来自安装目录反编译源码，仅在 TEMP 编译执行，不复制到仓库。

## 可复现输入与运行

每次先由资源入口从游戏安装的三个 bundle 重建精简快照；需复用现存 UnityPy 1.25.4，不执行 `py_compile`：

```powershell
$resource = Join-Path $env:TEMP ('etgm-r18-resource-' + [guid]::NewGuid().ToString('N') + '.json')
python -I -B -X utf8 'C:/Users/admin/AppData/Local/Temp/etgm-r18-instant-single-worktree/tests/InstantSingleResources.py' --game 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon' --unitypy-path (Join-Path $env:TEMP 'unitypy_site13') --output $resource
$out = Join-Path $env:TEMP ('etgm-r18-single-' + [guid]::NewGuid().ToString('N'))
pwsh -NoProfile -File tests/test_instant_single_damage.ps1 -ResourceFile $resource -SourceRoot 'C:/Users/admin/AppData/Local/Temp/etgm-r18-instant-single-worktree' -Out $out -Control Current
```

资源生成器读取 PickupObjectDatabase 与三个资源 bundle 中真实 `Gun.CriticalReplacementProjectile` 指针，确认 537 为唯一启用项、761 禁用且二者指向同一 Critical projectile。只输出组件、字段和绑定所需轻量 JSON，不保存原始 typetree。运行器校验资源名、100 伤害、150 力、白闪、sticky 与 Firework 命中资源；也可用 `-Control Baseline` 或五个定向负控复现差异。

## 覆盖与判定

- 原版 `Move/ProcessEnemy` 在 Harmony CLR fixture 中运行；瞄点与 Owner 中心刻意不同，覆盖 nearest replica、tie 的原生列表顺序、房间/楼层、普通敌人及对象激活筛选、单目标和同调用退场。
- 原版 `HandleKnockback` 是实际提取方法；夹具 `KnockbackDoer.deathMultiplier = 2` 是明确的模型值，用来验证原生乘法和 300 力度，不表示游戏默认倍率为 2。150 力来自上述真实资源快照。
- Combat 使用实际选取的本地伤害前置、36B 请求、host inline/deferred 落地与 ACK；涵盖 0 伤害携力、固定击退方向、延迟抑制、host 普通/active 准入、死亡/Gone/未engage仍按原票范围受理、客户端重试、host 去重及缓存 ACK。
- 包验证器直接复用 `IsCompletePacket` 的原方法入口和 `MsgEnemyHit` switch section：36B 有限力有效，35B、37B 与 NaN 力无效；未改写该产品分支。
- 8 个当前正向场景离线通过。固定基线编译后只在目标选择断言失败；`NoTargets`、`DisabledActor`、`BossMultiply`、`NoForce`、`WrongDamageDirection` 各编译并只触发各自预期行为断言，均无 Runtime ERROR。每个变异记录确切替换命中数。

所有场景均为 CLR/Unity 模型，不运行 Unity、游戏进程、Wwise、Steam 或多人连接。它验证源/协议/host 逻辑路径，不替代实机目标、视觉、性能、压力及双端生命周期验收；因此 #44 保持 `0/8 (+0)`，不将夹具通过勾作产品验收。输出目录留轻量 `result.json`、跨度与编译/测试日志；生成源码、程序集和依赖副本由现役离线入口在 TEMP scratch 内清理。
