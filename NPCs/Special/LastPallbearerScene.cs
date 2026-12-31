using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.UI;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.Utilities;
using tsorcRevamp.Content.Items.Armor.Enemy;
using tsorcRevamp.Content.Items.Armor;
using tsorcRevamp.Content.Items.Armor.Melee.KhalidSet;
using tsorcRevamp.Content.Items.Weapons.Melee.Spears.ValedictionSpear;
using tsorcRevamp.NPCs.Bosses.Birds;
using tsorcRevamp.NPCs.Bosses.SuperHardMode;
using tsorcRevamp.NPCs.FriendlyPuppets;
using tsorcRevamp.Systems;
using tsorcRevamp.Tiles;

namespace tsorcRevamp.NPCs.Special
{
    /// <summary>
    /// The Last Pallbearer: Khalid's grave, the souls let go, the Undying Sun put out, and Red coming home to the village,
    /// then that ending's text. The server runs the script and changes the ground. Every client draws the people and lights
    /// itself from CutsceneSystem's synced cue and timer, so none of them are NPCs and no player is moved.
    /// </summary>
    public class LastPallbearerScene : ModSystem
    {
        private const string SceneId = "LastPallbearer";
        private const string KhalidSceneId = "LastPallbearer.Khalid";
        private const int MaxSceneTicks = 60 * 200;

        // A world whose sun is gone but which never finished this scene, such as after quitting halfway, plays it again.
        private const int ResumeDelayTicks = 180;

        private enum Beat
        {
            None,
            Leaving,
            Grave,
            KhalidWalks,
            KhalidSpeaks,
            SwordGiven,
            StepsDown,
            Farewell,
            Strike,
            SpiritRises,
            Release,
            Breaking,
            Planting,
            Home,
        }

        // Beat lengths in ticks.
        private const int LeavingTicks = 100;
        private const int GraveTicks = 240;
        private const int WalkTicks = 230;
        private const int WalkPauseTicks = 40;
        private const int SwordGivenTicks = 150;
        private const int StepsDownTicks = 120;
        private const int StrikeTicks = 150;
        private const int SpiritRisesTicks = 220;
        private const int ReleaseTicks = 800;
        private const int BreakingTicks = 460;
        private const int PlantingTicks = 500;
        private const int HomeTicks = 640;

        // Moments inside those beats.
        private const int GripPassStart = 30;
        private const int GripPassEnd = 90;
        private const int ThrustTick = 62;
        private const int SunLowersTicks = 100;
        private const int SwordRaisedTick = 90;
        private const int SwordStrikesSunTick = 133;
        private const int SunDiesTick = 200;
        private const int PlantTick = 110;
        private const int GrassStartTick = 200;
        private const int GrassStepTicks = 16;
        private const int FadeTicks = 45;
        private const int LineAutoTicks = 60 * 10;

        // Each tick here is one row of soil back in the grave, bottom row first.
        private static readonly int[] SoilRowTicks = { 290, 335, 380 };

        // The middle of the grave on its old ground line, in legacy tiles. The marks are tiles left or right of it.
        private static readonly Vector2 GraveLegacyTile = new Vector2(5077.5f, 1747f);
        private const int GraveHalfWidth = 2;
        private const int GraveDepth = 3;
        private const float RedMark = 3.7f;
        private const float SwordMark = 4.9f;
        private const float KhalidMark = -4.5f;
        private const float KhalidEntryMark = -21.5f;
        private const float AlaudeenMark = -6.8f;
        private const float TariqMark = 7.1f;
        private const float SunHoverTiles = 9.5f;
        private const float SunLowPixels = 124f;
        private const float SunSize = 224f;

        // The village street outside Bodhi's house, in legacy tiles. Red comes from the east.
        private const float BodhiStandTile = 4255.4f;
        private const float AshaStandTile = 4258f;
        private const float AshaMeetTile = 4260.5f;
        private const float BodhiMeetTile = 4258.6f;
        private const float RedEntryTile = 4283f;
        private const float RedMeetTile = 4261.6f;
        private const int RedWalkStart = 30;
        private const int RedWalkTicks = 215;
        private const int AshaWalkTick = 210;
        private const int BodhiAloneWalkTick = 125;
        private const int EmbraceTick = 255;
        private const int BodhiWalkTick = 300;
        private const int BodhiGreetTick = 376;
        private const int CameraRiseTick = 390;

        // Bosses' own sizes, so the dead are as large as they were in life.
        private const float DuoScale = 1.35f;
        private const float KhalidScale = 1.1f;
        private const float SpiritOpacity = 0.62f;

        private const float SpearScale = 0.9f;
        private const int ViewWidthTiles = 130;
        private const int ViewHeightTiles = 80;

        // Server or single player.
        private static bool scriptRunning;
        private static int resumeTimer;
        private static int ashaIndex = -1;
        private static int bodhiIndex = -1;
        private static int lineNumber;

        // Everything below exists only on clients, and only while the scene runs.
        private static Figure red;
        private static Figure khalid;
        private static Figure khalidSpirit;
        private static Figure alaudeen;
        private static Figure tariq;
        private static Vector2 swordGrip;
        private static float swordAngle;
        private static float swordOpacity;
        private static Vector2 spearGrip;
        private static float spearAngle;
        private static float spearOpacity;
        private static readonly List<SoulLight> lights = new List<SoulLight>();
        private static readonly List<Vector2[]> cracks = new List<Vector2[]>();
        private static Asset<Texture2D> glowTexture;

        private enum LightKind
        {
            Small,
            God,
            Bird,
        }

        // One soul: when it leaves Red, how it circles the sun, and where it lands as soil.
        private struct SoulLight
        {
            public LightKind Kind;
            public Color Color;
            public float Size;
            public int ReleaseTick;
            public float OrbitAngle;
            public float OrbitSpeed;
            public float OrbitWidth;
            public float OrbitHeight;
            public int SwarmMember;
            public int FallDelay;
            public float LandingX;
            public int BirdType;
        }

        /// <summary>Whether this ending has its scene on the current map. The grave and the street are the adventure map's.</summary>
        private static bool OnJourneyMap => tsorcRevampWorld.OnlyAdventureMap && !tsorcRevampWorld.RemixMap;

        /// <summary>True on every machine while the scene plays, because the scene id is synced.</summary>
        public static bool IsRunning => CutsceneSystem.IsActive && (CutsceneSystem.SceneId == SceneId || CutsceneSystem.SceneId == KhalidSceneId);

        private static bool KhalidLives => CutsceneSystem.SceneId == KhalidSceneId;
        private static Beat CurrentBeat => (Beat)CutsceneSystem.Cue;
        private static Vector2 GraveCenter => ExpandedWorldTransform.MapTile(GraveLegacyTile) * 16f;

        /// <summary>From the first cut to black, the real players must not stand in the picture.</summary>
        internal static bool HidesPlayers => IsRunning && CurrentBeat >= Beat.Grave;

        /// <summary>Asha and Bodhi wait outside from the first tick, long before the camera reaches them.</summary>
        public static bool HoldsVillager(NPC npc)
        {
            bool playsPart = npc.type == NPCID.ArmsDealer || npc.type == NPCID.Mechanic;
            return playsPart && IsRunning;
        }

        /// <summary>Server or single player: The Last Pallbearer has been chosen. False if this map can't show the scene.</summary>
        internal static bool StartFor(Player chooser)
        {
            return Begin(chooser, !tsorcRevampWorld.BossDefeated(ModContent.NPCType<Khalid>()));
        }

        internal static bool StartTest(Player player, bool khalidLives)
        {
            return Begin(player, khalidLives);
        }

        private static bool Begin(Player lead, bool khalidLives)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || CutsceneSystem.IsActive || !OnJourneyMap)
            {
                return false;
            }

            CutsceneCast cast = new CutsceneCast { LeadPlayer = lead.whoAmI, AllowSkip = true };
            foreach (Player player in Main.ActivePlayers)
            {
                cast.Players.Add(player.whoAmI);
            }

            string sceneId = SceneId;
            if (khalidLives)
            {
                sceneId = KhalidSceneId;
            }

            CutsceneSystem.Start(sceneId, MaxSceneTicks, CutsceneFocus.OnPlayer(lead.whoAmI), -1, cast);
            CutsceneSystem.SetCue((int)Beat.Leaving);
            CutsceneSystem.SetFade(1f, FadeTicks);

