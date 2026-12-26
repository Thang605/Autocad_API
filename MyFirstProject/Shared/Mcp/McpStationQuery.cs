using System;
using System.Collections.Generic;
using System.Text.Json;

namespace MyFirstProject.Shared.Mcp;

// Không giữ đối tượng CAD sau transaction. Đầu vào và đầu ra theo thứ tự X=E, Y=N.
internal static class McpStationQuery
{
    internal const string Action = "station_offset_convert";
    internal const int MaxRows = 1000;

    internal static bool Handles(string action) => action is Action or "query_elevation" or "surface_elevation" or "query_surface_elevation";

    internal static bool MatchesDrawing(string requested, string actual)
    {
        if (string.IsNullOrWhiteSpace(requested) || string.IsNullOrWhiteSpace(actual)) return false;
        string target = requested.Trim().Replace('/', '\\');
        string file = actual.Replace('/', '\\');
        return Same(target, target.Contains('\\') ? file : System.IO.Path.GetFileName(file));
    }

    internal static string? SourceError(JsonElement root, string alignment, string surface, string profile, bool conversion)
    {
        bool byStation = root.TryGetProperty("stations", out var stations) &&
            stations.ValueKind == JsonValueKind.Array && stations.GetArrayLength() > 0;
        if ((conversion || byStation || profile.Length != 0) && alignment.Length == 0) return "alignment_required";
        if (!conversion && surface.Length == 0 && profile.Length == 0) return "source_required";
        return null;
    }

    // So khớp chính xác mã vùng; không tự quy đổi đơn vị, trục hoặc hệ tọa độ.
    internal static string? Validate(JsonElement root, string civilUnits, string insunits, string? crs,
        bool conversion = false)
    {
        long count = 0;
        foreach (string key in new[] { "points", "stations" })
        {
            if (!root.TryGetProperty(key, out var batch)) continue;
            if (batch.ValueKind != JsonValueKind.Array) return "invalid_batch";
            count += batch.GetArrayLength();
        }
        if (count == 0) return "empty_batch";
        if (count > MaxRows) return "batch_too_large";
        string? units = conversion ? "Meters" : null;
        if (root.TryGetProperty("expected_units", out var unit))
        {
            units = unit.ValueKind == JsonValueKind.String ? unit.GetString()?.Trim() : null;
            if (!Same(units, "Meters") && !Same(units, "Feet")) return "invalid_expected_units";
        }
        if (units != null && (!Same(units, civilUnits) || !Same(units, insunits))) return "units_mismatch";
        if (root.TryGetProperty("expected_coordinate_system", out var zone))
        {
            string? expected = zone.ValueKind == JsonValueKind.String ? zone.GetString()?.Trim() : null;
            if (string.IsNullOrWhiteSpace(expected)) return "invalid_expected_coordinate_system";
            if (string.IsNullOrWhiteSpace(crs)) return "coordinate_system_missing";
            if (!Same(expected, crs.Trim())) return "coordinate_system_mismatch";
        }
        return null;
    }

    private static bool Same(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    internal sealed record Row(string source, int index, double? x = null, double? y = null,
        double? station = null, double? offset = null, double? surface_elevation = null,
        double? profile_elevation = null, string? error_code = null);

    internal delegate (double First, double Second) ConvertPair(double first, double second);

    private static bool Number(JsonElement item, out double value)
    {
        value = 0;
        return item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out value) && double.IsFinite(value);
    }

    private static bool Station(JsonElement item, out double sta, out double off)
    {
        off = 0;
        if (Number(item, out sta)) return true;
        return item.ValueKind == JsonValueKind.Object && item.TryGetProperty("station", out var s)
            && Number(s, out sta) && (!item.TryGetProperty("offset", out var o) || Number(o, out off));
    }

    private static (double, double)? Project(ConvertPair project, double first, double second)
    {
        try
        {
            var (a, b) = project(first, second);
            return double.IsFinite(a) && double.IsFinite(b) ? (a, b) : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    private static double? Elevation(Func<double> sample)
    {
        try
        {
            double z = sample();
            return double.IsFinite(z) ? Math.Round(z, 3) : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    private static Row Sample(Row row, Func<double, double, double>? surface, Func<double, double>? profile)
    {
        string? error = row.error_code;
        double? surfaceZ = null, profileZ = null;
        if (surface != null && row.x is double x && row.y is double y)
        {
            surfaceZ = Elevation(() => surface(x, y));
            if (surfaceZ == null) error ??= "surface_elevation_failed";
        }
        if (profile != null && row.station is double sta)
        {
            profileZ = Elevation(() => profile(sta));
            if (profileZ == null) error ??= "profile_elevation_failed";
        }
        return row with { error_code = error, surface_elevation = surfaceZ, profile_elevation = profileZ };
    }

    private static Row FromStation(JsonElement item, int index, ConvertPair? locate)
    {
        var row = new Row("stations", index);
        if (!Station(item, out double sta, out double off)) return row with { error_code = "invalid_station" };
        row = row with { station = sta, offset = off };
        if (locate == null) return row with { error_code = "alignment_required" };
        return Project(locate, sta, off) is (double x, double y)
            ? row with { x = x, y = y } : row with { error_code = "point_location_failed" };
    }

    private static Row FromPoint(JsonElement item, int index, ConvertPair? project)
    {
        var row = new Row("points", index);
        if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() < 2 ||
            !Number(item[0], out double x) || !Number(item[1], out double y))
            return row with { error_code = "invalid_point" };
        row = row with { x = x, y = y };
        if (project == null) return row;
        return Project(project, x, y) is (double sta, double off)
            ? row with { station = sta, offset = off } : row with { error_code = "station_offset_failed" };
    }

    private static double? Round(double? value) => value.HasValue ? Math.Round(value.Value, 3) : null;

    internal static List<Row> Read(JsonElement root, ConvertPair? locate, ConvertPair? project,
        Func<double, double, double>? surface, Func<double, double>? profile, bool round = true)
    {
        var rows = new List<Row>();
        foreach (string source in new[] { "points", "stations" })
        {
            if (!root.TryGetProperty(source, out var batch) || batch.ValueKind != JsonValueKind.Array) continue;
            int index = 0;
            foreach (var item in batch.EnumerateArray())
            {
                Row row = source == "points" ? FromPoint(item, index++, project) : FromStation(item, index++, locate);
                // Không lấy mẫu khi không đổi được XY, kể cả khi đã biết lý trình.
                if (row.x.HasValue) row = Sample(row, surface, profile);
                rows.Add(round ? row with { x = Round(row.x), y = Round(row.y),
                    station = Round(row.station), offset = Round(row.offset) } : row);
            }
        }
        return rows;
    }
}
