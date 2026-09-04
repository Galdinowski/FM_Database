using FmMarketUpdater.Core.Application;
using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Core.Infrastructure.Paths;

public sealed class EditorDataPathLocator : IEditorPathLocator
{
    public EditorPathInfo Locate()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var candidates = new[]
        {
            Path.Combine(local, "Sports Interactive", "Football Manager 26", "cloud", "editor data"),
            Path.Combine(local, "Sports Interactive", "Football Manager 26", "editor data"),
            Path.Combine(documents, "Sports Interactive", "Football Manager 26", "editor data"),
            Path.Combine(home, "Documents", "Sports Interactive", "Football Manager 26", "editor data")
        }.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var suggested = candidates.FirstOrDefault(Directory.Exists) ?? candidates[0];
        return new EditorPathInfo(suggested, candidates, Directory.Exists(suggested));
    }
}
