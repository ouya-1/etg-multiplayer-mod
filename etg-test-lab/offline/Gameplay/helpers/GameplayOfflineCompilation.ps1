#requires -Version 7.0
# Offline Track H2. The four suites dot-source only the shared input/compiler helpers.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../../tools/test_input_index.ps1')

function Get-H2UnitIndex([string]$SourceDirectory) {
    $files = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in Get-EtgmSourceFile $SourceDirectory) {
        $files.Add($file.Name, $file.FullName) # Reject ambiguous leaf names; get_Item rejects missing ones.
    }
    $files
}

# The historical Goop fixtures inline the plugin/state and project the actual owner members.
# Pull only called commands/views and their transitive, same-owner declarations;
# unrelated native hooks have no implementation in these memory-only fixtures.
function Get-H2GoopUnitMembers($Index, [string]$Unit, [switch]$NamespaceTypes) {
    $path = $Index.get_Item("EtgMultiplayer$Unit.cs")
    $opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $opt).GetRoot()
    if ($root.ContainsDiagnostics -or $root.Members[0].Members.Count -ne 1) { throw "Invalid fixture input: $path" }
    if ($NamespaceTypes) { return $root.Members[0].Members }
    $root.Members[0].Members[0].Members
}
function Get-H2GoopCoreMembers($Index, [string]$Name, [string]$Receiver, [string]$Uses) {
    $owner = @(Get-H2GoopUnitMembers $Index $Name -NamespaceTypes:($Name -ceq 'GoopRepairWatermarkCore') |
        Where-Object { $_.Identifier.ValueText -ceq $Name })
    if ($owner.Count -ne 1) { throw "Missing or ambiguous $Name" }
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($hit in [regex]::Matches($Uses, "\b$Receiver\s*\.\s*(\w+)")) {
        [void]$names.Add($hit.Groups[1].Value)
    }
    $keep = [Collections.Generic.HashSet[int]]::new()
    do {
        $before = $keep.Count
        foreach ($member in $owner[0].Members) {
            $ids = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $member.Declaration.Variables.Identifier.ValueText
            } else { $member.Identifier.ValueText }
            foreach ($id in $ids) {
                if ($names.Contains($id) -and $keep.Add($member.SpanStart)) {
                    foreach ($token in $member.DescendantTokens()) { [void]$names.Add($token.ValueText) }
                }
            }
        }
    } while ($keep.Count -ne $before)
    if (!$keep.Count) { throw "No uses of $Name" }
    foreach ($member in $owner[0].Members) {
        # Caller-side aliases can also depend on the owner's shared timing constants.
        if ($keep.Contains($member.SpanStart) -or
            ($member.Modifiers.Text -ccontains 'const' -and $member.Modifiers.Text -ccontains 'internal')) { $member.ToString() }
    }
}
function Get-H2GoopCores($Index, [string]$Uses) {
    $receivers = [ordered]@{ GoopCaptureReplayCore='Capture'; GoopRepairWatermarkCore='(?:Repair|repair)' }
    foreach ($entry in $receivers.GetEnumerator()) {
        "private sealed class $($entry.Key) {"
        Get-H2GoopCoreMembers $Index $entry.Key $entry.Value $Uses
        '}'
    }
}

# Keep separate source units, /langversion:5, /optimize+ and Framework 4.x references.
# Emit only to memory and execute in this suite's isolated PowerShell 7 process.
function Invoke-H2Fixture([string]$Name, [string]$Fixture, [string[]]$Units, [switch]$Library) {
    foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
        Add-Type -Path (Join-Path $PSHOME "$dll.dll")
    }
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Fixture, $parse, "$Name.cs")
        foreach ($unit in $Units) {
            $path = (Get-TestInputPlainItem $unit).FullName
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $parse, $path)
        }
    )
    $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    if (!(Test-Path -LiteralPath $fw)) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($file in 'mscorlib.dll','System.dll','System.Core.dll') {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $fw $file))
    })
    $kind = if ($Library) { 'DynamicallyLinkedLibrary' } else { 'ConsoleApplication' }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new($kind).WithOptimizationLevel('Release')
    $program = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($Name, $trees, $refs, $options)
    $image = [IO.MemoryStream]::new()
    try {
        $result = $program.Emit($image)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine) }
        $assembly = [Reflection.Assembly]::Load($image.ToArray())
    } finally { $image.Dispose() }

    # Finish compiler cleanup before starting the fixture. Never collect or
    # subtract anything inside the original warmups or measured loops.
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()
    [GC]::Collect()
    if ($Library) {
        $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)::Run()
    } else {
        $status = $assembly.EntryPoint.Invoke($null,$null)
        if ($status -ne 0) { throw "$Name test exit $status" }
    }
}
