// Catalog generation only: reads the frozen discovery inputs and writes cases.json.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');

const root = path.resolve(__dirname, '../..');
const discovery = 'docs/current/gun-sync-discovery-20261017/';
const inputFiles = {
  audit: discovery + 'audit-spec.json',
  cards: 'docs/current/gun-discovery-20261016-resources.json',
  variants: discovery + 'variant-sources.json',
  forms: discovery + 'form-relations.json',
  publication: discovery + 'publish-receipt.json',
  extension: 'tests/gun-sync/cases-extension-250.json'
};
const inputs = {};
const identities = {};
for (const [key, relative] of Object.entries(inputFiles)) {
  const bytes = fs.readFileSync(path.join(root, relative));
  inputs[key] = JSON.parse(bytes.toString('utf8'));
  identities[key] = { path: relative, sha256: crypto.createHash('sha256').update(bytes).digest('hex') };
}
const cards = inputs.cards.cards;
const byId = new Map(cards.map(g => [g.id, g]));
const issues = new Map(inputs.publication.issues.map(i => [i.key, i.number]));
const unique = values => [...new Set(values)];
const sorted = values => unique(values).sort((a, b) => a - b);
// #250 T-2/T-8：extension 输入（cases-extension-250.json）只做加法；缺失/损坏/schema 不符即 throw。
const auditIds = new Set(inputs.audit.issues.flatMap(issue => issue.cases.map(c => c.id)));
if (!inputs.extension || inputs.extension.schema !== 1 || !Array.isArray(inputs.extension.cases)
    || inputs.extension.cases.length < 1)
  throw Error('Extension catalog missing, malformed or empty: tests/gun-sync/cases-extension-250.json');
const extensionCases = inputs.extension.cases;
const extensionIds = new Set();
for (const ext of extensionCases) {
  if (!ext || typeof ext.id !== 'string' || !ext.id.startsWith('gun-sync/'))
    throw Error('Extension case id missing or outside gun-sync/: ' + JSON.stringify(ext && ext.id));
  if (extensionIds.has(ext.id)) throw Error('Duplicate extension case id: ' + ext.id);
  if (auditIds.has(ext.id)) throw Error('Extension redefines audit case: ' + ext.id);
  extensionIds.add(ext.id);
  if (!Number.isInteger(ext.issue) || ext.issue !== 250)
    throw Error('Extension case issue must be the integer 250: ' + ext.id);
  if (typeof ext.key !== 'string' || !ext.key) throw Error('Extension case key missing: ' + ext.id);
  if (!Array.isArray(ext.gunIds) || ext.gunIds.length < 1
      || ext.gunIds.some(id => !Number.isInteger(id) || !byId.has(id)))
    throw Error('Extension case gunIds missing or unknown: ' + ext.id);
  if (!Array.isArray(ext.ownerRoles) || ext.ownerRoles.length < 1
      || ext.ownerRoles.some(role => role !== 'A' && role !== 'B'))
    throw Error('Extension case ownerRoles invalid: ' + ext.id);
  if (!Array.isArray(ext.variants) || ext.variants.length < 1
      || ext.variants.some(v => !['default', 'enemy', 'object', 'tile', 'air-end'].includes(v)))
    throw Error('Extension case variants invalid: ' + ext.id);
  if (!ext.variants.includes('default'))
    throw Error('Extension case requires the default variant: ' + ext.id);
  if (ext.variantBindings !== undefined)
    throw Error('Extension must not carry variantBindings (single source is the generator): ' + ext.id);
}
const controllers = (g, type) => g.controllers.filter(c => c.type === type);
const modules = g => {
  const volley = g.modules.filter(m => m.source.startsWith('rawVolley.'));
  return volley.length ? volley : g.modules.filter(m => m.source === 'singleModule');
};
const present = value => value && String(value.m_PathID) !== '0';
const hasCasing = g => (present(g.data.shellCasing) && g.data.shellsToLaunchOnReload > 0)
  || (present(g.data.clipObject) && g.data.clipsToLaunchOnReload > 0);
const cases = [];

