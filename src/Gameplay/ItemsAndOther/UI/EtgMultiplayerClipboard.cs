using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace EtgMultiplayer
{
    // 系统剪贴板读写。dfGUI 自带的 dfClipboardHelper 通过反射读写
    // GUIUtility.systemCopyBuffer，在部分机器上会静默拿不到内容
    // （用户实测：加入输入框 Ctrl+V 粘贴无效、房间号也没法复制）。
    // 这里先走 Unity 接口，拿不到/写不上再用 Win32 兜底，两条路都试。
    // public：四开夹具（独立程序集）要直接调用它做剪贴板往返断言。
    public static class ClipboardBridge
    {
        // OpenClipboard 是互斥的：Unity 内部/其它进程会短暂持有剪贴板，实测 ~10ms 内放行。
        private const int LockRetryCount = 5;
        private const int LockRetryMilliseconds = 10;

        // 读写都以 Win32 为准（带锁重试）；Unity 的 systemCopyBuffer 只作兜底——
        // 实测它的 setter 会静默不生效（写后 get 返回空），这正是 dfGUI 反射粘贴失效的根因。
        public static string GetText()
        {
            string text = GetClipboardWin32();
            if (!string.IsNullOrEmpty(text)) return text;
            try
            {
                text = GUIUtility.systemCopyBuffer;
                if (!string.IsNullOrEmpty(text)) return text;
            }
            catch (Exception) { }
            return "";
        }

        public static bool SetText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            try { if (SetClipboardWin32(text)) return true; }
            catch (Exception) { }
            try
            {
                GUIUtility.systemCopyBuffer = text;
                if (GUIUtility.systemCopyBuffer == text) return true; // setter 真的生效才算数
            }
            catch (Exception) { }
            return false;
        }

        private const uint CF_UNICODETEXT = 13u;
        private const uint GMEM_MOVEABLE = 0x0002u;

        [DllImport("user32.dll")] private static extern bool OpenClipboard(IntPtr hWndNewOwner);
        [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")] private static extern bool CloseClipboard();
        [DllImport("user32.dll")] private static extern bool EmptyClipboard();
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint uFormat);
        [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);
        [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr hMem);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr hMem);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr hMem);

        private static string GetClipboardWin32()
        {
            if (!IsClipboardFormatAvailable(CF_UNICODETEXT)) return null; // 空剪贴板是合法状态
            for (int attempt = 0; attempt < LockRetryCount; attempt++)
            {
                if (OpenClipboard(IntPtr.Zero))
                {
                    try
                    {
                        IntPtr handle = GetClipboardData(CF_UNICODETEXT);
                        if (handle == IntPtr.Zero) return null;
                        IntPtr pointer = GlobalLock(handle);
                        if (pointer == IntPtr.Zero) return null;
                        try { return Marshal.PtrToStringUni(pointer); }
                        finally { GlobalUnlock(handle); }
                    }
                    finally { CloseClipboard(); }
                }
                System.Threading.Thread.Sleep(LockRetryMilliseconds);
            }
            UnityEngine.Debug.Log("[EtgmClipboard] win32 get: clipboard stayed locked");
            return null;
        }

        private static bool SetClipboardWin32(string text)
        {
            IntPtr owner = GetActiveWindow();
            if (owner == IntPtr.Zero) return false;
            for (int attempt = 0; attempt < LockRetryCount; attempt++)
            {
                if (OpenClipboard(owner))
                {
                    try
                    {
                        IntPtr handle = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)((text.Length + 1) * 2));
                        if (handle == IntPtr.Zero) return false;
                        bool ownedBySystem = false;
                        try
                        {
                            IntPtr pointer = GlobalLock(handle);
                            if (pointer == IntPtr.Zero) return false;
                            try
                            {
                                Marshal.Copy(text.ToCharArray(), 0, pointer, text.Length);
                                Marshal.WriteInt16(pointer, text.Length * 2, 0);
                            }
                            finally { GlobalUnlock(handle); }
                            ownedBySystem = EmptyClipboard() && SetClipboardData(CF_UNICODETEXT, handle) != IntPtr.Zero;
                            return ownedBySystem;
                        }
                        finally { if (!ownedBySystem) GlobalFree(handle); }
                    }
                    finally { CloseClipboard(); }
                }
                System.Threading.Thread.Sleep(LockRetryMilliseconds);
            }
            UnityEngine.Debug.Log("[EtgmClipboard] win32 set: clipboard stayed locked");
            return false;
        }
    }
}
