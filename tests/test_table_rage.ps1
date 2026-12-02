param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$NativeSourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$AssemblyPath = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\EtG_Data\Managed\Assembly-CSharp.dll',
    [switch]$CompileOnly
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$nativeRoot = (Resolve-Path -LiteralPath $NativeSourceDirectory).Path
$offlineFixture = Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1'
. $offlineFixture
$run = New-OfflineFixture $OutputDirectory 'etgm-table-rage-r12-'
$output = $run.Output
$scratch = $run.Scratch
$failure = $null
$cleanup = 'NOT_ATTEMPTED'
$metadata = [Collections.Generic.List[string]]::new()
try {
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Get-Tree([string]$Path) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq ([Microsoft.CodeAnalysis.DiagnosticSeverity]::Error))
    if ($errors.Count) { throw "Source parse failed: $Path" }
    $tree
}

function Get-Method([string]$Path, [string]$TypeName, [string]$Name, [string]$ParameterType = $null) {
    $tree = Get-Tree $Path
    $matches = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -eq $Name -and $_.Parent.Identifier.ValueText -eq $TypeName -and
        ([string]::IsNullOrEmpty($ParameterType) -or ($_.ParameterList.Parameters.Count -eq 1 -and $_.ParameterList.Parameters[0].Type.ToString() -eq $ParameterType))
    })
    if ($matches.Count -ne 1) { throw "Method selection failed: $TypeName.$Name($ParameterType), count=$($matches.Count)." }
    $matches[0].ToFullString()
}

function Rename-Declaration([string]$Member, [string]$From, [string]$To) {
    $pattern = '(?m)(\b' + [regex]::Escape($From) + '\s*\()'
    ([regex]$pattern).Replace($Member, $To + '(', 1)
}

