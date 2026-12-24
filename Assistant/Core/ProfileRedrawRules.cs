using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Civil3D.Assistant;

public static class ProfileRedrawRules
{
    private const double Eps = 1e-6;

    public sealed record CoordinationAudit(JsonArray Items, JsonArray Warnings);

    public static JsonArray ValidateAndComputePvis(JsonArray? rawPvis, double alignmentStart, double alignmentEnd, double tolerance = 1e-3)
    {
        if (rawPvis is not { Count: >= 2 and <= 2000 })
            throw new ArgumentException("Đường đỏ cần từ 2 đến 2.000 đỉnh PVI.");
        if (!double.IsFinite(alignmentStart) || !double.IsFinite(alignmentEnd) || alignmentEnd <= alignmentStart)
            throw new ArgumentException("Phạm vi lý trình tuyến không hợp lệ.");

        int n = rawPvis.Count;
        var stations = new double[n];
        var elevations = new double[n];
        var curves = new double[n];
        for (int i = 0; i < n; i++)
        {
            if (rawPvis[i] is not JsonObject item) throw new ArgumentException($"PVI thứ {i + 1} không hợp lệ.");
            stations[i] = ReadDouble(item, "station", $"lý trình PVI {i + 1}");
            elevations[i] = ReadDouble(item, "elevation", $"cao độ PVI {i + 1}");
            curves[i] = item["curve_length"] == null ? 0.0 : ReadDouble(item, "curve_length", $"chiều dài cong PVI {i + 1}");
            if (curves[i] < 0.0) throw new ArgumentException($"PVI thứ {i + 1} có chiều dài cong đứng âm.");
            if ((i == 0 || i == n - 1) && curves[i] > 0.0)
                throw new ArgumentException("PVI đầu và cuối tuyến bắt buộc có chiều dài cong đứng bằng 0.");
            if (stations[i] < alignmentStart - tolerance || stations[i] > alignmentEnd + tolerance)
                throw new ArgumentException($"PVI tại {stations[i]:F3} m nằm ngoài phạm vi tuyến [{alignmentStart:F3}; {alignmentEnd:F3}] m.");
            if (i > 0 && stations[i] <= stations[i - 1] + Eps)
                throw new ArgumentException($"Lý trình PVI thứ {i + 1} ({stations[i]:F3} m) phải tăng nghiêm ngặt.");
            if (i > 0 && stations[i - 1] + curves[i - 1] / 2.0 > stations[i] - curves[i] / 2.0 + Eps)
                throw new ArgumentException($"Cong đứng chồng lấn giữa PVI {stations[i - 1]:F3} m và {stations[i]:F3} m.");
        }

        var output = new JsonArray();
        for (int i = 0; i < n; i++)
        {
            double gIn = i == 0 ? 0.0 : 100.0 * (elevations[i] - elevations[i - 1]) / (stations[i] - stations[i - 1]);
            double gOut = i == n - 1 ? 0.0 : 100.0 * (elevations[i + 1] - elevations[i]) / (stations[i + 1] - stations[i]);
            output.Add(new JsonObject
            {
                ["index"] = i, ["station"] = stations[i], ["elevation"] = elevations[i],
                ["curve_length"] = curves[i], ["grade_in_pct"] = Math.Round(gIn, 6), ["grade_out_pct"] = Math.Round(gOut, 6)
            });
        }
        return output;
    }

