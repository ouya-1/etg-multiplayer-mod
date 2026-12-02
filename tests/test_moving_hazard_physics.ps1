#requires -Version 7.0
param(
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$OldPathEnd,
    [switch]$CancelWaitRegression
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $outputRoot.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $outputRoot) { throw 'Output must be new' }
[IO.Directory]::CreateDirectory($outputRoot) | Out-Null
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$nativePhysicsTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $NativeRoot 'PhysicsEngine.cs'))).GetRoot()
$lateUpdate = @($nativePhysicsTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'LateUpdate' })
if ($lateUpdate.Count -ne 1) { throw 'Expected one actual PhysicsEngine.LateUpdate' }
$movement = @($lateUpdate[0].DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'l' })
if ($movement.Count -ne 1) { throw 'Expected actual native per-body movement loop' }
$pathEnd = @($movement[0].DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString() -ceq 'speculativeRigidbody2.PathMode' -and
    $_.Statement.ToString().Contains('obj.collisionType = CollisionData.CollisionType.PathEnd;')
})
if ($pathEnd.Count -ne 1) { throw 'Expected one native PathEnd calculation' }
$nativeLoop = $movement[0].ToFullString()
$conditionOffset = $pathEnd[0].Condition.Span.Start - $movement[0].FullSpan.Start
$nativeLoop = $nativeLoop.Remove($conditionOffset, $pathEnd[0].Condition.Span.Length).Insert($conditionOffset, 'FixturePathEndEnabled(speculativeRigidbody2)')
$movementRead = 'IntVector2 impartedPixelsToMove = speculativeRigidbody2.ImpartedPixelsToMove;'
if (-not $nativeLoop.Contains($movementRead)) { throw 'Expected actual per-slice movement pixel read' }
$nativeLoop = $nativeLoop.Replace($movementRead, 'IntVector2 impartedPixelsToMove = EtgMultiplayer.EtgMultiplayerPlugin.TestReadMovementPixels(speculativeRigidbody2);')
$nativePlatformTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $NativeRoot 'MovingPlatform.cs'))).GetRoot()
$platformMethods = foreach ($methodName in @('OnPostRigidbodyMovement', 'OnEnterTrigger', 'OnExitTrigger')) {
    $nativeMethod = @($nativePlatformTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $methodName })
    if ($nativeMethod.Count -ne 1) { throw "Expected one native platform $methodName" }
    $nativeMethod[0].ToFullString()
}
$sortMethod = @($nativePhysicsTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'SortRigidbodies' })
if ($sortMethod.Count -ne 1) { throw 'Expected one native SortRigidbodies' }
$nativeBodyTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $NativeRoot 'SpeculativeRigidbody.cs'))).GetRoot()
$carriedMethods = foreach ($methodName in @('RegisterCarriedRigidbody', 'DeregisterCarriedRigidbody')) {
    $nativeMethod = @($nativeBodyTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $methodName })
    if ($nativeMethod.Count -ne 1) { throw "Expected one native body $methodName" }
    $nativeMethod[0].ToFullString()
}
$productTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMovingHazards.cs'))).GetRoot()
$productMethods = foreach ($methodName in @('ComputeMovingHazardCorrection', 'HandleMovingHazards', 'ShouldCorrectSpinningTrapAngle')) {
    $productMethod = @($productTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $methodName })
    if ($productMethod.Count -ne 1) { throw "Expected one actual product $methodName" }
    $productMethod[0].ToFullString()
}
$nativePathTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $NativeRoot 'PathMover.cs'))).GetRoot()
$pathMethods = foreach ($methodName in @('PathTargetReached', 'UpdatePathIndex', 'PathToNextNode')) {
    $nativeMethod = @($nativePathTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $methodName })
    if ($nativeMethod.Count -ne 1) { throw "Expected one native $methodName" }
    $nativeSource = $nativeMethod[0].ToFullString()
    if ($methodName -ceq 'PathTargetReached') {
        $nativeInvoke = 'Invoke("PathToNextNode", serializedPathNode.delayTime + AdditionalNodeDelay);'
        if (-not $nativeSource.Contains($nativeInvoke)) { throw 'Expected actual native delayed departure invocation' }
        $nativeSource = $nativeSource.Replace($nativeInvoke, 'EtgMultiplayer.EtgMultiplayerPlugin.TestNodeInvoke(this, "PathToNextNode", serializedPathNode.delayTime + AdditionalNodeDelay);')
    } elseif ($methodName -ceq 'PathToNextNode') {
        $nativeSource = $nativeSource.Insert($nativeMethod[0].Body.OpenBraceToken.Span.End - $nativeMethod[0].FullSpan.Start, "`nEtgMultiplayer.EtgMultiplayerPlugin.TestDeparture(this);")
    }
    $nativeSource
}
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MovingHazardPhysicsTests.cs')).Replace('// NATIVE_PHYSICS_MOVEMENT', $nativeLoop).Replace('// NATIVE_PLATFORM_MOVEMENT', ($platformMethods -join "`n")).Replace('// NATIVE_PATH_MOVEMENT', ($pathMethods -join "`n")).Replace('// PRODUCT_CORRECTION', ($productMethods -join "`n")).Replace('// NATIVE_PHYSICS_SORT', $sortMethod[0].ToFullString()).Replace('// NATIVE_PHYSICS_PAUSE', $lateUpdate[0].Body.Statements[0].ToFullString()).Replace('// NATIVE_CARRIED_REGISTRATION', ($carriedMethods -join "`n"))
$productPhysics = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMovingHazardPhysics.cs'))
if ($CancelWaitRegression) {
    $physicsTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($productPhysics).GetRoot()
    $waitBranch = @($physicsTree.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -ceq '(record.Flags & MovingHazardWire.FlagNodeDelay) != 0'
    })
    if ($waitBranch.Count -ne 1) { throw 'Expected one current node wait branch for regression mutation' }
    $productPhysics = $productPhysics.Remove($waitBranch[0].Span.Start, $waitBranch[0].Span.Length).Insert($waitBranch[0].Span.Start, 'mover.CancelInvoke("PathToNextNode");')
}
$productWire = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMovingHazardWire.cs'))
$packetSlice = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPacketSlice.cs'))
$combinedUsings = [Collections.Generic.HashSet[string]]::new()
$combinedMembers = foreach ($source in @($fixture, $productPhysics, $productWire, $packetSlice)) {
    $sourceTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
    foreach ($using in $sourceTree.Usings) { [void]$combinedUsings.Add($using.ToString()) }
    foreach ($member in $sourceTree.Members) { $member.ToFullString() }
}
$state = [ordered]@{ ok = $false; stage = 'compile'; oldPathEnd = [bool]$OldPathEnd; cancelWaitRegression = [bool]$CancelWaitRegression; failures = $null; nativeUnity = $false; physicsMethodSlice = $true; collisionQueries = 'fixture'; nodeAdvance = 'nativeMethodSlice'; platformCells = 'nativeMethodSlice'; nativeIlReplacements = $null; nativeWaitIlReplacements = $null; nativePositionSetter = $null; error = $null }
try {
    Add-Type -TypeDefinition (($combinedUsings -join "`n") + "`n" + ($combinedMembers -join "`n")) -CompilerOptions @('/nowarn:0649,0414')
    $state.stage = 'native-il'
    $gameRoot = Split-Path -Parent (Split-Path -Parent $NativeRoot)
    Add-Type -Path (Join-Path $gameRoot 'BepInEx/core/Mono.Cecil.dll')
    $nativeModule = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $gameRoot 'EtG_Data/Managed/Assembly-CSharp.dll'))
    try {
        $nativeMethod = @((@($nativeModule.Types | Where-Object Name -ceq 'PhysicsEngine'))[0].Methods | Where-Object Name -ceq 'LateUpdate')
        if ($nativeMethod.Count -ne 1) { throw 'Expected one official PhysicsEngine.LateUpdate IL body' }
        $opcodes = @{}
        foreach ($field in [Reflection.Emit.OpCodes].GetFields([Reflection.BindingFlags]'Public,Static')) {
            if ($field.FieldType -eq [Reflection.Emit.OpCode]) { $opcode = $field.GetValue($null); $opcodes[$opcode.Name] = $opcode }
        }
        $nativeInstructions = [Collections.Generic.List[HarmonyLib.CodeInstruction]]::new()
        foreach ($instruction in $nativeMethod[0].Body.Instructions) {
            $operand = $instruction.Operand
            if ($operand -is [Mono.Cecil.FieldReference] -and $operand.DeclaringType.FullName -ceq 'SpeculativeRigidbody') {
                $mappedField = [SpeculativeRigidbody].GetField($operand.Name, [Reflection.BindingFlags]'Public,NonPublic,Instance,Static')
                if ($null -ne $mappedField) { $operand = $mappedField }
            } elseif ($operand -is [Mono.Cecil.FieldReference] -and $operand.DeclaringType.FullName -ceq 'IntVector2') {
                $mappedField = [IntVector2].GetField($operand.Name, [Reflection.BindingFlags]'Public,NonPublic,Instance,Static')
                if ($null -ne $mappedField) { $operand = $mappedField }
            } elseif ($operand -is [Mono.Cecil.MethodReference] -and $operand.DeclaringType.FullName -ceq 'SpeculativeRigidbody' -and $operand.Name -ceq 'get_ImpartedPixelsToMove') {
                $operand = [SpeculativeRigidbody].GetProperty('ImpartedPixelsToMove').GetGetMethod()
            }
            $mapped = [HarmonyLib.CodeInstruction]::new($opcodes[$instruction.OpCode.Name], $operand)
            $mapped.labels.Add($nativeInstructions.Count)
            $mapped.blocks.Add($nativeInstructions.Count)
            $nativeInstructions.Add($mapped)
        }
        $patched = [EtgMultiplayer.EtgMultiplayerPlugin]::PatchInstructions($nativeInstructions.ToArray())
        if ($patched.Count -ne $nativeInstructions.Count) { throw 'Transpiler unexpectedly changes instruction count' }
        $replacements = 0
        $pathEndReplacements = 0
        $movementReadReplacements = 0
        for ($instructionIndex = 0; $instructionIndex -lt $patched.Count; $instructionIndex++) {
            $before = $nativeInstructions[$instructionIndex]
            $after = $patched[$instructionIndex]
            if ($before.opcode -ne $after.opcode -or -not [object]::Equals($before.operand, $after.operand)) {
                if ($before.opcode -eq [Reflection.Emit.OpCodes]::Ldfld -and $before.operand.Name -ceq 'PathMode' -and
                    $after.opcode -eq [Reflection.Emit.OpCodes]::Call -and $after.operand.Name -ceq 'MovingHazardPathEndEnabled') { $pathEndReplacements++ }
                elseif ($before.opcode -eq [Reflection.Emit.OpCodes]::Callvirt -and $before.operand.Name -ceq 'get_ImpartedPixelsToMove' -and
                    $after.opcode -eq [Reflection.Emit.OpCodes]::Call -and $after.operand.Name -ceq 'MovingHazardReadMovementPixels') { $movementReadReplacements++ }
                else { throw "Unexpected official IL replacement $instructionIndex" }
                $replacements++
            }
            if ($after.labels.Count -ne 1 -or $after.labels[0] -ne $instructionIndex -or $after.blocks.Count -ne 1 -or $after.blocks[0] -ne $instructionIndex) { throw "Lost IL labels/blocks $instructionIndex" }
        }
        if ($replacements -ne 2 -or $pathEndReplacements -ne 1 -or $movementReadReplacements -ne 1) { throw "Expected one PathEnd and one per-slice movement read replacement, got $replacements" }
        $state.nativeIlReplacements = $replacements
        $waitMethod = @((@($nativeModule.Types | Where-Object Name -ceq 'PathMover'))[0].Methods | Where-Object Name -ceq 'PathTargetReached')
        if ($waitMethod.Count -ne 1) { throw 'Expected one official PathMover.PathTargetReached' }
        $waitInstructions = [Collections.Generic.List[HarmonyLib.CodeInstruction]]::new()
        foreach ($instruction in $waitMethod[0].Body.Instructions) {
            $operand = $instruction.Operand
            if ($operand -is [Mono.Cecil.MethodReference] -and $operand.DeclaringType.FullName -ceq 'UnityEngine.MonoBehaviour' -and $operand.Name -ceq 'Invoke') {
                $operand = [UnityEngine.MonoBehaviour].GetMethod('Invoke', [type[]]@([string], [single]))
            }
            $mapped = [HarmonyLib.CodeInstruction]::new($opcodes[$instruction.OpCode.Name], $operand)
            $mapped.labels.Add($waitInstructions.Count)
            $mapped.blocks.Add($waitInstructions.Count)
            $waitInstructions.Add($mapped)
        }
        $patchedWait = [EtgMultiplayer.EtgMultiplayerPlugin]::PatchWaitInstructions($waitInstructions.ToArray())
        if ($patchedWait.Count -ne $waitInstructions.Count) { throw 'Wait capture changes native instruction count' }
        $waitReplacements = 0
        for ($instructionIndex = 0; $instructionIndex -lt $patchedWait.Count; $instructionIndex++) {
            $before = $waitInstructions[$instructionIndex]
            $after = $patchedWait[$instructionIndex]
            if ($before.opcode -ne $after.opcode -or -not [object]::Equals($before.operand, $after.operand)) {
                if ($before.operand.Name -cne 'Invoke' -or $after.opcode -ne [Reflection.Emit.OpCodes]::Call -or $after.operand.Name -cne 'MovingHazardNodeInvoke') { throw 'Unexpected native wait capture replacement' }
                $waitReplacements++
            }
            if ($after.labels.Count -ne 1 -or $after.labels[0] -ne $instructionIndex -or $after.blocks.Count -ne 1 -or $after.blocks[0] -ne $instructionIndex) { throw 'Wait capture lost branch labels or blocks' }
        }
        if ($waitReplacements -ne 1) { throw "Expected one official native Invoke capture, got $waitReplacements" }
        $state.nativeWaitIlReplacements = $waitReplacements
        $positionSetter = @((@($nativeModule.Types | Where-Object Name -ceq 'SpeculativeRigidbody'))[0].Methods | Where-Object Name -ceq 'set_Position')
        if ($positionSetter.Count -ne 1) { throw 'Expected one official SpeculativeRigidbody.Position setter' }
        $setterCalls = @($positionSetter[0].Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] } | ForEach-Object { $_.Operand.DeclaringType.FullName + '::' + $_.Operand.Name })
        if ($setterCalls -cnotcontains 'SpeculativeRigidbody::UpdateColliderPositions' -or $setterCalls -cnotcontains 'PhysicsEngine::UpdatePosition') { throw 'Official Position setter does not update colliders and broadphase' }
        $state.nativePositionSetter = $setterCalls
    } finally { $nativeModule.Dispose() }
    $state.stage = 'execute'
    $captured = [IO.StringWriter]::new()
    $originalConsole = [Console]::Out
    try {
        [Console]::SetOut($captured)
        $state.failures = [EtgMultiplayer.EtgMultiplayerPlugin]::Run([bool]$OldPathEnd)
    } finally { [Console]::SetOut($originalConsole) }
    [IO.File]::WriteAllText((Join-Path $outputRoot 'stdout.txt'), $captured.ToString())
    Write-Output $captured.ToString().TrimEnd()
    $state.ok = $state.failures -eq 0
    $state.stage = 'complete'
} catch { $state.error = $_.Exception.Message; throw } finally {
    [IO.File]::WriteAllText((Join-Path $outputRoot 'result.json'), ($state | ConvertTo-Json -Depth 6))
}
if (-not $state.ok) { exit 1 }
