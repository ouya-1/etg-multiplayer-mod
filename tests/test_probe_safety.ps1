param([switch]$SkipMutations)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\probe-safety-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
$checks = 0; $failures = 0
$lines = [Collections.Generic.List[string]]::new()
function Check([bool]$Condition, [string]$Name) {
    $script:checks++
    if (-not $Condition) { $script:failures++; $script:lines.Add("FAIL $Name") }
    else { $script:lines.Add("PASS $Name") }
}
$runner = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'run_real_play_probe.ps1'))
Check (-not ($runner -match 'Move-Item -LiteralPath \$file.FullName|Copy-Item -LiteralPath \$copy -Destination \$s.Path')) 'runner never repairs or removes formal saves'
Check (-not ($runner -match '\.Kill\(')) 'runner has no unverified direct process kills'
Check ($runner.Contains('Get-ProbeSaveAudit') -and $runner.Contains('save-after-audit.json')) 'runner persists read-only formal save audit'
Check ($runner.Contains('Invoke-ProbeRunSafetyFinalization') -and $runner.Contains('Complete-ProbeOwnedProcess')) 'runner routes finalization and diagnostics through exception-isolated cleanup'
Check ($runner.Contains('capture-launch.json') -and $runner.Contains('CaptureStart=')) 'capture launch identity is retained'
$available = $true
foreach ($name in @('Get-ProbeSaveAudit', 'Test-ProbeOwnedProcessIdentity', 'Stop-ProbeOwnedProcess')) {
    $found = $null -ne (Get-Command $name -ErrorAction SilentlyContinue)
    Check $found "$name exists"
    $available = $available -and $found
}
if ($available) {
    $formal = Join-Path $run 'formal-fixture'
    $null = New-Item -ItemType Directory -Path $formal
    [IO.File]::WriteAllText((Join-Path $formal 'SlotA.save'), 'original-save')
    [IO.File]::WriteAllText((Join-Path $formal 'SlotA.options'), 'original-options')
    [IO.File]::WriteAllText((Join-Path $formal 'unrelated.txt'), 'unrelated')
    $before = @(Get-ProbeSaveSnapshot -Directory $formal)
    $audit = Get-ProbeSaveAudit -Directory $formal -Before $before
    Check ($audit.failures.Count -eq 0 -and $audit.files.Count -eq 3) 'unchanged entire formal directory and hashes pass'
    [IO.File]::WriteAllText((Join-Path $formal 'SlotA.save'), 'changed-save')
    Remove-Item -LiteralPath (Join-Path $formal 'SlotA.options')
    [IO.File]::WriteAllText((Join-Path $formal 'SlotB.save'), 'new-save')
    $atAudit = @(Get-ChildItem -LiteralPath $formal -File | Get-FileHash | Sort-Object Path)
    $audit = Get-ProbeSaveAudit -Directory $formal -Before $before
    Check ($audit.failures -contains 'FORMAL_SAVE_CHANGED') 'changed content fails'
    Check ($audit.failures -contains 'FORMAL_SAVE_MISSING') 'missing file fails'
    Check ($audit.failures -contains 'SAVE_FILE_SET_CHANGED') 'additional file fails'
    Check ($audit.changed.Count -eq 1 -and $audit.missing.Count -eq 1 -and $audit.added.Count -eq 1) 'audit names every distinct discrepancy'
    $afterAudit = @(Get-ChildItem -LiteralPath $formal -File | Get-FileHash | Sort-Object Path)
    Check (($atAudit | ConvertTo-Json -Compress) -ceq ($afterAudit | ConvertTo-Json -Compress)) 'audit leaves changed and added files untouched'
    Check (-not (Test-Path -LiteralPath (Join-Path $formal 'SlotA.options'))) 'audit does not recreate missing formal file'
    $empty = Join-Path $run 'empty-formal-fixture'
    $null = New-Item -ItemType Directory -Path $empty
    $audit = Get-ProbeSaveAudit -Directory $empty -Before @(Get-ProbeSaveSnapshot -Directory $empty)
    Check ($audit.failures.Count -eq 0 -and $audit.files.Count -eq 0) 'empty baseline and empty directory are not fabricated files'
    $audit = Get-ProbeSaveAudit -Directory (Join-Path $run 'absent-formal-fixture') -Before $before
    Check ($audit.failures -contains 'FORMAL_SAVE_AUDIT_FAILED') 'unreadable or missing directory fails explicitly'
    foreach ($relative in @('Active0.game','Active0.game.1','Active0_backup.game','SlotA.save.bak','migration.dat','backups/SlotA.save','metadata/hidden-state')) {
        foreach ($operation in @('added','changed','missing')) {
            $directory = Join-Path $run ('formal-nonslot-' + ([guid]::NewGuid().ToString('N')))
            $null = New-Item -ItemType Directory -Path $directory
            [IO.File]::WriteAllText((Join-Path $directory 'SlotA.save'), 'anchor')
            $candidate = Join-Path $directory $relative
            $null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $candidate)
            if ($operation -ne 'added') { [IO.File]::WriteAllText($candidate, 'before') }
            $baseline = @(Get-ProbeSaveSnapshot -Directory $directory)
            if ($operation -eq 'missing') { Remove-Item -LiteralPath $candidate }
            else { [IO.File]::WriteAllText($candidate, 'after') }
            $audit = Get-ProbeSaveAudit -Directory $directory -Before $baseline
            $expected = @{ added='SAVE_FILE_SET_CHANGED'; changed='FORMAL_SAVE_CHANGED'; missing='FORMAL_SAVE_MISSING' }[$operation]
            Check ($audit.failures -contains $expected -and $audit.$operation.Count -eq 1 -and $audit.$operation[0] -eq $candidate) "formal tree includes $operation $relative"
        }
    }
    $linkTarget = Join-Path $run 'link-target-fixture'
    $linkRoot = Join-Path $run 'link-root-fixture'
    $null = New-Item -ItemType Directory -Path $linkTarget,$linkRoot
    [IO.File]::WriteAllText((Join-Path $linkTarget 'Active0.game'), 'must-not-follow')
    $linkBaseline = @(Get-ProbeSaveSnapshot -Directory $linkRoot)
    $null = New-Item -ItemType Junction -Path (Join-Path $linkRoot 'external') -Value $linkTarget
    $audit = Get-ProbeSaveAudit -Directory $linkRoot -Before $linkBaseline
    Check ($audit.failures -contains 'FORMAL_SAVE_AUDIT_FAILED') 'formal tree reparse point fails closed'
    $audit = Get-ProbeSaveAudit -Directory (Join-Path $linkRoot 'external') -Before @()
    Check ($audit.failures -contains 'FORMAL_SAVE_AUDIT_FAILED') 'formal root reparse point fails closed'
    $start = [datetime]'2026-10-02T10:00:00+08:00'
    $identity = @{ ProcessId=42; StartedAt=$start; Executable='G:\fixture\EtG.exe';
        CurrentProcessId=42; CurrentStartedAt=$start; CurrentExecutable='G:\fixture\EtG.exe' }
    Check (Test-ProbeOwnedProcessIdentity @identity) 'matching current identity accepted'
    foreach ($field in @('CurrentProcessId','CurrentStartedAt','CurrentExecutable')) {
        $test = $identity.Clone()
        $test[$field] = switch ($field) {
            'CurrentProcessId' { 43 }
            'CurrentStartedAt' { $start.AddTicks(1) }
            'CurrentExecutable' { 'G:\foreign\EtG.exe' }
        }
        Check (-not (Test-ProbeOwnedProcessIdentity @test)) "identity rejects changed $field"
    }
    $test = $identity.Clone(); $test.CurrentExecutable = $test.CurrentExecutable.ToUpperInvariant()
    Check (Test-ProbeOwnedProcessIdentity @test) 'Windows path casing accepted without weakening path identity'
    $test = $identity.Clone(); $test.CurrentExecutable = ''
    Check (-not (Test-ProbeOwnedProcessIdentity @test)) 'unknown executable fails closed'
    $test = $identity.Clone(); $test.CurrentStartedAt = [datetime]::MinValue
    Check (-not (Test-ProbeOwnedProcessIdentity @test)) 'unknown creation time fails closed'
    function New-FakeProcess([int]$ProcessId, [datetime]$At, [string]$Path) {
        $p = [pscustomobject]@{ Id=$ProcessId; StartTime=$At; Path=$Path; Handle=[intptr]1; HasExited=$false;
            Kills=0; Disposals=0; WaitResult=$true; ThrowOnHandle=$false }
        $p | Add-Member ScriptMethod Refresh { }
        $p | Add-Member ScriptMethod Kill { $this.Kills++; $this.HasExited=$true }
        $p | Add-Member ScriptMethod WaitForExit { param($ms) return $this.WaitResult }
        $p | Add-Member ScriptMethod Dispose { $this.Disposals++ }
        return $p
    }
    function Get-Process { param([int]$Id, $ErrorAction) return $script:fakeCurrent }
    foreach ($scenario in @('matched','reused-id','different-id','different-exe','missing','already-exited','wait-timeout','inaccessible-handle','zero-handle','wrong-handle-type')) {
        $original = New-FakeProcess 42 $start 'G:\fixture\EtG.exe'
        $script:fakeCurrent = New-FakeProcess 42 $start 'G:\fixture\EtG.exe'
        $expected = ''
        switch ($scenario) {
            'reused-id' { $script:fakeCurrent.StartTime=$start.AddSeconds(1); $expected='PROCESS_OWNERSHIP_CHANGED' }
            'different-id' { $script:fakeCurrent.Id=43; $expected='PROCESS_OWNERSHIP_CHANGED' }
            'different-exe' { $script:fakeCurrent.Path='G:\foreign\EtG.exe'; $expected='PROCESS_OWNERSHIP_CHANGED' }
            'missing' { $script:fakeCurrent=$null; $expected='PROCESS_OWNERSHIP_UNVERIFIED' }
            'already-exited' { $original.HasExited=$true }
            'wait-timeout' { $script:fakeCurrent.WaitResult=$false; $expected='OWNED_EXIT_FAILED' }
            'inaccessible-handle' {
                $script:fakeCurrent.PSObject.Properties.Remove('Handle')
                $script:fakeCurrent | Add-Member ScriptProperty Handle { throw 'access denied fixture' }
                # PowerShell converts a throwing ScriptProperty getter to null.
                $expected='PROCESS_OWNERSHIP_UNVERIFIED'
            }
            'zero-handle' { $script:fakeCurrent.Handle=[intptr]::Zero; $expected='PROCESS_OWNERSHIP_UNVERIFIED' }
            'wrong-handle-type' { $script:fakeCurrent.Handle=1; $expected='PROCESS_OWNERSHIP_UNVERIFIED' }
        }
        $result = Stop-ProbeOwnedProcess -Process $original -StartedAt $start -Executable 'G:\fixture\EtG.exe'
        Check ($result -ceq $expected) "cleanup result $scenario"
        $kills = if ($null -eq $script:fakeCurrent) { 0 } else { $script:fakeCurrent.Kills }
        $expectedKills = if ($scenario -in @('matched','wait-timeout')) { 1 } else { 0 }
        Check ($kills -eq $expectedKills -and $original.Kills -eq 0) "cleanup only kills freshly verified object $scenario"
    }
    Remove-Item Function:Get-Process
}
$mutationCount = 0
$baselineChecks = $checks
if (-not $SkipMutations -and $failures -eq 0) {
    $rules = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ProbeRunRules.ps1'))
    $mutations = @(
        @('ignore-start', '$CurrentStartedAt.ToUniversalTime() -eq $StartedAt.ToUniversalTime()', '$true'),
        @('ignore-id', '$CurrentProcessId -eq $ProcessId', '$true'),
        @('ignore-path', '[string]::Equals($Executable, $CurrentExecutable, [StringComparison]::OrdinalIgnoreCase)', '$true'),
        @('ignore-handle', '$heldHandle -isnot [intptr] -or $heldHandle -eq [intptr]::Zero', '$false'),
        @('kill-original', '$current.Kill()', '$Process.Kill()'),
        @('kill-before-identity', 'if (-not (Test-ProbeOwnedProcessIdentity', '$current.Kill(); if (-not (Test-ProbeOwnedProcessIdentity'),
        @('ignore-wait', '-not $current.WaitForExit($WaitMilliseconds)', '$false'),
        @('ignore-subdirectories', '$pending.Enqueue($child.FullName)', "if (-not `$child.PSIsContainer) { `$pending.Enqueue(`$child.FullName) }"),
        @('ignore-nonslot-files', '$pending.Enqueue($child.FullName)', "if (`$child.PSIsContainer -or `$child.Name -like 'Slot*') { `$pending.Enqueue(`$child.FullName) }"),
        @('ignore-missing', "if (`$missing.Count) { `$issues.Add('FORMAL_SAVE_MISSING') }", ''),
        @('ignore-changed', "if (`$changed.Count) { `$issues.Add('FORMAL_SAVE_CHANGED') }", ''),
        @('ignore-added', "if (`$added.Count) { `$issues.Add('SAVE_FILE_SET_CHANGED') }", ''),
        @('destructive-repair', '$changed.Add($entry.Path)', '$changed.Add($entry.Path); [IO.File]::WriteAllText($entry.Path, "unsafe-repair")')
    )
    foreach ($mutation in $mutations) {
        $name=$mutation[0]; $old=$mutation[1]; $new=$mutation[2]
        if (([regex]::Matches($rules, [regex]::Escape($old))).Count -ne 1) { throw "Mutation target not unique: $name" }
        $folder=Join-Path $run ("mutants\$name\tests")
        $null=New-Item -ItemType Directory -Path $folder
        [IO.File]::WriteAllText((Join-Path $folder 'ProbeRunRules.ps1'), $rules.Replace($old,$new))
        Copy-Item -LiteralPath $PSCommandPath,(Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Destination $folder
        $log=Join-Path (Split-Path -Parent $folder) 'mutation.log'
        & (Get-Process -Id $PID).Path -NoLogo -NoProfile -NonInteractive -File (Join-Path $folder 'test_probe_safety.ps1') -SkipMutations *> $log
        $exitCode=$LASTEXITCODE
        $result=[IO.File]::ReadAllText($log)
        Check ($exitCode -eq 1 -and $result -match "PROBE_SAFETY checks=$baselineChecks failures=[1-9][0-9]* mutations=0 launched=False") "mutation rejected at terminal checks: $name"
        $mutationCount++
    }
}
$lines.Add("PROBE_SAFETY checks=$checks failures=$failures mutations=$mutationCount launched=False formalSaveFixtureOnly=True")
$lines | Set-Content -LiteralPath (Join-Path $run 'result.log') -Encoding utf8
@('ProbeRunRules.ps1','run_real_play_probe.ps1','test_probe_safety.ps1') | ForEach-Object {
    Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $_)
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
[pscustomobject]@{checks=$checks; failures=$failures; mutations=$mutationCount; launched=$false; formalSaveFixtureOnly=$true} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
$lines | Write-Output
Write-Output "EVIDENCE $run"
if ($failures) { exit 1 }