    public static double ElevationAt(JsonArray rawPvis, double station)
    {
        var pvis = ValidateAndComputePvis(rawPvis, FirstStation(rawPvis), LastStation(rawPvis));
        int n = pvis.Count;
        double s0 = ReadDouble(pvis[0]!.AsObject(), "station", "start");
        double sN = ReadDouble(pvis[n - 1]!.AsObject(), "station", "end");
        if (!double.IsFinite(station) || station < s0 - 1e-6 || station > sN + 1e-6)
            throw new ArgumentException($"Lý trình {station:F3} m nằm ngoài đường đỏ.");
        if (station <= s0) return ReadDouble(pvis[0]!.AsObject(), "elevation", "z0");
        if (station >= sN) return ReadDouble(pvis[n - 1]!.AsObject(), "elevation", "zN");

        for (int i = 1; i < n - 1; i++)
        {
            var p = pvis[i]!.AsObject();
            double pSta = ReadDouble(p, "station", "s"), pZ = ReadDouble(p, "elevation", "z"), len = ReadDouble(p, "curve_length", "L");
            if (len <= 0.0) continue;
            double begin = pSta - len / 2.0, end = pSta + len / 2.0;
            if (station >= begin && station <= end)
            {
                var prev = pvis[i - 1]!.AsObject(); var next = pvis[i + 1]!.AsObject();
                double gIn = (pZ - ReadDouble(prev, "elevation", "z")) / (pSta - ReadDouble(prev, "station", "s"));
                double gOut = (ReadDouble(next, "elevation", "z") - pZ) / (ReadDouble(next, "station", "s") - pSta);
                double x = station - begin;
                return pZ + gIn * (station - pSta) + (gOut - gIn) * (x * x) / (2.0 * len);
            }
        }
        for (int i = 1; i < n; i++)
        {
            var a = pvis[i - 1]!.AsObject(); var b = pvis[i]!.AsObject();
            double sa = ReadDouble(a, "station", "sa"), sb = ReadDouble(b, "station", "sb");
            if (station <= sb)
            {
                double za = ReadDouble(a, "elevation", "za"), zb = ReadDouble(b, "elevation", "zb");
                return za + (zb - za) * (station - sa) / (sb - sa);
            }
        }
        return ReadDouble(pvis[n - 1]!.AsObject(), "elevation", "zN");
    }

    public static CoordinationAudit AuditHorizontalCoordination(JsonArray rawPvis, JsonArray? horizontalCurves, double tolerance = 0.01)
    {
        var pvis = ValidateAndComputePvis(rawPvis, FirstStation(rawPvis), LastStation(rawPvis));
        var items = new JsonArray();
        var warnings = new JsonArray();
        if (horizontalCurves == null || horizontalCurves.Count == 0) return new(items, warnings);

        for (int i = 1; i < pvis.Count - 1; i++)
        {
            var p = pvis[i]!.AsObject();
            double sta = ReadDouble(p, "station", "station");
            foreach (var node in horizontalCurves)
            {
                if (node is not JsonObject curve) continue;
                double cStart = ReadDouble(curve, "start_station", "start_station");
                double cEnd = ReadDouble(curve, "end_station", "end_station");
                if (sta < cStart - Eps || sta > cEnd + Eps) continue;
                double pBisector = ReadDouble(curve, "bisector_p_station", "bisector_p_station");
                double diff = Math.Round(sta - pBisector, 4);
                bool matched = Math.Abs(diff) <= tolerance;
                double gIn = ReadDouble(p, "grade_in_pct", "grade_in_pct"), gOut = ReadDouble(p, "grade_out_pct", "grade_out_pct");
                items.Add(new JsonObject
                {
                    ["pvi_index"] = i, ["pvi_station"] = sta, ["bisector_p_station"] = pBisector,
                    ["curve_start"] = cStart, ["curve_end"] = cEnd, ["deviation_m"] = diff,
                    ["grade_in_pct"] = gIn, ["grade_out_pct"] = gOut, ["matched_bisector_p"] = matched
                });
                if (!matched)
                    warnings.Add($"PVI tại lý trình {sta:F3} m nằm trong cong nằm [{cStart:F3}; {cEnd:F3}] m nhưng lệch {diff:+0.000;-0.000;0.000} m so với cọc phân giác P ({pBisector:F3} m); dốc hai bên {gIn:F2}% / {gOut:F2}%.");
            }
        }
        return new(items, warnings);
    }

