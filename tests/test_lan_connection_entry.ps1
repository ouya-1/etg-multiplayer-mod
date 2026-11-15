param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$BaselineSourceRoot,
    [string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$SourceRoot = (Resolve-Path -LiteralPath $SourceRoot).Path
if ($BaselineSourceRoot) { $BaselineSourceRoot = (Resolve-Path -LiteralPath $BaselineSourceRoot).Path }
$build = Join-Path $SourceRoot 'build'
if (!$Out) { $Out = Join-Path $build ('lan-connection-entry-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$Out = [IO.Path]::GetFullPath($Out)
if (!$Out.StartsWith($build + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw '-Out must name a new directory beneath the candidate worktree build directory.'
}
if (Test-Path -LiteralPath $Out) { throw "Output directory already exists: $Out" }
# The run owns this new output directory only. Refuse reparse ancestors before creating/deleting files.
$ancestor = Split-Path -Parent $Out
while ($ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Output ancestor is a reparse point: $ancestor"
    }
    $ancestor = Split-Path -Parent $ancestor
}
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).Owner
Write-Output "LAN connection entry output: $Out"
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fixture = Join-Path $PSScriptRoot 'LanConnectionEntryTests.cs'
$receipts = [Collections.Generic.List[object]]::new()
$status = 'blocked'
$errorText = $null

function Read-Method([string]$Text, [string]$Signature) {
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Text.IndexOf($Signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "Missing or ambiguous method: $Signature"
    }
    $end = $Text.IndexOf('{', $start) + 1
    $depth = 1
    while ($depth -gt 0 -and $end -lt $Text.Length) {
        if ($Text[$end] -eq '{') { $depth++ }
        if ($Text[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced method: $Signature" }
    return $Text.Substring($start, $end - $start)
}
function Read-EntryMethods([string]$Root) {
    $mod = [IO.File]::ReadAllText((Join-Path $Root 'src\EtgMultiplayerMod.cs'))
    $menu = [IO.File]::ReadAllText((Join-Path $Root 'src\EtgMultiplayerMenu.cs'))
    $reconnect = [IO.File]::ReadAllText((Join-Path $Root 'src\EtgMultiplayerReconnect.cs'))
    # Both old void and new bool declarations compile unchanged: tests enter via join/host.
    $selector = if ($mod.Contains('private bool UseUdpTransport()')) {
        'private bool UseUdpTransport()'
    } else { 'private void UseUdpTransport()' }
    return @{
        selector = Read-Method $mod $selector
        join = Read-Method $menu 'private bool BeginClientConnection(string address)'
        host = Read-Method $menu 'private void StartHostSession(string source)'
        parser = Read-Method $mod 'private static bool ParseConnectTarget(string text, int defaultPort, out IPEndPoint target)'
        reconnect = Read-Method $reconnect 'private bool ReconnectCurrentClient(PeerHandle target)'
    }
}
function Invoke-EntrySuite([string]$Name, [string]$Root, [hashtable]$Methods) {
    $generated = Join-Path $Out "$Name.generated.cs"
    $exe = Join-Path $Out "$Name.exe"
    $receipt = [ordered]@{ name=$Name; sourceRoot=$Root; fixture=$fixture; compiled=$false;
        compileExit=$null; completed=$false; exit=$null; checks=$null; failures=$null; result='blocked';
        cleanup='pending' }
    try {
        $body = @($Methods.selector, $Methods.join, $Methods.host, $Methods.parser, $Methods.reconnect) -join "`n"
        [IO.File]::WriteAllText($generated, "using System; using System.Net; using System.Net.Sockets;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$body`n} }")
        $compileOutput = @(& $compiler -noconfig -nologo -utf8output -codepage:65001 -langversion:5 -r:System.dll -r:System.Core.dll "-out:$exe" $generated $fixture (Join-Path $Root 'src/EtgMultiplayerSteamLobby.cs') 2>&1 | ForEach-Object { "$_" })
        $receipt.compileExit = $LASTEXITCODE
        $compileOutput | Set-Content -LiteralPath (Join-Path $Out "$Name-compile.log") -Encoding utf8
        if ($receipt.compileExit -ne 0) { throw "Compilation failed, not a caught negative control: $Name" }
        $receipt.compiled = $true
        # Synchronous process execution: cleanup happens only after this owned executable exits.
        $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
        $receipt.exit = $LASTEXITCODE
        $output | Set-Content -LiteralPath (Join-Path $Out "$Name.log") -Encoding utf8
        $summaries = @($output | Where-Object { $_ -match '^LAN connection entry: \d+ checks, \d+ failures\.$' })
        if ($summaries.Count -ne 1 -or @($output | Where-Object { $_ -like 'UNEXPECTED *' }).Count -gt 0) {
            throw "Suite did not complete normally: $Name"
        }
        $summary = [regex]::Match($summaries[0], '(\d+) checks, (\d+) failures')
        $receipt.checks = [int]$summary.Groups[1].Value
        $receipt.failures = [int]$summary.Groups[2].Value
        $receipt.completed = $true
        $receipt.result = if ($receipt.exit -eq 0 -and $receipt.failures -eq 0) { 'passed' } else { 'failed' }
        Write-Output "$Name`: $($summaries[0]) exit=$($receipt.exit)"
        return [pscustomobject]@{ receipt=$receipt; output=$output }
    }
    finally {
        # Only disposable files created by this invocation; keep compile/test logs and result.json.
        try {
            for ($ancestor = $Out; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
                if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                    throw "Output ancestor changed to a reparse point: $ancestor"
                }
            }
            if ((Get-Acl -LiteralPath $Out).Owner -ne $owner) { throw 'Output owner changed.' }
            $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
                $_.ProcessId -ne $PID -and
                (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                 ($_.CommandLine -and $_.CommandLine.IndexOf($Out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
            })
            if ($consumers.Count) { throw 'An output consumer is still active.' }
            $temporary = @($generated, $exe, [IO.Path]::ChangeExtension($exe, '.pdb'))
            foreach ($path in $temporary) {
                if (Test-Path -LiteralPath $path) {
                    if (((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                        (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file owner/path changed: $path" }
                }
            }
            foreach ($path in $temporary) {
                if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
            }
            $receipt.cleanup = 'generated source and compiler outputs removed; logs retained'
        }
        catch { $receipt.cleanup = 'blocked: ' + $_.Exception.Message; throw }
        finally { $receipts.Add([pscustomobject]$receipt) }
    }
}
try {
    if (!(Test-Path -LiteralPath $compiler)) { throw "Compiler unavailable: $compiler" }
    $candidate = Read-EntryMethods $SourceRoot
    $run = Invoke-EntrySuite 'candidate' $SourceRoot $candidate
    # Select the returned object, keeping the human-readable result line on the console.
    $run | Where-Object { $_ -is [string] } | Write-Output
    $run = $run | Where-Object { $_ -isnot [string] }
    if ($run.receipt.result -ne 'passed') { $status = 'failed'; throw 'Candidate entry suite failed.' }
    foreach ($entry in @('join', 'host')) {
        $mutation = $candidate.Clone()
        $guard = Read-Method $mutation[$entry] 'if (!UseUdpTransport())'
        $mutation[$entry] = $mutation[$entry].Replace($guard, 'UseUdpTransport();')
        $run = Invoke-EntrySuite "missing-$entry-check" $SourceRoot $mutation
        $run | Where-Object { $_ -is [string] } | Write-Output
        $run = $run | Where-Object { $_ -isnot [string] }
        if ($run.receipt.exit -ne 1 -or !($run.output -contains "FAIL steam-host/$entry/en no side effects")) {
            $status = 'failed'; throw "Caller-check negative control not caught: $entry"
        }
    }
    if ($BaselineSourceRoot) {
        $run = Invoke-EntrySuite 'baseline' $BaselineSourceRoot (Read-EntryMethods $BaselineSourceRoot)
        $run | Where-Object { $_ -is [string] } | Write-Output
        $run = $run | Where-Object { $_ -isnot [string] }
        if ($run.receipt.exit -ne 1 -or
            !($run.output -contains 'FAIL steam-host/join/en no side effects') -or
            !($run.output -contains 'FAIL steam-host/host/en no side effects')) {
            $status = 'failed'; throw 'Explicit baseline did not expose both rejected-entry side effects.'
        }
    }
    $status = 'passed'
}
catch { $errorText = $_.Exception.Message; throw }
finally {
    [pscustomobject]@{ result=$status; sourceRoot=$SourceRoot; baselineSourceRoot=$BaselineSourceRoot;
        nativeExecution=$false; baselineRequested=[bool]$BaselineSourceRoot; error=$errorText;
        suites=@($receipts.ToArray()); cleanup='only generated source/executables removed; no local/ or historical outputs touched' } |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
}
Write-Output "LAN-CONNECTION-ENTRY-PASS $Out"
