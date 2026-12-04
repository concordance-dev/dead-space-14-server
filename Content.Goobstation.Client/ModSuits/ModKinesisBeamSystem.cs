using Robust.Client.Graphics;

namespace Content.Goobstation.Client.ModSuits;

/// <summary>
/// Registers <see cref="ModKinesisBeamOverlay"/> on the client overlay manager.
/// </summary>
public sealed partial class ModKinesisBeamSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();

        _overlay.AddOverlay(new ModKinesisBeamOverlay());
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _overlay.RemoveOverlay<ModKinesisBeamOverlay>();
    }
}
