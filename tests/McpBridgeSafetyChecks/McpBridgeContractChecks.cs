// (C) Copyright 2026 by T27
// Kiểm thử hộp đen & hợp đồng biên cho McpBridgeContractCore và cấu trúc split Milestone M3
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MyFirstProject.Shared.Mcp;

internal static class McpBridgeContractChecks
{
    public static (int Passed, IReadOnlyList<string> Failures) RunAll()
    {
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

        Console.WriteLine("\n--- [12] McpBridgeContractCore & M3 Contracts ---");
        CheckCivilInspectOptionsAndEmptyPagination(Check);
        MaterialAuditChecks.Run(Check);
        StationQueryChecks.Run(Check);
        CheckSpecializedReads(Check);
        CheckHandleHexValidation(Check);
        CheckTableSpecAndCellClassification(Check);
        CheckPropertySetActionSpec(Check);
        CheckScheduleTableInsertSpec(Check);
        CheckLogRedaction(Check);
        CheckDocumentResolutionNonHijacking(Check);
        CheckM3BridgeSourceStructure(Check);

        return (passed, failures);
    }

    private static void CheckCivilInspectOptionsAndEmptyPagination(Action<bool, string> check)
    {
        foreach (var (rawPage, expectedPage) in new[] { (int.MinValue, 1), (-5, 1), (0, 1), (1, 1), (4, 4) })
        {
            var opt = McpBridgeContractCore.ParseCivilInspectOptions(false, "all", null, 500, rawPage, 50);
            check(opt.Page == expectedPage, $"ParseCivilInspectOptions clamp page {rawPage} -> {expectedPage}");
        }

        foreach (var (rawSize, expectedSize) in new[] { (-10, 1), (0, 1), (1, 1), (50, 50), (500, 500), (501, 500), (99999, 500) })
        {
            var opt = McpBridgeContractCore.ParseCivilInspectOptions(false, "all", null, 500, 1, rawSize);
            check(opt.PageSize == expectedSize, $"ParseCivilInspectOptions clamp pageSize {rawSize} -> {expectedSize}");
        }

        foreach (var (rawMax, expectedMax) in new[] { (-1, 1), (0, 1), (1, 1), (500, 500), (5000, 5000), (5001, 5000), (99999, 5000) })
        {
            var opt = McpBridgeContractCore.ParseCivilInspectOptions(false, "all", null, rawMax, 1, 50);
            check(opt.MaxItems == expectedMax, $"ParseCivilInspectOptions clamp maxItems {rawMax} -> {expectedMax}");
        }

        foreach (string? blankType in new[] { null, "", "   " })
        {
            var opt = McpBridgeContractCore.ParseCivilInspectOptions(true, blankType, "  Tuyen_1  ", 100, 1, 25);
            check(opt.SummaryOnly && opt.EntityType == "all" && opt.MatchAll &&
                  opt.TargetName == "Tuyen_1" &&
                  opt.WantAlignments && opt.WantSurfaces && opt.WantCorridors &&
                  opt.WantParcels && opt.WantPipeNetworks && opt.WantCogoPoints && opt.WantAssemblies,
                $"ParseCivilInspectOptions entityType='{(blankType == null ? "<null>" : blankType)}' mặc định 'all' và trim targetName");
        }

        var alignOpt = McpBridgeContractCore.ParseCivilInspectOptions(false, "  Alignments ", null, 10, 1, 10);
        check(alignOpt.EntityType == "alignments" && !alignOpt.MatchAll &&
              alignOpt.WantAlignments && !alignOpt.WantSurfaces && !alignOpt.WantCorridors &&
              !alignOpt.WantParcels && !alignOpt.WantPipeNetworks && !alignOpt.WantCogoPoints && !alignOpt.WantAssemblies &&
              alignOpt.TargetName == "",
            "ParseCivilInspectOptions chuẩn hóa entityType='alignments' chỉ bật WantAlignments");

        var typeFlags = new (string Type, Func<McpCivilInspectOptions, bool> Expected)[]
        {
            ("profile", o => o.WantAlignments),
            ("sample_lines", o => o.WantAlignments),
            ("surface", o => o.WantSurfaces),
            ("corridor", o => o.WantCorridors),
            ("parcel", o => o.WantParcels),
            ("pipe_network", o => o.WantPipeNetworks),
            ("cogo_point", o => o.WantCogoPoints),
            ("assembly", o => o.WantAssemblies),
        };
        foreach (var (type, pred) in typeFlags)
        {
            var opt = McpBridgeContractCore.ParseCivilInspectOptions(false, type, null, 10, 1, 10);
            check(pred(opt), $"ParseCivilInspectOptions nhận diện filter entityType='{type}'");
        }

        // Empty drawing pagination
        var clampedOpt = McpBridgeContractCore.ParseCivilInspectOptions(false, null, null, 500, page: 0, pageSize: 999);
        var emptySlice = McpPagingHelper.Slice(Array.Empty<string>(), (clampedOpt.Page - 1) * clampedOpt.PageSize, clampedOpt.PageSize);
        check(emptySlice.Total == 0 && emptySlice.Items.Count == 0 && !emptySlice.Truncated &&
              emptySlice.NextOffset == null && emptySlice.Offset == 0 && emptySlice.Limit == 500,
            "Empty drawing pagination qua McpPagingHelper trả 0 items, truncated=false, next_offset=null");

        var emptySummary = McpSpatialSummaryBuilder.Build(Array.Empty<McpEntitySummaryItem>());
        check(emptySummary.TotalEntities == 0 && emptySummary.EntitiesWithExtents == 0 &&
              emptySummary.Extents == null && emptySummary.SpatialGrid.Count == 0,
            "Empty drawing summary qua McpSpatialSummaryBuilder không lỗi và extents=null");
    }

