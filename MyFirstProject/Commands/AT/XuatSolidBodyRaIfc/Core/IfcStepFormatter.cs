using System;
using System.Globalization;
using System.Text;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc.Core
{
    /// <summary>
    /// Hàm format chuỗi, số thực và hằng enum theo chuẩn ISO 10303-21 (STEP Physical File).
    /// </summary>
    internal static class IfcStepFormatter
    {
        /// <summary>
        /// Bao chuỗi bằng dấu nháy đơn và mã hóa các ký tự Unicode > 126 theo chuẩn STEP \X2\...\X0\.
        /// </summary>
        public static string Quote(string? value)
        {
            if (string.IsNullOrEmpty(value)) return "''";

            var sb = new StringBuilder(value.Length + 8);
            sb.Append('\'');
            bool inHex = false;

            foreach (char ch in value)
            {
                if (ch == '\r' || ch == '\n' || ch == '\t')
                {
                    if (inHex) { sb.Append("\\X0\\"); inHex = false; }
                    sb.Append(' ');
                }
                else if (ch > 126)
                {
                    if (!inHex) { sb.Append("\\X2\\"); inHex = true; }
                    sb.Append(((ushort)ch).ToString("X4", CultureInfo.InvariantCulture));
                }
                else
                {
                    if (inHex) { sb.Append("\\X0\\"); inHex = false; }
                    if (ch == '\'') sb.Append("''");
                    else if (ch == '\\') sb.Append("\\\\");
                    else if (ch >= 32) sb.Append(ch);
                }
            }

            if (inHex) sb.Append("\\X0\\");
            sb.Append('\'');
            return sb.ToString();
        }

        public static string OptionalQuote(string? value) =>
            string.IsNullOrEmpty(value) ? "$" : Quote(value);

        /// <summary>
        /// Format số thực STEP (luôn có dấu chấm thập phân, không bao giờ có -0.).
        /// </summary>
        public static string Num(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "0.";
            if (Math.Abs(value) < 1e-12) return "0.";

            string s = value.ToString("0.######", CultureInfo.InvariantCulture);
            if (s == "-0") return "0.";
            if (s.IndexOf('.') < 0 && s.IndexOf('E') < 0 && s.IndexOf('e') < 0)
            {
                s += ".";
            }
            return s;
        }

        public static string NumHighPrecision(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "0.";
            if (Math.Abs(value) < 1e-12) return "0.";

            string s = value.ToString("G15", CultureInfo.InvariantCulture);
            if (s == "-0") return "0.";
            if (s.IndexOf('.') < 0 && s.IndexOf('E') < 0 && s.IndexOf('e') < 0)
            {
                s += ".";
            }
            return s;
        }

        public static string Bool(bool value) => value ? ".T." : ".F.";

        public static string GetSchemaHeaderName(IfcSchemaVersion schema) => schema switch
        {
            IfcSchemaVersion.Ifc4x3Add2 => "IFC4X3_ADD2",
            IfcSchemaVersion.Ifc2x3 => "IFC2X3",
            _ => "IFC4"
        };

        public static string GetViewDefinition(IfcSchemaVersion schema) => schema switch
        {
            IfcSchemaVersion.Ifc2x3 => "ViewDefinition [CoordinationView_V2.0]",
            _ => "ViewDefinition [ReferenceView_V1.2]"
        };
    }
}
