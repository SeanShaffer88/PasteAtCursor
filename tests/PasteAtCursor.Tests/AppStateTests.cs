using PasteAtCursor.Core;
using Xunit;

namespace PasteAtCursor.Tests;

public class AppStateTests
{
    [Fact]
    public void Recent_IsMostRecentFirst_Deduped_Capped()
    {
        var s = new AppState();
        for (int i = 0; i < 8; i++) s.MarkUsed($"D{i}");
        s.MarkUsed("d5");

        Assert.Equal(AppState.MaxRecent, s.Recent.Count);
        Assert.Equal("d5", s.Recent[0]);
        Assert.Equal(1, s.Recent.Count(r => r.Equals("D5", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void PinAndHide_AreExclusive()
    {
        var s = new AppState();
        s.SetPinned("A", true);
        s.SetHidden("A", true);
        Assert.False(s.IsPinned("a"));
        Assert.True(s.IsHidden("a"));

        s.SetPinned("A", true);
        Assert.True(s.IsPinned("A"));
        Assert.False(s.IsHidden("A"));
    }

    [Fact]
    public void SaveAndLoad_RoundTrip()
    {
        using var t = new TempDir();
        var path = Path.Combine(t.Path, "data", "state.json");
        var s = AppState.Load(path);
        s.MarkUsed("X");
        s.SetPinned("P", true);
        s.SetHidden("H", true);
        s.Save();

        var again = AppState.Load(path);
        Assert.Equal(new[] { "X" }, again.Recent);
        Assert.True(again.IsPinned("P"));
        Assert.True(again.IsHidden("H"));
    }

    [Fact]
    public void Load_CorruptFile_StartsEmpty()
    {
        using var t = new TempDir();
        var path = t.File("state.json", "{ nope");
        var s = AppState.Load(path);
        Assert.Empty(s.Recent);
    }
}
