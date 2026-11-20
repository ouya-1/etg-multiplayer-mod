# #1292 敌怪瞄准线与具名 VFX 编码

基线 `78873e18`，compat325/wire255。范围仅 `EnemyLaserWire`、`EnemyVfxWire` 编码及既有正零校验；不改变线上布局、记录验证或接收对象所有权。

当前进度：已勾 3/3（本轮 +3）。源码、离线回归、完整编译、安全检查与独立核验完成，PR #1294待接纳；实机未验。

两条编码改用现役 `ProjectileWire` 的小端 writer，直接写最终数组。VFX 无标志向量仍只接受正零：数值为零且倒数为正无穷；负零、非零次正规数及非有限值继续拒绝。有标志的负零保留原位模式。删除只包一层临时数组的 `WriteFloat`。五个现有独立编译入口补入 writer 依赖。

## 作者执行结果

`tests/test_enemy_presentation_wire_allocations.ps1` 编译完整产品 codec、协议与现役 writer，运行现有 laser 194 项、VFX 73 项，以及新增271项。新增覆盖各字段偏移、整数小端、偏移起点满批、正负零/次正规数/NaN/无穷、分配预算。两侧语义失败均0；基线七个成本断言失败，修后七个全过。

同一 x64 Framework CLR、每组4096次，数组基准也在同进程测量。单位是每次调用分配字节，包括返回数组；不是网络整链零分配或 Unity 帧收益。

| 调用 | 基线 | 修后 |
| --- | ---: | ---: |
| laser单包60B | 600 | 88 |
| VFX有向量1条 | 424 | 72 |
| VFX有向量32条 | 10472 | 1192 |
| VFX无向量1条 | 616 | 72 |
| VFX无向量32条 | 16616 | 1192 |
| VFX验证1条 | 192 | 0 |
| VFX验证32条 | 6144 | 0 |

`test_enemy_laser_sights.ps1`：wire194、runtime82、接线9，20个既有变异均检出。主仓 `tools/build_review_candidate.ps1 -SourceDirectory <候选src>`：544源、63资源、18引用，0错误/102警告，未保留DLL。

作者结果：

- 修前：`%TEMP%/etgm-wire1292-4cb5317192644f369a69f73b3e5ee720/result.json`、`result.log`。
- 修后：`%TEMP%/etgm-wire1292-4b60d2b31aac45a4841c642b33201d90/result.json`、`result.log`。
- 编译：`%TEMP%/etgm-wire1292-build-20261120/result.json`。
- 瞄准线：候选 `build/enemy-laser-sights-20261120-133611-213/result.json`。

上述生成源码、测试EXE、构建scratch已由各入口清理；保日志和结果，候选worktree供独核/PR使用。没有触碰local、正式插件、游戏资源、存档配置或.codegraph。其它四个旧入口只补依赖、未执行，不宣称其整套通过。未运行游戏，未用WINDOW，不部署发行。

## 独立核验

主控独立准备的字段/分配夹具在旧源复现五组分配失败，修后32项通过。随后将同一夹具指向PR #1294实际源码，32项再次通过，五组输出分配分别为88、88、72、1192、72。复核所有字段偏移、小端writer和正负零条件，无线上格式变化；补齐历史接收公平性核验器的writer依赖声明，该旧核验器未执行。此处是独立离线执行及静态核验，不是游戏验收。
