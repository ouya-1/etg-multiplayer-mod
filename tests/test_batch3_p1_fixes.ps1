#requires -Version 7.0
param()
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$srcDir = Join-Path $root 'src'
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $name)
}

function Read-Member([string]$FileName, [string]$MemberName) {
    $path = Join-Path $srcDir $FileName
    $text = [IO.File]::ReadAllText($path)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $plugin = $tree.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    } | Select-Object -First 1
    if ($null -eq $plugin) { throw "EtgMultiplayerPlugin not found in $FileName" }
    $matches = @($plugin.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $MemberName }).Count -gt 0
        } else {
            $_.Identifier.ValueText -ceq $MemberName
        }
    })
    if ($matches.Count -ne 1) { throw "Expected 1 member '$MemberName' in $FileName, found $($matches.Count)" }
    return $matches[0].ToFullString()
}

$deathMembers = @(
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummarySlot'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryRightRenderer'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryRightPageOwner'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryRightHost'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryRightPanel'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryRightSprites'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryArrangedSlot'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryArrangedCount'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryArrangedRenderer'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryWrites'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryTitles'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryReport'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryEquipment'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryEquipmentCells'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryEquipmentCaptured'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryCaptureSkip'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryTeammateCells'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'deathSummaryShownCells'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'DeathSummaryCell'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'ApplyDeathSummaryEquipmentPage'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'AppendMissingTeammateEquipment'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'RefreshMissingTeammateEquipment'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'HasEquipmentCells'),
    (Read-Member 'EtgMultiplayerDeathSummary.cs' 'CountDeathSummaryWrite')
) -join "`n"

$cigMembers = @(
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'MsgPlayerCigaretteState'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'MsgPlayerCigaretteEvent'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'CigaretteSource'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'cigaretteSources'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'cigaretteInstance'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'cigaretteNextSample'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'cigaretteParticleScratch'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'EmptyCigaretteParticles'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'CapturePlayerCigarette'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'CaptureCigarettePose'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'SameCigaretteVector3'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'SameCigaretteVector2'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'SameCigarettePose'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'SameCigaretteColor32'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'SameCigaretteColor'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'CigaretteVisualChanged'),
    (Read-Member 'EtgMultiplayerPlayerCigarette.cs' 'TickPlayerCigarette')
) -join "`n"

