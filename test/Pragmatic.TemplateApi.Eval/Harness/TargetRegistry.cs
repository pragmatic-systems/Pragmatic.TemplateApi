namespace Pragmatic.TemplateApi.Eval.Harness;

/// <summary>
/// Resolves a case folder's feature key to its registered <see cref="IEvalTarget"/>.
/// Built from the DI container's registrations, so adding a feature is one
/// `AddSingleton&lt;IEvalTarget, ...&gt;` line in the composition root.
/// </summary>
public sealed class TargetRegistry
{
    private readonly IReadOnlyDictionary<string, IEvalTarget> _byFeature;

    public TargetRegistry(IEnumerable<IEvalTarget> targets)
        => _byFeature = targets.ToDictionary(target => target.Feature, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<IEvalTarget> All => _byFeature.Values.ToList();

    public IEvalTarget Resolve(string feature) =>
        _byFeature.TryGetValue(feature, out var target)
            ? target
            : throw new KeyNotFoundException(
                $"No eval target registered for feature '{feature}'. Registered: {string.Join(", ", _byFeature.Keys)}.");
}
