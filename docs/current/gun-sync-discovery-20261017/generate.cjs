// Documentation generator only. Does not load the game or modify product/tests.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const cp = require('node:child_process');
const dir = __dirname;
const root = path.resolve(dir, '../../..');
const read = name => JSON.parse(fs.readFileSync(path.join(dir, name), 'utf8'));
const write = (name, value) => fs.writeFileSync(path.join(dir, name),
  typeof value === 'string' ? value : JSON.stringify(value, null, 2) + '\n', 'utf8');
const hash = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const unique = values => [...new Set(values)];
const esc = value => String(value ?? '').replaceAll('|', '\\|').replaceAll('\n', ' ');
const spec = read('audit-spec.json');
const cardsPath = path.join(dir, '../gun-discovery-20261016-resources.json');
const rawCards = fs.readFileSync(cardsPath);
const cards = JSON.parse(rawCards).cards.sort((a, b) => a.id - b.id);
const vr = read('resource-verification.json');
const vs = read('variant-sources.json');
for (const collection of vs.collections) {
  let value = 2166136261 >>> 0;
  for (const character of collection.spriteCollectionName || '')
    value = Math.imul((value ^ character.charCodeAt(0)) >>> 0, 16777619) >>> 0;
  value = Math.imul((value ^ collection.definitionCount) >>> 0, 16777619) >>> 0;
  collection.wireHash = (value ^ (value >>> 16)) & 65535;
}
const before = read('issues-before.json').issues;
const receipt = fs.existsSync(path.join(dir, 'publish-receipt.json')) ? read('publish-receipt.json') : null;
const published = new Map((receipt?.issues || []).map(x => [x.key, x.number]));
const byId = new Map(cards.map(g => [g.id, g]));
const verified = new Map(vr.guns.map(g => [g.id, g]));
const reviews = new Map(spec.controllerReviews.map(r => [r.type, r]));
const issues = new Map(spec.issues.map(i => [i.key, i]));
const url = 'http://192.168.5.4:51873/admin/etg-multiplayer-mod';
const head = cp.execFileSync('git', ['rev-parse', 'HEAD'], { cwd: root, encoding: 'utf8' }).trim();
const origin = cp.execFileSync('git', ['rev-parse', 'origin/main'], { cwd: root, encoding: 'utf8' }).trim();
const changed = cp.execFileSync('git', ['diff', '--name-only', spec.baseline, 'HEAD', '--', 'src'],
  { cwd: root, encoding: 'utf8' }).trim();
if (changed) throw Error('Product source changed; do not silently reuse the discovery baseline: ' + changed);
if (cards.length !== 379 || new Set(cards.map(g => g.id)).size !== 379) throw Error('Gun denominator changed');
if (hash(rawCards) !== vr.sourceSnapshotSha256.toLowerCase()) throw Error('Resource input identity changed');
const ticket = key => published.has(key) ? `#${published.get(key)}` : `待建:${key}`;
const gunName = id => `${id} ${byId.get(id)?.resourceName || '未绑定'}`;
const has = (g, type) => g.controllers.some(c => c.type === type);
const liveModules = g => {
  const raw = g.modules.filter(m => m.source.startsWith('rawVolley.'));
  return raw.length ? raw : g.modules.filter(m => m.source === 'singleModule');
};
const moduleSummary = m => {
  const d = m.data || m;
  return {
    source: m.source, shootStyle: d.shootStyle, sequenceStyle: d.sequenceStyle,
    projectileCount: d.projectileCount ?? d.projectiles?.length ?? 0,
    chargeLevels: d.chargeLevels || (d.chargeProjectiles || []).map((c, index) => ({
      index, time: c.ChargeTime, usedProperties: c.UsedProperties,
      ammoCost: c.AmmoCost, lightIntensity: c.LightIntensity,
      overrideShootAnimation: c.OverrideShootAnimation,
      additionalWwiseEvent: c.AdditionalWwiseEvent
    })),
    clip: d.clip ?? d.numberOfShotsInClip, ammoCost: d.ammoCost,
    cooldown: d.cooldown ?? d.cooldownTime, burstCount: d.burstCount ?? d.burstShotCount,
    orderedGroupCounts: d.orderedGroupCounts || []
  };
};
const containsRef = (g, expression) => g.refs.some(r => expression.test(r.field));
const charged = g => g.modules.some(m => m.data.shootStyle === 3);
const beam = g => g.modules.some(m => m.data.shootStyle === 2);
const light = g => containsRef(g, /^\$\.light$/);
const casing = g => containsRef(g, /^\$\.(shellCasing|clipObject)$/);
const boundFx = g => containsRef(g, /Effects|VfxPool/);
const materialEvents = g => verified.get(g.id).animations.some(a =>
  a.events.some(e => Object.keys(e).some(k => /Emissive|Material|Outline/.test(k))));
const instant = g => g.modules.some(m => m.projectiles.some(p =>
  p.components.some(c => /InstantlyDamageAllProjectile|InstantDamageOneEnemyProjectile/.test(c))));
