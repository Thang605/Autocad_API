using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;

namespace MyFirstProject.Shared.Civil.Catalogs;

/// <summary>Chính sách riêng cho ba dự án SAC đã đối chiếu; không nới quyền của thư viện Autodesk.</summary>
public sealed class RoadPackageProfile : IDisposable
{
    public const string Lane = "MatDuong", Shoulder = "LeDat", Slope = "Taluy";
    public const double Tolerance = 1e-6;
    private readonly FileStream _file;
    public string OriginalPath => _file.Name;
    public string Role { get; }
    public string Hash { get; }

    private RoadPackageProfile(FileStream file, string role, string hash) => (_file, Role, Hash) = (file, role, hash);
    public void Dispose() => _file.Dispose();

    private sealed record Mapping(string Sha256, string Stem, string Tool, string[] Doubles, string CodeKey, string Code);

    private static Mapping ForRole(string role) => role switch
    {
        Lane => new("9F87D1D06F3B17E4332659C24EDFBD242E7DEC5D361ADA23DEDCAE6D013B4C65",
            "3881543616e045b8939ca6476ba20ce2", "MatDuong5lop_V15",
            ["B_MD", "B_ViaHe", "DocMatDuong", "H1", "H2", "H3", "H4", "H5", "B2_MR", "B3_MR", "B4_MR", "B5_MR"], "CO_P2", "P_MD"),
        Shoulder => new("2AD6C2403775DDA8CF6988DC90372F6005649F5614C6720C90C9D22F1EEA42C9",
            "19e0b16c353e49959a0571a3c319e065", "LeDat_KhongTarget_V1", ["B_Le", "I_Le"], "Co_P_Ranh", "P_Ranh"),
        Slope => new("FDACAB15B11286F924EDC8DFE5BAD8C269AE2DE91AB343436A52E736736D8422",
            "6d3d84b2dea7495bb4fe2c5112973cd4", "Taluy_V13", ["DocTaluyDap", "DocTaluyDao"], "CO_P_ChanTLDap", "P_ChanTLDap"),
        _ => throw new InvalidDataException("Chưa có ánh xạ cho vai trò PKT này.")
    };

    public static RoadPackageProfile Open(string path, string role, bool confirmed)
    {
        if (!confirmed) throw new InvalidDataException("Chưa xác nhận nguồn PKT tin cậy cho lần nạp này.");
        var map = ForRole(role);
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !string.Equals(Path.GetExtension(path), ".pkt", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{role}: cần chọn tệp .pkt.");
        var info = new FileInfo(path);
        if (info.FullName[Path.GetPathRoot(info.FullName)!.Length..].Contains(':'))
            throw new InvalidDataException("Không nạp luồng dữ liệu phụ.");
        // Tệp đồng bộ tại chỗ cũng có thể mang cờ ReparsePoint; chặn liên kết thật và junction.
        for (FileSystemInfo? item = info; item != null; item = item is FileInfo f ? f.Directory : ((DirectoryInfo)item).Parent)
            if (item.LinkTarget != null) throw new InvalidDataException("Không nạp qua liên kết: " + item.FullName);
        var file = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (file.Length is <= 0 or > 4 * 1024 * 1024) throw new InvalidDataException("Kích thước PKT ngoài giới hạn 4 MiB.");
            string hash = Convert.ToHexString(SHA256.HashData(file));
            if (hash != map.Sha256)
                throw new InvalidDataException($"{role}: sai SHA-256, không đúng phiên bản được phép. Hãy chọn lại PKT.");
            file.Position = 0;
            CheckContents(file, role);
            return new(file, role, hash);
        }
        catch { file.Dispose(); throw; }
    }

