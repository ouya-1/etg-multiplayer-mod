<#
.SYNOPSIS
  Builds the offline route adapter for the authored-audio wire path.

.DESCRIPTION
  The route SUT is the real product source, not the plugin assembly: this library extracts the
  verbatim spans of the route members (audio codec, transport policy, world payload routing and
  the packet dispatcher) out of the frozen sources, resolves every const the spans reference from
  its own real declaration, and turns every remaining dependency into an explicit throwing stub.
  Nothing here compiles, loads the plugin assembly or executes a Unity/Wwise body: it is pure text.

  Generated layout (see the manifest for source path/span/SHA and generated offsets):
    namespace EtgMultiplayer { <verbatim spans inside their real containing types> <consts> <stubs> }

  Dot-source this file for the functions; run it with -SelfCheck for the zero-file check.
#>
param(
    [string]$SourceRoot = '',
    [string]$ParserRoot = '',
    [string]$OutDirectory = '',
    [switch]$SelfCheck,
    [switch]$SemanticCheck,
    [switch]$Detail,
    [switch]$Quiet
)

$script:RouteAdapterTargets = @(
    [ordered]@{ file = 'src\EtgMultiplayerAuthoredAudioDelivery.cs'; type = 'AuthoredAudioDeliveryWire'; members = @(
        [ordered]@{ name = 'Encode'; params = 2 }, [ordered]@{ name = 'TryRead'; params = 3 }, [ordered]@{ name = 'Validate'; params = 2 },
        [ordered]@{ name = 'ValidEvent'; params = 1 }, [ordered]@{ name = 'IsDelivery'; params = 1 }, [ordered]@{ name = 'Finite'; params = 1 },
        [ordered]@{ name = 'Equal'; params = 2 }) },
    [ordered]@{ file = 'src\EtgMultiplayerTransportPolicy.cs'; type = 'EtgMultiplayerTransportPolicy'; members = @(
        [ordered]@{ name = 'TryGet'; params = 2 }, [ordered]@{ name = 'IsLossTolerant'; params = 1 },
        [ordered]@{ name = 'LaneOf'; params = 1 }, [ordered]@{ name = 'LiveChannelFor'; params = 1 }) },
    [ordered]@{ file = 'src\EtgMultiplayerWorld.cs'; type = 'EtgMultiplayerPlugin'; members = @(
        [ordered]@{ name = 'IsWorldPayload'; params = 1 }, [ordered]@{ name = 'IsCompleteWorldEnvelope'; params = 1 }) },
    [ordered]@{ file = 'src\EtgMultiplayerMod.cs'; type = 'EtgMultiplayerPlugin'; members = @(
        [ordered]@{ name = 'IsCompletePacket'; params = 1 }) }
)

# Types that live outside this adapter on purpose. Their members are emitted as explicit throws so
# that touching a native or unrelated-family dependency fails loudly instead of silently returning
# a boolean stand-in.
$script:RouteAdapterNativeTypes = @(
    'UnityEngine', 'GameObject', 'Object', 'Transform', 'Vector3', 'Quaternion', 'Color', 'Color32',
    'AkSoundEngine', 'AkGameObj', 'AKRESULT', 'AudioSource', 'Time', 'Debug', 'Mathf', 'Application'
)

function Initialize-RouteAdapterRoslyn {
    param([string]$RepoRoot)
    if ($script:RouteAdapterRoslynReady) { return }
    $roslyn = Join-Path $RepoRoot 'tools\sync_audit\bin\Debug\net8.0'
    foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        $path = Join-Path $roslyn "$name.dll"
        if (!(Test-Path -LiteralPath $path)) { throw "roslyn assembly missing: $path" }
        Add-Type -Path $path
    }
    $script:RouteAdapterRoslynReady = $true
}

# Member selection uses the real Roslyn AST: the member must be declared inside the requested
# containing type and match the requested parameter count, and more than one match is rejected as
# ambiguous. No brace counting, no Trim-normalised comparison: spans are sliced byte-exactly out of
# the original file text with the node's own Start/Length.
function Get-RouteAdapterMemberSpan {
    param([string]$Text, [string]$ContainingType, [string]$Member, [int]$ParameterCount, [string]$RepoRoot)
    Initialize-RouteAdapterRoslyn -RepoRoot $RepoRoot
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $root = $tree.GetRoot()
    $matches = New-Object System.Collections.ArrayList
    foreach ($node in $root.DescendantNodes()) {
        if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { continue }
        if ($node.Identifier.Text -cne $Member) { continue }
        if ($node.ParameterList.Parameters.Count -ne $ParameterCount) { continue }
        $typeName = $null
        $parent = $node.Parent
        while ($null -ne $parent) {
            if ($parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) { $typeName = $parent.Identifier.Text; break }
            $parent = $parent.Parent
        }
        if ($typeName -cne $ContainingType) { continue }
        [void]$matches.Add($node)
    }
    if ($matches.Count -ne 1) {
        throw "route member selection failed: $ContainingType::$Member/$ParameterCount matched $($matches.Count) (must be exactly 1)"
    }
    $method = $matches[0]
    # FullSpan, not Span: the builder appends this text verbatim, so the recorded offsets, the emitted
    # slice and the parent's ToFullString contract must all come from the same node extent.
    $nodeSpan = $method.FullSpan
    $start = [int]$nodeSpan.Start
    $length = [int]$nodeSpan.Length
    $slice = $Text.Substring($start, $length)
    $lineSpan = $method.GetLocation().GetLineSpan()
    $signature = $method.Identifier.Text + $method.ParameterList.ToString()
    return [ordered]@{
        member = $Member; containingType = $ContainingType
        signature = $signature; parameterCount = $ParameterCount
        firstLine = [int]$lineSpan.StartLinePosition.Line + 1; lastLine = [int]$lineSpan.EndLinePosition.Line + 1
        lines = [int]$lineSpan.EndLinePosition.Line - [int]$lineSpan.StartLinePosition.Line + 1
        startOffset = $start; length = $length; text = $slice
    }
}

function Get-RouteAdapterConsts {
    param([string]$Text)
    $found = [ordered]@{}
    foreach ($line in ($Text -split "`n")) {
        if ($line -notmatch '^\s*(public|internal|private|protected)?\s*const\s') { continue }
        $m = [regex]::Match($line, 'const\s+[A-Za-z0-9_\.\[\]<>]+\s+([A-Za-z0-9_]+)\s*=')
        if ($m.Success) { $found[$m.Groups[1].Value] = $line.TrimEnd("`r") }
    }
    return $found
}

function Get-RouteAdapterReferences {
    param([string]$Text)
    $refs = [ordered]@{}
    foreach ($m in [regex]::Matches($Text, '\b([A-Z][A-Za-z0-9_]*)\s*\.\s*([A-Za-z0-9_]+)')) {
        $refs[$m.Groups[1].Value + '.' + $m.Groups[2].Value] = $true
    }
    foreach ($m in [regex]::Matches($Text, '\bnew\s+([A-Z][A-Za-z0-9_]*)')) { $refs[$m.Groups[1].Value + '.__ctor'] = $true }
    return @($refs.Keys | Sort-Object)
}

