using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace ReBuns;

/// <summary>Small themed "name this profile" box. <see cref="Validate"/> returns an error to show, or null when the name is OK.</summary>
public class NameDialog : Window
{
    public const int MaxLength = 60;
    public string Value => _box.Text.Trim();
    public Func<string, string> Validate { get; init; } = _ => null;

    readonly TextBox _box;
    readonly TextBlock _error;

    public NameDialog(string title, string prompt, string initial, string okText = "SAVE")
    {
        Title = "re-B.U.N.S — " + title;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = new LinearGradientBrush(Color.FromRgb(0x72, 0x38, 0x6C), Color.FromRgb(0x22, 0x10, 0x2C), 65);
        Foreground = Brushes.White;
        TextElement.SetForeground(this, Brushes.White);

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), FontSize = 12.5, FontWeight = FontWeights.ExtraBold, Foreground = new SolidColorBrush(Color.FromRgb(0xF6, 0x87, 0xB3)) });
        panel.Children.Add(new TextBlock { Text = prompt, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10), Foreground = new SolidColorBrush(Color.FromRgb(0xDF, 0xCE, 0xE8)) });

        _box = new TextBox
        {
            Text = initial ?? "", MaxLength = MaxLength, FontSize = 15, Padding = new Thickness(8, 6, 8, 6),
            Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x0E, 0x26)), Foreground = Brushes.White, CaretBrush = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x8E, 0x5A, 0x9C)), BorderThickness = new Thickness(1.5)
        };
        panel.Children.Add(_box);

        _error = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x9B, 0xAE)), Visibility = Visibility.Collapsed };
        panel.Children.Add(_error);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var ok = new Button
        {
            Content = okText, Padding = new Thickness(20, 6, 20, 6), IsDefault = true, FontWeight = FontWeights.ExtraBold,
            Background = new SolidColorBrush(Color.FromRgb(0x3D, 0xDC, 0x97)), Foreground = new SolidColorBrush(Color.FromRgb(0x1A, 0x0C, 0x24))
        };
        ok.Click += (_, _) => TryAccept();
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        panel.Children.Add(buttons);

        _box.TextChanged += (_, _) => { _error.Visibility = Visibility.Collapsed; ok.IsEnabled = Value.Length > 0; };
        ok.IsEnabled = Value.Length > 0;
        Content = panel;
        Loaded += (_, _) => { _box.Focus(); _box.SelectAll(); Keyboard.Focus(_box); };
    }

    void TryAccept()
    {
        var err = Value.Length == 0 ? "Type a name." : Validate(Value);
        if (err != null)
        {
            _error.Text = err;
            _error.Visibility = Visibility.Visible;
            _box.Focus(); _box.SelectAll();
            return;
        }
        DialogResult = true;
    }
}
