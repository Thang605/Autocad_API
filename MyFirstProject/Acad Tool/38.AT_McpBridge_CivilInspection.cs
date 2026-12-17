// (C) Copyright 2026 by T27
// MCP Bridge — Điều phối Civil 3D (/civil), kiểm tra toàn diện đối tượng & truy vấn cao độ bề mặt/trắc dọc
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Shared.Mcp;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;

namespace Civil3DCsharp
{
    public partial class AT_McpBridgeServer
    {
        private static Document ResolveCivilTargetDocument(Document activeDoc, JsonElement root, bool strictExactOnly = true)
        {
            string docId = GetStr(root, "document_id", "").Trim();
            string docFilter = GetStr(root, "document_name", GetStr(root, "drawing_name", "")).Trim();
            if (!string.IsNullOrWhiteSpace(docId) || !string.IsNullOrWhiteSpace(docFilter))
            {
                return ResolveTargetDocument(docFilter, docId, strictExactOnly);
            }
            return activeDoc;
        }

        private static object ExecuteCivilRequest(
            Document activeDoc,
            string bodyJson,
            string queryAction,
            string queryTarget,
            bool? dryRunArg = null,
            string? confirmTokenArg = null)
        {
            using JsonDocument jdoc = JsonDocument.Parse(string.IsNullOrWhiteSpace(bodyJson) ? "{}" : bodyJson);
            JsonElement root = jdoc.RootElement;

            string action = GetStr(root, "action", queryAction).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(action)) action = "inspect";

            bool defaultDry = action is "apply_cogo_csv" or "corridor_split_region" or "corridor_merge_regions";
            bool dryRun = dryRunArg ?? (root.ValueKind == JsonValueKind.Object ? GetBool(root, "dry_run", defaultDry) : defaultDry);
            string confirmToken = !string.IsNullOrWhiteSpace(confirmTokenArg)
                ? confirmTokenArg.Trim()
                : (root.ValueKind == JsonValueKind.Object ? GetStr(root, "confirmation_token", "").Trim() : "");

            bool hasWrite = DetectWriteSideEffect("/civil", action, root);
            McpOperationRisk civilRisk = McpBridgePolicy.ClassifyRequest("/civil", action, false, hasWrite, dryRun);
            Document doc = ResolveCivilTargetDocument(activeDoc, root, strictExactOnly: civilRisk != McpOperationRisk.Read || action == McpMaterialAudit.Action);
            bool needExtraLock = (doc != activeDoc);
            DocumentLock? extraLock = needExtraLock ? doc.LockDocument() : null;
            try
            {
                return DispatchCivilAction(doc, root, bodyJson, action, queryTarget, dryRun, confirmToken);
            }
            finally
            {
                extraLock?.Dispose();
            }
        }

