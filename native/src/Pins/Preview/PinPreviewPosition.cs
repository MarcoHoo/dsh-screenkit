using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DshScreenKit
{
    internal sealed class PinPreviewPosition
    {
        internal readonly List<PinPreviewItem> Items;
        internal readonly int Index;

        private PinPreviewPosition(List<PinPreviewItem> items, int index)
        {
            Items = items;
            Index = index;
        }

        // A single opaque identifier survives a helper restart. Never use
        // anything from the position file as a path to open.
        private static byte[] Id(SHA256 hash, string path)
        {
            return hash.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant()));
        }

        internal static async Task<PinPreviewPosition> Load(PinHistoryStore history, string previous,
            string file, CancellationToken stop)
        {
            var items = await history.Browse(stop).ConfigureAwait(false);
            if (previous != null || file == null || items.Count == 0)
                return new PinPreviewPosition(items, PinPreviewItem.ResumeIndex(items, previous));

            try
            {
                var info = new FileInfo(file);
                if (info.Exists && info.Length == 32)
                {
                    var saved = File.ReadAllBytes(file);
                    using (var hash = SHA256.Create())
                    {
                        for (int i = 0; i < items.Count; i++)
                        {
                            stop.ThrowIfCancellationRequested();
                            if (saved.SequenceEqual(Id(hash, items[i].Path))) return new PinPreviewPosition(items, i);
                        }
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Log.Warn("preview position read: " + ex.GetType().Name); }
            return new PinPreviewPosition(items, 0);
        }

        // Serialized with screenshot writes and flushed on normal shutdown.
        internal static bool Save(string file, string path)
        {
            string temp = null;
            try
            {
                if (path == null) { File.Delete(file); return true; }
                temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var hash = SHA256.Create()) File.WriteAllBytes(temp, Id(hash, path));
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
                return true;
            }
            catch (Exception ex)
            {
                if (temp != null) try { File.Delete(temp); } catch { }
                Log.Warn("preview position write: " + ex.GetType().Name);
                return false;
            }
        }
    }
}
