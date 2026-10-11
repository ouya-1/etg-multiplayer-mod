$j = Get-Content inbox2.json -Raw | ConvertFrom-Json
foreach ($m in $j.result.messages) {
  Write-Output ("ID=" + $m.id + " | seq=" + $m.sequence + " | type=" + $m.type + " | subject=" + $m.subject)
}
Write-Output "=========== FULL BODY of msg_c38cb39c2bd0 (if present) ==========="
$t = $j.result.messages | Where-Object { $_.id -eq "msg_c38cb39c2bd0" }
if ($t) { Write-Output $t.body; Write-Output "---PAYLOAD---"; Write-Output $t.payload } else { Write-Output "(not in this page)" }