function New-RouteAdapter {
    # SourceRoot = the frozen product source root; it is the only place spans and consts are read
    # from. ParserRoot = repo root used solely to locate tools\Roslyn, and is never a source root.
    param([string]$SourceRoot, [string]$ParserRoot = '')
    if ([string]::IsNullOrEmpty($ParserRoot)) { $ParserRoot = (Split-Path -Parent $PSScriptRoot) }
    $spans = New-Object System.Collections.ArrayList
    $extractedKeys = [ordered]@{}
    $consts = [ordered]@{}
    $usings = [ordered]@{}
    $refs = [ordered]@{}
    foreach ($target in $script:RouteAdapterTargets) {
        $path = Join-Path $SourceRoot $target.file
        if (!(Test-Path -LiteralPath $path)) { throw "route source missing: $path" }
        $text = [IO.File]::ReadAllText($path)
        $fileSha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        $targetTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
        $targetRoot = $targetTree.GetRoot()
        foreach ($entry in $target.members) {
            $span = Get-RouteAdapterMemberSpan -Text $text -ContainingType $target.type -Member $entry.name -ParameterCount $entry.params -RepoRoot $ParserRoot
            if ($null -eq $span) { throw "route member not found: $($target.file)::$($entry.name)" }
            $span['file'] = $target.file; $span['type'] = $target.type; $span['fileSha256'] = $fileSha
            # Real declaring/nesting chain from the AST: a nested type is emitted nested, never
            # promoted to the global namespace.
            $spanNode = $targetRoot.FindNode([Microsoft.CodeAnalysis.Text.TextSpan]::new([int]$span.startOffset, [int]$span.length))
            $chain = New-Object System.Collections.ArrayList
            $cursor = $spanNode
            while ($null -ne $cursor) {
                if ($cursor -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) { [void]$chain.Insert(0, [string]$cursor.Identifier.ValueText) }
                $cursor = $cursor.Parent
            }
            $span['containerPath'] = @($chain)
            $span['sha256'] = (Get-FileHash -InputStream ([IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes([string]$span.text))) -Algorithm SHA256).Hash
            [void]$spans.Add($span)
            $extractedKeys[$target.type + '.' + $span.member] = $true
            foreach ($key in (Get-RouteAdapterReferences -Text $span.text)) { $refs[$key] = $true }
        }
        # Real ContainingType from the AST: a const goes into the class that actually declares it,
        # never into the file's target class. Using directives are collected so the generated file
        # does not depend on the reader's imagination.
        $targetTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
        foreach ($field in @($targetTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })) {
            $fieldText = $field.ToFullString()
            if ($fieldText -notmatch '\bconst\b') { continue }
            $owner = $field.Parent
            while ($null -ne $owner -and $owner -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) { $owner = $owner.Parent }
            $ownerName = if ($null -ne $owner) { [string]$owner.Identifier.ValueText } else { $target.type }
            foreach ($declarator in $field.Declaration.Variables) {
                $memberName = [string]$declarator.Identifier.ValueText
                $consts[$ownerName + '.' + $memberName] = [ordered]@{ type = $ownerName; member = $memberName; line = $fieldText.TrimEnd(); file = $target.file; declId = ($target.file + '#' + $ownerName + '#' + [string]$field.FullSpan.Start) }
            }
        }
        foreach ($usingMatch in [regex]::Matches($text, '(?m)^\s*using\s+[^\r\n;]+;')) { $usings[$usingMatch.Value.Trim()] = $true }
    }

    # The real pure-CLR product sources are compiled as their own trees: their types must never be
    # regenerated or stubbed here, so the adapter carries only the cross-partial game entry points.
    $coreSourceFiles = @('src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerAuthoredAudioDelivery.cs', 'src/EtgMultiplayerTransportPolicy.cs', 'src/EtgMultiplayerReliableStream.cs', 'src/EtgMultiplayerProjectileDescriptor.cs')
    $coreTypeNames = New-Object System.Collections.ArrayList
    foreach ($coreFile in $coreSourceFiles) {
        $corePath = Join-Path $SourceRoot $coreFile
        if (!(Test-Path -LiteralPath $corePath)) { throw "core source missing: $corePath" }
        $coreTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($corePath))
        foreach ($decl in @($coreTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] })) {
            $coreName = [string]$decl.Identifier.ValueText
            if (!$coreTypeNames.Contains($coreName)) { [void]$coreTypeNames.Add($coreName) }
        }
    }
    # R1 closure: unqualified names used by the Plugin entry spans are resolved against the REAL
    # const FieldDeclarations of EtgMultiplayerPlugin across every partial source file, selected by
    # declaring type + declaration name (never by a reference line), keyed path#type#offset.
    foreach ($partial in @(Get-ChildItem -LiteralPath (Join-Path $SourceRoot 'src') -Filter '*.cs' -File | Sort-Object Name)) {
        $partialTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($partial.FullName))
        foreach ($field in @($partialTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })) {
            $partialFieldText = $field.ToFullString()
            if ($partialFieldText -notmatch '\bconst\b') { continue }
            $partialOwner = $field.Parent
            while ($null -ne $partialOwner -and $partialOwner -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) { $partialOwner = $partialOwner.Parent }
            if ($null -eq $partialOwner -or [string]$partialOwner.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { continue }
            foreach ($partialDeclarator in $field.Declaration.Variables) {
                $partialMember = [string]$partialDeclarator.Identifier.ValueText
                $partialKey = 'EtgMultiplayerPlugin.' + $partialMember
                if ($consts.Contains($partialKey)) { continue }
                $consts[$partialKey] = [ordered]@{ type = 'EtgMultiplayerPlugin'; member = $partialMember; line = $partialFieldText.TrimEnd(); file = ('src/' + $partial.Name); declId = ('src/' + $partial.Name + '#EtgMultiplayerPlugin#' + [string]$field.FullSpan.Start) }
            }
        }
    }

    $delegatedSpans = @($spans | Where-Object { $coreTypeNames.Contains([string]$_.type) })
    $spans = @($spans | Where-Object { !$coreTypeNames.Contains([string]$_.type) })
    $keptConsts = [ordered]@{}
    foreach ($constKey in $consts.Keys) { if (!$coreTypeNames.Contains([string]$consts[$constKey].type)) { $keptConsts[$constKey] = $consts[$constKey] } }
    $consts = $keptConsts

    # Emitted const lines reference real types too (`X = CompanionsWire.KindActor;`): resolve their
    # dotted references exactly like span references, so the owning container gets the real member.
    foreach ($constEntry in @($consts.Values)) {
        foreach ($constRef in (Get-RouteAdapterReferences -Text ([string]$constEntry.line))) { $refs[$constRef] = $true }
    }

    # Resolve every referenced const from its own real declaration somewhere in src\; everything that
    # has no const declaration (methods of other families, native types, framework helpers) keeps its
    # real signature when one can be found and becomes an explicit throwing stub either way.
    $sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $SourceRoot 'src') -Filter '*.cs' -File)
    $sourceText = [ordered]@{}
    foreach ($file in $sourceFiles) { $sourceText[$file.Name] = [IO.File]::ReadAllText($file.FullName) }
    $resolvedConsts = [ordered]@{}
    $stubs = New-Object System.Collections.ArrayList
    $unresolved = New-Object System.Collections.ArrayList
    foreach ($key in $refs.Keys) {
        $parts = $key.Split('.')
        $typeName = $parts[0]; $memberName = $parts[1]
        if ($script:RouteAdapterNativeTypes -contains $typeName) { [void]$unresolved.Add($key); continue }
        # Types that come from the real pure-CLR sources are neither const-shimmed nor stubbed.
        if ($coreTypeNames.Contains($typeName)) { continue }
        # A member that was extracted verbatim must never be re-emitted as a stub or const shim.
        if ($extractedKeys.Contains($key)) { continue }
        # A const already emitted from its real AST declaration must never be emitted twice.
        if ($consts.Contains($key)) { continue }
        $constHit = $null; $signatureHit = $null
        foreach ($name in $sourceText.Keys) {
            $text = $sourceText[$name]
            if ($text -notmatch ('(class|struct|enum)\s+' + [regex]::Escape($typeName) + '\b')) { continue }
            foreach ($line in ($text -split "`n")) {
                if ($constHit -eq $null -and $line -match ('^\s*(public|internal|private|protected)?\s*const\s') -and $line -match ('\b' + [regex]::Escape($memberName) + '\s*=')) {
                    $constHit = [ordered]@{ type = $typeName; member = $memberName; line = $line.TrimEnd("`r"); file = $name }
                }
            }
            if ($constHit -ne $null) { break }
            # Real signature lookup by AST: real declaring type + member name (+ parameter list for
            # methods). No access-modifier regex, so modifier-less members resolve too, and a
            # property becomes a throwing accessor instead of a silently-defaulted null.
            $memberTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
            foreach ($decl in @($memberTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] })) {
                if ([string]$decl.Identifier.ValueText -ne $memberName) { continue }
                $declOwner = $decl.Parent
                while ($null -ne $declOwner -and $declOwner -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) { $declOwner = $declOwner.Parent }
                if ($null -eq $declOwner -or [string]$declOwner.Identifier.ValueText -ne $typeName) { continue }
                $modifiers = @($decl.Modifiers | ForEach-Object { $_.ValueText }) -join ' '
                if ($decl -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
                    $signatureHit = [ordered]@{ type = $typeName; member = $memberName; file = $name
                        signature = (($modifiers + ' ' + $decl.ReturnType.ToString() + ' ' + [string]$decl.Identifier.ValueText + $decl.ParameterList.ToString()).Trim())
                        body = '{ throw RouteBoundary.Touched("' + $typeName + '.' + $memberName + '"); }' }
                } else {
                    $signatureHit = [ordered]@{ type = $typeName; member = $memberName; file = $name
                        signature = (($modifiers + ' ' + $decl.Type.ToString() + ' ' + [string]$decl.Identifier.ValueText).Trim())
                        body = '{ get { throw RouteBoundary.Touched("' + $typeName + '.' + $memberName + '"); } }' }
                }
                break
            }
        }
        if ($constHit -ne $null) { $resolvedConsts[$typeName + '.' + $memberName] = $constHit; continue }
        if ($signatureHit -ne $null) { [void]$stubs.Add($signatureHit); [void]$unresolved.Add($key); continue }
        [void]$unresolved.Add($key)
    }

    # Real enum declarations referenced by the spans: verbatim from the frozen sources, so the DTO
    # and lane vocabularies are the product's own, never hand-written copies.
    $dataTypes = New-Object System.Collections.ArrayList
    foreach ($file in $sourceFiles) {
        $fileTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sourceText[$file.Name])
        foreach ($decl in @($fileTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] })) {
            $enumName = [string]$decl.Identifier.ValueText
            if (@($refs.Keys | Where-Object { $_.Split('.')[0] -eq $enumName }).Count -eq 0) { continue }
            if (@($spans | Where-Object { $_.type -eq $enumName }).Count -gt 0) { continue }
            $declaredInCore = $false
            foreach ($coreSource in $coreSourceFiles) {
                $coreLeaf = Split-Path -Leaf $coreSource
                if ($sourceText.Contains($coreLeaf) -and $sourceText[$coreLeaf] -match ('(class|struct|enum)\s+' + [regex]::Escape($enumName) + '\b')) { $declaredInCore = $true; break }
            }
            if ($declaredInCore) { continue }
            if ($coreTypeNames.Contains($enumName)) { continue }
            if (@($dataTypes | Where-Object { $_.name -eq $enumName }).Count -gt 0) { continue }
            [void]$dataTypes.Add([ordered]@{ name = $enumName; file = $file.Name; kind = 'enum'; line = $decl.GetLocation().GetLineSpan().StartLinePosition.Line + 1; text = $decl.ToFullString().TrimEnd("`r", "`n") })
        }
    }
    # Unqualified identifiers used by the Plugin entry spans (IdentifierNameSyntax, not dotted
    # references): each one is resolved against the REAL EtgMultiplayerPlugin declarations - const,
    # method or property - across every partial file, with a bounded closure over const initializers.
    $unqualified = New-Object System.Collections.ArrayList
    foreach ($span in @($spans)) {
        $spanTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([string]$span.text)
        foreach ($identifier in @($spanTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] })) {
            $identifierName = [string]$identifier.Identifier.ValueText
            if (!$unqualified.Contains($identifierName)) { [void]$unqualified.Add($identifierName) }
        }
    }
    for ($pass = 0; $pass -lt 4; $pass++) {
        $addedThisPass = 0
        foreach ($name in @($unqualified)) {
            $key = 'EtgMultiplayerPlugin.' + $name
            if ($extractedKeys.Contains($key) -or $consts.Contains($key)) { continue }
            if (@($stubs | Where-Object { $_.type -eq 'EtgMultiplayerPlugin' -and $_.member -eq $name }).Count -gt 0) { continue }
            foreach ($file in $sourceFiles) {
                $fileTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sourceText[$file.Name])
                foreach ($decl in @($fileTree.GetRoot().DescendantNodes())) {
                    if ($decl -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                        $decl -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                        $decl -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) { continue }
                    if ($decl -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                        if (@($decl.Declaration.Variables | Where-Object { [string]$_.Identifier.ValueText -eq $name }).Count -eq 0) { continue }
                    } elseif ([string]$decl.Identifier.ValueText -ne $name) { continue }
                    $declOwner = $decl.Parent
                    while ($null -ne $declOwner -and $declOwner -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) { $declOwner = $declOwner.Parent }
                    if ($null -eq $declOwner -or [string]$declOwner.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { continue }
                    if ($decl -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                        $declText = $decl.ToFullString().TrimEnd()
                        if ($declText -notmatch '\bconst\b') {
                            # A real non-const field (e.g. `public static EtgMultiplayerPlugin Instance;`)
                            # becomes a throwing property of the real type - never a silently-defaulted
                            # null that would let a wrong path pass unnoticed.
                            $fieldModifiers = 'internal static'
                            [void]$stubs.Add([ordered]@{ type = 'EtgMultiplayerPlugin'; member = $name; file = ('src/' + $file.Name)
                                signature = ($fieldModifiers + ' ' + $decl.Declaration.Type.ToString() + ' ' + $name)
                                body = '{ get { throw RouteBoundary.Touched("EtgMultiplayerPlugin.' + $name + '"); } }' })
                            $addedThisPass++
                            break
                        }
                        $consts[$key] = [ordered]@{ type = 'EtgMultiplayerPlugin'; member = $name; line = $declText; file = ('src/' + $file.Name); declId = ('src/' + $file.Name + '#EtgMultiplayerPlugin#' + [string]$decl.FullSpan.Start) }
                        foreach ($initIdentifier in @([regex]::Matches($declText, '\b([A-Za-z_][A-Za-z0-9_]*)\b') | ForEach-Object { $_.Groups[1].Value })) {
                            if (!$unqualified.Contains($initIdentifier)) { [void]$unqualified.Add($initIdentifier) }
                        }
                        $addedThisPass++
                    } elseif ($decl -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
                        $modifiers = @($decl.Modifiers | ForEach-Object { $_.ValueText }) -join ' '
                        [void]$stubs.Add([ordered]@{ type = 'EtgMultiplayerPlugin'; member = $name; file = ('src/' + $file.Name)
                            signature = (($modifiers + ' ' + $decl.ReturnType.ToString() + ' ' + [string]$decl.Identifier.ValueText + $decl.ParameterList.ToString()).Trim())
                            body = '{ throw RouteBoundary.Touched("EtgMultiplayerPlugin.' + $name + '"); }' })
                        $addedThisPass++
                    } else {
                        $modifiers = @($decl.Modifiers | ForEach-Object { $_.ValueText }) -join ' '
                        [void]$stubs.Add([ordered]@{ type = 'EtgMultiplayerPlugin'; member = $name; file = ('src/' + $file.Name)
                            signature = (($modifiers + ' ' + $decl.Type.ToString() + ' ' + [string]$decl.Identifier.ValueText).Trim())
                            body = '{ get { throw RouteBoundary.Touched("EtgMultiplayerPlugin.' + $name + '"); } }' })
                        $addedThisPass++
                    }
                    break
                }
                if ($consts.Contains($key) -or @($stubs | Where-Object { $_.type -eq 'EtgMultiplayerPlugin' -and $_.member -eq $name }).Count -gt 0) { break }
            }
        }
        if ($addedThisPass -eq 0) { break }
    }
    $builder = New-Object Text.StringBuilder
    # Boundary types: real game types declared in src\ whose declaring file is Unity-dependent and
    # therefore not compiled. They get a compiling boundary declaration so signatures resolve; any
    # member use is already a throwing stub. Framework names (Guid, List, ...) are never declared in
    # src\, so they are never shadowed by this pass.
    $boundaryTypes = New-Object System.Collections.ArrayList
    # Semantic attribution guard: a pseudo-member whose name equals a real compiled type name would
    # shadow that type inside its container (CS1061 "Guid does not contain Message" on
    # AuthoredAudioDeliveryWire.Message). The real type must win, so such pseudo-members are
    # dropped and reported; a name that is a real type can never be a legitimate member here.
    $shadowStubs = @($stubs | Where-Object { $coreTypeNames.Contains([string]$_.member) })
    if ($shadowStubs.Count -gt 0) {
        $stubs = @($stubs | Where-Object { !$coreTypeNames.Contains([string]$_.member) })
        foreach ($shadow in $shadowStubs) { Write-Output ('ADAPTER-SHADOW-DROPPED {0}.{1}' -f $shadow.type, $shadow.member) }
    }
    $signatureTypeTokens = New-Object System.Collections.ArrayList
    foreach ($stubEntry in @($stubs)) {
        foreach ($token in @([regex]::Matches([string]$stubEntry.signature, '\b([A-Z][A-Za-z0-9_]*)\b') | ForEach-Object { $_.Groups[1].Value })) {
            if (!$signatureTypeTokens.Contains($token)) { [void]$signatureTypeTokens.Add($token) }
        }
    }
    # Real declaration identity for the types that are actually part of the final compile tree: the
    # five frozen core sources are parsed as real trees, so their declarations exist and must never
    # be shadowed by a boundary class. The keys of $sourceText are leaf file names (that is how the
    # rest of this generator reads them), and every declaration is keyed by file/kind/offset.
    $compiledCoreSourceFiles = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerAuthoredAudioDelivery.cs', 'EtgMultiplayerTransportPolicy.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerProjectileDescriptor.cs')
    $compiledCoreTypeNames = New-Object System.Collections.ArrayList
    $declarationIndex = New-Object System.Collections.ArrayList
    foreach ($compiledLeaf in @($sourceText.Keys | Where-Object { $compiledCoreSourceFiles -contains [string]$_ })) {
        $compiledSource = [string]$sourceText[$compiledLeaf]
        foreach ($compiledMatch in [regex]::Matches($compiledSource, '(class|struct|enum|interface)\s+([A-Z][A-Za-z0-9_]*)')) {
            $compiledType = $compiledMatch.Groups[2].Value
            if (!$compiledCoreTypeNames.Contains($compiledType)) { [void]$compiledCoreTypeNames.Add($compiledType) }
            [void]$declarationIndex.Add([ordered]@{ file = 'src/' + $compiledLeaf; kind = $compiledMatch.Groups[1].Value; name = $compiledType; offset = $compiledMatch.Index; identity = ('EtgMultiplayer.' + $compiledType + '|' + $compiledMatch.Groups[1].Value + '|src/' + $compiledLeaf + '|' + $compiledMatch.Index) })
        }
    }
    # One authoritative emitted-container set, computed from exactly the same expressions the
    # emission loops below use: span containers, flat containers, real data declarations and the
    # declarations that already exist in the compiled core trees. A container in this set is never
    # emitted a second time, and a legal member of a simple type name is never deleted wholesale.
    $dataTypeNames = @($dataTypes | ForEach-Object { [string]$_.name })
    $flatTypeNames = @(
        @($consts.Values | ForEach-Object { $_.type }) +
        @($resolvedConsts.Values | ForEach-Object { $_.type }) +
        @($stubs | ForEach-Object { $_.type })
    ) | Select-Object -Unique | Where-Object { $spanTypes -notcontains $_ -and $compiledCoreTypeNames -notcontains $_ -and $dataTypeNames -notcontains $_ } | Sort-Object
    $emittedContainerSet = @(@($spanTypes) + @($flatTypeNames) + @($dataTypeNames) + @($compiledCoreTypeNames) | Select-Object -Unique)
    # References also live in declaration lines that were copied verbatim (const lines, stub bodies and
    # resolved data declarations), so the container set is collected from every text this generator
    # actually emits, not only from the span bodies.
    $emittedTextPool = New-Object System.Collections.ArrayList
    foreach ($poolConst in @($consts.Values)) { [void]$emittedTextPool.Add([string]$poolConst.line) }
    foreach ($poolConst in @($resolvedConsts.Values)) { [void]$emittedTextPool.Add([string]$poolConst.line) }
    foreach ($poolStub in @($stubs)) { [void]$emittedTextPool.Add([string]$poolStub.signature); [void]$emittedTextPool.Add([string]$poolStub.body) }
    foreach ($poolData in @($dataTypes)) {
        foreach ($poolProp in $poolData.PSObject.Properties) { if ($poolProp.Value -is [string]) { [void]$emittedTextPool.Add([string]$poolProp.Value) } }
    }
    $emittedOwnerNames = New-Object System.Collections.ArrayList
    foreach ($poolText in $emittedTextPool) {
        foreach ($poolPair in @(Get-RouteMemberAccessPairs -Text ([string]$poolText))) {
            if (!$emittedOwnerNames.Contains([string]$poolPair.owner)) { [void]$emittedOwnerNames.Add([string]$poolPair.owner) }
        }
    }
    # The container that must exist for a reference like Owner.Member (or Namespace.Owner.Member) is
    # the segment right before the member, never the leading namespace segment. Declarations are
    # deduplicated by their real file/type/offset identity across the whole emitter.
    $boundaryDeclIds = New-Object System.Collections.ArrayList
    foreach ($refName in @(@($refs.Keys | ForEach-Object { $seg = ([string]$_).Split('.'); if ($seg.Count -ge 2) { $seg[$seg.Count - 2] } }) + @($signatureTypeTokens) + @($emittedOwnerNames) | Select-Object -Unique)) {
        if ($script:RouteAdapterNativeTypes -contains $refName) { continue }
        # A boundary class is skipped only when the name is really declared: either it already occurs as
        # a declaration in the assembled text (span containers and emitted data declarations), or it is
        # declared by the compiled core trees, or the flat-container pass below will declare it. Being
        # merely listed among the resolved data declarations is not enough.
        if ($compiledCoreTypeNames -contains $refName) { continue }
        if ($flatTypeNames -contains $refName) { continue }
        if ([regex]::IsMatch($builder.ToString(), '(class|struct|enum|interface)\s+' + [regex]::Escape($refName) + '\b')) { continue }
        # Only a container that is really written into the final compile tree may suppress the
        # boundary declaration. Core-delegated consts/spans live in the real source trees, and a
        # stub whose owner is a core type is never emitted either, so the pre-filter collections
        # ($consts/$resolvedConsts) must not be used as the emission test (that caused CS0103).
        $emittedTypes = @(
            @($spans | ForEach-Object { [string]$_.type }) +
            @($keptConsts.Values | ForEach-Object { [string]$_.type }) +
            @($stubs | ForEach-Object { [string]$_.type }) +
            @($dataTypes | ForEach-Object { [string]$_.name }))
        if ($emittedTypes -contains $refName) { continue }
        foreach ($file in $sourceFiles) {
            $declaration = [regex]::Match($sourceText[$file.Name], '(class|struct|enum)\s+' + [regex]::Escape($refName) + '\b')
            if (!$declaration.Success) { continue }
            # Real-declaration dedupe (FQN/kind/path based, never a text-contains guess): an enum or
            # struct that the product sources really declare is emitted through the data-type path,
            # so it must never additionally receive an empty boundary class (CS0101).
            if ($declaration.Groups[1].Value -ne 'class') { break }
            if (!$boundaryTypes.Contains($refName)) { [void]$boundaryTypes.Add($refName) }
            break
        }
    }
    $boundaryLines = New-Object Text.StringBuilder
    foreach ($type in $boundaryTypes) {
        # A boundary container is never an empty shell: every Owner.Member reference that the emitted
        # text makes to this type is resolved back to its real declaration and emitted here, verbatim
        # and deduplicated by file/type/offset.
        $boundaryMembers = New-Object System.Collections.ArrayList
        foreach ($memberScan in @($emittedTextPool)) {
            foreach ($memberPair in @(Get-RouteMemberAccessPairs -Text ([string]$memberScan))) {
                if ([string]$memberPair.owner -eq $type -and !$boundaryMembers.Contains([string]$memberPair.member)) { [void]$boundaryMembers.Add([string]$memberPair.member) }
            }
        }
        $boundaryBody = New-Object System.Collections.ArrayList
        $boundaryUnresolved = New-Object System.Collections.ArrayList
        foreach ($boundaryMember in @($boundaryMembers)) {
            $realDeclaration = Get-RouteRealMemberDeclaration -SourceRoot $SourceRoot -Owner $type -Member $boundaryMember
            if (!$realDeclaration.memberFound) { if ($realDeclaration.ownerFound) { [void]$boundaryUnresolved.Add($type + '.' + $boundaryMember) }; continue }
            if ($boundaryDeclIds.Contains([string]$realDeclaration.declId)) { continue }
            [void]$boundaryDeclIds.Add([string]$realDeclaration.declId)
            if ($realDeclaration.kind -eq 'method') { [void]$boundaryBody.Add('        ' + $realDeclaration.signature + ' { throw RouteBoundary.Touched("' + $type + '.' + $boundaryMember + '"); }') }
            elseif ($realDeclaration.kind -eq 'enummember') { [void]$boundaryBody.Add('        internal const ' + $realDeclaration.signature + ' ' + $boundaryMember + ' = ' + [string]$realDeclaration.text + ';') }
            else { [void]$boundaryBody.Add('        ' + [string]$realDeclaration.text) }
        }
        if ($boundaryUnresolved.Count -gt 0) { throw ('boundary member has no real declaration: ' + $boundaryUnresolved[0]) }
        [void]$boundaryLines.AppendLine("    internal static class $type {")
        foreach ($boundaryLine in $boundaryBody) { [void]$boundaryLines.AppendLine($boundaryLine) }
        [void]$boundaryLines.AppendLine('    }')
    }
    [void]$builder.AppendLine('// GENERATED by tests/extract_authored_audio_route.ps1 -- verbatim product spans, do not edit.')
    [void]$builder.AppendLine('// Offline CLR adapter: no Assembly.LoadFrom of the plugin, no Unity/Wwise method body is executed.')
    if (@($usings.Keys | Where-Object { $_ -match '^using System;' }).Count -eq 0) { [void]$builder.AppendLine('using System;') }
    foreach ($usingLine in @($usings.Keys | Where-Object { $_ -match '^using System' } | Sort-Object)) { [void]$builder.AppendLine($usingLine) }
    [void]$builder.AppendLine('namespace EtgMultiplayer {')
    foreach ($data in $dataTypes) {
        [void]$builder.Append($data.text)
        [void]$builder.AppendLine()
    }
    # Boundary declarations are emitted after the using directives and the real data types, never
    # before them (CS1529 otherwise).
    [void]$builder.Append($boundaryLines.ToString())
    $manifestSpans = New-Object System.Collections.ArrayList
    # Spans keep their real declaring chain: a Frame that lives inside AuthoredAudioDeliveryWire is
    # emitted inside it, never promoted to the namespace. Consts and stubs land in the very same
    # container as the spans of their type, and each const declaration is emitted exactly once.
    $spanPaths = @($spans | ForEach-Object { @($_.containerPath) -join '/' } | Sort-Object -Unique)
    $spanTypes = @($spans | ForEach-Object { $_.type } | Select-Object -Unique)
    foreach ($path in $spanPaths) {
        $levels = @($path.Split('/'))
        for ($depth = 0; $depth -lt $levels.Count; $depth++) {
            $levelName = $levels[$depth]
            $indent = '    ' + ('    ' * $depth)
            $kind = if ($depth -eq 0 -and $levelName -eq 'EtgMultiplayerPlugin') { 'public partial class' } else { 'public static class' }
            [void]$builder.AppendLine("$indent$kind $levelName {")
        }
        $bodyIndent = '    ' + ('    ' * $levels.Count)
        foreach ($span in @($spans | Where-Object { (@($_.containerPath) -join '/') -eq $path })) {
            $offset = $builder.Length
            $verbatim = [string]$span.text
            [void]$builder.Append($verbatim)
            [void]$builder.AppendLine()
            $length = $verbatim.Length
            [void]$manifestSpans.Add([ordered]@{
                file = $span.file; type = $span.type; member = $span.member
                containerPath = $path; containerDepth = $levels.Count
                signature = $span.signature; parameterCount = $span.parameterCount
                sourceFirstLine = $span.firstLine; sourceLastLine = $span.lastLine; sourceLines = $span.lines
                sourceStartOffset = $span.startOffset; sourceLength = $span.length
                sourceSha256 = $span.sha256; fileSha256 = $span.fileSha256
                generatedOffset = $offset; generatedLength = $length
                verbatim = $true
            })
        }
        $leafType = $levels[$levels.Count - 1]
        foreach ($group in @($consts.Values | Where-Object { $_.type -eq $leafType } | Group-Object -Property { $_.declId })) {
            [void]$builder.AppendLine($bodyIndent + $group.Group[0].line)
        }
        foreach ($entry in @($resolvedConsts.Values | Where-Object { $_.type -eq $leafType })) {
            [void]$builder.AppendLine($bodyIndent + $entry.line)
        }
        foreach ($stub in @($stubs | Where-Object { $_.type -eq $leafType })) {
            [void]$builder.AppendLine($bodyIndent + $stub.signature + ' ' + $stub.body)
        }
        for ($depth = $levels.Count - 1; $depth -ge 0; $depth--) {
            [void]$builder.AppendLine(('    ' + ('    ' * $depth)) + '}')
        }
    }
    # Flat containers only for types that host no span; a type that already owns a span container
    # never gets a second declaration.
    $flatTypes = @(
        @($consts.Values | ForEach-Object { $_.type }) +
        @($resolvedConsts.Values | ForEach-Object { $_.type }) +
        @($stubs | ForEach-Object { $_.type })
    ) | Select-Object -Unique | Where-Object { $spanTypes -notcontains $_ -and $compiledCoreTypeNames -notcontains $_ -and $dataTypeNames -notcontains $_ } | Sort-Object
    foreach ($type in $flatTypes) {
        [void]$builder.AppendLine("    internal static class $type {")
        foreach ($group in @($consts.Values | Where-Object { $_.type -eq $type } | Group-Object -Property { $_.declId })) {
            [void]$builder.AppendLine('        ' + $group.Group[0].line)
        }
        foreach ($entry in @($resolvedConsts.Values | Where-Object { $_.type -eq $type })) {
            [void]$builder.AppendLine('        ' + $entry.line)
        }
        foreach ($stub in @($stubs | Where-Object { $_.type -eq $type })) {
            [void]$builder.AppendLine('        ' + $stub.signature + ' ' + $stub.body)
        }
        [void]$builder.AppendLine('    }')
    }
    [void]$builder.AppendLine('    internal static class RouteBoundary {')
    [void]$builder.AppendLine('        internal static Exception Touched(string member) { return new InvalidOperationException("route adapter boundary touched: " + member); }')
    [void]$builder.AppendLine('    }')
    [void]$builder.AppendLine('}')
    # Real entry spans: the three Plugin route entry points are located in the frozen sources and the
    # exact signature text is hashed, together with the fragment that actually made it into the
    # generated adapter, so the parent can recompute both instead of trusting non-empty fields.
    $entrySpecs = @(
        [ordered]@{ name = 'IsCompletePacket'; file = 'EtgMultiplayerMod.cs' },
        [ordered]@{ name = 'IsWorldPayload'; file = 'EtgMultiplayerWorld.cs' },
        [ordered]@{ name = 'IsCompleteWorldEnvelope'; file = 'EtgMultiplayerWorld.cs' })
    $entries = New-Object System.Collections.ArrayList
    $generatedText = $builder.ToString()
    foreach ($spec in $entrySpecs) {
        $entryPath = Join-Path $SourceRoot ('src/' + $spec.file)
        if (!(Test-Path -LiteralPath $entryPath)) { throw "entry source missing: $entryPath" }
        $entryText = [IO.File]::ReadAllText($entryPath)
        # Signature and span come from the same real AST node: no regex guesswork, and the fragment is
        # the whole verbatim method slice as it was emitted, located by its real generated offset.
        $entryTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($entryText)
        $entryNode = @($entryTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $spec.name }) | Select-Object -First 1
        if (!$entryNode) { throw "entry method not found by AST: $($spec.name) in $($spec.file)" }
        $signature = ([string]$entryNode.ReturnType.ToString()).Trim() + ' ' + $entryNode.Identifier.ValueText + ([string]$entryNode.ParameterList.ToString()).Trim()
        $signatureSha = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($signature))).Replace('-', '')
        $sourceSlice = $entryText.Substring($entryNode.FullSpan.Start, $entryNode.FullSpan.Length)
        $sourceSliceSha = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($sourceSlice))).Replace('-', '')
        $generatedIndex = $generatedText.IndexOf($sourceSlice)
        if ($generatedIndex -lt 0) { throw "entry method slice never reached the generated adapter: $($spec.name)" }
        $fragment = $sourceSlice
        $fragmentSha = $sourceSliceSha
        [void]$entries.Add([ordered]@{
            name = $spec.name; source = 'src/' + $spec.file
            sourceSha256 = (Get-FileHash -LiteralPath $entryPath -Algorithm SHA256).Hash
            signature = $signature; signatureSha256 = $signatureSha
            sourceStartOffset = $entryNode.FullSpan.Start; sourceLength = $entryNode.FullSpan.Length
            sourceSliceSha256 = $sourceSliceSha
            generatedOffset = $generatedIndex; generatedLength = $sourceSlice.Length
            generatedFragment = $fragment; generatedFragmentSha256 = $fragmentSha })
    }
    return [ordered]@{
        text = $builder.ToString()
        manifest = [ordered]@{
            schema = 'issue13-dsh-audio-route-adapter-v1'
            entries = @($entries)
            sourceRoot = $SourceRoot
            sourceFiles = @($sourceFiles | ForEach-Object { 'src/' + $_.Name } | Sort-Object)
            sourceReadSet = @($sourceFiles | ForEach-Object { [ordered]@{ file = 'src/' + $_.Name; sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } } | Sort-Object { $_.file })
            toolReadSet = @(
                [ordered]@{ role = 'extractor'; file = 'tests/extract_authored_audio_route.ps1'; sha256 = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash },
                [ordered]@{ role = 'roslyn'; file = 'tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.dll'; sha256 = (Get-FileHash -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.dll') -Algorithm SHA256).Hash },
                [ordered]@{ role = 'roslyn-csharp'; file = 'tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.CSharp.dll'; sha256 = (Get-FileHash -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.CSharp.dll') -Algorithm SHA256).Hash })
            spans = @($manifestSpans)
            resolvedConsts = @($resolvedConsts.Values)
            stubbedMembers = @($stubs)
            boundary = @($unresolved)
            boundaryWithoutSignature = @($unresolved | Where-Object { $key = $_; @($stubs | Where-Object { ($_.type + '.' + $_.member) -eq $key }).Count -eq 0 })
            loadsPluginAssembly = $false
            executesNativeBodies = $false
            stubPolicy = 'unresolved references become explicit throwing stubs; consts are taken verbatim from their real declaration'
        }
    }
}

function Test-RouteAdapterSemantics {
    # Pure in-memory Roslyn semantics: parse the generated text, bind it against framework metadata
    # references and ask for real diagnostics. No Emit, no csc, no child process; the game plugin
    # assembly is never loaded.
    param([string]$Text, [string]$ParserRoot = '', [string]$SourceRoot = '')
    $problems = New-Object System.Collections.ArrayList
    if ([string]::IsNullOrEmpty($ParserRoot)) { $ParserRoot = (Split-Path -Parent $PSScriptRoot) }
    Initialize-RouteAdapterRoslyn -RepoRoot $ParserRoot
    $references = New-Object System.Collections.ArrayList
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $referenceShas = New-Object System.Collections.ArrayList
    foreach ($name in @('mscorlib.dll', 'System.dll', 'System.Core.dll')) {
        $path = Join-Path $framework $name
        if (!(Test-Path -LiteralPath $path)) { [void]$problems.Add("framework metadata reference missing: $path"); continue }
        [void]$references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
        [void]$referenceShas.Add([ordered]@{ name = $name; path = $path; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash })
    }
    $parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $trees = New-Object System.Collections.ArrayList
    [void]$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text, $parseOptions))
    $coreReadSet = New-Object System.Collections.ArrayList
    if (![string]::IsNullOrEmpty($SourceRoot)) {
        foreach ($coreFile in @('src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerAuthoredAudioDelivery.cs', 'src/EtgMultiplayerTransportPolicy.cs', 'src/EtgMultiplayerReliableStream.cs', 'src/EtgMultiplayerProjectileDescriptor.cs')) {
            $corePath = Join-Path $SourceRoot $coreFile
            if (!(Test-Path -LiteralPath $corePath)) { [void]$problems.Add("core source missing: $corePath"); continue }
            [void]$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($corePath), $parseOptions))
            [void]$coreReadSet.Add([ordered]@{ file = $coreFile; sha256 = (Get-FileHash -LiteralPath $corePath -Algorithm SHA256).Hash })
        }
    }
    # The route fixture is a real compile input of the child runner, so the precheck has to parse it
    # as well (same C# 5 options, same three references). Without it the two sets are not equivalent.
    $fixturePath = Join-Path (Split-Path -Parent $PSScriptRoot) 'tests/AuthoredAudioWorldRouteTests.cs'
    if (!(Test-Path -LiteralPath $fixturePath)) {
        [void]$problems.Add("route fixture missing: $fixturePath")
    } else {
        [void]$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($fixturePath), $parseOptions))
        [void]$coreReadSet.Add([ordered]@{ file = 'tests/AuthoredAudioWorldRouteTests.cs'; sha256 = (Get-FileHash -LiteralPath $fixturePath -Algorithm SHA256).Hash })
    }
    $metadata = [Microsoft.CodeAnalysis.MetadataReference[]]@($references)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('RouteAdapterSemanticCheck', [Microsoft.CodeAnalysis.SyntaxTree[]]@($trees), $metadata, [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication))
    if ($null -eq $compilation) {
        [void]$problems.Add('in-memory compilation could not be created; diagnostics were not produced')
        $errors = @()
    } else {
        $errors = @($compilation.GetDiagnostics() | Where-Object { $_.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Error })
    }
    $errorRecords = New-Object System.Collections.ArrayList
    foreach ($error in $errors) {
        $position = $error.Location.GetLineSpan().StartLinePosition
        $line = $position.Line + 1
        $column = $position.Character + 1
        [void]$errorRecords.Add([ordered]@{ id = $error.Id; line = $line; column = $column; message = $error.GetMessage() })
        [void]$problems.Add(("{0} at generated line {1} col {2}: {3}" -f $error.Id, $line, $column, $error.GetMessage()))
    }
    return [ordered]@{
        checked = $true
        emitted = $false
        spawnedChildProcess = $false
        loadsPluginAssembly = $false
        parserRoot = $ParserRoot
        coreReadSet = @($coreReadSet)
        referenceShas = @($referenceShas)
        errorCount = $errors.Count
        errors = @($errorRecords)
        problems = @($problems)
    }
}

