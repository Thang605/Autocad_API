// (C) Copyright 2026 by T27
// MCP Bridge — Liệt kê, chèn và cập nhật bảng AEC Schedule Table (Autodesk.Aec.PropertyData)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Mcp;

namespace Civil3DCsharp
{
    public partial class AT_McpBridgeServer
    {
        private static object PsListScheduleStyles(Document doc, JsonElement root)
        {
            Database db = doc.Database;
            string nameFilter = GetStr(root, "name", "");
            var styles = new List<object>();
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var dict = new DictionaryScheduleTableStyle(db);
                foreach (ObjectId id in dict.Records)
                {
                    if (!id.IsValid || id.IsErased) continue;
                    if (tr.GetObject(id, OpenMode.ForRead) is not ScheduleTableStyle st) continue;
                    if (!string.IsNullOrWhiteSpace(nameFilter) && st.Name.IndexOf(nameFilter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    styles.Add(DescribeScheduleStyle(st));
                }
                tr.Commit();
            }
            return new { status = "success", action = "list_schedule_styles", document = doc.Name, count = styles.Count, styles };
        }

        private static Dictionary<string, object?> DescribeScheduleStyle(ScheduleTableStyle st)
        {
            var cols = new List<object>();
            int n = SafeGet(() => st.Columns.Count, 0);
            for (int i = 0; i < n; i++)
            {
                ScheduleTableStyleColumn? col = SafeGet<ScheduleTableStyleColumn?>(() => st.Columns[i], null);
                if (col == null) continue;
                cols.Add(new Dictionary<string, object?>
                {
                    ["heading"] = SafeGet(() => col.Heading, ""),
                    ["property_set"] = SafeGet(() => col.PropertySetDefinitionName, ""),
                    ["property"] = SafeGet(() => col.PropertyName, ""),
                    ["column_type"] = SafeGet(() => col.ColumnType.ToString(), ""),
                    ["total"] = SafeGet(() => col.Total, false),
                    ["hidden"] = SafeGet(() => col.HideColumn, false),
                    ["formula"] = SafeGet(() => col.Formula?.GetFormulaString(), null),
                    ["valid"] = SafeGet(() => col.IsPropertyValid, true),
                });
            }
            return new Dictionary<string, object?>
            {
                ["name"] = st.Name,
                ["handle"] = st.Handle.ToString(),
                ["title"] = SafeGet(() => st.Title, ""),
                ["applies_to_all"] = SafeGet(() => st.AppliesToAll, false),
                ["applies_to"] = SafeGet(() => st.AppliesToFilter.Cast<string>().ToList(), new List<string>()),
                ["sorting_count"] = SafeGet(() => st.Sortings.Count, 0),
                ["columns"] = cols,
            };
        }

        private static object PsListScheduleTables(Document doc, JsonElement root)
        {
            Database db = doc.Database;
            bool includeCells = GetBool(root, "include_cells", true);
            int maxRows = Math.Clamp(GetInt(root, "max_rows", 50), 0, 1000);
            var handleFilter = new HashSet<string>(ReadStringList(root, "handles").Select(h => h.Trim().ToUpperInvariant()));
            var tables = new List<object>();
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId id in EnumerateScheduleTables(tr, db))
                {
                    if (handleFilter.Count > 0 && !handleFilter.Contains(id.Handle.ToString().ToUpperInvariant())) continue;
                    var st = (ScheduleTable)tr.GetObject(id, OpenMode.ForRead);
                    tables.Add(DescribeScheduleTable(tr, st, includeCells, maxRows));
                }
                tr.Commit();
            }
            return new { status = "success", action = "list_schedule_tables", document = doc.Name, count = tables.Count, tables };
        }

        private static object PsInsertScheduleTable(Document doc, JsonElement root)
        {
            Database db = doc.Database;
            string styleName = GetStr(root, "style", GetStr(root, "schedule_style", "")).Trim();
            bool hasTargets = McpBridgeContractCore.HasAnyTargetFilter(
                ReadStringList(root, "handles"),
                GetStr(root, "entity_type", ""),
                GetStr(root, "layer", ""),
                GetStr(root, "filter_property_set", ""),
                GetBool(root, "all_modelspace", false));
            McpContractValidationResult insertSpec = McpBridgeContractCore.ValidateScheduleTableInsertSpec(styleName, hasTargets);
            if (!insertSpec.Ok)
                throw new ArgumentException(insertSpec.ErrorMessage ?? "Thiếu thông số chèn bảng Schedule.");

            Point3d ins = GetPt3d(root, "insert_point", Point3d.Origin);
            string title = GetStr(root, "title", "");
            double scale = GetDbl(root, "scale", 0);
            string layer = GetStr(root, "layer", "");
            bool auto = GetBool(root, "automatic_update", true);
            bool addNew = GetBool(root, "add_new_automatically", false);
            bool includeCells = GetBool(root, "include_cells", true);
            List<string> notFound;
            object desc;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var sdict = new DictionaryScheduleTableStyle(db);
                if (!sdict.Has(styleName, tr))
                    throw new ArgumentException($"Bản vẽ không có kiểu bảng Schedule '{styleName}'. Dùng action 'import' để chép từ bản vẽ mẫu trước.");
                ObjectId styleId = sdict.GetAt(styleName);

