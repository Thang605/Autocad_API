// (C) Copyright 2026 by T27
// Lõi thuần C# cho Gói 2: lọc đối tượng, patch thuộc tính, tóm tắt không gian & phân trang MCP
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyFirstProject.Shared.Mcp;

public sealed class McpEntitySummaryItem
{
    [JsonPropertyName("handle")] public string Handle { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("layer")] public string Layer { get; set; } = "";
    [JsonPropertyName("color")] public int Color { get; set; } = 256;
    [JsonPropertyName("linetype")] public string Linetype { get; set; } = "";
    [JsonPropertyName("lineweight")] public int Lineweight { get; set; } = -1;
    [JsonPropertyName("space")] public string Space { get; set; } = "model";
    [JsonPropertyName("block_name")] public string? BlockName { get; set; }
    [JsonPropertyName("text_content")] public string? TextContent { get; set; }
    [JsonPropertyName("min_x")] public double MinX { get; set; } [JsonPropertyName("min_y")] public double MinY { get; set; }
    [JsonPropertyName("max_x")] public double MaxX { get; set; } [JsonPropertyName("max_y")] public double MaxY { get; set; }
    [JsonPropertyName("has_extents")] public bool HasExtents { get; set; } [JsonPropertyName("is_on_locked_layer")] public bool IsOnLockedLayer { get; set; }
}

public sealed class McpEntityFilterSpec
{
    public HashSet<string>? Types { get; set; } public HashSet<string>? Layers { get; set; }
    public HashSet<int>? Colors { get; set; } public HashSet<string>? Linetypes { get; set; }
    public HashSet<string>? BlockNames { get; set; } public string? TextContains { get; set; }
    public double[]? Bbox { get; set; } public string Space { get; set; } = "model";

    public bool IsEmpty =>
        (Types == null || Types.Count == 0) && (Layers == null || Layers.Count == 0) &&
        (Colors == null || Colors.Count == 0) && (Linetypes == null || Linetypes.Count == 0) &&
        (BlockNames == null || BlockNames.Count == 0) && string.IsNullOrWhiteSpace(TextContains) &&
        (Bbox == null || Bbox.Length == 0);

    public static McpEntityFilterSpec Parse(JsonElement whereEl, string? spaceOverride = null, bool allowEmpty = true)
    {
        var spec = new McpEntityFilterSpec();
        string? spaceFromWhere = null;
        if (whereEl.ValueKind != JsonValueKind.Undefined && whereEl.ValueKind != JsonValueKind.Null)
        {
            if (whereEl.ValueKind != JsonValueKind.Object) throw new ArgumentException("Trường 'where' phải là một JSON object.");
            foreach (JsonProperty prop in whereEl.EnumerateObject()) ApplyWhereProperty(spec, prop, ref spaceFromWhere);
        }
        spec.Space = NormalizeSpace(!string.IsNullOrWhiteSpace(spaceOverride) ? spaceOverride : spaceFromWhere);
        if (!allowEmpty && spec.IsEmpty) throw new ArgumentException("Bộ lọc 'where' không được rỗng đối với thao tác này.");
        return spec;
    }

