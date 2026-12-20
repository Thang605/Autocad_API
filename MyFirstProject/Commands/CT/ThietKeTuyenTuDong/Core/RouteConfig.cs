namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
internal static class RouteConfig
{
    public static RouteProject Example() => new(1,"MINH HỌA – thay bằng số liệu thực",[new RouteSpec
    {
        Code="T1", Drawing="T1.dwg",Template="output/Khoi luong/THKL_Hai_ranh.xlsm",
        Axis=AxisSpec.Example(),Water=WaterSpec.Example(),Vertical=VerticalSpec.Example(),View=ProfileViewSpec.Example(),
        Banking=BankSpec.Example(),Model=ModelSpec.Example(),Quantities=QuantitySpec.Example(),Pricing=PriceSpec.Example()
    }]);
    public static RouteProject Load(string file)
    {
        var p=RoadJson.Read<RouteProject>(file);
        if(p.Version!=1 || string.IsNullOrWhiteSpace(p.Project) || p.Routes.Length==0 || p.Routes.Any(r=>r==null))
            throw new InvalidDataException("Cần cấu hình phiên bản 1, tên công trình và ít nhất một tuyến.");
        var codes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string Resolve(string name) => string.IsNullOrWhiteSpace(name)?"":Path.GetFullPath(name,Path.GetDirectoryName(Path.GetFullPath(file))!);
        var rows=new List<RouteSpec>();
        foreach(var r in p.Routes)
        {
            RouteRunner.CheckCode(r.Code);
            if(!codes.Add(r.Code)) throw new InvalidDataException("Lặp mã tuyến: "+r.Code);
            if(r.Shared.Any(x=>x==null || string.IsNullOrWhiteSpace(x.Id)) || r.Exclusions.Any(x=>x==null))
                throw new InvalidDataException("Thiếu khai báo ranh: "+r.Code);
            var intervals=r.Exclusions.Concat(r.Shared).OrderBy(x=>x.Start).ToArray();
            for(int j=0;j<intervals.Length;j++)
                if(intervals[j].End<=intervals[j].Start || (j>0 && intervals[j].Start<intervals[j-1].End))
                    throw new InvalidDataException("Ranh sai hoặc chồng nhau: "+r.Code);
            rows.Add(r with {Drawing=Resolve(r.Drawing),Template=Resolve(r.Template),References=r.References.Select(Resolve).ToArray(),
                Exclusions=r.Exclusions.Concat(r.Shared.Where(s=>s.Owner!=r.Code).Select(s=>new Segment(s.Start,s.End))).OrderBy(x=>x.Start).ToArray()});
        }
        foreach(var g in rows.SelectMany(r=>r.Shared.Select(s=>(r.Code,s))).GroupBy(x=>x.s.Id,StringComparer.OrdinalIgnoreCase))
        {
            if(g.Count()<2 || g.Select(x=>x.Code).Distinct().Count()!=g.Count() || g.Select(x=>x.s.Owner).Distinct().Count()!=1 || g.Count(x=>x.Code==x.s.Owner)!=1)
                throw new InvalidDataException("Đoạn chung phải có đúng một tuyến chủ và đủ ranh: "+g.Key);
        }
        return p with { Routes=rows.ToArray() };
    }
    public static string Check(RouteSpec r)
    {
        if(!File.Exists(r.Drawing) || !string.Equals(Path.GetExtension(r.Drawing),".dwg",StringComparison.OrdinalIgnoreCase)) return "Thiếu DWG: "+r.Drawing;
        foreach(var file in r.References) if(!File.Exists(file)) return "Thiếu tham chiếu: "+file;
        if(!File.Exists(r.Template)) return "Thiếu mẫu ở bước 6: "+r.Template;
        return "Đã thấy tệp";
    }
    internal static void CheckBounds(RouteSpec r,AxisData axis)
    {
        foreach(var span in r.Exclusions.Concat(r.Shared))
            if(span.Start<axis.Ground.First().Station || span.End>axis.Ground.Last().Station)
                throw new InvalidDataException($"Ranh {span.Start}–{span.End} ngoài tim {r.Code}");
    }
}
