using DevExpress.AIIntegration;
using DevExpress.AIIntegration.WinForms;
using DevExpress.Utils.Behaviors;
using DevExpress.XtraBars;
using DevExpress.XtraBars.Ribbon;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Repository;
using Woord.Ai;
using Woord.Macros;
using Woord.MailMerge;

namespace Woord
{
    /// <summary>The AI page of the ribbon, the chat panel, and the DevExpress AI commands in the context menu of the text.</summary>
    public partial class Form1
    {
        readonly RepositoryItemComboBox modelNames = new() { TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor };
        BarEditItem modelChoice = null!;
        BarButtonItem chatButton = null!;
        BarButtonItem trackButton = null!; // counts for this window; the settings hold what the next one starts with
        AiClient ai = null!;
        McpConnections mcp = null!;
        ChatPanel? chat;
        SplitterControl? chatSplitter;

        void InitializeAi()
        {
            ai = new AiClient(() => settings.AiProfile);
            AIExtensionsContainerDesktop.Default.RegisterChatClient(ai);
            AttachTextCommands();
            mcp = new McpConnections(() => settings.McpServers, (call, cancellation) => this.InvokeAsync(() => ApprovalForm.Ask(this, call), cancellation));
            FormClosed += (_, _) => Task.Run(async () => await mcp.DisposeAsync()).Wait(TimeSpan.FromSeconds(5)); // longer than McpConnection waits for a process

            chatButton = Button("Chat", "icon%20builder/actions_comment;Svg", "Ask questions about the document, or have it changed", ToggleChat);
            chatButton.ButtonStyle = BarButtonStyle.Check;
            chatButton.LargeWidth = 70;
            trackButton = Button("Track Edits", "richedit/trackingchanges_trackchanges;Svg", "Let the chat make its changes as tracked changes. You accept or reject them on the Review page.",
                () => SaveSettings(s => s.TrackAiEdits = trackButton.Down));
            trackButton.ButtonStyle = BarButtonStyle.Check;
            trackButton.Down = settings.TrackAiEdits;
            var setup = Button("Models", "setup/properties;Svg", "Choose the providers and models, and fill in the API keys", ShowAiSettings);
            modelChoice = new BarEditItem(ribbonControl.Manager, modelNames) { Caption = "Model", EditWidth = 220, Hint = "The model that answers" };
            modelChoice.EditValueChanged += (_, _) =>
            {
                if (modelChoice.EditValue is not string name || name == settings.ActiveAiProfile) return;
                SaveSettings(s => s.ActiveAiProfile = name);
            };
            var pictures = Button("Image Model", "icon%20builder/actions_image;Svg", "Choose the model that makes pictures for the chat, and fill in its API key", ShowImageSettings);
            var servers = Button("MCP Servers", "dashboards/servermode;Svg", "Give the chat tools of MCP servers, to look things up outside the document", ShowMcpSettings);
            var hint = new BarStaticItem { Caption = "Select text and right-click it to proofread,\r\ntranslate, summarize or rewrite it." };

            var page = new RibbonPage("AI");
            foreach (var (text, items) in new (string, BarItem[])[] { ("Assistant", [chatButton, trackButton]), ("Model", [modelChoice, setup, pictures]), ("Tools", [servers]), ("In the Text", [hint]) })
            {
                var group = new RibbonPageGroup(text) { CaptionButtonVisible = DevExpress.Utils.DefaultBoolean.False };
                group.ItemLinks.AddRange(items);
                page.Groups.Add(group);
            }
            ribbonControl.Pages.Insert(ribbonControl.Pages.IndexOf(mailingsRibbonPage1) + 1, page);
            ShowModels();
        }

        internal static LanguageInfo[] Languages => [.. new[] { "en-US", "nl-NL", "de-DE", "fr-FR", "es-ES" }.Select(c => new LanguageInfo(c))];

        void AttachTextCommands()
        {
            components ??= new System.ComponentModel.Container();
            var behaviors = new BehaviorManager(components);
            behaviors.Attach<ProofreadBehavior>(richEditControl, _ => { });
            behaviors.Attach<TranslateBehavior>(richEditControl, b => b.Properties.Languages = Languages);
            behaviors.Attach<SummarizeBehavior>(richEditControl, _ => { });
            behaviors.Attach<ExplainBehavior>(richEditControl, _ => { });
            behaviors.Attach<ExpandBehavior>(richEditControl, _ => { });
            behaviors.Attach<ShortenBehavior>(richEditControl, _ => { });
            behaviors.Attach<ChangeStyleBehavior>(richEditControl, _ => { });
            behaviors.Attach<ChangeToneBehavior>(richEditControl, _ => { });
            behaviors.Attach<CustomRequestBehavior>(richEditControl, _ => { });
        }

