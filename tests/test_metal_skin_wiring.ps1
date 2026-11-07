#requires -Version 7.0
# #646：金属皮药水（ID 64 ReflectShieldPlayerItem）身体 shader 的接线/范围断言。
#
# 这张票刻意**不新开通道**：玩家姿态包里 flags 字节的 0x10 位还是空的，
# 而原生这件事本身就是"身体此刻处在某个 shader 下"的布尔状态，正好是位语义。
# 所以本测试的重点是"确实复用了既有位、没有新造消息号"，以及
# "解除时还原成它自己原来那份 shader，不是写死默认名"。
param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $project 'build/metal-skin-wiring' }
New-Item -ItemType Directory -Force -Path $run | Out-Null

function Read-Src([string]$name) { [IO.File]::ReadAllText((Join-Path $project ('src/' + $name))) }
$mod = Read-Src 'EtgMultiplayerMod.cs'
$session = Read-Src 'EtgMultiplayerSession.cs'
$presentation = Read-Src 'EtgMultiplayerPlayerPresentation.cs'
$protocol = Read-Src 'EtgMultiplayerProtocol.cs'

function Code-Only([string]$text) {
    @($text -split "`r?`n" | ForEach-Object {
        $t = $_.TrimStart()
        if ($t.StartsWith('//')) { '' } else { $_ }
    }) -join "`n"
}
$modCode = Code-Only $mod
$sessionCode = Code-Only $session
$presentationCode = Code-Only $presentation

$failures = New-Object 'System.Collections.Generic.List[string]'
function Assert-True([bool]$condition, [string]$label) {
    if (-not $condition) { $failures.Add($label) }
}

# ---- 复用既有位，不新造消息号 ----
Assert-True ($modCode.Contains('private const byte FlagMetalSkin = 0x10;')) 'flag bit 0x10 declared'
Assert-True (-not $modCode.Contains('const byte MsgMetalSkin')) 'no new message id was created'
$revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);')
Assert-True ($revision.Success) 'protocol revision readable'
# 0x10 不该与已用的四位相撞。
foreach ($used in @('FlagFlipX = 0x01', 'FlagBodyHidden = 0x02', 'FlagStealthed = 0x04', 'FlagAltCostume = 0x08')) {
    Assert-True ($modCode.Contains($used)) ('existing flag still declared: ' + $used)
}

# ---- 生产端按实际 shader 判定，不按"背包里有 64 号" ----
Assert-True ($modCode.Contains('private const string MetalSkinShaderName = "Brave/ItemSpecific/MetalSkinShader";')) `
    'native shader name pinned'
Assert-True ($modCode.Contains('if (LocalMetalSkinActive(pc)) flags |= FlagMetalSkin;')) 'flag set from the actual body shader'
Assert-True ($modCode.Contains('return string.Equals(material.shader.name, MetalSkinShaderName, StringComparison.Ordinal);')) `
    'activation is decided by comparing the shader name'
Assert-True (-not $modCode.Contains('GetById(64)')) 'activation never guesses from the inventory item id'

# ---- 三处解码点都要带上这一位（漏一处就等于某条路径静默丢） ----
$decodes = ([regex]::Matches($sessionCode, 'player\.remoteMetalSkin = \(data\[6\] & FlagMetalSkin\) != 0;')).Count
Assert-True ($decodes -eq 3) ("all three pose decode sites carry the bit, found " + $decodes)

# ---- 接收端 ----
Assert-True ($presentationCode.Contains('ApplyRemoteMetalSkin(key, body, peer.remoteMetalSkin);')) 'presentation applies the flag'
# 只在状态变化时动材质（`.material` 会克隆、shader.name 是字符串比较，不该每帧跑）。
Assert-True ($presentationCode.Contains('metalSkinLast[key] != peer.remoteMetalSkin')) 'material work is gated on a state change'
Assert-True ($presentationCode.Contains('ShaderCache.Acquire(MetalSkinShaderName)')) 'client resolves the same shader by name'
# 解除必须还原成它自己原来那份，而不是写死某个默认名。
Assert-True ($presentationCode.Contains('if (!known) metalSkinOriginalShader[slot] = material.shader;')) `
    'the original shader is remembered per slot'
Assert-True ($presentationCode.Contains('material.shader = original;')) 'release restores the remembered shader'
Assert-True (-not $presentationCode.Contains('LocalShaderName')) 'release does not hard-code a default shader name'
# 只在确实被我们换过时才还原，别覆盖别人的 shader。
Assert-True ($presentationCode.Contains('if (!known || material.shader.name != MetalSkinShaderName) return;')) `
    'release only touches a shader this channel installed'
# 槽位回收时两份记忆一起释放；会话清理时即使玩家表先被清空也必须释放。
$release = [regex]::Match($presentationCode, '(?s)private void ReleasePresentation\(.*?\n        \}').Value
$clear = [regex]::Match($modCode, '(?s)private void ClearGhosts\(.*?\n        \}').Value
Assert-True ($release.Contains('metalSkinOriginalShader.Remove(slot);')) 'retirement drops the remembered shader'
Assert-True ($release.Contains('metalSkinLast.Remove(slot);')) 'retirement drops the last applied state'
Assert-True ($clear.Contains('metalSkinOriginalShader.Clear();') -and $clear.Contains('metalSkinLast.Clear();')) `
    'session cleanup drops both caches without depending on the player table'

# ---- 不碰玩法 ----
foreach ($forbidden in @('IsVulnerable', 'ReflectBullet', 'OnPreRigidbodyCollision', 'StopAllCoroutines')) {
    Assert-True (-not $presentationCode.Contains($forbidden)) ('receiver does not re-run the item gameplay: ' + $forbidden)
}

$passed = $failures.Count -eq 0
[ordered]@{
    passed = $passed
    failures = @($failures)
    nativeUnityExecution = $false
    scope = 'wiring/scope only; no product build, no game launch, no pixel check'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
if (-not $passed) {
    foreach ($failure in $failures) { Write-Output ('FAIL ' + $failure) }
    throw ('METAL-SKIN-WIRING FAILED: ' + $failures.Count + ' checks')
}
Write-Output ('METAL-SKIN-WIRING PASS output=' + $run)
