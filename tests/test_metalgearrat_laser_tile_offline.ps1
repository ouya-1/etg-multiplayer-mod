#requires -Version 7.0
# #287-a1 offline gate (tests-only): locks the tile-restore observation accounting and the wrapper's
# tile criterion, with no game, no build, no native run and no csc process.
#
# What it does, in order:
#   G1 identity     - the real wrapper's bytes are unchanged and its criterion region has the expected
#                     shape; the criterion is EXTRACTED from the real wrapper with the PowerShell AST
#                     and executed, never copied into this file. Both trees' git identity is recorded.
#   G2 replay       - a 13-case red/green matrix against that extracted criterion, the same criterion
#                     replayed over 4 frozen authority evidence sets (112 nodes each, 448 total), the
#                     pre-#287 wrapper's criterion (git show e966bc8) rejecting all 448 nodes with its own
#                     text, and the 8 negative controls defined by lane 68w.
#   G3 texts        - the three historical throw texts still occur exactly once each in the real wrapper.
#   G4 fields       - every node field the criterion reads is published by the driver's node-row section,
#                     and the seven fields this ticket depends on are all covered.
#   G5 accounting   - the driver's three-way restore ledger runs AFTER node.endedEarly is classified,
#                     never reads the birth-instant snapshot, and publishes a run-level total.
#   G6 regression   - three fast pure-static projectile-case gates (never packet_compile).
#
# Exit codes: 0 = PASS, 1 = assertion/matrix failure, 2 = harness (missing file, parse failure, empty
# extraction block, wrapper/driver/evidence SHA or evidence node-count mismatch, unexpected error).
# The receipt is written in finally, always, including on harness failure (status=UNVERIFIED).
#
# Usage (PowerShell 7, -NoProfile; one command, no line continuation needed):
#   pwsh -NoProfile -File <worktree>/tests/test_metalgearrat_laser_tile_offline.ps1 -TestsRoot <worktree> -EvidenceRoot <main tree> -ReceiptRoot <main tree>/build/lane-287-a1
[CmdletBinding()]
param(
    # Candidate worktree that holds wrapper/driver/new gate (read-only for this gate).
    [string]$TestsRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path,
    # Main tree that holds the four frozen evidence sets (read-only).
    [string]$EvidenceRoot = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod',
    # Main-tree build/lane-287-a1; the receipt directory is created under it.
    [string]$ReceiptRoot = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lane-287-a1'
)

$ErrorActionPreference = 'Stop'

# ------------------------------------------------------------------ constants
# #287：这个 pin 原先指 `3e88ea84` 时的 wrapper。`257b5d91`（修掉 44 个 wrapper 里
# 恒假的 `projectileInstanceCaseSha256` 断言）改了同一文件，pin 随之陈旧、离线门每次
# 都在 G1 以 `wrapper SHA256 ... byte-identical` 挡回。pin 的目的是「本轮判据没被改掉」，
# 因此随该文件的合法演进更新一次，同时 G1 的其余四条（0 次读 tileCollisionIgnored、
# 提取到的判据块非空、按 ignoreCalls / tileCollisionRestored 定位）继续独立成立，
# 不靠这个哈希单独担保。
$script:ExpectedWrapperSha = 'AF1C8D88067D7251E8D854C11B7C0025B0E19BB8EF5666250D80C798D9693D68'
$script:FixtureShaBefore = 'AB88C2CF2A76F744AE2E812C176EE9A8C0939DDC3D3278D7AAC89209CC8A9EAF'
$script:OldWrapperCommit = 'e966bc8'
$script:BriefSha = '21d4c665003c7331eea6ed953fd710b4c3e9b481131d1493fedce7c2f72057f3'
$script:PlanReviewSha = [ordered]@{
    final = '191db601df737fbcd663baedbc50d8548cfd9bbeb8112b7674c6eccf862df06e'
    intermediate = 'a7edccd5695db9a5ac0ea7349bf74400994f4885a3d226b28b9b64069775b410'
    preAddendum = '3a3bd27d01be15778fcf6a718211bedcac6d1467db587ca450c2bf5253ba28a4'
    note = 'HEPHAESTUS-BRIEF-287-A1.md 21d4c665... is the authority; B1-RESOLVED is in the final review.'
}
$script:TextCall = 'A laser bullet did not run the original IgnoreTileCollisionsFor(1.25) exactly once with 1.25.'
$script:TextNotAfterPrefix = 'A laser bullet restored its tile collisions not after the ignore call'
$script:TextOutlived = 'A laser bullet that outlived its dwell never showed its tile collisions restored.'
$script:OldCriterionText = 'A laser bullet never had its tile collisions suppressed.'
$script:RequiredFields = @('ignoreCalls', 'ignoreWrongArgument', 'ignoreSeconds', 'ignoreTick',
    'tileCollisionRestored', 'ignoreEndTick', 'endedEarly')
$script:EvidenceSpec = [ordered]@{
    '68r1'    = @{ Path = 'build/lane-68-a1/evidence-68-r1/A/projectile-instance.json'
                   Sha = '923A3B8260BF30FD03D2AECC4352E8F4C7C68C7E77FE34ECF2D854BC02099F76'; Nodes = 112 }
    '282r1'   = @{ Path = 'build/lane-282-a1/native-282-r1/native/A/projectile-instance.json'
                   Sha = '2E0B4DD0B4CDA889A83B5854290488D0B4A413A38D6392C8F8F3BF8F53617DC4'; Nodes = 112 }
    '282v_r2' = @{ Path = 'build/lane-282v-a1/native-282-r2/native/A/projectile-instance.json'
                   Sha = '83036B61ABDFC0099272FFF929BE9780194109433A68F8A35CC2A45C1C71EC67'; Nodes = 112 }
    '281b_r1' = @{ Path = 'build/lane-281b-a1/native-281b/native/A/projectile-instance.json'
                   Sha = 'CD9F40FDD727F80B1A61FC6EC88DCF777293327DA1EF0F1838AD98D5F8E7C72C'; Nodes = 112 }
}
$script:GateScripts = @(
    @{ name = 'options'; file = 'test_projectile_case_options.ps1' },
    @{ name = 'arena_options'; file = 'test_projectile_case_arena_options.ps1' },
    @{ name = 'receipt'; file = 'test_projectile_case_receipt.ps1' }
)

