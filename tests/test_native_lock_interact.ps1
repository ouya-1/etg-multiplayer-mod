param([switch]$Original, [switch]$SkipMutations, [string]$DecompiledRoot)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path $PSScriptRoot -Parent
$sourcePath = Join-Path $root 'src/EtgMultiplayerDoorLock.cs'
$nativePath = if ($DecompiledRoot) { Join-Path $DecompiledRoot 'InteractableLock.cs' } else { Join-Path $root 'decompiled/InteractableLock.cs' }
$harnessPath = Join-Path $PSScriptRoot 'NativeLockInteractTests.cs'
$out = Join-Path $root ('build/native-lock-interact-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$inputs = @($sourcePath, $nativePath, $harnessPath, $PSCommandPath)
$hashes = @{}
foreach ($path in $inputs) {
    $hashes[$path] = (Get-FileHash -LiteralPath $path).Hash
    Copy-Item -LiteralPath $path -Destination (Join-Path $out 'inputs')
}
$hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'input-hashes.json') -Encoding utf8
function Method([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature)
    if ($start -lt 0) { throw "Missing method: $signature" }
    $open = $text.IndexOf('{', $start)
    $depth = 1
    $end = $open + 1
    while ($depth -gt 0 -and $end -lt $text.Length) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw 'Unbalanced method' }
    $text.Substring($start, $end - $start)
}
$source = [IO.File]::ReadAllText($sourcePath)
$native = [IO.File]::ReadAllText($nativePath)
$harness = [IO.File]::ReadAllText($harnessPath)
$methods = [ordered]@{}
foreach ($signature in @(
    'private void InstallDoorLockHooks(', 'public static bool DoorLockInteractPrefix(',
    'public static bool NativeLockInteractPrefix(', 'public static void NativeLockInteractPostfix(',
    'private static bool DoorLockInterceptAllowed(', 'private bool TryInterceptDoorInteract(',
    'public static void DoorLockUnlockedPostfix(', 'public static void DoorLockBustedPostfix(',
    'private void PublishLocalDoorChange(', 'private bool DescribeDoor('
)) { $methods[$signature] = Method $source $signature }
$nativeMethods = (Method $native 'public void Interact(PlayerController player)') + "`n" +
    (Method $native 'public void ForceUnlock()')
$newHooks = $methods['public static bool NativeLockInteractPrefix('] + $methods['public static void NativeLockInteractPostfix(']
if ($newHooks -match '\.ForceUnlock\(|\.Interact\(|\.KeyBullets\s*=|\.IsLocked\s*=|ChargeDoorKey\(') {
    throw 'New hooks must observe native unlock, not execute or debit it'
}
$baselineMethods = $methods.Values -join "`n"
function RunCase([string]$name, [string]$code, [string]$failure) {
    $cs = Join-Path $out ($name + '.cs')
    $exe = Join-Path $out ($name + '.exe')
    [IO.File]::WriteAllText($cs, $harness.Replace('// SOURCE_METHODS', $code).Replace('// NATIVE_METHODS', $nativeMethods))
    $compiler = & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" $cs 2>&1
    $compiler | Set-Content -LiteralPath (Join-Path $out ($name + '-compile.log')) -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $name ($out)" }
    $lines = @(& $exe 2>&1)
    $exit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $out ($name + '.log')) -Encoding utf8
    if (!$failure -and $exit -ne 0) { throw "$name failed: $lines" }
    if ($failure -and ($exit -ne 1 -or !($lines -match [regex]::Escape("FAIL: $failure")))) {
        throw "Expected mutation failure missing: $name ($out): $lines"
    }
    $lines
}
if ($Original) {
    $install = $methods['private void InstallDoorLockHooks(']
    $old = [regex]::Replace($install,
        'harmony.Patch\(lockInteract,\s*prefix: new HarmonyMethod\(hooks.GetMethod\("NativeLockInteractPrefix"\)\),\s*postfix: new HarmonyMethod\(hooks.GetMethod\("NativeLockInteractPostfix"\)\)\);',
        'harmony.Patch(lockInteract, prefix: new HarmonyMethod(hooks.GetMethod("DoorLockInteractPrefix")));')
    if ($old -eq $install) { throw 'Original hook mutation anchor missing' }
    $baseline = RunCase 'original' $baselineMethods.Replace($install, $old) 'host native interaction publishes once'
} else {
    $baseline = RunCase 'baseline' $baselineMethods ''
}
$count = 0
if (!$Original -and !$SkipMutations) {
    $prefix = 'public static bool NativeLockInteractPrefix('
    $postfix = 'public static void NativeLockInteractPostfix('
    $mutations = @(
        @('publish-removed', $postfix, 'DoorLockUnlockedPostfix(__instance);', '', 'host native interaction publishes once'),
        @('before-state-removed', $postfix, '!__state || ', '', 'already unlocked interaction neither republishes nor pays'),
        @('after-state-removed', $postfix, '__instance.IsLocked || ', '', 'no key retains native feedback without publishing'),
        @('busted-outcome-removed', $postfix, ' || __instance.IsBusted', '', 'busted outcome not reported as unlock'),
        @('normal-mode-removed', $prefix, '&& (__instance.lockMode == InteractableLock.InteractableLockMode.NORMAL || ratLock)', '', 'npc jail mode not published or requested on host'),
        @('primary-player-removed', $prefix, '&& __0 == gm.PrimaryPlayer', '', 'ineligible host interaction not published 4'),
        @('suppress-removed', $prefix, ' && !__instance.Suppress', '', 'ineligible host interaction not published 6'),
        @('client-request-removed', $prefix, 'return DoorLockInteractPrefix(__instance, __0);', 'return true;', 'client still requests before native unlock and debit'),
        @('postfix-client-removed', $postfix, ' || (plugin.IsClient && !ratLock)', '', 'role change before postfix does not publish'),
        @('client-rat-prefix-removed', $prefix, '(!plugin.IsClient || ratLock)', '!plugin.IsClient', 'client rat lair native unlock sends WantUnlocked without charging normal key'),
        @('client-rat-postfix-removed', $postfix, '(plugin.IsClient && !ratLock)', 'plugin.IsClient', 'client rat lair native unlock sends WantUnlocked without charging normal key'),
        @('rat-known-open-guard-removed', $prefix, 'if (id > 0 && plugin.doorStateById.TryGetValue(id, out known) && known != DoorLockWire.StateLocked)', 'if (false)', 'known-open rat lock prefix blocks native and clears postfix state RESOURCEFUL_RAT')
    )
    foreach ($mutation in $mutations) {
        $method = $methods[$mutation[1]]
        if (!$method.Contains($mutation[2])) { throw "Missing mutation anchor: $($mutation[0])" }
        $null = RunCase $mutation[0] $baselineMethods.Replace($method, $method.Replace($mutation[2], $mutation[3])) $mutation[4]
        $count++
    }
}
foreach ($path in $inputs) {
    if ((Get-FileHash -LiteralPath $path).Hash -ne $hashes[$path]) { throw "Input changed: $path" }
}
$checkMatch = [regex]::Match(($baseline -join "`n"), 'PASS checks=(\d+)')
[ordered]@{
    passed = !$Original; originalRejected = [bool]$Original
    checks = if ($checkMatch.Success) { [int]$checkMatch.Groups[1].Value } else { 0 }
    mutations = $count; nativeUnityExecution = $false
    scope = 'Extracted product hooks, installer and publisher with native decompiled Interact/ForceUnlock. Harmony dispatch, Unity callbacks and network transport are substituted.'
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$baseline
"Evidence: $out"
