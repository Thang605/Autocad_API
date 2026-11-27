// (C) Copyright 2026 by T27
// Lõi thuần C# cho Gói 3: xuất/nhập COGO Points CSV an toàn (RFC 4180, SHA-256 snapshot, diff plan)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace MyFirstProject.Shared.Mcp;

public sealed record McpCogoPointRow(
    [property: JsonPropertyName("point_number")] uint PointNumber, [property: JsonPropertyName("easting")] double Easting,
    [property: JsonPropertyName("northing")] double Northing, [property: JsonPropertyName("elevation")] double Elevation,
    [property: JsonPropertyName("raw_description")] string RawDescription = "", [property: JsonPropertyName("point_name")] string PointName = "",
    [property: JsonPropertyName("handle")] string Handle = "")
{ public McpCogoPointRow() : this(0, 0, 0, 0) { } }

public sealed record McpCogoCsvMetadata(
    [property: JsonPropertyName("units")] string Units = "", [property: JsonPropertyName("document_id")] string DocumentId = "",
    [property: JsonPropertyName("source_hash")] string SourceHash = "", [property: JsonPropertyName("group_name")] string GroupName = "",
    [property: JsonPropertyName("exported_utc")] string ExportedUtc = "")
{ public McpCogoCsvMetadata() : this("", "", "", "", "") { } }

public sealed class McpCogoCsvParseResult
{
    [JsonPropertyName("ok")] public bool Ok { get; init; } [JsonPropertyName("error_code")] public string ErrorCode { get; init; } = ""; [JsonPropertyName("error_message")] public string? ErrorMessage { get; init; }
    [JsonPropertyName("rows")] public List<McpCogoPointRow> Rows { get; init; } = new(); [JsonPropertyName("metadata")] public McpCogoCsvMetadata Metadata { get; init; } = new();
}

public sealed class McpCogoDiffItem
{
    [JsonPropertyName("action")] public string Action { get; init; } = "unchanged"; [JsonPropertyName("point_number")] public uint PointNumber { get; init; } [JsonPropertyName("handle")] public string Handle { get; init; } = "";
    [JsonPropertyName("old_easting")] public double? OldEasting { get; init; } [JsonPropertyName("old_northing")] public double? OldNorthing { get; init; } [JsonPropertyName("old_elevation")] public double? OldElevation { get; init; }
    [JsonPropertyName("old_raw_description")] public string? OldRawDescription { get; init; } [JsonPropertyName("old_point_name")] public string? OldPointName { get; init; }
    [JsonPropertyName("new_easting")] public double NewEasting { get; init; } [JsonPropertyName("new_northing")] public double NewNorthing { get; init; } [JsonPropertyName("new_elevation")] public double NewElevation { get; init; }
    [JsonPropertyName("new_raw_description")] public string NewRawDescription { get; init; } = ""; [JsonPropertyName("new_point_name")] public string NewPointName { get; init; } = "";
    [JsonPropertyName("changed_fields")] public List<string> ChangedFields { get; init; } = new();
}

public sealed class McpCogoDiffPlan
{
    [JsonPropertyName("ok")] public bool Ok { get; init; } [JsonPropertyName("error_code")] public string ErrorCode { get; init; } = ""; [JsonPropertyName("error_message")] public string? ErrorMessage { get; init; }
    [JsonPropertyName("units")] public string Units { get; init; } = ""; [JsonPropertyName("document_id")] public string DocumentId { get; init; } = ""; [JsonPropertyName("source_hash")] public string SourceHash { get; init; } = "";
    [JsonPropertyName("update_count")] public int UpdateCount { get; init; } [JsonPropertyName("create_count")] public int CreateCount { get; init; } [JsonPropertyName("unchanged_count")] public int UnchangedCount { get; init; }
    [JsonPropertyName("plan_fingerprint")] public string PlanFingerprint { get; init; } = ""; [JsonPropertyName("items")] public List<McpCogoDiffItem> Items { get; init; } = new();
}

