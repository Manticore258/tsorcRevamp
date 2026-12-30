using Terraria;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Armor.Enemy;

namespace tsorcRevamp.Buffs.Armor
{
    /// <summary>Display only: LastRiteSpellbladePlayer owns the stack count and its timer.</summary>
    [LegacyName("OrnsteinStatic")]
    public class LastRiteStatic : ModBuff
    {
        public override void SetStaticDefaults()
        {
            Main.buffNoSave[Type] = true;
        }

        public override void ModifyBuffText(ref string buffName, ref string tip, ref int rare)
        {
            int stacks = Main.LocalPlayer.GetModPlayer<LastRiteSpellbladePlayer>().StaticStacks;
            float magicBonus = stacks * LastRiteBody.MagicDamagePerStatic;
            tip = Description.Format(stacks, magicBonus);
        }
    }

    /// <summary>Display only: LastRiteSpellbladePlayer owns the Charged Edge timer.</summary>
    [LegacyName("OrnsteinChargedEdge")]
    public class LastRiteChargedEdge : ModBuff
    {
        public override void SetStaticDefaults()
        {
            Main.buffNoSave[Type] = true;
        }
    }
}
