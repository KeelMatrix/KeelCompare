using KeelCompare.Application;
using Xunit;

namespace KeelCompare.Tests;

public class ViewPreferencesTests
{
    [Fact]
    public void RoundTripsAndRecoversFromMalformedSettings()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"KeelComparePrefs-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "preferences.json");
            var store = new ViewPreferencesStore(path);
            Assert.Equal(new ViewPreferences(), store.Load());
            var preferences = new ViewPreferences
            {
                DarkMode = true, WordWrap = true, ShowWhitespace = true, ZoomPercent = 150,
                LinkScrolling = false, ChangesOnly = true, DetailLevel = InlineDetailLevel.Characters
            };
            Assert.True(store.TrySave(preferences));
            Assert.Equal(preferences, new ViewPreferencesStore(path).Load());
            File.WriteAllText(path, """{"ZoomPercent": 999, "DetailLevel": 42}""");
            Assert.Equal(ViewPreferences.MaximumZoom, store.Load().ZoomPercent);
            Assert.Equal(InlineDetailLevel.Words, store.Load().DetailLevel);
            File.WriteAllText(path, "{");
            Assert.Equal(new ViewPreferences(), store.Load());
            Assert.True(store.TrySave(preferences));
            Assert.Single(Directory.GetFiles(directory));
        }
        finally { Directory.Delete(directory, true); }
    }
}
