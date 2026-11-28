#requires -Version 7.0
param([string]$SourceRevision, [string]$GameDirectory = "${env:ProgramFiles(x86)}\Steam\steamapps\common\Enter the Gungeon")
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$root = Split-Path $PSScriptRoot -Parent
$run = New-OfflineFixture '' 'etgm-transmogrify-endpoints-'
try {
    $src = Join-Path $root 'src'
    if ($SourceRevision) {
        # Only the mod's C# source; game assemblies are read in place and never rewritten.
        $zip = Join-Path $run.Scratch 'frozen.zip'
        & git -C $root archive --format=zip "--output=$zip" $SourceRevision -- src
        if ($LASTEXITCODE) { throw "Cannot read source revision $SourceRevision" }
        Expand-Archive -LiteralPath $zip -DestinationPath $run.Scratch
        $src = Join-Path $run.Scratch 'src'
    }
    $managed = Join-Path $GameDirectory 'EtG_Data/Managed'
    $core = Join-Path $GameDirectory 'BepInEx/core'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $run.Scratch 'Endpoints.exe'
    $sources = (Get-ChildItem -LiteralPath $src -Filter '*.cs' -File).FullName
    $arguments = @('/nologo','/langversion:5','/codepage:65001','/optimize+','/target:exe','/main:PoofEndpoints',"/out:$exe",
        "/r:$core/BepInEx.dll", "/r:$core/0Harmony.dll") + @(
        'Assembly-CSharp','Assembly-CSharp-firstpass','PlayMaker','UnityEngine','UnityEngine.CoreModule',
        'UnityEngine.ImageConversionModule','UnityEngine.PhysicsModule','UnityEngine.Physics2DModule','UnityEngine.AnimationModule',
        'UnityEngine.IMGUIModule','UnityEngine.ParticleSystemModule','UnityEngine.TextRenderingModule','UnityEngine.JSONSerializeModule' |
        ForEach-Object { "/r:$managed/$_.dll" }) + $sources + (Join-Path $PSScriptRoot 'TransmogrifyEndpoints.cs')
    if (Test-Path -LiteralPath (Join-Path $src 'EtgMultiplayerCompatVisualAssets.cs')) { $arguments += '/define:HAS_VISUAL_REGISTRY' }
    $rsp = Join-Path $run.Scratch 'sources.rsp'
    [IO.File]::WriteAllLines($rsp, [string[]]($arguments | ForEach-Object { '"' + $_ + '"' }))
    $build = Invoke-OfflineFixtureProcess $run $csc @("@$rsp") 'csharp5'
    if ($build.ExitCode) { throw $build.Text }

    # Rebind just the Unity/game and transport calls listed in PoofGameApi to recording CLR sinks.
    # Keep the complete plugin (including swap, tombstones, silent retirement and its actual view).
    Add-Type -Path (Join-Path $core 'Mono.Cecil.dll')
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule($exe)
    $offline = Join-Path $run.Scratch 'OfflineEndpoints.exe'
    try {
        $sinks = @{}
        foreach ($stub in $module.GetType('PoofGameApi').Methods) {
            $tag = $stub.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'GameCallAttribute' }
            if ($tag) { $sinks[$tag.ConstructorArguments[0].Value] = $stub }
        }
        $plugin = $module.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        $types = @($plugin) + @($plugin.NestedTypes | Where-Object Name -eq 'ClientTransmogrifyView')
        $registry = $module.GetType('EtgMultiplayer.CompatVisualAssetRegistry')
        if ($registry) { $types += $registry }
        foreach ($method in $types.Methods) {
            if (!$method.HasBody) { continue }
            foreach ($op in $method.Body.Instructions) {
                if ($op.OpCode.Name -notin @('call','callvirt')) { continue }
                $stub = $sinks[$op.Operand.FullName]
                if ($stub) { $op.OpCode = [Mono.Cecil.Cil.OpCodes]::Call; $op.Operand = $stub }
            }
        }
        $module.Write($offline)
    } finally { $module.Dispose() }

    $failed = $false
    foreach ($side in @('A','B')) {
        $result = Invoke-OfflineFixtureProcess $run $offline @($managed, $core, $side, $run.Scratch) $side
        $result.Text.TrimEnd()
        if ($result.ExitCode -gt 1 -or $result.Text -notmatch "ENDPOINT $side complete") { throw "Incomplete endpoint $side" }
        if ($result.ExitCode) { $failed = $true }
    }
    if ($failed) { exit 1 }
} finally { Remove-OfflineFixtureScratch $run }
