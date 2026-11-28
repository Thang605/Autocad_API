// (C) Copyright 2026 by T27
// MCP Bridge — Gói 4: Tạo đối tượng Civil 3D gốc (create_alignment, create_profile, add_pipe) & kiểm tác động Style dùng chung (style_impact)
using System.Globalization;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Shared.Mcp;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using CivilSite = Autodesk.Civil.DatabaseServices.Site;
using PartFamily = Autodesk.Civil.DatabaseServices.Styles.PartFamily;
using PartSize = Autodesk.Civil.DatabaseServices.Styles.PartSize;
using PartsList = Autodesk.Civil.DatabaseServices.Styles.PartsList;
using StyleBase = Autodesk.Civil.DatabaseServices.Styles.StyleBase;
using StyleCollectionBase = Autodesk.Civil.DatabaseServices.Styles.StyleCollectionBase;

namespace Civil3DCsharp;

public partial class AT_McpBridgeServer
{
    private static object ExecuteCivilCreateAlignment(Document doc, JsonElement root)
    {
        string name = GetStr(root, "name", "").Trim();
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Thiếu tham số bắt buộc 'name' cho create_alignment.");
        bool hasPoints = root.TryGetProperty("points", out JsonElement ptsEl) && ptsEl.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);
        string polyHandle = GetStr(root, "polyline_handle", "").Trim();
        bool hasPoly = !string.IsNullOrWhiteSpace(polyHandle);
        if (hasPoints == hasPoly) throw new ArgumentException("Phải truyền đúng một nguồn hình học: 'points' HOẶC 'polyline_handle'.");

        bool erasePoly = GetBool(root, "erase_polyline", false);
        string siteName = GetStr(root, "site_name", "").Trim(), layerName = GetStr(root, "layer", "").Trim();
        string styleName = GetStr(root, "style", "").Trim(), labelSetName = GetStr(root, "label_set", "").Trim();
        List<McpPoint2D>? points = null;
        if (hasPoints)
        {
            points = ParsePoint2DArrayOrThrow(ptsEl, "points");
            McpAlignmentValidationResult val = McpCivilEngineeringCore.ValidateAlignmentPoints(points);
            if (!val.Ok) throw new McpHttpException(400, val.ErrorCode, val.ErrorMessage ?? "Danh sách điểm Alignment không hợp lệ.", new() { ["nothing_ran"] = true });
        }

        Database db = doc.Database;
        ObjectId createdId;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            foreach (ObjectId eid in cdoc.GetAlignmentIds())
                if (!eid.IsNull && !eid.IsErased && tr.GetObject(eid, OpenMode.ForRead) is Alignment ex && string.Equals(ex.Name, name, StringComparison.OrdinalIgnoreCase))
                    throw new McpHttpException(409, "alignment_already_exists", $"Alignment '{name}' đã tồn tại trong bản vẽ.", new() { ["nothing_ran"] = true });

            ObjectId siteId = string.IsNullOrWhiteSpace(siteName) ? ObjectId.Null
                : ResolveExactNamed(cdoc.GetSiteIds(), id => tr.GetObject(id, OpenMode.ForRead) as CivilSite, s => s.Name, siteName, "Site", "site_not_found", "ambiguous_site").ObjectId;
            ObjectId layerId = ResolveLayerIdExactOrDefault(tr, db, layerName, db.Clayer);
            ObjectId styleId = ResolveStyleIdExactOrDefault(tr, cdoc.Styles.AlignmentStyles, styleName, "Alignment Style", "style_not_found").Id;
            ObjectId labelSetId = ResolveStyleIdExactOrDefault(tr, cdoc.Styles.LabelSetStyles.AlignmentLabelSetStyles, labelSetName, "Alignment Label Set", "label_set_not_found").Id;

