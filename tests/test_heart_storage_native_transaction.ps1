#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SourceRoot,
    [Parameter(Mandatory)][string]$MainRoot,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$OriginalRef = '2a50402969c582c6dfc63c00e5abbe5cdc852bc9',
    [switch]$ExpectDepositAuthority
)
$ErrorActionPreference = 'Stop'
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
$MainRoot = [IO.Path]::GetFullPath($MainRoot)
if (-not [IO.File]::Exists((Join-Path $SourceRoot 'src/EtgMultiplayerHeartStorage.cs')) -or
    -not [IO.File]::Exists((Join-Path $SourceRoot 'tests/HeartStorageNativeTransactionTests.cs'))) {
    throw 'SourceRoot must be the checkout or snapshot root containing src/ and tests/, not src/ itself.'
}
foreach ($file in @('HeartDispenser.cs', 'EmptyBottleItem.cs', 'HealthPickup.cs')) {
    if (-not [IO.File]::Exists((Join-Path $MainRoot "decompiled/$file"))) {
        throw "MainRoot must contain decompiled/$file."
    }
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::GetDirectoryName($OutputDirectory).Equals($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
    -not [IO.Path]::GetFileName($OutputDirectory).StartsWith('etgm-heart-r11-', [StringComparison]::Ordinal)) {
    throw 'Output must be a new direct TEMP child named etgm-heart-r11-*.'
}
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Output already exists.' }
for ($ancestor = Get-Item -LiteralPath $tempRoot; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw ('Reparse ancestor: ' + $ancestor.FullName) }
}
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$variants = [Collections.Generic.List[object]]::new()
$ownedProcesses = [Collections.Generic.List[Diagnostics.Process]]::new()
$generated = [Collections.Generic.List[string]]::new()
$summary = [ordered]@{ status = 'blocked'; baseline = $OriginalRef; sourceRoot = $SourceRoot; output = $OutputDirectory;
    variants = $variants; errors = @(); cleanup = [ordered]@{ status = 'pending'; removed = @(); reason = $null };
    limitations = @('Extracted real native method bodies with explicit hook/Unity/clock/transport substitutes',
        'Main thread integrates lifecycle and baseline wiring; no game/Unity/Wwise/Steam/deployment/WINDOW') }

function Invoke-Owned {
    param([string]$Label, [string]$Executable, [string[]]$Arguments, [string]$StdoutPath)
    if (-not $StdoutPath) { $StdoutPath = Join-Path $OutputDirectory ($Label + '.stdout.log') }
    $stderrPath = Join-Path $OutputDirectory ($Label + '.stderr.log')
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.WorkingDirectory = $SourceRoot
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    if (-not $process.Start()) { throw ('Could not launch ' + $Label) }
    $ownedProcesses.Add($process)
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    $timedOut = -not $process.WaitForExit(30000)
    if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
    [IO.File]::WriteAllText($StdoutPath, $stdout.GetAwaiter().GetResult(), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($stderrPath, $stderr.GetAwaiter().GetResult(), [Text.UTF8Encoding]::new($false))
    [pscustomobject]@{ label = $Label; executable = $Executable; arguments = $Arguments; exitCode = $process.ExitCode;
        timedOut = $timedOut; stdout = $StdoutPath; stderr = $stderrPath }
}

function Read-Syntax([string]$Path) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path)).GetRoot()
}

function Method-Body($Syntax, [string]$Name) {
    $methods = @($Syntax.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $Name
    })
    if ($methods.Count -ne 1) { throw ('Expected exactly one native method: ' + $Name) }
    $methods[0].Body.ToFullString()
}

