using System.IO;
using System.Text;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Untypo.Desktop;
using Untypo.Localization;
using W = System.Windows;
using C = System.Windows.Controls;

internal static class DonationTests
{
    internal static void Run(Action<string, bool> check, string? shots = null)
    {
        string original = Loc.Language;
        try
        {
            foreach (var lang in new[] { "ru", "en" })
            {
                Loc.SetLanguage(lang);
                string? written = null;
                int writes = 0;
                bool available = true;
                var window = new DonationWindow(value =>
                {
                    if (!available) return false;
                    written = value;
                    writes++;
                    return true;
                });
                var view = window.Surface;
                void Render(string name, int width = 524, int height = 672)
                {
                    view.Measure(new W.Size(width, height));
                    view.Arrange(new W.Rect(0, 0, width, height));
                    view.UpdateLayout();
                    if (shots == null) return;
                    Directory.CreateDirectory(shots);
                    var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(view);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file = File.Create(Path.Combine(shots, $"{name}-{lang}.png"));
                    png.Save(file);
                }
                try
                {
                    Render("addresses");
                    var rows = window.Rows.Children.Cast<C.Button>().ToArray();
                    check($"{lang} shows all nine addresses with no copy on open",
                        rows.Length == 9 && writes == 0 && window.List.ScrollableHeight == 0 && window.Dismiss.IsCancel);
                    var actual = new StringBuilder();
                    void Click(C.Button row) => row.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
                    foreach (var row in rows)
                    {
                        var item = (DonationWindow.Destination)row.Content;
                        var presenter = (C.ContentPresenter)row.Template.FindName("RowContent",row);
                        var address = (C.TextBlock)row.ContentTemplate.FindName("Address",presenter);
                        Click(row);
                        check($"{lang} copies the full displayed {item.Asset} on {item.Network}",
                            written == address.Text && written == item.Address && row.ActualHeight >= 44 &&
                            AutomationProperties.GetName(row) == Loc.T("DonationCopy",item.Asset,item.Network) &&
                            window.Status.Text == Loc.T("DonationCopied",item.Asset,item.Network) &&
                            rows.Single(b => b.Tag is "copied") == row);
                        actual.Append(item.Asset).Append('\t').Append(item.Network).Append('\t').Append(written).Append('\n');
                    }
                    // Pin the ordered asset, network and clipboard strings to the supplied nine-line TSV.
                    var digest = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(actual.ToString()));
                    check($"{lang} matches every supplied address and network",
                        writes == 9 && Convert.ToHexString(digest) == "A1BB9984F118374F82DEEB04962C53414DBC69CE5F2C59315467A6D62B26A808");
                    Click(rows[1]);
                    Render("copied");
                    available = false;
                    Click(rows[0]);
                    check($"{lang} failed copy clears prior confirmation",
                        window.Status.Text == Loc.T("CopyFailed") && rows.All(b => b.Tag == null) && writes == 10);
                    available = true;
                    Click(rows[0]);
                    Render("compact", 398, 384);
                    check($"{lang} retry and scroll in compact work area", writes == 11 &&
                        rows[0].Tag is "copied" && window.List.ScrollableHeight > 0 &&
                        window.List.ScrollableWidth == 0 && window.Status.ActualHeight > 0);
                }
                finally { window.Close(); }
            }
        }
        finally { Loc.SetLanguage(original); }
    }
}
