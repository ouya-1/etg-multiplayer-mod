#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$BaselineRevision = '',
    [ValidateSet('none', 'missing-terminal')][string]$NegativeControl = 'none',
    [switch]$CompileOnly
)
$ErrorActionPreference = 'Stop'
if ($BaselineRevision -and $NegativeControl -ne 'none') { throw 'Choose a baseline or a negative control.' }
$sourceRoot = [IO.Path]::GetFullPath($SourceDirectory)
$repository = Split-Path -Parent $sourceRoot
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw 'Output must be a fresh direct TEMP child.' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists.' }
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
function Read-Product([string]$Name) {
    if ($BaselineRevision) {
        $text = @(& git -C $repository show "${BaselineRevision}:src/$Name")
        if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline product $Name" }
        return $text -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $sourceRoot $Name))
}
function Select-Members([string]$Text, [string[]]$Names) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text).GetRoot()
    foreach ($name in $Names) {
        $members = @($root.DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($members.Count -ne 1) { throw "Product member missing or ambiguous: $name" }
        $members[0].ToFullString()
    }
}
function Assert-OutputPath([string]$Path) {
    $cursor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $cursor) {
        if ($cursor.Exists -and ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($cursor.FullName)"
        }
        $cursor = $cursor.Parent
    }
}
Assert-OutputPath $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
Write-Output "BOSS_LIGHT_OUTPUT=$output"
$core = Join-Path $GameDirectory 'BepInEx/core'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'BossLightTests.exe'
$placementPath = Join-Path $output 'NativeEnemyPlacement.cs'
$membersPath = Join-Path $output 'ActualBossLightMembers.cs'
$nativePath = Join-Path $GameDirectory 'multiplayer_mod/decompiled/BossLightHelper.cs'
$scratch = @($placementPath, $membersPath, $executable)
$result = [ordered]@{ status = 'INCOMPLETE'; baseline = $BaselineRevision; negativeControl = $NegativeControl; compileOnly = [bool]$CompileOnly;
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; nativeUnityExecution = $false;
    boundary = 'Real Harmony installation; complete native BossLightHelper source and actual product NoteEnemyVfxDying/WriteEnemyHealth. Unity object lifetime, coroutine scheduling, rooms and HealthHaver are fixtures. No game assembly is loaded.' }
try {
    [IO.File]::WriteAllText($placementPath, (Read-Product 'EtgMultiplayerNativeEnemyPlacement.cs'))
    $members = @(Select-Members (Read-Product 'EtgMultiplayerEnemyVfx.cs') @(
        'EnemyVfxDyingSeconds', 'EnemyVfxAdvancedDragunDyingSeconds', 'AdvancedDraGunEnemyGuid',
        'EnemyVfxDyingMax', 'EnemyVfxDyingBody', 'enemyVfxDying', 'enemyVfxDyingStale', 'enemyVfxDyingNoted',
        'NoteEnemyVfxDying', 'PruneEnemyVfxDying', 'EvictOldestEnemyVfxDying'))
    $enemyVfxSource = Read-Product 'EtgMultiplayerEnemyVfx.cs'
    if (-not $enemyVfxSource.Contains('BossLightEnemyDying(actor);')) {
        $members += 'private void BossLightEnemyDying(AIActor actor) { }'
    }
    $members += Select-Members (Read-Product 'EtgMultiplayerEnemyHealth.cs') @('WriteEnemyHealth')
    $generated = 'using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
        ($members -join "`n") + '}}'
    if ($NegativeControl -eq 'missing-terminal') {
        $call = 'BossLightEnemyDying(actor);'
        if ([regex]::Matches($generated, [regex]::Escape($call)).Count -ne 1) { throw 'Terminal call missing or ambiguous.' }
        $generated = $generated.Replace($call, '')
    }
    [IO.File]::WriteAllText($membersPath, $generated)
    $sources = @($placementPath, $membersPath, $nativePath, (Join-Path $PSScriptRoot 'BossLightTests.cs'))
    if (-not $BaselineRevision) { $sources += Join-Path $sourceRoot 'EtgMultiplayerBossLight.cs' }
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/r:System.dll', '/r:System.Core.dll', "/r:$(Join-Path $core '0Harmony.dll')", "/out:$executable") + $sources
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Boss light fixture compilation failed; see compile.log.' }
    if ($CompileOnly) { $result.status = 'COMPILED_NOT_RUN' }
    else {
        $testOutput = @(& $executable $core 2>&1)
        $result.testExit = $LASTEXITCODE
        $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
        $testOutput | Write-Output
        if (-not ($testOutput -match '^BOSS-LIGHT checks=')) { throw 'Missing completed fixture summary.' }
        if ($BaselineRevision) {
            if ($result.testExit -eq 0 -or -not ($testOutput -match '^FAIL late-boss-binding ')) {
                throw 'Old baseline did not reproduce missing native room binding.'
            }
            $result.status = 'BASELINE_REFUTED'
        }
        elseif ($NegativeControl -eq 'missing-terminal') {
            if ($result.testExit -eq 0 -or -not ($testOutput -match '^FAIL lighting terminal runs after')) {
                throw 'Disconnected terminal call escaped the fixture.'
            }
            $result.status = 'NEGATIVE_CONTROL_REFUTED'
        }
        else {
            if ($result.testExit -ne 0) { throw 'Boss light fixture failed; see test.log.' }
            $result.status = 'PASS_OFFLINE_ONLY'
        }
    }
}
catch { $result.status = 'FAILED'; $result.failure = $_.Exception.Message; throw }
finally {
    try {
        Assert-OutputPath $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.Contains($output)))
        })
        if ($consumers.Count) { throw 'Output has active consumers.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
        $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    }
    catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
