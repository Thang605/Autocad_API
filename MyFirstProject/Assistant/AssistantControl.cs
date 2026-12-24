using System.Drawing;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using Civil3D.Assistant;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Assistant;

public sealed partial class AssistantControl : UserControl
{
    private AssistantProcess? _process;
    private readonly Action _configure;
    private readonly string _settingsPath;
    private bool _busy, _hasPlan;
    private int _generation;
    private string _contextSummary = "";
    private static string _lastInput = "", _lastHistory = "", _lastOperation = "", _lastDetails = "";
    private static int _lastTab;
    private readonly ToolTip _tips = new() { AutoPopDelay = 10000, InitialDelay = 400, ReshowDelay = 100, ShowAlways = true };

    public AssistantControl(Action configure, string? settingsPath = null)
    {
        _configure = configure;
        _settingsPath = settingsPath ?? AssistantSettings.DefaultPath;
        BuildLayout();
        _progressTimer.Tick += (_, _) => UpdateProgress();
        _input.Text = _lastInput; _history.Text = _lastHistory; _operations.Text = _lastOperation;
        _details.Text = _lastDetails;
        _tabs.SelectedIndex = Math.Clamp(_lastTab, 0, _tabs.TabCount - 1);
        ReloadConfiguration();
    }

    public void ReloadConfiguration()
    {
        _generation++;
        _contextSummary = "";
        _recording = false; _voiceEnabled = false;
        _process?.Dispose(); _process = null; _hasPlan = false; SetBusy(false);
        try
        {
            var settings = AssistantSettings.Load(_settingsPath);
            _usesAntigravity = settings.Provider == "antigravity";
            _timeoutSeconds = settings.ProviderTimeoutSeconds;
            ShowReasoningEffort(settings.ReasoningEffort);
            _voiceEnabled = settings.Voice.Enabled;
            SetVoiceState("idle");
            _status.Text = _usesAntigravity ? "AI: Antigravity — bấm Kết nối để chọn bản vẽ hiện hành." :
                settings.Endpoint.Length == 0 ? "Chưa cấu hình AI. Có thể kết nối để đọc ngữ cảnh." :
                "AI: " + settings.Model + " — bấm Kết nối để chọn bản vẽ hiện hành.";
        }
        catch (Exception ex) { _status.Text = "Lỗi cấu hình: " + ex.Message; }
    }

    private async Task SendAsync(string action, string? text = null)
    {
        if (action == "cancel")
        {
            if (!_busy || _cancelAt != null) return;
            BeginStop();
            if (_process == null) return;
        }
        int generation = _generation;
        try
        {
            if (_process == null)
            {
                _process = new AssistantProcess(_settingsPath);
                // Bỏ mọi phản hồi của tiến trình đã thay thế.
                _process.Received += item => ReceiveFromProcess(item, generation);
            }
            if (action == "chat")
            {
                Append("Bạn", text ?? "");
                _input.Clear(); _lastInput = "";
            }
            if (action is "approve" or "reject") _hasPlan = false;
            if (action is not ("cancel" or "voice_stop"))
            {
                _pendingAction = action;
                SetBusy(true);
            }
            await _process.SendAsync(BuildRequest(action, text));
        }
        catch (Exception ex)
        {
            if (generation == _generation && !IsDisposed) Recover(ex.Message);
        }
    }

