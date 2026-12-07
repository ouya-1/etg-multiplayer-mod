param([string]$Source = '',
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$ParserDirectory = $PSHOME)
# In-memory diagnostics for the client-arbitration compilation unit.
#
# This script reproduces the exact assembly the real runner
# (tests/test_projectile_reflection_client_authority.ps1) hands to csc -- the same
# seventeen product files, the same eight fixtures, the same Roslyn member
# extraction out of src/EtgMultiplayerProjectiles.cs, the same four libraries and
# the same 39 framework references resolved out of csc.rsp -- and then asks
# CSharpCompilation for its diagnostics. It writes nothing: no Emit, no csc, no
# exe, no scratch directory, no deletion. It exists so the semantic layer can be
# checked between two runs without spending a real execution permission.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path

$complete = @(foreach ($name in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerProjectileReflectionHandoff.cs', 'EtgMultiplayerProjectileReflectionObservation.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionAgunim.cs',
    'EtgMultiplayerProjectileReflectionNative.cs', 'EtgMultiplayerProjectileReflectionCallers.cs',
    'EtgMultiplayerProjectileReflectionReplicaState.cs', 'EtgMultiplayerProjectileReflectionReplicas.cs',
    'EtgMultiplayerProjectileReflectionDelivery.cs', 'EtgMultiplayerProjectileReflectionMessages.cs',
    'EtgMultiplayerTransport.cs', 'EtgMultiplayerProjectileReflectionTransportWire.cs',
    'EtgMultiplayerProjectileReflectionTransport.cs', 'EtgMultiplayerProjectileReflectionLeaseDiscovery.cs',
    'EtgMultiplayerProjectileDescriptorWire.cs',
    # #248 F13 (a2)：与真实 runner 保持同一编译单元（源时钟/记录编码/出生组类型）。
    'EtgMultiplayerProjectileMotion.cs', 'EtgMultiplayerProjectileWire.cs',
    'EtgMultiplayerBirthGroupPolicy.cs')) {
    Join-Path $Source $name
})
$world = Join-Path $Source 'EtgMultiplayerProjectiles.cs'
$fixtures = @(foreach ($name in @('ProjectileReflectionNativeTests.cs', 'ProjectileReflectionCallerTests.cs',
    'ProjectileReflectionAgunimStateTests.cs', 'ProjectileReflectionQuarantineTests.cs',
    'ProjectileReflectionReplicaTests.cs', 'ProjectileReflectionLeaseDiscoveryTests.cs',
    'ProjectileReflectionRetirementReviewTests.cs', 'ProjectileReflectionClientAuthorityTests.cs')) {
    Join-Path $PSScriptRoot $name
})
$core = Join-Path $GameRoot 'BepInEx/core'
$libraries = @(foreach ($name in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll',
    'Mono.Cecil.dll')) { Join-Path $core $name })
$parser = $ParserDirectory
foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Add-Type -Path (Join-Path $parser "$name.dll")
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$cscDirectory = [IO.Path]::GetDirectoryName($csc)
$frameworkNames = [Collections.Generic.List[string]]::new()
$null = $frameworkNames.Add('mscorlib.dll')
foreach ($line in @(Get-Content -LiteralPath (Join-Path $cscDirectory 'csc.rsp'))) {
    if ($line -match '^\s*/r:\s*(?<name>.+?)\s*$') { $null = $frameworkNames.Add($Matches['name']) }
}
$frameworkPaths = @(foreach ($name in $frameworkNames) { Join-Path $cscDirectory $name })
$missing = @($frameworkPaths | Where-Object { -not (Test-Path -LiteralPath $_ -PathType Leaf) })
if ($missing.Count -ne 0) { throw "An implicit csc.rsp reference could not be resolved: $($missing[0])" }

