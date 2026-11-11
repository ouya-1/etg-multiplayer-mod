using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 down { get { return new Vector2(0f, -1f); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
        public static explicit operator Vector2(Vector3 a) { return new Vector2(a.x, a.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
}
public sealed class Transform { public Vector3 position; }
public sealed class SpeculativeRigidbody { public Vector2 UnitCenter; }
public sealed class FoyerGungeonDoor
{
    public bool LoadsCustomLevel, LoadsCharacterSelect, ReturnToFoyerFromTutorial, southernDoor;
    public SpeculativeRigidbody specRigidbody;
    public Transform transform = new Transform();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private Vector2[] points;
        private int mask;
        private readonly List<int> observed = new List<int>();
        private void ObserveFoyerSlot(int slot, out Vector2 point, out bool connected)
        {
            observed.Add(slot);
            point = points[slot];
            connected = (mask & (1 << slot)) != 0;
        }
        private sealed class Case
        {
            public string Name;
            public FoyerGungeonDoor Door;
            public Vector2[] Points;
            public int Mask, Present, Required;
            public bool Allowed;
            public Case(string name, FoyerGungeonDoor door, Vector2[] points, int mask, bool allowed, int present, int required)
            { Name = name; Door = door; Points = points; Mask = mask; Allowed = allowed; Present = present; Required = required; }
        }
        private static int checks, failures;
        private static void Check(string name, bool pass)
        {
            checks++;
            if (!pass) failures++;
            Console.WriteLine("CHECK|" + name + "|" + (pass ? "PASS" : "FAIL"));
        }
        private static FoyerGungeonDoor Door(Vector2 center)
        { return new FoyerGungeonDoor { specRigidbody = new SpeculativeRigidbody { UnitCenter = new Vector2(center.x, center.y + 1.5f) } }; }
        private static Vector2[] Four(Vector2 point) { return new[] { point, point, point, point }; }
        public static int Main()
        {
            var cases = new List<Case>();
            int[] counts = { 0, 1, 1, 2, 1, 2, 2, 3, 1, 2, 2, 3, 2, 3, 3, 4 };
            int[] mixedPresent = { 0, 0, 1, 1, 1, 1, 2, 2, 1, 1, 2, 2, 2, 2, 3, 3 };
            for (int m = 0; m < 16; m++)
            {
                cases.Add(new Case("mask." + m + ".inside", Door(new Vector2()), Four(new Vector2()), m, m != 0, counts[m], counts[m]));
                cases.Add(new Case("mask." + m + ".boundary", Door(new Vector2()), new[] {
                    new Vector2(2.5f, 0f), new Vector2(0f, 2.5f), new Vector2(-2.5f, 0f), new Vector2(0f, -2.5f) }, m, m != 0, counts[m], counts[m]));
                cases.Add(new Case("mask." + m + ".outside", Door(new Vector2()), Four(new Vector2(2.5001f, 0f)), m, false, 0, counts[m]));
                Vector2[] mixed = Four(new Vector2()); mixed[0] = new Vector2(3f, 0f);
                cases.Add(new Case("mask." + m + ".first-outside", Door(new Vector2()), mixed, m, m != 0 && (m & 1) == 0, mixedPresent[m], counts[m]));
            }
            float[] bad = { float.NaN, float.PositiveInfinity, float.NegativeInfinity };
            for (int axis = 0; axis < 2; axis++)
                for (int value = 0; value < bad.Length; value++)
                {
                    Vector2 point = axis == 0 ? new Vector2(bad[value], 0f) : new Vector2(0f, bad[value]);
                    string name = "nonfinite." + axis + "." + value;
                    cases.Add(new Case(name + ".center", Door(point), Four(new Vector2()), 15, false, 0, 4));
                    Vector2[] points = Four(new Vector2()); points[0] = point;
                    cases.Add(new Case(name + ".first-connected", Door(new Vector2()), points, 15, false, 3, 4));
                    cases.Add(new Case(name + ".disconnected", Door(new Vector2()), points, 14, true, 3, 3));
                }
            for (int axis = 0; axis < 2; axis++)
                for (int sign = 0; sign < 2; sign++)
                {
                    float extreme = sign == 0 ? float.MaxValue : -float.MaxValue;
                    Vector2 center = axis == 0 ? new Vector2(extreme, 0f) : new Vector2(0f, extreme);
                    Vector2 opposite = axis == 0 ? new Vector2(-extreme, 0f) : new Vector2(0f, -extreme);
                    string name = "finite-max." + axis + "." + sign;
                    Vector2[] deltaOverflow = Four(center); deltaOverflow[0] = opposite;
                    Vector2[] squareOverflow = Four(new Vector2()); squareOverflow[0] = center;
                    cases.Add(new Case(name + ".subtract-overflow", Door(center), deltaOverflow, 15, false, 3, 4));
                    cases.Add(new Case(name + ".square-overflow", Door(new Vector2()), squareOverflow, 15, false, 3, 4));
                    cases.Add(new Case(name + ".coincident", Door(center), Four(center), 15, true, 4, 4));
                }
            for (int flag = 0; flag < 4; flag++)
            {
                FoyerGungeonDoor door = Door(new Vector2());
                door.LoadsCustomLevel = flag == 0; door.LoadsCharacterSelect = flag == 1;
                door.ReturnToFoyerFromTutorial = flag == 2; door.southernDoor = flag == 3;
                cases.Add(new Case("non-main.flag." + flag, door, Four(new Vector2()), 15, false, 0, 0));
            }
            cases.Add(new Case("non-main.null", null, Four(new Vector2()), 15, false, 0, 0));
            FoyerGungeonDoor fallback = Door(new Vector2()); fallback.specRigidbody = null;
            fallback.transform.position = new Vector3(10f, 20f, 7f);
            cases.Add(new Case("fallback.boundary-offset", fallback, Four(new Vector2(10f, 16f)), 15, true, 4, 4));
            cases.Add(new Case("fallback.outside", fallback, Four(new Vector2(10f, 15.9f)), 15, false, 0, 4));
            FoyerGungeonDoor priority = Door(new Vector2(10f, 18.5f)); priority.transform.position = new Vector3(-50f, -50f, 0f);
            cases.Add(new Case("rigidbody.priority-offset", priority, Four(new Vector2(10f, 16f)), 15, true, 4, 4));
            foreach (Case item in cases)
            {
                var plugin = new EtgMultiplayerPlugin { points = item.Points, mask = item.Mask };
                int before = failures, candidatePresent, candidateRequired, baselinePresent, baselineRequired;
                bool candidate = plugin.EvaluateFoyerGate(item.Door, out candidatePresent, out candidateRequired);
                string candidateSlots = string.Join(",", plugin.observed);
                plugin.observed.Clear();
                bool baseline = plugin.EvaluateFoyerGateBaseline(item.Door, out baselinePresent, out baselineRequired);
                string baselineSlots = string.Join(",", plugin.observed);
                string expectedSlots = item.Name.StartsWith("non-main.", StringComparison.Ordinal) ? "" : "0,1,2,3";
                Check(item.Name + ".candidate.boolean", candidate == item.Allowed);
                Check(item.Name + ".candidate.present", candidatePresent == item.Present);
                Check(item.Name + ".candidate.required", candidateRequired == item.Required);
                Check(item.Name + ".candidate.slots", candidateSlots == expectedSlots);
                Check(item.Name + ".baseline.boolean", baseline == item.Allowed);
                Check(item.Name + ".baseline.present", baselinePresent == item.Present);
                Check(item.Name + ".baseline.required", baselineRequired == item.Required);
                Check(item.Name + ".baseline.slots", baselineSlots == expectedSlots);
                Check(item.Name + ".equivalent", candidate == baseline && candidatePresent == baselinePresent && candidateRequired == baselineRequired && candidateSlots == baselineSlots);
                Console.WriteLine("CASE|" + item.Name + "|" + (before == failures ? "PASS" : "FAIL"));
            }
            Console.WriteLine("SUMMARY|" + cases.Count + "|" + checks + "|" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
