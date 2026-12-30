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
        private bool _isValidTitleBarColor = false;
        private bool _isValidTitleTextColor = false;
        private bool _isValidTitleTextAlignment = true;
        private bool _isValidBorderColor = false;
        private bool _isValidActiveBorderColor = false;
        private bool _isValidActiveBackgroundColor = false;
        private bool _isValidActiveTitleTextColor = false;
        private bool _isValidListViewBackgroundColor = true;
        private bool _isValidListViewFontColor = true;
        private bool _initDone = false;
        public ObservableCollection<string> FontList;

        // Edit several frames at once: the ticked frames take this frame's style now and on every change.
        private readonly List<DeskPortalsWindow> _targets = new();
        private bool _targetsBusy;
        private static readonly string[] SyncedProps = typeof(DeskPortals.Core.Config.FrameDefaults).GetProperties()
            .Select(p => p.Name).Where(n => n != "SortBy" && n != "FolderOrder")
            .Concat(new[] { "ShowShortcutArrow", "CheckFolderSize" }).ToArray();

        public FrameSettingsDialog(DeskPortalsWindow frame)
        {
            InitializeComponent();
            DeskPortals.Util.Theme.ApplyFluentDialog(this);
            // DataContext = this;
            _frame = frame;
            _instance = frame.Instance;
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
            BuildTargets();
            _initDone = true;
        }

        private void BuildTargets()
        {
            var others = MainWindow._controller._subWindows.Where(w => w != _frame).ToList();
            if (_instance.SettingDefault || others.Count == 0)
            {
                TargetsCard.Visibility = Visibility.Collapsed;
                return;
            }
            var all = new System.Windows.Controls.CheckBox { Content = "All other frames", Padding = new Thickness(0), Margin = new Thickness(0, 0, 16, 8), FontWeight = FontWeights.SemiBold };
            var boxes = new List<System.Windows.Controls.CheckBox>();
            TargetPanel.Children.Add(all);
            foreach (var w in others)
            {
                var name = string.IsNullOrEmpty(w.Instance.TitleText) ? w.Instance.Name : w.Instance.TitleText;
                var box = new System.Windows.Controls.CheckBox { Content = new TextBlock { Text = name, MaxWidth = 240, TextTrimming = TextTrimming.CharacterEllipsis }, ToolTip = name, Tag = w, Padding = new Thickness(0), Margin = new Thickness(0, 0, 16, 8) };
                RoutedEventHandler changed = (_, _) =>
                {
                    if (_targetsBusy) return;
                    _targets.Clear();
                    _targets.AddRange(boxes.Where(b => b.IsChecked == true).Select(b => (DeskPortalsWindow)b.Tag));
                    _targetsBusy = true;
                    all.IsChecked = _targets.Count == boxes.Count ? true : (bool?)false;
                    _targetsBusy = false;
                    SyncTargets();
                };
                box.Checked += changed;
                box.Unchecked += changed;
                boxes.Add(box);
                TargetPanel.Children.Add(box);
            }
            RoutedEventHandler allChanged = (_, _) =>
            {
                if (_targetsBusy) return;
                bool on = all.IsChecked == true;
                _targetsBusy = true;
                foreach (var b in boxes) b.IsChecked = on;
                _targetsBusy = false;
                _targets.Clear();
                if (on) _targets.AddRange(boxes.Select(b => (DeskPortalsWindow)b.Tag));
                SyncTargets();
            };
            all.Checked += allChanged;
            all.Unchecked += allChanged;
        }

        private void SyncTargets()
        {
            if (!_initDone || _targets.Count == 0) return;
            foreach (var w in _targets)
            {
                try
                {
                    foreach (var name in SyncedProps)
                    {
                        var pi = typeof(Instance).GetProperty(name);
                        if (pi == null || !pi.CanWrite) continue;
                        pi.SetValue(w.Instance, pi.GetValue(_instance));
                    }
                    ApplyLook(w);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("SyncTargets: " + ex.Message);
                }
            }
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
            if (!_initDone) return;
            ValidateSettings();
        }
        private void TextChangedHandler(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            ValidateSettings();
        }
        private void TitleTextAlignmentComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            ValidateSettings();
        }

        private void BorderEnabledCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            //  BorderColorTextBox.IsEnabled = BorderEnabledCheckBox.IsChecked == true;
            ValidateSettings();
        }
        private void ActiveBorderEnabledCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            // ActiveBorderColorTextBox.IsEnabled = ActiveBorderEnabledCheckBox.IsChecked == true;
            ValidateSettings();
        }
        private void ActiveTitleTextEnabledCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            //  ActiveTitleTextColorTextBox.IsEnabled = ActiveTitleTextEnabledCheckBox.IsChecked == true;
            ValidateSettings();
        }
        private void ActiveBackgroundEnabledCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            //  ActiveBackgroundColorTextBox.IsEnabled = ActiveBackgroundEnabledCheckBox.IsChecked == true;
            ValidateSettings();
        }

        private void ValidateSettings()
        {
            _instance.AnimationSpeed = AnimationSpeedSlider.Value * 0.25;
            AnimationSpeedLabel.Content = _instance.AnimationSpeed == 0 ? "OFF" : "x" + _instance.AnimationSpeed;
            _instance.IdleOpacity = IdleOpacitySlider.Value == 0 ? 0.002 :(IdleOpacitySlider.Value / 10);
            IdleOpacityLabel.Content = _instance.IdleOpacity * 100 + "%";
            _instance.IconSize = (int)(IconSizeSlider.Value * 4);
            IconSizeLabel.Content = _instance.IconSize;

            _frame.AnimateWindowOpacity(_instance.IdleOpacity, _instance.AnimationSpeed);
            _isValidTitleBarColor = TryParseColor(string.IsNullOrEmpty(TitleBarColorTextBox.Text) ? "#0C000000" : TitleBarColorTextBox.Text, TitleBarColorTextBox);
            _isValidTitleTextColor = TryParseColor(string.IsNullOrEmpty(TitleTextColorTextBox.Text) ? "#FFFFFF" : TitleTextColorTextBox.Text, TitleTextColorTextBox);
            _isValidBorderColor = BorderEnabledCheckBox.IsChecked == true ? TryParseColor(string.IsNullOrEmpty(BorderColorTextBox.Text) ? "#FFFFFF" : BorderColorTextBox.Text, BorderColorTextBox) : true;
            _isValidActiveBorderColor = ActiveBorderEnabledCheckBox.IsChecked == true ? TryParseColor(string.IsNullOrEmpty(ActiveBorderColorTextBox.Text) ? "#FFFFFF" : ActiveBorderColorTextBox.Text, ActiveBorderColorTextBox) : true;
            _isValidActiveBackgroundColor = ActiveBackgroundEnabledCheckBox.IsChecked == true ? TryParseColor(string.IsNullOrEmpty(ActiveBackgroundColorTextBox.Text) ? "#FFFFFF" : ActiveBackgroundColorTextBox.Text, ActiveBackgroundColorTextBox) : true;
            _isValidActiveTitleTextColor = ActiveTitleTextEnabledCheckBox.IsChecked == true ? TryParseColor(string.IsNullOrEmpty(ActiveTitleTextColorTextBox.Text) ? "#FFFFFF" : ActiveTitleTextColorTextBox.Text, ActiveTitleTextColorTextBox) : true;

            _isValidTitleTextAlignment = TitleTextAlignmentComboBox.SelectedIndex >= 0;
            _isValidListViewBackgroundColor = TryParseColor(string.IsNullOrEmpty(ListViewBackgroundColorTextBox.Text) ? "#0C000000" : ListViewBackgroundColorTextBox.Text, ListViewBackgroundColorTextBox);
            _isValidListViewFontColor = TryParseColor(string.IsNullOrEmpty(ListViewFontColorTextBox.Text) ? "#FFFFFF" : ListViewFontColorTextBox.Text, ListViewFontColorTextBox);

            if (_isValidTitleBarColor && _isValidTitleTextColor && _isValidTitleTextAlignment &&
                _isValidBorderColor && _isValidActiveBorderColor && _isValidActiveBackgroundColor && _isValidActiveTitleTextColor &&
                _isValidListViewBackgroundColor && _isValidListViewFontColor)
            {
                _instance.TitleBarColor = string.IsNullOrEmpty(TitleBarColorTextBox.Text) ? "#0C000000" : TitleBarColorTextBox.Text;
                _instance.TitleTextColor = string.IsNullOrEmpty(TitleTextColorTextBox.Text) ? "#FFFFFF" : TitleTextColorTextBox.Text;

                _instance.BorderColor = BorderColorTextBox.Text;
                _instance.ActiveBorderColor = ActiveBorderColorTextBox.Text;
                _instance.ActiveBackgroundColor = ActiveBackgroundColorTextBox.Text;
                _instance.ActiveTitleTextColor = ActiveTitleTextColorTextBox.Text;
                _instance.BorderEnabled = BorderEnabledCheckBox.IsChecked == true;
                _instance.ActiveBorderEnabled = ActiveBorderEnabledCheckBox.IsChecked == true;
                _instance.ActiveBackgroundEnabled = ActiveBackgroundEnabledCheckBox.IsChecked == true;
                _instance.ActiveTitleTextEnabled = ActiveTitleTextEnabledCheckBox.IsChecked == true;
                _instance.TitleTextAlignment = (System.Windows.HorizontalAlignment)TitleTextAlignmentComboBox.SelectedIndex;
                _instance.TitleText = TitleTextBox.Text;

                _instance.ListViewBackgroundColor = string.IsNullOrEmpty(ListViewBackgroundColorTextBox.Text) ? "#0C000000" : ListViewBackgroundColorTextBox.Text;
                _instance.ListViewFontColor = string.IsNullOrEmpty(ListViewFontColorTextBox.Text) ? "#FFFFFF" : ListViewFontColorTextBox.Text;
                _instance.Opacity = ((Color)System.Windows.Media.ColorConverter.ConvertFromString(_instance.ListViewBackgroundColor)).A;
                _instance.TitleFontSize = ParseTitleFontSize();
                _frame.titleBar.Background = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(_instance.TitleBarColor));
                _frame.title.Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(_instance.TitleTextColor));
                _frame.UpdateTitle();

                _frame.WindowBackground.Background = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(_instance.ListViewBackgroundColor)); ;


                TitleBarColorTextBoxIcon.Fill = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(_instance.TitleBarColor));
                TitleTextColorTextBoxIcon.Fill = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(_instance.TitleTextColor));
                ListViewBackgroundColorTextBoxIcon.Fill = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(_instance.ListViewBackgroundColor));
                ListViewFontColorTextBoxIcon.Fill = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(_instance.ListViewFontColor));
                BorderColorTextBoxIcon.Fill = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(TryParseColor(BorderColorTextBox.Text, BorderColorTextBox) ? _instance.BorderColor : "#FFFFFF"));
                ActiveBorderColorTextBoxIcon.Fill = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(TryParseColor(ActiveBorderColorTextBox.Text, ActiveBorderColorTextBox) ? _instance.ActiveBorderColor : "#FFFFFF"));
                ActiveBackgroundColorTextBoxIcon.Fill = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(TryParseColor(ActiveBackgroundColorTextBox.Text, ActiveBackgroundColorTextBox) ? _instance.ActiveBackgroundColor : "#FFFFFF"));
                ActiveTitleTextColorTextBoxIcon.Fill = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(TryParseColor(ActiveTitleTextColorTextBox.Text, ActiveTitleTextColorTextBox) ? _instance.ActiveTitleTextColor : "#FFFFFF"));
                SyncTargets();
            }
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

        private double ParseTitleFontSize()
        {
            return double.TryParse(TitleFontSizeNumberBox.Text, out double size) ? Math.Clamp(size, 8, 72) : 12;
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
        private void ChangeStyleDropDownButton_Click(object sender, RoutedEventArgs e)
        {
            if (MainWindow._controller.Instances.Count <= 1)
                return;

            ContextMenu contextMenu = new ContextMenu();
            foreach (var instance in MainWindow._controller.Instances)
            {
                if (instance.GetHashCode() == _instance.GetHashCode()) continue;
                var menuItem = new MenuItem
                {
                    Header = instance.TitleText ?? instance.Name,
                };
                menuItem.Click += (s, e) =>
                {
                    AnimationSpeedSlider.Value = instance.AnimationSpeed * 4;
                    AnimationSpeedLabel.Content = instance.AnimationSpeed == 0.0 ? "OFF" : "x" + instance.AnimationSpeed;
                    IdleOpacitySlider.Value = instance.IdleOpacity * 10;
                    IdleOpacityLabel.Content = instance.IdleOpacity * 100 + "%";
                    IconSizeSlider.Value = instance.IconSize / 4;
                    IconSizeLabel.Content = instance.IconSize;
                    TitleBarColorTextBox.Text = instance.TitleBarColor;
                    TitleTextColorTextBox.Text = instance.TitleTextColor;
                    ListViewBackgroundColorTextBox.Text = instance.ListViewBackgroundColor;
                    ListViewFontColorTextBox.Text = instance.ListViewFontColor;
                    BorderColorTextBox.Text = instance.BorderColor;
                    ActiveBorderColorTextBox.Text = instance.ActiveBorderColor;
                    ActiveBackgroundColorTextBox.Text = instance.ActiveBackgroundColor;
                    ActiveTitleTextColorTextBox.Text = instance.ActiveTitleTextColor;
                    BorderEnabledCheckBox.IsChecked = instance.BorderEnabled;
                    ActiveBorderEnabledCheckBox.IsChecked = instance.ActiveBorderEnabled;
                    ActiveBackgroundEnabledCheckBox.IsChecked = instance.ActiveBackgroundEnabled;
                    ActiveTitleTextEnabledCheckBox.IsChecked = instance.ActiveTitleTextEnabled;
                    TitleFontSizeNumberBox.Text = (instance.TitleFontSize).ToString();
                    TitleTextAutoSuggestionBox.Text = instance.TitleFontFamily;
                    ItemTextAutoSuggestionBox.Text = instance.ItemFontFamily;
                    TitleTextAlignmentComboBox.SelectedIndex = (int)instance.TitleTextAlignment;
                    ShowShortcutArrowCheckBox.IsChecked = instance.ShowShortcutArrow;
                    CheckFolderSizeCheckBox.IsChecked = instance.CheckFolderSize;

                };
                contextMenu.Items.Add(menuItem);
            }
            contextMenu.Resources.MergedDictionaries.Add(DeskPortals.Util.Theme.Look());
            contextMenu.PlacementTarget = ChangeStyleDropDownButton;
            contextMenu.IsOpen = true;
        }
        private async void ChangePosition(object sender, TextChangedEventArgs args)
        {
            await _frame.AdjustPositionAsync();
        }

    }
}