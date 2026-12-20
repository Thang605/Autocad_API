namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
internal static class EarthworkChecks
{
    public static void Run()
    {
        var spec=QuantitySpec.Example();
        SectionArea[] sections=[..new[]{0d,10d,30d,40d}.SelectMany(s=>new[]{new SectionArea(s,"DAO",s==0?2:4),new SectionArea(s,"DAP",0),new SectionArea(s,"AO",1)})];
        var totals=Quantities.Compute(spec,sections,[new(10,30)]);
        if(totals.Single(x=>x.Code=="DAO").Amount!=70 || totals.Single(x=>x.Code=="AO").Amount!=20) throw new Exception("Sai loại trừ đoạn cầu");
        foreach(var bad in new[]{sections[1..],sections.Concat(sections[..1]).ToArray(),sections})
        {
            try { Quantities.Compute(spec,bad,[]); throw new Exception("Lọt thiếu mặt cắt, trùng hoặc vượt bước"); }
            catch(InvalidOperationException) { }
        }
        var (cut,fill)=Quantities.Compare([(-2d,1d),(2d,-1d)],[(-2d,0d),(2d,0d)]);
        if(Math.Abs(cut-1)>1e-8 || Math.Abs(fill-1)>1e-8) throw new Exception("Sai đổi dấu trong một đoạn");
    }
}
