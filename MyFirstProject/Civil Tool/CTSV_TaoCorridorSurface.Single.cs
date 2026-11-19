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
        [CommandMethod("CTC_Tao_Corridor_Surface_Don")]
        public static void CTSV_TaoCorridorSurfaceSingle()
        {
            try
            {
                A.Ed.WriteMessage("\nChọn corridor để tạo surfaces...");

                // Direct corridor selection for single corridor mode
                ObjectId corridorId = UserInput.GCorridorId("\nChọn corridor để tạo corridor surface:");

                if (corridorId == ObjectId.Null)
                {
                    A.Ed.WriteMessage("\nLệnh đã bị hủy bỏ.");
                    return;
                }

                // Start transaction
                using Transaction tr = A.Db.TransactionManager.StartTransaction();
                try
                {
                    Corridor? corridor = tr.GetObject(corridorId, OpenMode.ForWrite) as Corridor;
                if (corridor == null)
                {
                    A.Ed.WriteMessage("\nKhông thể mở corridor.");
                    return;
                }

                A.Ed.WriteMessage($"\nĐang làm việc với corridor: {corridor.Name}");

                // Create surfaces with default settings for quick operation
                CorridorSurfaceCollection corridorSurfaces = corridor.CorridorSurfaces;
                List<ObjectId> createdSurfaces = new List<ObjectId>();

                // Get default style
                ObjectId defaultStyleId = GetDefaultSurfaceStyle("Top");

                // Default link codes for single corridor mode
                List<string> defaultTopLinkCodes = new List<string> { "Top", "Top Links", "Crown", "EOP" };
                List<string> defaultDatumLinkCodes = new List<string> { "Datum", "Bottom Links", "Subgrade" };

                // Create Top Surface
                string topSurfaceName = $"{corridor.Name}-L_Top";
                ObjectId topSurfaceId = CreateCorridorSurface(corridorSurfaces, topSurfaceName, "Top", defaultStyleId, defaultTopLinkCodes, true, tr);
                if (topSurfaceId != ObjectId.Null)
                {
                    createdSurfaces.Add(topSurfaceId);
                    A.Ed.WriteMessage($"\nĐã tạo Top Surface: {topSurfaceName}");
                }

                // Create Datum Surface
                string datumSurfaceName = $"{corridor.Name}-L_Datum";
                ObjectId datumSurfaceId = CreateCorridorSurface(corridorSurfaces, datumSurfaceName, "Datum", defaultStyleId, defaultDatumLinkCodes, true, tr);
                if (datumSurfaceId != ObjectId.Null)
                {
                    createdSurfaces.Add(datumSurfaceId);
                    A.Ed.WriteMessage($"\nĐã tạo Datum Surface: {datumSurfaceName}");
                }

                // Auto rebuild corridor
                corridor.Rebuild();
                A.Ed.WriteMessage("\nĐã rebuild corridor để tạo surfaces.");

                // Add to section sources
                Alignment? primaryAlignment = GetPrimaryAlignmentFromCorridor(corridor, tr);
                if (primaryAlignment != null && createdSurfaces.Count > 0)
                {
                    AddSurfacesToSectionSources(primaryAlignment, createdSurfaces, tr);
                }

                A.Ed.WriteMessage($"\nHoàn thành! Đã tạo {createdSurfaces.Count} corridor surface(s) cho corridor: {corridor.Name}");

                // Display quick instructions
                DisplayQuickInstructions(corridor.Name, createdSurfaces.Count);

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
            catch (System.Exception e)
            {
                A.Ed.WriteMessage($"\nLỗi khởi tạo lệnh: {e.Message}");
            }
        }

    }
}
