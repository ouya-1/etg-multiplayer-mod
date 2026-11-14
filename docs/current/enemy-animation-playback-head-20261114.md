# #931 专用子动画播放头与诊断（2026-11-14）

关联 [#931](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/931)，父审查#928；合法基线 `b801cc46`。独立树，不触主区版本/其它会话合并。

## 修复

- Coal眼睛0x1D及Dynamite vfx0xC6：原同clip纠偏仅SetFrame改变贴图、不改clipTime，下一Update按旧头回跳。原SetFrame前就地写`clipTime=frame`，保原>2/>6、0.2s限流、时间戳位置和共享播放helper。不新增Playing/Enabled字段，不修改0xC4冻结逐包贴帧。
- 两consumer返回实际clip lookup结果，诊断`clipResolved`不再凭输入非空/非零假报；true仅指lookup成功，不指Play成功或画面正确。1D补漏的收到frame，两处注释明确为收到值、非实时头。
- Pending桩修普通Loop Play同步播放头、Update推进；原reset改7→10真实差3填nudge表。新增Coal/Dynamite纠偏与后续推进、原阈值/节流控制，以及lookup/frame诊断；完整编入两个专用consumer及Wire，不抄重放模型。

## 实际检查

独立执行：修前编译0，原6cases过、新3cases全失败，9cases/330checks、test/runner1；修后9cases/344checks/failed0，test/runner0，局部4条CS0649 warnings。修前失败保留，不冒称编译失败。

完整私有编译：467源、63PNG、18依赖，compiler/runner0，100warnings、0errors。独立静态窄核confirmed：两播放头写入/lookup返回/收到值诊断、完整consumer测试边界和依赖正确。静态不替代命令实跑。

## 未验与清理

普通Loop分支离线验，不代原生连续帧序/像素；Once重播、Playing/Paused/Enabled、清clip、眼renderer、原生事件及其它wrap模式仍缺证，不顺带扩修。保#369/#370/#371及原v7FAIL/#194缺证；未用WINDOW，不实机/部署/发行。

自有TEMP测试exe/依赖桩及编译candidate/compile已核绝对路径、祖先重解析、owner和消费者后清掉，无清理BLOCKED；保修前/后完整轻量result.log与编译result.json。其它会话、local、正式游戏和.codegraph未触。