    private static void CheckHandleHexValidation(Action<bool, string> check)
    {
        foreach (string? bad in new[]
        {
            null, "", "   ", "0", "0000", "0000000000000000",
            "12345678901234567", "ZZ", "1G", "12-34", "0x1A2F", "-1", "1A 2F"
        })
        {
            var res = McpBridgeContractCore.ValidateHandleHex(bad);
            check(!res.Ok && res.ErrorCode == "invalid_handle" && res.ParsedValue == 0,
                $"ValidateHandleHex từ chối '{(bad == null ? "<null>" : bad)}'");
        }

        var validCases = new (string Input, string Norm, long Value)[]
        {
            ("1", "1", 1L),
            ("1a2f", "1A2F", 0x1A2FL),
            ("  ff00  ", "FF00", 0xFF00L),
            ("ffffffffffffffff", "FFFFFFFFFFFFFFFF", -1L)
        };
        foreach (var (input, norm, expectedVal) in validCases)
        {
            var res = McpBridgeContractCore.ValidateHandleHex(input);
            check(res.Ok && res.ErrorCode == "" && res.NormalizedHandle == norm && res.ParsedValue == expectedVal,
                $"ValidateHandleHex chấp nhận '{input}' -> '{norm}'");
        }
    }

    private static void CheckTableSpecAndCellClassification(Action<bool, string> check)
    {
        check(McpBridgeContractCore.ClassifyTableCell(null) == McpTableCellKind.Blank &&
              McpBridgeContractCore.ClassifyTableCell("") == McpTableCellKind.Blank &&
              McpBridgeContractCore.ClassifyTableCell("   ") == McpTableCellKind.Blank &&
              McpBridgeContractCore.ClassifyTableCell("\t\r\n") == McpTableCellKind.Blank,
            "ClassifyTableCell nhận diện ô rỗng/khoảng trắng -> Blank");
        check(McpBridgeContractCore.ClassifyTableCell("=SUM(A1:A2)") == McpTableCellKind.Formula &&
              McpBridgeContractCore.ClassifyTableCell("=A1+B1") == McpTableCellKind.Formula,
            "ClassifyTableCell nhận diện công thức bắt đầu '=' (>1 ký tự) -> Formula");
        check(McpBridgeContractCore.ClassifyTableCell("123") == McpTableCellKind.Text &&
              McpBridgeContractCore.ClassifyTableCell("=") == McpTableCellKind.Text &&
              McpBridgeContractCore.ClassifyTableCell(" =SUM(A1)") == McpTableCellKind.Text,
            "ClassifyTableCell phân loại '123', '=', ' =SUM(A1)' -> Text");

        var empty1 = McpBridgeContractCore.ValidateTableRequestSpec(null, null, null, null, 3.5, 1.4);
        var empty2 = McpBridgeContractCore.ValidateTableRequestSpec("   ", Array.Empty<string>(), Array.Empty<IReadOnlyList<string>>(), null, 3.5, 1.4);
        check(!empty1.Ok && empty1.ErrorCode == "empty_table" && !empty2.Ok && empty2.ErrorCode == "empty_table",
            "ValidateTableRequestSpec từ chối bảng rỗng không title/headers/rows");

        var titleOnly = McpBridgeContractCore.ValidateTableRequestSpec("Tiêu đề", null, null, null, 3.5, 1.4);
        check(titleOnly.Ok && titleOnly.HasTitle && !titleOnly.HasHeader && titleOnly.RowCount == 1 && titleOnly.ColumnCount == 1,
            "ValidateTableRequestSpec chấp nhận title-only (1x1)");

        var headerOnly = McpBridgeContractCore.ValidateTableRequestSpec(null, new[] { "STT", "Tên" }, null, null, 3.5, 1.4);
        check(headerOnly.Ok && !headerOnly.HasTitle && headerOnly.HasHeader && headerOnly.RowCount == 1 && headerOnly.ColumnCount == 2,
            "ValidateTableRequestSpec chấp nhận header-only (1x2)");

        var rowsOnly = McpBridgeContractCore.ValidateTableRequestSpec("", null, new[] { new[] { "1", " ", "=A1" } }, null, 0.01, 0.01);
        check(rowsOnly.Ok && !rowsOnly.HasTitle && !rowsOnly.HasHeader &&
              rowsOnly.RowCount == 1 && rowsOnly.ColumnCount == 3 &&
              Math.Abs(rowsOnly.RowHeight - 0.1) < 1e-9 && Math.Abs(rowsOnly.TextHeight - 0.05) < 1e-9 &&
              rowsOnly.TextCellCount == 1 && rowsOnly.BlankCellCount == 1 && rowsOnly.FormulaCellCount == 1,
            "ValidateTableRequestSpec chấp nhận rows-only, clamp rowHeight>=0.1 & textHeight>=0.05, đếm Blank/Formula/Text");

        var nonFiniteHeights = McpBridgeContractCore.ValidateTableRequestSpec("T", null, null, null, double.NaN, double.PositiveInfinity);
        check(nonFiniteHeights.Ok && Math.Abs(nonFiniteHeights.RowHeight - 3.5) < 1e-9 && Math.Abs(nonFiniteHeights.TextHeight - 1.4) < 1e-9,
            "ValidateTableRequestSpec thay rowHeight/textHeight NaN/Infinity bằng mặc định 3.5 / 1.4");

        foreach (double badWidth in new[] { -1.0, -0.001, double.NaN, double.PositiveInfinity })
        {
            var badW = McpBridgeContractCore.ValidateTableRequestSpec("T", new[] { "A", "B" }, null, new[] { 10.0, badWidth }, 3.5, 1.4);
            check(!badW.Ok && badW.ErrorCode == "invalid_column_width",
                $"ValidateTableRequestSpec từ chối colWidth không hợp lệ ({badWidth})");
        }

        var mixed = McpBridgeContractCore.ValidateTableRequestSpec(
            "Bảng tổng hợp",
            new[] { "Cột 1", "" },
            new IReadOnlyList<string>[] { new[] { "123", " ", "=SUM(A2:A2)" }, new[] { "456" } },
            new[] { 25.0, 0.0 },
            5.0,
            2.0);
        check(mixed.Ok && mixed.RowCount == 4 && mixed.ColumnCount == 3 &&
              mixed.ColumnWidths.Count == 3 && Math.Abs(mixed.ColumnWidths[0] - 25.0) < 1e-9 &&
              mixed.ColumnWidths[1] >= 12.0 && mixed.ColumnWidths[2] >= 12.0 &&
              mixed.FormulaCellCount == 1 && mixed.BlankCellCount == 5 && mixed.TextCellCount == 4,
            "ValidateTableRequestSpec tính đúng số cột răng cưa, độ rộng cột và đếm Formula/Blank/Text");
    }

