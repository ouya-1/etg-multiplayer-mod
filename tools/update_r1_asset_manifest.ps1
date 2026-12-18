$ErrorActionPreference = 'Stop'
$assets = Join-Path (Split-Path -Parent $PSScriptRoot) 'etg-test-lab\fixtures\assets\test-dungeon'
$rooms = foreach ($file in Get-ChildItem -LiteralPath $assets -Filter '*.room.json' -File | Sort-Object Name) {
    $room = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    [pscustomobject]@{id=$room.id; file=$file.Name; sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash}
}
[pscustomobject]@{schemaVersion=1; rooms=@($rooms)} | ConvertTo-Json -Depth 6 |
    Set-Content -LiteralPath (Join-Path $assets 'rooms.manifest.json') -Encoding UTF8
Write-Output "R1_ASSETS $($rooms.Count)"
