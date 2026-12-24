using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad.Rebar2D;

namespace MyFirstProject.Commands.AT.ThongKeThep;

internal sealed record ThongKeThepOptions(ObjectId[] Sources, DraftUnits Units, bool ByDiameter, Point3d Position);
