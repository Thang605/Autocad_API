using System.Drawing;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using Civil3D.Assistant;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Assistant;

public sealed partial class AssistantControl
{
    private Button _reasoningButton = null!;
    private readonly ContextMenuStrip _reasoningMenu = new() { ShowCheckMargin = true, ShowImageMargin = false };
    private string _reasoningEffort = "medium";
    private bool _usesAntigravity;

    private Button BuildReasoningButton()
    {
        _reasoningButton = FormBuilder.ActionButton("Suy luận: Trung bình ▾", minWidth: 195);
        _reasoningButton.AccessibleName = "Chọn mức suy luận AI";
        foreach (var (value, label) in new[] { ("medium", "Trung bình — ưu tiên tốc độ"),
            ("high", "Cao"), ("xhigh", "Rất cao"), ("max", "Tối đa") })
        {
            var item = new ToolStripMenuItem(label) { Tag = value, AccessibleName = label };
            item.Click += (_, _) => ChangeReasoningEffort(value);
            _reasoningMenu.Items.Add(item);
        }
        _reasoningButton.Click += (_, _) => _reasoningMenu.Show(_reasoningButton, new Point(0, _reasoningButton.Height));
        return _reasoningButton;
    }

    private void ChangeReasoningEffort(string effort)
    {
        if (_usesAntigravity || _busy || _hasPlan) return;
        try
        {
            // Reload before saving so unrelated settings changed elsewhere are preserved.
            var settings = AssistantSettings.Load(_settingsPath);
            if (settings.Provider == "antigravity") return;
            settings.ReasoningEffort = effort;
            settings.Save(_settingsPath);
            ShowReasoningEffort(effort);
            Append("Suy luận", ReasoningLabel(effort) + " — áp dụng từ câu hỏi kế tiếp.");
        }
        catch (Exception ex) { Append("Lỗi lưu mức suy luận", ex.Message); }
    }

    private void ShowReasoningEffort(string effort)
    {
        _reasoningEffort = effort;
        _reasoningButton.Text = _usesAntigravity ? "Suy luận: Không áp dụng"
            : "Suy luận: " + ReasoningLabel(effort) + " ▾";
        foreach (ToolStripMenuItem item in _reasoningMenu.Items)
            item.Checked = string.Equals(item.Tag as string, effort, StringComparison.Ordinal);
        UpdateReasoningButton();
    }

    private void UpdateReasoningButton()
    {
        _reasoningButton.Enabled = !_usesAntigravity && !_busy && !_hasPlan;
        if (!_reasoningButton.Enabled) _reasoningMenu.Close();
        string hint = _usesAntigravity ? "Antigravity CLI không dùng mức suy luận này."
            : _busy ? "Chờ xử lý xong để đổi mức suy luận." : _hasPlan
            ? "Duyệt hoặc bỏ kế hoạch trước khi đổi mức suy luận."
            : "Áp dụng từ câu hỏi kế tiếp, giữ nguyên mô hình và hội thoại. Mức cao hơn có thể mất nhiều thời gian hơn.";
        _reasoningButton.AccessibleDescription = hint;
        _tips.SetToolTip(_reasoningButton, hint);
    }

    private JsonObject BuildRequest(string action, string? text)
    {
        var request = new JsonObject { ["action"] = action, ["text"] = text, ["operation_id"] = _operations.Text };
        if (!_usesAntigravity && (action is "chat" or "voice_start"))
            request["reasoning_effort"] = _reasoningEffort;
        return request;
    }

    private static string ReasoningLabel(string effort) => effort switch
    {
        "medium" => "Trung bình", "high" => "Cao", "xhigh" => "Rất cao", "max" => "Tối đa",
        "minimal" => "Tối thiểu", "low" => "Thấp", _ => "Tự động"
    };
}
