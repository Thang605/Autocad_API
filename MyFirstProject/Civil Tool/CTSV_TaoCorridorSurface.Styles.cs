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
        // Helper method to get default surface style
        private static ObjectId GetDefaultSurfaceStyle(string surfaceType)
        {
            try
            {
                var surfaceStyles = A.Cdoc.Styles.SurfaceStyles;

                // First priority: BORDER ONLY style for corridor surfaces
                if (surfaceStyles.Contains("BORDER ONLY"))
                {
                    A.Ed.WriteMessage($"\n  ✅ Sử dụng style: BORDER ONLY");
                    return surfaceStyles["BORDER ONLY"];
                }

                // Alternative names for border only style
                string[] borderStyleNames = {
                    "Border Only",
                    "BorderOnly",
                    "Border",
                    "Borders Only",
                    "Boundary Only",
                    "Outline Only"
                };

                foreach (string styleName in borderStyleNames)
                {
                    if (surfaceStyles.Contains(styleName))
                    {
                        A.Ed.WriteMessage($"\n  ✅ Sử dụng style: {styleName}");
                        return surfaceStyles[styleName];
                    }
                }

                // Second priority: ALL CODES style (fallback)
                ObjectId allCodesStyleId = GetAllCodesStyle();
                if (allCodesStyleId != ObjectId.Null)
                {
                    A.Ed.WriteMessage($"\n  ✅ Sử dụng corridor style (fallback): All Codes 1-1000");
                    return allCodesStyleId;
                }

                // Third priority: surface type specific styles
                if (surfaceType == "Top")
                {
                    // Try to find specific style for top surface
                    if (surfaceStyles.Contains("Top Surface"))
                        return surfaceStyles["Top Surface"];
                    if (surfaceStyles.Contains("Road Top"))
                        return surfaceStyles["Road Top"];
                    if (surfaceStyles.Contains("Corridor Top"))
                        return surfaceStyles["Corridor Top"];
                }
                else if (surfaceType == "Datum")
                {
                    // Try to find specific style for datum surface
                    if (surfaceStyles.Contains("Datum Surface"))
                        return surfaceStyles["Datum Surface"];
                    if (surfaceStyles.Contains("Subgrade"))
                        return surfaceStyles["Subgrade"];
                    if (surfaceStyles.Contains("Corridor Datum"))
                        return surfaceStyles["Corridor Datum"];
                }

                // Final fallback to first available style
                if (surfaceStyles.Count > 0)
                {
                    var firstStyle = surfaceStyles[0];
                    A.Ed.WriteMessage($"\n  ⚠️ Sử dụng style đầu tiên có sẵn (không tìm thấy BORDER ONLY)");
                    return firstStyle;
                }

                A.Ed.WriteMessage($"\n  ❌ Không tìm thấy surface style phù hợp");
                return ObjectId.Null;
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\nLỗi khi lấy surface style: {ex.Message}");
                return ObjectId.Null;
            }
        }

        // Helper method to get All Codes style from CodeSet styles
        private static ObjectId GetAllCodesStyle()
        {
            try
            {
                // Try CodeSet styles first (preferred for corridor sources)
                var codeSetStyles = A.Cdoc.Styles.CodeSetStyles;

                // Priority style names for All Codes
                string[] allCodesStyleNames = {
                    "1. All Codes 1-1000",
                    "All Codes 1-1000",
                    "1.All Codes 1-1000",
                    "All Codes",
                    "1. All Codes",
                    "ALL CODES 1-1000"
                };

                foreach (string styleName in allCodesStyleNames)
                {
                    if (codeSetStyles.Contains(styleName))
                    {
                        A.Ed.WriteMessage($"\n  ✅ Tìm thấy CodeSet style: {styleName}");
                        return codeSetStyles[styleName];
                    }
                }

                // Try surface styles as fallback
                var surfaceStyles = A.Cdoc.Styles.SurfaceStyles;
                foreach (string styleName in allCodesStyleNames)
                {
                    if (surfaceStyles.Contains(styleName))
                    {
                        A.Ed.WriteMessage($"\n  ✅ Tìm thấy Surface style: {styleName}");
                        return surfaceStyles[styleName];
                    }
                }

                A.Ed.WriteMessage($"\n  ⚠️ Không tìm thấy All Codes 1-1000 style");
                return ObjectId.Null;
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\nLỗi khi tìm All Codes style: {ex.Message}");
                return ObjectId.Null;
            }
        }

    }
}
