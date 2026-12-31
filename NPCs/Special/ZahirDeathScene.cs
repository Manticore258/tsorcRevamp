using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles;
using tsorcRevamp.NPCs.Bosses.SuperHardMode;
using tsorcRevamp.Systems;

namespace tsorcRevamp.NPCs.Special
{
    /// <summary>
    /// Zahir's first defeat: his last words, the Undying Sun leaving him and coming down to Red, dawn over places from the
    /// journey, Asha and Bodhi in the village, then the credits. The server runs the script; clients follow CutsceneSystem's
    /// packets and the synced actors.
    /// </summary>
    public class ZahirDeathScene : ModSystem
    {
        private const string SceneId = "Zahir.Death";
        private const int MaxSceneTicks = 60 * 120;

        private const int CameraInTicks = 45;
        private const int WordsDelayTicks = 75;
        private const int WordsAutoTicks = 60 * 12;
        private const float WordsZoom = 1.3f;

        // The line over black, once the sun rests in Red's hands and before the dawn.
        private const int HandsDelayTicks = 30;
        private const int HandsLineTicks = 60 * 9;

        private const int CutTicks = 45;
        private const int ShotRevealDelay = 6;
        private const float ViewWidthTiles = 130f;
        private const float ViewHeightTiles = 80f;

        // In-game minutes run this many times faster while the shots play, so the light visibly grows.
        private const double DawnTimeRate = 8.0;

        // Bodhi and Asha stand on the grass outside his house, between his door and the fountain. Legacy tiles.
        private const float BodhiStandTile = 4255.4f;
        private const float AshaStandTile = 4258f;

        private enum Stage : byte
        {
            Idle,
            LastWords,
            SunFalls,
            SunInHands,
            DawnShots,
            Closing,
        }

        // One camera move: it opens on Start and glides to End. Points are world pixels. ClockTime is ticks after 4:30 AM.
        private struct DawnShot
        {
            public Vector2 Start;
            public Vector2 End;
            public double ClockTime;
            public int Ticks;
            public float Zoom;
        }

        // All of these belong to the server or single player.
        private static Stage stage = Stage.Idle;
        private static int stageTimer;
        private static int leadPlayer = -1;
        private static int zahirIndex = -1;
        private static int sunIndex = -1;
        private static int shotIndex;
        private static bool testRun;
        private static readonly List<DawnShot> shots = new List<DawnShot>();

        // The journey's places and the villagers' marks were framed on the adventure map; Remix moved some of that ground.
        private static bool OnJourneyMap => tsorcRevampWorld.OnlyAdventureMap && !tsorcRevampWorld.RemixMap;

        /// <summary>True on every machine while the scene plays, because the scene id is synced.</summary>
        public static bool IsRunning => CutsceneSystem.IsActive && CutsceneSystem.SceneId == SceneId;

        /// <summary>Whether a killing blow on Zahir right now should open the scene. Reads synced values only.</summary>
        public static bool CanPlay()
        {
            bool firstDefeat = !tsorcRevampWorld.PrimordialAge && !tsorcRevampWorld.BossDefeated(ModContent.NPCType<Gwyn>());
            return firstDefeat && !CutsceneSystem.IsActive && ClosestLivingPlayer(Vector2.Zero) >= 0;
        }

        private static int ClosestLivingPlayer(Vector2 worldPoint)
        {
            int closestPlayer = -1;
            float closestDistance = float.MaxValue;
            foreach (Player player in Main.ActivePlayers)
            {
                float distance = player.Distance(worldPoint);
                if (!player.dead && distance < closestDistance)
                {
                    closestPlayer = player.whoAmI;
                    closestDistance = distance;
                }
            }

            return closestPlayer;
        }

        /// <summary>Direction from an NPC to the player nearest to it, on any machine.</summary>
        public static int FacingToward(NPC npc)
        {
            int playerIndex = ClosestLivingPlayer(npc.Center);
            if (playerIndex >= 0 && Main.player[playerIndex].Center.X < npc.Center.X)
            {
                return -1;
            }

            return 1;
        }

