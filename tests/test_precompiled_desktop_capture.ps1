param([Parameter(Mandatory=$true)][string]$CaptureAssembly, [Parameter(Mandatory=$true)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith([IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists' }
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $CaptureAssembly).Path)
$capture = $assembly.GetType('ProbeDesktopCapture', $true)
$requestType = $assembly.GetType('ProbeDesktopCapture+Request', $true)
$receiptType = $assembly.GetType('ProbeDesktopCapture+Receipt', $true)
$rectType = $assembly.GetType('ProbeDesktopCapture+Rect', $true)
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$validate = $capture.GetMethod('ValidateRequest', $flags)
$fits = $capture.GetMethod('ClientFitsMonitor', $flags)
$diagnostic = $capture.GetMethod('CaptureDiagnostic', $flags)
$checks = 0
foreach ($case in @(
    @{sequence=1;name='floor1.png';file='000001.json';accepted=$true},
    @{sequence=8200;name='floor1.png';file='008200.json';accepted=$true},
    @{sequence=8201;name='floor1.png';file='008201.json';accepted=$false},
    @{sequence=1;name='../private.png';file='000001.json';accepted=$false},
    @{sequence=1;name='floor1.png';file='000002.json';accepted=$false}
)) {
    $request = [Activator]::CreateInstance($requestType, $true)
    foreach ($field in @{Schema=1;Sequence=$case.sequence;Frame=20;Name=$case.name;RequestedUtc='2026-11-09T00:00:00Z'}.GetEnumerator()) {
        $requestType.GetField($field.Key).SetValue($request, $field.Value)
    }
    $accepted = $true
    try { $null = $validate.Invoke($null, @($request,$case.file)) } catch { $accepted = $false }
    if ($accepted -ne $case.accepted) { throw 'Capture request acceptance differs' }
    $checks++
}
foreach ($case in @(
    @{client=@(10,40,970,580);monitor=@(0,0,3840,2160);accepted=$true},
    @{client=@(-2150,-632,-1190,-92);monitor=@(-2160,-672,0,3168);accepted=$true},
    @{client=@(-2161,0,-1201,540);monitor=@(-2160,-672,0,3168);accepted=$false}
)) {
    $rectangles = @()
    foreach ($values in @($case.client,$case.monitor)) {
        $rectangle = [Activator]::CreateInstance($rectType)
        $index = 0
        foreach ($name in @('Left','Top','Right','Bottom')) { $rectType.GetField($name).SetValue($rectangle, [int]$values[$index]); $index++ }
        $rectangles += $rectangle
    }
    if ($fits.Invoke($null, $rectangles) -ne $case.accepted) { throw 'Capture monitor geometry differs' }
    $checks++
}
if ($diagnostic.Invoke($null, @()) -ne 'sequence=0 managedPhase=idle nativeLastEntered=NotEntered') { throw 'Unstarted capture diagnostic differs' }
$checks++
$receipt = [Activator]::CreateInstance($receiptType, $true)
$receiptType.GetField('image').SetValue($receipt, '000001-floor1.png')
$serializer = [Runtime.Serialization.Json.DataContractJsonSerializer]::new($receiptType)
$stream = [IO.MemoryStream]::new()
try { $serializer.WriteObject($stream, $receipt); $json = [Text.Encoding]::UTF8.GetString($stream.ToArray()) | ConvertFrom-Json }
finally { $stream.Dispose() }
if ($json.PSObject.Properties.Name -contains 'sha256' -or $json.PSObject.Properties.Name -contains 'requestSha256') { throw 'Obsolete hash in compiled receipt' }
if ($json.method -ne 'desktop-gdi-client' -or $json.image -ne '000001-floor1.png' -or $json.unobscured -ne $true) { throw 'Receipt mode or metadata changed' }
$checks += 2
$source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ProbeDesktopCapture.cs'))
$intersection = 'bounds.Left < screen.Right && bounds.Right > screen.Left && bounds.Top < screen.Bottom && bounds.Bottom > screen.Top'
if (-not $source.Contains($intersection) -or -not $source.Contains('GetWindowThreadProcessId(above, out abovePid);') -or
    -not $source.Contains('Owned capture window obscured aboveHwnd=') -or -not $source.Contains(' aboveBounds=') -or -not $source.Contains(' clientBounds=')) { throw 'Occlusion gate or failure metadata missing' }
if ($source -match 'GetWindowText|SetForegroundWindow|SetWindowPos|MoveWindow|SHA256|Hash\(') { throw 'Unexpected window control/content or obsolete hash generation' }
$checks += 2
$null = New-Item -ItemType Directory -Path $output
[ordered]@{ok=$true;checks=$checks;compilerInvoked=$false;nativeWindowApiCalled=$false;gameLaunched=$false;
    scope='Actual private assembly pure request/geometry/diagnostic/serialization methods and source-only failure-branch check'} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
Write-Output ('PASS precompiled desktop capture checks=' + $checks + '; no native window or game execution')
