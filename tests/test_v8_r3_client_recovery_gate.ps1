#requires -Version 7.0
param([switch]$ProjectionOnly)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$source=Get-Content -Raw (Join-Path $root 'src/Session/EtgMultiplayerClientRecoveryGateCore.cs')
$core=$source.Substring($source.IndexOf('private sealed class ClientRecoveryGateCore'))
$core=$core.Substring(0,$core.LastIndexOf('    }'))
if ($ProjectionOnly) {return $core}
$names='clientRecoveryRequired|pendingClientJournal|clientRecoveryHandshake'
$paths=Get-ChildItem (Join-Path $root src) -File -Filter '*.cs' -Recurse
$external=Select-String -LiteralPath $paths.FullName -CaseSensitive -Pattern "\b($names)\s*=(?!=)|\b(ref|out)\s+($names)\b"
if ($external) {throw ($external|Out-String)}
if ([regex]::Matches($core,'private readonly ClientRecoveryGateCore clientRecoveryGate = new ClientRecoveryGateCore\(\);').Count -ne 1 -or
    [regex]::Matches($core,"\b($names) \{ get \{ return clientRecoveryGate\.").Count -ne 3 -or $core -match '\bset\s*\{') {throw 'owner/getters'}
$sites=Select-String -LiteralPath $paths.FullName -Pattern 'clientRecoveryGate\.\w+\(' -CaseSensitive
# Two of the original release sites now pass the same gate command to Retire.
$bound=Select-String -LiteralPath $paths.FullName -CaseSensitive -Pattern 'clientRecoveryProgress\.Retire\(clientRecoveryGate\.ClearRequirement\);'
$progress=(Get-Content -Raw (Join-Path $root 'src/Session/EtgMultiplayerClientRecoveryProgressCore.cs')) -creplace '(?m)//.*$',''
if ($progress -cnotmatch 'void Retire\(System.Action retireGateAndPreparation\)\s*\{\s*clientRecoveryApplied = recoverySelectingCharacter = false;\s*retireGateAndPreparation\(\);\s*clientRecoveryCompletedEpoch = 0;' -or
    [regex]::Matches($progress,'\bretireGateAndPreparation\(\);').Count -ne 1) {throw 'Retire must invoke its gate command exactly once before clearing completion'}
if($bound.Count -ne 2 -or $sites.Count + $bound.Count -ne 24 -or @(($sites.Path + $bound.Path)|Sort-Object -Unique).Count -ne 7){throw "gate sites: $($sites.Count) direct + $($bound.Count) bound"}
$code="public class RecoveryGateTests { $core" + @"
    class ClientRecoveryJournal {}
    class ClientRecoveryHandshake {}
    static void Check(bool ok,string label){ if(!ok)throw new System.Exception(label); }
    public static void Run(){
        var a=new RecoveryGateTests(); var b=new RecoveryGateTests();
        var g=a.clientRecoveryGate; var j=new ClientRecoveryJournal();
        var old=new ClientRecoveryHandshake(); var fresh=new ClientRecoveryHandshake();
        g.StageJournal(j);
        Check(!a.clientRecoveryRequired && a.pendingClientJournal==j,"staging is not admission");
        g.RequireJournalRecovery(); g.BindValidatedHandshake(old);
        Check(!b.clientRecoveryRequired && b.pendingClientJournal==null && b.clientRecoveryHandshake==null,"instance isolation");
        g.InvalidateHandshake();
        Check(g.Journal==j && g.Required && !g.TryConsumePublishedHandshake(old) && !g.TryConsumePublishedHandshake(null),"timeout");
        g.BindValidatedHandshake(fresh);
        Check(!g.TryConsumePublishedHandshake(old) && !g.TryConsumePublishedHandshake(null) && g.Handshake==fresh && g.Journal==j,"stale ACK");
        g.ClearRequirement();
        Check(!g.Required && g.Journal==j && g.Handshake==fresh,"publication order");
        Check(g.TryConsumePublishedHandshake(fresh) && g.Journal==null && g.Handshake==null,"publication");
        Check(!g.TryConsumePublishedHandshake(fresh),"duplicate ACK");
        g.RequireJournalRecovery(); g.StageJournal(j); g.BindValidatedHandshake(old); g.DiscardJournal();
        Check(g.Required && g.Journal==null && g.Handshake==old,"discard");
        g.StageJournal(j); g.YieldToHostResume();
        Check(!g.Required && g.Journal==null && g.Handshake==old,"host resume");
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[RecoveryGateTests]::Run()
'PASS R3 actual C#5 gate: 9 checks, 7 files, 24 commands, 0 external writes'
