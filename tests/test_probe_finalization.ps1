param([switch]$SkipMutations)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/probe-finalization-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
$checks = 0; $failures = 0; $mutations = 0
$lines = [Collections.Generic.List[string]]::new()
function Check([bool]$Value, [string]$Name) {
    $script:checks++
    if ($Value) { $script:lines.Add('PASS ' + $Name) }
    else { $script:failures++; $script:lines.Add('FAIL ' + $Name) }
}
function New-FakeProcess([int]$Identity, [string]$Executable) {
    $p = [pscustomobject]@{ Id=$Identity; StartTime=[datetime]'2026-10-02T11:00:00+08:00'; Path=$Executable;
        Handle=[intptr]1; HasExited=$false; Kills=0; Waits=0; Disposals=0; ThrowWait=$false; ThrowDispose=$false }
    $p | Add-Member ScriptMethod Refresh { }
    $p | Add-Member ScriptMethod WaitForExit {
        param($ms)
        $this.Waits++
        if ($this.ThrowWait) { throw 'injected wait failure' }
        return $this.HasExited
    }
    $p | Add-Member ScriptMethod Kill { $this.Kills++; $this.HasExited=$true }
    $p | Add-Member ScriptMethod Dispose {
        $this.Disposals++
        if ($this.ThrowDispose) { throw 'injected dispose failure' }
    }
    return $p
}
function New-FakeMutex {
    $m = [pscustomobject]@{ Releases=0; Disposals=0; ThrowRelease=$false; ThrowDispose=$false }
    $m | Add-Member ScriptMethod ReleaseMutex { $this.Releases++; if ($this.ThrowRelease) { throw 'injected release failure' } }
    $m | Add-Member ScriptMethod Dispose { $this.Disposals++; if ($this.ThrowDispose) { throw 'injected mutex dispose failure' } }
    return $m
}
$runner = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'run_real_play_probe.ps1'))
function Test-GameLaunchRegistration([string]$Source) {
    $parseErrors = $null
    $syntax = [Management.Automation.Language.Parser]::ParseInput($Source, [ref]$null, [ref]$parseErrors)
    if ($parseErrors.Count) { return $false }
    $launches = @($syntax.FindAll({
        param($node)
        $node -is [Management.Automation.Language.AssignmentStatementAst] -and
            $node.Left.Extent.Text -ceq '$process' -and
            $node.Right.Extent.Text.StartsWith('Start-Process -FilePath $exe ')
    }, $true))
    if ($launches.Count -ne 2) { return $false }
    foreach ($launch in $launches) {
        $statements = @($launch.Parent.Statements)
        $at = [Array]::IndexOf($statements, $launch)
        if ($at -lt 0 -or $at + 4 -ge $statements.Count) { return $false }
        $owner = $statements[$at + 1]
        $registration = $statements[$at + 2]
        if ($owner -isnot [Management.Automation.Language.AssignmentStatementAst] -or
            $owner.Left.Extent.Text -cne '$owner' -or -not $owner.Right.Extent.Text.Contains('Start=$null; Pid=0;') -or
            $registration -isnot [Management.Automation.Language.AssignmentStatementAst] -or
            $registration.Left.Extent.Text -cnotin @('$owners','$script:owners') -or
            $registration.Operator -ne [Management.Automation.Language.TokenKind]::PlusEquals -or
            $registration.Right.Extent.Text -cne '$owner' -or
            $statements[$at + 3].Extent.Text -cne '$owner.Pid = $process.Id' -or
            $statements[$at + 4].Extent.Text -cne '$owner.Start = $process.StartTime') {
            return $false
        }
    }
    return $true
}
Check ($runner.Contains('Invoke-ProbeRunSafetyFinalization -Owners $owners')) 'runner uses tested finalization orchestration'
Check (Test-GameLaunchRegistration $runner) 'both game launches register ownership before metadata getters'
Check (-not (Test-GameLaunchRegistration ($runner.Replace('$owners += $owner', '# omitted initial ownership')))) 'omitted initial ownership is rejected'
Check (-not (Test-GameLaunchRegistration ($runner.Replace('$script:owners += $owner', '# omitted restart ownership')))) 'omitted restart ownership is rejected'
Check ($runner.Contains('$diagnostic = $null; $diagnosticStart = $null') -and
    $runner -match '(?s)finally\s*\{\s*if \(\$null -ne \$diagnostic\)\s*\{\s*\$cleanup = Complete-ProbeOwnedProcess') 'diagnostic cleanup runs in finally, including wait and metadata errors'
