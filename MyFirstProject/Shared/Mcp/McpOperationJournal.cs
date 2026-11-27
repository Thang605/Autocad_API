// (C) Copyright 2026 by T27
// Sổ theo dõi thao tác (Operation Journal / Idempotency) chống chạy lặp sau timeout
// và kho mã xác nhận dry-run 4 ràng buộc (P0).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyFirstProject.Shared.Mcp
{
    public enum McpOperationStatus
    {
        Queued,
        Submitted,
        Running,
        Committed,
        Partial,
        Failed,
        Refused,
        Cancelled,
        UnknownCommit
    }

    public enum McpBeginOutcome
    {
        Proceed,
        Replay,
        Conflict,
        InProgress,
        RequiresReconcile
    }

    public sealed class McpOperationRecord
    {
        public string OperationId { get; init; } = "";
        public string Route { get; init; } = "";
        public string DocumentKey { get; set; } = "";
        public string RequestHash { get; init; } = "";
        public McpOperationStatus Status { get; set; }
        public DateTime CreatedUtc { get; init; }
        public DateTime UpdatedUtc { get; set; }
        public string? ResultJson { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public bool? UndoRecorded { get; set; }
        public long? DocumentRevisionBefore { get; set; }
        public long? DocumentRevisionAfter { get; set; }
    }

    public sealed record McpBeginResult(
        McpBeginOutcome Outcome,
        McpOperationRecord Record,
        string? Message = null);

    public sealed class McpOperationJournal
    {
        private readonly object _lock = new();
        private readonly Dictionary<string, McpOperationRecord> _records = new(StringComparer.Ordinal);
        private readonly int _maxEntries;
        private readonly TimeSpan _ttl;
        private readonly Func<DateTime> _utcNow;

        public McpOperationJournal(int maxEntries = 512, TimeSpan? ttl = null, Func<DateTime>? utcNow = null)
        {
            _maxEntries = Math.Max(32, maxEntries);
            _ttl = ttl ?? TimeSpan.FromMinutes(30);
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        public static string ComputeCanonicalHash(string? jsonText, params string[] excludedTopLevelFields)
        {
            if (string.IsNullOrWhiteSpace(jsonText))
                return Sha256Hex("{}");

            try
            {
                JsonNode? node = JsonNode.Parse(jsonText);
                if (node is JsonObject obj && excludedTopLevelFields.Length > 0)
                {
                    var excl = new HashSet<string>(excludedTopLevelFields, StringComparer.OrdinalIgnoreCase);
                    var copy = new JsonObject();
                    foreach (var kv in obj)
                    {
                        if (!excl.Contains(kv.Key))
                            copy[kv.Key] = kv.Value?.DeepClone();
                    }
                    node = copy;
                }
                return Sha256Hex(CanonicalizeNode(node));
            }
            catch
            {
                return Sha256Hex(jsonText.Trim());
            }
        }

        public McpBeginResult BeginOrReplay(string operationId, string route, string documentKey, string requestHash)
        {
            if (string.IsNullOrWhiteSpace(operationId))
                throw new ArgumentException("operationId không được rỗng.", nameof(operationId));

            lock (_lock)
            {
                PruneExpiredLocked();

                if (_records.TryGetValue(operationId, out McpOperationRecord? existing))
                {
                    bool sameRequest =
                        string.Equals(existing.Route, route, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal) &&
                        (string.IsNullOrWhiteSpace(existing.DocumentKey) ||
                         string.IsNullOrWhiteSpace(documentKey) ||
                         string.Equals(existing.DocumentKey, documentKey, StringComparison.OrdinalIgnoreCase));

                    if (!sameRequest)
                    {
                        return new McpBeginResult(
                            McpBeginOutcome.Conflict,
                            existing,
                            $"operation_id '{operationId}' đã được dùng cho yêu cầu hoặc bản vẽ khác. Chưa thực thi lại.");
                    }

                    switch (existing.Status)
                    {
                        case McpOperationStatus.Committed:
                        case McpOperationStatus.Partial:
                            return new McpBeginResult(McpBeginOutcome.Replay, existing, "Trả lại kết quả đã ghi trước đó (idempotent replay).");

                        case McpOperationStatus.Queued:
                        case McpOperationStatus.Running:
                        case McpOperationStatus.Submitted:
                            return new McpBeginResult(
                                McpBeginOutcome.InProgress,
                                existing,
                                $"Thao tác '{operationId}' đang ở trạng thái '{existing.Status}'. Hãy tra cứu /operation?id={operationId} thay vì gửi lại.");

                        case McpOperationStatus.UnknownCommit:
                            return new McpBeginResult(
                                McpBeginOutcome.RequiresReconcile,
                                existing,
                                $"Thao tác '{operationId}' trước đó bị quá hạn sau khi đã bắt đầu (unknown_commit). Cần kiểm tra bản vẽ trước khi quyết định chạy lại với operation_id mới.");

                        case McpOperationStatus.Refused:
                        case McpOperationStatus.Cancelled:
                        case McpOperationStatus.Failed:
                            // Chắc chắn chưa commit -> cho phép chạy lại với cùng ID và cập nhật bản ghi
                            existing.Status = McpOperationStatus.Queued;
                            existing.ErrorCode = null;
                            existing.ErrorMessage = null;
                            existing.UpdatedUtc = _utcNow();
                            return new McpBeginResult(McpBeginOutcome.Proceed, existing);
                    }
                }

                EvictForCapacityLocked();
                DateTime now = _utcNow();
                var rec = new McpOperationRecord
                {
                    OperationId = operationId,
                    Route = route,
                    DocumentKey = documentKey,
                    RequestHash = requestHash,
                    Status = McpOperationStatus.Queued,
                    CreatedUtc = now,
                    UpdatedUtc = now
                };
                _records[operationId] = rec;
                return new McpBeginResult(McpBeginOutcome.Proceed, rec);
            }
        }

        public void MarkRunning(string operationId, string? resolvedDocKey = null, long? revisionBefore = null)
        {
            lock (_lock)
            {
                if (_records.TryGetValue(operationId, out McpOperationRecord? rec))
                {
                    rec.Status = McpOperationStatus.Running;
                    if (!string.IsNullOrWhiteSpace(resolvedDocKey))
                        rec.DocumentKey = resolvedDocKey;
                    if (revisionBefore.HasValue)
                        rec.DocumentRevisionBefore = revisionBefore;
                    rec.UpdatedUtc = _utcNow();
                }
            }
        }

        public void MarkCompleted(
            string operationId,
            McpOperationStatus terminalStatus,
            object? resultPayload,
            bool? undoRecorded = null,
            long? revisionAfter = null,
            string? errorCode = null,
            string? errorMessage = null)
        {
            lock (_lock)
            {
                if (_records.TryGetValue(operationId, out McpOperationRecord? rec))
                {
                    rec.Status = terminalStatus;
                    rec.UpdatedUtc = _utcNow();
                    if (resultPayload != null)
                        rec.ResultJson = JsonSerializer.Serialize(resultPayload);
                    if (undoRecorded.HasValue)
                        rec.UndoRecorded = undoRecorded;
                    if (revisionAfter.HasValue)
                        rec.DocumentRevisionAfter = revisionAfter;
                    rec.ErrorCode = errorCode;
                    rec.ErrorMessage = errorMessage;
                }
            }
        }

        public void MarkUnknownCommit(string operationId, string reason)
        {
            lock (_lock)
            {
                if (_records.TryGetValue(operationId, out McpOperationRecord? rec))
                {
                    // Nếu thao tác thực tế đã kết thúc (Committed/Failed) trước khi timeout caller ghi đè, giữ nguyên kết quả thật!
                    if (rec.Status == McpOperationStatus.Committed ||
                        rec.Status == McpOperationStatus.Partial ||
                        rec.Status == McpOperationStatus.Failed ||
                        rec.Status == McpOperationStatus.Refused ||
                        rec.Status == McpOperationStatus.Cancelled)
                    {
                        return;
                    }
                    rec.Status = McpOperationStatus.UnknownCommit;
                    rec.ErrorCode = "timeout_unknown_commit";
                    rec.ErrorMessage = reason;
                    rec.UpdatedUtc = _utcNow();
                }
            }
        }

        public McpOperationRecord? TryGet(string operationId)
        {
            if (string.IsNullOrWhiteSpace(operationId)) return null;
            lock (_lock)
            {
                PruneExpiredLocked();
                return _records.TryGetValue(operationId, out McpOperationRecord? rec) ? rec : null;
            }
        }

        private void PruneExpiredLocked()
        {
            DateTime cutoff = _utcNow() - _ttl;
            var expired = _records.Values
                .Where(r => r.Status != McpOperationStatus.Running &&
                            r.Status != McpOperationStatus.Queued &&
                            r.UpdatedUtc < cutoff)
                .Select(r => r.OperationId)
                .ToList();
            foreach (string key in expired)
                _records.Remove(key);
        }

        private void EvictForCapacityLocked()
        {
            while (_records.Count >= _maxEntries)
            {
                McpOperationRecord? oldest = _records.Values
                    .Where(r => r.Status != McpOperationStatus.Running && r.Status != McpOperationStatus.Queued)
                    .OrderBy(r => r.UpdatedUtc)
                    .FirstOrDefault();
                if (oldest == null) break;
                _records.Remove(oldest.OperationId);
            }
        }

        internal static string CanonicalizeNode(JsonNode? node)
        {
            if (node == null) return "null";
            if (node is JsonObject obj)
            {
                var sb = new StringBuilder();
                sb.Append('{');
                bool first = true;
                foreach (var kv in obj.OrderBy(k => k.Key, StringComparer.Ordinal))
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(JsonSerializer.Serialize(kv.Key));
                    sb.Append(':');
                    sb.Append(CanonicalizeNode(kv.Value));
                }
                sb.Append('}');
                return sb.ToString();
            }
            if (node is JsonArray arr)
            {
                var sb = new StringBuilder();
                sb.Append('[');
                for (int i = 0; i < arr.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(CanonicalizeNode(arr[i]));
                }
                sb.Append(']');
                return sb.ToString();
            }
            return node.ToJsonString();
        }

        internal static string Sha256Hex(string text)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
    }

    public enum McpConfirmationState
    {
        Valid,
        Missing,
        Unknown,
        Expired,
        AlreadyUsed,
        WrongOperation,
        DocumentChanged,
        RequestChanged,
        StalePlan
    }

    public sealed record McpConfirmationCheck(McpConfirmationState State, string? Message)
    {
        public bool Ok => State == McpConfirmationState.Valid;
    }

    /// <summary>
    /// Kho mã xác nhận dry-run dùng một lần, gắn chặt 4 ràng buộc: operation + document + request + plan fingerprint.
    /// Không chấp nhận null planFingerprint để tránh bỏ qua kiểm tra biến động bản vẽ.
    /// </summary>
    public sealed class McpConfirmationStore
    {
        public static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(10);
        public static readonly string[] NonPlanFields =
            { "dry_run", "confirmation_token", "operation_id", "idempotency_key" };

        private sealed class Entry
        {
            public string Token = "";
            public string Operation = "";
            public string DocumentKey = "";
            public string RequestHash = "";
            public string PlanFingerprint = "";
            public DateTime ExpiresUtc;
            public bool Used;
        }

        private readonly object _lock = new();
        private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
        private readonly Func<DateTime> _utcNow;

        public McpConfirmationStore(Func<DateTime>? utcNow = null)
        {
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        public (string Token, DateTime ExpiresUtc) Issue(
            string operation,
            string documentKey,
            string requestHash,
            string planFingerprint,
            TimeSpan? ttl = null)
        {
            if (string.IsNullOrWhiteSpace(planFingerprint))
                throw new ArgumentException("planFingerprint là bắt buộc.", nameof(planFingerprint));

            string token = "t27-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            DateTime now = _utcNow();
            DateTime expires = now.Add(ttl ?? DefaultTtl);

            lock (_lock)
            {
                PruneExpiredLocked(now);
                _entries[token] = new Entry
                {
                    Token = token,
                    Operation = operation,
                    DocumentKey = documentKey,
                    RequestHash = requestHash,
                    PlanFingerprint = planFingerprint,
                    ExpiresUtc = expires,
                    Used = false
                };
            }

            return (token, expires);
        }

        public McpConfirmationCheck ValidateAndConsume(
            string? token,
            string operation,
            string documentKey,
            string requestHash,
            string planFingerprintNow)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                return new(McpConfirmationState.Missing,
                    "Thiếu confirmation_token. Hãy chạy dry_run=true trước để xem kế hoạch và nhận mã xác nhận. Chưa có thay đổi nào.");
            }
            if (string.IsNullOrWhiteSpace(planFingerprintNow))
            {
                return new(McpConfirmationState.StalePlan,
                    "Không tính được planFingerprint hiện tại; từ chối thực thi để bảo đảm an toàn.");
            }

            lock (_lock)
            {
                DateTime now = _utcNow();
                if (!_entries.TryGetValue(token.Trim(), out Entry? e))
                    return new(McpConfirmationState.Unknown, "Mã xác nhận không tồn tại hoặc đã bị hủy sau khởi động lại. Chưa có thay đổi nào.");
                if (e.Used)
                    return new(McpConfirmationState.AlreadyUsed, "Mã xác nhận này đã được sử dụng (chỉ dùng 1 lần). Hãy chạy lại dry_run=true.");
                if (now > e.ExpiresUtc)
                    return new(McpConfirmationState.Expired, "Mã xác nhận đã hết hạn. Hãy chạy lại dry_run=true để kiểm tra trạng thái mới nhất.");
                if (!string.Equals(e.Operation, operation, StringComparison.OrdinalIgnoreCase))
                    return new(McpConfirmationState.WrongOperation, $"Mã xác nhận cấp cho '{e.Operation}', không dùng được cho '{operation}'.");
                if (!string.Equals(e.DocumentKey, documentKey, StringComparison.OrdinalIgnoreCase))
                    return new(McpConfirmationState.DocumentChanged, "Bản vẽ mục tiêu đã thay đổi so với lúc dry_run. Chưa có thay đổi nào.");
                if (!string.Equals(e.RequestHash, requestHash, StringComparison.Ordinal))
                    return new(McpConfirmationState.RequestChanged, "Tham số yêu cầu khác với lúc dry_run. Hãy chạy lại dry_run=true.");
                if (!string.Equals(e.PlanFingerprint, planFingerprintNow, StringComparison.Ordinal))
                    return new(McpConfirmationState.StalePlan, "Bản vẽ đã bị chỉnh sửa sau bước dry_run (stale plan). Hãy chạy lại dry_run=true.");

                e.Used = true;
                return new(McpConfirmationState.Valid, null);
            }
        }

        private void PruneExpiredLocked(DateTime now)
        {
            foreach (string k in _entries.Where(kv => now > kv.Value.ExpiresUtc).Select(kv => kv.Key).ToList())
                _entries.Remove(k);
        }
    }
}
