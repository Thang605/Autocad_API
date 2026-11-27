// (C) Copyright 2026 by T27
// Lõi thuần C# cho Gói 4: kiểm tra và tính toán hình học Civil 3D (Alignment, Profile, Corridor, Pipe, Shared Style)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Serialization;

namespace MyFirstProject.Shared.Mcp;

public sealed record McpPoint2D(
    [property: JsonPropertyName("x")] double X,
    [property: JsonPropertyName("y")] double Y);

public sealed record McpAlignmentValidationResult(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("error_code")] string ErrorCode,
    [property: JsonPropertyName("error_message")] string? ErrorMessage,
    [property: JsonPropertyName("total_length")] double TotalLength,
    [property: JsonPropertyName("segment_count")] int SegmentCount);

public sealed record McpProfilePviInput(
    [property: JsonPropertyName("station")] double Station,
    [property: JsonPropertyName("elevation")] double Elevation,
    [property: JsonPropertyName("curve_length")] double CurveLength = 0.0);

public sealed record McpProfileValidationResult(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("error_code")] string ErrorCode,
    [property: JsonPropertyName("error_message")] string? ErrorMessage,
    [property: JsonPropertyName("pvi_count")] int PviCount,
    [property: JsonPropertyName("curve_count")] int CurveCount);

public sealed record McpCorridorRegionInfo(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("start_station")] double StartStation,
    [property: JsonPropertyName("end_station")] double EndStation,
    [property: JsonPropertyName("assembly_name")] string AssemblyName,
    [property: JsonPropertyName("targets_fingerprint")] string TargetsFingerprint,
    [property: JsonPropertyName("has_unsupported_override")] bool HasUnsupportedOverride = false,
    [property: JsonPropertyName("unsupported_reason")] string? UnsupportedReason = null);

public sealed record McpCorridorOpValidationResult(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("error_code")] string ErrorCode,
    [property: JsonPropertyName("error_message")] string? ErrorMessage,
    [property: JsonPropertyName("first")] McpCorridorRegionInfo? First,
    [property: JsonPropertyName("second")] McpCorridorRegionInfo? Second);

public sealed record McpPipeGeometryResult(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("error_code")] string ErrorCode,
    [property: JsonPropertyName("error_message")] string? ErrorMessage,
    [property: JsonPropertyName("start_center_z")] double StartCenterZ,
    [property: JsonPropertyName("end_center_z")] double EndCenterZ,
    [property: JsonPropertyName("length_2d")] double Length2D,
    [property: JsonPropertyName("length_3d")] double Length3D,
    [property: JsonPropertyName("slope_percent")] double SlopePercent);

public sealed record McpStyleUsageItem(
    [property: JsonPropertyName("handle")] string Handle,
    [property: JsonPropertyName("entity_type")] string EntityType,
    [property: JsonPropertyName("name")] string Name);

public sealed class McpStyleImpactReport
{
    [JsonPropertyName("ok")] public bool Ok { get; init; }
    [JsonPropertyName("error_code")] public string ErrorCode { get; init; } = "";
    [JsonPropertyName("error_message")] public string? ErrorMessage { get; init; }
    [JsonPropertyName("style_family")] public string StyleFamily { get; init; } = "";
    [JsonPropertyName("style_name")] public string StyleName { get; init; } = "";
    [JsonPropertyName("usage_count")] public int UsageCount { get; init; }
    [JsonPropertyName("is_shared")] public bool IsShared { get; init; }
    [JsonPropertyName("can_modify_directly")] public bool CanModifyDirectly { get; init; }
    [JsonPropertyName("recommended_action")] public string RecommendedAction { get; init; } = "";
    [JsonPropertyName("clone_to_name")] public string? CloneToName { get; init; }
    [JsonPropertyName("users")] public List<McpStyleUsageItem> Users { get; init; } = new();
}

public static class McpCivilEngineeringCore
{
    private const double StationEpsilon = 1e-6;

