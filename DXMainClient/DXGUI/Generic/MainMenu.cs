using ClientCore;
using ClientCore.I18N;
using ClientGUI;
using DTAClient.Domain;
using DTAClient.Domain.Multiplayer.CnCNet;
using DTAClient.DXGUI.Multiplayer;
using DTAClient.DXGUI.Multiplayer.CnCNet;
using DTAClient.DXGUI.Multiplayer.GameLobby;
using DTAClient.Online;
using ClientCore.Extensions;
using ClientCore.Launch;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Media;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.Input;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using ClientUpdater;
using DTAClient.Domain.Multiplayer;
using DTAClient.DXGUI.Campaign;

namespace DTAClient.DXGUI.Generic
{
    /// <summary>
    /// The main menu of the client.
    /// </summary>
    class MainMenu : XNAWindow, ISwitchable
    {
        private const float MEDIA_PLAYER_VOLUME_FADE_STEP = 0.01f;
        private const float MEDIA_PLAYER_VOLUME_EXIT_FADE_STEP = 0.025f;
        private const double UPDATE_RE_CHECK_THRESHOLD = 30.0;

        /// <summary>
        /// Creates a new instance of the main menu.
        /// </summary>
        public MainMenu(
            WindowManager windowManager,
            SkirmishLobby skirmishLobby,
            LANLobby lanLobby,
            TopBar topBar,
            OptionsWindow optionsWindow,
            CnCNetLobby cncnetLobby,
            CnCNetManager connectionManager,
            DiscordHandler discordHandler,
            CnCNetGameLoadingLobby cnCNetGameLoadingLobby,
            CnCNetGameLobby cnCNetGameLobby,
            PrivateMessagingPanel privateMessagingPanel,
            PrivateMessagingWindow privateMessagingWindow,
            GameInProgressWindow gameInProgressWindow,
            MapLoader mapLoader,
            CampaignTagSelector campaignTagSelector,
            GameLoadingWindow gameLoadingWindow,
            StatisticsWindow statisticsWindow,
            UpdateQueryWindow updateQueryWindow,
            ManualUpdateQueryWindow manualUpdateQueryWindow,
            UpdateWindow updateWindow,
            ExtrasWindow extrasWindow,
            DirectDrawWrapperManager directDrawWrapperManager
        ) : base(windowManager)
        {
            this.lanLobby = lanLobby;
            this.topBar = topBar;
            this.connectionManager = connectionManager;
            this.optionsWindow = optionsWindow;
            this.cncnetLobby = cncnetLobby;
            this.discordHandler = discordHandler;
            this.skirmishLobby = skirmishLobby;
            this.cnCNetGameLoadingLobby = cnCNetGameLoadingLobby;
            this.cnCNetGameLobby = cnCNetGameLobby;
            this.privateMessagingPanel = privateMessagingPanel;
            this.privateMessagingWindow = privateMessagingWindow;
            this.gameInProgressWindow = gameInProgressWindow;
            this.mapLoader = mapLoader;
            this.campaignTagSelector = campaignTagSelector;
            this.gameLoadingWindow = gameLoadingWindow;
            this.statisticsWindow = statisticsWindow;
            this.updateQueryWindow = updateQueryWindow;
            this.manualUpdateQueryWindow = manualUpdateQueryWindow;
            this.updateWindow = updateWindow;
            this.extrasWindow = extrasWindow;
            this.directDrawWrapperManager = directDrawWrapperManager;

            this.cncnetLobby.UpdateCheck += CncnetLobby_UpdateCheck;
            isMediaPlayerAvailable = IsMediaPlayerAvailable();
        }

        private XNALabel lblCnCNetPlayerCount;
        private XNALinkLabel lblUpdateStatus;
        private XNALinkLabel lblVersion;

        private CnCNetLobby cncnetLobby;

        private SkirmishLobby skirmishLobby;

        private LANLobby lanLobby;

        private CnCNetManager connectionManager;

        private OptionsWindow optionsWindow;

        private DiscordHandler discordHandler;

        private TopBar topBar;
        private readonly CnCNetGameLoadingLobby cnCNetGameLoadingLobby;
        private readonly CnCNetGameLobby cnCNetGameLobby;
        private readonly PrivateMessagingPanel privateMessagingPanel;
        private readonly PrivateMessagingWindow privateMessagingWindow;
        private readonly GameInProgressWindow gameInProgressWindow;
        private readonly MapLoader mapLoader;
        private readonly CampaignTagSelector campaignTagSelector;
        private readonly GameLoadingWindow gameLoadingWindow;
        private readonly StatisticsWindow statisticsWindow;
        private readonly UpdateQueryWindow updateQueryWindow;
        private readonly ManualUpdateQueryWindow manualUpdateQueryWindow;
        private readonly UpdateWindow updateWindow;
        private readonly ExtrasWindow extrasWindow;
        private readonly DirectDrawWrapperManager directDrawWrapperManager;

        private XNAMessageBox firstRunMessageBox;

        private bool _updateInProgress;
        private bool UpdateInProgress
        {
            get { return _updateInProgress; }
            set
            {
                _updateInProgress = value;
                topBar.SetSwitchButtonsClickable(!_updateInProgress);
                topBar.SetOptionsButtonClickable(!_updateInProgress);
                SetButtonHotkeys(!_updateInProgress);
            }
        }

        private bool customComponentDialogQueued = false;

        private DateTime lastUpdateCheckTime;

        private Song themeSong;

        private static readonly object locker = new object();

        private bool isMusicFading = false;
        private bool isExiting = false;

        /// <summary>
        /// True while the game process is being launched (between GameProcessStarting
        /// and GameProcessStarted). While it is set, the menu music must never be
        /// (re)started - RefreshSettings/SaveSettings triggered by the launch flow
        /// fires SettingsSaved, which must not resurrect the music during launch.
        /// </summary>
        private bool isGameProcessStarting = false;

        private readonly bool isMediaPlayerAvailable;

        private CancellationTokenSource cncnetPlayerCountCancellationSource;

        // Main Menu Buttons
        private XNAClientButton btnNewCampaign;
        private XNAClientButton btnLoadGame;
        private XNAClientButton btnSkirmish;
        private XNAClientButton btnCnCNet;
        private XNAClientButton btnLan;
        private XNAClientButton btnOptions;
        private XNAClientButton btnMapEditor;
        private XNAClientButton btnStatistics;
        private XNAClientButton btnCredits;
        private XNAClientButton btnExtras;

#if ISWINDOWS
        private VideoBackground? videoBackground;
        private float _lastVideoVolume = -1f;
        private bool isVideoFading = false;

        /// <summary>
        /// True while the user has paused the background video manually (via hotkey).
        /// Automatic pauses (lobby / game start) never set this, and automatic resumes
        /// skip a video that was paused manually - the user's intent is respected.
        /// </summary>
        private bool isVideoPausedByUser = false;

        private XNALabel? videoPausedLabel;

        /// <summary>
        /// Whether the background video hotkeys are enabled at all.
        /// INI: [MainMenu] BackgroundVideoHotkeys (default true).
        /// </summary>
        private bool backgroundVideoHotkeys = true;

        /// <summary>
        /// Hotkey that toggles the background video pause state.
        /// INI: [MainMenu] BackgroundVideoPauseHotkey (default P). Keys.None disables it.
        /// </summary>
        private Keys backgroundVideoPauseHotkey = Keys.P;

        /// <summary>
        /// Hotkey that toggles the background video audio mute state.
        /// INI: [MainMenu] BackgroundVideoMuteHotkey (default V). Keys.None disables it.
        /// </summary>
        private Keys backgroundVideoMuteHotkey = Keys.V;
#endif
        private float _lastMusicVolume = -1f;
        private string backgroundVideoFile = string.Empty;
        private bool backgroundVideoLooping = true;
        private bool backgroundVideoMuted = false;
        private float backgroundVideoVolume = 100f;
        private float backgroundVideoAlpha = 1.0f;
        private int backgroundVideoFrameInterval = 33;
        private bool backgroundVideoAutoPlay = true;
        private string backgroundMusicFile = string.Empty;

