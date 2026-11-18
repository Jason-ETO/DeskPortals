using DeskPortals.Core;
using DeskPortals.Properties;
using DeskPortals.Shaders;
using DeskPortals.Util;
using Microsoft.Win32;
using Microsoft.WindowsAPICodePack.Shell;
using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using WindowsDesktop;
using Wpf.Ui.Controls;
using static DeskPortals.Util.Interop;
using Application = System.Windows.Application;
using Binding = System.Windows.Data.Binding;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using DataFormats = System.Windows.DataFormats;
using DataObject = System.Windows.DataObject;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using File = System.IO.File;
using ListView = Wpf.Ui.Controls.ListView;
using ListViewItem = System.Windows.Controls.ListViewItem;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Path = System.IO.Path;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;
using TextBlock = Wpf.Ui.Controls.TextBlock;
using TextBox = System.Windows.Controls.TextBox;
namespace DeskPortals
{
    public partial class DeskPortalsWindow : System.Windows.Window
    {
        private readonly List<Particle> particles = new List<Particle>();
        private readonly List<Ellipse> visuals = new List<Ellipse>();

        private GrayscaleEffect _grayscaleEffect;
        ShellContextMenu scm = new ShellContextMenu();
        public Instance Instance { get; set; }
        public string _currentFolderPath;
        private FileSystemWatcher _fileWatcher = new FileSystemWatcher();
        private FileSystemWatcher _parentWatcher = new FileSystemWatcher();
        public ObservableCollection<FileItem> FileItems { get; set; }

        public bool VirtualDesktopSupported;
        IntPtr hwnd;
        IntPtr shellView = IntPtr.Zero;

        private bool _dragdropIntoFolder;
        public int _itemPerRow;
        public int ItemPerRow
        {
            get => _itemPerRow;
            set
            {
                if (_itemPerRow != value)
                {
                    _itemPerRow = value;
                }
            }
        }
        bool _dragMovingWinddow = false;


        private List<FileItem> _selectedItems = new List<FileItem>();
        // Keyboard selection like Explorer's: the anchor of a Shift range and the item the arrows move from.
        private FileItem? _anchorItem;
        private FileItem? _focusItem;
        // The frame's own undo (decision 2026-11-19): each entry reverses one rename, new folder or paste.
        private readonly Stack<Action> _undo = new();
        private FileItem _draggedItem;
        private FileItem _itemUnderCursor;
        private FileItem _itemCurrentlyRenaming;
        string _dropIntoFolderPath;
        FrameworkElement _lastBorder;
        private bool _isRenaming = true;
        private bool _isTopmost = false;
        private bool _isRenamingFromContextMenu = false;
        private bool _canChangeItemPosition = false;
        private bool _bringForwardForMove = false;
        private bool _isDragging = false;
        private bool _mouseIsOver;
        private bool _contextMenuIsOpen = false;

        private bool _fixIsOnBottomInit = true;
        private bool _didFixIsOnBottom = false;
        private bool _isMinimized = false;
        private bool _isIngrid = true;
        private bool _grabbedOnLeft;
        private int _snapDistance = 8;
        private int _gridSnapDistance = 10;
        private int _currentVD;
        int _oriPosX, _oriPosY;
        private bool _isBlack = true;
        private bool _checkForChages = false;
        private bool _canAutoClose = true;
        private bool _isLocked = false;
        private bool _isOnTop = false;
        private bool _isOnBottom = false;
        private bool _isLeftButtonDown = false;
        bool _canAnimate = true;
        private double _originalHeight;
        public int neighborFrameCount = 0;
        public int _previousItemPerRow = 0;
        private double _previousHeight = -1;
        public bool isMouseDown = false;
        private ICollectionView _collectionView;
        private CancellationTokenSource _cts = new CancellationTokenSource();
        private CancellationTokenSource loadFilesCancellationToken = new CancellationTokenSource();
        private CancellationTokenSource _adjustPositionCts;
        public DeskPortalsWindow WonRight = null;
        public DeskPortalsWindow WonLeft = null;


        private string _fileCount;
        private int _folderCount = 0;
        private DateTime _lastUpdated;
        private string _folderSize;
        private double _itemWidth;
        private double _windowsScalingFactor;

        public enum SortBy
        {
            NameAsc = 1,
            NameDesc = 2,
            DateModifiedAsc = 3,
            DateModifiedDesc = 4,
            DateCreatedAsc = 5,
            DateCreatedDesc = 6,
            FileTypeAsc = 7,
            FileTypeDesc = 8,
            ItemSizeAsc = 9,
            ItemSizeDesc = 10,
        }

        public static ObservableCollection<FileItem> SortFileItems(ObservableCollection<FileItem> fileItems, int sortBy, int folderOrder)
        {
            IEnumerable<FileItem> items = fileItems;

            var sortOptions = new Dictionary<int, Func<IEnumerable<FileItem>, IOrderedEnumerable<FileItem>>>
            {
                { (int)SortBy.NameAsc, x => x.OrderBy(i => Regex.Replace(i.Name ?? "", @"\d+", m => m.Value.PadLeft(10, '0')), StringComparer.OrdinalIgnoreCase)},
                { (int)SortBy.NameDesc,x => x .OrderByDescending(i => Regex.Replace(i.Name ?? "", @"\d+", m => m.Value.PadLeft(10, '0')), StringComparer.OrdinalIgnoreCase)},
                { (int)SortBy.DateModifiedAsc, x => x.OrderBy(i => i.DateModified) },
                { (int)SortBy.DateModifiedDesc, x => x.OrderByDescending(i => i.DateModified) },
                { (int)SortBy.DateCreatedAsc, x => x.OrderBy(i => i.DateCreated) },
                { (int)SortBy.DateCreatedDesc, x => x.OrderByDescending(i => i.DateCreated) },
                { (int)SortBy.FileTypeAsc, x => x.OrderBy(i => i.FileType) },
                { (int)SortBy.FileTypeDesc, x => x.OrderByDescending(i => i.FileType) },
                { (int)SortBy.ItemSizeAsc, x => x.OrderBy(i => i.ItemSize) },
                { (int)SortBy.ItemSizeDesc, x => x.OrderByDescending(i => i.ItemSize) },
            };

            if (sortOptions.TryGetValue(sortBy, out var sorter))
                items = sorter(items);

            if (folderOrder == 1)
                items = items.OrderBy(i => !i.IsFolder);
            else if (folderOrder == 2)
                items = items.OrderBy(i => i.IsFolder);

            return new ObservableCollection<FileItem>(items);
        }



        public async Task<List<FileSystemInfo>> SortFileItemsToList(List<FileSystemInfo> fileItems, int sortBy, int folderOrder)
        {
            var fileItemSizes = new List<(FileSystemInfo item, long size)>();

            foreach (var item in fileItems)
            {
                long size = await GetItemSizeAsync(item);
                fileItemSizes.Add((item, size));
            }

            var sortOptions = new Dictionary<int, Func<List<(FileSystemInfo item, long size)>, IOrderedEnumerable<(FileSystemInfo item, long size)>>>
                {
                    { (int)SortBy.NameAsc, x => x.OrderBy(i => Regex.Replace(i.item.Name ?? "", @"\d+", m => m.Value.PadLeft(10, '0')), StringComparer.OrdinalIgnoreCase)},
                    { (int)SortBy.NameDesc,x => x .OrderByDescending(i => Regex.Replace(i.item.Name ?? "", @"\d+", m => m.Value.PadLeft(10, '0')), StringComparer.OrdinalIgnoreCase)},
                    { (int)SortBy.DateModifiedAsc, x => x.OrderBy(i => i.item.LastWriteTime) },
                    { (int)SortBy.DateModifiedDesc, x => x.OrderByDescending(i => i.item.LastWriteTime) },
                    { (int)SortBy.DateCreatedAsc, x => x.OrderBy(i => i.item.CreationTime) },
                    { (int)SortBy.DateCreatedDesc, x => x.OrderByDescending(i => i.item.CreationTime) },
                    { (int)SortBy.FileTypeAsc, x => x.OrderBy(i => i.item.Extension) },
                    { (int)SortBy.FileTypeDesc, x => x.OrderByDescending(i => i.item.Extension) },
                    { (int)SortBy.ItemSizeAsc, x => x.OrderBy(i => i.size) },
                    { (int)SortBy.ItemSizeDesc, x => x.OrderByDescending(i => i.size) },
                };

            var sortedItems = sortOptions.TryGetValue(sortBy, out var sorter)
                ? sorter(fileItemSizes).ToList()
                : fileItemSizes.ToList();

            if (folderOrder == 1)
                sortedItems = sortedItems.OrderBy(i => i.item is FileInfo).ToList();
            else if (folderOrder == 2)
                sortedItems = sortedItems.OrderBy(i => i.item is DirectoryInfo).ToList();

            var sortedFileInfos = sortedItems.Select(x => x.item).ToList();

            return sortedFileInfos;
        }
        public void SortCustomOrder(List<FileSystemInfo> items, List<Tuple<string, string>> customOrderedItems)
        {
            if (items == null || items.Count == 0 || customOrderedItems == null || customOrderedItems.Count == 0)
            {
                return;
            }
            foreach (var t in customOrderedItems)
            {
                string fileId = t.Item1;
                if (!int.TryParse(t.Item2, out int targetIndex))
                {
                    continue;
                }
                var itemToMove = items.FirstOrDefault(f => GetFileId(f.FullName!).ToString() == fileId);

                if (itemToMove == null)
                {
                    continue;
                }

                int currentIndex = items.IndexOf(itemToMove);

                if (currentIndex == targetIndex)
                {
                    continue;
                }
                if (targetIndex < 0 || targetIndex >= items.Count)
                {
                    continue;
                }
                items.RemoveAt(currentIndex);
                items.Insert(targetIndex, itemToMove);
            }
        }


        public void SortCustomOrderOc(ObservableCollection<FileItem> items, List<Tuple<string, string>> customOrderedItems)
        {

            if (items == null || items.Count == 0 || customOrderedItems == null || customOrderedItems.Count == 0)
            {
                return;
            }
            foreach (var t in customOrderedItems)
            {
                string fileId = t.Item1;
                if (!int.TryParse(t.Item2, out int targetIndex)) continue;

                var itemToMove = items.FirstOrDefault(f => GetFileId(f.FullPath!).ToString() == fileId);
                if (itemToMove == null) continue;

                int currentIndex = items.IndexOf(itemToMove);
                if (currentIndex != targetIndex && targetIndex >= 0 && targetIndex < items.Count)
                {
                    items.Move(currentIndex, targetIndex);
                }
            }
        }

        public void FirstRowByLastAccessed(List<FileSystemInfo> items, List<string> lastAccessedFileIds, int topN)
        {
            if (items == null || items.Count == 0 || lastAccessedFileIds == null || lastAccessedFileIds.Count == 0 || topN <= 0)
                return;

            var fileLookup = items
                .Where(f => f.FullName != null)
                .GroupBy(f => GetFileId(f.FullName).ToString())
                .ToDictionary(g => g.Key, g => g.ToList());

            var topIds = lastAccessedFileIds
                .Where(id => fileLookup.ContainsKey(id))
                .Take(topN)
                .ToList();

            var topFiles = new List<FileSystemInfo>();
            foreach (var id in topIds)
            {
                if (!fileLookup.ContainsKey(id))
                    continue;
                topFiles.AddRange(fileLookup[id]);
            }

            var remainingFiles = items.Except(topFiles).ToList();
            items.Clear();
            items.AddRange(topFiles);
            items.AddRange(remainingFiles);
        }

