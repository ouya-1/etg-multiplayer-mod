#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('DualWield', 'Presentation')][string]$Suite = 'DualWield',
    [string]$ParserDirectory = $PSHOME,
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Output must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh direct TEMP child.'
}
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$generated = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$result = [ordered]@{
    issue = 1050; suite = $Suite; status = 'INCOMPLETE'; sourceHead = $null; baseline = 'cc9011c7'
    sourceMode = 'CURRENT_WORKTREE_FILES'; nativeExecution = $false; window = 'NOT_USED'
    boundary = 'DualWield extracts complete footer writer/reader, phase/operation, queue/drain/scene capture, operation ingest and reload casing scheduler/iterator. Unity state, database, coroutine clock, mounts and debris calls are models. Presentation reuses its existing member list and fixture assertions without invoking its historical runner; full PastSceneWire/Protocol/ReliableStream sources supply types, while Past view flags default to None and ghost material restore is an untested no-op boundary. Native input/cooldown, pose envelope, pixels, charged modules, Past behavior and full plugin build are not tested.'
    commands = @(); runs = @(); cleanup = 'NOT_ATTEMPTED'
}
$exitCode = 1
$expectedFailures = @(
    'twin-secondary-fire-keeps-primary-operation', 'twin-secondary-fire-no-second-schedule',
    'twin-secondary-fire-keeps-reload-window', 'twin-secondary-fire-no-second-six-shells',
    'fire-drain-keeps-secondary-operation', 'later-secondary-edge-keeps-primary-operation',
    'scene-capture-keeps-secondary-operation', 'primary-wrap-keeps-other-hand', 'secondary-wrap-keeps-other-hand'
)
$expectedChecks = @(
    'twin-footer-native-phases', 'twin-first-reload-schedules-once', 'twin-first-six-shells-before-next-click',
    'twin-secondary-fire-keeps-primary-operation', 'twin-secondary-edge-without-primary-edge',
    'twin-secondary-fire-no-second-schedule', 'twin-secondary-fire-keeps-reload-window',
    'twin-secondary-fire-no-second-six-shells', 'twin-stable-footer-does-not-reschedule', 'twin-idle-closes-reload',
    'twin-new-primary-reload-schedules-again', 'twin-new-primary-reload-emits-six',
    'fire-drain-advances-primary', 'fire-drain-keeps-secondary-operation',
    'later-secondary-edge-keeps-primary-operation', 'later-secondary-edge-advances-own-operation',
    'scene-capture-advances-primary', 'scene-capture-keeps-secondary-operation', 'scene-during-reload-keeps-both-operations',
    'primary-wrap-skips-zero', 'primary-wrap-keeps-other-hand', 'primary-stable-after-wrap',
    'secondary-wrap-skips-zero', 'secondary-wrap-keeps-other-hand', 'secondary-stable-after-wrap'
)
function Read-Source([string]$File, [string]$Revision) {
    if (-not $Revision) { return [IO.File]::ReadAllText((Join-Path $project $File)) }
    $lines = & git -C $project show ($Revision + ':' + $File)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read $Revision/$File" }
    return $lines -join "`n"
}
function Write-Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Extract-Product([hashtable]$Members, [string]$Control, [string]$Revision) {
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections; using System.Collections.Generic; using System.Diagnostics; using System.Globalization; using System.Text; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in ($Members.Keys | Sort-Object)) {
        $text = Read-Source ('src/' + $file) $Revision
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        $available = @($root.DescendantNodes() | Where-Object { $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
        $seen = [Collections.Generic.HashSet[int]]::new()
        foreach ($requested in $Members[$file]) {
            $name = $requested.TrimStart('?')
            $nodes = @($available | Where-Object {
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
                }
                return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -eq 0 -and $requested.StartsWith('?')) { continue }
            if ($nodes.Count -eq 0) { throw "Missing product member: $Control/$file/$name" }
            foreach ($node in $nodes) {
                if (-not $seen.Add($node.Span.Start)) { continue }
                $pieces.Add($text.Substring($node.Span.Start, $node.Span.Length))
                $spans.Add([ordered]@{control=$Control;file=$file;member=$name;
                    line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
            }
        }
    }
    $pieces.Add('} }')
    return Write-Generated "$Control-product.cs" ($pieces -join "`n")
}
function Invoke-Recorded([string]$Name, [string]$Program, [string[]]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Program
    $start.WorkingDirectory = $Out
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        if (-not $process.Start()) { throw "$Name did not start." }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timedOut = -not $process.WaitForExit($TimeoutSeconds * 1000)
        if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
        $commandExit = $process.ExitCode
        $outputPath = Join-Path $Out "$Name.stdout.log"
        $errorPath = Join-Path $Out "$Name.stderr.log"
        [IO.File]::WriteAllText($outputPath, $stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText($errorPath, $stderr.GetAwaiter().GetResult())
    } finally { $process.Dispose() }
    $record = [pscustomobject]@{name=$Name;program=$Program;arguments=$Arguments;exitCode=$commandExit;
        timedOut=$timedOut;stdout=$outputPath;stderr=$errorPath}
    $result.commands += $record
    Write-Host "$Name exit=$commandExit timedOut=$timedOut"
    if ($timedOut) { throw "$Name timed out; not a behavioral negative control." }
    return $record
}
try {
    $result.sourceHead = & git -C $project rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve HEAD.' }
    $result.baseline = & git -C $project rev-parse --verify 'cc9011c7^{commit}'
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve baseline cc9011c7.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $model = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WeaponPresentationTests.cs'))
    if ($Suite -eq 'DualWield') {
        $members = @{
            'EtgMultiplayerWeapons.cs' = @(
                'NoRemoteGun','WeaponSecondaryBlockSize','WeaponFooterSize','WeaponFooterOffset','WeaponSecondaryOffset',
                'WeaponPhaseOffset','OverrideColorOffset','FlatColorOffset','PhaseIdle','PhaseThrowPrep',
                'HandOffsetScale','WriteQuantised','ReadQuantised','RemoteSecondarySample','remoteSecondarySamples',
                'RemoteGunOperation','remoteGunOperations','GunVisualResource','RemoteGunFireSampleWindow',
                'remoteGunOperationSegments','remoteGunReloadWindows','remoteGunFooterMisses',
                'lastLocalGunId','lastLocalGunCollection','localGunSwitches','localEquipmentRevision','lifeOrbStateBits',
                'lastLocalSecondaryGunId','lastLocalSecondaryBaseSprite','lastLocalSecondaryCollectionHash',
                'lastLocalSecondaryContentHash','lastLocalSecondaryClipCount','lastLocalSecondaryPresent',
                'localSecondarySwitches','secondaryPresenceSamples','secondaryFooterMisses','remoteSecondarySamplesReceived',
                'descriptorResendAt','localOperationId','?localSecondaryOperationId','lastLocalPhase','lastSecondaryPhase',
                'gunSwitchedThisSample','localPhaseStartedAt','UpdateOperation','WriteWeaponFooter','IngestWeaponFooter',
                'WeaponFooterValid','GunPhase','GunStateFlags','GunInHand','SlashPhase','SlashLatchSeconds',
                'localSwordAnimWasPlaying','localSlashLatchUntil','localSlashUnobservableLogged',
                'LocalFlatColor','CollectionHash','GunContentHash','WeaponOwnerForSlot',
                'IngestRemoteGunOperation','BeginRemoteGunOperation','CloseRemoteGunReload','ResolveRemoteGunFire',
                'RemoteGunReloadDuration','StartRemoteReloadCasings','RemoteReloadCasingRoutine','RemoteReloadRoutineCurrent',
                'remoteReloadPeer','remoteReloadLastOp','RemoteReloadLog','RemoteReloadLogLimit','RemoteReloadLogSeconds',
                'remoteReloadLogs','remoteReloadLogAt','remoteReloadShells',
                'FlagFireCaptured','FlagFinalPool','FlagCriticalPool','FlagEmptyReload','FlagShotCountMask',
                'GunVfxFireNormal','GunVfxFireFinal','GunVfxFireCritical','GunVfxReloadNormal','GunVfxReloadEmpty',
                'GunVfxLifeOrbRelease','FlagLifeOrbRelease','GunVfxEventQueueCapacity','GunVfxEventsPerSample',
                'GunVfxEvent','gunVfxEvents','QueueGunVfxEvent','DrainGunVfxEvents','gunVfxCaptured','gunVfxDropped','gunVfxOverCap',
                'ReloadSceneSpawnPending','ReloadSceneDigPending','QueueReloadSceneEvent','ReloadSceneCaseFor','ReloadSceneLogLimit',
                'reloadScenePendingGun','reloadScenePendingBits','reloadSceneCaptured','reloadSceneDeferred',
                'reloadSceneCoalesced','reloadScenePendingDropped','reloadSceneDropped','reloadSceneLogs'
            )
            'EtgMultiplayerPlayerShots.cs' = @('RemoteGunClipFps')
        }
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model).GetRoot()
        $modelPieces = @($root.Usings | ForEach-Object { $_.ToString() })
        $modelPieces += @($root.Members | Where-Object {
            -not ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $_.Name.ToString() -ceq 'EtgMultiplayer')
        } | ForEach-Object { $_.ToFullString() })
        $modelPath = Write-Generated 'NativeModels.cs' ($modelPieces -join "`n")
        $fixturePath = Write-Generated 'DualWieldOperationTests.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'DualWieldOperationTests.cs')))
        $fixtures = @($modelPath, $fixturePath)
        $mainType = 'DualWieldOperationTests'
        $controls = @('candidate', 'baseline')
    } else {
        $tokens = $null
        $parseErrors = $null
        $runnerAst = [Management.Automation.Language.Parser]::ParseFile(
            (Join-Path $PSScriptRoot 'test_weapon_presentation.ps1'), [ref]$tokens, [ref]$parseErrors)
        if ($parseErrors.Count -ne 0) { throw 'Cannot parse the presentation member list.' }
        $assignment = @($runnerAst.FindAll({ param($node)
            $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -ceq '$members'
        }, $true))
        if ($assignment.Count -ne 1) { throw 'Expected one presentation member list.' }
        $tables = @($assignment[0].Right.FindAll({ param($node)
            $node -is [Management.Automation.Language.HashtableAst]
        }, $true))
        if ($tables.Count -ne 1) { throw 'Expected a literal presentation member table.' }
        $members = $tables[0].SafeGetValue()
        $protocol = Read-Source 'src/EtgMultiplayerProtocol.cs' ''
        $wire = [regex]::Match($protocol, 'public const byte Revision = (\d+);')
        if (-not $wire.Success) { throw 'Cannot read wire revision.' }
        $fixtures = @(Write-Generated 'WeaponPresentationTests.cs' ($model.Replace('/* REVISION */121', $wire.Groups[1].Value)))
        foreach ($name in @('WeaponDescriptorTests.cs', 'WeaponPresentationTickTests.cs')) {
            $fixtures += Write-Generated $name ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $name)))
        }
        foreach ($name in @('EtgMultiplayerPastSceneWire.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs')) {
            $fixtures += Write-Generated $name (Read-Source ('src/' + $name) '')
        }
        $mainType = 'EtgMultiplayer.EtgMultiplayerPlugin'
        $controls = @('candidate')
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    foreach ($control in $controls) {
        $revision = if ($control -eq 'baseline') { $result.baseline } else { '' }
        $product = Extract-Product $members $control $revision
        $exe = Join-Path $Out "$control.exe"
        $generated.Add($exe)
        $arguments = @('/nologo','/noconfig','/utf8output','/codepage:65001','/langversion:5',"/main:$mainType","/out:$exe",
            "/reference:$(Join-Path $framework 'System.dll')","/reference:$(Join-Path $framework 'System.Core.dll')",$product) + $fixtures
        $compile = Invoke-Recorded "$control-compile" (Join-Path $framework 'csc.exe') $arguments
        if ($compile.exitCode -ne 0) { throw "$control compilation failed; not a behavioral negative control." }
        $run = Invoke-Recorded "$control-test" $exe @()
        $lines = @(Get-Content -LiteralPath $run.stdout)
        $lines | Write-Host
        $prefix = if ($Suite -eq 'DualWield') { 'DUAL_WIELD_OPERATION' } else { 'WEAPON' }
        $summary = @($lines | Where-Object { $_ -match "^$prefix " })
        if ($summary.Count -ne 1) { throw "$control did not finish." }
        $pattern = if ($Suite -eq 'DualWield') {
            '^DUAL_WIELD_OPERATION checks=(\d+) failures=(\d+) errors=(\d+) native=false$'
        } else { '^WEAPON checks=(\d+) failures=(\d+) nativeUnityExecution=false$' }
        $match = [regex]::Match($summary[0], $pattern)
        if (-not $match.Success) { throw "$control invalid summary." }
        $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' })
        $failures = @($lines | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { $_.Substring(5) })
        $errors = @($lines | Where-Object { $_ -match '^(ERROR|CASE_ERROR) ' })
        $result.runs += [ordered]@{control=$control;exitCode=$run.exitCode;checks=[int]$match.Groups[1].Value;failures=$failures;errors=$errors}
        if ($errors.Count -ne 0 -or $outcomes.Count -eq 0 -or
            [int]$match.Groups[1].Value -ne $outcomes.Count -or [int]$match.Groups[2].Value -ne $failures.Count) {
            throw "$control incomplete or erroneous execution."
        }
        if ($Suite -eq 'DualWield') {
            $names = @($outcomes | ForEach-Object { $_.Substring(5) })
            if ([int]$match.Groups[3].Value -ne 0 -or $outcomes.Count -ne $expectedChecks.Count -or
                @(Compare-Object ($expectedChecks | Sort-Object) ($names | Sort-Object)).Count -ne 0) {
                throw "$control did not execute the exact check set."
            }
        }
        if ($control -eq 'baseline') {
            if ($run.exitCode -ne 1 -or $failures.Count -ne $expectedFailures.Count -or
                @(Compare-Object ($expectedFailures | Sort-Object) ($failures | Sort-Object)).Count -ne 0) {
                throw 'Baseline did not fail at exactly the nine target assertions.'
            }
        } elseif ($run.exitCode -ne 0 -or $failures.Count -ne 0) { throw 'Candidate failed.' }
    }
    $result.status = 'PASS_OFFLINE'
    $exitCode = 0
} catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
} finally {
    $canWriteResult = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) { throw 'Cleanup escapes TEMP child.' }
        Assert-PlainAncestors $Out
        $directory = Get-Item -LiteralPath $Out -Force
        if (-not $directory.PSIsContainer -or
            (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) {
            throw 'Output owner or type changed.'
        }
        $canWriteResult = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $candidateProcess = $_
            $usesOutput = $candidateProcess.ExecutablePath -and
                $candidateProcess.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $usesOutput -and $candidateProcess.CommandLine) {
                foreach ($path in $generated) {
                    if ($candidateProcess.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                        $usesOutput = $true
                        break
                    }
                }
            }
            $candidateProcess.ProcessId -ne $PID -and $usesOutput
        })
        if ($live.Count -ne 0) { throw 'Generated outputs still have live consumers.' }
        $removable = [Collections.Generic.List[string]]::new()
        foreach ($path in $generated) {
            $resolved = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($resolved) -ine $Out) { throw 'Cleanup path escapes output.' }
            if (-not (Test-Path -LiteralPath $resolved)) { continue }
            $item = Get-Item -LiteralPath $resolved -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $resolved).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) {
                throw 'Generated file owner or type changed.'
            }
            $removable.Add($resolved)
        }
        foreach ($path in $removable) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_GENERATED_SOURCES_AND_EXECUTABLES; RETAINED_LOGS_SPANS_RESULT'
    } catch {
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
        $exitCode = 1
    }
    if ($canWriteResult) {
        foreach ($name in @('spans.json','result.json')) {
            if (Test-Path -LiteralPath (Join-Path $Out $name)) { throw 'Evidence output unexpectedly exists.' }
        }
        $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
        $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
    $result | ConvertTo-Json -Depth 8
}
exit $exitCode