function Test-RouteAdapterSelfCheck {
    param([string]$SourceRoot, [string]$ParserRoot = '', [switch]$SemanticCheck)
    $problems = New-Object System.Collections.ArrayList
    $result = New-RouteAdapter -SourceRoot $SourceRoot -ParserRoot $ParserRoot
    foreach ($span in $result.manifest.spans) {
        $slice = $result.text.Substring([int]$span.generatedOffset, [int]$span.generatedLength)
        $sourceText = [IO.File]::ReadAllText((Join-Path $SourceRoot $span.file))
        $sourceSlice = $sourceText.Substring([int]$span.sourceStartOffset, [int]$span.sourceLength)
        if (![string]::Equals($slice, $sourceSlice, [StringComparison]::Ordinal)) {
            [void]$problems.Add("generated slice is not the byte-exact source span: $($span.file)::$($span.member)")
        }
        if ([int]$span.sourceLength -ne [int]$span.generatedLength) {
            [void]$problems.Add("span length mismatch: $($span.member)")
        }
        $hash = (Get-FileHash -InputStream ([IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($slice))) -Algorithm SHA256).Hash
        if ($hash -cne [string]$span.sourceSha256) { [void]$problems.Add("span hash mismatch: $($span.member)") }
        if ([string]::IsNullOrEmpty([string]$span.signature)) { [void]$problems.Add("span has no AST signature: $($span.member)") }
    }
    if ($result.text -match 'Assembly\s*\.\s*LoadFrom\s*\(|Assembly\s*\.\s*Load\s*\(') { [void]$problems.Add('generated adapter must not load the plugin assembly') }
    foreach ($key in @($result.manifest.boundary)) {
        if ($key -notmatch '\.') { [void]$problems.Add("malformed boundary key: $key") }
    }
    return [ordered]@{
        ok = ($problems.Count -eq 0); problems = @($problems)
        spans = @($result.manifest.spans).Count; consts = @($result.manifest.resolvedConsts).Count
        boundary = @($result.manifest.boundary).Count; bytes = $result.text.Length
        loadsPluginAssembly = $false; executesNativeBodies = $false
    }
}

