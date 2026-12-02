using System;
using System.Collections.Generic;

using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

using MyFirstProject.Commands.AT.Gop3DSolid.Core;

using CadColor = Autodesk.AutoCAD.Colors.Color;
using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace MyFirstProject.Commands.AT.Gop3DSolid
{
    internal static partial class Gop3DSolidService
    {
        public static void WriteExecutionReport(Editor ed, Gop3DSolidResult res)
        {
            ed.WriteMessage("\n======================================================================");
            ed.WriteMessage($"\n  [AT_Gop_3D_Solid] {res.Message}");
            if (!res.Success)
            {
                foreach (string w in res.Warnings) ed.WriteMessage($"\n  ! {w}");
                ed.WriteMessage("\n======================================================================");
                return;
            }

            int totalIn = res.InputSolidCount + res.ConvertedBodyCount;
            double deltaVol = res.TotalOutputVolume - res.TotalInputVolume;
            ed.WriteMessage($"\n  • Đầu vào: {totalIn} khối ({res.InputSolidCount} 3D Solid, {res.ConvertedBodyCount} Body chuyển đổi) -> Đầu ra: {res.OutputSolidCount} khối");
            ed.WriteMessage($"\n  • Thể tích: Trước {res.TotalInputVolume:N3} m³ | Sau {res.TotalOutputVolume:N3} m³ | Chênh lệch {deltaVol:+#,##0.000;-#,##0.000;0.000} m³");
            ed.WriteMessage($"\n  • Đã xóa nguồn: {res.ErasedOriginalCount} | Giữ nguyên: {res.PreservedOriginalCount} | Thời gian: {res.ElapsedSeconds:F2}s");

            foreach (Gop3DSolidGroupSummary g in res.GroupSummaries)
            {
                ed.WriteMessage(
                    $"\n    - Nhóm [{g.GroupName}]: {g.InputCount} -> {g.OutputCount} khối | " +
                    $"V: {g.InputVolume:N3} -> {g.OutputVolume:N3} m³ | " +
                    $"Ghép (chạm {g.TouchingMerges}, rời {g.DisjointMerges}, phục hồi {g.FallbackMerges}, lỗi {g.FailedPairs}) | {g.ElapsedSeconds:F2}s");
            }

            foreach (string w in res.Warnings) ed.WriteMessage($"\n  ! {w}");
            ed.WriteMessage("\n======================================================================");
        }

        private static void WriteOutputNodes(
            Transaction tr,
            Database db,
            BlockTableRecord modelSpace,
            List<MergeWorkNode> nodes,
            Gop3DSolidOptions options,
            List<string> warnings,
            List<ObjectId> createdIds,
            List<ObjectId> preservedIds,
            ref int erasedOriginalCount,
            ref double totalOutputVol)
        {
            ObjectId customLayerId = ObjectId.Null;
            if (options.OutputLayerMode == TargetLayerMode.CustomLayer && !string.IsNullOrWhiteSpace(options.TargetLayerName))
            {
                customLayerId = EnsureLayerExists(tr, db, options.TargetLayerName.Trim());
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                MergeWorkNode node = nodes[i];
                double outVol = SafeGetVolume(node.Solid);

                bool keepExisting =
                    node.AbsorbedSourceIds.Count == 1 &&
                    node.WasOriginalSolid &&
                    options.DeleteOriginals &&
                    !NeedsPropertyRewrite(node, options);

                if (keepExisting)
                {
                    SafeDispose(node.Solid);
                    preservedIds.Add(node.PrimarySourceId);
                    totalOutputVol += outVol;
                    continue;
                }

                try
                {
                    node.Solid.SetDatabaseDefaults(db);
                    node.Solid.LayerId = !customLayerId.IsNull
                        ? customLayerId
                        : EnsureLayerExists(tr, db, node.PrimaryLayerName);
                    node.Solid.Color = options.OutputColorMode == TargetColorMode.KeepPrimaryColor
                        ? node.PrimaryColor
                        : CadColor.FromColorIndex(ColorMethod.ByLayer, 256);

                    ObjectId newId = modelSpace.AppendEntity(node.Solid);
                    tr.AddNewlyCreatedDBObject(node.Solid, true);
                    createdIds.Add(newId);
                    totalOutputVol += outVol;

                    if (options.CopyPropertySets &&
                        tr.GetObject(node.PrimarySourceId, OpenMode.ForRead) is CadEntity srcEnt)
                    {
                        CopyPropertySetsSafe(tr, srcEnt, node.Solid, warnings);
                    }

                    if (options.DeleteOriginals)
                    {
                        for (int k = 0; k < node.AbsorbedSourceIds.Count; k++)
                        {
                            ObjectId oldId = node.AbsorbedSourceIds[k];
                            if (tr.GetObject(oldId, OpenMode.ForWrite) is CadEntity oldEnt && !oldEnt.IsErased)
                            {
                                oldEnt.Erase(true);
                                erasedOriginalCount++;
                            }
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    SafeDispose(node.Solid);
                    warnings.Add($"Không thể ghi khối kết quả cho nguồn H={node.PrimarySourceId.Handle}: {ex.Message}");
                }
            }
        }

        private static bool NeedsPropertyRewrite(MergeWorkNode node, Gop3DSolidOptions options)
        {
            if (options.OutputLayerMode == TargetLayerMode.CustomLayer &&
                !string.Equals(node.PrimaryLayerName, options.TargetLayerName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (options.OutputColorMode == TargetColorMode.ByLayer && !node.PrimaryColor.IsByLayer)
            {
                return true;
            }
            return false;
        }

        private static void CopyPropertySetsSafe(Transaction tr, CadEntity sourceEnt, CadEntity destEnt, List<string> warnings)
        {
            try
            {
                ObjectIdCollection psIds = PropertyDataServices.GetPropertySets(sourceEnt);
                if (psIds == null || psIds.Count == 0) return;

                foreach (ObjectId psId in psIds)
                {
                    if (!psId.IsValid || psId.IsErased) continue;
                    if (tr.GetObject(psId, OpenMode.ForRead) is not PropertySet srcPs) continue;
                    ObjectId defId = srcPs.PropertySetDefinition;
                    if (tr.GetObject(defId, OpenMode.ForRead) is not PropertySetDefinition def) continue;

                    ObjectId destPsId = PropertyDataServices.GetPropertySet(destEnt, defId);
                    if (destPsId.IsNull)
                    {
                        PropertyDataServices.AddPropertySet(destEnt, defId);
                        destPsId = PropertyDataServices.GetPropertySet(destEnt, defId);
                    }
                    if (destPsId.IsNull) continue;
                    if (tr.GetObject(destPsId, OpenMode.ForWrite) is not PropertySet destPs) continue;

                    for (int i = 0; i < def.Definitions.Count; i++)
                    {
                        PropertyDefinition pd = def.Definitions[i];
                        if (pd is PropertyDefinitionFormula || IsAutomaticProperty(pd)) continue;
                        try
                        {
                            int srcPropId = srcPs.PropertyNameToId(pd.Name);
                            int dstPropId = destPs.PropertyNameToId(pd.Name);
                            object? val = srcPs.GetAt(srcPropId);
                            if (val != null) destPs.SetAt(dstPropId, val);
                        }
                        catch { }
                    }
                }
            }
            catch (System.Exception ex)
            {
                warnings.Add($"Không thể sao chép Property Set từ H={sourceEnt.Handle}: {ex.Message}");
            }
        }

        private static bool IsAutomaticProperty(PropertyDefinition pd)
        {
            try { return pd.Automatic; }
            catch { return false; }
        }

        private static ObjectId EnsureLayerExists(Transaction tr, Database db, string layerName)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(layerName)) return lt[layerName];

            lt.UpgradeOpen();
            var ltr = new LayerTableRecord { Name = layerName };
            ObjectId id = lt.Add(ltr);
            tr.AddNewlyCreatedDBObject(ltr, true);
            return id;
        }

        private static LayerTableRecord? GetLayerRecord(
            Transaction tr,
            ObjectId layerId,
            Dictionary<ObjectId, LayerTableRecord?> cache)
        {
            if (cache.TryGetValue(layerId, out LayerTableRecord? cached)) return cached;
            var ltr = tr.GetObject(layerId, OpenMode.ForRead) as LayerTableRecord;
            cache[layerId] = ltr;
            return ltr;
        }

        private static bool IsLayerVisible(Transaction tr, ObjectId layerId, Dictionary<ObjectId, bool> cache)
        {
            if (layerId.IsNull || !layerId.IsValid) return true;
            if (cache.TryGetValue(layerId, out bool visible)) return visible;

            bool result = true;
            if (tr.GetObject(layerId, OpenMode.ForRead) is LayerTableRecord ltr)
            {
                result = !ltr.IsOff && !ltr.IsFrozen;
            }
            cache[layerId] = result;
            return result;
        }

        private static void RelockLayers(Transaction tr, HashSet<ObjectId> unlockedLayerIds)
        {
            foreach (ObjectId lid in unlockedLayerIds)
            {
                try
                {
                    if (tr.GetObject(lid, OpenMode.ForWrite) is LayerTableRecord ltr) ltr.IsLocked = true;
                }
                catch { }
            }
        }

        private static void DisposeUnappendedNodes(List<MergeWorkNode> nodes)
        {
            for (int i = 0; i < nodes.Count; i++) SafeDispose(nodes[i].Solid);
        }

        private static SolidBounds3D SafeGetBounds(Solid3d solid)
        {
            try
            {
                Extents3d ext = solid.GeometricExtents;
                return new SolidBounds3D(
                    ext.MinPoint.X, ext.MinPoint.Y, ext.MinPoint.Z,
                    ext.MaxPoint.X, ext.MaxPoint.Y, ext.MaxPoint.Z);
            }
            catch
            {
                return default;
            }
        }

        private static double SafeGetVolume(Solid3d solid)
        {
            try
            {
                double v = solid.MassProperties.Volume;
                return double.IsFinite(v) && v > 0 ? v : 0.0;
            }
            catch
            {
                return 0.0;
            }
        }

        private static double SumInputVolumes(List<MergeWorkNode> nodes)
        {
            double sum = 0.0;
            for (int i = 0; i < nodes.Count; i++) sum += nodes[i].InputVolume;
            return sum;
        }

        private static double SumActualVolumes(List<MergeWorkNode> nodes)
        {
            double sum = 0.0;
            for (int i = 0; i < nodes.Count; i++) sum += SafeGetVolume(nodes[i].Solid);
            return sum;
        }

        private static string FormatRepresentativeHandles(List<MergeWorkNode> nodes, int limit)
        {
            var list = new List<string>(Math.Min(limit, nodes.Count));
            for (int i = 0; i < nodes.Count && i < limit; i++)
            {
                list.Add(nodes[i].PrimarySourceId.Handle.ToString());
            }
            return nodes.Count > limit ? $"{string.Join(", ", list)}..." : string.Join(", ", list);
        }

        private static void SafeDispose(Solid3d? solid)
        {
            if (solid == null) return;
            try
            {
                if (!solid.IsDisposed && solid.ObjectId.IsNull) solid.Dispose();
            }
            catch { }
        }
    }
}