$decompiledCover = Join-Path $nativeRoot 'FlippableCover.cs'
$decompiledRage = Join-Path $nativeRoot 'TableFlipItem.cs'
$coverMembers = @(
    (Rename-Declaration (Get-Method $decompiledCover 'FlippableCover' 'Flip' 'DungeonData.Direction') 'Flip' 'NativeFlip'),
    (Rename-Declaration (Get-Method $decompiledCover 'FlippableCover' 'Flip' 'SpeculativeRigidbody') 'Flip' 'NativeFlip'),
    (Get-Method $decompiledCover 'FlippableCover' 'FlipCompleted'),
    (Get-Method $decompiledCover 'FlippableCover' 'Interact')
) -join "`r`n"
$itemMembers = @(
    (Get-Method $decompiledRage 'TableFlipItem' 'Pickup'),
    (Rename-Declaration (Get-Method $decompiledRage 'TableFlipItem' 'DoEffect') 'DoEffect' 'NativeDoEffect'),
    (Rename-Declaration (Get-Method $decompiledRage 'TableFlipItem' 'DoEffectCompleted') 'DoEffectCompleted' 'NativeDoEffectCompleted'),
    (Rename-Declaration (Get-Method $decompiledRage 'TableFlipItem' 'HandleRageEffect') 'HandleRageEffect' 'NativeHandleRageEffect'),
    (Get-Method $decompiledRage 'TableFlipItem' 'HandleRageCooldown'),
    (Rename-Declaration (Get-Method $decompiledRage 'TableFlipItem' 'HandleTableFlocking') 'HandleTableFlocking' 'NativeHandleTableFlocking')
) -join "`r`n"
$environmentPath = Join-Path $sourceRoot 'EtgMultiplayerEnvironment.cs'
$environmentNames = @(
    'TablePlayerFlipPrefix', 'TablePlayerFlipFinalizer', 'TableFlipPrefix', 'TableFlipPostfix',
    'PublishTableFlip', 'HandleTableFlip', 'TryApplyTableFlip', 'ApplyEnvironmentFlipRequest',
    'SendEnvironmentFlipRequest', 'BuildEnvironmentFlipRequestPacket', 'TableId', 'IsEnvironmentDirection',
    'SendTablePushReport', 'HandleClientTablePush', 'TableWorldPosition', 'MoveTableToWorldPosition', 'TablePushInReach'
)
$environmentMembers = [Collections.Generic.List[string]]::new()
foreach ($name in $environmentNames) { $environmentMembers.Add((Get-Method $environmentPath 'EtgMultiplayerPlugin' $name)) }
$environmentTree = Get-Tree $environmentPath
$methods = @($environmentTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
$tick = @($methods | Where-Object { $_.Identifier.ValueText -eq 'TickEnvironment' })
$resend = @($tick[0].Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax] -and $_.Expression.ToString() -eq 'tableFlipPositions'
})
if ($tick.Count -ne 1 -or $resend.Count -ne 1) { throw 'Periodic table loop not uniquely found.' }
$environmentMembers.Add('private void FixtureRepublishTables() { ' + $resend[0].ToFullString() + ' }')
$clear = @($methods | Where-Object { $_.Identifier.ValueText -eq 'ClearEnvironmentState' })
if ($clear.Count -ne 1) { throw 'ClearEnvironmentState not uniquely found.' }
$clearStatements = @($clear[0].Body.Statements | Where-Object {
    $_.ToString() -match '^(table(Revisions|Directions|FlipPositions|PushAuthors|FlipOrigins|ChainOrigin|RageSource|PendingPushRevisions|FlipSentAt)|pendingTableFlips)(\.|\s*=)'
})
$environmentMembers.Add('private void FixtureClearTables() { ' + ($clearStatements -join "`n") + ' }')
$modPath = Join-Path $sourceRoot 'EtgMultiplayerMod.cs'
$modTree = Get-Tree $modPath
$modText = [IO.File]::ReadAllText($modPath)
$packetMethod = @($modTree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'IsCompletePacket'
})
if ($packetMethod.Count -ne 1) { throw 'IsCompletePacket method not uniquely found.' }
$packetCase = @($packetMethod[0].Body.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and $_.Labels.ToString().Contains('MsgTableFlip')
})
if ($packetCase.Count -ne 1) { throw 'MsgTableFlip parser case not uniquely found.' }
$packetReturn = @($packetCase[0].Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] })
if ($packetReturn.Count -ne 1) { throw 'MsgTableFlip parser return not uniquely found.' }
$protocolText = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerProtocol.cs'))
$revision = [regex]::Match($protocolText, '(?m)^\s*public const byte Revision = (\d+);')
$compatibility = [regex]::Match($protocolText, '(?m)^\s*public const int CompatibilityRevision = (\d+);')
$magic = [regex]::Match($modText, '(?m)^\s*private const uint Magic = (0x[0-9A-Fa-f]+|\d+);')
$maxPeers = [regex]::Match($modText, '(?m)^\s*private const int MaxPeers = (\d+);')
if (-not $revision.Success -or -not $compatibility.Success -or -not $magic.Success -or -not $maxPeers.Success) { throw 'Product constants not found.' }
$validation = $packetReturn[0].Expression.ToString()
$shapeMembers = ''
$shapeInputs = @()
if ($validation.Contains('IsCompleteTableFlipSlice(')) {
    $shapeFile = Join-Path $sourceRoot 'EtgMultiplayerMidWorldRange.cs'
    $shapeMembers = Get-Method $shapeFile 'EtgMultiplayerPlugin' 'IsCompleteTableFlipSlice'
    $shapeInputs += Join-Path $sourceRoot 'EtgMultiplayerPacketSlice.cs'
}
$gameRoot = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $AssemblyPath))
$cecilPath = Join-Path $gameRoot 'BepInEx/core/Mono.Cecil.dll'
if (-not (Test-Path -LiteralPath $AssemblyPath) -or -not (Test-Path -LiteralPath $cecilPath)) { throw 'Installed game metadata input unavailable.' }
Add-Type -Path $cecilPath
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($AssemblyPath)
try {
    $coverType = $assembly.MainModule.GetType('FlippableCover')
    $itemType = $assembly.MainModule.GetType('TableFlipItem')
    $flipperField = @($coverType.Fields | Where-Object {
        $_.Name -eq 'm_flipperPlayer' -and $_.IsPrivate -and -not $_.IsStatic -and $_.FieldType.FullName -eq 'PlayerController'
    })
    if ($flipperField.Count -ne 1) {
        throw 'Native FlippableCover.m_flipperPlayer metadata mismatch.'
    }
    $metadata.Add('FlippableCover.m_flipperPlayer: PlayerController')
    $nativeFlipSignatures = @($coverType.Methods | Where-Object {
        $_.Name -eq 'Flip' -and $_.IsPublic -and -not $_.IsStatic -and $_.ReturnType.FullName -eq 'System.Void'
    } | ForEach-Object {
        $_.Name + '(' + (@($_.Parameters | ForEach-Object { "$($_.ParameterType.FullName) $($_.Name)" }) -join ',') + ')'
    })
    foreach ($signature in @('Flip(Dungeonator.DungeonData/Direction flipDirection)', 'Flip(SpeculativeRigidbody flipperRigidbody)')) {
        if ($signature -notin $nativeFlipSignatures) { throw "Native metadata method missing: $signature" }
        $metadata.Add("FlippableCover.$signature")
    }
    foreach ($required in @(
        @{ type = $itemType; name = 'DoEffect'; signature = 'FlippableCover obj' },
        @{ type = $itemType; name = 'HandleRageEffect'; signature = '' },
        @{ type = $itemType; name = 'HandleTableFlocking'; signature = 'FlippableCover table' }
    )) {
        $found = @($required.type.Methods | Where-Object {
            $_.Name -eq $required.name -and $_.IsPrivate -and -not $_.IsStatic -and $_.ReturnType.FullName -eq 'System.Void' -and
                ((@($_.Parameters | ForEach-Object { "$($_.ParameterType.FullName) $($_.Name)" }) -join ',') -eq $required.signature)
        })
        if ($found.Count -ne 1) { throw "Native metadata method missing: $($required.name)($($required.signature))" }
        $metadata.Add("TableFlipItem.$($required.name)($($required.signature))")
    }
} finally { $assembly.Dispose() }

