#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Full')]
param(
    [Parameter(Mandatory, ParameterSetName='Full')][string]$Out,
    [Parameter(Mandatory, ParameterSetName='Full')][string]$NativeSource,
    [Parameter(Mandatory, ParameterSetName='Full')][string]$CoreDirectory,
    [Parameter(Mandatory, ParameterSetName='Full')][string]$ParserDirectory,
    [Parameter(Mandatory, ParameterSetName='Display')][switch]$RemoteDisplayOnly,
    [Parameter(ParameterSetName='Display')][ValidateSet('None','RepeatPose','AllowFire','SkipReleaseRetirement')][string]$DisplayMutation = 'None',
    [Parameter(ParameterSetName='Full')][ValidateSet('None', 'OldRelease')][string]$Mutation = 'None',
    [Parameter(ParameterSetName='Full')][switch]$ExpectRegression
)
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = (Join-Path $PSScriptRoot '../../../..')
# Isolated C# 5 projection of the entire display domain plus the actual host adapter.
# This additional run does not replace the native-source / Harmony / footer mutation harness below.
if ($RemoteDisplayOnly) {
    $root = $project
    $unit = { param($leaf) [IO.File]::ReadAllText((Resolve-EtgmSrc $root ("EtgMultiplayer" + $leaf + ".cs"))) }
    $domain = & $unit WeaponLifeOrb
    $members = {
        param($leaf, $typeName, [string[]]$names)
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((& $unit $leaf))
        $type = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $typeName })
        if (!$type.Count) { throw "Missing type: $leaf.$typeName" }
        foreach ($name in $names) {
            $hits = @($type.Members | Where-Object {
                $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            })
            if ($hits.Count -ne 1) { throw "Expected one $leaf.$typeName.$name, got $($hits.Count)" }
            $hits[0].ToString()
        }
    }
    $csharp5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    foreach ($unitName in @('WeaponLifeOrb','WeaponsState','WeaponNativeVfx','WeaponRemoteVisual')) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((& $unit $unitName), $csharp5)
        $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
        if ($errors.Count) { throw "$unitName failed C#5 parse: $errors" }
    }
    $replay = & $members WeaponNativeVfx EtgMultiplayerPlugin @('ReplayRemoteGunVfx')
    $retire = & $members WeaponNativeVfx EtgMultiplayerPlugin @('RetireRemoteGunVfx')
    if ($domain -match 'partial class EtgMultiplayerPlugin' -or
        $replay -notmatch 'ReplayRemoteReloadScene\([^;]+;\s*ReplayRemoteLifeOrb\(slot, peer, visual\);' -or
        $retire -notmatch 'RetireRemoteReloadSceneTransient\(slot\);[\s\S]+?weaponsState\.lifeOrb\.RetireRemoteLifeOrb\(slot\);' -or
        (& $unit WeaponRemoteVisual) -notmatch 'weaponsState\.lifeOrb\.DescribeLifeOrb\(\)') {
        throw 'Life Orb owner, ordered replay/teardown or diagnostic integration changed'
    }
    $inputText = @(
        $domain
        'namespace EtgMultiplayer { internal static class WireProtocol {'
        & $members Protocol WireProtocol @('MaxPeers')
        '} internal sealed class WeaponsFixture {'
        & $members WeaponsState EtgMultiplayerWeaponsState @('lifeOrb','lifeOrbStateBits')
        '} public partial class EtgMultiplayerPlugin : RemoteLifeOrbDisplay.IHost {'
        & $members Mod EtgMultiplayerPlugin @('MaxPeers')
        & $members ActiveEffectFeedback EtgMultiplayerPlugin @('LifeOrbSoulStoredPostfix','LifeOrbSoulClearedPostfix')
        & $members Weapons EtgMultiplayerPlugin @('GunVfxLifeOrbRelease')
        & $members Weapons EtgMultiplayerPlugin @('LifeOrbGunId','LifeOrbSoulStateBit','PhaseFire','FlagFireCaptured','FlagLifeOrbRelease')
        & $members WeaponNativeVfx EtgMultiplayerPlugin @('ReplayRemoteLifeOrb','GunTemplate','BodySprite','Log','NativeGunTemplateFor','GunTemplateFor')
        '} }'
        [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../offline/Networking/LifeOrbReleaseTests.cs'))
    ) -join [Environment]::NewLine
    if ($DisplayMutation -ne 'None') {
        $change = switch ($DisplayMutation) {
            RepeatPose { 'releaseSample && (!hasReleasePose || lastReleasePose != pose)'; 'releaseSample' }
            AllowFire { 'peer.remotePhase != PhaseFire && '; '' }
            SkipReleaseRetirement { 'RetireLifeOrbOverhead(state);' + [char]10 + '            LogLifeOrb(host, "release"'; 'LogLifeOrb(host, "release"' }
        }
        $inputText = $inputText.Replace([string][char]13, '')
        if (!$inputText.Contains($change[0])) { throw "Missing mutation anchor: $DisplayMutation" }
        $inputText = $inputText.Replace([string]$change[0], [string]$change[1])
    }
    Add-Type -TypeDefinition $inputText -CompilerOptions '/langversion:5','/define:LIFEORB_DISPLAY_ONLY','/optimize+','/warn:0'
    [EtgMultiplayer.EtgMultiplayerPlugin]::VerifyRemoteOrbDisplay()
    return
}
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct TEMP child outside worktrees and local.'
}
if ($ExpectRegression -and $Mutation -eq 'None') { throw 'Expected regression requires OldRelease.' }
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$owned = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$result = [ordered]@{
    issue = 1038; status = 'INCOMPLETE'; sourceHead = $null; sourceMode = 'CURRENT_WORKTREE_FILES'
    mutation = $Mutation; expectedRegression = [bool]$ExpectRegression; baseline = '7f304cc9'
    nativeSource = [IO.Path]::GetFullPath($NativeSource); nativeExecution = $false; window = 'NOT_USED'
    outputDirectory = $Out; coreDirectory = [IO.Path]::GetFullPath($CoreDirectory)
    parserDirectory = [IO.Path]::GetFullPath($ParserDirectory)
    boundary = 'Real Harmony patch statement extracted from InstallActiveItemHooks patches external complete LifeOrbGunModifier source copied only to TEMP. Actual clear hook, queue/drain, operation update, exact primary footer write/read statements, pose gate, namespace/spatial resets and LifeOrb/reload dispatch. Gun.Reload/PlayerController input order, Unity, room damage, level-set observation, envelope admission/payload fingerprint and VFX spawn/retire endpoints are stubs. Rendering invokes the extracted consumers directly. No gameplay, real resource spawning, pixels or reliable event delivery verified.'
    negativeControl = 'OldRelease replaces only clear postfix, RemoteLifeOrbState and ReplayRemoteLifeOrb with 7f304cc9 members; current drain/footer/pose code remains. This is an old-release mutation, not a full baseline build.'
    compileExit = $null; testExit = $null; checks = 0; failures = @(); errors = @(); assertions = [ordered]@{}
}
$failed = $false
function Source([string]$File, [string]$Revision = '') {
    if (-not $Revision) { return [IO.File]::ReadAllText((Resolve-EtgmSrc $project $File)) }
    $lines = & git -C $project show ($Revision + ':src/' + $File)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read $Revision/$File" }
    return $lines -join "`n"
}
function Member([string]$Text, [string]$Class, [string]$Name) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text).GetRoot()
    $nodes = @($root.DescendantNodes() | Where-Object {
        if ($_.Parent.Identifier.ValueText -cne $Class) { return $false }
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            return $_.Declaration.Variables.Identifier.ValueText -ccontains $Name
        }
        return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "Expected one $Class.$Name" }
    return $nodes[0]
}
function Extract([string]$Text, [string]$File, [string]$Class, [string]$Name) {
    $node = Member $Text $Class $Name
    $spans.Add([ordered]@{file=$File; member=$Name; line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    return $Text.Substring($node.Span.Start, $node.Span.Length)
}
function Statement([object]$Node, [string]$Prefix) {
    $found = @($Node.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -or
         $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax]) -and
        $_.ToString().StartsWith($Prefix, [StringComparison]::Ordinal)
    })
    if ($found.Count -ne 1) { throw "Expected one statement starting $Prefix" }
    return $found[0].ToString()
}
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve HEAD.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $weapons = Source 'EtgMultiplayerWeapons.cs'
    $effects = Source 'EtgMultiplayerActiveEffects.cs'
    $session = Source 'EtgMultiplayerSession.cs'
    $mod = Source 'EtgMultiplayerMod.cs'
    $protocol = Source 'EtgMultiplayerProtocol.cs'
    $oldWeapons = if ($Mutation -eq 'OldRelease') { Source 'EtgMultiplayerWeapons.cs' '7f304cc9' } else { $weapons }
    $oldEffects = if ($Mutation -eq 'OldRelease') { Source 'EtgMultiplayerActiveEffects.cs' '7f304cc9' } else { $effects }
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $names = @('PhaseIdle','PhaseThrowPrep','WeaponFooterOffset','WeaponPhaseOffset','localOperationId',
        'FlagFireCaptured','FlagFinalPool','FlagCriticalPool','FlagEmptyReload','FlagShotCountMask',
        'GunVfxFireNormal','GunVfxFireFinal','GunVfxFireCritical','GunVfxReloadNormal','GunVfxReloadEmpty',
        'GunVfxLifeOrbRelease','FlagLifeOrbRelease','GunVfxFireOverride','gunVfxOverrideAddress','GunVfxReloadSceneSpawnOnReload','GunVfxReloadSceneShovelDig',
        'GunVfxEventQueueCapacity','GunVfxEventsPerSample','GunVfxEvent','gunVfxEvents',
        'gunVfxCaptured','gunVfxDropped','gunVfxOverCap','reloadScenePendingGun','reloadScenePendingBits','reloadSceneDeferred',
        'QueueGunVfxEvent','DrainGunVfxEvents','UpdateOperation','ReplayRemoteReloadScene',
        'lifeOrbStateBits','LifeOrbSoulStateBit','LifeOrbGunId','remoteLifeOrbStates','lifeOrbSamples',
        'LifeOrbStateFor','RetireRemoteLifeOrb','RetireLifeOrbState')
    foreach ($name in $names) { $pieces.Add((Extract $weapons 'Weapons' 'EtgMultiplayerPlugin' $name)) }
    foreach ($name in @('RemoteLifeOrbState','ReplayRemoteLifeOrb')) {
        $pieces.Add((Extract $oldWeapons 'Weapons:release-control' 'EtgMultiplayerPlugin' $name))
    }
    $pieces.Add((Extract $oldEffects 'ActiveEffects:clear-control' 'EtgMultiplayerPlugin' 'LifeOrbSoulClearedPostfix'))
    foreach ($name in @('ResetRemotePoseState','ReleasePeerPoseNamespace','EnsurePoseNamespace','ResetRemotePoseSpatialState')) {
        $pieces.Add((Extract $session 'Session' 'EtgMultiplayerPlugin' $name))
    }
    $pieces.Add('private sealed partial class Peer {')
    foreach ($name in @('hasLifeOrbReleasePose','lastLifeOrbReleasePose')) {
        $pieces.Add((Extract $mod 'Mod' 'Peer' $name))
    }
    $pieces.Add('}')
    $install = Member $effects 'EtgMultiplayerPlugin' 'InstallActiveItemHooks'
    $pieces.Add('private static void InstallLifeOrbClearFixture(Harmony harmony) {')
    $pieces.Add((Statement $install 'MethodInfo lifeOrbCleared ='))
    $pieces.Add((Statement $install 'harmony.Patch(lifeOrbCleared,'))
    $pieces.Add('}')
    $writer = Member $weapons 'EtgMultiplayerPlugin' 'WriteWeaponFooter'
    $reader = Member $weapons 'EtgMultiplayerPlugin' 'IngestWeaponFooter'
    $pieces.Add('private void WriteLifeOrbFooterFixture(byte[] pkt, Gun gunInHand, byte phase, ref byte lastPhase, ref float started) { ushort gunId = (ushort)gunInHand.PickupObjectId; int spriteId = 0; ushort angle = 0; byte state = 0; byte phaseFlags = UpdateOperation(phase, gunInHand, ref localOperationId, ref lastPhase, ref started);')
    foreach ($prefix in @('phaseFlags |= DrainGunVfxEvents(', 'ProjectileWire.WriteUInt16(pkt, WeaponFooterOffset + 1, gunId);',
        'ProjectileWire.WriteUInt16(pkt, WeaponFooterOffset + 3, (ushort)Mathf.Clamp(spriteId,', 'ProjectileWire.WriteUInt16(pkt, WeaponFooterOffset + 5, angle);',
        'pkt[WeaponFooterOffset + 7] =', 'pkt[WeaponPhaseOffset] =',
        'ProjectileWire.WriteUInt16(pkt, WeaponPhaseOffset + 1, localOperationId);',
        'pkt[WeaponPhaseOffset + 3] =')) { $pieces.Add((Statement $writer $prefix)) }
    $pieces.Add('}')
    $pieces.Add('private void ReadLifeOrbFooterFixture(Peer peer, byte[] data) {')
    foreach ($prefix in @('peer.remoteGunId = FromWireGunId(BitConverter.', 'peer.remoteGunSprite =', 'peer.remoteGunAngle =',
        'peer.remoteGunState =', 'peer.remotePhase =', 'peer.remoteOperationId =', 'peer.remoteOperationFlags =')) {
        $pieces.Add((Statement $reader $prefix))
    }
    $pieces.Add('} }')
    $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($protocol).GetRoot()
    foreach ($name in @('WireSessionKey','SourceTickCodec','RemotePoseGate','RemotePoseWatermark','PoseAcceptResult','PoseReject')) {
        $nodes = @($syntax.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one protocol type $name" }
        $pieces.Add($protocol.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
    }
    $pieces.Add('}')
    $generated = Join-Path $Out 'LifeOrbProduct.cs'
    $owned.Add($generated)
    [IO.File]::WriteAllText($generated, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $copies = [ordered]@{
        'LifeOrbGunModifier.cs' = $result.nativeSource
        'LifeOrbReleaseTests.cs' = Join-Path $PSScriptRoot '../../../offline/Networking/LifeOrbReleaseTests.cs'
        'EtgMultiplayerProjectileWire.cs' = Resolve-EtgmSrc $project 'EtgMultiplayerProjectileWire.cs'
    }
    foreach ($name in @('0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')) {
        $copies[$name] = Join-Path $CoreDirectory $name
    }
    foreach ($entry in $copies.GetEnumerator()) {
        $destination = Join-Path $Out $entry.Key
        $owned.Add($destination)
        Copy-Item -LiteralPath $entry.Value -Destination $destination
    }
    $exe = Join-Path $Out 'LifeOrbReleaseTests.exe'
    $owned.Add($exe)
    $frameworkDirectory = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $compiler = Join-Path $frameworkDirectory 'csc.exe'
    $compilerArguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize+',
        '/main:LifeOrbReleaseTests', "/out:$exe", "/r:$(Join-Path $frameworkDirectory 'System.dll')",
        "/r:$(Join-Path $frameworkDirectory 'System.Core.dll')", "/r:$(Join-Path $Out '0Harmony.dll')",
        $generated, (Join-Path $Out 'LifeOrbGunModifier.cs'), (Join-Path $Out 'LifeOrbReleaseTests.cs'), (Join-Path $Out 'EtgMultiplayerProjectileWire.cs'))
    & $compiler @compilerArguments 2>&1 |
        Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compileExit = $LASTEXITCODE
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; not a product counterexample.' }
    $output = @(& $exe 2>&1 | ForEach-Object { $_.ToString() })
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $summaries = @($output | Where-Object { $_ -match '^LIFEORB_RELEASE ' })
    if ($summaries.Count -ne 1) { throw 'Missing unique fixture summary.' }
    $summary = [regex]::Match($summaries[0], '^LIFEORB_RELEASE checks=(\d+) failures=(\d+) errors=(\d+) native=false$')
    if (-not $summary.Success) { throw 'Malformed fixture summary.' }
    $result.checks = [int]$summary.Groups[1].Value
    $outcomes = @($output | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $cases = @('full-clip-real-release','same-reload-second-release','two-releases-before-sample',
        'no-soul-disable-owner-scope','mixed-fire-defers-release','duplicate-and-visual-rebuild',
        'new-level-after-release','session-binding-resets','queue-budget-old-gun-shovel','pulse-loss-and-overwrite-boundaries')
    $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ',3)[1] })
    $result.failures = @($outcomes | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { ($_ -split ' ',3)[1] })
    $result.errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
    foreach ($line in $outcomes) {
        $outcome = [regex]::Match($line, '^(?:PASS ([a-z0-9-]+)|FAIL ([a-z0-9-]+) \| (.+)|ERROR ([a-z0-9-]+) \| .+)$')
        if (-not $outcome.Success) { throw 'Malformed case outcome.' }
        if ($outcome.Groups[2].Success) { $result.assertions[$outcome.Groups[2].Value] = $outcome.Groups[3].Value }
    }
    if ($result.checks -ne 10 -or $outcomes.Count -ne 10 -or
        @(Compare-Object ($cases | Sort-Object) ($actualCases | Sort-Object)).Count -ne 0 -or
        [int]$summary.Groups[2].Value -ne $result.failures.Count -or [int]$summary.Groups[3].Value -ne $result.errors.Count) {
        throw 'Incomplete case execution.'
    }
    if ($result.errors.Count -ne 0) { throw 'Runtime/fixture errors are not behavioral negative controls.' }
    if ($ExpectRegression) {
        $expected = [ordered]@{
            'full-clip-real-release' = 'full-clip release missing'
            'same-reload-second-release' = 'same-reload releases missing'
            'two-releases-before-sample' = 'queued releases coalesced'
            'mixed-fire-defers-release' = 'deferred release missing'
            'duplicate-and-visual-rebuild' = 'release missing before duplicate check'
            'new-level-after-release' = 'release or newly stored overhead missing'
            'session-binding-resets' = 'release watermark missing'
            'queue-budget-old-gun-shovel' = 'release bypassed queue budget'
        }
        $result.expectedAssertions = $expected
        if ($result.testExit -ne 1 -or $result.failures.Count -ne $expected.Count -or
            @(Compare-Object ($expected.Keys | Sort-Object) ($result.failures | Sort-Object)).Count -ne 0) {
            throw 'Expected eight targeted failures and two passing controls.'
        }
        foreach ($name in $expected.Keys) {
            if ($result.assertions[$name] -cne $expected[$name]) { throw "Unexpected negative-control assertion: $name" }
        }
        $result.status = 'EXPECTED_PRODUCT_REGRESSION'
    } else {
        if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'LifeOrb fixture failed.' }
        $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    }
} catch {
    $failed = $true
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
} finally {
    $result.cleanup = 'NOT_ATTEMPTED'
    $canWrite = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) { throw 'Cleanup escapes TEMP child.' }
        Assert-PlainAncestors $Out
        $directory = Get-Item -LiteralPath $Out -Force
        if (-not $directory.PSIsContainer -or (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) {
            throw 'Output ownership changed.'
        }
        $canWrite = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $process = $_
            $usesOutput = $process.ExecutablePath -and $process.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $usesOutput -and $process.CommandLine) {
                foreach ($path in $owned) {
                    if ($process.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $usesOutput = $true; break }
                }
            }
            $process.ProcessId -ne $PID -and $usesOutput
        })
        if ($live.Count -ne 0) { throw 'Active consumer still references generated output.' }
        $removable = [Collections.Generic.List[string]]::new()
        foreach ($path in $owned) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $Out) { throw 'Cleanup escapes owned output.' }
            if (-not (Test-Path -LiteralPath $absolute)) { continue }
            $item = Get-Item -LiteralPath $absolute -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $absolute).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) {
                throw 'Generated file ownership/type changed.'
            }
            $removable.Add($absolute)
        }
        foreach ($path in $removable) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_OWNED_SOURCE_BINARY_DEPENDENCY_COPIES; RETAINED_COMPILE_LOG_TEST_LOG_SPANS_RESULT'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    if ($canWrite) {
        try {
            $path = Join-Path $Out 'result.json'
            if (Test-Path -LiteralPath $path) { throw 'Result path unexpectedly exists.' }
            $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $path -Encoding utf8NoBOM
        } catch { $failed = $true; $result.evidenceWrite = 'BLOCKED: ' + $_.Exception.Message }
    }
    $result | ConvertTo-Json -Depth 7
}
if ($failed) { throw 'LifeOrb run/cleanup incomplete; inspect result and retained logs.' }
