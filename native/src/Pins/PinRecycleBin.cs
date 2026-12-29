using System;
using System.Runtime.InteropServices;

namespace DshScreenKit
{
    // Request a recycle operation directly. Never ask the shell to delete a
    // file with recycling as an optional side effect (e.g. on a network drive).
    internal static class PinRecycleBin
    {
        internal static bool Move(string path)
        {
            Guid shellItem = typeof(IShellItem).GUID;
            Guid transferSource = typeof(ITransferSource).GUID;
            Guid transferHandler = new Guid("D5E346A1-F753-4932-B403-4574800E2498"); // BHID_Transfer
            Guid recycleBin = new Guid("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC"); // FOLDERID_RecycleBinFolder
            IShellItem item = null, folder = null, bin = null, recycled = null;
            ITransferSource transfer = null;
            try
            {
                SHCreateItemFromParsingName(path, IntPtr.Zero, ref shellItem, out item);
                item.GetParent(out folder);
                SHGetKnownFolderItem(ref recycleBin, 0, IntPtr.Zero, ref shellItem, out bin);
                folder.BindToHandler(IntPtr.Zero, ref transferHandler, ref transferSource, out transfer);
                const uint RecycleIfPossible = 0x80;
                transfer.RecycleItem(item, bin, RecycleIfPossible, out recycled);
                // The shell can return a non-error status for a skipped item.
                return recycled != null;
            }
            finally
            {
                if (recycled != null) Marshal.ReleaseComObject(recycled);
                if (transfer != null) Marshal.ReleaseComObject(transfer);
                if (bin != null) Marshal.ReleaseComObject(bin);
                if (folder != null) Marshal.ReleaseComObject(folder);
                if (item != null) Marshal.ReleaseComObject(item);
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IShellItem item);

        [DllImport("shell32.dll", PreserveSig = false)]
        private static extern void SHGetKnownFolderItem(ref Guid folder, uint flags, IntPtr token, ref Guid iid, out IShellItem item);

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out ITransferSource transfer);
            void GetParent(out IShellItem folder);
        }

        [ComImport, Guid("00ADB003-BDE9-45C6-8E29-D09F9353E108"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITransferSource
        {
            // Unused slots preceding RecycleItem in the Windows SDK vtable.
            void Advise();
            void Unadvise();
            void SetProperties();
            void OpenItem();
            void MoveItem();
            void RecycleItem(IShellItem source, IShellItem parent, uint flags, out IShellItem destination);
        }
    }
}