        /// <summary>
        /// Initializes the main menu's controls.
        /// </summary>
        public override void Initialize()
        {
            topBar.SetSecondarySwitch(cncnetLobby);
            GameSessionManager.GameExited += SharedUILogic_GameProcessExited;

            Name = nameof(MainMenu);
            BackgroundTexture = AssetLoader.LoadTexture("MainMenu/mainmenubg.png");
            ClientRectangle = new Rectangle(0, 0, BackgroundTexture.Width, BackgroundTexture.Height);

            WindowManager.CenterControlOnScreen(this);

            btnNewCampaign = new XNAClientButton(WindowManager);
            btnNewCampaign.Name = nameof(btnNewCampaign);
            btnNewCampaign.IdleTexture = AssetLoader.LoadTexture("MainMenu/campaign.png");
            btnNewCampaign.HoverTexture = AssetLoader.LoadTexture("MainMenu/campaign_c.png");
            btnNewCampaign.HoverSoundEffect = new EnhancedSoundEffect("MainMenu/button.wav");
            btnNewCampaign.LeftClick += BtnNewCampaign_LeftClick;

            btnLoadGame = new XNAClientButton(WindowManager);
            btnLoadGame.Name = nameof(btnLoadGame);
            btnLoadGame.IdleTexture = AssetLoader.LoadTexture("MainMenu/loadmission.png");
            btnLoadGame.HoverTexture = AssetLoader.LoadTexture("MainMenu/loadmission_c.png");
            btnLoadGame.HoverSoundEffect = new EnhancedSoundEffect("MainMenu/button.wav");
            btnLoadGame.LeftClick += BtnLoadGame_LeftClick;

            btnSkirmish = new XNAClientButton(WindowManager);
            btnSkirmish.Name = nameof(btnSkirmish);
            btnSkirmish.IdleTexture = AssetLoader.LoadTexture("MainMenu/skirmish.png");
            btnSkirmish.HoverTexture = AssetLoader.LoadTexture("MainMenu/skirmish_c.png");
            btnSkirmish.HoverSoundEffect = new EnhancedSoundEffect("MainMenu/button.wav");
            btnSkirmish.LeftClick += BtnSkirmish_LeftClick;

            btnCnCNet = new XNAClientButton(WindowManager);
            btnCnCNet.Name = nameof(btnCnCNet);
            btnCnCNet.IdleTexture = AssetLoader.LoadTexture("MainMenu/cncnet.png");
            btnCnCNet.HoverTexture = AssetLoader.LoadTexture("MainMenu/cncnet_c.png");
            btnCnCNet.HoverSoundEffect = new EnhancedSoundEffect("MainMenu/button.wav");
            btnCnCNet.LeftClick += BtnCnCNet_LeftClick;

            btnLan = new XNAClientButton(WindowManager);
            btnLan.Name = nameof(btnLan);
            btnLan.IdleTexture = AssetLoader.LoadTexture("MainMenu/lan.png");
            btnLan.HoverTexture = AssetLoader.LoadTexture("MainMenu/lan_c.png");
            btnLan.HoverSoundEffect = new EnhancedSoundEffect("MainMenu/button.wav");
            btnLan.LeftClick += BtnLan_LeftClick;

            btnOptions = new XNAClientButton(WindowManager);
            btnOptions.Name = nameof(btnOptions);
            btnOptions.IdleTexture = AssetLoader.LoadTexture("MainMenu/options.png");
            btnOptions.HoverTexture = AssetLoader.LoadTexture("MainMenu/options_c.png");
            btnOptions.HoverSoundEffect = new EnhancedSoundEffect("MainMenu/button.wav");
            btnOptions.LeftClick += BtnOptions_LeftClick;

            btnMapEditor = new XNAClientButton(WindowManager);
            btnMapEditor.Name = nameof(btnMapEditor);
            btnMapEditor.IdleTexture = AssetLoader.LoadTexture("MainMenu/mapeditor.png");
            btnMapEditor.HoverTexture = AssetLoader.LoadTexture("MainMenu/mapeditor_c.png");
            btnMapEditor.HoverSoundEffect = new EnhancedSoundEffect("MainMenu/button.wav");
            btnMapEditor.LeftClick += BtnMapEditor_LeftClick;

            btnStatistics = new XNAClientButton(WindowManager);
            btnStatistics.Name = nameof(btnStatistics);
            btnStatistics.IdleTexture = AssetLoader.LoadTexture("MainMenu/statistics.png");
            btnStatistics.HoverTexture = AssetLoader.LoadTexture("MainMenu/statistics_c.png");
            btnStatistics.HoverSoundEffect = new EnhancedSoundEffect("MainMenu/button.wav");
            btnStatistics.LeftClick += BtnStatistics_LeftClick;

            btnCredits = new XNAClientButton(WindowManager);
            btnCredits.Name = nameof(btnCredits);
            btnCredits.IdleTexture = AssetLoader.LoadTexture("MainMenu/credits.png");
            btnCredits.HoverTexture = AssetLoader.LoadTexture("MainMenu/credits_c.png");
            btnCredits.HoverSoundEffect = new EnhancedSoundEffect("MainMenu/button.wav");
            btnCredits.LeftClick += BtnCredits_LeftClick;

            btnExtras = new XNAClientButton(WindowManager);
            btnExtras.Name = nameof(btnExtras);
            btnExtras.IdleTexture = AssetLoader.LoadTexture("MainMenu/extras.png");
            btnExtras.HoverTexture = AssetLoader.LoadTexture("MainMenu/extras_c.png");
            btnExtras.HoverSoundEffect = new EnhancedSoundEffect("MainMenu/button.wav");
            btnExtras.LeftClick += BtnExtras_LeftClick;

            var btnExit = new XNAClientButton(WindowManager);
            btnExit.Name = nameof(btnExit);
            btnExit.IdleTexture = AssetLoader.LoadTexture("MainMenu/exitgame.png");
            btnExit.HoverTexture = AssetLoader.LoadTexture("MainMenu/exitgame_c.png");
            btnExit.HoverSoundEffect = new EnhancedSoundEffect("MainMenu/button.wav");
            btnExit.LeftClick += BtnExit_LeftClick;

            XNALabel lblCnCNetStatus = new XNALabel(WindowManager);
            lblCnCNetStatus.Name = nameof(lblCnCNetStatus);
            lblCnCNetStatus.Text = "DTA players on CnCNet:".L10N("Client:Main:CnCNetOnlinePlayersCountText");
            lblCnCNetStatus.ClientRectangle = new Rectangle(12, 9, 0, 0);

            lblCnCNetPlayerCount = new XNALabel(WindowManager);
            lblCnCNetPlayerCount.Name = nameof(lblCnCNetPlayerCount);
            lblCnCNetPlayerCount.Text = "-";

            lblVersion = new XNALinkLabel(WindowManager);
            lblVersion.Name = nameof(lblVersion);
            lblVersion.LeftClick += LblVersion_LeftClick;

            lblUpdateStatus = new XNALinkLabel(WindowManager);
            lblUpdateStatus.Name = nameof(lblUpdateStatus);
            lblUpdateStatus.LeftClick += LblUpdateStatus_LeftClick;
            lblUpdateStatus.ClientRectangle = new Rectangle(0, 0, UIDesignConstants.BUTTON_WIDTH_160, 20);

            AddChild(btnNewCampaign);
            AddChild(btnLoadGame);
            AddChild(btnSkirmish);
            AddChild(btnCnCNet);
            AddChild(btnLan);
            AddChild(btnOptions);
            AddChild(btnMapEditor);
            AddChild(btnStatistics);
            AddChild(btnCredits);
            AddChild(btnExtras);
            AddChild(btnExit);
            AddChild(lblCnCNetStatus);
            AddChild(lblCnCNetPlayerCount);

            if (!ClientConfiguration.Instance.ModMode)
            {
                // ModMode disables version tracking and the updater if it's enabled

                AddChild(lblVersion);
                AddChild(lblUpdateStatus);

                Updater.FileIdentifiersUpdated += Updater_FileIdentifiersUpdated;
                Updater.OnCustomComponentsOutdated += Updater_OnCustomComponentsOutdated;
            }

            base.Initialize(); // Read control attributes from INI

#if ISWINDOWS
            // Load video background after INI attributes are read
            LoadVideoBackground();
#endif

            lblVersion.Text = Updater.GameVersion;

            updateQueryWindow.UpdateDeclined += UpdateQueryWindow_UpdateDeclined;
            updateQueryWindow.UpdateAccepted += UpdateQueryWindow_UpdateAccepted;
            manualUpdateQueryWindow.Closed += ManualUpdateQueryWindow_Closed;

            updateWindow.UpdateCompleted += UpdateWindow_UpdateCompleted;
            updateWindow.UpdateCancelled += UpdateWindow_UpdateCancelled;
            updateWindow.UpdateFailed += UpdateWindow_UpdateFailed;

            ClientRectangle = new Rectangle((WindowManager.RenderResolutionX - Width) / 2,
                (WindowManager.RenderResolutionY - Height) / 2,
                Width, Height);

            CnCNetPlayerCountTask.CnCNetGameCountUpdated += CnCNetInfoController_CnCNetGameCountUpdated;
            cncnetPlayerCountCancellationSource = new CancellationTokenSource();
            CnCNetPlayerCountTask.InitializeService(cncnetPlayerCountCancellationSource);

            WindowManager.GameClosing += WindowManager_GameClosing;
#if WINFORMS
            WindowManager.FilesDropped += WindowManager_FilesDropped;
#endif

            skirmishLobby.Exited += SkirmishLobby_Exited;
            lanLobby.Exited += LanLobby_Exited;
            optionsWindow.EnabledChanged += OptionsWindow_EnabledChanged;

            optionsWindow.OnForceUpdate += (s, e) => ForceUpdate();

            GameSessionManager.GameStarted += SharedUILogic_GameProcessStarted;
            GameSessionManager.GameStarting += SharedUILogic_GameProcessStarting;

            UserINISettings.Instance.SettingsSaved += SettingsSaved;

            Updater.Restart += Updater_Restart;

#if ISWINDOWS
            Keyboard.OnKeyPressed += Keyboard_OnKeyPressed;
#endif

            SetButtonHotkeys(!UserINISettings.Instance.DisableMainMenuHotkeys);
        }

