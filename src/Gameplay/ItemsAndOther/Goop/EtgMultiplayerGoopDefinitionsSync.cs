using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using GoopDefinitionKey = EtgMultiplayer.EtgMultiplayerPlugin.GoopDefinitionKey;

namespace EtgMultiplayer
{
    internal static class GoopDefinitionCatalog
    {
        // The plugin owns these process-wide caches; refreshes rebind only the ticking session.
        internal static void TickCatalog(EtgMultiplayerGoopState goopState,
            Dictionary<GoopDefinitionKey, GoopDefinition> byIdentity,
            Dictionary<string, List<GoopDefinition>> byName, ref bool loaded, ref int cachedScene,
            ref bool refreshPending, ref float retryAt)
        {
            int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetHashCode();
            float now = Time.unscaledTime;
            if (loaded && scene == cachedScene
                && (!refreshPending || now < retryAt)) return;
            loaded = true;
            cachedScene = scene;
            refreshPending = false;
            retryAt = now + 2f;

            byIdentity.Clear();
            byName.Clear();
            GoopDefinition[] resources = Resources.FindObjectsOfTypeAll<GoopDefinition>();
            HashSet<GoopDefinition> seen = new HashSet<GoopDefinition>(resources);
            List<DeadlyDeadlyGoopManager> allGoops = StaticReferenceManager.AllGoops;
            if (allGoops != null)
                foreach (DeadlyDeadlyGoopManager manager in allGoops)
                    if (manager != null && seen.Add(manager.goopDefinition))
                        IndexGoopCatalogEntry(manager.goopDefinition, byIdentity, byName);
            foreach (GoopDefinition definition in resources) IndexGoopCatalogEntry(definition, byIdentity, byName);
            if (goopState.goopReceivedDefinitionKeys.Count == 0) return;
            goopState.goopDefinitionByName.Clear();
            for (int i = 0; i < goopState.goopReceivedDefinitionKeys.Count; i++)
            {
                GoopDefinitionKey key = goopState.goopReceivedDefinitionKeys[i];
                GoopDefinition definition = goopState.goopDefinitions[i];
                if (!CompatCustomGoopRegistry.IsWireKey(key.Name))
                {
                    byIdentity.TryGetValue(key, out definition);
                    goopState.goopDefinitions[i] = definition;
                }
                if (definition != null) goopState.goopDefinitionByName[key.Name] = definition;
            }
        }

        private static void IndexGoopCatalogEntry(GoopDefinition definition,
            Dictionary<GoopDefinitionKey, GoopDefinition> byIdentity,
            Dictionary<string, List<GoopDefinition>> byName)
        {
            if (definition == null) return;
            string name = definition.name;
            if (string.IsNullOrEmpty(name) || CompatCustomGoopRegistry.IsWireKey(name)) return;
            ulong hash = EtgMultiplayerPlugin.GoopDefinitionFingerprint(definition);
            if (hash != 0) byIdentity[new GoopDefinitionKey(name, hash)] = definition;
            List<GoopDefinition> entries;
            if (!byName.TryGetValue(name, out entries))
                byName.Add(name, entries = new List<GoopDefinition>());
            entries.Add(definition);
        }

        internal static GoopDefinition Resolve(string key, ulong contentHash,
            Dictionary<GoopDefinitionKey, GoopDefinition> byIdentity,
            Dictionary<string, List<GoopDefinition>> byName, ref bool refreshPending)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (contentHash != 0)
            {
                GoopDefinition cached;
                if (byIdentity.TryGetValue(new GoopDefinitionKey(key, contentHash), out cached) && cached != null)
                    return cached;
                refreshPending = true;
                return null;
            }

