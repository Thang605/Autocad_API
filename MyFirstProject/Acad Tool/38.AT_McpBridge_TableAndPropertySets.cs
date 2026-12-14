// (C) Copyright 2026 by T27
// MCP Bridge — Điều phối POST /propsets, định giải đối tượng theo Handle/Filter & phân loại đối tượng ModelSpace bổ sung
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.Mcp;
using AecDataType = Autodesk.Aec.PropertyData.DataType;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace Civil3DCsharp
{
    public partial class AT_McpBridgeServer
    {
        private static object ExecutePropertySetRequest(Document doc, string body)
        {
            using JsonDocument jd = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            JsonElement root = jd.RootElement;
            string action = GetStr(root, "action", "list_definitions").Trim().ToLowerInvariant();
            ValidatePropertySetRequestOrThrow(action, root);

            return action switch
            {
                "list_definitions" => PsListDefinitions(doc, root),
                "get_values" => PsGetValues(doc, root),
                "attach" or "set_values" => PsAttachAndSet(doc, root),
                "import" => PsImport(doc, root),
                "list_schedule_styles" => PsListScheduleStyles(doc, root),
                "list_schedule_tables" => PsListScheduleTables(doc, root),
                "insert_schedule_table" => PsInsertScheduleTable(doc, root),
                "update_schedule_tables" => PsUpdateScheduleTables(doc, root),
                _ => throw new ArgumentException(
                    $"Action không hợp lệ: '{action}'. Hỗ trợ: list_definitions, get_values, attach, set_values, import, " +
                    "list_schedule_styles, list_schedule_tables, insert_schedule_table, update_schedule_tables."),
            };
        }

        private static object ExecutePropertySetFromCivil(Document doc, JsonElement root, string civilAction)
        {
            string psAction = civilAction switch
            {
                "list_property_sets" => "list_definitions",
                "get_property_sets" => "get_values",
                "attach_property_set" => "attach",
                "set_property_values" => "set_values",
                "import_property_sets" => "import",
                _ => civilAction,
            };
            ValidatePropertySetRequestOrThrow(psAction, root);
            return psAction switch
            {
                "list_definitions" => PsListDefinitions(doc, root),
                "get_values" => PsGetValues(doc, root),
                "attach" or "set_values" => PsAttachAndSet(doc, root),
                "import" => PsImport(doc, root),
                "list_schedule_styles" => PsListScheduleStyles(doc, root),
                "list_schedule_tables" => PsListScheduleTables(doc, root),
                "insert_schedule_table" => PsInsertScheduleTable(doc, root),
                "update_schedule_tables" => PsUpdateScheduleTables(doc, root),
                _ => throw new ArgumentException($"Action không hợp lệ: {civilAction}"),
            };
        }

        private static List<ObjectId> PsResolveTargets(Transaction tr, Database db, JsonElement root, out List<string> notFound, bool defaultAll = false)
        {
            notFound = new List<string>();
            var result = new List<ObjectId>();
            List<string> handles = ReadStringList(root, "handles");
            if (handles.Count > 0)
            {
                foreach (string h in handles)
                {
                    if (TryGetIdFromHandle(db, h, out ObjectId id) && !id.IsErased) result.Add(id);
                    else notFound.Add(h);
                }
                return result;
            }

            string typeFilter = GetStr(root, "entity_type", "");
            string layerFilter = GetStr(root, "layer", "");
            string psFilter = GetStr(root, "filter_property_set", "");
            bool hasFilter = defaultAll || McpBridgeContractCore.HasAnyTargetFilter(null, typeFilter, layerFilter, psFilter, GetBool(root, "all_modelspace", false));
            if (!hasFilter) return result;

            Regex? typeRx = string.IsNullOrWhiteSpace(typeFilter) ? null : WildcardToRegex(typeFilter);
            Regex? layerRx = string.IsNullOrWhiteSpace(layerFilter) ? null : WildcardToRegex(layerFilter);
            ObjectId psDefId = ObjectId.Null;
            if (!string.IsNullOrWhiteSpace(psFilter))
            {
                var dict = new DictionaryPropertySetDefinitions(db);
                if (!dict.Has(psFilter, tr)) return result;
                psDefId = dict.GetAt(psFilter);
            }

            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            foreach (ObjectId id in ms)
            {
                if (id.IsErased) continue;
                if (typeRx != null)
                {
                    string dxf = id.ObjectClass.DxfName ?? "";
                    string cls = id.ObjectClass.Name ?? "";
                    if (!typeRx.IsMatch(dxf) && !typeRx.IsMatch(cls)) continue;
                }
                if (layerRx != null || !psDefId.IsNull)
                {
                    if (tr.GetObject(id, OpenMode.ForRead) is not Entity ent) continue;
                    if (layerRx != null && !layerRx.IsMatch(ent.Layer ?? "")) continue;
                    if (!psDefId.IsNull && SafeGet(() => PropertyDataServices.GetPropertySet(ent, psDefId), ObjectId.Null).IsNull) continue;
                }
                result.Add(id);
            }
            return result;
        }

        private static bool TryGetIdFromHandle(Database db, string handleHex, out ObjectId id)
        {
            id = ObjectId.Null;
            McpHandleValidationResult hVal = McpBridgeContractCore.ValidateHandleHex(handleHex);
            if (!hVal.Ok) return false;
            try
            {
                return db.TryGetObjectId(new Handle(hVal.ParsedValue), out id) && id.IsValid;
            }
            catch { return false; }
        }

        private static Regex WildcardToRegex(string pattern)
        {
            string rx = "^" + Regex.Escape(pattern.Trim()).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            return new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        private static PropertySetDefinition? GetCachedDef(Transaction tr, Dictionary<ObjectId, PropertySetDefinition?> cache, ObjectId defId)
        {
            if (!cache.TryGetValue(defId, out PropertySetDefinition? def))
            {
                def = SafeGet(() => tr.GetObject(defId, OpenMode.ForRead) as PropertySetDefinition, null);
                cache[defId] = def;
            }
            return def;
        }

        private static object ConvertJsonToAec(JsonElement v, AecDataType dataType)
        {
            string s = v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "") : v.GetRawText();
            switch (dataType)
            {
                case AecDataType.Real:
                    if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
                    return double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out double d) ? d : 0.0;
                case AecDataType.Integer:
                case AecDataType.AutoIncrement:
                    if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int iv)) return iv;
                    return int.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out int i2) ? i2 : 0;
                case AecDataType.TrueFalse:
                    if (v.ValueKind == JsonValueKind.True) return true;
                    if (v.ValueKind == JsonValueKind.False) return false;
                    return s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1";
                default:
                    return s;
            }
        }

        private static object? JsonSafe(object? v)
        {
            switch (v)
            {
                case null: return null;
                case double d: return double.IsNaN(d) || double.IsInfinity(d) ? null : Math.Round(d, 6);
                case float f: return float.IsNaN(f) || float.IsInfinity(f) ? null : Math.Round(f, 6);
                case int or long or short or bool or string: return v;
                case ObjectId oid: return oid.IsNull ? null : oid.Handle.ToString();
                default: return v.ToString();
            }
        }

        private static Dictionary<string, string> DescribeObject(object o)
        {
            var d = new Dictionary<string, string>();
            if (o == null) return d;
            foreach (var p in o.GetType().GetProperties())
            {
                if (!p.CanRead || p.GetIndexParameters().Length > 0) continue;
                d[p.Name] = SafeGet(() => p.GetValue(o)?.ToString() ?? "", "");
            }
            return d;
        }

        private static Dictionary<string, JsonElement> ReadValueMap(JsonElement root, string prop)
        {
            var m = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.Object)
                foreach (JsonProperty p in el.EnumerateObject()) m[p.Name] = p.Value.Clone();
            return m;
        }

        private static List<string> ReadStringList(JsonElement root, string prop)
        {
            var list = new List<string>();
            if (root.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement e in el.EnumerateArray())
                {
                    if (e.ValueKind == JsonValueKind.String) list.Add(e.GetString() ?? "");
                    else if (e.ValueKind != JsonValueKind.Null) list.Add(e.GetRawText());
                }
            }
            return list;
        }

        private static List<List<string>> ReadStringMatrix(JsonElement root, string prop)
        {
            var rows = new List<List<string>>();
            if (root.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement r in el.EnumerateArray())
                {
                    var row = new List<string>();
                    if (r.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement c in r.EnumerateArray())
                        {
                            if (c.ValueKind == JsonValueKind.String) row.Add(c.GetString() ?? "");
                            else if (c.ValueKind == JsonValueKind.Null) row.Add("");
                            else row.Add(c.GetRawText());
                        }
                    }
                    rows.Add(row);
                }
            }
            return rows;
        }

        private static List<double> ReadDoubleList(JsonElement root, string prop)
        {
            var list = new List<double>();
            if (root.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.Array)
                foreach (JsonElement e in el.EnumerateArray())
                    if (e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out double d)) list.Add(d);
            return list;
        }

        private static double R4(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0.0 : Math.Round(v, 4);

        private static void ClassifyOtherEntityInModelSpace(Transaction tr, Entity ent, int col, List<object> entities, Action<string> addCount)
        {
            if (ent is ScheduleTable st)
            {
                string styleName = SafeGet(() => (tr.GetObject(st.StyleId, OpenMode.ForRead) as ScheduleTableStyle)?.Name ?? "", "");
                double[] bbox = SafeGet(() =>
                {
                    Extents3d ext = st.GeometricExtents;
                    return new[] { R4(ext.MinPoint.X), R4(ext.MinPoint.Y), R4(ext.MaxPoint.X), R4(ext.MaxPoint.Y) };
                }, Array.Empty<double>());
                entities.Add(new
                {
                    type = "AEC_SCHEDULE_TABLE",
                    layer = ent.Layer,
                    color = col,
                    handle = ent.Handle.ToString(),
                    style = styleName,
                    title = SafeGet(() => st.Title, ""),
                    rows = SafeGet(() => st.RowCount, 0),
                    columns = SafeGet(() => st.ColumnCount, 0),
                    bounding_box = bbox,
                });
                addCount("AEC_SCHEDULE_TABLE");
                return;
            }
            if (ent is Polyline3d p3)
            {
                var pts = new List<double[]>();
                try
                {
                    foreach (ObjectId vId in p3)
                        if (tr.GetObject(vId, OpenMode.ForRead) is PolylineVertex3d v)
                            pts.Add(new[] { R4(v.Position.X), R4(v.Position.Y) });
                }
                catch { }
                double[] bbox = SafeGet(() =>
                {
                    Extents3d ext = p3.GeometricExtents;
                    return new[] { R4(ext.MinPoint.X), R4(ext.MinPoint.Y), R4(ext.MaxPoint.X), R4(ext.MaxPoint.Y) };
                }, Array.Empty<double>());
                entities.Add(new
                {
                    type = "POLYLINE3D",
                    layer = p3.Layer,
                    color = col,
                    handle = p3.Handle.ToString(),
                    closed = p3.Closed ? 1 : 0,
                    length = SafeGet(() => R4(p3.Length), 0.0),
                    pts = pts.GetRange(0, Math.Min(pts.Count, 200)),
                    bounding_box = bbox,
                });
                addCount("POLYLINE3D");
                return;
            }

            string dxf = SafeGet(() => ent.Id.ObjectClass.DxfName, "");
            if (string.IsNullOrWhiteSpace(dxf)) dxf = ent.GetType().Name.ToUpperInvariant();
            double[] obbox = SafeGet(() =>
            {
                Extents3d ext = ent.GeometricExtents;
                return new[] { R4(ext.MinPoint.X), R4(ext.MinPoint.Y), R4(ext.MaxPoint.X), R4(ext.MaxPoint.Y) };
            }, Array.Empty<double>());
            entities.Add(new
            {
                type = dxf,
                layer = ent.Layer,
                color = col,
                handle = ent.Handle.ToString(),
                name = SafeGet(() => (string?)ent.GetType().GetProperty("Name")?.GetValue(ent), null),
                bounding_box = obbox,
            });
            addCount(dxf);
        }
    }
}
