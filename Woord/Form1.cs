using DevExpress.XtraBars.Ribbon;

namespace Woord
{
    public partial class Form1 : RibbonForm
    {
        public Form1()
        {
            InitializeComponent();
            InitializeRichEditControl();
            ribbonControl.SelectedPage = homeRibbonPage1;
        }
        void InitializeRichEditControl()
        {
            // Double-click / "Open with" passes the file as the first argument.
            var args = Environment.GetCommandLineArgs();
            if (args.Length > 1 && System.IO.File.Exists(args[1]))
                richEditControl.LoadDocument(args[1]);
        }

    }
}