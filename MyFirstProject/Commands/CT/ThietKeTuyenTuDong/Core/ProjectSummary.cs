namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
internal static class ProjectSummary
{
    internal static string Write(string root,RouteProject project,Dictionary<string,string[]> done)
    {
        var rows=new List<ItemTotal>();
        var pairs=new Dictionary<string,(Ground A,Ground B,double Tolerance)>(StringComparer.OrdinalIgnoreCase);
        foreach(var r in project.Routes)
        {
            var steps=done[r.Code];
            foreach(var step in steps) RouteRunner.Verify(step);
            var axis=RoadJson.Read<AxisData>(Path.Combine(steps[0],"Axis.json"));
            foreach(var joint in r.Shared)
            {
                Ground At(double s)=>axis.Ground.FirstOrDefault(g=>Math.Abs(g.Station-s)<1e-6)
                    ?? throw new InvalidDataException($"{r.Code}: thiếu mẫu kiểm tra ranh {joint.Id} tại {s} m");
                var a=At(joint.Start); var b=At(joint.End);
                if(!pairs.TryGetValue(joint.Id,out var pair))
                {
                    pairs.Add(joint.Id,(a,b,r.Model.XYTolerance)); continue;
                }
                double tolerance=Math.Min(r.Model.XYTolerance,pair.Tolerance);
                bool Match(Ground p,Ground q)=>double.Hypot(p.X-q.X,p.Y-q.Y)<=tolerance;
                if(!(Match(a,pair.A)&&Match(b,pair.B) || Match(b,pair.A)&&Match(a,pair.B)))
                    throw new InvalidDataException("Tọa độ ranh không khớp: "+joint.Id);
            }
            rows.AddRange(RoadJson.Read<ItemTotal[]>(Path.Combine(steps[5],"Items.json")));
        }
        var totals=rows.GroupBy(t=>t.Code,StringComparer.OrdinalIgnoreCase).Select(g=>{
            if(g.Select(x=>(x.Unit,x.Name)).Distinct().Count()!=1) throw new InvalidDataException("Khác đơn vị hoặc công tác: "+g.Key);
            return g.First() with {Amount=g.Sum(x=>x.Amount)};
        }).ToArray();
        var dest=Path.Combine(root,$"TongHop_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.json");
        var staging=dest+".work";
        RoadJson.Write(staging,new {project.Project,Scope="Dự thảo khối lượng đường theo các đoạn đã khai báo. Không gồm kết cấu cầu cống.",Routes=done,Totals=totals});
        File.Move(staging,dest); return dest;
    }
}
