$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/gun-sync-room-camera-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$files = @('run_gun_sync_fixture.ps1','GunSyncFixture.cs','GunSyncRoomCamera.cs','GunSyncFixtureObservers.cs')
$manifest = foreach ($file in $files) {
    $source = Join-Path $PSScriptRoot $file
    if (-not (Test-Path -LiteralPath $source)) { throw "Missing source: $file" }
    $copy = Join-Path $out $file
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{path=$file; sha256=(Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash}
}
$manifest | Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding utf8

$sources = @{
    Runner = [IO.File]::ReadAllText((Join-Path $out 'run_gun_sync_fixture.ps1'))
    Fixture = [IO.File]::ReadAllText((Join-Path $out 'GunSyncFixture.cs'))
    Camera = [IO.File]::ReadAllText((Join-Path $out 'GunSyncRoomCamera.cs'))
    Observers = [IO.File]::ReadAllText((Join-Path $out 'GunSyncFixtureObservers.cs'))
}

function Get-RunnerAst([string]$Text) {
    $tokens = $null; $errors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseInput($Text, [ref]$tokens, [ref]$errors)
    if ($errors.Count -ne 0) { throw ('Runner parse failed: ' + (($errors | ForEach-Object Message) -join '; ')) }
    return $ast
}
function Test-CameraParam([hashtable]$S) {
    $ast = Get-RunnerAst $S.Runner
    $p = @($ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'CameraView' })
    if ($p.Count -ne 1) { return $false }
    if ($p[0].DefaultValue.SafeGetValue() -cne 'room') { return $false }
    $validate = @($p[0].Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' })
    if ($validate.Count -ne 1) { return $false }
    $values = @($validate[0].PositionalArguments | ForEach-Object { $_.SafeGetValue() })
    return (($values -ccontains 'native') -and ($values -ccontains 'room'))
}
function Count-Token([string]$Text, [string]$Token) {
    if ([string]::IsNullOrEmpty($Token)) { return 0 }
    return ([regex]::Matches($Text, [regex]::Escape($Token))).Count
}
function Replace-First([string]$Text, [string]$Old, [string]$New) {
    $index = $Text.IndexOf($Old, [StringComparison]::Ordinal)
    if ($index -lt 0) { throw "Mutation target missing: $Old" }
    return $Text.Substring(0, $index) + $New + $Text.Substring($index + $Old.Length)
}

$cameraFields = @('cameraView','cameraZoom','cameraViewWidth','cameraViewHeight','cameraRectWidth',
    'cameraRectHeight','cameraMacroWidth','cameraMacroHeight','cameraAppliedFrames','cameraDeniedFrames',
    'cameraCornersInside','cameraBlackBars','cameraPostFx')
$roomHeader = 'frame\tseconds\troomX\troomY\twidth\theight\tcenterX\tcenterY\tzoom\tviewWidth\tviewHeight\tcornersInside'
$gateHeader = 'frame\tseconds\tapplied\tdeniedReason\tmanualControl\tzoom\tviewWidth\tviewHeight\toverridePosition\tphase\tcameraPosition\trectWidth\trectHeight\tmacroWidth\tmacroHeight'
$captureHeader = 'request\tframe\tseconds\timage\tzoom\tviewWidth\tviewHeight\trectWidth\trectHeight\tmacroWidth\tmacroHeight\towner\tcornersInside'

$checks = [ordered]@{}
$checks['param-camera-view'] = { param($s) Test-CameraParam $s }
$checks['launch-camera-arg'] = { param($s) (Count-Token $s.Runner "'-etgm-camera-view',`$CameraView") -eq 1 }
$checks['source-and-compile'] = { param($s) (Count-Token $s.Runner "'GunSyncRoomCamera.cs'") -ge 2 }
$checks['request-and-outer-receipt'] = { param($s) (Count-Token $s.Runner 'cameraView=$CameraView') -eq 2 }
$checks['fixture-request-default'] = { param($s) $s.Fixture.Contains('cameraView = "room"') }
$checks['fixture-result-fields'] = { param($s) (@($cameraFields | Where-Object { -not $s.Fixture.Contains($_) }).Count -eq 0) }
$checks['fixture-install-finish'] = { param($s)
    $install = $s.Fixture.IndexOf('InstallGunSyncRoomCamera(harmony);', [StringComparison]::Ordinal)
    $after = $s.Fixture.IndexOf('InstallObservers();', [StringComparison]::Ordinal)
    $finish = $s.Fixture.IndexOf('FinishGunSyncRoomCamera();', [StringComparison]::Ordinal)
    $unpatch = $s.Fixture.IndexOf('harmony.UnpatchSelf();', [StringComparison]::Ordinal)
    return ($install -gt $after -and $after -ge 0 -and $finish -ge 0 -and $unpatch -gt $finish)
}
$checks['patch-targets'] = { param($s)
    $s.Camera.Contains('AccessTools.Method(typeof(CameraController), "LateUpdate")') -and
    $s.Camera.Contains('"GunSyncRoomCameraPrefix"') -and
    $s.Camera.Contains('"GunSyncRoomCameraFinalizer"') -and
    $s.Camera.Contains('AccessTools.Method(typeof(Pixelator), "CheckSize")') -and
    $s.Camera.Contains('"GunSyncRoomRenderSizeFinalizer"')
}
$checks['native-restore'] = { param($s)
    $s.Camera.Contains('___m_manualControl = __state.Manual;') -and
    $s.Camera.Contains('__instance.OverrideZoomScale = __state.Zoom;') -and
    $s.Camera.Contains('__instance.OverridePosition = __state.Position;') -and
    $s.Camera.Contains('___m_isLerpingToManualControl = __state.Lerping;')
}
$checks['room-zoom-formula'] = { param($s)
    $s.Camera.Contains('Mathf.Max(height + 4f, (width + 4f) / aspect)') -and
    $s.Camera.Contains('BraveCameraUtility.V_PIXELS / 16f') -and
    $s.Camera.Contains('Mathf.Min(1f, nativeHeight / requiredHeight)') -and
    $s.Camera.Contains('> 4096f') -and
    $s.Camera.Contains('NUM_MACRO_PIXELS_VERTICAL / 32f') -and
    $s.Camera.Contains('room.area.UnitCenter')
}
$checks['tsv-headers'] = { param($s)
    $s.Camera.Contains($roomHeader) -and $s.Camera.Contains($gateHeader) -and $s.Camera.Contains($captureHeader)
}
$checks['tsv-filenames'] = { param($s)
    $s.Camera.Contains('room-camera.tsv') -and $s.Camera.Contains('room-camera-gate.tsv') -and
    $s.Camera.Contains('room-camera-capture.tsv')
}
$checks['capture-before-screenshot'] = { param($s)
    $hook = $s.Observers.IndexOf('RecordGunSyncCameraCapture(Path.GetFileName(path));', [StringComparison]::Ordinal)
    $shot = $s.Observers.IndexOf('ScreenCapture.CaptureScreenshot(path);', [StringComparison]::Ordinal)
    return ($hook -ge 0 -and $shot -gt $hook)
}
$checks['csharp5-guard'] = { param($s)
    $forbidden = @('$"', '?.', 'nameof(', 'out var')
    (@($forbidden | Where-Object { $s.Camera.Contains($_) }).Count -eq 0) -and
    $s.Camera.Contains('public sealed partial class GunSyncFixture')
}

$failed = @($checks.Keys | Where-Object { -not (& $checks[$_] $sources) })
if ($failed.Count -ne 0) { throw ('Room camera wiring checks failed: ' + ($failed -join ', ')) }

$mutations = @(
    [pscustomobject]@{name='default-native'; target='Runner'; all=$false;
        old="[ValidateSet('native','room')][string]`$CameraView = 'room',";
        new="[ValidateSet('native','room')][string]`$CameraView = 'native',"; check='param-camera-view'}
    [pscustomobject]@{name='drop-launch-arg'; target='Runner'; all=$false;
        old="'-etgm-camera-view',`$CameraView,"; new=''; check='launch-camera-arg'}
    [pscustomobject]@{name='drop-source-file'; target='Runner'; all=$false;
        old="'GunSyncRoomCamera.cs',"; new=''; check='source-and-compile'}
    [pscustomobject]@{name='drop-request-field'; target='Runner'; all=$false;
        old='cameraView=$CameraView; seed=$Seed;'; new='seed=$Seed;'; check='request-and-outer-receipt'}
    [pscustomobject]@{name='drop-install'; target='Fixture'; all=$false;
        old='InstallGunSyncRoomCamera(harmony);'; new=''; check='fixture-install-finish'}
    [pscustomobject]@{name='drop-finish'; target='Fixture'; all=$false;
        old='FinishGunSyncRoomCamera();'; new=''; check='fixture-install-finish'}
    [pscustomobject]@{name='drop-result-field'; target='Fixture'; all=$true;
        old='cameraBlackBars'; new='blackBars'; check='fixture-result-fields'}
    [pscustomobject]@{name='header-drift'; target='Camera'; all=$false;
        old='roomX\troomY'; new='roomX\troomZ'; check='tsv-headers'}
    [pscustomobject]@{name='drop-capture-hook'; target='Observers'; all=$false;
        old='RecordGunSyncCameraCapture(Path.GetFileName(path));'; new=''; check='capture-before-screenshot'}
    [pscustomobject]@{name='zoom-drift'; target='Camera'; all=$false;
        old='(width + 4f) / aspect'; new='width / aspect'; check='room-zoom-formula'}
    [pscustomobject]@{name='drop-restore'; target='Camera'; all=$false;
        old='___m_manualControl = __state.Manual;'; new=''; check='native-restore'}
)
foreach ($m in $mutations) {
    $mutated = @{}
    foreach ($key in $sources.Keys) { $mutated[$key] = $sources[$key] }
    $before = $sources[$m.target]
    $mutated[$m.target] = if ($m.all) { $before.Replace($m.old, $m.new) } else { Replace-First $before $m.old $m.new }
    if ($mutated[$m.target] -ceq $before) { throw "Mutation had no effect: $($m.name)" }
    if (& $checks[$m.check] $mutated) { throw "Mutation not rejected: $($m.name) -> $($m.check)" }
    if (-not (& $checks[$m.check] $sources)) { throw "Baseline check failed while mutating: $($m.name)" }
}

$result = [ordered]@{schema=1; passed=$true; nativeUnityExecution=$false; productAcceptance=$false;
    checks=$checks.Count; mutations=$mutations.Count; evidence=$out;
    inputs=@($manifest | ForEach-Object { [ordered]@{path=$_.path; sha256=$_.sha256} })}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "GUN-SYNC-ROOM-CAMERA PASS $out (offline; no game launched; checks=$($checks.Count) mutations=$($mutations.Count))"
