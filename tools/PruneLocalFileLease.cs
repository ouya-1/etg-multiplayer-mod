using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PruneLocal
{
    public static class RuntimeIdentity
    {
        public static string SourceSha256 { get; private set; }
        public static void Bind(string sourceSha256)
        {
            if (SourceSha256 != null && SourceSha256 != sourceSha256)
                throw new IOException("LOADED_NATIVE_SOURCE_CHANGED_START_NEW_PROCESS");
            SourceSha256 = sourceSha256;
        }
    }

    public sealed class Identity
    {
        public string Path;
        public string FileId;
        public long Bytes;
        public long Created;
        public uint Links;
        public uint Attributes;
        public string Sha256;
    }

    internal static class Native
    {
        internal const uint Read = 0x80000000, Delete = 0x10000, ReadAttributes = 0x80;
        internal const uint ShareRead = 1, OpenExisting = 3;
        internal const uint OpenReparsePoint = 0x00200000, BackupSemantics = 0x02000000;

        [StructLayout(LayoutKind.Sequential)]
        internal struct Info
        {
            internal uint Attributes;
            internal System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
            internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern SafeFileHandle CreateFileW(string path, uint access, uint share,
            IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool GetFileInformationByHandle(SafeFileHandle file, out Info info);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern uint GetFinalPathNameByHandleW(SafeFileHandle file,
            StringBuilder path, uint length, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool SetFileInformationByHandle(SafeFileHandle file,
            int kind, ref int value, uint length);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern uint GetFileAttributesW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern bool GetVolumeInformationByHandleW(SafeFileHandle file,
            StringBuilder volume, uint volumeLength, out uint serial, out uint componentLength,
            out uint flags, StringBuilder filesystem, uint filesystemLength);

        internal static Exception Error(string operation, string path)
        {
            int code = Marshal.GetLastWin32Error();
            return new IOException(operation + ": " + path + " (Win32 " + code + ": " +
                new Win32Exception(code).Message + ")");
        }

        internal static string Full(string path)
        {
            string full = System.IO.Path.GetFullPath(path);
            if (full.Length < 3 || full[1] != ':' || full[2] != '\\' ||
                full.IndexOf(':', 2) >= 0)
                throw new IOException("LOCAL_DOS_PATH_REQUIRED: " + path);
            foreach (string part in full.Substring(3).Split('\\'))
                if (part.Length != 0 && (part.EndsWith(".") || part.EndsWith(" ") ||
                    part.IndexOf('~') >= 0))
                    throw new IOException("PATH_ALIAS: " + path);
            return full.Length == 3 ? full : full.TrimEnd('\\');
        }

        internal static string NativePath(string path) { return @"\\?\" + path; }

        internal static Identity Inspect(SafeFileHandle handle, string expected, bool directory)
        {
            Info info;
            if (!GetFileInformationByHandle(handle, out info)) throw Error("FILE_ID_FAILED", expected);
            bool isDirectory = (info.Attributes & 0x10) != 0;
            if (isDirectory != directory || (info.Attributes & 0x400) != 0)
                throw new IOException("REPARSE_OR_TYPE_CHANGED: " + expected);
            var buffer = new StringBuilder(32768);
            uint size = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
            if (size == 0 || size >= buffer.Capacity) throw Error("FINAL_PATH_FAILED", expected);
            string finalPath = buffer.ToString();
            if (!String.Equals(finalPath.TrimEnd('\\'), NativePath(expected).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase))
                throw new IOException("FINAL_PATH_MISMATCH: " + expected + " -> " + finalPath);
            return new Identity
            {
                Path = expected,
                FileId = info.Volume.ToString("X8") + ":" + info.IndexHigh.ToString("X8") +
                    info.IndexLow.ToString("X8"),
                Bytes = checked((long)(((ulong)info.SizeHigh << 32) | info.SizeLow)),
                Created = unchecked(((long)info.Creation.dwHighDateTime << 32) |
                    (uint)info.Creation.dwLowDateTime),
                Links = info.Links,
                Attributes = info.Attributes
            };
        }
    }

    public sealed class FileLease : IDisposable
    {
        private readonly SafeFileHandle handle;
        private readonly FileStream stream;
        private readonly bool mayDelete;
        private bool disposed;
        public readonly string Path;

        internal FileLease(string path, bool exclusive, bool deleteAccess)
        {
            Path = Native.Full(path);
            mayDelete = deleteAccess;
            handle = Native.CreateFileW(Native.NativePath(Path),
                Native.Read | (deleteAccess ? Native.Delete : 0),
                exclusive ? 0 : Native.ShareRead, IntPtr.Zero, Native.OpenExisting,
                Native.OpenReparsePoint, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                Exception error = Native.Error("FILE_LOCK_FAILED", Path);
                handle.Dispose();
                throw error;
            }
            try
            {
                Identity identity = Native.Inspect(handle, Path, false);
                if (exclusive && (identity.Links != 1 || (identity.Attributes & 0x1001) != 0))
                    throw new IOException("TARGET_HARDLINK_READONLY_OR_OFFLINE: " + Path);
                stream = new FileStream(handle, FileAccess.Read);
            }
            catch { handle.Dispose(); throw; }
        }

        public Identity Snapshot()
        {
            if (disposed) throw new ObjectDisposedException("FileLease");
            Identity before = Native.Inspect(handle, Path, false);
            if (before.Bytes > 16777216) throw new IOException("FILE_SIZE_LIMIT: " + Path);
            stream.Position = 0;
            using (var hash = SHA256.Create())
                before.Sha256 = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
            Identity after = Native.Inspect(handle, Path, false);
            if (before.FileId != after.FileId || before.Bytes != after.Bytes ||
                before.Created != after.Created || before.Links != after.Links ||
                before.Attributes != after.Attributes)
                throw new IOException("FILE_CHANGED_UNDER_LEASE: " + Path);
            return before;
        }

        public byte[] Read()
        {
            Identity identity = Snapshot();
            stream.Position = 0;
            var data = new byte[checked((int)identity.Bytes)];
            int read = 0;
            while (read < data.Length)
            {
                int count = stream.Read(data, read, data.Length - read);
                if (count == 0) throw new IOException("SHORT_READ: " + Path);
                read += count;
            }
            return data;
        }

        public void DeleteVerified(string fileId, long created, long bytes, string sha256)
        {
            if (!mayDelete) throw new IOException("DELETE_ACCESS_NOT_GRANTED");
            Identity current = Snapshot();
            if (current.FileId != fileId || current.Created != created || current.Bytes != bytes ||
                !String.Equals(current.Sha256, sha256, StringComparison.OrdinalIgnoreCase) ||
                current.Links != 1)
                throw new IOException("DELETE_IDENTITY_CHANGED: " + Path);
            // No pathname delete or fallback. The verified, exclusive handle is the delete target.
            int disposition = 1;
            if (!Native.SetFileInformationByHandle(handle, 4, ref disposition, 4))
                throw Native.Error("DELETE_DISPOSITION_FAILED", Path);
            Dispose();
            uint attributes = Native.GetFileAttributesW(Native.NativePath(Path));
            int error = Marshal.GetLastWin32Error();
            if (attributes != UInt32.MaxValue || error != 2)
                throw new IOException("DELETE_RESULT_UNCERTAIN: " + Path + " (Win32 " + error + ")");
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (stream != null) stream.Dispose();
            handle.Dispose();
        }
    }

    public sealed class LeaseSet : IDisposable
    {
        private readonly Dictionary<string, SafeFileHandle> directories =
            new Dictionary<string, SafeFileHandle>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, FileLease> files =
            new Dictionary<string, FileLease>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> directoryOrder = new List<string>();
        public readonly string Root;

        public LeaseSet(string root)
        {
            Root = Native.Full(root);
            try
            {
                PinDirectory(Root);
                uint serial, componentLength, flags;
                var volume = new StringBuilder(256);
                var filesystem = new StringBuilder(256);
                if (!Native.GetVolumeInformationByHandleW(directories[Root], volume, 256,
                    out serial, out componentLength, out flags, filesystem, 256))
                    throw Native.Error("FILESYSTEM_QUERY_FAILED", Root);
                if (filesystem.ToString() != "NTFS")
                    throw new IOException("REVIEWED_FILESYSTEM_NTFS_REQUIRED");
            }
            catch { Dispose(); throw; }
        }

        public void PinDirectory(string path)
        {
            string full = Native.Full(path);
            if (directories.ContainsKey(full)) return;
            string parent = System.IO.Path.GetDirectoryName(full);
            if (!String.IsNullOrEmpty(parent)) PinDirectory(parent);
            // Attribute-only handles do not participate in Windows sharing checks.
            var handle = Native.CreateFileW(Native.NativePath(full), Native.Read,
                Native.ShareRead, IntPtr.Zero, Native.OpenExisting,
                Native.BackupSemantics | Native.OpenReparsePoint, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                Exception error = Native.Error("ANCESTOR_LOCK_FAILED", full);
                handle.Dispose();
                throw error;
            }
            try { Native.Inspect(handle, full, true); }
            catch { handle.Dispose(); throw; }
            directories.Add(full, handle);
            directoryOrder.Add(full);
        }

        public FileLease Open(string path, bool target, bool deleteAccess)
        {
            string full = Native.Full(path);
            if (!full.StartsWith(Root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                throw new IOException("FILE_OUTSIDE_PROJECT: " + full);
            if (target && !full.StartsWith(Root.TrimEnd('\\') + "\\local\\",
                StringComparison.OrdinalIgnoreCase))
                throw new IOException("TARGET_OUTSIDE_LOCAL: " + full);
            if (deleteAccess && !target) throw new IOException("INVALID_LEASE_MODE");
            FileLease existing;
            if (files.TryGetValue(full, out existing))
            {
                if (target || deleteAccess) throw new IOException("DUPLICATE_TARGET: " + full);
                return existing;
            }
            PinDirectory(System.IO.Path.GetDirectoryName(full));
            var file = new FileLease(full, target, deleteAccess);
            files.Add(full, file);
            return file;
        }

        public Identity[] DirectoryIdentities()
        {
            var result = new List<Identity>();
            foreach (string path in directoryOrder)
                result.Add(Native.Inspect(directories[path], path, true));
            return result.ToArray();
        }

        public void Dispose()
        {
            foreach (var file in files.Values) file.Dispose();
            files.Clear();
            for (int i = directoryOrder.Count - 1; i >= 0; i--)
                directories[directoryOrder[i]].Dispose();
            directories.Clear();
            directoryOrder.Clear();
        }
    }

    public sealed class Journal : IDisposable
    {
        private readonly FileStream stream;
        public Journal(string path)
        {
            stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read,
                4096, FileOptions.WriteThrough);
        }
        public void Append(string json)
        {
            byte[] data = new UTF8Encoding(false).GetBytes(json + "\n");
            stream.Write(data, 0, data.Length);
            stream.Flush(true);
        }
        public void Dispose() { stream.Dispose(); }
    }
}
