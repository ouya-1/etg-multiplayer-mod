#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'Baseline', 'NoPadding', 'NoFirePresence')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = 'c06c8a0c50b42c29492f66caa65943f9aecf1025',
    [string]$OutputDirectory = '',
    [switch]$PrepareOnly
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('etgm-603-' + $Variant.ToLowerInvariant() + '-' + [guid]::NewGuid().ToString('N'))
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $OutputDirectory.StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputDirectory must be a new TEMP directory; no shared build or local outputs.'
}
if (Test-Path -LiteralPath $OutputDirectory) { throw 'OutputDirectory already exists.' }
$null = New-Item -ItemType Directory -Path $OutputDirectory
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll'))
$parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Product([string]$name) {
    if ($Variant -eq 'Baseline') {
        $content = @(& git -C $project show ($BaselineRevision + ':src/' + $name))
        if ($LASTEXITCODE -ne 0) { throw ('Cannot read committed baseline: ' + $name) }
        return $content -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $SourceDirectory $name))
}
function Parse-Source([string]$content) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($content, $parseOptions)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw ($errors -join "`n") }
    return [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
}
function Compact($node) { return [regex]::Replace($node.ToString(), '\s+', '') }
function One-Method($root, [string]$name) {
    $found = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $name
    })
    if ($found.Count -ne 1) { throw ('Method not unique: ' + $name) }
    return $found[0]
}
function Has-If($root, [string]$condition, [string]$statement) {
    return @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        (Compact $_.Condition) -ceq $condition -and (Compact $_.Statement) -ceq $statement
    }).Count -eq 1
}
function Has-Call($root, [string]$expression) {
    return @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and (Compact $_) -ceq $expression
    }).Count -ge 1
}
$status = Read-Product 'EtgMultiplayerEnemyStatus.cs'
$root = Parse-Source $status
$sync = One-Method $root 'SyncEnemyStatusVfx'
$padding = @($sync.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    (Compact $_.Condition) -ceq 'spawned==0' -and (Compact $_.Statement) -ceq 'entry.objects.Add(null);'
})
$firePresence = @($sync.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    (Compact $_.Condition) -ceq 'identifier=="fire"||(i<entry.objects.Count&&entry.objects[i]!=null)' -and
    (Compact $_.Statement) -ceq 'present=true;'
})
if ($Variant -eq 'NoPadding') {
    if ($padding.Count -ne 1) { throw 'NoPadding requires the candidate padding statement.' }
    $status = $status.Remove($padding[0].Span.Start, $padding[0].Span.Length)
}
if ($Variant -eq 'NoFirePresence') {
    if ($firePresence.Count -ne 1) { throw 'NoFirePresence requires the candidate fire presence condition.' }
    $span = $firePresence[0].Condition.Span
    $status = $status.Remove($span.Start, $span.Length).Insert($span.Start, 'i < entry.objects.Count && entry.objects[i] != null')
}
$root = Parse-Source $status
$sync = One-Method $root 'SyncEnemyStatusVfx'
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{ name = $name; passed = $passed }) }
Check 'empty-fire-is-present' (Has-If $sync 'identifier=="fire"||(i<entry.objects.Count&&entry.objects[i]!=null)' 'present=true;')
Check 'successful-empty-fire-keeps-object-slot' (Has-If $sync 'spawned==0' 'entry.objects.Add(null);')
Check 'missing-nontick-effect-is-not-registered' (Has-If $sync 'spawned==0&&!ticked' '{enemyStatusVfxMissing++;continue;}')
$spawnTry = @($sync.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax] -and (Has-Call $_.Block 'entry.identifiers.Add(identifier)')
})
if ($spawnTry.Count -ne 1) { throw 'Successful registration block not unique.' }
$statements = @($spawnTry[0].Block.Statements | ForEach-Object { Compact $_ })
$missingIndex = [Array]::IndexOf($statements, 'if(spawned==0&&!ticked){enemyStatusVfxMissing++;continue;}')
$paddingIndex = [Array]::IndexOf($statements, 'if(spawned==0)entry.objects.Add(null);')
$identifierIndex = [Array]::IndexOf($statements, 'entry.identifiers.Add(identifier);')
Check 'slot-and-identifier-register-after-valid-effect' ($missingIndex -ge 0 -and $identifierIndex -gt $missingIndex -and
    ($paddingIndex -lt 0 -or ($paddingIndex -gt $missingIndex -and $paddingIndex -lt $identifierIndex)))
