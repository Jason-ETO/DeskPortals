using System.IO;
using System.Runtime.InteropServices;

namespace DeskPortals.Util
{
    /// <summary>
    /// File operations through the shell's IFileOperation, so they look and behave as in Explorer (progress,
    /// conflict dialog, Recycle Bin). Each call returns what it created, which the frame's own undo needs:
    /// Explorer's undo history is inside Explorer and not reachable from here (decision 2026-11-19).
    /// Call on an STA thread (the UI thread).
    /// </summary>
    internal static class FileOps
    {
        /// <summary>
        /// Copies or moves each item into its destination folder, with a new name when given. Returns
        /// (source, created) for each item that arrived. A move into the folder the item is already in is skipped.
        /// </summary>
        public static List<(string Source, string Created)> Transfer(IntPtr owner, IEnumerable<(string Source, string DestFolder, string? NewName)> items, bool move)
        {
            var list = items.Where(i => !(move && i.NewName == null && SameFolder(Path.GetDirectoryName(i.Source), i.DestFolder))).ToList();
            var sink = new Sink();
            if (list.Count == 0) return sink.Done;
            // A copy into the item's own folder gets "- Copy" names, as in Explorer.
            uint flags = FOF_ALLOWUNDO | FOF_NOCONFIRMMKDIR;
            if (!move && list.Any(i => SameFolder(Path.GetDirectoryName(i.Source), i.DestFolder))) flags |= FOF_RENAMEONCOLLISION;
            Run(owner, flags, sink, op =>
            {
                foreach (var (source, destFolder, newName) in list)
                {
                    var item = Item(source);
                    var dest = Item(destFolder);
                    if (move) op.MoveItem(item, dest, newName, null);
                    else op.CopyItem(item, dest, newName, null);
                }
            });
            return sink.Done;
        }

        /// <summary>Creates a new folder (name, or "name (2)" and so on if taken). Returns its path, or null.</summary>
        public static string? NewFolder(IntPtr owner, string parent, string name)
        {
            var sink = new Sink();
            Run(owner, FOF_ALLOWUNDO | FOF_RENAMEONCOLLISION, sink,
                op => op.NewItem(Item(parent), FileAttributes.Directory, name, null, null));
            return sink.Done.Count > 0 ? sink.Done[0].Created : null;
        }

        /// <summary>Moves the items to the Recycle Bin without asking (used to undo a copy or a new folder).</summary>
        public static void Recycle(IntPtr owner, IEnumerable<string> paths)
        {
            var list = paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
            if (list.Count == 0) return;
            Run(owner, FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOFX_RECYCLEONDELETE, new Sink(), op =>
            {
                foreach (var p in list) op.DeleteItem(Item(p), null);
            });
        }

        private static bool SameFolder(string? a, string? b) =>
            string.Equals(a?.TrimEnd('\\'), b?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        private static void Run(IntPtr owner, uint flags, Sink sink, Action<IFileOperation> queue)
        {
            var op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_FileOperation)!)!;
            try
            {
                op.SetOwnerWindow(owner);
                op.SetOperationFlags(flags);
                uint cookie = op.Advise(sink);
                try
                {
                    queue(op);
                    op.PerformOperations();
                }
                catch (COMException ex) when ((uint)ex.HResult == 0x800704C7) // ERROR_CANCELLED: the user cancelled
                {
                }
                finally
                {
                    op.Unadvise(cookie);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(op);
            }
        }

        private static IShellItem Item(string path)
        {
            var iid = typeof(IShellItem).GUID;
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out IShellItem item);
            return item;
        }

        private static string? PathOf(IShellItem? item)
        {
            if (item == null) return null;
            try
            {
                item.GetDisplayName(SIGDN_FILESYSPATH, out string path);
                return path;
            }
            catch (COMException)
            {
                return null;
            }
        }

        /// <summary>Collects the items each operation created; a skipped or failed item has none.</summary>
        [ComVisible(true)]
        private sealed class Sink : IFileOperationProgressSink
        {
            public readonly List<(string Source, string Created)> Done = new();

            private void Add(IShellItem? source, int hr, IShellItem? created)
            {
                if (hr < 0 || created == null) return;
                string? to = PathOf(created);
                if (to != null) Done.Add((PathOf(source) ?? "", to));
            }

