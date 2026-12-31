using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol.Buffs;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol.Sounds.CenterOfTheUniverse;
using tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol.Sounds.InterstellarVessel;

namespace tsorcRevamp.Content.Items.Weapons.Summon.Runeterra.AurelionSol.Bases;

public class RuneterraGauntletPlayer : ModPlayer
{
    public int RuneterraMinionHitSoundCooldown = 0;
    public bool Turboboost = false;
    public int MinimumMinionCircleRadius = 150;
    public int MaximumMinionCircleRadius = 500;
    public float MinionCircleRadius = 150;
    public const float MinionCircleResizeSpeed = 3f; // px per tick, about 2 seconds from smallest to largest
    public int CenterOfTheUniverseStardustCount = 0;
    
    // True while a summon weapon is held, a gauntlet that can boost is carried, and its minions are out.
    public bool CanUseTurboboost()
    {
        bool carryingGauntlet = Player.HasItem(ModContent.ItemType<InterstellarVesselGauntlet>()) || Player.HasItem(ModContent.ItemType<CenterOfTheUniverse>());
        bool holdingSummonWeapon = Player.HeldItem.DamageType == DamageClass.SummonMeleeSpeed || Player.HeldItem.DamageType == DamageClass.Summon;
        bool minionsOut = Player.HasBuff(ModContent.BuffType<InterstellarCommander>()) || Player.HasBuff(ModContent.BuffType<CenterOfTheUniverseBuff>());
        return carryingGauntlet && holdingSummonWeapon && minionsOut;
    }

    public override void ProcessTriggers(TriggersSet triggersSet)
    {
        if (tsorcRevamp.specialAbility.JustReleased && !Player.dead)
        {
                bool canUseTurboboost = CanUseTurboboost();
                bool hasBoost = Player.HasBuff(ModContent.BuffType<Turboboost>())
                                          || Player.HasBuff(ModContent.BuffType<TurboboostUniversal>());
                bool hasCooldown = Player.HasBuff(ModContent.BuffType<TurboboostCooldown>())
                                   || Player.HasBuff(ModContent.BuffType<TurboboostUniversalCooldown>());
                
                if (canUseTurboboost && !hasBoost && !hasCooldown)
                {
                    bool hasCenterOfTheUniverse = Player.HasBuff(ModContent.BuffType<CenterOfTheUniverseBuff>());
                    
                    if (!hasCenterOfTheUniverse)
                    {
                        Player.AddBuff(ModContent.BuffType<Turboboost>(), RuneterraGauntlets.BoostDuration * 60);
                        SoundEngine.PlaySound(new SoundStyle(UsefulFunctions.RefactorableFilepath(typeof(InterstellarVesselSound)) + "_BoostActivation") with { Volume = InterstellarVesselGauntlet.SoundVolume });
                    }

                    if (hasCenterOfTheUniverse)
                    {
                        Player.AddBuff(ModContent.BuffType<TurboboostUniversal>(), RuneterraGauntlets.BoostDuration * 60);
                        SoundEngine.PlaySound(new SoundStyle(UsefulFunctions.RefactorableFilepath(typeof(CenterOfTheUniverseSound)) + "_BoostActivation") with { Volume = CenterOfTheUniverse.SoundVolume });
                    }
                }
                else if (canUseTurboboost && hasBoost)
                {
                    bool hasCenterOfTheUniverse = Player.HasBuff(ModContent.BuffType<CenterOfTheUniverseBuff>());
                    
                    if (!hasCenterOfTheUniverse)
                    {
                        int buffIndex = Player.FindBuffIndex(ModContent.BuffType<Turboboost>());
                        Content.Items.Weapons.Summon.Runeterra.AurelionSol.Buffs.Turboboost.OnRemoval(buffIndex, Player);
                        Player.DelBuff(buffIndex);
                    }

                    if (hasCenterOfTheUniverse)
                    {
                        int buffIndex = Player.FindBuffIndex(ModContent.BuffType<TurboboostUniversal>());
                        TurboboostUniversal.OnRemoval(buffIndex, Player);
                        Player.DelBuff(buffIndex);
                    }
                }
        }


        // The circle's radius follows the cursor's distance while one of the three gauntlets is held, and stays put with
        // any other weapon. Only the owner has a cursor; RuneterraCirclingProjectiles sends the result to everyone else.
        int heldType = Player.HeldItem.type;
        bool holdingGauntlet = heldType == ModContent.ItemType<ScorchingPoint>()
            || heldType == ModContent.ItemType<InterstellarVesselGauntlet>()
            || heldType == ModContent.ItemType<CenterOfTheUniverse>();
        bool cursorInMenu = Main.playerInventory || Player.mouseInterface;
        if (holdingGauntlet && !cursorInMenu && !Player.dead)
        {
            float cursorDistance = Player.Center.Distance(Main.MouseWorld);
            float targetRadius = MathHelper.Clamp(cursorDistance, MinimumMinionCircleRadius, MaximumMinionCircleRadius);
            float radiusChange = MathHelper.Clamp(targetRadius - MinionCircleRadius, -MinionCircleResizeSpeed, MinionCircleResizeSpeed);
            MinionCircleRadius += radiusChange;
        }
    }
}
