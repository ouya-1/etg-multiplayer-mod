#requires -Version 7.0
# Source/symbol checks only. No output files or game dependencies.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $root 'tools/test_input_index.ps1')
$script:checks = 0
function Check([bool]$Condition,[string]$Label) {
    if (!$Condition) { throw "FAIL $Label" }
    $script:checks++
    "PASS $Label"
}
function Expect-Error([scriptblock]$Run,[string]$Expected) {
    $message = ''
    try { $null = & $Run } catch { $message = $_.Exception.Message }
    if ($message -notmatch $Expected) { throw "Expected $Expected; got '$message'" }
    $script:checks++
    "PASS $message"
}

$type = 'EtgMultiplayer.EtgMultiplayerPlugin'
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$partial = $index.Compilation.GetTypeByMetadataName($type).DeclaringSyntaxReferences.Length
Check ($partial -gt 2) "real src: $($index.Sources.Count) files, $partial plugin partial declarations"
$whole = Get-TestMember -Index $index -TypeName $type -Kind Method -Name IsCompletePacket -ParameterTypes 'System.Byte[]'
$range = Get-TestMember -Index $index -Id "M:$type.IsCompletePacket(System.Byte[],System.Int32,System.Int32)"
$rescue = Get-TestMember -Index $index -TypeName $type -Kind Property -Name RescueDuration
Check ($whole.Id -cne $range.Id -and $whole.Node.ParameterList.Parameters.Count -eq 1 -and
    $range.Node.ParameterList.Parameters.Count -eq 3) ("precise packet overloads: {0}:{1} ; {2}:{3}" -f
        [IO.Path]::GetFileName($whole.Path),$whole.Line,[IO.Path]::GetFileName($range.Path),$range.Line)
Check ($rescue.Kind -ceq 'Property' -and $rescue.MemberSha256 -cmatch '^[0-9a-f]{64}$' -and
    $rescue.FileSha256 -cmatch '^[0-9a-f]{64}$' -and $rescue.Line -gt 0) ("RescueDuration property with provenance: {0}:{1}" -f [IO.Path]::GetFileName($rescue.Path),$rescue.Line)
Expect-Error { Get-TestMember -Index $index -TypeName $type -Kind Field -Name RescueDuration } 'TEST_INPUT_MISSING F:.*\.RescueDuration matches=0$'
Expect-Error { Get-TestMember -Index $index -TypeName $type -Kind Method -Name IsCompletePacket } 'TEST_INPUT_AMBIGUOUS M:.*\.IsCompletePacket matches=2 declarations=2:'
$files = @(@($whole.Path,$range.Path) | Select-Object -Unique)
$filesOnly = New-TestInputIndex -SourceFiles $files -Defines 'ETGM_DIFFICULTY_OFFLINE_TEST'
Check ($filesOnly.Defines.Count -eq 1 -and
    (Get-TestMember -Index $filesOnly -Id $range.Id).MemberSha256 -ceq $range.MemberSha256) 'explicit files and defines'
Expect-Error { Get-TestMember -Index $filesOnly -Id $whole.Id } 'TEST_INPUT_MISSING M:.*\.IsCompletePacket\(System.Byte\[\]\) matches=0$'

$first = @'
namespace Stage11 {
    public partial class Source {
        private const int A = 17, B = 25;
#if FEATURE
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static int Sum(int a = 0) { return A + B + a; }
#else
        public static int Sum(int a = 0) { return -1; }
#endif
        public static T Echo<T>(T value) { return value; }
        public static void Assign(out int value) { value = 42; }
        public static int Ping() { return 1; }
        public static int Ping(int value) { return value; }
    }
}
'@
$second = @'
namespace Stage11 {
    public partial class Source {
        public static int Sum(byte[] bytes) { return bytes.Length; }
    }
}
namespace Different {
    public class Source { public static int Sum(int a = 0) { return 0; } }
}
public class Outer {
    public class Inner { public static int Method(int value) { return value; } }
}
'@
$s1 = @{ Path='one.cs'; Text=$first }; $s2 = @{ Path='two.cs'; Text=$second }
$virtual = New-TestInputIndex -VirtualSource @($s1,$s2) -Defines FEATURE
$namespaced = Get-TestMember -Index $virtual -TypeName 'Different.Source' -Kind Method -Name Sum -ParameterTypes System.Int32
Check ($namespaced.Id -ceq 'M:Different.Source.Sum(System.Int32)' -and $namespaced.Path -ceq 'two.cs') 'namespace-qualified owner resolves'
Expect-Error { Get-TestMember -Index $virtual -TypeName 'Different+Source' -Kind Method -Name Sum -ParameterTypes System.Int32 } '^TEST_INPUT_MISSING M:Different\.Source\.Sum\(System\.Int32\) matches=0$'
$nested = Get-TestMember -Index $virtual -TypeName 'Outer+Inner' -Kind Method -Name Method -ParameterTypes System.Int32
Check ($nested.Id -ceq 'M:Outer.Inner.Method(System.Int32)' -and $nested.Node.Parent.Identifier.ValueText -ceq 'Inner') 'nested metadata owner resolves to its own declaration'
Expect-Error { Get-TestMember -Index $virtual -TypeName Outer -Kind Method -Name 'Inner.Method' -ParameterTypes System.Int32 } '^TEST_INPUT_MISSING M:Outer\.Inner\.Method\(System\.Int32\) matches=0$'
$moved = New-TestInputIndex -VirtualSource @(@{Path='move/second.cs';Text=$second},@{Path='renamed.cs';Text=$first}) -Defines FEATURE
$ids = @('F:Stage11.Source.B','F:Stage11.Source.A','M:Stage11.Source.Sum(System.Int32)',
    'M:Stage11.Source.Sum(System.Byte[])','F:Stage11.Source.B')