public static class McpCogoCsvCore
{
    private const string StandardHeader = "PointNumber,Easting,Northing,Elevation,RawDescription,PointName,Handle";
    private static readonly string[] ColumnNames = { "PointNumber", "Easting", "Northing", "Elevation", "RawDescription", "PointName", "Handle" };
    private static readonly NumberFormatInfo DecimalCommaFormat = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    public static string ComputeSnapshotHash(IReadOnlyList<McpCogoPointRow> rows, string units, string documentId)
    {
        var sb = new StringBuilder().Append((units ?? "").Trim()).Append('|').Append((documentId ?? "").Trim());
        if (rows != null)
            foreach (McpCogoPointRow r in rows.Where(x => x != null).OrderBy(x => x.PointNumber)
                .ThenBy(x => x.Handle ?? "", StringComparer.Ordinal).ThenBy(x => x.RawDescription ?? "", StringComparer.Ordinal))
            {
                string d = r.RawDescription ?? "", n = r.PointName ?? "", h = r.Handle ?? "";
                sb.Append('\n').Append(r.PointNumber).Append('|').Append(FmtNum(r.Easting, "F6")).Append('|').Append(FmtNum(r.Northing, "F6"))
                  .Append('|').Append(FmtNum(r.Elevation, "F6")).Append('|').Append(d.Length).Append(':').Append(d)
                  .Append('|').Append(n.Length).Append(':').Append(n).Append('|').Append(h.Length).Append(':').Append(h);
            }
        return Sha256HexLower(sb.ToString());
    }

    public static string FormatCsv(IReadOnlyList<McpCogoPointRow> rows, McpCogoCsvMetadata meta)
    {
        McpCogoCsvMetadata m = meta ?? new McpCogoCsvMetadata();
        var sb = new StringBuilder()
            .Append("# units=").Append(SanitizeMeta(m.Units)).Append(";doc_id=").Append(SanitizeMeta(m.DocumentId))
            .Append(";source_hash=").Append(SanitizeMeta(m.SourceHash)).Append(";group=").Append(SanitizeMeta(m.GroupName))
            .Append(";exported_utc=").Append(SanitizeMeta(m.ExportedUtc)).Append("\r\n").Append(StandardHeader).Append("\r\n");
        if (rows != null)
            foreach (McpCogoPointRow r in rows.Where(x => x != null).OrderBy(x => x.PointNumber))
                sb.Append(r.PointNumber.ToString(CultureInfo.InvariantCulture)).Append(',').Append(FmtNum(r.Easting, "0.######"))
                  .Append(',').Append(FmtNum(r.Northing, "0.######")).Append(',').Append(FmtNum(r.Elevation, "0.######"))
                  .Append(',').Append(McpFilePolicy.EscapeCsvCell(r.RawDescription)).Append(',')
                  .Append(McpFilePolicy.EscapeCsvCell(r.PointName)).Append(',').Append(McpFilePolicy.EscapeCsvCell(r.Handle)).Append("\r\n");
        return sb.ToString();
    }

