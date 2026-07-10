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
        }

    }
}