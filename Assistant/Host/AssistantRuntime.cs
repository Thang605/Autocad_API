using System.Text.Json.Nodes;

namespace Civil3D.Assistant.Host;

public sealed partial class AssistantRuntime(AssistantSettings settings, string settingsPath, int pid, HttpClient http,
    string? sessionDirectory = null, string? journalDirectory = null, Voice.IVoiceSession? voice = null,
    IAssistantTools? toolConnection = null, TextReader? input = null, TextWriter? output = null, IChatProvider? provider = null)
{
    private readonly object _outputLock = new();
    private IAssistantTools? _tools = toolConnection;
    private IAssistantConversation? _conversation;
    private CancellationTokenSource? _activeCancellation;
    private Task _active = Task.CompletedTask;

    public async Task RunAsync()
    {
        // Console.In đồng bộ hóa ReadLineAsync; dùng luồng UTF-8 riêng để không phải chờ lệnh kế tiếp.
        using var stdin = input == null ? new StreamReader(Console.OpenStandardInput(), System.Text.Encoding.UTF8) : null;
        Emit(new() { ["type"] = "ready", ["text"] = "Trợ lý sẵn sàng. Kết nối để đọc ngữ cảnh Civil 3D." });
        try
        {
            while (await (input ?? stdin!).ReadLineAsync() is { } line)
            {
                JsonObject request;
                try
                {
                    if (line.Length > 80000) throw new ArgumentException("Yêu cầu quá dài.");
                    request = JsonData.Object(line);
                }
                catch (Exception)
                {
                    EmitError("Yêu cầu giao diện không hợp lệ.");
                    if (_active.IsCompleted) Emit(new() { ["type"] = "busy", ["value"] = false });
                    continue;
                }
                string action = request.Text("action");
                if (action == "acp_permission")
                {
                    if (_conversation is AntigravityConversation agy && request["id"] is JsonValue id && id.TryGetValue<string>(out var key))
                        agy.ResolvePermission(key,
                            request["allow"] is JsonValue answer && answer.TryGetValue<bool>(out var allow) && allow,
                            request["session"] is JsonValue scope && scope.TryGetValue<bool>(out var remember) && remember);
                    continue;
                }
                if (action == "cancel")
                {
                    // Chỉ finally của lượt đang chạy được báo rảnh, kể cả khi Dừng đến muộn.
                    if (!_active.IsCompleted && _activeCancellation != null) _ = _activeCancellation.CancelAsync();
                    continue;
                }
                if (action == "voice_stop") { _voice.StopRecording(); continue; }
                if (!_active.IsCompleted) { EmitError("Đang xử lý; chờ kết quả hoặc bấm Dừng."); continue; }
                _activeCancellation?.Dispose();
                _activeCancellation = new CancellationTokenSource();
                _active = HandleAsync(request, _activeCancellation.Token);
            }
        }
        finally
        {
            _activeCancellation?.Cancel();
            await _active;
            if (_conversation is IAsyncDisposable session) await session.DisposeAsync();
            if (_tools is IAsyncDisposable disposable) await disposable.DisposeAsync();
            _activeCancellation?.Dispose();
        }
    }

    private async Task HandleAsync(JsonObject request, CancellationToken ct)
    {
        Emit(new() { ["type"] = "busy", ["value"] = true });
        try
        {
            string action = request.Text("action");
            _spokenReply = "";
            // The palette sends its saved selection for each new turn. Keep the existing
            // provider/conversation so changing effort never resets history or approval state.
            if (action is "chat" or "voice_start" && request.ContainsKey("reasoning_effort"))
            {
                string effort = request["reasoning_effort"]?.GetValue<string>()
                    ?? throw new ArgumentException("Mức suy luận không hợp lệ.");
                AssistantSettings.ValidateReasoningEffort(effort);
                settings.ReasoningEffort = effort;
            }
            if (_tools == null)
            {
                var candidate = await McpConnection.StartAsync(settingsPath, ct, sessionDirectory, journalDirectory);
                try
                {
                    var connected = await candidate.CallAsync("civil_connect", new() { ["pid"] = pid }, ct).WaitAsync(ct);
                    Emit(new() { ["type"] = "connection", ["result"] = connected.Copy() });
                    if (connected.Text("status") != "ok") return;
                    _tools = candidate;
                }
                finally { if (_tools == null) await candidate.DisposeAsync(); }
            }
            _conversation ??= settings.Provider == "antigravity"
                ? new AntigravityConversation(settings, _tools, ReceiveConversation)
                : new Conversation(provider ?? new ChatProvider(http, settings), _tools, settings.MaxSteps, ReceiveConversation);
            switch (action)
            {
                case "connect":
                case "context":
                    Emit(new() { ["type"] = "context", ["result"] = await _tools.CallAsync("civil_context", new(), ct) });
                    break;
                case "chat":
                    settings.Validate();
                    await _conversation!.AskAsync(request.Text("text"), ct);
                    break;
                case "voice_start":
                    settings.Validate();
                    string transcript = await _voice.ListenAsync(VoiceState, ct);
                    Emit(new() { ["type"] = "transcript", ["text"] = transcript });
                    VoiceState("thinking");
                    await _conversation!.AskAsync(transcript, ct);
                    break;
                case "approve": await _conversation!.DecideAsync(true, ct); break;
                case "reject": await _conversation!.DecideAsync(false, ct); break;
                case "reconcile":
                    Emit(new() { ["type"] = "result", ["result"] = await _tools.CallAsync("civil_reconcile",
                        new() { ["operation_id"] = request.Text("operation_id") }, ct) });
                    break;
                default: throw new ArgumentException("Hành động không hợp lệ.");
            }
            await SpeakReplyAsync(ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { EmitError("Hết thời gian chờ phản hồi. Xem kết quả và đối soát nếu đã có thao tác ghi."); }
        catch (OperationCanceledException) { _conversation?.ResetAfterCancellation(); }
        catch (Exception ex) { EmitError(ex.Message); }
        finally { VoiceState("idle"); Emit(new() { ["type"] = "busy", ["value"] = false }); }
    }

    private void EmitError(string message) => Emit(new() { ["type"] = "error", ["text"] = message });
    private void Emit(JsonObject item)
    {
        lock (_outputLock)
        {
            var writer = output ?? Console.Out;
            writer.WriteLine(item.ToJsonString());
            writer.Flush();
        }
    }
}
