$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/probe-room-camera-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$manifest = foreach ($file in @('RealPlayRoomCamera.cs','ProbeRoomCameraTests.cs','test_probe_room_camera.ps1',
    'RealPlayProbe.cs','RealPlayCapture.cs','run_real_play_probe.ps1','analyze_probe_experience.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $out
    [pscustomobject]@{path=$file; sha256=(Get-FileHash -LiteralPath (Join-Path $out $file)).Hash}
}
$manifest | Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $out 'RealPlayRoomCamera.cs'))
function Test-Variant([string]$Name, [string]$Text) {
    $cs = Join-Path $out "$Name.cs"
    $exe = Join-Path $out "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 "-out:$exe" `
        $cs (Join-Path $out 'ProbeRoomCameraTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $Name" }
    $log = @(& $exe); $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$Name.log") -Encoding utf8
    if (-not ($log -match '^ROOM-CAMERA checks=')) { throw "Variant did not finish: $Name" }
    return [pscustomobject]@{exit=$exit; log=$log -join "`n"}
}
$baseline = Test-Variant 'baseline' $source
if ($baseline.exit -ne 0) { throw $baseline.log }
Write-Host $baseline.log
$mutations = @(
    @('crop-wide', 'Mathf.Max(height + 4f, (width + 4f) / aspect)', 'height + 4f', 'wide room fits'),
    @('intro', '!GameManager.IsBossIntro &&', '', 'intro owns camera'),
    @('native-manual', '!controller.ManualControl &&', '', 'native manual camera retained'),
    @('center', 'new Vector3(center.x, center.y, __state.Position.z)', 'new Vector3(0, 0, __state.Position.z)', 'canonical room center'),
    @('manual-leak', '___m_manualControl = __state.Manual;', '', 'native ownership restored'),
    @('zoom-leak', '__instance.OverrideZoomScale = __state.Zoom;', '', 'native zoom restored'),
    @('native-target', '__instance.OverrideZoomScale = nativeTarget;', '', 'release preserves native zoom target'),
    @('swallow-error', 'return __exception;', 'return null;', 'native exception preserved'),
    @('native-floor', 'return NativeCombatMode ?', 'return false ?', 'host uses synchronized world'),
    @('peer-floor', 'role == "A"', 'true', 'client uses synchronized world'),
    @('trace-floor', 'ProbeObservationWorld().ToString()', 'GameManager.Instance.CurrentFloor.ToString()', 'trace uses synchronized world'),
    @('capture-floor', '"room-view-f" + ProbeObservationWorld()', '"room-view-f" + GameManager.Instance.CurrentFloor', 'capture uses synchronized world'),
    @('deny-reason-drift', 'if (controller.ManualControl) return "manual-control";', 'if (controller.ManualControl) return "secondary-camera";', 'deny reason agrees with gate'),
    @('deny-reason-missing', 'if (GameManager.IsBossIntro) return "boss-intro";', '', 'deny reason agrees with gate'),
    @('gate-drop-denied', 'p.RecordProbeRoomCameraGate(__instance, false);', '', 'denied frame logged with reason'),
    @('completed-frame', 'p.roomCameraCompletedFrame = Time.frameCount;', '', 'native yielded finalizer observed'),
    @('capture-completed-frame', 'roomCameraCompletedFrame.ToString()', 'Time.frameCount.ToString()', 'boss capture records completed frame and actual position'),
    @('render-stage', '__exception == null ? "render-size" : "render-size-exception"', '"prefix"', 'render observation records post-size geometry'),
    @('render-height', 'Pixelator.Instance.NUM_MACRO_PIXELS_VERTICAL.ToString()', '"0"', 'render observation records post-size geometry'),
    @('render-secondary', '|| __instance != Pixelator.Instance', '', 'render observation ignores secondary disabled and missing world'),
    @('render-disabled', 'p == null || !p.roomCameraEnabled || !GameManager.HasInstance', 'p == null || !GameManager.HasInstance', 'render observation ignores secondary disabled and missing world')
)
foreach ($m in $mutations) {
    if (-not $source.Contains($m[1])) { throw "Mutation target missing: $($m[0])" }
    $r = Test-Variant $m[0] $source.Replace($m[1], $m[2])
    if ($r.exit -eq 0 -or -not $r.log.Contains("FAIL $($m[3])")) { throw "Mutation not rejected: $($m[0])" }
}
$runner = [IO.File]::ReadAllText((Join-Path $out 'run_real_play_probe.ps1'))
$tokens = $null; $errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseInput($runner, [ref]$tokens, [ref]$errors)
if ($errors.Count -ne 0) { throw 'Runner parse failed' }
$cameraParameter = @($ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'CameraView' })
if ($cameraParameter.Count -ne 1 -or $cameraParameter[0].DefaultValue.SafeGetValue() -ne 'room') {
    throw 'Room camera must be the default test view'
}
$probe = [IO.File]::ReadAllText((Join-Path $out 'RealPlayProbe.cs'))
$capture = [IO.File]::ReadAllText((Join-Path $out 'RealPlayCapture.cs'))
if (-not $capture.Contains('RecordProbeCameraCapture(path);')) { throw 'Shared capture camera observation missing' }
if (-not $source.Contains('AccessTools.Method(typeof(Pixelator), "CheckSize")') -or
    -not $source.Contains('finalizer: new HarmonyMethod(typeof(RealPlayProbe), "ProbeRoomRenderSizeFinalizer")')) {
    throw 'Post-render-size observation wiring missing'
}
if ([regex]::Matches($runner, "'RealPlayRoomCamera.cs'").Count -ne 2 -or
    -not $runner.Contains("'-etgm-camera-view',`$CameraView") -or
    -not $runner.Contains('cameraView=$CameraView;') -or
    -not $probe.Contains('InstallProbeRoomCamera(observation);') -or
    -not $probe.Contains('FinishProbeRoomCamera();')) { throw 'Room camera wiring missing' }
[ordered]@{passed=$true; nativeUnityExecution=$false; mutations=$mutations.Count; wiringChecks=6} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "ROOM-CAMERA PASS $out (offline; no FPS/network evidence)"
