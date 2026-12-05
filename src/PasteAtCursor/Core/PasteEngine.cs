using System.Diagnostics;
using System.Text.RegularExpressions;

namespace PasteAtCursor.Core;

public enum ItemStatus { Done, Skipped, Partial, Failed, Canceled }

/// <summary>What happened to one copied or cut item.</summary>
public sealed class ItemResult
{
    public required string Source { get; init; }
    public string? Destination { get; set; }
    public ItemStatus Status { get; set; }
    public string? Message { get; set; }

    /// <summary>Files inside a folder that couldn't be read (in use or access denied), relative to the folder.</summary>
    public List<string> LeftOut { get; } = new();
}

public sealed class PasteResult
{
    public required string TargetDir { get; init; }
    public bool Move { get; init; }
    public List<ItemResult> Items { get; } = new();
    public bool Canceled { get; set; }

    /// <summary>Set when nothing was done because the target drive is too full.</summary>
    public string? NotEnoughSpace { get; set; }

    public int Count(ItemStatus s) => Items.Count(i => i.Status == s);
    public bool Ok => NotEnoughSpace is null && !Canceled && Items.All(i => i.Status is ItemStatus.Done or ItemStatus.Skipped);
}

public sealed record PasteProgress(long BytesDone, long BytesTotal, int ItemsDone, int ItemsTotal, string Current);

public sealed class PasteOptions
{
    /// <summary>Free bytes on the drive holding a path, or null when unknown. Replaceable for tests.</summary>
    public Func<string, long?> FreeSpace { get; init; } = DefaultFreeSpace;

    /// <summary>Minimum time between progress reports.</summary>
    public TimeSpan ProgressInterval { get; init; } = TimeSpan.FromMilliseconds(100);

    static long? DefaultFreeSpace(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            return string.IsNullOrEmpty(root) ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch
        {
            return null; // network shares and the like: don't block on an unknown answer
        }
    }
}

/// <summary>
/// Copies or moves files and folders into a target folder.
/// <list type="bullet">
/// <item>Never overwrites: a name collision becomes "name (1).ext", "name (2).ext", ...</item>
/// <item>No half-finished results: work goes to a temporary "*.pac-xxxxxxxx.partial" name and is renamed only
///       when it is complete; failures and cancels remove it.</item>
/// <item>Checks free space first and refuses rather than filling the drive.</item>
/// <item>A cut deletes the source only after every file arrived. Files another program has locked are left
///       out and named (the source is then kept).</item>
/// </list>
/// </summary>
public static class PasteEngine
{
    /// <summary>Space always left free on the target drive.</summary>
    public const long MinFreeBytes = 64L * 1024 * 1024;

    const int BufferSize = 1024 * 1024;
    const string PartialMarker = ".pac-";

