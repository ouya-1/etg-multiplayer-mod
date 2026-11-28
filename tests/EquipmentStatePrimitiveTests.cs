// Issue #22 offline fixture: real producer shapes for the native MidGameSerialize
// contract, checked against the equipment state codec.  The producer IL was read
// from the game assembly (metadata only); see the issue22 evidence document.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace UnityEngine
{
    public static class Mathf
    {
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static int Max(int a, int b) { return a > b ? a : b; }
    }
}

namespace EtgMultiplayer
{
    public class PickupObject
    {
        public int PickupObjectId;
        public bool HasBeenStatProcessed;
        public bool PreventSaveSerialization;
        public bool HasProcessedStatMods;
        // The real PickupObject::MidGameSerialize/Deserialize bodies push and read
        // nothing (verified in the game assembly IL).
        public virtual void MidGameSerialize(List<object> data) { }
        public virtual void MidGameDeserialize(List<object> data) { }
    }

    public class Gun : PickupObject
    {
        public float ChargeTime;
        public List<int> DuctTapeMergedGunIDs;
        public bool HasBeenPickedUp;
        public bool HasEverBeenAcquiredByPlayer;
        public bool IsMinusOneGun;
        public int ammo;
        public int ClipShotsRemaining;
        public int ClipCapacity;
        public override void MidGameSerialize(List<object> data)
        {
            base.MidGameSerialize(data);
            data.Add(ChargeTime);
        }
        public override void MidGameDeserialize(List<object> data)
        {
            base.MidGameDeserialize(data);
            ChargeTime = (float)data[0];
        }
    }

    public class PassiveItem : PickupObject
    {
        private bool m_pickedUpThisRun;
        public void SetPickedThisRun(bool value) { m_pickedUpThisRun = value; }
    }

    public class PlayerItem : PickupObject
    {
        private bool m_pickedUpThisRun;
        public float CurrentTimeCooldown;
        public float CurrentDamageCooldown;
        public int CurrentRoomCooldown;
        public int numberOfUses;
        public void SetPickedThisRun(bool value) { m_pickedUpThisRun = value; }
    }

    public class HealthPickup : PickupObject { public float healAmount; public int armorAmount; }
    public class AmmoPickup : PickupObject { public enum AmmoPickupMode { Full, Half, Double } public AmmoPickupMode mode; }
    public class KeyBulletPickup : PickupObject { public int numberKeyBullets; }
    public class CurrencyPickup : PickupObject { public int currencyValue; public bool IsMetaCurrency; }
    public class SilencerItem : PickupObject { }
    public class NPCCellKeyItem : PickupObject { }

    // Mirrors BankBagItem: bool HasSetOrder + three string fields pushed straight
    // from the fields, with no null guard in the native serializer.
    public class BankBagShapedItem : PassiveItem
    {
        public bool HasSetOrder;
        public string ID01;
        public string ID02;
        public string ID03;
        public override void MidGameSerialize(List<object> data)
        {
            base.MidGameSerialize(data);
            data.Add(HasSetOrder);
            data.Add(ID01);
            data.Add(ID02);
            data.Add(ID03);
        }
        public override void MidGameDeserialize(List<object> data)
        {
            base.MidGameDeserialize(data);
            HasSetOrder = (bool)data[0];
            ID01 = (string)data[1];
            ID02 = (string)data[2];
            ID03 = (string)data[3];
        }
    }

    // Mirrors NanomachinesItem / Gun: a single boxed float.
    public class FloatShapedItem : PassiveItem
    {
        public float Accumulator;
        public override void MidGameSerialize(List<object> data)
        {
            base.MidGameSerialize(data);
            data.Add(Accumulator);
        }
        public override void MidGameDeserialize(List<object> data)
        {
            base.MidGameDeserialize(data);
            Accumulator = (float)data[0];
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const int NpcJailKeyId = 392;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient;
        private int myFloor = 1, hostFloorCounter = 1;
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        private static int failures;
        private static int checks;

        // Machine-readable product assertions: one stable id per check, so a red can be
        // bound to a specific product claim instead of an exit code.
        private static void Check(bool condition, string id)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("ASSERT " + id + " FAIL"); }
            else Console.WriteLine("ASSERT " + id + " PASS");
        }

        // Returns the observed exception as "Type: message" (or "" when nothing was thrown).
        private static string Observed(Action action)
        {
            try { action(); return ""; }
            catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
        }

