using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class MatchElevation{
[CommandMethod("MATCHELEV")]public void Fix(){
using var f=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(MatchElevation).Assembly.Location),"fixe.txt"));f.AutoFlush=true;
try{
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;
using var tr=db.TransactionManager.StartTransaction();var cd=CivilDocument.GetCivilDocument(db);var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),OpenMode.ForWrite);
var bs=c.Baselines.Cast<Baseline>().ToArray();var dn=bs.Single(b=>b.Name=="BL-DN2-DN2");
var d=(Alignment)tr.GetObject(dn.AlignmentId,OpenMode.ForRead);var dp=(Profile)tr.GetObject(dn.ProfileId,OpenMode.ForRead);
var ms=(BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db),OpenMode.ForWrite);
var lt=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);var layer=new LayerTableRecord{Name="C3D-Target-CaoDo-N4-2-N5-2",IsPlottable=false,IsOff=true};lt.UpgradeOpen();lt.Add(layer);tr.AddNewlyCreatedDBObject(layer,true);
foreach(var b in bs.Where(b=>b.Name.StartsWith("BL KN N"))){
var branch=bs.Single(k=>k.Name=="BL "+b.Name.Split(' ')[2]);var a=(Alignment)tr.GetObject(branch.AlignmentId,OpenMode.ForRead);var p=(Profile)tr.GetObject(branch.ProfileId,OpenMode.ForRead);
var ca=(Alignment)tr.GetObject(b.AlignmentId,OpenMode.ForRead);var reg=b.BaselineRegions[0];
double x=0,y=0,center=0,off=0;a.PointLocation(0,0,ref x,ref y);d.StationOffset(x,y,ref center,ref off);
int dir=b.Name.EndsWith(" A")?-1:1;
var pts=new Point3dCollection();
void Append(Alignment al,Profile pr,double st){double xx=0,yy=0;al.PointLocation(st,0,ref xx,ref yy);pts.Add(new Point3d(xx,yy,pr.ElevationAt(st)));}
for(int i=25;i>=1;i--)Append(d,dp,center+dir*i);
Append(a,p,0);for(int i=1;i<=25;i++)Append(a,p,i);
var rail=new Polyline3d(Poly3dType.SimplePoly,pts,false);ms.AppendEntity(rail);tr.AddNewlyCreatedDBObject(rail,true);rail.LayerId=layer.ObjectId;
var tt=reg.GetTargets();var elev=tt.Cast<SubassemblyTargetInfo>().Single(k=>k.LogicalName=="CaoDoMepDuong");elev.TargetIds=new ObjectIdCollection(new[]{rail.ObjectId});reg.SetTargets(tt);
f.WriteLine($"{b.Name} target {rail.Handle} crossing z {dp.ElevationAt(center)} / {p.ElevationAt(0)}");
}
c.Rebuild();tr.Commit();f.WriteLine("OK");
}catch(System.Exception e){f.WriteLine(e);}
}}
