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
# The old native fixture flattens state into the plugin. Bind its legacy field names
# to the current capture core, and compile the shipping journal policy, not a copy.
function Add-CurrentGoopProjection($source, $out, $fixture, $selection, $observedAdd, $typed) {
    $nl = [Environment]::NewLine
    $opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
    $defines = @()
    if ($observedAdd) { $defines += 'GOOP_OBSERVED_ADD' }
    if ($typed) { $defines += 'GOOP_TYPED_ADAPTER' }
    if ($NativeTransformSource) { $defines += 'GOOP_TRANSFORM_TIMERS' }
    $opts = $opts.WithPreprocessorSymbols([string[]]$defines)
    $types = @{}
    $candidates = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($file in (Get-ChildItem -LiteralPath $source -Recurse -File -Filter 'EtgMultiplayerGoop*.cs')) {
        if ($file.Name -match 'GunGoop|Ingress|Trails|Wire') { continue }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file.FullName), $opts)
        foreach ($type in $tree.GetRoot().Members.Members) {
            $typeName = $type.Identifier.ValueText
            if (!$typeName -or !$type.Members) { continue }
            if ($typeName -ne 'EtgMultiplayerPlugin') { $types[$typeName] = @($types[$typeName]) + @($type.Members) }
            if ($typeName -notin 'EtgMultiplayerPlugin','EtgMultiplayerGoopState') { continue }
            foreach ($member in $type.Members) {
                foreach ($name in @($member.Identifier.ValueText) + @($member.Declaration.Variables.Identifier.ValueText)) {
                    if (!$name) { continue }
                    $candidates[$name] = @($candidates[$name]) + @($member)
                }
            }
        }
    }
    $core = @($types['GoopCaptureReplayCore'] | Where-Object { $_ })
    $policy = @($types['GoopLiveJournalPolicy'] | Where-Object { $_.Identifier.ValueText -cin 'Record','Append','RecordCell','BuildOps','RemainingTicks' })
    if (!$core.Count -or $policy.Count -ne 5) { throw 'Incomplete capture core/journal projection' }
    $port = @($candidates['GoopLiveJournalPort'] | Where-Object { $_ })
    if ($port.Count -ne 1) { throw 'Missing or ambiguous live journal port' }
    $portNames = 'host','GoopLiveJournalPort','State','HostTick','Friendly','CutActive','LiveLimit',
        'JournalCapacity','PruneSlack','MinimumLiveTicks','Revision','IsTransform','TransformLifespan','NoteCutMutation','ChargeRepair'
    $portMembers = @($port[0].Members | Where-Object {
        $_.Identifier.ValueText -cin $portNames -or $_.Declaration.Variables.Identifier.ValueText -cin $portNames
    })
    if ($portMembers.Count -ne $portNames.Count) { throw 'Incomplete live journal port projection' }
    $fixtureText = [IO.File]::ReadAllText($fixture)
    $fixtureTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixtureText, $opts)
    $fixturePlugin = @($fixtureTree.GetRoot().Members.Members | Where-Object Identifier -ne $null |
        Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })[0]
    $declared = [Collections.Generic.Dictionary[string,bool]]::new([StringComparer]::Ordinal)
    $fixtureBindings = [Collections.Generic.List[string]]::new()
    $coreFields = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($node in $core) {
        foreach ($variable in $node.Declaration.Variables) {
            if ($null -ne $variable.Identifier) { $coreFields[$variable.Identifier.ValueText] = $node.Declaration.Type.ToString() }
        }
    }
    foreach ($node in ($fixturePlugin.Members | Sort-Object { $_.SpanStart } -Descending)) {
        if ($node.Identifier.ValueText -ceq 'SetFriendlyGoopCell') {
            # Replace the legacy native-boundary no-op with the real ownership member.
            $fixtureText = $fixtureText.Remove($node.SpanStart, $node.Span.Length)
            continue
        }
        if ($node.Identifier.ValueText) { $declared[$node.Identifier.ValueText] = $true }
        if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { continue }
        $kept = @()
        foreach ($variable in $node.Declaration.Variables) {
            $name = $variable.Identifier.ValueText
            $declared[$name] = $true
            if (!$coreFields.ContainsKey($name)) { $kept += $variable.ToString(); continue }
            $fixtureBindings.Add(('private {0} {1} {{ get {{ return Capture.{1}; }} set {{ Capture.{1} = value; }} }}' -f $coreFields[$name],$name))
        }
        if ($kept.Count -eq $node.Declaration.Variables.Count) { continue }
        $replacement = if ($kept.Count) {
            "$($node.Modifiers) $($node.Declaration.Type) $($kept -join ', ');"
        } else { '' }
        $fixtureText = $fixtureText.Remove($node.SpanStart, $node.Span.Length).Insert($node.SpanStart, $replacement)
    }
    # Trim only unrelated cache/transport methods from the core projection.
    $coreBody = @(foreach ($node in $core) {
        if ($node.Identifier.ValueText -cin 'PrepareDefinitions','BroadcastDefinitions','SendDefinitions') { continue }
        $body = $node.ToString()
        # Test-only access to seed and inspect the actual replay/suppression state.
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $body = $body -creplace '^private ', 'internal '
        }
        $body
    })
    $extra = Get-GoopCausalityProjection $source
    # Reuse the fixture's native definitions; ownership is the real replay guard.
    $fixtureText = $fixtureText.Replace('public static DeadlyDeadlyGoopManager Current;', @"
public static DeadlyDeadlyGoopManager Current;
    public static Dictionary<IntVector2, DeadlyDeadlyGoopManager> allGoopPositionMap {
        get {
            var owners = new Dictionary<IntVector2, DeadlyDeadlyGoopManager>();
            foreach (var manager in Managers)
                foreach (var cell in manager.cells.Keys) owners[cell] = manager;
            return owners;
        }
    }
"@)
    # The existing four-class source contract and its missing-ignite negative
    # still read the actual adapter span; only rebind their expected tokens.
    $fixtureText = $fixtureText.Replace(
        '"bool complete = goopCellInjectedAdd > 0 && goopCellInjectedRemove > 0"',
        '"bool complete = goopState.goopCellInjectedAdd > 0 && goopState.goopCellInjectedRemove > 0"').Replace(
        '"&& goopCellInjectedIgnite > 0"', '"&& goopState.goopCellInjectedIgnite > 0"').Replace(
        '"&& goopCellInjectedForceClear > 0"', '"&& goopState.goopCellInjectedForceClear > 0"')
    $declared['goopState'] = $true
    $declared['GoopNativeCellData'] = $true
    $declared['GoopCellComparer'] = $true
    $declared['GoopReadAddRefresh'] = $true
    $declared['Causality'] = $true
    $declared['GoopCellCausalityState'] = $true
    if ($typed) { $declared['goopNativeAdapterReady'] = $true }
    $policyBody = ($policy -join $nl).Replace('GoopDefinitionCatalog.IndexFor(goopState, ', 'goopState.GoopDefinitionIndexFor(')
    $nested = @(
        "private sealed class GoopCaptureReplayCore {$nl$($coreBody -join $nl)$nl}",
        "private struct GoopLiveJournalPort {$nl$($portMembers -join $nl)$nl}",
        "private static class GoopLiveJournalPolicy {$nl$policyBody$nl}",
        'private readonly GoopCaptureReplayCore Capture = new GoopCaptureReplayCore();',
        'private EtgMultiplayerPlugin goopState { get { return this; } }',
        $extra
    ) + @($fixtureBindings.ToArray())
    # Select the current source owners; use existing fixture declarations only at its
    # native/session boundaries. Never silently omit a required historical member.
    $pending = [Collections.Generic.Queue[string]]::new()
    foreach ($file in $selection.Keys) {
        foreach ($name in $selection[$file]) {
            if ($coreFields.ContainsKey($name)) {
                if (!$declared[$name]) {
                    $nested += ('private {0} {1} {{ get {{ return Capture.{1}; }} set {{ Capture.{1} = value; }} }}' -f $coreFields[$name],$name)
                    $declared[$name] = $true
                }
                continue
            }
            $pending.Enqueue($name)
        }
    }
    foreach ($name in 'CanCaptureGoopCell','ShouldObserveGoopPosition','TryReadGoopCaptureRefresh',
        'SetGoopCaptureCellOwner','ObserveGoopCaptureFlood','SetFriendlyGoopCell','FriendlyGoopReplayGuardCore','friendlyGoopReplayGuard') { $pending.Enqueue($name) }
    $seenNames = [Collections.Generic.Dictionary[string,bool]]::new([StringComparer]::Ordinal)
    $seenNodes = [Collections.Generic.HashSet[object]]::new()
    $picked = [Collections.Generic.List[string]]::new()
    function Queue-GoopReferences([string]$body) {
        foreach ($word in [regex]::Matches($body, '\b(?:[a-zA-Z]*[Gg]oop\w+|Goop\w+)\b')) {
            $name = $word.Value
            if ($candidates.ContainsKey($name) -and !$declared.ContainsKey($name) -and !$seenNames.ContainsKey($name)) { $pending.Enqueue($name) }
        }
    }
    Queue-GoopReferences ($nested -join $nl)
    while ($pending.Count) {
        $name = $pending.Dequeue()
        if ($seenNames.ContainsKey($name)) { continue }
        $seenNames[$name] = $true
        $nodes = @($candidates[$name] | Where-Object { $_ })
        if ($declared.ContainsKey($name) -and $name -ne 'GoopReadAddRefresh') { continue }
        if ($name -in 'GoopLiveJournalPort','GoopCellCausalityState') { continue }
        if (!$nodes.Count) { throw "Missing current fixture member: $name" }
        if ($nodes.Count -gt 1) {
            $hostNodes = @($nodes | Where-Object { $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
            if ($hostNodes.Count) { $nodes = $hostNodes }
        }
        foreach ($node in $nodes) {
            if (!$seenNodes.Add($node)) { continue }
            $body = $node.ToString()
            if ($name -eq 'GoopReadAddRefresh') { $body = $body.Replace('private static bool GoopReadAddRefresh(', 'private static bool ReadFixtureGoopRefresh(') }
            $picked.Add($body)
            Queue-GoopReferences $body
        }
    }
    $projection = 'using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using System.Text; using UnityEngine;' + $nl +
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $nl + (($nested + @($picked.ToArray())) -join $nl) + $nl + '} }'
    $projection = $projection.Replace('EtgMultiplayerGoopState', 'EtgMultiplayerPlugin').Replace('Port port', 'GoopLiveJournalPort port').Replace('Port.', 'GoopLiveJournalPort.')
    [IO.File]::WriteAllText((Join-Path $out 'CurrentFixture.cs'), $fixtureText)
    $projection
}

if ($MyInvocation.InvocationName -eq '.') { return }

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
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
$coreSource = Resolve-EtgmSrc $source 'EtgMultiplayerGoopCaptureReplayCore.cs' -Optional
if (Test-Path -LiteralPath $coreSource) {
    if (!$standalone) { throw 'Current capture core requires current cell causality state' }
    [void](Get-GoopCausalityTypes $source 'EtgMultiplayerGoopCaptureReplayCore.cs')
    $projection = Add-CurrentGoopProjection $source $out $fixture $memberSelection $observedAdd $typed
    [IO.File]::WriteAllText($members, $projection)
    $fixture = Join-Path $out 'CurrentFixture.cs'
} else {
& $extractor -Source $source -Out $members -Usings @('System.Reflection', 'System.Collections') -Members $memberSelection
if ($standalone) {
    $extra = Get-GoopCausalityProjection $source
    [IO.File]::AppendAllText($members, "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private EtgMultiplayerPlugin goopState { get { return this; } } `n$extra`n} }`n")
}
if ($typed) {
    $projection = [IO.File]::ReadAllText($members).Replace('private static bool GoopReadAddRefresh(', 'private static bool ReadFixtureGoopRefresh(')
    [IO.File]::WriteAllText($members, $projection)
}
}
$arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', '/optimize+', '/target:exe',
    "/out:$exe",
    "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
    $wire, $members, $fixture, (Resolve-EtgmSrc $source 'EtgMultiplayerScopedNativeIterator.cs'),
    (Join-Path $PSScriptRoot '../../fixtures/GoopObservedAddFixture.cs'))
if ($NativeTransformSource) {
    $native = Join-Path $out 'NativeTransforms.cs'
    [IO.File]::WriteAllText($native, $NativeTransformSource)
    $arguments += '/define:GOOP_TRANSFORM_TIMERS', $native
    # Use the same offline credit ledger as the recovery suite. No sockets or Unity.
    foreach ($component in 'Protocol', 'ReliableStream', 'Transport', 'TransportPolicy', 'WorkScheduler', 'BaselineTransfer', 'GoopBaselineReceiptCore', 'GoopRepairWatermarkCore') {
        $arguments += Resolve-EtgmSrc $source "EtgMultiplayer$component.cs"
    }
}
if (Test-Path (Resolve-EtgmSrc $source 'EtgMultiplayerGoopReplayTimingRules.cs' -Optional)) {
    $arguments += Resolve-EtgmSrc $source 'EtgMultiplayerGoopReplayTimingRules.cs'
}
if ($observedAdd) { $arguments += '/define:GOOP_OBSERVED_ADD' }
if ($typed) { $arguments += '/define:GOOP_TYPED_ADAPTER' }
if ([IO.File]::ReadAllText($productSource).Contains('goopCellAddFrame')) {
    $arguments += Join-Path $PSScriptRoot '../../fixtures/GoopLegacyCellCaptureFields.cs'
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