            if (CompatCustomGoopRegistry.IsWireKey(key)) return null;
            List<GoopDefinition> entries;
            byName.TryGetValue(key, out entries);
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
                    if (entries.Count != 0) byName[key] = entries;
                }
                GoopDefinition result = null;
                ulong resolvedHash = 0;
                foreach (GoopDefinition definition in entries)
                {
                    if (definition == null) continue;
                    GoopDefinitionKey identity = EtgMultiplayerPlugin.VerifyGoopDefinitionForFrame(definition);
                    if (identity.Name != key || identity.Content == 0) continue;
                    if (result != null && resolvedHash != identity.Content)
                    {
                        refreshPending = true;
                        return null;
                    }
                    result = definition;
                    resolvedHash = identity.Content;
                }
                if (result != null) return result;
            }
            refreshPending = true;
            return null;
        }

        internal static GoopDefinitionKey VerifyForFrame(GoopDefinition definition,
            Dictionary<GoopDefinition, GoopDefinitionKey> verified, ref int verifiedFrame)
        {
            int frame = Time.frameCount;
            if (frame != verifiedFrame)
            {
                verifiedFrame = frame;
                verified.Clear();
            }
            GoopDefinitionKey identity;
            if (!verified.TryGetValue(definition, out identity))
            {
                identity = new GoopDefinitionKey(definition.name, EtgMultiplayerPlugin.GoopDefinitionFingerprint(definition));
                verified.Add(definition, identity);
            }
            return identity;
        }

        private static CompatCustomGoopRegistry ActiveCustomGoops(EtgMultiplayerGoopState goopState)
        {
            return goopState.goopCustomRegistry ?? CompatApi.CustomGoops;
        }

        // Custom definitions bind by stable registration key, never by a local
        // Unity asset/clone name. Both paths share the same gameplay projection.
        internal static ulong Fingerprint(GoopDefinition definition, bool includeAssetNames,
            ref List<GoopDefinition> path)
        {
            if (definition == null) return 0;
            uint hash = 2166136261u;
            List<GoopDefinition> visited = path ?? (path = new List<GoopDefinition>());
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

        internal static uint MixBits(uint hash, uint value)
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
        internal static ushort IndexFor(EtgMultiplayerGoopState goopState, GoopDefinition definition)
        {
            if (definition == null) return ushort.MaxValue;
            string name;
            ulong contentHash;
            CompatCustomGoopRegistry custom = ActiveCustomGoops(goopState);
            if (!custom.TryGetWireIdentity(definition, out name, out contentHash))
            {
                // A changed registration must not silently fall back to a vanilla name.
                if (custom.TryGetKey(definition, out name)) return ushort.MaxValue;
                name = definition.name;
                if (string.IsNullOrEmpty(name) || CompatCustomGoopRegistry.IsWireKey(name))
                    return ushort.MaxValue;
                contentHash = EtgMultiplayerPlugin.GoopDefinitionFingerprint(definition);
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
            goopState.Capture.InvalidateDefinitions();
            return index;
        }

        internal static GoopDefinition ByIndex(EtgMultiplayerGoopState goopState, ushort index,
            ref bool refreshPending)
        {
            if (index >= goopState.goopDefinitions.Count) return null;
            List<GoopDefinitionKey> keys = goopState.goopReceivedDefinitionKeys.Count != 0
                ? goopState.goopReceivedDefinitionKeys : goopState.goopRegisteredDefinitionKeys;
            if (index >= keys.Count) return null;
            GoopDefinition definition = goopState.goopDefinitions[index];
            GoopDefinitionKey identity = keys[index];
            if (definition == null) return null;
            if (CompatCustomGoopRegistry.IsWireKey(identity.Name))
                return ActiveCustomGoops(goopState).MatchesWireIdentity(definition, identity.Name, identity.Content)
                    ? definition : null;
            if (EtgMultiplayerPlugin.VerifyGoopDefinitionForFrame(definition).Equals(identity)) return definition;
            if (goopState.goopReceivedDefinitionKeys.Count != 0) refreshPending = true;
            return null;
        }

        internal static byte[] BuildTable(EtgMultiplayerGoopState goopState, byte revision)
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
            return GoopWire.BuildDefinitions(table, revision);
        }

        // The client resolves a name against its own content: the name hash is
        // checked, so a truncated or aliased name cannot silently bind to a
        // different definition.
        internal static bool AcceptTable(EtgMultiplayerPlugin host, EtgMultiplayerGoopState goopState,
            byte[] packet, byte revision)
        {
            List<GoopDefinitionWire> table;
            GoopWireError error;
            if (!GoopWire.ValidateDefinitions(packet, revision, out table, out error))
            {
                goopState.Capture.RejectInvalid();
                host.NoteCatalogDefinitionNeed();
                return false;
            }
            if (table.Count < goopState.goopReceivedDefinitionKeys.Count) { goopState.Capture.RejectInvalid(); return false; }
            for (int i = 0; i < table.Count; i++)
            {
                GoopDefinitionKey identity = new GoopDefinitionKey(table[i].name, table[i].contentHash);
                if (table[i].index != i || (i < goopState.goopReceivedDefinitionKeys.Count
                    && !goopState.goopReceivedDefinitionKeys[i].Equals(identity)))
                { goopState.Capture.RejectInvalid(); return false; }
            }
            List<GoopDefinition> resolved = new List<GoopDefinition>(table.Count);
            for (int i = 0; i < table.Count; i++)
            {
                if (CompatCustomGoopRegistry.IsWireKey(table[i].name))
                {
                    GoopDefinition customDef;
                    CompatCustomGoopResolveResult customStatus =
                        ActiveCustomGoops(goopState).TryResolveWireEntry(table[i].name, table[i].contentHash, out customDef);
                    if (customStatus == CompatCustomGoopResolveResult.InvalidKey)
                    {
                        goopState.Capture.RejectInvalid();
                        host.NoteCatalogDefinitionNeed();
                        return false;
                    }
                    if (customStatus == CompatCustomGoopResolveResult.HashMismatch)
                    {
                        goopState.goopDefinitionMismatches++;
                        host.NoteCatalogDefinitionNeed();
                        host.LogGoopCatalog("Goop definition table refused: custom gameplay/hash version mismatch for '" + table[i].name + "'");
                        return false;
                    }
                    if (customStatus == CompatCustomGoopResolveResult.Unregistered)
                    {
                        resolved.Add(null);
                        if (goopState.goopDefinitionResolveMisses < 8)
                        {
                            goopState.goopDefinitionResolveMisses++;
                            host.LogGoopCatalog("Goop definition table entry UNREGISTERED custom key: index=" + i.ToString()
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
                    host.NoteCatalogDefinitionNeed();
                    host.LogGoopCatalog("Goop definition table refused: missing fingerprint for '" + table[i].name + "'");
                    return false;
                }
                GoopDefinition definition = EtgMultiplayerPlugin.ResolveGoopDefinition(table[i].name, table[i].contentHash);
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
                        host.LogGoopCatalog("Goop definition table entry UNRESOLVED: index=" + i.ToString()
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
            goopState.Capture.AcceptDefinitions();
            goopState.goopDefinitionTablesReceived++;
            goopState.Capture.ClearDefinitionNeed();
            return true;
        }

        // Sent on a floor's first ops and whenever a new definition enters the
        // table, so a client joining mid-floor can still resolve every op.
        internal static void SendPending(EtgMultiplayerPlugin host, EtgMultiplayerGoopState goopState)
        {
            // #256: the handler only marks the need.  The table bytes are built once per version and
            // the same datagram answers every peer that asks while the version is current.
            if (!goopState.Capture.DefinitionsDirty && !goopState.Capture.DefinitionResendPending) return;
            if (goopState.goopDefinitions.Count == 0) { goopState.Capture.ClearDefinitionResend(); return; }
            bool wasDirty = goopState.Capture.DefinitionsDirty;
            goopState.Capture.BroadcastDefinitions(host);
            if (wasDirty) goopState.goopDefinitionTablesSent++;
            if (goopState.Capture.DefinitionResendPending)
            {
                goopState.goopDefinitionResends++;
                goopState.Capture.ClearDefinitionResend();
            }
        }
    }
}