$overhead = @($sync.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq 'effect.OverheadVFX!=null'
})
$statusLoop = @($sync.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and
    (Compact $_.Condition) -ceq 'b<4&&b<StatusIdentifiers.Length'
})
Check 'only-real-overhead-instantiates-an-object' ($overhead.Count -eq 1 -and
    (Has-Call $overhead[0].Statement 'UnityEngine.Object.Instantiate(effect.OverheadVFX)') -and
    (Has-Call $overhead[0].Statement 'entry.objects.Add(clone)') -and
    $statusLoop.Count -eq 1 -and @($statusLoop[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        (Compact $_.Expression) -ceq 'UnityEngine.Object.Instantiate'
    }).Count -eq 1)
$removeLoop = @($sync.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and (Compact $_.Condition) -ceq 'i>=0'
})
if ($removeLoop.Count -ne 1) { throw 'Removal loop not unique.' }
$removeStatements = @($removeLoop[0].Statement.Statements | ForEach-Object { Compact $_ })
$removeIdentifier = [Array]::IndexOf($removeStatements, 'entry.identifiers.RemoveAt(i);')
$readObject = [Array]::IndexOf($removeStatements, 'GameObjectexisting=entry.objects[i];')
$removeObject = [Array]::IndexOf($removeStatements, 'entry.objects.RemoveAt(i);')
$skipEmpty = [Array]::IndexOf($removeStatements, 'if(existing==null)continue;')
Check 'clear-consumes-matching-index-before-destroy' ($removeIdentifier -ge 0 -and $readObject -gt $removeIdentifier -and
    $removeObject -gt $readObject -and $skipEmpty -gt $removeObject -and
    (Has-Call $removeLoop[0] 'UnityEngine.Object.Destroy(existing)'))
$burn = One-Method $root 'TickBurningSparks'
$fireKinds = @($burn.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and
    (Compact $_.Declaration) -ceq 'intfireIndex=0' -and (Compact $_.Condition) -ceq 'fireIndex<2' -and
    $_.Incrementors.Count -eq 1 -and (Compact $_.Incrementors[0]) -ceq 'fireIndex++'
})
Check 'burning-consumes-active-red-and-green-fire' (
    (Has-If $burn 'entry==null||(!entry.redFire&&!entry.greenFire)' 'continue;') -and
    $fireKinds.Count -eq 1 -and
    (Compact $fireKinds[0].Statement.Statements[0]) -ceq 'boolgreen=fireIndex==1;' -and
    (Has-If $fireKinds[0] '!(green?entry.greenFire:entry.redFire)' 'continue;') -and
    (Has-Call $fireKinds[0] 'StatusEffectFor(green?"green_fire":"fire")'))
$drop = One-Method $root 'DropEnemyStatusVfx'
$reset = One-Method $root 'ResetEnemyStatusState'
Check 'drop-and-reset-retain-empty-slot-cleanup' ((Has-If $drop 'existing==null' 'continue;') -and
    (Has-Call $drop 'UnityEngine.Object.Destroy(existing)') -and (Has-Call $reset 'DropEnemyStatusVfx(enemyStatusVfxScratch[i])'))
Check 'real-status-send-and-apply-chain' ((Has-Call (One-Method $root 'TickEnemyStatus') 'ReadEnemyStatus(actor,outflags,outtint)') -and
    (Has-Call (One-Method $root 'TickEnemyStatus') 'SendEnemyStatusPacket(packet,count)') -and
    (Has-Call (One-Method $root 'HandleEnemyStatus') 'ApplyEnemyStatusToActor(id,actor,flags,tint)') -and
    (Has-Call (One-Method $root 'ApplyEnemyStatusToActor') 'SyncEnemyStatusVfx(id,actor,flags)'))
