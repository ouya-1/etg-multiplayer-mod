param([string]$OutputDirectory = '', [string]$CandidateManifest = '')

$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1 for .NET Framework contract validation.' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\r12-contracts-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/next-round' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out

# ---- candidate identity: versioned input, not a hard-coded hash -----------
# The legacy frozen entry stays strict: the R1 baseline is still verified against
# its own manifest and nothing else may claim to be it.  A non-frozen candidate
# must supply its profile, and every profile input is re-hashed here.
$frozenManifest = Join-Path $project 'build\manifests\round-manifest-20260913-002403.csv'
$frozenHash = '0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73'
$product = Join-Path $project 'build\EtgMultiplayerMod.dll'
$installed = Join-Path $game 'BepInEx\plugins\EtgMultiplayerMod.dll'
$buildHash = (Get-FileHash -LiteralPath $product -Algorithm SHA256).Hash
$deployedHash = (Get-FileHash -LiteralPath $installed -Algorithm SHA256).Hash
$candidateId = $buildHash.Substring(0, 12)
$protocol = 'unknown'; $recovery = 'unknown'; $provenance = ''
if ($CandidateManifest) {
    $profile = Get-Content -LiteralPath $CandidateManifest -Raw | ConvertFrom-Json
    if ($profile.productSha256 -and $profile.productSha256.ToUpper() -ne $buildHash) {
        throw "Candidate profile does not describe the built product: $CandidateManifest"
    }
    $protocol = [string]$profile.protocol
    $recovery = [string]$profile.recovery
    $candidateId = [string]$profile.candidateId
    $provenance = 'profile:' + (Split-Path -Leaf $CandidateManifest)
    foreach ($entry in @($profile.inputs)) {
        $path = [IO.Path]::GetFullPath((Join-Path $game $entry.path))
        if (-not $path.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Profile path escapes workspace: $($entry.path)" }
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Profile input missing: $($entry.path)" }
        $actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        if ($actual -ne $entry.sha256.ToUpper()) { throw "Profile input differs: $($entry.path)" }
    }
} elseif ($buildHash -eq $frozenHash) {
    $protocol = '17'; $recovery = '2'; $provenance = 'frozen-baseline'
    if ($deployedHash -ne $frozenHash) { throw 'Frozen baseline build is not deployed; refusing to mix.' }
    $baseline = @(Import-Csv -LiteralPath $frozenManifest)
    foreach ($entry in @($baseline | Where-Object Kind -eq 'product-source')) {
        if ((Get-FileHash -LiteralPath (Join-Path $game $entry.RelativePath)).Hash -ne $entry.SHA256) {
            throw "Protected product source differs from frozen manifest: $($entry.RelativePath)"
        }
    }
} else {
    throw "Unknown candidate ${candidateId}: supply -CandidateManifest for a non-frozen product (the frozen baseline is still verified by its own manifest)."
}

# The transport contract is Unity-free by construction: the interface file plus
# the adapter, whose clock is injectable.  That is what makes U-01..U-05 testable
# offline against the real product source rather than a re-implementation.
$sources = @(
    (Resolve-EtgmSrc $project 'EtgMultiplayerTransport.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerUdpTransport.cs'),
    (Join-Path $PSScriptRoot 'R12ContractTests.cs'),
    (Join-Path $PSScriptRoot 'R12ContractMain.cs')
)
$inputs = @($sources) + @($PSCommandPath)
if ($CandidateManifest) { $inputs += $CandidateManifest }
$inputs | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
foreach ($source in $sources) { Copy-Item -LiteralPath $source -Destination $out }

# The adapter is a partial class of the plugin and uses UnityEngine.Time only as a
# default clock; strip that single default for the offline build and inject ours.
$staged = Join-Path $out 'EtgMultiplayerUdpTransport.offline.cs'
# Read/write as UTF-8 explicitly: PowerShell 5.1's Get-Content/Set-Content default
# round-trip mangles non-ASCII comments and can join lines, which silently produced
# an uncompilable staging file the first time this runner was tried.
$origin = Join-Path $out 'EtgMultiplayerUdpTransport.cs'
$text = [IO.File]::ReadAllText($origin, (New-Object Text.UTF8Encoding($false)))
$text = $text -replace 'using UnityEngine;', ''
$text = $text -replace 'delegate \{ return Time\.realtimeSinceStartup; \}', 'delegate { return 0d; }'
# 离线夹具只在本机回环上通话（U-06 的对端地址就是 127.0.0.1），但产品默认绑 0.0.0.0：
# 那会让 Windows 防火墙在**每次**运行时都弹"是否允许 R12Contracts.exe 访问专用/公共网络"。
# 规则按程序路径记，而本套件每次都把可执行文件编译进新的时间戳目录，于是每次都被当成新程序。
# 改绑显式回环即可——回环不触发入站询问。下一条守卫让这次替换一旦失效就当场报错，而不是
# 悄悄退回"绑全网卡"。
$text = $text -replace 'client = new UdpClient\(port\);', 'client = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));'
if (-not $text.Contains('new UdpClient(new IPEndPoint(IPAddress.Loopback, port))')) {
    throw 'Offline staging did not rebind the adapter to loopback; the fixture would ask Windows Firewall for network access again.'
}
# Keep the brace: only drop `partial` (the offline harness compiles this file alone).
$text = $text -replace 'public partial class EtgMultiplayerPlugin', 'public class EtgMultiplayerPlugin'
$text = $text -replace 'private sealed class UdpTransport', 'public sealed class UdpTransport'
# Flatten `EtgMultiplayerPlugin` (now a bare wrapper) so the adapter stands alone.
# The adapter is one level deep inside the plugin partial and the wrapper body
# starts with a comment block, so line surgery is more predictable than a regex.
$lines = $text -split "`n"
$kept = New-Object System.Collections.Generic.List[string]
$skipping = $false
foreach ($line in $lines) {
    if ($line -match '^    public class EtgMultiplayerPlugin\s*$') { $skipping = $true; continue }
    if ($skipping) {
        if ($line -match '^    \{\s*$') { continue }
        $line = $line -replace '^    ', ''
        $skipping = $false
    }
    $kept.Add($line)
}
$text = ($kept -join "`n")
# The wrapper's own closing brace is still the file's last line; drop it so the
# adapter's brace closes the namespace directly.
$text = $text -replace '
    \}
