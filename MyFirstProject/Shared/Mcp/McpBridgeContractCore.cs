// (C) Copyright 2026 by T27
// Lõi hợp đồng thuần .NET cho MCP Bridge (Workstream 3): chuẩn hóa tham số, validate table/handle/propsets/schedule và redaction log.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MyFirstProject.Shared.Mcp;

public enum McpTableCellKind
{
    Blank = 0,
    Formula = 1,
    Text = 2
}

public sealed record McpCivilInspectOptions(
    bool SummaryOnly,
    string EntityType,
    string TargetName,
    int MaxItems,
    int Page,
    int PageSize)
{
    public bool MatchAll => string.IsNullOrWhiteSpace(EntityType) || EntityType == "all";
    public bool WantAlignments => MatchAll || EntityType.Contains("align", StringComparison.Ordinal) || EntityType.Contains("profile", StringComparison.Ordinal) || EntityType.Contains("sample", StringComparison.Ordinal);
    public bool WantSurfaces => MatchAll || EntityType.Contains("surf", StringComparison.Ordinal);
    public bool WantCorridors => MatchAll || EntityType.Contains("corr", StringComparison.Ordinal);
    public bool WantParcels => MatchAll || EntityType.Contains("parcel", StringComparison.Ordinal);
    public bool WantPipeNetworks => MatchAll || EntityType.Contains("pipe", StringComparison.Ordinal) || EntityType.Contains("net", StringComparison.Ordinal);
    public bool WantCogoPoints => MatchAll || EntityType.Contains("cogo", StringComparison.Ordinal) || EntityType.Contains("point", StringComparison.Ordinal);
    public bool WantAssemblies => MatchAll || EntityType.Contains("assemb", StringComparison.Ordinal);
}

public sealed record McpTableSpecValidationResult(
    bool Ok,
    string ErrorCode,
    string? ErrorMessage,
    bool HasTitle,
    bool HasHeader,
    int RowCount,
    int ColumnCount,
    double RowHeight,
    double TextHeight,
    IReadOnlyList<double> ColumnWidths,
    int FormulaCellCount,
    int BlankCellCount,
    int TextCellCount);

public sealed record McpHandleValidationResult(
    bool Ok,
    string ErrorCode,
    string? ErrorMessage,
    string NormalizedHandle,
    long ParsedValue);

public sealed record McpContractValidationResult(
    bool Ok,
    string ErrorCode,
    string? ErrorMessage,
    string NormalizedValue = "");

