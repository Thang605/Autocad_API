using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Shared.Civil;
using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using CivilEntity = Autodesk.Civil.DatabaseServices.Entity;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3DCsharp;

public partial class AT_McpBridgeServer
{
    private static object BuildAssistantContext(Document doc)
    {
        Database db = doc.Database;
        using Transaction tr = db.TransactionManager.StartTransaction();
        var selected = new List<object>();
        bool isActive = doc.UnmanagedObject == Application.DocumentManager.MdiActiveDocument?.UnmanagedObject;
        ObjectId[] ids = [];
        if (isActive)
        {
            PromptSelectionResult implied = doc.Editor.SelectImplied();
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
        }
        foreach (ObjectId id in ids.Take(100))
        {
            if (id.IsNull || !id.IsValid || id.IsErased || tr.GetObject(id, OpenMode.ForRead) is not CadEntity entity) continue;
            selected.Add(new { handle = entity.Handle.ToString(), type = entity.GetType().Name,
                layer = entity.Layer, name = entity is CivilEntity civil ? SafeGet(() => civil.Name, "") : "" });
        }
        var relations = new List<object>();
        var warnings = new List<string>();
        string? coordinateSystem = null, civilUnits = null;
        bool truncated = false;
        try
        {
            CivilDocument civil = CivilDocument.GetCivilDocument(db);
            // Access known settings at runtime; different host releases may omit these properties.
            object zone = civil.Settings.DrawingSettings.UnitZoneSettings;
            coordinateSystem = zone.GetType().GetProperty("CoordinateSystemCode")?.GetValue(zone)?.ToString();
            civilUnits = zone.GetType().GetProperty("DrawingUnits")?.GetValue(zone)?.ToString();
            if (string.IsNullOrWhiteSpace(coordinateSystem)) warnings.Add("Hệ tọa độ chưa gán hoặc API host không trả mã.");
            foreach (ObjectId id in civil.GetAlignmentIds())
            {
                if (relations.Count >= 200) { truncated = true; break; }
                if (id.IsNull || !id.IsValid || id.IsErased || tr.GetObject(id, OpenMode.ForRead) is not Alignment alignment) continue;
                foreach (ObjectId profileId in alignment.GetProfileIds())
                {
                    if (relations.Count >= 200) { truncated = true; break; }
                    if (profileId.IsNull || !profileId.IsValid || profileId.IsErased ||
                        tr.GetObject(profileId, OpenMode.ForRead) is not Profile profile) continue;
                    relations.Add(new { kind = "alignment_profile", alignment = alignment.Handle.ToString(),
                        alignment_name = alignment.Name, profile = profile.Handle.ToString(), profile_name = profile.Name });
                    // SurfaceId is supported for surface profiles on hosts that expose it.
                    if (profile.ProfileType == ProfileType.EG &&
                        profile.GetType().GetProperty("SurfaceId")?.GetValue(profile) is ObjectId surfaceId &&
                        !surfaceId.IsNull && surfaceId.IsValid && !surfaceId.IsErased)
                        relations.Add(new { kind = "surface_profile", surface = surfaceId.Handle.ToString(),
                            profile = profile.Handle.ToString() });
                }
            }
            foreach (ObjectId id in civil.CorridorCollection)
            {
                if (relations.Count >= 200) { truncated = true; break; }
                if (id.IsNull || !id.IsValid || id.IsErased || tr.GetObject(id, OpenMode.ForRead) is not Corridor corridor) continue;
                foreach (Baseline baseline in corridor.Baselines)
                {
                    if (relations.Count >= 200) { truncated = true; break; }
                    try
                    {
                        relations.Add(new { kind = "corridor_baseline", corridor = corridor.Handle.ToString(),
                            corridor_name = corridor.Name, baseline = baseline.Name,
                            alignment = baseline.AlignmentId.IsNull ? null : baseline.AlignmentId.Handle.ToString(),
                            profile = baseline.ProfileId.IsNull ? null : baseline.ProfileId.Handle.ToString() });
                    }
                    catch (System.Exception) { warnings.Add("Baseline FeatureLine: chưa đọc quan hệ tuyến/Profile cho " + corridor.Name); }
                }
            }
        }
        catch (System.Exception ex) { warnings.Add("Ngữ cảnh Civil chưa đầy đủ: " + ex.Message); }
        tr.Commit();
        return new
        {
            status = "ok", document_name = doc.Name, active = isActive,
            insertion_units = db.Insunits.ToString(), civil_units = civilUnits,
            coordinate_system = coordinateSystem, coordinate_space = "WCS; station = raw station",
            selected, selection_count = ids.Length, selection_truncated = ids.Length > 100,
            selection_available = isActive, relationships = relations, relationships_truncated = truncated,
            warnings, supported_write_workflows = new[] { "profile_shift_with_approval_and_readback", "profile_redraw_with_approval_and_readback", "alignment_create", "intersection_wizard_with_readback" }
        };
    }

    private static object ReadAssistantProfile(Document doc, JsonElement root) =>
        AssistantProfileService.Read(doc.Database, GetStr(root, "handle", ""));

    private static object ShiftAssistantProfile(Document doc, JsonElement root)
    {
        if (GetBool(root, "dry_run", false))
            throw new McpHttpException(400, "preview_separate", "Dùng civil_plan_profile_shift để xem trước.", new() { ["nothing_ran"] = true });
        // These expectations must be supplied even by direct HTTP callers.
        if (string.IsNullOrWhiteSpace(GetStr(root, "expected_document_id", "")) ||
            GetNullableLong(root, "expected_revision") == null ||
            string.IsNullOrWhiteSpace(GetStr(root, "operation_id", "")))
            throw new McpHttpException(400, "missing_write_binding",
                "Cần expected_document_id, expected_revision và operation_id.", new() { ["nothing_ran"] = true });
        return AssistantProfileService.Shift(doc.Database, root);
    }
}
