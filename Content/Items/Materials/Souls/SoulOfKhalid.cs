using Terraria.ModLoader;
using Terraria;

namespace tsorcRevamp.Content.Items.Materials.Souls;

[LegacyName("SoulOfArtorias")]
public class SoulOfKhalid : Soul
{
    public override void PostUpdate()
    {
        Lighting.AddLight(Item.Center, 0.9f, 0.9f, 0.9f);
    }

}