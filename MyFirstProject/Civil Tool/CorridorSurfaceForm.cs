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
    public partial class CorridorSurfaceForm : Form
    {
        // Form controls
        private GroupBox groupBoxCorridor;
        private System.Windows.Forms.Label lblCorridor;
        private ListBox lstCorridors;
        private System.Windows.Forms.Button btnSelectCorridors;
        private System.Windows.Forms.Button btnSelectAllCorridors;
        private System.Windows.Forms.Button btnClearSelection;

        private GroupBox groupBoxCorridorSurface;
        private CheckBox chkCreateTopSurface;
        private CheckBox chkCreateDatumSurface;
        private System.Windows.Forms.Label lblTopSurfaceName;
        private TextBox txtTopSurfaceName;
        private System.Windows.Forms.Label lblDatumSurfaceName;
        private TextBox txtDatumSurfaceName;
        private System.Windows.Forms.Label lblTopSurfaceStyle;
        private ComboBox cmbTopSurfaceStyle;
        private System.Windows.Forms.Label lblDatumSurfaceStyle;
        private ComboBox cmbDatumSurfaceStyle;

        private GroupBox groupBoxOptions;
        private CheckBox chkAddToSectionSources;
        private CheckBox chkRebuildCorridor;

        // Add Data (Link Codes) controls
        private GroupBox groupBoxLinkCodes;
        private System.Windows.Forms.Label lblTopLinkCodes;
        private CheckedListBox chkListTopLinkCodes;
        private System.Windows.Forms.Label lblDatumLinkCodes;
        private CheckedListBox chkListDatumLinkCodes;
        private CheckBox chkTopAddAsBreakline;
        private CheckBox chkDatumAddAsBreakline;
        private System.Windows.Forms.Button btnLoadCodes;

        private System.Windows.Forms.Button btnOK;
        private System.Windows.Forms.Button btnCancel;

        // Properties to store user selections
        public List<ObjectId> CorridorIds { get; private set; } = new List<ObjectId>();
        public List<string> CorridorNames { get; private set; } = new List<string>();
        public bool CreateTopSurface { get; private set; } = true;
        public bool CreateDatumSurface { get; private set; } = true;
        public string TopSurfaceName { get; private set; } = "Top";
        public string DatumSurfaceName { get; private set; } = "Datum";
        public ObjectId TopSurfaceStyleId { get; private set; } = ObjectId.Null;
        public ObjectId DatumSurfaceStyleId { get; private set; } = ObjectId.Null;
        public bool AddToSectionSources { get; private set; } = true;
        public bool RebuildCorridor { get; private set; } = true;
        public bool DialogResultOK { get; private set; } = false;

        // Link Codes properties
        public List<string> TopLinkCodes { get; private set; } = new List<string>();
        public List<string> DatumLinkCodes { get; private set; } = new List<string>();
        public bool TopAddAsBreakline { get; private set; } = true;
        public bool DatumAddAsBreakline { get; private set; } = true;

        public CorridorSurfaceForm()
        {
            InitializeComponent();
            LoadStyles();
            LoadAvailableCorridors();
        }

    }
}
