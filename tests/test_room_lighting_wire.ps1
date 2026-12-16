$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
$out = Join-Path $root ('build/room-lighting-wire-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$paths = @(
    Resolve-EtgmSrc 'EtgMultiplayerRoomLightingWire.cs'
    Resolve-EtgmSrc 'EtgMultiplayerProtocol.cs'
    Resolve-EtgmSrc 'EtgMultiplayerReliableStream.cs'
    Join-Path $root 'tests/RoomLightingWireTests.cs'
    Join-Path $root 'tests/test_room_lighting_wire.ps1'
)
foreach ($path in $paths) {
    Copy-Item -LiteralPath $path -Destination (Join-Path $out (Split-Path -Leaf $path))
}
$paths | ForEach-Object { Get-FileHash -LiteralPath (Join-Path $out (Split-Path -Leaf $_)) } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$source = Join-Path $out 'EtgMultiplayerRoomLightingWire.cs'
$deps = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'RoomLightingWireTests.cs') |
    ForEach-Object { Join-Path $out $_ }
$exe = Join-Path $out 'test.exe'
& $compiler -nologo -langversion:5 "-out:$exe" $source @deps
if ($LASTEXITCODE -ne 0) { throw 'Room lighting compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'baseline.log')
if ($LASTEXITCODE -ne 0) { throw 'Room lighting baseline failed' }
$mutations = @(
    @{ Name='sequence'; From='unchecked((int)(incoming - sequence)) <= 0'; To='false' },
    @{ Name='room-x'; From='BitConverter.ToInt32(data, 12) != RoomX'; To='false' },
    @{ Name='room-y'; From='BitConverter.ToInt32(data, 16) != RoomY'; To='false' },
    @{ Name='lease'; From='now - receivedAt >= RoomLightingWire.LeaseSeconds'; To='false' },
    @{ Name='ingress-alias'; From='frame = (byte[])data.Clone();'; To='frame = data;' },
    @{ Name='egress-clone'; From='snapshot = frame;'; To='snapshot = (byte[])frame.Clone();' },
    @{ Name='nan'; From='float.IsNaN(value) || '; To='' },
    @{ Name='clock'; From=' || now < receivedAt'; To='' }
)
$original = [IO.File]::ReadAllText($source)
foreach ($m in $mutations) {
    if (-not $original.Contains($m.From)) { throw "Missing mutant target: $($m.Name)" }
    $mutant = Join-Path $out ($m.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $original.Replace($m.From, $m.To))
    $mutantExe = Join-Path $out ($m.Name + '.exe')
    & $compiler -nologo -langversion:5 "-out:$mutantExe" $mutant @deps
    if ($LASTEXITCODE -ne 0) { throw "Mutant did not compile: $($m.Name)" }
    $start = [Diagnostics.ProcessStartInfo]::new($mutantExe)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $p = [Diagnostics.Process]::Start($start)
    $text = $p.StandardOutput.ReadToEnd() + $p.StandardError.ReadToEnd()
    $p.WaitForExit()
    $code = $p.ExitCode
    $p.Dispose()
    $text | Set-Content -LiteralPath (Join-Path $out ($m.Name + '.log')) -Encoding utf8
    if ($code -eq 0 -or -not $text.Contains('FAIL ')) { throw "Mutation survived: $($m.Name)" }
}
[ordered]@{ passed=$true; mutationsCaught=$mutations.Count; nativeUnityExecution=$false;
    runtimeIntegrated=$false } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json')
Write-Output "ROOM-LIGHTING-WIRE PASS $out"
