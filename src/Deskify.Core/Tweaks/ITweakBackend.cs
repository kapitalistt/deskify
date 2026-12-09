namespace Deskify.Core.Tweaks;

public interface ITweakBackend
{
    string Id { get; }
    string Name { get; }

    BackendStatus GetStatus();

    TweakState GetState(TweakDefinition tweak);

    Task<ApplyResult> ApplyAsync(IReadOnlyList<TweakChange> changes, CancellationToken ct = default);

    Task<ApplyResult> UndoLastAsync(CancellationToken ct = default);

    bool CanUndo { get; }

    Uri GetInstallPage(TweakDefinition tweak);
}
