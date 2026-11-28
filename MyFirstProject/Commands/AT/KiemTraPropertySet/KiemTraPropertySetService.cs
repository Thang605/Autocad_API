using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.DatabaseServices;

using MyFirstProject.Commands.AT.KiemTraPropertySet.Core;
using MyFirstProject.Shared.UI;

using AecDataType = Autodesk.Aec.PropertyData.DataType;
using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace MyFirstProject.Commands.AT.KiemTraPropertySet
{
    internal sealed class DrawingScanMetadata
    {
        public List<PropertySetDefinitionMeta> PropertySets { get; set; } = new();
        public List<string> LayerNames { get; set; } = new();
        public List<string> EntityDxfTypes { get; set; } = new();
    }

    internal sealed class CadPropertyCompareReport
    {
        public PropertyCompareResult Result { get; set; } = new();
        public Dictionary<string, ObjectId> HandleToObjectId { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public long ElapsedMilliseconds { get; set; }
    }

    /// <summary>
    /// Đọc metadata và dữ liệu Property Set từ bản vẽ AutoCAD / Civil 3D (chỉ đọc OpenMode.ForRead).
    /// </summary>
    internal static partial class KiemTraPropertySetService
    {
        private sealed class CachedPropDef
        {
            public string Name { get; init; } = "";
            public int Id { get; init; }
            public AecDataType DataType { get; init; }
            public string DataTypeName { get; init; } = "";
            public bool IsAutomatic { get; init; }
            public bool IsFormula { get; init; }
            public bool DefaultIsUnspecified { get; init; }
            public object? DefaultData { get; init; }
        }

        private sealed class CachedPsDef
        {
            public string Name { get; init; } = "";
            public PropertySetDefinition Definition { get; init; } = null!;
            public List<CachedPropDef> Fields { get; init; } = new();
        }

        public static DrawingScanMetadata LoadDrawingMetadata(Database db)
        {
            var meta = new DrawingScanMetadata
            {
                LayerNames = DrawingComboBoxes.GetLayerNames(db)
            };

            var dxfTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                try
                {
                    var dict = new DictionaryPropertySetDefinitions(db);
                    foreach (ObjectId id in dict.Records)
                    {
                        if (!id.IsValid || id.IsErased) continue;
                        if (tr.GetObject(id, OpenMode.ForRead) is not PropertySetDefinition def) continue;
                        if (string.IsNullOrWhiteSpace(def.Name)) continue;

                        int attachedCount = 0;
                        try
                        {
                            attachedCount = PropertyDataServices.GetAllPropertySetsUsingDefinition(id, false).Count;
                        }
                        catch { }

                        var psMeta = new PropertySetDefinitionMeta
                        {
                            Name = def.Name,
                            Description = SafeGet(() => def.Description, "") ?? "",
                            AttachedCount = attachedCount
                        };

                        for (int i = 0; i < def.Definitions.Count; i++)
                        {
                            PropertyDefinition pd = def.Definitions[i];
                            bool isFormula = pd is PropertyDefinitionFormula;
                            bool isAuto = SafeGet(() => pd.Automatic, false);
                            psMeta.Fields.Add(new PropertyFieldMeta
                            {
                                PropertySetName = def.Name,
                                PropertyName = pd.Name,
                                DataTypeName = SafeGet(() => pd.DataType.ToString(), "Text") ?? "Text",
                                IsAutomatic = isAuto,
                                IsFormula = isFormula
                            });
                        }

                        meta.PropertySets.Add(psMeta);
                    }
                    meta.PropertySets.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
                }
                catch { }

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                foreach (ObjectId id in ms)
                {
                    if (!id.IsValid || id.IsErased) continue;
                    string dxf = id.ObjectClass.DxfName;
                    if (!string.IsNullOrWhiteSpace(dxf)) dxfTypes.Add(dxf);
                }

                tr.Commit();
            }

            meta.EntityDxfTypes = dxfTypes.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            return meta;
        }

        public static string DescribeEntity(Database db, ObjectId id)
        {
            if (!PersistentState.IsAlive(id, db)) return "(Chưa chọn đối tượng mẫu)";

            using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            if (tr.GetObject(id, OpenMode.ForRead) is not Entity ent)
            {
                tr.Commit();
                return "(Đối tượng không hợp lệ)";
            }

            int psCount = 0;
            try
            {
                psCount = PropertyDataServices.GetPropertySets(ent).Count;
            }
            catch { }

            string desc = $"Handle {ent.Handle} | {id.ObjectClass.DxfName} | Layer: {ent.Layer} | {psCount} PS";
            tr.Commit();
            return desc;
        }

        public static CadPropertyCompareReport ExecuteCompare(Database db, KiemTraPropertySetOptions options)
        {
            var sw = Stopwatch.StartNew();
            var handleMap = new Dictionary<string, ObjectId>(StringComparer.OrdinalIgnoreCase);
            var snapshots = new List<EntityPropertySnapshot>();
            EntityPropertySnapshot? sampleSnapshot = null;

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var defCache = new Dictionary<ObjectId, CachedPsDef?>();
                var emptyPath = new ObjectIdCollection();

                bool hasLayerFilter = !string.IsNullOrWhiteSpace(options.LayerFilter);
                bool hasTypeFilter = !string.IsNullOrWhiteSpace(options.EntityTypeFilter);

                IEnumerable<ObjectId> candidateIds;
                if (options.ScopeMode == PropertyScopeMode.SelectedObjects)
                {
                    candidateIds = PersistentState.FilterAlive(options.SourceIds, db);
                }
                else
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    candidateIds = EnumerateModelSpace(ms);
                }

                int index = 0;
                foreach (ObjectId id in candidateIds)
                {
                    if (!id.IsValid || id.IsErased) continue;
                    string dxfName = id.ObjectClass.DxfName ?? "";
                    if (hasTypeFilter && !string.Equals(dxfName, options.EntityTypeFilter, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (tr.GetObject(id, OpenMode.ForRead) is not Entity ent) continue;
                    if (hasLayerFilter && !string.Equals(ent.Layer, options.LayerFilter, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    EntityPropertySnapshot snap = ReadEntitySnapshot(tr, ent, dxfName, index++, defCache, emptyPath);
                    snapshots.Add(snap);
                    handleMap[snap.Handle] = id;
                }

                if (options.CheckMode == PropertyCheckMode.CompareWithSample)
                {
                    if (!PersistentState.IsAlive(options.SampleObjectId, db))
                        throw new InvalidOperationException("Đối tượng mẫu không còn tồn tại hoặc thuộc bản vẽ khác.");

                    if (tr.GetObject(options.SampleObjectId, OpenMode.ForRead) is not Entity sampleEnt)
                        throw new InvalidOperationException("Không đọc được đối tượng mẫu.");

                    sampleSnapshot = ReadEntitySnapshot(
                        tr, sampleEnt, options.SampleObjectId.ObjectClass.DxfName ?? "", -1, defCache, emptyPath);
                    handleMap[sampleSnapshot.Handle] = options.SampleObjectId;
                }

                tr.Commit();
            }

            bool includeWithoutPs = options.ScopeMode == PropertyScopeMode.SelectedObjects || options.IncludeObjectsWithoutPropertySet;
            var settings = new PropertyCompareSettings
            {
                IsCompareWithSample = options.CheckMode == PropertyCheckMode.CompareWithSample,
                CompareNamesOnly = options.CompareLevel == PropertyCompareLevel.PropertySetNamesOnly,
                SelectedPropertySetNames = options.FilterBySelectedPropertySets
                    ? new HashSet<string>(options.SelectedPropertySetNames, StringComparer.OrdinalIgnoreCase)
                    : null,
                SelectedPropertyKeys = options.FilterBySelectedProperties
                    ? new HashSet<string>(options.SelectedPropertyKeys, StringComparer.OrdinalIgnoreCase)
                    : null,
                IgnoreCase = options.IgnoreCase,
                TrimWhitespace = options.TrimWhitespace,
                IgnoreAutomaticProperties = options.IgnoreAutomaticProperties,
                IncludeWithoutPropertySet = includeWithoutPs,
                NumericTolerance = Math.Max(0.0, options.NumericTolerance)
            };

            PropertyCompareResult result = PropertySetCompareCore.Analyze(snapshots, settings, sampleSnapshot);
            sw.Stop();

            return new CadPropertyCompareReport
            {
                Result = result,
                HandleToObjectId = handleMap,
                ElapsedMilliseconds = sw.ElapsedMilliseconds
            };
        }

        private static IEnumerable<ObjectId> EnumerateModelSpace(BlockTableRecord ms)
        {
            foreach (ObjectId id in ms) yield return id;
        }

        private static EntityPropertySnapshot ReadEntitySnapshot(
            Transaction tr,
            Entity ent,
            string dxfName,
            int sourceIndex,
            Dictionary<ObjectId, CachedPsDef?> defCache,
            ObjectIdCollection emptyPath)
        {
            var snap = new EntityPropertySnapshot
            {
                SourceIndex = sourceIndex,
                Handle = ent.Handle.ToString(),
                EntityType = string.IsNullOrWhiteSpace(dxfName) ? ent.GetRXClass().DxfName : dxfName,
                Layer = ent.Layer ?? "0"
            };

            ObjectIdCollection? psIds = null;
            try
            {
                psIds = PropertyDataServices.GetPropertySets(ent);
            }
            catch { }

            if (psIds == null || psIds.Count == 0) return snap;

            var seenPs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ObjectId psId in psIds)
            {
                if (!psId.IsValid || psId.IsErased) continue;
                if (tr.GetObject(psId, OpenMode.ForRead) is not PropertySet ps) continue;

                CachedPsDef? cachedDef = GetCachedDef(tr, ps.PropertySetDefinition, defCache);
                if (cachedDef == null || string.IsNullOrWhiteSpace(cachedDef.Name)) continue;
                if (!seenPs.Add(cachedDef.Name)) continue;

                snap.AttachedPropertySetNames.Add(cachedDef.Name);
                snap.TotalAttachedPropertySetCount++;

                foreach (var field in cachedDef.Fields)
                {
                    int pid = field.Id;
                    if (pid < 0)
                    {
                        try { pid = ps.PropertyNameToId(field.Name); } catch { pid = -1; }
                    }
                    if (pid < 0) continue;

                    object? raw = ReadPropertyRawValue(ps, cachedDef.Definition, field, pid, ent, emptyPath);
                    snap.Values.Add(ConvertRawValue(cachedDef.Name, field, raw));
                }
            }

            return snap;
        }

        private static CachedPsDef? GetCachedDef(
            Transaction tr,
            ObjectId defId,
            Dictionary<ObjectId, CachedPsDef?> cache)
        {
            if (cache.TryGetValue(defId, out CachedPsDef? cached)) return cached;

            CachedPsDef? loaded = null;
            if (defId.IsValid && !defId.IsErased &&
                tr.GetObject(defId, OpenMode.ForRead) is PropertySetDefinition def)
            {
                var fields = new List<CachedPropDef>(def.Definitions.Count);
                for (int i = 0; i < def.Definitions.Count; i++)
                {
                    PropertyDefinition pd = def.Definitions[i];
                    fields.Add(new CachedPropDef
                    {
                        Name = pd.Name,
                        Id = SafeGet(() => pd.Id, -1),
                        DataType = SafeGet(() => pd.DataType, AecDataType.Text),
                        DataTypeName = SafeGet(() => pd.DataType.ToString(), "Text") ?? "Text",
                        IsAutomatic = SafeGet(() => pd.Automatic, false),
                        IsFormula = pd is PropertyDefinitionFormula,
                        DefaultIsUnspecified = SafeGet(() => pd.DefaultIsUnspecified, true),
                        DefaultData = SafeGet<object?>(() => pd.DefaultData, null)
                    });
                }

                loaded = new CachedPsDef
                {
                    Name = def.Name,
                    Definition = def,
                    Fields = fields
                };
            }

            cache[defId] = loaded;
            return loaded;
        }

        private static object? ReadPropertyRawValue(
            PropertySet ps,
            PropertySetDefinition def,
            CachedPropDef field,
            int pid,
            DBObject contextObj,
            ObjectIdCollection emptyPath)
        {
            object? raw = null;
            if (field.IsAutomatic || field.IsFormula)
            {
                try { raw = def.GetValue(pid, contextObj, emptyPath); } catch { }
                if (IsNullOrPlaceholder(raw))
                {
                    try { raw = ps.GetAt(contextObj, emptyPath, pid); } catch { }
                }
                if (IsNullOrPlaceholder(raw))
                {
                    try { raw = ps.GetAt(pid); } catch { }
                }
            }
            else
            {
                try { raw = ps.GetAt(pid); } catch { }
                if (raw == null)
                {
                    try { raw = def.GetValue(pid, contextObj, emptyPath); } catch { }
                }
            }

            if (raw == null && !field.DefaultIsUnspecified)
            {
                raw = field.DefaultData;
            }
            return raw;
        }

        private static bool IsNullOrPlaceholder(object? raw)
        {
            if (raw == null) return true;
            if (raw is string s)
            {
                string trimmed = s.Trim();
                return trimmed.Length == 0 || trimmed == "--" || trimmed == "?";
            }
            return false;
        }

        private static PropertyValueEntry ConvertRawValue(string psName, CachedPropDef field, object? raw)
        {
            var entry = new PropertyValueEntry
            {
                PropertySetName = psName,
                PropertyName = field.Name,
                DataTypeName = field.DataTypeName,
                IsAutomatic = field.IsAutomatic,
                IsFormula = field.IsFormula
            };

            if (raw == null)
            {
                entry.Kind = PropertyValueKind.Empty;
                entry.DisplayValue = "";
                return entry;
            }

            switch (field.DataType)
            {
                case AecDataType.Real:
                    if (TryToDouble(raw, out double dVal))
                    {
                        entry.Kind = PropertyValueKind.Real;
                        entry.NumericValue = dVal;
                        entry.DisplayValue = dVal.ToString("0.####", CultureInfo.InvariantCulture);
                        return entry;
                    }
                    break;

                case AecDataType.Integer:
                case AecDataType.AutoIncrement:
                    if (TryToLong(raw, out long lVal))
                    {
                        entry.Kind = PropertyValueKind.Integer;
                        entry.NumericValue = lVal;
                        entry.DisplayValue = lVal.ToString(CultureInfo.InvariantCulture);
                        return entry;
                    }
                    break;

                case AecDataType.TrueFalse:
                    if (TryToBool(raw, out bool bVal))
                    {
                        entry.Kind = PropertyValueKind.Boolean;
                        entry.BoolValue = bVal;
                        entry.DisplayValue = bVal ? "True" : "False";
                        return entry;
                    }
                    break;
            }

            string text = raw.ToString() ?? "";
            entry.Kind = string.IsNullOrWhiteSpace(text) ? PropertyValueKind.Empty : PropertyValueKind.Text;
            entry.DisplayValue = text;
            return entry;
        }

        private static bool TryToDouble(object raw, out double value)
        {
            if (raw is float or double or decimal or byte or sbyte or short or ushort or int or uint or long or ulong)
            {
                value = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                return !double.IsNaN(value) && !double.IsInfinity(value);
            }
            string s = raw.ToString() ?? "";
            return double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out value) ||
                   double.TryParse(s, NumberStyles.Any, CultureInfo.CurrentCulture, out value);
        }

        private static bool TryToLong(object raw, out long value)
        {
            if (raw is byte or sbyte or short or ushort or int or uint or long or ulong)
            {
                value = Convert.ToInt64(raw, CultureInfo.InvariantCulture);
                return true;
            }
            return long.TryParse(raw.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryToBool(object raw, out bool value)
        {
            if (raw is bool b)
            {
                value = b;
                return true;
            }
            return bool.TryParse(raw.ToString(), out value);
        }

        private static T SafeGet<T>(Func<T> getter, T fallback)
        {
            try { return getter(); }
            catch { return fallback; }
        }
    }
}
