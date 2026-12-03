// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.DeadSpace14.Shared.Rigs;
using Robust.Client.GameObjects;

namespace Content.DeadSpace14.Client.Rigs;

/// <summary>
/// Renders the glowing blue stasis field overlay on entities affected by <see cref="DS14StasisedComponent"/>.
/// </summary>
public sealed partial class DS14StasisVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const string StasisLayerKey = "ds14-stasis-field";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DS14StasisedComponent, DS14StasisVisualChangedEvent>(OnStasisVisualChanged);
    }

    private void OnStasisVisualChanged(Entity<DS14StasisedComponent> ent, ref DS14StasisVisualChangedEvent args)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        if (!args.Active)
        {
            _sprite.RemoveLayer((ent.Owner, sprite), StasisLayerKey, false);
            return;
        }

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), StasisLayerKey, out _, false))
            return;

        _sprite.AddLayer(
            (ent.Owner, sprite),
            new PrototypeLayerData
            {
                RsiPath = "DeadSpace14/Effects/stasis.rsi",
                State = "stasis_field",
                Shader = "unshaded",
                Color = Color.FromHex("#8ce8ffcc"),
                MapKeys = new HashSet<string> { StasisLayerKey },
            },
            null);
    }
}
