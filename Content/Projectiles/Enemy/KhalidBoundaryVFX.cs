using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Bosses.SuperHardMode;

namespace tsorcRevamp.Content.Projectiles.Enemy
{
    class KhalidBoundaryVFX : ModProjectile
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        int OwnerIndex => (int)Projectile.ai[0];

        public override void SetDefaults()
        {
            // Match the full exterior draw canvas so Terraria does not cull the projectile while
            // the camera is near or beyond the arena edge.
            Projectile.width = 5600;
            Projectile.height = 5600;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 2;
            Projectile.netImportant = true;
        }

        public override bool? CanDamage() => false;

        public override void AI()
        {
            if (OwnerIndex < 0 || OwnerIndex >= Main.maxNPCs
                || !Main.npc[OwnerIndex].active
                || Main.npc[OwnerIndex].ModNPC is not Khalid khalid)
            {
                Projectile.Kill();
                return;
            }

            Projectile.Center = khalid.RingCenter;
            Projectile.timeLeft = 2;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (OwnerIndex < 0 || OwnerIndex >= Main.maxNPCs
                || !Main.npc[OwnerIndex].active
                || Main.npc[OwnerIndex].ModNPC is not Khalid khalid)
            {
                return false;
            }

            KhalidVFX.DrawBoundary(khalid.RingCenter, khalid.EffectiveRingRadius,
                khalid.RingBandHalfWidthPixels, 1f, warning: false);

            if (khalid.RingCollapseWarningActive)
            {
                KhalidVFX.DrawBoundary(khalid.RingCenter, khalid.RingCollapseWarningRadius,
                    khalid.RingBandHalfWidthPixels, 0.32f, warning: true);
            }

            return false;
        }
    }
}