    private void ReceiveFromProcess(JsonObject item, int generation)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(new Action(() => { if (!IsDisposed && generation == _generation) HandleMessage(item); })); }
        catch (InvalidOperationException) { }
    }

    private void HandleMessage(JsonObject item)
    {
        string type = item.Text("type");
        if (type == "disconnected") { Recover(item.Text("text")); return; }
        if (type == "acp_permission") { ShowPermission(item); return; }
        if (type == "voice") { SetVoiceState(item.Text("state")); return; }
        if (type == "transcript") { Append("Bạn (giọng nói)", item.Text("text")); return; }
        if (type == "busy") { SetBusy(item["value"]?.GetValue<bool>() == true); return; }
        if (type == "progress") { ShowProgress(item); return; }
        if (type == "cancelled") _hasPlan = false;
        if (_cancelAt != null && type == "approval")
        {
            Recover("Đã dừng khi bản xem trước vừa tới. Chưa duyệt thay đổi.");
            return;
        }
        if (type == "approval" && item["plan"] is JsonObject plan)
        {
            _hasPlan = true; SetBusy(_busy); ShowPlan(plan); _tabs.SelectedIndex = 1;
            Append("Xem trước", "Kế hoạch đã sẵn sàng. Xem bảng trước/sau và bấm Duyệt thay đổi hoặc Bỏ kế hoạch.");
            return;
        }
        if (item["result"] is JsonObject result)
        {
            if (type == "connection")
            {
                if (result["pending_operations"] is JsonArray pending)
                    foreach (var operation in pending) AddOperation(operation?["operation_id"]?.GetValue<string>() ?? "");
                if (result["context"] is JsonObject context) ShowContext(context);
                else { Append("Kết nối", ResultSummary(result)); AddDetails("Kết nối", result); }
            }
            else if (type == "context") ShowContext(result);
            else
            {
                AddOperation(result.Text("operation_id"));
                string label = type == "tool_result" ? ToolLabel(item.Text("tool")) : "Kết quả";
                if (type == "tool_result") label += FinishTool(item);
                Append(label, ResultSummary(result)); AddDetails(label, result);
            }
            if (type == "result") _hasPlan = false;
        }
        else Append(type == "message" ? "Trợ lý" : "Trạng thái", item.Text("text"));
    }

    private void ShowContext(JsonObject context)
    {
        if (context.Text("status") == "error") { Append("Kết nối", ResultSummary(context)); AddDetails("Kết nối", context); return; }
        _status.Text = Path.GetFileName(context.Text("document_name")) + " | " +
            context.Text("insertion_units") + " | Đã chọn: " + context["selection_count"];
        if (context["active"]?.GetValue<bool>() == false) _status.Text += " | Bản vẽ khác đang active";
        _contextSummary = _status.Text;
        if (context["recent_operations"] is JsonArray history)
            foreach (var operation in history) AddOperation(operation?["operation_id"]?.GetValue<string>() ?? "");
        Append("Ngữ cảnh", ContextSummary(context)); AddDetails("Ngữ cảnh", context);
    }

    private void ShowPlan(JsonObject plan)
    {
        if (plan.Text("kind") == "profile_redraw")
        {
            string[] redrawHeaders = ["Hạng mục", "Đối tượng / Lý trình", "Nguồn / Trước", "Thiết lập / Sau"];
            for (int i = 0; i < redrawHeaders.Length; i++) _grid.Columns[i].HeaderText = redrawHeaders[i];
            _grid.AccessibleName = "Kế hoạch vẽ lại trắc dọc tuyến";
            _planTitle.Text = $"Tuyến: {plan.Text("alignment_name")} | Khung: {plan.Text("view_name")}\n{plan.Text("effect")}";
            _grid.Rows.Clear();
            if (plan["preview_rows"] is JsonArray rows)
                foreach (var row in rows.OfType<JsonArray>())
                    _grid.Rows.Add(row.ElementAtOrDefault(0)?.ToString() ?? "", row.ElementAtOrDefault(1)?.ToString() ?? "",
                        row.ElementAtOrDefault(2)?.ToString() ?? "", row.ElementAtOrDefault(3)?.ToString() ?? "");
            return;
        }
        bool road = plan.Text("kind") is "alignment" or "intersection";
        string[] headers = road ? ["Điểm", "X (WCS)", "Y (WCS)", "Đơn vị"] : ["PVI", "Lý trình", "Trước", "Sau"];
        for (int i = 0; i < headers.Length; i++) _grid.Columns[i].HeaderText = headers[i];
        _grid.AccessibleName = road ? "Tọa độ kế hoạch" : "PVI trước và sau thay đổi";
        if (road)
        {
            _planTitle.Text = plan.Text("name") + "\n" + plan.Text("effect");
            _grid.Rows.Clear();
            int index = 0;
            foreach (var point in plan["points"]!.AsArray())
                _grid.Rows.Add(++index, point![0]?.ToString() ?? "", point[1]?.ToString() ?? "", plan.Text("units"));
            return;
        }
        _planTitle.Text = $"Profile: {plan.Text("profile_name")} | Handle {plan.Text("handle")} | " +
            $"Revision {plan["revision"]}\n{plan.Text("effect")}";
        _grid.Rows.Clear();
        if (plan["changes"] is JsonArray changes)
            foreach (JsonObject change in changes.OfType<JsonObject>())
                _grid.Rows.Add(change["index"]?.ToString() ?? "", change["station"]?.ToString() ?? "",
                    change["before"]?.ToString() ?? "", change["after"]?.ToString() ?? "");
    }

    private static string Format(JsonObject value)
    {
        string json = value.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        return json.Length <= 12000 ? json : json[..12000] + "\n[Đã rút gọn hiển thị; dùng bộ lọc để xem chi tiết.]";
    }

    private void AddOperation(string operation)
    {
        if (operation.Length == 0) return;
        if (!_operations.Items.Contains(operation)) _operations.Items.Add(operation);
        _operations.SelectedItem = operation;
    }

    private void Append(string role, string text)
    {
        if (text.Length == 0) return;
        _history.AppendText($"[{DateTime.Now:HH:mm:ss}] {role}\n{text}\n\n");
        if (_history.TextLength > 120000) _history.Text = _history.Text[^100000..];
        _history.SelectionStart = _history.TextLength; _history.ScrollToCaret();
        _lastHistory = _history.Text;
    }

    private void SetBusy(bool busy)
    {
        if (busy && !_busy) StartProgress();
        if (!busy) EndProgress();
        _busy = busy; UseWaitCursor = busy && _permissionId == null;
        _send.Enabled = !busy && !_hasPlan; _refresh.Enabled = !busy && !_hasPlan; _reconnect.Enabled = !busy;
        _configureButton.Enabled = !busy; _reconcile.Enabled = !busy && !_hasPlan;
        _approve.Enabled = !busy && _hasPlan; _reject.Enabled = !busy && _hasPlan;
        _stop.Enabled = busy && _cancelAt == null; _input.ReadOnly = busy || _hasPlan;
        UpdateVoiceButton();
        UpdateReasoningButton();
        if (!busy && _contextSummary.Length > 0)
            _status.Text = (_hasPlan ? "Chờ duyệt kế hoạch | " : "Sẵn sàng | ") + _contextSummary;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _lastInput = _input.Text; _lastHistory = _history.Text;
            _lastOperation = _operations.Text; _lastTab = _tabs.SelectedIndex;
            _lastDetails = _details.Text;
            _progressTimer.Dispose();
            _process?.Dispose(); _process = null; _tips.Dispose(); _reasoningMenu.Dispose();
        }
        base.Dispose(disposing);
    }
}
