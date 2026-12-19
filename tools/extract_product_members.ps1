param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory,ParameterSetName='Extract')][string]$Out,
    [Parameter(Mandatory,ParameterSetName='Extract')][hashtable]$Members,
    [Parameter(ParameterSetName='Extract')][string[]]$Usings = @(),
    [Parameter(Mandatory,ParameterSetName='Domain')][string]$Domain,
    [Parameter(ParameterSetName='Domain')][switch]$PathsOnly,
    [Parameter(ParameterSetName='Domain')]
    [ValidatePattern('^(?:[A-Za-z_][A-Za-z_0-9]*\.)+[A-Za-z_][A-Za-z_0-9]*$')]
    [string]$TypeName,
    [Parameter(ParameterSetName='Domain')]
    [ValidatePattern('^EtgMultiplayer[A-Za-z_0-9]+\.cs$')]
    [string]$TypeFile
)
$ErrorActionPreference = 'Stop'
$roslyn = $PSHOME
foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Add-Type -Path (Join-Path $roslyn "$name.dll")
}
# Only the six split partials, never an open-ended prefix glob (e.g. GoopWire).
# A standalone pre-split input or pinned control still consists of its original file.
$parts = @{
    Environment = 'EnvironmentRequests','EnvironmentNativeHooks','EnvironmentIdentityIndex','EnvironmentSceneObjects','EnvironmentReplayViews'
    Weapons = 'WeaponDescriptorWire','WeaponRemoteOperation','WeaponRemoteVisual','WeaponNativeVfx','WeaponReloadScene','WeaponLifeOrb'
    ActiveEffects = 'ActiveEffectAuthority','ActiveEffectProtocol','ActiveEffectNativeHooks','ActiveEffectWorld','ActiveEffectFeedback'
    Goop = 'GoopDefinitionsSync','GoopCaptureHooks','GoopLiveJournal','GoopReplayApply','GoopRecovery'
    Projectiles = 'ProjectileNativeCapture','ProjectileTrapBridge','ProjectileSnapshotRoute','ProjectileReplicaLifecycle','ProjectileBirthRuntime'
    Currency = 'CurrencyClaims','CurrencyWorldView','CurrencyAnnounceRuntime','CurrencyBaseline','CurrencyDurability','CurrencyPacketAdapters'
}
# Index only the supplied tree: a pinned control must never fall back to today's src.
$byLeaf = @{}
foreach ($item in Get-ChildItem -LiteralPath $Source -Filter '*.cs' -File -Recurse -Force) {
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Not a plain source file: $item" }
    if ($byLeaf.ContainsKey($item.Name)) { throw "Ambiguous source leaf: $($byLeaf[$item.Name]) and $item" }
    $byLeaf[$item.Name] = $item.FullName
}
function Domain-Paths([string]$File) {
    if (!$byLeaf.ContainsKey($File)) { throw "Expected one $File in $Source, found 0" }
    $key = $File -creplace '^EtgMultiplayer(\w+)\.cs$', '$1'
    $siblings = @(foreach ($part in $parts[$key]) { "EtgMultiplayer$part.cs" })
    $missing = @($siblings | Where-Object { !$byLeaf.ContainsKey($_) })
    if ($missing.Count -and $missing.Count -ne $siblings.Count) {
        throw "Incomplete split domain: $File missing $($missing -join ', ')"
    }
    $byLeaf[$File]
    if (!$missing.Count) { foreach ($leaf in $siblings) { $byLeaf[$leaf] } }
}

# Walk namespace blocks, not class bodies. A nested type is not a namespace-level declaration.
function Get-DomainType($Container, [string]$Namespace = '') {
    foreach ($member in $Container.Members) {
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax]) {
            $local = ($member.Name.DescendantTokens() | ForEach-Object { $_.ValueText }) -join ''
            $qualified = if ($Namespace) { "$Namespace.$local" } else { $local }
            Get-DomainType $member $qualified
        } elseif ($Namespace -and
            ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -or
             $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.DelegateDeclarationSyntax])) {
            $arity = 0
            if (($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -or
                 $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.DelegateDeclarationSyntax]) -and
                $null -ne $member.TypeParameterList) {
                $arity = $member.TypeParameterList.Parameters.Count
            }
            [pscustomobject]@{ Name = "$Namespace.$($member.Identifier.ValueText)"; Arity = $arity; Node = $member }
        }
    }
}

