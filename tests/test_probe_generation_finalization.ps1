param([switch]$SkipMutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path $PSScriptRoot -Parent
$root = Join-Path $project ('build/generation-finalization-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $root
$runner = Join-Path $PSScriptRoot 'run_generation_probe.ps1'
$rules = Join-Path $PSScriptRoot 'ProbeRunRules.ps1'
. $rules
$auditImplementation = (Get-Command Get-ProbeSaveAudit).ScriptBlock
$tokens = $null; $parseErrors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count) { throw 'Generation runner parse failed' }
$outer = @($ast.EndBlock.Statements | Where-Object {
    $_ -is [Management.Automation.Language.TryStatementAst] -and $null -ne $_.Finally
})
if ($outer.Count -ne 1) { throw 'Unique generation finally missing' }
$text = $outer[0].Finally.Extent.Text
$code = [scriptblock]::Create($text.Substring(1, $text.Length - 2))
$script:checks = 0; $script:failures = 0
$lines = [Collections.Generic.List[string]]::new()
function Check([bool]$Value, [string]$Name) {
    $script:checks++
    $lines.Add($(if ($Value) { 'PASS ' } else { 'FAIL ' }) + $Name)
    if (-not $Value) { $script:failures++ }
}
$cases = @('already-exited','owned-live','process-refresh','process-has-exited','process-state-null',
    'process-state-string','current-has-exited','current-state-string','process-dispose',
    'current-dispose','unknown-start','wrong-pid','wrong-start','wrong-path','get-process',
    'kill','wait-throws','wait-timeout','save-audit','changed-analytics','changed-analytics-and-refresh',
    'mutex-release','mutex-dispose','receipt-convert','receipt-write','primary-and-refresh')
foreach ($name in $cases) {
    $observed = & {
        param($Code, $Name, $Evidence, $AuditImplementation)
        $run = Join-Path $Evidence $Name
        $formalSave = Join-Path $run 'formal-fixture'
        $null = New-Item -ItemType Directory -Path (Join-Path $formalSave 'Unity/Analytics')
        [IO.File]::WriteAllText((Join-Path $formalSave 'Unity/Analytics/e'), 'initial')
        $saveSnapshot = @(Get-ProbeSaveSnapshot -Directory $formalSave)
        if ($Name.StartsWith('changed-analytics')) {
            [IO.File]::WriteAllText((Join-Path $formalSave 'Unity/Analytics/e'), 'evidence-must-survive')
        }
        $before = @(Get-ProbeSaveSnapshot -Directory $formalSave) | ConvertTo-Json -Compress
        $saveSnapshotTaken = $true; $saveAudit = $null
        $failure = if ($Name -eq 'primary-and-refresh') { 'EARLIER_PRIMARY_FAILURE' } else { '' }
        $errorText = ''; $ownedMutex = $true
        $ownedStartTime = [datetime]'2026-10-02T00:00:00Z'
        $executable = Join-Path $run 'FAKE-NOT-AN-EXECUTABLE.exe'
        $trace = [Collections.Generic.List[string]]::new()
        $fault = switch ($Name) {
            'changed-analytics-and-refresh' { 'process-refresh' }
            'primary-and-refresh' { 'process-refresh' }
            default { $Name }
        }
        # All objects below are PSObjects. No Process instance, real PID lookup,
        # native handle, mutex or executable is used, even for the kill branch.
        $process = [pscustomobject]@{ Id=31415; Trace=$trace; Fault=$fault; Exited=($Name -eq 'already-exited') }
        $process | Add-Member ScriptProperty HasExited {
            $this.Trace.Add('process.has-exited')
            if ($this.Fault -eq 'process-has-exited') { throw 'FAKE_HAS_EXITED_FAILURE' }
            if ($this.Fault -eq 'process-state-null') { return $null }
            if ($this.Fault -eq 'process-state-string') { return 'False' }
            return $this.Exited
        }
        $process | Add-Member ScriptMethod Refresh {
            $this.Trace.Add('process.refresh')
            if ($this.Fault -eq 'process-refresh') { throw 'FAKE_REFRESH_FAILURE' }
        }
        $process | Add-Member ScriptMethod Dispose {
            $this.Trace.Add('process.dispose')
            if ($this.Fault -eq 'process-dispose') { throw 'FAKE_PROCESS_DISPOSE_FAILURE' }
        }
        $fakeCurrent = [pscustomobject]@{Id=31415; StartTime=$ownedStartTime; Path=$executable;
            Handle=[intptr]42; Trace=$trace; Fault=$fault}
        $fakeCurrent | Add-Member ScriptProperty HasExited {
            $this.Trace.Add('current.has-exited')
            if ($this.Fault -eq 'current-has-exited') { throw 'FAKE_CURRENT_HAS_EXITED_FAILURE' }
            if ($this.Fault -eq 'current-state-string') { return 'False' }
            return $false
        }
        $fakeCurrent | Add-Member ScriptMethod Kill {
            $this.Trace.Add('current.kill')
            if ($this.Fault -eq 'kill') { throw 'FAKE_KILL_FAILURE' }
        }
        $fakeCurrent | Add-Member ScriptMethod WaitForExit {
            param($Milliseconds)
            $this.Trace.Add('current.wait')
            if ($this.Fault -eq 'wait-throws') { throw 'FAKE_WAIT_FAILURE' }
            return $this.Fault -ne 'wait-timeout'
        }
        $fakeCurrent | Add-Member ScriptMethod Dispose {
            $this.Trace.Add('current.dispose')
            if ($this.Fault -eq 'current-dispose') { throw 'FAKE_CURRENT_DISPOSE_FAILURE' }
        }
        switch ($Name) {
            'unknown-start' { $ownedStartTime = $null }
            'wrong-pid' { $fakeCurrent.Id++ }
            'wrong-start' { $fakeCurrent.StartTime = $fakeCurrent.StartTime.AddSeconds(1) }
            'wrong-path' { $fakeCurrent.Path = Join-Path $run 'OTHER-FAKE.exe' }
        }
        $mutex = [pscustomobject]@{Trace=$trace; Fault=$fault}
        $mutex | Add-Member ScriptMethod ReleaseMutex {
            $this.Trace.Add('mutex.release')
            if ($this.Fault -eq 'mutex-release') { throw 'FAKE_MUTEX_RELEASE_FAILURE' }
        }
        $mutex | Add-Member ScriptMethod Dispose {
            $this.Trace.Add('mutex.dispose')
            if ($this.Fault -eq 'mutex-dispose') { throw 'FAKE_MUTEX_DISPOSE_FAILURE' }
        }
        function Get-Process {
            param($Id, $ErrorAction)
            $trace.Add('process.lookup')
            if ($fault -eq 'get-process') { throw 'FAKE_PROCESS_LOOKUP_FAILURE' }
            return $fakeCurrent
        }
        function Get-ProbeSaveAudit {
            param($Directory, $Before)
            $trace.Add('audit')
            if ($fault -eq 'save-audit') { throw 'FAKE_SAVE_AUDIT_FAILURE' }
            & $AuditImplementation @PSBoundParameters
        }
        function ConvertTo-Json {
            param([Parameter(ValueFromPipeline=$true)]$InputObject, [int]$Depth)
            process {
                $trace.Add('receipt.convert')
                if ($fault -eq 'receipt-convert') { throw 'FAKE_RECEIPT_CONVERSION_FAILURE' }
                Microsoft.PowerShell.Utility\ConvertTo-Json @PSBoundParameters
            }
        }
        function Set-Content {
            param([string]$LiteralPath, [Parameter(ValueFromPipeline=$true)]$Value, [string]$Encoding)
            process {
                $trace.Add('receipt.write')
                if ($fault -eq 'receipt-write') { throw 'FAKE_RECEIPT_WRITE_FAILURE' }
                Microsoft.PowerShell.Management\Set-Content @PSBoundParameters
            }
        }
        try { $null = . $Code } catch { $errorText = $_.Exception.Message }
        $after = @(Get-ProbeSaveSnapshot -Directory $formalSave) | Microsoft.PowerShell.Utility\ConvertTo-Json -Compress
        $receiptPath = Join-Path $run 'result.json'
        $receipt = if (Test-Path -LiteralPath $receiptPath) { [IO.File]::ReadAllText($receiptPath) | ConvertFrom-Json } else { $null }
        [pscustomobject]@{ error=$errorText; failure=$failure; trace=$trace.ToArray(); receipt=$receipt;
            unchanged=($before -ceq $after); audit=$saveAudit }
    } $code $name $root $auditImplementation
    Check ($observed.trace -contains 'audit') "$name save audit attempted despite cleanup failure"
    Check (@($observed.trace | Where-Object { $_ -eq 'process.dispose' }).Count -eq 1) "$name process disposal attempted"
    Check (@($observed.trace | Where-Object { $_ -eq 'mutex.release' }).Count -eq 1) "$name mutex release attempted"
    Check (@($observed.trace | Where-Object { $_ -eq 'mutex.dispose' }).Count -eq 1) "$name mutex disposal attempted"
    Check $observed.unchanged "$name formal evidence untouched"
    $ordinary = $name -in @('already-exited','owned-live')
    Check $(if ($ordinary) { $observed.error -eq '' -and $observed.failure -eq '' }
        else { $observed.error -ne '' -and $observed.failure -ne '' }) "$name rejected or normal accepted"
    if ($name -in @('receipt-convert','receipt-write')) {
        Check ($null -eq $observed.receipt) "$name never publishes a success receipt"
    } else {
        Check ($null -ne $observed.receipt) "$name receipt preserved"
        if (-not $ordinary) { Check ($observed.receipt.status -eq 'FAIL') "$name receipt is FAIL" }
    }
    if ($name -in @('unknown-start','wrong-pid','wrong-start','wrong-path','process-refresh','process-has-exited',
                    'process-state-null','process-state-string','current-has-exited','current-state-string')) {
        Check ($observed.trace -notcontains 'current.kill') "$name never kills an unverified owner"
    }
    if ($name -eq 'primary-and-refresh') {
        Check ($observed.failure.Contains('EARLIER_PRIMARY_FAILURE')) 'primary failure is retained'
    }
    $receiptIndex = [Array]::IndexOf($observed.trace, 'receipt.convert')
    Check ($receiptIndex -ge 0 -and [Array]::IndexOf($observed.trace, 'mutex.dispose') -lt $receiptIndex) "$name receipt occurs after resource finalization"
    $observed | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $root "$name.json") -Encoding utf8
}
foreach ($path in @($runner,$rules,$PSCommandPath)) { Copy-Item -LiteralPath $path -Destination $root }
@($runner,$rules,$PSCommandPath) | ForEach-Object { Get-FileHash -LiteralPath $_ } | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $root 'source-manifest.json') -Encoding utf8
$rejected = @()
if ($script:failures -eq 0 -and -not $SkipMutations) {
    $mutations = @(
        @{name='unverified-process-exit-state';file='ProbeRunRules.ps1';before='if ($processExitState -isnot [bool]) { return ''PROCESS_EXIT_STATE_UNVERIFIED'' }';after='';expected='FAIL process-has-exited rejected or normal accepted'},
        @{name='unverified-current-exit-state';file='ProbeRunRules.ps1';before='if ($currentExitState -isnot [bool]) { return ''PROCESS_EXIT_STATE_UNVERIFIED'' }';after='';expected='FAIL current-has-exited rejected or normal accepted'},
        @{name='skip-save-audit';file='run_generation_probe.ps1';before='$saveAudit = Get-ProbeSaveAudit -Directory $formalSave -Before $saveSnapshot';after='$saveAudit = [pscustomobject]@{failures=@();readOnly=$true}';expected='FAIL changed-analytics rejected or normal accepted'},
        @{name='skip-mutex-release';file='run_generation_probe.ps1';before='$mutex.ReleaseMutex()';after='$null = $mutex';expected='FAIL already-exited mutex release attempted'},
        @{name='skip-mutex-dispose';file='run_generation_probe.ps1';before='$mutex.Dispose()';after='$null = $mutex';expected='FAIL already-exited mutex disposal attempted'},
        @{name='skip-process-dispose';file='ProbeRunRules.ps1';before='$Process.Dispose(); $disposed = $true';after='$disposed = $true';expected='FAIL already-exited process disposal attempted'},
        @{name='swallow-finalization-error';file='run_generation_probe.ps1';before='throw "Probe finalization failed: $failure"';after='$null = $failure';expected='FAIL process-refresh rejected or normal accepted'}
    )
    foreach ($mutation in $mutations) {
        $dir = Join-Path $root ($mutation.name + '/tests')
        $null = New-Item -ItemType Directory -Path $dir
        foreach ($path in @($runner,$rules,$PSCommandPath)) { Copy-Item -LiteralPath $path -Destination $dir }
        $file = Join-Path $dir $mutation.file
        $source = [IO.File]::ReadAllText($file)
        if ([regex]::Matches($source,[regex]::Escape($mutation.before)).Count -ne 1) { throw "Nonunique mutation $($mutation.name)" }
        [IO.File]::WriteAllText($file,$source.Replace($mutation.before,$mutation.after),[Text.UTF8Encoding]::new($false))
        $log = Join-Path (Split-Path $dir -Parent) 'child.log'
        & (Get-Process -Id $PID).Path -NoLogo -NoProfile -NonInteractive -File (Join-Path $dir (Split-Path $PSCommandPath -Leaf)) -SkipMutations *> $log
        $status = $LASTEXITCODE; $output = [IO.File]::ReadAllText($log)
        if ($status -ne 1 -or -not $output.Contains($mutation.expected) -or
            $output -notmatch 'GENERATION-FINALIZATION checks=[1-9][0-9]* failures=[1-9][0-9]* nativeUnityExecution=false') {
            throw "Generation finalization mutant survived: $($mutation.name)"
        }
        $rejected += $mutation.name
        $lines.Add('MUTATION-REJECTED ' + $mutation.name)
    }
}
[ordered]@{checks=$script:checks;failures=$script:failures;cases=$cases.Count;mutationCount=$rejected.Count;mutations=$rejected;
    nativeUnityExecution=$false;realFormalSaveAccess=$false;actualProcessKills=0;nativeStorageIsolationVerified=$false;liveLaunchPermitted=$false} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'summary.json') -Encoding utf8
$lines.Add("GENERATION-FINALIZATION checks=$script:checks failures=$script:failures nativeUnityExecution=false $root")
$lines | Tee-Object -FilePath (Join-Path $root 'result.log') | Write-Output
if ($script:failures) { exit 1 }; exit 0
