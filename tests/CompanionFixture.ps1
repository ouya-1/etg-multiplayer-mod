$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')

function Get-CompanionStockMapInputs([string]$SourceDirectory) {
    foreach ($suffix in 'CompatCatalogHello','CompatWireMap','CompatPickups') { Join-Path $SourceDirectory "EtgMultiplayer$suffix.cs" }
    Join-Path $PSScriptRoot 'StockPickupWireMapStub.cs'
    $types = Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'
    if (Test-Path -LiteralPath $types) { $types }
}

function Export-CompanionFixtureProduct($Run, [string]$SourceDirectory, [string]$SourceRevision,
    [string[]]$Methods, [string[]]$Classes, [string[]]$Constants, [string[]]$Fields) {
    $sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
    $sources = @{}
    foreach ($file in @('EtgMultiplayerCompanions.cs', 'EtgMultiplayerCompanionsWire.cs',
        'EtgMultiplayerProtocol.cs', 'EtgMultiplayerPlayout.cs', 'EtgMultiplayerSampleHistory.cs', 'EtgMultiplayerProjectileWire.cs',
        'EtgMultiplayerPacketSlice.cs')) {
        $sources[$file] = if ($SourceRevision) {
            $lines = @(& git -C (Split-Path -Parent $sourceRoot) show ($SourceRevision + ':src/' + $file))
            if ($LASTEXITCODE -ne 0) { throw "Cannot read source revision: $file" }
            $lines -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $sourceRoot $file)) }
    }
    $source = $sources['EtgMultiplayerCompanions.cs']
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $patterns = @(
        @{ Names = $Methods; Pattern = '(?ms)^        private [^\r\n]*\b{0}\([^)]*\).*?^        \}' },
        @{ Names = $Classes; Pattern = '(?ms)^        private sealed class {0}\b.*?^        \}' },
        @{ Names = $Constants; Pattern = '(?m)^        private const [^;\r\n]*\b{0}\b[^;]*;' },
        @{ Names = $Fields; Pattern = '(?ms)^        private [^;]*\b{0}\s*=.*?;' }
    )
    foreach ($group in $patterns) {
        foreach ($name in $group.Names) {
            $pattern = $group.Pattern.Replace('{0}', [regex]::Escape($name))
            $matches = [regex]::Matches($source, $pattern)
            if ($matches.Count -ne 1) { throw "Product member extraction mismatch: $name" }
            $pieces.Add($matches[0].Value)
        }
    }
    $phaseBlend = [regex]::Match($source, '(?m)^        private const [^;\r\n]*\bCompanionPhaseBlend\b[^;]*;')
    if ($phaseBlend.Success -and $Constants -notcontains 'CompanionPhaseBlend') { $pieces.Add($phaseBlend.Value) }
    $revision = [regex]::Match($sources['EtgMultiplayerProtocol.cs'], 'public const byte Revision = (\d+);')
    if (-not $revision.Success) { throw 'Protocol revision extraction mismatch' }
    $pieces.Add('private const byte ProtocolRevision = ' + $revision.Groups[1].Value + ';')
    $pieces.Add('private readonly CompatPickupWireMap pickupWireMap = InstalledPickupFixture.Build(new Gun {PickupObjectId=100}, new Gun {PickupObjectId=107}, new PassiveItem {PickupObjectId=260}, new PassiveItem {PickupObjectId=263});')
    $pieces.Add('} }')
    $paths = [Collections.Generic.List[string]]::new()
    $product = Join-Path $Run.Scratch 'Product.cs'
    [IO.File]::WriteAllText($product, ($pieces -join "`n"))
    $paths.Add($product)
    foreach ($file in @('EtgMultiplayerCompanionsWire.cs', 'EtgMultiplayerPlayout.cs', 'EtgMultiplayerSampleHistory.cs',
        'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerPacketSlice.cs')) {
        $path = Join-Path $Run.Scratch $file
        [IO.File]::WriteAllText($path, $sources[$file])
        $paths.Add($path)
    }
    return $paths.ToArray()
}

function Invoke-CompanionFixture([string]$OutputDirectory, [string]$SourceDirectory, [string]$SourceRevision,
    [string[]]$Methods, [string[]]$Classes, [string[]]$Constants, [string[]]$Fields,
    [string[]]$Fixtures, [string]$Entry, [string]$Summary, [int]$Issue,
    [switch]$CompileOnly, [switch]$ExpectRegression, [switch]$SharedBoundaries,
    [string]$Scope = 'Actual extracted product methods and wire/playout classes; game objects, prefab construction and packet transport are CLR boundaries.') {
    $run = New-OfflineFixture $OutputDirectory 'etgm-'
    $result = [ordered]@{
        issue = $Issue; status = 'blocked'; sourceDirectory = $SourceDirectory; sourceRevision = $SourceRevision
        native = $false; window = 'NOT_USED'
        scope = $Scope
        methods = $Methods; runs = $run.Runs; expectedRegression = [bool]$ExpectRegression
        compileExit = -1; testExit = $null; checks = 0; failures = $null; failedCases = @()
    }
    $failure = $null
    try {
        $files = @(Export-CompanionFixtureProduct $run $SourceDirectory $SourceRevision $Methods $Classes $Constants $Fields)
        if ($SharedBoundaries) {
            $boundaries = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CompanionLuteBuffTests.cs'))
            $marker = [regex]::Match($boundaries, '(?m)^namespace EtgMultiplayer')
            if (-not $marker.Success) { throw 'Shared boundary marker missing' }
            $path = Join-Path $run.Scratch 'Boundaries.cs'
            [IO.File]::WriteAllText($path, $boundaries.Substring(0, $marker.Index))
            $files += $path
        }
        $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        $executable = Join-Path $run.Scratch 'Fixture.exe'
        $arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', '/reference:System.dll', '/reference:System.Core.dll', '/define:INSTALLED_PICKUP_FIXTURE;VITALS_STOCK',
            ('-main:' + $Entry), ('-out:' + $executable)) + $files + $Fixtures + @(Get-CompanionStockMapInputs $SourceDirectory)
        $compile = Invoke-OfflineFixtureProcess $run $compiler $arguments 'compile'
        $result.compileExit = $compile.ExitCode
        if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Companion fixture compilation failed' }
        $result.status = 'compiled'
        if (-not $CompileOnly) {
            $result.status = 'failed'
            $test = Invoke-OfflineFixtureProcess $run $executable @() 'test'
            $result.testExit = $test.ExitCode
            Write-Output $test.Text
            $match = [regex]::Match($test.Text, [regex]::Escape($Summary) + ' checks=(\d+) failures=(\d+) native=false')
            if (-not $match.Success) { throw 'Missing companion fixture summary' }
            $result.checks = [int]$match.Groups[1].Value
            $result.failures = [int]$match.Groups[2].Value
            $result.failedCases = @($test.Text -split '\r?\n' | Where-Object { $_ -like 'FAIL *' })
            if ($ExpectRegression) {
                if ($test.ExitCode -eq 0 -or $result.failures -eq 0) { throw 'Expected baseline regression was not observed' }
                $result.status = 'expected-regression'
            } else {
                if ($test.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'Companion fixture behavior regression failed' }
                $result.status = 'passed'
            }
        }
    } catch {
        $failure = $_
        $result.error = $_.Exception.Message
    } finally {
        try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
        catch { $result.cleanup = 'blocked'; $result.cleanupReason = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
        $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8NoBOM
        Write-Output ('COMPANION_FIXTURE_RESULT ' + (Join-Path $run.Output 'result.json'))
    }
    if ($null -ne $failure) { throw $failure }
}
