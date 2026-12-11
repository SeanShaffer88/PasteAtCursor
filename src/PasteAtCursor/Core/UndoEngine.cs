namespace PasteAtCursor.Core;

/// <summary>What happened to one item of an undone paste.</summary>
public sealed class UndoItemResult
{
    /// <summary>Where the paste put the item.</summary>
    public required string PastedPath { get; init; }

    /// <summary>Where the item came from.</summary>
    public required string OriginalPath { get; init; }

    public ItemStatus Status { get; set; }
    public string? Message { get; set; }
}

public sealed class UndoResult
{
    public required string TargetDir { get; init; }

    /// <summary>True when the undone paste was a move: items went back. False: the copies were deleted.</summary>
    public required bool Move { get; init; }

    public List<UndoItemResult> Items { get; } = new();
    public bool Canceled { get; set; }

    public int Count(ItemStatus s) => Items.Count(i => i.Status == s);
    public bool Ok => !Canceled && Items.All(i => i.Status is ItemStatus.Done or ItemStatus.Skipped);
}

/// <summary>
/// Undoes a paste. A copied item is deleted where it landed. A moved item goes back to where it came
/// from, through the paste engine, so the same care applies: nothing is overwritten, work is staged
/// under a temporary name, and free space is checked first. An item that is already gone is skipped;
/// a moved item whose old place is taken stays where it is and is named.
/// </summary>
public static class UndoEngine
{
    public static UndoResult Run(PasteResult paste, CancellationToken ct = default)
    {
        var result = new UndoResult { TargetDir = paste.TargetDir, Move = paste.Move };
        foreach (var item in paste.Items)
        {
            if (item.Destination is null || item.Status != ItemStatus.Done)
            {
                continue; // only items that actually landed can be undone
            }
            var undo = new UndoItemResult { PastedPath = item.Destination, OriginalPath = item.Source };
            result.Items.Add(undo);
            if (ct.IsCancellationRequested)
            {
                undo.Status = ItemStatus.Canceled;
                undo.Message = "Canceled.";
                result.Canceled = true;
                continue;
            }
            try
            {
                if (paste.Move)
                {
                    MoveBack(undo, ct);
                }
                else
                {
                    DeleteCopy(undo);
                }
            }
            catch (OperationCanceledException)
            {
                undo.Status = ItemStatus.Canceled;
                undo.Message = "Canceled.";
                result.Canceled = true;
            }
            catch (Exception ex)
            {
                undo.Status = ItemStatus.Failed;
                undo.Message = ex.Message;
            }
        }
        return result;
    }

    static void DeleteCopy(UndoItemResult undo)
    {
        if (Directory.Exists(undo.PastedPath))
        {
            Directory.Delete(undo.PastedPath, recursive: true);
        }
        else if (File.Exists(undo.PastedPath))
        {
            File.Delete(undo.PastedPath);
        }
        else
        {
            undo.Status = ItemStatus.Skipped;
            undo.Message = "Already gone.";
            return;
        }
        undo.Status = ItemStatus.Done;
    }

    static void MoveBack(UndoItemResult undo, CancellationToken ct)
    {
        if (!Directory.Exists(undo.PastedPath) && !File.Exists(undo.PastedPath))
        {
            undo.Status = ItemStatus.Skipped;
            undo.Message = "Already gone.";
            return;
        }
        if (File.Exists(undo.OriginalPath) || Directory.Exists(undo.OriginalPath))
        {
            undo.Status = ItemStatus.Failed;
            undo.Message = "Something is in its old place now; it was left where it is.";
            return;
        }
        var parent = Path.GetDirectoryName(undo.OriginalPath);
        if (parent is null)
        {
            undo.Status = ItemStatus.Failed;
            undo.Message = "Its old folder is gone.";
            return;
        }
        Directory.CreateDirectory(parent);
        var back = PasteEngine.Run(new[] { undo.PastedPath }, parent, move: true, ct: ct);
        if (back.NotEnoughSpace is not null)
        {
            undo.Status = ItemStatus.Failed;
            undo.Message = back.NotEnoughSpace;
            return;
        }
        var item = back.Items.Count == 1 ? back.Items[0] : null;
        switch (item?.Status)
        {
            case ItemStatus.Done when Paths.SamePath(item.Destination!, undo.OriginalPath):
                undo.Status = ItemStatus.Done;
                break;
            case ItemStatus.Done:
                // The old name was free a moment ago; something took it in between.
                undo.Status = ItemStatus.Partial;
                undo.Message = $"It went back as {Path.GetFileName(item.Destination)}.";
                break;
            case ItemStatus s:
                undo.Status = s;
                undo.Message = item!.Message;
                break;
            default:
                undo.Status = ItemStatus.Failed;
                undo.Message = "It couldn't be moved back.";
                break;
        }
    }
}
