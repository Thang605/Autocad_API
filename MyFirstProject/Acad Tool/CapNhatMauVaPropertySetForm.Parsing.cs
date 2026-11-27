// (C) Copyright 2026 by T27
//
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using DrawingColor = System.Drawing.Color;

namespace Civil3DCsharp
{
    /// <summary>
    /// Model dữ liệu cho mỗi dòng Layer trong bảng cập nhật Màu và Property Set theo chuẩn BIM
    /// </summary>
    public class LayerBimRowModel
    {
        public bool IsSelected { get; set; } = false;
        public string LayerName { get; set; } = "";

        public int SolidCount { get; set; } = 0;
        public int SurfaceCount { get; set; } = 0;
        public int TotalEntityCount => SolidCount + SurfaceCount;
        public string SelectedPresetCode { get; set; } = "";
        public string CauKien { get; set; } = "";
        public string VatLieu { get; set; } = "";
        public string DoChat { get; set; } = "";
        public double? BeDay { get; set; } = 0.0;
        public string HangMuc { get; set; } = CapNhatMauVaPropertySetCmd.DefaultCategoryName;

        public byte? NewR { get; set; }
        public byte? NewG { get; set; }
        public byte? NewB { get; set; }

        public DrawingColor CurrentColor { get; set; }
        public string CurrentColorDesc { get; set; } = "";
        public string CurrentDescription { get; set; } = "";
        public string Linetype { get; set; } = "";
        public bool IsLocked { get; set; }
        public bool IsFrozen { get; set; }
        public bool IsOff { get; set; }

        public DrawingColor? NewColor => (NewR.HasValue && NewG.HasValue && NewB.HasValue)
            ? DrawingColor.FromArgb(NewR.Value, NewG.Value, NewB.Value)
            : (DrawingColor?)null;
        public string NewRgbText => (NewR.HasValue && NewG.HasValue && NewB.HasValue)
            ? $"({NewR.Value}, {NewG.Value}, {NewB.Value})"
            : "---";
        public string NewHexText => (NewR.HasValue && NewG.HasValue && NewB.HasValue)
            ? $"#{NewR.Value:X2}{NewG.Value:X2}{NewB.Value:X2}"
            : "---";
        public string BeDayText => BeDay.HasValue ? BeDay.Value.ToString("0.###", CultureInfo.InvariantCulture) : "0";
    }

    /// <summary>
    /// Lưu vết trạng thái cho Layer giữa các lần chạy
    /// </summary>
    public class LayerBimSavedState
    {
        public string PresetCode { get; set; } = "";
        public string CauKien { get; set; } = "";
        public string VatLieu { get; set; } = "";
        public string DoChat { get; set; } = "";
        public double? BeDay { get; set; }
        public string HangMuc { get; set; } = "";
        public byte? R { get; set; }
        public byte? G { get; set; }
        public byte? B { get; set; }
        public bool IsSelected { get; set; }
    }

    public partial class CapNhatMauVaPropertySetForm
    {
        public class LayerBimInfo
        {
            public string CauKien { get; set; } = "";
            public string VatLieu { get; set; } = "";
            public double BeDay { get; set; } = 0.0;
            public bool HasThicknessDeclared { get; set; } = false;
        }

