using Microsoft.Win32;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using DeskPortals.ColorPicker;
using System.IO;
using System.Drawing.Text;
using System.Collections.ObjectModel;
using Brush = System.Windows.Media.Brush;
using System.Windows.Controls;
using TextBox = System.Windows.Controls.TextBox;
namespace DeskPortals
{
    public partial class FrameSettingsDialog : Window
    {
        private DeskPortalsWindow _frame;
        private Instance _instance;
        private bool _initDone = false;
        public ObservableCollection<string> FontList;

        private readonly List<DeskPortalsWindow> _targets;
        private readonly Dictionary<string, object?> _baseline = new();
        internal static readonly string[] SyncedProps = typeof(DeskPortals.Core.Config.FrameDefaults).GetProperties()
            .Select(p => p.Name).Where(n => n != "SortBy" && n != "FolderOrder")
            .Concat(new[] { "ShowShortcutArrow", "CheckFolderSize" }).ToArray();

        public FrameSettingsDialog(DeskPortalsWindow frame, IEnumerable<DeskPortalsWindow>? others = null)
        {
            InitializeComponent();
            DeskPortals.Util.Theme.ApplyFluentDialog(this);
            // DataContext = this;
            _frame = frame;
            _instance = frame.Instance;
            _targets = others?.ToList() ?? new();
            if (_targets.Count > 0)
            {
                var names = string.Join(", ", _targets.Prepend(frame).Select(w => w.title.Text));
                if (names.Length > 80) names = names.Substring(0, 77) + "...";
                TargetsHint.Text = $"Editing {_targets.Count + 1} frames: {names}. Only the settings you change are applied.";
                TargetsHint.Visibility = Visibility.Visible;
                TitleRow.Visibility = ChangeFolderButton.Visibility = Visibility.Collapsed;
            }
            DataContext = _instance;

            if (_instance.Folder == "empty" || _instance.IsHtml)
            {
                ChangeFolderButton.Visibility = Visibility.Collapsed;
            }
            if (_instance.SettingDefault)
            {
                TitleRow.Visibility = Visibility.Collapsed;
            }
            AnimationSpeedSlider.Value = _instance.AnimationSpeed * 4;
            AnimationSpeedLabel.Content = _instance.AnimationSpeed == 0.0 ? "OFF" : "x" + _instance.AnimationSpeed;
            IdleOpacitySlider.Value = _instance.IdleOpacity * 10;
            IdleOpacityLabel.Content = _instance.IdleOpacity * 100 + "%";
            IconSizeSlider.Value = _instance.IconSize / 4;
            IconSizeLabel.Content = _instance.IconSize;

            frame.AnimateWindowOpacity(_instance.IdleOpacity, _instance.AnimationSpeed);



            TitleBarColorTextBox.Text = _instance.TitleBarColor;
            TitleTextColorTextBox.Text = _instance.TitleTextColor;
            ListViewBackgroundColorTextBox.Text = _instance.ListViewBackgroundColor;
            ListViewFontColorTextBox.Text = _instance.ListViewFontColor;
            BorderColorTextBox.Text = _instance.BorderColor;
            ActiveBorderColorTextBox.Text = _instance.ActiveBorderColor;
            ActiveBackgroundColorTextBox.Text = _instance.ActiveBackgroundColor;
            ActiveTitleTextColorTextBox.Text = _instance.ActiveTitleTextColor;
            BorderEnabledCheckBox.IsChecked = _instance.BorderEnabled;
            ActiveBorderEnabledCheckBox.IsChecked = _instance.ActiveBorderEnabled;
            ActiveBackgroundEnabledCheckBox.IsChecked = _instance.ActiveBackgroundEnabled;
            ActiveTitleTextEnabledCheckBox.IsChecked = _instance.ActiveTitleTextEnabled;
            TitleTextBox.Text = _instance.TitleText ?? _instance.Name;
            TitleFontSizeNumberBox.Text = (_instance.TitleFontSize).ToString();
            TitleTextAlignmentComboBox.SelectedIndex = (int)_instance.TitleTextAlignment;

            ShowDisplayNameCheckBox.IsChecked = _instance.ShowDisplayName;
            ShowShortcutArrowCheckBox.IsChecked = _instance.ShowShortcutArrow;
            CheckFolderSizeCheckBox.IsChecked = _instance.CheckFolderSize;

            TitleTextAutoSuggestionBox.Text = _instance.TitleFontFamily;
            ItemTextAutoSuggestionBox.Text = _instance.ItemFontFamily;
            _frame.title.FontSize = _instance.TitleFontSize;
            _frame.title.TextWrapping = TextWrapping.Wrap;

            double titleBarHeight = Math.Max(30, _instance.TitleFontSize * 1.5);
            _frame.titleBar.Height = titleBarHeight;
            double scrollViewerMargin = titleBarHeight + 5;
            _frame.scrollViewer.Margin = new Thickness(0, scrollViewerMargin, 0, 0);

            TitleFontSizeNumberBox.TextChanged += (sender, args) =>
            {
                if (double.TryParse(TitleFontSizeNumberBox.Text, out double size) && size >= 8 && size <= 72)
                {
                    _instance.TitleFontSize = size;
                    _frame.title.FontSize = size;
                    _frame.title.TextWrapping = TextWrapping.Wrap;

                    double titleBarHeight = Math.Max(30, size * 1.5);
                    _frame.titleBar.Height = titleBarHeight;

                    double scrollViewerMargin = titleBarHeight + 5;
                    _frame.scrollViewer.Margin = new Thickness(0, scrollViewerMargin, 0, 0);
                    SyncTargets();
                }
            };


            FontList = new ObservableCollection<string>();
            InstalledFontCollection fonts = new InstalledFontCollection();
            foreach (System.Drawing.FontFamily font in fonts.Families)
            {
                FontList.Add(font.Name);
            }

            TitleTextAutoSuggestionBox.ItemsSource = FontList;
            TitleTextAutoSuggestionBox.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((sender, args) =>
            {
                if (TitleTextAutoSuggestionBox.Text != null)
                {
                    _frame.title.FontFamily = new System.Windows.Media.FontFamily(TitleTextAutoSuggestionBox.Text);
                    _instance.TitleFontFamily = TitleTextAutoSuggestionBox.Text;
                    SyncTargets();
                }
                else
                {
                    _frame.title.FontFamily = new System.Windows.Media.FontFamily(TitleTextAutoSuggestionBox.Text);

                }
            }));
            ItemTextAutoSuggestionBox.ItemsSource = FontList;
            ItemTextAutoSuggestionBox.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((sender, args) =>
            {
                if (ItemTextAutoSuggestionBox.Text != null)
                {
                    _frame.Resources["ItemFont"] = new System.Windows.Media.FontFamily(ItemTextAutoSuggestionBox.Text);
                    _instance.ItemFontFamily = ItemTextAutoSuggestionBox.Text;
                    SyncTargets();
                }
                else
                {
                    _frame.Resources["ItemFont"] = new System.Windows.Media.FontFamily(ItemTextAutoSuggestionBox.Text);
                }
            }));
            ValidateSettings(null);
            if (_targets.Count > 0)
                foreach (var name in SyncedProps)
                    _baseline[name] = typeof(Instance).GetProperty(name)!.GetValue(_instance);
            _initDone = true;
        }

        private void SyncTargets()
        {
            if (!_initDone || _targets.Count == 0) return;
            var changed = new List<string>();
            foreach (var name in SyncedProps)
            {
                var value = typeof(Instance).GetProperty(name)!.GetValue(_instance);
                if (Equals(value, _baseline[name])) continue;
                _baseline[name] = value;
                changed.Add(name);
            }
            if (changed.Count == 0) return;
            foreach (var target in _targets) CopyStyle(_instance, target, changed);
        }

        internal static void CopyStyle(Instance source, DeskPortalsWindow target, IEnumerable<string>? changed = null)
        {
            foreach (var name in changed ?? SyncedProps)
            {
                var property = typeof(Instance).GetProperty(name)!;
                property.SetValue(target.Instance, property.GetValue(source));
            }
            ApplyLook(target);
        }

        // The same live updates the dialog does for its own frame.
        private static void ApplyLook(DeskPortalsWindow w)
        {
            var i = w.Instance;
            SolidColorBrush Paint(string c) => new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(c));
            w.titleBar.Background = Paint(i.TitleBarColor);
            w.title.Foreground = Paint(i.TitleTextColor);
            w.title.FontSize = i.TitleFontSize;
            w.title.TextWrapping = TextWrapping.Wrap;
            double barHeight = Math.Max(30, i.TitleFontSize * 1.5);
            w.titleBar.Height = barHeight;
            w.scrollViewer.Margin = new Thickness(0, barHeight + 5, 0, 0);
            try { if (!string.IsNullOrEmpty(i.TitleFontFamily)) w.title.FontFamily = new System.Windows.Media.FontFamily(i.TitleFontFamily); } catch { }
            try { if (!string.IsNullOrEmpty(i.ItemFontFamily)) w.Resources["ItemFont"] = new System.Windows.Media.FontFamily(i.ItemFontFamily); } catch { }
            w.WindowBackground.Background = Paint(i.ListViewBackgroundColor);
            w.UpdateTitle();
            w.AnimateWindowOpacity(i.IdleOpacity, i.AnimationSpeed);
        }

        private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_initDone) ValidateSettings(sender);
        }
        private void TextChangedHandler(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_initDone) ValidateSettings(sender);
        }
        private void TitleTextAlignmentComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_initDone) ValidateSettings(sender);
        }

        private void BorderEnabledCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            //  BorderColorTextBox.IsEnabled = BorderEnabledCheckBox.IsChecked == true;
            if (_initDone) ValidateSettings(sender);
        }
        private void ActiveBorderEnabledCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            // ActiveBorderColorTextBox.IsEnabled = ActiveBorderEnabledCheckBox.IsChecked == true;
            if (_initDone) ValidateSettings(sender);
        }
        private void ActiveTitleTextEnabledCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            //  ActiveTitleTextColorTextBox.IsEnabled = ActiveTitleTextEnabledCheckBox.IsChecked == true;
            if (_initDone) ValidateSettings(sender);
        }
        private void ActiveBackgroundEnabledCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            //  ActiveBackgroundColorTextBox.IsEnabled = ActiveBackgroundEnabledCheckBox.IsChecked == true;
            if (_initDone) ValidateSettings(sender);
        }

        private void ValidateSettings(object? sender)
        {
            if (sender == AnimationSpeedSlider) _instance.AnimationSpeed = AnimationSpeedSlider.Value * 0.25;
            AnimationSpeedLabel.Content = _instance.AnimationSpeed == 0 ? "OFF" : "x" + _instance.AnimationSpeed;
            if (sender == IdleOpacitySlider) _instance.IdleOpacity = IdleOpacitySlider.Value == 0 ? 0.002 :(IdleOpacitySlider.Value / 10);
            IdleOpacityLabel.Content = _instance.IdleOpacity * 100 + "%";
            if (sender == IconSizeSlider) _instance.IconSize = (int)(IconSizeSlider.Value * 4);
            IconSizeLabel.Content = _instance.IconSize;


            void UpdateColor(TextBox box, System.Windows.Shapes.Rectangle icon, string fallback, Action<string> set)
            {
                if (sender != null && sender != box) return;
                string color = string.IsNullOrEmpty(box.Text) ? fallback : box.Text;
                if (!TryParseColor(color, box)) return;
                icon.Fill = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(color));
                if (sender == box) set(color);
            }

            UpdateColor(TitleBarColorTextBox, TitleBarColorTextBoxIcon, "#0C000000", value => _instance.TitleBarColor = value);
            UpdateColor(TitleTextColorTextBox, TitleTextColorTextBoxIcon, "#FFFFFF", value => _instance.TitleTextColor = value);
            UpdateColor(BorderColorTextBox, BorderColorTextBoxIcon, "#FFFFFF", value => _instance.BorderColor = value);
            UpdateColor(ActiveBorderColorTextBox, ActiveBorderColorTextBoxIcon, "#FFFFFF", value => _instance.ActiveBorderColor = value);
            UpdateColor(ActiveBackgroundColorTextBox, ActiveBackgroundColorTextBoxIcon, "#FFFFFF", value => _instance.ActiveBackgroundColor = value);
            UpdateColor(ActiveTitleTextColorTextBox, ActiveTitleTextColorTextBoxIcon, "#FFFFFF", value => _instance.ActiveTitleTextColor = value);
            UpdateColor(ListViewBackgroundColorTextBox, ListViewBackgroundColorTextBoxIcon, "#0C000000", value => _instance.ListViewBackgroundColor = value);
            UpdateColor(ListViewFontColorTextBox, ListViewFontColorTextBoxIcon, "#FFFFFF", value => _instance.ListViewFontColor = value);
            if (sender == ListViewBackgroundColorTextBox)
                _instance.Opacity = ((Color)System.Windows.Media.ColorConverter.ConvertFromString(_instance.ListViewBackgroundColor)).A;

            if (sender == BorderEnabledCheckBox) _instance.BorderEnabled = BorderEnabledCheckBox.IsChecked == true;
            if (sender == ActiveBorderEnabledCheckBox) _instance.ActiveBorderEnabled = ActiveBorderEnabledCheckBox.IsChecked == true;
            if (sender == ActiveBackgroundEnabledCheckBox) _instance.ActiveBackgroundEnabled = ActiveBackgroundEnabledCheckBox.IsChecked == true;
            if (sender == ActiveTitleTextEnabledCheckBox) _instance.ActiveTitleTextEnabled = ActiveTitleTextEnabledCheckBox.IsChecked == true;
            if (sender == TitleTextAlignmentComboBox && TitleTextAlignmentComboBox.SelectedIndex >= 0)
                _instance.TitleTextAlignment = (System.Windows.HorizontalAlignment)TitleTextAlignmentComboBox.SelectedIndex;
            if (sender == TitleTextBox) _instance.TitleText = TitleTextBox.Text;

            if (!_initDone) return;
            ApplyLook(_frame);
            SyncTargets();
        }

        private bool TryParseColor(string colorText, TextBox tb)
        {
            try
            {
                new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(colorText));
                tb.ClearValue(System.Windows.Controls.Control.BorderBrushProperty); // back to the theme's colours
                tb.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
                return true;
            }
            catch
            {
                tb.BorderBrush = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#FFF96A6A"));
                tb.Background = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#0FD82B2B"));
                return false;
            }
        }

        private void OpenColorPicker(System.Windows.Controls.TextBox textbox)
        {
            ColorCard.Children.Clear();
            var colorPicker = new ColorPicker.ColorPicker(textbox);
            ColorCard.Children.Add(colorPicker);
            uiFlyout.IsOpen = true;
        }

        private void BorderColorButton_Click(object sender, RoutedEventArgs e)
        {
            if (BorderEnabledCheckBox.IsChecked == false) return;
            OpenColorPicker(BorderColorTextBox);
        }

        private void ActiveBorderColorButton_Click(object sender, RoutedEventArgs e)
        {
            if (ActiveBorderEnabledCheckBox.IsChecked == false) return;
            OpenColorPicker(ActiveBorderColorTextBox);
        }
        private void ActiveBackgroundColorButton_Click(object sender, RoutedEventArgs e)
        {
            if (ActiveBackgroundEnabledCheckBox.IsChecked == false) return;
            OpenColorPicker(ActiveBackgroundColorTextBox);
        }
        private void ActiveTitleTextColorButton_Click(object sender, RoutedEventArgs e)
        {
            if (ActiveTitleTextEnabledCheckBox.IsChecked == false) return;
            OpenColorPicker(ActiveTitleTextColorTextBox);
        }
        private void FilesBackgroundColorButton_Click(object sender, RoutedEventArgs e)
        {
            ColorCard.Children.Clear();
            OpenColorPicker(ListViewBackgroundColorTextBox);
        }

        private void TitleTextColorButton_Click(object sender, RoutedEventArgs e)
        {
            OpenColorPicker(TitleTextColorTextBox);
        }

        private void TitleBarColorButton_Click(object sender, RoutedEventArgs e)
        {
            OpenColorPicker(TitleBarColorTextBox);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = true;
        }

        private void ShowDisplayNameCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            _instance.ShowDisplayName = ShowDisplayNameCheckBox.IsChecked ?? true;
            SyncTargets();
        }
        private void ShowShortcutArrowCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            _instance.ShowShortcutArrow = true;
            SyncTargets();
        }
        private void ShowShortcutArrowCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            _instance.ShowShortcutArrow = false;
            SyncTargets();
        }
        private void CheckFolderSizeCheckBox_Checkked(object sender, RoutedEventArgs e)
        {
            _instance.CheckFolderSize = true;
            SyncTargets();
        }
        private void CheckFolderSizeCheckBox_Uncheckked(object sender, RoutedEventArgs e)
        {
            _instance.CheckFolderSize = false;
            SyncTargets();
        }
        private void ChangeFolderButton_Click(object sender, RoutedEventArgs e)
        {
            var folderDialog = new FolderBrowserDialog
            {
                Description = "Select a folder",
                ShowNewFolderButton = true
            };
            if (folderDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                _instance.Folder = folderDialog.SelectedPath;
                _frame._currentFolderPath = _instance.Folder;
                _instance.Name = Path.GetFileName(folderDialog.SelectedPath);
                _instance.TitleText = ""; // A new folder always shows its own name (decision 2026-11-18).
                MainWindow._controller.SaveConfig();
                _frame.LoadFiles(_frame._currentFolderPath);
                _frame.UpdateTitle();
                TitleTextBox.Text = "";
                // DataContext = this;
                _frame.InitializeFileWatchers();
                _frame.PathToBackButton.Visibility = Visibility.Collapsed;
            }
        }

        private void ListViewFontColorButton_Click(object sender, RoutedEventArgs e)
        {
            OpenColorPicker(ListViewFontColorTextBox);
        }

        private void ListViewFontColorTextBoxIcon_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenColorPicker(ListViewFontColorTextBox);
        }

        private void TitleTextColorTextBoxIcon_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenColorPicker(TitleTextColorTextBox);
        }

        private void TitleBarColorTextBoxIcon_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenColorPicker(TitleBarColorTextBox);
        }

        private void ListViewBackgroundColorTextBoxIcon_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenColorPicker(ListViewBackgroundColorTextBox);
        }

        private void BorderColorTextBoxIcon_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenColorPicker(BorderColorTextBox);
        }

        private void ActiveBorderColorTextBoxIcon_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenColorPicker(ActiveBorderColorTextBox);
        }
        private void ActiveBackgroundColorTextBoxIcon_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenColorPicker(ActiveBackgroundColorTextBox);
        }
        private void ActiveTitleTextColorTextBoxIcon_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenColorPicker(ActiveTitleTextColorTextBox);
        }
        private async void ChangePosition(object sender, TextChangedEventArgs args)
        {
            if (!_initDone || sender is not TextBox box || !box.IsKeyboardFocusWithin) return;
            var binding = box.GetBindingExpression(TextBox.TextProperty)!;
            binding.UpdateSource();
            if (binding.HasError) return;
            var property = typeof(Instance).GetProperty(binding.ParentBinding.Path.Path)!;
            var value = property.GetValue(_instance);
            await _frame.AdjustPositionAsync();
            foreach (var target in _targets)
            {
                property.SetValue(target.Instance, value);
                await target.AdjustPositionAsync();
            }
        }

    }
}