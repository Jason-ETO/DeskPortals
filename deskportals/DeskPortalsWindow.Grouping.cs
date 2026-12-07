using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using DeskPortals.Core;
using DeskPortals.Core.Files;
using DeskPortals.Properties;
using DeskPortals.Util;
using Panel = System.Windows.Controls.Panel;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;

namespace DeskPortals
{
    // Explorer's Group by (decision 2026-12-07).
    public partial class DeskPortalsWindow
    {
        private bool Grouped => Instance.GroupBy != (int)GroupKey.None;
        private bool GroupedBySize => Instance.GroupBy == (int)GroupKey.Size;

        private void AddGroupMenu(NativeMenu parent)
        {
            var menu = parent.AddSubmenu("Group by");
            void Key(string text, GroupKey key) => menu.AddRadio(text, Instance.GroupBy == (int)key, () =>
            {
                if (Instance.GroupBy == (int)key) return;
                // Explorer starts a date grouping newest first, the others A to Z or smallest first.
                SetGrouping(key, descending: key is GroupKey.DateModified or GroupKey.DateCreated);
            });
            Key("(None)", GroupKey.None);
            Key(Lang.TitleBarContextMenu_Sortby_Name, GroupKey.Name);
            Key(Lang.TitleBarContextMenu_Sortby_DateModified, GroupKey.DateModified);
            Key(Lang.TitleBarContextMenu_Sortby_DateCreated, GroupKey.DateCreated);
            Key(Lang.TitleBarContextMenu_Sortby_FileType, GroupKey.Type);
            Key(Lang.TitleBarContextMenu_Sortby_FileSize, GroupKey.Size);
            if (!Grouped) return;
            menu.AddSeparator();
            menu.AddRadio(Lang.TitleBarContextMenu_Sortby_Ascending, !Instance.GroupDescending,
                () => SetGrouping((GroupKey)Instance.GroupBy, descending: false));
            menu.AddRadio(Lang.TitleBarContextMenu_Sortby_Descending, Instance.GroupDescending,
                () => SetGrouping((GroupKey)Instance.GroupBy, descending: true));
        }

        private void SetGrouping(GroupKey key, bool descending)
        {
            Instance.GroupBy = (int)key;
            Instance.GroupDescending = descending;
            _collectionView.GroupDescriptions.Clear();
            FileWrapPanel.GroupStyle.Clear();
            FileListView.GroupStyle.Clear();
            SortItems();
            SetGroupDescription();
            ApplyView();
        }