const crossAtlasBases = new Set([8, 33, 38, 42, 175, 340, 380]);
const predicate = {
  cycle: g => g.modules.some(m => [0, 1, 4].includes(m.data.shootStyle)) || g.data.IsTrickGun,
  pose: g => g.data.preventRotation || g.data.LockedHorizontalOnCharge ||
    g.data.DisablesRendererOnCooldown || g.data.overrideOutOfAmmoHandedness ||
    g.data.gunHandedness >= 3 || g.data.additionalHandState > 0 ||
    has(g, 'ExoticSynergyProcessor') || has(g, 'OnGunDamagedModifier'),
  vfx: g => boundFx(g) || materialEvents(g),
  casing, light: g => light(g) || g.data.doesScreenShake,
  audio: () => true, charge: charged, beam, melee: g => !!g.data.IsHeroSword,
  atlas: g => crossAtlasBases.has(g.id), dual: g => has(g, 'DualWieldSynergyProcessor'),
  hover: g => has(g, 'HoveringGunSynergyProcessor'),
  children: g => ['GunIdleVFX', 'GunParticleSystemController', 'GunderfuryController'].some(t => has(g, t)),
  'reload-scene': g => ['SpawnObjectOnReloadPressed', 'ShovelGunModifier', 'AuraOnReloadModifier',
    'StealthOnReloadPressed'].some(t => has(g, t)) || containsRef(g, /^\$\.ObjectToInstantiateOnReload$/),
  'life-orb': g => has(g, 'LifeOrbGunModifier'), 'big-shotgun': g => has(g, 'BigShotgunController'),
  punchout: g => has(g, 'PunchoutGunController'), predator: g => has(g, 'PredatorGunController'),
  talking: g => has(g, 'TalkingGunModifier'), mimic: g => has(g, 'MimicGunController'),
  'enemy-gun': g => vs.enemyGunOwners.some(e => e.gunId === g.id)
};
const defs = {};
function definition(id, status, reason, channels = [], issueKeys = [], existingIssues = []) {
  defs[id] = { status, reason, channels, issueKeys, existingIssues };
  return id;
}
definition('A_W', 'A', '已有当前枪身份、实时sprite、根偏移/瞄点角和phase/operation；本轮无原生样本。', ['W']);
definition('A_I', 'A', '已有装备ammo/clip/extra/胶带以及恢复通道；不等于全部运行中控制器状态已验。', ['I'], [], [22, 7]);
definition('A_UI', 'A', '拥有者本机原生HUD及已有枪图回退；不要求观察者复制射手私有HUD。', ['I', 'UI']);
definition('U_ROUTE', 'U', '来源字段/入口已列；合法获得、解锁与联机原生结果仍未证实。只引用原有事务合同，不扩充旧票关闭条件。', ['ROUTE', 'I'], [], [10, 22]);
definition('U_SCREEN', 'U', 'Gun直接震屏/持续震动已绑定；需先核射手本机与共享作用域，不包含弹体命中闪屏。', ['L'], ['light']);
definition('U_ANIM_MATERIAL', 'U', '动画事件记录含材质/发光参数，但提取数据没有完整保留其启用门；非零默认值不能当作已触发材质事件。', ['V', 'W'], ['vfx']);
definition('N_CHARGE', 'N', 'N/A：本行当前模块不是Charged；alternate/协同新模块另有独立行。');
definition('N_FX', 'N', 'N/A：本行Gun及当前模块未绑定此阶段的独立枪VFX；枪根sprite另列，控制器添加的效果另行覆盖。');
definition('N_DEBRIS', 'N', 'N/A：此阶段未绑定非零抛壳/弹夹或枪材质事件；发射后弹体材质不在此格。');
definition('N_LIGHT', 'N', 'N/A：此阶段未绑定Gun.light或枪直接屏幕效果；弹体命中产生的光/闪屏归弹幕。');
definition('N_SOUND', 'N', 'N/A：本阶段未定位独立Gun音频事件；普通枪没有已证实的专属BGM切曲。');
definition('N_SCOPE', 'N', 'N/A：本触发分叉不作用于此阶段/层；完整基础枪行仍保留，不代表该枪没有此能力。');
definition('M_PROJECTILE', 'M', 'Gun/ProjectileModule生成交接点已记录；生成之后的飞行、碰撞、图案、拖尾和命中特效并入弹幕票。', ['P'], [], [23]);
definition('M_ENEMY', 'M', '身体、枪/手栈及挂点并入已有Boss/小怪票；本轮不改其正文。', ['ENEMY'], [], spec.sources.ENEMY.existingIssues);
definition('U_FORM', 'U', '原生形态/控制器输入已绑定，W/I有相关表示；阈值、私有状态或合法获得未原生证实。#22仅引用已存在的序列化合同。', ['W', 'I', 'FORM'], [], [22]);
definition('U_RECHARGE', 'U', '0x5F已有ApplyActiveCooldownDamage；实际回充/HUD未取原生样本，不能报没有通道。', ['DAMAGE', 'UI'], [], [13, 22]);
for (const i of spec.issues) {
  definition(`T_${i.key}`, i.classification, i.finding, i.sources, [i.key]);
}
function clean(value, field = '$') {
  if (value === null || typeof value !== 'object') return value;
  if (Object.hasOwn(value, 'm_PathID')) return { resourceReferenceField: field };
  if (Array.isArray(value)) return value.map((v, i) => clean(v, `${field}[${i}]`));
  return Object.fromEntries(Object.entries(value).filter(([k]) => !k.startsWith('m_'))
    .map(([k, v]) => [k, clean(v, `${field}.${k}`)]));
}
function matrixFor(g, modules = liveModules(g).map(moduleSummary)) {
  const isCharge = modules.some(m => m.shootStyle === 3);
  const isBeam = modules.some(m => m.shootStyle === 2);
  const matrix = spec.stages.map(() => ['A_W', 'A_W', 'N_FX', 'N_DEBRIS', 'N_LIGHT', 'A_UI', 'N_SOUND']);
  matrix[0][5] = 'U_ROUTE';
  for (const stage of [0, 2, 4, 6]) matrix[stage][6] = 'T_audio';
  matrix[5][5] = g.data.UsesRechargeLikeActiveItem ? 'U_RECHARGE' : 'A_I';
  matrix[6][5] = 'U_FORM';
  for (const s of [2, 4, 5]) if (!isCharge && !isBeam) matrix[s][0] = 'T_cycle';
  if (predicate.pose(g)) for (let s = 0; s < 7; s++) matrix[s][1] = 'T_pose';
  const fxFields = [
    [], [], /muzzleFlashEffects|finalMuzzleFlashEffects|CriticalMuzzleFlashEffects/,
    /chargeProjectiles.*(VfxPool|OverrideMuzzleFlashVfxPool)/,
    /reloadEffects|emptyReloadEffects|activeReload(Success|Failed)Effects/,
    [], []
  ];
  for (let s = 0; s < 7; s++) {
    if (fxFields[s] instanceof RegExp && containsRef(g, fxFields[s]))
      matrix[s][2] = s === 3 ? 'T_charge' : isBeam && s === 2 ? 'T_beam' : 'T_vfx';
    if (light(g) && [0, 1, 2, 3, 5, 6].includes(s)) matrix[s][4] = 'T_light';
  }
  if (g.data.doesScreenShake) matrix[2][4] = light(g) ? 'T_light' : 'U_SCREEN';
  if (containsRef(g, /^\$\.shellCasing$/) && g.data.shellsToLaunchOnFire > 0) matrix[2][3] = 'T_casing';
  if ((containsRef(g, /^\$\.shellCasing$/) && g.data.shellsToLaunchOnReload > 0) ||
      (containsRef(g, /^\$\.clipObject$/) && g.data.clipsToLaunchOnReload > 0)) matrix[4][3] = 'T_casing';
  for (const a of verified.get(g.id).animations) {
    const stage = /reload/i.test(a.name) ? 4 : /charge/i.test(a.name) ? 3 : /fire|shoot/i.test(a.name) ? 2 : 1;
    if (a.events.some(e => e.eventAudio)) matrix[stage][6] = 'T_audio';
    if (a.events.some(e => Object.keys(e).some(k => /Emissive|Material|Outline/.test(k)))) matrix[stage][3] = 'U_ANIM_MATERIAL';
  }
  if (isBeam) for (const s of [2, 5, 6]) {
    matrix[s][0] = 'A_W';
    matrix[s][2] = g.data.usesContinuousMuzzleFlash || boundFx(g) ? 'T_beam' : 'N_FX';
    matrix[s][6] = 'T_beam';
  }
  if (isCharge) {
    matrix[3][0] = 'A_W';
    matrix[3][6] = 'T_charge';
    matrix[3][5] = 'A_UI';
    matrix[6][6] = 'T_charge';
  } else matrix[3] = Array(7).fill('N_CHARGE');
  if (g.data.IsHeroSword) for (const s of [2, 5]) {
    matrix[s][0] = 'T_melee';
    matrix[s][1] = 'T_melee';
  }
  if (g.data.DisablesRendererOnCooldown) matrix[5][0] = 'T_pose';
  if (containsRef(g, /^\$\.ObjectToInstantiateOnReload$/)) matrix[4][2] = 'T_reload-scene';
  return matrix;
}
function controllerMatrix(g, controller, base) {
  const review = reviews.get(controller.type);
  if (!review) throw Error('Unreviewed bound controller: ' + controller.type);
  const m = base.map(row => [...row]);
  let d = 'C_' + controller.type;
  if (!defs[d]) definition(d, review.status, review.note, ['W', 'I', 'P'],
    controller.type === 'TransformGunSynergyProcessor' ? [] : review.issues || [],
    review.existingIssues || []);
  if (controller.type === 'TransformGunSynergyProcessor') {
    const from = collectionFor(g.id), to = collectionFor(controller.data.SynergyGunId);
    if (from.length === 1 && to.length === 1 && from[0].wireHash !== to[0].wireHash) d = 'T_atlas';
  }
  for (const s of review.stages) for (const l of review.layers) {
    if (m[s][l] === 'N_CHARGE' && !/Charge|Punchout/.test(controller.type)) continue;
    m[s][l] = d;
  }
  return m;
}
function relevantTickets(matrix) {
  return unique(matrix.flat().flatMap(d => defs[d].issueKeys));
}
const rows = [];
const formEdges = [];
const routeRows = [];
const collectionByIdentity = new Map(vs.collections.map(c => [c.identity, c]));
const collectionFor = id => {
  const v = verified.get(id);
  return v?.collections.map(c => collectionByIdentity.get(c.identity)).filter(Boolean) || [];
};
function edge(g, c, field, target, kind, detail) {
  if (!Number.isInteger(target) || target < 0) return;
  if (!byId.has(target)) throw Error(`Unknown form target: ${g.id}/${c.type}/${field}/${target}`);
  const from = collectionFor(g.id), to = collectionFor(target);
  const preservesId = ['synergy-transform', 'forme', 'ammo-transform', 'armor', 'floor', 'level', 'evolver'].includes(kind);
  formEdges.push({
    key: `${g.id}/${c.identity}/${field}`, sourceGunId: g.id, controller: c.type,
    controllerIdentity: c.identity, field, targetGunId: target, kind, detail: clean(detail),
    sourceCollections: from, targetCollections: to, preservesId,
    descriptorGap: kind === 'synergy-transform' && g.id !== target &&
      from.length === 1 && to.length === 1 && from[0].wireHash !== to[0].wireHash,
    status: 'U', nativeSamples: 0
  });
}
function formBindings(g, c) {
  const d = c.data;
  switch (c.type) {
    case 'TransformGunSynergyProcessor':
      edge(g, c, 'NonSynergyGunId', d.NonSynergyGunId, 'synergy-transform', d.SynergyToCheck);
      edge(g, c, 'SynergyGunId', d.SynergyGunId, 'synergy-transform', d.SynergyToCheck); break;
    case 'GunFormeSynergyProcessor':
      d.Formes.forEach((v, i) => edge(g, c, `Formes[${i}].FormeID`, v.FormeID, 'forme', v)); break;
    case 'GunMergeSynergyProcessor':
      edge(g, c, 'MergeGunID', d.MergeGunID, 'new-id-merge', { requiredOtherGun: d.OtherGunID }); break;
    case 'TransformingGunModifier':
      d.AmmoThresholdTransformations.forEach((v, i) =>
        edge(g, c, `AmmoThresholdTransformations[${i}].TargetGunID`, v.TargetGunID, 'ammo-transform', v)); break;
    case 'ArmoredGunModifier':
      for (const k of ['ArmoredId', 'UnarmoredId']) edge(g, c, k, d[k], 'armor', null); break;
    case 'ChamberGunProcessor':
      for (const [k, v] of Object.entries(d)) if (k.endsWith('GunID')) edge(g, c, k, v, 'floor', d.RefillsOnFloorChange); break;
    case 'GunderfuryController':
      d.tiers.forEach((v, i) => edge(g, c, `tiers[${i}].GunID`, v.GunID, 'level', v)); break;
    case 'EvolverGunController':
      for (const [k, v] of Object.entries(d)) if (/^Form\d+ID$/.test(k)) edge(g, c, k, v, 'evolver', d.TypesPerForm); break;
    case 'ReloadSwitchSynergyProcessor':
      edge(g, c, 'PartnerGunID', d.PartnerGunID, 'inventory-switch', d.RequiredSynergy); break;
    case 'DualWieldSynergyProcessor':
      edge(g, c, 'PartnerGunID', d.PartnerGunID, 'dual-wield-partner', d.SynergyToCheck); break;
    case 'HoveringGunSynergyProcessor':
      if (d.UsesMultipleGuns) d.TargetGunIDs.forEach((id, i) => edge(g, c, `TargetGunIDs[${i}]`, id, 'hover-spawn', d.RequiredSynergy));
      else edge(g, c, 'TargetGunID', d.TargetGunID, 'hover-spawn', d.RequiredSynergy);
  }
}
const typeRules = [
  ['semi', '普通弹匣：单发/半自动', g => liveModules(g).some(m => m.data.shootStyle === 0)],
  ['auto', '普通弹匣：全自动', g => liveModules(g).some(m => m.data.shootStyle === 1)],
  ['burst', '普通弹匣：爆发', g => liveModules(g).some(m => m.data.shootStyle === 4)],
  ['multi', '多模块/霰弹：逐模块发射入口', g => liveModules(g).length > 1],
  ['sequence', '有序弹体/模块序列', g => liveModules(g).some(m => m.data.sequenceStyle === 1 && m.data.projectiles.length > 1)],
  ['charge', '蓄力与分档', charged], ['beam', '持续光束开关', beam],
  ['melee', '近战/挥击', g => !!g.data.IsHeroSword],
  ['scene', '放置/召唤/改场景的枪侧触发', g => predicate['reload-scene'](g) || predicate.hover(g)],
  ['instant', '瞬时攻击的枪侧入口', instant],
  ['deplete', '一次性/用坏/耗尽变形', g => ['SpawnItemOnGunDepletion', 'OnGunDamagedModifier',
    'TransformingGunModifier', 'MimicGunController'].some(t => has(g, t))],
  ['synergy', '协同换形态/胶水合并/双持', g => ['TransformGunSynergyProcessor', 'GunFormeSynergyProcessor',
    'GunMergeSynergyProcessor', 'DualWieldSynergyProcessor'].some(t => has(g, t))],
  ['progression', '楼层/等级/类型计数换枪', g => ['ChamberGunProcessor', 'GunderfuryController',
    'EvolverGunController'].some(t => has(g, t))]
];
for (const g of cards) {
  const base = matrixFor(g);
  const v = verified.get(g.id);
  const playerSources = vs.players.flatMap(p => ['startingGunIds', 'startingAlternateGunIds', 'finalFightGunIds']
    .filter(field => p[field]?.includes(g.id)).map(field => ({ identity: p.identity, name: p.name, field })));
  const lootSources = vr.lootReferences.filter(l => l.gunId === g.id);
  const facts = {
    quality: g.data.quality, infiniteAmmo: g.data.LocalInfiniteAmmo,
    ammo: g.data.ammo, maxAmmo: g.data.maxAmmo, reloadTime: g.data.reloadTime,
    canBeDropped: g.data.CanBeDropped, preventStartingDrop: g.data.PreventStartingOwnerFromDropping,
    preventSave: g.data.PreventSaveSerialization, trick: g.data.IsTrickGun, heroSword: g.data.IsHeroSword,
    handedness: g.data.gunHandedness, additionalHandState: g.data.additionalHandState,
    preventRotation: g.data.preventRotation, lockedHorizontalOnCharge: g.data.LockedHorizontalOnCharge,
    disablesRendererOnCooldown: g.data.DisablesRendererOnCooldown,
    usesRechargeLikeActiveItem: g.data.UsesRechargeLikeActiveItem,
    requiresFundsToShoot: g.data.RequiresFundsToShoot, gunSwitchGroup: g.data.gunSwitchGroup,
    audioLoop: g.data.isAudioLoop, audioDuck: g.data.lowersAudioWhileFiring,
    shellsOnFire: g.data.shellsToLaunchOnFire, fireShellFrameDelay: g.data.shellCasingOnFireFrameDelay,
    shellsOnReload: g.data.shellsToLaunchOnReload, reloadShellFrame: g.data.reloadShellLaunchFrame,
    clipsOnReload: g.data.clipsToLaunchOnReload, reloadClipFrame: g.data.reloadClipLaunchFrame,
    lightIntensity: g.data.baseLightIntensity, doesScreenShake: g.data.doesScreenShake
  };
  const rootRow = {
    key: `gun:${g.id}`, kind: 'gun', gunId: g.id, name: g.resourceName, identity: g.identity,
    resourcePointer: `../gun-discovery-20261016-resources.json#/cards/${cards.indexOf(g)}`,
    types: typeRules.filter(([, , test]) => test(g)).map(([id]) => id),
    modules: liveModules(g).map(moduleSummary), facts,
    resources: g.refs, anchors: g.hierarchy.filter(h => h.type === 'Transform'),
    animations: v.animations.map(a => ({ name: a.name, library: a.library, fps: a.fps,
      frames: a.frames, events: a.events })), unresolvedAnimationNames: v.unresolvedAnimationNames,
    playerSources, lootSources, enemySources: vs.enemyGunOwners.filter(e => e.gunId === g.id),
    routeStatus: playerSources.length || lootSources.length ? '静态来源已绑定；未原生获得' : '合法获取未证实；不因负quality删除',
    bgm: 'N/A：未找到枪专属BGM切曲；音量duck另列。',
    matrix: base, controllerRows: [], branchRows: [], nativeSamples: 0
  };
  rows.push(rootRow);
  g.controllers.forEach((c, index) => {
    const review = reviews.get(c.type);
    const key = `gun:${g.id}/controller:${index}:${c.type}`;
    const row = {
      key, kind: 'controller', gunId: g.id, parent: rootRow.key, name: c.type, identity: c.identity,
      config: clean(c.data), resources: c.refs, source: `decompiled/${c.type}.cs:${review.line}`,
      review: review.note, status: review.status, matrix: controllerMatrix(g, c, base), nativeSamples: 0
    };
    rows.push(row); rootRow.controllerRows.push(key);
    for (const [field, values] of Object.entries(c.data)) {
      if (field.startsWith('m_') || !Array.isArray(values)) continue;
      values.forEach((value, n) => {
        const branch = { ...row, key: `${key}/${field}[${n}]`, kind: 'controller-parameter',
          parent: key, parameter: field, parameterIndex: n, config: clean(value, `$.${field}[${n}]`) };
        rows.push(branch); rootRow.branchRows.push(branch.key);
      });
    }
    formBindings(g, c);
  });
  for (const variant of vs.volleyVariants.filter(x => x.gunId === g.id)) {
    const key = `gun:${g.id}/volley:${variant.controller}:${variant.field}`;
    rows.push({
      key, kind: 'volley', gunId: g.id, parent: rootRow.key, name: variant.name,
      identity: variant.identity, controller: variant.controller, field: variant.field,
      modules: variant.modules, status: 'U', source: 'decompiled/ProjectileModule.cs:1',
      note: '当前raw/alternate/控制器Volley资源单列。对应控制器条件见同枪控制器行；不是全游戏的弹体后续审计。',
      matrix: matrixFor(g, variant.modules), nativeSamples: 0
    });
    rootRow.branchRows.push(key);
  }
  // Every module and charge tier has its own row, not a common-gun sample.
  for (const m of g.modules) {
    const moduleKey = `gun:${g.id}/module:${m.source}`;
    const modules = [moduleSummary(m)];
    const moduleRow = { key: moduleKey, kind: 'module', gunId: g.id, parent: rootRow.key,
      name: m.source, modules, projectileEntry: m.projectiles, config: clean(m.data),
      source: 'decompiled/Gun.cs:4761', matrix: matrixFor(g, modules), nativeSamples: 0 };
    rows.push(moduleRow); rootRow.branchRows.push(moduleKey);
    m.data.chargeProjectiles.forEach((level, n) => {
      const key = `${moduleKey}/charge:${n}`;
      rows.push({ ...moduleRow, key, kind: 'charge-level', parent: moduleKey,
        name: `ChargeTime=${level.ChargeTime}`, config: clean(level) });
      rootRow.branchRows.push(key);
    });
  }
}
for (const e of formEdges) {
  const g = byId.get(e.sourceGunId);
  const target = byId.get(e.targetGunId);
  let matrix = matrixFor(target);
  for (const controller of g.controllers) matrix = controllerMatrix(g, controller, matrix);
  for (const s of [0, 1, 2, 3, 4, 5, 6]) for (const l of [0, 1, 5]) {
    if (matrix[s][l] === 'N_CHARGE') continue;
    matrix[s][l] = e.descriptorGap ? 'T_atlas' :
      e.kind === 'dual-wield-partner' ? 'T_dual' : e.kind === 'hover-spawn' ? 'T_hover' : 'U_FORM';
  }
  rows.push({ key: `edge:${e.key}`, kind: 'form-edge', gunId: g.id, targetGunId: target.id,
    parent: `gun:${g.id}`, name: `${gunName(g.id)} -> ${gunName(target.id)}`,
    source: `decompiled/${e.controller}.cs:${reviews.get(e.controller).line}`,
    relation: e, matrix, nativeSamples: 0 });
}
function trigger(key, name, source, channels, references, affectedGuns, detail, stages = [0, 6]) {
  const d = definition(`R_${key}`, 'U', detail, channels, [], references);
  const matrix = spec.stages.map(() => Array(7).fill('N_SCOPE'));
  for (const s of stages) for (const l of [0, 1, 2, 5, 6]) matrix[s][l] = d;
  const row = { key: `trigger:${key}`, kind: 'route-trigger', name, source, affectedGuns,
    detail, matrix, nativeSamples: 0 };
  rows.push(row); routeRows.push(row);
}
trigger('blessed', '祝福整枪替换', 'decompiled/PlayerController.cs:3653', ['ROUTE', 'W', 'I'], [10, 22],
  '参数：原生祝福候选池筛选出的合法gunId，不宣称379资源都可抽到',
  '原生ChangeToRandomGun/库存替换到W新ID及I已有；候选过滤、被替换枪清理和HUD未取原生样本。固定前后ID直接复现，不自然闯关。');
