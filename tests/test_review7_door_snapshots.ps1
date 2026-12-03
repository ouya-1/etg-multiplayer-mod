#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceRevision = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-review7-door-'
$result = [ordered]@{
    status = 'INCOMPLETE'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision
    runs = $run.Runs; cleanup = 'NOT_RUN'
    nativeExecution = $false; networkExecution = $false
    boundary = 'Actual door state handler, apply queue, requester debit, request retry, rat refund and codec; existing DoorStateReplay fixture substitutes scene objects, physical unlock, transport and snapshot publication. No Harmony installation, Unity, Steam or native key-debit execution.'
}
$failure = $null
try {
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $assembly)
    }
    function Read-Product([string]$File) {
        if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $sourceRoot $File)) }
        $lines = @(& git -C (Split-Path -Parent $sourceRoot) show "${SourceRevision}:src/$File")
        if ($LASTEXITCODE -ne 0) { throw "Cannot read ${SourceRevision}:src/$File" }
        return $lines -join [Environment]::NewLine
    }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product 'EtgMultiplayerDoorLock.cs'))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw 'Door product parse failed.' }
    $declarations = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($declarations.Count -ne 1) { throw 'Expected one door plugin declaration.' }
    $declaration = $declarations[0]
    $first = @($declaration.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'DoorLockInteractRange'
    })
    $last = @($declaration.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'LocalDoorSlot'
    })
    if ($first.Count -ne 1 -or $last.Count -ne 1) { throw 'Door declaration range is ambiguous.' }
    $fields = @($declaration.Members | Where-Object {
        $_.SpanStart -ge $first[0].SpanStart -and $_.SpanStart -lt $last[0].SpanStart
    } | ForEach-Object { $_.ToFullString() })
    $reservation = $declaration.Members.Identifier.ValueText -ccontains 'SettleDoorKey'
    $names = @('HandleDoorLockState', 'TakePendingDoorRequest', 'TickDoorLock',
        'TickDoorLockRequests', 'DoorLockSceneReady', 'TryApplyDoorState', 'DrainDoorStates',
        'ClearDoorLockState', 'HandleDoorLockRequest', 'ApplyDoorLockRequest', 'CollectDoorSnapshotTargets',
        'CollectDoorSnapshotTargetsInto', 'ReplayDoorLockSnapshotsTo', 'PublishSnapshotFor',
        'TryRefundRatKey', 'RatRejectRefundFlags', 'TryRelockRatDoor')
    if ($reservation) { $names += 'SettleDoorKey', 'SendDoorLockRequest', 'BuildDoorRequest' }
    else { $names += 'ChargeDoorKey' }
    if ($declaration.Members.Identifier.ValueText -ccontains 'RebuildDoorIndex') {
        $names += 'RebuildDoorIndex', 'DoorIndexIsCurrent', 'IndexDoorLock', 'DoorInIndexScene'
    }
    if ($declaration.Members.Identifier.ValueText -ccontains 'DoorMissDetails') {
        $names += 'DoorMissDetails'
    }
    $methods = foreach ($name in $names) {
        $members = @($declaration.Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($members.Count -ne 1) { throw "Expected one door method: $name" }
        $members[0].ToFullString()
    }
    $template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'DoorStateReplayTests.cs'))
    $generated = $template.Replace('// SOURCE_DECLARATIONS', ($fields -join "`n")).Replace('// SOURCE_METHODS', ($methods -join "`n"))
    $generatedPath = Join-Path $run.Scratch 'DoorStateReplay.cs'
    $sources = [Collections.Generic.List[string]]::new()
    $sources.Add($generatedPath)
    [IO.File]::WriteAllText($generatedPath, $generated)
    foreach ($file in @('EtgMultiplayerDoorLockWire.cs', 'EtgMultiplayerTransactionLedger.cs')) {
        $path = Join-Path $run.Scratch $file
        $sources.Add($path)
        [IO.File]::WriteAllText($path, (Read-Product $file))
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $run.Scratch 'DoorStateReplay.exe'
    $framework = Split-Path -Parent $compiler
    $arguments = @('-noconfig', '-nologo', '-utf8output', '-langversion:5',
        "-r:$(Join-Path $framework 'System.dll')", "-r:$(Join-Path $framework 'System.Core.dll')", "-out:$executable")
    $arguments += $sources.ToArray()
    if ($reservation) { $arguments += '-define:DOOR_KEY_RESERVATION' }
    $compile = Invoke-OfflineFixtureProcess $run $compiler $arguments 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Door fixture compile failed.' }
    $test = Invoke-OfflineFixtureProcess $run $executable @() 'test'
    Write-Output $test.Text
    if ($test.Text -match 'PASS checks=(\d+)') { $result.checks = [int]$Matches[1] }
    if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'PASS checks=\d+') { throw 'Door fixture assertions failed.' }
    $result.status = 'PASS_OFFLINE'
} catch {
    $result.status = 'FAILED'
    $result.error = $_.Exception.Message
    $failure = $_
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupReason = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8NoBOM
    Write-Output "REVIEW7_DOOR_OUTPUT=$($run.Output)"
}
if ($null -ne $failure) { Write-Error $failure; exit 1 }
