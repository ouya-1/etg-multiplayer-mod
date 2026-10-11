$j = Get-Content inbox2.json -Raw | ConvertFrom-Json
$t = $j.result.messages | Where-Object { $_.id -eq "msg_c38cb39c2bd0" }
$out = "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\review_body.txt"
Set-Content -Path $out -Value $t.body -Encoding UTF8
$out2 = "G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\stopbody.txt"
$t2 = $j.result.messages | Where-Object { $_.id -eq "msg_1f337c35c8ef" }
Set-Content -Path $out2 -Value $t2.body -Encoding UTF8
Write-Output ("REVIEW_LEN=" + $t.body.Length)
Write-Output ("STOP_LEN=" + $t2.body.Length)