    public bool Matches(McpEntitySummaryItem item)
    {
        if (item == null) return false;
        string targetSpace = string.IsNullOrWhiteSpace(Space) ? "model" : Space.Trim();
        if (!string.Equals(targetSpace, "all", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(string.IsNullOrWhiteSpace(item.Space) ? "model" : item.Space.Trim(), targetSpace, StringComparison.OrdinalIgnoreCase))
            return false;
        if (Types is { Count: > 0 } && !ContainsIgnoreCase(Types, item.Type)) return false;
        if (Layers is { Count: > 0 } && !ContainsIgnoreCase(Layers, item.Layer)) return false;
        if (Colors is { Count: > 0 } && !Colors.Contains(item.Color)) return false;
        if (Linetypes is { Count: > 0 } && !ContainsIgnoreCase(Linetypes, item.Linetype)) return false;
        if (BlockNames is { Count: > 0 } && !ContainsIgnoreCase(BlockNames, item.BlockName)) return false;
        if (!string.IsNullOrWhiteSpace(TextContains) &&
            (string.IsNullOrEmpty(item.TextContent) || item.TextContent.IndexOf(TextContains, StringComparison.OrdinalIgnoreCase) < 0))
            return false;
        if (Bbox is { Length: 4 })
        {
            if (!item.HasExtents || !double.IsFinite(item.MinX) || !double.IsFinite(item.MinY) ||
                !double.IsFinite(item.MaxX) || !double.IsFinite(item.MaxY)) return false;
            double x0 = Math.Min(item.MinX, item.MaxX), x1 = Math.Max(item.MinX, item.MaxX);
            double y0 = Math.Min(item.MinY, item.MaxY), y1 = Math.Max(item.MinY, item.MaxY);
            if (x1 < Bbox[0] || x0 > Bbox[2] || y1 < Bbox[1] || y0 > Bbox[3]) return false;
        }
        return true;
    }

    private static void ApplyWhereProperty(McpEntityFilterSpec spec, JsonProperty prop, ref string? spaceFromWhere)
    {
        JsonElement val = prop.Value;
        switch (prop.Name.Trim().ToLowerInvariant())
        {
            case "types" or "type": if (val.ValueKind != JsonValueKind.Null) spec.Types = ParseStringSet(val, prop.Name); break;
            case "layers" or "layer": if (val.ValueKind != JsonValueKind.Null) spec.Layers = ParseStringSet(val, prop.Name); break;
            case "colors" or "color": if (val.ValueKind != JsonValueKind.Null) spec.Colors = ParseColorSet(val, prop.Name); break;
            case "linetypes" or "linetype": if (val.ValueKind != JsonValueKind.Null) spec.Linetypes = ParseStringSet(val, prop.Name); break;
            case "block_names" or "block_name": if (val.ValueKind != JsonValueKind.Null) spec.BlockNames = ParseStringSet(val, prop.Name); break;
            case "text_contains":
                if (val.ValueKind == JsonValueKind.Null) break;
                if (val.ValueKind != JsonValueKind.String) throw new ArgumentException("Trường 'text_contains' phải là chuỗi.");
                spec.TextContains = string.IsNullOrWhiteSpace(val.GetString()) ? null : val.GetString();
                break;
            case "bbox": if (val.ValueKind != JsonValueKind.Null) spec.Bbox = ParseBbox(val); break;
            case "space":
                if (val.ValueKind == JsonValueKind.Null) break;
                if (val.ValueKind != JsonValueKind.String) throw new ArgumentException("Trường 'space' phải là chuỗi ('model', 'paper' hoặc 'all').");
                spaceFromWhere = NormalizeSpace(val.GetString());
                break;
            default: throw new ArgumentException($"Khóa lọc không hợp lệ trong 'where': '{prop.Name}'.");
        }
    }

    private static HashSet<string>? ParseStringSet(JsonElement el, string field)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (el.ValueKind == JsonValueKind.String) { if (!string.IsNullOrWhiteSpace(el.GetString())) set.Add(el.GetString()!.Trim()); return set.Count > 0 ? set : null; }
        if (el.ValueKind != JsonValueKind.Array) throw new ArgumentException($"Trường '{field}' phải là mảng chuỗi.");
        foreach (JsonElement item in el.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) throw new ArgumentException($"Phần tử trong '{field}' phải là chuỗi.");
            if (!string.IsNullOrWhiteSpace(item.GetString())) set.Add(item.GetString()!.Trim());
        }
        return set.Count > 0 ? set : null;
    }

    private static HashSet<int>? ParseColorSet(JsonElement el, string field)
    {
        var set = new HashSet<int>();
        if (el.ValueKind == JsonValueKind.Number) { set.Add(ParseColorIndex(el, field)); return set; }
        if (el.ValueKind != JsonValueKind.Array) throw new ArgumentException($"Trường '{field}' phải là mảng số nguyên màu (0..256).");
        foreach (JsonElement item in el.EnumerateArray()) set.Add(ParseColorIndex(item, field));
        return set.Count > 0 ? set : null;
    }

    private static int ParseColorIndex(JsonElement el, string field) =>
        el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int c) && c >= 0 && c <= 256
            ? c : throw new ArgumentException($"Giá trị màu trong '{field}' phải là số nguyên trong [0..256].");

    private static double[] ParseBbox(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Array || el.GetArrayLength() != 4)
            throw new ArgumentException("Trường 'bbox' phải là mảng đúng 4 số [minX, minY, maxX, maxY].");
        var vals = new double[4]; int idx = 0;
        foreach (JsonElement item in el.EnumerateArray())
            vals[idx++] = item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out double d) && double.IsFinite(d)
                ? d : throw new ArgumentException("Mọi tọa độ trong 'bbox' phải là số hữu hạn (finite).");
        if (vals[0] > vals[2] || vals[1] > vals[3])
            throw new ArgumentException("Giá trị 'bbox' không hợp lệ: yêu cầu minX <= maxX và minY <= maxY.");
        return vals;
    }

    private static string NormalizeSpace(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? "model"
            : raw.Trim().ToLowerInvariant() is var s && s is "model" or "paper" or "all" ? s
            : throw new ArgumentException($"Giá trị 'space' không hợp lệ: '{raw}'. Chỉ chấp nhận: model, paper, all.");

    private static bool ContainsIgnoreCase(HashSet<string> set, string? value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        if (ReferenceEquals(set.Comparer, StringComparer.OrdinalIgnoreCase)) return set.Contains(value);
        foreach (string c in set) if (string.Equals(c, value, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}

public sealed class McpEntityPatchSpec
{
    public static readonly IReadOnlySet<int> ValidLineweights = new HashSet<int>
    { -3, -2, -1, 0, 5, 9, 13, 15, 18, 20, 25, 30, 35, 40, 50, 53, 60, 70, 80, 90, 100, 106, 120, 140, 158, 200, 211 };

    public string? Layer { get; set; } public int? Color { get; set; }
    public string? Linetype { get; set; } public int? Lineweight { get; set; }
    public bool IsEmpty => Layer == null && Color == null && Linetype == null && Lineweight == null;
    public static bool IsValidLineweight(int lw) => ValidLineweights.Contains(lw);

    public static McpEntityPatchSpec Parse(JsonElement setEl)
    {
        if (setEl.ValueKind != JsonValueKind.Object) throw new ArgumentException("Trường 'set' phải là một JSON object.");
        var spec = new McpEntityPatchSpec();
        foreach (JsonProperty prop in setEl.EnumerateObject()) ApplySetProperty(spec, prop);
        if (spec.IsEmpty) throw new ArgumentException("Trường 'set' không được rỗng; cần ít nhất 1 thuộc tính (layer, color, linetype, lineweight).");
        return spec;
    }

    public bool WouldChange(McpEntitySummaryItem item) => item != null && (
        (Layer != null && !string.Equals(item.Layer, Layer, StringComparison.OrdinalIgnoreCase)) ||
        (Color.HasValue && item.Color != Color.Value) ||
        (Linetype != null && !string.Equals(item.Linetype, Linetype, StringComparison.OrdinalIgnoreCase)) ||
        (Lineweight.HasValue && item.Lineweight != Lineweight.Value));

    public string ToCanonicalString() =>
        $"layer={Layer ?? ""}|color={Color?.ToString() ?? ""}|linetype={Linetype ?? ""}|lineweight={Lineweight?.ToString() ?? ""}";

    private static void ApplySetProperty(McpEntityPatchSpec spec, JsonProperty prop)
    {
        JsonElement val = prop.Value;
        switch (prop.Name.Trim().ToLowerInvariant())
        {
            case "layer": if (val.ValueKind != JsonValueKind.Null) spec.Layer = RequireString(val, "layer"); break;
            case "linetype": if (val.ValueKind != JsonValueKind.Null) spec.Linetype = RequireString(val, "linetype"); break;
            case "color": if (val.ValueKind != JsonValueKind.Null) spec.Color = ParseColorValue(val); break;
            case "lineweight": if (val.ValueKind != JsonValueKind.Null) spec.Lineweight = ParseLineweightValue(val); break;
            case "constant_width" or "constantwidth" or "global_width" or "globalwidth":
                throw new ArgumentException("Không cho phép gán ConstantWidth/GlobalWidth; hãy dùng Layer và Lineweight ByLayer.");
            default:
                throw new ArgumentException($"Thuộc tính không hợp lệ trong 'set': '{prop.Name}'. Chỉ hỗ trợ: layer, color, linetype, lineweight.");
        }
    }

    private static string RequireString(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(el.GetString())
            ? el.GetString()!.Trim() : throw new ArgumentException($"Thuộc tính '{name}' phải là chuỗi khác rỗng.");

    private static int ParseColorValue(JsonElement el) => el.ValueKind == JsonValueKind.String
        ? el.GetString()!.Trim().ToLowerInvariant() switch { "bylayer" => 256, "byblock" => 0, _ => throw new ArgumentException("Thuộc tính 'color' không hợp lệ.") }
        : el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int c) && c >= 0 && c <= 256 ? c
        : throw new ArgumentException("Thuộc tính 'color' phải là số nguyên 0..256 (0=ByBlock, 1..255=ACI, 256=ByLayer).");

    private static int ParseLineweightValue(JsonElement el) => el.ValueKind == JsonValueKind.String
        ? el.GetString()!.Trim().ToLowerInvariant() switch { "bylayer" => -1, "byblock" => -2, "default" => -3, _ => throw new ArgumentException("Thuộc tính 'lineweight' không hợp lệ.") }
        : el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int lw) && IsValidLineweight(lw) ? lw
        : throw new ArgumentException("Thuộc tính 'lineweight' không hợp lệ (chấp nhận -1=ByLayer, -2=ByBlock, -3=Default hoặc chuẩn AutoCAD 0..211).");
}

public sealed record McpExtents2D(
    [property: JsonPropertyName("min_x")] double MinX, [property: JsonPropertyName("min_y")] double MinY,
    [property: JsonPropertyName("max_x")] double MaxX, [property: JsonPropertyName("max_y")] double MaxY);

public sealed record McpSpatialGridCell(
    [property: JsonPropertyName("row")] int Row, [property: JsonPropertyName("col")] int Col,
    [property: JsonPropertyName("min_x")] double MinX, [property: JsonPropertyName("min_y")] double MinY,
    [property: JsonPropertyName("max_x")] double MaxX, [property: JsonPropertyName("max_y")] double MaxY,
    [property: JsonPropertyName("count")] int Count);

public sealed class McpSpatialSummary
{
    [JsonPropertyName("total_entities")] public int TotalEntities { get; set; }
    [JsonPropertyName("entities_with_extents")] public int EntitiesWithExtents { get; set; }
    [JsonPropertyName("grid_rows")] public int GridRows { get; set; }
    [JsonPropertyName("grid_cols")] public int GridCols { get; set; }
    [JsonPropertyName("counts_by_type")] public Dictionary<string, int> CountsByType { get; set; } = new();
    [JsonPropertyName("counts_by_layer")] public Dictionary<string, int> CountsByLayer { get; set; } = new();
    [JsonPropertyName("other_layers_count")] public int OtherLayersCount { get; set; }
    [JsonPropertyName("other_layers_entity_count")] public int OtherLayersEntityCount { get; set; }
    [JsonPropertyName("extents")] public McpExtents2D? Extents { get; set; }
    [JsonPropertyName("spatial_grid")] public List<McpSpatialGridCell> SpatialGrid { get; set; } = new();
}

public sealed class McpSpatialSummaryBuilder
{
    public static McpSpatialSummary Build(IReadOnlyList<McpEntitySummaryItem> items, int gridRows = 4, int gridCols = 4, int topN = 20)
    {
        int rows = Math.Clamp(gridRows, 1, 20), cols = Math.Clamp(gridCols, 1, 20), top = Math.Clamp(topN, 1, 100), total = 0;
        var typeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var layerCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var bounded = new List<(double Cx, double Cy)>();
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        foreach (McpEntitySummaryItem item in items ?? Array.Empty<McpEntitySummaryItem>())
        {
            if (item == null) continue;
            total++;
            string tk = string.IsNullOrWhiteSpace(item.Type) ? "UNKNOWN" : item.Type.Trim();
            string lk = string.IsNullOrWhiteSpace(item.Layer) ? "0" : item.Layer.Trim();
            typeCounts[tk] = typeCounts.TryGetValue(tk, out int tc) ? tc + 1 : 1;
            layerCounts[lk] = layerCounts.TryGetValue(lk, out int lc) ? lc + 1 : 1;
            if (!item.HasExtents || !double.IsFinite(item.MinX) || !double.IsFinite(item.MinY) ||
                !double.IsFinite(item.MaxX) || !double.IsFinite(item.MaxY)) continue;
            double x0 = Math.Min(item.MinX, item.MaxX), x1 = Math.Max(item.MinX, item.MaxX);
            double y0 = Math.Min(item.MinY, item.MaxY), y1 = Math.Max(item.MinY, item.MaxY);
            if (x0 < minX) minX = x0; if (y0 < minY) minY = y0; if (x1 > maxX) maxX = x1; if (y1 > maxY) maxY = y1;
            bounded.Add(((x0 + x1) * 0.5, (y0 + y1) * 0.5));
        }
        var layers = layerCounts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).ToList();
        return new McpSpatialSummary
        {
            TotalEntities = total, EntitiesWithExtents = bounded.Count, GridRows = rows, GridCols = cols,
            CountsByType = typeCounts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(k => k.Key, v => v.Value),
            CountsByLayer = layers.Take(top).ToDictionary(k => k.Key, v => v.Value),
            OtherLayersCount = Math.Max(0, layers.Count - top), OtherLayersEntityCount = layers.Skip(top).Sum(kv => kv.Value),
            Extents = bounded.Count > 0 ? new McpExtents2D(minX, minY, maxX, maxY) : null,
            SpatialGrid = bounded.Count > 0 ? BuildGrid(bounded, minX, minY, maxX, maxY, rows, cols) : new List<McpSpatialGridCell>()
        };
    }

    private static List<McpSpatialGridCell> BuildGrid(List<(double Cx, double Cy)> pts, double minX, double minY, double maxX, double maxY, int rows, int cols)
    {
        double cw = (maxX - minX) / cols, ch = (maxY - minY) / rows;
        var counts = new int[rows, cols];
        foreach ((double cx, double cy) in pts)
            counts[ch > 0 ? Math.Clamp((int)Math.Floor((cy - minY) / ch), 0, rows - 1) : 0,
                   cw > 0 ? Math.Clamp((int)Math.Floor((cx - minX) / cw), 0, cols - 1) : 0]++;
        var cells = new List<McpSpatialGridCell>();
        for (int r = 0; r < rows; r++)
        {
            double y0 = ch > 0 ? minY + r * ch : minY, y1 = (ch > 0 && r < rows - 1) ? minY + (r + 1) * ch : maxY;
            for (int c = 0; c < cols; c++)
            {
                if (counts[r, c] <= 0) continue;
                double x0 = cw > 0 ? minX + c * cw : minX, x1 = (cw > 0 && c < cols - 1) ? minX + (c + 1) * cw : maxX;
                cells.Add(new McpSpatialGridCell(r, c, x0, y0, x1, y1, counts[r, c]));
            }
        }
        return cells;
    }
}

public sealed record McpPageSlice<T>(
    [property: JsonPropertyName("items")] IReadOnlyList<T> Items, [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("offset")] int Offset, [property: JsonPropertyName("limit")] int Limit,
    [property: JsonPropertyName("truncated")] bool Truncated, [property: JsonPropertyName("next_offset")] int? NextOffset);

public static class McpPagingHelper
{
    public static McpPageSlice<T> Slice<T>(IReadOnlyList<T> items, int offset, int limit, int maxLimit = 500)
    {
        int safeMax = maxLimit < 1 ? 500 : maxLimit, total = items?.Count ?? 0;
        int safeOffset = Math.Max(0, offset), safeLimit = Math.Clamp(limit, 1, safeMax);
        if (items == null || safeOffset >= total) return new McpPageSlice<T>(Array.Empty<T>(), total, safeOffset, safeLimit, false, null);
        int take = Math.Min(safeLimit, total - safeOffset);
        var page = new List<T>(take);
        for (int i = 0; i < take; i++) page.Add(items[safeOffset + i]);
        bool truncated = (safeOffset + take) < total;
        return new McpPageSlice<T>(page, total, safeOffset, safeLimit, truncated, truncated ? safeOffset + take : null);
    }
}
