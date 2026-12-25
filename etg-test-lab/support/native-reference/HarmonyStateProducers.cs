using HarmonyLib;

public static class StateProbe
{
    public static void Shared() { }
    public static void Exclusive() { }
    public static void Unwired() { }
    public static void Separate() { }
    public static void Repeated() { }
    public static void Incompatible() { }
    public static void Missing() { }

    public static void First(out bool __state) { __state = true; }
    public static void Second(ref bool __state) { __state = !__state; }
    public static void Read(bool __state) { }
    public static void ObjectState(ref object __state) { __state = null; }
    public static class OtherOwner
    {
        public static void Second(ref bool __state) { __state = false; }
    }

    private static void NoCaller(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(StateProbe), "Unwired"), prefix: new HarmonyMethod(typeof(StateProbe), "First"));
    }

    public static void Install(Harmony harmony, bool branch)
    {
        var first = new HarmonyMethod(typeof(StateProbe), "First");
        var second = new HarmonyMethod(typeof(StateProbe), "Second");
        var read = new HarmonyMethod(typeof(StateProbe), "Read");
        harmony.Patch(AccessTools.Method(typeof(StateProbe), "Shared"), prefix: first, finalizer: read);
        harmony.Patch(AccessTools.Method(typeof(StateProbe), "Shared"), prefix: second);
        if (branch) harmony.Patch(AccessTools.Method(typeof(StateProbe), "Exclusive"), prefix: first);
        else harmony.Patch(AccessTools.Method(typeof(StateProbe), "Exclusive"), prefix: second);
        harmony.Patch(AccessTools.Method(typeof(StateProbe), "Unwired"), prefix: second);
        harmony.Patch(AccessTools.Method(typeof(StateProbe), "Separate"), prefix: first, finalizer: read);
        harmony.Patch(AccessTools.Method(typeof(StateProbe), "Separate"), prefix: new HarmonyMethod(typeof(OtherOwner), "Second"));
        var selected = branch ? first : new HarmonyMethod(typeof(StateProbe).GetMethod("First"));
        harmony.Patch(AccessTools.Method(typeof(StateProbe), "Repeated"), prefix: selected);
#if INVALID
        harmony.Patch(AccessTools.Method(typeof(StateProbe), "Repeated"), prefix: first);
        harmony.Patch(AccessTools.Method(typeof(StateProbe), "Incompatible"), prefix: first);
        harmony.Patch(AccessTools.Method(typeof(StateProbe), "Incompatible"), prefix: new HarmonyMethod(typeof(StateProbe), "ObjectState"));
        harmony.Patch(AccessTools.Method(typeof(StateProbe), "Missing"), finalizer: read);
#endif
    }
}
