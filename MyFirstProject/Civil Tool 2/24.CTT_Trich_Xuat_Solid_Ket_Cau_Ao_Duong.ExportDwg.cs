using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using CivSurface = Autodesk.Civil.DatabaseServices.TinSurface;

namespace MyFirstProject.Civil_Tool_2
{
    public partial class CTT_Trich_Xuat_Solid_Ket_Cau_Ao_Duong_Command
    {
        private sealed class PendingSurfaceExportJob
        {
            public string LayerName { get; init; } = string.Empty;
            public ushort AciColor { get; init; } = 1;
            public List<TinTri> Triangles { get; init; } = new List<TinTri>();
        }

        private static PavementSolidExtractionResult ThucHienTrichXuatRaFileDwg(
            Database sourceDb,
            Editor ed,
            List<ObjectId> surfaceIds,
            List<PavementLayerItem> activeLayers,
            PavementSolidStackMode stackMode,
            bool keepTwoDecimals,
            bool updateExistingLayerColor,
            PavementSolidOutputOptions outputOptions,
            Action<int, string>? progressCallback)
        {
            string? validationError = ValidateAndNormalizeOutputPath(outputOptions, out string outputPath);
            if (!string.IsNullOrEmpty(validationError))
            {
                return new PavementSolidExtractionResult
                {
                    Success = false,
                    Destination = outputOptions.Destination,
                    OutputFilePath = outputPath,
                    Message = validationError
                };
            }

            var resolvedLayers = BuildResolvedLayerInfos(activeLayers, keepTwoDecimals);
            bool hasAnySolidLayer = activeLayers.Any(x => Math.Abs(x.Thickness) > 1e-5);
            string tempLayerName = hasAnySolidLayer
                ? $"__TMP_KCAD_{Guid.NewGuid():N}".Substring(0, 20)
                : string.Empty;

            var tempSolidIds = new ObjectIdCollection();
            var solidTargetLayerMap = new Dictionary<ObjectId, (string LayerName, ushort AciColor)>();
            var surfaceJobs = new List<PendingSurfaceExportJob>();
            var summaryReport = new StringBuilder();
            int validSurfaceCount = 0;

            try
            {
                if (hasAnySolidLayer && !TryEnsureTempLayer(sourceDb, tempLayerName, out string tempLayerError))
                {
                    return new PavementSolidExtractionResult
                    {
                        Success = false,
                        Destination = outputOptions.Destination,
                        OutputFilePath = outputPath,
                        Message = tempLayerError
                    };
                }

                ed.WriteMessage("\n======================================================================");
                ed.WriteMessage("\n  TRÍCH XUẤT 3D SOLID / SURFACE RA FILE CAD (CTT_XUAT_SOLID_KCAD_TU_MAT_PHANG)");
                ed.WriteMessage($"\n  File đích: {outputPath}");
                ed.WriteMessage("\n======================================================================");

                CollectEntitiesFromSourceSurfaces(
                    sourceDb,
                    ed,
                    surfaceIds,
                    activeLayers,
                    resolvedLayers,
                    stackMode,
                    hasAnySolidLayer,
                    tempLayerName,
                    tempSolidIds,
                    solidTargetLayerMap,
                    surfaceJobs,
                    summaryReport,
                    ref validSurfaceCount,
                    progressCallback);

                int totalSurfaceTris = surfaceJobs.Sum(j => j.Triangles.Count);
                if (tempSolidIds.Count == 0 && totalSurfaceTris == 0)
                {
                    return new PavementSolidExtractionResult
                    {
                        Success = false,
                        Destination = outputOptions.Destination,
                        OutputFilePath = outputPath,
                        Message = "Không tạo được đối tượng 3D Solid hoặc Surface nào từ mặt phẳng đã chọn. Không tạo file DWG rỗng."
                    };
                }

                string? targetDir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
                {
                    Directory.CreateDirectory(targetDir);
                }

                var (exportedSolidsCount, exportedSurfacesCount) = WriteEntitiesToTargetDwg(
                    sourceDb,
                    outputOptions.Destination,
                    outputPath,
                    resolvedLayers,
                    updateExistingLayerColor,
                    tempLayerName,
                    tempSolidIds,
                    solidTargetLayerMap,
                    surfaceJobs);

                int totalExported = exportedSolidsCount + exportedSurfacesCount;
                if (totalExported == 0)
                {
                    return new PavementSolidExtractionResult
                    {
                        Success = false,
                        Destination = outputOptions.Destination,
                        OutputFilePath = outputPath,
                        Message = "Không xuất được đối tượng nào vào file DWG đích."
                    };
                }

                long fileSizeBytes = 0;
                try
                {
                    if (File.Exists(outputPath)) fileSizeBytes = new FileInfo(outputPath).Length;
                }
                catch { }

                ed.WriteMessage($"\n\n🎉 HOÀN TẤT! Đã xuất {exportedSolidsCount} 3D Solid và {exportedSurfacesCount} Surface (từ {validSurfaceCount} mặt phẳng) ra file:");
                ed.WriteMessage($"\n   {outputPath} ({fileSizeBytes / 1024.0:F1} KB)");
                ed.WriteMessage("\n======================================================================\n");

                string heading = exportedSurfacesCount > 0 && exportedSolidsCount > 0
                    ? $"Đã xuất thành công {exportedSolidsCount} 3D Solid và {exportedSurfacesCount} Surface ra file CAD!"
                    : (exportedSurfacesCount > 0
                        ? $"Đã xuất thành công {exportedSurfacesCount} đối tượng Surface ra file CAD!"
                        : $"Đã xuất thành công {exportedSolidsCount} đối tượng 3D Solid ra file CAD!");

                return new PavementSolidExtractionResult
                {
                    Success = true,
                    TotalSolidsCreated = exportedSolidsCount,
                    TotalSurfacesCreated = exportedSurfacesCount,
                    Destination = outputOptions.Destination,
                    OutputFilePath = outputPath,
                    Message = $"{heading}\n\n📁 File DWG: {outputPath} ({fileSizeBytes / 1024.0:F1} KB)\n\n{summaryReport}"
                };
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n❌ Lỗi xuất cấu kiện ra file CAD: {ex.Message}");
                return new PavementSolidExtractionResult
                {
                    Success = false,
                    Destination = outputOptions.Destination,
                    OutputFilePath = outputPath,
                    Message = $"Lỗi khi xuất đối tượng ra file CAD:\n{ex.Message}"
                };
            }
            finally
            {
                CleanupTempSolidsAndLayer(sourceDb, tempSolidIds, tempLayerName);
            }
        }

