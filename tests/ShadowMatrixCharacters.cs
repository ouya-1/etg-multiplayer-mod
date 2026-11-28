// Only compiled for the optional character scenarios. No compile-time dependency on either DLL under test.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Lives on the inactive template root, not the artwork. Copying the entire root into a live scene
// runs this component even if the copy is stripped later in the same frame.
public sealed class ShadowMatrixCharacterBehaviour : MonoBehaviour
{
    public static int activations;
    private void Awake() { activations++; }
}

public sealed partial class ShadowMatrixProbe
{
    private const int RegisteredCharacter = 42, UnregisteredCharacter = 43, CharacterGun = 15;
    private bool characterVisualPassed = true;
    private CharacterObservation recordingCharacter;
    private readonly List<uint> builtIdentitySequences = new List<uint>();

    [Serializable]
    private sealed class CharacterObservation
    {
        public string role, phase, expectedBody, participant, expectedLibrary, bodyLibrary, bodyCollection,
            bodySprite, bodyTexture, rigLibrary;
        public int localIdentity, lastAnnounced, expectedRemote, slot, remoteIdentity = -1, acceptedIdentity = -1,
            ghostIdentity = -1, rigIdentity = -1, controllerIdentity = -1, heldGun = -1, drawnGun = -1,
            ghostInstance, rigInstance, gunInstance, priorGhost, priorRig, priorGun, bodyFrame,
            buildAttempts, templateActivations;
        public uint acceptedSequence, binding;
        public uint[] builtSequences;
        public float viewportX, viewportY;
        public bool registered, admittedPeer, bodyResource, bodyVisible, rigShell, rigNonPlayer, rigBodyHidden,
            heldByRig, gunVisibleOnBody, retiredGhost, retiredRig, retiredGun, passed;
    }

    // Postfix only: null is a real refusal (including on the old baseline). Compare the packets that
    // were actually built from the local player to the other process's accepted cursor in the runner.
    private static void ObserveCharacterPacket(int __0, byte __1, byte[] __result)
    {
        CharacterObservation r = instance.recordingCharacter;
        if (r == null || __0 != (instance.role == "A" ? 0 : 1) || __1 != r.localIdentity
            || instance.player != GameManager.Instance.PrimaryPlayer || (int)instance.player.characterIdentity != __1) return;
        r.buildAttempts++;
        if (__result != null && __result[5] == __0 && __result[6] == __1)
            instance.builtIdentitySequences.Add(BitConverter.ToUInt32(__result, 48));
    }

    private static tk2dSpriteAnimator CharacterAnimator(GameObject root)
    {
        foreach (tk2dSpriteAnimator a in root.GetComponentsInChildren<tk2dSpriteAnimator>(true))
            if (a.name == "PlayerSprite") return a;
        return null;
    }

