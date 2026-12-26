// (C) Copyright 2026 by T27
// Lệnh AT_Khoi_Dong_Mcp_Bridge & Máy chủ HTTP Bridge nội bộ giúp Antigravity MCP điều khiển AutoCAD/Civil 3D trực tiếp
// Hỗ trợ vượt rào cản quyền Admin (UAC), vẽ trực tiếp qua .NET Database Transaction và đọc/tự động hóa đối tượng Civil 3D
//
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Acad_Tool;
using MyFirstProject.Shared.Mcp;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(Civil3DCsharp.AT_McpBridgeServer))]

namespace Civil3DCsharp
{
    public partial class AT_McpBridgeServer
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessageW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        private const uint WM_NULL = 0x0000;

        private const string StopActionDomainKey = "Civil3DTools.McpBridge.StopAction";
        private static HttpListener? _listener;
        private static CancellationTokenSource? _cts;
        private static Control? _uiMarshalControl;
        private static int _activePort = 18888;

        public static bool IsRunning => _listener != null && _listener.IsListening;
        public static int ActivePort => _activePort;

        [CommandMethod("AT_Khoi_Dong_Mcp_Bridge")]
        public void AT_Khoi_Dong_Mcp_Bridge()
        {
            Document? doc = Application.DocumentManager.MdiActiveDocument;
            Autodesk.AutoCAD.EditorInput.Editor? ed = doc?.Editor;

            // Mở lại hộp thoại cho phép chủ phiên công bố lại tệp, không đổi khóa hay khởi động lại.
            EnsureStarted(IsRunning ? ActivePort : KhoiDongMcpBridgeForm.SavedPort);

            try
            {
                using var form = new KhoiDongMcpBridgeForm();
                Application.ShowModalDialog(form);
            }
            catch (System.Exception ex)
            {
                ed?.WriteMessage($"\n❌ [Lỗi AT_Khoi_Dong_Mcp_Bridge]: {ex.Message}");
            }
        }

        [LispFunction("AT_MCP_START")]
        public static Autodesk.AutoCAD.DatabaseServices.ResultBuffer? LispStartMcpBridge(
            Autodesk.AutoCAD.DatabaseServices.ResultBuffer? args)
        {
            EnsureStarted(KhoiDongMcpBridgeForm.SavedPort);
            return null;
        }

        public static void EnsureStarted(int port = 18888)
        {
            try
            {
                AppDomain domain = AppDomain.CurrentDomain;
                lock (domain)
                {
                    if (IsRunning && _activePort == port)
                    {
                        TryWriteSessionFileSafe();
                        return;
                    }

                    if (domain.GetData(StopActionDomainKey) is Action oldStop)
                    {
                        try { oldStop(); } catch { }
                        domain.SetData(StopActionDomainKey, null);
                    }

                    StopBridge();

                    if (_uiMarshalControl == null || _uiMarshalControl.IsDisposed)
                    {
                        _uiMarshalControl = new Control();
                        IntPtr _ = _uiMarshalControl.Handle;
                    }

                    _activePort = port;
                    lock (_policyLock)
                    {
                        _sessionToken = McpBridgePolicy.GenerateSessionToken();
                        _startedUtc = DateTime.UtcNow.ToString("O");
                    }

                    _pendingRunners.Clear();
                    _requestGate.ResetForStart();

                    _cts = new CancellationTokenSource();
                    _listener = new HttpListener();
                    _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                    try { _listener.Start(); }
                    catch
                    {
                        _listener.Close();
                        _listener = null;
                        _cts.Dispose();
                        _cts = null;
                        lock (_policyLock) { _sessionToken = _startedUtc = ""; }
                        throw;
                    }
                    KhoiDongMcpBridgeForm.RememberActivePort(port);

                    domain.SetData(StopActionDomainKey, new Action(StopBridge));
                    TryWriteSessionFileSafe();

                    CancellationToken token = _cts.Token;
                    var listener = _listener;
                    Task.Run(() => ListenLoopAsync(listener, token), token);
                    Task.Run(() => GatePumpLoopAsync(token), token);
                }

                try { MyFirstProject.Civil_Tool_2.FeatureLineDynamicSyncManager.EnsureStarted(); } catch { }
            }
            catch
            {
                // Không làm gián đoạn quá trình khởi tạo AutoCAD nếu cổng đang bận
            }
        }