# ------------------------------------------------------------------ state
$script:Passed = 0
$script:Failed = 0
$script:Checks = [System.Collections.Generic.List[object]]::new()
$script:Cases = [System.Collections.Generic.List[object]]::new()
$script:Mutants = [System.Collections.Generic.List[object]]::new()
$script:EvidenceRows = [ordered]@{}
$script:Gates = [ordered]@{}
$script:HarnessFailure = $null
$script:ExitCode = 2
$script:StartedAt = (Get-Date)
$script:Stamp = $script:StartedAt.ToString('yyyyMMdd-HHmmss')
$script:ReceiptDir = Join-Path $ReceiptRoot ('offline-' + $script:Stamp)
$script:WrapperPath = Join-Path (Join-Path $TestsRoot 'tests') 'test_metalgearrat_laser_native.ps1'
$script:DriverPath = Join-Path (Join-Path $TestsRoot 'tests') 'MetalGearRatLaserInstance.cs'
$script:RecordPath = Join-Path (Join-Path $TestsRoot 'tests') 'projectile-instances\metalgearrat-laser-hold.json'
$wrapperSha = $null
$driverSha = $null
$recordSha = $null
$treeTests = $null
$treeEvidence = $null
$crit = $null
$oldCrit = $null
$critFields = @()
$oldWrapperPath = Join-Path $script:ReceiptDir 'wrapper-e966bc8.ps1'
$absTests = $TestsRoot
$absEvidence = $EvidenceRoot
try { $absTests = (Resolve-Path -LiteralPath $TestsRoot).Path } catch { }
try { $absEvidence = (Resolve-Path -LiteralPath $EvidenceRoot).Path } catch { }

# ------------------------------------------------------------------ helpers
function Assert-True([bool]$Condition, [string]$Name, [string]$Detail = '') {
    if ($Condition) {
        $script:Passed++
        Write-Host ("PASS {0}" -f $Name)
    } else {
        $script:Failed++
        if ($Detail) { Write-Host ("FAIL {0} -- {1}" -f $Name, $Detail) } else { Write-Host ("FAIL {0}" -f $Name) }
    }
    $script:Checks.Add([ordered]@{ name = $Name; ok = [bool]$Condition; detail = $Detail })
}

function Stop-Harness([string]$Message) {
    throw [System.InvalidOperationException]::new('HARNESS: ' + $Message)
}

function Get-Sha256Hex([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant()
}

function Get-TextSha256([string]$Text) {
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData(
        [Text.Encoding]::UTF8.GetBytes([string]$Text)))
}

function Count-Occurrences([string]$Haystack, [string]$Needle) {
    if ([string]::IsNullOrEmpty($Needle)) { return 0 }
    return [regex]::Matches([string]$Haystack, [regex]::Escape($Needle)).Count
}

function Get-TreeIdentity([string]$Path) {
    $head = 'unavailable'
    $dirty = @()
    $headText = @()
    try {
        $headText = @(& git -C $Path rev-parse HEAD 2>$null)
        if ($LASTEXITCODE -eq 0 -and $headText.Count -gt 0) { $head = ([string]$headText[0]).Trim() }
    } catch { }
    try { $dirty = @(& git -C $Path status --porcelain 2>$null) } catch { }
    return [ordered]@{
        root = $Path; head = $head; dirtyCount = $dirty.Count
        dirty = @($dirty | Select-Object -First 40)
    }
}

function Get-ParsedFile([string]$Path, [string]$What) {
    $tokens = $null
    $errors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$errors)
    if ($errors.Count -gt 0) {
        Stop-Harness ("{0} has parse errors: {1}" -f $What, $errors[0].Message)
    }
    return $ast
}

function Get-LaserLoop([System.Management.Automation.Language.Ast]$Ast, [string]$What) {
    $assign = @($Ast.FindAll({
                param($n)
                $n -is [System.Management.Automation.Language.AssignmentStatementAst] -and
                $n.Left.Extent.Text -eq '$laser'
            }, $true)) | Select-Object -First 1
    if ($null -eq $assign) { Stop-Harness ('$laser assignment not found in {0}' -f $What) }
    $loop = @($Ast.FindAll({
                param($n)
                $n -is [System.Management.Automation.Language.ForEachStatementAst] -and
                $n.Variable.VariablePath.UserPath -eq 'node' -and
                $n.Extent.StartOffset -gt $assign.Extent.EndOffset
            }, $true)) | Select-Object -First 1
    if ($null -eq $loop) { Stop-Harness ('foreach(node in laser) loop not found in {0}' -f $What) }
    return $loop
}

function Get-NewCriterion([System.Management.Automation.Language.Ast]$Ast, [string]$What) {
    $loop = Get-LaserLoop $Ast $What
    $ifs = @($loop.FindAll({
                param($n) $n -is [System.Management.Automation.Language.IfStatementAst]
            }, $true))
    $call = @($ifs | Where-Object { $_.Clauses[0].Item1.Extent.Text -match 'ignoreCalls' }) | Select-Object -First 1
    $restore = @($ifs | Where-Object { $_.Clauses[0].Item1.Extent.Text -match 'tileCollisionRestored' }) | Select-Object -First 1
    if ($null -eq $call -or $null -eq $restore) {
        Stop-Harness ("tile criterion If statements not found in {0} (call={1} restore={2})" -f $What,
            ($null -ne $call), ($null -ne $restore))
    }
    $criterion = $call.Extent.Text + [Environment]::NewLine + $restore.Extent.Text
    if ([string]::IsNullOrWhiteSpace($criterion)) { Stop-Harness ("extracted criterion is empty in {0}" -f $What) }
    return [ordered]@{
        text = $criterion; callIf = $call; restoreIf = $restore
        callCondition = $call.Clauses[0].Item1.Extent.Text
        restoreCondition = $restore.Clauses[0].Item1.Extent.Text
        restoreClauseCount = $restore.Clauses.Count
    }
}

