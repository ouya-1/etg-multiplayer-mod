param([string]$SourceDirectory = '', [string]$OutputDirectory = '', [string]$SourceRevision = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-runtime-weapon-icons-'
$result = [ordered]@{ status = 'blocked'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision; runs = $run.Runs
    boundary = 'Actual runtime weapon capture, local gun resolution, collection render/fallback, texture destruction and cache cleanup. Player/peer/descriptor inputs, tk2d geometry, camera rendering and Unity destruction scheduling are CLR substitutes; no Unity/GPU execution, pixel or memory measurement.' }
$failure = $null
try {
    $source = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerScoreboard.cs'))
    if ($SourceRevision) {
        $source = (& git -C (Split-Path -Parent $sourceRoot) show "${SourceRevision}:src/EtgMultiplayerScoreboard.cs") -join "`n"
        if ($LASTEXITCODE -ne 0) { throw 'Cannot read scoreboard revision.' }
    }
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $assembly)
    }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($types.Count -ne 1) { throw 'Expected one scoreboard plugin declaration.' }
    $members = [Collections.Generic.List[string]]::new()
    foreach ($name in @('SettlementIcon', 'settlementIcons', 'settlementRuntimeWeaponIcons', 'settlementIconMissing',
        'settlementIconStage', 'settlementIconCamera', 'settlementIconDisplayMaterial',
        'settlementIconNativeRenders', 'settlementIconNativeRenderFailures', 'DestroySettlementTexture',
        'ClearSettlementIconCache', 'ResolveRuntimeGunIcon', 'RenderNativeSettlementIcon',
        'ResolveCollectionIconFallback', 'ResolveCollectionIcon', 'CaptureRuntimeWeaponIcons')) {
        $matches = @($types[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -gt 0
            } else { $_.Identifier.ValueText -ceq $name }
        })
        if ($matches.Count -ne 1) { throw "Missing or ambiguous product member: $name" }
        $members.Add($matches[0].ToFullString())
    }
    $slice = Join-Path $run.Scratch 'RuntimeWeaponIconProduct.cs'
    [IO.File]::WriteAllText($slice, 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }')
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $compiler
    $exe = Join-Path $run.Scratch 'RuntimeWeaponIconLifetimeTests.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler @('-nologo', '-noconfig', '-codepage:65001', '-langversion:5',
        '-target:exe', ('-out:' + $exe), ('-r:' + (Join-Path $framework 'System.dll')),
        ('-r:' + (Join-Path $framework 'System.Core.dll')), $slice, (Join-Path $PSScriptRoot 'RuntimeWeaponIconLifetimeTests.cs')) 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Runtime weapon icon regression compilation failed.' }
    $result.status = 'failed'
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'RUNTIME_WEAPON_ICON_LIFETIME checks=\d+ failures=0') {
        throw 'Runtime weapon icon lifetime regression failed.'
    }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupReason = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { Write-Error $failure; exit 1 }
