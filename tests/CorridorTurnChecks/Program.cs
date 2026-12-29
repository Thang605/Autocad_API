using MyFirstProject.Commands.CTC.CorridorRePhaiV2;

int count = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
    count++;
}
void Reject(Action action, string name)
{
    try { action(); }
    catch (InvalidOperationException) { count++; return; }
    throw new Exception(name);
}

// Tim vào hướng Đông, tim ra hướng Nam, bề rộng lần lượt 4 và 6 m.
var a = Bend.Right(new(-16, -14), new(-6, -14), new(-16, -4), 10);
Check(a.Start == new XY(-16, -4) && a.End == new XY(-6, -14), "Quay cung ngược chiều");
Check(a == Bend.Right(a.Center, a.Start, a.End, 10), "Không đảo cung phải");
Check(a.Incoming == new XY(1,0) && a.Outgoing == new XY(0,-1), "Tiếp tuyến hai đầu");
Check(a.OnRoadSide(a.Start,new(-16,0),20), "Tim bên trái bó vỉa");
Check(!a.OnRoadSide(a.Start,new(-16,-7),20), "Loại tim sai phía");
Check(!a.OnRoadSide(a.End,new(0,-14),5), "Loại tim ngoài vùng");
Check(!a.OnRoadSide(a.Start,new(-15,0),20), "Loại điểm không vuông góc");
Check(a.SameGeometry(Bend.Right(new(-16,-14),new(-16,-4.001),a.End,10)), "Nhận diện cung trùng");
Check(a.SupportsEdge(p=>p+(a.Center-p)*.3,4), "Mép hè phía tâm cung");
Check(!a.SupportsEdge(p=>p+(p-a.Center)*.1,4), "Loại ranh trong lòng đường");
Check(!a.SupportsEdge(p=>p==a.Start?p:p+(a.Center-p)*.3,4), "Ranh thiếu đầu");
Check(!a.SupportsEdge(p=>p+(a.Center-p)*.6,4), "Loại hè quá xa");
Reject(()=>Bend.Right(new(0,0),new(1,0),new(-1,0),1), "Nửa đường tròn");
Reject(()=>Bend.Right(new(0,0),new(1,0),new(1,0),1), "Cung suy biến");
Check(Math.Abs(TurnRules.CurbZ(20,-5,-2)-19.9)<1e-9, "Dốc có dấu");
Check(Math.Abs(TurnRules.JoinZ(12,12.0008)-12.0004)<1e-9, "Cao độ giao tim");
Reject(()=>TurnRules.JoinZ(12,12.01), "Hai đường đỏ lệch cao độ");
Reject(()=>TurnRules.JoinZ(double.NaN,12), "Cao độ không hợp lệ");
var sta=TurnRules.Samples(108.6,105,1).ToArray();
Check(sta.Length==5 && sta.First()==108.6 && sta.Last()==105,"Tim ngược lý trình");
Check(TurnRules.Samples(50,51.2,1).SequenceEqual(new[]{50,50.6,51.2}),"Không bỏ tiếp điểm");
Check(TurnRules.Unique(new[]{2},"tim")==2,"Chọn duy nhất");
Reject(()=>TurnRules.Unique(Array.Empty<int>(),"tim"),"Thiếu tim");
Reject(()=>TurnRules.Unique(new[]{2,3},"mép hè"),"Không đoán khi nhiều ranh");
Check(a.FacesJunction(new(0,0)), "Có hướng đi vào và đi ra nút");
Check(!a.FacesJunction(new(-16,0)), "Giao tim phía sau tiếp điểm");
Check(!a.FacesJunction(new(0,-16)), "Giao tim quá cuối nhánh");
Check(!a.FacesJunction(new(-10,-10)), "Giao tim không thể nằm trong bó vỉa");
Check(TurnRules.SameRail([new(1,2), new(2,3)], [new(1,2), new(2,3)]), "Đường dẫn không đổi mặt bằng");
Check(!TurnRules.SameRail([new(1,2)], [new(1,2),new(2,3)]), "Không đổi số đỉnh khi cập nhật");
Check(!TurnRules.SameRail([new(1,2),new(2,3)], [new(1,2), new(2,3.1)]), "Không ghi đè đường dẫn thay đổi XY");
Check(!TurnRules.SameRail([new(1,2),new(2,3)], [new(1,2), new(2,double.NaN)]), "Không ghi đè XY không xác định");
Console.WriteLine($"Đạt {count} kiểm tra rẽ phải V2.");
