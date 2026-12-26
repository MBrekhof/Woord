using System.Diagnostics;
using DevExpress.LookAndFeel;
using Woord.Sheets;

namespace Woord
{
    internal static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            // To customize application configuration such as set high DPI settings or default font,
            // see https://aka.ms/applicationconfiguration.
            ApplicationConfiguration.Initialize();
            var look = UserLookAndFeel.Default;
            var settings = AppSettings.Load();
            if (settings.Skin != "") look.SetSkinStyle(settings.Skin, settings.SkinPalette);
            var (skin, palette) = (look.SkinName, look.ActiveSvgPaletteName);
            Application.Run(args is [NewSheet] ? new SheetForm() : args is [var path, ..] && SheetForm.IsSheet(path) ? new SheetForm(Path.GetFullPath(path)) : new Form1());

            // Every window is a process, so a skin that is not remembered would only change one of them.
            if ((skin, palette) == (look.SkinName, look.ActiveSvgPaletteName)) return;
            settings = AppSettings.Load();
            (settings.Skin, settings.SkinPalette) = (look.SkinName, look.ActiveSvgPaletteName);
            try { settings.Save(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // only a preference
        }

        public const string NewSheet = "/sheet";

        /// <summary>Another window is another process: a crash or a busy window never touches the other documents.</summary>
        public static void OpenWindow(string argument) => Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [argument]));
    }
}