trigger('duct-tape', '胶带合并模块', 'decompiled/DuctTapeItem.cs:1', ['I', 'W', 'P'], [22],
  '参数：原生CanBeDuctTaped接受的source/target对；只展开基础两枪，不穷举链式组合',
  '胶带是模块合并，不是CurrentSecondaryGun双持；PickupState已有DuctTapeMergedGunIDs重建。每个合并模块保留源资源/顺序，消耗枪退休、目标弹夹/恢复仍待原生核验。');
trigger('spren', 'Spren直接给临时枪的触发', 'decompiled/SprenOrbitalItem.cs:270', ['W', 'I', 'ROUTE'], [13, 22],
  [546], '道具只作直接换枪输入；LimitGunId=546及GunChangeAnimation已绑定，临时锁枪/退出到原枪未实测，不另开主动/被动道具票。');
trigger('beholster-shrine', 'Beholster神龛取/还枪', 'decompiled/BeholsterShrineController.cs:234', ['ROUTE', 'I', 'W'], [10],
  [90, 129, 43, 32, 42, 30], '神龛Gun01..06资源已绑定；事务唯一结果归#10，枪到手后的身份/姿态仍按对应枪行。');
for (const p of vs.players) for (const field of ['startingGunIds', 'startingAlternateGunIds', 'finalFightGunIds'])
  p[field].forEach((id, index) => {
    if (id < 0) return;
    trigger(`player-${p.name}-${field}-${index}`, `${p.name}/${field}[${index}]`, 'decompiled/PlayerController.cs:2380',
      ['ROUTE', 'I', 'W'], [10], [id], `${p.identity} 的 ${field}[${index}]=${id}；已绑定角色/替代/过去枪来源，不代表自然路线已验。`);
  });
