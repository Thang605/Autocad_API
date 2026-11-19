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
        // New helper method to get primary alignment from corridor
        private static Alignment? GetPrimaryAlignmentFromCorridor(Corridor corridor, Transaction tr)
        {
            try
            {
                if (corridor.Baselines.Count > 0)
                {
                    // Get the first baseline's alignment (usually the primary one)
                    Baseline primaryBaseline = corridor.Baselines[0];
                    return tr.GetObject(primaryBaseline.AlignmentId, OpenMode.ForRead) as Alignment;
                }
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\nLỗi khi lấy alignment từ corridor: {ex.Message}");
            }
            return null;
        }

        // Helper method to add surfaces to section sources
        private static void AddSurfacesToSectionSources(Alignment alignment, List<ObjectId> surfaceIds, Transaction tr)
        {
            try
            {
                A.Ed.WriteMessage("\n📋 Thêm surfaces vào section sources...");

                // Get sample line group
                ObjectIdCollection sampleLineGroupIds = alignment.GetSampleLineGroupIds();
                if (sampleLineGroupIds.Count == 0)
                {
                    A.Ed.WriteMessage("\n⚠️ Không có sample line group để thêm surfaces.");
                    A.Ed.WriteMessage("\n   Surfaces sẽ xuất hiện trong Available sources khi tạo sample line group.");
                    return;
                }

                int totalAdded = 0;

                // Process all sample line groups
                foreach (ObjectId sampleLineGroupId in sampleLineGroupIds)
                {
                    SampleLineGroup? sampleLineGroup = tr.GetObject(sampleLineGroupId, OpenMode.ForWrite) as SampleLineGroup;
                    if (sampleLineGroup == null)
                    {
                        continue;
                    }

                    A.Ed.WriteMessage($"\n   Xử lý Sample Line Group: {sampleLineGroup.Name}");

                    SectionSourceCollection sectionSources = sampleLineGroup.GetSectionSources();

                    foreach (ObjectId surfaceId in surfaceIds)
                    {
                        if (surfaceId == ObjectId.Null || !surfaceId.IsValid)
                            continue;

                        try
                        {
                            // Find the section source for this surface
                            bool found = false;
                            foreach (SectionSource source in sectionSources)
                            {
                                if (source.SourceId == surfaceId)
                                {
                                    found = true;

                                    // Check if already sampled
                                    if (!source.IsSampled)
                                    {
                                        // Set IsSampled to true to add to Sampled sources
                                        source.IsSampled = true;
                                        totalAdded++;

                                        // Get surface name for display
                                        string surfaceName = "Unknown";
                                        try
                                        {
                                            var surfaceObj = tr.GetObject(surfaceId, OpenMode.ForRead);
                                            var nameProp = surfaceObj.GetType().GetProperty("Name");
                                            if (nameProp != null)
                                            {
                                                surfaceName = nameProp.GetValue(surfaceObj)?.ToString() ?? "Unknown";
                                            }
                                        }
                                        catch { }

                                        A.Ed.WriteMessage($"\n   ✅ Đã thêm vào Sampled sources: {surfaceName}");
                                    }
                                    else
                                    {
                                        A.Ed.WriteMessage($"\n   ℹ️ Surface đã có trong Sampled sources");
                                    }
                                    break;
                                }
                            }

                            if (!found)
                            {
                                A.Ed.WriteMessage($"\n   ⚠️ Surface chưa có trong Available sources (cần rebuild corridor trước)");
                            }
                        }
                        catch (System.Exception ex)
                        {
                            A.Ed.WriteMessage($"\n   ❌ Lỗi khi thêm surface: {ex.Message}");
                        }
                    }
                }

                if (totalAdded > 0)
                {
                    A.Ed.WriteMessage($"\n✅ Đã thêm {totalAdded} surface(s) vào Sampled sources.");
                }
                else
                {
                    A.Ed.WriteMessage($"\n⚠️ Không thêm được surface nào vào Sampled sources.");
                    A.Ed.WriteMessage($"\n   Có thể cần rebuild corridor trước hoặc thêm thủ công.");
                }
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\n❌ Lỗi khi thêm surfaces vào section sources: {ex.Message}");
            }
        }

    }
}
