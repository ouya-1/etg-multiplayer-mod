$j = Get-Content preamble.json -Raw | ConvertFrom-Json
$p = $j.result.preamble
Write-Output ("PREAMBLE_LEN=" + $p.Length)
$tail = $p.Substring([Math]::Max(0, $p.Length - 2000))
Write-Output "=== TAIL ==="
Write-Output $tail
