param(
    [string]$OutputDirectory = '',
    [string]$SourceDirectory = '',
    [string]$ManagedDirectory = '',
    [string]$BepInExCore = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (!$ManagedDirectory) { $ManagedDirectory = Join-Path $game 'EtG_Data/Managed' }
if (!$BepInExCore) { $BepInExCore = Join-Path $game 'BepInEx/core' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Split-Path -Parent $compiler
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$root = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) }
    else { Join-Path $tempRoot ('etgm-572-consumable-' + [Guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($root) -ne $tempRoot -or (Test-Path -LiteralPath $root)) {
    throw 'Output must be a fresh direct TEMP child'
}
$scratch = Join-Path $root 'compile'
New-Item -ItemType Directory -Path $scratch -Force | Out-Null
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $BepInExCore $name) -Destination $scratch }
$product = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerConsumablePickupVfx.cs'))
$variants = @(
    @{ name = 'none'; anchor = ''; replacement = ''; expected = '' },
    @{ name = 'drop-capture'; anchor = '!plugin.LocalVitalsReady()'; replacement = 'plugin.LocalVitalsReady()'; expected = '^FAIL capture-' },
    @{ name = 'drop-own-echo'; anchor = 'if (value.Slot != mySlot) ReplayConsumablePickupVfx(value);'; replacement = 'ReplayConsumablePickupVfx(value);'; expected = '^FAIL downlink-own-echo' },
    @{ name = 'drop-attachment'; anchor = 'body.AttachRenderer(sprite);'; replacement = ''; expected = '^FAIL presentation-attachment-' }
)
$runs = @()
$fatal = $null
$nativeRun = $null
$cleanup = @{ removed = $false; reason = '' }
try {
    foreach ($variant in $variants) {
        $text = $product
        if ($variant.anchor) {
            if ([regex]::Matches($product, [regex]::Escape($variant.anchor)).Count -ne 1) { throw 'Mutation anchor not unique' }
            $text = $text.Replace($variant.anchor, $variant.replacement)
        }
        $source = Join-Path $scratch ($variant.name + '.cs')
        [IO.File]::WriteAllText($source, $text, [Text.UTF8Encoding]::new($false))
        $exe = Join-Path $scratch ($variant.name + '.exe')
        $compile = @(& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -optimize- `
            "-out:$exe" "-r:$scratch\0Harmony.dll" "-r:$framework\System.dll" "-r:$framework\System.Core.dll" `
            $source (Join-Path $SourceDirectory 'EtgMultiplayerConsumablePickupVfxWire.cs') `
            (Join-Path $PSScriptRoot 'ConsumablePickupVfxTests.cs') 2>&1 | ForEach-Object { "$_" })
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $root ($variant.name + '.compile.log')), [string[]]$compile)
        $output = @()
        $runExit = $null
        if ($compileExit -eq 0) {
            $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
            $runExit = $LASTEXITCODE
            [IO.File]::WriteAllLines((Join-Path $root ($variant.name + '.run.log')), [string[]]$output)
        }
        $summary = [regex]::Match(($output -join "`n"), '(?m)^SUMMARY checks=(\d+) failures=(\d+) unexpected=(\d+)')
        $killed = $variant.anchor -and $compileExit -eq 0 -and $runExit -eq 1 -and $summary.Success `
            -and [int]$summary.Groups[2].Value -gt 0 -and $summary.Groups[3].Value -eq '0' `
            -and @($output | Where-Object { $_ -match $variant.expected }).Count -gt 0
        $runs += [ordered]@{ name = $variant.name; compileExit = $compileExit; runtimeExit = $runExit;
            checks = if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 };
            failures = if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null };
            unexpected = if ($summary.Success) { [int]$summary.Groups[3].Value } else { $null }; killed = [bool]$killed }
    }
    if ($runs[0].compileExit -eq 0) {
        $exe = Join-Path $scratch 'native-il.exe'
        $compile = @(& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 `
            "-out:$exe" "-r:$scratch\Mono.Cecil.dll" "-r:$framework\System.dll" "-r:$framework\System.Core.dll" `
            (Join-Path $PSScriptRoot 'ConsumablePickupVfxNativeIlTests.cs') 2>&1 | ForEach-Object { "$_" })
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $root 'native-il.compile.log'), [string[]]$compile)
        $output = @()
        $runExit = $null
        if ($compileExit -eq 0) {
            $output = @(& $exe (Join-Path $ManagedDirectory 'Assembly-CSharp.dll') (Join-Path $scratch 'none.exe') `
                $SourceDirectory 2>&1 | ForEach-Object { "$_" })
            $runExit = $LASTEXITCODE
            [IO.File]::WriteAllLines((Join-Path $root 'native-il.run.log'), [string[]]$output)
        }
        $summary = [regex]::Match(($output -join "`n"), '(?m)^SUMMARY checks=(\d+) failures=(\d+) unexpected=(\d+)')
        $nativeRun = [ordered]@{ compileExit = $compileExit; runtimeExit = $runExit;
            checks = if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 };
            failures = if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null };
            unexpected = if ($summary.Success) { [int]$summary.Groups[3].Value } else { $null } }
    }
}
catch { $fatal = $_.Exception.Message }
finally {
    try {
        $wholeRoot = [IO.Path]::GetFullPath($root)
        $target = [IO.Path]::GetFullPath($scratch)
        if ([IO.Path]::GetDirectoryName($wholeRoot) -ine $tempRoot -or
            [IO.Directory]::GetParent($target).FullName -ine $wholeRoot -or
            (Split-Path -Leaf $target) -ne 'compile') { throw 'Cleanup target outside owned output' }
        $directory = Get-Item -LiteralPath $target -Force
        if (!$directory.PSIsContainer) { throw 'Scratch is not a directory' }
        for ($ancestor = $directory; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor' }
        }
        $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        $items = @((Get-Item -LiteralPath $wholeRoot -Force), $directory) +
            @(Get-ChildItem -LiteralPath $wholeRoot -Force -Recurse)
        foreach ($item in $items) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output' }
            if ((Get-Acl -LiteralPath $item.FullName).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $sid) {
                throw 'Output owner differs'
            }
            if ($item.FullName.StartsWith($target + '\', [StringComparison]::OrdinalIgnoreCase) -and $item.PSIsContainer) {
                throw 'Unexpected generated directory'
            }
        }
        if (@(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and (
            ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($wholeRoot + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($wholeRoot, [StringComparison]::OrdinalIgnoreCase) -ge 0)) }).Count) {
            throw 'Output still in use'
        }
        Remove-Item -LiteralPath $target -Recurse -Force -Confirm:$false
        $cleanup.removed = !(Test-Path -LiteralPath $target)
    }
    catch { $cleanup.reason = $_.Exception.Message }
}
$passed = $cleanup.removed -and $null -eq $fatal -and $runs.Count -eq 4 -and $runs[0].compileExit -eq 0 `
    -and $runs[0].runtimeExit -eq 0 -and $runs[0].checks -gt 0 -and $runs[0].failures -eq 0 `
    -and $runs[0].unexpected -eq 0 -and @($runs | Select-Object -Skip 1 | Where-Object { !$_.killed }).Count -eq 0 `
    -and $nativeRun -and $nativeRun.runtimeExit -eq 0 -and $nativeRun.checks -gt 0 -and $nativeRun.unexpected -eq 0
$result = [ordered]@{ issue = 572; status = if ($passed) { 'PASS' } else { 'FAIL' }; fatalError = $fatal;
    sourceDirectory = $SourceDirectory; candidateRoot = $project; outputRoot = $root;
    managedDirectory = $ManagedDirectory; bepinexCore = $BepInExCore;
    variants = $runs; cecil = $nativeRun; cleanup = $cleanup;
    nativeUnityExecution = $false; nativeLifecycleExecuted = $false;
    limits = 'Two actual product sources and actual Harmony installer in hand-written fake native surfaces; Cecil and wiring checks are read-only. No native lifecycle, real transport, game, deployment or full build.' }
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'result.json') -Encoding utf8
Write-Output ($result | ConvertTo-Json -Depth 6 -Compress)
Write-Output ('RESULT ' + (Join-Path $root 'result.json'))
if (!$passed) { exit 1 }