            public void StartOperations() { }
            public void FinishOperations(int hrResult) { }
            public void PreRenameItem(uint dwFlags, IShellItem psiItem, string pszNewName) { }
            public void PostRenameItem(uint dwFlags, IShellItem psiItem, string pszNewName, int hrRename, IShellItem psiNewlyCreated) { }
            public void PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string pszNewName) { }
            public void PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string pszNewName, int hrMove, IShellItem psiNewlyCreated) => Add(psiItem, hrMove, psiNewlyCreated);
            public void PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string pszNewName) { }
            public void PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string pszNewName, int hrCopy, IShellItem psiNewlyCreated) => Add(psiItem, hrCopy, psiNewlyCreated);
            public void PreDeleteItem(uint dwFlags, IShellItem psiItem) { }
            public void PostDeleteItem(uint dwFlags, IShellItem psiItem, int hrDelete, IShellItem psiNewlyCreated) { }
            public void PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, string pszNewName) { }
            public void PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, string pszNewName, string pszTemplateName, uint dwFileAttributes, int hrNew, IShellItem psiNewItem) => Add(null, hrNew, psiNewItem);
            public void UpdateProgress(uint iWorkTotal, uint iWorkSoFar) { }
            public void ResetTimer() { }
            public void PauseTimer() { }
            public void ResumeTimer() { }
        }

        private const uint FOF_RENAMEONCOLLISION = 0x0008;
        private const uint FOF_NOCONFIRMATION = 0x0010;
        private const uint FOF_ALLOWUNDO = 0x0040;
        private const uint FOF_NOCONFIRMMKDIR = 0x0200;
        private const uint FOFX_RECYCLEONDELETE = 0x00080000;
        private const uint SIGDN_FILESYSPATH = 0x80058000;
        private static readonly Guid CLSID_FileOperation = new("3ad05575-8857-4850-9277-11b85bdb8e09");

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, out IShellItem ppv);

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }

        [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperation
        {
            uint Advise(IFileOperationProgressSink pfops);
            void Unadvise(uint dwCookie);
            void SetOperationFlags(uint dwOperationFlags);
            void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string pszMessage);
            void SetProgressDialog([MarshalAs(UnmanagedType.IUnknown)] object popd);
            void SetProperties([MarshalAs(UnmanagedType.IUnknown)] object pproparray);
            void SetOwnerWindow(IntPtr hwndOwner);
            void ApplyPropertiesToItem(IShellItem psiItem);
            void ApplyPropertiesToItems([MarshalAs(UnmanagedType.IUnknown)] object punkItems);
            void RenameItem(IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, IFileOperationProgressSink? pfopsItem);
            void RenameItems([MarshalAs(UnmanagedType.IUnknown)] object pUnkItems, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);
            void MoveItem(IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszNewName, IFileOperationProgressSink? pfopsItem);
            void MoveItems([MarshalAs(UnmanagedType.IUnknown)] object punkItems, IShellItem psiDestinationFolder);
            void CopyItem(IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string? pszCopyName, IFileOperationProgressSink? pfopsItem);
            void CopyItems([MarshalAs(UnmanagedType.IUnknown)] object punkItems, IShellItem psiDestinationFolder);
            void DeleteItem(IShellItem psiItem, IFileOperationProgressSink? pfopsItem);
            void DeleteItems([MarshalAs(UnmanagedType.IUnknown)] object punkItems);
            void NewItem(IShellItem psiDestinationFolder, FileAttributes dwFileAttributes, [MarshalAs(UnmanagedType.LPWStr)] string pszName, [MarshalAs(UnmanagedType.LPWStr)] string? pszTemplateName, IFileOperationProgressSink? pfopsItem);
            void PerformOperations();
            [return: MarshalAs(UnmanagedType.Bool)]
            bool GetAnyOperationsAborted();
        }

        [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperationProgressSink
        {
            void StartOperations();
            void FinishOperations(int hrResult);
            void PreRenameItem(uint dwFlags, IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);
            void PostRenameItem(uint dwFlags, IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, int hrRename, IShellItem psiNewlyCreated);
            void PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);
            void PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, int hrMove, IShellItem psiNewlyCreated);
            void PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);
            void PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, int hrCopy, IShellItem psiNewlyCreated);
            void PreDeleteItem(uint dwFlags, IShellItem psiItem);
            void PostDeleteItem(uint dwFlags, IShellItem psiItem, int hrDelete, IShellItem psiNewlyCreated);
            void PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);
            void PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, [MarshalAs(UnmanagedType.LPWStr)] string pszTemplateName, uint dwFileAttributes, int hrNew, IShellItem psiNewItem);
            void UpdateProgress(uint iWorkTotal, uint iWorkSoFar);
            void ResetTimer();
            void PauseTimer();
            void ResumeTimer();
        }
    }
}