            if (hasPoly)
            {
                ObjectId plId = ResolveHandleOrThrow(db, polyHandle);
                if (tr.GetObject(plId, erasePoly ? OpenMode.ForWrite : OpenMode.ForRead) is not (Polyline or Polyline2d))
                    throw new McpHttpException(400, "invalid_entity_type", $"Handle '{polyHandle}' không phải Polyline hợp lệ.", new() { ["nothing_ran"] = true });
                createdId = Alignment.Create(cdoc, new PolylineOptions { PlineId = plId, EraseExistingEntities = erasePoly, AddCurvesBetweenTangents = false }, name, siteId, layerId, styleId, labelSetId);
            }
            else
            {
                createdId = Alignment.Create(cdoc, name, siteId, layerId, styleId, labelSetId);
                if (tr.GetObject(createdId, OpenMode.ForWrite) is not Alignment al) throw new InvalidOperationException($"Không mở được Alignment vừa tạo '{name}'.");
                int? prevId = null;
                for (int i = 0; i < points!.Count - 1; i++)
                {
                    Point3d p1 = new(points[i].X, points[i].Y, 0.0), p2 = new(points[i + 1].X, points[i + 1].Y, 0.0);
                    AlignmentLine seg = prevId.HasValue ? al.Entities.AddFixedLine(prevId.Value, p1, p2) : al.Entities.AddFixedLine(p1, p2);
                    prevId = seg.EntityId;
                }
            }
            tr.Commit();
        }
        try { doc.Editor.Regen(); } catch { }

        using Transaction rbTr = db.TransactionManager.StartTransaction();
        if (rbTr.GetObject(createdId, OpenMode.ForRead) is not Alignment c) throw new InvalidOperationException("Không đọc lại được Alignment sau khi Commit.");
        object res = new { status = "success", action = "create_alignment", handle = c.Handle.ToString(), name = c.Name, length = Math.Round(SafeGet(() => c.Length, 0.0), 4), starting_station = Math.Round(SafeGet(() => c.StartingStation, 0.0), 4), ending_station = Math.Round(SafeGet(() => c.EndingStation, 0.0), 4), entity_count = SafeGet(() => c.Entities.Count, 0), style = SafeGet(() => c.StyleName, ""), layer = SafeGet(() => c.Layer, ""), undo_recorded = false };
        rbTr.Commit();
        return res;
    }

    private static object ExecuteCivilCreateProfile(Document doc, JsonElement root)
    {
        string name = GetStr(root, "name", "").Trim(), alignName = GetStr(root, "alignment_name", "").Trim(), mode = GetStr(root, "mode", "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(alignName)) throw new ArgumentException("Cần cung cấp 'name' và 'alignment_name' cho create_profile.");
        if (mode is not ("surface" or "layout")) throw new McpHttpException(400, "invalid_mode", $"Giá trị mode '{mode}' không hợp lệ; chỉ hỗ trợ 'surface' hoặc 'layout'.", new() { ["nothing_ran"] = true });

        string surfName = GetStr(root, "surface_name", "").Trim(), layerName = GetStr(root, "layer", "").Trim();
        string styleName = GetStr(root, "style", "").Trim(), labelSetName = GetStr(root, "label_set", "").Trim();
        List<McpProfilePviInput>? pviInputs = null;
        if (mode == "surface" && string.IsNullOrWhiteSpace(surfName)) throw new ArgumentException("Thiếu tham số bắt buộc 'surface_name' khi mode='surface'.");
        if (mode == "layout") { if (!root.TryGetProperty("pvis", out JsonElement pvisEl)) throw new ArgumentException("Thiếu mảng 'pvis' khi mode='layout'."); pviInputs = ParseProfilePvisOrThrow(pvisEl); }

        Database db = doc.Database;
        ObjectId createdId; string resolvedAlignName;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            Alignment al = FindAlignment(cdoc, tr, alignName, false, true, OpenMode.ForRead) ?? throw new McpHttpException(404, "alignment_not_found", $"Không tìm thấy Alignment '{alignName}'.", new() { ["nothing_ran"] = true });
            resolvedAlignName = al.Name;
            foreach (ObjectId pid in al.GetProfileIds())
                if (!pid.IsNull && !pid.IsErased && tr.GetObject(pid, OpenMode.ForRead) is Profile ex && string.Equals(ex.Name, name, StringComparison.OrdinalIgnoreCase))
                    throw new McpHttpException(409, "profile_already_exists", $"Profile '{name}' đã tồn tại trên Alignment '{al.Name}'.", new() { ["nothing_ran"] = true });

            ObjectId layerId = ResolveLayerIdExactOrDefault(tr, db, layerName, al.LayerId);
            ObjectId styleId = ResolveStyleIdExactOrDefault(tr, cdoc.Styles.ProfileStyles, styleName, "Profile Style", "style_not_found").Id;
            ObjectId labelSetId = ResolveStyleIdExactOrDefault(tr, cdoc.Styles.LabelSetStyles.ProfileLabelSetStyles, labelSetName, "Profile Label Set", "label_set_not_found").Id;

            if (mode == "surface")
            {
                CivSurface surf = FindSurface(cdoc, tr, surfName, true, OpenMode.ForRead) ?? throw new McpHttpException(404, "surface_not_found", $"Không tìm thấy Surface '{surfName}'.", new() { ["nothing_ran"] = true });
                createdId = Profile.CreateFromSurface(name, al.ObjectId, surf.ObjectId, layerId, styleId, labelSetId);
            }
            else
            {
                McpProfileValidationResult val = McpCivilEngineeringCore.ValidateProfilePvis(pviInputs, al.StartingStation, al.EndingStation);
                if (!val.Ok) throw new McpHttpException(400, val.ErrorCode, val.ErrorMessage ?? "Danh sách PVI không hợp lệ.", new() { ["nothing_ran"] = true });
                createdId = Profile.CreateByLayout(name, al.ObjectId, layerId, styleId, labelSetId);
                if (tr.GetObject(createdId, OpenMode.ForWrite) is not Profile prof) throw new InvalidOperationException($"Không mở được Profile vừa tạo '{name}'.");
                var added = new List<(ProfilePVI Pvi, double CurveLength)>(pviInputs!.Count);
                foreach (McpProfilePviInput inp in pviInputs)
                {
                    double clampedStation = Math.Clamp(inp.Station, al.StartingStation, al.EndingStation);
                    added.Add((prof.PVIs.AddPVI(clampedStation, inp.Elevation), inp.CurveLength));
                }
                for (int i = 1; i < added.Count - 1; i++)
                    if (added[i].CurveLength > 0.0) prof.Entities.AddFreeSymmetricParabolaByPVIAndCurveLength(added[i].Pvi, added[i].CurveLength);
            }
            tr.Commit();
        }
        try { doc.Editor.Regen(); } catch { }

        using Transaction rbTr = db.TransactionManager.StartTransaction();
        if (rbTr.GetObject(createdId, OpenMode.ForRead) is not Profile c) throw new InvalidOperationException("Không đọc lại được Profile sau khi Commit.");
        int pviCount = SafeGet(() => c.PVIs.Count, 0);
        var pvisOut = new List<object>(Math.Min(pviCount, 50));
        for (int i = 0; i < Math.Min(pviCount, 50); i++) { ProfilePVI p = c.PVIs[i]; pvisOut.Add(new { index = i, station = Math.Round(p.RawStation, 4), elevation = Math.Round(p.Elevation, 4), curve_length = Math.Round(SafeGet(() => p.VerticalCurve?.Length ?? 0.0, 0.0), 4) }); }
        object res = new { status = "success", action = "create_profile", handle = c.Handle.ToString(), name = c.Name, alignment_name = resolvedAlignName, mode, pvi_count = pviCount, starting_station = Math.Round(SafeGet(() => c.StartingStation, 0.0), 4), ending_station = Math.Round(SafeGet(() => c.EndingStation, 0.0), 4), elevation_min = Math.Round(SafeGet(() => c.ElevationMin, 0.0), 4), elevation_max = Math.Round(SafeGet(() => c.ElevationMax, 0.0), 4), pvis = pvisOut, undo_recorded = false };
        rbTr.Commit();
        return res;
    }

    private static object ExecuteCivilAddPipe(Document doc, JsonElement root)
    {
        string netName = GetStr(root, "network_name", "").Trim(), famName = GetStr(root, "part_family", "").Trim(), sizeName = GetStr(root, "part_size", "").Trim();
        string startStructName = GetStr(root, "start_structure", "").Trim(), endStructName = GetStr(root, "end_structure", "").Trim();
        if (string.IsNullOrWhiteSpace(netName) || string.IsNullOrWhiteSpace(famName) || string.IsNullOrWhiteSpace(sizeName))
            throw new ArgumentException("Cần cung cấp đầy đủ 'network_name', 'part_family' và 'part_size' cho add_pipe.");

        (double sx, double sy) = ParseRequiredPoint2D(root, "start_point"); (double ex, double ey) = ParseRequiredPoint2D(root, "end_point");
        double startInvert = ParseRequiredFiniteDouble(root, "start_invert"), endInvert = ParseRequiredFiniteDouble(root, "end_invert");
        McpPipeGeometryResult pre = McpCivilEngineeringCore.ComputePipeCentrelineFromInvert(sx, sy, startInvert, ex, ey, endInvert, 1.0);
        if (!pre.Ok) throw new McpHttpException(400, pre.ErrorCode, pre.ErrorMessage ?? "Thông số hình học ống không hợp lệ.", new() { ["nothing_ran"] = true });

        Database db = doc.Database; ObjectId pipeId = ObjectId.Null; string resolvedNet, resolvedFam, resolvedSize;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            Network net = ResolveExactNamed(cdoc.GetPipeNetworkIds(), id => tr.GetObject(id, OpenMode.ForRead) as Network, n => n.Name, netName, "Pipe Network", "network_not_found", "ambiguous_network");
            resolvedNet = net.Name;
            if (net.PartsListId.IsNull || net.PartsListId.IsErased || tr.GetObject(net.PartsListId, OpenMode.ForRead) is not PartsList partsList)
                throw new McpHttpException(404, "parts_list_not_found", $"Pipe Network '{net.Name}' không có PartsList hợp lệ.", new() { ["nothing_ran"] = true });

            // Định giải chính xác PartFamily & PartSize (tuyệt đối không fallback sang [0])
            PartFamily family = ResolveExactNamed(partsList.GetPartFamilyIdsByDomain(DomainType.Pipe), id => tr.GetObject(id, OpenMode.ForRead) as PartFamily, f => string.IsNullOrWhiteSpace(f.Name) ? f.Description : f.Name, famName, "PartFamily", "part_family_not_found", "ambiguous_part_family");
            resolvedFam = string.IsNullOrWhiteSpace(family.Name) ? family.Description : family.Name;
            var sizeIds = new ObjectIdCollection(); for (int i = 0; i < family.PartSizeCount; i++) sizeIds.Add(family[i]);
            PartSize partSize = ResolveExactNamed(sizeIds, id => tr.GetObject(id, OpenMode.ForRead) as PartSize, s => s.Name, sizeName, "PartSize", "part_size_not_found", "ambiguous_part_size");
            resolvedSize = partSize.Name;

            ObjectId startStructId = string.IsNullOrWhiteSpace(startStructName) ? ObjectId.Null : ResolveExactNamed(net.GetStructureIds(), id => tr.GetObject(id, OpenMode.ForRead) as Structure, s => s.Name, startStructName, "Structure", "structure_not_found", "ambiguous_structure").ObjectId;
            ObjectId endStructId = string.IsNullOrWhiteSpace(endStructName) ? ObjectId.Null : ResolveExactNamed(net.GetStructureIds(), id => tr.GetObject(id, OpenMode.ForRead) as Structure, s => s.Name, endStructName, "Structure", "structure_not_found", "ambiguous_structure").ObjectId;

            double prelimD = TryReadPartSizeInnerDiameterMeters(partSize);
            net.UpgradeOpen();
            net.AddLinePipe(family.ObjectId, partSize.ObjectId, new LineSegment3d(new Point3d(sx, sy, startInvert + prelimD / 2.0), new Point3d(ex, ey, endInvert + prelimD / 2.0)), ref pipeId, applyRules: false);
            if (pipeId.IsNull || tr.GetObject(pipeId, OpenMode.ForWrite) is not Pipe pipe) throw new InvalidOperationException("Không tạo được đối tượng Pipe trong Pipe Network.");

            McpPipeGeometryResult geom = McpCivilEngineeringCore.ComputePipeCentrelineFromInvert(sx, sy, startInvert, ex, ey, endInvert, SafeGet(() => pipe.InnerDiameterOrWidth, prelimD));
            if (!geom.Ok) { tr.Abort(); throw new McpHttpException(400, geom.ErrorCode, geom.ErrorMessage ?? "Đường kính trong hoặc hình học ống không hợp lệ.", new() { ["nothing_ran"] = true }); }

            // Chốt chính xác cao độ tâm ống theo invert + D/2 TRƯỚC khi nối vào Structure
            pipe.StartPoint = new Point3d(sx, sy, geom.StartCenterZ);
            pipe.EndPoint = new Point3d(ex, ey, geom.EndCenterZ);
            if (!startStructId.IsNull) pipe.ConnectToStructure(ConnectorPositionType.Start, startStructId, true);
            if (!endStructId.IsNull) pipe.ConnectToStructure(ConnectorPositionType.End, endStructId, true);
            tr.Commit();
        }
        try { doc.Editor.Regen(); } catch { }

        using Transaction rbTr = db.TransactionManager.StartTransaction();
        if (rbTr.GetObject(pipeId, OpenMode.ForRead) is not Pipe rb) throw new InvalidOperationException("Không đọc lại được Pipe sau khi Commit.");
        double rbD = rb.InnerDiameterOrWidth, actStartInv = rb.StartPoint.Z - rbD / 2.0, actEndInv = rb.EndPoint.Z - rbD / 2.0;
        double len2d = double.Hypot(rb.EndPoint.X - rb.StartPoint.X, rb.EndPoint.Y - rb.StartPoint.Y);
        double slopePct = len2d > 1e-9 ? ((actEndInv - actStartInv) / len2d) * 100.0 : SafeGet(() => rb.Slope * 100.0, 0.0);
        string connStart = (!rb.StartStructureId.IsNull && !rb.StartStructureId.IsErased && rbTr.GetObject(rb.StartStructureId, OpenMode.ForRead) is Structure ss) ? ss.Name : "";
        string connEnd = (!rb.EndStructureId.IsNull && !rb.EndStructureId.IsErased && rbTr.GetObject(rb.EndStructureId, OpenMode.ForRead) is Structure es) ? es.Name : "";
        object res = new { status = "success", action = "add_pipe", handle = rb.Handle.ToString(), name = rb.Name, network_name = resolvedNet, part_family = resolvedFam, part_size = resolvedSize, inner_diameter = Math.Round(rbD, 4), actual_start_invert = Math.Round(actStartInv, 4), actual_end_invert = Math.Round(actEndInv, 4), invert_drift_start = Math.Round(actStartInv - startInvert, 6), invert_drift_end = Math.Round(actEndInv - endInvert, 6), length_2d = Math.Round(len2d, 4), slope_percent = Math.Round(slopePct, 4), connected_start_structure = connStart, connected_end_structure = connEnd, undo_recorded = false };
        rbTr.Commit();
        return res;
    }

    private static object ExecuteCivilStyleImpact(Document doc, JsonElement root, bool dryRun)
    {
        string family = GetStr(root, "style_family", "").Trim().ToLowerInvariant(), styleName = GetStr(root, "style_name", "").Trim();
        bool allowShared = GetBool(root, "allow_shared_modify", false);
        string cloneToName = GetStr(root, "clone_to_name", "").Trim();
        if (family is not ("surface" or "alignment" or "profile" or "pipe" or "structure"))
            throw new McpHttpException(400, "invalid_style_family", $"style_family '{family}' không hợp lệ; chỉ hỗ trợ: surface, alignment, profile, pipe, structure.", new() { ["nothing_ran"] = true });
        if (string.IsNullOrWhiteSpace(styleName)) throw new ArgumentException("Thiếu tham số bắt buộc 'style_name' cho style_impact.");

        Database db = doc.Database; ObjectId styleId; string resolvedStyleName;
        var users = new List<McpStyleUsageItem>(); var existingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            StyleCollectionBase coll = family switch { "surface" => cdoc.Styles.SurfaceStyles, "alignment" => cdoc.Styles.AlignmentStyles, "profile" => cdoc.Styles.ProfileStyles, "pipe" => cdoc.Styles.PipeStyles, _ => cdoc.Styles.StructureStyles };
            foreach (ObjectId sid in coll) if (!sid.IsNull && !sid.IsErased && tr.GetObject(sid, OpenMode.ForRead) is StyleBase st) existingNames.Add(st.Name);
            (styleId, resolvedStyleName) = ResolveStyleIdExactOrDefault(tr, coll, styleName, $"{family} Style", "style_not_found");
            CollectStyleUsers(tr, cdoc, family, styleId, users);
            tr.Commit();
        }

        McpStyleImpactReport r = McpCivilEngineeringCore.EvaluateSharedStyleImpact(family, resolvedStyleName, users, allowShared, string.IsNullOrWhiteSpace(cloneToName) ? null : cloneToName);
        if (!r.Ok) throw new McpHttpException(400, r.ErrorCode, r.ErrorMessage ?? "Thông số style_impact không hợp lệ.", new() { ["nothing_ran"] = true });

        if (!string.IsNullOrWhiteSpace(cloneToName) && !dryRun)
        {
            if (existingNames.Contains(cloneToName)) throw new McpHttpException(409, "style_already_exists", $"Style '{cloneToName}' đã tồn tại trong nhóm '{family}'.", new() { ["nothing_ran"] = true });
            ObjectId clonedId;
            using (Transaction wTr = db.TransactionManager.StartTransaction())
            {
                if (wTr.GetObject(styleId, OpenMode.ForWrite) is not StyleBase srcStyle) throw new McpHttpException(404, "style_not_found", $"Không mở được style nguồn '{resolvedStyleName}'.", new() { ["nothing_ran"] = true });
                clonedId = srcStyle.CopyAsSibling(cloneToName); wTr.Commit();
            }
            using Transaction rbTr = db.TransactionManager.StartTransaction();
            if (rbTr.GetObject(clonedId, OpenMode.ForRead) is not StyleBase cloned) throw new InvalidOperationException("Không đọc lại được Style nhân bản sau khi Commit.");
            object res = new { status = "success", action = "style_impact", style_family = r.StyleFamily, style_name = r.StyleName, usage_count = r.UsageCount, is_shared = r.IsShared, can_modify_directly = r.CanModifyDirectly, recommended_action = r.RecommendedAction, users = r.Users, cloned = true, cloned_style_name = cloned.Name, cloned_handle = cloned.Handle.ToString(), undo_recorded = false };
            rbTr.Commit();
            return res;
        }
        return new { status = (dryRun && !string.IsNullOrWhiteSpace(cloneToName)) ? "dry_run" : "success", dry_run = dryRun, action = "style_impact", style_family = r.StyleFamily, style_name = r.StyleName, usage_count = r.UsageCount, is_shared = r.IsShared, can_modify_directly = r.CanModifyDirectly, recommended_action = r.RecommendedAction, clone_to_name = r.CloneToName, users = r.Users, cloned = false };
    }

    private static void CollectStyleUsers(Transaction tr, CivilDocument cdoc, string family, ObjectId styleId, List<McpStyleUsageItem> users)
    {
        if (family == "surface") { foreach (ObjectId id in cdoc.GetSurfaceIds()) if (!id.IsNull && !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is CivSurface s && s.StyleId == styleId) users.Add(new(s.Handle.ToString(), "Surface", s.Name)); }
        else if (family == "alignment") { foreach (ObjectId id in cdoc.GetAlignmentIds()) if (!id.IsNull && !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is Alignment a && a.StyleId == styleId) users.Add(new(a.Handle.ToString(), "Alignment", a.Name)); }
        else if (family == "profile") { foreach (ObjectId aId in cdoc.GetAlignmentIds()) if (!aId.IsNull && !aId.IsErased && tr.GetObject(aId, OpenMode.ForRead) is Alignment a) foreach (ObjectId pId in a.GetProfileIds()) if (!pId.IsNull && !pId.IsErased && tr.GetObject(pId, OpenMode.ForRead) is Profile p && p.StyleId == styleId) users.Add(new(p.Handle.ToString(), "Profile", $"{a.Name}/{p.Name}")); }
        else foreach (ObjectId nId in cdoc.GetPipeNetworkIds())
        {
            if (nId.IsNull || nId.IsErased || tr.GetObject(nId, OpenMode.ForRead) is not Network net) continue;
            if (family == "pipe") { foreach (ObjectId id in net.GetPipeIds()) if (!id.IsNull && !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is Pipe p && p.StyleId == styleId) users.Add(new(p.Handle.ToString(), "Pipe", p.Name)); }
            else { foreach (ObjectId id in net.GetStructureIds()) if (!id.IsNull && !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is Structure st && st.StyleId == styleId) users.Add(new(st.Handle.ToString(), "Structure", st.Name)); }
        }
    }

    private static ObjectId ResolveLayerIdExactOrDefault(Transaction tr, Database db, string layerName, ObjectId fallbackId)
    {
        if (string.IsNullOrWhiteSpace(layerName)) return (!fallbackId.IsNull && !fallbackId.IsErased) ? fallbackId : db.Clayer;
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        if (lt.Has(layerName)) return lt[layerName];
        var names = new List<string>();
        foreach (ObjectId lid in lt) if (tr.GetObject(lid, OpenMode.ForRead) is LayerTableRecord ltr) names.Add(ltr.Name);
        throw new McpHttpException(404, "layer_not_found", $"Không tìm thấy layer '{layerName}'.", new() { ["candidates"] = names.Take(50).ToList(), ["nothing_ran"] = true });
    }

    private static (ObjectId Id, string Name) ResolveStyleIdExactOrDefault(Transaction tr, StyleCollectionBase coll, string requestedName, string label, string notFoundCode)
    {
        var items = new List<(ObjectId Id, string Name)>();
        foreach (ObjectId sid in coll) if (!sid.IsNull && !sid.IsErased && tr.GetObject(sid, OpenMode.ForRead) is StyleBase st) items.Add((sid, st.Name));
        if (string.IsNullOrWhiteSpace(requestedName)) return items.Count > 0 ? items[0] : (ObjectId.Null, "");
        McpResolveResult<(ObjectId Id, string Name)> res = McpNameResolver.Resolve(items, x => x.Name, null, requestedName, true, false, label);
        if (!res.Ok) throw new McpHttpException(res.Status == McpResolveStatus.Ambiguous ? 409 : 404, res.Status == McpResolveStatus.Ambiguous ? "ambiguous_style" : notFoundCode,
            res.ErrorMessage ?? $"Không tìm thấy {label} '{requestedName}'.", new() { ["candidates"] = res.Candidates, ["nothing_ran"] = true });
        return res.Value;
    }

    private static T ResolveExactNamed<T>(ObjectIdCollection ids, Func<ObjectId, T?> open, Func<T, string> getName, string requested, string label, string notFoundCode, string ambCode) where T : class
    {
        var items = new List<T>();
        foreach (ObjectId id in ids) if (!id.IsNull && !id.IsErased && open(id) is T obj) items.Add(obj);
        McpResolveResult<T> res = McpNameResolver.Resolve(items, getName, null, requested, true, false, label);
        if (!res.Ok || res.Value == null) throw new McpHttpException(res.Status == McpResolveStatus.Ambiguous ? 409 : 404, res.Status == McpResolveStatus.Ambiguous ? ambCode : notFoundCode,
            res.ErrorMessage ?? $"Không tìm thấy {label} '{requested}'.", new() { ["candidates"] = res.Candidates, ["nothing_ran"] = true });
        return res.Value;
    }

    private static ObjectId ResolveHandleOrThrow(Database db, string handleHex)
    {
        if (!long.TryParse(handleHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long val) || val <= 0)
            throw new McpHttpException(400, "invalid_handle", $"Handle '{handleHex}' không đúng định dạng thập lục phân.", new() { ["nothing_ran"] = true });
        if (!db.TryGetObjectId(new Handle(val), out ObjectId id) || id.IsNull || id.IsErased)
            throw new McpHttpException(404, "entity_not_found", $"Không tìm thấy đối tượng có handle '{handleHex}'.", new() { ["nothing_ran"] = true });
        return id;
    }

    private static double TryReadPartSizeInnerDiameterMeters(PartSize partSize)
    {
        foreach (PartContextType ctx in new[] { PartContextType.PipeInnerDiameter, PartContextType.PipeInnerHeight, PartContextType.PipeInnerWidth })
        {
            try
            {
                PartDataField? f = partSize.SizeDataRecord?.GetDataFieldBy(ctx);
                if (f?.Value == null) continue;
                double v = Convert.ToDouble(f.Value, CultureInfo.InvariantCulture);
                if (!double.IsFinite(v) || v <= 0.0) continue;
                return (f.Units ?? "").Trim().ToLowerInvariant() switch { "mm" => v / 1000.0, "cm" => v / 100.0, "in" or "inch" or "inches" => v * 0.0254, "ft" or "foot" or "feet" => v * 0.3048, _ => v };
            }
            catch { }
        }
        return 0.0;
    }

    private static List<McpPoint2D> ParsePoint2DArrayOrThrow(JsonElement arrEl, string fieldName)
    {
        if (arrEl.ValueKind != JsonValueKind.Array) throw new ArgumentException($"Trường '{fieldName}' phải là mảng tọa độ [[x, y], ...].");
        var pts = new List<McpPoint2D>();
        foreach (JsonElement item in arrEl.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Array) throw new ArgumentException($"Mỗi phần tử trong '{fieldName}' phải là mảng [x, y].");
            double[] c = item.EnumerateArray().Take(2).Select(e => e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out double d) ? d : double.NaN).ToArray();
            if (c.Length < 2) throw new ArgumentException($"Mỗi điểm trong '{fieldName}' phải có ít nhất 2 số [x, y].");
            pts.Add(new McpPoint2D(c[0], c[1]));
        }
        return pts;
    }

    private static List<McpProfilePviInput> ParseProfilePvisOrThrow(JsonElement arrEl)
    {
        if (arrEl.ValueKind != JsonValueKind.Array) throw new ArgumentException("Trường 'pvis' phải là mảng JSON object [{station, elevation, curve_length}].");
        var list = new List<McpProfilePviInput>();
        foreach (JsonElement item in arrEl.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) throw new ArgumentException("Mỗi phần tử trong 'pvis' phải là JSON object.");
            double sta = ParseRequiredFiniteDouble(item, "station"), elev = ParseRequiredFiniteDouble(item, "elevation");
            double cLen = item.TryGetProperty("curve_length", out JsonElement cl) && cl.ValueKind != JsonValueKind.Null
                ? (cl.ValueKind == JsonValueKind.Number && cl.TryGetDouble(out double d) ? d : double.NaN) : 0.0;
            list.Add(new McpProfilePviInput(sta, elev, cLen));
        }
        return list;
    }

    private static (double X, double Y) ParseRequiredPoint2D(JsonElement root, string prop)
    {
        if (!root.TryGetProperty(prop, out JsonElement el) || el.ValueKind != JsonValueKind.Array) throw new ArgumentException($"Thiếu hoặc sai định dạng mảng tọa độ '{prop}' ([x, y]).");
        double[] c = el.EnumerateArray().Take(2).Select(e => e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out double d) ? d : double.NaN).ToArray();
        if (c.Length < 2 || !double.IsFinite(c[0]) || !double.IsFinite(c[1])) throw new ArgumentException($"Tọa độ '{prop}' phải gồm 2 số hữu hạn [x, y].");
        return (c[0], c[1]);
    }

    private static double ParseRequiredFiniteDouble(JsonElement root, string prop)
    {
        if (!root.TryGetProperty(prop, out JsonElement el) || el.ValueKind != JsonValueKind.Number || !el.TryGetDouble(out double val) || !double.IsFinite(val))
            throw new ArgumentException($"Tham số '{prop}' phải là số thực hữu hạn.");
        return val;
    }
}
