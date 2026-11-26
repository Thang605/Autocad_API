// (C) Copyright 2026 by T27
//
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;

using AcadSurface = Autodesk.AutoCAD.DatabaseServices.Surface;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using DrawingColor = System.Drawing.Color;

namespace Civil3DCsharp
{
    public partial class CapNhatMauVaPropertySetForm
    {
        private sealed class LayerEntityPropertyHints
        {
            public string SubassemblyName { get; set; } = "";
            public string ShapeCode { get; set; } = "";
            public string LinkCode { get; set; } = "";
            public string BimCauKien { get; set; } = "";
            public string BimVatLieu { get; set; } = "";
            public bool ScannedSolid { get; set; }
            public bool ScannedNonSolid { get; set; }
        }

        private void LoadDataFromDrawing()
        {
            _allLayerRows.Clear();

            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var db = doc.Database;

            string foundProjectTitle = "";
            string foundLocation = "";
            var hintsByLayer = new Dictionary<string, LayerEntityPropertyHints>(StringComparer.OrdinalIgnoreCase);

            using (var tr = db.TransactionManager.StartTransaction())
            {
                var solidCountByLayer = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var surfaceCountByLayer = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var pdefCache = new Dictionary<ObjectId, (string DefName, List<(string normName, string rawName)> Props)>();
                bool hasAnyPropSetDefs = false;
                try
                {
                    hasAnyPropSetDefs = new DictionaryPropertySetDefinitions(db).Records.Count > 0;
                }
                catch { }

                var solidRx = RXClass.GetClass(typeof(Solid3d));
                var bodyRx = RXClass.GetClass(typeof(Body));
                var civSurfRx = RXClass.GetClass(typeof(CivSurface));
                var acadSurfRx = RXClass.GetClass(typeof(AcadSurface));

                try
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    foreach (ObjectId entId in ms)
                    {
                        if (!entId.IsValid || entId.IsErased) continue;
                        var rxClass = entId.ObjectClass;
                        bool isSolid = rxClass.IsDerivedFrom(solidRx);
                        bool isBody = rxClass.IsDerivedFrom(bodyRx);
                        bool isSurf = rxClass.IsDerivedFrom(civSurfRx) || rxClass.IsDerivedFrom(acadSurfRx);
                        if (!isSolid && !isBody && !isSurf) continue;

                        if (tr.GetObject(entId, OpenMode.ForRead) is not Entity ent) continue;
                        string lay = ent.Layer;
                        if (isSolid)
                            solidCountByLayer[lay] = solidCountByLayer.TryGetValue(lay, out int sc) ? sc + 1 : 1;
                        else
                            surfaceCountByLayer[lay] = surfaceCountByLayer.TryGetValue(lay, out int sfc) ? sfc + 1 : 1;

                        if (!hasAnyPropSetDefs) continue;

                        if (!hintsByLayer.TryGetValue(lay, out var hint))
                        {
                            hint = new LayerEntityPropertyHints();
                            hintsByLayer[lay] = hint;
                        }

                        bool needProject = string.IsNullOrEmpty(foundProjectTitle) || string.IsNullOrEmpty(foundLocation);
                        bool needScanLayer = isSolid ? !hint.ScannedSolid : !hint.ScannedNonSolid;
                        if (needScanLayer || needProject)
                        {
                            ReadEntityPropertyHints(tr, ent, isSolid, pdefCache, hint, ref foundProjectTitle, ref foundLocation);
                            if (isSolid) hint.ScannedSolid = true;
                            else hint.ScannedNonSolid = true;
                        }
                    }
                }
                catch { }

                var layTable = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                var layerRecords = new List<LayerTableRecord>();
                var allLayerNames = new List<string>();
                foreach (ObjectId layId in layTable)
                {
                    var ltr = (LayerTableRecord)tr.GetObject(layId, OpenMode.ForRead);
                    layerRecords.Add(ltr);
                    allLayerNames.Add(ltr.Name);
                }

                foreach (var ltr in layerRecords)
                {
                    string name = ltr.Name;

                    var acadColor = ltr.Color;
                    DrawingColor drawCol = DrawingColor.FromArgb(acadColor.ColorValue.R, acadColor.ColorValue.G, acadColor.ColorValue.B);
                    string colDesc = acadColor.IsByAci ? $"ACI {acadColor.ColorIndex}" : $"RGB({drawCol.R},{drawCol.G},{drawCol.B})";

                    string linetypeName = "Continuous";
                    try
                    {
                        if (tr.GetObject(ltr.LinetypeObjectId, OpenMode.ForRead) is LinetypeTableRecord ltObj)
                            linetypeName = ltObj.Name;
                    }
                    catch { }

                    int solidCount = solidCountByLayer.TryGetValue(name, out int sCnt) ? sCnt : 0;
                    int surfaceCount = surfaceCountByLayer.TryGetValue(name, out int sfCnt) ? sfCnt : 0;
                    var parsedInfo = ParseLayerName(name, allLayerNames);
                    hintsByLayer.TryGetValue(name, out var hint);

                    bool isPlainLayerName = !name.Contains('_') && !name.Contains('-');

                    string cauKien = !string.IsNullOrWhiteSpace(hint?.SubassemblyName)
                        ? hint!.SubassemblyName
                        : (isPlainLayerName && !string.IsNullOrWhiteSpace(hint?.BimCauKien)
                            ? hint!.BimCauKien
                            : parsedInfo.CauKien);

                    string vatLieu;
                    double beDay = parsedInfo.HasThicknessDeclared ? parsedInfo.BeDay : 0.0;

                    string corridorCode = !string.IsNullOrWhiteSpace(hint?.ShapeCode)
                        ? hint!.ShapeCode
                        : (hint?.LinkCode ?? "");

                    if (!string.IsNullOrWhiteSpace(corridorCode))
                    {
                        SplitCodeAndThickness(corridorCode, out string cleanCode, out double codeThk, out bool hasCodeThk);
                        vatLieu = cleanCode;
                        if (hasCodeThk) beDay = codeThk;
                    }
                    else if (isPlainLayerName && !string.IsNullOrWhiteSpace(hint?.BimVatLieu))
                    {
                        vatLieu = hint!.BimVatLieu;
                    }
                    else
                    {
                        vatLieu = parsedInfo.VatLieu;
                    }

                    if (IsEarthShoulderOrSlopeComponent(cauKien))
                    {
                        vatLieu = "Đất nền";
                    }

                    string doChat = ExtractDoChat(vatLieu);
                    if (string.IsNullOrEmpty(doChat)) doChat = ExtractDoChat(name);
                    if (string.IsNullOrEmpty(doChat)) doChat = ExtractDoChat(cauKien);

                    string defaultCategory = string.IsNullOrWhiteSpace(_lastHangMuc)
                        ? CapNhatMauVaPropertySetCmd.DefaultCategoryName
                        : _lastHangMuc;

                    var rowModel = new LayerBimRowModel
                    {
                        LayerName = name,
                        SolidCount = solidCount,
                        SurfaceCount = surfaceCount,
                        CurrentColor = drawCol,
                        CurrentColorDesc = colDesc,
                        CurrentDescription = ltr.Description ?? "",
                        Linetype = linetypeName,
                        IsLocked = ltr.IsLocked,
                        IsFrozen = ltr.IsFrozen,
                        IsOff = ltr.IsOff,
                        IsSelected = (solidCount + surfaceCount) > 0,
                        CauKien = cauKien,
                        VatLieu = vatLieu,
                        DoChat = doChat,
                        BeDay = beDay,
                        HangMuc = defaultCategory
                    };

                    if (_savedLayerStates.TryGetValue(name, out var saved))
                    {
                        if (!string.IsNullOrEmpty(saved.PresetCode)) rowModel.SelectedPresetCode = saved.PresetCode;
                        if (!string.IsNullOrEmpty(saved.CauKien)) rowModel.CauKien = saved.CauKien;
                        if (!string.IsNullOrEmpty(saved.VatLieu)) rowModel.VatLieu = saved.VatLieu;
                        if (!string.IsNullOrEmpty(saved.DoChat)) rowModel.DoChat = saved.DoChat;
                        if (saved.BeDay.HasValue) rowModel.BeDay = saved.BeDay;
                        if (!string.IsNullOrEmpty(saved.HangMuc)) rowModel.HangMuc = saved.HangMuc;
                        rowModel.NewR = saved.R;
                        rowModel.NewG = saved.G;
                        rowModel.NewB = saved.B;
                        rowModel.IsSelected = saved.IsSelected;

                        if (!rowModel.NewColor.HasValue && rowModel.SelectedPresetCode != "CUSTOM")
                        {
                            ApplyComponentOrMaterialColor(rowModel);
                        }
                    }
                    else
                    {
                        ApplyComponentOrMaterialColor(rowModel);
                    }

                    _allLayerRows.Add(rowModel);
                }
                tr.Commit();
            }