$exploderMembers = @(
    (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'CompatExploderReferenceComparer'),
    (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExploderEffectPrefabs'),
    (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExploderPrefabsIndexed'),
    (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExploderIndexedSharedSettings'),
    (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExploderScanFields'),
    (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExploderReplayDepth'),
    (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'RegisterCompatExploderEffect'),
    (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'IsCompatExploderScanType'),
    (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'GetCompatExploderScanFields'),
    (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'IndexCompatExploderFromObject'),
    (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'EnsureCompatExploderPrefabsIndexed'),
    (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'ReplayCompatExploderVisual')
) -join "`n"

$duelMembers = @(
    (Read-Member 'EtgMultiplayerCoopPastDuel.cs' 'HandleCoopPastDuel'),
    (Read-Member 'EtgMultiplayerCoopPastDuel.cs' 'DuelHitDedupeKey')
) -join "`n"

$pastMembers = @(
    (Read-Member 'EtgMultiplayerPastScene.cs' 'ApplyPastSceneView'),
    (Read-Member 'EtgMultiplayerPastScene.cs' 'ClearPastScene')
) -join "`n"

$foyerMembers = @(
    (Read-Member 'EtgMultiplayerFoyerLobby.cs' 'TickFoyerLobby'),
    (Read-Member 'EtgMultiplayerFoyerGate.cs' 'TickFoyerGate')
) -join "`n"

$reconnectMembers = @(
    (Read-Member 'EtgMultiplayerReconnect.cs' 'ResetCurrentClientForReconnect')
) -join "`n"

$testCs = @'
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name = "";
        public static void Destroy(Object o) { }
        public static T FindObjectOfType<T>() where T : class { return null; }
        public static T[] FindObjectsOfType<T>() where T : class { return new T[0]; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject != null ? gameObject.transform : null; } }
        public T GetComponent<T>() where T : class { return gameObject != null ? gameObject.GetComponent<T>() : null; }
    }
    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        public readonly Transform transform;
        public readonly List<Component> components = new List<Component>();
        public int layer;
        public bool activeSelf = true;
        public bool activeInHierarchy = true;
        public GameObject(string n) { name = n; transform = new Transform { gameObject = this }; }
        public GameObject() : this("go") { }
        public void SetActive(bool v) { activeSelf = v; activeInHierarchy = v; }
        public void SetLayerRecursively(int l) { layer = l; }
        public T AddComponent<T>() where T : Component, new()
        {
            T c = new T { gameObject = this };
            components.Add(c);
            if (c is tk2dSprite && GetComponent<Renderer>() == null) AddComponent<Renderer>();
            if (c is ParticleSystem && GetComponent<ParticleSystemRenderer>() == null) AddComponent<ParticleSystemRenderer>();
            return c;
        }
        public T GetComponent<T>() where T : class
        {
            for (int i = 0; i < components.Count; i++)
            {
                T m = components[i] as T;
                if (m != null) return m;
            }
            return null;
        }
        public T[] GetComponentsInChildren<T>() where T : class
        {
            return GetComponentsInChildren<T>(true);
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            List<T> found = new List<T>();
            for (int i = 0; i < components.Count; i++)
            {
                T m = components[i] as T;
                if (m != null) found.Add(m);
            }
            return found.ToArray();
        }
    }
    public class Transform : Component
    {
        public Transform parent;
        public Vector3 position, eulerAngles, localScale = new Vector3(1f, 1f, 1f);
        public Vector3 lossyScale { get { return localScale; } }
        public Transform Find(string n) { return null; }
    }
    public struct Vector2
    {
        public float x, y;
        public static readonly Vector2 zero = new Vector2(0f, 0f);
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public override bool Equals(object o) { return o is Vector2 && this == (Vector2)o; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
        public float ToAngle() { return 0f; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vector2 XY() { return new Vector2(x, y); }
    }
    public struct Quaternion
    {
        public static readonly Quaternion identity = new Quaternion();
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion(); }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static readonly Color black = new Color(0f, 0f, 0f, 1f);
    }
    public class Texture : Object { }
    public class Shader : Object
    {
        public static float LastTubiness;
        public static void SetGlobalFloat(string n, float v) { LastTubiness = v; }
        public static float GetGlobalFloat(string n) { return LastTubiness; }
        public static void SetGlobalTexture(string n, object t) { }
    }
    public class Material : Object
    {
        public Shader shader;
        public Texture mainTexture;
        public Vector2 mainTextureScale = new Vector2(1f, 1f), mainTextureOffset;
        public int renderQueue = 3000;
        public Color overrideColor;
        public Material() { }
        public Material(Shader s) { shader = s; }
        public Color GetColor(string k) { return overrideColor; }
        public void SetTexture(string n, object t) { }
    }
    public class Renderer : Component
    {
        public bool enabled = true;
        public int sortingLayerID, sortingOrder;
        public Material sharedMaterial;
    }
    public class ParticleSystemRenderer : Renderer { }
    public enum ParticleSystemSimulationSpace { Local, World }
    public sealed class ParticleSystem : Component
    {
        public sealed class MainModule { public int maxParticles = 64; public ParticleSystemSimulationSpace simulationSpace = ParticleSystemSimulationSpace.World; }
        public sealed class EmissionModule { public bool enabled = true; }
        public readonly MainModule main = new MainModule();
        public readonly EmissionModule emission = new EmissionModule();
        public Particle[] particles = new Particle[0];
        public int GetParticles(Particle[] buf) { Array.Copy(particles, buf, particles.Length); return particles.Length; }
        public struct Particle
        {
            public Vector3 position;
            public float startSize, rotation, startLifetime, remainingLifetime;
            public Color32 startColor;
            public uint randomSeed;
            public float GetCurrentSize(ParticleSystem ps) { return startSize; }
            public Color32 GetCurrentColor(ParticleSystem ps) { return startColor; }
        }
    }
    public static class Time { public static float unscaledTime; }
    public static class LayerMask { public static int NameToLayer(string n) { return 0; } }
}

public class tk2dBaseSprite : Component { }
public sealed class tk2dSprite : tk2dBaseSprite
{
    public int spriteId;
    public tk2dSpriteCollectionData Collection;
    public bool FlipX, FlipY, IsPerpendicular;
    public Vector3 scale = new Vector3(1f, 1f, 1f);
    public Color32 color = new Color32(255, 255, 255, 255);
    public float HeightOffGround;
    public Renderer renderer { get { return GetComponent<Renderer>(); } }
}
public sealed class tk2dSpriteCollectionData
{
    public tk2dSpriteCollectionData inst { get { return this; } }
    public Material[] materialInsts = new[] { new Material { shader = new Shader { name = "tk2d/Cutout" } } };
}
public sealed class tk2dSpriteAnimationClip { public string name = "clip"; }
public sealed class tk2dSpriteAnimator : Component
{
    public tk2dSpriteAnimationClip CurrentClip = new tk2dSpriteAnimationClip();
    public int CurrentFrame;
    public bool Playing = true;
    public int GetClipIdByName(string n) { return 0; }
}

public class dfPanel : Component
{
    public Vector3 GetCenter() { return new Vector3(); }
}
public class AmmonomiconDeathPageController : MonoBehaviour { }
public class AmmonomiconPageRenderer : MonoBehaviour
{
    public List<List<tk2dBaseSprite>> ArrangeCalls = new List<List<tk2dBaseSprite>>();
    public void BoxArrangeItems(dfPanel panel, List<tk2dBaseSprite> sprites, Vector2 pad, Vector2 elemPad, ref List<tk2dBaseSprite> prev)
    {
        ArrangeCalls.Add(new List<tk2dBaseSprite>(sprites));
    }
}

public class ExplosionData
{
    public bool playDefaultSFX;
    public bool rotateEffectToNormal;
    public bool doScreenShake;
    public bool isFreezeExplosion;
    public bool useDefaultExplosion;
    public float damageRadius;
    public GameObject effect;
}
public class ExplosionDebrisLauncher : Component
{
    public void Launch() { }
    public void Launch(Vector2 n) { }
}
public class PickupObject : MonoBehaviour { }
public sealed class PickupObjectDatabase
{
    public static bool HasInstance = true;
    public static PickupObjectDatabase Instance = new PickupObjectDatabase();
    public List<PickupObject> Objects = new List<PickupObject>();
    public static object GetById(int id) { return null; }
}
public sealed class CustomExplodingComp : Component
{
    public ExplosionData customExplosion;
}

public static class SpawnManager
{
    public static GameObject LastSpawnedPrefab;
    public static int SpawnCount;
    public static GameObject SpawnVFX(GameObject prefab, Vector3 pos, Quaternion rot)
    {
        SpawnCount++;
        LastSpawnedPrefab = prefab;
        return prefab;
    }
}
public static class AkSoundEngine { public static uint PostEvent(string n, GameObject go) { return 0u; } }

public sealed class dfGUIManager
{
    public CameraStubRender RenderCamera;
}
public sealed class Camera : Component { }
public sealed class TerminatorStub : Component { }
public sealed class GuiTextStub
{
    public dfGUIManager GetManager() { return null; }
}
public sealed class HealthHaverStub
{
    public bool IsAlive = true;
}
public enum CoreDamageTypes { None = 0, Fire = 1 }
public sealed class PlayerController : Component
{
    public byte characterIdentity;
    public bool IsVisible = true;
    public HealthHaverStub healthHaver = new HealthHaverStub();
    public readonly HashSet<string> InputOverrides = new HashSet<string>();
    public void SetInputOverride(string s) { InputOverrides.Add(s); }
    public void ClearInputOverride(string s) { InputOverrides.Remove(s); }
    public void ToggleGunRenderers(bool v, string s) { }
    public void ToggleHandRenderers(bool v, string s) { }
}
public sealed class CameraController : Component
{
    public bool ManualControl;
    public Vector3 OverridePosition;
    public float OverrideZoomScale, CurrentZoomScale;
    public bool LockToRoom;
    public CameraStub controllerCamera = new CameraStub();
    public void SetManualControl(bool m, bool immediate) { ManualControl = m; }
}
public sealed class CameraStub { public bool isTransitioning; }
public sealed class Pixelator : Component
{
    public static bool HasInstance = true;
    public static Pixelator Instance = new Pixelator();
    public float fade, saturation, m_gammaAdjustment;
    public Color FadeColor;
    public object AdditionalCoreStackRenderPass, AdditionalPreBGCamera, AdditionalBGCamera;
    public bool DoRenderGBuffer, DoFinalNonFadedLayer, DoOcclusionLayer, DoMinimap;
    public Material FadeMaterial = new Material();
    public int CurrentMacroResolutionX = 480, CurrentMacroResolutionY = 270;
    public void DeregisterAdditionalRenderPass(Material m) { }
}
public sealed class SENaturalBloomAndDirtyLens : Component { public float bloomIntensity; }
public sealed class GameUIRoot
{
    public static bool HasInstance;
    public static GameUIRoot Instance;
    public List<GuiTextStub> gunNameLabels;
    public void ToggleLowerPanels(bool v, bool i, string s) { }
    public void HideCoreUI(string s) { }
    public void ShowCoreUI(string s) { }
    public void ToggleUICamera(bool v) { }
}
public sealed class Minimap
{
    public static Minimap Instance = new Minimap();
    public bool TemporarilyPreventMinimap;
    public void ToggleMinimap(bool v) { }
}
public sealed class FoyerGungeonDoor { }
public sealed class EndTimesNebulaController
{
    public bool m_isActive;
    public Material m_portalMaterial;
    public CameraStubRender NebulaCamera = new CameraStubRender();
    public object m_partiallyActiveRenderTarget;
    public void BecomeActive() { }
    public void BecomePartiallyActive() { }
    public void BecomeInactive(bool v) { }
}
public sealed class CameraStubRender { public object targetTexture; public bool enabled; }
public sealed class RenderTexture
{
    public static RenderTexture GetTemporary(int a, int b, int c, int d) { return null; }
    public static void ReleaseTemporary(object o) { }
}
public static class RenderTextureFormat { public const int Default = 0; }
public static class TextBoxManager { public static void ClearTextBoxImmediate(Transform t) { } }
public sealed class Foyer { public static bool DoMainMenu; }
public sealed class SharedSettingsPrefab
{
    public ExplosionData DefaultExplosionData;
    public ExplosionData DefaultSmallExplosionData;
}
public sealed class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
    public PlayerController[] AllPlayers = new PlayerController[0];
    public CameraController MainCameraController = new CameraController();
    public Dungeonator.Dungeon Dungeon = new Dungeonator.Dungeon();
    public bool IsLoadingLevel, IsFoyer, IsPaused, PreventPausing;
    public static GameOptionsStub Options = new GameOptionsStub();
}
public sealed class GameOptionsStub { public GameOptions.GenericHighMedLowOption ShaderQuality; }
public static class GameOptions { public enum GenericHighMedLowOption { LOW, VERY_LOW, HIGH } }

namespace Dungeonator
{
    public class Dungeon
    {
        public SharedSettingsPrefab sharedSettingsPrefab = new SharedSettingsPrefab();
        public bool IsEndTimes;
    }
}

public sealed class CoopPastController { }
public sealed class PastSceneVisual
{
    public static Shader FindLoadedShader(string n) { return null; }
    public static void ClearShaderCache() { }
    public void Dispose() { }
}
public static class PastSceneCapture { public static void ApplyMaterial(Material m, object src, Func<string, Texture> res) { } }

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const byte Revision = 255;
        public const int MaxInnerPayload = 1100;
    }

    public static class ProjectileWire
    {
        public static void WriteUInt16(byte[] b, int o, ushort v) { Array.Copy(BitConverter.GetBytes(v), 0, b, o, 2); }
        public static void WriteUInt32(byte[] b, int o, uint v) { Array.Copy(BitConverter.GetBytes(v), 0, b, o, 4); }
        public static void WriteSingle(byte[] b, int o, float v) { Array.Copy(BitConverter.GetBytes(v), 0, b, o, 4); }
    }

    public sealed class PacketSlice
    {
        private readonly byte[] data;
        public PacketSlice(byte[] data) { this.data = data; }
        public int Length { get { return data == null ? 0 : data.Length; } }
        public byte this[int i] { get { return data[i]; } }
        public ushort ReadUInt16(int o) { return BitConverter.ToUInt16(data, o); }
        public uint ReadUInt32(int o) { return BitConverter.ToUInt32(data, o); }
        public int ReadInt32(int o) { return BitConverter.ToInt32(data, o); }
        public float ReadSingle(int o) { return BitConverter.ToSingle(data, o); }
    }

    public static class SettlementFlowRules
    {
        public static int ResolveLocalSlot(bool isClient, int mySlot) { return isClient ? mySlot : 0; }
        public static bool ShouldRefreshMissingEquipment(bool hasRenderer, bool pageMatches, bool hasStats, bool hasItems, bool alreadyHasCells)
        { return hasRenderer && pageMatches && hasStats && hasItems && !alreadyHasCells; }
    }

    public sealed class PlayerRunStats
    {
        public Guid participantId;
        public List<int> cardItems = new List<int>();
    }

    public static class PastSceneWire
    {
        public sealed class Frame
        {
            public float[] Values = new float[26];
            public MaterialEntry[] Materials = new MaterialEntry[0];
            public bool Visible;
        }
        public sealed class MaterialEntry { public string Shader; }
        public static class ViewFlags
        {
            public const int None = 0;
            public const int Ark = 1;
            public const int AllPlayersHidden = 2;
            public const int GunsHidden = 4;
            public const int HandsHidden = 8;
            public const int FollowersHidden = 16;
        }
    }

    public sealed class PeerHandle { }
    public sealed class Peer
    {
        public byte assignedSlot;
        public PeerHandle handle = new PeerHandle();
    }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const int MaxPeers = 3;
        private const float ProjectileSnapshotInterval = 0.05f;
        private const string PastSceneInput = "etgm-past-scene";

        private bool hosting = true, IsClient = false, sessionStarted = true;
        private byte mySlot = 0;
        private Peer manualPeer = new Peer { assignedSlot = 0 };
        private Guid admissionAttemptId;
        private object clientRecoveryHandshake;
        private byte lobbyStage, lobbyMembers, lobbyReady, lobbyFoyerMask, lobbyConflictMask, lobbyLocalCharacter = 255;
        private uint lobbyEpoch, lobbyRetiredEpoch, lobbyRevision;
        private FoyerGungeonDoor foyerPartyDoor;
        private float foyerGateScanTimer, foyerGateDiagnosticAt;

        // Tracking counters for Batch 3 verification
        public readonly List<byte[]> SentPackets = new List<byte[]>();
        public readonly List<string> Calls = new List<string>();
        public int LocalDuelDamageCalls;
        public int RemoteHurtCalls;
        public int CancelLobbyStartCalls;
        public int RequestLobbyStartCalls;

        // Death summary stubs
        private readonly Dictionary<int, PlayerRunStats> testStats = new Dictionary<int, PlayerRunStats>();
        private PlayerRunStats DeathSummaryStats(int slot) { PlayerRunStats s; return testStats.TryGetValue(slot, out s) ? s : null; }
        private tk2dBaseSprite AppendTeammatePickup(AmmonomiconPageRenderer r, Transform h, dfPanel p, int id)
        {
            GameObject go = new GameObject("Item_" + id);
            return go.AddComponent<tk2dSprite>();
        }
        private void StartDeathItemsClipping(AmmonomiconPageRenderer r, dfPanel p, List<tk2dBaseSprite> all) { }
        private void LogBoth(string s) { }

        // Cigarette stubs
        private bool LocalVitalsReady() { return true; }
        private void SendWorldPacket(byte[] pkt, Peer target) { SentPackets.Add(pkt); }
        private void BroadcastWorldPacket(byte[] pkt) { SentPackets.Add(pkt); }
        private void ClearPlayerCigarette() { }

        // Exploder stubs
        private static bool ExplosionVisualPrefabSafe(GameObject go, int depth) { return go != null; }
        private GameObject RentCompatExplosionSoundEmitter(Vector3 pos) { return new GameObject(); }

        // CoopPastDuel state
        private bool coopPastDuelActive = true, coopPastDuelCreditsTriggered;
        private uint coopPastDuelSequence = 10u;
        private ushort coopPastDuelRound = 2;
        private byte coopPastDuelAliveMask = 0x03, coopPastDuelParticipantMask = 0x03, coopPastDuelConnectedMask = 0x03;
        private byte coopPastDuelSpectatorMask = 0, coopPastDuelPhase = CoopPastDuelWire.PhaseFight;
        private byte coopPastDuelFlags = 0x01, coopPastDuelOvertimeMask = 0x03, coopPastDuelDialogueStep = 1, coopPastDuelDialogueSpeaker = 1;
        private int coopPastDuelWinner = CoopPastDuelWire.NoSlot;
        private readonly HashSet<ulong> duelConsumedHits = new HashSet<ulong>();
        private bool IsCoopPastScene() { return true; }
        private void ClearCoopPastDuel() { Calls.Add("ClearCoopPastDuel"); }
        private void BeginCoopPastDuel(CoopPastController c) { coopPastDuelActive = true; }
        private void PlaceLocalPlayerAtSafeDuelSpawn(byte m) { }
        private void SetCoopPastDuelInputLock(PlayerController p, bool l) { }
        private void ShowDuelDialogueLine(bool intro, byte step, byte spk) { }
        private void EnterDuelPhaseFight(bool ot, byte om) { coopPastDuelPhase = CoopPastDuelWire.PhaseFight; }
        private void ClearDuelDialogueBox() { }
        private void ReleaseCoopPastDuelCamera() { }
        private void AlignCoopLivesAfterDuelExit() { }
        private void ApplyLocalDuelDamage(float dmg, Vector2 dir, CoreDamageTypes t) { LocalDuelDamageCalls++; }
        private void TriggerRemoteHurtPresentation(int target) { RemoteHurtCalls++; }

        // PastScene state
        private sealed class StatusLogSample { }
        private sealed class PastSceneAssemblerStub { public void Clear() { } }
        private sealed class RushElevatorStub { public void StartCoroutine(IEnumerator r) { } public IEnumerator TriggerShortcut() { return null; } }
        private struct RushSelStub { public bool IsBossRush, IsSuperBossRush; public override bool Equals(object o) { return true; } public override int GetHashCode() { return 0; } }
        private enum RetiringVisualReason { Reset }
        private bool pastSceneViewAcquired, pastSceneLocked;
        private bool pastSceneActive, pastSceneIsPilot, pastSceneApplyingControl, pastSceneHostInitialScanComplete;
        private object pastSceneArk;
        private bool clientEndingAnthemPlayed, hostEndingWatchdogActive;
        private float pastSceneLastViewAt, pastSceneSampleAt, pastSceneControlAt, pastSceneDiscoverAt, pastSceneHostScanAt, pastSceneDiagAt, pastSceneControllerScanAt, pastSceneClientFogAt;
        private int pastSceneNextId, pastSceneSequence, pastSceneHostScanStage, pastSceneDiscoverStage;
        private PastSceneWire.Frame pastSceneViewFrame, pastSceneWorldFrame;
        private object pastScenePlayerFrame;
        private PlayerController pastScenePlayer;
        private CameraController pastSceneCamera;
        private bool pastSceneSavedManual, pastSceneSavedPause, pastSceneSavedVisible;
        private Vector3 pastSceneSavedPosition;
        private float pastSceneSavedZoom, pastSceneSavedCurrentZoom, pastSceneSavedFade, pastSceneSavedTubiness, pastSceneSavedBloom;
        private float pastSceneSavedSaturation, pastSceneSavedGamma;
        private Color pastSceneSavedFadeColor;
        private object pastSceneSavedCorePass, pastSceneSavedPreCamera;
        private bool pastSceneSavedGBuffer, pastSceneSavedFinalLayer, pastSceneSavedOcclusion, pastSceneSavedMinimap;
        private bool pastSceneSavedUICamera, pastSceneSavedLockToRoom, pastSceneSavedTransitioning;
        private SENaturalBloomAndDirtyLens pastSceneBloom;
        private Material pastClockDistortion, pastClockDesaturation;
        private GameObject pastSceneTunnelTemplate, pastSceneTunnelContainer, hostPastCompletePanel, hostPastCompletePanelSource, hostPastClockhair;
        private TerminatorStub clientPastTerminator, hostPastTerminator;
        private int pastSceneViewFlags;
        private Dungeonator.Dungeon arkSceneDungeon;
        private EndTimesNebulaController arkSceneNebula;
        private bool arkSceneSavedEndTimes, arkSceneSavedMinimap, arkSceneSavedNebulaActive;
        private object arkSceneSavedBackgroundCamera;
        private readonly PastSceneAssemblerStub pastSceneAssembler = new PastSceneAssemblerStub();
        private readonly Dictionary<PlayerController, bool> localArkScenePlayers = new Dictionary<PlayerController, bool>();
        private readonly Dictionary<Renderer, bool> localArkSceneRenderers = new Dictionary<Renderer, bool>();
        private readonly Dictionary<int, Material> pastScenePasses = new Dictionary<int, Material>();
        private readonly Dictionary<int, PastSceneVisual> pastSceneViews = new Dictionary<int, PastSceneVisual>();
        private readonly Dictionary<int, Transform> pastSceneTextAnchors = new Dictionary<int, Transform>();
        private readonly Dictionary<int, object> pastSceneBodies = new Dictionary<int, object>(), pastSceneTunnels = new Dictionary<int, object>();
        private readonly Dictionary<int, Camera> pastSceneCameras = new Dictionary<int, Camera>();
        private readonly Dictionary<int, object> pastSceneControllers = new Dictionary<int, object>(), hostPastSceneSources = new Dictionary<int, object>(), localPastSceneSources = new Dictionary<int, object>();
        private readonly Dictionary<object, int> localPastSceneTargets = new Dictionary<object, int>(), pastSceneIds = new Dictionary<object, int>();
        private readonly Dictionary<int, object> pastSceneControls = new Dictionary<int, object>(), pastSceneSends = new Dictionary<int, object>(), pastSceneLatestStates = new Dictionary<int, object>();
        private readonly Dictionary<int, object> pastSceneSampleStates = new Dictionary<int, object>(), pastSceneVfxPrefabs = new Dictionary<int, object>(), pastSceneTextures = new Dictionary<int, object>();
        private readonly Dictionary<int, object> pastSceneCollections = new Dictionary<int, object>(), hostPastSceneTexts = new Dictionary<int, object>(), pastSceneDeferredTargets = new Dictionary<int, object>();
        private readonly HashSet<int> pastSceneEndedBodies = new HashSet<int>(), pastSceneEndedViews = new HashSet<int>(), hostPastSceneTextIds = new HashSet<int>(), pastSceneShownTexts = new HashSet<int>(), pastSceneRemovedScratch = new HashSet<int>(), pastSceneRootScans = new HashSet<int>(), pastScenePrunedRoots = new HashSet<int>(), pastScenePrunedControllers = new HashSet<int>(), pastSceneSendIds = new HashSet<int>();
        private readonly Dictionary<int, dfPanel> clientPastCompletePanels = new Dictionary<int, dfPanel>();
        private StatusLogSample pastSceneQuadLog;
        private Component[] pastSceneCachedFog, pastSceneCachedDioramas, pastSceneCachedTunnels;
        private static readonly Component[] EmptyPastComponents = new Component[0];
        private static bool CoopPastDuelOwnsCamera() { return false; }
        private void ApplyArkSceneFollowers(bool hidden) { }
        private void ReleasePastSceneBody(int id, RetiringVisualReason r) { }
        private Texture ResolvePastSceneTexture(string s) { return null; }
        private void ClearClientPilotPastPlay() { }

        // Foyer stubs
        private byte lobbyRules = 1, lobbyAcks;
        private byte[] lobbyCharacterMask = new byte[4];
        private float lobbyBroadcastAt, lobbyPrepareAt, lobbyCountdownAt, lobbyRequestAt, lobbyNameAt, lobbyFoyerAt, lobbyHostLostAt = -1f;
        private bool lobbyReturning, lobbyReadyPending, SteamHasLobby, foyerRushFrozen;
        private RushElevatorStub foyerRushElevator = new RushElevatorStub();
        private RushSelStub? foyerRushSelection;
        private const float LobbyReconnectHoldSeconds = 30f;
        private void TickCultistFoyerOnlineState() { }
        private void TickTeamRoom() { }
        private void CancelLobbyStart() { CancelLobbyStartCalls++; }
        private bool LocalFoyerReady() { return false; }
        private void HideFoyerLobby() { }
        private void SetOwnLobbyReady(bool r) { }
        private void UpdateLobbyHolds() { }
        private void NoteMemberMaskChange(byte a, byte b) { }
        private byte ConnectedLobbyMembers() { return lobbyMembers; }
        private void ResetLobbyReadiness() { }
        private bool DuplicateCharactersAllowed() { return true; }
        private void CollectLobbyCharacterMask() { }
        private int FirstConflictSlot(byte m) { return 0; }
        private bool LobbyCharactersKnown() { return true; }
        private bool IsMainFoyerDoor(FoyerGungeonDoor d) { return false; }
        private bool UseFoyerRushAssembly() { return false; }
        private int CountLobbyMembers(byte m) { return 2; }
        private byte FoyerRushAssemblyMask() { return 0; }
        private byte FoyerAssemblyMask() { return lobbyMembers; }
        private bool EvaluateFoyerGate(FoyerGungeonDoor d, out int p, out int r) { p = 2; r = 2; return true; }
        private bool LobbyAdmissionsClear() { return true; }
        private bool LobbyExclusiveWorkClear() { return true; }
        private void RequestLobbyStart() { RequestLobbyStartCalls++; }
        private void NoteLobbyEvent(string s) { }
        private static string MenuText(string en, string zh) { return en; }
        private bool SetSteamRoomJoinable(bool v, string r) { return true; }
        private bool LobbyBindingsValid() { return true; }
        private string LobbyMissingMembers(byte m) { return ""; }
        private void StartSession() { }
        private void StartSession(bool a, bool b) { }
        private void BroadcastSessionState() { }
        private void SendLobbyState() { }
        private void SendLobbyReadyRequest() { }
        private void LeaveMultiplayerToMainMenu() { }
        private void SendOwnLobbyName() { }
        private void SendOwnFoyerReady() { }

        // Reconnect stubs
        private readonly HashSet<int> coopSignals = new HashSet<int>();
        private object gunSoulReset;
        private readonly List<int> pendingDrillRoomEvents = new List<int>();
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly List<int> pendingEnemyHits = new List<int>();
        private bool hasRosterRevision, personalPauseActive;
        private float sinceLastRx, helloTimer;
        private const float PeerTimeout = 8f;
        private enum LinkState { Connecting }
        private LinkState link;
        private string linkError;
        private void ResetRatMazeRecoveryBaseline() { }
        private void BeginGunSoulWorldRecovery() { }
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void SetCoopChestMode(bool v) { }
        private void ClearHeroSacrifice() { }
        private void CancelLocalClone() { }
        private void ClearBossAssemblies() { }
        private void ClearPingSnapshot() { }
        private void ClearPlayerShotState() { }
        private void ClearSuperhotClock() { }
        private void ClearNetworkChallengeRooms() { Calls.Add("ClearNetworkChallengeRooms"); }
        private void ClearRoomChallengePlaceables() { Calls.Add("ClearRoomChallengePlaceables"); }
        private void ClearGhostCorpses() { Calls.Add("ClearGhostCorpses"); }
        private void EndPersonalBook() { Calls.Add("EndPersonalBook"); }
        private void HandoffPersonalPause() { personalPauseActive = false; Calls.Add("HandoffPersonalPause"); }
        private void RemoveRemotePlayer(int slot) { }
        private void ClearGhosts() { }
        private void ResetMidRunJoinState() { }
        private void ResetMapTeleportPending() { Calls.Add("ResetMapTeleportPending"); }
        private void ProtectForRecovery() { }

        __DEATH_MEMBERS__
        __CIG_MEMBERS__
        __EXPLODER_MEMBERS__
        __DUEL_MEMBERS__
        __PAST_MEMBERS__
        __FOYER_MEMBERS__
        __RECONNECT_MEMBERS__

        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new Exception("ASSERT_FAIL: " + msg);
        }

        private static void TestBug015_DeathSummaryReArrange()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            AmmonomiconDeathPageController page = new AmmonomiconDeathPageController();
            AmmonomiconPageRenderer renderer = new AmmonomiconPageRenderer();
            dfPanel panel = new GameObject("AllItems").AddComponent<dfPanel>();
            p.deathSummaryRightRenderer = renderer;
            p.deathSummaryRightPageOwner = page;
            p.deathSummaryRightHost = panel.transform;
            p.deathSummaryRightPanel = panel;
            tk2dSprite s0 = new GameObject("s0").AddComponent<tk2dSprite>();
            tk2dSprite s2a = new GameObject("s2a").AddComponent<tk2dSprite>();
            tk2dSprite s2b = new GameObject("s2b").AddComponent<tk2dSprite>();
            p.deathSummaryEquipment.Add(new DeathSummaryCell { slot = 0, sprite = s0 });
            p.deathSummaryEquipment.Add(new DeathSummaryCell { slot = 2, sprite = s2a });
            p.deathSummaryEquipment.Add(new DeathSummaryCell { slot = 2, sprite = s2b });
            p.testStats[0] = new PlayerRunStats { participantId = Guid.NewGuid(), cardItems = new List<int> { 1 } };
            p.testStats[2] = new PlayerRunStats { participantId = Guid.NewGuid(), cardItems = new List<int> { 2, 3 } };

            // 1. Switching to slot 2 arranges ONLY slot 2 visible sprites (2 items, not all 3).
            p.deathSummarySlot = 2;
            p.ApplyDeathSummaryEquipmentPage(page, p.testStats[2], "2", new List<int> { 0, 2 });
            Assert(renderer.ArrangeCalls.Count == 1, "slot 2 initial arrange called once");
            Assert(renderer.ArrangeCalls[0].Count == 2 && ReferenceEquals(renderer.ArrangeCalls[0][0], s2a) && ReferenceEquals(renderer.ArrangeCalls[0][1], s2b),
                "slot 2 arrange excludes slot 0 hidden sprite");
            Assert(!s0.gameObject.activeSelf && s2a.gameObject.activeSelf && s2b.gameObject.activeSelf, "visibility matches slot 2");

            // 2. Repeating same slot + count does NOT re-call BoxArrangeItems every frame.
            p.ApplyDeathSummaryEquipmentPage(page, p.testStats[2], "2", new List<int> { 0, 2 });
            Assert(renderer.ArrangeCalls.Count == 1, "steady slot does not re-arrange per tick");

            // 3. Switching to slot 0 re-arranges ONLY slot 0 sprite.
            p.deathSummarySlot = 0;
            p.ApplyDeathSummaryEquipmentPage(page, p.testStats[0], "0", new List<int> { 0, 2 });
            Assert(renderer.ArrangeCalls.Count == 2 && renderer.ArrangeCalls[1].Count == 1 && ReferenceEquals(renderer.ArrangeCalls[1][0], s0),
                "slot 0 switch re-arranges only slot 0 sprite");

            // 4. Late-arriving slot 1 stats appended while viewing slot 1 invalidates arrangement & shows slot 1 item cleanly.
            p.testStats[1] = new PlayerRunStats { participantId = Guid.NewGuid(), cardItems = new List<int> { 99 } };
            p.deathSummarySlot = 1;
            p.ApplyDeathSummaryEquipmentPage(page, p.testStats[1], "1", new List<int> { 0, 1, 2 });
            // AppendMissingTeammateEquipment calls BoxArrangeItems once for all, then ApplyDeathSummaryEquipmentPage re-arranges slot 1 visible only!
            List<tk2dBaseSprite> lastCall = renderer.ArrangeCalls[renderer.ArrangeCalls.Count - 1];
            Assert(lastCall.Count == 1, "after late teammate append, final arrange shows only current slot 1 item");
            Console.WriteLine("PASS BUG-015");
        }

        private static void TestBug018_CigaretteIdleSilenceAndVisualDiff()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            GameObject root = new GameObject("Cig");
            tk2dSprite sp = root.AddComponent<tk2dSprite>();
            sp.renderer.sharedMaterial = new Material();
            root.AddComponent<tk2dSpriteAnimator>();
            GameObject smokeGo = new GameObject("Smoke");
            ParticleSystem ps = smokeGo.AddComponent<ParticleSystem>();
            ps.emission.enabled = false;
            p.cigaretteSources.Add(new CigaretteSource { Instance = 1, Root = root, Smoke = ps });

            // Initial frame -> EventMessage sent
            p.TickPlayerCigarette();
            Assert(p.SentPackets.Count == 1 && p.SentPackets[0][4] == PlayerCigaretteWire.EventMessage, "initial birth sends event");
            p.SentPackets.Clear();

            // 10 idle frames at ground rest with 0 particles -> ZERO packets!
            for (int i = 0; i < 10; i++)
            {
                Time.unscaledTime += 0.1f;
                p.TickPlayerCigarette();
            }
            Assert(p.SentPackets.Count == 0, "resting 0-particle cigarette sends 0 idle packets");

            // Moving root position even with 0 particles -> StateMessage sent, then silent again!
            root.transform.position = new Vector3(5f, 3f, 0f);
            Time.unscaledTime += 0.1f;
            p.TickPlayerCigarette();
            Assert(p.SentPackets.Count == 1 && p.SentPackets[0][4] == PlayerCigaretteWire.StateMessage, "kicked 0-particle cigarette sends state");
            p.SentPackets.Clear();
            Time.unscaledTime += 0.1f;
            p.TickPlayerCigarette();
            Assert(p.SentPackets.Count == 0, "kicked cigarette goes silent once still again");

            // Pitfall material shader + OverrideColor with 0 particles -> StateMessage sent!
            sp.renderer.sharedMaterial = new Material { shader = new Shader { name = PlayerCigaretteWire.PitfallShader }, overrideColor = new Color(0f, 0f, 0f, 0.5f) };
            Time.unscaledTime += 0.1f;
            p.TickPlayerCigarette();
            Assert(p.SentPackets.Count == 1, "pitfall fade with 0 particles sends state");
            p.SentPackets.Clear();

            // Deactivating root (RootVisible false) with 0 particles -> StateMessage sent!
            root.SetActive(false);
            Time.unscaledTime += 0.1f;
            p.TickPlayerCigarette();
            Assert(p.SentPackets.Count == 1, "root hide with 0 particles sends state");
            Console.WriteLine("PASS BUG-018");
        }

        private static void TestBug021_ExploderColdCacheLazyIndex()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            GameObject defFx = new GameObject("DefFx");
            GameObject smallFx = new GameObject("SmallFx");
            GameObject customFx = new GameObject("CustomModIceBlast");
            GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData = new ExplosionData { effect = defFx };
            GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultSmallExplosionData = new ExplosionData { effect = smallFx };
            PickupObject item = new PickupObject();
            GameObject itemGo = new GameObject("IceItem");
            item.gameObject = itemGo;
            itemGo.components.Add(item);
            CustomExplodingComp comp = new CustomExplodingComp { gameObject = itemGo, customExplosion = new ExplosionData { effect = customFx } };
            itemGo.components.Add(comp);
            PickupObjectDatabase.Instance.Objects.Add(item);

            CompatExploderVfxWire.Frame fCustom = new CompatExploderVfxWire.Frame { EffectHash = CompatExploderVfxWire.HashEffectName("CustomModIceBlast") };
            p.ReplayCompatExploderVisual(ref fCustom);
            Assert(SpawnManager.SpawnCount == 1 && ReferenceEquals(SpawnManager.LastSpawnedPrefab, customFx), "custom db explosion resolved without prior capture");

            CompatExploderVfxWire.Frame fSmall = new CompatExploderVfxWire.Frame { EffectHash = CompatExploderVfxWire.HashEffectName("SmallFx") };
            p.ReplayCompatExploderVisual(ref fSmall);
            Assert(SpawnManager.SpawnCount == 2 && ReferenceEquals(SpawnManager.LastSpawnedPrefab, smallFx), "shared small explosion resolved without prior capture");
            Assert(p.compatExploderPrefabsIndexed, "database indexed flag set after first scan");
            Console.WriteLine("PASS BUG-021");
        }

        private static void TestBug022_CoopPastDuelHitOrderingAndDedup()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            p.coopPastDuelActive = true;
            p.coopPastDuelPhase = CoopPastDuelWire.PhaseFight;
            p.coopPastDuelRound = 2;
            p.coopPastDuelSequence = 20u;
            p.coopPastDuelAliveMask = 0x07;
            p.coopPastDuelOvertimeMask = 0x05;
            p.coopPastDuelDialogueStep = 1;

            // 1. Out-of-order unique hit in current round (seq 18 < 20) applies once and does NOT rewind seq or overtimeMask!
            byte[] oooHit = CoopPastDuelWire.BuildHit(18u, 2, 0x03, 0x07, 0x07, 0, 1, 77u, 0.5f, 0, 1f, 0f, 1f, 1f, CoopPastDuelWire.AttackProjectile, 0u, WireProtocol.Revision);
            p.HandleCoopPastDuel(oooHit);
            Assert(p.LocalDuelDamageCalls == 1, "out-of-order current-round hit applies once");
            Assert(p.coopPastDuelSequence == 20u, "out-of-order hit does not rewind sequence");
            Assert(p.coopPastDuelOvertimeMask == 0x05 && p.coopPastDuelDialogueStep == 1, "hit does not clobber overtime/dialogue");
            Assert(p.coopPastDuelAliveMask == 0x07, "older seq hit does not overwrite alive mask");

            // 2. UDP duplicate of exact same hit with higher seq (25) is dropped by duelConsumedHits!
            byte[] dupHit = CoopPastDuelWire.BuildHit(25u, 2, 0x03, 0x07, 0x07, 0, 1, 77u, 0.5f, 0, 1f, 0f, 1f, 1f, CoopPastDuelWire.AttackProjectile, 0u, WireProtocol.Revision);
            p.HandleCoopPastDuel(dupHit);
            Assert(p.LocalDuelDamageCalls == 1, "retransmitted same hit blocked by dedup");

            // 3. Delayed prior-round hit (Round 1 during Round 2) rejected completely!
            byte[] oldRoundHit = CoopPastDuelWire.BuildHit(30u, 1, 0x03, 0x07, 0x07, 0, 1, 88u, 0.5f, 0, 1f, 0f, 1f, 1f, CoopPastDuelWire.AttackProjectile, 0u, WireProtocol.Revision);
            p.HandleCoopPastDuel(oldRoundHit);
            Assert(p.LocalDuelDamageCalls == 1 && p.coopPastDuelRound == 2 && p.coopPastDuelSequence == 20u, "prior-round hit rejected without rewinding round/seq");

            // 4. Fresh higher-seq hit (seq 26, ShotId 79) applies AND updates sequence/aliveMask safely without wiping overtimeMask!
            byte[] freshHit = CoopPastDuelWire.BuildHit(26u, 2, 0x03, 0x07, 0x07, 0, 1, 79u, 0.5f, 0, 1f, 0f, 1f, 1f, CoopPastDuelWire.AttackProjectile, 0u, WireProtocol.Revision);
            p.HandleCoopPastDuel(freshHit);
            Assert(p.LocalDuelDamageCalls == 2 && p.coopPastDuelSequence == 26u && p.coopPastDuelAliveMask == 0x03 && p.coopPastDuelOvertimeMask == 0x05,
                "newer hit advances seq and aliveMask cleanly");
            Console.WriteLine("PASS BUG-022");
        }

        private static void TestBug023_PastScenePlayerSwapUnlock()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = true };
            PlayerController pilot = new PlayerController();
            PlayerController ship = new PlayerController();
            GameManager.Instance.PrimaryPlayer = pilot;
            p.pastSceneViewFrame = new PastSceneWire.Frame();
            p.pastSceneViewFrame.Values[11] = 1f; // locked

            p.ApplyPastSceneView();
            Assert(pilot.InputOverrides.Contains(PastSceneInput) && p.pastScenePlayer == pilot, "pilot locked on first view frame");

            // Swap to ship while view lock is active!
            GameManager.Instance.PrimaryPlayer = ship;
            p.ApplyPastSceneView();
            Assert(!pilot.InputOverrides.Contains(PastSceneInput), "old pilot unlocked on swap");
            Assert(ship.InputOverrides.Contains(PastSceneInput) && p.pastScenePlayer == ship, "new ship locked and tracked on swap");

            // Swap once more to a third player right before ClearPastScene without an intermediate view frame
            PlayerController postCutscenePlayer = new PlayerController();
            postCutscenePlayer.SetInputOverride(PastSceneInput);
            GameManager.Instance.PrimaryPlayer = postCutscenePlayer;
            p.ClearPastScene();
            Assert(!ship.InputOverrides.Contains(PastSceneInput) && !postCutscenePlayer.InputOverrides.Contains(PastSceneInput),
                "ClearPastScene unlocks both pastScenePlayer and current PrimaryPlayer");
            Console.WriteLine("PASS BUG-023");
        }

        private static void TestBug025_FoyerPersonalPauseGate()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { hosting = true, IsClient = false, sessionStarted = false };
            GameManager.Instance = new GameManager { IsFoyer = true, IsPaused = false, PrimaryPlayer = new PlayerController() };
            p.lobbyMembers = 0x03;
            p.lobbyFoyerMask = 0x03;
            p.lobbyStage = 2;
            p.personalPauseActive = true;

            p.TickFoyerLobby(0.016f);
            Assert(p.CancelLobbyStartCalls == 1, "personalPauseActive cancels active countdown in TickFoyerLobby");

            p.lobbyStage = 0;
            p.TickFoyerGate(0.016f);
            Assert(p.RequestLobbyStartCalls == 0, "personalPauseActive blocks RequestLobbyStart in TickFoyerGate");

            p.personalPauseActive = false;
            p.TickFoyerGate(0.016f);
            Assert(p.RequestLobbyStartCalls == 1, "clearing personalPauseActive allows RequestLobbyStart");
            Console.WriteLine("PASS BUG-025");
        }

        private static void TestBug026_ReconnectClearsChallengeCorpsePause()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            p.personalPauseActive = true;
            p.ResetCurrentClientForReconnect();
            Assert(p.Calls.Contains("ClearNetworkChallengeRooms"), "reconnect clears network challenge rooms");
            Assert(p.Calls.Contains("ClearRoomChallengePlaceables"), "reconnect clears challenge placeables");
            Assert(p.Calls.Contains("ClearGhostCorpses"), "reconnect clears local ghost corpse");
            Assert(p.Calls.Contains("ResetMapTeleportPending"), "reconnect clears pending map teleport");
            Assert(p.Calls.Contains("EndPersonalBook") && p.Calls.Contains("HandoffPersonalPause") && !p.personalPauseActive,
                "reconnect closes personal book and hands off personal pause when active");

            p.Calls.Clear();
            p.personalPauseActive = false;
            p.ResetCurrentClientForReconnect();
            Assert(!p.Calls.Contains("EndPersonalBook") && !p.Calls.Contains("HandoffPersonalPause"),
                "reconnect skips personal book/pause handoff when not active");
            Console.WriteLine("PASS BUG-026");
        }

        public static int Main()
        {
            try
            {
                TestBug015_DeathSummaryReArrange();
                TestBug018_CigaretteIdleSilenceAndVisualDiff();
                TestBug021_ExploderColdCacheLazyIndex();
                TestBug022_CoopPastDuelHitOrderingAndDedup();
                TestBug023_PastScenePlayerSwapUnlock();
                TestBug025_FoyerPersonalPauseGate();
                TestBug026_ReconnectClearsChallengeCorpsePause();
                Console.WriteLine("BATCH3_P1_FIXES PASS 7/7");
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("ERR: " + ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
                return 1;
            }
        }
    }
}
'@