\}\s*$', "`n}`n"
[IO.File]::WriteAllText($staged, $text, (New-Object Text.UTF8Encoding($false)))
Remove-Item -LiteralPath $origin

$dll = Join-Path $out 'R12Contracts.exe'
$compiled = @(
    $staged,
    (Join-Path $out 'EtgMultiplayerTransport.cs'),
    (Join-Path $out 'R12ContractTests.cs'),
    (Join-Path $out 'R12ContractMain.cs')
)
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$compileLog = & $compiler -nologo -langversion:5 -codepage:65001 -target:exe "-out:$dll" @compiled 2>&1
$compileLog | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "R12 contract compile failed: $out`n$compileLog" }

$runLog = & $dll $out 2>&1
$runLog | Out-File -LiteralPath (Join-Path $out 'run.log') -Encoding UTF8
$failures = 0
if ($LASTEXITCODE -ne 0) { $failures = 1 }
foreach ($line in $runLog) {
    if ($line -match '^R12_CONTRACT_FAILURES (\d+)$') { $failures = [int]$Matches[1] }
}

# ---- boundary drift guard against the actual product ----------------------
# Both guards below scan product source, so comments must be removed first: the
# migration notes deliberately name the patterns that are being retired, and a
# naive scan would flag that documentation as a leak.
function Get-CodeOnlyText([string]$path) {
    $body = [IO.File]::ReadAllText($path, (New-Object Text.UTF8Encoding($false)))
    $body = [Text.RegularExpressions.Regex]::Replace($body, '/\*.*?\*/', ' ', 'Singleline')
    $lines = $body -split "`n"
    $kept = New-Object System.Collections.Generic.List[string]
    foreach ($line in $lines) {
        $kept.Add(($line -replace '//.*$', ''))
    }
    return ($kept -join "`n")
}
# R12's deliverable includes "gameplay handlers no longer depend on
# UdpClient/IPEndPoint; UDP-specific types only remain at the adapter and the UI
# parsing edge".  This is measured against the real source tree, not asserted.
$socketFiles = @()
$srcDir = Join-Path $project 'src'
foreach ($file in Get-ChildItem -LiteralPath $srcDir -Filter '*.cs' -File -Recurse) {
    $body = Get-CodeOnlyText $file.FullName
    # Split so this script's own pattern text is not counted as a hit.
    $hasSocket = ($body -match ('Udp' + 'Client')) -or ($body -match ('Socket' + 'Error'))
    if ($hasSocket) {
        $socketFiles += [pscustomobject]@{
            file = $file.Name
            isAdapter = ($file.Name -eq 'EtgMultiplayerUdpTransport.cs')
            isUiEdge = ($file.Name -eq 'EtgMultiplayerMod.cs')
        }
    }
}
$socketFiles | Export-Csv -LiteralPath (Join-Path $out 'socket-boundary.csv') -NoTypeInformation -Encoding UTF8
$leaks = @($socketFiles | Where-Object { -not $_.isAdapter -and -not $_.isUiEdge })
if ($leaks.Count -gt 0) { $failures++ }

