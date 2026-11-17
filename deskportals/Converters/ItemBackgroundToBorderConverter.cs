using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;

namespace DeskPortals
{
    /// <summary>
    /// A file item's border, like a desktop icon's hover and selection box: the fill colour, twice as opaque.
    /// </summary>
    public class ItemBackgroundToBorderConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is SolidColorBrush brush && brush.Color.A > 0)
            {
                var c = brush.Color;
                var border = new SolidColorBrush(Color.FromArgb((byte)Math.Min(255, c.A * 2), c.R, c.G, c.B));
                border.Freeze();
                return border;
            }
            return Brushes.Transparent;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
