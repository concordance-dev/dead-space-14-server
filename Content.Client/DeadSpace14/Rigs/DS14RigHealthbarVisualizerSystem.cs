// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Clothing;
using Content.Shared.Clothing;
using Content.Shared.DeadSpace14.Rigs;
using Content.Shared.Item;
using Robust.Client.GameObjects;

namespace Content.Client.DeadSpace14.Rigs;

/// <summary>
/// Appends the unshaded spinal healthbar sprite layer to worn RIG clothing visuals and triggers
/// clothing layer updates when the RIG's healthbar appearance changes.
/// </summary>
public sealed class DS14RigHealthbarVisualizerSystem : VisualizerSystem<DS14RigHealthbarComponent>
{
    [Dependency] private readonly SharedItemSystem _item = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DS14RigHealthbarComponent, GetEquipmentVisualsEvent>(
            OnGetEquipmentVisuals,
            after: new[] { typeof(ClientClothingSystem) });
    }

    private void OnGetEquipmentVisuals(Entity<DS14RigHealthbarComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        if (args.Slot != ent.Comp.Slot || string.IsNullOrEmpty(ent.Comp.RsiPath))
            return;

        if (!TryComp(ent, out AppearanceComponent? appearance))
            return;

        if (!AppearanceSystem.TryGetData<bool>(ent, DS14RigHealthbarVisuals.Equipped, out var equipped, appearance) || !equipped)
            return;

        if (!AppearanceSystem.TryGetData<int>(ent, DS14RigHealthbarVisuals.HealthStep, out var healthStep, appearance))
            healthStep = 100;

        var layerKey = $"{args.Slot}-healthbar";
        args.Layers.Add((layerKey, new PrototypeLayerData
        {
            RsiPath = ent.Comp.RsiPath,
            State = $"healthbar_{healthStep}",
            Shader = "unshaded",
            MapKeys = new HashSet<string> { layerKey },
        }));
    }

    protected override void OnAppearanceChange(EntityUid uid, DS14RigHealthbarComponent component, ref AppearanceChangeEvent args)
    {
        _item.VisualsChanged(uid);
    }
}
