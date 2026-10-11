using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    // single-process reproduction of the multiplayer drop flow: acquire a
    // disposable gun, drop it as a host-side session member, and require the
    // shared registry to gain exactly one live entity
    private IEnumerator TestSharedGunDrop()
    {
        object savedEndpoint = typeof(EtgMultiplayerPlugin).GetField("manualPeer", Hidden).GetValue(mod);
        bool savedSession = (bool)typeof(EtgMultiplayerPlugin).GetField("sessionStarted", Hidden).GetValue(mod);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null || player.inventory == null)
        {
            Check(false, "shared drop test has a player with an inventory");
            yield break;
        }
        try
        {
            SetField(mod, "manualPeer", null); // act as the host
            SetField(mod, "sessionStarted", true);

            Gun template = FindSmokeDroppableGun();
            Check(template != null, "a droppable gun template exists");
            if (template == null) yield break;
            // a thrown gun lands several units away and a pit destroys it, so
            // drop from the centre of a large all-floor patch
            Vector2? clear = FindBigClearCell();
            Write("DROP clearCell=" + (clear.HasValue ? clear.Value.ToString() : "none"));
            if (clear.HasValue) player.WarpToPoint(clear.Value, false, true);
            yield return null;
            Gun ground = UnityEngine.Object.Instantiate(template.gameObject).GetComponent<Gun>();
            ground.Pickup(player);
            // Gun.Pickup clones into the inventory and destroys the ground gun.
            Gun acquired = player.CurrentGun;
            Check(acquired != null && acquired != ground && player.inventory.AllGuns.Contains(acquired),
                "the drop fixture uses the native inventory clone, not the consumed ground gun");
            acquired.ammo = 17;
            acquired.ClipShotsRemaining = 2;
            acquired.transform.position = player.CenterPosition;
            DebrisObject debris = player.ForceDropGun(acquired);
            Check(debris != null, "the acquired gun is dropped into the world");
            if (debris == null) yield break;
            Write("DROP thrown from " + debris.transform.position);
            Vector3 lastSeen = debris.transform.position;
            bool grounded = false;
            float watched = 0f;
            while (watched < 6f)
            {
                if (debris == null || debris.gameObject == null)
                {
                    Write("DROP debris died at t=" + watched.ToString("0.0") + " lastPos=" + lastSeen);
                    break;
                }
                lastSeen = debris.transform.position;
                FieldInfo staticField = typeof(DebrisObject).GetField("isStatic", Hidden);
                if (staticField != null && (bool)staticField.GetValue(debris)) { grounded = true; break; }
                watched += Time.unscaledDeltaTime;
                yield return null;
            }
            Write("DROP settled=" + grounded + " lastPos=" + lastSeen);

            float deadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < deadline)
            {
                IDictionary registry = (IDictionary)typeof(EtgMultiplayerPlugin)
                    .GetField("netPickupsById", Hidden).GetValue(mod);
                if (registry.Count > 0) break;
                yield return null;
            }
            if (debris != null && debris.gameObject != null)
            {
                FieldInfo groundedField = typeof(DebrisObject).GetField("m_hasBeenTriggered", Hidden);
                FieldInfo staticField = typeof(DebrisObject).GetField("isStatic", Hidden);
                FieldInfo handlerField = typeof(DebrisObject).GetField("OnGrounded", Hidden | BindingFlags.Public);
                Delegate handlers = (Delegate)handlerField.GetValue(debris);
                Write("DEBRIS alive=" + (debris != null) + " pos=" + debris.transform.position
                    + " enabled=" + debris.enabled
                    + " triggered=" + (groundedField != null ? groundedField.GetValue(debris) : "?")
                    + " static=" + (staticField != null ? staticField.GetValue(debris) : "?")
                    + " goActive=" + debris.gameObject.activeInHierarchy
                    + " handlers=" + (handlers != null ? handlers.GetInvocationList().Length : 0));
            }
            else Write("DEBRIS destroyed or null before grounding");
            IDictionary byId = (IDictionary)typeof(EtgMultiplayerPlugin)
                .GetField("netPickupsById", Hidden).GetValue(mod);
            Check(byId.Count == 1, "a host-side drop registers exactly one personal entity");
            Gun registered = null;
            foreach (DictionaryEntry entry in byId)
            {
                registered = (Gun)entry.Value.GetType().GetField("pickup").GetValue(entry.Value);
                Check((Guid)entry.Value.GetType().GetField("owner").GetValue(entry.Value)
                    == (Guid)typeof(EtgMultiplayerPlugin).GetField("participantId", Hidden).GetValue(mod),
                    "dropping a gun does not publish it without the owner's sharing command");
            }
            Check(registered != null, "the shared entity still exists on the ground");
            Check(registered != null && registered.PickupObjectId == acquired.PickupObjectId,
                "the shared entity keeps the dropped gun's pickup id");
            Check(registered != null && registered.ammo == 17,
                "a shared gun preserves its actual remaining ammunition");
            Check(player.inventory.AllGuns.IndexOf(acquired) < 0,
                "the dropped gun left the inventory when shared");
            if (registered != null)
            {
                registered.Pickup(player);
                Gun owned = player.CurrentGun;
                int count = player.inventory.AllGuns.Count;
                Check(owned != null && owned != registered && owned.ammo == 17 && owned.ClipShotsRemaining == 2,
                    "the native host grant preserves ammunition on the newly cloned inventory gun");
                registered.Pickup(player);
                Check(player.inventory.AllGuns.Count == count && owned.ammo == 17,
                    "a second pickup in the destruction frame neither clones nor adds ammunition");
                yield return null;
                registered.Pickup(player);
                Check(player.inventory.AllGuns.Count == count,
                    "a stale Unity gun reference cannot enter native Pickup after destruction");
            }
            PlayerItem existing = player.CurrentItem;
            if (existing != null)
            {
                int uses = existing.numberOfUses;
                int count = player.activeItems.Count;
                object state = PickupStaticCall("CapturePickupState", existing);
                bool accepted = (bool)Invoke("TryAcquireSharedPickup", state, null, player);
                Check(accepted && player.activeItems.Count == count
                    && existing.numberOfUses == uses + (existing.canStack ? uses : 0),
                    "native stacking or consumption of duplicate active equipment counts as a completed grant");
                existing.numberOfUses = uses;
            }
        }
        finally
        {
            Invoke("ResetPickupSession");
            SetField(mod, "manualPeer", savedEndpoint);
            SetField(mod, "sessionStarted", savedSession);
        }
    }

    private static Vector2? FindBigClearCell()
    {
        try
        {
            GameManager gm = GameManager.Instance;
            DungeonData data = gm.Dungeon.data;
            RoomHandler room = gm.PrimaryPlayer.CurrentRoom;
            if (data == null || room == null) return null;
            IntVector2 dimensions = room.area.dimensions;
            for (int x = 3; x < dimensions.x - 3; x++)
                for (int y = 3; y < dimensions.y - 3; y++)
                {
                    IntVector2 cell = room.area.basePosition + new IntVector2(x, y);
                    bool clear = true;
                    for (int dx = -3; dx <= 3 && clear; dx++)
                        for (int dy = -3; dy <= 3 && clear; dy++)
                        {
                            CellData candidate = data.CheckInBoundsAndValid(cell.x + dx, cell.y + dy)
                                ? data[cell.x + dx, cell.y + dy] : null;
                            if (candidate == null || candidate.type != CellType.FLOOR
                                || candidate.isOccupied) clear = false;
                        }
                    if (clear) return cell.ToVector2() + new Vector2(0.5f, 0.5f);
                }
        }
        catch (Exception) { }
        return null;
    }

    private static Gun FindSmokeDroppableGun()
    {
        foreach (PickupObject obj in PickupObjectDatabase.Instance.Objects)
        {
            Gun gun = obj as Gun;
            if (gun == null || !gun.CanBeDropped || gun.PreventStartingOwnerFromDropping) continue;
            if (gun.quality == PickupObject.ItemQuality.EXCLUDED) continue;
            return gun;
        }
        return null;
    }
}
