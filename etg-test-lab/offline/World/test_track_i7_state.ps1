#requires -Version 7.0
# I7: check only the eight World partials; build the projections in memory, not the mod.
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $repo 'tools/test_input_index.ps1')

# Original plugin fields and the number moved, excluding the old extraction anchors.
$plan = [ordered]@{
    Floors = 91,53; FloorTransitionTrace = 14,14; Exits = 14,13; Rooms = 40,13
    RoomPresentation = 16,12; RoomLightingVisual = 12,11; DoorLordScene = 9,9; NpcShopRecovery = 10,7
}
function InstanceField($member) {
    $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $member.Modifiers.Text -notcontains 'static' -and $member.Modifiers.Text -notcontains 'const'
}
function Fields($type) {
    foreach ($field in $type.Members) {
        if (!(InstanceField $field)) { continue }
        foreach ($v in $field.Declaration.Variables) {
            [pscustomobject]@{
                Name = $v.Identifier.ValueText
                Mods = $field.Modifiers.ToString()
                Type = $field.Declaration.Type.ToString()
                Value = $v.DescendantTokens().Text -join ' '
                Source = $field.ToString()
            }
        }
    }
}
function OtherMembers($type, $omit) {
    foreach ($m in $type.Members) {
        if ($m -ne $omit -and !(InstanceField $m)) { $m.ToString() }
    }
}
function Slice($text, $start, $stop) {
    $a = $text.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing anchor: $start" }
    $b = $text.IndexOf($stop, $a, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing anchor: $stop" }
    $text.Substring($a, $b - $a)
}

# I7 keeps its original field and method comparisons. Inline only these reviewed
# downstream extractions in memory; changed call shapes or native effects fail closed.
function Replace-I7Exact([string]$s, [string]$before, [string]$after) {
    $pos = $s.IndexOf($before, [StringComparison]::Ordinal)
    if ($pos -lt 0 -or $pos -ne $s.LastIndexOf($before, [StringComparison]::Ordinal)) {
        throw "Missing or repeated I7 lighting projection anchor: $before"
    }
    $s.Replace($before, $after)
}
function Convert-I7RoomLighting([string]$s, [string]$observation) {
    # The role gate is still live and short-circuited; frame selection still uses
    # the client's room stream/clock or the host's current observed packet.
    $port = @'
        private readonly RoomLightingVisual roomLightingVisual = new RoomLightingVisual();

        // Keep role reads live across native visual setters; both frame maps remain private.
        internal bool RoomLightingVisualEnabled { get { return (IsClient || hosting) && sessionStarted; } }
        internal bool RoomLightingVisualIsClient { get { return IsClient; } }

        internal bool TryGetVisualLightingFrame(RoomHandler room, out byte[] frame)
        {
            if (IsClient)
            {
                RoomLightingStream stream;
                if (roomLightingStreams.TryGetValue(NetworkRoomKey(room.area.basePosition), out stream))
                    return stream.TryGet(Time.unscaledTime, out frame);
            }
            else
            {
                RoomLightingObservation observation;
                if (observedRoomLighting.TryGetValue(room, out observation) && observation.Packet != null)
                {
                    frame = observation.Packet;
                    return true;
                }
            }
            frame = null;
            return false;
        }

        private void TickRoomLightingVisual()
        {
            roomLightingVisual.TickRoomLightingVisual(this);
        }

        private void TickRoomLighting()
        {
            TickRoomLightingVisual();
'@
    $null = Replace-I7Exact $observation $port ''
    $null = Replace-I7Exact $observation 'RoomLightingVisual.ReadLighting(dungeon, visiblePixelator, visibleLighting);' ''
    $reset = @'
            roomLightingVisual.ClearRoomLightingVisual(this);
            roomLightingVisual.ClearSuppression();
            roomLightingSequence = 0;
            observedRoomLighting.Clear();
            roomLightingFinished.Clear();
            roomLightingSendAt = 0f;
            roomLightingStreams.Clear();
'@
    $null = Replace-I7Exact $observation $reset ''
    $s = Replace-I7Exact $s 'internal sealed class RoomLightingVisual' 'public partial class EtgMultiplayerPlugin'
    $s = Replace-I7Exact $s 'internal static void ReadLighting(' 'private static void ReadLighting('
    $s = Replace-I7Exact $s 'internal void TickRoomLightingVisual(EtgMultiplayerPlugin owner)' 'private void TickRoomLightingVisual()'
    $s = Replace-I7Exact $s 'internal void ClearRoomLightingVisual(EtgMultiplayerPlugin owner)' 'private void ClearRoomLightingVisual()'
    $s = Replace-I7Exact $s '!owner.RoomLightingVisualEnabled' '(!IsClient && !hosting) || !sessionStarted'
    $frameCall = @'
            byte[] frame;
            if (!owner.TryGetVisualLightingFrame(room, out frame))
            { ClearRoomLightingVisual(owner); return; }
'@
    $inlineFrame = @'
            byte[] frame;
            if (IsClient)
            {
                RoomLightingStream stream;
                if (!roomLightingStreams.TryGetValue(NetworkRoomKey(room.area.basePosition), out stream)
                    || !stream.TryGet(Time.unscaledTime, out frame))
                { ClearRoomLightingVisual(); return; }
            }
            else
            {
                RoomLightingObservation observation;
                if (!observedRoomLighting.TryGetValue(room, out observation) || observation.Packet == null)
                { ClearRoomLightingVisual(); return; }
                frame = observation.Packet;
            }
'@
    $s = Replace-I7Exact $s $frameCall $inlineFrame
    $s = $s.Replace('ClearRoomLightingVisual(owner);','ClearRoomLightingVisual();').Replace('owner.RoomLightingVisualIsClient','IsClient')
    $clear = @'
        internal void ClearSuppression()
        {
            lightingSuppressionAnchor.Clear();
        }

'@
    $s = Replace-I7Exact $s ($clear + [char]10) ''
    # W11-09 itself replaced a RoomHandler field with this private per-instance
    # anchor. Inline only the exact four original operations; its 5 byref/escape
    # negatives and 42 host/client checks still run in test_t3_p2_w11_09.ps1.
    $anchor = @'
        private sealed class RoomLightingSuppressionAnchorCore
        {
            private RoomHandler lightingSuppressedRoom;

            internal void ObserveRoom(RoomHandler room)
            {
                if (lightingSuppressedRoom != room) lightingSuppressedRoom = null;
            }

            internal bool IsSuppressed(RoomHandler room)
            {
                return lightingSuppressedRoom == room;
            }

            internal void SuppressAfterVisualConflict(RoomHandler room)
            {
                lightingSuppressedRoom = room;
            }

            internal void Clear()
            {
                lightingSuppressedRoom = null;
            }
        }

        private readonly RoomLightingSuppressionAnchorCore lightingSuppressionAnchor = new RoomLightingSuppressionAnchorCore();
'@
    $s = Replace-I7Exact $s $anchor '        private RoomHandler lightingSuppressedRoom;'
    $s = Replace-I7Exact $s 'lightingSuppressionAnchor.ObserveRoom(room);' 'if (lightingSuppressedRoom != room) lightingSuppressedRoom = null;'
    $s = Replace-I7Exact $s 'lightingSuppressionAnchor.IsSuppressed(room)' 'lightingSuppressedRoom == room'
    $s = Replace-I7Exact $s 'lightingSuppressionAnchor.SuppressAfterVisualConflict(room);' 'lightingSuppressedRoom = room;'
    Replace-I7Exact $s 'lightingSuppressionAnchor.Clear();' 'lightingSuppressedRoom = null;'
}

$probeMembers = 'TimedOutFloorGate','ArmTimedOutFloorGate','ClearTimedOutFloorGate','ShouldSuppressTimedOutFloor',
    'DeferredFloorRequest','DeferredFloorPending','ClearDeferredFloorRequests','FloorPacketTraceGate',
    'BeginFloorTransitionTrace','TraceFloorTransitionPacket','FloorTransitionTrafficSummary','FloorTransitionAge',
    'ClearExitState','ForgetRoomLightingVisual','ClearDoorLordScene','ResetNpcShopRecovery'
$projection = [Collections.Generic.List[string]]::new()
$direct = $moved = $references = 0
foreach ($name in $plan.Keys) {
    $path = "src/World/EtgMultiplayer$name.cs"
    $lines = git --no-optional-locks -C $repo show "1b027e63:$path"
    if ($LASTEXITCODE) { throw "Missing I7 baseline: $path" }
    $original = $lines -join [char]10
    $current = [IO.File]::ReadAllText((Join-Path $repo $path)).Replace([string][char]13, '')
    if ($name -ceq 'RoomLightingVisual') {
        $observation = [IO.File]::ReadAllText((Join-Path $repo 'src/World/EtgMultiplayerRoomLighting.cs')).Replace([string][char]13, '')
        $current = Convert-I7RoomLighting $current $observation
    }
    $index = New-TestInputIndex -VirtualSource @(
        @{Path='before.cs'; Text=$original}, @{Path='after.cs'; Text=$current}
    )
    $old, $new = foreach ($tree in $index.Compilation.SyntaxTrees) {
        $tree.GetRoot().DescendantNodes().Where({
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
    }
    $kind = $name + 'State'
    $boxes = @($new.Members | Where-Object { $_.Identifier.ValueText -ceq $kind })
    if ($boxes.Count -ne 1 -or $boxes[0].Modifiers.ToString() -cne 'private sealed') { throw "$name box" }
    $box = $boxes[0]
    $before = @(Fields $old)
    $after = @(Fields $new)
    $inside = @(Fields $box)
    $owner = @($after | Where-Object Type -ceq $kind)
    if ($owner.Count -ne 1 -or $owner[0].Source -cne "private readonly $kind $($owner[0].Name) = new $kind();") {
        throw "$name owner"
    }
    if ($before.Count -ne $plan[$name][0] -or $inside.Count -ne $plan[$name][1] -or
        $after.Count -ne ($before.Count - $inside.Count + 1) -or @(OtherMembers $box $null).Count) {
        throw "$name field counts or non-field state member"
    }
    # Compare individual declarators so a split declaration preserves type, initializer and readonly.
    $retained = @($after | Where-Object Type -cne $kind)
    foreach ($group in @($inside, $retained)) {
        $expected = @($before | Where-Object { $group.Name -ccontains $_.Name })
        if ($expected.Count -ne $group.Count) { throw "$name unknown field" }
        for ($i = 0; $i -lt $expected.Count; $i++) {
            $a = $expected[$i]; $b = $group[$i]
            $mods = $a.Mods
            if ($inside.Name -ccontains $b.Name) {
                if ($mods -cnotmatch '^private\b') { throw "$name non-private move" }
                $mods = $mods.Replace('private','internal')
            }
            if ($a.Type -cne $b.Type -or $a.Value -cne $b.Value -or $mods -cne $b.Mods) {
                throw "$name declaration changed: $($a.Name)"
            }
        }
    }
    $prefix = $owner[0].Name + '.'
    $code = (OtherMembers $new $box) -join [char]10
    $matchesFound = [regex]::Matches($code, '\b(?:' + ($inside.Name -join '|') + ')\b')
    foreach ($hit in $matchesFound) {
        if ($code.Substring($hit.Index - $prefix.Length, $prefix.Length) -cne $prefix) {
            throw "$name unqualified use: $($hit.Value)"
        }
    }
    if ($name -ceq 'Floors') {
        # Only reverse the C2 wait block, retaining the entire ready/timeout branch comparison.
        $wait = @(
            'if (generationWait.BeginIfChanged(currentFloorDescriptor.generation, Time.unscaledTime))'
            '                    LogBoth("GENAUTH-WAIT floor=" + currentFloorDescriptor.generation);'
            '                float waited = generationWait.Elapsed(Time.unscaledTime);'
        ) -join [char]10
        $prior = @(
            'if (clientGenAuthorityWaitStartFloor != currentFloorDescriptor.generation)'
            '                {'
            '                    clientGenAuthorityWaitStartFloor = currentFloorDescriptor.generation;'
            '                    clientGenAuthorityWaitStartAt = Time.unscaledTime;'
            '                    LogBoth("GENAUTH-WAIT floor=" + currentFloorDescriptor.generation);'
            '                }'
            '                float waited = Time.unscaledTime - clientGenAuthorityWaitStartAt;'
        ) -join [char]10
        $at = $code.IndexOf($wait, [StringComparison]::Ordinal)
        if ($at -lt 0 -or $at -ne $code.LastIndexOf($wait, [StringComparison]::Ordinal)) { throw 'Expected one C2 wait block' }
        $code = $code.Replace($wait, $prior)
    }
    if ($name -ceq 'Rooms') {
        # M6: undo exactly the two counter calls for I7's non-field comparison.
        $sites = [ordered]@{
            'plugin.roomVisCounters.NoteSuppression(target);' = @(
                'if (target == "PlayerExit") plugin.roomVisSuppressedOnPlayerExit++;'
                '                else if (target == "OnBecameInvisible") plugin.roomVisSuppressedOnInvisible++;'
                '                else plugin.roomVisSuppressedUnknownTarget++;'
            ) -join [char]10
            'plugin.roomVisCounters.NoteForcedOccupancy();' = 'plugin.roomVisOccupancyForced++;'
        }
        foreach ($call in $sites.Keys) {
            $at = $code.IndexOf($call, [StringComparison]::Ordinal)
            if ($at -lt 0 -or $at -ne $code.LastIndexOf($call, [StringComparison]::Ordinal)) { throw "Expected one M6 site: $call" }
            $code = $code.Replace($call, $sites[$call])
        }
    }
    if ($code.Replace($prefix, '') -cne ((OtherMembers $old $null) -join [char]10)) {
        throw "$name non-field change beyond state qualification"
    }
    if ($name -eq 'Floors') {
        $begin = 'private const uint VisualReadyTag'; $end = '// #12-D3：席位保留掩码'
        $window = Slice $current '// <FLOOR-WINDOW-STATE-BEGIN>' '// <FLOOR-WINDOW-STATE-END>'
    } elseif ($name -eq 'Rooms') {
        $begin = 'private uint roomStateSequence;'; $end = 'private float roomStateTimer;'
    }
    if ($name -in 'Floors','Rooms' -and (Slice $current $begin $end) -cne (Slice $original $begin $end)) {
        throw "$name legacy extraction changed"
    }

    $projection.Add($box.ToString())
    $projection.Add($owner[0].Source)
    foreach ($member in $new.Members) {
        if ($member.Identifier.ValueText -cin $probeMembers -or
            ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
             $member.Declaration.Variables[0].Identifier.ValueText -cin 'DeferredFloorSlots','exitControllers','npcShopRuntimes')) {
            $projection.Add($member.ToString())
        }
    }
    $direct += $after.Count; $moved += $inside.Count; $references += $matchesFound.Count
    "$name $($before.Count) -> $($after.Count) moved=$($inside.Count) uses=$($matchesFound.Count)"
}

# Real containers and selected production methods. Only game/transport dependencies are stubs.
$fixture = @"
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
namespace UnityEngine { public static class Random { public struct State {} } }
public sealed class I7Probe {
    const int MaxPeers = 3;
    struct PeerHandle {} struct Vector2 {}
    class Dungeon {} class RoomHandler {} class PlayerController {} class Pixelator {} class RoomWater {}
    class ExitController {} class ElevatorDepartureController {} class DoorLordScene {}
    class NpcShopRuntime {} class NpcShopRecovery {} class tk2dSpriteAnimator {} class BaseShopController {}
    class FloorDescriptor { public uint epoch; public int generation; public string scene; }
    static class WireSessionKey { public static string ShortId(Guid id) { return "test"; } }
    static class Time { public static float realtimeSinceStartup = 1f; }
    bool IsClient = true, sessionStarted = true;
    Guid wireSessionId = Guid.NewGuid();
    void TraceFloorTransition(string stage, bool terminal = false) {}
    void LogBoth(string text) {}
    void RemoveDoorLordScene(DoorLordScene scene) {}
    $($projection -join [char]10)

    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    static T Read<T>(object box) {
        return (T)box.GetType().GetFields(Fields).Single(f => f.FieldType == typeof(T)).GetValue(box);
    }
    public static int Run() {
        var a = new I7Probe(); var b = new I7Probe();
        int fields = 0;
        foreach (var f in typeof(I7Probe).GetFields(Fields).Where(f => f.FieldType.DeclaringType == typeof(I7Probe))) {
            object x = f.GetValue(a), y = f.GetValue(b);
            if (x == null || y == null || ReferenceEquals(x,y)) throw new Exception(f.Name);
            foreach (var v in f.FieldType.GetFields(Fields)) {
                fields++;
                object item = v.GetValue(x);
                if (item != null && !v.FieldType.IsValueType && v.FieldType != typeof(string)
                    && ReferenceEquals(item, v.GetValue(y))) throw new Exception(v.Name);
            }
        }
        var floor = new FloorDescriptor { epoch=3, generation=2, scene="test" };
        a.ArmTimedOutFloorGate(floor,"test");
        if (!a.ShouldSuppressTimedOutFloor(floor) || b.ShouldSuppressTimedOutFloor(floor))
            throw new Exception("timeout gate ownership");
        floor.generation++;
        if (a.ShouldSuppressTimedOutFloor(floor)) throw new Exception("next floor suppressed");
        a.ArmTimedOutFloorGate(floor,"test"); a.ClearTimedOutFloorGate();
        if (a.ShouldSuppressTimedOutFloor(floor)) throw new Exception("timeout gate reset");
        var deferred = Read<DeferredFloorRequest[]>(a.floorsState);
        deferred[0] = new DeferredFloorRequest();
        if (a.DeferredFloorPending()!=1 || b.DeferredFloorPending()!=0) throw new Exception("floor queue");
        a.ClearDeferredFloorRequests("test"); a.ClearDeferredFloorRequests("test");
        if (a.DeferredFloorPending()!=0) throw new Exception("floor queue reset");
        a.BeginFloorTransitionTrace(floor);
        a.TraceFloorTransitionPacket(255,FloorPacketTraceGate.Dispatch);
        if (!a.FloorTransitionTrafficSummary().Contains("FF:1") || b.FloorTransitionTrafficSummary().Contains("FF:1"))
            throw new Exception("trace ownership");
        a.BeginFloorTransitionTrace(floor);
        if (a.FloorTransitionTrafficSummary().Contains("FF:1")) throw new Exception("trace reset");
        var exits = Read<List<ExitController>>(a.exitsState);
        exits.Add(new ExitController());
        a.exitControllers.Add(new ElevatorDepartureController());
        a.ClearExitState();
        if (exits.Count != 0 || a.exitControllers.Count != 0) throw new Exception("exit reset");
        var scenes = Read<Dictionary<int,DoorLordScene>>(a.doorLordState);
        scenes.Add(1,new DoorLordScene()); a.ClearDoorLordScene();
        if (scenes.Count != 0) throw new Exception("door scene reset");
        a.npcShopRuntimes.Add(new BaseShopController(),new NpcShopRuntime());
        a.ResetNpcShopRecovery();
        if (a.npcShopRuntimes.Count != 0) throw new Exception("shop reset");
        return fields;
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
if ([I7Probe]::Run() -ne $moved) { throw 'Instance isolation coverage' }

# Reuse the old floor window fixture without its file-writing build wrapper.
$floorTests = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'FloorWindowStateTests.cs'))
Add-Type -TypeDefinition ($floorTests + [char]10 + 'namespace EtgMultiplayer {' + [char]10 + $window + [char]10 + '}') -CompilerOptions '/langversion:5'
if ([EtgMultiplayer.FloorWindowStateTests]::Main() -ne 0) { throw 'Floor window' }
"PASS I7: $($direct+$moved-$plan.Count) -> $direct; moved=$moved net=$($moved-$plan.Count) uses=$references boxes=$($plan.Count)"
