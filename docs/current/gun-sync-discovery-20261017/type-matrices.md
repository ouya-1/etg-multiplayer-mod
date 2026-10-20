# 枪械状态机分型矩阵

一个资源可以属于多个型；分类计数不可相加当枪总数或完成率。
格中代码的状态、理由、源码/通道和票归属见 `matrix.json.cellDefinitions`。每把枪和每个分叉均有独立7×7矩阵，不以本聚合表代替。

## 普通弹匣：单发/半自动

资源数：207。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W / T_pose | N_FX | N_DEBRIS / U_ANIM_MATERIAL | N_LIGHT / T_light | A_UI | N_SOUND / T_audio |
| 射击 | T_cycle / A_W / T_melee | A_W / T_pose / T_melee | T_vfx / N_FX | N_DEBRIS / U_ANIM_MATERIAL / T_casing | U_SCREEN / T_light | A_UI | T_audio |
| 蓄力 | N_CHARGE / A_W | N_CHARGE / A_W | N_CHARGE / N_FX | N_CHARGE / U_ANIM_MATERIAL | N_CHARGE / N_LIGHT | N_CHARGE / A_UI | N_CHARGE / T_charge |
| 装填 | T_cycle / A_W | A_W / T_pose | N_FX / T_vfx | N_DEBRIS / T_casing / U_ANIM_MATERIAL | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | T_cycle / A_W / T_melee | A_W / T_pose / T_melee | N_FX | N_DEBRIS | N_LIGHT / T_light | A_I / U_RECHARGE | N_SOUND |
| 失去与变形 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | U_FORM | T_audio / T_charge |

## 普通弹匣：全自动

资源数：76。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W / T_pose | N_FX | N_DEBRIS / U_ANIM_MATERIAL | N_LIGHT / T_light | A_UI | N_SOUND / T_audio |
| 射击 | T_cycle / A_W | A_W / T_pose | T_vfx / N_FX | T_casing / N_DEBRIS / U_ANIM_MATERIAL | U_SCREEN / N_LIGHT / T_light | A_UI | T_audio / T_beam |
| 蓄力 | N_CHARGE / A_W | N_CHARGE / T_pose | N_CHARGE / N_FX | N_CHARGE / N_DEBRIS | N_CHARGE / T_light | N_CHARGE / A_UI | N_CHARGE / T_charge |
| 装填 | T_cycle / A_W | A_W / T_pose | N_FX / T_vfx / T_reload-scene | N_DEBRIS / T_casing / U_ANIM_MATERIAL | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | T_cycle / A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | A_I | N_SOUND / T_beam |
| 失去与变形 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | U_FORM | T_audio / T_charge / T_beam |

## 普通弹匣：爆发

资源数：14。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W | N_FX | N_DEBRIS | N_LIGHT | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W | N_FX | N_DEBRIS | N_LIGHT | A_UI | N_SOUND |
| 射击 | T_cycle | A_W | N_FX / T_vfx | N_DEBRIS / T_casing / U_ANIM_MATERIAL | U_SCREEN | A_UI | T_audio |
| 蓄力 | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE |
| 装填 | T_cycle | A_W | N_FX / T_vfx | N_DEBRIS / T_casing / U_ANIM_MATERIAL | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | T_cycle | A_W | N_FX | N_DEBRIS | N_LIGHT | A_I | N_SOUND |
| 失去与变形 | A_W | A_W | N_FX | N_DEBRIS | N_LIGHT | U_FORM | T_audio |

## 多模块/霰弹：逐模块发射入口

资源数：66。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | A_UI | N_SOUND |
| 射击 | T_cycle / A_W | A_W / T_pose | T_vfx / N_FX / T_beam | U_ANIM_MATERIAL / N_DEBRIS / T_casing | U_SCREEN / N_LIGHT / T_light | A_UI | T_audio / T_beam |
| 蓄力 | N_CHARGE / A_W | N_CHARGE / A_W / T_pose | N_CHARGE / N_FX | N_CHARGE / N_DEBRIS / U_ANIM_MATERIAL | N_CHARGE / N_LIGHT / T_light | N_CHARGE / A_UI | N_CHARGE / T_charge |
| 装填 | T_cycle / A_W | A_W / T_pose | N_FX / T_reload-scene / T_vfx | N_DEBRIS / U_ANIM_MATERIAL / T_casing | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | T_cycle / A_W | A_W / T_pose | N_FX / T_beam | N_DEBRIS | N_LIGHT / T_light | A_I | N_SOUND / T_beam |
| 失去与变形 | A_W | A_W / T_pose | N_FX / T_beam | N_DEBRIS | N_LIGHT / T_light | U_FORM | T_audio / T_beam / T_charge |

