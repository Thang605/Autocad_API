using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Commands.AT.XuatSolidBodyRaIfc.Core;
using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc
{
    internal static partial class XuatSolidBodyRaIfcService
    {
        private static void PopulatePropertySets(
            Transaction tr,
            Entity ent,
            string entityType,
            string layerName,
            IfcMeshData mesh,
            double unitScale,
            XuatSolidBodyRaIfcOptions options,
            Dictionary<ObjectId, PropertySetDefinition?> defCache,
            IfcExportItem item,
            out string? preferredName)
        {
            preferredName = null;
            var emptyPath = new ObjectIdCollection();

            if (options.ExportAecPropertySets)
            {
                try
                {
                    ObjectIdCollection psIds = PropertyDataServices.GetPropertySets(ent);
                    foreach (ObjectId psId in psIds)
                    {
                        if (!psId.IsValid || psId.IsErased) continue;
                        if (tr.GetObject(psId, OpenMode.ForRead) is not PropertySet ps) continue;

                        PropertySetDefinition? def = GetCachedPropertySetDef(tr, defCache, ps.PropertySetDefinition);
                        if (def == null) continue;

                        var entries = new List<IfcPropertyEntry>();
                        for (int i = 0; i < def.Definitions.Count; i++)
                        {
                            PropertyDefinition pd = def.Definitions[i];
                            int pid;
                            try { pid = ps.PropertyNameToId(pd.Name); }
                            catch { pid = -1; }
                            if (pid < 0) continue;

                            object? raw = null;
                            try { raw = def.GetValue(pid, ent, emptyPath); } catch { }
                            if (raw == null)
                            {
                                try { raw = ps.GetAt(pid); } catch { }
                            }

                            IfcPropertyEntry entry = ConvertPropertyEntry(pd.Name, raw);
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

                        if (entries.Count > 0)
                        {
                            item.PropertySets.Add(new IfcPropertySetData(def.Name, entries));
                        }
                    }
                }
                catch
                {
                    // Bỏ qua nếu bản vẽ không có AEC Property Data hoặc entity không hỗ trợ
                }
            }

            double? volumeM3 = ComputeVolumeInCubicMeters(ent, mesh, unitScale, item);
            item.VolumeM3 = volumeM3;

            if (options.ExportCadMetadataPset)
            {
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
                    metaProps.Add(new IfcPropertyEntry("Length_X", Math.Round(max.X - min.X, 4), IfcPropertyKind.Real));
                    metaProps.Add(new IfcPropertyEntry("Width_Y", Math.Round(max.Y - min.Y, 4), IfcPropertyKind.Real));
                    metaProps.Add(new IfcPropertyEntry("Height_Z", Math.Round(max.Z - min.Z, 4), IfcPropertyKind.Real));
                }

                item.PropertySets.Add(new IfcPropertySetData("Pset_CadMetadata", metaProps));
            }
        }

        private static PropertySetDefinition? GetCachedPropertySetDef(
            Transaction tr,
            Dictionary<ObjectId, PropertySetDefinition?> cache,
            ObjectId defId)
        {
            if (cache.TryGetValue(defId, out PropertySetDefinition? cached)) return cached;

            PropertySetDefinition? loaded = null;
            if (defId.IsValid && !defId.IsErased)
            {
                loaded = tr.GetObject(defId, OpenMode.ForRead) as PropertySetDefinition;
            }
            cache[defId] = loaded;
            return loaded;
        }

        private static IfcPropertyEntry ConvertPropertyEntry(string name, object? raw)
        {
            if (raw == null) return new IfcPropertyEntry(name, "", IfcPropertyKind.Text);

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

        private static bool IsComponentNameProperty(string propName)
        {
            return propName.Equals("Tên cấu kiện", StringComparison.OrdinalIgnoreCase)
                || propName.Equals("Cấu kiện", StringComparison.OrdinalIgnoreCase)
                || propName.Equals("TenCauKien", StringComparison.OrdinalIgnoreCase)
                || propName.Equals("Name", StringComparison.OrdinalIgnoreCase);
        }

        private static double? ComputeVolumeInCubicMeters(
            DBObject ent,
            IfcMeshData mesh,
            double unitScale,
            IfcExportItem item)
        {
            // Quy đổi thể tích về m3: nếu outputUnit là mm thì đỉnh trong mesh đang ở mm -> chia 1e9; nếu ở m -> giữ nguyên
            double meshToMeter = item.EntityType == "Solid3d" || item.EntityType == "Body" ? 1.0 : 1.0;
            _ = meshToMeter;

            if (ent is Solid3d solid)
            {
                try
                {
                    double rawVol = solid.MassProperties.Volume;
                    // unitScale là từ drawing -> outputUnit; nếu outputUnit == mm, cần quy về m3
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
