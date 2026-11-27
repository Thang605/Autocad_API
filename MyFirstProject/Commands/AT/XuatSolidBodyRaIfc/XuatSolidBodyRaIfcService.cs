using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Commands.AT.XuatSolidBodyRaIfc.Core;
using MyFirstProject.Shared.UI;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc
{
    /// <summary>
    /// Xử lý trích xuất Solid3d / Body (kèm màu sắc & Property Sets) từ bản vẽ CAD và ghi ra file IFC.
    /// </summary>
    internal static partial class XuatSolidBodyRaIfcService
    {
        private static bool _lastOutputIsMillimeters;

        public static IfcExportResult Execute(Database db, Editor ed, XuatSolidBodyRaIfcOptions options)
        {
            var result = new IfcExportResult { OutputPath = options.OutputFilePath };
            var items = new List<IfcExportItem>();

            double unitScale = ResolveUnitScale(db.Insunits, options.OutputUnit, out bool outputInMeters);
            _lastOutputIsMillimeters = !outputInMeters;
            result.UnitScale = unitScale;
            result.DrawingInsunits = db.Insunits.ToString();

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var extraTrs = new Dictionary<Database, Transaction>();
                var layerCache = new Dictionary<ObjectId, LayerVisualInfo>();
                var defCache = new Dictionary<ObjectId, PropertySetDefinition?>();
                var visitedBlocks = new HashSet<ObjectId>();
                var parentBlockRefs = new List<BlockReference>();

                try
                {
                    List<ObjectId> targetIds = CollectTargetIds(tr, db, options);
                    foreach (ObjectId id in targetIds)
                    {
                        if (!id.IsValid || id.IsErased) continue;
                        if (tr.GetObject(id, OpenMode.ForRead) is not Entity ent) continue;

                        ExtractFromEntity(
                            tr,
                            db,
                            extraTrs,
                            ent,
                            Matrix3d.Identity,
                            parentBlockColor: null,
                            parentBlockTransparency: 0.0,
                            parentBlockRefs,
                            layerCache,
                            defCache,
                            visitedBlocks,
                            unitScale,
                            options,
                            items,
                            result);
                    }
                }
                finally
                {
                    foreach (Transaction extraTr in extraTrs.Values)
                    {
                        try { extraTr.Commit(); } catch { }
                        try { extraTr.Dispose(); } catch { }
                    }
                }

                tr.Commit();
            }

            if (items.Count == 0)
            {
                result.Warnings.Add("Không tìm thấy đối tượng Solid3d / Body hợp lệ nào để xuất.");
                return result;
            }

            Vec3 offset = ComputeAndApplyCoordinateShift(items, options.CoordinateMode, outputInMeters, out Vec3 worldMin, out Vec3 worldMax);
            result.AppliedOffset = offset;
            result.WorldMin = worldMin;
            result.WorldMax = worldMax;
            result.ExportedCount = items.Count;

            using (var writer = new IfcWriter(options.OutputFilePath, options, outputInMeters, offset))
            {
                writer.WriteAll(items);
            }

            if (File.Exists(options.OutputFilePath))
            {
                result.FileSizeBytes = new FileInfo(options.OutputFilePath).Length;
            }

            WriteReport(ed, options, result, outputInMeters);

            if (options.OpenFolderAfterExport && File.Exists(options.OutputFilePath))
            {
                try
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{options.OutputFilePath}\"")
                    {
                        UseShellExecute = true
                    });
                }
                catch { }
            }

            return result;
        }

        private static List<ObjectId> CollectTargetIds(Transaction tr, Database db, XuatSolidBodyRaIfcOptions options)
        {
            if (options.SourceScope == IfcSourceScope.SelectedEntities)
            {
                return PersistentState.FilterAlive(options.SourceIds, db);
            }

            var ids = new List<ObjectId>();
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            foreach (ObjectId id in ms)
            {
                if (id.IsValid && !id.IsErased) ids.Add(id);
            }
            return ids;
        }

        private static Vec3 ComputeAndApplyCoordinateShift(
            List<IfcExportItem> items,
            IfcCoordinateMode mode,
            bool outputInMeters,
            out Vec3 worldMin,
            out Vec3 worldMax)
        {
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            bool hasPt = false;

            foreach (IfcExportItem item in items)
            {
                foreach (Vec3 v in item.Mesh.Vertices)
                {
                    hasPt = true;
                    if (v.X < minX) minX = v.X;
                    if (v.Y < minY) minY = v.Y;
                    if (v.Z < minZ) minZ = v.Z;
                    if (v.X > maxX) maxX = v.X;
                    if (v.Y > maxY) maxY = v.Y;
                    if (v.Z > maxZ) maxZ = v.Z;
                }
            }

            if (!hasPt)
            {
                worldMin = default;
                worldMax = default;
                return new Vec3(0.0, 0.0, 0.0);
            }

            worldMin = new Vec3(minX, minY, minZ);
            worldMax = new Vec3(maxX, maxY, maxZ);

            if (mode == IfcCoordinateMode.KeepWorldCoordinates)
                return new Vec3(0.0, 0.0, 0.0);

            double cx = (minX + maxX) * 0.5;
            double cy = (minY + maxY) * 0.5;
            double threshold = outputInMeters ? 1_000.0 : 1_000_000.0;

            if ((mode == IfcCoordinateMode.SiteLocalPlacement || mode == IfcCoordinateMode.ShiftWithMapConversion)
                && Math.Abs(cx) < threshold && Math.Abs(cy) < threshold)
            {
                return new Vec3(0.0, 0.0, 0.0);
            }

            var offset = new Vec3(Math.Round(cx, 3), Math.Round(cy, 3), 0.0);
            foreach (IfcExportItem item in items)
            {
                List<Vec3> verts = item.Mesh.Vertices;
                for (int i = 0; i < verts.Count; i++)
                {
                    verts[i] = verts[i] - offset;
                }
            }
            return offset;
        }

        private static double ResolveUnitScale(UnitsValue insunits, IfcOutputUnit outputUnit, out bool outputInMeters)
        {
            double drawingToMeters = insunits switch
            {
                UnitsValue.Millimeters => 0.001,
                UnitsValue.Centimeters => 0.01,
                UnitsValue.Decimeters => 0.1,
                UnitsValue.Meters => 1.0,
                UnitsValue.Kilometers => 1000.0,
                UnitsValue.Inches => 0.0254,
                UnitsValue.Feet => 0.3048,
                UnitsValue.Yards => 0.9144,
                UnitsValue.Miles => 1609.344,
                UnitsValue.USSurveyFeet => 1200.0 / 3937.0,
                _ => 1.0
            };

            switch (outputUnit)
            {
                case IfcOutputUnit.Keep1To1Millimeters:
                    outputInMeters = false;
                    return 1.0;
                case IfcOutputUnit.ConvertByInsunitsToMeters:
                    outputInMeters = true;
                    return drawingToMeters;
                case IfcOutputUnit.ConvertByInsunitsToMillimeters:
                    outputInMeters = false;
                    return drawingToMeters * 1000.0;
                default: // Keep1To1Meters
                    outputInMeters = true;
                    return 1.0;
            }
        }

        private static void WriteReport(Editor ed, XuatSolidBodyRaIfcOptions options, IfcExportResult result, bool outputInMeters)
        {
            string sizeText = result.FileSizeBytes >= 1024 * 1024
                ? $"{result.FileSizeBytes / (1024.0 * 1024.0):F2} MB"
                : $"{result.FileSizeBytes / 1024.0:F1} KB";
            string unitText = outputInMeters ? "Mét (m)" : "Milimét (mm)";

            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage($"\n[AT_Xuat_Solid_Body_Ra_Ifc] Đã xuất thành công: {result.OutputPath}");
            ed.WriteMessage($"\n  • Schema / Đơn vị: {IfcStepFormatter.GetSchemaHeaderName(options.SchemaVersion)} | {unitText} (INSUNITS={result.DrawingInsunits}, Scale={result.UnitScale:G6})");
            ed.WriteMessage($"\n  • Đối tượng xuất:  {result.ExportedCount} (Solid3d: {result.SolidCount}, Body: {result.BodyCount}, Surface: {result.SurfaceCount}, Khác: {result.OtherCount})");
            ed.WriteMessage($"\n  • Property Sets:   {result.ItemsWithAecPsets}/{result.ExportedCount} đối tượng có AEC Property Sets ({result.TotalAecPsets} bộ thuộc tính)");
            ed.WriteMessage($"\n  • Tổng tam giác:   {result.TotalTriangles:N0} | Dung lượng: {sizeText}");
            ed.WriteMessage($"\n  • Phạm vi tọa độ:  Min({result.WorldMin.X:F3}, {result.WorldMin.Y:F3}, {result.WorldMin.Z:F3}) -> Max({result.WorldMax.X:F3}, {result.WorldMax.Y:F3}, {result.WorldMax.Z:F3})");
            if (Math.Abs(result.AppliedOffset.X) > 1e-6 || Math.Abs(result.AppliedOffset.Y) > 1e-6)
            {
                ed.WriteMessage($"\n  • Chế độ tọa độ:   {options.CoordinateMode} | dX={result.AppliedOffset.X:F3}, dY={result.AppliedOffset.Y:F3}");
            }
            if (result.ItemsWithoutAecPsets > 0)
            {
                ed.WriteMessage($"\n  • Lưu ý PSet:      {result.ItemsWithoutAecPsets} đối tượng không có AEC Property Sets trên bản vẽ gốc.");
            }
            if (result.SkippedCount > 0)
            {
                ed.WriteMessage($"\n  • Bỏ qua:          {result.SkippedCount} đối tượng");
            }
            ed.WriteMessage("\n=======================================================\n");
        }
    }
}
