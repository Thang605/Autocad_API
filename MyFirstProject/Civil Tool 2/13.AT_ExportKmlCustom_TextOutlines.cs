using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

using AcadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using FontStyle = System.Drawing.FontStyle;

namespace Civil3DCsharp
{
    public partial class AT_ExportKmlCustom_Commands
    {
        internal static List<List<Point3d>> BuildVectorTextOutlines(
            AcadEntity ent,
            Transaction tr,
            Matrix3d? extraTransform = null)
        {
            if (ent is DBText dbText)
                return BuildDbTextOutlines(dbText, tr, extraTransform);
            if (ent is MText mText)
                return BuildMTextOutlines(mText, tr, extraTransform);
            return new List<List<Point3d>>();
        }

        private static List<List<Point3d>> BuildDbTextOutlines(
            DBText dbText, Transaction tr, Matrix3d? extraTransform)
        {
            string text = (dbText.TextString ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(text)) return new List<List<Point3d>>();

            double height = dbText.Height > 1e-4 ? dbText.Height : 1.0;
            double widthFactor = dbText.WidthFactor > 0.05 ? dbText.WidthFactor : 1.0;
            string fontName = ResolveFontFamilyName(tr, dbText.TextStyleId);

            List<List<Point2d>> localLoops = RenderLinesToLocal2d(
                new[] { text }, fontName, height, widthFactor, lineStepFactor: 1.45,
                out double minX, out double maxX, out double minY, out double maxY);
            if (localLoops.Count == 0) return new List<List<Point3d>>();

            double dx = dbText.HorizontalMode switch
            {
                TextHorizontalMode.TextCenter or TextHorizontalMode.TextMid
                    or TextHorizontalMode.TextAlign or TextHorizontalMode.TextFit => -0.5 * (minX + maxX),
                TextHorizontalMode.TextRight => -maxX,
                _ => 0.0
            };

            double dy = dbText.VerticalMode switch
            {
                TextVerticalMode.TextTop => -maxY,
                TextVerticalMode.TextVerticalMid => -0.5 * (minY + maxY),
                TextVerticalMode.TextBottom => -minY,
                _ => 0.0
            };

            bool useAlignPt = (dbText.HorizontalMode != TextHorizontalMode.TextLeft ||
                               dbText.VerticalMode != TextVerticalMode.TextBase) &&
                              dbText.HorizontalMode != TextHorizontalMode.TextAlign &&
                              dbText.HorizontalMode != TextHorizontalMode.TextFit;
            Point3d anchor = useAlignPt ? dbText.AlignmentPoint : dbText.Position;
            if (useAlignPt && anchor.DistanceTo(Point3d.Origin) < 1e-6 &&
                dbText.Position.DistanceTo(Point3d.Origin) > 1e-6)
            {
                anchor = dbText.Position;
            }

            Vector3d normal = dbText.Normal.Length > 1e-9 ? dbText.Normal.GetNormal() : Vector3d.ZAxis;
            Matrix3d ocsToWcs = Matrix3d.PlaneToWorld(new Plane(Point3d.Origin, normal));
            Vector3d xDir = Vector3d.XAxis.TransformBy(ocsToWcs).RotateBy(dbText.Rotation, normal).GetNormal();
            Vector3d yDir = normal.CrossProduct(xDir).GetNormal();

            return ProjectLocal2dLoopsToWorld(localLoops, dx, dy, anchor, xDir, yDir, extraTransform);
        }

        private static List<List<Point3d>> BuildMTextOutlines(
            MText mText, Transaction tr, Matrix3d? extraTransform)
        {
            string raw = string.IsNullOrEmpty(mText.Text) ? mText.Contents : mText.Text;
            string[] lines = ExtractCleanMTextLines(raw);
            if (lines.Length == 0) return new List<List<Point3d>>();

            double height = mText.TextHeight > 1e-4 ? mText.TextHeight : 1.0;
            double lineFactor = 1.45 * (mText.LineSpacingFactor > 0.2 ? mText.LineSpacingFactor : 1.0);
            string fontName = ResolveFontFamilyName(tr, mText.TextStyleId);

            List<List<Point2d>> localLoops = RenderLinesToLocal2d(
                lines, fontName, height, widthFactor: 1.0, lineFactor,
                out double minX, out double maxX, out double minY, out double maxY);
            if (localLoops.Count == 0) return new List<List<Point3d>>();

            AttachmentPoint att = mText.Attachment;
            double dx = att switch
            {
                AttachmentPoint.TopCenter or AttachmentPoint.MiddleCenter or AttachmentPoint.BottomCenter => -0.5 * (minX + maxX),
                AttachmentPoint.TopRight or AttachmentPoint.MiddleRight or AttachmentPoint.BottomRight => -maxX,
                _ => -minX
            };
            double dy = att switch
            {
                AttachmentPoint.TopLeft or AttachmentPoint.TopCenter or AttachmentPoint.TopRight => -maxY,
                AttachmentPoint.MiddleLeft or AttachmentPoint.MiddleCenter or AttachmentPoint.MiddleRight => -0.5 * (minY + maxY),
                _ => -minY
            };

            Vector3d normal = mText.Normal.Length > 1e-9 ? mText.Normal.GetNormal() : Vector3d.ZAxis;
            Vector3d xDir = mText.Direction.Length > 1e-9
                ? mText.Direction.GetNormal()
                : Vector3d.XAxis.TransformBy(Matrix3d.PlaneToWorld(new Plane(Point3d.Origin, normal))).RotateBy(mText.Rotation, normal).GetNormal();
            Vector3d yDir = normal.CrossProduct(xDir).GetNormal();

            return ProjectLocal2dLoopsToWorld(localLoops, dx, dy, mText.Location, xDir, yDir, extraTransform);
        }

