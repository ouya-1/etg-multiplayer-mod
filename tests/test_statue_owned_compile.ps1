$ErrorActionPreference = 'Stop'
$root = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon'
$mod  = Join-Path $root 'multiplayer_mod'
$managed = Join-Path $root 'EtG_Data\Managed'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $mod 'build\probe-full\statue-owned-probe.dll'
New-Item -ItemType Directory -Force -Path (Split-Path $out) | Out-Null

# Only the OWNED statue surface plus the shims it needs, compiled against the real
# Unity/Assembly-CSharp metadata so the engine API usage is validated as shipped.
$src = @(
    'src\EtgMultiplayerProtocol.cs',
    'src\EtgMultiplayerReliableStream.cs',
    'src\EtgMultiplayerBossChildrenWire.cs',
    'src\EtgMultiplayerBeholsterChargeWire.cs',
    'src\EtgMultiplayerStatueEyeWire.cs',
    'src\EtgMultiplayerStatueTrailWire.cs',
    'src\EtgMultiplayerStatueTrailGeometry.cs',
    'src\EtgMultiplayerStatueTrailResources.cs',
    'src\EtgMultiplayerStatueTrail.cs',
    'src\EtgMultiplayerStatueEye.cs'
) | ForEach-Object { Join-Path $mod $_ }

$references = @(
    "$managed\mscorlib.dll",
    "$managed\System.dll",
    "$managed\System.Core.dll",
    "$root\BepInEx\core\BepInEx.dll",
    "$root\BepInEx\core\0Harmony.dll",
    "$managed\Assembly-CSharp.dll",
    "$managed\Assembly-CSharp-firstpass.dll",
    "$managed\PlayMaker.dll",
    "$managed\UnityEngine.dll",
    "$managed\UnityEngine.CoreModule.dll",
    "$managed\UnityEngine.ImageConversionModule.dll",
    "$managed\UnityEngine.PhysicsModule.dll",
    "$managed\UnityEngine.Physics2DModule.dll",
    "$managed\UnityEngine.IMGUIModule.dll",
    "$managed\UnityEngine.ParticleSystemModule.dll",
    "$managed\UnityEngine.TextRenderingModule.dll",
    "$managed\UnityEngine.JSONSerializeModule.dll"
) | ForEach-Object { '-r:' + $_ }

$rsp = Join-Path $mod 'build\probe-full\statue-owned-probe.rsp'
$outArg = '-out:' + $out
$compileArgs = @('-nologo','-utf8output','-codepage:65001','-nostdlib+','-target:library','-langversion:5') +
    @($outArg) + $src + $references
[IO.File]::WriteAllLines($rsp, @($compileArgs | ForEach-Object { '"' + $_ + '"' }), (New-Object Text.UTF8Encoding($false)))

& $csc -noconfig "@$rsp" 2>&1 | ForEach-Object { $_ }
Write-Host ("STATUE-OWNED-PROBE exit=" + $LASTEXITCODE)
if ($LASTEXITCODE -ne 0) { throw 'Statue scratch compile failed; test_statue_trail_runtime.ps1 supplies the focused real-API harness.' }
