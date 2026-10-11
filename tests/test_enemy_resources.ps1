$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\enemy-resources-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src\EtgMultiplayerEnemyResources.cs'
$codec = Join-Path $project 'src\EtgMultiplayerProjectileDescriptor.cs'
$fixture = Join-Path $PSScriptRoot 'EnemyResourceTests.cs'
Copy-Item -LiteralPath $source, $codec, $fixture -Destination $run
$copiedSource = Join-Path $run 'EtgMultiplayerEnemyResources.cs'
$copiedCodec = Join-Path $run 'EtgMultiplayerProjectileDescriptor.cs'
$copiedFixture = Join-Path $run 'EnemyResourceTests.cs'
$exe = Join-Path $run 'EnemyResourceTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -langversion:5 "-out:$exe" $copiedSource $copiedCodec $copiedFixture
if ($LASTEXITCODE -ne 0) { throw "Enemy resource compilation failed: $run" }
@($source, $codec, $fixture, $PSCommandPath, $copiedSource, $copiedCodec, $copiedFixture) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Enemy resource regression failed: $run" }
$mutations = @(
    @{ Name = 'shared-component-identity'; Before = 'return StatueResourcePrefix + actor.name;'; After = 'return StatueDatabaseGuid;'; Expected = 'FAIL four distinct component identities' },
    @{ Name = 'wrong-component-template'; Before = 'FindStatueResourcePart(dummy.realPrefab, partName)'; After = 'FindStatueResourcePart(dummy.realPrefab, "AK47")'; Expected = 'FAIL exact template despite sibling order Uzi' }
)
foreach ($mutation in $mutations) {
    $original = [IO.File]::ReadAllText($copiedSource)
    if (-not $original.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $original.Replace($mutation.Before, $mutation.After))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $copiedCodec $copiedFixture
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
    $output = @(& $mutantExe)
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log')) -Encoding utf8
    if ($code -eq 0 -or $output -notcontains $mutation.Expected) { throw "Mutation not detected: $($mutation.Name)" }
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
Write-Output "ENEMY-RESOURCE-EVIDENCE $run"
