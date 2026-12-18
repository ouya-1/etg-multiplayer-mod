param([switch]$ExpectCurrentFailure, [string]$SourceDirectory = '', [string]$OutputDirectory = '',
    [switch]$CaptureOnly, [string]$NativeTransformSource = '', [switch]$CausalityOnly)
# #254 per-cell goop capture suite: wire kinds 11-14, the four native capture hooks and their
# suppression matrix, the lifetime/journal invariant, the receiver's replay entries and the
# definition-free force-clear apply path.
#
# The product members under test are extracted verbatim from EtgMultiplayerGoop.cs by
# tools/extract_product_members.ps1, and EtgMultiplayerGoopWire.cs is compiled directly, so the
# suite validates the shipping bytes rather than a copied validator.  The native entries are
# stand-ins that invoke the product prefix/postfix pair exactly as the Harmony patches do.
#
# The #255 entry point supplies the selected native bodies to exercise real transform
# writes, including per-semaphore coroutine resumes, against this same apply path.
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName, [switch]$Optional) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($Optional -and $found.Count -eq 0) { return $direct }
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

# Historical harnesses flatten the plugin and its Goop state into one test type.
# Embed the real state, its owner field and the native cell lookup, not copies of their behavior.
function Get-GoopCausalityTypes([string]$source, [string]$leaf) {
    foreach ($lib in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') { Add-Type -Path (Join-Path $PSHOME "$lib.dll") }
    $path = Resolve-EtgmSrc $source $leaf
    $opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $opt)
    if ($tree.GetRoot().ContainsDiagnostics) { throw "Invalid C#5 fixture input: $path" }
    $tree.GetRoot().Members[0].Members
}
function Get-GoopCausalityProjection([string]$source) {
    $types = @(Get-GoopCausalityTypes $source 'EtgMultiplayerGoopCausality.cs')
    $state = @($types | Where-Object { $_.Identifier.ValueText -ceq 'GoopCellCausalityState' })
    $box = @($types | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerGoopState' })
    $owner = @($box.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'Causality' })
    $native = Get-GoopCausalityTypes $source 'EtgMultiplayerGoopNativeAdapter.cs'
    $read = @($native.Members | Where-Object { $_.Identifier.ValueText -ceq 'GoopNativeCellData' })
    if ($state.Count -ne 1 -or $owner.Count -ne 1 -or $read.Count -ne 1) { throw 'Incomplete cell causality projection' }
    ($state[0].ToString(), $owner[0].ToString(), $read[0].ToString()) -join [Environment]::NewLine
}
if ($MyInvocation.InvocationName -eq '.') { return }

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path $PSScriptRoot -Parent
# Standalone memory-only entry for cell provenance, including both emitted Harmony write witnesses.
if ($CausalityOnly) {
    $source = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
    $unit = [IO.File]::ReadAllText((Resolve-EtgmSrc $source 'EtgMultiplayerGoopCausality.cs'))
    $adapter = Get-GoopCausalityTypes $source 'EtgMultiplayerGoopNativeAdapter.cs'
    $hooks = Get-GoopCausalityTypes $source 'EtgMultiplayerGoopCaptureHooks.cs'
    $parts = @($adapter.Members | Where-Object { $_.Identifier.ValueText -cin 'GoopNativeCells','GoopNativeCellData' -or
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'goopNativeAdapterReady' -or
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'GoopCellComparer' })
    $parts += @($hooks.Members | Where-Object { $_.Identifier.ValueText -ceq 'AddGoopCausalWriteWitnesses' })
    if ($parts.Count -ne 5) { throw 'Missing or ambiguous native/IL projection' }
    $fixture = @'
namespace HarmonyLib {
    public sealed class CodeInstruction {
        public OpCode opcode; public object operand;
        public CodeInstruction(OpCode opcode, object operand=null) { this.opcode=opcode; this.operand=operand; }
        public bool Calls(MethodInfo method) { return (opcode==OpCodes.Call || opcode==OpCodes.Callvirt) && Equals(operand,method); }
    }
    public static class AccessTools {
        public static MethodInfo Method(Type t,string name) { return t.GetMethod(name); }
        public static MethodInfo Method(Type t,string name,Type[] args) { return t.GetMethod(name,args); }
        public static FieldInfo Field(Type t,string name) { return t.GetField(name); }
    }
}
namespace EtgMultiplayer {
    public struct IntVector2 { public int x,y,tag; }
    public sealed class IntVector2EqualityComparer : IEqualityComparer<IntVector2> {
        public bool Equals(IntVector2 a,IntVector2 b) { return a.x==b.x && a.y==b.y; }
        public int GetHashCode(IntVector2 c) { return c.x*397^c.y; }
    }
    public class DeadlyDeadlyGoopManager {
        public sealed class GoopPositionData {
            public int lastSourceID, other;
            public override bool Equals(object o) { return o is GoopPositionData; }
            public override int GetHashCode() { return 0; }
        }
        public Dictionary<IntVector2,GoopPositionData> m_goopedCells =
            new Dictionary<IntVector2,GoopPositionData>(EtgMultiplayerPlugin.GoopCellComparer);
        public void SetDirty(IntVector2 cell) {} public void Other(IntVector2 cell) {}
        public override bool Equals(object o) { return o is DeadlyDeadlyGoopManager; }
        public override int GetHashCode() { return 0; }
    }
    public partial class EtgMultiplayerPlugin {
        static EtgMultiplayerPlugin Instance;
        readonly EtgMultiplayerGoopState goopState = new EtgMultiplayerGoopState();
        bool goopNativeInstalling;
        /*NATIVE_AND_IL*/
        static int checks;
        static void Check(bool ok,string test) { if (!ok) throw new Exception(test); checks++; }
        public static int ProbeCausality() {
            var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
            var s=a.goopState.Causality; var m=new DeadlyDeadlyGoopManager(); var other=new DeadlyDeadlyGoopManager();
            var cell=new IntVector2{x=3,y=4}; var equal=new IntVector2{x=3,y=4,tag=17}; bool state;
            var resident=new DeadlyDeadlyGoopManager.GoopPositionData();
            m.m_goopedCells[cell]=resident; other.m_goopedCells[cell]=resident;
            Check(s.OpId==0 && !s.Creating && !ReferenceEquals(s,b.goopState.Causality),"fresh instance state");
            Check(GoopCausalAddPrefix(cell) && GoopCausalRemovePrefix(cell,out state) && state,"absent plugin allows native");
            GoopCausalAddWritten(m,cell); GoopCausalRemovePostfix(m,cell,true); GoopCausalClearPostfix();
            Instance=a; s.OpId=9; s.Creating=true;
            GoopCausalAddWritten(m,cell); goopNativeAdapterReady=true;
            Check(!s.HasNewerCreation(cell,8),"unready adapter cannot attribute");
            s.Creating=false; GoopCausalAddWritten(m,cell);
            Check(!s.HasNewerCreation(cell,8),"noncreation cannot attribute");
            s.Creating=true; a.goopNativeInstalling=true; GoopCausalAddWritten(m,cell);
            Check(!s.HasNewerCreation(cell,8),"installer cannot attribute");
            a.goopNativeInstalling=false; m.m_goopedCells.Remove(cell); GoopCausalAddWritten(m,cell);
            m.m_goopedCells[cell]=null; GoopCausalAddWritten(m,cell); m.m_goopedCells[cell]=resident;
            Check(!s.HasNewerCreation(cell,8),"missing and null cells cannot attribute");
            GoopCausalAddWritten(m,cell);
            Check(s.HasNewerCreation(equal,8) && !s.HasNewerCreation(equal,9) && !s.HasNewerCreation(equal,10),"shared comparer and strict ID");
            Check(!b.goopState.Causality.HasNewerCreation(cell,0),"per-instance provenance");
            s.OpId=8;
            Check(!GoopCausalAddPrefix(equal) && !GoopCausalRemovePrefix(equal,out state) && !state,"older add/remove suppressed");
            GoopCausalRemovePrefix(equal,out state); GoopCausalRemovePostfix(m,equal,state);
            Check(s.HasNewerCreation(equal,8),"skipped removal retains record");
            GoopCausalRemovePostfix(other,equal,true);
            Check(s.HasNewerCreation(equal,8),"equal-looking but different manager cannot retire");
            s.Creating=false; Check(GoopCausalAddPrefix(equal) && !GoopCausalRemovePrefix(equal,out state),"ordinary add is independent");
            s.OpId=0; Check(GoopCausalRemovePrefix(equal,out state) && state,"zero-ID native remove allowed");
            GoopCausalRemovePostfix(m,equal,state);
            Check(!s.HasNewerCreation(cell,0),"real removal retired entry even with same native data");
            s.OpId=9; s.Creating=true; GoopCausalAddWritten(m,cell);
            m.m_goopedCells[cell]=new DeadlyDeadlyGoopManager.GoopPositionData();
            Check(!s.HasNewerCreation(equal,8),"replacement data is not the original object");
            m.m_goopedCells[cell]=resident;
            Check(!s.HasNewerCreation(equal,8),"stale record evicted on replacement");
            GoopCausalAddWritten(m,cell); m.m_goopedCells.Remove(cell);
            Check(!s.HasNewerCreation(equal,8),"absent native cell evicts record");
            m.m_goopedCells[cell]=resident; GoopCausalAddWritten(m,cell);
            GoopCausalClearPostfix(); Check(!s.HasNewerCreation(cell,0) && s.Creating && s.OpId==9,"clear cells, not replay scope");

            var manager=typeof(DeadlyDeadlyGoopManager); var data=typeof(DeadlyDeadlyGoopManager.GoopPositionData);
            var written=typeof(EtgMultiplayerPlugin).GetMethod("GoopCausalAddWritten");
            var input=new[]{new CodeInstruction(OpCodes.Nop),new CodeInstruction(OpCodes.Stfld,data.GetField("other")),
                new CodeInstruction(OpCodes.Stfld,data.GetField("lastSourceID")),new CodeInstruction(OpCodes.Call,manager.GetMethod("Other")),
                new CodeInstruction(OpCodes.Callvirt,manager.GetMethod("SetDirty")),new CodeInstruction(OpCodes.Ret)};
            var output=new List<CodeInstruction>(GoopCausalAddTranspiler(input));
            Check(output.Count==input.Length+6,"exactly two IL witnesses");
            int j=0;
            for (int i=0;i<input.Length;i++) {
                Check(ReferenceEquals(output[j++],input[i]),"original IL instruction identity and order");
                if (i==2 || i==4) Check(output[j++].opcode==OpCodes.Ldarg_0 && output[j++].opcode==OpCodes.Ldarg_1 &&
                    output[j].opcode==OpCodes.Call && Equals(output[j++].operand,written),"manager and cell sent after actual write");
            }
            return checks;
        }
    }
}
'@
    $fixture = $fixture.Replace('/*NATIVE_AND_IL*/', ($parts -join [Environment]::NewLine))
    Add-Type -CompilerOptions '/langversion:5' -TypeDefinition ($unit + [Environment]::NewLine + $fixture)
    $count = [EtgMultiplayer.EtgMultiplayerPlugin]::ProbeCausality()
    Write-Output "GOOP_CAUSALITY PASS C#5 checks=$count nativeUnityExecution=false memoryOnly=true"
    return
}
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path ([IO.Path]::GetTempPath()) ('goop-cell-capture-' + [guid]::NewGuid().ToString('N')) }
if (Test-Path -LiteralPath $out) { throw 'Output directory already exists' }
New-Item -ItemType Directory -Path $out | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "COMPILER_BINDING: not found: $csc" }
$extractor = Join-Path $project 'tools/extract_product_members.ps1'
$source = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
$wire = Resolve-EtgmSrc $source 'EtgMultiplayerGoopWire.cs'
$fixture = Join-Path $PSScriptRoot 'GoopCellCaptureTests.cs'
$members = Join-Path $out 'ProductMembers.cs'
$exe = Join-Path $out 'GoopCellCaptureTests.exe'
$framework = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319"
# The static assertions read these product sources at run time: argv[0] Goop.cs (retry span) and
# argv[1] the native adapter (the four-class done contract).
$productPaths = & $extractor -Source $source -Domain Goop -PathsOnly
# The fixture also checks hook text on disk. Give it the same complete current domain.
$productSource = Join-Path $out 'GoopDomain.txt'
[IO.File]::WriteAllText($productSource, (& $extractor -Source $source -Domain Goop))
$adapterSource = Resolve-EtgmSrc $source 'EtgMultiplayerGoopNativeAdapter.cs'

