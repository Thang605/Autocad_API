// (C) Copyright 2026 by T27
// Lõi thuần C# cho Gói 2: kiểm tra độ trung thực kích thước (Dimension Truth QA)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;

namespace MyFirstProject.Shared.Mcp
{
    public sealed class McpDimensionSnapshot
    {
        public string Handle { get; set; } = "";
        public string DimType { get; set; } = "Other";
        public string Space { get; set; } = "model";
        public string Layer { get; set; } = "";
        public bool LayerOff { get; set; }
        public bool LayerFrozen { get; set; }
        public bool LayerNotPlottable { get; set; }
        public double Measurement { get; set; }
        public double? GeometricValue { get; set; }
        public double Dimlfac { get; set; } = 1.0;
        public string? RawTextOverride { get; set; }
        public string? EffectiveText { get; set; }
        public bool IsLinearKind { get; set; }
    }

    public sealed class McpDimensionIssue
    {
        [JsonPropertyName("handle")] public string Handle { get; set; } = "";
        [JsonPropertyName("dim_type")] public string DimType { get; set; } = "";
        [JsonPropertyName("space")] public string Space { get; set; } = "";
        [JsonPropertyName("layer")] public string Layer { get; set; } = "";
        [JsonPropertyName("code")] public string Code { get; set; } = "";
        [JsonPropertyName("severity")] public string Severity { get; set; } = "warning";
        [JsonPropertyName("message")] public string Message { get; set; } = "";
        [JsonPropertyName("geometric_value")] public double? GeometricValue { get; set; }
        [JsonPropertyName("measurement")] public double Measurement { get; set; }
        [JsonPropertyName("dimlfac")] public double Dimlfac { get; set; }
        [JsonPropertyName("displayed_text")] public string DisplayedText { get; set; } = "";
    }

    public sealed class McpDimensionTruthReport
    {
        [JsonPropertyName("total_dimensions")] public int TotalDimensions { get; set; }
        [JsonPropertyName("checked_count")] public int CheckedCount { get; set; }
        [JsonPropertyName("skipped_count")] public int SkippedCount { get; set; }
        [JsonPropertyName("issue_count")] public int IssueCount { get; set; }
        [JsonPropertyName("truncated")] public bool Truncated { get; set; }
        [JsonPropertyName("issues_by_code")] public Dictionary<string, int> IssuesByCode { get; set; } = new();
        [JsonPropertyName("issues")] public List<McpDimensionIssue> Issues { get; set; } = new();
    }

    public static class McpDimensionTruthCore
    {
        private static readonly HashSet<string> SupportedDimTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "Aligned", "Rotated", "Radial", "Diametric", "Angular", "Ordinate"
        };

        private static readonly Regex MTextFormatRegex = new(
            @"\\[LOKlok~P]|\\[A-Za-z][^;\\{}]*;|[{}]|%%[cCpPdDuUoO]",
            RegexOptions.Compiled);

        private static readonly Regex NumberTokenRegex = new(
            @"(?:(?<![A-Za-z0-9])[-+])?\d+(?:[.,]\d+)*",
            RegexOptions.Compiled);

