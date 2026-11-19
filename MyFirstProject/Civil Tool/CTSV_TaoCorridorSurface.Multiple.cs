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
        public static void CTSV_TaoCorridorSurfaceMultiple() => MyFirstProject.Shared.Cad.CommandGuard.Run(
            "CTC_Tao_Corridor_Surface", (_, _, _) => RunSurfaceForm(CorridorSurfaceMode.Configured));

        /// <summary>Runs either preserved workflow after the shared modal form closes.</summary>
        private static void RunSurfaceForm(CorridorSurfaceMode initialMode)
        {
            try
            {
                // Show form to get user inputs OUTSIDE of transaction
                using CorridorSurfaceForm form = new(initialMode);

                var dialogResult = Application.ShowModalDialog(form);

                if (dialogResult != System.Windows.Forms.DialogResult.OK || !form.DialogResultOK)
                {
                    A.Ed.WriteMessage("\nLệnh đã bị hủy bỏ.");
                    return;
                }

                if (!form.ValidateSelection()) return;
                if (form.Mode == CorridorSurfaceMode.QuickSingle)
                {
                    ExecuteQuickSingle(form.CorridorIds[0]);
                    return;
                }
                ExecuteConfigured(form);
            }
            catch (System.Exception e)
            {
                A.Ed.WriteMessage($"\nLỗi khởi tạo lệnh: {e.Message}");
            }
        }


        /// <summary>Owns the configured batch transaction and original failure handling.</summary>
        private static void ExecuteConfigured(CorridorSurfaceForm form)
        {
                A.Ed.WriteMessage("\nBắt đầu tạo corridor surfaces...");

                // Validate form inputs first (changed to support multiple corridors)
                if (form.CorridorIds.Count == 0)
                {
                    A.Ed.WriteMessage("\nKhông có corridor nào được chọn.");
                    return;
                }

                A.Ed.WriteMessage($"\nSẽ xử lý {form.CorridorIds.Count} corridor(s):");
                for (int i = 0; i < form.CorridorIds.Count; i++)
                {
                    A.Ed.WriteMessage($"\n  {i + 1}. {form.CorridorNames[i]}");
                }

                // Start transaction for the main work
                using Transaction tr = A.Db.TransactionManager.StartTransaction();
                try
                {
                    List<ObjectId> allCreatedSurfaces = new List<ObjectId>();
                int processedCorridors = 0;
                int successfulCorridors = 0;

                // Process each corridor
                foreach (ObjectId corridorId in form.CorridorIds)
                {
                    processedCorridors++;

                    if (!corridorId.IsValid)
                    {
                        A.Ed.WriteMessage($"\nCorridor {processedCorridors} có ID không hợp lệ, bỏ qua.");
                        continue;
                    }

                    Corridor? corridor = tr.GetObject(corridorId, OpenMode.ForWrite) as Corridor;
                    if (corridor == null)
                    {
                        A.Ed.WriteMessage($"\nKhông thể mở corridor {processedCorridors}, bỏ qua.");
                        continue;
                    }

                    A.Ed.WriteMessage($"\n{new string('=', 50)}");
                    A.Ed.WriteMessage($"\nXử lý corridor {processedCorridors}/{form.CorridorIds.Count}: {corridor.Name}");
                    A.Ed.WriteMessage($"{new string('=', 50)}");

                    var corridorCreatedSurfaces = CreateConfiguredSurfaces(corridor, form, tr, allCreatedSurfaces);
                    if (corridorCreatedSurfaces.Count > 0)
                    {
                        successfulCorridors++;
                        A.Ed.WriteMessage($"\n✅ Hoàn thành corridor: {corridor.Name} - Tạo được {corridorCreatedSurfaces.Count} surface(s)");
                    }
                    else
                    {
                        A.Ed.WriteMessage($"\n⚠️ Không tạo được surface nào cho corridor: {corridor.Name}");
                    }
                }

                A.Ed.WriteMessage($"\n{new string('=', 70)}");
                A.Ed.WriteMessage($"\n📊 TỔNG KẾT THỰC HIỆN");
                A.Ed.WriteMessage($"\n{new string('=', 70)}");
                A.Ed.WriteMessage($"\n• Tổng số corridors được xử lý: {processedCorridors}");
                A.Ed.WriteMessage($"\n• Số corridors tạo surface thành công: {successfulCorridors}");
                A.Ed.WriteMessage($"\n• Tổng số surfaces đã tạo: {allCreatedSurfaces.Count}");

                if (allCreatedSurfaces.Count > 0)
                {
                    A.Ed.WriteMessage($"\n✅ Hoàn thành tạo corridor surfaces cho {successfulCorridors} corridor(s)!");

                    // Display configuration instructions
                    DisplayConfigurationInstructions(allCreatedSurfaces.Count, successfulCorridors);
                }
                else
                {
                    A.Ed.WriteMessage($"\n⚠️ Không tạo được surface nào. Vui lòng kiểm tra lại cấu hình.");
                }

                tr.Commit();
                }
                catch (Autodesk.AutoCAD.Runtime.Exception e)
                {
                    A.Ed.WriteMessage($"\nLỗi AutoCAD khi thực hiện lệnh: {e.Message}");
                    tr.Abort();
                }
                catch (System.Exception e)
                {
                    A.Ed.WriteMessage($"\nLỗi khi thực hiện lệnh: {e.Message}");
                    tr.Abort();
                }
        }

        /// <summary>Preserves per-corridor creation, rebuild and Section Sources ordering.</summary>
        private static List<ObjectId> CreateConfiguredSurfaces(Corridor corridor, CorridorSurfaceForm form,
            Transaction tr, List<ObjectId> allCreatedSurfaces)
        {
                    // Get corridor surface collection
                    CorridorSurfaceCollection corridorSurfaces = corridor.CorridorSurfaces;
                    List<ObjectId> corridorCreatedSurfaces = new List<ObjectId>();

                    // Create Top Surface if requested
                    if (form.CreateTopSurface)
                    {
                        string topSurfaceName = $"{corridor.Name}-L_Top";
                        ObjectId topSurfaceId = CreateCorridorSurface(
                            corridorSurfaces, topSurfaceName, "Top",
                            form.TopSurfaceStyleId, form.TopLinkCodes, form.TopAddAsBreakline, tr);
                        if (topSurfaceId != ObjectId.Null)
                        {
                            corridorCreatedSurfaces.Add(topSurfaceId);
                            allCreatedSurfaces.Add(topSurfaceId);
                            A.Ed.WriteMessage($"\n✅ Đã tạo Top Surface: {topSurfaceName}");
                        }
                    }

                    // Create Datum Surface if requested
                    if (form.CreateDatumSurface)
                    {
                        string datumSurfaceName = $"{corridor.Name}-L_Datum";
                        ObjectId datumSurfaceId = CreateCorridorSurface(
                            corridorSurfaces, datumSurfaceName, "Datum",
                            form.DatumSurfaceStyleId, form.DatumLinkCodes, form.DatumAddAsBreakline, tr);
                        if (datumSurfaceId != ObjectId.Null)
                        {
                            corridorCreatedSurfaces.Add(datumSurfaceId);
                            allCreatedSurfaces.Add(datumSurfaceId);
                            A.Ed.WriteMessage($"\n✅ Đã tạo Datum Surface: {datumSurfaceName}");
                        }
                    }

                    // Rebuild corridor if requested
                    if (form.RebuildCorridor)
                    {
                        try
                        {
                            corridor.Rebuild();
                            A.Ed.WriteMessage($"\n✅ Đã rebuild corridor: {corridor.Name}");
                        }
                        catch (System.Exception ex)
                        {
                            A.Ed.WriteMessage($"\n⚠️ Lỗi khi rebuild corridor {corridor.Name}: {ex.Message}");
                        }
                    }

                    // Add to section sources if requested
                    if (form.AddToSectionSources && corridorCreatedSurfaces.Count > 0)
                    {
                        // Get the primary alignment from corridor baselines
                        Alignment? primaryAlignment = GetPrimaryAlignmentFromCorridor(corridor, tr);
                        if (primaryAlignment != null)
                        {
                            AddSurfacesToSectionSources(primaryAlignment, corridorCreatedSurfaces, tr);
                        }
                        else
                        {
                            A.Ed.WriteMessage($"\n⚠️ Không tìm thấy alignment chính cho {corridor.Name} để thêm vào section sources.");
                        }
                    }

            return corridorCreatedSurfaces;
        }
    }
}