        private void SetButtonHotkeys(bool enableHotkeys)
        {
            if (!Initialized)
                return;

            if (enableHotkeys)
            {
                btnNewCampaign.HotKey = Keys.C;
                btnLoadGame.HotKey = Keys.L;
                btnSkirmish.HotKey = Keys.S;
                btnCnCNet.HotKey = Keys.M;
                btnLan.HotKey = Keys.N;
                btnOptions.HotKey = Keys.O;
                btnMapEditor.HotKey = Keys.E;
                btnStatistics.HotKey = Keys.T;
                btnCredits.HotKey = Keys.R;
                btnExtras.HotKey = Keys.X;
            }
            else
            {
                btnNewCampaign.HotKey = Keys.None;
                btnLoadGame.HotKey = Keys.None;
                btnSkirmish.HotKey = Keys.None;
                btnCnCNet.HotKey = Keys.None;
                btnLan.HotKey = Keys.None;
                btnOptions.HotKey = Keys.None;
                btnMapEditor.HotKey = Keys.None;
                btnStatistics.HotKey = Keys.None;
                btnCredits.HotKey = Keys.None;
                btnExtras.HotKey = Keys.None;
            }
        }

        protected override void GetINIAttributes(IniFile iniFile)
        {
            base.GetINIAttributes(iniFile);

            backgroundVideoFile = iniFile.GetStringValue(Name, "BackgroundVideo", string.Empty);
            backgroundVideoLooping = iniFile.GetBooleanValue(Name, "BackgroundVideoLooping", true);
            backgroundVideoMuted = iniFile.GetBooleanValue(Name, "BackgroundVideoMuted", false);
            backgroundVideoVolume = iniFile.GetSingleValue(Name, "BackgroundVideoVolume", 100f);
            backgroundVideoAlpha = iniFile.GetSingleValue(Name, "BackgroundVideoAlpha", 1.0f);
            backgroundVideoFrameInterval = iniFile.GetIntValue(Name, "BackgroundVideoFrameInterval", 33);
            backgroundVideoAutoPlay = iniFile.GetBooleanValue(Name, "BackgroundVideoAutoPlay", true);
            backgroundMusicFile = iniFile.GetStringValue(Name, "BackgroundMusic", string.Empty);

#if ISWINDOWS
            backgroundVideoHotkeys = iniFile.GetBooleanValue(Name, "BackgroundVideoHotkeys", true);
            backgroundVideoPauseHotkey = ParseVideoHotkey(iniFile.GetStringValue(Name, "BackgroundVideoPauseHotkey", string.Empty), Keys.P);
            backgroundVideoMuteHotkey = ParseVideoHotkey(iniFile.GetStringValue(Name, "BackgroundVideoMuteHotkey", string.Empty), Keys.V);
#endif
        }