# The member extraction, byte-for-byte the same spans the runner generates.
$text = [IO.File]::ReadAllText($world)
$rootNode = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
$generated = [Text.StringBuilder]::new()
$null = $generated.Append("using System;`nusing System.Collections.Generic;`nusing System.Reflection;`n")
$null = $generated.Append("using HarmonyLib;`nusing UnityEngine;`n")
$null = $generated.Append("namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
$spans = [Collections.Generic.List[object]]::new()
$appendMember = {
    param($name, $kind)
    $nodes = @($rootNode.DescendantNodes() | Where-Object {
        $candidate = $_
        switch ($kind) {
            'method' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $candidate.Identifier.ValueText -eq $name }
            'field' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $candidate.Declaration.Variables.Identifier.ValueText -contains $name }
            'class' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $candidate.Identifier.ValueText -eq $name }
        }
    })
    if ($nodes.Count -eq 0 -and $name -eq 'projectileTrailStoppingField') { return }
    if ($nodes.Count -ne 1) { throw "Expected one projectile member: $name ($($nodes.Count))" }
    $node = $nodes[0]
    $spans.Add([ordered]@{member=$name;kind=$kind;start=$node.Span.Start;length=$node.Span.Length
        sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line+1})
    $null = $generated.Append($text.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
}
& $appendMember 'NetworkProjectile' 'class'
foreach ($name in @('hostProjectiles', 'hostProjectileIds', 'remoteProjectiles', 'remoteProjectileIds',
    'pendingProjectiles', 'nextProjectileId', 'projectileSequence', 'ProjectileRecordSize',
    'MsgProjectileSnapshot', 'ProjectileSnapshotInterval', 'projectileTrailStoppingField')) { & $appendMember $name 'field' }
foreach ($name in @('scratchPendingProjectileIds', 'scratchExpiredProjectileIds',
    'scratchRemoteProjectileStates', 'remoteProjectileTickActive', 'pendingProjectileOrder')) {
    & $appendMember $name 'field'
}
& $appendMember 'ComparePendingProjectiles' 'method'
foreach ($name in @('InstallProjectileHooks', 'NetworkProjectileUpdate', 'NetworkProjectileReused',
    'RegisterHostProjectile', 'WatchProjectile', 'OnNetworkProjectileDestroyed', 'RemoveHostProjectile',
    'ReadHostProjectile', 'ClearProjectileState', 'TryFindEnemyActor', 'BroadcastProjectileChunk',
    'IsProjectileSampleNewer', 'HandleProjectileSnapshot', 'ApplyProjectileVisual',
    'TickProjectileSync', 'HandleProjectileRemove', 'DestroyRemoteProjectile',
    'TickRemoteProjectiles', 'WriteProjectileRecord')) { & $appendMember $name 'method' }
. (Join-Path $PSScriptRoot 'ReflectionWorldMembers.ps1')
$null = $generated.Append((Get-ReflectionWorldMembers $Source) -join "`n")
$null = $generated.Append("private void RestorePreparedDestroyedState(uint preparedId, Projectile projectile) { preparedHideStates.Remove(preparedId); }`n} }`n")
$generatedText = $generated.ToString()

$parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($path in @($complete + $fixtures)) {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($path), $parseOptions, $path))
}
$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($generatedText, $parseOptions, '<generated>'))
$references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in @($libraries + $frameworkPaths)) {
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
}
$compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
$compileOptions = $compileOptions.WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Debug)
$compileOptions = $compileOptions.WithWarningLevel(0)
$compileOptions = $compileOptions.WithMainTypeName('EtgMultiplayer.ReflectionClientAuthorityTestEntry')
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('reflection-client-authority-memory',
    $trees, $references, $compileOptions)
$diagnostics = @($compilation.GetDiagnostics())
$errors = @($diagnostics | Where-Object { $_.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Error })
$warnings = @($diagnostics | Where-Object { $_.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Warning })
$entry = $compilation.GetEntryPoint([Threading.CancellationToken]::None)
Write-Output ("TREES={0} REFERENCES={1} LANG=CSharp5 OUT=ConsoleApplication WARNLEVEL=0 OPT=Debug" -f `
    $trees.Count, $references.Count)
Write-Output ("ENTRYPOINT={0} absent={1}" -f `
    $(if ($entry) { $entry.ContainingType.MetadataName + '.' + $entry.Name } else { '<none>' }), `
    $(if ($entry) { 'False' } else { 'True' }))
Write-Output ("DIAGNOSTICS={0}  ERRORS={1}  WARNINGS={2}" -f $diagnostics.Count, $errors.Count, $warnings.Count)
foreach ($item in $diagnostics) {
    Write-Output ("  {0} {1} {2}" -f $item.Severity, $item.Id,
        $item.GetMessage([Globalization.CultureInfo]::InvariantCulture))
}
Write-Output ("GENERATED bytes={0} spans={1} sha256={2}" -f `
    [Text.Encoding]::UTF8.GetByteCount($generatedText), $spans.Count,
    ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash(
        [Text.Encoding]::UTF8.GetBytes($generatedText))).Replace('-', '')))

