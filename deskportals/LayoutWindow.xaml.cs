using DeskPortals.Core.Control;
using DeskPortals.Core.Monitors;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Orientation = System.Windows.Controls.Orientation;
using Point = System.Windows.Point;
using TextBox = System.Windows.Controls.TextBox;

namespace DeskPortals
{
    /// <summary>Settings > Arrange frames: a small picture of the screens to drag frames on, their numbers, and alignment.</summary>
    public partial class LayoutWindow : Window
    {
        private const int SnapDistance = 8, MinWidthDip = 100, MinHeightDip = 102;
        private static LayoutWindow? _open;

        private readonly InstanceController _controller;
        private readonly List<DeskPortalsWindow> _selected = new(); // in the order picked: the first is the model for matching
        private readonly Dictionary<DeskPortalsWindow, Border> _boxes = new();
        private List<MonitorInfo> _monitors = new();
        private List<(DeskPortalsWindow, Edges?, string)> _shown = new();
        private double _scale = 1;
        private int _originX, _originY;
        private Point _grab;
        private Edges _from, _to;
        private bool _resizing;

        public static void Open(InstanceController controller)
        {
            if (_open == null)
            {
                _open = new LayoutWindow(controller);
                _open.Closed += (_, _) => _open = null;
                _open.Show();
            }
            _open.Activate();
        }

        private LayoutWindow(InstanceController controller)
        {
            _controller = controller;
            InitializeComponent();
            DeskPortals.Util.Theme.ApplyFluentDialog(this);
            foreach (var (text, how) in new[]
            {
                ("Align left", Arrangement.Left), ("Centre", Arrangement.Centre), ("Align right", Arrangement.Right),
                ("Align top", Arrangement.Top), ("Middle", Arrangement.Middle), ("Align bottom", Arrangement.Bottom),
                ("Distribute across", Arrangement.DistributeHorizontally), ("Distribute down", Arrangement.DistributeVertically),
                ("Same width", Arrangement.MatchWidth), ("Same height", Arrangement.MatchHeight),
            })
            {
                var button = new Button { Content = text, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 6) };
                button.Click += (_, _) => ArrangeSelected(how);
                Buttons.Children.Add(button);
            }
            // Frames can be moved on the desktop while this window is open. Only rebuild then: a rebuild on every
            // activation would swallow the click that activated the window.
            Activated += (_, _) => { if (!Current().SequenceEqual(_shown)) Rebuild(); };
            Rebuild();
        }

        private static Edges? RectOf(DeskPortalsWindow frame) =>
            MonitorService.GetRect(frame) is { } r ? new Edges(r.X, r.Y, r.X + r.Width, r.Y + r.Height) : null;

        private static double DpiScale(DeskPortalsWindow frame) =>
            DeskPortals.Util.Interop.GetDpiForWindow(new System.Windows.Interop.WindowInteropHelper(frame).Handle) / 96.0;

        private static Edges WorkArea(MonitorInfo m) => new(m.WorkArea.X, m.WorkArea.Y, m.WorkArea.X + m.WorkArea.Width, m.WorkArea.Y + m.WorkArea.Height);

        private IEnumerable<DeskPortalsWindow> Frames => _controller._subWindows.Where(w => w.IsVisible);

        private List<(DeskPortalsWindow, Edges?, string)> Current() => Frames.Select(f => (f, RectOf(f), f.title.Text ?? "")).ToList();

        private void Rebuild()
        {
            _monitors = MonitorService.GetMonitors();
            if (_monitors.Count == 0) return;
            _originX = _monitors.Min(m => m.Bounds.X);
            _originY = _monitors.Min(m => m.Bounds.Y);
            double width = _monitors.Max(m => m.Bounds.X + m.Bounds.Width) - _originX;
            double height = _monitors.Max(m => m.Bounds.Y + m.Bounds.Height) - _originY;
            _scale = Math.Min(660 / width, 360 / height);
            Preview.Width = width * _scale;
            Preview.Height = height * _scale;
            Preview.Children.Clear();
            foreach (var m in _monitors)
            {
                var screen = new Border { BorderThickness = new Thickness(1), Opacity = 0.6 };
                screen.SetResourceReference(Border.BorderBrushProperty, "ControlStrokeColorDefaultBrush");
                screen.SetResourceReference(Border.BackgroundProperty, "ApplicationBackgroundBrush");
                Put(screen, WorkArea(m));
                Preview.Children.Add(screen);
            }
            _selected.RemoveAll(f => !Frames.Contains(f));
            _boxes.Clear();
            foreach (var frame in Frames)
            {
                if (RectOf(frame) is not Edges rect) continue;
                var box = Box(frame);
                _boxes[frame] = box;
                Put(box, rect);
                Preview.Children.Add(box);
            }
            _shown = Current();
            BuildRows();
            ShowSelection();
        }

