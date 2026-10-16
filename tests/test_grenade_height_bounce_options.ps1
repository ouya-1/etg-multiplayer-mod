#requires -Version 7.0
# #43 offline: only the wrapper's own rules and the evidence serializer round-trip. No game, no
# native acceptance, no offline gunId binding.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith(([IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'), [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $Out)) { throw 'Options output must be a fresh build child.' }
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Output has a reparse ancestor.'
    }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$checks = [Collections.Generic.List[object]]::new()
function Check([bool]$Ok, [string]$Name) {
    $checks.Add(@{ name = $Name; passed = $Ok })
    if (-not $Ok) { throw "FAIL $Name" }
    "PASS $Name"
}
foreach ($name in @('test_grenade_height_bounce_native.ps1', 'run_real_play_probe.ps1')) {
    $tokens = $null; $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name), [ref]$tokens, [ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if ($name -eq 'test_grenade_height_bounce_native.ps1') {
        $parameters = @($ast.ParamBlock.Parameters | ForEach-Object { $_.Name.VariablePath.UserPath })
        Check (@('ProductPath', 'Out', 'Measurement', 'Throws', 'Seconds' | Where-Object { $_ -notin $parameters }).Count -eq 0) 'fixed public command parameters'
    }
}
$record = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'projectile-instances/grenade-height-bounce.json') -Raw | ConvertFrom-Json
Check ($record.issue_id -eq 43 -and $record.native_entry.admitted -and $record.native_entry.instance -ceq 'grenade-height-bounce') 'independent instance admission identity'
Check ($record.runtime_discovery_required -eq $true -and $record.native_entry.status -ceq 'wired_not_run') 'honest runtime-discovery and wired-not-run status'
Check ($null -eq $record.config_identity.gunId -and $null -eq $record.native_entry.gunId) 'no offline gunId is bound in the record'
Check ($record.native_status -ceq 'wired_not_run' -and $record.performance_status -ceq 'not_run' -and $record.close_eligible -eq $false) 'the entry publishes implemented-and-wired-but-not-run status'
$refused = $false
try {
    & (Join-Path $PSScriptRoot 'test_grenade_height_bounce_native.ps1') -ProductPath 'not-read.dll' `
        -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Throws 1
} catch { $refused = $_.Exception.Message -ceq 'Performance requires overlapping grenade throws.' }
Check ($refused -and -not (Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-throw Performance refused before output or product access'
# The runner must admit the new instance and freeze its own source, without disturbing a sibling.
$runner = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check ($runner.Contains("'grenade-height-bounce'")) 'the runner admits the grenade-height-bounce instance id'
Check ($runner.Contains('RealPlayGrenadeInstance.cs')) 'the runner freezes the grenade instance source'
Check ($runner.Contains('RealPlayBoomerangInstance.cs')) 'the sibling boomerang entry is still frozen and compiled'
# The worktree's parent is not the game install, so the real managed assemblies are located by
# walking up from the project until a sibling EtG_Data/Managed is found on the main checkout.
$game = Split-Path $project -Parent
$managed = Join-Path $game 'EtG_Data/Managed'
if (-not (Test-Path -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll'))) {
    $probe = [IO.DirectoryInfo]::new($project)
    while ($null -ne $probe -and -not (Test-Path -LiteralPath (Join-Path $probe.FullName 'EtG_Data/Managed/Assembly-CSharp.dll'))) {
        $probe = $probe.Parent
    }
    if ($null -eq $probe) { throw 'Could not locate the real game managed assemblies for the offline evidence harness.' }
    $managed = Join-Path $probe.FullName 'EtG_Data/Managed'
}
$source = Join-Path $Out 'GrenadeEvidenceCheck.cs'
$exe = Join-Path $Out 'GrenadeEvidenceCheck.exe'
$module = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayGrenadeInstance.cs'))
$plainStart = $module.IndexOf('    private static fsData GrenadePlainJson(')
$plainEnd = $module.IndexOf('    private void WriteGrenadeEvidence()', $plainStart)
if ($plainStart -lt 0 -or $plainEnd -lt $plainStart) { throw 'Plain evidence serializer method not found.' }
$plainMethod = $module.Substring($plainStart, $plainEnd - $plainStart)
$code = @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FullSerializer;
internal static class GrenadeEvidenceCheck {
__PLAIN_METHOD__
    static string managed;
    static int Main(string[] args) {
        managed=args[0];
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string path=Path.Combine(managed,new AssemblyName(request.Name).Name+".dll");
            return File.Exists(path)?Assembly.LoadFrom(path):null;
        };
        return Run();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Run() {
        var bounce=new Dictionary<string,object>{{"ordinal",0},{"height",1.25f},{"zBefore",-3f},{"zAfter",3f},
            {"lastVelocity",new float[]{0f,1f}},{"rigidVelocity",new float[]{0f,4f}}};
        var evidence=new Dictionary<string,object>{{"issue",43},{"instanceId","grenade-height-bounce"},{"validated",true},
            {"shots",new List<Dictionary<string,object>>{new Dictionary<string,object>{{"ordinal",0},{"worldId",43u},
                {"bouncesDetail",new List<Dictionary<string,object>>{bounce}}}}}};
        fsData data; fsResult result=new fsSerializer().TrySerialize(evidence,out data);
        if(result.Failed)throw new Exception(result.FormattedMessages);
        string json=fsJsonPrinter.PrettyJson(GrenadePlainJson(data));
        Console.WriteLine(json);
        fsData parsed=fsJsonParser.Parse(json);
        if(!parsed.IsDictionary||!parsed.AsDictionary.ContainsKey("issue")||!parsed.AsDictionary.ContainsKey("shots"))return 1;
        if(!parsed.AsDictionary["issue"].IsInt64 || parsed.AsDictionary["issue"].AsInt64!=43
            || !parsed.AsDictionary["shots"].IsList
            || !parsed.AsDictionary["shots"].AsList[0].AsDictionary["bouncesDetail"].IsList
            || parsed.AsDictionary["shots"].AsList[0].AsDictionary["bouncesDetail"].AsList[0].AsDictionary["height"].AsDouble!=1.25
            || !parsed.AsDictionary["shots"].AsList[0].AsDictionary["bouncesDetail"].AsList[0].AsDictionary["lastVelocity"].IsList)return 2;
        Console.WriteLine("PASS actual extracted plain-JSON serializer preserves scalar issue and nested bounce velocity array");
        return 0;
    }
}
'@
$code = $code.Replace('__PLAIN_METHOD__', $plainMethod)
[IO.File]::WriteAllText($source, $code)
$beforeBytes = 0
try {
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -noconfig -codepage:65001 -langversion:5 -target:exe `
        "-out:$exe" "-r:$managed\Assembly-CSharp.dll" "-r:$managed\Assembly-CSharp-firstpass.dll" `
        "-r:$managed\UnityEngine.dll" "-r:$managed\UnityEngine.CoreModule.dll" `
        "-r:$managed\UnityEngine.PhysicsModule.dll" "-r:$managed\UnityEngine.Physics2DModule.dll" `
        "-r:$managed\UnityEngine.JSONSerializeModule.dll" $source 2>&1 | Tee-Object -FilePath (Join-Path $Out 'compile-raw.txt')
    Check ($LASTEXITCODE -eq 0) 'actual FullSerializer evidence harness compiles'
    & $exe $managed 2>&1 | Tee-Object -FilePath (Join-Path $Out 'serialization-raw.txt')
    Check ($LASTEXITCODE -eq 0) 'actual FullSerializer evidence harness exits zero'
} finally {
    $generated = @($source, $exe) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf }
    $beforeBytes = [long](($generated | Get-Item | Measure-Object Length -Sum).Sum)
    foreach ($path in $generated) {
        if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse generated options output' }
        Remove-Item -LiteralPath $path -Force
    }
    @{ beforeBytes = $beforeBytes; afterBytes = 0; scope = 'unused generated evidence harness C# and EXE'; gameLaunched = $false } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Out 'cleanup.json') -Encoding utf8
}
$result = @{ kind = 'offline-options-and-serialization-only'; checks = $checks; gameLaunched = $false
    nativeAcceptance = $false; generatedCleanupBeforeBytes = $beforeBytes; generatedCleanupAfterBytes = 0 }
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
$result | ConvertTo-Json -Depth 8
