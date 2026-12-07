using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
public class RefreshRoads{
[CommandMethod("REFRESHROADS")]public void Refresh(){
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;
using var tr=db.TransactionManager.StartTransaction();
var id=CivilDocument.GetCivilDocument(db).CorridorCollection.Cast<ObjectId>().Single();
var c=(Corridor)tr.GetObject(id,OpenMode.ForWrite);c.Rebuild();tr.Commit();
}}