    private static void CheckPropertySetActionSpec(Action<bool, string> check)
    {
        foreach (string? badAct in new[] { null, "", "   ", "delete_all", "unknown_ps_action" })
        {
            var res = McpBridgeContractCore.ValidatePropertySetActionSpec(badAct, new[] { "1A" }, "PS", null, null, null, false);
            check(!res.Ok && res.ErrorCode == "invalid_action",
                $"ValidatePropertySetActionSpec từ chối action='{(badAct == null ? "<null>" : badAct)}'");
        }

        foreach (string readAct in new[] { " LIST_DEFINITIONS ", "get_values", "list_schedule_styles", "list_schedule_tables", "update_schedule_tables" })
        {
            var res = McpBridgeContractCore.ValidatePropertySetActionSpec(readAct, null, null, null, null, null, false);
            check(res.Ok && res.NormalizedValue == readAct.Trim().ToLowerInvariant(),
                $"ValidatePropertySetActionSpec chấp nhận action '{readAct.Trim()}'");
        }

        foreach (string writeAct in new[] { "attach", "set_values" })
        {
            var noPs = McpBridgeContractCore.ValidatePropertySetActionSpec(writeAct, new[] { "1A" }, "  ", null, null, null, false, hasPerHandleValues: true);
            check(!noPs.Ok && noPs.ErrorCode == "missing_property_set",
                $"ValidatePropertySetActionSpec {writeAct} thiếu propertySetName -> missing_property_set");

            var noTgt = McpBridgeContractCore.ValidatePropertySetActionSpec(writeAct, new[] { "   " }, "PS_A", null, null, null, false, hasPerHandleValues: false);
            check(!noTgt.Ok && noTgt.ErrorCode == "missing_targets",
                $"ValidatePropertySetActionSpec {writeAct} thiếu targets & per_handle_values -> missing_targets");

            var perHandle = McpBridgeContractCore.ValidatePropertySetActionSpec(writeAct, null, "PS_A", null, null, null, false, hasPerHandleValues: true);
            check(perHandle.Ok, $"ValidatePropertySetActionSpec {writeAct} chấp nhận per_handle_values khi handles/filters rỗng");

            check(McpBridgeContractCore.ValidatePropertySetActionSpec(writeAct, new[] { "1A" }, "PS_A", null, null, null, false).Ok &&
                  McpBridgeContractCore.ValidatePropertySetActionSpec(writeAct, null, "PS_A", "3DSOLID", null, null, false).Ok &&
                  McpBridgeContractCore.ValidatePropertySetActionSpec(writeAct, null, "PS_A", null, "04_BAO_BT", null, false).Ok &&
                  McpBridgeContractCore.ValidatePropertySetActionSpec(writeAct, null, "PS_A", null, null, "PS_FILTER", false).Ok &&
                  McpBridgeContractCore.ValidatePropertySetActionSpec(writeAct, null, "PS_A", null, null, null, true).Ok,
                $"ValidatePropertySetActionSpec {writeAct} chấp nhận từng loại bộ lọc đích độc lập");
        }

        var impNoSrc = McpBridgeContractCore.ValidatePropertySetActionSpec("import", null, null, null, null, null, false, hasImportSource: false, hasImportNames: true);
        check(!impNoSrc.Ok && impNoSrc.ErrorCode == "missing_import_source", "ValidatePropertySetActionSpec import thiếu source -> missing_import_source");

        var impNoNames = McpBridgeContractCore.ValidatePropertySetActionSpec("import", null, null, null, null, null, false, hasImportSource: true, hasImportNames: false);
        check(!impNoNames.Ok && impNoNames.ErrorCode == "missing_import_names", "ValidatePropertySetActionSpec import thiếu names -> missing_import_names");

        var impOk = McpBridgeContractCore.ValidatePropertySetActionSpec("import", null, null, null, null, null, false, hasImportSource: true, hasImportNames: true);
        check(impOk.Ok, "ValidatePropertySetActionSpec import hợp lệ không cần propertySetName");

        check(!McpBridgeContractCore.ValidatePropertySetActionSpec("insert_schedule_table", null, null, null, null, null, false).Ok &&
              McpBridgeContractCore.ValidatePropertySetActionSpec("insert_schedule_table", null, null, null, "01_TEXT", null, false).Ok,
            "ValidatePropertySetActionSpec insert_schedule_table kiểm tra target filter");
    }

