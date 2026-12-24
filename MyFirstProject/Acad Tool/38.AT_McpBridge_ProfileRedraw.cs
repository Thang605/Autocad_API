// (C) Copyright 2026 by T27
// MCP Bridge — Xem trước kế hoạch vẽ / vẽ lại trắc dọc tuyến theo quy trình chuẩn (chỉ đọc, không dựng tạm trên DWG)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using Autodesk.Civil.Settings;
using Civil3D.Assistant;
using MyFirstProject.Commands.CT.ThongKeStyle;
using CivSurface = Autodesk.Civil.DatabaseServices.TinSurface;

namespace Civil3DCsharp;

public partial class AT_McpBridgeServer
{
    private static object PreviewProfileRedraw(Document doc, JsonElement root)
    {
        Database db = doc.Database;
        if (StyleRow.IsTemplate(doc.Name) || StyleRow.IsTemplate(db.Filename))
            throw new ArgumentException("Bản vẽ mẫu được bảo vệ; hãy mở bản sao làm việc trước khi vẽ lại trắc dọc.");

        using Transaction tr = db.TransactionManager.StartTransaction();
        CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
        if (db.Insunits != UnitsValue.Meters || cdoc.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits != DrawingUnitType.Meters)
            throw new ArgumentException("Quy trình trắc dọc yêu cầu đơn vị AutoCAD và Civil 3D đều là mét (Meters).");

        Alignment axis = RoadAlignment(db, tr, root, "alignment_handle");
        if (axis.StationEquations.Count != 0)
            throw new ArgumentException($"Tuyến '{axis.Name}' có phương trình lý trình (Station Equation); dừng để không lệch lý trình cọc.");

        var warnings = new List<string>();
        var space = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
        var dependents = CountProfileViewDependents(tr, space);

        var (viewMode, replaceView, viewName, locX, locY, layerRecord) =
            ValidateViewTarget(db, tr, axis, root, dependents, warnings);

        var st = cdoc.Styles;
        var (_, viewStyleName) = ResolveExactStyle(tr, st.ProfileViewStyles, GetStr(root, "view_style", ""), "ProfileView Style");
        var (bandSetId, bandSetName) = ResolveExactStyle(tr, st.ProfileViewBandSetStyles, GetStr(root, "band_set", ""), "ProfileView BandSet");
        var bandSet = (ProfileViewBandSetStyle)tr.GetObject(bandSetId, OpenMode.ForRead);

        SampleLineGroup? slg = ResolveOptionalSampleLineGroup(db, tr, axis, GetStr(root, "sample_line_group_handle", ""));
        var (egMode, egSummary, egName, egHandle, surfHandle, egStyleName, egLabelName) =
            ValidateEgSource(db, tr, cdoc, axis, root);
        var (fgMode, fgSummary, fgName, fgHandle, fgStyleName, fgLabelName, computedPvis) =
            ValidateFgSource(db, tr, cdoc, axis, root, egName, warnings);

        var bandDefinitions = BuildCombinedBandSetJson(tr, bandSet);
        var dataBands = ReadStringArray(root, "data_bands");
        JsonArray bandBindings = ProfileRedrawRules.ValidateBandBindings(fgMode, bandDefinitions, dataBands);
        foreach (var b in bandBindings.OfType<JsonObject>())
            b["use_sample_line_group"] = slg != null && b.Text("band_type") == "ProfileData";

        var previewRows = BuildRedrawPreviewRows(axis, egSummary, fgSummary, computedPvis, viewMode, replaceView,
            viewName, locX, locY, layerRecord.Name, viewStyleName, bandSetName, slg, bandBindings, warnings);