        public static void StopBridge()
        {
            lock (AppDomain.CurrentDomain) StopBridgeCore();
        }

        private static void StopBridgeCore()
        {
            try
            {
                _requestGate.StopAndWithdrawQueued();
                _pendingRunners.Clear();
                if (_cts != null)
                {
                    try { _cts.Cancel(); } catch { }
                    try { _cts.Dispose(); } catch { }
                }
                lock (_policyLock)
                {
                    // Chỉ chủ cổng đang lắng nghe mới được xóa, trước khi nhả cổng cho phiên kế.
                    if (IsRunning) McpBridgePolicy.DeleteOwnedSessionFileSafe(SessionSnapshot());
                    _sessionToken = _startedUtc = "";
                }
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning($"MCP: lỗi dọn phiên ({ex.GetType().Name}).");
            }
            finally
            {
                try { _listener?.Close(); } catch (ObjectDisposedException) { }
                _listener = null;
                _cts = null;
                McpDocumentTracker.DetachAll();
                lock (_policyLock) { _sessionToken = _startedUtc = ""; }
            }
        }

        /// <summary>
        /// Định giải bản vẽ mục tiêu theo nguyên tắc fail-closed:
        /// Ưu tiên document_id -> fullPath -> exact name; báo 409 nếu trùng/mơ hồ; không fallback active doc khi caller truyền tên/ID.
        /// </summary>
        public static Document ResolveTargetDocument(string? targetDocName, string? targetDocId = null, bool strictExactOnly = true)
        {
            var openDocs = new List<Document>();
            foreach (Document d in Application.DocumentManager) openDocs.Add(d);

            if (!string.IsNullOrWhiteSpace(targetDocId))
            {
                string wantId = targetDocId.Trim();
                Document? byId = openDocs.FirstOrDefault(d =>
                    d.Database != null &&
                    string.Equals(McpDocumentTracker.GetDocumentId(d.Database), wantId, StringComparison.OrdinalIgnoreCase));
                if (byId != null) return byId;

                var avail = openDocs.Select(d => $"{Path.GetFileName(d.Name)} ({McpDocumentTracker.GetDocumentId(d.Database)})").ToList();
                throw new FileNotFoundException($"Không tìm thấy bản vẽ với document_id='{wantId}'. Danh sách bản vẽ đang mở: [{string.Join(", ", avail)}]");
            }

            if (string.IsNullOrWhiteSpace(targetDocName))
            {
                Document? active = Application.DocumentManager.MdiActiveDocument;
                if (active == null)
                    throw new InvalidOperationException("Không có bản vẽ (MdiActiveDocument) nào đang mở trong AutoCAD.");
                return active;
            }

            McpResolveResult<Document> res = McpNameResolver.Resolve(
                openDocs,
                d => Path.GetFileName(d.Name),
                d => string.IsNullOrWhiteSpace(d.Database?.Filename) ? d.Name : d.Database.Filename,
                targetDocName,
                strictExactOnly: strictExactOnly,
                allowDefaultFirstWhenEmpty: false,
                entityKindLabel: "bản vẽ");

            if (res.Ok && res.Value != null) return res.Value;
            if (res.Status == McpResolveStatus.Ambiguous)
            {
                throw new McpHttpException(
                    409,
                    "ambiguous_document",
                    res.ErrorMessage ?? $"Tên bản vẽ '{targetDocName}' bị trùng giữa nhiều bản vẽ đang mở.",
                    new Dictionary<string, object?> { ["candidates"] = res.Candidates, ["nothing_ran"] = true });
            }
            throw new FileNotFoundException(res.ErrorMessage ?? $"Không tìm thấy bản vẽ '{targetDocName}'.");
        }

