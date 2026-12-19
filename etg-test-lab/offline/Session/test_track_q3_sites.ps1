#requires -Version 7
param([switch]$ProjectionOnly)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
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
$root = (Join-Path $PSScriptRoot '../../..')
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
$hostPath = $all.get_Item('EtgMultiplayerItemSustainedTxns.cs')
$hostIndex = New-TestInputIndex -SourceFiles $hostPath
$view = Get-TestMember -Index $hostIndex -Id "P:$type.AuthorityDrillChest"
if ($view.Source -cne 'internal Chest AuthorityDrillChest { get { return drillRequest.RequestChest; } }') { throw 'Drill chest port' }
function Check-External($text) {
    if ($text -cnotmatch 'pendingRemoteDrillItem|pendingDrillRequestChest|drillRequest|DrillRequestCore|AuthorityDrillChest|\\[uU]') { return }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    foreach ($token in $tree.GetRoot().DescendantTokens()) {
        if ($token.ValueText -cin 'pendingRemoteDrillItem','pendingDrillRequestChest','DrillRequestCore') { throw "external: $token" }
        if ($token.ValueText -ceq 'AuthorityDrillChest') {
            $use = $token.Parent.Parent
            if ($use.ToString() -ceq 'host.AuthorityDrillChest' -and $use.Parent.Kind().ToString() -ceq 'EqualsExpression' -and
                $use.Parent.Left -eq $use -and $use.Parent.Right.Kind().ToString() -ceq 'NullLiteralExpression') { continue }
            throw "alias or write through authority port: $use"
        }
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
    if ($file -eq $view.Path) { $text = $text.Replace($view.Source,'') }
    Check-External $text
}
foreach ($bad in 'pendingRemoteDrillItem = null;', 'Chest pendingDrillRequestChest;', 'var alias = drillRequest;', 'F(ref drillRequest.RequestChest);','F(out drillRequest);','drillRequest.RequestChest = null;',
    'var alias = host.AuthorityDrillChest;', 'F(ref host.AuthorityDrillChest);', 'host.AuthorityDrillChest = null;') {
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

# Generate the W19 Drill oracle from the pinned consumer; check both sides of the
# ports and the real admission entry independently of the historical substitutions.
function Check-W19Authority([string]$old,[string]$live,[string]$admissionBase) {
    function Parse([string]$s) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s).GetRoot() }
    # A member inherits the containing file's preprocessor state. Never re-lex its text.
    function NodeTokens([Microsoft.CodeAnalysis.SyntaxNode]$node) { $node.DescendantTokens().Text -join [char]31 }
    function LiteralTokens([string]$s) {
        # Fixed, directive-free snippets only. ParseTokens adds EOF; member tokens do not.
        $eof = [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::EndOfFileToken
        @([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens($s) | Where-Object { $_.RawKind -ne $eof }).Text -join [char]31
    }
    $legacy = (Parse $old).Members[0].Members[0]
    $ports = (Parse ([IO.File]::ReadAllText($hostPath))).Members[0].Members[0].Members
    function Port([string]$n) {
        $hits = @($ports | Where-Object { $_.Identifier.ValueText -ceq $n })
        if ($hits.Count -ne 1) { throw "Missing or ambiguous authority port $n" }
        $hits[0]
    }
    function Check-Port([string]$name, [string]$expected) {
        if ((NodeTokens (Port $name)) -cne (LiteralTokens $expected)) { throw "Changed W19 host port: $name" }
    }
    $getters = @{
        AuthorityState=@('EtgMultiplayerActiveEffectsState','activeEffectsState'); AuthorityVerboseLogs=@('bool','verboseLogs');
        AuthorityIsClient=@('bool','IsClient'); AuthorityHosting=@('bool','hosting'); AuthoritySessionStarted=@('bool','sessionStarted');
        AuthoritySessionEpoch=@('uint','sessionEpoch'); AuthorityPendingTeleporterResult=@('byte','pendingTeleporterResult');
        AuthorityDrillChest=@('Chest','drillRequest.RequestChest'); AuthorityParticipants=@('Dictionary<Guid,Peer>.ValueCollection','participants.Values');
        AuthorityPeers=@('AuthorityPeerView','new AuthorityPeerView(peers)')
    }
    $replace = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($n in $getters.Keys) {
        $ret,$value = $getters[$n]
        Check-Port $n "internal $ret $n { get { return $value; } }"
        $replace[$value] = "host.$n"
    }
    $replace['peers'] = 'host.AuthorityPeers'
    Check-Port AuthorityPeerView 'internal struct AuthorityPeerView { private readonly Dictionary<PeerHandle,Peer> peers; internal AuthorityPeerView(Dictionary<PeerHandle,Peer> peers){this.peers=peers;} public Dictionary<PeerHandle,Peer>.Enumerator GetEnumerator(){return peers.GetEnumerator();} internal bool TryGetValue(PeerHandle key,out Peer peer){return peers.TryGetValue(key,out peer);} }'
    Check-Port AuthorityClearDrillChest 'internal void AuthorityClearDrillChest(){drillRequest.ClearRequestChest();}'
    Check-Port AuthoritySelectDrillChest 'internal void AuthoritySelectDrillChest(Chest chest){drillRequest.SelectChest(chest);}'
    Check-Port AuthorityDrillRoom 'internal RoomHandler AuthorityDrillRoom(int slot){ Peer remote; return remotePlayers.TryGetValue(slot,out remote) ? ResolveRemoteRoom(remote) : null; }'
    Check-Port AuthorityDrillRunning 'internal bool AuthorityDrillRunning(RoomHandler room){ foreach(DrillTransitionContext running in drillHostRooms.Values) if(running.Source==room) return true; return false; }'
    $flash = $legacy.Members.Where({$_.Identifier.ValueText -ceq 'ClearActiveItemSlotReceipts'})[0].Body.Statements[-1].ToString()
    Check-Port AuthorityClearFlash "internal void AuthorityClearFlash(int slot){$flash}"
    function CallArgs($m) {
        @($m.ParameterList.Parameters | ForEach-Object {
            (@($_.Modifiers.Text | Where-Object { $_ }) + $_.Identifier.Text) -join ' '
        })
    }
    foreach ($target in 'IsManagedActiveProfile','RetireCheeseWheelSlot','LogBoth','TrySendWorldPacketToPeer','BuildActiveItemUsedPacket',
        'SendActiveItemUsed','IsFinite','ReadActiveItem','HandleActiveItemAnswerConfirmation',
        'HandleActiveItemShieldEndRequest','HandleActiveItemCheeseEndRequest','TryCoopPosition','PickTeleporterDestination',
        'SummonEntityPrefab','RopeRefusalReason','ResolveRopeDestination','ExecuteAuthoritativeActiveProfile') {
        $n = 'Authority' + $target
        $p = Port $n
        $prefix = if ($p.ReturnType.ToString() -cne 'void') {'return '} else {''}
        if ($p.Modifiers.ToString() -cne 'internal' -or
            (NodeTokens $p.Body) -cne (LiteralTokens ("{" + $prefix + $target + '(' + ((CallArgs $p) -join ',') + ');}'))) { throw "Wrong authority forwarding: $n" }
        $replace[$target] = "host.$n"
    }
    $values = Port AuthorityValues
    if ($values.Modifiers.ToString() -cne 'internal static') { throw 'AuthorityValues owner' }
    foreach ($field in $values.Members) {
        $vars = $field.Declaration.Variables
        $n = $vars[0].Identifier.ValueText
        if ($field.Modifiers.ToString() -cne 'internal const' -or $vars.Count -ne 1 -or
            $vars[0].Initializer.Value.ToString() -cne "EtgMultiplayerPlugin.$n") { throw "Invalid constant alias: $n" }
        $replace.Add($n, "V.$n")
    }
    $aliases = @('Peer','ActiveItemAnswer','CheeseWheelLease','PendingActiveItemRequest','V') | ForEach-Object {
        $target = if ($_ -ceq 'V') {'AuthorityValues'} else {$_}
        "using $_ = EtgMultiplayer.EtgMultiplayerPlugin.$target;"
    }
    $answer = $legacy.Members[0]
    if ($answer.Identifier.ValueText -cne 'ActiveItemAnswer' -or (Port ActiveItemAnswer).ToString() -cne $answer.ToString()) { throw 'Moved answer record drift' }
    $expected = $old.Replace("        " + $answer.ToString() + [char]10 + [char]10,'').
        Replace('public partial class EtgMultiplayerPlugin','internal static class ActiveItemAuthorityFlow').
        Replace('namespace EtgMultiplayer', ($aliases -join [char]10) + [char]10 + [char]10 + 'namespace EtgMultiplayer')
    $methods = @($legacy.Members | Select-Object -Skip 1)
    $instance = @($methods | Where-Object { 'static' -cnotin $_.Modifiers.Text } | ForEach-Object { $_.Identifier.Text })
    foreach ($m in $methods) {
        $name = $m.Identifier.Text
        $sig = $m.ToString().Substring(0,$m.Body.SpanStart - $m.SpanStart)
        $params = @(CallArgs $m)
        $call = @($(if ($name -cin $instance) { 'this' }) | Where-Object { $_ }) + $params
        $prefix = if ($m.ReturnType.ToString() -cne 'void') { 'return ' } else { '' }
        $stub = @($ports | Where-Object { $_.Identifier.Text -ceq $name -and $_.ParameterList.ToString() -ceq $m.ParameterList.ToString() })
        $want = $sig + '{' + $prefix + 'ActiveItemAuthorityFlow.' + $name + '(' + ($call -join ',') + ');}'
        if ($stub.Count -ne 1 -or (NodeTokens $stub[0]) -cne (LiteralTokens $want)) { throw "Invalid authority stub: $name" }
        $newSig = $sig -creplace '^private (static )?', 'internal static '
        if ($name -cin $instance) { $newSig = $newSig.Replace("$name(", "$name(EtgMultiplayerPlugin host, ") }
        $body = $m.Body.ToString()
        $tokens = @($m.Body.DescendantTokens())
        for ($k=$tokens.Count-1; $k -ge 0; $k--) {
            $token = $tokens[$k]; $id = $token.Text; $pos = $token.SpanStart - $m.Body.SpanStart
            if ($id -ceq 'this') { $body = $body.Remove($pos,$id.Length).Insert($pos,'host'); continue }
            if ($token.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -or $token.Parent.Parent.Name -eq $token.Parent) { continue }
            if ($replace.ContainsKey($id)) { $body = $body.Remove($pos,$id.Length).Insert($pos,$replace[$id]) }
            elseif ($id -cin $instance -and $token.Parent.Parent.Expression -eq $token.Parent -and $token.Parent.Parent.ArgumentList) {
                $body = $body.Insert($token.Parent.Parent.ArgumentList.OpenParenToken.Span.End - $m.Body.SpanStart,'host, ')
            }
        }
        $body = $body.Replace('drillRequest.ClearRequestChest()', 'host.AuthorityClearDrillChest()').
            Replace('drillRequest.SelectChest(chest)', 'host.AuthoritySelectDrillChest(chest)').
            Replace('drillRequest.RequestChest', 'host.AuthorityDrillChest').
            Replace($flash,'host.AuthorityClearFlash(slot);').
            Replace("foreach (KeyValuePair<Guid, Peer> pair in participants)`n            {`n                Peer seat = pair.Value;",
                "foreach (Peer seat in host.AuthorityParticipants)`n            {").
            Replace("Peer remote;`n                RoomHandler room = remotePlayers.TryGetValue(connection.assignedSlot, out remote)`n                    ? ResolveRemoteRoom(remote) : null;",
                'RoomHandler room = host.AuthorityDrillRoom(connection.assignedSlot);')
        $before = @'
foreach (DrillTransitionContext running in drillHostRooms.Values)
                    if (running.Source == room)
                    {
                        RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point,
                            V.ActiveItemReasonBusy, "the source room already has its shared drill battle");
                        return;
                    }
'@
        $after = @'
if (host.AuthorityDrillRunning(room))
                {
                    RejectActiveItemUse(host, connection, itemId, ordinal, profile, requestFlags, point,
                        V.ActiveItemReasonBusy, "the source room already has its shared drill battle");
                    return;
                }
'@
        $body = $body.Replace($before.Replace("`r",''),$after.Replace("`r",''))
        $expected = $expected.Replace($m.ToString(), $newSig + $body)
    }
    function DrillSite([string]$source) {
        $unit = Parse $source
        $ns = @($unit.Members | Where-Object { $_.Name.ToString() -ceq 'EtgMultiplayer' })
        $flow = @($ns.Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ActiveItemAuthorityFlow'
        })
        $entry = @($flow.Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'HandleActiveItemUse'
        })
        if ($ns.Count -ne 1 -or $flow.Count -ne 1 -or $entry.Count -ne 1 -or !$entry[0].Body -or $entry[0].ContainsDiagnostics) { throw 'Wrong Drill entry' }
        $m = $entry[0]
        $signature = @($m.DescendantTokens() | Where-Object { $_.SpanStart -lt $m.Body.SpanStart })
        if (($signature.Text -join [char]31) -cne (LiteralTokens 'internal static void HandleActiveItemUse(EtgMultiplayerPlugin host, byte[] packet, PeerHandle source)')) { throw 'Wrong Drill signature' }
        $blocks = @($unit.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            (NodeTokens $_.Condition) -ceq (LiteralTokens 'profile == V.ActiveProfileDrill')
        })
        if ($blocks.Count -ne 1 -or ![object]::ReferenceEquals($blocks[0].Parent,$m.Body)) { throw 'Drill is not a direct admission statement' }
        [pscustomobject]@{ Method=$m; Branch=$blocks[0] }
    }
    # Compare executable admission order, not a whole stale partial. Only these
    # two retirement expressions changed in this method; rewrite the pinned side.
    $oracle = NodeTokens (DrillSite $admissionBase).Method
    foreach ($pair in @(
        @('uint watermark; if (host.AuthorityState.activeItemWatermarks.TryGetValue(connection.assignedSlot, out watermark) && ordinal <= watermark && (ActiveEffectRetirementRules.IsOutside(watermark - ordinal) || ActiveEffectRetirementRules.IsMarked(host.AuthorityState.activeItemRetiredBits[connection.assignedSlot], watermark - ordinal)))',
          'if (host.AuthorityState.IsActiveItemRetired(connection.assignedSlot, ordinal))'),
        @('host.AuthorityMarkActiveItemRetired(connection.assignedSlot, ordinal);','host.AuthorityState.MarkActiveItemRetired(connection.assignedSlot, ordinal);')
    )) {
        # Both pinned deltas are interior sequences; match and preserve both token boundaries.
        $from = [string][char]31 + (LiteralTokens $pair[0]) + [char]31
        $to = [string][char]31 + (LiteralTokens $pair[1]) + [char]31
        $p = $oracle.IndexOf($from,[StringComparison]::Ordinal)
        if ($p -lt 0 -or $p -ne $oracle.LastIndexOf($from,[StringComparison]::Ordinal)) { throw 'Ambiguous retirement delta in pinned admission' }
        $oracle = $oracle.Remove($p,$from.Length).Insert($p,$to)
    }
    $historicalBranch = NodeTokens (DrillSite $expected).Branch
    # Bind in the real source namespace, not a stub that silently omits competing
    # types or partials. The guard's tree is replaced only by each in-memory control.
    $authorityPath = $all.get_Item('EtgMultiplayerActiveEffectAuthority.cs')
    $contextTrees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($path in $all.Values) {
        if ($path -cne $authorityPath) {
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path),
                [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default, $path)
        }
    })
    $context = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('DrillAdmission').AddSyntaxTrees($contextTrees).
        AddReferences([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([object].Assembly.Location))
    function Assert-DrillAdmission([string]$source) {
        $site = DrillSite $source
        if ((NodeTokens $site.Branch) -cne $historicalBranch) { throw 'Drill admission/ownership changed' }
        if ((NodeTokens $site.Method) -cne $oracle) { throw 'Drill admission flow/order changed' }
        $tree = [Microsoft.CodeAnalysis.SyntaxNode].GetProperty('SyntaxTree',[Reflection.BindingFlags]'Public,NonPublic,Instance').GetValue($site.Method)
        $comp = $context.AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]]@($tree))
        $model = $comp.GetSemanticModel($tree)
        $rhs = $site.Branch.Condition.Right
        $ct = [Threading.CancellationToken]::None
        $field = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$rhs,$ct).Symbol
        if ($field -isnot [Microsoft.CodeAnalysis.IFieldSymbol] -or
            ![Microsoft.CodeAnalysis.IFieldSymbol].GetProperty('IsConst').GetValue($field) -or
            ![Microsoft.CodeAnalysis.IFieldSymbol].GetProperty('HasConstantValue').GetValue($field)) { throw 'Unresolved Drill profile constant' }
        $alias = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetAliasInfo($model,$rhs.Expression,$ct)
        if (!$alias) { throw 'Drill V is shadowed or not a using alias' }
        $target = [Microsoft.CodeAnalysis.IAliasSymbol].GetProperty('Target').GetValue($alias)
        $owner = $comp.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin+AuthorityValues')
        $eq = [Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default
        if (!$owner -or !$eq.Equals($target,$owner) -or
            !$eq.Equals([Microsoft.CodeAnalysis.ISymbol].GetProperty('ContainingType').GetValue($field),$owner)) { throw 'Wrong Drill V alias target' }
        # Roslyn sometimes returns a symbol even for duplicate declarations. Check
        # uniqueness in the nearest actual scope, not all using statements in the file.
        for ($scope=$site.Method.Parent.Parent; $scope; $scope=$scope.Parent) {
            $decls = @($scope.Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq 'V' })
            if ($decls.Count) { break }
        }
        if (!$scope -or $decls.Count -ne 1) { throw 'Missing or ambiguous scoped Drill V alias' }
        $reach = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::AnalyzeControlFlow($model,$site.Branch,$site.Branch)
        if (!$reach.Succeeded -or !$reach.StartPointIsReachable) { throw 'Unreachable Drill admission' }
        $site
    }
    $site = Assert-DrillAdmission $live
    $b = $site.Branch; $m = $site.Method
    $text = $b.ToString()
    $empty = $m.ToString().Substring(0,$m.Body.SpanStart-$m.SpanStart) + '{ return; }'
    $decoy = $m.ToString().Remove($m.Identifier.SpanStart-$m.SpanStart,$m.Identifier.Span.Length).Insert($m.Identifier.SpanStart-$m.SpanStart,'UnusedAdmission')
    $next = $m.Body.Statements[$m.Body.Statements.IndexOf($b)+1]
    # One source pair, differing only by a file-local #define. A non-Drill use
    # still reaches the real guard, so unconditional CFG reachability alone is insufficient.
    $symbol = 'ETGM_Q3_DRILL_EARLY_RETURN'
    if ($live.Contains($symbol)) { throw 'Q3 control symbol already present' }
    $conditional = "#if $symbol`n            if (V.ActiveProfileDrill == profile) return;`n#endif`n            "
    $withoutDefine = $live.Insert($b.SpanStart,$conditional)
    $null = Assert-DrillAdmission $withoutDefine
    $withDefine = "#define $symbol`n" + $withoutDefine
    # Both new mutants retain the whole active admission method byte-for-byte.
    # Give the decoy the complete const surface; only its Drill value differs.
    $fields = foreach ($f in $values.Members) {
        $id = $f.Declaration.Variables[0].Identifier.Text
        $value = "global::EtgMultiplayer.EtgMultiplayerPlugin.AuthorityValues.$id"
        if ($id -ceq 'ActiveProfileDrill') { $value += ' + 1' }
        "internal const $($f.Declaration.Type) $id = $value;"
    }
    $members = $fields -join [char]10
    $ns = $m.Parent.Parent
    $aliasPos = $ns.OpenBraceToken.Span.End
    $goodAlias = [char]10 + 'using V = global::EtgMultiplayer.EtgMultiplayerPlugin.AuthorityValues;' + [char]10
    $badAlias = [char]10 + 'using V = global::EtgMultiplayer.Q3OtherValues;' + [char]10
    $withDecoy = $live.Insert($ns.CloseBraceToken.SpanStart,[char]10 + "internal static class Q3OtherValues { $members }" + [char]10)
    $null = Assert-DrillAdmission ($withDecoy.Insert($aliasPos,$goodAlias))
    $wrong = $withDecoy.Insert($aliasPos,$badAlias)
    $shadow = $live.Insert($m.Parent.OpenBraceToken.Span.End, [char]10 + "private static class V { $members }" + [char]10)
    $controls = @(
        @{ name='dead-wrapper'; source=$live.Remove($b.SpanStart,$b.Span.Length).Insert($b.SpanStart,'if (false) { '+$text+' }'); reason='Drill is not a direct admission statement' },
        @{ name='uncalled-method'; source=$live.Remove($m.SpanStart,$m.Span.Length).Insert($m.SpanStart,$empty+[char]10+$decoy); reason='Drill is not a direct admission statement' },
        @{ name='early-return'; source=$live.Insert($b.SpanStart,'return; '); reason='Drill admission flow/order changed' },
        @{ name='late-guard'; source=$live.Insert($next.Span.End,[char]10+$text).Remove($b.SpanStart,$b.Span.Length); reason='Drill admission flow/order changed' },
        @{ name='file-define-drill-early-return'; source=$withDefine; reason='Drill admission flow/order changed' },
        @{ name='namespace-wrong-V-alias'; source=$wrong; reason='Wrong Drill V alias target' },
        @{ name='class-V-shadows-alias'; source=$shadow; reason='Drill V is shadowed or not a using alias' }
    )
    foreach ($control in $controls) {
        try { $null = Assert-DrillAdmission $control.source } catch {
            if ($_.Exception.Message -cne $control.reason) { throw }
            Write-Output "Q3_DRILL_MUTATION rejected=$($control.name) reason=$($control.reason)"
            continue
        }
        throw "Drill admission mutant escaped: $($control.name)"
    }
    Write-Output "Q3_DRILL_FILE_DEFINE absent=accepted present=rejected"
    Write-Output "Q3_DRILL_ADMISSION reachable=1 mutationsRejected=$($controls.Count)"
}