        private static object DispatchCivilAction(
            Document doc,
            JsonElement root,
            string bodyJson,
            string action,
            string queryTarget,
            bool dryRun,
            string confirmToken)
        {
            Database db = doc.Database;
            string targetName = GetStr(root, "target_name", GetStr(root, "alignment_name", queryTarget)).Trim();
            int maxItems = GetInt(root, "max_items", 500);
            bool summaryOnly = GetBool(root, "summary_only", GetBool(root, "summary", action == "summary"));
            string entityType = GetStr(root, "entity_type", GetStr(root, "type", ""));
            int page = GetInt(root, "page", 1);
            int pageSize = GetInt(root, "page_size", 50);

            return action switch
            {
                "inspect" or "summary" or "all" or "inspect_all" =>
                    InspectAllCivil3DData(db, root, summaryOnly, entityType, targetName, maxItems, page, pageSize),
                "stake_report" or "alignment_report" or "export_stakes" or "stations" =>
                    GenerateAlignmentAndStakeReport(doc, root, targetName),
                "check_surfaces" or "rebuild" or "rebuild_all" =>
                    CheckAndRebuildCivilObjects(doc, root, targetName),
                "sync_fl_surfaces" => ExecuteSyncFlSurfacesRequest(doc, root),
                "test_fl_dynamic_sync" => ExecuteTestFlDynamicSyncRequest(doc, root, targetName),
                "query_elevation" or "surface_elevation" or "query_surface_elevation" =>
                    QuerySurfaceAndProfileElevations(db, root, targetName),
                "adjust_profile" or "update_profile" or "dieu_chinh_trac_doc" =>
                    AdjustProfileElevations(doc, root, targetName),
                "adjust_sample_lines" or "update_sample_lines" or "dieu_chinh_be_rong_coc" =>
                    AdjustSampleLineWidths(doc, root, targetName),
                "list_property_sets" or "get_property_sets" or "attach_property_set" or "set_property_values"
                    or "import_property_sets" or "list_schedule_styles" or "list_schedule_tables"
                    or "insert_schedule_table" or "update_schedule_tables" =>
                    ExecutePropertySetFromCivil(doc, root, action),
                "export_cogo_csv" => ExecuteCivilExportCogoCsv(doc, root),
                "apply_cogo_csv" => ExecuteCivilApplyCogoCsv(doc, root, bodyJson, dryRun, confirmToken),
                "create_alignment" => ExecuteCivilCreateAlignment(doc, root),
                "create_profile" => ExecuteCivilCreateProfile(doc, root),
                "add_pipe" => ExecuteCivilAddPipe(doc, root),
                "style_impact" => ExecuteCivilStyleImpact(doc, root, dryRun),
                "corridor_split_region" => ExecuteCivilCorridorSplitRegion(doc, root, bodyJson, dryRun, confirmToken),
                "corridor_merge_regions" => ExecuteCivilCorridorMergeRegions(doc, root, bodyJson, dryRun, confirmToken),
                McpMaterialAudit.Action => AuditMaterials(db, targetName, summaryOnly, page, pageSize, maxItems),
                "list_subassembly_catalog" => ExecuteCivilListSubassemblyCatalog(root),
                _ => throw new McpHttpException(
                    400,
                    "invalid_action",
                    $"Action Civil 3D không hợp lệ: '{action}'. Hãy dùng một trong các action được hỗ trợ (inspect, summary, stake_report, check_surfaces, rebuild, sync_fl_surfaces, test_fl_dynamic_sync, query_elevation, adjust_profile, adjust_sample_lines, export_cogo_csv, apply_cogo_csv, create_alignment, create_profile, add_pipe, style_impact, corridor_split_region, corridor_merge_regions, list_subassembly_catalog, audit_subassembly_materials, property_sets/schedule_tables).",
                    new Dictionary<string, object?> { ["invalid_action"] = action, ["nothing_ran"] = true })
            };
        }

