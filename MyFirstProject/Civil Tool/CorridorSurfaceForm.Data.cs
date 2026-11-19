using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using MyFirstProject.Extensions;
namespace MyFirstProject.Civil_Tool
{
    public partial class CorridorSurfaceForm
    {
        private void LoadAvailableCorridors()
        {
            try
            {
                lstCorridors.Items.Clear();

                using (var tr = A.Db.TransactionManager.StartTransaction())
                {
                    try
                    {
                        foreach (ObjectId corridorId in A.Cdoc.CorridorCollection)
                        {
                            if (tr.GetObject(corridorId, OpenMode.ForRead) is Corridor corridor)
                            {
                                var corridorItem = new CorridorItem(corridor.Name ?? "Unnamed Corridor", corridorId);
                                lstCorridors.Items.Add(corridorItem);
                            }
                        }

                        A.Ed.WriteMessage($"\nĐã tải {lstCorridors.Items.Count} corridors có sẵn trong document.");

                        tr.Commit();
                    }
                    catch (System.Exception ex)
                    {
                        tr.Abort();
                        throw new System.Exception($"Lỗi trong transaction load corridors: {ex.Message}", ex);
                    }
                }
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\nLỗi khi tải corridors: {ex.Message}");
                MessageBox.Show($"Không thể tải danh sách corridors: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void LoadStyles()
        {
            try
            {
                using (var tr = A.Db.TransactionManager.StartTransaction())
                {
                    try
                    {
                        // Load Surface Styles
                        var surfaceStyles = A.Cdoc.Styles.SurfaceStyles;

                        // Clear existing items
                        cmbTopSurfaceStyle.Items.Clear();
                        cmbDatumSurfaceStyle.Items.Clear();

                        // Add default option
                        var defaultItem = new StyleItem("(Default)", ObjectId.Null);
                        cmbTopSurfaceStyle.Items.Add(defaultItem);
                        cmbDatumSurfaceStyle.Items.Add(defaultItem);

                        StyleItem? borderOnlyItem = null;
                        StyleItem? allCodesItem = null;  // New: for corridor sources
                        StyleItem? topPriorityItem = null;
                        StyleItem? datumPriorityItem = null;

                        foreach (ObjectId styleId in surfaceStyles)
                        {
                            if (tr.GetObject(styleId, OpenMode.ForRead) is SurfaceStyle style)
                            {
                                var styleItem = new StyleItem(style.Name, styleId);
                                cmbTopSurfaceStyle.Items.Add(styleItem);
                                cmbDatumSurfaceStyle.Items.Add(styleItem);

                                string styleName = style.Name.ToLower();

                                // Priority 1: BORDER ONLY style for surfaces
                                if (borderOnlyItem == null && (
                                    styleName == "border only" ||
                                    styleName == "borderonly" ||
                                    styleName == "border" ||
                                    styleName == "borders only" ||
                                    styleName == "boundary only" ||
                                    styleName == "outline only"))
                                {
                                    borderOnlyItem = styleItem;
                                }

                                // Priority 1.5: ALL CODES style for corridor sources
                                if (allCodesItem == null && (
                                    styleName == "all codes 1-1000" ||
                                    styleName == "all codes" ||
                                    styleName == "1. all codes 1-1000" ||
                                    styleName.Contains("all codes") && styleName.Contains("1000")))
                                {
                                    allCodesItem = styleItem;
                                }

                                // Priority 2: Type-specific styles
                                if (topPriorityItem == null && (styleName.Contains("top") || styleName.Contains("road") || styleName.Contains("pave")))
                                {
                                    topPriorityItem = styleItem;
                                }
                                if (datumPriorityItem == null && (styleName.Contains("datum") || styleName.Contains("subgrade") || styleName.Contains("formation")))
                                {
                                    datumPriorityItem = styleItem;
                                }
                            }
                        }

                        // Try to load CodeSet styles for corridor surfaces (preferred for corridor sources)
                        try
                        {
                            var codeSetStyles = A.Cdoc.Styles.CodeSetStyles;
                            foreach (ObjectId styleId in codeSetStyles)
                            {
                                if (tr.GetObject(styleId, OpenMode.ForRead) is CodeSetStyle style)
                                {
                                    var styleItem = new StyleItem($"[CodeSet] {style.Name}", styleId);
                                    cmbTopSurfaceStyle.Items.Add(styleItem);
                                    cmbDatumSurfaceStyle.Items.Add(styleItem);

                                    string styleName = style.Name.ToLower();

                                    // Priority for All Codes style in CodeSet
                                    if (allCodesItem == null && (
                                        styleName == "all codes 1-1000" ||
                                        styleName == "1. all codes 1-1000" ||
                                        styleName == "all codes" ||
                                        styleName.Contains("all codes") && styleName.Contains("1000")))
                                    {
                                        allCodesItem = styleItem;
                                        A.Ed.WriteMessage($"\n✅ Tìm thấy CodeSet style: {style.Name}");
                                    }
                                }
                            }
                        }
                        catch (System.Exception ex)
                        {
                            A.Ed.WriteMessage($"\nKhông thể load CodeSet styles: {ex.Message}");
                        }

                        // Set priority items for Top Surface
                        // BORDER ONLY style is now the primary choice for corridor surfaces
                        if (borderOnlyItem != null)
                        {
                            cmbTopSurfaceStyle.SelectedItem = borderOnlyItem;
                            TopSurfaceStyleId = borderOnlyItem.StyleId;
                            A.Ed.WriteMessage($"\n✅ Top Surface: Sử dụng style {borderOnlyItem.Name}");
                        }
                        else if (allCodesItem != null)
                        {
                            cmbTopSurfaceStyle.SelectedItem = allCodesItem;
                            TopSurfaceStyleId = allCodesItem.StyleId;
                            A.Ed.WriteMessage($"\n✅ Top Surface: Sử dụng corridor style (fallback) {allCodesItem.Name}");
                        }
                        else if (topPriorityItem != null)
                        {
                            cmbTopSurfaceStyle.SelectedItem = topPriorityItem;
                            TopSurfaceStyleId = topPriorityItem.StyleId;
                            A.Ed.WriteMessage($"\n⚠️ Top Surface: Sử dụng style {topPriorityItem.Name} (không tìm thấy BORDER ONLY hoặc All Codes)");
                        }
                        else
                        {
                            cmbTopSurfaceStyle.SelectedIndex = 0;
                            A.Ed.WriteMessage($"\n⚠️ Top Surface: Sử dụng style mặc định");
                        }

                        // Set priority items for Datum Surface
                        // BORDER ONLY style is now the primary choice for corridor surfaces
                        if (borderOnlyItem != null)
                        {
                            cmbDatumSurfaceStyle.SelectedItem = borderOnlyItem;
                            DatumSurfaceStyleId = borderOnlyItem.StyleId;
                            A.Ed.WriteMessage($"\n✅ Datum Surface: Sử dụng style {borderOnlyItem.Name}");
                        }
                        else if (allCodesItem != null)
                        {
                            cmbDatumSurfaceStyle.SelectedItem = allCodesItem;
                            DatumSurfaceStyleId = allCodesItem.StyleId;
                            A.Ed.WriteMessage($"\n✅ Datum Surface: Sử dụng corridor style (fallback) {allCodesItem.Name}");
                        }
                        else if (datumPriorityItem != null)
                        {
                            cmbDatumSurfaceStyle.SelectedItem = datumPriorityItem;
                            DatumSurfaceStyleId = datumPriorityItem.StyleId;
                            A.Ed.WriteMessage($"\n⚠️ Datum Surface: Sử dụng style {datumPriorityItem.Name} (không tìm thấy BORDER ONLY hoặc All Codes)");
                        }
                        else
                        {
                            cmbDatumSurfaceStyle.SelectedIndex = 0;
                            A.Ed.WriteMessage($"\n⚠️ Datum Surface: Sử dụng style mặc định");
                        }

                        tr.Commit();
                    }
                    catch (System.Exception ex)
                    {
                        tr.Abort();
                        throw new System.Exception($"Lỗi trong transaction load styles: {ex.Message}", ex);
                    }
                }
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\nLỗi khi tải surface styles: {ex.Message}");
            }
        }

    }
}
