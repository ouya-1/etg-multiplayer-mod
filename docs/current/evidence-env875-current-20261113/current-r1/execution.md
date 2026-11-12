# 环境当前应用后执行

候选为整合树 `integ/env875-current-20261113` 的 `7f2c429fd66a4e64aa497cf206a59d0691ee8fa4`，保原PR882祖先；源码/测试/工具与已受检W提交 `e79c1010d926fcd7db544ad306e37da218978475` 的实际Git差异为空。执行前后核对来源为main非编辑者，不冠独立静态核名，不新增哈希门。

固定控制器 `check_env875_current.ps1 -ExpectedCommit 7f2c429fd66a4e64aa497cf206a59d0691ee8fa4 -ExpectedCompatibility 266` 只运行两入口一次。每项准确可执行文件、全部参数、cwd、输出目录、开始时刻及退出码见result.json；原文见raw.json。PowerShell7为用户指定可执行文件，禁profile。

- full：180000ms外限，csc 150秒；实际464源、63PNG、18引用，compiler/outer均0，0错误诊断、100条汇总警告。本次RetainCandidate DLL保在独占TEMP输出；入口报告生成scratch已删、无残留。编译只读游戏程序集作引用，不执行游戏或Unity方法；未逐条审查100警告。
- badge：120000ms外限；compile/test/outer均0，原文42检查/0失败，结果5接线、版本0.266.0。唯一CS0649在wrapper及compile原文重复出现，不双计；入口报告临时切片/exe已清。原文无像素验收。

两records accepted=true，aggregate accepted=true；error/failure为空、child正常退出。暂存11入口不在此重复执行，其限定复用只依据main实际不变的相关Git输入；历史originalRef负控不冒当前main修前。当前1/3（本轮+0），第2/3、完整Session/原生/网络/存档/像素缺证及旧失败保持。未WINDOW、实机、部署或发行。
