using Avalonia.Controls;
using Tayfly.Core;

namespace Tayfly.UI;

internal sealed record Choice(string Value, string Label)
{
    public override string ToString() => Label; // also used by type-to-search
}

internal static class LanguageBox
{
    public static void Fill(ComboBox box, string selected, Choice? first = null)
    {
        List<object> items = first is null ? [] : [first];
        items.AddRange(Languages.All.Select(l => new Choice(l.Code, l.Label)));
        box.ItemsSource = items;
        box.IsTextSearchEnabled = true;
        Select(box, selected);
    }

    public static void Select(ComboBox box, string value) =>
        box.SelectedItem = box.ItemsSource!.Cast<Choice>().FirstOrDefault(c => c.Value == value)
            ?? box.ItemsSource!.Cast<Choice>().First();

    public static string Value(ComboBox box) => (box.SelectedItem as Choice)?.Value ?? "";
}
