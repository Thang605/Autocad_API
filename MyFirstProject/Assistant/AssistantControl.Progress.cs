using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using Civil3D.Assistant;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Assistant;

public sealed partial class AssistantControl
{
    private readonly System.Windows.Forms.Timer _progressTimer = new() { Interval = 250 };
    private readonly Stopwatch _clock = new();
    private TimeSpan? _cancelAt, _deadline, _toolStarted;
    private string _pendingAction = "", _phase = "";
    private int _timeoutSeconds = 300;
    private FlowLayoutPanel _permissionBar = null!;
    private string? _permissionId;

    private void StartProgress()
    {
        _clock.Restart();
        _phase = _pendingAction switch
        {
            "approve" => "Đang thực hiện thay đổi đã duyệt…",
            "reject" => "Đang bỏ kế hoạch…",
            "reconcile" => "Đang đối soát…",
            "context" => "Đang đọc ngữ cảnh…",
            _ => "Đang kết nối…"
        };
        if (_usesAntigravity && _pendingAction is "chat" or "connect" or "context")
            _deadline = TimeSpan.FromSeconds(_timeoutSeconds);
        _progressTimer.Start();
    }

    private void EndProgress()
    {
        _progressTimer.Stop(); _clock.Reset();
        _deadline = _cancelAt = _toolStarted = null;
        _pendingAction = _phase = "";
        HidePermission();
        if (_busy && _contextSummary.Length == 0) _status.Text = "Sẵn sàng";
    }

    private void ShowProgress(JsonObject item)
    {
        if (!_busy || _cancelAt != null) return;
        if (item.Text("phase") == "acp_start" && _usesAntigravity)
            _deadline = _clock.Elapsed + TimeSpan.FromSeconds(_timeoutSeconds);
        _phase = item.Text("text");
        if (!_usesAntigravity) { _status.Text = _phase; return; }
        _toolStarted = item.Text("tool").Length > 0 ? _clock.Elapsed : null;
        if (_toolStarted != null && item["step"] != null && item["limit"] != null)
            _phase = $"Bước {item["step"]}/{item["limit"]} · {ToolLabel(item.Text("tool"))}";
        UpdateProgress();
    }

    private string FinishTool(JsonObject item)
    {
        _toolStarted = null;
        if (_usesAntigravity && _busy && _cancelAt == null)
        {
            _phase = "Đang chờ Antigravity trả lời…";
            UpdateProgress();
        }
        if (item["elapsed_ms"] == null) return "";
        var seconds = item.Number("elapsed_ms") / 1000d;
        return " · " + seconds.ToString("0.00", CultureInfo.GetCultureInfo("vi-VN")) + " s";
    }

    private static string Clock(TimeSpan span) => $"{(int)span.TotalMinutes:00}:{span.Seconds:00}";

    private void UpdateProgress() => UpdateProgressAt(_clock.Elapsed);

    private void UpdateProgressAt(TimeSpan elapsed)
    {
        if (!_busy) return;
        if (_cancelAt is TimeSpan stop)
        {
            if (elapsed - stop >= TimeSpan.FromSeconds(2)) Recover("Bộ điều phối không phản hồi lệnh Dừng. Đã ngắt phiên.");
            return;
        }
        // Dự phòng nếu Host không phát busy=false. Không tự đóng phiên ghi hay khởi chạy lại yêu cầu.
        if (_deadline is TimeSpan limit && elapsed >= limit + TimeSpan.FromSeconds(2))
        {
            Recover("Quá thời gian chờ Antigravity. Đã ngắt phiên không phản hồi.");
            return;
        }
        if (!_usesAntigravity || _phase.Length == 0) return;
        string stage = _toolStarted is TimeSpan began ? $" · {Clock(elapsed - began)}" : "";
        _status.Text = $"{_phase}{stage}  |  Tổng {Clock(elapsed)}";
    }

    private void BeginStop()
    {
        _cancelAt = _clock.Elapsed;
        _stop.Enabled = false;
        HidePermission();
        _status.Text = "Đang dừng yêu cầu…";
    }

    private void Recover(string reason)
    {
        bool checkWrite = _pendingAction == "approve";
        _generation++;
        _process?.Dispose(); _process = null;
        _hasPlan = false; _contextSummary = "";
        SetVoiceState("idle"); SetBusy(false);
        _status.Text = "Đã ngắt phiên · Kiểm tra bản vẽ trước khi gửi lại";
        Append("Trạng thái", reason + (checkWrite ? " Hãy đối soát trước khi ghi tiếp." : " Lượt tới sẽ kết nối mới."));
    }

    private FlowLayoutPanel BuildPermissionBar()
    {
        var allowSession = FormBuilder.ActionButton("Cho phép cả phiên", ButtonKind.Primary);
        var allowOnce = FormBuilder.ActionButton("Cho phép một lần");
        var deny = FormBuilder.ActionButton("Từ chối");
        allowSession.Click += async (_, _) => await AnswerPermissionAsync(true, allowSession: true);
        allowOnce.Click += async (_, _) => await AnswerPermissionAsync(true);
        deny.Click += async (_, _) => await AnswerPermissionAsync(false);
        _tips.SetToolTip(allowSession, "Cho phép các công cụ đọc và xem trước Civil 3D trong suốt phiên hiện tại để không hỏi lặp lại. Vẫn bắt buộc bấm Duyệt thay đổi trước khi ghi bản vẽ.");
        _tips.SetToolTip(allowOnce, "Chỉ cho phép dùng công cụ này một lần. Không duyệt ghi bản vẽ.");
        _permissionBar = FormBuilder.ButtonBar(deny, allowOnce, allowSession);
        _permissionBar.Dock = DockStyle.Top;
        _permissionBar.WrapContents = true;
        _permissionBar.Visible = false;
        return _permissionBar;
    }

    private void ShowPermission(JsonObject item)
    {
        if (!_busy || _cancelAt != null || !_usesAntigravity || string.IsNullOrEmpty(item.Text("id"))) return;
        _permissionId = item.Text("id");
        _permissionBar.Visible = true;
        UseWaitCursor = false;
        const string prefix = "Run mcp_civil3d_preview_";
        string title = item.Text("text");
        _phase = "Xin phép đọc/xem trước (không ghi): " + (title.StartsWith(prefix, StringComparison.Ordinal)
            ? ToolLabel(title[prefix.Length..]) : title);
        _tips.SetToolTip(_permissionBar, title);
        UpdateProgress();
    }

    private void HidePermission()
    {
        _permissionId = null;
        _permissionBar.Visible = false;
    }

    private async Task AnswerPermissionAsync(bool allow, bool allowSession = false)
    {
        var origin = _process;
        if (origin == null || _permissionId == null || !_busy || _cancelAt != null) return;
        string id = _permissionId;
        HidePermission();
        _phase = "Đang chờ Antigravity…";
        UpdateProgress();
        try
        {
            await origin.SendAsync(new()
            {
                ["action"] = "acp_permission", ["id"] = id, ["allow"] = allow, ["session"] = allow && allowSession
            });
        }
        catch (Exception) { if (!IsDisposed && origin == _process) Recover("Không gửi được quyết định cấp quyền."); }
    }
}
