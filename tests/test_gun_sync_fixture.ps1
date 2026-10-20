#requires -Version 7.0
[CmdletBinding()]
param([switch]$SkipCompile)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$passed = [Collections.Generic.List[string]]::new()
function Check([bool]$Condition, [string]$Name) {
    if (-not $Condition) { throw "FAIL $Name" }
    $passed.Add($Name)
}
function Reject([scriptblock]$Action, [string]$Name) {
    $rejected = $false
    try { $null = & $Action } catch { $rejected = $true }
    Check $rejected $Name
}
$runner = Join-Path $PSScriptRoot 'run_gun_sync_fixture.ps1'
$analysis = Join-Path $PSScriptRoot 'analyze_gun_sync_fixture.ps1'
$catalog = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'gun-sync\cases.json') -Raw | ConvertFrom-Json -Depth 40
$spec = Get-Content -LiteralPath (Join-Path $project 'docs\current\gun-sync-discovery-20261017\audit-spec.json') -Raw |
    ConvertFrom-Json -Depth 40
$expected = @($spec.issues | ForEach-Object cases | ForEach-Object id | Sort-Object)
$actual = @($catalog.cases | ForEach-Object id | Sort-Object)
Check ($catalog.schema -eq 1 -and $actual.Count -eq 41) 'catalog schema and 41 named cases'
Check (@(Compare-Object $expected $actual).Count -eq 0) 'no discovered named case omitted or invented'
Check (@($actual | Sort-Object -Unique).Count -eq $actual.Count) 'unique case ids'
Check (@($catalog.cases.issue | Sort-Object -Unique).Count -eq 21) '21 independent issue bindings'
$cards = Get-Content -LiteralPath (Join-Path $project 'docs\current\gun-discovery-20261016-resources.json') -Raw |
    ConvertFrom-Json -Depth 100
$known = [Collections.Generic.HashSet[int]]::new()
foreach ($card in $cards.cards) { $null = $known.Add([int]$card.id) }
$admissions = 0
foreach ($case in $catalog.cases) {
    Check ($case.issue -ge 215 -and $case.issue -le 235 -and $case.gunIds.Count -gt 0) "issue and guns $($case.id)"
    Check ('default' -cin $case.variants) "default action $($case.id)"
    Check (@($case.variants | Sort-Object -Unique).Count -eq $case.variants.Count) "unique variants $($case.id)"
    foreach ($id in $case.gunIds) {
        Check ($known.Contains([int]$id)) "resource exists $($case.id)/$id"
        $result = & $runner -CaseId $case.id -GunId $id -Owner $case.ownerRoles[0] -ValidateOnly
        Check ($result.status -ceq 'INPUT_VALIDATED_NOT_RUN' -and -not $result.nativeUnityExecution) "admit $($case.id)/$id"
        $admissions++
    }
    foreach ($binding in $case.variantBindings) {
        $owner = $case.ownerRoles[-1]
        $result = & $runner -CaseId $case.id -GunId $binding.gunId -Variant $binding.variant -Owner $owner -ValidateOnly
        Check ($result.variant -ceq $binding.variant -and $result.owner -ceq $owner) "variant $($case.id)/$($binding.gunId)/$($binding.variant)"
        $admissions++
    }
    $bindingKeys = @($case.variantBindings | ForEach-Object { "$($_.gunId)/$($_.variant)" })
    Check (@($bindingKeys | Sort-Object -Unique).Count -eq $bindingKeys.Count) "unique gun/variant bindings $($case.id)"
}
Reject { & $runner -CaseId 'gun-sync/not-a-case' -ValidateOnly } 'reject unknown case'
Reject { & $runner -GunId -1 -ValidateOnly } 'reject unknown gun'
Reject { & $runner -Variant 'not-a-variant' -ValidateOnly } 'reject unknown variant'
Reject { & $runner -GunId 734 -CaseId 'gun-sync/cycle-magazine' -ValidateOnly } 'reject unrelated gun'
Reject { & $runner -ValidateOnly -LaunchGame } 'reject mixed modes'
Reject { & $runner -LaunchGame } 'reject native run without candidate identity'
Reject { & $runner -CompileOnly -OutputDirectory $project } 'reject output outside build'
Reject { & $runner -EnemyGuid '../not-a-guid' -ValidateOnly } 'reject malformed enemy input'
Reject { & $runner -EnemyGuid '01972dee89fc4404a5c408d50007dad5' -ValidateOnly } 'reject enemy selector on player case'
Reject { & $runner -CaseId 'gun-sync/atlas-synergy' -GunId 8 -Variant 'to-649' -ValidateOnly } 'reject variant belonging to another gun'
$enemyCase = @($catalog.cases | Where-Object id -CEQ 'gun-sync/enemy-gun-events')[0]
Reject { & $runner -CaseId $enemyCase.id -GunId $enemyCase.gunIds[0] -Owner B -ValidateOnly } 'reject client-owned enemy authority'

