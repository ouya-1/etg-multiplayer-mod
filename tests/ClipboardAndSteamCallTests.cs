using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace UnityEngine
{
    public static class GUIUtility
    {
        public static string Value;
        public static bool IgnoreWrite;
        public static string systemCopyBuffer { get { return Value; } set { if (!IgnoreWrite) Value = value; } }
    }
    public static class Debug { public static void Log(string text) { } }
}

namespace Steamworks
{
    public struct SteamAPICall_t
    {
        public int Id;
        public static readonly SteamAPICall_t Invalid;
        public static bool operator ==(SteamAPICall_t left, SteamAPICall_t right) { return left.Id == right.Id; }
        public static bool operator !=(SteamAPICall_t left, SteamAPICall_t right) { return !(left == right); }
        public override bool Equals(object other) { return other is SteamAPICall_t && this == (SteamAPICall_t)other; }
        public override int GetHashCode() { return Id; }
    }

    public sealed class CallResult<T>
    {
        private static readonly Dictionary<int, CallResult<T>> Registered = new Dictionary<int, CallResult<T>>();
        private Action<T, bool> callback;
        private int id;
        public static int Created;
        public static CallResult<T> Create(Action<T, bool> completed) { Created++; return new CallResult<T> { callback = completed }; }
        public void Set(SteamAPICall_t call) { Cancel(); id = call.Id; Registered.Add(id, this); }
        public void Cancel() { if (id != 0) { Registered.Remove(id); id = 0; } }
        public static void Deliver(int call, T value, bool io)
        {
            CallResult<T> result;
            if (!Registered.TryGetValue(call, out result)) return;
            result.Cancel();
            result.callback(value, io);
        }
    }
}

namespace EtgMultiplayer
{
    internal static class ClipboardWin32Fixture
    {
        internal enum Fault { None, NoOwner, Alloc, Lock, LockException, Empty, Write }
        internal static Fault fault;
        internal static int opens, closes, frees, unlocks, empties, writes;
        internal static string written;
        internal static IntPtr transferred;
        internal static IntPtr GetActiveWindow() { return fault == Fault.NoOwner ? IntPtr.Zero : new IntPtr(2); }
        internal static bool OpenClipboard(IntPtr owner) { opens++; return owner != IntPtr.Zero; }
        internal static bool CloseClipboard() { closes++; return true; }
        internal static bool EmptyClipboard() { empties++; return fault != Fault.Empty; }
        internal static IntPtr GetClipboardData(uint format) { return IntPtr.Zero; }
        internal static bool IsClipboardFormatAvailable(uint format) { return false; }
        internal static IntPtr GlobalAlloc(uint flags, UIntPtr bytes)
        { return fault == Fault.Alloc ? IntPtr.Zero : Marshal.AllocHGlobal((int)bytes.ToUInt32()); }
        internal static IntPtr GlobalLock(IntPtr handle)
        {
            if (fault == Fault.LockException) throw new InvalidOperationException("fixture");
            return fault == Fault.Lock ? IntPtr.Zero : handle;
        }
        internal static bool GlobalUnlock(IntPtr handle) { unlocks++; return true; }
        internal static IntPtr GlobalFree(IntPtr handle) { frees++; Marshal.FreeHGlobal(handle); return IntPtr.Zero; }
        internal static IntPtr SetClipboardData(uint format, IntPtr handle)
        {
            writes++;
            if (fault == Fault.Write) return IntPtr.Zero;
            written = Marshal.PtrToStringUni(handle);
            return transferred = handle;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static int checks;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new Exception(name);
        }