        private static readonly Regex DuplicatePrefixRegex = new(
            @"(%%c\s*%%c|[Øø⌀∅]\s*[Øø⌀∅]|%%c\s*[Øø⌀∅]|[Øø⌀∅]\s*%%c|±\s*±|%%p\s*%%p|%%p\s*±|±\s*%%p|%%d\s*%%d|°\s*°|%%d\s*°|°\s*%%d|(?<![A-Za-z])R\s*R\s*(?:<>|\d))",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static McpDimensionTruthReport Evaluate(
            IReadOnlyList<McpDimensionSnapshot> dims,
            double tolerance = 0.01,
            int maxIssues = 200)
        {
            var report = new McpDimensionTruthReport();
            if (dims == null || dims.Count == 0) return report;

            double tol = (!double.IsFinite(tolerance) || tolerance < 0) ? 0.01 : tolerance;
            int cap = Math.Clamp(maxIssues, 1, 5000);
            report.TotalDimensions = dims.Count;

            foreach (McpDimensionSnapshot dim in dims)
            {
                if (ShouldSkip(dim))
                {
                    report.SkippedCount++;
                    continue;
                }

                report.CheckedCount++;
                EvaluateSingle(dim, tol, cap, report);
            }

            return report;
        }

        public static bool HasDuplicatePrefix(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            return DuplicatePrefixRegex.IsMatch(text);
        }

        public static bool TryExtractFirstNumber(string? text, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string cleaned = MTextFormatRegex.Replace(text, " ");
            Match m = NumberTokenRegex.Match(cleaned);
            if (!m.Success) return false;

            string token = NormalizeNumberToken(m.Value);
            return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && double.IsFinite(value);
        }

        private static bool ShouldSkip(McpDimensionSnapshot? dim)
        {
            if (dim == null) return true;
            string kind = (dim.DimType ?? "").Trim();
            if (kind.Length == 0 ||
                string.Equals(kind, "Other", StringComparison.OrdinalIgnoreCase) ||
                !SupportedDimTypes.Contains(kind))
                return true;

            if (string.Equals(kind, "Ordinate", StringComparison.OrdinalIgnoreCase) &&
                !double.IsFinite(dim.Measurement) && !dim.GeometricValue.HasValue)
                return true;

            return false;
        }

        private static void EvaluateSingle(McpDimensionSnapshot dim, double tol, int cap, McpDimensionTruthReport report)
        {
            if (dim.LayerOff || dim.LayerFrozen || dim.LayerNotPlottable)
            {
                var reasons = new List<string>(3);
                if (dim.LayerOff) reasons.Add("Off");
                if (dim.LayerFrozen) reasons.Add("Frozen");
                if (dim.LayerNotPlottable) reasons.Add("NoPlot");
                AddIssue(report, cap, dim, "hidden_layer", "warning",
                    $"Layer '{dim.Layer}' đang ở trạng thái ẩn/không in ({string.Join(", ", reasons)}).");
            }

            bool badMeasurement = !double.IsFinite(dim.Measurement) || dim.Measurement <= 1e-9;
            bool badGeo = dim.GeometricValue.HasValue && (!double.IsFinite(dim.GeometricValue.Value) || dim.GeometricValue.Value <= 1e-9);
            if (badMeasurement || badGeo)
            {
                AddIssue(report, cap, dim, "zero_or_degenerate", "error",
                    $"Kích thước suy biến hoặc bằng 0 (Measurement={FormatNum(dim.Measurement)}, Geometric={FormatNullableNum(dim.GeometricValue)}).");
            }

            if (dim.IsLinearKind && (!double.IsFinite(dim.Dimlfac) || Math.Abs(dim.Dimlfac - 1.0) > 1e-6))
            {
                AddIssue(report, cap, dim, "dimlfac_mismatch", "warning",
                    $"Hệ số DIMLFAC khác 1.0 ({FormatNum(dim.Dimlfac)}) trên kích thước tuyến tính.");
            }

            if (HasDuplicatePrefix(dim.RawTextOverride) || HasDuplicatePrefix(dim.EffectiveText))
            {
                AddIssue(report, cap, dim, "duplicate_prefix", "warning",
                    $"Văn bản kích thước chứa ký hiệu tiền tố bị lặp ('{GetDisplayedText(dim)}').");
            }

            EvaluateTextOverride(dim, tol, cap, report);

            if (dim.IsLinearKind && dim.GeometricValue.HasValue &&
                double.IsFinite(dim.GeometricValue.Value) && double.IsFinite(dim.Measurement))
            {
                double drift = Math.Abs(dim.GeometricValue.Value - dim.Measurement);
                if (drift > Math.Max(tol, 1e-4))
                {
                    AddIssue(report, cap, dim, "geometry_measurement_drift", "error",
                        $"Sai lệch giữa hình học Defpoints ({FormatNum(dim.GeometricValue.Value)}) và Measurement ({FormatNum(dim.Measurement)}), lệch={FormatNum(drift)}.");
                }
            }
        }

        private static void EvaluateTextOverride(McpDimensionSnapshot dim, double tol, int cap, McpDimensionTruthReport report)
        {
            string? raw = dim.RawTextOverride;
            if (string.IsNullOrEmpty(raw)) return;

            if (string.IsNullOrWhiteSpace(raw))
            {
                AddIssue(report, cap, dim, "suppressed_text", "warning",
                    "TextOverride chỉ chứa khoảng trắng làm ẩn chữ kích thước.");
                return;
            }

            if (raw.Contains("<>", StringComparison.Ordinal))
                return;

            if (!TryExtractFirstNumber(raw, out double overrideVal))
            {
                AddIssue(report, cap, dim, "non_numeric_override", "warning",
                    $"TextOverride ghi đè cứng không chứa '<>' và không có giá trị số ('{raw}').");
                return;
            }

            double safeDimlfac = double.IsFinite(dim.Dimlfac) ? dim.Dimlfac : 1.0;
            double? expected = dim.GeometricValue.HasValue && double.IsFinite(dim.GeometricValue.Value)
                ? dim.GeometricValue.Value
                : (double.IsFinite(dim.Measurement) ? dim.Measurement * safeDimlfac : (double?)null);

            if (!expected.HasValue || !double.IsFinite(expected.Value))
                return;

            double diff = Math.Abs(overrideVal - expected.Value);
            if (diff > Math.Max(tol, 1e-6))
            {
                AddIssue(report, cap, dim, "lying_override", "error",
                    $"TextOverride ghi đè sai số đo: hiển thị {FormatNum(overrideVal)} nhưng giá trị thực {FormatNum(expected.Value)} (lệch={FormatNum(diff)}).");
            }
        }

        private static void AddIssue(
            McpDimensionTruthReport report,
            int cap,
            McpDimensionSnapshot dim,
            string code,
            string severity,
            string message)
        {
            report.IssueCount++;
            report.IssuesByCode[code] = report.IssuesByCode.TryGetValue(code, out int count) ? count + 1 : 1;

            if (report.Issues.Count >= cap)
            {
                report.Truncated = true;
                return;
            }

            report.Issues.Add(new McpDimensionIssue
            {
                Handle = dim.Handle ?? "",
                DimType = dim.DimType ?? "",
                Space = dim.Space ?? "model",
                Layer = dim.Layer ?? "",
                Code = code,
                Severity = severity,
                Message = message,
                GeometricValue = dim.GeometricValue,
                Measurement = dim.Measurement,
                Dimlfac = dim.Dimlfac,
                DisplayedText = GetDisplayedText(dim)
            });
        }

        private static string GetDisplayedText(McpDimensionSnapshot dim)
        {
            if (!string.IsNullOrEmpty(dim.EffectiveText)) return dim.EffectiveText;
            if (!string.IsNullOrEmpty(dim.RawTextOverride)) return dim.RawTextOverride;
            return double.IsFinite(dim.Measurement) ? FormatNum(dim.Measurement) : "";
        }

        private static string NormalizeNumberToken(string raw)
        {
            int lastComma = raw.LastIndexOf(',');
            int lastDot = raw.LastIndexOf('.');
            if (lastComma >= 0 && lastDot >= 0)
            {
                return lastComma > lastDot
                    ? raw.Replace(".", "").Replace(',', '.')
                    : raw.Replace(",", "");
            }
            if (lastComma >= 0)
            {
                int firstComma = raw.IndexOf(',');
                return firstComma == lastComma ? raw.Replace(',', '.') : raw.Replace(",", "");
            }
            if (lastDot >= 0)
            {
                int firstDot = raw.IndexOf('.');
                return firstDot == lastDot ? raw : raw.Replace(".", "");
            }
            return raw;
        }

        private static string FormatNum(double v) =>
            double.IsFinite(v) ? v.ToString("0.####", CultureInfo.InvariantCulture) : "NaN";

        private static string FormatNullableNum(double? v) =>
            v.HasValue ? FormatNum(v.Value) : "null";
    }
}
