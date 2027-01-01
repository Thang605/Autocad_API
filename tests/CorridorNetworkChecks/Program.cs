using MyFirstProject.Commands.CTC.CorridorMangLuoi;
using MyFirstProject.Commands.CTC.CorridorRePhaiV2;

int count = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    count++;
}
void Reject(Action test, string reason)
{
    try { test(); }
    catch (InvalidOperationException e) when (e.Message.Contains(reason)) { count++; return; }
    throw new Exception(reason);
}
var a = new Road("A", 0, 250, 7, 7);
var b = new Road("B", 0, 180, 3.5, 3.5);
var c = new Road("C", 0, 90, 3.5, 3.5);
var x = new Node("X", new(120, 0), new(a, 120, new(1,0), 12), new(b, 80, new(0,1), 12));
var t = new Node("T", new(180, 0), new(a, 180, new(1,0), 12), new(c, 0, new(0,1), 12));
Layout Solve(Node node, params Curb[] curbs) => NetworkPlanner.Solve([a,b], [node], curbs, 10);
var net = NetworkPlanner.Solve([a,b,c], [t,x], [], 10);
Check(net.Turns.Length == 6, "6 góc");
Check(net.Spans.Contains(new(a, 0, 106.5, Section.Full)), "cắt phía giảm");
Check(net.Spans.Contains(new(b, 97, 180, Section.Full)), "cắt phía tăng");
Check(net.Spans.Contains(new(a, 133.5, 166.5, Section.Full)), "giữa hai nút");
Check(net.Spans.Contains(new(a, 166.5, 193.5, Section.Right)), "giữ nửa phải");
Check(net.Spans.Contains(new(c, 17, 90, Section.Full)), "nhánh");
var reversed = t with { B = t.B with { Station = 90, Forward = new(0,-1) } };
var rev = NetworkPlanner.Solve([a,c], [reversed], [], 10);
Check(rev.Spans.Contains(new(c, 0, 73, Section.Full)), "nhánh đảo chiều");
Check(rev.Spans.Single(s => s.Kind != Section.Full).Kind == Section.Right, "không đảo nửa");
Check(NetworkPlanner.Solve([a,c],[t with { B = t.B with { Forward = new(0,-1) } }],[],10)
    .Spans.Any(s => s.Kind == Section.Left), "giữ trái");
var plan = new Curb("1A", Bend.Right(new(135.5,19), new(135.5,7), new(123.5,19),12));
var mixed = Solve(x, plan);
Check(mixed.Turns.Count(k => k.Source == null) == 3, "bù 3 góc");
Check(mixed.Turns.Single(k => k.Source == "1A").Arc.Radius == 12, "ưu tiên cung R12");
Check(mixed.Spans.Contains(new(a,135.5,250,Section.Full)), "ranh chung");
Check(mixed.Turns.Sum(k => k.In.Extra + k.Out.Extra) == 4, "kéo 2 đầu");
Reject(() => Solve(x,plan,plan), "trùng");
Reject(() => Solve(t with { B = x.B },plan), "không khớp tim");
Reject(() => Solve(x with { B = x.B with { Z = 12.02 } }), "Đường đỏ");
Reject(() => Solve(x with { B = x.B with { Station = 1 } }), "không đủ");
Reject(() => NetworkPlanner.Solve([a,b,c],[x,t with { A=t.A with {Station=145} }],[],10), "chồng");
Reject(() => NetworkPlanner.Solve([a,b,c],[x,t with {Position=x.Position}],[],10), "nhiều hơn");
Reject(() => NetworkPlanner.Solve([a,b,c],[x],[],10), "rời mạng");
Reject(() => NetworkPlanner.Solve([a,b,c],[x,t with { A=t.A with {Station=147} }],[],10), "đoạn nối");
Reject(() => Solve(x with { A=x.A with {Station=13.5} }), "không đủ");
var asym = a with { Left=6, Right=4 };
var variable = NetworkPlanner.Solve([asym,b],[x with { A=x.A with { Road=asym } }],[],10);
Check(variable.Spans.Contains(new(b,0,66,Section.Full)), "bề rộng phải bất đối xứng");
Check(variable.Spans.Contains(new(b,96,180,Section.Full)), "bề rộng trái bất đối xứng");
foreach (int angle in new[] { 65, 79, 92, 110, 121 })
{
    double rad = angle * Math.PI / 180;
    var skew = x with { B = x.B with { Forward = new(Math.Cos(rad), Math.Sin(rad)) } };
    var generated = Solve(skew);
    foreach (var k in generated.Turns)
    {
        Check(k.Arc.Incoming.Dot(k.In.Arm.Along) < -.999999, "tiếp tuyến vào");
        Check(k.Arc.Outgoing.Dot(k.Out.Arm.Along) > .999999, "tiếp tuyến ra");
        Check(Math.Abs(k.In.Arm.Along.Cross(k.Arc.Start - x.Position) - k.In.Arm.Width(true)) < .00001, "bề rộng");
    }
    Check(Solve(skew,generated.Turns.Select((k,i) => new Curb(i.ToString(),k.Arc)).ToArray())
        .Turns.All(k => k.Source != null), "nhận lại bốn cung xiên");
}
Console.WriteLine($"PASS {count} kiểm tra mạng đường");
