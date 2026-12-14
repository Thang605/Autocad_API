using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Extensions;

namespace Civil3DCsharp
{
    public partial class CTSV_XuatKhoiLuongRaExcel_Commands
    {
        /// <summary>
        /// Flatten-explode entity (AECC_TABLE) qua 2 cấp để thu thập TẤT CẢ texts + tọa độ
        /// Không phụ thuộc vào khoảng cách giữa các dòng
        /// </summary>
        private static void FlattenExplodeToTexts(Autodesk.AutoCAD.DatabaseServices.Entity entity, List<(string Text, double X, double Y)> result)
        {
            try
            {
                DBObjectCollection firstExplode = new();
                entity.Explode(firstExplode);

                foreach (Autodesk.AutoCAD.DatabaseServices.DBObject obj1 in firstExplode)
                {
                    try
                    {
                        if (obj1 is MText mtext)
                        {
                            string text = CleanMTextFormatting(mtext.Contents ?? "");
                            if (!string.IsNullOrWhiteSpace(text))
                                result.Add((text.Trim(), mtext.Location.X, mtext.Location.Y));
                        }
                        else if (obj1 is DBText dbtext)
                        {
                            string text = dbtext.TextString ?? "";
                            if (!string.IsNullOrWhiteSpace(text))
                                result.Add((text.Trim(), dbtext.Position.X, dbtext.Position.Y));
                        }
                        else if (obj1 is Autodesk.AutoCAD.DatabaseServices.Entity subEntity)
                        {
                            // Explode lần 2 cho sub-entities (BlockReference, etc.)
                            DBObjectCollection secondExplode = new();
                            subEntity.Explode(secondExplode);

                            foreach (Autodesk.AutoCAD.DatabaseServices.DBObject obj2 in secondExplode)
                            {
                                try
                                {
                                    if (obj2 is MText mtext2)
                                    {
                                        string text = CleanMTextFormatting(mtext2.Contents ?? "");
                                        if (!string.IsNullOrWhiteSpace(text))
                                            result.Add((text.Trim(), mtext2.Location.X, mtext2.Location.Y));
                                    }
                                    else if (obj2 is DBText dbtext2)
                                    {
                                        string text = dbtext2.TextString ?? "";
                                        if (!string.IsNullOrWhiteSpace(text))
                                            result.Add((text.Trim(), dbtext2.Position.X, dbtext2.Position.Y));
                                    }
                                }
                                catch { }
                            }

                            foreach (var obj in secondExplode)
                                ((Autodesk.AutoCAD.DatabaseServices.DBObject)obj).Dispose();
                        }
                    }
                    catch { }
                }

                foreach (var obj in firstExplode)
                    ((Autodesk.AutoCAD.DatabaseServices.DBObject)obj).Dispose();
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n     ⚠️  Lỗi flatten explode: {ex.Message}");
            }
        }

        /// <summary>
        /// Thử parse text vàng: hỗ trợ các format:
        /// "Rọ đá: 21.00 m2", "Vải địa: 11.00 m", "5.23 m2"
        /// </summary>
        private static (string Name, double Value)? TryParseYellowText(string text)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(text)) return null;

                text = text.Trim();

                // Pattern 1: "Tên: giá_trị đơn_vị" hoặc "Tên = giá_trị đơn_vị"
                // Ví dụ: "Rọ đá: 21.00 m2", "Vải địa: 11.00 m", "Đào đất = 5.23 m²"
                var match = Regex.Match(text, @"^(.+?)\s*[:=]\s*([\d.,]+)\s*(m[²2]|m)?\s*$", RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    string name = match.Groups[1].Value.Trim();
                    string numStr = match.Groups[2].Value.Replace(",", ".");
                    if (double.TryParse(numStr,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double val) && val >= 0)
                    {
                        return (name, val);
                    }
                }

                // Pattern 2: "giá_trị đơn_vị" (chỉ số, không có tên)
                // Ví dụ: "21.00 m2", "11.00 m"
                var match2 = Regex.Match(text, @"^([\d.,]+)\s*(m[²2]|m)?\s*$", RegexOptions.IgnoreCase);
                if (match2.Success)
                {
                    string numStr = match2.Groups[1].Value.Replace(",", ".");
                    if (double.TryParse(numStr,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double val) && val >= 0)
                    {
                        return ("Text vàng", val);
                    }
                }

                // Pattern 3: "Tên vật_liệu\ngiá_trị m2" (multiline)
                var lines = text.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length >= 2)
                {
                    string namePart = lines[0].Trim();
                    var (numVal, _) = ExtractNumberAndUnit(lines[lines.Length - 1].Trim());
                    if (numVal > 0)
                    {
                        return (namePart, numVal);
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Trích xuất số và đơn vị từ text (ví dụ: "5.230 m²" → (5.23, "m²"))
        /// </summary>
        private static (double Value, string Unit) ExtractNumberAndUnit(string text)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(text)) return (0, "");

                // Tìm số trong text
                var match = Regex.Match(text, @"([\d.,]+)\s*(m[²2]?|m|sq\.m)?", RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    string numStr = match.Groups[1].Value.Replace(",", ".");
                    string unit = match.Groups[2].Value;

                    // Normalize unit
                    if (unit.Contains("2") || unit.Contains("²")) unit = "m²";
                    else if (unit.Equals("m", StringComparison.OrdinalIgnoreCase)) unit = "m";
                    else unit = "m²"; // Default

                    if (double.TryParse(numStr,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double val))
                    {
                        return (val, unit);
                    }
                }

                return (0, "");
            }
            catch
            {
                return (0, "");
            }
        }

        /// <summary>
        /// Clean MText formatting codes
        /// </summary>
        private static string CleanMTextFormatting(string content)
        {
            if (string.IsNullOrEmpty(content)) return "";

            // Loại bỏ formatting codes MText phổ biến
            string cleaned = content;
            // Remove font/style codes: {\fArial|...; text}
            cleaned = Regex.Replace(cleaned, @"\{\\[fFpPqQwWaAcChHoOlLkK][^;]*;", "");
            // Remove \P (paragraph break) → space
            cleaned = cleaned.Replace("\\P", " ");
            // Remove closing braces
            cleaned = cleaned.Replace("}", "");
            // Remove other formatting: \S, \U+, etc.
            cleaned = Regex.Replace(cleaned, @"\\[A-Za-z][^;\\]*[;]?", "");
            // Remove Unicode: \U+XXXX
            cleaned = Regex.Replace(cleaned, @"\\U\+[0-9A-Fa-f]{4}", "");
            // Clean multiple spaces
            cleaned = Regex.Replace(cleaned, @"\s+", " ");

            return cleaned.Trim();
        }
    }
}
