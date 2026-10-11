param(
    [Parameter(Mandatory=$true)][ValidateCount(3,3)][string[]]$RunDirectories,
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$runRoot = [IO.Path]::GetFullPath((Join-Path $project 'build\four-player')) + '\'
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $project ('build\next-round\r1-repeatability-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + '\'
if (-not $output.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase)) { throw 'Audit output must stay under build/next-round.' }
if (Test-Path -LiteralPath $output) { throw "Existing audit preserved: $output" }
$null = New-Item -ItemType Directory -Path $output
$rows = New-Object 'System.Collections.Generic.List[object]'
$inputs = New-Object 'System.Collections.Generic.List[string]'
$failures = New-Object 'System.Collections.Generic.List[string]'
$layout = ''
$referenceInputs = @()
$seed = $null
$seen = @{}
try {
    foreach ($path in $RunDirectories) {
        $run = [IO.Path]::GetFullPath($path)
        if (-not $run.StartsWith($runRoot,[StringComparison]::OrdinalIgnoreCase) -or $seen.ContainsKey($run)) {
            throw "Non-workspace or duplicate run: $run"
        }
        $seen[$run] = $true
        $resultPath = Join-Path $run 'result.json'
        $parameterPath = Join-Path $run 'inputs\parameters.json'
        $candidatePath = Join-Path $run 'inputs\candidate-manifest.csv'
        $inputs.Add($resultPath); $inputs.Add($parameterPath); $inputs.Add($candidatePath)
        $result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
        $parameters = Get-Content -LiteralPath $parameterPath -Raw | ConvertFrom-Json
        $candidate = @(Import-Csv -LiteralPath $candidatePath | Sort-Object Item | Select-Object Item,SHA256)
        if ($referenceInputs.Count -eq 0) { $referenceInputs=$candidate; $seed=$parameters.seed }
        if (@(Compare-Object $referenceInputs $candidate -Property Item,SHA256).Count) { $failures.Add("Input or binary changed: $run") }
        if ($parameters.seed -ne $seed -or $parameters.layout -ne 'groups' -or $parameters.roles -ne 4 -or
            $parameters.caseSet -ne 'facility') { $failures.Add("Not an identical four-role groups facility run: $run") }
        if ($result.infraResult -ne 'PASS' -or -not $result.gameLaunched -or -not $result.protectedInputsUnchanged -or
            $result.automaticRetries -ne 0 -or @($result.roles).Count -ne 4) { $failures.Add("Invalid run result: $run") }
        foreach ($role in @('A','B','C','D')) {
            $summaryPath = Join-Path $run "$role\dungeon-$role.tsv"
            $inputs.Add($summaryPath)
            $summary = @(Import-Csv -LiteralPath $summaryPath -Delimiter "`t")
            if ($summary.Count -ne 1 -or $summary[0].role -ne $role) { throw "Malformed independent role summary: $summaryPath" }
            $s = $summary[0]
            if (-not $layout) { $layout = $s.layoutHash }
            $valid = $s.layoutHash -eq $layout -and $s.rooms -eq '15' -and $s.facility -eq 'valid'
            if (-not $valid) { $failures.Add("Layout mismatch: $summaryPath") }
            $roleResult = @($result.roles | Where-Object role -eq $role)
            if ($roleResult.Count -ne 1 -or $roleResult[0].infraResult -ne 'PASS') { $failures.Add("Missing/failed role: $run/$role") }
            $rows.Add([pscustomobject]@{run=(Split-Path -Leaf $run); role=$role; infraResult=$(if ($valid) {'PASS'} else {'INVALID'})
                productResult=$roleResult[0].productResult; rooms=$s.rooms; layoutHash=$s.layoutHash
                wallSeconds=([datetime]$result.ended-[datetime]$result.started).TotalSeconds; evidence=$summaryPath})
        }
    }
}
catch { $failures.Add($_.Exception.Message) }
$rows | Export-Csv -LiteralPath (Join-Path $output 'roles.csv') -NoTypeInformation -Encoding UTF8
$inputs | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $output 'inputs.csv') -NoTypeInformation -Encoding UTF8
[pscustomobject]@{schema=1; acceptance='R1-M01'; infraResult=$(if ($failures.Count -eq 0 -and $rows.Count -eq 12) {'PASS'} else {'INVALID'})
    productResult='NOT_RUN'; auditedRoleRuns=$rows.Count; layoutHash=$layout; seed=$seed; reasons=@($failures)
    scope='Identical binary/input manifests and actual cell/connection hashes for three fresh four-role facility runs.'} |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding UTF8
Get-Content -LiteralPath (Join-Path $output 'result.json')
Write-Output "R1_REPEATABILITY_AUDIT $output"
if ($failures.Count -or $rows.Count -ne 12) { exit 2 }
