param(
    [switch]$BuildOnly,
    [switch]$DeployOnly,
    # 原生存储隔离仍未验收；部署/启动按 docs/current/NATIVE_TEST_AUTHORIZATION.md 的长期授权执行。
    [switch]$LaunchGame,
    [switch]$UserAuthorizedLive,
    [switch]$SaveProtectionWaived,
    # Only -BuildOnly can read installation references from outside this checkout.
    [string]$BuildGameRoot,
    [string]$PublicizedAssemblyCSharp
)

$ErrorActionPreference = 'Stop'
if ($BuildOnly -and $DeployOnly) { throw 'Choose either -BuildOnly or -DeployOnly.' }
if ($BuildGameRoot -and (-not $BuildOnly -or $LaunchGame)) { throw '-BuildGameRoot is for BuildOnly, never deployment or launch.' }
# 默认（不传授权开关）仍然按原生存储隔离未验收处理：报 NATIVE_STORAGE_ISOLATION_UNVERIFIED，
# 并由 历史入口授权回归测试 守着。只有显式 -LaunchGame + -UserAuthorizedLive
# + -SaveProtectionWaived 才按 docs/current/NATIVE_TEST_AUTHORIZATION.md 的长期授权执行
#（与 etg-test-lab/probes/run_real_play_probe.ps1 同一套入口，且仍然如实记 nativeStorageIsolationVerified=false）。
. (Join-Path $PSScriptRoot 'etg-test-lab\probes\ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'etg-test-lab\probes\ProbeAuthorizedLive.ps1')
if ($LaunchGame) {
    Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive ([bool]$UserAuthorizedLive) `
        -SaveProtectionWaived ([bool]$SaveProtectionWaived)
}
Assert-ProbeNativeStorageLaunch -LaunchRequested (-not [bool]$BuildOnly) -StorageIsolationWaived:$LaunchGame
$root = if ($BuildGameRoot) { (Resolve-Path -LiteralPath $BuildGameRoot).Path } else { Split-Path -Parent $PSScriptRoot }
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $PSScriptRoot 'build\EtgMultiplayerMod.dll'
. (Join-Path $PSScriptRoot 'tools\test_input_index.ps1')
$src = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot 'src') | ForEach-Object FullName)
$managed = Join-Path $root 'EtG_Data\Managed'

$defaultPublicized = 'C:\workbase\挺进地牢mod开发社区推荐工具\publicized-dll\Assembly-CSharp.dll'
$pubDir = Join-Path $PSScriptRoot 'build\publicized'
$pubAsmPath = Join-Path $pubDir 'Assembly-CSharp.dll'
$override = if ($PublicizedAssemblyCSharp) { $PublicizedAssemblyCSharp } else { $env:ETGM_PUBLICIZED_ASSEMBLY_CSHARP }
if ($BuildGameRoot -and $override -and [IO.Path]::GetFullPath($override) -ine $pubAsmPath) {
    throw 'BLOCKED: explicit BuildGameRoot requires publicizing its own Assembly-CSharp.dll in this checkout.'
}
$assemblyCSharpRef = if (!$BuildGameRoot -and $override) {
    $override
} elseif (!$BuildGameRoot -and (Test-Path -LiteralPath $defaultPublicized -PathType Leaf)) {
    $defaultPublicized
} else {
    $rawAsmPath = Join-Path $managed 'Assembly-CSharp.dll'
    $pubStampPath = $pubAsmPath + '.stamp'
    $rawInfo = Get-Item -LiteralPath $rawAsmPath
    $wantStamp = "$($rawInfo.FullName):$($rawInfo.Length):$($rawInfo.LastWriteTimeUtc.Ticks)"
    $haveStamp = if (Test-Path -LiteralPath $pubStampPath -PathType Leaf) {
        (Get-Content -LiteralPath $pubStampPath -Raw).Trim()
    } else { '' }
    if (-not (Test-Path -LiteralPath $pubAsmPath -PathType Leaf) -or $haveStamp -cne $wantStamp) {
        New-Item -ItemType Directory -Force -Path $pubDir | Out-Null
        $cecilPath = Join-Path $root 'BepInEx\core\Mono.Cecil.dll'
        Add-Type -Path $cecilPath
        $resolver = New-Object Mono.Cecil.DefaultAssemblyResolver
        $resolver.AddSearchDirectory($managed)
        $readerParams = New-Object Mono.Cecil.ReaderParameters
        $readerParams.AssemblyResolver = $resolver
        $asmDef = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($rawAsmPath, $readerParams)
        try {
            $queue = New-Object 'System.Collections.Generic.Queue[Mono.Cecil.TypeDefinition]'
            foreach ($t in $asmDef.MainModule.Types) { $queue.Enqueue($t) }
            while ($queue.Count -gt 0) {
                $td = $queue.Dequeue()
                if ($td.IsNested) {
                    if ($td.IsNestedPrivate -or $td.IsNestedFamily -or $td.IsNestedAssembly -or $td.IsNestedFamilyOrAssembly -or $td.IsNestedFamilyAndAssembly) {
                        $td.IsNestedPublic = $true
                    }
                } elseif (-not $td.IsPublic) {
                    $td.IsPublic = $true
                }
                foreach ($nt in $td.NestedTypes) { $queue.Enqueue($nt) }
                $eventNames = New-Object 'System.Collections.Generic.HashSet[string]'
                foreach ($ev in $td.Events) { [void]$eventNames.Add($ev.Name) }
                foreach ($fd in $td.Fields) {
                    if (-not $fd.IsPublic -and -not $eventNames.Contains($fd.Name)) { $fd.IsPublic = $true }
                }
                foreach ($md in $td.Methods) {
                    if (-not $md.IsPublic) { $md.IsPublic = $true }
                }
            }
            $asmDef.Write($pubAsmPath)
        } finally {
            $asmDef.Dispose()
        }
        [IO.File]::WriteAllText($pubStampPath, $wantStamp)
    }
    $pubAsmPath
}
if (-not (Test-Path -LiteralPath $assemblyCSharpRef -PathType Leaf)) {
    throw "Publicized Assembly-CSharp.dll not found: $assemblyCSharpRef"
}

# 注意: UnityEngine.JsonUtility 位于引擎的独立模块程序集（不是 CoreModule），
# 掉落物信息卡文案的 JSON 装载/默认模板写出需要它（src/EtgMultiplayerDropInfoText.cs）。
$references = @(
    "$managed\mscorlib.dll",
    "$managed\System.dll",
    "$managed\System.Core.dll",
    "$root\BepInEx\core\BepInEx.dll",
    "$root\BepInEx\core\0Harmony.dll",
    "$root\BepInEx\core\Mono.Cecil.dll",
    "$root\BepInEx\core\MonoMod.Utils.dll",
    $assemblyCSharpRef,
    "$managed\Assembly-CSharp-firstpass.dll",
    "$managed\PlayMaker.dll",
    "$managed\UnityEngine.dll",
    "$managed\UnityEngine.CoreModule.dll",
    "$managed\UnityEngine.ImageConversionModule.dll",
    "$managed\UnityEngine.PhysicsModule.dll",
    "$managed\UnityEngine.Physics2DModule.dll",
    "$managed\UnityEngine.AnimationModule.dll",
    "$managed\UnityEngine.IMGUIModule.dll"
    "$managed\UnityEngine.ParticleSystemModule.dll",
    "$managed\UnityEngine.TextRenderingModule.dll",
    "$managed\UnityEngine.JSONSerializeModule.dll"
) | ForEach-Object { "-r:$_" }

# Independent original sprites are embedded so a deployed DLL needs no writable
# docs directory. Missing resources still fall back to the native text UI.
$spriteResources = @(
    foreach ($folder in @('sprites', 'browser-sprites')) {
        Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot "docs\lobby-v1\assets\$folder") -Filter '*.png' -File |
            ForEach-Object { "-resource:$($_.FullName),EtgmSprites.$folder.$($_.Name)" }
    }
)
# The full source/resource/reference command now exceeds Windows' 32767-character
# process command-line limit. csc response files preserve all inputs without the
# misleading PowerShell StandardOutputEncoding launch failure at that limit.
$response = Join-Path $PSScriptRoot 'build\product-compile.rsp'
# build\ is gitignored, so a fresh checkout has no folder for the response file or the output DLL.
[void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $response))
$compileArgs = @('-nologo', '-utf8output', '-codepage:65001', '-nostdlib+', '-target:library',
    '-langversion:5', '-optimize+', '-unsafe+', "-out:$out") + $src + $references + $spriteResources
[IO.File]::WriteAllLines($response, @($compileArgs | ForEach-Object { '"' + $_ + '"' }),
    [Text.UTF8Encoding]::new($true))
& $csc -noconfig "@$response"
if ($LASTEXITCODE -ne 0) { throw 'BUILD-FAILED-NOT-DEPLOYED' }
if ($BuildOnly) {
    Write-Host 'BUILD-OK NOT-DEPLOYED'
    return
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) {
    throw 'BUILD-OK NOT-DEPLOYED: close running game instances before replacing the plugin.'
}

# 默认 Sockets 需要原生桥。先确认本地构建的两个文件都在，再替换任何已安装文件。
$bridgeDir = Join-Path $PSScriptRoot 'native\steamnet_bridge\build\x64\Release'
$bridgeDll = Join-Path $bridgeDir 'etgm_steamnet_bridge.dll'
$bridgeStamp = "$bridgeDll.build.txt"
if (!(Test-Path -LiteralPath $bridgeDll -PathType Leaf) -or !(Test-Path -LiteralPath $bridgeStamp -PathType Leaf)) {
    throw 'BUILD-OK NOT-DEPLOYED: build the current x64 Steam bridge DLL and .dll.build.txt before deploying.'
}
$bridgeTarget = Join-Path $root 'BepInEx\plugins\etgm_native'
New-Item -ItemType Directory -Path $bridgeTarget -Force | Out-Null
Copy-Item -LiteralPath $bridgeDll -Destination $bridgeTarget -Force
Copy-Item -LiteralPath $bridgeStamp -Destination $bridgeTarget -Force
Copy-Item -LiteralPath $out -Destination (Join-Path $root 'BepInEx\plugins\EtgMultiplayerMod.dll') -Force
Write-Host ('BRIDGE-DEPLOYED ' + (Split-Path -Leaf $bridgeDll))
if ($DeployOnly) {
    Write-Host 'BUILD-OK DEPLOYED-NOT-STARTED'
    return
}

# Invoking the script without a mode requests the interactive dual-box test.
Start-Process -FilePath (Join-Path $root 'EtG.exe') -WorkingDirectory $root `
    -ArgumentList '-windowed','-etgm-listen','7777','-etgm-tag','A','-etgm-showui','-etgm-autohost','-etgm-window','960x540','-etgm-pos','0,100'
Start-Sleep -Seconds 4
Start-Process -FilePath (Join-Path $root 'EtG.exe') -WorkingDirectory $root `
    -ArgumentList '-windowed','-etgm-listen','7778','-etgm-connect','127.0.0.1:7777','-etgm-tag','B','-etgm-showui','-etgm-window','960x540','-etgm-pos','960,100'
Write-Host 'BUILD-OK DEPLOYED-AND-STARTED'