        void ShowModels()
        {
            modelNames.Items.Clear();
            modelNames.Items.AddRange(settings.AiProfiles.Select(p => p.Name).ToArray());
            modelChoice.EditValue = settings.AiProfile?.Name;
            modelChoice.Enabled = settings.AiProfiles.Count > 0;
        }

        /// <summary>A list is saved whole, so it has to start from what is on disk now: another window may have added to it.</summary>
        bool ReloadSettings(bool tell = true)
        {
            var now = AppSettings.Load();
            if (!now.Unread)
            {
                settings = now;
                ShowModels();
                ShowSources();
                return true;
            }
            if (tell) XtraMessageBox.Show(this, now.Problem, "Woord", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        void ShowAiSettings()
        {
            if (!ReloadSettings()) return;
            using var form = new AiSettingsForm(settings.AiProfiles, settings.AiProfile?.Name ?? "");
            if (form.ShowDialog(this) != DialogResult.OK) return;
            SaveSettings(s => (s.AiProfiles, s.ActiveAiProfile) = (form.Profiles, form.Active));
            ShowModels();
        }

        void ShowImageSettings()
        {
            if (!ReloadSettings()) return;
            using var form = new ImageSettingsForm(settings.ImageProfile, settings.AiProfiles);
            if (form.ShowDialog(this) == DialogResult.OK) SaveSettings(s => s.ImageProfile = form.Profile);
        }

        MadeImage? MakeImage(string description, ImageShape shape, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested(); // Stop may have come while this was waiting its turn
            if (settings.ImageProfile is not { } profile || ImageMaker.Problem(profile) != null)
                throw new ImageException("No image model has been set up yet. The user can do that on the AI page, under Image Model.");
            return ImageForm.Ask(this, description, shape, profile, cancellation);
        }

        readonly HashSet<(string? Model, string? Server, SourceKind Kind, string Connection)> namesAllowed = []; // the connection too: another window can change what a name stands for

        Databases DatabasesForChat() => new(
            () =>
            {
                ReloadSettings(tell: false);
                return [.. settings.DataSources.Where(s => s.IsDatabase)];
            },
            source =>
            {
                var key = (settings.AiProfile?.Name, settings.AiProfile?.BaseUrl, source.Kind, source.ConnectionString);
                if (namesAllowed.Contains(key)) return true;
                // No is the default button: this can appear while the user is typing.
                var allowed = XtraMessageBox.Show(this, $"The chat wants to know which tables and columns {source.Name} has, to write a query.\n\nTheir names go to {settings.AiProfile?.Name}. No records go there.\n\nAllow this until Woord closes?",
                    "Woord", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                if (allowed) namesAllowed.Add(key);
                return allowed;
            },
            (source, query, kind, cancellation) => QueryForm.Ask(this, source, query, kind, cancellation));

        void ShowMcpSettings()
        {
            if (!ReloadSettings()) return;
            using var form = new McpSettingsForm(settings.McpServers, mcp);
            if (form.ShowDialog(this) != DialogResult.OK) return;
            SaveSettings(s => s.McpServers = form.Servers);
            mcp.Retry();
        }

        void ToggleChat()
        {
            if (chatButton.Down && settings.AiProfile == null) ShowAiSettings();
            if (chatButton.Down && settings.AiProfile == null)
            {
                chatButton.Down = false;
                return;
            }
            if (chat == null)
            {
                chat = new ChatPanel(ai, new DocumentTools(richEditControl, () => records, MakeImage, () => trackButton.Down, DatabasesForChat()), mcp, MacroTool.Create(ProposeMacro)) { Dock = DockStyle.Right, Width = LogicalToDeviceUnits(380) };
                chatSplitter = new SplitterControl { Dock = DockStyle.Right };
                Controls.Add(chatSplitter);
                Controls.Add(chat);
                // The last control takes its edge first, and that has to stay the ribbon.
                Controls.SetChildIndex(chatSplitter, 1);
                Controls.SetChildIndex(chat, 2);
            }
            chat.Visible = chatSplitter!.Visible = chatButton.Down;
            if (chatButton.Down) chat.FocusInput(); else richEditControl.Focus();
        }
    }
}
