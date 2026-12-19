param(
    [string]$SourceDirectory = '',
    [string]$OutputDirectory = '',
    [switch]$AudioPolicyNegativeControl,
    [ValidateRange(1, 120)][int]$TimeoutSeconds = 60
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Use PowerShell 7 with -NoProfile.' }
$project = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$src = (Resolve-Path -LiteralPath $SourceDirectory).Path
# R13 used a flat tree; production units now live in domain directories.
function ProductPath([string]$name) {
    $hits = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter $name | Where-Object Name -ceq $name)
    if ($hits.Count -ne 1) { throw "Expected one $name under $src, found $($hits.Count)." }
    return $hits[0].FullName
}
$tempRoot = (Get-Item -LiteralPath ([IO.Path]::GetTempPath())).FullName.TrimEnd('\')
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $tempRoot ('etgm-steam-legacy-delivery-' + [guid]::NewGuid().ToString('N'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($out) -ne $tempRoot -or
    [IO.Path]::GetFileName($out) -notlike 'etgm-steam-legacy-delivery-*') {
    throw 'Output must be a new TEMP/etgm-steam-legacy-delivery-* directory.'
}
if (Test-Path -LiteralPath $out) { throw 'Output already exists; choose an exclusive run directory.' }
Write-Output "STEAM_LEGACY_DELIVERY_OUTPUT $out"
$null = New-Item -ItemType Directory -Path $out
$createdAt = (Get-Item -LiteralPath $out).CreationTimeUtc
$owner = (Get-Acl -LiteralPath $out).Owner
$generated = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    sourceDirectory = $src
    outputDirectory = $out
    adapter = 'not-run'
    r13 = 'not-run'
    audioNegativeControl = 'not-requested'
    cleanup = 'not-run'
    executions = [Collections.Generic.List[object]]::new()
    boundary = 'Complete product SteamP2PTransport / exact ProbeSendPolicy slice, policy table, Sockets flags and audio sender/inbox/ACK; fixed-link optional SDK buffering model; R13 managed contracts. No native Steam, networking, timing, Wwise execution, or full plugin build.'
}
$failure = $null

function Invoke-LoggedProcess([string]$FilePath, [string[]]$Arguments, [string]$Name, [int]$ExpectedExit = 0) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $FilePath
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $start.WorkingDirectory = $project
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    $timedOut = $false
    try {
        $null = $process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            $timedOut = $true
            $process.Kill()
            $process.WaitForExit()
        }
        $text = $stdout.Result + $stderr.Result
        [IO.File]::WriteAllText((Join-Path $out ($Name + '.log')), $text)
        $exitCode = $process.ExitCode
        $result.executions.Add([ordered]@{
            name = $Name; executable = $FilePath; arguments = $Arguments
            exitCode = $exitCode; expectedExitCode = $ExpectedExit; timedOut = $timedOut
        })
        Write-Host $text
        if ($timedOut) { throw "$Name exceeded $TimeoutSeconds seconds; only this child was stopped." }
        if ($exitCode -ne $ExpectedExit) { throw "$Name exited $exitCode, expected $ExpectedExit; see $Name.log." }
        return $text
    } finally {
        $process.Dispose()
    }
}

