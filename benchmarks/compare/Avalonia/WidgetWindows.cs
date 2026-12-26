// The widget windows of XylemUI's row M1b (Issue #1769; the same as benchmarks/XylemUI.E2E/WidgetApps.cs) in Avalonia with its
// Fluent theme, for the measurements from outside the process (`external`, `input-latency`). Each window's client area is
// 1,860 x 980 logical pixels and starts with the marker of M1a's scene: a box of 40 x 40 at the client area's top left in
// #3366CC, which the space key switches to #CC6633 and back. The scene's own key (T or C) switches the marker too, in the same
// handler as its change, so that `input-latency --key` times the key to the first present of the frame that shows the change.
//
//   --buttons  1,000 Fluent Buttons of 64 x 24 over their numbers 000 to 999 in Segoe UI at 12 px (Fluent v9's small button,
//              which XylemUI's ButtonSize.Small is), in rows of 28 with a gap of 2 under the marker. The theme is the light one;
//              the T key switches the application's theme variant to the dark one and back.
//   --texts    10,000 TextBlocks in 100 rows of 100 under the marker, each with a text of its own ("日本語の文字" and its
//              number in kanji digits, 〇 to 九, so that every framework breaks after every character: see WidgetApps.cs) in Yu Gothic UI at 14 px, wrapped, in a Grid row of 100 star columns, so that each is 1 % of its row wide
//              (18.6 px) as in XylemUI. The C key changes every text at once to another of the same length and back.
//
// The keys are read in the tunnel phase, so that a focused button does not take them.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

internal static class WidgetWindows
{
    private const double Width = 1_860;
    private const double Height = 980;
    private const int ButtonCount = 1_000;
    private const int ButtonsPerRow = 28;
    private const int TextRows = 100;
    private const int TextColumns = 100;

    private static readonly IBrush Marker = new ImmutableSolidColorBrush(Color.FromRgb(0x33, 0x66, 0xCC));
    private static readonly IBrush Switched = new ImmutableSolidColorBrush(Color.FromRgb(0xCC, 0x66, 0x33));

    public static Window Buttons()
    {
        var marker = MarkerBox();
        var rows = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2 };
        rows.Children.Add(marker);
        var font = new FontFamily("Segoe UI");
        for (int start = 0; start < ButtonCount; start += ButtonsPerRow)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
            for (int index = start; index < Math.Min(start + ButtonsPerRow, ButtonCount); index++)
            {
                row.Children.Add(
                    new Button
                    {
                        Content = index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture),
                        Width = 64,
                        Height = 24,
                        MinHeight = 0,
                        Padding = new Thickness(8, 0),
                        FontFamily = font,
                        FontSize = 12,
                        HorizontalContentAlignment = HorizontalAlignment.Center,
                        VerticalContentAlignment = VerticalAlignment.Center,
                    }
                );
            }

            rows.Children.Add(row);
        }

        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        return Open("Avalonia compare buttons", rows, marker, Key.T, () =>
        {
            Application app = Application.Current!;
            app.RequestedThemeVariant = app.RequestedThemeVariant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
        });
    }

    public static Window Texts()
    {
        var marker = MarkerBox();
        var rows = new StackPanel { Orientation = Orientation.Vertical };
        rows.Children.Add(marker);
        var font = new FontFamily("Yu Gothic UI");
        var blocks = new TextBlock[TextRows * TextColumns];
        var first = new string[blocks.Length];
        var second = new string[blocks.Length];
        for (int r = 0; r < TextRows; r++)
        {
            var row = new Grid();
            for (int c = 0; c < TextColumns; c++)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
                int index = (r * TextColumns) + c;
                first[index] = "日本語の文字" + KanjiDigits(index);
                second[index] = "日本語の言葉" + KanjiDigits(index);
                var block = new TextBlock
                {
                    Text = first[index],
                    FontFamily = font,
                    FontSize = 14,
                    TextWrapping = TextWrapping.Wrap,
                };
                Grid.SetColumn(block, c);
                row.Children.Add(block);
                blocks[index] = block;
            }

            rows.Children.Add(row);
        }

        bool other = false;
        return Open("Avalonia compare texts", rows, marker, Key.C, () =>
        {
            other = !other;
            string[] texts = other ? second : first;
            for (int i = 0; i < blocks.Length; i++)
            {
                blocks[i].Text = texts[i];
            }
        });
    }

    // The number in five kanji digits, 〇〇〇〇〇 to 九九九九九 (as WidgetApps.cs).
    private static string KanjiDigits(int number)
    {
        const string digits = "〇一二三四五六七八九";
        var text = new char[5];
        for (int i = 4; i >= 0; i--)
        {
            text[i] = digits[number % 10];
            number /= 10;
        }

        return new string(text);
    }

    private static Border MarkerBox() =>
        new()
        {
            Width = 40,
            Height = 40,
            Background = Marker,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

    // The window around the content, with the space key and the scene's key; a key held down repeats nothing.
    private static Window Open(string title, Control content, Border marker, Key key, Action change)
    {
        var window = new Window
        {
            Title = title,
            Width = Width,
            Height = Height,
            CanResize = false,
            Content = content,
        };
        bool down = false;
        window.AddHandler(InputElement.KeyUpEvent, (_, _) => down = false, RoutingStrategies.Tunnel);
        window.AddHandler(
            InputElement.KeyDownEvent,
            (_, e) =>
            {
                if (down)
                {
                    return;
                }

                down = true;
                if (e.Key == Key.Space)
                {
                    marker.Background = marker.Background == Marker ? Switched : Marker;
                    e.Handled = true;
                }
                else if (e.Key == key)
                {
                    change();
                    marker.Background = marker.Background == Marker ? Switched : Marker;
                    e.Handled = true;
                }
            },
            RoutingStrategies.Tunnel
        );
        return window;
    }
}