    private IEnumerator RunCharacterVisuals()
    {
        PlayableCharacters original = player.characterIdentity;
        Require(original == PlayableCharacters.Convict, "Visual control must not share the fallback Pilot body.");
        GameObject holder = new GameObject("MatrixCharacterSources");
        holder.SetActive(false);
        GameObject template = UnityEngine.Object.Instantiate((GameObject)BraveResources.Load("PlayerMarine"), holder.transform, false);
        template.name = "MatrixMarine42";
        template.AddComponent<ShadowMatrixCharacterBehaviour>();
        tk2dSpriteAnimator marine = CharacterAnimator(template);
        // A distinct library object with genuine Marine artwork, not a marker on a hidden rig.
        tk2dSpriteAnimation library = holder.AddComponent<tk2dSpriteAnimation>();
        library.clips = marine.Library.clips;
        marine.Library = library;
        tk2dSpriteAnimator pilot = CharacterAnimator((GameObject)BraveResources.Load("PlayerRogue"));
        tk2dSpriteAnimator convict = CharacterAnimator((GameObject)BraveResources.Load("PlayerConvict"));
        Type api = AccessTools.TypeByName("EtgMultiplayer.CompatApi");
        MethodInfo register = api.GetMethod("RegisterShadowCharacterPrefab", new Type[] { typeof(int), typeof(GameObject) });
        bool registered = register != null && (bool)register.Invoke(null, new object[] { RegisteredCharacter, template });
        harmony.Patch(AccessTools.Method(productType, "BuildIdentityPacket"),
            postfix: new HarmonyMethod(typeof(ShadowMatrixProbe), "ObserveCharacterPacket"));

        int slot = role == "A" ? 1 : 0;
        IDictionary ghosts = (IDictionary)Read(mod, "ghosts"), rigs = (IDictionary)Read(mod, "shadowPeers");
        EquipFreshTestGun(CharacterGun);
        yield return Wait("original remote ghost and held AK", delegate {
            object rig = rigs[slot];
            return (GameObject)ghosts[slot] != null && rig != null && (Gun)Read(rig, "activeGun") != null
                && ((Gun)Read(rig, "activeGun")).PickupObjectId == CharacterGun;
        }, 12f);
        string[] stages = { "first", "swap", "restore" };
        for (int stage = 0; stage < stages.Length; stage++)
        {
            int a = stage == 2 ? (int)original : stage == 0 ? UnregisteredCharacter : RegisteredCharacter;
            int b = stage == 2 ? (int)original : stage == 0 ? RegisteredCharacter : UnregisteredCharacter;
            int expected = role == "A" ? b : a;
            tk2dSpriteAnimator bodySource = expected == RegisteredCharacter ? marine : expected == UnregisteredCharacter ? pilot : convict;
            tk2dSpriteAnimator rigSource = stage == 2 ? convict : pilot;
            // Snapshot live references BEFORE either process changes its local controller. Destruction
            // is checked with Unity null semantics after the replacement, never inferred from a slot ID.
            GameObject priorGhost = (GameObject)ghosts[slot];
            object prior = rigs[slot];
            GameObject priorRig = prior == null ? null : (GameObject)Read(prior, "root");
            Gun priorGun = prior == null ? null : (Gun)Read(prior, "activeGun");
            phase = "character-" + stages[stage];
            CharacterObservation r = new CharacterObservation { role = role, phase = stages[stage], slot = slot,
                localIdentity = role == "A" ? a : b, expectedRemote = expected, registered = registered,
                expectedBody = expected == RegisteredCharacter ? template.name : expected == UnregisteredCharacter ? "PlayerRogue" : "PlayerConvict",
                expectedLibrary = bodySource.Library.name,
                priorGhost = priorGhost == null ? 0 : priorGhost.GetInstanceID(), priorRig = priorRig == null ? 0 : priorRig.GetInstanceID(),
                priorGun = priorGun == null ? 0 : priorGun.GetInstanceID() };
            builtIdentitySequences.Clear();
            recordingCharacter = r;
            yield return Barrier(phase + "-prior");
            // This is the only character stimulus. TickSend reads the real PrimaryPlayer, sends over
            // UDP, and the product handles acceptance, pose, ghost creation and teardown unmodified.
            player.characterIdentity = (PlayableCharacters)r.localIdentity;
            yield return Barrier(phase + "-local");
            yield return Hold(2.0f); // let the chapter/descriptor/identity settle; no cross-end time pairing
            float until = Time.realtimeSinceStartup + 3f;
            do
            {
                yield return null;
                ObserveCharacter(r, bodySource, rigSource);
                r.retiredGhost = r.priorGhost != 0 && priorGhost == null;
                r.retiredRig = r.priorRig != 0 && priorRig == null;
                r.retiredGun = r.priorGun != 0 && priorGun == null;
                r.passed = r.registered && r.buildAttempts > 0 && builtIdentitySequences.Count > 0
                    && player == GameManager.Instance.PrimaryPlayer && (int)player.characterIdentity == r.localIdentity
                    && r.lastAnnounced == r.localIdentity && r.admittedPeer && r.acceptedIdentity == expected
                    && r.remoteIdentity == expected && r.ghostIdentity == expected && r.bodyVisible && r.bodyResource
                    && r.rigIdentity == expected && r.controllerIdentity == (int)(stage == 2 ? original : PlayableCharacters.Pilot)
                    && r.rigShell && r.rigNonPlayer
                    && r.rigBodyHidden && r.heldByRig && r.gunVisibleOnBody && r.templateActivations == 0
                    && r.retiredGhost && r.retiredRig && r.retiredGun;
            } while (!r.passed && Time.realtimeSinceStartup < until);
            CaptureShot("shot-" + phase + "-" + role + ".png"); // take it on failure too, before the next transition
            yield return Barrier(phase + "-captured");
            r.builtSequences = builtIdentitySequences.ToArray();
            recordingCharacter = null;
            string evidence = JsonUtility.ToJson(r);
            File.WriteAllText(Path.Combine(output, phase + ".json"), evidence);
            Note("character-evidence", evidence);
            characterVisualPassed &= r.passed;
        }
    }

