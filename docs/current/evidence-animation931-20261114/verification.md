# #931 当前280融合检查

接受基线main`b6b1e24c`/compat280，原PR936 head`f36bd343`正常融合为`2d42400d`。净五路径：两专用consumer、两测试及专题；公共版本、clear/reset、其它actor/renderer未改。

原tk2d clipTime为帧单位（ClipTimeSeconds除fps、Update加dt*clipFps、Loop取整mod）；SetFrame只贴图/previousFrame，不改头。原sameclip nudge分支就地写clamped frame再SetFrame(false)，保>2/>6、0.2s及原Play秒换算。返回bool仅实际lookup成功，诊断收到frame不承诺播放成功/像素。

独立执行两命令各一次exit0无timeout：full482源/63PNG/18引用、编译0/101警告；pending9cases/344checks/0失败、compile/test0。独立源码核及完整pending.stdout/outer/full摘要核完成；transcript只含命令/退出，不含子case原文，warning全文自清不冒亲读。原peer330/3修前失败仅采用其来源、不重跑。

Unity/native/transport是假边界；普通Loop局部不代Once/Playing/Paused/Enabled/清clip/眼renderer/events及其它wrap。#369/#370/#371旧验收和失败不改，实机/平台/存档未验，正式271不动，未用WINDOW。

生成pending EXE/dependencies与full scratch清理仅入口报告，full DLL当前保；未另清理或复跑。当前进度4/4（本轮+0），源码已由原PR936正常合main36e011c4并按授权行政关931，源码合入、实机未验，不关父928。
