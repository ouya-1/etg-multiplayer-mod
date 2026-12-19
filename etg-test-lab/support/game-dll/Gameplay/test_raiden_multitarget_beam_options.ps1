#requires -Version 7.0
# #46 offline: only the wrapper's own rules and the evidence serializer round-trip. No game, no
# native acceptance, no offline gunId or prefab binding.
#
# The ticket forbids pretending there is a projectile to count. So the same round-trip is run twice:
# once with the real per-bone geometry shape the entry publishes (bones/targets/vertices) and once
# with only a beam identity and an empty geometry, which must still serialize and parse. A harness
# that can only handle "there were bones" would be a decoration; one that handles both is a reader.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Out, [string]$BaselineModule = '', [Parameter(Mandatory)][string]$GameRoot)
$ErrorActionPreference='Stop'
$project=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$Out=[IO.Path]::GetFullPath($Out)
if(-not $Out.StartsWith(([IO.Path]::GetFullPath((Join-Path $project 'build'))+'\'),[StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $Out)){throw 'Options output must be a fresh build child.'}
$ancestor=[IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while($null -ne $ancestor){if($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Output has a reparse ancestor.'};$ancestor=$ancestor.Parent}
$null=New-Item -ItemType Directory -Path $Out
$checks=[Collections.Generic.List[object]]::new()
function Check([bool]$Ok,[string]$Name){$checks.Add(@{name=$Name;passed=$Ok});if(-not $Ok){throw "FAIL $Name"};"PASS $Name"}
foreach($name in @('test_raiden_multitarget_beam_native.ps1','run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $(switch -Exact ($name) { 'FullRunCoopTests.cs' {'../../../offline/World/FullRunCoopTests.cs';break} 'raiden-multitarget-beam.json' {'../../../fixtures/projectile-instances/raiden-multitarget-beam.json';break} 'run_real_play_probe.ps1' {'../../../probes/run_real_play_probe.ps1';break} 'test_raiden_multitarget_beam_native.ps1' {'../../../probes/test_raiden_multitarget_beam_native.ps1';break} default {$name} })),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq 'test_raiden_multitarget_beam_native.ps1'){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Beams','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
    }
}
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../../fixtures/projectile-instances/raiden-multitarget-beam.json') -Raw|ConvertFrom-Json
Check ($record.issue_id -eq 46 -and $record.native_entry.admitted -and $record.native_entry.instance -ceq 'raiden-multitarget-beam') 'independent instance admission identity'
Check ($record.runtime_discovery_required -eq $true -and $record.native_entry.status -ceq 'wired_not_run') 'honest runtime-discovery and wired-not-run status'
Check ($null -eq $record.config_identity.gunId -and $null -eq $record.native_entry.gunId) 'no offline gunId is bound in the record'
$recordNames=@($record.PSObject.Properties.Name)
Check ($recordNames -ccontains 'projectile_id' -and $record.projectile_id -ceq 'BEAM-PLAYER-RAIDEN') 'the record carries its own beam id'
# A misspelled key must not silently read as "absent": the same lookup is run against a name that
# really is not there, so the check above is the one that can go red.
Check ($recordNames -cnotcontains 'prefab_name') 'the record binds no prefab name offline'
Check ($recordNames -cnotcontains 'file_id') 'the negative name lookup really distinguishes a present key from an absent one'
Check ($record.native_entry.projectile_channel -match 'skipped-by-design') 'the record states the beam rides the mesh channel and is skipped on 0x77'
Check ($record.close_eligible -eq $false) 'the record declares itself not close eligible'
$refused=$false
try{& (Join-Path $PSScriptRoot '../../../probes/test_raiden_multitarget_beam_native.ps1') -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Beams 1}catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping beams.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-beam Performance refused before output or product access'
# The runner must refuse an unadmitted instance and admit the new one only through its gate.
$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../../probes/run_real_play_probe.ps1') -Raw
Check ($runner.Contains("'raiden-multitarget-beam'")) 'the runner admits the raiden-multitarget-beam instance id'
Check ($runner.Contains('RealPlayRaidenBeamInstance.cs')) 'the runner freezes the raiden beam instance source'
# The worktree's parent is not the game install, so the real managed assemblies are located by
# walking up from the project until a sibling EtG_Data/Managed is found on the main checkout.
$game=(Resolve-Path -LiteralPath $GameRoot).Path
$managed=Join-Path $game 'EtG_Data/Managed'
if (-not(Test-Path -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll') -PathType Leaf)){throw 'Missing Assembly-CSharp.dll'}
$source=Join-Path $Out 'RaidenEvidenceCheck.cs'
$exe=Join-Path $Out 'RaidenEvidenceCheck.exe'
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../offline/Gameplay/RealPlayRaidenBeamInstance.cs'))
# #46 round 3: the lane must be *selected* against a real floor, not a placeholder that only the
# late gate knows is too small. build/native46-motion-20261018-101430Z (native/A/realplay.log:113
# vs :125) is exactly that shape: the selector ran at required=10.000, took the first lane it
# cleared, and the post-measurement gate then refused that same lane at 24.250. The floor is now
# the selected layout's own ClearanceFloor (32 for the long room, which the offline plan contract
# proves covers the 24.25 beam), the plan's reach guard uses the same helper as the gate, and the
# long axis is tried first so both peers derive the same lane from the same room rectangle.
function Test-RaidenLaneSelection([string]$Text){
    return $Text.Contains('private bool SelectRaidenLane(RoomHandler room, float required)') -and
        $Text.Contains('float laneFloor = ProjectileInstanceArenaPlan.Current.ClearanceFloor;') -and
        $Text.Contains('float plannedReach = RaidenPlannedReach(center);') -and
        $Text.Contains('InstanceFatal(laneFloor >= ProjectileInstanceArenaPlan.BeamLaneRequirement(plannedReach),') -and
        $Text.Contains('raidenRequiredClearance = laneFloor;') -and
        $Text.Contains('bool lane = SelectRaidenLane(room, raidenRequiredClearance);') -and
        $Text.Contains('return ProjectileInstanceArenaPlan.LaneHolds(positive, negative, required);') -and
        -not $Text.Contains('raidenRequiredClearance = 10f;')
}
function Test-RaidenMeasuredGate([string]$Text){
    return $Text.Contains('InstanceFatal(raidenPositiveClearance >= raidenRequiredClearance, "FAIL_ARENA"')
}
Check (Test-RaidenLaneSelection $module) 'the raiden lane is selected with the room own lane floor and a beam-plan guard, not a placeholder'
Check (Test-RaidenMeasuredGate $module) 'the measured-reach gate is still enforced after the selection'
Check ($module.Contains('Vector2 longAxis = room.area.dimensions.x >= room.area.dimensions.y ? Vector2.right : Vector2.up;')) 'the room own long axis is the first lane candidate'
$placeholder=$module.Replace('raidenRequiredClearance = laneFloor;','raidenRequiredClearance = 10f;')
Check (-not (Test-RaidenLaneSelection $placeholder)) 'a placeholder selector floor is refused by the same predicate'
$noGate=$module.Replace('InstanceFatal(raidenPositiveClearance >= raidenRequiredClearance, "FAIL_ARENA"','InstanceFatal(true, "FAIL_ARENA"')
Check (-not (Test-RaidenMeasuredGate $noGate)) 'a removed measured-reach gate is refused by the same predicate'
$plainStart=$module.IndexOf('    private static fsData RaidenPlainJson(')
$plainEnd=$module.IndexOf('    private void WriteRaidenEvidence()', $plainStart)
if($plainStart -lt 0 -or $plainEnd -lt $plainStart){throw 'Plain evidence serializer method not found.'}
$plainMethod=$module.Substring($plainStart,$plainEnd-$plainStart)
$code=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FullSerializer;
internal static class RaidenEvidenceCheck {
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
        // Shape A: the real beam reading, with real per-bone geometry and a real target chain.
        var beam=new Dictionary<string,object>{{"ordinal",0},{"targetPeak",3},{"bonePeak",41},
            {"vertexPeak",160},{"pathChanges",2},
            {"bones",new List<Dictionary<string,object>>{new Dictionary<string,object>{{"x",1f},{"y",2f}}}}};
        var evidence=new Dictionary<string,object>{{"issue",46},{"instanceId","raiden-multitarget-beam"},{"validated",true},
            {"beams",new List<Dictionary<string,object>>{beam}},
            {"care",new Dictionary<string,object>{{"projectileChannel","skipped-by-design"},{"projectileChannelIds",0}}}};
        fsData data; fsResult result=new fsSerializer().TrySerialize(evidence,out data);
        if(result.Failed)throw new Exception(result.FormattedMessages);
        string json=fsJsonPrinter.PrettyJson(RaidenPlainJson(data));
        Console.WriteLine(json);
        fsData parsed=fsJsonParser.Parse(json);
        if(!parsed.IsDictionary||!parsed.AsDictionary.ContainsKey("issue")||!parsed.AsDictionary.ContainsKey("beams"))return 1;
        if(!parsed.AsDictionary["issue"].IsInt64 || parsed.AsDictionary["issue"].AsInt64!=46
            || !parsed.AsDictionary["beams"].IsList
            || !parsed.AsDictionary["beams"].AsList[0].AsDictionary["bones"].IsList
            || parsed.AsDictionary["beams"].AsList[0].AsDictionary["bones"].AsList[0].AsDictionary["x"].AsDouble!=1.0)return 2;
        Console.WriteLine("PASS extracted plain-JSON serializer preserves the scalar issue, the beam row and the nested bone array");
        // Shape B: a beam witness that observed a beam but no bones at all. The same reader must
        // round-trip an empty geometry instead of only a populated one, or the harness is a
        // decoration that can never go red on the "there was nothing to read" case this ticket
        // explicitly allows.
        var empty=new Dictionary<string,object>{{"ordinal",0},{"targetPeak",0},{"bonePeak",0},
            {"vertexPeak",0},{"pathChanges",0},{"bones",new List<Dictionary<string,object>>()}};
        var cold=new Dictionary<string,object>{{"issue",46},{"instanceId","raiden-multitarget-beam"},{"validated",false},
            {"beams",new List<Dictionary<string,object>>{empty}},
            {"care",new Dictionary<string,object>{{"projectileChannel","skipped-by-design"},{"projectileChannelIds",0}}}};
        fsData coldData; fsResult coldResult=new fsSerializer().TrySerialize(cold,out coldData);
        if(coldResult.Failed)throw new Exception(coldResult.FormattedMessages);
        string coldJson=fsJsonPrinter.PrettyJson(RaidenPlainJson(coldData));
        fsData coldParsed=fsJsonParser.Parse(coldJson);
        if(!coldParsed.IsDictionary||!coldParsed.AsDictionary["beams"].IsList)return 3;
        if(!coldParsed.AsDictionary["beams"].AsList[0].AsDictionary["bones"].IsList
            || coldParsed.AsDictionary["beams"].AsList[0].AsDictionary["bones"].AsList.Count!=0)return 4;
        if(coldParsed.AsDictionary["validated"].AsBool)return 5;
        Console.WriteLine("PASS the same reader round-trips a zero-geometry beam witness and keeps validated=false");
        return 0;
    }
}
'@
$code=$code.Replace('__PLAIN_METHOD__',$plainMethod)
[IO.File]::WriteAllText($source,$code)
$beforeBytes=0
try{
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -noconfig -codepage:65001 -langversion:5 -target:exe "-out:$exe" "-r:$managed\Assembly-CSharp.dll" "-r:$managed\Assembly-CSharp-firstpass.dll" "-r:$managed\UnityEngine.dll" "-r:$managed\UnityEngine.CoreModule.dll" "-r:$managed\UnityEngine.PhysicsModule.dll" "-r:$managed\UnityEngine.Physics2DModule.dll" "-r:$managed\UnityEngine.JSONSerializeModule.dll" $source 2>&1|Tee-Object -FilePath (Join-Path $Out 'compile-raw.txt')
    Check ($LASTEXITCODE -eq 0) 'actual FullSerializer evidence harness compiles'
    & $exe $managed 2>&1|Tee-Object -FilePath (Join-Path $Out 'serialization-raw.txt')
    Check ($LASTEXITCODE -eq 0) 'actual FullSerializer evidence harness exits zero'
}finally{
    $generated=@($source,$exe)|Where-Object {Test-Path -LiteralPath $_ -PathType Leaf}
    $beforeBytes=[long](($generated|Get-Item|Measure-Object Length -Sum).Sum)
    foreach($path in $generated){if((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse generated options output'};Remove-Item -LiteralPath $path -Force}
    @{beforeBytes=$beforeBytes;afterBytes=0;scope='unused generated evidence harness C# and EXE';gameLaunched=$false}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $Out 'cleanup.json') -Encoding utf8
}
$result=@{kind='offline-options-and-serialization-only';checks=$checks;gameLaunched=$false;nativeAcceptance=$false;generatedCleanupBeforeBytes=$beforeBytes;generatedCleanupAfterBytes=0}
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
$result|ConvertTo-Json -Depth 8

# ---- #277 per-bone reader gate (append) ------------------------------------------------------
# Every geometry row this case ever wrote carried an empty `bones`/`normals` pair: 512/512 rows of
# the 5121 Motion run and 14/14 rows of the #46 run. `m_bones` is the vanilla private
# `LinkedList<Bone>` (decompiled/RaidenBeamController.cs:76; the nested `Bone` at :14-24 carries
# public `Vector2 pos/normal` fields) and the fixture read it through a cast to a linked list of
# object, which throws `InvalidCastException` (generic invariance) and was swallowed by the
# `catch (Exception) { }` at :1315. `bonesPeak` stayed healthy because it only reads
# `ICollection.Count`, and no check covered the column, so every run stayed green over a silently
# empty evidence column.
# The checks below lift the two pure static readers the fix adds out of the fixture source, compile
# them against the real managed assemblies, and drive them with a private nested stand-in bone, the
# REAL `RaidenBeamController+Bone` chain on a real controller object, the bb1fa15 reader verbatim
# (control A), a bone without `pos` (control B), a Vector3-typed `pos` (control C2), a
# non-IEnumerable value (control D), a null chain field (control E) and a null element (control F).
# -BaselineModule (optional) replays the same checks against a baseline copy of the fixture
# (git show bb1fa15:etg-test-lab/offline/Gameplay/RealPlayRaidenBeamInstance.cs), so the red case is reproducible without
# touching the shipped file; the default baseline is the here-string below.
$baselineMethodText=@'
    private List<Vector2> RaidenBonePositions(RaidenBeamShot shot, out List<Vector2> normals)
    {
        List<Vector2> points = new List<Vector2>();
        normals = new List<Vector2>();
        if (shot == null || shot.beam == null || RaidenBonesField == null) return points;
        try
        {
            object value = RaidenBonesField.GetValue(shot.beam);
            LinkedListNode<object> node = ((LinkedList<object>)value).First;
            int count = 0;
            while (node != null && count < RaidenMaximumBones)
            {
                points.Add(Member<Vector2>(node.Value, "pos"));
                normals.Add(Member<Vector2>(node.Value, "normal"));
                node = node.Next;
                count++;
            }
        }
        catch (Exception) { }
        return points;
    }
'@
# ^ bb1fa15 etg-test-lab/offline/Gameplay/RealPlayRaidenBeamInstance.cs:1297-1317 verbatim, including the swallowing catch.
function Test-RaidenBoneRegion([string]$Text){
    return $Text.Contains('IEnumerable chain = value as IEnumerable;') -and
        $Text.Contains('BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic') -and
        $Text.Contains('private static int RaidenReadBones(object value, int maximum, List<Vector2> points, List<Vector2> normals)') -and
        -not $Text.Contains('((LinkedList<object>)') -and
        -not $Text.Contains('as LinkedList<object>') -and
        -not $Text.Contains('LinkedListNode<object>')
}
# The comment prose may name the old type, so the module check looks for the three code forms only.
function Test-RaidenBoneModule([string]$Text){
    return -not $Text.Contains('((LinkedList<object>)') -and
        -not $Text.Contains('as LinkedList<object>') -and
        -not $Text.Contains('LinkedListNode<object>')
}
# The new assertion has to sit in the authority branch, guarded by raidenMotion, and it has to join
# the read counts: adjacent-text evaluation, so a guard moved elsewhere cannot satisfy it.
function Test-RaidenBoneAssertion([string]$Text){
    $anchor='RaidenCheck(raidenBoneReadErrors == 0 && raidenBoneRowsWithPoints() > 0'
    $at=$Text.IndexOf($anchor)
    if($at -lt 0){ return $false }
    $authority=$Text.IndexOf('if (role == "A")')
    if($authority -lt 0 -or $at -lt $authority){ return $false }
    $guard=$Text.LastIndexOf('if (raidenMotion)', $at)
    if($guard -lt 0){ return $false }
    $between=$Text.Substring($guard + 'if (raidenMotion)'.Length, $at - ($guard + 'if (raidenMotion)'.Length))
    if($between.Trim().Length -ne 0){ return $false }
    return $Text.Contains('raidenBonePoints() == raidenBoneNormals()')
}
$moduleUnderTest=if($BaselineModule){[IO.File]::ReadAllText($BaselineModule)}else{$module}
$baselineText=if($BaselineModule){$moduleUnderTest}else{$baselineMethodText}
Check (Test-RaidenBoneModule $moduleUnderTest) 'the fixture keeps no code-form cast of the bone chain to a linked list of object'
Check (-not (Test-RaidenBoneRegion $baselineText)) 'the bb1fa15 read text never satisfies the new per-bone reader predicate'
Check (-not $moduleUnderTest.Contains($baselineMethodText.TrimEnd())) 'the verbatim bb1fa15 reader method is gone from the module'
$boneStart=$moduleUnderTest.IndexOf('    private static Vector2 RaidenBoneVector(object bone, string name)')
$boneEnd=if($boneStart -lt 0){-1}else{$moduleUnderTest.IndexOf('    private List<Vector2> RaidenBonePositions(', $boneStart)}
if($boneStart -lt 0 -or $boneEnd -le $boneStart){throw 'Per-bone reader methods not found in the module under test.'}
$boneReader=$moduleUnderTest.Substring($boneStart,$boneEnd-$boneStart)
Check (Test-RaidenBoneRegion $boneReader) 'the lifted readers walk the non-generic IEnumerable and read pos/normal per element'
Check (-not (Test-RaidenBoneRegion ($boneReader.Replace('IEnumerable chain = value as IEnumerable;','LinkedList<object> chain = (LinkedList<object>)value;')))) 'the same reader predicate goes red on the old cast (control C)'
Check (Test-RaidenBoneAssertion $moduleUnderTest) 'the per-bone assertion sits in the authority branch behind raidenMotion and joins points with normals'
Check (-not (Test-RaidenBoneAssertion ($moduleUnderTest.Replace('if (raidenMotion)','if (true)')))) 'the same assertion predicate goes red when the raidenMotion guard is removed (control D2)'
$boneSource=Join-Path $Out 'RaidenBoneReadCheck.cs'
$boneExe=Join-Path $Out 'RaidenBoneReadCheck.exe'
$boneBytes=0
$boneCleanup=$null
try{
    $boneCode=@'
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using UnityEngine;
internal static class RaidenBoneReadCheck {
    private static string managed;
    private static FieldInfo RaidenBonesField;
__BONE_READERS__

    // ---- the bb1fa15 reader, verbatim -----------------------------------------------------------
    // The baseline method below is the bb1fa15 etg-test-lab/offline/Gameplay/RealPlayRaidenBeamInstance.cs:1297-1317
    // text verbatim. The host below only supplies the names that revision had at fixture scope: the
    // same RaidenBeamShot shape (public RaidenBeamController beam), the same RaidenBonesField, the
    // same three-line Member<T> stub the old reader used (same shape as etg-test-lab/offline/World/FullRunCoopTests.cs:202)
    // and the same RaidenMaximumBones = 2048 bound. The method body itself is never edited.
    private sealed class BaselineHost
    {
        public const int RaidenMaximumBones = 2048;
        public static FieldInfo RaidenBonesField;
        private sealed class RaidenBeamShot { public RaidenBeamController beam; }
        public static T Member<T>(object value, string name) { return (T)value.GetType().GetField(name).GetValue(value); }
        public List<Vector2> Run(RaidenBeamController beam, out List<Vector2> normals)
        {
            RaidenBeamShot shot = new RaidenBeamShot();
            shot.beam = beam;
            return RaidenBonePositions(shot, out normals);
        }
__BASELINE_METHOD__
    }

    private sealed class StandInBone { public Vector2 pos; public Vector2 normal; }
    private sealed class MissingBone { public Vector2 normal; }
    private sealed class RetypedBone { public Vector3 pos; public Vector2 normal; }
    static int Main(string[] args) {
        managed = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string path = Path.Combine(managed, new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        try { return Run(); }
        catch (Exception error) { Console.WriteLine("ERROR " + error.GetType().FullName + ": " + error.Message); return 90; }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Run() {
        // 1) a private nested stand-in bone chain: the same shape the vanilla field really holds
        LinkedList<StandInBone> standIn = new LinkedList<StandInBone>();
        for (int i = 1; i <= 3; i++) { StandInBone bone = new StandInBone(); bone.pos = new Vector2(i, i * 2); standIn.AddLast(bone); }
        List<Vector2> points = new List<Vector2>();
        List<Vector2> normals = new List<Vector2>();
        int read = RaidenReadBones(standIn, 2048, points, normals);
        if (read != 3 || points.Count != 3 || normals.Count != 3 || points[1].x != 2f || points[1].y != 4f) return 1;
        Console.WriteLine("PASS stand-in private nested bone chain read points=" + points.Count);
        // 2) the real vanilla private nested type the fixture actually reads, on a real controller object
        Type boneType = typeof(RaidenBeamController).GetNestedType("Bone", BindingFlags.NonPublic);
        if (boneType == null) return 2;
        RaidenBonesField = typeof(RaidenBeamController).GetField("m_bones", BindingFlags.Instance | BindingFlags.NonPublic);
        if (RaidenBonesField == null) return 3;
        Type listType = typeof(LinkedList<>).MakeGenericType(new Type[] { boneType });
        object realList = Activator.CreateInstance(listType);
        MethodInfo addLast = listType.GetMethod("AddLast", new Type[] { boneType });
        ConstructorInfo ctor = boneType.GetConstructor(new Type[] { typeof(Vector2) });
        if (addLast == null || ctor == null) return 4;
        addLast.Invoke(realList, new object[] { ctor.Invoke(new object[] { new Vector2(5f, 6f) }) });
        List<Vector2> realPoints = new List<Vector2>();
        List<Vector2> realNormals = new List<Vector2>();
        if (RaidenReadBones(realList, 2048, realPoints, realNormals) != 1 || realPoints[0].x != 5f || realPoints[0].y != 6f) return 5;
        Console.WriteLine("PASS real RaidenBeamController+Bone chain read points=" + realPoints.Count);
        // 3) control A: the bb1fa15 reader on that same real chain publishes 0 points and its cast probe
        //    records InvalidCastException. Both are asserted; the probe alone would not prove the swallow.
        RaidenBeamController controller = (RaidenBeamController)FormatterServices.GetUninitializedObject(typeof(RaidenBeamController));
        RaidenBonesField.SetValue(controller, realList);
        BaselineHost.RaidenBonesField = RaidenBonesField;
        List<Vector2> oldNormals;
        List<Vector2> oldPoints = new BaselineHost().Run(controller, out oldNormals);
        string probeType = null;
        try { LinkedList<object> probe = (LinkedList<object>)(object)realList; if (probe == null) return 6; }
        catch (Exception error) { probeType = error.GetType().Name; }
        if (oldPoints.Count != 0 || oldNormals.Count != 0) return 7;
        if (probeType != "InvalidCastException") return 8;
        Console.WriteLine("PASS control A: the verbatim bb1fa15 reader publishes points=0 normals=0 and the cast probe records " + probeType);
        // 4) control B: a bone without pos must throw, never yield a default point
        bool missingThrew = false;
        try {
            LinkedList<MissingBone> missing = new LinkedList<MissingBone>();
            missing.AddLast(new MissingBone());
            RaidenReadBones(missing, 2048, new List<Vector2>(), new List<Vector2>());
        } catch (MissingFieldException) { missingThrew = true; }
        if (!missingThrew) return 9;
        Console.WriteLine("PASS control B: a bone without pos throws MissingFieldException");
        // 5) control C2: a bone whose pos is not a Vector2 (type drift) must throw, not publish a zero point
        bool retypedThrew = false;
        List<Vector2> retypedPoints = new List<Vector2>();
        List<Vector2> retypedNormals = new List<Vector2>();
        try {
            LinkedList<RetypedBone> retyped = new LinkedList<RetypedBone>();
            retyped.AddLast(new RetypedBone());
            RaidenReadBones(retyped, 2048, retypedPoints, retypedNormals);
        } catch (InvalidCastException) { retypedThrew = true; }
        if (!retypedThrew || retypedPoints.Count != 0) return 13;
        Console.WriteLine("PASS control C2: a bone whose pos is a Vector3 throws InvalidCastException and adds no point");
        // 5) control D: a value that is not a bone chain is loud, not zero bones
        bool chainThrew = false;
        try { RaidenReadBones(new object(), 2048, new List<Vector2>(), new List<Vector2>()); }
        catch (InvalidCastException) { chainThrew = true; }
        if (!chainThrew) return 10;
        Console.WriteLine("PASS control D: a non-IEnumerable bone value throws instead of reading zero bones");
        // 6) control E: a null bone-chain field is a failure, not "zero bones"
        bool nullThrew = false;
        try { RaidenReadBones(null, 2048, new List<Vector2>(), new List<Vector2>()); }
        catch (InvalidOperationException) { nullThrew = true; }
        if (!nullThrew) return 11;
        Console.WriteLine("PASS control E: a null bone-chain field throws InvalidOperationException");
        // 7) control F: a null element inside the chain is a failure too
        bool elementThrew = false;
        try {
            LinkedList<StandInBone> withNull = new LinkedList<StandInBone>();
            withNull.AddLast(new StandInBone());
            withNull.AddLast((StandInBone)null);
            RaidenReadBones(withNull, 2048, new List<Vector2>(), new List<Vector2>());
        } catch (InvalidDataException) { elementThrew = true; }
        if (!elementThrew) return 12;
        Console.WriteLine("PASS control F: a null bone element throws InvalidDataException");
        return 0;
    }
}
'@
    $boneCode=$boneCode.Replace('__BONE_READERS__',$boneReader.TrimEnd())
    $boneCode=$boneCode.Replace('__BASELINE_METHOD__',$baselineMethodText.Trim())
    [IO.File]::WriteAllText($boneSource,$boneCode,[Text.UTF8Encoding]::new($false))
    $boneCscArgs=@('-nologo','-noconfig','-codepage:65001','-langversion:5','-target:exe',("-out:$boneExe"),
        "-r:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\System.dll", ("-r:$managed\Assembly-CSharp.dll"),
        ("-r:$managed\UnityEngine.dll"), ("-r:$managed\UnityEngine.CoreModule.dll"), $boneSource)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" @boneCscArgs 2>&1|Tee-Object -FilePath (Join-Path $Out 'bone-compile-raw.txt')
    Check ($LASTEXITCODE -eq 0) 'the lifted per-bone readers compile against the real managed assemblies'
    & $boneExe $managed 2>&1|Tee-Object -FilePath (Join-Path $Out 'bone-read-raw.txt')
    Check ($LASTEXITCODE -eq 0) 'the lifted per-bone readers read the real bone chain and every control behaved'
}finally{
    $boneGenerated=@($boneSource,$boneExe)|Where-Object {Test-Path -LiteralPath $_ -PathType Leaf}
    $boneBytes=[long](($boneGenerated|Get-Item|Measure-Object Length -Sum).Sum)
    foreach($path in $boneGenerated){
        if((Get-Item -LiteralPath $path).Attributes -band [IO.File]::ReparsePoint){throw 'Reparse generated bone reader output'}
        Remove-Item -LiteralPath $path -Force
    }
}
$boneCleanup=@{beforeBytes=$boneBytes;afterBytes=0;scope='unused generated #277 bone reader C# and EXE';gameLaunched=$false}
$boneCleanup|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $Out 'cleanup-bone.json') -Encoding utf8
# The script's own result.json was written before this appended block ran, but `$checks` is the same
# list object it serialized, so the per-bone checks are recorded by rewriting it here (pure append;
# the existing cleanup.json and the existing result fields are untouched).
$result.checks=@($checks)
$result.boneReaderBytes=$boneBytes
$result.boneCleanup=$boneCleanup
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
Write-Output ('PASS per-bone reader gate recorded checks=' + @($checks).Count + ' boneReaderBytes=' + $boneBytes)
# ---- end #277 per-bone reader gate -----------------------------------------------------------
