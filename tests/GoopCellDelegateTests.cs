using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private long goopNativeUnsupported;
        private void LogBoth(string text) { Console.WriteLine(text); }

        internal static void TestShippingMethods()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ProbeGoopNativeAdapter();
            if (!goopLens.supported) throw new Exception(goopLens.missing);
            GoopNativeLens.CellCalls calls = goopLens.Calls;
            if (calls.Add.Method != goopLens.addPosition || calls.Remove.Method != goopLens.removePosition
                || calls.Dirty.Method != goopLens.setDirty || calls.Ignite.Method != goopLens.igniteCell
                || calls.ForceClear.Method != goopLens.forceClear) throw new Exception("Wrong native binding");

            // Managed-only receiver/storage; skip MonoBehaviour/ScriptableObject constructors.
            Type type = typeof(DeadlyDeadlyGoopManager);
            DeadlyDeadlyGoopManager manager = (DeadlyDeadlyGoopManager)FormatterServices.GetUninitializedObject(type);
            manager.goopDefinition = (GoopDefinition)FormatterServices.GetUninitializedObject(typeof(GoopDefinition));
            manager.goopDefinition.CanBeIgnited = true;
            IntVector2 cell = new IntVector2(40, 60);
            IDictionary cells = (IDictionary)Activator.CreateInstance(goopLens.cells.FieldType);
            object data = FormatterServices.GetUninitializedObject(goopLens.isOnFire.DeclaringType);
            cells[cell] = data;
            goopLens.cells.SetValue(manager, cells);
            calls.Ignite(manager, cell);
            if (!(bool)goopLens.isOnFire.GetValue(data)) throw new Exception("Native ignite did not write cell");

            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            bool[,] dirty = new bool[8, 8];
            type.GetField("m_dirtyFlags", fields).SetValue(manager, dirty);
            type.GetField("CHUNK_SIZE", fields).SetValue(manager, 5);
            plugin.MarkGoopCellDirty(manager, cell);
            if (!dirty[1, 2] || !dirty[1, 3] || !dirty[2, 2] || !dirty[2, 3]) throw new Exception("Native dirty mask");

            Func<long> bytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            goopLens.remainingLifespan.SetValue(data, 0.25f);
            goopLens.lastSourceId.SetValue(data, 7);
            GoopNativeAddRefresh refresh, after;
            if (goopLens.readAddRefreshFast == null || !GoopReadAddRefresh(data, out refresh)
                || refresh.remainingLifespan != 0.25f || refresh.sourceId != 7) throw new Exception("Native refresh fields were not read");
            goopLens.remainingLifespan.SetValue(data, 3f);
            if (!GoopReadAddRefresh(data, out after) || after.remainingLifespan != 3f || refresh.SameAs(ref after))
                throw new Exception("Retained native object did not expose the effective lifetime write");
            goopLens.setDirty.Invoke(manager, new object[] { cell });
            const int count = 4096;
            long refreshStart = bytes();
            for (int index = 0; index < count; index++) GoopReadAddRefresh(data, out after);
            long refreshBytes = bytes() - refreshStart;
            if (refreshBytes != 0) throw new Exception("Native refresh snapshot allocated bytes: " + refreshBytes);
            Console.WriteLine("nativeRefreshReads={0} allocatedBytes={1} nativeUnityExecution=false", count, refreshBytes);
            long start = bytes();
            for (int i = 0; i < count; i++) plugin.MarkGoopCellDirty(manager, cell);
            long typed = bytes() - start;
            start = bytes();
            for (int i = 0; i < count; i++) goopLens.setDirty.Invoke(manager, new object[] { cell });
            long reflected = bytes() - start;
            goopLens.positions.SetValue(manager, new System.Collections.Generic.HashSet<IntVector2> { cell });
            calls.Remove(manager, cell);
            if (cells.Contains(cell)) throw new Exception("Native removal left cell in manager");
            cells[cell] = data;
            StaticReferenceManager.AllGoops.Add(manager);
            if (!plugin.GoopReplayCellForceClear(10, 15) || cells.Contains(cell))
                throw new Exception("Native force-clear missed world cell containing (40, 60)");
            StaticReferenceManager.AllGoops.Clear();

            Console.WriteLine("shippingBindings=5 shippingCalls=Ignite,Dirty,Remove,ForceClear dirtyCalls={0} delegateBytes={1} reflectionBytes={2} host=FrameworkCLR Unity=false", count, typed, reflected);
            if (typed != 0 || reflected <= typed) throw new Exception("Dirty dispatch allocation regression");
        }
    }

    internal static class GoopCellDelegateTests
    {
        private static void Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
                string file = Path.Combine(args[0], new AssemblyName(request.Name).Name + ".dll");
                return File.Exists(file) ? Assembly.LoadFrom(file) : null;
            };
            EtgMultiplayerPlugin.TestShippingMethods();
        }
    }
}
