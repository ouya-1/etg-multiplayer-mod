using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal struct GoopDefinitionKey : IEquatable<GoopDefinitionKey>
        {
            public readonly string Name;
            public readonly ulong Content;
            public GoopDefinitionKey(string name, ulong content) { Name = name; Content = content; }
            public bool Equals(GoopDefinitionKey other) { return Name == other.Name && Content == other.Content; }
            public override bool Equals(object value) { return value is GoopDefinitionKey && Equals((GoopDefinitionKey)value); }
            public override int GetHashCode() { return (Name == null ? 0 : Name.GetHashCode()) ^ Content.GetHashCode(); }
        }

        private static bool RefreshGoopDefinitionCatalog()
        {
            int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetHashCode();
            float now = Time.unscaledTime;
            if (goopDefinitionCatalogLoaded && scene == goopDefinitionCatalogScene
                && (!goopDefinitionCatalogRefreshPending || now < goopDefinitionCatalogRetryAt)) return false;
            goopDefinitionCatalogLoaded = true;
            goopDefinitionCatalogScene = scene;
            goopDefinitionCatalogRefreshPending = false;
            goopDefinitionCatalogRetryAt = now + 2f;

            GoopDefinitionCache.Clear();
            GoopNamedDefinitionCache.Clear();
            GoopDefinition[] resources = Resources.FindObjectsOfTypeAll<GoopDefinition>();
            HashSet<GoopDefinition> seen = new HashSet<GoopDefinition>(resources);
            List<DeadlyDeadlyGoopManager> allGoops = StaticReferenceManager.AllGoops;
            if (allGoops != null)
                foreach (DeadlyDeadlyGoopManager manager in allGoops)
                    if (manager != null && seen.Add(manager.goopDefinition)) IndexGoopCatalogEntry(manager.goopDefinition);
            foreach (GoopDefinition definition in resources) IndexGoopCatalogEntry(definition);
            return true;
        }

        private static void IndexGoopCatalogEntry(GoopDefinition definition)
        {
            if (definition == null) return;
            string name = definition.name;
            if (string.IsNullOrEmpty(name) || CompatCustomGoopRegistry.IsWireKey(name)) return;
            ulong hash = GoopDefinitionFingerprint(definition);
            if (hash != 0) GoopDefinitionCache[new GoopDefinitionKey(name, hash)] = definition;
            List<GoopDefinition> entries;
            if (!GoopNamedDefinitionCache.TryGetValue(name, out entries))
                GoopNamedDefinitionCache.Add(name, entries = new List<GoopDefinition>());
            entries.Add(definition);
        }

        private static GoopDefinition ResolveGoopDefinition(string key, ulong contentHash = 0)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (contentHash != 0)
            {
                GoopDefinition cached;
                if (GoopDefinitionCache.TryGetValue(new GoopDefinitionKey(key, contentHash), out cached) && cached != null)
                    return cached;
                goopDefinitionCatalogRefreshPending = true;
                return null;
            }

            if (CompatCustomGoopRegistry.IsWireKey(key)) return null;
            List<GoopDefinition> entries;
            GoopNamedDefinitionCache.TryGetValue(key, out entries);
            for (int pass = entries == null ? 1 : 0; pass <= 1; pass++)
            {
                if (pass == 1)
                {
                    // A named friendly-fire hit is consumed once; it cannot wait for the catalog tick.
                    if (entries == null) entries = new List<GoopDefinition>();
                    else entries.Clear();
                    foreach (GoopDefinition definition in Resources.FindObjectsOfTypeAll<GoopDefinition>())
                        if (definition != null && definition.name == key) entries.Add(definition);
                    List<DeadlyDeadlyGoopManager> managers = StaticReferenceManager.AllGoops;
                    if (managers != null)
                        foreach (DeadlyDeadlyGoopManager manager in managers)
                            if (manager != null && manager.goopDefinition != null && manager.goopDefinition.name == key
                                && !entries.Contains(manager.goopDefinition)) entries.Add(manager.goopDefinition);
                    if (entries.Count != 0) GoopNamedDefinitionCache[key] = entries;
                }
                GoopDefinition result = null;
                ulong resolvedHash = 0;
                foreach (GoopDefinition definition in entries)
                {
                    if (definition == null) continue;
                    GoopDefinitionKey identity = VerifyGoopDefinitionForFrame(definition);
                    if (identity.Name != key || identity.Content == 0) continue;
                    if (result != null && resolvedHash != identity.Content)
                    {
                        goopDefinitionCatalogRefreshPending = true;
                        return null;
                    }
                    result = definition;
                    resolvedHash = identity.Content;
                }
                if (result != null) return result;
            }
            goopDefinitionCatalogRefreshPending = true;
            return null;
        }

        private static GoopDefinitionKey VerifyGoopDefinitionForFrame(GoopDefinition definition)
        {
            int frame = Time.frameCount;
            if (frame != goopDefinitionVerifiedFrame)
            {
                goopDefinitionVerifiedFrame = frame;
                GoopVerifiedDefinitions.Clear();
            }
            GoopDefinitionKey identity;
            if (!GoopVerifiedDefinitions.TryGetValue(definition, out identity))
            {
                identity = new GoopDefinitionKey(definition.name, GoopDefinitionFingerprint(definition));
                GoopVerifiedDefinitions.Add(definition, identity);
            }
            return identity;
        }

        private CompatCustomGoopRegistry ActiveCustomGoops()
        {
            return goopState.goopCustomRegistry ?? CompatApi.CustomGoops;
        }

        // Custom definitions bind by stable registration key, never by a local
        // Unity asset/clone name. Both paths share the same gameplay projection.
        internal static ulong GoopDefinitionFingerprint(GoopDefinition definition, bool includeAssetNames = true)
        {
            if (definition == null) return 0;
            uint hash = 2166136261u;
            List<GoopDefinition> visited = goopDefinitionPath ?? (goopDefinitionPath = new List<GoopDefinition>());
            // Cheese effects can refer back to their own goop. Encode the cycle,
            // and reject oversized graphs rather than aliasing a truncated hash.
            while (definition != null)
            {
                int seen = visited.IndexOf(definition);
                if (seen >= 0) { hash = MixBits(hash, 0xFFFFFFFFu); hash = MixBits(hash, (uint)seen); break; }
                if (visited.Count >= 64) { visited.Clear(); return 0; }
                visited.Add(definition);
                if (includeAssetNames) hash = MixGoopString(hash, definition.name);
                if (!MixGoopDefinition(ref hash, definition)) { visited.Clear(); return 0; }
                definition = definition.CheeseModifierEffect == null ? null : definition.CheeseModifierEffect.CheeseGoop;
            }
            visited.Clear();
            hash = MixBits(hash, 0xFFFFFFFEu);
            return hash == 0u ? 1UL : hash;
        }

        private static uint MixGoopString(uint hash, string value)
        {
            if (value == null) return MixBits(hash, uint.MaxValue);
            hash = MixBits(hash, (uint)value.Length);
            for (int i = 0; i < value.Length; i++) hash = MixBits(hash, value[i]);
            return hash;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct GoopFloatBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public float Value;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint Bits;
        }

        private struct GoopFingerprintMixer
        {
            public uint Value;
            public GoopFingerprintMixer(uint value) { Value = value; }
            public void Add(float value) { Value = MixBits(Value, new GoopFloatBits { Value = value }.Bits); }
            public void Add(bool value) { Value = MixBits(Value, value ? 1u : 0u); }
            public void Add(int value) { Value = MixBits(Value, (uint)value); }
        }

        private static bool MixGoopDefinition(ref uint result, GoopDefinition definition)
        {
            GoopFingerprintMixer hash = new GoopFingerprintMixer(result);
            hash.Add(definition.usesLifespan);
            hash.Add(definition.lifespan);
            hash.Add(definition.fadePeriod);
            hash.Add(definition.lifespanRadialReduction);
            hash.Add(definition.damagesPlayers);
            hash.Add(definition.damageToPlayers);
            hash.Add(definition.delayBeforeDamageToPlayers);
            hash.Add((int)definition.damageTypes);
            hash.Add(definition.damagesEnemies);
            hash.Add(definition.damagePerSecondtoEnemies);
            hash.Add(definition.isOily);
            hash.Add(definition.eternal);
            hash.Add(definition.CanBeIgnited);
            hash.Add(definition.igniteSpreadTime);
            hash.Add(definition.SelfIgnites);
            hash.Add(definition.selfIgniteDelay);
            hash.Add(definition.ignitionChangesLifetime);
            hash.Add(definition.ignitedLifetime);
            hash.Add(definition.playerStepsChangeLifetime);
            hash.Add(definition.playerStepsLifetime);
            hash.Add(definition.fireDamageToPlayer);
            hash.Add(definition.fireDamagePerSecondToEnemies);
            hash.Add(definition.fireBurnsEnemies);
            hash.Add(definition.CanBeElectrified);
            hash.Add(definition.electrifiedDamageToPlayer);
            hash.Add(definition.electrifiedDamagePerSecondToEnemies);
            hash.Add(definition.electrifiedTime);
            hash.Add(definition.CanBeFrozen);
            hash.Add(definition.freezeLifespan);
            hash.Add(definition.freezeSpreadTime);
            hash.Add(definition.UsesGreenFire);
            hash.Add(definition.AppliesSpeedModifier);
            hash.Add(definition.AppliesSpeedModifierContinuously);
            hash.Add(definition.AppliesDamageOverTime);
            hash.Add(definition.DrainsAmmo);
            hash.Add(definition.PercentAmmoDrainPerSecond);
            hash.Add(definition.AppliesCharm);
            hash.Add(definition.AppliesCheese);
            if (!MixGoopEffect(ref hash.Value, definition.fireEffect)
                || !MixGoopEffect(ref hash.Value, definition.SpeedModifierEffect)
                || !MixGoopEffect(ref hash.Value, definition.HealthModifierEffect)
                || !MixGoopEffect(ref hash.Value, definition.CharmModifierEffect)
                || !MixGoopEffect(ref hash.Value, definition.CheeseModifierEffect)) return false;
            List<GoopDefinition.GoopDamageTypeInteraction> interactions = definition.goopDamageTypeInteractions;
            int count = interactions == null ? 0 : interactions.Count;
            if (count > 64) return false;
            hash.Add(count);
            for (int i = 0; i < count; i++)
            {
                GoopDefinition.GoopDamageTypeInteraction interaction = interactions[i];
                hash.Add(interaction != null);
                if (interaction == null) continue;
                hash.Add((int)interaction.damageType);
                hash.Add(interaction.electrifiesGoop);
                hash.Add(interaction.freezesGoop);
                hash.Add((int)interaction.ignitionMode);
            }
            result = hash.Value;
            return true;
        }

        private static bool MixGoopEffect(ref uint result, GameActorEffect effect)
        {
            GoopFingerprintMixer hash = new GoopFingerprintMixer(MixBits(result, effect == null ? 0u : 1u));
            if (effect == null) { result = hash.Value; return true; }
            Type type = effect.GetType();
            // Unknown effect subclasses can carry additional gameplay fields.
            if (type != typeof(GameActorSpeedEffect) && type != typeof(GameActorHealthEffect)
                && type != typeof(GameActorFireEffect) && type != typeof(GameActorCharmEffect)
                && type != typeof(GameActorCheeseEffect)) return false;
            hash.Value = MixGoopString(hash.Value, type.FullName);
            hash.Value = MixGoopString(hash.Value, effect.effectIdentifier);
            hash.Add(effect.AffectsPlayers);
            hash.Add(effect.AffectsEnemies);
            hash.Add((int)effect.resistanceType);
            hash.Add((int)effect.stackMode);
            hash.Add(effect.duration);
            hash.Add(effect.maxStackedDuration);
            GameActorSpeedEffect speed = effect as GameActorSpeedEffect;
            if (speed != null)
            {
                hash.Add(speed.SpeedMultiplier); hash.Add(speed.CooldownMultiplier);
                hash.Add(speed.OnlyAffectPlayerWhenGrounded);
            }
            GameActorHealthEffect health = effect as GameActorHealthEffect;
            if (health != null) { hash.Add(health.DamagePerSecondToEnemies); hash.Add(health.ignitesGoops); }
            GameActorFireEffect fire = effect as GameActorFireEffect;
            if (fire != null) hash.Add(fire.IsGreenFire);
            GameActorCheeseEffect cheese = effect as GameActorCheeseEffect;
            if (cheese != null) { hash.Add(cheese.CheeseAmount); hash.Add(cheese.CheeseGoopRadius); }
            result = hash.Value;
            return true;
        }

        private static uint MixBits(uint hash, uint value)
        {
            for (int i = 0; i < 4; i++)
            {
                hash ^= (byte)(value >> (i * 8));
                hash *= 16777619u;
            }
            return hash;
        }

        // Host side: the index this definition travels under, registering it (and
        // marking the table dirty) when it is new.
        private ushort GoopDefinitionIndexFor(GoopDefinition definition)
        {
            if (definition == null) return ushort.MaxValue;
            string name;
            ulong contentHash;
            CompatCustomGoopRegistry custom = ActiveCustomGoops();
            if (!custom.TryGetWireIdentity(definition, out name, out contentHash))
            {
                // A changed registration must not silently fall back to a vanilla name.
                if (custom.TryGetKey(definition, out name)) return ushort.MaxValue;
                name = definition.name;
                if (string.IsNullOrEmpty(name) || CompatCustomGoopRegistry.IsWireKey(name))
                    return ushort.MaxValue;
                contentHash = GoopDefinitionFingerprint(definition);
                if (contentHash == 0 || Encoding.UTF8.GetByteCount(name) > GoopWire.MaxDefinitionName)
                    return ushort.MaxValue;
            }
            GoopDefinitionKey identity = new GoopDefinitionKey(name, contentHash);
            ushort index;
            if (goopState.goopDefinitionIndex.TryGetValue(identity, out index)) return index;
            if (goopState.goopDefinitions.Count >= GoopWire.MaxDefinitions) return 0xFFFF;
            index = (ushort)goopState.goopDefinitions.Count;
            goopState.goopDefinitions.Add(definition);
            goopState.goopRegisteredDefinitionKeys.Add(identity);
            goopState.goopDefinitionIndex[identity] = index;
            goopState.goopDefinitionByName[name] = definition;
            goopState.goopDefinitionsDirty = true;
            return index;
        }

        private GoopDefinition GoopDefinitionByIndex(ushort index)
        {
            if (index >= goopState.goopDefinitions.Count) return null;
            List<GoopDefinitionKey> keys = goopState.goopReceivedDefinitionKeys.Count != 0
                ? goopState.goopReceivedDefinitionKeys : goopState.goopRegisteredDefinitionKeys;
            if (index >= keys.Count) return null;
            GoopDefinition definition = goopState.goopDefinitions[index];
            GoopDefinitionKey identity = keys[index];
            if (definition == null) return null;
            if (CompatCustomGoopRegistry.IsWireKey(identity.Name))
                return ActiveCustomGoops().MatchesWireIdentity(definition, identity.Name, identity.Content)
                    ? definition : null;
            if (VerifyGoopDefinitionForFrame(definition).Equals(identity)) return definition;
            if (goopState.goopReceivedDefinitionKeys.Count != 0) goopDefinitionCatalogRefreshPending = true;
            return null;
        }

        private byte[] BuildGoopDefinitionTable()
        {
            List<GoopDefinitionWire> table = new List<GoopDefinitionWire>();
            for (int i = 0; i < goopState.goopDefinitions.Count; i++)
            {
                GoopDefinitionKey identity = goopState.goopRegisteredDefinitionKeys[i];
                GoopDefinitionWire entry = new GoopDefinitionWire();
                entry.index = (ushort)i;
                entry.name = identity.Name;
                entry.nameBytes = Encoding.UTF8.GetBytes(entry.name);
                entry.nameHash = GoopWire.StableStringHash(entry.name);
                entry.contentHash = identity.Content;
                table.Add(entry);
            }
            return GoopWire.BuildDefinitions(table, ProtocolRevision);
        }

        // The client resolves a name against its own content: the name hash is
        // checked, so a truncated or aliased name cannot silently bind to a
        // different definition.
        private void HandleGoopDefinitions(byte[] packet)
        {
            List<GoopDefinitionWire> table;
            GoopWireError error;
            if (!GoopWire.ValidateDefinitions(packet, ProtocolRevision, out table, out error))
            {
                goopState.goopInvalidDrops++;
                NoteGoopDefinitionNeed();
                return;
            }
            if (table.Count < goopState.goopReceivedDefinitionKeys.Count) { goopState.goopInvalidDrops++; return; }
            for (int i = 0; i < table.Count; i++)
            {
                GoopDefinitionKey identity = new GoopDefinitionKey(table[i].name, table[i].contentHash);
                if (table[i].index != i || (i < goopState.goopReceivedDefinitionKeys.Count
                    && !goopState.goopReceivedDefinitionKeys[i].Equals(identity)))
                { goopState.goopInvalidDrops++; return; }
            }
            List<GoopDefinition> resolved = new List<GoopDefinition>(table.Count);
            for (int i = 0; i < table.Count; i++)
            {
                if (CompatCustomGoopRegistry.IsWireKey(table[i].name))
                {
                    GoopDefinition customDef;
                    CompatCustomGoopResolveResult customStatus =
                        ActiveCustomGoops().TryResolveWireEntry(table[i].name, table[i].contentHash, out customDef);
                    if (customStatus == CompatCustomGoopResolveResult.InvalidKey)
                    {
                        goopState.goopInvalidDrops++;
                        NoteGoopDefinitionNeed();
                        return;
                    }
                    if (customStatus == CompatCustomGoopResolveResult.HashMismatch)
                    {
                        goopState.goopDefinitionMismatches++;
                        NoteGoopDefinitionNeed();
                        LogBoth("Goop definition table refused: custom gameplay/hash version mismatch for '" + table[i].name + "'");
                        return;
                    }
                    if (customStatus == CompatCustomGoopResolveResult.Unregistered)
                    {
                        resolved.Add(null);
                        if (goopState.goopDefinitionResolveMisses < 8)
                        {
                            goopState.goopDefinitionResolveMisses++;
                            LogBoth("Goop definition table entry UNREGISTERED custom key: index=" + i.ToString()
                                + " key='" + table[i].name + "' entries=" + table.Count.ToString());
                        }
                        continue;
                    }
                    resolved.Add(customDef);
                    continue;
                }
                if (table[i].contentHash == 0)
                {
                    // Same name, different content: refuse the whole table rather
                    // than blend two definitions.
                    goopState.goopDefinitionMismatches++;
                    NoteGoopDefinitionNeed();
                    LogBoth("Goop definition table refused: missing fingerprint for '" + table[i].name + "'");
                    return;
                }
                GoopDefinition definition = ResolveGoopDefinition(table[i].name, table[i].contentHash);
                if (definition == null)
                {
                    // Keep the slot so indices stay aligned; the op that uses it
                    // is refused with an explicit counter.
                    resolved.Add(null);
                    // E6 诊断（2026-09-19）：弱网 goop 用例里客户端收到表 11 次（`def0/11`）、无指纹不符（`mm0`），
                    // 却把 index 0 解析成 null ⇒ 所有引用该 index 的格/操作被拒（实测 `ops35/11 skip24 unk16`），
                    // 毒池因此在客户端永不出现。把**未解析项的原始名字**记下来（限量，避免 11 次表重复刷屏），
                    // 才能区分"名字对但本端没有该定义"与"名字/指纹传输有损"。
                    if (goopState.goopDefinitionResolveMisses < 8)
                    {
                        goopState.goopDefinitionResolveMisses++;
                        LogBoth("Goop definition table entry UNRESOLVED: index=" + i.ToString()
                            + " name='" + table[i].name + "' hash=" + table[i].contentHash.ToString()
                            + " entries=" + table.Count.ToString());
                    }
                    continue;
                }
                resolved.Add(definition);
            }
            goopState.goopDefinitions.Clear();
            goopState.goopDefinitions.AddRange(resolved);
            goopState.goopReceivedDefinitionKeys.Clear();
            goopState.goopDefinitionIndex.Clear();
            goopState.goopDefinitionByName.Clear();
            for (int i = 0; i < table.Count; i++)
            {
                GoopDefinitionKey identity = new GoopDefinitionKey(table[i].name, table[i].contentHash);
                goopState.goopReceivedDefinitionKeys.Add(identity);
                goopState.goopDefinitionIndex[identity] = (ushort)i;
                if (resolved[i] != null) goopState.goopDefinitionByName[table[i].name] = resolved[i];
            }
            goopState.goopDefinitionsDirty = false;
            goopState.goopDefinitionTablesReceived++;
            goopState.goopDefinitionTableNeed = false;
            // E6 修复（2026-09-19）：表就绪后若"分片已挂载、但 Begin 从未被接受"（`clientGoopBaselineId == 0`），
            // 说明此前每一次基线传输的 Begin 都被**缺表检查**挡掉了（`HandleGoopBaselineBegin` 的
            // `goopDefinitions.Count == 0` 分支只请求"表/重放"，不会让主机再发一次 Begin）。
            // 实测（弱网 80/20/3，`r1-20260920-020751-385`）B 端 `brej4`、`bwhole5`（已有 5 块收齐）、
            // 日志里**没有任何 `announced:` 行**（Begin 从未被接受）⇒ 组装永远不进入验证/安装（`installs=0`），
            // 用例以 `baseline install matches the host's native cells [deadline expired]` 收场。
            // 这里在表就绪的**同一刻**把"要真实格子"的意图打开（受既有 `GoopBaselineWantAllowed` 限流，
            // 不会造成 P0-1 的快照风暴），让主机重发 Begin + 分片后能真正组装。
            if (clientGoopBaselineId == 0 && clientGoopBaselineParts.Count > 0)
            {
                goopState.goopBaselineRequested = true;
                RequestGoopReplay("baseline-begin-missing");
            }
        }

        // Sent on a floor's first ops and whenever a new definition enters the
        // table, so a client joining mid-floor can still resolve every op.
        private void TickGoopDefinitions()
        {
            if (!sessionStarted) return;
            TickGoopDefinitionCatalog();
            if (!hosting) return;
            // #256: the handler only marks the need.  The table bytes are built once per version and
            // the same datagram answers every peer that asks while the version is current.
            if (!goopState.goopDefinitionsDirty && !goopState.goopDefinitionResendPending) return;
            if (goopState.goopDefinitions.Count == 0) { goopState.goopDefinitionResendPending = false; return; }
            bool wasDirty = goopState.goopDefinitionsDirty;
            BroadcastWorldPacket(GoopDefinitionTableBytesOrBuild());
            if (wasDirty) goopState.goopDefinitionTablesSent++;
            if (goopState.goopDefinitionResendPending)
            {
                goopState.goopDefinitionResends++;
                goopState.goopDefinitionResendPending = false;
            }
        }

        private void TickGoopDefinitionCatalog()
        {
            if (!RefreshGoopDefinitionCatalog() || goopState.goopReceivedDefinitionKeys.Count == 0) return;
            goopState.goopDefinitionByName.Clear();
            for (int i = 0; i < goopState.goopReceivedDefinitionKeys.Count; i++)
            {
                GoopDefinitionKey key = goopState.goopReceivedDefinitionKeys[i];
                GoopDefinition definition = goopState.goopDefinitions[i];
                if (!CompatCustomGoopRegistry.IsWireKey(key.Name))
                {
                    GoopDefinitionCache.TryGetValue(key, out definition);
                    goopState.goopDefinitions[i] = definition;
                }
                if (definition != null) goopState.goopDefinitionByName[key.Name] = definition;
            }
        }

        private byte[] GoopDefinitionTableBytesOrBuild()
        {
            if (goopState.goopDefinitionTableBytes != null && !goopState.goopDefinitionsDirty) return goopState.goopDefinitionTableBytes;
            goopState.goopDefinitionTableBytes = BuildGoopDefinitionTable();
            goopState.goopDefinitionsDirty = false;
            goopState.goopDefinitionTablesBuilt++;
            return goopState.goopDefinitionTableBytes;
        }
    }
}
