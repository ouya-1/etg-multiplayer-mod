$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$game = Split-Path $root -Parent
$run = Join-Path $root ('build/enemy-replica-lifecycle-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
foreach ($file in @('src/EtgMultiplayerEnemyReplicaLifecycle.cs','src/EtgMultiplayerMod.cs',
    'tests/EnemyReplicaLifecycleTests.cs','tests/test_enemy_replica_lifecycle.ps1','tests/RealPlayProbe.cs')) {
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination $inputs
}
Get-ChildItem -LiteralPath $inputs -File | Get-FileHash | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
Get-ChildItem -LiteralPath (Join-Path $game 'BepInEx/core') -Filter '*.dll' |
    Copy-Item -Destination $run
Copy-Item -LiteralPath (Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll') -Destination $run
Get-ChildItem -LiteralPath $run -Filter '*.dll' | Get-FileHash | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'library-hashes.json') -Encoding utf8
Add-Type -Path (Join-Path $run 'Mono.Cecil.dll')
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $run 'Assembly-CSharp.dll'))
try {
    $type = $assembly.MainModule.Types | Where-Object Name -eq 'BossStatueDeathController'
    $method = $type.Methods | Where-Object Name -eq 'OnDestroy'
    $instructions = @($method.Body.Instructions)
    $instructions | ForEach-Object ToString | Set-Content -LiteralPath (Join-Path $run 'native-statue-il.txt')
    $matches = 0
    for ($i = 1; $i -lt $instructions.Count - 2; $i++) {
        if ($instructions[$i-1].OpCode.Code.ToString() -eq 'Ldarg_0' -and
            $instructions[$i].Operand.ToString() -eq 'UnityEngine.Transform BraveBehaviour::get_transform()' -and
            $instructions[$i+1].Operand.ToString() -eq 'UnityEngine.Transform UnityEngine.Transform::get_parent()' -and
            $instructions[$i+2].Operand.ToString() -eq 'UnityEngine.GameObject UnityEngine.Component::get_gameObject()') { $matches++ }
    }
    if ($matches -ne 1) { throw 'Unexpected real native statue IL' }
} finally { $assembly.Dispose() }
$source = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerEnemyReplicaLifecycle.cs'))
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
function Invoke-Case([string]$Name, [string]$Text, [string]$Expected = '') {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    & $csc /nologo /langversion:5 /utf8output "/out:$exe" "-r:$run/0Harmony.dll" $cs (Join-Path $inputs 'EnemyReplicaLifecycleTests.cs')
    if ($LASTEXITCODE) { throw "Compilation failed $Name" }
    $log = @(& $exe 2>&1)
    $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if (-not ($log -match '^REPLICA-LIFECYCLE checks=')) { throw "Incomplete case $Name : $log" }
    if ($Expected) {
        if ($exit -eq 0 -or -not ($log -like "*$Expected*")) { throw "Mutation survived $Name" }
    } elseif ($exit -ne 0) { throw "Baseline failed: $log" }
}
Invoke-Case baseline $source
$mutants = @(
    @('all-owned','if (component == null) return false;', 'return true;', 'FAIL ordinary actor is not replica'),
    @('no-ancestor','owner = owner.parent', 'owner = null', 'FAIL nested replica ownership retained'),
    @('pit-authority-leaked','return !IsNetworkEnemyReplica(__instance);', 'return __instance is DraGunController || !IsNetworkEnemyReplica(__instance);', 'FAIL replica never owns pit flags'),
    @('death-authority-leaked','return !IsNetworkEnemyReplica(__instance);', 'return __instance is AIActor || !IsNetworkEnemyReplica(__instance);', 'FAIL replica cannot reward or clear floor'),
    @('native-parent-hidden','if (parent == null && IsNetworkEnemyReplica(owner))', 'if (parent == null)', 'FAIL unowned missing parent still raises native failure'),
    @('existing-parent-skipped','if (parent == null && IsNetworkEnemyReplica(owner))', 'if (IsNetworkEnemyReplica(owner))', 'FAIL existing parent cleanup preserved'),
    @('il-count-unchecked','if (matches != 1)', 'if (false)', 'FAIL unexpected native IL rejected'),
    @('branch-unchecked','if (instructions[j].labels.Count != 0 || instructions[j].blocks.Count != 0)', 'if (false)', 'FAIL interior branch rejected')
)
foreach ($m in $mutants) {
    if (-not $source.Contains($m[1])) { throw "Missing mutation anchor $($m[0])" }
    Invoke-Case $m[0] $source.Replace($m[1], $m[2]) $m[3]
    Write-Host "MUTATION-REJECTED $($m[0])"
}
$mod = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerMod.cs'))
$probe = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayProbe.cs'))
if (-not $mod.Contains('InstallEnemyReplicaLifecycleHooks(h);') -or
    -not $mod.Contains('if (go != null) go.AddComponent<NetworkEnemyReplica>();') -or
    -not $probe.Contains('"ReplicaDragunPitPrefix", true)') -or
    -not $source.Contains('new string[] { "ForceDeath", "HandleRewards" }') -or
    -not $probe.Contains('"ForceDeath", "ReplicaDeathAuthorityPrefix", true)') -or
    -not $probe.Contains('"HandleRewards", "ReplicaDeathAuthorityPrefix", true)') -or
    -not $probe.Contains('statuePatches.Transpilers')) { throw 'Missing lifecycle installation/audit' }
@{ passed=$true; mutationCount=$mutants.Count; nativeUnityExecution=$false;
    experience='Offline actual Harmony IL transformation and native IL inspection only; no FPS/network/stability samples.' } | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Get-Content -LiteralPath (Join-Path $run 'baseline.log')
Write-Host "REPLICA-LIFECYCLE-EVIDENCE $run"