    // name.pac-0123abcd.partial or name.pac-0123abcd.partial.ext
    static readonly Regex PartialName = new(@"\.pac-[0-9a-f]{8}\.partial(\.[^.\\/]*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // RecallOnOpen / RecallOnDataAccess aren't in the FileAttributes enum.
    const FileAttributes RecallOnOpen = (FileAttributes)0x40000;
    const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    /// <summary>Online-only cloud files (OneDrive and similar): reading them makes Windows download them first.</summary>
    public static bool IsCloudOnly(FileAttributes a) =>
        (a & (FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess)) != 0;

    /// <summary>
    /// Counts online-only items among the sources and the direct contents of source folders (at most
    /// <paramref name="limit"/> entries are looked at). Reading attributes never triggers a download.
    /// </summary>
    public static int CountCloudOnly(IEnumerable<string> sources, int limit = 500)
    {
        int count = 0, seen = 0;
        foreach (var s in sources)
        {
            try
            {
                if (++seen > limit) break;
                var attrs = File.GetAttributes(s);
                if (IsCloudOnly(attrs))
                {
                    count++;
                }
                if ((attrs & FileAttributes.Directory) != 0)
                {
                    foreach (var child in new DirectoryInfo(s).EnumerateFileSystemInfos())
                    {
                        if (++seen > limit) break;
                        if (IsCloudOnly(child.Attributes)) count++;
                    }
                }
            }
            catch
            {
                // Unreadable entries are reported by the paste itself.
            }
        }
        return count;
    }

    /// <summary>Pastes every source into <paramref name="targetDir"/>. Each item succeeds or fails on its own.</summary>
    public static PasteResult Run(
        IReadOnlyList<string> sources,
        string targetDir,
        bool move,
        IProgress<PasteProgress>? progress = null,
        CancellationToken ct = default,
        PasteOptions? options = null)
    {
        options ??= new PasteOptions();
        var result = new PasteResult { TargetDir = targetDir, Move = move };

        try
        {
            Directory.CreateDirectory(targetDir);
        }
        catch (Exception ex)
        {
            foreach (var s in sources)
            {
                result.Items.Add(new ItemResult { Source = s, Status = ItemStatus.Failed, Message = $"Can't use the folder: {ex.Message}" });
            }
            return result;
        }

        // Plan: what each item needs, and how many bytes will be written.
        var plans = new List<(ItemResult Item, bool IsDir, bool Rename, long Bytes)>();
        foreach (var source in sources)
        {
            var item = new ItemResult { Source = source };
            result.Items.Add(item);
            bool isDir = Directory.Exists(source);
            if (!isDir && !File.Exists(source))
            {
                Fail(item, "The item no longer exists.");
                continue;
            }
            if (Paths.IsParentDir(source, targetDir))
            {
                item.Status = ItemStatus.Skipped;
                item.Message = "Already in this folder.";
                continue;
            }
            if (isDir && Paths.IsSameOrInside(targetDir, source))
            {
                Fail(item, "Can't paste a folder into itself.");
                continue;
            }
            bool rename = move && Paths.SameVolume(source, targetDir);
            long bytes = rename ? 0 : SafeSize(source, isDir);
            plans.Add((item, isDir, rename, bytes));
        }

        long total = plans.Sum(p => p.Bytes);
        if (total > 0 && options.FreeSpace(targetDir) is long free && free - MinFreeBytes < total)
        {
            result.NotEnoughSpace =
                $"Not enough space: {Paths.FormatBytes(total)} needed, {Paths.FormatBytes(Math.Max(0, free))} free (keeping {Paths.FormatBytes(MinFreeBytes)} free).";
            foreach (var p in plans)
            {
                Fail(p.Item, result.NotEnoughSpace);
            }
            return result;
        }

        var meter = new Meter(progress, total, plans.Count, (long)options.ProgressInterval.TotalMilliseconds);
        foreach (var p in plans)
        {
            if (ct.IsCancellationRequested)
            {
                p.Item.Status = ItemStatus.Canceled;
                p.Item.Message = "Canceled.";
                result.Canceled = true;
                continue;
            }
            meter.Current = Path.GetFileName(p.Item.Source);
            try
            {
                if (p.IsDir)
                {
                    PasteDirectory(p.Item, targetDir, move, p.Rename, meter, ct);
                }
                else
                {
                    PasteFile(p.Item, targetDir, move, p.Rename, meter, ct);
                }
            }
            catch (OperationCanceledException)
            {
                p.Item.Status = ItemStatus.Canceled;
                p.Item.Message = "Canceled.";
                p.Item.Destination = null;
                result.Canceled = true;
            }
            catch (Exception ex)
            {
                Fail(p.Item, ex.Message);
                p.Item.Destination = null;
            }
            meter.ItemDone();
        }
        return result;
    }

    static void Fail(ItemResult item, string message)
    {
        item.Status = ItemStatus.Failed;
        item.Message = message;
    }

    static void PasteFile(ItemResult item, string targetDir, bool move, bool rename, Meter meter, CancellationToken ct)
    {
        var dest = GetUniqueDestinationPath(targetDir, Path.GetFileName(item.Source));
        if (rename)
        {
            File.Move(item.Source, dest); // same volume: instant and atomic
            item.Destination = dest;
            item.Status = ItemStatus.Done;
            return;
        }

        var temp = PartialFilePath(dest);
        try
        {
            CopyFileContents(item.Source, temp, meter, ct);
            File.Move(temp, dest);
            CopyAttributes(item.Source, dest);
        }
        catch
        {
            TryDeleteFile(temp);
            throw;
        }
        item.Destination = dest;
        item.Status = ItemStatus.Done;

        if (move)
        {
            try
            {
                File.Delete(item.Source);
            }
            catch (Exception ex)
            {
                item.Status = ItemStatus.Partial;
                item.Message = $"Copied, but the original couldn't be removed: {ex.Message}";
            }
        }
    }

    static void PasteDirectory(ItemResult item, string targetDir, bool move, bool rename, Meter meter, CancellationToken ct)
    {
        var dest = GetUniqueDestinationPath(targetDir, Path.GetFileName(item.Source.TrimEnd('\\', '/')));
        if (rename)
        {
            try
            {
                Directory.Move(item.Source, dest); // same volume: instant and atomic
                item.Destination = dest;
                item.Status = ItemStatus.Done;
                return;
            }
            catch (IOException ex)
            {
                // A file inside is in use (or it's a mount point): fall back to copy-then-delete.
                Log.Info($"Rename of {item.Source} failed ({ex.Message}); copying instead.");
            }
        }

        var partial = PartialDirPath(dest);
        try
        {
            CopyTree(item.Source, partial, "", item.LeftOut, meter, ct);
            Directory.Move(partial, dest);
        }
        catch
        {
            TryDeleteDirectory(partial);
            throw;
        }
        item.Destination = dest;
        item.Status = ItemStatus.Done;

        if (item.LeftOut.Count > 0)
        {
            item.Status = ItemStatus.Partial;
            item.Message = $"{item.LeftOut.Count} left out (in use or access denied): {string.Join(", ", item.LeftOut.Take(3))}"
                + (item.LeftOut.Count > 3 ? ", ..." : "")
                + (move ? ". The original folder was kept." : ".");
            return;
        }

        if (move)
        {
            try
            {
                Directory.Delete(item.Source, recursive: true);
            }
            catch (Exception ex)
            {
                item.Status = ItemStatus.Partial;
                item.Message = $"Copied, but the original folder couldn't be fully removed: {ex.Message}";
            }
        }
    }

    /// <summary>Copies a folder tree. Files that can't be read are added to <paramref name="leftOut"/>; write errors throw.</summary>
    static void CopyTree(string sourceDir, string destDir, string relative, List<string> leftOut, Meter meter, CancellationToken ct)
    {
        Directory.CreateDirectory(destDir);

        foreach (var file in Directory.GetFiles(sourceDir))
        {
            ct.ThrowIfCancellationRequested();
            var name = Path.GetFileName(file);
            var destFile = GetUniqueDestinationPath(destDir, name);
            FileStream input;
            try
            {
                input = OpenSource(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                leftOut.Add(Path.Combine(relative, name));
                meter.Skip(SafeLength(file));
                continue;
            }
            using (input)
            {
                CopyStream(input, destFile, meter, ct);
            }
            CopyAttributes(file, destFile);
        }

        foreach (var sub in Directory.GetDirectories(sourceDir))
        {
            var name = Path.GetFileName(sub);
            if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0)
            {
                // Junctions and folder links can point anywhere (even back up the tree): don't follow them.
                leftOut.Add(Path.Combine(relative, name) + " (link)");
                continue;
            }
            CopyTree(sub, Path.Combine(destDir, name), Path.Combine(relative, name), leftOut, meter, ct);
        }
    }

    static FileStream OpenSource(string path) =>
        // ReadWrite|Delete sharing: files that are open but shared (a log being written) can still be copied.
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize, FileOptions.SequentialScan);

