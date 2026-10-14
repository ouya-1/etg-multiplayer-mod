#requires -Version 7.0
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$path = Join-Path $PSScriptRoot 'test_projectile_case.ps1'
$tokens = $null
$errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($path, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw 'Projectile case runner has parse errors.' }
$tries = @($ast.FindAll({
    param($node)
    $node -is [Management.Automation.Language.TryStatementAst] -and $null -ne $node.Finally -and
        @($node.Body.FindAll({
            param($child)
            $child -is [Management.Automation.Language.StringConstantExpressionAst] -and
                $child.Value -ceq 'test_projectile_motion.ps1'
        }, $true)).Count -eq 1
}, $true))
if ($tries.Count -ne 1) { throw 'Expected one offline child cleanup boundary.' }
$block = $tries[0].Finally
$allowed = @('Test-Path','Join-Path','Get-Content','ConvertFrom-Json','Get-Date','ConvertTo-Json','Set-Content')
foreach ($command in $block.FindAll({
    param($node)
    $node -is [Management.Automation.Language.CommandAst]
}, $true)) {
    if ($command.GetCommandName() -cnotin $allowed) {
        throw "Unexpected operation in receipt-only wrapper: $($command.GetCommandName())"
    }
}
$run = [scriptblock]::Create('& ' + $block.Extent.Text)
$Out = Join-Path (Split-Path $PSScriptRoot -Parent) 'build/receipt-memory-only'
$script:caseRoot = $Out
$script:childPath = Join-Path $Out 'result.json'
$script:receiptPath = Join-Path $Out 'case-result.json'
$script:writes = [Collections.Generic.List[string]]::new()

# Execute the actual finally block with only its filesystem boundary replaced.
function Test-Path {
    param([string]$LiteralPath, [string]$PathType)
    if ($LiteralPath -ceq $script:caseRoot) { return $true }
    if ($LiteralPath -ceq $script:childPath) { return $script:childExists }
    throw "Unexpected path query: $LiteralPath"
}
function Get-Content {
    param([string]$LiteralPath, [switch]$Raw)
    if ($LiteralPath -cne $script:childPath -or -not $Raw) { throw 'Unexpected receipt read.' }
    return $script:childJson
}
function Set-Content {
    param([string]$LiteralPath, [string]$Encoding, [Parameter(ValueFromPipeline)][string]$Value)
    process {
        if ($LiteralPath -cne $script:receiptPath -or $Encoding -cne 'utf8NoBOM') {
            throw 'Unexpected receipt write.'
        }
        $script:writes.Add($Value)
    }
}

$cases = @(
    @{name='cleaned-child';exists=$true;json='{"cleanup":{"status":"CLEANED","beforeBytes":50,"afterBytes":10}}';expected='CLEANED'},
    @{name='blocked-child-not-retried';exists=$true;json='{"cleanup":{"status":"BLOCKED","beforeBytes":50,"afterBytes":50,"error":"policy"}}';expected='BLOCKED'},
    @{name='missing-child';exists=$false;json=$null;expected='UNVERIFIED'},
    @{name='missing-cleanup';exists=$true;json='{"status":"FAIL"}';expected='UNVERIFIED'},
    @{name='malformed-child';exists=$true;json='{broken';expected='UNVERIFIED'}
)
foreach ($case in $cases) {
    $script:childExists = $case.exists
    $script:childJson = $case.json
    $script:writes.Clear()
    $receipt = [ordered]@{status='FAIL_SOURCE'}
    & $run
    if ($script:writes.Count -ne 1) { throw "$($case.name): expected one wrapper receipt." }
    $written = $script:writes[0] | ConvertFrom-Json
    if ($written.status -cne 'FAIL_SOURCE' -or $written.cleanup.status -cne $case.expected) {
        throw "$($case.name): child outcome or cleanup status was replaced."
    }
    if ($case.expected -cne 'UNVERIFIED') {
        $original = $case.json | ConvertFrom-Json
        if (($written.cleanup | ConvertTo-Json -Compress) -cne ($original.cleanup | ConvertTo-Json -Compress)) {
            throw "$($case.name): child cleanup evidence was changed."
        }
    }
    Write-Output "PASS $($case.name)"
}
Write-Output "PROJECTILE_CASE_RECEIPT checks=$($cases.Count) failures=0 filesystemWrites=0 deletions=0 childProcesses=0"
