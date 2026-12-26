using System.ComponentModel;
using System.Text.Json;
using DevExpress.Utils.Frames;
using DevExpress.XtraEditors;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Woord.Macros;

/// <summary>A code editor for C#: Monaco, the editor of VS Code, in a browser control. Everything it needs is in the folder Monaco.</summary>
public sealed class CodeEditor : XtraUserControl
{
    const string Home = "https://woord.macros/";

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    readonly WebView2 browser = new() { Dock = DockStyle.Fill };
    string code = "";
    MacroProblem[] problems = [];
    bool loaded, ready; // the page can take messages; it shows the code
    int marks;

    public event Action? CodeChanged, RunPressed, SavePressed, ReadyChanged;

    public CodeEditor()
    {
        Controls.Add(browser);
        LookAndFeel.StyleChanged += (_, _) => Send(new { dark = Dark });
    }

    /// <summary>False while the code is not on the screen: before the page is there, and after the browser is gone.</summary>
    [Browsable(false)]
    public bool Ready
    {
        get => ready;
        private set
        {
            if (ready == value) return;
            ready = value;
            ReadyChanged?.Invoke();
        }
    }

    /// <summary>The same as the key in the editor: RunPressed or SavePressed follows once all that was typed is in Code.</summary>
    public void PressRun() => Send(new { press = "run" });
    public void PressSave() => Send(new { press = "save" });

    /// <summary>
    /// Keys pressed before now do not count, also when they arrive later: the browser went on while Woord was frozen. Messages
    /// keep their order, so what comes in before the page has sent the mark back is from before now.
    /// </summary>
    public void IgnoreEarlierKeys()
    {
        if (!loaded) return;
        marks++;
        Send(new { mark = true });
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Code
    {
        get => code;
        set
        {
            (code, problems) = (value, []);
            Send(new { code });
        }
    }

    /// <summary>Underlines the lines, until the code changes.</summary>
    public void ShowProblems(IEnumerable<MacroProblem> found)
    {
        problems = [.. found];
        Send(new { problems });
    }

    bool Dark => FrameHelper.IsDarkSkin(LookAndFeel);

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (DesignMode) return;
        try
        {
            // The default is a folder beside the program, and that may be read-only.
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Woord", "WebView2");
            await browser.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, data));
            if (!IsDisposed) Open(browser.CoreWebView2);
        }
        catch (Exception problem)
        {
            if (IsDisposed) return;
            Tell(problem is WebView2RuntimeNotFoundException
                ? $"The code window needs the WebView2 Runtime of Microsoft Edge, and that is not on this computer. Macros can still be run from the ribbon, and changed in another editor: they are in {MacroFiles.Folder}"
                : $"The code window could not be opened. {problem.Message}");
        }
    }

    /// <summary>In the place of the code.</summary>
    void Tell(string text)
    {
        Ready = loaded = browser.Visible = false;
        Controls.Add(new LabelControl
        {
            Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, Padding = new Padding(12), Text = text,
            Appearance = { TextOptions = { WordWrap = DevExpress.Utils.WordWrap.Wrap, VAlignment = DevExpress.Utils.VertAlignment.Top }, Options = { UseTextOptions = true } }
        });
    }

    void Open(CoreWebView2 core)
    {
        var settings = core.Settings;
        settings.AreBrowserAcceleratorKeysEnabled = settings.AreDevToolsEnabled = settings.AreDefaultContextMenusEnabled = false; // F5 would load the page again
        settings.IsStatusBarEnabled = settings.IsZoomControlEnabled = false;
        core.SetVirtualHostNameToFolderMapping(new Uri(Home).Host, Path.Combine(AppContext.BaseDirectory, "Macros", "Monaco"), CoreWebView2HostResourceAccessKind.Deny);
        core.NavigationStarting += (_, e) =>
        {
            e.Cancel = !e.Uri.StartsWith(Home, StringComparison.OrdinalIgnoreCase);
            if (!e.Cancel) Ready = loaded = false;
        };
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.WebMessageReceived += (_, e) => Receive(JsonDocument.Parse(e.WebMessageAsJson).RootElement);
        core.ProcessFailed += (_, e) =>
        {
            if (IsDisposed) return;
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                Tell("The code window has stopped working. Close it and open the macro again; Woord asks whether to save what you changed.");
            else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
            {
                Ready = loaded = false;
                core.Reload(); // the code is still here, and goes back when the page is ready
            }
        };
        core.Navigate(Home + "index.html");
    }

    void Receive(JsonElement message)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        if (message.TryGetProperty("loaded", out _))
        {
            (loaded, marks) = (true, 0);
            Send(new { dark = Dark, code, problems, start = true });
        }
        else if (message.TryGetProperty("ready", out _)) Ready = true;
        else if (message.TryGetProperty("mark", out _)) marks--;
        else if (message.TryGetProperty("code", out var text))
        {
            if (code != text.GetString()) (code, problems) = (text.GetString()!, []);
            CodeChanged?.Invoke();
        }
        else if (message.TryGetProperty("key", out var key))
        {
            // Not from inside the event: the browser stands still until it returns, and this may ask the user something.
            if (!ready || marks > 0) return;
            var pressed = key.GetString() == "run" ? RunPressed : SavePressed;
            BeginInvoke(() => { if (!IsDisposed) pressed?.Invoke(); });
        }
    }

    /// <summary>Before the page is ready there is nothing to send to; it gets the code and the colours when it is.</summary>
    void Send(object message)
    {
        if (loaded && !IsDisposed) browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message, Json));
    }
}
