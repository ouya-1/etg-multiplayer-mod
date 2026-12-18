#requires -Version 7.0
$ErrorActionPreference='Stop'
$root=(Join-Path $PSScriptRoot '../../..')
$leaf=[IO.File]::ReadAllText((Join-Path $root 'src/Session/EtgMultiplayerClientRecoveryGateCore.cs'))
$adapter=[IO.File]::ReadAllText((Join-Path $root 'src/Session/EtgMultiplayerRecoveryCompletion.cs'))
if($leaf -match 'partial\s+class\s+EtgMultiplayerPlugin|ClientRecoveryJournal|ClientRecoveryHandshake' -or $leaf -cnotmatch 'internal static class ClientRecoveryGateCore') {throw 'The gate must be an independent generic service.'}
# Match C# identifiers case-sensitively: ClientRecoveryHandshake is also a method parameter type.
$memberLines=@($adapter -split '\r?\n' | Where-Object { $_ -cmatch '^\s*private .*\b(clientRecoveryGate|clientRecoveryRequired|pendingClientJournal|clientRecoveryHandshake)\b' })
if($memberLines.Count -ne 4 -or @($memberLines -match 'private readonly .* clientRecoveryGate = new ').Count -ne 1 -or @($memberLines -match 'get \{ return clientRecoveryGate\.').Count -ne 3 -or ($memberLines -match '\bset\b')) {throw 'Expected the four actual private owner/getter declarations.'}
$sourcePaths=(Get-ChildItem (Join-Path $root 'src') -File -Filter '*.cs' -Recurse).FullName
$names='clientRecoveryRequired|pendingClientJournal|clientRecoveryHandshake'
if(Select-String -LiteralPath $sourcePaths -CaseSensitive -Pattern "\b($names)\s*=(?!=)|\b(ref|out)\s+($names)\b") {throw 'External gate write/ref/out.'}
# Combine the complete production service and the verbatim, private production owner and getters.
$fixture=@'
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private sealed class ClientRecoveryJournal {}
        private sealed class ClientRecoveryHandshake {
            public override bool Equals(object other) { return other is ClientRecoveryHandshake; }
            public override int GetHashCode() { return 0; }
        }
        // ActualOwnerMembers
        private static void Check(bool ok,string label) { if(!ok) throw new System.Exception(label); }
        public static void Run() {
            var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
            var g=a.clientRecoveryGate; var gb=b.clientRecoveryGate;
            var j=new ClientRecoveryJournal(); var jb=new ClientRecoveryJournal();
            var old=new ClientRecoveryHandshake(); var fresh=new ClientRecoveryHandshake();
            Check(!a.clientRecoveryRequired && a.pendingClientJournal==null && a.clientRecoveryHandshake==null,"initial");
            Check(!g.TryConsumePublishedHandshake(null),"null cannot consume empty");
            g.StageJournal(j);
            Check(!a.clientRecoveryRequired && object.ReferenceEquals(a.pendingClientJournal,j),"staging not admission");
            g.RequireJournalRecovery(); g.BindValidatedHandshake(old); g.InvalidateHandshake();
            Check(a.clientRecoveryHandshake==null && object.ReferenceEquals(a.pendingClientJournal,j) && a.clientRecoveryRequired,"invalidate only handshake");
            Check(!g.TryConsumePublishedHandshake(old),"invalidated reference");
            gb.StageJournal(jb); gb.BindValidatedHandshake(old);
            Check(!b.clientRecoveryRequired && object.ReferenceEquals(b.pendingClientJournal,jb),"second owner");
            g.BindValidatedHandshake(fresh);
            Check(!g.TryConsumePublishedHandshake(null),"null cannot consume bound");
            Check(!g.TryConsumePublishedHandshake(old) && object.ReferenceEquals(a.clientRecoveryHandshake,fresh) && object.ReferenceEquals(a.pendingClientJournal,j),"reference not value");
            Check(g.TryConsumePublishedHandshake(fresh) && a.clientRecoveryHandshake==null && a.pendingClientJournal==null && a.clientRecoveryRequired,"consume preserves requirement");
            Check(!g.TryConsumePublishedHandshake(fresh),"duplicate");
            Check(object.ReferenceEquals(b.pendingClientJournal,jb) && object.ReferenceEquals(b.clientRecoveryHandshake,old) && !b.clientRecoveryRequired,"instances");
            g.StageJournal(j); g.BindValidatedHandshake(fresh); g.ClearRequirement();
            Check(!a.clientRecoveryRequired && object.ReferenceEquals(a.pendingClientJournal,j) && object.ReferenceEquals(a.clientRecoveryHandshake,fresh),"clear only requirement");
            Check(g.TryConsumePublishedHandshake(fresh) && !a.clientRecoveryRequired,"consume false requirement");
            g.StageJournal(j); g.BindValidatedHandshake(fresh); g.RequireJournalRecovery(); g.DiscardJournal();
            Check(a.clientRecoveryRequired && a.pendingClientJournal==null && object.ReferenceEquals(a.clientRecoveryHandshake,fresh),"discard only journal");
            g.StageJournal(j); g.YieldToHostResume();
            Check(!a.clientRecoveryRequired && a.pendingClientJournal==null && object.ReferenceEquals(a.clientRecoveryHandshake,fresh),"yield preserves transport");
            g.BindValidatedHandshake(null); g.StageJournal(null);
            Check(a.clientRecoveryHandshake==null && a.pendingClientJournal==null && !a.clientRecoveryRequired,"null inputs");
        }
    }
}
'@
$fixture=$fixture.Replace('// ActualOwnerMembers',($memberLines -join [Environment]::NewLine))
Add-Type -TypeDefinition ($leaf+[Environment]::NewLine+$fixture) -CompilerOptions '/langversion:5'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
'PASS W13-02: actual C# 5 service and owner, 16 behavioral checks; no external writes.'
