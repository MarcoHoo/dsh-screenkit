using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal sealed class PinPreviewLoader
    {
        private sealed class Thumbnail
        {
            internal Size Size;
            internal ImageBrush Image;
        }

        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private readonly PinPreviewLayout _layout;
        private readonly CancellationToken _stop;
        private readonly Action<PinPreviewItem, bool> _loaded;
        private readonly Dictionary<PinPreviewItem, Thumbnail> _images = new Dictionary<PinPreviewItem, Thumbnail>();
        private readonly List<PinPreviewItem> _wanted = new List<PinPreviewItem>();
        private readonly List<PinPreviewItem> _evict = new List<PinPreviewItem>();
        private bool _busy;

        internal PinPreviewLoader(PinPreviewLayout layout, CancellationToken stop, Action<PinPreviewItem, bool> loaded)
        {
            _layout = layout;
            _stop = stop;
            _loaded = loaded;
        }

        internal Size SizeOf(PinPreviewItem item)
        {
            Thumbnail thumbnail;
            return _images.TryGetValue(item, out thumbnail) ? thumbnail.Size :
                _layout.Fit(1600, 900);
        }

        internal ImageBrush ImageOf(PinPreviewItem item)
        {
            Thumbnail thumbnail;
            return _images.TryGetValue(item, out thumbnail) ? thumbnail.Image : null;
        }

        // Replace the pending page instead of accumulating one work item per
        // wheel event. Decode the focal image and the destination before hints.
        internal void Request(List<PinPreviewItem> items, int center, int destination)
        {
            _wanted.Clear();
            _wanted.Add(items[center]);
            if (destination != center) _wanted.Add(items[destination]);
            for (int i = 1; i <= 4; i++)
            {
                if (center + i < items.Count && center + i != destination) _wanted.Add(items[center + i]);
                if (center >= i && center - i != destination) _wanted.Add(items[center - i]);
            }
            foreach (var item in _images.Keys)
                if (!_wanted.Contains(item)) _evict.Add(item);
            foreach (var item in _evict) _images.Remove(item);
            _evict.Clear();
            Pump();
        }

        private void Pump()
        {
            if (_busy || _stop.IsCancellationRequested) return;
            var item = _wanted.Find(candidate => !_images.ContainsKey(candidate));
            if (item == null) return;
            _busy = true;
            ImageFileQueue.Observe(_dispatcher, Task.Run(() => Decode(item), _stop),
                image => Complete(item, image), error => Complete(item, null));
        }

        private void Complete(PinPreviewItem item, Thumbnail image)
        {
            _busy = false;
            if (_stop.IsCancellationRequested) return;
            if (_wanted.Contains(item))
            {
                if (image != null) _images[item] = image;
                else _wanted.Remove(item);
                _loaded(item, image != null);
            }
            Pump();
        }

        private Thumbnail Decode(PinPreviewItem item)
        {
            if (!item.Unchanged()) return null;
            using (var input = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                // Read dimensions without caching the full frame. Ask WIC for
                // preview pixels only; the final pin opens the original PNG.
                var frame = new PngBitmapDecoder(input, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                if (frame.PixelWidth <= 0 || frame.PixelHeight <= 0) return null;
                Size size = _layout.Fit(frame.PixelWidth, frame.PixelHeight);
                _stop.ThrowIfCancellationRequested();
                input.Position = 0;
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = input;
                double scale = Math.Min(1, 1024 / Math.Max(size.Width, size.Height));
                image.DecodePixelWidth = Math.Max(1, (int)Math.Round(size.Width * scale));
                image.DecodePixelHeight = Math.Max(1, (int)Math.Round(size.Height * scale));
                image.EndInit();
                image.Freeze();
                // One frozen brush per cached image. The rounded frame can
                // resize every tick without a new bitmap or clipping mask.
                var brush = new ImageBrush(image) { Stretch = Stretch.Fill };
                brush.Freeze();
                return new Thumbnail { Image = brush, Size = size };
            }
        }

        internal void StopPrefetch() { _wanted.Clear(); }

        internal void Clear()
        {
            StopPrefetch();
            _images.Clear();
        }
    }
}
