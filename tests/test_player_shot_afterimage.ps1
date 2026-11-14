#requires -Version 7.0
param([string]$Out, [switch]$BaselineOnly, [switch]$ThresholdOnly)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$run = if ($Out) { [IO.Path]::GetFullPath($Out).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-shot-afterimage-667-' + [Guid]::NewGuid().ToString('N'))
}
if (-not $run.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $run)) { throw 'Output must be a fresh TEMP child.' }
$ancestor = Get-Item -LiteralPath (Split-Path -Parent $run)
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $run
$runOwner = (Get-Acl -LiteralPath $run).Owner
$generated = [Collections.Generic.List[string]]::new()
$generatedOwners = @{}
$cleanupError = $null
$cases = [Collections.Generic.List[object]]::new()
$result = [ordered]@{status='incomplete';nativeUnityExecution=$false;cases=$cases;error=$null;thresholdOnly=[bool]$ThresholdOnly
    boundary='Actual consumer and extracted creation/retirement methods; Unity, resource, clock and trail-zone boundaries are fixtures.'}
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
Write-Host "OUTPUT $run"

function Invoke-Case([string]$Name, [string]$Slices, [string]$Consumer, [string]$Expected = '') {
    $slicePath = Join-Path $run "$Name.slices.cs"
    $consumerPath = Join-Path $run "$Name.consumer.cs"
    $exe = Join-Path $run "$Name.exe"
    $generated.Add($slicePath); $generated.Add($consumerPath); $generated.Add($exe)
    [IO.File]::WriteAllText($slicePath, $Slices, [Text.UTF8Encoding]::new($false))
    $generatedOwners[$slicePath] = (Get-Acl -LiteralPath $slicePath).Owner
    [IO.File]::WriteAllText($consumerPath, $Consumer, [Text.UTF8Encoding]::new($false))
    $generatedOwners[$consumerPath] = (Get-Acl -LiteralPath $consumerPath).Owner
    $testArguments = @(if ($ThresholdOnly -and $Expected) { '--thresholds-only' })
    $row = [ordered]@{name=$Name;compilerExit=$null;testExit=$null;expectedFailure=$Expected;failures=@();arguments=$testArguments}
    $cases.Add($row)
    & $csc /noconfig /nologo /utf8output /warn:0 /langversion:5 /r:System.dll /r:System.Core.dll "/out:$exe" $slicePath $consumerPath `
        (Join-Path $PSScriptRoot 'PlayerShotAfterImageStubs.cs') (Join-Path $PSScriptRoot 'PlayerShotAfterImageTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $run "$Name.compile.log") -Encoding utf8NoBOM
    $row.compilerExit = $LASTEXITCODE
    if (Test-Path -LiteralPath $exe) { $generatedOwners[$exe] = (Get-Acl -LiteralPath $exe).Owner }
    if ($row.compilerExit -ne 0) { throw "Compilation failed: $Name" }
    $log = @(& $exe @testArguments 2>&1)
    $row.testExit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8NoBOM
    $row.failures = @($log | Where-Object { $_ -like 'FAIL *' })
    if (@($log | Where-Object { $_ -like 'PLAYER-SHOT-AFTERIMAGE checks=*' }).Count -ne 1) {
        throw "Incomplete execution: $Name"
    }
    if ($Expected) {
        if ($row.testExit -ne 1 -or $row.failures -notcontains "FAIL $Expected") { throw "Mutation not caught: $Name" }
        Write-Host "MUTATION REJECTED $Name"
    } else {
        Write-Host ($log -join "`n")
        if ($row.testExit -ne 0 -or $row.failures.Count -ne 0) { throw 'AfterImage baseline failed.' }
    }
}

