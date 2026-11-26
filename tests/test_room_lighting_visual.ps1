param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$OutputDirectory,
    [string]$OriginalRef = '2290e8bddcfea29879f15c6f639bd124348b9bb0',
    [ValidateSet('normal', 'wire', 'integration', 'transport', 'enumerator')][string]$Mode = 'normal'
)

# Invoke with PowerShell 7 -NoProfile. Full product sources, no slicing or mutation.
# Every output is a fresh direct TEMP child named etgm-light892-*.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$clock = [Diagnostics.Stopwatch]::StartNew()
$root = (Resolve-Path -LiteralPath $SourceRoot).ProviderPath
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
if (!$OutputDirectory) { $OutputDirectory = Join-Path $tempRoot ('etgm-light892-' + [Guid]::NewGuid().ToString('N')) }
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
if ((Split-Path -Parent $out) -ne $tempRoot -or (Split-Path -Leaf $out) -notlike 'etgm-light892-*') {
    throw 'OutputDirectory must be a fresh direct TEMP child named etgm-light892-*'
}
if (Test-Path -LiteralPath $out) { throw 'OutputDirectory already exists; choose a fresh directory' }
for ($ancestor = Get-Item -LiteralPath $tempRoot; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'TEMP ancestor is a reparse point' }
}
$null = New-Item -ItemType Directory -Path $out
$ownerSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
Write-Output "ROOM-LIGHTING output=$out mode=$Mode source=$root"
$ownedFiles = [Collections.Generic.List[string]]::new()
$ownedDirectories = [Collections.Generic.List[string]]::new()
$retainedFiles = [Collections.Generic.List[string]]::new()
$ownedProcesses = [Collections.Generic.List[object]]::new()
$commands = [Collections.Generic.List[object]]::new()
$result = [ordered]@{
    status = 'blocked'; mode = $Mode; actualSourceRoot = $root; outputDirectory = $out
    base = $null; originalRef = $OriginalRef; actualOriginalRef = $null; originalSourceRoot = $null
    childTimeoutMs = 30000; outerTimeoutMs = 120000; commands = $commands
    current = [ordered]@{ compile = 'not_run'; run = 'not_run'; originalControls = 'not_run'; reuseTargets = 'not_run' }
    original = [ordered]@{ compile = 'not_run'; run = 'not_run'; originalControls = 'not_run'; missingReuse = 'not_run' }
    staticWiring = [ordered]@{ status = 'not_run'; checks = 0; productAcceptance = $false }
    boundaries = [ordered]@{
        coreSources = 'full product classes'; unity = 'C# fixture stubs'; harmony = 'fixture stubs, not patched'
        clock = 'controlled unscaledTime'; transport = 'BroadcastWorldPacket capture and direct HandleRoomLighting calls; no native network'
        wire = 'actual Wire/Protocol/ReliableStream'; nativeExecuted = $false; gcFpsWeaknetPixelsMeasured = $false
        oldWireIntegrationTransportWrappersExecuted = $false; mutationExecuted = $false; windowUsed = $false
    }
    cleanup = [ordered]@{ scope = 'only entry-generated source/exe and their empty directories'; status = 'pending'; removed = @(); retained = 'raw command logs and result.json'; blocked = @() }
    error = $null
}

function Invoke-Child([string]$Label, [string]$Executable, [string[]]$Arguments) {
    $remaining = 120000 - [int]$clock.ElapsedMilliseconds
    if ($remaining -le 0) { throw 'Outer 120s budget exhausted' }
    $limit = [Math]::Min(30000, $remaining)
    $stdoutPath = Join-Path $out ($Label + '.stdout.log')
    $stderrPath = Join-Path $out ($Label + '.stderr.log')
    $retainedFiles.Add($stdoutPath); $retainedFiles.Add($stderrPath)
    $record = [ordered]@{
        label = $Label; command = @{ executable = $Executable; arguments = @($Arguments) }
        workingDirectory = $root; timeoutMs = $limit; timeout = $false; exitCode = $null
        stdout = $stdoutPath; stderr = $stderrPath; status = 'blocked'
    }
    $commands.Add($record)
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $Executable; $info.WorkingDirectory = $root
    $info.UseShellExecute = $false; $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $info
    $ownedProcess = @{ process = $process; label = $Label; started = $false }
    $ownedProcesses.Add($ownedProcess)
    $ownedProcess.started = $process.Start()
    if (!$ownedProcess.started) { throw "Child did not start: $Label" }
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    if (!$process.WaitForExit($limit)) {
        $record.timeout = $true
        $process.Kill($true)
        $process.WaitForExit()
    }
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    [IO.File]::WriteAllText($stdoutPath, $stdout)
    [IO.File]::WriteAllText($stderrPath, $stderr)
    $record.exitCode = $process.ExitCode
    $record.status = if ($record.timeout) { 'timeout' } elseif ($record.exitCode -eq 0) { 'passed' } else { 'failed' }
    [Console]::WriteLine("$Label exit=$($record.exitCode) timeout=$($record.timeout)")
    return @{ receipt = $record; text = $stdout }
}

