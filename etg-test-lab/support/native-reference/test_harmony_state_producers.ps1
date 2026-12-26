#requires -Version 7.0
param([Parameter(Mandatory)][string]$GameRoot)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
$core = Join-Path $GameRoot 'BepInEx/core'
$managed = Join-Path $GameRoot 'EtG_Data/Managed'
$csc = Join-Path $env:SystemRoot 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$out = (New-Item -ItemType Directory -Path (Join-Path $env:TEMP ('state-review-' + [guid]::NewGuid().ToString('N')))).FullName
$owner = (Get-Acl -LiteralPath $out).Owner
$cecil = Join-Path $out 'Mono.Cecil.dll'
$checker = Join-Path $out 'Checker.exe'
$fixture = Join-Path $out 'StateProbe.dll'
try {
    Copy-Item -LiteralPath (Join-Path $core 'Mono.Cecil.dll') -Destination $cecil
    & $csc /nologo /langversion:5 /optimize+ "/r:$cecil" "/out:$checker" (Join-Path $repo 'tools/HarmonyContractChecker.cs')
    if ($LASTEXITCODE) { throw 'Checker compilation failed' }
    $expected = @{
        Unwired = 'no static caller (verify wiring): System.Void StateProbe::NoCaller'
        Exclusive = 'exclusive paths per installer call'
        Shared = 'verify co-installation and intentional sharing'
    }
    foreach ($mode in 'INVALID','VALID') {
        & $csc /noconfig /nologo /nostdlib+ /langversion:5 /optimize+ /target:library "/define:$mode" "/out:$fixture" `
            "/r:$managed/mscorlib.dll" "/r:$managed/System.dll" "/r:$managed/System.Core.dll" "/r:$core/0Harmony.dll" (Join-Path $PSScriptRoot 'HarmonyStateProducers.cs')
        if ($LASTEXITCODE) { throw "Probe compilation failed: $mode" }
        $report = @(& $checker $fixture $managed $core --pairs)
        $exitCode = $LASTEXITCODE
        $reviews = @($report -cmatch '^\[REVIEW\]\[StateProducers\]')
        $errors = @($report -cmatch '^\[ERROR\]')
        $invalid = $mode -eq 'INVALID'
        if ($exitCode -ne [int]$invalid -or $reviews.Count -ne (3 + [int]$invalid)) {
            $report | Write-Output
            throw "Unexpected review set or exit code: $mode ($exitCode)"
        }
        foreach ($target in $expected.Keys) {
            $row = @($reviews -clike "*StateProbe::${target}()*")
            if ($row.Count -ne 1 -or !$row[0].Contains($expected[$target]) -or !$row[0].Contains('owner=StateProbe | distinct=2') -or
                !$row[0].Contains('First(System.Boolean&) out __state') -or !$row[0].Contains('Second(System.Boolean&) ref __state')) {
                throw "Missing distinct producers or review reason: $target"
            }
        }
        $separate = @($report -cmatch '^PAIR .*\| prefix \| System.Void StateProbe::Separate\(\)')
        $repeated = @($report -cmatch '^PAIR .*\| prefix \| System.Void StateProbe::Repeated\(\)')
        if ($separate.Count -ne 2 -or !($separate -clike '*StateProbe/OtherOwner::Second(*') -or
            $repeated.Count -ne (1 + [int]$invalid) -or ($repeated -cnotlike '*StateProbe::First(*') -or
            ($reviews -cmatch 'StateProbe::(Separate|Repeated)\(')) { throw 'Split owners or repeated producer misclassified' }
        if ($invalid -and ($errors.Count -ne 3 -or !($errors -cmatch '^\[ERROR\]\[PossibleDuplicate\].*::Repeated\(') -or
            !($errors -cmatch '^\[ERROR\]\[SharedState\].*::Missing\(') -or !($errors -cmatch '^\[ERROR\]\[SharedState\].*::Incompatible\(') -or
            !($reviews -clike '*StateProbe::Incompatible()*'))) { throw 'Lost duplicate, missing producer or incompatible state diagnostics' }
        if ($invalid) { 'Expected rejections: duplicate registration, incompatible state, missing producer.' }
        else { 'REVIEW: no static caller, exclusive paths, intentional sharing to verify. No review: separate owners or converging paths.' }
    }
    'PASS checker metadata controls only: no installation or runtime coverage inferred.'
} finally {
    $dir = Get-TestInputPlainItem $out
    if ((Get-Acl -LiteralPath $dir.FullName).Owner -cne $owner) { throw 'Checker output owner changed' }
    foreach ($path in $fixture,$checker,$cecil) {
        if (Test-Path -LiteralPath $path) {
            $file = Get-TestInputPlainItem $path
            if ($file.DirectoryName -ne $out) { throw 'Unexpected checker output path' }
            [IO.File]::Open($path, 'Open', 'Read', 'None').Dispose()
            Remove-Item -LiteralPath $path
        }
    }
    [IO.Directory]::Delete($out)
}
