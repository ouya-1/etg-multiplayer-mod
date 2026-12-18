#requires -Version 7
param([switch]$ProjectionOnly)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test_track_h2_session_audio_goop.ps1')
function New-DrillAssembly([string[]]$Sources, [string[]]$Defines = @()) {
    foreach ($d in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') { Add-Type -Path (Join-Path $PSHOME "$d.dll") }
    $opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5).WithPreprocessorSymbols($Defines)
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($s in $Sources) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $opt)
    })
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($path in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)
    })
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Drill'+[guid]::NewGuid().ToString('N'), $trees, $refs, $options)
    $stream = [IO.MemoryStream]::new()
    try {
        $result = $comp.Emit($stream)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error | Select-Object -First 35) -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($stream.ToArray())
    } finally { $stream.Dispose() }
}
if ($ProjectionOnly) { return }
$root = Split-Path -Parent $PSScriptRoot
$dir = 'src/Gameplay/ItemsAndOther'
$names = 'DrillParticipants','DrillRooms','ActiveEffectAuthority','ActiveEffectWorld'
$all = Get-H2UnitIndex (Join-Path $root 'src')
$paths = @($names + 'DrillRequestCore' | ForEach-Object { $all.get_Item("EtgMultiplayer$_.cs") })
$index = New-TestInputIndex -SourceFiles $paths
$type = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreType = 'EtgMultiplayer.DrillRequestCore'
$core = Get-TestMember -Index $index -Id "T:$coreType"
$owner = Get-TestMember -Index $index -Id "F:$type.drillRequest"
if ($owner.Source -cne 'private readonly DrillRequestCore drillRequest = new DrillRequestCore();' -or
    ($core.Node.Modifiers.Text -join ' ') -cne 'internal sealed' -or
    $core.Node.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
    $core.Node.Parent.Members.Count -ne 1 -or
    $core.Node.Parent.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax] -or
    $core.Node.Parent.Parent.Members.Count -ne 1) { throw 'owner' }