function add(c, variant, ids = c.gunIds, binding = {}) {
  if (!ids.length) return;
  if (!c.variants.includes(variant)) c.variants.push(variant);
  for (const gunId of ids) {
    if (!c.gunIds.includes(gunId)) throw Error(`Variant outside case: ${c.id}/${variant}/${gunId}`);
    if (c.variantBindings.some(b => b.variant === variant && b.gunId === gunId))
      throw Error(`Duplicate variant binding: ${c.id}/${variant}/${gunId}`);
    c.variantBindings.push({ variant, gunId, ...binding });
  }
}
function defaultsFrom(c, choose) {
  for (const gunId of c.gunIds) {
    const selected = choose(gunId);
    if (!selected) throw Error(`No default resource binding: ${c.id}/${gunId}`);
    c.variantBindings.push({ ...selected, variant: 'default', gunId });
  }
}
function addCharge(c) {
  add(c, 'full-charge');
  add(c, 'cancel-switch');
  for (const id of c.gunIds) {
    modules(byId.get(id)).forEach((m, moduleIndex) => {
      if (m.data.shootStyle !== 3) return;
      (m.data.chargeProjectiles || []).forEach((level, levelIndex) => {
        const binding = {
          moduleIndex, levelIndex, chargeTime: level.ChargeTime,
          moduleSource: m.source, usedProperties: level.UsedProperties,
          additionalWwiseEvent: level.AdditionalWwiseEvent || ''
        };
        if (level.ChargeTime > 0)
          add(c, `module-${moduleIndex}-level-${levelIndex}-before`, [id], binding);
        add(c, `module-${moduleIndex}-level-${levelIndex}-after`, [id], binding);
      });
    });
  }
  c.limitations.push('阈值零没有负时间分支；读取运行时逐模块 chargeTime，量化越界或自动发射单独记录，不伪称精确阈值取样。');
}
function addHover(c) {
  for (const id of c.gunIds) {
    controllers(byId.get(id), 'HoveringGunSynergyProcessor').forEach((ctrl, controllerIndex) => {
      const d = ctrl.data;
      const variant = ['constant', 'on-damage', 'on-active-item'][d.Trigger] + '-synergy-' + d.RequiredSynergy;
      const external = inputs.variants.externalGunTriggers.filter(e =>
        e.class === ctrl.type && e.name === byId.get(id).resourceName
        && e.fields.RequiredSynergy === d.RequiredSynergy);
      add(c, variant, [id], {
        controller: ctrl.type, controllerIndex, resourceIdentity: ctrl.identity,
        synergy: d.RequiredSynergy, trigger: d.Trigger, fireType: d.FireType,
        aimType: d.AimType, targetGunId: d.TargetGunID, targetGunIds: d.TargetGunIDs,
        usesMultipleGuns: !!d.UsesMultipleGuns, numToTrigger: d.NumToTrigger,
        duration: d.TriggerDuration, fireDuration: d.FireDuration,
        onlyOnEmptyReload: !!d.OnlyOnEmptyReload,
        externalSources: external.map(e => ({ identity: e.identity, fields: e.fields }))
      });
    });
  }
  defaultsFrom(c, id => c.variantBindings.find(b => b.gunId === id));
  c.manualReview.push('逐个比对 HoveringGun 实体、原生 Trigger/FireType、目标枪数组和生命周期；它不是 PlayerOrbital 正控。');
  c.limitations.push('协同输入使用本轮玩家 CustomEventSynergies，真实控制器创建枪，不代表自然获得协同。ON_DODGED_BULLET 只按真实弹体与原生翻滚取样；未实际躲过则未覆盖。');
  c.limitations.push('ON_ACTIVE_ITEM 从本轮原生数据库按 encounter 名解析 Potion of Gun Friendship，再实例化并执行原生 Pickup/UseItem；解析失败显报。构造输入不代表自然获取。');
}