    static void CopyFileContents(string source, string dest, Meter meter, CancellationToken ct)
    {
        using var input = OpenSource(source);
        CopyStream(input, dest, meter, ct);
    }

    static void CopyStream(FileStream input, string dest, Meter meter, CancellationToken ct)
    {
        using var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize);
        try
        {
            output.SetLength(input.Length); // reserve space up front, so a full drive fails fast
        }
        catch (NotSupportedException)
        {
            // Some streams can't be preallocated; carry on.
        }
        var buffer = new byte[BufferSize];
        long written = 0;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            output.Write(buffer, 0, read);
            written += read;
            meter.Add(read);
        }
        if (output.Length != written)
        {
            output.SetLength(written); // the source shrank while we read it
        }
    }

    static void CopyAttributes(string source, string dest)
    {
        try
        {
            var info = new FileInfo(source);
            File.SetCreationTimeUtc(dest, info.CreationTimeUtc);
            File.SetLastWriteTimeUtc(dest, info.LastWriteTimeUtc);
            const FileAttributes keep = FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive;
            var attrs = info.Attributes & keep;
            if (attrs != 0)
            {
                File.SetAttributes(dest, attrs);
            }
        }
        catch
        {
            // Timestamps are nice to have.
        }
    }

    static long SafeLength(string file)
    {
        try { return new FileInfo(file).Length; } catch { return 0; }
    }

    static long SafeSize(string path, bool isDir)
    {
        try
        {
            if (!isDir)
            {
                return new FileInfo(path).Length;
            }
            var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            return new DirectoryInfo(path).EnumerateFiles("*", opts).Sum(f => f.Length);
        }
        catch
        {
            return 0;
        }
    }

    static string NewTag() => Guid.NewGuid().ToString("N")[..8];

    static string PartialFilePath(string dest) =>
        Path.Combine(Path.GetDirectoryName(dest)!,
            $"{Path.GetFileNameWithoutExtension(dest)}{PartialMarker}{NewTag()}.partial{Path.GetExtension(dest)}");

    static string PartialDirPath(string dest) => $"{dest}{PartialMarker}{NewTag()}.partial";

    public static bool IsPartialName(string name) => PartialName.IsMatch(name);

    /// <summary>
    /// Removes leftovers of a crash or forced exit: "*.pac-xxxxxxxx.partial*" entries directly inside the given
    /// folders that are older than <paramref name="olderThan"/>. Returns how many were removed.
    /// </summary>
    public static int SweepPartials(IEnumerable<string> folders, TimeSpan olderThan, DateTime? nowUtc = null)
    {
        var cutoff = (nowUtc ?? DateTime.UtcNow) - olderThan;
        int removed = 0;
        foreach (var folder in folders)
        {
            try
            {
                if (!Directory.Exists(folder)) continue;
                foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos($"*{PartialMarker}*"))
                {
                    if (!IsPartialName(entry.Name) || entry.LastWriteTimeUtc > cutoff) continue;
                    try
                    {
                        if (entry is DirectoryInfo d) d.Delete(recursive: true);
                        else entry.Delete();
                        removed++;
                        Log.Info($"Removed leftover {entry.FullName}");
                    }
                    catch (Exception ex)
                    {
                        Log.Error($"Couldn't remove leftover {entry.FullName}", ex);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error($"Couldn't check {folder} for leftovers", ex);
            }
        }
        return removed;
    }

    static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { Log.Error($"Couldn't remove partial file {path}", ex); }
    }

    static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (Exception ex) { Log.Error($"Couldn't remove partial folder {path}", ex); }
    }

    public static string GetUniqueDestinationPath(string targetDir, string fileName)
    {
        var candidate = Path.Combine(targetDir, fileName);
        if (!File.Exists(candidate) && !Directory.Exists(candidate))
        {
            return candidate;
        }

        var name = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var i = 1; ; i++)
        {
            candidate = Path.Combine(targetDir, $"{name} ({i}){extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
        }
    }

    /// <summary>Reports progress, at most once per interval (plus at the start and after each item).</summary>
    sealed class Meter
    {
        readonly IProgress<PasteProgress>? _progress;
        readonly long _total;
        readonly int _items;
        readonly long _intervalMs;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        long _done;
        int _itemsDone;
        long _lastReport;

        public string Current { get; set; } = "";

        public Meter(IProgress<PasteProgress>? progress, long total, int items, long intervalMs)
        {
            _intervalMs = intervalMs;
            _progress = progress;
            _total = total;
            _items = items;
            Report(force: true);
        }

        public void Add(long bytes)
        {
            _done += bytes;
            Report(force: false);
        }

        public void Skip(long bytes) => Add(bytes);

        public void ItemDone()
        {
            _itemsDone++;
            Report(force: true);
        }

        void Report(bool force)
        {
            if (_progress is null) return;
            var now = _clock.ElapsedMilliseconds;
            if (!force && now - _lastReport < _intervalMs) return;
            _lastReport = now;
            _progress.Report(new PasteProgress(Math.Min(_done, _total), _total, _itemsDone, _items, Current));
        }
    }
}
