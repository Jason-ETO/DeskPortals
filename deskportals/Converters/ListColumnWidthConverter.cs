using System.Globalization;
using System.Windows.Data;

namespace DeskPortals
{
    /// <summary>List view columns have a fixed width, about 300, whatever the names' lengths: a 600 frame has two.</summary>
    public class ListColumnWidthConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double width = (double)value;
            return width > 0 ? Math.Floor(width / Math.Max(1, Math.Round(width / 300))) : double.NaN;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
