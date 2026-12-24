using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad.Rebar2D;

namespace MyFirstProject.Commands.AT.RaiThep2D;

internal sealed record RaiThep2DOptions(string Name, string Mark, int Members, int Diameter, bool ByStep,
    int Step, int Count, int Extra, DraftUnits Units, ObjectId Source, Point3d First = default, Point3d Last = default);