        private void SetGroupDescription()
        {
            if (!Grouped) return;
            var style = (GroupStyle)FindResource("FileGroupStyle");
            FileWrapPanel.GroupStyle.Add(style);
            FileListView.GroupStyle.Add(style);
            _collectionView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FileItem.GroupName)));
        }

        /// <summary>Names each item's group and orders the groups; inside a group the Sort by order stays.</summary>
        private List<FileItem> InGroupOrder(IEnumerable<FileItem> items)
        {
            var list = items.ToList();
            if (!Grouped) return list;
            var now = DateTime.Now;
            foreach (var item in list)
            {
                var group = GroupOf(item, now);
                item.GroupName = group.Name;
                item.GroupRank = group.Rank;
            }
            var ordered = Instance.GroupDescending
                ? list.OrderByDescending(i => i.GroupRank).ThenByDescending(i => i.GroupName, StringComparer.CurrentCultureIgnoreCase)
                : list.OrderBy(i => i.GroupRank).ThenBy(i => i.GroupName, StringComparer.CurrentCultureIgnoreCase);
            return ordered.ToList();
        }

        private FileGroup GroupOf(FileItem item, DateTime now)
        {
            var firstDay = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
            return (GroupKey)Instance.GroupBy switch
            {
                GroupKey.DateModified => FileGroups.ByDate(item.DateModified, now, firstDay),
                GroupKey.DateCreated => FileGroups.ByDate(item.DateCreated, now, firstDay),
                GroupKey.Type => new FileGroup(0, TypeName(item)),
                // A folder's size is known only with Frame Settings' folder size check, once it is worked out.
                GroupKey.Size => FileGroups.BySize(!item.IsFolder ? item.ItemSize
                    : Instance.CheckFolderSize && _folderSizes.TryGetValue(item.FullPath!, out long size) ? size : null),
                _ => FileGroups.ByName(item.Name ?? ""),
            };
        }

        /// <summary>Shows the items in group order, rebuilding the list only when an item or its group changed.</summary>
        private void ReplaceGrouped(List<FileItem> items)
        {
            var before = FileItems.Select(i => (i, i.GroupName)).ToList();
            var after = InGroupOrder(items);
            if (before.SequenceEqual(after.Select(i => (i, i.GroupName)))) return;
            FileItems.Clear();
            foreach (var item in after) FileItems.Add(item);
            ReselectRows();
        }

        /// <summary>The Details view forgets its selected rows when the list is rebuilt.</summary>
        private void ReselectRows()
        {
            if (!Instance.ShowInGrid) SelectItems(SelectedFileItems());
        }

        // Type names as Explorer shows them ("Text Document"), one lookup per extension.
        private static readonly Dictionary<string, string> TypeNames = new(StringComparer.OrdinalIgnoreCase);

        private static string TypeName(FileItem item)
        {
            string key = item.IsFolder ? "\\" : item.FileType ?? "";
            if (TypeNames.TryGetValue(key, out var name)) return name;
            var info = new TypeInfo();
            const uint typeNameOnly = 0x400 | 0x10;   // SHGFI_TYPENAME | SHGFI_USEFILEATTRIBUTES
            SHGetTypeInfo("file" + (item.IsFolder ? "" : key), item.IsFolder ? 0x10u : 0x80u, ref info,
                (uint)Marshal.SizeOf<TypeInfo>(), typeNameOnly);
            name = string.IsNullOrEmpty(info.TypeName) ? key : info.TypeName;
            return TypeNames[key] = name;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TypeInfo
        {
            public IntPtr Icon;
            public int IconIndex;
            public uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
        }

        [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetTypeInfo(string path, uint attributes, ref TypeInfo info, uint size, uint flags);

        // ---- Collapsing and header clicks ----

        private string CollapseKey(object groupName) => $"{(GroupKey)Instance.GroupBy}:{groupName}";

        private bool IsCollapsed(FileItem item) => Grouped && Instance.IsGroupCollapsed(CollapseKey(item.GroupName));

        /// <summary>A rename (such as a new folder's) needs its item on screen.</summary>
        private void ExpandGroupOf(FileItem item)
        {
            if (!IsCollapsed(item)) return;
            Instance.SetGroupCollapsed(CollapseKey(item.GroupName), false);
            _collectionView.Refresh();
            ReselectRows();
            UpdateLayout();
        }

        // The header and the items are the two children of the group's panel (FileGroupContainer).
        private static void ShowCollapsed(FrameworkElement header, bool collapsed)
        {
            var panel = (Panel)VisualTreeHelper.GetParent(header);
            panel.Children[1].Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            ((ToggleButton)((DockPanel)((Border)header).Child).Children[0]).IsChecked = collapsed;
        }

        private void GroupHeader_Loaded(object sender, RoutedEventArgs e)
        {
            var header = (FrameworkElement)sender;
            if (header.DataContext is CollectionViewGroup group) ShowCollapsed(header, Instance.IsGroupCollapsed(CollapseKey(group.Name)));
        }

        private void ToggleGroup(FrameworkElement header)
        {
            if (header.DataContext is not CollectionViewGroup group) return;
            string key = CollapseKey(group.Name);
            bool collapsed = !Instance.IsGroupCollapsed(key);
            Instance.SetGroupCollapsed(key, collapsed);
            ShowCollapsed(header, collapsed);
        }

        private void GroupArrow_Click(object sender, RoutedEventArgs e)
        {
            ToggleGroup((FrameworkElement)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent((DependencyObject)sender)));
        }

        // As in Explorer: a click selects the group's items (Ctrl adds them), a double-click collapses it.
        private void GroupHeader_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            var header = (FrameworkElement)sender;
            if (header.DataContext is not CollectionViewGroup group) return;
            if (e.ClickCount == 2)
            {
                ToggleGroup(header);
                return;
            }
            var items = group.Items.Cast<FileItem>().ToList();
            if (items.Count == 0) return;
            _anchorItem = _focusItem = items[0];
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) items = SelectedFileItems().Union(items).ToList();
            SelectItems(items);
        }

        /// <summary>The index of the item nearest below or above, or the current one when there is no such row.</summary>
        private int NextRow(List<FileItem> items, int current, bool down)
        {
            if (ContainerOf(items[current]) is not FrameworkElement from) return current;
            var start = from.TranslatePoint(new System.Windows.Point(), FileWrapPanel);
            var rows = items.Select((item, index) => (index, container: ContainerOf(item)))
                .Where(x => x.container != null)
                .Select(x => (x.index, at: x.container!.TranslatePoint(new System.Windows.Point(), FileWrapPanel)))
                .Where(x => down ? x.at.Y > start.Y + 1 : x.at.Y < start.Y - 1)
                .OrderBy(x => Math.Abs(x.at.Y - start.Y))
                .ThenBy(x => Math.Abs(x.at.X - start.X))
                .ToList();
            return rows.Count > 0 ? rows[0].index : current;
        }
    }
}
