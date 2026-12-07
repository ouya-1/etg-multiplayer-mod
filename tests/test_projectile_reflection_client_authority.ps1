param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectFailure,
    [switch]$InstallOnly,
    [switch]$TraceEntry,
    [switch]$KnifeReflectionTail,
    [switch]$CompileOnly,
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$ParserDirectory = $PSHOME
)
if ($KnifeReflectionTail) {
    if ($Source -or $InstallOnly -or $TraceEntry) { throw 'KnifeReflectionTail uses the worktree source and its own diagnostic mode.' }
    & (Join-Path $PSScriptRoot 'test_KnifeReflectionTail_temp.ps1') -Out $Out -Baseline:$ExpectFailure -CompileOnly:$CompileOnly
    return
}
if ($CompileOnly) { throw 'CompileOnly is supported by KnifeReflectionTail only.' }
# The install-only diagnostic is its own verdict. Combining it with the expected-failure
# mode would let one mode's expectation cover the other's result, so the conflict is
# refused before anything is generated. The trace is a read-only observation of a normal
# run and is refused alongside both, so no mode can borrow another's expectation.
if ($InstallOnly -and $ExpectFailure) {
    throw 'install-only cannot be combined with expected failure.'
}
if ($TraceEntry -and ($InstallOnly -or $ExpectFailure)) {
    throw 'trace-entry observes a normal run and cannot be combined with install-only or expected failure.'
}
$ObserveEntry = [bool]$TraceEntry
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
$workspace = [IO.Path]::GetFullPath($project)
if (-not $Out.StartsWith($workspace + [IO.Path]::DirectorySeparatorChar,
    [StringComparison]::OrdinalIgnoreCase)) { throw 'Test identity output must stay within the workspace.' }
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }

