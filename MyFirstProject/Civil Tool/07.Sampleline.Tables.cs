using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Extensions;
using ATable = Autodesk.AutoCAD.DatabaseServices.Table;
using CivSurface = Autodesk.Civil.DatabaseServices.TinSurface;

namespace Civil3DCsharp
{
    public partial class Sampleline
    {
        [CommandMethod("CTS_Tao_Bang_Toa_Do_Coc")]
        public static void CTSTaoBangToaDoCoc()
        {
            // start transantion
            using Transaction tr = A.Db.TransactionManager.StartTransaction();
            try
            {
                UserInput uI = new();
                UtilitiesCAD uti = new();

                //start here

                // get an alignment
                ObjectId alignmentId = UserInput.GAlignmentId("\n Chọn tim đường " + "for export coordinate table");
                Alignment? alignment = tr.GetObject(alignmentId, OpenMode.ForRead) as Alignment;
                //get the first samplelineGroup
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                ObjectId sampleLineGroup = alignment.GetSampleLineGroupIds()[0];
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                SampleLineGroup? samplelineGroup = tr.GetObject(sampleLineGroup, OpenMode.ForRead) as SampleLineGroup;

                //check number of sampleline in samplelinegroup
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                ObjectIdCollection sampleLineIds = samplelineGroup.GetSampleLineIds();
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                int numberSampleline = sampleLineIds.Count + 1;

                // get coordinate and name of point
                string[] samplelineName = new string[numberSampleline];
                string[] eastings = new string[numberSampleline];
                string[] northings = new string[numberSampleline];
                int orderSampleline = 1;
                foreach (ObjectId sampleLineId in sampleLineIds)
                {
                    SampleLine? sampleline = tr.GetObject(sampleLineId, OpenMode.ForRead) as SampleLine;
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                    Double station = sampleline.Station;
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                    double easting = 0;
                    double northing = 0;
                    alignment.PointLocation(station, 0, ref easting, ref northing);
                    samplelineName[orderSampleline] = sampleline.Name.ToUpper();
                    eastings[orderSampleline] = Convert.ToString(Math.Round(easting, 3));
                    northings[orderSampleline] = Convert.ToString(Math.Round(northing, 3));
                    orderSampleline++;
                }

                //create a coordinate table
                UtilitiesCAD.CreateTableCoordinate(numberSampleline, 3, alignment.Name, samplelineName, eastings, northings);

                // draw polyline for check coordinnate
                UtilitiesCAD.CreateOpenPolyline(numberSampleline, eastings, northings);


                tr.Commit();
            }
            catch (Autodesk.AutoCAD.Runtime.Exception e)
            {
                A.Ed.WriteMessage(e.Message);
            }
        }

        [CommandMethod("CTS_Tao_Bang_Toa_Do_Coc_2")]
        public static void CTSTaoBangToaDoCoc2()
        {
            // start transantion
            using Transaction tr = A.Db.TransactionManager.StartTransaction();
            try
            {
                UserInput uI = new();
                UtilitiesCAD uti = new();

                //start here

                // get an alignment
                ObjectId alignmentId = UserInput.GAlignmentId("\n Chọn tim đường " + "for export coordinate table");
                Alignment? alignment = tr.GetObject(alignmentId, OpenMode.ForRead) as Alignment;
                //get the first samplelineGroup
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                ObjectId sampleLineGroup = alignment.GetSampleLineGroupIds()[0];
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                SampleLineGroup? samplelineGroup = tr.GetObject(sampleLineGroup, OpenMode.ForRead) as SampleLineGroup;

                //check number of sampleline in samplelinegroup
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                ObjectIdCollection sampleLineIds = samplelineGroup.GetSampleLineIds();
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                int numberSampleline = sampleLineIds.Count + 1;

                // get coordinate and name of point
                string[] samplelineName = new string[numberSampleline];
                string[] eastings = new string[numberSampleline];
                string[] northings = new string[numberSampleline];
                string[] stations = new string[numberSampleline];
                int orderSampleline = 1;
                foreach (ObjectId sampleLineId in sampleLineIds)
                {
                    SampleLine? sampleline = tr.GetObject(sampleLineId, OpenMode.ForRead) as SampleLine;
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                    Double station = sampleline.Station;
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                    double easting = 0;
                    double northing = 0;
                    alignment.PointLocation(station, 0, ref easting, ref northing);
                    samplelineName[orderSampleline] = sampleline.Name.ToUpper();
                    eastings[orderSampleline] = Convert.ToString(Math.Round(easting, 3));
                    northings[orderSampleline] = Convert.ToString(Math.Round(northing, 3));
                    stations[orderSampleline] = Convert.ToString(Math.Round(station, 3));
                    orderSampleline++;
                }

                //create a coordinate table
                UtilitiesCAD.CreateTableCoordinate2(numberSampleline, 4, alignment.Name, samplelineName, eastings, northings, stations);

                // draw polyline for check coordinnate
                UtilitiesCAD.CreateOpenPolyline(numberSampleline, eastings, northings);


                tr.Commit();
            }
            catch (Autodesk.AutoCAD.Runtime.Exception e)
            {
                A.Ed.WriteMessage(e.Message);
            }
        }

