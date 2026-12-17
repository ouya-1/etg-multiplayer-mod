param([string]$OutputRoot, [string]$ProductPath)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputRoot) { $OutputRoot = Join-Path $project 'build' }
$out = Join-Path $OutputRoot ('probe-recovery-contract-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$runner = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors | Out-String) }
$definitions = @($ast.FindAll({
    param($node)
    $node -is [Management.Automation.Language.FunctionDefinitionAst] -and
        $node.Name -ceq 'Assert-ProbeRecoveryCompletionEvidence'
}, $true))
if ($definitions.Count -ne 1) { throw 'Expected one actual runner receipt validator.' }
. ([scriptblock]::Create($definitions[0].Extent.Text))
$results = [Collections.Generic.List[object]]::new()
function New-Receipt([string]$Role) {
    [pscustomobject]@{
        status='PASS'; role=$Role; scope='controlled-same-player-journal-not-process-restart'
        inventoryObservation='GunInventory.DestroyAllGuns-inside-client-journal-restore'
        nativeUnityExecution=$true; controlledSetup=$true; samePlayer=$true; cycles=2; error=$null
        inventoryRestores=$(if($Role -ceq 'B'){2}else{0}); journalRestores=$(if($Role -ceq 'B'){2}else{0})
        healthCallbacks=$(if($Role -ceq 'B'){4}else{0}); reentries=$(if($Role -ceq 'B'){4}else{0})
        oldAckChecks=$(if($Role -ceq 'B'){1}else{0})
        nonces=@('8e203f6f03ac4a9abc9ae02c0d739211','78fd93b10daa4592a32f514dbe4ccad1')
    }
}
function Test-Receipt([string]$Name, [string]$Role, [scriptblock]$Change, [bool]$Reject) {
    $receipt = New-Receipt $Role
    if ($Change) { & $Change $receipt }
    $rejected = $false; $reason = ''
    try { Assert-ProbeRecoveryCompletionEvidence -Evidence $receipt -Role $Role }
    catch { $rejected = $true; $reason = $_.Exception.Message }
    $results.Add([pscustomobject]@{name=$Name; passed=($rejected -eq $Reject); rejected=$rejected; reason=$reason})
}
Test-Receipt 'host' 'A' $null $false
Test-Receipt 'client' 'B' $null $false
Test-Receipt 'status' 'B' {param($r) $r.status='INCOMPLETE'} $true
Test-Receipt 'role' 'B' {param($r) $r.role='A'} $true
Test-Receipt 'scope' 'B' {param($r) $r.scope='process-restart'} $true
Test-Receipt 'missing-inventory-boundary' 'B' {param($r) $r.PSObject.Properties.Remove('inventoryObservation')} $true
Test-Receipt 'wrong-inventory-boundary' 'B' {param($r) $r.inventoryObservation='fixture-counter'} $true
Test-Receipt 'native-false' 'B' {param($r) $r.nativeUnityExecution=$false} $true
Test-Receipt 'native-string' 'B' {param($r) $r.nativeUnityExecution='true'} $true
Test-Receipt 'setup-false' 'B' {param($r) $r.controlledSetup=$false} $true
Test-Receipt 'setup-string' 'B' {param($r) $r.controlledSetup='true'} $true
Test-Receipt 'new-player' 'B' {param($r) $r.samePlayer=$false} $true
Test-Receipt 'player-string' 'B' {param($r) $r.samePlayer='true'} $true
Test-Receipt 'one-cycle' 'B' {param($r) $r.cycles=1} $true
Test-Receipt 'hook-error' 'B' {param($r) $r.error='native hook failed'} $true
Test-Receipt 'missing-nonce' 'B' {param($r) $r.nonces=@($r.nonces[0])} $true
Test-Receipt 'duplicate-nonce' 'B' {param($r) $r.nonces[1]=$r.nonces[0]} $true
Test-Receipt 'empty-nonce' 'B' {param($r) $r.nonces[0]=[guid]::Empty.ToString('N')} $true
Test-Receipt 'malformed-nonce' 'B' {param($r) $r.nonces[0]='invalid'} $true
Test-Receipt 'inventory-repeat' 'B' {param($r) $r.inventoryRestores=3} $true
Test-Receipt 'journal-skipped' 'B' {param($r) $r.journalRestores=1} $true
Test-Receipt 'no-callbacks' 'B' {param($r) $r.healthCallbacks=0; $r.reentries=0} $true
Test-Receipt 'missing-reentry' 'B' {param($r) $r.reentries=0} $true
Test-Receipt 'missing-old-ack' 'B' {param($r) $r.oldAckChecks=0} $true
Test-Receipt 'host-client-count' 'A' {param($r) $r.inventoryRestores=1} $true
$fieldContract = $null
if ($ProductPath) {
    $ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
    $probe = Join-Path $PSScriptRoot 'RealPlayRecoveryCompletion.cs'
    foreach ($name in @('Microsoft.CodeAnalysis.CSharp', 'Microsoft.CodeAnalysis', 'Mono.Cecil')) {
        Add-Type -Path (Join-Path $project "tools/sync_audit/bin/Debug/net8.0/$name.dll")
    }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($probe))
    $declarations = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and
            $_.Identifier.ValueText -ceq 'RecoveryProbeManagedFields'
    })
    if ($declarations.Count -ne 1) { throw 'Expected one probe managed field contract.' }
    $expressions = @($declarations[0].Initializer.Value.Initializer.Expressions)
    $fields = @(foreach ($expression in $expressions) {
        if ($expression -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax] -or
            $expression.Token.Value -isnot [string]) { throw 'Probe field names must be literal strings.' }
        $expression.Token.ValueText
    })
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($ProductPath)
    try {
        $type = $assembly.MainModule.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        if ($null -eq $type) { throw 'Product plugin type is missing.' }
        $actual = @($type.Fields.Name)
        $missing = @(foreach ($field in $fields) {
            $props = @($type.Properties | Where-Object { $_.Name -ceq $field -and $_.GetMethod -and !$_.GetMethod.IsStatic -and !$_.SetMethod -and !$_.Parameters.Count })
            $members = @($type.Fields | Where-Object { $_.Name -ceq $field -and !$_.IsStatic })
            if (($members.Count + $props.Count) -ne 1) { $field }
        })
        $results.Add([pscustomobject]@{
            name='actual-dll-managed-fields'; passed=($fields.Count -eq 9 -and @($fields|Sort-Object -Unique).Count -eq 9 -and $missing.Count -eq 0)
            rejected=$false; reason=($missing -join ',')
        })
        foreach ($obsolete in @('nextRescueSequence','nextLocalShotSequence','localMeshSequence')) {
            $results.Add([pscustomobject]@{
                name="reject-obsolete-field-$obsolete"; passed=($obsolete -cnotin $actual)
                rejected=($obsolete -cnotin $actual); reason='Exact product metadata, no Unity execution.'
            })
        }
    }
    finally { $assembly.Dispose() }
    Copy-Item -LiteralPath $probe -Destination $out
    $fieldContract = [ordered]@{
        product=$ProductPath; productHash=(Get-FileHash -LiteralPath $ProductPath).Hash
        probeHash=(Get-FileHash -LiteralPath $probe).Hash; fields=$fields
    }
}
Copy-Item -LiteralPath $runner -Destination $out
Copy-Item -LiteralPath $PSCommandPath -Destination $out
$result = [ordered]@{
    status=$(if(@($results | Where-Object { -not $_.passed }).Count){'FAIL'}else{'PASS_OFFLINE_RECEIPT_CONTRACT'})
    nativeUnityExecution=$false; checks=$results.Count; cases=@($results)
    runnerHash=(Get-FileHash -LiteralPath $runner).Hash
    testHash=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    fieldContract=$fieldContract
}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "$($result.status) checks=$($results.Count) $out"
if ($result.status -eq 'FAIL') { throw 'Recovery completion receipt contract failed.' }