$code = $testCs.Replace('__DEATH_MEMBERS__', $deathMembers)
$code = $code.Replace('__CIG_MEMBERS__', $cigMembers)
$code = $code.Replace('__EXPLODER_MEMBERS__', $exploderMembers)
$code = $code.Replace('__DUEL_MEMBERS__', $duelMembers)
$code = $code.Replace('__PAST_MEMBERS__', $pastMembers)
$code = $code.Replace('__FOYER_MEMBERS__', $foyerMembers)
$code = $code.Replace('__RECONNECT_MEMBERS__', $reconnectMembers)

$outDir = Join-Path $env:TEMP ('etgm-batch3-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $outDir
try {
    $harnessPath = Join-Path $outDir 'Batch3Harness.cs'
    [IO.File]::WriteAllText($harnessPath, $code, [Text.UTF8Encoding]::new($false))
    $exePath = Join-Path $outDir 'Batch3Tests.exe'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $sources = @(
        $harnessPath,
        (Join-Path $srcDir 'PlayerCigaretteWire.cs'),
        (Join-Path $srcDir 'EtgMultiplayerCompatExploderVfx.cs').Replace('.cs', '') # placeholder avoided below
    )
    # Extract wire/gate types cleanly without duplicate EtgMultiplayerPlugin partial
    $exploderTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $srcDir 'EtgMultiplayerCompatExploderVfx.cs'))).GetRoot()
    $exploderWire = ($exploderTree.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and $_.Identifier.ValueText -in @('CompatVfxEventOwner', 'CompatExploderSuppressReason')) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -in @('CompatExploderVfxWire', 'CompatExploderVfxGate'))
    } | ForEach-Object { $_.ToFullString() }) -join "`n"
    $exploderWirePath = Join-Path $outDir 'ExploderWire.cs'
    [IO.File]::WriteAllText($exploderWirePath, "using System; using System.Collections.Generic; using System.Runtime.InteropServices; using UnityEngine; namespace EtgMultiplayer {`n$exploderWire`n}", [Text.UTF8Encoding]::new($false))

    $allSources = @(
        $harnessPath,
        $exploderWirePath,
        (Join-Path $srcDir 'PlayerCigaretteWire.cs'),
        (Join-Path $srcDir 'EtgMultiplayerLobbyRules.cs'),
        (Join-Path $srcDir 'EtgMultiplayerCoopPastDuelWire.cs'),
        (Join-Path $srcDir 'EtgMultiplayerCoopPastDuelRules.cs')
    )
    $compileOut = & $csc /nologo /noconfig /utf8output /langversion:5 /nowarn:0169,0414,0649 `
        "/r:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\mscorlib.dll" `
        "/r:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\System.dll" `
        "/r:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\System.Core.dll" `
        "/out:$exePath" @allSources 2>&1
    if ($LASTEXITCODE -ne 0) {
        $compileOut | ForEach-Object { Write-Output $_ }
        throw 'BATCH3_TEST_COMPILE_FAILED'
    }
    $runOut = & $exePath 2>&1
    $runOut | ForEach-Object { Write-Output $_ }
    if ($LASTEXITCODE -ne 0) { throw 'BATCH3_TEST_RUN_FAILED' }
} finally {
    if (Test-Path -LiteralPath $outDir) { Remove-Item -LiteralPath $outDir -Recurse -Force -ErrorAction SilentlyContinue }
}
