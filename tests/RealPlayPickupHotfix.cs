// Focused controlled-setup regression, NOT normal five-floor acceptance.
// Uses native chest opening, native Interact action, real peer packets/inventory.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private IEnumerator PickupHotfixChecks()
    {
        Log("PICKUP-HOTFIX controlled setup: floor-one chest positioning; NOT full-run acceptance");
        Type plugin = typeof(EtgMultiplayerPlugin);
        byte[] claim = (byte[])AccessTools.Method(plugin, "BuildPickupControl").Invoke(null, new object[] { (byte)0x52, 777 });
        MethodInfo complete = AccessTools.Method(plugin, "IsCompletePacket");
        Check((bool)complete.Invoke(null, new object[] { claim }), "HOTFIX actual product accepts 24-byte pickup claim");
        byte[] shortClaim = new byte[23]; Array.Copy(claim, shortClaim, 23);
        Check(!(bool)complete.Invoke(null, new object[] { shortClaim }), "HOTFIX truncated claim remains rejected");
        byte[] wrongNpc = (byte[])claim.Clone(); wrongNpc[4] = 0xB3;
        Check(!(bool)complete.Invoke(null, new object[] { wrongNpc }), "HOTFIX NPC request still requires its own wire format");

        PlayerController player = GameManager.Instance.PrimaryPlayer;
        // Exercise real configured native E comparison before replacing test input.
        object share = Field<object>("cfgShareKey");
        PropertyInfo value = share.GetType().GetProperty("Value");
        object oldKey = value.GetValue(share, null);
        try
        {
            value.SetValue(share, KeyCode.E, null);
            Call("RefreshKeyConflicts");
            string[] conflicts = Field<string[]>("multiplayerKeyConflicts");
            Check(conflicts[1] != null && conflicts[1].Contains("拾取"), "HOTFIX detects actual native E/Interact conflict");
            Call("ShowKeyConflict", 1);
            float shown = Time.unscaledTime;
            Check(Mathf.Abs(Field<float>("keyConflictNoticeUntil") - shown - 2f) < 0.1f,
                "HOTFIX bottom notice lifetime is two unscaled seconds");
            // #241: bounded wait instead of WaitForEndOfFrame (see WaitForPhotoFrame).
            yield return WaitForPhotoFrame("hotfix-conflict-bottom");
            CaptureProbeScreenshot(Path.Combine(output, "hotfix-conflict-bottom.png"));
            yield return new WaitForSecondsRealtime(2.2f);
            Check(Time.unscaledTime >= Field<float>("keyConflictNoticeUntil"), "HOTFIX notice expires without input or pause");
        }
        finally { value.SetValue(share, oldKey, null); Call("RefreshKeyConflicts"); }

        Chest chest = null;
        if (role == "A")
        {
            foreach (Chest candidate in UnityEngine.Object.FindObjectsOfType<Chest>())
                if (candidate != null && !candidate.IsMimic && !candidate.pickedUp && !candidate.IsSealed
                    && candidate.sprite != null) { chest = candidate; break; }
            Check(chest != null, "HOTFIX native unopened chest exists");
            // Known one-item loot fixture. Personal rolls and authority remain product/native.
            chest.contents = new List<PickupObject> { PickupObjectDatabase.GetById(38) };
            Vector2 target = chest.sprite.WorldCenter;
            File.WriteAllText(Path.Combine(root, "hotfix-chest.txt"), target.x.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "\n" + target.y.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        yield return Barrier("hotfix-chest");
        string[] position = File.ReadAllLines(Path.Combine(root, "hotfix-chest.txt"));
        Vector2 center = new Vector2(float.Parse(position[0], System.Globalization.CultureInfo.InvariantCulture),
            float.Parse(position[1], System.Globalization.CultureInfo.InvariantCulture));
        if (chest == null)
            foreach (Chest candidate in UnityEngine.Object.FindObjectsOfType<Chest>())
                if (candidate != null && candidate.sprite != null && Vector2.Distance(candidate.sprite.WorldCenter, center) < 0.2f)
                { chest = candidate; break; }
        Check(chest != null, "HOTFIX same native chest found on both peers");
        player.WarpToPoint(center + Vector2.down * 0.75f, false, true);
        player.carriedConsumables.KeyBullets = Math.Max(2, player.carriedConsumables.KeyBullets);
        yield return new WaitForSeconds(0.5f);
        EnsureFullRunBindings(player, "isolated pickup-hotfix native action");
        try
        {
            yield return Barrier("hotfix-ready");
            if (role == "A")
            {
                Check(player.CurrentRoom.GetNearestInteractable(player.CenterPosition, 1f, player) == chest,
                    "HOTFIX native nearest interactable is the chest");
                fullRunBindings[fullRunActions.InteractAction].value = 1f;
                yield return new WaitForSeconds(0.2f);
                fullRunBindings[fullRunActions.InteractAction].value = 0f;
            }
            yield return Wait("HOTFIX native chest open", delegate { return chest.pickedUp; }, 15f);
            yield return new WaitForSeconds(3f);
            yield return Barrier("hotfix-opened");
            IDictionary registry = Field<IDictionary>("netPickupsById");
            object owned = null;
            Guid identity = Field<Guid>("participantId");
            foreach (DictionaryEntry entry in registry)
                if (Member<Guid>(entry.Value, "owner") == identity && Member<PickupObject>(entry.Value, "pickup") != null)
                { owned = entry.Value; break; }
            Check(owned != null, "HOTFIX each peer has its authored personal chest reward");
            int net = Member<int>(owned, "netId");
            PickupObject pickup = Member<PickupObject>(owned, "pickup");
            int item = pickup.PickupObjectId;
            Log("HOTFIX owned reward net=" + net + " item=" + item + " owner=" + identity + " visible=" + registry.Count);
            if (role == "B")
            {
                player.WarpToPoint(pickup.sprite.WorldCenter + Vector2.down * 0.15f, false, true);
                yield return new WaitForSeconds(0.5f);
                IPlayerInteractable nearest = player.CurrentRoom.GetNearestInteractable(player.CenterPosition, 1f, player);
                Check(object.ReferenceEquals(nearest, pickup), "HOTFIX client native nearest interactable is its reward");
                fullRunBindings[fullRunActions.InteractAction].value = 1f;
                yield return new WaitForSeconds(0.2f);
                fullRunBindings[fullRunActions.InteractAction].value = 0f;
                yield return Wait("HOTFIX actual client inventory grant", delegate { return player.HasPickupID(item); }, 12f);
                Check(!registry.Contains(net), "HOTFIX won reward removed from client ground registry");
                File.WriteAllText(Path.Combine(root, "hotfix-won-net.txt"), net.ToString());
            }
            yield return Barrier("hotfix-collected");
            int won = int.Parse(File.ReadAllText(Path.Combine(root, "hotfix-won-net.txt")));
            Check(!registry.Contains(won), "HOTFIX peer agrees client reward no longer on ground");
            CaptureProbeScreenshot(Path.Combine(output, "hotfix-client-picked-up.png"));
            Log("HOTFIX native chest/native Interact/real transport/client inventory PASS");
        }
        finally { RestoreFullRunBindings(); }
        yield return Barrier("hotfix-complete");
    }
}