    public static McpAlignmentValidationResult ValidateAlignmentPoints(
        IReadOnlyList<McpPoint2D>? points, double minSegmentLength = 1e-4)
    {
        if (points == null || points.Count < 2)
            return FailAlignment("insufficient_points", "Cần ít nhất 2 điểm để tạo Alignment.");

        double minLen = (!double.IsFinite(minSegmentLength) || minSegmentLength <= 0) ? 1e-4 : minSegmentLength;
        double totalLength = 0.0;

        for (int i = 0; i < points.Count; i++)
        {
            McpPoint2D? pt = points[i];
            if (pt == null)
                return FailAlignment("invalid_point", $"Điểm thứ {i} bị null.");
            if (!double.IsFinite(pt.X) || !double.IsFinite(pt.Y))
                return FailAlignment("non_finite_coordinate", $"Điểm thứ {i} có tọa độ không hữu hạn (NaN/Infinity).");
            if (i == 0) continue;

            McpPoint2D prev = points[i - 1];
            double segLen = double.Hypot(pt.X - prev.X, pt.Y - prev.Y);
            if (!double.IsFinite(segLen) || segLen < minLen)
                return FailAlignment("segment_too_short",
                    $"Đoạn từ điểm {i - 1} đến {i} có chiều dài {Fmt(segLen)} < {Fmt(minLen)} (trùng hoặc quá sát nhau).");

            totalLength += segLen;
        }

        if (!double.IsFinite(totalLength))
            return FailAlignment("non_finite_coordinate", "Tổng chiều dài tuyến vượt giới hạn hữu hạn.");

        return new McpAlignmentValidationResult(true, "", null, totalLength, points.Count - 1);
    }

    public static McpProfileValidationResult ValidateProfilePvis(
        IReadOnlyList<McpProfilePviInput>? pvis, double? alignmentStart = null,
        double? alignmentEnd = null, double stationTolerance = 1e-3)
    {
        if (pvis == null || pvis.Count < 2)
            return FailProfile("insufficient_pvis", "Cần ít nhất 2 PVI để tạo Profile.", pvis?.Count ?? 0);

        if ((alignmentStart.HasValue && !double.IsFinite(alignmentStart.Value)) ||
            (alignmentEnd.HasValue && !double.IsFinite(alignmentEnd.Value)) ||
            (alignmentStart.HasValue && alignmentEnd.HasValue && alignmentEnd.Value < alignmentStart.Value))
            return FailProfile("invalid_alignment_bounds", "Phạm vi lý trình Alignment không hợp lệ.", pvis.Count);

        double tol = (!double.IsFinite(stationTolerance) || stationTolerance < 0) ? 1e-3 : stationTolerance;
        int n = pvis.Count, curveCount = 0;

        for (int i = 0; i < n; i++)
        {
            McpProfilePviInput? p = pvis[i];
            if (p == null)
                return FailProfile("invalid_pvi", $"PVI thứ {i} bị null.", n);
            if (!double.IsFinite(p.Station) || !double.IsFinite(p.Elevation) || !double.IsFinite(p.CurveLength))
                return FailProfile("non_finite_pvi_value", $"PVI thứ {i} có giá trị Station/Elevation/CurveLength không hữu hạn.", n);
            if (p.CurveLength < 0.0)
                return FailProfile("negative_curve_length", $"PVI thứ {i} có CurveLength âm ({Fmt(p.CurveLength)}).", n);
            if (i > 0 && p.Station <= pvis[i - 1].Station + StationEpsilon)
                return FailProfile("non_increasing_station",
                    $"Lý trình PVI thứ {i} ({Fmt(p.Station)}) phải lớn hơn nghiêm ngặt PVI thứ {i - 1} ({Fmt(pvis[i - 1].Station)}).", n);
            if (p.CurveLength > 0.0) curveCount++;
        }

        if (alignmentStart.HasValue && pvis[0].Station < alignmentStart.Value - tol)
            return FailProfile("pvi_out_of_alignment_range",
                $"PVI đầu ({Fmt(pvis[0].Station)}) nằm trước lý trình đầu tuyến ({Fmt(alignmentStart.Value)}).", n);
        if (alignmentEnd.HasValue && pvis[n - 1].Station > alignmentEnd.Value + tol)
            return FailProfile("pvi_out_of_alignment_range",
                $"PVI cuối ({Fmt(pvis[n - 1].Station)}) vượt quá lý trình cuối tuyến ({Fmt(alignmentEnd.Value)}).", n);
        if (pvis[0].CurveLength > 0.0 || pvis[n - 1].CurveLength > 0.0)
            return FailProfile("endpoint_curve_not_allowed", "PVI đầu và PVI cuối bắt buộc có CurveLength = 0.", n);

        for (int i = 1; i < n; i++)
        {
            double prevEnd = pvis[i - 1].Station + pvis[i - 1].CurveLength / 2.0;
            double currStart = pvis[i].Station - pvis[i].CurveLength / 2.0;
            if (prevEnd > currStart + StationEpsilon)
                return FailProfile("overlapping_vertical_curves",
                    $"Đường cong đứng tại PVI {i - 1} (kết thúc {Fmt(prevEnd)}) chồng lấn với PVI {i} (bắt đầu {Fmt(currStart)}).", n);
        }

        return new McpProfileValidationResult(true, "", null, n, curveCount);
    }

