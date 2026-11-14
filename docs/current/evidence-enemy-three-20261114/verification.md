# #937/#938/#939 当前组合

接受main`96701a6b`（产品f0994aa6/compat280），原PR944/945/946正常祖先融合为`e225b196`，wire255/compat280不改。

## 实现与限定独核

- body沿原sameclip nudge用既有Seek(true)，保PingPong方向；每EnemyState独立>6帧/0.5s水位，Boss和255哨兵/换clip原行为保，不增Playing字段。
- C3清六借用表/队列/scratch/timers，不destroy子物体；ClearEnemies接线使新层同id seq1可接，Toadie允许合法0，0xCE已脱落权杖不抢回。
- GunHand绑定完成后各自outline renderer进各自缓存，稳态分别显隐，不查outline；parent/aim/attack未改。

独立源码hunk核未发现确定新增缺陷，静态不代实测。

## 当前实际检查

四条命令各once outer0、无timeout：full482源/63PNG/18引用编译0/101warning；body4case/9检查0失败；subparts38具名PASS，其中ClearEnemies是STATIC文本关联而非完整换层运行；GunHand191/0，4组合/12Apply/4outlineQuery。独立亲读当前完整stdout/outer及full摘要核完成；内部测试退出字段未逐项保存，不补造，full warning明细自清未冒亲读。

原peer红例仅采用其来源：body5/2FAIL、subparts38/29FAIL、GunHand191/103FAIL，未重跑或改写。普通Loop/PingPong桩、原生factory/render与ClearEnemies边界明确，非实机/像素/Steam/四端验收。

生成C#/EXE读者结束后经路径/重解析/owner/consumer核精确退役，保实际原文/result与当前DLL，未复跑清理后检查。三票原3/3（本轮+0），源码正常合入后按授权行政关，父928不关；正式271不动，未部署/发行/WINDOW。
