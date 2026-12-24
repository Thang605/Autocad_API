using System.Text.Json.Nodes;
using MyFirstProject.Assistant;
using Civil3D.Assistant;

internal static partial class Program
{
    private static void CheckRecovery(AssistantControl control, string path)
    {
        var saved = AssistantSettings.Load(path);
        new AssistantSettings { Provider = "antigravity", ProviderTimeoutSeconds = 30 }.Save(path);
        control.ReloadConfiguration();
        try
        {
            var status = Field<Label>(control, "_status");
            var send = Field<Button>(control, "_send");
            var stop = Field<Button>(control, "_stop");
            Receive(control, new() { ["type"] = "busy", ["value"] = true });
            Receive(control, new() { ["type"] = "progress", ["text"] = "Đang gọi civil_surface_check…", ["tool"] = "civil_surface_check",
                ["step"] = 3, ["limit"] = 12 });
            if (!status.Text.Contains("00:00") || !status.Text.Contains("Surface") || !status.Text.Contains("3/12"))
                throw new Exception("Thiếu tên công cụ hoặc thời gian chờ trên giao diện");
            Advance(12);
            if (!status.Text.Contains("00:12")) throw new Exception("Đồng hồ công cụ không cập nhật");
            Capture(control, Path.Combine(Path.GetDirectoryName(path)!, "progress.png"));
            Receive(control, new() { ["type"] = "tool_result", ["tool"] = "civil_surface_check", ["elapsed_ms"] = 1250,
                ["result"] = new JsonObject { ["status"] = "ok" } });
            if (!Field<RichTextBox>(control, "_history").Text.Contains("1,25 s")) throw new Exception("Thiếu thời gian từng công cụ");
            Receive(control, new() { ["type"] = "disconnected", ["text"] = "Mất kết nối giả lập" });
            if (!send.Enabled || stop.Enabled || !Field<Button>(control, "_reconnect").Enabled || status.Text.Contains("Đang gọi"))
                throw new Exception("Giao diện chưa phục hồi sau khi mất kết nối");
            void Advance(int seconds) => typeof(AssistantControl).GetMethod("UpdateProgressAt",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(control, [TimeSpan.FromSeconds(seconds)]);
            typeof(AssistantControl).GetField("_pendingAction", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .SetValue(control, "voice_start");
            Receive(control, new() { ["type"] = "busy", ["value"] = true });
            Receive(control, new() { ["type"] = "voice", ["state"] = "recording" });
            Advance(33);
            if (!stop.Enabled || send.Enabled) throw new Exception("Không tính thời gian thu âm vào thời gian chờ AI");
            Receive(control, new() { ["type"] = "voice", ["state"] = "idle" });
            Receive(control, new() { ["type"] = "busy", ["value"] = false });
            foreach (bool manual in new[] { false, true })
            {
                Receive(control, new() { ["type"] = "busy", ["value"] = true });
                Receive(control, new() { ["type"] = "progress", ["phase"] = "acp_start", ["text"] = "Đang xử lý" });
                Receive(control, new() { ["type"] = "acp_permission", ["id"] = "test", ["text"] = "Run mcp_civil3d_preview_civil_surface_check" });
                if (!Field<FlowLayoutPanel>(control, "_permissionBar").Visible || !stop.Enabled) throw new Exception("Không dừng được khi chờ cấp quyền");
                if (!Descendants(Field<FlowLayoutPanel>(control, "_permissionBar")).OfType<Button>().Any(b => b.Text == "Cho phép cả phiên"))
                    throw new Exception("Thiếu nút Cho phép cả phiên để tránh hỏi quyền lặp lại");
                if (manual)
                {
                    Capture(control, Path.Combine(Path.GetDirectoryName(path)!, "permission.png"));
                    stop.PerformClick();
                }
                Advance(manual ? 3 : 33);
                if (!send.Enabled || stop.Enabled || Field<FlowLayoutPanel>(control, "_permissionBar").Visible)
                    throw new Exception("Dừng hoặc hết hạn phải mở khóa và xóa yêu cầu cấp quyền cũ");
            }
            var redrawPlan = JsonData.Object("""
                {
                  "type":"approval",
                  "plan":{
                    "kind":"profile_redraw","alignment_name":"Tuyến 1","view_name":"TD-Tuyen1",
                    "effect":"Vẽ lại trắc dọc tuyến theo mẫu TRẮC DỌC DO THI.",
                    "preview_rows":[
                      ["Tuyến","Tuyến 1 (A1)","0 → 200 m","PVI trùng cọc P1 = 110 m"],
                      ["Đường đỏ","TK-Tuyen1","3 PVI","Parabol L=40 m"],
                      ["Khung & Bảng","TD-Tuyen1","[500, 1200]","TDTN GT 1-1000 / 2 hàng Band"]
                    ]
                  }
                }
                """);
            Receive(control, redrawPlan);
            var grid = Descendants(control).OfType<DataGridView>().Single();
            if (grid.Rows.Count != 3 || grid.Columns[0].HeaderText != "Hạng mục")
                throw new Exception("Tab Kế hoạch chưa hiển thị bảng xem trước vẽ lại trắc dọc tuyến");
            Receive(control, new() { ["type"] = "result", ["result"] = new JsonObject { ["status"] = "cancelled", ["kind"] = "profile_redraw", ["message"] = "Đã hủy thử" } });
            Console.WriteLine("PASS: đồng hồ, thời gian công cụ, Cho phép cả phiên, bảng xem trước vẽ lại trắc dọc, Dừng, mất kết nối và hết hạn");
        }
        finally { saved.Save(path); control.ReloadConfiguration(); }
    }
}
