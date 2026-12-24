#requires -Version 7.0
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$source = Get-Content -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerKickable.cs') -Raw
$wire = (Get-Content -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerKickableWire.cs') -Raw) -replace '(?m)^using [^\r\n]+', ''

# Compile the production binding, packet intake, replay tick and reset against small native API stubs.
$members = foreach ($name in @('KickableBits', 'KickableBinding', 'KickableSnapshot',
    'KickableStartPostfix', 'KickableInWorld', 'FindKickable\(int id\)', 'HandleKickableState',
    'PositionKickable', 'DeregisterRollingKickable', 'ReplayKickable', 'TickKickables', 'ClearKickables','ApplyKickableRequest')) {
    $match = [regex]::Match($source, '(?ms)(?:^        \[[^\r\n]+\]\r?\n)?^        (?:public|private) [^\r\n]*\b' + $name + '(?=\(|\r?$)[^\r\n]*\r?\n        \{\r?\n.*?^        \}')
    if (!$match.Success) { throw "Production member not found: $name" }
    $match.Value
}
$fields = [regex]::Match($source, '(?ms)^        private const int KickableCapacity.*?^        private int requestedKickSlot;')
if (!$fields.Success) { throw 'Production fields not found' }

$prefix = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
namespace EtgMultiplayer
{
    struct Vector2 {
        public float x,y;
        public float sqrMagnitude { get { return x*x+y*y; } }
        public static Vector2 zero { get { return default(Vector2); } }
        public static explicit operator Vector3(Vector2 point) { return new Vector3(point.x,point.y,0); }
    }
    struct Vector3
    {
        public readonly float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public RoomHandler GetAbsoluteRoom() { return x < 0 ? null : x < 10 ? RoomHandler.left : RoomHandler.right; }
    }
    sealed class RoomHandler
    {
        public static readonly RoomHandler left = new RoomHandler(), right = new RoomHandler();
        public static readonly List<KickableObject> unassignedInteractableObjects = new List<KickableObject>();
        public readonly List<KickableObject> members = new List<KickableObject>();
        public int removals;
        public bool IsRegistered(KickableObject item) { return members.Contains(item); }
        public void DeregisterInteractable(KickableObject item)
        {
            if (!members.Remove(item)) throw new Exception("Deregistering an unregistered interactable");
            removals++;
        }
    }
    static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance); }
    }
    sealed class Dungeon { public readonly object data = new object(); }
    sealed class GameManager {
        public static readonly GameManager Instance = new GameManager(); public Dungeon Dungeon = new Dungeon();
        public KickableObject PrimaryPlayer=new KickableObject(0,0,0,null);
    }
    sealed class MinorBreakable
    {
        public int instance, id;
        public int GetInstanceID() { return instance; }
        public bool IsBroken, destroyOnBreak, makeParallelOnBreak, explodesOnBreak;
        public string breakAnimName = "break";
    }
    sealed class Rig { public Vector2 Velocity; public void Reinitialize() {} }
    sealed class Transform { public Vector3 position; }
    sealed class Collection { public readonly int[] spriteDefinitions = new int[8]; }
    sealed class Sprite { public readonly Collection Collection = new Collection(); public int Id; public void SetSprite(int id) { Id = id; } }
    sealed class Animator { public void Stop() {} }
    sealed class Vfx { public bool Active; public void SetActive(bool active) { Active = active; } }
    public partial class EtgMultiplayerPlugin
    {
'@

$fixture = @'
        const uint Magic = 123;
        const byte ProtocolRevision = 1, EnvironmentMinor = 2;
        const int EnvironmentPacketSize = 40;
        bool IsClient = true, sessionStarted = true, hosting = false;
        KickableObject breaking;
        int breakCount;
        bool EnvironmentSceneReady() { return true; }
        static int ComputeEnvironmentId(int kind, MinorBreakable item) { return item.id; }
        static void OnTeleportedObstacleReinitialized(Rig rig) {}
        bool TryReplayEnvironmentState(byte[] data) { breaking.minor.IsBroken = true; breakCount++; return true; }
        void ClearPendingEnvironmentReplay(int id) {}
        void EnvironmentLogThrottled(string key, string message) { throw new Exception(message); }
        const byte EnvironmentAckApplied=1, EnvironmentAckUnknown=2;
        float kickerX;
        int captured;
        bool down;
        bool IsCoopDown(int slot){return down;}
        bool TryCoopPosition(int slot,out Vector2 position){position=new Vector2{x=kickerX};return true;}
        static bool IsFinite(float value){return float.IsFinite(value);}
        void CaptureKickable(KickableBinding binding, bool force) {
            Check(hosting && force && requestedKickSlot==1 && kickableState.requestedKickable==binding.item
                && kickableState.requestedKickerPosition.x==kickerX,"host capture and direction owner");
            captured++;
        }
        void ResendKickableStates() { throw new Exception("Entered host resend"); }

        static void Check(bool pass, string label) { if (!pass) throw new Exception(label); }
        void Feed(int id, uint sequence, byte flags, float x)
        {
            HandleKickableState(KickableWire.Build(Magic, ProtocolRevision, false,
                new KickableEvent { Id = id, Sequence = sequence, Flags = flags, X = x, Sprite = 4 }));
            TickKickables(0.051f);
        }
        public static long Run()
        {
            var p = new EtgMultiplayerPlugin();
            var left = RoomHandler.left;
            var right = RoomHandler.right;
            var global = RoomHandler.unassignedInteractableObjects;
            var barrel = new KickableObject(1, 11, 12, left);
            left.members.Add(barrel);
            KickableStartPostfix(barrel);
            Check(FindKickable(11).placementRoom == left, "native placement room takes priority over position");

            for (uint s = 1; s <= 20; ++s)
                p.Feed(11, s, (byte)(KickableWire.Rolling | (s == 20 ? KickableWire.Fusing : 0)), 12 + s);
            Check(left.removals == 1 && barrel.transform.position.x == 32 && barrel.sprite.Id == 4
                && barrel.timerVFX.Active && p.kickableSnapshots[11].applied == 20, "rolling burst");
            p.Feed(11, 20, KickableWire.Rolling, 99);
            p.Feed(11, 19, 0, 99);
            Check(barrel.transform.position.x == 32 && global.Count == 0, "duplicate and older packets");

            p.Feed(11, 21, 0, 32);
            p.Feed(11, 22, 0, 32);
            Check(global.Count == 1 && global.Contains(barrel), "stop restores single global membership");
            p.Feed(11, 23, KickableWire.Rolling, 33);
            Check(global.Count == 0 && left.removals == 1, "re-kick from global membership");
            left.members.Add(barrel);
            p.Feed(11, 24, KickableWire.Rolling, 34);
            Check(left.removals == 2 && !left.IsRegistered(barrel), "same binding re-registered during roll");
            p.Feed(11, 25, 0, 34);
            p.Feed(11, 26, KickableWire.Rolling, 35);
            Check(global.Count == 0 && left.removals == 2, "second stop and re-kick");

            var globalOnly = new KickableObject(2, 12, -1, null);
            global.Add(globalOnly);
            KickableStartPostfix(globalOnly);
            p.Feed(12, 1, KickableWire.Rolling, 12);
            Check(FindKickable(12).placementRoom == null && !global.Contains(globalOnly), "null placement with global entry");
            var fallback = new KickableObject(3, 13, 16, null);
            right.members.Add(fallback);
            KickableStartPostfix(fallback);
            p.Feed(13, 1, KickableWire.Rolling, 0);
            Check(right.removals == 1 && !right.IsRegistered(fallback), "initial room fallback despite cross-room replay");

            p.breaking = barrel;
            p.Feed(11, 27, KickableWire.Broken, 36);
            p.Feed(11, 28, KickableWire.Rolling, 37);
            p.Feed(11, 29, KickableWire.Broken, 38);
            Check(barrel.minor.IsBroken && p.breakCount == 1 && barrel.transform.position.x == 36, "broken remains terminal");

            p.ClearKickables();
            global.Add(globalOnly);
            p.Feed(12, 1, KickableWire.Rolling, 18);
            Check(!global.Contains(globalOnly) && FindKickable(12).item == globalOnly, "same-floor reconnect");
            p.ClearKickables();
            GameManager.Instance.Dungeon = new Dungeon();
            Check(FindKickable(11) == null, "stale floor binding");
            var replacement = new KickableObject(4, 11, 16, right);
            right.members.Add(replacement);
            KickableStartPostfix(replacement);
            p.Feed(11, 1, KickableWire.Rolling, 0);
            Check(FindKickable(11).item == replacement && right.removals == 2, "new floor and owner with same id");

            var snapshot = p.kickableSnapshots[11];
            for (int i = 0; i < 20000; ++i) { snapshot.value.Sequence++; p.TickKickables(0.051f); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20000; ++i) { snapshot.value.Sequence++; p.TickKickables(0.051f); }
            long delta = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(delta == 0 && snapshot.applied == snapshot.value.Sequence, "warm rolling replay: " + delta);
            p.hosting=true; p.IsClient=false;
            var request=KickableWire.Build(Magic,ProtocolRevision,true,new KickableEvent{Id=11,Slot=1,Sequence=2});
            replacement.transform.position=new Vector3(10.2f,0,0);
            p.kickerX=9.2f;
            Check(p.ApplyKickableRequest(request,1)==EnvironmentAckUnknown,"out of reach");
            p.kickerX=9.8f;
            p.down=true;
            Check(p.ApplyKickableRequest(request,1)==EnvironmentAckUnknown,"downed");
            p.down=false;
            Check(p.ApplyKickableRequest(request,2)==EnvironmentAckUnknown,"wrong slot");
            Check(p.ApplyKickableRequest(request,1)==EnvironmentAckApplied && p.captured==1 && p.kickableState.requestedKickable==null,"doorway kick");
            Check(p.ApplyKickableRequest(request,1)==EnvironmentAckUnknown && p.captured==1,"already rolling");
            return delta;
        }
    }
    public sealed class KickableObject
    {
        readonly RoomHandler m_room;
        internal readonly MinorBreakable minor;
        internal readonly Rig specRigidbody = new Rig();
        internal readonly Transform transform = new Transform();
        internal readonly Sprite sprite = new Sprite();
        internal readonly Animator spriteAnimator = new Animator();
        internal readonly Vfx timerVFX = new Vfx();
        internal bool enabled=true,activeInHierarchy=true;
        internal KickableObject gameObject {get{return this;}}
        internal float GetDistanceToPoint(Vector2 point){return Math.Abs(point.x-transform.position.x);}
        internal void Interact(KickableObject player){specRigidbody.Velocity=new Vector2{x=1};}
        internal KickableObject(int instance, int id, float x, RoomHandler room)
        {
            m_room = room;
            minor = new MinorBreakable { instance = instance, id = id };
            transform.position = new Vector3(x, 0, 0);
        }
        public T GetComponent<T>() where T : class { return minor as T; }
        public void ForceDeregister()
        {
            if (m_room != null) m_room.DeregisterInteractable(this);
            RoomHandler.unassignedInteractableObjects.Remove(this);
        }
    }
}
'@
$combined = (@($prefix, $fields.Value) + $members + @($fixture, $wire)) -join [Environment]::NewLine
Add-Type -TypeDefinition $combined -CompilerOptions '/langversion:5','/optimize+','/nowarn:0414,0649'
$bytes = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output "KICKABLE_DEREGISTER_IDEMPOTENT_PASS warm_rolling_bytes=$bytes iterations=20000"
