using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static class WorkingDrawing
{
    public const string FileName="ThietKe.dwg";
    internal static void CheckClosed(RouteSpec r)
    {
        foreach(string path in r.References.Prepend(r.Drawing))
        {
            if(!File.Exists(path)) throw new FileNotFoundException("Thiếu nguồn: "+path);
            if(!Path.GetExtension(path).Equals(".dwg",StringComparison.OrdinalIgnoreCase)) continue;
            if(Application.DocumentManager.Cast<Document>().Any(d=>Same(d.Name,path)) || File.Exists(Path.ChangeExtension(path,".dwl")) || File.Exists(Path.ChangeExtension(path,".dwl2")))
                throw new InvalidOperationException("Nguồn đang mở hoặc bị khóa. Lưu, đóng và kiểm tra: "+path);
        }
    }
    private static bool Same(string a,string b)=>Path.IsPathFullyQualified(a) && string.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);
    public static void Build(string source,string folder,Action<Database> build,Action<Database> verify)
    {
        string path=Path.Combine(folder,FileName);
        File.Copy(source,path,false);
        Visit(path,build,true);
        Visit(path,verify,false);
    }
    public static void Visit(string path,Action<Database> action,bool save=false)
    {
        var docs=Application.DocumentManager;
        Document original=docs.MdiActiveDocument ?? throw new SourceChangedException("Không còn bản vẽ hiện hành.");
        var existing=docs.Cast<Document>().ToArray();
        if(existing.Any(d=>Same(d.Name,path))) throw new InvalidOperationException("Bản mốc đang mở: "+path);
        Document? own=null;
        try
        {
            var opened=docs.Open(path,!save) ?? throw new IOException("Không mở được: "+path);
            if(existing.Contains(opened) || !Same(opened.Name,path)) throw new SourceChangedException("Civil không trả đúng bản làm việc.");
            own=opened;
            docs.MdiActiveDocument=opened;
            using(var scope=opened.LockDocument())
            {
                if(docs.MdiActiveDocument!=opened || !Same(opened.Database.Filename,path)) throw new SourceChangedException("Sai DWG làm việc.");
                action(opened.Database);
                if(docs.MdiActiveDocument!=opened || !Same(opened.Name,path)) throw new SourceChangedException("DWG bị chuyển trong khi chạy.");
            }
            if(save) { opened.CloseAndSave(path); own=null; }
        }
        finally
        {
            try
            {
                if(own!=null && !own.IsDisposed && Same(own.Name,path)) own.CloseAndDiscard();
                if(original.IsDisposed) throw new InvalidOperationException("Tab gốc đã đóng.");
                docs.MdiActiveDocument=original;
            }
            catch(Exception e) { throw new SourceChangedException("Cần kiểm tra phiên Civil: "+e.Message); }
        }
    }
}