## 有序弹体/模块序列

资源数：3。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W | N_FX | N_DEBRIS | N_LIGHT | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W | N_FX | N_DEBRIS | N_LIGHT | A_UI | N_SOUND |
| 射击 | T_cycle | A_W | T_vfx | U_ANIM_MATERIAL / N_DEBRIS | U_SCREEN | A_UI | T_audio |
| 蓄力 | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE |
| 装填 | T_cycle | A_W | N_FX | T_casing / N_DEBRIS | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | T_cycle | A_W | N_FX | N_DEBRIS | N_LIGHT | A_I | N_SOUND |
| 失去与变形 | A_W | A_W | N_FX | N_DEBRIS | N_LIGHT | U_FORM | T_audio |

## 蓄力与分档

资源数：58。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W / T_pose | N_FX | N_DEBRIS / U_ANIM_MATERIAL | N_LIGHT / T_light | A_UI | N_SOUND / T_audio |
| 射击 | A_W / T_cycle | A_W / T_pose | T_vfx / N_FX | N_DEBRIS / T_casing / U_ANIM_MATERIAL | U_SCREEN / T_light / N_LIGHT | A_UI | T_audio |
| 蓄力 | A_W / N_CHARGE | A_W / T_pose / N_CHARGE | N_FX / N_CHARGE | N_DEBRIS / N_CHARGE / U_ANIM_MATERIAL | N_LIGHT / T_light / N_CHARGE | A_UI / N_CHARGE | T_charge / N_CHARGE |
| 装填 | A_W / T_cycle | A_W / T_pose | N_FX / T_vfx | N_DEBRIS / T_casing / U_ANIM_MATERIAL | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | A_W / T_cycle / T_pose | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | A_I | N_SOUND |
| 失去与变形 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | U_FORM | T_charge / T_audio |

## 持续光束开关

资源数：30。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT | A_UI | N_SOUND |
| 射击 | A_W / T_cycle | A_W / T_pose | N_FX / T_beam / T_vfx | N_DEBRIS / U_ANIM_MATERIAL / T_casing | N_LIGHT / U_SCREEN | A_UI | T_beam / T_audio |
| 蓄力 | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE |
| 装填 | A_W / T_cycle | A_W / T_pose | N_FX / T_vfx | N_DEBRIS / U_ANIM_MATERIAL | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | A_W / T_cycle | A_W / T_pose | N_FX / T_beam | N_DEBRIS | N_LIGHT | A_I | T_beam / N_SOUND |
| 失去与变形 | A_W | A_W / T_pose | N_FX / T_beam | N_DEBRIS | N_LIGHT | U_FORM | T_beam / T_audio |

## 近战/挥击

资源数：3。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W | N_FX | N_DEBRIS | N_LIGHT | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W | N_FX | U_ANIM_MATERIAL / N_DEBRIS | N_LIGHT | A_UI | T_audio / N_SOUND |
| 射击 | T_melee | T_melee | T_vfx | N_DEBRIS / U_ANIM_MATERIAL | U_SCREEN | A_UI | T_audio |
| 蓄力 | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE |
| 装填 | T_cycle | A_W | N_FX | U_ANIM_MATERIAL / N_DEBRIS | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | T_melee | T_melee | N_FX | N_DEBRIS | N_LIGHT | A_I | N_SOUND |
| 失去与变形 | A_W | A_W | N_FX | N_DEBRIS | N_LIGHT | U_FORM | T_audio |

## 放置/召唤/改场景的枪侧触发

资源数：27。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT | A_UI | N_SOUND |
| 射击 | T_cycle / A_W | A_W / T_pose | T_vfx / N_FX / T_beam | N_DEBRIS / U_ANIM_MATERIAL / T_casing | U_SCREEN / N_LIGHT | A_UI | T_audio / T_beam |
| 蓄力 | N_CHARGE / A_W | N_CHARGE / A_W | N_CHARGE / N_FX | N_CHARGE / N_DEBRIS | N_CHARGE / N_LIGHT | N_CHARGE / A_UI | N_CHARGE / T_charge |
| 装填 | T_cycle / A_W | A_W / T_pose | N_FX / T_reload-scene | N_DEBRIS / T_casing / U_ANIM_MATERIAL | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | T_cycle / A_W | A_W / T_pose | N_FX / T_beam | N_DEBRIS | N_LIGHT | A_I | N_SOUND / T_beam |
| 失去与变形 | A_W | A_W / T_pose | N_FX / T_beam | N_DEBRIS | N_LIGHT | U_FORM | T_audio / T_beam / T_charge |

