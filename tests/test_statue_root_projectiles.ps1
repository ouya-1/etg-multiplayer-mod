$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\statue-root-projectile-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src\EtgMultiplayerProjectiles.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; public partial class EtgMultiplayerPlugin {')
foreach ($name in @('EnemyBankProjectileCreated','IsStatueRootBank','HandleTrapBankProjectile',
    'TrapSuppressionAllowed','TrapBulletResourceHash','EnsureTrapBulletIndex')) {
    $m = [regex]::Matches($body, '(?ms)^        (?:private|public|internal) [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if ($m.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($m[0].Value)
}
$m = [regex]::Matches($body, '(?ms)^        private Projectile LookupTrapBulletPrefab\(uint hash\).*?^        \}')
if ($m.Count -ne 1) { throw 'Hash lookup extraction mismatch' }
$pieces.Add($m[0].Value)
$pieces.Add('}')
$baseline = $pieces -join "`r`n"
$extracted = Join-Path $run 'StatueRootMethods.cs'
[IO.File]::WriteAllText($extracted, $baseline)
$fixture = Join-Path $PSScriptRoot 'StatueRootProjectileTests.cs'
Copy-Item $source,$fixture,$PSCommandPath -Destination $run
@($source,$fixture,$PSCommandPath,$extracted) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content (Join-Path $run 'source-manifest.json') -Encoding utf8
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'StatueRootTests.exe'
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture
if ($LASTEXITCODE -ne 0) { throw "Root compilation failed: $run" }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Root regression failed: $run" }
$mutations = @(
    @{ Name='root-not-exempted'; Old='if (!lotjBank && !statueRoot)'; New='if (!lotjBank)'; Failure='native root shot reaches shared bank fingerprint transport' },
    @{ Name='root-component-not-identity'; Old='root != null && root.bulletBank == bank'; New='root != null'; Failure='component presence cannot replace exact bank identity' },
    @{ Name='child-misclassified-as-root'; Old='bank.GetComponent<BossStatuesController>()'; New='bank.GetComponentInParent<BossStatuesController>()'; Failure='exact authored root bank is recognized despite GameActor' },
    @{ Name='root-after-aiactor-branch'; Old='if (IsStatueRootBank(__instance))'; New='if (false)'; Failure='root classification precedes optional AIActor branch' },
    @{ Name='root-index-still-filtered'; Old=' && !IsStatueRootBank(bank)'; New=''; Failure='client indexes exact root bank with GameActor' },
    @{ Name='session-gate-removed'; Old='if (!sessionStarted) return;'; New=''; Failure='root capture requires live session' },
    @{ Name='host-gate-removed'; Old='if (!hosting) return;'; New=''; Failure='root capture requires host authority' },
    @{ Name='fingerprint-damaged'; Old='(ushort)hash, (byte)(hash >> 16), (byte)(hash >> 24)'; New='(ushort)hash, 0, 0'; Failure='native root shot reaches shared bank fingerprint transport' },
    @{ Name='unresolved-duplicate-suppressed'; Old='return authorityWindowOpen && locallyResolvable;'; New='return authorityWindowOpen;'; Failure='unresolvable root shot remains fail open' },
    @{ Name='unauthorized-duplicate-suppressed'; Old='return authorityWindowOpen && locallyResolvable;'; New='return locallyResolvable;'; Failure='client cannot suppress without observed host authority' }
)
foreach ($m in $mutations) {
    if ([regex]::Matches($baseline,[regex]::Escape($m.Old)).Count -ne 1) { throw "Mutation not unique: $($m.Name)" }
    $cs = Join-Path $run ($m.Name+'.cs'); $mutantExe = Join-Path $run ($m.Name+'.exe')
    [IO.File]::WriteAllText($cs,$baseline.Replace($m.Old,$m.New))
    & $csc -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $cs $fixture *> (Join-Path $run ($m.Name+'-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Mutation must compile: $($m.Name)" }
    $output = & $mutantExe; $code = $LASTEXITCODE
    $output | Set-Content (Join-Path $run ($m.Name+'-result.log')) -Encoding utf8
    if ($code -eq 0 -or ($output -join "`n") -notmatch [regex]::Escape('FAIL '+$m.Failure)) { throw "Expected root mutation not detected: $($m.Name)" }
    Write-Output "MUTATION-CAUGHT $($m.Name)"
}
Write-Output "STATUE-ROOT-PROJECTILE-EVIDENCE $run"