# Inverse only the allowed substitutions. This pins all rejection predicates, both
# ownership reads, the early disconnect return and disposal ordering to Wave 1.
for ($i=0;$i -lt 4;$i++) {
    $old = (git --no-optional-locks --no-lazy-fetch show "e1154440:$dir/EtgMultiplayer$($names[$i]).cs") -join [char]10
    if ($LASTEXITCODE) { throw 'baseline' }
    $now = [IO.File]::ReadAllText($paths[$i]).Replace([string][char]13,'')
    if ($names[$i] -ceq 'ActiveEffectAuthority') {
        $rel = [IO.Path]::GetRelativePath($root,$paths[$i]).Replace('\','/')
        $phase2 = (git --no-optional-locks --no-lazy-fetch -C $root show "2d0b72778:$rel") -join [char]10
        if ($LASTEXITCODE) { throw 'Missing pre-W19 authority source' }
        $admissionBase = (git --no-optional-locks --no-lazy-fetch --no-replace-objects -c protocol.allow=never -C $root show --no-ext-diff --no-textconv "484a96cba0d692b3baad109fe11030446872edde:$rel") -join [char]10
        if ($LASTEXITCODE -ne 0 -or !$admissionBase) { throw 'Missing pinned admission witness' }
        Check-W19Authority $phase2 $now $admissionBase
        $now = $phase2
    }
    if ($names[$i] -ceq 'ActiveEffectWorld') {
        # Its pure-leaf move is a distinct wave from the earlier field
        # extraction. Verify every live executable token against the audited
        # move, then retain the original whole pre-move topology audit below.
        $rel = [IO.Path]::GetRelativePath($root,$paths[$i]).Replace('\','/')
        $moved = (git --no-optional-locks --no-lazy-fetch -C $root show "ef9a767a4:$rel") -join [char]10
        if ($LASTEXITCODE) { throw 'Missing audited ActiveEffectWorld move' }
        $liveAst = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($now).GetRoot()
        $moveAst = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($moved).GetRoot()
        $namespace = @($liveAst.Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $_.Name.ToString() -ceq 'EtgMultiplayer'
        })
        $flow = @($namespace | ForEach-Object Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ActiveItemWorldFlow' -and $_.Arity -eq 0
        })
        if ($namespace.Count -ne 1 -or $namespace[0].Members.Count -ne 1 -or $flow.Count -ne 1 -or
            $liveAst.ContainsDiagnostics -or $moveAst.ContainsDiagnostics -or
            (($liveAst.DescendantTokens().Text -join [char]31) -cne ($moveAst.DescendantTokens().Text -join [char]31))) {
            throw 'ActiveItemWorldFlow topology differs from the audited executable move.'
        }
        $now = (git --no-optional-locks --no-lazy-fetch -C $root show "65876ba60:$rel") -join [char]10
        if ($LASTEXITCODE) { throw 'Missing pre-move world partial' }
    }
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
"Q3 PASS files=$($all.Count) externalWrites=0 negatives=9 invoke=3 delta=-1"
