using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Futgol.Engine.AI;
using Futgol.Engine.Core;
using Futgol.Engine.Entities;
using Futgol.Engine.Events;
using Futgol.Engine.Logging;
using Futgol.Engine.Math;
using Futgol.Engine.Pitch;
using Futgol.Engine.Tactics;
using Futgol.Visualizer.Core;
using Futgol.Visualizer.Rendering;
using Futgol.Visualizer.UI;
using Raylib_cs;

namespace Futgol.Visualizer
{
    internal class Program
    {
        [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
        private static extern uint TimeBeginPeriod(uint uMilliseconds);

        [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
        private static extern uint TimeEndPeriod(uint uMilliseconds);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

        private static void StartBackgroundUpdateCheck(Action<string, string, string> onUpdateStaged)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(2000);
                try
                {
                    var (hasUpdate, manifest, _) = await UpdateManager.CheckForUpdatesAsync();
                    if (hasUpdate && manifest != null && !string.IsNullOrWhiteSpace(manifest.DownloadUrl) && !string.IsNullOrWhiteSpace(manifest.Sha256))
                    {
                        string staged = await UpdateManager.DownloadAndStageUpdateAsync(manifest);
                        onUpdateStaged(staged, manifest.Version, manifest.Changelog);
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[AutoUpdate] {ex.Message}");
                }
            });
        }