function Require-Exit($Child, [int]$Expected, [string]$Label) {
    if ($Child.receipt.timeout -or $Child.receipt.exitCode -ne $Expected) {
        throw "$Label expected exit $Expected, actual $($Child.receipt.exitCode), timeout=$($Child.receipt.timeout)"
    }
}

try {
    $git = (Get-Command git -CommandType Application -TotalCount 1).Source
    $baseline = Invoke-Child 'base' $git @('-C', $root, 'rev-parse', 'HEAD')
    Require-Exit $baseline 0 'Read source base'
    $result.base = $baseline.text.Trim()
    $common = @('src/EtgMultiplayerRoomLightingWire.cs', 'src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerReliableStream.cs')
    $paths = switch ($Mode) {
        'enumerator' { @('src/EtgMultiplayerLightingEnumerator.cs','tests/LightingEnumeratorTests.cs') }
        'normal' { @('src/EtgMultiplayerRoomLightingVisual.cs') + $common + @('tests/RoomLightingVisualTests.cs') }
        'wire' { $common + @('tests/RoomLightingWireTests.cs') }
        'integration' { @('src/EtgMultiplayerRoomLighting.cs', 'src/EtgMultiplayerRoomLightingVisual.cs',
            'src/EtgMultiplayerLightingEnumerator.cs') + $common + @('tests/RoomLightingIntegrationTests.cs') }
        'transport' { @('src/EtgMultiplayerRoomLighting.cs', 'src/EtgMultiplayerRoomLightingVisual.cs',
            'src/EtgMultiplayerLightingEnumerator.cs') + $common + @('tests/RoomLightingTransportTests.cs') }
    }
    $currentDirectory = Join-Path $out 'current'
    $null = New-Item -ItemType Directory -Path $currentDirectory
    $ownedDirectories.Add($currentDirectory)
    $files = foreach ($path in $paths) {
        $destination = Join-Path $currentDirectory (Split-Path -Leaf $path)
        $ownedFiles.Add($destination)
        Copy-Item -LiteralPath (Join-Path $root $path) -Destination $destination
        $destination
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $currentDirectory 'test.exe'; $ownedFiles.Add($exe)
    $compilerArgs = @('-noconfig', '-nologo', '-langversion:5', '-r:System.dll', '-r:System.Core.dll', "-out:$exe")
    $compiled = Invoke-Child 'current-compile' $compiler ($compilerArgs + $files)
    $result.current.compile = $compiled.receipt.status
    Require-Exit $compiled 0 'Current full suite compile'
    $current = Invoke-Child 'current-run' $exe @()
    $result.current.run = $current.receipt.status
    Require-Exit $current 0 'Current full suite run'
    if ($Mode -eq 'transport') {
        $result.staticWiring.status = 'failed'
        $mod = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerMod.cs'))
        $world = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerWorld.cs'))
        $policy = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerTransportPolicy.cs'))
        foreach ($check in @(
            @($mod.Contains('TickRoomLighting();'), 'tick'),
            @($mod.Contains('else if (type == RoomLightingWire.Message) { if (IsClient) HandleRoomLighting(data); }'), 'dispatch'),
            @($mod.Contains("case RoomLightingWire.Message:`r`n                    return RoomLightingWire.Valid(data, ProtocolRevision);") -or
              $mod.Contains("case RoomLightingWire.Message:`n                    return RoomLightingWire.Valid(data, ProtocolRevision);"), 'validator'),
            @($world.Contains('|| type == RoomLightingWire.Message'), 'floor envelope'),
            @($policy.Contains('Row(0xB8, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgRoomLighting")'), 'lane'))) {
            if (!$check[0]) { throw "Missing lighting wiring: $($check[1])" }
            $result.staticWiring.checks++
        }
        $result.staticWiring.status = 'passed'
        Write-Output "STATIC wiring checks=$($result.staticWiring.checks) productAcceptance=False"
    }
    if ($Mode -eq 'normal') {
        if ($current.text -notmatch '(?m)^ORIGINAL_CONTROLS_PASS checks=\d+\r?$') {
            throw 'Current run did not complete original controls'
        }
        $result.current.originalControls = 'passed'
        if ($current.text -notmatch '(?m)^REUSE_TARGETS_PASS checks=\d+ nativeUnityExecution=False ordinaryMainThread=True\r?$') {
            throw 'Current run did not complete reuse targets'
        }
        $result.current.reuseTargets = 'passed'

        $resolved = Invoke-Child 'original-ref' $git @('-C', $root, 'rev-parse', '--verify', "$OriginalRef^{commit}")
        Require-Exit $resolved 0 'Resolve original ref'
        $result.actualOriginalRef = $resolved.text.Trim()
        $originalDirectory = Join-Path $out 'original'
        $result.originalSourceRoot = $originalDirectory
        $null = New-Item -ItemType Directory -Path $originalDirectory
        $ownedDirectories.Add($originalDirectory)
        $originalFiles = foreach ($path in $paths) {
            $destination = Join-Path $originalDirectory (Split-Path -Leaf $path)
            $ownedFiles.Add($destination)
            if ($path -like 'tests/*') {
                # Both candidates use the exact same newly extended full fixture.
                Copy-Item -LiteralPath (Join-Path $currentDirectory (Split-Path -Leaf $path)) -Destination $destination
            }
            else {
                $extracted = Invoke-Child ('original-show-' + [IO.Path]::GetFileNameWithoutExtension($path)) $git @(
                    '-C', $root, 'show', "$($result.actualOriginalRef):$path")
                Require-Exit $extracted 0 "Git original source $path"
                [IO.File]::WriteAllText($destination, $extracted.text, [Text.UTF8Encoding]::new($false))
            }
            $destination
        }
        $originalExe = Join-Path $originalDirectory 'test.exe'; $ownedFiles.Add($originalExe)
        $originalArgs = @('-noconfig', '-nologo', '-langversion:5', '-r:System.dll', '-r:System.Core.dll', "-out:$originalExe")
        $compiledOriginal = Invoke-Child 'original-compile' $compiler ($originalArgs + $originalFiles)
        $result.original.compile = $compiledOriginal.receipt.status
        Require-Exit $compiledOriginal 0 'Git original full suite compile'
        $original = Invoke-Child 'original-run' $originalExe @()
        $result.original.run = $original.receipt.status
        if ($original.text -notmatch '(?m)^ORIGINAL_CONTROLS_PASS checks=\d+\r?$') {
            throw 'Git original did not complete original controls; not a reuse counterexample'
        }
        $result.original.originalControls = 'passed'
        Require-Exit $original 42 'Git original designated missing-reuse target'
        if ($original.text -notmatch '(?m)^MISSING_REUSE same-owner current/applied buffers replaced or absent\r?$') {
            throw 'Git original failed without the designated MISSING_REUSE target'
        }
        $result.original.missingReuse = 'designated_failure_observed'
    }
    if ($clock.ElapsedMilliseconds -ge 120000) { throw 'Outer 120s budget exhausted' }
    $result.status = 'passed'
}
catch {
    $result.status = 'failed'
    $result.error = $_.Exception.Message
}
finally {
    $removed = [Collections.Generic.List[string]]::new()
    $blocked = [Collections.Generic.List[string]]::new()
    $result.cleanup.ownerSid = $ownerSid
    $result.cleanup.processScan = [ordered]@{ status = 'not_run'; consumers = @(); metadataLimit = 'Only available ExecutablePath/CommandLine fields can identify consumers; inaccessible fields are not proof of absence.' }
    try {
        # Retain process objects until here and establish terminal state before inspecting output.
        foreach ($child in $ownedProcesses) {
            if ($child.started -and !$child.process.HasExited) { throw "Owned child is not terminal: $($child.label)" }
        }
        if ((Split-Path -Parent $out) -ne $tempRoot -or (Split-Path -Leaf $out) -notlike 'etgm-light892-*') {
            throw 'Cleanup output scope differs'
        }
        $knownPaths = @($ownedFiles.ToArray()) + @($ownedDirectories.ToArray()) + @($retainedFiles.ToArray())
        if (@($knownPaths | Select-Object -Unique).Count -ne $knownPaths.Count) { throw 'Generated path set contains duplicates' }
        foreach ($directory in $ownedDirectories) {
            if ([IO.Path]::GetFullPath($directory) -ne $directory -or (Split-Path -Parent $directory) -ne $out) {
                throw "Generated directory outside output: $directory"
            }
        }
        foreach ($file in $ownedFiles) {
            if ([IO.Path]::GetFullPath($file) -ne $file -or (Split-Path -Parent $file) -notin $ownedDirectories -or
[IO.Path]::GetExtension($file) -notin @('.cs', '.exe')) {
                throw "Generated source/exe outside owned directories: $file"
            }
        }
        foreach ($file in $retainedFiles) {
            if ((Split-Path -Parent $file) -ne $out) { throw "Raw log outside output: $file" }
        }
        # Inspect every existing owned item, SID, and ancestor before any deletion.
        $items = @((Get-Item -LiteralPath $out -Force))
        foreach ($directory in $ownedDirectories) {
            $item = Get-Item -LiteralPath $directory -Force
            if (!$item.PSIsContainer) { throw "Owned directory is not a directory: $directory" }
            $items += $item
        }
        foreach ($file in (@($ownedFiles.ToArray()) + @($retainedFiles.ToArray()))) {
            if (Test-Path -LiteralPath $file) {
                $item = Get-Item -LiteralPath $file -Force
                if ($item.PSIsContainer) { throw "Owned file is a directory: $file" }
                $items += $item
            }
        }
        foreach ($item in $items) {
            if ((Get-Acl -LiteralPath $item.FullName).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $ownerSid) {
                throw "Unexpected output owner: $($item.FullName)"
            }
            for ($ancestor = $item; $null -ne $ancestor;
                $ancestor = $(if ($ancestor.PSIsContainer) { $ancestor.Parent } else { $ancestor.Directory })) {
                if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                    throw "Output item/ancestor is a reparse point: $($ancestor.FullName)"
                }
            }
        }
        foreach ($item in Get-ChildItem -LiteralPath $out -Force) {
            if (($item.PSIsContainer -and $item.FullName -notin $ownedDirectories) -or
(!$item.PSIsContainer -and $item.FullName -notin $retainedFiles)) {
                throw "Unknown output item: $($item.FullName)"
            }
        }
        foreach ($directory in $ownedDirectories) {
            foreach ($item in Get-ChildItem -LiteralPath $directory -Force) {
                if ($item.PSIsContainer -or $item.FullName -notin $ownedFiles) {
                    throw "Unknown generated-directory item: $($item.FullName)"
                }
            }
        }
        $result.cleanup.processScan.status = 'blocked'
        $processes = @(Get-CimInstance -ClassName Win32_Process -ErrorAction Stop)
        if (!$processes.Count) { throw 'Actual process list unavailable' }
        $consumers = @($processes | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        $result.cleanup.processScan.consumers = @($consumers | ForEach-Object { $_.ProcessId })
        if ($consumers.Count) { throw 'Active process metadata references output' }
        $result.cleanup.processScan.status = 'available_fields_checked'
        # All checks above complete first. Delete only the generated source/exe set and empty directories.
        foreach ($file in $ownedFiles) {
            if (Test-Path -LiteralPath $file) {
                Remove-Item -LiteralPath $file -Force -Confirm:$false
                $removed.Add($file)
            }
        }
        foreach ($directory in $ownedDirectories) {
            Remove-Item -LiteralPath $directory -Confirm:$false
            $removed.Add($directory)
        }
        $result.cleanup.status = 'completed'
    }
    catch {
        $blocked.Add($_.Exception.Message)
        $result.cleanup.status = 'blocked'
        if ($result.status -eq 'passed') { $result.status = 'blocked' }
    }
    finally {
        foreach ($child in $ownedProcesses) { $child.process.Dispose() }
    }
    $result.cleanup.removed = @($removed.ToArray())
    $result.cleanup.blocked = @($blocked.ToArray())
    $result.elapsedMs = $clock.ElapsedMilliseconds
    $result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
}
Write-Output "ROOM-LIGHTING $($result.status.ToUpperInvariant()) mode=$Mode output=$out"
if ($result.error) { Write-Output $result.error }
if ($result.status -ne 'passed') { exit 1 }
