using System.Globalization;
using System.Windows.Data;
using RouteNm.Core.Models;
using RouteNm.Core.Services;

namespace RouteNm.App.Controls;

public sealed class AirportAccessibleNameConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length >= 2 && values[0] is Airport airport && values[1] is bool spellIcao)
        {
            return RouteResultFormatter.FormatAirportForScreenReader(airport, spellIcao);
        }

        return values.Length > 0 && values[0] is Airport a ? a.DisplayLabel : string.Empty;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
