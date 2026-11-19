// (C) Copyright 2015 by
//
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using Autodesk.AutoCAD.Runtime;
using Acad = Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.EditorInput;
using ATable = Autodesk.AutoCAD.DatabaseServices.Table;

using Civil = Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using Autodesk.Civil.Runtime;
using Autodesk.Civil.Settings;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Civil.ApplicationServices;
using CivSurface = Autodesk.Civil.DatabaseServices.TinSurface;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using MyFirstProject.Extensions;
using MyFirstProject.Civil_Tool;

// This line is not mandatory, but improves loading performances
namespace Civil3DCsharp
{
    public partial class CTSV_TaoCorridorSurface_Commands
    {
        // Helper method to create a specific corridor surface
        private static ObjectId CreateCorridorSurface(CorridorSurfaceCollection corridorSurfaces, string surfaceName, string surfaceType, ObjectId styleId, List<string> linkCodes, bool addAsBreakline, Transaction tr)
        {
            try
            {
                // Check if surface already exists
                foreach (CorridorSurface existingSurface in corridorSurfaces)
                {
                    if (existingSurface.Name == surfaceName)
                    {
                        A.Ed.WriteMessage($"\nSurface '{surfaceName}' đã tồn tại. Kiểm tra link codes...");

                        // Check if link codes have been added - get existing link codes count
                        var existingLinkCodesList = existingSurface.LinkCodes().ToList();
                        int existingLinkCodesCount = existingLinkCodesList.Count;

                        if (existingLinkCodesCount == 0 && linkCodes != null && linkCodes.Count > 0)
                        {
                            A.Ed.WriteMessage($"\n⚠️ Surface chưa có link codes. Đang thêm {linkCodes.Count} link codes...");
                            int addedCount = 0;
                            int failedCount = 0;

                            foreach (string code in linkCodes)
                            {
                                if (string.IsNullOrWhiteSpace(code))
                                    continue;

                                try
                                {
                                    existingSurface.AddLinkCode(code, addAsBreakline);
                                    addedCount++;
                                    A.Ed.WriteMessage($"\n  ✅ Đã thêm link code: '{code}'");
                                }
                                catch (System.Exception ex)
                                {
                                    failedCount++;
                                    A.Ed.WriteMessage($"\n  ❌ Lỗi khi thêm '{code}': {ex.Message}");
                                }
                            }

                            A.Ed.WriteMessage($"\n📊 Kết quả: Đã thêm {addedCount}/{linkCodes.Count} link codes vào surface có sẵn (thất bại: {failedCount})");
                            return existingSurface.SurfaceId;
                        }
                        else if (existingLinkCodesCount > 0)
                        {
                            A.Ed.WriteMessage($"\n✅ Surface đã có {existingLinkCodesCount} link codes.");
                        }
                        else
                        {
                            A.Ed.WriteMessage($"\n⚠️ Không có link codes để thêm vào surface có sẵn.");
                        }

                        return existingSurface.SurfaceId;
                    }
                }

                // Use provided style or get default (prioritizing BORDER ONLY)
                ObjectId surfaceStyleId = styleId;
                if (surfaceStyleId == ObjectId.Null || !surfaceStyleId.IsValid)
                {
                    A.Ed.WriteMessage($"\n⚠️ Style ID từ form không hợp lệ, tìm style mặc định...");
                    surfaceStyleId = GetDefaultSurfaceStyle(surfaceType);
                }
                else
                {
                    // Display style information from form selection
                    try
                    {
                        var styleEntity = tr.GetObject(surfaceStyleId, OpenMode.ForRead);
                        var nameProperty = styleEntity.GetType().GetProperty("Name");
                        if (nameProperty != null)
                        {
                            string styleName = nameProperty.GetValue(styleEntity)?.ToString() ?? "Unknown Style";
                            A.Ed.WriteMessage($"\n✅ Sử dụng style từ form: {styleName}");
                        }
                    }
                    catch (System.Exception ex)
                    {
                        A.Ed.WriteMessage($"\n⚠️ Không thể đọc style name: {ex.Message}");
                        A.Ed.WriteMessage($"\n  Style ID: {surfaceStyleId}");
                    }
                }

                // Debug: Log the style ID being used
                A.Ed.WriteMessage($"\n🔍 DEBUG: Creating surface với Style ID: {surfaceStyleId}");
                A.Ed.WriteMessage($"\n🔍 DEBUG: Style ID IsValid: {surfaceStyleId.IsValid}");
                A.Ed.WriteMessage($"\n🔍 DEBUG: Style ID IsNull: {surfaceStyleId == ObjectId.Null}");

                // Create new corridor surface
                CorridorSurface corridorSurface = corridorSurfaces.Add(surfaceName, surfaceStyleId);

                A.Ed.WriteMessage($"\n✅ Đã tạo corridor surface: {surfaceName} với style ID: {surfaceStyleId}");

                // Add link codes (Add Data)
                if (linkCodes != null && linkCodes.Count > 0)
                {
                    A.Ed.WriteMessage($"\n📦 Thêm {linkCodes.Count} link codes vào surface '{surfaceName}'...");
                    int addedCount = 0;
                    int failedCount = 0;
                    foreach (string code in linkCodes)
                    {
                        if (string.IsNullOrWhiteSpace(code))
                        {
                            A.Ed.WriteMessage($"\n  ⚠️ Bỏ qua code rỗng");
                            continue;
                        }

                        try
                        {
                            A.Ed.WriteMessage($"\n  🔄 Đang thêm link code: '{code}' (isBreakline: {addAsBreakline})...");
                            corridorSurface.AddLinkCode(code, addAsBreakline);
                            addedCount++;
                            A.Ed.WriteMessage($"\n  ✅ Đã thêm link code: '{code}'");
                        }
                        catch (Autodesk.AutoCAD.Runtime.Exception acEx)
                        {
                            failedCount++;
                            A.Ed.WriteMessage($"\n  ❌ Lỗi AutoCAD khi thêm '{code}': {acEx.Message}");
                            A.Ed.WriteMessage($"\n     ErrorStatus: {acEx.ErrorStatus}");
                        }
                        catch (System.Exception ex)
                        {
                            failedCount++;
                            A.Ed.WriteMessage($"\n  ❌ Lỗi khi thêm '{code}': {ex.Message}");
                            A.Ed.WriteMessage($"\n     Type: {ex.GetType().Name}");
                        }
                    }
                    A.Ed.WriteMessage($"\n📊 Kết quả: Đã thêm {addedCount}/{linkCodes.Count} link codes (thất bại: {failedCount})");
                }
                else
                {
                    A.Ed.WriteMessage($"\n⚠️ Không có link codes được chọn. Surface sẽ được tạo mà không có data.");
                    A.Ed.WriteMessage($"\n   Để thêm link codes, sử dụng Corridor Properties > Surfaces > Add Data.");
                }

                // Configure surface based on type (including overhang correction and boundaries)
                ConfigureCorridorSurface(corridorSurface, surfaceType);

                A.Ed.WriteMessage($"\n✅ Đã tạo corridor surface: {surfaceName}");

                // Return the ObjectId of the created surface
                return corridorSurface.SurfaceId;
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n❌ Lỗi khi tạo corridor surface '{surfaceName}': {ex.Message}");
                return ObjectId.Null;
            }
        }