try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $nativeDispenser = Read-Syntax (Join-Path $MainRoot 'decompiled/HeartDispenser.cs')
    $nativeBottle = Read-Syntax (Join-Path $MainRoot 'decompiled/EmptyBottleItem.cs')
    $nativePickup = Read-Syntax (Join-Path $MainRoot 'decompiled/HealthPickup.cs')
    $worldLoot = Read-Syntax (Join-Path $SourceRoot 'src/EtgMultiplayerWorldLoot.cs')
    $property = @($nativeDispenser.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'CurrentHalfHeartsStored'
    })
    if ($property.Count -ne 1) { throw 'Native dispenser storage property missing.' }
    $getter = @($property[0].AccessorList.Accessors | Where-Object { $_.Keyword.ValueText -eq 'get' })[0].Body.ToFullString()
    $setter = @($property[0].AccessorList.Accessors | Where-Object { $_.Keyword.ValueText -eq 'set' })[0].Body.ToFullString()
    $clear = Method-Body $nativeDispenser 'ClearPerLevelData'
    $delayedBody = (Method-Body $nativeDispenser 'DelayedSpawnHalfHeart').Replace('LootEngine.SpawnItem', 'NativeHooks.SpawnItem')
    $nativeSource = @"
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;
public partial class HeartDispenser {
 public static int CurrentHalfHeartsStored {
  get $getter
  set { int captured = NativeHooks.BeforeSet(); NativeHooks.CheckWrite(); $setter NativeHooks.AfterSet(captured); }
 }
 public static void ClearPerLevelData() { NativeHooks.Clear(() => $clear); }
 public void Interact(PlayerController interactor) {
  if (NativeHooks.AllowDispenserInteract(interactor)) NativeInteract(interactor);
 }
 private void NativeInteract(PlayerController interactor) $(Method-Body $nativeDispenser 'Interact')
 private IEnumerator DelayedSpawnHalfHeart() { return NativeHooks.WrapDelayed(NativeDelayedSpawnHalfHeart()); }
 private IEnumerator NativeDelayedSpawnHalfHeart() $delayedBody
}
public partial class EmptyBottleItem {
 private void DoEffect(PlayerController user) $(Method-Body $nativeBottle 'DoEffect')
}
public partial class HealthPickup {
 public void Interact(PlayerController interactor) $(Method-Body $nativePickup 'Interact')
 public override void Pickup(PlayerController player) $(Method-Body $nativePickup 'Pickup')
 public void OnTrigger(SpeculativeRigidbody otherRigidbody, SpeculativeRigidbody selfRigidbody, CollisionData collisionData)
 $(Method-Body $nativePickup 'OnTrigger')
 private void PrePickupLogic(SpeculativeRigidbody otherRigidbody, SpeculativeRigidbody selfRigidbody) {
#if HEART_STORAGE_R11
  if (!EtgMultiplayer.EtgMultiplayerPlugin.WorldConsumableCollisionPrefix(this, otherRigidbody)) return;
#endif
  NativePrePickupLogic(otherRigidbody, selfRigidbody);
 }
 private void NativePrePickupLogic(SpeculativeRigidbody otherRigidbody, SpeculativeRigidbody selfRigidbody)
 $(Method-Body $nativePickup 'PrePickupLogic')
}
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
 public static bool WorldHeartStoragePrefix(HealthPickup __instance, PlayerController __0)
 $(Method-Body $worldLoot 'WorldHeartStoragePrefix')
#if HEART_STORAGE_R11
 public static bool WorldConsumableCollisionPrefix(PickupObject __instance, SpeculativeRigidbody __0)
 $(Method-Body $worldLoot 'WorldConsumableCollisionPrefix')