        /// <summary>Bodhi, and Asha once rescued, hold still from the first tick until their shot is over.</summary>
        public static bool HoldsVillager(NPC npc)
        {
            bool playsPart = npc.type == NPCID.ArmsDealer || npc.type == NPCID.Mechanic;
            return playsPart && OnJourneyMap && IsRunning;
        }

        /// <summary>Server or single player: Zahir has just taken the killing blow and is standing at 1 life.</summary>
        internal static void StartFor(Gwyn zahir)
        {
            zahirIndex = zahir.NPC.whoAmI;
            testRun = false;
            Begin(ClosestLivingPlayer(zahir.NPC.Center), CutsceneFocus.OnNpc(zahirIndex));
            CutsceneSystem.SetZoom(WordsZoom, CameraInTicks);
            EnterStage(Stage.LastWords);
        }

        /// <summary>Debug replay without Zahir: opens with the Undying Sun appearing beside the player.</summary>
        internal static bool StartTest(Player player)
        {
            if (CutsceneSystem.IsActive || Main.netMode == NetmodeID.MultiplayerClient)
            {
                return false;
            }

            zahirIndex = -1;
            testRun = true;
            Begin(player.whoAmI, CutsceneFocus.OnPlayer(player.whoAmI));
            ReleaseSun(player.Center + new Vector2(player.direction * 400f, -20f));
            return true;
        }

        private static void Begin(int lead, CutsceneFocus focus)
        {
            leadPlayer = lead;
            sunIndex = -1;
            BuildShots();

            CutsceneCast cast = new CutsceneCast { LeadPlayer = lead, AllowSkip = true, CameraInTicks = CameraInTicks };
            foreach (Player player in Main.ActivePlayers)
            {
                cast.Players.Add(player.whoAmI);
            }

            CutsceneSystem.Start(SceneId, MaxSceneTicks, focus, -1, cast);

            if (!OnJourneyMap)
            {
                return;
            }

            // They face left, toward the rising sun. Sent to their marks now, long before the camera arrives.
            StoryCutscenes.PlaceVillager(NPCID.ArmsDealer, "Cutscenes.Speakers.Bodhi", BodhiStandTile, StoryCutscenes.VillageRowY, -1);
            if (NPC.savedMech)
            {
                StoryCutscenes.PlaceVillager(NPCID.Mechanic, "Cutscenes.Speakers.Asha", AshaStandTile, StoryCutscenes.VillageRowY, -1);
            }
        }

        private static void EnterStage(Stage nextStage)
        {
            stage = nextStage;
            stageTimer = 0;
        }

        private static void BuildShots()
        {
            shots.Clear();
            shotIndex = 0;

            if (OnJourneyMap)
            {
                // Nora Sea's sky houses, the dragon's bones in the desert, the Jungle Ruins, then Ashen Peak Village.
                AddLegacyShot(new Vector2(342f, 852f), new Vector2(358f, 846f), 2400, 260, 1f);
                AddLegacyShot(new Vector2(2174f, 734f), new Vector2(2158f, 728f), 4600, 260, 1f);
                AddLegacyShot(new Vector2(6200f, 880f), new Vector2(6200f, 868f), 6800, 260, 1f);
                AddLegacyShot(new Vector2(4257f, 698f), new Vector2(4257f, 708f), 9000, 420, 1.35f);
                return;
            }

            // Remix and ordinary worlds have none of those places as framed here, so dawn breaks over the world's spawn.
            Vector2 home = new Vector2(Main.spawnTileX, Main.spawnTileY - 6) * 16f;
            shots.Add(new DawnShot { Start = home - new Vector2(0f, 160f), End = home, ClockTime = 6000, Ticks = 420, Zoom = 1f });
        }

