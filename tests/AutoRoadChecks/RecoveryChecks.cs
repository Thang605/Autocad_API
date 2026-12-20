using MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
internal static class RecoveryChecks
{
    internal static void Run()
    {
        string root = Directory.CreateTempSubdirectory("RouteTests-").FullName;
        try
        {
            var dwg=Path.Combine(root,"test.dwg");
            File.WriteAllText(dwg,"source");
            var r = new RouteSpec { Code="T1", Drawing=dwg, Template=dwg };
            var executed=new List<int>();
            int fail=3;
            void Step(int n,string[] prior,string dir)
            {
                if (prior.Length!=n-1) throw new Exception("Sai thứ tự");
                executed.Add(n);
                File.WriteAllText(Path.Combine(dir,"result.txt"),"ok");
                if(n==fail) throw new InvalidOperationException("Thử lỗi");
            }
            string[] Run(RouteSpec route) => RouteRunner.Run(root,"Dự án",route,true,Step,_=>{},CancellationToken.None);
            try { Run(r); throw new Exception("Chưa chặn lỗi"); } catch(InvalidOperationException ex) when(ex.Message.Contains("Thử lỗi")) { }
            fail=0;
            executed.Clear();
            var folders=Run(r);
            if(!executed.SequenceEqual([3,4,5,6,7])) throw new Exception("Sai mốc sau lỗi");
            executed.Clear(); Run(r);
            if(executed.Count!=0) throw new Exception("Tái chạy thừa");
            var repriced = r with { Pricing = r.Pricing with { Period = "01/2027" } };
            Run(repriced);
            if(!executed.SequenceEqual([7])) throw new Exception("Đổi giá phải chỉ chạy lại bước 7");
            executed.Clear();
            using var cancel=new CancellationTokenSource();
            try
            {
                RouteRunner.Run(root,"Dự án",r,false,Step,_=>cancel.Cancel(),cancel.Token);
                throw new Exception("Không hủy");
            }
            catch(OperationCanceledException) { }
            if(executed.Count>0) throw new Exception("Vẫn ghi sau hủy");
            File.WriteAllText(Path.Combine(folders[3],"result.txt"),"modified");
            Run(r);
            if(!executed.SequenceEqual([4,5,6,7]) || File.ReadAllText(dwg)!="source") throw new Exception("Bỏ qua sửa đổi");
            executed.Clear(); File.WriteAllText(dwg,"edit"); Run(r);
            if(executed.Count!=7) throw new Exception("Không cập nhật nguồn");
            foreach(var bad in new[]{"CON","..","x:y","NUL.txt","../T2"})
            {
                try { Run(r with {Code=bad}); throw new Exception("Lọt tên: "+bad); } catch(InvalidDataException) { }
            }
        }
        finally { Directory.Delete(root,true); }
    }
}
