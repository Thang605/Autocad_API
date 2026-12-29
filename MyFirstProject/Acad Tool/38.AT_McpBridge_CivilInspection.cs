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
            string? confirmTokenArg = null,
            bool readLocked = false)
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
            bool stationQuery = McpStationQuery.Handles(action);
            bool specialized = action is McpMaterialAudit.Action or McpStationQuery.Action;
            if (specialized && !McpBridgePolicy.AllowsSpecializedRead(CurrentAccessMode, readLocked))
                throw new McpHttpException(403, "readonly_required",
                    "Dùng /civil với khóa đọc trong phiên ReadOnly hoặc FullAccess.");
            if (specialized && (GetBool(root, "rebuild", false) || GetBool(root, "draw_acad_table", false) ||
                !string.IsNullOrWhiteSpace(GetStr(root, "clone_to_name", "")) ||
                !string.IsNullOrWhiteSpace(GetStr(root, "export_csv_path", ""))))
                throw new McpHttpException(403, "read_only", "Truy vấn kiểm tra không nhận tùy chọn ghi.");
            Document doc = ResolveCivilTargetDocument(activeDoc, root,
                strictExactOnly: civilRisk != McpOperationRisk.Read || specialized || stationQuery);
            if (specialized || stationQuery)
            {
                string requested = GetStr(root, "document_name", GetStr(root, "drawing_name", ""));
                string actual = string.IsNullOrWhiteSpace(doc.Database.Filename) ? doc.Name : doc.Database.Filename;
                if (string.IsNullOrWhiteSpace(requested))
                    throw new McpHttpException(400, "target_required", "Cần document_name chính xác.");
                if (doc != activeDoc || !McpStationQuery.MatchesDrawing(requested, actual))
                    throw new McpHttpException(409, "document_mismatch", "Đích không trùng bản vẽ đã khóa.");
            }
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
                    QuerySurfaceAndProfileElevations(db, root, GetStr(root, "target_name", queryTarget), false),
                McpStationQuery.Action => QuerySurfaceAndProfileElevations(db, root, "", true),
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

        // Truy vấn theo WCS và lý trình thô. Phép đổi thuần không chọn mặt hoặc trắc dọc mặc định.
        private static object QuerySurfaceAndProfileElevations(Database db, JsonElement root, string targetSurfaceName,
            bool conversion)
        {
            string surfaceName = GetStr(root, "surface_name", targetSurfaceName).Trim();
            string alignmentName = GetStr(root, "alignment_name", "").Trim();
            string profileName = GetStr(root, "profile_name", "").Trim();
            string? missing = McpStationQuery.SourceError(root, alignmentName, surfaceName, profileName, conversion);
            if (missing != null)
                throw new McpHttpException(400, missing, "Chỉ rõ tuyến khi dùng lý trình hoặc trắc dọc, và nguồn khi tra cao độ.");

            using Transaction tr = db.TransactionManager.StartTransaction();
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            var zone = cdoc.Settings.DrawingSettings.UnitZoneSettings;
            string civilUnits = zone.DrawingUnits.ToString(), insunits = db.Insunits.ToString();
            string crs = zone.CoordinateSystemCode?.Trim() ?? "";
            string? error = McpStationQuery.Validate(root, civilUnits, insunits, crs, conversion);
            if (error != null)
                throw new McpHttpException(400, error, "Kiểm tra danh sách (1–1000 dòng), đơn vị và mã hệ tọa độ.",
                    new Dictionary<string, object?> { ["nothing_ran"] = true, ["civil_units"] = civilUnits,
                        ["insunits"] = insunits, ["coordinate_system"] = crs });

            Alignment? align = alignmentName.Length == 0 ? null :
                FindAlignment(cdoc, tr, alignmentName, requireSampleLines: false, strictExactOnly: true);
            CivSurface? surf = conversion || surfaceName.Length == 0 ? null :
                FindSurface(cdoc, tr, surfaceName, strictExactOnly: true);
            if (alignmentName.Length > 0 && !alignmentName.Equals(align?.Name, StringComparison.OrdinalIgnoreCase))
                throw new McpHttpException(404, "alignment_not_found", "Không khớp tên tuyến.");
            if (!conversion && surfaceName.Length > 0 && !surfaceName.Equals(surf?.Name, StringComparison.OrdinalIgnoreCase))
                throw new McpHttpException(404, "surface_not_found", "Không khớp tên mặt.");
            Profile? fgProf = conversion || profileName.Length == 0 ? null : FindQueryProfile(align!, tr, profileName);
            var results = QueryRows(root, align, surf, fgProf, round: !conversion);
            int failed = 0;
            foreach (var row in results) if (row.error_code != null) failed++;
            var response = new
            {
                status = failed == 0 ? "success" : failed == results.Count ? "error" : "partial",
                error_count = failed, read_only = true,
                action = conversion ? McpStationQuery.Action : "query_elevation",
                civil_units = civilUnits, insunits, coordinate_system = crs,
                units_checked = conversion || root.TryGetProperty("expected_units", out _),
                coordinate_system_checked = root.TryGetProperty("expected_coordinate_system", out _),
                surface_name = surf?.Name ?? "", alignment_name = align?.Name ?? "", profile_name = fgProf?.Name ?? "",
                count = results.Count, results
            };
            tr.Commit();
            return response;
        }

        private static Profile FindQueryProfile(Alignment align, Transaction tr, string name)
        {
            Profile? match = null;
            foreach (ObjectId id in align.GetProfileIds())
            {
                if (id.IsNull || id.IsErased || tr.GetObject(id, OpenMode.ForRead) is not Profile profile ||
                    !name.Equals(profile.Name, StringComparison.OrdinalIgnoreCase)) continue;
                if (match != null) throw new McpHttpException(409, "ambiguous_profile", "Tên trắc dọc không duy nhất.");
                match = profile;
            }
            return match ?? throw new McpHttpException(404, "profile_not_found", "Không tìm thấy trắc dọc trên tuyến đã chọn.");
        }

        private static List<McpStationQuery.Row> QueryRows(JsonElement root, Alignment? align,
            CivSurface? surface, Profile? profile, bool round = true)
        {
            (double, double) Locate(double station, double offset)
            {
                double x = double.NaN, y = double.NaN;
                align!.PointLocation(station, offset, ref x, ref y);
                return (x, y);
            }
            (double, double) Project(double x, double y)
            {
                double station = double.NaN, offset = double.NaN;
                align!.StationOffset(x, y, ref station, ref offset);
                return (station, offset);
            }
            return McpStationQuery.Read(root, align == null ? null : Locate, align == null ? null : Project,
                surface == null ? null : surface.FindElevationAtXY, profile == null ? null : profile.ElevationAt, round);
        }
    }
}
