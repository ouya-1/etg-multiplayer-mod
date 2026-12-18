#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
# #2904: compile only the real prefix and a probe for Unity null / live role reads, in memory.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$path = 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerClientItemAuthority.cs'
$baseline = '6ff46b50b82ef087f1e2825ac5c23fb5f4532dbd'
$before = (git --no-optional-locks -C $root show ($baseline + ':' + $path)) -join [char]10
if ($LASTEXITCODE) { throw "Cannot read #2904 baseline: $path" }
$after = [IO.File]::ReadAllText((Join-Path $root $path))
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Parse([string]$source) {
    $tree = [CSharpSyntaxTree]::ParseText($source, $options)
    $errors = @($tree.GetDiagnostics().Where({ $_.Severity -eq 'Error' }))
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree.GetRoot()
}

$ns = (Parse $after).Members[0]
$stub = @($ns.Members.Where({ $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' }))
$rule = @($ns.Members.Where({ $_.Identifier.Text -ceq 'ClientItemAuthority' }))
if ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $stub.Count -ne 1 -or $rule.Count -ne 1 -or
    $stub[0].Members.Count -ne 1 -or $rule[0].Modifiers.ToString() -cne 'internal static') {
    throw 'Expected a standalone rule and only the Harmony stub in the plugin partial'
}
$m = $stub[0].Members[0]
if ($m.Identifier.Text -cne 'ClientItemAuthorityPrefix' -or $m.Modifiers.ToString() -cne 'private static' -or
    $m.ReturnType.ToString() -cne 'bool' -or $m.ParameterList.Parameters.Count -ne 0 -or
    @($m.DescendantNodes().Where({ $_ -is [InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'ClientItemAuthority.AllowNativeEffect' })).Count -ne 1) {
    throw 'Harmony prefix signature or delegation changed'
}

function Check-Pair($file, $target, $postfix) {
    $unit = Parse ([IO.File]::ReadAllText((Join-Path $root $file)))
    $calls = @($unit.DescendantNodes().Where({ $_ -is [InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'harmony.Patch' -and $_.ArgumentList.Arguments[0].ToString() -ceq $target }))
    if ($calls.Count -ne 1) { throw "Expected one registration for $target" }
    $argsText = $calls[0].ArgumentList.ToString() -replace '\s',''
    $expected = '(' + $target + ',prefix:newHarmonyMethod(hooks,"ClientItemAuthorityPrefix"),postfix:newHarmonyMethod(hooks,"' + $postfix + '"))'
    if ($argsText -cne $expected) { throw "Changed prefix/postfix for $target" }
}
Check-Pair 'src/Gameplay/Combat/EtgMultiplayerMasteryOrbitalAndHitHooks.cs' 'appliesGoopHit' 'ClientAppliesGoopDoerPostfix'
Check-Pair 'src/Gameplay/ItemsAndOther/Quest/EtgMultiplayerMasteryActiveItemHooks.cs' 'radialSlowInterfaceDo' 'ClientRadialSlowInterfacePostfix'

$probe = @'
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin current, next;
        private static string reads;
        private bool destroyed, client, started;
        private static EtgMultiplayerPlugin Instance { get { reads += "I"; return current; } }
        private bool IsClient
        {
            get
            {
                reads += "C";
                if (!object.ReferenceEquals(next, null)) { current = next; next = null; }
                return client;
            }
        }
        private bool sessionStarted { get { reads += "S"; return started; } }
        public static bool operator ==(EtgMultiplayerPlugin a, EtgMultiplayerPlugin b)
        {
            reads += "N";
            if (object.ReferenceEquals(a,null)) return object.ReferenceEquals(b,null) || b.destroyed;
            if (object.ReferenceEquals(b,null)) return a.destroyed;
            return object.ReferenceEquals(a,b);
        }
        public static bool operator !=(EtgMultiplayerPlugin a, EtgMultiplayerPlugin b) { return !(a == b); }
        public override bool Equals(object o) { return object.ReferenceEquals(this,o); }
        public override int GetHashCode() { return base.GetHashCode(); }
        private static int Check(string name, bool expect, string order)
        {
            reads = "";
            bool actual = ClientItemAuthorityPrefix();
            if (actual != expect || reads != order)
                throw new System.Exception(name + ": result=" + actual + " reads=" + reads);
            return 1;
        }
        public static int Verify()
        {
            current = next = null;
            int count = Check("missing", true, "IN");
            current = new EtgMultiplayerPlugin { destroyed=true, client=true, started=true };
            count += Check("destroyed active client", true, "IN");
            current = new EtgMultiplayerPlugin();
            count += Check("idle", true, "INC");
            current.started = true;
            count += Check("host in session", true, "INC");
            current.client = true;
            count += Check("client in session", false, "INCS");
            current.started = false;
            count += Check("client out of session", true, "INCS");
            current.started = true;
            next = new EtgMultiplayerPlugin();
            count += Check("original instance despite replacement", false, "INCS");
            count += Check("replacement visible on next hook", true, "INC");
            return count;
        }
    }
}
'@
$baseUnit = ($before + [Environment]::NewLine + $probe).Replace('namespace EtgMultiplayer', 'namespace W701Baseline')
$source = $baseUnit + [Environment]::NewLine + $after + [Environment]::NewLine + $probe
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
$old = [W701Baseline.EtgMultiplayerPlugin]::Verify()
$new = [EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
if ($old -ne 8 -or $new -ne $old) { throw "Case count: baseline=$old candidate=$new" }
"T3-P3-W7-01 PASS: $old baseline + $new candidate result/read-order cases; 2 Harmony registration pairs, unchanged prefix ABI; C#5 in memory."
