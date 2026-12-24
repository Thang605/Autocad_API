using Civil3D.Assistant;
using System.Text.Json.Nodes;

internal sealed class FakeBridge : IBridgeClient
{
    public BridgeSession? Session { get; set; } = new() { Pid = 123, Port = 20000, BuildId = "test", StartedUtc = "start" };
    public int Writes, Reconciles;
    public bool WizardCompleted;
    public bool ThrowAfterCommit, Unknown, TamperReadback;
    public long Revision = 4;
    public JsonObject Profile = Checks.Args("{\"status\":\"ok\",\"document_id\":\"doc-A\",\"handle\":\"AB\",\"name\":\"Thiết kế\",\"profile_type\":\"FG\",\"revision\":4,\"pvis\":[{\"index\":0,\"station\":0,\"elevation\":10},{\"index\":1,\"station\":100,\"elevation\":20},{\"index\":2,\"station\":200,\"elevation\":15}]}");
    public JsonObject Result = new() { ["status"] = "success", ["undo_recorded"] = true };

    public Task<JsonObject> ConnectAsync(int? pid, CancellationToken ct) => Task.FromResult(new JsonObject { ["status"] = "ok" });
    public Task<JsonObject> RequestAsync(string route, JsonObject args, CancellationToken ct)
    {
        Checks.That(args.Text("expected_document_id") == "doc-A", "request remains bound to document A");
        if (route == "/assistant/road-preview")
        {
            var preview = args.Copy();
            preview["points"] ??= JsonNode.Parse("[[100,50]]");
            preview["status"] = "ok"; preview["revision"] = Revision;
            return Task.FromResult(preview);
        }
        if (route == "/assistant/road-apply")
        {
            if (args.Number("expected_revision") != Revision)
                return Task.FromResult(new JsonObject { ["status"] = "error", ["nothing_ran"] = true });
            Writes++; Revision++;
            Result = new() { ["status"] = "success", ["handle"] = "AC", ["wizard_queued"] = args.Text("kind") == "intersection" };
            if (ThrowAfterCommit) throw new HttpRequestException("Lost response");
            return Task.FromResult(Result.Copy());
        }
        if (route == "/assistant/road-read")
            return Task.FromResult(new JsonObject { ["status"] = "ok", ["found"] = WizardCompleted, ["document_id"] = "doc-A",
                ["name"] = "Road B", ["handle"] = "AC", ["entity_count"] = 1,
                ["segments"] = JsonNode.Parse(TamperReadback ? "[[3,4,1,2]]" : "[[1,2,3,4]]") });
        if (route == "/assistant/profile")
        {
            var snapshot = Profile.Copy(); snapshot["revision"] = Revision;
            if (TamperReadback && Writes > 0) snapshot["pvis"]![2]!["elevation"] = 999.0;
            return Task.FromResult(snapshot);
        }
        if (route == "/assistant/profile-shift")
        {
            Writes++;
            if (args.Number("expected_revision") != Revision)
                return Task.FromResult(new JsonObject { ["status"] = "error", ["error_code"] = "stale_revision", ["nothing_ran"] = true });
            double delta = args["delta"]!.GetValue<double>();
            foreach (var pvi in Profile["pvis"]!.AsArray())
            {
                double station = pvi!["station"]!.GetValue<double>();
                if ((args["start"] == null || station >= args["start"]!.GetValue<double>()) &&
                    (args["end"] == null || station <= args["end"]!.GetValue<double>()))
                    pvi["elevation"] = pvi["elevation"]!.GetValue<double>() + delta;
            }
            Revision++;
            if (ThrowAfterCommit) throw new HttpRequestException("Lost response after commit");
            return Task.FromResult(Result.Copy());
        }
        if (route == "/assistant/profile-catalog")
            return Task.FromResult(JsonData.Object("""
                {
                  "status":"ok","document_id":"doc-A","insertion_units":"Meters","civil_units":"Meters",
                  "profile_styles":["0.TN","1.TK"],"profile_label_sets":["_No Labels","Duong do"],
                  "profile_view_styles":["TDTN GT 1-1000"],"profile_view_band_sets":[{"name":"TRẮC DỌC DO THI","bottom_bands":[{"index":0,"band_type":"ProfileData","band_style":"Cao độ tự nhiên","show_labels":true},{"index":1,"band_type":"ProfileData","band_style":"Cao độ thiết kế","show_labels":true}]}],
                  "alignments":[{"handle":"A1","name":"Tuyen 1","starting_station":0,"ending_station":200,"horizontal_curves":[{"index":1,"kind":"SCS","start_station":70,"end_station":150,"arc_start_station":90,"arc_end_station":130,"bisector_p_station":110,"radius":250}]}]
                }
                """));
        if (route == "/assistant/profile-redraw-preview")
        {
            var preview = args.Copy();
            preview["status"] = "ok"; preview["kind"] = "profile_redraw";
            preview["document_id"] = "doc-A"; preview["revision"] = Revision;
            preview["alignment_name"] = "Tuyen 1"; preview["view_name"] = args.Text("view_name");
            preview["effect"] = "Vẽ lại khung trắc dọc TD-Tuyen1, cập nhật EG từ S1 và PVI đường đỏ FG.";
            preview["band_bindings"] = JsonNode.Parse("""
                [{"side":"bottom","index":0,"band_type":"ProfileData","band_style":"Cao độ tự nhiên","show_labels":true,"profile1_role":"EG","profile2_role":"FG","use_sample_line_group":true},
                 {"side":"bottom","index":1,"band_type":"ProfileData","band_style":"Cao độ thiết kế","show_labels":true,"profile1_role":"FG","profile2_role":"EG","use_sample_line_group":true}]
                """);
            preview["preview_rows"] = JsonNode.Parse("""
                [["Tuyến","Tuyen 1 (A1)","0.000 → 200.000 m","Khớp cọc P1 = 110.000 m"],
                 ["Đường tự nhiên","TN-Tuyen1","Mặt S1","Tạo động (0.TN)"],
                 ["Đường đỏ FG","Thiết kế (AB)","3 PVI","Vẽ lại 3 PVI, L=40 m tại Km0+110"],
                 ["Khung & Bảng","TD-Tuyen1","Thay PV0 tại [500, 1200]","TDTN GT 1-1000 / TRẮC DỌC DO THI (2 hàng)"]]
                """);
            return Task.FromResult(preview);
        }
        if (route == "/assistant/profile-redraw-apply")
        {
            if (args.Number("expected_revision") != Revision)
                return Task.FromResult(new JsonObject { ["status"] = "error", ["error_code"] = "stale_revision", ["nothing_ran"] = true });
            Writes++; Revision++;
            Result = new() { ["status"] = "success", ["view_handle"] = "PV1", ["eg_handle"] = "EG1", ["fg_handle"] = "AB", ["undo_recorded"] = true };
            if (ThrowAfterCommit) throw new HttpRequestException("Lost response after profile redraw");
            return Task.FromResult(Result.Copy());
        }
        if (route == "/assistant/profile-redraw-read")
        {
            double zMid = TamperReadback ? 99.0 : 13.5;
            return Task.FromResult(JsonData.Object($$"""
                {
                  "status":"ok","document_id":"doc-A","alignment_handle":"A1",
                  "replaced_view_erased":true,
                  "view":{"handle":"PV1","name":"TD-Tuyen1","style":"TDTN GT 1-1000","layer":"01_TRAC_DOC","location":[500,1200],"station_start":0,"station_end":200,"elevation_min":8,"elevation_max":18,"visible_profiles":["EG1","AB"]},
                  "eg":{"handle":"EG1","name":"TN-Tuyen1","style":"0.TN","layer":"01_TRAC_DOC","is_dynamic_surface":true,"surface_handle":"S1","surface_max_diff":0.0001},
                  "fg":{"handle":"AB","name":"Thiết kế","style":"1.TK","layer":"01_TRAC_DOC","pvis":[
                    {"index":0,"station":0,"elevation":10,"curve_length":0},
                    {"index":1,"station":110,"elevation":{{zMid.ToString(System.Globalization.CultureInfo.InvariantCulture)}},"curve_length":40},
                    {"index":2,"station":200,"elevation":11,"curve_length":0}
                  ]},
                  "bands":[
                    {"side":"bottom","index":0,"band_type":"ProfileData","band_style":"Cao độ tự nhiên","show_labels":true,"profile1_handle":"EG1","profile2_handle":"AB","sample_line_group_handle":"SLG1"},
                    {"side":"bottom","index":1,"band_type":"ProfileData","band_style":"Cao độ thiết kế","show_labels":true,"profile1_handle":"AB","profile2_handle":"EG1","sample_line_group_handle":"SLG1"}
                  ]
                }
                """));
        }
        return Task.FromResult(new JsonObject { ["status"] = "ok", ["document_id"] = "doc-A" });
    }
    public Task<JsonObject> OperationAsync(string id, CancellationToken ct)
    {
        Reconciles++;
        return Task.FromResult(new JsonObject { ["status"] = "ok",
            ["operation_status"] = Unknown ? "Running" : "Committed", ["result"] = Result.Copy() });
    }
}
