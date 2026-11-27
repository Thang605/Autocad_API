// (C) Copyright 2026 by T27
// MCP Bridge — Gói 3: Xuất PDF gốc qua AutoCAD PlotEngine (POST /export-pdf) & COGO Points CSV (export_cogo_csv, apply_cogo_csv)
using System.Collections.Specialized;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.PlottingServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Shared.Mcp;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using Layout = Autodesk.AutoCAD.DatabaseServices.Layout;
using PlotType = Autodesk.AutoCAD.DatabaseServices.PlotType;

namespace Civil3DCsharp;

public partial class AT_McpBridgeServer
{
    private const string DefaultPdfPlotter = "DWG To PDF.pc3";
    private const string DefaultPdfMedia = "ISO_full_bleed_A3_(420.00_x_297.00_MM)";
    private const string DefaultPdfStyleSheet = "monochrome.ctb";

    private static object ExecuteExportPdfRequest(Document doc, string body)
    {
        using JsonDocument jdoc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
        JsonElement root = jdoc.RootElement;

        McpPathValidationResult pathCheck = McpFilePolicy.ValidateOutputPath(GetStr(root, "output_pdf_path", "").Trim(), new[] { ".pdf" }, GetAllowedFileRoots());
        if (!pathCheck.Ok) throw new McpHttpException(400, "invalid_output_path", pathCheck.ErrorMessage ?? "Đường dẫn xuất PDF không hợp lệ.", new() { ["nothing_ran"] = true });
        string fullTarget = pathCheck.NormalizedPath;
        string targetDir = Path.GetDirectoryName(fullTarget) ?? throw new McpHttpException(400, "invalid_output_path", "Không xác định được thư mục đích cho file PDF.", new() { ["nothing_ran"] = true });

        string reqLayout = GetStr(root, "layout_name", "").Trim();
        string reqPlotter = GetStr(root, "plotter", "").Trim(); if (string.IsNullOrWhiteSpace(reqPlotter)) reqPlotter = DefaultPdfPlotter;
        string reqMedia = GetStr(root, "media", "").Trim(); if (string.IsNullOrWhiteSpace(reqMedia)) reqMedia = DefaultPdfMedia;
        string rawCtb = GetStr(root, "plot_style_table", DefaultPdfStyleSheet).Trim();
        string reqCtb = string.Equals(rawCtb, "none", StringComparison.OrdinalIgnoreCase) ? "" : (string.IsNullOrWhiteSpace(rawCtb) ? DefaultPdfStyleSheet : rawCtb);
        string rawPlotType = GetStr(root, "plot_type", "").Trim().ToLowerInvariant();
        ParsePdfScaleOrThrow(GetStr(root, "scale", "fit").Trim(), out bool useFit, out double scaleNum, out double scaleDen, out string scaleLabel);

        if (PlotFactory.ProcessPlotState != ProcessPlotState.NotPlotting)
            throw new McpHttpException(409, "plot_busy", $"AutoCAD đang bận in ({PlotFactory.ProcessPlotState}). Vui lòng thử lại sau.", new() { ["nothing_ran"] = true });
        if (!ReferenceEquals(doc, Application.DocumentManager.MdiActiveDocument))
            throw new McpHttpException(409, "document_not_active", $"Không thể xuất PDF bằng PlotEngine cho bản vẽ nền '{doc.Name}'. Hãy kích hoạt bản vẽ này trước khi gọi /export-pdf.", new() { ["nothing_ran"] = true });

        Database db = doc.Database;
        string? savedLayout = null; try { savedLayout = LayoutManager.Current.CurrentLayout; } catch { }
        string lookupLayout = !string.IsNullOrWhiteSpace(reqLayout) ? reqLayout : (!string.IsNullOrWhiteSpace(savedLayout) ? savedLayout : "Model");
        ObjectId targetLayoutId = FindLayoutExactOrThrow(db, lookupLayout, out string resolvedLayout);