. $analysis -FunctionsOnly
Check ($null -eq (Get-GunFixturePercentiles @())) 'empty timings stay missing'
$q = Get-GunFixturePercentiles @(1,2,3,4,5,6,7,8,9,10)
Check ($q.samples -eq 10 -and $q.p50 -eq 5 -and $q.p95 -eq 10 -and $q.max -eq 10) 'nearest-rank percentiles'
Reject { Get-GunFixturePercentiles @([double]::NaN) } 'reject NaN timing'
Reject { Get-GunFixturePercentiles @([double]::PositiveInfinity) } 'reject infinite timing'
Reject { Get-GunFixturePercentiles @(-1) } 'reject negative timing'
Reject { Convert-GunFixtureNumber 'missing' } 'reject malformed timing'
$request = [pscustomobject]@{runId='synthetic-control'; caseId='gun-sync/cycle-magazine'; issue=215;
    gunId=38; variant='default'; ownerRole='A'; candidateSha256=('A'*64); fixtureSha256=('B'*64)}
function New-ControlReceipt([string]$Role) {
    $row = [ordered]@{}
    foreach ($property in $request.PSObject.Properties) { $row[$property.Name] = $property.Value }
    $row.role=$Role; $row.nativeUnityExecution=$true; $row.status='OBSERVED_REVIEW_REQUIRED'
    $row.frameRows=10; $row.sampleSeconds=1; $row.observationDrops=0; $row.inputRestored=$true
    $row.productAcceptance=$false
    return [pscustomobject]$row
}
$a = New-ControlReceipt A
$b = New-ControlReceipt B
Check (@(Get-GunFixtureReceiptErrors $request @($a,$b)).Count -eq 0) 'matching synthetic receipt control (not native evidence)'
Check (@(Get-GunFixtureReceiptErrors $request @($a)).Count -gt 0) 'missing peer is incomplete'
$b.frameRows = 0
Check ('ZERO_SAMPLE_B' -in @(Get-GunFixtureReceiptErrors $request @($a,$b))) 'zero sample is incomplete'
$b = New-ControlReceipt B
$b.runId='different-run'
Check ('IDENTITY_B_runId' -in @(Get-GunFixtureReceiptErrors $request @($a,$b))) 'cross-run receipt rejected'
$b = New-ControlReceipt B
$b.nativeUnityExecution=$false
Check ('NOT_NATIVE_B' -in @(Get-GunFixtureReceiptErrors $request @($a,$b))) 'offline receipt is not native'
$b = New-ControlReceipt B
$b.productAcceptance=$true
Check ('UNSUPPORTED_PASS_CLAIM_B' -in @(Get-GunFixtureReceiptErrors $request @($a,$b))) 'fixture cannot claim product acceptance'
$source = @([pscustomobject]@{stage='send';packetHash='a';utcTicks=1000000},
    [pscustomobject]@{stage='send';packetHash='b';utcTicks=2000000})
$receiver = @([pscustomobject]@{stage='receive';packetHash='a';utcTicks=1200000},
    [pscustomobject]@{stage='receive';packetHash='a';utcTicks=1300000},
    [pscustomobject]@{stage='receive';packetHash='b';utcTicks=2400000},
    [pscustomobject]@{stage='receive';packetHash='unrelated';utcTicks=2400000})
$delay = Get-GunFixtureWireDelay $source $receiver
Check ($delay.samples -eq 2 -and $delay.p50 -eq 20 -and $delay.max -eq 40) 'wire delay matches identity and deduplicates'
Check ($null -eq (Get-GunFixtureWireDelay $source @())) 'missing packet pairs do not become zero delay'
$parseErrors = @()
foreach ($file in @($runner,$analysis,$PSCommandPath)) {
    $tokens = $null
    $errors = $null
    $null = [Management.Automation.Language.Parser]::ParseFile($file,[ref]$tokens,[ref]$errors)
    $parseErrors += $errors
}
Check ($parseErrors.Count -eq 0) 'PowerShell 7 syntax'
$compileRun = $null
if (-not $SkipCompile) {
    $compileRun = Join-Path $project ('build\gun-sync-check-' + [guid]::NewGuid().ToString('N'))
    & $runner -CompileOnly -OutputDirectory $compileRun
    $result = Get-Content -LiteralPath (Join-Path $compileRun 'run-result.json') -Raw | ConvertFrom-Json
    $cleanup = Get-Content -LiteralPath (Join-Path $compileRun 'cleanup.json') -Raw | ConvertFrom-Json
    Check ($result.status -ceq 'COMPILED_NOT_RUN' -and -not $result.nativeUnityExecution) 'C# 5 native-reference compile only'
    Check ($cleanup.status -ceq 'CLEANED' -and -not (Test-Path -LiteralPath (Join-Path $compileRun 'compiled'))) 'immediate generated binary cleanup'
}
[pscustomobject]@{status='OFFLINE_FIXTURE_CHECKS_PASSED'; checks=$passed.Count; admissions=$admissions;
    compileRun=$compileRun; nativeUnityExecution=$false; productAcceptance=$false; checksRun=@($passed.ToArray())} |
    ConvertTo-Json -Depth 5
