# 当前水奖励执行证据核验

候选W `2652963daee6bc2c3f34c3ae8ea36d80f6b37e50`，工具C `db3b359e2903b22c9a9e0b0474fb7a8f670764f3`。`verify-demon555-current-evidence`：**confirmed，仅当前执行回执符合固定接受契约及水Cecil局部断言有具名PASS**。12次调查调用（含一次raw过大读取失败，后按小段读取），5源码/脚本与2JSON；无命令执行或写入，预算到限停止。

- result.json:2–25为候选/14输入副本；31–47、162–178、309–326、460–471、552–566、576–589、599–612为七child完整程序/参数/cwd/开始时间/上限。七exit0，字段与固定`check_demon555_current.ps1:37–59`一致。候选身份、snapshot、前后clean/outer0来自主控和执行者交接，不是verifier运行Git或逐字核对。
- Product：result57–69、120–155报告457源/63资源/18引用、compiler0/EXITED、0 diagnostic/100 warning，raw7有摘要。数字按builder来源，不冒独立重数csc。
- 水：正109/0/0；四负93/6、109/3、104/5、109/1，compile0/run1/unexpected0，result188–233与raw22/32/42/52/62相符。FAIL真实6/3/5/1，不是产品PASS。runner90–99/127–145要求summary、run1、具名FAIL及unexpected0，不要求负控与正控同数量。
- 火把：正87/0/0；五负58/6、74/9、87/2、87/1、87/1，compile0/run1/unexpected0，result336–390及raw77/87/97/107/117/127相符，保每组FAIL/summary。runner108–126联合外层接受；前两个变异定义/整夹具语义未在本次重审，夹具核另记。
- Curse：result518–546和raw132为75/0、compile/test0、error及cleanup.blocker空。原runner289–336允许outcome先PASS后另记cleanupError并throw，但固定script40/49联合child0、compile/test0、75/0、无error和无blocker，所以没有单读PASS误接纳。水/火把清理仍Pending，不概括已全清。
- opcode/version/badge只核回执/输出：result571为196可达/0不可达/reasons0，92delta/1unclassified和自测负控保；594为wire255、compat262、10项；635–652及raw147/157为角标42/0+5、0.262.0。未重新审查这些checker内部算法。

## Cecil局部证据的准确含义

水runner128把实际ManagedDirectory/Assembly-CSharp.dll传入；DemonFaceWaterTests304–329通过Cecil只读，raw22五个对应PASS支持：HandleTrigger/HandleBeam各有一个指向HitWithWater的MethodReference；原drunk字段stfld在首个StartCoroutine引用之前的IL文本位置；奖励MoveNext包含0.5f常量及WaitForSeconds引用；GetSingleItemForPlayer/SpawnItem名字各出现一次。

这些不证明完整CFG/所有路径顺序、0.5f与构造参数的关联、真实协程等待0.5秒或运行时恰好生成一次奖励。真实Harmony只跑手写fake，原游戏IL未执行。完整Host收包链、Unity/Steam、离屏协程、随机奖励、实际领取/存档/像素和整体正确性仍未验。不因上述边界重复已结束检查；当前按不实机规则保留缺证，未用WINDOW。