# `udp.Receive` / `udp.Send` / `udp.Available` must not survive outside the adapter.
$directCalls = @()
foreach ($file in Get-ChildItem -LiteralPath $srcDir -Filter '*.cs' -File -Recurse) {
    if ($file.Name -eq 'EtgMultiplayerUdpTransport.cs') { continue }
    $body = Get-CodeOnlyText $file.FullName
    foreach ($pattern in @(('udp' + '\.Receive\('), ('udp' + '\.Send\('), ('udp' + '\.Available'), ('udp' + '\.Close\('))) {
        if ($body -match $pattern) {
            $directCalls += [pscustomobject]@{ file = $file.Name; pattern = $pattern }
        }
    }
}
$directCalls | Export-Csv -LiteralPath (Join-Path $out 'direct-socket-calls.csv') -NoTypeInformation -Encoding UTF8
if ($directCalls.Count -gt 0) { $failures++ }

# ---- R12-U05 resume path: the floor entry effects of a skipped native load --
# The host continuation has three client kinds.  The restarted host and the restarted
# client really load the checkpoint floor, so the native entry
# (PlayerController.BraveOnLevelWasLoaded, decompiled/PlayerController.cs:8646) applies its own
# effects: Blanks to the per-floor minimum and CurrentGun.ForceImmediateReload().  A surviving
# client whose floor already stands here skips that load, so the same two effects have to be
# applied explicitly - the checkpoint records the boarding instant, so without them only the
# survivor stays one floor entry behind (measured r12-20260919-020326-335: B blanks 1 where the
# party has 2 and current gun clip 1 where the entry leaves 8; D current gun clip 2 where the
# entry leaves 6 - one inventory byte comparison failure each).  This guard reads the product
# source for the flag, the guarded call and both native effects; the control below mutates that
# source in memory and fails when the guard does not notice, so a guard that cannot see the
# defect cannot pass here either.
$continuationText = Get-CodeOnlyText (Resolve-EtgmSrc $project 'EtgMultiplayerHostContinuation.cs')
$floorsText = Get-CodeOnlyText (Resolve-EtgmSrc $project 'EtgMultiplayerFloors.cs')
function Get-ResumeFloorEntryReasons([string]$continuation, [string]$floors) {
    $reasons = New-Object System.Collections.Generic.List[string]
    if ($continuation -notmatch 'PrepareHostContinuationForFloorLoad\(bool nativeLoadFollows\)') {
        $reasons.Add('the client host-continuation prepare step does not take the native-load flag')
    }
    if ($continuation -notmatch '(?m)^\s*if \(!nativeLoadFollows\) ApplyResumeFloorEntryEffects\(player\);\s*$') {
        $reasons.Add('the no-reload resume does not apply the floor entry effects')
    }
    if ($continuation -notmatch 'private void ApplyResumeFloorEntryEffects\(PlayerController player\)') {
        $reasons.Add('the floor entry effects helper is missing')
    } elseif ($continuation -match '(?s)private void ApplyResumeFloorEntryEffects\(PlayerController player\)(.*?)\n        \}') {
        $helper = $Matches[1]
        if (($helper -notmatch 'NumBlanksPerFloorCoop') -or ($helper -notmatch 'player\.Blanks = Mathf\.Max\(')) {
            $reasons.Add('the helper does not raise Blanks to the native per-floor minimum')
        }
        if ($helper -notmatch 'ForceImmediateReload\(\)') {
            $reasons.Add('the helper does not reload the current gun like the native floor entry')
        }
    } else {
        $reasons.Add('the floor entry effects helper body could not be read')
    }
    $noLoad = ([regex]::Matches($floors, 'PrepareHostContinuationForFloorLoad\(false\)')).Count
    $withLoad = ([regex]::Matches($floors, 'PrepareHostContinuationForFloorLoad\(true\)')).Count
    if ($noLoad -ne 1) { $reasons.Add("the already-standing-floor branch must be the single no-load caller (found $noLoad)") }
    if ($withLoad -ne 1) { $reasons.Add("the follow-load path must be the single native-load caller (found $withLoad)") }
    return $reasons.ToArray()
}
$resumeReasons = @(Get-ResumeFloorEntryReasons $continuationText $floorsText)
$resumeConnections = @()
foreach ($line in @(($continuationText -split "`n") + ($floorsText -split "`n"))) {
    if ($line -match 'ApplyResumeFloorEntryEffects|PrepareHostContinuationForFloorLoad') {
        $resumeConnections += [pscustomobject]@{ line = $line.Trim() }
    }
}
$resumeConnections | Export-Csv -LiteralPath (Join-Path $out 'resume-floor-entry-lines.csv') -NoTypeInformation -Encoding UTF8
@($resumeReasons | ForEach-Object { [pscustomobject]@{ reason = $_ } }) |
    Export-Csv -LiteralPath (Join-Path $out 'resume-floor-entry-reasons.csv') -NoTypeInformation -Encoding UTF8
