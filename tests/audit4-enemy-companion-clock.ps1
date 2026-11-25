param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$SourceRevision = ''
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
$ancestor = $output
while ($ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Reparse ancestor: $ancestor"
    }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
$createdDirectory = New-Item -ItemType Directory -Path $output
$outputCreated = $createdDirectory.CreationTimeUtc
$outputOwner = (Get-Acl -LiteralPath $output).Owner
$productPath = Join-Path $output 'product.cs'
$wirePath = Join-Path $output 'wire.cs'
$boundariesPath = Join-Path $output 'boundaries.cs'
$executablePath = Join-Path $output 'clock.exe'
$compileExit = -1
$testExit = -1
$testOutput = @()
$members = @('TickCompanions', 'TickCompanionProxies', 'IsCompanionOrbital', 'ReadLocalCompanionState',
    'SendCompanionChannel', 'SendCompanionState', 'ApplyCompanionRecord', 'DriveCompanionProxy',
    'DriveCompanionFollower', 'DriveCompanionOrbital', 'AdvanceCompanionFrame', 'CompanionFrameDrift',
    'ApplyCompanionFrame', 'ReadAscii', 'DestroyCompanionProxy', 'SetCompanionProxyVisible')
try {
    $sources = @{}
    foreach ($file in @('EtgMultiplayerCompanions.cs', 'EtgMultiplayerCompanionsWire.cs', 'EtgMultiplayerProtocol.cs')) {
        $sources[$file] = if ($SourceRevision) {
            $lines = @(& git -C $project show ($SourceRevision + ':src/' + $file))
            if ($LASTEXITCODE -ne 0) { throw "Cannot read source revision: $file" }
            $lines -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $project ('src/' + $file))) }
    }
    $source = $sources['EtgMultiplayerCompanions.cs']
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in $members) {
        $matches = [regex]::Matches($source, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    foreach ($name in @('LocalCompanion', 'CompanionProxy')) {
        $matches = [regex]::Matches($source, '(?ms)^        private sealed class ' + $name + '\b.*?^        \}')
        if ($matches.Count -ne 1) { throw "Class extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    foreach ($name in @('MsgCompanionState', 'CompanionKindActor', 'CompanionKindOrbital', 'CompanionKindOrbitalUpgrade',
        'CompanionKindHover', 'CompanionIdentityCapacity', 'CompanionPhaseBlend', 'CompanionOrbitQuantum',
        'CompanionStateInterval', 'CompanionDefinitionResendSeconds', 'CompanionIdentityGraceSeconds', 'CompanionProxyGraceSeconds')) {
        $matches = [regex]::Matches($source, '(?m)^        private const [^;\r\n]*\b' + $name + '\b[^;]*;')
        if ($matches.Count -ne 1) { throw "Constant extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    $senderList = [regex]::Matches($source, '(?m)^        private readonly [^;\r\n]*\bcompanionPublishable\b[^;]*;')
    $luteField = [regex]::Matches($source, '(?ms)^        private static readonly FieldInfo companionLuteVfxField\s*=.*?;')
    $revision = [regex]::Matches($sources['EtgMultiplayerProtocol.cs'], '(?m)^        public const byte Revision = (\d+);')
    if ($senderList.Count -ne 1 -or $luteField.Count -ne 1 -or $revision.Count -ne 1) { throw 'Supporting member extraction mismatch' }
    $pieces.Add($senderList[0].Value)
    $pieces.Add($luteField[0].Value)
    $orbitalField = [regex]::Matches($source, '(?ms)^        private static readonly FieldInfo companionOrbitalLuteVfxField\s*=.*?;')
    if ($orbitalField.Count -gt 1) { throw 'Orbital lute field extraction mismatch' }
    if ($orbitalField.Count -eq 1) { $pieces.Add($orbitalField[0].Value) }
    $pieces.Add('private const byte ProtocolRevision = ' + $revision[0].Groups[1].Value + ';')
    $pieces.Add('} }')
    [IO.File]::WriteAllText($productPath, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($wirePath, $sources['EtgMultiplayerCompanionsWire.cs'], [Text.UTF8Encoding]::new($false))
    $boundaries = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CompanionLuteBuffTests.cs'))
    $clockDeclaration = 'public static class BraveTime { public static float ScaledTimeSinceStartup = 10f; }'
    if ([regex]::Matches($boundaries, [regex]::Escape($clockDeclaration)).Count -ne 1) { throw 'Boundary clock declaration changed' }
    $boundaries = $boundaries.Replace($clockDeclaration,
        'public static class BraveTime { public static float ScaledTimeSinceStartup = 10f; public static float DeltaTime; }')
    [IO.File]::WriteAllText($boundariesPath, $boundaries, [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $fixture = Join-Path $PSScriptRoot 'audit4-enemy-companion-clock.cs'
    $compilerOutput = @(& $compiler -nologo -noconfig -codepage:65001 -langversion:5 -main:Audit4EnemyCompanionClockTests "-out:$executablePath" $productPath $wirePath $boundariesPath $fixture 2>&1)
    $compileExit = $LASTEXITCODE
    $compilerOutput | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8NoBOM
    if ($compileExit -ne 0) { $compilerOutput | Write-Output; throw "Offline CLR compilation failed: $compileExit" }
    $testOutput = @(& $executablePath 2>&1)
    $testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8NoBOM
    $testOutput | Write-Output
} finally {
    $summary = [regex]::Match(($testOutput -join "`n"), 'AUDIT4_ENEMY_COMPANION_CLOCK checks=(\d+) failures=(\d+) native=false')
    $result = [ordered]@{
        sourceRevision = $(if ($SourceRevision) { $SourceRevision } else { 'CURRENT_WORKTREE_FILES' })
        scope = 'ACTUAL_COMPANION_TICK_SEND_PROXY_DRIVE_ANIMATION_AND_EXPIRY_WITH_GAME_BOUNDARIES_STUBBED'
        native = $false
        window = 'NOT_USED'
        methods = $members
        compileExit = $compileExit
        testExit = $testExit
        checks = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 })
        failures = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
        failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
        cleanup = 'NOT_ATTEMPTED'
        cleanupReason = $null
    }
    $canWriteResult = $false
    try {
        $directory = Get-Item -LiteralPath $output -Force
        if ($directory.FullName -ine $output -or $directory.CreationTimeUtc -ne $outputCreated -or
            (Get-Acl -LiteralPath $output).Owner -ne $outputOwner) { throw 'Output ownership changed' }
        for ($ancestor = $directory; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor prevents cleanup' }
        }
        $canWriteResult = $true
        $removePaths = [Collections.Generic.List[string]]::new()
        $generatedPaths = @($productPath, $wirePath, $boundariesPath, $executablePath)
        foreach ($generatedPath in $generatedPaths) {
            $resolvedPath = [IO.Path]::GetFullPath($generatedPath)
            if ([IO.Path]::GetDirectoryName($resolvedPath) -ine $output) { throw 'Cleanup escapes output directory' }
            if (-not (Test-Path -LiteralPath $resolvedPath)) { continue }
            $item = Get-Item -LiteralPath $resolvedPath -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $resolvedPath).Owner -ne $outputOwner) { throw 'Generated file ownership or path changed' }
            $removePaths.Add($resolvedPath)
        }
        $active = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $processInfo = $_
            $usesOutput = $processInfo.ExecutablePath -and
                $processInfo.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $usesOutput -and $processInfo.CommandLine) {
                foreach ($generatedPath in $generatedPaths) {
                    if ($processInfo.CommandLine.IndexOf($generatedPath, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                        $usesOutput = $true
                        break
                    }
                }
            }
            $processInfo.ProcessId -ne $PID -and $usesOutput
        })
        if ($active.Count -gt 0) { throw 'Output still has active consumers' }
        foreach ($resolvedPath in $removePaths) { Remove-Item -LiteralPath $resolvedPath -Force }
        $result.cleanup = 'REMOVED_OWNED_SOURCE_AND_EXE; RETAINED_LOGS_AND_RESULT'
    } catch {
        $result.cleanup = 'BLOCKED'
        $result.cleanupReason = $_.Exception.Message
        throw
    } finally {
        if ($canWriteResult) {
            $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
        }
        Write-Output ("CLEANUP " + $result.cleanup + $(if ($result.cleanupReason) { ': ' + $result.cleanupReason } else { '' }))
    }
}
if (-not $summary.Success) { throw 'Missing offline CLR result' }
exit $testExit
