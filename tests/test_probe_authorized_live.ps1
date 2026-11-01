param([string]$Out = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
$run = if ($Out) { [IO.Path]::GetFullPath($Out) } else { Join-Path $PSScriptRoot ('../build/authorized-live-test-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$source = Join-Path $run 'source'
$backup = Join-Path $run 'backup'
$null = New-Item -ItemType Directory -Path "$source/Unity/Analytics","$source/empty",$backup -Force
[IO.File]::WriteAllText("$source/SlotA.save", 'private fixture save')
[IO.File]::WriteAllText("$source/Unity/Analytics/[test].json", '{"fixture":true}')
$before = @(Get-ProbeSaveSnapshot -Directory $source)
Copy-ProbeFullSaveBackup -Directory $source -Before $before -Destination $backup
foreach ($path in @('SlotA.save','Unity/Analytics/[test].json')) {
    if (-not (Test-Path -LiteralPath (Join-Path $backup $path) -PathType Leaf)) { throw 'Backup file missing' }
}
if (-not (Test-Path -LiteralPath "$backup/empty" -PathType Container)) { throw 'Empty directory lost' }
$rejected = $false
try { Copy-ProbeFullSaveBackup -Directory $source -Before $before -Destination $backup }
catch { $rejected = $_.Exception.Message -eq 'Backup destination must be empty.' }
if (-not $rejected) { throw 'Existing backup overwrite accepted' }
$rejected = $false
try { Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive $false }
catch { $rejected = $_.Exception.Message.StartsWith('NATIVE_STORAGE_ISOLATION_UNVERIFIED:') }
if (-not $rejected) { throw 'Default isolation gate lost' }
Assert-ProbeLaunchMode -LaunchRequested $false -UserAuthorizedLive $false
$rejected = $false
try { Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive $true }
catch { $rejected = $_.Exception.Message.StartsWith('NATIVE_STORAGE_ISOLATION_UNVERIFIED:') }
if (-not $rejected) { throw 'Live authorization bypassed native storage isolation' }
Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive $true -SaveProtectionWaived $true
Assert-ProbeLaunchMode -LaunchRequested $false -UserAuthorizedLive $false -SaveProtectionWaived $true
$rejected = $false
try { Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive $false -SaveProtectionWaived $true }
catch { $rejected = $_.Exception.Message -eq 'Save protection waiver requires authorized live testing.' }
if (-not $rejected) { throw 'Save waiver accepted without live authorization' }
$rejected = $false
try { Assert-ProbeLaunchMode -LaunchRequested $false -UserAuthorizedLive $true }
catch { $rejected = $_.Exception.Message -eq 'Authorization requires a live request.' }
if (-not $rejected) { throw 'Non-live authorization accepted' }
[IO.File]::WriteAllText("$source/SlotA.save", 'changed')
$changedBackup = Join-Path $run 'changed-backup'
$null = New-Item -ItemType Directory -Path $changedBackup
$rejected = $false
try { Copy-ProbeFullSaveBackup -Directory $source -Before $before -Destination $changedBackup }
catch { $rejected = $_.Exception.Message -eq 'Backup length mismatch.' }
if (-not $rejected) { throw 'Changed input accepted' }
$errors = $null
$tokens = $null
$ast = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),[ref]$tokens,[ref]$errors)
if ($errors.Count) { throw ($errors | Out-String) }
$policy = @($ast.FindAll({ param($node)
    $node -is [Management.Automation.Language.PipelineAst] -and
    $node.Extent.Text -eq '$safetyState.saveAudit.failures'
}, $true))
if ($policy.Count -ne 1) { throw 'Save-change policy not found uniquely' }
if ($policy[0].Parent -isnot [Management.Automation.Language.NamedBlockAst]) {
    throw 'Save audit must be unconditional in the callback'
}
$evaluate = $policy[0].Parent.Parent.GetScriptBlock()
$safetyState = @{ saveAudit = @{ failures = @('FORMAL_SAVE_CHANGED') } }
$script:saveAudits = 0
function Get-ProbeSaveAudit { $script:saveAudits++; $safetyState.saveAudit }
function Get-Process {}
$saveBaselineTaken = $true
$SaveProtectionWaived = $false
$UserAuthorizedLive = $true
if (@(& $evaluate) -cne 'FORMAL_SAVE_CHANGED') { throw 'Live authorization bypassed formal save protection' }
$UserAuthorizedLive = $false
if (@(& $evaluate) -cne 'FORMAL_SAVE_CHANGED') { throw 'Non-authorized save audit lost' }
if ($script:saveAudits -ne 2) { throw 'Default save audit not executed' }
$SaveProtectionWaived = $true
if (@(& $evaluate).Count -ne 0 -or $script:saveAudits -ne 2) { throw 'Waived save audit still ran' }
if ($safetyState.saveAudit.failures[0] -cne 'FORMAL_SAVE_CHANGED') { throw 'Audit evidence altered' }
if (-not $ast.Extent.Text.Contains('saveChangesAllowed=[bool]$SaveProtectionWaived;') -or
    -not $ast.Extent.Text.Contains('nativeIsolationVerified=$false;')) { throw 'Reported waiver policy is incorrect' }
"PASS default protection and explicit save waiver; no game launched; fixture=$run"
