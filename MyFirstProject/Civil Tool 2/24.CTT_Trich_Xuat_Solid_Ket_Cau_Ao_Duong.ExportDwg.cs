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
            public double ZOffset { get; init; }
            public List<CompiledChunkTemplate> Chunks { get; init; } = new List<CompiledChunkTemplate>();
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
            if (outputOptions.UseFastChunkedEngine)
            {
                return ExportViaFastChunkedEngine(
                    sourceDb,
                    ed,
                    surfaceIds,
                    activeLayers,
                    resolvedLayers,
                    stackMode,
                    updateExistingLayerColor,
                    outputOptions,
                    outputPath,
                    progressCallback);
            }

            return ExportViaLegacyCreateSolidsAtDepth(
                sourceDb,
                ed,
                surfaceIds,
                activeLayers,
                resolvedLayers,
                stackMode,
                updateExistingLayerColor,
                outputOptions,
                outputPath,
                progressCallback);
        }

        private static PavementSolidExtractionResult ExportViaFastChunkedEngine(
            Database sourceDb,
            Editor ed,
            List<ObjectId> surfaceIds,
            List<PavementLayerItem> activeLayers,
            List<(string LayerName, ushort AciColor)> resolvedLayers,
            PavementSolidStackMode stackMode,
            bool updateExistingLayerColor,
            PavementSolidOutputOptions outputOptions,
            string outputPath,
            Action<int, string>? progressCallback)
        {
            Stopwatch totalSw = Stopwatch.StartNew();
            var summaryReport = new StringBuilder();

            try
            {
                ed.WriteMessage("\n======================================================================");
                ed.WriteMessage("\n  TRÍCH XUẤT 3D SOLID / SURFACE RA FILE CAD (FAST CHUNKED ENGINE)");
                ed.WriteMessage($"\n  File đích: {outputPath}");
                ed.WriteMessage("\n======================================================================");

                List<TinMeshData> snapshots = ReadSurfaceMeshesFromSourceDb(sourceDb, ed, surfaceIds, out int validSurfaceCount);
                if (snapshots.Count == 0 || snapshots.All(s => s.Triangles.Count == 0))
                {
                    return new PavementSolidExtractionResult
                    {
                        Success = false,
                        Destination = outputOptions.Destination,
                        OutputFilePath = outputPath,
                        Message = "Không có tam giác TIN hợp lệ nào từ mặt phẳng đã chọn. Không tạo file DWG rỗng."
                    };
                }

                string? targetDir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
                {
                    Directory.CreateDirectory(targetDir);
                }

                var (exportedSolidsCount, exportedSurfacesCount) = WriteFastMeshesToTargetDwg(
                    ed,
                    outputOptions.Destination,
                    outputPath,
                    snapshots,
                    activeLayers,
                    resolvedLayers,
                    stackMode,
                    updateExistingLayerColor,
                    summaryReport,
                    progressCallback);

                if (exportedSolidsCount + exportedSurfacesCount == 0)
                {
                    return new PavementSolidExtractionResult
                    {
                        Success = false,
                        Destination = outputOptions.Destination,
                        OutputFilePath = outputPath,
                        Message = "Không xuất được đối tượng nào vào file DWG đích."
                    };
                }

                totalSw.Stop();
                return BuildExportSuccessResult(
                    ed,
                    outputOptions.Destination,
                    outputPath,
                    exportedSolidsCount,
                    exportedSurfacesCount,
                    validSurfaceCount,
                    totalSw.Elapsed.TotalSeconds,
                    summaryReport);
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
        }

        private static List<TinMeshData> ReadSurfaceMeshesFromSourceDb(
            Database sourceDb,
            Editor ed,
            List<ObjectId> surfaceIds,
            out int validSurfaceCount)
        {
            var snapshots = new List<TinMeshData>(surfaceIds.Count);
            validSurfaceCount = 0;

            Stopwatch readSw = Stopwatch.StartNew();
            using (Transaction trSource = sourceDb.TransactionManager.StartTransaction())
            {
                foreach (ObjectId surfId in surfaceIds)
                {
                    if (surfId.IsNull || !surfId.IsValid || surfId.IsErased) continue;
                    if (trSource.GetObject(surfId, OpenMode.ForRead) is not CivSurface tinSurf) continue;

                    validSurfaceCount++;
                    TinMeshData mesh = ExtractTinSurfaceMeshData(tinSurf);
                    snapshots.Add(mesh);
                }
                trSource.Commit();
            }
            readSw.Stop();

            ed.WriteMessage($"\n📖 Đã đọc lưới TIN của {validSurfaceCount} mặt phẳng ở chế độ Read-Only ({readSw.Elapsed.TotalSeconds:F2}s).");
            return snapshots;
        }

        private static (int SolidsCount, int SurfacesCount) WriteFastMeshesToTargetDwg(
            Editor ed,
            PavementSolidOutputDestination destination,
            string outputPath,
            List<TinMeshData> snapshots,
            List<PavementLayerItem> activeLayers,
            List<(string LayerName, ushort AciColor)> resolvedLayers,
            PavementSolidStackMode stackMode,
            bool updateExistingLayerColor,
            StringBuilder summaryReport,
            Action<int, string>? progressCallback)
        {
            using Database targetDb = destination == PavementSolidOutputDestination.ExistingDrawing
                ? OpenExistingTargetDatabase(outputPath)
                : CreateNewTargetDatabase();

            bool hasAnySolidLayer = activeLayers.Any(x => Math.Abs(x.Thickness) > 1e-5);
            bool hasAnySurfaceLayer = activeLayers.Any(x => Math.Abs(x.Thickness) <= 1e-5);

            int solidsCount = 0;
            int surfacesCount = 0;
            int currentStep = 0;

            using (Transaction trTarget = targetDb.TransactionManager.StartTransaction())
            {
                var targetLayerTable = (LayerTable)trTarget.GetObject(targetDb.LayerTableId, OpenMode.ForWrite);
                var resolvedLayerIds = new Dictionary<int, ObjectId>(resolvedLayers.Count);

                for (int i = 0; i < resolvedLayers.Count; i++)
                {
                    string mutableName = resolvedLayers[i].LayerName;
                    ObjectId layerId = EnsureLayerExistsAndReady(
                        targetDb,
                        trTarget,
                        targetLayerTable,
                        ref mutableName,
                        resolvedLayers[i].AciColor,
                        updateExistingLayerColor);
                    resolvedLayers[i] = (mutableName, resolvedLayers[i].AciColor);
                    resolvedLayerIds[i] = layerId;
                }

                var bt = (BlockTable)trTarget.GetObject(targetDb.BlockTableId, OpenMode.ForRead);
                var targetModelSpace = (BlockTableRecord)trTarget.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                foreach (TinMeshData meshData in snapshots)
                {
                    ed.WriteMessage($"\n\n▶ Mặt phẳng nguồn: {meshData.SurfaceName} ({meshData.Triangles.Count:N0} tam giác)");
                    summaryReport.AppendLine($"▶ Mặt phẳng nguồn: {meshData.SurfaceName}");

                    if (meshData.Triangles.Count == 0) continue;

                    Stopwatch chunkSw = Stopwatch.StartNew();
                    List<CompiledChunkTemplate>? solidChunks = hasAnySolidLayer
                        ? BuildCompiledChunks(meshData, MaxTrianglesPerSolidChunk, splitPinchVertices: true)
                        : null;
                    List<CompiledChunkTemplate>? surfaceChunks = hasAnySurfaceLayer
                        ? BuildCompiledChunks(meshData, MaxTrianglesPerSurfaceChunk, splitPinchVertices: false)
                        : null;
                    chunkSw.Stop();

                    ed.WriteMessage($"\n  • Chia không gian thành {(solidChunks?.Count ?? surfaceChunks?.Count ?? 0)} mảnh sạch ({chunkSw.Elapsed.TotalSeconds:F2}s)");

                    var sameThicknessCache = new Dictionary<long, (double BaseZTop, List<ObjectId> SolidIds)>();
                    double cumulativeDepth = 0.0;

                    for (int i = 0; i < activeLayers.Count; i++)
                    {
                        var layerItem = activeLayers[i];
                        double thickness = Math.Abs(layerItem.Thickness);
                        string targetLayerName = resolvedLayers[i].LayerName;
                        ObjectId targetLayerId = resolvedLayerIds[i];

                        currentStep++;
                        Stopwatch layerSw = Stopwatch.StartNew();

                        if (thickness <= 1e-5)
                        {
                            progressCallback?.Invoke(
                                currentStep,
                                $"Đang tạo Lớp {i + 1}/{activeLayers.Count}: {targetLayerName} (Surface)...");

                            double zOffset = stackMode switch
                            {
                                PavementSolidStackMode.StackDownFromTopSurface => -cumulativeDepth,
                                PavementSolidStackMode.StackUpFromBottomSurface => cumulativeDepth,
                                _ => 0.0
                            };

                            List<ObjectId> createdSurfIds = surfaceChunks != null
                                ? CreateSurfacesFromChunkTemplates(targetDb, trTarget, targetModelSpace, surfaceChunks, targetLayerId, zOffset)
                                : new List<ObjectId>();

                            surfacesCount += createdSurfIds.Count;
                            layerSw.Stop();

                            ed.WriteMessage($"\n  • Lớp {i + 1}: Layer [{targetLayerName}] | Không độ dày (Surface) -> {createdSurfIds.Count} Surface ({layerSw.Elapsed.TotalSeconds:F2}s)");
                            summaryReport.AppendLine($"  • Lớp {i + 1}: {targetLayerName} (Không độ dày, Z: {zOffset:+0.000;-0.000;0.000}m) -> {createdSurfIds.Count} Surface");
                            continue;
                        }

                        progressCallback?.Invoke(
                            currentStep,
                            $"Đang tạo Lớp {i + 1}/{activeLayers.Count}: {targetLayerName} (dày {thickness:0.###}m)...");

                        var (zTop, zBot) = ComputeLayerZBounds(stackMode, cumulativeDepth, thickness);
                        long thkKey = (long)Math.Round(thickness * 100000.0);

                        List<ObjectId> layerSolidIds;
                        bool clonedFromCache = false;
                        if (sameThicknessCache.TryGetValue(thkKey, out var cached) && cached.SolidIds.Count > 0)
                        {
                            double deltaZ = zTop - cached.BaseZTop;
                            layerSolidIds = CloneSolidLayerWithZOffset(trTarget, targetModelSpace, cached.SolidIds, targetLayerId, deltaZ);
                            clonedFromCache = true;
                        }
                        else
                        {
                            layerSolidIds = solidChunks != null
                                ? CreateSolidsFromChunkTemplates(targetDb, trTarget, targetModelSpace, solidChunks, targetLayerId, zTop, zBot)
                                : new List<ObjectId>();

                            if (layerSolidIds.Count > 0)
                            {
                                sameThicknessCache[thkKey] = (zTop, layerSolidIds);
                            }
                        }

                        solidsCount += layerSolidIds.Count;
                        layerSw.Stop();

                        string cloneNote = clonedFromCache ? " [Nhân bản nhanh]" : string.Empty;
                        ed.WriteMessage($"\n  • Lớp {i + 1}: Layer [{targetLayerName}] | Dày: {thickness:0.###}m | Đã tạo: {layerSolidIds.Count} Solid{cloneNote} ({layerSw.Elapsed.TotalSeconds:F2}s)");
                        summaryReport.AppendLine($"  • Lớp {i + 1}: {targetLayerName} (Dày {thickness:0.###}m) -> {layerSolidIds.Count} Solid");
                        cumulativeDepth += thickness;
                    }

                    if (cumulativeDepth > 1e-5)
                    {
                        ed.WriteMessage($"\n  => Tổng chiều dày kết cấu: {cumulativeDepth:F3} m ({cumulativeDepth * 100.0:F1} cm)");
                        summaryReport.AppendLine($"  => Tổng chiều dày: {cumulativeDepth:F3} m ({cumulativeDepth * 100.0:F1} cm)");
                    }
                }

                trTarget.Commit();
            }

            try { targetDb.UpdateExt(false); } catch { }

            Stopwatch saveSw = Stopwatch.StartNew();
            SaveDatabaseFast(targetDb, outputPath);
            saveSw.Stop();
            ed.WriteMessage($"\n💾 Đã lưu file DWG ({saveSw.Elapsed.TotalSeconds:F2}s).");

            return (solidsCount, surfacesCount);
        }

        private static PavementSolidExtractionResult ExportViaLegacyCreateSolidsAtDepth(
            Database sourceDb,
            Editor ed,
            List<ObjectId> surfaceIds,
            List<PavementLayerItem> activeLayers,
            List<(string LayerName, ushort AciColor)> resolvedLayers,
            PavementSolidStackMode stackMode,
            bool updateExistingLayerColor,
            PavementSolidOutputOptions outputOptions,
            string outputPath,
            Action<int, string>? progressCallback)
        {
            Stopwatch totalSw = Stopwatch.StartNew();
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
                ed.WriteMessage("\n  TRÍCH XUẤT 3D SOLID / SURFACE RA FILE CAD (CIVIL 3D CREATE SOLIDS)");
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

                if (tempSolidIds.Count == 0 && surfaceJobs.Count == 0)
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

                if (exportedSolidsCount + exportedSurfacesCount == 0)
                {
                    return new PavementSolidExtractionResult
                    {
                        Success = false,
                        Destination = outputOptions.Destination,
                        OutputFilePath = outputPath,
                        Message = "Không xuất được đối tượng nào vào file DWG đích."
                    };
                }

                totalSw.Stop();
                return BuildExportSuccessResult(
                    ed,
                    outputOptions.Destination,
                    outputPath,
                    exportedSolidsCount,
                    exportedSurfacesCount,
                    validSurfaceCount,
                    totalSw.Elapsed.TotalSeconds,
                    summaryReport);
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

        private static PavementSolidExtractionResult BuildExportSuccessResult(
            Editor ed,
            PavementSolidOutputDestination destination,
            string outputPath,
            int exportedSolidsCount,
            int exportedSurfacesCount,
            int validSurfaceCount,
            double elapsedSeconds,
            StringBuilder summaryReport)
        {
            long fileSizeBytes = 0;
            try
            {
                if (File.Exists(outputPath)) fileSizeBytes = new FileInfo(outputPath).Length;
            }
            catch { }

            ed.WriteMessage($"\n\n🎉 HOÀN TẤT trong {elapsedSeconds:F2}s! Đã xuất {exportedSolidsCount} 3D Solid và {exportedSurfacesCount} Surface (từ {validSurfaceCount} mặt phẳng) ra file:");
            ed.WriteMessage($"\n   {outputPath} ({fileSizeBytes / 1024.0:F1} KB)");
            ed.WriteMessage("\n======================================================================\n");

            string heading = exportedSurfacesCount > 0 && exportedSolidsCount > 0
                ? $"Đã xuất thành công {exportedSolidsCount} 3D Solid và {exportedSurfacesCount} Surface ra file CAD ({elapsedSeconds:F2}s)!"
                : (exportedSurfacesCount > 0
                    ? $"Đã xuất thành công {exportedSurfacesCount} đối tượng Surface ra file CAD ({elapsedSeconds:F2}s)!"
                    : $"Đã xuất thành công {exportedSolidsCount} đối tượng 3D Solid ra file CAD ({elapsedSeconds:F2}s)!");

            return new PavementSolidExtractionResult
            {
                Success = true,
                TotalSolidsCreated = exportedSolidsCount,
                TotalSurfacesCreated = exportedSurfacesCount,
                Destination = destination,
                OutputFilePath = outputPath,
                Message = $"{heading}\n\n📁 File DWG: {outputPath} ({fileSizeBytes / 1024.0:F1} KB)\n\n{summaryReport}"
            };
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

            BlockTable btSource = (BlockTable)trSource.GetObject(sourceDb.BlockTableId, OpenMode.ForRead);
            BlockTableRecord sourceModelSpace = (BlockTableRecord)trSource.GetObject(btSource[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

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

                List<CompiledChunkTemplate>? cachedSurfaceChunks = null;
                var sameThicknessCache = new Dictionary<long, (double BaseZTop, List<ObjectId> SolidIds)>();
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

                        if (cachedSurfaceChunks == null)
                        {
                            TinMeshData surfMesh = ExtractTinSurfaceMeshData(tinSurf);
                            cachedSurfaceChunks = BuildCompiledChunks(surfMesh, MaxTrianglesPerSurfaceChunk, splitPinchVertices: false);
                        }

                        surfaceJobs.Add(new PendingSurfaceExportJob
                        {
                            LayerName = targetLayerName,
                            AciColor = aciColor,
                            ZOffset = zOffset,
                            Chunks = cachedSurfaceChunks
                        });

                        ed.WriteMessage($"\n  • Lớp {i + 1}: Layer [{targetLayerName}] | Không độ dày (Surface) | {cachedSurfaceChunks.Count} mảnh");
                        summaryReport.AppendLine($"  • Lớp {i + 1}: {targetLayerName} (Không độ dày, Z: {zOffset:+0.000;-0.000;0.000}m) -> {cachedSurfaceChunks.Count} mảnh Surface");
                        continue;
                    }

                    progressCallback?.Invoke(
                        currentStep,
                        $"Đang tạo Lớp {i + 1}/{activeLayers.Count}: {targetLayerName} (dày {thickness:0.###}m)...");

                    var (zTop, _) = ComputeLayerZBounds(stackMode, cumulativeDepth, thickness);
                    long thkKey = (long)Math.Round(thickness * 100000.0);

                    int layerSolidCount = 0;
                    if (sameThicknessCache.TryGetValue(thkKey, out var cached) && cached.SolidIds.Count > 0)
                    {
                        double deltaZ = zTop - cached.BaseZTop;
                        ObjectId tempLayerId = ((LayerTable)trSource.GetObject(sourceDb.LayerTableId, OpenMode.ForRead))[tempLayerName];
                        List<ObjectId> clonedIds = CloneSolidLayerWithZOffset(trSource, sourceModelSpace, cached.SolidIds, tempLayerId, deltaZ);
                        foreach (ObjectId cId in clonedIds)
                        {
                            tempSolidIds.Add(cId);
                            solidTargetLayerMap[cId] = (targetLayerName, aciColor);
                            layerSolidCount++;
                        }
                    }
                    else
                    {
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

                        var createdLayerSolids = new List<ObjectId>();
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
                                createdLayerSolids.Add(sId);
                                solidTargetLayerMap[sId] = (targetLayerName, aciColor);
                                layerSolidCount++;
                            }
                        }

                        if (createdLayerSolids.Count > 0)
                        {
                            sameThicknessCache[thkKey] = (zTop, createdLayerSolids);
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
            var targetLayerIds = new Dictionary<string, ObjectId>(StringComparer.OrdinalIgnoreCase);
            using (Transaction trPrepare = targetDb.TransactionManager.StartTransaction())
            {
                var targetLayerTable = (LayerTable)trPrepare.GetObject(targetDb.LayerTableId, OpenMode.ForWrite);
                foreach (var (layerName, aciColor) in resolvedLayers)
                {
                    string mutableName = layerName;
                    ObjectId layerId = EnsureLayerExistsAndReady(targetDb, trPrepare, targetLayerTable, ref mutableName, aciColor, updateExistingLayerColor);
                    targetLayerIds[mutableName] = layerId;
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
                            if (!targetLayerIds.TryGetValue(targetInfo.LayerName, out ObjectId layerId))
                            {
                                string finalLayer = targetInfo.LayerName;
                                layerId = EnsureLayerExistsAndReady(targetDb, trTarget, targetLayerTable, ref finalLayer, targetInfo.AciColor, updateExistingLayerColor);
                                targetLayerIds[finalLayer] = layerId;
                            }
                            clonedEnt.LayerId = layerId;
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
                        if (job.Chunks.Count == 0) continue;

                        if (!targetLayerIds.TryGetValue(job.LayerName, out ObjectId layerId))
                        {
                            string finalLayer = job.LayerName;
                            layerId = EnsureLayerExistsAndReady(targetDb, trTarget, targetLayerTable, ref finalLayer, job.AciColor, updateExistingLayerColor);
                            targetLayerIds[finalLayer] = layerId;
                        }

                        List<ObjectId> createdSurfaceIds = CreateSurfacesFromChunkTemplates(
                            targetDb,
                            trTarget,
                            targetModelSpace,
                            job.Chunks,
                            layerId,
                            job.ZOffset);
                        surfacesCount += createdSurfaceIds.Count;
                    }
                }

                trTarget.Commit();
            }

            if (!string.IsNullOrEmpty(tempLayerName))
            {
                EraseTempLayerInDatabase(targetDb, tempLayerName);
            }

            try { targetDb.UpdateExt(false); } catch { }
            SaveDatabaseFast(targetDb, outputPath);
            return (solidsCount, surfacesCount);
        }

        private static void SaveDatabaseFast(Database db, string outputPath)
        {
            if (IsNetworkPath(outputPath))
            {
                string tempLocalPath = Path.Combine(Path.GetTempPath(), $"kcad_{Guid.NewGuid():N}.dwg");
                try
                {
                    db.SaveAs(tempLocalPath, DwgVersion.Current);
                    File.Copy(tempLocalPath, outputPath, overwrite: true);
                    return;
                }
                finally
                {
                    try
                    {
                        if (File.Exists(tempLocalPath)) File.Delete(tempLocalPath);
                    }
                    catch { }
                }
            }

            db.SaveAs(outputPath, DwgVersion.Current);
        }

        private static bool IsNetworkPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (path.StartsWith(@"\\", StringComparison.Ordinal)) return true;

            try
            {
                string? root = Path.GetPathRoot(path);
                if (!string.IsNullOrEmpty(root))
                {
                    var drive = new DriveInfo(root);
                    return drive.DriveType == DriveType.Network;
                }
            }
            catch { }

            return false;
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