for (const issue of inputs.audit.issues) {
  const number = issues.get(issue.key);
  if (!Number.isInteger(number)) throw Error('Missing published issue: ' + issue.key);
  for (const original of issue.cases) {
    let gunIds = original.guns;
    if (original.selector === 'lowersAudioWhileFiring')
      gunIds = cards.filter(g => !!g.data.lowersAudioWhileFiring).map(g => g.id);
    if (original.selector === 'hoverTriggerVariants')
      gunIds = cards.filter(g => controllers(g, 'HoveringGunSynergyProcessor').length).map(g => g.id);
    if (original.selector === 'enemyGunOwners')
      gunIds = inputs.variants.enemyGunOwners.map(e => e.gunId);
    if (original.id === 'gun-sync/casing-reload')
      gunIds = gunIds.concat(cards.filter(hasCasing).map(g => g.id));
    const c = {
      id: original.id, issue: number, key: issue.key, gunIds: sorted(gunIds),
      variants: ['default'], variantBindings: [],
      input: original.input, expect: original.expect,
      originalGunIds: original.guns || [], selector: original.selector || null,
      implementation: 'tests/GunSyncFixtureActions.cs:RunActions',
      nativeExecuted: false, ownerRoles: ['A', 'B'],
      manualReview: ['只采集原生动作及观察证据，不在动作层输出 PASS；每个 gunId/variant/ownerRole 独立出结果。'],
      limitations: ['实际编译/原生状态见本轮 verification 回执；动作输入完成不等于产品验收通过。']
    };
    if (c.gunIds.some(id => !byId.has(id))) throw Error('Unknown gun in ' + c.id);
    const key = c.id.substring('gun-sync/'.length);
    switch (key) {
      case 'cycle-magazine':
        for (const v of ['single', 'sustained', 'half-reload', 'empty-reload', 'reload-interrupt']) add(c, v);
        break;
      case 'cycle-sequence':
        add(c, 'sequence-reload');
        break;
      case 'cycle-trick':
        add(c, 'reload-toggle');
        break;
      case 'pose-lock':
        add(c, 'aim-sweep');
        break;
      case 'pose-cooldown':
        add(c, 'cooldown-switch');
        break;
      case 'pose-hands':
        add(c, 'stow');
        add(c, 'damage-broken', c.gunIds.filter(id => controllers(byId.get(id), 'OnGunDamagedModifier').length));
        add(c, 'ammo-depleted', c.gunIds.filter(id => !!byId.get(id).data.overrideOutOfAmmoHandedness));
        break;
      case 'vfx-fire':
        add(c, 'fire');
        add(c, 'final-round');
        add(c, 'critical', c.gunIds.filter(id => !!byId.get(id).data.CanCriticalFire));
        c.limitations.push('只有资源启用 CanCriticalFire 才生成 critical 绑定；本票原始四枪均未启用，不强造 critical 分支。');
        break;
      case 'vfx-reload':
      case 'casing-reload':
      case 'reload-object':
        for (const v of ['half-reload', 'empty-reload', 'reload-interrupt']) add(c, v);
        if (key === 'casing-reload') {
          const groups = new Map();
          for (const id of c.gunIds) {
            const d = byId.get(id).data;
            const config = {
              shellCasing: d.shellCasing, clipObject: d.clipObject,
              shellsToLaunchOnFire: d.shellsToLaunchOnFire,
              shellCasingOnFireFrameDelay: d.shellCasingOnFireFrameDelay,
              shellsToLaunchOnReload: d.shellsToLaunchOnReload,
              reloadShellLaunchFrame: d.reloadShellLaunchFrame,
              clipsToLaunchOnReload: d.clipsToLaunchOnReload,
              reloadClipLaunchFrame: d.reloadClipLaunchFrame
            };
            const signature = JSON.stringify([byId.get(id).identity.split(':')[0], config]);
            if (!groups.has(signature)) groups.set(signature, { config, ids: [] });
            groups.get(signature).ids.push(id);
          }
          let i = 0;
          for (const group of groups.values())
            add(c, 'casing-config-' + i++, group.ids, { casing: group.config });
          c.limitations.push('附加 gunIds 仅来自实际绑定装填 shell/clip 的资源；按真实资源引用与时序字段分组，不把空引用的默认数量当效果。');
        }
        break;
      case 'casing-host-client':
        add(c, 'single'); add(c, 'sustained');
        break;
      case 'light-charge':
      case 'charge-levels':
        addCharge(c);
        break;
      case 'light-steady':
        for (const v of ['held-fire', 'switch', 'drop']) add(c, v);
        break;
      case 'screen-gun-scope':
        add(c, 'release'); add(c, 'switch');
        c.manualReview.push('先确定共享世界效果与射手私有镜头的原生作用域，不强制观察者复制私有镜头。');
        break;
      case 'audio-core':
        for (const v of ['single', 'sustained', 'empty', 'reload', 'charge-cancel', 'switch']) add(c, v);
        c.manualReview.push('核对真实 Wwise 输出与听感，API PostEvent 日志不能代替发声；检查射手不重复播放。');
        break;
      case 'audio-custom':
        add(c, 'word-sequence', c.gunIds.filter(id => id !== 577));
        add(c, 'recharge-presses', [577]);
        break;
      case 'audio-duck':
        add(c, 'release'); add(c, 'switch');
        c.manualReview.push('听感核对混音恢复，不把 duck 当专属 BGM 切曲。');
        break;
      case 'charge-retire':
      case 'beam-reconnect':
        add(c, 'switch'); add(c, 'reconnect-handoff');
        c.limitations.push('进程断线/重启不由动作层执行；原生持枪输入与切换仍执行，写 reconnect-handoff.json。必须另由拥有进程的 runner 接续并独立核对恢复，缺这一步为未覆盖。');
        break;
      case 'beam-switch':
        for (const v of ['release', 'deplete', 'switch']) add(c, v);
        break;
      case 'melee-hero':
        for (const v of ['full-health', 'nonfull-health', 'cooldown', 'switch']) add(c, v);
        c.limitations.push('574 只构造已绑定资源，不声称合法自然获取路线已验证；不拓展 #17。');
        break;
      case 'atlas-synergy':
        for (const id of c.gunIds) {
          const edge = inputs.forms.edges.find(e => e.sourceGunId === id && e.descriptorGap === true);
          if (!edge) throw Error('Missing cross-atlas discovery edge ' + id);
          const native = controllers(byId.get(id), 'TransformGunSynergyProcessor');
          const controllerIndex = native.findIndex(ctrl => ctrl.identity === edge.controllerIdentity);
          const ctrl = native[controllerIndex];
          if (!ctrl || ctrl.data.SynergyGunId !== edge.targetGunId) throw Error('Cross-atlas controller mismatch ' + id);
          add(c, 'to-' + ctrl.data.SynergyGunId, [id], {
            controller: ctrl.type, resourceIdentity: ctrl.identity, controllerIndex,
            synergy: ctrl.data.SynergyToCheck, targetGunId: ctrl.data.SynergyGunId
          });
        }
        defaultsFrom(c, id => c.variantBindings.find(b => b.gunId === id));
        break;
      case 'atlas-control':
        add(c, 'same-atlas', [2], { synergy: 293, targetGunId: 685 });
        for (const id of [128, 142]) {
          const ctrl = controllers(byId.get(id), 'GunMergeSynergyProcessor')[0];
          add(c, 'new-id-merge', [id], {
            controller: ctrl.type, resourceIdentity: ctrl.identity,
            partnerGunId: ctrl.data.OtherGunID, targetGunId: ctrl.data.MergeGunID
          });
        }
        defaultsFrom(c, id => c.variantBindings.find(b => b.gunId === id));
        break;
      case 'dual-pair':
      case 'dual-break':
        for (const id of c.gunIds) {
          const ctrl = controllers(byId.get(id), 'DualWieldSynergyProcessor')[0];
          const binding = { controller: ctrl.type, resourceIdentity: ctrl.identity,
            partnerGunId: ctrl.data.PartnerGunID, synergy: ctrl.data.SynergyToCheck };
          const variants = key === 'dual-pair'
            ? ['pair', 'primary-empty-reload', 'secondary-empty-reload']
            : ['swap', 'drop-partner', 'reconnect-handoff'];
          for (const v of variants) add(c, v, [id], binding);
        }
        defaultsFrom(c, id => c.variantBindings.find(b => b.gunId === id));
        if (key === 'dual-break') c.limitations.push('真实换主副与丢副枪执行；进程重连单独标未覆盖，不操作他人进程。');
        break;
      case 'hover-constant':
      case 'hover-lifetime':
        addHover(c);
        break;
      case 'child-tachyon':
        add(c, 'idle-fire-switch');
        break;
      case 'child-gunderfury': {
        const ctrl = controllers(byId.get(732), 'GunderfuryController')[0];
        for (const id of c.gunIds) {
          const tier = ctrl.data.tiers.findIndex(t => t.GunID === id);
          if (tier < 0) throw Error('Gunderfury target missing');
          add(c, 'tier-' + tier, [id], {
            controller: ctrl.type, resourceIdentity: ctrl.identity, sourceGunId: 732,
            targetGunId: id, tier, idleVfx: ctrl.data.tiers[tier].IdleVFX
          });
        }
        defaultsFrom(c, id => c.variantBindings.find(b => b.gunId === id));
        c.limitations.push('高等级资源自身不含控制器；给真正 732 控制器，暂设本轮 GameStatsManager 经验阈值，让原生 Update 换形态及子 VFX，退出恢复，不验证自然刷经验。');
        break;
      }
      case 'child-planet':
        for (const v of ['quality-high', 'quality-medium', 'quality-low']) add(c, v);
        break;
      case 'reload-fossil':
        for (const v of ['reload', 'reload-interrupt', 'full-clip-press']) add(c, v);
        break;
      case 'reload-shovel':
        for (const v of ['empty-reload', 'nonempty-control', 'bound-synergy']) add(c, v);
        break;
      case 'life-orb-soul':
        add(c, 'empty-soul'); add(c, 'target-kill-release');
        c.limitations.push('魂值只来自真实目标受到本枪弹体伤害后的原生上下文；不手调存魂、不补发 fatal 回调。');
        break;
      case 'big-shotgun-reload': {
        const ctrl = controllers(byId.get(601), 'BigShotgunController')[0];
        ctrl.data.TargetEnemies.forEach((enemyGuid, targetIndex) =>
          add(c, 'target-' + targetIndex, [601], {
            controller: ctrl.type, resourceIdentity: ctrl.identity, enemyGuid, targetIndex
          }));
        add(c, 'nonmatching-control', [601]);
        c.variantBindings.push({ ...c.variantBindings[0], variant: 'default' });
        c.limitations.push('default 同时创建一个 TargetEnemies 正控和实际不在该数组的 BulletMan 负控；目标只由 A 原生创建，经现有网络传输。');
        break;
      }
      case 'punchout-stars':
        for (const v of ['stars-0', 'stars-1', 'stars-2', 'stars-3', 'charged', 'clear-damage', 'clear-drop']) add(c, v);
        c.limitations.push('星数由真实发射弹的 OnHitEnemy(fatal) 累积，不直接制造 HUD 星；缺死亡上下文时记录未达到的输入阶段。');
        break;
      case 'predator-lock':
        add(c, 'two-targets');
        c.limitations.push('准星移开不预设一定取消标记：原生按房间最近敌人选取；比较实际标记与发射入口目标。');
        break;
      case 'mask-dialog':
        for (let rank = 0; rank < 3; rank++) add(c, 'friendship-' + rank, [338], { friendshipRank: rank });
        add(c, 'drop', [338]);
        c.limitations.push('本轮控制器 ChanceToGainFriendship=1、固定三个友情区间，调用原生 PlayerController.OnRoomCleared；不是自然清房或 #22 恢复验收。');
        break;
      case 'mimic-cycle':
        for (const v of ['self-refill', 'damage-release', 'external-refill']) add(c, v, [734], { sourceGunId: 38 });
        c.variantBindings.push({ variant: 'default', gunId: 734, sourceGunId: 38 });
        c.limitations.push('三个分支每次独立原生 Initialize(player, sourceGun=38)；default 只执行自补，不能代证伤害解除与外部补满。');
        break;
      case 'mimic-recovery':
        add(c, 'reconnect-handoff', [734], { sourceGunId: 38 });
        c.variantBindings.push({ variant: 'default', gunId: 734, sourceGunId: 38 });
        c.limitations.push('原生 Initialize 及部分伤害输入执行，记录源枪对象/枪锁/伤害与库存序列化快照；实际进程重连和恢复消费者未由动作层运行。');
        break;
      case 'enemy-gun-events': {
        c.ownerRoles = ['A'];
        c.enemyGuidAllowed = true;
        inputs.variants.enemyGunOwners.forEach((owner, index) => {
          const slug = owner.name.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');
          add(c, 'owner-' + index + '-' + slug, [owner.gunId], {
            enemyClass: owner.class, enemyName: owner.name,
            shouldUseGunReload: owner.shouldUseGunReload === null ? -1 : owner.shouldUseGunReload,
            resourceIdentity: owner.identity,
            guidResolution: 'EnemyDatabase.GetOrLoadByName；无法定位时显报需要匹配此 owner 的 enemyGuid，不臆造 GUID。'
          });
        });
        defaultsFrom(c, id => c.variantBindings.find(b => b.gunId === id && b.enemyName === 'BulletMan')
          || c.variantBindings.find(b => b.gunId === id));
        c.manualReview.push('AIShooter 与 Beholster 触手资源分别选择；没有 shouldUseGunReload 的枪不强加装填；不重开身体/手/既有 bullet-bank 票。');
        c.limitations.push('75 个原始 owner 引用全部保留为独立 variant；仅以原生数据库加载成功和运行时持枪配置核验成立为准备成功。非敌方同伴、过去/教程专用资源不硬造可用，准备失败属于夹具输入，不是产品失败。');
        break;
      }
      default: throw Error('No implemented action catalog entry: ' + c.id);
    }
    if (!c.variantBindings.some(b => b.variant === 'default'))
      for (const gunId of c.gunIds) c.variantBindings.push({ variant: 'default', gunId });
    c.guns = c.gunIds.map(id => ({ id, name: byId.get(id).resourceName, resourceIdentity: byId.get(id).identity }));
    cases.push(c);
  }
}

