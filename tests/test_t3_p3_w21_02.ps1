#requires -Version 7.0
# W21-02: C# 5, in memory. The coordinator, native port and private receipt are product
# code. Game objects, persistence, journal bytes and callback side effects are local doubles.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME "$dll.dll"))
}
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Source([string] $path) {
    $full = Join-Path $root ('src/' + $path)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($full), $opt, $full)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    return $tree.GetRoot()
}
function Decl($node, [string] $id) {
    $found = @($node.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $id
    })
    if ($found.Count -ne 1) { throw "Expected one type $id, got $($found.Count)" }
    return $found[0]
}
function Body($node, [string] $id) { return (Decl $node $id).ToString() }
function MemberName($node) {
    if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { return $node.Declaration.Variables[0].Identifier.ValueText }
    return $node.Identifier.ValueText
}
$core = Source 'Session/EtgMultiplayerRecoveryCommit.cs'
$bridge = Source 'Session/EtgMultiplayerModSessionFloorBridge.cs'
$service = Decl $core 'RecoveryCommitCoordinator'
if ($service.Modifiers.ToString() -cne 'internal sealed' -or $service.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
    $core.ToString() -match 'partial\s+class\s+EtgMultiplayerPlugin|HarmonyMethod|\bTryPatch\b|\.Patch\(') { throw 'Invalid coordinator ownership or Harmony registration' }
if (($bridge.Usings.Name -join ',') -cne 'System,System.Collections.Generic,System.Reflection,Dungeonator,HarmonyLib,UnityEngine' -or
    ($core.Usings.Name -join ',') -cne 'System,System.Collections.Generic,UnityEngine') { throw 'Changed host lexical using context' }
$plugin = Decl $bridge 'EtgMultiplayerPlugin'
$members = 'ModSessionFloorBridgeTailState','modSessionFloorBridgeTailState','ClientJournalRestore','RecoveryEscrowSnapshot',
    'CopyRecoveryVitals','RecoveryVitalsSame','clientJournalRestores','clientJournalRestoreGuard','clientJournalRestoreActive',
    'RecoveryBytesSame','ClientJournalRestoreCommitted','TryRebindClientJournal','RestoreClientJournalTransaction','RecoveryCommitPort'
$hostCode = @($plugin.Members | Where-Object { $members -ccontains (MemberName $_) })
if ($hostCode.Count -ne $members.Count) { throw 'Incomplete product bridge projection' }
$tail = Decl $plugin 'ModSessionFloorBridgeTailState'
$field = @($tail.Members | Where-Object { (MemberName $_) -ceq 'journalCommit' })
if ($field.Count -ne 1 -or $field[0].Modifiers.ToString() -cne 'internal readonly' -or
    @($plugin.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Type.ToString().Contains('RecoveryCommitCoordinator') }).Count) { throw 'Service must live once in the existing per-plugin state' }
$recovery = Source 'Session/EtgMultiplayerRecoveryCompletion.cs'
$pickups = Source 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs'
$money = Source 'Gameplay/ItemsAndOther/Economy/EtgMultiplayerIncome.cs'
$wire = Body (Source 'Session/EtgMultiplayerRecoveryJournal.cs') 'IWire'
$page = Body (Source 'Networking/EtgMultiplayerVitalsEquipmentWire.cs') 'Page'
$globals = (Body $money 'WalletApplication') + [Environment]::NewLine + (Body $money 'PersistState') + [Environment]::NewLine +
    (Body (Source 'Networking/EtgMultiplayerTransport.cs') 'PeerHandle')
