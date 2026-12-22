using System.Windows;
using System.Windows.Controls;

partial class PanelApp
{
    static TextBlock UiText(string text, int size = 13, string color = "#B5B6CE")
    {
        return new TextBlock { Text = text, FontSize = size, Foreground = Color(color), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    }
    static TextBox UiInput(string hint)
    {
        return new TextBox
        {
            ToolTip = hint,
            Foreground = Color("#F6F6FC"),
            CaretBrush = Color("#F6F6FC"),
            Background = Color("#232431"),
            BorderBrush = Color("#454559"),
            Padding = new Thickness(9, 6, 9, 6),
            MaxLength = 512,
            VerticalContentAlignment = VerticalAlignment.Center
        };
    }
    static Button UiButton(string title)
    {
        return new Button { Content = title, MinHeight = 36, Padding = new Thickness(13, 9, 13, 9), Margin = new Thickness(0, 0, 8, 0) };
    }
    static StackPanel Section(string heading, string description)
    {
        var box = new StackPanel();
        box.Children.Add(new TextBlock { Text = heading, FontSize = 25, FontWeight = FontWeights.SemiBold });
        var desc = UiText(description);
        desc.Margin = new Thickness(0, 5, 0, 15);
        box.Children.Add(desc);
        return box;
    }
    Border PanelCard(UIElement child)
    {
        return new Border { Child = child, Style = (Style)w.Resources["card"], Margin = new Thickness(0, 0, 0, 12) };
    }
    static ScrollViewer Scroll(FrameworkElement child)
    {
        return new ScrollViewer { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }
    static CheckBox Option(string text, bool value)
    {
        return new CheckBox { Content = text, IsChecked = value, Foreground = Color("#D7D7E5"), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 6) };
    }

    static TextBlock CardTitle(string text)
    {
        var title = UiText(text, 17, "#F6F6FC");
        title.FontWeight = FontWeights.SemiBold;
        title.Margin = new Thickness(0, 0, 0, 8);
        return title;
    }
    static WrapPanel ActionRow(params FrameworkElement[] controls)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var control in controls)
        {
            control.Margin = new Thickness(0, 8, 8, 0);
            row.Children.Add(control);
        }
        return row;
    }
    static TextBlock StatusLine(string text)
    {
        var label = UiText(text);
        label.Margin = new Thickness(0, 12, 0, 0);
        return label;
    }
    static void Primary(Button button)
    {
        button.Background = Color("#BCA6FF");
        button.Foreground = Color("#201630");
    }
}
