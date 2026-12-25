using System.Globalization;
using Avalonia.Data.Converters;

namespace Manosaba.App.Converters;

/// <summary>
/// Avalonia NumericUpDown.Value (decimal?) 与 ViewModel 的 double / int 双向安全转换器。
/// </summary>
public sealed class NumericDecimalConverter : IValueConverter
{
    public static readonly NumericDecimalConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            decimal dec => dec,
            double d => double.IsNaN(d) || double.IsInfinity(d) ? 0m : (decimal)d,
            float f => float.IsNaN(f) || float.IsInfinity(f) ? 0m : (decimal)f,
            int i => (decimal)i,
            long l => (decimal)l,
            _ => 0m
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var dec = value is decimal d ? d : 0m;
        if (targetType == typeof(int) || targetType == typeof(int?))
        {
            return (int)Math.Round(dec);
        }
        if (targetType == typeof(float) || targetType == typeof(float?))
        {
            return (float)dec;
        }
        return (double)dec;
    }
}