        private static async Task ListenLoopAsync(HttpListener listener, CancellationToken token)
        {
            while (!token.IsCancellationRequested && listener.IsListening)
            {
                try
                {
                    HttpListenerContext ctx = await listener.GetContextAsync().ConfigureAwait(false);
                    _ = Task.Run(() => HandleRequestAsync(ctx), token);
                }
                catch
                {
                    if (token.IsCancellationRequested || !listener.IsListening) break;
                }
            }
        }

        private static async Task HandleRequestAsync(HttpListenerContext ctx)
        {
            string path = ctx.Request.Url?.AbsolutePath?.ToLowerInvariant() ?? "/";
            string method = ctx.Request.HttpMethod.ToUpperInvariant();
            CancellationToken bridgeCt = _cts?.Token ?? CancellationToken.None;

            try
            {
                McpAccessDecision hostDecision = McpBridgePolicy.ValidateHostAndOrigin(
                    ctx.Request.Headers["Host"], ctx.Request.Headers["Origin"], _activePort);
                if (!hostDecision.Allowed)
                {
                    await WriteErrorResponseAsync(ctx.Response, hostDecision.HttpStatus, hostDecision.ErrorCode, hostDecision.Message).ConfigureAwait(false);
                    return;
                }

                if (path == "/health" && method == "GET")
                {
                    await WriteJsonResponseAsync(ctx.Response, 200, await BuildHealthResponseAsync().ConfigureAwait(false)).ConfigureAwait(false);
                    return;
                }

                string? providedToken = McpBridgePolicy.ExtractTokenFromHeaders(
                    ctx.Request.Headers["Authorization"], ctx.Request.Headers["X-MCP-Token"]);
                if (!McpBridgePolicy.ValidateToken(providedToken, CurrentSessionToken))
                {
                    await WriteErrorResponseAsync(ctx.Response, 401, "unauthorized",
                        "Thiếu hoặc sai Pairing Token (Authorization: Bearer <token> hoặc X-MCP-Token).").ConfigureAwait(false);
                    return;
                }

                // Sau xác thực, trước hàng đợi CAD: bắt tay được cả khi chưa có DWG mở.
                if (path == "/session" && method == "GET")
                {
                    await WriteJsonResponseAsync(ctx.Response, 200, new
                    {
                        status = "connected", pid = Environment.ProcessId, port = _activePort,
                        build_id = _buildId, started_utc = _startedUtc, access_mode = CurrentAccessMode.ToString(),
                        assembly_name = typeof(AT_McpBridgeServer).Assembly.GetName().Name
                    }).ConfigureAwait(false);
                    return;
                }

                if (path == "/operation" && method == "GET")
                {
                    await HandleGetOperationAsync(ctx).ConfigureAwait(false);
                    return;
                }

                string? body = await ReadRequestBodyOrWrite413Async(ctx, method, bridgeCt).ConfigureAwait(false);
                if (body == null) return;

                using JsonDocument parsedDoc = JsonDocument.Parse(body);
                await ProcessAuthenticatedGatewayRequestAsync(ctx, path, method, body, parsedDoc.RootElement, bridgeCt).ConfigureAwait(false);
            }
            catch (McpHttpException hex)
            {
                try { await WriteErrorResponseAsync(ctx.Response, hex.StatusCode, hex.ErrorCode, hex.Message, hex.Extra).ConfigureAwait(false); } catch { }
            }
            catch (JsonException jex)
            {
                try { await WriteErrorResponseAsync(ctx.Response, 400, "invalid_json", $"JSON không hợp lệ: {SanitizeDiagnosticForLog(jex.Message)}", new Dictionary<string, object?> { ["nothing_ran"] = true }).ConfigureAwait(false); } catch { }
            }
            catch (FileNotFoundException fnfEx)
            {
                try { await WriteErrorResponseAsync(ctx.Response, 404, "not_found", fnfEx.Message, new Dictionary<string, object?> { ["nothing_ran"] = true }).ConfigureAwait(false); } catch { }
            }
            catch (ArgumentException aex)
            {
                try { await WriteErrorResponseAsync(ctx.Response, 400, "invalid_argument", aex.Message, new Dictionary<string, object?> { ["nothing_ran"] = true }).ConfigureAwait(false); } catch { }
            }
            catch (System.Exception ex)
            {
                try { await WriteErrorResponseAsync(ctx.Response, 500, "internal_error", SanitizeDiagnosticForLog(ex.Message)).ConfigureAwait(false); } catch { }
            }
        }