public static class McpBridgeContractCore
{
    private static readonly HashSet<string> SensitiveLogFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "authorization",
        "x-mcp-token",
        "api_key",
        "token"
    };

    private static readonly Regex SensitivePairRegex = new(
        @"(?i)([""']?\b(?:authorization|x-mcp-token|api_key|token)\b[""']?\s*[:=]\s*)(?:(?:bearer|basic)[ \t]+)?(""[^""]*""|'[^']*'|[^\s,;}\]]+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static McpCivilInspectOptions ParseCivilInspectOptions(
        bool summaryOnly,
        string? entityType,
        string? targetName,
        int maxItems,
        int page,
        int pageSize)
    {
        string normType = string.IsNullOrWhiteSpace(entityType)
            ? "all"
            : entityType.Trim().ToLowerInvariant();
        string normTarget = (targetName ?? "").Trim();
        int clampedMaxItems = Math.Clamp(maxItems, 1, 5000);
        int clampedPage = Math.Max(1, page);
        int clampedPageSize = Math.Clamp(pageSize, 1, 500);

        return new McpCivilInspectOptions(
            summaryOnly,
            normType,
            normTarget,
            clampedMaxItems,
            clampedPage,
            clampedPageSize);
    }

    public static McpTableCellKind ClassifyTableCell(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return McpTableCellKind.Blank;
        if (text.Length > 1 && text[0] == '=')
            return McpTableCellKind.Formula;
        return McpTableCellKind.Text;
    }

    public static McpTableSpecValidationResult ValidateTableRequestSpec(
        string? title,
        IReadOnlyList<string>? headers,
        IReadOnlyList<IReadOnlyList<string>>? rows,
        IReadOnlyList<double>? colWidths,
        double rowHeight,
        double textHeight)
    {
        IReadOnlyList<string> safeHeaders = headers ?? Array.Empty<string>();
        IReadOnlyList<IReadOnlyList<string>> safeRows = rows ?? Array.Empty<IReadOnlyList<string>>();
        IReadOnlyList<double> safeColWidths = colWidths ?? Array.Empty<double>();

        double normRowH = double.IsFinite(rowHeight) ? Math.Max(0.1, rowHeight) : 3.5;
        double normTxtH = double.IsFinite(textHeight) ? Math.Max(0.05, textHeight) : 1.4;

        bool hasTitle = !string.IsNullOrWhiteSpace(title);
        bool hasHeader = safeHeaders.Count > 0;
        int nRows = (hasTitle ? 1 : 0) + (hasHeader ? 1 : 0) + safeRows.Count;
        if (nRows == 0)
            return FailTable("empty_table", "Bảng không có dữ liệu (cần ít nhất title, headers hoặc rows).", normRowH, normTxtH);

        int maxRowCols = 0;
        for (int i = 0; i < safeRows.Count; i++)
        {
            int len = safeRows[i]?.Count ?? 0;
            if (len > maxRowCols) maxRowCols = len;
        }
        int nCols = Math.Max(1, Math.Max(safeHeaders.Count, maxRowCols));

        for (int i = 0; i < safeColWidths.Count; i++)
        {
            double w = safeColWidths[i];
            if (!double.IsFinite(w) || w < 0.0)
                return FailTable("invalid_column_width", $"Độ rộng cột thứ {i} không hợp lệ ({w}).", normRowH, normTxtH);
        }

        var resolvedWidths = ResolveColumnWidths(nCols, safeHeaders, safeRows, safeColWidths, normTxtH);
        CountCellKinds(title, hasTitle, safeHeaders, safeRows, nCols, out int formulaCnt, out int blankCnt, out int textCnt);

        return new McpTableSpecValidationResult(
            true,
            "",
            null,
            hasTitle,
            hasHeader,
            nRows,
            nCols,
            normRowH,
            normTxtH,
            resolvedWidths,
            formulaCnt,
            blankCnt,
            textCnt);
    }

    public static McpHandleValidationResult ValidateHandleHex(string? handle)
    {
        if (string.IsNullOrWhiteSpace(handle))
            return new(false, "invalid_handle", "Handle không được để trống.", "", 0);

        string trimmed = handle.Trim();
        if (trimmed.Length < 1 || trimmed.Length > 16)
            return new(false, "invalid_handle", $"Handle '{handle}' phải dài từ 1 đến 16 ký tự hex.", "", 0);

        for (int i = 0; i < trimmed.Length; i++)
        {
            char ch = trimmed[i];
            bool isHex = (ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F');
            if (!isHex)
                return new(false, "invalid_handle", $"Handle '{handle}' chứa ký tự không phải hex.", "", 0);
        }

        if (!ulong.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong uval) || uval == 0)
            return new(false, "invalid_handle", $"Handle '{handle}' không hợp lệ (giá trị bằng 0).", "", 0);

        return new(true, "", null, trimmed.ToUpperInvariant(), unchecked((long)uval));
    }

    public static bool HasAnyTargetFilter(
        IReadOnlyList<string>? handles,
        string? entityType,
        string? layer,
        string? filterPropertySet,
        bool allModelSpace)
    {
        bool hasHandles = handles != null && handles.Any(h => !string.IsNullOrWhiteSpace(h));
        return hasHandles
            || !string.IsNullOrWhiteSpace(entityType)
            || !string.IsNullOrWhiteSpace(layer)
            || !string.IsNullOrWhiteSpace(filterPropertySet)
            || allModelSpace;
    }

    public static McpContractValidationResult ValidatePropertySetActionSpec(
        string? action,
        IReadOnlyList<string>? handles,
        string? propertySetName,
        string? entityType,
        string? layer,
        string? filterPropertySet,
        bool allModelSpace,
        bool hasPerHandleValues = false,
        bool hasImportSource = false,
        bool hasImportNames = false)
    {
        string act = (action ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(act))
            return new(false, "invalid_action", "Thiếu 'action' cho Property Set.");

        bool hasTargets = HasAnyTargetFilter(handles, entityType, layer, filterPropertySet, allModelSpace);

        switch (act)
        {
            case "list_definitions":
            case "get_values":
            case "list_schedule_styles":
            case "list_schedule_tables":
            case "update_schedule_tables":
                return new(true, "", null, act);

            case "attach":
            case "set_values":
                if (string.IsNullOrWhiteSpace(propertySetName))
                    return new(false, "missing_property_set", "Thiếu 'property_set' (tên định nghĩa Property Set cần gắn).");
                if (!hasTargets && !hasPerHandleValues)
                    return new(false, "missing_targets", "Không có đối tượng đích: cần 'handles', 'per_handle_values' hoặc bộ lọc 'entity_type'/'layer'.");
                return new(true, "", null, act);

            case "import":
                if (!hasImportSource)
                    return new(false, "missing_import_source", "Cần 'source_document' (tên bản vẽ đang mở) hoặc 'source_file' (đường dẫn .dwg).");
                if (!hasImportNames)
                    return new(false, "missing_import_names", "Cần 'property_set_names' và/hoặc 'schedule_style_names' để chép.");
                return new(true, "", null, act);

            case "insert_schedule_table":
                if (!hasTargets)
                    return new(false, "missing_targets", "Không có đối tượng đưa vào bảng: cần 'handles' hoặc bộ lọc 'entity_type'/'layer'/'property_set'.");
                return new(true, "", null, act);

            default:
                return new(false, "invalid_action",
                    $"Action không hợp lệ: '{act}'. Hỗ trợ: list_definitions, get_values, attach, set_values, import, list_schedule_styles, list_schedule_tables, insert_schedule_table, update_schedule_tables.");
        }
    }

    public static McpContractValidationResult ValidateScheduleTableInsertSpec(string? styleName, bool hasTargets)
    {
        if (string.IsNullOrWhiteSpace(styleName))
            return new(false, "missing_schedule_style", "Thiếu 'style' (tên kiểu bảng Schedule).");
        if (!hasTargets)
            return new(false, "missing_targets", "Không có đối tượng đưa vào bảng: cần 'handles' hoặc bộ lọc 'entity_type'/'layer'/'property_set'.");
        return new(true, "", null, styleName.Trim());
    }

    public static string RedactSensitiveFieldsForLog(string? rawJson)
    {
        if (string.IsNullOrEmpty(rawJson))
            return rawJson ?? "";

        try
        {
            JsonNode? root = JsonNode.Parse(rawJson);
            if (root != null)
            {
                RedactJsonNode(root);
                return root.ToJsonString();
            }
        }
        catch
        {
            // Fallback cho chuỗi log không phải JSON hợp lệ
        }

        return SensitivePairRegex.Replace(rawJson, "$1\"***REDACTED***\"");
    }

    private static void RedactJsonNode(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            var keys = obj.Select(kv => kv.Key).ToList();
            foreach (string key in keys)
            {
                if (SensitiveLogFields.Contains(key))
                    obj[key] = "***REDACTED***";
                else
                    RedactJsonNode(obj[key]);
            }
        }
        else if (node is JsonArray arr)
        {
            for (int i = 0; i < arr.Count; i++)
                RedactJsonNode(arr[i]);
        }
    }

    private static List<double> ResolveColumnWidths(
        int nCols,
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows,
        IReadOnlyList<double> colWidths,
        double txtH)
    {
        var widths = new List<double>(nCols);
        for (int c = 0; c < nCols; c++)
        {
            if (c < colWidths.Count && colWidths[c] > 0.0)
            {
                widths.Add(colWidths[c]);
                continue;
            }

            int maxLen = c < headers.Count && headers[c] != null ? headers[c].Length : 0;
            for (int r = 0; r < rows.Count; r++)
            {
                IReadOnlyList<string>? row = rows[r];
                if (row != null && c < row.Count && row[c] != null && !row[c].StartsWith('='))
                    maxLen = Math.Max(maxLen, row[c].Length);
            }
            widths.Add(Math.Max(txtH * 6.0, maxLen * txtH * 0.85 + txtH * 2.5));
        }
        return widths;
    }

    private static void CountCellKinds(
        string? title,
        bool hasTitle,
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows,
        int nCols,
        out int formulaCount,
        out int blankCount,
        out int textCount)
    {
        int fCount = 0;
        int bCount = 0;
        int tCount = 0;

        void Tally(string? val)
        {
            switch (ClassifyTableCell(val))
            {
                case McpTableCellKind.Formula: fCount++; break;
                case McpTableCellKind.Blank: bCount++; break;
                default: tCount++; break;
            }
        }

        if (hasTitle) Tally(title);
        if (headers.Count > 0)
        {
            for (int c = 0; c < nCols; c++)
                Tally(c < headers.Count ? headers[c] : "");
        }
        for (int r = 0; r < rows.Count; r++)
        {
            IReadOnlyList<string>? row = rows[r];
            for (int c = 0; c < nCols; c++)
                Tally(row != null && c < row.Count ? row[c] : "");
        }

        formulaCount = fCount;
        blankCount = bCount;
        textCount = tCount;
    }

    private static McpTableSpecValidationResult FailTable(string code, string msg, double rowH, double txtH) =>
        new(false, code, msg, false, false, 0, 0, rowH, txtH, Array.Empty<double>(), 0, 0, 0);
}
