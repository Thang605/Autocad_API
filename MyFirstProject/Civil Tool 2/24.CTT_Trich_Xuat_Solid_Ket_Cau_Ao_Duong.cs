using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.DatabaseServices;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using AcadSurface = Autodesk.AutoCAD.DatabaseServices.Surface;
using CadColor = Autodesk.AutoCAD.Colors.Color;
using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using CivSurface = Autodesk.Civil.DatabaseServices.TinSurface;

[assembly: CommandClass(typeof(MyFirstProject.Civil_Tool_2.CTT_Trich_Xuat_Solid_Ket_Cau_Ao_Duong_Command))]

namespace MyFirstProject.Civil_Tool_2
{
    public enum PavementSolidOutputDestination
    {
        NewDrawing = 0,
        ExistingDrawing = 1,
        CurrentDrawing = 2
    }

    public class PavementSolidOutputOptions
    {
        public PavementSolidOutputDestination Destination { get; set; } = PavementSolidOutputDestination.NewDrawing;
        public string OutputFilePath { get; set; } = string.Empty;
        public bool OverwriteExisting { get; set; } = true;
        public bool OpenAfterExport { get; set; } = true;
        public bool OpenFolderAfterExport { get; set; } = false;
        public bool UseFastChunkedEngine { get; set; } = true;
    }

