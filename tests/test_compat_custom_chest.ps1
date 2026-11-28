#requires -Version 7.0
param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [switch]$NegativeControls
)
$ErrorActionPreference = 'Stop'
$src = Join-Path (Resolve-Path -LiteralPath $SourceRoot).Path 'src'
$customChestFile = Join-Path $src 'EtgMultiplayerCompatCustomChest.cs'
$pickupsFile = Join-Path $src 'EtgMultiplayerCompatPickups.cs'
$envFile = Join-Path $src 'EtgMultiplayerEnvironment.cs'
$protoFile = Join-Path $src 'EtgMultiplayerProtocol.cs'
$fixture = Join-Path $PSScriptRoot 'CompatCustomChestTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'

$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-compat-custom-chest-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$exe = Join-Path $out 'CompatCustomChestTests.exe'
$mutated = Join-Path $out 'MutatedCustomChest.cs'

$hasProduct = Test-Path -LiteralPath $customChestFile
$envText = [IO.File]::ReadAllText($envFile)
$protoText = [IO.File]::ReadAllText($protoFile)
$wiringPresent = $envText.Contains('NotifyCustomChestOpenChanged') `
    -and $envText.Contains('TryApplyCustomChestOpenVisual') `
    -and $envText.Contains('HandleCustomChestVisualState') `
    -and $envText.Contains('RepublishCustomChestVisuals') `
    -and $envText.Contains('ClearCustomChestVisuals')
$compatRevUnchanged = $protoText.Contains('CompatibilityRevision = 386;')

"MODE=offline-csharp5-clr; source=$src; has_product=$hasProduct; wiring_present=$wiringPresent; compat_rev_386=$compatRevUnchanged; output=$out"

try {
    if (-not $hasProduct -or -not $wiringPresent) {
        # Baseline comparison mode (e.g. f74ec9da): compile with BASELINE_NO_PR22 so every PR22 case runs and fails behaviorally.
        & $compiler /nologo /langversion:5 /codepage:65001 /nowarn:0649 /define:BASELINE_NO_PR22 /target:exe "/out:$exe" $pickupsFile $fixture
        if ($LASTEXITCODE) { throw "Baseline fixture compile failed: $LASTEXITCODE" }
        & $exe
        $code = $LASTEXITCODE
        if (-not $wiringPresent) { Write-Host 'FAIL env-thin-wiring-missing' }
        exit $(if ($code -ne 0) { $code } else { 1 })
    }

    if (-not $compatRevUnchanged) {
        Write-Host 'FAIL compat-revision-bumped'
        exit 1
    }

    & $compiler /nologo /langversion:5 /codepage:65001 /nowarn:0649 /target:exe "/out:$exe" $pickupsFile $customChestFile $fixture
    if ($LASTEXITCODE) { throw "Candidate fixture compile failed: $LASTEXITCODE" }
    & $exe
    $code = $LASTEXITCODE
    if ($code -ne 0) { exit $code }

    if ($NegativeControls) {
        $productText = [IO.File]::ReadAllText($customChestFile)
        foreach ($control in @(
            @('extra-loot-roll',
              'target.sprite.SetSprite(shell.sprite.Collection, shell.sprite.spriteId);',
              'target.sprite.SetSprite(shell.sprite.Collection, shell.sprite.spriteId); target.DetermineContents();',
              'FAIL zero-loot-roll-on-closed-shell'),
            @('allow-journal-key',
              'if (key.StartsWith("journal:", StringComparison.Ordinal)) return false;',
              'if (false) return false;',
              'FAIL reject-invalid-key-11'),
            @('skip-open-flag-wire',
              'packet[27] = isOpen ? FlagOpen : (byte)0;',
              'packet[27] = 0;',
              'FAIL wire-decode-open-packet')
        )) {
            $broken = $productText.Replace($control[1], $control[2])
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
