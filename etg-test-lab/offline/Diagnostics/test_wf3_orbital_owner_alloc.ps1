#requires -Version 7.0
# Offline C# 5. Exercise actual ready ticks, ownership, definition/packet writers and receiver;
# Unity objects, inventory, time, pickup map and transport are deterministic managed doubles.
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
function Resolve-ProductFile([string]$leaf) {
    $found = @(Get-ChildItem -LiteralPath $src -File -Recurse -Filter $leaf)
    if ($found.Count -ne 1 -or ($found[0].Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Expected one plain source: $leaf" }
    $found[0].FullName
}
$product = Get-Content -Raw -LiteralPath (Resolve-ProductFile 'EtgMultiplayerCompanions.cs')
function Slice([string]$start, [string]$end) {
    $a = $product.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b = $product.IndexOf($end, $a, [StringComparison]::Ordinal)
    if ($b -le $a) { throw "Missing $end" }
    $product.Substring($a, $b - $a)
}
$members = @(
    Slice 'private const byte MsgCompanionState =' 'private static readonly System.Reflection.FieldInfo companionOrbitalFollowerOwnerField'
    Slice 'private static readonly System.Reflection.FieldInfo companionOrbitalProcessorField' 'private static readonly FieldInfo companionHoverProcessorField'
    Slice 'private byte CompanionOrbitalKind(' 'private sealed class CompanionsState'
    Slice 'private int companionFloor =' 'private sealed class CompanionProxy'
    Slice 'private readonly Dictionary<int, Dictionary<uint, CompanionProxy>>' 'private sealed class OwnedHover'
    Slice 'private long companionStatesSent,' 'private const int KnifeShieldPickup'
    Slice 'private LocalCompanion MarkLocalCompanion(' 'private void ReadLocalCompanionState('
    Slice 'private void ReleaseLocalCompanions(' 'private void RecoverLocalClones820('
    Slice 'private void SendCompanionChannel(' 'private void RelayCompanionPacket('
    Slice 'private static bool TryParseCompanionVariant(' 'private void BuildCompanionProxy('
    Slice 'private void ClearCompanionProxies(' 'private void TickCompanionProxies('
    Slice 'private void EnsureCloneHooks()' 'private static void CloneInit820('
)
$wire = foreach ($name in 'CompanionsWire','PacketSlice','ProjectileWire','MeterWire') {
    $raw = Get-Content -Raw -LiteralPath (Resolve-ProductFile "EtgMultiplayer$name.cs")
    $raw.Substring($raw.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal))
}
$protocol = Get-Content -Raw -LiteralPath (Resolve-ProductFile 'EtgMultiplayerProtocol.cs')
$constants = foreach ($name in 'Magic','Revision') {
    $m = [regex]::Match($protocol, "public const (uint|byte) $name = (0x[\da-fA-F]+|\d+);")
    if (!$m.Success) { throw "Missing $name" }
    $m.Value
}
$cloneFields = foreach ($signature in 'public bool cloneHooks820;', 'public uint cloneScannedBinding820;', 'public readonly List<KageBunshinController> clones820 = new List<KageBunshinController>();') {
    $hit = [regex]::Matches($product, '(?m)^\s*' + [regex]::Escape($signature) + '\s*$')
    if ($hit.Count -ne 1) { throw "Clone state: $signature" }
    $hit[0].Value.Trim()
}
$cloneOwner = [regex]::Matches($product, '(?m)^\s*private readonly CompanionsState companionsState = new CompanionsState\(\);\s*$')
if ($cloneOwner.Count -ne 1) { throw 'Clone state owner not unique' }
$followFields = foreach ($name in 'companionOrbitalInstanceField','companionOrbitalUpgradeField') {
    $hit = [regex]::Matches($product, '(?m)^ +private static readonly System\.Reflection\.FieldInfo ' + $name + '\s*=\s*[^;]+;')
    if($hit.Count -ne 1) { throw "Follower reflection field: $name" }
    $declaration = $hit[0].Value.Trim()
    $alreadyProjected = @($members | Where-Object { $_.Contains($declaration) })
    if ($alreadyProjected.Count -gt 1) { throw "Duplicate follower field across projected slices: $name" }
    if ($alreadyProjected.Count -eq 0) { $declaration }
}
$code = @"
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using EtgMultiplayerPlugin = EtgMultiplayer.OrbitalProbe;
namespace UnityEngine { public class Object {} }
$($wire -join [Environment]::NewLine)
namespace EtgMultiplayer {
public class OrbitalProbe {
    $($constants -join [Environment]::NewLine)
    const byte ProtocolRevision = Revision;
    class GameObject { public bool activeInHierarchy = true; }
    class PlayerOrbitalFollower : UnityEngine.Object { public GameObject gameObject = new GameObject(); }
    class CloneBody { public object Collection; public int spriteId; public bool FlipX; public CloneTransform transform; public CloneRenderer renderer; public GameObject gameObject; }
    class CloneTransform { public Vector2 position; }
    class CloneRenderer { public bool enabled; }
    interface IPlayerOrbital {}
    class PlayerOrbital : UnityEngine.Object, IPlayerOrbital {
        public GameObject gameObject = new GameObject();
        public PlayerOrbitalItem SourceItem;
    }
    class OrbitalSynergyProcessor {
        public PlayerOrbital OrbitalPrefab;
        public PlayerOrbitalFollower OrbitalFollowerPrefab;
        public void BindFollower(PlayerOrbitalFollower instance) { m_extantOrbital = instance.gameObject; }
        protected GameObject m_extantOrbital;
        public OrbitalSynergyProcessor(PlayerOrbital prefab, PlayerOrbital live) {
            OrbitalPrefab = prefab;
            m_extantOrbital = live == null ? null : live.gameObject;
        }
    }
    class PickupObject {
        public int PickupObjectId, fills;
        public bool fail;
        public List<OrbitalSynergyProcessor> slots = new List<OrbitalSynergyProcessor>();
        // Only the List<T> overload exists. Deliberately append and reject stale references.
        public void GetComponents<T>(List<T> result) where T : class {
            if (result.Count != 0) throw new Exception("dirty component buffer");
            fills++;
            for (int i = 0; i < slots.Count; i++) result.Add(slots[i] as T);
            if (fail) throw new InvalidOperationException("injected after fill");
        }
    }
    class PassiveItem : PickupObject {}
    class Gun : PickupObject {}
    class PlayerOrbitalItem : PassiveItem {
        public PlayerOrbital OrbitalPrefab;
        public PlayerOrbitalFollower OrbitalFollowerPrefab;
        public GameObject UpgradeOrbitalPrefab, UpgradeOrbitalFollowerPrefab;
        GameObject m_extantOrbital;
        public void BindFollower(PlayerOrbitalFollower instance) { m_extantOrbital = instance.gameObject; }
        bool m_synergyUpgradeActive;
        public bool HasUpgradeSynergy;
    }
    class CompanionItem : PassiveItem {
        public bool BabyGoodMimicOrbitalOverridden;
        public PlayerOrbitalItem OverridePlayerOrbitalItem;
        public GameObject ExtantCompanion;
    }
    class PickupObjectDatabase {
        public static Dictionary<int, PickupObject> items = new Dictionary<int, PickupObject>();
        public static int reads;
        public static PickupObject GetById(int id) {
            reads++;
            PickupObject item;
            return items.TryGetValue(id, out item) ? item : null;
        }
    }
    class GunInventory { public List<Gun> AllGuns = new List<Gun>(); }
    class PlayerController {
        public List<PassiveItem> passiveItems = new List<PassiveItem>();
        public GunInventory inventory = new GunInventory();
        public List<PlayerOrbitalFollower> trailOrbitals = new List<PlayerOrbitalFollower>();
        public bool IsGhost; public CloneBody sprite;
        public List<IPlayerOrbital> orbitals = new List<IPlayerOrbital>();
        public List<AIActor> companions = new List<AIActor>();
        public PlayerController(params PlayerOrbital[] entries) { orbitals.AddRange(entries); }
    }
    class GameManager {
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer;
        public bool IsLoadingLevel;
    }
    class AIActor : UnityEngine.Object { public string EnemyGuid; public GameObject gameObject; }
    class EnemyDatabase { public static AIActor GetOrLoadByGuid(string id) { return null; } }
    class Map { public int ToWirePickupId(int id, bool gun = false) { return 0x01020300 + id; } }
    class Peer {}
    class CompanionProxy {}
    struct Vector2 { public float x, y; }
    class Environment { public const int TickCount = 123456; }
    class Time { public const float unscaledTime = 10; }
    class BraveTime { public const float DeltaTime = 0; }
    Map pickupWireMap = new Map();
    bool IsClient, ClientRecoveryBlocked, sessionStarted = true, hosting = true;
    int hostFloorCounter = 7, myFloor = 7, manualPeer;
    byte mySlot;
    uint LocalOriginBinding() { return 77; }
    int CompanionOwnerSlot() { return mySlot; }
    string CompanionIdentity(LocalCompanion e) { return e.guid; }
    string CompanionKindName(byte kind) { return ""; }
    void ReadLocalCompanionState(LocalCompanion e, byte kind) {}
    void LogCompanionEntry(LocalCompanion e, bool added) {}
    void LogBoth(string text) { if (text.StartsWith("Clone hook:", StringComparison.Ordinal)) throw new Exception(text); }
    // No Unity scene exists in this fixture; the native scene check is the endpoint.
    private sealed class CompanionsState { $($cloneFields -join ' ') }
    $($cloneOwner[0].Value.Trim())
    int nativeCloneScanRequests;
    void RecoverLocalClones820(GameManager gm) {
        if (gm != GameManager.Instance || gm.PrimaryPlayer == null) throw new Exception("clone recovery outside ready scene");
        nativeCloneScanRequests++;
    }
    void EnsureCompanionHoverHooks() {}
    void EnsureCompanionReplicaHooks() {}
    // Only native hook registration is a stand-in; the production guard and order still execute.
    bool IsShadowPlayer(PlayerController p) { return false; }
    sealed class KageBunshinController : UnityEngine.Object {
        public PlayerController Owner; public CloneBody sprite;
        public void OnDestroy() {}
        public void InitializeOwner(PlayerController p) {}
        public void HandleProjectile() {}
    }
    sealed class HarmonyMethod { public readonly System.Reflection.MethodInfo Method;
        public HarmonyMethod(System.Reflection.MethodInfo method) { Method = method; } }
    static class AccessTools {
        public static System.Reflection.MethodInfo Method(Type type, string name, Type[] args = null) {
            return args == null ? type.GetMethod(name, (System.Reflection.BindingFlags)60) :
                type.GetMethod(name, (System.Reflection.BindingFlags)60, null, args, null);
        }
    }
    sealed class Harmony {
        int step;
        public Harmony(string id) { Check(id == "etgm.820.clone", "clone hook identity"); }
        public void Patch(System.Reflection.MethodInfo target, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod transpiler = null) {
            Check(target != null, "clone hook native endpoint");
            Check((step == 0 && target.Name == "OnDestroy" && prefix != null && prefix.Method.Name == "CloneGone820") ||
                (step == 1 && target.Name == "InitializeOwner" && postfix != null && postfix.Method.Name == "CloneInit820") ||
                (step == 2 && target.Name == "HandleProjectile" && transpiler != null && transpiler.Method.Name == "CloneShot820"),
                "clone hook ordered native endpoints");
            step++;
        }
    }
    static void CloneGone820() {}
    static void CloneInit820() {}
    static void CloneShot820() {}
    void ClearCompanionHoverRegistrations() {}
    void ClearCompanionPetting() {}
    void RefreshCompanionHoverRegistrations(PlayerController p, long stamp) {}
    void RefreshKnifeShields(PlayerController p, long stamp) {}
    void DestroyCompanionProxy(Dictionary<uint, CompanionProxy> m, uint key, CompanionProxy p, string reason) {}
    void TickCompanionProxies(float dt) {}
    void ReportCompanionDiagnostics(float dt, bool ready) {}
    byte[] page;
    void SendWorldPacket(byte[] packet, int peer) { page = (byte[])packet.Clone(); }
    void BroadcastWorldPacket(byte[] packet) { page = (byte[])packet.Clone(); }
    $($followFields -join [Environment]::NewLine)
    $($members -join [Environment]::NewLine)

    // Frozen outcomes: null tag is suppressed (id 0 unknown, id > 0 recognized).
    class Expected {
        public int id;
        public string tag;
        public PlayerOrbital prefab;
        public Expected(int number, string variant = null, PlayerOrbital source = null) {
            id = number; tag = variant; prefab = source;
        }
    }
    static int checks, cases, pages;
    static void Check(bool ok, string label) {
        if (!ok) throw new Exception(label);
        checks++;
    }
    void EmptyBuffers() {
        Check(companionLiveProcessors.Count == 0 && companionTemplateProcessors.Count == 0, "pinned component");
    }
    // Independent LE oracle for the entire 0x9E page, including skipped/withheld records.
    static byte[] Golden(byte slot, List<Expected> sent) {
        using (MemoryStream stream = new MemoryStream())
        using (BinaryWriter w = new BinaryWriter(stream)) {
            w.Write(Magic); w.Write((byte)0x9e); w.Write(slot); w.Write((byte)sent.Count); w.Write(Revision);
            w.Write(1); w.Write(7); w.Write(77); w.Write((ushort)0); w.Write(123456);
            for (int i = 0; i < sent.Count; i++) {
                Expected e = sent[i];
                w.Write(i + 1); w.Write((byte)9); w.Write((byte)2);
                w.Write((byte)0); w.Write((byte)0); w.Write((byte)0);
                w.Write((byte)(4 + e.tag.Length)); w.Write(0f); w.Write(0f);
                w.Write(0x01020300 + e.id); w.Write(Encoding.ASCII.GetBytes(e.tag));
            }
            return stream.ToArray();
        }
    }
    static OrbitalProbe Verify(string name, byte slot, PlayerController p, bool enabled, params Expected[] expected) {
        cases++;
        companionExtendedVariantWireEnabled = enabled;
        OrbitalProbe probe = new OrbitalProbe { mySlot = slot, IsClient = slot != 0 };
        GameManager.Instance.PrimaryPlayer = p;
        Check(p.orbitals.Count == expected.Length, name + " setup");
        List<Expected> sent = new List<Expected>();
        int absent = 0, withheld = 0;
        for (int i = 0; i < expected.Length; i++) {
            int id; string tag;
            Expected e = expected[i];
            bool ok = probe.TryResolveSourceLessOrbitalOwner(p, ((PlayerOrbital)p.orbitals[i]).gameObject, false, out id, out tag);
            Check(ok == (e.tag != null) && id == e.id && tag == (e.tag ?? ""), name + " identity " + i);
            probe.EmptyBuffers();
            if (e.tag != null) sent.Add(e);
            else if (e.id == 0) absent++;
            else withheld++;
        }
        probe.TickCompanions(0);
        probe.EmptyBuffers();
        Check(probe.companionSkippedUnidentified == absent && probe.companionVariantUnpublishable == withheld &&
              probe.companionSourceLessOwned == sent.Count && probe.companionLocalLive.Count == sent.Count, name + " counters");
        byte[] page = probe.page;
        if (sent.Count == 0) { Check(page == null, name + " unexpected packet"); return probe; }
        byte[] gold = Golden(slot, sent);
        Check(page != null && page.Length == gold.Length && CompanionsWire.IsStateShape(page, Revision), name + " shape");
        for (int i = 0; i < page.Length; i++) Check(page[i] == gold[i], name + " byte " + i);
        pages++;
        int at = CompanionsWire.StateHeader;
        foreach (Expected e in sent) {
            int key, clip, frame, angle, offset, length, next, wireId;
            byte flags, kind;
            string tag;
            Check(CompanionsWire.TryReadRecord(page, at, out key, out flags, out kind, out clip, out frame,
                out angle, out offset, out length, out next), name + " decode");
            Check(CompanionsWire.OrbitalDefinition(page, offset, length, out wireId, out tag), name + " definition");
            GameObject prefab;
            Check(probe.TryResolveCompanionPrefab(kind, tag, wireId - 0x01020300, tag, out prefab) &&
                prefab == e.prefab.gameObject, name + " receiver");
            probe.EmptyBuffers();
            at = next;
        }
        return probe;
    }
    static void Pair(PickupObject live, PickupObject template, PlayerOrbital prefab, PlayerOrbital target) {
        live.slots.Add(new OrbitalSynergyProcessor(prefab, target));
        template.slots.Add(new OrbitalSynergyProcessor(prefab, null));
        PickupObjectDatabase.items[live.PickupObjectId] = template;
    }
    static void Throws(Action action, OrbitalProbe probe) {
        bool threw = false;
        try { action(); } catch (InvalidOperationException) { threw = true; }
        Check(threw, "missed fault"); probe.EmptyBuffers();
    }
    void Reset(bool closed) {
        GameManager.Instance.PrimaryPlayer = null;
        companionLiveProcessors.Add(new OrbitalSynergyProcessor(null, null));
        companionTemplateProcessors.Add(new OrbitalSynergyProcessor(null, null));
        CompanionProcessorVariant(3);
        sessionStarted = !closed;
        if (!closed) { myFloor++; hostFloorCounter++; }
        TickCompanions(0);
        EmptyBuffers();
        Check(companionProcessorVariants.Count == 0, "reset retained variants");
    }
    long Measure() {
        // Zero dt keeps the 0.12s send gate closed, but refresh runs each ready tick.
        for (int i = 0; i < 500; i++) TickCompanions(0);
        long ticks = companionTick, owned = companionSourceLessOwned, sent = companionStatesSent;
        int cloneScans = nativeCloneScanRequests;
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) TickCompanions(0);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(nativeCloneScanRequests == cloneScans + 10000, "native scan endpoint reached for every ready tick");
        Check(companionTick == ticks + 10000 && companionSourceLessOwned == owned + 10000 * companionLocalLive.Count &&
            companionLocalLive.Count > 0 && companionStatesSent == sent, "tick or send gate");
        EmptyBuffers();
        Check(bytes == 0, "warmed owner resolution allocated " + bytes + " B");
        return bytes;
    }
    static void VerifyFollowers(byte slot) {
        companionExtendedVariantWireEnabled = true;
        var probe = new OrbitalProbe { mySlot = slot, IsClient = slot != 0 };
        var player = new PlayerController();
        GameManager.Instance.PrimaryPlayer = player;
        var spacePrefab = new PlayerOrbitalFollower();
        var original = new PlayerOrbitalFollower();
        var copy = new PlayerOrbitalFollower();
        var item = new PlayerOrbitalItem { PickupObjectId = 232, OrbitalFollowerPrefab = spacePrefab };
        item.BindFollower(original);
        PickupObjectDatabase.items[232] = new PlayerOrbitalItem { OrbitalFollowerPrefab = spacePrefab };
        var mimic = new CompanionItem { PickupObjectId = 664, BabyGoodMimicOrbitalOverridden = true,
            OverridePlayerOrbitalItem = item, ExtantCompanion = copy.gameObject };
        player.passiveItems.Add(item);
        player.passiveItems.Add(mimic);
        player.trailOrbitals.Add(original);
        player.trailOrbitals.Add(copy);

        var gunPrefab = new PlayerOrbitalFollower();
        var gunFollower = new PlayerOrbitalFollower();
        var gun = new Gun { PickupObjectId = 563 };
        var template = new Gun();
        // A second slot on the client exercises a non-zero index next to an ordinary orbital.
        if (slot != 0) Pair(gun, template, new PlayerOrbital(), null);
        string gunTag = slot == 0 ? "p0" : "p1";
        var creator = new OrbitalSynergyProcessor(null, null) { OrbitalFollowerPrefab = gunPrefab };
        creator.BindFollower(gunFollower);
        gun.slots.Add(creator);
        template.slots.Add(new OrbitalSynergyProcessor(null, null) { OrbitalFollowerPrefab = gunPrefab });
        PickupObjectDatabase.items[563] = template;
        player.inventory.AllGuns.Add(gun);
        player.trailOrbitals.Add(gunFollower);
        player.trailOrbitals.Add(new PlayerOrbitalFollower());
        probe.TickCompanions(0);
        Check(probe.companionLocalLive.Count == 3, "expected original, mimic and gun follower, got " + probe.companionLocalLive.Count);
        byte[] packet = probe.page;
        Check(CompanionsWire.IsStateShape(packet, Revision) && packet[5] == slot && packet[6] == 3, "follower state");
        int at = CompanionsWire.StateHeader;
        var receiver = new OrbitalProbe();
        for (int i = 0; i < 3; i++) {
            int key, clip, frame, angle, offset, length, next, wireId;
            byte flags, kind;
            string tag;
            Check(CompanionsWire.TryReadRecord(packet, at, out key, out flags, out kind, out clip, out frame,
                out angle, out offset, out length, out next), "follower record");
            Check(CompanionsWire.OrbitalDefinition(packet, offset, length, out wireId, out tag), "follower definition");
            int id = wireId - 0x01020300;
            Check(id == (i == 2 ? 563 : 232) && tag == (i == 2 ? gunTag : ""), "creator identity");
            GameObject prefab;
            Check(receiver.TryResolveCompanionPrefab(kind, tag, id, tag, out prefab) &&
                prefab == (i == 2 ? gunPrefab : spacePrefab).gameObject, "receiver follower prefab");
            at = next;
        }
        uint firstKey = probe.companionLocalLive[0].key;
        uint copyKey = probe.companionLocalLive[1].key;
        Check(firstKey != copyKey, "mimic and original have distinct keys");
        player.trailOrbitals.Remove(copy);
        player.passiveItems.Remove(mimic);
        probe.RefreshLocalCompanions();
        Check(probe.companionLocalLive.Count == 2 && probe.companionLocalLive[0].key == firstKey &&
            probe.companionRemovedKeys.Contains(copyKey), "retire only the copy");
        creator.OrbitalFollowerPrefab = new PlayerOrbitalFollower();
        probe.TickCompanions(0);
        Check(probe.companionLocalLive.Count == 1, "reject mismatched follower template");
        creator.OrbitalFollowerPrefab = gunPrefab;
        var replacement = new PlayerOrbitalFollower();
        creator.BindFollower(replacement);
        player.trailOrbitals[1] = replacement;
        probe.myFloor++;
        probe.hostFloorCounter++;
        probe.TickCompanions(0);
        Check(probe.companionLocalLive.Count == 2 && probe.companionLocalLive[1].target == replacement,
            "new floor uses the recreated gun follower");
        probe.EmptyBuffers();
    }
    public static string Run() {
        PlayerOrbital a = new PlayerOrbital(), b = new PlayerOrbital(), c = new PlayerOrbital();
        PlayerOrbitalItem upgrade = new PlayerOrbitalItem { UpgradeOrbitalPrefab = a.gameObject, UpgradeOrbitalFollowerPrefab = b.gameObject };
        Check(CompanionItemPrefab(upgrade, CompanionKindOrbitalUpgrade) == a.gameObject, "upgrade orbital takes priority over follower");
        upgrade.UpgradeOrbitalPrefab = null;
        Check(CompanionItemPrefab(upgrade, CompanionKindOrbitalUpgrade) == b.gameObject, "upgrade uses the exact follower GameObject");
        PlayerOrbital x = new PlayerOrbital(), y = new PlayerOrbital(), z = new PlayerOrbital();
        PlayerOrbital absent = new PlayerOrbital(), mimic = new PlayerOrbital(), multi = new PlayerOrbital();
        PassiveItem live = new PassiveItem { PickupObjectId = 11 }, template = new PassiveItem();
        Pair(live, template, null, null);
        Pair(live, template, a, x);
        Pair(live, template, b, y);
        Pair(live, template, c, mimic);
        // The direct prefab wins legacy lookup even when a processor at slot 0 matches.
        PlayerOrbitalItem direct = new PlayerOrbitalItem { PickupObjectId = 12, OrbitalPrefab = a };
        Pair(direct, new PlayerOrbitalItem { OrbitalPrefab = a }, b, z);
        Gun gun = new Gun { PickupObjectId = 13 }, gunTemplate = new Gun();
        for (int i = 0; i < 10; i++) Pair(gun, gunTemplate, a, null);
        Pair(gun, gunTemplate, c, multi);
        CompanionItem copy = new CompanionItem { ExtantCompanion = mimic.gameObject,
            BabyGoodMimicOrbitalOverridden = true, OverridePlayerOrbitalItem = direct };
        PlayerController p = new PlayerController(x, absent, y, z, mimic, multi);
        p.passiveItems.Add(null); p.passiveItems.Add(new PassiveItem { PickupObjectId = 99 });
        p.passiveItems.Add(live); p.passiveItems.Add(direct); p.passiveItems.Add(copy);
        p.inventory.AllGuns.Add(gun);

        OrbitalProbe probe = new OrbitalProbe();
        int id; string tag;
        Check(probe.TryResolveSourceLessOrbitalOwner(p, y.gameObject, false, out id, out tag) && template.fills == 1 &&
            PickupObjectDatabase.reads == 1 && live.fills == 1, "duplicate template lookup");
        probe.EmptyBuffers();
        live.fail = true;
        Throws(delegate { probe.TryResolveSourceLessOrbitalOwner(p, y.gameObject, false, out id, out tag); }, probe);
        live.fail = false; template.fail = true;
        Throws(delegate { probe.TryResolveSourceLessOrbitalOwner(p, y.gameObject, false, out id, out tag); }, probe);
        Throws(delegate { probe.CompanionLegacyTemplatePrefab(11, 2); }, probe);
        template.fail = false;
        GameObject resolved;
        Check(!probe.TryResolveCompanionPrefab(2, "", 11, "p0", out resolved) &&
              !probe.TryResolveCompanionPrefab(2, "", 11, "p99", out resolved) &&
              !probe.TryResolveCompanionPrefab(2, "", 11, "i", out resolved), "exact slot guessed");
        probe.EmptyBuffers();

        long bytes = 0;
        foreach (bool enabled in new bool[] { false, true }) {
            OrbitalProbe warmed = Verify("mixed", 1, p, enabled, new Expected(11, "", a), new Expected(0),
                new Expected(11, enabled ? "p2" : null, b), new Expected(12, enabled ? "p0" : null, b),
                new Expected(12, "", a), new Expected(13, enabled ? "p10" : null, c));
            bytes += warmed.Measure();
            warmed.Reset(false); warmed.Reset(true);
        }

        // Rebind the same object to another player, then exchange player slots.
        Gun second = new Gun { PickupObjectId = 14 };
        Pair(second, new Gun(), c, y);
        PlayerController q = new PlayerController(y, x);
        q.inventory.AllGuns.Add(second);
        Verify("player two", 2, q, true, new Expected(14, "", c), new Expected(0));
        Verify("swapped two", 1, q, true, new Expected(14, "", c), new Expected(0));
        p.orbitals.Clear(); p.orbitals.Add(y); p.orbitals.Add(x);
        Verify("swapped one", 2, p, true, new Expected(11, "p2", b), new Expected(11, "", a));

        live.slots.Reverse();
        Verify("reordered", 0, p, true, new Expected(11), new Expected(11));
        live.slots.Reverse();
        live.slots[0].OrbitalFollowerPrefab = new PlayerOrbitalFollower();
        Verify("follower mismatch", 0, p, true, new Expected(11), new Expected(11));
        live.slots[0].OrbitalFollowerPrefab = null;
        template.slots.RemoveAt(3);
        Verify("count mismatch", 0, p, true, new Expected(11), new Expected(11));
        PickupObjectDatabase.items.Remove(11);
        Verify("no template", 0, p, true, new Expected(11), new Expected(11));

        PlayerController lost = new PlayerController(mimic);
        lost.passiveItems.Add(copy);
        lost.inventory.AllGuns.Add(gun);
        direct.OrbitalPrefab = c;
        Verify("mimic mismatch remembered", 3, lost, true, new Expected(12));
        Pair(second, PickupObjectDatabase.items[14], c, mimic);
        lost.inventory.AllGuns.Add(second);
        Verify("later valid creator", 3, lost, true, new Expected(14, "", c));
        lost.passiveItems = null; lost.inventory = null;
        Verify("no inventory", 0, lost, false, new Expected(0));

        PlayerController emptyDirect = new PlayerController(z);
        emptyDirect.passiveItems.Add(direct);
        ((PlayerOrbitalItem)PickupObjectDatabase.items[12]).OrbitalPrefab = null;
        Verify("empty direct legacy", 0, emptyDirect, false, new Expected(12));
        Verify("empty direct exact", 0, emptyDirect, true, new Expected(12, "p0", b));
        VerifyFollowers(0);
        VerifyFollowers(1);
        return "PASS WF-3 cases=" + cases + " checks=" + checks + " goldenPages=" + pages +
            " warmedReadyTicks=2x10000 allocated=" + bytes + " B (managed fixture)";
    }
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.OrbitalProbe]::Run()