        tr.Commit();
        return new
        {
            status = "ok",
            kind = "profile_redraw",
            alignment_handle = axis.Handle.ToString(),
            alignment_name = axis.Name,
            eg_mode = egMode,
            eg_profile_handle = egHandle,
            surface_handle = surfHandle,
            eg_name = egName,
            eg_style = egStyleName,
            eg_label_set = egLabelName,
            fg_mode = fgMode,
            fg_profile_handle = fgHandle,
            fg_name = fgName,
            fg_style = fgStyleName,
            fg_label_set = fgLabelName,
            pvis = computedPvis,
            view_mode = viewMode,
            replace_view_handle = replaceView?.Handle.ToString() ?? "",
            allow_replace_with_dependents = GetBool(root, "allow_replace_with_dependents", false),
            view_name = viewName,
            location = new[] { locX, locY },
            layer = layerRecord.Name,
            view_style = viewStyleName,
            band_set = bandSetName,
            sample_line_group_handle = slg?.Handle.ToString() ?? "",
            data_bands = dataBands,
            band_bindings = bandBindings,
            warnings,
            preview_rows = previewRows,
            effect = BuildRedrawEffectSummary(axis.Name, viewMode, viewName, bandSetName, warnings)
        };
    }

    private static (string Mode, ProfileView? ReplaceView, string Name, double X, double Y, LayerTableRecord Layer)
        ValidateViewTarget(Database db, Transaction tr, Alignment axis, JsonElement root,
            Dictionary<ObjectId, (int Standard, int Custom)> dependents, List<string> warnings)
    {
        string mode = GetStr(root, "view_mode", "").Trim();
        if (mode is not ("create_new" or "recreate_existing" or "update_bindings"))
            throw new ArgumentException("view_mode phải là 'create_new', 'recreate_existing' hoặc 'update_bindings'.");

        ProfileView? oldView = null;
        string requestedName = GetStr(root, "view_name", "").Trim();
        string layerName = GetStr(root, "layer", "").Trim();
        double x, y;

        if (mode is "recreate_existing" or "update_bindings")
        {
            ObjectId pvId = ResolveHandleOrThrow(db, GetStr(root, "replace_view_handle", "").Trim());
            if (tr.GetObject(pvId, OpenMode.ForRead) is not ProfileView pv || pv.AlignmentId != axis.ObjectId)
                throw new ArgumentException("replace_view_handle không phải khung ProfileView thuộc tuyến đã chọn.");
            oldView = pv;
            if (string.IsNullOrWhiteSpace(requestedName)) requestedName = pv.Name;
            if (string.IsNullOrWhiteSpace(layerName)) layerName = pv.Layer;
            if (root.TryGetProperty("location", out var locEl) && locEl.ValueKind == JsonValueKind.Array)
                (x, y) = ParseRequiredPoint2D(root, "location");
            else (x, y) = (pv.Location.X, pv.Location.Y);

            dependents.TryGetValue(pv.ObjectId, out var dep);
            if (mode == "recreate_existing" && dep.Custom > 0)
            {
                if (!GetBool(root, "allow_replace_with_dependents", false))
                    throw new ArgumentException($"Khung '{pv.Name}' đang có {dep.Custom} nhãn/đối tượng chiếu tùy chỉnh. Dùng view_mode='update_bindings' để bảo toàn hoặc xác nhận allow_replace_with_dependents=true.");
                warnings.Add($"Tạo lại khung '{pv.Name}' sẽ xóa {dep.Custom} đối tượng phụ thuộc gắn vào khung cũ.");
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(requestedName)) throw new ArgumentException("Cần nhập view_name khi tạo khung mới.");
            (x, y) = ParseRequiredPoint2D(root, "location");
            if (string.IsNullOrWhiteSpace(layerName)) layerName = axis.Layer;
        }

        foreach (ObjectId pvId in axis.GetProfileViewIds())
        {
            if (pvId.IsNull || pvId.IsErased || (oldView != null && pvId == oldView.ObjectId)) continue;
            if (tr.GetObject(pvId, OpenMode.ForRead) is ProfileView other &&
                string.Equals(other.Name, requestedName, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Tên khung trắc dọc '{requestedName}' đã tồn tại trên tuyến '{axis.Name}'.");
        }

        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        if (!lt.Has(layerName) || tr.GetObject(lt[layerName], OpenMode.ForRead) is not LayerTableRecord ltr ||
            ltr.IsDependent || ltr.IsLocked || ltr.IsFrozen || ltr.IsOff)
            throw new ArgumentException($"Layer '{layerName}' không tồn tại hoặc đang bị khóa/tắt/đóng băng.");

        return (mode, oldView, requestedName, x, y, ltr);
    }

    private static (string Mode, string Summary, string Name, string Handle, string SurfHandle, string Style, string LabelSet)
        ValidateEgSource(Database db, Transaction tr, CivilDocument cdoc, Alignment axis, JsonElement root)
    {
        string mode = GetStr(root, "eg_mode", "").Trim();
        if (mode == "use_existing")
        {
            ObjectId pId = ResolveHandleOrThrow(db, GetStr(root, "eg_profile_handle", "").Trim());
            if (tr.GetObject(pId, OpenMode.ForRead) is not Profile eg || eg.AlignmentId != axis.ObjectId)
                throw new ArgumentException("eg_profile_handle không thuộc tuyến đã chọn.");
            return (mode, $"Giữ '{eg.Name}' ({eg.Handle})", eg.Name, eg.Handle.ToString(), "", SafeGet(() => eg.StyleName, ""), "");
        }
        if (mode != "create_from_surface")
            throw new ArgumentException("eg_mode phải là 'use_existing' hoặc 'create_from_surface'.");

        ObjectId sId = ResolveHandleOrThrow(db, GetStr(root, "surface_handle", "").Trim());
        if (tr.GetObject(sId, OpenMode.ForRead) is not CivSurface surf)
            throw new ArgumentException("surface_handle không phải mặt TIN Surface hợp lệ.");
        VerifySurfaceCoversAlignment(axis, surf);

        string egName = GetStr(root, "eg_name", "").Trim();
        if (string.IsNullOrWhiteSpace(egName)) egName = $"{surf.Name}-{axis.Name}";
        var (_, styleName) = ResolveExactStyle(tr, cdoc.Styles.ProfileStyles, GetStr(root, "eg_style", ""), "EG Profile Style");
        var (_, labelName) = ResolveExactStyle(tr, cdoc.Styles.LabelSetStyles.ProfileLabelSetStyles, GetStr(root, "eg_label_set", ""), "EG Profile LabelSet");

        string existingHandle = "";
        foreach (ObjectId pId in axis.GetProfileIds())
        {
            if (pId.IsNull || pId.IsErased || tr.GetObject(pId, OpenMode.ForRead) is not Profile ex ||
                !string.Equals(ex.Name, egName, StringComparison.OrdinalIgnoreCase)) continue;
            if (ex.ProfileType != ProfileType.EG || ex.IsReferenceObject || ex.DataSourceId != surf.ObjectId)
                throw new ArgumentException($"Tên Profile '{egName}' đã tồn tại trên tuyến với nguồn khác; không ghi đè.");
            existingHandle = ex.Handle.ToString();
        }
        string actionText = existingHandle.Length > 0 ? $"Cập nhật EG động '{egName}' từ '{surf.Name}'" : $"Tạo EG động '{egName}' từ '{surf.Name}'";
        return (mode, $"{actionText} ({styleName})", egName, existingHandle, surf.Handle.ToString(), styleName, labelName);
    }

    private static (string Mode, string Summary, string Name, string Handle, string Style, string LabelSet, JsonArray? Pvis)
        ValidateFgSource(Database db, Transaction tr, CivilDocument cdoc, Alignment axis, JsonElement root, string egName, List<string> warnings)
    {
        string mode = GetStr(root, "fg_mode", "").Trim();
        if (mode == "none") return (mode, "Không có đường đỏ (trắc dọc khảo sát tự nhiên)", "", "", "", "", null);

        var curves = ExtractHorizontalCurvesJson(axis);
        if (mode == "use_existing")
        {
            ObjectId pId = ResolveHandleOrThrow(db, GetStr(root, "fg_profile_handle", "").Trim());
            if (tr.GetObject(pId, OpenMode.ForRead) is not Profile fg || fg.AlignmentId != axis.ObjectId)
                throw new ArgumentException("fg_profile_handle không thuộc tuyến đã chọn.");
            if (fg.PVIs.Count >= 2 && fg.PVIs.Count <= 2000)
            {
                var curPvis = ReadProfilePvisAsJson(fg);
                foreach (var w in ProfileRedrawRules.AuditHorizontalCoordination(curPvis, curves).Warnings)
                    warnings.Add(w?.GetValue<string>() ?? "");
            }
            return (mode, $"Giữ nguyên '{fg.Name}' ({fg.PVIs.Count} PVI)", fg.Name, fg.Handle.ToString(), SafeGet(() => fg.StyleName, ""), "", null);
        }

        if (mode is not ("create_layout" or "redraw_pvis"))
            throw new ArgumentException("fg_mode phải là 'none', 'use_existing', 'create_layout' hoặc 'redraw_pvis'.");
        if (!root.TryGetProperty("pvis", out var pvisEl) || JsonNode.Parse(pvisEl.GetRawText()) is not JsonArray rawPvis)
            throw new ArgumentException("Cần truyền danh sách pvis [{station, elevation, curve_length}] khi tạo hoặc vẽ lại đường đỏ.");

        JsonArray computed = ProfileRedrawRules.ValidateAndComputePvis(rawPvis, axis.StartingStation, axis.EndingStation);
        foreach (var w in ProfileRedrawRules.AuditHorizontalCoordination(computed, curves).Warnings)
            warnings.Add(w?.GetValue<string>() ?? "");

        if (mode == "create_layout")
        {
            string fgName = GetStr(root, "fg_name", "").Trim();
            if (string.IsNullOrWhiteSpace(fgName)) throw new ArgumentException("Cần nhập fg_name khi tạo đường đỏ mới.");
            if (string.Equals(fgName, egName, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Tên đường đỏ không được trùng tên đường tự nhiên.");
            foreach (ObjectId pId in axis.GetProfileIds())
                if (!pId.IsNull && !pId.IsErased && tr.GetObject(pId, OpenMode.ForRead) is Profile ex &&
                    string.Equals(ex.Name, fgName, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException($"Profile '{fgName}' đã tồn tại trên tuyến '{axis.Name}'.");
            var (_, stName) = ResolveExactStyle(tr, cdoc.Styles.ProfileStyles, GetStr(root, "fg_style", ""), "FG Profile Style");
            var (_, lbName) = ResolveExactStyle(tr, cdoc.Styles.LabelSetStyles.ProfileLabelSetStyles, GetStr(root, "fg_label_set", ""), "FG Profile LabelSet");
            return (mode, $"Tạo mới '{fgName}' ({computed.Count} PVI, {stName})", fgName, "", stName, lbName, computed);
        }

        ObjectId fgId = ResolveHandleOrThrow(db, GetStr(root, "fg_profile_handle", "").Trim());
        if (tr.GetObject(fgId, OpenMode.ForRead) is not Profile targetFg || targetFg.AlignmentId != axis.ObjectId)
            throw new ArgumentException("fg_profile_handle không thuộc tuyến đã chọn.");
        if (targetFg.ProfileType != ProfileType.FG || targetFg.IsReferenceObject)
            throw new ArgumentException("Chỉ vẽ lại PVI trên Profile thiết kế FG cục bộ; không sửa Data Reference.");

        string reqStyle = GetStr(root, "fg_style", "").Trim();
        string styleFinal = string.IsNullOrWhiteSpace(reqStyle)
            ? SafeGet(() => targetFg.StyleName, "")
            : ResolveExactStyle(tr, cdoc.Styles.ProfileStyles, reqStyle, "FG Profile Style").Name;
        if (HasDependentCorridor(tr, cdoc, targetFg.ObjectId))
            warnings.Add($"Corridor đang tham chiếu đường đỏ '{targetFg.Name}'; sau khi duyệt cần kiểm tra và Rebuild Corridor riêng.");

        return (mode, $"Vẽ lại '{targetFg.Name}' ({targetFg.PVIs.Count} → {computed.Count} PVI, {styleFinal})",
            targetFg.Name, targetFg.Handle.ToString(), styleFinal, GetStr(root, "fg_label_set", "").Trim(), computed);
    }

    private static List<string[]> BuildRedrawPreviewRows(
        Alignment axis, string egSummary, string fgSummary, JsonArray? pvis, string viewMode, ProfileView? oldView,
        string viewName, double x, double y, string layer, string viewStyle, string bandSet,
        SampleLineGroup? slg, JsonArray bands, List<string> warnings)
    {
        List<string[]> rows =
        [
            ["Tuyến", $"{axis.Name} ({axis.Handle})", $"{axis.StartingStation:F3} → {axis.EndingStation:F3} m", $"Dài {axis.Length:F3} m"],
            ["Đường tự nhiên", "EG", egSummary, $"Layer {layer}"],
            ["Đường đỏ", "FG", fgSummary, pvis == null ? "Giữ nguyên" : $"{pvis.Count} đỉnh PVI"]
        ];
        if (pvis != null)
        {
            foreach (var p in pvis.OfType<JsonObject>())
                rows.Add(["PVI", $"Km {p["station"]!.GetValue<double>():F3}",
                    $"Z = {p["elevation"]!.GetValue<double>():F3} m",
                    $"L = {p["curve_length"]!.GetValue<double>():F1} m | Dốc {p["grade_in_pct"]!.GetValue<double>():F2}% → {p["grade_out_pct"]!.GetValue<double>():F2}%"]);
        }
        string viewBefore = oldView == null ? $"Tạo mới tại [{x:F2}, {y:F2}]"
            : $"{(viewMode == "recreate_existing" ? "Tạo lại thay" : "Cập nhật")} {oldView.Name} ({oldView.Handle}) tại [{x:F2}, {y:F2}]";
        rows.Add(["Khung trắc dọc", viewName, viewBefore, $"{viewStyle} | {bandSet}"]);
        foreach (var b in bands.OfType<JsonObject>())
        {
            string src = b.Text("pair").Length > 0 ? b.Text("pair") : (b.Text("profile1_role").Length > 0 ? b.Text("profile1_role") : "Theo tuyến");
            if (slg != null && b["use_sample_line_group"]?.GetValue<bool>() == true) src += $" + Cọc {slg.Name}";
            rows.Add([$"Bảng {b.Text("side")}", b.Text("band_style"), b.Text("band_type"), src]);
        }
        foreach (string w in warnings) rows.Add(["Lưu ý", "Kiểm tra quy trình", "Cần lưu ý", w]);
        return rows;
    }

    private static string BuildRedrawEffectSummary(string axisName, string viewMode, string viewName, string bandSet, List<string> warnings)
    {
        string action = viewMode switch
        {
            "create_new" => $"Tạo mới khung trắc dọc '{viewName}'",
            "recreate_existing" => $"Vẽ lại khung trắc dọc '{viewName}' kèm bộ bảng '{bandSet}' ngay khi tạo",
            _ => $"Cập nhật hiển thị và liên kết bộ bảng '{bandSet}' cho khung '{viewName}'"
        };
        return warnings.Count == 0
            ? $"{action} trên tuyến '{axisName}'."
            : $"{action} trên tuyến '{axisName}'. Lưu ý: {string.Join(" ", warnings)}";
    }
}
