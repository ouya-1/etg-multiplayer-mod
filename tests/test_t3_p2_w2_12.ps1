#requires -Version 7.0
# #2653. No game, output directory, or on-disk compiler products.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class OxAudit12
{
    const string Core = "NpcOxSnapshotRecoveryCore";
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static readonly HashSet<string> Targets = new HashSet<string> {
        "npcOxLocal", "npcOxSendTimer", "npcOxAwaitingSnapshot"
    };

    static SyntaxNode Parse(string text)
    {
        return CSharpSyntaxTree.ParseText(text, Options).GetRoot();
    }

    // No production readers outside the owner: reject even aliases or writes through a child.
    static bool Violates(SyntaxNode root, ClassDeclarationSyntax owner)
    {
        foreach (var token in root.DescendantTokens())
        {
            if (!token.IsKind(SyntaxKind.IdentifierToken) || !Targets.Contains(token.ValueText)) continue;
            var at = token.Parent.AncestorsAndSelf();
            if (owner == null || at.OfType<TypeDeclarationSyntax>().FirstOrDefault() != owner
                || at.OfType<ArgumentSyntax>().Any(a => a.RefKindKeyword.RawKind != 0)) return true;
        }
        return false;
    }

    static string Tokens(SyntaxNode node)
    {
        return string.Concat(node.DescendantTokens().Select(t => t.Text));
    }

    static bool ResetOrder(ClassDeclarationSyntax owner)
    {
        var clear = owner.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "Clear");
        return Tokens(clear.Body) == "{npcOxLocal=null;npcOxSendTimer=0f;npcOxAwaitingSnapshot=false;}";
    }

    public static string Audit(string src)
    {
        string path = Path.Combine(src, "World", "EtgMultiplayerNpcOxSnapshotRecoveryCore.cs");
        var files = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        int cores = 0, holders = 0, controls = 0;
        foreach (string file in files)
        {
            var root = Parse(File.ReadAllText(file));
            var owner = file == path ? root.DescendantNodes().OfType<ClassDeclarationSyntax>()
                .Single(c => c.Identifier.ValueText == Core) : null;
            if (Violates(root, owner)) throw new Exception("External Ox access or ref/out: " + file);
            if (owner != null)
            {
                cores++;
                var fields = owner.Members.OfType<FieldDeclarationSyntax>().ToArray();
                var ns = owner.Parent as NamespaceDeclarationSyntax;
                if (ns == null || ns.Name.ToString() != "EtgMultiplayer" || ns.Members.Count != 1
                    || !owner.Modifiers.Any(SyntaxKind.InternalKeyword) || !owner.Modifiers.Any(SyntaxKind.SealedKeyword)
                    || fields.Length != 3 || fields.Any(f => !f.Modifiers.Any(SyntaxKind.PrivateKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword))
                    || !Targets.SetEquals(fields.SelectMany(f => f.Declaration.Variables.Select(v => v.Identifier.ValueText))))
                    throw new Exception("Expected three private instance fields");
                if (!ResetOrder(owner)) throw new Exception("Ox clear order");
            }
            foreach (var f in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
            {
                if (f.Declaration.Type.ToString() != Core) continue;
                if (Tokens(f) != "privatereadonlyNpcOxSnapshotRecoveryCorenpcOxRecovery=newNpcOxSnapshotRecoveryCore();")
                    throw new Exception("Expected readonly per-plugin owner");
                holders++;
            }
        }
        if (cores != 1 || holders != 1) throw new Exception("Owner count");

        foreach (string change in new[] { "npcOxLocal = null;", "s.npcOxLocal.Arm.State = 3;",
            "npcOxLocal.Revision++;", "this.npcOxSendTimer -= dt;", "M(ref s.npcOxLocal);",
            "M(out npcOxAwaitingSnapshot);", "var p = s.npcOxLocal;" })
        {
            var bad = Parse("class Other { void M() {" + change + "} }");
            if (bad.ContainsDiagnostics || !Violates(bad, null)) throw new Exception("Missed " + change);
            controls++;
        }
        foreach (string change in new[] { "M(ref npcOxSendTimer);", "M(out npcOxLocal.Taken);" })
        {
            var bad = Parse("class Owner { void M() {" + change + "} }");
            if (bad.ContainsDiagnostics || !Violates(bad, bad.DescendantNodes().OfType<ClassDeclarationSyntax>().Single()))
                throw new Exception("Missed owner " + change);
            controls++;
        }
        var swapped = Parse("class Owner { void Clear() { npcOxSendTimer=0f; npcOxLocal=null; npcOxAwaitingSnapshot=false; } }");
        if (swapped.ContainsDiagnostics || ResetOrder(swapped.DescendantNodes().OfType<ClassDeclarationSyntax>().Single()))
            throw new Exception("Missed reset permutation");
        controls++;
        return "src=" + files.Length + " private=3 owner=1 externalWrites=0 ref/out=0 negatives=" + controls + "/" + controls;
    }

    public static string Select(string path, string type, string names)
    {
        var root = Parse(File.ReadAllText(path));
        if (root.ContainsDiagnostics) throw new Exception("C#5 syntax: " + path);
        var declaration = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == type);
        if (names == "*") return declaration.ToString();
        var members = declaration.Members;
        return string.Join(Environment.NewLine, names.Split(' ').Select(name => members.Single(m =>
            (m is MethodDeclarationSyntax && ((MethodDeclarationSyntax)m).Identifier.ValueText == name)
            || (m is TypeDeclarationSyntax && ((TypeDeclarationSyntax)m).Identifier.ValueText == name)
            || (m is FieldDeclarationSyntax && ((FieldDeclarationSyntax)m).Declaration.Variables
                .Any(v => v.Identifier.ValueText == name))).ToString()));
    }
}
'@
$audit = [OxAudit12]::Audit($src)
function OxMembers($part, $names) {
    [OxAudit12]::Select((Join-Path $src "World/EtgMultiplayerNpcOx$part.cs"), 'EtgMultiplayerPlugin', $names)
}
$members = @(
    OxMembers Sources 'PendingNpcOxDrop NpcOxOwner NpcOxSourcesTailState npcOxSourcesTail npcOxRecovery'
    OxMembers Sources 'RefreshNpcOxProgress DistributeNpcOxSources NpcOxPickupPostfix NpcOxCombinedPostfix'
    OxMembers Sources 'ApplyNpcOxSnapshotProgress PersistNpcOxSnapshot PublishNpcOxReport'
    OxMembers Sources 'AcceptNpcOxReport NpcOxTileset HandleClientNpcOxSource ProcessReceivedNpcOxSource ShowNpcOxSources TickNpcOxSources ClearNpcOxSources'
    OxMembers Sources 'CaptureNpcOxProgress WriteNpcOxProgress ReadNpcOxProgress PrepareNpcOxRecovery ApplyNpcOxPersonalProgress RestoreNpcOxSources RetireNpcOxTakenSources'
)
$journalRules = [OxAudit12]::Select((Join-Path $src 'World/EtgMultiplayerNpcOxJournal.cs'), 'OxRecoveryJournalRules', '*')
$held = [OxAudit12]::Select((Join-Path $src 'World/EtgMultiplayerNpcOxRecovery.cs'), 'NpcOxHeldItemRecovery', 'ArmHeld NpcOxArmPicked NpcOxBalloonsPicked NpcOxItemFlag Capture IsPickedUp Restore')
$protocol = [OxAudit12]::Select((Join-Path $src 'Networking/EtgMultiplayerProtocol.cs'), 'WireProtocol', 'Magic Revision')
$wire = [IO.File]::ReadAllText((Join-Path $src 'Networking/EtgMultiplayerNpcOxSourceWire.cs'))
$core = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerNpcOxSnapshotRecoveryCore.cs'))
$sceneCache = [IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerRecoveryScenes.cs'))
$projection = @"
using System.Collections.Generic;
using System.Reflection;
$wire
$core
$sceneCache
namespace Dungeonator { internal class Dungeon {} }
namespace UnityEngine.SceneManagement {
    internal struct Scene {}
    internal enum LoadSceneMode { Single, Additive }
    internal static class SceneManager {
        public static event Action<Scene, LoadSceneMode> sceneLoaded;
        internal static void Load() { if (sceneLoaded != null) sceneLoaded(new Scene(), LoadSceneMode.Additive); }
        internal static int Subscribers { get { return sceneLoaded == null ? 0 : sceneLoaded.GetInvocationList().Length; } }
    }
}
namespace EtgMultiplayer
{
    using PickupObject = EtgMultiplayerPlugin.PickupObject;
    using PlayerController = EtgMultiplayerPlugin.PlayerController;
    using RobotArmItem = EtgMultiplayerPlugin.RobotArmItem;
    using RobotArmBalloonsItem = EtgMultiplayerPlugin.RobotArmBalloonsItem;
    using UnityEngine = EtgMultiplayerPlugin.UnityEngine;
    using GameObject = EtgMultiplayerPlugin.GameObject;
    using GameActor = EtgMultiplayerPlugin.GameActor;
    using AIActor = EtgMultiplayerPlugin.AIActor;
    using BalloonAttachmentDoer = EtgMultiplayerPlugin.BalloonAttachmentDoer;
    using BasicInteractItemGiver = EtgMultiplayerPlugin.BasicInteractItemGiver;
    using RoomHandler = EtgMultiplayerPlugin.RoomHandler;
    using GlobalItemIds = EtgMultiplayerPlugin.GlobalItemIds;
    using PickupObjectDatabase = EtgMultiplayerPlugin.PickupObjectDatabase;
    using SpriteOutlineManager = EtgMultiplayerPlugin.SpriteOutlineManager;
    using Resources = EtgMultiplayerPlugin.Resources;
    using Mathf = EtgMultiplayerPlugin.Mathf;
    $journalRules
    internal static class NpcOxHeldItemRecovery { $held }
    internal struct FloorScenes {
        internal static int builds;
        internal FloorScenes(Dungeonator.Dungeon dungeon) { builds++; }
        internal bool Contains(EtgMultiplayerPlugin.GameObject obj) { return obj.inFloor; }
    }
    internal class GameManager : Dungeonator.Dungeon {
            public static GameManager Instance = new GameManager();
            public bool IsFoyer;
            public EtgMultiplayerPlugin.PlayerController PrimaryPlayer = new EtgMultiplayerPlugin.PlayerController();
            public GameManager Dungeon { get { return this; } }
            public GameManager tileIndices { get { return this; } }
            public EtgMultiplayerPlugin.GlobalDungeonData.ValidTilesets tilesetId = EtgMultiplayerPlugin.GlobalDungeonData.ValidTilesets.MINEGEON;
        }
    internal enum GungeonFlags { META_SHOP_EVER_SEEN_ROBOT_ARM, META_SHOP_DELIVERED_ROBOT_ARM, META_SHOP_RECEIVED_ROBOT_ARM_REWARD }
    internal class GameStatsManager {
        public static GameStatsManager Instance = new GameStatsManager();
        public int CurrentRobotArmFloor = 5;
        public HashSet<GungeonFlags> m_flags = new HashSet<GungeonFlags>();
    }
    static class WireProtocol { $protocol }
    public partial class EtgMultiplayerPlugin
    {
        $($members -join [Environment]::NewLine)
"@ + @'

        // Native boundaries only. A destroyed Unity pickup compares null without losing identity.
        private static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private bool sessionStarted = true, IsClient = true, ClientRecoveryBlocked, CheckpointLocalBlocked;
        private Guid participantId = Guid.NewGuid(), connectionProcessId = Guid.NewGuid();
        private int manualPeer = 5, currentEnvelopeBinding = 4;
        private Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private Dictionary<ushort, EnemyState> enemyStates = new Dictionary<ushort, EnemyState>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private int retired, persisted, floorChecks, floorAtCheck;
        private float timerAtRetire;
        private uint revisionAtRetire, revisionAtPersist;
        private int myFloor { get { floorChecks++; floorAtCheck = GameStatsManager.Instance.CurrentRobotArmFloor; return 7; } }
        private class Peer { public Guid participantId, processIdentity; public int handle, assignedSlot, originBinding; public bool recoveryRequired; }
        private class ClientRecoveryJournal { public int floor; public NpcOxProgress ox; }
        private class ClientJournalRestore { public ClientRecoveryJournal snapshot; public PlayerController player; }
        private bool CanCreateEnemyDummies() { return true; }
        private void SendWorldPacket(byte[] packet, int handle) { sent.Add(packet); }
        private bool PersistClientRecovery() { persisted++; revisionAtPersist = Local.Revision; return true; }
        private void AssignNpcOxCarriers(NpcOxOwner owner) {}
        private static void ResolvePendingNpcOxDrops(NpcOxOwner owner) {}
        private enum TrackedStats { TIMES_CLEARED_FORGE }
        private static float NpcOxPersonalStat(GameStatsManager stats, TrackedStats stat) { return 0f; }
        internal static class Mathf {
            public static int Clamp(int v, int min, int max) { return Math.Min(max, Math.Max(min, v)); }
            public static int Min(int x, int y) { return Math.Min(x, y); }
        }
        internal static class GlobalDungeonData { public enum ValidTilesets { FORGEGEON, CATACOMBGEON, MINEGEON, GUNGEON, CASTLEGEON } }
        public class DungeonData {
            public void DistributeComplexSecretPuzzleItems(List<PickupObject> items, RoomHandler room, bool prefer, float chance) {
                throw new Exception("unexpected native distribution");
            }
        }
        public class RoomHandler {
            public static List<object> unassignedInteractableObjects = new List<object>();
            public object deregistered;
            public void DeregisterInteractable(object o) { deregistered = o; }
        }
        internal class BasicInteractItemGiver {
            public int pickupIdToGive; public bool enabled = true, destroyThisOnAcquisition, picked;
            public object sprite; public GameObject gameObject = new GameObject(); public RoomHandler room = new RoomHandler();
        }
        private static readonly FieldInfo NpcGiverRoom = typeof(BasicInteractItemGiver).GetField("room");
        private static readonly FieldInfo NpcGiverPicked = typeof(BasicInteractItemGiver).GetField("picked");
        internal class GameActor {}
        internal class AIActor : GameActor { public GameObject gameObject; public List<PickupObject> AdditionalSimpleItemDrops = new List<PickupObject>(); }
        private class EnemyState { public AIActor actor; }
        private struct Vector2 { public static Vector2 zero; }
        private struct Vector3 { public Vector3(float x, float y, float z) {} }
        internal class PlayerController : GameActor {
            public void AcquirePuzzleItem(PickupObject item) {
                if (!HeldCreated.Contains(item.gameObject)) throw new Exception("acquired before rollback registration");
                additionalItems.Add(item);
            }
            public List<PickupObject> additionalItems = new List<PickupObject>();
            public void UsePuzzleItem(PickupObject item) { additionalItems.Remove(item); }
        }
        public class GameObject {
            public bool destroyed, active = true, inFloor = true;
            public object component;
            public GameObject scene { get { return this; } }
            public bool IsValid() { return true; }
            public void SetActive(bool value) { active = value; }
            public T GetComponent<T>() where T : new() { return component is T ? (T)component : new T(); }
        }
        internal static class UnityEngine {
            public static class Object {
                public static void Destroy(GameObject obj) { obj.destroyed = true; }
                public static GameObject Instantiate(GameObject obj) {
                    if (obj.component is RobotArmItem) return new RobotArmItem().gameObject;
                    if (obj.component is RobotArmBalloonsItem) return new RobotArmBalloonsItem().gameObject;
                    return new GameObject();
                }
            }
        }
        public class Toggle { public bool enabled = true; }
        public class PickupObject {
            public bool enabled = true; public object sprite; public Toggle specRigidbody = new Toggle(), renderer = new Toggle();
            public GameObject gameObject = new GameObject();
            public PickupObject() {gameObject.component = this;}
            public void GetRidOfMinimapIcon() {}
            public static bool operator ==(PickupObject a, PickupObject b) {
                return ReferenceEquals(a,b) || (ReferenceEquals(b,null) && a.gameObject.destroyed);
            }
            public static bool operator !=(PickupObject a, PickupObject b) { return !(a == b); }
            public override bool Equals(object o) { return ReferenceEquals(this,o); }
            public override int GetHashCode() { return base.GetHashCode(); }
        }
        internal class RobotArmItem : PickupObject { private bool m_pickedUp; public bool Picked { get { return m_pickedUp; } } }
        internal class RobotArmBalloonsItem : PickupObject { private bool m_pickedUp; public bool Picked { get { return m_pickedUp; } } public PickupObject BalloonAttachPrefab = new PickupObject(); }
        internal static class SpriteOutlineManager { internal static void RemoveOutlineFromSprite(object sprite) {} }
        internal class BalloonAttachmentDoer {
            public GameObject gameObject = new GameObject();
            public GameActor AttachTarget;
            public void Initialize(GameActor a) {AttachTarget = a; if (a is PlayerController) Resources.attachments.Add(this);}
        }
        internal static class Resources {
            internal static readonly List<BalloonAttachmentDoer> attachments = new List<BalloonAttachmentDoer>();
            internal static PlayerController[] holders = new PlayerController[0];
            internal static BasicInteractItemGiver[] givers = new BasicInteractItemGiver[0];
            public static PickupObject[] drops = new PickupObject[0];
            public static T[] FindObjectsOfTypeAll<T>() {
                if (typeof(T) == typeof(PlayerController)) {
                    Instance.retired++; Instance.timerAtRetire = Instance.Timer; Instance.revisionAtRetire = Instance.Local.Revision;
                    return (T[])(object)holders;
                }
                if (typeof(T) == typeof(BalloonAttachmentDoer)) return (T[])(object)attachments.ToArray();
                if (typeof(T) == typeof(BasicInteractItemGiver)) return (T[])(object)givers;
                return typeof(T) == typeof(PickupObject) ? (T[])(object)drops : new T[0]; }
        }
        internal static class GlobalItemIds { public const int RobotArm = 1, RobotBalloons = 2; }
        internal static class PickupObjectDatabase {
            public static PickupObject GetById(int id) { return id == GlobalItemIds.RobotArm ? (PickupObject)new RobotArmItem() : new RobotArmBalloonsItem(); }
        }
        private class DebrisObject : GameObject {}
        private static class LootEngine {
            public static DebrisObject SpawnItem(GameObject obj, Vector3 pos, Vector2 dir, float force, bool a, bool b) { return new DebrisObject(); }
        }

        // Read private defaults and ordering without adding test accessors to production.
        private object Field(string name) {
            return typeof(NpcOxSnapshotRecoveryCore).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(npcOxRecovery);
        }
        private float Timer { get { return (float)Field("npcOxSendTimer"); } }
        private NpcOxProgress Local { get { return (NpcOxProgress)Field("npcOxLocal"); } }
        private bool Empty { get { return Local == null && Timer == 0f && !npcOxRecovery.AwaitingSnapshot; } }
        private static int checks;
        private static void Check(bool ok, string label) {
            if (!ok) throw new Exception(label);
            checks++;
        }
        private static EtgMultiplayerPlugin Fresh() {
            GameStatsManager.Instance = new GameStatsManager();
            GameManager.Instance = new GameManager();
            Resources.drops = new PickupObject[0];
            Resources.holders = new PlayerController[0];
            Resources.givers = new BasicInteractItemGiver[0];
            return Instance = new EtgMultiplayerPlugin();
        }
        private static byte[] Snapshot(NpcOxProgress progress) {
            return NpcOxSourceWire.Write(progress, NpcOxSourceWire.Snapshot, ProtocolRevision);
        }

        static readonly List<GameObject> HeldCreated = new List<GameObject>();
        static void HeldRestoreCases() {
            var p = GameManager.Instance.PrimaryPlayer;
            var heldArm = new RobotArmItem();
            var loose = new RobotArmBalloonsItem();
            var elsewhere = new RobotArmBalloonsItem(); elsewhere.gameObject.inFloor = false;
            var other = new PlayerController();
            var theirs = new RobotArmBalloonsItem(); other.additionalItems.Add(theirs);
            p.additionalItems.Add(heldArm);
            Resources.holders = new[] {p, other};
            Resources.drops = new PickupObject[] {heldArm, loose, elsewhere, theirs};
            NpcOxHeldItemRecovery.Restore(p, 0x3F, HeldCreated, null, null);
            Check(HeldCreated.Count == 0 && !loose.gameObject.destroyed, "unrelated bits leave scene untouched");
            NpcOxHeldItemRecovery.Restore(p, 0xC0, HeldCreated, null, null);
            Check(NpcOxHeldItemRecovery.Capture(p) == 0xC0 && p.additionalItems.Count == 2
                && HeldCreated.Count == 2 && Resources.attachments.Count == 1, "only missing item and one attachment");
            var restored = p.additionalItems[1];
            Check(NpcOxHeldItemRecovery.IsPickedUp(restored) && !restored.enabled && !restored.renderer.enabled
                && !restored.specRigidbody.enabled && ((RobotArmBalloonsItem)restored).Picked
                && !heldArm.Picked && !NpcOxHeldItemRecovery.IsPickedUp(heldArm), "native pickup flags");
            Check(loose.gameObject.destroyed && !elsewhere.gameObject.destroyed && !theirs.gameObject.destroyed
                && !heldArm.gameObject.destroyed, "floor and ownership exclusion");
            NpcOxHeldItemRecovery.Restore(p, 0xC0, HeldCreated, null, null);
            Check(HeldCreated.Count == 2 && Resources.attachments.Count == 1 && p.additionalItems.Count == 2, "restore replay");
        }
        public static int Run() {
            var a = Fresh();
            RecoveryScenes.Current(); RecoveryScenes.Current();
            Check(FloorScenes.builds == 1 && global::UnityEngine.SceneManagement.SceneManager.Subscribers == 1, "same dungeon cache and single scene subscription");
            global::UnityEngine.SceneManagement.SceneManager.Load();
            Check(FloorScenes.builds == 1, "additive load invalidation is lazy");
            RecoveryScenes.Current(); RecoveryScenes.Current();
            Check(FloorScenes.builds == 2 && global::UnityEngine.SceneManagement.SceneManager.Subscribers == 1, "load reuses subscription and rebuilds once");
            var b = new EtgMultiplayerPlugin();
            Check(a.Empty && b.Empty && a.npcOxRecovery != b.npcOxRecovery, "per-instance defaults");
            a.PrepareNpcOxRecovery(new ClientRecoveryJournal());
            a.ProcessReceivedNpcOxSource(Snapshot(new NpcOxProgress()));
            Check(a.Empty && a.floorChecks == 0, "no journal or local progress");
            var journal = new ClientRecoveryJournal { floor = 6, ox = new NpcOxProgress { Stage = 3, Flags = 7, Revision = 9 } };
            a.PrepareNpcOxRecovery(journal);
            Check(a.floorAtCheck == 3 && GameStatsManager.Instance.m_flags.Count == 3 && a.Empty, "personal first, foreign floor");
            b.TickNpcOxSources(0f);
            Check(b.Local.Flags == 7 && b.Timer == 0.35f && a.Empty, "clock and progress isolated");

            // All unions, including supersets and duplicates. Revision advances exactly once for new bits.
            for (byte old = 0; old < 4; old++)
                for (byte saved = 0; saved < 4; saved++) {
                    a = Fresh();
                    a.RefreshNpcOxProgress();
                    a.npcOxRecovery.RequestSources(old);
                    journal = new ClientRecoveryJournal { floor = 7, ox = new NpcOxProgress { Revision = 21, Stage = 4, Requested = saved } };
                    a.PrepareNpcOxRecovery(journal);
                    Check(a.Local.Requested == (old | saved) && a.Local.Revision == ((old | saved) == saved ? 21u : 22u)
                        && a.npcOxRecovery.AwaitingSnapshot && journal.ox.Revision == 21 && journal.ox.Requested == saved, "request union");
                }

            a = Fresh();
            GameStatsManager.Instance.CurrentRobotArmFloor = 1;
            a.PrepareNpcOxRecovery(new ClientRecoveryJournal { floor = 7, ox = new NpcOxProgress { Stage = 4, Revision = 8 } });
            Check(a.Local.Taken == 3 && a.Local.Stage == 1 && a.Local.Flags == NpcOxSourceWire.Completed
                && a.Local.Revision == 9 && a.npcOxRecovery.AwaitingSnapshot, "advanced personal stage");

            a = Fresh();
            var required = new List<PickupObject> { new RobotArmItem() };
            DistributeNpcOxSources(null,required,null,false,0);
            DistributeNpcOxSources(null,required,null,false,0);
            Check(a.Local.Requested == 1 && a.Local.Revision == 2, "duplicate request");
            a.TickNpcOxSources(0f);
            var report = a.sent[0];
            Check(report.Length == 18 && report[4] == 0x6A && report[5] == 1 && NpcOxSourceWire.IsValid(report,255)
                && NpcOxSourceWire.Read(report).Requested == 1 && a.Timer == 0.35f, "first client report");
            a.TickNpcOxSources(0.125f);
            Check(a.sent.Count == 1 && a.Timer > 0f, "before cadence");
            a.TickNpcOxSources(0.225f);
            Check(a.sent.Count == 2 && a.Timer == 0.35f, "at cadence");
            journal = new ClientRecoveryJournal { floor = 7, ox = new NpcOxProgress { Stage = 3, Flags = 1, Revision = 19, Requested = 2 } };
            journal.ox.Arm.State = 3;
            journal.ox.Balloons.State = 1;
            a.PrepareNpcOxRecovery(journal);
            journal.ox.Arm.State = 0;
            var copy = a.CaptureNpcOxProgress();
            copy.Balloons.State = 0;
            copy.Requested = 0;
            Check(a.Local.Arm.State == 3 && a.Local.Balloons.State == 1 && a.Local.Requested == 3 && a.Local.Revision == 20, "deep ownership");
            a.TickNpcOxSources(0f);
            Check(a.npcOxSourcesTail.npcOxArmDrop == null && a.npcOxRecovery.AwaitingSnapshot, "suppress display while waiting");
            var snap = a.npcOxRecovery.Capture();
            a.ProcessReceivedNpcOxSource(NpcOxSourceWire.Write(snap, NpcOxSourceWire.Report, ProtocolRevision));
            Check(a.npcOxRecovery.AwaitingSnapshot, "equal-version report cannot release");
            snap.Stage = 2;
            foreach (uint version in new uint[] {19,21}) {
                snap.Revision = version;
                a.ProcessReceivedNpcOxSource(Snapshot(snap));
                Check(a.Local.Stage == 3 && a.Local.Revision == 20 && a.retired == 0 && a.npcOxRecovery.AwaitingSnapshot, "strict revision");
            }
            snap.Stage = 3; snap.Revision = 20; snap.Arm.State = 2; snap.Balloons.State = 3;
            a.ProcessReceivedNpcOxSource(Snapshot(snap));
            Check(!a.npcOxRecovery.AwaitingSnapshot && a.Local.Revision == 20 && a.persisted == 0 && a.Local.Arm.State == 3
                && a.Local.Balloons.State == 3 && a.npcOxSourcesTail.npcOxArmDrop != null, "release + monotone source state");
            snap.Arm.State = NpcOxSourceWire.SourceGone; snap.Stage = 2; snap.Flags = 2; snap.Taken = 2;
            a.ProcessReceivedNpcOxSource(Snapshot(snap));
            Check(a.Local.Flags == 3 && a.Local.Taken == 2 && a.Local.Arm.State == 4 && GameStatsManager.Instance.CurrentRobotArmFloor == 2,
                "merge flags, taken, gone and personal stage");
            Check(a.retired == 1 && a.revisionAtRetire == 20 && a.persisted == 1 && a.revisionAtPersist == 21, "retire before revision before persist");
            a.ProcessReceivedNpcOxSource(Snapshot(snap));
            Check(a.Local.Revision == 21 && a.persisted == 1, "stale replay");
            using (var stream = new MemoryStream()) {
                var reader = new BinaryReader(stream);
                Check(ReadNpcOxProgress(reader) == null && stream.Position == 0, "legacy EOF is absent");
                WriteNpcOxProgress(new BinaryWriter(stream), null);
                stream.Position = 0;
                Check(reader.ReadInt32() == 0x31584F && reader.ReadByte() == 0 && stream.Length == 5, "absent journal bytes");
                stream.Position = 0;
                Check(ReadNpcOxProgress(reader) == null && stream.Position == 5, "explicit absence");
            }
            using (var stream = new MemoryStream()) {
                WriteNpcOxProgress(new BinaryWriter(stream), a.CaptureNpcOxProgress());
                stream.Position = 0;
                var recovered = ReadNpcOxProgress(new BinaryReader(stream));
                Check(stream.Length == 37 && recovered.Revision == 21 && recovered.Arm.State == 4, "journal round trip");
                foreach (int offset in new[] { 0, 4, 9 }) {
                    byte[] bad = stream.ToArray(); bad[offset] = 255;
                    string reason = null;
                    try { using (var reader = new BinaryReader(new MemoryStream(bad))) ReadNpcOxProgress(reader); }
                    catch (InvalidDataException ex) { reason = ex.Message; }
                    Check(reason == (offset == 0 ? "Unexpected Ox journal segment." : offset == 4
                        ? "Invalid Ox journal presence." : "Invalid Ox journal progress."), "rejected journal byte " + offset);
                }
            }

            a = Fresh();
            a.TickNpcOxSources(0f);
            var arm = new RobotArmItem();
            var balloons = new RobotArmBalloonsItem();
            var heldArm = new RobotArmItem();
            var otherFloorArm = new RobotArmItem(); otherFloorArm.gameObject.inFloor = false;
            Resources.drops = new PickupObject[] { arm, balloons, heldArm, otherFloorArm };
            var armGiver = new BasicInteractItemGiver { pickupIdToGive = GlobalItemIds.RobotArm };
            var otherGiver = new BasicInteractItemGiver { pickupIdToGive = GlobalItemIds.RobotBalloons };
            var otherFloorGiver = new BasicInteractItemGiver { pickupIdToGive = GlobalItemIds.RobotArm };
            otherFloorGiver.gameObject.inFloor = false;
            Resources.givers = new[] { armGiver, otherGiver, otherFloorGiver };
            RoomHandler.unassignedInteractableObjects.Add(armGiver);
            var restore = new ClientJournalRestore { player = GameManager.Instance.PrimaryPlayer,
                snapshot = new ClientRecoveryJournal { floor = 7, ox = new NpcOxProgress { Stage = 4, Revision = 13 } } };
            restore.player.additionalItems.Add(heldArm);
            Resources.holders = new[] { restore.player };
            a.RestoreNpcOxSources(restore);
            Check(a.Local.Taken == 1 && a.Local.Revision == 14 && a.npcOxRecovery.AwaitingSnapshot, "arm held during restore");
            Check(arm.gameObject.destroyed && !balloons.gameObject.destroyed && a.revisionAtRetire == 14
                && a.timerAtRetire == 0.35f && a.Timer == 0f, "retire actual taken source before send reset");
            Check(heldArm.gameObject.active && !heldArm.gameObject.destroyed && otherFloorArm.gameObject.active
                && !otherFloorArm.gameObject.destroyed, "held and out-of-floor sources not retired");
            Check(armGiver.picked && !armGiver.enabled && !armGiver.gameObject.active && armGiver.gameObject.destroyed
                && armGiver.room.deregistered == armGiver && !RoomHandler.unassignedInteractableObjects.Contains(armGiver),
                "retired arm giver uses both native field handles");
            Check(!otherGiver.picked && otherGiver.enabled && !otherGiver.gameObject.destroyed
                && !otherFloorGiver.picked && otherFloorGiver.enabled && !otherFloorGiver.gameObject.destroyed,
                "non-arm and out-of-floor givers not retired");
            a.TickNpcOxSources(0f);
            restore.snapshot = new ClientRecoveryJournal();
            a.RestoreNpcOxSources(restore);
            Check(a.Local.Revision == 14 && a.retired == 2 && a.Timer == 0f && a.timerAtRetire == 0.35f, "unchanged held bits");
            restore.player.additionalItems.Add(new RobotArmBalloonsItem());
            a.RestoreNpcOxSources(restore);
            Check(a.Local.Taken == 3 && a.Local.Revision == 15 && balloons.gameObject.destroyed, "both held bits");
            a.TickNpcOxSources(0f);
            a.npcOxSourcesTail.npcOxOwners.Add(Guid.Empty, new NpcOxOwner());
            var drop = a.npcOxSourcesTail.npcOxArmDrop = new PickupObject();
            Check(a.Timer == 0.35f && a.npcOxRecovery.AwaitingSnapshot && a.Local != null, "all reset fields populated");
            a.ClearNpcOxSources();
            Check(a.Empty && a.npcOxSourcesTail.npcOxOwners.Count == 0 && drop.gameObject.destroyed, "clear");
            a.ClearNpcOxSources();
            Check(a.Empty && b.Local.Flags == 7 && b.Local.Stage == 3 && b.Timer == 0.35f && !b.npcOxRecovery.AwaitingSnapshot, "repeat clear + isolation");

            a = Fresh();
            a.TickNpcOxSources(0f);
            snap = a.npcOxRecovery.Capture();
            snap.Arm.State = snap.Balloons.State = 3; snap.Requested = 3;
            a.ProcessReceivedNpcOxSource(Snapshot(snap));
            Check(a.Local.Requested == 3 && a.Local.Revision == 1 && a.persisted == 0, "request-only merge does not revise");
            a.npcOxSourcesTail.npcOxArmDrop.gameObject.destroyed = true;
            a.npcOxSourcesTail.npcOxBalloonDrop.gameObject.destroyed = true;
            copy = a.CaptureNpcOxProgress();
            Check(copy.Arm.State == 4 && copy.Balloons.State == 4 && copy.Revision == 2 && a.Timer == 0f, "one revision for simultaneous loss");
            Check(a.CaptureNpcOxProgress().Revision == 2, "loss not recounted");
            arm = new RobotArmItem();
            GameManager.Instance.PrimaryPlayer.additionalItems.Add(arm);
            NpcOxPickupPostfix(arm, true);
            Check(a.Local.Taken == 1 && a.Local.Revision == 3 && a.persisted == 1, "pickup");
            NpcOxCombinedPostfix();
            Check(a.Local.Taken == 3 && a.Local.Arm.State == 0 && a.Local.Balloons.State == 0 && a.Local.Revision == 4
                && a.Local.Flags == NpcOxSourceWire.Completed && a.persisted == 2, "combination");

            a = Fresh();
            a.IsClient = false;
            a.TickNpcOxSources(0f);
            var host = a.npcOxSourcesTail.npcOxOwners[a.participantId].Progress;
            Check(a.sent.Count == 0 && a.Timer == 0.35f && !ReferenceEquals(a.Local, host)
                && !ReferenceEquals(a.Local.Arm, host.Arm) && !ReferenceEquals(a.Local.Balloons, host.Balloons), "host copies");
            var peer = new Peer { participantId = Guid.NewGuid(), processIdentity = Guid.NewGuid(), assignedSlot = 1, originBinding = 4 };
            a.peers.Add(1, peer);
            a.HandleClientNpcOxSource(report, peer);
            Check(a.Timer == 0f && a.npcOxSourcesTail.npcOxOwners.Count == 2, "report schedules host");
            a.TickNpcOxSources(0f);
            Check(a.sent.Count == 1 && a.sent[0].Length == 40 && a.sent[0][4] == 0x6A && a.sent[0][5] == 2
                && NpcOxSourceWire.IsValid(a.sent[0],255), "host snapshot");
            a = Fresh(); a.RefreshNpcOxProgress(); HeldRestoreCases();
            return checks;
        }
    }
}
'@
Add-Type -TypeDefinition $projection -CompilerOptions '/langversion:5','/nowarn:0649'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W2-12 #2653 $audit C#5=$count/$count resetOrder=PASS cadence=0.35s 0x6A=18/40B journal=37B"
