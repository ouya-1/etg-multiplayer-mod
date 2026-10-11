param([switch]$SkipMutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path $PSScriptRoot -Parent
$root = Join-Path $project ('build/legacy-storage-block-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $root
$runner = Join-Path $PSScriptRoot 'run_generation_probe.ps1'
$rules = Join-Path $PSScriptRoot 'ProbeRunRules.ps1'
. $rules
$script:checks = 0; $script:failures = 0
$lines = [Collections.Generic.List[string]]::new()
function Check([bool]$Value, [string]$Name) {
    $script:checks++
    $lines.Add($(if ($Value) { 'PASS ' } else { 'FAIL ' }) + $Name)
    if (-not $Value) { $script:failures++ }
}
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw 'Legacy runner parse failed' }
$text = [IO.File]::ReadAllText($runner)
$mutex = @($ast.EndBlock.Statements | Where-Object {
    $_ -is [Management.Automation.Language.AssignmentStatementAst] -and
    $_.Left -is [Management.Automation.Language.VariableExpressionAst] -and
    $_.Left.VariablePath.UserPath -eq 'mutex'
})
if ($mutex.Count -ne 1) { throw 'Unique legacy resource boundary missing' }
$start = $ast.ParamBlock.Extent.EndOffset
$entry = [scriptblock]::Create('$PSScriptRoot = $FixtureTestsRoot' + [Environment]::NewLine +
    $text.Substring($start, $mutex[0].Extent.StartOffset - $start))
# Run only the actual prefix, under sentinels. Never invoke the game runner.
foreach ($case in @(
    @{name='compile-only';launch=$false;startup=$false;reported=$false;input=$false;seed=892748981},
    @{name='native';launch=$true;startup=$false;reported=$false;input=$false;seed=892748981},
    @{name='startup';launch=$true;startup=$true;reported=$false;input=$false;seed=892748981},
    @{name='reported';launch=$true;startup=$false;reported=$true;input=$false;seed=892748981},
    @{name='live-input';launch=$true;startup=$false;reported=$true;input=$true;seed=892748981},
    @{name='invalid-seed';launch=$true;startup=$false;reported=$false;input=$false;seed=0}
)) {
    $observed = & {
        param($Code, $Case, $FixtureTestsRoot)
        $LaunchGame = $Case.launch; $StartupOnly = $Case.startup
        $ReportedIssues = $Case.reported; $LiveInput = $Case.input
        $Seed = $Case.seed; $Mode = 'native'
        $script:environmentQueries = 0; $script:resourceCalls = 0
        function Get-Process { $script:environmentQueries++; return @() }
        function New-Object { $script:resourceCalls++; throw 'UNIT_RESOURCE_BOUNDARY_REACHED' }
        function Start-Process { $script:resourceCalls++; throw 'UNIT_PROCESS_BOUNDARY_REACHED' }
        $errorText = ''
        try { $null = . $Code } catch { $errorText = $_.Exception.Message }
        [pscustomobject]@{error=$errorText;queries=$script:environmentQueries;resources=$script:resourceCalls}
    } $entry $case $PSScriptRoot
    $observed | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root ("entry-$($case.name).json")) -Encoding utf8
    if ($case.launch) {
        Check ($observed.error -like 'NATIVE_STORAGE_ISOLATION_UNVERIFIED:*') "legacy $($case.name) refuses before environment checks"
        Check ($observed.queries -eq 0) "legacy $($case.name) performs no process discovery"
    } else {
        Check ($observed.error -eq '') 'legacy compile-only remains available'
        Check ($observed.queries -eq 1) 'legacy compile-only retains existing-game refusal'
    }
    Check ($observed.resources -eq 0) "legacy $($case.name) creates no resource"
}
$outer = @($ast.EndBlock.Statements | Where-Object {
    $_ -is [Management.Automation.Language.TryStatementAst] -and $null -ne $_.Finally
})
if ($outer.Count -ne 1) { throw 'Unique legacy cleanup body missing' }
$body = $outer[0].Finally.Extent.Text
$cleanup = [scriptblock]::Create($body.Substring(1, $body.Length - 2))
# Exercise the ACTUAL entire finally on synthetic trees, process/mutex objects.
# It must not repair formal evidence. A receipt is written only inside build.
foreach ($case in @('unchanged','changed-slot','missing-slot','added-slot',
                    'changed-analytics','missing-analytics','added-analytics','added-nested-slot')) {
    $observed = & {
        param($Code, $Name, $Evidence)
        $run = Join-Path $Evidence $Name
        $formalSave = Join-Path $run 'formal-fixture'
        $saveBackup = Join-Path $run 'backup-fixture'
        $null = New-Item -ItemType Directory -Path $formalSave,$saveBackup,(Join-Path $formalSave 'Unity/Analytics')
        [IO.File]::WriteAllText((Join-Path $formalSave 'SlotA.save'), 'initial-slot')
        [IO.File]::WriteAllText((Join-Path $formalSave 'Unity/Analytics/e'), 'initial-analytics')
        $saveHashes = @(Get-ChildItem -LiteralPath $formalSave -Filter 'Slot*' -File | Get-FileHash)
        foreach ($file in $saveHashes) { Copy-Item -LiteralPath $file.Path -Destination $saveBackup }
        $saveSnapshot = @(Get-ProbeSaveSnapshot -Directory $formalSave)
        $saveSnapshotTaken = $true
        $saveAudit = $null; $failure = ''; $errorText = ''
        $ownedStartTime = [datetime]'2026-10-02T00:00:00Z'
        $executable = Join-Path $run 'fake-EtG.exe'
        $ownedMutex = $false
        $process = [pscustomobject]@{HasExited=$true}
        $process | Add-Member ScriptMethod Refresh { }
        $process | Add-Member ScriptMethod Dispose { }
        $mutex = [pscustomobject]@{}
        $mutex | Add-Member ScriptMethod Dispose { }
        function Get-Process { return @() }
        switch ($Name) {
            'changed-slot' { [IO.File]::WriteAllText((Join-Path $formalSave 'SlotA.save'), 'changed-slot') }
            'missing-slot' { Remove-Item -LiteralPath (Join-Path $formalSave 'SlotA.save') }
            'added-slot' { [IO.File]::WriteAllText((Join-Path $formalSave 'SlotB.save'), 'added-slot') }
            'changed-analytics' { [IO.File]::WriteAllText((Join-Path $formalSave 'Unity/Analytics/e'), 'changed-analytics') }
            'missing-analytics' { Remove-Item -LiteralPath (Join-Path $formalSave 'Unity/Analytics/e') }
            'added-analytics' { [IO.File]::WriteAllText((Join-Path $formalSave 'Unity/Analytics/new'), 'added-analytics') }
            'added-nested-slot' {
                $null = New-Item -ItemType Directory -Path (Join-Path $formalSave 'backups')
                [IO.File]::WriteAllText((Join-Path $formalSave 'backups/SlotB.save'), 'nested-slot')
            }
        }
        $beforeCleanup = @(Get-ProbeSaveSnapshot -Directory $formalSave)
        try { $null = . $Code } catch { $errorText = $_.Exception.Message }
        $afterCleanup = @(Get-ProbeSaveSnapshot -Directory $formalSave)
        [pscustomobject]@{
            error=$errorText;failure=$failure;audit=$saveAudit
            unchanged=(($beforeCleanup | ConvertTo-Json -Compress) -ceq ($afterCleanup | ConvertTo-Json -Compress))
            quarantined=(Test-Path -LiteralPath (Join-Path $run 'unexpected-save-files'))
        }
    } $cleanup $case $root
    if ($case -eq 'unchanged') {
        Check ($observed.error -eq '' -and $observed.failure -eq '') 'legacy cleanup accepts unchanged tree'
    } else {
        Check ($observed.error -ne '' -and $observed.failure -ne '') "legacy cleanup rejects $case"
    }
    Check ($observed.unchanged) "legacy cleanup preserves exact evidence $case"
    Check (-not $observed.quarantined) "legacy cleanup never quarantines formal files $case"
    Check ($null -ne $observed.audit -and $observed.audit.readOnly -eq $true) "legacy cleanup records whole-tree read-only audit $case"
}
foreach ($path in @($runner,$rules,$PSCommandPath)) { Copy-Item -LiteralPath $path -Destination $root }
@($runner,$rules,$PSCommandPath) | ForEach-Object { Get-FileHash -LiteralPath $_ } | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $root 'source-manifest.json') -Encoding utf8
$rejected = @()
if ($script:failures -eq 0 -and -not $SkipMutations) {
    $mutations = @(
        @{name='missing-legacy-gate';before='Assert-ProbeNativeStorageLaunch -LaunchRequested ([bool]$LaunchGame)';after='';expected='FAIL legacy native refuses before environment checks'},
        @{name='inverted-legacy-gate';before='Assert-ProbeNativeStorageLaunch -LaunchRequested ([bool]$LaunchGame)';after='Assert-ProbeNativeStorageLaunch -LaunchRequested (-not [bool]$LaunchGame)';expected='FAIL legacy compile-only remains available'},
        @{name='ignored-legacy-audit-failure';before='if ($saveAudit.failures.Count) {';after='if ($false) {';expected='FAIL legacy cleanup rejects changed-analytics'},
        @{name='missing-legacy-audit';before='$saveAudit = Get-ProbeSaveAudit -Directory $formalSave -Before $saveSnapshot';after='$saveAudit = [pscustomobject]@{failures=@();readOnly=$true}';expected='FAIL legacy cleanup rejects added-analytics'}
    )
    foreach ($mutation in $mutations) {
        $dir = Join-Path $root ($mutation.name + '/tests')
        $null = New-Item -ItemType Directory -Path $dir
        foreach ($path in @($runner,$rules,$PSCommandPath)) { Copy-Item -LiteralPath $path -Destination $dir }
        $file = Join-Path $dir 'run_generation_probe.ps1'
        $source = [IO.File]::ReadAllText($file)
        if ([regex]::Matches($source,[regex]::Escape($mutation.before)).Count -ne 1) { throw 'Nonunique legacy mutation target' }
        [IO.File]::WriteAllText($file,$source.Replace($mutation.before,$mutation.after),[Text.UTF8Encoding]::new($false))
        $log = Join-Path (Split-Path $dir -Parent) 'child.log'
        & (Get-Process -Id $PID).Path -NoLogo -NoProfile -NonInteractive -File (Join-Path $dir (Split-Path $PSCommandPath -Leaf)) -SkipMutations *> $log
        $code = $LASTEXITCODE; $output = [IO.File]::ReadAllText($log)
        if ($code -ne 1 -or -not $output.Contains($mutation.expected) -or
            $output -notmatch 'LEGACY-STORAGE-BLOCK checks=50 failures=[1-9][0-9]* nativeUnityExecution=false') {
            throw "Legacy mutation not rejected by completed behavior cases: $($mutation.name)"
        }
        $rejected += $mutation.name
        $lines.Add('MUTATION-REJECTED ' + $mutation.name)
    }
}
[ordered]@{checks=$script:checks;failures=$script:failures;mutationCount=$rejected.Count;mutations=$rejected;
    nativeUnityExecution=$false;launchedGameProcesses=0;realFormalSaveAccess=$false;nativeStorageIsolationVerified=$false;liveLaunchPermitted=$false} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'summary.json') -Encoding utf8
$lines.Add("LEGACY-STORAGE-BLOCK checks=$script:checks failures=$script:failures nativeUnityExecution=false $root")
$lines | Tee-Object -FilePath (Join-Path $root 'result.log') | Write-Output
if ($script:failures) { exit 1 }; exit 0
