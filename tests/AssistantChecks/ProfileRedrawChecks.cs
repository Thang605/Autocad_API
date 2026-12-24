using System.Text.Json.Nodes;
using Civil3D.Assistant;

internal static class ProfileRedrawChecks
{
    public static async Task Run(string root)
    {
        CheckPviGeometryAndParabolaMath();
        CheckHorizontalCurveBisectorCoordination();
        CheckSurveyVsDesignBandRules();
        await CheckPlanApplyReconcileAndTamper(root);
    }

    private static void CheckPviGeometryAndParabolaMath()
    {
        var pvis = JsonNode.Parse("""
            [
              {"station":0,"elevation":10,"curve_length":0},
              {"station":100,"elevation":14,"curve_length":40},
              {"station":200,"elevation":10,"curve_length":0}
            ]
            """)!.AsArray();
        var checkedPvis = ProfileRedrawRules.ValidateAndComputePvis(pvis, 0, 200);
        Checks.That(checkedPvis.Count == 3 &&
            Math.Abs(checkedPvis[1]!.AsObject()["grade_in_pct"]!.GetValue<double>() - 4.0) < 1e-6 &&
            Math.Abs(checkedPvis[1]!.AsObject()["grade_out_pct"]!.GetValue<double>() + 4.0) < 1e-6,
            "tính đúng độ dốc vào/ra (%) tại đỉnh PVI");
        double apexZ = ProfileRedrawRules.ElevationAt(pvis, 100);
        Checks.That(Math.Abs(apexZ - 13.6) < 1e-6, "tính đúng cao độ thực trên parabol đối xứng tại đỉnh cong đứng");

        var endpointCurve = JsonNode.Parse("""[{"station":0,"elevation":10,"curve_length":20},{"station":100,"elevation":12,"curve_length":0}]""")!.AsArray();
        bool failed = false;
        try { ProfileRedrawRules.ValidateAndComputePvis(endpointCurve, 0, 100); } catch (ArgumentException) { failed = true; }
        Checks.That(failed, "chặn cong đứng tại PVI đầu/cuối");

        var overlap = JsonNode.Parse("""
            [
              {"station":0,"elevation":10,"curve_length":0},
              {"station":50,"elevation":12,"curve_length":60},
              {"station":90,"elevation":11,"curve_length":40},
              {"station":150,"elevation":10,"curve_length":0}
            ]
            """)!.AsArray();
        failed = false;
        try { ProfileRedrawRules.ValidateAndComputePvis(overlap, 0, 150); } catch (ArgumentException) { failed = true; }
        Checks.That(failed, "chặn hai đường cong đứng chồng lấn");
    }

    private static void CheckHorizontalCurveBisectorCoordination()
    {
        var curves = JsonNode.Parse("""
            [{"index":1,"kind":"SCS","start_station":70,"end_station":150,"arc_start_station":90,"arc_end_station":130,"bisector_p_station":110,"radius":250}]
            """)!.AsArray();
        var offCenter = JsonNode.Parse("""
            [{"station":0,"elevation":10,"curve_length":0},{"station":100,"elevation":13,"curve_length":40},{"station":200,"elevation":11,"curve_length":0}]
            """)!.AsArray();
        var auditOff = ProfileRedrawRules.AuditHorizontalCoordination(offCenter, curves);
        Checks.That(auditOff.Warnings.Count == 1 &&
            Math.Abs(auditOff.Items[0]!.AsObject()["bisector_p_station"]!.GetValue<double>() - 110) < 1e-6 &&
            Math.Abs(auditOff.Items[0]!.AsObject()["deviation_m"]!.GetValue<double>() + 10) < 1e-6 &&
            !auditOff.Items[0]!.AsObject()["matched_bisector_p"]!.GetValue<bool>(),
            "cảnh báo rõ lý trình PVI, cọc phân giác P và độ lệch khi PVI trong cong nằm chưa trùng P");

        var aligned = JsonNode.Parse("""
            [{"station":0,"elevation":10,"curve_length":0},{"station":110,"elevation":13,"curve_length":40},{"station":200,"elevation":11,"curve_length":0}]
            """)!.AsArray();
        var auditAligned = ProfileRedrawRules.AuditHorizontalCoordination(aligned, curves);
        Checks.That(auditAligned.Warnings.Count == 0 &&
            auditAligned.Items[0]!.AsObject()["matched_bisector_p"]!.GetValue<bool>(),
            "xác nhận đạt phối hợp bình đồ - trắc dọc khi PVI trùng cọc phân giác P");
    }

