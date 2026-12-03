// Unity/tk2d boundary for the real MakeGhost -> DriveGhostAnimation -> ApplyRemoteCostume path.
// Materials and clip frames have distinct identities. No renderer, Unity lifecycle or pixels run here.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r=r; this.g=g; this.b=b; this.a=a; }
        public static Color clear;
        public static bool operator ==(Color x, Color y) { return x.Equals(y); }
        public static bool operator !=(Color x, Color y) { return !x.Equals(y); }
        public override bool Equals(object other) { return base.Equals(other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public struct Vector4 { public float x; }
    public class Texture : Object { }
    public class Shader : Object
    {
        private static readonly List<string> properties = new List<string>();
        public static int PropertyToID(string property)
        {
            int index = properties.IndexOf(property);
            if (index >= 0) return index;
            properties.Add(property);
            return properties.Count - 1;
        }
        internal static string PropertyName(int id) { return properties[id]; }
    }
    public class Material : Object
    {
        private readonly Dictionary<int, Color> colors = new Dictionary<int, Color>();
        private readonly Dictionary<int, Vector4> vectors = new Dictionary<int, Vector4>();
        public Shader shader = new Shader();
        public Texture mainTexture = new Texture();
        public Color appliedColor;
        public void CopyPropertiesFromMaterial(Material source) { mainTexture = source.mainTexture; }
        public bool HasProperty(string property) { return property != "_PaletteTex"; }
        public Texture GetTexture(string property) { return property == "_MainTex" ? mainTexture : null; }
        public void SetTexture(string property, Texture value) { }
        public float GetFloat(string property) { return 0; }
        public void SetFloat(string property, float value) { }
        public Vector4 GetVector(string property) { return new Vector4(); }
        public void SetVector(string property, Vector4 value) { }
        public void SetColor(string property, Color value) { SetColor(Shader.PropertyToID(property), value); }
        public bool HasProperty(int property) { return HasProperty(Shader.PropertyName(property)); }
        public Color GetColor(int property) { Color value; return colors.TryGetValue(property, out value) ? value : new Color(); }
        public void SetColor(int property, Color value)
        {
            colors[property] = value;
            if (Shader.PropertyName(property) == "_OverrideColor") appliedColor = value;
        }
        public Vector4 GetVector(int property) { Vector4 value; return vectors.TryGetValue(property, out value) ? value : new Vector4(); }
        public void SetVector(int property, Vector4 value) { vectors[property] = value; }
        public int GetInstanceID() { return GetHashCode(); }
    }
    public partial class Renderer
    {
        public bool isVisible { get { return enabled; } }
        public Material sharedMaterial;
        private Material instance;
        public Material material { get {
            if (instance != sharedMaterial && sharedMaterial != null) {
                instance = new Material { shader = sharedMaterial.shader }; instance.CopyPropertiesFromMaterial(sharedMaterial);
                sharedMaterial = instance;
            }
            return sharedMaterial;
        } }
    }
    public class MeshRenderer : Renderer { }
    public class MeshFilter : Component { }
    public class Collider : Component { }
    public class Rigidbody : Component { }
    public class MonoBehaviour : Behaviour { }
    public partial class Transform
    {
        public Vector3 localScale = new Vector3(1,1,1), localPosition;
        public Transform parent;
        public int childCount { get { return gameObject.children.Count; } }
        public Transform GetChild(int index) { return gameObject.children[index].transform; }
    }
    public partial class GameObject
    {
        public readonly List<GameObject> children = new List<GameObject>();
        private readonly List<Component> components = new List<Component>();
        public Action onClone;
        public T AddComponent<T>() where T : Component, new() {
            T c = new T { gameObject = this }; components.Add(c); return c;
        }
        private List<T> Own<T>() where T : class {
            var list = new List<T>();
            foreach (object c in components) if (c is T) list.Add((T)c);
            if (transform is T) list.Add(transform as T);
            if (playerController is T) list.Add(playerController as T);
            foreach (var c in renderers) if (c is T) list.Add(c as T);
            foreach (var c in listeners) if (c is T) list.Add(c as T);
            return list;
        }
        private T VisualComponent<T>() where T : class { var own = Own<T>(); return own.Count > 0 ? own[0] : null; }
        private List<T> VisualComponentsInChildren<T>() where T : class {
            var all = Own<T>(); foreach (var c in children) if (!c.destroyed) all.AddRange(c.VisualComponentsInChildren<T>());
            return all;
        }
        public T GetComponentInChildren<T>(bool inactive) where T : class {
            var all = VisualComponentsInChildren<T>(); return all.Count > 0 ? all[0] : null;
        }
        public void AddChild(GameObject child) { children.Add(child); child.transform.parent = transform; child.transform.name = child.name; }
        private void CloneVisualChildrenInto(GameObject clone) {
            foreach (GameObject original in children) {
                GameObject child = original.CloneForFixture(); clone.AddChild(child);
                var src = original.GetComponent<tk2dSprite>();
                if (src == null) continue;
                child.AddComponent<MeshRenderer>();
                var sprite = child.AddComponent<tk2dSprite>(); sprite.SetSprite(src.Collection, src.spriteId);
                var animator = child.AddComponent<tk2dSpriteAnimator>(); animator.Library = original.GetComponent<tk2dSpriteAnimator>().Library;
                animator.DefaultClipId = original.GetComponent<tk2dSpriteAnimator>().DefaultClipId;
                animator.playAutomatically = true;
                if (original.name == "PlayerSprite" && clone.playerController != null) clone.playerController.sprite = sprite;
            }
        }
    }
}

public class tk2dSpriteCollectionData : UnityEngine.Object { public Material material = new Material(); }
public partial class tk2dBaseSprite
{
    public Renderer renderer { get { return GetComponent<Renderer>(); } }
    public int OverrideMaterialMode, spriteId;
    public bool usesOverrideMaterial { get { return OverrideMaterialMode != 0; } set { OverrideMaterialMode = value ? Math.Max(1, OverrideMaterialMode) : 0; } }
    public tk2dSpriteCollectionData Collection;
    public Vector3 scale = new Vector3(1,1,1);
    public Color color;
    public float HeightOffGround;
    public bool IsPerpendicular;
    public void SetSprite(tk2dSpriteCollectionData col, int id) { Collection = col; spriteId = id; Build(); }
    public void Build() {
        if (!usesOverrideMaterial || renderer.sharedMaterial == null) renderer.sharedMaterial = Collection.material;
        else if (OverrideMaterialMode == 1) renderer.sharedMaterial.mainTexture = Collection.material.mainTexture;
    }
    public void UpdateZDepth() { }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; public int spriteId; }
public class tk2dSpriteAnimationClip { public string name; public float fps = 5; public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimation : UnityEngine.Object {
    public tk2dSpriteAnimationClip[] clips;
    public tk2dSpriteAnimationClip GetClipByName(string name) { int i = GetClipIdByName(name); return i >= 0 ? clips[i] : null; }
    public int GetClipIdByName(string name) {
        for (int i=0;i<clips.Length;i++) if (clips[i].name == name) return i;
        return -1;
    }
}
public class tk2dSpriteAnimator : MonoBehaviour
{
    public tk2dSpriteAnimation Library;
    public int DefaultClipId;
    public tk2dSpriteAnimationClip DefaultClip { get { return DefaultClipId >= 0 && DefaultClipId < Library.clips.Length ? Library.clips[DefaultClipId] : null; } }
    public tk2dSpriteAnimationClip CurrentClip;
    int currentFrame;
    public int CurrentFrame { get { if (CurrentClip == null) throw new NullReferenceException("native CurrentFrame reads CurrentClip.wrapMode"); return currentFrame; } }
    public bool playAutomatically, MuteAudio;
    public void Stop() { }
    public void ForceClearCurrentClip() { CurrentClip = null; }
    public void StopAndResetFrame() { if (CurrentClip != null) SetFrame(0, false); }
    public void Play(string name) { Play(GetClipByName(name)); }
    public void Play(tk2dSpriteAnimationClip clip) { Play(clip, 0, 0); }
    public void Play(tk2dSpriteAnimationClip clip, float t, float fps) {
        if (clip == null) return;
        CurrentClip = clip; SetFrame((int)(t*clip.fps), false);
    }
    public void SetFrame(int index, bool triggerEvents) {
        var frame = CurrentClip.frames[index]; currentFrame = index; GetComponent<tk2dBaseSprite>().SetSprite(frame.spriteCollection, frame.spriteId);
    }
    public tk2dSpriteAnimationClip GetClipByName(string name) { return Library.GetClipByName(name); }
}
public class PlayerSpaceshipController : PlayerController { public Texture PaletteTex; public tk2dSpriteAnimation TimefallCorpseLibrary; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<int,GameObject> ghostMinimapIcons = new Dictionary<int,GameObject>();
        private sealed class RemotePresentation { public Material ghostMaterial; public float ghostShaderFlag; }
        private RemotePresentation PresentationFor(int slot) { return new RemotePresentation(); }
        private sealed class CoopLife { public bool downed; }
        private readonly Dictionary<int,CoopLife> coopLives = new Dictionary<int,CoopLife>();
        private static Color GhostFormColor;
        private void LogBoth(string message) { }
        private void ApplyGhostShipRotation(Peer p, tk2dBaseSprite sprite, bool rolling) { }
        private static Color SlotColor(int slot) { return new Color(1,1,1,1); }

        private static tk2dSpriteAnimation Library(string tag, int id) {
            var art = new tk2dSpriteCollectionData { name = tag }; var clips = new tk2dSpriteAnimationClip[2];
            for (int i=0; i<clips.Length; i++) clips[i] = new tk2dSpriteAnimationClip { name = i == 0 ? "idle" : "run", frames = new[] {
                new tk2dSpriteAnimationFrame { spriteCollection = art, spriteId = id+i*2 }, new tk2dSpriteAnimationFrame { spriteCollection = art, spriteId = id+i*2+1 } } };
            return new tk2dSpriteAnimation { clips = clips, name = tag };
        }
        private static void AddVisuals(GameObject prefab, int id) {
            var lib = Library(prefab.name, id);
            var body = new GameObject("PlayerSprite"); prefab.AddChild(body); body.AddComponent<MeshRenderer>();
            body.AddComponent<tk2dSprite>().SetSprite(lib.clips[0].frames[0].spriteCollection, id);
            body.AddComponent<tk2dSpriteAnimator>().Library = lib;
            prefab.playerController.AlternateCostumeLibrary = Library(prefab.name+"Alt", id+30);
            prefab.playerController.minimapIconPrefab = new GameObject(prefab.name+"Icon");
        }
        private static string CheckGhostPlayback(EtgMultiplayerPlugin plugin, Peer p, GameObject ghost, GameObject source) {
            var art = FindBodySprite(source); var body = FindBodySprite(ghost);
            if (body == null || body.Collection != art.Collection || body.spriteId != art.spriteId || !body.renderer.enabled)
                return "initial body=" + (body == null || body.Collection == null ? "missing" : body.Collection.name+":"+body.spriteId) + " expected=" + art.Collection.name+":"+art.spriteId;
            var animator = FindBodyAnimator(ghost); if (animator == null) return "visible body lacks animator";
            foreach (bool alt in new[] {false, true, false}) {
                p.remoteAltCostume = alt; p.presClip = alt ? (byte)0 : (byte)1; p.presFrame = 1; p.presFlip = true; p.presSprX = 2;
                var srcAnim = FindBodyAnimator(source); srcAnim.Play(srcAnim.Library.clips[p.presClip]);
                byte flags; p.presClip = plugin.SampleClip(srcAnim,p.charIdentity,out flags); p.presClipFlags = (byte)(flags | (alt ? FlagAltCostume : 0));
                p.hasRemoteOverrideColor = true; p.remoteOverrideColor = new Color(0.2f,0.3f,0.4f,1);
                plugin.DriveGhostAnimation(p, p.assignedSlot, ghost);
                var lib = alt ? source.playerController.AlternateCostumeLibrary : FindBodyAnimator(source).Library;
                var clip = lib.GetClipByName(srcAnim.CurrentClip.name); var frame = clip.frames[1];
                if (animator.Library != lib || animator.CurrentClip != clip || body.Collection != frame.spriteCollection || body.spriteId != frame.spriteId)
                    return "wrong replay clip/atlas/frame (alt=" + alt + ")";
                if (!body.FlipX || body.transform.localPosition.x != 2 || body.renderer.material.appliedColor != p.remoteOverrideColor || !body.renderer.enabled)
                    return "presentation did not target the rendered body";
                if (body.renderer.material.mainTexture != frame.spriteCollection.material.mainTexture) return "wrong rendered atlas";
            }
            return null;
        }
        // Real base-library ordering from shared_auto_001: Convict idle=4, Pilot idle=0 / death=4,
        // Marine idle=4. Exercise an additional registered skin with a deliberately different order.
        private static string CrossLibraryPose(bool registered) {
            var pilot = BraveResources.Table["PlayerVanilla_Pilot"];
            var convict = BraveResources.Table["PlayerVanilla_Convict"];
            var receiverSource = registered ? MakeCharacterPrefab("Costumed42", (PlayableCharacters)42, true) : pilot;
            var pilotLib = FindBodyAnimator(pilot).Library;
            var convictLib = FindBodyAnimator(convict).Library;
            SetClipOrder(pilotLib, "idle", "idle_bw", "run_right", "run_right_bw", "death");
            var convictNames = new string[76];
            for (int i=0;i<convictNames.Length;i++) convictNames[i]="unused";
            convictNames[0]="dodge"; convictNames[4]="idle"; convictNames[5]="idle_bw";
            convictNames[12]="run_right"; convictNames[75]="custom_action";
            SetClipOrder(convictLib, convictNames);
            var localLoop = FindBodyAnimator(convict); var sender = new EtgMultiplayerPlugin();
            var receiver = new EtgMultiplayerPlugin(); var peer = new Peer {charIdentity = registered ? (byte)42 : (byte)43};
            if (registered) {
#if HAS_COMPAT_SHADOW_CHAR
                SetClipOrder(FindBodyAnimator(receiverSource).Library, "death", "idle", "run_right");
                SetClipOrder(receiverSource.playerController.AlternateCostumeLibrary, "idle", "run_right", "death");
                CompatApi.RegisterShadowCharacterPrefab(peer.charIdentity,receiverSource);
#else
                return "registration unavailable";
#endif
            }
            var ghost = receiver.MakeGhost(peer); var drawn = FindBodyAnimator(ghost); var body = FindBodySprite(ghost);
            foreach (string action in new[] {"idle", "run_right", "idle_bw", "custom_action"}) {
                localLoop.Play(action);
                byte flags; peer.presClip = sender.SampleClip(localLoop,peer.charIdentity,out flags); peer.presFrame = 1;
                bool alternate = registered && action == "run_right";
                peer.presClipFlags = (byte)(flags | (alternate ? FlagAltCostume : 0));
                peer.remoteAltCostume = false; // the newest pose already changed back while the alternate is buffered
                receiver.DriveGhostAnimation(peer,peer.assignedSlot,ghost);
                var expectedLibrary = alternate ? receiverSource.playerController.AlternateCostumeLibrary : FindBodyAnimator(receiverSource).Library;
                if (drawn.Library != expectedLibrary) return "wrong displayed costume library for " + action;
                string expected = action == "custom_action" || (registered && action == "idle_bw") ? "idle" : action;
                if (drawn.CurrentClip == null || drawn.CurrentClip.name != expected)
                    return action+" sourceIndex="+Array.IndexOf(convictLib.clips,localLoop.CurrentClip)+" wire="+peer.presClip+" rendered="+(drawn.CurrentClip == null ? "<none>" : drawn.CurrentClip.name);
                var expectedFrame = drawn.CurrentClip.frames[drawn.CurrentFrame];
                if (body.Collection != expectedFrame.spriteCollection || body.spriteId != expectedFrame.spriteId) return "body does not display the selected frame";
            }
            localLoop.Play("idle");
            if (sender.SampleClip(localLoop,(int)PlayableCharacters.Convict) != 4) return "vanilla pose was recoded";
            receiver.ghostShips.Add(peer.assignedSlot);
            receiver.ghostWantsShip = sender.ghostWantsShip = true;
            var ship = BraveResources.Table["PlayerCoopShip"];
            var shipLib = FindBodyAnimator(ship).Library;
            SetClipOrder(shipLib,"idle_e","fire_e","dodgeroll_e","idle_n","fire_n");
            var shipGhost = receiver.MakeGhost(peer);
            peer.presClip = sender.SampleClip(localLoop,peer.charIdentity);
            receiver.DriveGhostAnimation(peer,peer.assignedSlot,shipGhost);
            return peer.presClip == 4 && FindBodyAnimator(shipGhost).CurrentClip == shipLib.clips[4] ? null : "Past ship pose was recoded";
        }
        private static void SetClipOrder(tk2dSpriteAnimation lib, params string[] names) {
            var art = lib.clips[0].frames[0].spriteCollection;
            lib.clips = new tk2dSpriteAnimationClip[names.Length];
            for (int i=0;i<names.Length;i++) lib.clips[i] = new tk2dSpriteAnimationClip {name=names[i], frames=new[] {
                new tk2dSpriteAnimationFrame {spriteCollection=art,spriteId=i*2}, new tk2dSpriteAnimationFrame {spriteCollection=art,spriteId=i*2+1} }};
        }
        private static void VisibleCases() {
            TransitionCases();
            Check("custom-convict-idle-is-not-pilot-death", delegate { return CrossLibraryPose(false); });
            Check("custom-distinct-registered-library-order", delegate { return CrossLibraryPose(true); });
            Check("custom-visible-unregistered-pilot-animation", delegate {
                var plugin = new EtgMultiplayerPlugin(); var p = new Peer { charIdentity = 11 };
                return CheckGhostPlayback(plugin,p,plugin.MakeGhost(p),BraveResources.Table["PlayerVanilla_Pilot"]);
            });
            Check("custom-visible-registered-body-and-costumes", delegate {
#if HAS_COMPAT_SHADOW_CHAR
                var source = MakeCharacterPrefab("Custom254", (PlayableCharacters)254, true);
                var art = FindBodySprite(source); art.usesOverrideMaterial = true;
                var authored = art.renderer.material; authored.shader = new Shader {name="authored"};
                int awakes = 0; source.onClone = delegate { awakes++; }; source.playerController.minimapIconPrefab.onClone = source.onClone;
                if (!CompatApi.RegisterShadowCharacterPrefab(254,source)) return "registration failed";
                var plugin = new EtgMultiplayerPlugin(); var p = new Peer {charIdentity=254}; var ghost = plugin.MakeGhost(p);
                var error = CheckGhostPlayback(plugin,p,ghost,source); if (error != null) return error;
                var mat = FindBodySprite(ghost).renderer.material;
                if (mat == authored || mat.shader != authored.shader || authored.appliedColor == p.remoteOverrideColor) return "shared or lost authored material";
                UnityEngine.Object.Instantiate(plugin.ghostMinimapIcons[p.assignedSlot]);
                if (awakes != 0) return "registered clone callback fired " + awakes + " times";
                return null;
#else
                return "no registration API on this baseline";
#endif
            });
            Check("vanilla-visible-0-to-10-and-past-ship", delegate {
                var plugin = new EtgMultiplayerPlugin(); var p = new Peer();
                for (byte i=0;i<=10;i++) {
                    p.charIdentity=i; var source = BraveResources.Table["PlayerVanilla_"+((PlayableCharacters)i)];
                    var error = CheckGhostPlayback(plugin,p,plugin.MakeGhost(p),source); if (error != null) return error;
                }
                plugin.ghostWantsShip=true;
                foreach (byte id in new byte[]{0,254}) { p.charIdentity=id; var ghost=plugin.MakeGhost(p);
                    if (ghost == null || FindBodySprite(ghost).Collection != FindBodySprite(BraveResources.Table["PlayerCoopShip"]).Collection) return "missing Past ship for " + id; }
                return null;
            });
            Check("unknown-255-keeps-legacy-visible-fallback-and-no-rig", delegate {
                var plugin = new EtgMultiplayerPlugin(); var p = new Peer {charIdentity=255}; var ghost = plugin.MakeGhost(p);
                if (FindBodySprite(ghost).Collection != GameManager.Instance.PrimaryPlayer.sprite.Collection || FindBodyAnimator(ghost)!=null) return "unknown used custom body";
                return plugin.CreateShadowPeerRig(p,ghost)==null ? null : "unknown acquired a gun rig";
            });
        }
    }
}
