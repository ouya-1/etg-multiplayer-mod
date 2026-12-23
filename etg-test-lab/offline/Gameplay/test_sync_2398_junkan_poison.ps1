# Compile the actual host prefix and health hooks; stand in for Unity and the session ledger.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
$orbitals = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerOrbitalsCompanionsDot.cs')
$health = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerHealthEffects.cs')
function Get-Method($source, $name) {
    $method = [regex]::Match($source, '(?ms)^        private static \w+ ' + $name + '\(.*?^        \}')
    if (!$method.Success) { throw "Missing method: $name" }
    $method.Value
}

$scopePath = Resolve-EtgmSrc 'EtgMultiplayerStatusDamageAttributionScopeCore.cs'
$scopeUnit = Get-Content -Raw -LiteralPath $scopePath
$scope = [regex]::Matches($scopeUnit, '(?m)^    internal sealed class StatusDamageAttributionScopeCore\s*\{')
if ($scope.Count -ne 1) { throw 'Expected exactly one product status-damage scope' }
$code = @"
using System;
using System.Collections.Generic;
using EtgMultiplayer;

class EtgMultiplayerPlugin
{
$(Get-Method $orbitals ApplySackKnightPoisonTrapPrefix)
$(Get-Method $health ApplyOwnedHealthEffect)
$(Get-Method $health HealthEffectTickPrefix)
$(Get-Method $health HealthEffectTickFinalizer)

    static readonly EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    bool IsClient = false, hosting = true, sessionStarted = true;
    int hostFloorCounter = 1;
    readonly StatusDamageAttributionScopeCore statusDamageScope = new StatusDamageAttributionScopeCore();
    int applyingHealthHitSlot { get { return statusDamageScope.HealthHitSlot; } }
    Guid? statusDamageParticipant { get { return statusDamageScope.DamageParticipant; } }
    readonly Dictionary<RuntimeGameActorEffectData, Guid> healthEffectOwners =
        new Dictionary<RuntimeGameActorEffectData, Guid>();
    readonly Guid[] owners = { Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
    Guid CaptureStatusParticipant(int slot) { return slot < 0 ? Guid.Empty : owners[slot]; }

    struct PeerHandle {}
    struct Vector2 {}
    class Peer { public bool hasPos = true; public int floor = 1; }
    class EnemyState { public int floor = 1; public AIActor actor; }
    readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer> {
        { 1, new Peer() }, { 2, new Peer() }
    };
    readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    const byte SackKnightPoisonTrapAction = 0xCD, EnvironmentAckApplied = 1, EnvironmentAckUnknown = 2;
    static class MasteryHiddenFloorRules
    {
        public static bool IsSackKnightPoisonTrapRequest(bool host, bool active, byte action, byte expected, int id)
        { return host && active && action == expected && id > 0; }
    }
    bool IsCoopDown(int slot) { return false; }
    int ackSlot;
    void SendEnvironmentAck(PeerHandle source, byte result, uint txn, int id, float value)
    {
        Check(result == EnvironmentAckApplied, "request rejected");
        ackSlot = applyingHealthHitSlot;
    }

    class RuntimeGameActorEffectData {}
    class GameActor {}
    class GameActorEffect
    {
        public void OnEffectApplied(GameActor actor, RuntimeGameActorEffectData data, float partial) {}
    }
    class GameActorFireEffect : GameActorEffect {}
    class GameActorHealthEffect : GameActorEffect {}
    static GameActorHealthEffect ResolveSackKnightPoisonEffect() { return new GameActorHealthEffect(); }
    class HealthHaver { public bool IsDead = false; }
    class AIActor : GameActor
    {
        public HealthHaver healthHaver = new HealthHaver();
        public RuntimeGameActorEffectData data = new RuntimeGameActorEffectData();
        public Action onApply;
        public void ApplyEffect(GameActorHealthEffect effect)
        {
            ApplyOwnedHealthEffect(effect, this, data, 1f);
            onApply();
        }
    }

    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    void Apply(int slot, Action nested)
    {
        int previous = applyingHealthHitSlot;
        int calls = 0;
        AIActor actor = new AIActor();
        enemyStates[42] = new EnemyState { actor = actor };
        actor.onApply = delegate {
            calls++;
            Check(applyingHealthHitSlot == slot, "wrong owner during ApplyEffect");
            if (nested != null) nested();
            Check(applyingHealthHitSlot == slot, "lost outer slot after nested call");
        };
        ackSlot = -2;
        bool passThrough = ApplySackKnightPoisonTrapPrefix(this, 42, slot, 1, new PeerHandle(),
            new Vector2(), SackKnightPoisonTrapAction);
        Check(!passThrough && calls == 1, "expected exactly one application");
        Check(ackSlot == previous && applyingHealthHitSlot == previous, "slot leaked after application");

        Guid? saved = null;
        HealthEffectTickPrefix(actor, actor.data, ref saved);
        Check(statusDamageParticipant == owners[slot], "later tick credited to wrong participant");
        HealthEffectTickFinalizer(saved);
    }

    static int Main()
    {
        EtgMultiplayerPlugin host = Instance;
        try
        {
            host.Apply(1, null);
            host.statusDamageScope.EnterHealthHit(3);
            host.Apply(1, delegate { host.Apply(2, null); });
            ApplicationException fault = new ApplicationException("simulated ApplyEffect failure");
            try
            {
                host.Apply(2, delegate { throw fault; });
                throw new Exception("exception swallowed");
            }
            catch (ApplicationException e)
            {
                Check(e == fault && host.applyingHealthHitSlot == 3, "exception did not restore previous slot");
            }
            host.Apply(2, null);
            host.Apply(2, null);
            host.Apply(1, null);
            Console.WriteLine("PASS #2398: owner, delayed tick, restore, nesting, exception, repeat");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
}
"@

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$work = Join-Path ([IO.Path]::GetTempPath()) ('.junkan-2398-' + [guid]::NewGuid().ToString('N'))
$cs = Join-Path $work 'Test.cs'
$exe = Join-Path $work 'Test.exe'
New-Item -ItemType Directory -Path $work | Out-Null
try {
    Set-Content -LiteralPath $cs -Value $code -Encoding UTF8
    & $csc /nologo /langversion:5 "/out:$exe" $cs $scopePath
    if ($LASTEXITCODE -ne 0) { throw "csc failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Junkan regression failed: $LASTEXITCODE" }
}
finally {
    [IO.File]::Delete($cs)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($work)
}
