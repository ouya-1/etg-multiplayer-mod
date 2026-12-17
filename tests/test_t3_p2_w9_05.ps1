#requires -Version 7.0
# W9-05: project the actual Core and its state wrappers. No build or disk artifacts.
$ErrorActionPreference='Stop'
foreach ($lib in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME ($lib+'.dll')))
}
$parse=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$root=Join-Path (Split-Path -Parent $PSScriptRoot) src
$state='Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffectsState.cs'
$feedback='Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffectFeedback.cs'
$reconnect='Session/EtgMultiplayerReconnect.cs'
$raw='damageCreditPendingWorld'; $owner='pendingDamageCreditWorld'; $core='ActiveEffectDamageCreditWorldCore'
$tracked=@($raw,$owner,$core,'BufferRecoveryDamageCredit','ClaimRecoveryDamageCredit','damageCreditPending','BufferLatest','ClaimReplay')
$projection=@{}; $sites=[Collections.Generic.List[string]]::new()
function Need($ok,[string]$message){if(!$ok){throw $message}}
function Tokens($node){($node.DescendantTokens() | ForEach-Object Text) -join ''}
function Audit([string]$path,[string]$s){
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$parse)
    $errors=@($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    Need ($errors.Count -eq 0) "C#5 syntax $path $($errors -join '; ')"
    if($s -cnotmatch 'damageCreditPending|pendingDamageCreditWorld|ActiveEffectDamageCreditWorldCore|RecoveryDamageCredit|\\[uU]'){return}
    $ast=$tree.GetRoot()
    foreach($tr in $ast.DescendantTrivia()){
        if($tr.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::DisabledTextTrivia){
            Need ($tr.ToString() -cnotmatch '\bdamageCreditPendingWorld\b|\bpendingDamageCreditWorld\b|\\[uU]') "disabled unchecked site $path"
        }
    }
    foreach($tok in $ast.DescendantTokens()){
        $id=$tok.ValueText; if($tok.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken -or $tracked -cnotcontains $id){continue}
        $n=$tok.Parent
        $type=($n.AncestorsAndSelf() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]} | Select-Object -First 1).Identifier.ValueText
        if($id -ceq $raw){Need ($path -ceq $state -and $type -ceq $core) "outside raw marker access $path $($tok.GetLocation())";continue}
        if($path -ceq $state -and $type -ceq $core){
            if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]){
                Need (!$projection.ContainsKey('core')) 'duplicate Core'; $projection.core=$n.ToString()
                Need (($n.Modifiers.Text -join ' ') -ceq 'private sealed' -and $n.Members.Count -eq 3 -and (Tokens $n.Members[0]) -ceq 'privateintdamageCreditPendingWorld=-1;') 'private scalar Core layout/default'
            }
            continue
        }
        if($id -cin @($owner,$core,'damageCreditPending') -and $path -ceq $state){
            $f=$n.AncestorsAndSelf() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]} | Select-Object -First 1
            if($null -ne $f){
                $key=if($id -ceq 'damageCreditPending'){'buffer'}else{'owner'}
                $want=if($key -eq 'buffer'){'internalreadonlybyte[]damageCreditPending=newbyte[EtgMultiplayerPlugin.ActiveItemUseDatagramSize];'}else{'privatereadonlyActiveEffectDamageCreditWorldCorependingDamageCreditWorld=newActiveEffectDamageCreditWorldCore();'}
                Need ((Tokens $f) -ceq $want) 'owner/buffer field escape'; $projection[$key]=$f.ToString(); continue
            }
        }
        $m=$n.AncestorsAndSelf() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]} | Select-Object -First 1
        $method=$m.Identifier.ValueText
        if($path -ceq $state -and $method -cin @('BufferRecoveryDamageCredit','ClaimRecoveryDamageCredit')){
            $want=if($method -ceq 'BufferRecoveryDamageCredit'){'internalvoidBufferRecoveryDamageCredit(byte[]packet,bytegeneration,floattotal){pendingDamageCreditWorld.BufferLatest(activeItemAnswerGeneration,packet,generation,total,damageCreditPending);}'}else{'internalboolClaimRecoveryDamageCredit(){returnpendingDamageCreditWorld.ClaimReplay(activeItemAnswerGeneration);}'}
            Need ((Tokens $m) -ceq $want) "world-only command $method"
            $projection[$method]=$m.ToString(); continue
        }
        if($path -ceq $feedback -and $method -ceq 'HandleDamageCredit' -and $id -ceq 'BufferRecoveryDamageCredit'){
            Need ((Tokens $m).Contains('if(clientRecoveryRequired&&!clientRecoveryApplied){activeEffectsState.BufferRecoveryDamageCredit(packet,generation,total);return;}')) 'wait gate/order'
            $sites.Add('wait');continue
        }
        if($path -ceq $reconnect -and $method -ceq 'TickClientRecovery' -and $id -cin @('ClaimRecoveryDamageCredit','damageCreditPending')){
            Need ((Tokens $m).Contains('RestoreClientJournal(pendingClientJournal);RequireRecovery(ClientJournalRestoreCommitted(pendingClientJournal),"Client recovery completion no longer belongs to this owner.");ResetRatMazeRecoveryBaseline();clientRecoveryProgress.AcceptJournalRestore();if(activeEffectsState.ClaimRecoveryDamageCredit())HandleDamageCredit(activeEffectsState.damageCreditPending);clientRecoveryRestores++;')) 'journal commit/claim/replay order'
            $sites.Add($id);continue
        }
        throw "unowned access $path/$method/$id"
    }
}
$files=@(Get-ChildItem $root -Recurse -File -Force -Filter '*.cs')
foreach($f in $files){Audit ([IO.Path]::GetRelativePath($root,$f.FullName).Replace('\','/')) ([IO.File]::ReadAllText($f.FullName))}
Need ($projection.Count -eq 5 -and ($sites | Sort-Object) -join ',' -ceq 'ClaimRecoveryDamageCredit,damageCreditPending,wait') 'projection/site inventory'
$neg=0
foreach($bad in 'p.damageCreditPendingWorld=7;','F(ref p.damageCreditPendingWorld);','F(out p.damageCreditPendingWorld);','p.\u0064amageCreditPendingWorld++;'){
    try {Audit 'injected.cs' ("class Mutant{void M(){"+$bad+"}}")}catch{if($_.Exception.Message -notlike '*outside raw marker*'){throw};$neg++}
}
Need ($neg -eq 4) 'missed negative write/ref/out/escaped control'
$constantFile=Join-Path $root 'Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffects.cs'
$constantAst=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($constantFile),$parse).GetRoot()
$actualConstant=@($constantAst.DescendantNodes()|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'ActiveItemUseDatagramSize'})
Need ($actualConstant.Count -eq 1) 'packet size projection'
$model='using System;public class EtgMultiplayerPlugin{'+$actualConstant[0].ToString()+'}public class W905Projection{'+$projection.core+$projection.owner+$projection.buffer+$projection.BufferRecoveryDamageCredit+$projection.ClaimRecoveryDamageCredit+@'
int activeItemAnswerGeneration;
static int checks;
static void Ok(bool c,string why){if(!c)throw new Exception(why);checks++;}
static byte[] Packet(byte ledger,float total,byte tag){byte[] p=new byte[EtgMultiplayerPlugin.ActiveItemUseDatagramSize+1];p[5]=ledger;Array.Copy(BitConverter.GetBytes(total),0,p,12,4);p[p.Length-2]=tag;return p;}
void Offer(byte[] p){BufferRecoveryDamageCredit(p,p[5],BitConverter.ToSingle(p,12));}
bool Has(byte tag){return damageCreditPending[damageCreditPending.Length-1]==tag;}
public static int Verify(){
 var a=new W905Projection();var b=new W905Projection();Ok(!a.ClaimRecoveryDamageCredit()&&!b.ClaimRecoveryDamageCredit(),"empty");
 var p=Packet(254,5f,1);a.Offer(p);p[p.Length-2]=99;Ok(a.Has(1)&&!b.ClaimRecoveryDamageCredit()&&!Object.ReferenceEquals(a.damageCreditPending,b.damageCreditPending),"copied/isolated");
 a.Offer(Packet(254,5f,2));a.Offer(Packet(254,4f,3));Ok(a.Has(1),"duplicate/lower");
 a.Offer(Packet(254,6f,4));Ok(a.Has(4),"higher");
 a.Offer(Packet(1,1f,5));Ok(a.Has(5),"new ledger wrap");
 a.Offer(Packet(254,100f,6));a.Offer(Packet(129,101f,7));Ok(a.Has(5),"old and half-range");
 a.activeItemAnswerGeneration++;Ok(!a.ClaimRecoveryDamageCredit(),"world mismatch");
 try{a.BufferRecoveryDamageCredit(new byte[1],2,10);throw new Exception("copy succeeded");}catch(ArgumentException){}
 Ok(!a.ClaimRecoveryDamageCredit(),"copy failure did not publish");
 a.Offer(Packet(250,0f,8));Ok(a.Has(8),"new world ignores old cut");
 int calls=0;Action replay=null;replay=delegate{if(a.ClaimRecoveryDamageCredit()){calls++;replay();throw new ApplicationException();}};
 try{replay();}catch(ApplicationException){} replay();Ok(calls==1&&!a.ClaimRecoveryDamageCredit(),"consumed before reentry/throw");
 b.Offer(Packet(3,2f,9));Ok(b.ClaimRecoveryDamageCredit()&&!b.ClaimRecoveryDamageCredit()&&a.Has(8),"two independent worlds");
 return checks;}
}
'@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5'
$n=[W905Projection]::Verify()
"PASS W9-05: $($files.Count) src parsed with Roslyn C#5; private fields=1; external raw reads/writes/ref/out=0; 2 command sites; $neg negative controls; $n runtime groups; commit/claim/replay order verified."
