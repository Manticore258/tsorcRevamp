using Terraria;
using Terraria.ModLoader;

namespace tsorcRevamp.Buffs.Armor
{
    [LegacyName("ArtoriasAbysswalkerPoise")]
    public class KhalidAbysswalkerPoise : ModBuff
    {
        public override void SetStaticDefaults()
        {
            Main.buffNoTimeDisplay[Type] = false;
        }
    }
}