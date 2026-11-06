$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\boss-child-coverage-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src\EtgMultiplayerBossChildren.cs'
$text = [IO.File]::ReadAllText($source)
$method = [regex]::Matches($text, '(?ms)^        private static bool HasMirroredBossChildren\(AIActor actor\).*?^        \}')
if ($method.Count -ne 1) { throw 'Coverage method extraction mismatch' }
$code = 'public partial class EtgMultiplayerPlugin {' + $method[0].Value + '}'
$extracted = Join-Path $run 'Coverage.cs'
[IO.File]::WriteAllText($extracted, $code)
$fixture = Join-Path $PSScriptRoot 'BossChildrenCoverageTests.cs'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'Coverage.exe'
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture
if ($LASTEXITCODE -ne 0) { throw 'Coverage compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Coverage regression failed' }
foreach ($component in @('TankTreaderController','BossStatueController','HighPriestIntroDoer','BossDoorMimicIntroDoer','MetalGearRatController')) {
    $before = ' || actor.GetComponent<' + $component + '>() != null'
    if (-not $code.Contains($before)) { throw "Mutation target missing: $component" }
    $mutant = Join-Path $run ($component + '.cs')
    [IO.File]::WriteAllText($mutant, $code.Replace($before, ''))
    $mutantExe = Join-Path $run ($component + '.exe')
    & $csc -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $component" }
    $output = & $mutantExe 2>&1 | Out-String
    [IO.File]::WriteAllText((Join-Path $run ($component + '.log')), $output)
    if ($LASTEXITCODE -eq 0 -or -not $output.Contains("FAIL child pose included $component")) { throw "Mutation escaped: $component" }
    Write-Output "MUTATION-REJECTED $component"
}
foreach ($guid in @(@('c367f00240a64d5d9f3c26484dc35833', 'Meduzi authored crawl pose included'),
    @('566ecca5f3b04945ac6ce1f26dedbf4f', 'MineFlayer countdown ring GUID included'),
    @('5e0af7f7d9de4755a68d2fd3bbc15df4', 'Cannonbalrog authored eyes included'))) {
    $before = ' || actor.EnemyGuid == "' + $guid[0] + '"'
    if (-not $code.Contains($before)) { throw "GUID mutation target missing: $($guid[0])" }
    $mutant = Join-Path $run ('guid-' + $guid[0] + '.cs')
    [IO.File]::WriteAllText($mutant, $code.Replace($before, ''))
    $mutantExe = Join-Path $run ('guid-' + $guid[0] + '.exe')
    & $csc -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture
    if ($LASTEXITCODE -ne 0) { throw "GUID mutation compilation failed: $($guid[0])" }
    $output = & $mutantExe 2>&1 | Out-String
    [IO.File]::WriteAllText((Join-Path $run ('guid-' + $guid[0] + '.log')), $output)
    if ($LASTEXITCODE -eq 0 -or -not $output.Contains("FAIL " + $guid[1])) { throw "GUID mutation escaped: $($guid[0])" }
    Write-Output "MUTATION-REJECTED guid-$($guid[0])"
}
foreach ($required in @('sprite.transform.eulerAngles.z',
    'sprite.transform.rotation = Quaternion.Euler(0f, 0f, BitConverter.ToSingle(packet, at + 24));',
    'sprite.SetSprite(children.collections[BitConverter.ToUInt32(packet, at + 4)],',
    'bool valid = packet[6] == children.parts.Count;', 'if (!valid)')) {
    if (-not $text.Contains($required)) { throw "Authoritative child pose integration missing: $required" }
}
@($source, $fixture, $PSCommandPath, $extracted) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
Write-Output "BOSS-CHILD-COVERAGE-EVIDENCE $run"
