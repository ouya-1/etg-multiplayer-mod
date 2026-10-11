# Historical entrypoint name retained for callers. Formal save restoration is
# forbidden: this now executes the actual runner's read-only SaveAudit callback.
param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path $PSScriptRoot -Parent
$root = Join-Path $project ('build/save-audit-runner-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $root
$source = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
Copy-Item -LiteralPath $source -Destination (Join-Path $root 'runner-source.ps1')
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($source, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw 'Runner parse failed' }
$calls = @($ast.FindAll({ param($node)
    $node -is [Management.Automation.Language.CommandAst] -and
    $node.GetCommandName() -eq 'Invoke-ProbeRunSafetyFinalization'
}, $true))
if ($calls.Count -ne 1) { throw 'Expected unique actual runner finalization call' }
$saveBody = $null
for ($i=0; $i -lt $calls[0].CommandElements.Count - 1; $i++) {
    $element = $calls[0].CommandElements[$i]
    if ($element -is [Management.Automation.Language.CommandParameterAst] -and $element.ParameterName -eq 'SaveAudit') {
        $saveBody = $calls[0].CommandElements[$i+1].ScriptBlock.GetScriptBlock()
    }
}
if ($null -eq $saveBody) { throw 'Actual runner SaveAudit callback missing' }
$checks = [Collections.Generic.List[string]]::new()
function Check([bool]$Value, [string]$Name) {
    if (-not $Value) { throw "FAIL $Name" }
    $checks.Add('PASS ' + $Name)
}
$runnerText = [IO.File]::ReadAllText($source)
Check (-not ($runnerText -match 'Move-Item|FORMAL_SAVE_CHANGED_RESTORED|Copy-Item -LiteralPath \$copy -Destination \$s.Path')) 'formal automatic repair is absent, not merely renamed'
function Get-Process { param([string]$Name, $ErrorAction) return $script:fakeLiving }
foreach ($case in @('unchanged','changed','missing','added','mixed','same-bytes','empty-directory',
    'attributes','game-running','directory-missing','no-baseline')) {
    $caseRoot = Join-Path $root $case
    $formal = Join-Path $caseRoot 'formal-fixture'
    $run = Join-Path $caseRoot 'evidence'
    $null = New-Item -ItemType Directory -Path $formal,$run
    $null = New-Item -ItemType Directory -Path (Join-Path $formal 'backups')
    $save = Join-Path $formal 'SlotA.save'
    $active = Join-Path $formal 'Active0.game'
    [IO.File]::WriteAllText($save, 'original-slot')
    [IO.File]::WriteAllText($active, 'original-active')
    [IO.File]::WriteAllText((Join-Path $formal 'backups/SlotA.save'), 'original-backup')
    $stamp = [datetime]::SpecifyKind([datetime]'2001-02-03T04:05:06', [DateTimeKind]::Utc)
    [IO.File]::SetLastWriteTimeUtc($save, $stamp)
    $saves = @(Get-ProbeSaveSnapshot -Directory $formal)
    $saveBaselineTaken = $case -ne 'no-baseline'
    $safetyState = [pscustomobject]@{ saveAudit=$null }
    $script:fakeLiving = @()
    if ($case -in @('changed','mixed')) { [IO.File]::WriteAllText($save, 'must-retain-changed') }
    if ($case -in @('missing','mixed')) { Remove-Item -LiteralPath $active }
    if ($case -in @('added','mixed')) { [IO.File]::WriteAllText((Join-Path $formal 'Active1.game'), 'must-retain-added') }
    if ($case -eq 'same-bytes') { [IO.File]::WriteAllText($save, 'original-slot') }
    if ($case -eq 'empty-directory') { $null = New-Item -ItemType Directory -Path (Join-Path $formal 'new-empty') }
    if ($case -eq 'attributes') { [IO.File]::SetAttributes($save, ([IO.File]::GetAttributes($save) -bor [IO.FileAttributes]::ReadOnly)) }
    if ($case -eq 'game-running') { $script:fakeLiving = @([pscustomobject]@{ Id=12345 }) }
    if ($case -eq 'directory-missing') {
        $resolved = [IO.Path]::GetFullPath($formal)
        if (-not $resolved.StartsWith([IO.Path]::GetFullPath($root) + '\',[StringComparison]::OrdinalIgnoreCase)) {
            throw 'Fixture deletion outside evidence root'
        }
        Remove-Item -LiteralPath $resolved -Recurse
    }
    $current = if (Test-Path -LiteralPath $formal) { @(Get-ProbeSaveSnapshot -Directory $formal) } else { @() }
    $issues = @(. $saveBody)
    if ($case -eq 'no-baseline') {
        Check ($issues.Count -eq 0 -and $null -eq $safetyState.saveAudit -and
            -not (Test-Path -LiteralPath (Join-Path $run 'save-after-audit.json'))) 'no baseline does not fabricate an audit'
        continue
    }
    Check (Test-Path -LiteralPath (Join-Path $run 'save-after-audit.json')) "actual callback persists audit $case"
    $receipt = Get-Content -LiteralPath (Join-Path $run 'save-after-audit.json') -Raw | ConvertFrom-Json
    Check $receipt.readOnly "read-only scope explicit $case"
    $expected = switch ($case) {
        'unchanged' { @() }
        'changed' { 'FORMAL_SAVE_CHANGED' }
        'missing' { 'FORMAL_SAVE_MISSING' }
        'added' { 'SAVE_FILE_SET_CHANGED' }
        'mixed' { 'FORMAL_SAVE_CHANGED'; 'FORMAL_SAVE_MISSING'; 'SAVE_FILE_SET_CHANGED' }
        'same-bytes' { 'FORMAL_SAVE_METADATA_CHANGED' }
        'empty-directory' { 'SAVE_FILE_SET_CHANGED' }
        'attributes' { 'FORMAL_SAVE_METADATA_CHANGED' }
        'game-running' { 'SAVE_AUDIT_GAME_RUNNING' }
        'directory-missing' { 'FORMAL_SAVE_AUDIT_FAILED' }
    }
    $allowed = @($expected)
    if ($case -in @('changed','missing','added','mixed','empty-directory')) { $allowed += 'FORMAL_SAVE_METADATA_CHANGED' }
    Check (@(@($expected) | Where-Object { $_ -notin $issues }).Count -eq 0 -and
        @($issues | Where-Object { $_ -notin $allowed }).Count -eq 0) "actual callback returns every safety failure $case"
    if ($case -ne 'directory-missing') {
        $after = @(Get-ProbeSaveSnapshot -Directory $formal)
        Check (($current | ConvertTo-Json -Compress) -ceq ($after | ConvertTo-Json -Compress)) "no save content or file set is repaired $case"
    } else { Check (-not (Test-Path -LiteralPath $formal)) 'missing formal directory is never recreated' }
    if ($case -eq 'unchanged') { Check ([IO.File]::GetLastWriteTimeUtc($save) -eq $stamp) 'unchanged file is not rewritten' }
}
# Use the actual callback through the actual finalizer and inject a receipt I/O
# failure. Later audit and mutex operations must still run, without real processes.
$run = Join-Path $root 'write-failure-evidence'
$formal = Join-Path $root 'unchanged/formal-fixture'
$null = New-Item -ItemType Directory -Path (Join-Path $run 'save-after-audit.json')
$saves = @(Get-ProbeSaveSnapshot -Directory $formal)
$saveBaselineTaken = $true; $script:fakeLiving = @()
$safetyState = [pscustomobject]@{ saveAudit=$null }
$mutex = [pscustomobject]@{ releases=0; disposals=0 }
$mutex | Add-Member ScriptMethod ReleaseMutex { $this.releases++ }
$mutex | Add-Member ScriptMethod Dispose { $this.disposals++ }
$visits = [Collections.Generic.List[string]]::new()
$result = Invoke-ProbeRunSafetyFinalization -Owners @() -Executable 'G:\fixture\EtG.exe' -Mutex $mutex -Locked $true `
    -FaultAudit { $visits.Add('fault') } -SaveAudit $saveBody -FileAudit { $visits.Add('file') }
Check (@($result.failures | Where-Object { $_ -like 'SAVE_AUDIT_FAILED:*' }).Count -eq 1) 'actual callback write failure remains explicit'
Check (($visits -join ',') -ceq 'fault,file' -and $mutex.releases -eq 1 -and $mutex.disposals -eq 1) 'receipt failure cannot skip later audit or mutex cleanup'
Check ($null -ne $safetyState.saveAudit -and $safetyState.saveAudit.readOnly) 'in-memory audit survives receipt write failure'
Remove-Item Function:Get-Process
@($source,(Join-Path $PSScriptRoot 'ProbeRunRules.ps1'),$PSCommandPath) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'source-manifest.json') -Encoding utf8
$checks.Add("PROBE_SAVE_AUDIT checks=$($checks.Count) failures=0 launched=False formalSaveFixtureOnly=True")
$checks | Tee-Object -FilePath (Join-Path $root 'result.log') | Write-Output
Write-Output "EVIDENCE $root"