                List<ObjectId> ids = PsResolveTargets(tr, db, root, out notFound);
                if (ids.Count == 0)
                    throw new ArgumentException("Không có đối tượng đưa vào bảng: cần 'handles' hoặc bộ lọc 'entity_type'/'layer'/'property_set'.");

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var st = new ScheduleTable();
                st.SetDatabaseDefaults(db);
                try { st.SetToStandard(db); } catch { }
                st.StyleId = styleId;
                st.Location = ins;
                if (!string.IsNullOrWhiteSpace(title)) st.Title = title;
                if (scale > 0) st.Scale = scale;
                if (!string.IsNullOrWhiteSpace(layer))
                {
                    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                    if (!lt.Has(layer)) { lt.UpgradeOpen(); EnsureLayerInTr(tr, db, lt, layer, 7); }
                    st.Layer = layer;
                }
                ms.AppendEntity(st);
                tr.AddNewlyCreatedDBObject(st, true);

                var sel = new ObjectIdCollection();
                foreach (ObjectId id in ids) sel.Add(id);
                st.SetSelectionSet(sel, new ObjectIdCollection());
                st.AutomaticUpdate = auto;
                st.AddNewEntriesAutomatically = addNew;
                st.RegenerateTable(true);

                desc = DescribeScheduleTable(tr, st, includeCells, 200);
                tr.Commit();
            }
            return new { status = "success", action = "insert_schedule_table", document = doc.Name, not_found_handles = notFound, table = desc };
        }

        private static object PsUpdateScheduleTables(Document doc, JsonElement root)
        {
            Database db = doc.Database;
            var handles = ReadStringList(root, "handles");
            bool includeCells = GetBool(root, "include_cells", false);
            var errors = new List<string>();
            var tables = new List<object>();
            int updated;
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                HashSet<string>? filter = handles.Count > 0
                    ? new HashSet<string>(handles.Select(h => h.Trim().ToUpperInvariant()))
                    : null;
                updated = RegenerateAllScheduleTables(tr, db, filter, errors);
                foreach (ObjectId id in EnumerateScheduleTables(tr, db))
                {
                    if (filter != null && !filter.Contains(id.Handle.ToString().ToUpperInvariant())) continue;
                    var st = (ScheduleTable)tr.GetObject(id, OpenMode.ForRead);
                    tables.Add(DescribeScheduleTable(tr, st, includeCells, 200));
                }
                tr.Commit();
            }
            return new { status = errors.Count == 0 ? "success" : "partial", action = "update_schedule_tables", document = doc.Name, updated, errors, tables };
        }

        private static IEnumerable<ObjectId> EnumerateScheduleTables(Transaction tr, Database db)
        {
            RXClass rx = RXObject.GetClass(typeof(ScheduleTable));
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId btrId in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                if (!btr.IsLayout) continue;
                foreach (ObjectId id in btr)
                {
                    if (!id.IsErased && id.ObjectClass.IsDerivedFrom(rx)) yield return id;
                }
            }
        }

        private static int RegenerateAllScheduleTables(Transaction tr, Database db, HashSet<string>? handleFilter, List<string> errors)
        {
            int count = 0;
            foreach (ObjectId id in EnumerateScheduleTables(tr, db).ToList())
            {
                if (handleFilter != null && !handleFilter.Contains(id.Handle.ToString().ToUpperInvariant())) continue;
                try
                {
                    var st = (ScheduleTable)tr.GetObject(id, OpenMode.ForWrite);
                    st.RegenerateTable(true);
                    count++;
                }
                catch (System.Exception ex)
                {
                    errors.Add($"Schedule {id.Handle}: {ex.Message}");
                }
            }
            return count;
        }

        private static Dictionary<string, object?> DescribeScheduleTable(Transaction tr, ScheduleTable st, bool includeCells, int maxRows)
        {
            string styleName = SafeGet(() => (tr.GetObject(st.StyleId, OpenMode.ForRead) as ScheduleTableStyle)?.Name ?? "", "");
            int rows = SafeGet(() => st.RowCount, 0);
            int cols = SafeGet(() => st.ColumnCount, 0);
            Extents3d? ext = SafeGet<Extents3d?>(() => st.GeometricExtents, null);
            var d = new Dictionary<string, object?>
            {
                ["handle"] = st.Handle.ToString(),
                ["style"] = styleName,
                ["title"] = SafeGet(() => st.Title, ""),
                ["layer"] = st.Layer,
                ["rows"] = rows,
                ["columns"] = cols,
                ["automatic_update"] = SafeGet(() => st.AutomaticUpdate, false),
                ["add_new_automatically"] = SafeGet(() => st.AddNewEntriesAutomatically, false),
                ["out_of_date"] = SafeGet(() => st.IsOutOfDate, false),
                ["selection_count"] = SafeGet(() => st.SelectionSet.Count, 0),
                ["location"] = SafeGet(() => new[] { R4(st.Location.X), R4(st.Location.Y) }, Array.Empty<double>()),
                ["bounding_box"] = ext.HasValue
                    ? new[] { R4(ext.Value.MinPoint.X), R4(ext.Value.MinPoint.Y), R4(ext.Value.MaxPoint.X), R4(ext.Value.MaxPoint.Y) }
                    : null,
            };
            if (includeCells)
            {
                var cells = new List<List<string>>();
                for (int r = 0; r < Math.Min(rows, maxRows); r++)
                {
                    var line = new List<string>();
                    for (int c = 0; c < cols; c++) line.Add(SafeGet(() => st.CellText(r, c) ?? "", ""));
                    cells.Add(line);
                }
                d["cells"] = cells;
                d["cells_truncated"] = rows > maxRows;
            }
            return d;
        }
    }
}