$nativeRecords = @((Body $recovery 'RecoveryDrop'), (Body $recovery 'ClientRecoveryJournal'),
    (Body $pickups 'LocalDrop'), (Body $pickups 'PendingDrop'), (Body (Source 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickupState.cs') 'PickupState'),
    (Body (Source 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerVitals.cs') 'PlayerVitals'),
    (Body (Source 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerTeleporterEye.cs') 'TeleporterPositionTicket')) -join [Environment]::NewLine
$fixture = @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { value.destroyed = true; }
        public static bool operator ==(Object left, Object right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (ReferenceEquals(left, null)) return right.destroyed;
            return ReferenceEquals(right, null) && left.destroyed;
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class GameObject : Object
    {
        public PickupObject pickup;
        public bool activeSelf = true;
        public T GetComponent<T>() where T : class { return pickup as T; }
        public void SetActive(bool active) { activeSelf = active; }
    }
    public struct Vector2 { public float x, y; public static Vector2 zero { get { return new Vector2(); } } }
    public static class Mathf { public static int FloorToInt(float v) { return (int)Math.Floor(v); } }
}

namespace Dungeonator
{
    public enum CellType { FLOOR }
    public class Cell { public CellType type; }
    public class DungeonData
    {
        public bool valid = true;
        public bool CheckInBoundsAndValid(int x, int y) { return valid; }
        public Cell this[int x, int y] { get { return new Cell(); } }
    }
}
public class Transform { public Vector2 position; }
public class PickupObject { public GameObject gameObject; }
public class DebrisObject
{
    public GameObject gameObject;
    public T GetComponentInChildren<T>() where T : class { return gameObject.GetComponent<T>(); }
}
public static class PickupObjectDatabase
{
    public static PickupObject GetById(int id) { return id == 7 ? new PickupObject { gameObject = new GameObject() } : null; }
}
public static class LootEngine
{
    public static GameObject last;
    public static DebrisObject SpawnItem(GameObject source, Vector2 position, Vector2 velocity, float height,
        bool invalidUntilGrounded, bool doDefaultItemPoof, bool disableHeightBoost)
    {
        if (invalidUntilGrounded || doDefaultItemPoof || !disableHeightBoost) throw new Exception("spawn flags");
        last = new GameObject();
        last.pickup = new PickupObject { gameObject = last };
        GameManager.Instance.PrimaryPlayer.additionalItems.Add(last.pickup);
        return new DebrisObject { gameObject = last };
    }
}
public class PlayerController : UnityEngine.Object
{
    public object inventory = new object(), carriedConsumables = new object(), healthHaver = new object();
    public Transform transform = new Transform();
    public Vector2 CenterPosition { get { return transform.position; } }
    public List<PickupObject> additionalItems = new List<PickupObject>();
    public int DeathsThisRun, warps;
    public void WarpToPoint(Vector2 point, bool a, bool b) { if (a || !b) throw new Exception("warp flags"); warps++; }
}
public class Dungeon { public Dungeonator.DungeonData data = new Dungeonator.DungeonData(); }
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsFoyer, IsLoadingLevel;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public class SaveManager { public enum SaveSlot { A, B, C, D } }

namespace EtgMultiplayer
{
    [GLOBALS]
    internal static class ClientJournalCodecPolicy { [WIRE] }
    internal static class VitalsEquipmentWire { [PAGE] }
    internal static class WireSessionKey { public static string ShortId(Guid id) { return id.ToString(); } }
    internal static class NpcOxHeldItemRecovery
    {
        internal static void Restore(PlayerController player, byte flags, List<GameObject> created, object picked, object room)
        { EtgMultiplayerPlugin.Mark("ox-held"); }
    }

    public partial class EtgMultiplayerPlugin
    {
        [PRODUCT_BRIDGE]
        [RECORDS]
        internal sealed class Peer
        {
            public PeerHandle handle; public int assignedSlot;
            public uint originBinding, connectionGeneration; public Guid participantId; public bool transportRecoveryPending;
        }
        internal sealed class FloorDescriptor { public uint epoch; public int generation; public bool ready = true; }
        private sealed class RecoveryInventory { public byte flags; }
        private sealed class CrestRecoverySnapshot { }
        private sealed class NpcContribution { }
        private sealed class PreparedNpcTradeRestore { }
        private sealed class NpcJailRecovery { }
        private sealed class NpcOxProgress { }
        private sealed class GunSoulRecovery { public uint personalSequence; }
        private sealed class NpcGunslingTask { }
        private sealed class NpcShopRecovery { public object personal = new object(); }
        private sealed class NpcWinchesterGame { }

        private static EtgMultiplayerPlugin Instance;
        private readonly GameManager manager = new GameManager();
        private readonly List<string> calls = new List<string>();
        private static readonly object NpcGiverPicked = new object(), NpcGiverRoom = new object();
        private const int WorldEnvelopeSize = 36; // only the opaque envelope prefix is skipped; the fixture does not verify wire formats
        private readonly Guid participantId = Guid.NewGuid(), hostId = Guid.NewGuid(), runId = Guid.NewGuid(),
            wireSessionId = Guid.NewGuid(), branch = Guid.NewGuid();
        private uint sessionEpoch = 3, localOriginBinding = 2, nextHitSequence = 4;
        private byte mySlot = 1;
        private int myFloor = 1, lastFollowedFloor = 1, npcHostJournalGeneration = 2, npcTradeGeneration = 3, nextDropId = 10;
        private bool IsClient = true, sessionStarted = true, clientRecoveryRequired = true, clientHostResumeRequired,
            clientRecoveryCompletionActive, clientRecoveryInventoryPrepared;
        private object clientLoadingFloor, clientInventoryPreparation;
        private PeerHandle manualPeer = new PeerHandle { id = 5 };
        private Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private Dictionary<byte, Peer> remotePlayers = new Dictionary<byte, Peer>();
        private Dictionary<PlayerController, object> clientRecoveryCompletions = new Dictionary<PlayerController, object>();
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor { epoch = 3, generation = 1 };
        private ClientRecoveryJournal pendingClientJournal;
        private PlayerVitals localVitals = new PlayerVitals { deaths = 1 };
        private readonly WalletApplication wallet = new WalletApplication();
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private Action duringInstall, duringCleanup;
        private int captures, installs, installsReported, credits, renewals, creditedGeneration;
        private uint creditedSequence;
        private float creditedApplied;

        private sealed class Currency
        {
            public bool incomeBaselineInstalled, incomeWalletRestored;
            public Guid incomeBaselineId, incomeBranchAuthority;
            public readonly Baseline incomeBaselinePersistence;
            public Currency() { incomeBaselinePersistence = new Baseline(this); }
            public void InstallIncome() { incomeBaselineInstalled = true; Mark("income"); }
            public void SetWalletRestored(bool value) { incomeWalletRestored = value; Mark("wallet-restored"); }
        }
        private sealed class Baseline
        {
            readonly Currency currency;
            public Baseline(Currency currency) { this.currency = currency; }
            public void AdoptWalletBaseline(WalletApplication value) { currency.incomeBaselineId = value.PendingBaselineId; Mark("wallet-baseline"); }
            public void AdoptAuthoritativeBranch(Guid branch) { currency.incomeBranchAuthority = branch; Mark("branch"); }
        }
        private readonly Currency currencyState = new Currency();
        private sealed class SpawnFlag
        {
            public bool active;
            public void Enter() { active = true; Mark("stage"); }
            public void Restore(bool previous) { active = previous; Mark("unstage"); }
        }
        private sealed class PickupLocal { public readonly SpawnFlag spawn = new SpawnFlag(); }
        private readonly PickupLocal pickupsLocalState = new PickupLocal();
        private bool spawningSharedPickup { get { return pickupsLocalState.spawn.active; } }
        private sealed class Progress
        {
            public void RestoreDropId(int id) { Instance.nextDropId = id; Mark("drop-id"); }
            public void RestorePublishedHitSequence(uint value) { Instance.nextHitSequence = value; Mark("hit-seq"); }
            public void InstallCheckpointSnapshot(PlayerVitals value) { Instance.localVitals = value; Mark("vitals"); }
            public void RestoreJournal(uint? seq) { Mark("gun-world-seq"); }
            public void DiscardHandshake() { Mark("handshake-discard"); }
            public void InvalidateHandshake() { Mark("handshake-invalidate"); }
            public void RequestHandshake() { Mark("handshake-request"); }
        }
        private readonly Progress pickupGrantAndIdentity = new Progress(), combatProgress = new Progress(), localVitalsCheckpoint = new Progress(),
            clientRecoveryProgress = new Progress(), clientRecoveryGate = new Progress(), gunSoulOnlineReceipt = new Progress();

        private sealed class Ledger
        {
            public void RestoreCredit(byte generation, float applied, uint sequence)
            { Instance.credits++; Instance.creditedGeneration = generation; Instance.creditedApplied = applied; Instance.creditedSequence = sequence; Mark("credit"); }
        }
        private sealed class Effects { public readonly Ledger activeUseLedger = new Ledger(); }
        private readonly Effects activeEffectsState = new Effects();
        private sealed class Position
        {
            public void Cancel() { Mark("cancel"); }
            public void DeferCompleted(ClientJournalRestore r) { if (!r.completed) throw new Exception("early publish"); Mark("defer"); }
        }
        private readonly Position deferredTeleporterPosition = new Position();

        internal static void Mark(string step) { Instance.calls.Add(step); }
        private static void RequireRecovery(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
        private Guid ParticipantForSlot(int slot) { return slot == 0 ? hostId : participantId; }
        private bool RecoveryIdentityMatches(bool client, int slot, Guid wire, Guid run, Guid participant, uint epoch, uint binding)
        {
            return client && slot == mySlot && wire == wireSessionId && run == runId
                && participant == participantId && epoch == sessionEpoch && binding == localOriginBinding;
        }
        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer peer)
        { return slot == 0 && peer == remotePlayers[0] && peer.originBinding == binding && peer.participantId == hostId; }
        private static bool NativeFloorReady(FloorDescriptor d) { return d != null && d.ready; }
        private WalletApplication LocalWallet() { return wallet; }
        private void WaitForIncomeRecoveryWrite() { captures++; Mark("capture"); }
        private static void ValidateClientRecoveryAssets(ClientRecoveryJournal s) { Mark("assets"); }
        private static List<NpcContribution> PrepareNpcContributionRecords(List<NpcContribution> v) { Mark("prepare-npc"); return new List<NpcContribution>(v); }
        private PreparedNpcTradeRestore PrepareLocalNpcTrades(byte[] data) { Mark("prepare-trades"); return new PreparedNpcTradeRestore(); }
        private void ReconcileIncomeJournal(WalletApplication w) { Mark("prepare-wallet"); }
        private void RequireClientInventoryPreparation(ClientRecoveryJournal j, PlayerController p) { Mark("prepared"); }
        private void ApplyRecoveryInventory(PlayerController p, RecoveryInventory inv, GunSoulRecovery g) { installs++; Mark("inventory"); }
        private void RestoreCrestRecovery(CrestRecoverySnapshot c, PlayerController p) { Mark("crest"); }
        private static void RestoreNpcShopPersonal(PlayerController p, object value) { Mark("shop-personal"); }
        private static byte EquipmentKind(PickupObject source) { return 2; }
        private static byte[] EncodePickupState(PickupState s) { return new byte[] { (byte)s.pickupId, s.kind }; }
        private static PickupState ReadPickupMessage(byte[] inner, out int id, out Vector2 pos)
        { id = inner[0]; pos = Vector2.zero; return new PickupState { pickupId = inner[1], kind = 2 }; }
        private void ApplyPickupState(PickupObject p, PickupState state, bool inventory) { Mark("pickup-state"); }
        private static void DetachPickupInteraction(PickupObject pickup) { Mark("detach"); }
        private void RestoreGunSoulRecoveryAppearance(PlayerController p, GunSoulRecovery g)
        { Mark("appearance"); if (duringInstall != null) duringInstall(); }
        private void RestoreNpcShopRecovery(ClientJournalRestore r) { Mark("shop"); }
        private void RestoreNpcJailRecovery(ClientJournalRestore r) { Mark("jail"); }
        private void RestoreNpcOxSources(ClientJournalRestore r) { Mark("ox-sources"); }
        private void RestoreNpcGunslingTasks(ClientJournalRestore r) { Mark("gunsling"); }
        private void RestoreNpcWinchesterGames(ClientJournalRestore r) { Mark("winchester"); }
        private void RestoreGunSoulPersonalSequence(uint value) { Mark("gun-personal-seq"); }
        private void QueueGunSoulRecoveryWorld(GunSoulRecovery g, int floor, PlayerController player) { Mark("gun-world"); }
        private void InstallNpcContributionRecords(List<NpcContribution> records) { Mark("install-npc"); }
        private void InstallLocalNpcTrades(PreparedNpcTradeRestore records) { Mark("install-trades"); }
        private void RestoreActiveItemOrdinal(uint ordinal) { Mark("ordinal"); }
        private void RetainMountedCrestBindings(PlayerController p) { Mark("retain"); }
        private void CleanupNpcWinchesterRestore(ClientJournalRestore r) { Mark("clean-winchester"); if (duringCleanup != null) duringCleanup(); }
        private void CleanupNpcGunslingRestore(ClientJournalRestore r) { Mark("clean-gunsling"); }
        private void CancelNpcShopRecovery(ClientJournalRestore r) { Mark("clean-shop"); }
        private void LogBoth(string text)
        {
            if (text.StartsWith("Client recovery receipt renewed")) { renewals++; Mark("renewed"); }
            if (text.StartsWith("Client recovery inventory and operation journal restored")) { installsReported++; Mark("published"); }
        }

        // Test codec: freezes only the fields consumed by this projection and always
        // decodes a different native record. No actual game wire or save is opened.
        private static byte[] EncodeClientJournal(ClientRecoveryJournal j)
        {
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms))
            {
                w.Write(j.identity.ToByteArray()); w.Write(j.host.ToByteArray()); w.Write(j.slot); w.Write(j.epoch); w.Write(j.floor);
                w.Write(j.damageWire.ToByteArray()); w.Write(j.damageGeneration); w.Write(j.damageApplied); w.Write(j.damageSequence);
                w.Write(j.incomeBranch.ToByteArray()); w.Write(j.incomeCommit); w.Write(j.incomeCumulative);
                w.Write(j.nextDrop); w.Write(j.hitSequence); w.Write(j.activeItemUseOrdinal); w.Write(j.position.x); w.Write(j.position.y);
                w.Write(j.vitals.deaths); w.Write(j.inventory.flags); w.Write(j.gunslingTasks.Count); w.Write(j.npcWinchesterGames.Count);
                w.Write(j.grants.Count); foreach (int grant in j.grants) w.Write(grant);
                w.Write(j.drops.Count);
                foreach (RecoveryDrop drop in j.drops)
                { w.Write(drop.operation); w.Write(drop.rejected); w.Write(drop.packet.Length); w.Write(drop.packet); }
                w.Flush(); return ms.ToArray();
            }
        }

        private static ClientRecoveryJournal DecodeClientJournal(byte[] bytes)
        {
            using (BinaryReader r = new BinaryReader(new MemoryStream(bytes)))
            {
                ClientRecoveryJournal j = new ClientRecoveryJournal();
                j.identity = new Guid(r.ReadBytes(16)); j.host = new Guid(r.ReadBytes(16)); j.slot = r.ReadByte(); j.epoch = r.ReadUInt32(); j.floor = r.ReadInt32();
                j.damageWire = new Guid(r.ReadBytes(16)); j.damageGeneration = r.ReadByte(); j.damageApplied = r.ReadSingle(); j.damageSequence = r.ReadUInt32();
                j.incomeBranch = new Guid(r.ReadBytes(16)); j.incomeCommit = r.ReadUInt64(); j.incomeCumulative = r.ReadInt64();
                j.nextDrop = r.ReadInt32(); j.hitSequence = r.ReadUInt32(); j.activeItemUseOrdinal = r.ReadUInt32();
                j.position = new Vector2 { x = r.ReadSingle(), y = r.ReadSingle() };
                j.vitals = new PlayerVitals { deaths = r.ReadInt32() }; j.inventory = new RecoveryInventory { flags = r.ReadByte() };
                for (int n = r.ReadInt32(); n > 0; n--) j.gunslingTasks.Add(new NpcGunslingTask());
                for (int n = r.ReadInt32(); n > 0; n--) j.npcWinchesterGames.Add(new NpcWinchesterGame());
                for (int n = r.ReadInt32(); n > 0; n--) j.grants.Add(r.ReadInt32());
                for (int n = r.ReadInt32(); n > 0; n--) j.drops.Add(new RecoveryDrop { operation = r.ReadInt32(), rejected = r.ReadBoolean(), packet = r.ReadBytes(r.ReadInt32()) });
                j.shop = new NpcShopRecovery(); j.gunSoul = new GunSoulRecovery(); return j;
            }
        }

        private EtgMultiplayerPlugin() { Activate(); SetPeers(manualPeer.id); }
        private void Activate() { Instance = this; GameManager.Instance = manager; }
        private void SetPeers(int id)
        {
            manualPeer = new PeerHandle { id = id };
            peers[manualPeer] = new Peer { handle = manualPeer, participantId = hostId, originBinding = 12, connectionGeneration = (uint)id };
            remotePlayers[0] = new Peer { handle = manualPeer, participantId = hostId, originBinding = 19, connectionGeneration = (uint)id };
        }
        private void Advance()
        {
            myFloor++; lastFollowedFloor = myFloor; currentFloorDescriptor = new FloorDescriptor { generation = myFloor, epoch = sessionEpoch };
            manager.Dungeon = new Dungeon();
        }
        private ClientRecoveryJournal Journal(bool withDrop)
        {
            ClientRecoveryJournal j = new ClientRecoveryJournal { identity = participantId, host = hostId, slot = mySlot,
                epoch = sessionEpoch, floor = myFloor, incomeBranch = branch, incomeCommit = 7, incomeCumulative = 50,
                nextDrop = 52, hitSequence = 31, activeItemUseOrdinal = 17, damageWire = wireSessionId,
                damageGeneration = 4, damageApplied = 12.5f, damageSequence = 81,
                vitals = new PlayerVitals { deaths = 3 }, inventory = new RecoveryInventory { flags = 2 } };
            j.grants.Add(31); j.npcWinchesterGames.Add(new NpcWinchesterGame()); j.gunslingTasks.Add(new NpcGunslingTask());
            if (withDrop)
            {
                byte[] bytes = new byte[WorldEnvelopeSize + 2]; bytes[WorldEnvelopeSize] = 41; bytes[WorldEnvelopeSize + 1] = 7;
                j.drops.Add(new RecoveryDrop { operation = 41, packet = bytes });
            }
            pendingClientJournal = j; return j;
        }
        private ClientJournalRestore Receipt()
        {
            ClientJournalRestore r; clientJournalRestores.TryGetValue(manager.PrimaryPlayer, out r); return r;
        }
        private static int checks, rejects;
        private static void Check(bool ok, string label)
        { checks++; if (!ok) throw new Exception("FAILED " + label); }
        private static void Reject(Action action, Type type, string message)
        {
            try { action(); }
            catch (Exception e) { Check(e.GetType() == type && e.Message == message, "expected " + message + "; got " + e); rejects++; return; }
            throw new Exception("accepted: " + message);
        }
        private static void RejectReplay(EtgMultiplayerPlugin p, ClientRecoveryJournal journal)
        {
            Reject(delegate { p.RestoreClientJournalTransaction(journal); }, typeof(InvalidDataException), "This native recovery attempt cannot be replayed.");
        }
        private static void FirstAndRenewal()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            ClientRecoveryJournal j = p.Journal(true);
            p.RestoreClientJournalTransaction(j);
            string trace = String.Join(",", p.calls.ToArray());
            const string expected = "cancel,capture,assets,prepare-npc,prepare-trades,prepare-wallet,inventory,crest,shop-personal,stage,unstage,pickup-state,detach,appearance,shop,ox-held,jail,ox-sources,gunsling,winchester,gun-personal-seq,gun-world-seq,gun-world,install-npc,install-trades,income,wallet-baseline,wallet-restored,branch,drop-id,hit-seq,vitals,ordinal,credit,defer,published";
            Check(trace == expected, "capture/prepare/stage/native/publish order: " + trace);
            ClientJournalRestore first = p.Receipt();
            Check(first != null && first.completed && first.started && !first.failed && !p.clientJournalRestoreActive, "first receipt");
            Check(p.ClientJournalRestoreCommitted(j) && !System.Object.ReferenceEquals(first.snapshot, j), "independent freeze");
            Check(p.credits == 1 && p.creditedGeneration == 4 && p.creditedSequence == 81 && p.creditedApplied == 12.5f, "exact credit");
            Check(p.wallet.InMemoryAppliedCommit == 7 && p.wallet.DurableAppliedEarned == 50 && p.manager.PrimaryPlayer.DeathsThisRun == 3, "managed publish");
            Check(p.pendingDrops.Count == 1 && !p.pendingDrops[41].escrow.debris.gameObject.activeSelf && p.completedPickupGrants.SetEquals(new int[] {31}), "staged escrow published once");
            p.calls.Clear(); p.RestoreClientJournalTransaction(j);
            Check(p.calls.Count == 0 && System.Object.ReferenceEquals(first, p.Receipt()), "identical same floor is idempotent");
            j.activeItemUseOrdinal++;
            Check(!p.ClientJournalRestoreCommitted(j) && p.ClientJournalRestoreCommitted(j, false), "strict/owner-only committed distinction");
            RejectReplay(p, j);
            p.Advance();
            RejectReplay(p, j);
            Check(System.Object.ReferenceEquals(first, p.Receipt()) && p.captures == 1 && p.installs == 1 && !p.clientJournalRestoreActive, "changed bytes never renewed or applied");
            j.activeItemUseOrdinal--; p.currentFloorDescriptor.ready = false;
            RejectReplay(p, j);
            p.currentFloorDescriptor.ready = true;
            p.RestoreClientJournalTransaction(j);
            Check(String.Join(",", p.calls.ToArray()) == "capture,renewed", "floor renew only captures");
            Check(p.renewals == 1 && p.installsReported == 1 && p.credits == 1 && p.installs == 1 && p.manager.PrimaryPlayer.warps == 1, "no effects on later floor");
            Check(!System.Object.ReferenceEquals(first, p.Receipt()) && p.Receipt().floor == 2 && p.ClientJournalRestoreCommitted(j), "renew anchored to advanced world");

            p.calls.Clear(); ClientJournalRestore before = p.Receipt(); p.localOriginBinding++; p.SetPeers(9); p.Advance();
            p.RestoreClientJournalTransaction(j);
            Check(System.Object.ReferenceEquals(before, p.Receipt()) && p.Receipt().floor == 3 && p.Receipt().binding == p.localOriginBinding, "rebind and floor atomically");
            Check(String.Join(",", p.calls.ToArray()) == "handshake-discard,handshake-invalidate,handshake-request" && p.credits == 1 && p.captures == 2, "rebind no replay");
            p.manager.PrimaryPlayer = new PlayerController();
            Reject(delegate { p.RestoreClientJournalTransaction(j); }, typeof(InvalidDataException), "A completed recovery attempt cannot be adopted by another player.");
        }
        private static void IndependentAndNested()
        {
            EtgMultiplayerPlugin a = new EtgMultiplayerPlugin(), b = new EtgMultiplayerPlugin();
            b.manager.PrimaryPlayer = a.manager.PrimaryPlayer;
            ClientRecoveryJournal ja = a.Journal(false), jb = b.Journal(false); a.Activate();
            a.duringInstall = delegate {
                Check(a.clientJournalRestoreActive && !b.clientJournalRestoreActive && b.Receipt() == null, "per-host owner while installing");
                Reject(delegate { a.RestoreClientJournalTransaction(ja); }, typeof(InvalidDataException), "Client journal restoration is already in progress.");
                Check(a.clientJournalRestoreActive && !a.Receipt().failed, "inner rejection cannot clear outer guard or poison receipt");
                try { b.Activate(); b.RestoreClientJournalTransaction(jb); }
                finally { a.Activate(); }
                Check(a.clientJournalRestoreActive && !b.clientJournalRestoreActive && b.Receipt().completed, "second plugin commits same player independently");
            };
            a.RestoreClientJournalTransaction(ja);
            Check(!a.clientJournalRestoreActive && !b.clientJournalRestoreActive && a.credits == 1 && b.credits == 1, "both guards cleared");
            Check(!System.Object.ReferenceEquals(a.Receipt(), b.Receipt()), "distinct receipts");
            a.clientJournalRestores.Clear(); a.clientJournalRestoreGuard.Clear();
            Check(a.Receipt() == null && b.Receipt() != null, "separate clear effects");
        }
        private static void FailAndQuarantine()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            ClientRecoveryJournal j = p.Journal(true); p.completedPickupGrants.Add(9);
            p.duringInstall = delegate { throw new ApplicationException("injected install"); };
            Reject(delegate { p.RestoreClientJournalTransaction(j); }, typeof(ApplicationException), "injected install");
            ClientJournalRestore failed = p.Receipt();
            Check(failed != null && failed.started && failed.failed && !failed.completed && !p.clientJournalRestoreActive, "failure quarantined and guard cleared");
            Check(!p.ClientJournalRestoreCommitted(j) && p.credits == 0 && !p.currencyState.incomeBaselineInstalled && p.wallet.InMemoryAppliedEarned == 0, "failure not published");
            Check(p.pendingDrops.Count == 0 && p.completedPickupGrants.SetEquals(new int[] {9}) && LootEngine.last.destroyed
                && p.manager.PrimaryPlayer.additionalItems.Count == 0 && !p.spawningSharedPickup, "staged escrow destroyed without publication");
            Check(String.Join(",", p.calls.ToArray()).EndsWith("appearance,retain,clean-winchester,clean-gunsling,clean-shop"), "ordered failure cleanup");
            RejectReplay(p, j); p.Advance(); RejectReplay(p, j);
            Check(p.credits == 0 && p.installs == 1, "failed never renewable");
            p.duringInstall = null; p.manager.PrimaryPlayer = new PlayerController(); p.RestoreClientJournalTransaction(j);
            Check(p.Receipt().completed && p.credits == 0 && p.installs == 2, "fresh owner retries; earlier-floor credit never applied");

            EtgMultiplayerPlugin q = new EtgMultiplayerPlugin(); ClientRecoveryJournal jq = q.Journal(false);
            q.duringInstall = delegate { throw new ApplicationException("install"); };
            q.duringCleanup = delegate { throw new IOException("cleanup"); };
            Reject(delegate { q.RestoreClientJournalTransaction(jq); }, typeof(IOException), "cleanup");
            Check(!q.clientJournalRestoreActive && q.Receipt().failed && q.credits == 0, "finally also clears throwing cleanup");
        }
        private static void CapacityAndCredit()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            PlayerController retired = null;
            for (int i = 0; i < 8; i++) {
                p.manager.PrimaryPlayer = new PlayerController(); ClientRecoveryJournal j = p.Journal(false);
                if (i == 0) retired = p.manager.PrimaryPlayer;
                p.RestoreClientJournalTransaction(j);
                Check(p.Receipt().completed && p.installs == i + 1, "accept slot " + (i + 1));
            }
            p.calls.Clear(); p.manager.PrimaryPlayer = new PlayerController(); ClientRecoveryJournal ninth = p.Journal(false);
            Reject(delegate { p.RestoreClientJournalTransaction(ninth); }, typeof(InvalidDataException), "Recovery attempt capacity exhausted.");
            Check(!p.clientJournalRestoreActive && p.calls.Count == 0 && p.Receipt() == null && p.installs == 8, "ninth rejected before capture");
            retired.destroyed = true; ninth.damageWire = Guid.NewGuid(); int credits = p.credits;
            p.RestoreClientJournalTransaction(ninth);
            ClientJournalRestore discarded;
            Check(p.Receipt().completed && !p.clientJournalRestores.TryGetValue(retired, out discarded), "destroyed player retired to free one slot");
            Check(p.credits == credits, "same floor with different wire gets no credit");
            p.clientJournalRestores.Remove(p.manager.PrimaryPlayer);
            Check(p.Receipt() == null, "completion removes only that player's receipt");
        }
        public static string W2102Run()
        {
            FirstAndRenewal(); IndependentAndNested(); FailAndQuarantine(); CapacityAndCredit();
            return "W21-02 C#5 offline: " + checks + "/" + checks + " checks, " + rejects + " expected rejections; real coordinator + native port, synthetic game/codec.";
        }
    }
}
'@

$fixture = $fixture.Replace('[GLOBALS]', $globals).Replace('[WIRE]', $wire).Replace('[PAGE]', $page)
$fixture = $fixture.Replace('[PRODUCT_BRIDGE]', (($hostCode | ForEach-Object { $_.ToFullString() }) -join [Environment]::NewLine)).Replace('[RECORDS]', $nativeRecords)
$fixtureTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture, $opt, 'W21-02-native-doubles.cs')
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator | Sort-Object -Unique)) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
}
$settings = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$coreTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($core.ToFullString(), $opt, 'EtgMultiplayerRecoveryCommit.cs')
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('RecoveryCommitW2102', [Microsoft.CodeAnalysis.SyntaxTree[]]@($coreTree, $fixtureTree), $refs, $settings)
$stream = [IO.MemoryStream]::new()
try {
    $emit = $comp.Emit($stream)
    if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
    $assembly = [Reflection.Assembly]::Load($stream.ToArray())
    $method = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true).GetMethod('W2102Run')
    try { $method.Invoke($null, $null) } catch { throw $_.Exception.GetBaseException() }
} finally { $stream.Dispose() }