    private void ObserveCharacter(CharacterObservation r, tk2dSpriteAnimator bodySource, tk2dSpriteAnimator rigSource)
    {
        int slot = r.slot;
        r.lastAnnounced = Convert.ToInt32(Read(mod, "lastSentIdentity"));
        object peer = ((IDictionary)Read(mod, "remotePlayers"))[slot];
        object cursor = ((Array)Read(mod, "identityAnnouncements")).GetValue(slot);
        r.acceptedIdentity = cursor == null ? -1 : Convert.ToInt32(Read(cursor, "character"));
        r.acceptedSequence = cursor == null ? 0 : (uint)Read(cursor, "sequence");
        r.remoteIdentity = peer == null ? -1 : Convert.ToInt32(Read(peer, "charIdentity"));
        r.binding = peer == null ? 0 : (uint)Read(peer, "originBinding");
        r.participant = peer == null ? null : Read(peer, "participantId").ToString();
        r.admittedPeer = peer != null && cursor != null && ReferenceEquals(Read(cursor, "player"), peer)
            && (bool)Read(peer, "hasIdentity") && r.binding != 0 && r.acceptedSequence != 0
            && r.participant == "00000000-0000-0000-0000-00000000000" + (slot + 1);

        GameObject ghost = (GameObject)((IDictionary)Read(mod, "ghosts"))[slot];
        object id = ((IDictionary)Read(mod, "ghostIdentity"))[slot];
        r.ghostInstance = ghost == null ? 0 : ghost.GetInstanceID();
        r.ghostIdentity = id == null ? -1 : Convert.ToInt32(id);
        object cachedBody = ((IDictionary)Read(mod, "ghostBodies"))[slot];
        tk2dBaseSprite body = cachedBody != null && (GameObject)Read(cachedBody, "ghost") == ghost ? (tk2dBaseSprite)Read(cachedBody, "sprite") : null;
        tk2dSpriteAnimator anim = body == null ? null : body.GetComponent<tk2dSpriteAnimator>();
        Material material = body != null && body.renderer != null ? body.renderer.sharedMaterial : null;
        Texture texture = material == null ? null : material.mainTexture;
        tk2dSpriteDefinition def = body != null && body.Collection != null && body.spriteId >= 0 ? body.CurrentSprite : null;
        r.bodyLibrary = anim != null && anim.Library != null ? anim.Library.name : null;
        r.bodyCollection = body != null && body.Collection != null ? body.Collection.spriteCollectionName : null;
        r.bodySprite = def == null ? null : def.name;
        r.bodyTexture = texture == null ? null : texture.name;
        r.bodyFrame = Time.frameCount;
        Vector3 view = body != null && body.renderer != null ? GameManager.Instance.MainCameraController.Camera.WorldToViewportPoint(body.renderer.bounds.center) : Vector3.zero;
        r.viewportX = view.x; r.viewportY = view.y;
        r.bodyVisible = body != null && body.gameObject.activeInHierarchy && body.renderer != null && body.renderer.enabled
            && body.renderer.isVisible && view.z > 0 && view.x > 0 && view.x < 1 && view.y > 0 && view.y < 1 && body.color.a > 0f;
        // Compare the actual displayed sprite against this source's clip frame and its atlas texture.
        tk2dSpriteAnimationClip clip = anim == null ? null : anim.CurrentClip;
        tk2dSpriteAnimationFrame frame = clip != null && anim.CurrentFrame >= 0 && anim.CurrentFrame < clip.frames.Length ? clip.frames[anim.CurrentFrame] : null;
        r.bodyResource = ghost != null && ghost.GetComponentInChildren<PlayerController>(true) == null
            && frame != null && frame.spriteCollection != null && anim.Library == bodySource.Library
            && body.Collection != null && body.Collection.inst == frame.spriteCollection.inst && body.spriteId == frame.spriteId
            && def != null && def.materialInst != null && texture != null && def.materialInst.mainTexture == texture;

        object rig = ((IDictionary)Read(mod, "shadowPeers"))[slot];
        PlayerController pc = rig == null ? null : (PlayerController)Read(rig, "pc");
        Gun gun = rig == null ? null : (Gun)Read(rig, "activeGun");
        r.rigInstance = pc == null ? 0 : pc.gameObject.GetInstanceID();
        r.rigIdentity = rig == null ? -1 : Convert.ToInt32(Read(rig, "charIdentity"));
        r.controllerIdentity = pc == null ? -1 : (int)pc.characterIdentity;
        tk2dSpriteAnimator rigBody = pc == null ? null : CharacterAnimator(pc.gameObject);
        r.rigLibrary = rigBody != null && rigBody.Library != null ? rigBody.Library.name : null;
        r.rigShell = rigBody != null && rigBody.Library == rigSource.Library;
        r.rigNonPlayer = pc != null && !pc.enabled && Array.IndexOf(GameManager.Instance.AllPlayers, pc) < 0
            && pc.specRigidbody != null && !pc.specRigidbody.enabled && pc.healthHaver != null && !pc.healthHaver.enabled;
        r.rigBodyHidden = rigBody != null && !rigBody.GetComponent<tk2dBaseSprite>().renderer.enabled;
        r.gunInstance = gun == null ? 0 : gun.GetInstanceID();
        r.heldGun = gun == null ? -1 : gun.PickupObjectId;
        r.heldByRig = pc != null && gun != null && gun == pc.CurrentGun && gun.CurrentOwner == pc && r.heldGun == CharacterGun;
        object visual = ((IDictionary)Read(mod, "remoteGunVisuals"))[slot];
        tk2dBaseSprite drawn = visual == null ? null : (tk2dBaseSprite)Read(visual, "sprite");
        r.drawnGun = visual == null ? -1 : Convert.ToInt32(Read(visual, "gunId"));
        r.gunVisibleOnBody = drawn != null && r.drawnGun == CharacterGun && (GameObject)Read(visual, "body") == ghost
            && drawn.gameObject.activeInHierarchy && drawn.renderer != null && drawn.renderer.enabled && drawn.renderer.isVisible;
        r.templateActivations = ShadowMatrixCharacterBehaviour.activations;
    }