        private void Put(FrameworkElement element, Edges r)
        {
            Canvas.SetLeft(element, (r.Left - _originX) * _scale);
            Canvas.SetTop(element, (r.Top - _originY) * _scale);
            element.Width = Math.Max(0, (r.Right - r.Left) * _scale);
            element.Height = Math.Max(0, (r.Bottom - r.Top) * _scale);
        }

        private Border Box(DeskPortalsWindow frame)
        {
            var name = new TextBlock { Text = frame.title.Text, FontSize = 11, Margin = new Thickness(4, 1, 4, 1), TextTrimming = TextTrimming.CharacterEllipsis };
            var corner = new Border { Width = 10, Height = 10, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = System.Windows.VerticalAlignment.Bottom, Cursor = Cursors.SizeNWSE };
            corner.SetResourceReference(Border.BackgroundProperty, "ControlStrokeColorDefaultBrush");
            var content = new Grid();
            content.Children.Add(name);
            content.Children.Add(corner);
            var box = new Border { Child = content, CornerRadius = new CornerRadius(2), Cursor = Cursors.SizeAll };
            box.SetResourceReference(Border.BackgroundProperty, "ControlFillColorSecondaryBrush");
            box.MouseLeftButtonDown += (_, e) =>
            {
                Select(frame, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
                if (RectOf(frame) is not Edges rect) return;
                _resizing = corner.IsMouseOver;
                _grab = e.GetPosition(Preview);
                _from = _to = rect;
                box.CaptureMouse();
            };
            box.MouseMove += (_, e) =>
            {
                if (!box.IsMouseCaptured) return;
                var move = e.GetPosition(Preview) - _grab;
                int dx = (int)Math.Round(move.X / _scale), dy = (int)Math.Round(move.Y / _scale);
                // The same snapping as by hand on the desktop.
                var targets = _monitors.Select(WorkArea).Concat(Frames.Where(f => f != frame).Select(RectOf).OfType<Edges>()).ToList();
                if (_resizing)
                {
                    double dpi = DpiScale(frame);
                    var wanted = _from with
                    {
                        Right = Math.Max(_from.Left + (int)(MinWidthDip * dpi), _from.Right + dx),
                        Bottom = Math.Max(_from.Top + (int)(MinHeightDip * dpi), _from.Bottom + dy),
                    };
                    _to = frame.Instance.Minimized ? wanted with { Bottom = _from.Bottom } : wanted;
                    _to = Snapping.Resize(_to, false, false, true, !frame.Instance.Minimized, targets, SnapDistance);
                }
                else
                {
                    _to = Snapping.Move(new Edges(_from.Left + dx, _from.Top + dy, _from.Right + dx, _from.Bottom + dy), targets, SnapDistance);
                }
                Put(box, _to);
            };
            box.MouseLeftButtonUp += (_, _) =>
            {
                if (!box.IsMouseCaptured) return;
                box.ReleaseMouseCapture();
                if (_to != _from) Apply(new[] { (frame, _to) });
            };
            return box;
        }

        private void Select(DeskPortalsWindow frame, bool add)
        {
            if (!add)
            {
                if (!_selected.Contains(frame)) _selected.Clear();
            }
            else if (_selected.Remove(frame))
            {
                ShowSelection();
                return;
            }
            if (!_selected.Contains(frame)) _selected.Add(frame);
            ShowSelection();
        }

        private void ShowSelection()
        {
            foreach (var (frame, box) in _boxes)
            {
                bool on = _selected.Contains(frame);
                box.BorderThickness = new Thickness(on ? 2 : 1);
                box.SetResourceReference(Border.BorderBrushProperty, on ? "AccentFillColorDefaultBrush" : "ControlStrokeColorDefaultBrush");
            }
            foreach (var check in Rows.Children.OfType<StackPanel>().Select(r => r.Children[0]).OfType<CheckBox>())
            {
                check.IsChecked = _selected.Contains((DeskPortalsWindow)check.Tag);
            }
        }

        // One row per frame: tick to select, then X, Y, width and height in screen pixels (Enter or leaving a box applies).
        private void BuildRows()
        {
            Rows.Children.Clear();
            foreach (var frame in _boxes.Keys)
            {
                if (RectOf(frame) is not Edges rect) continue;
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                var check = new CheckBox
                {
                    Width = 240,
                    Tag = frame,
                    Content = new TextBlock { Text = frame.title.Text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 210 },
                };
                check.Click += (_, _) =>
                {
                    if (check.IsChecked == true) Select(frame, add: true);
                    else
                    {
                        _selected.Remove(frame);
                        ShowSelection();
                    }
                };
                row.Children.Add(check);
                var boxes = new List<TextBox>();
                foreach (var (label, value) in new[] { ("X", rect.Left), ("Y", rect.Top), ("W", rect.Right - rect.Left), ("H", rect.Bottom - rect.Top) })
                {
                    row.Children.Add(new TextBlock { Text = label, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0) });
                    var box = new TextBox { Width = 64, Text = value.ToString(), Tag = value };
                    boxes.Add(box);
                    row.Children.Add(box);
                }
                void Typed()
                {
                    var values = new int[4];
                    for (int i = 0; i < 4; i++)
                    {
                        if (!int.TryParse(boxes[i].Text, out values[i]))
                        {
                            Status.Text = "Enter whole numbers.";
                            return;
                        }
                    }
                    if (boxes.Select((b, i) => (int)b.Tag == values[i]).All(same => same)) return;
                    double dpi = DpiScale(frame);
                    int width = Math.Max((int)(MinWidthDip * dpi), values[2]);
                    int height = frame.Instance.Minimized ? rect.Bottom - rect.Top : Math.Max((int)(MinHeightDip * dpi), values[3]);
                    Apply(new[] { (frame, new Edges(values[0], values[1], values[0] + width, values[1] + height)) });
                }
                foreach (var box in boxes)
                {
                    box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Typed(); } };
                    box.LostKeyboardFocus += (_, e) => { if (e.NewFocus is not TextBox next || !boxes.Contains(next)) Typed(); };
                }
                Rows.Children.Add(row);
            }
            if (Rows.Children.Count == 0) Rows.Children.Add(new TextBlock { Text = "No frames yet.", Opacity = 0.7 });
        }

        private void ArrangeSelected(Arrangement how)
        {
            var frames = _selected.Where(f => RectOf(f) != null).ToList();
            if (frames.Count == 0)
            {
                Status.Text = "Select a frame first.";
                return;
            }
            var rects = frames.Select(f => RectOf(f)!.Value).ToList();
            var at = new RectState { X = rects[0].Left, Y = rects[0].Top, Width = rects[0].Right - rects[0].Left, Height = rects[0].Bottom - rects[0].Top };
            var page = WorkArea(Placement.MonitorAt(at, _monitors) ?? _monitors[0]);
            var result = Arranging.Apply(rects, page, how);
            // A minimized frame is only its title bar: it keeps that height.
            Apply(frames.Select((f, i) => (f, f.Instance.Minimized ? result[i] with { Bottom = result[i].Top + rects[i].Bottom - rects[i].Top } : result[i])).ToArray());
        }

        private void Apply(IEnumerable<(DeskPortalsWindow Frame, Edges Rect)> changes)
        {
            Status.Text = "";
            foreach (var (frame, rect) in changes)
            {
                if (RectOf(frame) == rect) continue;
                var state = new RectState { X = rect.Left, Y = rect.Top, Width = rect.Right - rect.Left, Height = rect.Bottom - rect.Top };
                if (!Placement.CentreOnAnyMonitor(state, _monitors))
                {
                    Status.Text = "That would put a frame off every screen, so it was not moved.";
                    continue;
                }
                _controller.Monitors.SetRect(frame, rect);
            }
            // After the frames have settled (a frame docked to the bottom moves once more after a resize).
            Dispatcher.BeginInvoke(new Action(Rebuild), System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
    }
}
