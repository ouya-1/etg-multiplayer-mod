#requires -Version 7
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$stem = Join-Path $src 'Gameplay/Combat/EtgMultiplayerProjectile'
$corePath = $stem + 'CaptureLedgerCore.cs'
$statePath = $stem + 'sState.cs'
$names = 'bankHammer|bankStatue|birthGroupLastCreateDeferred|birthGroupLateCaptures|birthGroupPrepareFailures|birthGroupScanCapture|inspectedBank|plainRemoveFrame|projectileLateCreateAttempted|projectileSequence|projectileSnapshotShapeRejected|projectileTombstoneSkips|trapAuthorityLogSuppressed|trapBulletIndexEntries|trapBulletIndexNextScanAt|trapModuleShotDepth|trapModuleShotFrame'.Split('|')
$legacy = 'projectileSequence','projectileSnapshotShapeRejected'
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse($code) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$opts).GetRoot() }
function Check($ok,$reason) { if (!$ok) { throw $reason } }
$coreText = [IO.File]::ReadAllText($corePath)
$core = (Parse $coreText).Members[0].Members[0]
Check ($core.Identifier.ValueText -ceq 'ProjectileCaptureLedgerCore' -and ($core.Modifiers.Text -join ' ') -ceq 'internal sealed') 'ledger owner'
$fields = foreach ($m in $core.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        Check (($m.Modifiers.Text -join ' ') -ceq 'private') "non-private or static field: $m"
        foreach ($v in $m.Declaration.Variables) { $v.Identifier.ValueText }
    } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
        Check ($m.Type.ToString() -cin 'uint','bool','long' -and $m.AccessorList.Accessors.Count -eq 1 -and
            $m.AccessorList.Accessors[0].Keyword.Text -ceq 'get') "mutable view: $m"
    } else {
        Check ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $m.ReturnType.ToString() -cin 'void','uint','bool' -and $m.ParameterList.ToString() -notmatch '\b(ref|out)\b') "mutable escape: $m"
    }
}
Check (!(Compare-Object $names $fields -CaseSensitive)) 'private ledger fields'
$state = (Parse ([IO.File]::ReadAllText($statePath))).Members[0].Members[0]
$parts = @($state.Members | Where-Object { $_.ToString().Contains('captureLedger') } | ForEach-Object { $_.ToString() })
Check ($parts.Count -eq 3 -and $parts -ccontains 'internal readonly ProjectileCaptureLedgerCore captureLedger = new ProjectileCaptureLedgerCore();') 'one ledger per state'
$direct = 0
foreach ($m in $state.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and ($m.Modifiers.Text -join ' ') -notmatch 'static|const') {
        $direct += $m.Declaration.Variables.Count
    }
}

# Reject any use of the old storage names except the two state getters and read expressions.
function Violations($tree,$path) {
    foreach ($token in $tree.DescendantTokens()) {
        $name = $token.ValueText
        if ($name -cnotin $names) { continue }
        $n = $token.Parent
        if ($path -eq $corePath -and $core.Span.Contains($token.Span)) { continue }
        if ($name -cin $legacy) {
            if ($path -eq $statePath -and $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and
                $n.AccessorList.Accessors.Count -eq 1 -and $n.AccessorList.Accessors[0].Keyword.Text -ceq 'get') { continue }
            $expr = $n.Parent
            if ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $expr.Name -eq $n) {
                while ($expr.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $expr = $expr.Parent }
                $p = $expr.Parent
                if (!($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $p.Left -eq $expr) -and
                    $p.OperatorToken.Text -notin '++','--' -and $p.RefKindKeyword.Text -notin 'ref','out' -and
                    $p -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.RefExpressionSyntax]) { continue }
            }
        }
        $name
    }
}
$files = @(Get-ChildItem $src -Recurse -File -Filter '*.cs')
$pattern = '\b(' + ($names -join '|') + ')\b|\\[uU]'
foreach ($file in $files) {
    $text = [IO.File]::ReadAllText($file.FullName)
    $tree = Parse $text
    if ($file.FullName.StartsWith($stem) -and $tree.ContainsDiagnostics) {
        $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
        Check (!$errors.Count) "$file $errors"
    }
    if ($text -cnotmatch $pattern) { continue }
    $bad = @(Violations $tree $file.FullName)
    Check (!$bad.Count) "$file illegal capture writer/escape: $bad"
}
$negative = 's.projectileSequence++;','++s.projectileSequence;','s.projectileSnapshotShapeRejected += 1;',
    's.trapModuleShotFrame = 3;', 'F(ref s.projectileSequence);', 'F(out s.projectileSnapshotShapeRejected);'
