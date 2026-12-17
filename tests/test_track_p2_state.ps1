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
if($HarnessOnly){ return }
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
. (Join-Path $PSScriptRoot 'test_track_h2_session_audio_goop.ps1')
$byLeaf=Get-H2UnitIndex (Join-Path $root 'src')
# Paths at ac2ac214 only; current files are keyed by leaf.
$s=@('src/Gameplay/ItemsAndOther/EtgMultiplayerOutlines.cs','src/Gameplay/ItemsAndOther/EtgMultiplayerPlayerItemPoof.cs','src/Gameplay/ItemsAndOther/EtgMultiplayerPlayerBurnBurst.cs','src/Gameplay/ItemsAndOther/EtgMultiplayerPlayerCigarette.cs','src/Presentation/EtgMultiplayerModReplicaPlayback.cs','src/World/EtgMultiplayerEnvActionSendSynergies.cs')
$n=@('outlineUnavailable outlineEeveeSkipped outlineCpuCount outlineCpuCursor outlineFrames outlineColdFrames','playerItemPoofReplayed playerItemPoofRejected playerItemPoofOwnSlot playerItemPoofReplayFailures playerItemPoofDuplicate','playerBurnBurstReplayed playerBurnBurstOwnSlot playerBurnBurstReplayFailures playerBurnBurstDuplicate','cigaretteInstance cigaretteSequence cigaretteNextSample cigaretteSampling','replicaShadowsRestored replicaShadowHeightMatched enemyBodyFrameInvalid replicaVisOn replicaVisOff replicaRendererOff replicaNoGeometry replicaAlphaZero enemyBodyDiagAt enemyChildAnimQueued enemyChildAnimPendingTimer enemyChildAnimLogLines','clientPassiveGooperLastSentAt clientWingsGoopLastSentAt clientJetpackIgniteLastSentAt clientDodgeRollSynergyGoopLastSentAt clientGooperSynergyGoopLastSentAt');$b=@('outlinesDisplayState','playerItemPoofDisplayState','playerBurnBurstDisplayState','playerCigaretteTailState','replicaTimingState','synergySendCadence');
$before=10,12,6,8,35,5
$after=4,7,2,4,24,1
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
        $m.ToString().Replace("$box.",'')
    }
}
foreach($i in 0..5){
    $path=$s[$i]; $box=$b[$i];$type=$box.Substring(0,1).ToUpper()+$box.Substring(1)
    $base=git -C $root show "ac2ac214:$path"
    if($LASTEXITCODE){throw $path}
    $old=Plugin ($base -join [char]10)
    $current=$byLeaf.get_Item([IO.Path]::GetFileName($path))
    $new=Plugin ([IO.File]::ReadAllText($current).Replace([string][char]13,''))
    $orig=@(Fields $old);$direct=@(Fields $new)
    $holder=$new.Members|Where-Object {$_.Identifier.Text -ceq $type}
    $ref=$direct|Where-Object {$_.Identifier.Text -ceq $box}
    if($orig.Count -ne $before[$i] -or $direct.Count -ne $after[$i] -or $holder.Modifiers.ToString() -cne 'private sealed' -or
        $ref.Parent.Parent.ToString() -cne "private readonly $type $box = new $type();"){throw "owner $path"}
    $nested=@(Fields $holder)
    foreach($v in $orig){
        $key=$v.Identifier.Text
        $moved=$key -cin $n[$i].Split(' ')
        $list=if($moved){$nested}else{$direct}
        $hit=@($list|Where-Object {$_.Identifier.Text -ceq $key})
        if($hit.Count -ne 1 -or $hit[0].ToString() -cne $v.ToString() -or $v.Parent.Type.ToString() -cne $hit[0].Parent.Type.ToString()){throw $key}
        if($moved -and $v.Parent.Type.ToString() -notin 'int','long','bool','uint','float'){throw $key}
    }
    if(((Behavior $old) -join '|') -cne ((Behavior $new) -join '|')){throw "reset or method drift $path"}
    "$path $($orig.Count) -> $($direct.Count)"
}
'PASS P2 76 -> 42 (-34), C#5; private per-instance construction, defaults and reset parity'