function Get-OldCriterion([System.Management.Automation.Language.Ast]$Ast, [string]$What) {
    $loop = Get-LaserLoop $Ast $What
    $ifs = @($loop.FindAll({
                param($n) $n -is [System.Management.Automation.Language.IfStatementAst]
            }, $true))
    $old = @($ifs | Where-Object { $_.Clauses[0].Item1.Extent.Text -match 'tileCollisionIgnored' }) | Select-Object -First 1
    if ($null -eq $old) { Stop-Harness ("pre-#287 tileCollisionIgnored criterion not found in {0}" -f $What) }
    return [ordered]@{ text = $old.Extent.Text; condition = $old.Clauses[0].Item1.Extent.Text }
}

function New-CriterionBlock([string]$CriterionText) {
    # The criterion is executed exactly as extracted; only the loop that feeds it is added here.
    return [scriptblock]::Create('param($node)' + [Environment]::NewLine + $CriterionText)
}

function Invoke-CriterionOnNode([scriptblock]$Criterion, $Node) {
    try {
        & $Criterion $Node
        return [ordered]@{ Threw = $false; Message = $null }
    } catch {
        return [ordered]@{ Threw = $true; Message = [string]$_.Exception.Message }
    }
}

function Get-NodeFieldsReadFromAst([System.Management.Automation.Language.Ast]$Ast) {
    $fields = [System.Collections.Generic.List[string]]::new()
    foreach ($m in $Ast.FindAll({
                param($n)
                $n -is [System.Management.Automation.Language.MemberExpressionAst] -and
                -not $n.Static -and $n.Expression.Extent.Text -eq '$node'
            }, $true)) {
        if ($m.Member -is [System.Management.Automation.Language.StringConstantExpressionAst]) {
            $fields.Add([string]$m.Member.Value)
        }
    }
    return @($fields | Sort-Object -Unique)
}

function Get-AstStringText([System.Management.Automation.Language.Ast]$Ast) {
    $values = [System.Collections.Generic.List[string]]::new()
    foreach ($n in $Ast.FindAll({
                param($x)
                $x -is [System.Management.Automation.Language.StringConstantExpressionAst] -or
                $x -is [System.Management.Automation.Language.ExpandableStringExpressionAst]
            }, $true)) {
        $values.Add([string]$n.Value)
    }
    return ($values -join [Environment]::NewLine)
}

