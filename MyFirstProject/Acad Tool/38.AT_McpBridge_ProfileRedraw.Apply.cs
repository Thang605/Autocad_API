// (C) Copyright 2026 by T27
// MCP Bridge — Áp dụng nguyên tử & đọc lại hậu kiểm độc lập cho quy trình vẽ / vẽ lại trắc dọc tuyến
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using Civil3D.Assistant;
using MyFirstProject.Shared.Mcp;
using CivSurface = Autodesk.Civil.DatabaseServices.TinSurface;

namespace Civil3DCsharp;

public partial class AT_McpBridgeServer
{
    private static object ApplyProfileRedraw(Document doc, JsonElement root)
    {
        if (GetBool(root, "dry_run", false) || string.IsNullOrWhiteSpace(GetStr(root, "expected_document_id", "")) ||
            GetNullableLong(root, "expected_revision") == null || string.IsNullOrWhiteSpace(GetStr(root, "operation_id", "")))
            throw new McpHttpException(400, "missing_write_binding", "Cần kế hoạch đã duyệt và mã thao tác.", new() { ["nothing_ran"] = true });

        try { _ = PreviewProfileRedraw(doc, root); }
        catch (ArgumentException ex)
        {
            throw new McpHttpException(400, "invalid_profile_redraw_plan", ex.Message, new() { ["nothing_ran"] = true });
        }

        Database db = doc.Database;
        ObjectId egId, fgId = ObjectId.Null, viewId;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            Alignment axis = RoadAlignment(db, tr, root, "alignment_handle");
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            string layerName = GetStr(root, "layer", "").Trim();
            if (string.IsNullOrWhiteSpace(layerName)) layerName = axis.Layer;
            ObjectId layerId = lt[layerName];

            egId = ApplyEgStep(db, tr, cdoc, axis, layerId, root);
            string fgMode = GetStr(root, "fg_mode", "").Trim();
            if (fgMode != "none")
                fgId = ApplyFgStep(db, tr, cdoc, axis, layerId, fgMode, root);

            SampleLineGroup? slg = ResolveOptionalSampleLineGroup(db, tr, axis, GetStr(root, "sample_line_group_handle", ""));
            viewId = ApplyProfileViewStep(db, tr, cdoc, axis, layerId, egId, fgId, fgMode, slg, root);
            tr.Commit();
        }
        try { doc.Editor.Regen(); } catch { }

