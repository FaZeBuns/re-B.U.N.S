using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ReBuns;

/// <summary>Short first-run checklist: controller type, button labels, driver test, open the Xbox window. Also reachable from Settings.</summary>
public sealed class QuickSetupWindow : Window
{
    public ControllerType Controller { get; private set; }
    public bool ShowLabels { get; private set; }

    public QuickSetupWindow(ControllerType current, bool labelsOn, Action openXbox)
    {
        Controller = current; ShowLabels = labelsOn;
        Title = "re-B.U.N.S — Quick setup";
        Width = 560; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        Background = new LinearGradientBrush(Color.FromRgb(0x72, 0x38, 0x6C), Color.FromRgb(0x22, 0x10, 0x2C), 65);
        Foreground = Brushes.White; System.Windows.Documents.TextElement.SetForeground(this, Brushes.White);

        var sp = new StackPanel { Margin = new Thickness(22) };
        TextBlock H(string t, double top = 14) => new() { Text = t, FontWeight = FontWeights.Bold, FontSize = 14, Margin = new Thickness(0, top, 0, 4) };
        TextBlock Dim(string t) => new() { Text = t, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xB8, 0xD6)), Margin = new Thickness(0, 0, 0, 4) };

        sp.Children.Add(new TextBlock { Text = "Quick setup", FontSize = 22, FontWeight = FontWeights.Bold });
        sp.Children.Add(Dim("Four quick checks. You can change all of this later in the app."));

        sp.Children.Add(H("1. What controller does your game expect?"));
        var xb = new RadioButton { Content = "Xbox (A / B / X / Y)", IsChecked = current != ControllerType.PlayStation, Margin = new Thickness(0, 2, 0, 2) };
        var ps = new RadioButton { Content = "PlayStation (✕ ○ □ △)", IsChecked = current == ControllerType.PlayStation, Margin = new Thickness(0, 2, 0, 2) };
        xb.Checked += (_, _) => Controller = ControllerType.Xbox;
        ps.Checked += (_, _) => Controller = ControllerType.PlayStation;
        sp.Children.Add(xb); sp.Children.Add(ps);

        sp.Children.Add(H("2. Button prompt labels"));
        var lbl = new CheckBox { Content = "Show my keys on the game's button prompts", IsChecked = labelsOn };
        lbl.Click += (_, _) => ShowLabels = lbl.IsChecked == true;
        sp.Children.Add(lbl);
        sp.Children.Add(Dim("Pick the window the game plays in under Settings > Game window afterwards."));

        sp.Children.Add(H("3. Virtual controller driver"));
        var drv = new TextBlock { FontSize = 13, Margin = new Thickness(0, 0, 0, 4) };
        void Test() { bool ok = DriverHelper.IsViGEmInstalled(); drv.Text = ok ? "✔ ViGEmBus driver is working." : "✖ ViGEmBus driver not found. Use \"Repair / reinstall ViGEmBus driver\" on the Profiles & Updates tab."; drv.Foreground = ok ? new SolidColorBrush(Color.FromRgb(0x3D, 0xDC, 0x97)) : new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x57)); }
        Test();
        var test = new Button { Content = "Test again", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 3, 10, 3) };
        test.Click += (_, _) => Test();
        sp.Children.Add(drv); sp.Children.Add(test);

        sp.Children.Add(H("4. Playing on Xbox cloud?"));
        var open = new Button { Content = "Open the Xbox window", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 3, 10, 3) };
        open.Click += (_, _) => openXbox();
        sp.Children.Add(open);
        sp.Children.Add(Dim("Sign in there, start your game, then press the Lock key to take control."));

        var done = new Button { Content = "Done", FontWeight = FontWeights.Bold, Padding = new Thickness(24, 6, 24, 6), Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, IsDefault = true };
        done.Click += (_, _) => { DialogResult = true; };
        sp.Children.Add(done);
        Content = sp;
    }
}
