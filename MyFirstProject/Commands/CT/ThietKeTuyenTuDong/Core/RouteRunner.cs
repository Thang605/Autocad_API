using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal sealed class SourceChangedException(string message) : IOException(message);
internal static class RouteRunner
{
    public static readonly string[] Labels = ["Bình đồ", "Thủy văn và cầu cống", "Đường đỏ", "Siêu cao và mở rộng", "Corridor và trắc ngang", "Khối lượng", "Hồ sơ và dự toán"];
    private sealed record Checkpoint(int Step, string InputHash, string OutputHash, string[] Parents, DateTimeOffset Saved);
    public static string FileHash(string path)
    {
        using var stream = File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
    private static string Digest(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value,RoadJson.Options)));
    private static string Sources(RouteSpec r) => Digest(r.References.Prepend(r.Drawing).Select(p=>new { Path=p, Hash=FileHash(p) }).ToArray());
    private static string Content(string dir)
    {
        var files=Directory.EnumerateFiles(dir,"*",SearchOption.AllDirectories)
            .Where(f=>f!=Path.Combine(dir,"checkpoint.json")).Order(StringComparer.Ordinal)
            .Select(f=>new { File=Path.GetRelativePath(dir,f), Hash=FileHash(f) }).ToArray();
        if(files.Length==0) throw new InvalidDataException("Bước không có sản phẩm.");
        return Digest(files);
    }
    public static void CheckCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code) || !Regex.IsMatch(code,@"\A[\p{L}0-9_-][\p{L}\p{M}0-9 _-]{0,48}\z") || code.Trim()!=code ||
            Regex.IsMatch(code,@"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
            throw new InvalidDataException("Mã tuyến không hợp lệ: "+code);
    }
    private static string Fingerprint(int n, RouteSpec r, string project, string source, string[] parents)
    {
        object args=n switch {
            1=>new {r.Axis, r.Shared,r.Exclusions}, 2=>r.Water, 3=>new {r.Vertical,r.View},
            4=>r.Banking, 5=>r.Model, 6=>new {r.Quantities,r.Template,Hash=FileHash(r.Template)},
            7=>r.Pricing, _=>throw new ArgumentOutOfRangeException(nameof(n)) };
        return Digest(new {project,r.Code,source,Plugin=typeof(RouteRunner).Module.ModuleVersionId,n,args,parents});
    }
    private static string? Find(string root,int n,string key,string[] parents)
    {
        foreach(string dir in Directory.EnumerateDirectories(root,$"{n:00}-*").OrderDescending(StringComparer.Ordinal))
        {
            if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) continue;
            try
            {
                var c=RoadJson.Read<Checkpoint>(Path.Combine(dir,"checkpoint.json"));
                if(c.Step==n && c.InputHash==key && parents.SequenceEqual(c.Parents) && Content(dir)==c.OutputHash) return dir;
            }
            catch(Exception e) when(e is IOException or JsonException or InvalidDataException) { /* Không tin mốc hỏng. */ }
        }
        return null;
    }
    internal static void Verify(string folder)
    {
        var c=RoadJson.Read<Checkpoint>(Path.Combine(folder,"checkpoint.json"));
        if(Content(folder)!=c.OutputHash) throw new SourceChangedException("Sản phẩm đã thay đổi: "+folder);
    }
    public static string[] Run(string root,string project,RouteSpec r,bool resume,Action<int,string[],string> execute,Action<string> progress,CancellationToken token)
    {
        CheckCode(r.Code);
        string dir=Directory.CreateDirectory(Path.Combine(root,r.Code)).FullName;
        if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Thư mục kết quả là liên kết.");
        using var gate=new FileStream(Path.Combine(dir,".run.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        string source=Sources(r);
        var parents=new List<string>();
        void Note(string text)
        {
            File.AppendAllText(Path.Combine(dir,"NhatKy.txt"),$"{DateTimeOffset.Now:O} | {text}\n");
            progress(text);
        }
        for(int n=1;n<=Labels.Length;n++)
        {
            string label=$"{n}/7 · {Labels[n-1]}";
            token.ThrowIfCancellationRequested();
            try
            {
                var prior=parents.ToArray();
                string key=Fingerprint(n,r,project,source,prior);
                string? existing=resume?Find(dir,n,key,prior):null;
                if(existing!=null) { parents.Add(existing); Note(label+" – dùng mốc đã kiểm tra"); continue; }
                resume=false;
                string id=$"{n:00}-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}";
                string temp=Directory.CreateDirectory(Path.Combine(dir,".work-"+id)).FullName;
                Note(label+" – bắt đầu: "+temp);
                token.ThrowIfCancellationRequested();
                execute(n,prior,temp);
                CheckSources();
                foreach(string parent in prior) Verify(parent);
                if(Fingerprint(n,r,project,source,prior)!=key) throw new SourceChangedException("Đầu vào bước vừa thay đổi.");
                RoadJson.Write(Path.Combine(temp,"checkpoint.json"),new Checkpoint(n,key,Content(temp),prior,DateTimeOffset.Now));
                string saved=Path.Combine(dir,id);
                Directory.Move(temp,saved);
                parents.Add(saved);
                Note(label+" – đã lưu: "+saved);
            }
            catch(Exception ex) { Note(label+" – dừng: "+ex.Message); throw; }
        }
        CheckSources();
        foreach(string parent in parents) Verify(parent);
        return parents.ToArray();
        void CheckSources()
        {
            try { if(source==Sources(r)) return; }
            catch(IOException e) { throw new SourceChangedException("Không xác nhận được nguồn: "+e.Message); }
            throw new SourceChangedException("Nguồn thay đổi trong lúc chạy, dừng toàn bộ.");
        }
    }
}
