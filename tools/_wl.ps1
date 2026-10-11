Update-Help -ErrorAction SilentlyContinue | Out-Null
$out = "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\workerlist.txt"
$r = orca orchestration worker-list --json
Set-Content -Path $out -Value $r -Encoding UTF8
Write-Output "WROTE"
