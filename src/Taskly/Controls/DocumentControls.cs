using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using Taskly.ViewModels;

namespace Taskly.Controls;

public sealed class Indentation : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        int depth = values[0] is int d ? d : 0;
        var width = values[1] is double w ? w : 480;
        return new Thickness(Math.Min(depth * 24, Math.Clamp(width - 400, 72, 560)) - 7, 0, -7, 0);
    }
    public object[] ConvertBack(object value, Type[] types, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class HighlightText : TextBlock
{
    public HighlightText()
    {
        DataContextChanged += (_, args) =>
        {
            Inlines.Clear();
            if (args.NewValue is not Result result) return;
            var remaining = result.Item.Text;
            var term = result.Query;
            if (remaining.Length > 280)
            {
                var start = Math.Max(0, remaining.IndexOf(term, StringComparison.OrdinalIgnoreCase) - 60);
                if (start > 0 && char.IsLowSurrogate(remaining[start])) start--;
                int end = Math.Min(remaining.Length, start + Math.Max(term.Length + 80, 280));
                if (char.IsHighSurrogate(remaining[end - 1])) end--;
                remaining = (start > 0 ? "…" : "") + remaining[start..end] + (end < remaining.Length ? "…" : "");
            }
            while (term.Length > 0)
            {
                int index = remaining.IndexOf(term, StringComparison.OrdinalIgnoreCase);
                if (index < 0) break;
                Inlines.Add(new Run(remaining[..index]));
                var mark = new Run(remaining.Substring(index, term.Length)) { FontWeight = FontWeights.SemiBold };
                mark.SetResourceReference(TextElement.BackgroundProperty, "Selection");
                mark.SetResourceReference(TextElement.ForegroundProperty, "Focus");
                Inlines.Add(mark);
                remaining = remaining[(index + term.Length)..];
            }
            Inlines.Add(new Run(remaining));
        };
    }
}