for (const ext of vs.externalGunTriggers) {
  if (cards.some(g => g.controllers.some(c => c.identity === ext.identity))) continue;
  if (ext.class === 'HoveringGunSynergyProcessor') {
    const matrix = spec.stages.map(() => Array(7).fill('N_SCOPE'));
    for (const s of [0, 1, 2, 4, 5, 6]) for (const l of [0, 1, 2, 6]) matrix[s][l] = 'T_hover';
    rows.push({ key: `external:${ext.identity}`, kind: 'external-gun-trigger', name: ext.name,
      controller: ext.class, config: clean(ext.fields), identity: ext.identity,
      source: 'decompiled/HoveringGunSynergyProcessor.cs:217', matrix, nativeSamples: 0 });
  } else if (!['SprenOrbitalItem', 'BeholsterShrineController'].includes(ext.class)) {
    trigger(`external-${ext.identity}`, ext.name, `decompiled/${ext.class}.cs:1`, ['ROUTE', 'I'], [10, 22],
      '未证实，fields中没有足够的目标枪绑定', '资源类已见，但缺足够目标字段；不凭类名补造完整获取路线。');
  }
}
for (const owner of vs.enemyGunOwners) {
  const g = byId.get(owner.gunId);
  if (!g) continue;
  const matrix = matrixFor(g);
  for (const s of [0, 1, 6]) for (const l of [0, 1]) matrix[s][l] = 'M_ENEMY';
  for (const s of [2, 4]) for (const l of [2, 3, 6])
    if (!defs[matrix[s][l]].status.includes('N')) matrix[s][l] = 'T_enemy-gun';
  if (!owner.shouldUseGunReload) matrix[4] = Array(7).fill(definition('N_ENEMY_RELOAD', 'N',
    'N/A：该持枪者未启用shouldUseGunReload；不能把玩家Gun可装填强加给此AIShooter/触手。'));
  rows.push({ key: `enemy-owner:${owner.identity}`, kind: 'enemy-gun-owner', gunId: g.id,
    name: owner.name, identity: owner.identity, ownerClass: owner.class,
    shouldUseGunReload: owner.shouldUseGunReload ?? null,
    source: owner.class === 'AIShooter' ? 'decompiled/AIShooter.cs:677' : 'decompiled/BeholsterTentacleController.cs:145',
    relatedIssues: spec.sources.ENEMY.existingIssues, matrix, nativeSamples: 0 });
}
const seen = new Set();
for (const row of rows) {
  if (seen.has(row.key)) throw Error('Duplicate matrix row: ' + row.key);
  seen.add(row.key);
  if (row.matrix.length !== 7 || row.matrix.some(r => r.length !== 7 || r.some(c => !defs[c])))
    throw Error('Incomplete matrix: ' + row.key);
  row.issueKeys = relevantTickets(row.matrix);
}
const nativeTypes = unique(cards.flatMap(g => g.controllers.map(c => c.type))).sort();
if (nativeTypes.some(t => !reviews.has(t)) || spec.controllerReviews.some(r => !nativeTypes.includes(r.type)))
  throw Error('Controller review coverage mismatch');