    public static McpCogoCsvParseResult ParseCsv(string csvText, bool decimalComma = false, bool rejectFormulaInjection = true)
    {
        if (string.IsNullOrEmpty(csvText)) return FailParse("empty_csv", "Nội dung CSV trống.", new());
        string text = csvText[0] == '\uFEFF' ? csvText.Substring(1) : csvText;
        int pos = ReadLeadingMetadata(text, out McpCogoCsvMetadata meta);
        if (pos >= text.Length) return FailParse("empty_csv", "Không tìm thấy dòng tiêu đề cột trong file CSV.", meta);
        if (!TryReadRfc4180Records(text, pos, DetectDelimiter(text, pos, decimalComma), out List<List<string>> records, out string? parseErr))
            return FailParse("malformed_csv", parseErr ?? "Định dạng CSV không hợp lệ theo RFC 4180.", meta);
        if (records.Count == 0) return FailParse("empty_csv", "Không tìm thấy dòng tiêu đề cột trong file CSV.", meta);
        if (!TryMapColumns(records[0], out int[] cols, out string? colErrCode, out string? colErrMsg))
            return FailParse(colErrCode!, colErrMsg!, meta);

        var rows = new List<McpCogoPointRow>(Math.Max(0, records.Count - 1));
        var seen = new HashSet<uint>();
        int expectedCols = records[0].Count;
        for (int r = 1; r < records.Count; r++)
        {
            List<string> f = records[r]; int rowNum = r + 1;
            if (f.Count != expectedCols) return FailParse("column_count_mismatch", $"Dòng {rowNum}: số cột ({f.Count}) không khớp header ({expectedCols}).", meta);
            if (!uint.TryParse(f[cols[0]].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out uint ptNum) || ptNum < 1)
                return FailParse("invalid_point_number", $"Dòng {rowNum}: PointNumber '{f[cols[0]]}' phải >= 1.", meta);
            if (!seen.Add(ptNum)) return FailParse("duplicate_point_number", $"Dòng {rowNum}: trùng PointNumber {ptNum} trong file CSV.", meta);
            if (!TryParseCoord(f[cols[1]], decimalComma, out double east) || !TryParseCoord(f[cols[2]], decimalComma, out double north) || !TryParseCoord(f[cols[3]], decimalComma, out double elev))
                return FailParse("invalid_coordinate", $"Dòng {rowNum} (điểm {ptNum}): tọa độ không hợp lệ hoặc không hữu hạn.", meta);
            string rawDesc = cols[4] >= 0 ? f[cols[4]] : "", ptName = cols[5] >= 0 ? f[cols[5]] : "", handle = cols[6] >= 0 ? f[cols[6]].Trim() : "";
            if (rejectFormulaInjection && (IsDangerousFormula(rawDesc) || IsDangerousFormula(ptName)))
                return FailParse("formula_injection", $"Dòng {rowNum} (điểm {ptNum}): phát hiện ký tự công thức CSV nguy hiểm.", meta);
            rows.Add(new McpCogoPointRow(ptNum, east, north, elev, rawDesc, ptName, handle));
        }
        return new McpCogoCsvParseResult { Ok = true, Rows = rows, Metadata = meta };
    }

