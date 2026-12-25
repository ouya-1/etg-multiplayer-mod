#requires -Version 7.0
# Dot-source for memory-only source indexing. Roslyn runs in PowerShell; no product emit.
function Get-TestInputSha256([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Get-TestInputPlainItem([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force -ErrorAction Stop
    if ($item -isnot [IO.FileSystemInfo]) { throw "Not a filesystem input: $Path" }
    for ($node = $item; $node; $node = $(if ($node -is [IO.DirectoryInfo]) {$node.Parent} else {$node.Directory})) {
        if ($node.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point in test input: $node" }
    }
    $item
}

# Shared with the product build, review candidates, source archives and checkpoints.
# PS7 does not follow directory links without -FollowSymlink. Reject linked files too.
function Get-EtgmSourceFile([string]$SourceDirectory) {
    $dir = Get-TestInputPlainItem $SourceDirectory
    if ($dir -isnot [IO.DirectoryInfo]) { throw "Expected a source directory: $SourceDirectory" }
    $discovered = @(foreach ($file in Get-ChildItem -LiteralPath $dir.FullName -Filter '*.cs' -File -Recurse -Force -ErrorAction Stop) {
        if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point in source: $file" }
        $file
    })
    Sort-EtgmSourceFile $dir.FullName $discovered
}

# T3: a theme changes the physical path, not partial-class initializer order.
function Sort-EtgmSourceFile([string]$Root, [IO.FileInfo[]]$Files) {
    $leaves = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $ordered = [Collections.Generic.SortedDictionary[string,IO.FileInfo]]::new([StringComparer]::Ordinal)
    foreach ($file in $Files) {
        if (!$leaves.Add($file.Name)) { throw "Duplicate source leaf: $($file.Name)" }
        $relative = [IO.Path]::GetRelativePath($Root, $file.FullName).Replace('\','/')
        $key = $relative -creplace '^(Gameplay/ItemsAndOther/)[^/]+/([^/]+)$', '$1$2'
        $ordered.Add($key, $file)
    }
    $ordered.Values
}

function New-TestInputIndex {
    [CmdletBinding(DefaultParameterSetName='Directory')]
    param(
        [Parameter(Mandatory,ParameterSetName='Directory')][string]$SourceDirectory,
        [Parameter(Mandatory,ParameterSetName='Files')][string[]]$SourceFiles,
        [Parameter(Mandatory,ParameterSetName='Virtual')][object[]]$VirtualSource,
        [string[]]$Defines = @(),
        [string[]]$ReferencePath = @()
    )
    foreach ($dll in 'Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') {
        Add-Type -Path (Join-Path $PSHOME $dll) -ErrorAction Stop
    }
    if ($PSCmdlet.ParameterSetName -eq 'Directory') {
        $SourceFiles = @(Get-EtgmSourceFile $SourceDirectory | ForEach-Object FullName)
    }
    foreach ($define in $Defines) {
        if (![Microsoft.CodeAnalysis.CSharp.SyntaxFacts]::IsValidIdentifier($define)) { throw "Invalid C# define: $define" }
    }
    $defs = [string[]]@($Defines | Sort-Object -CaseSensitive -Unique)
    $cancel = [Threading.CancellationToken]::None
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5).WithPreprocessorSymbols($defs)
    $comparer = if ($IsWindows) {[StringComparer]::OrdinalIgnoreCase} else {[StringComparer]::Ordinal}
    $sources = [Collections.Generic.Dictionary[string,object]]::new($comparer)
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $encoding = [Text.UTF8Encoding]::new($false, $true)
    $virtual = $PSCmdlet.ParameterSetName -eq 'Virtual'
    $inputs = if ($virtual) { $VirtualSource } else { $SourceFiles }
    foreach ($inputSource in $inputs) {
        if ($virtual) {
            $path = [string]$inputSource.Path
            if ([string]::IsNullOrWhiteSpace($path) -or $path.Contains([char]0) -or $inputSource.Text -isnot [string]) {
                throw 'VirtualSource requires nonempty Path and string Text.'
            }
            $source = $inputSource.Text
            $bytes = $encoding.GetBytes($source)
        } else {
            $file = Get-TestInputPlainItem $inputSource
            if ($file -isnot [IO.FileInfo] -or $file.Extension -ine '.cs') { throw "Expected a .cs file: $inputSource" }
            $path = $file.FullName
            $bytes = [IO.File]::ReadAllBytes($path)
            $stream = [IO.MemoryStream]::new($bytes, $false)
            try {
                $reader = [IO.StreamReader]::new($stream, $encoding, $true)
                try { $source = $reader.ReadToEnd() } finally { $reader.Dispose() }
            } finally { $stream.Dispose() }
        }
        if ($sources.ContainsKey($path)) { throw "Duplicate test source path: $path" }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options, $path, $null, $cancel)
        foreach ($diagnostic in $tree.GetDiagnostics($cancel)) {
            if ($diagnostic.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Error) {
                throw "TEST_INPUT_SYNTAX $($path): $diagnostic"
            }
        }
        $trees.Add($tree)
        $sources.Add($path, [pscustomobject]@{ Path=$path; Sha256=(Get-TestInputSha256 $bytes) })
    }
    if ($trees.Count -eq 0) { throw 'No C# sources supplied.' }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $refPaths = [Collections.Generic.HashSet[string]]::new($comparer)
    $core = [object].Assembly.Location
    $null = $refPaths.Add($core)
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($core))
    foreach ($path in $ReferencePath) {
        $reference = Get-TestInputPlainItem $path
        if ($reference -isnot [IO.FileInfo]) { throw "Expected metadata file: $path" }
        if ($refPaths.Add($reference.FullName)) {
            $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($reference.FullName))
        }
    }
    # A single symbol model merges partials; unrelated unresolved Unity symbols are not a build failure here.
    [pscustomobject]@{
        Compilation=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('TestInputIndex',$trees,$references)
        Sources=$sources; Defines=$defs; LanguageVersion='5'
    }
}

function Get-TestInputConsumer {
    param($Index, [string[]]$TestDirectories)
    $inputs = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($tree in $Index.Compilation.SyntaxTrees) {
        [void]$inputs.Add([IO.Path]::GetFileName($tree.FilePath))
        foreach ($node in $tree.GetRoot().DescendantNodes()) {
            if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -and $node.Identifier.ValueText -ne 'EtgMultiplayerPlugin') {
                [void]$inputs.Add($node.Identifier.ValueText)
            } elseif ($node.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $node.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin') {
                if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    foreach ($variable in $node.Declaration.Variables) { [void]$inputs.Add($variable.Identifier.ValueText) }
                } elseif ($node.Identifier.ValueText) { [void]$inputs.Add($node.Identifier.ValueText) }
            }
        }
    }
    $references = [regex]'\b[\w]+\.cs\b|(?<=["''.:])\w+(?=["''(])'
    foreach ($directory in $TestDirectories) {
        $root = Get-TestInputPlainItem $directory
        foreach ($file in Get-ChildItem -LiteralPath $root.FullName -Filter 'test_*.ps1' -File -Recurse -Force) {
            if ($file.BaseName -match '(?:^|_)(?:probe|live|authorized|helper|library|e2e)(?:_|$)') { continue }
            $script = Get-TestInputPlainItem $file.FullName
            foreach ($match in $references.Matches([IO.File]::ReadAllText($script.FullName, [Text.Encoding]::UTF8))) {
                if ($inputs.Contains($match.Value)) { $script.FullName; break }
            }
        }
    }
}

