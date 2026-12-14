// (C) Copyright 2026 by T27
// MCP Bridge — Trợ giúp đọc JSON, phản hồi HTTP & lọc thông tin nhạy cảm khi ghi log/chẩn đoán
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Mcp;

namespace Civil3DCsharp
{
    public partial class AT_McpBridgeServer
    {
        private static string GetStr(JsonElement el, string prop, string defVal)
        {
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out JsonElement v) && v.ValueKind == JsonValueKind.String)
                return v.GetString() ?? defVal;
            return defVal;
        }

        private static int GetInt(JsonElement el, string prop, int defVal)
        {
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int res))
                return res;
            return defVal;
        }

        private static long? GetNullableLong(JsonElement el, string prop)
        {
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out JsonElement v))
            {
                if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long lv))
                    return lv;
                if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long sv))
                    return sv;
            }
            return null;
        }

        private static double GetDbl(JsonElement el, string prop, double defVal)
        {
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double res))
                return res;
            return defVal;
        }

        private static bool GetBool(JsonElement el, string prop, bool defVal)
        {
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out JsonElement v))
            {
                if (v.ValueKind == JsonValueKind.True) return true;
                if (v.ValueKind == JsonValueKind.False) return false;
            }
            return defVal;
        }

        private static Point3d GetPt3d(JsonElement el, string prop, Point3d defVal)
        {
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out JsonElement v) && v.ValueKind == JsonValueKind.Array)
            {
                var coords = new List<double>();
                foreach (JsonElement c in v.EnumerateArray())
                {
                    if (c.TryGetDouble(out double d)) coords.Add(d);
                }
                if (coords.Count >= 2)
                {
                    return new Point3d(coords[0], coords[1], coords.Count >= 3 ? coords[2] : 0.0);
                }
            }
            return defVal;
        }

        private static List<Point2d> GetPts2d(JsonElement el, string prop)
        {
            var res = new List<Point2d>();
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out JsonElement v) && v.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement ptEl in v.EnumerateArray())
                {
                    if (ptEl.ValueKind == JsonValueKind.Array)
                    {
                        var coords = new List<double>();
                        foreach (JsonElement c in ptEl.EnumerateArray())
                        {
                            if (c.TryGetDouble(out double d)) coords.Add(d);
                        }
                        if (coords.Count >= 2)
                            res.Add(new Point2d(coords[0], coords[1]));
                    }
                }
            }
            return res;
        }

        private static string SanitizeDiagnosticForLog(string? rawText) =>
            McpBridgeContractCore.RedactSensitiveFieldsForLog(rawText);

        private static Task WriteErrorResponseAsync(
            HttpListenerResponse response,
            int statusCode,
            string errorCode,
            string message,
            Dictionary<string, object?>? extra = null)
        {
            string safeMessage = SanitizeDiagnosticForLog(message);
            var dict = new Dictionary<string, object?>
            {
                ["status"] = "error",
                ["error_code"] = errorCode,
                ["message"] = safeMessage,
                ["build_id"] = BuildId,
                ["bridge_version"] = BridgeVersion
            };
            if (extra != null)
            {
                foreach (var kv in extra) dict[kv.Key] = kv.Value;
            }
            return WriteJsonResponseAsync(response, statusCode, dict);
        }

        private static async Task WriteJsonResponseAsync(HttpListenerResponse response, int statusCode, object payload)
        {
            string json = JsonSerializer.Serialize(payload);
            byte[] buffer = Encoding.UTF8.GetBytes(json);
            response.StatusCode = statusCode;
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength64 = buffer.Length;
            await response.OutputStream.WriteAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
            response.OutputStream.Close();
        }
    }
}
