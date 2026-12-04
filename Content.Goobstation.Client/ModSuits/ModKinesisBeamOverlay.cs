using System.Numerics;
using Content.Client.UserInterface.Systems.Actions;
using Content.Goobstation.Shared.ModSuits.Modules;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Goobstation.Client.ModSuits;

/// <summary>
/// Renders animated kinesis beam, emitter/target grip glyphs, and armed aiming reticle for active kinesis modules.
/// </summary>
public sealed partial class ModKinesisBeamOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> UnshadedShader = "unshaded";

    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _transform;
    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public ModKinesisBeamOverlay()
    {
        IoCManager.InjectDependencies(this);
        _sprite = _entManager.System<SpriteSystem>();
        _transform = _entManager.System<SharedTransformSystem>();
        _shader = _prototype.Index(UnshadedShader).Instance();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var curTime = _timing.RealTime;
        var xformQuery = _entManager.GetEntityQuery<TransformComponent>();
        var metaQuery = _entManager.GetEntityQuery<MetaDataComponent>();
        var drewAny = false;

        var query = _entManager.EntityQueryEnumerator<ModKinesisModuleComponent>();
        while (query.MoveNext(out _, out var module))
        {
            if (module.User is not { } user || module.Held is not { } held)
                continue;

            if (!metaQuery.TryGetComponent(user, out var userMeta) ||
                userMeta.EntityLifeStage >= EntityLifeStage.Terminating ||
                !metaQuery.TryGetComponent(held, out var heldMeta) ||
                heldMeta.EntityLifeStage >= EntityLifeStage.Terminating)
                continue;

            if (!xformQuery.TryGetComponent(user, out var userXform) ||
                !xformQuery.TryGetComponent(held, out var heldXform))
                continue;

            if (userXform.MapID != args.MapId || heldXform.MapID != args.MapId)
                continue;

            var startPos = _transform.GetWorldPosition(userXform, xformQuery);
            var endPos = _transform.GetWorldPosition(heldXform, xformQuery);
            var bounds = new Box2(Vector2.Min(startPos, endPos), Vector2.Max(startPos, endPos))
                .Enlarged(MathF.Max(module.BeamWidth, 0.8f));
            if (!bounds.Intersects(args.WorldAABB))
                continue;

            if (!drewAny)
            {
                handle.UseShader(_shader);
                drewAny = true;
            }

            var diff = endPos - startPos;
            var length = diff.Length();
            var pulse = 0.85f + 0.15f * MathF.Sin((float) curTime.TotalSeconds * 10f);
            var color = module.BeamColor.WithAlpha(module.BeamColor.A * pulse);

            if (module.BeamSprite != null && length > 0.05f)
            {
                var beamTex = _sprite.GetFrame(NormalizeRsi(module.BeamSprite), curTime);
                var halfWidth = module.BeamWidth / 2f;
                var dir = diff / length;
                var emitOffset = MathF.Min(0.2f, length * 0.2f);
                var beamStart = startPos + dir * emitOffset;
                var beamLen = MathF.Max(0f, length - emitOffset);

                if (beamLen > 0.02f)
                {
                    handle.SetTransform(Matrix3Helpers.CreateTransform(beamStart, diff.ToAngle()));
                    var fullSegments = (int) MathF.Floor(beamLen);
                    for (var i = 0; i < fullSegments; i++)
                    {
                        handle.DrawTextureRect(beamTex, new Box2(i, -halfWidth, i + 1, halfWidth), color);
                    }

                    var remainder = beamLen - fullSegments;
                    if (remainder > 0.01f)
                    {
                        var region = new UIBox2(0, 0, beamTex.Width * remainder, beamTex.Height);
                        handle.DrawTextureRectRegion(
                            beamTex,
                            new Box2(fullSegments, -halfWidth, fullSegments + remainder, halfWidth),
                            color,
                            region);
                    }
                }
            }

            if (module.GripSprite != null)
            {
                var gripTex = _sprite.Frame0(module.GripSprite);
                var angle = length > 0.01f ? diff.ToAngle() : Angle.Zero;
                const float emitterHalf = 0.22f;
                const float gripHalf = 0.38f;
                var emitPos = length > 0.05f ? startPos + (diff / length) * MathF.Min(0.22f, length * 0.25f) : startPos;

                handle.SetTransform(Matrix3Helpers.CreateTransform(emitPos, angle));
                handle.DrawTextureRect(gripTex, new Box2(-emitterHalf, -emitterHalf, emitterHalf, emitterHalf), color);

                var spin = new Angle((float) curTime.TotalSeconds * 1.6f);
                handle.SetTransform(Matrix3Helpers.CreateTransform(endPos, spin));
                handle.DrawTextureRect(gripTex, new Box2(-gripHalf, -gripHalf, gripHalf, gripHalf), color);
            }
        }

        if (_player.LocalEntity is { } localPlayer
            && _entManager.TryGetComponent<ModKinesisUserComponent>(localPlayer, out var userComp)
            && userComp.Module is { } activeMod
            && _entManager.TryGetComponent<ModKinesisModuleComponent>(activeMod, out var activeComp)
            && activeComp.Held == null
            && activeComp.GripSprite != null
            && _input.MouseScreenPosition.IsValid
            && _ui.CurrentlyHovered is IViewportControl
            && _ui.GetUIController<ActionUIController>().SelectingTargetFor == null
            && xformQuery.TryGetComponent(localPlayer, out var playerXform)
            && playerXform.MapID == args.MapId)
        {
            var mouseMap = _eye.PixelToMap(_input.MouseScreenPosition);
            if (mouseMap.MapId == args.MapId)
            {
                var playerPos = _transform.GetWorldPosition(playerXform, xformQuery);
                var toMouse = mouseMap.Position - playerPos;
                var dist = toMouse.Length();
                var targetPos = dist > activeComp.Range && dist > 0.001f
                    ? playerPos + (toMouse / dist) * activeComp.Range
                    : mouseMap.Position;

                if (Box2.CenteredAround(targetPos, Vector2.One).Intersects(args.WorldAABB))
                {
                    if (!drewAny)
                    {
                        handle.UseShader(_shader);
                        drewAny = true;
                    }

                    var gripTex = _sprite.Frame0(activeComp.GripSprite);
                    var color = activeComp.BeamColor.WithAlpha(activeComp.BeamColor.A * 0.6f);
                    const float reticleHalf = 0.28f;
                    var spin = new Angle((float) curTime.TotalSeconds * 0.9f);
                    handle.SetTransform(Matrix3Helpers.CreateTransform(targetPos, spin));
                    handle.DrawTextureRect(gripTex, new Box2(-reticleHalf, -reticleHalf, reticleHalf, reticleHalf), color);
                }
            }
        }

        if (!drewAny)
            return;

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    private static SpriteSpecifier NormalizeRsi(SpriteSpecifier spec)
    {
        return spec is SpriteSpecifier.Rsi rsi && !rsi.RsiPath.IsRooted
            ? new SpriteSpecifier.Rsi(SpriteSpecifierSerializer.TextureRoot / rsi.RsiPath, rsi.RsiState)
            : spec;
    }
}