        private static async Task<string?> ReadRequestBodyOrWrite413Async(
            HttpListenerContext ctx, string method, CancellationToken bridgeCt)
        {
            if (method != "POST" && method != "PUT" && !ctx.Request.HasEntityBody)
                return "{}";

            var bodyRead = await McpBridgePolicy.ReadBodyWithLimitAsync(
                ctx.Request.InputStream, McpBridgePolicy.DefaultMaxBodyBytes, bridgeCt).ConfigureAwait(false);
            if (!bodyRead.TooLarge)
                return string.IsNullOrWhiteSpace(bodyRead.Body) ? "{}" : bodyRead.Body;

            await WriteErrorResponseAsync(ctx.Response, 413, "payload_too_large",
                $"Kích thước dữ liệu gửi lên vượt giới hạn {McpBridgePolicy.DefaultMaxBodyBytes / (1024 * 1024)} MiB.").ConfigureAwait(false);
            return null;
        }

        private static async Task ProcessAuthenticatedGatewayRequestAsync(
            HttpListenerContext ctx, string path, string method, string body, JsonElement root, CancellationToken bridgeCt)
        {
            string queryAction = ctx.Request.QueryString["action"] ?? "";
            string queryTarget = ctx.Request.QueryString["target"] ?? "";
            string targetDoc = ctx.Request.QueryString["document_name"] ?? ctx.Request.QueryString["drawing_name"] ?? "";
            if (string.IsNullOrWhiteSpace(targetDoc) && root.ValueKind == JsonValueKind.Object)
                targetDoc = GetStr(root, "document_name", GetStr(root, "drawing_name", ""));

            string targetDocId = ctx.Request.QueryString["document_id"] ?? "";
            if (string.IsNullOrWhiteSpace(targetDocId) && root.ValueKind == JsonValueKind.Object)
                targetDocId = GetStr(root, "document_id", "");

            string expectedDocId = ctx.Request.QueryString["expected_document_id"] ?? "";
            if (string.IsNullOrWhiteSpace(expectedDocId) && root.ValueKind == JsonValueKind.Object)
                expectedDocId = GetStr(root, "expected_document_id", "");

            long? expectedRevision = long.TryParse(ctx.Request.QueryString["expected_revision"], NumberStyles.Integer, CultureInfo.InvariantCulture, out long qRev)
                ? qRev
                : (root.ValueKind == JsonValueKind.Object ? GetNullableLong(root, "expected_revision") : null);

            string callerOpId = ctx.Request.Headers["X-Operation-Id"] ?? "";
            if (string.IsNullOrWhiteSpace(callerOpId) && root.ValueKind == JsonValueKind.Object)
                callerOpId = GetStr(root, "operation_id", GetStr(root, "idempotency_key", "")).Trim();
            string confirmToken = root.ValueKind == JsonValueKind.Object ? GetStr(root, "confirmation_token", "").Trim() : "";

            string effectiveAction = ResolveEffectiveAction(path, root, queryAction);
            bool defaultDryRun = ComputeDefaultDryRun(path, effectiveAction);
            bool dryRun = root.ValueKind == JsonValueKind.Object ? GetBool(root, "dry_run", defaultDryRun) : defaultDryRun;
            bool clearBeforeDraw = path == "/draw" && root.ValueKind == JsonValueKind.Object && GetBool(root, "clear_before_draw", false);
            bool hasWriteSideEffect = DetectWriteSideEffect(path, effectiveAction, root);

            McpOperationRisk risk = McpBridgePolicy.ClassifyRequest(path, effectiveAction, clearBeforeDraw, hasWriteSideEffect, dryRun);
            string routeLabel = string.IsNullOrWhiteSpace(effectiveAction) ? path : $"{path}:{effectiveAction}";
            McpAccessDecision accessDecision = McpBridgePolicy.EvaluateAccess(CurrentAccessMode, risk, routeLabel);
            if (!accessDecision.Allowed)
            {
                await WriteErrorResponseAsync(ctx.Response, accessDecision.HttpStatus, accessDecision.ErrorCode, accessDecision.Message,
                    new Dictionary<string, object?> { ["nothing_ran"] = true }).ConfigureAwait(false);
                return;
            }

            if (path == "/reload" && method == "POST")
            {
                await HandleReloadRequestAsync(ctx, root).ConfigureAwait(false);
                return;
            }

            if (!IsSupportedRoute(path, method))
            {
                await WriteErrorResponseAsync(ctx.Response, 404, "not_found", $"Không hỗ trợ tuyến {method} {path}.").ConfigureAwait(false);
                return;
            }

            bool isMutation = risk != McpOperationRisk.Read && !dryRun;
            string effectiveOpId = isMutation
                ? (!string.IsNullOrWhiteSpace(callerOpId) ? callerOpId : Guid.NewGuid().ToString("N"))
                : callerOpId;

            if (isMutation)
            {
                string docKeyHint = !string.IsNullOrWhiteSpace(targetDocId) ? targetDocId : targetDoc;
                if (!await TryBeginMutationJournalAsync(ctx, body, routeLabel, effectiveOpId, docKeyHint).ConfigureAwait(false))
                    return;
            }

            bool strictRead = effectiveAction == McpMaterialAudit.Action || McpStationQuery.Handles(effectiveAction);
            var dispatchOpt = new McpDispatchOptions
            {
                Route = routeLabel,
                OperationId = effectiveOpId,
                TargetDocName = string.IsNullOrWhiteSpace(targetDoc) ? null : targetDoc,
                TargetDocId = string.IsNullOrWhiteSpace(targetDocId) ? null : targetDocId,
                ExpectedDocId = string.IsNullOrWhiteSpace(expectedDocId) ? null : expectedDocId,
                ExpectedRevision = expectedRevision,
                IsMutation = isMutation,
                UseReadLock = risk == McpOperationRisk.Read && CurrentAccessMode == McpAccessMode.ReadOnly &&
                    (path == "/status" || (path == "/civil" && strictRead)),
                RequiresUndoCommandContext = isMutation && path != "/lisp" && path != "/export-pdf",
                StrictDocumentMatch = isMutation || strictRead || path.StartsWith("/assistant/", StringComparison.Ordinal),
                TrackInJournal = isMutation
            };

            McpDispatchResult<object?>? dispatched = await DispatchGatewayRouteAsync(
                dispatchOpt, path, method, body, root, queryAction, queryTarget, dryRun, confirmToken, bridgeCt).ConfigureAwait(false);
            if (dispatched == null)
            {
                await WriteErrorResponseAsync(ctx.Response, 404, "not_found", $"Không hỗ trợ tuyến {method} {path}.").ConfigureAwait(false);
                return;
            }

            await WriteJsonResponseAsync(ctx.Response, 200, dispatched.Value!).ConfigureAwait(false);
        }

