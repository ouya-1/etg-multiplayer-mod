param(
    [string]$SourceDirectory = '',
    [string]$SourceRevision = '',
    [string]$NativeSourceDirectory = '',
    [string]$ParserDirectory = '',
    [string]$OutputDirectory = '',
    [switch]$CompileOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = Split-Path -Parent $PSScriptRoot
$source = if ($SourceDirectory) { [IO.Path]::GetFullPath($SourceDirectory) } else { Join-Path $project 'src' }
$sourceProject = Split-Path -Parent $source
$parser = if ($ParserDirectory) { [IO.Path]::GetFullPath($ParserDirectory) } else { $PSHOME }
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $parser $assembly)
}
if ($SourceRevision) {
    $revision = @(& git -C $sourceProject rev-parse --verify --end-of-options ($SourceRevision + '^{commit}'))
    if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_UNAVAILABLE $SourceRevision" }
    $SourceRevision = $revision -join ''
}
if (-not $NativeSourceDirectory) {
    $common = @(& git -C $sourceProject rev-parse --path-format=absolute --git-common-dir)
    if ($LASTEXITCODE -ne 0) { throw 'GIT_COMMON_DIRECTORY_UNAVAILABLE' }
    $NativeSourceDirectory = Join-Path (Split-Path -Parent ($common -join '')) 'decompiled'
}
$nativePath = Join-Path ([IO.Path]::GetFullPath($NativeSourceDirectory)) 'PlayerController.cs'
if (-not (Test-Path -LiteralPath $nativePath -PathType Leaf)) { throw "NATIVE_SOURCE_MISSING $nativePath" }
$members = [ordered]@{
    'EtgMultiplayerSharing.cs' = @('PickupShareRadius', 'shareKeyConsumed', 'ReadShareKey', 'CanUsePickupSharing',
        'NearestPrivatePickup', 'PrivatePickupToShare', 'TickPickupSharingInput', 'RequestPickupSharing')
    'EtgMultiplayerPickups.cs' = @('NetPickup', 'EquipmentDropAllowedPrefix')
    'EtgMultiplayerPickupHighlight.cs' = @('PickupHighlightCandidate', 'pickupHighlightCandidates', 'TryGetSelectedPickupHighlight')
    'EtgMultiplayerPedestal.cs' = @('PickupPresentationActive')
    'EtgMultiplayerDropInfoPanel.cs' = @('DropInfoShareHintText')
}
$root = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path ([IO.Path]::GetTempPath()) ('etgm1196-sharing-drop-' + [guid]::NewGuid().ToString('N'))
}
$root = $root.TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($root) -ne $tempRoot -or
    [IO.Path]::GetFileName($root) -notlike 'etgm1196-sharing-drop-*') { throw 'OUTPUT_NOT_EXCLUSIVE_TEMP' }
