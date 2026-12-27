#requires -Version 7.0
# Dot-source only for the in-memory C#5 fixture helpers used by related regressions.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$c1Options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
# Adapter for the same two floor/index fixture units used by both entry points.
# Keep the extracted product methods unchanged; take their new predicates from production.
function Add-C1FloorTrapInputs([string[]]$Texts, [string]$SourceRoot) {
    $basic = 'public class BasicTrapController : BraveBehaviour {'
    if (@($Texts | Where-Object { $_.Contains($basic) }).Count -ne 1) { throw 'Missing or ambiguous floor trap fixture unit' }
    foreach ($unit in $Texts) {
        $unit.Replace($basic, 'public class ProjectileTrapController : BasicTrapController {} ' + $basic +
            ' public enum TriggerMethod { Timer, Other } public TriggerMethod triggerMethod; public bool triggerOnBlank; public UnityEngine.Vector2 CenterPoint() { return transform.position; }')
    }
    $requests = [IO.File]::ReadAllText((Get-C1Source $SourceRoot 'EtgMultiplayerEnvironmentRequests.cs'))
    $hooks = [IO.File]::ReadAllText((Get-C1Source $SourceRoot 'EtgMultiplayerEnvironmentNativeHooks.cs'))
    $scene = [IO.File]::ReadAllText((Get-C1Source $SourceRoot 'EtgMultiplayerEnvironmentSceneObjects.cs'))
    $environment = [IO.File]::ReadAllText((Get-C1Source $SourceRoot 'EtgMultiplayerEnvironment.cs'))
    $views = [IO.File]::ReadAllText((Get-C1Source $SourceRoot 'EtgMultiplayerEnvironmentReplayViews.cs'))
    $receive = Get-C1Members $views 'HandleEnvironmentState'
    $statements = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($receive).Body.Statements
    $cleanup = @($statements |
        Where-Object { $_.ToString().Contains('ClearPendingEnvironmentRequestsForObject') -and $_.Condition.ToString().Contains('EnvironmentAlive') })
    if ($cleanup.Count -ne 1) { throw 'Missing environment state receipt handling' }
    # Include the local predicates referenced by the production receipt condition.
    $condition = $cleanup[0].Condition.DescendantTokens().ValueText
    $predicates = foreach ($statement in $statements) {
        if ($statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
            $statement.Declaration.Type.ToString() -ceq 'bool' -and
            $condition -ccontains $statement.Declaration.Variables[0].Identifier.ValueText) { $statement.ToString() }
    }
    $rules = @(
        Get-C1Members ([IO.File]::ReadAllText((Get-C1Source $SourceRoot 'EtgMultiplayerChestPreview.cs'))) 'EnvironmentChestPreview'
        Get-C1Members $requests @('ModuleBlankInRange','ModuleRequestIsCurrent','SendEnvironmentTrapRequest','BuildEnvironmentTrapRequestPacket',
            'IsObsoleteChestOpen','DispatchEnvironmentRequest','RefillEnvironmentSendTokens','RegisterEnvironmentRequest','ClearPendingEnvironmentRequestsForObject',
            'TickEnvironmentRequests','TickEnvironmentSends','ClassifyEnvironmentRequest','HandleEnvironmentAck',
            'TryDecodeMineCartSwitchDirection','TryDecodeInvisibleBridgeGeneration','IsChestFuseStatus','EnvironmentChestFuseExploded')
        Get-C1Members $hooks @('MineCartSwitchCollisionPrefix','InteractableDoorIsOpen','InteractableDoorCanOpen','InteractableDoorInteractPrefix')
        Get-C1Members $scene @('FindSimpleSecretSwitch','ApplySimpleSecretSwitch','FindInteractableDoor','HasExactComplexTriggerOrBridge','HasExactSceneTrap',
            'PublishAlarmMushroomTriggered','TryStartCrushDoor','PublishTrapTriggered')
        Get-C1Members $environment @('MsgEnvironmentState','EnvironmentTrapRequest','ResolveEnvironmentTransaction','EnvironmentAlive',
            'EnvironmentChest','EnvironmentTriggered','ClientEnvironmentRequest','EnvironmentSendBurst','EnvironmentSendRatePerSecond',
            'PendingEnvironmentSendsCapacity','EnvironmentRequestRetryInterval','EnvironmentRequestWait','EnvironmentRequestResend',
            'EnvironmentRequestExpire','ChestRejectReason','EnvironmentDamaged','ChestEnd')
        'private void ReceiveState(int id, byte kind, byte status, byte[] packet) {' + ($predicates -join [Environment]::NewLine) + $cleanup[0].ToString() + '}'
    )
    foreach ($file in 'EtgMultiplayerEnvTransactionCursor.cs','EtgMultiplayerEnvironmentRefactorRules.cs','EtgMultiplayerTrapAndFuseRules.cs','EnvironmentWire.cs') {
        [IO.File]::ReadAllText((Get-C1Source $SourceRoot $file))
    }
    'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($rules -join [Environment]::NewLine) + '} }'
}
function New-C1Assembly([string[]]$Texts, [string[]]$Defines = @(), [string]$Main = '') {
    if ($Main -ceq 'EtgMultiplayer.ChestCarrySessionResetEntry') {
        $bridge = [IO.File]::ReadAllText((Get-C1Source $SourceDirectory 'EtgMultiplayerProjectileTrapBridge.cs'))
        $fields = Get-C1Members $bridge @('replayingModuleTrap','replayingModuleHash')
        $Texts += 'public class ProjectileTrapController : BasicTrapController {} namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($fields -join [Environment]::NewLine) + '} }'
    } elseif (@($Texts | Where-Object { $_.Contains('public class BasicTrapController : BraveBehaviour {') }).Count -eq 1) {
        $Texts = @(Add-C1FloorTrapInputs $Texts $source)
    }
    $options = $c1Options.WithPreprocessorSymbols($Defines)
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($s in $Texts) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $options)
    })
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($p in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($p)
    })
    $settings = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    if ($Main) { $settings = $settings.WithOutputKind([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName($Main) }
    $compile = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('C1_' + [guid]::NewGuid().ToString('N'), $trees, $refs, $settings)
    $buffer = [IO.MemoryStream]::new()
    try {
        $emit = $compile.Emit($buffer)
        if (!$emit.Success) {
            $errors = @($emit.Diagnostics | Where-Object Severity -eq Error)
            throw ($errors -join [Environment]::NewLine)
        }
        [Reflection.Assembly]::Load($buffer.ToArray())
    } finally { $buffer.Dispose() }
}
function Invoke-C1Main($Assembly, [string[]]$Arguments = @()) {
    $stdout = [IO.StringWriter]::new()
    $old = [Console]::Out
    $argv = if ($Assembly.EntryPoint.GetParameters().Length) { ,([object[]]@(,$Arguments)) } else { $null }
    try {
        [Console]::SetOut($stdout)
        $code = $Assembly.EntryPoint.Invoke($null, $argv)
        [pscustomobject]@{ exitCode=$code; stdout=$stdout.ToString(); timedOut=$false }
    } finally { [Console]::SetOut($old); $stdout.Dispose() }
}
function Get-C1Source([string]$Root, [string]$Leaf) {
    $file = @(Get-ChildItem -LiteralPath $Root -Recurse -File -Filter $Leaf)
    if ($file.Count -ne 1 -or ($file[0].Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Expected one plain source $Leaf" }
    $file[0].FullName
}
function Get-C1Members([string]$Text, [string[]]$Names) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text, $c1Options).GetRoot()
    if ($root.ContainsDiagnostics) { throw "Invalid C#5 input: $($root.GetDiagnostics())" }
    $members = @($root.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' } | ForEach-Object Members)
    $used = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $found = @($members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($found.Count -ne 1) { throw "Missing or ambiguous member: $name ($($found.Count))" }
        if ($used.Add($found[0].SpanStart)) { $found[0].ToString() }
    }
}
if ($MyInvocation.InvocationName -eq '.') { return }

$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$blanks = [IO.File]::ReadAllText((Get-C1Source $src 'EtgMultiplayerBlanks.cs'))
$core = [IO.File]::ReadAllText((Get-C1Source $src 'EtgMultiplayerEnvironmentAttributionCore.cs'))
$requests = [IO.File]::ReadAllText((Get-C1Source $src 'EtgMultiplayerEnvironmentRequests.cs'))
function Assert-C1Shape([string]$Text, [int]$Expected) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text, $c1Options).GetRoot()
    if ($root.ContainsDiagnostics) { throw 'C#5 parse errors' }
    $fields = @($root.Members.Members.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.Text -notcontains 'const' -and $_.Modifiers.Text -notcontains 'static'
    })
    if (@(foreach ($field in $fields) { $field.Declaration.Variables }).Count -ne $Expected) { throw 'Field count' }
    $owners = @($fields | Where-Object { $_.Declaration.Type.ToString() -ceq 'EnvironmentAttributionCore' })
    if ($owners.Count -ne [int]($Expected -gt 0) -or ($owners.Count -and $owners[0].ToString() -cne 'private readonly EnvironmentAttributionCore environmentAttribution = new EnvironmentAttributionCore();')) { throw 'Core owner' }
    foreach ($node in $root.DescendantNodes()) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and $node.Identifier.ValueText -cin 'environmentActorSlot','environmentActorExpiresAt') { throw 'Legacy field' }
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $node.Left.ToString() -match '\benvironmentAttribution\b') { throw 'Direct write' }
    }
}
Assert-C1Shape $blanks 55
Assert-C1Shape $requests 0
foreach ($mutation in @($blanks.Replace('readonly EnvironmentAttributionCore', 'EnvironmentAttributionCore'),
    $blanks.Replace('environmentAttribution.Set(0, Time.unscaledTime);','environmentAttribution.current = null;'),
    $blanks.Replace('environmentAttribution.Set(0, Time.unscaledTime);','environmentActorSlot = 0;'))) {
    try { Assert-C1Shape $mutation 55 } catch { continue }
    throw 'Structural negative control survived'
}
$trap = Get-C1Members $requests 'TryApplyQueuedEnvironmentTrapRequest'
$apply = Get-C1Members $requests 'ApplyEnvironmentRequest'
$local = Get-C1Members $blanks 'EmitLocalBlank'
if ($trap -cnotmatch '(?s)float now = Time.unscaledTime;.*environmentAttribution.Set\(request.slot, now\);.*ApplyEnvironmentTrapRequest\(' -or
    $apply -cnotmatch '(?s)environmentAttribution.Set\(slot, Time.unscaledTime\);.*EnvironmentFlipRequest.*EnvironmentChest' -or
    $local -cnotmatch 'environmentAttribution.Set\(0, Time.unscaledTime\);') { throw 'Attribution ordering' }