# ---------------------------------------------------------------------------
# Static control, positive and negative, on the guard's condition read.
#
# The shipped `PassiveReflectItem.condition` is the nested enum `Condition`
# (only `WhileDodgeRolling = 0`), and the guard's `brtrue` continues into the
# body for a non-zero underlying value. Treating that field as a bool made the
# entry defer nothing at all, so the control has to be able to fail: the
# negative run below feeds the detector the exact old shape and must report it.
# ---------------------------------------------------------------------------
$guardSource = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerProjectileReflectionNative.cs'))
$guardStart = $guardSource.IndexOf('private static bool ReflectionEntryGuardAllows(object instance)')
$guardEnd = $guardSource.IndexOf('private static bool ReadReflectionEntryFields(')
if ($guardStart -lt 0 -or $guardEnd -le $guardStart) {
    Write-Output ("GUARD_CONTROL=FAIL reason=guard-method-not-found start={0} end={1}" -f $guardStart, $guardEnd)
    exit 1
}
$guardBody = $guardSource.Substring($guardStart, $guardEnd - $guardStart)

$fixtureSource = [IO.File]::ReadAllText((Join-Path $project 'tests\ProjectileReflectionCallerTests.cs'))

function Get-BoolConditionViolations([string]$Text) {
    $found = [Collections.Generic.List[string]]::new()
    if ($Text -match '\(bool\)\s*value') { $null = $found.Add('condition-value-cast-to-bool') }
    if ($Text -match 'value\s+is\s+bool') { $null = $found.Add('condition-value-tested-as-bool') }
    if ($Text -match 'FieldType\s*==\s*typeof\(bool\)') { $null = $found.Add('condition-field-typed-as-bool') }
    if ($Text -match 'conditionField[^\r\n]*\bbool\b') { $null = $found.Add('condition-field-read-as-bool') }
    return $found
}

# Positive: the shipped guard reads the enum's underlying value and only then
# consults the invulnerability frame.
$positiveViolations = Get-BoolConditionViolations $guardBody
$positiveMarkers = @('conditionType.IsEnum', 'Enum.GetUnderlyingType(conditionType)',
    'Convert.ToInt64(value) != 0L', 'ClientReflectionEntryAnimator(instance)',
    'QueryInvulnerabilityFrame')
$missingMarkers = @($positiveMarkers | Where-Object { $guardBody.IndexOf($_, [StringComparison]::Ordinal) -lt 0 })
$fixtureEnum = $fixtureSource.Contains('public enum Condition { WhileDodgeRolling = 0 }')
$fixtureBoolCondition = $fixtureSource -match 'public\s+bool\s+condition'

# Negative: the detector must flag the shape that was actually wrong.
$negativeSample = 'object value = conditionField.GetValue(instance);' + "`r`n" +
    'if (!(value is bool)) return false;' + "`r`n" +
    'if ((bool)value) return true;'
$negativeViolations = Get-BoolConditionViolations $negativeSample

Write-Output ("GUARD_CONTROL positiveViolations={0} missingMarkers={1} fixtureEnum={2} fixtureBoolCondition={3} negativeViolations={4}" -f `
    $positiveViolations.Count, $missingMarkers.Count, $fixtureEnum, $fixtureBoolCondition, $negativeViolations.Count)
foreach ($item in $positiveViolations) { Write-Output ("  positive " + $item) }
foreach ($item in $missingMarkers) { Write-Output ("  missing " + $item) }
foreach ($item in $negativeViolations) { Write-Output ("  negative " + $item) }

$guardControlOk = ($positiveViolations.Count -eq 0) -and ($missingMarkers.Count -eq 0) `
    -and $fixtureEnum -and (-not $fixtureBoolCondition) -and ($negativeViolations.Count -ge 2)
Write-Output ("GUARD_CONTROL_OK={0}" -f $guardControlOk)
if (-not $guardControlOk) { exit 1 }

if ($errors.Count -ne 0) { exit 1 }
