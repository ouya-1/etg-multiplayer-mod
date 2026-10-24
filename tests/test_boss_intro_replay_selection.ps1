# #317 offline regression: pure boss-intro replay selection + frozen dedicated paths.
# No game, no Unity: extracts the product pure functions (no Unity types), compiles them with the
# fixture under csc -langversion:5, runs the baseline, then mutates one product line at a time and
# requires the expected FAIL (mutation negative control). Also pins the four byte-frozen source
# blocks (Gull material block / Meduzi method / TrackGullFeatherPhase / Gull bit3 term) by SHA256
# AND byte length so an accidentally widened extraction range cannot pass unnoticed.
#
# Token policy (Lead 2026-10-25): every boolean token names its exact scope and has a negative
# control; STATIC_* tokens are re-evaluated on the mutated source, PIN_* tokens tamper the pinned
# block text (a pin without a tamper test is only a report, not an assertion).
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$productSource = Join-Path $project 'src\EtgMultiplayerBosses.cs'
$fixtureSource = Join-Path $PSScriptRoot 'BossIntroReplaySelectionTests.cs'
$run = Join-Path $project ('build\boss-intro-replay-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path (Join-Path $run 'inputs') -Force
$snapshots = foreach ($path in @($productSource, $fixtureSource, $PSCommandPath)) {
    $snapshot = Join-Path (Join-Path $run 'inputs') (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{ source = $path; snapshot = $snapshot; sha256 = (Get-FileHash -LiteralPath $snapshot).Hash }
}
$snapshots | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$source = [IO.File]::ReadAllText($productSource)
$script:failures = 0

function Write-Check {
    param([bool]$Value, [string]$Name, [string]$Detail = '')
    if ($Value) {
        Write-Output ('PASS ' + $Name + $(if ($Detail) { ' ' + $Detail } else { '' }))
    } else {
        $script:failures++
        Write-Output ('FAIL ' + $Name + $(if ($Detail) { ' ' + $Detail } else { '' }))
    }
}

function Get-SourceBlock {
    param([string]$Text, [string]$StartNeedle, [string]$EndNeedle)
    $start = $Text.IndexOf($StartNeedle, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw ('block start missing: ' + $StartNeedle) }
    $end = $Text.IndexOf($EndNeedle, $start, [StringComparison]::Ordinal)
    if ($end -lt 0) { throw ('block end missing: ' + $EndNeedle) }
    return $Text.Substring($start, $end - $start + $EndNeedle.Length)
}

function Get-Sha256 {
    param([string]$Text)
    $normalized = $Text.Replace("`r`n", "`n")
    $bytes = [Text.Encoding]::UTF8.GetBytes($normalized)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-', '') }
    finally { $sha.Dispose() }
}

function Get-ByteCount {
    param([string]$Text)
    return [Text.Encoding]::UTF8.GetByteCount($Text.Replace("`r`n", "`n"))
}

function Build-Extracted {
    param([string]$Text, [string]$OutFile)
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System;')
    $pieces.Add('public partial class EtgMultiplayerPlugin')
    $pieces.Add('{')
    $patterns = @(
        @{ Name = 'BossIntroMaterialSelection'; Regex = '(?ms)^        private struct BossIntroMaterialSelection\r?\n        \{.*?^        \}' },
        @{ Name = 'BossIntroDrawState'; Regex = '(?ms)^        private struct BossIntroDrawState\r?\n        \{.*?^        \}' },
        @{ Name = 'BossIntroFieldsValid'; Regex = '(?ms)^        private static bool BossIntroFieldsValid\(.*?^        \}' },
        @{ Name = 'SelectBossIntroMaterial'; Regex = '(?ms)^        private static BossIntroMaterialSelection SelectBossIntroMaterial\(.*?^        \}' },
        @{ Name = 'SelectBossIntroDrawState'; Regex = '(?ms)^        private static BossIntroDrawState SelectBossIntroDrawState\(.*?^        \}' }
    )
    foreach ($pattern in $patterns) {
        $foundBlocks = [regex]::Matches($Text, $pattern.Regex)
        if ($foundBlocks.Count -ne 1) { throw ('pure-block extraction mismatch: ' + $pattern.Name + ' count=' + $foundBlocks.Count) }
        $pieces.Add($foundBlocks[0].Value)
    }
    $pieces.Add('}')
    [IO.File]::WriteAllText($OutFile, ($pieces -join "`r`n"))
}

function Invoke-Csc {
    param([string]$Extracted, [string]$Exe, [string]$Log)
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $csc)) { throw ('csc missing: ' + $csc) }
    & $csc -nologo -utf8output -codepage:65001 -langversion:5 ("-out:" + $Exe) $Extracted $fixtureSource 2>&1 |
        Tee-Object -FilePath $Log
    if ($LASTEXITCODE -ne 0) { throw ('csc failed: ' + $Log) }
}