function Get-TestMember {
    [CmdletBinding(DefaultParameterSetName='Id')]
    param(
        [Parameter(Mandatory)]$Index,
        [Parameter(Mandatory,ParameterSetName='Id')][string]$Id,
        [Parameter(Mandatory,ParameterSetName='Signature')][string]$TypeName,
        [Parameter(Mandatory,ParameterSetName='Signature')][ValidateSet('Method','Property','Field','Event','NestedType')][string]$Kind,
        [Parameter(Mandatory,ParameterSetName='Signature')][string]$Name,
        # Documentation-ID spelling, e.g. System.Byte[].
        [Parameter(ParameterSetName='Signature')][string[]]$ParameterTypes = @(),
        [Parameter(ParameterSetName='Signature')][ValidateRange(0,255)][int]$GenericArity = 0,
        [ValidateSet('None','Ref','Out')][string[]]$RefKinds
    )
    $signature = $PSCmdlet.ParameterSetName -eq 'Signature'
    if ($signature) {
        if ($GenericArity -and $Kind -ne 'Method') { throw 'GenericArity is for methods; use a T: ID for nested types.' }
        if ($ParameterTypes.Count -and $Kind -notin @('Method','Property')) { throw "$Kind cannot have parameters." }
        if ($PSBoundParameters.ContainsKey('RefKinds') -and $RefKinds.Count -ne $ParameterTypes.Count) {
            throw 'RefKinds must have an entry for each parameter.'
        }
        $prefix = @{ Method='M'; Property='P'; Field='F'; Event='E'; NestedType='T' }[$Kind]
        $Id = $prefix + ':' + $TypeName.Replace('+','.') + '.' + $Name
        if ($GenericArity) { $Id += ([string][char]96 + [char]96 + $GenericArity) }
        if ($ParameterTypes.Count) {
            $parameters = for ($i=0; $i -lt $ParameterTypes.Count; $i++) {
                if ($RefKinds -and $RefKinds[$i] -ne 'None') { $ParameterTypes[$i] + '@' } else { $ParameterTypes[$i] }
            }
            $Id += '(' + ($parameters -join ',') + ')'
        }
    }
    if ($Id -cnotmatch '^[MFPET]:\S+$') { throw "Invalid test member ID: $Id" }
    if ($signature) {
        # Documentation IDs use '.' for both namespaces and nesting; metadata names distinguish them.
        $owner = $Index.Compilation.GetTypeByMetadataName($TypeName)
        if (!$owner) { throw "TEST_INPUT_MISSING $Id matches=0" }
    }
    # Omitted parameters mean name-only lookup. Pass an explicit empty array to select zero arguments.
    $byName = $signature -and $Kind -in @('Method','Property') -and !$PSBoundParameters.ContainsKey('ParameterTypes')
    if ($byName) {
        $filterArity = $PSBoundParameters.ContainsKey('GenericArity')
        $lookup = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers', [type[]]@([string]))
        $symbols = @($lookup.Invoke($owner, [object[]]@($Name)) | Where-Object {
            $_.Name -ceq $Name -and $_.Kind.ToString() -ieq $Kind -and (!$filterArity -or $_.Arity -eq $GenericArity)
        })
    } else {
        $symbols = @([Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId($Id, $Index.Compilation))
    }
    if ($signature) {
        $symbols = @($symbols | Where-Object { [Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($_.ContainingType, $owner) })
        if ($byName -and $symbols.Count -eq 1) {
            $Id = [Microsoft.CodeAnalysis.DocumentationCommentId]::CreateDeclarationId($symbols[0])
        }
    }
    if ($PSBoundParameters.ContainsKey('RefKinds')) {
        $expected = $RefKinds -join ','
        $symbols = @($symbols | Where-Object { (($_.Parameters | ForEach-Object { $_.RefKind.ToString() }) -join ',') -ieq $expected })
    }
    if ($symbols.Count -eq 0) { throw "TEST_INPUT_MISSING $Id matches=0" }
    $locations = @($symbols | ForEach-Object { $_.DeclaringSyntaxReferences })
    if ($symbols.Count -ne 1 -or $locations.Count -ne 1) {
        $where = @($locations | ForEach-Object {
            $span = $_.SyntaxTree.GetLineSpan($_.Span)
            $span.Path + ':' + ($span.StartLinePosition.Line + 1)
        }) -join ', '
        throw "TEST_INPUT_AMBIGUOUS $Id matches=$($symbols.Count) declarations=$($locations.Count): $where"
    }
    $symbol = $symbols[0]
    foreach ($parameter in $symbol.Parameters) {
        if ($parameter.Type.TypeKind -eq [Microsoft.CodeAnalysis.TypeKind]::Error) {
            throw "TEST_INPUT_UNBOUND $Id parameter=$($parameter.Name); provide its metadata reference"
        }
    }
    $node = $locations[0].GetSyntax([Threading.CancellationToken]::None)
    if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) {
        # Return the full grouped declaration, not an individual variable declarator.
        $node = $node.Parent.Parent
    }
    $span = $locations[0].SyntaxTree.GetLineSpan($node.Span)
    $code = $node.ToString()
    [pscustomobject]@{
        Id=$Id; Kind=$symbol.Kind.ToString(); Name=$symbol.Name; Node=$node
        Path=$span.Path; Line=$span.StartLinePosition.Line+1
        Start=$node.Span.Start; Length=$node.Span.Length; Source=$code
        FileSha256=$Index.Sources[$span.Path].Sha256
        MemberSha256=(Get-TestInputSha256 ([Text.Encoding]::UTF8.GetBytes($code)))
    }
}

function New-TestProjection {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Index,
        [Parameter(Mandatory)][string[]]$MemberIds,
        # Caller-supplied fixture shell, usings and explicit external substitutes.
        [string]$Prefix = '',
        [string]$Suffix = ''
    )
    $bySpan = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    $declarations = [Collections.Generic.List[object]]::new()
    $texts = [Collections.Generic.List[string]]::new()
    $texts.Add($Prefix)
    foreach ($id in $MemberIds) {
        $m = Get-TestMember -Index $Index -Id $id
        $key = $m.Path + [char]0 + $m.Start + ':' + $m.Length
        if (!$bySpan.ContainsKey($key)) {
            $record = [pscustomobject]@{
                Path=$m.Path; Line=$m.Line; Start=$m.Start; Length=$m.Length
                FileSha256=$m.FileSha256; MemberSha256=$m.MemberSha256
                MemberIds=[Collections.Generic.List[string]]::new()
            }
            $bySpan.Add($key, $record)
            $declarations.Add($record)
            $texts.Add($m.Source)
        }
        $aliases = $bySpan[$key].MemberIds
        if (!$aliases.Contains($m.Id)) { $aliases.Add($m.Id) }
    }
    $texts.Add($Suffix)
    $code = $texts -join [Environment]::NewLine
    [pscustomobject]@{
        Code=$code
        Sha256=(Get-TestInputSha256 ([Text.Encoding]::UTF8.GetBytes($code)))
        Defines=[string[]]$Index.Defines
        CompilerOptions=[string[]](@('/langversion:5') + @($Index.Defines | ForEach-Object { '/define:' + $_ }))
        Declarations=$declarations.ToArray()
    }
}
