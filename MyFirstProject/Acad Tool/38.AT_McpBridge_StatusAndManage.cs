// (C) Copyright 2026 by T27
// MCP Bridge — Trạng thái (/status), dọn bản vẽ (/clear), quản lý (/manage) & tóm tắt Civil 3D nhanh
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Acad_Tool;
using MyFirstProject.Shared.Mcp;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace Civil3DCsharp
{
    public partial class AT_McpBridgeServer
    {
        private static object BuildStatusPayload(Document doc)
        {
            Database db = doc.Database;
            McpDocumentMeta meta = McpDocumentTracker.GetDocumentMeta(doc);
            int entityCount = 0;
            var layers = new List<string>();
            object? civilSummary = null;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                foreach (ObjectId lid in lt)
                {
                    if (tr.GetObject(lid, OpenMode.ForRead) is LayerTableRecord ltr)
                        layers.Add(ltr.Name);
                }

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                foreach (ObjectId id in ms)
                {
                    if (!id.IsErased) entityCount++;
                }

                if (KhoiDongMcpBridgeForm.SavedIncludeCivilInStatus)
                    civilSummary = BuildCivil3DSummarySafe(db, tr);

                tr.Commit();
            }

            List<object> openDocs = BuildOpenDocumentsSummary(doc);

            return new
            {
                status = "connected",
                service = "autocad-mcp-csharp-bridge",
                bridge_version = BridgeVersion,
                build_id = BuildId,
                started_utc = _startedUtc,
                assembly_version = AssemblyVersion,
                access_mode = CurrentAccessMode.ToString(),
                require_destructive_confirmation = RequireDestructiveConfirmation,
                pid = Environment.ProcessId,
                port = _activePort,
                document_id = meta.DocumentId,
                revision = meta.Revision,
                active_document = doc.Name,
                full_path = meta.FullPath,
                modelspace_entity_count = entityCount,
                open_documents = openDocs,
                civil3d_summary = civilSummary,
                layers = layers
            };
        }

        private static List<object> BuildOpenDocumentsSummary(Document activeTarget)
        {
            var openDocs = new List<object>();
            try
            {
                foreach (Document d in Application.DocumentManager)
                {
                    try
                    {
                        Database ddb = d.Database;
                        McpDocumentMeta dm = McpDocumentTracker.GetDocumentMeta(d);
                        CivilDocument cdoc = CivilDocument.GetCivilDocument(ddb);
                        openDocs.Add(new
                        {
                            document_id = dm.DocumentId,
                            revision = dm.Revision,
                            name = dm.Name,
                            full_path = dm.FullPath,
                            is_active = ReferenceEquals(d, activeTarget),
                            alignment_count = cdoc.GetAlignmentIds().Count,
                            surface_count = cdoc.GetSurfaceIds().Count,
                            corridor_count = cdoc.CorridorCollection.Count
                        });
                    }
                    catch { }
                }
            }
            catch { }
            return openDocs;
        }

        private static int CountModelSpaceEntities(Database db)
        {
            int count = 0;
            using Transaction tr = db.TransactionManager.StartTransaction();
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            foreach (ObjectId id in ms)
            {
                if (!id.IsErased) count++;
            }
            tr.Commit();
            return count;
        }

        private static void EnsureDestructiveConfirmationOrThrow(
            Document doc, string operation, string body, string confirmToken, int entityCount, string tag)
        {
            if (!RequireDestructiveConfirmation && string.IsNullOrWhiteSpace(confirmToken))
                return;

            McpDocumentMeta meta = McpDocumentTracker.GetDocumentMeta(doc);
            string reqHash = McpOperationJournal.ComputeCanonicalHash(body, McpConfirmationStore.NonPlanFields);
            string planFpNow = ComputePlanFingerprint(meta.DocumentId, meta.Revision, entityCount, tag);
            McpConfirmationCheck chk = _confirmationStore.ValidateAndConsume(confirmToken, operation, meta.DocumentId, reqHash, planFpNow);
            if (!chk.Ok)
            {
                int httpStatus = chk.State == McpConfirmationState.Missing ? 400 : 409;
                string errCode = chk.State == McpConfirmationState.Missing
                    ? "confirmation_required"
                    : $"confirmation_{chk.State.ToString().ToLowerInvariant()}";
                throw new McpHttpException(httpStatus, errCode,
                    chk.Message ?? "Xác nhận thao tác xóa hàng loạt không hợp lệ.",
                    new Dictionary<string, object?>
                    {
                        ["confirmation_state"] = chk.State.ToString(),
                        ["document_id"] = meta.DocumentId,
                        ["revision"] = meta.Revision,
                        ["entity_count"] = entityCount,
                        ["nothing_ran"] = true
                    });
            }
        }

        private static object ExecuteClearRequest(Document doc, string body, bool dryRun, string confirmToken)
        {
            Database db = doc.Database;
            McpDocumentMeta meta = McpDocumentTracker.GetDocumentMeta(doc);
            int entityCount = CountModelSpaceEntities(db);

            if (dryRun)
            {
                string reqHash = McpOperationJournal.ComputeCanonicalHash(body, McpConfirmationStore.NonPlanFields);
                string planFp = ComputePlanFingerprint(meta.DocumentId, meta.Revision, entityCount, "clear");
                var (token, expiresUtc) = _confirmationStore.Issue("/clear", meta.DocumentId, reqHash, planFp);
                return new
                {
                    status = "dry_run",
                    dry_run = true,
                    action = "clear",
                    document = doc.Name,
                    entity_count = entityCount,
                    document_id = meta.DocumentId,
                    revision = meta.Revision,
                    plan_fingerprint = planFp,
                    confirmation_token = token,
                    confirmation_expires_utc = expiresUtc.ToString("O"),
                    require_destructive_confirmation = RequireDestructiveConfirmation
                };
            }

            EnsureDestructiveConfirmationOrThrow(doc, "/clear", body, confirmToken, entityCount, "clear");

            int count = 0;
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                foreach (ObjectId id in ms)
                {
                    if (tr.GetObject(id, OpenMode.ForWrite, false, true) is Entity ent)
                    {
                        ent.Erase();
                        count++;
                    }
                }
                tr.Commit();
            }
            doc.Editor.Regen();
            return new { status = "success", deleted_count = count };
        }

        private static object ExecuteManageRequest(Document doc, string body, bool dryRun = false, string confirmToken = "")
        {
            using JsonDocument jdoc = JsonDocument.Parse(body);
            string act = GetStr(jdoc.RootElement, "action", "").ToLowerInvariant();
            string fpath = GetStr(jdoc.RootElement, "file_path", "");

            if (act.StartsWith("civil", StringComparison.Ordinal))
            {
                string subAction = act.Contains(':') ? act.Substring(act.IndexOf(':') + 1) : act.Replace("civil_", "").Replace("civil", "");
                if (string.IsNullOrWhiteSpace(subAction)) subAction = "inspect";
                string extraJson = (!string.IsNullOrWhiteSpace(fpath) && fpath.TrimStart().StartsWith("{")) ? fpath : body;
                return ExecuteCivilRequest(doc, extraJson, subAction, fpath, dryRun, confirmToken);
            }

            if (act == "zoom_extents")
            {
                doc.SendStringToExecute("._ZOOM _Extents\n", true, false, false);
                try { PostMessageW(Application.MainWindow.Handle, WM_NULL, IntPtr.Zero, IntPtr.Zero); } catch { }
                return new { status = "success", action = "zoom_extents" };
            }

            if (act == "save")
            {
                if (!string.IsNullOrWhiteSpace(fpath))
                {
                    McpPathValidationResult pathCheck = McpFilePolicy.ValidateOutputPath(
                        fpath, new[] { ".dwg", ".dxf", ".dwt" }, GetAllowedFileRoots());
                    if (!pathCheck.Ok)
                    {
                        throw new McpHttpException(400, "invalid_output_path",
                            pathCheck.ErrorMessage ?? $"Đường dẫn lưu bản vẽ không hợp lệ: {fpath}",
                            new Dictionary<string, object?> { ["nothing_ran"] = true });
                    }
                    string abs = pathCheck.NormalizedPath;
                    string? parentDir = Path.GetDirectoryName(abs);
                    if (!string.IsNullOrWhiteSpace(parentDir))
                        Directory.CreateDirectory(parentDir);
                    doc.Database.SaveAs(abs, DwgVersion.Current);
                    return new { status = "success", action = "save_as", saved_path = abs };
                }

                doc.SendStringToExecute("._QSAVE\n", true, false, false);
                return new { status = "success", action = "save", document = doc.Name };
            }

            throw new McpHttpException(400, "invalid_action",
                $"Action không hỗ trợ qua HTTP /manage: '{act}'.",
                new Dictionary<string, object?> { ["invalid_action"] = act, ["nothing_ran"] = true });
        }

        public static string GetQuickCivilSummaryText()
        {
            try
            {
                Document? doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return "Chưa mở bản vẽ.";
                Database db = doc.Database;
                using Transaction tr = db.TransactionManager.StartTransaction();
                CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
                int aligns = cdoc.GetAlignmentIds().Count;
                int surfs = cdoc.GetSurfaceIds().Count;
                int corrs = cdoc.CorridorCollection.Count;
                int sites = cdoc.GetSiteIds().Count;
                int nets = cdoc.GetPipeNetworkIds().Count;
                int cogoCount = 0;
                try { cogoCount = (int)cdoc.CogoPoints.Count; } catch { }

                var stats = CollectAlignmentSummaryStats(cdoc, tr);
                int parcels = CountTotalParcels(cdoc, tr);

                tr.Commit();
                return $"Tuyến (Alignment): {aligns} | Trắc dọc (Profile): {stats.ProfileCount} | Bề mặt (Surface): {surfs} | Corridor: {corrs}\n"
                     + $"Nhóm cọc (SLGroup): {stats.SampleLineGroupCount} ({stats.SampleLineCount} cọc) | Trắc ngang (SectionView): {stats.SectionViewCount} | Parcel: {parcels} (Site: {sites}) | Mạng cống: {nets} | CogoPoint: {cogoCount}";
            }
            catch (System.Exception ex)
            {
                return $"Không đọc được dữ liệu Civil 3D: {ex.Message}";
            }
        }

        private static object? BuildCivil3DSummarySafe(Database db, Transaction tr)
        {
            try
            {
                CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
                var alStats = CollectAlignmentSummaryStats(cdoc, tr);
                var surfaceNames = new List<string>();
                foreach (ObjectId sId in cdoc.GetSurfaceIds())
                {
                    if (!sId.IsNull && !sId.IsErased && tr.GetObject(sId, OpenMode.ForRead) is CivSurface surf)
                        surfaceNames.Add(surf.Name);
                }

                var corridorNames = new List<string>();
                foreach (ObjectId cId in cdoc.CorridorCollection)
                {
                    if (!cId.IsNull && !cId.IsErased && tr.GetObject(cId, OpenMode.ForRead) is Corridor corr)
                        corridorNames.Add(corr.Name);
                }

                int siteCount = 0, parcelCount = 0;
                foreach (ObjectId siteId in cdoc.GetSiteIds())
                {
                    if (siteId.IsNull || siteId.IsErased) continue;
                    siteCount++;
                    if (tr.GetObject(siteId, OpenMode.ForRead) is Site site)
                        parcelCount += site.GetParcelIds().Count;
                }

                var pipeNetworkNames = new List<string>();
                int pipeCount = 0, structureCount = 0;
                foreach (ObjectId netId in cdoc.GetPipeNetworkIds())
                {
                    if (!netId.IsNull && !netId.IsErased && tr.GetObject(netId, OpenMode.ForRead) is Network net)
                    {
                        pipeNetworkNames.Add(net.Name);
                        pipeCount += net.GetPipeIds().Count;
                        structureCount += net.GetStructureIds().Count;
                    }
                }

                int cogoPointCount = 0, assemblyCount = 0;
                try { cogoPointCount = (int)cdoc.CogoPoints.Count; } catch { }
                try { assemblyCount = cdoc.AssemblyCollection.Count; } catch { }

                return new
                {
                    alignment_count = alStats.Names.Count,
                    alignments = alStats.Names,
                    profile_count = alStats.ProfileCount,
                    profile_view_count = alStats.ProfileViewCount,
                    surface_count = surfaceNames.Count,
                    surfaces = surfaceNames,
                    corridor_count = corridorNames.Count,
                    corridors = corridorNames,
                    sample_line_group_count = alStats.SampleLineGroupCount,
                    sample_line_count = alStats.SampleLineCount,
                    section_view_group_count = alStats.SectionViewGroupCount,
                    section_view_count = alStats.SectionViewCount,
                    site_count = siteCount,
                    parcel_count = parcelCount,
                    pipe_network_count = pipeNetworkNames.Count,
                    pipe_networks = pipeNetworkNames,
                    pipe_count = pipeCount,
                    structure_count = structureCount,
                    cogo_point_count = cogoPointCount,
                    assembly_count = assemblyCount
                };
            }
            catch (System.Exception ex)
            {
                return new { error = ex.Message };
            }
        }

        private static (List<string> Names, int ProfileCount, int ProfileViewCount, int SampleLineGroupCount, int SampleLineCount, int SectionViewGroupCount, int SectionViewCount)
            CollectAlignmentSummaryStats(CivilDocument cdoc, Transaction tr)
        {
            var names = new List<string>();
            int profs = 0, pvs = 0, slgs = 0, sls = 0, svgs = 0, svs = 0;
            foreach (ObjectId aId in cdoc.GetAlignmentIds())
            {
                if (aId.IsNull || aId.IsErased || tr.GetObject(aId, OpenMode.ForRead) is not Alignment al) continue;
                names.Add(al.Name);
                profs += al.GetProfileIds().Count;
                pvs += al.GetProfileViewIds().Count;
                foreach (ObjectId gId in al.GetSampleLineGroupIds())
                {
                    if (gId.IsNull || gId.IsErased) continue;
                    slgs++;
                    if (tr.GetObject(gId, OpenMode.ForRead) is SampleLineGroup grp)
                    {
                        sls += grp.GetSampleLineIds().Count;
                        svgs += grp.SectionViewGroups.Count;
                        foreach (SectionViewGroup svg in grp.SectionViewGroups)
                            svs += svg.GetSectionViewIds().Count;
                    }
                }
            }
            return (names, profs, pvs, slgs, sls, svgs, svs);
        }

        private static int CountTotalParcels(CivilDocument cdoc, Transaction tr)
        {
            int parcels = 0;
            foreach (ObjectId sId in cdoc.GetSiteIds())
            {
                if (!sId.IsNull && !sId.IsErased && tr.GetObject(sId, OpenMode.ForRead) is Site site)
                    parcels += site.GetParcelIds().Count;
            }
            return parcels;
        }
    }
}