$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'TableRageTests.cs'))
$fixture = $fixture.Replace('NATIVE_FLIPPABLE_MEMBERS', $coverMembers)
$fixture = $fixture.Replace('NATIVE_TABLE_ITEM_MEMBERS', $itemMembers)
$fixture = $fixture.Replace('NATIVE_ENVIRONMENT_MEMBERS', $environmentMembers -join "`r`n")
$fixture = $fixture.Replace('TABLE_MAGIC', $magic.Groups[1].Value)
$fixture = $fixture.Replace('TABLE_REVISION', $revision.Groups[1].Value)
$fixture = $fixture.Replace('TABLE_MAX_PEERS', $maxPeers.Groups[1].Value)
$fixture = $fixture.Replace('TABLE_COMPATIBILITY', $compatibility.Groups[1].Value)
$fixture = $fixture.Replace('TABLE_FLIP_VALIDATION', $validation)
if ($shapeMembers) {
    $fixture += "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $shapeMembers } }"
}
$fixturePath = Join-Path $scratch 'TableRageTests.cs'
$exe = Join-Path $scratch 'TableRageTests.exe'
[IO.File]::WriteAllText($fixturePath, $fixture)
$rageSource = Join-Path $sourceRoot 'EtgMultiplayerTableRage.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$variants = [ordered]@{ candidate = @{ source = $rageSource; check = '' } }
if (-not $CompileOnly) {
    $rageText = [IO.File]::ReadAllText($rageSource)
    $rageGate = Get-Method $rageSource 'EtgMultiplayerPlugin' 'TableRageEffectPrefix'
    $variants['unconditional-rage'] = @{
        text = $rageText.Replace($rageGate, 'public static bool TableRageEffectPrefix(TableFlipItem __instance) { return true; }')
        check = 'nonflipping-host399-not-buffed-by-client-request'
    }
    $variants['pusher-as-first-author'] = @{
        text = $rageText.Replace('packet[27] = origin.slot;', 'packet[27] = origin.slot == 255 ? origin.slot : packet[26];')
        check = 'dropped-first-flip-other-push-keeps-first-source'
    }
}
foreach ($entry in $variants.GetEnumerator()) {
    $source = $entry.Value.source
    if ($entry.Value.check) {
        if ($entry.Value.text -ceq $rageText) { throw "Negative control did not change source: $($entry.Key)" }
        $source = Join-Path $scratch ($entry.Key + '.cs')
        [IO.File]::WriteAllText($source, $entry.Value.text)
    }
    $compile = Invoke-OfflineFixtureProcess $run $compiler (@('-nologo', '-codepage:65001', '-langversion:5', "-out:$exe", $fixturePath, $source) + $shapeInputs) ($entry.Key + '-compile')
    if ($compile.ExitCode -ne 0) { throw "Compilation failed: $($entry.Key)" }
    if ($CompileOnly) { continue }
    $execution = Invoke-OfflineFixtureProcess $run $exe @() ($entry.Key + '-behavior')
    if ($entry.Value.check) {
        if ($execution.ExitCode -ne 1 -or $execution.Text -notmatch ('(?m)^FAIL ' + [regex]::Escape($entry.Value.check) + '\r?$')) {
            throw "Negative control did not reach the intended assertion: $($entry.Key)"
        }
    } elseif ($execution.ExitCode -ne 0 -or $execution.Text -notmatch '(?m)^TABLE_RAGE checks=\d+ failures=0\r?$') {
        throw 'Extracted native table rage behavior fixture failed.'
    }
    Write-Output (($execution.Text -split '\r?\n' | Where-Object { $_ -like 'TABLE_RAGE *' }) -join '')
}
} catch { $failure = $_ }
finally {
    try { Remove-OfflineFixtureScratch $run; $cleanup = 'REMOVED_SCRATCH' }
    catch { $cleanup = 'BLOCKED: ' + $_.Exception.Message }
}
[ordered]@{
    runs = $run.Runs.ToArray()
    metadata = $metadata.ToArray()
    source = 'Roslyn-extracted production environment methods, rage hooks, TableFlipItem methods, and FlippableCover Flip overloads'
    boundaries = 'No Unity/game/Steam/Wwise execution; Unity physics, transport delivery, coroutine scheduling, and serialized resources are fixture stubs.'
    result = if ($failure) { 'FAILED' } elseif ($CompileOnly) { 'COMPILE_ONLY; behavior NOT_RUN' } else { 'COMPLETED' }
    failure = if ($failure) { $failure.ToString() } else { $null }
    cleanup = $cleanup
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
Write-Output "TABLE_RAGE_CLEANUP $cleanup"
Write-Output "TABLE_RAGE_EVIDENCE $output"
if ($failure) { throw $failure }
