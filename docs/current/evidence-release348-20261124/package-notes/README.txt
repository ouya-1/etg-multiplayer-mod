EtG Multiplayer v0.348.0 测试版

本包是《挺进地牢》多人联机 Mod 的测试发行，不是正式部署，也不代表整个联机项目已经完成。

插件升级包：
- 把 EtgMultiplayerMod.dll 和 etgm_native 整个目录一起复制到 BepInEx/plugins/，覆盖同名文件。
- 两样必须一起换；只换根 DLL 会保留旧桥，不保证可用。

首次安装整包：
- 解压到游戏根目录，即有 EnterTheGungeon.exe 的那一层。
- 整包会覆盖同名 doorstop_config.ini；如以前自定义过，请先备份。

升级前请退出游戏，备份旧插件和 etgm_native，并让所有玩家一起换到 0.348.0。
336 与 348 的 wire byte 都是 255，但兼容代不同，不能混用。

本版只做源码、离线与包检查；没有启动游戏，没有做真实 Steam/LAN、异地四人或正常难度全流程验收。
未替换本机正式插件，正式安装仍为 271。