function Get-DriverNodePublishSection([string]$DriverText) {
    $startToken = 'private List<Dictionary<string, object>> MetalGearRatLaserNodeRows()'
    $endToken = 'private void WriteMetalGearRatLaserEvidence()'
    $start = $DriverText.IndexOf($startToken, [StringComparison]::Ordinal)
    $end = $DriverText.IndexOf($endToken, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $end -le $start) { Stop-Harness 'driver node-row publish section not found' }
    $region = $DriverText.Substring($start, $end - $start)
    $fields = @([regex]::Matches($region, '"([A-Za-z][A-Za-z0-9]*)"\s*,') |
        ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    return [ordered]@{ start = $start; end = $end; region = $region; fields = $fields }
}

function Invoke-ChildGate([string]$ScriptPath, [string]$LogStem, [int]$TimeoutMs) {
    $pwsh = Join-Path $PSHOME 'pwsh.exe'
    if (-not (Test-Path -LiteralPath $pwsh -PathType Leaf)) {
        $proc = Get-Process -Id $PID -ErrorAction SilentlyContinue
        if ($null -ne $proc -and $proc.Path) { $pwsh = $proc.Path }
    }
    if (-not (Test-Path -LiteralPath $pwsh -PathType Leaf)) {
        return [ordered]@{ available = $false; skipped = $true; reason = 'pwsh executable not found'; exit = $null }
    }
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $pwsh
    $psi.ArgumentList.Add('-NoProfile')
    $psi.ArgumentList.Add('-NonInteractive')
    $psi.ArgumentList.Add('-File')
    $psi.ArgumentList.Add($ScriptPath)
    $psi.WorkingDirectory = $TestsRoot
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        $p = [System.Diagnostics.Process]::Start($psi)
    } catch {
        return [ordered]@{ available = $false; skipped = $true; reason = ('could not start pwsh: ' + $_.Exception.Message); exit = $null }
    }
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    $exited = $p.WaitForExit($TimeoutMs)
    if (-not $exited) {
        try { $p.Kill($true) } catch { }
        try { [void]$p.WaitForExit(5000) } catch { }
    }
    $stdout = $outTask.GetAwaiter().GetResult()
    $stderr = $errTask.GetAwaiter().GetResult()
    $watch.Stop()
    $exit = if ($exited) { $p.ExitCode } else { -1 }
    $outPath = Join-Path $script:ReceiptDir ($LogStem + '.stdout.txt')
    $errPath = Join-Path $script:ReceiptDir ($LogStem + '.stderr.txt')
    [IO.File]::WriteAllText($outPath, [string]$stdout, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($errPath, [string]$stderr, [Text.UTF8Encoding]::new($false))
    return [ordered]@{
        available = $true; skipped = $false; exit = $exit; timedOut = (-not $exited)
        seconds = [math]::Round($watch.Elapsed.TotalSeconds, 2)
        stdoutPath = $outPath; stderrPath = $errPath
        stdoutTail = @(([string]$stdout -split '\r?\n') | Where-Object { $_ } | Select-Object -Last 3)
    }
}

# ------------------------------------------------------------------ run
New-Item -ItemType Directory -Force -Path $script:ReceiptDir | Out-Null
try {
    # ---------------------------------------------------------- inputs
    $requiredInputs = @(
        @{ path = $script:WrapperPath; what = 'wrapper' },
        @{ path = $script:DriverPath; what = 'driver' },
        @{ path = $script:RecordPath; what = 'instance record' })
    foreach ($required in $requiredInputs) {
        if (-not (Test-Path -LiteralPath $required.path -PathType Leaf)) {
            Stop-Harness ("{0} missing: {1}" -f $required.what, $required.path)
        }
    }
    $wrapperSha = Get-Sha256Hex $script:WrapperPath
    if ($wrapperSha -ne $script:ExpectedWrapperSha) {
        Stop-Harness ("wrapper SHA256 is {0}, expected {1}; the wrapper must stay byte-identical" -f
            $wrapperSha, $script:ExpectedWrapperSha)
    }
    $driverSha = Get-Sha256Hex $script:DriverPath
    $recordSha = Get-Sha256Hex $script:RecordPath

    $treeTests = Get-TreeIdentity $TestsRoot
    $treeEvidence = Get-TreeIdentity $EvidenceRoot

    # ---------------------------------------------------------- G1 identity + extraction
    $wrapperAst = Get-ParsedFile $script:WrapperPath 'wrapper'
    $wrapperStrings = Get-AstStringText $wrapperAst
    $spawnFlagReads = @($wrapperAst.FindAll({
                param($n)
                $n -is [System.Management.Automation.Language.MemberExpressionAst] -and
                -not $n.Static -and $n.Expression.Extent.Text -eq '$node' -and
                $n.Member -is [System.Management.Automation.Language.StringConstantExpressionAst] -and
                $n.Member.Value -eq 'tileCollisionIgnored'
            }, $true)).Count
    $crit = Get-NewCriterion $wrapperAst 'wrapper'
    $criterionBlock = New-CriterionBlock $crit.text
    $critTokens = $null; $critErrors = $null
    $critAst = [System.Management.Automation.Language.Parser]::ParseInput($crit.text, [ref]$critTokens, [ref]$critErrors)
    if ($critErrors.Count -gt 0) { Stop-Harness ('extracted criterion does not parse: ' + $critErrors[0].Message) }
    $critFieldAst = Get-NodeFieldsReadFromAst $critAst
    $critFieldsRegex = @([regex]::Matches($crit.text, '\$node\.([A-Za-z_][A-Za-z0-9_]*)') |
        ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    $critFields = @($critFieldAst + $critFieldsRegex | Sort-Object -Unique)
    $critSpawnFlagReads = Count-Occurrences $crit.text '.tileCollisionIgnored'
    $critCalls = Count-Occurrences $crit.text 'IgnoreTileCollisionsFor'
    $critIgnoreTickReads = Count-Occurrences $crit.text 'ignoreTick'

    Assert-True ($wrapperSha -eq $script:ExpectedWrapperSha) 'G1 wrapper SHA256 equals AF1C8D...693D68 (byte-identical)'
    Assert-True ($spawnFlagReads -eq 0) 'G1 real wrapper reads $node.tileCollisionIgnored 0 times (AST)' ("reads=" + $spawnFlagReads)
    Assert-True (-not [string]::IsNullOrWhiteSpace($crit.text)) 'G1 extracted criterion block is non-empty'
    Assert-True ($crit.callCondition -match 'ignoreCalls') 'G1 call-criterion If found by its ignoreCalls condition'
    Assert-True ($crit.restoreCondition -match 'tileCollisionRestored') 'G1 restore-criterion If found by its tileCollisionRestored condition'
    Assert-True ($crit.restoreClauseCount -eq 2) 'G1 restore criterion is an if/elseif pair' ("clauses=" + $crit.restoreClauseCount)
    Assert-True ($critSpawnFlagReads -eq 0) 'G1 extracted criterion reads the birth-instant snapshot 0 times'
    Assert-True ($critCalls -eq 1) 'G1 extracted criterion is the one live IgnoreTileCollisionsFor criterion' ("calls=" + $critCalls)
    Assert-True ($critIgnoreTickReads -ge 1) 'G1 extracted criterion carries the ignoreTick lower bound'
    Assert-True ($wrapperStrings -match 'tileCollisionRestored') 'G1 wrapper criterion really references tileCollisionRestored'
    Assert-True ($treeTests.head -ne 'unavailable') 'G1 tests-tree git HEAD recorded'
    Assert-True ($treeEvidence.head -ne 'unavailable') 'G1 evidence-tree git HEAD recorded'

    # ---------------------------------------------------------- G2a matrix
    $base = [ordered]@{
        ignoreCalls = 1; ignoreWrongArgument = 0; ignoreSeconds = 1.25; ignoreTick = 61
        tileCollisionRestored = $true; ignoreEndTick = 136; endedEarly = $false
    }
    $caseDefs = @(
        @{ name = 'restored-normal';          kind = 'green'; expect = $null;                      over = @{} }
        @{ name = 'restored-boundary-after';  kind = 'green'; expect = $null;                      over = @{ ignoreEndTick = 62 } }
        @{ name = 'endedEarly-not-restored';  kind = 'green'; expect = $null;                      over = @{ tileCollisionRestored = $false; endedEarly = $true; ignoreEndTick = -1 } }
        @{ name = 'ignore-tick-zero';         kind = 'green'; expect = $null;                      over = @{ ignoreTick = 0; ignoreEndTick = 1 } }
        @{ name = 'endedEarly-ignore-zero';   kind = 'green'; expect = $null;                      over = @{ ignoreTick = 0; tileCollisionRestored = $false; endedEarly = $true } }
        @{ name = 'no-call';                  kind = 'red';   expect = $script:TextCall;           over = @{ ignoreCalls = 0 } }
        @{ name = 'double-call';              kind = 'red';   expect = $script:TextCall;           over = @{ ignoreCalls = 2 } }
        @{ name = 'wrong-seconds';            kind = 'red';   expect = $script:TextCall;           over = @{ ignoreSeconds = 1.2 } }
        @{ name = 'wrong-argument-flagged';   kind = 'red';   expect = $script:TextCall;           over = @{ ignoreWrongArgument = 1 } }
        @{ name = 'negative-ignore-tick';     kind = 'red';   expect = $script:TextCall;           over = @{ ignoreTick = -1 } }
        @{ name = 'restored-not-after';       kind = 'red';   expect = $script:TextNotAfterPrefix; over = @{ ignoreEndTick = 61 } }
        @{ name = 'restored-before-call';     kind = 'red';   expect = $script:TextNotAfterPrefix; over = @{ ignoreEndTick = 60 } }
        @{ name = 'outlived-not-restored';    kind = 'red';   expect = $script:TextOutlived;       over = @{ tileCollisionRestored = $false; endedEarly = $false; ignoreEndTick = -1 } }
    )
    foreach ($caseDef in $caseDefs) {
        $props = [ordered]@{}
        foreach ($k in $base.Keys) { $props[$k] = $base[$k] }
        foreach ($k in $caseDef.over.Keys) { $props[$k] = $caseDef.over[$k] }
        $node = [pscustomobject]$props
        $r = Invoke-CriterionOnNode $criterionBlock $node
        if ($caseDef.kind -eq 'green') {
            $ok = (-not $r.Threw)
        } else {
            $ok = ($r.Threw -and ([string]$r.Message).StartsWith([string]$caseDef.expect, [StringComparison]::Ordinal))
        }
        $script:Cases.Add([ordered]@{
                name = $caseDef.name; kind = $caseDef.kind; overrides = $caseDef.over; expected = $caseDef.expect
                threw = $r.Threw; message = $r.Message; ok = $ok
            })
        Assert-True $ok ("G2 case {0} ({1})" -f $caseDef.name, $caseDef.kind) ("threw={0} message={1}" -f $r.Threw, $r.Message)
    }

    # ---------------------------------------------------------- G2b evidence replay
    $oldLines = @(& git -C $TestsRoot show ('{0}:tests/test_metalgearrat_laser_native.ps1' -f $script:OldWrapperCommit) 2>$null)
    if ($LASTEXITCODE -ne 0 -or $oldLines.Count -eq 0) {
        Stop-Harness ('git show {0}:tests/test_metalgearrat_laser_native.ps1 failed' -f $script:OldWrapperCommit)
    }
    $oldWrapperText = ($oldLines -join [Environment]::NewLine) + [Environment]::NewLine
    [IO.File]::WriteAllText($oldWrapperPath, $oldWrapperText, [Text.UTF8Encoding]::new($false))
    $oldAst = Get-ParsedFile $oldWrapperPath ('pre-#287 wrapper at ' + $script:OldWrapperCommit)
    $oldCrit = Get-OldCriterion $oldAst 'pre-#287 wrapper'
    $oldCriterionBlock = New-CriterionBlock $oldCrit.text
    Assert-True ((Count-Occurrences $oldCrit.text 'tileCollisionIgnored') -ge 1) 'G2 pre-#287 criterion really reads tileCollisionIgnored'
    Assert-True ((Count-Occurrences $oldCrit.text $script:OldCriterionText) -eq 1) 'G2 pre-#287 criterion carries its own historical text'

    $totalNodes = 0
    foreach ($key in $script:EvidenceSpec.Keys) {
        $spec = $script:EvidenceSpec[$key]
        $path = Join-Path $EvidenceRoot $spec.Path
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { Stop-Harness ("evidence missing: {0} at {1}" -f $key, $path) }
        $sha = Get-Sha256Hex $path
        if ($sha -ne $spec.Sha.ToUpperInvariant()) {
            Stop-Harness ("evidence SHA mismatch: {0} expected {1} got {2}" -f $key, $spec.Sha, $sha)
        }
        $json = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
        $nodes = @($json.allLaserNodes)
        if ($nodes.Count -ne $spec.Nodes) {
            Stop-Harness ("evidence node count mismatch: {0} expected {1} got {2}" -f $key, $spec.Nodes, $nodes.Count)
        }
        $totalNodes += $nodes.Count
        $newFail = 0
        $newFirst = $null
        foreach ($n in $nodes) {
            $r = Invoke-CriterionOnNode $criterionBlock $n
            if ($r.Threw) {
                $newFail++
                if ($null -eq $newFirst) { $newFirst = $r.Message }
            }
        }
        $oldOk = 0
        $oldFirst = $null
        foreach ($n in $nodes) {
            $r = Invoke-CriterionOnNode $oldCriterionBlock $n
            if ($r.Threw -and ([string]$r.Message) -ceq $script:OldCriterionText) {
                $oldOk++
            } elseif ($null -eq $oldFirst) {
                $oldFirst = if ($r.Threw) { $r.Message } else { '<no throw>' }
            }
        }
        Assert-True ($newFail -eq 0) ("G2 new criterion passes all {0} nodes of {1}" -f $nodes.Count, $key) ("failures={0} first={1}" -f $newFail, $newFirst)
        Assert-True ($oldOk -eq $nodes.Count) ("G2 pre-#287 criterion rejects all {0} nodes of {1} with its own text" -f $nodes.Count, $key) ("rejected={0} first={1}" -f $oldOk, $oldFirst)
        $script:EvidenceRows[$key] = [ordered]@{
            path = $path; sha256 = $sha; nodes = $nodes.Count
            newCriterionFailures = $newFail; oldCriterionRejected = $oldOk
        }
    }
    Assert-True ($totalNodes -eq 448) 'G2 four evidence sets total 448 nodes' ("total=" + $totalNodes)

    # ---------------------------------------------------------- G2c 8 negative controls (68w definitions)
    $mutPath = Join-Path $EvidenceRoot $script:EvidenceSpec['282v_r2'].Path
    $mutDefs = @(
        @{ name = 'ignoreCalls0';         expect = 'exactly once with 1.25';                    apply = { param($n) $n[0].ignoreCalls = 0 } }
        @{ name = 'ignoreCalls2';         expect = 'exactly once with 1.25';                    apply = { param($n) $n[1].ignoreCalls = 2 } }
        @{ name = 'wrongArgument1';       expect = 'exactly once with 1.25';                    apply = { param($n) $n[2].ignoreWrongArgument = 1 } }
        @{ name = 'ignoreSeconds1_2';     expect = 'exactly once with 1.25';                    apply = { param($n) $n[3].ignoreSeconds = 1.2 } }
        @{ name = 'ignoreTickMinus1';     expect = 'exactly once with 1.25';                    apply = { param($n) $n[4].ignoreTick = -1 } }
        @{ name = 'liveRestoredFalse';    expect = 'never showed its tile collisions restored'; apply = { param($n) $i = 0; while ($n[$i].endedEarly) { $i++ }; $n[$i].tileCollisionRestored = $false; $n[$i].ignoreEndTick = -1 } }
        @{ name = 'restoreBeforeIgnore';  expect = 'not after the ignore call';                 apply = { param($n) $i = 0; while (-not $n[$i].tileCollisionRestored) { $i++ }; $n[$i].ignoreEndTick = $n[$i].ignoreTick } }
        @{ name = 'spawnFlagTrueIgnored'; expect = $null;                                       apply = { param($n) $n[5].tileCollisionIgnored = $true } }
    )
    foreach ($m in $mutDefs) {
        $json = Get-Content -LiteralPath $mutPath -Raw | ConvertFrom-Json
        $nodes = @($json.allLaserNodes)
        & $m.apply $nodes
        $fail = 0
        $firstMessage = $null
        foreach ($n in $nodes) {
            $r = Invoke-CriterionOnNode $criterionBlock $n
            if ($r.Threw) {
                $fail++
                if ($null -eq $firstMessage) { $firstMessage = $r.Message }
            }
        }
        if ($null -eq $m.expect) {
            $ok = ($fail -eq 0)
        } else {
            $ok = ($fail -ge 1 -and ([string]$firstMessage) -like ('*' + $m.expect + '*'))
        }
        $script:Mutants.Add([ordered]@{ name = $m.name; expect = $m.expect; failures = $fail; message = $firstMessage; ok = $ok })
        Assert-True $ok ("G2 negative control {0}" -f $m.name) ("failures={0} message={1}" -f $fail, $firstMessage)
    }

    # ---------------------------------------------------------- G3 historical texts
    Assert-True ((Count-Occurrences $wrapperStrings $script:TextCall) -eq 1) 'G3 call text occurs exactly once in the real wrapper'
    Assert-True ((Count-Occurrences $wrapperStrings $script:TextNotAfterPrefix) -eq 1) 'G3 restore-order text (with interpolation prefix) occurs exactly once in the real wrapper'
    Assert-True ((Count-Occurrences $wrapperStrings $script:TextOutlived) -eq 1) 'G3 outlived text occurs exactly once in the real wrapper'

    # ---------------------------------------------------------- G4 field publication
    $driverText = Get-Content -LiteralPath $script:DriverPath -Raw
    $publish = Get-DriverNodePublishSection $driverText
    $missingFields = @($critFields | Where-Object { $publish.fields -notcontains $_ })
    $uncoveredRequired = @($script:RequiredFields | Where-Object { $critFields -notcontains $_ })
    Assert-True ($missingFields.Count -eq 0) 'G4 every criterion field is published by the driver node-row section' ("missing=" + ($missingFields -join ','))
    Assert-True ($uncoveredRequired.Count -eq 0) 'G4 criterion covers the seven fields this ticket depends on' ("missing=" + ($uncoveredRequired -join ','))
    Assert-True ((Count-Occurrences $crit.text 'tileCollisionIgnored') -eq 0) 'G4 criterion never reads tileCollisionIgnored'
    Assert-True ($critFields.Count -ge $script:RequiredFields.Count) 'G4 criterion field set is complete' ("fields=" + ($critFields -join ','))

    # ---------------------------------------------------------- G5 accounting static checks
    $iEndedEarly = $driverText.IndexOf('node.endedEarly = endedEarly;', [StringComparison]::Ordinal)
    $iRestoreBlock = $driverText.IndexOf('if (node.ignoreCalls == 1 && node.tileCollisionRestored)', [StringComparison]::Ordinal)
    $iRamp = $driverText.IndexOf('if (rampCompleted) rampOk++;', [StringComparison]::Ordinal)
    Assert-True ($iEndedEarly -ge 0) 'G5 driver still classifies node.endedEarly before the restore split'
    Assert-True ($iRestoreBlock -gt $iEndedEarly) 'G5 restore split runs AFTER node.endedEarly is assigned (source offset)'
    $restoreSlice = if ($iRestoreBlock -ge 0 -and $iRamp -gt $iRestoreBlock) { $driverText.Substring($iRestoreBlock, $iRamp - $iRestoreBlock) } else { '' }
    Assert-True ((Count-Occurrences $restoreSlice 'restoreSeen++') -eq 1) 'G5 three-way split assigns restoreSeen once'
    Assert-True ((Count-Occurrences $restoreSlice 'restoreMissing++') -eq 1) 'G5 three-way split assigns restoreMissing once'
    Assert-True ((Count-Occurrences $restoreSlice 'restoreInvalid++') -eq 1) 'G5 three-way split assigns restoreInvalid once'
    Assert-True ((Count-Occurrences $restoreSlice 'tileCollisionRestored') -ge 1) 'G5 restore split reads tileCollisionRestored'
    Assert-True ((Count-Occurrences $restoreSlice '!node.endedEarly') -ge 1) 'G5 restoreInvalid branch is the outlived branch'
    Assert-True ((Count-Occurrences $restoreSlice 'tileCollisionIgnored') -eq 0) 'G5 restore split never reads the birth-instant snapshot'
    Assert-True ((Count-Occurrences $driverText 'node.tileCollisionIgnored &&') -eq 0) 'G5 no accounting condition is keyed on tileCollisionIgnored'
    Assert-True ($driverText -match 'MetalGearRatLaserCheck\(\s*restoreInvalid == 0') 'G5 restoreInvalid == 0 check exists'
    Assert-True ($driverText -match 'MetalGearRatLaserUnobserved\("objectExists",\s*"the moment tile collisions came back for a laser bullet that outlived its dwell"') 'G5 restoreInvalid > 0 raises an objectExists unobserved item (not uncovered)'
    Assert-True ((Count-Occurrences $driverText 'restoreSeen + " of "') -ge 1) 'G5 the new check reports the restoreSeen ledger count (not nodes.Count - invalid)'
    $iUncovered = $driverText.IndexOf('MetalGearRatLaserUncovered("the moment tile collisions came back for every laser bullet"', [StringComparison]::Ordinal)
    Assert-True ($iUncovered -ge 0) 'G5 the uncovered entry keeps its original name'
    $uncoveredSlice = if ($iUncovered -ge 0) { $driverText.Substring($iUncovered, [Math]::Min(600, $driverText.Length - $iUncovered)) } else { '' }
    Assert-True ((Count-Occurrences $uncoveredSlice 'restoreMissing') -ge 1) 'G5 uncovered is driven by the endedEarly ledger (restoreMissing)'
    Assert-True ((Count-Occurrences $uncoveredSlice 'restoreInvalid') -eq 0) 'G5 restoreInvalid never becomes uncovered'
    $badSpawnFlagLines = [System.Collections.Generic.List[string]]::new()
    $lineNo = 0
    foreach ($line in ($driverText -split '\r?\n')) {
        $lineNo++
        if ($line -notmatch 'tileCollisionIgnored') { continue }
        $trimmed = $line.Trim()
        $allowed = $trimmed.StartsWith('//') -or
            $line -match 'node\.tileCollisionIgnored = ' -or
            $line -match '"tileCollisionIgnored",\s*node\.tileCollisionIgnored' -or
            $trimmed -match 'public bool tileCollisionIgnored,'
        if (-not $allowed) { $badSpawnFlagLines.Add(('{0}: {1}' -f $lineNo, $trimmed)) }
    }
    Assert-True ($badSpawnFlagLines.Count -eq 0) 'G5 tileCollisionIgnored appears only as declaration, diagnostic assignment, publish or comment' ($badSpawnFlagLines -join ' | ')
    Assert-True ($driverText -match 'metalGearRatLaserTileRestoreSeen = -1') 'G5 run-level restore ledger is declared as -1 (not applicable)'
    $iLedgerReset = $driverText.IndexOf('metalGearRatLaserTileRestoreSeen = 0;', [StringComparison]::Ordinal)
    $iInvocationLoop = $driverText.IndexOf('for (int i = 0; i < kept.Count; i++)', [StringComparison]::Ordinal)
    Assert-True ($iLedgerReset -ge 0) 'G5 run-level restore ledger is zeroed for the authority run'
    Assert-True ($iLedgerReset -lt $iInvocationLoop) 'G5 ledger reset happens before the per-invocation loop (accumulation, not overwrite)'
    Assert-True ((Count-Occurrences $restoreSlice 'metalGearRatLaserTileRestoreSeen++') -eq 1) 'G5 ledger accumulates restoreSeen per node'
    Assert-True ((Count-Occurrences $restoreSlice 'metalGearRatLaserTileRestoreMissing++') -eq 1) 'G5 ledger accumulates restoreMissing per node'
    Assert-True ((Count-Occurrences $restoreSlice 'metalGearRatLaserTileRestoreInvalid++') -eq 1) 'G5 ledger accumulates restoreInvalid per node'
    Assert-True ($driverText -match '"tileRestoreSeen",\s*metalGearRatLaserTileRestoreSeen') 'G5 evidence publishes tileRestoreSeen'
    Assert-True ($driverText -match '"tileRestoreMissing",\s*metalGearRatLaserTileRestoreMissing') 'G5 evidence publishes tileRestoreMissing'
    Assert-True ($driverText -match '"tileRestoreInvalid",\s*metalGearRatLaserTileRestoreInvalid') 'G5 evidence publishes tileRestoreInvalid'
    Assert-True ($driverText -match 'observation-based accounting') 'G5 publish section explains the observation-based accounting'

    # ---------------------------------------------------------- G6 fast regression gates
    $g6Rows = [System.Collections.Generic.List[object]]::new()
    $testsDir = Join-Path $TestsRoot 'tests'
    foreach ($gate in $script:GateScripts) {
        $gatePath = Join-Path $testsDir $gate.file
        if (-not (Test-Path -LiteralPath $gatePath -PathType Leaf)) {
            $g6Rows.Add([ordered]@{ name = $gate.name; skipped = $true; reason = 'script missing'; exit = $null })
            Write-Host ("SKIP G6 {0}: script missing" -f $gate.name)
            continue
        }
        $result = Invoke-ChildGate $gatePath ('G6-' + $gate.name) 60000
        # A non-zero gate is only classified as a pre-existing baseline failure when the untouched main tree
        # runs the byte-identical gate script with the same exit. Otherwise it is this lane's failure.
        $control = $null
        $preExisting = $false
        if (-not $result.skipped -and $result.exit -ne 0) {
            $controlPath = Join-Path (Join-Path $EvidenceRoot 'tests') $gate.file
            $sameGate = (Test-Path -LiteralPath $controlPath -PathType Leaf) -and
                ((Get-Sha256Hex $controlPath) -eq (Get-Sha256Hex $gatePath))
            if ($sameGate) {
                $control = Invoke-ChildGate $controlPath ('G6-' + $gate.name + '-baseline') 60000
                $preExisting = (-not $control.skipped) -and ($control.exit -eq $result.exit)
            }
        }
        $row = [ordered]@{ name = $gate.name; script = $gatePath; skipped = $result.skipped; preExistingBaselineFailure = $preExisting }
        if ($null -ne $control) { $row['baselineControl'] = $control }
        foreach ($k in $result.Keys) { if ($k -ne 'skipped') { $row[$k] = $result[$k] } }
        $g6Rows.Add($row)
        if ($result.skipped) {
            Write-Host ("SKIP G6 {0}: {1}" -f $gate.name, $result.reason)
            continue
        }
        if ($preExisting) {
            Write-Host ("SKIP G6 {0}: pre-existing baseline failure; the untouched main tree returns the same exit {1}" -f $gate.name, $result.exit)
            continue
        }
        Assert-True ($result.exit -eq 0) ("G6 {0} gate exits 0" -f $gate.name) ("exit={0} timedOut={1} seconds={2}" -f $result.exit, $result.timedOut, $result.seconds)
        Assert-True ($result.seconds -le 60) ("G6 {0} gate finishes within 60s" -f $gate.name) ("seconds=" + $result.seconds)
    }
    $script:Gates['G6'] = $g6Rows

    # ---------------------------------------------------------- summary
    $script:ExitCode = if ($script:Failed -gt 0) { 1 } else { 0 }
} catch {
    $script:HarnessFailure = [string]$_.Exception.Message
    $script:ExitCode = 2
    Write-Host ("HARNESS FAILURE: {0}" -f $script:HarnessFailure)
} finally {
    $script:FinishedAt = Get-Date
    $status = if ($script:ExitCode -eq 0) { 'PASS' } elseif ($script:ExitCode -eq 1) { 'FAIL' } else { 'UNVERIFIED' }
    $uncovered = @(
        ('UNCOVERED(fixture-sha-drift) tests/MetalGearRatLaserInstance.cs ' + $script:FixtureShaBefore.ToLowerInvariant() +
            ' -> ' + [string]$driverSha + '; tests/fixtures/holdframes-tolerance/holdframes-baseline-20261023.json:18-19 pin left ' +
            'unmodified (old and new SHA both recorded here)'),
        'UNCOVERED(json-fallback-unimplemented) the JSON:128 fallback applies to endedEarly only; the other restore-not-observed fallbacks are not implemented',
        'UNCOVERED(offline-timing) the 1.25s ~= 75 tick window assumes EnemyBulletSpeedMultiplier=1 with no timeScale/hitstop; no assertion is relaxed for it',
        'UNCOVERED(needs-native-verify) tests-only cannot re-run native to verify the new accounting; historical evidence is pre-fixture-SHA collection; alias=no-native-revalidation',
        'UNCOVERED(no-native) this lane ran no native pass, so live sampling/restore timing is unconfirmed; native_status=wired_not_run'
    )
    $receipt = [ordered]@{
        schema = 1
        issue = 287
        lane = '287-a1'
        role = 'hephaestus'
        status = $status
        exitCode = $script:ExitCode
        harnessFailure = $script:HarnessFailure
        checksPassed = $script:Passed
        checksFailed = $script:Failed
        checks = @($script:Checks)
        cases = @($script:Cases)
        mutants = @($script:Mutants)
        evidence = $script:EvidenceRows
        gates = $script:Gates
        roots = [ordered]@{
            testsRoot = $absTests
            evidenceRoot = $absEvidence
            receiptRoot = $ReceiptRoot
            receiptDir = $script:ReceiptDir
        }
        hashes = [ordered]@{
            wrapper = $wrapperSha
            wrapperExpected = $script:ExpectedWrapperSha
            driver = $driverSha
            driverBefore = $script:FixtureShaBefore
            record = $recordSha
            oldWrapperCommit = $script:OldWrapperCommit
            oldWrapperMaterialized = if (Test-Path -LiteralPath $oldWrapperPath -PathType Leaf) { Get-Sha256Hex $oldWrapperPath } else { $null }
            criterion = if ($null -ne $crit) { Get-TextSha256 $crit.text } else { $null }
            oldCriterion = if ($null -ne $oldCrit) { Get-TextSha256 $oldCrit.text } else { $null }
            self = Get-Sha256Hex $PSCommandPath
            brief = $script:BriefSha
            planReview = $script:PlanReviewSha
        }
        criterion = if ($null -ne $crit) { [ordered]@{
                syntax = 'extracted from the real wrapper with Parser.ParseFile (ignoreCalls If + tileCollisionRestored If/elseif)'
                callCondition = $crit.callCondition
                restoreCondition = $crit.restoreCondition
                fields = $critFields
            } } else { $null }
        git = [ordered]@{ tests = $treeTests; evidence = $treeEvidence }
        native = 'wired_not_run'
        nativeNote = 'this lane native results are empty (wired_not_run); historical native evidence is used for criterion replay only, with the pre-fixture SHA recorded'
        uncovered = $uncovered
        env = [ordered]@{ pwshVersion = $PSVersionTable.PSVersion.ToString(); platform = [string]$PSVersionTable.Platform; user = [string]$env:USERNAME }
        startedAt = $script:StartedAt.ToString('o')
        completedAt = $script:FinishedAt.ToString('o')
        durationSeconds = [math]::Round(($script:FinishedAt - $script:StartedAt).TotalSeconds, 2)
    }
    $receiptPath = Join-Path $script:ReceiptDir 'receipt.json'
    [IO.File]::WriteAllText($receiptPath, ($receipt | ConvertTo-Json -Depth 10), [Text.UTF8Encoding]::new($false))
    Write-Host ("OFFLINE-287 status={0} checksPassed={1} checksFailed={2} exit={3}" -f $status, $script:Passed, $script:Failed, $script:ExitCode)
    Write-Host ("OFFLINE-287 receipt={0}" -f $receiptPath)
}
exit $script:ExitCode
