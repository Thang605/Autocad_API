// (C) Copyright 2026 by T27
// MCP Bridge — Thao tác ghi/báo cáo Civil 3D: báo cáo cọc, rebuild Surface/Corridor, đồng bộ FL, chỉnh Profile & SampleLine
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Shared.Mcp;
using ATable = Autodesk.AutoCAD.DatabaseServices.Table;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using CivilTinSurface = Autodesk.Civil.DatabaseServices.TinSurface;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace Civil3DCsharp
{
    public partial class AT_McpBridgeServer
    {
        private static object GenerateAlignmentAndStakeReport(Document doc, JsonElement root, string targetAlignmentName)
        {
            Database db = doc.Database;
            string groupName = GetStr(root, "group_name", "").Trim();
            string surfaceName = GetStr(root, "surface_name", "").Trim();
            string profileName = GetStr(root, "profile_name", "").Trim();
            double interval = GetDbl(root, "interval", 0.0);
            bool drawAcadTable = GetBool(root, "draw_acad_table", false);
            string exportCsvPath = GetStr(root, "export_csv_path", "").Trim();
            Point3d insertPt = GetPt3d(root, "insert_point", Point3d.Origin);

            string? validatedCsvPath = ValidateOptionalCsvOutputPath(exportCsvPath);

            using Transaction tr = db.TransactionManager.StartTransaction();
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            Alignment selectedAlign = ResolveStakeReportAlignment(cdoc, tr, targetAlignmentName);
            CivSurface? egSurface = FindSurface(cdoc, tr, surfaceName, strictExactOnly: false, openMode: OpenMode.ForRead);
            (Profile? egProfile, Profile? fgProfile) = ResolveStakeReportProfiles(selectedAlign, tr, profileName);
            SampleLineGroup? selectedGroup = FindSampleLineGroupByName(selectedAlign, tr, groupName);

            List<StakeRowItem> stakeRows = CollectStakeRows(tr, selectedAlign, selectedGroup, egSurface, egProfile, fgProfile, interval);
            string? savedCsv = ExportStakeCsvIfRequested(validatedCsvPath, stakeRows);
            string? createdTableHandle = (drawAcadTable && stakeRows.Count > 0)
                ? DrawStakeTableInModelSpace(tr, db, selectedAlign.Name, stakeRows, insertPt)
                : null;

            tr.Commit();
            if (drawAcadTable)
                try { doc.Editor.Regen(); } catch { }

            return new
            {
                status = "success",
                action = "stake_report",
                alignment_name = selectedAlign.Name,
                starting_station = Math.Round(selectedAlign.StartingStation, 3),
                ending_station = Math.Round(selectedAlign.EndingStation, 3),
                length = Math.Round(selectedAlign.Length, 3),
                sample_line_group = selectedGroup?.Name ?? "(Theo khoảng cách)",
                eg_surface = egSurface?.Name ?? "",
                eg_profile = egProfile?.Name ?? "",
                fg_profile = fgProfile?.Name ?? "",
                stake_count = stakeRows.Count,
                exported_csv_path = savedCsv,
                acad_table_handle = createdTableHandle,
                stakes = stakeRows.Select(r => new
                {
                    stt = r.Index,
                    stake_name = r.StakeName,
                    station = r.Station,
                    station_km = r.StationFormatted,
                    easting_x = r.Easting,
                    northing_y = r.Northing,
                    left_width = r.LeftWidth,
                    right_width = r.RightWidth,
                    natural_elevation = r.NaturalElevation,
                    design_elevation = r.DesignElevation,
                    cut_fill = r.CutFill
                }).ToList()
            };
        }

        private static string? ValidateOptionalCsvOutputPath(string exportCsvPath)
        {
            if (string.IsNullOrWhiteSpace(exportCsvPath)) return null;
            McpPathValidationResult csvCheck = McpFilePolicy.ValidateOutputPath(exportCsvPath, new[] { ".csv" }, GetAllowedFileRoots());
            if (!csvCheck.Ok)
            {
                throw new McpHttpException(400, "invalid_output_path",
                    csvCheck.ErrorMessage ?? $"Đường dẫn xuất CSV không hợp lệ: {exportCsvPath}",
                    new Dictionary<string, object?> { ["nothing_ran"] = true });
            }
            return csvCheck.NormalizedPath;
        }

        private static Alignment ResolveStakeReportAlignment(CivilDocument cdoc, Transaction tr, string targetAlignmentName)
        {
            Alignment? selectedAlign = string.IsNullOrWhiteSpace(targetAlignmentName)
                ? (FindAlignment(cdoc, tr, "", requireSampleLines: true, strictExactOnly: false, openMode: OpenMode.ForRead)
                   ?? FindAlignment(cdoc, tr, "", requireSampleLines: false, strictExactOnly: false, openMode: OpenMode.ForRead))
                : FindAlignment(cdoc, tr, targetAlignmentName, requireSampleLines: false, strictExactOnly: false, openMode: OpenMode.ForRead);
            if (selectedAlign != null) return selectedAlign;
            tr.Commit();
            throw new McpHttpException(404, "alignment_not_found",
                "Không tìm thấy tuyến Alignment nào trong bản vẽ.",
                new Dictionary<string, object?> { ["nothing_ran"] = true });
        }

        private static (Profile? Eg, Profile? Fg) ResolveStakeReportProfiles(Alignment selectedAlign, Transaction tr, string profileName)
        {
            Profile? egProfile = null, fgProfile = null;
            foreach (ObjectId pId in selectedAlign.GetProfileIds())
            {
                if (tr.GetObject(pId, OpenMode.ForRead) is not Profile pr) continue;
                if (!string.IsNullOrWhiteSpace(profileName) && pr.Name.Equals(profileName, StringComparison.OrdinalIgnoreCase))
                    fgProfile = pr;
                else if (pr.ProfileType == ProfileType.FG && fgProfile == null)
                    fgProfile = pr;
                else if (pr.ProfileType == ProfileType.EG && egProfile == null)
                    egProfile = pr;
            }
            if (fgProfile == null && string.IsNullOrWhiteSpace(profileName) && selectedAlign.GetProfileIds().Count > 0)
                fgProfile = tr.GetObject(selectedAlign.GetProfileIds()[0], OpenMode.ForRead) as Profile;
            return (egProfile, fgProfile);
        }

        private static SampleLineGroup? FindSampleLineGroupByName(Alignment selectedAlign, Transaction tr, string groupName)
        {
            foreach (ObjectId gId in selectedAlign.GetSampleLineGroupIds())
            {
                if (tr.GetObject(gId, OpenMode.ForRead) is SampleLineGroup grp &&
                    (string.IsNullOrWhiteSpace(groupName) || grp.Name.Equals(groupName, StringComparison.OrdinalIgnoreCase)))
                    return grp;
            }
            return null;
        }

        private static List<StakeRowItem> CollectStakeRows(
            Transaction tr, Alignment selectedAlign, SampleLineGroup? selectedGroup,
            CivSurface? egSurface, Profile? egProfile, Profile? fgProfile, double interval)
        {
            var stakeRows = new List<StakeRowItem>();
            if (selectedGroup != null && interval <= 0.001)
            {
                int idx = 1;
                foreach (ObjectId slId in selectedGroup.GetSampleLineIds())
                {
                    if (tr.GetObject(slId, OpenMode.ForRead) is not SampleLine sl) continue;
                    double sta = sl.Station, x = 0, y = 0;
                    try { selectedAlign.PointLocation(sta, 0, ref x, ref y); } catch { }
                    GetSampleLineOffsets(sl, selectedAlign, out double leftW, out double rightW);
                    double? egZ = TryGetElevation(egProfile, egSurface, sta, x, y);
                    double? fgZ = TryGetProfileElevation(fgProfile, sta);
                    stakeRows.Add(new StakeRowItem
                    {
                        Index = idx++,
                        StakeName = sl.Name,
                        Station = Math.Round(sta, 3),
                        StationFormatted = FormatStationKm(sta),
                        Easting = Math.Round(x, 3),
                        Northing = Math.Round(y, 3),
                        LeftWidth = Math.Round(leftW, 2),
                        RightWidth = Math.Round(rightW, 2),
                        NaturalElevation = egZ,
                        DesignElevation = fgZ,
                        CutFill = (fgZ.HasValue && egZ.HasValue) ? Math.Round(fgZ.Value - egZ.Value, 3) : null
                    });
                }
                return stakeRows;
            }

            double step = interval > 0.001 ? interval : 20.0;
            int sIdx = 1;
            for (double sta = selectedAlign.StartingStation; sta <= selectedAlign.EndingStation + 0.0001; sta += step)
            {
                double curSta = Math.Min(sta, selectedAlign.EndingStation), x = 0, y = 0;
                try { selectedAlign.PointLocation(curSta, 0, ref x, ref y); } catch { }
                double? egZ = TryGetElevation(egProfile, egSurface, curSta, x, y);
                double? fgZ = TryGetProfileElevation(fgProfile, curSta);
                stakeRows.Add(new StakeRowItem
                {
                    Index = sIdx,
                    StakeName = $"C{sIdx}",
                    Station = Math.Round(curSta, 3),
                    StationFormatted = FormatStationKm(curSta),
                    Easting = Math.Round(x, 3),
                    Northing = Math.Round(y, 3),
                    NaturalElevation = egZ,
                    DesignElevation = fgZ,
                    CutFill = (fgZ.HasValue && egZ.HasValue) ? Math.Round(fgZ.Value - egZ.Value, 3) : null
                });
                sIdx++;
                if (Math.Abs(curSta - selectedAlign.EndingStation) < 0.0001) break;
            }
            return stakeRows;
        }

        private static string? ExportStakeCsvIfRequested(string? validatedCsvPath, List<StakeRowItem> stakeRows)
        {
            if (string.IsNullOrWhiteSpace(validatedCsvPath)) return null;
            var sb = new StringBuilder();
            sb.AppendLine("STT,TenCoc,LyTrinh,LyTrinhKm,ToaDo_X_Easting,ToaDo_Y_Northing,BeRongTrai,BeRongPhai,CaoDoTuNhien,CaoDoThietKe,DaoDap");
            foreach (var r in stakeRows)
            {
                sb.AppendLine(string.Join(",",
                    r.Index.ToString(CultureInfo.InvariantCulture),
                    McpFilePolicy.EscapeCsvCell(r.StakeName),
                    r.Station.ToString("F3", CultureInfo.InvariantCulture),
                    McpFilePolicy.EscapeCsvCell(r.StationFormatted),
                    r.Easting.ToString("F3", CultureInfo.InvariantCulture),
                    r.Northing.ToString("F3", CultureInfo.InvariantCulture),
                    r.LeftWidth.ToString("F2", CultureInfo.InvariantCulture),
                    r.RightWidth.ToString("F2", CultureInfo.InvariantCulture),
                    r.NaturalElevation?.ToString("F3", CultureInfo.InvariantCulture) ?? "",
                    r.DesignElevation?.ToString("F3", CultureInfo.InvariantCulture) ?? "",
                    r.CutFill?.ToString("F3", CultureInfo.InvariantCulture) ?? ""));
            }
            McpFilePolicy.WriteTextAtomic(validatedCsvPath, sb.ToString(), new UTF8Encoding(true));
            return validatedCsvPath;
        }

        private static object ExecuteSyncFlSurfacesRequest(Document doc, JsonElement root)
        {
            Database db = doc.Database;
            bool forceAll = GetBool(root, "force_all", false);
            bool syncOk = MyFirstProject.Civil_Tool_2.FeatureLineDynamicSyncManager.SyncAllInDocument(
                db, doc.Editor, forceAll, out int updatedSubCount, out int rebuiltParentCount);

            var surfaceReports = new List<object>();
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
                foreach (ObjectId sId in cdoc.GetSurfaceIds())
                {
                    if (!sId.IsNull && !sId.IsErased && tr.GetObject(sId, OpenMode.ForRead) is CivSurface surf)
                        surfaceReports.Add(BuildSyncSurfaceReportItem(surf, tr));
                }
                tr.Commit();
            }

            return new
            {
                status = syncOk ? "success" : "error",
                action = "sync_fl_surfaces",
                updated_sub_surfaces = updatedSubCount,
                rebuilt_parent_surfaces = rebuiltParentCount,
                surfaces = surfaceReports
            };
        }

        private static object BuildSyncSurfaceReportItem(CivSurface surf, Transaction tr)
        {
            int tris = 0, pts = 0, bklCount = 0, bndCount = 0, pasteCount = 0;
            double area2d = 0.0, minZ = 0.0, maxZ = 0.0;
            bool hasRecipe = false;
            int recipeSourceCount = 0;
            var recipeSources = new List<string>();
            try { var gp = surf.GetGeneralProperties(); pts = gp.NumberOfPoints; minZ = Math.Round(gp.MinimumElevation, 3); maxZ = Math.Round(gp.MaximumElevation, 3); } catch { }

            if (surf is CivilTinSurface tin)
            {
                try { tris = tin.GetTriangles(false).Count; } catch { }
                try { area2d = Math.Round(tin.GetTerrainProperties().SurfaceArea2D, 3); } catch { }
                try { bklCount = tin.BreaklinesDefinition.Count; } catch { }
                try { bndCount = tin.BoundariesDefinition.Count; } catch { }
                try { for (int i = 0; i < tin.Operations.Count; i++) if (tin.Operations[i] is SurfaceOperationPasteSurface) pasteCount++; } catch { }
                if (MyFirstProject.Civil_Tool_2.CTT_Tao_Mat_Phang_Tu_Featureline_Command.TryReadSurfaceRecipe(tin, tr, out var recipe) && recipe != null)
                {
                    hasRecipe = true;
                    recipeSourceCount = recipe.SourceHandles.Count;
                    recipeSources.AddRange(recipe.SourceHandles);
                }
            }

            return new
            {
                name = surf.Name,
                handle = surf.Handle.ToString(),
                triangles = tris,
                points = pts,
                area_2d_m2 = area2d,
                min_elevation = minZ,
                max_elevation = maxZ,
                breakline_count = bklCount,
                boundary_count = bndCount,
                paste_count = pasteCount,
                has_fl_recipe = hasRecipe,
                recipe_source_count = recipeSourceCount,
                recipe_sources = recipeSources
            };
        }

        private static object ExecuteTestFlDynamicSyncRequest(Document doc, JsonElement root, string targetName)
        {
            Database db = doc.Database;
            string flHandleArg = GetStr(root, "feature_line_handle", "").Trim();
            (ObjectId subSurfId, ObjectId parentSurfId, ObjectId sourceCurveId, string subName, string parentName, string curveHandle) =
                FindFlRecipeTarget(db, targetName, flHandleArg);

            if (subSurfId.IsNull || sourceCurveId.IsNull)
                return new { status = "error", message = $"Không tìm thấy mặt phẳng có Recipe FL hoặc đường nguồn hợp lệ (target_name='{targetName}')." };

            var before = new { sub = CaptureTinSurfaceStats(db, subSurfId), parent = CaptureTinSurfaceStats(db, parentSurfId) };
            var shiftVec = new Vector3d(0.40, 0.40, 0.20);
            bool shiftedApplied = false;
            object? shifted = null, restored = null;

            try
            {
                TransformCurveInTransaction(db, sourceCurveId, shiftVec);
                shiftedApplied = true;
                MyFirstProject.Civil_Tool_2.FeatureLineDynamicSyncManager.SyncAllInDocument(db, doc.Editor, false, out int shiftSubs, out int shiftParents);
                shifted = new { updated_sub_surfaces = shiftSubs, rebuilt_parent_surfaces = shiftParents, sub = CaptureTinSurfaceStats(db, subSurfId), parent = CaptureTinSurfaceStats(db, parentSurfId) };
            }
            finally
            {
                if (shiftedApplied)
                {
                    TransformCurveInTransaction(db, sourceCurveId, -shiftVec);
                    MyFirstProject.Civil_Tool_2.FeatureLineDynamicSyncManager.SyncAllInDocument(db, doc.Editor, false, out int restSubs, out int restParents);
                    restored = new { updated_sub_surfaces = restSubs, rebuilt_parent_surfaces = restParents, sub = CaptureTinSurfaceStats(db, subSurfId), parent = CaptureTinSurfaceStats(db, parentSurfId) };
                }
            }

            return new { status = "success", action = "test_fl_dynamic_sync", sub_surface = subName, parent_surface = parentName, feature_line_handle = curveHandle, before, shifted, restored };
        }

        private static (ObjectId SubId, ObjectId ParentId, ObjectId CurveId, string SubName, string ParentName, string CurveHandle)
            FindFlRecipeTarget(Database db, string targetName, string flHandleArg)
        {
            ObjectId subSurfId = ObjectId.Null, parentSurfId = ObjectId.Null, sourceCurveId = ObjectId.Null;
            string subName = "", parentName = "", curveHandle = "";
            using Transaction tr = db.TransactionManager.StartTransaction();
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            foreach (ObjectId sId in cdoc.GetSurfaceIds())
            {
                if (sId.IsNull || sId.IsErased || tr.GetObject(sId, OpenMode.ForRead) is not CivilTinSurface tin) continue;
                if (!string.IsNullOrWhiteSpace(targetName) && !string.Equals(tin.Name, targetName, StringComparison.OrdinalIgnoreCase)) continue;
                if (MyFirstProject.Civil_Tool_2.CTT_Tao_Mat_Phang_Tu_Featureline_Command.TryReadSurfaceRecipe(tin, tr, out var recipe) && recipe != null && recipe.SourceHandles.Count > 0)
                {
                    subSurfId = sId; subName = tin.Name;
                    if (!string.IsNullOrWhiteSpace(flHandleArg))
                        sourceCurveId = MyFirstProject.Civil_Tool_2.CTT_Tao_Mat_Phang_Tu_Featureline_Command.TryResolveEntityIdByHandle(db, flHandleArg);
                    if (sourceCurveId.IsNull)
                        sourceCurveId = MyFirstProject.Civil_Tool_2.CTT_Tao_Mat_Phang_Tu_Featureline_Command.TryResolveEntityIdByHandle(db, recipe.SourceHandles[0]);
                    if (!string.IsNullOrWhiteSpace(recipe.ParentSurfaceHandle))
                        parentSurfId = MyFirstProject.Civil_Tool_2.CTT_Tao_Mat_Phang_Tu_Featureline_Command.TryResolveEntityIdByHandle(db, recipe.ParentSurfaceHandle);
                    break;
                }
            }
            if (!parentSurfId.IsNull && tr.GetObject(parentSurfId, OpenMode.ForRead) is CivilTinSurface pSurf) parentName = pSurf.Name;
            if (!sourceCurveId.IsNull) curveHandle = sourceCurveId.Handle.ToString();
            tr.Commit();
            return (subSurfId, parentSurfId, sourceCurveId, subName, parentName, curveHandle);
        }

        private static void TransformCurveInTransaction(Database db, ObjectId sourceCurveId, Vector3d vec)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            if (!sourceCurveId.IsNull && !sourceCurveId.IsErased && tr.GetObject(sourceCurveId, OpenMode.ForWrite) is Entity ent)
                ent.TransformBy(Matrix3d.Displacement(vec));
            tr.Commit();
        }

        private static object CaptureTinSurfaceStats(Database db, ObjectId sId)
        {
            if (sId.IsNull || sId.IsErased) return new { missing = true };
            using Transaction tr = db.TransactionManager.StartTransaction();
            if (tr.GetObject(sId, OpenMode.ForRead) is not CivilTinSurface tin) return new { missing = true };
            int tris = 0; double area2d = 0.0, minZ = 0.0, maxZ = 0.0;
            try { tris = tin.GetTriangles(false).Count; } catch { }
            try { area2d = Math.Round(tin.GetTerrainProperties().SurfaceArea2D, 3); } catch { }
            try { var gp = tin.GetGeneralProperties(); minZ = Math.Round(gp.MinimumElevation, 3); maxZ = Math.Round(gp.MaximumElevation, 3); } catch { }
            tr.Commit();
            return new { triangles = tris, area_2d_m2 = area2d, min_elevation = minZ, max_elevation = maxZ };
        }

        private static object CheckAndRebuildCivilObjects(Document doc, JsonElement root, string targetName)
        {
            Database db = doc.Database;
            bool doRebuild = GetBool(root, "rebuild", false);
            using Transaction tr = db.TransactionManager.StartTransaction();
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            OpenMode objMode = doRebuild ? OpenMode.ForWrite : OpenMode.ForRead;

            List<object> surfaceReports = ProcessSurfaceRebuildReports(cdoc, tr, targetName, doRebuild, objMode, out int rebuiltSurfaces);
            List<object> corridorReports = ProcessCorridorRebuildReports(cdoc, tr, targetName, doRebuild, objMode, out int rebuiltCorridors);

            tr.Commit();
            if (rebuiltSurfaces > 0 || rebuiltCorridors > 0)
                try { doc.Editor.Regen(); } catch { }

            return new
            {
                status = "success",
                action = doRebuild ? "rebuild_all" : "check_surfaces",
                rebuilt_surfaces_count = rebuiltSurfaces,
                rebuilt_corridors_count = rebuiltCorridors,
                surfaces = surfaceReports,
                corridors = corridorReports
            };
        }

        private static List<object> ProcessSurfaceRebuildReports(
            CivilDocument cdoc, Transaction tr, string targetName, bool doRebuild, OpenMode objMode, out int rebuiltCount)
        {
            var reports = new List<object>();
            rebuiltCount = 0;
            foreach (ObjectId sId in cdoc.GetSurfaceIds())
            {
                if (sId.IsNull || sId.IsErased || tr.GetObject(sId, objMode) is not CivSurface surf) continue;
                if (!string.IsNullOrWhiteSpace(targetName) && !surf.Name.Contains(targetName, StringComparison.OrdinalIgnoreCase)) continue;
                bool wasOutOfDate = SafeGet(() => surf.IsOutOfDate, false), rebuilt = false;
                string? rebuildErr = null;
                if (doRebuild)
                {
                    try { surf.Rebuild(); rebuilt = true; rebuiltCount++; }
                    catch (System.Exception ex) { rebuildErr = ex.Message; }
                }
                double minZ = 0, maxZ = 0; int numPts = 0;
                try { var gp = surf.GetGeneralProperties(); minZ = Math.Round(gp.MinimumElevation, 3); maxZ = Math.Round(gp.MaximumElevation, 3); numPts = gp.NumberOfPoints; } catch { }
                reports.Add(new { name = surf.Name, type = surf.GetType().Name, was_out_of_date = wasOutOfDate, is_out_of_date_now = SafeGet(() => surf.IsOutOfDate, false), rebuilt, min_elevation = minZ, max_elevation = maxZ, number_of_points = numPts, error = rebuildErr });
            }
            return reports;
        }

        private static List<object> ProcessCorridorRebuildReports(
            CivilDocument cdoc, Transaction tr, string targetName, bool doRebuild, OpenMode objMode, out int rebuiltCount)
        {
            var reports = new List<object>();
            rebuiltCount = 0;
            foreach (ObjectId cId in cdoc.CorridorCollection)
            {
                if (cId.IsNull || cId.IsErased || tr.GetObject(cId, objMode) is not Corridor corr) continue;
                if (!string.IsNullOrWhiteSpace(targetName) && !corr.Name.Contains(targetName, StringComparison.OrdinalIgnoreCase)) continue;
                bool wasOutOfDate = SafeGet(() => corr.IsOutOfDate, false), rebuilt = false;
                string? rebuildErr = null;
                if (doRebuild)
                {
                    try { corr.Rebuild(); rebuilt = true; rebuiltCount++; }
                    catch (System.Exception ex) { rebuildErr = ex.Message; }
                }
                reports.Add(new { name = corr.Name, was_out_of_date = wasOutOfDate, is_out_of_date_now = SafeGet(() => corr.IsOutOfDate, false), rebuilt, baseline_count = SafeGet(() => corr.Baselines.Count, 0), error = rebuildErr });
            }
            return reports;
        }

        private static object AdjustProfileElevations(Document doc, JsonElement root, string targetAlignmentName)
        {
            Database db = doc.Database;
            string alignName = GetStr(root, "alignment_name", targetAlignmentName).Trim();
            string profName = GetStr(root, "profile_name", "").Trim();
            double deltaZ = GetDbl(root, "delta_elevation", 0.0);
            double minSta = GetDbl(root, "start_station", double.MinValue);
            double maxSta = GetDbl(root, "end_station", double.MaxValue);
            bool rebuildCorridors = GetBool(root, "rebuild_corridors", true);

            using Transaction tr = db.TransactionManager.StartTransaction();
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            Alignment? align = FindAlignment(cdoc, tr, alignName, requireSampleLines: false, strictExactOnly: true, openMode: OpenMode.ForRead);
            if (align == null)
            {
                tr.Commit();
                throw new McpHttpException(404, "alignment_not_found", "Không tìm thấy Alignment để điều chỉnh Profile.", new Dictionary<string, object?> { ["nothing_ran"] = true });
            }

            Profile targetProfile = ResolveTargetProfileForAdjust(align, tr, profName);
            targetProfile.UpgradeOpen();
            (int updatedCount, int addedCount) = ApplyPviModifications(targetProfile, root, deltaZ, minSta, maxSta);

            int rebuiltCorridors = 0;
            if (rebuildCorridors && (updatedCount > 0 || addedCount > 0))
            {
                foreach (ObjectId cId in cdoc.CorridorCollection)
                {
                    if (tr.GetObject(cId, OpenMode.ForWrite) is Corridor corr)
                        try { corr.Rebuild(); rebuiltCorridors++; } catch { }
                }
            }

            var currentPvis = new List<object>();
            for (int i = 0; i < targetProfile.PVIs.Count; i++)
            {
                ProfilePVI pvi = targetProfile.PVIs[i];
                currentPvis.Add(new { index = i, station = Math.Round(pvi.RawStation, 3), elevation = Math.Round(pvi.Elevation, 3) });
            }

            tr.Commit();
            try { doc.Editor.Regen(); } catch { }

            return new
            {
                status = "success",
                action = "adjust_profile",
                alignment_name = align.Name,
                profile_name = targetProfile.Name,
                updated_pvi_count = updatedCount,
                added_pvi_count = addedCount,
                rebuilt_corridors_count = rebuiltCorridors,
                pvis = currentPvis
            };
        }

        private static Profile ResolveTargetProfileForAdjust(Alignment align, Transaction tr, string profName)
        {
            var allProfiles = new List<Profile>();
            foreach (ObjectId pId in align.GetProfileIds())
                if (!pId.IsNull && !pId.IsErased && tr.GetObject(pId, OpenMode.ForRead) is Profile pr) allProfiles.Add(pr);

            if (string.IsNullOrWhiteSpace(profName))
            {
                Profile? fg = allProfiles.FirstOrDefault(p => p.ProfileType == ProfileType.FG);
                if (fg != null) return fg;
                tr.Commit();
                throw new McpHttpException(404, "profile_not_found", $"Không tìm thấy Profile thiết kế (FG) trên tuyến '{align.Name}'.",
                    new Dictionary<string, object?> { ["available_profiles"] = allProfiles.Select(p => p.Name).ToList(), ["nothing_ran"] = true });
            }

            McpResolveResult<Profile> profRes = McpNameResolver.Resolve(
                allProfiles, p => p.Name, null, profName, strictExactOnly: true, allowDefaultFirstWhenEmpty: false, entityKindLabel: $"Profile trên tuyến '{align.Name}'");
            if (profRes.Ok && profRes.Value != null) return profRes.Value;

            tr.Commit();
            bool amb = profRes.Status == McpResolveStatus.Ambiguous;
            throw new McpHttpException(amb ? 409 : 404, amb ? "ambiguous_profile" : "profile_not_found",
                profRes.ErrorMessage ?? $"Không tìm thấy Profile '{profName}' trên tuyến '{align.Name}'.",
                new Dictionary<string, object?> { ["candidates"] = profRes.Candidates, ["available_profiles"] = allProfiles.Select(p => p.Name).ToList(), ["nothing_ran"] = true });
        }

        private static (int Updated, int Added) ApplyPviModifications(
            Profile targetProfile, JsonElement root, double deltaZ, double minSta, double maxSta)
        {
            int updatedCount = 0, addedCount = 0;
            if (Math.Abs(deltaZ) > 0.00001)
            {
                for (int i = 0; i < targetProfile.PVIs.Count; i++)
                {
                    ProfilePVI pvi = targetProfile.PVIs[i];
                    if (pvi.RawStation >= minSta - 0.001 && pvi.RawStation <= maxSta + 0.001)
                    { pvi.Elevation += deltaZ; updatedCount++; }
                }
            }

            if (root.TryGetProperty("pvi_updates", out JsonElement updEl) && updEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in updEl.EnumerateArray())
                {
                    int idx = GetInt(item, "index", -1);
                    double targetSta = GetDbl(item, "station", double.NaN);
                    double newElev = GetDbl(item, "elevation", double.NaN);
                    if (double.IsNaN(newElev)) continue;

                    ProfilePVI? matchedPvi = (idx >= 0 && idx < targetProfile.PVIs.Count)
                        ? targetProfile.PVIs[idx]
                        : FindNearestPvi(targetProfile, targetSta);
                    if (matchedPvi != null) { matchedPvi.Elevation = newElev; updatedCount++; }
                }
            }

            if (root.TryGetProperty("add_pvis", out JsonElement addEl) && addEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in addEl.EnumerateArray())
                {
                    double sta = GetDbl(item, "station", double.NaN), elev = GetDbl(item, "elevation", double.NaN);
                    if (!double.IsNaN(sta) && !double.IsNaN(elev))
                        try { targetProfile.PVIs.AddPVI(sta, elev); addedCount++; } catch { }
                }
            }
            return (updatedCount, addedCount);
        }

        private static ProfilePVI? FindNearestPvi(Profile targetProfile, double targetSta)
        {
            if (double.IsNaN(targetSta)) return null;
            ProfilePVI? best = null;
            double minDiff = double.MaxValue;
            for (int i = 0; i < targetProfile.PVIs.Count; i++)
            {
                double diff = Math.Abs(targetProfile.PVIs[i].RawStation - targetSta);
                if (diff < minDiff && diff <= 1.0) { minDiff = diff; best = targetProfile.PVIs[i]; }
            }
            return best;
        }

        private static object AdjustSampleLineWidths(Document doc, JsonElement root, string targetAlignmentName)
        {
            Database db = doc.Database;
            string alignName = GetStr(root, "alignment_name", targetAlignmentName).Trim();
            string groupName = GetStr(root, "group_name", "").Trim();
            double leftWidth = Math.Abs(GetDbl(root, "left_width", 20.0));
            double rightWidth = Math.Abs(GetDbl(root, "right_width", 20.0));
            double minSta = GetDbl(root, "start_station", double.MinValue);
            double maxSta = GetDbl(root, "end_station", double.MaxValue);

            using Transaction tr = db.TransactionManager.StartTransaction();
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            Alignment? align = FindAlignment(cdoc, tr, alignName, requireSampleLines: string.IsNullOrWhiteSpace(alignName), strictExactOnly: true, openMode: OpenMode.ForRead);
            if (align == null)
            {
                tr.Commit();
                throw new McpHttpException(404, "alignment_not_found", "Không tìm thấy Alignment có chứa SampleLineGroup.", new Dictionary<string, object?> { ["nothing_ran"] = true });
            }

            int updatedSampleLines = 0, matchedGroupCount = 0;
            var availableGroups = new List<string>();
            foreach (ObjectId gId in align.GetSampleLineGroupIds())
            {
                if (tr.GetObject(gId, OpenMode.ForRead) is not SampleLineGroup grp) continue;
                availableGroups.Add(grp.Name);
                if (!string.IsNullOrWhiteSpace(groupName) && !grp.Name.Equals(groupName, StringComparison.OrdinalIgnoreCase)) continue;
                matchedGroupCount++;
                grp.UpgradeOpen();
                foreach (ObjectId slId in grp.GetSampleLineIds())
                {
                    if (tr.GetObject(slId, OpenMode.ForWrite) is not SampleLine sl) continue;
                    if (sl.Station < minSta - 0.001 || sl.Station > maxSta + 0.001) continue;
                    try
                    {
                        double sta = sl.Station;
                        foreach (SampleLineVertex v in sl.Vertices)
                        {
                            if (v.Side == SampleLineVertexSideType.Left)
                            {
                                double ex = 0, ny = 0; align.PointLocation(sta, -leftWidth, ref ex, ref ny);
                                v.Location = new Point3d(ex, ny, v.Location.Z);
                            }
                            else if (v.Side == SampleLineVertexSideType.Right)
                            {
                                double ex = 0, ny = 0; align.PointLocation(sta, rightWidth, ref ex, ref ny);
                                v.Location = new Point3d(ex, ny, v.Location.Z);
                            }
                        }
                        updatedSampleLines++;
                    }
                    catch { }
                }
            }

            if (!string.IsNullOrWhiteSpace(groupName) && matchedGroupCount == 0)
            {
                tr.Commit();
                throw new McpHttpException(404, "sample_line_group_not_found",
                    $"Không tìm thấy SampleLineGroup '{groupName}' trên tuyến '{align.Name}'. Danh sách hiện có: [{string.Join(", ", availableGroups)}]",
                    new Dictionary<string, object?> { ["candidates"] = availableGroups, ["nothing_ran"] = true });
            }

            tr.Commit();
            try { doc.Editor.Regen(); } catch { }
            return new { status = "success", action = "adjust_sample_lines", alignment_name = align.Name, left_width = leftWidth, right_width = rightWidth, updated_sample_lines_count = updatedSampleLines };
        }

        private static string? DrawStakeTableInModelSpace(Transaction tr, Database db, string alignName, List<StakeRowItem> rows, Point3d insertPt)
        {
            try
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);
                ObjectId tahomaId = EnsureTahomaTextStyle(tr, db);

                const string layerName = "C3D_BANG_TOA_DO_COC";
                EnsureLayerInTr(tr, db, lt, layerName, 3);
                int numRows = rows.Count + 2;
                const int numCols = 8;

                var tb = new ATable();
                tb.SetDatabaseDefaults(db);
                tb.TableStyle = db.Tablestyle;
                tb.Layer = layerName;
                tb.Position = insertPt;
                tb.SetSize(numRows, numCols);
                tb.SetRowHeight(3.5);

                tb.SuppressRegenerateTable(true);
                try
                {
                    double[] colWidths = { 10.0, 18.0, 26.0, 28.0, 28.0, 20.0, 20.0, 18.0 };
                    for (int c = 0; c < numCols; c++) tb.Columns[c].Width = colWidths[c];

                    tb.Cells[0, 0].TextString = $"BẢNG THỐNG KÊ TỌA ĐỘ & CAO ĐỘ CỌC - TUYẾN: {alignName.ToUpperInvariant()}";
                    tb.Cells[0, 0].TextStyleId = tahomaId;
                    tb.Cells[0, 0].TextHeight = 2.2;
                    tb.Cells[0, 0].Alignment = CellAlignment.MiddleCenter;
                    tb.Rows[0].Height = 6.0;

                    string[] headers = { "STT", "TÊN CỌC", "LÝ TRÌNH", "X (EASTING)", "Y (NORTHING)", "CAO ĐỘ TN", "CAO ĐỘ TK", "ĐÀO/ĐẮP" };
                    tb.Rows[1].Height = 4.5;
                    for (int c = 0; c < numCols; c++)
                    {
                        tb.Cells[1, c].TextString = headers[c];
                        tb.Cells[1, c].TextStyleId = tahomaId;
                        tb.Cells[1, c].TextHeight = 1.6;
                        tb.Cells[1, c].Alignment = CellAlignment.MiddleCenter;
                    }

                    for (int i = 0; i < rows.Count; i++)
                    {
                        int rIdx = i + 2;
                        var item = rows[i];
                        string[] vals =
                        {
                            item.Index.ToString(CultureInfo.InvariantCulture),
                            item.StakeName,
                            item.StationFormatted,
                            item.Easting.ToString("F3", CultureInfo.InvariantCulture),
                            item.Northing.ToString("F3", CultureInfo.InvariantCulture),
                            item.NaturalElevation?.ToString("F3", CultureInfo.InvariantCulture) ?? "-",
                            item.DesignElevation?.ToString("F3", CultureInfo.InvariantCulture) ?? "-",
                            item.CutFill?.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) ?? "-"
                        };
                        for (int c = 0; c < numCols; c++)
                        {
                            tb.Cells[rIdx, c].TextString = vals[c];
                            tb.Cells[rIdx, c].TextStyleId = tahomaId;
                            tb.Cells[rIdx, c].TextHeight = 1.4;
                            tb.Cells[rIdx, c].Alignment = c <= 2 ? CellAlignment.MiddleCenter : CellAlignment.MiddleRight;
                        }
                    }
                }
                finally
                {
                    tb.SuppressRegenerateTable(false);
                }

                tb.GenerateLayout();
                ms.AppendEntity(tb);
                tr.AddNewlyCreatedDBObject(tb, true);
                return tb.Handle.ToString();
            }
            catch { return null; }
        }
    }
}
