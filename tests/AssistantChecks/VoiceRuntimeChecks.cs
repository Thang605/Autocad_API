using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Civil3D.Assistant;
using Civil3D.Assistant.Host;
using Civil3D.Assistant.Host.Voice;

internal static class VoiceRuntimeChecks
{
    public static async Task Run()
    {
        using var input = new Input(); using var output = new Output();
        using var handler = new MockProviderHandler(); using var http = new HttpClient(handler);
        handler.Answers.Enqueue(MockProviderHandler.Tool("civil_plan_profile_shift", new() { ["handle"] = "AB", ["delta"] = 0.5 }, "voice-plan"));
        var audio = new Audio(); var tools = new ToolFixture();
        var settings = new AssistantSettings { Endpoint = "http://127.0.0.1/v1/chat/completions", Model = "fixture",
            Voice = new() { Enabled = true } };
        var runtime = new AssistantRuntime(settings, "unused", 1, http, voice: audio,
            toolConnection: tools, input: input, output: output);
        Task run = runtime.RunAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await output.Until(x => x.Text("type") == "ready", timeout.Token);
            Checks.That(audio.Listens == 0, "voice host never opens microphone on startup");
            input.Send("voice_start");
            await output.Until(x => x.Text("state") == "recording", timeout.Token);
            input.Send("voice_stop");
            var events = await output.Until(x => x.Text("state") == "speaking", timeout.Token);
            Checks.That(events.Any(x => x.Text("type") == "transcript") && events.Any(x => x.Text("type") == "approval") && tools.Writes == 0,
                "stop-recording submits recognized Vietnamese through ordinary approval gate");
            Checks.That(handler.LastRequest!.ToJsonString().Contains("AB"), "voice transcript reaches provider conversation");
            input.Send("cancel");
            events = await output.Idle(timeout.Token);
            Checks.That(events.All(x => x.Text("type") != "cancelled"), "interrupting spoken preview does not discard pending plan");
            input.Send("approve");
            events = await output.Idle(timeout.Token);
            Checks.That(tools.Writes == 1 && events.Any(x => x["result"]?["status"]?.GetValue<string>() == "verified"),
                "explicit approval after interrupted speech writes exactly once");
            input.Send("voice_start");
            await output.Until(x => x.Text("state") == "recording", timeout.Token);
            input.Send("cancel");
            events = await output.Idle(timeout.Token);
            Checks.That(!events.Any(x => x.Text("type") == "transcript") && tools.Writes == 1,
                "cancelling recording sends no recognized text and no mutation");
            settings.Voice.SpeakReplies = false;
            input.Send("chat", "Đọc ngữ cảnh"); await output.Idle(timeout.Token);
            Checks.That(audio.Speaks == 2, "turning off spoken replies preserves text chat without playback");
        }
        finally { input.Finish(); await run.WaitAsync(timeout.Token); }
    }

    private sealed class Input : TextReader
    {
        private readonly Channel<string?> _lines = Channel.CreateUnbounded<string?>();
        public override Task<string?> ReadLineAsync() => _lines.Reader.ReadAsync().AsTask();
        public void Send(string action, string? text = null) => _lines.Writer.TryWrite(new JsonObject { ["action"] = action, ["text"] = text }.ToJsonString());
        public void Finish() => _lines.Writer.TryWrite(null);
    }
    private sealed class Output : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
        private readonly Channel<JsonObject> _events = Channel.CreateUnbounded<JsonObject>();
        public override void WriteLine(string? line) => _events.Writer.TryWrite(JsonData.Object(line!));
        public Task<List<JsonObject>> Idle(CancellationToken ct) => Until(x => x.Text("type") == "busy" && x["value"]!.GetValue<bool>() == false, ct);
        public async Task<List<JsonObject>> Until(Func<JsonObject, bool> match, CancellationToken ct)
        {
            var events = new List<JsonObject>();
            while (true)
            {
                var item = await _events.Reader.ReadAsync(ct); events.Add(item);
                if (item.Text("type") == "error") throw new Exception(item.Text("text"));
                if (match(item)) return events;
            }
        }
    }
    private sealed class Audio : IVoiceSession
    {
        public int Listens, Speaks;
        private TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<string> ListenAsync(Action<string> state, CancellationToken ct)
        {
            Listens++; _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously); state("recording");
            await _stopped.Task.WaitAsync(ct); return "Nâng trắc dọc AB thêm nửa đơn vị";
        }
        public void StopRecording() => _stopped.TrySetResult();
        public async Task SpeakAsync(string text, CancellationToken ct)
        { if (++Speaks == 1) await Task.Delay(Timeout.Infinite, ct); }
    }
    private sealed class ToolFixture : IAssistantTools
    {
        public int Writes;
        public Task<JsonArray> SchemasAsync(CancellationToken ct) => Task.FromResult(new JsonArray(new JsonObject
            { ["type"] = "function", ["function"] = new JsonObject { ["name"] = "civil_plan_profile_shift" } }));
        public Task<JsonObject> CallAsync(string name, JsonObject args, CancellationToken ct) => Task.FromResult(name switch
        {
            "civil_plan_profile_shift" => new JsonObject { ["status"] = "awaiting_approval", ["plan_id"] = "fixture-plan" },
            "civil_apply_plan" when args.Text("plan_id") == "fixture-plan" && args["approved"]!.GetValue<bool>() =>
                new JsonObject { ["status"] = "verified", ["count"] = ++Writes },
            _ => new JsonObject { ["status"] = "ok", ["document_id"] = "fixture-document" }
        });
    }
}
