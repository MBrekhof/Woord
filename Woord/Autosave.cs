using System.Diagnostics;
using DevExpress.XtraBars;
using DevExpress.XtraEditors;
using Timer = System.Windows.Forms.Timer;

namespace Woord;

/// <summary>What goes into a copy: the document or workbook as it is now.</summary>
sealed record Snapshot(byte[] Bytes, string Title, string Extension);

/// <summary>
/// Keeps one copy of what is not saved in this window, for after a crash. It looks every minute, on the UI thread: the controls of
/// DevExpress can only be read there.
/// </summary>
sealed class Autosave
{
    const int Minute = 60_000;

    readonly Timer timer = new() { Interval = Minute };
    readonly Form form;
    readonly BarItem status;
    readonly Func<bool> modified;
    readonly Func<Snapshot> take;
    readonly bool seesChanges;

    RecoveryCopy? copy;
    bool changed, paused, released, mayGo;
    string? problem;

    internal RecoveryCopy? Copy => copy;

    /// <param name="status">Where it says that a copy could not be made.</param>
    /// <param name="seesChanges">Every change comes to <see cref="Changed"/>. Without that, there is a new copy every time.</param>
    public Autosave(Form form, BarItem status, Func<bool> modified, Func<Snapshot> take, bool seesChanges)
    {
        (this.form, this.status, this.modified, this.take, this.seesChanges) = (form, status, modified, take, seesChanges);
        timer.Tick += (_, _) => { if (Control.MouseButtons == MouseButtons.None) Look(); }; // not in the middle of dragging
        // Windows can close a window that said no, when it shuts down. Then nobody has answered the question about saving.
        form.FormClosed += (_, _) => { if (mayGo) Drop(); Release(); };
        form.Disposed += (_, _) => { Release(); timer.Dispose(); };
    }

    public void Start() => timer.Start();

    /// <summary>
    /// Whether the user has answered the question about saving, so that the copy can go when the window closes. Told at every try to
    /// close, because Windows can ask, not shut down after all, and ask again later.
    /// </summary>
    public void MayGo(bool answered) => mayGo = answered;

    /// <summary>Something changed, or the document is no longer modified: saved, or another one.</summary>
    public void Changed()
    {
        changed = true;
        if (!paused && !form.Disposing && !form.IsDisposed && !modified()) Drop();
    }

    internal void Look()
    {
        if (paused || released) return;
        if (!modified()) { Drop(); return; }
        if (!changed && seesChanges) return;
        var watch = Stopwatch.StartNew();
        try
        {
            Keep(take());
            if (problem != null && status.Caption == problem) status.Caption = "";
            problem = null;
        }
        catch (Exception e) { status.Caption = problem = $"There is no copy of the last changes for after a crash. {e.Message}"; } // the one before it is still there
        timer.Interval = (int)Math.Clamp(50 * watch.ElapsedMilliseconds, Minute, int.MaxValue); // at most 2% of the time
    }

    /// <summary>Makes the copy now, or throws and keeps the one before it.</summary>
    public void Keep(Snapshot snapshot)
    {
        var next = RecoveryCopy.Create(snapshot.Bytes, snapshot.Title, snapshot.Extension);
        copy?.Delete();
        copy = next;
        changed = false;
    }

    /// <summary>The document in this window came from this copy, which stays until there is a newer one or the document is saved.</summary>
    public void Own(RecoveryCopy opened) => copy = opened;

    /// <summary>During a macro the copy stays as it is, also when the macro replaces the whole document.</summary>
    public void Pause() => paused = true;

    public void Resume()
    {
        if (released) return;
        paused = false;
        Changed();
    }

    /// <summary>Lets go of the copy and stops. The next window that starts offers it.</summary>
    public void Release()
    {
        released = true;
        timer.Stop();
        copy?.Dispose();
        copy = null;
    }

    void Drop()
    {
        copy?.Delete();
        copy = null;
    }

    /// <summary>Asks about the copies of windows that were killed.</summary>
    /// <param name="open">Opens one in this window; null when there is something in it already.</param>
    /// <param name="sheet">Whether this window is one for workbooks.</param>
    public static void Offer(IWin32Window owner, Action<RecoveryCopy>? open, bool sheet)
    {
        RecoveryCopy[] left;
        // Held during the questions, so that another window that starts now does not ask the same.
        try { left = [.. RecoveryCopy.Abandoned().Select(RecoveryCopy.Claim).OfType<RecoveryCopy>()]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        var (here, elsewhere) = Choose(left, copy => open != null && copy.IsSheet == sheet, (copy, number) => XtraMessageBox.Show(owner,
            $"Woord was stopped before this {(copy.IsSheet ? "workbook" : "document")} was saved{(left.Length > 1 ? $" ({number} of {left.Length})" : "")}:\n\n{copy.Title}\nCopy from {copy.Time:g}\n\nOpen the copy? No throws it away.",
            "Woord", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question));
        foreach (var copy in elsewhere)
        {
            copy.Dispose(); // the other window has to hold it
            Program.OpenWindow(Program.Recover, copy.FileName);
        }
        if (here != null) open!(here);
    }

    /// <summary>Cancel leaves that copy and the rest for the next start. Nothing is opened before the last answer.</summary>
    internal static (RecoveryCopy? Here, List<RecoveryCopy> Elsewhere) Choose(RecoveryCopy[] left, Func<RecoveryCopy, bool> fits, Func<RecoveryCopy, int, DialogResult> ask)
    {
        RecoveryCopy? here = null;
        List<RecoveryCopy> elsewhere = [];
        for (var i = 0; i < left.Length; i++)
            switch (ask(left[i], i + 1))
            {
                case DialogResult.Yes when here == null && fits(left[i]): here = left[i]; break;
                case DialogResult.Yes: elsewhere.Add(left[i]); break;
                case DialogResult.No: left[i].Delete(); break;
                default:
                    foreach (var copy in left[i..]) copy.Dispose();
                    return (here, elsewhere);
            }
        return (here, elsewhere);
    }
}