        private async Task<long> GetItemSizeAsync(FileSystemInfo entry, CancellationToken token = default)
        {
            if (entry is FileInfo fileInfo)
            {
                return fileInfo.Length;
            }
            else if (entry is DirectoryInfo directoryInfo && Instance.CheckFolderSize)
            {
                return await Task.Run(() => GetDirectorySize(directoryInfo, token), token);
            }

            return 0;
        }
        private long GetDirectorySize(DirectoryInfo directory, CancellationToken token)
        {
            long size = 0;

            try
            {
                foreach (var file in directory.EnumerateFiles("*", SearchOption.TopDirectoryOnly))
                {
                    token.ThrowIfCancellationRequested();
                    size += file.Length;
                }

                Parallel.ForEach(directory.EnumerateDirectories("*", SearchOption.TopDirectoryOnly), (subDir) =>
                {
                    token.ThrowIfCancellationRequested();
                    Interlocked.Add(ref size, GetDirectorySize(subDir, token));
                });
            }
            catch
            {
            }

            return size;
        }
        private void MouseLeaveWindow(bool animateActiveColor = true)
        {
            var timer = new System.Windows.Forms.Timer();
            timer.Interval = 1;
            timer.Tick += (s, e) =>
            {
                if (animateActiveColor && !IsCursorWithinWindowBounds() && (GetAsyncKeyState(0x01) & 0x8000) == 0)
                {
                    _mouseIsOver = false;
                    AnimateActiveColor(Instance.AnimationSpeed);
                    if (Instance.HideTitleBarIconsWhenInactive)
                    {
                        TitleBarIconsFadeAnimation(false);
                    }
                    // The selection stays when the mouse leaves, as in Explorer (decision 2026-11-19).
                    if (!_isRenamingFromContextMenu)
                    {
                        _itemCurrentlyRenaming = null;
                    }
                }
                if (!IsCursorWithinWindowBounds() && (GetAsyncKeyState(0x01) & 0x8000) == 0) // Left mouse button is not down
                {

                    if (_canAutoClose)
                    {
                        FilterTextBox.Text = null;
                        //   FilterTextBox.Visibility = Visibility.Collapsed;
                    }
                    if (!_isTopmost)
                    {
                        this.SetNoActivate();
                    }
                    if (_didFixIsOnBottom) _fixIsOnBottomInit = false;

                    if ((Instance.AutoExpandonCursor) && !_isMinimized && _canAutoClose)
                    {
                        AnimateWindowOpacity(Instance.IdleOpacity, Instance.AnimationSpeed);
                        Minimize_MouseLeftButtonDown(null, null);
                    }
                    else
                    {
                        AnimateWindowOpacity(Instance.IdleOpacity, Instance.AnimationSpeed);
                    }
                }
                if (!_mouseIsOver)
                {
                    timer.Stop();
                }
            };
            timer.Start();
        }
        private void HandleRightClick(Window root, IntPtr lParam)
        {
            POINT pt = new POINT
            {
                X = (short)(lParam.ToInt32() & 0xFFFF),
                Y = (short)((lParam.ToInt32() >> 16) & 0xFFFF)
            };

            System.Windows.Point relativePt = root.PointFromScreen(new System.Windows.Point(pt.X, pt.Y));

            if (root.InputHitTest(relativePt) is DependencyObject hit)
            {
                var listView = FindParentOrChild<ListView>(hit);
                if (listView != null)
                {
                    var mouseArgs = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right)
                    {
                        RoutedEvent = UIElement.MouseRightButtonUpEvent,
                        Source = listView
                    };
                    FileListView_MouseRightButtonUp(listView, mouseArgs);
                }
            }
        }
        public void FirstRowByLastAccessed(ObservableCollection<FileItem> items, List<string> lastAccessedFiles, int topN)
        {
            var wrapPanel = FindParentOrChild<WrapPanel>(FileWrapPanel);
            if (wrapPanel != null)
            {
                double itemWidth = wrapPanel.ItemWidth;
                ItemPerRow = (int)((this.Width) / itemWidth);
            }
            if (items == null || items.Count == 0 || lastAccessedFiles == null || lastAccessedFiles.Count == 0 || topN <= 0)
                return;
            var fileLookup = items
                .Where(i => i.FullPath != null)
                .GroupBy(i => GetFileId(i.FullPath!).ToString())
                .ToDictionary(g => g.Key, g => g.ToList());

            var topIds = lastAccessedFiles
                .Where(id => fileLookup.ContainsKey(id))
                .Take(topN)
                .ToList();

            int insertIndex = 0;
            foreach (var id in topIds)
            {
                foreach (var item in fileLookup[id])
                {
                    int oldIndex = items.IndexOf(item);
                    if (oldIndex >= 0 && oldIndex != insertIndex)
                        items.Move(oldIndex, insertIndex);
                    insertIndex++;
                }
            }
            var remainingItems = new ObservableCollection<FileItem>(items.Skip(insertIndex));
            var sortedRemaining = SortFileItems(remainingItems, (int)Instance.SortBy, Instance.FolderOrder);
            for (int i = 0; i < sortedRemaining.Count; i++)
            {
                int oldIndex = items.IndexOf(sortedRemaining[i]);
                if (oldIndex >= 0 && oldIndex != insertIndex + i)
                    items.Move(oldIndex, insertIndex + i);
            }
        }
        private IntPtr WndProc(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (!(HwndSource.FromHwnd(hWnd).RootVisual is Window rootVisual))
                return IntPtr.Zero;
          
            if (msg == 0x0005) // WM_SIZE
            {
                if (_dragMovingWinddow)
                {
                    handled = true;
                    return -1;
                }
            }
            if (_isLeftButtonDown && _bringForwardForMove && msg == 0x0003) // WM_MOVE
            {
                BringFrameToFront(new WindowInteropHelper(this).Handle, true);
                _bringForwardForMove = false;
                return -1;
            }
            if (msg == 0x0201) // WM_LBUTTONDOWN
            {
                _isLeftButtonDown = true;
                _bringForwardForMove = true;
                _grabbedOnLeft = Mouse.GetPosition(this).X < this.Width / 2;
            }
            if (msg == 0x0232) // WM_EXITSIZEMOVE: a move or resize by the user ended
            {
                MainWindow._controller.Monitors.AssignFromPosition(this);
                if (WonRight != null) MainWindow._controller.Monitors.AssignFromPosition(WonRight);
                if (WonLeft != null) MainWindow._controller.Monitors.AssignFromPosition(WonLeft);
            }
            if (msg == 0x0202) // WM_LBUTTONUP
            {
                _isLeftButtonDown = false;
                _bringForwardForMove = false;
            }
            if (msg == 0x0205) // WM_RBUTTONUP
            {
                HandleRightClick(rootVisual, lParam);
                handled = true;
            }
            if (msg == 0x0205) // WM_RBUTTONUP
            {
                int x = lParam.ToInt32() & 0xFFFF;
                int y = (lParam.ToInt32() >> 16) & 0xFFFF;
                var screenPoint = new System.Windows.Point(x, y);
                var relativePoint = FileWrapPanel.PointFromScreen(screenPoint);
                if (VisualTreeHelper.HitTest(FileWrapPanel, relativePoint) == null)
                {
                    try
                    {
                        ShowBackgroundMenu(System.Windows.Forms.Cursor.Position);
                        handled = true;
                    }
                    catch
                    {
                    }

                }
            }
            if (msg == 0x0214) // WM_SIZING
            {
                int edge = wParam.ToInt32();
                if (_isMinimized && (edge != 1 && edge != 2)) // block resizing except left or right edges
                {
                    var hwnd = new WindowInteropHelper(this).Handle;
                    Interop.RECT currentRect;
                    Interop.GetWindowRect(hwnd, out currentRect);
                    Marshal.StructureToPtr(currentRect, lParam, true);
                    handled = true;
                    return IntPtr.Zero;
                }
                Interop.RECT rect = (Interop.RECT)Marshal.PtrToStructure(lParam, typeof(Interop.RECT));

                Instance.PosX = this.Left;
                Instance.PosY = this.Top;

                Instance.Width = this.Width;
                double height = rect.Bottom - rect.Top;
                if (height <= 102 && !_isMinimized)
                {
                    this.Height = 102;
                    rect.Bottom = rect.Top + 102;
                    Marshal.StructureToPtr(rect, lParam, true);
                    handled = true;
                    return (IntPtr)4;
                }
                else if (!_isMinimized && this.ActualHeight != titleBar.Height && _canAnimate)
                {
                    Instance.Height = this.ActualHeight;
                }

                if (Instance.LastAccesedToFirstRow)
                {
                    var wrapPanel = FindParentOrChild<WrapPanel>(FileWrapPanel);
                    if (wrapPanel != null)
                    {
                        double width = rect.Right - rect.Left;
                        double newWidth = rect.Right - rect.Left;

                        if (Instance.SnapWidthToIconWidth)
                        {
                            newWidth = Math.Round(width / wrapPanel.ItemWidth) * wrapPanel.ItemWidth + 4; // +4 margin
                            if (Instance.SnapWidthToIconWidth)
                            {
                                FileWrapPanel.Margin = new Thickness(6, 5, 0, 5);
                                newWidth += 15;
                            }
                        }
                        if (!Instance.SnapWidthToIconWidth)
                        {
                            FileWrapPanel.Margin = new Thickness(0, 0, 0, 0);
                        }
                        int newItemPerRow = (int)Math.Floor(newWidth / wrapPanel.ItemWidth);
                        if (_previousItemPerRow != newItemPerRow)
                        {
                            ItemPerRow = newItemPerRow;
                            FirstRowByLastAccessed(FileItems, Instance.LastAccessedFiles, ItemPerRow);
                            _previousItemPerRow = newItemPerRow;
                        }
                    }
                }

                if (Instance.SnapWidthToIconWidth)
                {
                    double width = rect.Right - rect.Left;
                    var item = FindParentOrChild<WrapPanel>(FileWrapPanel);
                    double newWidth = Math.Round(width / item.ItemWidth) * item.ItemWidth + 4; // +4 margin

                    if (Instance.SnapWidthToIconWidth_PlusScrollbarWidth)
                    {
                        newWidth += 15;
                        FileWrapPanel.Margin = new Thickness(6, 5, 0, 5);
                    }
                    else
                    {
                        FileWrapPanel.Margin = new Thickness(0, 0, 0, 0);
                    }
                    if (width != newWidth)
                    {
                        int diff = (int)(newWidth - width);
                        int w = (int)wParam;

                        if (w == 1 || w == 5 || w == 7) // left sides
                        {
                            rect.Left -= diff;
                        }
                        if (w == 2 || w == 6 || w == 8) // right sides
                        {
                            rect.Right += diff;
                        }

                        Marshal.StructureToPtr(rect, lParam, true);
                        Instance.Width = this.Width;
                    }
                }
            }

            if (msg == 0x0005 && _isOnBottom) // WM_SIZE
            {
                double newHeight = (lParam.ToInt32() >> 16) & 0xFFFF;
                if (_previousHeight != -1 && _previousHeight != newHeight)
                {
                    IntPtr hwnd = new WindowInteropHelper(this).Handle;

                    // The frame's own monitor (not the one under the mouse), in the desktop window's client
                    // coordinates like the SetWindowPos calls below. Client and screen coordinates differ when a
                    // monitor is above or left of the primary monitor.
                    var workingArea = Screen.FromHandle(hwnd).WorkingArea;
                    POINT origin = new POINT { X = 0, Y = 0 };
                    ScreenToClient(GetParent(hwnd), ref origin);
                    workingArea.Offset(origin.X, origin.Y);

                    Interop.GetWindowRect(hwnd, out RECT windowRect);
                    windowRect.Left += origin.X;
                    windowRect.Right += origin.X;
                    windowRect.Top += origin.Y;
                    windowRect.Bottom += origin.Y;
                    POINT pt = new POINT { X = windowRect.Left, Y = windowRect.Top };
                    double delta = newHeight - _previousHeight;
                    int newTop = (int)((pt.Y - delta) - windowRect.Bottom <= workingArea.Bottom ?
                        (int)(pt.Y -= (int)delta) :
                        Instance.Height - workingArea.Bottom - titleBar.Height);

                    if (delta > 0) // UP
                    {
                        Application.Current.Dispatcher.BeginInvoke(() =>
                        {
                            Interop.SetWindowPos(hwnd, IntPtr.Zero, pt.X,
                                    newTop,
                                    0, 0,
                                   SWP_NOSIZE
                                  );

                        }, DispatcherPriority.Normal);
                    }
                    else
                    {
                        Interop.SetWindowPos(hwnd, IntPtr.Zero, pt.X,
                                newTop,
                                0, 0,
                               SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOREDRAW
                              );
                    }
                    if (windowRect.Top + titleBar.Height > workingArea.Bottom)
                    {
                        // this.Top = workingArea.Bottom - 30;
                        _didFixIsOnBottom = true;
                        Interop.SetWindowPos(hwnd, IntPtr.Zero, pt.X,
                              (int)(workingArea.Bottom - titleBar.Height),
                              0, 0,
                             SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOREDRAW
                            );
                    }
                    if (_fixIsOnBottomInit && pt.Y + this.Height != workingArea.Bottom)
                    {
                        Interop.SetWindowPos(hwnd, IntPtr.Zero, pt.X,
                           (int)(workingArea.Bottom - this.Height + 1), // +1 pixel because otherwise it hovers  by 1 px above the desktop
                           0, 0,
                          SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOREDRAW
                         );
                    }
                }
                _previousHeight = newHeight;
                return 4;
            }

            if (msg == 70)
            {
                Interop.WINDOWPOS structure = Marshal.PtrToStructure<Interop.WINDOWPOS>(lParam);
                structure.flags |= 4U;
                Marshal.StructureToPtr<Interop.WINDOWPOS>(structure, lParam, false);
            }
            if (msg == 0x0003) // WM_MOVE
            {
                _isIngrid = false;

                HandleWindowMove(false);
                if (WonRight != null)
                {
                    WonRight.HandleWindowMove(false);
                }
                if (WonLeft != null)
                {
                    WonLeft.HandleWindowMove(false);
                }
            }

            return IntPtr.Zero;
        }
        public void HandleWindowMove(bool initWindow)
        {
            if (_isTopmost)
            {
                return;
            }
            Interop.RECT windowRect;
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            Interop.GetWindowRect(hwnd, out windowRect);

            int windowLeft = windowRect.Left;
            int windowTop = windowRect.Top;
            int windowRight = windowRect.Right;
            int windowBottom = windowRect.Bottom;

            var mainWindow = Application.Current.MainWindow as MainWindow;
            if (mainWindow == null) return;

            int newWindowLeft = windowLeft;
            int newWindowTop = windowTop;
            int newWindowBottom = windowBottom;


            // The frame's own monitor, in screen coordinates like windowRect. (The mouse can be on another
            // monitor, e.g. at startup.)
            var workingArea = Screen.FromHandle(hwnd).WorkingArea;

            //if (Math.Abs(windowLeft - workingArea.Left) <= _snapDistance)
            //{
            //    newWindowLeft = (int)workingArea.Left;
            //    _isOnEdge = true;
            //}
            //else if (Math.Abs(windowRight - workingArea.Right) <= _snapDistance)
            //{
            //    newWindowLeft = (int)(workingArea.Right - (windowRight - windowLeft));
            //    _isOnEdge = true;
            //}
            //else
            //{
            //    _isOnEdge = false;
            //}
            // Debug.WriteLine(windowBottom + " " + (workingArea.Bottom <= windowBottom));
            // All comparisons below are in screen coordinates; the SetWindowPos at the end converts to the desktop
            // window's client coordinates (they differ when a monitor is above or left of the primary monitor).
            if (_isLeftButtonDown || initWindow)
            {
                if (Math.Abs(windowTop - workingArea.Top) <= _snapDistance)
                {
                    newWindowTop = (int)workingArea.Top;
                    WindowBackground.CornerRadius = new CornerRadius(0, 0, 5, 5);
                    _isOnBottom = false;
                    _isOnTop = true;
                }
                else if (Math.Abs(windowBottom - workingArea.Bottom) - 2 <= _snapDistance
                   || (Math.Abs(windowBottom - workingArea.Bottom + Instance.Height - titleBar.Height) - 2 <= _snapDistance && initWindow)
                   )
                {
                    newWindowTop = (int)(workingArea.Bottom - (windowBottom - windowTop));
                    newWindowBottom = (int)workingArea.Bottom;
                    WindowBackground.CornerRadius = new CornerRadius(5, 5, 0, 0);
                    _isOnTop = false;
                    _isOnBottom = true;
                }
                else if (!_isOnBottom)
                {
                    _isOnTop = false;
                    WindowBackground.CornerRadius = new CornerRadius(5);
                    titleBar.CornerRadius = new CornerRadius(5, 5, 0, 0);
                }
                if (workingArea.Bottom <= windowBottom)
                {
                    newWindowBottom = (int)workingArea.Bottom;
                    WindowBackground.CornerRadius = new CornerRadius(5, 5, 0, 0);
                    _isOnTop = false;
                    _isOnBottom = true;
                }
                else if (_isLeftButtonDown)
                {
                    _isOnBottom = false;
                }
                if (Math.Abs(windowLeft - workingArea.Left) <= _snapDistance)
                {
                    newWindowLeft = workingArea.Left;
                }
                else if (Math.Abs(workingArea.Right - windowRight) <= _snapDistance)
                {
                    newWindowLeft = (int)(workingArea.Right - this.ActualWidth);
                }
            }
            neighborFrameCount = 0;

            bool onLeft = false;
            bool onRight = false;
            foreach (var otherWindow in MainWindow._controller._subWindows)
            {
                if (otherWindow == this) continue;
                if (otherWindow._isTopmost) // prevent unintentional dragging of neighboring window
                {
                    return;
                }
                IntPtr otherHwnd = new WindowInteropHelper(otherWindow).Handle;
                Interop.RECT otherWindowRect;
                Interop.GetWindowRect(otherHwnd, out otherWindowRect);

                int otherLeft = otherWindowRect.Left;
                int otherTop = otherWindowRect.Top;
                int otherRight = otherWindowRect.Right;
                int otherBottom = otherWindowRect.Bottom;

                if (Math.Abs(windowLeft - otherRight) <= _snapDistance && Math.Abs(windowTop - otherTop) <= _snapDistance)
                {
                    newWindowLeft = otherRight;
                    newWindowTop = otherTop;
                    WonRight = otherWindow;
                    onLeft = true;
                    neighborFrameCount++;
                }
                else if (Math.Abs(windowRight - otherLeft) <= _snapDistance && Math.Abs(windowTop - otherTop) <= _snapDistance)
                {
                    newWindowLeft = otherLeft - (windowRight - windowLeft);
                    newWindowTop = otherTop;
                    WonLeft = otherWindow;
                    onRight = true;
                    neighborFrameCount++;
                }

                if (Math.Abs(windowLeft - otherRight) <= _snapDistance && Math.Abs(windowBottom - otherBottom) <= _snapDistance)
                {
                    newWindowLeft = otherRight;
                    newWindowBottom = (int)workingArea.Bottom;
                    WonRight = otherWindow;
                    onLeft = true;
                    neighborFrameCount++;
                }
                else if (Math.Abs(windowRight - otherLeft) <= _snapDistance && Math.Abs(windowBottom - otherBottom) <= _snapDistance)
                {
                    newWindowLeft = otherLeft - (windowRight - windowLeft);
                    newWindowBottom = (int)workingArea.Bottom;
                    WonLeft = otherWindow;
                    onRight = true;
                    neighborFrameCount++;
                }

                if (Math.Abs(windowTop - otherBottom) <= _snapDistance && Math.Abs(windowLeft - otherLeft) <= _snapDistance)
                {
                    newWindowTop = otherBottom;
                }
                else if (Math.Abs(windowBottom - otherTop) <= _snapDistance && Math.Abs(windowLeft - otherLeft) <= _snapDistance)
                {
                    newWindowTop = otherTop - (windowBottom - windowTop);
                }
            }
            if (neighborFrameCount >= 2)
            {
                WindowBackground.CornerRadius = new CornerRadius(0);
                titleBar.CornerRadius = new CornerRadius(0);
            }
            if (neighborFrameCount == 0)
            {
                if (WonRight != null && !onLeft)
                {
                    if (!WonRight._isMinimized)
                    {
                        WonRight.WindowBorder.CornerRadius = new CornerRadius(
                            topLeft: WonRight._isOnTop ? 0 : WonRight.WonRight == null ? 5 : 0,
                            topRight: WonRight._isOnTop ? 0 : (WonRight._isOnBottom ? 0 : 5),
                            bottomRight: WonRight._isOnBottom ? 0 : 5,
                            bottomLeft: WonRight._isOnBottom ? 0 : 5
                        );
                        WonRight.titleBar.CornerRadius = new CornerRadius(
                            topLeft: WonRight.WindowBorder.CornerRadius.TopLeft,
                            topRight: WonRight.WindowBorder.CornerRadius.TopRight,
                            bottomRight: 0,
                            bottomLeft: 0
                        );
                    }
                    else
                    {
                        WonRight.WindowBorder.CornerRadius = new CornerRadius(
                            topLeft: WonRight._isOnTop ? 0 : WonRight.WonRight == null ? 5 : 0,
                            topRight: WonRight._isOnTop ? 0 : (WonRight._isOnBottom ? 0 : 5),
                            bottomRight: WonRight._isOnBottom ? 0 : 5,
                            bottomLeft: WonRight.WonRight == null ? (WonRight._isOnBottom ? 0 : 5) : 0
                        );
                        WonRight.titleBar.CornerRadius = WonRight.WindowBorder.CornerRadius;

                    }
                    WonRight.WindowBackground.CornerRadius = WonRight.WindowBorder.CornerRadius;
                    WonRight.WonLeft = null;
                    WonRight = null;
                }
                if (WonLeft != null && !onRight)
                {
                    if (!WonLeft._isMinimized)
                    {
                        WonLeft.WindowBorder.CornerRadius = new CornerRadius(
                            topLeft: WonLeft._isOnTop ? 0 : (WonLeft._isOnBottom ? 0 : 5),
                            topRight: WonLeft._isOnTop ? 0 : WonLeft.WonLeft == null ? 5 : 0,
                            bottomRight: WonLeft._isOnBottom ? 0 : 5,
                            bottomLeft: WonLeft._isOnBottom ? 0 : 5
                        );
                        WonLeft.titleBar.CornerRadius = new CornerRadius(
                            topLeft: WonLeft.WindowBorder.CornerRadius.TopLeft,
                            topRight: WonLeft.WindowBorder.CornerRadius.TopRight,
                            bottomRight: 0,
                            bottomLeft: 0
                        );
                    }
                    else
                    {
                        WonLeft.WindowBorder.CornerRadius = new CornerRadius(
                            topLeft: WonLeft._isOnTop ? 0 : (WonLeft._isOnBottom ? 0 : 5),
                            topRight: WonLeft._isOnTop ? 0 : WonLeft.WonLeft == null ? 5 : 0,
                            bottomRight: WonLeft.WonLeft == null ? (WonLeft._isOnBottom ? 0 : 5) : 0,
                            bottomLeft: WonLeft._isOnBottom ? 0 : 5
                        );
                        WonLeft.titleBar.CornerRadius = WonLeft.WindowBorder.CornerRadius;

                    }
                    WonLeft.WindowBackground.CornerRadius = WonLeft.WindowBorder.CornerRadius;
                    WonLeft.WonRight = null;
                    WonLeft = null;
                }

            }
            if (!_isMinimized)
            {
                if (_isOnBottom)
                {
                    WindowBorder.CornerRadius = new CornerRadius(
                        topLeft: 5,
                        topRight: 5,
                        bottomRight: 0,
                        bottomLeft: 0
                    );
                    WindowBackground.CornerRadius = WindowBorder.CornerRadius;
                    titleBar.CornerRadius = new CornerRadius(
                        topLeft: WindowBorder.CornerRadius.TopLeft,
                        topRight: WindowBorder.CornerRadius.TopRight,
                        bottomRight: 5,
                        bottomLeft: 5
                    );
                }
                else
                {
                    WindowBorder.CornerRadius = new CornerRadius(
                        topLeft: _isOnTop ? 0 : WonRight == null ? 5 : 0,
                        topRight: _isOnTop ? 0 : WonLeft == null ? 5 : 0,
                        bottomRight: 5,
                        bottomLeft: 5
                    );
                    WindowBackground.CornerRadius = WindowBorder.CornerRadius;
                    titleBar.CornerRadius = new CornerRadius(
                        topLeft: WindowBorder.CornerRadius.TopLeft,
                        topRight: WindowBorder.CornerRadius.TopRight,
                        bottomRight: 0,
                        bottomLeft: 0
                    );
                }
            }
            else
            {
                if (_isOnBottom)
                {
                    WindowBorder.CornerRadius = new CornerRadius(
                        topLeft: WonRight == null ? 5 : 0,
                        topRight: WonLeft == null ? 5 : 0,
                        bottomRight: 0,
                        bottomLeft: 0
                   );
                }
                else
                {
                    WindowBorder.CornerRadius = new CornerRadius(
                        topLeft: _isOnTop ? 0 : WonRight == null ? 5 : 0,
                        topRight: _isOnTop ? 0 : WonLeft == null ? 5 : 0,
                        bottomRight: WonLeft == null ? 5 : 0,
                        bottomLeft: WonRight == null ? 5 : 0
                    );
                }
                WindowBackground.CornerRadius = WindowBorder.CornerRadius;
                titleBar.CornerRadius = WindowBorder.CornerRadius;
            }



            if ((initWindow && _isOnBottom) ||
                (!_isIngrid && !_isOnBottom
                    && (newWindowLeft != windowLeft || newWindowTop != windowTop || newWindowBottom != windowBottom && !_isLeftButtonDown)))
            {
                POINT pt = new POINT { X = newWindowLeft, Y = newWindowTop };
                ScreenToClient(GetParent(hwnd), ref pt);
                SetWindowPos(hwnd, IntPtr.Zero, pt.X, pt.Y, 0, 0,
                             SWP_NOZORDER | SWP_NOSIZE | SWP_NOACTIVATE);
            }

        }

        public void SetCornerRadius(Border border, double topLeft, double topRight, double bottomLeft, double bottomRight)
        {
            border.CornerRadius = new CornerRadius(topLeft, topRight, bottomLeft, bottomRight);
        }

        private void SetAsDesktopChild()
        {
            while (true)
            {
                while (shellView == IntPtr.Zero)
                {
                    EnumWindows((tophandle, _) =>
                    {
                        IntPtr shellViewIntPtr = FindWindowEx(tophandle, IntPtr.Zero, "SHELLDLL_DefView", null);
                        if (shellViewIntPtr != IntPtr.Zero)
                        {
                            shellView = shellViewIntPtr;
                            return false;
                        }
                        return true;
                    }, IntPtr.Zero);
                }
                if (shellView == IntPtr.Zero) Thread.Sleep(1000);
                else break;
            }
            if (shellView == IntPtr.Zero) throw new InvalidOperationException("SHELLDLL_DefView not found.");

            var interopHelper = new WindowInteropHelper(this);
            interopHelper.EnsureHandle();
            IntPtr hwnd = interopHelper.Handle;
            SetParent(hwnd, shellView);

            int style = (int)GetWindowLong(hwnd, GWL_STYLE);
            style &= ~WS_POPUP; // remove flag, to make sure it doesn't interfere
            style |= WS_CHILD; // add flag
            SetWindowLong(hwnd, GWL_STYLE, style);

            // convert coords to parent-relative coords
            uint dpi = GetDpiForWindow(hwnd);
            _windowsScalingFactor = dpi / 96.0;
            POINT pt = new POINT
            {
                X = (int)(Instance.PosX * _windowsScalingFactor),
                Y = (int)(Instance.PosY * _windowsScalingFactor)
            };
            ScreenToClient(shellView, ref pt);

            SetWindowPos(hwnd, IntPtr.Zero,
                         pt.X, pt.Y,
                         0, 0,
                         SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }

        public async Task AdjustPositionAsync()
        {
            _adjustPositionCts?.Cancel();
            if (isMouseDown) return;

            _adjustPositionCts = new CancellationTokenSource();
            var token = _adjustPositionCts.Token;
            var interopHelper = new WindowInteropHelper(this);
            interopHelper.EnsureHandle();
            IntPtr hwnd = interopHelper.Handle;
            double posX = Instance.PosX;
            double posY = Instance.PosY;

            try
            {
                await Task.Run(() =>
                {
                    if (token.IsCancellationRequested) return;

                    uint dpi = GetDpiForWindow(hwnd);
                    _windowsScalingFactor = dpi / 96.0;

                    POINT pt = new POINT
                    {
                        X = (int)(posX * _windowsScalingFactor),
                        Y = (int)(posY * _windowsScalingFactor)
                    };

                    if (token.IsCancellationRequested) return;
                    ScreenToClient(shellView, ref pt);

                    SetWindowPos(hwnd, IntPtr.Zero,
                                 pt.X, pt.Y,
                                (int)Instance.Width, (int)Instance.Height,
                                  SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                }, token);
            }
            catch { }
        }
        public async void AdjustPosition()
        {
            SetParent(hwnd, IntPtr.Zero);
            SetAsDesktopChild();
            if (Instance.Minimized)
            {
                this.Height = titleBar.Height;
            }
            var interopHelper = new WindowInteropHelper(this);
            interopHelper.EnsureHandle();
            IntPtr _hwnd = interopHelper.Handle;
            double currentScale = GetDpiForWindow(_hwnd) / 96.0;
            if (_windowsScalingFactor != currentScale)
            {
                _windowsScalingFactor = currentScale;
                foreach (var item in FileItems)
                {
                    item.Thumbnail = await GetThumbnailAsync(item.FullPath!);
                }
            }
        }

        public void SetAsToolWindow()
        {
            WindowInteropHelper wih = new WindowInteropHelper(this);
            IntPtr dwNew = new IntPtr(((long)Interop.GetWindowLong(wih.Handle, Interop.GWL_EXSTYLE).ToInt32() | 128L | 0x00200000L) & 4294705151L);
            Interop.SetWindowLong((nint)new HandleRef(this, wih.Handle), Interop.GWL_EXSTYLE, dwNew);
        }
        public void SetNoActivate()
        {
            if (_isTopmost)
            {
                return;
            }
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            IntPtr style = Interop.GetWindowLong(hwnd, Interop.GWL_EXSTYLE);
            IntPtr newStyle = new IntPtr(style.ToInt64() | Interop.WS_EX_NOACTIVATE);
            Interop.SetWindowLong(hwnd, Interop.GWL_EXSTYLE, newStyle);
        }
        private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (_isRenaming)
            {
                return;
            }
            // Keys reach the frame only after a click on it (decision 2026-11-19), so typing filters with the
            // mouse elsewhere too.
            if (e.Key == Key.Escape)
            {
                FilterTextBox.Text = null;
            }
            else
            {
                Search.Opacity = 0;
                Search.Visibility = Visibility.Visible;
            }
            FilterTextBox.Focus();
            return;
        }

        private async void FilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(FilterTextBox.Text))
            {
                Search.Visibility = Visibility.Collapsed;
                title.Visibility = Visibility.Visible;
            }
            else
            {
                Search.Opacity = 1;
                Search.Visibility = Visibility.Visible;
                Search.Margin = PathToBackButton.Visibility == Visibility.Visible ?
                    new Thickness(PathToBackButton.Width + 4, 0, 0, 0) : new Thickness(0, 0, 0, 0);
                title.Visibility = Visibility.Collapsed;
            }


