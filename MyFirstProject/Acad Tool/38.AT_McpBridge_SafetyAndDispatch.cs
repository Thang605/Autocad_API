// (C) Copyright 2026 by T27
// Mô-đun an toàn P0 cho MCP Bridge: định danh/revision bản vẽ, hàng đợi FIFO, CommandContext UNDO, /health & /operation
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Acad_Tool;
using MyFirstProject.Shared.Mcp;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3DCsharp
{
    internal sealed class McpHttpException : System.Exception
    {
        public int StatusCode { get; }
        public string ErrorCode { get; }
        public Dictionary<string, object?>? Extra { get; }
        public McpHttpException(int statusCode, string errorCode, string message, Dictionary<string, object?>? extra = null)
            : base(message) { StatusCode = statusCode; ErrorCode = errorCode; Extra = extra; }
    }

    internal sealed class McpDocumentState
    {
        public string DocumentId { get; } = Guid.NewGuid().ToString("N");
        private long _revision;
        private int _eventsAttached;
        private Database? _attachedDb;
        public long Revision => Interlocked.Read(ref _revision);

        public void AttachOnce(Database db)
        {
            if (Interlocked.Exchange(ref _eventsAttached, 1) != 0) return;
            _attachedDb = db;
            try { db.ObjectAppended += OnObjectEvent; db.ObjectModified += OnObjectEvent; db.ObjectErased += OnObjectErased; }
            catch { }
        }

        public void Detach()
        {
            Database? db = Interlocked.Exchange(ref _attachedDb, null);
            if (db == null) return;
            try { db.ObjectAppended -= OnObjectEvent; db.ObjectModified -= OnObjectEvent; db.ObjectErased -= OnObjectErased; }
            catch { }
        }

        private void OnObjectEvent(object sender, ObjectEventArgs e) => Interlocked.Increment(ref _revision);
        private void OnObjectErased(object sender, ObjectErasedEventArgs e) => Interlocked.Increment(ref _revision);
    }

    internal sealed record McpDocumentMeta(string DocumentId, long Revision, string Name, string FullPath, bool IsActive);

    internal static class McpDocumentTracker
    {
        private static readonly ConcurrentDictionary<IntPtr, McpDocumentState> NativeStates = new();
        private static readonly ConditionalWeakTable<Database, McpDocumentState> FallbackStates = new();
        private static int _docEventsAttached;

        private static void OnDocumentToBeDestroyed(object sender, DocumentCollectionEventArgs e)
        {
            try
            {
                IntPtr ptr = e.Document?.Database?.UnmanagedObject ?? IntPtr.Zero;
                if (ptr != IntPtr.Zero && NativeStates.TryRemove(ptr, out McpDocumentState? st)) st.Detach();
            }
            catch { }
        }

        private static void EnsureDocEventsAttached()
        {
            if (Interlocked.Exchange(ref _docEventsAttached, 1) != 0) return;
            try { Application.DocumentManager.DocumentToBeDestroyed += OnDocumentToBeDestroyed; }
            catch { Interlocked.Exchange(ref _docEventsAttached, 0); }
        }

        public static void DetachAll()
        {
            if (Interlocked.Exchange(ref _docEventsAttached, 0) != 0)
            {
                try { Application.DocumentManager.DocumentToBeDestroyed -= OnDocumentToBeDestroyed; }
                catch { }
            }
            foreach (var kvp in NativeStates)
                if (NativeStates.TryRemove(kvp.Key, out McpDocumentState? st)) st.Detach();
        }

        public static McpDocumentState GetState(Database db)
        {
            EnsureDocEventsAttached();
            IntPtr ptr = IntPtr.Zero;
            try { ptr = db.UnmanagedObject; } catch { }
            McpDocumentState state = ptr != IntPtr.Zero
                ? NativeStates.GetOrAdd(ptr, _ => new McpDocumentState())
                : FallbackStates.GetValue(db, _ => new McpDocumentState());
            state.AttachOnce(db);
            return state;
        }

        public static string GetDocumentId(Database db) => GetState(db).DocumentId;
        public static long GetRevision(Database db) => GetState(db).Revision;

        public static McpDocumentMeta GetDocumentMeta(Document doc)
        {
            Database db = doc.Database;
            McpDocumentState st = GetState(db);
            Document? active = Application.DocumentManager.MdiActiveDocument;
            bool isActive = ReferenceEquals(doc, active) ||
                (active != null && doc.UnmanagedObject != IntPtr.Zero && doc.UnmanagedObject == active.UnmanagedObject);
            return new McpDocumentMeta(st.DocumentId, st.Revision, Path.GetFileName(doc.Name),
                string.IsNullOrWhiteSpace(db.Filename) ? doc.Name : db.Filename, isActive);
        }

        public static McpDocumentMeta ValidateExpectations(Document doc, string? expectedDocId, long? expectedRevision)
        {
            McpDocumentMeta meta = GetDocumentMeta(doc);
            if (!string.IsNullOrWhiteSpace(expectedDocId) && !string.Equals(expectedDocId.Trim(), meta.DocumentId, StringComparison.OrdinalIgnoreCase))
                throw new McpHttpException(409, "document_changed",
                    $"Bản vẽ đã thay đổi (expected_document_id='{expectedDocId}', actual='{meta.DocumentId}'). Chưa có thao tác nào chạy.",
                    new() { ["document_id"] = meta.DocumentId, ["revision"] = meta.Revision, ["expected_document_id"] = expectedDocId, ["nothing_ran"] = true });
            if (expectedRevision.HasValue && expectedRevision.Value != meta.Revision)
                throw new McpHttpException(409, "stale_revision",
                    $"Bản vẽ đã bị chỉnh sửa trước đó (expected_revision={expectedRevision.Value}, actual={meta.Revision}). Hãy đọc lại trạng thái trước khi ghi.",
                    new() { ["document_id"] = meta.DocumentId, ["revision"] = meta.Revision, ["expected_revision"] = expectedRevision.Value, ["nothing_ran"] = true });
            return meta;
        }
    }

    internal sealed class McpDispatchOptions
    {
        public string Route { get; init; } = ""; public string OperationId { get; init; } = "";
        public string? TargetDocName { get; init; } public string? TargetDocId { get; init; }
        public string? ExpectedDocId { get; init; } public long? ExpectedRevision { get; init; }
        public bool UseReadLock { get; init; }
        public bool IsMutation { get; init; } public bool RequiresUndoCommandContext { get; init; }
        public bool StrictDocumentMatch { get; init; } = true; public bool TrackInJournal { get; init; }
        public TimeSpan ExecutionTimeout { get; init; } = TimeSpan.FromSeconds(45);
        public TimeSpan BusyWaitTimeout { get; init; } = TimeSpan.FromSeconds(2);
    }

    internal sealed record McpDispatchResult<T>(T Value, string DocumentId, long RevisionBefore, long RevisionAfter, bool UndoRecorded);

    public partial class AT_McpBridgeServer
    {
        public const string BridgeVersion = "4.0-p0-hardened";
        private static readonly string _assemblyVersion = ComputeAssemblyVersion();
        private static readonly string _buildId = ComputeBuildId(_assemblyVersion);
        private static readonly object _policyLock = new();
        private static readonly object _dispatchLock = new();
        private static readonly McpRequestGate _requestGate = new(capacity: 16);
        private static readonly McpOperationJournal _operationJournal = new();
        private static readonly McpConfirmationStore _confirmationStore = new();
        private static readonly SemaphoreSlim _gateSignal = new(0);
        private static readonly ConcurrentDictionary<McpQueueSlot, Func<McpQueueSlot, Task>> _pendingRunners = new();
        private static string _sessionToken = "", _startedUtc = "";
        private static bool _accessModeExplicit, _requireConfirmExplicit, _requireDestructiveConfirm;
        private static McpAccessMode _accessMode = McpAccessMode.ReadOnly;
        private static int _lastObservedCmdActive;

        public static string BuildId => _buildId;
        public static string AssemblyVersion => _assemblyVersion;
        public static string CurrentSessionToken { get { lock (_policyLock) return _sessionToken; } }
        public static McpAccessMode CurrentAccessMode { get { lock (_policyLock) return _accessModeExplicit ? _accessMode : KhoiDongMcpBridgeForm.SavedAccessMode; } }
        public static bool RequireDestructiveConfirmation { get { lock (_policyLock) return _requireConfirmExplicit ? _requireDestructiveConfirm : KhoiDongMcpBridgeForm.SavedRequireDestructiveConfirm; } }
        public static McpGateStats GetGateStats() => _requestGate.GetStats();
        public static void SetAccessMode(McpAccessMode mode) { lock (_policyLock) { _accessMode = mode; _accessModeExplicit = true; } TryWriteSessionFileSafe(); }
        public static void SetRequireDestructiveConfirmation(bool require) { lock (_policyLock) { _requireDestructiveConfirm = require; _requireConfirmExplicit = true; } TryWriteSessionFileSafe(); }
        public static string RegenerateSessionToken() { string next = McpBridgePolicy.GenerateSessionToken(); lock (_policyLock) _sessionToken = next; TryWriteSessionFileSafe(); return next; }

        private static string ComputeAssemblyVersion() { try { return typeof(AT_McpBridgeServer).Assembly.GetName().Version?.ToString() ?? "1.0.0.0"; } catch { return "1.0.0.0"; } }

        private static string ComputeBuildId(string ver)
        {
            try
            {
                Assembly asm = typeof(AT_McpBridgeServer).Assembly;
                string mvid = asm.ManifestModule.ModuleVersionId.ToString("N")[..12];
                string ts = (!string.IsNullOrWhiteSpace(asm.Location) && File.Exists(asm.Location)) ? File.GetLastWriteTimeUtc(asm.Location).ToString("yyyyMMddHHmmss") : "0";
                return $"{ver}-{mvid}-{ts}";
            }
            catch { return $"{ver}-{Guid.NewGuid():N}"; }
        }

        // Chụp thông tin bất biến và phát hành trong cùng khóa với đổi token/dừng listener.
        private static McpSessionMetadata SessionSnapshot() => new()
        {
            Port = _activePort, Pid = Environment.ProcessId, Token = _sessionToken, BuildId = _buildId,
            AssemblyVersion = _assemblyVersion, StartedUtc = _startedUtc,
            AccessMode = CurrentAccessMode.ToString(), RequireDestructiveConfirmation = RequireDestructiveConfirmation
        };

        public static bool SessionFileReady
        {
            get { lock (_policyLock) return IsRunning && McpBridgePolicy.OwnsSessionFile(SessionSnapshot()); }
        }

        private static void TryWriteSessionFileSafe()
        {
            lock (_policyLock)
            {
                if (!IsRunning || _sessionToken.Length == 0 || _startedUtc.Length == 0) return;
                try { McpBridgePolicy.WriteSessionFile(SessionSnapshot()); }
                catch (System.Exception ex)
                {
                    // Không đưa đường dẫn cá nhân, khóa hoặc JSON phiên vào log.
                    System.Diagnostics.Trace.TraceWarning($"MCP: lỗi công bố phiên ({ex.GetType().Name}).");
                }
            }
        }

        private static IReadOnlyList<string> GetAllowedFileRoots() => McpFilePolicy.ParseAllowedRoots(Environment.GetEnvironmentVariable("AUTOCAD_MCP_ALLOWED_PATHS"));
        private static string ComputePlanFingerprint(string documentId, long revision, int entityCount, string tag) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{tag}|{documentId}|{revision}|{entityCount}"))).ToLowerInvariant();

        private static async Task<object> BuildHealthResponseAsync()
        {
            McpGateStats stats = _requestGate.GetStats();
            int cmdActive = stats.HasInFlight ? -1 : await ProbeCmdActiveAsync(150).ConfigureAwait(false);
            return new
            {
                status = "ok", bridge_version = BridgeVersion, build_id = _buildId, assembly_version = _assemblyVersion,
                pid = Environment.ProcessId, port = _activePort, started_utc = _startedUtc,
                assistant_api = 1, auth_required = true, access_mode = CurrentAccessMode.ToString(),
                session_file_ready = SessionFileReady, session_api = 1,
                queue = new { capacity = stats.Capacity, queued = stats.QueuedCount, has_in_flight = stats.HasInFlight, is_stopped = stats.IsStopped },
                cmdactive = cmdActive
            };
        }

        private static async Task HandleGetOperationAsync(HttpListenerContext ctx)
        {
            string opId = (ctx.Request.QueryString["id"] ?? "").Trim();
            if (string.IsNullOrWhiteSpace(opId)) { await WriteErrorResponseAsync(ctx.Response, 400, "missing_operation_id", "Thiếu tham số truy vấn 'id' (operation_id).").ConfigureAwait(false); return; }
            McpOperationRecord? rec = _operationJournal.TryGet(opId);
            if (rec == null) { await WriteErrorResponseAsync(ctx.Response, 404, "operation_not_found", $"Không tìm thấy operation_id '{opId}' trong sổ theo dõi.").ConfigureAwait(false); return; }
            JsonNode? resultNode = null;
            if (!string.IsNullOrWhiteSpace(rec.ResultJson))
            {
                try { resultNode = JsonNode.Parse(SanitizeDiagnosticForLog(rec.ResultJson)); } catch { }
            }
            string? safeErrorMessage = rec.ErrorMessage != null ? SanitizeDiagnosticForLog(rec.ErrorMessage) : null;
            await WriteJsonResponseAsync(ctx.Response, 200, new
            {
                status = "ok", bridge_version = BridgeVersion, build_id = _buildId, operation_id = rec.OperationId,
                operation_status = rec.Status.ToString(), route = rec.Route, document_key = rec.DocumentKey,
                created_utc = rec.CreatedUtc.ToString("O"), updated_utc = rec.UpdatedUtc.ToString("O"),
                undo_recorded = rec.UndoRecorded, document_revision_before = rec.DocumentRevisionBefore,
                document_revision_after = rec.DocumentRevisionAfter, error_code = rec.ErrorCode, error_message = safeErrorMessage,
                result = resultNode
            }).ConfigureAwait(false);
        }

        private static async Task<int> ProbeCmdActiveAsync(int timeoutMs)
        {
            var ctrl = _uiMarshalControl;
            if (ctrl == null || ctrl.IsDisposed || !ctrl.IsHandleCreated) return -1;
            var tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                ctrl.BeginInvoke(new Action(() => { try { tcs.TrySetResult(Convert.ToInt32(Application.GetSystemVariable("CMDACTIVE"))); } catch { tcs.TrySetResult(-1); } }));
                return await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs)).ConfigureAwait(false) == tcs.Task ? tcs.Task.Result : -1;
            }
            catch { return -1; }
        }

        private static Task<T> InvokeOnUiAsync<T>(Func<T> func)
        {
            var ctrl = _uiMarshalControl;
            if (ctrl == null || ctrl.IsDisposed || !ctrl.IsHandleCreated)
                throw new McpHttpException(503, "bridge_not_ready", "UI Marshal Control chưa sẵn sàng trên Main Thread.");
            var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            ctrl.BeginInvoke(new Action(() => { try { tcs.TrySetResult(func()); } catch (System.Exception ex) { tcs.TrySetException(ex); } }));
            return tcs.Task;
        }

        private static async Task GatePumpLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try { await _gateSignal.WaitAsync(100, token).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
                while (!token.IsCancellationRequested)
                {
                    McpGateStats stats = _requestGate.GetStats();
                    if (stats.IsStopped || stats.HasInFlight || stats.QueuedCount == 0) break;
                    int cmdActive = await ProbeCmdActiveAsync(300).ConfigureAwait(false);
                    Volatile.Write(ref _lastObservedCmdActive, cmdActive);
                    if (cmdActive != 0) { try { await Task.Delay(100, token).ConfigureAwait(false); } catch (OperationCanceledException) { return; } continue; }

                    McpQueueSlot? slot;
                    Func<McpQueueSlot, Task>? runner = null;
                    lock (_dispatchLock) { slot = _requestGate.TryTakeNext(); if (slot != null) _pendingRunners.TryRemove(slot, out runner); }
                    if (slot == null) break;
                    try { if (runner != null) await runner(slot).ConfigureAwait(false); else slot.CompleteWithException(new InvalidOperationException("Thiếu hàm thực thi cho slot.")); }
                    catch (System.Exception ex) { slot.CompleteWithException(ex); }
                    finally { _requestGate.ReleaseInFlight(slot); }
                }
            }
        }

        private static async Task<McpDispatchResult<object?>> ExecuteViaGateAsync(McpDispatchOptions opt, Func<Document, object?> work, CancellationToken requestCt = default)
        {
            McpQueueSlot? slot; string? code, msg;
            lock (_dispatchLock)
            {
                if (!_requestGate.TryEnqueue(Guid.NewGuid().ToString("N"), opt.OperationId, opt.Route, opt.RequiresUndoCommandContext, out slot, out code, out msg) || slot == null)
                {
                    MarkJournalTerminal(opt, McpOperationStatus.Refused, code, msg);
                    throw new McpHttpException(code == "queue_full" ? 429 : 503, code ?? "queue_refused", msg ?? "Không thể xếp hàng yêu cầu.",
                        new() { ["nothing_ran"] = true, ["outcome"] = code ?? "queue_refused" });
                }
                _pendingRunners[slot] = s => RunSlotAsync(s, opt, work);
            }
            try { _gateSignal.Release(); } catch { }

            DateTime startUtc = DateTime.UtcNow;
            DateTime? busySince = null;
            while (!slot.CompletionTask.IsCompleted)
            {
                DateTime now = DateTime.UtcNow;
                if (!slot.HasStarted)
                {
                    int obsCmd = Volatile.Read(ref _lastObservedCmdActive);
                    if (!_requestGate.GetStats().HasInFlight && obsCmd != 0)
                    {
                        busySince ??= now;
                        if (now - busySince.Value >= opt.BusyWaitTimeout && _requestGate.TryWithdraw(slot))
                        {
                            _pendingRunners.TryRemove(slot, out _);
                            MarkJournalTerminal(opt, McpOperationStatus.Refused, "refused_busy", "AutoCAD đang bận.");
                            throw new McpHttpException(409, "refused_busy", $"AutoCAD đang bận (CMDACTIVE={obsCmd}) quá {(int)opt.BusyWaitTimeout.TotalSeconds}s. Chưa có thao tác nào chạy.",
                                new() { ["nothing_ran"] = true, ["outcome"] = "refused_busy", ["cmdactive"] = obsCmd });
                        }
                    }
                    else busySince = null;

                    if ((now - startUtc >= opt.ExecutionTimeout || requestCt.IsCancellationRequested) && _requestGate.TryWithdraw(slot))
                    {
                        _pendingRunners.TryRemove(slot, out _);
                        MarkJournalTerminal(opt, McpOperationStatus.Cancelled, "timed_out_before_start", "Quá hạn chờ trước khi chạy.");
                        throw new McpHttpException(408, "timed_out_before_start", "Hết thời gian chờ trong hàng đợi trước khi bắt đầu thực thi. Chưa có thao tác nào chạy.",
                            new() { ["nothing_ran"] = true, ["outcome"] = "timed_out_before_start" });
                    }
                }
                else if (now - startUtc >= opt.ExecutionTimeout)
                {
                    if (slot.CompletionTask.IsCompleted) break;
                    if (!string.IsNullOrWhiteSpace(opt.OperationId)) _operationJournal.MarkUnknownCommit(opt.OperationId, $"Quá hạn {(int)opt.ExecutionTimeout.TotalSeconds}s khi '{opt.Route}' đang chạy.");
                    throw new McpHttpException(504, "timeout_unknown_commit", $"Hết thời gian chờ khi thao tác đang chạy trên AutoCAD; tra cứu GET /operation?id={opt.OperationId}.",
                        new() { ["status"] = "unknown_commit", ["operation_id"] = opt.OperationId, ["still_running"] = true, ["requires_reconcile"] = true, ["nothing_ran"] = false });
                }
                await Task.WhenAny(slot.CompletionTask, Task.Delay(50)).ConfigureAwait(false);
            }

            if (slot.WasWithdrawnBeforeStart)
                throw new McpHttpException(503, "bridge_stopping", "MCP Bridge đã dừng trước khi yêu cầu bắt đầu chạy.", new() { ["nothing_ran"] = true, ["outcome"] = "bridge_stopping" });
            return (McpDispatchResult<object?>)(await slot.CompletionTask.ConfigureAwait(false))!;
        }

        private static async Task RunSlotAsync(McpQueueSlot slot, McpDispatchOptions opt, Func<Document, object?> work)
        {
            try
            {
                bool useCmdCtx = opt.RequiresUndoCommandContext && await InvokeOnUiAsync(() =>
                {
                    Document target = ResolveTargetDocument(opt.TargetDocName, opt.TargetDocId, opt.StrictDocumentMatch);
                    int cmdActive = 0; try { cmdActive = Convert.ToInt32(Application.GetSystemVariable("CMDACTIVE")); } catch { cmdActive = -1; }
                    return ReferenceEquals(target, Application.DocumentManager.MdiActiveDocument) && cmdActive == 0;
                }).ConfigureAwait(false);

                McpDispatchResult<object?> res = useCmdCtx
                    ? await RunWithCommandContextFallbackAsync(opt, work).ConfigureAwait(false)
                    : await InvokeOnUiAsync(() => ExecuteLockedCore(opt, work, undoRecorded: false)).ConfigureAwait(false);

                JsonObject enriched = EnrichPayload(res.Value, res, opt.OperationId, opt.IsMutation);
                if (opt.TrackInJournal && !string.IsNullOrWhiteSpace(opt.OperationId))
                {
                    var term = string.Equals(enriched["status"]?.GetValue<string>(), "partial", StringComparison.OrdinalIgnoreCase) ? McpOperationStatus.Partial : McpOperationStatus.Committed;
                    _operationJournal.MarkCompleted(opt.OperationId, term, enriched, res.UndoRecorded, res.RevisionAfter);
                }
                slot.CompleteWithResult(res with { Value = enriched });
            }
            catch (System.Exception ex)
            {
                bool refused = ex is McpHttpException hx && (hx.StatusCode is 400 or 403 or 404 or 409);
                MarkJournalTerminal(opt, refused ? McpOperationStatus.Refused : McpOperationStatus.Failed, ex is McpHttpException hex ? hex.ErrorCode : ex.GetType().Name, SanitizeDiagnosticForLog(ex.Message));
                slot.CompleteWithException(ex);
            }
        }

        private static async Task<McpDispatchResult<object?>> RunWithCommandContextFallbackAsync(McpDispatchOptions opt, Func<Document, object?> work)
        {
            int entered = 0; McpDispatchResult<object?>? cmdResult = null; System.Exception? cmdEx = null;
            try
            {
                var execRes = await InvokeOnUiAsync(() =>
                {
                    var r = Application.DocumentManager.ExecuteInCommandContextAsync(_ =>
                    {
                        Interlocked.Exchange(ref entered, 1);
                        try { cmdResult = ExecuteLockedCore(opt, work, undoRecorded: true); } catch (System.Exception ex) { cmdEx = ex; }
                        return Task.CompletedTask;
                    }, null);
                    try { PostMessageW(Application.MainWindow.Handle, WM_NULL, IntPtr.Zero, IntPtr.Zero); } catch { }
                    return r;
                }).ConfigureAwait(false);
                await execRes;
                if (cmdEx != null) throw cmdEx;
                if (cmdResult != null) return cmdResult;
            }
            catch when (Volatile.Read(ref entered) == 0) { }
            return await InvokeOnUiAsync(() => ExecuteLockedCore(opt, work, undoRecorded: false)).ConfigureAwait(false);
        }

        private static McpDispatchResult<object?> ExecuteLockedCore(McpDispatchOptions opt, Func<Document, object?> work, bool undoRecorded)
        {
            Document doc = ResolveTargetDocument(opt.TargetDocName, opt.TargetDocId, opt.StrictDocumentMatch);
            // Khóa mặc định là khóa ghi. Không tạo phiên chỉnh sửa cho truy vấn kiểm tra chỉ đọc.
            using (opt.UseReadLock && !opt.IsMutation
                ? doc.LockDocument(DocumentLockMode.Read, null, null, false)
                : doc.LockDocument())
            {
                McpDocumentMeta before = McpDocumentTracker.ValidateExpectations(doc, opt.ExpectedDocId, opt.ExpectedRevision);
                if (opt.TrackInJournal && !string.IsNullOrWhiteSpace(opt.OperationId)) _operationJournal.MarkRunning(opt.OperationId, before.DocumentId, before.Revision);
                object? val = work(doc);
                return new McpDispatchResult<object?>(val, before.DocumentId, before.Revision, McpDocumentTracker.GetRevision(doc.Database), undoRecorded);
            }
        }

        private static void MarkJournalTerminal(McpDispatchOptions opt, McpOperationStatus status, string? errCode, string? errMsg)
        {
            if (opt.TrackInJournal && !string.IsNullOrWhiteSpace(opt.OperationId))
            {
                string? safeErrMsg = errMsg != null ? SanitizeDiagnosticForLog(errMsg) : null;
                _operationJournal.MarkCompleted(opt.OperationId, status, null, errorCode: errCode, errorMessage: safeErrMsg);
            }
        }

        private static JsonObject EnrichPayload(object? payload, McpDispatchResult<object?> res, string? operationId, bool includeUndo)
        {
            JsonObject obj = payload is JsonObject jo ? jo : (payload != null ? JsonSerializer.SerializeToNode(payload) as JsonObject : null) ?? new JsonObject();
            obj["document_id"] = res.DocumentId; obj["revision"] = res.RevisionAfter; obj["build_id"] = _buildId; obj["bridge_version"] = BridgeVersion;
            if (!string.IsNullOrWhiteSpace(operationId)) obj["operation_id"] = operationId;
            if (includeUndo) obj["undo_recorded"] = res.UndoRecorded;
            return obj;
        }
    }
}
