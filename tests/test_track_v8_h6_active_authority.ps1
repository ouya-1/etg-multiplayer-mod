#requires -Version 7.0
param([ValidateSet('current','sync-stress')][string]$H6Child)
# V8-H6: the file printed by each child is the only result for that run.
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
. (Join-Path $project 'tools/test_input_index.ps1')
$authority = Join-Path $PSScriptRoot 'test_active_item_authority.ps1'
$stress = Join-Path $PSScriptRoot 'test_r2_active_items_sync_stress.ps1'
$h6Path = $PSCommandPath

# W19-11 split the live answer policy from its plugin ports. Use R2's projection
# of both files; the normalized view is for old textual pins ONLY, never compiled
# and never used as the subject of a mutation.
function Set-H6Binding([string]$text, [string]$old, [string]$new) {
    $first = $text.IndexOf($old, [StringComparison]::Ordinal)
    if ($first -lt 0 -or $first -ne $text.LastIndexOf($old, [StringComparison]::Ordinal)) {
        throw "Missing or ambiguous H6 runner binding: $old"
    }
    $text.Replace($old, $new)
}

function Get-H6Mutation($definition, [string]$plugin, [string]$flow) {
    $from = $definition.from
    $to = $definition.to
    # A moved expression has the same mutation, but must use the real host
    # argument, state property or constant port in the standalone type.
    $flowFrom = $from.Replace('activeEffectsState\.', 'host\.AuthorityState\.')
    $flowTo = $to.Replace('activeEffectsState.', 'host.AuthorityState.')
    switch ($definition.name) {
        'reverted-recorded-replay' {
            $flowFrom = $flowFrom.Replace('SendActiveItemAnswerToConsumers\(', 'SendActiveItemAnswerToConsumers\(host,\ ')
            $flowTo = $flowTo.Replace('SendActiveItemUsed(', 'host.AuthoritySendActiveItemUsed(')
        }
        'reverted-unproven-silence' {
            $flowTo = $flowTo.Replace('AnswerActiveItemUse(', 'AnswerActiveItemUse(host, ')
        }
        'reverted-indeterminate-claim' {
            $flowFrom = $flowFrom.Replace('ActiveItemResultRejected', 'V\.ActiveItemResultRejected').Replace('ActiveItemReasonIndeterminate', 'V\.ActiveItemReasonIndeterminate')
        }
    }
    foreach ($name in 'ActiveItemResultExecuted','ActiveItemReasonNone','ActiveProfileHeal') {
        $flowTo = $flowTo.Replace($name, "V.$name")
    }
    $inPlugin = [regex]::IsMatch($plugin, $from)
    $inFlow = [regex]::IsMatch($flow, $flowFrom)
    if ($inPlugin -eq $inFlow) { throw "Mutation $($definition.name): expected one source owner (plugin=$inPlugin flow=$inFlow)" }
    if ($inFlow) { return @{ Flow = $true; From = $flowFrom; To = $flowTo } }
    return @{ Flow = $false; From = $from; To = $to }
}

function Get-H6Runner {
    $text = [IO.File]::ReadAllText($authority)
    $text = Set-H6Binding $text '$productText = & (Join-Path $PSScriptRoot ''../tools/extract_product_members.ps1'')' '$productText = & $extractor'
    $text = Set-H6Binding $text '$memberText = [IO.File]::ReadAllText($members)' @'
$pluginMembersText = [IO.File]::ReadAllText($members)
        $flowSource = $byLeaf.get_Item('EtgMultiplayerActiveEffectAuthority.cs')
        $flowText = [IO.File]::ReadAllText($flowSource)
        $memberText = $pluginMembersText + [Environment]::NewLine + (& $extractor -Source $sourceRoot -PinView)
'@
    $text = Set-H6Binding $text "            Edit-Fixture 'public enum EscapeSealedRoomStyle'" @'
            Edit-Fixture 'private sealed class Peer' 'internal sealed class Peer'
            if (!$SyncStress) { $rewrittenFixtureText += [Environment]::NewLine + 'namespace HarmonyLib { }' }
            Edit-Fixture 'public enum EscapeSealedRoomStyle'
'@
    $text = Set-H6Binding $text 'Build-And-Run([string]$name, [string]$memberFile)' 'Build-And-Run([string]$name, [string]$memberFile, [string]$flowUnit = $flowSource)'
    $text = Set-H6Binding $text '$arguments += $stateCores' '$arguments += $stateCores; $arguments += $flowUnit'
    $text = Set-H6Binding $text '$reverted = $memberText -replace $definition.from, $definition.to' @'
$binding = Get-H6Mutation $definition $pluginMembersText $flowText
                $original = if ($binding.Flow) { $flowText } else { $pluginMembersText }
                $reverted = [regex]::Replace($original, $binding.From, $binding.To)
'@
    $text = Set-H6Binding $text 'if ($reverted -ceq $memberText)' 'if ($reverted -ceq $original)'
    $text = Set-H6Binding $text '$built = Build-And-Run $definition.name $mutant' '$built = if ($binding.Flow) { Build-And-Run $definition.name $members $mutant } else { Build-And-Run $definition.name $mutant $flowSource }'
    $text = Set-H6Binding $text '$inputPaths = @($product,' '$inputPaths = @($h6Path, (Join-Path $project ''tools/extract_product_members.ps1''), $product,'
    Set-H6Binding $text 'runner = $PSCommandPath' 'runner = $PSCommandPath; projection = $h6Path'
}

