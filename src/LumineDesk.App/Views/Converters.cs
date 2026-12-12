using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using LumineDesk.App.ViewModels;

namespace LumineDesk.App.Views;

/// <summary>布尔取反。</summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>null 或空字符串时折叠，否则显示。</summary>
public sealed class NullToCollapsedConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null or "" ? Visibility.Collapsed : Visibility.Visible;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>非 null 且非空字符串时为 true。</summary>
public sealed class NotNullConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not (null or "");

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>布尔取反后转为可见性：false 时显示，true 时折叠。</summary>
public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>null 或空字符串时显示，否则折叠（与 <see cref="NullToCollapsedConverter"/> 相反）。</summary>
public sealed class NullToVisibleConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null or "" ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// 枚举值等于参数（枚举名）时为 true，用于分段按钮（RadioButton）的双向绑定；选中时写回参数对应的枚举值。
/// </summary>
public sealed class EnumEqualsConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not null && string.Equals(value.ToString(), parameter as string, StringComparison.Ordinal);

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter is string name ? Enum.Parse(targetType, name) : Binding.DoNothing;
}

/// <summary>按 <see cref="StatusTone"/> 取画刷；各色调的画刷由 XAML 设置，中性默认为 null（沿用继承的颜色）。</summary>
public sealed class ToneBrushConverter : IValueConverter
{
    /// <summary>正常。</summary>
    public Brush? Good { get; set; }

    /// <summary>注意。</summary>
    public Brush? Warning { get; set; }

    /// <summary>严重。</summary>
    public Brush? Critical { get; set; }

    /// <summary>中性。</summary>
    public Brush? Neutral { get; set; }

    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        StatusTone.Good => Good,
        StatusTone.Warning => Warning,
        StatusTone.Critical => Critical,
        _ => Neutral ?? DependencyProperty.UnsetValue,
    };

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>比例（0~1）乘以总宽度，用于进度细条。</summary>
public sealed class FractionWidthConverter : IMultiValueConverter
{
    /// <inheritdoc />
    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values is [double fraction, double width] && width > 0 ? Math.Clamp(fraction, 0, 1) * width : 0.0;

    /// <inheritdoc />
    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>启动进度项的状态是否等于参数（状态名）时显示。</summary>
public sealed class EnumToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not null && (parameter as string)?.Split(',').Contains(value.ToString()) == true
            ? Visibility.Visible
            : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
