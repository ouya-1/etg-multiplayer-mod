# 水奖励与关联夹具维护核验

候选W `2652963daee6bc2c3f34c3ae8ea36d80f6b37e50`，基线PR824 `f9ce0e98`，主控Git报告committed/clean/writer停止。`verify-demon555-current-fixtures`最终 **confirmed，仅维护保留原测试业务意图、断言组与负控定义的STATIC范围**。不是执行或整体正确性证明。

初7次Read/6源+1diff缺原水维护diff，原100/4负等价当时unverifiable；主控补原PR1fd5390a→当前2652963d的两水文件diff后追加1Read，最终8次Read/6源码+2diff，解除该特定缺证。未改写原partial，不扩产品审计。

- 原水维护diff5–9/133–139：硬码225迁真实Protocol切片；23–30原offset列表和!Valid保持，仅offset7改与当前不同；58–75两个13改实际水kind；76–85适配Torch前置而保水tick；33–54/87–95新增9family、原调用顺序/异常门保持。runner100–163未改四负控及接受条件。确认原100意图保留，不是逐字相同。
- TorchStateTests194–216坏revision仍拒，218–293原业务观测，317–327异常计unexpected/非零；test_torch_state70–81五负控保，98–126联合compile0/run1/具名FAIL/unexpected0。真实水Wire补入，新增water Apply显式throw，默认路径保持、可显式传Managed/Core。
- CursePotPresentationTests246–252补两个installer边界及water state/Chest terminal显式throw，461–462用CompatibilityRevision；480–862原业务未删，864–881异常不冒绿。runner147–243仍实际Curse/Protocol/Reliable/Ledger及Environment切片，编真实两Wire；108–141四负定义未动，本轮仅计划正例。
- 水runner59–89提实际成员和Mod唯一Environment case语句，只是局部return；115–122编实际水产品、两Wire和Ledger。fixture133–146跨族Apply throw；207–223九次family/shape，225–302实际调用被测业务，346–361异常非零。runner90–99四负控与132–145退出/具名FAIL/unexpected0门保。
- Curse cleanup254–288检查祖先/owner、CIM两字段排自身、全名单预检再删；335–337在run/cleanup错误时非成功退出。旧outcome297–300/326只代表CLR结果，cleanupError另在331，不能单读PASS当整轮成功；固定wrapper的联合接受另由执行结果核确认。

静态名义完整计数水109、Torch87、Curse75，不拿作实跑。旧BaselineRevision模式未验；完整dispatcher、Unity运行与真实收益不是此核范围。无shell/Git/编译/测试/写入；实际执行证据另核。未用WINDOW。
