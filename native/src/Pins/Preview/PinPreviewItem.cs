using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;

namespace DshScreenKit
{
    // A preview session owns an ordered index, not full-resolution images.
    // The capture name survives changes of rank, window id and zoom level.
    internal sealed class PinPreviewItem
    {
        public readonly string Path;
        internal PinHistoryTicket Ticket;
        private readonly long _length, _written;
        private string _timeLabel;

        private PinPreviewItem(FileInfo file)
        {
            Path = file.FullName;
            _length = file.Length;
            _written = file.LastWriteTimeUtc.Ticks;
        }

        public bool Unchanged()
        {
            var file = new FileInfo(Path);
            return file.Exists && (file.Attributes & FileAttributes.ReparsePoint) == 0 &&
                file.Length == _length && file.LastWriteTimeUtc.Ticks == _written;
        }

        // Only format visible selections. A copied PNG's filesystem timestamp
        // can be different from the capture time recorded in its history name.
        internal string TimeLabel
        {
            get
            {
                if (_timeLabel != null) return _timeLabel;
                string stamp = System.IO.Path.GetFileName(Path).Substring(
                    PinHistoryCleanup.Prefix.Length, PinHistoryCleanup.DateFormat.Length);
                DateTime captured = DateTime.ParseExact(stamp, PinHistoryCleanup.DateFormat, CultureInfo.InvariantCulture);
                DateTime today = DateTime.Today;
                string format = captured.Date == today ? "HH:mm:ss" :
                    captured.Year == today.Year ? "MM-dd HH:mm" : "yyyy-MM-dd HH:mm";
                return _timeLabel = captured.ToString(format, CultureInfo.InvariantCulture);
            }
        }

        public static List<PinPreviewItem> ReadDirectory(string directory, CancellationToken stop)
        {
            var result = new List<PinPreviewItem>();
            var folder = new DirectoryInfo(directory);
            if (!folder.Exists) return result;
            foreach (var file in folder.EnumerateFiles(PinHistoryCleanup.Prefix + "*.png"))
            {
                stop.ThrowIfCancellationRequested();
                if (!PinHistoryCleanup.IsHistory(file.Name)) continue;
                try
                {
                    if ((file.Attributes & FileAttributes.ReparsePoint) == 0 && file.Length > 0)
                        result.Add(new PinPreviewItem(file));
                }
                catch (IOException) { } // Removed while walking the directory.
                catch (UnauthorizedAccessException) { }
            }
            result.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(b.Path, a.Path));
            return result;
        }

        public static int ResumeIndex(List<PinPreviewItem> items, string previous)
        {
            int index = previous == null ? -1 : items.FindIndex(item =>
                string.Equals(previous, item.Path, StringComparison.OrdinalIgnoreCase));
            return Math.Max(0, index);
        }
    }
}