        /// <summary>
        /// Thử phân tích chuỗi text thành số đo Bề dày kết cấu (đơn vị mét).
        /// Chuỗi số không kèm đơn vị/tiền tố chỉ nhận khi 0 &lt;= val &lt;= 5.0 (tránh nhầm cỡ hạt 12.5, 16, 19, 25, 37.5).
        /// </summary>
        public static bool TryParseThickness(string text, out double thickness)
        {
            thickness = 0.0;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string s = text.Trim();
            bool hasPrefixOrUnit = false;

            if (s.StartsWith("h=", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("d=", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("t=", StringComparison.OrdinalIgnoreCase))
            {
                hasPrefixOrUnit = true;
                s = s.Substring(2).Trim();
            }
            else if (s.StartsWith("h", StringComparison.OrdinalIgnoreCase) && s.Length > 1 && (char.IsDigit(s[1]) || s[1] == '.' || s[1] == ','))
            {
                hasPrefixOrUnit = true;
                s = s.Substring(1).Trim();
            }

            bool isCm = false;
            bool isMm = false;
            if (s.EndsWith("cm", StringComparison.OrdinalIgnoreCase))
            {
                hasPrefixOrUnit = true;
                isCm = true;
                s = s.Substring(0, s.Length - 2).Trim();
            }
            else if (s.EndsWith("mm", StringComparison.OrdinalIgnoreCase))
            {
                hasPrefixOrUnit = true;
                isMm = true;
                s = s.Substring(0, s.Length - 2).Trim();
            }
            else if (s.EndsWith("m", StringComparison.OrdinalIgnoreCase))
            {
                hasPrefixOrUnit = true;
                s = s.Substring(0, s.Length - 1).Trim();
            }

            s = s.Replace(',', '.');
            if (!double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out double val) || val < 0)
            {
                return false;
            }

            if (isCm) val /= 100.0;
            else if (isMm) val /= 1000.0;

            if (!hasPrefixOrUnit && val > 5.0)
            {
                return false;
            }

            thickness = Math.Round(val, 3);
            return true;
        }

        public static void SplitCodeAndThickness(string? rawCode, out string cleanCode, out double thickness, out bool hasThickness)
        {
            cleanCode = "";
            thickness = 0.0;
            hasThickness = false;
            if (string.IsNullOrWhiteSpace(rawCode)) return;

            string normalized = NormalizeTrailingDecimalThickness(rawCode.Trim());
            int lastSep = normalized.LastIndexOf('_');
            if (lastSep > 0)
            {
                string prefix = normalized.Substring(0, lastSep).Trim();
                string tail = normalized.Substring(lastSep + 1).Trim();
                if (!string.IsNullOrEmpty(prefix) && TryParseThickness(tail, out double thk))
                {
                    cleanCode = CleanLinkCodeSeparators(prefix);
                    thickness = thk;
                    hasThickness = thk > 0.00001;
                    return;
                }
            }

            cleanCode = CleanLinkCodeSeparators(rawCode.Trim());
        }

        private static string NormalizeTrailingDecimalThickness(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";
            string s = Regex.Replace(input, @"_(\d+)\s*,\s*(\d{1,3})$", "_$1.$2");
            s = Regex.Replace(s, @"_0_\s*(\d{1,3})$", "_0.$1");
            s = Regex.Replace(s, @"_([1-5])_\s+(\d{1,3})$", "_$1.$2");
            return s;
        }

        private static string CleanLinkCodeSeparators(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return "";
            if (code.StartsWith("L_", StringComparison.Ordinal) || code.Contains("_ L_", StringComparison.Ordinal))
            {
                return code.Replace("_ ", ", ").Trim();
            }
            return code.Trim();
        }

        private static string CollapseLinkSep(string s) => s.Replace("_ ", "_");

        public static bool IsEarthShoulderOrSlopeComponent(string? cauKien)
        {
            if (string.IsNullOrWhiteSpace(cauKien)) return false;
            string norm = BimPresetManager.NormalizeCompact(cauKien);
            return norm == "LEDAT" || norm == "TALUY";
        }

        private static LayerBimInfo FinalizeLayerBimInfo(LayerBimInfo info)
        {
            if (IsEarthShoulderOrSlopeComponent(info.CauKien))
            {
                info.VatLieu = "Đất nền";
            }
            return info;
        }

        public static LayerBimInfo ParseLayerName(string layerName) => ParseLayerName(layerName, null);

        public static LayerBimInfo ParseLayerName(string layerName, IEnumerable<string>? allLayerNames)
            => FinalizeLayerBimInfo(ParseLayerNameCore(layerName, allLayerNames));

        private static LayerBimInfo ParseLayerNameCore(string layerName, IEnumerable<string>? allLayerNames)
        {
            var result = new LayerBimInfo();
            if (string.IsNullOrWhiteSpace(layerName)) return result;

            string trimmed = layerName.Trim();

            // A. Đối chiếu với sibling layer dạng Civil 3D (<Subassembly>-<Code>) trong cùng bản vẽ
            if (allLayerNames != null && TrySplitUsingSiblingDashLayer(trimmed, allLayerNames, result))
            {
                return result;
            }

            // B. Xử lý mẫu lặp tên không có code (<X>_<X>-) và mẫu kết thúc bằng '-' (<X>-)
            if (trimmed.EndsWith("-", StringComparison.Ordinal) && trimmed.Length > 1)
            {
                string withoutTrailingDash = trimmed.Substring(0, trimmed.Length - 1).Trim();
                int midIdx = withoutTrailingDash.Length / 2;
                if (withoutTrailingDash.Length >= 3 &&
                    withoutTrailingDash.Length % 2 == 1 &&
                    withoutTrailingDash[midIdx] == '_' &&
                    string.Equals(
                        withoutTrailingDash.Substring(0, midIdx).Trim(),
                        withoutTrailingDash.Substring(midIdx + 1).Trim(),
                        StringComparison.OrdinalIgnoreCase))
                {
                    result.CauKien = withoutTrailingDash.Substring(0, midIdx).Trim();
                    result.VatLieu = "";
                    return result;
                }

                result.CauKien = withoutTrailingDash;
                result.VatLieu = "";
                return result;
            }

            // C. Xử lý tên layer gốc của Civil 3D dạng <Subassembly>-<Code>
            if (TrySplitCivil3dDashLayer(trimmed, result))
            {
                return result;
            }

            // D. Xử lý chuỗi Link Code (_L_...) khi không có sibling layer
            Match linkMatch = Regex.Match(trimmed, @"_(?=L_[A-Za-z0-9%])");
            if (linkMatch.Success && linkMatch.Index > 0)
            {
                string left = trimmed.Substring(0, linkMatch.Index).Trim();
                string rawLink = trimmed.Substring(linkMatch.Index + 1).Trim();
                if (!string.IsNullOrEmpty(left) && !string.IsNullOrEmpty(rawLink))
                {
                    SplitCodeAndThickness(rawLink, out string cleanLink, out double thk, out bool hasThk);
                    result.CauKien = left;
                    result.VatLieu = cleanLink;
                    result.BeDay = thk;
                    result.HasThicknessDeclared = hasThk;
                    return result;
                }
            }

            // E. Chuẩn hóa bề dày thập phân bị tách và phân tích theo '_'
            string normalized = NormalizeTrailingDecimalThickness(trimmed);
            string[] parts = normalized.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length >= 3 && TryParseThickness(parts[^1], out double thkStd))
            {
                result.BeDay = thkStd;
                result.HasThicknessDeclared = thkStd > 0.00001;
                result.VatLieu = CleanLinkCodeSeparators(parts[^2].Trim());
                result.CauKien = parts.Length == 3
                    ? parts[0].Trim()
                    : string.Join("_", parts.Take(parts.Length - 2)).Trim();
                return result;
            }

            if (parts.Length == 2)
            {
                if (TryParseThickness(parts[1], out double thk2))
                {
                    result.CauKien = parts[0].Trim();
                    result.VatLieu = parts[0].Trim();
                    result.BeDay = thk2;
                    result.HasThicknessDeclared = thk2 > 0.00001;
                }
                else if (IsBareNumber(parts[1]))
                {
                    result.CauKien = parts[0].Trim();
                    result.VatLieu = $"{parts[0].Trim()} {parts[1].Trim()}";
                }
                else
                {
                    result.CauKien = parts[0].Trim();
                    result.VatLieu = CleanLinkCodeSeparators(parts[1].Trim());
                }
                return result;
            }

            if (parts.Length > 2)
            {
                if (IsBareNumber(parts[^1]))
                {
                    result.VatLieu = CleanLinkCodeSeparators($"{parts[^2].Trim()} {parts[^1].Trim()}");
                    result.CauKien = string.Join("_", parts.Take(parts.Length - 2)).Trim();
                }
                else
                {
                    result.VatLieu = CleanLinkCodeSeparators(parts[^1].Trim());
                    result.CauKien = string.Join("_", parts.Take(parts.Length - 1)).Trim();
                }
                return result;
            }

            result.CauKien = trimmed;
            result.VatLieu = trimmed;

            double? fallbackThk = ExtractLegacyBeDayRegex(trimmed);
            if (fallbackThk.HasValue && fallbackThk.Value > 0.00001)
            {
                result.BeDay = fallbackThk.Value;
                result.HasThicknessDeclared = true;
            }
            return result;
        }