        private static void AddLegacyShot(Vector2 startTile, Vector2 endTile, double clockTime, int ticks, float zoom)
        {
            shots.Add(new DawnShot
            {
                Start = ExpandedWorldTransform.MapTile(startTile) * 16f,
                End = ExpandedWorldTransform.MapTile(endTile) * 16f,
                ClockTime = clockTime,
                Ticks = ticks,
                Zoom = zoom,
            });
        }

        public override void PostUpdateNPCs()
        {
            if (stage == Stage.Idle || Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            // Normal end, or something else stopped the scene. Either way Zahir must not be left standing at 1 life.
            if (!IsRunning)
            {
                KillZahir();
                RemoveSun();
                EnterStage(Stage.Idle);
                return;
            }

            if (CutsceneSystem.SkipRequested && stage != Stage.Closing)
            {
                KillZahir();
                RollCredits();
                return;
            }

            stageTimer++;
            switch (stage)
            {
                case Stage.LastWords:
                    // Removed without dying, by a debug tool for instance: there is no ending to show.
                    if (!Main.npc[zahirIndex].active || Main.npc[zahirIndex].ModNPC is not Gwyn)
                    {
                        CutsceneSystem.Stop(SceneId);
                    }
                    else if (stageTimer == WordsDelayTicks)
                    {
                        CutsceneSystem.ShowLine(CutsceneLine.FromNpc(zahirIndex, "Cutscenes.Speakers.Zahir", "Cutscenes.Zahir.Dying"), WordsAutoTicks);
                    }
                    else if (stageTimer > WordsDelayTicks && CutsceneSystem.LineFinished)
                    {
                        CutsceneSystem.ClearLine();
                        ReleaseSun(Main.npc[zahirIndex].Center);
                    }
                    break;

                case Stage.SunFalls:
                    if (stageTimer == UndyingSun.GatherTicks)
                    {
                        KillZahir();
                        CutsceneSystem.SetZoom(1f, UndyingSun.RiseTicks);
                    }
                    else if (stageTimer == UndyingSun.FadeStartTick)
                    {
                        CutsceneSystem.SetFade(1f, CutTicks);
                    }
                    else if (stageTimer == UndyingSun.FadeStartTick + CutTicks)
                    {
                        RemoveSun();
                        EnterStage(Stage.SunInHands);
                    }
                    break;

                case Stage.SunInHands:
                    if (stageTimer == HandsDelayTicks)
                    {
                        CutsceneSystem.ShowLine(CutsceneLine.FromNarration("Cutscenes.Zahir.SunInHands"), HandsLineTicks);
                    }
                    else if (stageTimer > HandsDelayTicks && CutsceneSystem.LineFinished)
                    {
                        CutsceneSystem.ClearLine();
                        EnterStage(Stage.DawnShots);
                        OpenShot();
                    }
                    break;

                case Stage.DawnShots:
                    RunShot();
                    break;
            }
        }

        private static void ReleaseSun(Vector2 origin)
        {
            sunIndex = NPC.NewNPC(new EntitySource_Misc("Zahir's death"), (int)origin.X, (int)origin.Y, ModContent.NPCType<UndyingSun>(), 0, leadPlayer, 0f, origin.X, origin.Y);
            CutsceneSystem.SetFocus(CutsceneFocus.OnNpc(sunIndex), 40);
            SendShotSections(0);
            EnterStage(Stage.SunFalls);
        }

        private static void KillZahir()
        {
            if (zahirIndex >= 0 && Main.npc[zahirIndex].active && Main.npc[zahirIndex].ModNPC is Gwyn zahir)
            {
                zahir.FinishFarewell();
            }

            zahirIndex = -1;
        }

        private static void RemoveSun()
        {
            if (sunIndex < 0)
            {
                return;
            }

            NPC sun = Main.npc[sunIndex];
            if (sun.active && sun.type == ModContent.NPCType<UndyingSun>())
            {
                sun.active = false;
                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, sunIndex);
                }
            }

