param([Parameter(Mandatory=$true)][string]$Out)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not $run.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be in TEMP.' }
if (Test-Path -LiteralPath $run) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $run
$core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
    Copy-Item -LiteralPath (Join-Path $core $name) -Destination $run
}
Copy-Item -LiteralPath (Join-Path $project 'src\EtgMultiplayerFloors.cs') -Destination $run
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ArkSettlementTests.cs') -Destination $run
Copy-Item -LiteralPath $PSCommandPath -Destination $run
$source = [IO.File]::ReadAllText((Join-Path $run 'EtgMultiplayerFloors.cs'))
$method = [regex]::Match($source, '(?ms)^        public static bool ArkInteractPrefix\([^)]*\).*?^        \}').Value
if (!$method) { throw 'Ark prefix extraction failed' }
$notice = [regex]::Match($source, '(?ms)^        public static void ArkEnteredRangePostfix\([^)]*\).*?^        \}').Value
if (!$notice) { throw 'Ark range notice extraction failed' }
$extracted = Join-Path $run 'ArkPrefix.cs'
[IO.File]::WriteAllText($extracted, "using UnityEngine;`r`npublic partial class EtgMultiplayerPlugin {`r`n$method`r`n$notice`r`n}", [Text.UTF8Encoding]::new($false))
$exe = Join-Path $run 'ArkTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -codepage:65001 -langversion:5 "-reference:$(Join-Path $run '0Harmony.dll')" "-out:$exe" $extracted (Join-Path $run 'ArkSettlementTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Ark tests compilation failed' }
$output = @(& $exe 2>&1 | ForEach-Object { $_.ToString() })
[IO.File]::WriteAllLines((Join-Path $run 'result.log'), [string[]]$output, [Text.UTF8Encoding]::new($false))
if ($LASTEXITCODE -ne 0) { throw 'Ark entry regression failed' }
$output
$result = [ordered]@{ status = 'INCOMPLETE'; nativeExecution = $false;
    boundary = 'Extracted actual Ark entry and range notice methods; real Harmony patches the explicit CLR Ark range stand-in. No game assembly, native UI, persistent writer or save executes.';
    checks = @($output | Where-Object { $_ -match '^PASS ' }).Count; failures = @(); mutations = @() }
$mutations = @(
    @{Name='client-authority'; From='!plugin.IsClient && plugin.hosting'; To='plugin.hosting'; Expected='FAIL client cannot commit victory'},
    @{Name='host-authority'; From='&& plugin.hosting'; To=''; Expected='FAIL nonhost cannot commit'},
    @{Name='loading-guard'; From='&& !gm.IsLoadingLevel'; To=''; Expected='FAIL loading cannot commit'},
    @{Name='wrong-range'; From='interactor.CenterPosition, 1f, interactor'; To='interactor.CenterPosition, 1.3f, interactor'; Expected='FAIL host chest enters settlement without animation'},
    @{Name='missing-settlement'; From='plugin.RequestVictorySettlement();'; To=';'; Expected='FAIL host chest enters settlement without animation'},
    @{Name='wrong-chest'; From='GetNearestInteractable(interactor.CenterPosition, 1f, interactor) == __instance'; To='GetNearestInteractable(interactor.CenterPosition, 1f, interactor) != null'; Expected='FAIL unselected chest cannot commit'}
)
foreach ($mutation in $mutations) {
    if (-not $method.Contains($mutation.From)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    [IO.File]::WriteAllText($mutant, "using UnityEngine;`r`npublic partial class EtgMultiplayerPlugin {`r`n" +
        $method.Replace($mutation.From, $mutation.To) + "`r`n$notice`r`n}", [Text.UTF8Encoding]::new($false))
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -codepage:65001 -langversion:5 "-reference:$(Join-Path $run '0Harmony.dll')" "-out:$mutantExe" $mutant (Join-Path $run 'ArkSettlementTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
    $output = (& $mutantExe 2>&1 | Out-String)
    $exitCode = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $run ($mutation.Name + '.log')), $output, [Text.UTF8Encoding]::new($false))
    if ($exitCode -ne 1 -or -not $output.Contains($mutation.Expected)) {
        throw "Mutation not rejected for intended reason: $($mutation.Name): $output"
    }
    Write-Output "MUTATION-CAUGHT $($mutation.Name)"
    $result.mutations += [ordered]@{ name = $mutation.Name; compileExit = 0; testExit = $exitCode; expectedFailure = $mutation.Expected }
}
$mutant = Join-Path $run 'missing-range-notice.cs'
$mutantExe = Join-Path $run 'missing-range-notice.exe'
$missingNotice = [regex]::Replace($notice, '(?ms)\{.*', '{ }')
[IO.File]::WriteAllText($mutant, "using UnityEngine;`r`npublic partial class EtgMultiplayerPlugin {`r`n$method`r`n$missingNotice`r`n}", [Text.UTF8Encoding]::new($false))
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -codepage:65001 -langversion:5 "-reference:$(Join-Path $run '0Harmony.dll')" "-out:$mutantExe" $mutant (Join-Path $run 'ArkSettlementTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Missing range notice mutation compilation failed' }
$output = (& $mutantExe 2>&1 | Out-String)
$exitCode = $LASTEXITCODE
[IO.File]::WriteAllText((Join-Path $run 'missing-range-notice.log'), $output, [Text.UTF8Encoding]::new($false))
if ($exitCode -ne 1 -or -not $output.Contains('FAIL host END_TIMES range explains team victory and no personal Past')) { throw 'Missing range notice mutation was not rejected' }
$result.mutations += [ordered]@{ name = 'missing-range-notice'; compileExit = 0; testExit = $exitCode; expectedFailure = 'FAIL host END_TIMES range explains team victory and no personal Past' }
Write-Output 'MUTATION-CAUGHT missing-range-notice'
$result.status = 'PASS_OFFLINE_NOT_NATIVE'
[IO.File]::WriteAllText((Join-Path $run 'result.json'), ($result | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
Write-Output "ARK-SETTLEMENT-EVIDENCE $run"