Check ($runner.Contains('process-finalization.json') -and $runner.Contains('formal-files-after.json')) 'runner persists finalization and formal-file evidence'
function Get-Process { param([int]$Id, $ErrorAction) return $script:current[$Id] }
foreach ($scenario in @('normal','capture-wait','capture-metadata','capture-property','capture-start-string','game-metadata','game-dispose','guard-dispose',
    'fault-audit','save-audit','file-audit','mutex-release','mutex-dispose','game-missing','many-failures')) {
    $script:current = @{}
    $owners = @()
    for ($i=0; $i -lt 2; $i++) {
        $game = New-FakeProcess (10+$i) 'G:\fixture\EtG.exe'
        $capture = New-FakeProcess (20+$i) 'G:\fixture\Capture.exe'
        $script:current[$game.Id] = New-FakeProcess $game.Id $game.Path
        $script:current[$capture.Id] = New-FakeProcess $capture.Id $capture.Path
        $owners += [pscustomobject]@{ Role=@('A','B')[$i]; Process=$game; Start=$game.StartTime;
            Capture=$capture; CaptureStart=$capture.StartTime; CapturePath=$capture.Path }
    }
    $mutex = New-FakeMutex
    $visits = [Collections.Generic.List[string]]::new()
    $expected = ''
    switch ($scenario) {
        'capture-wait' { $owners[0].Capture.ThrowWait=$true; $expected='CAPTURE_GRACE_WAIT_FAILED' }
        'capture-metadata' { $owners[0].CaptureStart=$null; $expected='CAPTURE_PROCESS_OWNERSHIP_UNVERIFIED' }
        'capture-property' {
            $owners[0].PSObject.Properties.Remove('CaptureStart')
            $owners[0] | Add-Member ScriptProperty CaptureStart { throw 'injected creation time failure' }
            $expected='CAPTURE_PROCESS_OWNERSHIP_UNVERIFIED'
        }
        'capture-start-string' { $owners[0].CaptureStart=$owners[0].CaptureStart.ToString('o'); $expected='CAPTURE_PROCESS_OWNERSHIP_UNVERIFIED' }
        'game-metadata' { $owners[0].Start=$null; $expected='GAME_PROCESS_OWNERSHIP_UNVERIFIED' }
        'game-dispose' { $owners[0].Process.ThrowDispose=$true; $expected='GAME_DISPOSE_FAILED' }
        'guard-dispose' { $script:current[10].ThrowDispose=$true; $expected='GAME_FINALIZATION_FAILED' }
        'fault-audit' { $expected='FAULT_AUDIT_FAILED' }
        'save-audit' { $expected='SAVE_AUDIT_FAILED' }
        'file-audit' { $expected='FORMAL_FILE_AUDIT_FAILED' }
        'mutex-release' { $mutex.ThrowRelease=$true; $expected='MUTEX_RELEASE_FAILED' }
        'mutex-dispose' { $mutex.ThrowDispose=$true; $expected='MUTEX_DISPOSE_FAILED' }
        'game-missing' { $owners[0].Process=$null; $expected='GAME_FINALIZATION_FAILED' }
        'many-failures' {
            $owners[0].Start=$null; $owners[0].Capture.ThrowWait=$true; $owners[0].CaptureStart=$null
            $owners[0].Capture.ThrowDispose=$true; $mutex.ThrowRelease=$true; $mutex.ThrowDispose=$true
            $expected='SAVE_AUDIT_FAILED'
        }
    }
    try {
        $result = Invoke-ProbeRunSafetyFinalization -Owners $owners -Executable 'G:\fixture\EtG.exe' -Mutex $mutex -Locked $true -FaultAudit {
        $visits.Add('fault')
        if ($scenario -eq 'fault-audit') { throw 'injected fault audit failure' }
    } -SaveAudit {
        $visits.Add('save')
        if ($scenario -in @('save-audit','many-failures')) { throw 'injected save audit failure' }
    } -FileAudit {
        $visits.Add('file')
        if ($scenario -eq 'file-audit') { throw 'injected formal file audit failure' }
        }
    } catch { $result = [pscustomobject]@{ failures=@('UNHANDLED: ' + $_.Exception.Message) } }
    $text = $result.failures -join '|'
    Check (($visits -join ',') -ceq 'fault,save,file') "every audit executes despite $scenario"
    Check ($mutex.Releases -eq 1 -and $mutex.Disposals -eq 1) "mutex release and disposal both attempted despite $scenario"
    Check ($script:current[11].Kills -eq 1 -and $script:current[21].Kills -eq 1) "later game and capture still cleaned despite $scenario"
    Check ($owners[1].Process.Kills -eq 0 -and $owners[1].Capture.Kills -eq 0 -and
        $owners[1].Process.Disposals -eq 1 -and $owners[1].Capture.Disposals -eq 1) "only reverified handles killed and originals disposed $scenario"
    if ($expected) { Check ($text.Contains($expected)) "explicit failure retained $scenario" }
    else { Check ($result.failures.Count -eq 0) 'clean finalization is not fabricated failure' }
    if ($scenario -in @('capture-metadata','capture-property','capture-start-string','many-failures')) {
        Check ($script:current[20].Kills -eq 0 -and $owners[0].Capture.Disposals -eq 1) "unknown capture identity never killed $scenario"
    }
    if ($scenario -in @('game-metadata','many-failures')) { Check ($script:current[10].Kills -eq 0) "unknown game identity never killed $scenario" }
    if ($scenario -eq 'capture-wait') { Check ($script:current[20].Kills -eq 1) 'failed grace wait still reaches independent ownership guard' }
    if ($scenario -eq 'many-failures') {
        Check ($text.Contains('GAME_PROCESS_OWNERSHIP_UNVERIFIED') -and $text.Contains('CAPTURE_PROCESS_OWNERSHIP_UNVERIFIED') -and
            $text.Contains('CAPTURE_GRACE_WAIT_FAILED') -and $text.Contains('CAPTURE_DISPOSE_FAILED') -and
            $text.Contains('MUTEX_RELEASE_FAILED') -and $text.Contains('MUTEX_DISPOSE_FAILED')) 'simultaneous failures accumulate without suppression'
    }
}
foreach ($scenario in @('normal','null-start','wait-throws','wait-and-dispose-throw','foreign-identity')) {
    $original = New-FakeProcess 30 'G:\fixture\Diagnostic.exe'
    $script:current = @{ 30=(New-FakeProcess 30 'G:\fixture\Diagnostic.exe') }
    $at = $original.StartTime
    if ($scenario -eq 'null-start') { $at=$null }
    if ($scenario -like 'wait*') { $original.ThrowWait=$true }
    if ($scenario -eq 'wait-and-dispose-throw') { $original.ThrowDispose=$true }
    if ($scenario -eq 'foreign-identity') { $script:current[30].StartTime=$at.AddTicks(1) }
    try {
        $result = Complete-ProbeOwnedProcess -Process $original -StartedAt $at -Executable $original.Path -Kind DIAGNOSTIC -GraceWaitMilliseconds 5000
    } catch { $result = [pscustomobject]@{ failures=@('UNHANDLED: ' + $_.Exception.Message) } }
    $kills = if ($scenario -in @('null-start','foreign-identity')) { 0 } else { 1 }
    Check ($script:current[30].Kills -eq $kills -and $original.Kills -eq 0) "diagnostic ownership and independent cleanup $scenario"
    Check ($original.Disposals -eq 1) "diagnostic object disposed on every outcome $scenario"
    Check (($scenario -eq 'normal' -and $result.failures.Count -eq 0) -or
        ($scenario -ne 'normal' -and $result.failures.Count -gt 0)) "diagnostic failure remains explicit $scenario"
}
$mutex = New-FakeMutex
$visits = [Collections.Generic.List[string]]::new()
$result = Invoke-ProbeRunSafetyFinalization -Owners @() -Executable 'G:\fixture\EtG.exe' -Mutex $mutex -Locked $false -FaultAudit {
    $visits.Add('fault'); 'TEST_FAULT'
} -SaveAudit { $visits.Add('save'); 'TEST_SAVE' } -FileAudit { $visits.Add('file'); 'TEST_FILE' }
Check ($mutex.Releases -eq 0 -and $mutex.Disposals -eq 1) 'unacquired mutex is disposed but never released'
Check (($result.failures -join ',') -ceq 'TEST_FAULT,TEST_SAVE,TEST_FILE') 'audits return semantic failures without throwing'
Remove-Item Function:Get-Process
$baselineChecks = $checks
if (-not $SkipMutations -and $failures -eq 0) {
    $rules = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ProbeRunRules.ps1'))
    $cases = @(
        @('typed-null-start', 'param([object]$Process, [object]$StartedAt, [string]$Executable,', 'param([object]$Process, [datetime]$StartedAt, [string]$Executable,'),
        @('unknown-identity-authorized', 'if ($identityKnown) {', 'if ($true) {'),
        @('wait-aborts-cleanup', "catch { `$issues.Add(`$Kind + '_GRACE_WAIT_FAILED') }", "catch { `$issues.Add(`$Kind + '_GRACE_WAIT_FAILED'); return [pscustomobject]@{ failures=@(`$issues); disposed=`$false } }"),
        @('dispose-omitted', '$Process.Dispose(); $disposed = $true', '$disposed = $true'),
        @('drop-semantic-audit-failure', 'if ($issue) { $issues.Add([string]$issue) }', 'if ($false) { $issues.Add([string]$issue) }'),
        @('skip-save-audit', "@{ Name='SAVE'; Action=`$SaveAudit }", "@{ Name='SAVE'; Action={ } }"),
        @('skip-file-audit', "@{ Name='FORMAL_FILE'; Action=`$FileAudit }", "@{ Name='FORMAL_FILE'; Action={ } }"),
        @('drop-audit-error', "catch { `$issues.Add(`$step.Name + '_AUDIT_FAILED: ' + `$_.Exception.Message) }", 'catch { }'),
        @('mutex-release-aborts-dispose', "catch { `$issues.Add('MUTEX_RELEASE_FAILED') }", "catch { throw 'injected unsafe abort' }"),
        @('release-unacquired-mutex', 'if ($Locked) {', 'if ($true) {'),
        @('skip-mutex-dispose', 'try { $Mutex.Dispose() }', 'try { }')
    )
    foreach ($case in $cases) {
        $name=$case[0]; $old=$case[1]; $new=$case[2]
        if (([regex]::Matches($rules, [regex]::Escape($old))).Count -ne 1) { throw "Mutation target not unique: $name" }
        $folder=Join-Path $run "mutants/$name/tests"
        $null=New-Item -ItemType Directory -Path $folder
        [IO.File]::WriteAllText((Join-Path $folder 'ProbeRunRules.ps1'), $rules.Replace($old,$new))
        Copy-Item -LiteralPath $PSCommandPath,(Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Destination $folder
        $log=Join-Path (Split-Path -Parent $folder) 'mutation.log'
        & (Get-Process -Id $PID).Path -NoLogo -NoProfile -NonInteractive -File (Join-Path $folder 'test_probe_finalization.ps1') -SkipMutations *> $log
        $exitCode=$LASTEXITCODE
        $output=[IO.File]::ReadAllText($log)
        Check ($exitCode -eq 1 -and $output -match "PROBE_FINALIZATION checks=$baselineChecks failures=[1-9][0-9]* mutations=0 launched=False") "mutation rejected after all scenarios: $name"
        $mutations++
    }
}
$lines.Add("PROBE_FINALIZATION checks=$checks failures=$failures mutations=$mutations launched=False formalSaveFixtureOnly=True")
$lines | Set-Content -LiteralPath (Join-Path $run 'result.log') -Encoding utf8
@('ProbeRunRules.ps1','run_real_play_probe.ps1','test_probe_finalization.ps1') | ForEach-Object {
    Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $_)
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
[pscustomobject]@{ checks=$checks; failures=$failures; mutations=$mutations; launched=$false; formalSaveFixtureOnly=$true } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
$lines | Write-Output
Write-Output "EVIDENCE $run"
if ($failures) { exit 1 }
