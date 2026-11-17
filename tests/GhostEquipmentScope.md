# #1216 幽灵装备限定回归

基线 `03d04cbc`。对应原票前三项的源码与离线部分；第4项真实双持、光束、宠物死亡救援表现未运行。本夹具不增加票面条件，不改变 #481、#487、#917 的旧失败或缺证。

```powershell
pwsh -NoProfile -File tests/test_ghost_equipment.ps1 `
  -GameDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon' `
  -DecompiledDirectory 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled' `
  -OutputDirectory "$env:TEMP\etgm-1216-equipment-review"
```

真旧对照使用另一个新输出目录，并加 `-BaselineRevision 03d04cbc -ExpectRegression`。读取该提交真实产品源码；旧版不存在新装备文件时不安装新钩子，不插入替代修复。对照必须实际观察双持空引用、副枪漏停火、本地增益残留及远端标记残留，不能只以缺少新文件判回归成立。

覆盖：

- 读取实际 `Assembly-CSharp.dll` 的 Cecil 元数据，核查两个目标方法和五个注入字段、`CeaseAttack` 可选参数及幽灵 getter。只读程序集，不加载运行游戏。
- 使用真实 Harmony 给受控类型安装实际产品前置。双持 `CheckStatus`、`PlayerUsingCorrectGuns` 从本机 decompiled 原样提取；激活/禁用外围有桩。覆盖已激活与未缓存拥有者的幽灵、活人、离线、无插件、无主枪和非玩家拥有者，以及复活后重新检查。
- 从实际 `ApplyCoopDowningNative` 提取置幽灵前的停火块，覆盖主副枪、单持、无枪及库存保留。枪的停火、光束对象为受控桩，不证明 Unity 真实光束已停止，也不将未执行的其余倒地方法当运行覆盖。完整入口仅检查安装接线与停火在置幽灵前的顺序。
- 宠物使用原生 `Update` 中鲁特琴尾段，之前的 AI 更新用计数边界。真实产品前置通过 Harmony 注入字段引用，不能替换整个 Update。覆盖活人正常增益、幽灵清理、重复 tick、离线、复活再获增益和普通停止。
- 复用现有 `CompanionLuteBuffTests.cs` 的受控资源/传输边界，运行当前产品的采样、发送、记录编解码、接收应用及呈现/回收方法，核实本地 VFX 清空推进既有发送，远端只移除 buff、保留宠物身体，复活后可再次显示。

输出只在指定新 TEMP 目录。前台编译与执行结束后移除本轮生成源码和测试 EXE，保留 compile.log、test.log、result.json；不复制游戏程序集、写 local、启动游戏或执行存档。完整产品编译、独立核验由另一个职责执行者完成，不用开发者自测代替。

开发阶段失败保留：r1 夹具缺 System.Core 引用导致编译失败；r2 未缓存副枪夹具错误指定 PartnerGunID，42项中1项失败。两处均只修夹具，未为通过改产品；旧日志保留。

2026-11-17 最终开发自测：`%TEMP%/etgm-1216-equipment-dev-r4` 为43项/0失败，实际旧源码 `%TEMP%/etgm-1216-equipment-baseline-r2` 为43项/13失败；两者编译0，旧版测试退出1且上述四类回归均实际被捕获。r3及首轮baseline为增加真实Harmony接线检查前的42项版本，不代最终结果。输出目录仅保留轻量日志及结果，生成源码/EXE已清。此记录不是独立执行或完整产品编译，未实机、未用WINDOW。