        Directory.CreateDirectory(targetDir);
        string stagingPath = Path.Combine(targetDir, $".{Path.GetFileName(fullTarget)}.{Guid.NewGuid():N}.tmp.pdf");
        object? savedBgPlot = null; bool bgPlotChanged = false, layoutSwitched = false;
        PlotSettings? plotSettings = null; PlotInfo? plotInfo = null;
        try
        {
            savedBgPlot = Application.GetSystemVariable("BACKGROUNDPLOT");
            Application.SetSystemVariable("BACKGROUNDPLOT", (short)0); bgPlotChanged = true;
            if (!string.Equals(savedLayout, resolvedLayout, StringComparison.OrdinalIgnoreCase))
            { LayoutManager.Current.CurrentLayout = resolvedLayout; layoutSwitched = true; }

            // Cấu hình PlotSettings + Validate PlotInfo trong Transaction ForRead và đóng TRƯỚC khi gọi PlotEngine
            (plotSettings, plotInfo, string resPlotter, string resMedia, string resCtb, string resPlotType) =
                PrepareValidatedPlotInfo(db, targetLayoutId, resolvedLayout, reqPlotter, reqMedia, reqCtb, rawPlotType, useFit, scaleNum, scaleDen);

            RunNativePlotToPdf(plotInfo, doc.Name, stagingPath);
            long fileSize = VerifyPdfStagingOrThrow(stagingPath);
            if (File.Exists(fullTarget)) File.Replace(stagingPath, fullTarget, null, ignoreMetadataErrors: true);
            else File.Move(stagingPath, fullTarget);

            return new { status = "success", pdf_path = fullTarget, layout_name = resolvedLayout, plotter = resPlotter, media = resMedia, plot_style_table = resCtb, plot_type = resPlotType, scale = scaleLabel, file_size_bytes = fileSize, verified_pdf_header = true, verified_pdf_eof = true };
        }
        finally
        {
            plotInfo?.Dispose(); plotSettings?.Dispose();
            if (layoutSwitched && !string.IsNullOrWhiteSpace(savedLayout)) try { LayoutManager.Current.CurrentLayout = savedLayout; } catch { }
            if (bgPlotChanged && savedBgPlot != null) try { Application.SetSystemVariable("BACKGROUNDPLOT", savedBgPlot); } catch { }
            try { if (File.Exists(stagingPath)) File.Delete(stagingPath); } catch { }
        }
    }