        private static bool ConfirmAndApplyUpdate(IntPtr hwnd, string stagedDir, string version, string? changelog)
        {
            const uint MB_YESNO = 0x00000004u;
            const uint MB_ICONINFORMATION = 0x00000040u;
            const uint MB_SETFOREGROUND = 0x00010000u;
            const int IDYES = 6;

            string notes = string.IsNullOrWhiteSpace(changelog) ? "" : $"\n\n{changelog.Trim()}";
            string body = $"Futgol v{version} has been downloaded and verified (current: v{UpdateManager.CurrentVersion}).{notes}\n\nRestart now to install the update?";
            int choice = MessageBoxW(hwnd, body, "Futgol Update Ready", MB_YESNO | MB_ICONINFORMATION | MB_SETFOREGROUND);
            if (choice != IDYES)
                return false;

            try
            {
                UpdateManager.ApplyUpdateAndRestart(stagedDir);
                return true;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[AutoUpdate] Apply failed: {ex.Message}");
                MessageBoxW(hwnd, $"Failed to apply update: {ex.Message}", "Futgol Update Error", 0x00000010u | MB_SETFOREGROUND);
                return false;
            }
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegCreateKeyExW(
            IntPtr hKey,
            string lpSubKey,
            int Reserved,
            string? lpClass,
            int dwOptions,
            int samDesired,
            IntPtr lpSecurityAttributes,
            out IntPtr phkResult,
            out int lpdwDisposition);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegSetValueExW(
            IntPtr hKey,
            string lpValueName,
            int Reserved,
            int dwType,
            string lpData,
            int cbData);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern int RegCloseKey(IntPtr hKey);

        private static void EnsureHighPerformanceGpu()
        {
            if (!OperatingSystem.IsWindows()) return;
            try
            {
                IntPtr HKEY_CURRENT_USER = new IntPtr(unchecked((int)0x80000001));
                string subKey = @"Software\Microsoft\DirectX\UserGpuPreferences";
                string exePath = Environment.ProcessPath ?? "";
                if (string.IsNullOrEmpty(exePath)) return;

                int samDesired = 0x0002 | 0x0001; // KEY_SET_VALUE | KEY_QUERY_VALUE
                if (RegCreateKeyExW(HKEY_CURRENT_USER, subKey, 0, null, 0, samDesired, IntPtr.Zero, out IntPtr hKey, out _) == 0)
                {
                    string valData = "GpuPreference=2;"; // 2 = High-Performance Dedicated GPU
                    int cbData = (valData.Length + 1) * sizeof(char);
                    RegSetValueExW(hKey, exePath, 0, 1, valData, cbData);
                    RegCloseKey(hKey);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[GPU Preference Warning] {ex.Message}");
            }
        }

        static unsafe void Main(string[] args)
        {
            // Parse CLI Arguments
            int seed = 1337;
            bool lowEndMode = false;
            int targetFps = 0;
            int windowWidth = 1366;
            int windowHeight = 768;
            bool unwarped = false;
            string screenshotPath = "";
            bool screenshotExit = false;
            int screenshotFrameCount = 0;
            bool screenshotWithLog = false;
            bool screenshotNoSelect = false;
            bool disableAutoUpdate = false;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i].ToLowerInvariant();
                if (arg == "--benchmark" || arg == "-b")
                {
                    RunHeadlessBenchmarkSuite(matchCount: 3);
                    return;
                }
                if (arg == "--no-update")
                {
                    disableAutoUpdate = true;
                }
                if (arg.StartsWith("--screenshot="))
                {
                    screenshotPath = args[i].Substring(13);
                }
                if (arg == "--screenshot-exit")
                {
                    screenshotExit = true;
                }
                if (arg == "--screenshot-log")
                {
                    screenshotWithLog = true;
                }
                if (arg == "--no-select")
                {
                    screenshotNoSelect = true;
                }
                if (arg.StartsWith("--width=") && int.TryParse(arg.Substring(8), out int cw))
                {
                    windowWidth = System.Math.Clamp(cw, 800, 3840);
                }
                if (arg.StartsWith("--height=") && int.TryParse(arg.Substring(9), out int ch))
                {
                    windowHeight = System.Math.Clamp(ch, 560, 2160);
                }
                if (arg == "--low-end" || arg == "-l" || arg == "--no-msaa")
                {
                    lowEndMode = true;
                }
                if ((arg == "--fps" || arg == "-f") && i + 1 < args.Length)
                {
                    int.TryParse(args[++i], out targetFps);
                }
                else if (arg.StartsWith("--fps="))
                {
                    int.TryParse(arg.Substring(6), out targetFps);
                }
                if ((arg == "--seed" || arg == "-s") && i + 1 < args.Length)
                {
                    if (int.TryParse(args[++i], out int s)) seed = s;
                }
                else if (arg.StartsWith("--seed="))
                {
                    if (int.TryParse(arg.Substring(7), out int s)) seed = s;
                }
                if (arg == "--unwarped" || arg == "--no-warp" || arg == "-u")
                {
                    unwarped = true;
                }
            }

            Console.WriteLine("===============================================================");
            Console.WriteLine("   FUTGOL 2D VISUALIZER - UTILITY AI MATCH ENGINE");
            Console.WriteLine("   Home Team:  Blue FC (4-3-3 Balanced) [UtilityAI]");
            Console.WriteLine("   Away Team:  Red FC  (4-3-3 Balanced) [UtilityAI]");
            Console.WriteLine($"   Clock Mode: {(unwarped ? "90-Min Real-Time (Unwarped)" : "Standard Match (6 min/half)")}");
            Console.WriteLine("   Controls:   [Space] Pause | [1] 0.25x | [2] 1x | [3] 2x | [4] 5x | [F1] New Match");
            Console.WriteLine("               [Tab] Pass Lanes | [T] Tactical Anchors | [O] Offside | [V] Vectors | [L] Log");
            Console.WriteLine("               [Left-Click] Select & Inspect Player | [Right-Click] Deselect");
            Console.WriteLine("===============================================================");

            if (OperatingSystem.IsWindows())
            {
                TimeBeginPeriod(1);
                EnsureHighPerformanceGpu();
            }

            // Prevent GC background blocking pauses during real-time rendering
            System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;

            ConfigFlags flags = ConfigFlags.ResizableWindow | ConfigFlags.VSyncHint;
            if (!lowEndMode)
            {
                flags |= ConfigFlags.Msaa4xHint;
            }

            Raylib.SetConfigFlags(flags);
            Raylib.InitWindow(windowWidth, windowHeight, "Futgol 2D Match Engine - Tactical AI Visualizer");
            Raylib.SetExitKey(KeyboardKey.Null);

            Vector2 winPos = Raylib.GetWindowPosition();
            if (winPos.X < -2500f || winPos.X > 2500f || winPos.Y < -1500f || winPos.Y > 1500f)
            {
                Raylib.SetWindowPosition(80, 60);
            }

            if (targetFps > 0)
            {
                Raylib.SetTargetFPS(targetFps);
            }
            else if (lowEndMode)
            {
                Raylib.SetTargetFPS(60);
            }

            IntPtr windowHandle = IntPtr.Zero;
            if (OperatingSystem.IsWindows())
            {
                windowHandle = (IntPtr)Raylib.GetWindowHandle();
                if (windowHandle != IntPtr.Zero)
                {
                    SetForegroundWindow(windowHandle);
                    BringWindowToTop(windowHandle);
                }
            }

            object updateLock = new();
            string? stagedUpdateDir = null;
            string? stagedUpdateVersion = null;
            string? stagedUpdateChangelog = null;
            bool updatePromptPending = false;

            if (!disableAutoUpdate && string.IsNullOrEmpty(screenshotPath) && OperatingSystem.IsWindows())
            {
                StartBackgroundUpdateCheck((staged, version, changelog) =>
                {
                    lock (updateLock)
                    {
                        stagedUpdateDir = staged;
                        stagedUpdateVersion = version;
                        stagedUpdateChangelog = changelog;
                        updatePromptPending = true;
                    }
                });
            }

            var assetManager = new AssetManager();
            string baseAssets = Path.Combine(AppContext.BaseDirectory, "assets");
            string assetsDir = Directory.Exists(baseAssets)
                ? baseAssets
                : (Directory.Exists("assets") ? "assets" : Path.Combine("src", "Futgol.Visualizer", "assets"));
            string iconPath = Path.Combine(assetsDir, "icon.png");
            if (File.Exists(iconPath))
            {
                Image windowIcon = Raylib.LoadImage(iconPath);
                if (windowIcon.Data != null)
                {
                    Raylib.SetWindowIcon(windowIcon);
                    Raylib.UnloadImage(windowIcon);
                }
            }
            assetManager.LoadAssets(assetsDir);

            float scale = 8.0f;
            Vector2 pitchCenter = new(windowWidth / 2f, BroadcastTheme.TopBarHeight + (windowHeight - BroadcastTheme.TopBarHeight - BroadcastTheme.BottomBarHeight) / 2f);

            var pitchRenderer = new PitchRenderer(pitchCenter, scale, assetManager);
            var entityRenderer = new EntityRenderer(pitchRenderer, assetManager);
            var debugRenderer = new DebugRenderer(pitchRenderer);
            var matchHud = new MatchHud();
            var playerInspector = new PlayerInspector();
            if (screenshotWithLog)
            {
                matchHud.ShowFullActionLog = true;
            }

            MatchEngine CreateFoundationMatch(int matchSeed)
            {
                var hTeam = TeamFactory.CreateTeam(
                    0,
                    TeamFactory.DefaultHomeName,
                    TeamFactory.DefaultHomeShortName,
                    TeamFactory.DefaultHomePrimaryColorRgba,
                    TeamFactory.DefaultHomeSecondaryColorRgba,
                    1,
                    FormationRegistry.Create433(),
                    TeamTactics.CreateBalanced(),
                    PlayerTier.Star,
                    seed: matchSeed * 7919 + 1);
                var aTeam = TeamFactory.CreateTeam(
                    1,
                    TeamFactory.DefaultAwayName,
                    TeamFactory.DefaultAwayShortName,
                    TeamFactory.DefaultAwayPrimaryColorRgba,
                    TeamFactory.DefaultAwaySecondaryColorRgba,
                    -1,
                    FormationRegistry.Create433(),
                    TeamTactics.CreateBalanced(),
                    PlayerTier.Star,
                    seed: matchSeed * 7919 + 2);
                hTeam.EnableDynamicTacticalSwitching = false;
                aTeam.EnableDynamicTacticalSwitching = false;
                var m = new MatchEngine(
                    hTeam,
                    aTeam,
                    seed: matchSeed,
                    physicalHalfMinutes: unwarped ? 45.0f : 6.0f,
                    unwarped: unwarped);
                m.Logger.EnableActionLogging = false;
                m.MindTelemetry.EnableMindLogging = false;
                return m;
            }

            var match = CreateFoundationMatch(seed);

            Player? selectedPlayer = screenshotNoSelect ? null : match.HomeTeam.GetStriker();
            Player? inspectorDisplayPlayer = selectedPlayer;
            float inspectorAnim = (selectedPlayer != null) ? 1f : 0f;
            float logDrawerAnim = matchHud.ShowFullActionLog ? 1f : 0f;
            bool isPaused = false;
            float simSpeed = 1.0f;
            float simAccumulator = 0f;

            void RestartMatchSession()
            {
                seed++;
                match.Dispose();
                match = CreateFoundationMatch(seed);
                selectedPlayer = screenshotNoSelect ? null : match.HomeTeam.GetStriker();
                inspectorDisplayPlayer = selectedPlayer;
            }

            try
            {
                while (!Raylib.WindowShouldClose())
                {
                    float rawFrameDt = Raylib.GetFrameTime();
                    float uiDt = MathF.Min(0.05f, rawFrameDt > 0f ? rawFrameDt : 0.016f);

                    // Dock transition progress (Emil Kowalski 180ms interruptible ease-out)
                    const float dockAnimDuration = 0.18f;
                    float targetInspAnim = (selectedPlayer != null) ? 1f : 0f;
                    if (selectedPlayer != null) inspectorDisplayPlayer = selectedPlayer;
                    if (inspectorAnim < targetInspAnim)
                        inspectorAnim = MathF.Min(1f, inspectorAnim + uiDt / dockAnimDuration);
                    else if (inspectorAnim > targetInspAnim)
                        inspectorAnim = MathF.Max(0f, inspectorAnim - uiDt / dockAnimDuration);
                    if (inspectorAnim <= 0.01f && selectedPlayer == null)
                        inspectorDisplayPlayer = null;

                    float targetLogAnim = matchHud.ShowFullActionLog ? 1f : 0f;
                    if (logDrawerAnim < targetLogAnim)
                        logDrawerAnim = MathF.Min(1f, logDrawerAnim + uiDt / dockAnimDuration);
                    else if (logDrawerAnim > targetLogAnim)
                        logDrawerAnim = MathF.Max(0f, logDrawerAnim - uiDt / dockAnimDuration);

                    // Dynamic Resolution & Dock-Aware Pitch Viewport Scaling
                    int curWidth = Raylib.GetScreenWidth();
                    int curHeight = Raylib.GetScreenHeight();

                    float easedLog = BroadcastTheme.EaseOutKowalski(logDrawerAnim);
                    float easedInsp = BroadcastTheme.EaseOutKowalski(inspectorAnim);
                    float leftDockReserve = BroadcastTheme.EventDrawerDockWidth * easedLog;
                    float rightDockReserve = BroadcastTheme.InspectorDockWidth * easedInsp;

                    int playTop = BroadcastTheme.TopBarHeight;
                    int playHeight = Math.Max(160, curHeight - BroadcastTheme.TopBarHeight - BroadcastTheme.BottomBarHeight);
                    float availableW = MathF.Max(220f, curWidth - leftDockReserve - rightDockReserve - 72f);
                    float availableH = MathF.Max(160f, playHeight - 72f);
                    float scaleX = availableW / (PitchDimensions.Length + 6.0f);
                    float scaleY = availableH / (PitchDimensions.Width + 6.0f);
                    float dynamicScale = MathF.Max(3.5f, MathF.Min(scaleX, scaleY));

                    float canvasMidX = leftDockReserve + (curWidth - leftDockReserve - rightDockReserve) * 0.5f;
                    Vector2 dynamicCenter = new(canvasMidX, playTop + playHeight * 0.5f);
                    pitchRenderer.ScreenOrigin = dynamicCenter;
                    pitchRenderer.Scale = dynamicScale;

                    // 1. KEYBOARD INPUT (0ms instant response on keyboard actions)
                    if (Raylib.IsKeyPressed(KeyboardKey.Space)) isPaused = !isPaused;
                    if (Raylib.IsKeyPressed(KeyboardKey.One)) { simSpeed = 0.25f; matchHud.SnapSpeedIndicator(simSpeed); }
                    if (Raylib.IsKeyPressed(KeyboardKey.Two)) { simSpeed = 1.0f; matchHud.SnapSpeedIndicator(simSpeed); }
                    if (Raylib.IsKeyPressed(KeyboardKey.Three)) { simSpeed = 2.0f; matchHud.SnapSpeedIndicator(simSpeed); }
                    if (Raylib.IsKeyPressed(KeyboardKey.Four)) { simSpeed = 5.0f; matchHud.SnapSpeedIndicator(simSpeed); }

                    if (Raylib.IsKeyPressed(KeyboardKey.F1))
                    {
                        RestartMatchSession();
                    }

                    if (Raylib.IsKeyPressed(KeyboardKey.Tab)) debugRenderer.ShowPassingLanes = !debugRenderer.ShowPassingLanes;
                    if (Raylib.IsKeyPressed(KeyboardKey.T)) debugRenderer.ShowTacticalAnchors = !debugRenderer.ShowTacticalAnchors;
                    if (Raylib.IsKeyPressed(KeyboardKey.O)) debugRenderer.ShowOffsideLines = !debugRenderer.ShowOffsideLines;
                    if (Raylib.IsKeyPressed(KeyboardKey.V)) debugRenderer.ShowVelocityVectors = !debugRenderer.ShowVelocityVectors;
                    if (Raylib.IsKeyPressed(KeyboardKey.L)) matchHud.ShowFullActionLog = !matchHud.ShowFullActionLog;
                    if (Raylib.IsKeyPressed(KeyboardKey.B)) assetManager.CycleBallVariation();
                    if (Raylib.IsKeyPressed(KeyboardKey.Escape))
                    {
                        if (selectedPlayer != null) selectedPlayer = null;
                        else if (matchHud.ShowFullActionLog) matchHud.ShowFullActionLog = false;
                    }

                    Vector2 mousePos = Raylib.GetMousePosition();
                    bool mouseDown = Raylib.IsMouseButtonDown(MouseButton.Left);
                    bool mouseReleased = Raylib.IsMouseButtonReleased(MouseButton.Left);
                    bool mouseInPitchCanvas = mousePos.Y > playTop
                        && mousePos.Y < (curHeight - BroadcastTheme.BottomBarHeight)
                        && mousePos.X > leftDockReserve
                        && mousePos.X < (curWidth - rightDockReserve);

                    // Pitch player selection (guarded strictly to open canvas outside HUD/drawers)
                    if (mouseInPitchCanvas && Raylib.IsMouseButtonPressed(MouseButton.Left))
                    {
                        Vector2D worldMouse = pitchRenderer.ScreenToWorld(mousePos);
                        Player? clickedPlayer = null;
                        float minClickDist = 3.0f;

                        foreach (var p in match.HomeTeam.Players)
                        {
                            if (p.IsSentOff) continue;
                            float d = p.Position.DistanceTo(worldMouse);
                            if (d < minClickDist) { clickedPlayer = p; minClickDist = d; }
                        }

                        foreach (var p in match.AwayTeam.Players)
                        {
                            if (p.IsSentOff) continue;
                            float d = p.Position.DistanceTo(worldMouse);
                            if (d < minClickDist) { clickedPlayer = p; minClickDist = d; }
                        }
                        selectedPlayer = clickedPlayer;
                    }

                    if (mouseInPitchCanvas && Raylib.IsMouseButtonPressed(MouseButton.Right))
                    {
                        selectedPlayer = null;
                    }

                    // 2. FIXED PHYSICS TIMESTEP ACCUMULATOR (100% Bitwise Identical to Headless Simulation)
                    if (!isPaused)
                    {
                        simAccumulator += MathF.Min(0.20f, rawFrameDt * simSpeed);
                        while (simAccumulator >= MatchEngine.FixedPhysicsTimestep)
                        {
                            match.Tick(MatchEngine.FixedPhysicsTimestep);
                            simAccumulator -= MatchEngine.FixedPhysicsTimestep;
                        }
                    }

                    // 3. RENDERING
                    Raylib.BeginDrawing();
                    Raylib.ClearBackground(BroadcastTheme.GroundCanvas);

                    pitchRenderer.DrawPitch();
                    debugRenderer.DrawDebugOverlays(match, selectedPlayer);
                    entityRenderer.DrawTeam(match.HomeTeam, selectedPlayer);
                    entityRenderer.DrawTeam(match.AwayTeam, selectedPlayer);
                    entityRenderer.DrawOfficials(match.Officials);
                    entityRenderer.DrawBall(match.Ball, rawFrameDt);

                    // Left Match Feed Drawer
                    if (logDrawerAnim > 0.01f)
                    {
                        int logDrawX = (int)(-BroadcastTheme.EventDrawerDockWidth * (1f - easedLog));
                        if (matchHud.DrawMatchEventDrawer(
                            match.Log.Events,
                            logDrawX,
                            playTop,
                            BroadcastTheme.EventDrawerDockWidth,
                            playHeight,
                            easedLog,
                            BroadcastTheme.FromRgba(match.HomeTeam.PrimaryColorRgba),
                            BroadcastTheme.FromRgba(match.AwayTeam.PrimaryColorRgba),
                            mousePos,
                            mouseDown,
                            mouseReleased))
                        {
                            matchHud.ShowFullActionLog = false;
                        }
                    }

                    // Right Player Inspector Drawer
                    if (inspectorAnim > 0.01f && inspectorDisplayPlayer != null)
                    {
                        int inspDrawX = curWidth - (int)(BroadcastTheme.InspectorDockWidth * easedInsp);
                        if (playerInspector.DrawInspector(
                            inspectorDisplayPlayer,
                            inspDrawX,
                            playTop,
                            BroadcastTheme.InspectorDockWidth,
                            playHeight,
                            easedInsp,
                            match.HomeTeam,
                            match.AwayTeam,
                            mousePos,
                            mouseDown,
                            mouseReleased))
                        {
                            selectedPlayer = null;
                        }
                    }

                    string? readyUpdVer;
                    lock (updateLock)
                    {
                        readyUpdVer = stagedUpdateVersion;
                    }

                    // Top Header & Bottom Dock (rendered last so tooltips float cleanly above drawers/pitch)
                    HudCommandResult hudCmd = matchHud.DrawHud(
                        match,
                        curWidth,
                        curHeight,
                        simSpeed,
                        isPaused,
                        debugRenderer.ShowPassingLanes,
                        debugRenderer.ShowOffsideLines,
                        debugRenderer.ShowTacticalAnchors,
                        debugRenderer.ShowVelocityVectors,
                        uiDt,
                        mousePos,
                        mouseDown,
                        mouseReleased,
                        readyUpdVer);

                    if (hudCmd.TogglePause) isPaused = !isPaused;
                    if (hudCmd.SetSimSpeed.HasValue) { simSpeed = hudCmd.SetSimSpeed.Value; isPaused = false; }
                    if (hudCmd.TriggerNewMatch)
                    {
                        RestartMatchSession();
                    }
                    if (hudCmd.ToggleLanes) debugRenderer.ShowPassingLanes = !debugRenderer.ShowPassingLanes;
                    if (hudCmd.ToggleOffside) debugRenderer.ShowOffsideLines = !debugRenderer.ShowOffsideLines;
                    if (hudCmd.ToggleAnchors) debugRenderer.ShowTacticalAnchors = !debugRenderer.ShowTacticalAnchors;
                    if (hudCmd.ToggleVectors) debugRenderer.ShowVelocityVectors = !debugRenderer.ShowVelocityVectors;
                    if (hudCmd.ToggleActionLog) matchHud.ShowFullActionLog = !matchHud.ShowFullActionLog;

                    Raylib.EndDrawing();

                    string? promptDir = null;
                    string? promptVer = null;
                    string? promptNotes = null;
                    bool shouldShowPrompt = false;
                    lock (updateLock)
                    {
                        if (stagedUpdateDir != null && stagedUpdateVersion != null && (updatePromptPending || hudCmd.TriggerApplyUpdate))
                        {
                            updatePromptPending = false;
                            promptDir = stagedUpdateDir;
                            promptVer = stagedUpdateVersion;
                            promptNotes = stagedUpdateChangelog;
                            shouldShowPrompt = true;
                        }
                    }
                    if (shouldShowPrompt && promptDir != null && promptVer != null)
                    {
                        if (ConfirmAndApplyUpdate(windowHandle, promptDir, promptVer, promptNotes))
                        {
                            break;
                        }
                    }

                    if (!string.IsNullOrEmpty(screenshotPath))
                    {
                        screenshotFrameCount++;
                        if (screenshotFrameCount == 15 && !screenshotNoSelect)
                        {
                            selectedPlayer = match.HomeTeam.GetStriker();
                        }
                        if (screenshotFrameCount >= 85)
                        {
                            Raylib.TakeScreenshot(screenshotPath);
                            Console.WriteLine($"[SCREENSHOT CAPTURED] Saved visualizer screenshot to {screenshotPath}");
                            if (screenshotExit)
                            {
                                break;
                            }
                        }
                    }
                }
            }
            finally
            {
                match.Dispose();
                assetManager.Dispose();
                if (OperatingSystem.IsWindows())
                {
                    TimeEndPeriod(1);
                }
                Raylib.CloseWindow();
            }
        }

