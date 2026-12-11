namespace PasteAtCursor.Core;

/// <summary>A short result message for the tray balloon (Windows shows at most ~255 characters).</summary>
public sealed record Report(string Title, string Text, bool IsError)
{
    const int MaxText = 250;

    public static Report Summarize(PasteResult r, string destinationLabel)
    {
        var verb = r.Move ? "Moved" : "Copied";
        int done = r.Count(ItemStatus.Done), skipped = r.Count(ItemStatus.Skipped);
        int partial = r.Count(ItemStatus.Partial), failed = r.Count(ItemStatus.Failed);

        if (r.NotEnoughSpace is not null)
        {
            return new Report("Nothing was pasted", Clip($"{destinationLabel}: {r.NotEnoughSpace}"), true);
        }
        if (r.Canceled)
        {
            return new Report("Paste canceled", Clip($"{done + partial} of {r.Items.Count} items reached {destinationLabel}. Nothing half-copied was left behind."), false);
        }
        if (failed == 0 && partial == 0)
        {
            var text = done == 0 && skipped > 0
                ? $"Nothing to do: the items are already in {destinationLabel}."
                : $"{verb} {Items(done)} to {destinationLabel}." + (skipped > 0 ? $" {skipped} already there." : "");
            return new Report("PasteAtCursor", Clip(text), false);
        }

        var problems = r.Items.Where(i => i.Status is ItemStatus.Failed or ItemStatus.Partial)
            .Select(i => $"{Path.GetFileName(i.Source.TrimEnd('\\', '/'))}: {i.Message}");
        var head = $"{verb} {Items(done + partial)}, {failed} failed" + (partial > 0 ? $", {partial} incomplete" : "") + ". ";
        return new Report("Some items weren't pasted", Clip(head + string.Join(" ", problems), suffix: " Click for the log."), true);
    }

    /// <summary>A short result message for an undo, in the same style as a paste summary.</summary>
    public static Report SummarizeUndo(UndoResult r, string destinationLabel)
    {
        int done = r.Count(ItemStatus.Done);
        int partial = r.Count(ItemStatus.Partial), failed = r.Count(ItemStatus.Failed);

        if (r.Canceled)
        {
            return new Report("Undo stopped", Clip($"{done + partial} of {r.Items.Count} items were undone."), false);
        }
        if (failed == 0 && partial == 0)
        {
            var text = done == 0
                ? "Nothing to undo: the pasted items are already gone."
                : r.Move
                    ? $"Moved {Items(done)} back from {destinationLabel}."
                    : $"Deleted {Items(done)} from {destinationLabel}.";
            return new Report("Paste undone", Clip(text), false);
        }

        var problems = r.Items.Where(i => i.Status is ItemStatus.Failed or ItemStatus.Partial)
            .Select(i => $"{Path.GetFileName(i.PastedPath.TrimEnd('\\', '/'))}: {i.Message}");
        var head = $"Undid {Items(done + partial)}, {failed} failed" + (partial > 0 ? $", {partial} incomplete" : "") + ". ";
        return new Report("Some items weren't undone", Clip(head + string.Join(" ", problems), suffix: " Click for the log."), true);
    }

    static string Items(int n) => n == 1 ? "1 item" : $"{n} items";

    static string Clip(string text, string suffix = "")
    {
        var max = MaxText - suffix.Length;
        return (text.Length <= max ? text : text[..(max - 1)] + "…") + suffix;
    }
}
