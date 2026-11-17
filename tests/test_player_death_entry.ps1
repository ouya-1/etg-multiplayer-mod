param(
    [string]$SourceDirectory = '',
    [string]$GameAssembly = '',
    [string]$HarmonyDirectory = '',
    [string]$BaselineRevision = '03d04cbca4c7076f2f0a6de91b6540c69aba1154',
    [string]$Compiler = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$commonGit = (& git -C $project rev-parse --path-format=absolute --git-common-dir).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve main repository.' }
$mainRepository = Split-Path -Parent $commonGit
$gameRoot = Split-Path -Parent $mainRepository
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (!$GameAssembly) { $GameAssembly = Join-Path $gameRoot 'EtG_Data/Managed/Assembly-CSharp.dll' }
if (!$HarmonyDirectory) { $HarmonyDirectory = Join-Path $gameRoot 'BepInEx/core' }
if (!$Compiler) { $Compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$GameAssembly = (Resolve-Path -LiteralPath $GameAssembly).Path
$HarmonyDirectory = (Resolve-Path -LiteralPath $HarmonyDirectory).Path
$Compiler = (Resolve-Path -LiteralPath $Compiler).Path
$framework = Split-Path -Parent $Compiler
$baselineCommit = (& git -C $project rev-parse --verify ($BaselineRevision + '^{commit}')).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Baseline revision must resolve to an existing commit.' }
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
foreach ($dependency in $dependencies) {
    if (!(Test-Path -LiteralPath (Join-Path $HarmonyDirectory $dependency))) { throw "Missing $dependency" }
}
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$root = Join-Path $tempRoot ('etgm1212-death-' + [Guid]::NewGuid().ToString('N'))
$scratch = Join-Path $root 'compile'
if (Test-Path -LiteralPath $root) { throw 'Fresh TEMP directory required.' }
New-Item -ItemType Directory -Path $root, $scratch | Out-Null
Write-Output "PLAYER_DEATH_ENTRY output=$root"
$scratchAcl = Get-Acl -LiteralPath $scratch
$scratchAcl.SetOwner([Security.Principal.WindowsIdentity]::GetCurrent().User)
Set-Acl -LiteralPath $scratch -AclObject $scratchAcl
$utf8 = [Text.UTF8Encoding]::new($false)
$members = [ordered]@{
    'EtgMultiplayerLifecycle.cs' = @('CoopPlayerDeathPrefix', 'DownLocalPlayer', 'ApplyLocalDowning',
        'LifePhaseDowned', '?OwnsCoopPlayerDeath', '?CoopHealthDeathContinue',
        '?CoopHealthDeathTranspiler', '?NativeCoopFinalizeDeath')
    'EtgMultiplayerGhostForm.cs' = @('GhostDownSpeedPrefix', 'GhostMovementModifiersField',
        'GhostMovementMultiplier', 'localGhostSpeed')
    'EtgMultiplayerVitals.cs' = @('LocalVitalsReady')
}
$runs = @()
$fatal = $null
$cleanup = [ordered]@{ status = 'PENDING'; scope = $scratch; retained = 'result.json and compiler/runtime logs' }
try {
    foreach ($variant in @('candidate', 'baseline')) {
        $directory = Join-Path $scratch $variant
        $source = if ($variant -eq 'candidate') { $SourceDirectory } else { Join-Path $directory 'source' }
        New-Item -ItemType Directory -Path $directory | Out-Null
        if ($variant -eq 'baseline') {
            New-Item -ItemType Directory -Path $source | Out-Null
            foreach ($file in $members.Keys) {
                $text = @(& git -C $project show ($baselineCommit + ':src/' + $file))
                if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $file" }
                [IO.File]::WriteAllText((Join-Path $source $file), ($text -join "`n"), $utf8)
            }
        }
        $extracted = @()
        foreach ($file in $members.Keys) {
            $output = Join-Path $directory $file
            & (Join-Path $project 'tools/extract_product_members.ps1') -Source $source -Out $output `
                -Members @{ $file = $members[$file] } -Usings @('System.Reflection', 'System.Reflection.Emit', 'HarmonyLib')
            $extracted += $output
        }
        foreach ($dependency in $dependencies) {
            Copy-Item -LiteralPath (Join-Path $HarmonyDirectory $dependency) -Destination $directory
        }
        $executable = Join-Path $directory 'PlayerDeathEntryTests.exe'
        $compileLog = Join-Path $root ($variant + '.compile.log')
        $runLog = Join-Path $root ($variant + '.run.log')
        $compileOutput = @(& $Compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -optimize- `
            "-out:$executable" "-r:$directory/0Harmony.dll" "-r:$directory/Mono.Cecil.dll" `
            "-r:$framework/System.dll" "-r:$framework/System.Core.dll" `
            (Join-Path $PSScriptRoot 'PlayerDeathEntryTests.cs') @extracted 2>&1 | ForEach-Object { "$_" })
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines($compileLog, [string[]]$compileOutput, $utf8)
        $output = @()
        $runExit = $null
        if ($compileExit -eq 0) {
            $output = @(& $executable $GameAssembly 2>&1 | ForEach-Object { "$_" })
            $runExit = $LASTEXITCODE
            [IO.File]::WriteAllLines($runLog, [string[]]$output, $utf8)
        }
        $summary = [regex]::Match(($output -join "`n"), '(?m)^SUMMARY checks=(\d+) failures=(\d+) unexpected=(\d+)')
        $targetFailures = @($output | Where-Object { $_ -match '^FAIL (blocked-(client|host)-|local-death-visual-tail-)' })
        $runs += [ordered]@{
            variant = $variant; sourceDirectory = $source; compileExit = $compileExit; runtimeExit = $runExit
            checks = if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 }
            failures = if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null }
            unexpected = if ($summary.Success) { [int]$summary.Groups[3].Value } else { $null }
            targetFailures = $targetFailures
            redObserved = [bool]($compileExit -eq 0 -and $runExit -eq 1 -and $summary.Success `
                -and $summary.Groups[3].Value -eq '0' `
                -and @($targetFailures | Where-Object { $_ -match '^FAIL blocked-client-' }).Count -gt 0 `
                -and @($targetFailures | Where-Object { $_ -match '^FAIL blocked-host-' }).Count -gt 0 `
                -and @($targetFailures | Where-Object { $_ -match '^FAIL local-death-visual-tail-' }).Count -gt 0)
        }
        Write-Output "$variant compile=$compileExit runtime=$runExit"
        if ($compileExit -ne 0) { $compileOutput | Select-Object -Last 20 | Write-Output }
        $output | Where-Object { $_ -match '^(FAIL |UNEXPECTED |SUMMARY |NATIVE_IL )' } | Write-Output
    }
} catch {
    $fatal = $_.Exception.Message
} finally {
    try {
        $rootFull = [IO.Path]::GetFullPath($root).TrimEnd('\')
        $scratchFull = [IO.Path]::GetFullPath($scratch).TrimEnd('\')
        if ([IO.Path]::GetDirectoryName($rootFull) -ne $tempRoot `
            -or [IO.Path]::GetFileName($rootFull) -notmatch '^etgm1212-death-[a-f0-9]{32}$' `
            -or $scratchFull -ne (Join-Path $rootFull 'compile')) { throw 'Unexpected cleanup target.' }
        $cursor = $scratchFull
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Reparse ancestor: $cursor"
            }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        $owner = [Security.Principal.WindowsIdentity]::GetCurrent().Name
        if ((Get-Acl -LiteralPath $scratchFull).Owner -ne $owner) { throw 'Scratch owner mismatch.' }
        $items = @(Get-ChildItem -LiteralPath $scratchFull -Recurse -Force)
        if (@($items | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count) {
            throw 'Reparse descendant in scratch.'
        }
        if (@($items | Where-Object { $_.Name -eq 'result.json' -or $_.Extension -eq '.log' }).Count) {
            throw 'Evidence must remain outside scratch.'
        }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($scratchFull + '\', [StringComparison]::OrdinalIgnoreCase)) `
            -or ($_.CommandLine -and $_.CommandLine.IndexOf($scratchFull, [StringComparison]::OrdinalIgnoreCase) -ge 0)
        })
        if ($consumers.Count) { throw 'Scratch still has live process consumers.' }
        Remove-Item -LiteralPath $scratchFull -Recurse -Force
        $cleanup.status = 'REMOVED'
    } catch {
        $cleanup.status = 'BLOCKED'
        $cleanup['reason'] = $_.Exception.Message
    }
}
$passed = !$fatal -and $runs.Count -eq 2 -and $runs[0].compileExit -eq 0 `
    -and $runs[0].runtimeExit -eq 0 -and $runs[0].checks -gt 0 `
    -and $runs[0].failures -eq 0 -and $runs[0].unexpected -eq 0 -and $runs[1].redObserved
$result = [ordered]@{
    issue = 1212; status = if ($passed) { 'PASS' } else { 'FAIL' }
    sourceDirectory = $SourceDirectory; baselineCommit = $baselineCommit
    gameAssembly = $GameAssembly; harmonyDirectory = $HarmonyDirectory
    runs = $runs; fatalError = $fatal; cleanup = $cleanup
    nativeUnityExecution = $false; windowPairing = 'NONE'
    limits = 'Complete product members extracted with Roslyn. Real Harmony patches execute simulated HealthHaver/PlayerController; real game IL is read only with Cecil. Full native Die instruction stream passes through product transpiler with setter mapped to fixture reflection; all other native operands remain Cecil references. No Unity, game deployment, native animation, actual rescue, transport or whole-product build. Native downing/settlement endpoints are fixture counters.'
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $root 'result.json') -Encoding utf8
Write-Output "RESULT $root/result.json status=$($result.status) cleanup=$($cleanup.status)"
if (!$passed) { exit 1 }
