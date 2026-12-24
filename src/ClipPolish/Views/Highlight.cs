using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ClipPolish.Core;

namespace ClipPolish.Views;

/// <summary>検索に一致した所に色を付ける TextBlock 用の添付プロパティ。</summary>
public static class Highlight
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Highlight), new PropertyMetadata("", OnChanged));

    public static readonly DependencyProperty QueryProperty =
        DependencyProperty.RegisterAttached("Query", typeof(string), typeof(Highlight), new PropertyMetadata("", OnChanged));

    public static string GetText(DependencyObject o) => (string)o.GetValue(TextProperty);

    public static void SetText(DependencyObject o, string value) => o.SetValue(TextProperty, value);

    public static string GetQuery(DependencyObject o) => (string)o.GetValue(QueryProperty);

    public static void SetQuery(DependencyObject o, string value) => o.SetValue(QueryProperty, value);

    private static void OnChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not TextBlock block)
        {
            return;
        }

        var text = GetText(o) ?? "";
        block.Inlines.Clear();
        if (Search.FirstHit(text, GetQuery(o) ?? "") is not { } hit)
        {
            block.Inlines.Add(new Run(text));
            return;
        }

        var (start, length) = hit;
        var mark = new Run(text.Substring(start, length));
        mark.SetResourceReference(TextElement.BackgroundProperty, "Mark");
        block.Inlines.Add(new Run(text[..start]));
        block.Inlines.Add(mark);
        block.Inlines.Add(new Run(text[(start + length)..]));
    }
}
