using System.Diagnostics;
using DevExpress.LookAndFeel;
using DevExpress.Utils.Svg;
using DevExpress.XtraSplashScreen;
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
            try
            {
                if (IsOnlyWindow()) ShowSplash();
                Form form = args is [NewSheet] ? new SheetForm() : args is [Recover, var copy] && SheetForm.IsSheet(copy) ? new SheetForm(copy, recover: true) : args is [var path, ..] && SheetForm.IsSheet(path) ? new SheetForm(Path.GetFullPath(path)) : new Form1();
                form.Icon = new Icon(Resource("Woord.ico"));
                // Not at Shown: the window may ask something there, and that would be behind the splash screen.
                form.VisibleChanged += (_, _) => SplashScreenManager.CloseForm(false);
                Application.Run(form);
            }
            catch
            {
                SplashScreenManager.CloseForm(false); // or it would stay in front of the message
                throw;
            }

            // Every window is a process, so a skin that is not remembered would only change one of them.
            if ((skin, palette) == (look.SkinName, look.ActiveSvgPaletteName)) return;
            try { AppSettings.Update(s => (s.Skin, s.SkinPalette) = (look.SkinName, look.ActiveSvgPaletteName)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // only a preference
        }

        /// <summary>Every window is a process, so the splash screen would otherwise come with each document.</summary>
        static bool IsOnlyWindow()
        {
            using var me = Process.GetCurrentProcess();
            return Process.GetProcessesByName(me.ProcessName).Length == 1;
        }

        static void ShowSplash()
        {
            var options = new FluentSplashScreenOptions { Title = "Woord", Subtitle = "", RightFooter = "Starting...", LoadingIndicatorType = FluentLoadingIndicatorType.Dots };
            options.LogoImageOptions.SvgImage = SvgImage.FromStream(Resource("Woord.svg"));
            SplashScreenManager.ShowFluentSplashScreen(options);
        }

        static Stream Resource(string name) => typeof(Program).Assembly.GetManifestResourceStream(name)!;

        public const string NewSheet = "/sheet", Recover = "/recover";

        /// <summary>Another window is another process: a crash or a busy window never touches the other documents.</summary>
        public static void OpenWindow(params string[] arguments) => Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments));
    }
}