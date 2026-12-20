namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
internal static class ThietKeTuyenTuDongService
{
    internal static string Execute(ThietKeTuyenTuDongOptions options,Action<string> progress,CancellationToken token)
    {
        var project=options.Project;
        if(project.Project.StartsWith("MINH HỌA",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Mẫu chỉ để tham khảo. Hãy điền dữ liệu dự án và đổi tên công trình.");
        string root=Directory.CreateDirectory(options.Output).FullName;
        using var gate=new FileStream(Path.Combine(root,".thietke.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var done=new Dictionary<string,string[]>();
        var messages=new List<string>();
        var original=Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        void Guard()
        {
            if(original==null || original.IsDisposed || Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument!=original)
                throw new SourceChangedException("Tab ban đầu thay đổi. Hãy kiểm tra phiên Civil.");
            if(!File.Exists(options.Input) || options.Hash!=RouteRunner.FileHash(options.Input))
                throw new SourceChangedException("Cấu hình thay đổi trong lúc chạy.");
        }
        foreach(var r in project.Routes.Where(x=>options.Selected.Contains(x.Code)))
        {
            if(token.IsCancellationRequested) break;
            try
            {
                Guard();
                WorkingDrawing.CheckClosed(r);
                var folders=RouteRunner.Run(root,project.Project,r,options.Resume,
                    (n,prior,folder)=>{Guard(); ExecuteStep(project.Project,r,n,prior,folder); Guard();},
                    s=>progress(r.Code+" • "+s),token);
                done.Add(r.Code,folders);
                messages.Add(r.Code+": đã kiểm tra 7 mốc, hồ sơ dự thảo.");
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested) {break;}
            catch(SourceChangedException e) {messages.Add("Dừng hàng đợi: "+e.Message); break;}
            catch(Exception e) { messages.Add(r.Code+" – dừng: "+e.Message); }
        }
        if(token.IsCancellationRequested) messages.Add("Đã hủy. Giữ các mốc đã lưu.");
        else if(done.Count==project.Routes.Length)
        {
            Guard();
            try { messages.Add("Tổng hợp: "+ProjectSummary.Write(root,project,done)); }
            catch(Exception ex) { messages.Add("Chưa tổng hợp: "+ex.Message); }
        }
        else messages.Add("Chưa tổng hợp toàn dự án vì thiếu tuyến.");
        return string.Join(Environment.NewLine,messages)+Environment.NewLine+root;
    }
    private static void ExecuteStep(string project,RouteSpec r,int n,string[] prior,string dir)
    {
        T Read<T>(int step,string file)=>RoadJson.Read<T>(Path.Combine(prior[step-1],file+".json"));
        void Save<T>(string file,T data)=>RoadJson.Write(Path.Combine(dir,file+".json"),data);
        string Drawing(int step)=>Path.Combine(prior[step-1],WorkingDrawing.FileName);
        WorkingDrawing.CheckClosed(r);
        if(n==1)
        {
            AxisData? axis=null;
            WorkingDrawing.Build(r.Drawing,dir,db=>axis=AxisStage.Build(db,r),db=>AxisStage.Verify(db,r,axis!));
            RouteConfig.CheckBounds(r,axis!);
            Save("Axis",axis!); return;
        }
        var data=Read<AxisData>(1,"Axis");
        switch(n)
        {
            case 2:
                Save("Controls",Hydrology.Calculate(r.Water,data,dir)); break;
            case 3:
                var controls=Read<Control[]>(2,"Controls");
                var points=Vertical.Solve(r.Vertical,data.Ground,controls);
                r=r with {Vertical=r.Vertical with { Controls=[..r.Vertical.Controls,..controls] }, View=r.View with {CheckStations=r.View.CheckStations.Concat(controls.Concat(r.Vertical.Controls).Select(c=>c.Station)).Distinct().Order().ToArray()}};
                WorkingDrawing.Build(Drawing(1),dir,db=>ProfileStage.Build(db,r,points),db=>ProfileStage.Verify(db,r,points));
                Save("PVI",points); break;
            case 4:
                Save("Banking",Banking.Calculate(r.Banking,data,r.Axis.Standard,r.Axis.Speed)); break;
            case 5:
                var banks=Read<BankPoint[]>(4,"Banking");
                WorkingDrawing.Build(Drawing(3),dir,db=>ModelStage.Build(db,r,banks),db=>ModelStage.Verify(db,r,banks));
                Save("Model",r.Model); break;
            case 6:
                SectionArea[] areas=[];
                WorkingDrawing.Visit(Drawing(5),db=>areas=AreaStage.Read(db,r));
                var items=Quantities.Compute(r.Quantities,areas,r.Exclusions);
                Save("Areas",areas); Save("Items",items);
                RoadReports.Quantities(r,areas,items,dir); break;
            case 7:
                RoadReports.Deliver(project,r,Read<ItemTotal[]>(6,"Items"),prior,dir); break;
            default: throw new ArgumentOutOfRangeException(nameof(n));
        }
    }
}