$memberSelection = @{
    'EtgMultiplayerGoop.cs' = @(
        'GoopPublishAllowed', 'GoopRecord', 'GoopAppend', 'GoopRecordCell',
        'GoopCellAuthorityHost', 'GoopCellCaptureGate', 'GoopPlayerStepAllowed', 'GoopApplyPlayerStep',
        'GoopPrimitivePrefix', 'GoopPrimitiveExit', 'GoopTransformPrefix', 'GoopTransformExit',
        'GoopTransformCirclePrefix', 'goopPrimitiveChanged', 'GoopPrimitiveBurnOutcome', 'goopPrimitiveBurnEvidence',
        'GoopOp', 'goopGlobalClearWatermark', 'goopSuspendedHostFloods', 'goopPublishingFlood', 'GoopObserveHostFlood',
        'goopFloodPool', 'ResetGoopFloods',
        'GoopHostRequestSlots', 'goopDeferredLiveFrom', 'GoopLiveLimit', 'goopFreeCells',
        'goopProactiveCutPending', 'goopProactiveCutAt', 'goopProactiveCutFloor',
        'GoopCellRefreshKey', 'goopCellRefreshSentAt',
        'goopCellRefreshExpiry', 'GoopCellRefreshCooldownSeconds', 'ShouldThrottleGoopCellRefresh',
        'GoopCirclePostfix', 'GoopRingPostfix', 'GoopLinePostfix', 'GoopRectPostfix',
        'GoopRemoveCirclePostfix', 'GoopTransformPostfix', 'GoopTransformLinePostfix', 'GoopTransformKind',
        'GoopAddPointsPrefix', 'GoopAddPointsPostfix', 'GoopAddPositionPrefix', 'GoopAddPositionPostfix',
        'goopTimedRectScope',
        'GoopRemovePositionPrefix', 'GoopRemovePositionPostfix',
        'GoopForceClearPrefix', 'GoopForceClearPostfix', 'GoopIgniteCellPrefix', 'GoopIgniteCellPostfix',
        'ApplyGoopOp', 'IsGoopOpApplied', 'MarkGoopOpApplied', 'GoopAgeReplayedOp',
        'IsGoopTransformKind', 'IsGoopIgniteKind', 'GoopTransformLifespanSeconds', 'GoopAgeTransformOp',
        'GoopTickClock', 'goopClock', 'goopHostTick',
        'GoopTransformTiming', 'GoopTransformFlood', 'goopTransformTiming', 'goopTransformFlood',
        'goopTransformGeneration', 'goopTransformTimerHooksReady', 'GoopRecursiveElectrifyPostfix',
        'GoopFreezeCellPrefix', 'GoopFreezeCellPostfix', 'GoopMinimumLiveTicks', 'RemainingTicks',
        'BuildGoopOps', 'goopOpWireScratch', 'SanitizeGoopFadePeriod', 'IsFiniteGoopCell')
    'EtgMultiplayerGoopBaseline.cs' = @('QueueGoopProactiveCutOffer', 'GoopChargeRepair', 'goopChargeRepairs',
        'GoopChargeRepairFor', 'QueueGoopChargeRepair')
}
if (!$NativeTransformSource) {
    # The transform fixture already extracts these phases for the full installer.
    $memberSelection['EtgMultiplayerGoopBaseline.cs'] += 'clientGoopBaselinePhase', 'GoopBaselinePhaseIdle',
        'GoopBaselinePhaseCommitting', 'GoopBaselinePhaseInstalling'
}
$causality = Resolve-EtgmSrc $source 'EtgMultiplayerGoopCausality.cs' -Optional
$standalone = (Test-Path -LiteralPath $causality) -and [IO.File]::ReadAllText($causality).Contains('internal sealed class GoopCellCausalityState')
if ($standalone) {
    $memberSelection['EtgMultiplayerGoopCausality.cs'] = @('GoopCausalAddPrefix')
} elseif (Test-Path -LiteralPath $causality) {
    $memberSelection['EtgMultiplayerGoopCausality.cs'] = @('goopApplyingOpId', 'goopApplyingCreation',
        'GoopCellCreation', 'goopCellCreations', 'GoopHasNewerCellCreation', 'GoopCausalAddPrefix')
}
$observedAdd = [IO.File]::ReadAllText($productSource).Contains('struct GoopAddObservation')
$typed = [IO.File]::ReadAllText($adapterSource).Contains('goopNativeAdapterReady')
if ($observedAdd) {
    $memberSelection['EtgMultiplayerGoop.cs'] += 'GoopAddObservation', 'goopAddObservation', 'GoopAddObservationHook',
        'GoopObserveAddCreation', 'GoopObserveAddRefresh', 'GoopAddChanged'
    $memberSelection['EtgMultiplayerGoopNativeAdapter.cs'] = @('GoopNativeAddRefresh')
    if ($typed) { $memberSelection['EtgMultiplayerGoopNativeAdapter.cs'] += 'GoopReadAddRefresh' }
}
$memberSelection['EtgMultiplayerGoopNativeAdapter.cs'] += 'GoopTransformWrite', 'GoopNativeCells',
    'GoopNativeLightCell', 'GoopNativeTryReadLight', 'goopNativeReads', 'GoopReplayCellAdd',
    'GoopReplayCellIgnite', 'GoopNativeCellState', 'GoopNativeCellExists', 'MarkGoopCellDirty'