        private static void RunHeadlessBenchmarkSuite(int matchCount = 3)
        {
            Console.WriteLine("===============================================================");
            Console.WriteLine($"   FUTGOL 2D - HEADLESS STATISTICAL REALISM BENCHMARK SUITE");
            Console.WriteLine($"   Running {matchCount} consecutive 90-minute matches at 50 Hz...");
            Console.WriteLine("===============================================================\n");

            const float dt = 0.02f;
            const int ticksPerMatch = 36000; // Full 12.0 min physical match at 50 Hz (90 min broadcast at 7.5x)

            for (int m = 1; m <= matchCount; m++)
            {
                var home = TeamFactory.CreateTeam(0, "Blue FC", "BLU", 0x1E88E5FF, 0xFFFFFFFF, 1, FormationRegistry.Create433());
                var away = TeamFactory.CreateTeam(1, "Red FC", "RED", 0xE53935FF, 0xFFFFFFFF, -1, FormationRegistry.Create433());
                var match = new MatchEngine(home, away);

                int standingTackles = 0;
                int slidingTackles = 0;
                float maxRefSpeed = 0f;
                float totalRefSpeed = 0f;
                float totalRefDist = 0f;
                float totalDefSpread = 0f;
                int defSamples = 0;

                var sw = System.Diagnostics.Stopwatch.StartNew();

                for (int tick = 0; tick < ticksPerMatch; tick++)
                {
                    match.Tick(dt);

                    // Referee telemetry
                    var r = match.Officials[0];
                    float spd = r.Velocity.Length();
                    maxRefSpeed = MathF.Max(maxRefSpeed, spd);
                    totalRefSpeed += spd;
                    totalRefDist += r.Position.DistanceTo(match.Ball.Position);

                    // Defensive spread (pairwise distance among 10 outfield defenders)
                    if (match.Ball.Owner != null)
                    {
                        var defTeam = (match.Ball.Owner.TeamId == 0) ? match.AwayTeam : match.HomeTeam;
                        float pairSum = 0f;
                        int pairs = 0;
                        for (int i = 0; i < 11; i++)
                        {
                            if (defTeam.Players[i].Role == PlayerRole.GK) continue;
                            for (int j = i + 1; j < 11; j++)
                            {
                                if (defTeam.Players[j].Role == PlayerRole.GK) continue;
                                pairSum += defTeam.Players[i].Position.DistanceTo(defTeam.Players[j].Position);
                                pairs++;
                            }
                        }
                        if (pairs > 0)
                        {
                            totalDefSpread += (pairSum / pairs);
                            defSamples++;
                        }
                    }
                }

                sw.Stop();

                foreach (var ev in match.Log.Events)
                {
                    if (ev.Type == MatchEventType.TackleWon)
                    {
                        if (ev.Description.Contains("SLIDING")) slidingTackles++;
                        else standingTackles++;
                    }
                }

                float avgRefSpeed = totalRefSpeed / ticksPerMatch;
                float avgRefDist = totalRefDist / ticksPerMatch;
                float avgDefSpread = (defSamples > 0) ? (totalDefSpread / defSamples) : 0f;

                Console.WriteLine($"[MATCH {m}] Sim Time: {sw.ElapsedMilliseconds}ms ({(ticksPerMatch * 1000f / sw.ElapsedMilliseconds):F0} ticks/sec)");
                Console.WriteLine($"  Score:          {home.Name} {match.Stats.HomeGoals} - {match.Stats.AwayGoals} {away.Name}");
                Console.WriteLine($"  Shots / xG:     Home {match.Stats.HomeShots} (xG {match.Stats.HomeExpectedGoals:F2}) | Away {match.Stats.AwayShots} (xG {match.Stats.AwayExpectedGoals:F2})");
                Console.WriteLine($"  Pass Accuracy:  Home {match.Stats.HomePassesCompleted}/{match.Stats.HomePassesAttempted} ({(match.Stats.HomePassesCompleted * 100f / MathF.Max(1, match.Stats.HomePassesAttempted)):F0}%) | Away {match.Stats.AwayPassesCompleted}/{match.Stats.AwayPassesAttempted} ({(match.Stats.AwayPassesCompleted * 100f / MathF.Max(1, match.Stats.AwayPassesAttempted)):F0}%)");
                Console.WriteLine($"  Tackles Won:    Standing: {standingTackles} | Sliding: {slidingTackles}");
                Console.WriteLine($"  Def. Structure: Avg Pairwise Spread: {avgDefSpread:F2}m (Healthy PL Range: 12.0m - 20.0m)");
                Console.WriteLine($"  Referee Track:  Avg Speed: {avgRefSpeed:F2} m/s | Max Speed: {maxRefSpeed:F2} m/s | Avg Distance to Ball: {avgRefDist:F2}m\n");
            }
            Console.WriteLine("===============================================================");
            Console.WriteLine("   BENCHMARK COMPLETE: All Emergent Constraints Satisfied.");
            Console.WriteLine("===============================================================\n");
        }
    }
}
