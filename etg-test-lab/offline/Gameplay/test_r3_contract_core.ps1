$ErrorActionPreference = 'Stop'

function Assert-PlainScratch([string]$path) {
    for ($a=$path; $a; $a=Split-Path -Parent $a) {
        if ((Test-Path -LiteralPath $a) -and ((Get-Item -LiteralPath $a -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Linked scratch path: $a"
        }
    }
}

function Remove-OwnedScratch([string]$path,[string]$owner,[string[]]$names) {
    Assert-PlainScratch $path
    if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch owner changed.' }
    $files=@(Get-ChildItem -LiteralPath $path -Force)
    foreach ($f in $files) {
        if ($f.PSIsContainer -or ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $f.Name -notin $names -or (Get-Acl -LiteralPath $f.FullName).Owner -ne $owner) {
            throw "Unexpected scratch entry: $($f.FullName)"
        }
    }
    foreach ($f in $files) { [IO.File]::Delete($f.FullName) }
    [IO.Directory]::Delete($path,$false)
}


function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$temp = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
$out = Join-Path $temp ('r3-contract-core-' + [guid]::NewGuid().ToString('N'))
if (-not [IO.Path]::IsPathFullyQualified($out) -or [IO.Path]::GetDirectoryName($out) -ine $temp -or (Test-Path -LiteralPath $out)) {
    throw 'Fresh direct TEMP child required.'
}
Assert-PlainScratch $out
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$owned = @('R3LegacyIncomeReference.cs','R3ContractMain.cs','R3ContractCore.exe','compile.log','result.log','contracts.tsv','contracts.tsv.pending','result.json')
try {
$sources = @(
    (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerRecoveryReadiness.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerIncome.cs'),
    (Join-Path $project 'etg-test-lab/support/R3ContractTests.cs')
)
foreach ($source in $sources) { $owned += Split-Path -Leaf $source; Copy-Item -LiteralPath $source -Destination $out }
$frozen = @($sources | ForEach-Object { Join-Path $out (Split-Path -Leaf $_) })
foreach ($leaf in 'R3LegacyIncomeReference.cs','R3ContractMain.cs') {
    $ref = "34fe8d50f:tests/$leaf"
    $lines = git --no-optional-locks --no-lazy-fetch --no-replace-objects -C $project show --no-ext-diff --no-textconv $ref
    if ($LASTEXITCODE -ne 0 -or !$lines) { throw "Missing immutable R3 companion: $ref" }
    $path = Join-Path $out $leaf
    [IO.File]::WriteAllText($path, ($lines -join [Environment]::NewLine), [Text.UTF8Encoding]::new($false))
    $frozen += $path
}
$exe = Join-Path $out 'R3ContractCore.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -langversion:5 "-out:$exe" @frozen *> (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "R3 core compile failed: $out" }
& $exe $out | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw "R3 core cases failed: $out" }
$rows = @(Get-Content -LiteralPath (Join-Path $out 'contracts.tsv') | Where-Object { $_ -match '^R3-C\d+\t' })
$positive = @($rows | Where-Object { $_ -match '^R3-C12\t' })
if ($positive.Count -ne 1 -or $rows.Count -ne 11) { throw 'Incomplete R3 case table.' }
$counterexamples = @($rows | Where-Object { $_ -notmatch '^R3-C12\t' -and ($_ -split '\t')[2] -ceq 'FAIL-as-expected' })
Write-Output ('R3 checked {0} cases; {1} historical counterexamples; C12 positive regression only; C04 admission-ready Boolean, not the full readiness pipeline.' -f $rows.Count,$counterexamples.Count)
[ordered]@{
    status = 'CORE_CONTRACT_PASS'
    scope = 'Income and claim contracts. C04 covers the ready Boolean only. C12 is positive, not a historical counterexample.'
    inputs = @($sources) + @('34fe8d50f:tests/R3LegacyIncomeReference.cs','34fe8d50f:tests/R3ContractMain.cs')
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "R3_CORE_EVIDENCE $out"
} finally {
    Remove-OwnedScratch $out $owner $owned
}
