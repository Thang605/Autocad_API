using System.IO.Compression;
using System.Text;
using P = MyFirstProject.Shared.Civil.Catalogs.RoadPackageProfile;

internal static class PackageChecks
{
    public static void Run()
    {
        var dir = Directory.CreateTempSubdirectory("PKT_kiểm_");
        try
        {
            string path = Path.Combine(dir.FullName, "LeDat_KhongTarget_V2 - CT KH-BMT.pkt");
            using var normal = Shoulder();
            File.WriteAllBytes(path, normal.ToArray());
            Reject(() => P.Open(path, P.Shoulder, false).Dispose(), "tin cậy");
            Reject(() => P.Open(path, "khác", true).Dispose(), "vai trò");
            Reject(() => P.Open(path, P.Shoulder, true).Dispose(), "SHA-256");
            P.CheckContents(normal, P.Shoulder);
            foreach (var bad in new[] { "../a.cfg", "dir\\a", "C:ads", "bad.dll", "x.exe", "a.ps1", "a.xaml", "A.ATC" })
            {
                using var invalid = Shoulder(extra: bad);
                Reject(() => P.CheckContents(invalid, P.Shoulder), "thành phần");
            }
            using var feet = Shoulder(units: "ft");
            Reject(() => P.CheckContents(feet, P.Shoulder), "đơn vị");
            using var lost = Shoulder(code: "P_Khac");
            Reject(() => P.CheckContents(lost, P.Shoulder), "P_Ranh");
            using var type = Shoulder(widthType: "long");
            Reject(() => P.CheckContents(type, P.Shoulder), "B_Le");
            using var preview = Shoulder(preview: "<Other/>");
            Reject(() => P.CheckContents(preview, P.Shoulder), "PreviewData");
            using var external = Shoulder(external: "<DotNetClass Assembly=\"extra.dll\">Other</DotNetClass>");
            Reject(() => P.CheckContents(external, P.Shoulder), "mã ngoài");
            CheckHooks();
            CheckLibrary(path);
        }
        finally { dir.Delete(true); }
    }

    private static void CheckHooks()
    {
        P.CheckEdge(P.Lane, -1, 4.25, -.03, 1, ["P_MD"], -4.25, -.1275);
        P.CheckEdge(P.Shoulder, 1, 1.5, -.04, 1, ["P_Ranh"], 1.5, -.06);
        Reject(() => P.CheckEdge(P.Lane, -1, 4.25, -.03, 1, ["P_MD"], -3.5, -.105), "P_MD");
        Reject(() => P.CheckEdge(P.Shoulder, 1, 1, -.05, 0, ["P_Ranh"], 0, 0), "P_Ranh");
        Reject(() => P.CheckEdge(P.Shoulder, 1, 1, -.05, 1, [], 1, -.05), "P_Ranh");
        Reject(() => P.CheckEdge(P.Shoulder, 1, 1, -.05, 1, ["P_Ranh"], 1, double.NaN), "P_Ranh");
        Reject(() => P.CheckEdge(P.Lane, -1, 3.5, -.02, 1, ["P_MD"], 3.5, -.07), "P_MD");
    }

    // Tuỳ chọn: ba đường dẫn cục bộ phân cách bằng ; không đưa PKT vào kho mã.
    private static void CheckLibrary(string temp)
    {
        var paths = Environment.GetEnvironmentVariable("ROAD_TEST_PKTS")?.Split(';');
        if (paths == null) { Console.WriteLine("Chưa đặt ROAD_TEST_PKTS: bỏ qua 3 gói thực."); return; }
        if (paths.Length != 3) throw new InvalidOperationException("Cần ba đường dẫn PKT.");
        var roles = new[] { P.Lane, P.Shoulder, P.Slope };
        for (int i = 0; i < roles.Length; ++i)
        {
            var role = roles[i];
            using var approved = P.Open(paths[i], role, true);
            Reject(() => P.Open(paths[i], roles[(i + 1) % 3], true).Dispose(), "SHA-256");
            File.WriteAllBytes(temp, File.ReadAllBytes(paths[i]));
            using (var held = P.Open(temp, role, true))
            {
                if (held.OriginalPath != temp || held.Hash != approved.Hash) throw new Exception("Sai tệp đã xác minh.");
                if (OperatingSystem.IsWindows())
                {
                    try { using var w = File.OpenWrite(temp); throw new Exception("Không khóa ghi khi nạp."); }
                    catch (IOException) { }
                }
            }
            File.AppendAllText(temp, "đã thay đổi");
            Reject(() => P.Open(temp, role, true).Dispose(), "SHA-256");
        }
    }

    private static MemoryStream Shoulder(string units = "m", string code = "P_Ranh", string? extra = null,
        string widthType = "double", string external = "", string preview = "<PreviewData><Superelevation/></PreviewData>")
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Put(string name, string payload)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), Encoding.UTF8);
                writer.Write(payload);
            }
            const string id = "19e0b16c353e49959a0571a3c319e065";
            Put(id + ".atc", $"""
                <Category><Tools><Tool Name="LeDat_KhongTarget_V1"><ItemID idValue="6172efc2-8aef-4036-87ba-883770d94d3d"/>
                <Data><Units>{units}</Units><AeccDbSubassembly><DotNetClass Assembly="{id}.xaml">Subassembly.LeDat_KhongTarget_V1</DotNetClass>{external}<Params><Side DataType="long">0</Side>
                <B_Le DataType="{widthType}">1</B_Le><I_Le DataType="double">-.05</I_Le>
                <Co_P_Ranh DataType="string">{code}</Co_P_Ranh></Params></AeccDbSubassembly></Data></Tool></Tools></Category>
                """);
            Put(id + ".xaml", $"<Activity Co_P_Ranh=\"{code}\"><Sequence/></Activity>");
            Put(id + ".pvd", preview);
            Put(id + ".cdmd", "<CodeData><CodeItems/></CodeData>");
            Put(id + ".cfg", "<Configuration/>");
            Put(id + ".emd", "<EnumData/>");
            Put("[Content_Types].xml", "<Types/>");
            if (extra != null) Put(extra, "other");
        }
        ms.Position = 0;
        return ms;
    }

    private static void Reject(Action action, string reason)
    {
        try { action(); }
        catch (InvalidDataException e) when (e.Message.Contains(reason, StringComparison.OrdinalIgnoreCase)) { return; }
        throw new InvalidOperationException("Không chặn: " + reason);
    }
}