if (Test-Path -LiteralPath $root) { throw 'OUTPUT_EXISTS' }
$cursor = $tempRoot
while ($cursor) {
    if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
    $cursor = [IO.Path]::GetDirectoryName($cursor)
}
$null = New-Item -ItemType Directory -Path $root
$owner = (Get-Acl -LiteralPath $root).Owner
$generated = @((Join-Path $root 'Projection.cs'), (Join-Path $root 'SharingDropInputTests.exe'))
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1196; source = $source; sourceRevision = $SourceRevision;
    nativeSource = $nativePath; nativeDropLines = $null; nativeDropBlockCount = 0;
    compileOnly = $CompileOnly.IsPresent; members = @(); compileExit = $null; testExit = $null;
    checks = $null; failures = $null; summary = $null; failedChecks = @(); error = $null;
    boundaries = @('Real ReadShareKey, CanUsePickupSharing, NearestPrivatePickup, PrivatePickupToShare, TickPickupSharingInput, RequestPickupSharing and EquipmentDropAllowedPrefix execute together without rewriting.',
        'The complete native HandlePlayerInput drop-gun if/else and its timer/latch fields are projected from local decompiled PlayerController source.',
        'Input, BraveTime, room/position, player inventory, V selection and Unity objects are fixture models; V scanning and physical keyboard polling are not executed.',
        'StepNativeDrop assumes the native AcceptingNonMotionInput outer gate has already passed; ForceDropGun models Harmony dispatch to the real prefix and records inventory removal.',
        'Share reach, commit/send/remote acknowledgement, capture, persistence and logging are fixture endpoints; real request routing and consumption run, but no wire delivery or native drop side effects run.',
        'Both sharing-before-native and native-before-sharing orderings are exercised; SourceRevision selects every product member while fixture and native input source stay the same.',
        'Behavior failures are FAILED with exit 1; setup, compilation and unexpected exceptions are ERROR. No Unity, Steam, game execution or timing measurements.');
    nativeExecution = $false; windowUsed = $false; cleanup = 'NOT_ATTEMPTED'
}
Write-Output "OUTPUT=$root"
try {
    $projection = [Text.StringBuilder]::new('using System; using System.Collections.Generic; using Dungeonator; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in $members.Keys) {
        if ($SourceRevision) {
            $text = @(& git -C $sourceProject show "${SourceRevision}:src/$file")
            if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_UNAVAILABLE $file" }
            $text = $text -join "`n"
        } else { $text = [IO.File]::ReadAllText((Join-Path $source $file)) }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
        foreach ($name in $members[$file]) {
            $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
                (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1)
            })
            if ($nodes.Count -ne 1) { throw "SOURCE_MEMBER_NOT_UNIQUE ${file}:$name" }
            $null = $projection.AppendLine($nodes[0].ToFullString())
            $result.members += $file + ':' + $name
        }
    }
    $null = $projection.AppendLine('}} public partial class PlayerController {')
    $nativeTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($nativePath))
    $nativeRoot = $nativeTree.GetRoot()
    foreach ($name in @('m_dropGunTimer', 'm_gunWasDropped')) {
        $nodes = @($nativeRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1
        })
        if ($nodes.Count -ne 1) { throw "NATIVE_FIELD_NOT_UNIQUE $name" }
        $null = $projection.AppendLine($nodes[0].ToFullString())
        $result.members += 'PlayerController.cs:' + $name
    }
    $nativeMethods = @($nativeRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'HandlePlayerInput'
    })
    if ($nativeMethods.Count -ne 1) { throw 'NATIVE_INPUT_METHOD_NOT_UNIQUE' }
    $dropBlocks = @($nativeMethods[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString().Contains('m_activeActions.DropGunAction.IsPressed') -and
        $_.Condition.ToString().Contains('m_gunWasDropped')
    })
    if ($dropBlocks.Count -ne 1 -or $null -eq $dropBlocks[0].Else) { throw 'NATIVE_DROP_BLOCK_NOT_UNIQUE_OR_INCOMPLETE' }
    $dropBlock = $dropBlocks[0]
    $span = $nativeTree.GetLineSpan($dropBlock.Span)
    $result.nativeDropLines = @(($span.StartLinePosition.Line + 1), ($span.EndLinePosition.Line + 1))
    $result.nativeDropBlockCount = $dropBlocks.Count
    $result.members += 'PlayerController.cs:HandlePlayerInput/drop-gun-if-else'
    $null = $projection.AppendLine('public void StepNativeDrop() {')
    $null = $projection.AppendLine($dropBlock.ToFullString())
    $null = $projection.AppendLine('}}')
    [IO.File]::WriteAllText($generated[0], $projection.ToString(), [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', '/target:exe', "/out:$($generated[1])",
        '/reference:System.dll', '/reference:System.Core.dll', $generated[0], (Join-Path $PSScriptRoot 'SharingDropInputTests.cs'))
    $compile = @(& $compiler @arguments 2>&1 | ForEach-Object { "$_" })
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $root 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { $compile; throw 'FIXTURE_COMPILE_FAILED' }
    if ($CompileOnly) { $result.status = 'COMPILED_NOT_RUN' }
    else {
        $output = @(& $generated[1] 2>&1 | ForEach-Object { "$_" })
        $result.testExit = $LASTEXITCODE
        $output | Set-Content -LiteralPath (Join-Path $root 'test.log') -Encoding utf8NoBOM
        $output
        $result.failedChecks = @($output | Where-Object { $_ -match '^FAIL ' })
        if (@($output | Where-Object { $_ -match '^ERROR ' }).Count) { throw 'FIXTURE_UNEXPECTED_EXCEPTION' }
        $result.summary = $output | Where-Object { $_ -match '^SHARING_DROP_INPUT checks=\d+ failures=\d+$' } | Select-Object -Last 1
        if (-not $result.summary) { throw 'SHARING_DROP_SUMMARY_MISSING' }
        $summary = [regex]::Match($result.summary, 'checks=(\d+) failures=(\d+)')
        $result.checks = [int]$summary.Groups[1].Value
        $result.failures = [int]$summary.Groups[2].Value
        if ($result.failures -ne $result.failedChecks.Count -or
            ($result.testExit -eq 0) -ne ($result.failures -eq 0) -or $result.testExit -notin @(0, 1)) { throw 'SHARING_DROP_RESULT_INCONSISTENT' }
        $result.status = if ($result.failures -eq 0) { 'PASS' } else { 'FAILED' }
    }
} catch { $result.status = 'ERROR'; $result.error = $_.Exception.Message; Write-Output "ERROR=$($result.error)" }
finally {
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($root)) -ne $tempRoot) { throw 'OUTPUT_ESCAPES_TEMP' }
        $cursor = $root
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        if ((Get-Acl -LiteralPath $root).Owner -cne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($root, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($live.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $root) { throw 'GENERATED_PATH_ESCAPES' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'GENERATED_REPARSE' }
                Remove-Item -LiteralPath $path -Force
            }
        }
        $result.cleanup = 'GENERATED_REMOVED_LOGS_RETAINED'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    [IO.File]::WriteAllText((Join-Path $root 'result.json'), ($result | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
    Write-Output "RESULT=$root\result.json cleanup=$($result.cleanup)"
}
if ($result.status -notin @('PASS', 'COMPILED_NOT_RUN') -or $result.cleanup -ne 'GENERATED_REMOVED_LOGS_RETAINED') { exit 1 }
