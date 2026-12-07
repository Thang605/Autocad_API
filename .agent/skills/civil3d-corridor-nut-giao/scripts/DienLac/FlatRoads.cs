using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class FlatRoads{
[CommandMethod("FLATADD")]public void Add()=>Run(true);
[CommandMethod("FLATCHECK")]public void Check()=>Run(false);
void Run(bool edit){
using var f=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(FlatRoads).Assembly.Location),edit?"add.txt":"check.txt"));f.AutoFlush=true;
try{
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;
using var tr=db.TransactionManager.StartTransaction();
var cd=CivilDocument.GetCivilDocument(db);
var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),edit?OpenMode.ForWrite:OpenMode.ForRead);
var poly=(Polyline)tr.GetObject(db.GetObjectId(false,new Handle(0xadc5),0),OpenMode.ForRead);
var surf=cd.GetSurfaceIds().Cast<ObjectId>().Select(id=>(Autodesk.Civil.DatabaseServices.Surface)tr.GetObject(id,OpenMode.ForRead)).Single(s=>s.Name=="MoHinh-L_top");
var sample=c.Baselines.Cast<Baseline>().Single(b=>((Alignment)tr.GetObject(b.AlignmentId,OpenMode.ForRead)).Name=="N5-1");
var sampleP=(Profile)tr.GetObject(sample.ProfileId,OpenMode.ForRead);
var names=new[]{"N4-2","N5-2"};
foreach(var name in names){
var a=cd.GetAlignmentIds().Cast<ObjectId>().Select(id=>(Alignment)tr.GetObject(id,OpenMode.ForRead)).Single(a=>a.Name==name);
var hits=new Point3dCollection();a.IntersectWith(poly,Intersect.OnBothOperands,hits,IntPtr.Zero,IntPtr.Zero);
if(hits.Count!=1)throw new InvalidOperationException("Boundary count");
double end=0,off=0;a.StationOffset(hits[0].X,hits[0].Y,ref end,ref off);
double Top(double s){double x=0,y=0;a.PointLocation(s,0,ref x,ref y);return surf.FindElevationAtXY(x,y);}
if(edit){
double z=Math.Round(Top(0),3);
double low=0,high=0;
for(high=0.1;high<end;high+=0.1){try{Top(high);low=high;}catch{break;}}
for(int i=0;i<25;i++){double m=(low+high)/2;try{Top(m);low=m;}catch{high=m;}}
if(low>=end-0.1)throw new InvalidOperationException("No gap");
var pid=Profile.CreateByLayout("TK "+name+" 0pct",a.ObjectId,sampleP.LayerId,sampleP.StyleId,cd.Styles.LabelSetStyles.ProfileLabelSetStyles[0]);
var p=(Profile)tr.GetObject(pid,OpenMode.ForWrite);p.PVIs.AddPVI(a.StartingStation,z);p.PVIs.AddPVI(end,z);
var bl=c.Baselines.Add("BL "+name,a.ObjectId,pid);
var reg=bl.BaselineRegions.Add("RG "+name+" MC13",sample.BaselineRegions[0].AssemblyId,low,end);
f.WriteLine($"{name} added {low:F5} - {end:F5} Z {z}");
}else{
var bl=c.Baselines.Cast<Baseline>().Single(b=>b.AlignmentId==a.ObjectId);
var p=(Profile)tr.GetObject(bl.ProfileId,OpenMode.ForRead);
var reg=bl.BaselineRegions.Cast<BaselineRegion>().Single();
double z=p.ElevationAt(reg.StartStation);
if(Math.Abs(reg.EndStation-end)>0.001 || Math.Abs(p.ElevationAt(end)-z)>0.0001 || reg.AppliedAssemblies.Count<2)throw new InvalidOperationException("Extent or profile");
foreach(AppliedAssembly aa in reg.AppliedAssemblies)if(aa.GetAppliedSubassemblies().Cast<AppliedSubassembly>().Any(sub=>sub.Points.Count==0))throw new InvalidOperationException("Empty geometry");
foreach(double s in new[]{(reg.StartStation+end)/2,end-0.01}){var top=Top(s);f.WriteLine($"{name} {s} surface {top} profile {z}");if(Math.Abs(top-z)>0.005)throw new InvalidOperationException("Surface elevation");}
f.WriteLine($"{name} {reg.StartStation:F3} to {end:F3}, sections {reg.AppliedAssemblies.Count}, Z {z}");
}}
if(edit)c.Rebuild();if(c.IsOutOfDate)throw new InvalidOperationException("Out of date");
tr.Commit();f.WriteLine("OK");
}catch(System.Exception ex){f.WriteLine(ex);}
}}
