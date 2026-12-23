#requires -Version 7.0
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source = Resolve-EtgmSrc $root 'EtgMultiplayerNativeEnemyPlacement.cs'
$csc = @(
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (!$csc) { throw 'C# compiler not found' }
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('.q1-test-' + [Guid]::NewGuid().ToString('N'))
$savedTemp, $savedTmp = $env:TEMP, $env:TMP
New-Item -ItemType Directory -Path $scratch | Out-Null
try {
    $env:TEMP = $env:TMP = $scratch
    $fixture = Join-Path $scratch 'Fixture.cs'
    $exe = Join-Path $scratch 'Fixture.exe'
    @'
using System;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

// Minimal fixtures: compile the real placement source, not a copy of its predicate.
namespace UnityEngine {
    public class Component {
        public bool Destroyed;
        public bool enabled = true;
        public GameObject gameObject;
        public Transform transform { get { return gameObject.Transform; } }
        public T GetComponent<T>() where T : Component { return gameObject.Marker as T; }
        public static bool operator ==(Component a, Component b) {
            bool aNull = ReferenceEquals(a, null) || a.Destroyed;
            bool bNull = ReferenceEquals(b, null) || b.Destroyed;
            return (aNull || bNull) ? aNull && bNull : ReferenceEquals(a, b);
        }
        public static bool operator !=(Component a, Component b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class GameObject {
        public bool activeInHierarchy = true;
        public NativeEnemyQuarantine Marker;
        public readonly Transform Transform;
        public GameObject() { Transform = new Transform { gameObject = this }; }
    }
    public class Transform : Component { public Transform parent; public Vector3 position; }
    public struct Vector3 {
        public readonly int X;
        public Vector3(int x) { X = x; }
        public static readonly Vector3 zero = new Vector3(0);
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.X + b.X); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.X - b.X); }
        public static bool operator ==(Vector3 a, Vector3 b) { return a.X == b.X; }
        public static bool operator !=(Vector3 a, Vector3 b) { return a.X != b.X; }
        public override bool Equals(object other) { return other is Vector3 && this == (Vector3)other; }
        public override int GetHashCode() { return X; }
    }
}
namespace HarmonyLib {
    public class HarmonyMethod {
        public readonly MethodInfo Method;
        public HarmonyMethod(Type type, string name) { Method = type.GetMethod(name); }
    }
    public static class AccessTools {
        public static MethodInfo Method(Type type, string name, Type[] parameters = null) {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            return parameters == null ? type.GetMethod(name, flags) : type.GetMethod(name, flags, null, parameters, null);
        }
    }
    public class Harmony {
        public bool FailEntry;
        public int ExistingPatches;
        public Func<AIActor, bool> Entry;
        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod finalizer = null) {
            if (original.DeclaringType != typeof(AIActor)) { ExistingPatches++; return; }
            Fixture.Check(original.IsPrivate && original.Name == "OnPlayerEntered"
                && original.GetParameters()[0].ParameterType == typeof(PlayerController), "wrong Harmony target");
            if (FailEntry) throw new InvalidOperationException("simulated bind failure");
            Entry = (Func<AIActor, bool>)Delegate.CreateDelegate(typeof(Func<AIActor, bool>), prefix.Method);
        }
    }
}
namespace Dungeonator {
    public class RoomHandler {
        public bool EverHadEnemies;
        public void RegisterEnemy(AIActor enemy) { }
    }
}
public class WallMimicController : Component { public void ConfigureOnPlacement(RoomHandler room) { } }
public class PlayerController { }
public class AIActor : Component {
    public AIActor() { gameObject = new GameObject(); }
    public int Initialize, Register, Error, Teleport;
    private void OnPlayerEntered() { throw new InvalidOperationException("wrong overload"); }
    private void OnPlayerEntered(PlayerController player) { Initialize++; Register++; Error++; Teleport++; }
    public void Enter(Harmony hooks) {
        if (hooks.Entry(this)) OnPlayerEntered(new PlayerController());
    }
}
namespace EtgMultiplayer {
    public class NativeEnemyQuarantine : Component { public Vector3 ExileOffset; }
    public partial class EtgMultiplayerPlugin {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient, sessionStarted;
        public int AdjacentInstalls, Failures;
        public void Install(Harmony harmony) { InstallNativeEnemyPlacementHooks(harmony); }
        private void TryInstallStartupHook(string name, Action install) {
            try { install(); } catch (InvalidOperationException) { Failures++; }
        }
        private void InstallBossLightHooks(Harmony harmony) { AdjacentInstalls++; }
        private void InstallHelicopterSnowHooks(Harmony harmony) { AdjacentInstalls++; }
        private void OnEnemyEnabled(AIActor enemy) {
            if (IsClient) enemy.gameObject.Marker = new NativeEnemyQuarantine { gameObject = enemy.gameObject };
        }
        private void LogBoth(string message) { }
    }
}
public static class Fixture {
    public static void Check(bool ok, string description) { if (!ok) throw new Exception(description); }
    private static void Counts(AIActor actor, int count) {
        Check(actor.Initialize == count && actor.Register == count &&
            actor.Error == count && actor.Teleport == count, "unexpected room-entry side effects");
    }
    public static void Main() {
        var plugin = new EtgMultiplayerPlugin();
        var patch = new Harmony();
        plugin.Install(patch);
        Check(patch.Entry != null && patch.ExistingPatches == 2 && plugin.AdjacentInstalls == 2, "patch installation");
        var enemy = new AIActor();
        enemy.Enter(patch); // No plugin.
        Counts(enemy, 1);
        EtgMultiplayerPlugin.Instance = plugin;
        enemy.Enter(patch); // Host.
        Counts(enemy, 2);
        plugin.IsClient = true;
        enemy.Enter(patch); // Unmarked, including replica.
        Counts(enemy, 3);

        plugin.sessionStarted = true;
        var quarantined = new AIActor();
        quarantined.gameObject.Marker = new NativeEnemyQuarantine {
            gameObject = quarantined.gameObject, enabled = true, ExileOffset = new Vector3(500)
        };
        quarantined.Enter(patch);
        Counts(quarantined, 0);

        var room = new RoomHandler();
        enemy.enabled = false;
        Check(!EtgMultiplayerPlugin.QuarantinedEnemyRegisterPrefix(room, enemy) && room.EverHadEnemies,
            "disabled-prefab quarantine fallback");
        var marker = enemy.gameObject.Marker;
        marker.enabled = false; // Identity, not enabled or offset, determines quarantine.
        plugin.sessionStarted = false;
        enemy.Enter(patch);
        enemy.Enter(patch);
        Counts(enemy, 3);
        plugin.IsClient = false;
        enemy.Enter(patch);
        Counts(enemy, 4);
        plugin.IsClient = true;
        enemy.Enter(patch);
        Counts(enemy, 4);
        marker.Destroyed = true;
        enemy.Enter(patch);
        Counts(enemy, 5);
        enemy.Destroyed = true;
        Check(patch.Entry(enemy) && patch.Entry(null), "Unity-null actor must pass through");
        var mimic = new WallMimicController { gameObject = new GameObject() };
        var state = new NativeEnemyQuarantine { gameObject = mimic.gameObject, ExileOffset = new Vector3(500) };
        mimic.gameObject.Marker = state;
        mimic.transform.position = new Vector3(502);
        foreach (var error in new Exception[] { null, new InvalidOperationException() }) {
            NativeEnemyQuarantine placementState = null;
            EtgMultiplayerPlugin.QuarantinedPlacementPrefix(mimic, ref placementState);
            Check(placementState == state && mimic.transform.position.X == 2, "mimic setup");
            Check(EtgMultiplayerPlugin.QuarantinedPlacementFinalizer(error, placementState) == error &&
                mimic.transform.position.X == 502, "mimic restore");
        }
        var failedPatch = new Harmony { FailEntry = true };
        plugin.Install(failedPatch);
        Check(plugin.Failures == 1 && failedPatch.ExistingPatches == 2 && plugin.AdjacentInstalls == 4,
            "entry patch failure must not abort adjacent patch setup");
        Console.WriteLine("PASS native enemy quarantine player entry (C#5 offline fixture)");
    }
}
'@ | Set-Content -LiteralPath $fixture -Encoding utf8
    # Compile the real quarantine members, not the unrelated Spectre adapter now in the same partial.
    Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
    $rootNode = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($source)).GetRoot()
    $owner = @($rootNode.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if ($owner.Count -ne 1) { throw 'Missing or duplicate native placement owner' }
    $names = 'quarantinedPlacements','InstallNativeEnemyPlacementHooks','QuarantinedEnemyRegisterPrefix','QuarantinedEnemyPlayerEnteredPrefix','ExiledPlacementOwner','QuarantinedPlacementPrefix','QuarantinedPlacementFinalizer'
    $parts = foreach ($name in $names) {
        $matches = @($owner[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ceq $name })
        if ($matches.Count -ne 1) { throw "Missing or duplicate placement member: $name" }
        $matches[0].ToString()
    }
    $projected = Join-Path $scratch 'NativePlacement.cs'
    [IO.File]::WriteAllLines($projected,[string[]]@($rootNode.Usings.ToString(); 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'; $parts; '}}'))
    & $csc /nologo /langversion:5 /warnaserror /target:exe "/out:$exe" $projected $fixture
    if ($LASTEXITCODE -ne 0) { throw "Fixture compile failed ($LASTEXITCODE)" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Fixture failed ($LASTEXITCODE)" }
} finally {
    $env:TEMP, $env:TMP = $savedTemp, $savedTmp
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
