$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\ark-settlement-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
Copy-Item -LiteralPath (Join-Path $project 'src\EtgMultiplayerFloors.cs') -Destination $run
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ArkSettlementTests.cs') -Destination $run
Copy-Item -LiteralPath $PSCommandPath -Destination $run
$source = [IO.File]::ReadAllText((Join-Path $run 'EtgMultiplayerFloors.cs'))
$method = [regex]::Match($source, '(?ms)^        public static bool ArkInteractPrefix\([^)]*\).*?^        \}').Value
if (!$method) { throw 'Ark prefix extraction failed' }
$extracted = Join-Path $run 'ArkPrefix.cs'
[IO.File]::WriteAllText($extracted, "public partial class EtgMultiplayerPlugin {`r`n$method`r`n}")
$exe = Join-Path $run 'ArkTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 "-out:$exe" $extracted (Join-Path $run 'ArkSettlementTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Ark tests compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Ark entry regression failed' }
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
    [IO.File]::WriteAllText($mutant, "public partial class EtgMultiplayerPlugin {`r`n" +
        $method.Replace($mutation.From, $mutation.To) + "`r`n}")
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 "-out:$mutantExe" $mutant (Join-Path $run 'ArkSettlementTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
    $output = (& $mutantExe 2>&1 | Out-String)
    $exitCode = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $run ($mutation.Name + '.log')), $output)
    if ($exitCode -ne 1 -or -not $output.Contains($mutation.Expected)) {
        throw "Mutation not rejected for intended reason: $($mutation.Name): $output"
    }
    Write-Output "MUTATION-CAUGHT $($mutation.Name)"
}
Get-ChildItem -LiteralPath $run -File | Get-FileHash | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'manifest.json') -Encoding utf8
Write-Output "ARK-SETTLEMENT-EVIDENCE $run"