        private static string ResolveFontFamilyName(Transaction tr, ObjectId textStyleId)
        {
            const string fallback = "Tahoma";
            if (textStyleId.IsNull || !textStyleId.IsValid || textStyleId.IsErased) return fallback;

            try
            {
                if (tr.GetObject(textStyleId, OpenMode.ForRead) is TextStyleTableRecord tstr)
                {
                    string typeFace = tstr.Font.TypeFace;
                    if (!string.IsNullOrWhiteSpace(typeFace) && IsValidFontFamily(typeFace))
                        return typeFace;

                    string fileName = System.IO.Path.GetFileNameWithoutExtension(tstr.FileName ?? string.Empty);
                    if (!string.IsNullOrWhiteSpace(fileName) &&
                        !tstr.FileName.EndsWith(".shx", StringComparison.OrdinalIgnoreCase) &&
                        IsValidFontFamily(fileName))
                    {
                        return fileName;
                    }
                }
            }
            catch { }
            return fallback;
        }

        private static bool IsValidFontFamily(string familyName)
        {
            try
            {
                using var ff = new FontFamily(familyName);
                return ff.IsStyleAvailable(FontStyle.Regular) ||
                       ff.IsStyleAvailable(FontStyle.Bold) ||
                       ff.IsStyleAvailable(FontStyle.Italic);
            }
            catch { return false; }
        }

        private static string[] ExtractCleanMTextLines(string? input)
        {
            if (string.IsNullOrEmpty(input)) return Array.Empty<string>();
            string s = input.Replace("\r\n", "\n").Replace("\r", "\n");
            s = Regex.Replace(s, @"\\[Pp]", "\n");
            string[] rawLines = s.Split('\n');
            var result = new List<string>(rawLines.Length);
            foreach (string rawLine in rawLines)
            {
                string clean = StripMTextFormatting(rawLine);
                if (!string.IsNullOrWhiteSpace(clean)) result.Add(clean);
            }
            return result.ToArray();
        }

        private static List<List<Point2d>> RenderLinesToLocal2d(
            string[] lines, string fontName, double cadHeight, double widthFactor, double lineStepFactor,
            out double minX, out double maxX, out double minY, out double maxY)
        {
            var loops = new List<List<Point2d>>();
            minX = minY = double.MaxValue;
            maxX = maxY = double.MinValue;

            const float emSize = 100.0f;
            using FontFamily family = CreateSafeFontFamily(fontName);
            using var sf = new StringFormat(StringFormat.GenericTypographic);
            sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;

            FontStyle style = family.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;
            float hPx = emSize * 0.72f;
            float baselineY = emSize * 0.85f;
            using (var refPath = new GraphicsPath())
            {
                refPath.AddString("H", family, (int)style, emSize, PointF.Empty, sf);
                RectangleF refBounds = refPath.GetBounds();
                if (refBounds.Height > 1.0f)
                {
                    hPx = refBounds.Height;
                    baselineY = refBounds.Bottom;
                }
            }

            double scale = cadHeight / hPx;
            double lineStepCad = cadHeight * lineStepFactor;

            for (int lineIdx = 0; lineIdx < lines.Length; lineIdx++)
            {
                using var path = new GraphicsPath();
                path.AddString(lines[lineIdx], family, (int)style, emSize, PointF.Empty, sf);
                if (path.PointCount == 0) continue;

                using var flatMatrix = new System.Drawing.Drawing2D.Matrix();
                path.Flatten(flatMatrix, 0.4f);

                PointF[] pathPts = path.PathPoints;
                if (pathPts.Length == 0) continue;

                using var iter = new GraphicsPathIterator(path);
                double yOffset = -lineIdx * lineStepCad;
                while (iter.NextSubpath(out int start, out int end, out bool isClosed) > 0)
                {
                    if (end <= start) continue;
                    var seg = new List<Point2d>(end - start + 2);
                    for (int i = start; i <= end; i++)
                    {
                        double lx = pathPts[i].X * scale * widthFactor;
                        double ly = (baselineY - pathPts[i].Y) * scale + yOffset;
                        if (lx < minX) minX = lx;
                        if (lx > maxX) maxX = lx;
                        if (ly < minY) minY = ly;
                        if (ly > maxY) maxY = ly;
                        seg.Add(new Point2d(lx, ly));
                    }
                    if (isClosed && seg.Count >= 2 && seg[0].GetDistanceTo(seg[^1]) > 1e-4)
                        seg.Add(seg[0]);
                    if (seg.Count >= 2) loops.Add(seg);
                }
            }

            if (loops.Count == 0) minX = maxX = minY = maxY = 0.0;
            return loops;
        }

        private static FontFamily CreateSafeFontFamily(string fontName)
        {
            try { return new FontFamily(fontName); }
            catch
            {
                try { return new FontFamily("Tahoma"); }
                catch { return new FontFamily(System.Drawing.Text.GenericFontFamilies.SansSerif); }
            }
        }

        private static List<List<Point3d>> ProjectLocal2dLoopsToWorld(
            List<List<Point2d>> localLoops, double dx, double dy,
            Point3d origin, Vector3d xDir, Vector3d yDir, Matrix3d? extraTransform)
        {
            var result = new List<List<Point3d>>(localLoops.Count);
            foreach (List<Point2d> loop in localLoops)
            {
                var pts3d = new List<Point3d>(loop.Count);
                foreach (Point2d p in loop)
                {
                    Point3d wp = origin + xDir * (p.X + dx) + yDir * (p.Y + dy);
                    if (extraTransform.HasValue) wp = wp.TransformBy(extraTransform.Value);
                    pts3d.Add(wp);
                }
                result.Add(pts3d);
            }
            return result;
        }
    }
}