function Invoke-H6Script([string]$text, [string]$path, [hashtable]$parameters) {
    $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseInput($text, $path, [ref]$null, [ref]$errors)
    if ($errors.Count) { throw "H6 binding parse: $($errors[0].Message)" }
    & $ast.GetScriptBlock() @parameters
}

function Invoke-H6Authority([switch]$Sync) {
    $options = @{ ExtractorPath = $stress }
    if ($Sync) { $options.SyncStress = $true; $options.NoMutation = $true; $options.Label = 'sync-stress' }
    Invoke-H6Script (Get-H6Runner) $authority $options
}

if ($H6Child) {
    if ($H6Child -ceq 'current') { Invoke-H6Authority }
    else {
        # Keep R2's original compaction preflight and -EmitFixture, replacing
        # only its call to the shared authority runner. No staging or copied scripts.
        $entry = Set-H6Binding ([IO.File]::ReadAllText($stress)) '    Invoke-R2AuthorityStress' '    Invoke-H6Authority -Sync'
        Invoke-H6Script $entry $stress @{}
    }
    exit 0
}

function Invoke-H6([string]$path, [string]$label, [string[]]$childArgs = @()) {
    $started = [datetime]::UtcNow
    $lines = @(& pwsh -NoProfile -File $path @childArgs 2>&1 | ForEach-Object { "$_" })
    $exitCode = $LASTEXITCODE
    $results = @($lines -cmatch '^\[result\] file=')
    if ($exitCode -ne 0 -or $results.Count -ne 1) {
        $lines | Select-Object -Last 18 | Write-Host
        throw "$label exit=$exitCode result markers=$($results.Count)"
    }
    $file = Get-TestInputPlainItem $results[0].Substring('[result] file='.Length)
    if ($file.Name -cne 'result.json' -or $file.Directory.Parent.FullName -ine $project -or
        $file.Directory.Name -cnotmatch "^active-authority-$label-\d{8}-\d{6}-\d{3}-[a-f0-9]{8}$" -or
        $file.LastWriteTimeUtc -lt $started) { throw "$label stale or unexpected result: $file" }

    $r = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    if ($r.label -cne $label -or $r.runner -ine $authority -or $r.project -ine $project -or
        ($label -cne 'safety-path' -and ($r.projection -ine $h6Path -or $r.inputs.before.full -inotcontains $h6Path)) -or
        $r.output.dir -ine $file.DirectoryName -or $r.output.planned -ine $file.DirectoryName -or
        $r.exitPolicy.exit -ne 0 -or $r.failure -or $r.inputs.unreadable.Count -or
        $null -eq $r.pinProblems -or $r.pinProblems.Count -or $r.cleanup.status -cne 'CLEANED' -or
        !$r.root.created -or $r.cleanup.root -cne $r.root.planned -or (Test-Path -LiteralPath $r.root.planned)) {
        throw "$label failed evidence, pin or cleanup check: $file"
    }
    Write-Host "[$label] exit=$exitCode cleanup=$($r.cleanup.status) result=$($file.FullName)"
    return $r
}

