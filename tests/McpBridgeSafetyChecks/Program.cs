// (C) Copyright 2026 by T27
// Bộ kiểm thử đơn vị thuần .NET cho 5 lõi bảo mật & an toàn P0 của MCP Bridge (không phụ thuộc Autodesk DLL)
using System.Text;
using System.Text.Json;
using MyFirstProject.Shared.Mcp;

int passed = 0;
var failures = new List<string>();

void Check(bool condition, string name)
{
    if (!condition)
    {
        Console.Error.WriteLine("FAIL: " + name);
        failures.Add(name);
        return;
    }
    Console.WriteLine("PASS: " + name);
    passed++;
}

void Throws<TException>(Action action, string name) where TException : Exception
{
    try
    {
        action();
        Console.Error.WriteLine("FAIL (không ném ngoại lệ " + typeof(TException).Name + "): " + name);
        failures.Add(name);
    }
    catch (TException)
    {
        Console.WriteLine("PASS: " + name);
        passed++;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"FAIL (sai loại ngoại lệ {ex.GetType().Name} != {typeof(TException).Name}): {name}");
        failures.Add(name);
    }
}

string tempRoot = Path.Combine(Path.GetTempPath(), "McpBridgeSafetyChecks_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempRoot);

try
{
    // =========================================================================
    // 1. McpBridgePolicy
    // =========================================================================
    Console.WriteLine("\n--- [1] McpBridgePolicy ---");
    string tok1 = McpBridgePolicy.GenerateSessionToken();
    string tok2 = McpBridgePolicy.GenerateSessionToken();
    Check(tok1.Length == 64 && tok2.Length == 64 && tok1 != tok2, "GenerateSessionToken sinh chuỗi 64 hex duy nhất");
    Check(McpBridgePolicy.ValidateToken(tok1, tok1), "ValidateToken khớp chính xác");
    Check(McpBridgePolicy.ValidateToken("  " + tok1 + "\r\n", tok1), "ValidateToken cắt khoảng trắng đầu/cuối");
    Check(!McpBridgePolicy.ValidateToken(tok1, tok2), "ValidateToken từ chối token sai cùng độ dài");
    Check(!McpBridgePolicy.ValidateToken(tok1.Substring(0, 63), tok1), "ValidateToken từ chối token khác độ dài");
    Check(!McpBridgePolicy.ValidateToken("", tok1) && !McpBridgePolicy.ValidateToken(null, tok1) && !McpBridgePolicy.ValidateToken(tok1, "   "),
        "ValidateToken từ chối null/rỗng/khoảng trắng");

    Check(McpBridgePolicy.ExtractTokenFromHeaders("Bearer abc123", "ignored") == "abc123", "ExtractTokenFromHeaders ưu tiên Bearer");
    Check(McpBridgePolicy.ExtractTokenFromHeaders("bearer  xyz ", null) == "xyz", "ExtractTokenFromHeaders không phân biệt hoa/thường Bearer");
    Check(McpBridgePolicy.ExtractTokenFromHeaders(null, "custom-tok") == "custom-tok", "ExtractTokenFromHeaders hỗ trợ header phụ");
    Check(McpBridgePolicy.ExtractTokenFromHeaders("Basic dXNlcjpwYXNz", null) == null, "ExtractTokenFromHeaders bỏ qua Basic auth");

    // Host & Origin loopback vs evil
    Check(McpBridgePolicy.ValidateHostAndOrigin("127.0.0.1:18888", null, 18888).Allowed, "Host 127.0.0.1:18888 hợp lệ");
    Check(McpBridgePolicy.ValidateHostAndOrigin("localhost:18888", "http://localhost:3000", 18888).Allowed, "Host + Origin localhost hợp lệ");
    Check(McpBridgePolicy.ValidateHostAndOrigin("[::1]:18888", "http://[::1]:5173", 18888).Allowed, "Host + Origin IPv6 loopback hợp lệ");
    Check(McpBridgePolicy.ValidateHostAndOrigin("127.0.0.1", "http://127.0.0.1:18888", 18888).Allowed, "Host không kèm port hợp lệ");

    var badHost = McpBridgePolicy.ValidateHostAndOrigin("evil.example:18888", null, 18888);
    Check(!badHost.Allowed && badHost.HttpStatus == 421 && badHost.ErrorCode == "invalid_host", "Chặn evil Host header (421)");
    var wrongPortHost = McpBridgePolicy.ValidateHostAndOrigin("127.0.0.1:19999", null, 18888);
    Check(!wrongPortHost.Allowed && wrongPortHost.HttpStatus == 421, "Chặn Host sai cổng (421)");
    var evilOrigin = McpBridgePolicy.ValidateHostAndOrigin("127.0.0.1:18888", "https://evil.attacker.com", 18888);
    Check(!evilOrigin.Allowed && evilOrigin.HttpStatus == 403 && evilOrigin.ErrorCode == "forbidden_origin", "Chặn Origin ngoài loopback (403)");
    var subdomainOrigin = McpBridgePolicy.ValidateHostAndOrigin("127.0.0.1:18888", "http://127.0.0.1.evil.com", 18888);
    Check(!subdomainOrigin.Allowed && subdomainOrigin.HttpStatus == 403, "Chặn Origin giả mạo prefix loopback");
    var malformedOrigin = McpBridgePolicy.ValidateHostAndOrigin("127.0.0.1:18888", "not a uri", 18888);
    Check(!malformedOrigin.Allowed && malformedOrigin.HttpStatus == 403 && malformedOrigin.ErrorCode == "invalid_origin", "Chặn Origin cú pháp lỗi (403)");

    // ClassifyRequest
    Check(McpBridgePolicy.ClassifyRequest("/health", null) == McpOperationRisk.Read, "Classify /health -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/status", null) == McpOperationRisk.Read, "Classify /status -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/inspect", null) == McpOperationRisk.Read, "Classify /inspect -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/operation", null) == McpOperationRisk.Read, "Classify /operation -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/clear", null) == McpOperationRisk.Destructive, "Classify /clear -> Destructive");
    Check(McpBridgePolicy.ClassifyRequest("/lisp", null) == McpOperationRisk.CodeExecution, "Classify /lisp -> CodeExecution");
    Check(McpBridgePolicy.ClassifyRequest("/reload", null) == McpOperationRisk.Reload, "Classify /reload -> Reload");
    Check(McpBridgePolicy.ClassifyRequest("/draw", null, clearBeforeDraw: false) == McpOperationRisk.SafeWrite, "Classify /draw (no clear) -> SafeWrite");
    Check(McpBridgePolicy.ClassifyRequest("/draw", null, clearBeforeDraw: true) == McpOperationRisk.Destructive, "Classify /draw (clear_before_draw=true) -> Destructive");
    Check(McpBridgePolicy.ClassifyRequest("/table", null) == McpOperationRisk.SafeWrite, "Classify /table -> SafeWrite");
    Check(McpBridgePolicy.ClassifyRequest("/propsets", "list_definitions") == McpOperationRisk.Read, "Classify /propsets list_definitions -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/propsets", "import") == McpOperationRisk.SafeWrite, "Classify /propsets import -> SafeWrite");
    Check(McpBridgePolicy.ClassifyRequest("/manage", "zoom_extents") == McpOperationRisk.Read, "Classify /manage zoom_extents -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/manage", "save") == McpOperationRisk.SafeWrite, "Classify /manage save -> SafeWrite");
    Check(McpBridgePolicy.ClassifyRequest("/civil", "inspect") == McpOperationRisk.Read, "Classify /civil inspect -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/civil", "stake_report", hasWriteSideEffect: false) == McpOperationRisk.Read, "Classify /civil stake_report (no csv) -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/civil", "stake_report", hasWriteSideEffect: true) == McpOperationRisk.SafeWrite, "Classify /civil stake_report (csv) -> SafeWrite");
    Check(McpBridgePolicy.ClassifyRequest("/civil", "test_fl_dynamic_sync") == McpOperationRisk.Destructive, "Classify /civil test_fl_dynamic_sync -> Destructive");
    Check(McpBridgePolicy.ClassifyRequest("/unknown", null) == McpOperationRisk.Destructive, "Classify route lạ -> fail-closed Destructive");

    // Matrix EvaluateAccess: ReadOnly / SafeWrite / FullAccess x 5 risks
    McpOperationRisk[] allRisks = { McpOperationRisk.Read, McpOperationRisk.SafeWrite, McpOperationRisk.Destructive, McpOperationRisk.CodeExecution, McpOperationRisk.Reload };
    foreach (var risk in allRisks)
    {
        var ro = McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, risk, $"route:{risk}");
        bool expectRo = risk == McpOperationRisk.Read;
        Check(ro.Allowed == expectRo && (expectRo || (ro.HttpStatus == 403 && ro.ErrorCode == "policy_read_only")),
            $"Matrix ReadOnly x {risk} => {(expectRo ? "Allow" : "Deny 403")}");

        var sw = McpBridgePolicy.EvaluateAccess(McpAccessMode.SafeWrite, risk, $"route:{risk}");
        bool expectSw = risk == McpOperationRisk.Read || risk == McpOperationRisk.SafeWrite;
        Check(sw.Allowed == expectSw && (expectSw || (sw.HttpStatus == 403 && sw.ErrorCode == "policy_safe_write_only")),
            $"Matrix SafeWrite x {risk} => {(expectSw ? "Allow" : "Deny 403")}");

        var fa = McpBridgePolicy.EvaluateAccess(McpAccessMode.FullAccess, risk, $"route:{risk}");
        Check(fa.Allowed, $"Matrix FullAccess x {risk} => Allow");
    }

    // ReadBodyWithLimitAsync: nhỏ, đúng ngưỡng, vượt 16 MiB (413)
    using (var okStream = new MemoryStream(Encoding.UTF8.GetBytes("{\"msg\":\"Xin chào Việt Nam\"}")))
    {
        var r = await McpBridgePolicy.ReadBodyWithLimitAsync(okStream, 1024);
        Check(r.Ok && !r.TooLarge && r.Body.Contains("Xin chào Việt Nam"), "ReadBodyWithLimitAsync đọc UTF-8 hợp lệ");
    }
    using (var exactStream = new MemoryStream(new byte[1024]))
    {
        var r = await McpBridgePolicy.ReadBodyWithLimitAsync(exactStream, 1024);
        Check(r.Ok && !r.TooLarge && r.Body.Length == 1024, "ReadBodyWithLimitAsync cho phép đúng ngưỡng maxBytes");
    }
    using (var overSmallStream = new MemoryStream(new byte[1025]))
    {
        var r = await McpBridgePolicy.ReadBodyWithLimitAsync(overSmallStream, 1024);
        Check(!r.Ok && r.TooLarge && r.Body == "", "ReadBodyWithLimitAsync chặn vượt ngưỡng tùy chỉnh");
    }
    using (var over16MiB = new MemoryStream(new byte[McpBridgePolicy.DefaultMaxBodyBytes + 1]))
    {
        var r = await McpBridgePolicy.ReadBodyWithLimitAsync(over16MiB);
        Check(!r.Ok && r.TooLarge, "ReadBodyWithLimitAsync chặn vượt 16 MiB mặc định (413)");
    }

    // WriteSessionFile / DeleteSessionFileSafe
    string fakeAppData = Path.Combine(tempRoot, "LocalAppData");
    int testPort = 18999;
    var meta = new McpSessionMetadata
    {
        Port = testPort,
        Pid = 12345,
        Token = tok1,
        BuildId = "build-abc-1",
        AssemblyVersion = "4.0.0.0",
        AccessMode = McpAccessMode.SafeWrite.ToString(),
        RequireDestructiveConfirmation = true,
        StartedUtc = DateTime.UtcNow.ToString("O")
    };
    McpBridgePolicy.WriteSessionFile(meta, fakeAppData);
    string sessionPath = McpBridgePolicy.GetSessionFilePath(testPort, fakeAppData);
    Check(File.Exists(sessionPath), "WriteSessionFile tạo đúng file phiên");
    var parsedMeta = JsonSerializer.Deserialize<McpSessionMetadata>(File.ReadAllText(sessionPath));
    Check(parsedMeta != null && parsedMeta.Token == tok1 && parsedMeta.BuildId == "build-abc-1" &&
          parsedMeta.Port == testPort && parsedMeta.RequireDestructiveConfirmation,
        "WriteSessionFile ghi đầy đủ metadata JSON hợp lệ");

    meta.Token = tok2;
    McpBridgePolicy.WriteSessionFile(meta, fakeAppData);
    var parsedMeta2 = JsonSerializer.Deserialize<McpSessionMetadata>(File.ReadAllText(sessionPath));
    Check(parsedMeta2 != null && parsedMeta2.Token == tok2, "WriteSessionFile ghi đè nguyên tử khi đổi token");

    McpBridgePolicy.DeleteSessionFileSafe(testPort, fakeAppData);
    Check(!File.Exists(sessionPath), "DeleteSessionFileSafe xóa sạch file phiên");
    McpBridgePolicy.DeleteSessionFileSafe(testPort, fakeAppData);
    Check(true, "DeleteSessionFileSafe an toàn khi file không tồn tại");

    // =========================================================================
    // 2. McpRequestGate
    // =========================================================================
    Console.WriteLine("\n--- [2] McpRequestGate ---");
    DateTime gateNow = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
    var gate = new McpRequestGate(capacity: 16, utcNow: () => gateNow);

    // FIFO order + single in-flight
    Check(gate.TryEnqueue("req-1", "op-1", "/draw", true, out var s1, out _, out _) && s1 != null && s1.AheadAtAdmission == 0,
        "Gate enqueue mục 1 thành công");
    Check(gate.TryEnqueue("req-2", "op-2", "/draw", true, out var s2, out _, out _) && s2 != null && s2.AheadAtAdmission == 1,
        "Gate enqueue mục 2 thành công (AheadAtAdmission=1)");
    Check(gate.TryEnqueue("req-3", "op-3", "/status", false, out var s3, out _, out _) && s3 != null && s3.AheadAtAdmission == 2,
        "Gate enqueue mục 3 thành công (AheadAtAdmission=2)");

    var taken1 = gate.TryTakeNext();
    Check(ReferenceEquals(taken1, s1) && taken1!.State == McpSlotState.Running && taken1.HasStarted,
        "Gate TryTakeNext trả đúng FIFO mục 1 và chuyển sang Running");
    Check(gate.TryTakeNext() == null, "Gate không cho phép chạy đồng thời mục 2 khi mục 1 đang InFlight");

    // TryWithdrawBeforeStart: FALSE khi đã Running, TRUE khi còn Queued
    Check(!s1!.TryWithdrawBeforeStart(), "TryWithdrawBeforeStart trả FALSE khi slot đã Running");
    Check(!gate.TryWithdraw(s1), "Gate.TryWithdraw trả FALSE khi slot đã Running");
    Check(gate.TryWithdraw(s2!), "TryWithdrawBeforeStart trả TRUE khi slot đang Queued");
    Check(s2!.WasWithdrawnBeforeStart && !s2.HasStarted && s2.CompletionTask.IsCanceled,
        "Slot thu hồi chuyển trạng thái Withdrawn và hủy CompletionTask");
    Check(!s2.TryWithdrawBeforeStart(), "Thu hồi lần 2 trả FALSE (nguyên tử)");

    s1.CompleteWithResult("ok-1");
    Check(!s1.TryWithdrawBeforeStart() && s1.State == McpSlotState.Completed, "Slot Completed không thể thu hồi");
    gate.ReleaseInFlight(s1);

    // TryTakeNext bỏ qua s2 (đã thu hồi) và lấy s3
    var taken3 = gate.TryTakeNext();
    Check(ReferenceEquals(taken3, s3) && taken3!.OperationId == "op-3", "Gate bỏ qua slot đã thu hồi và lấy FIFO mục 3");
    gate.ReleaseInFlight(s3!);

    // Capacity = 16 -> queue_full ở mục 17
    var capGate = new McpRequestGate(capacity: 16, utcNow: () => gateNow);
    var slots = new List<McpQueueSlot>();
    for (int i = 0; i < 16; i++)
    {
        bool ok = capGate.TryEnqueue($"r-{i}", $"o-{i}", "/draw", true, out var sl, out _, out _);
        if (!ok || sl == null) throw new InvalidOperationException($"Enqueue #{i} thất bại bất ngờ");
        slots.Add(sl);
    }
    var activeFirst = capGate.TryTakeNext(); // 1 in-flight + 15 queued = 16
    Check(activeFirst != null && capGate.GetStats().QueuedCount == 15 && capGate.GetStats().HasInFlight,
        "Gate đếm chính xác 1 InFlight + 15 Queued = 16");
    bool overflow = capGate.TryEnqueue("r-17", "o-17", "/draw", true, out var s17, out var refCode, out _);
    Check(!overflow && s17 == null && refCode == "queue_full", "Capacity=16 chặn yêu cầu thứ 17 với mã queue_full");

    // StopAndWithdrawQueued thu hồi toàn bộ 15 mục đang chờ, không đụng mục đang chạy
    int withdrawnCount = capGate.StopAndWithdrawQueued();
    Check(withdrawnCount == 15, "StopAndWithdrawQueued thu hồi đúng 15 mục đang chờ");
    Check(slots.Skip(1).All(x => x.WasWithdrawnBeforeStart && x.CompletionTask.IsCanceled),
        "Toàn bộ mục đang chờ đều ở trạng thái Withdrawn sau StopAndWithdrawQueued");
    Check(activeFirst!.State == McpSlotState.Running, "StopAndWithdrawQueued không ảnh hưởng mục đang Running");
    bool afterStop = capGate.TryEnqueue("r-after", "o-after", "/status", false, out _, out var stopCode, out _);
    Check(!afterStop && stopCode == "bridge_stopping" && capGate.GetStats().IsStopped,
        "Gate đã dừng từ chối enqueue mới với mã bridge_stopping");
    capGate.ReleaseInFlight(activeFirst);
    capGate.ResetForStart();
    Check(capGate.TryEnqueue("r-restart", "o-restart", "/status", false, out _, out _, out _),
        "ResetForStart cho phép Gate nhận lại yêu cầu");

    // =========================================================================
    // 3. McpOperationJournal & McpConfirmationStore
    // =========================================================================
    Console.WriteLine("\n--- [3] McpOperationJournal & McpConfirmationStore ---");
    DateTime journalNow = new(2026, 11, 27, 13, 0, 0, DateTimeKind.Utc);
    var journal = new McpOperationJournal(maxEntries: 64, ttl: TimeSpan.FromMinutes(10), utcNow: () => journalNow);

    string hashA = McpOperationJournal.ComputeCanonicalHash("{\"b\":2,\"a\":1,\"operation_id\":\"op-1\"}", McpConfirmationStore.NonPlanFields);
    string hashASame = McpOperationJournal.ComputeCanonicalHash("{\"a\":1,\"b\":2,\"dry_run\":true}", McpConfirmationStore.NonPlanFields);
    string hashB = McpOperationJournal.ComputeCanonicalHash("{\"a\":1,\"b\":999}", McpConfirmationStore.NonPlanFields);
    Check(hashA == hashASame && hashA != hashB, "ComputeCanonicalHash bất biến thứ tự key & loại trừ NonPlanFields");

    // Proceed -> InProgress -> Committed -> Replay
    var b1 = journal.BeginOrReplay("op-commit", "/draw", "doc-1", hashA);
    Check(b1.Outcome == McpBeginOutcome.Proceed && b1.Record.Status == McpOperationStatus.Queued,
        "Journal BeginOrReplay mới trả Proceed (Queued)");
    var b1Queued = journal.BeginOrReplay("op-commit", "/draw", "doc-1", hashA);
    Check(b1Queued.Outcome == McpBeginOutcome.InProgress, "Journal trả InProgress khi đang Queued");

    journal.MarkRunning("op-commit", "doc-1", revisionBefore: 10);
    var b1Running = journal.BeginOrReplay("op-commit", "/draw", "doc-1", hashA);
    Check(b1Running.Outcome == McpBeginOutcome.InProgress && b1Running.Record.Status == McpOperationStatus.Running,
        "Journal trả InProgress khi đang Running");

    journal.MarkCompleted("op-commit", McpOperationStatus.Committed, new { status = "success", created = 5 }, undoRecorded: true, revisionAfter: 11);
    var b1Replay = journal.BeginOrReplay("op-commit", "/draw", "doc-1", hashA);
    Check(b1Replay.Outcome == McpBeginOutcome.Replay &&
          b1Replay.Record.ResultJson != null && b1Replay.Record.ResultJson.Contains("\"created\":5") &&
          b1Replay.Record.UndoRecorded == true && b1Replay.Record.DocumentRevisionAfter == 11,
        "Journal trả Replay với đúng ResultJson sau Committed");

    // Conflict: khác payload / khác route / khác documentKey
    Check(journal.BeginOrReplay("op-commit", "/draw", "doc-1", hashB).Outcome == McpBeginOutcome.Conflict,
        "Journal trả Conflict khi cùng operation_id nhưng khác payload");
    Check(journal.BeginOrReplay("op-commit", "/clear", "doc-1", hashA).Outcome == McpBeginOutcome.Conflict,
        "Journal trả Conflict khi cùng operation_id nhưng khác route");
    Check(journal.BeginOrReplay("op-commit", "/draw", "doc-2", hashA).Outcome == McpBeginOutcome.Conflict,
        "Journal trả Conflict khi cùng operation_id nhưng khác document");

    // MarkUnknownCommit không ghi đè bản ghi đã Committed
    journal.MarkUnknownCommit("op-commit", "late timeout");
    Check(journal.TryGet("op-commit")?.Status == McpOperationStatus.Committed,
        "MarkUnknownCommit không ghi đè kết quả thật đã Committed");

    // UnknownCommit -> RequiresReconcile (không tự xóa entry)
    journal.BeginOrReplay("op-unk", "/draw", "doc-1", hashA);
    journal.MarkRunning("op-unk", "doc-1", revisionBefore: 11);
    journal.MarkUnknownCommit("op-unk", "Hết thời gian chờ khi đang chạy");
    var bUnk = journal.BeginOrReplay("op-unk", "/draw", "doc-1", hashA);
    var unkRec = journal.TryGet("op-unk");
    Check(bUnk.Outcome == McpBeginOutcome.RequiresReconcile &&
          unkRec != null && unkRec.Status == McpOperationStatus.UnknownCommit &&
          unkRec.ErrorCode == "timeout_unknown_commit",
        "Journal UnknownCommit trả RequiresReconcile và giữ nguyên bản ghi (không tự xóa)");

    // Refused / Cancelled / Failed -> cho phép chạy lại với cùng operation_id
    foreach (var retryStatus in new[] { McpOperationStatus.Refused, McpOperationStatus.Cancelled, McpOperationStatus.Failed })
    {
        string id = "op-" + retryStatus;
        journal.BeginOrReplay(id, "/draw", "doc-1", hashA);
        journal.MarkCompleted(id, retryStatus, null, errorCode: "err", errorMessage: "msg");
        var retry = journal.BeginOrReplay(id, "/draw", "doc-1", hashA);
        Check(retry.Outcome == McpBeginOutcome.Proceed && retry.Record.Status == McpOperationStatus.Queued && retry.Record.ErrorCode == null,
            $"Journal cho phép chạy lại sau trạng thái {retryStatus}");
    }

    // TTL pruning giữ lại Running, xóa Committed hết hạn
    journal.BeginOrReplay("op-live-run", "/draw", "doc-1", hashA);
    journal.MarkRunning("op-live-run");
    journalNow = journalNow.AddMinutes(20);
    Check(journal.TryGet("op-commit") == null, "Journal dọn bản ghi Committed đã quá TTL");
    Check(journal.TryGet("op-live-run") != null, "Journal không xóa bản ghi đang Running dù quá TTL");

    // McpConfirmationStore: đủ 9 trạng thái + không null-bypass
    DateTime confNow = new(2026, 11, 27, 14, 0, 0, DateTimeKind.Utc);
    var store = new McpConfirmationStore(utcNow: () => confNow);

    Throws<ArgumentException>(() => store.Issue("/clear", "doc-1", hashA, ""), "ConfirmationStore.Issue chặn planFingerprint rỗng");
    Throws<ArgumentException>(() => store.Issue("/clear", "doc-1", hashA, "   "), "ConfirmationStore.Issue chặn planFingerprint khoảng trắng");

    // 1. Missing
    Check(store.ValidateAndConsume(null, "/clear", "doc-1", hashA, "fp-1").State == McpConfirmationState.Missing &&
          store.ValidateAndConsume("   ", "/clear", "doc-1", hashA, "fp-1").State == McpConfirmationState.Missing,
        "ConfirmationStore [1/9] Missing");

    // 2. Unknown
    Check(store.ValidateAndConsume("t27-does-not-exist", "/clear", "doc-1", hashA, "fp-1").State == McpConfirmationState.Unknown,
        "ConfirmationStore [2/9] Unknown");

    var (cTok1, _) = store.Issue("/clear", "doc-1", hashA, "fp-1", TimeSpan.FromMinutes(5));

    // Null/empty planFingerprintNow -> StalePlan (không null-bypass!)
    Check(store.ValidateAndConsume(cTok1, "/clear", "doc-1", hashA, "").State == McpConfirmationState.StalePlan,
        "ConfirmationStore không cho null/empty planFingerprintNow bypass");

    // 3. WrongOperation
    Check(store.ValidateAndConsume(cTok1, "/draw", "doc-1", hashA, "fp-1").State == McpConfirmationState.WrongOperation,
        "ConfirmationStore [3/9] WrongOperation");

    // 4. DocumentChanged
    Check(store.ValidateAndConsume(cTok1, "/clear", "doc-2", hashA, "fp-1").State == McpConfirmationState.DocumentChanged,
        "ConfirmationStore [4/9] DocumentChanged");

    // 5. RequestChanged
    Check(store.ValidateAndConsume(cTok1, "/clear", "doc-1", hashB, "fp-1").State == McpConfirmationState.RequestChanged,
        "ConfirmationStore [5/9] RequestChanged");

    // 6. StalePlan
    Check(store.ValidateAndConsume(cTok1, "/clear", "doc-1", hashA, "fp-2").State == McpConfirmationState.StalePlan,
        "ConfirmationStore [6/9] StalePlan");

    // 7. Valid (tiêu thụ token)
    var validCheck = store.ValidateAndConsume(cTok1, "/clear", "doc-1", hashA, "fp-1");
    Check(validCheck.Ok && validCheck.State == McpConfirmationState.Valid, "ConfirmationStore [7/9] Valid");

    // 8. AlreadyUsed
    Check(store.ValidateAndConsume(cTok1, "/clear", "doc-1", hashA, "fp-1").State == McpConfirmationState.AlreadyUsed,
        "ConfirmationStore [8/9] AlreadyUsed");

    // 9. Expired
    var (cTokExp, _) = store.Issue("/clear", "doc-1", hashA, "fp-1", TimeSpan.FromMinutes(2));
    confNow = confNow.AddMinutes(3);
    Check(store.ValidateAndConsume(cTokExp, "/clear", "doc-1", hashA, "fp-1").State == McpConfirmationState.Expired,
        "ConfirmationStore [9/9] Expired");

    // =========================================================================
    // 4. McpFilePolicy
    // =========================================================================
    Console.WriteLine("\n--- [4] McpFilePolicy ---");
    string allowedDir = Path.Combine(tempRoot, "Work");
    string siblingDir = Path.Combine(tempRoot, "Work2");
    Directory.CreateDirectory(allowedDir);
    Directory.CreateDirectory(siblingDir);
    var roots = McpFilePolicy.ParseAllowedRoots(allowedDir + " ; ");

    Check(McpFilePolicy.ValidateOutputPath(Path.Combine(allowedDir, "sub", "report.csv"), new[] { ".csv" }, roots).Ok,
        "FilePolicy cho phép ghi CSV trong allowedRoots");
    Check(!McpFilePolicy.ValidateOutputPath(Path.Combine(siblingDir, "report.csv"), new[] { ".csv" }, roots).Ok,
        "FilePolicy chặn sibling prefix (Work2 vs Work)");
    Check(!McpFilePolicy.ValidateOutputPath(Path.Combine(allowedDir, "..", "Work2", "escape.csv"), new[] { ".csv" }, roots).Ok,
        "FilePolicy chặn path traversal (..)");
    Check(!McpFilePolicy.ValidateOutputPath(Path.Combine(allowedDir, "report.csv:hidden"), new[] { ".csv" }, roots).Ok,
        "FilePolicy chặn NTFS Alternate Data Stream (ADS)");
    Check(!McpFilePolicy.ValidateOutputPath(Path.Combine(allowedDir, "report.csv."), null, roots).Ok,
        "FilePolicy chặn tên file kết thúc bằng dấu chấm (trailing dot)");
    Check(!McpFilePolicy.ValidateOutputPath(Path.Combine(allowedDir, "report.csv "), null, roots).Ok,
        "FilePolicy chặn tên file kết thúc bằng khoảng trắng");
    Check(!McpFilePolicy.ValidateOutputPath(Path.Combine(allowedDir, "bad\nname.csv"), new[] { ".csv" }, roots).Ok,
        "FilePolicy chặn ký tự điều khiển trong đường dẫn");
    Check(!McpFilePolicy.ValidateOutputPath(@"\\evil-server\share\out.csv", new[] { ".csv" }, null).Ok,
        "FilePolicy chặn đường dẫn UNC khi chưa cấp phép");
    Check(!McpFilePolicy.ValidateInputPath(@"\\evil-server\share\in.dwg", new[] { ".dwg" }, null).Ok,
        "FilePolicy chặn đọc UNC khi chưa cấp phép");

    string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    Check(!McpFilePolicy.ValidateOutputPath(Path.Combine(winDir, "mcp_test.csv"), new[] { ".csv" }, null).Ok,
        "FilePolicy chặn ghi vào thư mục hệ thống Windows");
    string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    Check(!McpFilePolicy.ValidateOutputPath(Path.Combine(progFiles, "mcp_test.csv"), new[] { ".csv" }, null).Ok,
        "FilePolicy chặn ghi vào thư mục Program Files");

    foreach (string blockedExt in new[] { ".lsp", ".dll", ".exe", ".scr", ".bat", ".ps1", ".vlx", ".arx", ".cuix" })
    {
        var res = McpFilePolicy.ValidateOutputPath(Path.Combine(allowedDir, "payload" + blockedExt), new[] { blockedExt }, roots);
        Check(!res.Ok, $"FilePolicy chặn phần mở rộng nguy hiểm '{blockedExt}' dù có trong allowedExtensions");
    }

    Check(McpFilePolicy.ValidateInputPath(Path.Combine(allowedDir, "template.dwg"), new[] { ".dwg" }, roots).Ok,
        "FilePolicy ValidateInputPath cho phép .dwg hợp lệ");
    Check(!McpFilePolicy.ValidateInputPath(Path.Combine(allowedDir, "template.txt"), new[] { ".dwg" }, roots).Ok,
        "FilePolicy ValidateInputPath chặn sai phần mở rộng");

    // WriteTextAtomic: tạo mới, ghi đè nguyên tử, và bảo toàn file đích khi đích bị khóa
    string atomicPath = Path.Combine(allowedDir, "atomic_test.csv");
    McpFilePolicy.WriteTextAtomic(atomicPath, "v1-content", new UTF8Encoding(false));
    Check(File.ReadAllText(atomicPath) == "v1-content", "WriteTextAtomic tạo file mới chính xác");
    McpFilePolicy.WriteTextAtomic(atomicPath, "v2-updated", new UTF8Encoding(false));
    Check(File.ReadAllText(atomicPath) == "v2-updated", "WriteTextAtomic thay thế nguyên tử nội dung mới");

    using (var exclusiveLock = new FileStream(atomicPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        Throws<IOException>(() => McpFilePolicy.WriteTextAtomic(atomicPath, "v3-should-fail", new UTF8Encoding(false)),
            "WriteTextAtomic báo lỗi khi file đích bị khóa độc quyền");
    }
    Check(File.ReadAllText(atomicPath) == "v2-updated", "WriteTextAtomic bảo toàn nguyên vẹn nội dung file đích khi ghi thất bại");
    var strayTemps = Directory.GetFiles(allowedDir, ".*.tmp");
    Check(strayTemps.Length == 0, "WriteTextAtomic dọn sạch toàn bộ file tạm .tmp");

    // EscapeCsvCell: chống CSV Formula Injection & RFC 4180 quotes
    Check(McpFilePolicy.EscapeCsvCell("=CMD|' /C calc'!A0") == "'=CMD|' /C calc'!A0", "EscapeCsvCell chặn formula '='");
    Check(McpFilePolicy.EscapeCsvCell("+1+1") == "'+1+1", "EscapeCsvCell chặn formula '+'");
    Check(McpFilePolicy.EscapeCsvCell("-2+3") == "'-2+3", "EscapeCsvCell chặn formula '-'");
    Check(McpFilePolicy.EscapeCsvCell("@SUM(A1:A2)") == "'@SUM(A1:A2)", "EscapeCsvCell chặn formula '@'");
    Check(McpFilePolicy.EscapeCsvCell("\t=1") == "'\t=1", "EscapeCsvCell chặn formula bắt đầu bằng Tab");
    Check(McpFilePolicy.EscapeCsvCell("a,b") == "\"a,b\"", "EscapeCsvCell bọc dấu nháy kép khi có dấu phẩy (RFC 4180)");
    Check(McpFilePolicy.EscapeCsvCell("say \"hi\"") == "\"say \"\"hi\"\"\"", "EscapeCsvCell nhân đôi dấu nháy kép (RFC 4180)");
    Check(McpFilePolicy.EscapeCsvCell("=HYPERLINK(\"a\",\"b\")") == "\"'=HYPERLINK(\"\"a\"\",\"\"b\"\")\"",
        "EscapeCsvCell kết hợp chống formula + RFC 4180 quotes");
    Check(McpFilePolicy.EscapeCsvCell("Km0+100") == "Km0+100", "EscapeCsvCell giữ nguyên chuỗi thường an toàn");
    Check(McpFilePolicy.EscapeCsvCell(null) == "", "EscapeCsvCell xử lý null trả rỗng");

    // =========================================================================
    // 5. McpNameResolver
    // =========================================================================
    Console.WriteLine("\n--- [5] McpNameResolver ---");
    var docs = new[]
    {
        new DocStub("Road.dwg", @"C:\ProjectA\Road.dwg"),
        new DocStub("Road.dwg", @"C:\ProjectB\Road.dwg"),
        new DocStub("BridgeMain.dwg", @"C:\ProjectA\BridgeMain.dwg"),
        new DocStub("BridgeAux.dwg", @"C:\ProjectA\BridgeAux.dwg")
    };

    // Exact fullPath > exact name (giải quyết trùng basename)
    var rFull = McpNameResolver.Resolve(docs, d => d.Name, d => d.FullPath, @"C:\ProjectB\Road.dwg", strictExactOnly: true, entityKindLabel: "bản vẽ");
    Check(rFull.Ok && rFull.Status == McpResolveStatus.ExactMatch && rFull.Value == docs[1],
        "NameResolver ưu tiên exact fullPath chính xác");

    // 2 mục trùng basename -> Ambiguous
    var rDup = McpNameResolver.Resolve(docs, d => d.Name, d => d.FullPath, "Road.dwg", strictExactOnly: true, entityKindLabel: "bản vẽ");
    Check(!rDup.Ok && rDup.Status == McpResolveStatus.Ambiguous && rDup.Candidates.Count == 2,
        "NameResolver báo Ambiguous khi 2 mục trùng basename");

    // Exact name duy nhất
    var rExact = McpNameResolver.Resolve(docs, d => d.Name, d => d.FullPath, "BridgeMain.dwg", strictExactOnly: true, entityKindLabel: "bản vẽ");
    Check(rExact.Ok && rExact.Status == McpResolveStatus.ExactMatch && rExact.Value == docs[2],
        "NameResolver khớp exact name không mơ hồ");

    // strictExactOnly=true chặn substring & KHÔNG fallback phần tử đầu
    var rStrictSub = McpNameResolver.Resolve(docs, d => d.Name, d => d.FullPath, "BridgeMain", strictExactOnly: true, allowDefaultFirstWhenEmpty: true, entityKindLabel: "bản vẽ");
    Check(!rStrictSub.Ok && rStrictSub.Status == McpResolveStatus.NotFound && rStrictSub.Value == null,
        "NameResolver strictExactOnly=true chặn substring và không fallback phần tử đầu");

    // unique substring chỉ cho phép khi strictExactOnly=false
    var rSoftSub = McpNameResolver.Resolve(docs, d => d.Name, d => d.FullPath, "BridgeMain", strictExactOnly: false, entityKindLabel: "bản vẽ");
    Check(rSoftSub.Ok && rSoftSub.Status == McpResolveStatus.UniqueSubstringMatch && rSoftSub.Value == docs[2],
        "NameResolver strictExactOnly=false cho phép unique substring");

    // substring mơ hồ khi strictExactOnly=false -> Ambiguous
    var rSoftAmb = McpNameResolver.Resolve(docs, d => d.Name, d => d.FullPath, "Bridge", strictExactOnly: false, entityKindLabel: "bản vẽ");
    Check(!rSoftAmb.Ok && rSoftAmb.Status == McpResolveStatus.Ambiguous && rSoftAmb.Candidates.Count == 2,
        "NameResolver strictExactOnly=false báo Ambiguous khi substring khớp >= 2 mục");

    // Empty requested behavior
    var rEmptyNoDefault = McpNameResolver.Resolve(docs, d => d.Name, d => d.FullPath, "", strictExactOnly: true, allowDefaultFirstWhenEmpty: false);
    Check(!rEmptyNoDefault.Ok && rEmptyNoDefault.Status == McpResolveStatus.NotFound,
        "NameResolver rỗng + allowDefaultFirstWhenEmpty=false -> NotFound");
    var rEmptyDefault = McpNameResolver.Resolve(docs, d => d.Name, d => d.FullPath, "", strictExactOnly: true, allowDefaultFirstWhenEmpty: true);
    Check(rEmptyDefault.Ok && rEmptyDefault.Status == McpResolveStatus.DefaultFirst && rEmptyDefault.Value == docs[0],
        "NameResolver rỗng + allowDefaultFirstWhenEmpty=true -> DefaultFirst");
}
finally
{
    try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
}

Console.WriteLine($"\n=========================================");
Console.WriteLine($"TỔNG KẾT McpBridgeSafetyChecks: {passed} PASS, {failures.Count} FAIL");
Console.WriteLine($"=========================================");
if (failures.Count > 0)
{
    foreach (string f in failures) Console.Error.WriteLine(" - " + f);
    Environment.Exit(1);
}

sealed record DocStub(string Name, string FullPath);
