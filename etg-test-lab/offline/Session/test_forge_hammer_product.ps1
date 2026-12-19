param([string]$OutputDirectory)
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = (Join-Path $PSScriptRoot '../../..')
if (-not $OutputDirectory) { $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('etgm430-product-' + [Guid]::NewGuid().ToString('N')) }
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $run) { throw 'Output directory must be new' }
$null = New-Item -ItemType Directory -Path $run
Write-Output "FORGE-HAMMER-PRODUCT-OUTPUT $run"
$files = @(
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerForgeHammer.cs')
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerForgeHammerWire.cs')
    (Join-Path $project 'etg-test-lab/offline/Networking/ForgeHammerProductTests.cs')
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProjectileWire.cs')
)
$projectileSource = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProjectileSnapshotRoute.cs'
$projectileBody = [IO.File]::ReadAllText($projectileSource)
$writer = [regex]::Matches($projectileBody, '(?ms)^        internal static void WriteRecord\([^)]*\).*?^        \}')
if ($writer.Count -ne 1) { throw 'Expected one actual 0x30 record writer' }
$protocol = [IO.File]::ReadAllText((Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProtocol.cs'))
$revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);')
if (-not $revision.Success) { throw 'Missing product protocol revision' }
$extracted = Join-Path $run 'ForgeHammerProjectileWriter.cs'
[IO.File]::WriteAllText($extracted, 'using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + "`n" +
    'private const byte ProtocolRevision = ' + $revision.Groups[1].Value + ';' + "`n" + $writer[0].Value + "`n}}")
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $run 'ForgeHammerProductTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" @files $extracted *> (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { Get-Content -LiteralPath (Join-Path $run 'compile.log'); throw 'Forge hammer product-source fixture compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $run 'product.log')
$exit = $LASTEXITCODE
@{ productSource = $files[0..1]; native = $false; fullPluginCompile = $false; exit = $exit; status = 'positive-only'; outputDirectory = $run } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Output "FORGE-HAMMER-PRODUCT-EVIDENCE $run"
if ($exit -ne 0) { throw 'Forge hammer product-source fixture failed' }
$body = [IO.File]::ReadAllText($files[0])
$mutations = @(
    @{ Name = 'repeated-impact'; Old = 'frame.Phase == ForgeHammerPhase.Grounded && frame.Impact > binding.AppliedImpact'; New = 'frame.Phase == ForgeHammerPhase.Grounded'; Expected = 'same impact preserves once only owner damage' },
    @{ Name = 'no-danger-body'; Old = 'body.enabled = (frame.Flags & ForgeHammerWire.BodyEnabled) != 0;'; New = 'body.enabled = false;'; Expected = 'real danger body retained' },
    @{ Name = 'replay-native-events'; Old = 'animator.Play(clip, (displayFrame + 0.001f) / clip.fps, clip.fps, true);'; New = 'animator.Play(clip, (displayFrame + 0.001f) / clip.fps, clip.fps, false);'; Expected = 'all four exact animation sprite visibility without events' },
    @{ Name = 'wrong-projectile-kind'; Old = 'RegisterHostProjectile(projectile, TrapOwnerFamily, ForgeHammerProjectileKind,'; New = 'RegisterHostProjectile(projectile, TrapOwnerFamily, 0,'; Expected = 'hammer named bank kind resolves independent of turret content index' },
    @{ Name = 'lose-impact-identities'; Old = 'binding.ImpactProjectiles.Add(id);'; New = 'binding.ImpactProjectiles.Clear();'; Expected = 'same impact carries exact twelve 0x30 projectile identities' }
)
foreach ($mutation in $mutations) {
    if ([regex]::Matches($body, [regex]::Escape($mutation.Old)).Count -ne 1) { throw "Mutation extraction mismatch: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    [IO.File]::WriteAllText($mutant, $body.Replace($mutation.Old, $mutation.New))
    & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $files[1] $files[2] $files[3] $extracted *> (Join-Path $run ($mutation.Name + '-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Mutation must compile: $($mutation.Name)" }
    $output = & $mutantExe
    $mutantExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '-product.log')) -Encoding utf8
    if ($mutantExit -eq 0 -or ($output -join "`n") -notmatch [regex]::Escape($mutation.Expected)) { throw "Mutation not detected: $($mutation.Name)" }
    Write-Output "MUTATION-CAUGHT $($mutation.Name)"
}
@{ productSource = @($files[0], $files[1], $files[3], $projectileSource); native = $false; fullPluginCompile = $false; exit = $exit; status = 'completed'; mutationsCaught = $mutations.Count; outputDirectory = $run } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
exit 0