    private static void CheckSurveyVsDesignBandRules()
    {
        var designBands = JsonNode.Parse("""
            [
              {"side":"bottom","index":0,"band_type":"ProfileData","band_style":"Cao độ tự nhiên","show_labels":true},
              {"side":"bottom","index":1,"band_type":"ProfileData","band_style":"Cao độ thiết kế","show_labels":true},
              {"side":"bottom","index":2,"band_type":"VerticalGeometry","band_style":"Độ dốc đường đỏ","show_labels":true}
            ]
            """)!.AsArray();
        bool rejected = false;
        try { ProfileRedrawRules.ValidateBandBindings("none", designBands, ["EG/EG", "EG/EG"]); }
        catch (ArgumentException) { rejected = true; }
        Checks.That(rejected, "chặn gán cao độ khảo sát EG vào hàng bảng thiết kế hoặc hình học đường đỏ khi chưa có FG");

        var surveyBands = JsonNode.Parse("""
            [
              {"side":"bottom","index":0,"band_type":"ProfileData","band_style":"Cao độ tự nhiên","show_labels":true},
              {"side":"bottom","index":1,"band_type":"ProfileData","band_style":"Khoảng cách lẻ","show_labels":true},
              {"side":"bottom","index":2,"band_type":"HorizontalGeometry","band_style":"Bình đồ tuyến","show_labels":true}
            ]
            """)!.AsArray();
        var mappedSurvey = ProfileRedrawRules.ValidateBandBindings("none", surveyBands, ["EG/EG", "EG/EG"]);
        Checks.That(mappedSurvey.Count == 3 && mappedSurvey[0]!.AsObject().Text("pair") == "EG/EG",
            "cho phép bộ bảng khảo sát tự nhiên liên kết đúng nguồn EG");

        var mappedDesign = ProfileRedrawRules.ValidateBandBindings("create_layout", designBands, ["EG/FG", "FG/EG"]);
        Checks.That(mappedDesign.Count == 3 &&
            mappedDesign[1]!.AsObject().Text("pair") == "FG/EG" &&
            mappedDesign[2]!.AsObject().Text("profile1_role") == "FG",
            "liên kết đúng cặp nguồn EG/FG và VerticalGeometry=FG cho trắc dọc thiết kế");
    }

    private static async Task CheckPlanApplyReconcileAndTamper(string root)
    {
        var bridge = new FakeBridge();
        var plans = new ProfilePlans(bridge, Path.Combine(root, "profile-redraw"));
        var request = JsonData.Object("""
            {
              "alignment_handle": "A1",
              "eg_mode": "create_from_surface",
              "surface_handle": "S1",
              "eg_name": "TN-Tuyen1",
              "eg_style": "0.TN",
              "eg_label_set": "_No Labels",
              "fg_mode": "redraw_pvis",
              "fg_profile_handle": "AB",
              "fg_style": "1.TK",
              "fg_label_set": "Duong do",
              "pvis": [
                {"station":0,"elevation":10,"curve_length":0},
                {"station":110,"elevation":13.5,"curve_length":40},
                {"station":200,"elevation":11,"curve_length":0}
              ],
              "view_mode": "recreate_existing",
              "replace_view_handle": "PV0",
              "view_name": "TD-Tuyen1",
              "location": [500, 1200],
              "layer": "01_TRAC_DOC",
              "view_style": "TDTN GT 1-1000",
              "band_set": "TRẮC DỌC DO THI",
              "sample_line_group_handle": "SLG1",
              "data_bands": ["EG/FG", "FG/EG"]
            }
            """);
        var plan = await plans.PrepareRedrawAsync("doc-A", request, default);
        Checks.That(plan.Text("status") == "awaiting_approval" && plan.Text("kind") == "profile_redraw" &&
            bridge.Writes == 0 && plan["preview_rows"]!.AsArray().Count >= 4,
            "xem trước kế hoạch vẽ lại trắc dọc tuyến không ghi vào DWG");

        var verified = await plans.ApplyAsync(plan.Text("plan_id"), true, default);
        Checks.That(verified.Text("status") == "verified" && verified.Text("kind") == "profile_redraw" && bridge.Writes == 1,
            "duyệt kế hoạch vẽ lại trắc dọc ghi 1 lần và hậu kiểm độc lập khung, Band Set, EG và PVI FG");

        bridge = new FakeBridge { ThrowAfterCommit = true };
        plans = new ProfilePlans(bridge, Path.Combine(root, "profile-redraw-reconcile"));
        plan = await plans.PrepareRedrawAsync("doc-A", request, default);
        var recovered = await plans.ApplyAsync(plan.Text("plan_id"), true, default);
        Checks.That(recovered.Text("status") == "verified" && bridge.Writes == 1 && bridge.Reconciles == 1,
            "mất phản hồi sau khi vẽ lại trắc dọc tự đối soát journal mà không ghi lặp");

        bridge = new FakeBridge { TamperReadback = true };
        plans = new ProfilePlans(bridge, Path.Combine(root, "profile-redraw-tamper"));
        plan = await plans.PrepareRedrawAsync("doc-A", request, default);
        var mismatch = await plans.ApplyAsync(plan.Text("plan_id"), true, default);
        Checks.That(mismatch.Text("status") == "verification_failed",
            "hậu kiểm phát hiện sai lệch khung/Band/PVI sau khi vẽ lại trắc dọc");
    }
}
