# PowerShell 7, in-memory C# 5. Stub game queries and transport, not packet encoding.
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
function Resolve-EtgmSrc([string]$fileName, [string]$revision) {
    if ($revision) {
        $tree = git --no-optional-locks -c core.fsmonitor=false --no-pager -C $repo ls-tree -r --name-only $revision -- src
        if ($LASTEXITCODE) { throw "Cannot list src at $revision" }
        $hits = @($tree | Where-Object { [IO.Path]::GetFileName($_) -eq $fileName })
    } else {
        $hits = @(Get-ChildItem -LiteralPath (Join-Path $repo 'src') -Recurse -File -Force -Filter $fileName | ForEach-Object FullName)
    }
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0]
}
function Source($file, $baseline) {
    if (!$baseline) { return Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $file) }
    $path = Resolve-EtgmSrc $file '20991154'
    $lines = git -C $repo show "20991154:$path"
    if ($LASTEXITCODE) { throw "Missing baseline: $file" }
    $lines -join [Environment]::NewLine
}
function Slice([string]$s, $from, $to) {
    $a = $s.IndexOf($from, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $from" }
    $b = $s.IndexOf($to, $a, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $to" }
    $s.Substring($a, $b - $a)
}
$common = @'
using System;
using System.Collections.Generic;
using Dungeonator;
namespace Dungeonator {
    public class RoomHandler {
        public enum ActiveEnemyType { RoomClear, All }
        public enum VisibilityStatus { OBSCURED, Visible }
        public VisibilityStatus visibility;
        public bool IsSealed, RevealedOnMap, boss;
        public int live, wall, numberOfTimedWavesOnDeck;
        public Area area = new Area();
        public Action onRead;
        public int GetActiveEnemiesCount(ActiveEnemyType type) {
            if (onRead != null) onRead();
            return live;
        }
        public bool HasActiveEnemies(ActiveEnemyType type) { return live > 0; }
    }
}
public struct IntVector2 { public int x, y; }
public class Area { public IntVector2 basePosition; }
public class Reset { public bool worldStarted; public Frame frame = new Frame(); }
public class Frame { public int phase; }
public class DungeonDoorController { public RoomHandler upstreamRoom, downstreamRoom; }
public class PressureDoorTerminal { public FrameData value = new FrameData(); }
public class FrameData { public uint Sequence; public bool Held; }
public static class PressureDoorWire {
    public static byte[] Build(uint m, byte r, bool f, FrameData d) { return null; }
}
internal static class ProjectileWire {
'@
$writer = Slice (Source 'EtgMultiplayerProjectileWire.cs' $false) 'internal static void WriteUInt16' 'internal static void WriteSingle'
$fixture = @'
    const uint Magic = 0x4D475445;
    const byte ProtocolRevision = 255;
    bool IsClient = false, hosting = true, sessionStarted = true, ready = true;
    Reset gunSoulReset = null;
    Dictionary<int,byte[]> roomStateSendBuffers = new Dictionary<int,byte[]>();
    Dictionary<RoomHandler,byte> remoteEntryDoorRevisions = new Dictionary<RoomHandler,byte>();
    HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
    bool CanCreateEnemyDummies() { return ready; }
    bool PressureDoorNativeOpen(DungeonDoorController door) { return true; }
    bool HasLiveBossInRoom(RoomHandler r) { return r.boss; }
    int LiveRoomClearEnemies(RoomHandler room) { return room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear); }
    int BossWallRoomFlag(RoomHandler r) { return r.wall; }
    byte[] last;
    int sent;
    List<string> records = new List<string>();
    void BroadcastWorldPacket(byte[] p) {
        if (p == null) return; // unrelated pressure event
        last = p;
        sent++;
        if (records != null) records.Add(Convert.ToBase64String(p));
    }
    static void Check(bool ok) { if (!ok) throw new Exception("Room fixture failed"); }
    RoomHandler a = new RoomHandler(), b = new RoomHandler();
    DungeonDoorController door = new DungeonDoorController();
    PressureDoorTerminal terminal = new PressureDoorTerminal();
    public string Cases() {
        a.area.basePosition.x = -32768; a.area.basePosition.y = 32767;
        b.area.basePosition.x = 65537; b.area.basePosition.y = -1;
        PublishNetworkRoom(null);
        ready = false; PublishNetworkRoom(a); ready = true;
        hosting = false; PublishNetworkRoom(a); hosting = true;
        IsClient = true; PublishNetworkRoom(a); IsClient = false;
        sessionStarted = false; PublishNetworkRoom(a); sessionStarted = true;
        Check(sent == 0);
        roomStateSequence = uint.MaxValue;
        PublishNetworkRoom(a); PublishNetworkRoom(a);
        Check(sent == 1 && roomStateSequence == 0 && last.Length == 12 + RoomRecordSize);
        a.IsSealed = a.boss = true;
        PublishNetworkRoom(a);
        Check(last[18] == 1);
        a.visibility = RoomHandler.VisibilityStatus.Visible;
        a.RevealedOnMap = true; a.wall = 8; ghostExploredRooms.Add(a);
        remoteEntryDoorRevisions[a] = 255;
        a.live = 65536; PublishNetworkRoom(a);
        Check(last[18] == 255 && last[19] == 255);
        var rooms = new List<RoomHandler> { b };
        for (int i = 0; i < 128; ++i) rooms.Add(i % 2 == 0 ? a : b);
        BroadcastWorldPacket(BuildRoomStatePacket(rooms, 1, 128, 42, true));
        Check(last.Length == 12 + 128 * RoomRecordSize && last.Length + 36 <= 1200);
        for (int index = 0; index < 128; index++) {
            int offset = 12 + RoomRecordSize * index;
            bool first = index % 2 == 0;
            Check(BitConverter.ToInt16(last, offset) == (first ? -32768 : 1));
            Check(BitConverter.ToInt16(last, offset + 2) == (first ? 32767 : -1));
            Check(last[offset+4] == (first ? 63 : 0) && last[offset+5] == (first ? 255 : 0));
            Check(BitConverter.ToUInt16(last, offset+6) == (first ? 65535 : 0));
        }
        BroadcastWorldPacket(BuildRoomStatePacket(rooms, 128, 1, 43, true));
        gunSoulReset = new Reset { worldStarted = true };
        PublishNetworkRoom(b);
        byte[] owned = last;
        b.live++; PublishNetworkRoom(b);
        Check(last != owned);
        gunSoulReset = null;
        roomStateSequence = uint.MaxValue;
        foreach (RoomHandler up in new RoomHandler[] { null, a, b })
            foreach (RoomHandler down in new RoomHandler[] { null, a, b }) {
                door.upstreamRoom = up; door.downstreamRoom = down;
                owned = last;
                PublishPressureDoorTerminal(door, terminal);
                Check(owned != last && terminal.value.Sequence != 0);
            }
        publishedRoomSignatures.Clear(); roomStateSendBuffers.Clear(); roomStateSequence = 0;
        PublishNetworkRoom(b);
        Check(roomStateSequence == 1);
        var publications = new List<string>();
        foreach (string record in records) {
            byte[] packet = Convert.FromBase64String(record);
            Check(packet.Length == 12 + packet[6] * RoomRecordSize && BitConverter.ToUInt32(packet,0) == Magic
                && packet[4] == MsgRoomState && packet[7] == ProtocolRevision);
            string summary = BitConverter.ToUInt32(packet,8).ToString();
            for (int index = 0; index < packet[6]; index++) {
                int offset = 12 + RoomRecordSize * index;
                summary += ":" + BitConverter.ToInt16(packet,offset) + "," + BitConverter.ToInt16(packet,offset+2)
                    + "," + packet[offset+4] + "," + packet[offset+5] + "," + BitConverter.ToUInt16(packet,offset+6);
            }
            publications.Add(summary);
        }
        return string.Join("|", publications.ToArray());
    }
    public void Wave() {
        a.numberOfTimedWavesOnDeck=1;
        PublishNetworkRoom(a);
        Check((last[16]&64)!=0);
        a.numberOfTimedWavesOnDeck=0;
        PublishNetworkRoom(a);
        Check((last[16]&64)==0 && sent==2);
    }
    public void Reentry() {
        a.area.basePosition.x = 25; b.area.basePosition.x = 71;
        a.onRead = delegate { PublishNetworkRoom(b); };
        PublishNetworkRoom(a);
        Check(sent == 2 && last[12] == 25 && Convert.FromBase64String(records[0])[12] == 71);
        byte[] cached = last;
        a.onRead = delegate { throw new InvalidOperationException(); };
        try { PublishNetworkRoom(a); throw new Exception("Exception swallowed"); }
        catch (InvalidOperationException) {}
        a.onRead = null; a.live++; PublishNetworkRoom(a);
        Check(last == cached && sent == 3);
        b.live++;
        a.onRead = delegate { PublishNetworkRoom(b); };
        byte[] tail = BuildRoomStatePacket(new List<RoomHandler> { a }, 0, 1, 42, true);
        Check(last[12] == 71 && tail[12] == 25 && tail[8] == 42);
    }
    public long Measure(int mode) {
        records = null;
        door.upstreamRoom = a; door.downstreamRoom = b;
        long start = 0;
        for (int i = -512; i < 4096; ++i) {
            if (i == 0) start = GC.GetAllocatedBytesForCurrentThread();
            if (mode == 2) PublishPressureDoorTerminal(door, terminal);
            else {
                if (mode == 1) a.live++;
                PublishNetworkRoom(a);
            }
        }
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }
}
'@
function Probe($name, $baseline) {
    $s = Source 'EtgMultiplayerRooms.cs' $baseline
    $d = Source 'EtgMultiplayerPressureDoorState.cs' $baseline
    "public class $name {"
    Slice $s 'private const byte MsgRoomState' 'private static readonly MethodInfo NativeRoomEntered'
    if ($baseline) {
        'Dictionary<int,int> publishedRoomSignatures = new Dictionary<int,int>();'
        Slice $s 'private uint roomStateSequence;' 'private float roomStateTimer;'
    }
    else {
        Slice $s 'private readonly Dictionary<int, long> publishedRoomSignatures' 'private NetworkRoom notifyingRoomClear'
        @'
    public void Settlement() {
        PublishNetworkRoom(a);
        Check(last[20]==0);
        hostRoomClears[a] = new HostRoomClear { stamp=26, settled=true, pending=false, pendingSeats=10, hostEntry=0 };
        PublishNetworkRoom(a); PublishNetworkRoom(a);
        Check(sent==2 && last[20]==26);
        hostRoomClears[a].settled=false;
        PublishNetworkRoom(a);
        Check(sent==3 && last[20]==0);
        hostRoomClears[a].settled=true;
        var page = BuildRoomStatePacket(null,0,2,4,true,b,a);
        Check(page[20]==0 && page[29]==26);
    }
'@
        Slice $s 'private const byte TimedWavePending' 'private static readonly FieldInfo NativeRoomTriggerAreas'
        # Probe the same wrap edge on the real sequence owner; no copy of its counter.
        Slice $s 'private readonly NetworkRoomApplyLedgerCore networkRoomLedger' 'private readonly Dictionary<int, byte[]> roomStateSendBuffers'
        Slice $s 'private bool publishingNetworkRoom;' 'private float roomStateTimer;'
        'uint roomStateSequence { get { return unchecked(networkRoomLedger.PeekNextHostSequence()-1u); } set { typeof(NetworkRoomApplyLedgerCore).GetField("roomStateSequence",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(networkRoomLedger,value); } }'
    }
    Slice $s 'private static int NetworkRoomKey(' '// 0 = no remote seal'
    Slice $s 'private byte[] BuildRoomStatePacket(' 'private bool HasLiveBossInRoom('
    Slice $s 'private void PublishNetworkRoom(' 'private void HandleRoomState('
    Slice $d 'private void PublishPressureDoorTerminal(' 'public static void PressureDoorSealedPostfix('
    $fixture
}
$ledger = Source 'EtgMultiplayerNetworkRoomApplyLedgerCore.cs' $false
$ledger = Slice $ledger 'internal sealed class NetworkRoomApplyLedgerCore' ([char]10+'}')
$code = @($common, $writer, '}', 'internal static class Time { public static float unscaledTime { get { return 0f; } } }', $ledger, (Probe Before $true), (Probe After $false)) | ForEach-Object { $_ -join [Environment]::NewLine }
Add-Type -TypeDefinition ($code -join [Environment]::NewLine) -CompilerOptions '/langversion:5'
$expected = [Before]::new().Cases()
$current = [After]::new().Cases()
if ($expected -cne $current) { throw 'Room fields or publication order changed' }
[After]::new().Settlement()
[After]::new().Reentry()
[After]::new().Wave()
foreach ($mode in 0..2) {
    $before = [Before]::new().Measure($mode)
    $after = [After]::new().Measure($mode)
    $label = @('duplicate', 'changed', 'pressure')[ $mode ]
    "$label (4096 calls): $before -> $after B"
    if ($after -ge $before) { throw "No savings: $label" }
    if ($mode -lt 2 -and $after -ne 0) { throw "Unexpected steady-state allocation: $label" }
}
"PASS: $($expected.Split('|').Length) packets, guards, reentry, exception recovery, allocations"