            sunIndex = -1;
        }

        // Clients only hold the map around their own player, so each view is sent one shot ahead of the camera.
        private static void SendShotSections(int shot)
        {
            if (shot >= shots.Count)
            {
                return;
            }

            Vector2 centerTile = shots[shot].End / 16f;
            Rectangle view = new Rectangle((int)(centerTile.X - ViewWidthTiles / 2f), (int)(centerTile.Y - ViewHeightTiles / 2f), (int)ViewWidthTiles, (int)ViewHeightTiles);
            PrimordialWorldSystem.SendSections(view);
        }

        /// <summary>Behind the black: cut the camera, set the hour and clear the weather.</summary>
        private static void OpenShot()
        {
            DawnShot shot = shots[shotIndex];
            CutsceneSystem.SetFocus(CutsceneFocus.AtPoint(shot.Start), 0);
            CutsceneSystem.SetZoom(1f, 0);
            SendShotSections(shotIndex + 1);

            Main.dayTime = true;
            Main.time = shot.ClockTime;
            Main.eclipse = false;
            Main.StopRain();
            if (Main.netMode == NetmodeID.Server)
            {
                NetMessage.SendData(MessageID.WorldData);
            }
        }

        private static void RunShot()
        {
            DawnShot shot = shots[shotIndex];
            bool lastShot = shotIndex == shots.Count - 1;

            // The glide starts a few ticks after the cut, once every client's camera has reached the new place.
            if (stageTimer == ShotRevealDelay)
            {
                CutsceneSystem.SetFocus(CutsceneFocus.AtPoint(shot.End), shot.Ticks);
                CutsceneSystem.SetZoom(shot.Zoom, shot.Ticks);
                CutsceneSystem.SetFade(0f, CutTicks);
            }

            // The last shot has no cut: the credits darken over it.
            if (lastShot)
            {
                if (stageTimer == shot.Ticks)
                {
                    RollCredits();
                }
                return;
            }

            if (stageTimer == shot.Ticks - CutTicks)
            {
                CutsceneSystem.SetFade(1f, CutTicks);
            }
            else if (stageTimer == shot.Ticks)
            {
                shotIndex++;
                stageTimer = 0;
                OpenShot();
            }
        }

        /// <summary>Starts everyone's credits over the current picture, and ends the scene once they are fully black.</summary>
        private static void RollCredits()
        {
            EnterStage(Stage.Closing);
            CutsceneSystem.SetSkipAllowed(false);
            CutsceneSystem.ClearLine();

            bool rolling = true;
            if (testRun)
            {
                CreditsRoll.StartForEveryone(0);
            }
            else
            {
                rolling = CreditsRoll.StartAfterGwyn(0);
            }

            if (!rolling)
            {
                CutsceneSystem.SetFade(0f, CutTicks);
            }

            CutsceneSystem.FinishIn(CreditsRoll.FadeInTicks + 30);
        }

        // Runs on every machine, so clients' skies brighten at the same pace between the hours the server sends.
        public override void ModifyTimeRate(ref double timeRate, ref double tileUpdateRate, ref double eventUpdateRate)
        {
            if (IsRunning && Main.dayTime && !tsorcRevampWorld.SuperHardMode)
            {
                timeRate = DawnTimeRate;
            }
        }

        public override void OnWorldLoad()
        {
            EnterStage(Stage.Idle);
        }

