using System.Globalization;
using System.Windows.Data;

namespace DeskPortals
{
    /// <summary>List view columns are at least 300 wide, whatever the names' lengths: a 600 frame has two, a 900 one three.</summary>
    public class ListColumnWidthConverter : IMultiValueConverter
    {
        // values: the view's width, which sets the number of columns, and its viewport, which they share
        // (a scroll bar narrows the columns, it does not drop one).
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values is not [double width, double viewport] || viewport <= 0) return double.NaN;
            return Math.Floor(viewport / Math.Max(1, Math.Floor(width / 300)));
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
