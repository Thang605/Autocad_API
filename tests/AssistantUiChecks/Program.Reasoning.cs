using System.Drawing;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using Civil3D.Assistant;
using MyFirstProject.Assistant;

internal static partial class Program
{
    private static Button ReasoningButton(AssistantControl control) => Descendants(control).OfType<Button>()
        .Single(b => b.AccessibleName == "Chọn mức suy luận AI");

    private static T Field<T>(AssistantControl control, string name) =>
        (T)typeof(AssistantControl).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(control)!;

    private static void ChooseEffort(AssistantControl control, string effort) =>
        Field<ContextMenuStrip>(control, "_reasoningMenu").Items.OfType<ToolStripMenuItem>()
            .Single(item => (string)item.Tag! == effort).PerformClick();

    private static void CheckReasoning(AssistantControl control, string path)
    {
        var button = ReasoningButton(control);
        if (!button.Text.Contains("Trung bình")) throw new Exception("Default button must display medium");
        string history = Field<RichTextBox>(control, "_history").Text;
        int generation = Field<int>(control, "_generation");
        // A setting changed elsewhere must survive the quick selector's save.
        var external = AssistantSettings.Load(path);
        external.ProviderTimeoutSeconds = 410; external.Voice.SpeakReplies = false; external.Save(path);
        foreach (string effort in new[] { "high", "xhigh", "max", "medium" })
        {
            ChooseEffort(control, effort);
            var saved = AssistantSettings.Load(path);
            if (saved.ReasoningEffort != effort || saved.Model != "fixture" || saved.ProviderTimeoutSeconds != 410 ||
                saved.Endpoint != external.Endpoint || saved.Voice.SpeakReplies || saved.ApiKeyEnvironmentVariable != external.ApiKeyEnvironmentVariable)
                throw new Exception("Selection must persist without overwriting other configuration");
            foreach (string action in new[] { "chat", "voice_start" })
            {
                var request = (JsonObject)typeof(AssistantControl).GetMethod("BuildRequest", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(control, [action, "Câu hỏi"])!;
                if (request.Text("reasoning_effort") != effort) throw new Exception("Next request must carry the selected effort");
            }
            var menu = Field<ContextMenuStrip>(control, "_reasoningMenu");
            if (menu.Items.OfType<ToolStripMenuItem>().Count(item => item.Checked) != 1 ||
                !menu.Items.OfType<ToolStripMenuItem>().Single(item => (string)item.Tag! == effort).Checked)
                throw new Exception("Exactly the current menu item must be checked");
        }
        if (Field<int>(control, "_generation") != generation || !Field<RichTextBox>(control, "_history").Text.StartsWith(history))
            throw new Exception("Changing effort must not reconnect or clear history");
        ChooseEffort(control, "high");
        using (var reopened = new AssistantControl(() => { }, path))
            if (!ReasoningButton(reopened).Text.Contains("Cao")) throw new Exception("Reopened palette must restore saved effort");
        ChooseEffort(control, "medium");
        string original = File.ReadAllText(path);
        File.WriteAllText(path, "invalid-json");
        ChooseEffort(control, "high");
        if (!button.Text.Contains("Trung bình") || File.ReadAllText(path) != "invalid-json")
            throw new Exception("Failed save must not claim a successful change or overwrite invalid settings");
        File.WriteAllText(path, original);
        CheckReasoningBounds(control);
    }

    private static void CheckReasoningLocked(AssistantControl control, string path)
    {
        var button = ReasoningButton(control);
        string before = File.ReadAllText(path);
        if (button.Enabled || string.IsNullOrWhiteSpace(button.AccessibleDescription))
            throw new Exception("Busy/pending approval must disable selector with explanation");
        ChooseEffort(control, "high");
        if (File.ReadAllText(path) != before) throw new Exception("Queued menu click must not bypass busy/approval gate");
    }

    private static void CheckReasoningBounds(AssistantControl control)
    {
        control.PerformLayout();
        var button = ReasoningButton(control);
        Rectangle bounds = control.RectangleToClient(button.RectangleToScreen(button.ClientRectangle));
        if (!control.ClientRectangle.Contains(bounds) || !button.Parent!.ClientRectangle.Contains(button.Bounds))
            throw new Exception("Reasoning button must fit inside narrow/scaled toolbar");
    }
}