    private static (PlotSettings Ps, PlotInfo Pi, string Plotter, string Media, string Ctb, string PlotTypeLabel) PrepareValidatedPlotInfo(
        Database db, ObjectId layoutId, string layoutName, string reqPlotter, string reqMedia, string reqCtb,
        string rawPlotType, bool useFit, double scaleNum, double scaleDen)
    {
        PlotSettings? ps = null; PlotInfo? pi = null;
        try
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            if (tr.GetObject(layoutId, OpenMode.ForRead) is not Layout lo)
                throw new McpHttpException(404, "layout_not_found", $"Không đọc được layout '{layoutName}'.", new() { ["nothing_ran"] = true });

            ps = new PlotSettings(lo.ModelType); ps.CopyFrom(lo);
            PlotSettingsValidator psv = PlotSettingsValidator.Current;

            StringCollection devices = psv.GetPlotDeviceList();
            string resPlotter = FindInStringCollection(devices, reqPlotter)
                ?? throw new McpHttpException(400, "plotter_not_found", $"Không tìm thấy plotter '{reqPlotter}'. Khả dụng: [{SampleCollection(devices, 12)}].", new() { ["nothing_ran"] = true });
            psv.SetPlotConfigurationName(ps, resPlotter, null); psv.RefreshLists(ps);

            StringCollection mediaList = psv.GetCanonicalMediaNameList(ps);
            string resMedia = ResolveMediaName(psv, ps, mediaList, reqMedia)
                ?? throw new McpHttpException(400, "media_not_found", $"Không tìm thấy khổ giấy '{reqMedia}' trên '{resPlotter}'. Khả dụng: [{SampleCollection(mediaList, 10)}].", new() { ["nothing_ran"] = true });
            psv.SetCanonicalMediaName(ps, resMedia);

            string resCtb = "";
            if (!string.IsNullOrWhiteSpace(reqCtb))
            {
                StringCollection sheets = psv.GetPlotStyleSheetList();
                resCtb = FindInStringCollection(sheets, reqCtb)
                    ?? throw new McpHttpException(400, "plot_style_not_found", $"Không tìm thấy bảng nét in '{reqCtb}'. Khả dụng: [{SampleCollection(sheets, 12)}].", new() { ["nothing_ran"] = true });
            }
            psv.SetCurrentStyleSheet(ps, resCtb);

            PlotType pt = ResolvePlotTypeOrThrow(rawPlotType, lo.ModelType, out string resPlotType);
            psv.SetPlotType(ps, pt);
            if (pt != PlotType.Layout) try { psv.SetPlotCentered(ps, true); } catch { }
            if (useFit) { psv.SetUseStandardScale(ps, true); psv.SetStdScaleType(ps, StdScaleType.ScaleToFit); }
            else { psv.SetUseStandardScale(ps, false); psv.SetCustomPrintScale(ps, new CustomScale(scaleNum, scaleDen)); }

            pi = new PlotInfo { Layout = layoutId, OverrideSettings = ps };
            using (var piv = new PlotInfoValidator()) { piv.MediaMatchingPolicy = MatchingPolicy.MatchEnabled; piv.Validate(pi); }
            tr.Commit();
            return (ps, pi, resPlotter, resMedia, resCtb, resPlotType);
        }
        catch { pi?.Dispose(); ps?.Dispose(); throw; }
    }

    private static void RunNativePlotToPdf(PlotInfo plotInfo, string docName, string stagingPath)
    {
        using var progress = new PlotProgressDialog(false, 1, false);
        using PlotEngine engine = PlotFactory.CreatePublishEngine();
        progress.LowerPlotProgressRange = 0; progress.UpperPlotProgressRange = 100; progress.PlotProgressPos = 0; progress.IsVisible = false;
        progress.OnBeginPlot();
        bool plotStarted = false, docStarted = false, pageStarted = false, gfxStarted = false;
        try
        {
            engine.BeginPlot(progress, null); plotStarted = true;
            engine.BeginDocument(plotInfo, docName, null, 1, true, stagingPath); docStarted = true;
            progress.OnBeginSheet(); progress.LowerSheetProgressRange = 0; progress.UpperSheetProgressRange = 100; progress.SheetProgressPos = 0;
            using (var pageInfo = new PlotPageInfo())
            {
                engine.BeginPage(pageInfo, plotInfo, true, null); pageStarted = true;
                engine.BeginGenerateGraphics(null); gfxStarted = true;
                engine.EndGenerateGraphics(null); gfxStarted = false;
                engine.EndPage(null); pageStarted = false;
            }
            progress.SheetProgressPos = 100; progress.OnEndSheet();
            engine.EndDocument(null); docStarted = false;
        }
        finally
        {
            if (gfxStarted) try { engine.EndGenerateGraphics(null); } catch { }
            if (pageStarted) try { engine.EndPage(null); } catch { }
            if (docStarted) try { engine.EndDocument(null); } catch { }
            if (plotStarted) try { engine.EndPlot(null); } catch { }
            try { progress.OnEndPlot(); } catch { }
            try { progress.Destroy(); } catch { }
            try { engine.Destroy(); } catch { }
        }
    }

    private static long VerifyPdfStagingOrThrow(string stagingPath)
    {
        if (!File.Exists(stagingPath)) throw new McpHttpException(500, "pdf_not_created", "PlotEngine kết thúc nhưng không tạo ra file PDF tạm.");
        using var fs = new FileStream(stagingPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        long len = fs.Length;
        if (len < 10) throw new McpHttpException(500, "pdf_empty", $"File PDF xuất ra bị rỗng hoặc quá nhỏ ({len} byte).");
        byte[] head = new byte[5];
        fs.ReadExactly(head);
        if (head[0] != '%' || head[1] != 'P' || head[2] != 'D' || head[3] != 'F' || head[4] != '-')
            throw new McpHttpException(500, "pdf_invalid_header", "File PDF tạm không có chữ ký đầu '%PDF-'. Đã hủy thay thế file đích.");
        int tailCount = (int)Math.Min(len, 2048);
        fs.Seek(len - tailCount, SeekOrigin.Begin);
        byte[] tail = new byte[tailCount];
        fs.ReadExactly(tail);
        if (!Encoding.ASCII.GetString(tail).Contains("%%EOF", StringComparison.Ordinal))
            throw new McpHttpException(500, "pdf_missing_eof", "File PDF tạm thiếu dấu kết thúc '%%EOF'. Đã hủy thay thế file đích.");
        return len;
    }

    private static object ExecuteCivilExportCogoCsv(Document doc, JsonElement root)
    {
        string rawPath = GetStr(root, "output_csv_path", GetStr(root, "export_csv_path", "")).Trim();
        McpPathValidationResult pathCheck = McpFilePolicy.ValidateOutputPath(rawPath, new[] { ".csv" }, GetAllowedFileRoots());
        if (!pathCheck.Ok) throw new McpHttpException(400, "invalid_output_path", pathCheck.ErrorMessage ?? "Đường dẫn xuất CSV không hợp lệ.", new() { ["nothing_ran"] = true });

        string fullPath = pathCheck.NormalizedPath, groupName = GetStr(root, "group_name", "").Trim();
        McpDocumentMeta docMeta = McpDocumentTracker.GetDocumentMeta(doc);
        var (rows, units) = ReadCogoSnapshot(doc.Database, string.IsNullOrWhiteSpace(groupName) ? null : groupName, out string resolvedGroup);
        string sourceHash = McpCogoCsvCore.ComputeSnapshotHash(rows, units, docMeta.DocumentId);
        var csvMeta = new McpCogoCsvMetadata(units, docMeta.DocumentId, sourceHash, resolvedGroup, DateTime.UtcNow.ToString("O"));
        McpFilePolicy.WriteTextAtomic(fullPath, McpCogoCsvCore.FormatCsv(rows, csvMeta), new UTF8Encoding(true));

        return new { status = "success", action = "export_cogo_csv", exported_path = fullPath, point_count = rows.Count, units, document_id = docMeta.DocumentId, source_hash = sourceHash, group_name = resolvedGroup };
    }

    private static object ExecuteCivilApplyCogoCsv(Document doc, JsonElement root, string body, bool dryRun, string confirmToken)
    {
        string rawPath = GetStr(root, "input_csv_path", GetStr(root, "csv_path", "")).Trim();
        McpPathValidationResult pathCheck = McpFilePolicy.ValidateInputPath(rawPath, new[] { ".csv" }, GetAllowedFileRoots());
        if (!pathCheck.Ok) throw new McpHttpException(400, "invalid_input_path", pathCheck.ErrorMessage ?? "Đường dẫn CSV đầu vào không hợp lệ.", new() { ["nothing_ran"] = true });
        string fullPath = pathCheck.NormalizedPath;
        if (!File.Exists(fullPath)) throw new McpHttpException(404, "csv_not_found", $"Không tìm thấy file CSV: '{fullPath}'.", new() { ["nothing_ran"] = true });

        bool decimalComma = GetBool(root, "decimal_comma", false), allowCreate = GetBool(root, "allow_create", true), ignoreSourceHash = GetBool(root, "ignore_source_hash", false);
        string expectedUnits = GetStr(root, "expected_units", "").Trim(), expectedSourceHash = GetStr(root, "expected_source_hash", "").Trim();

        McpCogoCsvParseResult parsed = McpCogoCsvCore.ParseCsv(File.ReadAllText(fullPath, Encoding.UTF8), decimalComma, rejectFormulaInjection: true);
        if (!parsed.Ok)
            throw new McpHttpException(400, string.IsNullOrWhiteSpace(parsed.ErrorCode) ? "invalid_csv" : parsed.ErrorCode, parsed.ErrorMessage ?? "Nội dung CSV không hợp lệ.", new() { ["nothing_ran"] = true });
        if (string.IsNullOrWhiteSpace(expectedUnits)) expectedUnits = parsed.Metadata.Units;
        if (string.IsNullOrWhiteSpace(expectedSourceHash) && !ignoreSourceHash) expectedSourceHash = parsed.Metadata.SourceHash;

        McpDocumentMeta docMeta = McpDocumentTracker.GetDocumentMeta(doc);
        string groupFilter = GetStr(root, "group_name", "").Trim();
        if (string.IsNullOrWhiteSpace(groupFilter)) groupFilter = parsed.Metadata.GroupName;
        var (currentRows, units) = ReadCogoSnapshot(doc.Database, string.IsNullOrWhiteSpace(groupFilter) ? null : groupFilter, out _);
        McpCogoDiffPlan plan = McpCogoCsvCore.BuildDiffPlan(currentRows, parsed.Rows, units, docMeta.DocumentId,
            string.IsNullOrWhiteSpace(expectedUnits) ? null : expectedUnits, string.IsNullOrWhiteSpace(expectedSourceHash) ? null : expectedSourceHash, allowCreate);
        if (!plan.Ok)
            throw new McpHttpException(plan.ErrorCode is "units_mismatch" or "stale_source_hash" ? 409 : 400,
                string.IsNullOrWhiteSpace(plan.ErrorCode) ? "diff_plan_failed" : plan.ErrorCode, plan.ErrorMessage ?? "Không thể lập kế hoạch áp dụng COGO CSV.",
                new() { ["units"] = plan.Units, ["document_id"] = plan.DocumentId, ["source_hash"] = plan.SourceHash, ["nothing_ran"] = true });

        if (dryRun)
        {
            var (token, expiresUtc) = _confirmationStore.Issue("civil:apply_cogo_csv", docMeta.DocumentId,
                McpOperationJournal.ComputeCanonicalHash(body, McpConfirmationStore.NonPlanFields), plan.PlanFingerprint);
            return new { status = "dry_run", dry_run = true, action = "apply_cogo_csv", input_csv_path = fullPath, units = plan.Units, document_id = plan.DocumentId, source_hash = plan.SourceHash, update_count = plan.UpdateCount, create_count = plan.CreateCount, unchanged_count = plan.UnchangedCount, sample_diffs = plan.Items.Where(i => i.Action != "unchanged").Take(50).ToList(), plan_fingerprint = plan.PlanFingerprint, confirmation_token = token, expires_utc = expiresUtc.ToString("O") };
        }

        ValidateBulkConfirmationOrThrow("civil:apply_cogo_csv", docMeta, body, confirmToken, plan.PlanFingerprint);
        var (appliedTargets, skippedLocked, updatedCount, createdCount) = ApplyCogoPlanInTransaction(doc.Database, plan);
        if (updatedCount > 0 || createdCount > 0) try { doc.Editor.Regen(); } catch { }
        var (verifiedCount, mismatches) = VerifyCogoReadback(doc.Database, appliedTargets);

        return new { status = (mismatches.Count == 0 && skippedLocked.Count == 0) ? "success" : "partial", action = "apply_cogo_csv", input_csv_path = fullPath, units = plan.Units, document_id = plan.DocumentId, source_hash = plan.SourceHash, updated_count = updatedCount, created_count = createdCount, unchanged_count = plan.UnchangedCount, verified_count = verifiedCount, readback_mismatches = mismatches, skipped_locked = skippedLocked, undo_recorded = false };
    }

    private static (List<(McpCogoDiffItem Item, ObjectId Id)> Applied, List<object> Skipped, int Updated, int Created)
        ApplyCogoPlanInTransaction(Database db, McpCogoDiffPlan plan)
    {
        var applied = new List<(McpCogoDiffItem Item, ObjectId Id)>(); var skipped = new List<object>(); int updated = 0, created = 0;
        using Transaction tr = db.TransactionManager.StartTransaction();
        CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
        Dictionary<string, BulkLayerFlags> layers = ReadLayerFlagsMap(tr, db);
        var existingByNum = new Dictionary<uint, ObjectId>();
        foreach (ObjectId ptId in cdoc.CogoPoints)
            if (!ptId.IsNull && !ptId.IsErased && tr.GetObject(ptId, OpenMode.ForRead) is CogoPoint cp) existingByNum[cp.PointNumber] = ptId;

        foreach (McpCogoDiffItem item in plan.Items)
        {
            if (item.Action == "update")
            {
                if (!existingByNum.TryGetValue(item.PointNumber, out ObjectId ptId) || ptId.IsNull || ptId.IsErased || tr.GetObject(ptId, OpenMode.ForRead) is not CogoPoint cpRead)
                { skipped.Add(new { point_number = item.PointNumber, handle = item.Handle, reason = "point_not_found" }); continue; }
                string? lockReason = SafeGet(() => cpRead.IsSurveyPoint, false) ? "survey_point" : SafeGet(() => cpRead.IsLocked, false) ? "point_locked" : (layers.TryGetValue(cpRead.Layer ?? "0", out BulkLayerFlags lf) && lf.IsLocked ? "locked_layer" : null);
                if (lockReason != null) { skipped.Add(new { point_number = item.PointNumber, handle = cpRead.Handle.ToString(), reason = lockReason }); continue; }
                try
                {
                    if (tr.GetObject(ptId, OpenMode.ForWrite, false, false) is not CogoPoint cpWrite)
                    { skipped.Add(new { point_number = item.PointNumber, handle = cpRead.Handle.ToString(), reason = "write_open_failed" }); continue; }
                    cpWrite.Easting = item.NewEasting; cpWrite.Northing = item.NewNorthing; cpWrite.Elevation = item.NewElevation;
                    cpWrite.RawDescription = item.NewRawDescription ?? "";
                    if (!string.Equals(SafeGet(() => cpWrite.PointName, ""), item.NewPointName ?? "", StringComparison.Ordinal)) cpWrite.PointName = item.NewPointName ?? "";
                    updated++; applied.Add((item, ptId));
                }
                catch (System.Exception ex) { skipped.Add(new { point_number = item.PointNumber, handle = cpRead.Handle.ToString(), reason = ex.Message }); }
            }
            else if (item.Action == "create")
            {
                if (existingByNum.ContainsKey(item.PointNumber))
                    throw new McpHttpException(409, "point_number_conflict", $"Điểm số {item.PointNumber} đã tồn tại trong bản vẽ (ngoài PointGroup đang lọc).", new() { ["nothing_ran"] = true });
                ObjectId newId = cdoc.CogoPoints.Add(new Point3d(item.NewEasting, item.NewNorthing, item.NewElevation), item.NewRawDescription ?? "", false, false, true);
                if (!newId.IsNull && tr.GetObject(newId, OpenMode.ForWrite) is CogoPoint newCp)
                {
                    if (newCp.PointNumber != item.PointNumber) newCp.PointNumber = item.PointNumber;
                    if (!string.IsNullOrWhiteSpace(item.NewPointName)) newCp.PointName = item.NewPointName;
                    created++; applied.Add((item, newId));
                }
            }
        }
        tr.Commit();
        return (applied, skipped, updated, created);
    }

    private static (int Verified, List<object> Mismatches) VerifyCogoReadback(Database db, List<(McpCogoDiffItem Item, ObjectId Id)> applied)
    {
        int verified = 0; var mismatches = new List<object>(); const double tol = 1e-3;
        using Transaction tr = db.TransactionManager.StartTransaction();
        foreach (var (item, ptId) in applied)
        {
            if (ptId.IsNull || ptId.IsErased || tr.GetObject(ptId, OpenMode.ForRead) is not CogoPoint cp)
            { mismatches.Add(new { point_number = item.PointNumber, reason = "missing_after_commit" }); continue; }
            double de = Math.Abs(cp.Easting - item.NewEasting), dn = Math.Abs(cp.Northing - item.NewNorthing), dz = Math.Abs(cp.Elevation - item.NewElevation);
            string actualDesc = SafeGet(() => cp.RawDescription, "");
            if (cp.PointNumber == item.PointNumber && de <= tol && dn <= tol && dz <= tol && string.Equals(actualDesc, item.NewRawDescription ?? "", StringComparison.Ordinal)) verified++;
            else mismatches.Add(new { point_number = item.PointNumber, actual_point_number = cp.PointNumber, delta_easting = Math.Round(de, 6), delta_northing = Math.Round(dn, 6), delta_elevation = Math.Round(dz, 6), expected_raw_description = item.NewRawDescription ?? "", actual_raw_description = actualDesc });
        }
        tr.Commit();
        return (verified, mismatches);
    }

    private static (List<McpCogoPointRow> Rows, string Units) ReadCogoSnapshot(Database db, string? groupName, out string resolvedGroup)
    {
        var rows = new List<McpCogoPointRow>(); resolvedGroup = ""; string units = "Unknown";
        using Transaction tr = db.TransactionManager.StartTransaction();
        CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
        try { units = cdoc.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits.ToString(); } catch { }

        HashSet<uint>? allowedNums = null;
        if (!string.IsNullOrWhiteSpace(groupName))
        {
            var groups = new List<(string Name, PointGroup Group)>();
            foreach (ObjectId pgId in cdoc.PointGroups)
                if (!pgId.IsNull && !pgId.IsErased && tr.GetObject(pgId, OpenMode.ForRead) is PointGroup pg) groups.Add((pg.Name, pg));
            McpResolveResult<(string Name, PointGroup Group)> res = McpNameResolver.Resolve(groups, g => g.Name, null, groupName, false, false, "PointGroup");
            if (!res.Ok)
                throw new McpHttpException(res.Status == McpResolveStatus.Ambiguous ? 409 : 404,
                    res.Status == McpResolveStatus.Ambiguous ? "ambiguous_point_group" : "point_group_not_found",
                    res.ErrorMessage ?? $"Không tìm thấy PointGroup '{groupName}'.", new() { ["candidates"] = res.Candidates, ["nothing_ran"] = true });
            resolvedGroup = res.Value.Name;
            allowedNums = new HashSet<uint>(res.Value.Group.GetPointNumbers());
        }
        foreach (ObjectId ptId in cdoc.CogoPoints)
        {
            if (ptId.IsNull || ptId.IsErased || tr.GetObject(ptId, OpenMode.ForRead) is not CogoPoint cp) continue;
            if (allowedNums != null && !allowedNums.Contains(cp.PointNumber)) continue;
            rows.Add(new McpCogoPointRow(cp.PointNumber, cp.Easting, cp.Northing, cp.Elevation, SafeGet(() => cp.RawDescription, ""), SafeGet(() => cp.PointName, ""), cp.Handle.ToString()));
        }
        tr.Commit();
        return (rows, units);
    }

    private static ObjectId FindLayoutExactOrThrow(Database db, string requestedLayout, out string resolvedName)
    {
        var allNames = new List<string>();
        using Transaction tr = db.TransactionManager.StartTransaction();
        if (tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead) is DBDictionary layoutDict)
            foreach (DBDictionaryEntry entry in layoutDict)
            {
                if (tr.GetObject(entry.Value, OpenMode.ForRead) is not Layout lo) continue;
                allNames.Add(lo.LayoutName);
                if (string.Equals(lo.LayoutName, requestedLayout, StringComparison.OrdinalIgnoreCase) || string.Equals(entry.Key, requestedLayout, StringComparison.OrdinalIgnoreCase))
                { resolvedName = lo.LayoutName; tr.Commit(); return entry.Value; }
            }
        tr.Commit();
        throw new McpHttpException(404, "layout_not_found", $"Không tìm thấy layout '{requestedLayout}'. Hiện có: [{string.Join(", ", allNames)}].", new() { ["candidates"] = allNames, ["nothing_ran"] = true });
    }

    private static PlotType ResolvePlotTypeOrThrow(string raw, bool isModel, out string label)
    {
        string key = string.IsNullOrWhiteSpace(raw) ? (isModel ? "extents" : "layout") : raw;
        if (key == "layout" && isModel) throw new McpHttpException(400, "invalid_plot_type", "Không thể dùng plot_type='layout' trên Model; hãy dùng 'extents', 'limits' hoặc 'display'.", new() { ["nothing_ran"] = true });
        label = key;
        return key switch
        {
            "extents" => PlotType.Extents, "layout" => PlotType.Layout, "limits" => PlotType.Limits, "display" => PlotType.Display,
            _ => throw new McpHttpException(400, "invalid_plot_type", $"Giá trị plot_type không hợp lệ: '{raw}'. Chỉ hỗ trợ: extents, layout, limits, display.", new() { ["nothing_ran"] = true })
        };
    }

    private static void ParsePdfScaleOrThrow(string rawScale, out bool useFit, out double num, out double den, out string label)
    {
        string s = string.IsNullOrWhiteSpace(rawScale) ? "fit" : rawScale.Trim();
        if (string.Equals(s, "fit", StringComparison.OrdinalIgnoreCase)) { useFit = true; num = 1.0; den = 1.0; label = "fit"; return; }
        string[] parts = s.Split(':');
        if (parts.Length == 2 && double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out num) &&
            double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out den) && double.IsFinite(num) && double.IsFinite(den) && num > 0 && den > 0)
        { useFit = false; label = $"{num.ToString("0.######", CultureInfo.InvariantCulture)}:{den.ToString("0.######", CultureInfo.InvariantCulture)}"; return; }
        throw new McpHttpException(400, "invalid_scale", $"Giá trị scale không hợp lệ: '{rawScale}'. Chỉ hỗ trợ 'fit' hoặc '1:N' (VD: '1:100').", new() { ["nothing_ran"] = true });
    }

    private static string? FindInStringCollection(StringCollection items, string target)
    {
        foreach (string? item in items) if (!string.IsNullOrEmpty(item) && string.Equals(item, target, StringComparison.OrdinalIgnoreCase)) return item;
        return null;
    }

    private static string? ResolveMediaName(PlotSettingsValidator psv, PlotSettings ps, StringCollection canonicalList, string requested)
    {
        if (FindInStringCollection(canonicalList, requested) is string exact) return exact;
        string normReq = requested.Replace(' ', '_');
        foreach (string? c in canonicalList)
        {
            if (string.IsNullOrEmpty(c)) continue;
            if (string.Equals(c.Replace(' ', '_'), normReq, StringComparison.OrdinalIgnoreCase)) return c;
            try { string loc = psv.GetLocaleMediaName(ps, c); if (string.Equals(loc, requested, StringComparison.OrdinalIgnoreCase) || string.Equals(loc.Replace(' ', '_'), normReq, StringComparison.OrdinalIgnoreCase)) return c; } catch { }
        }
        return null;
    }

    private static string SampleCollection(StringCollection items, int max) =>
        string.Join(", ", items.Cast<string?>().Where(s => !string.IsNullOrEmpty(s)).Take(max));
}