        // Helper method to configure corridor surface properties
        private static void ConfigureCorridorSurface(CorridorSurface corridorSurface, string surfaceType)
        {
            try
            {
                A.Ed.WriteMessage($"\nBắt đầu cấu hình chi tiết {surfaceType} surface: {corridorSurface.Name}");

                // 1. Set overhang correction based on surface type
                try
                {
                    if (surfaceType == "Top")
                    {
                        corridorSurface.OverhangCorrection = OverhangCorrectionType.TopLinks;
                        A.Ed.WriteMessage($"\n  ✅ Đã thiết lập overhang correction = TopLinks (cho L_Top)");
                    }
                    else if (surfaceType == "Datum")
                    {
                        corridorSurface.OverhangCorrection = OverhangCorrectionType.BottomLinks;
                        A.Ed.WriteMessage($"\n  ✅ Đã thiết lập overhang correction = BottomLinks (cho L_Datum)");
                    }
                    else
                    {
                        corridorSurface.OverhangCorrection = OverhangCorrectionType.TopLinks;
                        A.Ed.WriteMessage($"\n  ✅ Đã thiết lập overhang correction = TopLinks (default)");
                    }
                }
                catch (System.Exception ex)
                {
                    A.Ed.WriteMessage($"\n  ⚠️ Không thể thiết lập overhang correction: {ex.Message}");
                }

                // 2. Add boundaries automatically
                try
                {
                    AddCorridorSurfaceBoundaries(corridorSurface, surfaceType);
                }
                catch (System.Exception ex)
                {
                    A.Ed.WriteMessage($"\n  ⚠️ Lỗi khi thêm boundaries: {ex.Message}");
                }

                A.Ed.WriteMessage($"\n  ✅ Hoàn thành cấu hình {surfaceType} surface: {corridorSurface.Name}");
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\nLỗi khi cấu hình corridor surface: {ex.Message}");
            }
        }

        // Helper method to add boundaries to corridor surface
        private static void AddCorridorSurfaceBoundaries(CorridorSurface corridorSurface, string surfaceType)
        {
            try
            {
                A.Ed.WriteMessage($"\n  Cấu hình boundaries cho {surfaceType} surface...");

                // Get the corridor surface boundary collection
                CorridorSurfaceBoundaryCollection boundaries = corridorSurface.Boundaries;

                A.Ed.WriteMessage($"\n    Hiện có {boundaries.Count} boundaries");

                try
                {
                    // Add corridor extents boundary with proper name parameter
                    string boundaryName = $"{surfaceType}_Extents";
                    var extentsBoundary = boundaries.AddCorridorExtentsBoundary(boundaryName);
                    A.Ed.WriteMessage($"\n  ✅ Đã thêm Corridor Extents Boundary: {boundaryName}");
                }
                catch (System.Exception ex)
                {
                    A.Ed.WriteMessage($"\n  ⚠️ Không thể thêm automatic boundary: {ex.Message}");
                }

                A.Ed.WriteMessage($"\n    Tổng số boundaries hiện có: {boundaries.Count}");

                // Provide additional guidance for manual configuration if needed
                A.Ed.WriteMessage($"\n  💡 Hướng dẫn thêm boundaries bổ sung (nếu cần):");
                A.Ed.WriteMessage($"\n    1. Mở Corridor Properties");
                A.Ed.WriteMessage($"\n    2. Tab 'Surfaces' > Chọn surface '{corridorSurface.Name}'");
                A.Ed.WriteMessage($"\n    3. Click 'Add Boundaries' để thêm boundaries chi tiết hơn");
                A.Ed.WriteMessage($"\n    4. Chọn boundary type: Interactive, Hide, Show, hoặc Outer");

                A.Ed.WriteMessage($"\n  ✅ Hoàn thành cấu hình boundaries cho {surfaceType} surface");
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n  ❌ Lỗi khi cấu hình boundaries: {ex.Message}");
                A.Ed.WriteMessage($"\n    Cần thêm boundaries thủ công trong Corridor Properties");
            }
        }

    }
}