        using Transaction rbTr = db.TransactionManager.StartTransaction();
        var view = (ProfileView)rbTr.GetObject(viewId, OpenMode.ForRead);
        var eg = (Profile)rbTr.GetObject(egId, OpenMode.ForRead);
        var fg = fgId.IsNull ? null : (Profile)rbTr.GetObject(fgId, OpenMode.ForRead);
        object res = new
        {
            status = "success", view_handle = view.Handle.ToString(),
            eg_handle = eg.Handle.ToString(), fg_handle = fg?.Handle.ToString() ?? "", undo_recorded = true
        };
        rbTr.Commit();
        return res;
    }

    private static ObjectId ApplyEgStep(Database db, Transaction tr, CivilDocument cdoc, Alignment axis, ObjectId layerId, JsonElement root)
    {
        if (GetStr(root, "eg_mode", "").Trim() == "use_existing")
            return ResolveHandleOrThrow(db, GetStr(root, "eg_profile_handle", "").Trim());

        ObjectId surfId = ResolveHandleOrThrow(db, GetStr(root, "surface_handle", "").Trim());
        var surf = (CivSurface)tr.GetObject(surfId, OpenMode.ForRead);
        string egName = GetStr(root, "eg_name", "").Trim();
        if (string.IsNullOrWhiteSpace(egName)) egName = $"{surf.Name}-{axis.Name}";
        ObjectId styleId = ResolveExactStyle(tr, cdoc.Styles.ProfileStyles, GetStr(root, "eg_style", ""), "EG Profile Style").Id;
        ObjectId labelId = ResolveExactStyle(tr, cdoc.Styles.LabelSetStyles.ProfileLabelSetStyles, GetStr(root, "eg_label_set", ""), "EG LabelSet").Id;

        foreach (ObjectId pId in axis.GetProfileIds())
        {
            if (pId.IsNull || pId.IsErased || tr.GetObject(pId, OpenMode.ForRead) is not Profile ex ||
                !string.Equals(ex.Name, egName, StringComparison.OrdinalIgnoreCase)) continue;
            ex.UpgradeOpen();
            ex.StyleId = styleId;
            ex.LayerId = layerId;
            ex.UpdateMode = ProfileUpdateType.Dynamic;
            return ex.ObjectId;
        }
        return Profile.CreateFromSurface(egName, axis.ObjectId, surfId, layerId, styleId, labelId);
    }

    private static ObjectId ApplyFgStep(
        Database db, Transaction tr, CivilDocument cdoc, Alignment axis, ObjectId layerId, string fgMode, JsonElement root)
    {
        if (fgMode == "use_existing")
            return ResolveHandleOrThrow(db, GetStr(root, "fg_profile_handle", "").Trim());

        var pvis = ProfileRedrawRules.ValidateAndComputePvis(
            JsonNode.Parse(root.GetProperty("pvis").GetRawText())!.AsArray(), axis.StartingStation, axis.EndingStation);

        Profile fg;
        if (fgMode == "create_layout")
        {
            string fgName = GetStr(root, "fg_name", "").Trim();
            ObjectId styleId = ResolveExactStyle(tr, cdoc.Styles.ProfileStyles, GetStr(root, "fg_style", ""), "FG Profile Style").Id;
            ObjectId labelId = ResolveExactStyle(tr, cdoc.Styles.LabelSetStyles.ProfileLabelSetStyles, GetStr(root, "fg_label_set", ""), "FG LabelSet").Id;
            ObjectId created = Profile.CreateByLayout(fgName, axis.ObjectId, layerId, styleId, labelId);
            fg = (Profile)tr.GetObject(created, OpenMode.ForWrite);
        }
        else
        {
            ObjectId fgId = ResolveHandleOrThrow(db, GetStr(root, "fg_profile_handle", "").Trim());
            fg = (Profile)tr.GetObject(fgId, OpenMode.ForWrite);
            string reqStyle = GetStr(root, "fg_style", "").Trim();
            if (!string.IsNullOrWhiteSpace(reqStyle))
                fg.StyleId = ResolveExactStyle(tr, cdoc.Styles.ProfileStyles, reqStyle, "FG Profile Style").Id;
            fg.LayerId = layerId;
            for (int i = fg.PVIs.Count - 1; i >= 0; i--)
                if (fg.PVIs[i].VerticalCurve is { } vc) fg.Entities.Remove(vc);
        }

        ApplyValidatedPvisAndCurves(fg, pvis);
        return fg.ObjectId;
    }

    private static void ApplyValidatedPvisAndCurves(Profile fg, JsonArray pvis)
    {
        var targets = pvis.OfType<JsonObject>()
            .Select(p => (Sta: p["station"]!.GetValue<double>(), Z: p["elevation"]!.GetValue<double>(), L: p["curve_length"]!.GetValue<double>()))
            .ToArray();

        foreach (var (sta, z, _) in targets)
        {
            ProfilePVI? existing = fg.PVIs.Cast<ProfilePVI>().FirstOrDefault(p => Math.Abs(p.RawStation - sta) <= 1e-4);
            if (existing != null) existing.Elevation = z;
            else fg.PVIs.AddPVI(sta, z);
        }
        for (int i = fg.PVIs.Count - 1; i >= 0; i--)
            if (!targets.Any(t => Math.Abs(t.Sta - fg.PVIs[i].RawStation) <= 1e-4))
                fg.PVIs.RemoveAt(i);

        if (fg.PVIs.Count != targets.Length)
            throw new InvalidOperationException("Số lượng PVI sau khi cập nhật không khớp kế hoạch.");

        for (int i = 1; i < targets.Length - 1; i++)
            if (targets[i].L > 0.0)
                fg.Entities.AddFreeSymmetricParabolaByPVIAndCurveLength(fg.PVIs[i], targets[i].L);
    }

    private static ObjectId ApplyProfileViewStep(
        Database db, Transaction tr, CivilDocument cdoc, Alignment axis, ObjectId layerId,
        ObjectId egId, ObjectId fgId, string fgMode, SampleLineGroup? slg, JsonElement root)
    {
        string viewMode = GetStr(root, "view_mode", "").Trim();
        ObjectId viewStyleId = ResolveExactStyle(tr, cdoc.Styles.ProfileViewStyles, GetStr(root, "view_style", ""), "ProfileView Style").Id;
        ObjectId bandSetId = ResolveExactStyle(tr, cdoc.Styles.ProfileViewBandSetStyles, GetStr(root, "band_set", ""), "ProfileView BandSet").Id;
        var bandSet = (ProfileViewBandSetStyle)tr.GetObject(bandSetId, OpenMode.ForRead);
        var bindings = ProfileRedrawRules.ValidateBandBindings(fgMode, BuildCombinedBandSetJson(tr, bandSet), ReadStringArray(root, "data_bands"));

        ProfileView view;
        if (viewMode == "update_bindings")
        {
            view = (ProfileView)tr.GetObject(ResolveHandleOrThrow(db, GetStr(root, "replace_view_handle", "").Trim()), OpenMode.ForWrite);
            view.StyleId = viewStyleId;
            view.LayerId = layerId;
        }
        else
        {
            string viewName = GetStr(root, "view_name", "").Trim();
            double x, y;
            if (viewMode == "recreate_existing")
            {
                var oldView = (ProfileView)tr.GetObject(ResolveHandleOrThrow(db, GetStr(root, "replace_view_handle", "").Trim()), OpenMode.ForWrite);
                if (string.IsNullOrWhiteSpace(viewName)) viewName = oldView.Name;
                if (root.TryGetProperty("location", out var loc) && loc.ValueKind == JsonValueKind.Array)
                    (x, y) = ParseRequiredPoint2D(root, "location");
                else (x, y) = (oldView.Location.X, oldView.Location.Y);
                oldView.Erase();
            }
            else (x, y) = ParseRequiredPoint2D(root, "location");

            ObjectId createdId = ProfileView.Create(axis.ObjectId, new Point3d(x, y, 0), viewName, bandSetId, viewStyleId);
            view = (ProfileView)tr.GetObject(createdId, OpenMode.ForWrite);
            view.LayerId = layerId;
        }

        var eg = (Profile)tr.GetObject(egId, OpenMode.ForRead);
        var fg = fgId.IsNull ? null : (Profile)tr.GetObject(fgId, OpenMode.ForRead);
        double startSta = fg != null ? Math.Min(eg.StartingStation, fg.StartingStation) : eg.StartingStation;
        double endSta = fg != null ? Math.Max(eg.EndingStation, fg.EndingStation) : eg.EndingStation;
        view.StationRangeMode = StationRangeType.UserSpecified;
        view.StationStart = startSta;
        view.StationEnd = endSta;

        foreach (ProfileOverride ov in view.GraphOverrides)
        {
            bool draw = ov.ProfileId == egId || (!fgId.IsNull && ov.ProfileId == fgId);
            ov.Draw = draw;
            if (draw && ov.UseOverrideStyle) ov.UseOverrideStyle = false;
        }

        BindViewBands(view, bandSet, bindings, egId, fgId, slg?.ObjectId ?? ObjectId.Null, fgMode == "none");
        if (fgMode == "none" && viewMode != "update_bindings")
            RemoveAutoGeneratedSurveyLabels(db, tr, egId, view.ObjectId);
        return view.ObjectId;
    }

    private static void BindViewBands(
        ProfileView view, ProfileViewBandSetStyle bandSet, JsonArray bindings,
        ObjectId egId, ObjectId fgId, ObjectId slgId, bool surveyOnly)
    {
        int offset = 0;
        void ApplySide(ProfileViewBandItemCollection actual, ProfileViewBandSetItemCollection expected, Action<ProfileViewBandItemCollection> commit)
        {
            if (actual.Count != expected.Count)
                throw new InvalidOperationException("Số hàng bảng trên khung trắc dọc không khớp với bộ bảng Band Set.");
            for (int i = 0; i < actual.Count; i++)
            {
                var row = actual[i];
                var bind = bindings[offset++]!.AsObject();
                row.ShowLabels = expected[i].ShowLabels;
                if (surveyOnly) row.Gap = 0;
                string r1 = bind.Text("profile1_role"), r2 = bind.Text("profile2_role");
                if (r1 == "EG") row.Profile1Id = egId; else if (r1 == "FG") row.Profile1Id = fgId;
                if (r2 == "EG") row.Profile2Id = egId; else if (r2 == "FG") row.Profile2Id = fgId;
                if (!slgId.IsNull && row.BandType == BandType.ProfileData) row.DataSourceId = slgId;
            }
            if (actual.Count > 0) commit(actual);
        }
        ApplySide(view.Bands.GetTopBandItems(), bandSet.GetTopBandSetItems(), view.Bands.SetTopBandItems);
        ApplySide(view.Bands.GetBottomBandItems(), bandSet.GetBottomBandSetItems(), view.Bands.SetBottomBandItems);
    }

    private static object ReadProfileRedrawResult(Document doc, JsonElement root)
    {
        Database db = doc.Database;
        using Transaction tr = db.TransactionManager.StartTransaction();
        Alignment axis = RoadAlignment(db, tr, root, "alignment_handle");
        var view = (ProfileView)tr.GetObject(ResolveHandleOrThrow(db, GetStr(root, "view_handle", "")), OpenMode.ForRead);
        var eg = (Profile)tr.GetObject(ResolveHandleOrThrow(db, GetStr(root, "eg_profile_handle", GetStr(root, "eg_handle", ""))), OpenMode.ForRead);
        string fgHandle = GetStr(root, "fg_handle", "").Trim();
        Profile? fg = string.IsNullOrWhiteSpace(fgHandle) ? null : (Profile)tr.GetObject(ResolveHandleOrThrow(db, fgHandle), OpenMode.ForRead);

        string replacedHandle = GetStr(root, "replace_view_handle", "").Trim();
        bool replacedErased = true;
        if (!string.IsNullOrWhiteSpace(replacedHandle) && !replacedHandle.Equals(view.Handle.ToString(), StringComparison.OrdinalIgnoreCase) &&
            long.TryParse(replacedHandle, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out long hVal) &&
            db.TryGetObjectId(new Handle(hVal), out ObjectId oldId) && !oldId.IsNull && !oldId.IsErased)
            replacedErased = false;

        var visible = new List<string>();
        foreach (ProfileOverride ov in view.GraphOverrides)
            if (ov.Draw && !ov.ProfileId.IsNull && !ov.ProfileId.IsErased) visible.Add(ov.ProfileId.Handle.ToString());

        double surfDiff = 0.0;
        string surfHandle = "";
        if (eg.ProfileType == ProfileType.EG && !eg.DataSourceId.IsNull && !eg.DataSourceId.IsErased &&
            tr.GetObject(eg.DataSourceId, OpenMode.ForRead) is CivSurface surf)
        {
            surfHandle = surf.Handle.ToString();
            surfDiff = ComputeMaxSurfaceProfileDiff(axis, surf, eg);
        }

        var allBands = InspectViewBandSide(tr, view.Bands.GetTopBandItems(), "top")
            .Concat(InspectViewBandSide(tr, view.Bands.GetBottomBandItems(), "bottom")).ToList();

        object res = new
        {
            status = "ok",
            alignment_handle = axis.Handle.ToString(),
            replaced_view_erased = replacedErased,
            view = new
            {
                handle = view.Handle.ToString(), name = view.Name, style = SafeGet(() => view.StyleName, ""),
                layer = SafeGet(() => view.Layer, ""),
                location = new[] { view.Location.X, view.Location.Y },
                station_start = view.StationStart, station_end = view.StationEnd,
                elevation_min = view.ElevationMin, elevation_max = view.ElevationMax,
                visible_profiles = visible
            },
            eg = new
            {
                handle = eg.Handle.ToString(), name = eg.Name, style = SafeGet(() => eg.StyleName, ""),
                layer = SafeGet(() => eg.Layer, ""),
                is_dynamic_surface = eg.ProfileType == ProfileType.EG && eg.UpdateMode == ProfileUpdateType.Dynamic,
                surface_handle = surfHandle, surface_max_diff = surfDiff
            },
            fg = fg == null ? null : new
            {
                handle = fg.Handle.ToString(), name = fg.Name, style = SafeGet(() => fg.StyleName, ""),
                layer = SafeGet(() => fg.Layer, ""),
                pvis = Enumerable.Range(0, fg.PVIs.Count).Select(i => new
                {
                    index = i, station = fg.PVIs[i].RawStation, elevation = fg.PVIs[i].Elevation,
                    curve_length = SafeGet(() => fg.PVIs[i].VerticalCurve?.Length ?? 0.0, 0.0)
                }).ToList()
            },
            bands = allBands
        };
        tr.Commit();
        return res;
    }

    private static (ObjectId Id, string Name) ResolveExactStyle(Transaction tr, StyleCollectionBase coll, string name, string label)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException($"Cần chỉ định rõ tên {label} theo chuẩn bản vẽ.");
        return ResolveStyleIdExactOrDefault(tr, coll, name.Trim(), label, "style_not_found");
    }

    private static SampleLineGroup? ResolveOptionalSampleLineGroup(Database db, Transaction tr, Alignment axis, string handle)
    {
        if (string.IsNullOrWhiteSpace(handle)) return null;
        ObjectId id = ResolveHandleOrThrow(db, handle.Trim());
        if (tr.GetObject(id, OpenMode.ForRead) is not SampleLineGroup slg || slg.ParentAlignmentId != axis.ObjectId)
            throw new ArgumentException("sample_line_group_handle không thuộc tuyến đã chọn.");
        return slg;
    }

    private static JsonArray BuildCombinedBandSetJson(Transaction tr, ProfileViewBandSetStyle set)
    {
        var arr = new JsonArray();
        foreach (var item in ReadBandSetSide(tr, set.GetTopBandSetItems(), "top").Concat(ReadBandSetSide(tr, set.GetBottomBandSetItems(), "bottom")))
            arr.Add(JsonSerializer.SerializeToNode(item));
        return arr;
    }

    private static List<string> ReadStringArray(JsonElement root, string prop)
    {
        if (!root.TryGetProperty(prop, out var el) || el.ValueKind != JsonValueKind.Array) return [];
        return el.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? (x.GetString() ?? "") : "").ToList();
    }

    private static JsonArray ReadProfilePvisAsJson(Profile fg)
    {
        var arr = new JsonArray();
        for (int i = 0; i < fg.PVIs.Count; i++)
            arr.Add(new JsonObject { ["station"] = fg.PVIs[i].RawStation, ["elevation"] = fg.PVIs[i].Elevation,
                ["curve_length"] = SafeGet(() => fg.PVIs[i].VerticalCurve?.Length ?? 0.0, 0.0) });
        return arr;
    }

    private static bool HasDependentCorridor(Transaction tr, CivilDocument cdoc, ObjectId profileId) =>
        cdoc.CorridorCollection.Cast<ObjectId>()
            .Where(id => !id.IsNull && !id.IsErased)
            .Select(id => tr.GetObject(id, OpenMode.ForRead) as Corridor)
            .Where(c => c != null)
            .Any(c => c!.Baselines.Cast<Baseline>().Any(bl => SafeGet(() => bl.ProfileId == profileId, false)));

    private static void VerifySurfaceCoversAlignment(Alignment axis, CivSurface surf)
    {
        double start = axis.StartingStation, end = axis.EndingStation;
        foreach (double s in new[] { start, (start + end) / 2.0, end })
        {
            double x = 0, y = 0;
            axis.PointLocation(s, 0, ref x, ref y);
            try
            {
                double z = surf.FindElevationAtXY(x, y);
                if (!double.IsFinite(z)) throw new ArgumentException($"Mặt TIN '{surf.Name}' không có cao độ hợp lệ tại lý trình {s:F3} m.");
            }
            catch (Exception ex) when (ex is not ArgumentException)
            {
                throw new ArgumentException($"Tuyến '{axis.Name}' vượt ngoài vùng phủ của mặt TIN '{surf.Name}' tại lý trình {s:F3} m.");
            }
        }
    }

    private static double ComputeMaxSurfaceProfileDiff(Alignment axis, CivSurface surf, Profile eg)
    {
        double maxDiff = 0.0, start = eg.StartingStation, end = eg.EndingStation;
        foreach (double s in new[] { start, (start + end) / 2.0, end })
        {
            double x = 0, y = 0;
            axis.PointLocation(s, 0, ref x, ref y);
            double diff = Math.Abs(eg.ElevationAt(s) - surf.FindElevationAtXY(x, y));
            if (diff > maxDiff) maxDiff = diff;
        }
        return maxDiff;
    }

    private static void RemoveAutoGeneratedSurveyLabels(Database db, Transaction tr, ObjectId profileId, ObjectId viewId)
    {
        var space = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
        foreach (ObjectId lid in space)
        {
            if (lid.IsNull || lid.IsErased) continue;
            string dxf = lid.ObjectClass.DxfName;
            if (!dxf.StartsWith("AECC_VALIGNMENT_", StringComparison.Ordinal) || !dxf.EndsWith("_LABEL_GROUP", StringComparison.Ordinal)) continue;
            if (tr.GetObject(lid, OpenMode.ForWrite) is LabelGroup lg && lg.FeatureId == profileId && lg.ViewId == viewId && lg.StyleName == "Standard")
                lg.Erase();
        }
    }
}