        /// <summary>
        /// 1. Đọc & liệt kê chi tiết hoặc tóm tắt đối tượng Civil 3D trong bản vẽ với hỗ trợ lọc và phân trang.
        /// </summary>
        private static object InspectAllCivil3DData(
            Database db,
            JsonElement root,
            bool summaryOnly = false,
            string entityType = "",
            string targetName = "",
            int maxItems = 500,
            int page = 1,
            int pageSize = 50)
        {
            McpCivilInspectOptions opt = McpBridgeContractCore.ParseCivilInspectOptions(
                summaryOnly, entityType, targetName, maxItems, page, pageSize);

            using Transaction tr = db.TransactionManager.StartTransaction();
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            var nameCache = new CivilInspectNameCache();
            CivilInspectSummaryCounts counts = CollectCivilSummaryCounts(cdoc, tr, nameCache);

            var alignments = new List<object>();
            var sampleLineGroups = new List<object>();
            if (opt.WantAlignments)
                InspectAlignments(cdoc, tr, opt, nameCache, alignments, sampleLineGroups);

            List<object> surfaces = opt.WantSurfaces ? InspectSurfaces(cdoc, tr, opt) : new List<object>();
            List<object> assemblies = opt.WantAssemblies ? InspectAssemblies(cdoc, tr, nameCache) : new List<object>();
            List<object> corridors = opt.WantCorridors ? InspectCorridors(cdoc, tr, opt, nameCache) : new List<object>();
            var parcelSegments = new List<string>();
            List<object> parcels = opt.WantParcels ? InspectParcels(db, cdoc, tr, opt, parcelSegments) : new List<object>();
            List<object> pipeNetworks = opt.WantPipeNetworks ? InspectPipeNetworks(cdoc, tr, opt) : new List<object>();
            List<object> cogoPointsSample = (opt.WantCogoPoints && !opt.SummaryOnly)
                ? InspectCogoPoints(cdoc, tr, opt, counts.CogoPointCount)
                : new List<object>();

            tr.Commit();

            return new
            {
                status = "success",
                action = opt.SummaryOnly ? "summary" : "inspect_all",
                document = db.Filename,
                document_name = Path.GetFileName(db.Filename),
                summary_only = opt.SummaryOnly,
                entity_type = opt.EntityType,
                page = opt.Page,
                page_size = opt.PageSize,
                summary = new
                {
                    alignment_count = counts.AlignmentCount,
                    surface_count = counts.SurfaceCount,
                    corridor_count = counts.CorridorCount,
                    sample_line_group_count = counts.SampleLineGroupCount,
                    parcel_count = counts.ParcelCount,
                    pipe_network_count = counts.PipeNetworkCount,
                    cogo_point_count = counts.CogoPointCount,
                    assembly_count = counts.AssemblyCount
                },
                alignments = alignments,
                surfaces = surfaces,
                corridors = corridors,
                sample_line_groups = sampleLineGroups,
                parcels = parcels,
                parcel_segments = (opt.WantParcels && !opt.SummaryOnly) ? parcelSegments : new List<string>(),
                pipe_networks = pipeNetworks,
                cogo_points_sample = cogoPointsSample,
                assemblies = assemblies
            };
        }

        private sealed class CivilInspectNameCache
        {
            public Dictionary<ObjectId, string> Alignments { get; } = new();
            public Dictionary<ObjectId, string> Profiles { get; } = new();
            public Dictionary<ObjectId, string> Assemblies { get; } = new();

            public static string ResolveName<T>(
                ObjectId id,
                Transaction tr,
                Dictionary<ObjectId, string> cache,
                Func<T, string?> selector) where T : Autodesk.AutoCAD.DatabaseServices.DBObject
            {
                if (id.IsNull || id.IsErased) return "";
                if (cache.TryGetValue(id, out string? cached))
                    return cached;

                string resolved = "";
                try
                {
                    if (tr.GetObject(id, OpenMode.ForRead) is T obj)
                        resolved = selector(obj) ?? "";
                }
                catch { }
                cache[id] = resolved;
                return resolved;
            }
        }

        /// <summary>
        /// 4. Truy vấn cao độ Bề mặt (Surface) và Trắc dọc (Profile) theo danh sách tọa độ [X, Y] hoặc [Station, Offset].
        /// </summary>
        private static object QuerySurfaceAndProfileElevations(Database db, JsonElement root, string targetSurfaceName)
        {
            string surfaceName = GetStr(root, "surface_name", targetSurfaceName).Trim();
            string alignmentName = GetStr(root, "alignment_name", "").Trim();
            string profileName = GetStr(root, "profile_name", "").Trim();

            using Transaction tr = db.TransactionManager.StartTransaction();
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);

            CivSurface? surf = FindSurface(cdoc, tr, surfaceName, strictExactOnly: false, openMode: OpenMode.ForRead);
            Alignment? align = !string.IsNullOrWhiteSpace(alignmentName)
                ? FindAlignment(cdoc, tr, alignmentName, requireSampleLines: false, strictExactOnly: false, openMode: OpenMode.ForRead)
                : FindAlignment(cdoc, tr, "", requireSampleLines: false, strictExactOnly: false, openMode: OpenMode.ForRead);

            Profile? fgProf = ResolvePreferredProfile(align, tr, profileName);
            var results = new List<object>();