foreach ($n in 'pendingRemoteDrillItem','pendingDrillRequestChest') {
    $field = Get-TestMember -Index $index -Id "F:$coreType.$n"
    if (($field.Node.Modifiers.Text -join ' ') -cne 'private') { throw "storage: $n" }
}
function Fields($text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $count = 0
    $pluginPart = @($tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if ($pluginPart.Count -ne 1) { throw 'Missing or ambiguous Drill plugin partial' }
    foreach ($node in $pluginPart[0].Members) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            'static' -notin $node.Modifiers.Text -and 'const' -notin $node.Modifiers.Text) { $count += $node.Declaration.Variables.Count }
    }
    $count
}
function Check-External($text) {
    if ($text -cnotmatch 'pendingRemoteDrillItem|pendingDrillRequestChest|drillRequest|DrillRequestCore|\\[uU]') { return }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    foreach ($token in $tree.GetRoot().DescendantTokens()) {
        if ($token.ValueText -cin 'pendingRemoteDrillItem','pendingDrillRequestChest','DrillRequestCore') { throw "external: $token" }
        if ($token.ValueText -cne 'drillRequest') { continue }
        $expr = $token.Parent
        if ($expr.Parent.Name -eq $expr) { $expr = $expr.Parent }
        $call = $expr.Parent
        if ($call.Name.Identifier.ValueText -cin 'ClearRequestChest','SelectChest','BeginRemoteInvoke','EndRemoteInvoke','MatchesRemote','Clear' -and $call.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { continue }
        if ($call.Name.Identifier.ValueText -ceq 'RequestChest' -and ($call.Parent.Kind().ToString() -eq 'EqualsExpression' -or ($call.Parent.Kind().ToString() -eq 'Argument' -and !$call.Parent.RefKindKeyword.Text))) { continue }
        throw "alias or write: $call"
    }
}
foreach ($file in $all.Values) {
    $text = [IO.File]::ReadAllText($file)
    if ($file -eq $owner.Path) { $text = $text.Replace($owner.Source,'') }
    if ($file -eq $core.Path) { $text = $text.Replace($core.Source,'') }
    Check-External $text
}
foreach ($bad in 'pendingRemoteDrillItem = null;', 'Chest pendingDrillRequestChest;', 'var alias = drillRequest;', 'F(ref drillRequest.RequestChest);','F(out drillRequest);','drillRequest.RequestChest = null;') {
    $caught = $false
    try { Check-External "class C { void M() { $bad } }" } catch { $caught = $true }
    if (!$caught) { throw "escaped: $bad" }
}
# Check commands reached by migrated non-Q3 statements before expanding their call
# sites for the original, whole-file comparison. Check the live implementations:
# an altered command, call argument, order or surrounding line must fail.
$extraPaths = @('ActiveUseLedgerCore','ActiveItemResendTraceCore','ActiveEffectsState','CombatHitScopeCore','Combat','TeleporterEye') |
    ForEach-Object { $all.get_Item("EtgMultiplayer$_.cs") }
$p2 = New-TestInputIndex -SourceFiles $extraPaths
foreach ($row in @(
    @('EtgMultiplayer.EtgMultiplayerActiveEffectsState','activeUseLedger','internal readonly ActiveUseLedgerCore activeUseLedger = new ActiveUseLedgerCore();'),
    @('EtgMultiplayer.EtgMultiplayerActiveEffectsState','activeItemResendTrace','internal readonly ActiveItemResendTraceCore activeItemResendTrace = new ActiveItemResendTraceCore();'),
    @($type,'combatHitScope','private readonly CombatHitScopeCore combatHitScope = new CombatHitScopeCore();'),
    @($type,'deferredTeleporterPosition','private readonly DeferredTeleporterJournalPositionCore deferredTeleporterPosition = new DeferredTeleporterJournalPositionCore();')
)) {
    if ((Get-TestMember -Index $p2 -Id "F:$($row[0]).$($row[1])").Source -cne $row[2]) { throw "Phase 2 owner changed: $($row[1])" }
}
$contracts = @{
    "EtgMultiplayer.ActiveUseLedgerCore" = @(
        'internal void BeginBatch(EtgMultiplayerPlugin.PendingActiveUseBatch batch) { activeItemUseInFlightBatch = batch; }',
        'internal uint NextOrdinal() { return ++ activeItemUseOrdinal; }',
        'internal void ResetCheeseAudio() { hostCheeseLastEatAudioAt = 0f; }',
        'internal void RecordInvalidUse() { activeItemUseInvalid ++; }',
        'internal void RecordSuppressedStrike() { activeItemStrikeSuppressed ++; }',
        'internal void RecordRoomObjectRefusal() { activeItemRoomObjectRefused ++; }',
        'internal void RecordUse(string detail) { activeItemUseLast = detail; }',
        'internal void BeginSummonCount() { activeItemSummonLive = 0; }',
        'internal void CountLiveSummon() { activeItemSummonLive ++; }',
        'internal void BeginEscape(RoomHandler from) { pendingEscapeFrom = from; }',
        'internal void ResolveEscape(RoomHandler to) { pendingEscapeTo = to; }',
        'internal void ClearEscape() { pendingEscapeFrom = null; pendingEscapeTo = null; }',
        'internal void PrepareSummon(GameObject prefab, RoomHandler room) { pendingSummonPrefab = prefab; pendingSummonRoom = room; }',
        'internal void ClearSummon() { pendingSummonPrefab = null; pendingSummonRoom = null; }',
        'internal void ReserveRoomObject(Vector2 cell) { pendingRoomObjectCell = cell; }',
        'internal void ClearRoomObject() { pendingRoomObjectCell = null; }',
        'internal void ChooseRopeRule(string rule) { activeItemRopeRule = rule; }',
        'internal void PrepareRope(RoomHandler from, RoomHandler to) { pendingRopeFrom = from; pendingRopeTo = to; }',
        'internal void ClearRopeRoute() { pendingRopeFrom = null; pendingRopeTo = null; }',
        'internal void ResetRope() { ClearRopeRoute(); activeItemRopeRule = "none"; }'
    )
    "EtgMultiplayer.ActiveItemResendTraceCore" = @(
        'internal int ResendIndex(int count) { if(activeItemResendCursor >= count) activeItemResendCursor = 0; return activeItemResendCursor; }',
        'internal void AdvancePastAnswer() { activeItemResendCursor ++; }',
        'internal void RecordReplay(uint ordinal, int slot, byte result, byte reason, int itemId, byte profile) { activeItemUseLastReplay = "ordinal=" + ordinal + " slot=" + slot + " result=" + result + " reason=" + reason + " item=" + itemId + " profile=" + profile; }',
        'internal void RecordIndeterminateReplay(uint ordinal, int slot) { activeItemUseLastReplay = "indeterminate ordinal=" + ordinal + " slot=" + slot; }',
        'internal void RecordConflict(uint ordinal, int slot) { activeItemUseLastReplay = "conflict ordinal=" + ordinal + " slot=" + slot; }',
        'internal void RecordUnprovenReplay(uint ordinal, int slot) { activeItemUseLastReplay = "unproven ordinal=" + ordinal + " slot=" + slot; }',
        'internal void RecordDeferredFull(uint ordinal, int slot) { activeItemUseLastReplay = "deferred-full ordinal=" + ordinal + " slot=" + slot; }',
        'internal void RecordUnknown(byte profile, int itemId, uint ordinal, int slot, string detail) { activeItemUseLastUnknown = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal + " slot=" + slot + " " + detail; }',
        'internal void RecordReject(byte profile, int itemId, uint ordinal, byte reason, string detail) { activeItemUseLastReject = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal + " reason=" + reason + " [" + detail + "]"; }'
    )
    "EtgMultiplayer.CombatHitScopeCore" = @(
        'public struct EffectFrame { public readonly int Slot; public readonly string Cause; public EffectFrame(int slot, string cause) { Slot = slot; Cause = cause; } }',
        'public EffectFrame CaptureEffect() { return new EffectFrame(applyingEffectSlot, applyingEffectCause); }',
        'public void BeginEffect(int slot) { applyingEffectSlot = slot; }',
        'public void DescribeEffect(string cause) { applyingEffectCause = cause; }',
        'public void RestoreEffect(EffectFrame previous) { applyingEffectSlot = previous.Slot; applyingEffectCause = previous.Cause; }'
    )
    "$type.DeferredTeleporterJournalPositionCore" = @(
        'internal TeleporterPositionTicket Snapshot { get { return pendingTeleporterJournalPosition == null ? null : pendingTeleporterJournalPosition.teleporterTicket; } }',
        'internal void Cancel() { pendingTeleporterJournalPosition = null; }'
    )
    "$type.TeleporterPositionTicket" = @(
        'private readonly ClientJournalRestore original;',
        'internal TeleporterPositionTicket(ClientJournalRestore original) { this.original = original; }',
        'internal PositionOnly snapshot { get { return new PositionOnly(original.snapshot.position); } }'
    )
}
foreach ($key in $contracts.Keys) {
    $declaration = Get-TestMember -Index $p2 -Id "T:$key"
    $actualMembers = @($declaration.Node.Members | ForEach-Object { $_.DescendantTokens().Text -join [char]31 })
    foreach ($member in $contracts[$key]) {
        $node = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($member)
        if (!$node -or $node.ContainsDiagnostics -or ($node.DescendantTokens().Text -join [char]31) -cnotin $actualMembers) {
            throw "Phase 2 command or storage mismatch: $key / $member"
        }
    }
}


function Expand-Phase2DrillConsumer([string]$text,[string]$unit,[string]$livePath) {
    # These fixed revisions are the specific extraction waves, not HEAD or the
    # working tree. Their reviewed, zero-context hunks supply literal before/after
    # spans (never a replacement file). Match EVERY live side before expansion.
    $plan = @{
        DrillRooms = @('441f0b68c',7,'DrillRoomSentSequenceCore|drillRoomSequence\.|TeleporterPositionTicket|deferredTeleporterPosition\.Cancel\(')
        ActiveEffectAuthority = @('2d0b72778',21,'activeEffectsState\.(activeItemResendTrace|activeUseLedger)\.')
        ActiveEffectWorld = @('65876ba60',23,'activeEffectsState\.activeUseLedger\.|combatHitScope\.')
    }
    if ($unit -ceq 'DrillParticipants') { return $text }
    $revision,$expected,$anchor = $plan[$unit]
    $relative = [IO.Path]::GetRelativePath($root,$livePath).Replace('\','/')
    $lines = git --no-optional-locks --no-lazy-fetch -C $root diff --no-ext-diff --no-textconv --no-color --unified=0 --inter-hunk-context=0 380f8a1a $revision -- $relative
    if ($LASTEXITCODE) { throw "Cannot read the Phase 2 extraction spans: $unit" }
    $hunks = [Collections.Generic.List[object]]::new()
    foreach ($line in $lines) {
        if ($line -cmatch '^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@') {
            $h = @{ OldCount=$(if ($Matches[2]) { [int]$Matches[2] } else { 1 })
                Start=[int]$Matches[3]-1; NewCount=$(if ($Matches[4]) { [int]$Matches[4] } else { 1 })
                Old=[Collections.Generic.List[string]]::new(); New=[Collections.Generic.List[string]]::new() }
            $hunks.Add($h)
        } elseif ($hunks.Count -and $line.StartsWith('+')) { $h.New.Add($line.Substring(1)) }
        elseif ($hunks.Count -and $line.StartsWith('-')) { $h.Old.Add($line.Substring(1)) }
    }
    if ($hunks.Count -ne $expected) { throw "Unexpected number of $unit extraction spans: $($hunks.Count)" }
    $live = [Collections.Generic.List[string]]::new([string[]]($text -split [char]10))
    for ($n=$hunks.Count-1; $n -ge 0; $n--) {
        $h = $hunks[$n]
        if (!$h.NewCount -or $h.Old.Count -ne $h.OldCount -or $h.New.Count -ne $h.NewCount -or
            ($h.New -join [char]10) -cnotmatch $anchor) { throw "Unexpected $unit extraction at $($h.Start+1)" }
        for ($j=0; $j -lt $h.NewCount; $j++) {
            if ($live[$h.Start+$j] -cne $h.New[$j]) { throw "Changed $unit call site at line $($h.Start+$j+1)" }
        }
        $live.RemoveRange($h.Start,$h.NewCount)
        $live.InsertRange($h.Start,$h.Old)
    }
    $live -join [char]10
}

# Inverse only the allowed substitutions. This pins all rejection predicates, both
# ownership reads, the early disconnect return and disposal ordering to Wave 1.
for ($i=0;$i -lt 4;$i++) {
    $old = (git --no-optional-locks --no-lazy-fetch show "e1154440:$dir/EtgMultiplayer$($names[$i]).cs") -join [char]10
    if ($LASTEXITCODE) { throw 'baseline' }
    $now = [IO.File]::ReadAllText($paths[$i]).Replace([string][char]13,'')
    $before = Fields $old
    $after = Fields $now
    if ($before -ne @(2,14,0,0)[$i] -or $after -ne @(1,14,0,0)[$i]) { throw "counts $before $after" }
    "$($names[$i]) $before -> $after"
    $consumer = Expand-Phase2DrillConsumer $now $names[$i] $paths[$i]
    $back = $consumer.Replace($owner.Source, "private PaydayDrillItem pendingRemoteDrillItem;" + [char]10 + "        private Chest pendingDrillRequestChest;").
        Replace('drillRequest.BeginRemoteInvoke(item);','pendingRemoteDrillItem = item;').
        Replace('drillRequest.EndRemoteInvoke();','pendingRemoteDrillItem = null;').
        Replace('drillRequest.ClearRequestChest();','pendingDrillRequestChest = null;').
        Replace('drillRequest.SelectChest(chest);','pendingDrillRequestChest = chest;').
        Replace('drillRequest.RequestChest','pendingDrillRequestChest').
        Replace('plugin.drillRequest.MatchesRemote(__instance)','__instance == plugin.pendingRemoteDrillItem').
        Replace('drillRequest.Clear();','pendingRemoteDrillItem = null;' + [char]10 + '            pendingDrillRequestChest = null;')
    if ($back.Trim() -cne $old.Trim()) { throw "unexpected drift $($names[$i])" }
}
$part = [IO.File]::ReadAllText($paths[0])
$start = $part.IndexOf('drillRequest.BeginRemoteInvoke(item);')
$body = $part.Substring($start,$part.IndexOf('drillRequest.ClearRequestChest();',$start)-$start+'drillRequest.ClearRequestChest();'.Length)
$test = @'
using System;
using System.Collections;
using System.Reflection;
using EtgMultiplayer;
class Chest {}
class PaydayDrillItem {
    public int id;
    public static bool operator ==(PaydayDrillItem a,PaydayDrillItem b) { return (object)a==null ? (object)b==null : (object)b!=null && a.id==b.id; }
    public static bool operator !=(PaydayDrillItem a,PaydayDrillItem b) { return !(a==b); }
}
public class Probe {
    static class GameManager { public static Probe Instance; }
    Probe Dungeon { get { return this; } }
    int fault, calls;
    IEnumerator Factory(object room,Chest chest) {
        if(!drillRequest.MatchesRemote(new PaydayDrillItem{id=7}) || chest!=drillRequest.RequestChest) throw new Exception("ownership");
        calls++;
        if(fault==1) throw new InvalidOperationException();
        return null;
    }
    void StartCoroutine(IEnumerator r) {
        if(drillRequest.MatchesRemote(new PaydayDrillItem{id=7}) || drillRequest.RequestChest==null) throw new Exception("early release");
        calls++;
        if(fault==2) throw new InvalidOperationException();
    }
    void Run(int f) {
        fault=f;
        var chest=new Chest();
        var item=new PaydayDrillItem{id=7};
        object room=null;
        var transition=typeof(Probe).GetMethod("Factory",BindingFlags.Instance|BindingFlags.NonPublic);
        drillRequest.SelectChest(chest);
        try {
            __BODY__
            if (f!=0) throw new Exception("exception lost");
        } catch(TargetInvocationException ex) { if(f!=1 || !(ex.InnerException is InvalidOperationException)) throw; }
          catch(InvalidOperationException) { if(f!=2) throw; }
        if(calls!=(f==1?1:2) || drillRequest.MatchesRemote(item) || drillRequest.RequestChest!=(f==0?null:chest)) throw new Exception("cleanup");
        drillRequest.BeginRemoteInvoke(item); drillRequest.Clear(); drillRequest.Clear();
        if(drillRequest.MatchesRemote(item) || drillRequest.RequestChest!=null) throw new Exception("repeat");
    }
    public static void Test() { for(int i=0;i<3;i++) { GameManager.Instance=new Probe(); GameManager.Instance.Run(i); } }
    __OWNER__
}
'@
$test = $test.Replace('__OWNER__', $owner.Source).Replace('__BODY__', $body.Replace('transition.Invoke(item,','transition.Invoke(this,'))
$assembly = New-DrillAssembly @($test,[IO.File]::ReadAllText($core.Path))
$probe = $assembly.GetType('Probe',$true)
$probe::Test()
"Q3 PASS files=$($all.Count) externalWrites=0 negatives=6 invoke=3 delta=-1"
