param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot), [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = (Resolve-Path -LiteralPath $SourceRoot).Path
$run = [IO.Path]::GetFullPath($Out).TrimEnd('\')
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out) -or [IO.Path]::GetDirectoryName($run) -ine $temp -or
    (Test-Path -LiteralPath $run)) { throw 'FRESH_TEMP_CHILD_REQUIRED' }
for ($ancestor = $run; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'REPARSE_ANCESTOR' }
}
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
$extracted = Join-Path $run 'SteamDirectoryProductMethods.cs'
$out = Join-Path $run 'SteamDirectoryTests.exe'
$record = [ordered]@{ candidate = $project; compileExit = $null; testExit = $null; status = 'blocked'; cleanup = 'pending'; native = $false }
try {
$source = Join-Path $project 'src\EtgMultiplayerSteamDirectory.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = New-Object System.Collections.Generic.List[string]
$pieces.Add("using System;`nusing System.Collections.Generic;`nusing System.Globalization;`nusing System.Text;`nusing Steamworks;`nnamespace EtgMultiplayer {")
# Match the existing availability tests: execute extracted product methods, not a copy of their logic.
$listing = Join-Path $project 'src\SteamRoomListing.cs'
$types = @('SteamRoomText')
if (!(Test-Path -LiteralPath $listing)) { $types += 'SteamRoomListing' }
foreach ($name in $types) {
    $matches = [regex]::Matches($body, '(?ms)^    public (?:static|sealed) class ' + $name + '\s.*?^    \}')
    if ($matches.Count -ne 1) { throw "Type extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
$pieces.Add('public partial class EtgMultiplayerPlugin {')
foreach ($name in @('ReadDirectoryRoom', 'ValidateSteamRoomAuthority', 'IsActualSteamMember')) {
    $pattern = '(?ms)^        private [^\r\n]*\b' + $name + '\('
    if ($name -eq 'IsActualSteamMember') { $pattern += 'CSteamID lobby, string id\)' }
    else { $pattern += '[^\r\n]*\)' }
    $pattern += '.*?^        \}'
    $matches = [regex]::Matches($body, $pattern)
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
$pieces.Add('} }')
$extracted = Join-Path $run 'SteamDirectoryProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"), (New-Object Text.UTF8Encoding($false)))
$sources = @(
    (Join-Path $project 'src\EtgMultiplayerProtocol.cs'),
    (Join-Path $project 'src\EtgMultiplayerReliableStream.cs'),
    (Join-Path $project 'src\EtgMultiplayerTransport.cs'),
    (Join-Path $project 'src\EtgMultiplayerSteamLobby.cs'),
    (Join-Path $project 'src\EtgMultiplayerSteamRejoinRules.cs'),
    (Join-Path $PSScriptRoot 'SteamDirectoryTests.cs'),
    $extracted
)
if (Test-Path -LiteralPath $listing) { $sources += $listing }
$out = Join-Path $run 'SteamDirectoryTests.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 `
    -langversion:5 "-out:$out" @sources
$record.compileExit = $LASTEXITCODE
if ($record.compileExit -ne 0) { throw 'Steam directory test compilation failed.' }
$lines = @(& $out 2>&1)
$record.testExit = $LASTEXITCODE
[IO.File]::WriteAllText((Join-Path $run 'result.log'), ($lines -join "`n"))
$lines | ForEach-Object { Write-Output $_ }
if ($record.testExit -ne 0) { throw "Steam directory tests failed. Evidence: $run" }
$record.status = 'passed'
Write-Output "STEAM_DIRECTORY_EVIDENCE $run"
} finally {
    for ($ancestor = $run; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'REPARSE_ANCESTOR' }
    }
    if ((Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'OWNER_CHANGED' }
    foreach ($path in @($extracted, $out)) {
        if ((Test-Path -LiteralPath $path) -and (((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $path).Owner -ne $owner)) { throw 'SCRATCH_CHANGED' }
    }
    $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
        $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0))
    })
    if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
    foreach ($path in @($extracted, $out)) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
    $record.cleanup = 'completed'
    [IO.File]::WriteAllText((Join-Path $run 'result.json'), ($record | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
}