        private static void ClipboardCases()
        {
            const string value = "Steam 房间 42";
            foreach (ClipboardWin32Fixture.Fault fault in Enum.GetValues(typeof(ClipboardWin32Fixture.Fault)))
            {
                ClipboardWin32Fixture.fault = fault;
                ClipboardWin32Fixture.opens = ClipboardWin32Fixture.closes = ClipboardWin32Fixture.frees = 0;
                ClipboardWin32Fixture.unlocks = ClipboardWin32Fixture.empties = ClipboardWin32Fixture.writes = 0;
                UnityEngine.GUIUtility.Value = null;
                Check(ClipboardBridge.SetText(value), "copy or fallback succeeds: " + fault);
                bool native = fault == ClipboardWin32Fixture.Fault.None;
                Check(native ? ClipboardWin32Fixture.written == value && UnityEngine.GUIUtility.Value == null
                    : UnityEngine.GUIUtility.Value == value, "native Unicode transfer or correct Unity fallback: " + fault);
                Check(ClipboardWin32Fixture.opens == ClipboardWin32Fixture.closes, "close successful Win32 opens: " + fault);
                int frees = native || fault == ClipboardWin32Fixture.Fault.NoOwner || fault == ClipboardWin32Fixture.Fault.Alloc ? 0 : 1;
                Check(ClipboardWin32Fixture.frees == frees, "only caller-owned buffers are freed, exactly once: " + fault);
                int ownershipAttempt = native || fault == ClipboardWin32Fixture.Fault.Empty || fault == ClipboardWin32Fixture.Fault.Write ? 1 : 0;
                Check(ClipboardWin32Fixture.unlocks == ownershipAttempt && ClipboardWin32Fixture.empties == ownershipAttempt,
                    "never empty clipboard before staging a complete payload: " + fault);
                if (ClipboardWin32Fixture.transferred != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(ClipboardWin32Fixture.transferred);
                    ClipboardWin32Fixture.transferred = IntPtr.Zero;
                }
            }
            UnityEngine.GUIUtility.IgnoreWrite = true;
            UnityEngine.GUIUtility.Value = "unchanged";
            Check(!ClipboardBridge.SetText(value) && UnityEngine.GUIUtility.Value == "unchanged", "both paths failing is not reported as success");
        }

        private static void SteamCallCases()
        {
            var pool = new SteamLobbyCalls<int>();
            var completed = new List<int>();
            var retired = pool.Reserve(delegate(int value, bool io) { completed.Add(-value); });
            retired.Set(new Steamworks.SteamAPICall_t { Id = 1 });
            SteamLobbyCalls<int>.Slot current = null;
            current = pool.Reserve(delegate(int value, bool io)
            {
                completed.Add(value);
                var nested = pool.Reserve(delegate(int next, bool ignored) { completed.Add(next); });
                Check(nested != retired && nested != current, "dispatching and pending registrations are not re-used");
                nested.Set(new Steamworks.SteamAPICall_t { Id = 3 });
            });
            current.Set(new Steamworks.SteamAPICall_t { Id = 2 });
            Steamworks.CallResult<int>.Deliver(2, 22, false);
            Steamworks.CallResult<int>.Deliver(1, 11, false);
            Check(pool.Count == 1 && completed.Count == 2 && completed[0] == 22 && completed[1] == -11,
                "an older pending operation still dispatches to its own generation after the newer one");
            pool.CancelAll();
            Steamworks.CallResult<int>.Deliver(3, 33, false);
            Check(pool.Count == 0 && completed.Count == 2, "shutdown cancels active registrations without invoking them");
            for (int round = 4; round < 1004; round++)
            {
                pool.Reserve(delegate(int value, bool io) { completed.Add(value); }).Set(new Steamworks.SteamAPICall_t { Id = round });
                Steamworks.CallResult<int>.Deliver(round, round, false);
            }
            Check(pool.Count == 0 && completed.Count == 1002 && Steamworks.CallResult<int>.Created == 3,
                "one thousand completions re-use the existing slots");
        }

        public static void Main()
        {
            ClipboardCases();
            SteamCallCases();
            Console.WriteLine("CLIPBOARD-STEAM-LIFETIME checks=" + checks + " failures=0");
        }
    }
}
