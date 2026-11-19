using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using MyFirstProject.Extensions;
namespace MyFirstProject.Civil_Tool
{
    // Helper class for corridor items in the list
    public class CorridorItem
    {
        public string CorridorName { get; set; }
        public ObjectId CorridorId { get; set; }

        public CorridorItem(string name, ObjectId id)
        {
            CorridorName = name;
            CorridorId = id;
        }

        public override string ToString()
        {
            return CorridorName;
        }
    }
}