        private static bool TrySplitUsingSiblingDashLayer(string trimmed, IEnumerable<string> allLayerNames, LayerBimInfo result)
        {
            string collapsedTrimmed = CollapseLinkSep(trimmed);

            foreach (string rawOther in allLayerNames)
            {
                if (string.IsNullOrWhiteSpace(rawOther)) continue;
                string other = rawOther.Trim();
                if (string.Equals(other, trimmed, StringComparison.OrdinalIgnoreCase)) continue;

                if (other.EndsWith("-", StringComparison.Ordinal) && other.Length > 1)
                {
                    string sub = other.Substring(0, other.Length - 1).Trim();
                    if (!string.IsNullOrEmpty(sub) &&
                        string.Equals(trimmed, $"{sub}_{sub}-", StringComparison.OrdinalIgnoreCase))
                    {
                        result.CauKien = sub;
                        result.VatLieu = "";
                        return true;
                    }
                    continue;
                }

                int dashIdx = other.IndexOf('-');
                while (dashIdx > 0 && dashIdx < other.Length - 1)
                {
                    if (other[dashIdx - 1] != ' ' && other[dashIdx + 1] != ' ')
                    {
                        string left = other.Substring(0, dashIdx).Trim();
                        string right = other.Substring(dashIdx + 1).Trim();
                        if (!string.IsNullOrEmpty(left) && !string.IsNullOrEmpty(right))
                        {
                            string candidate = CollapseLinkSep($"{left}_{right}");
                            if (string.Equals(collapsedTrimmed, candidate, StringComparison.OrdinalIgnoreCase) &&
                                trimmed.Length > left.Length + 1 &&
                                trimmed[left.Length] == '_')
                            {
                                string rawCode = trimmed.Substring(left.Length + 1).Trim();
                                SplitCodeAndThickness(rawCode, out string cleanCode, out double thk, out bool hasThk);
                                result.CauKien = left;
                                result.VatLieu = cleanCode;
                                result.BeDay = thk;
                                result.HasThicknessDeclared = hasThk;
                                return true;
                            }
                        }
                    }
                    dashIdx = other.IndexOf('-', dashIdx + 1);
                }
            }

            return false;
        }

