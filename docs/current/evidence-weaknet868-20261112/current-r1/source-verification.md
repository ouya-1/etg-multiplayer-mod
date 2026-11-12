# 当前首枪源码及适配核验

独立wf-verifier/Opus verify-weapon868-current-source：限定静态confirmed；11调查calls、6source含adapter+diff，无shell/编译/执行。候选856b3290ad54b1f0f9961d6cbfe6a2c4301896f7，main提供merge/freeze/clean来源，未亲Git。当前回执另核，不能静态代test。

Session552/563–564/597/621–641：Footer先准入更新再Feed入枪几何，同seq修订不推进clock。Playout115–121/145–164/168–216新增字段同帧，离散state选整shown帧，原位置插值/外推保。Mod5404–5459每draw先清presGunPlayed，body/gun取同shown，失败/首样本回当前，随后同rootweapon。

Weapons1731–1933：当前id/descriptor/resource/sprite/phase/operation门先执行，只有samegun取历史angle/offset；footerMirrored独立历史visual.mirrored、charge用footer。1671–1675/2190–2193/2348–2395：180置true/90保持true、现anchor只有镜像变化翻y。父链仍历史gun.transform，不能称VFX完全不受buffer、spawn未执行。PrimaryTests58–82/104–147/149–252/257–262是真gate/footer/feed+12primary与1charge检查，UsesVfxfalse/NOTRUN，legacy委托原Main。

控制区adapter98–115/124–140/144–198/200–215/219–250只candidate，当前table/全fixture指向CandidateRoot/tests；原Roslyn提取/实际Draw/4完整源/flags/30秒children/legacy路由/cleanup保，旧sourceelse不可达、baselineCommitnull/BaselineExecutedfalse、不跑原negative。cleanup日志保旧“git-show source copies”仅通用字面，此路径没生成该副本；不代表负控执行，当前已经运行不改受检脚本/日志追绿。

所给4产品hunks没触Shot/damage协议或GoopAudio，不据此证明所有旧功能正确/第二wholeSession伤害验过。此核未亲读weapon104/运行raw，不把legacy路由保留当104pass，实际数值由后续独立回执核。原2/3+0、实机/VFX/Steam/像素/WINDOW缺证不补。