function Get-RouteMemberAccessPairs {
    # Real code dependencies only. Parsing with Roslyn means a dependency can only come from a
    # MemberAccessExpressionSyntax node, so identifiers inside comments and string literals can never
    # produce one, and the owner/member names are taken exactly as written - never truncated.
    param([string]$Text)
    $pairs = New-Object System.Collections.ArrayList
    if ([string]::IsNullOrWhiteSpace($Text)) { return $pairs }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    foreach ($access in @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] })) {
        $ownerNode = $access.Expression
        $memberNode = $access.Name
        if ($ownerNode -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and $memberNode -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) {
            [void]$pairs.Add([ordered]@{ owner = $ownerNode.Identifier.ValueText; member = $memberNode.Identifier.ValueText })
        }
    }
    return $pairs
}

function Get-RouteRealMemberDeclaration {
    # Resolves a referenced Owner.Member back into its real declaration in src, keyed by
    # file/containingType/offset so the same declaration can never be emitted twice. Field declarations
    # are copied verbatim with every declarator they carry; methods keep their real signature and only
    # their body becomes an explicit throwing boundary.
    param([string]$SourceRoot, [string]$Owner, [string]$Member)
    $result = [ordered]@{ ownerFound = $false; memberFound = $false; kind = ''; text = ''; signature = ''; declId = ''; file = ''; offset = -1 }
    $srcDirectory = Join-Path $SourceRoot 'src'
    foreach ($file in @(Get-ChildItem -LiteralPath $srcDirectory -Filter '*.cs' -File | Sort-Object Name)) {
        if (!(Select-String -LiteralPath $file.FullName -Pattern ('\b' + [regex]::Escape($Member) + '\b') -Quiet)) { continue }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file.FullName))
        foreach ($typeNode in @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -eq $Owner })) {
            $result.ownerFound = $true
            foreach ($memberNode in @($typeNode.Members)) {
                $isField = $memberNode -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]
                $isProperty = $memberNode -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]
                $isMethod = $memberNode -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
                $nameMatches = $false
                if ($isField) { $nameMatches = (@($memberNode.Declaration.Variables | Where-Object { $_.Identifier.ValueText -eq $Member }).Count -gt 0) }
                elseif ($isProperty -or $isMethod) { $nameMatches = ($memberNode.Identifier.ValueText -eq $Member) }
                if (!$nameMatches) { continue }
                $result.memberFound = $true
                $result.kind = if ($isMethod) { 'method' } else { 'declaration' }
                $result.text = ([string]$memberNode.ToFullString()).Trim()
                if ($isMethod) { $result.signature = ([string]$memberNode.ReturnType.ToString()).Trim() + ' ' + $memberNode.Identifier.ValueText + ([string]$memberNode.ParameterList.ToString()).Trim() }
                $result.file = 'src/' + $file.Name
                $result.offset = $memberNode.FullSpan.Start
                $result.declId = $result.file + '#' + $Owner + '#' + $result.offset
                return $result
            }
        }
        foreach ($enumNode in @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and $_.Identifier.ValueText -eq $Owner })) {
            $result.ownerFound = $true
            foreach ($enumMember in @($enumNode.Members)) {
                if ($enumMember.Identifier.ValueText -ne $Member) { continue }
                $result.memberFound = $true
                $result.kind = 'enummember'
                $result.text = if ($enumMember.EqualsValue) { ([string]$enumMember.EqualsValue.Value.ToString()).Trim() } else { '' }
                $result.signature = if ($enumNode.BaseList) { ([string]$enumNode.BaseList.Types[0].Type.ToString()).Trim() } else { 'int' }
                $result.file = 'src/' + $file.Name
                $result.offset = $enumMember.FullSpan.Start
                $result.declId = $result.file + '#' + $Owner + '#' + $result.offset
                return $result
            }
        }
    }
    return $result
}