        private static bool TrySplitCivil3dDashLayer(string trimmed, LayerBimInfo result)
        {
            int dashIdx = trimmed.IndexOf('-');
            while (dashIdx > 0)
            {
                bool noSpaceBefore = trimmed[dashIdx - 1] != ' ';
                bool noSpaceAfter = (dashIdx + 1 == trimmed.Length) || (trimmed[dashIdx + 1] != ' ');
                if (noSpaceBefore && noSpaceAfter)
                {
                    string left = trimmed.Substring(0, dashIdx).Trim();
                    string right = (dashIdx + 1 < trimmed.Length) ? trimmed.Substring(dashIdx + 1).Trim() : "";

                    SplitCodeAndThickness(right, out string cleanRight, out double thk, out bool hasThk);
                    bool shouldSplit = string.IsNullOrEmpty(right)
                        || right.StartsWith("L_", StringComparison.Ordinal)
                        || (!right.Contains('_') && (left.Length >= 3 || left.Contains(' ')))
                        || (!cleanRight.Contains('_') && hasThk);

                    if (shouldSplit && !string.IsNullOrEmpty(left))
                    {
                        result.CauKien = left;
                        result.VatLieu = cleanRight;
                        result.BeDay = thk;
                        result.HasThicknessDeclared = hasThk;
                        return true;
                    }
                }
                dashIdx = trimmed.IndexOf('-', dashIdx + 1);
            }

            return false;
        }

