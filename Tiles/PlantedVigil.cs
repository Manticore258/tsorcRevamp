using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.Drawing;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Weapons.Melee.Broadswords;

namespace tsorcRevamp.Tiles
{
    /// <summary>
    /// Khalid's sword, left standing in his filled grave by The Last Pallbearer. A single tile, so the world saves and syncs
    /// it like any other. Nothing can break it.
    /// </summary>
    public class PlantedVigil : ModTile
    {
        // Taken from the 96px item sprite: the grip near one corner, the point in the other, 119px apart.
        private static readonly Vector2 SpriteGrip = new Vector2(11f, 85f);
        private const float DrawScale = 0.85f;
        internal const float GripToPoint = 119f * DrawScale;

        // How much of the blade is under the ground, in pixels.
        internal const float BuriedDepth = 22f;

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(Vigil));

        public override void SetStaticDefaults()
        {
            Main.tileFrameImportant[Type] = true;
            Main.tileNoAttach[Type] = true;
            Main.tileLavaDeath[Type] = false;
            Main.tileWaterDeath[Type] = false;
            TileID.Sets.PreventsTileRemovalIfOnTopOfIt[Type] = true;
            TileID.Sets.PreventsTileReplaceIfOnTopOfIt[Type] = true;
            MinPick = int.MaxValue;
            AddMapEntry(new Color(88, 140, 190), ModContent.GetInstance<Vigil>().DisplayName);
        }

        public override bool CanKillTile(int i, int j, ref bool blockDamaged)
        {
            return false;
        }

        public override bool CanExplode(int i, int j)
        {
            return false;
        }

        // The sword is far taller than its tile, so it draws in the pass made for that, over its neighbours. The ground
        // draws after it and hides the buried point.
        public override bool PreDraw(int i, int j, SpriteBatch spriteBatch)
        {
            Main.instance.TilesRenderer.AddSpecialPoint(i, j, TileDrawing.TileCounterType.CustomNonSolid);
            return false;
        }

        public override void SpecialDraw(int i, int j, SpriteBatch spriteBatch)
        {
            Vector2 groundPoint = new Vector2(i * 16f + 8f, (j + 1) * 16f);
            Vector2 grip = groundPoint + new Vector2(0f, BuriedDepth - GripToPoint);
            DrawSword(spriteBatch, grip, MathHelper.PiOver2, Lighting.GetColor(i, j - 2));
        }

        /// <summary>Khalid's sword held at a world point. The angle is where the blade points: 0 is right, PiOver2 is down.</summary>
        internal static void DrawSword(SpriteBatch spriteBatch, Vector2 grip, float bladeAngle, Color color)
        {
            // The sprite's blade points up and right, 45 degrees off a rotation of zero.
            Main.instance.LoadItem(ModContent.ItemType<Vigil>());
            Texture2D swordTexture = TextureAssets.Item[ModContent.ItemType<Vigil>()].Value;
            spriteBatch.Draw(swordTexture, grip - Main.screenPosition, null, color, bladeAngle + MathHelper.PiOver4, SpriteGrip, DrawScale, SpriteEffects.None, 0f);
        }
    }
}