if ($SelfCheck) {
    if ([string]::IsNullOrEmpty($SourceRoot)) { $SourceRoot = Split-Path -Parent $PSScriptRoot }
    $check = Test-RouteAdapterSelfCheck -SourceRoot $SourceRoot
    Write-Output ('ROUTE_ADAPTER_SELFCHECK ok={0} spans={1} consts={2} boundary={3} bytes={4} problems={5}' -f $check.ok, $check.spans, $check.consts, $check.boundary, $check.bytes, $check.problems.Count)
    $check.problems | ForEach-Object { Write-Output ('PROBLEM ' + $_) }
    $semanticFailed = $false
    if ($SemanticCheck) {
        # Real error IDs and positions from an in-memory compilation: no Emit, no csc, no child
        # process, and the game plugin assembly is never loaded.
        $semanticResult = New-RouteAdapter -SourceRoot $SourceRoot -ParserRoot $ParserRoot
        $semantics = Test-RouteAdapterSemantics -Text $semanticResult.text -ParserRoot $ParserRoot -SourceRoot $SourceRoot
        Write-Output ('ROUTE_ADAPTER_SEMANTICS errors={0} emitted={1} childProcess={2} pluginLoaded={3} references={4}' -f $semantics.errorCount, $semantics.emitted, $semantics.spawnedChildProcess, $semantics.loadsPluginAssembly, @($semantics.referenceShas).Count)
        foreach ($record in $semantics.errors) {
    Write-Output ('SEMANTIC-ERROR {0} line {1} col {2}: {3}' -f $record.id, $record.line, $record.column, $record.message)
    try {
        $contextLines = @($semanticResult.text -split "`n")
        for ($li = [Math]::Max(0, $record.line - 2); $li -le [Math]::Min($contextLines.Count - 1, $record.line); $li++) {
            Write-Output ('SEMANTIC-CONTEXT {0}: {1}' -f ($li + 1), $contextLines[$li].Trim())
        }
    } catch { }
}
        foreach ($problem in $semantics.problems) { Write-Output ('PROBLEM ' + $problem) }
        if ($semantics.errorCount -gt 0 -or @($semantics.problems).Count -gt 0) { $semanticFailed = $true }
    }
    if ($Detail) {
        $result = New-RouteAdapter -SourceRoot $SourceRoot -ParserRoot $ParserRoot
        foreach ($span in $result.manifest.spans) {
            Write-Output ('SPAN {0}::{1} src {2}-{3} ({4}L) sha={5} gen@{6}+{7}' -f $span.file, $span.member, $span.sourceFirstLine, $span.sourceLastLine, $span.sourceLines, ([string]$span.sourceSha256).Substring(0, 16), $span.generatedOffset, $span.generatedLength)
        }
        Write-Output ('CONSTS {0} STUBS {1} BOUNDARY-NO-SIGNATURE {2}' -f @($result.manifest.resolvedConsts).Count, @($result.manifest.stubbedMembers).Count, @($result.manifest.boundaryWithoutSignature).Count)
        @($result.manifest.boundary) | Select-Object -First 10 | ForEach-Object { Write-Output ('BOUNDARY ' + $_) }
    }
    if (!$check.ok) { exit 1 }
    if ($semanticFailed) { exit 1 }
    exit 0
}

if (![string]::IsNullOrEmpty($OutDirectory)) {
    if ([string]::IsNullOrEmpty($SourceRoot)) { $SourceRoot = Split-Path -Parent $PSScriptRoot }
    $result = New-RouteAdapter -SourceRoot $SourceRoot
    if (!(Test-Path -LiteralPath $OutDirectory)) { $null = New-Item -ItemType Directory -Path $OutDirectory }
    [IO.File]::WriteAllText((Join-Path $OutDirectory 'RouteAdapter.generated.cs'), $result.text, (New-Object Text.UTF8Encoding($false)))
    $result.manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutDirectory 'route-adapter.manifest.json') -Encoding utf8
    if (!$Quiet) { Write-Output ('ROUTE_ADAPTER spans={0} consts={1} boundary={2} bytes={3}' -f @($result.manifest.spans).Count, @($result.manifest.resolvedConsts).Count, @($result.manifest.boundary).Count, $result.text.Length) }
}
