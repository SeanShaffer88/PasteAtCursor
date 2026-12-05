namespace PasteAtCursor.Tests;

/// <summary>A throwaway directory, deleted on dispose.</summary>
public sealed class TempDir : IDisposable
{
    public string Path { get; } =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pac-tests-" + Guid.NewGuid().ToString("N"));

    // Keep the code under test from writing to the real log in %LocalAppData%.
    static TempDir() => PasteAtCursor.Core.Log.FilePath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pac-tests.log");

    public TempDir() => Directory.CreateDirectory(Path);

    public string Sub(params string[] parts)
    {
        var p = System.IO.Path.Combine(new[] { Path }.Concat(parts).ToArray());
        Directory.CreateDirectory(p);
        return p;
    }

    public string File(string relative, string content = "x")
    {
        var p = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p)!);
        System.IO.File.WriteAllText(p, content);
        return p;
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); } catch { /* best effort */ }
    }
}