# ---- static tokens: each value is re-evaluated on mutated text by a negative control ----------
function Get-StaticChecks {
    param([string]$Text)
    $checks = [Collections.Generic.List[object]]::new()
    $gullBlock = Get-SourceBlock -Text $Text -StartNeedle '                if (gull != null && gull.gullAnimator != null)' -EndNeedle "`n                }"
    $meduziBlock = Get-SourceBlock -Text $Text -StartNeedle '        private void TryStartClientMeduziIntro(BossFrame frame, AIActor actor)' -EndNeedle "`n        }"
    $featherBlock = Get-SourceBlock -Text $Text -StartNeedle '        private void TrackGullFeatherPhase(BossFrame frame, AIActor actor)' -EndNeedle "`n        }"
    # 从文本抽取 bit3 置位项（不能硬编码原文，否则 pin 篡改负控永远命中旧常量）。
    $bitStart = $Text.IndexOf('| (gull != null ?', [StringComparison]::Ordinal)
    $bitTerm = ''
    if ($bitStart -ge 0) {
        $bitEnd = $Text.IndexOf(')', $bitStart, [StringComparison]::Ordinal)
        if ($bitEnd -gt $bitStart) { $bitTerm = $Text.Substring($bitStart, $bitEnd - $bitStart + 1) }
    }
    $pins = @(
        @{ Name = 'gull-material-block'; Block = $gullBlock; Bytes = 822; Sha = '561FFD6BE142C8E200FD66F5F1EC649B7B7470E41E2D56AB436353BB3A55997F' },
        @{ Name = 'meduzi-intro-method'; Block = $meduziBlock; Bytes = 1267; Sha = '9C7AFC258D1E18163725EDBC793D1D9445666330FB74100DD391F6919AF2C2D7' },
        @{ Name = 'gull-feather-method'; Block = $featherBlock; Bytes = 482; Sha = 'D9CCC89B47F1F03BEC3BFAB9BF5850D23B33EA31016E5FA6F475001BE5EEE925' },
        @{ Name = 'gull-bit3-term'; Block = $bitTerm; Bytes = 24; Sha = '20D103AB5B0714A981486E8F4B2DBFC09C2292EDCE263093768304C760DE20FC' }
    )
    foreach ($pin in $pins) {
        $actualSha = Get-Sha256 -Text $pin.Block
        $actualBytes = Get-ByteCount -Text $pin.Block
        $checks.Add([pscustomobject]@{ Value = ($actualSha -eq $pin.Sha -and $actualBytes -eq $pin.Bytes); Name = 'STATIC_FROZEN ' + $pin.Name; Detail = 'sha=' + $actualSha + ' bytes=' + $actualBytes })
    }
    $wiring = @(
        @{ Name = 'generic-material-call'; Needle = 'SelectBossIntroMaterial(true, false,' },
        @{ Name = 'draw-state-call'; Needle = 'SelectBossIntroDrawState(frame.flags)' },
        @{ Name = 'wire-contract-call'; Needle = 'BossIntroFieldsValid(frame.flags, frame.introSprite, frame.gunSprite)' },
        @{ Name = 'missing-record-call'; Needle = 'RecordBossIntroMaterialMissing(frame, actor)' },
        @{ Name = 'meduzi-exclusion'; Needle = 'running && !gullIntroFilled && actor.GetComponent<MeduziIntroDoer>() == null' },
        @{ Name = 'gull-legacy-restore'; Needle = 'if (!gullIntroFilled && !genericMaterialFilled && frame.introSprite < 0) frame.introSprite = 0;' },
        @{ Name = 'gull-no-material-bit3-clear'; Needle = 'if (gull != null) frame.flags &= unchecked((byte)~8);' },
        @{ Name = 'gull-legacy-guard'; Needle = '!gullIntroFilled && !genericMaterialFilled' }
    )
    foreach ($item in $wiring) {
        $checks.Add([pscustomobject]@{ Value = $Text.Contains($item.Needle); Name = 'STATIC_WIRING ' + $item.Name; Detail = 'present=' + $Text.Contains($item.Needle) })
    }
    $oldGate = 'if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; }'
    $checks.Add([pscustomobject]@{ Value = (-not $Text.Contains($oldGate)); Name = 'STATIC_OLD_GULL_GATE'; Detail = 'absent=' + (-not $Text.Contains($oldGate)) })
    $genericStart = $Text.IndexOf('// #317 E2：', [StringComparison]::Ordinal)
    $genericEnd = if ($genericStart -ge 0) { $Text.IndexOf('tk2dSprite shadow =', $genericStart, [StringComparison]::Ordinal) } else { -1 }
    $located = ($genericStart -ge 0 -and $genericEnd -gt $genericStart)
    $checks.Add([pscustomobject]@{ Value = $located; Name = 'STATIC_GENERIC_BLOCK'; Detail = 'located=' + $located })
    $genericBlock = if ($located) { $Text.Substring($genericStart, $genericEnd - $genericStart) } else { '' }
    $checks.Add([pscustomobject]@{ Value = ($located -and -not $genericBlock.Contains('gullAnimator')); Name = 'STATIC_GENERIC_BLOCK gull-animator'; Detail = 'absent=' + ($located -and -not $genericBlock.Contains('gullAnimator')) })
    $checks.Add([pscustomobject]@{ Value = ($located -and $genericBlock.Contains('actor.sprite.spriteId')); Name = 'STATIC_GENERIC_BLOCK sprite-id-sample'; Detail = 'present=' + ($located -and $genericBlock.Contains('actor.sprite.spriteId')) })
    $checks.Add([pscustomobject]@{ Value = ($located -and $genericBlock.Contains('HeightOffGround')); Name = 'STATIC_GENERIC_BLOCK height-sample'; Detail = 'present=' + ($located -and $genericBlock.Contains('HeightOffGround')) })
    return $checks
}

