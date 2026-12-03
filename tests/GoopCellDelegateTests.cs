using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal static void TestShippingMethods()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            goopNativeAdapterReady = true;

            // Managed-only receiver/storage; skip MonoBehaviour/ScriptableObject constructors.
            Type type = typeof(DeadlyDeadlyGoopManager);
            DeadlyDeadlyGoopManager manager = (DeadlyDeadlyGoopManager)FormatterServices.GetUninitializedObject(type);
            var cachedPointer = typeof(UnityEngine.Object).GetField("m_CachedPtr", BindingFlags.Instance | BindingFlags.NonPublic);
            cachedPointer.SetValue(manager, new IntPtr(1));
            manager.goopDefinition = (GoopDefinition)FormatterServices.GetUninitializedObject(typeof(GoopDefinition));
            manager.goopDefinition.CanBeIgnited = true;
            IntVector2 cell = new IntVector2(40, 60);
            var cells = new Dictionary<IntVector2, DeadlyDeadlyGoopManager.GoopPositionData>(new IntVector2EqualityComparer());
            var data = (DeadlyDeadlyGoopManager.GoopPositionData)FormatterServices.GetUninitializedObject(
                typeof(DeadlyDeadlyGoopManager.GoopPositionData));
            cells[cell] = data;
            manager.m_goopedCells = cells;
            if (!plugin.GoopReplayCellIgnite(manager, cell) || !data.IsOnFire) throw new Exception("Native ignite did not write cell");

            bool[,] dirty = new bool[8, 8];
            manager.m_dirtyFlags = dirty;
            manager.CHUNK_SIZE = 5;
            plugin.MarkGoopCellDirty(manager, cell);
            if (!dirty[1, 2] || !dirty[1, 3] || !dirty[2, 2] || !dirty[2, 3]) throw new Exception("Native dirty mask");

            Func<long> bytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            data.remainingLifespan = 0.25f;
            data.lastSourceID = 7;
            GoopNativeAddRefresh refresh, after;
            if (!GoopReadAddRefresh(data, out refresh)
                || refresh.remainingLifespan != 0.25f || refresh.sourceId != 7) throw new Exception("Native refresh fields were not read");
            data.remainingLifespan = 3f;
            if (!GoopReadAddRefresh(data, out after) || after.remainingLifespan != 3f || refresh.SameAs(ref after))
                throw new Exception("Retained native object did not expose the effective lifetime write");
            GoopNativeLightCell light;
            if (!plugin.GoopNativeTryReadLight(cells, cell, out light) || light.remainingLifespan != 3f
                || light.sourceId != 7 || !light.isOnFire) throw new Exception("Native light reader lost current cell state");
            MethodInfo setDirty = type.GetMethod("SetDirty");
            setDirty.Invoke(manager, new object[] { cell });
            const int count = 4096;
            long refreshStart = bytes();
            for (int index = 0; index < count; index++) GoopReadAddRefresh(data, out after);
            long refreshBytes = bytes() - refreshStart;
            if (refreshBytes != 0) throw new Exception("Native refresh snapshot allocated bytes: " + refreshBytes);
            Console.WriteLine("nativeRefreshReads={0} allocatedBytes={1} nativeUnityExecution=false", count, refreshBytes);
            long lightStart = bytes();
            for (int index = 0; index < count; index++) plugin.GoopNativeTryReadLight(cells, cell, out light);
            long lightBytes = bytes() - lightStart;
            if (lightBytes != 0) throw new Exception("Native light snapshot allocated bytes: " + lightBytes);
            Console.WriteLine("nativeLightReads={0} allocatedBytes={1} nativeUnityExecution=false", count, lightBytes);
            long start = bytes();
            for (int i = 0; i < count; i++) plugin.MarkGoopCellDirty(manager, cell);
            long typed = bytes() - start;
            start = bytes();
            for (int i = 0; i < count; i++) setDirty.Invoke(manager, new object[] { cell });
            long reflected = bytes() - start;
            manager.m_goopedPositions = new HashSet<IntVector2> { cell };
            if (!plugin.GoopReplayCellRemove(manager, cell) || cells.ContainsKey(cell))
                throw new Exception("Native removal left cell in manager");
            cells[cell] = data;
            StaticReferenceManager.AllGoops.Add(manager);
            if (!plugin.GoopReplayCellForceClear(10, 15) || cells.ContainsKey(cell))
                throw new Exception("Native force-clear missed world cell containing (40, 60)");
            StaticReferenceManager.AllGoops.Clear();

            Console.WriteLine("shippingCalls=Ignite,Dirty,Remove,ForceClear dirtyCalls={0} typedBytes={1} reflectionBytes={2} host=FrameworkCLR Unity=false", count, typed, reflected);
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
