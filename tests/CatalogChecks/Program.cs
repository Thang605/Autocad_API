using System.IO.Compression;
using System.Text;
using System.Xml;
using MyFirstProject.Shared.Civil.Catalogs;

int passed = 0;
void Check(bool value, string name)
{
    if (!value) throw new InvalidOperationException("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
    passed++;
}
void Throws<T>(Action action, string name) where T : Exception
{
    try { action(); } catch (T) { Check(true, name); return; }
    throw new InvalidOperationException("FAIL (không chặn): " + name);
}
MemoryStream Text(string value) => new(Encoding.UTF8.GetBytes(value));
string atc = """
<Category><Tools><Tool Name="Fallback"><Properties><ItemName>Test Lane</ItemName><Description>Safe metadata</Description></Properties><Data><Units>m</Units><AeccDbSubassembly><DotNetClass Assembly="evil.dll">Subassembly.Test</DotNetClass><Params><Side DataType="long" DisplayName="Side" Description="Select side">0<Enum><Left DisplayName="Left">1</Left><Right DisplayName="Right">0</Right></Enum></Side><Width DataType="double">3.5</Width></Params></AeccDbSubassembly></Data></Tool></Tools></Category>
""";
using (var stream = Text(atc))
{
    var e = CatalogReader.ReadAtc(stream, "a.pkt", "a.atc").Single();
    Check(e.Name == "Test Lane" && e.Units == "m" && e.Kind == "PKT", "ATC tên/đơn vị/loại");
    Check(e.Parameters[0].DefaultValue == "0", "Enum không làm hỏng giá trị mặc định");
    Check(e.Parameters[0].Choices.Contains("Left = 1") && e.Parameters[1].DefaultValue == "3.5", "Enum và tham số số");
    Check(e.Matches("WIDTH") && e.Matches("safe") && !e.Matches("missing"), "Tìm kiếm không phân biệt hoa thường");
    Check(e.AssemblyName == "evil.dll", "DLL chỉ là chuỗi metadata");
}
using (var stream = Text("<!DOCTYPE a [<!ENTITY xx SYSTEM 'file:///never-read'>]><a>&xx;</a>"))
    Throws<XmlException>(() => CatalogReader.ReadAtc(stream, "x", ""), "Chặn DTD/XXE");
Check(CatalogReader.ParseCsvLine("1,\"a,b\",\"x\"\"y\",z").SequenceEqual(new[] { "1", "a,b", "x\"y", "z" }), "CSV có dấu phẩy và nháy kép");
Throws<InvalidDataException>(() => CatalogReader.ParseCsvLine("\"unclosed"), "CSV lỗi dấu nháy");

if (args.Length < 2) throw new ArgumentException("Cần root enu và thư mục scratch dành riêng cho test.");
string scratch = Path.Combine(Path.GetFullPath(args[1]), "catalog-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(Path.Combine(scratch, "Subassemblies", "Metric"));
string packet = Path.Combine(scratch, "Subassemblies", "Metric", "test.pkt");
using (var zip = ZipFile.Open(packet, ZipArchiveMode.Create))
{
    using (var writer = new StreamWriter(zip.CreateEntry("../../a.atc").Open())) writer.Write(atc);
    using (var writer = new StreamWriter(zip.CreateEntry("a.xaml").Open())) writer.Write("""
<Activity xmlns="urn:test"><CreatePoint.PointCodes><List><InArgument>ETW</InArgument><InArgument>[CodeVariable]</InArgument></List></CreatePoint.PointCodes><Link LinkCodes="Top"/><Empty PointCodes="{x:Null}"/></Activity>
""");
    using (var writer = new StreamWriter(zip.CreateEntry("evil.dll").Open())) writer.Write("NOT AN ASSEMBLY");
}
File.WriteAllText(Path.Combine(scratch, "Subassemblies", "Metric", "broken.pkt"), "not zip");
File.WriteAllText(Path.Combine(scratch, "C3DStockSubassemblyScripts.codes"), "//header\n1,ETW,ETW,Edge of travelled way\n");
File.WriteAllText(Path.Combine(scratch, "Subassemblies", "C3DStandardSubassemblyCodes.csv"), "Top,TRUE,FALSE,TRUE,Standard\n");
var snapshot = CatalogReader.Load(scratch);
Check(snapshot.Entries.Count == 1 && snapshot.Warnings.Count == 1 && snapshot.Codes.Count == 2, "Gói lỗi không chặn gói tốt và danh mục codes");
Check(!File.Exists(Path.Combine(scratch, "a.atc")) && !File.Exists(Path.Combine(scratch, "evil.dll")), "Không giải nén path traversal hoặc DLL");
var expressions = CatalogReader.ReadXamlCodes(snapshot.Entries.Single());
Check(expressions.Any(s => s.EndsWith(": ETW")) && expressions.Any(s => s.Contains("[CodeVariable]")) && expressions.Any(s => s.EndsWith(": Top")), "XAML code dạng element/attribute chỉ được đọc");
Check(!expressions.Any(s => s.Contains("x:Null")), "Loại x:Null");
using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    Throws<OperationCanceledException>(() => CatalogReader.Load(scratch, cancelled.Token), "Hủy scan");
}
Throws<DirectoryNotFoundException>(() => CatalogReader.Load(Path.Combine(scratch, "missing")), "Đường dẫn thiếu");
string oversized = Path.Combine(scratch, "Subassemblies", "Metric", "oversized.atc");
using (var stream = File.Create(oversized)) stream.SetLength(CatalogReader.MaxMetadataBytes + 1);
Check(CatalogReader.Load(scratch).Warnings.Count == 2, "Giới hạn kích thước ATC");
string deep = Path.Combine(scratch, "Subassemblies");
for (int i = 0; i < 10; i++) deep = Path.Combine(deep, "deep");
Directory.CreateDirectory(deep);
var partial = CatalogReader.Load(scratch);
Check(partial.Entries.Count == 1 && partial.Codes.Count == 2 && partial.Warnings.Count == 3,
    "Nhánh quá sâu chỉ cảnh báo, vẫn giữ gói và mã hợp lệ");

var actual = CatalogReader.Load(args[0]);
Console.WriteLine($"Actual entries={actual.Entries.Count}, codes={actual.Codes.Count}, warnings={actual.Warnings.Count}");
foreach (var warning in actual.Warnings) Console.WriteLine(warning);
foreach (var group in actual.Entries.GroupBy(e => e.Units)) Console.WriteLine($"Units {group.Key}: {group.Count()}");
Check(actual.Entries.Count == 152, "Bản sao Autodesk: 136 PKT + 14 ATC = 152 Tool (2 gói có 2 Tool)");
Check(actual.Warnings.Count == 0, "Toàn bộ catalog thật không lỗi parse");
Check(actual.Entries.Count(e => e.Family == "Metric") == 76 && actual.Entries.Count(e => e.Family == "Imperial") == 76, "76 Metric và 76 Imperial theo nhánh thư mục");
Check(actual.Entries.All(e => !string.IsNullOrWhiteSpace(e.Name)) && actual.Entries.Any(e => e.Name == "ConditionalMarkedPoint"), "Tên resource được dùng thay tên rỗng, không nạp DLL");
Check(actual.Entries.Count(e => e.UnitMismatch) == 76, "Phát hiện 76 metadata Units khác nhánh nguồn, không tự quy đổi");
Check(actual.Codes.Count > 100, "Đọc danh mục .codes và CSV thật");
int withCodes = actual.Entries.Count(e => CatalogReader.ReadXamlCodes(e).Count > 0);
Check(withCodes > 100, "Đọc XAML tất cả 152 mục: " + withCodes + " có biểu thức mã");
int eligible = 0, rejected = 0;
foreach (var e in actual.Entries.Where(e => e.Kind == "PKT" && e.Family == "Metric"))
{
    try
    {
        using var verified = ValidatedCatalogPackage.Open(e, args[0]);
        Check(verified.Hash.Length == 64 && verified.Entry.ToolId != Guid.Empty && verified.Entry.Units == "m", "PKT Autodesk xác minh: " + e.Name);
        eligible++;
    }
    catch (InvalidDataException ex) { Console.WriteLine("Từ chối đúng phạm vi: " + e.Name + " — " + ex.Message); rejected++; }
}
Check(eligible > 50 && rejected >= 2, "Có gói Metric dùng được; từ chối gói nhiều Tool/khác đơn vị");
var importable = actual.Entries.First(e => e.Kind == "PKT" && e.Family == "Metric" && e.Units == "m" && e.ToolId != Guid.Empty);
Throws<InvalidDataException>(() => ValidatedCatalogPackage.Open(actual.Entries.First(e => e.Kind == "ATC"), args[0]), "Không nhập ATC rời");
Throws<InvalidDataException>(() => ValidatedCatalogPackage.Open(actual.Entries.First(e => e.Kind == "PKT" && e.Family == "Imperial"), args[0]), "Không nhập Imperial dù Units có thể m");
string copied = Path.Combine(scratch, "Subassemblies", "Metric", Path.GetFileName(importable.Source));
File.Copy(importable.Source, copied);
var copiedEntry = importable with { Source = copied };
using (var good = ValidatedCatalogPackage.Open(copiedEntry, scratch))
{
    Throws<IOException>(() => { using var blocked = File.Open(copied, FileMode.Open, FileAccess.Write, FileShare.ReadWrite); }, "Khóa bản sao trong khi xác nhận/nhập");
}
byte[] bytes = File.ReadAllBytes(copied);
bytes[^1] ^= 1;
File.WriteAllBytes(copied, bytes);
Throws<InvalidDataException>(() => ValidatedCatalogPackage.Open(copiedEntry, scratch), "Chặn bản sao bị sửa dù cùng kích thước");
using (var traversal = File.OpenRead(packet))
    Throws<InvalidDataException>(() => ValidatedCatalogPackage.ValidatePackage(traversal, packet), "Import chặn ZIP traversal, không chỉ đọc bỏ qua");
Check(snapshot.Entries.Single().ToolId == Guid.Empty, "Tool ID thiếu được ghi nhận zero, không tự tạo ID");
MemoryStream PackageFixture(string xml)
{
    var result = new MemoryStream();
    using (var archive = new ZipArchive(result, ZipArchiveMode.Create, true))
    {
        using (var writer = new StreamWriter(archive.CreateEntry("a.atc").Open())) writer.Write(xml);
        using (var writer = new StreamWriter(archive.CreateEntry("a.xaml").Open())) writer.Write("<Activity/>");
        using (var writer = new StreamWriter(archive.CreateEntry("evil.dll").Open())) writer.Write("NOT EXECUTED");
    }
    result.Position = 0;
    return result;
}
string identified = atc.Replace("<Tool Name=\"Fallback\">", "<Tool Name=\"Fallback\"><ItemID idValue=\"" + Guid.NewGuid().ToString("B") + "\"/>");
using (var validMetadata = PackageFixture(identified))
    Check(ValidatedCatalogPackage.ValidatePackage(validMetadata, "a.pkt").ToolId != Guid.Empty, "Fixture có ID hợp lệ; chỉ metadata, không thực thi DLL");
using (var zero = PackageFixture(atc))
    Throws<InvalidDataException>(() => ValidatedCatalogPackage.ValidatePackage(zero, "a.pkt"), "Từ chối Tool ID thiếu khi nhập");
using (var feet = PackageFixture(identified.Replace("<Units>m</Units>", "<Units>foot</Units>")))
    Throws<InvalidDataException>(() => ValidatedCatalogPackage.ValidatePackage(feet, "Metric/a.pkt"), "Metadata foot bị từ chối dù đường dẫn Metric");
using (var missingDll = PackageFixture(identified.Replace("evil.dll", "missing.dll")))
    Throws<InvalidDataException>(() => ValidatedCatalogPackage.ValidatePackage(missingDll, "a.pkt"), "Từ chối DLL phụ thuộc bị thiếu");
Console.WriteLine($"HOÀN TẤT: {passed} kiểm tra; {actual.Entries.Count} Subassembly; {actual.Codes.Count} dòng mã; {eligible} PKT đủ điều kiện (CHƯA nhập live), {rejected} Tool bị từ chối. Fixture: {scratch}");