foreach ($probe in $negative) {
    Check (@(Violations (Parse "class Bad { void M() { $probe } }") 'Bad.cs').Count -eq 1) "undetected: $probe"
}

function Ordered($text,$fragments) {
    $i = 0
    foreach ($part in $fragments) {
        $i = $text.IndexOf($part,$i,[StringComparison]::Ordinal)
        Check ($i -ge 0) "missing or out of order: $part"
        $i += $part.Length
    }
}
$birth = [IO.File]::ReadAllText($stem+'BirthRuntime.cs')
$native = [IO.File]::ReadAllText($stem+'NativeCapture.cs')
$sync = [IO.File]::ReadAllText($stem+'s.cs')
$trap = [IO.File]::ReadAllText($stem+'TrapBridge.cs')
$snapshot = [IO.File]::ReadAllText($stem+'SnapshotRoute.cs')
function Member($type,$name) {
    $hits = @(foreach ($m in $type.Members) {
        if ($m.Identifier.ValueText -ceq $name -or
            ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
             $m.Declaration.Variables.Identifier.ValueText -ccontains $name)) { $m }
    })
    Check ($hits.Count -eq 1) "expected one $($type.Identifier).$name, found $($hits.Count)"
    $hits[0]
}
$birthNs = (Parse $birth).Members[0]
$birthFlow = Member $birthNs 'ProjectileBirthGroupFlow'
$birthReset = Member $birthFlow 'ClearBirthGroupState'
$birthHostUnit = Parse ([IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerEnemyProjectileSpeed.cs')))
$birthPlugin = Member $birthHostUnit.Members[0] 'EtgMultiplayerPlugin'
$birthPort = Member $birthPlugin 'ProjectileBirthHost'
$birthAlias = @($birthNs.Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq 'BirthHost' })
Check ($birthFlow.Modifiers.ToString() -ceq 'internal static' -and $birthAlias.Count -eq 1) 'standalone birth flow and port alias'
$clearBirth = Member $birthPlugin 'ClearBirthGroupState'
$syncPlugin = Member (Parse $sync).Members[0] 'EtgMultiplayerPlugin'
Ordered $birthReset.ToString() @('void ClearBirthGroupState(BirthHost host)', 'EtgMultiplayerProjectilesState projectilesState = host.State;',
    'scratchPlainRemoveIds.Clear();','ResetRemoveBatch();',
    'bankProjectileComponents.Clear();','ClearBank();','birthGroupLedger.Reset();','birthGroupDiagAt = 0f;',
    'ResetBirthFlags();','birthGroupPrepareSpreadFrames = 0;', 'ResetPrepareFailures();','ResetLateCaptures();','birthGroupMaxBatch = 0;')
Ordered $coreText @('void ClearBank()', 'inspectedBank = null;', 'bankHammer = null;', 'bankStatue = null;',
    'void ResetBirthFlags()', 'birthGroupScanCapture = false;', 'birthGroupLastCreateDeferred = false;',
    'void EndTrapShot()', 'trapModuleShotDepth = 0;', 'trapModuleShotFrame = -1;')
Ordered $sync @('BeginScan();','try','RescanEnemyProjectiles();','finally { projectilesState.captureLedger.EndScan(); }',
    'void ClearProjectileState()', 'ClearBirthGroupState();','ResetTombstoneSkips();', 'projectileSourceOffset.Reset();',
    'ResetShapeRejections();','ResetRemovalEvents();','ResetLateCreateAttempts();','ResetLateCreateEvents();',
    'trapBulletKinds.Clear();','ResetTrapIndex();','ResetTrapAuthority();','EndTrapShot();','trapModuleShotSpawns.Clear();',
    'trapAuthorityLogLast.Clear();','ClearSuppressedLogs();')
Ordered $native @('NeedsRemoveFlush(frame)', 'FlushPlainProjectileRemoves();',
    'QueuePlainRemove(frame, id, projectilesState.scratchPlainRemoveIds)', 'FlushPlainProjectileRemoves();')
Ordered $trap @('BeginTrapShot();','ProjectileTrapFireFinalizer(', 'EndTrapShot();','TrapShotStale','EndTrapShot();',
    'uint RegisterProjectileTrapModuleShots(ProjectileTrapController replayed = null, uint authoredHash = 0)', 'EndTrapShot();','RegisterHostProjectile(', 'EndTrapShot();',
    'TrapIndexCoolingDown', 'EnvironmentScanAllowed()', 'BeginTrapIndexScan(', 'FinishTrapIndexScan(', 'SuppressTrapLog();','LogBoth(', 'ClearSuppressedLogs();')
foreach ($route in $birth,$snapshot) {
    Check ($route.Contains('ProjectileWire.WriteUInt32(packet, 8, projectilesState.captureLedger.NextSequence());') -and
        [regex]::Matches($route, 'NextSequence\(').Count -eq 1) 'wire sequence'
}

# Project the two real reset paths in source order, omitting unrelated maps/diagnostics.
function ResetCalls($method) {
    foreach ($statement in $method.Body.Statements) {
        $line = $statement.ToString()
        if ($line.StartsWith('projectilesState.captureLedger.') -or $line -ceq 'ClearBirthGroupState();' -or
            $line -ceq 'EtgMultiplayerProjectilesState projectilesState = host.State;') { $line }
    }
}
$fixture = @"
$coreText
namespace UnityEngine {
    internal static class Time { internal static int frameCount; internal static float unscaledTime; }
}
namespace EtgMultiplayer {
    $($birthAlias[0])
    class Projectile {}
    class ForgeHammerController {}
    class BossStatuesController { internal AIBulletBank bulletBank; }
    class AIBulletBank {
        internal int reads;
        internal ForgeHammerController hammer;
        internal BossStatuesController statue;
        internal T GetComponent<T>() where T:class {
            reads++;
            if (typeof(T)==typeof(ForgeHammerController)) return hammer as T;
            return statue as T;
        }
    }
    class EtgMultiplayerProjectilesState {
        $($parts -join [Environment]::NewLine)
    }
    internal static class ProjectileBirthGroupFlow {
        internal static void ClearBirthGroupState$($birthReset.ParameterList) { $((ResetCalls $birthReset) -join ' ') }
    }
    public class EtgMultiplayerPlugin {
        $(Member $syncPlugin 'projectilesState')
        internal struct ProjectileBirthHost {
            $(Member $birthPort 'owner')
            $(Member $birthPort 'ProjectileBirthHost')
            $(Member $birthPort 'State')
        }
        $clearBirth
        void ClearProjectileState() { $((ResetCalls (Member $syncPlugin 'ClearProjectileState')) -join ' ') }
        static void Expect(bool ok,string label) { if (!ok) throw new System.Exception(label); }
        static int Field(ProjectileCaptureLedgerCore c,string name) {
            return (int)c.GetType().GetField(name,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(c);
        }
        static void Defaults(EtgMultiplayerProjectilesState state,uint sequence) {
            var c = state.captureLedger;
            Expect(!c.HasHammer && !c.IsStatueBank(null) && !c.Scanning && !c.CreationDeferred, "capture defaults");
            Expect(!c.NeedsRemoveFlush(-1) && !c.TrapShotOpen && c.TrapShotStale &&
                Field(c,"trapModuleShotFrame")==-1 && Field(c,"trapModuleShotDepth")==0,"frame defaults");
            Expect(!c.TrapIndexCoolingDown && c.TrapIndexEntries==0 && c.SuppressedLogs==0, "index defaults");
            Expect(c.LateCaptures==0 && c.PrepareFailures==0 && c.LateCreateAttempts==0 &&
                c.TombstoneSkips==0 && state.projectileSnapshotShapeRejected==0 && state.projectileSequence==sequence, "counter defaults");
        }
        public static void Run() {
            var host = new EtgMultiplayerPlugin();
            var other = new EtgMultiplayerPlugin();
            var state = host.projectilesState;
            var c = state.captureLedger;
            Defaults(state,0);
            var bank = new AIBulletBank { hammer=new ForgeHammerController() };
            bank.statue = new BossStatuesController { bulletBank=bank };
            var empty = new AIBulletBank();
            c.InspectBank(bank); c.InspectBank(bank);
            Expect(bank.reads==2 && c.HasHammer && c.IsStatueBank(bank) && !c.IsStatueBank(empty), "bank cache");
            c.InspectBank(empty);
            Expect(!c.HasHammer && !c.IsStatueBank(bank), "bank change");
            c.InspectBank(bank);
            var pending = new List<uint>();
            for (uint i=0; i<64; i++) {
                bool full = c.QueuePlainRemove(4,i,pending);
                Expect(full==(i==63) && pending[(int)i]==i,"ordered plain removals / 64 limit");
            }
            Expect(!c.NeedsRemoveFlush(4) && c.NeedsRemoveFlush(5),"plain batch boundary");
            c.BeginScan(); c.RecordLateCapture(); c.EndScan();
            c.DeferCreation(); c.BeginPrepare();
            Expect(!c.Scanning && !c.CreationDeferred, "end scan / retry");
            c.BeginScan(); c.DeferCreation(); c.RecordPrepareFailure();
            Expect(c.Scanning && c.CreationDeferred && c.PrepareFailures==1 && c.LateCaptures==1, "capture");
            Expect(c.NextSequence()==1 && c.NextSequence()==2 && state.projectileSequence==2, "shared preincrement");
            c.RejectSnapshotShape(); c.RecordTombstoneSkip(); c.RecordLateCreateAttempt();
            Expect(state.projectileSnapshotShapeRejected==1 && c.TombstoneSkips==1 && c.LateCreateAttempts==1,"snapshot");
            Time.frameCount=8;
            c.BeginTrapShot(); c.BeginTrapShot();
            Expect(c.TrapShotOpen && !c.TrapShotStale && Field(c,"trapModuleShotDepth")==2,"nested");
            Time.frameCount++;
            Expect(c.TrapShotStale,"stale");
            c.EndTrapShot();
            Expect(!c.TrapShotOpen && Field(c,"trapModuleShotFrame")==-1,"end shot");
            c.BeginTrapShot();
            c.BeginTrapIndexScan(1f);
            var templates=new Dictionary<uint,Projectile> { {1,new Projectile()} };
            c.FinishTrapIndexScan(templates); templates.Clear();
            c.SuppressTrapLog(); c.SuppressTrapLog();
            Expect(c.TrapIndexCoolingDown && c.TrapIndexEntries==1 && c.SuppressedLogs==2,"trap sample");
            Defaults(other.projectilesState,0);
            Time.unscaledTime=1f;
            Expect(!c.TrapIndexCoolingDown,"cooldown boundary");
            Time.unscaledTime=0f;
            c.ClearBank();
            Expect(!c.HasHammer && !c.IsStatueBank(bank) && c.Scanning && c.CreationDeferred,"bank before flags");
            c.InspectBank(bank);
            Expect(bank.reads==6,"bank invalidation");
            host.ClearProjectileState();
            Defaults(state,2);
            Expect(!c.IsStatueBank(bank) && c.NextSequence()==3 && other.projectilesState.captureLedger.NextSequence()==1,"floor isolation");
            c.InspectBank(bank);
            Expect(bank.reads==8,"floor invalidates bank");
        }
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W3-04 Roslyn=$($files.Count) stateFields=$direct privateFields=$($fields.Count) externalWrites=0 ref/out=0 mutableEscapes=0 getters=2 negatives=$($negative.Count) C#5 defaults isolation bank reset-order trap sequence"
