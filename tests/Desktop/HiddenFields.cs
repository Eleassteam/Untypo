using System.Diagnostics;
using System.Reflection;
using System.Windows.Automation;
using Untypo.Desktop;

internal static class HiddenFields
{
    // Invoke the form's shortcut handler directly without sending any keyboard input.
    public static bool Command(Form form, Keys keys)
    {
        var handler = form.GetType().GetMethod("ProcessCmdKey", BindingFlags.NonPublic | BindingFlags.Instance)!;
        return (bool)handler.Invoke(form, [new Message(), keys])!;
    }

    // No top-level window, clipboard, synthetic input, tray or hotkey registration.
    public static bool Layout(Form form, Control area)
    {
        if (form.Visible) return false;
        _ = form.Handle;
        _ = area.Handle;
        foreach (var width in new[] { form.MinimumSize.Width, 990 })
        {
            form.Width = width;
            form.PerformLayout();
            using var surface = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(surface, new Rectangle(Point.Empty, surface.Size));
            var parent = area.Parent!;
            if (area.Height < 50 || area.Width < 280 || area.Bottom > parent.ClientSize.Height ||
                area.Right > parent.ClientSize.Width || form.Visible) return false;
        }
        return true;
    }

    public static int Host()
    {
        using var standard = new TextBox { Multiline = true, Text = "я незнаю пока" };
        using var rich = new RichTextBox { Text = "тест\n🙃 превет мир" };
        using var secret = new TextBox { UseSystemPasswordChar = true, Text = "unread" };
        standard.Select(2, 6);
        rich.Select(8, 6);
        using var timer = new System.Windows.Forms.Timer { Interval = 10000 };
        timer.Tick += (_, _) => Application.ExitThread();
        timer.Start();
        Console.WriteLine($"{standard.Handle} {rich.Handle} {secret.Handle}");
        _ = Task.Run(() =>
        {
            Console.ReadLine();
            if (standard.IsHandleCreated) standard.BeginInvoke(Application.ExitThread);
        });
        Application.Run();
        return 0;
    }

    public static void CrossProcess(Action<string,bool> check)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true,
            RedirectStandardInput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        start.ArgumentList.Add("--fields");
        using var host = Process.Start(start)!;
        try
        {
            string? line = host.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult();
            if (line == null) throw new Exception(host.StandardError.ReadToEnd());
            nint[] h = line.Split(' ').Select(nint.Parse).ToArray();
            Task.Run(() =>
            {
                uint pid = (uint)host.Id;
                var edit = AutomationElement.FromHandle(h[0]);
                var password = AutomationElement.FromHandle(h[2]);
                check("selection capability without reading a range", SelectionReader.Available(edit, pid) != null);
                check("password has no selection capability", SelectionReader.Available(password, pid) == null);
                check("foreign process has no selection capability", SelectionReader.Available(edit, pid + 1) == null);
                check("unknown field has no selection capability", SelectionReader.Available(null, pid) == null);
                check("accessible password rejected", SelectionReader.Read(password, pid) == null);
                check("accessible mismatched process rejected", SelectionReader.Read(edit, pid + 1) == null);
                check("accessible selection only", SelectionReader.Read(edit, pid) == "незнаю");
                check("selected range blocks automatic typing", ChatReader.AtEnd(SelectionReader.Available(edit, pid)!) == null);
                check("non-messenger edit fails chat identification", ChatReader.Editor(edit, pid, Messenger.Telegram) == null &&
                    ChatReader.Editor(edit, pid, Messenger.Discord) == null);
            }).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            var field = NativeField.Read(h[0]);
            check("other process selection", field?.Selection == "незнаю" && field.Process == host.Id);
            check("other process replacement", NativeField.Replace(field!, 2, 6, "не знаю", 9)
                && NativeField.Read(h[0]) is { Start: 9, Text: "я не знаю пока" });
            Task.Run(() =>
            {
                var pattern = SelectionReader.Available(AutomationElement.FromHandle(h[0]), (uint)host.Id)!;
                check("caret in middle blocks chat edits", ChatReader.AtEnd(pattern) == null);
                check("UIA splits a real field at the caret", ChatReader.AtCaret(pattern, "editor", true, out _) is
                    { Text: "я не знаю", Suffix: " пока" });
                var native = new LiveSession(new Untypo.Rules.CorrectionEngine());
                using var hostBox = new TextBox { Text = "Я думаю что потом" };
                hostBox.Select(11,0);
                native.Observe(NativeField.Read(hostBox.Handle)!);
                hostBox.SelectedText = " ";
                var state = NativeField.Read(hostBox.Handle)!;
                check("native hint is optional", !native.Observe(state) && native.Suggestion?.After == "Я думаю, что");
                check("accept a native hint preserves continuation", native.Accept(state,false) &&
                    hostBox.Text == "Я думаю, что  потом" && hostBox.SelectionStart == 13);
                check("undo a native hint", native.Undo(NativeField.Read(hostBox.Handle)!) && hostBox.Text == state.Text);
                var f = NativeField.Read(h[0])!;
                check("position hidden test caret at end", NativeField.Replace(f, f.Text.Length, 0, " ", f.Text.Length + 1));
                check("UIA reads a collapsed end caret in another process", ChatReader.AtEnd(pattern) == "я не знаю пока ");
            }).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            var rich = NativeField.Read(h[1]);
            check("other process rich selection", rich?.Selection == "превет");
            check("other process rich replacement", NativeField.Replace(rich!, 8, 6, "привет", 14)
                && NativeField.Read(h[1]) is { Start: 14, Text: "тест\r🙃 привет мир" });
            check("other process password", NativeField.Read(h[2]) == null);
        }
        finally
        {
            if (!host.HasExited) host.StandardInput.Close();
            host.WaitForExit(2000);
        }
    }
}
