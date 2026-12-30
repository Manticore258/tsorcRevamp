using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using tsorcRevamp.Content.Items.BossItems;
using tsorcRevamp.Content.Items.Materials.Souls.DarkSoul;
using tsorcRevamp.NPCs.Bosses.SuperHardMode;
using tsorcRevamp.NPCs.Special;
using tsorcRevamp.Systems;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.UI
{
    /// <summary>
    /// The choice the Ember of the First Dawn brings up, and what each answer does. The menu is local to the player who
    /// opened it. The server accepts the first valid answer for the whole world, then tells everyone.
    /// </summary>
    public class UndyingSunChoice : ModSystem
    {
        internal enum Page : byte
        {
            Choose,
            ConfirmFinish,
            ConfirmLetGo,
        }

        internal enum Ending : byte
        {
            FirstDawn,
            LastPallbearer,
        }

        // Every page ignores input for this long, so a double click can't answer the page behind it.
        private const int TicksBeforeInput = 45;

        private static UserInterface choiceInterface;
        private static int openTicks;

        // Stays false until the mouse or A is let go: the press that used the Ember must not also press a button.
        private static bool acceptsInput;

        internal static bool Visible => choiceInterface?.CurrentState != null;

        public override void Load()
        {
            if (!Main.dedServ)
            {
                choiceInterface = new UserInterface();
            }
        }

        public override void Unload()
        {
            choiceInterface = null;
        }

        public override void OnWorldUnload()
        {
            choiceInterface?.SetState(null);
        }

        /// <summary>Whether this world's choice is still open and nothing is in the way of it. Reads synced values only.</summary>
        internal static bool CanChoose(Player player)
        {
            bool zahirSlain = tsorcRevampWorld.BossDefeated(ModContent.NPCType<Gwyn>());
            bool alreadyChosen = tsorcRevampWorld.UndyingSunGone || PrimordialWorldSystem.Conversion != PrimordialWorldSystem.ConversionState.None;
            bool sceneRunning = PrimordialWorldSystem.SceneRunning || CutsceneSystem.IsActive;
            return zahirSlain && !alreadyChosen && !sceneRunning && !tsorcRevampWorld.BossAlive && !player.dead;
        }

        internal static void Open()
        {
            // Worlds that entered the age before it changed the land have already chosen, and only need to confirm it.
            Page firstPage = Page.Choose;
            if (tsorcRevampWorld.PrimordialAge)
            {
                firstPage = Page.ConfirmFinish;
            }

            Main.playerInventory = false;
            ShowPage(firstPage);
        }

        internal static void ShowPage(Page page)
        {
            // A new window each time, so it is built in the current language.
            openTicks = 0;
            acceptsInput = false;
            choiceInterface.SetState(new UndyingSunChoiceUIState(page));
            SoundEngine.PlaySound(SoundID.MenuOpen);
        }

        internal static void Close()
        {
            choiceInterface.SetState(null);
            SoundEngine.PlaySound(SoundID.MenuClose);
        }

        internal static void AddGamepadButtons(List<Rectangle> buttons)
        {
            ((UndyingSunChoiceUIState)choiceInterface.CurrentState).AddGamepadButtons(buttons);
        }

        public override void UpdateUI(GameTime gameTime)
        {
            if (!Visible)
            {
                return;
            }

            bool interrupted = Main.gameMenu || Main.playerInventory || Main.mapFullscreen || Main.ingameOptionsWindow || Main.inFancyUI
                || CreditsRoll.IsQueuedOrShowing || !CanChoose(Main.LocalPlayer);
            if (interrupted)
            {
                Close();
                return;
            }

            openTicks++;
            if (openTicks >= TicksBeforeInput && !Main.mouseLeft)
            {
                acceptsInput = true;
            }

            if (acceptsInput)
            {
                choiceInterface.Update(gameTime);
            }
            else
            {
                Main.LocalPlayer.mouseInterface = true;
            }
        }

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            int mouseTextIndex = layers.FindIndex(layer => layer.Name.Equals("Vanilla: Mouse Text"));
            if (!Visible || mouseTextIndex == -1)
            {
                return;
            }

            layers.Insert(mouseTextIndex, new LegacyGameInterfaceLayer(
                "tsorcRevamp: Undying Sun Choice",
                delegate
                {
                    choiceInterface.Draw(Main.spriteBatch, new GameTime());
                    return true;
                },
                InterfaceScaleType.UI)
            );
        }

        /// <summary>The confirmed answer. A multiplayer client asks the server, and pays only once it has agreed.</summary>
        internal static void Answer(Ending ending)
        {
            Close();
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                ModPacket packet = ModContent.GetInstance<tsorcRevamp>().GetPacket();
                packet.Write(tsorcPacketID.UseEmberOfTheFirstDawn);
                packet.Write((byte)ending);
                packet.Send();
                return;
            }

            Resolve(Main.LocalPlayer, ending);
        }

        /// <summary>To the server: a player's answer. To clients: the answer that was accepted, and who gave it.</summary>
        internal static void ReceivePacket(BinaryReader reader, int whoAmI)
        {
            Ending ending = (Ending)reader.ReadByte();
            if (Main.netMode == NetmodeID.Server)
            {
                Resolve(Main.player[whoAmI], ending);
                return;
            }

            int chooser = reader.ReadByte();
            ApplyAccepted(ending, chooser);
        }

        /// <summary>Server or single player. The first valid answer changes the world; any later one is ignored.</summary>
        private static void Resolve(Player player, Ending ending)
        {
            bool holdsEmber = player.HasItem(ModContent.ItemType<EmberOfTheFirstDawn>());
            if (!player.active || !holdsEmber || !CanChoose(player))
            {
                return;
            }

            if (ending == Ending.FirstDawn)
            {
                PrimordialWorldSystem.RequestTransformation(player);
                if (PrimordialWorldSystem.Conversion == PrimordialWorldSystem.ConversionState.None)
                {
                    return;
                }
            }
            else
            {
                if (tsorcRevampWorld.PrimordialAge)
                {
                    return;
                }

                tsorcRevampWorld.UndyingSunGone = true;
                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.WorldData);
                }
            }

            if (Main.netMode == NetmodeID.Server)
            {
                ModPacket packet = ModContent.GetInstance<tsorcRevamp>().GetPacket();
                packet.Write(tsorcPacketID.UseEmberOfTheFirstDawn);
                packet.Write((byte)ending);
                packet.Write((byte)player.whoAmI);
                packet.Send();
            }
            else
            {
                ApplyAccepted(ending, player.whoAmI);
            }

            if (ending == Ending.LastPallbearer && !LastPallbearerScene.StartFor(player))
            {
                CreditsRoll.StartForEveryone(0, CreditsRoll.EndingText.LastPallbearer);
            }
        }

        /// <summary>Every client: the chooser pays from their own inventory.</summary>
        private static void ApplyAccepted(Ending ending, int chooser)
        {
            if (chooser == Main.myPlayer)
            {
                TakePrice(Main.LocalPlayer, ending);
            }
        }

        // Souls sit in their own slot, with strays in the inventory or on the cursor. Chests and banks are not carried.
        // The First Dawn leaves the Ember, which still returns its owner to Prime Zahir's shore.
        private static void TakePrice(Player player, Ending ending)
        {
            int soulType = ModContent.ItemType<DarkSoulItem>();
            int emberType = ModContent.ItemType<EmberOfTheFirstDawn>();

            Item soulSlotItem = player.GetModPlayer<tsorcRevampPlayer>().SoulSlot.Item;
            if (soulSlotItem.type == soulType)
            {
                soulSlotItem.TurnToAir();
            }

            foreach (Item item in player.inventory)
            {
                bool emberSpent = item.type == emberType && ending == Ending.LastPallbearer;
                if (item.type == soulType || emberSpent)
                {
                    item.TurnToAir();
                }
            }

            if (Main.mouseItem.type == soulType)
            {
                Main.mouseItem.TurnToAir();
            }
        }
    }

    /// <summary>One page of the choice. Its height follows the wrapped text, so longer translations still fit.</summary>
    internal class UndyingSunChoiceUIState : UIState
    {
        private const float PanelWidth = 560f;
        private const float Padding = 24f;
        private const float LineHeight = 28f;
        private const float ParagraphGap = 10f;
        private const float ButtonHeight = 42f;
        private const float ButtonGap = 10f;

        private readonly UndyingSunChoice.Page page;
        private readonly List<UIPanel> buttons = new List<UIPanel>();
        private UIPanel panel;
        private float contentBottom = Padding;

        public UndyingSunChoiceUIState(UndyingSunChoice.Page page)
        {
            this.page = page;
        }

        public override void OnInitialize()
        {
            panel = new UIPanel();
            panel.SetPadding(0f);
            panel.Width.Set(PanelWidth, 0f);
            panel.HAlign = 0.5f;
            panel.VAlign = 0.4f;
            panel.BackgroundColor = new Color(24, 14, 14, 242);
            panel.BorderColor = new Color(150, 84, 40, 240);
            Append(panel);

            switch (page)
            {
                case UndyingSunChoice.Page.Choose:
                    AddParagraph("Intro", Color.White);
                    AddParagraph("Question", new Color(242, 206, 128));
                    AddButton("Finish", () => UndyingSunChoice.ShowPage(UndyingSunChoice.Page.ConfirmFinish));
                    AddButton("LetGo", () => UndyingSunChoice.ShowPage(UndyingSunChoice.Page.ConfirmLetGo));
                    AddButton("NotYet", UndyingSunChoice.Close);
                    break;

                case UndyingSunChoice.Page.ConfirmFinish:
                    AddParagraph("FinishWarning", new Color(255, 170, 96));
                    AddButton("Finish", () => UndyingSunChoice.Answer(UndyingSunChoice.Ending.FirstDawn));
                    AddButton("NotYet", UndyingSunChoice.Close);
                    break;

                case UndyingSunChoice.Page.ConfirmLetGo:
                    AddParagraph("LetGoWarning", new Color(255, 170, 96));
                    AddButton("LetGo", () => UndyingSunChoice.Answer(UndyingSunChoice.Ending.LastPallbearer));
                    AddButton("NotYet", UndyingSunChoice.Close);
                    break;
            }

            panel.Height.Set(contentBottom - ButtonGap + Padding, 0f);
        }

        private void AddParagraph(string key, Color color)
        {
            string text = LangUtils.GetTextValue("UI.UndyingSunChoice." + key);
            string wrapped = UsefulFunctions.WrapString(text, FontAssets.MouseText.Value, PanelWidth - Padding * 2f);

            foreach (string line in wrapped.Split('\n'))
            {
                UIText lineText = new UIText(line.Trim());
                lineText.TextColor = color;
                lineText.HAlign = 0.5f;
                lineText.Top.Set(contentBottom, 0f);
                panel.Append(lineText);
                contentBottom += LineHeight;
            }

            contentBottom += ParagraphGap;
        }

        private void AddButton(string labelKey, Action onClick)
        {
            UIPanel button = new UIPanel();
            button.SetPadding(0f);
            button.Left.Set(Padding, 0f);
            button.Top.Set(contentBottom, 0f);
            button.Width.Set(PanelWidth - Padding * 2f, 0f);
            button.Height.Set(ButtonHeight, 0f);
            button.OnMouseOver += (evt, element) => SoundEngine.PlaySound(SoundID.MenuTick);
            button.OnLeftClick += (evt, element) => onClick();

            UIText label = new UIText(LangUtils.GetTextValue("UI.UndyingSunChoice." + labelKey));
            label.HAlign = 0.5f;
            label.VAlign = 0.5f;
            label.IgnoresMouseInteraction = true;
            button.Append(label);

            panel.Append(button);
            buttons.Add(button);
            contentBottom += ButtonHeight + ButtonGap;
        }

        // This menu's buttons for stick navigation, in order. See GamepadMenus.
        internal void AddGamepadButtons(List<Rectangle> rectangles)
        {
            foreach (UIPanel button in buttons)
            {
                rectangles.Add(button.GetDimensions().ToRectangle());
            }
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            foreach (UIPanel button in buttons)
            {
                button.BackgroundColor = new Color(74, 34, 24, 230);
                button.BorderColor = new Color(138, 86, 56, 240);

                if (button.IsMouseHovering)
                {
                    button.BackgroundColor = new Color(132, 62, 30, 240);
                    button.BorderColor = new Color(242, 206, 128);
                }
            }

            if (panel.ContainsPoint(Main.MouseScreen))
            {
                Main.LocalPlayer.mouseInterface = true;
            }
        }
    }
}