# ---- baseline -------------------------------------------------------------------------------
$extracted = Join-Path $run 'BossIntroPureFunctions.cs'
Build-Extracted -Text $source -OutFile $extracted
$exe = Join-Path $run 'BossIntroReplaySelectionTests.exe'
Invoke-Csc -Extracted $extracted -Exe $exe -Log (Join-Path $run 'compile.log')
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
$baselineExit = $LASTEXITCODE
$baselineLog = Get-Content -LiteralPath (Join-Path $run 'result.log')
$summary = @($baselineLog | Where-Object { $_ -like 'SUMMARY checks=*' })
Write-Check ($baselineExit -eq 0) 'baseline exit' ('exit=' + $baselineExit)
Write-Check ($summary.Count -eq 1 -and $summary[0] -eq 'SUMMARY checks=40 failures=0') 'baseline summary' ($summary -join ';')
Write-Check (@($baselineLog | Where-Object { $_.StartsWith('FAIL ') }).Count -eq 0) 'baseline has no FAIL'

foreach ($check in Get-StaticChecks -Text $source) {
    Write-Check $check.Value $check.Name $check.Detail
}

# ---- pure-function mutation negative control -------------------------------------------------
$mutations = @(
    @{ Name = 'missing-never-records'; Before = 'selection.recordMissing = true;'; After = 'selection.recordMissing = false;';
       Expected = 'FAIL missing sprite records an explicit missing event' },
    @{ Name = 'material-no-bit3'; Before = 'selection.flags = 8;'; After = 'selection.flags = 0;';
       Expected = 'FAIL running with sprite sets bit3 (has replayable material)' },
    @{ Name = 'draw-silent-missing'; Before = 'state.recordMissing = running && !material;'; After = 'state.recordMissing = false;';
       Expected = 'FAIL running without material is an explicit missing record' },
    @{ Name = 'draw-without-running'; Before = 'state.draw = running && material;'; After = 'state.draw = material;';
       Expected = 'FAIL gull tail (bit3 only) is not drawn and is not a missing record' },
    @{ Name = 'contract-allows-negative-intro'; Before = 'if (running && introSprite < 0) return false;'; After = 'if (running && introSprite < -2) return false;';
       Expected = 'FAIL bit3 with introSprite=-1 is rejected' },
    @{ Name = 'contract-allows-unset-intro'; Before = 'else if (introSprite > 0) return false;'; After = 'else if (introSprite > 100) return false;';
       Expected = 'FAIL unset bit3 with nonnegative introSprite is rejected' }
)
foreach ($mutation in $mutations) {
    $count = ([regex]::Matches($source, [regex]::Escape($mutation.Before))).Count
    if ($count -ne 1) { throw ('mutation anchor count != 1: ' + $mutation.Name + ' count=' + $count) }
    $mutated = $source.Replace($mutation.Before, $mutation.After)
    $mutDir = Join-Path $run ('mut-' + $mutation.Name)
    $null = New-Item -ItemType Directory -Path $mutDir
    $mutExtracted = Join-Path $mutDir 'BossIntroPureFunctions.cs'
    Build-Extracted -Text $mutated -OutFile $mutExtracted
    $mutExe = Join-Path $mutDir 'BossIntroReplaySelectionTests.exe'
    Invoke-Csc -Extracted $mutExtracted -Exe $mutExe -Log (Join-Path $mutDir 'compile.log')
    & $mutExe | Tee-Object -FilePath (Join-Path $mutDir 'result.log')
    $mutExit = $LASTEXITCODE
    $caught = $mutExit -ne 0 -and (@(Get-Content -LiteralPath (Join-Path $mutDir 'result.log')) -contains $mutation.Expected)
    Write-Check $caught ('mutation ' + $mutation.Name) ('exit=' + $mutExit + ' expected=' + $mutation.Expected)
}

