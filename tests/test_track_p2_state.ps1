#requires -Version 7
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
param([switch]$HarnessOnly)
function Invoke-P2Fixture($source,[string[]]$files,[string]$entry,[switch]$WarningsAreErrors) {
    $parse=[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
    $trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(
        [CSharpSyntaxTree]::ParseText($source,$parse)
        foreach($file in $files){[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file),$parse,$file)}
    )
    $refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
        foreach($file in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)|Sort-Object -Unique)){
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file)
        }
    )
    $options=[CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithMainTypeName($entry)
    if($WarningsAreErrors){$options=$options.WithGeneralDiagnosticOption([Microsoft.CodeAnalysis.ReportDiagnostic]::Error)}
    $job=[CSharpCompilation]::Create('P2Fixture_'+[Guid]::NewGuid().ToString('N'),$trees,$refs,$options)
    $stream=[IO.MemoryStream]::new()
    try {
        $emit=$job.Emit($stream)
        if(!$emit.Success){throw (($emit.Diagnostics|Where-Object Severity -eq Error) -join [Environment]::NewLine)}
        $result=[Reflection.Assembly]::Load($stream.ToArray()).EntryPoint.Invoke($null,$null)
        if($null -ne $result -and $result -ne 0){throw "$entry exited $result"}
    } finally {$stream.Dispose()}
}
# Historical track tests freeze whole members. Normalize only the explicitly listed
# caller edits, after checking their real Core bodies. Never compile this comparison
# text as the test subject. Each live edit must occur exactly once in its partial.
function ConvertFrom-TrackCallerMoves([string]$Source,[string]$Moves) {
    $lf=[string][char]10
    $s=$Source.Replace([string][char]13,'')
    foreach($move in ($Moves.Replace([string][char]13,'') -csplit '(?m)^@@\n')) {
        $lines=$move.TrimEnd([char]10).Split([char]10) -creplace '^=$',' '
        $actual=$lf+(@($lines | Where-Object { $_[0] -in '+',' ' } | ForEach-Object { $_.Substring(1) }) -join $lf)+$lf
        $prior=$lf+(@($lines | Where-Object { $_[0] -in '-',' ' } | ForEach-Object { $_.Substring(1) }) -join $lf)+$lf
        $at=$s.IndexOf($actual,[StringComparison]::Ordinal)
        if ($at -lt 0 -or $at -ne $s.LastIndexOf($actual,[StringComparison]::Ordinal)) {throw "Missing/ambiguous Phase 2 caller: $($actual.Trim())"}
        $s=$s.Remove($at,$actual.Length).Insert($at,$prior)
    }
    $s
}
function Assert-TrackCoreBodies($index,[string]$type,[hashtable]$bodies) {
    foreach($name in $bodies.Keys) {
        $m=Get-TestMember -Index $index -TypeName $type -Kind Method -Name $name
        if (($m.Node.Body.DescendantTokens().Text -join '') -cne ('{'+($bodies[$name] -replace '\s','')+'}')) {throw "$type.$name changed its delegated operation"}
    }
}
if($HarnessOnly){ return }
. (Join-Path $PSScriptRoot 'test_t3_p3_w7_09.ps1') -ProjectionOnly

