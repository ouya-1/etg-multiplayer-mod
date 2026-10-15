#requires -Version 7.0
[CmdletBinding()]
param([string]$Out, [switch]$SelfTest)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$path = Join-Path $project 'docs/current/projectile-inventory.json'
$data = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
$required = @('projectile_id','display_name','category','source_ids','prefab_name','runtime_type','bullet_script',
    'visual_asset','motion_model','spawn_pattern','lifecycle','collision_model','damage_effects',
    'child_projectiles','owner_rules','network_strategy','evidence','issue_id','status','confidence')
$expected = @(
    foreach ($group in @(@('P-PLAYER-',18),@('P-ENEMY-',15),@('P-BOSS-',2),@('PATTERN-BOSS-',10),@('P-SPECIAL-',10))) {
        for ($i=1; $i -le $group[1]; $i++) { $group[0] + $i.ToString('000') }
    }
)

function Find-Problems($Inventory) {
    $errors = [Collections.Generic.List[string]]::new()
    if ($Inventory.schema -ne 1) { $errors.Add('schema') }
    if (@($Inventory.classifications).Count -ne 55 -or
        @($Inventory.classifications.id | Select-Object -Unique).Count -ne 55 -or
        @(Compare-Object $expected @($Inventory.classifications.id)).Count) { $errors.Add('classifications') }
    if (@(Compare-Object $required @($Inventory.required_fields)).Count) { $errors.Add('required-fields-contract') }
    $ids = @($Inventory.instances.projectile_id)
    if (@($ids | Select-Object -Unique).Count -ne $ids.Count) { $errors.Add('duplicate-instance-id') }
    if (@($Inventory.instances.test_case | Select-Object -Unique).Count -ne $ids.Count) { $errors.Add('shared-test-case') }
    if (@($Inventory.instances.issue_id | Select-Object -Unique).Count -ne $ids.Count) { $errors.Add('shared-issue') }
    foreach ($instance in $Inventory.instances) {
        $id = $instance.projectile_id
        foreach ($field in $required) {
            if ($instance.PSObject.Properties.Name -cnotcontains $field -or $null -eq $instance.$field -or
                ($instance.$field -is [string] -and [string]::IsNullOrWhiteSpace($instance.$field))) {
                $errors.Add("$id missing:$field")
            }
        }
        if ($instance.category -cnotin @('玩家','敌人','Boss','环境','特殊攻击')) { $errors.Add("$id category") }
        if ($instance.issue_id -lt 1) { $errors.Add("$id issue") }
        if ($instance.status -cnotin @('source_confirmed','in_progress','complete') -or
            $instance.verification.source -cnotin @('not_run','fail','pass_source_only') -or
            ($null -ne $instance.verification.resources -and
                $instance.verification.resources -cnotin @('not_run','fail','pass_resource_only')) -or
            $instance.verification.native -cnotin @('not_run','fail','review_required','pass') -or
            $instance.verification.performance -cnotin @('not_run','fail','pass')) { $errors.Add("$id status") }
        if ($instance.verification.native -ceq 'review_required') {
            $native = $instance.native_result
            if (-not $native -or $native.status -cne 'NATIVE_OBSERVED_REVIEW_REQUIRED' -or
                $native.child_exit -ne 0 -or $native.source_created -lt 1 -or
                $native.issue_closure_eligible -cne $false -or -not $native.path -or
                $native.sha256 -cnotmatch '^[A-F0-9]{64}$') { $errors.Add("$id native-review-result") }
        }
        if ($instance.verification.source -ceq 'pass_source_only' -and
            (-not $instance.source_result -or $instance.source_result.status -cne 'PASS_SOURCE_ONLY' -or
                $instance.source_result.failed -ne 0 -or $instance.source_result.checks -lt 1 -or
                $instance.source_result.sha256 -cnotmatch '^[A-F0-9]{64}$')) { $errors.Add("$id source-result") }
        if (@($instance.classification_ids).Count -eq 0 -or
            @($instance.classification_ids | Where-Object { $_ -cnotin $expected }).Count) { $errors.Add("$id classification") }
        if ($instance.record_kind -ceq 'pattern' -and $instance.projectile_id -notlike 'PATTERN-*') {
            $errors.Add("$id pattern-id")
        }
        if ($instance.child_projectiles -is [array]) {
            foreach ($child in $instance.child_projectiles) {
                if ($child -cnotin $ids) { $errors.Add("$id dangling-child:$child") }
            }
        } elseif ($instance.child_projectiles -notlike '*待核实*') { $errors.Add("$id child-evidence") }
        if ($instance.confidence.level -cnotin @('high','medium','low') -or -not $instance.confidence.scope) {
            $errors.Add("$id confidence")
        }
        if (@($instance.evidence).Count -eq 0) { $errors.Add("$id evidence") }
        foreach ($evidence in $instance.evidence) {
            if ($evidence.sha256 -notmatch '^[A-F0-9]{64}$' -or -not $evidence.path) {
                $errors.Add("$id evidence-identity")
            }
            if ($evidence.kind -ceq 'original_resource') {
                if ($evidence.bytes -lt 1 -or -not $evidence.locator) { $errors.Add("$id resource-locator") }
            } elseif ($evidence.line -lt 1) { $errors.Add("$id evidence-line") }
        }
        if ($instance.status -ceq 'complete' -and
            ($instance.verification.native -cne 'pass' -or $instance.verification.performance -cne 'pass' -or
                -not $instance.native_evidence -or -not $instance.performance_evidence -or
                $instance.implementation_status -cne 'implemented')) { $errors.Add("$id premature-completion") }
        if ($instance.status -ceq 'complete' -and @($required | Where-Object {
                ($instance.$_ | ConvertTo-Json -Depth 8 -Compress) -like '*待核实*'
            }).Count) { $errors.Add("$id incomplete-fields") }
        $casePath = [IO.Path]::GetFullPath((Join-Path $project $instance.test_case))
        if (-not $casePath.StartsWith($PSScriptRoot + '\projectile-instances\', [StringComparison]::OrdinalIgnoreCase) -or
            -not (Test-Path -LiteralPath $casePath -PathType Leaf)) { $errors.Add("$id test-case"); continue }
        $case = Get-Content -LiteralPath $casePath -Raw | ConvertFrom-Json
        if ($case.projectile_id -cne $id -or $case.issue_id -ne $instance.issue_id -or
            $case.closure_requires -cnotcontains 'native' -or $case.closure_requires -cnotcontains 'performance' -or
            -not $case.native_acceptance -or -not $case.performance_acceptance) { $errors.Add("$id test-contract") }
        if ($instance.verification.resources -ceq 'pass_resource_only') {
            $resource = $instance.resource_result
            if (-not $resource -or $resource.status -cne 'PASS_RESOURCE_ONLY' -or
                $resource.projectile_id -cne $id -or $resource.issue_id -ne $instance.issue_id -or
                $resource.normal_exit -ne 0 -or $resource.missing_root_exit -ne 1 -or
                $resource.resources_checked -lt 1 -or $resource.issue_closure_eligible -cne $false -or
                $resource.resources_checked -ne @($instance.evidence | Where-Object kind -CEQ original_resource).Count -or
                $resource.runner_sha256 -cnotmatch '^[A-F0-9]{64}$' -or
                -not $case.resource_test -or -not $case.resource_command -or
                -not $case.resource_acceptance -or $resource.runner -cne $case.resource_test) {
                $errors.Add("$id resource-result")
            } else {
                $runner = [IO.Path]::GetFullPath((Join-Path $project $case.resource_test))
                if (-not $runner.StartsWith($PSScriptRoot + '\projectile-instances\', [StringComparison]::OrdinalIgnoreCase) -or
                    -not (Test-Path -LiteralPath $runner -PathType Leaf) -or
                    (Get-FileHash -LiteralPath $runner).Hash -cne $resource.runner_sha256) {
                    $errors.Add("$id resource-runner")
                }
            }
        }
    }
    return $errors.ToArray()
}

function Measure-Instances($Inventory) {
    return [ordered]@{
        confirmedSourceInstances=@($Inventory.instances).Count
        sourceChecksPassed=@($Inventory.instances | Where-Object { $_.verification.source -ceq 'pass_source_only' }).Count
        resourceChecksPassed=@($Inventory.instances | Where-Object { $_.verification.resources -ceq 'pass_resource_only' }).Count
        implementedInstances=@($Inventory.instances | Where-Object implementation_status -CEQ implemented).Count
        nativePassed=@($Inventory.instances | Where-Object { $_.verification.native -ceq 'pass' }).Count
        performancePassed=@($Inventory.instances | Where-Object { $_.verification.performance -ceq 'pass' }).Count
        complete=@($Inventory.instances | Where-Object status -CEQ complete).Count
    }
}

$problems = @(Find-Problems $data)
if ($SelfTest) {
    if ($problems.Count) { throw ($problems -join '; ') }
    $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
    $bad.instances[0].PSObject.Properties.Remove('motion_model')
    if (@(@(Find-Problems $bad) -like '*missing:motion_model*').Count -eq 0) { throw 'Missing-field negative control failed.' }
    $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
    $bad.instances[1].projectile_id = $bad.instances[0].projectile_id
    if (@(Find-Problems $bad) -notcontains 'duplicate-instance-id') { throw 'Duplicate-ID negative control failed.' }
    $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
    $bad.instances[0].status = 'complete'
    $bad.instances[0].verification.source = 'pass_source_only'
    if (@(@(Find-Problems $bad) -like '*premature-completion*').Count -eq 0) { throw 'Source-only closure negative control failed.' }
    $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
    $bad.classifications = @($bad.classifications | Select-Object -Skip 1)
    if (@(Find-Problems $bad) -notcontains 'classifications') { throw 'Classification omission negative control failed.' }
    $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
    $bad.instances[0].verification.source = 'pass_source_only'
    $bad.instances[0].PSObject.Properties.Remove('source_result')
    if (@(@(Find-Problems $bad) -like '*source-result*').Count -eq 0) { throw 'Missing-source-result negative control failed.' }
    $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
    $bad.instances[0].verification.performance = 'looks_good'
    if (@(@(Find-Problems $bad) -like '*status*').Count -eq 0) { throw 'Unknown-status negative control failed.' }
    $progressed = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
    $progressed.instances[0].status = 'in_progress'
    $progressed.instances[1].status = 'complete'
    $counts = Measure-Instances $progressed
    if ($counts.confirmedSourceInstances -ne @($data.instances).Count) {
        throw 'Processing status reduced the confirmed instance denominator.'
    }
    $selfTests = 8
    $resourceInstance = @($data.instances | Where-Object { $_.verification.resources -ceq 'pass_resource_only' })
    if ($resourceInstance.Count) {
        $resourceId = $resourceInstance[0].projectile_id
        $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
        ($bad.instances | Where-Object projectile_id -CEQ $resourceId).PSObject.Properties.Remove('resource_result')
        if (@(@(Find-Problems $bad) -like '*resource-result*').Count -eq 0) { throw 'Missing-resource-result negative control failed.' }
        $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
        $item = $bad.instances | Where-Object projectile_id -CEQ $resourceId
        $item.resource_result.issue_closure_eligible = $true
        if (@(@(Find-Problems $bad) -like '*resource-result*').Count -eq 0) { throw 'Resource-only closure negative control failed.' }
        $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
        $item = $bad.instances | Where-Object projectile_id -CEQ $resourceId
        $item.resource_result.runner_sha256 = '0' * 64
        if (@(@(Find-Problems $bad) -like '*resource-runner*').Count -eq 0) { throw 'Resource-runner drift negative control failed.' }
        $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
        $item = $bad.instances | Where-Object projectile_id -CEQ $resourceId
        ($item.evidence | Where-Object kind -CEQ original_resource | Select-Object -First 1).PSObject.Properties.Remove('locator')
        if (@(@(Find-Problems $bad) -like '*resource-locator*').Count -eq 0) { throw 'Resource-locator negative control failed.' }
        $selfTests += 4
    }
    $reviewInstance = @($data.instances | Where-Object { $_.verification.native -ceq 'review_required' })
    if ($reviewInstance.Count) {
        $reviewId = $reviewInstance[0].projectile_id
        $counts = Measure-Instances $data
        $withoutReview = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
        $withoutReview.instances = @($withoutReview.instances | Where-Object projectile_id -CNE $reviewId)
        if ($counts.nativePassed -ne (Measure-Instances $withoutReview).nativePassed -or
            $counts.complete -ne (Measure-Instances $withoutReview).complete) { throw 'Review-only result increased completion counts.' }
        $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
        ($bad.instances | Where-Object projectile_id -CEQ $reviewId).status = 'complete'
        if (@(@(Find-Problems $bad) -like '*premature-completion*').Count -eq 0) { throw 'Review-only closure negative control failed.' }
        $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
        ($bad.instances | Where-Object projectile_id -CEQ $reviewId).native_result.issue_closure_eligible = $true
        if (@(@(Find-Problems $bad) -like '*native-review-result*').Count -eq 0) { throw 'Review-result eligibility negative control failed.' }
        $bad = $data | ConvertTo-Json -Depth 20 | ConvertFrom-Json
        ($bad.instances | Where-Object projectile_id -CEQ $reviewId).PSObject.Properties.Remove('native_result')
        if (@(@(Find-Problems $bad) -like '*native-review-result*').Count -eq 0) { throw 'Missing-review-result negative control failed.' }
        $selfTests += 4
    }
    Write-Output "PROJECTILE-INVENTORY self-test=$selfTests/0"
    return
}
$covered = @($data.instances.classification_ids | Select-Object -Unique)
$classificationProgress = @(foreach ($classification in $data.classifications) {
    $instances = @($data.instances | Where-Object { $_.classification_ids -ccontains $classification.id })
    [ordered]@{classification_id=$classification.id;discoveredExamples=$instances.Count
        sourceChecksPassed=@($instances | Where-Object { $_.verification.source -ceq 'pass_source_only' }).Count
        resourceChecksPassed=@($instances | Where-Object { $_.verification.resources -ceq 'pass_resource_only' }).Count
        nativePassed=@($instances | Where-Object { $_.verification.native -ceq 'pass' }).Count
        performancePassed=@($instances | Where-Object { $_.verification.performance -ceq 'pass' }).Count
        status=$(if ($instances.Count) {'partial_inventory'} else {'uninvestigated'})
        classificationAssignment=$data.classification_assignment_status;exhaustive=$false}
})
$completeFields = @(foreach ($instance in $data.instances) {
    $known = @($required | Where-Object {
        $text = $instance.$_ | ConvertTo-Json -Depth 8 -Compress
        $null -ne $instance.$_ -and $text -notlike '*待核实*'
    }).Count
    [ordered]@{projectile_id=$instance.projectile_id;fieldsWithNoUnknownMarker=$known;requiredFields=20}
})
$counts = Measure-Instances $data
$report = [ordered]@{schema=1;status=$(if ($problems.Count) {'FAIL_SCHEMA'} else {'PASS_SCHEMA'})
    inventorySha256=(Get-FileHash -LiteralPath $path).Hash;errors=$problems
    classifications=55;classificationsWithDiscoveredExamples=$covered.Count;classificationsFullyInventoried=0
    classificationsPending=@($expected | Where-Object { $_ -cnotin $covered });classificationProgress=$classificationProgress
    confirmedSourceInstances=$counts.confirmedSourceInstances
    sourceChecksPassed=$counts.sourceChecksPassed;resourceChecksPassed=$counts.resourceChecksPassed
    implementedInstances=$counts.implementedInstances
    nativePassed=$counts.nativePassed;performancePassed=$counts.performancePassed;complete=$counts.complete
    unverifiedCandidates=$data.unverified_candidates.Count;syntheticDiagnosticsExcluded=$data.diagnostic_cases.Count
    fieldCompleteness=$completeFields;fullGameDenominatorKnown=$data.classification_complete
    boundary='Counts describe this partial inventory only. Classification assignments remain provisional. A class with one discovered example is not fully inventoried. Field marker counts are not semantic verification. Source identity/syntax and resource-only checks cannot close native/performance issues.'}
if ($Out) {
    $outPath = [IO.Path]::GetFullPath($Out)
    if (-not $outPath.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase) -or
        (Test-Path -LiteralPath $outPath)) { throw 'Report must be a fresh build file.' }
    $ancestor = Get-Item -LiteralPath (Split-Path $outPath -Parent)
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
        $ancestor = $ancestor.Parent
    }
    $report | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $outPath -Encoding utf8NoBOM
}
$report | ConvertTo-Json -Depth 7
if ($problems.Count) { exit 1 }
