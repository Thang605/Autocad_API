using System.Text.Json.Nodes;

namespace Civil3D.Assistant;

public sealed class ToolEngine(IBridgeClient bridge, ProfilePlans plans, LibrarySearch library)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string _documentId = "";

    public async Task<JsonObject> CallAsync(string name, JsonObject args, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { return await DispatchAsync(name, args, ct); }
        finally { _gate.Release(); }
    }

    private async Task<JsonObject> DispatchAsync(string name, JsonObject args, CancellationToken ct)
    {
        if (name == "library_search") return library.Search(args.Text("query"));
        if (name == "civil_connect")
        {
            plans.DiscardPreviews();
            _documentId = "";
            var connection = await bridge.ConnectAsync(args["pid"]?.GetValue<int>(), ct);
            if (connection.Text("status") != "ok") return connection;
            var payload = new JsonObject { ["document_name"] = args.Text("document_name") };
            var context = (await bridge.RequestAsync("/assistant/context", payload, ct)).RequireSuccess();
            context["recent_operations"] = plans.Recent(context.Text("document_id"));
            _documentId = context.Text("document_id");
            connection["context"] = context; connection["pending_operations"] = plans.Pending();
            return connection;
        }
        if (_documentId.Length == 0) throw new InvalidOperationException("Dùng civil_connect trước để chọn đúng phiên/bản vẽ.");
        if (name is "civil_plan_alignment" or "civil_plan_crossing_road" or "civil_plan_intersection")
            return await plans.PrepareRoadAsync(_documentId, name, args, ct);
        if (name == "civil_plan_profile_redraw")
            return await plans.PrepareRedrawAsync(_documentId, args, ct);
        if (name == "civil_plan_profile_shift")
            return await plans.PrepareAsync(_documentId, args.Text("handle"), args["delta"]!.GetValue<double>(),
                args["start"]?.GetValue<double>(), args["end"]?.GetValue<double>(), ct);
        if (name == "civil_apply_plan") return await plans.ApplyAsync(args.Text("plan_id"), args["approved"]?.GetValue<bool>() == true, ct);
        if (name == "civil_reconcile") return await plans.ReconcileAsync(args.Text("operation_id"), ct, _documentId);
        var bound = new JsonObject { ["document_id"] = _documentId, ["expected_document_id"] = _documentId };
        if (name == "civil_context")
        {
            var context = await bridge.RequestAsync("/assistant/context", bound, ct);
            if (context.Text("status") != "error" && context.Text("document_id") != _documentId)
                return JsonData.Error("wrong_document", "Bản vẽ thay đổi. Hãy kết nối lại.");
            context["recent_operations"] = plans.Recent(context.Text("document_id"));
            return context;
        }
        if (name == "civil_profile")
        {
            bound["handle"] = args.Text("handle");
            return await bridge.RequestAsync("/assistant/profile", bound, ct);
        }
        if (name == "civil_profile_catalog")
        {
            bound["alignment_handle"] = args.Text("alignment_handle");
            bound["alignment_name"] = args.Text("alignment_name");
            return await bridge.RequestAsync("/assistant/profile-catalog", bound, ct);
        }
        if (name == "civil_inspect")
        {
            bound["action"] = "inspect"; bound["summary_only"] = true;
            bound["entity_type"] = args.Text("entity_type");
            bound["target_name"] = args.Text("target");
            bound["page"] = Math.Max(1, args["page"]?.GetValue<int>() ?? 1);
            bound["page_size"] = 30;
            var result = await bridge.RequestAsync("/civil", bound, ct);
            return PaginateInspection(result, (int)bound.Number("page"));
        }
        if (name == "civil_surface_check")
        {
            bound["action"] = "check_surfaces";
            return await bridge.RequestAsync("/civil", bound, ct);
        }
        if (name == "civil_property_sets")
        {
            string action = args.Text("action");
            if (action is not ("list_definitions" or "get_values" or "list_schedule_styles" or "list_schedule_tables"))
                throw new ArgumentException("Chỉ hỗ trợ đọc Property Set ở công cụ này.");
            bound["action"] = action; bound["handles"] = args["handles"]?.DeepClone() ?? new JsonArray();
            bound["page"] = Math.Max(1, args["page"]?.GetValue<int>() ?? 1); bound["page_size"] = 30;
            return await bridge.RequestAsync("/propsets", bound, ct);
        }
        throw new ArgumentException("Công cụ không được hỗ trợ: " + name);
    }

    internal static JsonObject PaginateInspection(JsonObject result, int page)
    {
        var totals = new JsonObject();
        foreach (string group in new[] { "alignments", "surfaces", "corridors", "sample_line_groups", "parcels", "pipe_networks", "assemblies" })
        {
            if (result[group] is not JsonArray all) continue;
            totals[group] = all.Count;
            long offset = ((long)page - 1) * 30;
            result[group] = new JsonArray(all.Skip((int)Math.Min(int.MaxValue, offset)).Take(30).Select(n => n?.DeepClone()).ToArray());
        }
        result["adapter_pagination"] = new JsonObject { ["page"] = page, ["page_size"] = 30, ["group_totals"] = totals };
        return result;
    }
}