    private static void CheckScheduleTableInsertSpec(Action<bool, string> check)
    {
        foreach (string? badStyle in new[] { null, "", "   " })
        {
            var res = McpBridgeContractCore.ValidateScheduleTableInsertSpec(badStyle, hasTargets: true);
            check(!res.Ok && res.ErrorCode == "missing_schedule_style",
                $"ValidateScheduleTableInsertSpec từ chối style='{(badStyle == null ? "<null>" : badStyle)}'");
        }

        var noTarget = McpBridgeContractCore.ValidateScheduleTableInsertSpec("Bang_Coc", hasTargets: false);
        check(!noTarget.Ok && noTarget.ErrorCode == "missing_targets",
            "ValidateScheduleTableInsertSpec từ chối khi hasTargets=false");

        var filterCases = new[]
        {
            McpBridgeContractCore.HasAnyTargetFilter(new[] { "1A" }, null, null, null, false),
            McpBridgeContractCore.HasAnyTargetFilter(null, "3DSOLID", null, null, false),
            McpBridgeContractCore.HasAnyTargetFilter(null, null, "04_BAO_BT", null, false),
            McpBridgeContractCore.HasAnyTargetFilter(null, null, null, "PS_A", false),
            McpBridgeContractCore.HasAnyTargetFilter(null, null, null, null, true)
        };
        check(filterCases.All(x => x), "HasAnyTargetFilter trả true cho mọi loại đích hợp lệ");
        check(!McpBridgeContractCore.HasAnyTargetFilter(new[] { "", "  " }, "", " ", null, false),
            "HasAnyTargetFilter trả false khi handles/filters rỗng");

        var ok = McpBridgeContractCore.ValidateScheduleTableInsertSpec("  Schedule_Coc  ", filterCases[0]);
        check(ok.Ok && ok.NormalizedValue == "Schedule_Coc",
            "ValidateScheduleTableInsertSpec chấp nhận style hợp lệ (trim) kèm targets");
    }