function Assert-Run($report, $case, [bool]$mutant) {
    $name = $case.name
    $state = @($report.inputs.before | Where-Object { $_.full -like '*\EtgMultiplayerActiveEffectsState.cs' })
    if ($state.Count -ne 1 -or $case.command -notcontains $state[0].full -or
        $case.command -notcontains '-langversion:5' -or $case.compileExit -ne 0 -or
        $case.completed -ne $true -or $case.runExit -ne [int]$mutant) {
        throw "$name did not compile and finish with the expected exit code"
    }
    $log = Get-Content -LiteralPath (Join-Path $report.output.dir "$name.run.log")
    $summary = @($log -cmatch '^SUMMARY ')
    if ($summary.Count -ne 1 -or $summary[0] -cne $case.summary -or ($log -cmatch '^CRASH ')) {
        throw "$name missing, duplicate or inconsistent SUMMARY, or crash"
    }
    if ($report.label -ceq 'sync-stress') {
        if ($case.summary -cne 'SUMMARY groups=5 failures=0 nativeUnityExecution=false failed=' -or
            ($log -cmatch '^FAIL ') -or @($log -cmatch '^PASS ').Count -ne 5) { throw 'R2 group failure' }
        foreach ($group in 'deferred','host','heal','eviction','compaction') {
            if (!($log -cmatch "^PASS $group[:]")) { throw "R2 missing group: $group" }
        }
        return
    }

    if ($case.summary -cnotmatch '^SUMMARY checks=([1-9]\d*) failures=(\d+) nativeUnityExecution=false realAnswerDatagram=true(?: failed=(.+))?$') {
        throw "$name incomplete SUMMARY: $($case.summary)"
    }
    $checks = [int]$Matches[1]
    $failures = [int]$Matches[2]
    $names = [string]$Matches[3]
    $failed = @($log -cmatch '^FAIL ' -creplace '^FAIL ', '')
    if (@($log -cmatch '^PASS ').Count + $failed.Count -ne $checks -or
        $failures -ne $failed.Count -or ($failures -gt 0) -ne $mutant -or
        $names -cne ($failed -join ',') -or $names -cne ($case.failedCases -join ',')) {
        throw "$name wrong check or failure count: $($case.summary)"
    }
    if ($mutant) {
        if (!$case.targets.Count) { throw "$name has no named targets" }
        foreach ($target in $case.targets) {
            if ($failed -cnotcontains $target) { throw "$name missed target $target" }
        }
    }
}

# Keep the children's standard GUID scratch and result directories in this worktree.
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
try {
    $env:TEMP = $env:TMP = $project
    $safety = Invoke-H6 $authority 'safety-path' @('-SafetyPath')
    if ($safety.outcome -cne 'SAFETY_PATH_OK' -or $safety.controls.Count -lt 30 -or
        @($safety.controls | Where-Object { $_.ok -ne $true }).Count) { throw 'Safety controls failed' }

    $full = Invoke-H6 $h6Path 'current' @('-H6Child','current')
    $expected = @(
        'prototype-receipt-fixed-delay', 'prototype-receipt-before-movement', 'prototype-unrelated-movement',
        'reverted-ownership-check', 'reverted-recorded-replay', 'reverted-unproven-silence',
        'reverted-indeterminate-claim', 'reverted-unconfirmed-reclaim', 'reverted-shared-half-consumer',
        'reverted-stale-identity-delivery', 'reverted-unresolved-drop', 'reverted-application-gate',
        'reverted-refusal-is-announced',
        'reverted-retirement-window', 'reverted-retired-bit-check', 'reverted-retirement-age63',
        'reverted-retirement-floor-clear', 'reverted-retirement-rebind-clear', 'reverted-retirement-age-limit'
    )
    if ($full.outcome -cne 'PASS' -or $full.pins.retirementPolicy -cne 'retired-bits-64' -or
        $full.cases.Count -ne 20 -or $full.cases[0].name -cne 'current' -or $full.mutation.Count -ne 19) {
        throw 'Expected one current and 13 + 6 mutation cases'
    }
    Assert-Run $full $full.cases[0] $false
    foreach ($name in $expected) {
        $caseRows = @($full.cases | Where-Object name -CEQ $name)
        $mutationRows = @($full.mutation | Where-Object name -CEQ $name)
        if ($caseRows.Count -ne 1 -or $mutationRows.Count -ne 1 -or
            $mutationRows[0].compileExit -ne 0 -or $mutationRows[0].runExit -ne 1 -or !$mutationRows[0].completed -or
            $mutationRows[0].summary -cne $caseRows[0].summary -or
            ($mutationRows[0].failedCases -join ',') -cne ($caseRows[0].failedCases -join ',') -or
            ($mutationRows[0].targets -join ',') -cne ($caseRows[0].targets -join ',')) { throw "Mutation evidence: $name" }
        Assert-Run $full $caseRows[0] $true
    }
    Write-Host "[current] $($full.cases[0].summary) mutations=$($full.mutation.Count)/19"

    $r2 = Invoke-H6 $h6Path 'sync-stress' @('-H6Child','sync-stress')
    if ($r2.outcome -cne 'PASS' -or $r2.cases.Count -ne 1 -or $r2.cases[0].name -cne 'current' -or
        $r2.mutation.Count) { throw 'Expected the R2 stress case' }
    Assert-Run $r2 $r2.cases[0] $false
    Write-Host "[sync-stress] $($r2.cases[0].summary)"
    Write-Host "PASS V8-H6 controls=$($safety.controls.Count) current=1 mutations=19 stress=5 failures=0"
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
}
