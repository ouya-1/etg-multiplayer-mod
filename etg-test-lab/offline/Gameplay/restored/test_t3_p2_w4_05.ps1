#requires -Version 7.0
# Offline: parse all src, compare the pinned original, compile the real nested owner and views in memory.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath(([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))))
$base='2d0b72778ad749d877617578832593a230d45850'
$names=@('settlementPending','settlementFinalized','settlementVisible','nativeDeathPageOwnsSettlement','finalSettlementPacket')
$back=@('pending','finalized','visible','nativePage','packet')
$dlls='Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll'
foreach($d in $dlls){Add-Type -Path (Join-Path $PSHOME $d)}
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse($s,$path){
    $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([string]$s,$opt,[string]$path)
    foreach($d in $t.GetDiagnostics()){if($d.Severity -eq 'Error'){throw "$path $d"}}
    $t.GetRoot()
}
function Writes($node,$targets){
    foreach($n in $node.DescendantNodes()){
        $kind=$n.Kind().ToString()
        $to=$null
        if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]){$to=$n.Left}
        elseif($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $n.RefOrOutKeyword.Text){$to=$n.Expression}
        elseif($kind -in 'PostIncrementExpression','PostDecrementExpression','PreIncrementExpression','PreDecrementExpression'){$to=$n.Operand}
        if($null -eq $to){continue}
        # Audit the assigned storage, not index expressions or RHS reads.
        while($to -is [Microsoft.CodeAnalysis.CSharp.Syntax.ElementAccessExpressionSyntax] -or $to -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]){$to=$to.Expression}
        if($to -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]){$to=$to.Name}
        if($to -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and $to.Identifier.ValueText -cin $targets){$to.Identifier.ValueText}
    }
}
function Verify($ok,$msg){if(!$ok){throw $msg}}
function Order($body,[string[]]$steps){$pos=0;foreach($s in $steps){$i=$body.IndexOf($s,$pos,[StringComparison]::Ordinal);if($i -lt 0){throw "Missing/out of order: $s"};$pos=$i+$s.Length}}
function FieldNames($type){foreach($m in $type.Members){if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]){foreach($v in $m.Declaration.Variables){$v.Identifier.ValueText}}}}
$paths=@('src/Gameplay/ItemsAndOther/UI/EtgMultiplayerScoreboard.cs','src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerResultExit.cs','src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerSequentialPasts.cs','src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerTerminalCoordination.cs','src/Session/EtgMultiplayerLifecycle.cs')
$before=@(); $old=@{}
foreach($p in $paths){
    $s=git -C $root show "$($base):$p"
    if($LASTEXITCODE -ne 0){throw "Pinned source missing: $p"}
    $old[$p]=Parse ($s -join [char]10) $p
    $before+=@(Writes $old[$p] $names)
}
$counts=@(foreach($name in $names){@($before|Where-Object {$_ -ceq $name}).Count})
Verify (($counts -join '/') -ceq '8/5/10/4/5') "Pinned writes $counts"
$trees=@{}; $fields=0;$writes=0;$files=0
$ownedCalls=@('Pending','Finalized','Visible','NativePage','HasPacket','CopyFinalPacket','AwaitHostPacket','BeginDisplay','CommitFinalRows','RefreshPageVisibility','SelectResultPage','ReleaseNativePage','Hide','TogglePendingPage','CacheFinalPacket','ForgetFinalPacket','BeginNextPast','ResetClientTerminal','ResetDisplayFlags')
$pat=($names -join '|')+'|settlementDisplay|\\[uU]'
foreach($file in Get-ChildItem -LiteralPath (Join-Path $root src) -Force -Recurse -File -Filter '*.cs'){
    if($file.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Source link $file"}
    $p=[IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/')
    $s=[IO.File]::ReadAllText($file.FullName)
    $tree=Parse $s $p; $files++
    if($p -cin $paths){$trees[$p]=$tree}
    if($s -cnotmatch $pat){continue}
    $bad=@(Writes $tree $names); $writes+=$bad.Count
    if($bad.Count){throw "Write/ref/out: $p $bad"}
    foreach($n in $tree.DescendantNodes()){
        if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $n.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'){
            foreach($n2 in FieldNames $n){if($n2 -cin $names){$fields++}}
        }
        if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and $n.Identifier.ValueText -ceq 'settlementDisplay'){
            $m=$n.Parent
            if($p -cnotin $paths -or $m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or $m.Expression -ne $n -or $m.Name.Identifier.ValueText -cnotin $ownedCalls){throw "Owner escaped: $p $m"}
        }
    }
}
Verify ($fields -eq 0 -and $writes -eq 0) 'Legacy fields/writes remain'
$cases=@('settlementPending=true;', '++p.settlementFinalized;', 'F(ref p.settlementVisible);','F(out nativeDeathPageOwnsSettlement);','p.finalSettlementPacket[0] += 1;')
foreach($mut in $cases){$nt=Parse "class N {void F() {$mut}}" 'negative'; Verify (@(Writes $nt $names).Count -eq 1) "Negative $mut"}
$plugin=@($trees[$paths[0]].DescendantNodes()|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})[0]
$orig=@($old[$paths[0]].DescendantNodes()|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})[0]
Verify (@(FieldNames $orig | Where-Object {$_ -cin $names}).Count -eq 5) 'Baseline fields'
$core=@($plugin.Members|Where-Object {$_.Identifier.ValueText -ceq 'SettlementDisplayStateCore'})[0]
Verify ($core.Modifiers.ToString() -ceq 'private sealed' -and ((FieldNames $core) -join '/') -ceq ($back -join '/')) 'Five private core fields'
$coreWrites=@(Writes $core $back)
$nestedCounts=@(foreach($name in $back){@($coreWrites|Where-Object {$_ -ceq $name}).Count})
Verify (($nestedCounts -join '/') -ceq '5/3/5/2/2') "Core writes $nestedCounts"
foreach($m in $core.Members){
    if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]){Verify ($m.Modifiers.ToString() -ceq 'private') 'Storage visibility'}
    if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]){Verify ($m.Type.ToString() -ceq 'bool' -and $m.AccessorList.Accessors.Count -eq 1 -and $m.AccessorList.Accessors[0].Keyword.Text -ceq 'get') "Core getter $m"}
    if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]){Verify (($m.ReturnType.ToString() -ceq 'void' -or ($m.Identifier.Text -ceq 'CopyFinalPacket' -and $m.ReturnType.ToString() -ceq 'byte[]')) -and $m.ParameterList.ToString() -notmatch '\b(ref|out)\b') "Core escape $m"}
}
$owner=@($plugin.Members|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Type.ToString() -ceq 'SettlementDisplayStateCore'})
Verify ($owner.Count -eq 1 -and $owner[0].Modifiers.ToString() -ceq 'private readonly' -and $owner[0].Declaration.Variables[0].Initializer.Value.ToString() -ceq 'new SettlementDisplayStateCore()') 'Owner initialization'
$views=@(foreach($name in $names){$pv=@($plugin.Members|Where-Object {$_.Identifier.ValueText -ceq $name});Verify ($pv.Count -eq 1 -and $pv[0].Modifiers.ToString() -ceq 'private' -and $pv[0].AccessorList.Accessors.Count -eq 1 -and $pv[0].AccessorList.Accessors[0].Keyword.Text -ceq 'get') "View $name"; $pv[0].ToString()})
function Method($tree,$name){$ms=@($tree.DescendantNodes()|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name});Verify ($ms.Count -eq 1) "Method $name";$ms[0].ToString()}
$sc=$trees[$paths[0]]
Order (Method $sc ResetSettlement) @('ResetTerminalCoordination();','ClearSettlementIconCache();','settlementDisplay.ResetDisplayFlags();','settlementDeathRecorded = false;','settlementDisplay.ReleaseNativePage();','settlementPortraits.Clear();','finalReadySendTimer = 0f;','settlementDisplay.ForgetFinalPacket();','settlementStats.Clear();')
Order (Method $sc BeginSettlement) @('if (IsClient || settlementPending || settlementFinalized) return;','settlementDisplay.BeginDisplay();','panelOpen = false;')
Order (Method $sc FreezeSettlement) @('FreezeRoomLedger();','settlementDisplay.CommitFinalRows();','settlementDisplay.RefreshPageVisibility();','RecordLocalSettlementDeath();','BuildSettlementPacket();','settlementDisplay.CacheFinalPacket(frozenPacket);','SettlementChecksum(frozenPacket);','SendSettlementWithEquipment(')
Order (Method $sc HandleSettlement) @('settlementDisplay.CacheFinalPacket(packet);','SendSettlementAck();','ReceiveHostVictoryOutcome();','else ApplyReceivedSettlement();')
Order (Method $sc ApplyReceivedSettlement) @('settlementDisplay.CommitFinalRows();','RequestCoopGameOver();','ApplyClientCoopPastDuelSettlement();','HandoffPersonalPause();','settlementDisplay.RefreshPageVisibility();','RecordLocalSettlementDeath();')
Order (Method $trees[$paths[3]] ResetTerminalCoordination) @('terminalSettlementPhase = 0;','if (IsClient)','settlementDisplay.ResetClientTerminal();')
Order (Method $trees[$paths[4]] HandleCoopLife) @('terminalSettlementPhase == 1','!settlementDisplay.HasPacket','settlementDisplay.BeginDisplay();','panelOpen = false;')
foreach($name in 'BuildSettlementPacket','SettlementChecksum','SendSettlementAck','HandleSettlementAck'){Verify ((Method $sc $name).Replace([string][char]13,'') -ceq (Method $old[$paths[0]] $name).Replace([string][char]13,'')) "Wire changed: $name"}
$h=@"
public class SettlementHarness05 {
$($core.ToString())
$($owner[0].ToString())
$($views -join [char]10)
private static int checks;
private static void A(bool ok,string detail){checks++; if(!ok) throw new System.Exception(detail);}
private bool Empty(){return !settlementPending && !settlementFinalized && !settlementVisible && !nativeDeathPageOwnsSettlement && finalSettlementPacket==null;}
public static int Run() {
  var a=new SettlementHarness05(); var b=new SettlementHarness05(); var c=a.settlementDisplay;
  A(a.Empty() && b.Empty(),"defaults");
  c.BeginDisplay(); A(a.settlementPending && a.settlementVisible && !a.settlementFinalized && !c.HasPacket,"pending");
  c.TogglePendingPage(); A(!a.settlementVisible,"hide pending"); c.TogglePendingPage(); A(a.settlementVisible,"show pending");
  c.SelectResultPage(false); A(a.nativeDeathPageOwnsSettlement && !a.settlementVisible,"native takeover");
  c.BeginDisplay(); c.TogglePendingPage(); A(!a.settlementVisible,"native remains exclusive");
  c.CommitFinalRows(); c.RefreshPageVisibility(); A(!a.settlementPending && a.settlementFinalized && !a.settlementVisible && !c.HasPacket,"freeze before host packet");
  byte[] src={7,42}; c.CacheFinalPacket(src); src[0]=9; byte[] outgoing=a.finalSettlementPacket; outgoing[1]=0;
  A(a.finalSettlementPacket[0]==7 && a.finalSettlementPacket[1]==42 && !object.ReferenceEquals(outgoing,a.finalSettlementPacket),"wire ownership");
  A(b.Empty(),"separate owner");
  c.ReleaseNativePage(); A(!a.nativeDeathPageOwnsSettlement && !a.settlementVisible,"deferred visibility"); c.RefreshPageVisibility(); c.TogglePendingPage(); A(a.settlementVisible,"final toggle");
  c.BeginNextPast(); A(!a.settlementPending && !a.settlementFinalized && a.settlementVisible && c.HasPacket,"past resets phase only");
  c.Hide(); c.AwaitHostPacket(); A(a.settlementPending && !a.settlementVisible,"await does not show");
  c.CacheFinalPacket(new byte[]{8}); A(a.settlementPending && !a.settlementFinalized && a.finalSettlementPacket[0]==8,"received but not yet applied");
  c.CommitFinalRows(); A(a.settlementFinalized && !a.settlementPending && !a.settlementVisible,"received callback window");
  c.SelectResultPage(true); c.RefreshPageVisibility(); A(a.settlementVisible && !a.nativeDeathPageOwnsSettlement,"applied custom");
  c.SelectResultPage(false); c.ResetClientTerminal(); A(!a.settlementPending && !a.settlementFinalized && a.nativeDeathPageOwnsSettlement && !c.HasPacket,"client terminal retains owner");
  c.AwaitHostPacket(); c.CacheFinalPacket(new byte[]{10}); c.ResetDisplayFlags(); A(!a.settlementPending && !a.settlementFinalized && !a.settlementVisible && a.nativeDeathPageOwnsSettlement && c.HasPacket,"reset staged");
  c.ReleaseNativePage(); A(c.HasPacket,"packet cleared last"); c.ForgetFinalPacket(); A(a.Empty() && b.Empty(),"full reset");
  return checks;
}
}
"@
Add-Type -TypeDefinition $h -Language CSharp -CompilerOptions '/langversion:5'
$checks=[SettlementHarness05]::Run()
"PASS T3-P2-W4-05: src=$files C#5; plugin target fields=5->0 plus 1 readonly owner; writes=32->0 external; core writes=17; ref/out=0; getter-only=5; negatives=$($cases.Count); runtime=$checks; reset/freeze/receipt order and wire verified."