    private static void CheckLogRedaction(Action<bool, string> check)
    {
        check(McpBridgeContractCore.RedactSensitiveFieldsForLog(null) == "" &&
              McpBridgeContractCore.RedactSensitiveFieldsForLog("") == "",
            "RedactSensitiveFieldsForLog xử lý null/rỗng an toàn");

        string nestedJson = """
        {
          "action": "inspect",
          "document": "Road.dwg",
          "Authorization": "Bearer top-secret-jwt",
          "headers": {
            "x-mcp-token": "mcp-secret-1",
            "safe_header": "keep-me"
          },
          "items": [
            { "api_key": "sk-live-999", "handle": "1A2F" },
            { "TOKEN": "tok-abc-123", "count": 5 }
          ]
        }
        """;
        string redactedJson = McpBridgeContractCore.RedactSensitiveFieldsForLog(nestedJson);
        JsonNode? parsed = JsonNode.Parse(redactedJson);
        check(parsed != null &&
              !redactedJson.Contains("top-secret-jwt", StringComparison.Ordinal) &&
              !redactedJson.Contains("mcp-secret-1", StringComparison.Ordinal) &&
              !redactedJson.Contains("sk-live-999", StringComparison.Ordinal) &&
              !redactedJson.Contains("tok-abc-123", StringComparison.Ordinal) &&
              parsed["Authorization"]?.GetValue<string>() == "***REDACTED***" &&
              parsed["headers"]?["x-mcp-token"]?.GetValue<string>() == "***REDACTED***" &&
              parsed["items"]?[0]?["api_key"]?.GetValue<string>() == "***REDACTED***" &&
              parsed["items"]?[1]?["TOKEN"]?.GetValue<string>() == "***REDACTED***" &&
              parsed["action"]?.GetValue<string>() == "inspect" &&
              parsed["headers"]?["safe_header"]?.GetValue<string>() == "keep-me" &&
              parsed["items"]?[0]?["handle"]?.GetValue<string>() == "1A2F" &&
              parsed["items"]?[1]?["count"]?.GetValue<int>() == 5,
            "RedactSensitiveFieldsForLog che mọi field nhạy cảm lồng nhau và giữ nguyên field an toàn");

        string rawText = "ERR: x-mcp-token: tok_999, api_key='sk-key', token=abc123; route=/civil";
        string redactedText = McpBridgeContractCore.RedactSensitiveFieldsForLog(rawText);
        check(!redactedText.Contains("tok_999", StringComparison.Ordinal) &&
              !redactedText.Contains("sk-key", StringComparison.Ordinal) &&
              !redactedText.Contains("abc123", StringComparison.Ordinal) &&
              redactedText.Contains("route=/civil", StringComparison.Ordinal),
            "RedactSensitiveFieldsForLog fallback non-JSON che token/api_key/x-mcp-token đơn trị");

        string rawBearer = "ERR: Authorization: Bearer secret_val; route=/civil";
        string redactedBearer = McpBridgeContractCore.RedactSensitiveFieldsForLog(rawBearer);
        check(!redactedBearer.Contains("secret_val", StringComparison.Ordinal) &&
              redactedBearer.Contains("route=/civil", StringComparison.Ordinal),
            "RedactSensitiveFieldsForLog fallback non-JSON che Authorization: Bearer <token>");
    }