const gaps = formEdges.filter(e => e.descriptorGap);
if (gaps.length !== 7 || gaps.some(e => !crossAtlasBases.has(e.sourceGunId))) throw Error('Atlas edge proof changed');
const sources = new Map();
const addSource = ref => {
  const match = /^(.*):(\d+)$/.exec(ref);
  if (!match) return;
  const filename = match[1], line = Number(match[2]), full = path.join(root, filename);
  if (!fs.existsSync(full)) throw Error('Source path missing: ' + ref);
  if (!sources.has(filename)) {
    const bytes = fs.readFileSync(full);
    sources.set(filename, { path: filename, sha256: hash(bytes), bytes: bytes.length,
      lineCount: bytes.toString('utf8').split(/\r?\n/).length, referencedLines: [] });
  }
  const record = sources.get(filename);
  if (line > record.lineCount) throw Error('Source line outside file: ' + ref);
  record.referencedLines.push(line);
};
Object.values(spec.sources).flatMap(s => s.refs).forEach(addSource);
spec.controllerReviews.forEach(r => addSource(`decompiled/${r.type}.cs:${r.line}`));
rows.filter(r => r.source).forEach(r => addSource(r.source));
for (const v of sources.values()) v.referencedLines = unique(v.referencedLines).sort((a, b) => a - b);
const kinds = Object.fromEntries(unique(rows.map(r => r.kind)).map(k => [k, rows.filter(r => r.kind === k).length]));
const stats = { guns: cards.length, controllerTypes: nativeTypes.length, rows: rows.length,
  cells: rows.length * 49, byKind: kinds, atlasGapEdges: gaps.length, formRelations: formEdges.length,
  plannedIssues: spec.issues.length, nativeSamples: 0, resourceErrors: vr.errors.length,
  variantErrors: vs.errors.length };
