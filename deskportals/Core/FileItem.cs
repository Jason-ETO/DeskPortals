using System.ComponentModel;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows;
using Brushes = System.Windows.Media.Brushes;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace DeskPortals.Core
{
    public class FileItem : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        private bool _isMoveBarVisible;
        private bool _isSelected;
        private bool _isRenaming = false;
        public bool IsNotRenaming => !_isRenaming;
        public bool IsFolder { get; set; }
        private Brush _background = Brushes.Transparent;
        private int _maxHeight = 40;
        private TextTrimming _textTrimming = TextTrimming.CharacterEllipsis;
        private string? _displayName;
        private string? _name;
        public string? FullPath { get; set; }
        private BitmapSource? _thumbnail;
        private long _itemSize;
        private string _displaySize = "";

        /// <summary>Icon cache key of the icon this item should show (IconCache); the icon arrives later on a miss.</summary>
        public string? IconKey { get; set; }

        // Icons and folder sizes arrive after the item is shown, so they notify.
        public BitmapSource? Thumbnail
        {
            get => _thumbnail;
            set
            {
                if (_thumbnail == value) return;
                _thumbnail = value;
                OnPropertyChanged(nameof(Thumbnail));
            }
        }
        public DateTime DateModified { get; set; }
        public DateTime DateCreated { get; set; }
        public string? FileType { get; set; }
        public long ItemSize
        {
            get => _itemSize;
            set
            {
                if (_itemSize == value) return;
                _itemSize = value;
                OnPropertyChanged(nameof(ItemSize));
            }
        }
        public string DisplaySize
        {
            get => _displaySize;
            set
            {
                if (_displaySize == value) return;
                _displaySize = value;
                OnPropertyChanged(nameof(DisplaySize));
            }
        }

        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                OnPropertyChanged(nameof(Name));
                OnPropertyChanged(nameof(DisplayName));
            }
        }

        public bool IsRenaming
        {
            get => _isRenaming;
            set
            {
                _isRenaming = value;
                OnPropertyChanged(nameof(IsRenaming));
                OnPropertyChanged(nameof(IsNotRenaming));
            }
        }
        public bool IsMoveBarVisible
        {
            get => _isMoveBarVisible;
            set
            {
                if (_isMoveBarVisible != value)
                {
                    _isMoveBarVisible = value;
                    OnPropertyChanged(nameof(IsMoveBarVisible));
                }
            }
        }
        public string DisplayName
        {
            get => _name;
            set
            {
                _displayName = value;
                OnPropertyChanged(nameof(DisplayName));
            }
        }

        // Hover and selection colours like File Explorer's, following the app theme (decision 2026-11-18):
        // Explorer's dark-mode greys, or its light blue made see-through so white names stay readable on the
        // wallpaper. The item's border is the same colour, twice as opaque (ItemBackgroundToBorderConverter).
        public static SolidColorBrush HoverBrush { get; private set; } = Frozen(Color.FromArgb(0xFF, 0x4D, 0x4D, 0x4D));
        public static SolidColorBrush SelectedBrush { get; private set; } = Frozen(Color.FromArgb(0xFF, 0x77, 0x77, 0x77));
        public static SolidColorBrush SelectedHoverBrush { get; private set; } = Frozen(Color.FromArgb(0xFF, 0x86, 0x86, 0x86));

        public static void UsePalette(bool dark)
        {
            HoverBrush = Frozen(dark ? Color.FromArgb(0xFF, 0x4D, 0x4D, 0x4D) : Color.FromArgb(0x40, 0xCC, 0xE8, 0xFF));
            SelectedBrush = Frozen(dark ? Color.FromArgb(0xFF, 0x77, 0x77, 0x77) : Color.FromArgb(0x70, 0x99, 0xD1, 0xFF));
            SelectedHoverBrush = Frozen(dark ? Color.FromArgb(0xFF, 0x86, 0x86, 0x86) : Color.FromArgb(0x90, 0x99, 0xD1, 0xFF));
        }
        private static SolidColorBrush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    Background = _isSelected ? SelectedBrush : Brushes.Transparent;

                    // int.MaxValue for full height, 70 for 4 lines
                    // MaxHeight = _isSelected ? 70 : 40;
                    //MaxHeight = _isSelected ? 40 : 40;
                    TextTrimming = _isSelected ? TextTrimming.CharacterEllipsis : TextTrimming.CharacterEllipsis;

                    OnPropertyChanged(nameof(IsSelected));
                    OnPropertyChanged(nameof(Background));
                    OnPropertyChanged(nameof(MaxHeight));
                    OnPropertyChanged(nameof(TextTrimming));
                    OnPropertyChanged(nameof(DisplayName));
                }
            }
        }

        public Brush Background
        {
            get => _background;
            set
            {
                _background = value;
                OnPropertyChanged(nameof(Background));
            }
        }

        public int MaxHeight
        {
            get => _maxHeight;
            private set
            {
                _maxHeight = value;
                OnPropertyChanged(nameof(MaxHeight));
            }
        }

        public TextTrimming TextTrimming
        {
            get => _textTrimming;
            private set
            {
                _textTrimming = value;
                OnPropertyChanged(nameof(TextTrimming));
            }
        }

        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
