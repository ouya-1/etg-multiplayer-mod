#requires -Version 7.0
[CmdletBinding()] param([switch]$NegativeControls)
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
$leaf = [IO.File]::ReadAllText((Join-Path $repo 'src/Session/EtgMultiplayerClientRecoveryProgressCore.cs'))
$adapter = [IO.File]::ReadAllText((Join-Path $repo 'src/Session/EtgMultiplayerRecoveryState.cs'))
if ($leaf -notmatch 'internal sealed class ClientRecoveryProgressCore\b' -or $leaf -match 'partial\s+class\s+EtgMultiplayerPlugin') { throw 'Core did not exit the plugin partial.' }
$patterns = @(
    'private const float RecoveryPersistSeconds\b', 'internal const float ClientRecoveryPersistInterval\b',
    'private readonly ClientRecoveryProgressCore clientRecoveryProgress\b',
    'private bool clientRecoveryApplied\s*\{', 'private uint clientRecoveryCompletedEpoch\s*\{',
    'private PlayerController recoveryProtectedPlayer\s*\{', 'private bool recoverySavedPreventDamage\s*\{',
    'internal void ForwardPendingRecoveryHandshake\s*\('
)
$members = foreach ($pattern in $patterns) {
    $m = [regex]::Matches($adapter, '(?m)^ *' + $pattern + '[^\r\n]*')
    if ($m.Count -ne 1) { throw "Missing or ambiguous production adapter: $pattern" }
    $m[0].Value
}
$fixture = @'
namespace EtgMultiplayer {
    public sealed class HealthHaver { public bool PreventAllDamage; }
    public sealed class PlayerController { public readonly HealthHaver healthHaver=new HealthHaver(); }
    public partial class EtgMultiplayerPlugin {
        // INSERT_ACTUAL_ADAPTER
        private System.Action<byte[]> sink;
        private void ProcessPendingRecoveryHandshake(byte[] packet) { sink(packet); }
        private static int checks;
        private static void Check(bool pass, string key) { if(!pass) throw new System.Exception(key); checks++; }
        public static int Run() {
            checks=0;
            var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
            var x=a.clientRecoveryProgress; var y=b.clientRecoveryProgress;
            Check(!object.ReferenceEquals(x,y) && !a.clientRecoveryApplied && a.clientRecoveryCompletedEpoch==0, "per owner defaults");
            x.BeginCharacterSelection(); x.AcceptJournalRestore(); x.PublishCompletion(70);
            y.PublishCompletion(21);
            bool retireCallback=false;
            x.Retire(delegate {
                Check(!a.clientRecoveryApplied && !x.SelectingCharacter && a.clientRecoveryCompletedEpoch==70, "retire callback order");
                retireCallback=true;
            });
            Check(retireCallback && a.clientRecoveryCompletedEpoch==0 && b.clientRecoveryCompletedEpoch==21, "retire success");
            x.AcceptJournalRestore(); x.BeginCharacterSelection(); x.PublishCompletion(71);
            bool fault=false;
            try { x.Retire(delegate { throw new System.InvalidOperationException("retire"); }); }
            catch(System.InvalidOperationException) { fault=true; }
            Check(fault && !a.clientRecoveryApplied && !x.SelectingCharacter && a.clientRecoveryCompletedEpoch==71, "retire fault epoch");
            x.RecordArkFactoryReset();
            Check(x.ArkFactoryReset && !y.ArkFactoryReset, "ark isolation"); x.ClearInventoryPreparation();
            Check(!x.ArkFactoryReset, "ark clear");
            x.AcceptJournalRestore(); x.RejectJournalReceipt(); Check(!a.clientRecoveryApplied, "receipt rejection");
            x.DeferPersistence(); Check(!x.IsPersistenceDue(2.5f), "persist before"); Check(x.IsPersistenceDue(.5f), "persist equality");
            x.DeferPersistence(); x.RequestPersistence(); Check(x.IsPersistenceDue(0f) && y.IsPersistenceDue(0f), "persist request");
            Check(x.TakeHandshakeRetry(0) && !x.TakeHandshakeRetry(.15f) && x.TakeHandshakeRetry(.15f), "retry equality");
            Check(!x.TakeHandshakeRetry(0f) && y.TakeHandshakeRetry(0f), "retry isolation"); x.RequestHandshake();
            Check(x.TakeHandshakeRetry(0f), "retry request");
            var p=new PlayerController(); var other=new PlayerController(); p.healthHaver.PreventAllDamage=true;
            x.Protect(p,other,false);
            Check(a.recoveryProtectedPlayer==p && a.recoverySavedPreventDamage && b.recoveryProtectedPlayer==null, "player protection native");
            Check(!x.ReleaseGodMode(other) && a.recoverySavedPreventDamage && a.recoveryProtectedPlayer==p, "foreign player retains protection");
            Check(x.ReleaseGodMode(p) && !a.recoverySavedPreventDamage && a.recoveryProtectedPlayer==p, "same player releases damage guard");
            x.InheritCoopProtection(true); Check(a.recoverySavedPreventDamage, "inherited coop value");
            Check(x.ReleaseProtection()==p && a.recoveryProtectedPlayer==null, "release old reference");
            x.Protect(p,p,false); Check(!a.recoverySavedPreventDamage, "coop uses explicit saved damage");
            int delivered=0; byte[] bytes={7,8}; x.StageHandshake(bytes); bytes[0]=1;
            a.sink=delegate(byte[] packet) {
                delivered++; Check(delivered==1 && packet[0]==7 && packet[1]==8 && !object.ReferenceEquals(packet,bytes), "stage snapshots packet");
                // Re-entry must already see an empty slot; throwing must not re-arm it.
                x.DispatchPendingHandshake(a); throw new System.InvalidOperationException("dispatch");
            };
            bool sendFault=false; try { x.DispatchPendingHandshake(a); } catch(System.InvalidOperationException) {sendFault=true;}
            Check(sendFault && delivered==1,"dispatch failure"); x.DispatchPendingHandshake(a);
            Check(delivered==1,"dispatch failure cannot retry");
            y.StageHandshake(new byte[]{44}); x.StageHandshake(new byte[]{20}); x.DiscardHandshake();
            x.DispatchPendingHandshake(a); b.sink=delegate(byte[] packet){ Check(packet[0]==44,"isolated packet");delivered++; };
            y.DispatchPendingHandshake(b); Check(delivered==2,"discard only owner");
            return checks;
        }
    }
}
'@
$fixture = $fixture.Replace('// INSERT_ACTUAL_ADAPTER', ($members -join [Environment]::NewLine))
function Invoke-Case([string]$body, [string]$name) {
    $ns = "EtgMultiplayer_$name"
    $src = ($body + [Environment]::NewLine + $fixture).Replace('namespace EtgMultiplayer', "namespace $ns")
    $compiled = Add-Type -TypeDefinition $src -CompilerOptions '/langversion:5' -PassThru
    $entry = @($compiled | Where-Object FullName -eq "$ns.EtgMultiplayerPlugin")
    if($entry.Count -ne 1) {throw 'Missing compiled adapter.'}
    $entry[0]::Run()
}
$n = Invoke-Case $leaf 'Base'
if($NegativeControls) {
    foreach($example in @(
        @('NoClone', '(byte[])packet.Clone()', 'packet', 'stage snapshots packet'),
        @('EarlyEpoch', 'retireGateAndPreparation();', 'clientRecoveryCompletedEpoch = 0; retireGateAndPreparation();', 'retire callback order'),
        @('LateRetry', 'recoveryHandshakeTimer <= 0f', 'recoveryHandshakeTimer < 0f', 'retry equality'),
        @('WrongPlayer', 'if (!(player == recoveryProtectedPlayer)) return false;', 'if (player == null) return false;', 'foreign player retains protection')
    )) {
        $mut = $leaf.Replace($example[1],$example[2]); if($mut -ceq $leaf){throw "No mutation: $($example[0])"}
        $failed = $false
        try { $null = Invoke-Case $mut $example[0] }
        catch { if($_.Exception.GetBaseException().Message -cne $example[3]){throw}; $failed=$true }
        if(!$failed){throw "Negative control survived: $($example[0])"}
    }
    "Negative controls: 4/4"
}
"PASS W14-02: $n checks against the complete C# 5 service and production adapter."
