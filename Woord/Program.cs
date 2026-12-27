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
            Application.Run(args is [NewSheet] ? new SheetForm() : args is [Recover, var copy] && SheetForm.IsSheet(copy) ? new SheetForm(copy, recover: true) : args is [var path, ..] && SheetForm.IsSheet(path) ? new SheetForm(Path.GetFullPath(path)) : new Form1());

            // Every window is a process, so a skin that is not remembered would only change one of them.
            if ((skin, palette) == (look.SkinName, look.ActiveSvgPaletteName)) return;
            try { AppSettings.Update(s => (s.Skin, s.SkinPalette) = (look.SkinName, look.ActiveSvgPaletteName)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // only a preference
        }

        public const string NewSheet = "/sheet", Recover = "/recover";

        /// <summary>Another window is another process: a crash or a busy window never touches the other documents.</summary>
        public static void OpenWindow(params string[] arguments) => Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments));
    }
}