$wrap = @{ Prefix='namespace Stage11 { public static class Projected {'; Suffix='} }'; MemberIds=$ids }
$x = New-TestProjection -Index $virtual @wrap
$y = New-TestProjection -Index $moved @wrap
Check ($x.Sha256 -ceq $y.Sha256 -and $x.Code -ceq $y.Code -and
    $x.Declarations[0].Path -ceq 'one.cs' -and $y.Declarations[0].Path -ceq 'renamed.cs' -and
    $x.Declarations[0].FileSha256 -ceq $y.Declarations[0].FileSha256) 'virtual rename/reorder leaves projected code unchanged, updates provenance'
Check ($x.Declarations.Count -eq 3 -and ($x.Declarations[0].MemberIds -join ',') -ceq 'F:Stage11.Source.B,F:Stage11.Source.A' -and
    ([regex]::Matches($x.Code,'private const int A = 17, B = 25;')).Count -eq 1) 'grouped field emitted once; both IDs kept'
Check ($x.Code.Contains('MethodImplOptions.NoInlining') -and $x.Code.Contains('int a = 0') -and
    $x.CompilerOptions -contains '/define:FEATURE') 'attribute, default argument and define provenance preserved'
Add-Type -TypeDefinition $x.Code -CompilerOptions $x.CompilerOptions
Check (([Stage11.Projected]::Sum([int]0) -eq 42) -and ([Stage11.Projected]::Sum([byte[]]@(1,2)) -eq 2)) 'projected overloads compile/run in-memory as C# 5'
$generic = Get-TestMember -Index $virtual -TypeName Stage11.Source -Kind Method -Name Echo -GenericArity 1 -ParameterTypes (([string][char]96)*2+'0')
$out = Get-TestMember -Index $virtual -TypeName Stage11.Source -Kind Method -Name Assign -ParameterTypes System.Int32 -RefKinds Out
Check ($generic.Source.Contains('Echo<T>') -and $out.Source.Contains('out int')) 'generic arity and out signatures'
$byName = Get-TestMember -Index $virtual -TypeName Stage11.Source -Kind Method -Name Assign
Check ($byName.MemberSha256 -ceq $out.MemberSha256 -and (Get-TestMember -Index $virtual -Id $byName.Id).MemberSha256 -ceq $out.MemberSha256) 'unique name-only method resolves to an exact reusable ID'
$noArgs = Get-TestMember -Index $virtual -TypeName Stage11.Source -Kind Method -Name Ping -ParameterTypes @()
Check ($noArgs.Node.ParameterList.Parameters.Count -eq 0) 'explicit empty signature selects zero parameters in an overload set'
Expect-Error { Get-TestMember -Index $virtual -TypeName Stage11.Source -Kind Method -Name Assign -ParameterTypes System.Int32 -RefKinds Ref } 'TEST_INPUT_MISSING M:Stage11\.Source\.Assign\(System.Int32@\) matches=0$'
$dup = @{ Path='duplicate.cs'; Text='namespace Stage11 { public partial class Source { public static int Sum(int a) { return a; } } }' }
$ambiguous = New-TestInputIndex -VirtualSource @($s1,$s2,$dup) -Defines FEATURE
Expect-Error { Get-TestMember -Index $ambiguous -Id 'M:Stage11.Source.Sum(System.Int32)' } 'TEST_INPUT_AMBIGUOUS M:Stage11\.Source\.Sum\(System.Int32\) matches=2 declarations=2:(?=.*one\.cs:)(?=.*duplicate\.cs:)'
Expect-Error { Get-TestMember -Index $ambiguous -TypeName Stage11.Source -Kind Method -Name Sum -ParameterTypes System.Int32 } 'TEST_INPUT_AMBIGUOUS M:Stage11\.Source\.Sum\(System.Int32\) matches=2 declarations=2:(?=.*one\.cs:)(?=.*duplicate\.cs:)'
"TEST_INPUT_INDEX_SELF PASS checks=$checks diskArtifacts=0"
