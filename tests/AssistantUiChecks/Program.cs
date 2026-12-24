using System.Drawing;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using MyFirstProject.Assistant;
using Civil3D.Assistant;

internal static partial class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string output = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(Path.GetTempPath(), "Civil3D-AssistantUi");
        Directory.CreateDirectory(output);
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            using var form = new Form { ClientSize = new Size(440, 760), ShowInTaskbar = false };
            string settingsPath = Path.Combine(output, "synthetic-settings.json");
            new AssistantSettings { Model = "fixture", Endpoint = "http://127.0.0.1/v1/chat/completions" }.Save(settingsPath);
            using var control = new AssistantControl(() => { }, settingsPath) { Dock = DockStyle.Fill };
            form.Controls.Add(control);
            form.StartPosition = FormStartPosition.Manual; form.Location = new Point(-20000, -20000);
            form.Show(); Application.DoEvents();
            form.PerformLayout(); control.PerformLayout();
            var context = JsonNode.Parse("{\"type\":\"context\",\"result\":{\"status\":\"ok\",\"document_name\":\"Synthetic.dwg\",\"insertion_units\":\"Meters\",\"selection_count\":1,\"active\":true}}")!.AsObject();
            Receive(control, context);
            CheckReasoning(control, settingsPath);
            CheckRecovery(control, settingsPath);
            Capture(control, Path.Combine(output, "chat.png"));
            var microphone = Descendants(control).OfType<Button>().Single(b => b.Text == "Nói");
            Receive(control, new() { ["type"] = "busy", ["value"] = true });
            CheckReasoningLocked(control, settingsPath);
            Receive(control, new() { ["type"] = "voice", ["state"] = "recording" });
            if (microphone.Text != "Nói xong" || !microphone.Enabled)
                throw new Exception("Recording must keep stop-recording button available while busy");
            Capture(control, Path.Combine(output, "recording.png"));
            Receive(control, new() { ["type"] = "voice", ["state"] = "transcribing" });
            if (microphone.Enabled) throw new Exception("Cannot start second recording during transcription");
            Receive(control, new() { ["type"] = "voice", ["state"] = "idle" });
            Receive(control, new() { ["type"] = "busy", ["value"] = false });
            var plan = JsonNode.Parse("{\"type\":\"approval\",\"plan\":{\"profile_name\":\"Trắc dọc thiết kế\",\"handle\":\"AB\",\"revision\":12,\"effect\":\"Dịch cao độ 0,25. Corridor chưa Rebuild.\",\"changes\":[{\"index\":0,\"station\":0,\"before\":10,\"after\":10.25},{\"index\":1,\"station\":100,\"before\":20,\"after\":20.25}]}}")!.AsObject();
            Receive(control, plan); Receive(control, new() { ["type"] = "busy", ["value"] = false });
            var grid = Descendants(control).OfType<DataGridView>().Single();
            if (grid.Rows.Count != 2) throw new Exception("Plan must display all PVI changes");
            var approve = Descendants(control).OfType<Button>().Single(b => b.Text == "Duyệt thay đổi");
            if (!approve.Enabled) throw new Exception("Approval must be enabled only after preview");
            if (Field<Button>(control, "_refresh").Enabled) throw new Exception("Không làm mới ngữ cảnh khi đang chờ duyệt");
            if (microphone.Enabled) throw new Exception("Pending preview must block new voice requests");
            CheckReasoningLocked(control, settingsPath);
            foreach (var button in Descendants(control).OfType<Button>())
                if (button.Height < 40 || button.UseMnemonic) throw new Exception("Button accessibility/height invalid");
            Capture(control, Path.Combine(output, "plan.png"));
            Receive(control, new() { ["type"] = "busy", ["value"] = true });
            if (approve.Enabled) throw new Exception("Approval must be disabled during execution");
            Receive(control, new() { ["type"] = "busy", ["value"] = false });
            form.ClientSize = new Size(320, 570); form.PerformLayout(); control.PerformLayout();
            CheckReasoningBounds(control);
            Capture(control, Path.Combine(output, "narrow.png"));
            form.Scale(new SizeF(1.5f, 1.5f)); form.PerformLayout(); control.PerformLayout();
            CheckReasoningBounds(control);
            Capture(control, Path.Combine(output, "scaled-150.png"));
            Console.WriteLine("PASS: actual WinForms control, reasoning persistence/protocol/gates, preview rows, busy/approval gates, button height, no mnemonics, 440px/320px/150% render. " + output);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    private static void Receive(AssistantControl control, JsonObject data) =>
        typeof(AssistantControl).GetMethod("HandleMessage", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [data]);
    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (Control child in control.Controls)
        { yield return child; foreach (var descendant in Descendants(child)) yield return descendant; }
    }
    private static void Capture(Control control, string path)
    {
        control.PerformLayout();
        using var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, control.ClientRectangle); bitmap.Save(path);
    }
}
