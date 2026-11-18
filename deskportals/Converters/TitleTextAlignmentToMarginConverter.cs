using System.Globalization;
using System.Windows.Data;
using System.Windows;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using System.Diagnostics;

namespace DeskPortals
{
    public class TitleTextAlignmentToMarginConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length >= 1 &&
                values[0] is System.Windows.HorizontalAlignment alignment)
            {
                switch (alignment)
                {
                    case HorizontalAlignment.Left:
                        return new Thickness(10,0,0,0);
                    case HorizontalAlignment.Right:
                        return new Thickness(0, 0, 30, 0); // room for the minimize chevron
                    case HorizontalAlignment.Center:
                        return new Thickness(0, 0, 0, 0);
                    default:
                        return new Thickness(0);
                }
            }

            return new Thickness(0);
        }


        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