$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
. (Join-Path $PSScriptRoot 'test_track_h2_session_audio_goop.ps1')
$byLeaf=Get-H2UnitIndex (Join-Path $root 'src')
# Paths at ac2ac214 only; current files are keyed by leaf.
$s=@('src/Gameplay/ItemsAndOther/EtgMultiplayerOutlines.cs','src/Gameplay/ItemsAndOther/EtgMultiplayerPlayerItemPoof.cs','src/Gameplay/ItemsAndOther/EtgMultiplayerPlayerBurnBurst.cs','src/Gameplay/ItemsAndOther/EtgMultiplayerPlayerCigarette.cs','src/Presentation/EtgMultiplayerModReplicaPlayback.cs','src/World/EtgMultiplayerEnvActionSendSynergies.cs')
$n=@('outlineUnavailable outlineEeveeSkipped outlineCpuCount outlineCpuCursor outlineFrames outlineColdFrames','playerItemPoofReplayed playerItemPoofRejected playerItemPoofOwnSlot playerItemPoofReplayFailures playerItemPoofDuplicate','playerBurnBurstReplayed playerBurnBurstOwnSlot playerBurnBurstReplayFailures playerBurnBurstDuplicate','cigaretteInstance cigaretteSequence cigaretteNextSample cigaretteSampling','replicaShadowsRestored replicaShadowHeightMatched enemyBodyFrameInvalid replicaVisOn replicaVisOff replicaRendererOff replicaNoGeometry replicaAlphaZero enemyBodyDiagAt enemyChildAnimQueued enemyChildAnimPendingTimer enemyChildAnimLogLines','clientPassiveGooperLastSentAt clientWingsGoopLastSentAt clientJetpackIgniteLastSentAt clientDodgeRollSynergyGoopLastSentAt clientGooperSynergyGoopLastSentAt');$b=@('outlinesDisplayState','playerItemPoofDisplayState','playerBurnBurstDisplayState','playerCigaretteTailState','replicaTimingState','synergySendCadence');
$before=10,12,6,8,35,5
$after=4,6,2,4,24,1
function Fields($node){
    foreach($f in $node.Members){
        if($f -is [FieldDeclarationSyntax] -and $f.Modifiers.ToString() -notmatch 'static|const'){
            foreach($v in $f.Declaration.Variables){ $v }
        }
    }
}
function Plugin($src){
    $tree=[CSharpSyntaxTree]::ParseText($src,[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5))
    if(@($tree.GetDiagnostics()|Where-Object Severity -eq Error).Count){throw "C#5 $path"}
    $tree.GetRoot().Members.Members|Where-Object {$_.Identifier.Text -ceq 'EtgMultiplayerPlugin'}
}
function Behavior($node){
    foreach($m in $node.Members){
        if($m -is [ClassDeclarationSyntax] -and $m.Identifier.Text -ceq $type){continue}
        if($m -is [FieldDeclarationSyntax] -and $m.Modifiers.ToString() -notmatch 'static|const'){continue}
        $surface=$m.ToString().Replace("$box.",'')
        if ($i -eq 0) { $surface=$surface.Replace('playerOutlineColdFrameMarker.Mark();','outlineCreatedThisFrame = true;') }
        if ($i -eq 1) {
            if ($m.Identifier.ValueText -cin 'ItemPoofCaptureCounterCore','PlayerItemPoofDisconnectedCountCore','DiscardDisconnectedPlayerItemPoofs') {continue} # exact members checked below
            $surface=$surface.Replace('internal object ResetKey;', 'internal GunSoulResetWire.Frame Reset;')
            $surface=$surface.Replace('gunSoulResetOwnership.MatchesPoofResetKey(held.ResetKey)','gunSoulReset != null && ReferenceEquals(gunSoulReset.frame, held.Reset)')
            $surface=$surface.Replace('ResetKey = gunSoulResetOwnership.CapturePoofResetKey()', 'Reset = gunSoulReset.frame')
            $surface=$surface.Replace('itemPoofCaptureCounter.AllocateSequence()', '++playerItemPoofNextSeq').Replace('itemPoofCaptureCounter.RecordEnqueued();','playerItemPoofCaptured++;')
            $surface=$surface.Replace('DiscardDisconnectedPlayerItemPoofs();',"playerItemPoofSendNotConnected += playerItemPoofQueue.Count;`n                playerItemPoofQueue.Clear();")
            foreach ($arg in 'held.Packet[5]','count','records.Length') { $surface=$surface.Replace("playerItemPoofDisconnects.RecordDisconnected($arg);","playerItemPoofSendNotConnected += $arg;") }
        }
        $surface
    }
}
foreach($i in 0..5){
    $path=$s[$i]; $box=$b[$i];$type=$box.Substring(0,1).ToUpper()+$box.Substring(1)
    $base=git -C $root show "ac2ac214:$path"
    if($LASTEXITCODE){throw $path}
    $old=Plugin ($base -join [char]10)
    $current=$byLeaf.get_Item([IO.Path]::GetFileName($path))
    $live=[IO.File]::ReadAllText($current).Replace([string][char]13,'')
    if ($i -eq 0) { $live=Get-W709PriorOutlines $live }
    $new=Plugin $live
    $orig=@(Fields $old);$direct=@(Fields $new)
    $holder=$new.Members|Where-Object {$_.Identifier.Text -ceq $type}
    $ref=$direct|Where-Object {$_.Identifier.Text -ceq $box}
    if($orig.Count -ne $before[$i] -or $direct.Count -ne $after[$i] -or $holder.Modifiers.ToString() -cne 'private sealed' -or
        $ref.Parent.Parent.ToString() -cne "private readonly $type $box = new $type();"){throw "owner $path"}
    $nested=@(Fields $holder)
    $counters=@()
    if ($i -eq 0) {
        $p=Plugin ([IO.File]::ReadAllText($byLeaf.get_Item('EtgMultiplayerPlayerPresentation.cs')))
        $mark=$p.Members | Where-Object { $_.Identifier.ValueText -ceq 'PlayerOutlineColdFrameMarkerCore' }
        if (($mark.DescendantTokens().Text -join '') -cne 'privatesealedclassPlayerOutlineColdFrameMarkerCore{privatebooloutlineCreatedThisFrame;internalboolIsMarked{get{returnoutlineCreatedThisFrame;}}internalvoidMark(){outlineCreatedThisFrame=true;}internalvoidClear(){outlineCreatedThisFrame=false;}}') {throw 'Outline marker lifetime'}
    }
    if ($i -eq 1) {
        $extra=@{
            ItemPoofCaptureCounterCore = 'privatesealedclassItemPoofCaptureCounterCore{privateuintplayerItemPoofNextSeq;privatelongplayerItemPoofCaptured;internaluintAllocateSequence(){return++playerItemPoofNextSeq;}internalvoidRecordEnqueued(){playerItemPoofCaptured++;}}'
            PlayerItemPoofDisconnectedCountCore = 'privatesealedclassPlayerItemPoofDisconnectedCountCore{privatelongplayerItemPoofSendNotConnected;internalvoidRecordDisconnected(intrecordCount){playerItemPoofSendNotConnected+=recordCount;}}'
            DiscardDisconnectedPlayerItemPoofs = 'privatevoidDiscardDisconnectedPlayerItemPoofs(){playerItemPoofDisconnects.RecordDisconnected(playerItemPoofQueue.Count);playerItemPoofQueue.Clear();}'
        }
        foreach ($name in $extra.Keys) {
            $member=$new.Members | Where-Object { $_.Identifier.ValueText -ceq $name }
            if (($member.DescendantTokens().Text -join '') -cne $extra[$name]) {throw "Poof counter contract: $name"}
            if ($member -is [ClassDeclarationSyntax]) {$counters+=@(Fields $member)}
        }
        foreach ($pair in @(@('itemPoofCaptureCounter','ItemPoofCaptureCounterCore'),@('playerItemPoofDisconnects','PlayerItemPoofDisconnectedCountCore'))) {
            $field=$direct|Where-Object { $_.Identifier.ValueText -ceq $pair[0] }
            if (($field.Parent.Parent.DescendantTokens().Text -join '') -cne "privatereadonly$($pair[1])$($pair[0])=new$($pair[1])();") {throw "Poof counter allocation: $pair"}
        }
        # The old held-frame reference is now an opaque per-frame key, not a sequence or a value comparison.
        $p=Plugin ([IO.File]::ReadAllText($byLeaf.get_Item('EtgMultiplayerGunSoulResetOwnershipCore.cs')))
        $ownership=$p.Members | Where-Object { $_.Identifier.ValueText -ceq 'GunSoulResetOwnershipCore' }
        $plan=$ownership.Members | Where-Object { $_.Identifier.ValueText -ceq 'GunSoulResetPlan' }
        foreach ($pair in @(@($ownership,'CapturePoofResetKey','returngunSoulReset==null?null:gunSoulReset.CapturePoofResetKey();'),
                @($ownership,'MatchesPoofResetKey','returngunSoulReset!=null&&gunSoulReset.MatchesPoofResetKey(key);'),
                @($plan,'CapturePoofResetKey','returnpoofKey??(poofKey=newobject());'),@($plan,'MatchesPoofResetKey','returnkey!=null&&ReferenceEquals(poofKey,key);'))) {
            $m=$pair[0].Members | Where-Object { $_.Identifier.ValueText -ceq $pair[1] }
            if (($m.Body.Statements.DescendantTokens().Text -join '') -cne $pair[2]) {throw "Held poof identity $($pair[1])"}
        }
        $view=$plan.Members | Where-Object { $_.Identifier.ValueText -ceq 'frame' -and !$_.ExplicitInterfaceSpecifier }
        if (($view.AccessorList.DescendantTokens().Text -join '') -cne '{get{returnliveFrame;}set{if(!ReferenceEquals(liveFrame,value))poofKey=null;liveFrame=value;}}') {throw 'Poof key must follow frame replacement'}
    }
    foreach($v in $orig){
        $key=$v.Identifier.Text
        $moved=$key -cin $n[$i].Split(' ')
        $list=if($moved){$nested}elseif($i -eq 1 -and $key -cin 'playerItemPoofNextSeq','playerItemPoofCaptured','playerItemPoofSendNotConnected'){$counters}else{$direct}
        $hit=@($list|Where-Object {$_.Identifier.Text -ceq $key})
        if($hit.Count -ne 1 -or $hit[0].ToString() -cne $v.ToString() -or $v.Parent.Type.ToString() -cne $hit[0].Parent.Type.ToString()){throw $key}
        if($moved -and $v.Parent.Type.ToString() -notin 'int','long','bool','uint','float'){throw $key}
    }
    if(((Behavior $old) -join '|') -cne ((Behavior $new) -join '|')){throw "reset or method drift $path"}
    "$path $($orig.Count) -> $($direct.Count)"
}
'PASS P2 76 -> 41 (P2 -34, poof counters -1), C#5; private per-instance construction, defaults and reset parity'
