#requires -Version 7
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
param([switch]$HarnessOnly)
function Invoke-P2Fixture($source,[string[]]$files,[string]$entry,[switch]$WarningsAreErrors) {
    $parse=[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
    $trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(
        [CSharpSyntaxTree]::ParseText($source,$parse)
        foreach($file in $files){[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file),$parse,$file)}
    )
    $refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
        foreach($file in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)|Sort-Object -Unique)){
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file)
        }
    )
    $options=[CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithMainTypeName($entry)
    if($WarningsAreErrors){$options=$options.WithGeneralDiagnosticOption([Microsoft.CodeAnalysis.ReportDiagnostic]::Error)}
    $job=[CSharpCompilation]::Create('P2Fixture_'+[Guid]::NewGuid().ToString('N'),$trees,$refs,$options)
    $stream=[IO.MemoryStream]::new()
    try {
        $emit=$job.Emit($stream)
        if(!$emit.Success){throw (($emit.Diagnostics|Where-Object Severity -eq Error) -join [Environment]::NewLine)}
        $result=[Reflection.Assembly]::Load($stream.ToArray()).EntryPoint.Invoke($null,$null)
        if($null -ne $result -and $result -ne 0){throw "$entry exited $result"}
    } finally {$stream.Dispose()}
}
# Historical track tests freeze whole members. Normalize only the explicitly listed
# caller edits, after checking their real Core bodies. Never compile this comparison
# text as the test subject. Each live edit must occur exactly once in its partial.
function ConvertFrom-TrackCallerMoves([string]$Source,[string]$Moves) {
    $lf=[string][char]10
    $s=$Source.Replace([string][char]13,'')
    foreach($move in ($Moves.Replace([string][char]13,'') -csplit '(?m)^@@\n')) {
        $lines=$move.TrimEnd([char]10).Split([char]10) -creplace '^=$',' '
        $actual=$lf+(@($lines | Where-Object { $_[0] -in '+',' ' } | ForEach-Object { $_.Substring(1) }) -join $lf)+$lf
        $prior=$lf+(@($lines | Where-Object { $_[0] -in '-',' ' } | ForEach-Object { $_.Substring(1) }) -join $lf)+$lf
        $at=$s.IndexOf($actual,[StringComparison]::Ordinal)
        if ($at -lt 0 -or $at -ne $s.LastIndexOf($actual,[StringComparison]::Ordinal)) {throw "Missing/ambiguous Phase 2 caller: $($actual.Trim())"}
        $s=$s.Remove($at,$actual.Length).Insert($at,$prior)
    }
    $s
}
function Assert-TrackCoreBodies($index,[string]$type,[hashtable]$bodies) {
    foreach($name in $bodies.Keys) {
        $m=Get-TestMember -Index $index -TypeName $type -Kind Method -Name $name
        if (($m.Node.Body.DescendantTokens().Text -join '') -cne ('{'+($bodies[$name] -replace '\s','')+'}')) {throw "$type.$name changed its delegated operation"}
    }
}