## 瞬时攻击的枪侧入口

资源数：2。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | A_UI | N_SOUND |
| 射击 | A_W | A_W / T_pose | T_vfx | N_DEBRIS | N_LIGHT / T_light | A_UI | T_audio |
| 蓄力 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | A_UI | T_charge |
| 装填 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | A_I | N_SOUND |
| 失去与变形 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | U_FORM | T_charge |

## 一次性/用坏/耗尽变形

资源数：8。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W / T_pose | N_FX | N_DEBRIS / U_ANIM_MATERIAL | N_LIGHT | A_UI | N_SOUND / T_audio |
| 射击 | T_cycle / A_W | A_W / T_pose | T_vfx / N_FX | N_DEBRIS | U_SCREEN | A_UI | T_audio |
| 蓄力 | N_CHARGE / A_W | N_CHARGE / T_pose | N_CHARGE / N_FX | N_CHARGE / N_DEBRIS | N_CHARGE / N_LIGHT | N_CHARGE / A_UI | N_CHARGE / T_charge |
| 装填 | T_cycle / A_W | A_W / T_pose | N_FX | N_DEBRIS / T_casing | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | T_cycle / A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT | A_I | N_SOUND |
| 失去与变形 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT | U_FORM | T_audio / T_charge |

## 协同换形态/胶水合并/双持

资源数：105。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W / T_pose | N_FX | N_DEBRIS | N_LIGHT / T_light | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W / T_pose | N_FX | N_DEBRIS / U_ANIM_MATERIAL | N_LIGHT / T_light | A_UI | N_SOUND / T_audio |
| 射击 | T_cycle / A_W | A_W / T_pose | T_vfx / N_FX / T_beam | T_casing / N_DEBRIS / U_ANIM_MATERIAL | U_SCREEN / T_light / N_LIGHT | A_UI | T_audio / T_beam |
| 蓄力 | N_CHARGE / A_W | N_CHARGE / A_W / T_pose | N_CHARGE / N_FX | N_CHARGE / N_DEBRIS | N_CHARGE / N_LIGHT / T_light | N_CHARGE / A_UI | N_CHARGE / T_charge |
| 装填 | T_cycle / A_W | A_W / T_pose | N_FX / T_vfx / T_reload-scene | N_DEBRIS / T_casing / U_ANIM_MATERIAL | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | T_cycle / A_W | A_W / T_pose | N_FX / T_beam | N_DEBRIS | N_LIGHT / T_light | A_I | N_SOUND / T_beam |
| 失去与变形 | A_W | A_W / T_pose | N_FX / T_beam | N_DEBRIS | N_LIGHT / T_light | U_FORM | T_audio / T_charge / T_beam |

## 楼层/等级/类型计数换枪

资源数：3。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | A_W | A_W | N_FX | N_DEBRIS | N_LIGHT | U_ROUTE | T_audio |
| 持枪待机 | A_W | A_W | N_FX | N_DEBRIS | N_LIGHT | A_UI | N_SOUND |
| 射击 | T_cycle | A_W | T_vfx | N_DEBRIS | U_SCREEN | A_UI | T_audio |
| 蓄力 | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE | N_CHARGE |
| 装填 | T_cycle | A_W | N_FX | N_DEBRIS | N_LIGHT | A_UI | T_audio |
| 耗尽与冷却 | T_cycle | A_W | N_FX | N_DEBRIS | N_LIGHT | A_I | N_SOUND |
| 失去与变形 | A_W | A_W | N_FX | N_DEBRIS | N_LIGHT | U_FORM | T_audio |

## 祝福刷新与胶带参数化入口

资源数：0。参数化触发，不伪造可获取资源分母。

| 生命周期 | 枪体动画/贴图 | 挂点与持握 | 枪口与枪身特效 | 抛壳/残骸/材质 | 灯光/屏幕效果 | 镜头/UI | 音效/音乐钩子 |
|---|---|---|---|---|---|---|---|
| 获得与切换 | R_blessed / R_duct-tape | R_blessed / R_duct-tape | R_blessed / R_duct-tape | N_SCOPE | N_SCOPE | R_blessed / R_duct-tape | R_blessed / R_duct-tape |
| 持枪待机 | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE |
| 射击 | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE |
| 蓄力 | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE |
| 装填 | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE |
| 耗尽与冷却 | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE | N_SCOPE |
| 失去与变形 | R_blessed / R_duct-tape | R_blessed / R_duct-tape | R_blessed / R_duct-tape | N_SCOPE | N_SCOPE | R_blessed / R_duct-tape | R_blessed / R_duct-tape |