        private static bool ComputeDefaultDryRun(string path, string effectiveAction) =>
            (path == "/bulk" && (effectiveAction == "modify_where" || effectiveAction == "layer_merge")) ||
            (path == "/civil" && (effectiveAction is "apply_cogo_csv" or "corridor_split_region" or "corridor_merge_regions")) ||
            (path == "/manage" && effectiveAction.StartsWith("civil", StringComparison.Ordinal) &&
                (effectiveAction.EndsWith("apply_cogo_csv", StringComparison.Ordinal) ||
                 effectiveAction.EndsWith("corridor_split_region", StringComparison.Ordinal) ||
                 effectiveAction.EndsWith("corridor_merge_regions", StringComparison.Ordinal)));

        private static async Task HandleReloadRequestAsync(HttpListenerContext ctx, JsonElement root)
        {
            string rawDllPath = GetStr(root, "dll_path", "").Trim().Trim('\uFEFF');
            McpPathValidationResult dllCheck = McpFilePolicy.ValidateInputPath(rawDllPath, new[] { ".dll" }, GetAllowedFileRoots());
            if (!dllCheck.Ok)
            {
                await WriteErrorResponseAsync(ctx.Response, 400, "invalid_dll_path",
                    dllCheck.ErrorMessage ?? $"Đường dẫn DLL không hợp lệ: {rawDllPath}",
                    new Dictionary<string, object?> { ["nothing_ran"] = true }).ConfigureAwait(false);
                return;
            }
            string normDllPath = dllCheck.NormalizedPath;
            if (!File.Exists(normDllPath))
            {
                await WriteErrorResponseAsync(ctx.Response, 400, "dll_not_found",
                    $"Không tìm thấy DLL: {normDllPath}",
                    new Dictionary<string, object?> { ["nothing_ran"] = true }).ConfigureAwait(false);
                return;
            }

            string previousBuildId = BuildId;
            int portToRestart = _activePort;
            await WriteJsonResponseAsync(ctx.Response, 202, new
            {
                status = "submitted",
                previous_build_id = previousBuildId,
                expected_dll = normDllPath,
                build_id = previousBuildId,
                bridge_version = BridgeVersion
            }).ConfigureAwait(false);

            _ = Task.Run(() =>
            {
                try
                {
                    var ctrl = _uiMarshalControl;
                    if (ctrl != null && !ctrl.IsDisposed && ctrl.IsHandleCreated)
                    {
                        ctrl.BeginInvoke(new Action(() =>
                        {
                            try
                            {
                                var asm = ExtensionLoader.Load(normDllPath);
                                try { asm?.GetType("Civil3DCsharp.AT_McpBridgeServer")?.GetMethod("EnsureStarted")?.Invoke(null, new object[] { portToRestart }); } catch { }
                            }
                            catch { }
                        }));
                        try { PostMessageW(Application.MainWindow.Handle, WM_NULL, IntPtr.Zero, IntPtr.Zero); } catch { }
                    }
                }
                catch { }
            });
        }