#endif
} }
"@
    $summary.nativeInputs = @('HeartDispenser.CurrentHalfHeartsStored/ClearPerLevelData/Interact/DelayedSpawnHalfHeart',
        'EmptyBottleItem.DoEffect', 'HealthPickup.Interact/OnTrigger/PrePickupLogic/Pickup',
        'EtgMultiplayerPlugin.WorldHeartStoragePrefix/WorldConsumableCollisionPrefix')
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319'
    foreach ($label in @('current', 'original')) {
        $directory = Join-Path $OutputDirectory ($label + '-generated')
        [void][IO.Directory]::CreateDirectory($directory)
        $generated.Add($directory)
        $sources = [Collections.Generic.List[string]]::new()
        foreach ($relative in @('src/EtgMultiplayerHeartStorage.cs', 'src/EtgMultiplayerHeartStorageWire.cs')) {
            $destination = Join-Path $directory ([IO.Path]::GetFileName($relative))
            if ($label -eq 'current') { [IO.File]::Copy((Join-Path $SourceRoot $relative), $destination) }
            else {
                $export = Invoke-Owned -Label ('export-' + [IO.Path]::GetFileNameWithoutExtension($relative)) -Executable 'git' `
                    -Arguments @('-C', $SourceRoot, 'show', ($OriginalRef + ':' + $relative)) -StdoutPath $destination
                if ($export.exitCode -ne 0 -or $export.timedOut) { throw ('Original export failed: ' + $relative) }
            }
            $sources.Add($destination)
        }
        if ($label -eq 'current') { $sources.Add((Join-Path $SourceRoot 'src/EtgMultiplayerHeartStorageDrops.cs')) }
        $pickupInput = Join-Path $directory 'PickupSource.cs'
        if ($label -eq 'current') { [IO.File]::Copy((Join-Path $SourceRoot 'src/EtgMultiplayerPickups.cs'), $pickupInput) }
        else {
            $export = Invoke-Owned -Label 'export-pickups' -Executable 'git' -Arguments @('-C', $SourceRoot, 'show',
                ($OriginalRef + ':src/EtgMultiplayerPickups.cs')) -StdoutPath $pickupInput
            if ($export.exitCode -ne 0) { throw 'Original pickup source export failed.' }
        }
        $pickupSyntax = Read-Syntax $pickupInput
        $pickupMethodNames = @('ObserveLocalDrop', 'GroundedLocalDrop', 'SendPendingDrop',
            'HandlePickupDrop', 'HandlePickupDropAck', 'HandlePickupSpawn', 'BuildPickupMessage',
            'ReadPickupMessage', 'IsCompletePickupStatePacket')
        if ($label -eq 'current') {
            $pickupMethodNames += 'CanAdmitLocalPickupDrop', 'HasHostPickupCapacity', 'SendPickupDropReceipt', 'TickPendingDrops'
        }
        $pickupMethods = foreach ($methodName in $pickupMethodNames) {
            $method = @($pickupSyntax.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $methodName
            })
            if ($method.Count -ne 1) { throw ('Pickup method missing: ' + $methodName) }
            $method[0].ToFullString()
        }
        $stateInput = Join-Path $SourceRoot 'src/EtgMultiplayerPickupState.cs'
        $codecMembers = @('EncodePickupState', 'DecodePickupState')
        if ($label -eq 'original') {
            $stateInput = Join-Path $directory 'HistoricalPickupState.cs'
            $export = Invoke-Owned -Label 'export-pickup-state' -Executable 'git' -Arguments @('-C', $SourceRoot, 'show',
                ($OriginalRef + ':src/EtgMultiplayerPickupState.cs')) -StdoutPath $stateInput
            if ($export.exitCode -ne 0) { throw 'Original pickup codec export failed.' }
        } else {
            foreach ($memberName in @('PickupWait', 'PendingDrop', 'PickupOutcome', 'DropReceiptWindow',
                    'PickupRetryInterval', 'PickupWaitTtl', 'PickupSpawnCapacity', 'PickupSpawnRetryLimit',
                    'PickupDropJournalCapacity', 'PickupOutstandingCapacity', 'PickupDropRecoveryInterval',
                    'DropReceiptWindowSize', 'DropReceiptPeerCapacity', 'dropReceiptWindows', 'pickupSpawnRetryAt',
                    'pickupOutcomeCapacityBlocked', 'scratchPendingDropSnapshot', 'pendingDropCursor')) {
                $declaration = @($pickupSyntax.DescendantNodes() | Where-Object {
                    $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                    $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
                    (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $memberName) -or
                        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                            $_.Declaration.Variables.Identifier.ValueText -ccontains $memberName))
                })
                if ($declaration.Count -ne 1) { throw "Pickup declaration missing or ambiguous: $memberName" }
                $pickupMethods += $declaration[0].ToFullString()
            }
            $codecMembers += 'EncodePickupStateCore', 'DecodePickupStateCore', 'PickupStateEncodedSize', 'TryMetronomeLayout', 'TryMetronomeGun'
            foreach ($relative in @('EtgMultiplayerCompatWireMap.cs', 'EtgMultiplayerCompatCatalogHello.cs')) {
                $sources.Add((Join-Path $SourceRoot ('src/' + $relative)))
            }
            foreach ($entry in @(@('WorldLoot','IsOwnedOrNonGroundPickup'), @('WorldLoot','CanCollectWorldConsumable'),
                    @('WorldLoot','TryAcquireWorldConsumable'), @('Vitals','LocalVitalsReady'),
                    @('Identity','ParticipantForSlot'), @('Reconnect','MarkClientRecoveryDirty'))) {
                $dependency = Read-Syntax (Join-Path $SourceRoot ('src/EtgMultiplayer' + $entry[0] + '.cs'))
                $methods = @($dependency.DescendantNodes() | Where-Object {
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $entry[1]
                })
                if ($methods.Count -ne 1) { throw ('Pickup dependency missing: ' + $entry[1]) }
                $pickupMethods += $methods[0].ToFullString()
            }
        }
        $stateSyntax = Read-Syntax $stateInput
        foreach ($methodName in $codecMembers) {
            $method = @($stateSyntax.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $methodName
            })
            if ($method.Count -ne 1) { throw ('Pickup codec missing: ' + $methodName) }
            $pickupMethods += $method[0].ToFullString()
        }
        $pickupPath = Join-Path $directory 'ActualPickupMethods.cs'
        $pickupSource = "using System; using System.Collections.Generic; using System.IO; using System.Text; using Dungeonator; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            ($pickupMethods -join "`n") + "`n} }"
        [IO.File]::WriteAllText($pickupPath, $pickupSource, [Text.UTF8Encoding]::new($false))
        $sources.Add($pickupPath)
        $fixture = Join-Path $directory 'HeartStorageNativeTransactionTests.cs'
        [IO.File]::Copy((Join-Path $SourceRoot 'tests/HeartStorageNativeTransactionTests.cs'), $fixture)
        $sources.Add($fixture)
        $nativePath = Join-Path $directory 'NativeHeartMethods.cs'
        [IO.File]::WriteAllText($nativePath, $nativeSource, [Text.UTF8Encoding]::new($false))
        $sources.Add($nativePath)
        $executable = Join-Path $directory 'HeartStorageNativeTransactionTests.exe'
        $compileArguments = @('/noconfig', '/nologo', '/utf8output', '/langversion:5', '/target:exe', '/optimize+',
            ('/reference:' + (Join-Path $framework 'System.dll')),
            ('/reference:' + (Join-Path $framework 'System.Core.dll')), ('/out:' + $executable))
        if ($label -eq 'current') {
            $compileArguments += '/define:HEART_STORAGE_R11'
            if ([IO.File]::ReadAllText($sources[0]).Contains('coldHeartWithdrawals')) { $compileArguments += '/define:HEART_STORAGE_COLD_RECOVERY' }
            if ($ExpectDepositAuthority -or [IO.File]::ReadAllText($sources[0]).Contains('heartLocalHalfHearts')) {
                $compileArguments += '/define:HEART_STORAGE_DEPOSIT_AUTHORITY'
            }
        }
        $compileArguments += $sources.ToArray()
        $entry = [ordered]@{ label = $label; compile = $null; run = $null; result = $null }
        $variants.Add($entry)
        $entry.compile = Invoke-Owned -Label ($label + '-compile') -Executable (Join-Path $framework 'csc.exe') -Arguments $compileArguments
        if ($entry.compile.exitCode -ne 0 -or $entry.compile.timedOut) { continue }
        $resultPath = Join-Path $OutputDirectory ($label + '.rawresult.json')
        $entry.run = Invoke-Owned -Label ($label + '-run') -Executable $executable -Arguments @($resultPath)
        if (Test-Path -LiteralPath $resultPath) { $entry.result = [IO.File]::ReadAllText($resultPath) | ConvertFrom-Json }
    }
    $current = $variants | Where-Object label -eq 'current'
    $original = $variants | Where-Object label -eq 'original'
    $summary.currentPassed = $null -ne $current.result -and $current.run.exitCode -eq 0 -and
        @($current.result.failures).Count -eq 0
    $expectedFailures = @(
        'TARGET.dispenser.immediate-debt', 'TARGET.dispenser.tick-cannot-mint-second-heart',
        'normal.withdraw-ack-once', 'TARGET.bottle.one-native-change-two-debits',
        'TARGET.bottle.tick-cannot-refill-or-dispense', 'normal.bottle-ack-reverse',
        'TARGET.mixed.dispenser-then-half-bottle', 'TARGET.native-local-deposit-immediate',
        'TARGET.same-frame-deposit-withdraw-not-netted', 'normal.local-and-network-conserve',
        'TARGET.full-old-cannot-restore-consumed-credit', 'TARGET.full-updates-only-older-slots',
        'TARGET.timeout-keeps-debt-and-same-request', 'normal.late-ack-no-extra-effect',
        'TARGET.dedup-survives-more-than-eight-transactions', 'TARGET.transport-down-keeps-native-debit',
        'TARGET.recovery-resends-unconfirmed-real-change', 'TARGET.default-off-new-full-call-is-silent',
        'TARGET.namespace-clears-client-balance-and-pending', 'TARGET.spawn-enters-real-observe',
        'TARGET.real-ground-creates-escrow-no-inventory-flag', 'TARGET.old-coroutine-cannot-spawn-in-new-floor',
        'TARGET.host-physical-heart-is-paid-personal-drop', 'TARGET.reconnect-no-slot-does-not-mirror-host-balance',
        'normal.reassignment-retains-unconfirmed-debt', 'TARGET.two-delayed-spawns-own-distinct-debit-transactions'
    )
    $summary.originalBehaviorFailure = $null -ne $original.result -and $original.run.exitCode -eq 1 -and
        @($original.result.failures).Count -eq $expectedFailures.Count -and
        @(Compare-Object @($expectedFailures | Sort-Object) @($original.result.failures | Sort-Object)).Count -eq 0
    foreach ($expected in $expectedFailures) {
        $summary.originalBehaviorFailure = $summary.originalBehaviorFailure -and
            @($original.result.checks | Where-Object { $_.name -eq $expected -and -not $_.passed }).Count -eq 1 -and
            @($current.result.checks | Where-Object { $_.name -eq $expected -and $_.passed }).Count -eq 1
    }
    $summary.expectedOriginalFailures = $expectedFailures
    $summary.status = if ($summary.currentPassed -and $summary.originalBehaviorFailure) { 'passed' } else { 'failed' }
} catch { $summary.errors = @($_.Exception.ToString()); $summary.status = 'blocked' }
finally {
    try {
        foreach ($child in $ownedProcesses) { if (-not $child.HasExited) { throw ('Owned child still active: ' + $child.Id) } }
        $ownerSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        $acceptedOwners = @($ownerSid, 'S-1-5-32-544')
        for ($ancestor = Get-Item -LiteralPath $OutputDirectory; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw ('Reparse ancestor: ' + $ancestor.FullName) }
        }
        foreach ($item in @((Get-Item -LiteralPath $OutputDirectory)) + @(Get-ChildItem -LiteralPath $OutputDirectory -Recurse -Force)) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw ('Reparse output: ' + $item.FullName) }
            $itemOwner = (Get-Acl -LiteralPath $item.FullName).GetOwner([Security.Principal.SecurityIdentifier]).Value
            if ($itemOwner -notin $acceptedOwners) { throw ('Unknown output owner: ' + $item.FullName) }
        }
        $processes = @(Get-CimInstance Win32_Process -Property ProcessId, ExecutablePath, CommandLine)
        if ($processes.Count -eq 0) { throw 'Process consumer inventory unavailable.' }
        foreach ($process in $processes) {
            if ($process.ProcessId -eq $PID) { continue }
            if (($process.ExecutablePath -and $process.ExecutablePath.IndexOf($OutputDirectory, [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
                ($process.CommandLine -and $process.CommandLine.IndexOf($OutputDirectory, [StringComparison]::OrdinalIgnoreCase) -ge 0)) {
                throw ('Active output consumer: ' + $process.ProcessId)
            }
        }
        foreach ($directory in $generated) {
            $resolved = [IO.Path]::GetFullPath($directory)
            if (-not [IO.Path]::GetDirectoryName($resolved).Equals($OutputDirectory, [StringComparison]::OrdinalIgnoreCase)) {
                throw ('Generated target escaped output: ' + $resolved)
            }
            Remove-Item -LiteralPath $resolved -Recurse -Force
            $summary.cleanup.removed += $resolved
        }
        $summary.cleanup.status = 'completed'
    } catch { $summary.cleanup.status = 'blocked'; $summary.cleanup.reason = $_.Exception.ToString() }
    foreach ($child in $ownedProcesses) { $child.Dispose() }
    [IO.File]::WriteAllText((Join-Path $OutputDirectory 'result.json'), ($summary | ConvertTo-Json -Depth 14), [Text.UTF8Encoding]::new($false))
    [pscustomobject]@{ status = $summary.status; output = $OutputDirectory; currentPassed = $summary.currentPassed;
        originalBehaviorFailure = $summary.originalBehaviorFailure; cleanup = $summary.cleanup.status; errors = $summary.errors }
}
if ($summary.status -eq 'passed') { exit 0 }
exit 1