    public class PavementSolidExtractionResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int TotalSolidsCreated { get; set; }
        public List<ObjectId> CreatedSolidIds { get; set; } = new List<ObjectId>();
        public int TotalSurfacesCreated { get; set; }
        public List<ObjectId> CreatedSurfaceIds { get; set; } = new List<ObjectId>();
        public int TotalEntitiesCreated => TotalSolidsCreated + TotalSurfacesCreated;
        public PavementSolidOutputDestination Destination { get; set; } = PavementSolidOutputDestination.CurrentDrawing;
        public string OutputFilePath { get; set; } = string.Empty;
    }

    public partial class CTT_Trich_Xuat_Solid_Ket_Cau_Ao_Duong_Command
    {
        [CommandMethod("CTT_Xuat_Solid_KCAD_Tu_Mat_Phang")]
        public static void XuatSolidKcadTuMatPhang()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            Editor ed = doc.Editor;
            Database db = doc.Database;

            string pendingFilePath = string.Empty;
            bool openFile = false;
            bool openFolder = false;

            try
            {
                using (var form = new TrichXuatSolidKetCauAoDuongForm(db, ed))
                {
                    Application.ShowModalDialog(form);
                    pendingFilePath = form.PendingExportedFilePath;
                    openFile = form.PendingOpenAfterExport;
                    openFolder = form.PendingOpenFolderAfterExport;
                }
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n[LỖI] Không thể mở giao diện trích xuất 3D Solid kết cấu áo đường: {ex.Message}");
                return;
            }

            if (!string.IsNullOrWhiteSpace(pendingFilePath))
            {
                OpenExportedOutputs(ed, pendingFilePath, openFile, openFolder);
            }
        }

        /// <summary>
        /// Thực hiện trích xuất các lớp 3D Solid / Surface cấu kiện vào bản vẽ hiện hành (tương thích ngược).
        /// </summary>
        public static PavementSolidExtractionResult ThucHienTrichXuatSolid(
            Database db,
            Editor ed,
            List<ObjectId> surfaceIds,
            List<PavementLayerItem> activeLayers,
            PavementSolidStackMode stackMode,
            bool keepTwoDecimals,
            bool updateExistingLayerColor,
            Action<int, string>? progressCallback = null)
        {
            return ThucHienTrichXuatSolid(
                db,
                ed,
                surfaceIds,
                activeLayers,
                stackMode,
                keepTwoDecimals,
                updateExistingLayerColor,
                null,
                progressCallback);
        }

        /// <summary>
        /// Thực hiện trích xuất các lớp 3D Solid / Surface cấu kiện từ danh sách TIN Surface
        /// (vào bản vẽ hiện hành hoặc xuất ra file CAD DWG ngoài).
        /// </summary>
        public static PavementSolidExtractionResult ThucHienTrichXuatSolid(
            Database db,
            Editor ed,
            List<ObjectId> surfaceIds,
            List<PavementLayerItem> activeLayers,
            PavementSolidStackMode stackMode,
            bool keepTwoDecimals,
            bool updateExistingLayerColor,
            PavementSolidOutputOptions? outputOptions,
            Action<int, string>? progressCallback = null)
        {
            if (surfaceIds == null || surfaceIds.Count == 0)
            {
                return new PavementSolidExtractionResult
                {
                    Success = false,
                    Message = "Danh sách mặt phẳng TIN Surface trống."
                };
            }

            if (activeLayers == null || activeLayers.Count == 0)
            {
                return new PavementSolidExtractionResult
                {
                    Success = false,
                    Message = "Danh sách lớp kết cấu áo đường trống."
                };
            }

            if (outputOptions != null && outputOptions.Destination != PavementSolidOutputDestination.CurrentDrawing)
            {
                return ThucHienTrichXuatRaFileDwg(
                    db,
                    ed,
                    surfaceIds,
                    activeLayers,
                    stackMode,
                    keepTwoDecimals,
                    updateExistingLayerColor,
                    outputOptions,
                    progressCallback);
            }

            List<ObjectId> allCreatedSolids = new List<ObjectId>();
            List<ObjectId> allCreatedSurfaces = new List<ObjectId>();
            StringBuilder summaryReport = new StringBuilder();
            bool useFastEngine = outputOptions?.UseFastChunkedEngine ?? true;
            Stopwatch totalSw = Stopwatch.StartNew();

            try
            {
                Dictionary<int, string> resolvedLayerNames = new Dictionary<int, string>();
                Dictionary<int, ObjectId> resolvedLayerIds = new Dictionary<int, ObjectId>();

                // 1. Tạo mới hoặc đổi tên (sang IN HOA TOÀN BỘ) các Layer trong 1 Transaction riêng và Commit trước
                //    để hàm native CreateSolidsAtDepth nhận diện đúng tên Layer IN HOA trong Database.
                using (Transaction trLayer = db.TransactionManager.StartTransaction())
                {
                    LayerTable? layerTable = trLayer.GetObject(db.LayerTableId, OpenMode.ForWrite) as LayerTable;
                    if (layerTable == null)
                    {
                        return new PavementSolidExtractionResult
                        {
                            Success = false,
                            Message = "Không thể mở bảng LayerTable của bản vẽ."
                        };
                    }

                    for (int i = 0; i < activeLayers.Count; i++)
                    {
                        var layerItem = activeLayers[i];
                        string layerName = TrichXuatSolidKetCauAoDuongForm.BuildLayerName(
                            layerItem.StructureName,
                            layerItem.MaterialName,
                            layerItem.Thickness,
                            keepTwoDecimals).ToUpperInvariant();

                        ObjectId layerId = EnsureLayerExistsAndReady(
                            db,
                            trLayer,
                            layerTable,
                            ref layerName,
                            layerItem.AciColor,
                            updateExistingLayerColor);

                        resolvedLayerNames[i] = layerName;
                        resolvedLayerIds[i] = layerId;
                    }

                    trLayer.Commit();
                }

                bool hasAnySolidLayer = activeLayers.Any(x => Math.Abs(x.Thickness) > 1e-5);
                bool hasAnySurfaceLayer = activeLayers.Any(x => Math.Abs(x.Thickness) <= 1e-5);

                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    LayerTable? layerTable = useFastEngine
                        ? null
                        : tr.GetObject(db.LayerTableId, OpenMode.ForWrite) as LayerTable;
                    BlockTable bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    BlockTableRecord? modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;

                    if (modelSpace == null)
                    {
                        return new PavementSolidExtractionResult
                        {
                            Success = false,
                            Message = "Không thể mở ModelSpace của bản vẽ hiện hành."
                        };
                    }

                    int currentStep = 0;
                    int validSurfaceCount = 0;

                    ed.WriteMessage("\n======================================================================");
                    ed.WriteMessage("\n  TRÍCH XUẤT 3D SOLID / SURFACE CẤU KIỆN (CTT_XUAT_SOLID_KCAD_TU_MAT_PHANG)");
                    ed.WriteMessage($"\n  Chế độ: {(useFastEngine ? "Fast Chunked Mesh Engine" : "Civil 3D CreateSolidsAtDepth")}");
                    ed.WriteMessage("\n======================================================================");

                    // 2. Duyệt qua từng mặt phẳng TIN Surface đã chọn
                    foreach (ObjectId surfId in surfaceIds)
                    {
                        if (surfId.IsNull || !surfId.IsValid || surfId.IsErased)
                            continue;

                        OpenMode surfOpenMode = useFastEngine ? OpenMode.ForRead : OpenMode.ForWrite;
                        CivSurface? tinSurf = tr.GetObject(surfId, surfOpenMode) as CivSurface;
                        if (tinSurf == null)
                            continue;

                        validSurfaceCount++;
                        ed.WriteMessage($"\n\n▶ Mặt phẳng nguồn: {tinSurf.Name}");
                        summaryReport.AppendLine($"▶ Mặt phẳng nguồn: {tinSurf.Name}");

                        double cumulativeDepth = 0.0;

                        if (useFastEngine)
                        {
                            Stopwatch prepSw = Stopwatch.StartNew();
                            TinMeshData meshData = ExtractTinSurfaceMeshData(tinSurf);
                            List<CompiledChunkTemplate>? solidChunks = hasAnySolidLayer
                                ? BuildCompiledChunks(meshData, MaxTrianglesPerSolidChunk, splitPinchVertices: true)
                                : null;
                            List<CompiledChunkTemplate>? surfaceChunks = hasAnySurfaceLayer
                                ? BuildCompiledChunks(meshData, MaxTrianglesPerSurfaceChunk, splitPinchVertices: false)
                                : null;
                            prepSw.Stop();

                            ed.WriteMessage($"\n  • Lưới TIN: {meshData.Triangles.Count:N0} tam giác -> {(solidChunks?.Count ?? surfaceChunks?.Count ?? 0)} mảnh ({prepSw.Elapsed.TotalSeconds:F2}s)");

                            var sameThicknessCache = new Dictionary<long, (double BaseZTop, List<ObjectId> SolidIds)>();

                            for (int i = 0; i < activeLayers.Count; i++)
                            {
                                var layerItem = activeLayers[i];
                                double thickness = Math.Abs(layerItem.Thickness);
                                string targetLayerName = resolvedLayerNames[i];
                                ObjectId targetLayerId = resolvedLayerIds[i];

                                currentStep++;
                                Stopwatch layerSw = Stopwatch.StartNew();

                                if (thickness <= 1e-5)
                                {
                                    progressCallback?.Invoke(
                                        currentStep,
                                        $"Đang trích xuất Lớp {i + 1}/{activeLayers.Count}: {targetLayerName} (bề mặt không độ dày)...");

                                    double zOffset = stackMode switch
                                    {
                                        PavementSolidStackMode.StackDownFromTopSurface => -cumulativeDepth,
                                        PavementSolidStackMode.StackUpFromBottomSurface => cumulativeDepth,
                                        _ => 0.0
                                    };

                                    List<ObjectId> createdSurfaceIds = surfaceChunks != null
                                        ? CreateSurfacesFromChunkTemplates(db, tr, modelSpace, surfaceChunks, targetLayerId, zOffset)
                                        : new List<ObjectId>();

                                    allCreatedSurfaces.AddRange(createdSurfaceIds);
                                    layerSw.Stop();

                                    ed.WriteMessage($"\n  • Lớp {i + 1}: Layer [{targetLayerName}] | Không độ dày (Surface) | Z: {zOffset:+0.000;-0.000;0.000}m | Đã tạo: {createdSurfaceIds.Count} Surface ({layerSw.Elapsed.TotalSeconds:F2}s)");
                                    summaryReport.AppendLine($"  • Lớp {i + 1}: {targetLayerName} (Không độ dày, Z: {zOffset:+0.000;-0.000;0.000}m) -> {createdSurfaceIds.Count} Surface");
                                    continue;
                                }

                                progressCallback?.Invoke(
                                    currentStep,
                                    $"Đang trích xuất Lớp {i + 1}/{activeLayers.Count}: {targetLayerName} (dày {thickness:0.###}m)...");

                                var (zTop, zBot) = ComputeLayerZBounds(stackMode, cumulativeDepth, thickness);
                                long thkKey = (long)Math.Round(thickness * 100000.0);

                                List<ObjectId> layerSolidIds;
                                bool clonedFromCache = false;
                                if (sameThicknessCache.TryGetValue(thkKey, out var cached) && cached.SolidIds.Count > 0)
                                {
                                    double deltaZ = zTop - cached.BaseZTop;
                                    layerSolidIds = CloneSolidLayerWithZOffset(tr, modelSpace, cached.SolidIds, targetLayerId, deltaZ);
                                    clonedFromCache = true;
                                }
                                else
                                {
                                    layerSolidIds = solidChunks != null
                                        ? CreateSolidsFromChunkTemplates(db, tr, modelSpace, solidChunks, targetLayerId, zTop, zBot)
                                        : new List<ObjectId>();

                                    if (layerSolidIds.Count > 0)
                                    {
                                        sameThicknessCache[thkKey] = (zTop, layerSolidIds);
                                    }
                                }

                                allCreatedSolids.AddRange(layerSolidIds);
                                layerSw.Stop();

                                string zRangeText = FormatLayerZRangeText(stackMode, cumulativeDepth, thickness);
                                string cloneNote = clonedFromCache ? " [Nhân bản nhanh]" : string.Empty;
                                ed.WriteMessage($"\n  • Lớp {i + 1}: Layer [{targetLayerName}] | Dày: {thickness:0.###}m | Cao độ: {zRangeText} | Đã tạo: {layerSolidIds.Count} Solid{cloneNote} ({layerSw.Elapsed.TotalSeconds:F2}s)");
                                summaryReport.AppendLine($"  • Lớp {i + 1}: {targetLayerName} (Dày {thickness:0.###}m, Z: {zRangeText}) -> {layerSolidIds.Count} Solid");

                                cumulativeDepth += thickness;
                            }
                        }
                        else
                        {
                            double surfMaxZ = 0.0;
                            bool hasSurfMaxZ = false;
                            try
                            {
                                surfMaxZ = tinSurf.GetGeneralProperties().MaximumElevation;
                                hasSurfMaxZ = true;
                            }
                            catch
                            {
                                try
                                {
                                    surfMaxZ = tinSurf.GeometricExtents.MaxPoint.Z;
                                    hasSurfMaxZ = true;
                                }
                                catch { }
                            }

                            TinMeshData? cachedMeshData = null;
                            List<CompiledChunkTemplate>? surfaceChunks = null;
                            var sameThicknessCache = new Dictionary<long, (double BaseZTop, List<ObjectId> SolidIds)>();

                            for (int i = 0; i < activeLayers.Count; i++)
                            {
                                var layerItem = activeLayers[i];
                                double thickness = Math.Abs(layerItem.Thickness);
                                string targetLayerName = resolvedLayerNames[i];
                                ObjectId targetLayerId = resolvedLayerIds[i];
                                ushort aciColor = (layerItem.AciColor >= 1 && layerItem.AciColor <= 255)
                                    ? layerItem.AciColor
                                    : (ushort)1;

                                currentStep++;
                                Stopwatch layerSw = Stopwatch.StartNew();

                                if (thickness <= 1e-5)
                                {
                                    progressCallback?.Invoke(
                                        currentStep,
                                        $"Đang trích xuất Lớp {i + 1}/{activeLayers.Count}: {targetLayerName} (bề mặt không độ dày)...");

                                    double zOffset = stackMode switch
                                    {
                                        PavementSolidStackMode.StackDownFromTopSurface => -cumulativeDepth,
                                        PavementSolidStackMode.StackUpFromBottomSurface => cumulativeDepth,
                                        _ => 0.0
                                    };

                                    cachedMeshData ??= ExtractTinSurfaceMeshData(tinSurf);
                                    surfaceChunks ??= BuildCompiledChunks(cachedMeshData, MaxTrianglesPerSurfaceChunk, splitPinchVertices: false);
                                    List<ObjectId> createdSurfaceIds = CreateSurfacesFromChunkTemplates(db, tr, modelSpace, surfaceChunks, targetLayerId, zOffset);

                                    allCreatedSurfaces.AddRange(createdSurfaceIds);
                                    layerSw.Stop();

                                    ed.WriteMessage($"\n  • Lớp {i + 1}: Layer [{targetLayerName}] | Không độ dày (Surface) | Z: {zOffset:+0.000;-0.000;0.000}m | Đã tạo: {createdSurfaceIds.Count} Surface ({layerSw.Elapsed.TotalSeconds:F2}s)");
                                    summaryReport.AppendLine($"  • Lớp {i + 1}: {targetLayerName} (Không độ dày, Z: {zOffset:+0.000;-0.000;0.000}m) -> {createdSurfaceIds.Count} Surface");
                                    continue;
                                }

                                progressCallback?.Invoke(
                                    currentStep,
                                    $"Đang trích xuất Lớp {i + 1}/{activeLayers.Count}: {targetLayerName} (dày {thickness:0.###}m)...");

                                var (zTop, _) = ComputeLayerZBounds(stackMode, cumulativeDepth, thickness);
                                long thkKey = (long)Math.Round(thickness * 100000.0);

                                int layerSolidCount = 0;
                                bool clonedFromCache = false;
                                if (sameThicknessCache.TryGetValue(thkKey, out var cached) && cached.SolidIds.Count > 0)
                                {
                                    double deltaZ = zTop - cached.BaseZTop;
                                    var clonedIds = CloneSolidLayerWithZOffset(tr, modelSpace, cached.SolidIds, targetLayerId, deltaZ);
                                    allCreatedSolids.AddRange(clonedIds);
                                    layerSolidCount = clonedIds.Count;
                                    clonedFromCache = true;
                                }
                                else
                                {
                                    double depthParam = (stackMode == PavementSolidStackMode.StackUpFromBottomSurface)
                                        ? thickness
                                        : -thickness;

                                    ObjectIdCollection? solidIds = null;
                                    try
                                    {
                                        solidIds = tinSurf.CreateSolidsAtDepth(depthParam, targetLayerName, aciColor);
                                    }
                                    catch (System.Exception exCreate)
                                    {
                                        ed.WriteMessage($"\n  ⚠️ Lỗi khi gọi CreateSolidsAtDepth cho lớp '{targetLayerName}': {exCreate.Message}");
                                        continue;
                                    }

                                    if (layerTable != null)
                                    {
                                        targetLayerId = EnsureLayerExistsAndReady(
                                            db,
                                            tr,
                                            layerTable,
                                            ref targetLayerName,
                                            aciColor,
                                            updateExistingLayerColor);
                                    }

                                    var createdLayerSolids = new List<ObjectId>();
                                    if (solidIds != null && solidIds.Count > 0)
                                    {
                                        foreach (ObjectId sId in solidIds)
                                        {
                                            if (sId.IsNull || !sId.IsValid || sId.IsErased) continue;

                                            if (tr.GetObject(sId, OpenMode.ForWrite) is CadEntity solidEnt)
                                            {
                                                solidEnt.LayerId = targetLayerId;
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

                                                allCreatedSolids.Add(sId);
                                                createdLayerSolids.Add(sId);
                                                layerSolidCount++;
                                            }
                                        }
                                    }

                                    if (createdLayerSolids.Count > 0)
                                    {
                                        sameThicknessCache[thkKey] = (zTop, createdLayerSolids);
                                    }
                                }

                                layerSw.Stop();
                                string zRangeText = FormatLayerZRangeText(stackMode, cumulativeDepth, thickness);
                                string cloneNote = clonedFromCache ? " [Nhân bản nhanh]" : string.Empty;
                                ed.WriteMessage($"\n  • Lớp {i + 1}: Layer [{targetLayerName}] | Dày: {thickness:0.###}m | Cao độ: {zRangeText} | Đã tạo: {layerSolidCount} Solid{cloneNote} ({layerSw.Elapsed.TotalSeconds:F2}s)");
                                summaryReport.AppendLine($"  • Lớp {i + 1}: {targetLayerName} (Dày {thickness:0.###}m, Z: {zRangeText}) -> {layerSolidCount} Solid");

                                cumulativeDepth += thickness;
                            }
                        }

                        if (cumulativeDepth > 1e-5)
                        {
                            ed.WriteMessage($"\n  => Tổng chiều dày kết cấu: {cumulativeDepth:F3} m ({cumulativeDepth * 100.0:F1} cm)");
                            summaryReport.AppendLine($"  => Tổng chiều dày: {cumulativeDepth:F3} m ({cumulativeDepth * 100.0:F1} cm)");
                        }
                    }

                    tr.Commit();
                    totalSw.Stop();

                    int totalCreated = allCreatedSolids.Count + allCreatedSurfaces.Count;
                    ed.WriteMessage($"\n\n🎉 HOÀN TẤT trong {totalSw.Elapsed.TotalSeconds:F2}s! Đã trích xuất {allCreatedSolids.Count} 3D Solid và {allCreatedSurfaces.Count} Surface trên {validSurfaceCount} mặt phẳng.");
                    ed.WriteMessage("\n======================================================================\n");

                    if (totalCreated == 0)
                    {
                        return new PavementSolidExtractionResult
                        {
                            Success = false,
                            Message = "Không tạo được đối tượng 3D Solid hoặc Surface nào từ mặt phẳng đã chọn. Hãy kiểm tra lại lưới tam giác của TIN Surface."
                        };
                    }

                    string resultHeading = allCreatedSurfaces.Count > 0 && allCreatedSolids.Count > 0
                        ? $"Đã trích xuất thành công {allCreatedSolids.Count} đối tượng 3D Solid và {allCreatedSurfaces.Count} đối tượng Surface cho {activeLayers.Count} lớp ({totalSw.Elapsed.TotalSeconds:F2}s)!"
                        : (allCreatedSurfaces.Count > 0
                            ? $"Đã trích xuất thành công {allCreatedSurfaces.Count} đối tượng Surface (không độ dày) cho {activeLayers.Count} lớp ({totalSw.Elapsed.TotalSeconds:F2}s)!"
                            : $"Đã trích xuất thành công {allCreatedSolids.Count} đối tượng 3D Solid cho {activeLayers.Count} lớp kết cấu áo đường ({totalSw.Elapsed.TotalSeconds:F2}s)!");

                    return new PavementSolidExtractionResult
                    {
                        Success = true,
                        TotalSolidsCreated = allCreatedSolids.Count,
                        CreatedSolidIds = allCreatedSolids,
                        TotalSurfacesCreated = allCreatedSurfaces.Count,
                        CreatedSurfaceIds = allCreatedSurfaces,
                        Message = $"{resultHeading}\n\n{summaryReport}"
                    };
                }
            }
            catch (System.Exception ex)
            {
                ed.WriteMessage($"\n❌ Lỗi trích xuất 3D Solid kết cấu áo đường: {ex.Message}");
                return new PavementSolidExtractionResult
                {
                    Success = false,
                    Message = $"Lỗi khi trích xuất 3D Solid:\n{ex.Message}"
                };
            }
        }

        private static string FormatLayerZRangeText(
            PavementSolidStackMode stackMode,
            double cumulativeDepth,
            double thickness)
        {
            if (stackMode == PavementSolidStackMode.StackDownFromTopSurface)
            {
                return $"{-cumulativeDepth:F3}m → {-(cumulativeDepth + thickness):F3}m";
            }
            if (stackMode == PavementSolidStackMode.StackUpFromBottomSurface)
            {
                return $"+{cumulativeDepth:F3}m → +{cumulativeDepth + thickness:F3}m";
            }
            return $"0.000m → -{thickness:F3}m";
        }

        /// <summary>
        /// Tính toán chính xác độ dịch chuyển theo trục Z cho từng lớp kết cấu áo đường
        /// dựa trên vị trí thực tế của Solid vừa tạo so với mặt phẳng gốc.
        /// </summary>
        private static double ComputeVerticalDisplacement(
            CadEntity solidEnt,
            bool hasSurfMaxZ,
            double surfMaxZ,
            double thickness,
            double cumulativeDepth,
            PavementSolidStackMode stackMode)
        {
            // Kiểm tra xem CreateSolidsAtDepth đã đùn lên trên ([S, S + d]) hay đùn xuống dưới ([S - d, S])
            bool extrudedUpward = (stackMode == PavementSolidStackMode.StackUpFromBottomSurface);

            if (hasSurfMaxZ)
            {
                try
                {
                    double solidMaxZ = solidEnt.GeometricExtents.MaxPoint.Z;
                    // Nếu đỉnh Solid cao hơn đỉnh Surface quá 0.5 * thickness -> Solid đã được đùn lên trên [S, S + d]
                    if (solidMaxZ > surfMaxZ + thickness * 0.5)
                    {
                        extrudedUpward = true;
                    }
                    else
                    {
                        extrudedUpward = false;
                    }
                }
                catch { }
            }

            switch (stackMode)
            {
                case PavementSolidStackMode.StackDownFromTopSurface:
                    // Mong muốn lớp i nằm ở [S - cumulativeDepth - thickness, S - cumulativeDepth]
                    return extrudedUpward
                        ? -(cumulativeDepth + thickness)
                        : -cumulativeDepth;

                case PavementSolidStackMode.StackUpFromBottomSurface:
                    // Mong muốn lớp i nằm ở [S + cumulativeDepth, S + cumulativeDepth + thickness]
                    return extrudedUpward
                        ? cumulativeDepth
                        : (cumulativeDepth + thickness);

                case PavementSolidStackMode.DirectFromSurfaceNoOffset:
                default:
                    // Mong muốn lớp nằm ở [S - thickness, S] ngay dưới mặt phẳng gốc
                    return extrudedUpward ? -thickness : 0.0;
            }
        }

        /// <summary>
        /// Đảm bảo Layer tồn tại, không bị khóa/đóng băng và được gán màu ACI theo cấu hình
        /// </summary>
        private static ObjectId EnsureLayerExistsAndReady(
            Database db,
            Transaction tr,
            LayerTable layerTable,
            ref string layerName,
            ushort aciColor,
            bool updateExistingColor)
        {
            layerName = (layerName ?? string.Empty).Trim().ToUpperInvariant();
            try
            {
                SymbolUtilityServices.ValidateSymbolName(layerName, false);
            }
            catch
            {
                layerName = TrichXuatSolidKetCauAoDuongForm.SanitizeLayerPart(layerName).ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(layerName))
                {
                    layerName = "KCAD_0.06";
                }
            }

            short safeAci = (aciColor >= 1 && aciColor <= 255) ? (short)aciColor : (short)1;

            if (layerTable.Has(layerName))
            {
                ObjectId layerId = layerTable[layerName];
                if (tr.GetObject(layerId, OpenMode.ForWrite) is LayerTableRecord ltr)
                {
                    if (ltr.IsLocked) ltr.IsLocked = false;
                    if (ltr.IsFrozen)
                    {
                        try { ltr.IsFrozen = false; } catch { }
                    }
                    if (ltr.IsOff) ltr.IsOff = false;

                    // Quan trọng: LayerTable.Has() trong AutoCAD không phân biệt hoa thường.
                    // Nếu Layer đã tồn tại từ trước với tên chữ thường, đổi qua tên tạm rồi đổi sang IN HOA
                    // để tránh lỗi eDuplicateRecordName của ObjectARX khi chỉ khác chữ hoa/thường.
                    if (!string.Equals(ltr.Name, layerName, StringComparison.Ordinal))
                    {
                        try
                        {
                            string tempName = $"__TMP_{Guid.NewGuid():N}".Substring(0, 18);
                            ltr.Name = tempName;
                            ltr.Name = layerName;
                        }
                        catch
                        {
                            try { ltr.Name = layerName; } catch { }
                        }
                    }

                    if (updateExistingColor)
                    {
                        ltr.Color = CadColor.FromColorIndex(ColorMethod.ByAci, safeAci);
                    }
                }
                return layerId;
            }
            else
            {
                LayerTableRecord newLayer = new LayerTableRecord
                {
                    Name = layerName,
                    Color = CadColor.FromColorIndex(ColorMethod.ByAci, safeAci)
                };
                ObjectId newLayerId = layerTable.Add(newLayer);
                tr.AddNewlyCreatedDBObject(newLayer, true);
                return newLayerId;
            }
        }
    }
}