// #250 T-2/T-8：extension case 构造（与 audit case 同形状；变体绑定只由 variants×gunIds[0] 计算）。
for (const ext of extensionCases) {
  const c = {
    id: ext.id, issue: 250, key: ext.key, gunIds: sorted(ext.gunIds),
    variants: ext.variants.slice(), variantBindings: [],
    input: ext.input, expect: ext.expect,
    originalGunIds: [], selector: null,
    implementation: 'tests/GunSyncFixtureActions.cs:RunActions',
    nativeExecuted: false, ownerRoles: ext.ownerRoles.slice(),
    manualReview: Array.isArray(ext.manualReview) ? ext.manualReview.slice() : [],
    limitations: Array.isArray(ext.limitations) ? ext.limitations.slice() : []
  };
  if (c.gunIds.some(id => !byId.has(id))) throw Error('Unknown gun in extension case ' + c.id);
  switch (ext.key) {
    case 'audio-player-impact': {
      for (const required of ['default', 'enemy', 'object', 'tile', 'air-end'])
        if (!c.variants.includes(required))
          throw Error('audio-player-impact requires variant: ' + required);
      for (const variant of c.variants)
        c.variantBindings.push({ variant, gunId: c.gunIds[0] });
      if (!c.manualReview.some(line => line.indexOf('impact 实际发声/听感由 #257') >= 0))
        c.manualReview.push('impact 实际发声/听感由 #257 另行验证；本轮只做功能与性能。');
      if (!c.limitations.some(line => line.indexOf('air-end/pierce 可达性') >= 0))
        c.limitations.push('air-end/pierce 可达性按 §8.0 确认；不可达→须 sisyphus 书面同意 UNCOVERED。');
      break;
    }
    default:
      throw Error('No implemented extension catalog entry: ' + ext.id);
  }
  c.guns = c.gunIds.map(id => ({ id, name: byId.get(id).resourceName, resourceIdentity: byId.get(id).identity }));
  cases.push(c);
}

