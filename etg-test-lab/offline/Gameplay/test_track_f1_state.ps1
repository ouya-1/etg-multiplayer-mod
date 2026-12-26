#requires -Version 7.0
# F1: real field initializers and reset paths; only external game dependencies are stubbed.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src'))
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$cases = @(
    ,@('Jammed','JammedState')
    ,@('LordOfTheJammed','LordOfTheJammedState')
    ,@('EnemyStatus','EnemyStatusState')
    ,@('EnemyForm','EnemyFormState')
)
$methods = 'ResetJammedState','ClearJammedSessionEpochs','ClearJammedMirrors','NextJammedRunId',
    'ResetLordOfTheJammedState','NextLordOfTheJammedEpoch','ResetEnemyStatusState','ClearEnemyForm',
    'EnemyFormSent','EnemyFormReceived','EnemyFormApplied','EnemyFormUnknown','EnemyFormInvalid','ClientDawnCharge','TickClientDawnCharges'
function Get-F1Types([string]$unit) {
    $found = @($sourceFiles | Where-Object Name -ieq "EtgMultiplayer$unit.cs")
    if ($found.Count -ne 1) { throw "Expected one EtgMultiplayer$unit.cs in src, found $($found.Count)" }
    $source = Get-Content -LiteralPath $found[0].FullName -Raw
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$opt)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$unit syntax: $d" } }
    $tree.GetRoot().Members[0].Members
}
$members = foreach ($case in $cases) {
    $unit = $case[0]
    $types = @(Get-F1Types $unit)
    if ($unit -ceq 'EnemyForm') {
        # W12-11 kept the helpers here but moved the mutable state and its accessors.
        $core = @($types | Where-Object { $_.Identifier.ValueText -ceq 'EnemyFormReplication' })
        if ($core.Count -ne 1 -or $core[0].Modifiers.ToString() -cne 'internal static' -or
            @($types | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Count -ne 0) {
            throw 'EnemyFormReplication must be separate from the plugin state owner'
        }
        $types = @(Get-F1Types 'EnemyReplicaLifecycle')
    }
    $plugin = $types | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    $state = $plugin.Members | Where-Object { $_.Identifier.ValueText -ceq $case[1] }
    if ($null -eq $state -or $state.Modifiers.ToString() -cne 'private sealed') {
        throw "$unit state shape"
    }
    $state.ToString()
    foreach ($member in $plugin.Members) {
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $member.Modifiers.ToString() -match '^private( readonly)?$') {
            if ($member.Declaration.Type.ToString() -ceq $case[1] -and $member.Modifiers.ToString() -cne 'private readonly') {
                throw "$unit state reference must be readonly"
            }
            if ($unit -cne 'EnemyForm' -or $member.Declaration.Type.ToString() -ceq 'EnemyFormState') {
                $member.ToString()
            }
        } elseif ($member.Identifier.ValueText -cin $methods) {
            $member.ToString()
        }
    }
    if ($unit -ceq 'EnemyForm') {
        $budget = @($plugin.Members | Where-Object { $_.Identifier.Text -ceq 'EnemyFormDiagnosticBudgetCore' })
        $owned = @($plugin.Members | Where-Object { $_.Modifiers.ToString() -ceq 'private readonly' } | ForEach-Object { $_.Declaration.Variables.Identifier.ValueText })
        if ($budget.Count -ne 1 -or $budget[0].Modifiers.ToString() -cne 'private sealed' -or
            @($budget[0].Members | Where-Object { $_.ToString() -ceq 'private int enemyFormLogLines;' }).Count -ne 1 -or
            @($plugin.Members | Where-Object { $_.ToString() -ceq 'private readonly EnemyFormDiagnosticBudgetCore enemyFormDiagnosticBudget = new EnemyFormDiagnosticBudgetCore();' }).Count -ne 1) { throw 'Enemy form log budget ownership' }
        foreach ($field in 'enemyFormState','enemyFormDiagnosticBudget','keybulletFades','keybulletFadeScratch','keybulletFadeActor','keybulletFadePresentation') {
            if ($owned -cnotcontains $field) { throw "EnemyForm ownership missing: $field" }
        }
    }
}
$statusConstants=(Get-F1Types EnemyStatusWire).Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ValueText -ccontains 'const'
}
$code = @(
    'using System; using System.Collections.Generic; class F1 {'
    "static class EnemyStatusWire { $($statusConstants -join [Environment]::NewLine) }"
    $members
@'
    const int EnemyStatusSendLimit = 60, EnemyStatusRecordSize = EnemyStatusWire.RecordSize, MaxPeers = 4;
    class JammedMirror {} class JammedDecisionContext {} struct PendingJammedResend {}
    struct PendingLotJPulse {} class EnemyStatusSample {} class PendingEnemyStatus {}
    class EnemyFlashState { public float elapsed = -1; }
    class EnemyState { public AIActor actor; public bool clientTerminal; }
    class RuntimeGameActorEffectData { public float elapsed; }
    class GameActorBleedEffect {
        public int ticks;
        public void EffectTick(AIActor actor, RuntimeGameActorEffectData data) { ticks++; }
        public bool IsFinished(AIActor actor, RuntimeGameActorEffectData data, float elapsed) { return elapsed >= 1f; }
    }
    class AIActor {
        public bool enabled, IsAlive=true;
        public AIActor healthHaver { get { return this; } }
        public List<GameActorBleedEffect> m_activeEffects=new List<GameActorBleedEffect>();
        public List<RuntimeGameActorEffectData> m_activeEffectData=new List<RuntimeGameActorEffectData>();
        public void RemoveEffect(GameActorBleedEffect effect) {
            m_activeEffectData.RemoveAt(m_activeEffects.IndexOf(effect)); m_activeEffects.Remove(effect);
        }
    }
    class EnemyStatusVfx {} class Sprite {} class SpriteRenderer {} class GameActorEffect {}
    class EnemyFormWire { public struct Record {} } class Material {}
    class EnemyFormPendingCore { public void Clear() {} }
    readonly List<int> difficultyActors = new List<int>();
    readonly Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
    bool IsClient, sessionStarted = true;
    int myFloor = 7;
    static F1 Instance;
    string log;
    void LogBoth(string message) { log = message; }
    void ResetDifficultyEliteState() {}
    void ResetEnemyEliteMarkers() {}
    void RestoreEnemyFlash(object actor, EnemyFlashState state) {}
    void DropEnemyStatusVfx(int id) { enemyStatusVfxByEntity.Remove(id); }

    int checks;
    void Check(bool ok, string label) {
        if (!ok) throw new Exception(label);
        checks++;
    }
    int Exercise() {
        var j = jammedState;
        var l = lotjState;
        var s = enemyStatusState;
        var f = enemyFormState;
        Check(j.RunEpoch == 1 && j.MirrorFloor == int.MinValue && j.ProbeMirrors == -1, "jam init");
        Check(l.RunEpoch == 1 && l.MirrorCurseMean == -1f && l.ReaperKindInstance == int.MinValue, "lord init");
        Check(s.BaselineBindings.Length == MaxPeers+1 && s.PacketScratch.Length == EnemyStatusSendLimit+1 && s.RecordScratch.Length == 8 + 17*EnemyStatusSendLimit, "status init");
        Check(f.LoggedRecv == -1 && f.LoggedApplied == -1, "form init");
        var actor=new AIActor { enabled=true };
        var target=new EnemyState { actor=actor };
        var effect=new GameActorBleedEffect();
        var data=new RuntimeGameActorEffectData();
        var charge=new ClientDawnCharge { Target=target, Effect=effect };
        actor.m_activeEffects.Add(effect); actor.m_activeEffectData.Add(data); s.DawnCharges.Add(charge);
        var other=new F1(); other.TickClientDawnCharges(); TickClientDawnCharges();
        Check(other.enemyStatusState.DawnCharges.Count==0 && s.DawnCharges.Count==1 && effect.ticks==0,"native owner and instance isolation");
        actor.enabled=false; TickClientDawnCharges();
        Check(effect.ticks==1 && s.DawnCharges.Count==1,"tick inactive replica");
        data.elapsed=1; TickClientDawnCharges(); TickClientDawnCharges();
        Check(effect.ticks==2 && s.DawnCharges.Count==0 && actor.m_activeEffects.Count==0,"expired once");
        actor.m_activeEffects.Add(effect); actor.m_activeEffectData.Add(data); s.DawnCharges.Add(charge);
        target.clientTerminal=true; TickClientDawnCharges();
        Check(s.DawnCharges.Count==0 && effect.ticks==2 && actor.m_activeEffects.Count==0,"no terminal tick");
        target.clientTerminal=false; data.elapsed=0;
        actor.m_activeEffects.Add(effect); actor.m_activeEffectData.Add(data); s.DawnCharges.Add(charge);
        j.RunEpoch = l.RunEpoch = 255;
        j.SnapshotIds.Add(3); j.SnapshotSet.Add(3); j.SnapshotRevision = 4;
        l.Present = true; l.PulseOutbox.Add(new PendingLotJPulse());
        ResetJammedState("a"); ResetLordOfTheJammedState("a");
        Check(j.RunEpoch == 1 && j.SnapshotIds.Count == 0 && j.SnapshotSet.Count == 0 && j.SnapshotRevision == 0, "jam wrap");
        Check(l.RunEpoch == 1 && !l.Present && l.PulseOutbox.Count == 0 && log == "LOTJ-RESET: a role=host epoch=1", "lord wrap and log");
        IsClient = true;
        j.AdoptedEpoch = l.AdoptedEpoch = 42;
        ResetJammedState("b"); ResetLordOfTheJammedState("b");
        Check(j.StaleEpoch == 42 && l.StaleEpoch == 42 && j.MirrorFloor == 7 && l.MirrorFloor == 7, "client epoch");
        ResetJammedState("b"); ResetLordOfTheJammedState("b");
        Check(j.StaleEpochValid && !l.StaleEpochValid && j.RunsReset == 3 && l.RunsReset == 3, "repeat client reset");
        sessionStarted = false; ResetJammedState("c");
        Check(!j.StaleEpochValid && j.RunEpoch == 2 && j.ResetReason == "c", "session reset");
        s.Sequence = 8; s.LastSent.Add(1,new EnemyStatusSample()); s.BaselineBindings[1] = 2;
        enemyStatusVfxByEntity.Add(4,new EnemyStatusVfx()); s.RefreshTimer = 1;
        f.Batch.Add(new EnemyFormWire.Record()); f.SeqSeen.Add(8,2); f.NextAt = 1; f.Sent = 77;
        for (int n=0; n<2; ++n) {
            ResetEnemyStatusState(); ClearEnemyForm();
            TickClientDawnCharges(); Check(s.DawnCharges.Count==0 && effect.ticks==2,"no tick after session exit");
            Check(s.Sequence == 0 && s.LastSent.Count == 0 && s.BaselineBindings[1] == 0 && s.RefreshTimer == 0, "status clear");
            Check(s.VfxScratch.Count == 0 && enemyStatusVfxByEntity.Count == 0, "vfx clear");
            Check(f.Batch.Count == 0 && f.SeqSeen.Count == 0 && f.NextAt == 0 && EnemyFormSent == 77, "form clear and output");
        }
        Check(new F1().enemyFormState.Sent == 0 && new F1().jammedState.RunEpoch == 1, "instance isolation");
        return checks;
    }
    public static int Run() { Instance = new F1(); return Instance.Exercise(); }
}
'@
) -join [Environment]::NewLine
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) |
        ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) }
)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$opt))
$program = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('TrackF1',$trees,$refs,$options)
$stream = [IO.MemoryStream]::new()
$result = $program.Emit($stream)
if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine) }
$assembly = [Reflection.Assembly]::Load($stream.ToArray())
$count = $assembly.GetType('F1').GetMethod('Run').Invoke($null,$null)
"F1 PASS: initializers and resets, $count checks; Roslyn C#5/CoreCLR, Unity=false"
