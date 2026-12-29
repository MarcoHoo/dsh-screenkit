using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DshScreenKit
{
    // Only new automatic captures carry a receipt. It binds the encoded PNG
    // to this directory, its capture name and the actual Windows file object.
    // Older files remain readable. Never infer ownership from a glob or age.
    internal static class PinHistoryCleanup
    {
        internal const string Prefix = "DSH_PinHistory_";
        internal const string DateFormat = "yyyy-MM-dd_HH-mm-ss-fff";

        public static bool IsHistory(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (!Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                !name.StartsWith(Prefix, StringComparison.Ordinal) || name.Length < Prefix.Length + DateFormat.Length) return false;
            DateTime captured;
            if (!DateTime.TryParseExact(name.Substring(Prefix.Length, DateFormat.Length), DateFormat,
                CultureInfo.InvariantCulture, DateTimeStyles.None, out captured)) return false;
            int end = Prefix.Length + DateFormat.Length;
            if (name.Length == end) return true;
            if (name[end] != '_' || name.Length == end + 1) return false;
            string suffix = name.Substring(end + 1);
            int collision;
            return (int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out collision) && collision > 0)
                || IsReceipt(suffix) || (suffix.Length == 33 && suffix[0] == 'u' && IsReceipt(suffix.Substring(1)));
        }

        private static bool IsReceipt(string value)
        {
            if (value.Length != 32) return false;
            foreach (char c in value) if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        public static string FileName(string tempPath, string stem)
        {
            try
            {
                using (var file = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    FileIdentity info;
                    if (Identify(file.SafeFileHandle, out info))
                        return stem + "_" + Receipt(file, info, Path.GetDirectoryName(tempPath), stem) + ".png";
                }
            }
            catch (Exception ex) { Log.Warn("pin retention unavailable: " + ex.GetType().Name); }
            // A share without a stable ID can still store and recall captures.
            return stem + "_u" + Guid.NewGuid().ToString("N") + ".png";
        }

        private static string Receipt(FileStream file, FileIdentity info, string directory, string stem)
        {
            string identity = string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2:x8}|{3:x8}{4:x8}|{5:x16}|{6:x16}|{7}",
                directory.ToUpperInvariant(), stem, info.Volume, info.IndexHigh, info.IndexLow, info.Created, info.Written, file.Length);
            using (var sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(identity + "|" + Convert.ToBase64String(sha.ComputeHash(file)));
                return BitConverter.ToString(sha.ComputeHash(bytes), 0, 16).Replace("-", "").ToLowerInvariant();
            }
        }

        private static string StoredReceipt(string name)
        {
            int end = Prefix.Length + DateFormat.Length;
            if (name.Length != end + 33 || name[end] != '_') return null;
            string suffix = name.Substring(end + 1);
            return IsReceipt(suffix) ? suffix : null;
        }

        // Older PNGs lack a receipt in their name. Bind an explicit user
        // delete to the exact file read for the pin, without making that
        // file eligible for automatic cleanup.
        internal static string PinReceipt(string path, FileStream source = null)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            string stored = StoredReceipt(name);
            if (stored != null || source == null) return stored;
            try
            {
                FileIdentity info;
                if (Identify(source.SafeFileHandle, out info))
                    return Receipt(source, info, Path.GetDirectoryName(path), name);
            }
            catch (Exception ex) { Log.Warn("pin receipt unavailable: " + ex.GetType().Name); }
            finally { source.Position = 0; }
            return null;
        }

        internal static bool MatchesPin(PinHistoryTicket ticket)
        {
            string path = ticket.Path;
            if (ticket.Receipt == null || !IsHistory(path)) return false;
            string name = Path.GetFileNameWithoutExtension(path);
            string stem = StoredReceipt(name) == null ? name : name.Substring(0, Prefix.Length + DateFormat.Length);
            // Deny writes and renames throughout the hash check. Release
            // the handle before the Shell moves the verified file.
            using (var handle = OpenFile(path, ReadAndDelete, 1, IntPtr.Zero, 3, OpenReparsePoint, IntPtr.Zero))
            {
                FileIdentity info;
                if (handle.IsInvalid || !Identify(handle, out info)) return false;
                using (var file = new FileStream(handle, FileAccess.Read))
                    return Receipt(file, info, Path.GetDirectoryName(path), stem) == ticket.Receipt;
            }
        }

        public static bool TryRemove(string directory, string path, DateTime cutoffUtc)
        {
            try
            {
                if (!IsHistory(path) || !string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)),
                    directory, StringComparison.OrdinalIgnoreCase)) return false;
                string name = Path.GetFileNameWithoutExtension(path);
                int end = Prefix.Length + DateFormat.Length;
                string expected = StoredReceipt(name);
                if (expected == null) return false;
                if (File.GetLastWriteTimeUtc(path) >= cutoffUtc) return false;
                // Deny writes and renames during the check. Delete by the same
                // handle so that a replacement file can never be the target.
                using (var handle = OpenFile(path, ReadAndDelete, 1, IntPtr.Zero, 3, OpenReparsePoint, IntPtr.Zero))
                {
                    FileIdentity info;
                    if (handle.IsInvalid || !Identify(handle, out info) || DateTime.FromFileTimeUtc(info.Written) >= cutoffUtc) return false;
                    using (var file = new FileStream(handle, FileAccess.Read))
                    {
                        string actual = Receipt(file, info, directory, name.Substring(0, end));
                        if (!string.Equals(expected, actual, StringComparison.Ordinal)) return false;
                        byte remove = 1;
                        return SetFileInformationByHandle(handle, FileDispositionInfo, ref remove, 1);
                    }
                }
            }
            catch (Exception ex) { Log.Warn("pin retention skipped: " + ex.GetType().Name); return false; }
        }

        private static bool Identify(SafeFileHandle handle, out FileIdentity info)
        {
            return GetFileInformationByHandle(handle, out info) && info.Links == 1 &&
                (info.IndexLow != 0 || info.IndexHigh != 0) &&
                (info.Attributes & (FileAttributes.Directory | FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) == 0;
        }

        private const uint ReadAndDelete = 0x80010000, OpenReparsePoint = 0x00200000;
        private const int FileDispositionInfo = 4;

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct FileIdentity
        {
            public FileAttributes Attributes;
            public long Created, Accessed, Written;
            public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern SafeFileHandle OpenFile(string file, uint access, uint share, IntPtr security,
            uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll")]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileIdentity identity);

        [DllImport("kernel32.dll")]
        private static extern bool SetFileInformationByHandle(SafeFileHandle file, int infoClass, ref byte value, uint length);
    }
}
