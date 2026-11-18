#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$Revision,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $out)) { throw 'FRESH_ABSOLUTE_OUTPUT_REQUIRED' }
$common = git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir
$native = Join-Path (Split-Path $common -Parent) 'decompiled'
$controller = Get-Content -LiteralPath (Join-Path $native 'DraGunController.cs') -Raw
$script = Get-Content -LiteralPath (Join-Path $native 'DraGunSpotlight1.cs') -Raw
$update = [regex]::Match($controller, '(?s)\t\tif \(SpotlightEnabled\).*?(?=\t\tif \(isAdvanced \|\|)').Value
$activation = [regex]::Match($script, '(?s)\t\tyield return Wait\(30\);.*?(?=\t\tStartTask\(UpdateSpotlightShrink)').Value
if (-not $update -or -not $activation) { throw 'NATIVE_SPOTLIGHT_SOURCE_MISSING' }
$activation = $activation.Replace('base.BulletBank.aiActor', 'BulletBank')
$shrink = [regex]::Match($script, '(?ms)^\tprivate IEnumerator UpdateSpotlightShrink\(\).*?^\t\}').Value
if (-not $shrink) { throw 'NATIVE_SPOTLIGHT_SHRINK_MISSING' }
$shrink = $shrink.Replace('private IEnumerator UpdateSpotlightShrink()', 'public IEnumerator Shrink()').Replace('base.Tick', 'Tick').Replace('base.BulletBank.GetComponent<DraGunController>()', 'controller')
$null = New-Item -ItemType Directory -Path $out
$source = "using UnityEngine; using System.Collections; public partial class DraGunController { public void UpdateSpotlight() { $update } } public partial class SpotlightAttackInput { public IEnumerator Activate() { var dragunController=controller; $activation } $shrink }"
$inputPath = Join-Path $out 'NativeSpotlightInput.cs'
[IO.File]::WriteAllText($inputPath, $source, [Text.UTF8Encoding]::new($false))
$paths = 'EtgMultiplayerDragunIntroSampler.cs','EtgMultiplayerDragunIntroVisual.cs','EtgMultiplayerDragunIntroResources.cs',
    'EtgMultiplayerDragunIntroWire.cs','EtgMultiplayerBossChildrenWire.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs'
$sources = @($paths | ForEach-Object {
    if (!$Revision) { Join-Path $SourceDirectory $_ }
    else {
        $lines = git -C $PSScriptRoot show "${Revision}:src/$_"
        if ($LASTEXITCODE) { throw "Missing source in $Revision" }
        $snapshot = Join-Path $out $_
        [IO.File]::WriteAllText($snapshot, ($lines -join "`n"), [Text.UTF8Encoding]::new($false))
        $snapshot
    }
})
$sources += Join-Path $PSScriptRoot 'DragunIntroSamplerVisualTests.cs'
$sources += $inputPath
$exe = Join-Path $out 'tests.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -noconfig -utf8output -langversion:5 -r:System.dll -r:System.Core.dll "-out:$exe" @sources 2>&1 | Tee-Object -FilePath (Join-Path $out 'compile.log')
if ($LASTEXITCODE) { throw 'DRAGUN_SAMPLER_VISUAL_COMPILE_FAILED' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'test.log')
if ($LASTEXITCODE) { throw 'DRAGUN_SAMPLER_VISUAL_TEST_FAILED' }
