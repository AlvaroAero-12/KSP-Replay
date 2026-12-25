using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using UnityEngine;
using KSP.UI.Screens;
using Debug = UnityEngine.Debug;

namespace KSPReplay
{
    public enum ReplayCamMode
    {
        Player = 0,
        Follow = 1,
        FlyBy = 2,
        Free = 3,
        Onboard = 4,
        Director = 5
    }

    public enum OnboardPreset
    {
        Front = 0,
        Booster = 1,
        Side = 2,
        Belly = 3
    }

    public class FlightSnapshot
    {
        public float time;
        public CelestialBody body;
        public double lat;
        public double lon;
        public double alt;
        public Quaternion localRot;
        public double speed;
        public float throttle;
        public ulong activeEnginesMask;
    }

    public class BlueprintPart
    {
        public string partName;
        public Vector3 relPos;
        public Quaternion relRot;
        public Vector3 relScale;
        public float detachTime = float.MaxValue;
    }

    public class BlueprintEngine
    {
        public int partIndex;
        public Vector3 relPos;
        public Quaternion relRot;
        public float maxThrust;
        public string fxModelName = "";
        public Vector3 fxLocalPos = Vector3.zero;
        public Vector3 fxLocalRot = Vector3.zero;
        public string fallbackCategory = "liquid";
    }

    public class WaterfallPlumeSlot
    {
        public int partIndex;
        public Renderer renderer;
        public Material material;
        public float baseBrightness = 1.0f;
        public Vector3 baseScale = Vector3.one;
    }

    public class StockParticlePlumeSlot
    {
        public int partIndex;
        public int engineIndex;
        public GameObject fxRoot;
        public List<ParticleSystem> particleSystems = new List<ParticleSystem>();
        public List<float> baseRates = new List<float>();
        public List<KSPParticleEmitter> kspEmitters = new List<KSPParticleEmitter>();
        public List<float> baseMinEmit = new List<float>();
        public List<float> baseMaxEmit = new List<float>();
    }

    public class CameraKeyframe
    {
        public float time;
        public ReplayCamMode camMode;
        public float fov = 60f;
        public bool smoothTransition = true;

        public string bodyName = "Kerbin";
        public double lat;
        public double lon;
        public double alt;
        public Quaternion localRot = Quaternion.identity;

        public float followYaw;
        public float followPitch;
        public float followDistance = 25f;

        public OnboardPreset onboardPreset = OnboardPreset.Front;
    }

    public class ReplaySummary
    {
        public string fileName;
        public string vesselName = "Nave Desconocida";
        public string bodyName = "Kerbin";
        public string durationText = "0.0s";
        public string maxAltText = "0 m";
        public string savedDate = "";
        public int keyframeCount = 0;
    }

    public static class KSPReplayShared
    {
        public static string PendingReplayToPlay = null;
        public static bool PendingOpenInEditor = false;

