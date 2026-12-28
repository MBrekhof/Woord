using DevExpress.XtraEditors;
using Woord.Ai;
using Woord.Photos;

namespace Woord
{
    /// <summary>Web Photo on the Insert page.</summary>
    public partial class Form1
    {
        void InitializePhotos() =>
            illustrationsRibbonPageGroup1.ItemLinks.Add(Button("Web Photo", "icon%20builder/travel_mountains;Svg", "Search for a photo on the web, and insert it with its credit line", InsertPhoto));

        void InsertPhoto()
        {
            // Before the window: a search is too scarce for a photo that has nowhere to go.
            var tools = new DocumentTools(richEditControl, () => records);
            if (tools.PhotoProblem() is { } problem)
            {
                XtraMessageBox.Show(this, problem, "Woord", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var openverse = new Openverse();
            using var form = new PhotoForm(openverse);
            if (form.ShowDialog(this) != DialogResult.OK || form.Result is not { } chosen) return;
            tools.InsertPhoto(chosen.Photo, chosen.Data, chosen.Resized);
            richEditControl.Focus();
        }
    }
}