    public static McpCorridorOpValidationResult ValidateCorridorSplitStation(
        McpCorridorRegionInfo? region, double splitStation, double minSpan = 1e-3)
    {
        if (region == null)
            return FailCorridor("invalid_region", "Thông tin vùng Corridor bị null.", null, null);
        if (region.HasUnsupportedOverride)
            return FailCorridor("unsupported_region_override", BuildOverrideMessage(region), region, null);
        if (!double.IsFinite(region.StartStation) || !double.IsFinite(region.EndStation) || region.EndStation <= region.StartStation)
            return FailCorridor("invalid_region_range",
                $"Khoảng lý trình vùng '{region.Name}' không hợp lệ ({Fmt(region.StartStation)}..{Fmt(region.EndStation)}).", region, null);
        if (!double.IsFinite(splitStation))
            return FailCorridor("invalid_split_station", "Lý trình tách (splitStation) không hữu hạn.", region, null);

        double span = (!double.IsFinite(minSpan) || minSpan < 0) ? 1e-3 : minSpan;
        if (splitStation <= region.StartStation + span || splitStation >= region.EndStation - span)
            return FailCorridor("split_station_out_of_range",
                $"Lý trình tách {Fmt(splitStation)} phải nằm chặt trong ({Fmt(region.StartStation + span)}, {Fmt(region.EndStation - span)}).", region, null);

        return new McpCorridorOpValidationResult(true, "", null, region, null);
    }