    public static McpCogoDiffPlan BuildDiffPlan(
        IReadOnlyList<McpCogoPointRow> currentPoints, IReadOnlyList<McpCogoPointRow> incomingRows,
        string currentUnits, string currentDocId, string? expectedUnits = null,
        string? expectedSourceHash = null, bool allowCreate = true, double coordTolerance = 1e-4)
    {
        string normUnits = (currentUnits ?? "").Trim(), normDocId = (currentDocId ?? "").Trim();
        IReadOnlyList<McpCogoPointRow> curList = currentPoints ?? Array.Empty<McpCogoPointRow>(), incList = incomingRows ?? Array.Empty<McpCogoPointRow>();
        string currentHash = ComputeSnapshotHash(curList, normUnits, normDocId);
        if (!string.IsNullOrWhiteSpace(expectedUnits) && !string.Equals(expectedUnits.Trim(), normUnits, StringComparison.OrdinalIgnoreCase))
            return FailPlan("units_mismatch", $"Đơn vị bản vẽ ('{normUnits}') không khớp kỳ vọng ('{expectedUnits.Trim()}').", normUnits, normDocId, currentHash);
        if (!string.IsNullOrWhiteSpace(expectedSourceHash) && !string.Equals(expectedSourceHash.Trim(), currentHash, StringComparison.OrdinalIgnoreCase))
            return FailPlan("stale_source_hash", "Dữ liệu COGO Points đã thay đổi so với snapshot (source_hash không khớp).", normUnits, normDocId, currentHash);
        var seen = new HashSet<uint>();
        foreach (McpCogoPointRow r in incList)
        {
            if (r == null || r.PointNumber < 1) return FailPlan("invalid_point_number", "PointNumber đầu vào phải >= 1.", normUnits, normDocId, currentHash);
            if (!seen.Add(r.PointNumber)) return FailPlan("duplicate_point_number", $"Trùng PointNumber {r.PointNumber}.", normUnits, normDocId, currentHash);
            if (!double.IsFinite(r.Easting) || !double.IsFinite(r.Northing) || !double.IsFinite(r.Elevation))
                return FailPlan("invalid_coordinate", $"Điểm {r.PointNumber} chứa tọa độ không hữu hạn.", normUnits, normDocId, currentHash);
        }
        double tol = (!double.IsFinite(coordTolerance) || coordTolerance < 0) ? 1e-4 : coordTolerance;
        var curMap = new Dictionary<uint, McpCogoPointRow>(curList.Count);
        foreach (McpCogoPointRow p in curList) if (p != null) curMap[p.PointNumber] = p;
        var items = new List<McpCogoDiffItem>(incList.Count);
        int updateCount = 0, createCount = 0, unchangedCount = 0;
        foreach (McpCogoPointRow inc in incList.OrderBy(r => r.PointNumber))
        {
            McpCogoDiffItem item = BuildDiffItem(inc, curMap, tol);
            if (item.Action == "update") updateCount++; else if (item.Action == "create") createCount++; else unchangedCount++;
            items.Add(item);
        }
        if (!allowCreate && createCount > 0)
            return FailPlan("create_not_allowed", $"Có {createCount} điểm mới cần tạo nhưng allow_create=false.", normUnits, normDocId, currentHash, updateCount, createCount, unchangedCount, items);
        return new() { Ok = true, Units = normUnits, DocumentId = normDocId, SourceHash = currentHash, UpdateCount = updateCount, CreateCount = createCount, UnchangedCount = unchangedCount, PlanFingerprint = ComputePlanFingerprint(normDocId, normUnits, currentHash, items), Items = items };
    }

    private static McpCogoDiffItem BuildDiffItem(McpCogoPointRow inc, Dictionary<uint, McpCogoPointRow> curMap, double tol)
    {
        string incDesc = inc.RawDescription ?? "", incName = inc.PointName ?? "";
        if (!curMap.TryGetValue(inc.PointNumber, out McpCogoPointRow? cur))
            return new() { Action = "create", PointNumber = inc.PointNumber, NewEasting = inc.Easting, NewNorthing = inc.Northing, NewElevation = inc.Elevation, NewRawDescription = incDesc, NewPointName = incName, ChangedFields = new() { "easting", "northing", "elevation", "raw_description", "point_name" } };
        var ch = new List<string>(5);
        if (Math.Abs(inc.Easting - cur.Easting) > tol) ch.Add("easting");
        if (Math.Abs(inc.Northing - cur.Northing) > tol) ch.Add("northing");
        if (Math.Abs(inc.Elevation - cur.Elevation) > tol) ch.Add("elevation");
        if (!string.Equals(incDesc, cur.RawDescription ?? "", StringComparison.Ordinal)) ch.Add("raw_description");
        if (!string.Equals(incName, cur.PointName ?? "", StringComparison.Ordinal)) ch.Add("point_name");
        return new() { Action = ch.Count > 0 ? "update" : "unchanged", PointNumber = inc.PointNumber, Handle = cur.Handle ?? "", OldEasting = cur.Easting, OldNorthing = cur.Northing, OldElevation = cur.Elevation, OldRawDescription = cur.RawDescription ?? "", OldPointName = cur.PointName ?? "", NewEasting = inc.Easting, NewNorthing = inc.Northing, NewElevation = inc.Elevation, NewRawDescription = incDesc, NewPointName = incName, ChangedFields = ch };
    }