        private static bool Throws(Action action, string expectedType, string fragment)
        {
            string seen = Observed(action);
            if (seen.Length == 0) return false;
            if (seen.IndexOf(expectedType, StringComparison.Ordinal) != 0) return false;
            return fragment == null || seen.IndexOf(fragment, StringComparison.Ordinal) >= 0;
        }

        public static int Main()
        {
            Console.WriteLine("== equipment state primitives ==");
            try
            {
                LegRealProducerNullStrings();
                LegSetAndMixedStrings();
                LegRejections();
                LegWireCompatibility();
            }
            catch (Exception e)
            {
                // An unexpected exception is NOT a product assertion: it is reported as
                // PRODUCT-ERROR with its exact type and message and exits 3, so a runner
                // can never mistake a crash for a proven product defect.
                Console.WriteLine("PRODUCT-ERROR " + e.GetType().FullName + ": " + e.Message);
                Console.WriteLine("CHECKS " + checks);
                return 3;
            }
            Console.WriteLine("PRODUCT-FAIL " + failures);
            Console.WriteLine("CHECKS " + checks);
            Console.WriteLine("PRODUCT " + (failures == 0 ? "PASS" : "RED"));
            return failures == 0 ? 0 : 2;
        }

        private static void LegRealProducerNullStrings()
        {
            BankBagShapedItem bag = new BankBagShapedItem();
            bag.PickupObjectId = 421;
            Check(bag.ID01 == null && bag.ID02 == null && bag.ID03 == null, "a fresh bank bag carries three null id strings");
            PickupState state = CapturePickupState(bag);
            Check(state != null && state.extra.Count == 4, "the real producer shape captures four native fields");
            Check(state.extra[0] is bool && state.extra[1] == null && state.extra[2] == null && state.extra[3] == null,
                "capture keeps the null strings as null instead of guessing a type");
            byte[] encoded = EncodePickupState(state);
            Check(encoded != null && encoded.Length > 0, "an unset bank bag encodes instead of failing the share");
            PickupState decoded = DecodePickupState(encoded, 0, encoded.Length);
            Check(decoded != null && decoded.extra.Count == 4, "the receiver decodes the same field count");
            Check(decoded.extra[1] == null && decoded.extra[2] == null && decoded.extra[3] == null,
                "the receiver sees null, not an empty string");
            BankBagShapedItem restored = new BankBagShapedItem();
            restored.MidGameDeserialize(new List<object>(decoded.extra));
            Check(restored.ID01 == null && restored.ID02 == null && restored.ID03 == null,
                "the native deserialize contract stores null back into the three id fields");
            Check(restored.HasSetOrder == false, "the native deserialize contract restores the flag field");
        }

        private static void LegSetAndMixedStrings()
        {
            BankBagShapedItem set = new BankBagShapedItem();
            set.PickupObjectId = 422;
            set.HasSetOrder = true;
            set.ID01 = "01_First";
            set.ID02 = "02_Second";
            set.ID03 = "03_Third";
            byte[] bytes = EncodePickupState(CapturePickupState(set));
            PickupState back = DecodePickupState(bytes, 0, bytes.Length);
            BankBagShapedItem restored = new BankBagShapedItem();
            restored.MidGameDeserialize(new List<object>(back.extra));
            Check(restored.HasSetOrder && restored.ID01 == "01_First" && restored.ID02 == "02_Second" && restored.ID03 == "03_Third",
                "fully set ids round trip unchanged");

            BankBagShapedItem mixed = new BankBagShapedItem();
            mixed.PickupObjectId = 423;
            mixed.ID01 = "01_Only";
            byte[] mixedBytes = EncodePickupState(CapturePickupState(mixed));
            PickupState mixedBack = DecodePickupState(mixedBytes, 0, mixedBytes.Length);
            BankBagShapedItem mixedRestored = new BankBagShapedItem();
            mixedRestored.MidGameDeserialize(new List<object>(mixedBack.extra));
            Check(mixedRestored.ID01 == "01_Only" && mixedRestored.ID02 == null && mixedRestored.ID03 == null,
                "a mixed bag keeps the set id and the null ids apart");

            BankBagShapedItem empty = new BankBagShapedItem();
            empty.PickupObjectId = 424;
            empty.ID01 = "";
            byte[] emptyBytes = EncodePickupState(CapturePickupState(empty));
            PickupState emptyBack = DecodePickupState(emptyBytes, 0, emptyBytes.Length);
            Check(emptyBack.extra[1] is string && (string)emptyBack.extra[1] == "",
                "an empty string stays an empty string and is not folded into null");
        }