            if (_collectionView == null)
                return;

            string filter = FilterTextBox.Text ?? "";
            _cts.Cancel();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            try
            {
                await Task.Delay(50, token);
                _selectedItems.Clear();
                if (!_contextMenuIsOpen)
                {
                    foreach (var fileItem in FileItems)
                    {
                        fileItem.IsSelected = false;
                        fileItem.Background = Brushes.Transparent;
                    }
                    _selectedItems.Clear();
                }
                string regexPattern = Regex.Escape(filter).Replace("\\*", ".*"); // Escape other regex special chars and replace '*' with '.*'

                var filteredItems = await Task.Run(() =>
                {
                    return new Predicate<object>(item =>
                    {
                        if (token.IsCancellationRequested) return false;
                        var fileItem = item as FileItem;
                        return string.IsNullOrWhiteSpace(filter) ||
                               Regex.IsMatch(fileItem.Name!, regexPattern, RegexOptions.IgnoreCase);
                    });
                }, token);

                if (!token.IsCancellationRequested)
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        _collectionView.Filter = filteredItems;
                        _collectionView.Refresh();
                    });
                }
            }
            catch (TaskCanceledException)
            {
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = (int)Interop.GetWindowLong(hwnd, Interop.GWL_EXSTYLE);
            Interop.SetWindowLong(hwnd, Interop.GWL_EXSTYLE, exStyle | Interop.WS_EX_NOACTIVATE);
            WindowChrome.SetWindowChrome(this, Instance.IsLocked ?
                new WindowChrome
                {
                    ResizeBorderThickness = new Thickness(0),
                    CaptionHeight = 0,
                    CornerRadius = new CornerRadius(0)
                } :
                new WindowChrome
                {
                    GlassFrameThickness = new Thickness(0),
                    CaptionHeight = 0,
                    ResizeBorderThickness = new Thickness(5),
                    CornerRadius = new CornerRadius(0)
                }
            );
            KeepWindowBehind();
            SetAsDesktopChild();
            SetNoActivate();
            SetAsToolWindow();
            HwndSource source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            source.AddHook(WndProc);
            MouseLeaveWindow(false);
            FileListView.ItemContainerGenerator.StatusChanged += ItemContainerGenerator_StatusChanged;
        }
        private void ItemContainerGenerator_StatusChanged(object sender, EventArgs e)
        {
            if (FileListView.ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated)
            {
                foreach (var item in FileListView.Items)
                {
                    var container = FileListView.ItemContainerGenerator.ContainerFromItem(item) as ListViewItem;
                    if (container != null)
                    {
                        container.MouseEnter += ListViewItem_MouseEnter;
                        container.MouseLeave += ListViewItem_MouseLeave;
                        container.Selected += ListViewItem_Selected;
                        container.Unselected += ListViewItem_Unselected;
                        container.PreviewMouseUp += FileListView_PreviewMouseUp;
                        container.MouseDoubleClick += FileListView_DoubleClick;
                        container.PreviewMouseDown += FileListView_MouseLeftButtonDown;
                        container.MouseRightButtonUp += FileListView_MouseRightButtonUp;
                    }
                }
            }
        }
        public DeskPortalsWindow(Instance instance)
        {
            InitializeComponent();
            this.Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
            this.MinWidth = 98;
            this.Loaded += MainWindow_Loaded;
            this.SourceInitialized += MainWindow_SourceInitialized!;
            hwnd = new WindowInteropHelper(this).Handle;
            this.StateChanged += (sender, args) =>
            {
                this.WindowState = WindowState.Normal;
            };

            Instance = instance;

            _grayscaleEffect = (GrayscaleEffect)FindResource("ImageGrayscaleEffect");
            _grayscaleEffect.Strength = Instance.GrayScaleEnabled ? Instance.MaxGrayScaleStrength : 0;
            GrayscaleHost.Effect = _grayscaleEffect.Strength > 0 ? _grayscaleEffect : null;

            this.Width = instance.Width;
            this.Opacity = Instance.IdleOpacity;
            _currentFolderPath = instance.Folder;
            _isLocked = instance.IsLocked;
            _oriPosX = (int)instance.PosX;
            _oriPosY = (int)instance.PosY;
            this.Top = instance.PosY;
            this.Left = instance.PosX;

            title.FontSize = Instance.TitleFontSize;
            title.TextWrapping = TextWrapping.Wrap;
            double titleBarHeight = Math.Max(30, Instance.TitleFontSize * 1.5);
            titleBar.Height = titleBarHeight;

            double scrollViewerMargin = titleBarHeight + 5;
            scrollViewer.Margin = new Thickness(0, scrollViewerMargin, 0, 0);

            if ((int)instance.Height <= titleBar.Height) _isMinimized = true;
            if (instance.Minimized)
            {
                _isMinimized = instance.Minimized;
                this.Height = titleBarHeight;
            }
            else
            {
                this.Height = instance.Height;
            }
            titleStackPanel.MouseEnter += (s, e) => AnimateSymbolIcon(frameTypeSymbol, Instance.TitleFontSize, 1, 5);
            titleStackPanel.MouseLeave += (s, e) => AnimateSymbolIcon(frameTypeSymbol, 0, 0, 0);

            _checkForChages = true;
            FileItems = new ObservableCollection<FileItem>();
            if (instance.Folder.StartsWith(InstanceController.ShortcutsFolder, StringComparison.OrdinalIgnoreCase))
            {
                Instance.IsShortcutsOnly = true;
                Instance.ShowShortcutArrow = false;
            }
            if (instance.Folder == "empty")
            {
                showFolder.Visibility = Visibility.Hidden;
                addFolder.Visibility = Visibility.Visible;
            }
            else if (!instance.IsFolderMissing)
            {
                LoadFiles(instance.Folder);
                UpdateTitle();

                DataContext = this;
            }
            else if (instance.IsFolderMissing)
            {
                UpdateTitle();
                DataContext = this;
                missingFolderGrid.Visibility = Visibility.Visible;
            }
            InitializeFileWatchers();

            if (Instance.SnapWidthToIconWidth_PlusScrollbarWidth)
            {
                FileWrapPanel.Margin = new Thickness(6, 5, 0, 5);
            }
            else
            {
                FileWrapPanel.Margin = new Thickness(0, 0, 0, 0);
            }

            _collectionView = CollectionViewSource.GetDefaultView(FileItems);
            _originalHeight = Instance.Height;
            titleBar.Background = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(Instance.TitleBarColor));
            title.Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(Instance.TitleTextColor));
            titleBarIcons.Opacity = Instance.HideTitleBarIconsWhenInactive ? 0 : 1;

            if (Instance.TitleFontFamily != null)
            {
                try
                {
                    title.FontFamily = new System.Windows.Media.FontFamily(Instance.TitleFontFamily);
                }
                catch
                {
                }
            }
            if (Instance.ItemFontFamily != null)
            {
                try
                {
                    this.Resources["ItemFont"] = new System.Windows.Media.FontFamily(Instance.ItemFontFamily);
                }
                catch
                {
                }
            }
            _iconsPanel = FileWrapPanel.ItemsPanel;
            scrollViewer.PreviewMouseWheel += ListView_PreviewMouseWheel;
            ApplyView();
            RefreshItemPalette();
            ChangeBackgroundOpacity(Instance.Opacity);
        }
        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                if (e.GetPosition(this).Y <= titleBar.Height)
                {
                    Minimize_MouseLeftButtonDown(null, null);
                    return;
                }
            }
            else if (e.ButtonState == MouseButtonState.Pressed)
            {
                KeepWindowBehind();
                // The frame moves only by its title bar; dragging the file area draws a selection box.
                if (!_isLocked && e.GetPosition(this).Y <= titleBar.ActualHeight)
                {
                    _dragMovingWinddow = true;
                    this.DragMove();
                }
                return;
            }
        }
        private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _dragMovingWinddow = false;
        }
        private void AnimateSymbolIcon(UIElement target, double widthTo, double opacityTo, double marginTo)
        {
            var marginAnimation = new ThicknessAnimation
            {
                To = new Thickness(0, 0, marginTo, 0),
                Duration = TimeSpan.FromSeconds(0.1),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            var widthAnimation = new DoubleAnimation
            {
                To = widthTo,
                Duration = TimeSpan.FromSeconds(0.1),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };

            var opacityAnimation = new DoubleAnimation
            {
                To = opacityTo,
                Duration = TimeSpan.FromSeconds(0.1),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };

            target.BeginAnimation(FrameworkElement.MarginProperty, marginAnimation);
            target.BeginAnimation(FrameworkElement.WidthProperty, widthAnimation);
            target.BeginAnimation(UIElement.OpacityProperty, opacityAnimation);
        }

        private void AnimateChevron(bool flip, bool onLoad, double animationSpeed)
        {


            var rotateTransform = ChevronRotate;

            int angleToAnimateTo;
            int duration;
            if (onLoad)
            {
                angleToAnimateTo = flip ? 0 : 180;
                duration = 10;
            }
            else
            {
                angleToAnimateTo = (rotateTransform.Angle == 180) ? 0 : 180;
                duration = (int)(200 / animationSpeed);
            }
            if (_isLocked) duration = (int)(200 / animationSpeed);

            var rotateAnimation = new DoubleAnimation
            {
                From = rotateTransform.Angle,
                To = angleToAnimateTo,
                Duration = (animationSpeed == 0) ?
                    TimeSpan.FromMilliseconds(40) :
                    TimeSpan.FromMilliseconds(duration),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
            };

            _canAnimate = false;
            rotateAnimation.Completed += (s, e) => _canAnimate = true;

            rotateTransform.BeginAnimation(RotateTransform.AngleProperty, rotateAnimation);
        }

        private void Minimize_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {

            AnimateChevron(_isMinimized, false, Instance.AnimationSpeed);
            if (showFolder.Visibility == Visibility.Hidden && showFolderInGrid.Visibility == Visibility.Hidden)
            {
                return;
            }
            if (!_isMinimized)
            {
                _originalHeight = this.ActualHeight;
                _isMinimized = true;
                Instance.Minimized = true;
                // Debug.WriteLine("minimize: " + Instance.Height);
                AnimateWindowHeight(titleBar.Height, Instance.AnimationSpeed);
            }
            else
            {
                WindowBackground.CornerRadius = new CornerRadius(
                         topLeft: WindowBackground.CornerRadius.TopLeft,
                         topRight: WindowBackground.CornerRadius.TopRight,
                         bottomRight: 5.0,
                         bottomLeft: 5.0
                      );
                _isMinimized = false;
                Instance.Minimized = false;

                // Debug.WriteLine("unminimize: " + Instance.Height);
                AnimateWindowHeight(Instance.Height, Instance.AnimationSpeed);
            }
            HandleWindowMove(false);
        }

        private void OpenFolder()
        {
            try
            {
                Process.Start(new ProcessStartInfo(_currentFolderPath) { UseShellExecute = true });
            }
            catch
            { }
        }
        public void AnimateWindowOpacity(double value, double animationSpeed)
        {
            var animation = new DoubleAnimation
            {
                To = value,
                Duration = animationSpeed == 0 ?
                    TimeSpan.FromSeconds(0.1) :
                    TimeSpan.FromSeconds(0.2 / animationSpeed),
            };
            this.BeginAnimation(OpacityProperty, animation);
        }
        public void AnimateGrayScale(double oldValue, double newValue)
        {
            var animation = new DoubleAnimation
            {
                From = oldValue,
                To = newValue,
                Duration = TimeSpan.FromSeconds(0.1),
                FillBehavior = FillBehavior.HoldEnd
            };
            BeginGrayscaleAnimation(animation);
        }

        // The shader re-renders the whole file area on every frame, so it is attached only while it has an effect.
        private void BeginGrayscaleAnimation(DoubleAnimation animation)
        {
            if (animation.To > 0)
            {
                GrayscaleHost.Effect = _grayscaleEffect;
            }
            else
            {
                animation.Completed += (_, _) =>
                {
                    if (_grayscaleEffect.Strength <= 0) GrayscaleHost.Effect = null;
                };
            }
            _grayscaleEffect.BeginAnimation(GrayscaleEffect.StrengthProperty, animation);
        }
        private void AnimateActiveColor(double animationSpeed)
        {
            if (Instance.ActiveBackgroundEnabled
                || Instance.ActiveBorderEnabled
                || Instance.ActiveTitleTextEnabled
                || Instance.GrayScaleEnabled && Instance.GrayScaleEnabled_InactiveOnly)
            {
                _mouseIsOver = IsCursorWithinWindowBounds();
            }
            if (Instance.GrayScaleEnabled && Instance.GrayScaleEnabled_InactiveOnly)
            {
                var animation = new DoubleAnimation
                {
                    From = _mouseIsOver ? Instance.MaxGrayScaleStrength : 0.0,
                    To = _mouseIsOver ? 0.0 : Instance.MaxGrayScaleStrength,
                    Duration = animationSpeed == 0 ? TimeSpan.FromSeconds(0)
                                                   : TimeSpan.FromSeconds(0.2 / animationSpeed),
                    FillBehavior = FillBehavior.HoldEnd
                };

                BeginGrayscaleAnimation(animation);
            }
            if (Instance.ActiveBorderEnabled)
            {
                if (!Instance.BorderEnabled)
                {
                    WindowBorder.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00000000"));
                    WindowBorder.BorderThickness = new Thickness(1.3);
                }

                // rebind to unfreeze the brush so that the animation can be applied
                WindowBorder.SetBinding(Border.BorderBrushProperty, new Binding("Instance.BorderColor")
                {
                    Source = this,
                });

                var backgroundColorAnimation = new ColorAnimation
                {
                    From = _mouseIsOver ? !Instance.BorderEnabled
                                            ? (Color)ColorConverter.ConvertFromString("#00000000")
                                            : (Color)ColorConverter.ConvertFromString(Instance.BorderColor)
                                        : (Color)ColorConverter.ConvertFromString(Instance.ActiveBorderColor),

                    To = _mouseIsOver ? (Color)ColorConverter.ConvertFromString(Instance.ActiveBorderColor)
                                        : !Instance.BorderEnabled
                                            ? (Color)ColorConverter.ConvertFromString("#00000000")
                                            : (Color)ColorConverter.ConvertFromString(Instance.BorderColor),

                    Duration = animationSpeed == 0 ? TimeSpan.FromSeconds(0)
                                                   : TimeSpan.FromSeconds(0.2 / animationSpeed)
                };
                WindowBorder.BorderBrush.BeginAnimation(SolidColorBrush.ColorProperty, backgroundColorAnimation);
                backgroundColorAnimation.Completed += (sender, e) =>
                {

                    WindowBorder.SetBinding(Border.BorderThicknessProperty, new Binding("Instance.BorderEnabled")
                    {
                        Source = this,
                        Converter = (IValueConverter)Resources["BooleanToBorderThicknessConverter"]
                    });
                };
            }
            else
            {

                WindowBorder.SetBinding(Border.BorderThicknessProperty, new Binding("Instance.BorderEnabled")
                {
                    Source = this,
                    Converter = (IValueConverter)Resources["BooleanToBorderThicknessConverter"]
                });
            }

            if (Instance.ActiveBackgroundEnabled)
            {
                var borderColorAnimation = new ColorAnimation
                {
                    From = _mouseIsOver ? (Color)ColorConverter.ConvertFromString(Instance.ListViewBackgroundColor)
                                        : (Color)ColorConverter.ConvertFromString(Instance.ActiveBackgroundColor),
                    To = _mouseIsOver ? (Color)ColorConverter.ConvertFromString(Instance.ActiveBackgroundColor)
                                        : (Color)ColorConverter.ConvertFromString(Instance.ListViewBackgroundColor),
                    Duration = animationSpeed == 0 ? TimeSpan.FromSeconds(0)
                                                   : TimeSpan.FromSeconds(0.2 / animationSpeed)
                };
                WindowBackground.Background.BeginAnimation(SolidColorBrush.ColorProperty, borderColorAnimation);
            }
            if (Instance.ActiveTitleTextEnabled)
            {
                var titleBarItemsColorAnimation = new ColorAnimation
                {
                    From = _mouseIsOver ? (Color)ColorConverter.ConvertFromString(Instance.TitleTextColor)
                                       : (Color)ColorConverter.ConvertFromString(Instance.ActiveTitleTextColor),
                    To = _mouseIsOver ? (Color)ColorConverter.ConvertFromString(Instance.ActiveTitleTextColor)
                                       : (Color)ColorConverter.ConvertFromString(Instance.TitleTextColor),
                    Duration = animationSpeed == 0 ? TimeSpan.FromSeconds(0)
                                                  : TimeSpan.FromSeconds(0.2 / animationSpeed)
                };
                title.Foreground.BeginAnimation(SolidColorBrush.ColorProperty, titleBarItemsColorAnimation);
            }
        }

        private void AnimateWindowHeight(double targetHeight, double animationSpeed)
        {
            double currentHeight = this.ActualHeight;

            var freezeAnimation = new DoubleAnimation
            {
                To = currentHeight,
                Duration = TimeSpan.Zero,
                FillBehavior = FillBehavior.HoldEnd
            };
            this.BeginAnimation(HeightProperty, freezeAnimation);

            var animation = new DoubleAnimation
            {
                To = targetHeight,
                // Instant: animating the height of a transparent window lags (decision 2026-11-18).
                Duration = TimeSpan.Zero
            };
            animation.Completed += (s, e) =>
            {
                _canAnimate = true;
                if (targetHeight == titleBar.Height)
                {
                    scrollViewer.ScrollToTop();
                }
                //WindowChrome.SetWindowChrome(this, Instance.IsLocked ?
                //new WindowChrome
                //{
                //    ResizeBorderThickness = new Thickness(0),
                //    CaptionHeight = 0
                //}
                //: _isOnBottom ?
                //    new WindowChrome
                //    {
                //        GlassFrameThickness = new Thickness(5),
                //        CaptionHeight = 0,
                //        ResizeBorderThickness = new Thickness(0, Instance.Minimized ? 0 : 5, 5, 0),
                //        CornerRadius = new CornerRadius(5)
                //    } :
                //    new WindowChrome
                //    {
                //        GlassFrameThickness = new Thickness(5),
                //        CaptionHeight = 0,
                //        ResizeBorderThickness = new Thickness(5, 0, 5, Instance.Minimized ? 0 : 5),
                //        CornerRadius = new CornerRadius(5)
                //    }
                // );
            };
            _canAnimate = false;
            this.BeginAnimation(HeightProperty, animation);
        }

        public void InitializeFileWatchers()
        {
            if (Instance.Folder != null && Instance.Folder != "empty")
            {
                if (_parentWatcher != null)
                {
                    _parentWatcher.Created -= OnParentChanged;
                    _parentWatcher.Deleted -= OnParentChanged;
                    _parentWatcher.Renamed -= OnParentRenamed;
                }
                _parentWatcher = new FileSystemWatcher(Path.GetDirectoryName(Instance.Folder))
                {
                    NotifyFilter = NotifyFilters.DirectoryName,
                    IncludeSubdirectories = false,
                    EnableRaisingEvents = true
                };
                _parentWatcher.Created += OnParentChanged;
                _parentWatcher.Deleted += OnParentChanged;
                _parentWatcher.Renamed += OnParentRenamed;
            }

            if (!Path.Exists(Instance.Folder) && Instance.Folder != "empty")
            {
                missingFolderGrid.Visibility = Visibility.Visible;
                return;
            }
            else
            {
                missingFolderGrid.Visibility = Visibility.Hidden;
            }
            if (Instance.Folder != "empty")
            {
                if (_fileWatcher != null)
                {
                    _fileWatcher.Created -= OnFileChanged;
                    _fileWatcher.Deleted -= OnFileChanged;
                    _fileWatcher.Renamed -= OnFileRenamed;
                    _fileWatcher.Changed -= OnFileChanged;
                }
                _fileWatcher = new FileSystemWatcher(_currentFolderPath)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                    IncludeSubdirectories = false,
                    EnableRaisingEvents = true
                };
                _fileWatcher.Created += OnFileChanged;
                _fileWatcher.Deleted += OnFileChanged;
                _fileWatcher.Renamed += OnFileRenamed;
                _fileWatcher.Changed += OnFileChanged;
            }
        }
        private void OnParentRenamed(object sender, RenamedEventArgs e)
        {
            if (e.Name!.Equals(Path.GetFileName(Instance.Folder), StringComparison.OrdinalIgnoreCase))
            {
                Dispatcher.Invoke(() =>
                {
                    if (!Path.Exists(Instance.Folder) && Instance.Folder != "empty")
                    {
                        PathToBackButton.Visibility = Visibility.Collapsed;
                        missingFolderGrid.Visibility = Visibility.Visible;
                        FileItems.Clear();
                    }
                    else
                    {
                        missingFolderGrid.Visibility = Visibility.Hidden;
                        LoadFiles(Instance.Folder);
                        InitializeFileWatchers();
                    }
                });
            }
            if (e.OldName!.Equals(Path.GetFileName(Instance.Folder), StringComparison.OrdinalIgnoreCase))
            {

                Dispatcher.Invoke(() =>
                {
                    Instance.Folder = e.FullPath;
                    Instance.IsFolderMissing = false;
                    _currentFolderPath = Instance.Folder;
                    Instance.Name = Path.GetFileName(e.Name!);
                    MainWindow._controller.SaveConfig();
                    UpdateTitle();
                    PathToBackButton.Visibility = Visibility.Collapsed;
                    missingFolderGrid.Visibility = Visibility.Hidden;
                    foreach (var item in FileItems)
                    {
                        item.FullPath = item.FullPath!.Replace(@$"\{e.OldName}\", @$"\{e.Name}\");
                    }
                    InitializeFileWatchers();

                });
            }
        }
        private void OnParentChanged(object sender, FileSystemEventArgs e)
        {

            if (e.Name.Equals(Path.GetFileName(Instance.Folder), StringComparison.OrdinalIgnoreCase))
            {
                Dispatcher.Invoke(() =>
                {
                    if (!Path.Exists(Instance.Folder) && Instance.Folder != "empty")
                    {
                        PathToBackButton.Visibility = Visibility.Collapsed;
                        missingFolderGrid.Visibility = Visibility.Visible;
                        FileItems.Clear();
                    }
                    else
                    {
                        missingFolderGrid.Visibility = Visibility.Hidden;
                        LoadFiles(Instance.Folder);
                        InitializeFileWatchers();
                    }
                });
            }
        }
        private void OnFileChanged(object sender, FileSystemEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                if ((!Path.Exists(Instance.Folder) && Instance.Folder != "empty") || e.Name == Instance.Folder)
                {
                    PathToBackButton.Visibility = Visibility.Collapsed;
                    missingFolderGrid.Visibility = Visibility.Visible;
                    return;
                }
                else
                {
                    missingFolderGrid.Visibility = Visibility.Hidden;
                }
                Debug.WriteLine($"File changed: {e.ChangeType} - {e.FullPath}");
                LoadFiles(_currentFolderPath);
            });
        }
        private void OnFileRenamed(object sender, RenamedEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                Debug.WriteLine($"File renamed: {e.OldFullPath} to {e.FullPath}");
                var renamedItem = FileItems.FirstOrDefault(item => item.FullPath == e.OldFullPath);

                if (renamedItem != null)
                {
                    renamedItem.FullPath = e.FullPath;

                    string fileName = Path.GetFileName(e.FullPath);
                    Debug.WriteLine("FILENAME: " + fileName);
                    if (!renamedItem.IsFolder)
                    {
                        Debug.WriteLine("NOT FOLDER");
                        string actualExt = Path.GetExtension(fileName);
                        renamedItem.Name = Instance.ShowFileExtension || string.IsNullOrEmpty(actualExt)
                             ? fileName
                             : fileName.Substring(0, fileName.Length - actualExt.Length);
                    }
                    else
                    {
                        Debug.WriteLine("FOLDER");
                        renamedItem.Name = fileName;
                    }
                }

                SortItems();
            });
        }


        private void KeepWindowBehind()
        {
            if (_isTopmost)
            {
                return;
            }
            IntPtr HWND_BOTTOM = new IntPtr(1);
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            Interop.SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, Interop.SWP_NOREDRAW | Interop.SWP_NOACTIVATE | Interop.SWP_NOMOVE | Interop.SWP_NOSIZE);
        }
        //public void KeepWindowBehind()
        //{
        //    bool keepOnBottom = this._keepOnBottom;
        //    this._keepOnBottom = false;
        //    Interop.SetWindowPos(new WindowInteropHelper(this).Handle, 1, 0, 0, 0, 0, 19U);
        //    this._keepOnBottom = keepOnBottom;
        //}

        private void ToggleIsLocked()
        {
            Instance.IsLocked = !Instance.IsLocked;
            var interopHelper = new WindowInteropHelper(this);
            interopHelper.EnsureHandle();
            IntPtr hwnd = interopHelper.Handle;
            SetParent(hwnd, IntPtr.Zero);
            WindowChrome.SetWindowChrome(this, Instance.IsLocked ?
                new WindowChrome
                {
                    ResizeBorderThickness = new Thickness(0),
                    CaptionHeight = 0,
                    CornerRadius = new CornerRadius(0)
                } :
                new WindowChrome
                {
                    GlassFrameThickness = new Thickness(0),
                    CaptionHeight = 0,
                    ResizeBorderThickness = new Thickness(5),
                    CornerRadius = new CornerRadius(0)
                }
            );
            SetAsDesktopChild();
            HandleWindowMove(true);

            this.Width += 1;
            this.Width -= 1;
        }

        // Used by the control API (deskportals-cli). Positions and sizes are in DIPs.
        public void MoveTo(double x, double y)
        {
            Instance.PosX = x;
            Instance.PosY = y;
            AdjustPosition();
            UpdateEdgeState();
        }

        // HandleWindowMove only tracks top/bottom docking while dragging, so after a move by code the frame
        // could keep a stale "docked to the bottom" state and jump on its next resize. Set it from the new position.
        private void UpdateEdgeState()
        {
            if (_isMinimized) return;
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (!Interop.GetWindowRect(hwnd, out Interop.RECT rect)) return;
            var workingArea = Screen.FromHandle(hwnd).WorkingArea;
            _isOnTop = Math.Abs(rect.Top - workingArea.Top) <= 1;
            _isOnBottom = !_isOnTop && Math.Abs(rect.Bottom - workingArea.Bottom) <= 1;
            HandleWindowMove(false);
        }

        // recordPosition: false when MonitorService restores a location profile and places the frame itself.
        public void ResizeTo(double width, double height, bool recordPosition = true)
        {
            Instance.Width = width;
            Instance.Height = height;
            this.Width = width;
            if (!_isMinimized) this.Height = height;
            // A frame docked to the bottom moves while it resizes (WM_SIZE handler, partly deferred with
            // BeginInvoke); afterwards, record where it ended up.
            if (recordPosition) Dispatcher.BeginInvoke(new Action(SyncPositionFromWindow), DispatcherPriority.Background);
        }

        private void SyncPositionFromWindow()
        {
            var rect = MonitorService.GetRect(this);
            if (rect == null) return;
            double scale = GetDpiForWindow(new WindowInteropHelper(this).Handle) / 96.0;
            double x = rect.X / scale, y = rect.Y / scale;
            if (Math.Abs(x - Instance.PosX) < 1 && Math.Abs(y - Instance.PosY) < 1) return;
            Instance.PosX = x;
            Instance.PosY = y;
            // A parked frame keeps its assignment and offset: only a move by hand reassigns it.
            if (!Instance.Parked) MainWindow._controller.Monitors.AssignFromPosition(this);
        }

        public void SetLocked(bool locked)
        {
            if (Instance.IsLocked != locked) ToggleIsLocked();
        }

        public void SetMinimized(bool minimized)
        {
            if (_isMinimized != minimized) Minimize_MouseLeftButtonDown(null!, null!);
        }

        public async void LoadFiles(string path)
        {
            loadFilesCancellationToken.Cancel();
            loadFilesCancellationToken.Dispose();
            loadFilesCancellationToken = new CancellationTokenSource();
            CancellationToken loadFiles_cts = loadFilesCancellationToken.Token;
            try
            {
                if (!Directory.Exists(path))
                {
                    return;
                }

                var fileEntries = await Task.Run(() =>
                {
                    if (loadFiles_cts.IsCancellationRequested)
                    {
                        return new List<FileSystemInfo>();
                    }
                    var dirInfo = new DirectoryInfo(path);
                    var files = dirInfo.GetFiles();
                    var directories = dirInfo.GetDirectories();
                    _folderCount = directories.Count();
                    _fileCount = dirInfo.GetFiles().Count().ToString();
                    _folderSize = !Instance.CheckFolderSize ? "" : Task.Run(() => BytesToStringAsync(dirInfo.EnumerateFiles("*", SearchOption.AllDirectories).Sum(file => file.Length))).Result; var filteredFiles = files.Cast<FileSystemInfo>()
                                .Concat(directories)
                                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                                .ToList();
                    if (!Instance.ShowHiddenFiles)
                        filteredFiles = filteredFiles.Where(entry => !entry.Attributes.HasFlag(FileAttributes.Hidden)).ToList();
                    if (Instance.FileFilterRegex != null)
                    {
                        var regex = new Regex(Instance.FileFilterRegex);
                        filteredFiles = filteredFiles.Where(entry => regex.IsMatch(entry.Name)).ToList();
                    }
                    return filteredFiles;
                }, loadFiles_cts);

                if (loadFiles_cts.IsCancellationRequested)
                {
                    return;
                }
                if (Instance.LastAccesedToFirstRow)
                {
                    var wrapPanel = FindParentOrChild<WrapPanel>(FileWrapPanel);
                    if (wrapPanel != null)
                    {
                        double itemWidth = wrapPanel.ItemWidth;
                        ItemPerRow = (int)((this.Width) / itemWidth);
                    }
                    _previousItemPerRow = ItemPerRow;
                }
                fileEntries = await SortFileItemsToList(fileEntries, (int)Instance.SortBy, Instance.FolderOrder);

                if (Instance.EnableCustomItemsOrder)
                {
                    SortCustomOrder(fileEntries, Instance.CustomOrderFiles);
                }
                if (Instance.LastAccesedToFirstRow)
                {
                    FirstRowByLastAccessed(fileEntries, Instance.LastAccessedFiles, ItemPerRow);
                }
                var fileNames = new HashSet<string>(fileEntries.Select(f => f.Name));


                await Dispatcher.InvokeAsync(async () =>
                {
                    if (loadFiles_cts.IsCancellationRequested)
                    {
                        return;
                    }
                    for (int i = FileItems.Count - 1; i >= 0; i--)  // Remove item that no longer exist
                    {
                        if (loadFiles_cts.IsCancellationRequested)
                        {
                            return;
                        }
                        if (!fileNames.Contains(Path.GetFileName(FileItems[i].FullPath!)))
                        {
                            FileItems.RemoveAt(i);
                        }
                    }

                    foreach (var entry in fileEntries)
                    {
                        if (loadFiles_cts.IsCancellationRequested)
                        {
                            return;
                        }

                        var existingItem = FileItems.FirstOrDefault(item => item.FullPath == entry.FullName);

                        long size = 0;
                        if (entry is FileInfo fileInfo)
                            size = fileInfo.Length;
                        else if (entry is DirectoryInfo directoryInfo && Instance.CheckFolderSize)
                            size = await Task.Run(() => GetDirectorySize(directoryInfo, loadFiles_cts));
                        size = size > int.MaxValue ? int.MaxValue : size;

                        string displaySize = entry is FileInfo ? await BytesToStringAsync(size)
                                                               : Instance.CheckFolderSize ? await BytesToStringAsync(size)
                                                                                          : "";
                        var thumbnail = await GetThumbnailAsync(entry.FullName);
                        bool isFile = entry is FileInfo;
                        string actualExt = isFile ? Path.GetExtension(entry.Name) : string.Empty;
                        if (existingItem == null)
                        {
                            if (!string.IsNullOrEmpty(Instance.FileFilterHideRegex) &&
                                new Regex(Instance.FileFilterHideRegex).IsMatch(entry.Name))
                            {
                                continue;
                            }

                            FileItems.Add(new FileItem
                            {
                                Name = Instance.ShowFileExtension || string.IsNullOrEmpty(actualExt)
                                    ? entry.Name
                                    : entry.Name.Substring(0, entry.Name.Length - actualExt.Length),
                                FullPath = entry.FullName,
                                IsFolder = !isFile,
                                DateModified = entry.LastWriteTime,
                                DateCreated = entry.CreationTime,
                                FileType = isFile ? actualExt : string.Empty,
                                ItemSize = (int)size,
                                DisplaySize = displaySize,
                                Thumbnail = thumbnail
                            });
                        }
                        else
                        {
                            existingItem.Name = Instance.ShowFileExtension || string.IsNullOrEmpty(actualExt)
                                    ? entry.Name
                                    : entry.Name.Substring(0, entry.Name.Length - actualExt.Length);
                            existingItem.FullPath = entry.FullName;
                            existingItem.IsFolder = string.IsNullOrEmpty(Path.GetExtension(entry.FullName));
                            existingItem.DateModified = entry.LastWriteTime;
                            existingItem.DateCreated = entry.CreationTime;
                            existingItem.FileType = entry is FileInfo ? entry.Extension : string.Empty;
                            existingItem.ItemSize = (int)size;
                            existingItem.DisplaySize = displaySize;
                            existingItem.Thumbnail = thumbnail;
                        }
                    }
                    var sortedList = FileItems.ToList();

                    FileItems.Clear();
                    foreach (var fileItem in sortedList)
                    {
                        if (Instance.FileFilterHideRegex != null && Instance.FileFilterHideRegex != ""
                          && new Regex(Instance.FileFilterHideRegex).IsMatch(fileItem.Name))
                        {
                            continue;
                        }
                        FileItems.Add(fileItem);
                    }
                    if (Instance.EnableCustomItemsOrder)
                    {
                        SortCustomOrderOc(FileItems, Instance.CustomOrderFiles);
                    }
                    if (Instance.LastAccesedToFirstRow)
                    {
                        FirstRowByLastAccessed(FileItems, Instance.LastAccessedFiles, ItemPerRow);
                    }
                    _lastUpdated = DateTime.Now;
                    int hiddenCount = Int32.Parse(_fileCount) - (FileItems.Count - _folderCount);
                    if (hiddenCount > 0)
                    {
                        _fileCount += $" ({hiddenCount} hidden)";
                    }
                    SortItems();
                    Debug.WriteLine("LOADEDDDDDDDD");
                });
            }
            catch (OperationCanceledException)
            {
                Debug.WriteLine("LoadFiles was canceled.");
            }
        }
        public void TitleBarIconsFadeAnimation(bool show)
        {
            Storyboard fadeIn = (Storyboard)this.Resources["FadeIn_titleBarIcons_Storyboard"];
            Storyboard fadeOut = (Storyboard)this.Resources["FadeOut_titleBarIcons_Storyboard"];

            if (show)
            {
                fadeIn.Begin();
            }
            else
            {
                fadeOut.Completed += (s, e) =>
                {
                    fadeOut.Completed -= (s, e) => { }; // cleanup
                };
                fadeOut.Begin();
            }
        }
        public void SortItems()
        {
            var sortedList = SortFileItems(FileItems, (int)Instance.SortBy, Instance.FolderOrder);

            if (Instance.EnableCustomItemsOrder)
            {
                SortCustomOrderOc(sortedList, Instance.CustomOrderFiles);
            }
            if (Instance.LastAccesedToFirstRow)
            {
                FirstRowByLastAccessed(sortedList, Instance.LastAccessedFiles, ItemPerRow);
            }
            FileItems.Clear();
            foreach (var fileItem in sortedList)
            {
                FileItems.Add(fileItem);
            }
        }
        private void FileListView_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _canAutoClose = false;
            if (sender is not ListView listView)
                return;
            var point = e.GetPosition(listView);
            var element = listView.InputHitTest(point) as DependencyObject;
            while (element != null && element is not ListViewItem)
            {
                element = VisualTreeHelper.GetParent(element);
            }
            if (element is ListViewItem item && item.DataContext is FileItem clickedItem)
            {
                _focusItem = clickedItem;
                if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                {
                    _anchorItem = clickedItem;
                }
                if (e.LeftButton == MouseButtonState.Pressed && e.ClickCount == 1 && Keyboard.Modifiers == ModifierKeys.None
                    && clickedItem.IsSelected && SelectedFileItems().Count > 1)
                {
                    // Keep the selection so it can be dragged; a click without a drag selects just this row.
                    e.Handled = true;
                    var start = System.Windows.Forms.Cursor.Position;
                    DragDrop.DoDragDrop(listView, new DataObject(DataFormats.FileDrop, DragPaths(clickedItem)), DragDropEffects.Copy | DragDropEffects.Move);
                    if (!MovedPastDragDistance(start))
                    {
                        SelectItems(new List<FileItem> { clickedItem });
                    }
                }
                else if (e.LeftButton == MouseButtonState.Pressed && e.ClickCount != 2)
                {
                    DataObject data = new DataObject(DataFormats.FileDrop, new string[] { clickedItem.FullPath! });
                    Task.Run(() =>
                    {
                        Thread.Sleep(5);
                        Application.Current.Dispatcher.Invoke(() =>
                        {
                            DragDrop.DoDragDrop(listView, data, DragDropEffects.Copy | DragDropEffects.Move);
                        });
                    });
                }
            }
        }
        // Folders always open inside the frame (decision 2026-11-18), in grid and details view.
        private void OpenFolderInFrame(string path)
        {
            _currentFolderPath = path;
            PathToBackButton.Visibility = _currentFolderPath == Instance.Folder
                ? Visibility.Collapsed : Visibility.Visible;
            Search.Margin = PathToBackButton.Visibility == Visibility.Visible ?
                            new Thickness(PathToBackButton.Width + 4, 0, 0, 0) : new Thickness(0, 0, 0, 0);
            InitializeFileWatchers();
            FileItems.Clear();
            LoadFiles(path);
            UpdateTitle();
        }

        /// <summary>
        /// Shows the name of the folder the frame is showing, so the title follows opening a subfolder, going back
        /// and renames (decision 2026-11-18). At the frame's own folder a custom title (Frame Settings) still wins;
        /// a file frame keeps its name, since its folder is an internal shortcuts folder.
        /// </summary>
        public void UpdateTitle()
        {
            string current = (string.IsNullOrEmpty(_currentFolderPath) ? Instance.Folder : _currentFolderPath) ?? "";
            bool atRoot = string.Equals(current.TrimEnd('\\'), (Instance.Folder ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            if (!atRoot)
            {
                title.Text = Path.GetFileName(current.TrimEnd('\\'));
            }
            else if (!string.IsNullOrEmpty(Instance.TitleText))
            {
                title.Text = Instance.TitleText;
            }
            else
            {
                title.Text = Instance.IsShortcutsOnly || string.IsNullOrEmpty(Instance.Folder)
                    ? Instance.Name
                    : Path.GetFileName(Instance.Folder.TrimEnd('\\'));
            }
        }
        private void FileListView_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is not ListView listView)
                return;
            var point = e.GetPosition(listView);
            var element = listView.InputHitTest(point) as DependencyObject;
            while (element != null && element is not ListViewItem)
            {
                element = VisualTreeHelper.GetParent(element);
            }
            if (element is ListViewItem item && item.DataContext is FileItem clickedItem)
            {
                try
                {
                    if (clickedItem.IsFolder)
                    {
                        OpenFolderInFrame(clickedItem.FullPath!);
                    }
                    else
                    {
                        Process.Start(new ProcessStartInfo(clickedItem.FullPath!) { UseShellExecute = true });
                    }
                }
                catch
                {
                }
            }
        }
        private void FileListView_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            _canAutoClose = false;
            if (sender is not ListView listView)
                return;
            var point = e.GetPosition(listView);
            var element = listView.InputHitTest(point) as DependencyObject;
            while (element != null && element is not ListViewItem)
            {
                element = VisualTreeHelper.GetParent(element);
            }
            if (element is ListViewItem item && item.DataContext is FileItem clickedFileItem)
            {
                var windowHelper = new WindowInteropHelper(this);
                // The menu is for the whole selection when the clicked row is part of it (decision 2026-11-19).
                var items = clickedFileItem.IsSelected ? SelectedFileItems() : new List<FileItem>();
                if (items.Count == 0) items.Add(clickedFileItem);
                FileInfo[] files = items.Select(i => new FileInfo(i.FullPath!)).ToArray();
                Point cursorPosition = System.Windows.Forms.Cursor.Position;
                System.Windows.Point wpfPoint = new System.Windows.Point(cursorPosition.X, cursorPosition.Y);
                Point drawingPoint = new Point((int)wpfPoint.X, (int)wpfPoint.Y);
                _contextMenuIsOpen = true;
                scm.ContextMenuClosed += () =>
                {
                    _contextMenuIsOpen = false;
                };
                scm.ShowContextMenu(windowHelper.Handle, files, drawingPoint, items.Count > 1 || clickedFileItem.FullPath! == _currentFolderPath);
            }
        }
        private void MoveItemToPosition()
        {
            if (_itemUnderCursor == null || _draggedItem == null)
            {
                return;
            }
            _canChangeItemPosition = false;
            if (_draggedItem != _itemUnderCursor)
            {
                try
                {
                    int fromIndex = FileItems.IndexOf(_draggedItem);
                    int toIndex = FileItems.IndexOf(_itemUnderCursor);
                    FileItems.Move(fromIndex, toIndex);
                    _itemUnderCursor.IsMoveBarVisible = false;
                    _draggedItem.IsSelected = false;
                    _itemUnderCursor.Background = Brushes.Transparent;
                    AddToCustomOrder(_draggedItem.FullPath!, toIndex);
                }
                catch
                {
                    Debug.WriteLine("Failed to swap items");
                }
            }
        }
        private void AddToCustomOrder(string path, int index)
        {
            var fileId = GetFileId(path).ToString();
            var newList = new List<Tuple<string, string>>(Instance.CustomOrderFiles);
            newList.RemoveAll(t => t.Item1 == fileId);
            newList.Add(new Tuple<string, string>(fileId, index.ToString()));
            Instance.CustomOrderFiles = newList;
        }

        private void Window_Drop(object sender, DragEventArgs e)
        {
            _dragdropIntoFolder = false;
            _canAutoClose = false;
            Task.Run(async () =>
            {
                Thread.Sleep(300);
                _canAutoClose = true;
            });
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                if (_canChangeItemPosition)
                {
                    MoveItemToPosition();
                    return;
                }
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                // A folder frame takes drops by Explorer's rules (decision 2026-11-19). Empty, File and
                // missing-folder frames keep their own handling below.
                if (IsExplorerDropTarget())
                {
                    e.Effects = DropWithExplorerRules(files, e.KeyStates, e.AllowedEffects);
                    e.Handled = true;
                    _rightDrag = false;
                    return;
                }
                foreach (var file in files)
                {
                    string destinationPath = Path.Combine(_currentFolderPath, Path.GetFileName(file));
                    if (Path.GetDirectoryName(file) == _currentFolderPath &&
                        _dragdropIntoFolder &&
                        string.IsNullOrEmpty(_currentFolderPath) &&
                        _currentFolderPath == "empty")
                    {
                        Debug.WriteLine("Dropped into invalid path, returning.");
                        return;
                    }
                    try
                    {
                        if (Directory.Exists(file))
                        {

                            Debug.WriteLine("Folder detected: " + file);
                            if (_currentFolderPath == "empty")
                            {
                                _currentFolderPath = file;
                                title.Text = Path.GetFileName(_currentFolderPath);
                                Instance.Folder = file;
                                Instance.Name = Path.GetFileName(_currentFolderPath);
                                MainWindow._controller.SaveConfig();
                                LoadFiles(_currentFolderPath);
                                DataContext = this;
                                InitializeFileWatchers();
                                showFolder.Visibility = Visibility.Visible;
                                addFolder.Visibility = Visibility.Hidden;

                            }

                            if (!Instance.IsShortcutsOnly)
                            {
                                Directory.Move(file,
                                  !string.IsNullOrEmpty(_dropIntoFolderPath)
                                      ? Path.Combine(_dropIntoFolderPath, Path.GetFileName(destinationPath))
                                      : destinationPath);
                            }
                            else
                            {
                                CreateShortcut(file, _currentFolderPath);
                            }
                        }
                        else
                        {
                            Debug.WriteLine("File detected: " + file);
                            if (!Instance.IsShortcutsOnly)
                            {
                                File.Move(file,
                                    !string.IsNullOrEmpty(_dropIntoFolderPath)
                                        ? Path.Combine(_dropIntoFolderPath, Path.GetFileName(destinationPath))
                                        : destinationPath);
                            }
                            else
                            {
                                CreateShortcut(file, _currentFolderPath);

                            }

                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine("Error moving file: " + ex.Message);
                        if (!Path.Exists(Instance.Folder) && Instance.Folder != "empty")
                        {
                            PathToBackButton.Visibility = Visibility.Collapsed;
                            missingFolderGrid.Visibility = Visibility.Visible;
                            FileItems.Clear();
                        }
                        if (addFolder.Visibility == Visibility.Visible)
                        {

                            Instance.Folder = Path.Combine(
                                InstanceController.ShortcutsFolder,
                                Guid.NewGuid().ToString()
                            );
                            _currentFolderPath = Instance.Folder;
                            Directory.CreateDirectory(Instance.Folder);
                            Instance.IsShortcutsOnly = true;
                            Instance.ShowShortcutArrow = false;
                            CreateShortcut(file, _currentFolderPath);

                            title.Text = "File frame";
                            Instance.TitleText = "File frame";
                            Instance.Name = Path.GetFileName(Instance.Folder);
                            MainWindow._controller.SaveConfig();
                            LoadFiles(_currentFolderPath);
                            DataContext = this;
                            InitializeFileWatchers();
                            showFolder.Visibility = Visibility.Visible;
                            addFolder.Visibility = Visibility.Hidden;

                        }
                    }
                }
            }
        }


        // ---- Drops by Explorer's rules (decision 2026-11-19) ----

        private bool _rightDrag;

        private bool IsExplorerDropTarget() =>
            _currentFolderPath != "empty" && !Instance.IsShortcutsOnly && Directory.Exists(_currentFolderPath);

        private string DropFolder() =>
            string.IsNullOrEmpty(_dropIntoFolderPath) ? _currentFolderPath : _dropIntoFolderPath.TrimEnd('\\');

        /// <summary>Shows the drop's effect in the cursor: move or copy by Explorer's rules.</summary>
        private void Window_DragOver(object sender, DragEventArgs e)
        {
            if (_canChangeItemPosition || !e.Data.GetDataPresent(DataFormats.FileDrop) || !IsExplorerDropTarget()) return;
            _rightDrag = (e.KeyStates & DragDropKeyStates.RightMouseButton) != 0;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            string dest = DropFolder();
            var effect = IntoItself(files, dest) ? DragDropEffects.None : DropEffect(files, dest, e.KeyStates);
            e.Effects = (effect & e.AllowedEffects) != 0 ? effect : effect == DragDropEffects.None ? DragDropEffects.None : e.AllowedEffects & (DragDropEffects.Copy | DragDropEffects.Move);
            e.Handled = true;
        }

        /// <summary>
        /// Explorer's rules: Alt (or Ctrl+Shift) makes shortcuts, Ctrl copies, Shift moves; otherwise a move on the
        /// same drive and a copy to another drive.
        /// </summary>
        private static DragDropEffects DropEffect(string[] files, string dest, DragDropKeyStates keys)
        {
            bool ctrl = (keys & DragDropKeyStates.ControlKey) != 0;
            bool shift = (keys & DragDropKeyStates.ShiftKey) != 0;
            bool alt = (keys & DragDropKeyStates.AltKey) != 0;
            if (alt || (ctrl && shift)) return DragDropEffects.Link;
            if (ctrl) return DragDropEffects.Copy;
            if (shift) return DragDropEffects.Move;
            bool sameDrive = files.All(f => string.Equals(Path.GetPathRoot(f), Path.GetPathRoot(dest), StringComparison.OrdinalIgnoreCase));
            return sameDrive ? DragDropEffects.Move : DragDropEffects.Copy;
        }

        // A folder cannot go into itself or one of its subfolders.
        private static bool IntoItself(string[] files, string dest) =>
            files.Any(f => string.Equals(f.TrimEnd('\\'), dest.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                || dest.StartsWith(f.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));

        private DragDropEffects DropWithExplorerRules(string[] files, DragDropKeyStates keys, DragDropEffects allowed)
        {
            string dest = DropFolder();
            if (IntoItself(files, dest)) return DragDropEffects.None;
            var effect = DropEffect(files, dest, keys);
            if (_rightDrag)
            {
                effect = AskDropEffect();
            }
            try
            {
                switch (effect)
                {
                    case DragDropEffects.Link:
                        ShortcutsWithUndo(files, dest);
                        return DragDropEffects.Link & allowed;
                    case DragDropEffects.Copy:
                        // The shell does the work (progress, conflict dialog); the frame's undo reverses it.
                        return TransferWithUndo(files, dest, move: false) ? DragDropEffects.Copy & allowed : DragDropEffects.None;
                    case DragDropEffects.Move:
                        // The frame moved the files itself: report no effect, so the drag source never deletes
                        // anything (an optimized move; a skipped conflict leaves the source file in place).
                        TransferWithUndo(files, dest, move: true);
                        return DragDropEffects.None;
                }
            }
            catch (Exception ex)
            {
                MainWindow._controller.Errors.Add($"Drop into frame {Instance.Name} failed: {ex.Message}");
            }
            return DragDropEffects.None;
        }

        /// <summary>A right-drag asks what to do, as Explorer's menu does.</summary>
        private DragDropEffects AskDropEffect()
        {
            var chosen = DragDropEffects.None;
            _contextMenuIsOpen = true;
            try
            {
                using var menu = new NativeMenu();
                menu.Add("Copy here", () => chosen = DragDropEffects.Copy);
                menu.Add("Move here", () => chosen = DragDropEffects.Move);
                menu.Add("Create shortcuts here", () => chosen = DragDropEffects.Link);
                menu.AddSeparator();
                menu.Add("Cancel", () => { });
                menu.Show(new WindowInteropHelper(this).Handle);
            }
            finally
            {
                _contextMenuIsOpen = false;
            }
            return chosen;
        }

        string CreateShortcut(string filePath, string shortcutFolder = null)
        {
            if (Path.GetExtension(filePath) == ".url")
            {
                string copy = Path.Combine(shortcutFolder, Path.GetFileName(filePath));
                File.Copy(filePath, copy);
                return copy;
            }
            string folder = !string.IsNullOrEmpty(shortcutFolder) ? shortcutFolder : Path.GetDirectoryName(filePath);
            string shortcutPath = Path.Combine(folder, Path.GetFileNameWithoutExtension(filePath) + ".lnk");

            // Late-bound WScript.Shell: a COMReference needs full MSBuild, so "dotnet build" could not build the app.
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic shortcut = shell.CreateShortcut(shortcutPath);

            shortcut.TargetPath = filePath;
            shortcut.WorkingDirectory = Path.GetDirectoryName(filePath);
            try
            {
                shortcut.Description = Path.GetFileName(filePath);
            }
            catch
            {
            }
            shortcut.Save();
            return shortcutPath;
        }

        private void FileItem_LeftMouseButtonDown(object sender, MouseButtonEventArgs e)
        {
            var clickedFileItem = (sender as Border)?.DataContext as FileItem;
            bool ctrlDown = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool shiftDown = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 && (Keyboard.Modifiers & ModifierKeys.Alt) == 0;
            // A plain click on an item of a multi-selection keeps the selection so it can be dragged; a click
            // without a drag then selects just that item, as in Explorer (decision 2026-11-19).
            bool keepForDrag = false;

            if (clickedFileItem != null)
            {
                _focusItem = clickedFileItem;
                if (shiftDown)
                {
                    // Shift selects from the anchor (the last plain or Ctrl click) to here, as in Explorer.
                    var items = VisibleItems();
                    int clicked = items.IndexOf(clickedFileItem);
                    int anchor = _anchorItem != null ? items.IndexOf(_anchorItem) : -1;
                    if (anchor < 0)
                    {
                        anchor = clicked;
                        _anchorItem = clickedFileItem;
                    }
                    if (clicked >= 0) SelectItems(items.GetRange(Math.Min(anchor, clicked), Math.Abs(anchor - clicked) + 1));
                }
                else
                {
                    _anchorItem = clickedFileItem;
                    if (ctrlDown)
                    {
                        clickedFileItem.IsSelected = !clickedFileItem.IsSelected;
                        if (clickedFileItem.IsSelected)
                        {
                            if (!_selectedItems.Contains(clickedFileItem)) _selectedItems.Add(clickedFileItem);
                        }
                        else
                        {
                            _selectedItems.Remove(clickedFileItem);
                        }
                    }
                    else if (clickedFileItem.IsSelected && e.ClickCount == 1 && SelectedFileItems().Count > 1)
                    {
                        keepForDrag = true;
                    }
                    else if (_contextMenuIsOpen)
                    {
                        clickedFileItem.IsSelected = true;
                    }
                    else
                    {
                        SelectItems(new List<FileItem> { clickedFileItem });
                    }
                }
            }
            if (e.ClickCount == 2 && sender is Border border && border.DataContext is FileItem clickedItem)
            {
                try
                {
                    if (clickedItem.IsFolder)
                    {
                        OpenFolderInFrame(clickedItem.FullPath!);
                    }
                    else
                    {
                        Process.Start(new ProcessStartInfo(clickedItem.FullPath!) { UseShellExecute = true });
                    }
                    if (Instance.LastAccesedToFirstRow)
                    {
                        var fileId = GetFileId(clickedFileItem.FullPath!).ToString();
                        var newList = new List<string>(Instance.LastAccessedFiles);
                        newList.Remove(fileId);
                        newList.Insert(0, fileId);
                        Instance.LastAccessedFiles = newList;
                        var wrapPanel = FindParentOrChild<WrapPanel>(FileWrapPanel);
                        if (wrapPanel != null)
                        {
                            double itemWidth = wrapPanel.ItemWidth;
                            ItemPerRow = (int)((this.Width) / itemWidth);
                        }
                        FirstRowByLastAccessed(FileItems, Instance.LastAccessedFiles, ItemPerRow);
                    }
                }
                catch //(Exception ex)
                {
                    //  MessageBox.Show($"Error opening file: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            else if (!ctrlDown && e.LeftButton == MouseButtonState.Pressed && sender is Border dragBorder)
            {
                if (dragBorder.DataContext is FileItem fileItem)
                {
                    _isDragging = true;
                    var start = System.Windows.Forms.Cursor.Position;
                    DataObject data = new DataObject(DataFormats.FileDrop, DragPaths(fileItem));
                    DragDrop.DoDragDrop(dragBorder, data, DragDropEffects.Copy | DragDropEffects.Move);
                    if (keepForDrag && !MovedPastDragDistance(start))
                    {
                        SelectItems(new List<FileItem> { fileItem });
                    }
                }
            }
        }

        // Drag-out carries the whole selection when the dragged item is part of it (decision 2026-11-19).
        private string[] DragPaths(FileItem item) =>
            item.IsSelected ? SelectedFileItems().Select(i => i.FullPath!).ToArray() : new[] { item.FullPath! };

        private static bool MovedPastDragDistance(Point start)
        {
            var end = System.Windows.Forms.Cursor.Position;
            return Math.Abs(end.X - start.X) >= SystemParameters.MinimumHorizontalDragDistance
                || Math.Abs(end.Y - start.Y) >= SystemParameters.MinimumVerticalDragDistance;
        }


        private void FileItem_RightClick(object sender, MouseButtonEventArgs e)
        {
            _canAutoClose = false;
            var clickedFileItem = (sender as Border)?.DataContext as FileItem;

            // Right-clicking an unselected item selects just it; on a selected one the menu is for the whole
            // selection, as in Explorer (decision 2026-11-19).
            if (clickedFileItem != null && !clickedFileItem.IsSelected)
            {
                SelectItems(new List<FileItem> { clickedFileItem });
                _anchorItem = _focusItem = clickedFileItem;
            }

            if (sender is Border border && border.DataContext is FileItem clickedItem)
            {
                var windowHelper = new WindowInteropHelper(this);


                FileInfo[] files = new FileInfo[1];
                files[0] = new FileInfo(clickedItem.FullPath!);

                Point cursorPosition = System.Windows.Forms.Cursor.Position;
                System.Windows.Point wpfPoint = new System.Windows.Point(cursorPosition.X, cursorPosition.Y);
                Point drawingPoint = new Point((int)wpfPoint.X, (int)wpfPoint.Y);
                _contextMenuIsOpen = true;
                Action renameHandler = null;
                // The selection stays after the menu closes, as in Explorer (decision 2026-11-19).
                scm.ContextMenuClosed += () =>
                {
                    _contextMenuIsOpen = false;
                };
                renameHandler = () =>
                {
                    if (clickedFileItem != null)
                    {
                        StartRename(clickedFileItem);
                        scm.ContextMenuRenameSelected -= renameHandler;
                    }
                };
                scm.ContextMenuRenameSelected += renameHandler;
                if (clickedFileItem != null)
                {
                    if (_selectedItems.Count > 0 && _selectedItems.Contains(clickedItem))
                    {
                        files = _selectedItems.Where(item => item.IsSelected).Select(item => new FileInfo(item.FullPath!)).ToArray();
                    }
                    else
                    {
                        _selectedItems.Clear();
                    }
                    if (_itemCurrentlyRenaming != null)
                    {
                        _itemCurrentlyRenaming.IsRenaming = false;
                    }
                    if (_selectedItems.Count > 1)
                    {
                        scm.ShowContextMenu(windowHelper.Handle, files, drawingPoint, true);
                    }
                    else
                    {
                        scm.ShowContextMenu(windowHelper.Handle, files, drawingPoint, (clickedFileItem!.FullPath == _currentFolderPath));
                    }
                }
            }
        }

        private void Window_DragLeave(object sender, DragEventArgs e)
        {
            if (_isMinimized)
            {
                AnimateWindowHeight(titleBar.Height, Instance.AnimationSpeed);
            }
            if (!IsCursorWithinWindowBounds() && !_isDragging)
            {
                AnimateActiveColor(Instance.AnimationSpeed);
                if (Instance.HideTitleBarIconsWhenInactive)
                {
                    TitleBarIconsFadeAnimation(true);
                }
            }
            AnimateWindowOpacity(Instance.IdleOpacity, Instance.AnimationSpeed);
            _dragdropIntoFolder = false;
        }
        private void Window_DragEnter(object sender, DragEventArgs e)
        {
            if (!_mouseIsOver && IsCursorWithinWindowBounds())
            {
                AnimateActiveColor(Instance.AnimationSpeed);
                if (Instance.HideTitleBarIconsWhenInactive)
                {
                    TitleBarIconsFadeAnimation(true);
                }
            }
            AnimateWindowHeight(Instance.Height, Instance.AnimationSpeed); AnimateWindowOpacity(1, Instance.AnimationSpeed);
            var sourceElement = e.OriginalSource as DependencyObject;
            var currentBorder = new Border();
            if (showFolderInGrid.Visibility == Visibility.Visible)
            {
                currentBorder = sourceElement as Border ?? FindParentOrChild<Border>(sourceElement);
            }
            else
            {
                currentBorder = sourceElement as Border ?? FindParent<Border>(sourceElement);
            }
            _dragdropIntoFolder = true;
            if (currentBorder != _lastBorder)
            {
                if (_lastBorder != null)
                {
                    // _isDragging = true;
                    FileItem_MouseLeave(_lastBorder, null);
                }
                _lastBorder = currentBorder;
            }
            if (currentBorder != null)
            {
                FileItem_MouseEnter(currentBorder, null);
            }
        }
        private T? FindParentOrChild<T>(DependencyObject element) where T : DependencyObject
        {
            if (element is T targetElement) return targetElement;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            {
                var child = VisualTreeHelper.GetChild(element, i);
                if (child is T childElement) return childElement;

                var nestedChild = FindParentOrChild<T>(child);
                if (nestedChild != null) return nestedChild;
            }
            return FindParent<T>(element);
        }

        private T? FindParent<T>(DependencyObject child) where T : DependencyObject
        {
            DependencyObject parent = VisualTreeHelper.GetParent(child);
            while (parent != null && !(parent is T))
            {
                parent = VisualTreeHelper.GetParent(parent);
            }
            return parent as T;
        }
        private void ListViewItem_Selected(object sender, RoutedEventArgs e)
        {
            if (sender is ListViewItem item && item.DataContext is FileItem fileItem)
            {
                fileItem.IsSelected = true;
            }
        }
        private void ListViewItem_Unselected(object sender, RoutedEventArgs e)
        {
            if (sender is ListViewItem item && item.DataContext is FileItem fileItem)
            {
                fileItem.IsSelected = false;
                var sourceElement = e.OriginalSource as DependencyObject;
                var currentBorder = sourceElement as Border ?? FindParentOrChild<Border>(sourceElement);
                if (currentBorder != null) currentBorder.Background = Brushes.Transparent;
            }
        }
        private void ListViewItem_MouseEnter(object sender, MouseEventArgs e)
        {
            _dropIntoFolderPath = "";

            if (sender is ListViewItem item && item.DataContext is FileItem fileItem)
            {
                _itemUnderCursor = fileItem;
                var sourceElement = e.OriginalSource as DependencyObject;
                var currentBorder = sourceElement as Border ?? FindParentOrChild<Border>(sourceElement);

                if (currentBorder != null)
                {
                    if (!fileItem.IsSelected)
                    {
                        currentBorder.Background = FileItem.HoverBrush;
                    }
                }
            }
        }
        private void ListViewItem_MouseLeave(object sender, MouseEventArgs e)
        {
            _dropIntoFolderPath = "";
            if (sender is ListViewItem item && item.DataContext is FileItem fileItem)
            {
                _itemUnderCursor = null;
                if (!_isRenamingFromContextMenu)
                {
                    fileItem.IsRenaming = false;
                    _isRenaming = false;
                }
                if (Instance.ShowInGrid)
                {
                    Keyboard.ClearFocus(); // Remove focus border
                }
                var sourceElement = e.OriginalSource as DependencyObject;
                var currentBorder = sourceElement as Border ?? FindParentOrChild<Border>(sourceElement);

                if (currentBorder != null)
                {
                    if (!fileItem.IsSelected)
                    {
                        currentBorder.Background = Brushes.Transparent;
                    }
                }
            }
        }
        private void FileItem_MouseEnter(object sender, MouseEventArgs? e)
        {
            if (sender is Border border && border.DataContext is FileItem fileItem)
            {
                _itemUnderCursor = fileItem;
                _canChangeItemPosition = false; // Alt + drag reordering was removed (decision 2026-11-18)

                if (_canChangeItemPosition && _isDragging && !fileItem.IsSelected)
                {
                    fileItem.Background = (fileItem.IsSelected ? FileItem.SelectedHoverBrush : FileItem.HoverBrush);

                    fileItem.IsMoveBarVisible = true;
                }
                else
                {
                    fileItem.IsMoveBarVisible = false;
                }
                if (_dragdropIntoFolder && fileItem.IsFolder && !_canChangeItemPosition)
                {
                    _dropIntoFolderPath = fileItem.FullPath + "\\";
                    if (showFolderInGrid.Visibility == Visibility.Visible)
                    {
                        border.Background = FileItem.HoverBrush;
                    }
                    else
                    {
                        fileItem.Background = (fileItem.IsSelected ? FileItem.SelectedHoverBrush : FileItem.HoverBrush);
                    }
                }
                else if (!_dragdropIntoFolder)
                {
                    if (showFolderInGrid.Visibility == Visibility.Visible)
                    {
                        border.Background = fileItem.IsSelected ? FileItem.HoverBrush : Brushes.Transparent;
                    }
                    else
                    {
                        fileItem.Background = (fileItem.IsSelected ? FileItem.SelectedHoverBrush : FileItem.HoverBrush);
                    }
                }
                if (showFolderInGrid.Visibility == Visibility.Visible && !fileItem.IsSelected && fileItem.IsFolder)
                {
                    border.Background = (fileItem.IsSelected ? FileItem.SelectedHoverBrush : FileItem.HoverBrush);
                }
            }
        }

        private void FileItem_MouseLeave(object sender, MouseEventArgs? e)
        {
            if (sender is Border border && border.DataContext is FileItem fileItem)
            {
                _itemUnderCursor = null;
                if (!_isRenamingFromContextMenu)
                {
                    fileItem.IsRenaming = false;
                    _isRenaming = false;
                }
                fileItem.IsMoveBarVisible = false;
                _dropIntoFolderPath = "";
                if (!fileItem.IsSelected)
                {
                    fileItem.Background = fileItem.IsSelected ? FileItem.SelectedBrush : Brushes.Transparent;
                }
                else
                {
                    fileItem.Background = FileItem.SelectedBrush;
                }
                if (showFolderInGrid.Visibility == Visibility.Visible && !fileItem.IsSelected /*&& !fileItem.IsFolder*/)
                {
                    border.Background = fileItem.IsSelected ? FileItem.HoverBrush : Brushes.Transparent;
                }
            }
        }

        public BitmapSource? GetThumbnail(string filePath, int size)
        {
            try
            {
                ShellObject shellObject = ShellObject.FromParsingName(filePath);
                ShellThumbnail shellThumbnail = shellObject.Thumbnail;
                shellThumbnail.CurrentSize = new System.Windows.Size(size, size);
                BitmapSource thumbnail = shellThumbnail.BitmapSource;
                thumbnail.Freeze();
                return thumbnail;
            }
            catch
            {
                return null;
            }
        }

        private async Task<BitmapSource?> GetThumbnailAsync(string path)
        {
            return await Task.Run(async () =>
            {
                if (string.IsNullOrWhiteSpace(path) || (!File.Exists(path) && !Directory.Exists(path)))
                {
                    Console.WriteLine("Invalid path: " + path);
                    return null;
                }
                IntPtr hBitmap = IntPtr.Zero;
                BitmapSource? thumbnail = null;
                int iconSize = (int)(Instance.IconSize * _windowsScalingFactor);
                if (Path.GetExtension(path).ToLower() == ".svg")
                {
                    try
                    {
                        thumbnail = await LoadSvgThumbnailAsync(path, iconSize);
                    }
                    catch (Exception e)
                    {
                        Debug.WriteLine(e);
                    }
                    return thumbnail;
                }
                string ext = Path.GetExtension(path).ToLowerInvariant();
                bool isLink = ext == ".lnk" || ext == ".url";

                if (isLink)
                {
                    try
                    {
                        Application.Current.Dispatcher.Invoke(() =>
                        {
                            thumbnail = GetThumbnail(path, iconSize);
                        });
                        if (Instance.ShowShortcutArrow)
                        {
                            return Application.Current.Dispatcher.Invoke(() =>
                            {
                                IntPtr[] overlayIcons = new IntPtr[1];
                                int overlayExtracted = ExtractIconEx(
                                    Environment.SystemDirectory + "\\shell32.dll",
                                    29,
                                    overlayIcons,
                                    null,
                                    1);

                                if (overlayExtracted > 0 && overlayIcons[0] != IntPtr.Zero)
                                {
                                    var overlay = Imaging.CreateBitmapSourceFromHIcon(
                                                  overlayIcons[0],
                                                  Int32Rect.Empty,
                                                  BitmapSizeOptions.FromEmptyOptions());
                                    DestroyIcon(overlayIcons[0]);

                                    var visual = new DrawingVisual();
                                    using (var dc = visual.RenderOpen())
                                    {
                                        Debug.WriteLine("iconsize: " + iconSize);
                                        double scale = iconSize / Math.Max(thumbnail.PixelWidth, thumbnail.PixelHeight);
                                        double thumbnailWidth = thumbnail.PixelWidth * scale;
                                        double thumbnailHeight = thumbnail.PixelHeight * scale;

                                        double thumbnailX = (iconSize - thumbnailWidth) / 2.0;
                                        double thumbnailY = (iconSize - thumbnailHeight) / 2.0;

                                        dc.DrawImage(
                                            thumbnail,
                                            new Rect(
                                                thumbnailX,
                                                thumbnailY,
                                                thumbnailWidth,
                                                thumbnailHeight)
                                        );
                                        double overlayScale = (iconSize < 32 ? iconSize / 32.0 : 1.0);
                                        if (_windowsScalingFactor != 1.0)
                                        {
                                            overlayScale *= (1 / _windowsScalingFactor);
                                        }
                                        if (overlayScale != 1.0)
                                        {
                                            overlay = new TransformedBitmap(overlay, new ScaleTransform(overlayScale, overlayScale));
                                            overlay.Freeze();
                                        }
                                        double overlayX = thumbnailX;
                                        double overlayY = thumbnailY + thumbnailHeight - overlay.PixelHeight;
                                        dc.DrawImage(overlay,
                                            new Rect(
                                            overlayX,
                                            overlayY,
                                            overlay.PixelWidth,
                                            overlay.PixelHeight)
                                        );
                                    }

                                    var rtb = new RenderTargetBitmap(
                                        iconSize,
                                        iconSize,
                                        thumbnail.DpiX,
                                        thumbnail.DpiY,
                                        PixelFormats.Pbgra32);
                                    rtb.Render(visual);
                                    rtb.Freeze();
                                    return rtb;
                                }
                                return thumbnail;
                            });
                        }
                        return thumbnail;
                    }
                    catch (Exception e)
                    {
                        Debug.WriteLine(e);
                    }
                }
                else
                {
                    try
                    {
                        int attempt = 0;
                        while (attempt < 3 && thumbnail == null)
                        {
                            ShellObject? shellObj = null;
                            shellObj = Directory.Exists(path) ? ShellObject.FromParsingName(path) : ShellFile.FromFilePath(path);
                            if (shellObj != null)
                            {
                                try
                                {
                                    Application.Current.Dispatcher.Invoke(() =>
                                    {
                                        thumbnail = GetThumbnail(path, iconSize);
                                    });
                                    if (thumbnail != null)
                                    {
                                        return thumbnail;
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Debug.WriteLine("Failed to fetch thumbnail:" + ex.Message);
                                }
                                finally
                                {
                                    shellObj?.Dispose();
                                }
                            }
                            attempt++;
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.WriteLine(e);
                    }
                }
                if (thumbnail != null)
                {
                    return thumbnail;
                }

                Debug.WriteLine("Failed to retrieve thumbnail after 3 attempts.");
                return null;
            });
        }



        private async Task<BitmapSource?> LoadSvgThumbnailAsync(string path, int iconSize)
        {
            try
            {
                var svgDocument = Svg.SvgDocument.Open(path);

                using (var bitmap = svgDocument.Draw(iconSize, iconSize))
                {
                    using (var ms = new MemoryStream())
                    {
                        bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        ms.Seek(0, SeekOrigin.Begin);

                        BitmapImage bitmapImage = null;
                        Application.Current.Dispatcher.Invoke(() =>
                        {
                            bitmapImage = new BitmapImage();
                            bitmapImage.BeginInit();
                            bitmapImage.StreamSource = ms;
                            bitmapImage.DecodePixelWidth = 64;
                            bitmapImage.DecodePixelHeight = 64;
                            bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                            bitmapImage.EndInit();
                        });
                        return bitmapImage;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to load SVG thumbnail: {ex.Message}");
                return null;
            }
        }
        public async Task<BitmapSource?> LoadUrlIconAsync(string path)
        {
            try
            {
                string iconFile = "";
                int iconIndex = 0;
                bool hasHttp = false;
                bool hasHttps = false;
                foreach (var line in File.ReadAllLines(path))
                {
                    // Debug.WriteLine(line);
                    if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                    {
                        iconFile = line.Substring("IconFile=".Length).Trim();
                    }
                    else if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase))
                    {
                        if (int.TryParse(line.Substring("IconIndex=".Length).Trim(), out int i))
                        {
                            iconIndex = i;
                        }
                    }
                    else if (iconFile == "")
                    {
                        if (line.StartsWith("URL=http://"))
                        {
                            hasHttp = true;
                            break;
                        }
                        else if (line.StartsWith("URL=https://"))
                        {
                            hasHttps = true;
                            break;
                        }
                    }
                }
                if (iconFile == "")
                {
                    if (hasHttp)
                    {
                        iconFile = GetDefaultBrowserPath("http");
                    }
                    else if (hasHttps)
                    {
                        iconFile = GetDefaultBrowserPath("https");
                    }
                }
                if (!string.IsNullOrEmpty(iconFile) && File.Exists(iconFile))
                {
                    return await Task.Run(() =>
                    {
                        IntPtr[] icons = new IntPtr[1];
                        int extracted = Interop.ExtractIconEx(iconFile, iconIndex, icons, null, 1);
                        if (extracted > 0 && icons[0] != IntPtr.Zero)
                        {
                            var source = Imaging.CreateBitmapSourceFromHIcon(
                                icons[0],
                                Int32Rect.Empty,
                                BitmapSizeOptions.FromEmptyOptions());
                            Interop.DestroyIcon(icons[0]);
                            if (Instance.ShowShortcutArrow)
                            {
                                IntPtr[] overlayIcons = new IntPtr[1];
                                int overlayExtracted = Interop.ExtractIconEx(
                                    Environment.SystemDirectory + "\\shell32.dll",
                                    29,
                                    overlayIcons,
                                    null,
                                    1);

                                if (overlayExtracted > 0 && overlayIcons[0] != IntPtr.Zero)
                                {
                                    var overlay = Imaging.CreateBitmapSourceFromHIcon(
                                        overlayIcons[0],
                                        Int32Rect.Empty,
                                        BitmapSizeOptions.FromEmptyOptions());
                                    Interop.DestroyIcon(overlayIcons[0]);

                                    var visual = new DrawingVisual();
                                    using (var dc = visual.RenderOpen())
                                    {
                                        dc.DrawImage(source, new Rect(0, 0, source.PixelWidth, source.PixelHeight));
                                        dc.DrawImage(overlay, new Rect(
                                            source.PixelWidth - overlay.PixelWidth,
                                            source.PixelHeight - overlay.PixelHeight,
                                            overlay.PixelWidth,
                                            overlay.PixelHeight));
                                    }

                                    var rtb = new RenderTargetBitmap(
                                        source.PixelWidth,
                                        source.PixelHeight,
                                        source.DpiX,
                                        source.DpiY,
                                        PixelFormats.Pbgra32);
                                    rtb.Render(visual);
                                    rtb.Freeze();

                                    return rtb;
                                }
                            }
                            source.Freeze();
                            return source;
                        }
                        return null;
                    });
                }
                return null;
            }
            catch (Exception e)
            {
                Debug.WriteLine("Error loading URL icon: " + e.Message);
                return await GetThumbnailAsync(path);
            }
        }
        private string GetDefaultBrowserPath(string protocol)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@$"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\{protocol}\UserChoice"))
                {
                    if (key != null)
                    {
                        object progId = key.GetValue("Progid");

                        if (progId == null)
                        {
                            return "";
                        }
                        using (RegistryKey commandKey = Registry.ClassesRoot.OpenSubKey($@"{progId}\shell\open\command"))
                        {
                            if (commandKey != null)
                            {
                                object command = commandKey.GetValue("");

                                if (command == null)
                                {
                                    return "";
                                }
                                return Regex.Match(command.ToString()!, "^\"([^\"]+)\"").Groups[1].Value;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                return "";
            }
            return "";
        }
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            AnimateChevron(_isMinimized, true, 0.01); // When 0 docked window won't open
            KeepWindowBehind();
            bool toBlur = true;
            //if (rgh.KeyExistsRoot("blurBackground"))
            //{
            //    toBlur = (bool)rgh.ReadKeyValueRoot("blurBackground");
            //}
            // BackgroundType(toBlur);
        }

        public void ChangeBackgroundOpacity(int num)
        {
            try
            {
                var c = (Color)System.Windows.Media.ColorConverter.ConvertFromString(Instance.ListViewBackgroundColor);
                WindowBackground.Background = new SolidColorBrush(Color.FromArgb((byte)Instance.Opacity, c.R, c.G, c.B));
            }
            catch
            {

            }
        }
        public void ChangeIsBlack(bool value)
        {
            _isBlack = value;
        }
        public void BackgroundType(bool toBlur)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var accent = new Interop.AccentPolicy
            {
                AccentState = toBlur ? Interop.AccentState.ACCENT_ENABLE_BLURBEHIND :
                                       Interop.AccentState.ACCENT_DISABLED
            };

            var data = new Interop.WindowCompositionAttributeData
            {
                Attribute = Interop.WindowCompositionAttribute.WCA_ACCENT_POLICY,
                SizeOfData = Marshal.SizeOf(accent),
                Data = Marshal.AllocHGlobal(Marshal.SizeOf(accent))
            };

            Marshal.StructureToPtr(accent, data.Data, false);
            Interop.SetWindowCompositionAttribute(hwnd, ref data);
            Marshal.FreeHGlobal(data.Data);
        }



        private void Window_LocationChanged(object sender, EventArgs e)
        {
            if (_isLeftButtonDown)
            {
                Instance.PosX = this.Left;
                Instance.PosY = this.Top;
            }
        }
        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            KeepWindowBehind();
            //WindowChrome.SetWindowChrome(this, Instance.IsLocked ?
            //new WindowChrome
            //{
            //    ResizeBorderThickness = new Thickness(0),
            //    CaptionHeight = 0
            //}
            //: _isOnBottom ?
            //    new WindowChrome
            //    {
            //        GlassFrameThickness = new Thickness(5),
            //        CaptionHeight = 0,
            //        ResizeBorderThickness = new Thickness(0, Instance.Minimized ? 0 : 5, 5, 0),
            //        CornerRadius = new CornerRadius(5)
            //    } :
            //    new WindowChrome
            //    {
            //        GlassFrameThickness = new Thickness(5),
            //        CaptionHeight = 0,
            //        ResizeBorderThickness = new Thickness(5, 0, 5, Instance.Minimized ? 0 : 5),
            //        CornerRadius = new CornerRadius(5)
            //    }
            //);
            HandleWindowMove(true);
            try
            {

                _currentVD = Array.IndexOf(VirtualDesktop.GetDesktops(), VirtualDesktop.Current) + 1;
                Debug.WriteLine($"Start to desktop number: {_currentVD}");
                if (Instance.ShowOnVirtualDesktops != null && Instance.ShowOnVirtualDesktops.Length != 0 && !Instance.ShowOnVirtualDesktops.Contains(_currentVD))
                {
                    this.Hide();
                }
                else
                {
                    this.Show();
                }
                VirtualDesktop.CurrentChanged += (sender, args) =>
                {
                    var newDesktop = args.NewDesktop;
                    _currentVD = Array.IndexOf(VirtualDesktop.GetDesktops(), newDesktop) + 1;
                    if (Instance.ShowOnVirtualDesktops != null && Instance.ShowOnVirtualDesktops.Length != 0 && !Instance.ShowOnVirtualDesktops.Contains(_currentVD))
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            this.Hide();
                        });
                    }
                    else
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            this.Show();
                        });
                    }
                    Debug.WriteLine($"Switched to virtual desktop: {_currentVD}");
                };
                VirtualDesktopSupported = true;
            }
            catch
            {
                VirtualDesktopSupported = false;
            }
            if (Instance.Folder == "empty")
            {
                ParticleCanvas.Margin = new Thickness(0, titleBar.Height + 10, 0, 0);
                CompositionTarget.Rendering += UpdateParticle!;
            }
            else
            {
                ParticleCanvas.Visibility = Visibility.Hidden;
            }
        }

        private void UpdateParticle(object sender, EventArgs e)
        {
            double cx = ParticleCanvas.ActualWidth / 2;
            double cy = (ParticleCanvas.ActualHeight + titleBar.Height) / 2;

            if (_dragdropIntoFolder && Instance.Folder == "empty")
            {
                for (int i = 0; i < 20 && particles.Count < 20; i++)
                {
                    CreateParticle();
                }
            }
            else if (Instance.Folder != "empty" && particles.Count == 0)
            {
                CompositionTarget.Rendering -= UpdateParticle;
                ParticleCanvas.Visibility = Visibility.Hidden;
            }

            for (int i = particles.Count - 1; i >= 0; i--)
            {
                Particle p = particles[i];
                p.Update(cx, cy, 400);
                Ellipse v = visuals[i];
                v.Opacity = p.Opacity;
                Canvas.SetLeft(v, p.X);
                Canvas.SetTop(v, p.Y);

                if (!p.ToRemove)
                {
                    ParticleCanvas.Children.Remove(v);
                    visuals.RemoveAt(i);
                    particles.RemoveAt(i);
                }
            }
        }
        private void CreateParticle()
        {
            Particle p = new Particle(ParticleCanvas.ActualWidth, ParticleCanvas.ActualHeight);
            particles.Add(p);

            Ellipse e = new Ellipse
            {
                Width = 6,
                Height = 6,
                Opacity = 1,
                Fill = new RadialGradientBrush
                {
                    GradientStops =
                    {
                        new GradientStop(Colors.White, 0.0),
                        new GradientStop(Colors.White, 0.6),
                        new GradientStop(Colors.Transparent, 1.0)
                    }
                }
            };
            visuals.Add(e);
            ParticleCanvas.Children.Add(e);
        }

        private void MainWindow_SourceInitialized(object sender, EventArgs e)
        {
            _previousHeight = Instance.Height;
            KeepWindowBehind();
        }

        private void titleBar_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_itemCurrentlyRenaming != null)
            {
                _itemCurrentlyRenaming.IsRenaming = false;
            }
            bool hasFolder = !(Instance.Folder == "empty" || string.IsNullOrEmpty(Instance.Folder));

            // A native Windows menu, like Explorer's (decision 2026-11-18). Toggles are check marks,
            // one-of-a-group choices are radio bullets.
            using var menu = new NativeMenu();

            AddSortMenu(menu);
            menu.AddSeparator();
            menu.Add(Instance.IsLocked ? Lang.TitleBarContextMenu_UnlockFrame : Lang.TitleBarContextMenu_LockFrame, () =>
            {
                _isLocked = !_isLocked;
                ToggleIsLocked();
            });
            // The frame's edge (border); its colour is set in Frame Settings (decision 2026-11-18).
            menu.Add("Show edge", () => Instance.BorderEnabled = !Instance.BorderEnabled, Instance.BorderEnabled);

            // The frame's home screen. Screens are listed in the order of deskportals-cli state (primary first,
            // then left to right); picking one moves the frame there at the same offset, clamped to fit.
            var preferredScreen = menu.AddSubmenu(Lang.TitleBarContextMenu_PreferredScreen);
            var monitors = MonitorService.GetMonitors();
            var currentMonitor = Instance.MonitorAssignment == null ? null : DeskPortals.Core.Monitors.MonitorMatcher.Find(Instance.MonitorAssignment, monitors);
            for (int i = 0; i < monitors.Count; i++)
            {
                var monitor = monitors[i];
                preferredScreen.AddRadio($"{i + 1}. {monitor.Name} ({monitor.Bounds.Width}x{monitor.Bounds.Height})"
                        + (monitor.Primary ? $" - {Lang.TitleBarContextMenu_PreferredScreen_Primary}" : ""),
                    monitor == currentMonitor,
                    () => MainWindow._controller.Monitors.AssignTo(this, monitor, Instance.OffsetX, Instance.OffsetY));
            }
            if (Instance.MonitorAssignment != null && currentMonitor == null)
            {
                // Parked: the preferred screen is unplugged; the frame returns to it when it comes back.
                preferredScreen.Add($"{Instance.MonitorAssignment.Id} - {Lang.TitleBarContextMenu_PreferredScreen_Disconnected}", null, true);
            }

            if (hasFolder)
            {
                menu.Add(Lang.TitleBarContextMenu_OpenFolder, OpenFolder);
            }
            AddViewMenu(menu);
            menu.AddSeparator();
            menu.Add(Lang.TitleBarContextMenu_FrameSettings, () =>
            {
                bool itWasMin = _isMinimized;
                if (itWasMin)
                {
                    Minimize_MouseLeftButtonDown(null, null);
                }
                var dialog = new FrameSettingsDialog(this);
                dialog.ShowDialog(); // closing it any way keeps the changes (they apply live)
                if (itWasMin)
                {
                    Minimize_MouseLeftButtonDown(null, null);
                }
                LoadFiles(_currentFolderPath);
            });

            menu.AddSeparator();
            menu.Add(Lang.TitleBarContextMenu_Info_Files + _fileCount, null);
            menu.Add(Lang.TitleBarContextMenu_Info_Folders + _folderCount, null);
            if (Instance.CheckFolderSize)
            {
                menu.Add(Lang.TitleBarContextMenu_Info_FolderSize + _folderSize, null);
            }
            menu.Add(Lang.TitleBarContextMenu_Info_LastUpdated + _lastUpdated.ToString("hh:mm tt"), null);

            menu.AddSeparator();
            menu.Add(Lang.TitleBarContextMenu_Remove, () =>
            {
                var result = System.Windows.MessageBox.Show(
                    Lang.TitleBarContextMenu_RemoveMessageBox_Content,
                    Lang.TitleBarContextMenu_RemoveMessageBox_Title,
                    System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxResult.No);
                if (result == System.Windows.MessageBoxResult.Yes)
                {
                    MainWindow._controller.RemoveInstance(Instance, this);
                    if (Instance.IsShortcutsOnly)
                    {
                        Directory.Delete(Instance.Folder, true);
                    }
                    this.Close();
                }
            });

            _contextMenuIsOpen = true;
            try
            {
                menu.Show(new WindowInteropHelper(this).Handle);
            }
            finally
            {
                _contextMenuIsOpen = false;
            }
        }

        private void AddSortMenu(NativeMenu parent)
        {
            var sortBy = parent.AddSubmenu(Lang.TitleBarContextMenu_Sortby);
            var customOrder = sortBy.AddSubmenu(Lang.TitleBarContextMenu_CustomItemOrder);
            customOrder.Add(Lang.TitleBarContextMenu_CustomItemOrder_ToggleSwitch_Enable, () =>
            {
                Instance.EnableCustomItemsOrder = !Instance.EnableCustomItemsOrder;
                SortItems();
            }, Instance.EnableCustomItemsOrder);
            customOrder.Add(Lang.TitleBarContextMenu_CustomItemOrder_DeleteOrder, () =>
            {
                Instance.CustomOrderFiles = null;
                SortItems();
            });
            var folderOrder = sortBy.AddSubmenu(Lang.TitleBarContextMenu_Sortby_FolderOrder);
            folderOrder.AddRadio(Lang.TitleBarContextMenu_Sortby_FolderIder_None, Instance.FolderOrder == 0, () => { Instance.FolderOrder = 0; SortItems(); });
            folderOrder.AddRadio(Lang.TitleBarContextMenu_Sortby_FolderIder_First, Instance.FolderOrder == 1, () => { Instance.FolderOrder = 1; SortItems(); });
            folderOrder.AddRadio(Lang.TitleBarContextMenu_Sortby_FolderIder_Last, Instance.FolderOrder == 2, () => { Instance.FolderOrder = 2; SortItems(); });
            sortBy.AddSeparator();
            sortBy.AddRadio(Lang.TitleBarContextMenu_Sortby_Name, Instance.SortBy == 1 || Instance.SortBy == 2, () =>
            {
                if (Instance.SortBy % 2 != 0 || Instance.SortBy != 1) Instance.SortBy = 1;
                else Instance.SortBy = 2;
                SortItems();
            });
            sortBy.AddRadio(Lang.TitleBarContextMenu_Sortby_DateModified, Instance.SortBy == 3 || Instance.SortBy == 4, () =>
            {
                if (Instance.SortBy % 2 != 0 || Instance.SortBy != 3) Instance.SortBy = 3;
                else Instance.SortBy = 4;
                SortItems();
            });
            sortBy.AddRadio(Lang.TitleBarContextMenu_Sortby_DateCreated, Instance.SortBy == 5 || Instance.SortBy == 6, () =>
            {
                if (Instance.SortBy % 2 != 0 || Instance.SortBy != 5) Instance.SortBy = 5;
                else Instance.SortBy = 6;
                SortItems();
            });
            sortBy.AddRadio(Lang.TitleBarContextMenu_Sortby_FileType, Instance.SortBy == 7 || Instance.SortBy == 8, () =>
            {
                if (Instance.SortBy % 2 != 0 || Instance.SortBy != 7) Instance.SortBy = 7;
                else Instance.SortBy = 8;
                SortItems();
            });
            sortBy.AddRadio(Lang.TitleBarContextMenu_Sortby_FileSize, Instance.SortBy == 9 || Instance.SortBy == 10, () =>
            {
                if (Instance.SortBy % 2 != 0 && Instance.SortBy != 9) Instance.SortBy = 9;
                else Instance.SortBy = 10;
                SortItems();
            });
            sortBy.AddSeparator();
            sortBy.AddRadio(Lang.TitleBarContextMenu_Sortby_Ascending, Instance.SortBy % 2 != 0, () =>
            {
                if (Instance.SortBy % 2 == 0) Instance.SortBy -= 1;
                SortItems();
            });
            sortBy.AddRadio(Lang.TitleBarContextMenu_Sortby_Descending, Instance.SortBy % 2 == 0, () =>
            {
                if (Instance.SortBy % 2 != 0) Instance.SortBy += 1;
                SortItems();
            });

        }

        private void AddViewMenu(NativeMenu parent)
        {
            // Explorer's views (decision 2026-11-18). ShowInGrid means the icon views; ShowAsList picks List among them.
            var view = parent.AddSubmenu("View");
            view.AddRadio("Icons", Instance.ShowInGrid && !Instance.ShowAsList, () => SetView(icons: true, list: false));
            view.AddRadio("List", Instance.ShowInGrid && Instance.ShowAsList, () => SetView(icons: true, list: true));
            view.AddRadio("Details", !Instance.ShowInGrid, () => SetView(icons: false, list: false));
        }

        private ItemsPanelTemplate? _iconsPanel;

        private void SetView(bool icons, bool list)
        {
            Instance.ShowInGrid = icons;
            Instance.ShowAsList = list;
            ApplyView();
        }

        // Icons and List share the items control (different template and panel); Details is the list view.
        private void ApplyView()
        {
            bool details = !Instance.ShowInGrid;
            bool list = !details && Instance.ShowAsList;
            showFolderInGrid.Visibility = details ? Visibility.Visible : Visibility.Hidden;
            showFolder.Visibility = details ? Visibility.Hidden : Visibility.Visible;
            FileWrapPanel.ItemTemplate = (DataTemplate)FindResource(list ? "FileItemListTemplate" : "FileItemTemplate");
            FileWrapPanel.ItemsPanel = list ? (ItemsPanelTemplate)FindResource("ListItemsPanel") : _iconsPanel;
            // List fills columns top to bottom, so it scrolls sideways like Explorer's.
            scrollViewer.VerticalScrollBarVisibility = list ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            scrollViewer.HorizontalScrollBarVisibility = list ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        }

        private void ListView_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (Instance.ShowInGrid && Instance.ShowAsList)
            {
                scrollViewer.ScrollToHorizontalOffset(scrollViewer.HorizontalOffset - e.Delta);
                e.Handled = true;
            }
        }

        /// <summary>Applies the current hover and selection colours (FileItem palette, follows the theme).</summary>
        public void RefreshItemPalette()
        {
            Resources["ItemHoverBrush"] = FileItem.HoverBrush;
            Resources["ItemSelectedBrush"] = FileItem.SelectedBrush;
            foreach (var item in FileItems)
            {
                if (item.IsSelected)
                {
                    item.Background = FileItem.SelectedBrush;
                }
            }
        }

        private void Window_StateChanged(object sender, EventArgs e)
        {
            KeepWindowBehind();
            Debug.WriteLine("Window_StateChanged hide");
        }
        public Task<string> BytesToStringAsync(long byteCount)
        {
            return Task.Run(() =>
            {
                double kilobytes = byteCount / 1024.0;
                string formattedKilobytes;
                try
                {
                    formattedKilobytes = kilobytes.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(",", " ");
                }
                catch
                {
                    try
                    {
                        formattedKilobytes = kilobytes.ToString("#,0", System.Globalization.CultureInfo.CurrentCulture).Replace(",", " ");
                    }
                    catch
                    {
                        formattedKilobytes = kilobytes.ToString("#,0").Replace(",", " ");
                    }
                }
                return formattedKilobytes + " KB";
            });
        }

        private void FileListView_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            var point = e.GetPosition(FileListView);
            var hit = VisualTreeHelper.HitTest(FileListView, point)?.VisualHit;

            while (hit != null && hit is not GridViewColumnHeader)
                hit = VisualTreeHelper.GetParent(hit);

            if (hit is not GridViewColumnHeader header || header.Column == null)
                return;

            int newSort = Instance.SortBy;

            if (header.Column == NameGridColumn)
                newSort = Instance.SortBy != 1 ? 1 : 2;
            else if (header.Column == DateModifiedGridColumn)
                newSort = Instance.SortBy != 3 ? 3 : 4;
            else if (header.Column == SizeGridColumn)
                newSort = Instance.SortBy != 9 ? 9 : 10;

            if (newSort != Instance.SortBy)
            {
                Instance.SortBy = newSort;
                SortItems();
            }
        }

        private int GetZIndex(IntPtr hwnd)
        {
            IntPtr h = GetTopWindow(shellView);
            int z = 0;

            while (h != IntPtr.Zero)
            {
                if (h == hwnd) return z;
                h = Interop.GetWindow(h, GW_HWNDNEXT);
                z++;
            }
            return -1;
        }
        IntPtr GetWindowWithMinZIndex(List<IntPtr> windowHandles)
        {
            IntPtr lowestWindow = IntPtr.Zero;
            int lowestZ = int.MaxValue;

            foreach (var hwnd in windowHandles)
            {
                int z = 0;
                IntPtr prev = hwnd;

                while ((prev = Interop.GetWindow(prev, GW_HWNDPREV)) != IntPtr.Zero)
                {
                    z++;
                }

                if (z >= 0 && z < lowestZ)
                {
                    lowestZ = z;
                    lowestWindow = hwnd;
                }
            }
            return lowestWindow;
        }
        Rectangle RectToRectangle(RECT r)
        {
            return new Rectangle(
                r.Left,
                r.Top,
                r.Right - r.Left,
                r.Bottom - r.Top
            );
        }
        private bool WindowIsOverlapped(IntPtr hwnd, List<IntPtr> windowHandles)
        {
            if (!GetWindowRect(hwnd, out RECT thisR))
            {
                return false;
            }
            Rectangle thisRect = RectToRectangle(thisR);
            if (Instance.AutoExpandonCursor && _isMinimized)
            {
                thisRect = new Rectangle(
                    thisRect.Left,
                    thisRect.Top,
                    thisRect.Width,
                    (int)Instance.Height
                );
            }
            int zIndex = GetZIndex(hwnd);
            foreach (var window in windowHandles)
            {
                if (window == hwnd) continue;
                if (!GetWindowRect(window, out RECT testR)) continue;
                if (GetZIndex(window) > zIndex) continue;

                Rectangle testRect = RectToRectangle(testR);
                Rectangle intersect = Rectangle.Intersect(thisRect, testRect);
                if (intersect.Width > 0 && intersect.Height > 0)
                {
                    return true;
                }
            }
            return false;
        }

        void BringFrameToFront(IntPtr hwnd, bool forceToFront)
        {
            IntPtr hwndLower = GetWindowWithMinZIndex(MainWindow._controller._subWindowsPtr);
            bool overlapped = WindowIsOverlapped(hwnd, MainWindow._controller._subWindowsPtr);

            if (forceToFront || (hwnd != hwndLower && overlapped))
            {
                hwndLower = Interop.GetWindow(hwndLower, GW_HWNDPREV);
                SendMessage(hwnd, WM_SETREDRAW, 0, IntPtr.Zero);
                Debug.WriteLine("moved to the front");
                SetWindowPos(hwnd, 0, 0, 0, 0, 0,
               SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_NOSENDCHANGING);

                SendMessage(hwnd, WM_SETREDRAW, 1, IntPtr.Zero);
            }
        }
        private void Window_MouseEnter(object sender, MouseEventArgs e)
        {
            if (!_mouseIsOver && IsCursorWithinWindowBounds())
            {
                AnimateActiveColor(Instance.AnimationSpeed);
                if (Instance.HideTitleBarIconsWhenInactive)
                {
                    TitleBarIconsFadeAnimation(true);
                }
            }
            _mouseIsOver = true;
            var hwnd = new WindowInteropHelper(this).Handle;
            BringFrameToFront(hwnd, false);
            // Hovering no longer takes the keyboard; a click does (Window_PreviewMouseDown, decision 2026-11-19).
            _canAutoClose = true;
            AnimateWindowOpacity(1, Instance.AnimationSpeed);
            if ((Instance.AutoExpandonCursor) && _isMinimized)
            {
                Minimize_MouseLeftButtonDown(null, null);
            }
        }
        public bool IsCursorWithinWindowBounds()
        {
            Point cursor = System.Windows.Forms.Cursor.Position;
            bool cursorIsOverTheWindow = WindowFromPoint(new POINT { X = cursor.X, Y = cursor.Y }) == new WindowInteropHelper(this).Handle;

            Interop.GetWindowRect(new WindowInteropHelper(this).Handle, out RECT rect);
            Point point = System.Windows.Forms.Cursor.Position;
            var curPoint = new Point((int)point.X, (int)point.Y);
            bool cursorIsWithinWindowBounds = point.X + 1 > rect.Left && point.X - 1 < rect.Right && point.Y + 1 > rect.Top && point.Y - 1 < rect.Bottom;

            if (_isDragging && (GetAsyncKeyState(0x01) & 0x8000) == 0) // Left not down
            {
                _isDragging = false;
            }
            if (_isDragging)
            {
                if (cursorIsWithinWindowBounds) return true;
                if (!cursorIsWithinWindowBounds) return false;
            }

            if (_contextMenuIsOpen
                || (_isDragging && (GetAsyncKeyState(0x01) & 0x8000) != 0)) return true;
            if (!_contextMenuIsOpen)
            {
                if (cursorIsOverTheWindow)
                {
                    return true;
                }

                return false;
            }
            return false;
        }

        private void Window_MouseLeave(object sender, MouseEventArgs e)
        {
            MouseLeaveWindow();
        }

        private void PathToBackButton_Click(object sender, RoutedEventArgs e)
        {
            var parentPath = Path.GetDirectoryName(_currentFolderPath) == Instance.Folder
                ? Instance.Folder : Path.GetDirectoryName(_currentFolderPath);
            Debug.WriteLine(parentPath);
            PathToBackButton.Visibility = parentPath == Instance.Folder
                ? Visibility.Collapsed : Visibility.Visible;
            Search.Margin = PathToBackButton.Visibility == Visibility.Visible ?
                   new Thickness(PathToBackButton.Width + 4, 0, 0, 0) : new Thickness(0, 0, 0, 0);
            FileItems.Clear();
            LoadFiles(parentPath!);
            _currentFolderPath = parentPath!;
            InitializeFileWatchers();
            UpdateTitle();
        }

        // ---- Frames act like Explorer folder windows (decision 2026-11-19) ----

        /// <summary>A click gives the frame the keyboard; a click on empty file area clears the selection.</summary>
        private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            // Always take the Win32 focus back: after a shell dialog or file operation Windows can give the
            // foreground to another window while WPF still sees focus inside the frame.
            TakeKeyboard();
            if (e.ChangedButton == MouseButton.Left && IsEmptyFileArea(e))
            {
                // Start a selection box; Ctrl adds to the selection. The frame moves only by its title bar.
                bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                if (!ctrl && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                {
                    SelectItems(new List<FileItem>());
                }
                _boxBase = ctrl ? SelectedFileItems() : new List<FileItem>();
                _boxStart = e.GetPosition(SelectionCanvas);
                CaptureMouse();
                e.Handled = true;
            }
        }

        private System.Windows.Point? _boxStart;
        private bool _boxSelecting;
        private List<FileItem> _boxBase = new();

        private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_boxStart is not System.Windows.Point start || e.LeftButton != MouseButtonState.Pressed) return;
            var now = e.GetPosition(SelectionCanvas);
            if (!_boxSelecting
                && Math.Abs(now.X - start.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(now.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }
            _boxSelecting = true;
            var box = new Rect(start, now);
            Canvas.SetLeft(SelectionRect, box.X);
            Canvas.SetTop(SelectionRect, box.Y);
            SelectionRect.Width = box.Width;
            SelectionRect.Height = box.Height;
            SelectionRect.Visibility = Visibility.Visible;

            // Items under the box are selected; with Ctrl they toggle against the selection before the drag.
            var selected = new List<FileItem>(_boxBase);
            foreach (var item in VisibleItems())
            {
                if (ContainerOf(item) is not FrameworkElement c || !c.IsVisible) continue;
                Rect bounds;
                try
                {
                    // TransformToVisual: the canvas is a sibling of the item lists, not their ancestor.
                    bounds = c.TransformToVisual(SelectionCanvas).TransformBounds(new Rect(c.RenderSize));
                }
                catch (InvalidOperationException)
                {
                    continue;
                }
                if (!bounds.IntersectsWith(box)) continue;
                if (!selected.Remove(item)) selected.Add(item);
            }
            SelectItems(selected);
            e.Handled = true;
        }

        private void Window_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_boxStart != null && e.ChangedButton == MouseButton.Left) ReleaseMouseCapture();
        }

        private void Window_LostMouseCapture(object sender, MouseEventArgs e)
        {
            _boxStart = null;
            _boxSelecting = false;
            SelectionRect.Visibility = Visibility.Collapsed;
        }

        /// <summary>Makes the frame the foreground window with the keyboard (WPF focus stays where it is).</summary>
        private void TakeKeyboard()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetForegroundWindow(hwnd);
            SetFocus(hwnd);
            if (!IsKeyboardFocusWithin)
            {
                this.Activate();
                this.Focus();
            }
        }

        private bool IsEmptyFileArea(MouseButtonEventArgs e)
        {
            if (e.GetPosition(this).Y <= titleBar.ActualHeight) return false;
            for (var d = e.OriginalSource as DependencyObject; d != null;
                 d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            {
                if (d is FrameworkElement { DataContext: FileItem }
                    || d is System.Windows.Controls.Primitives.ScrollBar
                    || d is GridViewColumnHeader
                    || d is System.Windows.Controls.Primitives.ButtonBase)
                {
                    return false;
                }
            }
            return true;
        }

        // Counts key presses (not modifier keys) in the frame, so a rename that starts late can tell it is stale.
        private int _keyPresses;

        private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
                or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)) _keyPresses++;
            if (_isRenaming || _contextMenuIsOpen) return;
            var mods = Keyboard.Modifiers;
            bool ctrl = (mods & ModifierKeys.Control) != 0;
            bool shift = (mods & ModifierKeys.Shift) != 0;
            bool alt = (mods & ModifierKeys.Alt) != 0;
            // While the filter box has text, its editing keys (Backspace, Delete, Ctrl+A/C/X/V/Z) edit it.
            bool editingFilter = FilterTextBox.IsKeyboardFocusWithin && !string.IsNullOrEmpty(FilterTextBox.Text);
            bool plainCtrl = ctrl && !shift && !alt && !editingFilter;
            bool handled = true;
            try
            {
                switch (key)
                {
                    case Key.Delete when !ctrl && !alt && !editingFilter: RunVerb(SelectedFileItems(), "delete"); break;
                    case Key.C when plainCtrl: RunVerb(SelectedFileItems(), "copy"); break;
                    case Key.X when plainCtrl: RunVerb(SelectedFileItems(), "cut"); break;
                    case Key.V when plainCtrl: Paste(); break;
                    case Key.A when plainCtrl: SelectItems(VisibleItems()); break;
                    case Key.Z when plainCtrl: Undo(); break;
                    case Key.N when ctrl && shift && !alt: NewFolder(); break;
                    case Key.Enter when alt: ShowProperties(); break;
                    case Key.Enter when !ctrl && !shift: OpenSelected(); break;
                    case Key.Back when !ctrl && !alt && !editingFilter: GoBack(); break;
                    case Key.Left when alt: GoBack(); break;
                    case Key.Up when alt: GoBack(); break;
                    case Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End when !ctrl && !alt: MoveSelection(key, shift); break;
                    case Key.F2 when mods == ModifierKeys.None: RenameSelected(); break;
                    case Key.F5 when mods == ModifierKeys.None: Refresh(); break;
                    case Key.F10 when shift && !ctrl && !alt: ShowMenuForSelection(); break;
                    case Key.Apps: ShowMenuForSelection(); break;
                    default: handled = false; break;
                }
            }
            catch (Exception ex)
            {
                MainWindow._controller.Errors.Add($"Key {key} in frame {Instance.Name} failed: {ex.Message}");
            }
            if (handled) e.Handled = true;
            // A shell file operation can leave another window in the foreground; the keys stay with the frame.
            if (handled && key is Key.Delete or Key.C or Key.X or Key.V or Key.Z or Key.N) TakeKeyboard();
        }

        /// <summary>Ctrl+scroll steps through the views like Explorer's: Details, List, then the icon sizes.</summary>
        private static readonly int[] IconSizeSteps = { 16, 24, 32, 48, 64, 96, 128, 192, 256 };

        private void Window_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            e.Handled = true;
            bool bigger = e.Delta > 0;
            bool details = !Instance.ShowInGrid;
            bool list = !details && Instance.ShowAsList;
            if (details)
            {
                if (bigger) SetView(icons: true, list: true);
            }
            else if (list)
            {
                if (bigger)
                {
                    Instance.IconSize = IconSizeSteps[0];
                    SetView(icons: true, list: false);
                }
                else SetView(icons: false, list: false);
            }
            else
            {
                int size = Instance.IconSize;
                int next = bigger ? IconSizeSteps.FirstOrDefault(s => s > size) : IconSizeSteps.LastOrDefault(s => s < size);
                if (next != 0) Instance.IconSize = next;
                else if (!bigger) SetView(icons: true, list: true);
            }
        }

        private List<FileItem> VisibleItems() => (_collectionView?.Cast<FileItem>() ?? FileItems).ToList();

        private List<FileItem> SelectedFileItems() => VisibleItems().Where(i => i.IsSelected).ToList();

        private void SelectItems(ICollection<FileItem> items)
        {
            var set = new HashSet<FileItem>(items);
            bool details = !Instance.ShowInGrid;
            if (details) FileListView.SelectedItems.Clear();
            _selectedItems.Clear();
            foreach (var f in FileItems)
            {
                f.IsSelected = set.Contains(f);
                if (!f.IsSelected) f.Background = Brushes.Transparent;
            }
            _selectedItems.AddRange(items);
            if (details)
            {
                if (FileListView.SelectionMode == System.Windows.Controls.SelectionMode.Single) FileListView.SelectedItem = items.FirstOrDefault();
                else foreach (var f in items) FileListView.SelectedItems.Add(f);
            }
        }

        private void MoveSelection(Key key, bool extend)
        {
            var items = VisibleItems();
            if (items.Count == 0) return;
            int current = _focusItem != null ? items.IndexOf(_focusItem) : -1;
            if (current < 0) current = items.FindIndex(i => i.IsSelected);
            bool details = !Instance.ShowInGrid;
            bool list = !details && Instance.ShowAsList;
            bool icons = !details && !list;
            int target;
            if (current < 0)
            {
                target = key == Key.End ? items.Count - 1 : 0;
            }
            else
            {
                // Icons fill rows (Up and Down jump a row); List fills columns (Left and Right jump a column).
                int line = details ? 1 : ItemsPerLine(items, byColumn: list);
                target = key switch
                {
                    Key.Home => 0,
                    Key.End => items.Count - 1,
                    Key.Left => icons ? current - 1 : list ? current - line : current,
                    Key.Right => icons ? current + 1 : list ? current + line : current,
                    Key.Up => icons ? current - line : current - 1,
                    Key.Down => icons ? current + line : current + 1,
                    _ => current
                };
                target = target < 0 ? current : Math.Min(target, items.Count - 1);
            }
            var targetItem = items[target];
            int anchor = _anchorItem != null ? items.IndexOf(_anchorItem) : -1;
            if (extend && anchor >= 0)
            {
                SelectItems(items.GetRange(Math.Min(anchor, target), Math.Abs(anchor - target) + 1));
            }
            else
            {
                _anchorItem = targetItem;
                SelectItems(new List<FileItem> { targetItem });
            }
            _focusItem = targetItem;
            ScrollToItem(targetItem);
        }

        /// <summary>Items in the first row (Icons) or the first column (List), from where the items are drawn.</summary>
        private int ItemsPerLine(List<FileItem> items, bool byColumn)
        {
            double? first = null;
            int n = 0;
            foreach (var item in items)
            {
                if (FileWrapPanel.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement c) continue;
                var p = c.TranslatePoint(new System.Windows.Point(0, 0), FileWrapPanel);
                double v = byColumn ? p.X : p.Y;
                if (first == null) first = v;
                else if (Math.Abs(v - first.Value) > 1) break;
                n++;
            }
            return Math.Max(1, n);
        }

        private void ScrollToItem(FileItem item)
        {
            if (!Instance.ShowInGrid) FileListView.ScrollIntoView(item);
            else (FileWrapPanel.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement)?.BringIntoView();
        }

        private FrameworkElement? ContainerOf(FileItem item) =>
            (Instance.ShowInGrid
                ? FileWrapPanel.ItemContainerGenerator.ContainerFromItem(item)
                : FileListView.ItemContainerGenerator.ContainerFromItem(item)) as FrameworkElement;

        private void StartRename(FileItem item)
        {
            try
            {
                if (_itemCurrentlyRenaming != null)
                {
                    _itemCurrentlyRenaming.IsRenaming = false;
                }
                _itemCurrentlyRenaming = item;
                item.IsRenaming = true;
                _isRenamingFromContextMenu = true;
                var renameTextBox = FindParentOrChild<TextBox>(ContainerOf(item)!);
                renameTextBox!.Text = item.Name;
                _isRenaming = true;
                FocusRenameBox(renameTextBox, item);
                // A box that just became visible (a new folder) is not laid out yet and refuses focus: retry
                // after layout, or the keys would go nowhere while the frame waits for the rename to end.
                if (!renameTextBox.IsKeyboardFocused)
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusRenameBox(renameTextBox, item));
                }
            }
            catch { }
        }

        private static void FocusRenameBox(TextBox box, FileItem item)
        {
            box.Focus();
            var dotIndex = box.Text.LastIndexOf('.');
            if (dotIndex <= 0 || item.IsFolder) box.SelectAll();
            else box.Select(0, dotIndex);
        }

        private void RenameSelected()
        {
            var item = _focusItem is { IsSelected: true } ? _focusItem : SelectedFileItems().FirstOrDefault();
            if (item != null) StartRename(item);
        }

        private void RunVerb(List<FileItem> items, string verb)
        {
            if (items.Count == 0) return;
            scm.InvokeVerb(new WindowInteropHelper(this).Handle,
                items.Select(i => (FileSystemInfo)new FileInfo(i.FullPath!)).ToArray(), verb);
        }

        private void ShowProperties()
        {
            var items = SelectedFileItems();
            if (items.Count > 0) RunVerb(items, "properties");
            else scm.InvokeVerb(new WindowInteropHelper(this).Handle, new FileSystemInfo[] { new FileInfo(_currentFolderPath) }, "properties");
        }

        private void OpenSelected()
        {
            var items = SelectedFileItems();
            foreach (var f in items.Where(i => !i.IsFolder))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(f.FullPath!) { UseShellExecute = true });
                }
                catch
                {
                }
            }
            var folder = items.FirstOrDefault(i => i.IsFolder);
            if (folder != null) OpenFolderInFrame(folder.FullPath!);
        }

        // Back and Alt+Up never go above the frame's own folder: the Back button shows only below it.
        private void GoBack()
        {
            if (PathToBackButton.Visibility == Visibility.Visible)
            {
                PathToBackButton_Click(PathToBackButton, new RoutedEventArgs());
            }
        }

        private void Refresh()
        {
            FileItems.Clear();
            LoadFiles(_currentFolderPath);
            InitializeFileWatchers();
        }

        private void Paste()
        {
            if (!System.Windows.Clipboard.ContainsFileDropList()) return;
            var files = System.Windows.Clipboard.GetFileDropList().Cast<string>().ToList();
            bool move = System.Windows.Clipboard.GetData("Preferred DropEffect") is MemoryStream effect
                && effect.Length >= 4 && (new BinaryReader(effect).ReadInt32() & 2) != 0;
            if (Instance.IsShortcutsOnly)
            {
                // File frames hold shortcuts: pasting makes shortcuts, as dropping does.
                ShortcutsWithUndo(files, _currentFolderPath);
                return;
            }
            if (TransferWithUndo(files, _currentFolderPath, move) && move)
            {
                System.Windows.Clipboard.Clear();
            }
        }

        /// <summary>Makes shortcuts to the files in dest; one Ctrl+Z removes them.</summary>
        private void ShortcutsWithUndo(IEnumerable<string> files, string dest)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var created = new List<string>();
            foreach (var f in files)
            {
                try
                {
                    created.Add(CreateShortcut(f, dest));
                }
                catch (Exception ex)
                {
                    MainWindow._controller.Errors.Add($"Making a shortcut to {f} failed: {ex.Message}");
                }
            }
            if (created.Count > 0) _undo.Push(() => FileOps.Recycle(hwnd, created));
        }

        /// <summary>Copies or moves the files into dest through the shell; one Ctrl+Z reverses it. True if any arrived.</summary>
        private bool TransferWithUndo(IEnumerable<string> files, string dest, bool move)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var done = FileOps.Transfer(hwnd, files.Select(f => (f, dest, (string?)null)), move);
            if (done.Count == 0) return false;
            if (move)
            {
                _undo.Push(() => FileOps.Transfer(hwnd,
                    done.Select(d => (d.Created, Path.GetDirectoryName(d.Source)!, (string?)Path.GetFileName(d.Source))), move: true));
            }
            else
            {
                _undo.Push(() => FileOps.Recycle(hwnd, done.Select(d => d.Created)));
            }
            return true;
        }

        private async void NewFolder()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            string? path = FileOps.NewFolder(hwnd, _currentFolderPath, "New folder");
            if (path == null) return;
            _undo.Push(() => FileOps.Recycle(hwnd, new[] { path }));
            // The file watcher adds the folder shortly; then select it and rename it, as Explorer does.
            // A key pressed meanwhile (Esc, Ctrl+Z, ...) or the folder being gone cancels the rename: a late
            // rename box would otherwise take the keyboard from the keys that follow.
            int presses = _keyPresses;
            for (int i = 0; i < 20; i++)
            {
                if (_keyPresses != presses || !Directory.Exists(path)) return;
                var item = FileItems.FirstOrDefault(f => string.Equals(f.FullPath, path, StringComparison.OrdinalIgnoreCase));
                if (item != null)
                {
                    SelectItems(new List<FileItem> { item });
                    _anchorItem = _focusItem = item;
                    UpdateLayout();
                    ScrollToItem(item);
                    StartRename(item);
                    return;
                }
                await Task.Delay(100);
            }
        }

        private void Undo()
        {
            if (_undo.Count == 0) return;
            try
            {
                _undo.Pop()();
            }
            catch (Exception ex)
            {
                MainWindow._controller.Errors.Add($"Undo in frame {Instance.Name} failed: {ex.Message}");
            }
        }

        /// <summary>Shift+F10 or the menu key: the selection's menu at the item, or the folder's menu.</summary>
        private void ShowMenuForSelection()
        {
            var items = SelectedFileItems();
            var at = items.Count == 0 ? null : ContainerOf(_focusItem is { IsSelected: true } ? _focusItem : items[0]);
            var p = at != null
                ? at.PointToScreen(new System.Windows.Point(at.ActualWidth / 2, at.ActualHeight / 2))
                : PointToScreen(new System.Windows.Point(10, titleBar.ActualHeight + 10));
            var point = new Point((int)p.X, (int)p.Y);
            if (items.Count == 0)
            {
                ShowBackgroundMenu(point);
                return;
            }
            Action rename = () => StartRename(items[0]);
            scm.ContextMenuRenameSelected += rename;
            _contextMenuIsOpen = true;
            try
            {
                scm.ShowContextMenu(new WindowInteropHelper(this).Handle,
                    items.Select(i => new FileInfo(i.FullPath!)).ToArray(), point, items.Count > 1);
            }
            finally
            {
                scm.ContextMenuRenameSelected -= rename;
                _contextMenuIsOpen = false;
            }
        }

        private void ShowBackgroundMenu(Point drawingPoint)
        {
            var windowHelper = new WindowInteropHelper(this);
            _contextMenuIsOpen = true;
            scm.ContextMenuClosed += () =>
            {
                _contextMenuIsOpen = false;
            };
            if (_itemCurrentlyRenaming != null)
            {
                _itemCurrentlyRenaming.IsRenaming = false;
            }
            // Explorer's menu for the folder's empty space, with the frame's View, Sort by and Refresh
            // on top like Explorer's (decision 2026-11-18).
            scm.ShowFolderBackgroundMenu(windowHelper.Handle, _currentFolderPath, drawingPoint, own =>
            {
                AddViewMenu(own);
                AddSortMenu(own);
                own.Add("Refresh", Refresh);
            });
        }

        private void SymbolIcon_MouseEnter(object sender, MouseEventArgs e)
        {
            InfoFlyout.IsOpen = true;
        }

        private void RenameTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter && _itemCurrentlyRenaming != null && (_mouseIsOver || _isRenamingFromContextMenu))
            {
                string newName = ((TextBox)sender).Text;
                if (!Instance.ShowFileExtension && newName.Contains('.'))
                {
                    return;
                }

                string oldPath = _itemCurrentlyRenaming.FullPath!;
                string newPath = Path.Combine(Path.GetDirectoryName(oldPath)!, newName);

                if (!_itemCurrentlyRenaming.IsFolder)
                {
                    var ext = Path.GetExtension(oldPath);
                    if (!string.IsNullOrEmpty(ext) && string.IsNullOrEmpty(Path.GetExtension(newName)))
                    {
                        newPath += ext;

                    }
                    File.Move(oldPath, newPath);
                }
                else
                {
                    Directory.Move(oldPath, newPath);
                }
                bool isFolder = _itemCurrentlyRenaming.IsFolder;
                _undo.Push(() =>
                {
                    if (isFolder) Directory.Move(newPath, oldPath);
                    else File.Move(newPath, oldPath);
                });
                _isRenaming = false;
                _isRenamingFromContextMenu = false;
                _itemCurrentlyRenaming.Name = newName;
                _itemCurrentlyRenaming.IsRenaming = false;
                _itemCurrentlyRenaming.IsSelected = false;
                _itemCurrentlyRenaming.Background = Brushes.Transparent;
                this.Focus(); // the keys go back to the frame
            }
            else if (e.Key == Key.Escape && _itemCurrentlyRenaming != null)
            {
                _itemCurrentlyRenaming.IsRenaming = false;
                _isRenamingFromContextMenu = false;
                _isRenaming = false;
                this.Focus();
            }
        }
        private void pickMissingFolderButton_Click(object sender, RoutedEventArgs e)
        {
            var folderDialog = new FolderBrowserDialog
            {
                Description = "Select a folder",
                ShowNewFolderButton = true
            };
            if (folderDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                FileItems.Clear();
                Instance.Folder = folderDialog.SelectedPath;
                Instance.IsFolderMissing = false;
                _currentFolderPath = Instance.Folder;
                Instance.Name = Path.GetFileName(folderDialog.SelectedPath);
                Instance.TitleText = ""; // A new folder always shows its own name (decision 2026-11-18).
                MainWindow._controller.SaveConfig();
                LoadFiles(_currentFolderPath);
                UpdateTitle();
                PathToBackButton.Visibility = Visibility.Collapsed;
                missingFolderGrid.Visibility = Visibility.Hidden;
                InitializeFileWatchers();
            }
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            Instance.isWindowClosing = true;
        }
    }
}