    private static string ComputePlanFingerprint(string docId, string units, string currentHash, List<McpCogoDiffItem> items)
    {
        var sb = new StringBuilder().Append(docId).Append('|').Append(units).Append('|').Append(currentHash);
        foreach (McpCogoDiffItem it in items)
            if (it.Action != "unchanged")
                sb.Append('\n').Append(it.Action).Append('|').Append(it.PointNumber).Append('|')
                  .Append(FmtNum(it.NewEasting, "F6")).Append('|').Append(FmtNum(it.NewNorthing, "F6")).Append('|').Append(FmtNum(it.NewElevation, "F6"))
                  .Append('|').Append(it.NewRawDescription.Length).Append(':').Append(it.NewRawDescription).Append('|').Append(it.NewPointName.Length).Append(':').Append(it.NewPointName);
        return Sha256HexLower(sb.ToString());
    }

    private static int ReadLeadingMetadata(string text, out McpCogoCsvMetadata meta)
    {
        string units = "", docId = "", hash = "", group = "", utc = ""; int pos = 0, len = text.Length;
        while (pos < len)
        {
            int end = pos; while (end < len && text[end] != '\r' && text[end] != '\n') end++;
            string trimmed = text.Substring(pos, end - pos).Trim();
            int next = end < len && text[end] == '\r' && end + 1 < len && text[end + 1] == '\n' ? end + 2 : Math.Min(len, end + 1);
            if (trimmed.Length == 0) { pos = next; continue; }
            if (trimmed[0] != '#') break;
            foreach (string part in trimmed.Substring(1).Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('='); if (eq <= 0) continue;
                string k = part.Substring(0, eq).Trim().ToLowerInvariant(), v = part.Substring(eq + 1).Trim();
                if (k == "units") units = v; else if (k is "doc_id" or "document_id") docId = v;
                else if (k == "source_hash") hash = v; else if (k is "group" or "group_name") group = v; else if (k == "exported_utc") utc = v;
            }
            pos = next;
        }
        meta = new McpCogoCsvMetadata(units, docId, hash, group, utc); return pos;
    }

    private static char DetectDelimiter(string text, int startPos, bool decimalComma)
    {
        if (!decimalComma) return ',';
        int semi = 0, comma = 0; bool inQ = false;
        for (int i = startPos; i < text.Length; i++)
        { char c = text[i]; if (c == '"') inQ = !inQ; else if (!inQ && (c == '\r' || c == '\n')) break; else if (!inQ && c == ';') semi++; else if (!inQ && c == ',') comma++; }
        return semi > 0 && semi >= comma ? ';' : ',';
    }

    private static bool TryReadRfc4180Records(string text, int pos, char delim, out List<List<string>> records, out string? error)
    {
        records = new List<List<string>>(); error = null; int len = text.Length;
        while (pos < len)
        {
            if (IsBlankLine(text, pos, out int nextLine)) { pos = nextLine; continue; }
            var row = new List<string>();
            while (true)
            {
                if (!TryReadField(text, ref pos, delim, out string field, out error)) return false;
                row.Add(field);
                if (pos < len && text[pos] == delim) { pos++; continue; }
                if (pos < len && text[pos] == '\r') pos++; if (pos < len && text[pos] == '\n') pos++;
                break;
            }
            records.Add(row);
        }
        return true;
    }

    private static bool TryReadField(string text, ref int pos, char delim, out string field, out string? error)
    {
        field = ""; error = null; int len = text.Length;
        if (pos < len && text[pos] == '"')
        {
            pos++; var sb = new StringBuilder(); bool closed = false;
            while (pos < len)
                if (text[pos] == '"') { if (pos + 1 < len && text[pos + 1] == '"') { sb.Append('"'); pos += 2; } else { pos++; closed = true; break; } }
                else sb.Append(text[pos++]);
            if (!closed) { error = "Chuỗi ngoặc kép chưa được đóng trong CSV."; return false; }
            if (pos < len && text[pos] != delim && text[pos] != '\r' && text[pos] != '\n') { error = "Ký tự không hợp lệ sau dấu ngoặc kép đóng trong CSV."; return false; }
            field = sb.ToString(); return true;
        }
        int s = pos;
        while (pos < len && text[pos] != delim && text[pos] != '\r' && text[pos] != '\n')
        { if (text[pos] == '"') { error = "Dấu ngoặc kép xuất hiện giữa ô không bọc ngoặc kép."; return false; } pos++; }
        field = text.Substring(s, pos - s); return true;
    }

