# #23 A/B 记录仪两臂的冻结身份核对（只读，不启动游戏、不跑性能）。
# 用途：独立跑测方在每对运行前确认手里的 DLL 就是冻结的那两只。
$ErrorActionPreference = 'Stop'
$repo = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
$id = Get-Content -Raw (Join-Path $repo 'build\recorder-ab-arms.json') | ConvertFrom-Json
$ok = $true
foreach ($arm in @('armA', 'armB')) {
    $row = $id.$arm
    $path = Join-Path $repo $row.path
    if (-not (Test-Path -LiteralPath $path)) { Write-Host ("MISSING " + $arm + " " + $row.path); $ok = $false; continue }
    $h = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash
    if ($h -ne $row.sha256) { Write-Host ("DRIFT " + $arm + " expected=" + $row.sha256 + " actual=" + $h); $ok = $false }
    else { Write-Host ("OK " + $arm + " " + $row.sha256 + " bytes=" + (Get-Item -LiteralPath $path).Length) }
}
Write-Host ("RECORDER-AB-ARMS " + ($(if ($ok) { 'VERIFIED' } else { 'FAILED' })) + " base=" + $id.baseCommit)
if (-not $ok) { throw 'arm identity mismatch' }
