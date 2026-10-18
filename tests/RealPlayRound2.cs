// Runs only inside an owned, isolated real-game probe. Reflection observes private state;
// native prefabs, frame updates, rendering and UDP companion packets remain real.
using System;
using System.Collections;
using System.IO;
using System.Text;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool round2DropStates, round2DropDefinitions;
    private int round2DefinitionsDropped;
    private GameObject round2PreviousProxy;
    private uint round2PreviousKey;

    private static T Member<T>(object target, string name)
    { return (T)AccessTools.Field(target.GetType(), name).GetValue(target); }

    public static bool Round2CompanionReceive(byte[] data)
    {
        RealPlayProbe p = instance;
        if (p == null) return true;
        if (p.round2DropStates) return false;
        if (!p.round2DropDefinitions || data == null || data.Length < CompanionsWire.StateHeader) return true;
        int at = CompanionsWire.StateHeader;
        for (int i = 0; i < data[6]; i++)
        {
            int key, clip, frame, angle, offset, length, next;
            byte flags, kind;
            if (!CompanionsWire.TryReadRecord(data, at, out key, out flags, out kind, out clip, out frame,
                out angle, out offset, out length, out next)) return true;
            if ((flags & CompanionsWire.FlagDefinition) != 0) { p.round2DefinitionsDropped++; return false; }
            at = next;
        }
        return true;
    }

    private object HostDogProxy(out uint key)
    {
        key = 0;
        IDictionary slots = Field<IDictionary>("companionProxies");
        if (!slots.Contains(0)) return null;
        foreach (DictionaryEntry pair in (IDictionary)slots[0])
            if (Member<byte>(pair.Value, "kind") == CompanionsWire.KindActor)
            { key = (uint)pair.Key; return pair.Value; }
        return null;
    }

    private void CheckNativePresentation(object proxy, string stage)
    {
        GameObject go = Member<GameObject>(proxy, "go");
        Check(go != null && go.activeInHierarchy, "R2 actual companion GameObject active " + stage);
        foreach (Component component in go.GetComponentsInChildren<Component>(true))
            if (component != null) Log("R2-COMPONENT " + stage + " " + component.GetType().FullName
                + " object=" + component.gameObject.name);
        Check(go.GetComponentsInChildren<AIActor>(true).Length == 0
            && go.GetComponentsInChildren<HealthHaver>(true).Length == 0
            && go.GetComponentsInChildren<SpeculativeRigidbody>(true).Length == 0
            && go.GetComponentsInChildren<Collider>(true).Length == 0
            && go.GetComponentsInChildren<Rigidbody>(true).Length == 0,
            "R2 actual companion has no AI/health/physics " + stage);
        tk2dBaseSprite sprite = Member<tk2dBaseSprite>(proxy, "sprite");
        Check(sprite != null && sprite.renderer != null && sprite.renderer.enabled && sprite.renderer.isVisible,
            "R2 actual companion sprite visible " + stage);
        Check(Member<tk2dSpriteAnimationClip[]>(proxy, "clips") != null
            && Member<long>(proxy, "framesApplied") > 0,
            "R2 actual companion animation frames applied " + stage);
        Log("R2-PRESENTATION " + stage + " name=" + go.name + " instance=" + go.GetInstanceID()
            + " frames=" + Member<long>(proxy, "framesApplied") + " position=" + go.transform.position);
    }

    private void CheckCompanionEnemySeparation(int floor)
    {
        int companionEnemies = 0;
        foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
        {
            AIActor actor = Member<AIActor>(entry.Value, "actor");
            if (actor == null) continue;
            if (actor.CompanionOwner == null && actor.GetComponent<CompanionController>() == null) continue;
            companionEnemies++;
            Log("R2-COMPANION-ENEMY floor=" + floor + " id=" + entry.Key
                + " guid=" + Member<string>(entry.Value, "guid") + " instance=" + actor.gameObject.GetInstanceID()
                + " name=" + actor.gameObject.name + " owner=" + (actor.CompanionOwner != null)
                + " active=" + actor.gameObject.activeInHierarchy + " actorEnabled=" + actor.enabled);
        }
        Log("R2-COMPANION-SEPARATION floor=" + floor + " companionEnemies=" + companionEnemies);
        Check(companionEnemies == 0, "R2 native companions never registered as enemy replicas floor=" + floor);
    }

    private int round2OwnerlessCompanionEnables;

    public static void Round2ObserveEnemyAdmission(AIActor actor)
    {
        RealPlayProbe p = instance;
        if (p == null || actor == null || actor.GetComponent<CompanionController>() == null) return;
        bool ownerless = actor.CompanionOwner == null;
        if (ownerless) p.round2OwnerlessCompanionEnables++;
        p.Log("R2-ADMISSION instance=" + actor.gameObject.GetInstanceID() + " guid=" + actor.EnemyGuid
            + " ownerless=" + ownerless + " companionController=True");
    }

    private IEnumerator Round2OwnerAdmissionChecks()
    {
        const string dogGuid = "c07ef60ae32b404f99e294a6f9acba75";
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        CompanionItem item = null;
        foreach (PassiveItem passive in player.passiveItems)
        {
            CompanionItem candidate = passive as CompanionItem;
            if (candidate != null && candidate.CompanionGuid == dogGuid) { item = candidate; break; }
        }
        if (role == "A")
        {
            Check(item != null, "R2 host native dog item available for admission control");
            File.WriteAllText(Path.Combine(root, "round2-dog-item.txt"), item.PickupObjectId.ToString());
        }
        yield return Barrier("round2-owner-item");
        Harmony observation = new Harmony("com.local.etg.realplay.round2.admission." + role);
        observation.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "OnEnemyEnabled"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "Round2ObserveEnemyAdmission"));
        if (item == null)
        {
            int id = int.Parse(File.ReadAllText(Path.Combine(root, "round2-dog-item.txt")));
            LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(id).gameObject, player);
        }
        else item.ForceCompanionRegeneration(player, null);
        yield return new WaitForSeconds(1f);
        AIActor dog = null;
        foreach (AIActor companion in player.companions)
            if (companion != null && companion.EnemyGuid == dogGuid) { dog = companion; break; }
        Check(dog != null && dog.CompanionOwner == player, "R2 native owner dog created and initialized");
        Check(round2OwnerlessCompanionEnables > 0,
            "R2 actual native OnEnable precedes owner initialization with controller already present");
        Check(dog.enabled && dog.GetComponent<CompanionController>().enabled
            && dog.gameObject.activeInHierarchy && dog.specRigidbody.enabled
            && dog.GetComponent(AccessTools.TypeByName("EtgMultiplayer.NativeEnemyQuarantine")) == null,
            "R2 owner dog remains active with physics and without native enemy quarantine");
        CheckCompanionEnemySeparation(Field<int>(role == "A" ? "hostFloorCounter" : "myFloor"));
        int ordinaryEnemies = 0;
        foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
        {
            AIActor actor = Member<AIActor>(entry.Value, "actor");
            if (actor != null && actor.CompanionOwner == null && actor.GetComponent<CompanionController>() == null)
                ordinaryEnemies++;
        }
        Check(ordinaryEnemies > 0, "R2 ordinary enemies still registered after companion exclusion");
        Log("R2-OWNER-ADMISSION instance=" + dog.gameObject.GetInstanceID()
            + " ownerlessEnables=" + round2OwnerlessCompanionEnables + " ordinaryEnemies=" + ordinaryEnemies);
        yield return Barrier("round2-owner-admission");
    }

    private IEnumerator Round2RuntimeChecks(int floor)
    {
        Check(Arg("-etgm-real-character") == (role == "A" ? "PlayerGuide" : "PlayerConvict") || roles.Length > 2,
            "R2 probe uses native Hunter companion owner");
        IDictionary stats = Field<IDictionary>("runStats");
        string[] remoteBefore = new string[4];
        foreach (DictionaryEntry entry in stats)
            if ((int)entry.Key != Field<byte>("mySlot"))
                remoteBefore[(int)entry.Key] = Member<string>(entry.Value, "cardItemsText");
        Call("RefreshCardData");
        string first = Field<StringBuilder>("cardRefreshDiag").ToString();
        for (int i = 0; i < 100; i++) Call("RefreshCardData");
        Check(Field<StringBuilder>("cardRefreshDiag").ToString() == first,
            "R2 native inventory summary stable after 100 refreshes");
        int expectedRows = 0;
        if (role == "A")
            foreach (DictionaryEntry entry in stats)
                if (entry.Value != null && Member<Guid>(entry.Value, "participantId") != Guid.Empty) expectedRows++;
        Check(first.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length == expectedRows,
            "R2 native summary has one entry per participating slot (host only)");
        foreach (DictionaryEntry entry in stats)
            if ((int)entry.Key != Field<byte>("mySlot"))
                Check(Member<string>(entry.Value, "cardItemsText") == remoteBefore[(int)entry.Key],
                    "R2 remote inventory cache preserved slot=" + entry.Key);
        if (role != "A")
        {
            uint key = 0;
            object proxy = null;
            yield return Wait("R2 native host dog presentation", delegate {
                proxy = HostDogProxy(out key);
                return proxy != null && Member<GameObject>(proxy, "go") != null;
            }, 12f);
            yield return new WaitForSeconds(0.5f);
            CheckNativePresentation(proxy, "floor" + floor);
            if (floor > 1)
            {
                Check(round2PreviousProxy == null && key != round2PreviousKey,
                    "R2 native floor transition destroyed old proxy and replaced identity");
            }
            else
            {
                Harmony loss = new Harmony("com.local.etg.realplay.round2.loss." + role);
                loss.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "HandleCompanionState"),
                    prefix: new HarmonyMethod(typeof(RealPlayProbe), "Round2CompanionReceive"));
                GameObject initial = Member<GameObject>(proxy, "go");
                long spawned = Field<long>("companionSpawned");
                try
                {
                    round2DropDefinitions = round2DropStates = true;
                    yield return new WaitForSeconds(2.2f);
                    Check(initial == null && Member<GameObject>(proxy, "go") == null,
                        "R2 real packet silence destroys only native presentation");
                    uint retained;
                    Check(object.ReferenceEquals(HostDogProxy(out retained), proxy)
                        && retained == key && Member<bool>(proxy, "hasDefinition"),
                        "R2 real packet silence retains identity");
                    round2DropStates = false;
                    yield return Wait("R2 compact UDP state rebuild", delegate {
                        return Member<GameObject>(proxy, "go") != null;
                    }, 6f);
                    yield return new WaitForSeconds(2.3f);
                    CheckNativePresentation(proxy, "compact-rebuilt");
                    Check(Field<long>("companionSpawned") == spawned + 1 && round2DefinitionsDropped > 0,
                        "R2 compact states rebuild once while periodic definitions are deliberately dropped");
                }
                finally { round2DropDefinitions = round2DropStates = false; }
            }
            round2PreviousProxy = Member<GameObject>(proxy, "go");
            round2PreviousKey = key;
            // #241: bounded wait instead of WaitForEndOfFrame (see WaitForPhotoFrame).
            yield return WaitForPhotoFrame("round2-floor" + floor);
            ScreenCapture.CaptureScreenshot(Path.Combine(output, "round2-floor" + floor + ".png"));
        }
        CheckCompanionEnemySeparation(floor);
        yield return Barrier("round2-floor" + floor);
    }
}