            if (string.IsNullOrWhiteSpace(_lastTenCongTrinh) && !string.IsNullOrWhiteSpace(foundProjectTitle))
                _lastTenCongTrinh = foundProjectTitle;
            if (string.IsNullOrWhiteSpace(_lastViTri) && !string.IsNullOrWhiteSpace(foundLocation))
                _lastViTri = foundLocation;

            _allLayerRows = _allLayerRows.OrderBy(x => x.LayerName).ToList();
            PopulateVatLieuDropdownItems();
        }

        private static void ReadEntityPropertyHints(
            Transaction tr,
            Entity ent,
            bool isSolid,
            Dictionary<ObjectId, (string DefName, List<(string normName, string rawName)> Props)> pdefCache,
            LayerEntityPropertyHints hint,
            ref string projectTitle,
            ref string location)
        {
            try
            {
                var propSetIds = PropertyDataServices.GetPropertySets(ent);
                if (propSetIds == null || propSetIds.Count == 0) return;

                string entSubassembly = "";
                string entShapeCode = "";
                string entLinkCode = "";
                string entCorridorCode = "";
                bool entHasShapeIndex = false;
                string entBimCauKien = "";
                string entBimVatLieu = "";

                foreach (ObjectId psId in propSetIds)
                {
                    if (tr.GetObject(psId, OpenMode.ForRead) is not PropertySet ps) continue;
                    ObjectId defId = ps.PropertySetDefinition;

                    if (!pdefCache.TryGetValue(defId, out var cachedDef))
                    {
                        string dName = "";
                        var props = new List<(string, string)>();
                        if (tr.GetObject(defId, OpenMode.ForRead) is PropertySetDefinition def)
                        {
                            dName = def.Name ?? "";
                            foreach (PropertyDefinition pd in def.Definitions)
                            {
                                props.Add((CapNhatMauVaPropertySetCmd.NormalizePropertyName(pd.Name), pd.Name));
                            }
                        }
                        cachedDef = (dName, props);
                        pdefCache[defId] = cachedDef;
                    }

                    bool isLinkSet = cachedDef.DefName.IndexOf("link", StringComparison.OrdinalIgnoreCase) >= 0;

                    foreach (var (norm, rawName) in cachedDef.Props)
                    {
                        if (norm != "subassemblyname" && norm != "subassembly" && norm != "componentname" &&
                            norm != "shapeindex" &&
                            norm != "shapecode" && norm != "codeshape" &&
                            norm != "linkcode" && norm != "codelink" &&
                            norm != "codename" && norm != "code" &&
                            norm != "tencaukien" && norm != "caukien" &&
                            norm != "loaivatlieu" && norm != "vatlieu" &&
                            norm != "tencongtrinh" && norm != "tenduan" && norm != "congtrinh" &&
                            norm != "vitri" && norm != "diadiem")
                        {
                            continue;
                        }

                        int pId = ps.PropertyNameToId(rawName);
                        if (pId < 0) continue;
                        string strVal = ps.GetAt(pId)?.ToString()?.Trim() ?? "";
                        if (string.IsNullOrEmpty(strVal)) continue;

                        if (norm == "subassemblyname" || norm == "subassembly" || norm == "componentname")
                        {
                            if (string.IsNullOrEmpty(entSubassembly)) entSubassembly = strVal;
                        }
                        else if (norm == "shapeindex")
                        {
                            entHasShapeIndex = true;
                        }
                        else if (norm == "shapecode" || norm == "codeshape")
                        {
                            if (string.IsNullOrEmpty(entShapeCode)) entShapeCode = strVal;
                        }
                        else if (norm == "linkcode" || norm == "codelink")
                        {
                            if (string.IsNullOrEmpty(entLinkCode)) entLinkCode = strVal;
                        }
                        else if (norm == "codename" || norm == "code")
                        {
                            if (isLinkSet)
                            {
                                if (string.IsNullOrEmpty(entLinkCode)) entLinkCode = strVal;
                            }
                            else if (string.IsNullOrEmpty(entCorridorCode))
                            {
                                entCorridorCode = strVal;
                            }
                        }
                        else if (norm == "tencaukien" || norm == "caukien")
                        {
                            if (string.IsNullOrEmpty(entBimCauKien)) entBimCauKien = strVal;
                        }
                        else if (norm == "loaivatlieu" || norm == "vatlieu")
                        {
                            if (string.IsNullOrEmpty(entBimVatLieu)) entBimVatLieu = strVal;
                        }
                        else if ((norm == "tencongtrinh" || norm == "tenduan" || norm == "congtrinh") && string.IsNullOrEmpty(projectTitle))
                        {
                            projectTitle = strVal;
                        }
                        else if ((norm == "vitri" || norm == "diadiem") && string.IsNullOrEmpty(location))
                        {
                            location = strVal;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(entCorridorCode))
                {
                    if (isSolid || entHasShapeIndex)
                    {
                        if (string.IsNullOrEmpty(entShapeCode)) entShapeCode = entCorridorCode;
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(entLinkCode)) entLinkCode = entCorridorCode;
                    }
                }

                if (string.IsNullOrEmpty(hint.SubassemblyName) && !string.IsNullOrEmpty(entSubassembly))
                    hint.SubassemblyName = entSubassembly;
                if (string.IsNullOrEmpty(hint.ShapeCode) && !string.IsNullOrEmpty(entShapeCode))
                    hint.ShapeCode = entShapeCode;
                if (string.IsNullOrEmpty(hint.LinkCode) && !string.IsNullOrEmpty(entLinkCode))
                    hint.LinkCode = entLinkCode;
                if (string.IsNullOrEmpty(hint.BimCauKien) && !string.IsNullOrEmpty(entBimCauKien))
                    hint.BimCauKien = entBimCauKien;
                if (string.IsNullOrEmpty(hint.BimVatLieu) && !string.IsNullOrEmpty(entBimVatLieu))
                    hint.BimVatLieu = entBimVatLieu;
            }
            catch { }
        }

        /// <summary>
        /// Nhận diện màu sắc theo Tên cấu kiện (CauKien) hoặc Loại vật liệu (VatLieu) qua BimPresetManager.FindPresetByComponentOrMaterial.
        /// </summary>
        private bool ApplyComponentOrMaterialColor(LayerBimRowModel model)
        {
            if (string.IsNullOrWhiteSpace(model.CauKien) && string.IsNullOrWhiteSpace(model.VatLieu)) return false;

            var matched = BimPresetManager.FindPresetByComponentOrMaterial(model.CauKien, model.VatLieu, _presets);
            if (matched == null) return false;

            model.SelectedPresetCode = matched.Code;
            model.NewR = matched.R;
            model.NewG = matched.G;
            model.NewB = matched.B;

            if (!string.IsNullOrWhiteSpace(model.VatLieu) &&
                (string.Equals(model.VatLieu.Trim(), matched.MaterialName, StringComparison.OrdinalIgnoreCase) ||
                 BimPresetManager.NormalizeCompact(model.VatLieu) == BimPresetManager.NormalizeCompact(matched.MaterialName)))
            {
                model.VatLieu = matched.MaterialName;
            }

            if (string.IsNullOrWhiteSpace(model.DoChat))
            {
                string doChat = ExtractDoChat(model.VatLieu);
                if (string.IsNullOrEmpty(doChat)) doChat = ExtractDoChat(model.CauKien);
                if (!string.IsNullOrEmpty(doChat))
                    model.DoChat = doChat;
            }
            return true;
        }

        private void PopulateVatLieuDropdownItems()
        {
            if (dgvLayers.Columns["colVatLieu"] is not DataGridViewComboBoxColumn colVatLieu) return;

            colVatLieu.Items.Clear();
            colVatLieu.Items.Add("");

            var seen = new HashSet<string>(StringComparer.Ordinal) { "" };

            foreach (var p in _presets)
            {
                if (!string.IsNullOrWhiteSpace(p.MaterialName) && seen.Add(p.MaterialName))
                    colVatLieu.Items.Add(p.MaterialName);
            }

            foreach (var r in _allLayerRows)
            {
                string mat = r.VatLieu ?? "";
                if (seen.Add(mat))
                    colVatLieu.Items.Add(mat);
            }
        }

        private void EnsureVatLieuComboItem(string value)
        {
            if (dgvLayers.Columns["colVatLieu"] is DataGridViewComboBoxColumn colVatLieu && !colVatLieu.Items.Contains(value))
            {
                colVatLieu.Items.Add(value);
            }
        }

        private void PopulateLayersGrid() => FilterLayersGrid();

        private void FilterLayersGrid()
        {
            _isUpdatingGrid = true;
            try
            {
                PopulateVatLieuDropdownItems();
                dgvLayers.Rows.Clear();

                bool hasAnyEntities = _allLayerRows.Any(x => x.TotalEntityCount > 0);
                bool onlyEntities = chkOnlyWithEntities.Checked && hasAnyEntities;
                string keyword = txtSearch.Text.Trim().ToLowerInvariant();

                var filtered = _allLayerRows.Where(x =>
                {
                    if (onlyEntities && x.TotalEntityCount == 0) return false;
                    if (string.IsNullOrEmpty(keyword)) return true;

                    return x.LayerName.ToLowerInvariant().Contains(keyword) ||
                           (x.CauKien ?? "").ToLowerInvariant().Contains(keyword) ||
                           (x.VatLieu ?? "").ToLowerInvariant().Contains(keyword) ||
                           (x.HangMuc ?? "").ToLowerInvariant().Contains(keyword);
                });

                foreach (var rowModel in filtered)
                {
                    int rIdx = dgvLayers.Rows.Add();
                    var row = dgvLayers.Rows[rIdx];
                    row.Tag = rowModel;

                    row.Cells["colCheck"].Value = rowModel.IsSelected;
                    row.Cells["colLayerName"].Value = rowModel.LayerName;
                    row.Cells["colLayerName"].ToolTipText =
                        $"Màu hiện tại: {rowModel.CurrentColorDesc}\nMô tả: {(string.IsNullOrEmpty(rowModel.CurrentDescription) ? "(trống)" : rowModel.CurrentDescription)}";

                    row.Cells["colSolidCount"].Value = FormatEntityCount(rowModel);
                    row.Cells["colSolidCount"].ToolTipText = $"Solid: {rowModel.SolidCount}, Surface: {rowModel.SurfaceCount} (Tổng: {rowModel.TotalEntityCount})";

                    row.Cells["colCauKien"].Value = rowModel.CauKien ?? "";
                    string vatLieuVal = rowModel.VatLieu ?? "";
                    EnsureVatLieuComboItem(vatLieuVal);
                    row.Cells["colVatLieu"].Value = vatLieuVal;
                    row.Cells["colDoChat"].Value = rowModel.DoChat ?? "";
                    row.Cells["colBeDay"].Value = rowModel.BeDayText;
                    row.Cells["colNewColorPreview"].Value = "";
                }

                UpdateSummary();
            }
            finally
            {
                _isUpdatingGrid = false;
            }
        }

        private static string FormatEntityCount(LayerBimRowModel m)
        {
            if (m.SolidCount > 0 && m.SurfaceCount > 0) return $"{m.SolidCount}S / {m.SurfaceCount}Sf";
            if (m.SolidCount > 0) return $"{m.SolidCount} Solid";
            if (m.SurfaceCount > 0) return $"{m.SurfaceCount} Surf";
            return "-";
        }

        private void UpdateSummary()
        {
            if (lblSummary == null || lblSummary.IsDisposed) return;

            int totalLayers = _allLayerRows.Count;
            int selectedLayers = _allLayerRows.Count(x => x.IsSelected);
            int selectedSolids = _allLayerRows.Where(x => x.IsSelected).Sum(x => x.SolidCount);
            int selectedSurfaces = _allLayerRows.Where(x => x.IsSelected).Sum(x => x.SurfaceCount);
            int matchedColor = _allLayerRows.Count(x => x.NewColor.HasValue);

            lblSummary.Text = $"Đã chọn {selectedLayers}/{totalLayers} Layer ({selectedSolids} Solid, {selectedSurfaces} Surface) | Có màu: {matchedColor}";
        }
    }
}