            QueryElevationsByPoints(root, surf, align, fgProf, results);
            if (align != null)
                QueryElevationsByStations(root, surf, align, fgProf, results);

            tr.Commit();
            return new
            {
                status = "success",
                action = "query_elevation",
                surface_name = surf?.Name ?? "",
                alignment_name = align?.Name ?? "",
                profile_name = fgProf?.Name ?? "",
                count = results.Count,
                results = results
            };
        }

        private static Profile? ResolvePreferredProfile(Alignment? align, Transaction tr, string profileName)
        {
            if (align == null) return null;
            Profile? fgProf = null;
            foreach (ObjectId pId in align.GetProfileIds())
            {
                if (tr.GetObject(pId, OpenMode.ForRead) is not Profile pr) continue;
                if (!string.IsNullOrWhiteSpace(profileName) && pr.Name.Equals(profileName, StringComparison.OrdinalIgnoreCase))
                    return pr;
                if (pr.ProfileType == ProfileType.FG && fgProf == null)
                    fgProf = pr;
            }
            return fgProf;
        }

        private static void QueryElevationsByPoints(
            JsonElement root, CivSurface? surf, Alignment? align, Profile? fgProf, List<object> results)
        {
            if (!root.TryGetProperty("points", out JsonElement ptsEl) || ptsEl.ValueKind != JsonValueKind.Array)
                return;

            foreach (JsonElement pt in ptsEl.EnumerateArray())
            {
                if (pt.ValueKind != JsonValueKind.Array) continue;
                var coords = new List<double>();
                foreach (JsonElement c in pt.EnumerateArray())
                {
                    if (c.TryGetDouble(out double d)) coords.Add(d);
                }
                if (coords.Count < 2) continue;

                double x = coords[0], y = coords[1];
                double? surfZ = null;
                if (surf != null)
                {
                    try { surfZ = Math.Round(surf.FindElevationAtXY(x, y), 3); } catch { }
                }

                double? sta = null, off = null, profZ = null;
                if (align != null)
                {
                    try
                    {
                        double s = 0, o = 0;
                        align.StationOffset(x, y, ref s, ref o);
                        sta = Math.Round(s, 3);
                        off = Math.Round(o, 3);
                        if (fgProf != null) profZ = TryGetProfileElevation(fgProf, s);
                    }
                    catch { }
                }

                results.Add(new
                {
                    x = Math.Round(x, 3),
                    y = Math.Round(y, 3),
                    surface_elevation = surfZ,
                    station = sta,
                    offset = off,
                    profile_elevation = profZ
                });
            }
        }

        private static void QueryElevationsByStations(
            JsonElement root, CivSurface? surf, Alignment align, Profile? fgProf, List<object> results)
        {
            if (!root.TryGetProperty("stations", out JsonElement stasEl) || stasEl.ValueKind != JsonValueKind.Array)
                return;

            foreach (JsonElement sEl in stasEl.EnumerateArray())
            {
                double sta = 0, off = 0;
                if (sEl.ValueKind == JsonValueKind.Number && sEl.TryGetDouble(out double sVal))
                {
                    sta = sVal;
                }
                else if (sEl.ValueKind == JsonValueKind.Object)
                {
                    sta = GetDbl(sEl, "station", 0.0);
                    off = GetDbl(sEl, "offset", 0.0);
                }
                else continue;

                double x = 0, y = 0;
                try { align.PointLocation(sta, off, ref x, ref y); } catch { }
                double? surfZ = null;
                if (surf != null)
                {
                    try { surfZ = Math.Round(surf.FindElevationAtXY(x, y), 3); } catch { }
                }
                double? profZ = TryGetProfileElevation(fgProf, sta);

                results.Add(new
                {
                    station = Math.Round(sta, 3),
                    offset = Math.Round(off, 3),
                    x = Math.Round(x, 3),
                    y = Math.Round(y, 3),
                    surface_elevation = surfZ,
                    profile_elevation = profZ
                });
            }
        }
    }
}