        private static async Task<bool> TryBeginMutationJournalAsync(
            HttpListenerContext ctx, string body, string routeLabel, string effectiveOpId, string docKeyHint)
        {
            string reqHash = McpOperationJournal.ComputeCanonicalHash(body, McpConfirmationStore.NonPlanFields);
            McpBeginResult begin = _operationJournal.BeginOrReplay(effectiveOpId, routeLabel, docKeyHint, reqHash);

            if (begin.Outcome == McpBeginOutcome.Replay)
            {
                JsonObject replayObj;
                try
                {
                    string safeResultJson = SanitizeDiagnosticForLog(begin.Record.ResultJson);
                    replayObj = (!string.IsNullOrWhiteSpace(safeResultJson)
                        ? JsonNode.Parse(safeResultJson) as JsonObject : null) ?? new JsonObject();
                }
                catch { replayObj = new JsonObject(); }
                replayObj["replayed"] = true;
                replayObj["operation_id"] = effectiveOpId;
                replayObj["build_id"] = BuildId;
                replayObj["bridge_version"] = BridgeVersion;
                await WriteJsonResponseAsync(ctx.Response, 200, replayObj).ConfigureAwait(false);
                return false;
            }
            if (begin.Outcome == McpBeginOutcome.Conflict)
            {
                await WriteErrorResponseAsync(ctx.Response, 409, "operation_conflict",
                    begin.Message ?? "operation_id trùng với yêu cầu khác.",
                    new Dictionary<string, object?> { ["operation_id"] = effectiveOpId, ["nothing_ran"] = true }).ConfigureAwait(false);
                return false;
            }
            if (begin.Outcome == McpBeginOutcome.InProgress)
            {
                await WriteErrorResponseAsync(ctx.Response, 409, "operation_in_progress",
                    begin.Message ?? "Thao tác đang được thực thi.",
                    new Dictionary<string, object?> { ["operation_id"] = effectiveOpId, ["operation_status"] = begin.Record.Status.ToString(), ["nothing_ran"] = true }).ConfigureAwait(false);
                return false;
            }
            if (begin.Outcome == McpBeginOutcome.RequiresReconcile)
            {
                await WriteErrorResponseAsync(ctx.Response, 409, "operation_requires_reconcile",
                    begin.Message ?? "Thao tác trước đó ở trạng thái unknown_commit; cần kiểm tra bản vẽ.",
                    new Dictionary<string, object?> { ["operation_id"] = effectiveOpId, ["requires_reconcile"] = true, ["nothing_ran"] = true }).ConfigureAwait(false);
                return false;
            }
            return true;
        }

