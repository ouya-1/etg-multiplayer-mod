# K3: compare just these plugin partials to the reviewed baseline, then run the
# production state initializers, generation iterator and reset paths in memory.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
# Only the working tree follows file moves. Keep each git show path pinned.
$currentPaths = @(Get-EtgmSourceFile (Join-Path $root 'src') | ForEach-Object FullName)
function Resolve-CurrentSource([string]$leaf) {
    $found = @($currentPaths.Where({ [StringComparer]::OrdinalIgnoreCase.Equals([IO.Path]::GetFileName($_), $leaf) }))
    if ($found.Count -ne 1) { throw "Expected one src file named $leaf; found $($found.Count): $found" }
    $found[0]
}
$base = '2a55d21aa55f4b049a7e81e5c6512f64089b104d'
$spec = [ordered]@{
    KeyOptions = 'multiplayerKeyPanelRow multiplayerKeyShareRow multiplayerKeyInviteRow multiplayerKeyCycleRow multiplayerKeyDropInfoRow nativeRebindArmedAt multiplayerKeyRowsPending'
    Menu = 'steamRoomPageOpen networkInputMaterial configuredPauseMenu reopenNetworkMenuAt addressClipboardFrame addressClipboardKind'
    FoyerLobby = 'lobbyNameRequestTimes foyerLobbyInputPlayer foyerLobbyButtonMaterial foyerLobbyTextures lobbyChallengeChoices foyerLobbyHiddenHint'
    Clock = 'systemClockBuffer systemClockMillis systemClockRole systemClockText drawingClockAboveSeqPast'
    PersonalPause = 'personalPauseSynthesizingUnpause personalPauseNotifiedUnpause personalPauseDeferredRollback personalPauseClosedFrame personalPauseNotice'
    VersionBadge = 'versionBadgeStyle versionBadgeLeftStyle versionBadgeText versionBadgeTextTag versionBadgeTextEn'
    LayoutBarrier = 'cfgAllowLayoutMismatch layoutNoticeText layoutNoticeUntil layoutRestartAt layoutMismatchFloor'
    GenerationTrace = 'nativeGenerationSteps nativeGenerationTraceSerial nativeGenerationTraceEpoch nativeGenerationTraceFloor nativeGenerationTraceLines nativeGenerationTraceErrors'
    CompatChestReconnect = 'hostChestReconnectRecords hostChestReconnectIdByInstance clientChestReconnectStates compatChestReconnectClientRetryTimer compatChestReconnectHostBurstRemaining compatChestReconnectHostBurstTimer'
    HuntProgress = 'pendingHuntProgress appliedHuntProgress finishedHuntProgress departedHuntRecipients huntProgressRun huntProgressEvent'
    GenerationAuthority = 'genAuthorityMisses hostGenAuthorityEncoded hostGenAuthorityKeys hostGenAuthorityCursor hostGenAuthorityNextSend'
}
$beforeCounts = @(9,41,64,7,7,7,9,6,6,6,29)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Plugin([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$options)
    if (@($tree.GetDiagnostics()).Count) { throw "$name syntax: $($tree.GetDiagnostics())" }
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Kind() -eq 'ClassDeclaration'
    })
    if ($nodes.Count -ne 1) { throw "$name plugin" }
    $nodes[0]
}
function Fields($node) {
    foreach ($m in $node.Members) {
        if ($m.Kind() -ne 'FieldDeclaration' -or $m.Modifiers.Text -match 'static|const') { continue }
        foreach ($v in $m.Declaration.Variables) {
            [pscustomobject]@{ Name=$v.Identifier.ValueText; Field=$m; Value=$v.ToString() }
        }
    }
}
function Member($node,$id) {
    $matchesFound = @($node.Members | Where-Object { $_.Identifier.ValueText -ceq $id })
    if ($matchesFound.Count -ne 1) { throw "$name missing or ambiguous $id" }
    $matchesFound[0].ToString()
}
function Slice([string]$source,[string]$begin,[string]$end) {
    $start = $source.IndexOf($begin,[StringComparison]::Ordinal)
    if ($start -lt 0) { throw "$name missing $begin" }
    $stop = $source.IndexOf($end,$start,[StringComparison]::Ordinal)
    if ($stop -lt 0) { throw "$name missing $end" }
    $source.Substring($start,$stop-$start)
}
function Remaining($node,$omit) {
    foreach ($m in $node.Members) {
        if ($m.Kind() -eq 'FieldDeclaration' -and $m.Declaration.Variables[0].Identifier.Text -cin $omit) { continue }
        if ($m.Identifier.ValueText -ceq $type) { continue }
        $m.ToString()
    }
}
# The legacy census compares entire members, including unrelated P2 call sites.
# Reverse only the *pinned* migration hunks in memory after matching every new
# line and its context exactly. Never derive a delta from the working tree.
# This projection is for historical comparisons only; compile the live members.
function Get-PreP2View([string]$rootDir, [string]$path, [string]$live) {
    $patch = @(git --no-optional-locks -C $rootDir -c color.ui=false diff --no-ext-diff --no-textconv --unified=3 380f8a1a 57ca09e67 -- $path)
    if ($LASTEXITCODE -or !$patch.Count) { throw "Missing pinned P2 migration: $path" }
    $lines = [Collections.Generic.List[string]]::new([string[]]($live.Replace("`r",'') -split "`n"))
    for ($i = $patch.Count - 1; $i -ge 0; --$i) {
        if ($patch[$i] -cnotmatch '^@@ -[0-9]+(?:,([0-9]+))? \+([0-9]+)(?:,([0-9]+))? @@') { continue }
        $start = [int]$Matches[2] - 1
        $count = if ($Matches[3]) { [int]$Matches[3] } else { 1 }
        $old = [Collections.Generic.List[string]]::new()
        $now = [Collections.Generic.List[string]]::new()
        for ($j = $i + 1; $j -lt $patch.Count -and !$patch[$j].StartsWith('@@'); ++$j) {
            $line = $patch[$j]
            if ($line.StartsWith(' ') -or $line.StartsWith('-')) { $old.Add($line.Substring(1)) }
            if ($line.StartsWith(' ') -or $line.StartsWith('+')) { $now.Add($line.Substring(1)) }
        }
        if ($now.Count -ne $count -or $start -lt 0 -or $start + $count -gt $lines.Count -or
            ($now -join "`n") -cne ($lines.GetRange($start,$count) -join "`n")) { throw "$path differs from reviewed P2 migration at line $($start+1)" }
        $lines.RemoveRange($start,$count); $lines.InsertRange($start,$old)
    }
    $lines -join "`n"
}
# W10-06: undo only the clock's reviewed presentation boundary for the historical
# K3 comparison. The runtime projection still uses the live cache declarations.
function Get-K3ClockProjection([string]$source) {
    $hostView = Plugin ([IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerModPresentationUi.cs')))
    $ports = @(Fields $hostView)
    $flag = @($ports.Where({$_.Name -ceq 'suppressSystemClock'}))
    $clock = @($ports.Where({$_.Name -ceq 'hudClock'}))
    if ($flag.Count -ne 1 -or $flag[0].Field.ToString() -cne 'internal bool suppressSystemClock;' -or
        $clock.Count -ne 1 -or $clock[0].Field.ToString() -cne 'private readonly HudClock hudClock = new HudClock();') { throw 'W10-06 clock ownership' }
    foreach ($entry in 'DrawSystemClock','DrawSystemClockAboveSeqPast') {
        $target = if ($entry -ceq 'DrawSystemClock') { 'Draw' } else { 'DrawAboveSeqPast' }
        $expected = "privatevoid$entry(){hudClock.$target(seqPastOverlayPhase!=SeqPastOverlayPhase.Hidden,suppressSystemClock,sessionStarted,hosting,versionBadgeTailState);}"
        if (((Member $hostView $entry) -replace '\s+','') -cne $expected) { throw "W10-06 adapter $entry" }
    }
    $changes=[ordered]@{
        'internal sealed class HudClock'='public partial class EtgMultiplayerPlugin'
        'private GUIStyle systemClockStyle;'=($flag[0].Field.ToString()+[char]10+'        private GUIStyle systemClockStyle;')
        'internal void Draw(bool overlayVisible, bool suppressSystemClock, bool sessionStarted, bool hosting, VersionBadge versionBadgeTailState)'='private void DrawSystemClock()'
        'if (overlayVisible &&'='if (seqPastOverlayPhase != SeqPastOverlayPhase.Hidden &&'
        'DrawSystemClockAt(DateTimeOffset.Now, sessionStarted, hosting, versionBadgeTailState);'='DrawSystemClockAt(DateTimeOffset.Now);'
        'internal void DrawAboveSeqPast(bool overlayVisible, bool suppressSystemClock, bool sessionStarted, bool hosting, VersionBadge versionBadgeTailState)'='private void DrawSystemClockAboveSeqPast()'
        'try { Draw(overlayVisible, suppressSystemClock, sessionStarted, hosting, versionBadgeTailState); }'='try { DrawSystemClock(); }'
        'private void DrawSystemClockAt(DateTimeOffset now, bool sessionStarted, bool hosting, VersionBadge versionBadgeTailState)'='private void DrawSystemClockAt(DateTimeOffset now)'
        # K3 predates the shared #389 geometry and per-plugin VersionBadge.
        ('Rect bounds = new Rect(Screen.width - HudCornerGeometry.HudClockLeftInset,'+[char]10+
            '                    HudCornerGeometry.HudClockTop + versionBadgeTailState.hudCornerShift,'+[char]10+
            '                    HudCornerGeometry.HudClockWidth, HudCornerGeometry.HudClockHeight);')=
            ('Rect bounds = new Rect(Screen.width - HudClockLeftInset, HudClockTop + hudCornerShift,'+[char]10+'                    HudClockWidth, HudClockHeight);')
    }
    foreach ($site in $changes.Keys) {
        $at=$source.IndexOf($site,[StringComparison]::Ordinal)
        if ($at -lt 0 -or $at -ne $source.LastIndexOf($site,[StringComparison]::Ordinal)) { throw "W10-06 clock site: $site" }
        $source=$source.Replace($site,$changes[$site])
    }
    return $source
}
$parts = @()
$checks = @()
$before = $after = $current = $moved = $owners = 0
foreach ($name in $spec.Keys) {
    $file = "src/Gameplay/ItemsAndOther/EtgMultiplayer$name.cs"
    $oldText = (git --no-pager -C $root show "${base}:$file") -join [char]10
    if ($LASTEXITCODE) { throw "Missing baseline $file" }
    $text = [IO.File]::ReadAllText((Resolve-CurrentSource "EtgMultiplayer$name.cs")).ReplaceLineEndings([string][char]10)
    if ($name -ceq 'Clock') { $text = Get-K3ClockProjection $text }
    $old = Plugin $oldText
    $live = Plugin $text
    $liveFields = @(Fields $live)
    $physical = @(3,33,46,3,3,3,5,1,1,1,21)[$owners]
    if ($liveFields.Count -ne $physical) { throw "$name P2 physical field count" }
    $comparison = $text
    if ($name -ceq 'Menu') {
        # W3-09 moved exactly two per-plugin navigation holders beside the Menu join view
        # and exposed the existing link builder to the extracted controller.
        foreach ($field in 'networkLobbyNavigation','foyerLobbyNavigation') {
            $declaration = "private readonly LobbyNavigation $field = new LobbyNavigation();"
            $hits = @($liveFields.Where({ $_.Name -ceq $field }))
            if ($hits.Count -ne 1 -or $hits[0].Field.ToString() -cne $declaration) { throw "W3-09 holder: $field" }
            $comparison = $comparison.Replace(("        " + $declaration + [char]10),"")
        }
        $sig = 'internal static void SetMenuNavigation(List<dfControl> controls)'
        if (!(Member $live 'SetMenuNavigation').StartsWith($sig,[StringComparison]::Ordinal)) { throw 'W3-09 link builder' }
        $comparison = $comparison.Replace($sig,$sig.Replace('internal','private'))
    }
    if ($name -cin 'KeyOptions','Menu','FoyerLobby','LayoutBarrier','GenerationAuthority') {
        $rel = [IO.Path]::GetRelativePath($root,(Resolve-CurrentSource "EtgMultiplayer$name.cs")).Replace('\','/')
        $comparison = Get-PreP2View $root $rel $comparison
    }
    $new = Plugin $comparison
    $actual = @(Fields $new)
    $current += $actual.Count
    if ($name -ceq 'GenerationAuthority') {
        # Undo only the L1 stamp and C2 wait sites for the original K3 comparison.
        if ($actual.Count -ne 24 -or $actual.Name[-1] -cne 'generationWait') { throw 'C2 field count or order' }
        $sites = [ordered]@{
            'private readonly EtgMultiplayerGenerationWaitCore generationWait = new EtgMultiplayerGenerationWaitCore();' =
                "private int clientGenAuthorityWaitStartFloor = -1;`n        private float clientGenAuthorityWaitStartAt;"
            'generationWait.Reset();' =
                "clientGenAuthorityWaitStartFloor = -1;`n            clientGenAuthorityWaitStartAt = 0f;"
            'hostLayoutStamp.Reset();' =
                "hostDungeonLayoutFloor = -1;`n            hostDungeonLayoutEpoch = 0u;`n            hostDungeonLayoutSeed = 0;"
            'hostLayoutStamp.Floor' = 'hostDungeonLayoutFloor'
            'hostLayoutStamp.Epoch' = 'hostDungeonLayoutEpoch'
            'hostLayoutStamp.Seed' = 'hostDungeonLayoutSeed'
        }
        $projected = $comparison
        foreach ($site in $sites.Keys) {
            $at = $projected.IndexOf($site, [StringComparison]::Ordinal)
            if ($at -lt 0 -or $at -ne $projected.LastIndexOf($site, [StringComparison]::Ordinal)) { throw "Expected one site: $site" }
            $projected = $projected.Replace($site, $sites[$site])
        }
        $new = Plugin $projected
    }
    $type = $name+'TailState'
    $owner = $type.Substring(0,1).ToLowerInvariant()+$type.Substring(1)
    $wanted = $spec[$name].Split(' ')
    $a = @(Fields $old)
    $b = @(Fields $new)
    $state = @($new.Members | Where-Object { $_.Identifier.ValueText -ceq $type })
    if ($state.Count -ne 1 -or ($state[0].Modifiers.Text -join ' ') -cne 'private sealed') { throw "$name container" }
    $items = @(Fields $state[0])
    if (($items.Name -join ' ') -cne $spec[$name]) { throw "$name field order" }
    if ($a.Count -ne $beforeCounts[$owners] -or $b.Count -ne $a.Count-$wanted.Count+1) { throw "$name count" }
    $ref = @($b | Where-Object Name -CEQ $owner)
    if ($ref.Count -ne 1 -or $ref[0].Field.ToString() -cne "private readonly $type $owner = new $type();") {
        throw "$name owner"
    }
    $order = foreach ($v in $a) {
        if ($v.Name -cnotin $wanted) { $v.Name }
        elseif ($v.Name -ceq $wanted[0]) { $owner }
    }
    if (($order -join ',') -cne ($b.Name -join ',')) { throw "$name placement" }
    foreach ($v in $items) {
        $prior = @($a | Where-Object Name -CEQ $v.Name)
        if ($prior.Count -ne 1 -or $prior[0].Field.ToString().Replace('private ','internal ') -cne $v.Field.ToString().Replace(([string][char]10+'    '),[string][char]10)) {
            throw "$name type, readonly or initializer: $($v.Name)"
        }
    }
    # Compare all other members including signatures, attributes, constants,
    # retained field initializers and nested iterator bodies.
    $left = (Remaining $old $wanted) -join '|'
    $right = (Remaining $new @($owner)) -join '|'
    $qualified = $left -creplace ('\b('+($wanted -join '|')+')\b'),($owner+'.$1')
    if ($right -cne $qualified) { throw "$name non-state change" }
    # These K3 holders did not move again. Project and exercise the current
    # holders and the current production methods, not their historical views.
    $liveState = @($live.Members.Where({$_.Identifier.ValueText -ceq $type}))
    $liveRef = @($liveFields.Where({$_.Name -ceq $owner}))
    if ($liveState.Count -ne 1 -or $liveRef.Count -ne 1 -or $liveState[0].ToString() -cne $state[0].ToString() -or
        $liveRef[0].Field.ToString() -cne $ref[0].Field.ToString()) { throw "$name live K3 holder" }
    $new = $live
    $parts += $liveState[0].ToString(),$liveRef[0].Field.ToString()
    $checks += "Check(!Object.ReferenceEquals(a.$owner,b.$owner));"
    switch ($name) {
        Menu {
            if (@((Member $new 'BeginMenuJoining') -split '\bjoinClock\b').Count -ne 3 -or
                @((Member $new 'TickNativeNetworkMenu') -split '\bjoinClock\b').Count -ne 10 -or
                $liveFields.Name -cnotcontains 'joinClock') { throw 'J3 joinClock' }
        }
        FoyerLobby { if ($liveFields.Name -cnotcontains 'foyerLobbyPanel') { throw 'foyer panel' } }
        GenerationTrace {
            foreach ($id in 'NativeGenerationStep','NativeGenerationRecord','ClearNativeGenerationTrace') {
                $parts += Member $new $id
            }
        }
        HuntProgress {
            # W1 takes the first declaration through MsgHuntProgress, plus the raw encoding slice.
            $huntHeader = Slice $text 'public partial class EtgMultiplayerPlugin' 'private const byte MsgHuntProgressAck'
            $parts += $huntHeader.Substring($huntHeader.IndexOf('{')+1)
            $parts += 'byte[] Hunt(byte kind,uint eventId,Peer peer,string enemyGuid) {'
            $parts += Slice $text 'byte[] packet = new byte[kind' 'recipients.Add('
            $parts += 'return packet; }'
            $parts += Member $new 'RefreshHuntProgressRun'
            $parts += Member $new 'HuntProgressRecipient'
            if (($oldText.Split([char]10)[82..89] -join '|') -cne ($text.Split([char]10)[82..89] -join '|') -or
                !$text.Contains('byte[] packet = new byte[kind') -or !$text.Contains('recipients.Add(')) { throw 'Hunt wire' }
        }
        CompatChestReconnect { $parts += Member $new 'ClearCompatChestReconnectState' }
        GenerationAuthority {
            # Match the W5 struct/method extractor, including its closing indentation.
            $end = [string][char]10 + '        }'
            foreach ($anchor in '[StructLayout(LayoutKind.Explicit)]','private byte[] BuildGenAuthorityPacket(') {
                $parts += (Slice $text $anchor $end) + $end
            }
            if ((Member $old 'BuildGenAuthorityPacket') -cne (Member $new 'BuildGenAuthorityPacket') -or
                !$text.Contains('private byte[] BuildGenAuthorityPacket(')) { throw 'generation wire' }
        }
        LayoutBarrier {
            $parts += Member $new 'LayoutBarrierNative32'
            $parts += [regex]::Match($text,'(?s)private void WriteLayoutHashToFloorReady.*?\n        }').Value
            if ((Member $old 'WriteLayoutHashToFloorReady') -cne (Member $new 'WriteLayoutHashToFloorReady') -or
                !$text.Contains('private void WriteLayoutHashToFloorReady(')) { throw 'layout wire' }
            $parts += Member $new 'ResetLayoutForHostFloor'
        }
    }
    $before += $a.Count; $after += $b.Count; $moved += $items.Count; $owners++
    if ($name -ceq 'Clock') {
        Write-Host "Clock $($a.Count) -> $($b.Count) (historical K3 projection; live clock file: no plugin, presentation: flag + holder)"
    } else { Write-Host "$name $($a.Count) -> $($b.Count) (live physical $($liveFields.Count))" }
}
if ($before -ne 191 -or $after -ne 140 -or $moved -ne 62 -or $owners -ne 11) { throw 'K3 totals' }
if ($current -ne 139) { throw 'K3 + C2 totals' }
$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
public class EtgMultiplayerPlugin {
    const int MaxPeers = 3;
    class KeyboardBindingMenuOption {} class Material {} class PauseMenuController {}
    class PlayerController {} class Texture2D {} class dfButton {} class dfLabel {}
    class FoyerCharacterSelectFlag {} class GUIStyle {} class ConfigEntry<T> {}
    class Chest {} class ClientChestReconnectState {} class HostChestReconnectRecord {}
    struct PeerHandle {}
    struct WireSessionKey {
        readonly int id; readonly uint epoch;
        public WireSessionKey(int id, uint epoch) { this.id=id; this.epoch=epoch; }
    }
    int wireSessionId = 1, NativeGenerationFloor = 1, localLayoutFloor = 3;
    uint sessionEpoch = 2, localLayoutHash = 7;
    bool sessionStarted = true;
    class Peer { public int layoutFloor, layoutJudgedFloor; public uint layoutHash, originBinding; }
    // Stub the protocol inputs, not the production encoders.
    const uint Magic = 0x12345678;
    const byte ProtocolRevision = 255, MsgGenAuthority = 0xAE;
    const int GenAuthorityHeaderSize = 56, GenAuthorityChunkBytes = 1100;
    int hostGenAuthorityFloor = 5;
    uint hostGenAuthorityEpoch = 9;
    byte[] hostGenAuthorityDigest = new byte[32], hostGenAuthorityBytes = new byte[1101];
    uint LocalLayoutHash() { return localLayoutHash; }
    Dictionary<int,Peer> peers = new Dictionary<int,Peer>();
    class AsyncOperation { public bool isDone, allowSceneActivation; public float progress; }
    static class Time { public static float realtimeSinceStartup = 1; }
    System.IO.TextWriter fileLog = null;
    static void Check(bool ok) { if (!ok) throw new Exception("K3 state assertion"); }
    // MEMBERS
    public static void RunK3() {
        EtgMultiplayerPlugin a = new EtgMultiplayerPlugin(), b = new EtgMultiplayerPlugin();
        // OWNERS
        Check(a.menuTailState.reopenNetworkMenuAt == -1f && a.menuTailState.addressClipboardFrame == -1);
        Check(a.personalPauseTailState.personalPauseClosedFrame == -1 && a.clockTailState.systemClockMillis == -1);
        Check(!Object.ReferenceEquals(a.clockTailState.systemClockBuffer,b.clockTailState.systemClockBuffer));
        FoyerLobbyTailState ui = a.foyerLobbyTailState;
        Check(ui.lobbyNameRequestTimes.Length == MaxPeers+1 && ui.lobbyChallengeChoices.Length == 3);
        ui.lobbyChallengeChoices[2] = new dfButton(); ui.lobbyNameRequestTimes[MaxPeers] = 12;
        Check(b.foyerLobbyTailState.lobbyChallengeChoices[2] == null && b.foyerLobbyTailState.lobbyNameRequestTimes[MaxPeers] == 0);
        byte[] ready = new byte[20];
        a.WriteLayoutHashToFloorReady(ready);
        Check(BitConverter.ToUInt32(ready,16) == 7);
        Peer peer = new Peer { originBinding = 44 };
        byte[] hunt = a.Hunt(0,12,peer,new string('A',32));
        Check(hunt.Length == 48 && hunt[4] == 0xE5 && hunt[47] == 65 &&
            BitConverter.ToUInt32(hunt,8) == 12 && BitConverter.ToUInt32(hunt,12) == 44);
        Check(a.Hunt(1,13,peer,"").Length == 16);
        a.hostGenAuthorityBytes[1100] = 77;
        byte[] tail = a.BuildGenAuthorityPacket(1100);
        Check(tail.Length == 57 && tail[56] == 77 && BitConverter.ToInt32(tail,20) == 1100);
        LayoutBarrierTailState layout = a.layoutBarrierTailState;
        Check(layout.layoutMismatchFloor == -1 && layout.layoutRestartAt == -1f);
        layout.layoutMismatchFloor = 2; layout.layoutRestartAt = 1;
        a.ResetLayoutForHostFloor(); a.ResetLayoutForHostFloor();
        Check(layout.layoutMismatchFloor == -1 && layout.layoutRestartAt == -1f && a.localLayoutFloor == -1 && a.localLayoutHash == 0);
        CompatChestReconnectTailState c = a.compatChestReconnectTailState;
        c.hostChestReconnectRecords[1] = new HostChestReconnectRecord();
        c.hostChestReconnectIdByInstance[new Chest()] = 1;
        c.clientChestReconnectStates[1] = new ClientChestReconnectState();
        c.compatChestReconnectHostBurstRemaining[new PeerHandle()] = 5;
        c.compatChestReconnectClientRetryTimer = c.compatChestReconnectHostBurstTimer = 1;
        Check(b.compatChestReconnectTailState.hostChestReconnectRecords.Count == 0);
        a.ClearCompatChestReconnectState(); a.ClearCompatChestReconnectState();
        Check(c.hostChestReconnectRecords.Count == 0 && c.hostChestReconnectIdByInstance.Count == 0 &&
            c.clientChestReconnectStates.Count == 0 && c.compatChestReconnectHostBurstRemaining.Count == 0 &&
            c.compatChestReconnectClientRetryTimer == 0 && c.compatChestReconnectHostBurstTimer == 0);
        HuntProgressTailState h = a.huntProgressTailState;
        a.RefreshHuntProgressRun();
        for (int i = 0; i < 2; ++i) {
            h.huntProgressEvent = 7; h.appliedHuntProgress.Add(7); h.pendingHuntProgress.Add(7,null);
            a.RefreshHuntProgressRun();
            Check(h.huntProgressEvent == 7 && h.appliedHuntProgress.Contains(7) && h.pendingHuntProgress.ContainsKey(7));
            if (i == 0) a.sessionEpoch++; else a.wireSessionId++;
            a.RefreshHuntProgressRun();
            Check(h.huntProgressEvent == 0 && h.appliedHuntProgress.Count == 0 && h.pendingHuntProgress.Count == 0);
        }
        a.ClearNativeGenerationTrace();
        GenerationTraceTailState t = a.generationTraceTailState;
        IEnumerator inner = new int[] {1}.GetEnumerator();
        NativeGenerationStep step = new NativeGenerationStep(a,inner,inner,"k3");
        t.nativeGenerationSteps.Add(step.record);
        Check(step.Active && step.MoveNext() && t.nativeGenerationTraceLines == 1);
        step.Observe("error",new Exception(),true);
        Check(t.nativeGenerationTraceErrors == 1 && b.generationTraceTailState.nativeGenerationTraceErrors == 0);
        b.ClearNativeGenerationTrace(); Check(step.Active);
        a.ClearNativeGenerationTrace();
        Check(!step.Active && t.nativeGenerationSteps.Count == 0 && t.nativeGenerationTraceErrors == 0 && t.nativeGenerationTraceLines == 0);
    }
}
'@
$fixture = $fixture.Replace('// MEMBERS',($parts -join [char]10)).Replace('// OWNERS',($checks -join [char]10))
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649,0414'
[EtgMultiplayerPlugin]::RunK3()
Write-Host "K3 PASS 191 -> 140 ($current after C2; 120 physical after W3-09); 62 moved, 11 owners; C# 5 isolation, resets, iterator and wire anchors"