        /// <summary>
        /// Parses a hotkey value from INI, falling back to <paramref name="defaultValue"/>
        /// for missing or invalid values. An explicit "None" disables the hotkey.
        /// </summary>
        private static Keys ParseVideoHotkey(string value, Keys defaultValue)
        {
            if (string.IsNullOrWhiteSpace(value))
                return defaultValue;

            if (Enum.TryParse<Keys>(value, true, out Keys key) && key != Keys.None)
                return key;

            Logger.Log(string.Format("Invalid background video hotkey '{0}'; using default '{1}'.", value, defaultValue));
            return defaultValue;
        }

#if ISWINDOWS
        private void LoadVideoBackground()
        {
            // Hard gate: mods can forbid the background video feature entirely
            // (ClientDefinitions.ini [Settings] AllowMainMenuBackgroundVideo, default No).
            if (!ClientConfiguration.Instance.AllowMainMenuBackgroundVideo)
                return;

            // Check if background video is enabled in user settings (default: off)
            if (!UserINISettings.Instance.EnableBackgroundVideo.Value)
                return;

            try
            {
                string? videoFilePath = null;

                // Get video path using same priority as MainMenuTheme:
                // 1. [MainMenu] BackgroundVideo (highest priority)
                // 2. [General] MainMenuThemePath + mainmenubg.mp4
                // 3. Default MainMenu/mainmenubg.mp4
                string videoPath = ClientConfiguration.Instance.GetMainMenuVideoName(
                    string.IsNullOrWhiteSpace(backgroundVideoFile) ? null : backgroundVideoFile);

                foreach (string searchPath in AssetLoader.AssetSearchPaths)
                {
                    var fileInfo = SafePath.GetFile(searchPath, videoPath);
                    if (fileInfo.Exists)
                    {
                        videoFilePath = fileInfo.FullName;
                        break;
                    }
                }

                if (videoFilePath != null)
                {
                    int videoWidth = BackgroundTexture.Width;
                    int videoHeight = BackgroundTexture.Height;

                    // Video volume follows ClientVolume setting, scaled by INI multiplier
                    float clientVolume = (float)UserINISettings.Instance.ClientVolume;
                    float iniVolumeScale = Math.Clamp(backgroundVideoVolume / 100f, 0f, 1f);
                    float volume = Math.Clamp(clientVolume * iniVolumeScale, 0f, 1f);

                    videoBackground = new VideoBackground(
                        GraphicsDevice,
                        videoFilePath,
                        videoWidth,
                        videoHeight,
                        backgroundVideoLooping,
                        GetEffectiveVideoMute(),
                        volume,
                        frameIntervalMs: backgroundVideoFrameInterval);

                    BackgroundTexture = videoBackground.Texture;

                    CreateVideoPausedHint();

                    // Video has audio and is not muted - it takes priority over background music.
                    // The PlayMusic() method will check videoBackground and skip music if video audio is active.
                    if (!backgroundVideoMuted)
                    {
                        Logger.Log("Video background loaded with audio. Background music will be suppressed when video audio plays.");
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Log("Error loading video background: " + ex.ToString());
            }
        }
#endif

        private void OptionsWindow_EnabledChanged(object sender, EventArgs e)
        {
            if (!optionsWindow.Enabled)
            {
                if (customComponentDialogQueued)
                    Updater_OnCustomComponentsOutdated();
            }
        }

        /// <summary>
        /// Refreshes settings. Called when the game process is starting.
        /// The menu music is intentionally NOT stopped here: it keeps playing and is
        /// faded out smoothly by <see cref="SharedUILogic_GameProcessStarted"/> ->
        /// <see cref="MusicOff"/>, matching the upstream client behavior, so starting
        /// the game never cuts the music abruptly.
        /// The isGameProcessStarting flag prevents SettingsSaved from (re)starting the
        /// music during the launch (RefreshSettings -> SaveSettings fires SettingsSaved).
        /// </summary>
        private void SharedUILogic_GameProcessStarting()
        {
            isGameProcessStarting = true;

            try
            {
                UserINISettings.Instance.ReloadSettings();
                optionsWindow.RefreshSettings();
            }
            catch (Exception ex)
            {
                Logger.Log("Refreshing settings failed! Exception message: " + ex.ToString());
                // We don't want to show the dialog when starting a game
                //XNAMessageBox.Show(WindowManager, "Saving settings failed",
                //    "Saving settings failed! Error message: " + ex.Message);
            }
        }

        private void Updater_Restart(object sender, EventArgs e) =>
            WindowManager.AddCallback(new Action(ExitClient), null);

        /// <summary>
        /// Applies configuration changes (music playback and volume)
        /// when settings are saved.
        /// </summary>
        private void SettingsSaved(object sender, EventArgs e)
        {
            if (isMediaPlayerAvailable)
            {
                if (MediaPlayer.State == MediaState.Playing)
                {
                    if (!UserINISettings.Instance.PlayMainMenuMusic)
                        isMusicFading = true;
                }
                else if (!isGameProcessStarting &&
                    topBar.GetTopMostPrimarySwitchable() == this &&
                    topBar.LastSwitchType == SwitchType.PRIMARY)
                {
                    PlayMusic();
                }

                // Sync music volume with client volume
                if (MediaPlayer.State == MediaState.Playing)
                    SetMusicVolume((float)UserINISettings.Instance.ClientVolume);
            }

#if ISWINDOWS
            // Sync video audio with the main menu music / client volume settings.
            // Skipped while the video is fading out, so a settings save (e.g. the
            // RefreshSettings -> SaveSettings fired during the game launch flow)
            // cannot resurrect the audio mid-fade.
            if (videoBackground != null && !isVideoFading)
            {
                videoBackground.SetMuted(GetEffectiveVideoMute());
                SyncVideoVolume();
            }

            // Keep the main menu music consistent with the effective background-video audio
            // state so toggling "Mute Background Video" (or main menu music) takes effect without
            // a restart: when the video is silent the menu music plays, otherwise it yields priority.
            // NOTE: videoBackground may be null when no video file exists even if EnableBackgroundVideo
            // is checked – in that case the video cannot take priority over music.
            bool videoTakesPriority = videoBackground != null &&
                !IsVideoAudioMuted() && UserINISettings.Instance.PlayMainMenuMusic;
            if (videoTakesPriority)
            {
                if (MediaPlayer.State == MediaState.Playing)
                    isMusicFading = true;
            }
            else if (!isGameProcessStarting && UserINISettings.Instance.PlayMainMenuMusic && MediaPlayer.State != MediaState.Playing &&
                topBar.GetTopMostPrimarySwitchable() == this && topBar.LastSwitchType == SwitchType.PRIMARY)
            {
                PlayMusic();
            }
#endif

            if (!connectionManager.IsConnected)
                ProgramConstants.PLAYERNAME = UserINISettings.Instance.PlayerName;

            if (UserINISettings.Instance.DiscordIntegration && !ClientConfiguration.Instance.DiscordIntegrationGloballyDisabled)
                discordHandler.Connect();
            else
                discordHandler.Disconnect();

            SetButtonHotkeys(!UserINISettings.Instance.DisableMainMenuHotkeys);
        }

        /// <summary>
        /// Checks files which are required for the mod to function
        /// but not distributed with the mod (usually base game files
        /// for YR mods which can't be standalone).
        /// </summary>
        private void CheckRequiredFiles()
        {
            List<string> absentFiles = ClientConfiguration.Instance.RequiredFiles.ToList()
                .FindAll(f => !string.IsNullOrWhiteSpace(f) && !SafePath.GetFile(ProgramConstants.GamePath, f).Exists);

            if (absentFiles.Count > 0)
            {
                string description = string.Empty;
                if (ClientConfiguration.Instance.ClientGameType == ClientType.Ares)
                {
                    description = ("You are missing Yuri's Revenge files that are required\n" +
                        "to play this mod! Yuri's Revenge mods are not standalone,\n" +
                        "so you need a copy of following Yuri's Revenge (v.1.001)\n" +
                        "files placed in the mod folder to play the mod:").L10N("Client:Main:MissingFilesText1Ares");
                }
                else
                {
                    description = "The following required files are missing:".L10N("Client:Main:MissingFilesText1NonAres");
                }

                description += Environment.NewLine + Environment.NewLine +
                    String.Join(Environment.NewLine, absentFiles) +
                    Environment.NewLine + Environment.NewLine +
                    "You won't be able to play without those files.".L10N("Client:Main:MissingFilesText2");

                XNAMessageBox.Show(WindowManager, "Missing Files".L10N("Client:Main:MissingFilesTitle"), description);
            }
        }

        private void CheckForbiddenFiles()
        {
            List<string> presentFiles = ClientConfiguration.Instance.ForbiddenFiles.ToList()
                .FindAll(f => !string.IsNullOrWhiteSpace(f) && SafePath.GetFile(ProgramConstants.GamePath, f).Exists);

            if (presentFiles.Count > 0)
            {
                string description;
                if (ClientConfiguration.Instance.ClientGameType == ClientType.TS)
                {
                    description = ("You have installed the mod on top of a Tiberian Sun\n" +
                    "copy! This mod is standalone, therefore you have to\n" +
                    "install it in an empty folder. Otherwise the mod won't\n" +
                    "function correctly.\n\n" +
                    "Please reinstall the mod into an empty folder to play.").L10N("Client:Main:InterferingFilesDetectedTextTS");
                }
                else
                {
                    description = "The following interfering files are present:".L10N("Client:Main:InterferingFilesDetectedTextNonTS1") +
                    Environment.NewLine + Environment.NewLine +
                    String.Join(Environment.NewLine, presentFiles) +
                    Environment.NewLine + Environment.NewLine +
                    "The mod won't work correctly without those files removed.".L10N("Client:Main:InterferingFilesDetectedTextNonTS2");
                }

                XNAMessageBox.Show(WindowManager, "Interfering Files Detected".L10N("Client:Main:InterferingFilesDetectedTitle"), description);
            }

        }

        /// <summary>
        /// Checks whether the client is running for the first time.
        /// If it is, displays a dialog asking the user if they'd like
        /// to configure settings.
        /// </summary>
        private void CheckIfFirstRun()
        {
            if (UserINISettings.Instance.IsFirstRun)
            {
                UserINISettings.Instance.IsFirstRun.Value = false;
                UserINISettings.Instance.SaveSettings();

                firstRunMessageBox = XNAMessageBox.ShowYesNoDialog(WindowManager,
                    "Initial Installation".L10N("Client:Main:InitialInstallationTitle"),
                    string.Format(("You have just installed {0}.\n" +
                        "It's highly recommended that you configure your settings before playing.\n" +
                        "Do you want to configure them now?").L10N("Client:Main:InitialInstallationText"),
                    ClientConfiguration.Instance.LocalGame));
                firstRunMessageBox.YesClickedAction = FirstRunMessageBox_YesClicked;
                firstRunMessageBox.NoClickedAction = FirstRunMessageBox_NoClicked;
            }

            optionsWindow.PostInit();
        }

        private void CheckAndApplyTranslationGameFiles(bool skipVersionCheck = false)
        {
            // In ModMode there is no updater, so always apply translation game files.
            // Otherwise, skip if already applied for the current game version.
            if (!skipVersionCheck && !ClientConfiguration.Instance.ModMode &&
                UserINISettings.Instance.TranslationGameFilesVersion.Value == Updater.GameVersion)
                return;

            try
            {
                Translation.Instance.ApplyTranslationGameFiles();
                UserINISettings.Instance.TranslationGameFilesVersion.Value = Updater.GameVersion;
                UserINISettings.Instance.SaveSettings();
            }
            catch (Exception ex)
            {
                Logger.Log("Failed to apply translation game files. " + ex.ToString());
                XNAMessageBox.Show(WindowManager,
                    "Applying Translation Files Failed".L10N("Client:Main:ApplyTranslationFilesFailTitle"),
                    "Applying translation files failed! Error message:".L10N("Client:Main:ApplyTranslationFilesFailText") + " " + ex.Message);
            }
        }

        private void FirstRunMessageBox_NoClicked(XNAMessageBox messageBox)
        {
            if (customComponentDialogQueued)
                Updater_OnCustomComponentsOutdated();
        }

        private void FirstRunMessageBox_YesClicked(XNAMessageBox messageBox) => optionsWindow.Open();

        private void SharedUILogic_GameProcessStarted()
        {
            isGameProcessStarting = false;
            MusicOff();
        }

        private void WindowManager_GameClosing(object sender, EventArgs e) => Clean();

#if WINFORMS
        private void WindowManager_FilesDropped(object sender, Rampastring.XNAUI.PlatformSpecific.FileDropEventArgs e)
            => AddCallback(new Action<string[]>(OpenDroppedReplay), new object[] { e.FilePaths });

        /// <summary>
        /// Opens a replay dropped onto the client window in the Load Game window.
        /// </summary>
        private void OpenDroppedReplay(string[] filePaths)
        {
            if (!ReplayManager.IsSupported || !CanOpenDroppedReplay())
                return;

            string replayPath = filePaths.FirstOrDefault(ReplayManager.HasReplayExtension);
            if (replayPath == null)
                return;

            string fileName = ReplayManager.Import(replayPath);
            if (fileName == null)
            {
                XNAMessageBox.Show(WindowManager, "Cannot Open Replay".L10N("Client:Main:DroppedReplayUnreadableTitle"),
                    string.Format("{0} is not a replay that can be opened.".L10N("Client:Main:DroppedReplayUnreadableText"),
                        Path.GetFileName(replayPath)));
                return;
            }

            gameLoadingWindow.OpenReplay(fileName);
        }

        /// <summary>
        /// Whether the player is on the main menu, the skirmish lobby or the CnCNet lobby with no other
        /// window open over it, apart from the Load Game window.
        /// Open message boxes can't be detected, so a drop still goes through while one is showing.
        /// </summary>
        private bool CanOpenDroppedReplay()
        {
            if (!topBar.Enabled || gameInProgressWindow.Enabled || campaignTagSelector.IsOpen)
                return false;

            ISwitchable topMostPrimary = topBar.GetTopMostPrimarySwitchable();
            if (topMostPrimary != this && topMostPrimary != skirmishLobby)
                return false;

            if (topBar.LastSwitchType == SwitchType.SECONDARY)
            {
                if (cncnetLobby.HasDialogOpen)
                    return false;
            }
            else if (topMostPrimary == skirmishLobby && skirmishLobby.HasDialogOpen)
            {
                return false;
            }

            XNAControl[] windows =
            {
                cnCNetGameLoadingLobby,
                cnCNetGameLobby,
                lanLobby,
                privateMessagingWindow,
                optionsWindow,
                statisticsWindow,
                updateQueryWindow,
                manualUpdateQueryWindow,
                updateWindow,
                extrasWindow,
            };

            return !windows.Any(window => window.Enabled);
        }
#endif

        private void SkirmishLobby_Exited(object sender, EventArgs e)
        {
            if (UserINISettings.Instance.StopMusicOnMenu)
                PlayMusic();
        }

        private void LanLobby_Exited(object sender, EventArgs e)
        {
            topBar.SetLanMode(false);

            if (UserINISettings.Instance.AutomaticCnCNetLogin)
                connectionManager.Connect();

            if (UserINISettings.Instance.StopMusicOnMenu)
                PlayMusic();
        }

        private void CnCNetInfoController_CnCNetGameCountUpdated(object sender, PlayerCountEventArgs e)
        {
            lock (locker)
            {
                if (e.PlayerCount == -1)
                    lblCnCNetPlayerCount.Text = "N/A".L10N("Client:Main:N/A");
                else
                    lblCnCNetPlayerCount.Text = e.PlayerCount.ToString();
            }
        }

        /// <summary>
        /// Attemps to "clean" the client session in a nice way if the user closes the game.
        /// </summary>
        private void Clean()
        {
            Updater.FileIdentifiersUpdated -= Updater_FileIdentifiersUpdated;

#if ISWINDOWS
            Keyboard.OnKeyPressed -= Keyboard_OnKeyPressed;
#endif

            if (cncnetPlayerCountCancellationSource != null) cncnetPlayerCountCancellationSource.Cancel();
            topBar.Clean();
            if (UpdateInProgress)
                Updater.StopUpdate();

            if (connectionManager.IsConnected)
                connectionManager.Disconnect();
        }

        /// <summary>
        /// Starts playing music, initiates an update check if automatic updates
        /// are enabled and checks whether the client is run for the first time.
        /// Called after all internal client UI logic has been initialized.
        /// </summary>
        public void PostInit()
        {
            Logger.Log("Main menu post-initialization started.");

            foreach (XNAControl control in new XNAControl[]
            {
                statisticsWindow, // Note: StatisticsWindow must be initialized before any lobbies that extends GameLobbyBase. This is because StatisticsManager is accessed when initializing GameLobbyBase.
                skirmishLobby,
                cnCNetGameLoadingLobby,
                cnCNetGameLobby,
                cncnetLobby,
                lanLobby,
                campaignTagSelector,
                gameLoadingWindow,
                updateQueryWindow,
                manualUpdateQueryWindow,
                updateWindow,
                extrasWindow,
            })
                DarkeningPanel.AddAndInitializeWithControl(WindowManager, control);

            optionsWindow.SetTopBar(topBar);
            DarkeningPanel.AddAndInitializeWithControl(WindowManager, optionsWindow);
            WindowManager.AddAndInitializeControl(privateMessagingPanel);
            privateMessagingPanel.AddChild(privateMessagingWindow);
            topBar.SetTertiarySwitch(privateMessagingWindow);
            topBar.SetOptionsWindow(optionsWindow);
            WindowManager.AddAndInitializeControl(gameInProgressWindow);

            foreach (XNAControl control in new XNAControl[]
            {
                skirmishLobby,
                cnCNetGameLoadingLobby,
                cnCNetGameLobby,
                cncnetLobby,
                lanLobby,

                privateMessagingWindow,
                optionsWindow,

                campaignTagSelector,
                gameLoadingWindow,
                statisticsWindow,
                updateQueryWindow,
                manualUpdateQueryWindow,
                updateWindow,
                extrasWindow,
            })
                control.Disable();

            WindowManager.AddAndInitializeControl(topBar);
            topBar.AddPrimarySwitchable(this);

            RevertSwitchMainMenuMusicFormat();

            LoadThemeSong();

            PlayMusic();

            if (!ClientConfiguration.Instance.ModMode)
            {
                if (Updater.UpdateMirrors.Count < 1)
                {
                    lblUpdateStatus.Text = "No update download mirrors available.".L10N("Client:Main:NoUpdateMirrorsAvailable");
                    lblUpdateStatus.DrawUnderline = false;
                }
                else if (UserINISettings.Instance.CheckForUpdates)
                {
                    CheckForUpdates();
                }
                else
                {
                    lblUpdateStatus.Text = "Click to check for updates.".L10N("Client:Main:ClickToCheckUpdate");
                }
            }

            CheckRequiredFiles();
            CheckForbiddenFiles();
            CheckIfFirstRun();
            CheckAndApplyTranslationGameFiles();

            Logger.Log("Main menu initialization complete.");

            MainClientConstants.DisplayErrorAction = (title, error, exit) =>
            {
                new XNAMessageBox(WindowManager, title, error, XNAMessageBoxButtons.OK)
                {
                    OKClickedAction = _ =>
                    {
                        if (exit)
                            Environment.Exit(1);
                    },

                }.Show();
            };

#if ISWINDOWS
            if (!directDrawWrapperManager.SelectedRenderer.IsDummy)
                DirectDrawCompatibilityChecker.CheckAndPromptFix(WindowManager);
#endif
        }

        private void LoadThemeSong()
        {
            // Resolve music path with same priority as video:
            // [MainMenu] BackgroundMusic > [General] MainMenuTheme + themePath > default
            string musicName = ClientConfiguration.Instance.GetMainMenuMusicName(
                string.IsNullOrWhiteSpace(backgroundMusicFile) ? null : backgroundMusicFile);

#if XNA
            themeSong = AssetLoader.LoadSong(musicName);
#else

#if GL
            string songExtension = "ogg";
#elif DX
            string songExtension = "wma";
#endif

            FileInfo mainMenuMusicFile = SafePath.GetFile(ProgramConstants.GamePath, ProgramConstants.BASE_RESOURCE_PATH,
                FormattableString.Invariant($"{musicName}.{songExtension}"));

            if (!mainMenuMusicFile.Exists)
                return;

            try
            {
                themeSong = Song.FromUri(musicName, new Uri(mainMenuMusicFile.FullName));
            }
            catch (Exception ex)
            {
                Logger.Log($"Error loading the theme song. Fallback to the legacy method. Have you installed 'Media Feature Pack for Windows 10/11 N'? Exception: {ex.ToString()}");
                themeSong = AssetLoader.LoadSong(musicName);
            }
#endif
        }

        private void RevertSwitchMainMenuMusicFormat()
        {
            string musicName = ClientConfiguration.Instance.GetMainMenuMusicName(
                string.IsNullOrWhiteSpace(backgroundMusicFile) ? null : backgroundMusicFile);

            FileInfo wmaBackupMainMenuMusicFile = SafePath.GetFile(ProgramConstants.GamePath, ProgramConstants.BASE_RESOURCE_PATH,
                FormattableString.Invariant($"{musicName}.bak"));

            if (wmaBackupMainMenuMusicFile.Exists)
            {
                FileInfo wmaMainMenuMusicFile = SafePath.GetFile(ProgramConstants.GamePath, ProgramConstants.BASE_RESOURCE_PATH,
                    FormattableString.Invariant($"{musicName}.wma"));

                if (wmaMainMenuMusicFile.Exists)
                    wmaMainMenuMusicFile.Delete();

                wmaBackupMainMenuMusicFile.MoveTo(wmaMainMenuMusicFile.FullName);
            }
        }

        #region Updating / versioning system

        private void UpdateWindow_UpdateFailed(object sender, UpdateFailureEventArgs e)
        {
            updateWindow.Disable();
            lblUpdateStatus.Text = "Updating failed! Click to retry.".L10N("Client:Main:UpdateFailedClickToRetry");
            lblUpdateStatus.DrawUnderline = true;
            lblUpdateStatus.Enabled = true;
            UpdateInProgress = false;

            // TODO Enable a dummy Window from DarkeningPanel -- seems not needed. This message box works well.
            XNAMessageBox msgBox = new XNAMessageBox(WindowManager, "Update failed".L10N("Client:Main:UpdateFailedTitle"),
                string.Format(("An error occured while updating. Returned error was: {0}\n\nIf you are connected to the Internet and your firewall isn't blocking\n{1}, and the issue is reproducible, contact us at\n{2} for support.").L10N("Client:Main:UpdateFailedText"),
                e.Reason, Path.GetFileName(ProgramConstants.StartupExecutable), MainClientConstants.SUPPORT_URL_SHORT), XNAMessageBoxButtons.OK);
            msgBox.OKClickedAction = (XNAMessageBox messageBox) =>
            {
                // TODO Disable the dummy Window from DarkeningPanel -- seems not needed. This message box works well.
            };
            msgBox.Show();
        }

        private void UpdateWindow_UpdateCancelled(object sender, EventArgs e)
        {
            updateWindow.Disable();
            lblUpdateStatus.Text = "The update was cancelled. Click to retry.".L10N("Client:Main:UpdateCancelledClickToRetry");
            lblUpdateStatus.DrawUnderline = true;
            lblUpdateStatus.Enabled = true;
            UpdateInProgress = false;
        }

        private void UpdateWindow_UpdateCompleted(object sender, EventArgs e)
        {
            updateWindow.Disable();
            lblUpdateStatus.Text = string.Format("{0} was succesfully updated to v.{1}".L10N("Client:Main:UpdateSuccess"),
                MainClientConstants.GAME_NAME_SHORT, Updater.GameVersion);
            lblVersion.Text = Updater.GameVersion;
            UpdateInProgress = false;
            lblUpdateStatus.Enabled = true;
            lblUpdateStatus.DrawUnderline = false;

            // The update completed without requiring a client restart, so apply
            // translation game files immediately for the new game version.
            // (If a restart were required, Updater.Restart fires and the client
            // exits; the next startup naturally detects the version change.)
            CheckAndApplyTranslationGameFiles(skipVersionCheck: true);
        }

        private void LblUpdateStatus_LeftClick(object sender, EventArgs e)
        {
            Logger.Log(Updater.VersionState.ToString());

            if (Updater.VersionState == VersionState.OUTDATED ||
                Updater.VersionState == VersionState.MISMATCHED ||
                Updater.VersionState == VersionState.UNKNOWN ||
                Updater.VersionState == VersionState.UPTODATE)
            {
                CheckForUpdates();
            }
        }

        private void LblVersion_LeftClick(object sender, EventArgs e)
        {
            ProcessLauncher.StartShellProcess(ClientConfiguration.Instance.ChangelogURL);
        }

        private void ForceUpdate()
        {
            UpdateInProgress = true;
            optionsWindow.Disable();
            updateWindow.ForceUpdate();
            updateWindow.Enable();
            lblUpdateStatus.Text = "Force updating...".L10N("Client:Main:ForceUpdating");
        }

        /// <summary>
        /// Starts a check for updates.
        /// </summary>
        private void CheckForUpdates()
        {
            if (Updater.UpdateMirrors.Count < 1)
                return;

            Updater.CheckForUpdates();
            lblUpdateStatus.Enabled = false;
            lblUpdateStatus.Text = "Checking for updates..."
                .L10N("Client:Main:CheckingForUpdates");
            lastUpdateCheckTime = DateTime.Now;
        }

        private void Updater_FileIdentifiersUpdated()
            => WindowManager.AddCallback(new Action(HandleFileIdentifierUpdate), null);

        /// <summary>
        /// Used for displaying the result of an update check in the UI.
        /// </summary>
        private void HandleFileIdentifierUpdate()
        {
            if (UpdateInProgress)
            {
                return;
            }

            if (Updater.VersionState == VersionState.UPTODATE)
            {
                lblUpdateStatus.Text = string.Format("{0} is up to date.".L10N("Client:Main:GameUpToDate"), MainClientConstants.GAME_NAME_SHORT);
                lblUpdateStatus.Enabled = true;
                lblUpdateStatus.DrawUnderline = false;
            }
            else if (Updater.VersionState == VersionState.OUTDATED && Updater.ManualUpdateRequired)
            {
                lblUpdateStatus.Text = "An update is available. Manual download & installation required.".L10N("Client:Main:UpdateAvailableManualDownloadRequired");
                lblUpdateStatus.Enabled = true;
                lblUpdateStatus.DrawUnderline = false;
                manualUpdateQueryWindow.SetInfo(Updater.ServerGameVersion, Updater.ManualDownloadURL);

                if (!string.IsNullOrEmpty(Updater.ManualDownloadURL))
                    manualUpdateQueryWindow.Enable();
            }
            else if (Updater.VersionState == VersionState.OUTDATED)
            {
                lblUpdateStatus.Text = "An update is available.".L10N("Client:Main:UpdateAvailable");
                updateQueryWindow.SetInfo(Updater.ServerGameVersion, Updater.UpdateSizeInKb);
                updateQueryWindow.Enable();
            }
            else if (Updater.VersionState == VersionState.UNKNOWN)
            {
                lblUpdateStatus.Text = "Checking for updates failed! Click to retry.".L10N("Client:Main:CheckUpdateFailedClickToRetry");
                lblUpdateStatus.Enabled = true;
                lblUpdateStatus.DrawUnderline = true;
            }
        }

        /// <summary>
        /// Asks the user if they'd like to update their custom components.
        /// Handles an event raised by the updater when it has detected
        /// that the custom components are out of date.
        /// </summary>
        private void Updater_OnCustomComponentsOutdated()
        {
            if (updateQueryWindow.Visible)
                return;

            if (UpdateInProgress)
                return;

            if ((firstRunMessageBox != null && firstRunMessageBox.Visible) || optionsWindow.Enabled)
            {
                // If the custom components are out of date on the first run
                // or the options window is already open, don't show the dialog
                customComponentDialogQueued = true;
                return;
            }

            customComponentDialogQueued = false;

            XNAMessageBox ccMsgBox = XNAMessageBox.ShowYesNoDialog(WindowManager,
                "Custom Component Updates Available".L10N("Client:Main:CustomUpdateAvailableTitle"),
                ("Updates for custom components are available. Do you want to open\nthe Options menu where you can update the custom components?").L10N("Client:Main:CustomUpdateAvailableText"));
            ccMsgBox.YesClickedAction = CCMsgBox_YesClicked;
        }

        private void CCMsgBox_YesClicked(XNAMessageBox messageBox)
        {
            optionsWindow.Open();
            optionsWindow.SwitchToCustomComponentsPanel();
        }

        /// <summary>
        /// Called when the user has declined an update.
        /// </summary>
        private void UpdateQueryWindow_UpdateDeclined(object sender, EventArgs e)
        {
            updateQueryWindow.Disable();
            lblUpdateStatus.Text = "An update is available, click to install.".L10N("Client:Main:UpdateAvailableClickToInstall");
            lblUpdateStatus.Enabled = true;
            lblUpdateStatus.DrawUnderline = true;
        }

        /// <summary>
        /// Called when the user has accepted an update.
        /// </summary>
        private void UpdateQueryWindow_UpdateAccepted(object sender, EventArgs e)
        {
            updateQueryWindow.Disable();
            updateWindow.SetData(Updater.ServerGameVersion);
            updateWindow.Enable();
            lblUpdateStatus.Text = "Updating...".L10N("Client:Main:Updating");
            UpdateInProgress = true;
            Updater.StartUpdate();
        }

        private void ManualUpdateQueryWindow_Closed(object sender, EventArgs e)
            => manualUpdateQueryWindow.Disable();

        #endregion

        private void BtnOptions_LeftClick(object sender, EventArgs e)
            => optionsWindow.Open();

        private void BtnNewCampaign_LeftClick(object sender, EventArgs e)
            => campaignTagSelector.Open();

        private void BtnLoadGame_LeftClick(object sender, EventArgs e)
            => gameLoadingWindow.Enable();

        private void BtnLan_LeftClick(object sender, EventArgs e)
        {
            lanLobby.Open();

            if (UserINISettings.Instance.StopMusicOnMenu)
                MusicOff();

            if (connectionManager.IsConnected)
                connectionManager.Disconnect();

            topBar.SetLanMode(true);
        }

        private void BtnCnCNet_LeftClick(object sender, EventArgs e) => topBar.SwitchToSecondary();

        private void BtnSkirmish_LeftClick(object sender, EventArgs e)
        {
            skirmishLobby.Open();

            if (UserINISettings.Instance.StopMusicOnMenu)
                MusicOff();
        }

        private void BtnMapEditor_LeftClick(object sender, EventArgs e) => LaunchMapEditor();

        private void BtnStatistics_LeftClick(object sender, EventArgs e) =>
            statisticsWindow.Enable();

        private void BtnCredits_LeftClick(object sender, EventArgs e)
        {
            ProcessLauncher.StartShellProcess(ClientConfiguration.Instance.CreditsURL);
        }

        private void BtnExtras_LeftClick(object sender, EventArgs e) =>
            extrasWindow.Enable();

        private void BtnExit_LeftClick(object sender, EventArgs e)
        {
#if WINFORMS
            WindowManager.HideWindow();
#endif
            FadeMusicExit();
        }

        private void SharedUILogic_GameProcessExited() =>
            AddCallback(new Action(HandleGameProcessExited), null);

        private void HandleGameProcessExited()
        {
            // Also reset the launch guard here: if the game process failed to start
            // (StartGameProcess caught an exception and GameProcessStarted never fired),
            // the flag would otherwise stay stuck and menu music would never resume.
            isGameProcessStarting = false;

            gameLoadingWindow.ListSaves();
            gameLoadingWindow.Disable();
            gameInProgressWindow.Disable();

            // If music is disabled on menus, check if the main menu is the top-most
            // window of the top bar and only play music if it is
            // LAN has the top bar disabled, so to detect the LAN game lobby
            // we'll check whether the top bar is enabled
            if (!UserINISettings.Instance.StopMusicOnMenu ||
                (topBar.Enabled && topBar.LastSwitchType == SwitchType.PRIMARY &&
                topBar.GetTopMostPrimarySwitchable() == this))
                PlayMusic();
        }

        /// <summary>
        /// Switches to the main menu and performs a check for updates.
        /// </summary>
        private void CncnetLobby_UpdateCheck(object sender, EventArgs e)
        {
            CheckForUpdates();
            topBar.SwitchToPrimary();
        }

        public override void Update(GameTime gameTime)
        {
            if (isMusicFading)
                FadeMusic(gameTime);

#if ISWINDOWS
            if (isVideoFading)
                FadeVideo(gameTime);

            videoBackground?.Update();

            // Keep the background video volume aligned with the live client volume setting.
            // Skipped while the video is fading out so the fade is never fought by the sync.
            if (videoBackground != null && !videoBackground.IsMuted && !isVideoFading)
                SyncVideoVolume();
#endif

            // Keep the main menu music volume aligned with the live client volume setting.
            // Skipped while fading out (music off) or during the exit fade to avoid fighting those.
            if (isMediaPlayerAvailable && !isMusicFading && !isExiting &&
                MediaPlayer.State == MediaState.Playing)
                SetMusicVolume((float)UserINISettings.Instance.ClientVolume);

            base.Update(gameTime);
        }

        public override void Draw(GameTime gameTime)
        {
            lock (locker)
            {
                base.Draw(gameTime);
            }
        }

        /// <summary>
        /// Sets the main menu music volume and caches the last applied value so that
        /// the per-frame <see cref="Update"/> sync does not write redundantly.
        /// </summary>
        private void SetMusicVolume(float volume)
        {
            MediaPlayer.Volume = volume;
            _lastMusicVolume = volume;
        }

        /// <summary>
        /// Keeps the background video audio volume aligned with the current client
        /// volume setting (read live) multiplied by the per-theme INI scale.
        /// Only writes to the player when the value actually changes.
        /// </summary>
#if ISWINDOWS
        private void SyncVideoVolume()
        {
            if (videoBackground == null)
                return;

            float clientVolume = (float)UserINISettings.Instance.ClientVolume;
            float iniVolumeScale = Math.Clamp(backgroundVideoVolume / 100f, 0f, 1f);
            float volume = Math.Clamp(clientVolume * iniVolumeScale, 0f, 1f);

            if (Math.Abs(_lastVideoVolume - volume) > 0.001f)
            {
                videoBackground.SetVolume(volume);
                _lastVideoVolume = volume;
            }
        }
#endif

        /// <summary>
        /// Whether the background video audio should be silenced. True when the theme
        /// has no audio track (BackgroundVideoMuted) or the user has not enabled the
        /// video's sound (EnableBackgroundVideoSound = false).
        /// </summary>
        private bool IsVideoAudioMuted() =>
            backgroundVideoMuted || !UserINISettings.Instance.EnableBackgroundVideoSound.Value;

        /// <summary>
        /// The mute state that should be applied to the video player, derived from
        /// the settings: silenced when the theme has no audio track
        /// (BackgroundVideoMuted), the user disabled the video sound
        /// (EnableBackgroundVideoSound) or the main menu music is disabled.
        /// </summary>
#if ISWINDOWS
        private bool GetEffectiveVideoMute() =>
            IsVideoAudioMuted() || !UserINISettings.Instance.PlayMainMenuMusic;

        /// <summary>
        /// Handles the configurable background video hotkeys (pause toggle and mute
        /// toggle). Only fires while the main menu is the active input window and no
        /// game is running, so the keys never leak into lobbies or the game process.
        /// </summary>
        private void Keyboard_OnKeyPressed(object sender, KeyPressEventArgs e)
        {
            if (!Enabled || !IsActive || !WindowManager.HasFocus || ProgramConstants.IsInGame ||
                isGameProcessStarting || videoBackground == null || !backgroundVideoHotkeys)
                return;

            if (e.PressedKey == backgroundVideoPauseHotkey && backgroundVideoPauseHotkey != Keys.None)
            {
                e.Handled = true;
                ToggleVideoPaused();
            }
            else if (e.PressedKey == backgroundVideoMuteHotkey && backgroundVideoMuteHotkey != Keys.None)
            {
                e.Handled = true;
                ToggleVideoMuted();
            }
        }

        /// <summary>
        /// Toggles the background video pause state. A manual pause is remembered
        /// (isVideoPausedByUser) so that automatic resume on return to the menu does
        /// not override the user's explicit choice; the pause hotkey also clears it.
        /// </summary>
        private void ToggleVideoPaused()
        {
            if (videoBackground == null)
                return;

            if (videoBackground.IsPaused)
            {
                isVideoPausedByUser = false;
                videoBackground.Resume();
                SetVideoPausedHintVisible(false);
                Logger.Log("Background video resumed via hotkey.");
            }
            else
            {
                isVideoPausedByUser = true;
                videoBackground.Pause();
                SetVideoPausedHintVisible(true);
                Logger.Log("Background video paused via hotkey.");
            }
        }

        /// <summary>
        /// Toggles the background video audio via the mute hotkey. The change is
        /// written to the <c>EnableBackgroundVideoSound</c> setting and persisted, so
        /// the "Video Sound" checkbox in the options window and the hotkey always
        /// reflect the same state and the choice survives a restart. Calling
        /// <see cref="UserINISettings.SaveSettings"/> fires <see cref="SettingsSaved"/>,
        /// which applies the new mute state to the player and adjusts the menu-music
        /// priority (the music takes over when the video is muted, and fades out again
        /// when the video sound is re-enabled).
        /// </summary>
        private void ToggleVideoMuted()
        {
            if (videoBackground == null)
                return;

            // The hotkey flips the current audio state: if the video is currently
            // muted, enable its sound; if it is playing audio, mute it. The new
            // "enable sound" value therefore equals the current mute state.
            bool enableSound = videoBackground.IsMuted;

            if (UserINISettings.Instance.EnableBackgroundVideoSound.Value == enableSound)
                return; // Already in the requested state (e.g. silenced by the menu-music gate) - nothing to persist.

            UserINISettings.Instance.EnableBackgroundVideoSound.Value = enableSound;
            UserINISettings.Instance.SaveSettings();

            Logger.Log(enableSound
                ? "Background video sound enabled via hotkey."
                : "Background video sound disabled via hotkey.");
        }

        /// <summary>
        /// Creates the on-screen hint label shown while the video is manually paused.
        /// The label is created in code (no INI layout dependency) and hidden until
        /// the first manual pause.
        /// </summary>
        private void CreateVideoPausedHint()
        {
            videoPausedLabel = new XNALabel(WindowManager)
            {
                Name = nameof(videoPausedLabel),
                Text = string.Format(
                    ("Video paused - press {0} to resume").L10N("Client:Main:VideoPaused"),
                    backgroundVideoPauseHotkey)
            };

            AddChild(videoPausedLabel);
            videoPausedLabel.Visible = false;
        }

        /// <summary>
        /// Shows or hides the video-paused hint label, re-centering it on the main
        /// menu window whenever it becomes visible (the window size may not be final
        /// when the label is first created).
        /// </summary>
        private void SetVideoPausedHintVisible(bool visible)
        {
            if (videoPausedLabel == null)
                return;

            if (visible)
            {
                videoPausedLabel.CenterOnParent();
                videoPausedLabel.Y = Math.Max(0, Height - videoPausedLabel.Height - 30);
            }

            videoPausedLabel.Visible = visible;
        }
#endif

        /// <summary>
        /// Attempts to start playing the menu music.
        /// Video audio takes priority over background music:
        /// if video is loaded and not muted, the video's audio is the primary source.
        /// </summary>
        private void PlayMusic()
        {
            if (!isMediaPlayerAvailable)
                return; // SharpDX fails at music playback on Vista

            try
            {
                // Priority check: if video is playing with audio, suppress background music
#if ISWINDOWS
                // (Re)starting the menu audio cancels any in-progress video fade so the
                // video resumes at its normal volume instead of staying faded out.
                isVideoFading = false;

                // Resume the video only if it was paused automatically (lobby / game
                // start); a user-initiated pause is respected until resumed manually.
                if (videoBackground != null && videoBackground.IsPaused && !isVideoPausedByUser)
                    videoBackground.Resume();

                if (videoBackground != null)
                {
                    // Effective video mute = the user's explicit hotkey choice, or the
                    // settings-derived value: theme has no audio track (BackgroundVideoMuted)
                    // OR the user has not enabled the video sound (EnableBackgroundVideoSound = false).
                    // When the video is not muted and main menu music is enabled, the video takes
                    // priority (music suppressed). When the video is muted, the menu music plays instead.
                    if (!GetEffectiveVideoMute() && UserINISettings.Instance.PlayMainMenuMusic)
                    {
                        // Video audio takes priority over background music - unmute video, don't play music
                        SyncVideoVolume();
                        videoBackground.SetMuted(false);
                        return;
                    }
                    else
                    {
                        // Video has no audio track, or main menu music is disabled - keep video muted
                        videoBackground.SetMuted(true);
                    }
                }
#endif

                if (themeSong != null && UserINISettings.Instance.PlayMainMenuMusic)
                {
                    isMusicFading = false;
                    MediaPlayer.IsRepeating = true;
                    SetMusicVolume((float)UserINISettings.Instance.ClientVolume);

                    MediaPlayer.Play(themeSong);
                }
            }
            catch (Exception ex)
            {
                Logger.Log("Playing main menu music failed! " + ex.ToString());
            }
        }

        /// <summary>
        /// Lowers the volume of the menu music, or stops playing it if the
        /// volume is unaudibly low.
        /// </summary>
        /// <param name="gameTime">Provides a snapshot of timing values.</param>
        private void FadeMusic(GameTime gameTime)
        {
            if (!isMediaPlayerAvailable || !isMusicFading || themeSong == null)
                return;

            try
            {
                // Fade during 1 second
                float step = SoundPlayer.Volume * (float)gameTime.ElapsedGameTime.TotalSeconds;

                if (MediaPlayer.Volume > step)
                    SetMusicVolume(MediaPlayer.Volume - step);
                else
                {
                    MediaPlayer.Stop();
                    isMusicFading = false;
                    _lastMusicVolume = -1f;
                }
            }
            catch (Exception ex)
            {
                Logger.Log("Fading music failed! Message: " + ex.ToString());
            }
        }

        /// <summary>
        /// Lowers the background video audio volume, or mutes it if the volume is
        /// unaudibly low. Mirrors <see cref="FadeMusic"/>: the per-frame step is
        /// derived from the target (settings) volume, so the fade takes ~1 second.
        /// </summary>
        /// <param name="gameTime">Provides a snapshot of timing values.</param>
#if ISWINDOWS
        private void FadeVideo(GameTime gameTime)
        {
            if (videoBackground == null || !isVideoFading)
                return;

            try
            {
                float clientVolume = (float)UserINISettings.Instance.ClientVolume;
                float iniVolumeScale = Math.Clamp(backgroundVideoVolume / 100f, 0f, 1f);
                float targetVolume = Math.Clamp(clientVolume * iniVolumeScale, 0f, 1f);

                // Fade during 1 second
                float step = targetVolume * (float)gameTime.ElapsedGameTime.TotalSeconds;

                float current = videoBackground.Volume;
                if (current > step)
                {
                    videoBackground.SetVolume(Math.Max(current - step, 0f));
                    _lastVideoVolume = videoBackground.Volume;
                }
                else
                {
                    videoBackground.SetVolume(0f);
                    videoBackground.SetMuted(true);
                    // No more audio to fade - pause the video so it stops decoding and
                    // rendering while the game runs. It is resumed by PlayMusic on return.
                    videoBackground.Pause();
                    _lastVideoVolume = 0f;
                    isVideoFading = false;
                }
            }
            catch (Exception ex)
            {
                Logger.Log("Fading background video audio failed! Message: " + ex.ToString());
                // Never get stuck fading: mute, pause and stop the fade on failure.
                videoBackground?.SetMuted(true);
                videoBackground?.Pause();
                isVideoFading = false;
            }
        }
#endif

        /// <summary>
        /// Exits the client. Quickly fades the music if it's playing.
        /// </summary>
        private void FadeMusicExit()
        {
            isExiting = true;

            if (!isMediaPlayerAvailable || themeSong == null)
            {
                ExitClient();
                return;
            }

            try
            {
                float step = MEDIA_PLAYER_VOLUME_EXIT_FADE_STEP * (float)UserINISettings.Instance.ClientVolume;

                if (MediaPlayer.Volume > step)
                {
                    SetMusicVolume(MediaPlayer.Volume - step);
                    AddCallback(new Action(FadeMusicExit), null);
                }
                else
                {
                    MediaPlayer.Stop();
                    ExitClient();
                }
            }
            catch (Exception ex)
            {
                Logger.Log("Fading music on exit failed! Message: " + ex.ToString());
            }
        }

        private void ExitClient()
        {
            Logger.Log("Exiting.");
            WindowManager.CloseGame();

#if ISWINDOWS
            // Clean up video background
            videoBackground?.Dispose();
            videoBackground = null;
#endif

            themeSong?.Dispose();
        }

        public void SwitchOn()
        {
            if (UserINISettings.Instance.StopMusicOnMenu)
                PlayMusic();

            if (!ClientConfiguration.Instance.ModMode && UserINISettings.Instance.CheckForUpdates)
            {
                // Re-check for updates

                if ((DateTime.Now - lastUpdateCheckTime) > TimeSpan.FromSeconds(UPDATE_RE_CHECK_THRESHOLD))
                    CheckForUpdates();
            }
        }

        public void SwitchOff()
        {
            if (UserINISettings.Instance.StopMusicOnMenu)
                MusicOff();
        }

        /// <summary>
        /// Turns off the menu audio. Both the menu music and the background video
        /// audio are faded out smoothly over ~1 second (via the isMusicFading /
        /// isVideoFading flags, processed in <see cref="Update"/>), so neither can
        /// leak into the game process and the transition sounds natural. The video
        /// is then paused (a silent video is paused right away) so it stops decoding
        /// while a lobby or the game is active; <see cref="PlayMusic"/> resumes it.
        /// Called when entering lobbies or when the game process has started, matching
        /// the upstream client behavior.
        /// </summary>
        private void MusicOff()
        {
            try
            {
                if (isMediaPlayerAvailable &&
                    MediaPlayer.State == MediaState.Playing)
                {
                    isMusicFading = true;
                }

#if ISWINDOWS
                // Fade the background video audio out smoothly (like the music) instead
                // of cutting it instantly. The fade runs in Update() via FadeVideo and
                // ends by muting and pausing the player.
                if (videoBackground != null && !videoBackground.IsMuted && !isVideoFading)
                    isVideoFading = true;
                // A video that is already silent (no audio track, video sound disabled,
                // or music taking priority) still decodes and renders frames; pause it
                // as soon as the menu audio is turned off so it stops consuming resources
                // while a lobby or the game is active. PlayMusic resumes it on return.
                else if (videoBackground != null && videoBackground.IsMuted && !videoBackground.IsPaused)
                    videoBackground.Pause();
#endif
            }
            catch (Exception ex)
            {
                Logger.Log("Turning music off failed! Message: " + ex.ToString());
            }
        }

        /// <summary>
        /// Checks if media player is available currently.
        /// It is not available on Windows Vista or other systems without the appropriate media player components.
        /// </summary>
        /// <returns>True if media player is available, false otherwise.</returns>
        private bool IsMediaPlayerAvailable()
        {
            try
            {
                MediaState state = MediaPlayer.State;
                return true;
            }
            catch (Exception ex)
            {
                Logger.Log("Error encountered when checking media player availability. Error message: " + ex.ToString());
                return false;
            }
        }

        private void LaunchMapEditor()
        {
            OSVersion osVersion = ClientConfiguration.Instance.GetOperatingSystemVersion();
            using var mapEditorProcess = new Process();

            if (osVersion != OSVersion.UNIX)
                mapEditorProcess.StartInfo.FileName = SafePath.CombineFilePath(ProgramConstants.GamePath, ClientConfiguration.Instance.MapEditorExePath);
            else
                mapEditorProcess.StartInfo.FileName = SafePath.CombineFilePath(ProgramConstants.GamePath, ClientConfiguration.Instance.UnixMapEditorExePath);

            mapEditorProcess.StartInfo.UseShellExecute = false;

            mapEditorProcess.Start();
        }

        public string GetSwitchName() => "Main Menu".L10N("Client:Main:MainMenu");
    }
}