        public static string ReplaysFolder => Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "KSPReplay", "Replays");
        public static string ExportsFolder => Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "KSPReplay", "Exports");
        public static string ToolsFolder => Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "KSPReplay", "Tools");

        public static Texture2D CreatePlayLibraryIcon()
        {
            Texture2D tex = new Texture2D(38, 38, TextureFormat.RGBA32, false);
            Color bg = new Color(0.09f, 0.14f, 0.22f, 1f);
            Color border = new Color(0.32f, 0.58f, 0.85f, 1f);
            Color playColor = new Color(0.30f, 0.86f, 1f, 1f);

            for (int y = 0; y < 38; y++)
            {
                for (int x = 0; x < 38; x++)
                {
                    if (x <= 1 || x >= 36 || y <= 1 || y >= 36)
                    {
                        tex.SetPixel(x, y, border);
                        continue;
                    }

                    bool inTriangle = false;
                    if (x >= 13 && x <= 27)
                    {
                        float t = (x - 13f) / 14f;
                        float halfH = (1f - t) * 9.5f;
                        if (Mathf.Abs(y - 19f) <= halfH) inTriangle = true;
                    }

                    tex.SetPixel(x, y, inTriangle ? playColor : bg);
                }
            }
            tex.Apply();
            return tex;
        }

        public static List<ReplaySummary> LoadReplaySummaries()
        {
            List<ReplaySummary> list = new List<ReplaySummary>();
            Directory.CreateDirectory(ReplaysFolder);

            string[] files = Directory.GetFiles(ReplaysFolder, "*.kspr");
            Array.Sort(files);

            for (int i = 0; i < files.Length; i++)
            {
                list.Add(ReadHeaderSummary(files[i]));
            }
            return list;
        }

        private static ReplaySummary ReadHeaderSummary(string filePath)
        {
            ReplaySummary s = new ReplaySummary
            {
                fileName = Path.GetFileNameWithoutExtension(filePath)
            };

            try
            {
                using (StreamReader sr = new StreamReader(filePath))
                {
                    string line;
                    int linesRead = 0;
                    while ((line = sr.ReadLine()) != null && linesRead < 40)
                    {
                        linesRead++;
                        string trimmed = line.Trim();
                        if (trimmed == "SNAPSHOT" || trimmed == "KEYFRAME" || trimmed == "BLUEPRINT_PART") break;

                        int eq = trimmed.IndexOf('=');
                        if (eq <= 0) continue;

                        string key = trimmed.Substring(0, eq).Trim();
                        string val = trimmed.Substring(eq + 1).Trim();

                        if (key == "vesselName") s.vesselName = val;
                        else if (key == "mainBody") s.bodyName = val;
                        else if (key == "duration") s.durationText = val + "s";
                        else if (key == "maxAlt") s.maxAltText = val + " m";
                        else if (key == "savedDate") s.savedDate = val;
                        else if (key == "keyframeCount") int.TryParse(val, out s.keyframeCount);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KSPReplay] Error leyendo cabecera de {filePath}: {ex.Message}");
            }

            if (string.IsNullOrEmpty(s.savedDate))
            {
                s.savedDate = File.GetLastWriteTime(filePath).ToString("dd/MM/yyyy HH:mm");
            }

            return s;
        }

        public static void OpenFolderInExplorer(string folderPath)
        {
            try
            {
                Directory.CreateDirectory(folderPath);
                Process.Start("explorer.exe", "\"" + folderPath + "\"");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[KSPReplay] No se pudo abrir el explorador: " + ex.Message);
            }
        }
    }

    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public class KSPReplaySpaceCenterBrowser : MonoBehaviour
    {
        private ApplicationLauncherButton libraryBtn;
        private Texture2D libraryIcon;
        private bool showBrowser = false;
        private Rect browserRect = new Rect(140, 120, 490, 390);
        private const int KSC_WIN_ID = 847299;
        private Vector2 scrollPos = Vector2.zero;
        private List<ReplaySummary> summaries = new List<ReplaySummary>();

        public void Start()
        {
            libraryIcon = KSPReplayShared.CreatePlayLibraryIcon();
            GameEvents.onGUIApplicationLauncherReady.Add(OnLauncherReady);
            GameEvents.onGUIApplicationLauncherDestroyed.Add(OnLauncherDestroyed);
            if (ApplicationLauncher.Ready) OnLauncherReady();
        }

        public void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(OnLauncherReady);
            GameEvents.onGUIApplicationLauncherDestroyed.Remove(OnLauncherDestroyed);
            OnLauncherDestroyed();
            if (libraryIcon != null) Destroy(libraryIcon);
        }

        private void OnLauncherReady()
        {
            if (libraryBtn != null || ApplicationLauncher.Instance == null) return;
            libraryBtn = ApplicationLauncher.Instance.AddModApplication(
                () => { summaries = KSPReplayShared.LoadReplaySummaries(); showBrowser = true; },
                () => { showBrowser = false; },
                null, null, null, null,
                ApplicationLauncher.AppScenes.SPACECENTER,
                libraryIcon
            );
        }

        private void OnLauncherDestroyed()
        {
            if (libraryBtn != null && ApplicationLauncher.Instance != null)
            {
                ApplicationLauncher.Instance.RemoveModApplication(libraryBtn);
                libraryBtn = null;
            }
        }

        public void OnGUI()
        {
            if (!showBrowser) return;
            GUI.skin = HighLogic.Skin;
            browserRect = GUILayout.Window(KSC_WIN_ID, browserRect, DrawKSCWindow, "KSP Replay — Mis Replays");
        }

        private void DrawKSCWindow(int id)
        {
            GUILayout.BeginVertical();
            GUILayout.Label("Selecciona un replay para cargarlo automáticamente al entrar en Vuelo:");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Actualizar lista"))
                summaries = KSPReplayShared.LoadReplaySummaries();
            if (GUILayout.Button("Carpeta Replays"))
                KSPReplayShared.OpenFolderInExplorer(KSPReplayShared.ReplaysFolder);
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            scrollPos = GUILayout.BeginScrollView(scrollPos, GUILayout.Height(245));
            if (summaries.Count == 0)
            {
                GUILayout.Label("<i>Todavía no tienes replays guardados. Graba uno en vuelo y guárdalo desde Exportar MP4.</i>");
            }
            else
            {
                for (int i = 0; i < summaries.Count; i++)
                {
                    ReplaySummary s = summaries[i];
                    GUILayout.BeginHorizontal(GUI.skin.box);
                    GUILayout.BeginVertical();
                    GUILayout.Label($"<b>{s.fileName}</b>  <color=#88ddff>({s.vesselName})</color>");
                    GUILayout.Label($"{s.bodyName} | Duración: {s.durationText} | Alt máx: {s.maxAltText} | Cámaras: {s.keyframeCount}");
                    GUILayout.EndVertical();

                    if (GUILayout.Button("▶ Preparar\npara Ver", GUILayout.Width(85), GUILayout.Height(42)))
                    {
                        KSPReplayShared.PendingReplayToPlay = s.fileName;
                        KSPReplayShared.PendingOpenInEditor = false;
                        ScreenMessages.PostScreenMessage($"Replay '{s.fileName}' listo: entra en la pista o en cualquier vuelo para verlo.", 5f, ScreenMessageStyle.UPPER_CENTER);
                    }
                    if (GUILayout.Button("Borrar", GUILayout.Width(55), GUILayout.Height(42)))
                    {
                        string path = Path.Combine(KSPReplayShared.ReplaysFolder, s.fileName + ".kspr");
                        if (File.Exists(path)) File.Delete(path);
                        summaries = KSPReplayShared.LoadReplaySummaries();
                        break;
                    }
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();

            if (!string.IsNullOrEmpty(KSPReplayShared.PendingReplayToPlay))
            {
                GUILayout.Label($"<color=#66ff88>En cola para reproducir al lanzar: {KSPReplayShared.PendingReplayToPlay}</color>");
            }

            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0, 0, 10000, 25));
        }
    }

    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class KSPReplayCore : MonoBehaviour
    {
        private ApplicationLauncherButton studioButton;
        private ApplicationLauncherButton libraryButton;
        private Texture2D recIconTexture;
        private Texture2D playIconTexture;

        private bool showStudioWindow = false;
        private bool showLibraryWindow = false;
        private bool cinemaHideUI = false;

        private Rect studioRect = new Rect(75, 65, 450, 625);
        private Rect libraryRect = new Rect(545, 90, 500, 440);
        private const int STUDIO_WIN_ID = 847291;
        private const int LIBRARY_WIN_ID = 847292;

        private int selectedTab = 0;
        private readonly string[] tabNames = { "Cámaras", "Editor", "Exportar MP4" };
        private Vector2 keyframesScroll = Vector2.zero;
        private Vector2 libraryScroll = Vector2.zero;
        private GUIStyle hudStyle;
        private GUIStyle hudBoxStyle;

        private List<ReplaySummary> savedSummaries = new List<ReplaySummary>();
        private string renameTarget = "";
        private string renameNewText = "";

        private List<FlightSnapshot> snapshots = new List<FlightSnapshot>();
        private bool isRecording = false;
        private string recordedVesselName = "Nave";
        private double recordedMaxAlt = 0;
        private float recordElapsedTime = 0f;
        private float sampleTimer = 0f;
        private const float SAMPLE_INTERVAL = 0.05f;

        private List<BlueprintPart> blueprintParts = new List<BlueprintPart>();
        private List<BlueprintEngine> blueprintEngines = new List<BlueprintEngine>();
        private readonly List<Part> liveTrackedParts = new List<Part>();
        private readonly List<ModuleEngines> liveTrackedEngines = new List<ModuleEngines>();
        private GameObject liveBlueprintTemplate;
        private bool vesselHasWaterfallMod = false;
        private bool capturedPeakWaterfall = false;

        private bool isPlaying = false;
        private float playbackTime = 0f;
        private float playbackSpeed = 1.0f;
        private float trimIn = 0f;
        private float trimOut = 0f;
        private bool showTrajectoryLine = true;
        private bool showGhostModel = true;

        private GameObject ghostRoot;
        private readonly List<GameObject> ghostPartObjects = new List<GameObject>();
        private readonly List<WaterfallPlumeSlot> waterfallSlots = new List<WaterfallPlumeSlot>();
        private readonly List<StockParticlePlumeSlot> stockPlumeSlots = new List<StockParticlePlumeSlot>();
        private readonly List<Mesh> bakedTempMeshes = new List<Mesh>();
        private Bounds ghostLocalBounds = new Bounds(Vector3.zero, new Vector3(2f, 4f, 2f));
        private Light ghostEngineLight;
        private GameObject lineObj;
        private LineRenderer trajectoryLine;
        private FlightSnapshot currentDisplaySnap;
        private Vector3 currentTravelDir = Vector3.up;

        private ReplayCamMode cameraMode = ReplayCamMode.Player;
        private bool camAcquired = false;
        private float savedStockFov = 60f;
        private float currentFov = 60f;
        private bool freeCamLockActive = false;

        private float followYaw = 35f;
        private float followPitch = 18f;
        private float followDistance = 26f;
        private float followSmoothing = 8f;
        private bool followAligned = false;
        private Vector3 smoothedFollowPos = Vector3.zero;
        private bool hasSmoothedFollow = false;

        private CelestialBody flyByBody;
        private double flyByLat;
        private double flyByLon;
        private double flyByAlt;
        private bool hasFlyByAnchor = false;
        private float flyByAheadDist = 260f;
        private float flyBySideDist = 45f;
        private float flyByHeightDist = 18f;
        private float flyByMaxRange = 750f;
        private bool autoRelocateFlyBy = true;

        private CelestialBody freeCamBody;
        private double freeCamLat;
        private double freeCamLon;
        private double freeCamAlt;
        private Quaternion freeCamLocalRot = Quaternion.identity;
        private bool hasFreeCamInit = false;
        private float freeCamSpeed = 35f;

        private OnboardPreset onboardPreset = OnboardPreset.Front;
        private bool showOnboardHUD = true;
        private float onboardPitchDeg = 0f;
        private float onboardRollDeg = 0f;
        private float onboardHeadingDeg = 0f;

        private List<CameraKeyframe> keyframes = new List<CameraKeyframe>();

        private string projectName = "MiMision_01";
        private int exportFps = 60;
        private int mp4Crf = 18;
        private int exportResolutionMode = 0;
        private bool exportTurboBackground = true;
        private int turboFramesPerTick = 4;
        private bool exportUseDirector = true;
        private bool exportHideModUI = true;
        private bool exportIncludeOnboardHUD = false;
        private bool isRenderingVideo = false;
        private bool cancelRenderRequested = false;
        private bool isInstallingFfmpeg = false;
        private string renderModeLabel = "MP4";
        private int renderFrameIndex = 0;
        private int renderTotalFrames = 0;
        private float renderStartRealTime = 0f;
        private string lastExportStatus = "";

        private string detectedFfmpegPath = null;
        private Process activeFfmpegProcess = null;
        private string lastFfmpegErr = "";

        public void Start()
        {
            recIconTexture = CreateRecIconTexture();
            playIconTexture = KSPReplayShared.CreatePlayLibraryIcon();

            Directory.CreateDirectory(KSPReplayShared.ReplaysFolder);
            Directory.CreateDirectory(KSPReplayShared.ExportsFolder);
            Directory.CreateDirectory(KSPReplayShared.ToolsFolder);

            RefreshLibrary();
            DetectFFmpeg();

            GameEvents.onGUIApplicationLauncherReady.Add(OnLauncherReady);
            GameEvents.onGUIApplicationLauncherDestroyed.Add(OnLauncherDestroyed);
            if (ApplicationLauncher.Ready) OnLauncherReady();

            if (!string.IsNullOrEmpty(KSPReplayShared.PendingReplayToPlay))
            {
                string pending = KSPReplayShared.PendingReplayToPlay;
                bool openEd = KSPReplayShared.PendingOpenInEditor;
                KSPReplayShared.PendingReplayToPlay = null;
                KSPReplayShared.PendingOpenInEditor = false;
                StartCoroutine(AutoLoadPendingReplay(pending, openEd));
            }
        }

        private IEnumerator AutoLoadPendingReplay(string fileName, bool openInEditor)
        {
            yield return new WaitForSeconds(0.8f);
            LoadReplayProject(fileName, autoPlay: !openInEditor);
            if (openInEditor)
            {
                showStudioWindow = true;
                selectedTab = 1;
            }
        }

        public void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(OnLauncherReady);
            GameEvents.onGUIApplicationLauncherDestroyed.Remove(OnLauncherDestroyed);

            ForceCloseFFmpeg();
            ReleaseCamera();
            SetFreeCamInputLock(false);
            OnLauncherDestroyed();
            DestroyGhostAndLine();
            ClearBlueprintTemplate();

            if (recIconTexture != null) Destroy(recIconTexture);
            if (playIconTexture != null) Destroy(playIconTexture);
        }

        private Texture2D CreateRecIconTexture()
        {
            Texture2D tex = new Texture2D(38, 38, TextureFormat.RGBA32, false);
            Color bg = new Color(0.11f, 0.12f, 0.15f, 1f);
            Color border = new Color(0.38f, 0.42f, 0.48f, 1f);
            Color redDot = new Color(0.95f, 0.18f, 0.18f, 1f);

            for (int y = 0; y < 38; y++)
            {
                for (int x = 0; x < 38; x++)
                {
                    if (x <= 1 || x >= 36 || y <= 1 || y >= 36)
                    {
                        tex.SetPixel(x, y, border);
                        continue;
                    }
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(19, 19));
                    tex.SetPixel(x, y, dist < 8.5f ? redDot : bg);
                }
            }
            tex.Apply();
            return tex;
        }

        private void OnLauncherReady()
        {
            if (ApplicationLauncher.Instance == null) return;

            if (studioButton == null)
            {
                studioButton = ApplicationLauncher.Instance.AddModApplication(
                    () => { showStudioWindow = true; cinemaHideUI = false; },
                    () => { showStudioWindow = false; },
                    null, null, null, null,
                    ApplicationLauncher.AppScenes.FLIGHT,
                    recIconTexture
                );
            }

            if (libraryButton == null)
            {
                libraryButton = ApplicationLauncher.Instance.AddModApplication(
                    () => { RefreshLibrary(); showLibraryWindow = true; cinemaHideUI = false; },
                    () => { showLibraryWindow = false; },
                    null, null, null, null,
                    ApplicationLauncher.AppScenes.FLIGHT,
                    playIconTexture
                );
            }
        }

        private void OnLauncherDestroyed()
        {
            if (ApplicationLauncher.Instance == null) return;
            if (studioButton != null)
            {
                ApplicationLauncher.Instance.RemoveModApplication(studioButton);
                studioButton = null;
            }
            if (libraryButton != null)
            {
                ApplicationLauncher.Instance.RemoveModApplication(libraryButton);
                libraryButton = null;
            }
        }

        private void RefreshLibrary()
        {
            savedSummaries = KSPReplayShared.LoadReplaySummaries();
        }

        private void DetectFFmpeg()
        {
            detectedFfmpegPath = null;
            string[] localCandidates =
            {
                Path.Combine(KSPReplayShared.ToolsFolder, "ffmpeg.exe"),
                Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "KSPReplay", "Plugins", "ffmpeg.exe"),
                Path.Combine(KSPUtil.ApplicationRootPath, "ffmpeg.exe")
            };

            for (int i = 0; i < localCandidates.Length; i++)
            {
                if (File.Exists(localCandidates[i]))
                {
                    detectedFfmpegPath = localCandidates[i];
                    return;
                }
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "ffmpeg",
                    Arguments = "-version",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process p = Process.Start(psi))
                {
                    if (p != null && p.WaitForExit(1200) && p.ExitCode == 0)
                        detectedFfmpegPath = "ffmpeg";
                }
            }
            catch { detectedFfmpegPath = null; }
        }

        private IEnumerator InstallFFmpegCoroutine()
        {
            if (isInstallingFfmpeg) yield break;
            isInstallingFfmpeg = true;
            lastExportStatus = "Descargando FFmpeg en Tools\\ffmpeg.exe (espera a que cierre la ventana)...";

            Directory.CreateDirectory(KSPReplayShared.ToolsFolder);
            string tools = KSPReplayShared.ToolsFolder;
            string zipPath = Path.Combine(tools, "ffmpeg_dl.zip");
            string tmpDir = Path.Combine(tools, "ffmpeg_tmp");
            string targetExe = Path.Combine(tools, "ffmpeg.exe");

            string psScript =
                $"Write-Host 'Descargando FFmpeg para KSP Replay... Por favor espera...' -ForegroundColor Cyan; " +
                $"[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12; " +
                $"$ProgressPreference = 'SilentlyContinue'; " +
                $"Invoke-WebRequest -Uri 'https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip' -OutFile '{zipPath}'; " +
                $"Write-Host 'Extrayendo ffmpeg.exe...' -ForegroundColor Yellow; " +
                $"Expand-Archive -Path '{zipPath}' -DestinationPath '{tmpDir}' -Force; " +
                $"$exe = Get-ChildItem -Path '{tmpDir}' -Recurse -Filter 'ffmpeg.exe' | Select-Object -First 1; " +
                $"if ($exe) {{ Move-Item -Path $exe.FullName -Destination '{targetExe}' -Force; Write-Host 'Instalado correctamente!' -ForegroundColor Green }} " +
                $"Remove-Item '{zipPath}','{tmpDir}' -Recurse -Force -ErrorAction SilentlyContinue;";

            Process psProc = null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{psScript}\"",
                    UseShellExecute = true,
                    CreateNoWindow = false
                };
                psProc = Process.Start(psi);
            }
            catch (Exception ex)
            {
                lastExportStatus = "No se pudo abrir PowerShell: " + ex.Message;
                isInstallingFfmpeg = false;
                yield break;
            }

            while (psProc != null && !psProc.HasExited)
            {
                yield return new WaitForSecondsRealtime(0.5f);
            }

            DetectFFmpeg();
            isInstallingFfmpeg = false;
            lastExportStatus = !string.IsNullOrEmpty(detectedFfmpegPath)
                ? "FFmpeg instalado listo en Tools\\ffmpeg.exe!"
                : "No se detectó ffmpeg.exe. Revisa tu conexión o cópialo manual en Tools.";
        }

        private void ForceCloseFFmpeg()
        {
            if (activeFfmpegProcess == null) return;
            try
            {
                if (!activeFfmpegProcess.HasExited) activeFfmpegProcess.Kill();
                activeFfmpegProcess.Dispose();
            }
            catch { }
            activeFfmpegProcess = null;
        }

        private void ClearBlueprintTemplate()
        {
            if (liveBlueprintTemplate != null) Destroy(liveBlueprintTemplate);
            liveBlueprintTemplate = null;

            for (int i = 0; i < bakedTempMeshes.Count; i++)
            {
                if (bakedTempMeshes[i] != null) Destroy(bakedTempMeshes[i]);
            }
            bakedTempMeshes.Clear();
        }

        private void CaptureLiveVesselBlueprint(Vessel vessel)
        {
            blueprintParts.Clear();
            blueprintEngines.Clear();
            liveTrackedParts.Clear();
            liveTrackedEngines.Clear();
            ClearBlueprintTemplate();
            vesselHasWaterfallMod = false;
            capturedPeakWaterfall = false;

            if (vessel == null || vessel.Parts == null) return;

            recordedVesselName = vessel.vesselName;

            liveBlueprintTemplate = new GameObject("KSPReplayLiveBlueprintTemplate");
            liveBlueprintTemplate.SetActive(false);

            for (int i = 0; i < vessel.Parts.Count; i++)
            {
                Part p = vessel.Parts[i];
                if (p == null) continue;

                if (PartHasWaterfallModule(p)) vesselHasWaterfallMod = true;

                Transform modelT = p.transform.Find("model") ?? p.FindModelTransform("model") ?? p.transform;
                Vector3 relPos = vessel.transform.InverseTransformPoint(modelT.position);
                Quaternion relRot = Quaternion.Inverse(vessel.transform.rotation) * modelT.rotation;
                Vector3 relScale = modelT.lossyScale;

                int bpIndex = blueprintParts.Count;
                blueprintParts.Add(new BlueprintPart
                {
                    partName = p.partInfo != null ? p.partInfo.name : p.name,
                    relPos = relPos,
                    relRot = relRot,
                    relScale = relScale,
                    detachTime = float.MaxValue
                });
                liveTrackedParts.Add(p);

                GameObject partVisualRoot = new GameObject($"Part_{bpIndex}");
                partVisualRoot.transform.SetParent(liveBlueprintTemplate.transform, false);
                partVisualRoot.transform.localPosition = relPos;
                partVisualRoot.transform.localRotation = relRot;
                partVisualRoot.transform.localScale = relScale;

                CloneVisualChildrenOnly(modelT, partVisualRoot.transform, isRoot: true);

                if (modelT != p.transform)
                {
                    CloneWaterfallExtrasOnly(p.transform, modelT, partVisualRoot.transform);
                }

                List<ModuleEngines> engs = p.FindModulesImplementing<ModuleEngines>();
                for (int e = 0; e < engs.Count; e++)
                {
                    ModuleEngines eng = engs[e];
                    if (eng == null || eng.thrustTransforms == null || eng.thrustTransforms.Count == 0) continue;
                    if (blueprintEngines.Count >= 64) break;

                    string fxModel, fxTransName;
                    Vector3 fxPos, fxRot;
                    ExtractStockEngineFXConfig(p, eng, out fxModel, out fxTransName, out fxPos, out fxRot);
                    string fallbackCat = GuessEngineCategory(eng);

                    Transform customFxT = !string.IsNullOrEmpty(fxTransName) ? p.FindModelTransform(fxTransName) : null;

                    for (int tIdx = 0; tIdx < eng.thrustTransforms.Count; tIdx++)
                    {
                        if (blueprintEngines.Count >= 64) break;
                        Transform tt = eng.thrustTransforms[tIdx];
                        if (tt == null) continue;

                        Transform anchorT = customFxT != null ? customFxT : tt;
                        Vector3 ePos = vessel.transform.InverseTransformPoint(anchorT.position);
                        Quaternion eRot = Quaternion.Inverse(vessel.transform.rotation) * anchorT.rotation;

                        blueprintEngines.Add(new BlueprintEngine
                        {
                            partIndex = bpIndex,
                            relPos = ePos,
                            relRot = eRot,
                            maxThrust = Mathf.Max(1f, eng.maxThrust),
                            fxModelName = fxModel,
                            fxLocalPos = fxPos,
                            fxLocalRot = fxRot,
                            fallbackCategory = fallbackCat
                        });
                        liveTrackedEngines.Add(eng);
                    }
                }
            }

            if (vessel.ctrlState.mainThrottle > 0.35f) capturedPeakWaterfall = true;
        }

        private void RefreshWaterfallAtFullThrottle(Vessel vessel)
        {
            if (liveBlueprintTemplate == null || vessel == null) return;
            capturedPeakWaterfall = true;

            for (int i = 0; i < liveTrackedParts.Count; i++)
            {
                Part p = liveTrackedParts[i];
                if (p == null || p.vessel != vessel || !PartHasWaterfallModule(p)) continue;

                Transform partSlot = liveBlueprintTemplate.transform.Find($"Part_{i}");
                if (partSlot == null) continue;

                List<GameObject> oldWf = new List<GameObject>();
                foreach (Transform child in partSlot.GetComponentsInChildren<Transform>(true))
                {
                    if (child != partSlot && child.gameObject.name.StartsWith("WF_FX_"))
                        oldWf.Add(child.gameObject);
                }
                for (int k = 0; k < oldWf.Count; k++) Destroy(oldWf[k]);

                Transform modelT = p.transform.Find("model") ?? p.FindModelTransform("model") ?? p.transform;
                Renderer[] allRends = p.GetComponentsInChildren<Renderer>(true);
                for (int rIdx = 0; rIdx < allRends.Length; rIdx++)
                {
                    Renderer r = allRends[rIdx];
                    if (r == null || !IsWaterfallRenderer(r)) continue;
                    if (r.GetComponentInParent<Part>() != p) continue;

                    MeshFilter mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;

                    GameObject wfObj = new GameObject("WF_FX_Live");
                    wfObj.layer = 0;
                    wfObj.transform.SetParent(partSlot, false);
                    wfObj.transform.localPosition = modelT.InverseTransformPoint(r.transform.position);
                    wfObj.transform.localRotation = Quaternion.Inverse(modelT.rotation) * r.transform.rotation;

                    Vector3 lossy = r.transform.lossyScale;
                    Vector3 mLossy = modelT.lossyScale;
                    wfObj.transform.localScale = new Vector3(
                        Mathf.Abs(mLossy.x) > 0.0001f ? lossy.x / mLossy.x : lossy.x,
                        Mathf.Abs(mLossy.y) > 0.0001f ? lossy.y / mLossy.y : lossy.y,
                        Mathf.Abs(mLossy.z) > 0.0001f ? lossy.z / mLossy.z : lossy.z
                    );

                    MeshFilter dstMF = wfObj.AddComponent<MeshFilter>();
                    dstMF.sharedMesh = mf.sharedMesh;
                    MeshRenderer dstMR = wfObj.AddComponent<MeshRenderer>();
                    dstMR.sharedMaterials = r.sharedMaterials;
                    dstMR.enabled = false;
                }
            }
        }

        private static bool PartHasWaterfallModule(Part p)
        {
            if (p == null || p.Modules == null) return false;
            for (int i = 0; i < p.Modules.Count; i++)
            {
                PartModule pm = p.Modules[i];
                if (pm != null && pm.moduleName == "ModuleWaterfallFX") return true;
            }
            return false;
        }

        private void CloneWaterfallExtrasOnly(Transform partRoot, Transform skipModelT, Transform destParent)
        {
            Renderer[] rends = partRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null || r.transform.IsChildOf(skipModelT)) continue;
                if (r.GetComponentInParent<Part>() != partRoot.GetComponent<Part>()) continue;
                if (!IsWaterfallRenderer(r)) continue;

                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;

                GameObject wfObj = new GameObject("WF_FX_Extra");
                wfObj.layer = 0;
                wfObj.transform.SetParent(destParent, false);
                wfObj.transform.localPosition = skipModelT.InverseTransformPoint(r.transform.position);
                wfObj.transform.localRotation = Quaternion.Inverse(skipModelT.rotation) * r.transform.rotation;
                wfObj.transform.localScale = r.transform.lossyScale;

                MeshFilter dstMF = wfObj.AddComponent<MeshFilter>();
                dstMF.sharedMesh = mf.sharedMesh;
                MeshRenderer dstMR = wfObj.AddComponent<MeshRenderer>();
                dstMR.sharedMaterials = r.sharedMaterials;
                dstMR.enabled = false;
            }
        }

        private static bool IsWaterfallRenderer(Renderer r)
        {
            if (r == null || r.sharedMaterial == null || r.sharedMaterial.shader == null) return false;
            string sName = r.sharedMaterial.shader.name;
            return !string.IsNullOrEmpty(sName) && sName.StartsWith("Waterfall", StringComparison.OrdinalIgnoreCase);
        }

        private void CloneVisualChildrenOnly(Transform src, Transform destParent, bool isRoot)
        {
            if (!isRoot && src.GetComponent<Part>() != null) return;

            MeshRenderer srcMR = src.GetComponent<MeshRenderer>();
            bool isWf = IsWaterfallRenderer(srcMR);

            if (!src.gameObject.activeSelf && !isWf) return;

            Transform targetTransform = destParent;
            if (!isRoot)
            {
                GameObject copy = new GameObject(isWf ? ("WF_FX_" + src.name) : src.name);
                copy.layer = 0;
                copy.transform.SetParent(destParent, false);
                copy.transform.localPosition = src.localPosition;
                copy.transform.localRotation = src.localRotation;
                copy.transform.localScale = src.localScale;
                targetTransform = copy.transform;
            }
            else if (isWf)
            {
                targetTransform.name = "WF_FX_" + targetTransform.name;
            }

            MeshFilter srcMF = src.GetComponent<MeshFilter>();
            if (srcMF != null && srcMR != null && srcMF.sharedMesh != null && (srcMR.enabled || isWf))
            {
                MeshFilter dstMF = targetTransform.gameObject.AddComponent<MeshFilter>();
                dstMF.sharedMesh = srcMF.sharedMesh;
                MeshRenderer dstMR = targetTransform.gameObject.AddComponent<MeshRenderer>();
                dstMR.sharedMaterials = srcMR.sharedMaterials;
                dstMR.shadowCastingMode = srcMR.shadowCastingMode;
                dstMR.receiveShadows = srcMR.receiveShadows;
                if (isWf) dstMR.enabled = false;
            }

            SkinnedMeshRenderer srcSMR = src.GetComponent<SkinnedMeshRenderer>();
            if (srcSMR != null && srcSMR.sharedMesh != null && srcSMR.enabled)
            {
                Mesh baked = new Mesh();
                srcSMR.BakeMesh(baked);
                bakedTempMeshes.Add(baked);

                MeshFilter dstMF = targetTransform.gameObject.AddComponent<MeshFilter>();
                dstMF.sharedMesh = baked;
                MeshRenderer dstMR = targetTransform.gameObject.AddComponent<MeshRenderer>();
                dstMR.sharedMaterials = srcSMR.sharedMaterials;
                dstMR.shadowCastingMode = srcSMR.shadowCastingMode;
                dstMR.receiveShadows = srcSMR.receiveShadows;
            }

            for (int i = 0; i < src.childCount; i++)
            {
                CloneVisualChildrenOnly(src.GetChild(i), targetTransform, isRoot: false);
            }
        }

        private void ExtractStockEngineFXConfig(Part p, ModuleEngines eng, out string modelName, out string transformName, out Vector3 localPos, out Vector3 localRot)
        {
            modelName = "";
            transformName = "";
            localPos = Vector3.zero;
            localRot = Vector3.zero;

            if (p == null || p.partInfo == null || p.partInfo.partConfig == null) return;
            ConfigNode effectsNode = p.partInfo.partConfig.GetNode("EFFECTS");
            if (effectsNode == null) return;

            string preferred1 = "";
            string preferred2 = "";
            if (eng is ModuleEnginesFX fxEng)
            {
                preferred1 = fxEng.powerEffectName ?? "";
                preferred2 = fxEng.runningEffectName ?? "";
            }

            string[] candidateNodeNames =
            {
                preferred1, preferred2,
                "power_wet", "running_wet", "running_thrust", "running_closed", "running_open",
                "running_turbine", "power_open", "power_dry", "running", "IonPlume", "exhaust", "running_engine"
            };

            for (int c = 0; c < candidateNodeNames.Length; c++)
            {
                string nName = candidateNodeNames[c];
                if (string.IsNullOrEmpty(nName)) continue;
                ConfigNode sub = effectsNode.GetNode(nName);
                if (sub == null) continue;

                ConfigNode[] mmpNodes = sub.GetNodes("MODEL_MULTI_PARTICLE");
                for (int m = 0; m < mmpNodes.Length; m++)
                {
                    string mName = mmpNodes[m].GetValue("modelName");
                    if (string.IsNullOrEmpty(mName)) continue;

                    modelName = mName;
                    if (mmpNodes[m].HasValue("transformName"))
                        transformName = mmpNodes[m].GetValue("transformName");

                    if (mmpNodes[m].HasValue("localPosition"))
                        localPos = ParseCfgVector3(mmpNodes[m].GetValue("localPosition"));
                    else if (mmpNodes[m].HasValue("localOffset"))
                        localPos = ParseCfgVector3(mmpNodes[m].GetValue("localOffset"));

                    if (mmpNodes[m].HasValue("localRotation"))
                        localRot = ParseCfgVector3(mmpNodes[m].GetValue("localRotation"));
                    return;
                }
            }
        }

        private string GuessEngineCategory(ModuleEngines eng)
        {
            if (eng == null || eng.propellants == null) return "liquid";
            for (int i = 0; i < eng.propellants.Count; i++)
            {
                string n = eng.propellants[i].name;
                if (n == "IntakeAir") return "jet";
                if (n == "SolidFuel") return "srb";
                if (n == "XenonGas") return "ion";
            }
            return "liquid";
        }

        private string GetFallbackStockFXPath(string category)
        {
            if (category == "jet") return "Squad/FX/afterburner_flame";
            if (category == "srb") return "Squad/FX/SRB_Large";
            if (category == "ion") return "Squad/FX/IonPlume";
            return "Squad/FX/ksX_Exhaust";
        }

        private static Vector3 ParseCfgVector3(string s)
        {
            if (string.IsNullOrEmpty(s)) return Vector3.zero;
            string[] parts = s.Split(',');
            if (parts.Length < 3) return Vector3.zero;
            CultureInfo inv = CultureInfo.InvariantCulture;
            float x, y, z;
            float.TryParse(parts[0].Trim(), NumberStyles.Float, inv, out x);
            float.TryParse(parts[1].Trim(), NumberStyles.Float, inv, out y);
            float.TryParse(parts[2].Trim(), NumberStyles.Float, inv, out z);
            return new Vector3(x, y, z);
        }

        public void FixedUpdate()
        {
            if (!isRecording) return;

            Vessel vessel = FlightGlobals.ActiveVessel;
            if (vessel == null || vessel.mainBody == null) return;

            recordElapsedTime += Time.fixedDeltaTime;
            sampleTimer += Time.fixedDeltaTime;

            if (sampleTimer >= SAMPLE_INTERVAL || snapshots.Count == 0)
            {
                sampleTimer = 0f;
                CaptureSnapshot(vessel);
            }
        }

        private void CaptureSnapshot(Vessel vessel)
        {
            CelestialBody body = vessel.mainBody;

            Vector3 wpV = vessel.transform.position;
            Vector3d rootWorldPos = new Vector3d(wpV.x, wpV.y, wpV.z);
            double rootLat = body.GetLatitude(rootWorldPos);
            double rootLon = NormalizeLon(body.GetLongitude(rootWorldPos));
            double rootAlt = body.GetAltitude(rootWorldPos);

            Quaternion localRot = Quaternion.Inverse(body.transform.rotation) * vessel.transform.rotation;

            if (vessel.altitude > recordedMaxAlt) recordedMaxAlt = vessel.altitude;

            if (vesselHasWaterfallMod && !capturedPeakWaterfall && vessel.ctrlState.mainThrottle > 0.35f)
            {
                RefreshWaterfallAtFullThrottle(vessel);
            }

            for (int i = 0; i < liveTrackedParts.Count; i++)
            {
                if (i >= blueprintParts.Count) break;
                if (blueprintParts[i].detachTime < float.MaxValue) continue;

                Part lp = liveTrackedParts[i];
                if (lp == null || lp.vessel != vessel)
                    blueprintParts[i].detachTime = recordElapsedTime;
            }

            ulong engineMask = 0UL;
            for (int i = 0; i < liveTrackedEngines.Count && i < 64; i++)
            {
                ModuleEngines eng = liveTrackedEngines[i];
                if (eng != null && eng.part != null && eng.part.vessel == vessel &&
                    eng.EngineIgnited && (eng.currentThrottle > 0.02f || eng.finalThrust > 0.1f))
                {
                    engineMask |= (1UL << i);
                }
            }

            snapshots.Add(new FlightSnapshot
            {
                time = recordElapsedTime,
                body = body,
                lat = rootLat,
                lon = rootLon,
                alt = rootAlt,
                localRot = localRot,
                speed = vessel.srfSpeed,
                throttle = vessel.ctrlState.mainThrottle,
                activeEnginesMask = engineMask
            });

            trimOut = recordElapsedTime;
        }

        public void Update()
        {
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))
            {
                if (Input.GetKeyDown(KeyCode.B))
                {
                    showStudioWindow = !showStudioWindow;
                    if (showStudioWindow) cinemaHideUI = false;
                }
                if (Input.GetKeyDown(KeyCode.R))
                {
                    RefreshLibrary();
                    showLibraryWindow = !showLibraryWindow;
                    if (showLibraryWindow) cinemaHideUI = false;
                }
                if (Input.GetKeyDown(KeyCode.H))
                {
                    cinemaHideUI = !cinemaHideUI;
                }
            }

            if (isRenderingVideo)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) cancelRenderRequested = true;
                return;
            }

            if (snapshots.Count >= 2)
            {
                float effectiveEnd = Mathf.Max(trimIn + 0.05f, trimOut);
                if (isPlaying)
                {
                    playbackTime += Time.deltaTime * playbackSpeed;
                    if (playbackTime >= effectiveEnd)
                    {
                        playbackTime = effectiveEnd;
                        isPlaying = false;
                    }
                }

                if (ghostRoot != null) UpdateGhostAtTime(playbackTime);
                if (trajectoryLine != null) UpdateTrajectoryLine();
            }

            HandleInteractiveCameraInput();
        }

        public void LateUpdate()
        {
            if (isRenderingVideo) return;
            ApplyActiveCamera(Time.unscaledDeltaTime);
        }

        private bool IsMouseOverAnyWindow()
        {
            if (cinemaHideUI) return false;
            Vector2 guiMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (showStudioWindow && studioRect.Contains(guiMouse)) return true;
            if (showLibraryWindow && libraryRect.Contains(guiMouse)) return true;
            return false;
        }

        private void HandleInteractiveCameraInput()
        {
            if (MapView.MapIsEnabled) return;

            bool overUI = IsMouseOverAnyWindow();
            SetFreeCamInputLock(cameraMode == ReplayCamMode.Free && !overUI);
            if (overUI) return;

            if (cameraMode == ReplayCamMode.Follow)
            {
                if (Input.GetMouseButton(1))
                {
                    followYaw += Input.GetAxis("Mouse X") * 3.5f;
                    followPitch = Mathf.Clamp(followPitch - Input.GetAxis("Mouse Y") * 3.0f, -85f, 85f);
                }
                float scroll = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(scroll) > 0.001f)
                    followDistance = Mathf.Clamp(followDistance * (1f - scroll * 0.8f), 3f, 600f);
            }
            else if (cameraMode == ReplayCamMode.Free)
            {
                EnsureFreeCamInitialized();
                if (freeCamBody == null) return;

                Vector3 worldPos = ToV3(freeCamBody.GetWorldSurfacePosition(freeCamLat, freeCamLon, freeCamAlt));
                Quaternion worldRot = freeCamBody.transform.rotation * freeCamLocalRot;
                Vector3 planetUp = GetPlanetUp(freeCamBody, worldPos);

                if (Input.GetMouseButton(1))
                {
                    float mx = Input.GetAxis("Mouse X") * 2.8f;
                    float my = Input.GetAxis("Mouse Y") * 2.8f;
                    worldRot = Quaternion.AngleAxis(mx, planetUp) * worldRot;
                    worldRot = Quaternion.AngleAxis(-my, worldRot * Vector3.right) * worldRot;
                }

                float speedMult = 1f;
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) speedMult = 4.5f;
                else if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) speedMult = 0.25f;

                Vector3 move = Vector3.zero;
                if (Input.GetKey(KeyCode.W)) move += worldRot * Vector3.forward;
                if (Input.GetKey(KeyCode.S)) move -= worldRot * Vector3.forward;
                if (Input.GetKey(KeyCode.D)) move += worldRot * Vector3.right;
                if (Input.GetKey(KeyCode.A)) move -= worldRot * Vector3.right;
                if (Input.GetKey(KeyCode.E)) move += planetUp;
                if (Input.GetKey(KeyCode.Q)) move -= planetUp;

                if (move.sqrMagnitude > 0.0001f)
                    worldPos += move.normalized * freeCamSpeed * speedMult * Time.unscaledDeltaTime;

                float scroll = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(scroll) > 0.001f)
                    currentFov = Mathf.Clamp(currentFov - scroll * 25f, 12f, 105f);

                Vector3d wp = new Vector3d(worldPos.x, worldPos.y, worldPos.z);
                freeCamLat = freeCamBody.GetLatitude(wp);
                freeCamLon = NormalizeLon(freeCamBody.GetLongitude(wp));
                freeCamAlt = freeCamBody.GetAltitude(wp);
                freeCamLocalRot = Quaternion.Inverse(freeCamBody.transform.rotation) * worldRot;
            }
            else if (cameraMode == ReplayCamMode.FlyBy || cameraMode == ReplayCamMode.Onboard)
            {
                float scroll = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(scroll) > 0.001f)
                    currentFov = Mathf.Clamp(currentFov - scroll * 25f, 12f, 105f);
            }
        }

        private void SetFreeCamInputLock(bool active)
        {
            if (active && !freeCamLockActive)
            {
                InputLockManager.SetControlLock(ControlTypes.ALL_SHIP_CONTROLS, "KSPReplayFreeCam");
                freeCamLockActive = true;
            }
            else if (!active && freeCamLockActive)
            {
                InputLockManager.RemoveControlLock("KSPReplayFreeCam");
                freeCamLockActive = false;
            }
        }

        private void EnsureGhostExists()
        {
            if (ghostRoot == null)
            {
                ghostRoot = new GameObject("KSPReplayRealVesselGhost");
                ghostPartObjects.Clear();
                waterfallSlots.Clear();
                stockPlumeSlots.Clear();

                if (blueprintParts.Count == 0 && FlightGlobals.ActiveVessel != null)
                {
                    CaptureLiveVesselBlueprint(FlightGlobals.ActiveVessel);
                }

                HashSet<int> partsWithWaterfall = new HashSet<int>();

                if (liveBlueprintTemplate != null && blueprintParts.Count > 0)
                {
                    for (int i = 0; i < blueprintParts.Count; i++)
                    {
                        Transform srcPartT = liveBlueprintTemplate.transform.Find($"Part_{i}");
                        GameObject partClone = srcPartT != null
                            ? Instantiate(srcPartT.gameObject, ghostRoot.transform, false)
                            : new GameObject($"EmptyPart_{i}");

                        ghostPartObjects.Add(partClone);
                        RegisterWaterfallPlumesOnPart(partClone, i, partsWithWaterfall);
                    }
                }
                else if (blueprintParts.Count > 0)
                {
                    for (int i = 0; i < blueprintParts.Count; i++)
                    {
                        BlueprintPart bp = blueprintParts[i];
                        GameObject partObj = new GameObject($"Part_{i}");
                        partObj.transform.SetParent(ghostRoot.transform, false);
                        partObj.transform.localPosition = bp.relPos;
                        partObj.transform.localRotation = bp.relRot;
                        partObj.transform.localScale = bp.relScale;

                        AvailablePart ap = PartLoader.getPartInfoByName(bp.partName)
                                        ?? PartLoader.getPartInfoByName(bp.partName.Replace('_', '.'));
                        if (ap != null && ap.partPrefab != null)
                        {
                            Transform modelT = ap.partPrefab.transform.Find("model") ?? ap.partPrefab.FindModelTransform("model") ?? ap.partPrefab.transform;
                            CloneVisualChildrenOnly(modelT, partObj.transform, isRoot: true);
                        }
                        ghostPartObjects.Add(partObj);
                        RegisterWaterfallPlumesOnPart(partObj, i, partsWithWaterfall);
                    }
                }

                ComputeGhostLocalBounds();

                for (int i = 0; i < blueprintEngines.Count; i++)
                {
                    BlueprintEngine be = blueprintEngines[i];
                    if (partsWithWaterfall.Contains(be.partIndex)) continue;

                    SpawnStockParticlePlumeForEngine(i, be);
                }

                GameObject lightObj = new GameObject("GhostEngineLight");
                lightObj.transform.SetParent(ghostRoot.transform, false);
                lightObj.transform.localPosition = new Vector3(0f, ghostLocalBounds.min.y - 1.0f, 0f);
                ghostEngineLight = lightObj.AddComponent<Light>();
                ghostEngineLight.type = LightType.Point;
                ghostEngineLight.color = new Color(1.0f, 0.68f, 0.35f);
                ghostEngineLight.range = 45f;
                ghostEngineLight.intensity = 0f;
            }

            if (lineObj == null)
            {
                lineObj = new GameObject("KSPReplayTrajectoryLine");
                trajectoryLine = lineObj.AddComponent<LineRenderer>();
                trajectoryLine.useWorldSpace = true;
                trajectoryLine.startWidth = 0.6f;
                trajectoryLine.endWidth = 0.6f;
                trajectoryLine.material = new Material(Shader.Find("Sprites/Default"));
                trajectoryLine.startColor = new Color(0f, 1f, 1f, 0.8f);
                trajectoryLine.endColor = new Color(1f, 0.5f, 0f, 0.9f);
            }
        }

        private void RegisterWaterfallPlumesOnPart(GameObject partObj, int partIdx, HashSet<int> partsWithWaterfall)
        {
            Renderer[] rends = partObj.GetComponentsInChildren<Renderer>(true);
            for (int rIdx = 0; rIdx < rends.Length; rIdx++)
            {
                Renderer r = rends[rIdx];
                if (!IsWaterfallRenderer(r) && !r.gameObject.name.StartsWith("WF_FX_")) continue;

                Material mat = r.material;
                float baseB = 1.0f;
                if (mat != null && mat.HasProperty("_Brightness"))
                {
                    float cur = mat.GetFloat("_Brightness");
                    baseB = cur > 0.15f ? cur : 1.0f;
                }

                Vector3 bScale = r.transform.localScale;
                if (bScale.sqrMagnitude < 0.0001f) bScale = Vector3.one;

                r.enabled = false;
                partsWithWaterfall.Add(partIdx);
                waterfallSlots.Add(new WaterfallPlumeSlot
                {
                    partIndex = partIdx,
                    renderer = r,
                    material = mat,
                    baseBrightness = baseB,
                    baseScale = bScale
                });
            }
        }

        private void SpawnStockParticlePlumeForEngine(int engineIdx, BlueprintEngine be)
        {
            string modelToLoad = !string.IsNullOrEmpty(be.fxModelName)
                ? be.fxModelName
                : GetFallbackStockFXPath(be.fallbackCategory);

            GameObject prefab = GameDatabase.Instance != null ? GameDatabase.Instance.GetModel(modelToLoad) : null;
            if (prefab == null && GameDatabase.Instance != null)
            {
                prefab = GameDatabase.Instance.GetModel(GetFallbackStockFXPath(be.fallbackCategory));
            }
            if (prefab == null) return;

            GameObject anchor = new GameObject($"StockPlume_{engineIdx}");
            anchor.transform.SetParent(ghostRoot.transform, false);
            anchor.transform.localPosition = be.relPos;
            anchor.transform.localRotation = be.relRot;

            GameObject fxObj = Instantiate(prefab, anchor.transform, false);
            fxObj.transform.localPosition = be.fxLocalPos;
            fxObj.transform.localRotation = Quaternion.Euler(be.fxLocalRot);

            StockParticlePlumeSlot slot = new StockParticlePlumeSlot
            {
                partIndex = be.partIndex,
                engineIndex = engineIdx,
                fxRoot = fxObj
            };

            ParticleSystem[] pss = fxObj.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < pss.Length; i++)
            {
                ParticleSystem ps = pss[i];
                ParticleSystem.MainModule mainM = ps.main;
                mainM.playOnAwake = false;
                ParticleSystem.EmissionModule emM = ps.emission;
                slot.particleSystems.Add(ps);
                slot.baseRates.Add(emM.rateOverTimeMultiplier);
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            KSPParticleEmitter[] kpes = fxObj.GetComponentsInChildren<KSPParticleEmitter>(true);
            for (int i = 0; i < kpes.Length; i++)
            {
                KSPParticleEmitter kpe = kpes[i];
                kpe.emit = false;
                slot.kspEmitters.Add(kpe);
                slot.baseMinEmit.Add(kpe.minEmission);
                slot.baseMaxEmit.Add(kpe.maxEmission);
            }

            stockPlumeSlots.Add(slot);
        }

        private void ComputeGhostLocalBounds()
        {
            MeshFilter[] mfs = ghostRoot.GetComponentsInChildren<MeshFilter>(true);
            if (mfs.Length == 0)
            {
                ghostLocalBounds = new Bounds(Vector3.zero, new Vector3(2f, 4f, 2f));
                return;
            }

            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            bool any = false;

            for (int i = 0; i < mfs.Length; i++)
            {
                MeshFilter mf = mfs[i];
                if (mf == null || mf.sharedMesh == null) continue;
                if (mf.gameObject.name.StartsWith("WF_FX_")) continue;
                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (IsWaterfallRenderer(mr)) continue;

                Bounds mb = mf.sharedMesh.bounds;
                for (int cx = -1; cx <= 1; cx += 2)
                {
                    for (int cy = -1; cy <= 1; cy += 2)
                    {
                        for (int cz = -1; cz <= 1; cz += 2)
                        {
                            Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3(cx, cy, cz));
                            Vector3 worldP = mf.transform.TransformPoint(corner);
                            Vector3 localP = ghostRoot.transform.InverseTransformPoint(worldP);
                            min = Vector3.Min(min, localP);
                            max = Vector3.Max(max, localP);
                            any = true;
                        }
                    }
                }
            }

            if (any)
            {
                ghostLocalBounds = new Bounds();
                ghostLocalBounds.SetMinMax(min, max);
            }
            else
            {
                ghostLocalBounds = new Bounds(Vector3.zero, new Vector3(2f, 4f, 2f));
            }
        }

        private void DestroyGhostAndLine()
        {
            if (ghostRoot != null) Destroy(ghostRoot);
            if (lineObj != null) Destroy(lineObj);
            ghostRoot = null;
            ghostEngineLight = null;
            lineObj = null;
            trajectoryLine = null;
            ghostPartObjects.Clear();
            waterfallSlots.Clear();
            stockPlumeSlots.Clear();
            hasSmoothedFollow = false;
        }

        private void UpdateGhostAtTime(float targetTime, float simStep = 0f)
        {
            if (snapshots.Count < 2 || ghostRoot == null) return;

            int indexA = 0;
            for (int i = 0; i < snapshots.Count - 1; i++)
            {
                if (snapshots[i + 1].time >= targetTime)
                {
                    indexA = i;
                    break;
                }
                indexA = i;
            }

            int indexB = Mathf.Min(indexA + 1, snapshots.Count - 1);
            FlightSnapshot a = snapshots[indexA];
            FlightSnapshot b = snapshots[indexB];
            if (a.body == null || b.body == null) return;

            float span = b.time - a.time;
            float t = span > 0.0001f ? Mathf.Clamp01((targetTime - a.time) / span) : 0f;

            Vector3d wpA = a.body.GetWorldSurfacePosition(a.lat, a.lon, a.alt);
            Vector3d wpB = b.body.GetWorldSurfacePosition(b.lat, b.lon, b.alt);
            Vector3d interpPos = Vector3d.Lerp(wpA, wpB, t);

            Quaternion worldRotA = a.body.transform.rotation * a.localRot;
            Quaternion worldRotB = b.body.transform.rotation * b.localRot;

            Vector3 pos = ToV3(interpPos);
            Quaternion rot = Quaternion.Slerp(worldRotA, worldRotB, t);

            ghostRoot.transform.position = pos;
            ghostRoot.transform.rotation = rot;

            int aheadIdx = Mathf.Min(indexB + 4, snapshots.Count - 1);
            FlightSnapshot ahead = snapshots[aheadIdx];
            Vector3 aheadPos = ahead.body != null ? ToV3(ahead.body.GetWorldSurfacePosition(ahead.lat, ahead.lon, ahead.alt)) : pos;
            Vector3 delta = aheadPos - pos;
            currentTravelDir = delta.sqrMagnitude > 0.25f ? delta.normalized : (rot * Vector3.up);

            float thr = Mathf.Lerp(a.throttle, b.throttle, t);
            ulong engMask = a.activeEnginesMask;
            currentDisplaySnap = new FlightSnapshot
            {
                time = targetTime,
                body = a.body,
                alt = Mathf.Lerp((float)a.alt, (float)b.alt, t),
                speed = Mathf.Lerp((float)a.speed, (float)b.speed, t),
                throttle = thr,
                activeEnginesMask = engMask
            };

            for (int i = 0; i < ghostPartObjects.Count; i++)
            {
                if (ghostPartObjects[i] == null) continue;
                bool attached = i < blueprintParts.Count ? (targetTime < blueprintParts[i].detachTime) : true;
                ghostPartObjects[i].SetActive(showGhostModel && attached);
            }

            bool anyFlameOn = false;

            for (int i = 0; i < waterfallSlots.Count; i++)
            {
                WaterfallPlumeSlot ws = waterfallSlots[i];
                if (ws.renderer == null) continue;

                bool partAlive = ws.partIndex < blueprintParts.Count && targetTime < blueprintParts[ws.partIndex].detachTime;
                bool engineLit = IsAnyEngineOnForPart(ws.partIndex, engMask, thr);
                bool lit = showGhostModel && partAlive && engineLit;

                ws.renderer.enabled = lit;
                if (lit)
                {
                    anyFlameOn = true;
                    ws.renderer.transform.localScale = ws.baseScale;
                    if (ws.material != null && ws.material.HasProperty("_Brightness"))
                    {
                        ws.material.SetFloat("_Brightness", ws.baseBrightness * Mathf.Clamp(thr, 0.25f, 1.35f));
                    }
                }
            }

            for (int i = 0; i < stockPlumeSlots.Count; i++)
            {
                StockParticlePlumeSlot ss = stockPlumeSlots[i];
                bool partAlive = ss.partIndex < blueprintParts.Count && targetTime < blueprintParts[ss.partIndex].detachTime;
                bool bitOn = ss.engineIndex < 64 && ((engMask & (1UL << ss.engineIndex)) != 0);
                bool lit = showGhostModel && partAlive && (bitOn || (engMask == 0 && thr > 0.05f));

                if (lit) anyFlameOn = true;

                float emitFactor = Mathf.Clamp(thr, 0.25f, 1.25f);
                for (int p = 0; p < ss.particleSystems.Count; p++)
                {
                    ParticleSystem ps = ss.particleSystems[p];
                    if (ps == null) continue;
                    ParticleSystem.MainModule mm = ps.main;
                    mm.simulationSpeed = simStep > 0f ? 1f : Mathf.Clamp(playbackSpeed, 0.1f, 3f);
                    ParticleSystem.EmissionModule em = ps.emission;
                    em.enabled = lit;
                    if (lit)
                    {
                        em.rateOverTimeMultiplier = ss.baseRates[p] * emitFactor;
                        if (simStep > 0f)
                        {
                            ps.Simulate(simStep, true, false, false);
                        }
                        else if (!ps.isPlaying)
                        {
                            ps.Play(true);
                        }
                    }
                    else if (ps.isPlaying)
                    {
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    }
                }

                for (int k = 0; k < ss.kspEmitters.Count; k++)
                {
                    KSPParticleEmitter kpe = ss.kspEmitters[k];
                    if (kpe == null) continue;
                    kpe.emit = lit;
                    if (lit)
                    {
                        kpe.minEmission = (int)(ss.baseMinEmit[k] * emitFactor);
                        kpe.maxEmission = (int)(ss.baseMaxEmit[k] * emitFactor);
                    }
                }
            }

            if (ghostEngineLight != null)
            {
                ghostEngineLight.intensity = anyFlameOn ? Mathf.Max(0.7f, thr * 2.2f) : 0f;
            }

            Vector3 planetUp = GetPlanetUp(a.body, pos);
            Vector3 nose = rot * Vector3.up;
            Vector3 north = Vector3.ProjectOnPlane(a.body.transform.up, planetUp).normalized;
            if (north.sqrMagnitude < 0.01f) north = Vector3.forward;
            Vector3 east = Vector3.Cross(planetUp, north).normalized;

            onboardPitchDeg = 90f - Vector3.Angle(nose, planetUp);
            Vector3 flatNose = Vector3.ProjectOnPlane(nose, planetUp);
            if (flatNose.sqrMagnitude > 0.001f)
            {
                float hdg = Mathf.Atan2(Vector3.Dot(flatNose.normalized, east), Vector3.Dot(flatNose.normalized, north)) * Mathf.Rad2Deg;
                if (hdg < 0f) hdg += 360f;
                onboardHeadingDeg = hdg;
            }
            Vector3 wingRight = rot * Vector3.right;
            onboardRollDeg = 90f - Vector3.Angle(wingRight, planetUp);
        }

        private bool IsAnyEngineOnForPart(int partIndex, ulong engMask, float thr)
        {
            bool foundEngine = false;
            for (int i = 0; i < blueprintEngines.Count; i++)
            {
                if (blueprintEngines[i].partIndex != partIndex) continue;
                foundEngine = true;
                if ((engMask & (1UL << i)) != 0) return true;
            }
            return (engMask == 0 && thr > 0.05f) || (!foundEngine && thr > 0.05f);
        }

        private void UpdateTrajectoryLine()
        {
            if (trajectoryLine == null || snapshots.Count < 2) return;

            trajectoryLine.enabled = showTrajectoryLine;
            if (!showTrajectoryLine) return;

            int maxPoints = 280;
            int count = Mathf.Min(snapshots.Count, maxPoints);
            trajectoryLine.positionCount = count;

            for (int i = 0; i < count; i++)
            {
                int snapIndex = (count == snapshots.Count)
                    ? i
                    : Mathf.RoundToInt((float)i / (count - 1) * (snapshots.Count - 1));

                FlightSnapshot s = snapshots[snapIndex];
                if (s.body == null) continue;

                Vector3d p = s.body.GetWorldSurfacePosition(s.lat, s.lon, s.alt);
                trajectoryLine.SetPosition(i, ToV3(p));
            }
        }

        private void SetCameraMode(ReplayCamMode newMode)
        {
            cameraMode = newMode;
            if (newMode == ReplayCamMode.Player)
            {
                ReleaseCamera();
                SetFreeCamInputLock(false);
                return;
            }

            EnsureGhostExists();
            if (snapshots.Count >= 2 && ghostRoot != null)
                UpdateGhostAtTime(playbackTime);

            if (newMode == ReplayCamMode.FlyBy && !hasFlyByAnchor)
                RelocateFlyByCamera();
            else if (newMode == ReplayCamMode.Free && !hasFreeCamInit)
                EnsureFreeCamInitialized();

            AcquireCamera();
        }

        private void AcquireCamera()
        {
            if (camAcquired || FlightCamera.fetch == null) return;
            savedStockFov = FlightCamera.fetch.mainCamera != null ? FlightCamera.fetch.mainCamera.fieldOfView : 60f;
            FlightCamera.fetch.enabled = false;
            camAcquired = true;
        }

        private void ReleaseCamera()
        {
            if (!camAcquired || FlightCamera.fetch == null) return;
            ApplyFov(savedStockFov);
            FlightCamera.fetch.enabled = true;
            camAcquired = false;
        }

        private void ApplyFov(float fov)
        {
            if (FlightCamera.fetch == null) return;
            if (FlightCamera.fetch.cameras != null)
            {
                for (int i = 0; i < FlightCamera.fetch.cameras.Length; i++)
                {
                    if (FlightCamera.fetch.cameras[i] != null)
                        FlightCamera.fetch.cameras[i].fieldOfView = fov;
                }
            }
            if (FlightCamera.fetch.mainCamera != null)
                FlightCamera.fetch.mainCamera.fieldOfView = fov;
        }

        private void EnsureFreeCamInitialized()
        {
            if (hasFreeCamInit) return;
            CelestialBody body = GetReferenceBody();
            if (body == null) return;

            Vector3 startPos = FlightCamera.fetch != null ? FlightCamera.fetch.transform.position : Vector3.zero;
            Quaternion startRot = FlightCamera.fetch != null ? FlightCamera.fetch.transform.rotation : Quaternion.identity;

            if (ghostRoot != null && snapshots.Count >= 2)
            {
                Vector3 center = ghostRoot.transform.TransformPoint(ghostLocalBounds.center);
                float dist = Mathf.Max(15f, ghostLocalBounds.size.magnitude * 1.4f);
                startPos = center - ghostRoot.transform.forward * dist + GetPlanetUp(body, center) * (dist * 0.3f);
                startRot = Quaternion.LookRotation((center - startPos).normalized, GetPlanetUp(body, startPos));
            }

            Vector3d wp = new Vector3d(startPos.x, startPos.y, startPos.z);
            freeCamBody = body;
            freeCamLat = body.GetLatitude(wp);
            freeCamLon = NormalizeLon(body.GetLongitude(wp));
            freeCamAlt = body.GetAltitude(wp);
            freeCamLocalRot = Quaternion.Inverse(body.transform.rotation) * startRot;
            hasFreeCamInit = true;
        }

        private void SnapFreeCamToGhost()
        {
            hasFreeCamInit = false;
            EnsureFreeCamInitialized();
        }

        private void RelocateFlyByCamera()
        {
            CelestialBody body = GetReferenceBody();
            if (body == null) return;

            Vector3 targetPos = ghostRoot != null ? ghostRoot.transform.TransformPoint(ghostLocalBounds.center) :
                (FlightGlobals.ActiveVessel != null ? (Vector3)FlightGlobals.ActiveVessel.GetWorldPos3D() : Vector3.zero);
            Vector3 planetUp = GetPlanetUp(body, targetPos);

            Vector3 dir = currentTravelDir.sqrMagnitude > 0.01f ? currentTravelDir.normalized : planetUp;
            Vector3 side = Vector3.Cross(dir, planetUp);
            if (side.sqrMagnitude < 0.001f) side = Vector3.Cross(dir, Vector3.right);
            side.Normalize();

            Vector3 camWorldPos = targetPos + dir * flyByAheadDist + side * flyBySideDist + planetUp * flyByHeightDist;
            Vector3d wp = new Vector3d(camWorldPos.x, camWorldPos.y, camWorldPos.z);

            flyByBody = body;
            flyByLat = body.GetLatitude(wp);
            flyByLon = NormalizeLon(body.GetLongitude(wp));
            flyByAlt = body.GetAltitude(wp);
            hasFlyByAnchor = true;
        }

        private float ApplyActiveCamera(float dt)
        {
            if (cameraMode == ReplayCamMode.Player || FlightCamera.fetch == null || MapView.MapIsEnabled)
                return currentFov;

            AcquireCamera();

            Vector3 outPos;
            Quaternion outRot;
            float outFov = currentFov;

            if (cameraMode == ReplayCamMode.Director && keyframes.Count > 0)
                ComputeDirectorPose(playbackTime, dt, out outPos, out outRot, out outFov);
            else
                ComputeSingleModePose(cameraMode, followYaw, followPitch, followDistance, onboardPreset, currentFov, dt, out outPos, out outRot, out outFov);

            FlightCamera.fetch.transform.position = outPos;
            FlightCamera.fetch.transform.rotation = outRot;
            ApplyFov(outFov);
            return outFov;
        }

        private void ComputeDirectorPose(float time, float dt, out Vector3 pos, out Quaternion rot, out float fov)
        {
            int idxA = 0;
            for (int i = 0; i < keyframes.Count; i++)
            {
                if (keyframes[i].time <= time) idxA = i;
                else break;
            }

            CameraKeyframe kfA = keyframes[idxA];
            CameraKeyframe kfB = (idxA + 1 < keyframes.Count) ? keyframes[idxA + 1] : null;

            ComputeKeyframePose(kfA, dt, out pos, out rot, out fov);

            if (kfA.smoothTransition && kfB != null && kfB.time > kfA.time && time >= kfA.time)
            {
                float rawT = Mathf.Clamp01((time - kfA.time) / (kfB.time - kfA.time));
                float smoothT = Mathf.SmoothStep(0f, 1f, rawT);

                ComputeKeyframePose(kfB, dt, out Vector3 posB, out Quaternion rotB, out float fovB);
                pos = Vector3.Lerp(pos, posB, smoothT);
                rot = Quaternion.Slerp(rot, rotB, smoothT);
                fov = Mathf.Lerp(fov, fovB, smoothT);
            }
        }

        private void ComputeKeyframePose(CameraKeyframe kf, float dt, out Vector3 pos, out Quaternion rot, out float fov)
        {
            if (kf.camMode == ReplayCamMode.Free)
            {
                CelestialBody b = FlightGlobals.Bodies.Find(x => x.name == kf.bodyName) ?? GetReferenceBody();
                if (b != null)
                {
                    pos = ToV3(b.GetWorldSurfacePosition(kf.lat, kf.lon, kf.alt));
                    rot = b.transform.rotation * kf.localRot;
                    fov = kf.fov;
                    return;
                }
            }
            else if (kf.camMode == ReplayCamMode.FlyBy)
            {
                CelestialBody b = FlightGlobals.Bodies.Find(x => x.name == kf.bodyName) ?? GetReferenceBody();
                if (b != null && ghostRoot != null)
                {
                    pos = ToV3(b.GetWorldSurfacePosition(kf.lat, kf.lon, kf.alt));
                    Vector3 target = ghostRoot.transform.TransformPoint(ghostLocalBounds.center);
                    Vector3 toGhost = target - pos;
                    rot = toGhost.sqrMagnitude > 0.01f
                        ? Quaternion.LookRotation(toGhost.normalized, GetPlanetUp(b, pos))
                        : (b.transform.rotation * kf.localRot);
                    fov = kf.fov;
                    return;
                }
            }

            ComputeSingleModePose(kf.camMode, kf.followYaw, kf.followPitch, kf.followDistance, kf.onboardPreset, kf.fov, dt, out pos, out rot, out fov);
        }

        private void ComputeSingleModePose(
            ReplayCamMode mode, float fYaw, float fPitch, float fDist, OnboardPreset preset, float targetFov, float dt,
            out Vector3 pos, out Quaternion rot, out float fov)
        {
            fov = targetFov;
            CelestialBody body = GetReferenceBody();
            Vector3 ghostCenter = ghostRoot != null
                ? ghostRoot.transform.TransformPoint(ghostLocalBounds.center)
                : (FlightGlobals.ActiveVessel != null ? (Vector3)FlightGlobals.ActiveVessel.GetWorldPos3D() : Vector3.zero);
            Quaternion ghostRot = ghostRoot != null ? ghostRoot.transform.rotation : Quaternion.identity;
            Vector3 planetUp = GetPlanetUp(body, ghostCenter);

            switch (mode)
            {
                case ReplayCamMode.Follow:
                    {
                        Quaternion baseFrame;
                        if (followAligned)
                            baseFrame = Quaternion.LookRotation(ghostRot * Vector3.up, ghostRot * (-Vector3.forward));
                        else
                        {
                            Vector3 north = Vector3.ProjectOnPlane(body != null ? body.transform.up : Vector3.up, planetUp);
                            if (north.sqrMagnitude < 0.01f) north = Vector3.ProjectOnPlane(Vector3.forward, planetUp);
                            baseFrame = Quaternion.LookRotation(north.normalized, planetUp);
                        }

                        Quaternion orbitRot = baseFrame * Quaternion.Euler(fPitch, fYaw, 0f);
                        Vector3 desiredPos = ghostCenter - (orbitRot * Vector3.forward) * fDist;

                        if (followSmoothing > 0.1f && dt > 0f)
                        {
                            if (!hasSmoothedFollow)
                            {
                                smoothedFollowPos = desiredPos;
                                hasSmoothedFollow = true;
                            }
                            float lerpFactor = 1f - Mathf.Exp(-followSmoothing * dt);
                            smoothedFollowPos = Vector3.Lerp(smoothedFollowPos, desiredPos, lerpFactor);
                            pos = smoothedFollowPos;
                        }
                        else
                        {
                            pos = desiredPos;
                            smoothedFollowPos = desiredPos;
                            hasSmoothedFollow = true;
                        }

                        Vector3 lookUp = followAligned ? (ghostRot * (-Vector3.forward)) : planetUp;
                        rot = Quaternion.LookRotation((ghostCenter - pos).normalized, lookUp);
                        break;
                    }

                case ReplayCamMode.FlyBy:
                    {
                        if (!hasFlyByAnchor || flyByBody == null) RelocateFlyByCamera();

                        pos = flyByBody != null
                            ? ToV3(flyByBody.GetWorldSurfacePosition(flyByLat, flyByLon, flyByAlt))
                            : ghostCenter + Vector3.forward * 50f;

                        if (autoRelocateFlyBy && Vector3.Distance(pos, ghostCenter) > flyByMaxRange)
                        {
                            RelocateFlyByCamera();
                            if (flyByBody != null)
                                pos = ToV3(flyByBody.GetWorldSurfacePosition(flyByLat, flyByLon, flyByAlt));
                        }

                        Vector3 dirToGhost = ghostCenter - pos;
                        rot = dirToGhost.sqrMagnitude > 0.001f
                            ? Quaternion.LookRotation(dirToGhost.normalized, GetPlanetUp(flyByBody ?? body, pos))
                            : Quaternion.identity;
                        break;
                    }

                case ReplayCamMode.Free:
                    {
                        EnsureFreeCamInitialized();
                        if (freeCamBody != null)
                        {
                            pos = ToV3(freeCamBody.GetWorldSurfacePosition(freeCamLat, freeCamLon, freeCamAlt));
                            rot = freeCamBody.transform.rotation * freeCamLocalRot;
                        }
                        else
                        {
                            pos = ghostCenter - Vector3.forward * 25f;
                            rot = Quaternion.identity;
                        }
                        break;
                    }

                case ReplayCamMode.Onboard:
                    {
                        Vector3 gUp = ghostRot * Vector3.up;
                        Vector3 gRoof = ghostRot * (-Vector3.forward);

                        if (ghostRoot != null)
                        {
                            if (preset == OnboardPreset.Front)
                            {
                                pos = ghostRoot.transform.TransformPoint(new Vector3(0f, ghostLocalBounds.max.y + 0.35f, -ghostLocalBounds.extents.z * 0.25f));
                                rot = Quaternion.LookRotation(gUp, gRoof);
                            }
                            else if (preset == OnboardPreset.Booster)
                            {
                                pos = ghostRoot.transform.TransformPoint(new Vector3(0f, Mathf.Lerp(ghostLocalBounds.center.y, ghostLocalBounds.max.y, 0.7f), ghostLocalBounds.min.z - 0.85f));
                                Vector3 tailTarget = ghostRoot.transform.TransformPoint(new Vector3(0f, ghostLocalBounds.min.y - 2.0f, 0f));
                                rot = Quaternion.LookRotation((tailTarget - pos).normalized, gRoof);
                            }
                            else if (preset == OnboardPreset.Side)
                            {
                                pos = ghostRoot.transform.TransformPoint(new Vector3(ghostLocalBounds.max.x + 1.2f, ghostLocalBounds.center.y, -ghostLocalBounds.extents.z * 0.4f));
                                rot = Quaternion.LookRotation((ghostCenter - pos).normalized, gRoof);
                            }
                            else
                            {
                                pos = ghostRoot.transform.TransformPoint(new Vector3(0f, ghostLocalBounds.center.y + 0.5f, ghostLocalBounds.max.z + 0.9f));
                                rot = Quaternion.LookRotation((gUp - ghostRot * Vector3.forward * 0.15f).normalized, gRoof);
                            }
                        }
                        else
                        {
                            pos = ghostCenter;
                            rot = Quaternion.LookRotation(gUp, gRoof);
                        }
                        break;
                    }

                default:
                    {
                        pos = FlightCamera.fetch != null ? FlightCamera.fetch.transform.position : ghostCenter;
                        rot = FlightCamera.fetch != null ? FlightCamera.fetch.transform.rotation : Quaternion.identity;
                        break;
                    }
            }
        }

        private string SanitizeFileName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "KSPReplay_Vuelo";
            foreach (char c in Path.GetInvalidFileNameChars()) raw = raw.Replace(c, '_');
            return raw.Trim();
        }

        private void SaveReplayProject(string name)
        {
            if (snapshots.Count < 2)
            {
                ScreenMessages.PostScreenMessage("KSP Replay: No hay vuelo grabado para guardar.", 3f, ScreenMessageStyle.UPPER_CENTER);
                return;
            }

            Directory.CreateDirectory(KSPReplayShared.ReplaysFolder);
            string safeName = SanitizeFileName(name);
            string path = Path.Combine(KSPReplayShared.ReplaysFolder, safeName + ".kspr");

            CultureInfo inv = CultureInfo.InvariantCulture;
            CelestialBody mainB = snapshots[0].body;
            float dur = snapshots[snapshots.Count - 1].time;

            double maxAltFound = 0;
            for (int i = 0; i < snapshots.Count; i++)
                if (snapshots[i].alt > maxAltFound) maxAltFound = snapshots[i].alt;

            ConfigNode root = new ConfigNode("KSP_REPLAY");
            root.AddValue("version", "0.6");
            root.AddValue("vesselName", string.IsNullOrEmpty(recordedVesselName) ? "Nave" : recordedVesselName);
            root.AddValue("mainBody", mainB != null ? mainB.name : "Kerbin");
            root.AddValue("duration", dur.ToString("F1", inv));
            root.AddValue("maxAlt", maxAltFound.ToString("F0", inv));
            root.AddValue("savedDate", DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            root.AddValue("keyframeCount", keyframes.Count.ToString(inv));
            root.AddValue("trimIn", trimIn.ToString(inv));
            root.AddValue("trimOut", trimOut.ToString(inv));
            root.AddValue("playbackSpeed", playbackSpeed.ToString(inv));

            for (int i = 0; i < blueprintParts.Count; i++)
            {
                BlueprintPart bp = blueprintParts[i];
                ConfigNode pn = root.AddNode("BLUEPRINT_PART");
                pn.AddValue("name", bp.partName);
                pn.AddValue("px", bp.relPos.x.ToString("R", inv));
                pn.AddValue("py", bp.relPos.y.ToString("R", inv));
                pn.AddValue("pz", bp.relPos.z.ToString("R", inv));
                pn.AddValue("rx", bp.relRot.x.ToString("R", inv));
                pn.AddValue("ry", bp.relRot.y.ToString("R", inv));
                pn.AddValue("rz", bp.relRot.z.ToString("R", inv));
                pn.AddValue("rw", bp.relRot.w.ToString("R", inv));
                pn.AddValue("sx", bp.relScale.x.ToString("R", inv));
                pn.AddValue("sy", bp.relScale.y.ToString("R", inv));
                pn.AddValue("sz", bp.relScale.z.ToString("R", inv));
                if (bp.detachTime < float.MaxValue)
                    pn.AddValue("det", bp.detachTime.ToString("R", inv));
            }

            for (int i = 0; i < blueprintEngines.Count; i++)
            {
                BlueprintEngine be = blueprintEngines[i];
                ConfigNode en = root.AddNode("BLUEPRINT_ENGINE");
                en.AddValue("pi", be.partIndex.ToString(inv));
                en.AddValue("px", be.relPos.x.ToString("R", inv));
                en.AddValue("py", be.relPos.y.ToString("R", inv));
                en.AddValue("pz", be.relPos.z.ToString("R", inv));
                en.AddValue("rx", be.relRot.x.ToString("R", inv));
                en.AddValue("ry", be.relRot.y.ToString("R", inv));
                en.AddValue("rz", be.relRot.z.ToString("R", inv));
                en.AddValue("rw", be.relRot.w.ToString("R", inv));
                en.AddValue("mt", be.maxThrust.ToString(inv));
                if (!string.IsNullOrEmpty(be.fxModelName)) en.AddValue("fx", be.fxModelName);
                en.AddValue("fxpx", be.fxLocalPos.x.ToString("R", inv));
                en.AddValue("fxpy", be.fxLocalPos.y.ToString("R", inv));
                en.AddValue("fxpz", be.fxLocalPos.z.ToString("R", inv));
                en.AddValue("fxrx", be.fxLocalRot.x.ToString("R", inv));
                en.AddValue("fxry", be.fxLocalRot.y.ToString("R", inv));
                en.AddValue("fxrz", be.fxLocalRot.z.ToString("R", inv));
                en.AddValue("cat", be.fallbackCategory);
            }

            for (int i = 0; i < snapshots.Count; i++)
            {
                FlightSnapshot s = snapshots[i];
                ConfigNode sn = root.AddNode("SNAPSHOT");
                sn.AddValue("t", s.time.ToString(inv));
                sn.AddValue("body", s.body != null ? s.body.name : "Kerbin");
                sn.AddValue("lat", s.lat.ToString("R", inv));
                sn.AddValue("lon", s.lon.ToString("R", inv));
                sn.AddValue("alt", s.alt.ToString("R", inv));
                sn.AddValue("rx", s.localRot.x.ToString("R", inv));
                sn.AddValue("ry", s.localRot.y.ToString("R", inv));
                sn.AddValue("rz", s.localRot.z.ToString("R", inv));
                sn.AddValue("rw", s.localRot.w.ToString("R", inv));
                sn.AddValue("spd", s.speed.ToString(inv));
                sn.AddValue("thr", s.throttle.ToString(inv));
                if (s.activeEnginesMask != 0UL)
                    sn.AddValue("eng", s.activeEnginesMask.ToString(inv));
            }

            for (int i = 0; i < keyframes.Count; i++)
            {
                CameraKeyframe k = keyframes[i];
                ConfigNode kn = root.AddNode("KEYFRAME");
                kn.AddValue("t", k.time.ToString(inv));
                kn.AddValue("mode", ((int)k.camMode).ToString(inv));
                kn.AddValue("fov", k.fov.ToString(inv));
                kn.AddValue("smooth", k.smoothTransition.ToString());
                kn.AddValue("body", k.bodyName);
                kn.AddValue("lat", k.lat.ToString("R", inv));
                kn.AddValue("lon", k.lon.ToString("R", inv));
                kn.AddValue("alt", k.alt.ToString("R", inv));
                kn.AddValue("rx", k.localRot.x.ToString("R", inv));
                kn.AddValue("ry", k.localRot.y.ToString("R", inv));
                kn.AddValue("rz", k.localRot.z.ToString("R", inv));
                kn.AddValue("rw", k.localRot.w.ToString("R", inv));
                kn.AddValue("fyaw", k.followYaw.ToString(inv));
                kn.AddValue("fpitch", k.followPitch.ToString(inv));
                kn.AddValue("fdist", k.followDistance.ToString(inv));
                kn.AddValue("preset", ((int)k.onboardPreset).ToString(inv));
            }

            root.Save(path);
            RefreshLibrary();
            lastExportStatus = $"Guardado en Mis Replays: {safeName}.kspr";
            ScreenMessages.PostScreenMessage($"KSP Replay: Guardado '{safeName}'", 3f, ScreenMessageStyle.UPPER_CENTER);
        }

        private void LoadReplayProject(string name, bool autoPlay = false)
        {
            string path = Path.Combine(KSPReplayShared.ReplaysFolder, name + ".kspr");
            if (!File.Exists(path)) return;

            ConfigNode root = ConfigNode.Load(path);
            if (root == null) return;

            CultureInfo inv = CultureInfo.InvariantCulture;
            isRecording = false;
            isPlaying = false;
            DestroyGhostAndLine();
            ClearBlueprintTemplate();

            snapshots.Clear();
            keyframes.Clear();
            blueprintParts.Clear();
            blueprintEngines.Clear();
            liveTrackedParts.Clear();
            liveTrackedEngines.Clear();

            recordedVesselName = root.HasValue("vesselName") ? root.GetValue("vesselName") : name;

            ConfigNode[] partNodes = root.GetNodes("BLUEPRINT_PART");
            for (int i = 0; i < partNodes.Length; i++)
            {
                ConfigNode pn = partNodes[i];
                Quaternion q = new Quaternion(
                    float.Parse(pn.GetValue("rx"), inv),
                    float.Parse(pn.GetValue("ry"), inv),
                    float.Parse(pn.GetValue("rz"), inv),
                    float.Parse(pn.GetValue("rw"), inv)
                );
                q.Normalize();

                blueprintParts.Add(new BlueprintPart
                {
                    partName = pn.GetValue("name"),
                    relPos = new Vector3(float.Parse(pn.GetValue("px"), inv), float.Parse(pn.GetValue("py"), inv), float.Parse(pn.GetValue("pz"), inv)),
                    relRot = q,
                    relScale = new Vector3(float.Parse(pn.GetValue("sx"), inv), float.Parse(pn.GetValue("sy"), inv), float.Parse(pn.GetValue("sz"), inv)),
                    detachTime = pn.HasValue("det") ? float.Parse(pn.GetValue("det"), inv) : float.MaxValue
                });
            }

            ConfigNode[] engNodes = root.GetNodes("BLUEPRINT_ENGINE");
            for (int i = 0; i < engNodes.Length; i++)
            {
                ConfigNode en = engNodes[i];
                Quaternion q = new Quaternion(
                    float.Parse(en.GetValue("rx"), inv),
                    float.Parse(en.GetValue("ry"), inv),
                    float.Parse(en.GetValue("rz"), inv),
                    float.Parse(en.GetValue("rw"), inv)
                );
                q.Normalize();

                blueprintEngines.Add(new BlueprintEngine
                {
                    partIndex = int.Parse(en.GetValue("pi"), inv),
                    relPos = new Vector3(float.Parse(en.GetValue("px"), inv), float.Parse(en.GetValue("py"), inv), float.Parse(en.GetValue("pz"), inv)),
                    relRot = q,
                    maxThrust = en.HasValue("mt") ? float.Parse(en.GetValue("mt"), inv) : 50f,
                    fxModelName = en.HasValue("fx") ? en.GetValue("fx") : "",
                    fxLocalPos = en.HasValue("fxpx") ? new Vector3(float.Parse(en.GetValue("fxpx"), inv), float.Parse(en.GetValue("fxpy"), inv), float.Parse(en.GetValue("fxpz"), inv)) : Vector3.zero,
                    fxLocalRot = en.HasValue("fxrx") ? new Vector3(float.Parse(en.GetValue("fxrx"), inv), float.Parse(en.GetValue("fxry"), inv), float.Parse(en.GetValue("fxrz"), inv)) : Vector3.zero,
                    fallbackCategory = en.HasValue("cat") ? en.GetValue("cat") : "liquid"
                });
            }

            ConfigNode[] snapNodes = root.GetNodes("SNAPSHOT");
            for (int i = 0; i < snapNodes.Length; i++)
            {
                ConfigNode sn = snapNodes[i];
                string bName = sn.GetValue("body");
                CelestialBody b = FlightGlobals.Bodies.Find(x => x.name == bName) ?? GetReferenceBody();
                Quaternion q = new Quaternion(
                    float.Parse(sn.GetValue("rx"), inv),
                    float.Parse(sn.GetValue("ry"), inv),
                    float.Parse(sn.GetValue("rz"), inv),
                    float.Parse(sn.GetValue("rw"), inv)
                );
                q.Normalize();

                double altVal = double.Parse(sn.GetValue("alt"), inv);
                if (altVal > recordedMaxAlt) recordedMaxAlt = altVal;

                ulong eMask = sn.HasValue("eng") ? ulong.Parse(sn.GetValue("eng"), inv) : 0UL;

                snapshots.Add(new FlightSnapshot
                {
                    time = float.Parse(sn.GetValue("t"), inv),
                    body = b,
                    lat = double.Parse(sn.GetValue("lat"), inv),
                    lon = double.Parse(sn.GetValue("lon"), inv),
                    alt = altVal,
                    localRot = q,
                    speed = double.Parse(sn.GetValue("spd"), inv),
                    throttle = float.Parse(sn.GetValue("thr"), inv),
                    activeEnginesMask = eMask
                });
            }

            ConfigNode[] kfNodes = root.GetNodes("KEYFRAME");
            for (int i = 0; i < kfNodes.Length; i++)
            {
                ConfigNode kn = kfNodes[i];
                Quaternion q = new Quaternion(
                    float.Parse(kn.GetValue("rx"), inv),
                    float.Parse(kn.GetValue("ry"), inv),
                    float.Parse(kn.GetValue("rz"), inv),
                    float.Parse(kn.GetValue("rw"), inv)
                );
                q.Normalize();

                keyframes.Add(new CameraKeyframe
                {
                    time = float.Parse(kn.GetValue("t"), inv),
                    camMode = (ReplayCamMode)int.Parse(kn.GetValue("mode"), inv),
                    fov = float.Parse(kn.GetValue("fov"), inv),
                    smoothTransition = bool.Parse(kn.GetValue("smooth")),
                    bodyName = kn.GetValue("body"),
                    lat = double.Parse(kn.GetValue("lat"), inv),
                    lon = double.Parse(kn.GetValue("lon"), inv),
                    alt = double.Parse(kn.GetValue("alt"), inv),
                    localRot = q,
                    followYaw = float.Parse(kn.GetValue("fyaw"), inv),
                    followPitch = float.Parse(kn.GetValue("fpitch"), inv),
                    followDistance = float.Parse(kn.GetValue("fdist"), inv),
                    onboardPreset = (OnboardPreset)int.Parse(kn.GetValue("preset"), inv)
                });
            }

            float maxT = snapshots.Count >= 2 ? snapshots[snapshots.Count - 1].time : 0f;
            recordElapsedTime = maxT;
            trimIn = root.HasValue("trimIn") ? Mathf.Clamp(float.Parse(root.GetValue("trimIn"), inv), 0f, maxT) : 0f;
            trimOut = root.HasValue("trimOut") ? Mathf.Clamp(float.Parse(root.GetValue("trimOut"), inv), 0f, maxT) : maxT;
            if (trimOut <= trimIn) trimOut = maxT;
            if (root.HasValue("playbackSpeed")) playbackSpeed = float.Parse(root.GetValue("playbackSpeed"), inv);

            playbackTime = trimIn;
            projectName = name;
            hasFlyByAnchor = false;
            hasFreeCamInit = false;
            EnsureGhostExists();
            if (snapshots.Count >= 2) UpdateGhostAtTime(playbackTime);

            if (autoPlay)
            {
                if (keyframes.Count > 0) SetCameraMode(ReplayCamMode.Director);
                else if (cameraMode == ReplayCamMode.Player) SetCameraMode(ReplayCamMode.Follow);
                isPlaying = true;
            }

            lastExportStatus = $"Cargado '{name}' ({blueprintParts.Count} piezas)";
            ScreenMessages.PostScreenMessage($"KSP Replay: Cargado '{name}'", 3f, ScreenMessageStyle.UPPER_CENTER);
        }

        private void ExportTelemetryCSV(string name)
        {
            if (snapshots.Count < 2) return;
            Directory.CreateDirectory(KSPReplayShared.ExportsFolder);
            string safeName = SanitizeFileName(name);
            string path = Path.Combine(KSPReplayShared.ExportsFolder, safeName + "_telemetria.csv");
            CultureInfo inv = CultureInfo.InvariantCulture;

            using (StreamWriter sw = new StreamWriter(path))
            {
                sw.WriteLine("Tiempo_s,Planeta,Latitud,Longitud,Altitud_m,Velocidad_ms,Acelerador_0_1");
                for (int i = 0; i < snapshots.Count; i++)
                {
                    FlightSnapshot s = snapshots[i];
                    if (s.time < trimIn || s.time > trimOut) continue;
                    string b = s.body != null ? s.body.name : "Unknown";
                    sw.WriteLine($"{s.time.ToString("F3", inv)},{b},{s.lat.ToString("F6", inv)},{s.lon.ToString("F6", inv)},{s.alt.ToString("F2", inv)},{s.speed.ToString("F2", inv)},{s.throttle.ToString("F3", inv)}");
                }
            }

            lastExportStatus = $"CSV guardado: {safeName}_telemetria.csv";
            ScreenMessages.PostScreenMessage("KSP Replay: Telemetría CSV exportada.", 3f, ScreenMessageStyle.UPPER_CENTER);
        }

        private List<Camera> CollectSceneRenderCameras()
        {
            List<Camera> result = new List<Camera>();
            Camera[] all = Camera.allCameras;
            Camera[] flightCams = FlightCamera.fetch != null ? FlightCamera.fetch.cameras : null;

            for (int i = 0; i < all.Length; i++)
            {
                Camera c = all[i];
                if (c == null || !c.enabled || c.orthographic) continue;

                bool isFlightCam = flightCams != null && Array.IndexOf(flightCams, c) >= 0;
                bool isMainCam = FlightCamera.fetch != null && c == FlightCamera.fetch.mainCamera;
                bool isSpaceCam = c.name == "GalaxyCamera" || c.name == "Camera ScaledSpace" || c.name == "Camera 01" || c.name == "Camera 00";

                if (isFlightCam || isMainCam || isSpaceCam)
                {
                    if (!result.Contains(c)) result.Add(c);
                }
            }

            result.Sort((a, b) => a.depth.CompareTo(b.depth));
            return result;
        }

        private void GetExportResolution(out int width, out int height)
        {
            if (exportResolutionMode == 0)
            {
                width = 1280;
                height = 720;
            }
            else if (exportResolutionMode == 1)
            {
                width = 1920;
                height = 1080;
            }
            else
            {
                width = Screen.width;
                height = Screen.height;
            }
        }

        private IEnumerator RenderMP4Coroutine(string name)
        {
            if (snapshots.Count < 2 || string.IsNullOrEmpty(detectedFfmpegPath)) yield break;

            Directory.CreateDirectory(KSPReplayShared.ExportsFolder);
            string safeName = SanitizeFileName(name);
            string mp4FileName = $"{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.mp4";
            string mp4Path = Path.Combine(KSPReplayShared.ExportsFolder, mp4FileName);

            int capW, capH;
            GetExportResolution(out capW, out capH);

            isPlaying = false;
            isRenderingVideo = true;
            cancelRenderRequested = false;
            renderModeLabel = exportTurboBackground ? "MP4 Turbo" : "MP4";
            renderStartRealTime = Time.realtimeSinceStartup;
            lastFfmpegErr = "";

            EnsureGhostExists();
            if (exportUseDirector && keyframes.Count > 0) SetCameraMode(ReplayCamMode.Director);
            else if (cameraMode == ReplayCamMode.Player) SetCameraMode(ReplayCamMode.Follow);

            string ffArgs = $"-y -f rawvideo -pixel_format rgb24 -video_size {capW}x{capH} -framerate {exportFps} -i - " +
                            $"-vf \"vflip,scale=trunc(iw/2)*2:trunc(ih/2)*2\" -c:v libx264 -pix_fmt yuv420p -preset ultrafast -crf {mp4Crf} \"{mp4Path}\"";

            bool startedOk = false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = detectedFfmpegPath,
                    Arguments = ffArgs,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = false
                };
                activeFfmpegProcess = new Process { StartInfo = psi };
                activeFfmpegProcess.ErrorDataReceived += (sender, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data)) lastFfmpegErr = e.Data;
                };
                startedOk = activeFfmpegProcess.Start();
                if (startedOk) activeFfmpegProcess.BeginErrorReadLine();
            }
            catch (Exception ex)
            {
                lastExportStatus = "Error al arrancar FFmpeg: " + ex.Message;
                startedOk = false;
            }

            if (!startedOk || activeFfmpegProcess == null)
            {
                ForceCloseFFmpeg();
                isRenderingVideo = false;
                yield break;
            }

            float startT = trimIn;
            float endT = Mathf.Max(trimIn + 0.05f, trimOut);
            float step = 1f / Mathf.Max(1, exportFps);
            renderTotalFrames = Mathf.Max(1, Mathf.CeilToInt((endT - startT) / step));
            renderFrameIndex = 0;

            Texture2D frameTex = new Texture2D(capW, capH, TextureFormat.RGB24, false);
            RenderTexture offscreenRT = null;
            List<Camera> sceneCams = null;

            if (exportTurboBackground)
            {
                sceneCams = CollectSceneRenderCameras();
                if (sceneCams.Count == 0)
                {
                    exportTurboBackground = false;
                }
                else
                {
                    offscreenRT = new RenderTexture(capW, capH, 24, RenderTextureFormat.ARGB32);
                    offscreenRT.Create();
                }
            }

            if (!exportTurboBackground)
            {
                capW = Screen.width;
                capH = Screen.height;
                Destroy(frameTex);
                frameTex = new Texture2D(capW, capH, TextureFormat.RGB24, false);
            }

            bool aborted = false;

            if (exportTurboBackground && offscreenRT != null && sceneCams != null)
            {
                int batchCounter = 0;

                for (float t = startT; t <= endT + 0.0001f; t += step)
                {
                    if (cancelRenderRequested || Input.GetKeyDown(KeyCode.Escape))
                    {
                        aborted = true;
                        break;
                    }

                    playbackTime = Mathf.Min(t, endT);
                    UpdateGhostAtTime(playbackTime, simStep: step);
                    if (trajectoryLine != null) UpdateTrajectoryLine();
                    float usedFov = ApplyActiveCamera(step);

                    Quaternion camRot = FlightCamera.fetch != null ? FlightCamera.fetch.transform.rotation : Quaternion.identity;

                    for (int cIdx = 0; cIdx < sceneCams.Count; cIdx++)
                    {
                        Camera c = sceneCams[cIdx];
                        if (c == null) continue;

                        RenderTexture prevTarget = c.targetTexture;
                        float prevFov = c.fieldOfView;
                        Quaternion prevCRot = c.transform.rotation;
                        bool syncExternalRot = c.name == "GalaxyCamera" || c.name == "Camera ScaledSpace";

                        if (syncExternalRot) c.transform.rotation = camRot;
                        c.fieldOfView = usedFov;
                        c.targetTexture = offscreenRT;
                        c.Render();
                        c.targetTexture = prevTarget;
                        c.fieldOfView = prevFov;
                        if (syncExternalRot) c.transform.rotation = prevCRot;
                    }

                    RenderTexture prevActive = RenderTexture.active;
                    RenderTexture.active = offscreenRT;
                    frameTex.ReadPixels(new Rect(0, 0, capW, capH), 0, 0);
                    RenderTexture.active = prevActive;

                    byte[] rawPixels = frameTex.GetRawTextureData();

                    bool writeOk = true;
                    try
                    {
                        activeFfmpegProcess.StandardInput.BaseStream.Write(rawPixels, 0, rawPixels.Length);
                    }
                    catch (Exception ex)
                    {
                        lastExportStatus = "FFmpeg interrumpido: " + ex.Message;
                        writeOk = false;
                    }

                    if (!writeOk)
                    {
                        aborted = true;
                        break;
                    }

                    renderFrameIndex++;
                    batchCounter++;
                    if (batchCounter >= turboFramesPerTick)
                    {
                        batchCounter = 0;
                        yield return null;
                    }
                }
            }
            else
            {
                for (float t = startT; t <= endT + 0.0001f; t += step)
                {
                    if (cancelRenderRequested || Input.GetKeyDown(KeyCode.Escape) || Screen.width != capW || Screen.height != capH)
                    {
                        aborted = true;
                        break;
                    }

                    playbackTime = Mathf.Min(t, endT);
                    UpdateGhostAtTime(playbackTime, simStep: step);
                    if (trajectoryLine != null) UpdateTrajectoryLine();
                    ApplyActiveCamera(step);

                    yield return new WaitForEndOfFrame();

                    frameTex.ReadPixels(new Rect(0, 0, capW, capH), 0, 0);
                    byte[] rawPixels = frameTex.GetRawTextureData();

                    bool writeOk = true;
                    try
                    {
                        activeFfmpegProcess.StandardInput.BaseStream.Write(rawPixels, 0, rawPixels.Length);
                    }
                    catch (Exception ex)
                    {
                        lastExportStatus = "FFmpeg interrumpido: " + ex.Message;
                        writeOk = false;
                    }

                    if (!writeOk)
                    {
                        aborted = true;
                        break;
                    }

                    renderFrameIndex++;
                }
            }

            Destroy(frameTex);
            if (offscreenRT != null)
            {
                offscreenRT.Release();
                Destroy(offscreenRT);
            }

            try
            {
                activeFfmpegProcess.StandardInput.Flush();
                activeFfmpegProcess.StandardInput.Close();
            }
            catch { }

            float waitStart = Time.realtimeSinceStartup;
            while (activeFfmpegProcess != null && !activeFfmpegProcess.HasExited && Time.realtimeSinceStartup - waitStart < 15f)
            {
                yield return null;
            }

            int exitCode = -1;
            try
            {
                if (activeFfmpegProcess != null && activeFfmpegProcess.HasExited)
                    exitCode = activeFfmpegProcess.ExitCode;
            }
            catch { }

            ForceCloseFFmpeg();
            isRenderingVideo = false;
            cancelRenderRequested = false;

            float elapsedSec = Time.realtimeSinceStartup - renderStartRealTime;

            if (exitCode == 0 && File.Exists(mp4Path))
            {
                lastExportStatus = aborted
                    ? $"MP4 parcial ({renderFrameIndex} frames): {mp4FileName}"
                    : $"MP4 listo en {elapsedSec:F1}s ({capW}x{capH} @ {exportFps}fps): {mp4FileName}";
            }
            else if (string.IsNullOrEmpty(lastExportStatus))
            {
                lastExportStatus = $"Error creando MP4 ({lastFfmpegErr})";
            }

            ScreenMessages.PostScreenMessage($"KSP Replay: {lastExportStatus}", 4.5f, ScreenMessageStyle.UPPER_CENTER);
        }

        private IEnumerator RenderPNGSequenceCoroutine(string name)
        {
            if (snapshots.Count < 2) yield break;

            string safeName = SanitizeFileName(name);
            string dir = Path.Combine(KSPReplayShared.ExportsFolder, safeName + "_PNG_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(dir);

            isPlaying = false;
            isRenderingVideo = true;
            cancelRenderRequested = false;
            renderModeLabel = "PNG";
            EnsureGhostExists();
            if (exportUseDirector && keyframes.Count > 0) SetCameraMode(ReplayCamMode.Director);

            float startT = trimIn;
            float endT = Mathf.Max(trimIn + 0.05f, trimOut);
            float step = 1f / Mathf.Max(1, exportFps);
            renderTotalFrames = Mathf.Max(1, Mathf.CeilToInt((endT - startT) / step));
            renderFrameIndex = 0;

            int capW = Screen.width;
            int capH = Screen.height;
            Texture2D tex = new Texture2D(capW, capH, TextureFormat.RGB24, false);
            bool cancelled = false;

            for (float t = startT; t <= endT + 0.0001f; t += step)
            {
                if (cancelRenderRequested || Input.GetKeyDown(KeyCode.Escape) || Screen.width != capW || Screen.height != capH)
                {
                    cancelled = true;
                    break;
                }

                playbackTime = Mathf.Min(t, endT);
                UpdateGhostAtTime(playbackTime, simStep: step);
                if (trajectoryLine != null) UpdateTrajectoryLine();
                ApplyActiveCamera(step);

                yield return new WaitForEndOfFrame();

                tex.ReadPixels(new Rect(0, 0, capW, capH), 0, 0);
                byte[] pngBytes = ImageConversion.EncodeToPNG(tex);
                File.WriteAllBytes(Path.Combine(dir, $"frame_{renderFrameIndex:D5}.png"), pngBytes);
                renderFrameIndex++;
            }

            Destroy(tex);
            isRenderingVideo = false;
            cancelRenderRequested = false;
            lastExportStatus = cancelled
                ? $"PNG cancelado ({renderFrameIndex} fotos)"
                : $"Secuencia PNG lista ({renderFrameIndex} fotos a {exportFps} FPS)";

            ScreenMessages.PostScreenMessage($"KSP Replay: {lastExportStatus}", 4f, ScreenMessageStyle.UPPER_CENTER);
        }

        private void AddOrUpdateKeyframe(int replaceIndex = -1)
        {
            CameraKeyframe kf = CaptureCurrentCameraAsKeyframe();
            if (replaceIndex >= 0 && replaceIndex < keyframes.Count)
            {
                kf.time = keyframes[replaceIndex].time;
                kf.smoothTransition = keyframes[replaceIndex].smoothTransition;
                keyframes[replaceIndex] = kf;
            }
            else
            {
                keyframes.Add(kf);
                keyframes.Sort((a, b) => a.time.CompareTo(b.time));
            }
        }

        private CameraKeyframe CaptureCurrentCameraAsKeyframe()
        {
            ReplayCamMode modeToSave = (cameraMode == ReplayCamMode.Director || cameraMode == ReplayCamMode.Player)
                ? ReplayCamMode.Free
                : cameraMode;

            CameraKeyframe kf = new CameraKeyframe
            {
                time = playbackTime,
                camMode = modeToSave,
                fov = currentFov,
                smoothTransition = true,
                followYaw = followYaw,
                followPitch = followPitch,
                followDistance = followDistance,
                onboardPreset = onboardPreset
            };

            CelestialBody b = GetReferenceBody();
            kf.bodyName = b != null ? b.name : "Kerbin";

            if (modeToSave == ReplayCamMode.Free && freeCamBody != null)
            {
                kf.bodyName = freeCamBody.name;
                kf.lat = freeCamLat;
                kf.lon = freeCamLon;
                kf.alt = freeCamAlt;
                kf.localRot = freeCamLocalRot;
            }
            else if (modeToSave == ReplayCamMode.FlyBy && flyByBody != null)
            {
                kf.bodyName = flyByBody.name;
                kf.lat = flyByLat;
                kf.lon = flyByLon;
                kf.alt = flyByAlt;
                if (FlightCamera.fetch != null)
                    kf.localRot = Quaternion.Inverse(flyByBody.transform.rotation) * FlightCamera.fetch.transform.rotation;
            }
            else if (FlightCamera.fetch != null && b != null)
            {
                Vector3 p = FlightCamera.fetch.transform.position;
                Vector3d wp = new Vector3d(p.x, p.y, p.z);
                kf.lat = b.GetLatitude(wp);
                kf.lon = NormalizeLon(b.GetLongitude(wp));
                kf.alt = b.GetAltitude(wp);
                kf.localRot = Quaternion.Inverse(b.transform.rotation) * FlightCamera.fetch.transform.rotation;
            }

            return kf;
        }

        public void OnGUI()
        {
            bool drawHudNow = showOnboardHUD && cameraMode == ReplayCamMode.Onboard && currentDisplaySnap != null
                && (!isRenderingVideo || exportIncludeOnboardHUD);

            if (drawHudNow) DrawOnboardCockpitHUD();

            if (isRenderingVideo)
            {
                if (exportTurboBackground || !exportHideModUI)
                {
                    GUI.skin = HighLogic.Skin;
                    float pct = renderTotalFrames > 0 ? (float)renderFrameIndex / renderTotalFrames * 100f : 0f;
                    Rect progRect = new Rect(Screen.width * 0.5f - 190f, 30f, 380f, 75f);
                    GUI.Box(progRect, $"Exportando {renderModeLabel}: {renderFrameIndex} / {renderTotalFrames} ({pct:F0}%)");
                    if (GUI.Button(new Rect(progRect.x + 125f, progRect.y + 38f, 130f, 26f), "Cancelar (ESC)"))
                    {
                        cancelRenderRequested = true;
                    }
                }
                return;
            }

            if (cinemaHideUI) return;

            GUI.skin = HighLogic.Skin;
            if (showStudioWindow)
                studioRect = GUILayout.Window(STUDIO_WIN_ID, studioRect, DrawStudioWindow, "KSP Replay Studio v0.6");

            if (showLibraryWindow)
                libraryRect = GUILayout.Window(LIBRARY_WIN_ID, libraryRect, DrawLibraryWindow, "Mis Replays — Galería (Alt+R)");
        }

        private void DrawOnboardCockpitHUD()
        {
            if (hudStyle == null)
            {
                hudStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
                hudStyle.normal.textColor = new Color(0.55f, 1.0f, 0.72f, 0.95f);
                hudBoxStyle = new GUIStyle(GUI.skin.box);
            }

            float w = 360f;
            float h = 88f;
            Rect boxRect = new Rect((Screen.width - w) * 0.5f, Screen.height - h - 24f, w, h);
            GUI.Box(boxRect, "", hudBoxStyle);

            GUILayout.BeginArea(new Rect(boxRect.x + 12, boxRect.y + 8, w - 24, h - 16));
            GUILayout.Label($"[CAM // ONBOARD: {onboardPreset.ToString().ToUpper()}]   TC {playbackTime:00.00}s", hudStyle);
            GUILayout.Label($"ALT: {currentDisplaySnap.alt:F0} m    VEL: {currentDisplaySnap.speed:F1} m/s    GAS: {currentDisplaySnap.throttle * 100f:F0}%", hudStyle);
            GUILayout.Label($"HDG: {onboardHeadingDeg:000}°   PITCH: {onboardPitchDeg:+0.0;-0.0;0.0}°   ROLL: {onboardRollDeg:+0.0;-0.0;0.0}°", hudStyle);
            GUILayout.EndArea();
        }

        private void DrawLibraryWindow(int id)
        {
            GUILayout.BeginVertical();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Replays guardados: <b>{savedSummaries.Count}</b>");
            if (GUILayout.Button("Actualizar", GUILayout.Width(85))) RefreshLibrary();
            if (GUILayout.Button("Carpeta", GUILayout.Width(75))) KSPReplayShared.OpenFolderInExplorer(KSPReplayShared.ReplaysFolder);
            if (GUILayout.Button("X", GUILayout.Width(28))) showLibraryWindow = false;
            GUILayout.EndHorizontal();

            GUILayout.Space(6);

            libraryScroll = GUILayout.BeginScrollView(libraryScroll, GUILayout.Height(335));
            if (savedSummaries.Count == 0)
            {
                GUILayout.Label("<i>No tienes replays guardados aún.\nPulsa el botón rojo REC para grabar un vuelo y guárdalo en Exportar MP4.</i>");
            }
            else
            {
                for (int i = 0; i < savedSummaries.Count; i++)
                {
                    ReplaySummary s = savedSummaries[i];
                    GUILayout.BeginVertical(GUI.skin.box);

                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"<b>{s.fileName}</b>  <color=#88ddff>({s.vesselName})</color>");
                    GUILayout.Label($"<color=#aaaaaa>{s.savedDate}</color>", GUILayout.Width(135));
                    GUILayout.EndHorizontal();

                    GUILayout.Label($"{s.bodyName}  |  Duración: {s.durationText}  |  Alt máx: {s.maxAltText}  |  Cámaras: {s.keyframeCount}");

                    if (renameTarget == s.fileName)
                    {
                        GUILayout.BeginHorizontal();
                        renameNewText = GUILayout.TextField(renameNewText);
                        if (GUILayout.Button("OK", GUILayout.Width(40)))
                        {
                            string oldPath = Path.Combine(KSPReplayShared.ReplaysFolder, s.fileName + ".kspr");
                            string cleanNew = SanitizeFileName(renameNewText);
                            string newPath = Path.Combine(KSPReplayShared.ReplaysFolder, cleanNew + ".kspr");
                            if (File.Exists(oldPath) && !File.Exists(newPath)) File.Move(oldPath, newPath);
                            renameTarget = "";
                            RefreshLibrary();
                            break;
                        }
                        if (GUILayout.Button("Cancelar", GUILayout.Width(70))) renameTarget = "";
                        GUILayout.EndHorizontal();
                    }
                    else
                    {
                        GUILayout.BeginHorizontal();
                        if (GUILayout.Button("▶ Ver ahora"))
                            LoadReplayProject(s.fileName, autoPlay: true);
                        if (GUILayout.Button("Editar"))
                        {
                            LoadReplayProject(s.fileName, autoPlay: false);
                            showStudioWindow = true;
                            selectedTab = 1;
                        }
                        if (GUILayout.Button("Renombrar", GUILayout.Width(80)))
                        {
                            renameTarget = s.fileName;
                            renameNewText = s.fileName;
                        }
                        if (GUILayout.Button("Borrar", GUILayout.Width(55)))
                        {
                            string p = Path.Combine(KSPReplayShared.ReplaysFolder, s.fileName + ".kspr");
                            if (File.Exists(p)) File.Delete(p);
                            RefreshLibrary();
                            break;
                        }
                        GUILayout.EndHorizontal();
                    }

                    GUILayout.EndVertical();
                }
            }
            GUILayout.EndScrollView();

            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0, 0, 10000, 25));
        }

        private void DrawStudioWindow(int id)
        {
            GUILayout.BeginVertical();

            string statusText = isRecording ? "<color=#ff4444>● GRABANDO...</color>"
                              : isPlaying ? "<color=#44ff88>▶ REPRODUCIENDO</color>"
                              : "<color=#cccccc>■ LISTO</color>";

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Estado: {statusText}  ({snapshots.Count} pts / {recordElapsedTime:F1}s)");
            if (GUILayout.Button("Mis Replays", GUILayout.Width(90)))
            {
                RefreshLibrary();
                showLibraryWindow = !showLibraryWindow;
            }
            if (GUILayout.Button("Cine (Alt+H)", GUILayout.Width(90)))
            {
                cinemaHideUI = true;
                ScreenMessages.PostScreenMessage("Modo Cine activado. Pulsa Alt+H para volver.", 2.5f, ScreenMessageStyle.UPPER_CENTER);
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (!isRecording)
            {
                if (GUILayout.Button("● Grabar Nuevo Vuelo"))
                {
                    SetCameraMode(ReplayCamMode.Player);
                    isPlaying = false;
                    DestroyGhostAndLine();
                    snapshots.Clear();
                    keyframes.Clear();
                    recordedMaxAlt = 0;
                    recordElapsedTime = 0f;
                    sampleTimer = 0f;
                    playbackTime = 0f;
                    trimIn = 0f;
                    trimOut = 0f;
                    hasFlyByAnchor = false;
                    hasFreeCamInit = false;

                    if (FlightGlobals.ActiveVessel != null)
                        CaptureLiveVesselBlueprint(FlightGlobals.ActiveVessel);

                    isRecording = true;
                    ScreenMessages.PostScreenMessage($"KSP Replay: Grabando '{recordedVesselName}'...", 2.5f, ScreenMessageStyle.UPPER_CENTER);
                }
            }
            else
            {
                if (GUILayout.Button("■ Detener Grabación"))
                {
                    isRecording = false;
                    trimIn = 0f;
                    trimOut = recordElapsedTime;
                    playbackTime = 0f;
                    EnsureGhostExists();
                    if (snapshots.Count >= 2) UpdateGhostAtTime(0f);
                    ScreenMessages.PostScreenMessage($"KSP Replay: Grabado ({recordElapsedTime:F1}s)", 2.5f, ScreenMessageStyle.UPPER_CENTER);
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4);

            bool hasReplay = !isRecording && snapshots.Count >= 2;
            GUI.enabled = hasReplay;

            float maxTime = hasReplay ? snapshots[snapshots.Count - 1].time : 1f;
            GUILayout.Label($"Timeline: {playbackTime:F2}s / {maxTime:F2}s   (Clip: {trimIn:F1}s - {trimOut:F1}s)");
            float newTime = GUILayout.HorizontalSlider(playbackTime, 0f, maxTime);
            if (Mathf.Abs(newTime - playbackTime) > 0.001f)
            {
                playbackTime = newTime;
                EnsureGhostExists();
                UpdateGhostAtTime(playbackTime);
            }

            GUILayout.BeginHorizontal();
            if (!isPlaying)
            {
                if (GUILayout.Button("▶ Play"))
                {
                    if (playbackTime >= trimOut - 0.05f || playbackTime < trimIn) playbackTime = trimIn;
                    EnsureGhostExists();
                    isPlaying = true;
                }
            }
            else
            {
                if (GUILayout.Button("❚❚ Pausa")) isPlaying = false;
            }

            if (GUILayout.Button("Inicio"))
            {
                playbackTime = trimIn;
                EnsureGhostExists();
                UpdateGhostAtTime(playbackTime);
            }

            if (GUILayout.Button("Limpiar"))
            {
                isPlaying = false;
                SetCameraMode(ReplayCamMode.Player);
                DestroyGhostAndLine();
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Vel {playbackSpeed:0.##}x:", GUILayout.Width(65));
            if (GUILayout.Button("0.1x")) playbackSpeed = 0.1f;
            if (GUILayout.Button("0.25x")) playbackSpeed = 0.25f;
            if (GUILayout.Button("0.5x")) playbackSpeed = 0.5f;
            if (GUILayout.Button("1x")) playbackSpeed = 1f;
            if (GUILayout.Button("2x")) playbackSpeed = 2f;
            if (GUILayout.Button("5x")) playbackSpeed = 5f;
            GUILayout.EndHorizontal();

            GUI.enabled = true;
            GUILayout.Space(6);

            selectedTab = GUILayout.Toolbar(selectedTab, tabNames);
            GUILayout.Space(6);

            if (selectedTab == 0) DrawCamerasTab(hasReplay);
            else if (selectedTab == 1) DrawEditorTab(hasReplay, maxTime);
            else DrawExportTab(hasReplay);

            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0, 0, 10000, 25));
        }

        private void DrawCamerasTab(bool hasReplay)
        {
            GUILayout.Label("Modo de Cámara:");

            GUILayout.BeginHorizontal();
            if (DrawModeButton("Jugador", ReplayCamMode.Player)) SetCameraMode(ReplayCamMode.Player);
            if (DrawModeButton("Seguimiento", ReplayCamMode.Follow)) SetCameraMode(ReplayCamMode.Follow);
            if (DrawModeButton("Fly-By", ReplayCamMode.FlyBy)) SetCameraMode(ReplayCamMode.FlyBy);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (DrawModeButton("Libre (Dron)", ReplayCamMode.Free)) SetCameraMode(ReplayCamMode.Free);
            if (DrawModeButton("Cabina / POV", ReplayCamMode.Onboard)) SetCameraMode(ReplayCamMode.Onboard);
            if (DrawModeButton($"Director ({keyframes.Count})", ReplayCamMode.Director)) SetCameraMode(ReplayCamMode.Director);
            GUILayout.EndHorizontal();

            GUILayout.Space(4);

            if (cameraMode == ReplayCamMode.Player)
            {
                GUILayout.Label("Usando la cámara normal de KSP.");
                if (GUILayout.Button("Alternar IVA Real de tu nave (Tecla C)"))
                {
                    if (CameraManager.Instance != null) CameraManager.Instance.SetCameraIVA();
                }
            }
            else if (cameraMode == ReplayCamMode.Follow)
            {
                GUILayout.Label("Arrastra con Clic Derecho para orbitar. Rueda = Distancia.");
                GUILayout.Label($"Distancia: {followDistance:F1} m");
                followDistance = GUILayout.HorizontalSlider(followDistance, 3f, 350f);
                GUILayout.Label($"Suavizado cinematográfico: {followSmoothing:F1}");
                followSmoothing = GUILayout.HorizontalSlider(followSmoothing, 0f, 15f);
                followAligned = GUILayout.Toggle(followAligned, " Alinear cámara con rotación de la nave");
            }
            else if (cameraMode == ReplayCamMode.FlyBy)
            {
                GUILayout.Label($"Adelanto: {flyByAheadDist:F0} m | Desvío lateral: {flyBySideDist:F0} m");
                flyByAheadDist = GUILayout.HorizontalSlider(flyByAheadDist, 50f, 600f);
                flyBySideDist = GUILayout.HorizontalSlider(flyBySideDist, -150f, 150f);
                GUILayout.Label($"Altura relativa: {flyByHeightDist:F0} m");
                flyByHeightDist = GUILayout.HorizontalSlider(flyByHeightDist, -50f, 150f);
                autoRelocateFlyBy = GUILayout.Toggle(autoRelocateFlyBy, $" Auto-reubicar al alejarse > {flyByMaxRange:F0} m");
                if (GUILayout.Button("Reubicar Fly-By delante ahora")) RelocateFlyByCamera();
            }
            else if (cameraMode == ReplayCamMode.Free)
            {
                GUILayout.Label("Dron: WASD mover | Q/E subir/bajar | Shift rápido | Clic Der mirar");
                GUILayout.Label($"Velocidad del dron: {freeCamSpeed:F0} m/s");
                freeCamSpeed = GUILayout.HorizontalSlider(freeCamSpeed, 2f, 250f);
                if (GUILayout.Button("Teletransportar Dron junto a la nave")) SnapFreeCamToGhost();
            }
            else if (cameraMode == ReplayCamMode.Onboard)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Frontal")) onboardPreset = OnboardPreset.Front;
                if (GUILayout.Button("Booster (Atrás)")) onboardPreset = OnboardPreset.Booster;
                if (GUILayout.Button("Lateral")) onboardPreset = OnboardPreset.Side;
                if (GUILayout.Button("Ventral")) onboardPreset = OnboardPreset.Belly;
                GUILayout.EndHorizontal();

                showOnboardHUD = GUILayout.Toggle(showOnboardHUD, " Mostrar HUD de Telemetría en Cabina");
            }
            else if (cameraMode == ReplayCamMode.Director)
            {
                if (keyframes.Count == 0)
                    GUILayout.Label("<color=#ffaa44>Añade keyframes en la pestaña Editor primero.</color>");
                else
                    GUILayout.Label($"Ejecutando guion automático con {keyframes.Count} keyframes.");
            }

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Zoom / FOV: {currentFov:F0}°", GUILayout.Width(110));
            currentFov = GUILayout.HorizontalSlider(currentFov, 12f, 105f);
            if (GUILayout.Button("60°", GUILayout.Width(42))) currentFov = 60f;
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            showGhostModel = GUILayout.Toggle(showGhostModel, " Mostrar Nave", GUILayout.Width(185));
            showTrajectoryLine = GUILayout.Toggle(showTrajectoryLine, " Línea Trayectoria 3D", GUILayout.Width(210));
            GUILayout.EndHorizontal();

            if (hasReplay && FlightGlobals.ActiveVessel != null)
            {
                if (GUILayout.Button("Usar mi nave actual como modelo visual del replay"))
                {
                    DestroyGhostAndLine();
                    CaptureLiveVesselBlueprint(FlightGlobals.ActiveVessel);
                    EnsureGhostExists();
                    UpdateGhostAtTime(playbackTime);
                }
            }
        }

        private bool DrawModeButton(string label, ReplayCamMode mode)
        {
            string txt = cameraMode == mode ? $"<b>▶ {label}</b>" : label;
            return GUILayout.Button(txt);
        }

        private void DrawEditorTab(bool hasReplay, float maxTime)
        {
            GUI.enabled = hasReplay;

            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"Marcar Inicio [In: {trimIn:F1}s]"))
                trimIn = Mathf.Min(playbackTime, trimOut - 0.1f);
            if (GUILayout.Button($"Marcar Fin [Out: {trimOut:F1}s]"))
                trimOut = Mathf.Max(playbackTime, trimIn + 0.1f);
            if (GUILayout.Button("Reset", GUILayout.Width(55)))
            {
                trimIn = 0f;
                trimOut = maxTime;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"+ Añadir Keyframe aquí ({playbackTime:F1}s)"))
                AddOrUpdateKeyframe(-1);
            if (GUILayout.Button("▶ Probar Director", GUILayout.Width(125)))
            {
                SetCameraMode(ReplayCamMode.Director);
                playbackTime = trimIn;
                isPlaying = true;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.Label($"Keyframes en línea de tiempo ({keyframes.Count}):");

            keyframesScroll = GUILayout.BeginScrollView(keyframesScroll, GUILayout.Height(195));
            for (int i = 0; i < keyframes.Count; i++)
            {
                CameraKeyframe k = keyframes[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{k.time:F1}s | {k.camMode} | {k.fov:F0}°", GUILayout.Width(170));
                if (GUILayout.Button("Ir", GUILayout.Width(32)))
                {
                    playbackTime = k.time;
                    EnsureGhostExists();
                    UpdateGhostAtTime(playbackTime);
                }
                if (GUILayout.Button(k.smoothTransition ? "Suave" : "Corte", GUILayout.Width(55)))
                    k.smoothTransition = !k.smoothTransition;
                if (GUILayout.Button("Act.", GUILayout.Width(42)))
                    AddOrUpdateKeyframe(i);
                if (GUILayout.Button("X", GUILayout.Width(26)))
                {
                    keyframes.RemoveAt(i);
                    break;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();

            GUI.enabled = true;
        }

        private void DrawExportTab(bool hasReplay)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Nombre:", GUILayout.Width(60));
            projectName = GUILayout.TextField(projectName);
            GUILayout.EndHorizontal();

            GUILayout.Space(4);

            GUI.enabled = hasReplay;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Guardar en Mis Replays")) SaveReplayProject(projectName);
            if (GUILayout.Button("Exportar CSV")) ExportTelemetryCSV(projectName);
            GUILayout.EndHorizontal();
            GUI.enabled = true;

            GUILayout.Space(6);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"FPS ({exportFps}):", GUILayout.Width(60));
            if (GUILayout.Button("24")) exportFps = 24;
            if (GUILayout.Button("30")) exportFps = 30;
            if (GUILayout.Button("60")) exportFps = 60;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            string resTxt = exportResolutionMode == 0 ? "720p" : exportResolutionMode == 1 ? "1080p" : "Pantalla";
            GUILayout.Label($"Res ({resTxt}):", GUILayout.Width(95));
            if (GUILayout.Button("720p Rápido")) exportResolutionMode = 0;
            if (GUILayout.Button("1080p")) exportResolutionMode = 1;
            if (GUILayout.Button("Pantalla")) exportResolutionMode = 2;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            string qTxt = mp4Crf == 14 ? "Máxima" : mp4Crf == 18 ? "Alta" : "Ligera";
            GUILayout.Label($"Calidad ({qTxt}):", GUILayout.Width(105));
            if (GUILayout.Button("Máxima")) mp4Crf = 14;
            if (GUILayout.Button("Alta")) mp4Crf = 18;
            if (GUILayout.Button("Ligera")) mp4Crf = 23;
            GUILayout.EndHorizontal();

            exportTurboBackground = GUILayout.Toggle(exportTurboBackground, $" Render Turbo en segundo plano ({turboFramesPerTick}x más rápido)");
            exportUseDirector = GUILayout.Toggle(exportUseDirector, " Usar Keyframes (Modo Director) al exportar");
            exportHideModUI = GUILayout.Toggle(exportHideModUI, " Ocultar ventanas del mod al exportar");

            GUILayout.Space(6);

            if (string.IsNullOrEmpty(detectedFfmpegPath))
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label("<color=#ffcc44>Para crear .MP4 falta ffmpeg.exe en GameData\\KSPReplay\\Tools\\</color>");

                GUI.enabled = !isInstallingFfmpeg;
                if (GUILayout.Button(isInstallingFfmpeg ? "Instalando FFmpeg..." : "Instalar FFmpeg automatico (1 clic)", GUILayout.Height(30)))
                {
                    StartCoroutine(InstallFFmpegCoroutine());
                }
                GUI.enabled = true;

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Abrir carpeta Tools")) KSPReplayShared.OpenFolderInExplorer(KSPReplayShared.ToolsFolder);
                if (GUILayout.Button("Rebuscar FFmpeg")) DetectFFmpeg();
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
            else
            {
                GUILayout.Label("<color=#66ff88>Motor MP4 (FFmpeg) listo</color>");
                GUI.enabled = hasReplay;
                if (GUILayout.Button("▶ EXPORTAR VIDEO .MP4 EN SEGUNDO PLANO", GUILayout.Height(34)))
                {
                    StartCoroutine(RenderMP4Coroutine(projectName));
                }
                GUI.enabled = true;
            }

            GUILayout.Space(4);

            GUI.enabled = hasReplay;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Exportar Secuencia PNG"))
            {
                StartCoroutine(RenderPNGSequenceCoroutine(projectName));
            }
            GUI.enabled = true;
            if (GUILayout.Button("Carpeta Exports", GUILayout.Width(135)))
            {
                KSPReplayShared.OpenFolderInExplorer(KSPReplayShared.ExportsFolder);
            }
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(lastExportStatus))
            {
                GUILayout.Space(4);
                GUILayout.Label($"<color=#88ffaa>{lastExportStatus}</color>");
            }
        }

        private CelestialBody GetReferenceBody()
        {
            if (currentDisplaySnap != null && currentDisplaySnap.body != null) return currentDisplaySnap.body;
            if (snapshots.Count > 0 && snapshots[0].body != null) return snapshots[0].body;
            if (FlightGlobals.ActiveVessel != null && FlightGlobals.ActiveVessel.mainBody != null) return FlightGlobals.ActiveVessel.mainBody;
            return FlightGlobals.currentMainBody;
        }

        private static Vector3 ToV3(Vector3d v)
        {
            return new Vector3((float)v.x, (float)v.y, (float)v.z);
        }

        private static Vector3 GetPlanetUp(CelestialBody body, Vector3 worldPos)
        {
            if (body == null) return Vector3.up;
            Vector3 dir = worldPos - body.transform.position;
            return dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.up;
        }

        private static double NormalizeLon(double lon)
        {
            lon %= 360.0;
            if (lon > 180.0) lon -= 360.0;
            if (lon < -180.0) lon += 360.0;
            return lon;
        }
    }
}
