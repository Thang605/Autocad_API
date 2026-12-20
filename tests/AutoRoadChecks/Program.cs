using MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
using System.Reflection;

var cases = Assembly.GetExecutingAssembly().GetTypes().Where(t => t.Name.EndsWith("Checks") && t.IsAbstract && t.IsSealed).OrderBy(t=>t.Name).ToArray();
if(cases.Length == 0) throw new Exception("Thiếu kiểm thử");
foreach (var t in cases)
{
    Console.WriteLine(t.Name);
    t.GetMethod("Run",BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(null,null);
}
Console.WriteLine($"Đạt {cases.Length} nhóm kiểm tra.");

foreach (string file in args)
{
    var project=RouteConfig.Load(Path.GetFullPath(file));
    foreach(var route in project.Routes) Console.WriteLine($"{route.Code}: {RouteConfig.Check(route)}, {route.Water.Crossings.Length} vị trí thủy hệ. Chưa kiểm tra DWG.");
}
