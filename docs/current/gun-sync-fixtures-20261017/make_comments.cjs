const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const cp = require('node:child_process');

const root = path.resolve(__dirname, '../../..');
const read = file => JSON.parse(fs.readFileSync(path.join(root, file), 'utf8').replace(/^\uFEFF/, ''));
const sha = value => crypto.createHash('sha256').update(value).digest('hex');
const plans = read('docs/current/gun-sync-fixtures-20261017/plans/plan-spec.json');
const catalog = read('tests/gun-sync/cases.json');
const delivery = read('docs/current/gun-sync-fixtures-20261017/delivery.json');
const old = read('docs/current/gun-sync-discovery-20261017/publish-receipt.json');
const head = cp.execFileSync('git', ['rev-parse', 'HEAD'], {cwd: root, encoding: 'utf8'}).trim();
const origin = cp.execFileSync('git', ['rev-parse', 'origin/main'], {cwd: root, encoding: 'utf8'}).trim();
const sourceDrift = cp.execFileSync('git', ['diff', '--name-only', plans.discoveryProductBaseline, '--', 'src'],
  {cwd: root, encoding: 'utf8'}).trim();
if (sourceDrift) throw Error('Product changed since source review: ' + sourceDrift);
if (plans.issues.length !== 21 || catalog.cases.length !== 41) throw Error('Case or issue denominator changed.');
for (const identity of delivery.sourceIdentities) {
  if (sha(fs.readFileSync(path.join(root, identity.path))) !== identity.sha256.toLowerCase())
    throw Error('Fixture changed since independent verification: ' + identity.path);
}
const byCase = new Map(catalog.cases.map(c => [c.id, c]));
const byOld = new Map(old.issues.map(i => [i.number, i]));
const byProfile = new Map(plans.common.proposedProductIntegration.map(p => [p.key, p]));
const tick = text => '`' + text + '`';
const bullets = items => (items || []).map(x => '- ' + x).join('\n');
const sourceIds = new Map();
const comments = plans.issues.map(issue => {
  if (byOld.get(issue.number)?.key !== issue.key) throw Error('Issue key mismatch.');
  for (const ref of issue.sourceRefs) {
    const absolute = path.join(root, ref.path);
    if (!fs.existsSync(absolute)) throw Error('Referenced source missing: ' + ref.path);
    const content = fs.readFileSync(absolute);
    if (ref.line < 1 || ref.line > content.toString('utf8').split('\n').length) throw Error('Reference outside source.');
    sourceIds.set(ref.path, {path: ref.path, sha256: sha(content)});
  }
  const cases = issue.caseIds.map(id => {
    const c = byCase.get(id);
    if (!c || c.issue !== issue.number) throw Error('Missing executable case binding: ' + id);
    const design = issue.fixtures.find(f => f.caseId === id);
    if (!design) throw Error('Missing case-level plan: ' + id);
    return {c, design};
  });
  const first = cases[0].c;
  const firstBinding = first.variantBindings.find(b => b.gunId === first.gunIds[0] && b.variant === 'default')
    || first.variantBindings[0];
  if (!firstBinding) throw Error('No runnable example binding: ' + first.id);
  const firstOwner = first.ownerRoles[0];
  const selection = `-CaseId ${first.id} -GunId ${firstBinding.gunId} -Variant ${firstBinding.variant} -Owner ${firstOwner}`;
  const sharedChanges = (issue.integrationProfiles || []).flatMap(key => {
    const profile = byProfile.get(key);
    if (!profile) throw Error('Missing shared integration profile: ' + key);
    return profile.files.filter(file => !issue.changes.some(change => change.path === file.path))
      .map(file => ({...file, when: profile.when}));
  });
  const commands = [
    '& \'<PS7>\' -NoProfile -File tests/test_gun_sync_fixture.ps1',
    `& '<PS7>' -NoProfile -File tests/run_gun_sync_fixture.ps1 ${selection} -ValidateOnly`,
    '& \'<PS7>\' -NoProfile -File tools/build_review_candidate.ps1 -RetainCandidate',
    `& '<PS7>' -NoProfile -File tests/run_gun_sync_fixture.ps1 ${selection} -Observation Functional -CandidateManifest '<上一步result.json>' -LaunchGame`,
    "& '<PS7>' -NoProfile -File tests/analyze_gun_sync_fixture.ps1 -RunDirectory '<本次build目录>'"
  ];
  const current = delivery.caseResults?.filter(c => issue.caseIds.includes(c.caseId))
    || cases.map(({c}) => ({caseId: c.id, status: delivery.fixtureStatus || 'NOT_RUN',
      detail: '具名动作已纳入本次编译；原生样本0。当前驱动限制逐项见上，不因入口存在判通过。'}));
  const body = `<!-- gun-fixture-plan-v1:${issue.number} -->
# 文件级明细方案与夹具接续

本评论是本票当前执行方案，补充原发现记录；**不改原关闭条件，不把其他票关闭设为本票前置**。本轮仅交付测试与文档，未修产品、未提交/推送。文件是本机未提交内容，不伪造已存在的远端文件链接。

核对时 HEAD=${tick(head)}，origin/main=${tick(origin)}；产品相对发现基线 ${tick(plans.discoveryProductBaseline)} 的 src 无差异。当前交付状态：${delivery.status}。${delivery.verificationSummary}

## 执行顺序与依赖

枪械批内建议第 **${issue.order}** 项；此顺序不取代 #23 弹幕主线优先级。原生同时只跑一票，先基线取样，再按真实失败改产品，独立复测，最后结算本票。

批内顺序：${plans.common.executionOrder.map(number => '#' + number).join(' → ')}。这里的前后关系用于共享文件协调，不是跨票关闭门槛。

${bullets(issue.prerequisites)}

共享 ${tick('EtgMultiplayerWeapons.cs')}、${tick('EtgMultiplayerPlayerShots.cs')}、音频与同伴通道按批内次序串行改动；不同票的独立动作/资源数据可以并行。已有失败记录不抹掉，也不靠继续增加关闭条件拖延基本能力。

## 哪些文件改什么

| 文件 | 改动明细 | 执行条件 |
|---|---|---|
${issue.changes.map(c => `| ${tick(c.path)} | ${c.action.replace(/\|/g, '/')} | ${c.when} |`).join('\n')}

${sharedChanges.length ? `本票若首次启用上述共享适配，还涉及下列接线；若接口已由前票交付，只作本票必要复用/回归，不重复实现，也不要求前票关闭。

| 共享接线文件 | 改动明细 | 执行条件 |
|---|---|---|
${sharedChanges.map(c => `| ${tick(c.path)} | ${c.action.replace(/\|/g, '/')} | ${c.when} |`).join('\n')}
` : ''}
上述“本轮夹具”与“后续产品修复”分开：前者当前实现/验证边界见下；后者仍是方案，不是已修。U项先复现或证明现有实现正确，不能仅因缺专用字段就改协议；G项修接线或用原生证据反证静态判断。

## 可独立选择的用例

${cases.map(({c, design}) => `### ${tick(c.id)}

- 枪 ID：${c.gunIds.map(tick).join('、')}。
- 已声明变体：${c.variants.map(tick).join('、')}；用 ${tick('-Variant')} 单选，不将普通开枪替代特殊控制器分支。
- 输入：${design.input}
- 期望：${design.expect}
- 当前驱动边界：${(c.limitations || []).join('；') || '真实原生动作驱动已落盘；原生样本与人工验收见本评论结果，不因存在入口判通过。'}
- 人工/补充核验：${(c.manualReview || []).join('；') || '按原票枪侧判据核对真实画面、挂点、事件和退休；私有HUD/镜头不要求全员复制。'}`).join('\n\n')}

## 怎么执行和验证

PS7=${tick('C:\\Users\\17559\\.cache\\codex-runtimes\\codex-primary-runtime\\dependencies\\native\\powershell\\pwsh.exe')}，下例 ${tick('<PS7>')} 替换为这个已核路径。示例只展示本票第一个选择；按清单 ${tick('variantBindings')} 的实际枪/变体组合独立出结果，不能把上表两个集合做全组合。玩家枪将 ${tick('-Owner A')} 改为 ${tick('-Owner B')} 轮换射手；敌方枪仅 A 产生，B 观察，不给客机敌方权威。

\`\`\`powershell
${commands.join('\n')}
\`\`\`

${tick('-CompileOnly')} 仅编译夹具；${tick('-ValidateOnly')} 仅准入；二者均不启动游戏。原生使用当前源码绑定的候选回执，不接受任意DLL或改正式插件。性能另跑相同输入的 ${tick('-Observation Timing')}，Functional详细观测的开销不当纯性能；两次都记录操作数、实际负载、窗口及 p50/p95/p99/max。

${bullets(issue.verification.map(v => `${v.layer}${v.entry ? '，入口 ' + tick(v.entry) : ''}：${v.criterion}`))}

旧 ${tick('tests/run_real_play_probe.ps1')} 未改，没有 ${tick('-GunCase')}；不能把这批用例塞进其硬编码弹幕选择器。现有测试入口只作已核对的兼容回归，不因本票重开其范围。

## 结果如何处置

${bullets(issue.disposition)}

- ${tick('FIXTURE_ERROR')}、缺端、身份不一致、输入没有触发、观测溢出和缺包对齐先处理夹具/证据，不能报产品失败或通过。
- ${tick('OBSERVED_PARTIAL')} 的未覆盖逐项保留；${tick('OBSERVED_REVIEW_REQUIRED')} / ${tick('READY_FOR_CASE_REVIEW')} 只表示可开始本票审查，${tick('productAcceptance/closeEligible')} 仍为 false。
- Wwise API调用/playingId不能代替听感，VFX池调用不能代替实际画面；接收端没有的字段是 NA，不用零值冒充观测。只在原票全部关闭条件满足后关闭；否则保留 open 并标清剩余分支。
- 每轮立即清理独立 build 输出中的运行副本/编译缓存，留下具名结果、输入身份、活跃失败最小证据；按 ${tick('cleanup.json')} 写范围、前后字节和残留用途。受进程/策略限制记 BLOCKED；${tick('local/')} 只走原有清理工具，不删正式插件、游戏资源、存档/配置。

## 当前实测与未覆盖

${delivery.verificationSummary}

${current.length ? bullets(current.map(r => `${tick(r.caseId)}：${r.status}；${r.detail}`)) : '本票没有本轮原生通过样本；只交付具名驱动、选择器和验证入口，不关闭本票。'}

${delivery.cleanupSummary}

## 已核源码与边界

${bullets(issue.sourceRefs.map(r => `${tick(r.path + ':' + r.line)}：${r.fact}`))}

${bullets(issue.boundaries)}
`;
  if (body.length > 64000) throw Error('Comment exceeds server body bound: #' + issue.number);
  return {number: issue.number, key: issue.key, order: issue.order,
    originalBodySha256: byOld.get(issue.number).bodySha256, body, sha256: sha(body)};
});
const result = {schema: 1, planId: 'gun-fixture-plan-v1', head, origin, productBaseline: plans.discoveryProductBaseline,
  nativeAcceptance: false, sourceIdentities: [...sourceIds.values()], comments};
fs.writeFileSync(path.join(__dirname, 'comment-plans.json'), JSON.stringify(result, null, 2) + '\n');
console.log(JSON.stringify({comments: comments.length, caseIds: catalog.cases.length,
  path: 'docs/current/gun-sync-fixtures-20261017/comment-plans.json',
  sha256: sha(fs.readFileSync(path.join(__dirname, 'comment-plans.json')))}));
