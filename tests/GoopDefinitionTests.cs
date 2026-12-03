using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace UnityEngine
{
    public static class Resources
    {
        public static GoopDefinition[] Loaded = new GoopDefinition[0];
        public static int CatalogScans;
        public static T[] FindObjectsOfTypeAll<T>() where T : class { CatalogScans++; return Loaded as T[]; }
    }
    public static class Time { public static float unscaledTime; public static int frameCount; }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public int handle;
        public override int GetHashCode() { return handle; }
    }
    public static class SceneManager
    {
        public static int ActiveScene;
        public static Scene GetActiveScene() { return new Scene { handle = ActiveScene }; }
    }
}
public sealed class GoopDefinition
{
    public sealed class GoopDamageTypeInteraction
    { public int damageType, ignitionMode; public bool electrifiesGoop, freezesGoop; }
    private string definitionName;
    public int NameReads;
    public string name { get { NameReads++; return definitionName; } set { definitionName = value; } }
    public bool usesLifespan, damagesPlayers, damagesEnemies, isOily, eternal, CanBeIgnited,
        SelfIgnites, ignitionChangesLifetime, playerStepsChangeLifetime, fireBurnsEnemies,
        CanBeElectrified, CanBeFrozen;
    public float lifespan, fadePeriod, lifespanRadialReduction, damageToPlayers, delayBeforeDamageToPlayers,
        damagePerSecondtoEnemies, igniteSpreadTime, selfIgniteDelay, ignitedLifetime,
        playerStepsLifetime, fireDamageToPlayer, fireDamagePerSecondToEnemies,
        electrifiedDamageToPlayer, electrifiedDamagePerSecondToEnemies, electrifiedTime,
        freezeLifespan, freezeSpreadTime;
    public int damageTypes;
    public bool UsesGreenFire, AppliesSpeedModifier, AppliesSpeedModifierContinuously,
        AppliesDamageOverTime, DrainsAmmo, AppliesCharm, AppliesCheese;
    public float PercentAmmoDrainPerSecond;
    public GameActorFireEffect fireEffect;
    public GameActorSpeedEffect SpeedModifierEffect;
    public GameActorHealthEffect HealthModifierEffect;
    public GameActorCharmEffect CharmModifierEffect;
    public GameActorCheeseEffect CheeseModifierEffect;
    public List<GoopDamageTypeInteraction> goopDamageTypeInteractions;
}
public class GameActorEffect
{
    public bool AffectsPlayers, AffectsEnemies;
    public string effectIdentifier;
    public int resistanceType, stackMode;
    public float duration, maxStackedDuration;
}
public class GameActorSpeedEffect : GameActorEffect
{ public float SpeedMultiplier, CooldownMultiplier; public bool OnlyAffectPlayerWhenGrounded; }
public class GameActorHealthEffect : GameActorEffect
{ public float DamagePerSecondToEnemies; public bool ignitesGoops; }
public class GameActorFireEffect : GameActorHealthEffect { public bool IsGreenFire; }
public class GameActorCharmEffect : GameActorEffect {}
public class GameActorCheeseEffect : GameActorEffect
{ public float CheeseAmount, CheeseGoopRadius; public GoopDefinition CheeseGoop; }
public class UnknownGoopEffect : GameActorHealthEffect { public int ExtraDamage; }
public sealed class DeadlyDeadlyGoopManager { public GoopDefinition goopDefinition; }
public static class StaticReferenceManager
{
    public static List<DeadlyDeadlyGoopManager> AllGoops = new List<DeadlyDeadlyGoopManager>();
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private int goopInvalidDrops, goopDefinitionResolveMisses, goopDefinitionMismatches;
        private uint clientGoopBaselineId;
        private readonly List<int> clientGoopBaselineParts = new List<int>();
        private bool goopBaselineRequested;
        private int replayRequests;
        // #253: the table need bit is set by the product's success path; the needs themselves are
        // asserted by the convergence suite, this fixture only compiles the handler.
        private bool goopDefinitionTableNeed;
        private void NoteGoopDefinitionNeed() { }
        private void RequestGoopReplay(string reason) { replayRequests++; }
        private void LogBoth(string text) { Console.WriteLine(text); }
        private static int checks, failures;
        private static void Check(bool value, string label)
        {
            checks++; if (!value) failures++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + label);
        }
        private static void Case(string name, Action test)
        {
            try { test(); }
            catch (Exception e) { Check(false, name + " exception=" + e); }
        }
        private static GoopDefinition Definition(string name, bool harmful)
        { return new GoopDefinition { name = name, damagesPlayers = harmful, damageToPlayers = harmful ? 1f : 0f }; }
        private static EtgMultiplayerPlugin Client(params GoopDefinition[] loaded)
        {
            Resources.Loaded = loaded;
            Resources.CatalogScans = 0;
            StaticReferenceManager.AllGoops.Clear();
            goopDefinitionCatalogLoaded = false;
            Time.unscaledTime = 0;
            Time.frameCount++;
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.TickGoopDefinitionCatalog();
            return client;
        }
        private static void Distinguish(string label, Action<GoopDefinition> change)
        {
            GoopDefinition a = Definition("status", false), b = Definition("status", false);
            change(b);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            ushort first = host.GoopDefinitionIndexFor(a), second = host.GoopDefinitionIndexFor(b);
            EtgMultiplayerPlugin client = Client(b, a);
            client.HandleGoopDefinitions(host.BuildGoopDefinitionTable());
            Check(first != second && client.GoopDefinitionByIndex(first) == a
                && client.GoopDefinitionByIndex(second) == b, "status-identity-" + label);
        }
        private static void Allocation(string name, Func<ulong> work, long maxBytesPerCall)
        {
            var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            if (method == null) throw new InvalidOperationException("Per-thread allocation meter unavailable");
            var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
            ulong value = 0;
            for (int i = 0; i < 128; i++) value ^= work();
            var watch = new System.Diagnostics.Stopwatch();
            long before = allocated();
            watch.Start();
            for (int i = 0; i < 128; i++) value ^= work();
            watch.Stop();
            long bytes = allocated() - before;
            Console.WriteLine("ALLOCATION name=" + name + " calls=128 bytes=" + bytes
                + " elapsedTicks=" + watch.ElapsedTicks + " frequency=" + System.Diagnostics.Stopwatch.Frequency);
            Check(bytes <= 128 * maxBytesPerCall, "bounded-allocation-" + name);
            GC.KeepAlive(value);
        }
        private static GoopDefinition RichDefinition(string name)
        {
            var d = Definition(name, true);
            d.fireEffect = new GameActorFireEffect { DamagePerSecondToEnemies = 3, IsGreenFire = true };
            d.SpeedModifierEffect = new GameActorSpeedEffect { SpeedMultiplier = .75f };
            d.HealthModifierEffect = new GameActorHealthEffect { duration = 2.5f };
            d.CharmModifierEffect = new GameActorCharmEffect { AffectsEnemies = true };
            d.CheeseModifierEffect = new GameActorCheeseEffect { CheeseAmount = 8.25f };
            d.goopDamageTypeInteractions = new List<GoopDefinition.GoopDamageTypeInteraction>();
            for (int i = 0; i < 64; i++)
                d.goopDamageTypeInteractions.Add(new GoopDefinition.GoopDamageTypeInteraction {
                    damageType = i, ignitionMode = i % 3, electrifiesGoop = (i & 1) != 0 });
            return d;
        }
        private static void FingerprintProbes()
        {
            GoopDefinition simple = Definition("simple", false), rich = RichDefinition("rich");
            Allocation("simple", delegate { return GoopDefinitionFingerprint(simple); }, 256);
            Allocation("all-effects", delegate { return GoopDefinitionFingerprint(rich); }, 256);
            GoopDefinition root = RichDefinition("chain-0"), tail = root;
            for (int i = 1; i < 64; i++)
            {
                tail.CheeseModifierEffect.CheeseGoop = RichDefinition("chain-" + i);
                tail = tail.CheeseModifierEffect.CheeseGoop;
            }
            Allocation("chain64", delegate { return GoopDefinitionFingerprint(root); }, 2048);
            Console.WriteLine("FINGERPRINT chain64=" + GoopDefinitionFingerprint(root));
            tail.CheeseModifierEffect.CheeseGoop = root;
            Allocation("cycle64", delegate { return GoopDefinitionFingerprint(root); }, 2048);
            Console.WriteLine("FINGERPRINT cycle64=" + GoopDefinitionFingerprint(root));
            tail.CheeseModifierEffect.CheeseGoop = RichDefinition("overflow");
            Allocation("rejected65", delegate { return GoopDefinitionFingerprint(root); }, 2048);
            Check(GoopDefinitionFingerprint(root) == 0, "allocation-overflow-still-rejected");
            Allocation("null-exception", delegate { return GoopDefinitionFingerprint(null); }, 0);
            var host = new EtgMultiplayerPlugin();
            ushort index = host.GoopDefinitionIndexFor(rich);
            Allocation("registered-index", delegate { return host.GoopDefinitionIndexFor(rich); }, 256);
            Allocation("resolved-index", delegate { return host.GoopDefinitionByIndex(index) == rich ? 1UL : 0UL; }, 0);
            uint[] bits = { 0u, 0x80000000u, 1u, 0x3F800000u, 0x7F800000u, 0xFF800000u, 0x7FC00001u, 0x7FC00002u };
            foreach (uint value in bits)
            {
                rich.lifespan = BitConverter.ToSingle(BitConverter.GetBytes(value), 0);
                Console.WriteLine("FINGERPRINT float-" + value.ToString("X8") + "=" + GoopDefinitionFingerprint(rich));
            }
            Console.WriteLine("FINGERPRINT table=" + Convert.ToBase64String(host.BuildGoopDefinitionTable()));
        }
        public static int Main()
        {
            Case("bounded-status-graphs", delegate {
                GoopDefinition a = Definition("cycle", false), b = Definition("cycle", false);
                a.CheeseModifierEffect = new GameActorCheeseEffect { CheeseAmount = 1, CheeseGoop = a };
                b.CheeseModifierEffect = new GameActorCheeseEffect { CheeseAmount = 1, CheeseGoop = b };
                Check(GoopDefinitionFingerprint(a) != 0 && GoopDefinitionFingerprint(a) == GoopDefinitionFingerprint(b),
                    "self-reference-is-stable-and-terminates");
                b.CheeseModifierEffect.CheeseAmount = 2;
                Check(GoopDefinitionFingerprint(a) != GoopDefinitionFingerprint(b), "cycle-content-is-not-truncated");
                GoopDefinition root = Definition("root", false), tail = root;
                for (int i = 0; i < 64; i++)
                {
                    GoopDefinition next = Definition("nested" + i, false);
                    tail.CheeseModifierEffect = new GameActorCheeseEffect { CheeseGoop = next };
                    tail = next;
                }
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                Check(host.GoopDefinitionIndexFor(root) == ushort.MaxValue && host.goopDefinitions.Count == 0,
                    "oversized-reference-graph-does-not-register-partial-identity");
                GoopDefinition unknown = Definition("custom", false);
                unknown.HealthModifierEffect = new UnknownGoopEffect { ExtraDamage = 99 };
                Check(host.GoopDefinitionIndexFor(unknown) == ushort.MaxValue,
                    "unclassified-effect-subclass-fails-closed");
                Check(host.GoopDefinitionIndexFor(Definition(new string('x', GoopWire.MaxDefinitionName + 1), false))
                    == ushort.MaxValue, "oversized-name-is-not-silently-truncated");
            });
            Case("resolved-mutation", delegate {
                GoopDefinition original = Definition("changed", false);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                host.GoopDefinitionIndexFor(original);
                EtgMultiplayerPlugin client = Client(original);
                client.HandleGoopDefinitions(host.BuildGoopDefinitionTable());
                original.damageToPlayers = 99;
                Check(client.GoopDefinitionByIndex(0) == null, "mutated-resolved-reference-is-not-applied-under-old-identity");
            });
            Case("warm-frame-mutation", delegate {
                GoopDefinition original = RichDefinition("changed");
                GoopDefinition nested = Definition("nested", false);
                original.CheeseModifierEffect.CheeseGoop = nested;
                nested.CheeseModifierEffect = new GameActorCheeseEffect { CheeseGoop = original };
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                host.GoopDefinitionIndexFor(original);
                EtgMultiplayerPlugin client = Client(original);
                byte[] table = host.BuildGoopDefinitionTable();
                int readsBeforeBind = original.NameReads;
                client.HandleGoopDefinitions(table);
                Check(original.NameReads == readsBeforeBind, "table-binding-uses-index-without-verifying-live-content");
                Check(client.GoopDefinitionByIndex(0) == original, "cyclic-definition-resolves-before-mutation");
                int verifiedReads = original.NameReads;
                Check(verifiedReads == readsBeforeBind + 2, "first-use-fingerprints-exact-reference-once");
                nested.CheeseModifierEffect.CheeseGoop = nested;
                bool allBound = true;
                client.HandleGoopDefinitions(table);
                EtgMultiplayerPlugin anotherClient = new EtgMultiplayerPlugin();
                anotherClient.HandleGoopDefinitions(table);
                for (int i = 0; i < 64; i++) allBound &= client.GoopDefinitionByIndex(0) == original;
                Check(allBound && anotherClient.GoopDefinitionByIndex(0) == original && original.NameReads == verifiedReads,
                    "warm-intra-frame-lookups-reuse-verification-across-table-retries-and-peers");
                Time.frameCount++;
                Check(client.GoopDefinitionByIndex(0) == null && original.NameReads == verifiedReads + 2,
                    "next-frame-use-refingerprints-and-refuses-mutated-cycle-target");
                Check(client.GoopDefinitionByIndex(0) == null && original.NameReads == verifiedReads + 2,
                    "failed-verification-is-also-cached-within-frame");
                nested.CheeseModifierEffect.CheeseGoop = original;
                original.goopDamageTypeInteractions[63].freezesGoop = true;
                Time.frameCount++;
                Check(client.GoopDefinitionByIndex(0) == null, "mutated-damage-interaction-is-refused");
                original.goopDamageTypeInteractions[63].freezesGoop = false;
                original.SpeedModifierEffect.SpeedMultiplier = .5f;
                Time.frameCount++;
                Check(client.GoopDefinitionByIndex(0) == null, "mutated-status-effect-is-refused");
                original.SpeedModifierEffect.SpeedMultiplier = .75f;
                original.name = "renamed";
                Time.frameCount++;
                Check(client.GoopDefinitionByIndex(0) == null, "renamed-definition-is-refused");
                original.name = "changed";
                Time.frameCount++;
                Check(client.GoopDefinitionByIndex(0) == original, "restored-content-still-matches-original-identity");
            });
            Case("status-fields", delegate {
                Distinguish("green-fire", delegate(GoopDefinition d) { d.UsesGreenFire = true; });
                Distinguish("speed-enabled", delegate(GoopDefinition d) { d.AppliesSpeedModifier = true; });
                Distinguish("speed-continuous", delegate(GoopDefinition d) { d.AppliesSpeedModifierContinuously = true; });
                Distinguish("speed-content", delegate(GoopDefinition d) {
                    d.SpeedModifierEffect = new GameActorSpeedEffect { SpeedMultiplier = .5f, CooldownMultiplier = .7f };
                });
                Distinguish("health-enabled", delegate(GoopDefinition d) { d.AppliesDamageOverTime = true; });
                Distinguish("health-content", delegate(GoopDefinition d) {
                    d.HealthModifierEffect = new GameActorHealthEffect { DamagePerSecondToEnemies = 10, ignitesGoops = true };
                });
                Distinguish("ammo-enabled", delegate(GoopDefinition d) { d.DrainsAmmo = true; });
                Distinguish("ammo-rate", delegate(GoopDefinition d) { d.PercentAmmoDrainPerSecond = .2f; });
                Distinguish("charm-enabled", delegate(GoopDefinition d) { d.AppliesCharm = true; });
                Distinguish("charm-content", delegate(GoopDefinition d) {
                    d.CharmModifierEffect = new GameActorCharmEffect { duration = 7, stackMode = 1 };
                });
                Distinguish("cheese-enabled", delegate(GoopDefinition d) { d.AppliesCheese = true; });
                Distinguish("cheese-content", delegate(GoopDefinition d) {
                    d.CheeseModifierEffect = new GameActorCheeseEffect { CheeseAmount = 50, CheeseGoopRadius = 2 };
                });
                Distinguish("fire-content", delegate(GoopDefinition d) {
                    d.fireEffect = new GameActorFireEffect { DamagePerSecondToEnemies = 3, duration = 9 };
                });
                Distinguish("damage-interaction", delegate(GoopDefinition d) {
                    d.goopDamageTypeInteractions = new List<GoopDefinition.GoopDamageTypeInteraction> {
                        new GoopDefinition.GoopDamageTypeInteraction { damageType = 2, freezesGoop = true }
                    };
                });
            });
            Case("registered-mutation", delegate {
                GoopDefinition mutable = Definition("mutable", false);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                host.GoopDefinitionIndexFor(mutable);
                byte[] original = host.BuildGoopDefinitionTable();
                ulong originalHash = host.GoopDefinitionTableFingerprint();
                EtgMultiplayerPlugin missing = Client();
                missing.HandleGoopDefinitions(original);
                Check(missing.GoopDefinitionTableFingerprint() == originalHash,
                    "table-identity-survives-unresolved-catalog-slot");
                mutable.damagesPlayers = true;
                Check(host.GoopDefinitionTableFingerprint() == originalHash,
                    "table-identity-uses-frozen-registration-not-mutated-native-reference");
                ushort next = host.GoopDefinitionIndexFor(mutable);
                List<GoopDefinitionWire> before, after;
                GoopWireError error;
                GoopWire.ValidateDefinitions(original, ProtocolRevision, out before, out error);
                bool valid = GoopWire.ValidateDefinitions(host.BuildGoopDefinitionTable(), ProtocolRevision, out after, out error);
                Check(next == 1 && valid && after[0].contentHash == before[0].contentHash
                    && after[1].contentHash != before[0].contentHash, "registered-native-mutation-cannot-rewrite-old-wire-identity");
            });
            Case("same-name", delegate {
                GoopDefinition harmless = Definition("shared", false), harmful = Definition("shared", true);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                ushort a = host.GoopDefinitionIndexFor(harmless), b = host.GoopDefinitionIndexFor(harmful);
                Check(a != b, "same-name-different-content-has-distinct-host-index");
                Check(host.GoopDefinitionIndexFor(Definition("shared", false)) == a, "equivalent-content-reuses-host-index");
                EtgMultiplayerPlugin client = Client(harmful, harmless);
                client.HandleGoopDefinitions(host.BuildGoopDefinitionTable());
                Check(client.GoopDefinitionByIndex(a) == harmless && client.GoopDefinitionByIndex(b) == harmful,
                    "wire-table-resolves-content-not-first-loaded-name");
                byte[] duplicate = host.BuildGoopDefinitionTable();
                client.HandleGoopDefinitions(duplicate);
                Check(client.GoopDefinitionByIndex(a) == harmless && client.GoopDefinitionByIndex(b) == harmful,
                    "duplicate-table-preserves-definition-bindings");
                List<GoopDefinitionWire> parsed;
                GoopWireError error;
                Check(!GoopWire.ValidateDefinitions(duplicate, 115, out parsed, out error)
                    && error == GoopWireError.BadRevision, "old-revision-rejects-new-definition-semantics");
                duplicate[5] = 115;
                Check(!GoopWire.ValidateDefinitions(duplicate, ProtocolRevision, out parsed, out error)
                    && error == GoopWireError.BadRevision, "new-revision-rejects-old-definition-semantics");
                Check(ResolveGoopDefinition("shared") == null, "ambiguous-name-only-lookup-fails-closed");
                Check(Resources.CatalogScans == 1, "duplicate-tables-and-name-lookup-share-catalog");
                harmful.damagesPlayers = false;
                harmful.damageToPlayers = 0;
                Time.frameCount++;
                Check(ResolveGoopDefinition("shared") != null, "equal-content-is-not-name-ambiguity");
                GoopDefinition late = Definition("shared", true);
                Resources.Loaded = new[] { harmless, harmful, late };
                Time.unscaledTime = 2f;
                client.TickGoopDefinitionCatalog();
                Check(ResolveGoopDefinition("shared") == null, "late-same-name-content-is-ambiguous-after-refresh");
            });
            Case("one-shot-named-fire", delegate {
                Client();
                GoopDefinition effect = Definition("fresh-fire", true);
                effect.fireEffect = new GameActorFireEffect();
                Resources.Loaded = new[] { effect };
                GoopDefinition resolved = ResolveGoopDefinition(effect.name);
                Check(resolved != null && resolved.fireEffect == effect.fireEffect && Resources.CatalogScans == 2,
                    "one-shot-fire-resolves-newly-loaded-name-before-next-catalog-tick");
                Check(ResolveGoopDefinition(effect.name) == effect && Resources.CatalogScans == 2,
                    "one-shot-fire-warms-only-the-named-lookup");
                GoopDefinition replacement = Definition(effect.name, false);
                Resources.Loaded = new[] { replacement };
                effect.name = "old-fire";
                Time.frameCount++;
                Check(ResolveGoopDefinition(replacement.name) == replacement && Resources.CatalogScans == 3,
                    "one-shot-fire-replaces-stale-cached-name-on-same-hit");
                GoopDefinition managerOnly = Definition("manager-fire", true);
                StaticReferenceManager.AllGoops.Add(new DeadlyDeadlyGoopManager { goopDefinition = managerOnly });
                Check(ResolveGoopDefinition(managerOnly.name) == managerOnly, "one-shot-fire-resolves-manager-only-name");
                GoopDefinition other = Definition("ambiguous-fire", false);
                Resources.Loaded = new[] { other, Definition(other.name, true) };
                Check(ResolveGoopDefinition(other.name) == null, "cold-name-lookup-rejects-ambiguous-effects");
            });
            Case("missing", delegate {
                GoopDefinition absent = Definition("absent", true), known = Definition("known", false);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                host.GoopDefinitionIndexFor(absent); host.GoopDefinitionIndexFor(known);
                EtgMultiplayerPlugin client = Client(known);
                client.clientGoopBaselineParts.Add(1);
                byte[] table = host.BuildGoopDefinitionTable();
                client.HandleGoopDefinitions(table);
                Check(client.GoopDefinitionByIndex(0) == null && client.GoopDefinitionByIndex(1) == known,
                    "missing-definition-keeps-slot-and-does-not-substitute");
                Check(client.goopBaselineRequested && client.replayRequests == 1,
                    "table-after-baseline-parts-requests-missing-begin");
                Resources.Loaded = new[] { known, absent };
                for (int i = 0; i < 8; i++) client.HandleGoopDefinitions(table);
                client.TickGoopDefinitionCatalog();
                Check(Resources.CatalogScans == 1 && client.GoopDefinitionByIndex(0) == null,
                    "missing-entries-do-not-rescan-on-table-receive");
                Time.unscaledTime = 2f;
                client.HandleGoopDefinitions(table);
                Check(Resources.CatalogScans == 1, "receive-does-not-refresh-even-after-retry-interval");
                client.TickGoopDefinitionCatalog();
                Check(client.GoopDefinitionByIndex(0) == absent, "late-catalog-can-resolve-missing-slot");
                Check(Resources.CatalogScans == 2, "one-work-tick-rescan-resolves-all-misses");
                EtgMultiplayerPlugin anotherClient = new EtgMultiplayerPlugin();
                anotherClient.HandleGoopDefinitions(table);
                Check(Resources.CatalogScans == 2 && anotherClient.GoopDefinitionByIndex(0) == absent,
                    "catalog-is-shared-across-peer-instances");
            });
            Case("floor-catalog", delegate {
                GoopDefinition first = Definition("floor-first", false), last = Definition("floor-last", true);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                host.GoopDefinitionIndexFor(last);
                EtgMultiplayerPlugin client = Client(first);
                UnityEngine.SceneManagement.SceneManager.ActiveScene++;
                Resources.Loaded = new GoopDefinition[0];
                StaticReferenceManager.AllGoops.Add(new DeadlyDeadlyGoopManager { goopDefinition = last });
                client.HandleGoopDefinitions(host.BuildGoopDefinitionTable());
                Check(Resources.CatalogScans == 1 && client.GoopDefinitionByIndex(0) == null,
                    "new-floor-table-stages-identity-without-scanning-in-receive");
                client.TickGoopDefinitionCatalog();
                Check(Resources.CatalogScans == 2 && client.GoopDefinitionByIndex(0) == last,
                    "floor-change-reindexes-manager-definitions-without-waiting-for-retry");
                Check(ResolveGoopDefinition("floor-first") == null, "floor-change-drops-obsolete-catalog-entry");
            });
            Case("capacity", delegate {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                for (int i = 0; i < GoopWire.MaxDefinitions; i++) host.GoopDefinitionIndexFor(Definition("g" + i, false));
                Check(host.GoopDefinitionIndexFor(Definition("overflow", true)) == ushort.MaxValue,
                    "definition-capacity-rejects-overflow");
            });
            Case("table-migration", delegate {
                GoopDefinition first = Definition("first", false), second = Definition("second", true);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                host.GoopDefinitionIndexFor(first);
                byte[] old = host.BuildGoopDefinitionTable();
                host.GoopDefinitionIndexFor(second);
                EtgMultiplayerPlugin client = Client(first, second);
                client.HandleGoopDefinitions(host.BuildGoopDefinitionTable());
                client.HandleGoopDefinitions(old);
                Check(client.GoopDefinitionByIndex(1) == second, "reordered-short-table-cannot-remove-live-index");
                client = Client(first, second);
                client.HandleGoopDefinitions(host.BuildGoopDefinitionTable());
                EtgMultiplayerPlugin conflict = new EtgMultiplayerPlugin();
                conflict.GoopDefinitionIndexFor(second); conflict.GoopDefinitionIndexFor(first);
                client.HandleGoopDefinitions(conflict.BuildGoopDefinitionTable());
                Check(client.GoopDefinitionByIndex(0) == first && client.GoopDefinitionByIndex(1) == second,
                    "conflicting-table-cannot-remap-live-index");
                client = Client(first, second);
                client.HandleGoopDefinitions(host.BuildGoopDefinitionTable());
                byte[] malformed = host.BuildGoopDefinitionTable();
                malformed[GoopWire.DefinitionsHeaderSize] = 3;
                client.HandleGoopDefinitions(malformed);
                Check(client.GoopDefinitionByIndex(0) == first && client.GoopDefinitionByIndex(1) == second,
                    "nonsequential-table-rejection-is-atomic");
                byte[] noFingerprint = host.BuildGoopDefinitionTable();
                Array.Clear(noFingerprint, GoopWire.DefinitionsHeaderSize + 6, 8);
                client = Client(first, second);
                client.HandleGoopDefinitions(noFingerprint);
                Check(client.goopDefinitionMismatches == 1 && client.goopDefinitions.Count == 0,
                    "vanilla-wire-identity-cannot-use-name-only-resolution");
            });
            Case("null", delegate {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                Check(host.GoopDefinitionIndexFor(null) == ushort.MaxValue && host.goopDefinitions.Count == 0,
                    "null-definition-cannot-poison-table");
            });
            Case("fingerprint-allocation-and-bit-identity", FingerprintProbes);
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