# Real generation receipts. The shared prune entry is the only sanctioned
# recorder: it writes run-start.json before any artifact is born and
# run-completed.json after the last one, binding this script's own identity and
# this process. It accepts exactly the local/<name>-<yyyymmdd> shape, so an
# evidence directory outside it runs without a receipt instead of faking one.
$pruneRecorder = Join-Path $project 'tools/prune_local_outputs.ps1'
. $pruneRecorder
$pruneRun = $null
$relativeOut = [IO.Path]::GetRelativePath($workspace, $Out).Replace('\', '/')
if ($relativeOut -cmatch '^local/[A-Za-z0-9_-]+-\d{8}(?:-[A-Za-z0-9]+)*$') {
    $pruneRun = Start-PruneOutputRun -Output $relativeOut -Producer $PSCommandPath `
        -GeneratedNames @('test.log', 'compile.log')
}

# Scratch is an exclusive GUID directory under the machine temp root. Every
# generated artifact -- the extracted product members, the executable, the
# compiler and runtime logs -- is born and dies inside it, so a run never needs
# the shared local/ prune entry and never accumulates build residue there. The
# workspace only receives the lightweight identity/result receipt.
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$work = Join-Path $tempRoot ('etg-reflection-' + [Guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $work) { throw "Scratch name collision: $work" }

# A scratch path that runs through a reparse point would silently redirect the
# generated artifacts and the deletion, so the whole chain is verified first.
function Assert-NoReparse([string]$Path) {
    $current = Get-Item -LiteralPath ([IO.Path]::GetFullPath($Path)) -Force
    while ($null -ne $current) {
        if (($current.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Reparse point on the scratch chain: $($current.FullName)"
        }
        $parent = [IO.Directory]::GetParent($current.FullName)
        if ($null -eq $parent) { break }
        $current = Get-Item -LiteralPath $parent.FullName -Force
    }
}

$pruneRecorder = Join-Path $project 'tools/prune_local_outputs.ps1'
$complete = @(foreach ($name in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerProjectileReflectionHandoff.cs', 'EtgMultiplayerProjectileReflectionObservation.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionAgunim.cs',
    'EtgMultiplayerProjectileReflectionNative.cs', 'EtgMultiplayerProjectileReflectionCallers.cs',
    'EtgMultiplayerProjectileReflectionReplicaState.cs', 'EtgMultiplayerProjectileReflectionReplicas.cs',
    'EtgMultiplayerProjectileReflectionDelivery.cs', 'EtgMultiplayerProjectileReflectionMessages.cs',
    'EtgMultiplayerTransport.cs', 'EtgMultiplayerProjectileReflectionTransportWire.cs',
    'EtgMultiplayerProjectileReflectionTransport.cs', 'EtgMultiplayerProjectileReflectionLeaseDiscovery.cs',
    'EtgMultiplayerProjectileDescriptorWire.cs',
    # #248 F13 (a2)：抽取的 TickProjectileSync/HandleProjectileSnapshot 现在引用源时钟/出生组/记录编码类型。
    'EtgMultiplayerProjectileMotion.cs', 'EtgMultiplayerProjectileWire.cs',
    'EtgMultiplayerBirthGroupPolicy.cs')) {
    Join-Path $Source $name
})
$world = Join-Path $Source 'EtgMultiplayerProjectiles.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileReflectionNativeTests.cs'
$callerFixture = Join-Path $PSScriptRoot 'ProjectileReflectionCallerTests.cs'
$agunimFixture = Join-Path $PSScriptRoot 'ProjectileReflectionAgunimStateTests.cs'
$quarantineFixture = Join-Path $PSScriptRoot 'ProjectileReflectionQuarantineTests.cs'
$replicaFixture = Join-Path $PSScriptRoot 'ProjectileReflectionReplicaTests.cs'
$leaseFixture = Join-Path $PSScriptRoot 'ProjectileReflectionLeaseDiscoveryTests.cs'
$reviewFixture = Join-Path $PSScriptRoot 'ProjectileReflectionRetirementReviewTests.cs'
$clientFixture = Join-Path $PSScriptRoot 'ProjectileReflectionClientAuthorityTests.cs'
$core = Join-Path $GameRoot 'BepInEx/core'
$libraries = @(foreach ($name in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
    Join-Path $core $name
})
$parser = $ParserDirectory
$parsers = @(foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Join-Path $parser "$name.dll"
})
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
# The compiler is bound by identity, not by path. csc.exe reads an implicit
# csc.rsp sitting next to it and silently pulls in every reference that file
# names, plus mscorlib. Pinning only a hand-picked subset of framework DLLs
# would leave the rest of the real compilation set unwatched, so every /r:
# line is resolved and pinned individually -- and an unresolved line fails the
# binding outright instead of quietly shrinking the fence.
$cscDirectory = [IO.Path]::GetDirectoryName($csc)
$cscResponse = Join-Path $cscDirectory 'csc.rsp'
$cscResponseLines = @(Get-Content -LiteralPath $cscResponse)
$frameworkNames = [Collections.Generic.List[string]]::new()
# mscorlib is not named in csc.rsp: the compiler adds it implicitly, so it is
# part of the real reference set and has to be pinned like the rest.
$null = $frameworkNames.Add('mscorlib.dll')
foreach ($line in $cscResponseLines) {
    if ($line -match '^\s*/r:\s*(?<name>.+?)\s*$') { $null = $frameworkNames.Add($Matches['name']) }
}
$frameworkAssemblies = @(foreach ($name in $frameworkNames) {
    $path = Join-Path $cscDirectory $name
    $present = Test-Path -LiteralPath $path -PathType Leaf
    [ordered]@{name=$name;path=$path;present=[bool]$present
        bytes=$(if ($present) { (Get-Item -LiteralPath $path).Length } else { 0 })
        sha256=$(if ($present) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash } else { 'ABSENT' })}
})
$frameworkPaths = @(foreach ($item in $frameworkAssemblies) { if ($item.present) { $item.path } })
if ($frameworkPaths.Count -ne $frameworkAssemblies.Count) {
    throw 'An implicit csc.rsp reference could not be resolved; refusing to fence a partial compiler binding.'
}
$cscBinding = [ordered]@{compiler=$csc
    compilerSha256=(Get-FileHash -LiteralPath $csc -Algorithm SHA256).Hash
    responseFile=$cscResponse
    responseFilePresent=(Test-Path -LiteralPath $cscResponse)
    responseFileSha256=$(if (Test-Path -LiteralPath $cscResponse) {
        (Get-FileHash -LiteralPath $cscResponse -Algorithm SHA256).Hash } else { 'ABSENT' })
    responseLineCount=$cscResponseLines.Count
    implicitMscorlib='mscorlib.dll'
    referenceCount=$frameworkAssemblies.Count
    referenceBytes=[int64](($frameworkAssemblies | ForEach-Object { [int64]$_.bytes } | Measure-Object -Sum).Sum)
    framework=@($frameworkAssemblies)
}
# The recorder is kept in the identity manifest purely as a source of truth for
# what the previous entry used to do; the new entry does not call into it.
$inputs = $complete + @($world, $fixture, $callerFixture, $agunimFixture, $quarantineFixture,
    $replicaFixture, $leaseFixture, $reviewFixture, $clientFixture, $PSCommandPath, $pruneRecorder, $csc) +
    $libraries + $parsers + @($cscResponse) + $frameworkPaths
$identity = @(foreach ($path in $inputs) {
    $item = Get-Item -LiteralPath $path
    [ordered]@{path=$item.FullName;bytes=$item.Length;sha256=(Get-FileHash -LiteralPath $path).Hash}
})
$result = [ordered]@{
    status='INCOMPLETE';source=$Source;out=$Out;expectedFailure=[bool]$ExpectFailure
    # The diagnostic declares its own identity before anything can fail, so a compile
    # failure, a timeout or an input hash failure still describes a diagnostic with no
    # business checks instead of leaving a business checks=0 placeholder behind.
    mode=$(if ($InstallOnly) { 'INSTALL_ONLY' } elseif ($ObserveEntry) { 'TRACE_ENTRY' } else { 'BUSINESS' })
    diagnostic=$(if ($InstallOnly) { 'INSTALL_ONLY' } elseif ($ObserveEntry) { 'TRACE_ENTRY' } else { $null })
    checks=$(if ($InstallOnly -or $ObserveEntry) { $null } else { 0 })
    # Attached at initialisation, so a run that dies before the summary is parsed still
    # carries a diagnostic record instead of none. truncated starts unknown and is only
    # ever set from a real close or truncation record.
    entryDiagnostic=[ordered]@{
        requested=[bool]$ObserveEntry;mode=$(if ($ObserveEntry) { 'TRACE_ENTRY' } else { 'OFF' })
        raw=@();covered=@();patched=@();faults=@();truncated=$null;complete=$false
    }
    nativeUnityExecution=$false;nativeReflectionExecution=$false;networkExecution=$false
    # The install-only diagnostic has not proven any installation yet, so the initial
    # value is unknown with its reason rather than a bare true that would claim execution
    # before the compiler or the installer ever ran. Only a verified PASS with
    # INSTALLED=1 and exit 0 may claim it.
    harmonyExecution=$(if ($InstallOnly) { $null } else { $true })
    pluginHookExecution=$(if ($InstallOnly) { $null } else { $true })
    executionUnknownReason=$(if ($InstallOnly) { 'Install-only diagnostic: hook installation is unproven until a PASS with INSTALLED=1 and exit 0 is verified.' } else { $null })
    compilation='Seventeen complete product files plus the verbatim world registration, hook and cleanup members extracted from EtgMultiplayerProjectiles.cs'
    boundary='The client arbitration path (prefix -> BeforeProjectileReflection) runs against real product code under a real CLR Harmony patch; lease identities come from the product codec. The authenticated transport peer, the physical network, Unity and the native ReflectBullet body remain explicit stand-ins.'
    inputBinding='Direct original inputs with before/after SHA256; only extracted members and the executable are generated'
    scratchMode='exclusive GUID directory under the machine temp root, removed in finally; the workspace keeps only this receipt'
    failures=@();invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path}
}
$result.cscBinding = $cscBinding
# Every child is a bounded process: registered by handle, PID and start time the
# instant it launches, read with a bounded EOF, and killed with its tree if it
# overruns. Nothing is ever launched through a pipeline whose end nobody owns.
$processRecords = [Collections.Generic.List[object]]::new()
function Invoke-BoundedProcess([string]$File, [string[]]$Arguments, [string]$LogPath, [int]$TimeoutMs) {
    $record = [ordered]@{file=$File;pid=0;startTimeUtc=$null;exitCode=$null;timedOut=$false
        boundedEof=$false;logPath=$LogPath;logBytes=0;logSha256=$null;logVerified=$false;exited=$false}
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $File
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $null = $info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $info
    try {
        $null = $process.Start()
        # Registered before anything else can throw. A child that exists must stay
        # traceable even if reading its start time or its streams fails.
        $record.pid = $process.Id
        $record.registered = $true
        $processRecords.Add($record)
        try { $record.startTimeUtc = $process.StartTime.ToUniversalTime().ToString('o') }
        catch { $record.startTimeError = $_.Exception.Message }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $exitedInTime = $process.WaitForExit($TimeoutMs)
        # Bounded EOF. GetAwaiter().GetResult() on a stream that never closes is
        # exactly the unbounded wait this fixture must not have: the read tasks
        # are waited on inside the same bound and reported, not trusted.
        $eofInTime = [Threading.Tasks.Task]::WaitAll(@($stdout, $stderr), $TimeoutMs)
        if (-not $exitedInTime -or -not $eofInTime) {
            $record.timedOut = $true
            $record.killIssued = $true
            try { $process.Kill($true) } catch { }
            $null = $process.WaitForExit(15000)
            $null = [Threading.Tasks.Task]::WaitAll(@($stdout, $stderr), 15000)
        }
        $record.stdoutComplete = $stdout.IsCompleted
        $record.stderrComplete = $stderr.IsCompleted
        $record.eofBounded = $stdout.IsCompleted -and $stderr.IsCompleted
        $outText = if ($stdout.IsCompleted) { $stdout.Result } else { '' }
        $errText = if ($stderr.IsCompleted) { $stderr.Result } else { '' }
        $record.exited = $process.HasExited
        if ($record.exited) { $record.exitCode = $process.ExitCode }
        $bytes = [Text.Encoding]::UTF8.GetBytes($outText + $errText)
        $stream = [IO.File]::Open($LogPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try { $stream.Write($bytes, 0, $bytes.Length); $stream.Flush($true) } finally { $stream.Dispose() }
        $readBack = [IO.File]::ReadAllBytes($LogPath)
        $record.logBytes = $readBack.Length
        $record.logSha256 = (Get-FileHash -LiteralPath $LogPath).Hash
        $writtenSha = [BitConverter]::ToString(
            [Security.Cryptography.SHA256]::Create().ComputeHash($bytes)).Replace('-', '')
        # Content, not just length: a truncated write and a same-length rewrite
        # both have to fail the read-back.
        $record.logVerified = $readBack.Length -eq $bytes.Length -and $record.logSha256 -eq $writtenSha
    } finally {
        # The Process object stays alive on the record. The closing gate has to ask
        # a live handle whether the child is terminal; disposing here would leave
        # only a cached bool, which is exactly the hole this gate closes.
        $record.process = $process
    }
    return $record
}

# Closing gate for one child. It counts as gone only when its own handle says it
# is terminal, both streams reached EOF successfully, its launch identity was
# established, and its log read back. Anything unverifiable is BLOCKED -- a
# failed query is never treated as proof that the process disappeared.
function Test-ProcessQuiescent([object]$Record) {
    if ($Record -eq $null) { return $false }
    if (-not $Record.registered -or $Record.pid -le 0) { return $false }
    if ([string]::IsNullOrEmpty($Record.startTimeUtc)) { return $false }
    if (-not $Record.eofBounded -or -not $Record.stdoutComplete -or -not $Record.stderrComplete) { return $false }
    if (-not $Record.logVerified -or $Record.timedOut) { return $false }
    try {
        if ($Record.process -eq $null) { return $false }
        $Record.process.Refresh()
        return $Record.process.HasExited
    } catch {
        $Record.queryError = $_.Exception.Message
        return $false
    }
}

# The only shape a child ever takes in the payload. The live Process object stays
# in the private registry above and is never serialized: a record that carries a
# handle must not be able to leak one back out through any field.
function Get-ProcessProjection([object]$Record) {
    if ($Record -eq $null) { return $null }
    return [ordered]@{file=$Record.file;pid=$Record.pid;startTimeUtc=$Record.startTimeUtc
        exitCode=$Record.exitCode;timedOut=$Record.timedOut;eofBounded=$Record.eofBounded
        stdoutComplete=$Record.stdoutComplete;stderrComplete=$Record.stderrComplete
        logVerified=$Record.logVerified;logSha256=$Record.logSha256;registered=$Record.registered
        quiescent=(Test-ProcessQuiescent $Record);queryError=$Record.queryError}
}
# Live descendants of the children this run launched, plus anything on the box
# that currently names the scratch path on its command line or executable path.
# A failed query returns $null, and $null is BLOCKED -- never "nothing there".
function Get-ScratchObservers([int[]]$Roots, [string]$Path) {
    $all = $null
    try {
        $all = @(Get-CimInstance -ClassName Win32_Process -ErrorAction Stop |
            Select-Object ProcessId, ParentProcessId, Name, CommandLine, ExecutablePath)
    } catch { return $null }
    $live = @()
    $frontier = @($Roots)
    $depth = 0
    while ($frontier.Count -gt 0 -and $depth -lt 8) {
        $depth++
        $next = @()
        foreach ($candidate in $all) {
            if ($frontier -contains [int]$candidate.ParentProcessId) {
                $live += $candidate
                $next += [int]$candidate.ProcessId
            }
        }
        $frontier = $next
    }
    $needle = $Path.ToLowerInvariant()
    $consumers = @($all | Where-Object {
        ($_.CommandLine -ne $null -and $_.CommandLine.ToLowerInvariant().Contains($needle)) -or
        ($_.ExecutablePath -ne $null -and $_.ExecutablePath.ToLowerInvariant().Contains($needle))
    })
    return [ordered]@{descendants=@($live);consumers=@($consumers)}
}
# The receipt directory is created exactly once, by this run, or not at all. A
# directory that appeared while the run was working belongs to somebody else and
# is never reused; the ancestry is re-verified at this instant, not merely at the
# start of the body. Returning $false means: write nothing here.
function Open-ReceiptDirectory([string]$Path, $OwnedRun) {
    try {
        if (Test-Path -LiteralPath $Path) {
            # Start-PruneOutputRun already created this directory, so "it exists"
            # cannot mean "someone else owns it". The only directory this run may
            # adopt is the one its own verified run created: same project, same
            # process and process start, the same bound output path, and a
            # run-start.json carrying the same runId and output. Everything else
            # stays refused -- existence alone is never a licence to write.
            if (-not $OwnedRun) { return $false }
            if ($OwnedRun.project -cne $project) { return $false }
            if ($OwnedRun.record.processId -ne $PID) { return $false }
            if ($OwnedRun.record.processStartedUtc -cne `
                (Get-Process -Id $PID).StartTime.ToUniversalTime().ToString('o')) { return $false }
            if ([IO.Path]::GetFullPath((Join-Path $project $OwnedRun.record.output)) -cne `
                [IO.Path]::GetFullPath($Path)) { return $false }
            Assert-NoReparse $Path
            $startPath = Join-Path $Path 'run-start.json'
            if (-not (Test-Path -LiteralPath $startPath)) { return $false }
            $receipt = Get-Content -LiteralPath $startPath -Raw |
                ConvertFrom-Json -AsHashtable -DateKind String
            if ($receipt.runId -cne $OwnedRun.record.runId) { return $false }
            if ($receipt.output -cne $OwnedRun.record.output) { return $false }
        } else {
            Assert-NoReparse ([IO.Path]::GetDirectoryName($Path))
            $null = New-Item -ItemType Directory -Path $Path -ErrorAction Stop
        }
        $item = Get-Item -LiteralPath $Path -Force
        if (-not $item.PSIsContainer) { return $false }
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { return $false }
        Assert-NoReparse $Path
        return $true
    } catch { return $false }
}
$scratch = [ordered]@{path=$work;created=$false;produced=@();removed=$false;residueBytes=0}
$result.scratch = $scratch
# The receipt directory is a privilege, not a default. It stays unusable until
# the ancestry audit below has actually passed, so a rejected parent chain can
# never be written into -- not by the body, and not by the finally.
$outUsable = $false
$result.receiptScope = 'new local receipt directory; refused after a failed ancestry audit'
try {
    Assert-NoReparse $tempRoot
    Assert-NoReparse $workspace
    # The receipt directory's own ancestry is verified before anything may write
    # into it, so the finally can never create it through a reparse point.
    Assert-NoReparse ([IO.Path]::GetDirectoryName($Out))
    $outUsable = $true
    $null = New-Item -ItemType Directory -Path $work
    $scratch.created = $true
    Assert-NoReparse $work
    foreach ($path in $parsers) { Add-Type -Path $path }
    $text = [IO.File]::ReadAllText($world)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $generated = [Text.StringBuilder]::new()
    $null = $generated.Append("using System;`nusing System.Collections.Generic;`nusing System.Reflection;`nusing HarmonyLib;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    $spans = [Collections.Generic.List[object]]::new()
    function Append-Member([string]$name, [string]$kind) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            $candidate = $_
            if ($candidate.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
            switch ($kind) {
                'method' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $candidate.Identifier.ValueText -eq $name }
                'field' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $candidate.Declaration.Variables.Identifier.ValueText -contains $name }
                'class' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $candidate.Identifier.ValueText -eq $name }
            }
        })
        if ($nodes.Count -eq 0 -and $name -eq 'projectileTrailStoppingField') { return }
        if ($nodes.Count -ne 1) { throw "Expected one projectile member: $name ($($nodes.Count))" }
        $node = $nodes[0]
        $spans.Add([ordered]@{source=$world;sha256=(Get-FileHash -LiteralPath $world).Hash
            member=$name;kind=$kind;start=$node.Span.Start;length=$node.Span.Length
            sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line+1;generatedStart=$generated.Length})
        $null = $generated.Append($text.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
    }
    Append-Member 'NetworkProjectile' 'class'
    foreach ($name in @('hostProjectiles', 'hostProjectileIds', 'remoteProjectiles', 'remoteProjectileIds',
        'pendingProjectiles', 'nextProjectileId', 'projectileSequence', 'ProjectileRecordSize',
        'MsgProjectileSnapshot', 'ProjectileSnapshotInterval', 'projectileTrailStoppingField')) { Append-Member $name 'field' }
    # #248 F13 (a2)：TickRemoteProjectiles（真实抽取）应用的复用 scratch/排序成员，同 native 夹具口径。
    foreach ($name in @('scratchPendingProjectileIds', 'scratchExpiredProjectileIds',
        'scratchRemoteProjectileStates', 'remoteProjectileTickActive', 'pendingProjectileOrder')) {
        Append-Member $name 'field'
    }
    Append-Member 'ComparePendingProjectiles' 'method'
    foreach ($name in @('InstallProjectileHooks', 'NetworkProjectileUpdate', 'NetworkProjectileReused',
        'RegisterHostProjectile', 'WatchProjectile', 'OnNetworkProjectileDestroyed', 'RemoveHostProjectile',
        'ReadHostProjectile', 'ClearProjectileState', 'TryFindEnemyActor', 'BroadcastProjectileChunk',
        'IsProjectileSampleNewer', 'HandleProjectileSnapshot', 'ApplyProjectileVisual',
        'TickProjectileSync', 'HandleProjectileRemove', 'DestroyRemoteProjectile',
        # #248 F13 (a2)：产品把收端逐 tick 从 TickProjectileSync 抽出（#246），且 #248 抽取了记录编码。
        # 夹具的"收包→物化→逐帧更新"链路依赖这两个真实成员；其余新依赖在夹具内最小桩。
        'TickRemoteProjectiles', 'WriteProjectileRecord')) { Append-Member $name 'method' }
    . (Join-Path $PSScriptRoot 'ReflectionWorldMembers.ps1')
    $null = $generated.Append((Get-ReflectionWorldMembers $Source) -join "`n")
    $null = $generated.Append("private void RestorePreparedDestroyedState(uint preparedId, Projectile projectile) { preparedHideStates.Remove(preparedId); }`n} }`n")
    $generatedPath = Join-Path $work 'ReflectionNativeProductMembers.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $result.generatedSha256 = (Get-FileHash -LiteralPath $generatedPath).Hash
    $exe = Join-Path $work 'projectile-reflection-client-authority.exe'
    # The observation entry runs the same frozen suite and the same inputs; the default
    # entry, which installs no observer, stays the default.
    $mainType = if ($ObserveEntry) {
        'EtgMultiplayer.ReflectionClientAuthorityTraceCaptureEntry'
    } else { 'EtgMultiplayer.ReflectionClientAuthorityCaptureEntry' }
    $arguments = @('/nologo', '/warn:0', '/langversion:5', '/target:exe',
        "/main:$mainType", "/out:$exe") +
        @($libraries | ForEach-Object { "/r:$_" }) + $complete +
        @($generatedPath, $fixture, $callerFixture, $agunimFixture, $quarantineFixture, $replicaFixture,
          $leaseFixture, $reviewFixture, $clientFixture)
    $result.compileCommand = @($csc) + $arguments
    $compiler = Invoke-BoundedProcess $csc $arguments (Join-Path $work 'compile.log') 300000
    $result.compilerProcess = Get-ProcessProjection $compiler
    $result.compilerExit = $compiler.exitCode
    if ($compiler.timedOut) { throw "Compile exceeded its bound: $work\compile.log" }
    if ($result.compilerExit -ne 0) { throw "Compile failed: $work\compile.log" }
    # The fixture only runs when the compile child closed cleanly: bounded EOF on
    # both streams, log read back, no timeout, identity established. A lost EOF
    # or an unreadable log is a terminal state, never something to run an
    # executable through.
    if (-not (Test-ProcessQuiescent $compiler)) {
        throw "The compiler did not close cleanly; refusing to run the fixture."
    }
    $fixtureArguments = @($core)
    if ($InstallOnly) { $fixtureArguments += 'install-only' }
    $fixtureRun = Invoke-BoundedProcess $exe $fixtureArguments (Join-Path $work 'test.log') 600000
    $result.fixtureProcess = Get-ProcessProjection $fixtureRun
    $result.testExit = $fixtureRun.exitCode
    $lines = @(Get-Content -LiteralPath (Join-Path $work 'test.log'))
    # Preserve partial traces before timeout, summary, and input validation.
    $traceAll = @($lines | Where-Object { $_ -like 'ENTRY_TRACE*' })
    $result.entryDiagnostic.raw = $traceAll
    if ($ObserveEntry) {
        $traceRecords = @($traceAll | Where-Object { $_ -clike 'ENTRY_TRACE|*' })
        $result.entryDiagnostic.covered = @($traceRecords | ForEach-Object {
            if ($_ -cmatch '\|gate=([^|]+)\|') { $Matches[1] }
        } | Sort-Object -Unique)
        $result.entryDiagnostic.patched = @($traceAll | ForEach-Object {
            if ($_ -cmatch '^ENTRY_TRACE_PATCH\|gate=([^|]+)\|status=patched$') { $Matches[1] }
        })
        $result.entryDiagnostic.faults = @($traceAll | Where-Object { $_ -clike 'ENTRY_TRACE_FAULT|*' })
        foreach ($gate in @('ClientCase', 'Contact', 'ProjectileReflectionCallerPrefix',
            'TryDeferProjectionEntry', 'ClassifyClientReflectionProjection', 'ReadReflectionEntryFields',
            'ReflectionEntryGuardAllows', 'ForwardClientReflectionRequest', 'ExecuteGrantedClientReflection',
            'QueueProjectileReflectionLeaseQueries', 'ReadHostProjectileReflectionLease',
            'ApplyProjectileReflectionLeaseReply')) {
            if (@($result.entryDiagnostic.patched | Where-Object { $_ -ceq $gate }).Count -ne 1) {
                $result.entryDiagnostic.faults += "Missing or duplicate patch record: $gate"
            }
        }
        $ends = @($traceAll | Where-Object { $_ -clike 'ENTRY_TRACE_END|*' })
        if ($ends.Count -eq 1 -and $ends[0] -cmatch
            '^ENTRY_TRACE_END\|truncated=(True|False)\|records=(\d+)\|contactsOpen=(\d+)\|replaysOpen=(\d+)$') {
            $result.entryDiagnostic.truncated = $Matches[1] -ceq 'True'
            $recordCount = 0
            if (-not [int]::TryParse($Matches[2], [ref]$recordCount) -or
                $recordCount -ne $traceRecords.Count -or $Matches[3] -cne '0' -or $Matches[4] -cne '0') {
                $result.entryDiagnostic.faults += 'Trace close record disagrees with records or open scopes.'
            }
        } else { $result.entryDiagnostic.faults += 'Missing or malformed trace close record.' }
        foreach ($gate in @('CaseStart', 'CaseEnd', 'ContactEnter', 'ContactExit')) {
            if ($gate -cnotin $result.entryDiagnostic.covered) {
                $result.entryDiagnostic.faults += "Target case observation missing: $gate"
            }
        }
        $result.entryDiagnostic.complete = $result.entryDiagnostic.truncated -ceq $false -and
            $result.entryDiagnostic.faults.Count -eq 0
    }
    $result.failures = @($lines | Where-Object { $_ -like 'FAIL *' })
    $summary = @($lines | Select-String '^REFLECTION_CLIENT_AUTHORITY_CHECKS=(\d+) FAIL=(\d+)$')
    # The capture entry reports a real failure field by field, because
    # Exception.ToString() is exactly what breaks in this environment, and every field
    # travels base64 so a multi-line message cannot be mispaired with its type. This runs
    # before the summary check on purpose: a wrapped crash produces no summary, and the
    # throw below must not be the first thing that reads the log. The raw lines and an
    # incrementally filled structure are attached to the result before anything is
    # validated, so a malformed field still leaves its evidence in result.json instead of
    # being swallowed by that throw.
    $captureRaw = @($lines | Where-Object { $_ -like 'CAPTURE_*' })
    $capture = [ordered]@{
        captured = $false
        complete = $false
        # No evidence yet: a missing or illegal truncated marker is unknown, not False.
        truncated = $null
        truncatedReason = $null
        truncatedReasonDecoded = $false
        truncatedReasonBase64 = $null
        depth = 0
        levels = @()
        targetType = $null
        targetMethod = $null
        targetTailName = $null
        unknownReason = 'The capture entry recorded no exception for this run.'
        parseError = $null
    }
    $result.capture = $capture
    $result.captureRaw = $captureRaw
    if ($captureRaw.Count -gt 0) {
        # A CAPTURE_* line without exactly one exception marker is not evidence of a clean
        # run: the entry writes that marker whenever it captured, so a missing or repeated
        # marker is a malformed record. It is reported as one, never read as "no
        # exception". The same applies to the truncated marker, which must appear exactly
        # once and be strictly True or False -- a missing marker is not False, and a
        # repeated True is not accepted. The exception state and the truncated state are
        # checked as two separate questions, so one being sound never covers the other.
        $markerLines = @($lines | Where-Object { $_ -eq 'CAPTURE_EXCEPTION=True' })
        $truncatedLines = @($lines | Where-Object { $_ -like 'CAPTURE_TRUNCATED=*' })
        $reasonLines = @($lines | Where-Object { $_ -like 'CAPTURE_TRUNCATED_REASON=*' })
        $faults = @()
        $markerSound = $markerLines.Count -eq 1
        if (-not $markerSound) {
            $faults += "The capture exception marker is missing or ambiguous (found $($markerLines.Count))."
        }
        $truncatedValue = $null
        if ($truncatedLines.Count -ne 1) {
            $faults += "The capture truncated marker is missing or ambiguous (found $($truncatedLines.Count))."
        } else {
            $truncatedValue = $truncatedLines[0] -replace '^CAPTURE_TRUNCATED=', ''
            if ($truncatedValue -cne 'True' -and $truncatedValue -cne 'False') {
                $faults += 'The capture truncated marker is neither True nor False.'
                $truncatedValue = $null
            }
        }
        if ($markerSound) {
            $capture.captured = $true
            $capture.unknownReason = 'The entry wrapper only sees the exception. The guard type, method'
            $capture.unknownReason += ' and tailName are locals inside the transpiler and are not'
            $capture.unknownReason += ' reachable from outside it, so they stay unknown rather than guessed.'
        }
        if ($truncatedValue -ne $null) {
            $capture.truncated = $truncatedValue -ceq 'True'
        }
        if ($capture.truncated -eq $true) {
            if ($reasonLines.Count -eq 1) {
                $reasonValue = $reasonLines[0] -replace '^CAPTURE_TRUNCATED_REASON=', ''
                $capture.truncatedReasonBase64 = $reasonValue
                try {
                    $capture.truncatedReason = [Text.Encoding]::UTF8.GetString(
                        [Convert]::FromBase64String($reasonValue))
                    $capture.truncatedReasonDecoded = $true
                } catch {
                    # The raw base64 is preserved above and is not text. Presenting it as a
                    # decoded reason would invent evidence, so the decode failure is stated.
                    $capture.truncatedReason = $null
                    $capture.truncatedReasonDecoded = $false
                    $faults += 'The truncated reason is not valid base64; the raw value stays in truncatedReasonBase64.'
                }
            } else {
                $faults += "A truncated capture must carry exactly one reason (found $($reasonLines.Count))."
            }
        }
        $depthLines = @($lines | Where-Object { $_ -like 'CAPTURE_DEPTH=*' })
        $levelCount = 0
        for ($level = 0; $level -lt 8; $level++) {
            $anyType = @($lines | Where-Object { $_ -like ("CAPTURE_{0}_TYPE=*" -f $level) })
            $anyMessage = @($lines | Where-Object { $_ -like ("CAPTURE_{0}_MESSAGE=*" -f $level) })
            if ($anyType.Count -gt 0 -or $anyMessage.Count -gt 0) { $levelCount++ }
        }
        if ($depthLines.Count -ne 1) {
            $faults += 'The capture depth marker is missing or ambiguous.'
        } else {
            # Parsed, not cast: a non-numeric depth must be recorded as a fault instead of
            # escaping and taking the whole capture down with it.
            $depthText = $depthLines[0] -replace '^CAPTURE_DEPTH=', ''
            $depthValue = 0
            if (-not [int]::TryParse($depthText, [ref]$depthValue)) {
                $faults += "The capture depth marker '$depthText' is not an integer."
            } elseif ($depthValue -lt 1 -or $depthValue -gt 8) {
                $faults += "The capture depth $depthValue is outside the recorded 1..8 range."
            } elseif ($levelCount -ne $depthValue) {
                $faults += "The capture recorded $levelCount level(s) but declared depth $depthValue."
            } else {
                $capture.depth = $depthValue
            }
        }
        # Each level is attached as soon as it decodes, so a fault in a later level cannot
        # discard the levels that were already proven.
        for ($level = 0; $level -lt $levelCount; $level++) {
            $typeLines = @($lines | Where-Object { $_ -like ("CAPTURE_{0}_TYPE=*" -f $level) })
            $messageLines = @($lines | Where-Object { $_ -like ("CAPTURE_{0}_MESSAGE=*" -f $level) })
            if ($typeLines.Count -ne 1 -or $messageLines.Count -ne 1) {
                $faults += "The capture chain is malformed at level $level."
                break
            }
            $typeText = $null
            $messageText = $null
            try {
                $typeText = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String(
                    ($typeLines[0] -replace ("^CAPTURE_{0}_TYPE=" -f $level), '')))
                $messageText = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String(
                    ($messageLines[0] -replace ("^CAPTURE_{0}_MESSAGE=" -f $level), '')))
            } catch {
                $faults += "The capture chain carries an invalid base64 field at level $level."
                break
            }
            $capture.levels += [ordered]@{ index = $level; type = $typeText; message = $messageText }
        }
        if ($faults.Count -gt 0) {
            # Any fault, including one in the markers themselves, states that the exception
            # state is unproven. The raw lines and every decoded level are still kept.
            $capture.parseError = $faults -join ' '
            $capture.unknownReason = 'The capture record is malformed, so its exception state is unproven. '
            $capture.unknownReason += 'Raw lines stay in captureRaw and decoded levels stay in levels.'
        } elseif ($capture.truncated -eq $true) {
            # A truncated chain is decoded evidence, never a complete chain.
            $capture.complete = $false
        } elseif ($capture.captured -and $capture.truncated -eq $false) {
            $capture.complete = $true
        }
    }
    # The common verification runs in both modes. The input fence and the generated
    # members hash are not a business verdict, so the install-only diagnostic passes
    # through exactly the same checks and any failure is still non-zero.
    if ($fixtureRun.timedOut) { throw "Fixture exceeded its bound: $work\test.log" }
    foreach ($item in $identity) {
        if ((Get-FileHash -LiteralPath $item.path).Hash -ne $item.sha256) {
            throw "Input changed during test: $($item.path)"
        }
    }
    if ((Get-FileHash -LiteralPath $generatedPath).Hash -ne $result.generatedSha256) {
        throw 'Generated product members changed during test.'
    }
    if ($InstallOnly) {
        # The diagnostic answers one question and never reads a business summary. Its
        # capture evidence was mounted and fully parsed above, before this point, so a
        # missing or malformed install marker still leaves result.capture and captureRaw
        # behind instead of vanishing with an early return.
        $installLines = @($lines | Select-String '^REFLECTION_NATIVE_INSTALL_ONLY=(PASS|FAIL) INSTALLED=(0|1) DIAGNOSTIC=1 INSTALL_ONLY=1 CHECKS=0$')
        $installFaults = @()
        $installState = $null
        $installInstalled = $null
        if ($installLines.Count -ne 1) {
            $installFaults += "The install-only marker is missing or ambiguous (found $($installLines.Count))."
        } else {
            $installState = $installLines[0].Matches[0].Groups[1].Value
            $installInstalled = $installLines[0].Matches[0].Groups[2].Value
            # Both fields answer together. A PASS that does not say INSTALLED=1, or a FAIL
            # that does not say INSTALLED=0, contradicts itself and proves nothing.
            if ($installState -ceq 'PASS' -and $installInstalled -cne '1') {
                $installFaults += 'The install-only marker reports PASS without INSTALLED=1.'
            }
            if ($installState -ceq 'FAIL' -and $installInstalled -cne '0') {
                $installFaults += 'The install-only marker reports FAIL without INSTALLED=0.'
            }
        }
        $result.mode = 'INSTALL_ONLY'
        $result.diagnostic = 'INSTALL_ONLY'
        $result.checks = $null
        $result.failures = @()
        $result.installFaults = $installFaults
        $result.installOnly = [ordered]@{
            marker = if ($installLines.Count -eq 1) { $installLines[0].Line } else { $null }
            state = $installState
            installed = $installInstalled
            exitCode = $fixtureRun.exitCode
            # A rethrown install failure leaves through the capture wrapper as exit 70, so
            # a non-zero exit alone is not a failed install, and a zero exit alone is not a
            # passing one: only a consistent PASS with INSTALLED=1 next to exit 0 counts.
            note = 'A real install writes PASS with INSTALLED=1 and exits 0; anything else is not a passing install.'
        }
        $installPassed = $installFaults.Count -eq 0 `
            -and $installState -ceq 'PASS' `
            -and $installInstalled -ceq '1' `
            -and $fixtureRun.exitCode -eq 0
        $result.status = if ($installPassed) { 'PASS_INSTALL_ONLY_DIAGNOSTIC' }
            else { 'FAIL_INSTALL_ONLY_DIAGNOSTIC' }
        if ($installPassed) {
            # The real installer was verified to have returned, so the hooks really were
            # installed. That is recorded only from this verified PASS with INSTALLED=1 and
            # exit 0, and never guessed from a FAIL marker. Unity, native reflection and
            # the network stay false: none of them is exercised by this diagnostic.
            $result.harmonyExecution = $true
            $result.pluginHookExecution = $true
            $result.executionUnknownReason = $null
        }
    } else {
        if ($summary.Count -ne 1) { throw 'Missing or ambiguous client-authority fixture summary.' }
        $result.checks = [int]$summary[0].Matches[0].Groups[1].Value
        $failed = [int]$summary[0].Matches[0].Groups[2].Value
        if ($result.checks -lt 1 -or $failed -ne $result.failures.Count -or
            ($result.testExit -eq 0) -ne ($failed -eq 0) -or $result.testExit -notin @(0, 1) -or
            ([bool]$ExpectFailure -ne ($failed -gt 0))) { throw "Unexpected client-authority fixture outcome: $work\test.log" }
        if ($ObserveEntry -and -not $result.entryDiagnostic.complete) {
            throw 'Entry trace is incomplete; inspect entryDiagnostic.raw and faults.'
        }
        $result.status = if ($ObserveEntry) { 'PASS_ENTRY_TRACE_DIAGNOSTIC' }
            elseif ($failed -eq 0) { 'PASS_OFFLINE_CLIENT_ARBITRATION_NOT_UNITY' }
            else { 'FAIL_ACTUAL_PRODUCT_PATH' }
    }
}
catch {
    $result.status = if ($ObserveEntry) { 'FAIL_ENTRY_TRACE_DIAGNOSTIC' } else { 'FAIL_EXECUTION_OR_VALIDATION' }
    $result.error = $_.Exception.Message
    throw
}
finally {
    # Three independent closing sections. A failure inside one must not skip the
    # others, and must never skip the receipt.
    $closingErrors = [Collections.Generic.List[string]]::new()
    try {
        $result.sourceFence = @(foreach ($item in $identity) {
            $actual = (Get-FileHash -LiteralPath $item.path).Hash
            [ordered]@{path=$item.path;expected=$item.sha256;actual=$actual;unchanged=($actual -eq $item.sha256)}
        })
        $result.sourceFenceIntact = @($result.sourceFence | Where-Object { -not $_.unchanged }).Count -eq 0
    } catch {
        $result.sourceFenceIntact = $false
        $closingErrors.Add("source fence: $($_.Exception.Message)")
    }
    try {
        $result.processes = @(foreach ($entry in $processRecords) { Get-ProcessProjection $entry })
        $result.processesExited = @($processRecords | Where-Object { -not (Test-ProcessQuiescent $_) }).Count -eq 0
    } catch {
        $result.processesExited = $false
        $closingErrors.Add("process scan: $($_.Exception.Message)")
    }
    try {
    # The receipt has to survive whatever happened, and the scratch has to go.
    # Every produced file is hashed and unlocked first: a held handle would make
    # the removal a silent partial delete, which is exactly what must not be
    # recorded as a clean run.
    if ($scratch.created -and (Test-Path -LiteralPath $work)) {
        $produced = @()
        foreach ($item in (Get-ChildItem -LiteralPath $work -Recurse -File)) {
            $locked = $false
            try {
                $stream = [IO.File]::Open($item.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read,
                    [IO.FileShare]::None)
                $stream.Dispose()
            }
            catch { $locked = $true }
            $produced += [ordered]@{path=$item.Name;bytes=$item.Length
                sha256=(Get-FileHash -LiteralPath $item.FullName).Hash;locked=$locked}
        }
        $scratch.produced = $produced
        $held = @($produced | Where-Object { $_.locked })
        $result.scratchLocked = $held.Count
        # Exclusive creation, proven here rather than assumed from the start flag.
        if ($outUsable) { $outUsable = Open-ReceiptDirectory $Out $pruneRun }
        $result.receiptCreatedExclusively = $outUsable
        # Lightweight evidence only: the identity manifest, the failure lines and
        # the compiler/runtime logs when something went wrong. These are copied
        # before the scratch is removed, because the scratch is the only place
        # they ever existed.
        # Every exit path re-fences the sources and confirms each registered child
        # really exited before anything is copied out or removed.
        $result.sourceFence = @(foreach ($item in $identity) {
            $actual = (Get-FileHash -LiteralPath $item.path).Hash
            [ordered]@{path=$item.path;expected=$item.sha256;actual=$actual;unchanged=($actual -eq $item.sha256)}
        })
        $result.sourceFenceIntact = @($result.sourceFence | Where-Object { -not $_.unchanged }).Count -eq 0
        # The live Process object is deliberately not serialized; what a later
        # consumer audits is the per-child verdict and the identity it rests on.
        $result.processes = @(foreach ($entry in $processRecords) { Get-ProcessProjection $entry })
        $result.processesExited = @($processRecords | Where-Object { -not (Test-ProcessQuiescent $_) }).Count -eq 0
        # The receipt write is its own gate: with a rejected ancestry there is no
        # directory to create and nothing to open. A refused run leaves zero
        # writes behind and is recorded as such.
        $result.receiptWritten = $false
        if ($outUsable) {
            $identityJson = [Text.Encoding]::UTF8.GetBytes(($identity | ConvertTo-Json -Depth 5))
            $identityPath = Join-Path $Out 'identity.json'
            $identityStream = [IO.File]::Open($identityPath, [IO.FileMode]::CreateNew,
                [IO.FileAccess]::Write, [IO.FileShare]::None)
            try {
                $identityStream.Write($identityJson, 0, $identityJson.Length)
                $identityStream.Flush($true)
            } finally { $identityStream.Dispose() }
            # Read back by content hash, not by length: equal sizes prove nothing.
            $intended = [IO.MemoryStream]::new($identityJson)
            try { $expectedIdentity = (Get-FileHash -InputStream $intended -Algorithm SHA256).Hash }
            finally { $intended.Dispose() }
            $result.identityVerified =
                (Get-FileHash -LiteralPath $identityPath -Algorithm SHA256).Hash -eq $expectedIdentity
            $result.receiptWritten = $true
        }
        # Every write into the receipt directory passes the same gate as the
        # identity manifest: exclusive creation already proven, ancestry re-checked
        # at this instant, and CreateNew so an existing file is never overwritten.
        # With the gate closed this loop writes exactly zero bytes -- a refused
        # directory must not receive a single log byte.
        $result.failureLogsCopied = 0
        if ($outUsable -and $result.status -cne 'PASS_OFFLINE_CLIENT_ARBITRATION_NOT_UNITY') {
            try {
                Assert-NoReparse $Out
                Assert-NoReparse ([IO.Path]::GetDirectoryName($Out))
            } catch {
                $outUsable = $false
                $closingErrors.Add("failure log recheck: $($_.Exception.Message)")
            }
        }
        if ($outUsable -and $result.status -cne 'PASS_OFFLINE_CLIENT_ARBITRATION_NOT_UNITY') {
            foreach ($name in @('compile.log', 'test.log')) {
                $log = Join-Path $work $name
                if (-not (Test-Path -LiteralPath $log)) { continue }
                $logBytes = [IO.File]::ReadAllBytes($log)
                $logStream = [IO.File]::Open((Join-Path $Out $name), [IO.FileMode]::CreateNew,
                    [IO.FileAccess]::Write, [IO.FileShare]::None)
                try {
                    $logStream.Write($logBytes, 0, $logBytes.Length)
                    $logStream.Flush($true)
                } finally { $logStream.Dispose() }
                $result.failureLogsCopied++
            }
        }
        # Removal is the last thing and it re-verifies its own preconditions at the
        # moment of deletion: the scratch chain still has no reparse point, nothing
        # holds a handle, every registered child really exited, and no live
        # descendant or scratch-naming consumer is left. An unverifiable observer
        # scan is BLOCKED, never treated as an empty box.
        $observers = Get-ScratchObservers @($processRecords | ForEach-Object { [int]$_.pid }) $work
        $result.scratchObservers = $observers
        if ($observers -eq $null) {
            $closingErrors.Add("scratch observer scan was unverifiable; removal is BLOCKED.")
        }
        $removalSafe = $held.Count -eq 0 -and $result.processesExited -and $observers -ne $null -and
            $observers.descendants.Count -eq 0 -and $observers.consumers.Count -eq 0
        if ($removalSafe) {
            try {
                Assert-NoReparse $work
                Assert-NoReparse $tempRoot
            } catch {
                $removalSafe = $false
                $closingErrors.Add("removal recheck: $($_.Exception.Message)")
            }
        }
        if ($removalSafe) {
            Remove-Item -LiteralPath $work -Recurse -Force
        }
        $scratch.removed = -not (Test-Path -LiteralPath $work)
        if (-not $scratch.removed) {
            $scratch.residueBytes = (Get-ChildItem -LiteralPath $work -Recurse -File |
                Measure-Object Length -Sum).Sum
        }
    }
    } catch {
        $closingErrors.Add("product scan: $($_.Exception.Message)")
    }
    $result.closingErrors = @($closingErrors)
    # A run that could not fence its sources, could not confirm its children
    # exited, or left scratch behind is not a passing run, whatever the fixture
    # said. It must not exit zero.
    $intact = $result.sourceFenceIntact -eq $true -and $result.processesExited -eq $true -and
        $scratch.removed -eq $true -and $closingErrors.Count -eq 0
    if (-not $intact) {
        $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
        $result.finalizedClean = $false
    } else { $result.finalizedClean = $true }
    $result.spans = @($spans)
    # Final write gate: re-verify at this instant that the receipt directory and
    # its whole ancestry are still clean, and that the directory is still the one
    # this run created. Nothing is written otherwise.
    if ($outUsable) {
        try {
            Assert-NoReparse $Out
            Assert-NoReparse ([IO.Path]::GetDirectoryName($Out))
        } catch {
            $outUsable = $false
            $closingErrors.Add("final receipt recheck: $($_.Exception.Message)")
        }
    }
    $result.finalWriteAllowed = $outUsable -eq $true
    if ($outUsable) {
        $resultJson = [Text.Encoding]::UTF8.GetBytes(($result | ConvertTo-Json -Depth 8))
        $resultPath = Join-Path $Out 'result.json'
        $resultStream = [IO.File]::Open($resultPath, [IO.FileMode]::CreateNew,
            [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            $resultStream.Write($resultJson, 0, $resultJson.Length)
            $resultStream.Flush($true)
        } finally { $resultStream.Dispose() }
        # Read back by content hash, not by length: equal sizes prove nothing.
        $intendedResult = [IO.MemoryStream]::new($resultJson)
        try { $expectedResult = (Get-FileHash -InputStream $intendedResult -Algorithm SHA256).Hash }
        finally { $intendedResult.Dispose() }
        $result.receiptVerified =
            (Get-FileHash -LiteralPath $resultPath -Algorithm SHA256).Hash -eq $expectedResult
    } else { $result.receiptVerified = $false }
    # The verdict cannot live inside the very file it verifies, so it is never
    # pre-filled: it starts unset, is only ever assigned from a real hash
    # comparison, and is reported on the stream the caller already owns.
    # Close the generation receipt last. The outcome follows the verdict already
    # computed above, and a run that never reached one is recorded as CANCELLED
    # instead of being silently dropped.
    if ($pruneRun) {
        # A successful diagnostic is a real success of its own mode, so it closes the
        # generation receipt as PASS too. Only the mapping is extended: the source and
        # cleanup fences are untouched, and every failure still closes as FAIL.
        $pruneOutcome = if ($result.status -ceq 'PASS_OFFLINE_CLIENT_ARBITRATION_NOT_UNITY' -or
            $result.status -ceq 'PASS_INSTALL_ONLY_DIAGNOSTIC' -or
            $result.status -ceq 'PASS_ENTRY_TRACE_DIAGNOSTIC') { 'PASS' }
            elseif ($result.status -ceq 'INCOMPLETE') { 'CANCELLED' } else { 'FAIL' }
        $pruneCompleted = Complete-PruneOutputRun -Run $pruneRun -Outcome $pruneOutcome
        Write-Output ("PRUNE_RECEIPT=" + $pruneCompleted.path + " SHA256=" + $pruneCompleted.sha256)
    }
    Write-Output ("RECEIPT_VERIFIED=" + $result.receiptVerified + " SCRATCH_REMOVED=" + $scratch.removed)
    # A diagnostic that did not prove its install exits non-zero on the same terms as a
    # failed business run. The business modes keep their existing exit semantics.
    if ($InstallOnly -and $result.status -cne 'PASS_INSTALL_ONLY_DIAGNOSTIC') { exit 1 }
    if (-not $intact -or -not $result.receiptVerified) { exit 1 }
}
