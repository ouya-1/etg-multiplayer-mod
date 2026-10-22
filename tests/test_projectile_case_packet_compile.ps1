#requires -Version 7.0
# g167 compile gate: the packet observer must compile as part of the real native
# probe, against the accepted deployed product DLL as a separate reference (default
# BepInEx/plugins/EtgMultiplayerMod.dll; productSha256 recorded).
#
# Why this gate exists
#   g165 passed an offline fixture that compiled copied product source into the
#   same assembly and injected an extra `using`.  That could not see two real
#   defects: tests/RealPlayProjectilePacketObservation.cs referenced the internal
#   ProjectileReflectionTransportWire type (which the real probe cannot see in a
#   separate assembly) and relied on the caller for UnityEngine.  This gate reads
#   the actual source list and the actual managed-reference set out of
#   tests/run_real_play_probe.ps1 by syntax tree, adds the accepted candidate DLL
#   as a real reference, and compiles the whole set in memory with C#5.  It copies
#   no product source into the probe and injects no using.
#
# What is checked
#   * the real probe source list is found and still contains the observer file;
#   * the real managed-reference set is unchanged in shape (16 game DLLs, pinned by
#     name) plus the two BepInEx/Harmony references and the product, 19 in total;
#   * other-source compile errors are a hard failure (FAIL_OTHER_SOURCE_COMPILE);
#     observer errors keep their own attribution (FAIL_OBSERVER_COMPILE); a missing
#     or mismatched product DLL is a GATE_ERROR;
#   * the compile succeeds with C#5 against the separate candidate DLL;
#   * the observer declares no reference to a product type that is not public in the
#     candidate, read from the candidate's own metadata;
#   * the observer's C1 wrapper constants agree with the candidate's real wire
#     numbers (magic, message byte, revision/header size, delivery header layout);
#   * every input's SHA256 is re-read after compilation, so a compile that raced a
#     concurrent edit is reported as sourceStable=false and never as a pass.
#
# No Unity, no game process, no Harmony execution, no native execution.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$ProductPath,
    [string]$ExpectedProductSha256,
    [switch]$SelfTest,
    [switch]$InjectOtherSourceError,
    [switch]$InjectManagedReferenceDrift
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$game = Split-Path $project -Parent
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = (Join-Path $project 'build') + [IO.Path]::DirectorySeparatorChar
if (-not $Out.StartsWith($buildRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output must be a fresh build child.'
}
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
for ($item = [IO.DirectoryInfo]::new($Out); $null -ne $item; $item = $item.Parent) {
    if ($item.Exists -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Reparse output ancestor.'
    }
}
$null = New-Item -ItemType Directory -Path $Out

# Product binding (plan A): the compile reference is the currently deployed product
# DLL by default; every run records its SHA256, and an optional expected hash pins
# the exact artefact.  A missing or mismatched product is a GATE_ERROR, never a pass.
$result = [ordered]@{
    status = 'NOT_RUN'; gate = 'probe-compile-boundary'
    product = $null; productSha256 = $null; productExpectedSha256 = $null
    languageVersion = 'CSharp5'
    boundary = 'Compile only: the real native probe sources against the separate product DLL and game metadata; no Unity, no Harmony execution, no native csc equivalence, no performance claim.'
    copiedProductSourceIntoProbe = $false; injectedUsing = $false
    sourceCount = 0; referenceCount = 0; sourceStable = $false
    expectedManagedReferenceCount = 16; managedReferenceCount = 0
    injectedOtherSourceError = $false; injectedManagedReferenceDrift = $false
}

# The managed-reference set is pinned by name: a runner that adds, drops, renames or
# duplicates a game DLL reference must turn this gate red, not silently change it.
function Assert-ManagedReferenceSet([string[]]$Names) {
    $expected = @(
        'mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
        'Assembly-CSharp-firstpass.dll','PlayMaker.dll','UnityEngine.dll',
        'UnityEngine.CoreModule.dll','UnityEngine.PhysicsModule.dll',
        'UnityEngine.Physics2DModule.dll','UnityEngine.AnimationModule.dll',
        'UnityEngine.ScreenCaptureModule.dll','UnityEngine.JSONSerializeModule.dll',
        'UnityEngine.ParticleSystemModule.dll','UnityEngine.IMGUIModule.dll',
        'UnityEngine.TextRenderingModule.dll')
    $actual = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($name in @($Names)) {
        if (-not $actual.Add($name)) { throw 'Native managed-reference set changed.' }
    }
    $expectedSet = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($name in $expected) { $null = $expectedSet.Add($name) }
    if ($actual.Count -ne 16 -or -not $actual.SetEquals($expectedSet)) {
        throw 'Native managed-reference set changed.'
    }
}

# Observer errors keep their own attribution, but a failed compile caused by any
# other probe source is a hard failure: exit 0 with other-source errors proves nothing.
function Get-CompileClassification([object[]]$Diagnostics, [bool]$EmitSuccess) {
    $observerErrors = @($Diagnostics | Where-Object {
        $_.severity -eq 'Error' -and [IO.Path]::GetFileName($_.path) -ceq 'RealPlayProjectilePacketObservation.cs' })
    $otherErrors = @($Diagnostics | Where-Object {
        $_.severity -eq 'Error' -and [IO.Path]::GetFileName($_.path) -cne 'RealPlayProjectilePacketObservation.cs' })
    $status = if ($EmitSuccess) { 'PASS_COMPILE_ONLY' }
        elseif ($observerErrors.Count -ne 0) { 'FAIL_OBSERVER_COMPILE' }
        else { 'FAIL_OTHER_SOURCE_COMPILE' }
    [pscustomobject]@{ observerErrors = $observerErrors; otherErrors = $otherErrors; status = $status }
}

$stream = $null
try {
    if ($ExpectedProductSha256 -and $ExpectedProductSha256 -notmatch '^[0-9A-Fa-f]{64}$') {
        throw "ExpectedProductSha256 must be 64 hex characters, found '$ExpectedProductSha256'."
    }
    if (-not $ProductPath) { $ProductPath = Join-Path $game 'BepInEx/plugins/EtgMultiplayerMod.dll' }
    if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) {
        throw "The product DLL is missing: $ProductPath"
    }
    $ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
    $productHash = (Get-FileHash -LiteralPath $ProductPath).Hash
    $result.product = $ProductPath
    $result.productSha256 = $productHash
    if ($ExpectedProductSha256) {
        $result.productExpectedSha256 = $ExpectedProductSha256.ToUpperInvariant()
        if ($productHash -cne $result.productExpectedSha256) {
            throw "The product DLL is not the expected product, found $productHash."
        }
    }
    $parsers = @(foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        $path = Join-Path $PSHOME $name
        Add-Type -Path $path
        $path
    })
    $runner = Join-Path $project 'tests/run_real_play_probe.ps1'
    $tokens = $null; $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$errors)
    if ($errors.Count -ne 0) { throw 'Native runner has parse errors.' }
    # The one native probe compiler invocation: identified by its -out:$fixture name,
    # exactly as the main review's checker does, so this gate follows the real command.
    $commands = @($ast.FindAll({
        param($node)
        if ($node -isnot [Management.Automation.Language.CommandAst]) { return $false }
        return @($node.CommandElements | Where-Object {
            $_ -is [Management.Automation.Language.ExpandableStringExpressionAst] -and
            $_.Value -ceq '-out:$fixture'
        }).Count -eq 1
    }, $true))
    if ($commands.Count -ne 1) { throw 'Expected exactly one native probe compiler command.' }
    $sourceNames = @($commands[0].FindAll({
        param($node)
        $node -is [Management.Automation.Language.StringConstantExpressionAst] -and
        $node.Value.EndsWith('.cs', [StringComparison]::Ordinal)
    }, $true) | ForEach-Object { $_.Value })
    if ($sourceNames.Count -lt 30 -or
        $sourceNames -notcontains 'RealPlayProjectilePacketObservation.cs') {
        throw 'The real native probe source list was not found, or the observer is not in it.'
    }
    $refsAssignments = @($ast.FindAll({
        param($node)
        $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left -is [Management.Automation.Language.VariableExpressionAst] -and
        $node.Left.VariablePath.UserPath -ceq 'refs' -and
        $node.Operator.ToString() -ceq 'Equals'
    }, $true))
    if ($refsAssignments.Count -ne 1) { throw 'Expected one managed-reference initializer.' }
    $referenceNames = @($refsAssignments[0].FindAll({
        param($node)
        $node -is [Management.Automation.Language.StringConstantExpressionAst] -and
        $node.Value.EndsWith('.dll', [StringComparison]::Ordinal)
    }, $true) | ForEach-Object { $_.Value })
    if ($InjectManagedReferenceDrift) {
        $result.injectedManagedReferenceDrift = $true
        $referenceNames = @($referenceNames) + @('UnityEngine.UIModule.dll')
    }
    Assert-ManagedReferenceSet $referenceNames
    $result.managedReferenceCount = @($referenceNames).Count

    $paths = @(foreach ($name in $sourceNames) { Join-Path $project "tests/$name" })
    $guard = Join-Path $project 'tests/TestDesktopGuard.cs'
    $referencePaths = @(foreach ($name in $referenceNames) { Join-Path $game "EtG_Data/Managed/$name" })
    $referencePaths += @(
        (Join-Path $game 'BepInEx/core/BepInEx.dll'),
        (Join-Path $game 'BepInEx/core/0Harmony.dll'),
        $ProductPath
    )
    if ($referencePaths.Count -ne 19) { throw 'Native managed-reference total changed.' }
    foreach ($path in @($paths) + @($guard) + @($referencePaths)) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Probe compile input is missing: $path" }
    }

    # The candidate's own metadata is the authority for which product types the probe
    # may name.  Only the observer file is audited: the other probe sources are not
    # part of this task.
    $observerPath = Join-Path $project 'tests/RealPlayProjectilePacketObservation.cs'
    $observerText = [IO.File]::ReadAllText($observerPath)
    $observerOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $observerTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        $observerText, $observerOptions, $observerPath, [Text.Encoding]::UTF8)
    $observerRoot = $observerTree.GetRoot()
    $referencedProductTypes = @($observerRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -or
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.GenericNameSyntax]
    } | ForEach-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.GenericNameSyntax]) { $_.Identifier.ValueText }
        else { $_.Identifier.ValueText }
    } | Sort-Object -Unique)
    $productTypeNames = @('ProjectileReflectionTransportWire', 'ProjectileReflectionDeliveryWire',
        'ProjectileReflectionMessageCodec', 'ProjectileReflectionMessage', 'ProjectileReflectionMessageKind',
        'EtgMultiplayerPlugin', 'WireProtocol', 'EnvelopeCodec', 'WireEnvelope', 'PeerHandle')
    Add-Type -AssemblyName System.Reflection.Metadata -ErrorAction SilentlyContinue
    $productStream = [IO.File]::OpenRead($ProductPath)
    $productTypes = [ordered]@{}
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($productStream)
        $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        foreach ($handle in $md.TypeDefinitions) {
            $td = $md.GetTypeDefinition($handle)
            $name = $md.GetString($td.Name)
            if ($productTypeNames -notcontains $name) { continue }
            $visibility = $td.Attributes -band [System.Reflection.TypeAttributes]::VisibilityMask
            $productTypes["EtgMultiplayer.$name"] = ($visibility -eq [System.Reflection.TypeAttributes]::Public)
        }
    } finally { $productStream.Dispose() }
    $namedInternalTypes = @(foreach ($name in $productTypeNames) {
        if ($referencedProductTypes -notcontains $name) { continue }
        if ($productTypes.Contains("EtgMultiplayer.$name") -and -not $productTypes["EtgMultiplayer.$name"]) { $name }
    })
    $result.productTypeVisibility = $productTypes
    $result.observerNamesProductTypes = @($productTypeNames | Where-Object { $referencedProductTypes -contains $_ })
    $result.observerNamesInternalProductTypes = $namedInternalTypes
    if ($namedInternalTypes.Count -ne 0) {
        throw "The observer names product types that are not public in the candidate: $($namedInternalTypes -join ', ')"
    }

    # The observer's C1 layout constants must agree with the candidate's real wire
    # numbers.  The observer's own values are read from its syntax tree (honest about
    # which literal the compiled file carries) and the candidate's values are read
    # from its metadata, so a drift on either side is a hard failure.
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($path in $paths) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText($path), $options, $path, [Text.Encoding]::UTF8))
    }
    $guardText = [IO.File]::ReadAllText($guard)
    $guardEnd = $guardText.IndexOf('public sealed partial class FourPlayerScenario', [StringComparison]::Ordinal)
    if ($guardEnd -lt 0) { throw 'Native guard extraction marker missing.' }
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        $guardText.Substring(0, $guardEnd), $options, $guard, [Text.Encoding]::UTF8))
    if ($InjectOtherSourceError) {
        $result.injectedOtherSourceError = $true
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            'namespace PacketCompileGateSelfTest { internal static class InjectedOtherSource { static void Run() { int value = "x"; } } }',
            $options, (Join-Path $Out 'injected-other-source.cs'), [Text.Encoding]::UTF8))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($path in $referencePaths) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
    }
    $compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
        'RealPlayProbe', $trees.ToArray(), $references.ToArray(), $compileOptions)
    $observerCompiledTree = @($trees | Where-Object { $_.FilePath -ceq $observerPath })[0]
    $compilationModel = $compilation.GetSemanticModel($observerCompiledTree)
    $observerRoot = $observerCompiledTree.GetRoot()
    $csharpExtensions = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]
    $observerConstants = [ordered]@{}
    foreach ($declaration in $observerRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'RealPlayProbe'
    }) {
        foreach ($variable in $declaration.Declaration.Variables) {
            if ($null -eq $variable.Initializer) { continue }
            # Integer constant expressions are folded through the real compilation,
            # so a named constant (PacketC1Message) resolves to the same value the
            # compiled probe will carry, and a folded literal (8 + 126) is compared
            # as a number rather than as text.  A constant whose value needs another
            # type the compilation cannot resolve stays absent, and the explicit
            # per-key check below then fails loudly instead of comparing against 0.
            $folded = $csharpExtensions::GetConstantValue($compilationModel, $variable.Initializer.Value)
            if ($folded.HasValue -and $null -ne $folded.Value) {
                $observerConstants[$variable.Identifier.ValueText] = $folded.Value
            }
        }
    }
    $constantChecks = [ordered]@{}
    $missingObserverConstants = @(foreach ($required in @('PacketC1Message', 'PacketC1HeaderSize',
        'PacketC1HelloSize', 'PacketC1OfferSize', 'PacketC1Delivery', 'PacketDeliveryHeaderSize',
        'PacketObservationDefaultCapacity', 'PacketObservationMinCapacity', 'PacketObservationMaxCapacity')) {
        if (-not $observerConstants.Contains($required)) { $required }
    })
    if ($missingObserverConstants.Count -ne 0) {
        throw "The observer's constants could not be folded from the real compilation: $($missingObserverConstants -join ', ')"
    }
    $productAssembly = $null
    $resolverRoot = Join-Path $game 'EtG_Data/Managed'
    $coreRoot = Join-Path $game 'BepInEx/core'
    $onResolve = [ResolveEventHandler]{
        param($sender, $eventArgs)
        $simple = [System.Reflection.AssemblyName]::new($eventArgs.Name).Name + '.dll'
        foreach ($root in @($resolverRoot, $coreRoot, (Split-Path $ProductPath -Parent))) {
            $candidate = Join-Path $root $simple
            if (Test-Path -LiteralPath $candidate -PathType Leaf) {
                return [System.Reflection.Assembly]::LoadFrom($candidate)
            }
        }
        return $null
    }
    [AppDomain]::CurrentDomain.add_AssemblyResolve($onResolve)
    try {
        $productAssembly = [System.Reflection.Assembly]::LoadFrom($ProductPath)
        $transportWire = $productAssembly.GetType('EtgMultiplayer.ProjectileReflectionTransportWire')
        $deliveryWire = $productAssembly.GetType('EtgMultiplayer.ProjectileReflectionDeliveryWire')
        if ($null -eq $transportWire -or $null -eq $deliveryWire) {
            throw 'The candidate lost the wire types this gate binds to.'
        }
        $flags = [System.Reflection.BindingFlags]'NonPublic,Public,Static'
        function Get-CandidateConstant($type, $name) { return $type.GetField($name, $flags).GetValue($null) }
        $candidateDeliveryHeaderSize = ([int](Get-CandidateConstant $deliveryWire 'WorldHeaderSize')) +
            ([int](Get-CandidateConstant $deliveryWire 'HeaderSize'))
        $constantChecks.message = [ordered]@{
            observer = [int]$observerConstants['PacketC1Message']
            candidate = [int](Get-CandidateConstant $transportWire 'Message') }
        $constantChecks.headerSize = [ordered]@{
            observer = [int]$observerConstants['PacketC1HeaderSize']
            candidate = [int](Get-CandidateConstant $transportWire 'HeaderSize') }
        $constantChecks.helloSize = [ordered]@{
            observer = [int]$observerConstants['PacketC1HelloSize']
            candidate = [int](Get-CandidateConstant $transportWire 'HelloSize') }
        $constantChecks.offerSize = [ordered]@{
            observer = [int]$observerConstants['PacketC1OfferSize']
            candidate = [int](Get-CandidateConstant $transportWire 'OfferSize') }
        $constantChecks.deliveryKind = [ordered]@{
            observer = [int]$observerConstants['PacketC1Delivery']
            candidate = [int](Get-CandidateConstant $transportWire 'Delivery') }
        $constantChecks.deliveryHeaderSize = [ordered]@{
            observer = [int]$observerConstants['PacketDeliveryHeaderSize']
            candidate = $candidateDeliveryHeaderSize }
        $constantChecks.capacityDefault = [ordered]@{
            observer = [int]$observerConstants['PacketObservationDefaultCapacity']; expected = 8192 }
        $constantChecks.capacityMin = [ordered]@{
            observer = [int]$observerConstants['PacketObservationMinCapacity']; expected = 16 }
        $constantChecks.capacityMax = [ordered]@{
            observer = [int]$observerConstants['PacketObservationMaxCapacity']; expected = 65536 }
        $capacityArgumentFields = @($observerRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'RealPlayProbe' -and
            $_.Declaration.Variables.Identifier.ValueText -contains 'PacketObservationCapacityArgument'
        })
        if ($capacityArgumentFields.Count -ne 1) {
            throw 'The observer lost its capacity argument constant.'
        }
        $capacityArgumentLiteral = $capacityArgumentFields[0].Declaration.Variables[0].Initializer.Value -as
            [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax]
        if ($null -eq $capacityArgumentLiteral) {
            throw 'The capacity argument constant is not a literal.'
        }
        $result.capacityArgument = [string]$capacityArgumentLiteral.Token.Value
        if ($result.capacityArgument -cne '-etgm-packet-observation-capacity') {
            throw "The capacity argument is not the fixed g166 name: $($result.capacityArgument)"
        }
        $mismatched = @()
        foreach ($key in @('message', 'headerSize', 'helloSize', 'offerSize', 'deliveryKind', 'deliveryHeaderSize')) {
            if ($constantChecks[$key].observer -ne $constantChecks[$key].candidate) { $mismatched += $key }
        }
        foreach ($key in @('capacityDefault', 'capacityMin', 'capacityMax')) {
            if ($constantChecks[$key].observer -ne $constantChecks[$key].expected) { $mismatched += $key }
        }
        if ($mismatched.Count -ne 0) {
            throw "The observer's constants disagree with the candidate or the fixed interface: $($mismatched -join ', ')"
        }
    } finally {
        [AppDomain]::CurrentDomain.remove_AssemblyResolve($onResolve)
    }

    $allInputs = @($runner, $guard, $PSCommandPath, $observerPath, $ProductPath) + $paths + $referencePaths + $parsers
    $result.inputs = @(foreach ($path in $allInputs) {
        [ordered]@{ path = $path; bytes = (Get-Item -LiteralPath $path).Length
            sha256 = (Get-FileHash -LiteralPath $path).Hash }
    })

    $stream = [IO.MemoryStream]::new()
    $emit = $compilation.Emit($stream)
    $result.compilerSuccess = $emit.Success
    $result.diagnostics = @($emit.Diagnostics | ForEach-Object {
        $location = $_.Location.GetLineSpan()
        [ordered]@{
            id = $_.Id; severity = $_.Severity.ToString(); message = $_.GetMessage()
            path = $location.Path; line = $location.StartLinePosition.Line + 1
            column = $location.StartLinePosition.Character + 1
        }
    })
    # Observer errors keep their own attribution, but a compile that fails for any
    # other reason is a hard failure: a gate that exits 0 while another probe source
    # does not compile proves nothing.
    $classification = Get-CompileClassification $result.diagnostics ([bool]$emit.Success)
    $result.observerErrors = @($classification.observerErrors)
    $result.observerErrorCount = @($classification.observerErrors).Count
    $result.otherSourceErrorCount = @($classification.otherErrors).Count
    $result.otherSourceErrors = @($classification.otherErrors)
    $result.sourceStable = @($result.inputs | Where-Object {
        (Get-FileHash -LiteralPath $_.path).Hash -cne $_.sha256
    }).Count -eq 0
    $result.sourceCount = $trees.Count
    $result.referenceCount = $references.Count
    $result.sourceNames = $sourceNames
    $result.emittedMemoryBytes = $stream.Length
    $result.constantChecks = $constantChecks
    $result.status = if (-not $result.sourceStable) { 'INPUT_CHANGED' } else { $classification.status }

    if ($SelfTest) {
        $cleanCaught = ($result.status -ceq 'PASS_COMPILE_ONLY') -and $emit.Success -and
            (@($result.observerErrors).Count -eq 0)
        $controlTrees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
        foreach ($tree in $trees) { $controlTrees.Add($tree) }
        $controlTrees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            'namespace PacketCompileGateSelfTest { internal static class SelftestOtherSourceControl { static int Broken() { int value = "x"; return value; } } }',
            $options, (Join-Path $Out 'selftest-other-source.cs'), [Text.Encoding]::UTF8))
        $controlStream = [IO.MemoryStream]::new()
        try {
            $controlCompilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
                'RealPlayProbeSelfTestOtherSource', $controlTrees.ToArray(), $references.ToArray(), $compileOptions)
            $controlEmit = $controlCompilation.Emit($controlStream)
            $controlDiagnostics = @($controlEmit.Diagnostics | ForEach-Object {
                $location = $_.Location.GetLineSpan()
                [ordered]@{
                    id = $_.Id; severity = $_.Severity.ToString(); message = $_.GetMessage()
                    path = $location.Path; line = $location.StartLinePosition.Line + 1
                    column = $location.StartLinePosition.Character + 1
                }
            })
            $controlClassification = Get-CompileClassification $controlDiagnostics ([bool]$controlEmit.Success)
            $otherSourceCaught = ($controlClassification.status -ceq 'FAIL_OTHER_SOURCE_COMPILE') -and
                (@($controlClassification.observerErrors).Count -eq 0) -and
                (@($controlClassification.otherErrors).Count -ge 1)
        } finally { $controlStream.Dispose() }
        $refsDriftCaught = $false
        try { Assert-ManagedReferenceSet (@($referenceNames) + @('UnityEngine.UIModule.dll')) }
        catch { $refsDriftCaught = ($_.Exception.Message -ceq 'Native managed-reference set changed.') }
        $result.selfTest = [ordered]@{
            passed = [bool]($cleanCaught -and $otherSourceCaught -and $refsDriftCaught)
            cleanCaught = [bool]$cleanCaught
            otherSourceCaught = [bool]$otherSourceCaught
            refsDriftCaught = [bool]$refsDriftCaught
            controlStatus = $controlClassification.status
            controlOtherSourceErrorCount = @($controlClassification.otherErrors).Count
            controlObserverErrorCount = @($controlClassification.observerErrors).Count
            filesystemMutations = 0
        }
        if (-not $result.selfTest.passed) { $result.status = 'SELFTEST_FAIL' }
        Write-Output ("PROBE_COMPILE_SELFTEST clean caught=" + $cleanCaught)
        Write-Output ("PROBE_COMPILE_SELFTEST other-source caught=" + $otherSourceCaught + " status=" + $controlClassification.status)
        Write-Output ("PROBE_COMPILE_SELFTEST refs-drift caught=" + $refsDriftCaught)
        Write-Output "PROBE_COMPILE_SELFTEST_STORAGE filesystemMutations=0"
    }
} catch {
    $result.status = 'GATE_ERROR'
    $result.error = $_.Exception.ToString()
} finally {
    if ($null -ne $stream) { $stream.Dispose() }
    $result.finishedUtc = [DateTime]::UtcNow.ToString('O')
    $result | ConvertTo-Json -Depth 12 |
        Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
[pscustomobject]$result | Select-Object status, compilerSuccess, sourceStable, sourceCount,
    referenceCount, managedReferenceCount, expectedManagedReferenceCount, product, productSha256,
    productExpectedSha256, emittedMemoryBytes, observerErrorCount, otherSourceErrorCount,
    observerNamesInternalProductTypes, constantChecks, selfTest, observerErrors, error | ConvertTo-Json -Depth 8
if ($result.status -cne 'PASS_COMPILE_ONLY') { exit 1 }
