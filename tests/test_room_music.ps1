$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/room-music-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$hashes = @{}
foreach ($path in @('src/EtgMultiplayerRoomMusic.cs','src/EtgMultiplayerRooms.cs',
    'tests/RoomMusicTests.cs','tests/RoomMusicNativeIlTests.cs','tests/test_room_music.ps1')) {
    $snapshot = Join-Path $out (Split-Path -Leaf $path)
    Copy-Item -LiteralPath (Join-Path $root $path) -Destination $snapshot
    $hashes[$path] = (Get-FileHash -LiteralPath $snapshot).Hash
}
$core = Join-Path (Split-Path -Parent $root) 'BepInEx/core'
$managed = Join-Path (Split-Path -Parent $root) 'EtG_Data/Managed'
foreach ($file in Get-ChildItem -LiteralPath $core -Filter '*.dll') {
    Copy-Item -LiteralPath $file.FullName -Destination $out
    $hashes[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName).Hash
}
foreach ($name in @('Assembly-CSharp.dll','UnityEngine.CoreModule.dll')) {
    $file = Join-Path $managed $name
    Copy-Item -LiteralPath $file -Destination $out
    $hashes[$file] = (Get-FileHash -LiteralPath $file).Hash
}
$hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'RoomMusicTests.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 `
    "-r:$out/0Harmony.dll" "-out:$exe" `
    (Join-Path $out 'EtgMultiplayerRoomMusic.cs') (Join-Path $out 'RoomMusicTests.cs')
if ($LASTEXITCODE -ne 0) { throw "Room music compile failed: $out" }
$output = @(& $exe)
$code = $LASTEXITCODE
$output | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($code -ne 0) { throw "Room music regression failed: $out" }
$nativeExe = Join-Path $out 'RoomMusicNativeIlTests.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 `
    "-r:$out/0Harmony.dll" "-r:$out/Assembly-CSharp.dll" "-r:$out/UnityEngine.CoreModule.dll" "-out:$nativeExe" `
    (Join-Path $out 'EtgMultiplayerRoomMusic.cs') (Join-Path $out 'RoomMusicNativeIlTests.cs')
if ($LASTEXITCODE -ne 0) { throw "Room music native IL compile failed: $out" }
& $nativeExe $managed | Tee-Object -FilePath (Join-Path $out 'native-il.log')
if ($LASTEXITCODE -ne 0) { throw "Room music native IL regression failed: $out" }
$rooms = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerRooms.cs'))
foreach ($wiring in @('InstallRoomMusicHooks(harmony);','TickClientRoomMusic(room, state);','ClearClientRoomMusic();')) {
    if (-not $rooms.Contains($wiring)) { throw "Missing room music wiring: $wiring" }
}
[ordered]@{passed=$true; nativeUnityExecution=$false; nativeMusicMethodsChecked=2; wiringChecks=3; exitCode=$code} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "ROOM-MUSIC PASS $out (offline; actual audio unverified)"