try {
    $transportPath = ProductPath 'EtgMultiplayerSteamTransport.cs'
    Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
    $unit = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($transportPath)).GetRoot()
    $class = @($unit.Members | Where-Object { $_.Name.ToString() -ceq 'EtgMultiplayer' } |
        ForEach-Object { $_.Members } | Where-Object { $_.Identifier.ValueText -ceq 'SteamP2PTransport' })
    $bridge = [IO.File]::ReadAllText((ProductPath 'EtgMultiplayerSteamBridge.cs'))
    $probe = [regex]::Matches($bridge, '(?ms)^        private static TransportSendPolicy ProbeSendPolicy\(ChannelId channel\)\r?\n        \{.*?^        \}')
    if ($class.Count -ne 1 -or $class[0].Modifiers.ToString() -cne 'internal sealed' -or
        $class[0].BaseList.ToString() -cne ': ITransport, IReceiveBacklogProbe' -or $probe.Count -ne 1) {
        throw 'Expected the standalone product SteamP2PTransport and one plugin ProbeSendPolicy.'
    }
    $slice = Join-Path $out 'SteamLegacyProductSlice.cs'
    $generated.Add($slice)
    # Only the private probe needs a plugin partial. Compile the standalone adapter file unchanged.
    [IO.File]::WriteAllText($slice, "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`r`n" +
        $probe[0].Value + "`r`n} }`r`n")
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'The .NET Framework C# compiler is required.' }
    $common = @((ProductPath 'EtgMultiplayerTransport.cs'), (ProductPath 'EtgMultiplayerSteamLobby.cs'),
        (ProductPath 'EtgMultiplayerProtocol.cs'), (ProductPath 'EtgMultiplayerReliableStream.cs'))
    $policyPath = ProductPath 'EtgMultiplayerTransportPolicy.cs'
    $adapterSources = $common + @($policyPath, $transportPath, $slice,
        (ProductPath 'EtgMultiplayerAuthoredAudioDelivery.cs'),
        (Join-Path $PSScriptRoot 'SteamLegacyDeliveryTests.cs'))
    foreach ($suite in @('adapter', 'r13')) {
        $result[$suite] = 'blocked'
        $exe = Join-Path $out ($suite + '.exe')
        $generated.Add($exe)
        $sources = if ($suite -eq 'adapter') {
            $adapterSources
        } else {
            # R13's old wrapper requires PS5.1/deployed DLL hashes; run its managed
            # contracts directly instead. Its historical protocol fixture is unchanged.
            $common + @((Join-Path $PSScriptRoot '../../contracts/revision-inputs/R13ContractTests.cs'), (Join-Path $PSScriptRoot '../../contracts/revision-inputs/R13ContractMain.cs'))
        }
        $compileArgs = @('-nologo', '-noconfig', '-codepage:65001', '-langversion:5', '-target:exe',
            '-r:System.dll', '-r:System.Core.dll', "-out:$exe") + $sources
        $null = Invoke-LoggedProcess $compiler $compileArgs ($suite + '-compile')
        $result[$suite] = 'failed'
        $testArgs = if ($suite -eq 'r13') { @($out) } else { @() }
        $testOutput = Invoke-LoggedProcess $exe $testArgs ($suite + '-test')
        $marker = if ($suite -eq 'adapter') { '(?m)^STEAM_LEGACY_DELIVERY_RESULT pass=80 fail=0\r?$' }
            else { '(?m)^R13_CONTRACT_FAILURES 0\r?$' }
        if ($testOutput -notmatch $marker) { throw "$suite did not report the complete expected result." }
        if ($suite -eq 'adapter' -and $testOutput -notmatch '(?m)^STEAM_AUDIO_NAGLE_RESULT pass=28 fail=0\r?$') {
            throw 'Audio policy/model cases did not report the complete expected result.'
        }
        $result[$suite] = 'passed'
    }
    if ($AudioPolicyNegativeControl) {
        $result.audioNegativeControl = 'blocked'
        $policy = [IO.File]::ReadAllText($policyPath)
        $target = 'Row(0xBF, ChannelId.Event, DeliveryKind.ReliableNoNagle,'
        if ([regex]::Matches($policy, [regex]::Escape($target)).Count -ne 1) {
            throw 'Expected exactly one current audio policy row for the one-line negative control.'
        }
        $beforePolicy = Join-Path $out 'BeforeAudioTransportPolicy.cs'
        $generated.Add($beforePolicy)
        [IO.File]::WriteAllText($beforePolicy, $policy.Replace($target, 'Row(0xBF, ChannelId.Event, DeliveryKind.Reliable,'))
        $beforeExe = Join-Path $out 'audio-before.exe'
        $generated.Add($beforeExe)
        $beforeSources = @($adapterSources | ForEach-Object { if ($_ -eq $policyPath) { $beforePolicy } else { $_ } })
        $beforeArgs = @('-nologo', '-noconfig', '-codepage:65001', '-langversion:5', '-target:exe',
            '-r:System.dll', '-r:System.Core.dll', "-out:$beforeExe") + $beforeSources
        $null = Invoke-LoggedProcess $compiler $beforeArgs 'audio-before-compile'
        $result.audioNegativeControl = 'failed'
        $beforeOutput = Invoke-LoggedProcess $beforeExe @() 'audio-before-test' 1
        $expectedFailures = @('audio-table-no-nagle', 'audio-legacy-no-buffering', 'audio-sockets-reliable-no-nagle',
            'model-legacy-buffer200-open-no-optional-wait', 'model-legacy-buffer200-event-no-optional-wait',
            'model-sockets-buffer5-open-no-optional-wait', 'model-sockets-buffer5-event-no-optional-wait')
        $actualFailures = @([regex]::Matches($beforeOutput, '(?m)^FAIL ([^\r\n]+)') | ForEach-Object { $_.Groups[1].Value })
        if ($beforeOutput -notmatch '(?m)^STEAM_LEGACY_DELIVERY_RESULT pass=80 fail=0\r?$' -or
            $beforeOutput -notmatch '(?m)^STEAM_AUDIO_NAGLE_RESULT pass=21 fail=7\r?$' -or
            @(Compare-Object $expectedFailures $actualFailures).Count -ne 0) {
            throw 'The compiled one-line negative control did not fail only the expected audio cases.'
        }
        $result.audioNegativeControl = 'passed'
    }
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try {
        $directory = Get-Item -LiteralPath $out
        if ($directory.FullName -ne $out -or $directory.CreationTimeUtc -ne $createdAt -or
            (Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'Output directory ownership changed.' }
        for ($ancestor = $directory; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
            if (($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Reparse ancestor prevents cleanup: $($ancestor.FullName)"
            }
        }
        # Match literal paths in the provider; never read unrelated process command lines.
        function Escape-WqlLike([string]$value) {
            return $value.Replace('\', '\\').Replace("'", "\'").Replace('[', '[[]').Replace('%', '[%]').Replace('_', '[_]')
        }
        $owned = Escape-WqlLike ($out + '\')
        $conditions = @("ExecutablePath LIKE '$owned%'")
        foreach ($path in $generated) {
            $literal = Escape-WqlLike $path
            $conditions += "CommandLine LIKE '%$literal%'"
        }
        $filter = "ProcessId <> $PID AND (" + ($conditions -join ' OR ') + ')'
        $active = @(Get-CimInstance -ClassName Win32_Process -Filter $filter -Property ProcessId -ErrorAction Stop)
        if ($active.Count -ne 0) { throw 'A generated file still has a live process consumer.' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $file = Get-Item -LiteralPath $path
            if ($file.DirectoryName -ne $out -or $file.PSIsContainer -or
                ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file ownership changed: $path" }
        }
        foreach ($path in $generated) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Confirm:$false }
        }
        $result.cleanup = 'passed'
        $result.removed = @($generated)
        $result.retained = @(Get-ChildItem -LiteralPath $out -File | Select-Object -ExpandProperty Name) + @('result.json')
    } catch {
        $result.cleanup = 'blocked'
        $result.cleanupReason = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
}
if ($null -ne $failure) { throw $failure }
Write-Output 'STEAM_LEGACY_DELIVERY_CHECK passed (adapter fake-SDK and R13 managed contracts)'
