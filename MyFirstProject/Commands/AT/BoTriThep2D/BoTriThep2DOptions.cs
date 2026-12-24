using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad.Rebar2D;

namespace MyFirstProject.Commands.AT.BoTriThep2D;

internal sealed record BoTriThep2DOptions(string Name, int Members, BeamSpec Spec, DraftUnits Units,
    bool AutoPlace, Point3d Section = default, Point3d Elevation = default);