    private static void CheckDocumentResolutionNonHijacking(Action<bool, string> check)
    {
        var openDocs = new[]
        {
            new DocStub("Road.dwg", @"C:\ProjectA\Road.dwg"),
            new DocStub("Road.dwg", @"C:\ProjectB\Road.dwg"),
            new DocStub("BridgeMain.dwg", @"C:\ProjectA\BridgeMain.dwg")
        };

        var missing = McpNameResolver.Resolve(openDocs, d => d.Name, d => d.FullPath, "Missing.dwg",
            strictExactOnly: true, allowDefaultFirstWhenEmpty: false, entityKindLabel: "bản vẽ");
        check(!missing.Ok && missing.Status == McpResolveStatus.NotFound,
            "Document resolution: tên không tồn tại -> NotFound (không hijack)");

        var emptyNoDefault = McpNameResolver.Resolve(openDocs, d => d.Name, d => d.FullPath, "",
            strictExactOnly: true, allowDefaultFirstWhenEmpty: false, entityKindLabel: "bản vẽ");
        check(!emptyNoDefault.Ok && emptyNoDefault.Status == McpResolveStatus.NotFound,
            "Document resolution: chuỗi rỗng với allowDefaultFirstWhenEmpty=false -> NotFound");

        var ambiguous = McpNameResolver.Resolve(openDocs, d => d.Name, d => d.FullPath, "Road.dwg",
            strictExactOnly: true, allowDefaultFirstWhenEmpty: false, entityKindLabel: "bản vẽ");
        check(!ambiguous.Ok && ambiguous.Status == McpResolveStatus.Ambiguous && ambiguous.Candidates.Count == 2,
            "Document resolution: trùng basename -> Ambiguous (409)");

        var fullExact = McpNameResolver.Resolve(openDocs, d => d.Name, d => d.FullPath, @"C:\ProjectB\Road.dwg",
            strictExactOnly: true, allowDefaultFirstWhenEmpty: false, entityKindLabel: "bản vẽ");
        check(fullExact.Ok && fullExact.Status == McpResolveStatus.ExactMatch && fullExact.Value == openDocs[1],
            "Document resolution: fullPath giải quyết chính xác bản vẽ trùng tên");

        var strictSub = McpNameResolver.Resolve(openDocs, d => d.Name, d => d.FullPath, "Bridge",
            strictExactOnly: true, allowDefaultFirstWhenEmpty: false, entityKindLabel: "bản vẽ");
        check(!strictSub.Ok && strictSub.Status == McpResolveStatus.NotFound,
            "Document resolution: strictExactOnly=true chặn substring");

        string? root = FindRepoRoot();
        check(root != null, "Tìm thấy thư mục gốc repository cho kiểm tra hợp đồng nguồn");
        if (root == null) return;

        string entrySrc = File.ReadAllText(Path.Combine(root, "MyFirstProject", "Acad Tool", "38.AT_KhoiDongMcpBridge.cs"));
        string safetySrc = File.ReadAllText(Path.Combine(root, "MyFirstProject", "Acad Tool", "38.AT_McpBridge_SafetyAndDispatch.cs"));
        check(entrySrc.Contains("McpDocumentTracker.GetDocumentId", StringComparison.Ordinal) &&
              entrySrc.Contains("catch (FileNotFoundException", StringComparison.Ordinal) &&
              entrySrc.Contains("WriteErrorResponseAsync(ctx.Response, 404, \"not_found\"", StringComparison.Ordinal) &&
              (entrySrc.Contains("409,\r\n                    \"ambiguous_document\"", StringComparison.Ordinal) ||
               entrySrc.Contains("409,\n                    \"ambiguous_document\"", StringComparison.Ordinal)),
            "38.AT_KhoiDongMcpBridge.cs ánh xạ missing -> 404 và ambiguous -> 409 với document_id ưu tiên trước");
        check(entrySrc.Contains("[CommandMethod(\"AT_Khoi_Dong_Mcp_Bridge\")]", StringComparison.Ordinal) &&
              !entrySrc.Contains("[CommandMethod(\"AT_KhoiDong_Mcp_Bridge\")]", StringComparison.Ordinal),
            "38.AT_KhoiDongMcpBridge.cs giữ nguyên [CommandMethod(\"AT_Khoi_Dong_Mcp_Bridge\")]");
        check(safetySrc.Contains("409, \"document_changed\"", StringComparison.Ordinal) &&
              safetySrc.Contains("409, \"stale_revision\"", StringComparison.Ordinal) &&
              safetySrc.Contains("[\"nothing_ran\"] = true", StringComparison.Ordinal),
            "McpDocumentTracker.ValidateExpectations trả 409 document_changed/stale_revision kèm nothing_ran=true");

        check(safetySrc.Contains("opt.UseReadLock && !opt.IsMutation") &&
              safetySrc.Contains("doc.LockDocument(DocumentLockMode.Read,") &&
              entrySrc.Contains("UseReadLock = McpBridgePolicy.UseReadLock(") &&
              entrySrc.Contains("readLocked: dispatchOpt.UseReadLock && !dispatchOpt.IsMutation"),
            "Bridge truyền trạng thái khóa đọc cho truy vấn Civil, không dùng khi sửa");
        string runSlot = ExtractMethodBlock(safetySrc, "RunSlotAsync");
        string markTerm = ExtractMethodBlock(safetySrc, "MarkJournalTerminal");
        string getOp = ExtractMethodBlock(safetySrc, "HandleGetOperationAsync");
        check((runSlot.Contains("SanitizeDiagnosticForLog", StringComparison.Ordinal) ||
               markTerm.Contains("SanitizeDiagnosticForLog", StringComparison.Ordinal)) &&
              getOp.Contains("SanitizeDiagnosticForLog", StringComparison.Ordinal) &&
              Regex.Matches(runSlot + markTerm + getOp, @"\bSanitizeDiagnosticForLog\s*\(").Count >= 2,
            "38.AT_McpBridge_SafetyAndDispatch.cs gọi SanitizeDiagnosticForLog cho ErrorMessage / ResultJson trong RunSlotAsync/HandleGetOperationAsync");
    }