        private static void LegRejections()
        {
            FloatShapedItem nan = new FloatShapedItem();
            nan.PickupObjectId = 425;
            nan.Accumulator = float.NaN;
            Check(Throws(delegate { EncodePickupState(CapturePickupState(nan)); }, "InvalidDataException", "unsupported primitive"),
                "a non-finite float is still refused");
            FloatShapedItem inf = new FloatShapedItem();
            inf.PickupObjectId = 426;
            inf.Accumulator = float.PositiveInfinity;
            Check(Throws(delegate { EncodePickupState(CapturePickupState(inf)); }, "InvalidDataException", "unsupported primitive"),
                "an infinite float is still refused");

            PickupState unknown = new PickupState();
            unknown.pickupId = 427; unknown.kind = 2; unknown.flags = 0;
            unknown.extra.Add(new List<int>());
            Check(Throws(delegate { EncodePickupState(unknown); }, "InvalidDataException", "unsupported primitive"),
                "an unknown object is still refused");

            PickupState big = new PickupState();
            big.pickupId = 428; big.kind = 2; big.flags = 0;
            big.extra.Add(new string('x', 513));
            Check(Throws(delegate { EncodePickupState(big); }, "InvalidDataException", "exceeds 512 bytes"),
                "a string over 512 bytes is still refused");

            PickupState many = new PickupState();
            many.pickupId = 429; many.kind = 2; many.flags = 0;
            for (int i = 0; i < 65; i++) many.extra.Add(i);
            Check(Throws(delegate { EncodePickupState(many); }, "InvalidDataException", "Invalid equipment state"),
                "more than 64 native fields is still refused");

            PickupState huge = new PickupState();
            huge.pickupId = 430; huge.kind = 2; huge.flags = 0;
            huge.extra.Add(new string('y', 512));
            huge.extra.Add(new string('z', 512));
            Check(Throws(delegate { EncodePickupState(huge); }, "InvalidDataException", "datagram budget"),
                "a payload over the datagram budget is still refused");

            PickupState badId = new PickupState();
            badId.pickupId = 70000; badId.kind = 2; badId.flags = 0;
            Check(Throws(delegate { EncodePickupState(badId); }, "InvalidDataException", "Invalid equipment state"),
                "an out of range pickup id is still refused");

            byte[] good = EncodePickupState(CapturePickupState(new BankBagShapedItem { PickupObjectId = 431 }));
            foreach (byte flag in new byte[] { 32, 64, 128 })
            {
                byte[] invalidFlags = (byte[])good.Clone();
                invalidFlags[3] |= flag;
                Check(DecodePickupState(invalidFlags, 0, invalidFlags.Length) == null,
                    "undefined equipment flag is still refused: " + flag);
            }
            byte[] badTag = (byte[])good.Clone();
            badTag[badTag.Length - 1] = 9;
            Check(DecodePickupState(badTag, 0, badTag.Length) == null, "an unknown wire tag is still refused");
            Check(DecodePickupState(good, 0, good.Length - 1) == null, "a truncated record is still refused");
        }

        private static void LegWireCompatibility()
        {
            BankBagShapedItem bag = new BankBagShapedItem();
            bag.PickupObjectId = 432;
            bag.ID01 = "keep";
            byte[] encoded = EncodePickupState(CapturePickupState(bag));
            PickupState state = DecodePickupState(encoded, 0, encoded.Length);
            Check(state != null, "the record still decodes with the existing framing");
            int nullTags = 0;
            for (int i = 0; i < state.extra.Count; i++) if (state.extra[i] == null) nullTags++;
            Check(nullTags == 2, "only the null fields take the new tag");
            byte[] again = EncodePickupState(state);
            Check(again.Length == encoded.Length, "re-encoding a decoded record is byte stable in length");
            bool same = again.Length == encoded.Length;
            for (int i = 0; same && i < again.Length; i++) if (again[i] != encoded[i]) same = false;
            Check(same, "re-encoding a decoded record is byte identical");
        }
    }
}