if ($NativeTransformSource) {
    # The receiver drains via the shipping batch adapter (all overloads).
    $memberSelection['EtgMultiplayerGoopNativeAdapter.cs'] += 'GoopNativeRestoreBatch', 'GoopNativeChunkKey',
        'GoopNativeCollectCells', 'GoopNativeRemoveCell', 'goopNativeSweepRemoves', 'goopNativeBlockCells',
        'goopNativeInstalls', 'goopNativeInstallMsPeak', 'goopNativeInstallMsTotal'
}
& $extractor -Source $source -Out $members -Usings @('System.Reflection', 'System.Collections') -Members $memberSelection
if ($standalone) {
    $extra = Get-GoopCausalityProjection $source
    [IO.File]::AppendAllText($members, "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private EtgMultiplayerPlugin goopState { get { return this; } } `n$extra`n} }`n")
}
if ($typed) {
    $projection = [IO.File]::ReadAllText($members).Replace('private static bool GoopReadAddRefresh(', 'private static bool ReadFixtureGoopRefresh(')
    [IO.File]::WriteAllText($members, $projection)
}
$arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', '/optimize+', '/target:exe',
    "/out:$exe",
    "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
    $wire, $members, $fixture, (Resolve-EtgmSrc $source 'EtgMultiplayerScopedNativeIterator.cs'),
    (Join-Path $PSScriptRoot 'fixtures/GoopObservedAddFixture.cs'))