try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $requests = [ordered]@{
        'src/EtgMultiplayerPlayerShots.cs' = @('PlayerShot', 'TickTeammateShot', 'DestroyTeammateShot', 'ClearPlayerShotState')
        'src/EtgMultiplayerPlayerShotLease.cs' = @('PlayerShotOwnerLease', 'RetirePlayerShotOwner', 'DestroyPlayerShotVisual')
    }
    $members = [Collections.Generic.List[string]]::new()
    foreach ($path in $requests.Keys) {
        $source = [IO.File]::ReadAllText((Join-Path $project $path))
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
        $plugin = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
        foreach ($name in $requests[$path]) {
            $nodes = @($plugin.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
            if ($nodes.Count -ne 1) { throw "Expected one product member: $path / $name" }
            $members.Add($source.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
        }
    }
    $slices = "using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($members -join "`n") + "`n} }"
    $consumer = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPlayerShotAfterImage.cs'))
    Invoke-Case baseline $slices $consumer
    if (-not $BaselineOnly) {
        $thresholdMutations = @(
            @('short-delay', 'consumer', 'trail.spawnTimer = configuration.shadowTimeDelay;', 'trail.spawnTimer = 0.01f;', 'sufficient movement waits until native 50ms delay'),
            @('large-translation', 'consumer', '<= settings.minTranslation', '<= 0.2f', 'movement 0.06 exceeds native 0.05 threshold')
        )
        $mutations = if ($ThresholdOnly) { $thresholdMutations } else { @(
            @('missing-consumer', 'slices', 'PlayerShotAfterImage.Create(afterImageSource, sprite)', 'null', 'consumer created'),
            @('wrong-resource', 'slices', 'PlayerShotAfterImage.Create(afterImageSource, sprite)', 'PlayerShotAfterImage.Create(sprite, sprite)', 'consumer created'),
            @('missing-stop', 'slices', 'if (shot.afterImage != null) shot.afterImage.Stop();', '', 'end stops emission and keeps remaining fade'),
            @('wrong-shader', 'consumer', 'Brave/Internal/HighPriestAfterImage', 'Brave/PlayerShader', 'native shader color and initial emission'),
            @('reset-lifetime', 'consumer', 'shadow.remaining -= delta;', 'shadow.remaining = settings.shadowLifetime - delta;', 'end stops emission and keeps remaining fade'),
            @('missing-release', 'consumer', 'UnityEngine.Object.Destroy(shadow.material);', 'shadow.material.SetFloat("_Opacity", 0);', 'retired objects and material released')
        ) + $thresholdMutations }
        foreach ($mutation in $mutations) {
            $inputText = if ($mutation[1] -eq 'slices') { $slices } else { $consumer }
            if (-not $inputText.Contains($mutation[2])) { throw "Mutation target absent: $($mutation[0])" }
            $mutated = $inputText.Replace($mutation[2], $mutation[3])
            if ($mutation[1] -eq 'slices') { Invoke-Case $mutation[0] $mutated $consumer $mutation[4] }
            else { Invoke-Case $mutation[0] $slices $mutated $mutation[4] }
        }
    }
    $result.status = 'passed-offline'
} catch {
    $result.status = 'failed'
    $result.error = $_.Exception.Message
    throw
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $run
        if (-not $ancestor.PSIsContainer -or $ancestor.FullName -ine $run -or
            -not $run.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup output path changed.' }
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $run).Owner -cne $runOwner) { throw 'Output owner changed.' }
        $live = @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase) })
        if ($live.Count) { throw 'Generated test process still active.' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $item = Get-Item -LiteralPath $path
            if ($item.PSIsContainer -or $item.DirectoryName -ine $run -or
                ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Cleanup target changed.' }
            if (-not $generatedOwners.ContainsKey($path) -or
                (Get-Acl -LiteralPath $path).Owner -cne $generatedOwners[$path]) { throw 'Generated file owner changed or unavailable.' }
            Remove-Item -LiteralPath $path -Force -Confirm:$false
        }
    } catch { $cleanupError = $_.Exception.Message }
    $result.cleanup = if ($cleanupError) { "blocked: $cleanupError" } else { 'removed generated sources/executables; retained compile logs, test logs, result.json' }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
}
if ($cleanupError) { exit 1 }
