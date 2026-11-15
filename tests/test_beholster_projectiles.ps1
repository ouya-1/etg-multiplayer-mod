#requires -Version 7.0
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\beholster-projectiles-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src\EtgMultiplayerBeholsterProjectiles.cs'
$fixture = Join-Path $PSScriptRoot 'BeholsterProjectileTests.cs'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$sharedSource = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPlayerShots.cs'))
$sharedSyntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sharedSource).GetRoot()
$sharedMembers = [Collections.Generic.List[string]]::new()
foreach ($name in @('PlayerShotSprite', 'TryGunShotModule', 'GunShotProjectileAt', 'DescribeGunShot',
    'PlayerShotFrameMatches', 'ResolvePlayerShotPrefab')) {
    $nodes = @($sharedSyntax.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $name -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($nodes.Count -ne 1) { throw "Expected one shared gun descriptor method: $name" }
    $sharedMembers.Add($sharedSource.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
}
$sharedPath = Join-Path $run 'SharedGunDescriptor.cs'
[IO.File]::WriteAllText($sharedPath,
    "using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($sharedMembers -join "`n") + "`n} }", [Text.UTF8Encoding]::new($false))
function Invoke-Suite([string]$label, [string]$product) {
    $productPath = Join-Path $run ($label + '.cs')
    [IO.File]::WriteAllText($productPath, $product)
    $exe = Join-Path $run ($label + '.exe')
    $compile = @(& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $productPath $sharedPath $fixture 2>&1 | ForEach-Object { "$_" })
    [IO.File]::WriteAllLines((Join-Path $run ($label + '-compile.log')), $compile)
    if ($LASTEXITCODE -ne 0) { throw "Beholster projectile compilation failed: $label $($compile -join '; ')" }
    $lines = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $text = $lines -join [Environment]::NewLine
    $exit = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $run ($label + '.log')), $text)
    $script:SuiteResult = [pscustomobject]@{ exit=$exit; text=$text }
}
$body = [IO.File]::ReadAllText($source)
Invoke-Suite 'baseline' $body
$baseline = $script:SuiteResult
$baseline.text | Write-Output
if ($baseline.exit -ne 0 -or -not $baseline.text.Contains('BEHOLSTER_PROJECTILES PASS')) { throw "Beholster projectile baseline failed: $run" }
$mutations = @(
    @{ Name='omit-callback'; Before='gun.PostProcessProjectile += source.observer;'; After=''; Expected='FAIL grenade uses exact native gun descriptor' },
    @{ Name='generic-gun-admission'; Before='if (!IsBeholsterChildActor(actor)) return null;'; After='if (false) return null;'; Expected='FAIL other enemy gun never enters Beholster channel' },
    @{ Name='wrong-owner'; Before='|| !object.ReferenceEquals(gun.CurrentOwner, source.actor)) return;'; After=') return;'; Expected='FAIL native callback must bind the owning Beholster' },
    @{ Name='skip-retire'; Before='if (source.gun != null && source.observer != null)
                    source.gun.PostProcessProjectile -= source.observer;'; After='if (false) source.gun.PostProcessProjectile -= source.observer;'; Expected='FAIL retire unsubscribes gun 0' },
    @{ Name='drop-dedup'; Before='|| hostProjectileIds.ContainsKey(shot) || remoteProjectileIds.ContainsKey(shot)) return;'; After=') return;'; Expected='FAIL repeated native callback does not duplicate registration' },
    @{ Name='client-native-authority'; Before='if (!sessionStarted || !hosting || IsClient || shot == null) return;'; After='if (!sessionStarted || !hosting || shot == null) return;'; Expected='FAIL client callback never registers authority shots' },
    @{ Name='stock-gun-override-regression'; Before='if (tentacle.OverrideProjectile != null && ProjectileMatches(tentacle.OverrideProjectile, shot, false))'; After='if (false && tentacle.OverrideProjectile != null && ProjectileMatches(tentacle.OverrideProjectile, shot, false))'; Expected='FAIL override uses sorted tentacle identity 0' },
    @{ Name='hierarchy-order-template-regression'; Before='ordered.Sort(delegate(BeholsterTentacleController a, BeholsterTentacleController b) {'; After='if (false) ordered.Sort(delegate(BeholsterTentacleController a, BeholsterTentacleController b) {'; Expected='FAIL override uses sorted tentacle identity 0' },
    @{ Name='template-gun-identity-check'; Before='return tentacle.GunId == state.template ? tentacle.OverrideProjectile : null;'; After='return tentacle.OverrideProjectile;'; Expected='FAIL gun id must agree with sorted tentacle index' }
)
foreach ($mutation in $mutations) {
    if (-not $body.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    Invoke-Suite $mutation.Name $body.Replace($mutation.Before, $mutation.After)
    $result = $script:SuiteResult
    $raw = [IO.File]::ReadAllText((Join-Path $run ($mutation.Name + '.log')))
    $normalized = [regex]::Replace($raw, '\s+', ' ')
    $expectedToken = 'TEST-FAIL\s+InvalidOperationException\s+' + [regex]::Escape($mutation.Expected).Replace('\ ', '\s+')
    if ($result.exit -eq 0 -or $normalized -notmatch $expectedToken) { throw "Mutation not detected: $($mutation.Name) exit=$($result.exit) token=$expectedToken match=$($normalized -match $expectedToken) text=$normalized" }
    Write-Output "MUTATION DETECTED $($mutation.Name)"
}
# Compile the untouched product file against the real game API too. The stubs only execute
# event/lifetime logic; this catches a fictitious Gun/Volley/tentacle member before native.
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed'
$references = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll') |
    ForEach-Object { '-r:' + (Join-Path $managed $_) }
& $compiler -noconfig -nologo -utf8output -codepage:65001 -nostdlib+ -target:library -langversion:5 `
    "-out:$run\real-engine-api.dll" @references $source $sharedPath (Join-Path $PSScriptRoot 'BeholsterProjectileRealApi.cs')
if ($LASTEXITCODE -ne 0) { throw "Real engine API compile failed: $run" }
Write-Output 'REAL-ENGINE-API-COMPILE PASS nativeUnityExecution=False'
@($source, $fixture, $PSCommandPath, (Join-Path $PSScriptRoot 'BeholsterProjectileRealApi.cs')) |
    ForEach-Object { Get-FileHash -LiteralPath $_ } | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
Write-Output "BEHOLSTER-PROJECTILES SUITE PASS $run"
