param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$source = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerBossDeath.cs'))
$at = $source.IndexOf('LogBoth("boss death show failed:', [StringComparison]::Ordinal)
if ($at -lt 0) { throw 'Death diagnostic missing' }
$end = $source.IndexOf(';', $at)
$statement = $source.Substring($at, $end - $at + 1)
$expression = $statement.Replace('LogBoth(', 'return ')
$expression = $expression.Substring(0, $expression.Length - 2) + ';'
$type = 'DeathDiagnostic' + [Guid]::NewGuid().ToString('N')
$code = @"
using System;
using System.Reflection;
public static class $type {
    public sealed class State { public string guid = "native-wall-guid"; }
    public static string Format(Exception e, object controller) {
        var st = new State(); int token = 42;
        $expression
    }
    public static string OldFormat(Exception e) { return e.Message; }
    public static Exception Failure() {
        try { FailAtNativeEntry(); }
        catch (Exception e) { return new TargetInvocationException(e); }
        throw new Exception("unreachable");
    }
    private static void FailAtNativeEntry() { throw new InvalidOperationException("native-entry-sentinel"); }
}
"@
$compiled = Add-Type -TypeDefinition $code -PassThru | Where-Object Name -EQ $type
$errorObject = $compiled::Failure()
$text = $compiled::Format($errorObject, [object]::new())
$required = @('guid=native-wall-guid', 'controller=System.Object', 'token=42',
    'System.Reflection.TargetInvocationException', 'System.InvalidOperationException',
    'native-entry-sentinel', 'FailAtNativeEntry')
foreach ($value in $required) {
    if (-not $text.Contains($value)) { throw "Missing diagnostic: $value" }
}
if (-not $compiled::Format($errorObject, $null).Contains('controller=missing')) {
    throw 'Missing-controller diagnostic failed'
}
if ($compiled::OldFormat($errorObject).Contains('native-entry-sentinel')) {
    throw 'Old outer-message counterexample was not reproduced'
}
[pscustomobject]@{ status = 'PASS'; checks = 9; nativeUnityExecution = $false
    coverage = 'Actual logging expression; nested exception and stack retained; cleanup not executed' }