            bodhiIndex = StoryCutscenes.PlaceVillager(NPCID.ArmsDealer, "Cutscenes.Speakers.Bodhi", BodhiStandTile, StoryCutscenes.VillageRowY, 1);
            ashaIndex = -1;
            if (NPC.savedMech)
            {
                ashaIndex = StoryCutscenes.PlaceVillager(NPCID.Mechanic, "Cutscenes.Speakers.Asha", AshaStandTile, StoryCutscenes.VillageRowY, 1);
            }

            scriptRunning = true;
            lineNumber = 0;
            return true;
        }

        public override void PostUpdateNPCs()
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                RunScript();
            }

            if (Main.dedServ)
            {
                return;
            }

            if (!IsRunning)
            {
                // The figures copy live equipment, so the next scene builds its own.
                red = null;
                return;
            }

            if (CurrentBeat >= Beat.Grave)
            {
                UpdateActors();
                Decorate();
            }
        }

        private static void RunScript()
        {
            if (!scriptRunning)
            {
                ResumeUnfinishedScene();
                return;
            }

            // Something else stopped the scene. The world still has to end up as this ending leaves it.
            if (!IsRunning)
            {
                CompleteEnding();
                return;
            }

            if (CutsceneSystem.SkipRequested)
            {
                CompleteEnding();
                return;
            }

            int timer = CutsceneSystem.CueTimer;
            Vector2 grave = GraveCenter;

            switch (CurrentBeat)
            {
                case Beat.Leaving:
                    if (timer == FadeTicks + 5)
                    {
                        // Behind the black: open the grave, then send everyone the cavern.
                        DigGrave();
                        SendView(grave);
                        CutsceneSystem.SetFocus(CutsceneFocus.AtPoint(grave - new Vector2(0f, 15f * 16f)), 0);
                        CutsceneSystem.SetZoom(1.15f, 0);
                    }
                    else if (timer >= LeavingTicks)
                    {
                        CutsceneSystem.SetCue((int)Beat.Grave);
                        CutsceneSystem.SetFade(0f, FadeTicks * 2);
                        CutsceneSystem.SetFocus(CutsceneFocus.AtPoint(grave - new Vector2(0f, 6f * 16f)), GraveTicks - 20);
                        CutsceneSystem.SetZoom(1.4f, GraveTicks - 20);
                    }
                    break;

                case Beat.Grave:
                    if (timer >= GraveTicks)
                    {
                        Beat next = Beat.Release;
                        if (KhalidLives)
                        {
                            next = Beat.KhalidWalks;
                        }

                        CutsceneSystem.SetCue((int)next);
                    }
                    break;

                case Beat.KhalidWalks:
                    if (timer >= WalkTicks + WalkPauseTicks)
                    {
                        lineNumber = 0;
                        CutsceneSystem.SetCue((int)Beat.KhalidSpeaks);
                    }
                    break;

                case Beat.KhalidSpeaks:
                    if (lineNumber == 0 || CutsceneSystem.LineFinished)
                    {
                        lineNumber++;
                        if (lineNumber > 3)
                        {
                            CutsceneSystem.ClearLine();
                            CutsceneSystem.SetCue((int)Beat.SwordGiven);
                            break;
                        }

                        Vector2 khalidHead = new Vector2(grave.X + KhalidMark * 16f, GroundY(grave.X + KhalidMark * 16f) - 50f * KhalidScale);
                        CutsceneSystem.ShowLine(CutsceneLine.FromPoint(khalidHead, "Cutscenes.Speakers.Khalid", "Cutscenes.LastPallbearer.Khalid0" + lineNumber), LineAutoTicks);
                    }
                    break;

                case Beat.SwordGiven:
                    if (timer >= SwordGivenTicks)
                    {
                        CutsceneSystem.SetCue((int)Beat.StepsDown);
                    }
                    break;

                case Beat.StepsDown:
                    if (timer >= StepsDownTicks)
                    {
                        Vector2 alaudeenHead = new Vector2(grave.X + AlaudeenMark * 16f, GroundY(grave.X + AlaudeenMark * 16f) - 50f * DuoScale);
                        CutsceneSystem.SetCue((int)Beat.Farewell);
                        CutsceneSystem.ShowLine(CutsceneLine.FromPoint(alaudeenHead, "Cutscenes.Speakers.Alaudeen", "Cutscenes.LastPallbearer.Alaudeen"), LineAutoTicks);
                    }
                    break;

                case Beat.Farewell:
                    if (CutsceneSystem.LineFinished)
                    {
                        CutsceneSystem.ClearLine();
                        CutsceneSystem.SetCue((int)Beat.Strike);
                    }
                    break;

                case Beat.Strike:
                    if (timer == ThrustTick)
                    {
                        CutsceneSystem.SetFade(1f, 5);
                    }
                    else if (timer >= StrikeTicks)
                    {
                        CutsceneSystem.SetCue((int)Beat.SpiritRises);
                        CutsceneSystem.SetFade(0f, FadeTicks);
                    }
                    break;

                case Beat.SpiritRises:
                    if (timer >= SpiritRisesTicks)
                    {
                        CutsceneSystem.SetCue((int)Beat.Release);
                    }
                    break;

                case Beat.Release:
                    if (timer == 1)
                    {
                        CutsceneSystem.SetFocus(CutsceneFocus.AtPoint(grave - new Vector2(0f, 8f * 16f)), 120);
                        CutsceneSystem.SetZoom(1.3f, 120);
                    }
                    else if (timer >= ReleaseTicks)
                    {
                        CutsceneSystem.SetCue((int)Beat.Breaking);
                        CutsceneSystem.SetFocus(CutsceneFocus.AtPoint(grave - new Vector2(0f, 6f * 16f)), SunLowersTicks);
                        CutsceneSystem.SetZoom(1.5f, SunLowersTicks);
                    }
                    break;

                case Beat.Breaking:
                    for (int row = 0; row < SoilRowTicks.Length; row++)
                    {
                        if (timer == SoilRowTicks[row])
                        {
                            FillGraveRow(GraveDepth - 1 - row);
                        }
                    }

                    if (timer >= BreakingTicks)
                    {
                        CutsceneSystem.SetCue((int)Beat.Planting);
                        CutsceneSystem.SetFocus(CutsceneFocus.AtPoint(grave - new Vector2(0f, 3f * 16f)), PlantingTicks);
                        CutsceneSystem.SetZoom(1.8f, PlantingTicks);
                    }
                    break;

                case Beat.Planting:
                    if (timer == PlantTick)
                    {
                        PlaceSword();
                    }

                    // Grass starts at the blade and spreads out one tile each way per step.
                    int grassTimer = timer - GrassStartTick;
                    if (grassTimer >= 0 && grassTimer % GrassStepTicks == 0 && grassTimer / GrassStepTicks <= GraveHalfWidth)
                    {
                        GrowGrass(grassTimer / GrassStepTicks);
                    }

                    if (timer == PlantingTicks - FadeTicks)
                    {
                        CutsceneSystem.SetFade(1f, FadeTicks);
                    }
                    else if (timer >= PlantingTicks + 10)
                    {
                        OpenHome();
                    }
                    break;

                case Beat.Home:
                    RunHome(timer);
                    break;
            }
        }

        // Counts only while someone is alive and nothing else is going on, so it never interrupts a fight or a load.
        private static void ResumeUnfinishedScene()
        {
            bool unfinished = tsorcRevampWorld.UndyingSunGone && !CutsceneSystem.HasSeen(SceneId) && OnJourneyMap;
            if (!unfinished || CutsceneSystem.IsActive || tsorcRevampWorld.BossAlive)
            {
                resumeTimer = 0;
                return;
            }

            foreach (Player player in Main.ActivePlayers)
            {
                if (player.dead)
                {
                    continue;
                }

                resumeTimer++;
                if (resumeTimer >= ResumeDelayTicks)
                {
                    resumeTimer = 0;
                    StartFor(player);
                }

                return;
            }
        }

        /// <summary>Behind the black: sunrise over the street, with the camera already waiting there.</summary>
        private static void OpenHome()
        {
            Vector2 street = ExpandedWorldTransform.MapTile(new Vector2(4264f, 706f)) * 16f;
            SendView(street);
            CutsceneSystem.SetCue((int)Beat.Home);
            CutsceneSystem.SetFocus(CutsceneFocus.AtPoint(street), 0);
            CutsceneSystem.SetZoom(1.35f, 0);

            // Ticks after 4:30 AM.
            Main.dayTime = true;
            Main.time = 3600;
            Main.eclipse = false;
            Main.StopRain();
            if (Main.netMode == NetmodeID.Server)
            {
                NetMessage.SendData(MessageID.WorldData);
            }
        }

        private static void RunHome(int timer)
        {
            if (timer == 10)
            {
                CutsceneSystem.SetFade(0f, FadeTicks * 2);
            }

            // Whoever reaches him first is held first. Without Asha, that is Bodhi.
            int firstIndex = ashaIndex;
            int firstWalkTick = AshaWalkTick;
            StoryCue firstWalk = StoryCue.Walking;
            if (ashaIndex < 0)
            {
                // Bodhi has further to go, on a bad leg.
                firstIndex = bodhiIndex;
                firstWalkTick = BodhiAloneWalkTick;
                firstWalk = StoryCue.Limping;
            }

            if (timer == firstWalkTick)
            {
                CueVillager(firstIndex, firstWalk, AshaMeetTile);
            }
            else if (timer == EmbraceTick - 10)
            {
                CueVillager(firstIndex, StoryCue.Standing, AshaMeetTile);
            }
            else if (timer == EmbraceTick && firstIndex >= 0)
            {
                EmoteBubble.NewBubble(EmoteID.EmotionLove, new WorldUIAnchor(Main.npc[firstIndex]), 180);
            }

            if (ashaIndex >= 0 && bodhiIndex >= 0)
            {
                if (timer == BodhiWalkTick)
                {
                    CueVillager(bodhiIndex, StoryCue.Limping, BodhiMeetTile);
                }
                else if (timer == BodhiGreetTick)
                {
                    CueVillager(bodhiIndex, StoryCue.Standing, BodhiMeetTile);
                    EmoteBubble.NewBubble(EmoteID.EmoteHappiness, new WorldUIAnchor(Main.npc[bodhiIndex]), 180);
                }
            }

            if (timer == CameraRiseTick)
            {
                Vector2 overVillage = ExpandedWorldTransform.MapTile(new Vector2(4262f, 692f)) * 16f;
                CutsceneSystem.SetFocus(CutsceneFocus.AtPoint(overVillage), HomeTicks - CameraRiseTick + 60);
                CutsceneSystem.SetZoom(1f, HomeTicks - CameraRiseTick + 60);
            }
            else if (timer >= HomeTicks)
            {
                RollEnding();
            }
        }

        // StoryHeldNPC reads these: ai[0] cue, ai[1] its timer, ai[2] facing, ai[3] the X to walk to.
        private static void CueVillager(int villagerIndex, StoryCue cue, float targetTile)
        {
            if (villagerIndex < 0)
            {
                return;
            }

            NPC villager = Main.npc[villagerIndex];
            villager.ai[0] = (float)cue;
            villager.ai[1] = 0f;
            villager.ai[2] = 1f;
            villager.ai[3] = ExpandedWorldTransform.MapTile(new Vector2(targetTile, StoryCutscenes.VillageRowY)).X * 16f;
            villager.netUpdate = true;
        }

        /// <summary>For a skipped or stopped scene: leaves the grave exactly as the full scene would, then shows the text.</summary>
        private static void CompleteEnding()
        {
            DigGrave();
            for (int row = GraveDepth - 1; row >= 0; row--)
            {
                FillGraveRow(row);
            }

            PlaceSword();
            for (int step = 0; step <= GraveHalfWidth; step++)
            {
                GrowGrass(step);
            }

            RollEnding();
        }

        private static void RollEnding()
        {
            scriptRunning = false;
            CutsceneSystem.MarkSeen(SceneId);
            CreditsRoll.StartForEveryone(0, CreditsRoll.EndingText.LastPallbearer);

            // The text darkens over the picture. The scene lets go once it is fully black.
            CutsceneSystem.SetSkipAllowed(false);
            CutsceneSystem.ClearLine();
            CutsceneSystem.FinishIn(CreditsRoll.FadeInTicks + 30);
            if (CurrentBeat != Beat.Home)
            {
                CutsceneSystem.SetFade(1f, FadeTicks);
            }
        }

        private static void SendView(Vector2 worldCenter)
        {
            Point centerTile = worldCenter.ToTileCoordinates();
            PrimordialWorldSystem.SendSections(new Rectangle(centerTile.X - ViewWidthTiles / 2, centerTile.Y - ViewHeightTiles / 2, ViewWidthTiles, ViewHeightTiles));
        }

        // Clears the plants over the grave and opens the ground. Also reopens it when the scene is played again.
        private static void DigGrave()
        {
            Point center = GraveCenter.ToTileCoordinates();
            for (int x = center.X - GraveHalfWidth - 2; x <= center.X + GraveHalfWidth + 1; x++)
            {
                for (int y = center.Y - 3; y < center.Y; y++)
                {
                    Tile plant = Main.tile[x, y];
                    if (plant.HasTile && !Main.tileSolid[plant.TileType])
                    {
                        plant.ClearTile();
                    }
                }
            }

            for (int x = center.X - GraveHalfWidth; x <= center.X + GraveHalfWidth; x++)
            {
                for (int y = center.Y; y < center.Y + GraveDepth; y++)
                {
                    Tile ground = Main.tile[x, y];
                    ground.ClearTile();
                    if (ground.WallType == WallID.None)
                    {
                        ground.WallType = WallID.Dirt;
                    }
                }
            }

            SyncGrave();
        }

        private static void FillGraveRow(int row)
        {
            Point center = GraveCenter.ToTileCoordinates();
            for (int x = center.X - GraveHalfWidth; x <= center.X + GraveHalfWidth; x++)
            {
                Tile soil = Main.tile[x, center.Y + row];
                soil.ClearTile();
                soil.HasTile = true;
                soil.TileType = TileID.Dirt;
            }

            SyncGrave();
        }

        private static void PlaceSword()
        {
            Point center = GraveCenter.ToTileCoordinates();
            Tile sword = Main.tile[center.X, center.Y - 1];
            sword.ClearTile();
            sword.HasTile = true;
            sword.TileType = (ushort)ModContent.TileType<PlantedVigil>();
            sword.TileFrameX = 0;
            sword.TileFrameY = 0;
            SyncGrave();
        }

        private static void GrowGrass(int step)
        {
            Point center = GraveCenter.ToTileCoordinates();
            for (int side = -1; side <= 1; side += 2)
            {
                int x = center.X + side * step;
                Main.tile[x, center.Y].TileType = TileID.Grass;

                Tile tuft = Main.tile[x, center.Y - 1];
                if (step > 0 && !tuft.HasTile)
                {
                    // The first six short grass styles are plain blades.
                    tuft.HasTile = true;
                    tuft.TileType = TileID.Plants;
                    tuft.TileFrameX = (short)(Main.rand.Next(6) * 18);
                    tuft.TileFrameY = 0;
                }
            }

            SyncGrave();
        }

        private static void SyncGrave()
        {
            Point center = GraveCenter.ToTileCoordinates();
            int left = center.X - GraveHalfWidth - 3;
            int top = center.Y - 4;
            int width = GraveHalfWidth * 2 + 7;
            int height = GraveDepth + 6;

            WorldGen.RangeFrame(left, top, left + width, top + height);
            if (Main.netMode == NetmodeID.Server)
            {
                NetMessage.SendTileSquare(-1, left, top, width, height);
            }
        }

        /// <summary>World Y of the standing ground under a point near the grave or on the street. Eased across one-tile steps
        /// so nobody pops up or down while walking.</summary>
        private static float GroundY(float worldX)
        {
            // The search starts below the fountain's roof in the village, and below the cavern's ceiling at the grave.
            int startRow = (int)(GraveCenter.Y / 16f) - 10;
            if (CurrentBeat == Beat.Home)
            {
                startRow = (int)ExpandedWorldTransform.MapTile(new Vector2(RedMeetTile, 711f)).Y;
            }

            float column = worldX / 16f - 0.5f;
            int leftColumn = (int)Math.Floor(column);
            float leftY = 0f;
            float rightY = 0f;

            for (int side = 0; side <= 1; side++)
            {
                int row = startRow;
                while (row < Main.maxTilesY - 1)
                {
                    Tile tile = Main.tile[leftColumn + side, row];
                    if (tile.HasUnactuatedTile && Main.tileSolid[tile.TileType] && !Main.tileSolidTop[tile.TileType])
                    {
                        break;
                    }

                    row++;
                }

                if (side == 0)
                {
                    leftY = row * 16f;
                }
                else
                {
                    rightY = row * 16f;
                }
            }

            return MathHelper.Lerp(leftY, rightY, column - leftColumn);
        }

        /// <summary>0 before a moment, easing to 1 over the ticks that follow it.</summary>
        private static float Ease(float timer, float start, float length)
        {
            return MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((timer - start) / length, 0f, 1f));
        }

        /// <summary>A person the scene draws through the player renderer. Feet are in world pixels.</summary>
        private sealed class Figure
        {
            private readonly Player body;
            private readonly float scale;
            private float armRotation;

            public Vector2 Feet;
            public float Opacity;

            public Figure(Player body, float scale)
            {
                this.body = body;
                this.scale = scale;
            }

            public static Figure FromArmor(int headType, int bodyType, int legsType, bool spirit, float scale)
            {
                Player wearer = new Player();
                wearer.active = true;
                wearer.whoAmI = 0;
                wearer.gravDir = 1f;
                wearer.skinColor = new Color(20, 23, 38);

                int[] armorTypes = { headType, bodyType, legsType };
                for (int slot = 0; slot < armorTypes.Length; slot++)
                {
                    wearer.armor[slot] = new Item();
                    wearer.armor[slot].SetDefaults(armorTypes[slot]);
                }

                // Silver dye turns their armor to pale greys, and the light around them tints it.
                if (spirit)
                {
                    int silver = new Item(ItemID.SilverDye).dye;
                    wearer.cHead = silver;
                    wearer.cBody = silver;
                    wearer.cLegs = silver;
                    wearer.skinColor = new Color(120, 130, 145);
                }

                return new Figure(wearer, scale);
            }

            /// <summary>Once per tick. How far the feet moved picks the walk frames. A NaN arm angle lets the arm hang; other
            /// angles are where it points, 0 right and PiOver2 down.</summary>
            public void Pose(Vector2 feet, int facing, float opacity, float armAngle, bool airborne = false)
            {
                Vector2 movement = feet - Feet;

                // Spirits drift instead of walking, and a jump this long is a cut, not a step.
                bool walking = opacity > SpiritOpacity && Math.Abs(movement.X) > 0.05f && Math.Abs(movement.X) < 12f;
                body.velocity = Vector2.Zero;
                if (airborne)
                {
                    body.velocity.Y = 1f;
                }
                else if (walking)
                {
                    body.velocity.X = movement.X;
                }

                Feet = feet;
                Opacity = opacity;
                body.direction = facing;
                body.position = feet - new Vector2(body.width * 0.5f, body.height);
                body.PlayerFrame();

                bool armRaised = !float.IsNaN(armAngle);
                armRotation = 0f;
                if (armRaised)
                {
                    armRotation = armAngle - MathHelper.PiOver2;
                }

                body.SetCompositeArmFront(armRaised, Player.CompositeArmStretchAmount.Full, armRotation);
            }

            /// <summary>The raised hand, in world pixels. The renderer scales a body from its feet, so this does too.</summary>
            public Vector2 Hand
            {
                get
                {
                    Vector2 unscaledHand = body.GetFrontHandPosition(Player.CompositeArmStretchAmount.Full, armRotation);
                    return Feet + (unscaledHand - Feet) * scale;
                }
            }

            public void Draw()
            {
                if (Opacity > 0.01f)
                {
                    Main.PlayerRenderer.DrawPlayer(Main.Camera, body, body.position, 0f, Vector2.Zero, 1f - Opacity, scale);
                }
            }
        }

        private static void BuildActors()
        {
            red = new Figure(MirrorPuppetNPC.CopyLook(Main.player[CutsceneSystem.LeadPlayer]), 1f);
            khalid = Figure.FromArmor(ModContent.ItemType<KhalidHelmet>(), ModContent.ItemType<KhalidArmor>(), ModContent.ItemType<KhalidGreaves>(), false, KhalidScale);
            khalidSpirit = Figure.FromArmor(ModContent.ItemType<KhalidHelmet>(), ModContent.ItemType<KhalidArmor>(), ModContent.ItemType<KhalidGreaves>(), true, KhalidScale);
            alaudeen = Figure.FromArmor(ModContent.ItemType<LastRiteHead>(), ModContent.ItemType<LastRiteBody>(), ModContent.ItemType<LastRiteLegs>(), true, DuoScale);
            tariq = Figure.FromArmor(ModContent.ItemType<GravebearerHelmet>(), ModContent.ItemType<GravebearerArmor>(), ModContent.ItemType<GravebearerGreaves>(), true, DuoScale);

            lights.Clear();
            cracks.Clear();

            // A fixed seed, so every client sees the same souls.
            UnifiedRandom random = new UnifiedRandom(41);
            Color[] smallColors = { new Color(190, 225, 255), new Color(255, 236, 190), new Color(170, 200, 235), new Color(225, 235, 240) };
            for (int i = 0; i < 300; i++)
            {
                AddLight(random, LightKind.Small, smallColors[random.Next(smallColors.Length)], random.NextFloat(5f, 9f), 20 + i * 400 / 300);
            }

            // Kraken, Nahdir, Varaq, Layla, then Zahir.
            Color[] godColors = { new Color(50, 120, 215), new Color(190, 134, 66), new Color(150, 225, 255), new Color(145, 70, 215), new Color(255, 205, 105) };
            for (int i = 0; i < godColors.Length; i++)
            {
                AddLight(random, LightKind.God, godColors[i], 34f, 300 + i * 42);
            }

            // The Godswarm leaves as one light: three that share a path, then part.
            AddLight(random, LightKind.God, new Color(150, 170, 105), 30f, 520);
            SoulLight swarm = lights[lights.Count - 1];
            for (int member = 1; member <= 2; member++)
            {
                swarm.SwarmMember = member;
                lights.Add(swarm);
            }

            int[] birdTypes = { ModContent.NPCType<TheRage>(), ModContent.NPCType<TheSorrow>(), ModContent.NPCType<TheHunter>() };
            Color[] birdColors = { new Color(255, 110, 40), new Color(90, 160, 255), new Color(90, 200, 110) };
            for (int i = 0; i < birdTypes.Length; i++)
            {
                AddLight(random, LightKind.Bird, birdColors[i], 60f, 620 + i * 34);
                SoulLight bird = lights[lights.Count - 1];
                bird.BirdType = birdTypes[i];
                bird.OrbitAngle = MathHelper.TwoPi * i / 3f;
                bird.OrbitSpeed = 0.016f;
                bird.OrbitWidth = 215f;
                bird.OrbitHeight = 78f;
                lights[lights.Count - 1] = bird;
                Main.instance.LoadNPC(birdTypes[i]);
            }

            // Cracks run out from the heart of the sun, as points on a circle one unit wide.
            for (int i = 0; i < 9; i++)
            {
                float angle = MathHelper.TwoPi * (i + random.NextFloat(-0.3f, 0.3f)) / 9f;
                Vector2[] crack = new Vector2[6];
                for (int point = 1; point < crack.Length; point++)
                {
                    angle += random.NextFloat(-0.42f, 0.42f);
                    crack[point] = crack[point - 1] + angle.ToRotationVector2() * random.NextFloat(0.1f, 0.18f);
                }

                cracks.Add(crack);
            }
        }

        private static void AddLight(UnifiedRandom random, LightKind kind, Color color, float size, int releaseTick)
        {
            lights.Add(new SoulLight
            {
                Kind = kind,
                Color = color,
                Size = size,
                ReleaseTick = releaseTick,
                OrbitAngle = random.NextFloat(MathHelper.TwoPi),
                OrbitSpeed = random.NextFloat(0.011f, 0.026f),
                OrbitWidth = random.NextFloat(92f, 225f),
                OrbitHeight = random.NextFloat(26f, 100f),
                FallDelay = random.Next(110),
                LandingX = random.NextFloat(-38f, 38f),
            });
        }

        /// <summary>Every client, once per tick: puts each figure, the sword and the spear where this moment has them.</summary>
        private static void UpdateActors()
        {
            if (red == null)
            {
                BuildActors();
            }

            int timer = CutsceneSystem.CueTimer;
            Beat beat = CurrentBeat;

            if (beat == Beat.Home)
            {
                float entryX = ExpandedWorldTransform.MapTile(new Vector2(RedEntryTile, StoryCutscenes.VillageRowY)).X * 16f;
                float meetX = ExpandedWorldTransform.MapTile(new Vector2(RedMeetTile, StoryCutscenes.VillageRowY)).X * 16f;
                float walked = MathHelper.Clamp((timer - RedWalkStart) / (float)RedWalkTicks, 0f, 1f);
                float homeX = MathHelper.Lerp(entryX, meetX, walked);
                float reachingArm = float.NaN;
                if (timer >= EmbraceTick)
                {
                    reachingArm = MathHelper.Pi;
                }

                red.Pose(new Vector2(homeX, GroundY(homeX)), -1, 1f, reachingArm);
                swordOpacity = 0f;
                spearOpacity = 0f;
                return;
            }

            Vector2 grave = GraveCenter;
            float drift = (float)Math.Sin(Main.GameUpdateCount * 0.035f) * 2f;

            // Spirits: they stand from the start, and go one after another once the sword is planted.
            float alaudeenOpacity = SpiritOpacity;
            float tariqOpacity = SpiritOpacity;
            if (beat == Beat.Planting)
            {
                tariqOpacity *= 1f - Ease(timer, 170f, 70f);
                alaudeenOpacity *= 1f - Ease(timer, 230f, 70f);
            }

            float alaudeenX = grave.X + AlaudeenMark * 16f;
            float tariqX = grave.X + TariqMark * 16f;
            alaudeen.Pose(new Vector2(alaudeenX, GroundY(alaudeenX) - 3f + drift), 1, alaudeenOpacity, float.NaN);
            tariq.Pose(new Vector2(tariqX, GroundY(tariqX) - 3f - drift), -1, tariqOpacity, float.NaN);

            Vector2 pitFloor = grave + new Vector2(0f, GraveDepth * 16f);
            float khalidX = grave.X + KhalidMark * 16f;
            Vector2 khalidStand = new Vector2(khalidX, GroundY(khalidX));

            // His spirit: up out of the grave, over its edge, to stand with the others.
            float ghostOpacity = 0f;
            Vector2 ghostFeet = khalidStand - new Vector2(0f, 3f - drift);
            if (beat == Beat.SpiritRises)
            {
                float climb = Ease(timer, 40f, 80f);
                float cross = Ease(timer, 100f, 90f);
                Vector2 above = grave - new Vector2(0f, 26f);
                ghostFeet = Vector2.Lerp(Vector2.Lerp(pitFloor, above, climb), ghostFeet, cross);
                ghostOpacity = SpiritOpacity * Ease(timer, 30f, 50f);
            }
            else if (beat >= Beat.Release || !KhalidLives)
            {
                ghostOpacity = SpiritOpacity;
                if (beat == Beat.Planting)
                {
                    ghostOpacity *= 1f - Ease(timer, 310f, 90f);
                }
            }

            khalidSpirit.Pose(ghostFeet, 1, ghostOpacity, float.NaN);

            // Khalid alive: in from the dark on the left, then down into the grave.
            bool khalidOnStage = KhalidLives && beat >= Beat.KhalidWalks && beat <= Beat.Strike;
            float khalidOpacity = 0f;
            Vector2 khalidFeet = khalidStand;
            bool khalidInAir = false;
            float khalidArm = float.NaN;
            if (khalidOnStage)
            {
                khalidOpacity = 1f;
                if (beat == Beat.KhalidWalks)
                {
                    float walked = MathHelper.Clamp(timer / (float)WalkTicks, 0f, 1f);
                    float walkX = MathHelper.Lerp(grave.X + KhalidEntryMark * 16f, khalidX, walked);
                    khalidFeet = new Vector2(walkX, GroundY(walkX));
                    khalidOpacity = Ease(timer, 0f, 60f);
                }
                else if (beat == Beat.StepsDown)
                {
                    float edgeX = grave.X - (GraveHalfWidth + 0.9f) * 16f;
                    float toEdge = MathHelper.Clamp(timer / 45f, 0f, 1f);
                    float down = MathHelper.Clamp((timer - 45f) / 28f, 0f, 1f);
                    float feetX = MathHelper.Lerp(MathHelper.Lerp(khalidX, edgeX, toEdge), grave.X, down);
                    float hop = (float)Math.Sin(down * MathHelper.Pi) * 10f;
                    khalidFeet = new Vector2(feetX, khalidStand.Y + down * down * GraveDepth * 16f - hop);
                    khalidInAir = down > 0f && down < 1f;
                }
                else if (beat > Beat.StepsDown)
                {
                    khalidFeet = pitFloor;
                }

                // Sword arm forward until the blade has left his hand.
                if (beat < Beat.SwordGiven || (beat == Beat.SwordGiven && timer < GripPassStart))
                {
                    khalidArm = MathHelper.ToRadians(40f);
                }
                else if (beat == Beat.SwordGiven && timer < GripPassEnd)
                {
                    khalidArm = MathHelper.ToRadians(10f);
                }
            }

            khalid.Pose(khalidFeet, 1, khalidOpacity, khalidArm, khalidInAir);

            // Red. His steps are small, so he never leaves the edge of the grave until it is filled.
            float redOffset = RedMark * 16f;
            float redArm = float.NaN;

            // Up and left is a negative angle. A full turn more makes every swing between it and down pass through the left,
            // in front of him.
            float sunAim = (SunCenter() - (new Vector2(grave.X + redOffset, grave.Y) - new Vector2(4f, 26f))).ToRotation() + MathHelper.TwoPi;
            Vector2 spearTarget = pitFloor - new Vector2(0f, 26f);
            float spearAim = (spearTarget - (grave + new Vector2(3f * 16f, -24f))).ToRotation();

            if (beat == Beat.SwordGiven && timer >= GripPassStart + 20)
            {
                redArm = MathHelper.Pi;
                if (timer >= GripPassEnd)
                {
                    redArm = MathHelper.Lerp(MathHelper.Pi, MathHelper.PiOver2, Ease(timer, GripPassEnd, 40f));
                }
            }
            else if (beat == Beat.Strike)
            {
                redArm = MathHelper.Lerp(MathHelper.PiOver2, spearAim, Ease(timer, 0f, 30f));
                float windup = Ease(timer, 30f, 24f);
                float thrust = MathHelper.Clamp((timer - ThrustTick + 6f) / 6f, 0f, 1f);
                redOffset += windup * 8f - thrust * 18f;
            }
            else if (beat == Beat.Release)
            {
                redArm = MathHelper.Lerp(MathHelper.PiOver2, sunAim, Ease(timer, 0f, 60f));
            }
            else if (beat == Beat.Breaking)
            {
                redArm = sunAim;
                float windup = Ease(timer, SwordRaisedTick + 5, 30f);
                float thrust = MathHelper.Clamp((timer - SwordStrikesSunTick + 7f) / 7f, 0f, 1f);
                float recover = Ease(timer, SunDiesTick + 60, 60f);
                redOffset += (windup * 12f - thrust * 18f) * (1f - recover);
            }
            else if (beat == Beat.Planting)
            {
                redOffset = MathHelper.Lerp(redOffset, 1.3f * 16f, MathHelper.Clamp(timer / 70f, 0f, 1f));
                redArm = MathHelper.Lerp(sunAim, MathHelper.ToRadians(140f), Ease(timer, 70f, 40f));
                if (timer > PlantTick + 25)
                {
                    redArm = float.NaN;
                }
            }

            float redX = grave.X + redOffset;
            float redY = GroundY(redX);
            red.Pose(new Vector2(redX, redY), -1, 1f, redArm);

            UpdateWeapons(beat, timer, grave, sunAim, spearAim);
        }

        // Angles are where the blade points. Down is written as 90, so each lerp turns the short way through the front.
        private static void UpdateWeapons(Beat beat, int timer, Vector2 grave, float sunAim, float spearAim)
        {
            const float Down = MathHelper.PiOver2;
            float upright = MathHelper.ToRadians(-100f);
            float buriedGripY = PlantedVigil.BuriedDepth - PlantedVigil.GripToPoint;
            Vector2 besideRed = grave + new Vector2(SwordMark * 16f, buriedGripY);
            Vector2 inGrave = grave + new Vector2(0f, buriedGripY);

            swordOpacity = 1f;
            swordGrip = besideRed;
            swordAngle = Down;

            if (KhalidLives && beat < Beat.SwordGiven)
            {
                swordGrip = khalid.Hand;
                swordAngle = upright;
                swordOpacity = khalid.Opacity;
            }
            else if (beat == Beat.SwordGiven)
            {
                // Hand to hand across the open grave, then into the ground on Red's other side.
                float pass = Ease(timer, GripPassStart, GripPassEnd - GripPassStart);
                float plant = Ease(timer, GripPassEnd + 10, 40f);
                Vector2 carried = Vector2.Lerp(khalid.Hand, red.Hand, pass) - new Vector2(0f, (float)Math.Sin(pass * MathHelper.Pi) * 14f);
                swordGrip = Vector2.Lerp(carried, besideRed, plant);
                swordAngle = MathHelper.Lerp(upright, Down, plant);
            }
            else if (beat == Beat.Breaking)
            {
                float raise = Ease(timer, 20f, SwordRaisedTick - 20);
                swordGrip = Vector2.Lerp(besideRed, red.Hand, raise);
                swordAngle = MathHelper.Lerp(Down, sunAim, raise);
            }
            else if (beat == Beat.Planting)
            {
                float plant = Ease(timer, 70f, PlantTick - 70);
                swordGrip = Vector2.Lerp(red.Hand, inGrave, plant);
                swordAngle = MathHelper.Lerp(sunAim, Down, plant);

                // The planted tile has reached every client by now and looks the same.
                if (timer > PlantTick + 15)
                {
                    swordOpacity = 0f;
                }
            }

            spearOpacity = 0f;
            if (beat == Beat.Strike)
            {
                spearOpacity = Ease(timer, 0f, 14f);
                spearGrip = red.Hand;
                spearAngle = MathHelper.Lerp(MathHelper.ToRadians(260f), spearAim, Ease(timer, 6f, 34f));
            }
        }

        private static Vector2 SunCenter()
        {
            Vector2 high = GraveCenter - new Vector2(0f, SunHoverTiles * 16f + (float)Math.Sin(Main.GameUpdateCount * 0.02f) * 4f);
            Vector2 low = GraveCenter - new Vector2(0f, SunLowPixels);
            if (CurrentBeat < Beat.Breaking)
            {
                return high;
            }

            if (CurrentBeat > Beat.Breaking)
            {
                return low;
            }

            return Vector2.Lerp(high, low, Ease(CutsceneSystem.CueTimer, 0f, SunLowersTicks));
        }

        // 1 while the sun burns, falling as it cracks and to 0 when it dies. The fire flickers on the way down.
        private static float SunBurn()
        {
            if (CurrentBeat < Beat.Breaking)
            {
                return 1f;
            }

            if (CurrentBeat > Beat.Breaking)
            {
                return 0f;
            }

            int timer = CutsceneSystem.CueTimer;
            float cracking = MathHelper.Clamp((timer - SwordStrikesSunTick) / (float)(SunDiesTick - SwordStrikesSunTick), 0f, 1f);
            float flicker = (float)Math.Sin(timer * 1.7f) * 0.12f * cracking;
            float dying = MathHelper.Clamp((timer - SunDiesTick) / 14f, 0f, 1f);
            return MathHelper.Clamp((1f - cracking * 0.55f + flicker) * (1f - dying), 0f, 1f);
        }

        /// <summary>Local light, sound, shake and dust for the grave. Nothing here decides anything.</summary>
        private static void Decorate()
        {
            Beat beat = CurrentBeat;
            int timer = CutsceneSystem.CueTimer;
            if (beat == Beat.Home)
            {
                return;
            }

            Vector2 grave = GraveCenter;
            Vector2 sun = SunCenter();
            float burn = SunBurn();
            Vector3 spiritLight = new Vector3(0.3f, 0.45f, 0.62f);
            Lighting.AddLight(alaudeen.Feet - new Vector2(0f, 30f), spiritLight * alaudeen.Opacity * 1.3f);
            Lighting.AddLight(tariq.Feet - new Vector2(0f, 30f), spiritLight * tariq.Opacity * 1.3f);
            Lighting.AddLight(khalidSpirit.Feet - new Vector2(0f, 26f), spiritLight * khalidSpirit.Opacity * 1.3f);

            if (burn > 0f)
            {
                Lighting.AddLight(sun, new Vector3(1.6f, 0.85f, 0.3f) * burn);
                ShedEmbers(sun, burn);
            }

            // With the sun gone, a grey light holds on the grave so the planting can be seen.
            if (beat == Beat.Planting || (beat == Beat.Breaking && timer > SunDiesTick))
            {
                Lighting.AddLight(grave - new Vector2(0f, 60f), new Vector3(0.52f, 0.55f, 0.6f));
                Lighting.AddLight(grave + new Vector2(0f, 8f), new Vector3(0.4f, 0.42f, 0.44f));
            }

            // The void coming off Khalid while he lives.
            if (khalid.Opacity > 0.3f && timer % 2 == 0)
            {
                Vector2 bodyPoint = khalid.Feet - new Vector2(Main.rand.NextFloat(-12f, 12f), Main.rand.NextFloat(2f, 46f));
                Dust smoke = Dust.NewDustPerfect(bodyPoint, DustID.Smoke, new Vector2(Main.rand.NextFloat(-0.3f, 0.3f), -Main.rand.NextFloat(0.4f, 1.1f)), 110, new Color(34, 20, 52), Main.rand.NextFloat(0.6f, 0.85f));
                smoke.noGravity = true;
                smoke.noLight = true;
                smoke.fadeIn = Main.rand.NextFloat(1.2f, 1.6f);

                Dust shade = Dust.NewDustPerfect(bodyPoint, DustID.Shadowflame, new Vector2(0f, -Main.rand.NextFloat(0.5f, 1.4f)), 60, default, Main.rand.NextFloat(0.7f, 1.1f));
                shade.noGravity = true;
            }

            switch (beat)
            {
                case Beat.SwordGiven:
                    if (timer == GripPassEnd + 46)
                    {
                        SoundEngine.PlaySound(SoundID.Dig with { Pitch = -0.4f, Volume = 0.8f }, red.Feet);
                    }
                    break;

                case Beat.StepsDown:
                    if (timer == 73)
                    {
                        SoundEngine.PlaySound(SoundID.Dig with { Pitch = -0.6f, Volume = 0.7f }, khalid.Feet);
                        KickUpSoil(khalid.Feet, 14);
                    }
                    break;

                case Beat.Strike:
                    if (timer == ThrustTick)
                    {
                        SoundEngine.PlaySound(SoundID.DD2_MonkStaffSwing with { Pitch = -0.3f }, grave);
                        SoundEngine.PlaySound(SoundID.NPCHit1 with { Pitch = -0.6f, Volume = 0.8f }, grave);
                    }
                    break;

                case Beat.SpiritRises:
                    if (timer == 40)
                    {
                        SoundEngine.PlaySound(SoundID.NPCDeath39 with { Pitch = -0.5f, Volume = 0.45f }, grave);
                    }
                    break;

                case Beat.Release:
                    DecorateRelease(timer);
                    break;

                case Beat.Breaking:
                    if (timer == SwordStrikesSunTick)
                    {
                        SoundEngine.PlaySound(SoundID.DD2_BetsyFireballImpact with { Pitch = -0.3f }, sun);
                        SoundEngine.PlaySound(SoundID.Item27 with { Pitch = -0.7f }, sun);
                        UsefulFunctions.ScreenShake(sun, 6f, 24, distanceFalloff: 2000f);
                    }
                    else if (timer == SwordStrikesSunTick + 30 || timer == SwordStrikesSunTick + 52)
                    {
                        SoundEngine.PlaySound(SoundID.Item27 with { Pitch = -0.4f, Volume = 0.8f }, sun);
                    }
                    else if (timer == SunDiesTick)
                    {
                        SoundEngine.PlaySound(SoundID.Item14 with { Pitch = -0.8f }, sun);
                        UsefulFunctions.ScreenShake(sun, 9f, 40, distanceFalloff: 2000f);
                        BurstSun(sun);
                    }
                    else if (timer > SunDiesTick + 55 && timer < SoilRowTicks[2] + 10)
                    {
                        Vector2 surface = new Vector2(grave.X + Main.rand.NextFloat(-38f, 38f), GroundY(grave.X));
                        KickUpSoil(surface, 3);
                        if (timer % 12 == 0)
                        {
                            SoundEngine.PlaySound(SoundID.Dig with { Pitch = -0.7f, PitchVariance = 0.3f, Volume = 0.45f }, surface);
                        }
                    }
                    break;

                case Beat.Planting:
                    int grassTimer = timer - GrassStartTick;
                    if (timer == PlantTick - 6)
                    {
                        SoundEngine.PlaySound(SoundID.Dig with { Pitch = -0.5f }, grave);
                        KickUpSoil(grave, 22);
                    }
                    else if (grassTimer >= 0 && grassTimer % GrassStepTicks == 0 && grassTimer / GrassStepTicks <= GraveHalfWidth)
                    {
                        SoundEngine.PlaySound(SoundID.Grass with { Pitch = -0.2f, Volume = 0.6f }, grave);
                    }
                    break;
            }
        }

        private static void DecorateRelease(int timer)
        {
            if (timer == 20)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Pitch = -0.6f, Volume = 0.6f }, red.Feet);
            }

            foreach (SoulLight light in lights)
            {
                if (light.ReleaseTick != timer || light.SwarmMember > 0)
                {
                    continue;
                }

                if (light.Kind == LightKind.God)
                {
                    SoundEngine.PlaySound(SoundID.NPCDeath39 with { Pitch = -0.7f, Volume = 0.4f }, red.Feet);
                }
                else if (light.Kind == LightKind.Bird)
                {
                    SoundEngine.PlaySound(SoundID.DD2_WyvernScream with { Pitch = 0.1f, Volume = 0.35f }, red.Feet);
                }
            }
        }

        private static void ShedEmbers(Vector2 sun, float burn)
        {
            float flameRadius = SunSize * 0.32f;
            for (int i = 0; i < 3; i++)
            {
                Vector2 direction = Main.rand.NextVector2Unit();
                int dustType = DustID.Torch;
                if (i == 0)
                {
                    dustType = DustID.OrangeTorch;
                }

                Dust ember = Dust.NewDustPerfect(sun + direction * flameRadius * Main.rand.NextFloat(0.8f, 1.1f), dustType, direction * Main.rand.NextFloat(0.6f, 2f), 45, default, Main.rand.NextFloat(0.95f, 1.35f) * (0.5f + burn * 0.5f));
                ember.noGravity = true;
            }

            Vector2 glintDirection = Main.rand.NextVector2Unit();
            Dust glint = Dust.NewDustPerfect(sun + glintDirection * flameRadius, DustID.AncientLight, glintDirection * Main.rand.NextFloat(1.5f, 3.5f), 10, new Color(255, 214, 130), Main.rand.NextFloat(0.55f, 0.9f));
            glint.noGravity = true;
        }

        // The sun dies: a last ring of fire, fast sparks, then dark ash that hangs.
        private static void BurstSun(Vector2 sun)
        {
            for (int i = 0; i < 44; i++)
            {
                Dust flame = Dust.NewDustPerfect(sun + Main.rand.NextVector2Circular(40f, 40f), DustID.Torch, Main.rand.NextVector2Circular(7f, 7f), 40, default, Main.rand.NextFloat(1f, 1.55f));
                flame.noGravity = true;
            }

            for (int i = 0; i < 28; i++)
            {
                Dust spark = Dust.NewDustPerfect(sun, DustID.GoldFlame, Main.rand.NextVector2CircularEdge(1f, 1f) * Main.rand.NextFloat(6f, 12f), 15, default, Main.rand.NextFloat(0.6f, 0.95f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 26; i++)
            {
                Dust ash = Dust.NewDustPerfect(sun + Main.rand.NextVector2Circular(50f, 50f), DustID.Smoke, Main.rand.NextVector2Circular(1.4f, 1.4f), 110, new Color(46, 40, 40), Main.rand.NextFloat(0.55f, 0.8f));
                ash.noGravity = true;
                ash.noLight = true;
                ash.fadeIn = Main.rand.NextFloat(1.3f, 1.7f);
            }
        }

        private static void KickUpSoil(Vector2 groundPoint, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector2 throwVelocity = new Vector2(Main.rand.NextFloat(-1.6f, 1.6f), -Main.rand.NextFloat(0.5f, 2.4f));
                Dust.NewDustPerfect(groundPoint + new Vector2(Main.rand.NextFloat(-8f, 8f), -2f), DustID.Dirt, throwVelocity, 20, default, Main.rand.NextFloat(0.8f, 1.25f));
            }
        }

        // Where a soul is while it still shines. The clock runs from the first tick of Release and on through Breaking.
        private static Vector2 LightPosition(SoulLight light, float clock, Vector2 sun, Vector2 chest, out float angle)
        {
            float age = clock - light.ReleaseTick;
            angle = light.OrbitAngle + age * light.OrbitSpeed;

            // The Godswarm's three share one path for a second and a half, then spread a third of a turn apart.
            if (light.SwarmMember > 0)
            {
                angle += light.SwarmMember * MathHelper.TwoPi / 3f * Ease(age, 90f, 80f);
            }

            Vector2 orbitPoint = sun + new Vector2((float)Math.Cos(angle) * light.OrbitWidth, (float)Math.Sin(angle) * light.OrbitHeight);
            float departure = Ease(age, 0f, 80f);
            float arc = (float)Math.Sin(departure * MathHelper.Pi) * 46f;
            return Vector2.Lerp(chest, orbitPoint, departure) - new Vector2(0f, arc);
        }

        // Called after tiles and NPCs, before projectiles, with no sprite batch open.
        public override void PostDrawTiles()
        {
            if (!IsRunning || red == null || CurrentBeat < Beat.Grave)
            {
                return;
            }

            if (CurrentBeat == Beat.Home)
            {
                Main.spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);
                red.Draw();
                Main.spriteBatch.End();
                return;
            }

            glowTexture ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Particles/circle_05_a", AssetRequestMode.ImmediateLoad);
            int timer = CutsceneSystem.CueTimer;
            Vector2 sun = SunCenter();
            float burn = SunBurn();
            bool sunDead = CurrentBeat > Beat.Breaking || (CurrentBeat == Beat.Breaking && timer >= SunDiesTick);

            // Behind the sun: a pale haze on each spirit, and the souls on the far half of their circle.
            BeginGlow();
            DrawGlow(alaudeen.Feet - new Vector2(0f, 30f), 130f, new Color(70, 110, 160) * (alaudeen.Opacity * 0.5f));
            DrawGlow(tariq.Feet - new Vector2(0f, 30f), 130f, new Color(70, 110, 160) * (tariq.Opacity * 0.5f));
            DrawGlow(khalidSpirit.Feet - new Vector2(0f, 24f), 110f, new Color(70, 110, 160) * (khalidSpirit.Opacity * 0.5f));
            if (!sunDead)
            {
                DrawGlow(sun, SunSize * 2.2f, new Color(120, 52, 14) * (burn * 0.45f));
                DrawLights(sun, false);
            }

            Main.spriteBatch.End();

            if (!sunDead)
            {
                // Two copies half a cycle apart, the front one fading out before either has to restart its flames.
                const float CycleSeconds = 10f;
                float seconds = Main.GameUpdateCount / 60f;
                float backAge = seconds % CycleSeconds;
                float frontAge = (seconds + CycleSeconds * 0.5f) % CycleSeconds;
                float frontOpacity = Math.Abs(backAge - CycleSeconds * 0.5f) / (CycleSeconds * 0.5f);
                float shudder = 0f;
                if (CurrentBeat == Beat.Breaking && timer > SwordStrikesSunTick)
                {
                    shudder = (float)Math.Sin(timer * 2.1f) * 5f;
                }

                UndyingSun.DrawSun(sun, SunSize + shudder, backAge + 2f, burn, 1f);
                UndyingSun.DrawSun(sun, SunSize + shudder, frontAge + 2f, burn, frontOpacity);
            }

            Main.spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);
            alaudeen.Draw();
            tariq.Draw();
            khalidSpirit.Draw();
            khalid.Draw();

            // Behind Red's body, whether it stands beside him or he holds it up.
            if (swordOpacity > 0f)
            {
                Color swordLight = Lighting.GetColor(swordGrip.ToTileCoordinates()) * swordOpacity;
                PlantedVigil.DrawSword(Main.spriteBatch, swordGrip, swordAngle, swordLight);

                // This pass is over the tiles, so the ground around a buried point is drawn again on top of it.
                Vector2 bladePoint = swordGrip + swordAngle.ToRotationVector2() * PlantedVigil.GripToPoint;
                Point pointTile = bladePoint.ToTileCoordinates();
                for (int x = pointTile.X - 1; x <= pointTile.X + 1; x++)
                {
                    for (int y = pointTile.Y - 1; y <= pointTile.Y + 1; y++)
                    {
                        Tile ground = Main.tile[x, y];
                        if (!ground.HasTile || !Main.tileSolid[ground.TileType])
                        {
                            continue;
                        }

                        Main.instance.LoadTiles(ground.TileType);
                        Vector2 groundPosition = new Vector2(x, y) * 16f - Main.screenPosition;
                        Rectangle groundFrame = new Rectangle(ground.TileFrameX, ground.TileFrameY, 16, 16);
                        Main.spriteBatch.Draw(TextureAssets.Tile[ground.TileType].Value, groundPosition, groundFrame, Lighting.GetColor(x, y));
                    }
                }
            }

            red.Draw();

            if (spearOpacity > 0f)
            {
                // Valediction's sprite points up and right like the sword's, and is held by the middle.
                Main.instance.LoadItem(ModContent.ItemType<Valediction>());
                Texture2D spearTexture = TextureAssets.Item[ModContent.ItemType<Valediction>()].Value;
                Color spearLight = Lighting.GetColor(spearGrip.ToTileCoordinates()) * spearOpacity;
                Main.spriteBatch.Draw(spearTexture, spearGrip - Main.screenPosition, null, spearLight, spearAngle + MathHelper.PiOver4, spearTexture.Size() * 0.5f, SpearScale, SpriteEffects.None, 0f);
            }

            if (CurrentBeat == Beat.Breaking)
            {
                DrawCracks(sun, timer);
                DrawFallingSoil(sun, timer);
            }

            Main.spriteBatch.End();

            BeginGlow();
            if (!sunDead)
            {
                DrawLights(sun, true);
            }
            else if (CurrentBeat == Beat.Breaking && timer < SunDiesTick + 24)
            {
                float flash = 1f - (timer - SunDiesTick) / 24f;
                DrawGlow(sun, 260f + (1f - flash) * 260f, new Color(255, 190, 110) * (flash * flash));
            }

            Main.spriteBatch.End();
        }

        private static void BeginGlow()
        {
            Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);
        }

        private static void DrawGlow(Vector2 worldCenter, float diameter, Color color)
        {
            Texture2D glow = glowTexture.Value;
            Main.spriteBatch.Draw(glow, worldCenter - Main.screenPosition, null, color, 0f, glow.Size() * 0.5f, diameter / glow.Width, SpriteEffects.None, 0f);
        }

        /// <summary>The souls on one side of the sun, so they pass behind it and then in front.</summary>
        private static void DrawLights(Vector2 sun, bool nearSide)
        {
            if (CurrentBeat < Beat.Release)
            {
                return;
            }

            float clock = CutsceneSystem.CueTimer;
            if (CurrentBeat == Beat.Breaking)
            {
                clock += ReleaseTicks;
            }

            Vector2 chest = red.Feet - new Vector2(0f, 26f);
            foreach (SoulLight light in lights)
            {
                float age = clock - light.ReleaseTick;
                if (age < 0f)
                {
                    continue;
                }

                Vector2 position = LightPosition(light, clock, sun, chest, out float angle);
                bool lightIsNear = Math.Sin(angle) >= 0f || age < 80f;
                if (lightIsNear != nearSide)
                {
                    continue;
                }

                float strength = Ease(age, 0f, 20f);
                if (!nearSide)
                {
                    strength *= 0.6f;
                }

                // A wide soft halo in its colour, and a small pale heart. A god's heart keeps more of its own colour.
                DrawGlow(position, light.Size * 3.4f, light.Color * (strength * 0.55f));
                if (light.Kind != LightKind.Bird)
                {
                    float paleness = 0.6f;
                    if (light.Kind == LightKind.God)
                    {
                        paleness = 0.12f;
                    }

                    DrawGlow(position, light.Size * 1.2f, Color.Lerp(light.Color, Color.White, paleness) * strength);
                    continue;
                }

                Texture2D birdTexture = TextureAssets.Npc[light.BirdType].Value;
                int frameCount = Main.npcFrameCount[light.BirdType];
                int frameIndex = (int)(age / 6f) % frameCount;
                Rectangle birdFrame = birdTexture.Frame(1, frameCount, 0, frameIndex);
                SpriteEffects flip = SpriteEffects.None;
                if (Math.Sin(angle) < 0f)
                {
                    flip = SpriteEffects.FlipHorizontally;
                }

                Main.spriteBatch.Draw(birdTexture, position - Main.screenPosition, birdFrame, Color.White * (strength * 0.9f), 0f, birdFrame.Size() * 0.5f, 0.4f, flip, 0f);
            }
        }

        private static void DrawCracks(Vector2 sun, int timer)
        {
            float growth = MathHelper.Clamp((timer - SwordStrikesSunTick) / 50f, 0f, 1f);
            if (growth <= 0f || timer >= SunDiesTick)
            {
                return;
            }

            float radius = SunSize * 0.42f;
            foreach (Vector2[] crack in cracks)
            {
                float reach = growth * (crack.Length - 1);
                for (int i = 0; i < crack.Length - 1 && i < reach; i++)
                {
                    float segmentPart = MathHelper.Clamp(reach - i, 0f, 1f);
                    Vector2 segmentStart = sun + crack[i] * radius;
                    Vector2 segmentEnd = sun + Vector2.Lerp(crack[i], crack[i + 1], segmentPart) * radius;
                    float width = 4f - i * 0.6f;
                    Utils.DrawLine(Main.spriteBatch, segmentStart, segmentEnd, new Color(12, 6, 8), new Color(12, 6, 8), width);
                    Utils.DrawLine(Main.spriteBatch, segmentStart, segmentEnd, new Color(255, 236, 190), new Color(255, 200, 120), width * 0.4f);
                }
            }
        }

        /// <summary>Every soul, from where it was when the sun died: its light goes out and it drops into the grave as soil.</summary>
        private static void DrawFallingSoil(Vector2 sun, int timer)
        {
            float fallClock = timer - SunDiesTick;
            if (fallClock < 0f)
            {
                return;
            }

            Vector2 grave = GraveCenter;
            Vector2 chest = red.Feet - new Vector2(0f, 26f);
            float surfaceY = GroundY(grave.X);
            Color soilColor = new Color(151, 107, 75);
            Texture2D pixel = TextureAssets.MagicPixel.Value;
            Rectangle pixelSource = new Rectangle(0, 0, 1, 1);

            foreach (SoulLight light in lights)
            {
                Vector2 start = LightPosition(light, ReleaseTicks + SunDiesTick, sun, chest, out _);

                // The larger souls break into a handful of clods.
                int pieces = 1;
                if (light.Kind != LightKind.Small)
                {
                    pieces = 14;
                }

                for (int piece = 0; piece < pieces; piece++)
                {
                    float fallTime = Math.Max(0f, fallClock - 18f - (light.FallDelay + piece * 5) % 110);
                    Vector2 scatter = Vector2.Zero;
                    if (pieces > 1)
                    {
                        scatter = (piece * 2.4f).ToRotationVector2() * (4f + piece * 1.6f);
                    }

                    // 0.1px per tick squared: about a second from the sun's height down to the grave.
                    float fallenY = start.Y + scatter.Y + 0.05f * fallTime * fallTime;
                    if (fallenY >= surfaceY)
                    {
                        continue;
                    }

                    float landingX = grave.X + (light.LandingX + scatter.X) * 0.9f;
                    float fallenX = MathHelper.Lerp(start.X + scatter.X, landingX, MathHelper.Clamp(fallTime / 55f, 0f, 1f));
                    Vector2 position = new Vector2(fallenX, fallenY);
                    float goneOut = MathHelper.Clamp(fallClock / 18f, 0f, 1f);
                    Color lit = Lighting.GetColor(position.ToTileCoordinates()).MultiplyRGB(soilColor);
                    Color color = Color.Lerp(light.Color, lit, goneOut);
                    float grain = 3f + light.LandingX * light.LandingX % 2f;
                    Main.spriteBatch.Draw(pixel, position - Main.screenPosition, pixelSource, color, 0f, new Vector2(0.5f), grain, SpriteEffects.None, 0f);
                }
            }
        }

        public override void OnWorldLoad()
        {
            scriptRunning = false;
            resumeTimer = 0;
        }

        public override void OnWorldUnload()
        {
            scriptRunning = false;
            red = null;
        }
    }

    /// <summary>The real players stay where they were, so they are hidden in case that is in the picture. The scene's own copy
    /// of Red is not one of Main.player and still draws.</summary>
    public class LastPallbearerPlayer : ModPlayer
    {
        public override void HideDrawLayers(PlayerDrawSet drawInfo)
        {
            if (Main.gameMenu || !LastPallbearerScene.HidesPlayers || Main.player[Player.whoAmI] != Player)
            {
                return;
            }

            foreach (PlayerDrawLayer layer in PlayerDrawLayerLoader.Layers)
            {
                layer.Hide();
            }
        }
    }
}
