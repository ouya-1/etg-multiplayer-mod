#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Read-Source([string]$name) {
    $item = Get-Item -LiteralPath (Join-Path $root $name)
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link: $name" }
    Get-Content -Raw -LiteralPath $item.FullName
}
$mastery = Read-Source 'src/EtgMultiplayerMasteryHiddenFloor.cs'
$ledger = Read-Source 'src/EtgMultiplayerTransactionLedger.cs'
$match = [regex]::Match($mastery, '(?ms)^            GameActorBleedEffect bleed = __0 as GameActorBleedEffect;\r?\n.*?^            \}')
if (!$match.Success) { throw 'Missing production Bleed branch' }
$branch = $match.Value
if (!$mastery.Contains('state.actor.ApplyEffect(effect, 1f, sourceProj);')) { throw 'Legacy replay amount changed' }

# In-memory C# 5: exercise the production client branch and transaction ledger.
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
$ledger
public sealed class R2401BleedFixture
{
    sealed class GameActorBleedEffect {}
    sealed class Actor { public int CenterPosition { get { return 42; } } }
    const byte ClientBleedStatusTrapAction = 0xB9;
    static GameActorBleedEffect cachedStandardBleedEffect;
    readonly System.Collections.Generic.Dictionary<int,float> clientBleedStatusLastSentAt =
        new System.Collections.Generic.Dictionary<int,float>();
    readonly GameActorBleedEffect effect = new GameActorBleedEffect();
    int sends;
    static bool IsFinite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
    bool SendCustomEnvironmentTrapRequest(int id,int pos,byte kind)
    {
        if (id != 7 || pos != 42 || kind != ClientBleedStatusTrapAction) throw new System.Exception("legacy request");
        sends++; return true;
    }
    void Observe(float __1, float now)
    {
        object __0 = effect;
        R2401BleedFixture plugin = this;
        int enemyId = 7;
        Actor actor = new Actor();
$branch
    }
    public static void Run()
    {
        var f = new R2401BleedFixture();
        foreach (float amount in new float[] { 0f, -0.5f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            f.Observe(amount, 1f);
        if (f.sends != 0 || f.clientBleedStatusLastSentAt.Count != 0)
            throw new System.Exception("invalid input consumed cadence");
        f.Observe(0.125f, 1f);
        f.Observe(0.25f, 1.1f);
        f.Observe(-1f, 1.5f);
        if (f.sends != 2) throw new System.Exception("legacy positive/cadence or native projectile sentinel");

        var l = new EtgMultiplayer.EnvironmentTransactionLedger();
        const uint txn = 7;
        l.Admit(txn, EtgMultiplayer.EnvironmentTransactionLedger.Accepted);
        l.Update(txn, EtgMultiplayer.EnvironmentTransactionLedger.Executed);
        if (!l.Contains(txn) || l.IsNew(txn) || l.StatusOf(txn) != EtgMultiplayer.EnvironmentTransactionLedger.Executed)
            throw new System.Exception("legacy transaction not retained for duplicate detection");
    }
}
"@
[R2401BleedFixture]::Run()
'PASS #2401 subset: invalid samples ignored; legacy finite samples and native -1 sentinel kept; duplicate ledger retained.'