    public static McpCorridorOpValidationResult ValidateCorridorMergeRegions(
        McpCorridorRegionInfo? a, McpCorridorRegionInfo? b, double gapTolerance = 1e-2)
    {
        if (a == null || b == null)
            return FailCorridor("invalid_region", "Cần đủ 2 vùng Corridor hợp lệ để gộp.", a, b);
        if (!double.IsFinite(a.StartStation) || !double.IsFinite(a.EndStation) || a.EndStation <= a.StartStation ||
            !double.IsFinite(b.StartStation) || !double.IsFinite(b.EndStation) || b.EndStation <= b.StartStation)
            return FailCorridor("invalid_region_range", "Khoảng lý trình của ít nhất một vùng Corridor không hợp lệ.", a, b);

        bool aFirst = a.StartStation < b.StartStation || (a.StartStation == b.StartStation && a.EndStation <= b.EndStation);
        McpCorridorRegionInfo first = aFirst ? a : b;
        McpCorridorRegionInfo second = aFirst ? b : a;

        if (first.HasUnsupportedOverride)
            return FailCorridor("unsupported_region_override", BuildOverrideMessage(first), first, second);
        if (second.HasUnsupportedOverride)
            return FailCorridor("unsupported_region_override", BuildOverrideMessage(second), first, second);

        double tol = (!double.IsFinite(gapTolerance) || gapTolerance < 0) ? 1e-2 : gapTolerance;
        if (Math.Abs(first.EndStation - second.StartStation) > tol)
            return FailCorridor("regions_not_adjacent",
                $"Hai vùng '{first.Name}' (kết thúc {Fmt(first.EndStation)}) và '{second.Name}' (bắt đầu {Fmt(second.StartStation)}) không kề nhau (sai số cho phép {Fmt(tol)}).",
                first, second);
        if (!string.Equals((first.AssemblyName ?? "").Trim(), (second.AssemblyName ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
            return FailCorridor("assembly_mismatch",
                $"Hai vùng dùng Assembly khác nhau: '{first.AssemblyName}' và '{second.AssemblyName}'.", first, second);
        if (!string.Equals(first.TargetsFingerprint ?? "", second.TargetsFingerprint ?? "", StringComparison.Ordinal))
            return FailCorridor("incompatible_targets",
                $"Hai vùng '{first.Name}' và '{second.Name}' có cấu hình Targets không tương thích.", first, second);

        return new McpCorridorOpValidationResult(true, "", null, first, second);
    }

    public static McpPipeGeometryResult ComputePipeCentrelineFromInvert(
        double startX, double startY, double startInvert,
        double endX, double endY, double endInvert,
        double innerDiameter, double minLength = 1e-4)
    {
        if (!double.IsFinite(startX) || !double.IsFinite(startY) || !double.IsFinite(startInvert) ||
            !double.IsFinite(endX) || !double.IsFinite(endY) || !double.IsFinite(endInvert) ||
            !double.IsFinite(innerDiameter))
            return FailPipe("non_finite_parameter", "Tham số tọa độ, cao độ đáy cống hoặc đường kính trong không hữu hạn.");
        if (innerDiameter <= 0.0)
            return FailPipe("invalid_inner_diameter", $"Đường kính trong ống ({Fmt(innerDiameter)}) phải > 0.");

        double minLen = (!double.IsFinite(minLength) || minLength <= 0) ? 1e-4 : minLength;
        double length2D = double.Hypot(endX - startX, endY - startY);
        if (!double.IsFinite(length2D) || length2D < minLen)
            return FailPipe("pipe_too_short", $"Chiều dài 2D của ống ({Fmt(length2D)}) nhỏ hơn ngưỡng tối thiểu {Fmt(minLen)}.");

        double halfD = innerDiameter / 2.0;
        double startCenterZ = startInvert + halfD;
        double endCenterZ = endInvert + halfD;
        double dz = endInvert - startInvert;
        double slopePercent = (dz / length2D) * 100.0;
        double length3D = double.Hypot(length2D, dz);

        if (!double.IsFinite(startCenterZ) || !double.IsFinite(endCenterZ) ||
            !double.IsFinite(slopePercent) || !double.IsFinite(length3D))
            return FailPipe("non_finite_parameter", "Kết quả hình học ống vượt giới hạn hữu hạn.");

        return new McpPipeGeometryResult(true, "", null, startCenterZ, endCenterZ, length2D, length3D, slopePercent);
    }

    public static McpStyleImpactReport EvaluateSharedStyleImpact(
        string? styleFamily, string? styleName, IReadOnlyList<McpStyleUsageItem>? users,
        bool allowSharedModify = false, string? cloneToName = null)
    {
        string family = (styleFamily ?? "").Trim();
        string name = (styleName ?? "").Trim();
        string? cloneTarget = string.IsNullOrWhiteSpace(cloneToName) ? null : cloneToName.Trim();

        var list = new List<McpStyleUsageItem>();
        if (users != null)
            foreach (McpStyleUsageItem item in users)
                if (item != null) list.Add(item);

        bool isShared = list.Count > 1;
        if (name.Length == 0)
            return BuildStyleReport(false, "invalid_style_name", "Tên style không được để trống.",
                family, name, isShared, false, "", cloneTarget, list);

        if (cloneTarget != null && string.Equals(cloneTarget, name, StringComparison.OrdinalIgnoreCase))
            return BuildStyleReport(false, "clone_name_same_as_source",
                $"Tên style nhân bản '{cloneTarget}' không được trùng với style nguồn '{name}'.",
                family, name, isShared, false, "", cloneTarget, list);

        bool canModify = !isShared || allowSharedModify;
        string action = cloneTarget != null
            ? "clone_planned"
            : (!isShared ? "safe_direct_edit" : (allowSharedModify ? "allowed_override" : "clone_required"));

        return BuildStyleReport(true, "", null, family, name, isShared, canModify, action, cloneTarget, list);
    }

    private static McpStyleImpactReport BuildStyleReport(
        bool ok, string code, string? msg, string family, string name, bool isShared,
        bool canModify, string action, string? cloneTo, List<McpStyleUsageItem> users) =>
        new()
        {
            Ok = ok, ErrorCode = code, ErrorMessage = msg, StyleFamily = family, StyleName = name,
            UsageCount = users.Count, IsShared = isShared, CanModifyDirectly = canModify,
            RecommendedAction = action, CloneToName = cloneTo, Users = users
        };

    private static McpAlignmentValidationResult FailAlignment(string code, string msg) =>
        new(false, code, msg, 0.0, 0);

    private static McpProfileValidationResult FailProfile(string code, string msg, int pviCount) =>
        new(false, code, msg, pviCount, 0);

    private static McpCorridorOpValidationResult FailCorridor(
        string code, string msg, McpCorridorRegionInfo? first, McpCorridorRegionInfo? second) =>
        new(false, code, msg, first, second);

    private static McpPipeGeometryResult FailPipe(string code, string msg) =>
        new(false, code, msg, 0.0, 0.0, 0.0, 0.0, 0.0);

    private static string BuildOverrideMessage(McpCorridorRegionInfo region) =>
        string.IsNullOrWhiteSpace(region.UnsupportedReason)
            ? $"Vùng Corridor '{region.Name}' có override chưa được hỗ trợ chỉnh sửa tự động."
            : $"Vùng Corridor '{region.Name}' có override không hỗ trợ: {region.UnsupportedReason}";

    private static string Fmt(double v) =>
        double.IsFinite(v) ? v.ToString("0.######", CultureInfo.InvariantCulture) : "NaN";
}