        private static async Task<McpDispatchResult<object?>?> DispatchGatewayRouteAsync(
            McpDispatchOptions dispatchOpt, string path, string method, string body, JsonElement root,
            string queryAction, string queryTarget, bool dryRun, string confirmToken, CancellationToken bridgeCt)
        {
            Func<Document, object?>? work = path switch
            {
                "/status" => BuildStatusPayload,
                "/assistant/context" => BuildAssistantContext,
                "/assistant/profile" => doc => ReadAssistantProfile(doc, root),
                "/assistant/profile-catalog" => doc => ReadAssistantProfileCatalog(doc, root),
                "/assistant/profile-redraw-preview" => doc => PreviewProfileRedraw(doc, root),
                "/assistant/profile-redraw-apply" => doc => ApplyProfileRedraw(doc, root),
                "/assistant/profile-redraw-read" => doc => ReadProfileRedrawResult(doc, root),
                "/assistant/road-preview" => doc => PreviewRoad(doc, root),
                "/assistant/road-apply" => doc => ApplyRoad(doc, root),
                "/assistant/road-read" => doc => ReadRoadResult(doc, root),
                "/assistant/profile-shift" => doc => ShiftAssistantProfile(doc, root),
                "/civil" => doc => ExecuteCivilRequest(doc, body, queryAction, queryTarget, dryRun, confirmToken),
                "/clear" when method == "POST" => doc => ExecuteClearRequest(doc, body, dryRun, confirmToken),
                "/draw" when method == "POST" => doc => ExecuteDrawBatch(doc, body, dryRun, confirmToken),
                "/inspect" => InspectModelSpace,
                "/lisp" when method == "POST" => BuildLispWork(GetStr(root, "command", "")),
                "/manage" when method == "POST" => doc => ExecuteManageRequest(doc, body, dryRun, confirmToken),
                "/table" when method == "POST" => doc => CreateNativeTable(doc, body),
                "/propsets" when method == "POST" => doc => ExecutePropertySetRequest(doc, body),
                "/bulk" when method == "POST" => doc => ExecuteBulkRequest(doc, body, queryAction, dryRun, confirmToken),
                "/export-pdf" when method == "POST" => doc => ExecuteExportPdfRequest(doc, body),
                _ => null
            };
            if (work == null) return null;
            return await ExecuteViaGateAsync(dispatchOpt, work, bridgeCt).ConfigureAwait(false);
        }

