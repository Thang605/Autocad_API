using MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
internal static class ConfigChecks
{
    internal static void Run()
    {
        var root=Directory.CreateTempSubdirectory("TuyenChung-");
        try
        {
            string file=Path.Combine(root.FullName,"tuyen.json");
            var project=RouteConfig.Example();
            RoadJson.Write(file,project);
            var a=RouteConfig.Load(file).Routes.Single();
            if(!Path.IsPathFullyQualified(a.Drawing) || a.Vertical.Complete!=false) throw new Exception("Sai mẫu cấu hình");
            a=a with {Shared=[new("A1","T1",20,25)]};
            var b=a with {Code="T2", Shared=[new("A1","T1",40,45)]};
            string both=Path.Combine(root.FullName,"hai.json");
            RoadJson.Write(both,project with {Routes=[a,b]});
            var routes=RouteConfig.Load(both).Routes;
            if(routes[0].Exclusions.Length!=0 || !routes[1].Exclusions.SequenceEqual([new Segment(40,45)])) throw new Exception("Sai phân đoạn chung");
            void Reject(RouteSpec other)
            {
                string tmp=Path.Combine(root.FullName,Guid.NewGuid()+".json");
                RoadJson.Write(tmp,project with {Routes=[a,other]});
                try {RouteConfig.Load(tmp);throw new Exception("Phải chặn cấu hình mâu thuẫn");}
                catch(InvalidDataException) { }
            }
            Reject(b with {Code="t1"}); Reject(b with {Shared=[]});
            Reject(b with {Shared=[new("A1","T2",40,45)]});
            Reject(b with {Exclusions=[new(39,41)]});
        }
        finally {root.Delete(true);}
    }
}