const sourceManifest = { schema: 1, baseline: spec.baseline, observedHead: head, observedOrigin: origin,
  productDeltaFromBaseline: [], resourceSnapshot: { path: '../gun-discovery-20261016-resources.json',
    bytes: rawCards.length, sha256: hash(rawCards) }, sources: [...sources.values()],
  sourceCodeCopied: false, nativeSamples: 0,
  modRegistrationReview: {
    scope: 'src only; current mod, not third-party runtime injection',
    command: 'rg -n "RegisterGun|ETGMod\\.Databases\\.Items|PickupObjectDatabase\\.(Register|Add)|AddComponent<Gun>|new Gun\\(" src',
    exitCode: 1, matches: 0,
    result: '常见Gun注册/构造入口无命中；静态数据库379，不伪称观察过运行时注册表。'
  } };
write('source-identities.json', sourceManifest);
write('form-relations.json', { note: '保留自边和双持/召唤关系的类型，不能把所有关系数称为独立变形数。',
  edges: formEdges });
write('matrix.json', { schema: 1, discoveryId: spec.discoveryId, baseline: spec.baseline,
  stages: spec.stages, layers: spec.layers, statusLegend: spec.statusLegend, cellDefinitions: defs,
  sourceChannels: spec.sources, stats, rows });
function formatMatrix(matrix) {
  return '| 生命周期 | ' + spec.layers.join(' | ') + ' |\n|' + Array(8).fill('---').join('|') + '|\n' +
    matrix.map((r, s) => '| ' + spec.stages[s] + ' | ' + r.map(c => esc(Array.isArray(c) ? c.join(' / ') : c)).join(' | ') + ' |').join('\n');
}
function aggregate(selectedRows) {
  return spec.stages.map((_, s) => spec.layers.map((_, l) => unique(selectedRows.map(r => r.matrix[s][l]))));
}
const typeRows = typeRules.map(([key, name, test]) => {
  const ids = cards.filter(test).map(g => g.id);
  return { key, name, gunIds: ids, matrix: aggregate(rows.filter(r => r.kind === 'gun' && ids.includes(r.gunId))) };
});
typeRows.push({ key: 'blessed-duct', name: '祝福刷新与胶带参数化入口', gunIds: [],
  triggerRows: ['trigger:blessed', 'trigger:duct-tape'],
  matrix: aggregate(routeRows.filter(r => ['trigger:blessed', 'trigger:duct-tape'].includes(r.key))) });
write('type-matrices.json', typeRows);
write('type-matrices.md', '# 枪械状态机分型矩阵\n\n一个资源可以属于多个型；分类计数不可相加当枪总数或完成率。\n' +
  '格中代码的状态、理由、源码/通道和票归属见 `matrix.json.cellDefinitions`。每把枪和每个分叉均有独立7×7矩阵，不以本聚合表代替。\n\n' +
  typeRows.map(t => `## ${t.name}\n\n资源数：${t.gunIds.length}。${t.triggerRows ? '参数化触发，不伪造可获取资源分母。' : ''}\n\n${formatMatrix(t.matrix)}\n`).join('\n'));
