using W = System.Windows;
using C = System.Windows.Controls;
using K = System.Windows.Input;
using M = System.Windows.Media;
using System.Windows.Automation;

namespace Untypo.Desktop;

internal partial class DonationWindow : W.Window
{
    internal sealed record Destination(string Asset, string Network, string Address);

    private static readonly Destination[] Destinations =
    [
        new("USDT", "TRON (TRC20)", "TUvrR9EFXuMLXDifhzg4jp6RhFv7a41SKN"),
        new("USDT", "The Open Network (TON)", "UQA4jVhdtefVvOvsfxUn1CE1BV5rzrQgexcMD9q4FHkPPYSY"),
        new("BTC", "Bitcoin (BTC)", "bc1qn9c755k8ywj35ml2yh23v3dmxqhwr0d02zflp8"),
        new("ETH", "Ethereum (ERC20)", "0xD5584CD127949D52d850205FFD5079D0EdB3A5Dd"),
        new("SOL", "Solana (SOL)", "E23sV5A9Y4VaE1jyEHoY9VkVvjaQ9bNA7f2qZGLb7yUR"),
        new("BNB", "BNB Smart Chain (BEP20)", "0xD5584CD127949D52d850205FFD5079D0EdB3A5Dd"),
        new("USDC", "Ethereum (ERC20)", "0xD5584CD127949D52d850205FFD5079D0EdB3A5Dd"),
        new("TRX", "TRON (TRC20)", "TUvrR9EFXuMLXDifhzg4jp6RhFv7a41SKN"),
        new("LTC", "Litecoin (LTC)", "ltc1qfvyy7kedan94ta36zsrdq9e4lv5r6cn9ffnnps")
    ];

    private readonly Func<string, bool> copy;
    private C.Button? copied;

    internal DonationWindow(Func<string, bool>? copyAddress = null)
    {
        InitializeComponent();
        copy = copyAddress ?? Ui.Copy;
        foreach (var item in Destinations)
        {
            var row = new C.Button
            {
                Content = item, ContentTemplate = (W.DataTemplate)Resources["AddressRow"],
                MinHeight = 60, Padding = new W.Thickness(14, 6, 14, 6),
                TabIndex = Rows.Children.Count,
                ToolTip = Loc.T("DonationCopy", item.Asset, item.Network)
            };
            AutomationProperties.SetName(row, (string)row.ToolTip);
            AutomationProperties.SetHelpText(row, item.Address);
            row.Click += CopyAddress;
            Rows.Children.Add(row);
        }
        SourceInitialized += (_, _) =>
        {
            var screen = Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
            var dpi = M.VisualTreeHelper.GetDpi(this);
            MaxHeight = (screen.Height - 24) / dpi.DpiScaleY;
            MaxWidth = (screen.Width - 24) / dpi.DpiScaleX;
        };
        Loaded += (_, _) => Rows.Children[0].Focus();
    }

    private void CopyAddress(object sender, W.RoutedEventArgs e)
    {
        var row = (C.Button)sender;
        var item = (Destination)row.Content;
        if (copied != null) copied.Tag = null;
        copied = null;
        if (!copy(item.Address))
        {
            Status.Text = Loc.T("CopyFailed");
            return;
        }
        copied = row;
        row.Tag = "copied";
        Status.Text = Loc.T("DonationCopied", item.Asset, item.Network);
    }

    private void Drag(object sender, K.MouseButtonEventArgs e)
    {
        if (!e.Handled && e.LeftButton == K.MouseButtonState.Pressed) DragMove();
    }
}