if (cases.length !== 41 + extensionCases.length
    || unique(cases.map(c => c.id)).length !== cases.length)
  throw Error('Case denominator changed: audit 41 + extension ' + extensionCases.length + '.');
const catalog = {
  schema: 1,
  discoveryId: inputs.audit.discoveryId,
  sources: identities,
  fixture: 'tests/GunSyncFixtureActions.cs',
  runtimeCatalogPath: '<run-root>/cases.json',
  worldPreparation: '双方 equipped 屏障之后、active=true 之前 yield return PrepareActionWorld(); 只 A 创建原生敌人，B 只匹配网络实体。',
  resultPolicy: 'FIXTURE_ERROR 是准备/输入错误；OBSERVED_* 仍需原生观察复核。没有任何动作直接判 PASS。',
  selectionPolicy: 'caseId 保留 gun-sync/；gunId 与 variant 独立选择，variantBindings 约束该组合，不支持的组合显报。EnemyGuid 仅 enemy-gun-events 可传。',
  nativeExecuted: false,
  cases
};
fs.writeFileSync(path.join(__dirname, 'cases.json'), JSON.stringify(catalog, null, 2) + '\n', 'utf8');
console.log(`Catalog generated: ${cases.length} cases, ${cases.reduce((n, c) => n + c.variants.length, 0)} named variants. No build/test/game executed.`);