$members = Get-C1Members $blanks @('environmentAttribution','BlankEffectOutcome','ExecuteHostBlank','EnvironmentAttributionSlot')
$freeze = [IO.File]::ReadAllText((Get-C1Source $src 'EtgMultiplayerFreezeHits.cs'))
$members += Get-C1Members $freeze 'freezeHitAttribution'
$freezeTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($freeze,$c1Options).GetRoot()
$freezeCore = @($freezeTree.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'FreezeHitAttributionSlotCore' })
if ($freezeCore.Count -ne 1) { throw 'Missing freeze attribution core' }
$members += $freezeCore[0].ToString()
$harness = @'
using System;
namespace EtgMultiplayer {
public class EtgMultiplayerPlugin {
    static class Time { internal static float unscaledTime; }
    class PendingBlankReplay {
        internal int slot, center, radius, timeAtMaxRadius, capability;
        internal bool silent, breaksWalls, breaksObjects;
    }
    int scope = 8;
    BlankEffectOutcome outcome;
    static int checks;
    static void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
    int BeginEffectAttributionScope(int slot) { int old = scope; scope = slot; return old; }
    void EndEffectAttributionScope(int old) { scope = old; }
    BlankEffectOutcome ExecuteBlankEffect(int c,int r,int d,bool s,bool w,bool o,bool host,int cap,int slot) {
        Check(host && slot == 3 && freezeHitAttribution.Current == slot && scope == slot && EnvironmentAttributionSlot() == slot, "effect scope");
        return outcome;
    }
    public static int Run() {
        var a = new EtgMultiplayerPlugin();
        var b = new EtgMultiplayerPlugin();
        a.freezeHitAttribution.EnterSource(7);
        var state = a.environmentAttribution;
        Check(state.Capture().Slot == -1 && state.Capture().ExpiresAt == -1f, "initial");
        state.Set(0, 0f);
        Check(state.SlotAt(4f) == 0 && state.SlotAt(4.0000005f) == -1, "inclusive cutoff");
        Check(state.SlotAt(float.NaN) == 0 && state.SlotAt(3f) == 0, "non-destructive lookup");
        state.Set(-2, 5f);
        Check(state.SlotAt(5f) == -1, "negative slot");
        Check(b.EnvironmentAttributionSlot() == -1 && !object.ReferenceEquals(state,b.environmentAttribution), "isolation");
        foreach (BlankEffectOutcome result in Enum.GetValues(typeof(BlankEffectOutcome))) {
            state.Set(2, 1.25f);
            Time.unscaledTime = 4f;
            a.outcome = result;
            Check(a.ExecuteHostBlank(new PendingBlankReplay { slot=3 }) == result, "outcome");
            Check(a.freezeHitAttribution.Current == 7 && a.scope == 8, "scope restored");
            bool failed = result == BlankEffectOutcome.FailedBeforeEffect;
            Check(a.EnvironmentAttributionSlot() == (failed ? 2 : 3) && state.Capture().ExpiresAt == (failed ? 5.25f : 8f), "exact rollback or commit");
            Time.unscaledTime = 6f;
            Check(a.EnvironmentAttributionSlot() == (failed ? -1 : 3), "rollback must not renew");
        }
        return checks;
    }
'@
$assembly = New-C1Assembly @($core, ($harness + [Environment]::NewLine + ($members -join [Environment]::NewLine) + '}}'))
$count = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Run').Invoke($null,$null)
Write-Output "V8-C1 checks=$count failures=0 fields=55/0 negatives=3 CSharp5 CoreCLR"
