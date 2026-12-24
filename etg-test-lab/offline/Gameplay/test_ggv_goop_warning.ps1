#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$compatPath = Join-Path $root 'src/Runtime/EtgMultiplayerThirdPartyCompatibility.cs'
$modPath = Join-Path $root 'src/Runtime/EtgMultiplayerMod.cs'
$compat = [IO.File]::ReadAllText($compatPath)
$mod = [IO.File]::ReadAllText($modPath)

if ($mod -notmatch '(?s)BindStartupConfig\(\);\s*StartThirdPartyCompatibilityDiagnostics\(\);\s*InitRoomVisibilityDiagnostics\(\);') {
    throw 'GGV diagnostics are not scheduled during startup.'
}
if ($compat -notmatch 'yield return null;' -or $compat -notmatch 'StartCoroutine\(ReportGungeonGoVroomConfiguration') {
    throw 'GGV diagnostics are not deferred out of plugin Awake.'
}
if ($compat -match '(?m)^\s*(private|internal|public)\s+void\s+Update\s*\(') {
    throw 'GGV diagnostics added a per-frame Update entry point.'
}
if ($compat -notmatch 'does not change GGV configuration') {
    throw 'GGV warning does not state the no-mutation boundary.'
}

$start = $compat.IndexOf('    internal static class GungeonGoVroomCompatibility', [StringComparison]::Ordinal)
$stop = $compat.IndexOf('    public partial class EtgMultiplayerPlugin', $start, [StringComparison]::Ordinal)
if ($start -lt 0 -or $stop -le $start) { throw 'GGV compatibility helper projection missing.' }
$helper = $compat.Substring($start, $stop - $start)

$fixture = @"
using System;
using System.Reflection;
using System.Reflection.Emit;
namespace EtgMultiplayer
{
$helper
    internal static class TestMain
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static Assembly MakeConfig(string fieldType, object value)
        {
            AssemblyName name = new AssemblyName("GgvConfigFixture" + Guid.NewGuid().ToString("N"));
            AssemblyBuilder assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
            ModuleBuilder module = assembly.DefineDynamicModule(name.Name);
            TypeBuilder type = module.DefineType("GGV.GGVConfig", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
            Type field = fieldType == "bool" ? typeof(bool) : typeof(int);
            FieldBuilder option = type.DefineField("OPT_GOOP", field, FieldAttributes.Public | FieldAttributes.Static);
            Type created = type.CreateType();
            created.GetField("OPT_GOOP").SetValue(null, value);
            return assembly;
        }

        public static int Main()
        {
            Check(GungeonGoVroomCompatibility.ReadOptimizeGoopUpdates(MakeConfig("bool", true)) == true,
                "enabled GGV option not detected");
            Check(GungeonGoVroomCompatibility.ReadOptimizeGoopUpdates(MakeConfig("bool", false)) == false,
                "disabled GGV option not detected");
            Check(GungeonGoVroomCompatibility.ReadOptimizeGoopUpdates(MakeConfig("int", 1)) == null,
                "wrong option ABI was accepted");
            Check(GungeonGoVroomCompatibility.ReadOptimizeGoopUpdates(typeof(TestMain).Assembly) == null,
                "unrelated assembly was treated as GGV");
            Console.WriteLine("PASS GGV one-shot config read: enabled/disabled/ABI negative controls");
            return 0;
        }
    }
}
"@

$temp = Join-Path ([IO.Path]::GetTempPath()) ('etgm-ggv-warning-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($temp) | Out-Null
try {
    $source = Join-Path $temp 'GgvWarningFixture.cs'
    $exe = Join-Path $temp 'GgvWarningFixture.exe'
    [IO.File]::WriteAllText($source, $fixture, [Text.UTF8Encoding]::new($true))
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /target:exe `
        /r:System.dll "/out:$exe" $source
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $exe
    exit $LASTEXITCODE
}
finally {
    if (Test-Path -LiteralPath $temp) { [IO.Directory]::Delete($temp, $true) }
}