    private static bool IsBlankLine(string text, int pos, out int nextLine)
    {
        int i = pos, len = text.Length; while (i < len && (text[i] == ' ' || text[i] == '\t')) i++;
        if (i >= len) { nextLine = len; return true; }
        if (text[i] == '\r') { nextLine = (i + 1 < len && text[i + 1] == '\n') ? i + 2 : i + 1; return true; }
        if (text[i] == '\n') { nextLine = i + 1; return true; }
        nextLine = pos; return false;
    }

    private static bool TryMapColumns(List<string> header, out int[] cols, out string? errCode, out string? errMsg)
    {
        int[] map = { -1, -1, -1, -1, -1, -1, -1 }; cols = map; errCode = null; errMsg = null;
        for (int i = 0; i < header.Count; i++)
            for (int k = 0; k < ColumnNames.Length; k++)
                if (string.Equals(header[i].Trim(), ColumnNames[k], StringComparison.OrdinalIgnoreCase))
                { if (map[k] >= 0) { errCode = "duplicate_column"; errMsg = $"Cột '{ColumnNames[k]}' bị lặp trong header CSV."; return false; } map[k] = i; break; }
        var missing = Enumerable.Range(0, 4).Where(k => map[k] < 0).Select(k => ColumnNames[k]).ToList();
        if (missing.Count > 0) { errCode = "missing_required_columns"; errMsg = $"Thiếu cột bắt buộc trong CSV: {string.Join(", ", missing)}."; return false; }
        return true;
    }

    private static bool TryParseCoord(string raw, bool decimalComma, out double value)
    {
        value = 0; string s = raw.Trim(); if (s.Length == 0) return false;
        if (!decimalComma) return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
        if (s.IndexOf('.') >= 0)
        {
            int end = s.IndexOfAny(new[] { ',', 'e', 'E' });
            string[] grp = (end >= 0 ? s.Substring(0, end) : s).TrimStart('+', '-').Split('.');
            if (grp[0].Length < 1 || grp[0].Length > 3 || grp.Skip(1).Any(g => g.Length != 3)) return false;
        }
        return double.TryParse(s, NumberStyles.Float | NumberStyles.AllowThousands, DecimalCommaFormat, out value) && double.IsFinite(value);
    }

    private static bool IsDangerousFormula(string v) => v.Length > 0 && (v[0] is '=' or '+' or '@' or '\t' or '\r');
    private static string SanitizeMeta(string? v) => (v ?? "").Replace("\r", "").Replace("\n", "").Replace(';', ',').Trim();
    private static string FmtNum(double v, string fmt) { if (!double.IsFinite(v)) return "NaN"; double r = Math.Round(v, 6, MidpointRounding.AwayFromZero); return (r == 0.0 ? 0.0 : r).ToString(fmt, CultureInfo.InvariantCulture); }
    private static string Sha256HexLower(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
    private static McpCogoCsvParseResult FailParse(string code, string msg, McpCogoCsvMetadata meta) => new() { Ok = false, ErrorCode = code, ErrorMessage = msg, Metadata = meta };
    private static McpCogoDiffPlan FailPlan(string code, string msg, string units, string docId, string hash, int u = 0, int c = 0, int un = 0, List<McpCogoDiffItem>? items = null) =>
        new() { Ok = false, ErrorCode = code, ErrorMessage = msg, Units = units, DocumentId = docId, SourceHash = hash, UpdateCount = u, CreateCount = c, UnchangedCount = un, Items = items ?? new() };
}
