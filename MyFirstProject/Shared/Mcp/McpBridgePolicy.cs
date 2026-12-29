// (C) Copyright 2026 by T27
// Chính sách bảo mật HTTP loopback, phân quyền theo (endpoint, action), giới hạn body & quản lý phiên cho MCP Bridge (P0)
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MyFirstProject.Shared.Mcp
{
    public enum McpAccessMode
    {
        /// <summary>Chỉ cho phép đọc dữ liệu và kiểm tra trạng thái.</summary>
        ReadOnly = 0,
        /// <summary>Cho phép đọc và ghi an toàn; chặn xóa hàng loạt, chạy AutoLISP tùy ý và Reload DLL.</summary>
        SafeWrite = 1,
        /// <summary>Cho phép toàn bộ thao tác (vẫn bắt buộc Pairing Token và ràng buộc đích bản vẽ).</summary>
        FullAccess = 2
    }

    public enum McpOperationRisk
    {
        Read = 0,
        SafeWrite = 1,
        Destructive = 2,
        CodeExecution = 3,
        Reload = 4
    }

    public sealed record McpAccessDecision(bool Allowed, int HttpStatus, string ErrorCode, string Message)
    {
        public static McpAccessDecision Ok() => new(true, 200, "", "");
        public static McpAccessDecision Deny(int httpStatus, string errorCode, string message) =>
            new(false, httpStatus, errorCode, message);
    }

    public sealed class McpSessionMetadata
    {
        public int Port { get; set; }
        public int Pid { get; set; }
        public string Token { get; set; } = "";
        public string BuildId { get; set; } = "";
        public string AssemblyVersion { get; set; } = "";
        public string AccessMode { get; set; } = "";
        public bool RequireDestructiveConfirmation { get; set; }
        public string StartedUtc { get; set; } = "";
    }

    public static class McpBridgePolicy
    {
        public const int DefaultMaxBodyBytes = 16 * 1024 * 1024; // 16 MiB
        public const string SessionDirName = "Civil3D_Tools_MCP";

        public static string GenerateSessionToken()
        {
            byte[] bytes = RandomNumberGenerator.GetBytes(32);
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        public static bool ValidateToken(string? providedToken, string? expectedToken)
        {
            if (string.IsNullOrWhiteSpace(providedToken) || string.IsNullOrWhiteSpace(expectedToken))
                return false;

            byte[] a = Encoding.UTF8.GetBytes(providedToken.Trim());
            byte[] b = Encoding.UTF8.GetBytes(expectedToken.Trim());
            if (a.Length != b.Length)
                return false;

            return CryptographicOperations.FixedTimeEquals(a, b);
        }

        public static string? ExtractTokenFromHeaders(string? authorizationHeader, string? customTokenHeader)
        {
            if (!string.IsNullOrWhiteSpace(authorizationHeader))
            {
                string trimmed = authorizationHeader.Trim();
                if (trimmed.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    return trimmed.Substring(7).Trim();
                }
            }
            if (!string.IsNullOrWhiteSpace(customTokenHeader))
            {
                return customTokenHeader.Trim();
            }
            return null;
        }

        /// <summary>
        /// Chỉ chấp nhận Host loopback đúng cổng và từ chối Origin từ trang web ngoài (chống DNS rebinding / CSRF).
        /// </summary>
        public static McpAccessDecision ValidateHostAndOrigin(string? hostHeader, string? originHeader, int activePort)
        {
            if (!string.IsNullOrWhiteSpace(hostHeader))
            {
                string h = hostHeader.Trim().ToLowerInvariant();
                bool okHost =
                    h == $"127.0.0.1:{activePort}" ||
                    h == $"localhost:{activePort}" ||
                    h == $"[::1]:{activePort}" ||
                    h == "127.0.0.1" ||
                    h == "localhost" ||
                    h == "[::1]";
                if (!okHost)
                {
                    return McpAccessDecision.Deny(
                        421,
                        "invalid_host",
                        $"Host header '{hostHeader}' không hợp lệ cho bridge loopback cổng {activePort}.");
                }
            }

            if (!string.IsNullOrWhiteSpace(originHeader))
            {
                if (!Uri.TryCreate(originHeader.Trim(), UriKind.Absolute, out Uri? uri))
                {
                    return McpAccessDecision.Deny(403, "invalid_origin", $"Origin header không hợp lệ: '{originHeader}'.");
                }
                string host = uri.DnsSafeHost.ToLowerInvariant();
                bool isLoopback = host == "127.0.0.1" || host == "localhost" || host == "::1" || host == "[::1]";
                if (!isLoopback)
                {
                    return McpAccessDecision.Deny(
                        403,
                        "forbidden_origin",
                        $"Từ chối Origin ngoài loopback '{originHeader}' để bảo vệ tiến trình AutoCAD.");
                }
            }

            return McpAccessDecision.Ok();
        }

        /// <summary>
        /// Phân loại mức độ tác động của từng cặp (endpoint, action) để áp dụng chế độ quyền chính xác.
        /// </summary>
        public static McpOperationRisk ClassifyRequest(
            string path,
            string? action,
            bool clearBeforeDraw = false,
            bool hasWriteSideEffect = false,
            bool dryRun = false)
        {
            string p = (path ?? "/").Trim().ToLowerInvariant();
            string act = (action ?? "").Trim().ToLowerInvariant();

            switch (p)
            {
                case "/health":
                case "/assistant/road-preview":
                case "/assistant/road-read":
                case "/assistant/context":
                case "/assistant/profile":
                case "/assistant/profile-catalog":
                case "/assistant/profile-redraw-preview":
                case "/assistant/profile-redraw-read":
                case "/status":
                case "/inspect":
                case "/operation":
                    return McpOperationRisk.Read;

                case "/clear":
                    return McpOperationRisk.Destructive;

                case "/lisp":
                    return McpOperationRisk.CodeExecution;

                case "/reload":
                    return McpOperationRisk.Reload;

                case "/draw":
                    return clearBeforeDraw ? McpOperationRisk.Destructive : McpOperationRisk.SafeWrite;

                case "/table":
                case "/assistant/road-apply":
                case "/assistant/profile-shift":
                case "/assistant/profile-redraw-apply":
                    return McpOperationRisk.SafeWrite;

                case "/export-pdf":
                    return McpOperationRisk.SafeWrite;

                case "/propsets":
                    return act switch
                    {
                        "" or "list_definitions" or "get_values" or "list_schedule_styles" or "list_schedule_tables" => McpOperationRisk.Read,
                        _ => McpOperationRisk.SafeWrite
                    };

                case "/manage":
                    if (act == "zoom_extents") return McpOperationRisk.Read;
                    if (act == "save") return McpOperationRisk.SafeWrite;
                    if (act.StartsWith("civil"))
                    {
                        string sub = act.Contains(':') ? act.Substring(act.IndexOf(':') + 1) : act.Replace("civil_", "").Replace("civil", "");
                        return ClassifyRequest("/civil", sub, clearBeforeDraw, hasWriteSideEffect, dryRun);
                    }
                    return McpOperationRisk.SafeWrite;

                case "/civil":
                    return act switch
                    {
                        "" or "inspect" or "summary" or "all" or "inspect_all"
                            or McpStationQuery.Action or "query_elevation" or "surface_elevation" or "query_surface_elevation"
                            or "list_property_sets" or "get_property_sets"
                            or "list_schedule_styles" or "list_schedule_tables"
                            or "list_subassembly_catalog" or McpMaterialAudit.Action => McpOperationRisk.Read,
                        "stake_report" or "alignment_report" or "export_stakes" or "stations" =>
                            hasWriteSideEffect ? McpOperationRisk.SafeWrite : McpOperationRisk.Read,
                        "check_surfaces" => hasWriteSideEffect ? McpOperationRisk.SafeWrite : McpOperationRisk.Read,
                        "style_impact" => (hasWriteSideEffect && !dryRun) ? McpOperationRisk.SafeWrite : McpOperationRisk.Read,
                        "export_cogo_csv" => McpOperationRisk.SafeWrite,
                        "apply_cogo_csv" or "corridor_split_region" or "corridor_merge_regions" =>
                            dryRun ? McpOperationRisk.Read : McpOperationRisk.SafeWrite,
                        "create_alignment" or "create_profile" or "add_pipe" => McpOperationRisk.SafeWrite,
                        "test_fl_dynamic_sync" => McpOperationRisk.Destructive,
                        _ => McpOperationRisk.SafeWrite
                    };

                case "/bulk":
                    return act switch
                    {
                        "summary" or "select_where" or "dimension_truth" => McpOperationRisk.Read,
                        "modify_where" or "layer_rename" or "layer_merge" =>
                            dryRun ? McpOperationRisk.Read : McpOperationRisk.SafeWrite,
                        _ => McpOperationRisk.SafeWrite
                    };

                default:
                    return McpOperationRisk.Destructive;
            }
        }

        // FullAccess của phiên không biến truy vấn kiểm tra thành thao tác ghi.
        internal static bool UseReadLock(McpAccessMode mode, McpOperationRisk risk, string path, bool strictRead) =>
            risk == McpOperationRisk.Read && (mode is McpAccessMode.ReadOnly or McpAccessMode.FullAccess) &&
            (path == "/status" || (path == "/civil" && strictRead));

        internal static bool AllowsSpecializedRead(McpAccessMode mode, bool readLocked) =>
            readLocked && (mode is McpAccessMode.ReadOnly or McpAccessMode.FullAccess);

        public static McpAccessDecision EvaluateAccess(McpAccessMode mode, McpOperationRisk risk, string routeLabel)
        {
            if (risk == McpOperationRisk.Read)
                return McpAccessDecision.Ok();

            if (mode == McpAccessMode.ReadOnly)
            {
                return McpAccessDecision.Deny(
                    403,
                    "policy_read_only",
                    $"MCP Bridge đang ở chế độ Chỉ đọc (ReadOnly); từ chối thao tác '{routeLabel}' ({risk}).");
            }

            if (mode == McpAccessMode.SafeWrite && risk != McpOperationRisk.SafeWrite)
            {
                return McpAccessDecision.Deny(
                    403,
                    "policy_safe_write_only",
                    $"MCP Bridge đang ở chế độ Ghi an toàn (SafeWrite); từ chối thao tác rủi ro cao '{routeLabel}' ({risk}). Đổi sang Toàn quyền trong Form AT_Khoi_Dong_Mcp_Bridge nếu bạn muốn cho phép.");
            }

            return McpAccessDecision.Ok();
        }

        public static async Task<(bool Ok, string Body, bool TooLarge)> ReadBodyWithLimitAsync(
            Stream inputStream,
            int maxBytes = DefaultMaxBodyBytes,
            CancellationToken cancellationToken = default)
        {
            using var ms = new MemoryStream();
            byte[] buffer = new byte[16384];
            int total = 0;

            while (true)
            {
                int read = await inputStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
                if (read <= 0) break;

                total += read;
                if (total > maxBytes)
                {
                    return (false, "", true);
                }
                ms.Write(buffer, 0, read);
            }

            return (true, Encoding.UTF8.GetString(ms.ToArray()), false);
        }

        public static string GetSessionFilePath(int port, string? baseLocalAppData = null)
        {
            string root = string.IsNullOrWhiteSpace(baseLocalAppData)
                ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                : baseLocalAppData;
            return Path.Combine(root, SessionDirName, $"bridge_session_{port}.json");
        }

        public static void WriteSessionFile(McpSessionMetadata metadata, string? baseLocalAppData = null)
        {
            string path = GetSessionFilePath(metadata.Port, baseLocalAppData);
            string json = JsonSerializer.Serialize(metadata, new JsonSerializerOptions { WriteIndented = true });
            McpFilePolicy.WriteTextAtomic(path, json, new UTF8Encoding(false));
        }

        // Gọi khi listener vẫn giữ cổng. Một DLL đã dừng hoặc bind thất bại không được dọn phiên khác.
        public static bool OwnsSessionFile(McpSessionMetadata owner, string? baseLocalAppData = null)
        {
            if (owner.Pid <= 0 || string.IsNullOrWhiteSpace(owner.StartedUtc) ||
                string.IsNullOrWhiteSpace(owner.BuildId)) return false;
            try
            {
                string path = GetSessionFilePath(owner.Port, baseLocalAppData);
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (stream.Length > 16384) return false;
                var current = JsonSerializer.Deserialize<McpSessionMetadata>(stream);
                return current != null && current.Port == owner.Port && current.Pid == owner.Pid &&
                    current.BuildId == owner.BuildId && current.StartedUtc == owner.StartedUtc &&
                    ValidateToken(current.Token, owner.Token);
            }
            catch (System.Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                return false;
            }
        }

        public static void DeleteOwnedSessionFileSafe(McpSessionMetadata owner, string? baseLocalAppData = null)
        {
            if (!OwnsSessionFile(owner, baseLocalAppData)) return;
            try { File.Delete(GetSessionFilePath(owner.Port, baseLocalAppData)); }
            catch (System.Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