    public static JsonArray ValidateBandBindings(string fgMode, JsonArray bandItems, IReadOnlyList<string>? dataBands)
    {
        if (fgMode is not ("none" or "use_existing" or "create_layout" or "redraw_pvis"))
            throw new ArgumentException("Chế độ đường đỏ fg_mode không hợp lệ.");
        bool surveyOnly = fgMode == "none";
        var pairs = dataBands ?? [];
        int pairIndex = 0;
        var mapped = new JsonArray();
        int totalDataBands = bandItems.OfType<JsonObject>().Count(b => b.Text("band_type") == "ProfileData");
        if (pairs.Count != totalDataBands)
            throw new ArgumentException($"Bộ bảng có {totalDataBands} hàng ProfileData nhưng data_bands truyền {pairs.Count} cặp nguồn.");

        foreach (var item in bandItems.OfType<JsonObject>())
        {
            string type = item.Text("band_type"), style = item.Text("band_style");
            string p1 = "", p2 = "", pair = "";
            if (type == "VerticalGeometry")
            {
                if (surveyOnly)
                    throw new ArgumentException($"Hồ sơ chưa có đường đỏ FG; không dùng bộ bảng chứa hàng hình học đường đỏ '{style}'.");
                p1 = "FG";
            }
            else if (type == "ProfileData")
            {
                if (surveyOnly && IsDesignBandStyle(style))
                    throw new ArgumentException($"Hồ sơ chỉ có địa hình tự nhiên; không dùng số đo khảo sát để điền hàng thiết kế '{style}'.");
                pair = pairs[pairIndex++].Trim().ToUpperInvariant();
                if (pair is not ("EG/EG" or "EG/FG" or "FG/EG" or "FG/FG"))
                    throw new ArgumentException($"Cặp nguồn '{pair}' không hợp lệ; chỉ dùng EG/EG, EG/FG, FG/EG hoặc FG/FG.");
                if (surveyOnly && pair.Contains("FG", StringComparison.Ordinal))
                    throw new ArgumentException("Hồ sơ chưa có đường đỏ FG; chỉ được gán EG/EG cho bộ bảng khảo sát.");
                p1 = pair[..2]; p2 = pair[3..];
            }
            else if (type != "HorizontalGeometry")
                throw new ArgumentException($"Chưa hỗ trợ loại hàng bảng '{type}' ({style}).");

            mapped.Add(new JsonObject
            {
                ["side"] = item.Text("side"), ["index"] = item["index"]?.DeepClone() ?? 0,
                ["band_type"] = type, ["band_style"] = style,
                ["show_labels"] = item["show_labels"]?.GetValue<bool>() ?? true,
                ["pair"] = pair, ["profile1_role"] = p1, ["profile2_role"] = p2
            });
        }
        return mapped;
    }

    public static bool VerifyReadback(JsonObject plan, JsonObject result, JsonObject after)
    {
        if (after.Text("status") != "ok" || after.Text("document_id") != plan.Text("document_id") ||
            !after.Text("alignment_handle").Equals(plan.Text("alignment_handle"), StringComparison.OrdinalIgnoreCase))
            return false;
        if (plan.Text("view_mode") == "recreate_existing" && plan.Text("replace_view_handle").Length > 0 &&
            after["replaced_view_erased"]?.GetValue<bool>() != true)
            return false;
        string egHandle = result.Text("eg_handle"), fgHandle = result.Text("fg_handle"), fgMode = plan.Text("fg_mode");
        if (egHandle.Length == 0 || (fgMode != "none" && fgHandle.Length == 0)) return false;
        if (!VerifyViewAndEg(plan, result.Text("view_handle"), egHandle, fgHandle, fgMode, after)) return false;
        if (fgMode is "create_layout" or "redraw_pvis" && !VerifyFg(plan, fgHandle, after["fg"] as JsonObject)) return false;
        return VerifyBands(plan, egHandle, fgHandle, after["bands"] as JsonArray);
    }

    private static bool VerifyViewAndEg(JsonObject plan, string viewHandle, string egHandle, string fgHandle, string fgMode, JsonObject after)
    {
        if (after["view"] is not JsonObject view || after["eg"] is not JsonObject eg) return false;
        if (!view.Text("handle").Equals(viewHandle, StringComparison.OrdinalIgnoreCase) ||
            view.Text("name") != plan.Text("view_name") || view.Text("style") != plan.Text("view_style") ||
            !view.Text("layer").Equals(plan.Text("layer"), StringComparison.OrdinalIgnoreCase)) return false;
        if (plan["location"] is JsonArray wantLoc && view["location"] is JsonArray gotLoc && wantLoc.Count >= 2 && gotLoc.Count >= 2)
        {
            if (Math.Abs(wantLoc[0]!.GetValue<double>() - gotLoc[0]!.GetValue<double>()) > 1e-2 ||
                Math.Abs(wantLoc[1]!.GetValue<double>() - gotLoc[1]!.GetValue<double>()) > 1e-2) return false;
        }
        else return false;
        if (view["visible_profiles"] is not JsonArray vis) return false;
        var drawn = vis.Select(x => x?.GetValue<string>() ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!drawn.Contains(egHandle) || (fgMode != "none" && !drawn.Contains(fgHandle)) || (fgMode == "none" && drawn.Count != 1))
            return false;
        if (!eg.Text("handle").Equals(egHandle, StringComparison.OrdinalIgnoreCase)) return false;
        if (plan.Text("eg_mode") == "create_from_surface" &&
            (eg["is_dynamic_surface"]?.GetValue<bool>() != true ||
             (eg["surface_max_diff"] is JsonValue diff && diff.TryGetValue<double>(out double d) && d > 0.02)))
            return false;
        return true;
    }