    private static void CheckSpecializedReads(Action<bool, string> check)
    {
        foreach (string action in new[] { "audit_subassembly_materials", "station_offset_convert" })
        {
            var risk = McpBridgePolicy.ClassifyRequest("/civil", action, false, false, false);
            check(risk == McpOperationRisk.Read, $"{action} luôn là thao tác đọc");
            foreach (var mode in new[] { McpAccessMode.ReadOnly, McpAccessMode.FullAccess })
            {
                bool locked = McpBridgePolicy.UseReadLock(mode, risk, "/civil", true);
                check(locked && McpBridgePolicy.AllowsSpecializedRead(mode, locked),
                    $"{mode} cho phép {action} dưới khóa đọc");
            }
        }
        check(!McpBridgePolicy.AllowsSpecializedRead(McpAccessMode.FullAccess, false) &&
              !McpBridgePolicy.AllowsSpecializedRead(McpAccessMode.SafeWrite, true) &&
              !McpBridgePolicy.AllowsSpecializedRead((McpAccessMode)99, true),
            "Không mở rộng quyền sang SafeWrite, chế độ lạ hay FullAccess thiếu khóa đọc");
        check(!McpBridgePolicy.UseReadLock(McpAccessMode.FullAccess, McpOperationRisk.SafeWrite, "/civil", true) &&
              !McpBridgePolicy.UseReadLock(McpAccessMode.FullAccess, McpOperationRisk.Read, "/civil", false) &&
              !McpBridgePolicy.UseReadLock(McpAccessMode.FullAccess, McpOperationRisk.Read, "/manage", true) &&
              McpBridgePolicy.UseReadLock(McpAccessMode.ReadOnly, McpOperationRisk.Read, "/status", false),
            "Chỉ dùng khóa đọc đúng phạm vi, bảo toàn khóa /status trong ReadOnly");
    }

