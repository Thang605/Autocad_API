namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
internal record LayerItem(string Code,string Name,string Shape);
internal sealed record QuantitySpec
{
    public double MaxSpacing {get;init;}
    public LayerItem[] Layers {get;init;}=[];
    public static QuantitySpec Example()=>new(){MaxSpacing=10,Layers=[new("AO","Lớp mặt minh họa","Pave1")]};
}
internal static class Quantities
{
    public static ItemTotal[] Compute(QuantitySpec spec,SectionArea[] sections,Segment[] exclusions)
    {
        if(!double.IsFinite(spec.MaxSpacing) || spec.MaxSpacing<=0 || spec.Layers.Length==0 || spec.Layers.Any(l=>l==null || string.IsNullOrWhiteSpace(l.Shape) || string.IsNullOrWhiteSpace(l.Name) || string.IsNullOrWhiteSpace(l.Code)) || spec.Layers.Select(l=>l.Shape).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=spec.Layers.Length)
            throw new InvalidOperationException("Thiếu bước mặt cắt, mã công tác hoặc trùng Shape.");
        var names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{"DAO","Đào nền"},{"DAP","Đắp nền"}};
        foreach(var l in spec.Layers) if(!names.TryAdd(l.Code,l.Name)) throw new InvalidOperationException("Trùng mã "+l.Code);
        var stations=sections.GroupBy(a=>a.Station).OrderBy(g=>g.Key).ToArray();
        if(stations.Length<2) throw new InvalidOperationException("Chưa đủ hai mặt cắt.");
        var sums=names.Keys.ToDictionary(c=>c,c=>0d);
        Dictionary<string,double>? previous=null;
        double from=0;
        foreach(var group in stations)
        {
            var values=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
            double s=group.Key;
            foreach(var a in group)
                if(!double.IsFinite(s)||!double.IsFinite(a.Area)||a.Area<0||!names.ContainsKey(a.Code)||!values.TryAdd(a.Code,a.Area))
                    throw new InvalidOperationException($"Trùng hoặc sai diện tích {a.Code} tại {s} m");
            if(values.Count!=names.Count) throw new InvalidOperationException($"Thiếu vật liệu tại {s} m");
            if(previous!=null && !exclusions.Any(e=>e.Start<=from && e.End>=s))
            {
                if(s-from>spec.MaxSpacing+1e-6 || exclusions.Any(e=>e.Start<s && e.End>from))
                    throw new InvalidOperationException($"Thiếu cọc hoặc ranh tại {from}–{s} m");
                foreach(string key in names.Keys) sums[key]+=(values[key]+previous[key])*.5*(s-from);
            }
            previous=values; from=s;
        }
        return names.Select(p=>new ItemTotal(p.Key,p.Value,"m³",sums[p.Key])).ToArray();
    }
    // Hai đường gãy theo offset tăng, cùng phạm vi hữu hiệu của Datum. Không ngoại suy.
    internal static (double Cut,double Fill) Compare((double X,double Z)[] eg,(double X,double Z)[] datum)
    {
        foreach(var line in new[]{eg,datum})
            if(line.Length<2 || line.Any(p=>!double.IsFinite(p.X)||!double.IsFinite(p.Z)) || line.Zip(line.Skip(1)).Any(p=>p.First.X>=p.Second.X))
                throw new InvalidOperationException("Mặt cắt thiếu, đứng hoặc đảo chiều. Kiểm tra nguồn EG/Datum.");
        if(eg[0].X>datum[0].X || eg[^1].X<datum[^1].X) throw new InvalidOperationException("EG không đủ bề rộng Datum.");
        static double At((double X,double Z)[] p,double x,ref int i)
        {
            while(p[i].X<x) i++;
            var a=p[i-1];var b=p[i]; return a.Z+(x-a.X)*(b.Z-a.Z)/(b.X-a.X);
        }
        int j=1,k=1; double cut=0,fill=0,prev=0,last=datum[0].X;
        foreach(double x in eg.Concat(datum).Select(p=>p.X).Where(x=>x>=datum[0].X && x<=datum[^1].X).Distinct().Order())
        {
            double h=At(eg,x,ref j)-At(datum,x,ref k),dx=x-last;
            if(prev*h<0)
            {
                double positive=Math.Max(prev,h),negative=-Math.Min(prev,h),ratio=.5*dx/(positive+negative);
                cut+=ratio*positive*positive; fill+=ratio*negative*negative;
            }
            else {double area=(prev+h)*.5*dx;cut+=Math.Max(0,area);fill+=Math.Max(0,-area);}
            last=x;prev=h;
        }
        return (cut,fill);
    }
}
