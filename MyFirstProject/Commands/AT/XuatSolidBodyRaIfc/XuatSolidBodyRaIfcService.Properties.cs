using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.Aec.PropertyData;
using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Commands.AT.XuatSolidBodyRaIfc.Core;
using AecDataType = Autodesk.Aec.PropertyData.DataType;
using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc
{
    internal static partial class XuatSolidBodyRaIfcService
    {
        private static void PopulatePropertySets(
            Transaction hostTr,
            Database hostDb,
            Dictionary<Database, Transaction> extraTrs,
            Entity ent,
            IReadOnlyList<BlockReference> parentBlockRefs,
            string entityType,
            string layerName,
            IfcMeshData mesh,
            double unitScale,
            XuatSolidBodyRaIfcOptions options,
            Dictionary<ObjectId, PropertySetDefinition?> defCache,
            IfcExportItem item,
            List<string> warnings,
            out string? preferredName,
            out int aecPsetCount)
        {
            preferredName = null;
            aecPsetCount = 0;

            if (options.ExportAecPropertySets)
            {
                var blockRefPath = new ObjectIdCollection();
                for (int i = 0; i < parentBlockRefs.Count; i++)
                {
                    ObjectId brId = parentBlockRefs[i].ObjectId;
                    if (brId.IsValid && !brId.IsErased) blockRefPath.Add(brId);
                }

                var seenSetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // 1. Property Sets gắn trực tiếp trên đối tượng hình học
                ReadPropertySetsForObject(
                    hostTr, hostDb, extraTrs, ent, blockRefPath, isDirectEntity: true,
                    defCache, seenSetNames, item, warnings, ref preferredName, ref aecPsetCount);

                // 2. Property Sets gắn theo đường dẫn BlockReference (override container / Xref)
                if (blockRefPath.Count > 0)
                {
                    try
                    {
                        ObjectIdCollection pathPsIds = PropertyDataServices.GetPropertySets(ent.ObjectId, ObjectId.Null, blockRefPath);
                        ReadPropertySetIds(
                            hostTr, hostDb, extraTrs, ent, blockRefPath, pathPsIds,
                            defCache, seenSetNames, item, warnings, ref preferredName, ref aecPsetCount);
                    }
                    catch { }
                }

                // 3. Kế thừa Property Sets từ BlockReference cha (từ trong ra ngoài) nếu đối tượng con chưa có
                for (int i = parentBlockRefs.Count - 1; i >= 0; i--)
                {
                    BlockReference br = parentBlockRefs[i];
                    if (br == null || br.IsErased) continue;
                    var emptyPath = new ObjectIdCollection();
                    ReadPropertySetsForObject(
                        hostTr, hostDb, extraTrs, br, emptyPath, isDirectEntity: false,
                        defCache, seenSetNames, item, warnings, ref preferredName, ref aecPsetCount);
                }
            }

            double? volumeM3 = ComputeVolumeInCubicMeters(ent, mesh, unitScale);
            item.VolumeM3 = volumeM3;

            if (options.ExportCadMetadataPset)
            {
                double divToMeters = _lastOutputIsMillimeters ? 1000.0 : 1.0;
                var metaProps = new List<IfcPropertyEntry>
                {
                    new IfcPropertyEntry("Layer", layerName, IfcPropertyKind.Text),
                    new IfcPropertyEntry("Handle", ent.Handle.ToString(), IfcPropertyKind.Text),
                    new IfcPropertyEntry("EntityType", entityType, IfcPropertyKind.Text)
                };

                if (volumeM3.HasValue)
                {
                    metaProps.Add(new IfcPropertyEntry("Volume_m3", Math.Round(volumeM3.Value, 4), IfcPropertyKind.Real));
                }

                if (mesh.ComputeBounds(out Vec3 min, out Vec3 max))
                {
                    metaProps.Add(new IfcPropertyEntry("Length_X_m", Math.Round((max.X - min.X) / divToMeters, 4), IfcPropertyKind.Real));
                    metaProps.Add(new IfcPropertyEntry("Width_Y_m", Math.Round((max.Y - min.Y) / divToMeters, 4), IfcPropertyKind.Real));
                    metaProps.Add(new IfcPropertyEntry("Height_Z_m", Math.Round((max.Z - min.Z) / divToMeters, 4), IfcPropertyKind.Real));
                }

                item.PropertySets.Add(new IfcPropertySetData("Pset_CadMetadata", metaProps));
            }
        }

        private static void ReadPropertySetsForObject(
            Transaction hostTr,
            Database hostDb,
            Dictionary<Database, Transaction> extraTrs,
            DBObject targetObj,
            ObjectIdCollection blockRefPath,
            bool isDirectEntity,
            Dictionary<ObjectId, PropertySetDefinition?> defCache,
            HashSet<string> seenSetNames,
            IfcExportItem item,
            List<string> warnings,
            ref string? preferredName,
            ref int aecPsetCount)
        {
            ObjectIdCollection psIds;
            try
            {
                psIds = PropertyDataServices.GetPropertySets(targetObj);
            }
            catch (Exception ex)
            {
                if (isDirectEntity && warnings.Count < 20)
                {
                    warnings.Add($"Lỗi đọc danh sách PropertySet trên Handle {targetObj.Handle}: {ex.Message}");
                }
                return;
            }

            if (psIds == null || psIds.Count == 0) return;

            ReadPropertySetIds(
                hostTr, hostDb, extraTrs, targetObj, blockRefPath, psIds,
                defCache, seenSetNames, item, warnings, ref preferredName, ref aecPsetCount);
        }

        private static void ReadPropertySetIds(
            Transaction hostTr,
            Database hostDb,
            Dictionary<Database, Transaction> extraTrs,
            DBObject contextObj,
            ObjectIdCollection blockRefPath,
            ObjectIdCollection psIds,
            Dictionary<ObjectId, PropertySetDefinition?> defCache,
            HashSet<string> seenSetNames,
            IfcExportItem item,
            List<string> warnings,
            ref string? preferredName,
            ref int aecPsetCount)
        {
            foreach (ObjectId psId in psIds)
            {
                if (!psId.IsValid || psId.IsErased) continue;
                try
                {
                    Transaction psTr = GetTransactionForId(psId, hostTr, hostDb, extraTrs);
                    if (psTr.GetObject(psId, OpenMode.ForRead) is not PropertySet ps) continue;

                    PropertySetDefinition? def = GetCachedPropertySetDef(ps.PropertySetDefinition, hostTr, hostDb, extraTrs, defCache);
                    if (def == null || string.IsNullOrWhiteSpace(def.Name)) continue;
                    if (!seenSetNames.Add(def.Name)) continue;

                    var entries = new List<IfcPropertyEntry>();
                    for (int i = 0; i < def.Definitions.Count; i++)
                    {
                        PropertyDefinition pd = def.Definitions[i];
                        try
                        {
                            int pid = pd.Id;
                            if (pid < 0)
                            {
                                try { pid = ps.PropertyNameToId(pd.Name); } catch { pid = -1; }
                            }
                            if (pid < 0) continue;

                            object? raw = ReadPropertyRawValue(ps, def, pd, pid, contextObj, blockRefPath);
                            IfcPropertyEntry entry = ConvertPropertyEntry(pd.Name, raw, pd.DataType);
                            entries.Add(entry);

                            if (preferredName == null && IsComponentNameProperty(pd.Name))
                            {
                                string? valStr = raw?.ToString()?.Trim();
                                if (!string.IsNullOrWhiteSpace(valStr))
                                {
                                    preferredName = valStr;
                                }
                            }
                        }
                        catch (Exception propEx)
                        {
                            if (warnings.Count < 20)
                            {
                                warnings.Add($"Lỗi đọc thuộc tính '{pd.Name}' trong '{def.Name}': {propEx.Message}");
                            }
                        }
                    }

                    if (entries.Count > 0)
                    {
                        item.PropertySets.Add(new IfcPropertySetData(def.Name, entries));
                        aecPsetCount++;
                    }
                }
                catch (Exception psEx)
                {
                    if (warnings.Count < 20)
                    {
                        warnings.Add($"Lỗi đọc PropertySet ({psId}) trên Handle {contextObj.Handle}: {psEx.Message}");
                    }
                }
            }
        }

        private static object? ReadPropertyRawValue(
            PropertySet ps,
            PropertySetDefinition def,
            PropertyDefinition pd,
            int pid,
            DBObject contextObj,
            ObjectIdCollection blockRefPath)
        {
            object? raw = null;

            if (pd.Automatic)
            {
                try { raw = def.GetValue(pid, contextObj, blockRefPath); } catch { }
                if (IsNullOrPlaceholder(raw))
                {
                    try { raw = ps.GetAt(contextObj, blockRefPath, pid); } catch { }
                }
                if (IsNullOrPlaceholder(raw))
                {
                    try { raw = ps.GetAt(pid); } catch { }
                }
            }
            else
            {
                try { raw = ps.GetAt(pid); } catch { }
                if (raw == null && blockRefPath.Count > 0)
                {
                    try { raw = ps.GetAt(contextObj, blockRefPath, pid); } catch { }
                }
                if (raw == null)
                {
                    try { raw = def.GetValue(pid, contextObj, blockRefPath); } catch { }
                }
            }

            if (raw == null && !pd.DefaultIsUnspecified)
            {
                raw = pd.DefaultData;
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

        private static Transaction GetTransactionForId(
            ObjectId id,
            Transaction hostTr,
            Database hostDb,
            Dictionary<Database, Transaction> extraTrs)
        {
            Database? targetDb = id.Database;
            if (targetDb == null || targetDb == hostDb) return hostTr;

            if (extraTrs.TryGetValue(targetDb, out Transaction? existing))
            {
                return existing;
            }

            Transaction? top = targetDb.TransactionManager.TopTransaction;
            if (top != null) return top;

            Transaction newTr = targetDb.TransactionManager.StartTransaction();
            extraTrs[targetDb] = newTr;
            return newTr;
        }

        private static PropertySetDefinition? GetCachedPropertySetDef(
            ObjectId defId,
            Transaction hostTr,
            Database hostDb,
            Dictionary<Database, Transaction> extraTrs,
            Dictionary<ObjectId, PropertySetDefinition?> cache)
        {
            if (cache.TryGetValue(defId, out PropertySetDefinition? cached)) return cached;

            PropertySetDefinition? loaded = null;
            if (defId.IsValid && !defId.IsErased)
            {
                Transaction tr = GetTransactionForId(defId, hostTr, hostDb, extraTrs);
                loaded = tr.GetObject(defId, OpenMode.ForRead) as PropertySetDefinition;
            }
            cache[defId] = loaded;
            return loaded;
        }

        private static IfcPropertyEntry ConvertPropertyEntry(string name, object? raw, AecDataType aecDataType)
        {
            if (raw == null) return new IfcPropertyEntry(name, "", IfcPropertyKind.Text);

            switch (aecDataType)
            {
                case AecDataType.Real:
                    if (raw is float or double or decimal or int or long)
                        return new IfcPropertyEntry(name, Convert.ToDouble(raw, CultureInfo.InvariantCulture), IfcPropertyKind.Real);
                    if (double.TryParse(raw.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out double dInv))
                        return new IfcPropertyEntry(name, dInv, IfcPropertyKind.Real);
                    if (double.TryParse(raw.ToString(), NumberStyles.Any, CultureInfo.CurrentCulture, out double dCur))
                        return new IfcPropertyEntry(name, dCur, IfcPropertyKind.Real);
                    return new IfcPropertyEntry(name, raw.ToString() ?? "", IfcPropertyKind.Text);

                case AecDataType.Integer:
                case AecDataType.AutoIncrement:
                    if (raw is byte or sbyte or short or ushort or int or uint or long or ulong)
                        return new IfcPropertyEntry(name, Convert.ToInt64(raw, CultureInfo.InvariantCulture), IfcPropertyKind.Integer);
                    if (long.TryParse(raw.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long lVal))
                        return new IfcPropertyEntry(name, lVal, IfcPropertyKind.Integer);
                    return new IfcPropertyEntry(name, raw.ToString() ?? "", IfcPropertyKind.Text);

                case AecDataType.TrueFalse:
                    if (raw is bool bVal)
                        return new IfcPropertyEntry(name, bVal, IfcPropertyKind.Boolean);
                    if (bool.TryParse(raw.ToString(), out bool bParsed))
                        return new IfcPropertyEntry(name, bParsed, IfcPropertyKind.Boolean);
                    return new IfcPropertyEntry(name, raw.ToString() ?? "", IfcPropertyKind.Text);

                default:
                    return raw switch
                    {
                        bool b => new IfcPropertyEntry(name, b, IfcPropertyKind.Boolean),
                        byte or sbyte or short or ushort or int or uint or long or ulong =>
                            new IfcPropertyEntry(name, Convert.ToInt64(raw, CultureInfo.InvariantCulture), IfcPropertyKind.Integer),
                        float or double or decimal =>
                            new IfcPropertyEntry(name, Convert.ToDouble(raw, CultureInfo.InvariantCulture), IfcPropertyKind.Real),
                        _ => new IfcPropertyEntry(name, raw.ToString() ?? "", IfcPropertyKind.Text)
                    };
            }
        }

        private static bool IsComponentNameProperty(string propName)
        {
            return propName.Equals("Tên cấu kiện", StringComparison.OrdinalIgnoreCase)
                || propName.Equals("Cấu kiện", StringComparison.OrdinalIgnoreCase)
                || propName.Equals("TenCauKien", StringComparison.OrdinalIgnoreCase)
                || propName.Equals("Name", StringComparison.OrdinalIgnoreCase);
        }

        private static double? ComputeVolumeInCubicMeters(DBObject ent, IfcMeshData mesh, double unitScale)
        {
            if (ent is Solid3d solid)
            {
                try
                {
                    double rawVol = solid.MassProperties.Volume;
                    double toMeterScale = unitScale;
                    if (_lastOutputIsMillimeters) toMeterScale /= 1000.0;
                    double vol = rawVol * toMeterScale * toMeterScale * toMeterScale;
                    if (vol > 0 && !double.IsNaN(vol) && !double.IsInfinity(vol))
                        return vol;
                }
                catch { }
            }

            if (mesh.Triangles.Count >= 4)
            {
                double v = mesh.ComputeSignedVolume();
                if (_lastOutputIsMillimeters) v /= 1_000_000_000.0;
                if (v > 1e-9) return v;
            }
            return null;
        }
    }
}