        [CommandMethod("CTS_Tao_Bang_Toa_Do_Coc_3")]
        public static void CTSTaoBangToaDoCoc3()
        {
            // start transantion
            using Transaction tr = A.Db.TransactionManager.StartTransaction();
            try
            {
                UserInput uI = new();
                UtilitiesCAD uti = new();

                //start here

                // get an alignment
                ObjectId surfaceId = UserInput.GObjId("Chọn mặt phẳng cần lấy cao độ:");
                CivSurface? civSurface = tr.GetObject(surfaceId, OpenMode.ForRead) as CivSurface;
                ObjectId alignmentId = UserInput.GAlignmentId("\n Chọn tim đường " + "for export coordinate table");
                Alignment? alignment = tr.GetObject(alignmentId, OpenMode.ForRead) as Alignment;
                //get the first samplelineGroup
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                ObjectId sampleLineGroup = alignment.GetSampleLineGroupIds()[0];
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                SampleLineGroup? samplelineGroup = tr.GetObject(sampleLineGroup, OpenMode.ForRead) as SampleLineGroup;

                //check number of sampleline in samplelinegroup
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                ObjectIdCollection sampleLineIds = samplelineGroup.GetSampleLineIds();
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                int numberSampleline = sampleLineIds.Count + 1;

                // get coordinate and name of point
                string[] samplelineName = new string[numberSampleline];
                string[] eastings = new string[numberSampleline];
                string[] northings = new string[numberSampleline];
                string[] elevation = new string[numberSampleline];
                int orderSampleline = 1;
                foreach (ObjectId sampleLineId in sampleLineIds)
                {
                    SampleLine? sampleline = tr.GetObject(sampleLineId, OpenMode.ForRead) as SampleLine;
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                    Double station = sampleline.Station;
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                    double easting = 0;
                    double northing = 0;
                    double elevate = 0;
                    alignment.PointLocation(station, 0, ref easting, ref northing);
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                    elevate = civSurface.FindElevationAtXY(easting, northing);
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                    samplelineName[orderSampleline] = sampleline.Name.ToUpper();
                    eastings[orderSampleline] = Convert.ToString(Math.Round(easting, 3));
                    northings[orderSampleline] = Convert.ToString(Math.Round(northing, 3));
                    elevation[orderSampleline] = Convert.ToString(Math.Round(elevate, 3));
                    orderSampleline++;
                }

                //create a coordinate table
                UtilitiesCAD.CreateTableCoordinate2(numberSampleline, 4, alignment.Name, samplelineName, eastings, northings, elevation);

                // draw polyline for check coordinnate
                UtilitiesCAD.CreateOpenPolyline(numberSampleline, eastings, northings);


                tr.Commit();
            }
            catch (Autodesk.AutoCAD.Runtime.Exception e)
            {
                A.Ed.WriteMessage(e.Message);
            }
        }