    private static void CheckM3BridgeSourceStructure(Action<bool, string> check)
    {
        string? root = FindRepoRoot();
        check(root != null, "Xác định được repo root cho kiểm tra cấu trúc M3");
        if (root == null) return;

        string acadToolDir = Path.Combine(root, "MyFirstProject", "Acad Tool");
        string audit = File.ReadAllText(Path.Combine(acadToolDir, "38.AT_McpBridge_MaterialAudit.cs"));
        check(!Regex.IsMatch(audit, @"\.GetSectionSources\s*\(") && audit.Contains("line.GetSectionIds()") &&
              audit.Contains("SectionSourceType.Corridor") && audit.Contains("section.SourceId"),
            "Đọc nguồn từ mặt cắt đã tạo, không gọi API cập nhật nhóm gây eNotOpenForWrite");
        string civilSource = File.ReadAllText(Path.Combine(acadToolDir, "38.AT_McpBridge_CivilInspection.cs"));
        check(civilSource.Contains("McpBridgePolicy.AllowsSpecializedRead(CurrentAccessMode, readLocked)") &&
              civilSource.Contains("action is McpMaterialAudit.Action or McpStationQuery.Action") &&
              !civilSource.Contains("conversion && CurrentAccessMode != McpAccessMode.ReadOnly") &&
              !audit.Contains("CurrentAccessMode != McpAccessMode.ReadOnly") &&
              !Regex.IsMatch(audit, @"\bForWrite\b|\bUpgradeOpen\b|\.Rebuild\s*\("),
            "Cả hai truy vấn dùng chính sách đọc chung; kiểm tra vật liệu không nâng quyền, không rebuild");
        string[] expectedFiles =
        {
            "38.AT_KhoiDongMcpBridge.cs",
            "38.AT_McpBridge_StatusAndManage.cs",
            "38.AT_McpBridge_CivilInspection.cs",
            "38.AT_McpBridge_CivilInspectionHelpers.cs",
            "38.AT_McpBridge_CivilMutations.cs",
            "38.AT_McpBridge_DrawAndInspect.cs",
            "38.AT_McpBridge_JsonAndHttpHelpers.cs",
            "38.AT_McpBridge_NativeTable.cs",
            "38.AT_McpBridge_PropertySets.cs",
            "38.AT_McpBridge_ScheduleTables.cs",
            "38.AT_McpBridge_TableAndPropertySets.cs"
        };

        foreach (string file in expectedFiles)
        {
            string path = Path.Combine(acadToolDir, file);
            check(File.Exists(path), $"Tồn tại file M3: {file}");
        }

        string[] allBridgeFiles = Directory.GetFiles(acadToolDir, "38.AT_*.cs");
        check(allBridgeFiles.Length >= expectedFiles.Length, $"Phát hiện {allBridgeFiles.Length} file 38.AT_*.cs");
        foreach (string path in allBridgeFiles)
        {
            int lines = File.ReadLines(path).Count();
            check(lines <= 800, $"File {Path.GetFileName(path)} có {lines} dòng (<= 800)");
        }

        var requiredWirings = new (string File, string[] Tokens)[]
        {
            ("38.AT_McpBridge_CivilInspection.cs", new[] { "McpBridgeContractCore.ParseCivilInspectOptions" }),
            ("38.AT_McpBridge_NativeTable.cs", new[] { "McpBridgeContractCore.ValidateTableRequestSpec", "McpBridgeContractCore.ClassifyTableCell" }),
            ("38.AT_McpBridge_PropertySets.cs", new[] { "McpBridgeContractCore.ValidatePropertySetActionSpec" }),
            ("38.AT_McpBridge_ScheduleTables.cs", new[] { "McpBridgeContractCore.HasAnyTargetFilter", "McpBridgeContractCore.ValidateScheduleTableInsertSpec" }),
            ("38.AT_McpBridge_TableAndPropertySets.cs", new[] { "McpBridgeContractCore.ValidateHandleHex", "McpBridgeContractCore.HasAnyTargetFilter" }),
            ("38.AT_McpBridge_JsonAndHttpHelpers.cs", new[] { "McpBridgeContractCore.RedactSensitiveFieldsForLog" })
        };
        foreach (var (file, tokens) in requiredWirings)
        {
            string src = File.ReadAllText(Path.Combine(acadToolDir, file));
            foreach (string token in tokens)
                check(src.Contains(token, StringComparison.Ordinal), $"{file} gọi {token}");
        }
    }

    private static string? FindRepoRoot()
    {
        foreach (string seed in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            DirectoryInfo? dir = new(seed);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "MyFirstProject", "Acad Tool", "38.AT_KhoiDongMcpBridge.cs")))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }
        return null;
    }

    private static string ExtractMethodBlock(string source, string methodName)
    {
        var match = Regex.Match(
            source,
            $@"(?:private|public|internal|protected)\s+(?:static\s+)?[^\r\n;{{}}=]*?\b{Regex.Escape(methodName)}\s*\(");
        if (!match.Success) return "";
        int parenStart = match.Index + match.Length - 1;
        int pDepth = 0;
        int parenEnd = -1;
        for (int i = parenStart; i < source.Length; i++)
        {
            if (source[i] == '(') pDepth++;
            else if (source[i] == ')' && --pDepth == 0) { parenEnd = i; break; }
        }
        if (parenEnd < 0) return "";
        int braceStart = source.IndexOf('{', parenEnd);
        if (braceStart < 0) return "";
        int depth = 0;
        for (int i = braceStart; i < source.Length; i++)
        {
            if (source[i] == '{') depth++;
            else if (source[i] == '}' && --depth == 0)
                return source.Substring(match.Index, i - match.Index + 1);
        }
        return "";
    }

    private sealed record DocStub(string Name, string FullPath);
}