# ---- static-token negative controls (tamper the pinned text / wiring needle) ------------------
$staticMutations = @(
    @{ Name = 'pin-gull-block-changed'; Before = 'tk2dBaseSprite sprite = gull.gullAnimator.Sprite;'; After = 'tk2dBaseSprite sprite =  gull.gullAnimator.Sprite;'; Expected = 'STATIC_FROZEN gull-material-block' },
    @{ Name = 'pin-meduzi-method-changed'; Before = 'private void TryStartClientMeduziIntro(BossFrame frame, AIActor actor)'; After = 'private void TryStartClientMeduziIntro(BossFrame frame, AIActor actor) '; Expected = 'STATIC_FROZEN meduzi-intro-method' },
    @{ Name = 'pin-feather-method-changed'; Before = 'private void TrackGullFeatherPhase(BossFrame frame, AIActor actor)'; After = 'private void TrackGullFeatherPhase(BossFrame frame, AIActor actor) '; Expected = 'STATIC_FROZEN gull-feather-method' },
    @{ Name = 'pin-bit3-term-changed'; Before = '| (gull != null ? 8 : 0)'; After = '| (gull != null ? 9 : 0)'; Expected = 'STATIC_FROZEN gull-bit3-term' },
    @{ Name = 'wiring-generic-material-call'; Before = 'SelectBossIntroMaterial(true, false,'; After = 'SelectBossIntroMaterial(false, false,'; Expected = 'STATIC_WIRING generic-material-call' },
    @{ Name = 'wiring-draw-state-call'; Before = 'SelectBossIntroDrawState(frame.flags)'; After = 'SelectBossIntroDrawState(frame.phase)'; Expected = 'STATIC_WIRING draw-state-call' },
    @{ Name = 'wiring-wire-contract-call'; Before = 'BossIntroFieldsValid(frame.flags, frame.introSprite, frame.gunSprite)'; After = 'BossIntroFieldsValid(frame.flags, frame.introSprite, 0)'; Expected = 'STATIC_WIRING wire-contract-call' },
    @{ Name = 'wiring-missing-record-call'; Before = 'RecordBossIntroMaterialMissing(frame, actor)'; After = 'RecordBossIntroMaterialMissing(frame, null)'; Expected = 'STATIC_WIRING missing-record-call' },
    @{ Name = 'wiring-meduzi-exclusion'; Before = 'running && !gullIntroFilled && actor.GetComponent<MeduziIntroDoer>() == null'; After = 'running && !gullIntroFilled && actor.GetComponent<MeduziIntroDoer>() != null'; Expected = 'STATIC_WIRING meduzi-exclusion' },
    @{ Name = 'wiring-gull-legacy-restore'; Before = 'if (!gullIntroFilled && !genericMaterialFilled && frame.introSprite < 0) frame.introSprite = 0;'; After = 'if (gullIntroFilled && !genericMaterialFilled && frame.introSprite < 0) frame.introSprite = 0;'; Expected = 'STATIC_WIRING gull-legacy-restore' },
    @{ Name = 'wiring-gull-no-material-clear'; Before = 'if (gull != null) frame.flags &= unchecked((byte)~8);'; After = 'if (gull != null) frame.flags |= 8;'; Expected = 'STATIC_WIRING gull-no-material-bit3-clear' },
    @{ Name = 'wiring-gull-legacy-guard'; Before = '!gullIntroFilled && !genericMaterialFilled && frame.introSprite < 0'; After = '!gullIntroFilled && false && frame.introSprite < 0'; Expected = 'STATIC_WIRING gull-legacy-guard' },
    @{ Name = 'wiring-old-gate-restored'; Before = 'BossIntroDrawState drawState = SelectBossIntroDrawState(frame.flags);'; After = 'if ((frame.flags & 9) != 9) { DestroyBossIntroActors(frame.id); return; } BossIntroDrawState drawState = SelectBossIntroDrawState(frame.flags);'; Expected = 'STATIC_OLD_GULL_GATE' },
    @{ Name = 'wiring-generic-block-missing'; Before = '// #317 E2：'; After = '// #317 E2-mutated：'; Expected = 'STATIC_GENERIC_BLOCK' },
    @{ Name = 'wiring-gull-animator-leak'; Before = '// #317 E2：'; After = '// #317 E2： gullAnimator'; Expected = 'STATIC_GENERIC_BLOCK gull-animator' },
    @{ Name = 'wiring-sprite-sample-missing'; Before = 'actor.sprite != null ? actor.sprite.spriteId : -1,'; After = 'actor.sprite != null ? -1 : -1,'; Expected = 'STATIC_GENERIC_BLOCK sprite-id-sample' },
    @{ Name = 'wiring-height-sample-missing'; Before = 'actor.sprite != null ? actor.sprite.HeightOffGround : 0f,'; After = 'actor.sprite != null ? 0f : 0f,'; Expected = 'STATIC_GENERIC_BLOCK height-sample' }
)
foreach ($mutation in $staticMutations) {
    $count = ([regex]::Matches($source, [regex]::Escape($mutation.Before))).Count
    if ($count -ne 1) { throw ('static mutation anchor count != 1: ' + $mutation.Name + ' count=' + $count) }
    $mutated = $source.Replace($mutation.Before, $mutation.After)
    $checks = Get-StaticChecks -Text $mutated
    $hit = @($checks | Where-Object { $_.Name -eq $mutation.Expected -and -not $_.Value })
    Write-Check ($hit.Count -eq 1) ('mutation ' + $mutation.Name) ('static-expected=' + $mutation.Expected + ' false-count=' + $hit.Count)
}

$failed = $script:failures -ne 0
Write-Output ('SUMMARY ' + $(if ($failed) { 'FAIL' } else { 'PASS' }) + ' failures=' + $script:failures + ' run=' + $run)
if ($failed) { exit 1 }
exit 0
