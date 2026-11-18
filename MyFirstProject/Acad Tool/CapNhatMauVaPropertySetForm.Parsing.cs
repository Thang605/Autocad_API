// (C) Copyright 2026 by T27
//
using System;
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

        public static LayerBimInfo ParseLayerName(string layerName)
        {
            var result = new LayerBimInfo();
            if (string.IsNullOrWhiteSpace(layerName)) return result;

            string trimmed = layerName.Trim();
            string[] parts = trimmed.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length >= 3 && TryParseThickness(parts[^1], out double thk))
            {
                result.BeDay = thk;
                result.HasThicknessDeclared = thk > 0.00001;
                result.VatLieu = parts[^2].Trim();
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
                    result.VatLieu = parts[1].Trim();
                }
                return result;
            }

            if (parts.Length > 2)
            {
                if (IsBareNumber(parts[^1]))
                {
                    result.VatLieu = $"{parts[^2].Trim()} {parts[^1].Trim()}";
                    result.CauKien = string.Join("_", parts.Take(parts.Length - 2)).Trim();
                }
                else
                {
                    result.VatLieu = parts[^1].Trim();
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
