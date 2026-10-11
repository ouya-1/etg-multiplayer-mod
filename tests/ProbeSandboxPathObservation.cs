using System;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

public static class ProbeSandboxPathObservation
{
    public sealed class Observation
    {
        public string path;
        public bool succeeded;
        public string finalNtPath;
        public int win32Error;
        public string errorStage;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint sharing,
        IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle,
        StringBuilder path, uint length, uint flags);

    public static Observation Observe(string path)
    {
        var result = new Observation { path = path };
        // Zero requested access, OPEN_EXISTING and directory semantics: metadata only.
        using (SafeFileHandle handle = CreateFileW(path, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero))
        {
            if (handle.IsInvalid)
            {
                result.win32Error = Marshal.GetLastWin32Error();
                result.errorStage = "open";
                return result;
            }
            var buffer = new StringBuilder(512);
            uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 2);
            if (length >= buffer.Capacity && length < 32768)
            {
                buffer = new StringBuilder((int)length + 1);
                length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 2);
            }
            if (length == 0 || length >= buffer.Capacity)
            {
                result.win32Error = length == 0 ? Marshal.GetLastWin32Error() : 206;
                result.errorStage = "final-path";
                return result;
            }
            result.finalNtPath = buffer.ToString();
            result.succeeded = true;
            return result;
        }
    }
}
