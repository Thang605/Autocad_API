using System;
using System.Collections.Generic;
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

            try
            {
                Dictionary<int, string> resolvedLayerNames = new Dictionary<int, string>();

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

                        EnsureLayerExistsAndReady(
                            db,
                            trLayer,
                            layerTable,
                            ref layerName,
                            layerItem.AciColor,
                            updateExistingLayerColor);

                        resolvedLayerNames[i] = layerName;
                    }

                    trLayer.Commit();
                }

                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    LayerTable? layerTable = tr.GetObject(db.LayerTableId, OpenMode.ForWrite) as LayerTable;
                    BlockTableRecord? modelSpace = null;

                    int currentStep = 0;
                    int validSurfaceCount = 0;

                    ed.WriteMessage("\n======================================================================");
                    ed.WriteMessage("\n  TRÍCH XUẤT 3D SOLID / SURFACE CẤU KIỆN (CTT_XUAT_SOLID_KCAD_TU_MAT_PHANG)");
                    ed.WriteMessage("\n======================================================================");

                    // 2. Duyệt qua từng mặt phẳng TIN Surface đã chọn
                    foreach (ObjectId surfId in surfaceIds)
                    {
                        if (surfId.IsNull || !surfId.IsValid || surfId.IsErased)
                            continue;

                        CivSurface? tinSurf = tr.GetObject(surfId, OpenMode.ForWrite) as CivSurface;
                        if (tinSurf == null)
                            continue;

                        validSurfaceCount++;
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

                        ed.WriteMessage($"\n\n▶ Mặt phẳng nguồn: {tinSurf.Name}");
                        summaryReport.AppendLine($"▶ Mặt phẳng nguồn: {tinSurf.Name}");

                        double cumulativeDepth = 0.0;

                        // 3. Chiết xuất từng lớp cấu kiện (3D Solid hoặc Surface nếu không có độ dày)
                        for (int i = 0; i < activeLayers.Count; i++)
                        {
                            var layerItem = activeLayers[i];
                            double thickness = Math.Abs(layerItem.Thickness);
                            string targetLayerName = resolvedLayerNames[i].ToUpperInvariant();
                            ushort aciColor = (layerItem.AciColor >= 1 && layerItem.AciColor <= 255)
                                ? layerItem.AciColor
                                : (ushort)1;

                            currentStep++;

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

                                if (modelSpace == null && tr.GetObject(db.BlockTableId, OpenMode.ForRead) is BlockTable bt)
                                {
                                    modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;
                                }

                                if (modelSpace == null)
                                {
                                    ed.WriteMessage($"\n  ⚠️ Không thể mở ModelSpace để tạo Surface cho lớp '{targetLayerName}'.");
                                    continue;
                                }

                                List<ObjectId> createdSurfaceIds = ExtractSurfaceFromTinSurface(
                                    db,
                                    tr,
                                    modelSpace,
                                    tinSurf,
                                    targetLayerName,
                                    zOffset);

                                if (layerTable != null)
                                {
                                    EnsureLayerExistsAndReady(
                                        db,
                                        tr,
                                        layerTable,
                                        ref targetLayerName,
                                        aciColor,
                                        updateExistingLayerColor);
                                }

                                allCreatedSurfaces.AddRange(createdSurfaceIds);

                                ed.WriteMessage($"\n  • Lớp {i + 1}: Layer [{targetLayerName}] | Không độ dày (Surface) | Z: {zOffset:+0.000;-0.000;0.000}m | Đã tạo: {createdSurfaceIds.Count} Surface");
                                summaryReport.AppendLine($"  • Lớp {i + 1}: {targetLayerName} (Không độ dày, Z: {zOffset:+0.000;-0.000;0.000}m) -> {createdSurfaceIds.Count} Surface");
                                continue;
                            }

                            progressCallback?.Invoke(
                                currentStep,
                                $"Đang trích xuất Lớp {i + 1}/{activeLayers.Count}: {targetLayerName} (dày {thickness:0.###}m)...");

                            // Độ sâu truyền vào CreateSolidsAtDepth:
                            // - Âm (-thickness): đùn từ mặt phẳng đi xuống dưới
                            // - Dương (+thickness): đùn từ mặt phẳng đi lên trên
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

                            // Đảm bảo Layer sau khi gọi hàm native vẫn giữ nguyên tên IN HOA
                            if (layerTable != null)
                            {
                                EnsureLayerExistsAndReady(
                                    db,
                                    tr,
                                    layerTable,
                                    ref targetLayerName,
                                    aciColor,
                                    updateExistingLayerColor);
                            }

                            int layerSolidCount = 0;
                            if (solidIds != null && solidIds.Count > 0)
                            {
                                foreach (ObjectId sId in solidIds)
                                {
                                    if (sId.IsNull || !sId.IsValid || sId.IsErased) continue;

                                    if (tr.GetObject(sId, OpenMode.ForWrite) is CadEntity solidEnt)
                                    {
                                        // Đảm bảo gắn đúng Layer IN HOA và màu ByLayer
                                        solidEnt.Layer = targetLayerName;
                                        solidEnt.ColorIndex = 256; // ByLayer

                                        // Tính độ dịch chuyển cao độ Z để xếp chồng các lớp kết cấu áo đường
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
                                        layerSolidCount++;
                                    }
                                }
                            }

                            string zRangeText;
                            if (stackMode == PavementSolidStackMode.StackDownFromTopSurface)
                            {
                                zRangeText = $"{-cumulativeDepth:F3}m → {-(cumulativeDepth + thickness):F3}m";
                            }
                            else if (stackMode == PavementSolidStackMode.StackUpFromBottomSurface)
                            {
                                zRangeText = $"+{cumulativeDepth:F3}m → +{cumulativeDepth + thickness:F3}m";
                            }
                            else
                            {
                                zRangeText = $"0.000m → -{thickness:F3}m";
                            }

                            ed.WriteMessage($"\n  • Lớp {i + 1}: Layer [{targetLayerName}] | Dày: {thickness:0.###}m | Cao độ: {zRangeText} | Đã tạo: {layerSolidCount} Solid");
                            summaryReport.AppendLine($"  • Lớp {i + 1}: {targetLayerName} (Dày {thickness:0.###}m, Z: {zRangeText}) -> {layerSolidCount} Solid");

                            cumulativeDepth += thickness;
                        }

                        if (cumulativeDepth > 1e-5)
                        {
                            ed.WriteMessage($"\n  => Tổng chiều dày kết cấu: {cumulativeDepth:F3} m ({cumulativeDepth * 100.0:F1} cm)");
                            summaryReport.AppendLine($"  => Tổng chiều dày: {cumulativeDepth:F3} m ({cumulativeDepth * 100.0:F1} cm)");
                        }
                    }

                    tr.Commit();

                    int totalCreated = allCreatedSolids.Count + allCreatedSurfaces.Count;
                    ed.WriteMessage($"\n\n🎉 HOÀN TẤT! Đã trích xuất {allCreatedSolids.Count} 3D Solid và {allCreatedSurfaces.Count} Surface trên {validSurfaceCount} mặt phẳng.");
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
                        ? $"Đã trích xuất thành công {allCreatedSolids.Count} đối tượng 3D Solid và {allCreatedSurfaces.Count} đối tượng Surface cho {activeLayers.Count} lớp!"
                        : (allCreatedSurfaces.Count > 0
                            ? $"Đã trích xuất thành công {allCreatedSurfaces.Count} đối tượng Surface (không độ dày) cho {activeLayers.Count} lớp!"
                            : $"Đã trích xuất thành công {allCreatedSolids.Count} đối tượng 3D Solid cho {activeLayers.Count} lớp kết cấu áo đường!");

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
        private static void EnsureLayerExistsAndReady(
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
            }
            else
            {
                LayerTableRecord newLayer = new LayerTableRecord
                {
                    Name = layerName,
                    Color = CadColor.FromColorIndex(ColorMethod.ByAci, safeAci)
                };
                layerTable.Add(newLayer);
                tr.AddNewlyCreatedDBObject(newLayer, true);
            }
        }

        private const int MaxTrianglesPerMeshBatch = 2000;

        private readonly struct TinTri
        {
            public readonly Point3d P0;
            public readonly Point3d P1;
            public readonly Point3d P2;

            public TinTri(Point3d p0, Point3d p1, Point3d p2)
            {
                P0 = p0;
                P1 = p1;
                P2 = p2;
            }
        }

        private readonly struct QuantizedPoint3D : IEquatable<QuantizedPoint3D>
        {
            public readonly long QX;
            public readonly long QY;
            public readonly long QZ;

            public QuantizedPoint3D(Point3d pt)
            {
                QX = (long)Math.Round(pt.X * 10000.0);
                QY = (long)Math.Round(pt.Y * 10000.0);
                QZ = (long)Math.Round(pt.Z * 10000.0);
            }

            public bool Equals(QuantizedPoint3D other) => QX == other.QX && QY == other.QY && QZ == other.QZ;
            public override bool Equals(object? obj) => obj is QuantizedPoint3D other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(QX, QY, QZ);
        }

        private readonly struct UndirectedEdgeKey : IEquatable<UndirectedEdgeKey>
        {
            public readonly int U;
            public readonly int V;

            public UndirectedEdgeKey(int a, int b)
            {
                if (a <= b) { U = a; V = b; }
                else { U = b; V = a; }
            }

            public bool Equals(UndirectedEdgeKey other) => U == other.U && V == other.V;
            public override bool Equals(object? obj) => obj is UndirectedEdgeKey other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(U, V);
        }

        private static List<ObjectId> ExtractSurfaceFromTinSurface(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            CivSurface tinSurf,
            string targetLayerName,
            double zOffset)
        {
            List<TinTri> triangles = CollectVisibleTinTriangles(tinSurf, zOffset);
            return ExtractSurfaceFromTriangles(db, tr, modelSpace, triangles, targetLayerName);
        }

        private static List<ObjectId> ExtractSurfaceFromTriangles(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            List<TinTri> triangles,
            string targetLayerName)
        {
            List<ObjectId> createdIds = new List<ObjectId>();
            if (triangles.Count == 0) return createdIds;

            List<List<TinTri>> components = PartitionEdgeConnectedComponents(triangles);
            foreach (List<TinTri> component in components)
            {
                for (int offset = 0; offset < component.Count; offset += MaxTrianglesPerMeshBatch)
                {
                    int count = Math.Min(MaxTrianglesPerMeshBatch, component.Count - offset);
                    List<TinTri> batch = component.GetRange(offset, count);
                    AppendSurfacesFromTriangleBatch(db, tr, modelSpace, batch, targetLayerName, createdIds);
                }
            }

            return createdIds;
        }

        private static List<TinTri> CollectVisibleTinTriangles(CivSurface tinSurf, double zOffset)
        {
            List<TinTri> result = new List<TinTri>();
            bool shiftZ = Math.Abs(zOffset) > 1e-6;
            TinSurfaceTriangleCollection rawTris = tinSurf.GetTriangles(false);

            foreach (TinSurfaceTriangle? tri in rawTris)
            {
                if (tri == null || !tri.IsVisible) continue;

                Point3d p0 = tri.Vertex1.Location;
                Point3d p1 = tri.Vertex2.Location;
                Point3d p2 = tri.Vertex3.Location;

                if (shiftZ)
                {
                    p0 = new Point3d(p0.X, p0.Y, p0.Z + zOffset);
                    p1 = new Point3d(p1.X, p1.Y, p1.Z + zOffset);
                    p2 = new Point3d(p2.X, p2.Y, p2.Z + zOffset);
                }

                if ((p1 - p0).CrossProduct(p2 - p0).Length <= 1e-10)
                    continue;

                result.Add(new TinTri(p0, p1, p2));
            }

            return result;
        }

        private static List<List<TinTri>> PartitionEdgeConnectedComponents(List<TinTri> triangles)
        {
            var vertexMap = new Dictionary<QuantizedPoint3D, int>();
            var triVertices = new (int V0, int V1, int V2)[triangles.Count];
            var edgeToTris = new Dictionary<UndirectedEdgeKey, List<int>>();

            int GetVertexIndex(Point3d pt)
            {
                var key = new QuantizedPoint3D(pt);
                if (vertexMap.TryGetValue(key, out int idx)) return idx;
                idx = vertexMap.Count;
                vertexMap[key] = idx;
                return idx;
            }

            void RegisterEdge(int a, int b, int triIdx)
            {
                var edge = new UndirectedEdgeKey(a, b);
                if (!edgeToTris.TryGetValue(edge, out var list))
                {
                    list = new List<int>(2);
                    edgeToTris[edge] = list;
                }
                list.Add(triIdx);
            }

            for (int i = 0; i < triangles.Count; i++)
            {
                TinTri t = triangles[i];
                int v0 = GetVertexIndex(t.P0);
                int v1 = GetVertexIndex(t.P1);
                int v2 = GetVertexIndex(t.P2);
                triVertices[i] = (v0, v1, v2);
                RegisterEdge(v0, v1, i);
                RegisterEdge(v1, v2, i);
                RegisterEdge(v2, v0, i);
            }

            var components = new List<List<TinTri>>();
            var visited = new bool[triangles.Count];
            var queue = new Queue<int>();

            void EnqueueEdgeNeighbors(int a, int b)
            {
                if (!edgeToTris.TryGetValue(new UndirectedEdgeKey(a, b), out var neighbors)) return;
                foreach (int nb in neighbors)
                {
                    if (!visited[nb])
                    {
                        visited[nb] = true;
                        queue.Enqueue(nb);
                    }
                }
            }

            for (int i = 0; i < triangles.Count; i++)
            {
                if (visited[i]) continue;
                visited[i] = true;
                queue.Enqueue(i);

                var comp = new List<TinTri>();
                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    comp.Add(triangles[cur]);
                    var (v0, v1, v2) = triVertices[cur];
                    EnqueueEdgeNeighbors(v0, v1);
                    EnqueueEdgeNeighbors(v1, v2);
                    EnqueueEdgeNeighbors(v2, v0);
                }
                components.Add(comp);
            }

            return components;
        }

        private static void AppendSurfacesFromTriangleBatch(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            List<TinTri> batch,
            string targetLayerName,
            List<ObjectId> createdIds)
        {
            if (batch.Count == 0) return;

            if (TryCreateSurfaceFromSubDMesh(db, tr, modelSpace, batch, targetLayerName, out ObjectId meshSurfId))
            {
                createdIds.Add(meshSurfId);
                return;
            }

            if (batch.Count > 1)
            {
                int mid = batch.Count / 2;
                AppendSurfacesFromTriangleBatch(db, tr, modelSpace, batch.GetRange(0, mid), targetLayerName, createdIds);
                AppendSurfacesFromTriangleBatch(db, tr, modelSpace, batch.GetRange(mid, batch.Count - mid), targetLayerName, createdIds);
                return;
            }

            if (TryCreateSurfaceFromSingleFace(db, tr, modelSpace, batch[0], targetLayerName, out ObjectId faceSurfId))
            {
                createdIds.Add(faceSurfId);
            }
        }

        private static bool TryCreateSurfaceFromSubDMesh(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            List<TinTri> batch,
            string targetLayerName,
            out ObjectId surfaceId)
        {
            surfaceId = ObjectId.Null;
            var localVerts = new Dictionary<QuantizedPoint3D, int>();
            var vertices = new Point3dCollection();
            var faceArray = new Int32Collection();

            int AddLocalVertex(Point3d pt)
            {
                var key = new QuantizedPoint3D(pt);
                if (localVerts.TryGetValue(key, out int idx)) return idx;
                idx = vertices.Count;
                localVerts[key] = idx;
                vertices.Add(pt);
                return idx;
            }

            foreach (TinTri t in batch)
            {
                int i0 = AddLocalVertex(t.P0);
                int i1 = AddLocalVertex(t.P1);
                int i2 = AddLocalVertex(t.P2);
                if (i0 == i1 || i1 == i2 || i2 == i0) continue;

                faceArray.Add(3);
                faceArray.Add(i0);
                faceArray.Add(i1);
                faceArray.Add(i2);
            }

            if (faceArray.Count == 0 || vertices.Count < 3) return false;

            try
            {
                using SubDMesh mesh = new SubDMesh();
                mesh.SetSubDMesh(vertices, faceArray, 0);
                AcadSurface? surf = mesh.ConvertToSurface(false, false);
                if (surf == null) return false;

                surf.SetDatabaseDefaults(db);
                surf.Layer = targetLayerName;
                surf.ColorIndex = 256;

                surfaceId = modelSpace.AppendEntity(surf);
                tr.AddNewlyCreatedDBObject(surf, true);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryCreateSurfaceFromSingleFace(
            Database db,
            Transaction tr,
            BlockTableRecord modelSpace,
            TinTri tri,
            string targetLayerName,
            out ObjectId surfaceId)
        {
            surfaceId = ObjectId.Null;
            try
            {
                using Face face = new Face(tri.P0, tri.P1, tri.P2, true, true, true, true);
                AcadSurface? surf = AcadSurface.CreateFrom(face);
                if (surf == null) return false;

                surf.SetDatabaseDefaults(db);
                surf.Layer = targetLayerName;
                surf.ColorIndex = 256;

                surfaceId = modelSpace.AppendEntity(surf);
                tr.AddNewlyCreatedDBObject(surf, true);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