const srcLink = ref => {
  const [, filename, line] = /^(.*):(\d+)$/.exec(ref);
  return filename.startsWith('decompiled/') ? `\`${ref}\` (SHA256 \`${sources.get(filename).sha256}\`)` :
    `[\`${ref}\`](${url}/src/commit/${spec.baseline}/${filename}#L${line})`;
};
const issuePlans = [];
for (const i of spec.issues) {
  const members = cards.filter(predicate[i.selector]);
  const ids = members.map(g => g.id);
  const relevant = rows.filter(r => r.issueKeys.includes(i.key));
  const controllerRows = relevant.filter(r => ['controller', 'controller-parameter'].includes(r.kind) &&
    (reviews.get(r.name)?.issues || []).includes(i.key));
  const cases = i.cases.map(c => ({
    ...c, testStatus: 'planned_not_implemented', guns: c.guns?.map(id => ({ id, name: byId.get(id)?.resourceName })),
    parameterRows: c.selector === 'lowersAudioWhileFiring' ? cards.filter(g => g.data.lowersAudioWhileFiring).map(g => `gun:${g.id}`) :
      c.selector === 'enemyGunOwners' ? rows.filter(r => r.kind === 'enemy-gun-owner').map(r => r.key) :
      c.selector === 'hoverTriggerVariants' ? relevant.filter(r =>
        r.name === 'HoveringGunSynergyProcessor' || r.controller === 'HoveringGunSynergyProcessor').map(r => r.key) : []
  }));
  for (const c of cases) if (c.guns?.some(g => !g.name)) throw Error('Unbound case gun: ' + c.id);
  const ownId = `T_${i.key}`;
  const issueMatrix = aggregate(relevant.length ? relevant : rows.filter(r => r.kind === 'gun' && ids.includes(r.gunId)));
  const compactMatrix = issueMatrix.map((r, s) => r.map((cell, l) => {
    const own = cell.filter(d => defs[d].issueKeys.includes(i.key));
    if (own.length && i.stages.includes(s) && i.layers.includes(l))
      return `${unique(own.map(d => defs[d].status)).join('/')}:本票`;
    if (cell.every(d => defs[d].status === 'N')) return unique(cell.map(d => d === 'N_CHARGE' ? 'N/A:无蓄力' : 'N/A:无绑定')).join('/');
    const other = unique(cell.flatMap(d => defs[d].issueKeys).filter(k => k !== i.key)).slice(0, 4);
    return other.length ? 'M:' + other.map(ticket).join(',') : 'A/U:已有通道或未证实';
  }));
  const evidenceRefs = unique(i.sources.flatMap(k => spec.sources[k].refs));
  const customRefs = unique(controllerRows.map(r => r.source));
  const fingerprints = unique(members.map(g => hash(JSON.stringify({
    modules: liveModules(g).map(moduleSummary), shells: [g.data.shellsToLaunchOnFire, g.data.shellCasingOnFireFrameDelay,
      g.data.shellsToLaunchOnReload, g.data.clipsToLaunchOnReload], custom: g.controllers.map(c => c.type)
  })).slice(0, 16)));
  const caseText = cases.map(c => `### ${c.id}\n\n- 状态：\`planned_not_implemented\`，本轮原生样本0。\n` +
    `- 绑定：${c.guns?.map(g => `\`${g.id} ${g.name}\``).join('、') || `参数选择器 \`${c.selector}\`，${c.parameterRows.length}条已列输入。`}\n` +
    `- 输入：${c.input}\n- 判据：${c.expect}\n`).join('\n');
  const keyControllerTypes = unique(controllerRows.map(r => r.name));
  const relevantCustom = keyControllerTypes.map(t => {
    const bindingIds = unique(controllerRows.filter(r => r.name === t).map(r => r.gunId)).sort((a, b) => a - b);
    return `- \`${t}\`：gunId=${bindingIds.join(', ')}。${reviews.get(t).note}`;
  }).join('\n');
  const referenceIssueNumbers = unique([13, 14, 22, 23, ...i.sources.flatMap(k => spec.sources[k].existingIssues || [])]);
  const resourceLines = [];
  for (let at = 0; at < members.length; at += 10)
    resourceLines.push(members.slice(at, at + 10).map(g => `\`${gunName(g.id)}\``).join('、'));
  const representative = unique(cases.flatMap(c => c.guns?.map(g => g.id) || [])).map(id => {
    const g = byId.get(id);
    const assets = unique(g.refs.filter(r => /ffects|Casing|clipObject|light|Offset/.test(r.field))
      .map(r => `${r.field}=${r.target.name || r.target.type} [${r.target.identity}]`));
    return `- \`${gunName(id)}\`，Gun identity \`${g.identity}\`；` +
      (assets.length ? assets.slice(0, 5).map(a => `\`${a}\``).join('；') : '具名控制器配置见下列源文件及本地矩阵。');
  }).join('\n');
  let special = '';
  if (i.key === 'atlas') special = '\n## 已证明的七条图集边\n\n| 基础→目标 | 图集/hash | 判定 |\n|---|---|---|\n' +
    gaps.map(e => `| ${e.sourceGunId}→${e.targetGunId} | ${e.sourceCollections[0].spriteCollectionName}/${e.sourceCollections[0].wireHash} → ` +
      `${e.targetCollections[0].spriteCollectionName}/${e.targetCollections[0].wireHash} | 保留基础ID，接收门拒绝新图集 |`).join('\n') + '\n';
  if (i.key === 'enemy-gun') special += '\n## 不重开与回链\n\n' +
    spec.sources.ENEMY.existingIssues.map(n => `- #${n}：${before.find(x => x.number === n)?.title || '既有表现合同'}`).join('\n') +
    '\n\n上述身体/挂点票正文不修改，本票只补Gun射击/实际装填到枪口事件。资源持枪者列表为75条、33个gunId；不是75只新敌人或75种缺陷。\n';
  const body = `<!-- gun-sync:${i.key} -->\n<!-- discovery-batch:${spec.discoveryId} -->\n` +
    `# 范围与当前结论\n\n源码基线 \`${spec.baseline}\`。建表时HEAD/origin为 \`${head}\` / \`${origin}\`，` +
    '期间新增提交仅改文档，src无差异。本轮只探索与建票：不修改src/tests、不构建、不启动游戏、不重启现有进程、不提交/推送。\n\n' +
    `状态：**${spec.statusLegend[i.classification]}**；不是已修复或原生失败复现。本轮原生、网络、音画、性能样本均0。\n\n${i.finding}\n\n` +
    `关联：${referenceIssueNumbers.map(n => `#${n}`).join('、')}。已有通道不重开；#22只引用已实现字段合同，不把本票分支加成它的新关闭前置。\n\n` +
    '# 生命周期×表现层矩阵\n\n' + formatMatrix(compactMatrix) +
    '\n\nA=已有代码通道，G=静态接线缺口，U=未证实，M=其他票/主表承担，N/A=本行资源无该能力或无绑定。' +
    '**只把“本票”格和下列具名用例列为关闭范围**；矩阵中的交叉引用不要求先关闭其他票。' +
    '同一枪的alternateVolley、控制器参数、形态目标均在完整矩阵独立落格，不以基础枪行代替。\n\n' +
    '# 原生来源与现有同步通道\n\n' +
    i.sources.map(k => `- **${k}**：${spec.sources[k].note}`).join('\n') + '\n\n' +
    evidenceRefs.map(r => '- ' + srcLink(r)).join('\n') + '\n\n' +
    (customRefs.length ? '具名分叉源码：\n\n' + customRefs.map(r => '- ' + srcLink(r)).join('\n') + '\n\n' : '') +
    '# 资源绑定与全量归组\n\n' +
    `本票基础/触发者资源集合${members.length}个，目标形态和负控另在用例中列明；这是适用/待核集合，不是${members.length}个已复现缺陷。` +
    '全库为824数据库槽中的379个Gun。资源字段、动画和图集由只读UnityPy解析与30包SHA256复核绑定，不是原生运行证据。\n\n' +
    resourceLines.join('\n\n') + '\n\n' + representative + '\n\n' +
    (relevantCustom ? '## 控制器分叉\n\n' + relevantCustom + '\n\n' : '') + special +
    '# 独立小用例\n\n' + caseText +
    '# 关闭条件\n\n' +
    '- [ ] 用当前源码/候选SHA256与实际Gun、Controller、Volley资源绑定实现上述具名用例；每个ID可独立选择、独立出结果。当前用例是设计，不是可执行命令。\n' +
    '- [ ] 完成上述列明输入及参数选择器的适用分支，主机与客机轮换拥有者；按同一源操作对齐枪ID/形态、动作时序、锚点、效果启停和拥有者状态。' +
    '相同通道/配置允许共享用例，但须给出逐资源归组证据；自定义入口不能被普通开枪正控代证。\n' +
    '- [ ] 每个用例满足其“判据”，记录实际输入、期望/观测、失败数和样本窗口。时序报告扣除传输延迟后的误差；' +
    '持续错帧、漏/重复事件、错误资源或挂点、旧效果/循环音残留、错误扣弹或替换均不能关闭。音效票须含真实Wwise/听感，不能只看包计数。\n' +
    '- [ ] U项先复现或以同样输入证明当前实现已经正确；无须为不存在的缺陷改协议。G项须修复对应接线或用原生证据反证静态判断。' +
    '仅编译、离线替身、没有样本、缺资源或把测试构造失败称为产品失败均不满足关闭条件。\n' +
    '- [ ] 只测本票枪侧到射出/出物的边界；Projectile/Beam生成后的飞行、碰撞、图案、拖尾、命中特效归#23及其具名票。' +
    '玩家身体与Boss/小怪身体不纳入；#17不提高优先级。私有镜头/HUD不强制广播，随机壳落点不要求像素相同。不要求自然闯关或穷举胶带链。\n' +
    '- [ ] 保存具名结果、剩余N/A/未覆盖及必要最小证据；同一候选必要兼容回归不退化。关闭只代表以上本票范围，不代表全游戏枪械或弹幕全量通过。\n\n' +
    '# 证据与清理\n\n' +
    `本地完整覆盖表：\`docs/current/${spec.discoveryId}/coverage.md\`；逐枪/分叉49格：\`matrix.json\`；` +
    '源身份：`source-identities.json`；形态关系：`form-relations.json`。这些文件本轮未提交，不能把仓库URL当作已存在远端文件。\n\n' +
    '本轮没有运行副本、构建缓存或原生测试产物，测试清理0B→0B；只保留本轮探索输入身份、矩阵、票面和回读回执，不清理其他会话文件。后续每轮测试按项目规则即时清理并记录前后占用。\n';
  if (body.length > 64000) throw Error(`Issue body too large: ${i.key} ${body.length}`);
  issuePlans.push({ key: i.key, title: i.title, classification: i.classification, body,
    bodySha256: hash(body), memberGunIds: ids, matrixRows: relevant.map(r => r.key),
    controllerRows: controllerRows.map(r => r.key), cases, signatureCount: fingerprints.length,
    milestone: 3, nativeSamples: 0, closeEligible: false });
}
write('issue-plans.json', { schema: 1, discoveryId: spec.discoveryId, baseline: spec.baseline, issues: issuePlans });
const gunRows = rows.filter(r => r.kind === 'gun');
const coverage = '# 枪械与形态同步探索覆盖表\n\n' +
  `状态：${published.size === spec.issues.length ? '已建票并API回读' : '票面待发布'}；本轮未修复、未实机、未构建、未提交。\n\n` +
  `源码基线 \`${spec.baseline}\`；最近HEAD/origin \`${head}\` / \`${origin}\`，产品源码无差异。\n\n` +
  '## 分母与证据边界\n\n' +
  `- 824个数据库槽：379 Gun、136 null、309其他。逐ID/identity与只读输入一致；30包字节数/SHA256一致，扫描93034对象未见额外未注册Gun。\n` +
  `- 57类枪绑定控制器全部有人工审阅条目；矩阵${stats.rows}行×49格，类别计数${JSON.stringify(kinds)}。这是记录数，不是缺陷数或通过率。\n` +
  `- 42张掉落表/487条枪引用、13角色初始/替代/过去枪、75个敌持枪者/33个gunId、116条Volley引用、7个图集另行绑定。\n` +
  `- ${formEdges.length}条具类型关系（含自边、双持伙伴和悬浮枪，不全是变形）；7条跨图集静态拒绝。\n` +
  '- 全局资源解析6处异常保留在resource-verification.json；variant-sources另有1处相同内建资源依赖异常。数据库Gun均成功读取，异常不抹除。\n' +
  '- 资源存在、掉落表权重及负quality都不能单独证明合法获取；隐藏/过去/协同/敌用枪全部保留。没有运行游戏，不声称其他第三方Mod运行时注入内容已全量观察。\n' +
  '- 胶带任意合法两枪与祝福合法池是参数化入口，不穷举无人要求的二次/链式组合；控制器数组、alternateVolley和每档蓄力已有独立行。\n\n' +
  '## 已建 Issue\n\n| 票 | 状态 | 范围 | 资源集合 | 具名用例 |\n|---|---|---|---|---|\n' +
  issuePlans.map(i => `| ${published.has(i.key) ? `[${ticket(i.key)}](${url}/issues/${published.get(i.key)})` : ticket(i.key)} | ` +
    `${i.classification} | ${esc(i.title)} | ${i.memberGunIds.length} | ${i.cases.map(c => `\`${c.id}\``).join('、')} |`).join('\n') +
  '\n\n## 并入已有、未证实、N/A\n\n| 归类 | 具体范围 | 去向/理由 |\n|---|---|---|\n' +
  '| 并入已有 | 生成后Projectile/Beam运动、碰撞、拖尾、命中 | #23；Tachyon #42、瞬时单目标 #44、整房瞬时 #45等，不改其实现/正文 |\n' +
  '| 并入已有 | 普通同伴/PlayerOrbital的owned表现 | #13，0x9E/0x9F已有；HoveringGun另建票，不能互相代证 |\n' +
  '| 并入已有 | Boss/小怪身体、枪/手栈与挂点 | #82/#83/#88/#92/#93/#118/#120/#133/#134/#161/#203/#208等，既有正文不改 |\n' +
  '| 已有合同引用 | ammo/clip/extra、胶带重建、恢复、事务 | #7/#10/#22已有；不是新建“只有枪ID”缺陷，也不扩大旧票关闭条件 |\n' +
  '| 未证实 | 祝福、同图集换形、胶水新ID合并、楼层/等级/击杀类型推进、耗尽奖励、Gun原生私有状态 | 各枪/控制器/形态/触发行完整保留；#22只覆盖已存在的序列化部分，剩余U不冒称已并入或通过 |\n' +
  '| 未证实 | 私有UI/镜头、合法获取、定制击杀/伤害上下文、Mimic源枪恢复 | 需具名原生输入；未广播字段不等于缺陷 |\n' +
  '| 未证实 | InstantDamageOneEnemyProjectile玩家枪资源绑定 | 保留#44引用；已绑定481 Camera/618 Mega Flash的整房入口交#45，枪体入口走本轮通用票 |\n' +
  '| N/A | 非Charged模块的蓄力、无资源绑定的灯/壳/该阶段VFX、普通枪专属BGM | 逐格有原因；lowersAudioWhileFiring是混音duck而非BGM切曲 |\n' +
  '| N/A | 玩家身体、主动/被动物品独立逻辑、弹体生成后与Boss/小怪身体 | 用户范围外；只保留直接改枪触发源，不扩大任务 |\n\n' +
  '## 全量逐枪表\n\n每行都有完整7×7格及独立模块/控制器/形态分叉，见 `matrix.json` 的稳定key。G/U票号可以重叠，不可相加成枪数量。\n\n' +
  '| gunId / 资源名 | 类型 | 绑定控制器 | 来源证据 | 新票/本轮归组 | 全格与分叉 |\n|---|---|---|---|---|---|\n' +
  gunRows.map(r => {
    const associated = unique(rows.filter(x => x.gunId === r.gunId || x.targetGunId === r.gunId).flatMap(x => x.issueKeys));
    return `| ${r.gunId} ${esc(r.name)} | ${r.types.join(', ')} | ${byId.get(r.gunId).controllers.map(c => c.type).join(', ') || '通用Gun'} | ` +
      `${esc(r.routeStatus)}；角色${r.playerSources.length}/掉落${r.lootSources.length}/敌用${r.enemySources.length} | ` +
      `${associated.map(ticket).join(', ')} | \`${r.key}\`，49格；控制器${r.controllerRows.length}，参数/模块${r.branchRows.length} |`;
  }).join('\n') +
  '\n\n## 验证与避让\n\n' +
  '- 所有379资源、57控制器类型、逐行49格、N/A理由、候选票关闭条件和引用路径已由生成器结构校验；结构完整不等于产品通过。\n' +
  '- 本轮只新增本目录。未改tests/RealPlayBashelliskPressure.cs、tests/RealPlayProjectileInstance.cs及bashellisk-side-wave.json；其他扫描与未跟踪工具不动。\n' +
  '- 不提交/推送是本轮用户要求。Gitea票面与本地未提交探索材料分开记录，不声称已进入origin/main。\n';
write('coverage.md', coverage);
write('validation.json', { schema: 1, status: 'STRUCTURE_VALIDATED_NOT_PRODUCT_TESTED', stats,
  allRowsHave49Cells: true, allCellsResolveToReasonAndChannel: true, controllerReviewsComplete: true,
  resourceIdentityVerified: true, allCaseGunIdsExist: true,
  issuesHaveClosingConditions: issuePlans.every(i => i.body.includes('# 关闭条件')),
  plannedCaseCount: issuePlans.reduce((sum, i) => sum + i.cases.length, 0),
  nativeSamples: 0, commitOrPushByThisSession: false });
console.log(JSON.stringify({ stats, observedHead: head, issueBodySizes: issuePlans.map(i => [i.key, i.body.length]) }, null, 2));