    private static bool VerifyFg(JsonObject plan, string fgHandle, JsonObject? fg)
    {
        if (fg == null || !fg.Text("handle").Equals(fgHandle, StringComparison.OrdinalIgnoreCase) ||
            plan["pvis"] is not JsonArray expected || fg["pvis"] is not JsonArray actual || expected.Count != actual.Count)
            return false;
        for (int i = 0; i < expected.Count; i++)
        {
            var w = expected[i]!.AsObject(); var g = actual[i]!.AsObject();
            double wCurve = w["curve_length"] == null ? 0.0 : ReadDouble(w, "curve_length", "L");
            double gCurve = g["curve_length"] == null ? 0.0 : ReadDouble(g, "curve_length", "L");
            if (Math.Abs(ReadDouble(w, "station", "s") - ReadDouble(g, "station", "s")) > 1e-3 ||
                Math.Abs(ReadDouble(w, "elevation", "z") - ReadDouble(g, "elevation", "z")) > 1e-3 ||
                Math.Abs(wCurve - gCurve) > 1e-3) return false;
        }
        return true;
    }

    private static bool VerifyBands(JsonObject plan, string egHandle, string fgHandle, JsonArray? actualBands)
    {
        if (plan["band_bindings"] is not JsonArray expected || actualBands == null || expected.Count != actualBands.Count)
            return false;
        string slg = plan.Text("sample_line_group_handle");
        for (int i = 0; i < expected.Count; i++)
        {
            var w = expected[i]!.AsObject(); var g = actualBands[i]!.AsObject();
            if (w.Text("band_style") != g.Text("band_style") ||
                (w["show_labels"]?.GetValue<bool>() ?? true) != (g["show_labels"]?.GetValue<bool>() ?? false)) return false;
            string want1 = RoleHandle(w.Text("profile1_role"), egHandle, fgHandle);
            string want2 = RoleHandle(w.Text("profile2_role"), egHandle, fgHandle);
            if (want1.Length > 0 && !g.Text("profile1_handle").Equals(want1, StringComparison.OrdinalIgnoreCase)) return false;
            if (want2.Length > 0 && !g.Text("profile2_handle").Equals(want2, StringComparison.OrdinalIgnoreCase)) return false;
            if (slg.Length > 0 && w["use_sample_line_group"]?.GetValue<bool>() == true &&
                !g.Text("sample_line_group_handle").Equals(slg, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    private static string RoleHandle(string role, string eg, string fg) => role switch { "EG" => eg, "FG" => fg, _ => "" };

    private static bool IsDesignBandStyle(string style)
    {
        string norm = FoldAscii(style);
        return norm.Contains("thiet ke") || norm.Contains("duong do") || norm.Contains("dao dap") ||
               norm.Contains("chenh cao") || norm.Contains("design") || norm.Contains("cut") || norm.Contains("fill");
    }

    private static string FoldAscii(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char ch in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch switch { 'đ' or 'Đ' => 'd', _ => char.ToLowerInvariant(ch) });
        }
        return sb.ToString();
    }

    private static double FirstStation(JsonArray rawPvis) =>
        rawPvis is { Count: > 0 } && rawPvis[0] is JsonObject first ? ReadDouble(first, "station", "start") : 0.0;

    private static double LastStation(JsonArray rawPvis) =>
        rawPvis is { Count: > 1 } && rawPvis[^1] is JsonObject last ? ReadDouble(last, "station", "end") : 1.0;

    private static double ReadDouble(JsonObject obj, string key, string label)
    {
        if (obj[key] is JsonValue val)
        {
            if (val.TryGetValue<double>(out double d) && double.IsFinite(d)) return d;
            if (val.TryGetValue<int>(out int n)) return n;
            if (val.TryGetValue<long>(out long l)) return l;
        }
        throw new ArgumentException($"Thiếu hoặc sai số thực hữu hạn cho {label}.");
    }
}