if ($NativeTransformSource) {
    $native = Join-Path $out 'NativeTransforms.cs'
    [IO.File]::WriteAllText($native, $NativeTransformSource)
    $arguments += '/define:GOOP_TRANSFORM_TIMERS', $native
    # Use the same offline credit ledger as the recovery suite. No sockets or Unity.
    foreach ($component in 'Protocol', 'ReliableStream', 'Transport', 'TransportPolicy', 'WorkScheduler', 'BaselineTransfer') {
        $arguments += Resolve-EtgmSrc $source "EtgMultiplayer$component.cs"
    }
}
if (Test-Path (Resolve-EtgmSrc $source 'EtgMultiplayerGoopReplayTimingRules.cs' -Optional)) {
    $arguments += Resolve-EtgmSrc $source 'EtgMultiplayerGoopReplayTimingRules.cs'
}
if ($observedAdd) { $arguments += '/define:GOOP_OBSERVED_ADD' }
if ($typed) { $arguments += '/define:GOOP_TYPED_ADAPTER' }
if ([IO.File]::ReadAllText($productSource).Contains('goopCellAddFrame')) {
    $arguments += Join-Path $PSScriptRoot 'fixtures/GoopLegacyCellCaptureFields.cs'
}
$compile = @(& $csc $arguments 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
if ($compileExit -ne 0) { $compile | Write-Output; throw "COMPILATION_FAILED: exit=$compileExit" }
$runArguments = @($productSource, $adapterSource)
if ($CaptureOnly) { $runArguments += '--capture-only' }
if ($NativeTransformSource) { $runArguments += '--transform-only' }
$runLines = @(& $exe @runArguments 2>&1)
$runExit = $LASTEXITCODE
$runLines | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$runLines | ForEach-Object { [Console]::WriteLine($_) }
$result = [ordered]@{
    status = if (($runExit -eq 0) -ne [bool]$ExpectCurrentFailure) { 'PASS' } else { 'FAIL' }
    nativeUnityExecution = $false
    productMembersExtracted = $true
    expectCurrentFailure = [bool]$ExpectCurrentFailure
    compileExit = 0
    runExit = $runExit
    source = @($wire, $productSource, $adapterSource, $fixture, $members, $PSCommandPath, $extractor, $csc) + $productPaths
    command = @($csc) + $arguments
    runCommand = @($exe) + $runArguments
    failures = @($runLines | Where-Object { $_ -match '^FAIL ' }).Count
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "GOOP_CELL_CAPTURE_RESULT $out status=$($result.status) exit=$runExit"
if ($result.status -ne 'PASS') { exit 1 }
exit 0
