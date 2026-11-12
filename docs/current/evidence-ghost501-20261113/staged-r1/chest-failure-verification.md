# S5 Chest首轮失败因果

独立Opus`verify-ghost501-chest-floor-failure`，8calls/2源码+main手递两个helper，未执行。raw compile0/run1、137/1与唯一FAIL confirmed；执行者是main非编辑，非独立checker，早期归属误写已撤回。

当前BuildCoopLifePacket Lifecycle1505–1515写真实hostFloorCounter到0x60+12，1583也以该头给life.anchorFloor，不是独立Chest元数据。fixture ChestRevivalTests1226–1242 host=FxHost→packet→client→FxSetFloor(3)；main亲读726为myFloor=floor、1076–1079为FxEndpoint(false,0,false)，独立核已读565–573默认hostFloorCounter/myFloor2，闭合host2/client3。新增1564–1565的2<3整包return，在1615–1618应用life/revision/mode之前。因此旧断言“异层包仍应用倒地life”必失败，正是S5主动拒旧楼层的合同变化。

“header只是Chestmetadata所以应放旧life”refuted；本FAIL未证明产品guard错误，旧fixture预期过时confirmed。最小维护保guard与测试强度：旧floor检查拒包/不推进revision/Chestmode不变，真实host3/client2未来楼层包另检查runlife接收但不启Chestmode，samefloor保。修后需实际执行，不能直接写通过；不删断言/手写Alive结果。全产品正确与未来case执行不是本核结论。
