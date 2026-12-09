namespace Deskify.Modules;

public enum NavPlacement { Top, Footer }

public sealed record ModulePage(
    string Id,
    string Title,
    Type PageType,
    string Description = "",
    int? PlannedStage = null,
    string[]? Features = null,
    string[]? ConfigPaths = null)
{
    public bool IsPlanned => PlannedStage is not null;
    public IModule Section { get; internal set; } = null!;
}

public interface IModule
{
    string Id { get; }
    string Title { get; }
    string Description { get; }
    string Glyph { get; }
    NavPlacement Placement { get; }
    IReadOnlyList<ModulePage> Pages { get; }
    bool IsAvailable => Pages.Any(p => !p.IsPlanned);
    bool HasSubsections => Pages.Count > 1 || Pages[0].Id != Id;

    void Start();
    void Stop();
}

public sealed class Section(string id, string title, string description, string glyph, NavPlacement placement, params ModulePage[] pages)
    : IModule
{
    public string Id => id;
    public string Title => title;
    public string Description => description;
    public string Glyph => glyph;
    public NavPlacement Placement => placement;
    public IReadOnlyList<ModulePage> Pages => pages;
    public void Start() { }
    public void Stop() { }
}