        public override void OnWorldUnload()
        {
            EnterStage(Stage.Idle);
        }
    }

    /// <summary>Silence from Zahir's last words until the Ending theme, at Khalid's grave, and while The First Dawn opens in the village. Music slot 0 is vanilla's silence.</summary>
    public class ZahirDeathSilence : ModSceneEffect
    {
        public override int Music => 0;
        public override SceneEffectPriority Priority => SceneEffectPriority.BossHigh;

        public override bool IsSceneEffectActive(Player player)
        {
            return ((ZahirDeathScene.IsRunning || LastPallbearerScene.IsRunning) && !CreditsRoll.IsShowing) || PrimordialWorldSystem.OpeningRunning;
        }
    }

    /// <summary>
    /// The burning sun with the void at its heart. It gathers out of Zahir as he burns, rises, comes down to Red and stays
    /// above their hands. ai[0] = the player who receives it, ai[1] = age in ticks, ai[2] and ai[3] = where it appeared.
    /// Its place and size depend only on those, so every machine draws the same path.
    /// </summary>
    public class UndyingSun : ModNPC
    {
        public const int GatherTicks = 100;
        public const int RiseTicks = 90;
        private const int HangTicks = 50;
        private const int DescendTicks = 210;
        private const int HeldTicks = 60;
        private const int RiseEndTick = GatherTicks + RiseTicks;
        private const int DescendStartTick = RiseEndTick + HangTicks;
        private const int ArrivalTick = DescendStartTick + DescendTicks;
        public const int FadeStartTick = ArrivalTick + HeldTicks;

        private const float RiseHeight = 170f;
        private const float HeldHeight = 62f;

        // Quad size in pixels, flames included. The black core is 22% of it.
        private const float FullSize = 360f;
        private const float GatheredScale = 0.4f;
        private const float HeldScale = 0.4f;

        private static Asset<Effect> sunEffect;
        private static Asset<Texture2D> flameNoise;
        private static Asset<Texture2D> detailNoise;

        private Player Receiver => Main.player[(int)NPC.ai[0]];
        private int Age => (int)NPC.ai[1];
        private Vector2 Origin => new Vector2(NPC.ai[2], NPC.ai[3]);

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetStaticDefaults()
        {
            NPCID.Sets.NPCBestiaryDrawModifiers hiddenFromBestiary = new NPCID.Sets.NPCBestiaryDrawModifiers();
            hiddenFromBestiary.Hide = true;
            NPCID.Sets.NPCBestiaryDrawOffset.Add(Type, hiddenFromBestiary);
        }

        public override void SetDefaults()
        {
            NPC.width = 40;
            NPC.height = 40;
            NPC.aiStyle = -1;
            NPC.damage = 0;
            NPC.lifeMax = 1000;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.dontTakeDamage = true;
            NPC.dontTakeDamageFromHostiles = true;
            NPC.knockBackResist = 0f;
            NPC.npcSlots = 0f;
            NPC.chaseable = false;
            NPC.ShowNameOnHover = false;
            NPC.netAlways = true;
        }

        public override bool CheckActive()
        {
            return false;
        }

        public override bool? DrawHealthBar(byte hbPosition, ref float scale, ref Vector2 position)
        {
            return false;
        }

        public override void AI()
        {
            // Only the death scene owns this. Anything left over, such as from a save mid-scene, goes out.
            if (!ZahirDeathScene.IsRunning && Main.netMode != NetmodeID.MultiplayerClient)
            {
                NPC.active = false;
                NPC.netUpdate = true;
                return;
            }

            NPC.timeLeft = 600;
            NPC.velocity = Vector2.Zero;
            Vector2 previousCenter = NPC.Center;

            Vector2 apex = Origin - new Vector2(0f, RiseHeight);
            Vector2 heldPoint = Receiver.Center - new Vector2(0f, HeldHeight);
            float rise = MathHelper.Clamp((Age - GatherTicks) / (float)RiseTicks, 0f, 1f);
            float descent = MathHelper.Clamp((Age - DescendStartTick) / (float)DescendTicks, 0f, 1f);

            if (descent <= 0f)
            {
                NPC.Center = Vector2.SmoothStep(Origin, apex, rise);
                float gather = MathHelper.Clamp(Age / (float)GatherTicks, 0f, 1f);
                NPC.scale = MathHelper.SmoothStep(0f, GatheredScale, gather) + MathHelper.SmoothStep(0f, 1f - GatheredScale, rise);
            }
            else
            {
                NPC.Center = Vector2.SmoothStep(apex, heldPoint, descent);
                NPC.scale = MathHelper.SmoothStep(1f, HeldScale, descent);
            }

            if (!Main.dedServ)
            {
                Decorate(NPC.Center - previousCenter);
            }

            NPC.ai[1]++;
        }

        // Local dust, light, sound and shake for each beat.
        private void Decorate(Vector2 movement)
        {
            Lighting.AddLight(NPC.Center, new Vector3(1.6f, 0.85f, 0.3f) * NPC.scale * 1.4f);

            if (Age == 0)
            {
                SoundEngine.PlaySound(SoundID.DD2_BetsyFlameBreath with { Volume = 0.8f, Pitch = -0.4f }, NPC.Center);
            }
            else if (Age == GatherTicks)
            {
                SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.9f, Pitch = -0.5f }, NPC.Center);
                UsefulFunctions.ScreenShake(NPC.Center, 6f, 30, distanceFalloff: 2000f);
                DeathBurst();
            }
            else if (Age == ArrivalTick)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.7f, Pitch = -0.5f }, NPC.Center);
            }

            float flameRadius = FullSize * NPC.scale * 0.32f;

            if (Age < GatherTicks)
            {
                // His body burns: fire climbs off him and is drawn into the sun. Emission grows from 2 to 6 per tick.
                int bodyCount = 2 + Age * 4 / GatherTicks;
                for (int i = 0; i < bodyCount; i++)
                {
                    Vector2 bodyPoint = Origin + new Vector2(Main.rand.NextFloat(-16f, 16f), Main.rand.NextFloat(-24f, 26f));
                    Vector2 inward = (NPC.Center - bodyPoint) * 0.05f;
                    int dustType = DustID.Torch;
                    if (i % 2 == 0)
                    {
                        dustType = DustID.GoldFlame;
                    }

                    Dust bodyFlame = Dust.NewDustPerfect(bodyPoint, dustType, inward - new Vector2(0f, Main.rand.NextFloat(0.6f, 2f)), 40, default, Main.rand.NextFloat(1f, 1.5f));
                    bodyFlame.noGravity = true;
                }
            }

            // Embers shed along the path it moved this tick, so a fast descent still leaves an unbroken trail.
            for (int i = 0; i < 3; i++)
            {
                Vector2 direction = Main.rand.NextVector2Unit();
                Vector2 emberPoint = NPC.Center - movement * Main.rand.NextFloat() + direction * flameRadius * Main.rand.NextFloat(0.8f, 1.1f);
                int dustType = DustID.Torch;
                if (i == 0)
                {
                    dustType = DustID.OrangeTorch;
                }

                Dust ember = Dust.NewDustPerfect(emberPoint, dustType, direction * Main.rand.NextFloat(0.6f, 2f) - movement * 0.1f, 45, default, Main.rand.NextFloat(0.95f, 1.35f));
                ember.noGravity = true;
            }

            Vector2 glintDirection = Main.rand.NextVector2Unit();
            Dust glint = Dust.NewDustPerfect(NPC.Center + glintDirection * flameRadius, DustID.AncientLight, glintDirection * Main.rand.NextFloat(1.5f, 3.5f), 10, new Color(255, 214, 130), Main.rand.NextFloat(0.55f, 0.9f));
            glint.noGravity = true;
        }

        // The moment he is gone: fire outward, a faster gold edge, then ash that lingers and drifts up.
        private void DeathBurst()
        {
            for (int i = 0; i < 40; i++)
            {
                Dust flame = Dust.NewDustPerfect(Origin + Main.rand.NextVector2Circular(14f, 24f), DustID.Torch, Main.rand.NextVector2Circular(6f, 6f), 40, default, Main.rand.NextFloat(1f, 1.55f));
                flame.noGravity = true;
            }

            for (int i = 0; i < 24; i++)
            {
                Dust spark = Dust.NewDustPerfect(Origin, DustID.GoldFlame, Main.rand.NextVector2CircularEdge(1f, 1f) * Main.rand.NextFloat(6f, 11f), 15, default, Main.rand.NextFloat(0.6f, 0.95f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 16; i++)
            {
                Dust ash = Dust.NewDustPerfect(Origin + Main.rand.NextVector2Circular(16f, 24f), DustID.Smoke, new Vector2(Main.rand.NextFloat(-0.8f, 0.8f), -Main.rand.NextFloat(0.5f, 1.8f)), 120, new Color(70, 56, 50), Main.rand.NextFloat(0.55f, 0.8f));
                ash.noGravity = true;
                ash.noLight = true;
                ash.fadeIn = Main.rand.NextFloat(1.3f, 1.7f);
            }
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            float size = FullSize * NPC.scale;
            if (size < 8f)
            {
                return false;
            }

            Main.spriteBatch.End();
            DrawSun(NPC.Center, size, Age / 60f, 1f, 1f);

            // Hands the NPC pass back the same batch RestartSpritebatch would.
            Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
            return false;
        }

        /// <summary>The sun itself, in its own sprite batch: call it with none open. Size is the whole quad in pixels, age is
        /// in seconds and must stay under 15, and burn darkens the fire from 1 (alight) to 0 (black).</summary>
        internal static void DrawSun(Vector2 worldCenter, float size, float ageSeconds, float burn, float opacity)
        {
            sunEffect ??= ModContent.Request<Effect>("tsorcRevamp/Effects/UndyingSun", AssetRequestMode.ImmediateLoad);
            flameNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/SmoothNoise", AssetRequestMode.ImmediateLoad);
            detailNoise ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Noise/Turbulence_06-512x512", AssetRequestMode.ImmediateLoad);

            Main.spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearWrap, DepthStencilState.None, RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);

            GraphicsDevice graphicsDevice = Main.instance.GraphicsDevice;
            Texture previousTexture = graphicsDevice.Textures[1];
            SamplerState previousSampler = graphicsDevice.SamplerStates[1];
            try
            {
                graphicsDevice.Textures[1] = detailNoise.Value;
                graphicsDevice.SamplerStates[1] = SamplerState.LinearWrap;

                // 3px blocks at full size, never under 2px.
                float blockCount = size / Math.Max(2f, size / 120f);

                Effect effect = sunEffect.Value;
                effect.CurrentTechnique = effect.Techniques["UndyingSun"];
                effect.Parameters["EmberColor"].SetValue(new Color(168, 38, 8).ToVector3() * burn);
                effect.Parameters["FlameColor"].SetValue(new Color(255, 122, 18).ToVector3() * burn);
                effect.Parameters["HeatColor"].SetValue(new Color(255, 224, 138).ToVector3() * burn);
                effect.Parameters["Opacity"].SetValue(opacity);
                effect.Parameters["Age"].SetValue(ageSeconds);
                effect.Parameters["PixelGrid"].SetValue(new Vector4(blockCount, blockCount, 1f / blockCount, 1f / blockCount));
                effect.CurrentTechnique.Passes[0].Apply();

                Texture2D quad = flameNoise.Value;
                Vector2 quadScale = new Vector2(size / quad.Width, size / quad.Height);
                Main.EntitySpriteDraw(quad, worldCenter - Main.screenPosition, null, Color.White, 0f, quad.Size() * 0.5f, quadScale, SpriteEffects.None, 0);
            }
            finally
            {
                graphicsDevice.Textures[1] = previousTexture;
                graphicsDevice.SamplerStates[1] = previousSampler;
            }

            Main.spriteBatch.End();
        }
    }
}
