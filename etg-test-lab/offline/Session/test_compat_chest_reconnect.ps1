#requires -Version 7.0
param(
    [string]$SourceRoot = ((Join-Path $PSScriptRoot '../../..')),
    [switch]$NegativeControls
)
$ErrorActionPreference = 'Stop'
$src = Join-Path (Resolve-Path -LiteralPath $SourceRoot).Path 'src'
$productFile = Join-Path $src 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerCompatChestReconnect.cs'
$pickupsFile = Join-Path $src 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerCompatPickups.cs'
$envFile = Join-Path $src 'World/EtgMultiplayerEnvironment.cs'
$floorsFile = Join-Path $src 'World/EtgMultiplayerFloors.cs'
$protoFile = Join-Path $src 'Networking/EtgMultiplayerProtocol.cs'
$fixture = Join-Path $PSScriptRoot 'CompatChestReconnectTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'

$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-compat-chest-reconnect-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$exe = Join-Path $out 'CompatChestReconnectTests.exe'
$mutated = Join-Path $out 'MutatedChestReconnect.cs'

$hasProduct = Test-Path -LiteralPath $productFile
$envText = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain Environment
$floorsText = [IO.File]::ReadAllText($floorsFile)
$protoText = [IO.File]::ReadAllText($protoFile)
$wiringPresent = $envText.Contains('NotifyCompatChestReconnectOpenChanged') `
    -and $envText.Contains('HandleCompatChestReconnectSnapshot') `
    -and $envText.Contains('ClearCompatChestReconnectState') `
    -and $floorsText.Contains('ReplayCompatChestReconnectSnapshotsTo')
$compatRevUnchanged = ($protoText -match 'CompatibilityRevision\s*=\s*\d+;')

"MODE=offline-csharp5-clr; source=$src; has_product=$hasProduct; wiring_present=$wiringPresent; compat_rev_388=$compatRevUnchanged; output=$out"

try {
    if (-not $hasProduct -or -not $wiringPresent) {
        # Baseline comparison mode (e.g. e1dee0ab): compile with BASELINE_NO_PR23 so every PR23 case runs and fails behaviorally.
        & $compiler /nologo /langversion:5 /codepage:65001 /nowarn:0649 /define:BASELINE_NO_PR23 /target:exe "/out:$exe" $pickupsFile $fixture
        if ($LASTEXITCODE) { throw "Baseline fixture compile failed: $LASTEXITCODE" }
        & $exe
        $code = $LASTEXITCODE
        if (-not $wiringPresent) { Write-Host 'FAIL thin-wiring-missing' }
        exit $(if ($code -ne 0) { $code } else { 1 })
    }

    if (-not $compatRevUnchanged) {
        Write-Host 'FAIL compat-revision-bumped'
        exit 1
    }

    & $compiler /nologo /langversion:5 /codepage:65001 /nowarn:0649 /target:exe "/out:$exe" $pickupsFile $productFile $fixture
    if ($LASTEXITCODE) { throw "Candidate fixture compile failed: $LASTEXITCODE" }
    & $exe
    $code = $LASTEXITCODE
    if ($code -ne 0) { exit $code }

    if ($NegativeControls) {
        $productText = [IO.File]::ReadAllText($productFile)
        foreach ($control in @(
            @('replay-open-anim',
              'ApplyStaticClipFrame(target, openAnim, true);',
              'ApplyStaticClipFrame(target, openAnim, true); target.spriteAnimator.Play(openAnim);',
              'FAIL reconnect-open-custom-chest-silent-terminal'),
            @('skip-floor-boundary-check',
              'msg.SessionEpoch != sessionEpoch || msg.FloorGeneration != myFloor) return false;',
              'false) return false;',
              'FAIL reject-old-floor-snapshot-on-new-floor'),
            @('extra-loot-roll',
              'if (target.spriteAnimator != null) target.spriteAnimator.Stop();',
              'if (target.spriteAnimator != null) target.spriteAnimator.Stop(); target.DetermineContents();',
              'FAIL late-join-closed-custom-chest')
        )) {
            $needle = $control[1]
            $replacement = $control[2]
            $broken = $productText.Replace($needle, $replacement)
            if ($broken -ceq $productText) { throw "Negative control needle not found: $($control[0])" }
            [IO.File]::WriteAllText($mutated, $broken, [Text.UTF8Encoding]::new($false))
            & $compiler /nologo /langversion:5 /codepage:65001 /nowarn:0649 /target:exe "/out:$exe" $pickupsFile $mutated $fixture
            if ($LASTEXITCODE) { throw "Negative control compile failed: $($control[0])" }
            $observed = @(& $exe)
            if ($LASTEXITCODE -ne 1 -or $observed -cnotcontains $control[3]) {
                throw "Negative control $($control[0]) was not caught (exit=$LASTEXITCODE)"
            }
            Write-Host ("CONTROL caught: " + $control[0] + " (" + $control[3] + ")")
        }
    }
    exit 0
} finally {
    foreach ($p in $exe, $mutated) {
        if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force }
    }
    if (Test-Path -LiteralPath $out) { [IO.Directory]::Delete($out) }
}
