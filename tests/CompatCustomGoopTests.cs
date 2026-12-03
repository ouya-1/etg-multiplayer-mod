using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace UnityEngine
{
    public static class Resources
    {
        public static GoopDefinition[] Loaded = new GoopDefinition[0];
        public static T[] FindObjectsOfTypeAll<T>() where T : class { return Loaded as T[]; }
    }
    public static class Time { public static float unscaledTime; public static int frameCount; }
}

namespace UnityEngine.SceneManagement
{
    public struct Scene { public override int GetHashCode() { return 0; } }
    public static class SceneManager
    {
        public static Scene GetActiveScene() { return new Scene(); }
    }
}

public sealed class GoopDefinition
{
    public sealed class GoopDamageTypeInteraction
    {
        public int damageType, ignitionMode;
        public bool electrifiesGoop, freezesGoop;
    }
    public string name;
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
{
    public float SpeedMultiplier, CooldownMultiplier;
    public bool OnlyAffectPlayerWhenGrounded;
}

public class GameActorHealthEffect : GameActorEffect
{
    public float DamagePerSecondToEnemies;
    public bool ignitesGoops;
}

public class GameActorFireEffect : GameActorHealthEffect
{
    public bool IsGreenFire;
}

public class GameActorCharmEffect : GameActorEffect { }

public class GameActorCheeseEffect : GameActorEffect
{
    public float CheeseAmount, CheeseGoopRadius;
    public GoopDefinition CheeseGoop;
}

public class CustomModGoopEffect : GameActorHealthEffect
{
    public int CustomModTag;
}

public class GameActor { }
public class PlayerController : GameActor { }

public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsFoyer;
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer;
}

public sealed class DeadlyDeadlyGoopManager
{
    public GoopDefinition goopDefinition;
}

public static class StaticReferenceManager
{
    public static List<DeadlyDeadlyGoopManager> AllGoops = new List<DeadlyDeadlyGoopManager>();
}

namespace EtgMultiplayer
{
#if BASELINE_CONTROL
    // Baseline e1dee0ab has no CompatApi custom goop API. This stub lets the exact same
    // test cases compile and fail behaviorally against baseline e1dee0ab.
    public static partial class CompatApi
    {
        internal static readonly CompatCustomGoopRegistry CustomGoops = new CompatCustomGoopRegistry();
        public static bool RegisterGoop(string key, GoopDefinition definition) { return false; }
        public static bool TryGetGoopKey(GoopDefinition definition, out string key) { key = null; return false; }
        public static bool TryResolveGoop(string key, out GoopDefinition definition) { definition = null; return false; }
    }

    internal sealed class CompatCustomGoopRegistry
    {
        internal const string WirePrefix = "compat:";
        internal const int MaxKeyBytes = GoopWire.MaxDefinitionName - 7;
        internal int Count { get { return 0; } }
        internal bool Register(string key, GoopDefinition definition) { return false; }
        internal bool TryGetKey(GoopDefinition definition, out string key) { key = null; return false; }
        internal bool TryResolve(string key, out GoopDefinition definition) { definition = null; return false; }
        internal bool TryGetWireIdentity(GoopDefinition definition, out string wireName, out ulong contentHash)
        { wireName = null; contentHash = 0UL; return false; }
        internal bool MatchesWireIdentity(GoopDefinition definition, string wireName, ulong contentHash) { return false; }
        internal static ulong ComputeWireContentHash(string key) { return 1UL; }
        internal void Clear() { }
    }
#endif

    public struct GoopNativeCell
    {
        public bool occupied;
        public byte definitionIndex;
        public byte stateFlags;
        public byte strength;
        public bool isOnFire, isElectrified, isFrozen, eternal, selfIgnites, hasFireIntro, lifespanOverridden;
        public float remainingLifespan, remainingFireTimer, remainingElectrifiedTime, remainingFreezeTimer,
            remainingTimeTilSelfIgnition, totalOnFireTime;
        public bool hasPlayedFireOutro;
        public int sourceId;
        public uint frameGooped;
    }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const int MaxPeers = 4;

        private bool sessionStarted = true;
        private bool hosting;
        private int mySlot = 1;
        private bool applyingNetworkGoop;
        private bool goopNativeInstalling;