        private static string? ValidateAndNormalizeOutputPath(PavementSolidOutputOptions outputOptions, out string normalizedPath)
        {
            string rawPath = (outputOptions.OutputFilePath ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                normalizedPath = string.Empty;
                return "Vui lòng chọn đường dẫn file CAD (.dwg) đích trước khi xuất.";
            }

            if (!rawPath.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase))
            {
                rawPath += ".dwg";
            }

            try
            {
                normalizedPath = Path.GetFullPath(rawPath);
            }
            catch (System.Exception ex)
            {
                normalizedPath = rawPath;
                return $"Đường dẫn file CAD không hợp lệ:\n{ex.Message}";
            }

            if (IsFileOpenInAutoCad(normalizedPath))
            {
                return $"File đích '{normalizedPath}' đang được mở trong AutoCAD. Vui lòng đóng file hoặc chọn tên file khác.";
            }

            if (outputOptions.Destination == PavementSolidOutputDestination.ExistingDrawing && !File.Exists(normalizedPath))
            {
                return $"File CAD đích '{normalizedPath}' không tồn tại để thêm đối tượng.";
            }

            if (outputOptions.Destination == PavementSolidOutputDestination.NewDrawing &&
                File.Exists(normalizedPath) &&
                !outputOptions.OverwriteExisting)
            {
                return $"File CAD '{normalizedPath}' đã tồn tại. Hãy bật 'Ghi đè nếu đã tồn tại' hoặc chọn tên file khác.";
            }

            return null;
        }

