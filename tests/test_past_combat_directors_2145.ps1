#requires -Version 7.0
param(
    [string]$GameRoot = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon',
    [string]$DecompiledRoot = '',
    [switch]$SkipMutations
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $DecompiledRoot) { $DecompiledRoot = Join-Path $GameRoot 'multiplayer_mod\decompiled' }
$out = Join-Path $project ('build\past-directors-2145-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
Write-Output "PAST-DIRECTORS output=$out; CLR/Harmony fixture and read-only IL checks; no Unity execution."
$ancestor = Get-Item -LiteralPath $project
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$generated = [Collections.Generic.List[string]]::new()
$cases = [Collections.Generic.List[object]]::new()
$result = [ordered]@{ status = 'failed'; nativeUnityExecution = $false; cases = $cases; staticChecks = 0; cleanup = '' }
$runnerExit = 1
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $name)
    }
    function Native-Method([string]$type, [string]$name) {
        $source = [IO.File]::ReadAllText((Join-Path $DecompiledRoot "$type.cs"))
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
        $methods = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($methods.Count -ne 1) { throw "Expected unique $type.$name" }
        return $methods[0]
    }
    $convictStart = Native-Method 'ConvictPastController' 'Start'
    $startStatements = @($convictStart.Body.Statements)
    if ($startStatements[0].Condition.ToString() -cne 'Dungeon.IsGenerating' -or
        $startStatements[1].ToString() -notmatch 'NightclubCrowdController' -or
        $startStatements[2].ToString() -notmatch 'OnPanic' -or
        $startStatements[3].Condition.ToString() -cne 'InstantBossFight') { throw 'Convict Start projection drifted.' }
    $startProjection = ($startStatements[0..3] | ForEach-Object { $_.ToString() }) -join "`n"
    $native = 'using System; using System.Collections; using System.Collections.Generic;' + "`n" +
        'public partial class GuidePastController {' + (Native-Method 'GuidePastController' 'Start').ToString() + '}' + "`n" +
        'public partial class ConvictPastController { private IEnumerator Start() {' + $startProjection + '}' +
        (Native-Method 'ConvictPastController' 'HandleBossStart').ToString() +
        (Native-Method 'ConvictPastController' 'HandlePrematurePanic').ToString() + '}'
    $nativeFile = Join-Path $out 'NativeProjection.cs'
    [IO.File]::WriteAllText($nativeFile, $native)
    $generated.Add($nativeFile)
    $core = Join-Path $GameRoot 'BepInEx\core'
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'HarmonyXInterop.dll')) {
        $dependency = Join-Path $core $name
        if (-not (Test-Path -LiteralPath $dependency)) { continue }
        $copy = Join-Path $out $name
        Copy-Item -LiteralPath $dependency -Destination $copy
        $generated.Add($copy)
    }
    $product = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerPastCombatDirectors.cs'))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    function Run-Case([string]$name, [string]$source, [string]$expected = '') {
        $file = Join-Path $out "$name.cs"
        $exe = Join-Path $out "$name.exe"
        [IO.File]::WriteAllText($file, $source)
        $generated.Add($file)
        $generated.Add($exe)
        $compile = @(& $compiler /nologo /utf8output /langversion:5 /optimize+ "/out:$exe" "/r:$(Join-Path $out '0Harmony.dll')" $file $nativeFile (Join-Path $project 'tests\PastCombatDirectors2145.cs') 2>&1)
        $compileExit = $LASTEXITCODE
        $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.txt")
        if ($compileExit -ne 0) { throw "Compile failed $name : $compile" }
        $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
        $caseExit = $LASTEXITCODE
        $output | Set-Content -LiteralPath (Join-Path $out "$name-output.txt")
        $cases.Add([ordered]@{ name = $name; compileExit = $compileExit; exitCode = $caseExit; expectedFailure = $expected; output = $output })
        if ($expected) {
            if ($caseExit -ne 1 -or -not ($output | Where-Object { $_.StartsWith("FAIL $expected") })) {
                throw "Mutation not detected: $name : $output"
            }
        } elseif ($caseExit -ne 0) { throw "Baseline failed: $output" }
        Write-Output "PASS $name $($output -join ' ')"
    }
    Run-Case 'baseline' $product
    if (-not $SkipMutations) {
        $targetAnchor = 'if (instruction.opcode == OpCodes.Ldsfld && Equals(instruction.operand, allHealth))'
        $mutations = @(
            @('convict-instant', $targetAnchor, $targetAnchor.Replace('))', ') && !(__originalMethod.DeclaringType.DeclaringType == typeof(ConvictPastController) && __originalMethod.DeclaringType.Name.Contains("<Start>")))'), 'client: convict instant combat target'),
            @('convict-dialogue', $targetAnchor, $targetAnchor.Replace('))', ') && !(__originalMethod.DeclaringType.DeclaringType == typeof(ConvictPastController) && __originalMethod.DeclaringType.Name.Contains("<HandleBossStart>")))'), 'client: convict dialogue combat target'),
            @('guide-presence', $targetAnchor, $targetAnchor.Replace('))', ') && __originalMethod.DeclaringType.DeclaringType != typeof(GuidePastController))'), 'client: guide took wolf presence'),
            @('guide-tail', 'if (guideFade == null || !instruction.Calls(guideFade)) continue;', 'if (true) continue;', 'client: guide took boss activation'),
            @('guide-trigger', 'prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PastDirectorOwnsCombat")', 'prefix: null', 'client: guide dialogue or combat trigger ownership'),
            @('host-blocked', 'plugin == null || !plugin.sessionStarted || !plugin.IsClient', 'plugin == null || !plugin.sessionStarted', 'host: guide took wolf presence'),
            @('disconnected-blocked', 'plugin == null || !plugin.sessionStarted || !plugin.IsClient', 'plugin == null || !plugin.IsClient', 'disconnected-client: guide took wolf presence')
        )
        foreach ($mutation in $mutations) {
            if ([regex]::Matches($product, [regex]::Escape($mutation[1])).Count -ne 1) { throw "Mutation anchor: $($mutation[0])" }
            Run-Case $mutation[0] ($product.Replace($mutation[1], $mutation[2])) $mutation[3]
        }
    }

    Add-Type -Path (Join-Path $core 'Mono.Cecil.dll')
    function Check([bool]$ok, [string]$name) {
        if (-not $ok) { throw "IL check failed: $name" }
        $result.staticChecks++
    }
    function Calls($method, [string]$name) {
        @($method.Body.Instructions | Where-Object { $_.OpCode.Name -in @('call', 'callvirt') -and $_.Operand.Name -ceq $name })
    }
    $nativeAssembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameRoot 'EtG_Data\Managed\Assembly-CSharp.dll'))
    $modAssembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $project 'build\EtgMultiplayerMod.dll'))
    try {
        foreach ($pair in @(@('ConvictPastController', 'Start'), @('ConvictPastController', 'HandleBossStart'), @('GuidePastController', 'Start'))) {
            $type = $nativeAssembly.MainModule.GetType($pair[0])
            $factory = @($type.Methods | Where-Object Name -CEQ $pair[1])[0]
            $constructor = @($factory.Body.Instructions | Where-Object { $_.OpCode.Name -ceq 'newobj' })[0]
            $iterator = $type.NestedTypes | Where-Object FullName -CEQ $constructor.Operand.DeclaringType.FullName
            $move = $iterator.Methods | Where-Object Name -CEQ 'MoveNext'
            Check ($null -ne $move) "$($pair -join '.') iterator from factory"
            $healthReads = @($move.Body.Instructions | Where-Object { $_.OpCode.Name -ceq 'ldsfld' -and $_.Operand.Name -ceq 'AllHealthHavers' })
            Check ($healthReads.Count -eq 1) "$($pair -join '.') exact health-list read"
            if ($pair[0] -ceq 'GuidePastController') {
                Check (-not $move.Body.HasExceptionHandlers) 'Guide tail has no exception region'
                $fade = @(Calls $move 'TriggerPastFadeIn')
                Check ($fade.Count -eq 1) 'Guide exact fade anchor'
                foreach ($field in @('m_transform', 'm_guide', 'm_coop', 'm_dog', 'OnInteractionBegan', 'OnInteractionFinished')) {
                    $writes = @($move.Body.Instructions | Where-Object { $_.OpCode.Name -ceq 'stfld' -and $_.Operand.Name -ceq $field })
                    Check ($writes.Count -eq 1 -and $writes[0].Offset -lt $fade[0].Offset) "Guide setup before fade: $field"
                }
                Check (@($move.Body.Instructions | Where-Object { $_.Offset -gt $fade[0].Offset -and $_.OpCode.Name -ceq 'ldsfld' -and $_.Operand.Name -ceq 'AllEnemies' }).Count -gt 0) 'Guide enemy body tail after fade'
                Check (@(Calls $move 'SetActive').Count -eq 1 -and @(Calls $move 'SetActive')[0].Offset -gt $fade[0].Offset) 'Guide boss activation after fade'
            }
        }
        $plugin = $modAssembly.MainModule.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        $floor = $plugin.Methods | Where-Object Name -CEQ 'ApplyRecoveryFloor'
        $enemies = $plugin.Methods | Where-Object Name -CEQ 'ClearEnemies'
        $bosses = $plugin.Methods | Where-Object Name -CEQ 'ClearBossState'
        function Valid-FloorCleanup {
            $clear = @(Calls $floor 'ClearEnemies')
            $descriptor = @($floor.Body.Instructions | Where-Object { $_.OpCode.Name -ceq 'stfld' -and $_.Operand.Name -ceq 'currentFloorDescriptor' })
            return $clear.Count -eq 1 -and $descriptor.Count -eq 1 -and
                $floor.Body.Instructions.IndexOf($clear[0]) -lt $floor.Body.Instructions.IndexOf($descriptor[0]) -and
                @(Calls $floor 'ClearPastScene').Count -eq 0 -and @(Calls $enemies 'ClearBossState').Count -eq 1 -and @(Calls $bosses 'ClearPastScene').Count -eq 1
        }
        Check (Valid-FloorCleanup) 'single floor cleanup before descriptor through enemy/boss chain'
        if (-not $SkipMutations) {
            foreach ($edge in @(@($floor, 'ClearEnemies'), @($enemies, 'ClearBossState'), @($bosses, 'ClearPastScene'))) {
                $instruction = @(Calls $edge[0] $edge[1])[0]
                $opcode = $instruction.OpCode
                $instruction.OpCode = [Mono.Cecil.Cil.OpCodes]::Nop
                Check (-not (Valid-FloorCleanup)) "negative missing edge $($edge[1])"
                $instruction.OpCode = $opcode
            }
            $instruction = @(Calls $floor 'ClearEnemies')[0]
            $index = $floor.Body.Instructions.IndexOf($instruction)
            $floor.Body.Instructions.RemoveAt($index)
            $floor.Body.Instructions.Add($instruction)
            Check (-not (Valid-FloorCleanup)) 'negative cleanup moved after descriptor'
            $floor.Body.Instructions.Remove($instruction) | Out-Null
            $floor.Body.Instructions.Insert($index, $instruction)
        }
        $advance = $plugin.NestedTypes | Where-Object Name -Like '*AdvanceToNextQueuedPastCR*'
        Check (@(Calls ($advance.Methods | Where-Object Name -CEQ 'MoveNext') 'ClearPastScene').Count -eq 1) 'host queued past retains cleanup'
        Check (@(Calls ($plugin.Methods | Where-Object Name -CEQ 'InstallPastSceneHooks') 'InstallPastCombatDirectorHooks').Count -eq 1) 'new hooks installed by existing entry'
    } finally {
        $nativeAssembly.Dispose()
        $modAssembly.Dispose()
    }
    $result.status = 'passed'
    $runnerExit = 0
} catch {
    $result.error = $_.Exception.Message
    Write-Output "PAST-DIRECTORS failed: $($result.error)"
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor.' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'Output owner changed.' }
        $prefix = $out + '\'
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($prefix, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count) { throw 'Active output consumer.' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $item = Get-Item -LiteralPath $path
            if ($item.DirectoryName -ne $out -or $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Unsafe generated path.' }
            Remove-Item -LiteralPath $item.FullName -Confirm:$false
        }
        $result.cleanup = 'Removed owned generated sources/executables and dependency copies; kept logs/result and product build.'
    } catch {
        $runnerExit = 1
        $result.status = 'failed'
        $result.cleanup = "blocked: $($_.Exception.Message)"
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json')
    Write-Output "PAST-DIRECTORS status=$($result.status) cases=$($cases.Count) staticChecks=$($result.staticChecks) cleanup=$($result.cleanup)"
}
exit $runnerExit
