# 当前付款入口预核

候选C `87e9f81b1be55ac93fd9648e8d3fa3aed5d930c9`，基线PR825 `5086228f`。原PR631正常merge、产品与四测试同原90b9，由主控Git确认；当前尚未跑该组合。

## 付款条件与旧IL

`verify-rush629-source-precheck`10调查calls/5源码，无shell或写入。付款分支限定confirmed：FoyerBossRush20–37保原发车hook，加付款trigger；plugin/IsClient/IsFoyer/normal/未paid时提示后false，其它true。paid gate48–58、departure106–125不变，不新增账号writer或发车。

旧IL失配confirmed：BossRushPaymentNativeIlTests15–18用Methods.Single，127先取已不存在UpdateFoyerLobby，在当前正常程序集上将抛无匹配InvalidOperationException，达不到137的固定151断言和144summary。137–140若单独求值，当前Protocol659–660的wire255不等151，必失败；没有实际执行，不写为实测FAIL。

## 可见提示缺口独立复核

前核提出raw缺口后，`verify-rush629-visible-claim`再独立反驳，5调查calls/3源码，confirmed仅该字符串没有当前源码UI出口：

- FoyerBossRush24–37只SetFoyerLobbyCollapsed(false)、NoteLobbyEvent然后拒原付款。
- FoyerLobby168–174只维护最多三项列表并LogBoth；909–912仅赋collapsed。
- 全src完整名称检索：foyerLobbyEvents仅声明25/清空133/裁剪171/写入172，foyerLobbyEventLines仅声明24；UpdateFoyerLobby无匹配。
- Mod1611–1616的LogBoth只有ProfileLog/Log.LogInfo/fileLog.WriteLine，没有UI调用。

一次上下文检索截断，第二核未取得861–869具体Hide门原文，不背书该附加行号断言；不影响无文本读取者的限定结论。未审旧fixture或设计补丁，实机可见性仍未验。候选身份来自主控交接，不是verifier自行Git。

主控修正范围：只接已有原生ShowInfoBox，保付款条件/free与3/发车/账户规则，维护模型/IL的当前出口和版本期待。不恢复已退役大厅UI，不加writer/guard/节流。修后必须冻结实际候选并独立检查；N1/N2、原r1/r2失败和IL两UNVERIFIABLE保持，未WINDOW。
