// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.DeadSpace14.Shared.Rigs;
using Content.Goobstation.Client.ModSuits;
using Content.Goobstation.Shared.ModSuits.Components;
using Content.Goobstation.Shared.ModSuits.Modules;
using Content.Goobstation.Shared.ModSuits.Systems;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Station.Systems;
using Content.Server.Storage.EntitySystems;
using Content.Shared._Goobstation.Wizard.FadingTimedDespawn;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Actions.Components;
using Content.Shared.Armor;
using Content.Shared.Clothing.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Explosion.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Sound.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Power.Components;
using Content.Shared.Storage;
using Content.Shared.Weapons.Melee;
using Content.Shared.Wires;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.DeadSpace14;

[TestFixture]
public sealed class CivilianRigTests
{
    public const string SlimRigProto = "DS14ClothingRigCivilian";
    public const string ArmoredRigProto = "DS14ClothingRigCivilianArmored";
    internal static readonly ProtoId<DamageTypePrototype> BluntDamageType = "Blunt";
    private static readonly ProtoId<LoadoutPrototype> SlimRigLoadoutProto = "DS14LoadoutCivilianRig";
    private static readonly ProtoId<LoadoutPrototype> ArmoredRigLoadoutProto = "DS14LoadoutCivilianRigArmored";
    private static readonly ProtoId<LoadoutGroupPrototype> CommonBackpackGroup = "CommonBackpack";
    private static readonly ProtoId<LoadoutGroupPrototype> StationEngineerBackpackGroup = "StationEngineerBackpack";
    private static readonly ProtoId<LoadoutGroupPrototype> SecurityBackpackGroup = "SecurityBackpack";
    private static readonly ProtoId<LoadoutGroupPrototype> MedicalBackpackGroup = "MedicalBackpack";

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

            // Verify explicit in-hand RSIs, equip/unequip delays, and audio assets.
            var slimItem = entMan.GetComponent<ItemComponent>(slimRig);
            var armoredItem = entMan.GetComponent<ItemComponent>(armoredRig);
            var slimClothing = entMan.GetComponent<ClothingComponent>(slimRig);
            var armoredClothing = entMan.GetComponent<ClothingComponent>(armoredRig);

            Assert.Multiple(() =>
            {
                Assert.That(slimItem.RsiPath, Is.EqualTo("DeadSpace14/Clothing/Back/Rigs/civilian_rig.rsi"));
                Assert.That(armoredItem.RsiPath, Is.EqualTo("DeadSpace14/Clothing/Back/Rigs/civilian_rig_armored.rsi"));
                Assert.That(slimClothing.EquipDelay, Is.EqualTo(TimeSpan.FromSeconds(1.5)));
                Assert.That(slimClothing.UnequipDelay, Is.EqualTo(TimeSpan.FromSeconds(1.5)));
                Assert.That(slimClothing.EquipWhileMoving, Is.False);
                Assert.That(armoredClothing.EquipDelay, Is.EqualTo(TimeSpan.FromSeconds(2.5)));
                Assert.That(armoredClothing.UnequipDelay, Is.EqualTo(TimeSpan.FromSeconds(2.5)));
                Assert.That(armoredClothing.EquipWhileMoving, Is.False);
            });

            foreach (var rig in new[] { slimRig, armoredRig })
            {
                var clothing = entMan.GetComponent<ClothingComponent>(rig);
                var storage = entMan.GetComponent<StorageComponent>(rig);
                var pickup = entMan.GetComponent<EmitSoundOnPickupComponent>(rig);
                var drop = entMan.GetComponent<EmitSoundOnDropComponent>(rig);
                var land = entMan.GetComponent<EmitSoundOnLandComponent>(rig);
                var healthbar = entMan.GetComponent<DS14RigHealthbarComponent>(rig);

                Assert.That(healthbar.RsiPath, Is.EqualTo("DeadSpace14/Clothing/Back/Rigs/healthbar.rsi"));

                var sounds = new List<SoundSpecifier>
                {
                    clothing.EquipSound!,
                    clothing.UnequipSound!,
                    storage.StorageOpenSound!,
                    storage.StorageCloseSound!,
                    storage.StorageInsertSound!,
                    storage.StorageRemoveSound!,
                    pickup.Sound!,
                    drop.Sound!,
                    land.Sound!,
                    healthbar.CriticalSound!,
                    healthbar.FlatlineSound!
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

    [Test]
    public async Task TestCivilianRigLoadoutsAndSpawning()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Dirty = true
        });

        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var cEntMan = client.EntMan;
        var protoMan = server.ProtoMan;
        var invSys = server.System<InventorySystem>();
        var stationSpawning = server.System<StationSpawningSystem>();
        var appearanceSys = server.System<SharedAppearanceSystem>();

        var testMap = await pair.CreateTestMap();

        NetEntity netSlimMob = default;
        NetEntity netArmoredMob = default;

        await server.WaitAssertion(() =>
        {
            var commonGroup = protoMan.Index(CommonBackpackGroup);
            var engGroup = protoMan.Index(StationEngineerBackpackGroup);
            var secGroup = protoMan.Index(SecurityBackpackGroup);
            var medGroup = protoMan.Index(MedicalBackpackGroup);

            Assert.Multiple(() =>
            {
                Assert.That(protoMan.HasIndex(SlimRigLoadoutProto), Is.True);
                Assert.That(protoMan.HasIndex(ArmoredRigLoadoutProto), Is.True);
                Assert.That(commonGroup.Loadouts[0].Id, Is.EqualTo("CommonBackpack"));
                Assert.That(commonGroup.Loadouts, Contains.Item(SlimRigLoadoutProto));
                Assert.That(commonGroup.Loadouts, Contains.Item(ArmoredRigLoadoutProto));
                Assert.That(engGroup.Loadouts, Contains.Item(SlimRigLoadoutProto));
                Assert.That(secGroup.Loadouts, Contains.Item(SlimRigLoadoutProto));
                Assert.That(medGroup.Loadouts, Contains.Item(ArmoredRigLoadoutProto));
            });

            var slimProfile = new HumanoidCharacterProfile();
            var slimLoadout = new RoleLoadout("JobPassenger");
            slimLoadout.SelectedLoadouts["CommonBackpack"] = new List<Loadout>
            {
                new() { Prototype = "DS14LoadoutCivilianRig" }
            };
            slimProfile.SetLoadout(slimLoadout);

            var armoredProfile = new HumanoidCharacterProfile();
            var armoredLoadout = new RoleLoadout("JobPassenger");
            armoredLoadout.SelectedLoadouts["CommonBackpack"] = new List<Loadout>
            {
                new() { Prototype = "DS14LoadoutCivilianRigArmored" }
            };
            armoredProfile.SetLoadout(armoredLoadout);

            var slimMob = stationSpawning.SpawnPlayerMob(testMap.GridCoords, job: "Passenger", slimProfile, station: null);
            var armoredMob = stationSpawning.SpawnPlayerMob(testMap.GridCoords, job: "Passenger", armoredProfile, station: null);

            netSlimMob = entMan.GetNetEntity(slimMob);
            netArmoredMob = entMan.GetNetEntity(armoredMob);

            Assert.That(invSys.TryGetSlotEntity(slimMob, "back", out var slimBack), Is.True);
            Assert.That(invSys.TryGetSlotEntity(armoredMob, "back", out var armoredBack), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<MetaDataComponent>(slimBack!.Value).EntityPrototype?.ID, Is.EqualTo(SlimRigProto));
                Assert.That(entMan.GetComponent<MetaDataComponent>(armoredBack!.Value).EntityPrototype?.ID, Is.EqualTo(ArmoredRigProto));
                Assert.That(appearanceSys.TryGetData<bool>(slimBack.Value, DS14RigHealthbarVisuals.Equipped, out var slimEquipped), Is.True);
                Assert.That(slimEquipped, Is.True);
                Assert.That(appearanceSys.TryGetData<int>(slimBack.Value, DS14RigHealthbarVisuals.HealthStep, out var slimStep), Is.True);
                Assert.That(slimStep, Is.EqualTo(100));
                Assert.That(appearanceSys.TryGetData<bool>(armoredBack.Value, DS14RigHealthbarVisuals.Equipped, out var armoredEquipped), Is.True);
                Assert.That(armoredEquipped, Is.True);
                Assert.That(appearanceSys.TryGetData<int>(armoredBack.Value, DS14RigHealthbarVisuals.HealthStep, out var armoredStep), Is.True);
                Assert.That(armoredStep, Is.EqualTo(100));
            });
        });

        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var cSpriteSys = client.System<SpriteSystem>();
            var cSlimMob = cEntMan.GetEntity(netSlimMob);
            var cArmoredMob = cEntMan.GetEntity(netArmoredMob);
            var cSlimSprite = cEntMan.GetComponent<SpriteComponent>(cSlimMob);
            var cArmoredSprite = cEntMan.GetComponent<SpriteComponent>(cArmoredMob);

            Assert.Multiple(() =>
            {
                Assert.That(cSpriteSys.LayerMapTryGet((cSlimMob, cSlimSprite), "back-healthbar", out var sIdx, false), Is.True);
                Assert.That(cSlimSprite[sIdx].RsiState.Name, Is.EqualTo("healthbar_100"));
                Assert.That(cSpriteSys.LayerMapTryGet((cArmoredMob, cArmoredSprite), "back-healthbar", out var aIdx, false), Is.True);
                Assert.That(cArmoredSprite[aIdx].RsiState.Name, Is.EqualTo("healthbar_100"));
            });
        });

        await pair.CleanReturnAsync();
    }
}