        private long goopInvalidDrops, goopDefinitionResolveMisses, goopDefinitionMismatches,
            goopUnknownDefinitions, goopBaselineUnknownLogged;
        private uint clientGoopBaselineId;
        private readonly List<int> clientGoopBaselineParts = new List<int>();
        private bool goopBaselineRequested;
        private bool goopDefinitionTableNeed;
        private int replayRequests;

        private GoopDefinition[] goopBaselineClaimDefinitions;
        private bool[] goopBaselineClaimDefinitionValid;
        private DeadlyDeadlyGoopManager[] goopBaselineClaimManagers;
        private long goopBaselineClaimDefinitionTables;

        private void NoteGoopDefinitionNeed() { goopDefinitionTableNeed = true; }
        private void RequestGoopReplay(string reason) { replayRequests++; }
        private void LogBoth(string text) { Console.WriteLine(text); }

        private static int checks, failures;

        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
        }

        private static void Case(string name, Action test)
        {
            try { test(); }
            catch (Exception e) { Check(false, name + " exception=" + e); }
        }

        private static GoopDefinition MakeGoop(string name, bool harmful, float damage)
        {
            return new GoopDefinition
            {
                name = name,
                damagesPlayers = harmful,
                damageToPlayers = damage,
                usesLifespan = true,
                lifespan = 8f,
                fadePeriod = 1f
            };
        }

        private static EtgMultiplayerPlugin MakePeer(bool isHost, CompatCustomGoopRegistry registry,
            params GoopDefinition[] loaded)
        {
            Resources.Loaded = loaded;
            StaticReferenceManager.AllGoops.Clear();
#if BASELINE_CONTROL
            GoopDefinitionCache.Clear();
#else
            goopDefinitionCatalogLoaded = false;
#endif
            EtgMultiplayerPlugin peer = new EtgMultiplayerPlugin();
            peer.hosting = isHost;
            peer.sessionStarted = true;
            peer.mySlot = isHost ? 0 : 1;
#if !BASELINE_CONTROL
            peer.goopCustomRegistry = registry;
            Time.frameCount++;
            peer.TickGoopDefinitionCatalog();
#endif
            return peer;
        }

        private static byte[] BuildForgedDefinitionPacket(ushort index, string wireName, ulong contentHash)
        {
            GoopDefinitionWire entry = new GoopDefinitionWire();
            entry.index = index;
            entry.name = wireName;
            entry.nameBytes = Encoding.UTF8.GetBytes(wireName);
            entry.nameHash = GoopWire.StableStringHash(wireName);
            entry.contentHash = contentHash;
            return GoopWire.BuildDefinitions(new List<GoopDefinitionWire> { entry }, ProtocolRevision);
        }

        private static void TestRegisterAndLookup()
        {
            CompatApi.CustomGoops.Clear();
            GoopDefinition acid = MakeGoop("AcidAsset", true, 1f);
            GoopDefinition acidUpper = MakeGoop("AcidUpperAsset", true, 2f);

            Check(CompatApi.RegisterGoop("mod_a:acid", acid), "compatapi-register-valid-key");
            Check(CompatApi.RegisterGoop("mod_a:acid", acid), "compatapi-register-idempotent-same-pair");
            Check(CompatApi.RegisterGoop("mod_a:Acid", acidUpper), "compatapi-register-ordinal-case-distinct");

            string key;
            Check(CompatApi.TryGetGoopKey(acid, out key) && key == "mod_a:acid", "compatapi-try-get-key");
            GoopDefinition resolved;
            Check(CompatApi.TryResolveGoop("mod_a:acid", out resolved) && ReferenceEquals(resolved, acid),
                "compatapi-try-resolve-key");
            Check(CompatApi.TryResolveGoop("mod_a:Acid", out resolved) && ReferenceEquals(resolved, acidUpper),
                "compatapi-try-resolve-ordinal-case");
            CompatApi.CustomGoops.Clear();
        }

        private static void TestReverseOrderOpsAndBaseline()
        {
            // Host and client register the same external keys in opposite order, with different
            // Unity asset names and custom GameActorEffect subclasses.
            CompatCustomGoopRegistry hostReg = new CompatCustomGoopRegistry();
            CompatCustomGoopRegistry clientReg = new CompatCustomGoopRegistry();

            GoopDefinition hostAcid = MakeGoop("HostAcidAsset", true, 1.5f);
            hostAcid.HealthModifierEffect = new CustomModGoopEffect { CustomModTag = 42, duration = 3f };
            GoopDefinition hostTar = MakeGoop("", false, 0f); // empty Unity name on host
            GoopDefinition hostFire = MakeGoop("Fire Goop", true, 0.5f);

            GoopDefinition clientAcid = MakeGoop("ClientAcidDifferentName", true, 1.5f);
            clientAcid.HealthModifierEffect = new CustomModGoopEffect { CustomModTag = 99, duration = 3f };
            GoopDefinition clientTar = MakeGoop("ClientTarAsset", false, 0f);
            GoopDefinition clientFire = MakeGoop("Fire Goop", true, 0.5f);

            bool h1 = hostReg.Register("mod_a:acid", hostAcid);
            bool h2 = hostReg.Register("mod_b:tar", hostTar);
            // Reverse registration order on client!
            bool c1 = clientReg.Register("mod_b:tar", clientTar);
            bool c2 = clientReg.Register("mod_a:acid", clientAcid);
            Check(h1 && h2 && c1 && c2, "reverse-order-registration-succeeds");

            EtgMultiplayerPlugin host = MakePeer(true, hostReg, hostFire);
            // Host encounters tar first, then vanilla Fire Goop, then acid.
            ushort idxTar = host.GoopDefinitionIndexFor(hostTar);
            ushort idxFire = host.GoopDefinitionIndexFor(hostFire);
            ushort idxAcid = host.GoopDefinitionIndexFor(hostAcid);
            Check(idxTar == 0 && idxFire == 1 && idxAcid == 2, "host-indexes-custom-and-vanilla-goops");

            byte[] defTable = host.BuildGoopDefinitionTable();
            ulong hostTableHash = host.GoopDefinitionTableFingerprint();

            EtgMultiplayerPlugin client = MakePeer(false, clientReg, clientFire);
            client.HandleGoopDefinitions(defTable);

            Check(ReferenceEquals(client.GoopDefinitionByIndex(idxTar), clientTar),
                "reverse-order-client-resolves-tar");
            Check(ReferenceEquals(client.GoopDefinitionByIndex(idxFire), clientFire),
                "reverse-order-client-resolves-vanilla-fire");
            Check(ReferenceEquals(client.GoopDefinitionByIndex(idxAcid), clientAcid),
                "reverse-order-client-resolves-acid");
            Check(client.GoopDefinitionTableFingerprint() == hostTableHash,
                "baseline-table-fingerprint-matches-across-peers");

            // 1) Incremental Ops (MsgGoopOps 0x48)
            List<GoopOpWire> sendOps = new List<GoopOpWire>
            {
                new GoopOpWire
                {
                    opId = 1UL, tick = 10u, remainingTicks = 250u,
                    definitionIndex = idxAcid, sourceCauseId = GoopWire.EncodeSourceCause(7),
                    kind = GoopWire.OpCircle, ax = 12f, ay = 14f, bx = 2.5f
                },
                new GoopOpWire
                {
                    opId = 2UL, tick = 10u, remainingTicks = GoopWire.EternalRemainingTicks,
                    definitionIndex = idxTar, sourceCauseId = GoopWire.EncodeSourceCause(GoopWire.SourceCauseNone),
                    kind = GoopWire.OpLine, ax = 2f, ay = 3f, bx = 6f, by = 7f, cx = 1.25f
                },
                new GoopOpWire
                {
                    opId = 3UL, tick = 11u, remainingTicks = 200u,
                    definitionIndex = idxFire, sourceCauseId = GoopWire.EncodeSourceCause(9),
                    kind = GoopWire.OpCircle, ax = 20f, ay = 22f, bx = 1.5f
                }
            };
            byte[] opsPacket = GoopWire.BuildOps(sendOps, 1u, 11u, false, ProtocolRevision);
            uint seq;
            List<GoopOpWire> recvOps;
            GoopWireError opsErr;
            bool opsValid = GoopWire.TryReadOps(opsPacket, ProtocolRevision, client.goopDefinitions.Count,
                out seq, out recvOps, out opsErr);
            Check(opsValid && opsErr == GoopWireError.None && recvOps.Count == 3
                && ReferenceEquals(client.GoopDefinitionByIndex(recvOps[0].definitionIndex), clientAcid)
                && ReferenceEquals(client.GoopDefinitionByIndex(recvOps[1].definitionIndex), clientTar)
                && ReferenceEquals(client.GoopDefinitionByIndex(recvOps[2].definitionIndex), clientFire),
                "incremental-ops-resolve-exact-custom-and-vanilla-goop");

            // 2) Baseline Restore (MsgGoopBaselineBegin 0x4D + MsgGoopChunk 0x4E + MsgGoopBaselineEnd 0x4F)
            byte[] beginPacket = GoopWire.BuildBaselineBegin(101u, 50u, 1, hostTableHash, 3, ProtocolRevision, 3UL);
            uint bId, bTick;
            int bChunks;
            GoopWireError bErr;
            Check(GoopWire.ValidateBaselineBegin(beginPacket, ProtocolRevision, out bId, out bTick, out bChunks, out bErr)
                && bId == 101u && bChunks == 1 && GoopWire.ReadUInt64(beginPacket, 16) == client.GoopDefinitionTableFingerprint(),
                "baseline-begin-validates-custom-goop-table-hash");

            GoopCellRecord cellTar = new GoopCellRecord { definitionIndex = (byte)idxTar, strength = 255, remainingLife = 300 };
            GoopCellRecord cellFire = new GoopCellRecord { definitionIndex = (byte)idxFire, strength = 200, remainingLife = 250 };
            GoopCellRecord cellAcid = new GoopCellRecord { definitionIndex = (byte)idxAcid, strength = 255, remainingLife = 400 };
            byte[] r0 = GoopWire.EncodeCellRun(cellTar, 1);
            byte[] r1 = GoopWire.EncodeCellRun(cellFire, 1);
            byte[] r2 = GoopWire.EncodeCellRun(cellAcid, 1);
            byte[] payload = new byte[r0.Length + r1.Length + r2.Length];
            Array.Copy(r0, 0, payload, 0, r0.Length);
            Array.Copy(r1, 0, payload, r0.Length, r1.Length);
            Array.Copy(r2, 0, payload, r0.Length + r1.Length, r2.Length);

            byte[] chunkPacket = GoopWire.BuildChunk(101u, 0, 1, 2, -3, 1u, 42, 3, payload, ProtocolRevision);
            GoopChunkWire parsedChunk;
            List<GoopCellRecord> parsedCells;
            bool chunkValid = GoopWire.ValidateChunk(chunkPacket, ProtocolRevision, 101u,
                client.goopDefinitions.Count, out parsedChunk, out parsedCells, out bErr);
            Check(chunkValid && parsedCells.Count == 3 && parsedChunk.chunkX == 2 && parsedChunk.chunkY == -3
                && parsedChunk.roomId == 42, "baseline-chunk-preserves-grid-and-room");

            GoopNativeCell n0, n1, n2;
            bool c0Ok = client.GoopWireCellToNative(parsedCells[0], out n0);
            bool c1Ok = client.GoopWireCellToNative(parsedCells[1], out n1);
            bool c2Ok = client.GoopWireCellToNative(parsedCells[2], out n2);
            Check(c0Ok && c1Ok && c2Ok
                && ReferenceEquals(client.GoopDefinitionByIndexForClaim(n0.definitionIndex), clientTar)
                && ReferenceEquals(client.GoopDefinitionByIndexForClaim(n1.definitionIndex), clientFire)
                && ReferenceEquals(client.GoopDefinitionByIndexForClaim(n2.definitionIndex), clientAcid),
                "baseline-restore-resolves-exact-custom-and-vanilla-goop");

            List<GoopChunkHash> hashes = new List<GoopChunkHash>
            {
                new GoopChunkHash
                {
                    chunkX = parsedChunk.chunkX, chunkY = parsedChunk.chunkY,
                    partIndex = 0, partCount = 1, revision = 1u,
                    payloadHash = GoopWire.Fnv1a(payload, 0, payload.Length)
                }
            };
            uint agg = GoopWire.AggregateChunkHash(hashes);
            byte[] endPacket = GoopWire.BuildBaselineEnd(101u, agg, ProtocolRevision);
            Check(GoopWire.ValidateBaselineEnd(endPacket, ProtocolRevision, 101u, agg, out bErr),
                "baseline-end-validates-aggregate");
        }

        private static void TestMissingKeyExplicitRefusalNoGuessing()
        {
            CompatCustomGoopRegistry hostReg = new CompatCustomGoopRegistry();
            CompatCustomGoopRegistry clientReg = new CompatCustomGoopRegistry();

            // Host registers a custom goop whose Unity name and properties are IDENTICAL to vanilla Poison Goop.
            GoopDefinition hostCustomPoison = MakeGoop("Poison Goop", true, 0.5f);
            GoopDefinition hostVanillaFire = MakeGoop("Fire Goop", true, 0.5f);
            bool regOk = hostReg.Register("mod_x:poison_plus", hostCustomPoison);
            Check(regOk, "missing-key-host-registers-custom-goop");

            EtgMultiplayerPlugin host = MakePeer(true, hostReg, hostVanillaFire);
            ushort idxFire = host.GoopDefinitionIndexFor(hostVanillaFire);
            ushort idxCustom = host.GoopDefinitionIndexFor(hostCustomPoison);
            byte[] defTable = host.BuildGoopDefinitionTable();

            // Client does NOT register "mod_x:poison_plus", but has an identical "Poison Goop" AND even a
            // decoy GoopDefinition named "compat:mod_x:poison_plus" in Resources and StaticReferenceManager.AllGoops!
            GoopDefinition clientVanillaFire = MakeGoop("Fire Goop", true, 0.5f);
            GoopDefinition clientVanillaPoison = MakeGoop("Poison Goop", true, 0.5f);
            GoopDefinition clientDecoyWireName = MakeGoop("compat:mod_x:poison_plus", true, 0.5f);
            EtgMultiplayerPlugin client = MakePeer(false, clientReg,
                clientVanillaFire, clientVanillaPoison, clientDecoyWireName);
            StaticReferenceManager.AllGoops.Add(new DeadlyDeadlyGoopManager { goopDefinition = clientVanillaPoison });
            StaticReferenceManager.AllGoops.Add(new DeadlyDeadlyGoopManager { goopDefinition = clientDecoyWireName });

            client.HandleGoopDefinitions(defTable);

            Check(ReferenceEquals(client.GoopDefinitionByIndex(idxFire), clientVanillaFire),
                "missing-key-does-not-break-other-valid-goop");
            Check(client.GoopDefinitionByIndex(idxCustom) == null,
                "missing-key-explicitly-refused-never-guesses-similar-goop");

            // Baseline cell referencing the missing custom goop must be refused with goopUnknownDefinitions++.
            GoopCellRecord missingCell = new GoopCellRecord { definitionIndex = (byte)idxCustom, strength = 255, remainingLife = 100 };
            GoopNativeCell nativeCell;
            long beforeUnknown = client.goopUnknownDefinitions;
            bool converted = client.GoopWireCellToNative(missingCell, out nativeCell);
            Check(!converted && client.goopUnknownDefinitions == beforeUnknown + 1,
                "missing-key-baseline-cell-explicitly-refused");

            Check(clientReg.Register("mod_x:poison_plus", clientVanillaPoison), "custom-key-registers-after-table");
            client.HandleGoopDefinitions(defTable);
            clientVanillaPoison.name = "new-asset-name";
            clientVanillaPoison.damageToPlayers = 10f;
            Check(ReferenceEquals(client.GoopDefinitionByIndex(idxCustom), clientVanillaPoison),
                "duplicate-table-binds-late-custom-key-without-fingerprinting-mutable-content");
        }

        private static void TestFloorResetPreservesCustomRegistry()
        {
            CompatCustomGoopRegistry reg = new CompatCustomGoopRegistry();
            GoopDefinition custom = MakeGoop("FloorCustom", false, 0f);
            Check(reg.Register("mod_f:slime", custom), "floor-reset-register-succeeds");

            EtgMultiplayerPlugin host = MakePeer(true, reg);
            ushort floor1Idx = host.GoopDefinitionIndexFor(custom);
            Check(floor1Idx == 0, "floor-1-indexes-custom-goop");

            // Simulate floor change clearing per-floor definition table.
            host.goopDefinitions.Clear();
            host.goopReceivedDefinitionKeys.Clear();
            host.goopRegisteredDefinitionKeys.Clear();
            host.goopDefinitionIndex.Clear();
            host.goopDefinitionByName.Clear();

            ushort floor2Idx = host.GoopDefinitionIndexFor(custom);
            Check(floor2Idx == 0 && ReferenceEquals(host.GoopDefinitionByIndex(0), custom),
                "floor-2-reindexes-from-persistent-custom-registry");
        }

        private static void TestReplayZeroExtraDamageOrStatus()
        {
            PlayerController primary = new PlayerController();
            GameActor enemy = new GameActor();
            GameManager.Instance.IsFoyer = false;
            GameManager.Instance.IsLoadingLevel = false;
            GameManager.Instance.PrimaryPlayer = primary;

            EtgMultiplayerPlugin client = MakePeer(false, new CompatCustomGoopRegistry());
            Instance = client;

            // Normal client gameplay: enemy effects blocked (host authority), local primary player allowed.
            client.applyingNetworkGoop = false;
            client.goopNativeInstalling = false;
            Check(!GoopEffectAllowed(client, enemy), "client-blocks-enemy-goop-effect-host-authority");
            Check(GoopEffectAllowed(client, primary), "client-allows-live-primary-player-effect");
            Check(!GoopPlayerStepAllowed(), "client-blocks-player-step-lifetime-mutation");

            // During incremental op replay: ZERO extra damage or status effects!
            client.applyingNetworkGoop = true;
            Check(!GoopEffectAllowed(client, primary) && !GoopEffectAllowed(client, enemy),
                "incremental-replay-blocks-all-goop-damage-and-status");
            Check(!GoopPlayerStepAllowed(), "incremental-replay-blocks-step-mutation");
            client.applyingNetworkGoop = false;

            // During baseline restore install: ZERO extra damage or status effects!
            client.goopNativeInstalling = true;
            Check(!GoopEffectAllowed(client, primary) && !GoopEffectAllowed(client, enemy),
                "baseline-install-blocks-all-goop-damage-and-status");
            Check(!GoopPlayerStepAllowed(), "baseline-install-blocks-step-mutation");
            client.goopNativeInstalling = false;

            // Host authority: allowed during live gameplay, blocked during replay/install.
            EtgMultiplayerPlugin host = MakePeer(true, new CompatCustomGoopRegistry());
            Instance = host;
            Check(GoopEffectAllowed(host, enemy) && GoopPlayerStepAllowed(),
                "host-retains-live-goop-authority");
            host.goopNativeInstalling = true;
            Check(!GoopEffectAllowed(host, primary) && !GoopPlayerStepAllowed(),
                "host-install-blocks-extra-effects");
            Instance = null;
        }

        private static void TestInvalidAndPathInjectionKeys()
        {
            CompatCustomGoopRegistry reg = new CompatCustomGoopRegistry();
            GoopDefinition dummy = MakeGoop("Dummy", false, 0f);
            string[] badKeys = new string[]
            {
                null,
                "",
                "   ",
                "nocolon",
                ":acid",
                "mod:",
                "a:b:c",
                "mod:../acid",
                "../mod:acid",
                "mod:a/b",
                "mod:a\\b",
                "mod:a..b",
                ".mod:acid",
                "mod.:acid",
                "mod:.acid",
                "mod:acid.",
                "mod:acid\0x",
                "mod:acid?x=1",
                "mod:acid space",
                "mod:毒池",
                "compat:acid",
                "journal:acid",
                "m:" + new string('a', CompatCustomGoopRegistry.MaxKeyBytes) // exceeds MaxKeyBytes
            };
            bool allRejected = true;
            for (int i = 0; i < badKeys.Length; i++)
            {
                if (reg.Register(badKeys[i], dummy))
                {
                    allRejected = false;
                    Console.WriteLine("UNEXPECTED ACCEPT badKey[" + i + "]");
                }
            }
            Check(allRejected && reg.Count == 0, "invalid-empty-and-path-injection-keys-rejected");
            Check(!reg.Register("mod_a:valid", null), "null-definition-rejected");

            // Boundary: exact MaxKeyBytes succeeds.
            string exactMax = "m:" + new string('a', CompatCustomGoopRegistry.MaxKeyBytes - 2);
            Check(reg.Register(exactMax, dummy), "exact-max-key-bytes-accepted");
        }

        private static void TestConflictingDuplicateRegistration()
        {
            CompatCustomGoopRegistry reg = new CompatCustomGoopRegistry();
            GoopDefinition def1 = MakeGoop("Def1", false, 0f);
            GoopDefinition def2 = MakeGoop("Def2", true, 1f);

            Check(reg.Register("mod_a:acid", def1), "conflict-first-register-ok");
            Check(!reg.Register("mod_a:acid", def2), "conflict-same-key-different-def-rejected");
            Check(!reg.Register("mod_a:other", def1), "conflict-same-def-different-key-rejected");

            GoopDefinition resolved;
            string key;
            Check(reg.TryResolve("mod_a:acid", out resolved) && ReferenceEquals(resolved, def1),
                "conflict-preserves-original-key-binding");
            Check(reg.TryGetKey(def1, out key) && key == "mod_a:acid",
                "conflict-preserves-original-def-binding");
        }

        private static void TestHostBlocksSpoofedCompatPrefix()
        {
            CompatCustomGoopRegistry hostReg = new CompatCustomGoopRegistry();
            EtgMultiplayerPlugin host = MakePeer(true, hostReg);
            GoopDefinition spoof = MakeGoop("compat:mod_a:acid", false, 0f);
            Check(host.GoopDefinitionIndexFor(spoof) == ushort.MaxValue && host.goopDefinitions.Count == 0,
                "unregistered-compat-prefix-spoof-blocked-on-host");
        }

        private static void TestTruncatedAndForgedPacketsRefused()
        {
            CompatCustomGoopRegistry reg = new CompatCustomGoopRegistry();
            GoopDefinition acid = MakeGoop("Acid", false, 0f);
            Check(reg.Register("mod_a:acid", acid), "forged-setup-register-ok");

            EtgMultiplayerPlugin host = MakePeer(true, reg);
            ushort idx = host.GoopDefinitionIndexFor(acid);
            Check(idx == 0, "forged-setup-host-index-ok");
            byte[] goodTable = host.BuildGoopDefinitionTable();

            EtgMultiplayerPlugin client = MakePeer(false, reg);
            client.HandleGoopDefinitions(goodTable);
            Check(ReferenceEquals(client.GoopDefinitionByIndex(0), acid), "forged-setup-client-loaded-good-table");

            // 1) Truncated MsgGoopDefinitions
            byte[] truncated = new byte[goodTable.Length - 3];
            Array.Copy(goodTable, 0, truncated, 0, truncated.Length);
            long dropsBefore = client.goopInvalidDrops;
            client.HandleGoopDefinitions(truncated);
            Check(client.goopInvalidDrops == dropsBefore + 1 && ReferenceEquals(client.GoopDefinitionByIndex(0), acid),
                "truncated-definitions-packet-refused");

            // 2) Forged path-injection wire name ("compat:../evil")
            EtgMultiplayerPlugin freshClient = MakePeer(false, reg);
            byte[] forgedPath = BuildForgedDefinitionPacket(0, "compat:../evil", 12345UL);
            freshClient.HandleGoopDefinitions(forgedPath);
            Check(freshClient.goopInvalidDrops == 1 && freshClient.goopDefinitions.Count == 0,
                "forged-path-injection-wire-key-refused");

            // 3) Forged tampered contentHash for valid key
            ulong wrongHash = CompatCustomGoopRegistry.ComputeWireContentHash("mod_a:acid") ^ 0x55UL;
            byte[] forgedHash = BuildForgedDefinitionPacket(0, "compat:mod_a:acid", wrongHash);
            freshClient.HandleGoopDefinitions(forgedHash);
            Check(freshClient.goopDefinitionMismatches == 1 && freshClient.goopDefinitions.Count == 0,
                "forged-tampered-content-hash-refused");

            // 4) Out-of-range definitionIndex in MsgGoopOps
            List<GoopOpWire> badOp = new List<GoopOpWire>
            {
                new GoopOpWire
                {
                    opId = 9UL, tick = 1u, remainingTicks = 100u,
                    definitionIndex = 5, sourceCauseId = GoopWire.EncodeSourceCause(GoopWire.SourceCauseNone),
                    kind = GoopWire.OpCircle, ax = 1f, ay = 1f, bx = 1f
                }
            };
            byte[] badOpsPacket = GoopWire.BuildOps(badOp, 1u, 1u, false, ProtocolRevision);
            GoopWireError err;
            Check(!GoopWire.ValidateOps(badOpsPacket, ProtocolRevision, 1, out err)
                && err == GoopWireError.UnknownDefinition, "forged-oob-op-definition-index-refused");

            // 5) Out-of-range definitionIndex in MsgGoopChunk & truncated chunk
            GoopCellRecord oobCell = new GoopCellRecord { definitionIndex = 7, strength = 255, remainingLife = 100 };
            byte[] badPayload = GoopWire.EncodeCellRun(oobCell, 1);
            byte[] badChunk = GoopWire.BuildChunk(1u, 0, 1, 0, 0, 1u, 1, 1, badPayload, ProtocolRevision);
            GoopChunkWire cw;
            List<GoopCellRecord> cells;
            Check(!GoopWire.ValidateChunk(badChunk, ProtocolRevision, 1u, 1, out cw, out cells, out err)
                && err == GoopWireError.UnknownDefinition, "forged-oob-chunk-definition-index-refused");

            byte[] truncatedChunk = new byte[badChunk.Length - 2];
            Array.Copy(badChunk, 0, truncatedChunk, 0, truncatedChunk.Length);
            Check(!GoopWire.ValidateChunk(truncatedChunk, ProtocolRevision, 1u, 1, out cw, out cells, out err),
                "truncated-chunk-packet-refused");
        }

        private static void TestHotpathZeroAllocation()
        {
            var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            if (method == null) throw new InvalidOperationException("Per-thread allocation meter unavailable");
            var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);

            CompatCustomGoopRegistry reg = new CompatCustomGoopRegistry();
            GoopDefinition custom = MakeGoop("HotCustom", false, 0f);
            GoopDefinition vanilla = MakeGoop("HotVanilla", false, 0f);
            Check(reg.Register("mod_h:hot", custom), "hotpath-register-ok");

            EtgMultiplayerPlugin host = MakePeer(true, reg, vanilla);
            ushort customIdx = host.GoopDefinitionIndexFor(custom);
            Check(customIdx == 0, "hotpath-host-index-ok");
            EtgMultiplayerPlugin client = MakePeer(false, reg, vanilla);
            client.HandleGoopDefinitions(host.BuildGoopDefinitionTable());

            string wireName;
            ulong hash;
            reg.TryGetWireIdentity(custom, out wireName, out hash);

            // Warmup
            for (int i = 0; i < 64; i++)
            {
                host.GoopDefinitionIndexFor(custom);
                client.GoopDefinitionByIndex(customIdx);
                string wn; ulong h;
                reg.TryGetWireIdentity(vanilla, out wn, out h);
                reg.MatchesWireIdentity(custom, wireName, hash);
            }

            long before = allocated();
            int acc = 0;
            for (int i = 0; i < 256; i++)
            {
                acc += host.GoopDefinitionIndexFor(custom);
                if (client.GoopDefinitionByIndex(customIdx) != null) acc++;
                string wn; ulong h;
                if (reg.TryGetWireIdentity(vanilla, out wn, out h)) acc++;
                if (reg.MatchesWireIdentity(custom, wireName, hash)) acc++;
            }
            long delta = allocated() - before;
            Console.WriteLine("ALLOCATION hotpath-custom-goop calls=256x4 bytes=" + delta + " acc=" + acc);
            Check(delta == 0 && acc > 0, "hotpath-custom-goop-zero-gc-allocation");
        }

        public static int Main()
        {
            Case("register-and-lookup", TestRegisterAndLookup);
            Case("reverse-order-ops-and-baseline", TestReverseOrderOpsAndBaseline);
            Case("missing-key-explicit-refusal-no-guessing", TestMissingKeyExplicitRefusalNoGuessing);
            Case("floor-reset-preserves-custom-registry", TestFloorResetPreservesCustomRegistry);
            Case("replay-zero-extra-damage-or-status", TestReplayZeroExtraDamageOrStatus);
            Case("invalid-and-path-injection-keys", TestInvalidAndPathInjectionKeys);
            Case("conflicting-duplicate-registration", TestConflictingDuplicateRegistration);
            Case("host-blocks-spoofed-compat-prefix", TestHostBlocksSpoofedCompatPrefix);
            Case("truncated-and-forged-packets-refused", TestTruncatedAndForgedPacketsRefused);
            Case("hotpath-zero-gc-allocation", TestHotpathZeroAllocation);
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