if ($PSCmdlet.ParameterSetName -eq 'Domain') {
    if (!$parts.ContainsKey($Domain)) { throw "Unknown product domain: $Domain" }
    if ($TypeFile -and !$TypeName) { throw '-TypeFile requires -TypeName' }
    if ($PathsOnly -and ($TypeName -or $TypeFile)) { throw '-PathsOnly cannot select a type' }
    $paths = @(Domain-Paths "EtgMultiplayer$Domain.cs")
    if ($PathsOnly) { return $paths }
    if ($TypeFile) {
        $paths = @($paths | Where-Object { [IO.Path]::GetFileName($_) -ceq $TypeFile })
        if ($paths.Count -ne 1) { throw "Expected one domain file: $Domain / $TypeFile; found $($paths.Count)" }
    }

    # Exact type selection is additive. Return its original declaration text;
    # callers project the required namespace, imports, and dependencies.
    if ($TypeName) {
        $named = @(foreach ($path in $paths) {
            $text = [IO.File]::ReadAllText($path)
            $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $null, $path)
            $root = $tree.GetRoot()
            if ($root.ContainsDiagnostics) { throw "Invalid C# input: $path" }
            Get-DomainType $root | Where-Object { $_.Name -ceq $TypeName }
        })
        # This selector names arity-zero declarations only; a generic homonym
        # cannot hide or stand in for the non-generic declaration.
        $selected = @($named | Where-Object { $_.Arity -eq 0 })
        if (!$selected.Count -and $named.Count) {
            throw "Generic type selection is not supported: $Domain / $TypeName"
        }
        if ($selected.Count -ne 1) {
            $where = @($selected | ForEach-Object { $_.Node.GetLocation().SourceTree.FilePath }) -join ', '
            throw "Expected one namespace-level type: $Domain / $TypeName; found $($selected.Count). $where"
        }
        return $selected[0].Node.ToFullString()
    }

    # Legacy span readers still receive one merged plugin declaration. An
    # independent sibling is not a plugin body; opt in with -TypeName to read it.
    $bodies = foreach ($path in $paths) {
        $text = [IO.File]::ReadAllText($path)
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
        $root = $tree.GetRoot()
        if ($root.ContainsDiagnostics) { throw "Invalid C# input: $path" }
        # Materialize the original shallow Members.Members sequence: do not
        # recurse into namespaces or apply the exact selector's name rules here.
        $shallowMembers = @(foreach ($container in $root.Members) {
            if ($container.PSObject.Properties['Members']) { $container.Members }
        })
        $plugin = @($shallowMembers | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
        if (!$plugin.Count -and $path -ne $paths[0] -and $shallowMembers.Count) { continue }
        if ($plugin.Count -ne 1) { throw "Expected one plugin host: $path" }
        $start = $plugin[0].OpenBraceToken.Span.End
        $end = $plugin[0].CloseBraceToken.Span.Start
        if ($path -eq $paths[0]) {
            $prefix = $text.Substring(0, $start)
            $suffix = $text.Substring($end)
        }
        $text.Substring($start, $end - $start)
    }
    return $prefix + ($bodies -join [Environment]::NewLine) + $suffix
}
if (Test-Path -LiteralPath $Out) { throw "Extraction target exists: $Out" }
$declarations = [Collections.Generic.List[string]]::new()
$identity = @()
foreach ($file in ($Members.Keys | Sort-Object)) {
    $seenNodes = [Collections.Generic.HashSet[string]]::new()
    $candidates = foreach ($path in Domain-Paths $file) {
        $text = [IO.File]::ReadAllText($path)
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $null, $path)
        $tree.GetRoot().Members.Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
        } | ForEach-Object { $_.Members }
    }
    foreach ($name in $Members[$file]) {
        $optional = $name.StartsWith('?')
        $name = $name.TrimStart('?')
        $nodes = @($candidates | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name)) -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
        })
        if ($optional -and $nodes.Count -eq 0) { continue }
        if ($nodes.Count -eq 0) { throw "Expected one product member: $file $name; found 0" }
        foreach ($node in $nodes) {
        $tree = $node.GetLocation().SourceTree
        $path = $tree.FilePath
        $nodeKey = "$($path):$($node.FullSpan.Start):$($node.FullSpan.Length)"
        if (-not $seenNodes.Add($nodeKey)) { continue }
        $declarations.Add($node.ToFullString())
        $identity += [ordered]@{
            source = $path
            member = $name; start = $node.FullSpan.Start; length = $node.FullSpan.Length
            firstLine = $tree.GetLineSpan($node.Span).StartLinePosition.Line + 1
        }
        }
    }
}
foreach ($namespace in $Usings) {
    if ($namespace -notmatch '^[A-Za-z_][A-Za-z0-9_.]*$') { throw "Invalid namespace: $namespace" }
}
$imports = ($Usings | ForEach-Object { "using $_;`n" }) -join ''
$generated = $imports + "using System;`nusing System.Collections.Generic;`nusing System.Text;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($declarations -join "`n") + "`n} }`n"
[IO.File]::WriteAllText($Out, $generated, [Text.UTF8Encoding]::new($false))
[ordered]@{
    note = 'Unmodified Roslyn member spans from current product source; native object boundaries supplied by fixture.'
    members = $identity
    output = @{ path = $Out }
    extractor = @{ path = $PSCommandPath }
    parser = @(Get-ChildItem -LiteralPath $roslyn -Filter 'Microsoft.CodeAnalysis*.dll' |
        ForEach-Object { @{ path = $_.FullName } })
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$Out.identity.json" -Encoding utf8
