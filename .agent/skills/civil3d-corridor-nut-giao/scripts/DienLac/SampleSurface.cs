using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class SampleSurface{
[CommandMethod("CHECKTOP")]public void Read(){
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;
using var f=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(SampleSurface).Assembly.Location),"top.txt"));f.AutoFlush=true;
var cd=CivilDocument.GetCivilDocument(db);using var tr=db.TransactionManager.StartTransaction();
var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),OpenMode.ForRead);
var top=cd.GetSurfaceIds().Cast<ObjectId>().Select(id=>(Autodesk.Civil.DatabaseServices.Surface)tr.GetObject(id,OpenMode.ForRead)).Single(s=>s.Name=="MoHinh-L_top");
var bs=c.Baselines.Cast<Baseline>().ToArray();
foreach(var item in new[]{("BL N4-2",0d,13.5),("BL N5-2",0d,13.5),("BL-DN2-DN2",125d,152d),("BL-DN2-DN2",196.821837,225.844415)}){
var b=bs.Single(b=>b.Name==item.Item1);var a=(Alignment)tr.GetObject(b.AlignmentId,OpenMode.ForRead);var p=(Profile)tr.GetObject(b.ProfileId,OpenMode.ForRead);double mx=0,at=0;int gaps=0,n=0;
for(double s=item.Item2;s<=item.Item3;s+=0.25){double x=0,y=0;a.PointLocation(s,0,ref x,ref y);
try{var dz=Math.Abs(top.FindElevationAtXY(x,y)-p.ElevationAt(s));if(dz>mx){mx=dz;at=s;}n++;}catch{gaps++;}}
f.WriteLine($"{item} top axis max error {mx:F6} at {at} valid {n} gaps {gaps}");}
}}
