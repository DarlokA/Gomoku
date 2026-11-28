using System;
using System.Globalization;
using System.Windows.Data;

namespace GomokuGame.Converters
{
    /// <summary>
    /// Инвертирует булево значение: true → false, false → true.
    /// Нужен для IsEnabled/Visibility по отрицанию свойства без отдельного
    /// «Inverse»-свойства во ViewModel.
    /// </summary>
    public class InverseBooleanConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b ? !b : true;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b ? !b : false;
    }
}
