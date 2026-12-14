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
    Check(McpBridgePolicy.ClassifyRequest("/assistant/road-preview", null) == McpOperationRisk.Read, "Road preview is read only");
    Check(McpBridgePolicy.ClassifyRequest("/assistant/road-read", null) == McpOperationRisk.Read, "Road verification is read only");
    Check(McpBridgePolicy.ClassifyRequest("/assistant/road-apply", null) == McpOperationRisk.SafeWrite, "Road apply needs write access");
    Check(McpBridgePolicy.ClassifyRequest("/assistant/context", null) == McpOperationRisk.Read, "Assistant context is read only");
    Check(McpBridgePolicy.ClassifyRequest("/assistant/profile", null) == McpOperationRisk.Read, "Assistant profile snapshot is read only");
    Check(McpBridgePolicy.ClassifyRequest("/assistant/profile-shift", null) == McpOperationRisk.SafeWrite, "Assistant profile shift requires write permission");
    Check(!McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, McpOperationRisk.SafeWrite, "/assistant/profile-shift").Allowed, "ReadOnly rejects Assistant writes");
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

    // ClassifyRequest & EvaluateAccess cho Gói 2: POST /bulk
    Check(McpBridgePolicy.ClassifyRequest("/bulk", "summary") == McpOperationRisk.Read, "Classify /bulk summary -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/bulk", "select_where") == McpOperationRisk.Read, "Classify /bulk select_where -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/bulk", "dimension_truth") == McpOperationRisk.Read, "Classify /bulk dimension_truth -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/bulk", "modify_where", dryRun: true) == McpOperationRisk.Read, "Classify /bulk modify_where (dry_run=true) -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/bulk", "layer_rename", dryRun: true) == McpOperationRisk.Read, "Classify /bulk layer_rename (dry_run=true) -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/bulk", "layer_merge", dryRun: true) == McpOperationRisk.Read, "Classify /bulk layer_merge (dry_run=true) -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/bulk", "modify_where", dryRun: false) == McpOperationRisk.SafeWrite, "Classify /bulk modify_where (dry_run=false) -> SafeWrite");
    Check(McpBridgePolicy.ClassifyRequest("/bulk", "layer_rename", dryRun: false) == McpOperationRisk.SafeWrite, "Classify /bulk layer_rename (dry_run=false) -> SafeWrite");
    Check(McpBridgePolicy.ClassifyRequest("/bulk", "layer_merge", dryRun: false) == McpOperationRisk.SafeWrite, "Classify /bulk layer_merge (dry_run=false) -> SafeWrite");
    Check(McpBridgePolicy.ClassifyRequest("/bulk", "unknown_bulk_action", dryRun: false) == McpOperationRisk.SafeWrite, "Classify /bulk action lạ -> SafeWrite");

    foreach (string writeAct in new[] { "modify_where", "layer_rename", "layer_merge" })
    {
        var dryRisk = McpBridgePolicy.ClassifyRequest("/bulk", writeAct, dryRun: true);
        var applyRisk = McpBridgePolicy.ClassifyRequest("/bulk", writeAct, dryRun: false);
        Check(McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, dryRisk, $"/bulk:{writeAct}").Allowed,
            $"ReadOnly cho phép /bulk:{writeAct} khi dry_run=true");
        var roApply = McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, applyRisk, $"/bulk:{writeAct}");
        Check(!roApply.Allowed && roApply.HttpStatus == 403 && roApply.ErrorCode == "policy_read_only",
            $"ReadOnly chặn 403 /bulk:{writeAct} khi dry_run=false");
        Check(McpBridgePolicy.EvaluateAccess(McpAccessMode.SafeWrite, applyRisk, $"/bulk:{writeAct}").Allowed,
            $"SafeWrite cho phép /bulk:{writeAct} khi dry_run=false");
    }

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

    // =========================================================================
    // 6. McpQueryAndFilterCore (Gói 2)
    // =========================================================================
    Console.WriteLine("\n--- [6] McpQueryAndFilterCore ---");
    static JsonElement ParseJson(string json) => JsonDocument.Parse(json).RootElement.Clone();

    // Parse where: từ chối khóa lạ, từ chối rỗng khi !allowEmpty, cho phép rỗng khi allowEmpty=true
    Throws<ArgumentException>(() => McpEntityFilterSpec.Parse(ParseJson("{\"bogus_key\":[\"A\"]}"), null, allowEmpty: true),
        "FilterSpec.Parse từ chối khóa lạ trong where");
    Throws<ArgumentException>(() => McpEntityFilterSpec.Parse(ParseJson("{}"), null, allowEmpty: false),
        "FilterSpec.Parse từ chối object rỗng khi allowEmpty=false");
    Throws<ArgumentException>(() => McpEntityFilterSpec.Parse(default, null, allowEmpty: false),
        "FilterSpec.Parse từ chối undefined khi allowEmpty=false");
    Throws<ArgumentException>(() => McpEntityFilterSpec.Parse(ParseJson("[1,2,3]"), null, allowEmpty: true),
        "FilterSpec.Parse từ chối where không phải JSON object");
    var emptyAllowed = McpEntityFilterSpec.Parse(ParseJson("{}"), null, allowEmpty: true);
    Check(emptyAllowed.IsEmpty && emptyAllowed.Space == "model", "FilterSpec.Parse cho phép rỗng khi allowEmpty=true và mặc định space=model");

    // Validate space và spaceOverride
    var spPaper = McpEntityFilterSpec.Parse(ParseJson("{\"space\":\"paper\",\"layers\":[\"01_TEXT\"]}"), null, allowEmpty: false);
    Check(spPaper.Space == "paper" && !spPaper.IsEmpty, "FilterSpec.Parse đọc space='paper' từ where");
    var spOverride = McpEntityFilterSpec.Parse(ParseJson("{\"space\":\"paper\",\"layers\":[\"01_TEXT\"]}"), "all", allowEmpty: false);
    Check(spOverride.Space == "all", "FilterSpec.Parse ưu tiên spaceOverride='all'");
    Throws<ArgumentException>(() => McpEntityFilterSpec.Parse(ParseJson("{\"space\":\"world\"}"), null, allowEmpty: true),
        "FilterSpec.Parse từ chối space lạ");

    // Validate bbox hợp lệ / lệch / sai độ dài / NaN
    var okBbox = McpEntityFilterSpec.Parse(ParseJson("{\"bbox\":[0, -10.5, 100, 50.25]}"), null, allowEmpty: false);
    Check(okBbox.Bbox != null && okBbox.Bbox.Length == 4 && okBbox.Bbox[0] == 0 && okBbox.Bbox[3] == 50.25,
        "FilterSpec.Parse nhận bbox 4 số hữu hạn hợp lệ");
    Throws<ArgumentException>(() => McpEntityFilterSpec.Parse(ParseJson("{\"bbox\":[100, 0, 50, 50]}"), null, allowEmpty: false),
        "FilterSpec.Parse từ chối bbox lệch minX > maxX");
    Throws<ArgumentException>(() => McpEntityFilterSpec.Parse(ParseJson("{\"bbox\":[0, 60, 50, 10]}"), null, allowEmpty: false),
        "FilterSpec.Parse từ chối bbox lệch minY > maxY");
    Throws<ArgumentException>(() => McpEntityFilterSpec.Parse(ParseJson("{\"bbox\":[0, 0, 10]}"), null, allowEmpty: false),
        "FilterSpec.Parse từ chối bbox sai độ dài (!=4)");
    Throws<ArgumentException>(() => McpEntityFilterSpec.Parse(ParseJson("{\"bbox\":[0, \"NaN\", 10, 10]}"), null, allowEmpty: false),
        "FilterSpec.Parse từ chối bbox chứa giá trị không phải số hữu hạn (NaN)");
    Throws<ArgumentException>(() => McpEntityFilterSpec.Parse(ParseJson("{\"colors\":[257]}"), null, allowEmpty: false),
        "FilterSpec.Parse từ chối color ngoài phạm vi 0..256");

    // Matches theo đủ tiêu chí: type, layer, color, linetype, block, text, bbox, space
    var sampleEnt = new McpEntitySummaryItem
    {
        Handle = "A10",
        Type = "INSERT",
        Layer = "12_KY_HIEU_BLOCK",
        Color = 4,
        Linetype = "ByLayer",
        Lineweight = -1,
        Space = "model",
        BlockName = "COC_GPMB",
        TextContent = "Coc Km0+100 Trai",
        MinX = 10,
        MinY = 20,
        MaxX = 30,
        MaxY = 40,
        HasExtents = true,
        IsOnLockedLayer = false
    };
    var fullFilter = McpEntityFilterSpec.Parse(ParseJson(
        "{\"types\":[\"insert\"],\"layers\":[\"12_ky_hieu_block\"],\"colors\":[4],\"linetypes\":[\"bylayer\"],\"block_names\":[\"coc_gpmb\"],\"text_contains\":\"km0+100\",\"bbox\":[25,35,50,60]}"),
        "model", allowEmpty: false);
    Check(fullFilter.Matches(sampleEnt), "FilterSpec.Matches khớp chính xác tổ hợp type/layer/color/linetype/block/text/bbox/space (case-insensitive)");

    var missType = McpEntityFilterSpec.Parse(ParseJson("{\"types\":[\"LINE\"]}"), "model", allowEmpty: false);
    Check(!missType.Matches(sampleEnt), "FilterSpec.Matches loại đúng khi khác type");
    var missLayer = McpEntityFilterSpec.Parse(ParseJson("{\"layers\":[\"01_TEXT\"]}"), "model", allowEmpty: false);
    Check(!missLayer.Matches(sampleEnt), "FilterSpec.Matches loại đúng khi khác layer");
    var missColor = McpEntityFilterSpec.Parse(ParseJson("{\"colors\":[1,2]}"), "model", allowEmpty: false);
    Check(!missColor.Matches(sampleEnt), "FilterSpec.Matches loại đúng khi khác color");
    var missLt = McpEntityFilterSpec.Parse(ParseJson("{\"linetypes\":[\"DASHED\"]}"), "model", allowEmpty: false);
    Check(!missLt.Matches(sampleEnt), "FilterSpec.Matches loại đúng khi khác linetype");
    var missBlk = McpEntityFilterSpec.Parse(ParseJson("{\"block_names\":[\"OTHER_BLK\"]}"), "model", allowEmpty: false);
    Check(!missBlk.Matches(sampleEnt), "FilterSpec.Matches loại đúng khi khác block_name");
    var missTxt = McpEntityFilterSpec.Parse(ParseJson("{\"text_contains\":\"Km9+999\"}"), "model", allowEmpty: false);
    Check(!missTxt.Matches(sampleEnt), "FilterSpec.Matches loại đúng khi không chứa text");
    var missBbox = McpEntityFilterSpec.Parse(ParseJson("{\"bbox\":[31, 41, 100, 100]}"), "model", allowEmpty: false);
    Check(!missBbox.Matches(sampleEnt), "FilterSpec.Matches loại đúng khi ngoài bbox");
    var missSpace = McpEntityFilterSpec.Parse(ParseJson("{\"types\":[\"INSERT\"]}"), "paper", allowEmpty: false);
    Check(!missSpace.Matches(sampleEnt), "FilterSpec.Matches loại đúng khi khác space (model vs paper)");
    var allSpace = McpEntityFilterSpec.Parse(ParseJson("{\"types\":[\"INSERT\"]}"), "all", allowEmpty: false);
    Check(allSpace.Matches(sampleEnt), "FilterSpec.Matches cho phép cả model & paper khi space='all'");

    var nanEnt = new McpEntitySummaryItem { Handle = "NAN1", Type = "LINE", Layer = "0", Space = "model", MinX = double.NaN, MinY = 0, MaxX = 10, MaxY = 10, HasExtents = true };
    Check(!okBbox.Matches(nanEnt), "FilterSpec.Matches không crash và loại entity có tọa độ extents NaN");
    var noExtEnt = new McpEntitySummaryItem { Handle = "NOEXT", Type = "LINE", Layer = "0", Space = "model", HasExtents = false };
    Check(!okBbox.Matches(noExtEnt), "FilterSpec.Matches loại entity không có extents khi lọc theo bbox");

    // McpEntityPatchSpec: khóa lạ, ConstantWidth/GlobalWidth, lineweight hợp lệ/sai, WouldChange
    Throws<ArgumentException>(() => McpEntityPatchSpec.Parse(ParseJson("{}")), "PatchSpec.Parse từ chối object rỗng");
    Throws<ArgumentException>(() => McpEntityPatchSpec.Parse(ParseJson("{\"unknown_prop\":1}")), "PatchSpec.Parse từ chối khóa lạ");
    Throws<ArgumentException>(() => McpEntityPatchSpec.Parse(ParseJson("{\"ConstantWidth\":0.5}")), "PatchSpec.Parse chặn ConstantWidth");
    Throws<ArgumentException>(() => McpEntityPatchSpec.Parse(ParseJson("{\"constant_width\":0.5}")), "PatchSpec.Parse chặn constant_width");
    Throws<ArgumentException>(() => McpEntityPatchSpec.Parse(ParseJson("{\"GlobalWidth\":0.35}")), "PatchSpec.Parse chặn GlobalWidth");
    Throws<ArgumentException>(() => McpEntityPatchSpec.Parse(ParseJson("{\"global_width\":0.35}")), "PatchSpec.Parse chặn global_width");
    Throws<ArgumentException>(() => McpEntityPatchSpec.Parse(ParseJson("{\"lineweight\":-4}")), "PatchSpec.Parse chặn lineweight=-4");
    Throws<ArgumentException>(() => McpEntityPatchSpec.Parse(ParseJson("{\"lineweight\":12}")), "PatchSpec.Parse chặn lineweight=12 không thuộc chuẩn AutoCAD");
    Throws<ArgumentException>(() => McpEntityPatchSpec.Parse(ParseJson("{\"lineweight\":250}")), "PatchSpec.Parse chặn lineweight=250 > 211");
    Throws<ArgumentException>(() => McpEntityPatchSpec.Parse(ParseJson("{\"color\":257}")), "PatchSpec.Parse chặn color=257");
    Throws<ArgumentException>(() => McpEntityPatchSpec.Parse(ParseJson("{\"color\":-1}")), "PatchSpec.Parse chặn color=-1");

    foreach (int validLw in new[] { -1, -2, -3, 0, 13, 18, 25, 35, 70, 100, 211 })
    {
        var pLw = McpEntityPatchSpec.Parse(ParseJson($"{{\"lineweight\":{validLw}}}"));
        Check(pLw.Lineweight == validLw, $"PatchSpec.Parse chấp nhận lineweight hợp lệ {validLw}");
    }
    var pStrVals = McpEntityPatchSpec.Parse(ParseJson("{\"layer\":\"06_THEP\",\"color\":\"ByLayer\",\"linetype\":\"Continuous\",\"lineweight\":\"ByLayer\"}"));
    Check(pStrVals.Layer == "06_THEP" && pStrVals.Color == 256 && pStrVals.Linetype == "Continuous" && pStrVals.Lineweight == -1,
        "PatchSpec.Parse hỗ trợ chuỗi ByLayer cho color & lineweight");

    var noChangePatch = McpEntityPatchSpec.Parse(ParseJson("{\"layer\":\"12_ky_hieu_block\",\"color\":4,\"linetype\":\"bylayer\",\"lineweight\":-1}"));
    Check(!noChangePatch.WouldChange(sampleEnt), "PatchSpec.WouldChange trả false khi thuộc tính giữ nguyên");
    var changePatch = McpEntityPatchSpec.Parse(ParseJson("{\"layer\":\"01_TEXT\"}"));
    Check(changePatch.WouldChange(sampleEnt), "PatchSpec.WouldChange trả true khi khác layer");

    // McpSpatialSummaryBuilder: grid, extents, top layers + other_layers_count, clamp
    var summaryItems = new List<McpEntitySummaryItem>
    {
        new() { Handle = "1", Type = "LINE", Layer = "L1", MinX = 0, MinY = 0, MaxX = 10, MaxY = 10, HasExtents = true },
        new() { Handle = "2", Type = "LINE", Layer = "L1", MinX = 2, MinY = 2, MaxX = 8, MaxY = 8, HasExtents = true },
        new() { Handle = "3", Type = "CIRCLE", Layer = "L2", MinX = 90, MinY = 90, MaxX = 100, MaxY = 100, HasExtents = true },
        new() { Handle = "4", Type = "TEXT", Layer = "L3", MinX = 90, MinY = 0, MaxX = 100, MaxY = 10, HasExtents = true },
        new() { Handle = "5", Type = "TEXT", Layer = "L4", HasExtents = false }
    };
    var sum = McpSpatialSummaryBuilder.Build(summaryItems, gridRows: 2, gridCols: 2, topN: 2);
    Check(sum.TotalEntities == 5 && sum.EntitiesWithExtents == 4, "SpatialSummaryBuilder đếm đúng tổng & số có extents");
    Check(sum.Extents != null && sum.Extents.MinX == 0 && sum.Extents.MinY == 0 && sum.Extents.MaxX == 100 && sum.Extents.MaxY == 100,
        "SpatialSummaryBuilder tính đúng extents [0,0,100,100]");
    Check(sum.CountsByType["LINE"] == 2 && sum.CountsByType["TEXT"] == 2 && sum.CountsByType["CIRCLE"] == 1,
        "SpatialSummaryBuilder thống kê đúng counts_by_type");
    Check(sum.CountsByLayer.Count == 2 && sum.CountsByLayer["L1"] == 2 && sum.OtherLayersCount == 2 && sum.OtherLayersEntityCount == 2,
        "SpatialSummaryBuilder cắt đúng topN=2 và gom other_layers_count");
    Check(sum.SpatialGrid.Count == 3 && sum.SpatialGrid.Sum(c => c.Count) == 4 &&
          sum.SpatialGrid.Any(c => c.Row == 0 && c.Col == 0 && c.Count == 2) &&
          sum.SpatialGrid.Any(c => c.Row == 0 && c.Col == 1 && c.Count == 1) &&
          sum.SpatialGrid.Any(c => c.Row == 1 && c.Col == 1 && c.Count == 1) &&
          sum.SpatialGrid.All(c => c.Count > 0),
        "SpatialSummaryBuilder chia lưới 2x2 chính xác và chỉ trả ô count > 0");
    var clampedSum = McpSpatialSummaryBuilder.Build(summaryItems, gridRows: 99, gridCols: 0, topN: 500);
    Check(clampedSum.GridRows == 20 && clampedSum.GridCols == 1, "SpatialSummaryBuilder clamp gridRows/gridCols vào [1,20]");

    // McpPagingHelper: truncated & next_offset
    var pgSrc = new[] { "e0", "e1", "e2", "e3", "e4" };
    var p0 = McpPagingHelper.Slice(pgSrc, offset: 0, limit: 2);
    Check(p0.Total == 5 && p0.Items.Count == 2 && p0.Items[0] == "e0" && p0.Truncated && p0.NextOffset == 2,
        "PagingHelper trang đầu tính đúng truncated=true & next_offset=2");
    var p1 = McpPagingHelper.Slice(pgSrc, offset: 2, limit: 2);
    Check(p1.Items.Count == 2 && p1.Items[0] == "e2" && p1.Truncated && p1.NextOffset == 4,
        "PagingHelper trang giữa tính đúng truncated=true & next_offset=4");
    var p2 = McpPagingHelper.Slice(pgSrc, offset: 4, limit: 2);
    Check(p2.Items.Count == 1 && p2.Items[0] == "e4" && !p2.Truncated && p2.NextOffset == null,
        "PagingHelper trang cuối tính đúng truncated=false & next_offset=null");
    var pPast = McpPagingHelper.Slice(pgSrc, offset: 10, limit: 2);
    Check(pPast.Items.Count == 0 && !pPast.Truncated && pPast.NextOffset == null && pPast.Total == 5,
        "PagingHelper offset vượt tổng trả rỗng không lỗi");
    var pClamped = McpPagingHelper.Slice(pgSrc, offset: -5, limit: 9999, maxLimit: 500);
    Check(pClamped.Offset == 0 && pClamped.Limit == 500 && pClamped.Items.Count == 5 && !pClamped.Truncated,
        "PagingHelper chuẩn hóa offset âm -> 0 và clamp limit <= maxLimit");

    // =========================================================================
    // 7. McpDimensionTruthCore (Gói 2)
    // =========================================================================
    Console.WriteLine("\n--- [7] McpDimensionTruthCore ---");
    var dimCases = new List<McpDimensionSnapshot>
    {
        // 1. Sạch với <> (KHÔNG được báo lỗi giả!)
        new() { Handle = "D01", DimType = "Aligned", Space = "model", Layer = "03_DIM", Measurement = 7.50, GeometricValue = 7.50, Dimlfac = 1.0, RawTextOverride = "<>m", EffectiveText = "7.50m", IsLinearKind = true },
        // 2. Sạch không override
        new() { Handle = "D02", DimType = "Rotated", Space = "model", Layer = "03_DIM", Measurement = 12.00, GeometricValue = 12.00, Dimlfac = 1.0, RawTextOverride = "", EffectiveText = "12.00", IsLinearKind = true },
        // 3. Sạch override VN khớp số thật ("7,50m" == 7.50) -> KHÔNG báo lying_override
        new() { Handle = "D03", DimType = "Aligned", Space = "model", Layer = "03_DIM", Measurement = 7.50, GeometricValue = 7.50, Dimlfac = 1.0, RawTextOverride = "7,50m", EffectiveText = "7,50m", IsLinearKind = true },
        // 4. lying_override với dấu phẩy thập phân VN ("7,50m" vs thực 5.00)
        new() { Handle = "D04", DimType = "Aligned", Space = "model", Layer = "03_DIM", Measurement = 5.00, GeometricValue = 5.00, Dimlfac = 1.0, RawTextOverride = "7,50m", EffectiveText = "7,50m", IsLinearKind = true },
        // 5. lying_override bên trong MText formatting ("{\H2.5;9,25m}" vs thực 7.50)
        new() { Handle = "D05", DimType = "Aligned", Space = "model", Layer = "03_DIM", Measurement = 7.50, GeometricValue = 7.50, Dimlfac = 1.0, RawTextOverride = "{\\H2.5;9,25m}", EffectiveText = "9,25m", IsLinearKind = true },
        // 6. non_numeric_override
        new() { Handle = "D06", DimType = "Aligned", Space = "model", Layer = "03_DIM", Measurement = 4.00, GeometricValue = 4.00, Dimlfac = 1.0, RawTextOverride = "TYP.", EffectiveText = "TYP.", IsLinearKind = true },
        // 7. dimlfac_mismatch
        new() { Handle = "D07", DimType = "Rotated", Space = "model", Layer = "03_DIM", Measurement = 10.0, GeometricValue = 10.0, Dimlfac = 0.5, RawTextOverride = "", EffectiveText = "5.00", IsLinearKind = true },
        // 8. duplicate_prefix: %%c%%c
        new() { Handle = "D08", DimType = "Diametric", Space = "model", Layer = "03_DIM", Measurement = 100.0, GeometricValue = 100.0, Dimlfac = 1.0, RawTextOverride = "%%c%%c<>", EffectiveText = "ØØ100", IsLinearKind = true },
        // 9. duplicate_prefix: ØØ
        new() { Handle = "D09", DimType = "Diametric", Space = "model", Layer = "03_DIM", Measurement = 80.0, GeometricValue = 80.0, Dimlfac = 1.0, RawTextOverride = "", EffectiveText = "ØØ80", IsLinearKind = true },
        // 10. suppressed_text (chỉ khoảng trắng)
        new() { Handle = "D10", DimType = "Aligned", Space = "model", Layer = "03_DIM", Measurement = 6.0, GeometricValue = 6.0, Dimlfac = 1.0, RawTextOverride = "   ", EffectiveText = "   ", IsLinearKind = true },
        // 11. hidden_layer (LayerOff / Frozen / NotPlottable)
        new() { Handle = "D11", DimType = "Aligned", Space = "model", Layer = "11_VIEWPORT", LayerNotPlottable = true, Measurement = 3.0, GeometricValue = 3.0, Dimlfac = 1.0, RawTextOverride = "", EffectiveText = "3.00", IsLinearKind = true },
        // 12. zero_or_degenerate
        new() { Handle = "D12", DimType = "Aligned", Space = "model", Layer = "03_DIM", Measurement = 0.0, GeometricValue = 0.0, Dimlfac = 1.0, RawTextOverride = "", EffectiveText = "0.00", IsLinearKind = true },
        // 13. geometry_measurement_drift
        new() { Handle = "D13", DimType = "Aligned", Space = "model", Layer = "03_DIM", Measurement = 10.0, GeometricValue = 10.50, Dimlfac = 1.0, RawTextOverride = "<>", EffectiveText = "10.00", IsLinearKind = true },
        // 14. Skipped: DimType="Other"
        new() { Handle = "D14", DimType = "Other", Space = "model", Layer = "03_DIM", Measurement = 5.0, Dimlfac = 1.0, IsLinearKind = false },
        // 15. Skipped: Ordinate thiếu measurement hữu hạn & không có geometric value
        new() { Handle = "D15", DimType = "Ordinate", Space = "model", Layer = "03_DIM", Measurement = double.NaN, GeometricValue = null, Dimlfac = 1.0, IsLinearKind = true }
    };

    var dimReport = McpDimensionTruthCore.Evaluate(dimCases, tolerance: 0.01, maxIssues: 200);
    Check(dimReport.TotalDimensions == 15 && dimReport.CheckedCount == 13 && dimReport.SkippedCount == 2,
        $"DimensionTruthCore tách đúng Total=15, Checked=13, Skipped=2 (thực tế: {dimReport.TotalDimensions}/{dimReport.CheckedCount}/{dimReport.SkippedCount})");
    Check(!dimReport.Issues.Any(i => i.Handle is "D01" or "D02" or "D03"),
        "DimensionTruthCore KHÔNG báo lỗi giả cho dim sạch (<>, không override, và 7,50m đúng số)");
    Check(dimReport.Issues.Any(i => i.Handle == "D04" && i.Code == "lying_override" && i.Severity == "error"),
        "DimensionTruthCore bắt lying_override với số dấu phẩy thập phân VN '7,50m'");
    Check(dimReport.Issues.Any(i => i.Handle == "D05" && i.Code == "lying_override" && i.Severity == "error"),
        "DimensionTruthCore bắt lying_override trong MText formatting '{\\H2.5;9,25m}'");
    Check(dimReport.Issues.Any(i => i.Handle == "D06" && i.Code == "non_numeric_override" && i.Severity == "warning"),
        "DimensionTruthCore bắt non_numeric_override ('TYP.')");
    Check(dimReport.Issues.Any(i => i.Handle == "D07" && i.Code == "dimlfac_mismatch" && i.Severity == "warning"),
        "DimensionTruthCore bắt dimlfac_mismatch (DIMLFAC=0.5)");
    Check(dimReport.Issues.Any(i => i.Handle == "D08" && i.Code == "duplicate_prefix" && i.Severity == "warning"),
        "DimensionTruthCore bắt duplicate_prefix '%%c%%c'");
    Check(dimReport.Issues.Any(i => i.Handle == "D09" && i.Code == "duplicate_prefix" && i.Severity == "warning"),
        "DimensionTruthCore bắt duplicate_prefix 'ØØ'");
    Check(dimReport.Issues.Any(i => i.Handle == "D10" && i.Code == "suppressed_text" && i.Severity == "warning") &&
          !dimReport.Issues.Any(i => i.Handle == "D10" && i.Code == "non_numeric_override"),
        "DimensionTruthCore bắt suppressed_text (khoảng trắng) và không gắn nhầm non_numeric_override");
    Check(dimReport.Issues.Any(i => i.Handle == "D11" && i.Code == "hidden_layer" && i.Severity == "warning"),
        "DimensionTruthCore bắt hidden_layer (LayerNotPlottable)");
    Check(dimReport.Issues.Any(i => i.Handle == "D12" && i.Code == "zero_or_degenerate" && i.Severity == "error"),
        "DimensionTruthCore bắt zero_or_degenerate (Measurement=0)");
    Check(dimReport.Issues.Any(i => i.Handle == "D13" && i.Code == "geometry_measurement_drift" && i.Severity == "error"),
        "DimensionTruthCore bắt geometry_measurement_drift (10.50 vs 10.00)");
    Check(McpDimensionTruthCore.HasDuplicatePrefix("RR50") && McpDimensionTruthCore.HasDuplicatePrefix("±±0.5") &&
          !McpDimensionTruthCore.HasDuplicatePrefix("%%c<>") && !McpDimensionTruthCore.HasDuplicatePrefix("R50"),
        "DimensionTruthCore.HasDuplicatePrefix khớp đúng RR/±± và không báo giả %%c<>/R50");

    var truncDimReport = McpDimensionTruthCore.Evaluate(dimCases, tolerance: 0.01, maxIssues: 3);
    Check(truncDimReport.Truncated && truncDimReport.Issues.Count == 3 && truncDimReport.IssueCount > 3,
        "DimensionTruthCore tôn trọng maxIssues và bật cờ Truncated");

    // =========================================================================
    // 8. McpBridgePolicy (Gói 3: /export-pdf & /civil COGO CSV)
    // =========================================================================
    Console.WriteLine("\n--- [8] McpBridgePolicy (Gói 3) ---");
    var pdfRisk = McpBridgePolicy.ClassifyRequest("/export-pdf", null);
    Check(pdfRisk == McpOperationRisk.SafeWrite, "Classify /export-pdf -> SafeWrite");
    Check(!McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, pdfRisk, "/export-pdf").Allowed,
        "ReadOnly chặn 403 /export-pdf");
    Check(McpBridgePolicy.EvaluateAccess(McpAccessMode.SafeWrite, pdfRisk, "/export-pdf").Allowed,
        "SafeWrite cho phép /export-pdf");

    var expCsvRisk = McpBridgePolicy.ClassifyRequest("/civil", "export_cogo_csv");
    Check(expCsvRisk == McpOperationRisk.SafeWrite, "Classify /civil export_cogo_csv -> SafeWrite");
    Check(!McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, expCsvRisk, "/civil:export_cogo_csv").Allowed,
        "ReadOnly chặn 403 /civil:export_cogo_csv");
    Check(McpBridgePolicy.EvaluateAccess(McpAccessMode.SafeWrite, expCsvRisk, "/civil:export_cogo_csv").Allowed,
        "SafeWrite cho phép /civil:export_cogo_csv");

    var applyDryRisk = McpBridgePolicy.ClassifyRequest("/civil", "apply_cogo_csv", dryRun: true);
    var applyWriteRisk = McpBridgePolicy.ClassifyRequest("/civil", "apply_cogo_csv", dryRun: false);
    Check(applyDryRisk == McpOperationRisk.Read, "Classify /civil apply_cogo_csv (dryRun=true) -> Read");
    Check(applyWriteRisk == McpOperationRisk.SafeWrite, "Classify /civil apply_cogo_csv (dryRun=false) -> SafeWrite");
    Check(McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, applyDryRisk, "/civil:apply_cogo_csv").Allowed,
        "ReadOnly cho phép /civil:apply_cogo_csv khi dryRun=true");
    Check(!McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, applyWriteRisk, "/civil:apply_cogo_csv").Allowed,
        "ReadOnly chặn 403 /civil:apply_cogo_csv khi dryRun=false");

    Check(McpBridgePolicy.ClassifyRequest("/manage", "civil:apply_cogo_csv", dryRun: true) == McpOperationRisk.Read,
        "Classify /manage civil:apply_cogo_csv (dryRun=true) -> Read");
    Check(McpBridgePolicy.ClassifyRequest("/manage", "civil:apply_cogo_csv", dryRun: false) == McpOperationRisk.SafeWrite,
        "Classify /manage civil:apply_cogo_csv (dryRun=false) -> SafeWrite");
    Check(McpBridgePolicy.ClassifyRequest("/manage", "civil:export_cogo_csv") == McpOperationRisk.SafeWrite,
        "Classify /manage civil:export_cogo_csv -> SafeWrite");

    // =========================================================================
    // 9. McpCogoCsvCore (Gói 3: RFC 4180, Decimal Comma, Validation, Hash & DiffPlan)
    // =========================================================================
    Console.WriteLine("\n--- [9] McpCogoCsvCore (Gói 3) ---");
    var cogoRows = new List<McpCogoPointRow>
    {
        new(102, 512345.678901, 2345678.123456, 15.25, "Coc \"A\", Km0+100", "P_102", "2A1"),
        new(101, 512300.0, 2345600.5, -3.125, "Tim tuyen, mep trai", "P_101", "2A0"),
        new(103, 512400.125, 2345700.75, 0.0, "=CMD|calc", "P_103", "2A2")
    };
    string snapHash = McpCogoCsvCore.ComputeSnapshotHash(cogoRows, "Meters", "doc-uuid-001");
    string snapHashReordered = McpCogoCsvCore.ComputeSnapshotHash(new[] { cogoRows[2], cogoRows[0], cogoRows[1] }, "Meters", "doc-uuid-001");
    Check(snapHash.Length == 64 && snapHash == snapHashReordered,
        "ComputeSnapshotHash deterministic 64-hex không phụ thuộc thứ tự dòng");
    Check(snapHash != McpCogoCsvCore.ComputeSnapshotHash(
            new[] { cogoRows[0] with { Elevation = 15.26 }, cogoRows[1], cogoRows[2] }, "Meters", "doc-uuid-001"),
        "ComputeSnapshotHash thay đổi khi đổi tọa độ/cao độ");
    Check(snapHash != McpCogoCsvCore.ComputeSnapshotHash(cogoRows, "Feet", "doc-uuid-001"),
        "ComputeSnapshotHash thay đổi khi đổi đơn vị (units)");
    Check(snapHash != McpCogoCsvCore.ComputeSnapshotHash(cogoRows, "Meters", "doc-uuid-002"),
        "ComputeSnapshotHash thay đổi khi đổi document_id");

    // FormatCsv + ParseCsv round-trip chuẩn RFC 4180 kèm UTF-8 BOM & metadata
    var expMeta = new McpCogoCsvMetadata("Meters", "doc-uuid-001", snapHash, "KhaoSat_G1", "2026-11-27T15:00:00Z");
    string formattedCsv = McpCogoCsvCore.FormatCsv(cogoRows, expMeta);
    Check(formattedCsv.StartsWith("# units=Meters;doc_id=doc-uuid-001;source_hash=" + snapHash + ";group=KhaoSat_G1;exported_utc=2026-11-27T15:00:00Z"),
        "FormatCsv xuất đúng dòng metadata comment đầu file");
    Check(formattedCsv.Contains("\"Coc \"\"A\"\", Km0+100\""),
        "FormatCsv escape dấu phẩy & dấu nháy kép chuẩn RFC 4180");
    Check(formattedCsv.Contains("'=CMD|calc"),
        "FormatCsv neutralize formula bằng dấu nháy đơn qua McpFilePolicy.EscapeCsvCell");

    string bomCsv = "\uFEFF" + formattedCsv;
    var parsedRt = McpCogoCsvCore.ParseCsv(bomCsv);
    Check(parsedRt.Ok && parsedRt.Rows.Count == 3, "ParseCsv đọc round-trip thành công kèm UTF-8 BOM");
    Check(parsedRt.Metadata.Units == "Meters" && parsedRt.Metadata.DocumentId == "doc-uuid-001" &&
          parsedRt.Metadata.SourceHash == snapHash && parsedRt.Metadata.GroupName == "KhaoSat_G1" &&
          parsedRt.Metadata.ExportedUtc == "2026-11-27T15:00:00Z",
        "ParseCsv khôi phục chính xác đầy đủ metadata comment");
    Check(parsedRt.Rows[0].PointNumber == 101 && parsedRt.Rows[1].PointNumber == 102 && parsedRt.Rows[2].PointNumber == 103,
        "FormatCsv + ParseCsv sắp tăng theo PointNumber chính xác");
    Check(Math.Abs(parsedRt.Rows[1].Easting - 512345.678901) < 1e-6 &&
          Math.Abs(parsedRt.Rows[1].Northing - 2345678.123456) < 1e-6 &&
          Math.Abs(parsedRt.Rows[1].Elevation - 15.25) < 1e-6 &&
          parsedRt.Rows[1].RawDescription == "Coc \"A\", Km0+100" &&
          parsedRt.Rows[1].PointName == "P_102" && parsedRt.Rows[1].Handle == "2A1",
        "ParseCsv bảo toàn nguyên vẹn tọa độ, dấu phẩy, dấu nháy kép và Handle sau round-trip");
    Check(parsedRt.Rows[2].RawDescription == "'=CMD|calc",
        "ParseCsv chấp nhận ô đã được neutralize bằng dấu nháy đơn dẫn đầu");

    // ParseCsv với decimalComma=true: delimiter ';' và số thập phân dấu phẩy + dấu chấm hàng nghìn
    string semiVnCsv = "# units=Meters;doc_id=doc-vn\r\n" +
                       "PointNumber;Easting;Northing;Elevation;RawDescription;PointName\r\n" +
                       "1;1.234,56;2.345.678,9;-12,5;\"Coc; 1,5m\";VN1\r\n" +
                       "2;0,5;-0,25;100;\"Mo ta \"\"VN\"\"\";VN2\r\n";
    var parsedSemi = McpCogoCsvCore.ParseCsv(semiVnCsv, decimalComma: true);
    Check(parsedSemi.Ok && parsedSemi.Rows.Count == 2 &&
          Math.Abs(parsedSemi.Rows[0].Easting - 1234.56) < 1e-6 &&
          Math.Abs(parsedSemi.Rows[0].Northing - 2345678.9) < 1e-6 &&
          Math.Abs(parsedSemi.Rows[0].Elevation - (-12.5)) < 1e-6 &&
          parsedSemi.Rows[0].RawDescription == "Coc; 1,5m" &&
          parsedSemi.Rows[1].RawDescription == "Mo ta \"VN\"",
        "ParseCsv(decimalComma=true) phân tích đúng delimiter ';' và số 1.234,56 / -12,5");

    string commaQuotedVnCsv = "PointNumber,Easting,Northing,Elevation,RawDescription\n" +
                              "5,\"1.234,56\",\"-12,5\",\"0,75\",OK\n";
    var parsedCommaVn = McpCogoCsvCore.ParseCsv(commaQuotedVnCsv, decimalComma: true);
    Check(parsedCommaVn.Ok && parsedCommaVn.Rows.Count == 1 &&
          Math.Abs(parsedCommaVn.Rows[0].Easting - 1234.56) < 1e-6 &&
          Math.Abs(parsedCommaVn.Rows[0].Northing - (-12.5)) < 1e-6 &&
          Math.Abs(parsedCommaVn.Rows[0].Elevation - 0.75) < 1e-6,
        "ParseCsv(decimalComma=true) hỗ trợ delimiter ',' khi số thập phân nằm trong ngoặc kép");

    var badDotInVn = McpCogoCsvCore.ParseCsv("PointNumber;Easting;Northing;Elevation\n1;12.34;10;5\n", decimalComma: true);
    Check(!badDotInVn.Ok && badDotInVn.ErrorCode == "invalid_coordinate",
        "ParseCsv(decimalComma=true) chặn số dùng dấu chấm thập phân '12.34' tránh hiểu nhầm thành 1234");
    var badMixedVn = McpCogoCsvCore.ParseCsv("PointNumber;Easting;Northing;Elevation\n1;1,234.56;10;5\n", decimalComma: true);
    Check(!badMixedVn.Ok && badMixedVn.ErrorCode == "invalid_coordinate",
        "ParseCsv(decimalComma=true) chặn định dạng trộn '1,234.56'");

    // Chặn NaN/Infinity, PointNumber == 0, trùng PointNumber, thiếu cột bắt buộc, formula injection
    var pNan = McpCogoCsvCore.ParseCsv("PointNumber,Easting,Northing,Elevation\n1,NaN,200,10\n");
    Check(!pNan.Ok && pNan.ErrorCode == "invalid_coordinate", "ParseCsv chặn tọa độ NaN");
    var pInf = McpCogoCsvCore.ParseCsv("PointNumber,Easting,Northing,Elevation\n1,100,Infinity,10\n");
    Check(!pInf.Ok && pInf.ErrorCode == "invalid_coordinate", "ParseCsv chặn tọa độ Infinity");
    var pNegInf = McpCogoCsvCore.ParseCsv("PointNumber,Easting,Northing,Elevation\n1,100,200,-Infinity\n");
    Check(!pNegInf.Ok && pNegInf.ErrorCode == "invalid_coordinate", "ParseCsv chặn tọa độ -Infinity");
    var pZero = McpCogoCsvCore.ParseCsv("PointNumber,Easting,Northing,Elevation\n0,100,200,10\n");
    Check(!pZero.Ok && pZero.ErrorCode == "invalid_point_number", "ParseCsv chặn PointNumber == 0");
    var pDup = McpCogoCsvCore.ParseCsv("PointNumber,Easting,Northing,Elevation\n7,100,200,10\n7,101,201,11\n");
    Check(!pDup.Ok && pDup.ErrorCode == "duplicate_point_number", "ParseCsv chặn trùng PointNumber");
    var pMissingCol = McpCogoCsvCore.ParseCsv("PointNumber,Easting,Northing,RawDescription\n1,100,200,DESC\n");
    Check(!pMissingCol.Ok && pMissingCol.ErrorCode == "missing_required_columns", "ParseCsv chặn thiếu cột bắt buộc (Elevation)");
    var pColMismatch = McpCogoCsvCore.ParseCsv("PointNumber,Easting,Northing,Elevation\n1,100,200\n");
    Check(!pColMismatch.Ok && pColMismatch.ErrorCode == "column_count_mismatch", "ParseCsv chặn dòng sai số lượng cột");

    foreach (string evilFormula in new[] { "=CMD|' /C calc'!A0", "+SUM(A1:A2)", "@A1", "\t=1+1" })
    {
        string evilCsv = $"PointNumber,Easting,Northing,Elevation,RawDescription\n1,100,200,10,\"{evilFormula}\"\n";
        var pEvil = McpCogoCsvCore.ParseCsv(evilCsv, rejectFormulaInjection: true);
        Check(!pEvil.Ok && pEvil.ErrorCode == "formula_injection",
            $"ParseCsv chặn formula injection trong RawDescription ('{evilFormula.Replace("\t", "\\t")}')");
    }
    var pEvilName = McpCogoCsvCore.ParseCsv("PointNumber,Easting,Northing,Elevation,RawDescription,PointName\n1,100,200,10,OK,=HYPERLINK(1)\n");
    Check(!pEvilName.Ok && pEvilName.ErrorCode == "formula_injection",
        "ParseCsv chặn formula injection trong PointName");

    // BuildDiffPlan: update / create / unchanged, units_mismatch, stale_source_hash, create_not_allowed, PlanFingerprint
    var currentPts = new List<McpCogoPointRow>
    {
        new(1, 100.0, 200.0, 10.0, "Goc1", "PT1", "H1"),
        new(2, 110.0, 210.0, 11.0, "Goc2", "PT2", "H2")
    };
    string curHash = McpCogoCsvCore.ComputeSnapshotHash(currentPts, "Meters", "doc-diff-1");
    var incomingPts = new List<McpCogoPointRow>
    {
        new(3, 120.0, 220.0, 12.0, "Moi3", "PT3", ""),          // create
        new(1, 100.00005, 200.0, 10.0, "Goc1", "PT1", ""),      // unchanged (trong tolerance 1e-4)
        new(2, 110.5, 210.0, 11.25, "Goc2_Moi", "PT2", "")      // update (easting, elevation, raw_description)
    };

    var planOk = McpCogoCsvCore.BuildDiffPlan(currentPts, incomingPts, "Meters", "doc-diff-1",
        expectedUnits: "meters", expectedSourceHash: curHash, allowCreate: true);
    Check(planOk.Ok && planOk.UpdateCount == 1 && planOk.CreateCount == 1 && planOk.UnchangedCount == 1 && planOk.Items.Count == 3,
        "BuildDiffPlan phân loại đúng 1 update, 1 create, 1 unchanged");
    var updItem = planOk.Items.FirstOrDefault(i => i.PointNumber == 2);
    var creItem = planOk.Items.FirstOrDefault(i => i.PointNumber == 3);
    var uncItem = planOk.Items.FirstOrDefault(i => i.PointNumber == 1);
    Check(updItem != null && updItem.Action == "update" && updItem.Handle == "H2" &&
          updItem.ChangedFields.Contains("easting") && updItem.ChangedFields.Contains("elevation") &&
          updItem.ChangedFields.Contains("raw_description") && !updItem.ChangedFields.Contains("northing"),
        "BuildDiffPlan ghi nhận chính xác Handle và danh sách ChangedFields cho dòng update");
    Check(creItem != null && creItem.Action == "create" && uncItem != null && uncItem.Action == "unchanged",
        "BuildDiffPlan phân loại chính xác create và unchanged trong ngưỡng coordTolerance");

    // PlanFingerprint ổn định không phụ thuộc thứ tự dòng incoming, thay đổi khi sửa giá trị
    var planReordered = McpCogoCsvCore.BuildDiffPlan(currentPts, new[] { incomingPts[2], incomingPts[1], incomingPts[0] },
        "Meters", "doc-diff-1", expectedUnits: "Meters", expectedSourceHash: curHash, allowCreate: true);
    Check(planOk.PlanFingerprint.Length == 64 && planOk.PlanFingerprint == planReordered.PlanFingerprint,
        "BuildDiffPlan tạo PlanFingerprint 64-hex ổn định bất kể thứ tự dòng incoming");
    var planChanged = McpCogoCsvCore.BuildDiffPlan(currentPts,
        new[] { incomingPts[0] with { Elevation = 99.0 }, incomingPts[1], incomingPts[2] },
        "Meters", "doc-diff-1", expectedUnits: "Meters", expectedSourceHash: curHash, allowCreate: true);
    Check(planChanged.Ok && planChanged.PlanFingerprint != planOk.PlanFingerprint,
        "BuildDiffPlan đổi PlanFingerprint khi nội dung kế hoạch thay đổi");

    var planUnitsMismatch = McpCogoCsvCore.BuildDiffPlan(currentPts, incomingPts, "Meters", "doc-diff-1",
        expectedUnits: "Feet", expectedSourceHash: curHash, allowCreate: true);
    Check(!planUnitsMismatch.Ok && planUnitsMismatch.ErrorCode == "units_mismatch",
        "BuildDiffPlan từ chối khi lệch đơn vị (units_mismatch)");

    var planStaleHash = McpCogoCsvCore.BuildDiffPlan(currentPts, incomingPts, "Meters", "doc-diff-1",
        expectedUnits: "Meters", expectedSourceHash: "0000000000000000000000000000000000000000000000000000000000000000", allowCreate: true);
    Check(!planStaleHash.Ok && planStaleHash.ErrorCode == "stale_source_hash",
        "BuildDiffPlan từ chối khi source_hash cũ/lệch (stale_source_hash)");

    var planNoCreate = McpCogoCsvCore.BuildDiffPlan(currentPts, incomingPts, "Meters", "doc-diff-1",
        expectedUnits: "Meters", expectedSourceHash: curHash, allowCreate: false);
    Check(!planNoCreate.Ok && planNoCreate.ErrorCode == "create_not_allowed" && planNoCreate.CreateCount == 1,
        "BuildDiffPlan từ chối khi có điểm mới mà allowCreate=false (create_not_allowed)");

    // =========================================================================
    // 10. McpBridgePolicy (Gói 4: 7 Civil 3D Native actions)
    // =========================================================================
    Console.WriteLine("\n--- [10] McpBridgePolicy (Gói 4) ---");
    var catRisk = McpBridgePolicy.ClassifyRequest("/civil", "list_subassembly_catalog");
    Check(catRisk == McpOperationRisk.Read &&
          McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, catRisk, "/civil:list_subassembly_catalog").Allowed,
        "Classify /civil list_subassembly_catalog -> Read (ReadOnly cho phép)");

    var styleReadRisk = McpBridgePolicy.ClassifyRequest("/civil", "style_impact", hasWriteSideEffect: false, dryRun: false);
    var styleDryCloneRisk = McpBridgePolicy.ClassifyRequest("/civil", "style_impact", hasWriteSideEffect: true, dryRun: true);
    var styleCloneRisk = McpBridgePolicy.ClassifyRequest("/civil", "style_impact", hasWriteSideEffect: true, dryRun: false);
    Check(styleReadRisk == McpOperationRisk.Read &&
          McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, styleReadRisk, "/civil:style_impact").Allowed,
        "Classify /civil style_impact (không clone) -> Read");
    Check(styleDryCloneRisk == McpOperationRisk.Read &&
          McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, styleDryCloneRisk, "/civil:style_impact").Allowed,
        "Classify /civil style_impact (có clone nhưng dryRun=true) -> Read");
    Check(styleCloneRisk == McpOperationRisk.SafeWrite &&
          !McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, styleCloneRisk, "/civil:style_impact").Allowed &&
          McpBridgePolicy.EvaluateAccess(McpAccessMode.SafeWrite, styleCloneRisk, "/civil:style_impact").Allowed,
        "Classify /civil style_impact (hasWriteSideEffect=true, dryRun=false) -> SafeWrite");

    foreach (string corrAct in new[] { "corridor_split_region", "corridor_merge_regions" })
    {
        var corrDry = McpBridgePolicy.ClassifyRequest("/civil", corrAct, dryRun: true);
        var corrWrite = McpBridgePolicy.ClassifyRequest("/civil", corrAct, dryRun: false);
        Check(corrDry == McpOperationRisk.Read &&
              McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, corrDry, $"/civil:{corrAct}").Allowed,
            $"Classify /civil {corrAct} (dryRun=true) -> Read (ReadOnly cho phép)");
        Check(corrWrite == McpOperationRisk.SafeWrite &&
              !McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, corrWrite, $"/civil:{corrAct}").Allowed &&
              McpBridgePolicy.EvaluateAccess(McpAccessMode.SafeWrite, corrWrite, $"/civil:{corrAct}").Allowed,
            $"Classify /civil {corrAct} (dryRun=false) -> SafeWrite (ReadOnly chặn 403, SafeWrite cho phép)");
        Check(McpBridgePolicy.ClassifyRequest("/manage", $"civil:{corrAct}", dryRun: true) == McpOperationRisk.Read &&
              McpBridgePolicy.ClassifyRequest("/manage", $"civil:{corrAct}", dryRun: false) == McpOperationRisk.SafeWrite,
            $"Classify /manage civil:{corrAct} khớp quy tắc dryRun");
    }

    foreach (string createAct in new[] { "create_alignment", "create_profile", "add_pipe" })
    {
        var cRisk = McpBridgePolicy.ClassifyRequest("/civil", createAct);
        Check(cRisk == McpOperationRisk.SafeWrite &&
              !McpBridgePolicy.EvaluateAccess(McpAccessMode.ReadOnly, cRisk, $"/civil:{createAct}").Allowed &&
              McpBridgePolicy.EvaluateAccess(McpAccessMode.SafeWrite, cRisk, $"/civil:{createAct}").Allowed,
            $"Classify /civil {createAct} -> SafeWrite (ReadOnly chặn 403, SafeWrite cho phép)");
    }

    // =========================================================================
    // 11. McpCivilEngineeringCore (Gói 4)
    // =========================================================================
    Console.WriteLine("\n--- [11] McpCivilEngineeringCore (Gói 4) ---");

    // 11.1 ValidateAlignmentPoints
    var alignOk2 = McpCivilEngineeringCore.ValidateAlignmentPoints(new[] { new McpPoint2D(0, 0), new McpPoint2D(3, 4) });
    Check(alignOk2.Ok && alignOk2.SegmentCount == 1 && Math.Abs(alignOk2.TotalLength - 5.0) < 1e-9,
        "ValidateAlignmentPoints 2 điểm hợp lệ tính đúng TotalLength=5 & SegmentCount=1");
    var alignOk3 = McpCivilEngineeringCore.ValidateAlignmentPoints(new[] { new McpPoint2D(0, 0), new McpPoint2D(10, 0), new McpPoint2D(10, 20) });
    Check(alignOk3.Ok && alignOk3.SegmentCount == 2 && Math.Abs(alignOk3.TotalLength - 30.0) < 1e-9,
        "ValidateAlignmentPoints 3 điểm hợp lệ tính đúng TotalLength=30 & SegmentCount=2");
    Check(!McpCivilEngineeringCore.ValidateAlignmentPoints(null).Ok &&
          !McpCivilEngineeringCore.ValidateAlignmentPoints(Array.Empty<McpPoint2D>()).Ok &&
          McpCivilEngineeringCore.ValidateAlignmentPoints(new[] { new McpPoint2D(1, 2) }) is { Ok: false, ErrorCode: "insufficient_points" },
        "ValidateAlignmentPoints từ chối null/rỗng/<2 điểm (insufficient_points)");
    Check(McpCivilEngineeringCore.ValidateAlignmentPoints(new[] { new McpPoint2D(10, 20), new McpPoint2D(10, 20) }) is { Ok: false, ErrorCode: "segment_too_short" },
        "ValidateAlignmentPoints từ chối 2 điểm liên tiếp trùng nhau (segment_too_short)");
    Check(McpCivilEngineeringCore.ValidateAlignmentPoints(new[] { new McpPoint2D(0, 0), new McpPoint2D(double.NaN, 5) }) is { Ok: false, ErrorCode: "non_finite_coordinate" },
        "ValidateAlignmentPoints từ chối tọa độ NaN");
    Check(McpCivilEngineeringCore.ValidateAlignmentPoints(new[] { new McpPoint2D(0, 0), new McpPoint2D(5, double.PositiveInfinity) }) is { Ok: false, ErrorCode: "non_finite_coordinate" },
        "ValidateAlignmentPoints từ chối tọa độ Infinity");

    // 11.2 ValidateProfilePvis
    var profOk = McpCivilEngineeringCore.ValidateProfilePvis(
        new[]
        {
            new McpProfilePviInput(0.0, 10.0, 0.0),
            new McpProfilePviInput(100.0, 12.5, 60.0),
            new McpProfilePviInput(200.0, 11.0, 40.0),
            new McpProfilePviInput(300.0, 9.5, 0.0)
        },
        alignmentStart: 0.0,
        alignmentEnd: 300.0);
    Check(profOk.Ok && profOk.PviCount == 4 && profOk.CurveCount == 2,
        "ValidateProfilePvis chấp nhận dãy PVI hợp lệ có 2 đường cong đứng parabol đối xứng");

    var profExactTouch = McpCivilEngineeringCore.ValidateProfilePvis(
        new[]
        {
            new McpProfilePviInput(0.0, 10.0, 0.0),
            new McpProfilePviInput(50.0, 12.0, 100.0),
            new McpProfilePviInput(150.0, 10.0, 100.0),
            new McpProfilePviInput(200.0, 11.0, 0.0)
        });
    Check(profExactTouch.Ok && profExactTouch.CurveCount == 2,
        "ValidateProfilePvis chấp nhận 2 đường cong đứng tiếp giáp vừa khít không chồng lấn");

    Check(McpCivilEngineeringCore.ValidateProfilePvis(new[] { new McpProfilePviInput(0, 10) }) is { Ok: false, ErrorCode: "insufficient_pvis" },
        "ValidateProfilePvis từ chối < 2 PVI");
    Check(McpCivilEngineeringCore.ValidateProfilePvis(new[] { new McpProfilePviInput(0, 10), new McpProfilePviInput(50, 11), new McpProfilePviInput(50, 12) }) is { Ok: false, ErrorCode: "non_increasing_station" },
        "ValidateProfilePvis từ chối Station bằng nhau (không tăng nghiêm ngặt)");
    Check(McpCivilEngineeringCore.ValidateProfilePvis(new[] { new McpProfilePviInput(0, 10), new McpProfilePviInput(80, 11), new McpProfilePviInput(60, 12) }) is { Ok: false, ErrorCode: "non_increasing_station" },
        "ValidateProfilePvis từ chối Station giảm dần");
    Check(McpCivilEngineeringCore.ValidateProfilePvis(new[] { new McpProfilePviInput(0, 10, 20), new McpProfilePviInput(100, 12, 0) }) is { Ok: false, ErrorCode: "endpoint_curve_not_allowed" },
        "ValidateProfilePvis từ chối PVI đầu có CurveLength > 0");
    Check(McpCivilEngineeringCore.ValidateProfilePvis(new[] { new McpProfilePviInput(0, 10, 0), new McpProfilePviInput(100, 12, 20) }) is { Ok: false, ErrorCode: "endpoint_curve_not_allowed" },
        "ValidateProfilePvis từ chối PVI cuối có CurveLength > 0");
    Check(McpCivilEngineeringCore.ValidateProfilePvis(new[] { new McpProfilePviInput(0, 10, 0), new McpProfilePviInput(50, 12, -10), new McpProfilePviInput(100, 11, 0) }) is { Ok: false, ErrorCode: "negative_curve_length" },
        "ValidateProfilePvis từ chối CurveLength âm");
    Check(McpCivilEngineeringCore.ValidateProfilePvis(
            new[]
            {
                new McpProfilePviInput(0, 10, 0),
                new McpProfilePviInput(50, 12, 80),
                new McpProfilePviInput(100, 11, 40),
                new McpProfilePviInput(200, 9, 0)
            }) is { Ok: false, ErrorCode: "overlapping_vertical_curves" },
        "ValidateProfilePvis từ chối 2 đường cong đứng chồng lấn nhau (50+40=90 > 100-20=80)");
    Check(McpCivilEngineeringCore.ValidateProfilePvis(
            new[] { new McpProfilePviInput(-5.0, 10), new McpProfilePviInput(100.0, 12) },
            alignmentStart: 0.0, alignmentEnd: 200.0) is { Ok: false, ErrorCode: "pvi_out_of_alignment_range" },
        "ValidateProfilePvis từ chối PVI đầu nằm trước alignmentStart");
    Check(McpCivilEngineeringCore.ValidateProfilePvis(
            new[] { new McpProfilePviInput(0.0, 10), new McpProfilePviInput(205.0, 12) },
            alignmentStart: 0.0, alignmentEnd: 200.0) is { Ok: false, ErrorCode: "pvi_out_of_alignment_range" },
        "ValidateProfilePvis từ chối PVI cuối vượt quá alignmentEnd");
    Check(McpCivilEngineeringCore.ValidateProfilePvis(
            new[] { new McpProfilePviInput(0.0, double.NaN), new McpProfilePviInput(100.0, 12) }) is { Ok: false, ErrorCode: "non_finite_pvi_value" },
        "ValidateProfilePvis từ chối Elevation NaN");

    // 11.3 ValidateCorridorSplitStation
    var regA = new McpCorridorRegionInfo("RG_1", 0.0, 100.0, "Asm_Road", "fp-targets-1");
    var splitOk = McpCivilEngineeringCore.ValidateCorridorSplitStation(regA, 45.5);
    Check(splitOk.Ok && splitOk.First == regA && splitOk.Second == null,
        "ValidateCorridorSplitStation chấp nhận splitStation hợp lệ trong (Start, End)");
    Check(McpCivilEngineeringCore.ValidateCorridorSplitStation(regA, 0.0) is { Ok: false, ErrorCode: "split_station_out_of_range" },
        "ValidateCorridorSplitStation từ chối splitStation tại biên Start");
    Check(McpCivilEngineeringCore.ValidateCorridorSplitStation(regA, 100.0) is { Ok: false, ErrorCode: "split_station_out_of_range" },
        "ValidateCorridorSplitStation từ chối splitStation tại biên End");
    Check(McpCivilEngineeringCore.ValidateCorridorSplitStation(regA, -10.0) is { Ok: false, ErrorCode: "split_station_out_of_range" } &&
          McpCivilEngineeringCore.ValidateCorridorSplitStation(regA, 150.0) is { Ok: false, ErrorCode: "split_station_out_of_range" },
        "ValidateCorridorSplitStation từ chối splitStation nằm ngoài vùng");
    Check(McpCivilEngineeringCore.ValidateCorridorSplitStation(regA, 0.0005, minSpan: 1e-3) is { Ok: false, ErrorCode: "split_station_out_of_range" } &&
          McpCivilEngineeringCore.ValidateCorridorSplitStation(regA, 99.9995, minSpan: 1e-3) is { Ok: false, ErrorCode: "split_station_out_of_range" },
        "ValidateCorridorSplitStation từ chối splitStation quá sát biên (trong minSpan)");
    Check(McpCivilEngineeringCore.ValidateCorridorSplitStation(regA, double.NaN) is { Ok: false, ErrorCode: "invalid_split_station" },
        "ValidateCorridorSplitStation từ chối splitStation NaN");
    var regOverride = regA with { HasUnsupportedOverride = true, UnsupportedReason = "Có OffsetBaseline" };
    Check(McpCivilEngineeringCore.ValidateCorridorSplitStation(regOverride, 50.0) is { Ok: false, ErrorCode: "unsupported_region_override" },
        "ValidateCorridorSplitStation từ chối vùng có HasUnsupportedOverride=true");

    // 11.4 ValidateCorridorMergeRegions
    var regB = new McpCorridorRegionInfo("RG_2", 100.0, 250.0, "asm_road", "fp-targets-1");
    var mergeOk = McpCivilEngineeringCore.ValidateCorridorMergeRegions(regA, regB);
    Check(mergeOk.Ok && mergeOk.First == regA && mergeOk.Second == regB,
        "ValidateCorridorMergeRegions chấp nhận 2 vùng kề nhau cùng Assembly (không phân biệt hoa/thường) & cùng Targets");
    var mergeReversed = McpCivilEngineeringCore.ValidateCorridorMergeRegions(regB, regA);
    Check(mergeReversed.Ok && mergeReversed.First == regA && mergeReversed.Second == regB,
        "ValidateCorridorMergeRegions tự sắp lại First/Second khi truyền thứ tự ngược");
    var regFar = new McpCorridorRegionInfo("RG_3", 105.0, 200.0, "Asm_Road", "fp-targets-1");
    Check(McpCivilEngineeringCore.ValidateCorridorMergeRegions(regA, regFar) is { Ok: false, ErrorCode: "regions_not_adjacent" },
        "ValidateCorridorMergeRegions từ chối 2 vùng không kề nhau (regions_not_adjacent)");
    var regDiffAsm = new McpCorridorRegionInfo("RG_2", 100.0, 200.0, "Asm_Bridge", "fp-targets-1");
    Check(McpCivilEngineeringCore.ValidateCorridorMergeRegions(regA, regDiffAsm) is { Ok: false, ErrorCode: "assembly_mismatch" },
        "ValidateCorridorMergeRegions từ chối khác Assembly (assembly_mismatch)");
    var regDiffTarget = new McpCorridorRegionInfo("RG_2", 100.0, 200.0, "Asm_Road", "fp-targets-other");
    Check(McpCivilEngineeringCore.ValidateCorridorMergeRegions(regA, regDiffTarget) is { Ok: false, ErrorCode: "incompatible_targets" },
        "ValidateCorridorMergeRegions từ chối khác Targets (incompatible_targets)");
    Check(McpCivilEngineeringCore.ValidateCorridorMergeRegions(regOverride, regB) is { Ok: false, ErrorCode: "unsupported_region_override" } &&
          McpCivilEngineeringCore.ValidateCorridorMergeRegions(regA, regB with { HasUnsupportedOverride = true }) is { Ok: false, ErrorCode: "unsupported_region_override" },
        "ValidateCorridorMergeRegions từ chối khi 1 trong 2 vùng có HasUnsupportedOverride=true");

    // 11.5 ComputePipeCentrelineFromInvert
    var pipeOk = McpCivilEngineeringCore.ComputePipeCentrelineFromInvert(0.0, 0.0, 10.0, 30.0, 40.0, 9.5, innerDiameter: 0.8);
    Check(pipeOk.Ok &&
          Math.Abs(pipeOk.StartCenterZ - 10.4) < 1e-9 &&
          Math.Abs(pipeOk.EndCenterZ - 9.9) < 1e-9 &&
          Math.Abs(pipeOk.Length2D - 50.0) < 1e-9 &&
          Math.Abs(pipeOk.SlopePercent - (-1.0)) < 1e-9 &&
          Math.Abs(pipeOk.Length3D - Math.Sqrt(50.0 * 50.0 + 0.25)) < 1e-9,
        "ComputePipeCentrelineFromInvert tính chính xác StartCenterZ=startInvert+D/2, EndCenterZ=endInvert+D/2, Length2D, Length3D & SlopePercent");
    Check(McpCivilEngineeringCore.ComputePipeCentrelineFromInvert(0, 0, 10, 10, 0, 9, innerDiameter: 0.0) is { Ok: false, ErrorCode: "invalid_inner_diameter" } &&
          McpCivilEngineeringCore.ComputePipeCentrelineFromInvert(0, 0, 10, 10, 0, 9, innerDiameter: -0.6) is { Ok: false, ErrorCode: "invalid_inner_diameter" },
        "ComputePipeCentrelineFromInvert từ chối innerDiameter <= 0");
    Check(McpCivilEngineeringCore.ComputePipeCentrelineFromInvert(5, 5, 10, 5, 5, 9, innerDiameter: 0.6) is { Ok: false, ErrorCode: "pipe_too_short" },
        "ComputePipeCentrelineFromInvert từ chối ống chiều dài 2D = 0");
    Check(McpCivilEngineeringCore.ComputePipeCentrelineFromInvert(0, 0, double.NaN, 10, 0, 9, innerDiameter: 0.6) is { Ok: false, ErrorCode: "non_finite_parameter" } &&
          McpCivilEngineeringCore.ComputePipeCentrelineFromInvert(0, 0, 10, 10, 0, 9, innerDiameter: double.PositiveInfinity) is { Ok: false, ErrorCode: "non_finite_parameter" },
        "ComputePipeCentrelineFromInvert từ chối tham số NaN/Infinity");

    // 11.6 EvaluateSharedStyleImpact
    var u1 = new McpStyleUsageItem("1A", "Surface", "EG");
    var u2 = new McpStyleUsageItem("1B", "Surface", "FG");
    var stSingle = McpCivilEngineeringCore.EvaluateSharedStyleImpact("surface", "Contours 1m", new[] { u1 });
    Check(stSingle.Ok && stSingle.UsageCount == 1 && !stSingle.IsShared && stSingle.CanModifyDirectly &&
          stSingle.RecommendedAction == "safe_direct_edit",
        "EvaluateSharedStyleImpact 1 user -> IsShared=false, CanModifyDirectly=true, safe_direct_edit");

    var stShared = McpCivilEngineeringCore.EvaluateSharedStyleImpact("surface", "Contours 1m", new[] { u1, u2 });
    Check(stShared.Ok && stShared.UsageCount == 2 && stShared.IsShared && !stShared.CanModifyDirectly &&
          stShared.RecommendedAction == "clone_required",
        "EvaluateSharedStyleImpact 2+ users -> IsShared=true, CanModifyDirectly=false, clone_required");

    var stClonePlan = McpCivilEngineeringCore.EvaluateSharedStyleImpact("surface", "Contours 1m", new[] { u1, u2 }, allowSharedModify: false, cloneToName: "Contours 1m - Custom");
    Check(stClonePlan.Ok && stClonePlan.IsShared && stClonePlan.RecommendedAction == "clone_planned" &&
          stClonePlan.CloneToName == "Contours 1m - Custom",
        "EvaluateSharedStyleImpact có cloneToName -> clone_planned");

    var stOverride = McpCivilEngineeringCore.EvaluateSharedStyleImpact("surface", "Contours 1m", new[] { u1, u2 }, allowSharedModify: true);
    Check(stOverride.Ok && stOverride.IsShared && stOverride.CanModifyDirectly &&
          stOverride.RecommendedAction == "allowed_override",
        "EvaluateSharedStyleImpact allowSharedModify=true -> CanModifyDirectly=true, allowed_override");

    var stSameClone = McpCivilEngineeringCore.EvaluateSharedStyleImpact("surface", "Contours 1m", new[] { u1, u2 }, cloneToName: "contours 1m");
    Check(!stSameClone.Ok && stSameClone.ErrorCode == "clone_name_same_as_source",
        "EvaluateSharedStyleImpact từ chối cloneToName trùng styleName (case-insensitive)");

    var stEmptyName = McpCivilEngineeringCore.EvaluateSharedStyleImpact("surface", "   ", new[] { u1 });
    Check(!stEmptyName.Ok && stEmptyName.ErrorCode == "invalid_style_name",
        "EvaluateSharedStyleImpact từ chối styleName rỗng");

    var contractResult = McpBridgeContractChecks.RunAll();
    passed += contractResult.Passed;
    failures.AddRange(contractResult.Failures);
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
