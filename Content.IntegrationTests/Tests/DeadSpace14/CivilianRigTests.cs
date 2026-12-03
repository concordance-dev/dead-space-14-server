// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Globalization;
using Content.Server.Storage.EntitySystems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Armor;
using Content.Shared.Clothing.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Explosion.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Sound.Components;
using Content.Shared.Storage;
using Robust.Shared.Audio;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.DeadSpace14;

[TestFixture]
public sealed class CivilianRigTests
{
    private const string SlimRigProto = "DS14ClothingRigCivilian";
    private const string ArmoredRigProto = "DS14ClothingRigCivilianArmored";
    private static readonly ProtoId<DamageTypePrototype> BluntDamageType = "Blunt";

    [Test]
    public async Task TestCivilianRigsEquipStorageArmorAudioAndLocale()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Dirty = true
        });

        var server = pair.Server;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var resMan = server.ResolveDependency<IResourceManager>();
        var locMan = server.ResolveDependency<ILocalizationManager>();
        var invSys = server.System<InventorySystem>();
        var storageSys = server.System<StorageSystem>();
        var damageSys = server.System<DamageableSystem>();

        var testMap = await pair.CreateTestMap();

        EntityUid slimRig = default;
        EntityUid armoredRig = default;
        EntityUid hugeItem = default;
        EntityUid humanSlim = default;
        EntityUid humanArmored = default;

        await server.WaitPost(() =>
        {
            slimRig = entMan.SpawnAtPosition(SlimRigProto, testMap.GridCoords);
            armoredRig = entMan.SpawnAtPosition(ArmoredRigProto, testMap.GridCoords);
            hugeItem = entMan.SpawnAtPosition("ClothingOuterHardsuitSyndie", testMap.GridCoords);
            humanSlim = entMan.SpawnAtPosition("MobHuman", testMap.GridCoords);
            humanArmored = entMan.SpawnAtPosition("MobHuman", testMap.GridCoords);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            // Verify storage areas: armored civilian RIG trades capacity for plating while keeping Huge item compatibility.
            var slimStorage = entMan.GetComponent<StorageComponent>(slimRig);
            var armoredStorage = entMan.GetComponent<StorageComponent>(armoredRig);
            var slimArea = slimStorage.Grid.GetArea();
            var armoredArea = armoredStorage.Grid.GetArea();

            Assert.Multiple(() =>
            {
                Assert.That(slimArea, Is.EqualTo(28));
                Assert.That(armoredArea, Is.EqualTo(20));
                Assert.That(armoredArea, Is.LessThan(slimArea));
                Assert.That(storageSys.CanInsert(armoredRig, hugeItem, out _), Is.True,
                    "Armored civilian RIG should still accept a Huge item inside its 5x4 grid.");
            });

            // Verify all configured equip, handling, and storage audio assets exist.
            foreach (var rig in new[] { slimRig, armoredRig })
            {
                var clothing = entMan.GetComponent<ClothingComponent>(rig);
                var storage = entMan.GetComponent<StorageComponent>(rig);
                var pickup = entMan.GetComponent<EmitSoundOnPickupComponent>(rig);
                var drop = entMan.GetComponent<EmitSoundOnDropComponent>(rig);
                var land = entMan.GetComponent<EmitSoundOnLandComponent>(rig);

                var sounds = new List<SoundSpecifier?>
                {
                    clothing.EquipSound,
                    clothing.UnequipSound,
                    storage.StorageOpenSound,
                    storage.StorageCloseSound,
                    storage.StorageInsertSound,
                    storage.StorageRemoveSound,
                    pickup.Sound,
                    drop.Sound,
                    land.Sound
                };

                foreach (var spec in sounds)
                {
                    Assert.That(spec, Is.TypeOf<SoundPathSpecifier>());
                    var path = ((SoundPathSpecifier) spec!).Path;
                    Assert.That(resMan.ContentFileExists(path), Is.True, $"Missing audio asset: {path}");
                }
            }

            // Verify armor & explosion components differ only where intended.
            var slimArmor = entMan.GetComponent<ArmorComponent>(slimRig);
            var armoredArmor = entMan.GetComponent<ArmorComponent>(armoredRig);
            var slimExplosion = entMan.GetComponent<ExplosionResistanceComponent>(slimRig);
            var armoredExplosion = entMan.GetComponent<ExplosionResistanceComponent>(armoredRig);

            Assert.Multiple(() =>
            {
                Assert.That(slimArmor.Modifiers.Coefficients, Is.Empty);
                Assert.That(slimExplosion.Worn, Is.False);
                Assert.That(armoredArmor.Modifiers.Coefficients["Blunt"], Is.EqualTo(0.85f));
                Assert.That(armoredArmor.Modifiers.Coefficients["Slash"], Is.EqualTo(0.85f));
                Assert.That(armoredArmor.Modifiers.Coefficients["Piercing"], Is.EqualTo(0.9f));
                Assert.That(armoredArmor.Modifiers.Coefficients["Heat"], Is.EqualTo(0.9f));
                Assert.That(armoredExplosion.Worn, Is.True);
                Assert.That(armoredExplosion.DamageCoefficient, Is.EqualTo(0.85f));
            });

            // Verify equipping/unequipping in back slot and chest armor mitigation during gameplay.
            Assert.That(invSys.TryEquip(humanSlim, slimRig, "back", force: true), Is.True);
            Assert.That(invSys.TryEquip(humanArmored, armoredRig, "back", force: true), Is.True);

            var bluntType = protoMan.Index(BluntDamageType);
            var bluntDamage = new DamageSpecifier(bluntType, FixedPoint2.New(20));

            Assert.That(damageSys.TryChangeDamage(humanSlim, bluntDamage, out var slimTaken, targetPart: TargetBodyPart.Chest), Is.True);
            Assert.That(damageSys.TryChangeDamage(humanArmored, bluntDamage, out var armoredTaken, targetPart: TargetBodyPart.Chest), Is.True);
            Assert.That(armoredTaken.GetTotal(), Is.LessThan(slimTaken.GetTotal()),
                "Worn armored civilian RIG should mitigate torso blunt damage relative to unarmored slim civilian RIG.");

            Assert.That(invSys.TryUnequip(humanSlim, "back", force: true), Is.True);
            Assert.That(invSys.TryUnequip(humanArmored, "back", force: true), Is.True);

            // Verify Russian and English localization strings resolve cleanly.
            var ruSlim = locMan.GetEntityData(SlimRigProto);
            var ruArmored = locMan.GetEntityData(ArmoredRigProto);
            Assert.Multiple(() =>
            {
                Assert.That(ruSlim.Name, Is.EqualTo("гражданский RIG"));
                Assert.That(ruArmored.Name, Is.EqualTo("гражданский RIG с бронепластинами"));
            });

            var enCulture = new CultureInfo("en-US");
            var prevCulture = locMan.DefaultCulture;
            locMan.SetCulture(enCulture);
            var hasEnSlim = locMan.TryGetString($"ent-{SlimRigProto}", out var enSlimName);
            var hasEnArmored = locMan.TryGetString($"ent-{ArmoredRigProto}", out var enArmoredName);
            if (prevCulture != null)
                locMan.SetCulture(prevCulture);

            Assert.Multiple(() =>
            {
                Assert.That(hasEnSlim, Is.True);
                Assert.That(hasEnArmored, Is.True);
                Assert.That(enSlimName, Is.EqualTo("civilian RIG"));
                Assert.That(enArmoredName, Is.EqualTo("armored civilian RIG"));
            });
        });

        await pair.CleanReturnAsync();
    }
}