    // Chỉ đọc XML, không giải nén ra đĩa, không khởi tạo đối tượng XAML. Không cấp quyền nạp từ đây.
    internal static void CheckContents(Stream file, string role)
    {
        var map = ForRole(role);
        using var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [map.Stem + ".atc"] = "Category", [map.Stem + ".xaml"] = "Activity",
            [map.Stem + ".pvd"] = "PreviewData", [map.Stem + ".cdmd"] = "CodeData",
            [map.Stem + ".cfg"] = "Configuration", [map.Stem + ".emd"] = "EnumData",
            ["[Content_Types].xml"] = "Types"
        };
        if (zip.Entries.Count != expected.Count || zip.Entries.Any(e => !expected.ContainsKey(e.FullName) ||
            e.Length is <= 0 or > 1024 * 1024) || zip.Entries.Select(e => e.FullName).Distinct().Count() != expected.Count)
            throw new InvalidDataException($"{role}: thừa, thiếu, trùng hoặc sai tên/kích thước thành phần PKT.");
        var roots = new Dictionary<string, XElement>();
        foreach (var entry in zip.Entries)
        {
            using var input = entry.Open();
            using var xml = XmlReader.Create(input, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1024 * 1024
            });
            var root = XElement.Load(xml);
            var name = expected[entry.FullName];
            if (root.Name.LocalName != name) throw new InvalidDataException($"{role}: sai dữ liệu {name}.");
            roots.Add(name, root);
        }
        if (!roots["PreviewData"].HasElements || roots["CodeData"].Element("CodeItems") == null || !roots["Activity"].HasElements)
            throw new InvalidDataException($"{role}: thiếu PreviewData, mã hoặc hoạt động SAC.");
        CheckMetadata(roots["Category"], roots["Activity"], map, role);
    }

    private static void CheckMetadata(XElement atc, XElement xaml, Mapping map, string role)
    {
        var tools = atc.Descendants("Tool").ToArray();
        if (tools.Length != 1 || (string?)tools[0].Attribute("Name") != map.Tool ||
            !Guid.TryParse((string?)tools[0].Element("ItemID")?.Attribute("idValue"), out var id) || id == Guid.Empty)
            throw new InvalidDataException($"{role}: sai danh mục ATC.");
        if (!tools[0].Descendants("Units").Select(u => u.Value).SequenceEqual(["m"]))
            throw new InvalidDataException($"{role}: sai đơn vị, cần mét.");
        var classes = atc.Descendants("DotNetClass").ToArray();
        if (classes.Length != 1 || (string?)classes[0].Attribute("Assembly") != map.Stem + ".xaml" ||
            classes[0].Value != "Subassembly." + map.Tool)
            throw new InvalidDataException($"{role}: tham chiếu mã ngoài dự án SAC được phép.");
        var parameters = tools[0].Descendants("Params").SingleOrDefault();
        string Require(string key, string type)
        {
            var p = parameters?.Element(key);
            if (p == null || (string?)p.Attribute("DataType") != type)
                throw new InvalidDataException($"{role}: thiếu hoặc sai kiểu {key} ({type}).");
            return p.Value;
        }
        Require("Side", "long");
        if (role == Lane) Require("N1", "long");
        foreach (var field in map.Doubles) Require(field, "double");
        if (Require(map.CodeKey, "string") != map.Code || !xaml.Attributes().Any(a => a.Value == map.Code))
            throw new InvalidDataException($"{role}: không xác nhận được mã {map.Code} trong ATC và XAML.");
    }

    internal static void CheckEdge(string role, int sign, double width, double slope, int index,
        IEnumerable<string> codes, double offset, double elevation)
    {
        var code = ForRole(role).Code;
        if (role is not (Lane or Shoulder) || sign is not (-1 or 1) || index != 1 || !codes.Contains(code) ||
            !(width > Tolerance && Math.Abs(offset - sign * width) <= Tolerance && Math.Abs(elevation - slope * width) <= Tolerance))
            throw new InvalidDataException($"{role}: không xác nhận được P1 ({code}) ở ({sign * width:G9}; {slope * width:G9}).");
    }
}