        private static bool IsBareNumber(string token) =>
            double.TryParse(token.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _);

        public static string ExtractDoChat(string layerName)
        {
            if (string.IsNullOrEmpty(layerName)) return "";
            var m = Regex.Match(layerName, @"\bK\s*([0-9]{2,3})\b", RegexOptions.IgnoreCase);
            if (m.Success) return "K" + m.Groups[1].Value;
            var m2 = Regex.Match(layerName, @"K\s*=\s*0?\.?([0-9]{2,3})", RegexOptions.IgnoreCase);
            if (m2.Success) return "K" + m2.Groups[1].Value;
            return "";
        }

        public static double? ExtractBeDay(string layerName)
        {
            if (string.IsNullOrEmpty(layerName)) return null;
            var parsed = ParseLayerName(layerName);
            return parsed.HasThicknessDeclared ? parsed.BeDay : ExtractLegacyBeDayRegex(layerName);
        }

        private static double? ExtractLegacyBeDayRegex(string layerName)
        {
            if (string.IsNullOrEmpty(layerName)) return null;

            var m = Regex.Match(layerName, @"(?:d[aà]y|chieu\s*d[aà]y|thickness|[_\s-]h\s*=|d\s*=|t\s*=)[_\s-]*(\d+(?:[.,]\d+)?|[.,]\d+)\s*(cm|mm|m)?", RegexOptions.IgnoreCase);
            if (m.Success && TryConvertUnitThickness(m.Groups[1].Value, m.Groups[2].Value, inferLargeAsCm: true, out double v1))
                return v1;

            var mDim = Regex.Match(layerName, @"\d+\s*(?:x|\*)\s*(?:\d+\s*(?:x|\*)\s*)?(\d+(?:[.,]\d+)?|[.,]\d+)\s*(cm|mm|m)?\b", RegexOptions.IgnoreCase);
            if (mDim.Success && TryConvertUnitThickness(mDim.Groups[1].Value, mDim.Groups[2].Value, inferLargeAsCm: true, out double v2))
                return v2;

            var m2 = Regex.Match(layerName, @"(?:[_\s-]|x|\*|^)(\d+(?:[.,]\d+)?|[.,]\d+)\s*(cm|mm|m)\b", RegexOptions.IgnoreCase);
            if (m2.Success && TryConvertUnitThickness(m2.Groups[1].Value, m2.Groups[2].Value, inferLargeAsCm: false, out double v3))
                return v3;

            return null;
        }

        private static bool TryConvertUnitThickness(string numText, string unitText, bool inferLargeAsCm, out double value)
        {
            value = 0.0;
            if (!double.TryParse(numText.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out double val))
                return false;

            string unit = unitText.ToLowerInvariant();
            if (unit == "cm") value = Math.Round(val / 100.0, 3);
            else if (unit == "mm") value = Math.Round(val / 1000.0, 3);
            else if (unit == "m") value = Math.Round(val, 3);
            else if (inferLargeAsCm && val >= 10.0) value = Math.Round(val / 1000.0, 3);
            else if (inferLargeAsCm && val >= 1.0) value = Math.Round(val / 100.0, 3);
            else value = Math.Round(val, 3);
            return true;
        }
    }
}
