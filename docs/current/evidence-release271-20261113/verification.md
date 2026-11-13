# v0.271.0 发行限定核验

候选源码为accepted4da3863c，累计从v0.151.0@a6b41111开始。用户要求暂停后续合并，发布full.zip并写完整累计修复；本版没有包含待合PR530。main非编辑者使用指定PS7 NoProfile私有发行编译，466源/63资源/18引用、compiler0/0diag100warnings摘要，产物未部署。

## 已执行的包检查

首轮local-check：73项成立/2失败，两失败均为双包CHANGELOG换行保真：源稿CRLF230，packager默认文本读取归一化为LF。内容归一化一致是main诊断，不把首轮失败改写通过。修打包读取为newline=''保留原文本后，另生成r2双包；local-check-r2为75项/0失败。上传草稿的插件asset22、full.zip asset23后下载实际附件，download-check为75项/0失败。

仅检查压缩流、审核布局、版本0.271.0/wire255/compat271、63嵌入资源、运行库元数据、原桥ABI/build stamp、安装/回滚/已知边界与完整累计说明。插件根DLL，整包12core/loader/bridge/许可沿上一actualRelease6asset21；没有游戏程序集、个人存档/配置或新增hash清单。检查不是native/install/Steam/持久化或wholeproduct通过。

## 独立限定静态核验

说明scope亲读五文档，确认版本/全端兼容、主要主题、PR715二十名单及103条平台PR合入索引、#332/#620/#860失败与未验口径。main实际git show核08ca6e18/6341c09c为双parent后，独立核验者更正：原稿“所有first-parent”因漏两项为refuted；新句“覆盖103条平台PR合入和列出的专题合入”仅文案子claim confirmed。正文已补两同步合入，不把同步当功能；补列落盘由main核验，核验者未重读修订全文，也未新增调查。原整体unverifiable保，源码/native全面正确与独立Git现场未核。

包scope5Read/5文件，限定confirmed打包/检查脚本、r1失败/r2记录、编译与非原生边界；未直接打开ZIP，实际source/runtime/执行版本binding、CRLF诊断与native ABI运行独立缺证保。main已实际从release6asset21下载、各流只读，再执行固定compile/pack/check及草稿上传下载，来源为main命令而非核验者。原脚本不新增hash/身份门，缺证不充通过。

说明补两同步索引后另生成r3双包，local-check-r3为75/0。仅替换本轮未发布草稿旧asset22/23为新asset24/25，回下载实际新附件后download-check-r3为75/0；原r2已结束记录不改写。正文已按最终稿发布为Release7，tag绑定4da3863c；main回读draft=false/prerelease=true及asset24/25，source4da不变，没有新产品候选/合并。