    private IEnumerator RunCharacterCombat()
    {
        // An independent positive control: both DLLs must actually drive the same stock rigs and
        // fire the same stock gun. Never compare a missing custom rig with a working one.
        int slot = role == "A" ? 1 : 0;
        Require(player.characterIdentity == PlayableCharacters.Pilot, "Combat control requires two stock Pilots.");
        EquipFreshTestGun(CharacterGun);
        SetAim(7f, 0f);
        Gun remote = null;
        yield return Wait("stock remote Pilot holding AK", delegate {
            object rig = ((IDictionary)Read(mod, "shadowPeers"))[slot];
            if (rig == null) return false;
            PlayerController pc = (PlayerController)Read(rig, "pc");
            remote = (Gun)Read(rig, "activeGun");
            return pc != null && !pc.enabled && pc.characterIdentity == PlayableCharacters.Pilot && remote != null
                && remote.PickupObjectId == CharacterGun && remote == pc.CurrentGun && remote.CurrentOwner == pc;
        }, 12f);
        foreach (string sender in new string[] { "A", "B" })
        {
            phase = "stock-ak-" + sender;
            bool shooting = role == sender;
            Gun observed = shooting ? player.CurrentGun : remote;
            GameActor owner = observed.CurrentOwner;
            Require(shooting ? owner == player : owner != player && owner is PlayerController, "Wrong AK owner for " + phase);
            int shots = 0;
            Action<Projectile> count = delegate(Projectile p) { if (p != null && p.Owner == owner) shots++; };
            observed.PostProcessProjectile += count;
            yield return Barrier(phase + "-start");
            shots = 0;
            BeginFrameWindow(phase, 4f);
            if (shooting) SetTrigger(true);
            while (activeWindow != null) yield return null;
            observed.PostProcessProjectile -= count;
            CaptureShot("shot-" + phase + "-" + role + ".png"); // outside the measured interval
            if (shooting) ReleaseFire();
            string row = "{\"window\":\"" + phase + "\",\"localShooter\":" + (shooting ? "true" : "false")
                + ",\"gun\":" + observed.PickupObjectId + ",\"nativeShots\":" + shots + "}";
            weaponReports.Add(row);
            Note("combat-evidence", row);
            Require(observed.PickupObjectId == CharacterGun && shots > 0, "No actual AK shots on " + role + " in " + phase);
            yield return Barrier(phase + "-done");
            yield return Hold(0.5f);
        }
    }
}