$resumeReasons | ForEach-Object { Write-Host "R12_RESUME_GUARD $_" }
$controlMissed = 0
$withoutEffects = $continuationText -replace '(?m)^\s*if \(!nativeLoadFollows\) ApplyResumeFloorEntryEffects\(player\);\s*$', ''
if (@(Get-ResumeFloorEntryReasons $withoutEffects $floorsText).Count -eq 0) { $controlMissed++ }
$alwaysLoading = $floorsText -replace 'PrepareHostContinuationForFloorLoad\(false\)', 'PrepareHostContinuationForFloorLoad(true)'
if (@(Get-ResumeFloorEntryReasons $continuationText $alwaysLoading).Count -eq 0) { $controlMissed++ }
$flagDropped = $continuationText -replace 'PrepareHostContinuationForFloorLoad\(bool nativeLoadFollows\)', 'PrepareHostContinuationForFloorLoad()'
if (@(Get-ResumeFloorEntryReasons $flagDropped $floorsText).Count -eq 0) { $controlMissed++ }
Write-Host "R12_RESUME_GUARD control_missed=$controlMissed reasons=$($resumeReasons.Count)"
if ($controlMissed -gt 0) { $failures++ }
if ($resumeReasons.Count -gt 0) { $failures++ }

[pscustomobject]@{schema=2; batch='R12'; candidateId=$candidateId; protocol=$protocol; recovery=$recovery
    productSha256=$buildHash; deployedSha256=$deployedHash; provenance=$provenance
    infraResult=$(if ($failures) {'FAIL'} else {'PASS'}); productResult='NOT_RUN'
    socketBoundaryLeaks=$leaks.Count; directSocketCalls=$directCalls.Count
    contractFailures=$failures} |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding UTF8

Write-Host "R12_RESULT infra=$(if ($failures) {'FAIL'} else {'PASS'}) candidate=$candidateId protocol=$protocol recovery=$recovery failures=$failures run=$out"
if ($failures) { exit 1 }