[TestFixture]
public sealed class CivilianRigInteractionTests : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private async Task AssertDoAfterEquipUnequipCycle(EntityUid rigUid)
    {
        var invSys = Server.System<InventorySystem>();

        // Trigger delayed equip from active hand.
        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryEquip(SPlayer, SPlayer, rigUid, "back", checkDoafter: true), Is.False,
                "Delayed equip should start a DoAfter rather than equipping instantaneously.");
        });

        await RunTicks(2);
        Assert.Multiple(() =>
        {
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
            Assert.That(invSys.TryGetSlotEntity(SPlayer, "back", out _), Is.False);
        });

        await AwaitDoAfters();
        await Server.WaitAssertion(() =>
        {
            Assert.That(invSys.TryGetSlotEntity(SPlayer, "back", out var equipped), Is.True);
            Assert.That(equipped, Is.EqualTo(rigUid));
        });

        // Trigger delayed unequip back into hand.
        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryUnequip(SPlayer, SPlayer, "back", checkDoafter: true), Is.False,
                "Delayed unequip should start a DoAfter rather than unequipping instantaneously.");
        });

        await RunTicks(2);
        Assert.Multiple(() =>
        {
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
            Assert.That(invSys.TryGetSlotEntity(SPlayer, "back", out _), Is.True);
        });

        await AwaitDoAfters();
        await Server.WaitAssertion(() =>
        {
            Assert.That(invSys.TryGetSlotEntity(SPlayer, "back", out _), Is.False);
            Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.EqualTo(rigUid));
        });
    }

    [Test]
    public async Task TestInhandVisualsAndEquipUnequipDoAfter()
    {
        // Hold slim RIG in right hand and armored RIG in left hand and verify client hand layers.
        var slimNet = await PlaceInHands(CivilianRigTests.SlimRigProto);
        var sSlim = ToServer(slimNet);
        var otherHand = Hands!.SortedHands.First(h => h != Hands.ActiveHandId);
        var sArmored = await SpawnEntity(CivilianRigTests.ArmoredRigProto, SEntMan.GetCoordinates(PlayerCoords));

        await Server.WaitPost(() =>
        {
            Assert.That(HandSys.TryPickup(SPlayer, sArmored, otherHand, checkActionBlocker: false, handsComp: Hands), Is.True);
        });
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var cHands = CEntMan.GetComponent<HandsComponent>(CPlayer);
            var cSprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            var cSpriteSys = Client.System<SpriteSystem>();

            Assert.Multiple(() =>
            {
                Assert.That(cHands.RevealedLayers[HandLocation.Right], Contains.Item("inhand-right"));
                Assert.That(cHands.RevealedLayers[HandLocation.Left], Contains.Item("inhand-left"));
                Assert.That(cSpriteSys.LayerMapTryGet((CPlayer, cSprite), "inhand-right", out _, false), Is.True);
                Assert.That(cSpriteSys.LayerMapTryGet((CPlayer, cSprite), "inhand-left", out _, false), Is.True);
            });
        });

        // Test DoAfter equip/unequip for slim RIG (in active right hand).
        await AssertDoAfterEquipUnequipCycle(sSlim);

        // Switch active hand to armored RIG and test its DoAfter equip/unequip cycle.
        await Server.WaitPost(() => HandSys.SetActiveHand((SPlayer, Hands), otherHand));
        await RunTicks(2);
        await AssertDoAfterEquipUnequipCycle(sArmored);
    }

    [Test]
    public async Task TestHealthbarVisualsAndTransitions()
    {
        var invSys = Server.System<InventorySystem>();
        var damageSys = Server.System<DamageableSystem>();
        var thresholdSys = Server.System<MobThresholdSystem>();
        var sRig = await SpawnEntity(CivilianRigTests.SlimRigProto, SEntMan.GetCoordinates(PlayerCoords));

        FixedPoint2 critThreshold = FixedPoint2.Zero;
        FixedPoint2 deadThreshold = FixedPoint2.Zero;

        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryEquip(SPlayer, sRig, "back", force: true), Is.True);
            Assert.That(thresholdSys.TryGetThresholdForState(SPlayer, MobState.Critical, out var crit), Is.True);
            Assert.That(thresholdSys.TryGetThresholdForState(SPlayer, MobState.Dead, out var dead), Is.True);
            critThreshold = crit!.Value;
            deadThreshold = dead!.Value;
        });
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var cSprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            var cSpriteSys = Client.System<SpriteSystem>();
            Assert.That(cSpriteSys.LayerMapTryGet((CPlayer, cSprite), "back-healthbar", out var idx, false), Is.True);
            var layer = (SpriteComponent.Layer) cSprite[idx];
            Assert.Multiple(() =>
            {
                Assert.That(cSprite[idx].RsiState.Name, Is.EqualTo("healthbar_100"));
                Assert.That(layer.ShaderPrototype?.Id, Is.EqualTo("unshaded"));
            });
        });

        var blunt = ProtoMan.Index(CivilianRigTests.BluntDamageType);
        var halfCrit = critThreshold / 2;

        // Take 50% of critical threshold damage -> healthbar_50.
        await Server.WaitPost(() =>
        {
            Assert.That(damageSys.TryChangeDamage(SPlayer, new DamageSpecifier(blunt, halfCrit), ignoreResistances: true), Is.True);
        });
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var cSprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            var cSpriteSys = Client.System<SpriteSystem>();
            Assert.That(cSpriteSys.LayerMapTryGet((CPlayer, cSprite), "back-healthbar", out var idx, false), Is.True);
            Assert.That(cSprite[idx].RsiState.Name, Is.EqualTo("healthbar_50"));
        });

        // Heal damage back to zero -> healthbar_100.
        await Server.WaitPost(() =>
        {
            damageSys.ClearAllDamage(SPlayer);
            Assert.That(SEntMan.GetComponent<DamageableComponent>(SPlayer).TotalDamage, Is.EqualTo(FixedPoint2.Zero));
        });
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var cSprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            var cSpriteSys = Client.System<SpriteSystem>();
            Assert.That(cSpriteSys.LayerMapTryGet((CPlayer, cSprite), "back-healthbar", out var idx, false), Is.True);
            Assert.That(cSprite[idx].RsiState.Name, Is.EqualTo("healthbar_100"));
        });

        // Push wearer into Critical state -> healthbar_10 + critical vitals beep.
        await Server.WaitPost(() =>
        {
            var toCrit = critThreshold + FixedPoint2.New(5);
            Assert.That(damageSys.TryChangeDamage(SPlayer, new DamageSpecifier(blunt, toCrit), ignoreResistances: true), Is.True);
            Assert.That(SEntMan.GetComponent<MobStateComponent>(SPlayer).CurrentState, Is.EqualTo(MobState.Critical));

            var foundCriticalAudio = false;
            var query = SEntMan.EntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out _, out var audio))
            {
                if (audio.FileName == "/Audio/DeadSpace14/Items/Rigs/rig_vitals_critical.ogg")
                {
                    foundCriticalAudio = true;
                    break;
                }
            }

            Assert.That(foundCriticalAudio, Is.True, "Entering Critical while wearing a RIG should play critical vitals cue.");
        });
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var cSprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            var cSpriteSys = Client.System<SpriteSystem>();
            Assert.That(cSpriteSys.LayerMapTryGet((CPlayer, cSprite), "back-healthbar", out var idx, false), Is.True);
            Assert.That(cSprite[idx].RsiState.Name, Is.EqualTo("healthbar_10"));
        });

        // Push wearer into Dead state -> healthbar_0 + flatline vitals tone.
        await Server.WaitPost(() =>
        {
            var curDmg = SEntMan.GetComponent<DamageableComponent>(SPlayer).TotalDamage;
            var toDead = deadThreshold - curDmg + FixedPoint2.New(10);
            Assert.That(damageSys.TryChangeDamage(SPlayer, new DamageSpecifier(blunt, toDead), ignoreResistances: true), Is.True);
            Assert.That(SEntMan.GetComponent<MobStateComponent>(SPlayer).CurrentState, Is.EqualTo(MobState.Dead));

            var foundFlatlineAudio = false;
            var query = SEntMan.EntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out _, out var audio))
            {
                if (audio.FileName == "/Audio/DeadSpace14/Items/Rigs/rig_vitals_flatline.ogg")
                {
                    foundFlatlineAudio = true;
                    break;
                }
            }

            Assert.That(foundFlatlineAudio, Is.True, "Entering Dead while wearing a RIG should play flatline vitals cue.");
        });
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var cSprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            var cSpriteSys = Client.System<SpriteSystem>();
            Assert.That(cSpriteSys.LayerMapTryGet((CPlayer, cSprite), "back-healthbar", out var idx, false), Is.True);
            Assert.That(cSprite[idx].RsiState.Name, Is.EqualTo("healthbar_0"));
        });

        // Unequip RIG and verify healthbar overlay is removed from character sprite.
        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryUnequip(SPlayer, "back", force: true), Is.True);
        });
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var cSprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            var cSpriteSys = Client.System<SpriteSystem>();
            Assert.That(cSpriteSys.LayerMapTryGet((CPlayer, cSprite), "back-healthbar", out _, false), Is.False);
        });
    }

    [Test]
    public async Task TestRigModulesActivationLightKinesisLocatorAndSwapping()
    {
        var invSys = Server.System<InventorySystem>();
        var modSuitSys = Server.System<ModSuitSystem>();
        var pointLightSys = Server.System<SharedPointLightSystem>();
        var wiresSys = Server.System<SharedWiresSystem>();
        var damageSys = Server.System<DamageableSystem>();

        var sRig = await SpawnEntity(CivilianRigTests.SlimRigProto, SEntMan.GetCoordinates(PlayerCoords));

        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryEquip(SPlayer, sRig, "back", force: true), Is.True);
        });
        await RunTicks(5);

        EntityUid flashlightMod = default;
        EntityUid kinesisMod = default;
        EntityUid locatorMod = default;

        await Server.WaitAssertion(() =>
        {
            var modSuit = SEntMan.GetComponent<ModSuitComponent>(sRig);
            Assert.Multiple(() =>
            {
                Assert.That(modSuit.Parts, Is.Empty);
                Assert.That(modSuit.DeployActionEntity, Is.Null,
                    "Partless slim RIGs should not spawn a Deploy Suit action.");
                Assert.That(modSuit.ModulesContainer.ContainedEntities.Count, Is.EqualTo(3));
            });

            var battery = modSuitSys.GetBattery((sRig, modSuit));
            Assert.That(battery, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(battery!.Value.Comp.MaxCharge, Is.EqualTo(1000f));
                Assert.That(SEntMan.HasComponent<BatterySelfRechargerComponent>(battery.Value.Owner), Is.True);
            });

            foreach (var mod in modSuit.ModulesContainer.ContainedEntities)
            {
                var protoId = SEntMan.GetComponent<MetaDataComponent>(mod).EntityPrototype?.ID;
                switch (protoId)
                {
                    case "DS14RigModuleFlashlight":
                        flashlightMod = mod;
                        Assert.That(SEntMan.GetComponent<ModModuleComponent>(mod).Removable, Is.False);
                        break;
                    case "DS14RigModuleKinesis":
                        kinesisMod = mod;
                        break;
                    case "DS14RigModuleLocator":
                        locatorMod = mod;
                        break;
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(flashlightMod, Is.Not.EqualTo(default(EntityUid)));
                Assert.That(kinesisMod, Is.Not.EqualTo(default(EntityUid)));
                Assert.That(locatorMod, Is.Not.EqualTo(default(EntityUid)));
            });
        });

        // Activate RIG modules (partless theme spin-up is 0.2s).
        await Server.WaitPost(() =>
        {
            var modSuit = SEntMan.GetComponent<ModSuitComponent>(sRig);
            Assert.That(modSuitSys.TryToggleActivation((sRig, modSuit), SPlayer), Is.True);
        });
        await RunTicks(12);

        await Server.WaitAssertion(() =>
        {
            var modSuit = SEntMan.GetComponent<ModSuitComponent>(sRig);
            Assert.Multiple(() =>
            {
                Assert.That(modSuit.State, Is.EqualTo(ModSuitState.Active));
                Assert.That(modSuit.Powered, Is.True);
            });

            // Toggle helmetless RIG shoulder flashlight.
            Assert.That(modSuitSys.TryUseModule(flashlightMod, SPlayer), Is.True);
            Assert.That(pointLightSys.TryGetLight(sRig, out var light), Is.True);
            Assert.That(light!.Enabled, Is.True);
            Assert.That(modSuitSys.TryUseModule(flashlightMod, SPlayer), Is.True);
            Assert.That(light.Enabled, Is.False);

            // Toggle Kinesis module.
            Assert.That(modSuitSys.TryUseModule(kinesisMod, SPlayer), Is.True);
            Assert.That(SEntMan.HasComponent<ModKinesisUserComponent>(SPlayer), Is.True);
            Assert.That(modSuitSys.TryUseModule(kinesisMod, SPlayer), Is.True);
        });
        await RunTicks(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ModKinesisUserComponent>(SPlayer), Is.False);
        });

        // Spawn a nearby injured teammate wearing a RIG and test holographic locator ping + arrow.
        var sTeammate = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(PlayerCoords).Offset(new System.Numerics.Vector2(4f, 0f)));
        var sTeammateRig = await SpawnEntity(CivilianRigTests.SlimRigProto, SEntMan.GetCoordinates(PlayerCoords));
        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryEquip(sTeammate, sTeammateRig, "back", force: true), Is.True);
            Assert.That(modSuitSys.TryUseModule(locatorMod, SPlayer), Is.True);

            var foundArrow = false;
            var metaQuery = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (metaQuery.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "DS14LocatorArrow")
                {
                    foundArrow = true;
                    break;
                }
            }

            Assert.That(foundArrow, Is.True, "Locator module should spawn a holographic direction arrow toward a nearby RIG signal.");
        });

        // Deactivate RIG, open panel, install Armor Booster module, and verify incoming blunt damage reduction.
        var sArmorMod = await SpawnEntity("DS14RigModuleArmorBooster", SEntMan.GetCoordinates(PlayerCoords));
        await Server.WaitPost(() =>
        {
            var modSuit = SEntMan.GetComponent<ModSuitComponent>(sRig);
            Assert.That(modSuitSys.TryToggleActivation((sRig, modSuit), SPlayer), Is.True);
        });
        await RunTicks(12);

        await Server.WaitPost(() =>
        {
            var modSuit = SEntMan.GetComponent<ModSuitComponent>(sRig);
            var panel = SEntMan.GetComponent<WiresPanelComponent>(sRig);
            Assert.That(wiresSys.TogglePanel(sRig, panel, true), Is.True);
            Assert.That(modSuitSys.TryInstallModule((sRig, modSuit), sArmorMod, SPlayer), Is.True);
            Assert.That(wiresSys.TogglePanel(sRig, panel, false), Is.True);
            Assert.That(modSuitSys.TryToggleActivation((sRig, modSuit), SPlayer), Is.True);
        });
        await RunTicks(12);

        await Server.WaitPost(() =>
        {
            Assert.That(modSuitSys.TryUseModule(sArmorMod, SPlayer), Is.True);
            Assert.That(SEntMan.GetComponent<ModModuleComponent>(sArmorMod).Active, Is.True);

            var blunt = ProtoMan.Index(CivilianRigTests.BluntDamageType);
            Assert.That(damageSys.TryChangeDamage(SPlayer, new DamageSpecifier(blunt, FixedPoint2.New(20)),
                out var dealt, targetPart: TargetBodyPart.Chest), Is.True);
            Assert.That(dealt.GetTotal(), Is.LessThan(FixedPoint2.New(20)));
        });
    }

    [Test]
    public async Task TestRigStasisBoltSlowsMobAndRendersOverlay()
    {
        var invSys = Server.System<InventorySystem>();
        var modSuitSys = Server.System<ModSuitSystem>();
        var meleeSys = Server.System<SharedMeleeWeaponSystem>();

        var sRig = await SpawnEntity(CivilianRigTests.ArmoredRigProto, SEntMan.GetCoordinates(PlayerCoords));
        var sDummy = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(PlayerCoords).Offset(new System.Numerics.Vector2(2.5f, 0f)));
        var dummyNet = SEntMan.GetNetEntity(sDummy);

        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryEquip(SPlayer, sRig, "back", force: true), Is.True);
        });
        await RunTicks(5);

        EntityUid stasisMod = default;
        float baseAttackRate = 0f;

        await Server.WaitPost(() =>
        {
            var modSuit = SEntMan.GetComponent<ModSuitComponent>(sRig);
            foreach (var mod in modSuit.ModulesContainer.ContainedEntities)
            {
                if (SEntMan.GetComponent<MetaDataComponent>(mod).EntityPrototype?.ID == "DS14RigModuleStasis")
                {
                    stasisMod = mod;
                    break;
                }
            }

            Assert.That(stasisMod, Is.Not.EqualTo(default(EntityUid)));
            Assert.That(modSuitSys.TryToggleActivation((sRig, modSuit), SPlayer), Is.True);
            baseAttackRate = meleeSys.GetAttackRate(sDummy, sDummy);
        });
        await RunTicks(12);

        // Fire stasis discharge directly toward the target dummy.
        await Server.WaitPost(() =>
        {
            var ev = new DS14RigStasisActionEvent
            {
                Performer = SPlayer,
                Target = SEntMan.GetComponent<TransformComponent>(sDummy).Coordinates,
            };
            SEntMan.EventBus.RaiseLocalEvent(stasisMod, ev);
            Assert.That(ev.Handled, Is.True);
        });

        await RunTicks(25);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent<DS14StasisedComponent>(sDummy, out var stasised), Is.True,
                "Stasis discharge impact should apply DS14StasisedComponent to the target.");
            Assert.Multiple(() =>
            {
                Assert.That(stasised!.MoveSpeedMultiplier, Is.EqualTo(0.25f));
                Assert.That(stasised.AttackRateMultiplier, Is.EqualTo(0.35f));
                Assert.That(SEntMan.GetComponent<MovementSpeedModifierComponent>(sDummy).WalkSpeedModifier, Is.EqualTo(0.25f).Within(0.01f));
                Assert.That(meleeSys.GetAttackRate(sDummy, sDummy), Is.LessThan(baseAttackRate * 0.5f));
            });
        });

        await Client.WaitAssertion(() =>
        {
            var cDummy = CEntMan.GetEntity(dummyNet);
            var cSprite = CEntMan.GetComponent<SpriteComponent>(cDummy);
            var cSpriteSys = Client.System<SpriteSystem>();
            Assert.That(cSpriteSys.LayerMapTryGet((cDummy, cSprite), "ds14-stasis-field", out _, false), Is.True,
                "Client should display unshaded stasis field overlay while target is stasised.");
        });

        // Expire stasis and verify movement speed + client overlay clean up.
        await Server.WaitPost(() =>
        {
            var stasised = SEntMan.GetComponent<DS14StasisedComponent>(sDummy);
            stasised.EndTime = STiming.CurTime;
        });
        await RunTicks(6);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<DS14StasisedComponent>(sDummy), Is.False);
                Assert.That(SEntMan.GetComponent<MovementSpeedModifierComponent>(sDummy).WalkSpeedModifier, Is.EqualTo(1f).Within(0.01f));
            });
        });

        await Client.WaitAssertion(() =>
        {
            var cDummy = CEntMan.GetEntity(dummyNet);
            var cSprite = CEntMan.GetComponent<SpriteComponent>(cDummy);
            var cSpriteSys = Client.System<SpriteSystem>();
            Assert.That(cSpriteSys.LayerMapTryGet((cDummy, cSprite), "ds14-stasis-field", out _, false), Is.False);
        });
    }

    [Test]
    public async Task TestRigStasisDelaysDoAftersAndGatesSelfActions()
    {
        var invSys = Server.System<InventorySystem>();
        var modSuitSys = Server.System<ModSuitSystem>();
        var stasisSys = Server.System<SharedDS14RigStasisSystem>();

        // 1. Before stasis: instant actions and zero-delay self clothing equips execute immediately with no DoAfter bar.
        var flashlightNet = await PlaceInHands("FlashlightLantern");
        var sFlashlight = SEntMan.GetEntity(flashlightNet);

        await UseInHand();
        await RunTicks(3);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<Content.Shared.Light.Components.HandheldLightComponent>(sFlashlight).Activated, Is.True,
                    "Flashlight should toggle immediately when player is not stasised.");
                Assert.That(ActiveDoAfters.Any(), Is.False);
            });
        });

        var hatNet = await PlaceInHands("ClothingHeadHatGreyFlatcap");
        var sHat = SEntMan.GetEntity(hatNet);

        await UseInHand();
        await RunTicks(3);

        await Server.WaitPost(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(invSys.TryGetSlotEntity(SPlayer, "head", out var wornHat) && wornHat == sHat, Is.True,
                    "Zero-delay headgear should quick-equip immediately outside stasis.");
                Assert.That(ActiveDoAfters.Any(), Is.False);
            });

            Assert.That(invSys.TryUnequip(SPlayer, SPlayer, "head", out var removedHat, predicted: true, checkDoafter: true), Is.True);
            Assert.That(removedHat, Is.EqualTo(sHat));
            Assert.That(ActiveDoAfters.Any(), Is.False);
        });

        // Measure baseline DoAfter delay on this mob before stasis (Shitmed body parts/traits may already scale base delay).
        var sRig = await SpawnEntity(CivilianRigTests.ArmoredRigProto, SEntMan.GetCoordinates(PlayerCoords));
        TimeSpan baselineRigDelay = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            Assert.That(HandSys.TryPickup(SPlayer, sRig), Is.True);
            Assert.That(invSys.TryEquip(SPlayer, SPlayer, sRig, "back", predicted: true, checkDoafter: true), Is.False);
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
            baselineRigDelay = ActiveDoAfters.Single().Args.Delay;
            Assert.That(baselineRigDelay, Is.GreaterThan(TimeSpan.Zero));
        });
        await CancelDoAfters();

        // 2. Apply stasis to the player.
        await Server.WaitPost(() =>
        {
            stasisSys.ApplyStasis(SPlayer, 30f, 0.25f, 0.35f, doAfterDelayMultiplier: 3f, minimumActionDelay: 0.85f);
        });
        await RunTicks(3);

        // 2a. Existing non-zero DoAfters are multiplied 3x relative to baseline and tinted cyan.
        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryEquip(SPlayer, SPlayer, sRig, "back", predicted: true, checkDoafter: true), Is.False);
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));

            var rigDoAfter = ActiveDoAfters.Single();
            Assert.Multiple(() =>
            {
                Assert.That(rigDoAfter.Args.Delay.TotalSeconds, Is.EqualTo(baselineRigDelay.TotalSeconds * 3.0).Within(0.05));
                Assert.That(rigDoAfter.Args.ColorOverride, Is.Not.Null);
            });
        });
        await CancelDoAfters();
        await Server.WaitPost(() =>
        {
            Assert.That(HandSys.TryDrop(SPlayer, checkActionBlocker: false), Is.True);
        });

        // 2b. Instant in-hand toggle action now creates a stasis DoAfter bar first and completes after waiting.
        flashlightNet = await PlaceInHands("FlashlightLantern");
        sFlashlight = SEntMan.GetEntity(flashlightNet);
        await UseInHand();
        await RunTicks(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<Content.Shared.Light.Components.HandheldLightComponent>(sFlashlight).Activated, Is.False,
                "Flashlight must not toggle immediately while stasised.");
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
            Assert.That(ActiveDoAfters.Single().Args.Event, Is.TypeOf<DS14StasisDelayedActionDoAfterEvent>());
            Assert.That(ActiveDoAfters.Single().Args.Delay.TotalSeconds, Is.EqualTo(0.85).Within(0.05));
        });

        await AwaitDoAfters();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<Content.Shared.Light.Components.HandheldLightComponent>(sFlashlight).Activated, Is.True,
                "Flashlight should toggle once the stasis action DoAfter completes.");
        });

        // 2c. Self-equipping & self-unequipping zero-delay clothing (QuickEquip & inventory slot unequip) show a bar.
        hatNet = await PlaceInHands("ClothingHeadHatGreyFlatcap");
        sHat = SEntMan.GetEntity(hatNet);
        await UseInHand();
        await RunTicks(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(invSys.TryGetSlotEntity(SPlayer, "head", out _), Is.False,
                "Hat should wait for the stasis DoAfter bar before equipping.");
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
            Assert.That(ActiveDoAfters.Single().Args.Event, Is.TypeOf<DS14StasisDelayedActionDoAfterEvent>());
        });

        await AwaitDoAfters();

        await Server.WaitAssertion(() =>
        {
            Assert.That(invSys.TryGetSlotEntity(SPlayer, "head", out var wornHat) && wornHat == sHat, Is.True);
            Assert.That(ActiveDoAfters.Any(), Is.False);
        });

        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryUnequip(SPlayer, SPlayer, "head", out _, predicted: true, checkDoafter: true), Is.False);
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
            Assert.That(ActiveDoAfters.Single().Args.Event, Is.TypeOf<Content.Shared.Inventory.SlotUnequipDoAfterEvent>());
            Assert.That(ActiveDoAfters.Single().Args.Delay.TotalSeconds, Is.EqualTo(0.85).Within(0.05));
        });

        await AwaitDoAfters();

        await Server.WaitAssertion(() =>
        {
            Assert.That(invSys.TryGetSlotEntity(SPlayer, "head", out _), Is.False,
                "Hat should be unequipped after the stasis unequip DoAfter completes.");
        });

        // 2d. Clicking self with a held item (HandheldHealthAnalyzer) and pressing E (InteractionActivate) gate behind stasis DoAfters.
        var analyzerNet = await PlaceInHands("HandheldHealthAnalyzer", enableToggleable: false);
        var sAnalyzer = SEntMan.GetEntity(analyzerNet);

        await Server.WaitPost(() =>
        {
            // Pressing E (InteractionActivate) toggles ItemToggle behind a single stasis DoAfter bar.
            Assert.That(ItemToggleSys.IsActivated(sAnalyzer), Is.False);
            Assert.That(InteractSys.InteractionActivate(SPlayer, sAnalyzer), Is.True);
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
            Assert.That(ActiveDoAfters.Single().Args.Event, Is.TypeOf<DS14StasisDelayedActionDoAfterEvent>());
            Assert.That(ItemToggleSys.IsActivated(sAnalyzer), Is.False);
        });

        await AwaitDoAfters();

        await Server.WaitPost(() =>
        {
            Assert.That(ItemToggleSys.IsActivated(sAnalyzer), Is.True,
                "Activating held item should complete after the stasis DoAfter completes.");
            Assert.That(ActiveDoAfters.Any(), Is.False);

            // Clicking self with held item (InteractUsing) also gates behind a stasis DoAfter and blocks spam clicks.
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            Assert.That(InteractSys.InteractUsing(SPlayer, sAnalyzer, SPlayer, coords), Is.True);
            Assert.That(InteractSys.InteractUsing(SPlayer, sAnalyzer, SPlayer, coords), Is.True);
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
            Assert.That(ActiveDoAfters.Single().Args.Event, Is.TypeOf<DS14StasisDelayedActionDoAfterEvent>());
            Assert.That(SUiSys.IsUiOpen(sAnalyzer, Content.Shared.MedicalScanner.HealthAnalyzerUiKey.Key, SPlayer), Is.False);
        });

        await AwaitDoAfters();

        await Server.WaitPost(() =>
        {
            Assert.That(SUiSys.IsUiOpen(sAnalyzer, Content.Shared.MedicalScanner.HealthAnalyzerUiKey.Key, SPlayer), Is.True,
                "Self-scan via InteractUsing should complete after the stasis DoAfter bar finishes.");
            SUiSys.CloseUi(sAnalyzer, Content.Shared.MedicalScanner.HealthAnalyzerUiKey.Key, SPlayer);
            Assert.That(ActiveDoAfters.Any(), Is.False);
        });

        // 2e. Physical hotbar actions (e.g. toggling RIG flashlight module) are also gated by a stasis action bar.
        EntityUid flashlightAction = default;
        EntityUid flashlightMod = default;
        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryEquip(SPlayer, SPlayer, sRig, "back", force: true), Is.True);
            var modSuit = SEntMan.GetComponent<ModSuitComponent>(sRig);
            foreach (var mod in modSuit.ModulesContainer.ContainedEntities)
            {
                if (SEntMan.GetComponent<MetaDataComponent>(mod).EntityPrototype?.ID == "DS14RigModuleFlashlight")
                {
                    flashlightMod = mod;
                    break;
                }
            }

            Assert.That(flashlightMod, Is.Not.EqualTo(default(EntityUid)));
            Assert.That(modSuitSys.TryToggleActivation((sRig, modSuit), SPlayer), Is.True);
        });
        await RunTicks(12);

        await Server.WaitPost(() =>
        {
            var actionsComp = SEntMan.GetComponent<Content.Shared.Actions.Components.ActionsComponent>(SPlayer);
            foreach (var act in actionsComp.Actions)
            {
                if (SEntMan.GetComponent<Content.Shared.Actions.Components.ActionComponent>(act).Container == flashlightMod)
                {
                    flashlightAction = act;
                    break;
                }
            }

            Assert.That(flashlightAction, Is.Not.EqualTo(default(EntityUid)));
        });

        var flashlightActionNet = SEntMan.GetNetEntity(flashlightAction);
        await Client.WaitPost(() =>
        {
            CEntMan.EntityNetManager.SendSystemNetworkMessage(new Content.Shared.Actions.RequestPerformActionEvent(flashlightActionNet));
        });
        await RunTicks(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<Content.Goobstation.Shared.ModSuits.Components.ModModuleComponent>(flashlightMod).Active, Is.False);
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
            Assert.That(ActiveDoAfters.Single().Args.Event, Is.TypeOf<Content.Shared.Actions.Events.InstantActionDoAfterEvent>());
        });

        await AwaitDoAfters();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<Content.Goobstation.Shared.ModSuits.Components.ModModuleComponent>(flashlightMod).Active, Is.True);
        });

        // 3. Clearing stasis restores immediate interactions with zero DoAfter bars.
        await Server.WaitPost(() =>
        {
            SEntMan.RemoveComponent<DS14StasisedComponent>(SPlayer);
        });
        flashlightNet = await PlaceInHands("FlashlightLantern", enableToggleable: false);
        sFlashlight = SEntMan.GetEntity(flashlightNet);
        await UseInHand();
        await RunTicks(3);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<Content.Shared.Light.Components.HandheldLightComponent>(sFlashlight).Activated, Is.True);
                Assert.That(ActiveDoAfters.Any(), Is.False);
            });
        });
    }

    [Test]
    public async Task TestRigActionToggleBackgroundsAnd360LocatorBeamTargetFade()
    {
        var invSys = Server.System<InventorySystem>();
        var modSuitSys = Server.System<ModSuitSystem>();
        var damageSys = Server.System<DamageableSystem>();
        var thresholdSys = Server.System<MobThresholdSystem>();
        var xformSys = Server.System<SharedTransformSystem>();

        var sRig = await SpawnEntity(CivilianRigTests.SlimRigProto, SEntMan.GetCoordinates(PlayerCoords));
        var sCorpse = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(3f, 4f)));
        var sCorpseRig = await SpawnEntity(CivilianRigTests.SlimRigProto, SEntMan.GetCoordinates(PlayerCoords));
        var sAliveBystander = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(2f, 0f)));
        var sAliveRig = await SpawnEntity(CivilianRigTests.SlimRigProto, SEntMan.GetCoordinates(PlayerCoords));

        EntityUid kinesisMod = default;
        EntityUid locatorMod = default;

        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryEquip(SPlayer, sRig, "back", force: true), Is.True);
            Assert.That(invSys.TryEquip(sCorpse, sCorpseRig, "back", force: true), Is.True);
            Assert.That(invSys.TryEquip(sAliveBystander, sAliveRig, "back", force: true), Is.True);

            Assert.That(thresholdSys.TryGetThresholdForState(sCorpse, MobState.Critical, out var critThreshold), Is.True);
            Assert.That(thresholdSys.TryGetThresholdForState(sCorpse, MobState.Dead, out var deadThreshold), Is.True);
            var blunt = ProtoMan.Index(CivilianRigTests.BluntDamageType);
            var halfLethal = deadThreshold!.Value / 2 + FixedPoint2.New(15);
            Assert.That(damageSys.TryChangeDamage(sCorpse, new DamageSpecifier(blunt, halfLethal),
                ignoreResistances: true, targetPart: TargetBodyPart.Chest), Is.True);
            Assert.That(damageSys.TryChangeDamage(sCorpse, new DamageSpecifier(blunt, halfLethal),
                ignoreResistances: true, targetPart: TargetBodyPart.Groin), Is.True);
            Assert.That(SEntMan.GetComponent<MobStateComponent>(sCorpse).CurrentState, Is.EqualTo(MobState.Dead));

            var modSuit = SEntMan.GetComponent<ModSuitComponent>(sRig);
            foreach (var mod in modSuit.ModulesContainer.ContainedEntities)
            {
                var id = SEntMan.GetComponent<MetaDataComponent>(mod).EntityPrototype?.ID;
                if (id == "DS14RigModuleKinesis")
                    kinesisMod = mod;
                else if (id == "DS14RigModuleLocator")
                    locatorMod = mod;
            }

            Assert.That(modSuitSys.TryToggleActivation((sRig, modSuit), SPlayer), Is.True);
        });
        await RunTicks(12);

        // Verify RIG power and module toggle actions expose BackgroundOn and reflect Toggled state.
        await Server.WaitAssertion(() =>
        {
            var modSuit = SEntMan.GetComponent<ModSuitComponent>(sRig);
            var activateAction = SEntMan.GetComponent<ActionComponent>(modSuit.ActivateActionEntity!.Value);
            var kinesisAction = SEntMan.GetComponent<ActionComponent>(SEntMan.GetComponent<ModModuleComponent>(kinesisMod).ActionEntity!.Value);
            var locatorAction = SEntMan.GetComponent<ActionComponent>(SEntMan.GetComponent<ModModuleComponent>(locatorMod).ActionEntity!.Value);

            Assert.Multiple(() =>
            {
                Assert.That(activateAction.Toggled, Is.True);
                Assert.That(activateAction.BackgroundOn, Is.Not.Null);
                Assert.That(kinesisAction.BackgroundOn, Is.Not.Null);
                Assert.That(locatorAction.BackgroundOn, Is.Not.Null);
                Assert.That(kinesisAction.Toggled, Is.False);
            });

            Assert.That(modSuitSys.TryUseModule(kinesisMod, SPlayer), Is.True);
            Assert.That(kinesisAction.Toggled, Is.True);
            Assert.That(modSuitSys.TryUseModule(kinesisMod, SPlayer), Is.True);
            Assert.That(kinesisAction.Toggled, Is.False);
        });

        // Ping locator: dead corpse priority should beat closer healthy bystander,
        // spawning 360-rotated arrow + beam segments + target diamond directly on corpse.
        NetEntity arrowNet = default;
        NetEntity targetNet = default;
        List<NetEntity> beamNets = new();

        await Server.WaitPost(() =>
        {
            Assert.That(modSuitSys.TryUseModule(locatorMod, SPlayer), Is.True);

            var locatorAction = SEntMan.GetComponent<ActionComponent>(SEntMan.GetComponent<ModModuleComponent>(locatorMod).ActionEntity!.Value);
            Assert.That(locatorAction.Toggled, Is.True);

            var playerPos = xformSys.GetMapCoordinates(SPlayer).Position;
            var corpsePos = xformSys.GetMapCoordinates(sCorpse).Position;
            var expectedAngle = (corpsePos - playerPos).ToWorldAngle();

            EntityUid arrowUid = default;
            EntityUid targetUid = default;
            var beams = new List<EntityUid>();

            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out _))
            {
                switch (meta.EntityPrototype?.ID)
                {
                    case "DS14LocatorArrow":
                        arrowUid = uid;
                        break;
                    case "DS14LocatorBeam":
                        beams.Add(uid);
                        break;
                    case "DS14LocatorTarget":
                        targetUid = uid;
                        break;
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(arrowUid, Is.Not.EqualTo(default(EntityUid)));
                Assert.That(targetUid, Is.Not.EqualTo(default(EntityUid)));
                Assert.That(beams.Count, Is.GreaterThanOrEqualTo(3));

                var arrowRot = xformSys.GetWorldRotation(arrowUid);
                Assert.That((arrowRot - expectedAngle).Theta, Is.EqualTo(0.0).Within(0.03),
                    "Locator arrow should point at exact 360-degree bearing toward the corpse rather than snapping to 4 cardinal directions.");

                var beamRot = xformSys.GetWorldRotation(beams[0]);
                Assert.That((beamRot - expectedAngle).Theta, Is.EqualTo(0.0).Within(0.03));

                var targetPos = xformSys.GetMapCoordinates(targetUid).Position;
                Assert.That((targetPos - corpsePos).Length(), Is.LessThan(0.05f),
                    "Locator target marker should be placed directly on the dead corpse.");
            });

            arrowNet = SEntMan.GetNetEntity(arrowUid);
            targetNet = SEntMan.GetNetEntity(targetUid);
            beamNets = beams.Select(b => SEntMan.GetNetEntity(b)).ToList();
        });

        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var cArrow = CEntMan.GetEntity(arrowNet);
            var cTarget = CEntMan.GetEntity(targetNet);
            var cBeam = CEntMan.GetEntity(beamNets[0]);

            Assert.Multiple(() =>
            {
                Assert.That(CEntMan.GetComponent<SpriteComponent>(cArrow).NoRotation, Is.False);
                Assert.That(CEntMan.GetComponent<SpriteComponent>(cBeam).NoRotation, Is.False);
                Assert.That(CEntMan.GetComponent<SpriteComponent>(cArrow).Color.A, Is.EqualTo(1f).Within(0.01f));
                Assert.That(CEntMan.GetComponent<SpriteComponent>(cTarget).Color.A, Is.EqualTo(1f).Within(0.01f));
            });
        });

        // Advance past the 1.5s hold duration into the 1.0s smooth fade-out phase.
        await RunTicks(55);

        await Server.WaitAssertion(() =>
        {
            var sArrow = SEntMan.GetEntity(arrowNet);
            var sTarget = SEntMan.GetEntity(targetNet);
            var sBeam = SEntMan.GetEntity(beamNets[0]);

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<FadingTimedDespawnComponent>(sArrow).FadeOutStarted, Is.True);
                Assert.That(SEntMan.GetComponent<FadingTimedDespawnComponent>(sBeam).FadeOutStarted, Is.True);
                Assert.That(SEntMan.GetComponent<FadingTimedDespawnComponent>(sTarget).FadeOutStarted, Is.True);
            });
        });

        await Client.WaitAssertion(() =>
        {
            var cArrow = CEntMan.GetEntity(arrowNet);
            var cTarget = CEntMan.GetEntity(targetNet);
            Assert.Multiple(() =>
            {
                Assert.That(CEntMan.GetComponent<SpriteComponent>(cArrow).Color.A, Is.LessThan(0.95f));
                Assert.That(CEntMan.GetComponent<SpriteComponent>(cTarget).Color.A, Is.LessThan(0.95f));
            });
        });

        // Advance past the end of fade-out (total 2.5s) and verify clean despawn + action highlight reset.
        await RunTicks(40);

        await Server.WaitAssertion(() =>
        {
            var remaining = 0;
            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID is "DS14LocatorArrow" or "DS14LocatorBeam" or "DS14LocatorTarget")
                    remaining++;
            }

            var locatorAction = SEntMan.GetComponent<ActionComponent>(SEntMan.GetComponent<ModModuleComponent>(locatorMod).ActionEntity!.Value);
            Assert.Multiple(() =>
            {
                Assert.That(remaining, Is.EqualTo(0));
                Assert.That(locatorAction.Toggled, Is.False);
            });
        });
    }

    [Test]
    public async Task TestRigStasisDetonatesAtTargetedFloorPoint()
    {
        var invSys = Server.System<InventorySystem>();
        var modSuitSys = Server.System<ModSuitSystem>();
        var xformSys = Server.System<SharedTransformSystem>();

        var sRig = await SpawnEntity(CivilianRigTests.ArmoredRigProto, SEntMan.GetCoordinates(PlayerCoords));
        var floorTargetCoords = SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(3f, 3f));
        // Offset dummy to the side of the floor target (0.8m away -> inside 1.35m burst, off the direct flight ray).
        var sDummy = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(3.8f, 3f)));

        EntityUid stasisMod = default;
        Vector2 targetWorldPos = default;

        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryEquip(SPlayer, sRig, "back", force: true), Is.True);
            var modSuit = SEntMan.GetComponent<ModSuitComponent>(sRig);
            foreach (var mod in modSuit.ModulesContainer.ContainedEntities)
            {
                if (SEntMan.GetComponent<MetaDataComponent>(mod).EntityPrototype?.ID == "DS14RigModuleStasis")
                {
                    stasisMod = mod;
                    break;
                }
            }

            Assert.That(stasisMod, Is.Not.EqualTo(default(EntityUid)));
            Assert.That(modSuitSys.TryToggleActivation((sRig, modSuit), SPlayer), Is.True);
            targetWorldPos = xformSys.ToMapCoordinates(floorTargetCoords).Position;
        });
        await RunTicks(12);

        await Server.WaitPost(() =>
        {
            var ev = new DS14RigStasisActionEvent
            {
                Performer = SPlayer,
                Target = floorTargetCoords,
            };
            SEntMan.EventBus.RaiseLocalEvent(stasisMod, ev);
            Assert.That(ev.Handled, Is.True);
        });

        // Travel ~4.24m at 14m/s (~0.30s = ~10 ticks); run 16 ticks so impact effect is still alive (<0.35s after impact).
        await RunTicks(16);

        await Server.WaitAssertion(() =>
        {
            EntityUid impactUid = default;
            var activeBolts = 0;
            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID == "DS14StasisImpactEffect")
                    impactUid = uid;
                else if (meta.EntityPrototype?.ID == "DS14StasisBolt")
                    activeBolts++;
            }

            Assert.Multiple(() =>
            {
                Assert.That(activeBolts, Is.EqualTo(0), "Stasis bolt should detonate upon reaching the clicked floor coordinate.");
                Assert.That(impactUid, Is.Not.EqualTo(default(EntityUid)));
                Assert.That((xformSys.GetMapCoordinates(impactUid).Position - targetWorldPos).Length(), Is.LessThan(0.15f),
                    "Stasis impact burst should spawn at the clicked floor coordinate.");
                Assert.That(SEntMan.HasComponent<DS14StasisedComponent>(sDummy), Is.True,
                    "Floor detonation AoE should stasis nearby targets even when no obstacle blocked the bolt.");
            });
        });
    }

    [Test]
    public async Task TestRigKinesisVisualSpritesAndHoldState()
    {
        var invSys = Server.System<InventorySystem>();
        var modSuitSys = Server.System<ModSuitSystem>();
        var cSpriteSys = Client.System<SpriteSystem>();
        var overlayMan = Client.ResolveDependency<IOverlayManager>();

        var sRig = await SpawnEntity(CivilianRigTests.SlimRigProto, SEntMan.GetCoordinates(PlayerCoords));
        var targetCoords = SEntMan.GetCoordinates(TargetCoords);
        var sTarget = await SpawnEntity("Crowbar", targetCoords);
        var sArmorMod = await SpawnEntity("DS14RigModuleArmorBooster", SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(0f, 1f)));

        EntityUid kinesisMod = default;
        NetEntity kinesisNet = default;
        NetEntity armorNet = default;
        NetEntity targetNet = default;
        NetCoordinates targetNetCoords = default;

        await Server.WaitPost(() =>
        {
            Assert.That(invSys.TryEquip(SPlayer, sRig, "back", force: true), Is.True);
            var modSuit = SEntMan.GetComponent<ModSuitComponent>(sRig);
            foreach (var mod in modSuit.ModulesContainer.ContainedEntities)
            {
                if (SEntMan.GetComponent<MetaDataComponent>(mod).EntityPrototype?.ID == "DS14RigModuleKinesis")
                {
                    kinesisMod = mod;
                    break;
                }
            }

            Assert.That(kinesisMod, Is.Not.EqualTo(default(EntityUid)));
            Assert.That(modSuitSys.TryToggleActivation((sRig, modSuit), SPlayer), Is.True);
            kinesisNet = SEntMan.GetNetEntity(kinesisMod);
            armorNet = SEntMan.GetNetEntity(sArmorMod);
            targetNet = SEntMan.GetNetEntity(sTarget);
            targetNetCoords = SEntMan.GetNetCoordinates(targetCoords);
        });
        await RunTicks(12);

        await Server.WaitPost(() =>
        {
            Assert.That(modSuitSys.TryUseModule(kinesisMod, SPlayer), Is.True);
        });
        await RunTicks(2);

        await Client.WaitPost(() =>
        {
            CEntMan.EntityNetManager.SendSystemNetworkMessage(new ModKinesisGrabEvent
            {
                Target = targetNet,
                Cursor = targetNetCoords,
            });
        });
        await RunTicks(8);

        await Server.WaitAssertion(() =>
        {
            var sKinesisComp = SEntMan.GetComponent<ModKinesisModuleComponent>(kinesisMod);
            Assert.Multiple(() =>
            {
                Assert.That(sKinesisComp.User, Is.EqualTo(SPlayer));
                Assert.That(sKinesisComp.Held, Is.EqualTo(sTarget));
                Assert.That(SEntMan.HasComponent<ModKinesisHeldComponent>(sTarget), Is.True);
            });
        });

        await Client.WaitAssertion(() =>
        {
            Assert.That(overlayMan.HasOverlay<ModKinesisBeamOverlay>(), Is.True,
                "ModKinesisBeamOverlay should be registered on client.");

            var cKinesisMod = CEntMan.GetEntity(kinesisNet);
            var cTarget = CEntMan.GetEntity(targetNet);
            var cArmorMod = CEntMan.GetEntity(armorNet);

            var kinesisComp = CEntMan.GetComponent<ModKinesisModuleComponent>(cKinesisMod);
            var kinesisProto = CEntMan.GetComponent<MetaDataComponent>(cKinesisMod).EntityPrototype!;
            var armorProto = CEntMan.GetComponent<MetaDataComponent>(cArmorMod).EntityPrototype!;

            var beamTex = cSpriteSys.GetFrame(kinesisComp.BeamSprite!, TimeSpan.Zero);
            var gripTex = cSpriteSys.Frame0(kinesisComp.GripSprite!);

            Assert.Multiple(() =>
            {
                Assert.That(kinesisComp.BeamSprite, Is.Not.Null);
                Assert.That(kinesisComp.GripSprite, Is.Not.Null);
                Assert.That(beamTex, Is.Not.Null);
                Assert.That(gripTex, Is.Not.Null);
                Assert.That(beamTex.Size, Is.EqualTo(new Vector2i(32, 32)));
                Assert.That(gripTex.Size, Is.EqualTo(new Vector2i(32, 32)));
                Assert.That(cSpriteSys.Frame0(kinesisProto), Is.Not.Null);
                Assert.That(cSpriteSys.Frame0(armorProto), Is.Not.Null);
                Assert.That(kinesisComp.User, Is.EqualTo(CPlayer));
                Assert.That(kinesisComp.Held, Is.EqualTo(cTarget));
                Assert.That(CEntMan.HasComponent<ModKinesisHeldComponent>(cTarget), Is.True);
            });
        });

        await Client.WaitPost(() =>
        {
            CEntMan.EntityNetManager.SendSystemNetworkMessage(new ModKinesisReleaseEvent());
        });
        await RunTicks(8);

        await Client.WaitAssertion(() =>
        {
            var cKinesisMod = CEntMan.GetEntity(kinesisNet);
            var cTarget = CEntMan.GetEntity(targetNet);
            var kinesisComp = CEntMan.GetComponent<ModKinesisModuleComponent>(cKinesisMod);

            Assert.Multiple(() =>
            {
                Assert.That(kinesisComp.Held, Is.Null);
                Assert.That(CEntMan.HasComponent<ModKinesisHeldComponent>(cTarget), Is.False);
            });
        });
    }
}