        private static Func<Document, object?> BuildLispWork(string cmdToSend) => doc =>
        {
            if (string.IsNullOrWhiteSpace(cmdToSend))
                return new { status = "ok", dispatched = false };
            string cmd = cmdToSend.EndsWith("\n") ? cmdToSend : cmdToSend + "\n";
            doc.SendStringToExecute(cmd, true, false, false);
            try { PostMessageW(Application.MainWindow.Handle, WM_NULL, IntPtr.Zero, IntPtr.Zero); } catch { }
            return new { status = "ok", dispatched = true };
        };

        private static bool IsSupportedRoute(string path, string method) =>
            ((path is "/assistant/context" or "/assistant/profile" or "/assistant/profile-catalog" or "/assistant/profile-redraw-preview" or "/assistant/profile-redraw-apply" or "/assistant/profile-redraw-read" or "/assistant/profile-shift" or "/assistant/road-preview" or "/assistant/road-apply" or "/assistant/road-read") && method == "POST") ||
            (path == "/status" && (method == "GET" || method == "POST")) ||
            (path == "/inspect" && (method == "GET" || method == "POST")) ||
            (path == "/civil" && (method == "GET" || method == "POST")) ||
            (path == "/clear" && method == "POST") ||
            (path == "/draw" && method == "POST") ||
            (path == "/lisp" && method == "POST") ||
            (path == "/manage" && method == "POST") ||
            (path == "/table" && method == "POST") ||
            (path == "/propsets" && method == "POST") ||
            (path == "/bulk" && method == "POST") ||
            (path == "/export-pdf" && method == "POST");

        private static string ResolveEffectiveAction(string path, JsonElement root, string queryAction)
        {
            if (root.ValueKind != JsonValueKind.Object)
                return queryAction.Trim().ToLowerInvariant();
            if (path == "/civil")
            {
                string a = GetStr(root, "action", queryAction).Trim().ToLowerInvariant();
                return string.IsNullOrWhiteSpace(a) ? "inspect" : a;
            }
            if (path == "/manage") return GetStr(root, "action", "").Trim().ToLowerInvariant();
            if (path == "/propsets") return GetStr(root, "action", "list_definitions").Trim().ToLowerInvariant();
            if (path == "/bulk") return GetStr(root, "action", queryAction).Trim().ToLowerInvariant();
            return "";
        }

        private static bool DetectWriteSideEffect(string path, string effectiveAction, JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object) return false;

            string subAct = effectiveAction;
            JsonElement payload = root;
            JsonDocument? nestedDoc = null;
            try
            {
                if (path == "/manage" && effectiveAction.StartsWith("civil", StringComparison.Ordinal))
                {
                    subAct = effectiveAction.Contains(':')
                        ? effectiveAction.Substring(effectiveAction.IndexOf(':') + 1)
                        : effectiveAction.Replace("civil_", "").Replace("civil", "");
                    if (string.IsNullOrWhiteSpace(subAct)) subAct = "inspect";
                    string fpath = GetStr(root, "file_path", "");
                    if (!string.IsNullOrWhiteSpace(fpath) && fpath.TrimStart().StartsWith("{"))
                    {
                        try
                        {
                            nestedDoc = JsonDocument.Parse(fpath);
                            if (nestedDoc.RootElement.ValueKind == JsonValueKind.Object)
                                payload = nestedDoc.RootElement;
                        }
                        catch { }
                    }
                }
                else if (path != "/civil")
                {
                    return false;
                }

                if (subAct is "stake_report" or "alignment_report" or "export_stakes" or "stations")
                    return GetBool(payload, "draw_acad_table", false) || !string.IsNullOrWhiteSpace(GetStr(payload, "export_csv_path", ""));
                if (subAct == "check_surfaces")
                    return GetBool(payload, "rebuild", false);
                if (subAct == "style_impact")
                    return !string.IsNullOrWhiteSpace(GetStr(payload, "clone_to_name", ""));
                return false;
            }
            finally
            {
                nestedDoc?.Dispose();
            }
        }
    }
}