Check 'real-pending-status-uses-same-apply-chain' (Has-Call (One-Method $root 'ApplyPendingEnemyStatus') 'ApplyEnemyStatusToActor(id,actor,pending.flags,pending.tint)')
$preparedPath = $null
$fixtureChecks = $null
if ($PrepareOnly) {
    Write-Output 'BOUNDARY: Active effect lists remain empty; Wolf resource access throws. No Wolf status coverage.'
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'EnemyStatusVfxPairingTests.cs'))
    $fixtureRoot = Parse-Source $fixture
    $fixtureChecks = @( (One-Method $fixtureRoot 'Main').DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'Check'
    }).Count
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add($fixture)
    $pieces.Add('namespace EtgMultiplayer {')
    foreach ($entry in @(
        @{ File = 'EtgMultiplayerProtocol.cs'; Class = 'WireProtocol'; Names = @('Revision','Magic','EnvelopeSize','DatagramBudget','MaxInnerPayload') },
        @{ File = 'EtgMultiplayerEnemyDeathProfiles.cs'; Class = 'EnemyDeathProfiles'; Names = @('StatusFrozen','StatusBurning','StatusPoisoned') }
    )) {
        $constantRoot = Parse-Source (Read-Product $entry.File)
        $container = @($constantRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $entry.Class
        })
        if ($container.Count -ne 1) { throw ('Constant class not unique: ' + $entry.Class) }
        $pieces.Add('internal static class ' + $entry.Class + ' {')
        foreach ($name in $entry.Names) {
            $field = @($container[0].Members | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1
            })
            if ($field.Count -ne 1) { throw ('Constant not unique: ' + $name) }
            $pieces.Add($field[0].ToString())
        }
        $pieces.Add('}')
    }
    $plugin = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($plugin.Count -ne 1) { throw 'Product plugin class not unique.' }
    $pieces.Add('public partial class EtgMultiplayerPlugin {')
    foreach ($member in $plugin[0].Members) {
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
            $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -or
            ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $member.Identifier.ValueText -cin @('EnemyStatusSample','PendingEnemyStatus','EnemyFlashState','EnemyStatusVfx'))) {
            $pieces.Add($member.ToString())
        }
    }
    foreach ($name in @('ReadEnemyStatus','TickEnemyStatus','SendEnemyStatusPacket','HandleEnemyStatus',
        'ReceiveEnemyFlashSequence','FlashSeqOf','TickEnemyFlash','ApplyEnemyStatusToActor','SyncMirrorOverrideMaterial',
        'StatusEffectFor','SyncEnemyStatusVfx','TickBurningSparks','DropEnemyStatusVfx','DeferEnemyStatus',
        'ApplyPendingEnemyStatus','TickPendingEnemyStatus','ResetEnemyStatusState')) {
        $pieces.Add((One-Method $root $name).ToString())
    }
    foreach ($name in @('RestoreEnemyFlash', 'AddEnemyFlashSprite', 'AddEnemyFlashSurface', 'SyncRegisteredEnemyStatusBodies')) {
        if ($status -match ('\b' + $name + '\(')) { $pieces.Add((One-Method $root $name).ToString()) }
    }
    $pieces.Add('}')
    foreach ($helper in 'OwnedPresentationMaterial', 'ScopedPresentationTint') {
        $pieces.Add(($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $helper
        }).ToString())
    }
    $pieces.Add('}')
    $propertyBlockRoot = Parse-Source ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'fixtures/PresentationPropertyBlockStub.cs')))
    foreach ($member in $propertyBlockRoot.Members) { $pieces.Add($member.ToString()) }
    if ($status.Contains('ProjectileWire.WriteUInt32(packet, off + 8')) {
        $wireRoot = Parse-Source ([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs')))
        foreach ($using in $wireRoot.Usings) { $pieces.Insert(0, $using.ToString()) }
        foreach ($member in $wireRoot.Members) { $pieces.Add($member.ToString()) }
    }
    $prepared = $pieces -join "`n"
    $null = Parse-Source $prepared
    $preparedPath = Join-Path $OutputDirectory 'PreparedEnemyStatusVfxPairing.cs'
    [IO.File]::WriteAllText($preparedPath, $prepared, [Text.UTF8Encoding]::new($false))
}
$failed = @($rows | Where-Object { -not $_.passed } | ForEach-Object name)
Write-Output 'BOUNDARY: Overhead instantiation count covers only the existing four status identifiers, excluding the Wolf branch.'
[ordered]@{
    variant = $Variant; mode = $(if ($PrepareOnly) { 'PrepareOnly' } else { 'STATIC' })
    source = [IO.Path]::GetFullPath($SourceDirectory); baseline = $BaselineRevision
    checks = $rows.Count; failures = $failed; assertions = @($rows.ToArray())
    csharpLanguageVersion = '5'; syntaxParsed = $true; fixtureChecksPrepared = $fixtureChecks; preparedSource = $preparedPath
    typeBound = $false; compiled = $false; clrExecuted = $false; nativeExecuted = $false
    scope = 'Exact product AST checks and optional source preparation only. EnemyState/enemyStates, Unity objects, material/color sources, Goop lookup, broadcast and particles are explicit fixture models. The real EnemyState definition and authenticated transport envelope are not included. No game, transport, Unity, resource-table population, weapon trigger, pixels or lifecycle timing is executed or accepted.'
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8
$rows | Format-Table -AutoSize | Out-String | Write-Output
Write-Output ('ENEMY_STATUS_VFX_OUTPUT ' + $OutputDirectory)
if ($failed.Count) { exit 1 }
exit 0