        private static List<(string LayerName, ushort AciColor)> BuildResolvedLayerInfos(
            List<PavementLayerItem> activeLayers,
            bool keepTwoDecimals)
        {
            var result = new List<(string LayerName, ushort AciColor)>(activeLayers.Count);
            foreach (var layerItem in activeLayers)
            {
                string layerName = TrichXuatSolidKetCauAoDuongForm.BuildLayerName(
                    layerItem.StructureName,
                    layerItem.MaterialName,
                    layerItem.Thickness,
                    keepTwoDecimals).ToUpperInvariant();
                string sanitized = TrichXuatSolidKetCauAoDuongForm.SanitizeLayerPart(layerName).ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(sanitized)) sanitized = "KCAD_0.06";

                ushort aci = (layerItem.AciColor >= 1 && layerItem.AciColor <= 255)
                    ? layerItem.AciColor
                    : (ushort)1;
                result.Add((sanitized, aci));
            }
            return result;
        }

        private static bool TryEnsureTempLayer(Database db, string tempLayerName, out string errorMessage)
        {
            errorMessage = string.Empty;
            using Transaction trLayer = db.TransactionManager.StartTransaction();
            if (trLayer.GetObject(db.LayerTableId, OpenMode.ForWrite) is not LayerTable layerTable)
            {
                errorMessage = "Không thể mở bảng LayerTable của bản vẽ nguồn.";
                return false;
            }

            string mutableName = tempLayerName;
            EnsureLayerExistsAndReady(db, trLayer, layerTable, ref mutableName, 7, false);
            trLayer.Commit();
            return true;
        }

        private static void CollectEntitiesFromSourceSurfaces(
            Database sourceDb,
            Editor ed,
            List<ObjectId> surfaceIds,
            List<PavementLayerItem> activeLayers,
            List<(string LayerName, ushort AciColor)> resolvedLayers,
            PavementSolidStackMode stackMode,
            bool hasAnySolidLayer,
            string tempLayerName,
            ObjectIdCollection tempSolidIds,
            Dictionary<ObjectId, (string LayerName, ushort AciColor)> solidTargetLayerMap,
            List<PendingSurfaceExportJob> surfaceJobs,
            StringBuilder summaryReport,
            ref int validSurfaceCount,
            Action<int, string>? progressCallback)
        {
            using Transaction trSource = sourceDb.TransactionManager.StartTransaction();
            int currentStep = 0;

            foreach (ObjectId surfId in surfaceIds)
            {
                if (surfId.IsNull || !surfId.IsValid || surfId.IsErased) continue;

                OpenMode openMode = hasAnySolidLayer ? OpenMode.ForWrite : OpenMode.ForRead;
                if (trSource.GetObject(surfId, openMode) is not CivSurface tinSurf) continue;

                validSurfaceCount++;
                double surfMaxZ = 0.0;
                bool hasSurfMaxZ = TryGetSurfaceMaxZ(tinSurf, out surfMaxZ);

                ed.WriteMessage($"\n\n▶ Mặt phẳng nguồn: {tinSurf.Name}");
                summaryReport.AppendLine($"▶ Mặt phẳng nguồn: {tinSurf.Name}");

                double cumulativeDepth = 0.0;

                for (int i = 0; i < activeLayers.Count; i++)
                {
                    var layerItem = activeLayers[i];
                    double thickness = Math.Abs(layerItem.Thickness);
                    var (targetLayerName, aciColor) = resolvedLayers[i];

                    currentStep++;

                    if (thickness <= 1e-5)
                    {
                        progressCallback?.Invoke(
                            currentStep,
                            $"Đang thu thập Lớp {i + 1}/{activeLayers.Count}: {targetLayerName} (bề mặt không độ dày)...");

                        double zOffset = stackMode switch
                        {
                            PavementSolidStackMode.StackDownFromTopSurface => -cumulativeDepth,
                            PavementSolidStackMode.StackUpFromBottomSurface => cumulativeDepth,
                            _ => 0.0
                        };

                        List<TinTri> tris = CollectVisibleTinTriangles(tinSurf, zOffset);
                        surfaceJobs.Add(new PendingSurfaceExportJob
                        {
                            LayerName = targetLayerName,
                            AciColor = aciColor,
                            Triangles = tris
                        });

                        ed.WriteMessage($"\n  • Lớp {i + 1}: Layer [{targetLayerName}] | Không độ dày (Surface) | {tris.Count} tam giác");
                        summaryReport.AppendLine($"  • Lớp {i + 1}: {targetLayerName} (Không độ dày, Z: {zOffset:+0.000;-0.000;0.000}m) -> {tris.Count} tam giác");
                        continue;
                    }

                    progressCallback?.Invoke(
                        currentStep,
                        $"Đang tạo Lớp {i + 1}/{activeLayers.Count}: {targetLayerName} (dày {thickness:0.###}m)...");

                    double depthParam = (stackMode == PavementSolidStackMode.StackUpFromBottomSurface)
                        ? thickness
                        : -thickness;

                    ObjectIdCollection? solidIds = null;
                    try
                    {
                        solidIds = tinSurf.CreateSolidsAtDepth(depthParam, tempLayerName, aciColor);
                    }
                    catch (System.Exception exCreate)
                    {
                        ed.WriteMessage($"\n  ⚠️ Lỗi khi gọi CreateSolidsAtDepth cho lớp '{targetLayerName}': {exCreate.Message}");
                        continue;
                    }

                    int layerSolidCount = 0;
                    if (solidIds != null && solidIds.Count > 0)
                    {
                        foreach (ObjectId sId in solidIds)
                        {
                            if (sId.IsNull || !sId.IsValid || sId.IsErased) continue;
                            if (trSource.GetObject(sId, OpenMode.ForWrite) is not CadEntity solidEnt) continue;

                            solidEnt.Layer = tempLayerName;
                            solidEnt.ColorIndex = 256;

                            double deltaZ = ComputeVerticalDisplacement(
                                solidEnt,
                                hasSurfMaxZ,
                                surfMaxZ,
                                thickness,
                                cumulativeDepth,
                                stackMode);

                            if (Math.Abs(deltaZ) > 1e-6)
                            {
                                solidEnt.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, deltaZ)));
                            }

                            tempSolidIds.Add(sId);
                            solidTargetLayerMap[sId] = (targetLayerName, aciColor);
                            layerSolidCount++;
                        }
                    }

                    ed.WriteMessage($"\n  • Lớp {i + 1}: Layer [{targetLayerName}] | Dày: {thickness:0.###}m | Đã trích xuất: {layerSolidCount} Solid");
                    summaryReport.AppendLine($"  • Lớp {i + 1}: {targetLayerName} (Dày {thickness:0.###}m) -> {layerSolidCount} Solid");
                    cumulativeDepth += thickness;
                }

                if (cumulativeDepth > 1e-5)
                {
                    ed.WriteMessage($"\n  => Tổng chiều dày kết cấu: {cumulativeDepth:F3} m ({cumulativeDepth * 100.0:F1} cm)");
                    summaryReport.AppendLine($"  => Tổng chiều dày: {cumulativeDepth:F3} m ({cumulativeDepth * 100.0:F1} cm)");
                }
            }

            trSource.Commit();
        }

        private static bool TryGetSurfaceMaxZ(CivSurface tinSurf, out double maxZ)
        {
            maxZ = 0.0;
            try
            {
                maxZ = tinSurf.GetGeneralProperties().MaximumElevation;
                return true;
            }
            catch
            {
                try
                {
                    maxZ = tinSurf.GeometricExtents.MaxPoint.Z;
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        private static (int SolidsCount, int SurfacesCount) WriteEntitiesToTargetDwg(
            Database sourceDb,
            PavementSolidOutputDestination destination,
            string outputPath,
            List<(string LayerName, ushort AciColor)> resolvedLayers,
            bool updateExistingLayerColor,
            string tempLayerName,
            ObjectIdCollection tempSolidIds,
            Dictionary<ObjectId, (string LayerName, ushort AciColor)> solidTargetLayerMap,
            List<PendingSurfaceExportJob> surfaceJobs)
        {
            using Database targetDb = destination == PavementSolidOutputDestination.ExistingDrawing
                ? OpenExistingTargetDatabase(outputPath)
                : CreateNewTargetDatabase();

            ObjectId targetModelSpaceId;
            using (Transaction trPrepare = targetDb.TransactionManager.StartTransaction())
            {
                var targetLayerTable = (LayerTable)trPrepare.GetObject(targetDb.LayerTableId, OpenMode.ForWrite);
                foreach (var (layerName, aciColor) in resolvedLayers)
                {
                    string mutableName = layerName;
                    EnsureLayerExistsAndReady(targetDb, trPrepare, targetLayerTable, ref mutableName, aciColor, updateExistingLayerColor);
                }

                var bt = (BlockTable)trPrepare.GetObject(targetDb.BlockTableId, OpenMode.ForRead);
                targetModelSpaceId = bt[BlockTableRecord.ModelSpace];
                trPrepare.Commit();
            }

            IdMapping? idMap = null;
            if (tempSolidIds.Count > 0)
            {
                idMap = new IdMapping();
                sourceDb.WblockCloneObjects(tempSolidIds, targetModelSpaceId, idMap, DuplicateRecordCloning.Ignore, false);
            }

            int solidsCount = 0;
            int surfacesCount = 0;

            using (Transaction trTarget = targetDb.TransactionManager.StartTransaction())
            {
                var targetLayerTable = (LayerTable)trTarget.GetObject(targetDb.LayerTableId, OpenMode.ForWrite);

                if (idMap != null)
                {
                    foreach (ObjectId srcId in tempSolidIds)
                    {
                        if (!idMap.Contains(srcId)) continue;
                        IdPair pair = idMap[srcId];
                        if (!pair.IsCloned || pair.Value.IsNull) continue;
                        if (trTarget.GetObject(pair.Value, OpenMode.ForWrite) is not CadEntity clonedEnt) continue;

                        if (solidTargetLayerMap.TryGetValue(srcId, out var targetInfo))
                        {
                            string finalLayer = targetInfo.LayerName;
                            EnsureLayerExistsAndReady(targetDb, trTarget, targetLayerTable, ref finalLayer, targetInfo.AciColor, updateExistingLayerColor);
                            clonedEnt.Layer = finalLayer;
                        }
                        clonedEnt.ColorIndex = 256;
                        solidsCount++;
                    }
                }

                if (surfaceJobs.Count > 0 &&
                    trTarget.GetObject(targetModelSpaceId, OpenMode.ForWrite) is BlockTableRecord targetModelSpace)
                {
                    foreach (var job in surfaceJobs)
                    {
                        if (job.Triangles.Count == 0) continue;

                        string finalLayer = job.LayerName;
                        EnsureLayerExistsAndReady(targetDb, trTarget, targetLayerTable, ref finalLayer, job.AciColor, updateExistingLayerColor);

                        List<ObjectId> createdSurfaceIds = ExtractSurfaceFromTriangles(
                            targetDb,
                            trTarget,
                            targetModelSpace,
                            job.Triangles,
                            finalLayer);
                        surfacesCount += createdSurfaceIds.Count;
                    }
                }

                trTarget.Commit();
            }

            if (!string.IsNullOrEmpty(tempLayerName))
            {
                EraseTempLayerInDatabase(targetDb, tempLayerName);
            }

            if (destination == PavementSolidOutputDestination.NewDrawing)
            {
                SetDatabaseUnitsToMeters(targetDb);
            }

            try { targetDb.UpdateExt(true); } catch { }
            targetDb.SaveAs(outputPath, DwgVersion.Current);
            return (solidsCount, surfacesCount);
        }

        private static Database CreateNewTargetDatabase()
        {
            var targetDb = new Database(true, true);
            SetDatabaseUnitsToMeters(targetDb);
            return targetDb;
        }

        private static Database OpenExistingTargetDatabase(string outputPath)
        {
            var targetDb = new Database(false, true);
            targetDb.ReadDwgFile(outputPath, FileShare.ReadWrite, false, string.Empty);
            targetDb.CloseInput(true);
            return targetDb;
        }

        private static void CleanupTempSolidsAndLayer(Database sourceDb, ObjectIdCollection tempSolidIds, string tempLayerName)
        {
            if (tempSolidIds.Count > 0)
            {
                try
                {
                    using Transaction trClean = sourceDb.TransactionManager.StartTransaction();
                    foreach (ObjectId sId in tempSolidIds)
                    {
                        if (sId.IsNull || !sId.IsValid || sId.IsErased) continue;
                        try
                        {
                            if (trClean.GetObject(sId, OpenMode.ForWrite) is CadEntity ent && !ent.IsErased)
                            {
                                ent.Erase(true);
                            }
                        }
                        catch { }
                    }
                    trClean.Commit();
                }
                catch { }
            }

            if (!string.IsNullOrEmpty(tempLayerName))
            {
                EraseTempLayerInDatabase(sourceDb, tempLayerName);
            }
        }

        private static void EraseTempLayerInDatabase(Database db, string tempLayerName)
        {
            try
            {
                using Transaction trLayer = db.TransactionManager.StartTransaction();
                if (trLayer.GetObject(db.LayerTableId, OpenMode.ForRead) is LayerTable lt && lt.Has(tempLayerName))
                {
                    ObjectId layerId = lt[tempLayerName];
                    if (layerId != db.Clayer &&
                        trLayer.GetObject(layerId, OpenMode.ForWrite) is LayerTableRecord ltr &&
                        !ltr.IsErased)
                    {
                        var purgeIds = new ObjectIdCollection { layerId };
                        db.Purge(purgeIds);
                        if (purgeIds.Count > 0)
                        {
                            ltr.Erase(true);
                        }
                    }
                }
                trLayer.Commit();
            }
            catch { }
        }

        private static bool IsFileOpenInAutoCad(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return false;
            try
            {
                string fullTarget = Path.GetFullPath(filePath);
                foreach (Document openDoc in Application.DocumentManager)
                {
                    string openPath = openDoc?.Database?.Filename ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(openPath) &&
                        string.Equals(Path.GetFullPath(openPath), fullTarget, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static void SetDatabaseUnitsToMeters(Database targetDb)
        {
            if (targetDb == null) return;

            try
            {
                targetDb.Insunits = UnitsValue.Meters;
                targetDb.Measurement = MeasurementValue.Metric;
                targetDb.Lunits = 2;
            }
            catch { }

            try
            {
                using Transaction trUnit = targetDb.TransactionManager.StartTransaction();
                ObjectId setupId = Autodesk.Aec.ApplicationServices.DrawingSetupVariables.GetInstance(targetDb, true);
                if (!setupId.IsNull && setupId.IsValid &&
                    trUnit.GetObject(setupId, OpenMode.ForWrite) is Autodesk.Aec.ApplicationServices.DrawingSetupVariables setupVars)
                {
                    setupVars.LinearUnit = Autodesk.Aec.BuiltInUnit.Meter;
                    setupVars.AreaDisplayUnit = Autodesk.Aec.BuiltInUnit.SquareMeters;
                    setupVars.VolumeDisplayUnit = Autodesk.Aec.BuiltInUnit.CubicMeter;
                    setupVars.CurrentDimUnit = Autodesk.Aec.BuiltInUnit.Meter;
                }
                trUnit.Commit();
            }
            catch { }

            try
            {
                var civilDoc = CivilDocument.GetCivilDocument(targetDb);
                if (civilDoc != null)
                {
                    civilDoc.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits = Autodesk.Civil.Settings.DrawingUnitType.Meters;
                }
            }
            catch { }
        }

        private static void OpenExportedOutputs(Editor ed, string filePath, bool openAfterExport, bool openFolderAfterExport)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;

            if (openFolderAfterExport)
            {
                try
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"")
                    {
                        UseShellExecute = true
                    });
                }
                catch (System.Exception exFolder)
                {
                    ed.WriteMessage($"\n⚠ Không thể mở thư mục: {exFolder.Message}");
                }
            }

            if (openAfterExport)
            {
                OpenExportedDrawingInAppContext(ed, filePath);
            }
        }

        private static void OpenExportedDrawingInAppContext(Editor sourceEd, string filePath)
        {
            try
            {
                string fullPath = Path.GetFullPath(filePath);
                sourceEd.WriteMessage($"\n📖 Đang tự động mở file '{Path.GetFileName(fullPath)}' trong AutoCAD để kiểm tra...");

                Application.DocumentManager.ExecuteInApplicationContext(state =>
                {
                    if (state is not string pathToOpen || !File.Exists(pathToOpen)) return;

                    try
                    {
                        Document openedDoc = Application.DocumentManager.Open(pathToOpen, false);
                        if (openedDoc != null)
                        {
                            Application.DocumentManager.MdiActiveDocument = openedDoc;
                            openedDoc.SendStringToExecute("._ZOOM _Extents\n", true, false, false);
                        }
                    }
                    catch (System.Exception exOpen)
                    {
                        Application.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
                            $"\n⚠ Không thể mở file vừa xuất: {exOpen.Message}");
                    }
                }, fullPath);
            }
            catch (System.Exception ex)
            {
                sourceEd.WriteMessage($"\n⚠ Không thể lên lịch mở file vừa xuất: {ex.Message}");
            }
        }
    }
}