        [CommandMethod("CTS_Cap_Nhat_2_Bang_Toa_Do_Coc")]
        public static void ATUPdate2Table()
        {
            // start transantion
            using Transaction tr = A.Db.TransactionManager.StartTransaction();
            try
            {
                UserInput UI = new();
                UtilitiesCAD CAD = new();
                UtilitiesC3D C3D = new();
                //start here
                ObjectId tableId1 = UserInput.GTable("Chọn 1 bảng " + "for source table:");
                ATable? table1 = tr.GetObject(tableId1, OpenMode.ForRead) as ATable;
                ObjectId tableId2 = UserInput.GTable("Chọn 1 bảng " + "for destinate table:");
                ATable? table2 = tr.GetObject(tableId2, OpenMode.ForWrite) as ATable;

                //Update table
#pragma warning disable CS8602 // Dereference of a possibly null reference.
#pragma warning disable CS8602 // Dereference of a possibly null reference.
                if (table2.Rows.Count == table1.Rows.Count)
                {
                    for (int i = 2; i < table2.Rows.Count; i++)
                    {
                        table2.Cells[i, 0].TextHeight = 2;
                        table2.Cells[i, 0].TextString = table1.Cells[i, 0].TextString;
                        table2.Cells[i, 0].Alignment = CellAlignment.MiddleCenter;

                        table2.Cells[i, 1].TextHeight = 2;
                        table2.Cells[i, 1].TextString = table1.Cells[i, 1].TextString;
                        table2.Cells[i, 1].Alignment = CellAlignment.MiddleCenter;

                        table2.Cells[i, 2].TextHeight = 2;
                        table2.Cells[i, 2].TextString = table1.Cells[i, 2].TextString;
                        table2.Cells[i, 2].Alignment = CellAlignment.MiddleCenter;
                    }
                    ;
                }
#pragma warning restore CS8602 // Dereference of a possibly null reference.
#pragma warning restore CS8602 // Dereference of a possibly null reference.
                ;

                if (table2.Rows.Count < table1.Rows.Count)
                {
                    table2.InsertRows(3, 5, table1.Rows.Count - table2.Rows.Count);
                    for (int i = 2; i < table2.Rows.Count; i++)
                    {
                        table2.Cells[i, 0].TextHeight = 2;
                        table2.Cells[i, 0].TextString = table1.Cells[i, 0].TextString;
                        table2.Cells[i, 0].Alignment = CellAlignment.MiddleCenter;

                        table2.Cells[i, 1].TextHeight = 2;
                        table2.Cells[i, 1].TextString = table1.Cells[i, 1].TextString;
                        table2.Cells[i, 1].Alignment = CellAlignment.MiddleCenter;

                        table2.Cells[i, 2].TextHeight = 2;
                        table2.Cells[i, 2].TextString = table1.Cells[i, 2].TextString;
                        table2.Cells[i, 2].Alignment = CellAlignment.MiddleCenter;

                    }
                    ;
                }
                ;
                if (table2.Rows.Count > table1.Rows.Count)
                {
                    table2.DeleteRows(3, table2.Rows.Count - table1.Rows.Count);
                    for (int i = 2; i < table2.Rows.Count; i++)
                    {
                        table2.Cells[i, 0].TextHeight = 2;
                        table2.Cells[i, 0].TextString = table1.Cells[i, 0].TextString;
                        table2.Cells[i, 0].Alignment = CellAlignment.MiddleCenter;

                        table2.Cells[i, 1].TextHeight = 2;
                        table2.Cells[i, 1].TextString = table1.Cells[i, 1].TextString;
                        table2.Cells[i, 1].Alignment = CellAlignment.MiddleCenter;

                        table2.Cells[i, 2].TextHeight = 2;
                        table2.Cells[i, 2].TextString = table1.Cells[i, 2].TextString;
                        table2.Cells[i, 2].Alignment = CellAlignment.MiddleCenter;

                    }
                    ;
                }
                ;


                tr.Commit();
            }
            catch (Autodesk.AutoCAD.Runtime.Exception e)
            {
                A.Ed.WriteMessage(e.Message);
            }
        }
    }
}
