using ClientCore;
using ClientCore.Statistics;
using ClientGUI;
using DTAClient.Domain;
using DTAClient.Domain.Multiplayer;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Buffers.Binary;
using System.Linq;
using ClientCore.Sorting;
using DTAClient.DXGUI.Generic;
using DTAClient.DXGUI.Multiplayer.CnCNet;
using DTAClient.Online.EventArguments;
using ClientCore.Extensions;
using ClientCore.Launch;
using ClientCore.Launch.Spawner;
using TextCopy;
using System.Diagnostics;

namespace DTAClient.DXGUI.Multiplayer.GameLobby
{
    /// <summary>
    /// A generic base for all game lobbies (Skirmish, LAN and CnCNet).
    /// Contains the common logic for parsing game options and handling player info.
    /// </summary>
    public abstract class GameLobbyBase : INItializableWindow
    {
        protected record Rank
        {
            private readonly int rank;

            public static readonly Rank None = 0;
            public static readonly Rank Easy = 1;
            public static readonly Rank Medium = 2;
            public static readonly Rank Hard = 3;

            private Rank(int rank) => this.rank = rank;

            public static implicit operator int(Rank value) => value.rank;

            public static implicit operator Rank(int value) => new Rank(value);
        }

        protected const int MAX_PLAYER_COUNT = 8;
        protected const int PLAYER_OPTION_VERTICAL_MARGIN = 12;
        protected const int PLAYER_OPTION_HORIZONTAL_MARGIN = 3;
        protected const int PLAYER_OPTION_CAPTION_Y = 6;
        private const int DROP_DOWN_HEIGHT = 21;
        protected readonly string BTN_LAUNCH_GAME = "Launch Game".L10N("Client:Main:ButtonLaunchGame");
        protected readonly string BTN_LAUNCH_READY = "I'm Ready".L10N("Client:Main:ButtonIAmReady");
        protected readonly string BTN_LAUNCH_NOT_READY = "Not Ready".L10N("Client:Main:ButtonNotReady");

        private readonly string FavoriteMapsLabel = "Favorites".L10N("Client:Main:Favorites");

        /// <summary>
        /// Creates a new instance of the game lobby base.
        /// </summary>
        /// <param name="windowManager"></param>
        /// <param name="iniName">The name of the lobby in GameOptions.ini.</param>
        /// <param name="mapLoader"></param>
        /// <param name="isMultiplayer"></param>
        /// <param name="discordHandler"></param>
        public GameLobbyBase(
            WindowManager windowManager,
            string iniName,
            MapLoader mapLoader,
            bool isMultiplayer,
            DiscordHandler discordHandler,
            Random random
        ) : base(windowManager)
        {
            _iniSectionName = iniName;
            MapLoader = mapLoader;
            this.isMultiplayer = isMultiplayer;
            this.discordHandler = discordHandler;
            this.random = random;
        }

        private string _iniSectionName;

        private Random random;

        protected XNAPanel PlayerOptionsPanel;

        protected List<MultiplayerColor> MPColors;

        public List<GameLobbyCheckBox> CheckBoxes { get; } = new();
        public List<GameLobbyDropDown> DropDowns { get; } = new();
        public List<GameLobbyTrackbar> TrackBars { get; } = new();
        public List<GameLobbyTextBox> TextBoxes { get; } = new();

        public List<IGameSessionSetting> GetBroadcastableSettings()
        {
            var result = new List<IGameSessionSetting>();

            result.AddRange(CheckBoxes.Where(cb => cb.BroadcastToLobby));
            result.AddRange(DropDowns.Where(dd => dd.BroadcastToLobby));
            result.AddRange(TrackBars.Where(tb => tb.BroadcastToLobby));
            result.AddRange(TextBoxes.Where(tb => tb.BroadcastToLobby));

            return result;
        }

        protected string GetPackedGameOptionValuesString()
        {
            var values = new List<int>();

            var broadcastCheckBoxes = CheckBoxes.Where(cb => cb.BroadcastToLobby).ToList();
            if (broadcastCheckBoxes.Count > 0)
            {
                bool[] checkboxValues = broadcastCheckBoxes.Select(cb => cb.Checked).ToArray();

                List<byte> byteList = Conversions.BoolArrayIntoBytes(checkboxValues).ToList();
                while (byteList.Count % 4 != 0)
                    byteList.Add(0);
                byte[] byteArray = byteList.ToArray();

                for (int i = 0; i < byteArray.Length / 4; i++)
                    values.Add(BinaryPrimitives.ReadInt32LittleEndian(byteArray.AsSpan(i * 4)));
            }

            var broadcastDropDowns = DropDowns.Where(dd => dd.BroadcastToLobby).ToList();
            if (broadcastDropDowns.Count > 0)
                values.AddRange(broadcastDropDowns.Select(dd => dd.SelectedIndex));

            var broadcastTrackBars = TrackBars.Where(tb => tb.BroadcastToLobby).ToList();
            if (broadcastTrackBars.Count > 0)
                values.AddRange(broadcastTrackBars.Select(tb => tb.Value));

            var broadcastTextBoxes = TextBoxes.Where(tb => tb.BroadcastToLobby).ToList();
            if (broadcastTextBoxes.Count > 0)
                values.AddRange(broadcastTextBoxes.Select(tb => tb.Value));

            return values.Count > 0 ? string.Join(",", values) : string.Empty;
        }

        protected DiscordHandler discordHandler;

        protected MapLoader MapLoader;
        /// <summary>
        /// The list of multiplayer game mode maps.
        /// Each is an instance of a map for a specific game mode.
        /// </summary>
        protected IReadOnlyGameModeMapCollection GameModeMaps => MapLoader.GameModeMaps;

        protected GameModeMapFilter gameModeMapFilter;

        private GameModeMap _gameModeMap;

        /// <summary>
        /// The currently selected game mode.
        /// </summary>
        protected GameModeMap GameModeMap
        {
            get => _gameModeMap;
            set
            {
                var oldGameModeMap = _gameModeMap;
                _gameModeMap = value;
                if (value != null && oldGameModeMap != value)
                    UpdateDiscordPresence();
            }
        }

        protected Map Map => GameModeMap?.Map;
        protected GameMode GameMode => GameModeMap?.GameMode;

        protected XNAClientDropDown[] ddPlayerNames;
        protected XNAClientDropDown[] ddPlayerSides;
        protected XNAClientColorDropDown[] ddPlayerColors;
        protected XNAClientDropDown[] ddPlayerStarts;
        protected XNAClientDropDown[] ddPlayerTeams;

        protected XNAClientButton btnPlayerExtraOptionsOpen;
        protected PlayerExtraOptionsPanel PlayerExtraOptionsPanel;

        protected XNAClientButton btnLeaveGame;
        protected GameLaunchButton btnLaunchGame;
        protected XNAClientButton btnPickRandomMap;

        protected XNAClientButton btnPlayerAIQuickOptionsOpen;
        protected PlayerAIQuickOptionsPanel PlayerAIQuickOptionsPanel;

        protected XNAClientButton btnPlayerNameOptionsOpen;
        protected PlayerNameOptionsPanel PlayerNameOptionsPanel;

        protected XNALabel lblMapName;
        protected XNALabel lblMapAuthor;
        protected XNALabel lblGameMode;
        protected XNALabel lblMapSize;

        protected MapPreviewBox MapPreviewBox;

        protected XNAMultiColumnListBox lbGameModeMapList;
        protected ToolTip mapListTooltip;
        protected XNAClientDropDown ddGameModeMapFilter;
        protected XNALabel lblGameModeSelect;
        protected XNAClientDropDown ddDifficulty;
        protected XNALabel lblDifficulty;
        protected XNAContextMenu mapContextMenu;
        private XNAContextMenuItem toggleFavoriteItem;

        protected XNAClientStateButton<SortDirection> btnMapSortAlphabetically;

        protected XNASuggestionTextBox tbMapSearch;
        protected XNAContextMenu searchContextMenu;
        private XNAContextMenuItem searchCurrentModeItem;
        private XNAContextMenuItem searchAllModesItem;
        private bool searchAllGameModes = false;

        protected List<PlayerInfo> Players = new List<PlayerInfo>();
        protected List<PlayerInfo> AIPlayers = new List<PlayerInfo>();

        protected virtual PlayerInfo FindLocalPlayer() => Players.Find(p => p.Name == ProgramConstants.PLAYERNAME);

        protected bool PlayerUpdatingInProgress { get; set; }

        protected Texture2D[] RankTextures;

        /// <summary>
        /// The seed used for randomizing player options.
        /// </summary>
        protected int RandomSeed { get; set; }

        /// <summary>
        /// An unique identifier for this game.
        /// </summary>
        protected int UniqueGameID { get; set; }
        protected int SideCount { get; private set; }
        protected int RandomSelectorCount { get; private set; } = 1;
        protected int PreviousSelectedDifficulty { get; set; }

        /// <summary>
        /// The maximum number of players allowed in this lobby.
        /// </summary>
        protected virtual int MaxPlayerCount => MAX_PLAYER_COUNT;

        protected List<int[]> RandomSelectors = new List<int[]>();

        private readonly bool isMultiplayer = false;

        private MatchStatistics matchStatistics;

        private bool gameProcessExitQueued;

        private bool disableGameOptionUpdateBroadcast = false;

        protected EventHandler<MultiplayerNameRightClickedEventArgs> MultiplayerNameRightClicked;

        /// <summary>
        /// If set, the client will remove all starting waypoints from the map
        /// before launching it.
        /// </summary>
        protected bool RemoveStartingLocations { get; set; } = false;
        protected IniFile GameOptionsIni { get; private set; }

        protected XNAClientButton btnSaveLoadGameOptions { get; set; }

        private XNAContextMenu loadSaveGameOptionsMenu { get; set; }

        private LoadOrSaveGameOptionPresetWindow loadOrSaveGameOptionPresetWindow;

        /// <summary>Whether the game option preset window is open over the lobby.</summary>
        public bool HasDialogOpen => loadOrSaveGameOptionPresetWindow?.Enabled == true;

        public override void Initialize()
        {
            Name = _iniSectionName;
            //if (WindowManager.RenderResolutionY < 800)
            //    ClientRectangle = new Rectangle(0, 0, WindowManager.RenderResolutionX, WindowManager.RenderResolutionY);
            //else
            ClientRectangle = new Rectangle(0, 0, WindowManager.RenderResolutionX - 60, WindowManager.RenderResolutionY - 32);
            WindowManager.CenterControlOnScreen(this);
            BackgroundTexture = AssetLoader.LoadTexture("gamelobbybg.png");

            RankTextures = new Texture2D[4]
            {
                AssetLoader.LoadTexture("rankNone.png"),
                AssetLoader.LoadTexture("rankEasy.png"),
                AssetLoader.LoadTexture("rankNormal.png"),
                AssetLoader.LoadTexture("rankHard.png")
            };

            MPColors = MultiplayerColor.LoadColors();

            GameOptionsIni = new IniFile(SafePath.CombineFilePath(ProgramConstants.GetBaseResourcePath(), ClientConfiguration.GAME_OPTIONS));

            base.Initialize();

            try
            {
                PlayerOptionsPanel = FindChild<XNAPanel>(nameof(PlayerOptionsPanel));
            }
            catch (Exception ex)
            {
                throw new Exception(string.Format(("It seems the client configuration was not migrated to accommodate " +
                                                   "for the 'Tiberian Sun Client v6 Changes'.\n\n" +
                                                   "Please refer to documentation of the client {0} for more details. This link can also be found in the log file.\n\n" +
                                                   "Error message: {1}").L10N("Client:Main:NotMigratedClientException"),
                                                   "https://github.com/CnCNet/xna-cncnet-client/",
                                                   ex.Message));
            }

            btnLeaveGame = FindChild<XNAClientButton>(nameof(btnLeaveGame));
            btnLeaveGame.LeftClick += BtnLeaveGame_LeftClick;

            btnLaunchGame = FindChild<GameLaunchButton>(nameof(btnLaunchGame));
            btnLaunchGame.LeftClick += BtnLaunchGame_LeftClick;
            btnLaunchGame.InitStarDisplay(RankTextures);

            MapPreviewBox = FindChild<MapPreviewBox>("MapPreviewBox");
            MapPreviewBox.SetFields(Players, AIPlayers, MPColors, GameOptionsIni.GetStringValue("General", "Sides", String.Empty).Split(','), GameOptionsIni);
            MapPreviewBox.ToggleFavorite += MapPreviewBox_ToggleFavorite;

            lblMapName = FindChild<XNALabel>(nameof(lblMapName));
            lblMapAuthor = FindChild<XNALabel>(nameof(lblMapAuthor));
            lblGameMode = FindChild<XNALabel>(nameof(lblGameMode));
            lblMapSize = FindChild<XNALabel>(nameof(lblMapSize));

            lbGameModeMapList = FindChild<XNAMultiColumnListBox>("lbMapList"); // lbMapList for backwards compatibility
            lbGameModeMapList.SelectedIndexChanged += LbGameModeMapList_SelectedIndexChanged;
            lbGameModeMapList.RightClick += LbGameModeMapList_RightClick;
            lbGameModeMapList.AllowKeyboardInput = true; //!isMultiplayer

            mapListTooltip = new(WindowManager, masterControl: lbGameModeMapList);
            mapListTooltip.FollowCursor = true;
            lbGameModeMapList.HoveredIndexChanged += LbGameModeMapList_HoveredIndexChanged;

            mapContextMenu = new XNAContextMenu(WindowManager);
            mapContextMenu.Name = nameof(mapContextMenu);
            mapContextMenu.Width = 192; // TODO autosizing

            mapContextMenu.AddItem("Favorite".L10N("Client:Main:Favorite"),
                selectAction: ToggleFavoriteMap);
            toggleFavoriteItem = mapContextMenu.Items.First();

            mapContextMenu.AddItem("Copy Map Name".L10N("Client:Main:CopyMapName"),
                selectAction: CopyMapNameToClipboard);
            mapContextMenu.AddItem("Copy Original Name".L10N("Client:Main:CopyOriginalMapName"),
                selectAction: CopyOriginalMapNameToClipboard,
                visibilityChecker: () => Map?.UntranslatedName != Map?.Name);
            mapContextMenu.AddItem("Delete Map".L10N("Client:Main:DeleteMap"),
                selectAction: DeleteMapConfirmation,
                visibilityChecker: CanDeleteMap);
            mapContextMenu.AddItem("Show in Folder".L10N("Client:Main:ShowInFolder"),
                selectAction: ShowInFolder);

            AddChild(mapContextMenu);

            XNAPanel rankHeader = new XNAPanel(WindowManager);
            rankHeader.BackgroundTexture = AssetLoader.LoadTexture("rank.png");
            rankHeader.PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.CENTERED; // don't stretch with HeaderHeight
            rankHeader.ClientRectangle = new Rectangle(0, 0, rankHeader.BackgroundTexture.Width,
                19);

            XNAListBox rankListBox = new XNAListBox(WindowManager);
            rankListBox.TextBorderDistance = 2;

            lbGameModeMapList.AddColumn(rankHeader, rankListBox);
            lbGameModeMapList.AddColumn("MAP NAME".L10N("Client:Main:MapNameHeader"), lbGameModeMapList.Width - RankTextures[1].Width - 3);

            ddGameModeMapFilter = FindChild<XNAClientDropDown>("ddGameMode"); // ddGameMode for backwards compatibility
            ddGameModeMapFilter.SelectedIndexChanged += DdGameModeMapFilter_SelectedIndexChanged;

            ddGameModeMapFilter.AddItem(CreateGameFilterItem(FavoriteMapsLabel, new GameModeMapFilter(GetFavoriteGameModeMaps)));
            foreach (GameMode gm in GameModeMaps.GameModes)
                ddGameModeMapFilter.AddItem(CreateGameFilterItem(gm.UIName, new GameModeMapFilter(GetGameModeMaps(gm))));

            lblGameModeSelect = FindChild<XNALabel>(nameof(lblGameModeSelect));

            ddDifficulty = FindChild<XNAClientDropDown>(nameof(ddDifficulty), optional: true);
            lblDifficulty = FindChild<XNALabel>(nameof(lblDifficulty), optional: true);

            if (ddDifficulty != null)
            {
                // Hardcode difficulty items just in case someone tries something stupid.
                ddDifficulty.Items.Clear();

                foreach (string difficultyName in ProgramConstants.DIFFICULTY_NAMES)
                    ddDifficulty.AddItem(difficultyName);

                ddDifficulty.SelectedIndex = -1;
                ddDifficulty.SelectedIndexChanged += DdDifficulty_SelectedIndexChanged;
            }

            InitBtnMapSort();

            tbMapSearch = FindChild<XNASuggestionTextBox>(nameof(tbMapSearch));
            tbMapSearch.InputReceived += TbMapSearch_InputReceived;
            tbMapSearch.RightClick += TbMapSearch_RightClick;

            searchContextMenu = new XNAContextMenu(WindowManager);
            searchContextMenu.Name = nameof(searchContextMenu);
            searchContextMenu.Width = 150;

            searchCurrentModeItem = new XNAContextMenuItem()
            {
                Text = "Search current mode".L10N("Client:Main:SearchCurrentMode"),
                SelectAction = () => SetSearchAllGameModes(false),
                HintTextGenerator = () => !searchAllGameModes ? "< " : null
            };
            searchContextMenu.AddItem(searchCurrentModeItem);

            searchAllModesItem = new XNAContextMenuItem()
            {
                Text = "Search all modes".L10N("Client:Main:SearchAllModes"),
                SelectAction = () => SetSearchAllGameModes(true),
                HintTextGenerator = () => searchAllGameModes ? "< " : null
            };
            searchContextMenu.AddItem(searchAllModesItem);
            searchAllGameModes = UserINISettings.Instance.SearchAllGameModes.Value;

            AddChild(searchContextMenu);


            btnPickRandomMap = FindChild<XNAClientButton>(nameof(btnPickRandomMap));
            btnPickRandomMap.LeftClick += BtnPickRandomMap_LeftClick;

            InitializePlayerAIQuickOptionsPanel();
            InitializePlayerNameOptionsPanel();

            CheckBoxes.ForEach(chk => chk.CheckedChanged += ChkBox_CheckedChanged);
            DropDowns.ForEach(dd =>
            {
                dd.SelectedIndexChanged += Dropdown_SelectedIndexChanged;
                dd.CustomValueChanged += Dropdown_CustomValueChanged;
            });
            TrackBars.ForEach(tb => tb.ValueChanged += TrackBar_ValueChanged);
            TextBoxes.ForEach(tb => tb.TextChanged += TextBox_TextChanged);

            InitializeGameOptionPresetUI();
        }

        /// <summary>
        /// Until the GUICreator can handle typed classes, this must remain manually done.
        /// </summary>
        private void InitBtnMapSort()
        {
            btnMapSortAlphabetically = new XNAClientStateButton<SortDirection>(WindowManager, new Dictionary<SortDirection, Texture2D>()
            {
                { SortDirection.None, AssetLoader.LoadTexture("sortAlphaNone.png") },
                { SortDirection.Asc, AssetLoader.LoadTexture("sortAlphaAsc.png") },
                { SortDirection.Desc, AssetLoader.LoadTexture("sortAlphaDesc.png") },
            });
            btnMapSortAlphabetically.Name = nameof(btnMapSortAlphabetically);
            btnMapSortAlphabetically.ClientRectangle = new Rectangle(
                ddGameModeMapFilter.X + -ddGameModeMapFilter.Height - 4, ddGameModeMapFilter.Y,
                ddGameModeMapFilter.Height, ddGameModeMapFilter.Height
            );
            btnMapSortAlphabetically.LeftClick += BtnMapSortAlphabetically_LeftClick;
            btnMapSortAlphabetically.SetToolTipText("Sort Maps Alphabetically".L10N("Client:Main:MapSortAlphabeticallyToolTip"));
            RefreshMapSortAlphabeticallyBtn();
            AddChild(btnMapSortAlphabetically);

            // Allow repositioning / disabling in INI.
            ReadINIForControl(btnMapSortAlphabetically);

            MapLoader.MapChanged += MapLoader_MapChanged;
        }

        private void InitializePlayerAIQuickOptionsPanel()
        {
            btnPlayerAIQuickOptionsOpen = FindChild<XNAClientButton>(nameof(btnPlayerAIQuickOptionsOpen), optional: true);

            if (btnPlayerAIQuickOptionsOpen != null)
            {
                // The lobby INI can always configure the panel and its children.
                // Child controls are read from prefixed sections, so they work
                // both with and without independent panel INI files.
                PlayerAIQuickOptionsPanel = FindChild<PlayerAIQuickOptionsPanel>(nameof(PlayerAIQuickOptionsPanel));
                ApplyPanelINIFromLobby(PlayerAIQuickOptionsPanel);

                // Build the side dropdown items (Don't Set, Random, custom random selectors, concrete sides).
                // This must be done before LoadDefaults so the SelectedIndex maps to the correct item.
                string[] sides = ClientConfiguration.Instance.Sides.Split(',').ToArray();
                SideCount = sides.Length;
                List<string> selectorNames = new();
                RandomSelectors.Clear();
                GetRandomSelectors(selectorNames, RandomSelectors);
                RandomSelectorCount = RandomSelectors.Count + 1;
                if (MapPreviewBox != null)
                    MapPreviewBox.RandomSelectorCount = RandomSelectorCount;
                PlayerAIQuickOptionsPanel.SetSideItems(sides, selectorNames);

                PlayerAIQuickOptionsPanel.SetMPColors(MPColors);
                PlayerAIQuickOptionsPanel.LoadDefaults(GameOptionsIni);
                PlayerAIQuickOptionsPanel.UpdateFormatPainterPlayerCount(AIPlayers.Count);
                PlayerAIQuickOptionsPanel.Disable();

                PlayerAIQuickOptionsPanel.AddAIRequested += BtnAddAIQuick_LeftClick;
                PlayerAIQuickOptionsPanel.RemoveAIRequested += BtnRemoveAIQuick_LeftClick;
                PlayerAIQuickOptionsPanel.FillAllAIRequested += BtnAIQuickFillAll_LeftClick;
                PlayerAIQuickOptionsPanel.RemoveAllAIRequested += BtnAIQuickRemoveAll_LeftClick;
                PlayerAIQuickOptionsPanel.OptionsChanged += PlayerAIQuickOptions_OptionsChanged;
                PlayerAIQuickOptionsPanel.FormatPainterApplyRequested += PlayerAIQuickOptionsPanel_FormatPainterApplyRequested;
                PlayerAIQuickOptionsPanel.ResetRequested += PlayerAIQuickOptionsPanel_ResetRequested;

                btnPlayerAIQuickOptionsOpen.LeftClick += BtnPlayerAIQuickOptions_LeftClick;
            }
        }

        /// <summary>
        /// Applies the lobby INI configuration to a player options panel
        /// regardless of the UseIndependentPlayerPanelINIs setting. The panel's
        /// own INI file (when enabled) provides the base configuration, and the
        /// lobby INI can still override it. The panel section is read by the
        /// panel's name; the child controls are read from sections prefixed by
        /// the panel name, for example [PlayerNameOptionsPanel_btnClose], so
        /// that they cannot collide with same-named controls of the lobby.
        /// </summary>
        private void ApplyPanelINIFromLobby(XNAControl panel)
        {
            ReadINIForControl(panel);

            foreach (XNAControl child in panel.Children)
                ReadINIForControl(child, $"{panel.Name}_{child.Name}");
        }

        protected void BtnPlayerAIQuickOptions_LeftClick(object sender, EventArgs e)
        {
            if (PlayerAIQuickOptionsPanel.Enabled)
                PlayerAIQuickOptionsPanel.Disable();
            else
                PlayerAIQuickOptionsPanel.Enable();
        }

        private void InitializePlayerNameOptionsPanel()
        {
            btnPlayerNameOptionsOpen = FindChild<XNAClientButton>(nameof(btnPlayerNameOptionsOpen), optional: true);

            if (btnPlayerNameOptionsOpen != null)
            {
                PlayerNameOptionsPanel = FindChild<PlayerNameOptionsPanel>(nameof(PlayerNameOptionsPanel));
                if (PlayerNameOptionsPanel == null)
                {
                    PlayerNameOptionsPanel = new PlayerNameOptionsPanel(WindowManager);
                    PlayerNameOptionsPanel.Name = nameof(PlayerNameOptionsPanel);
                    AddChild(PlayerNameOptionsPanel);

                    // Initialize() (called by AddChild) sets the panel size and reads
                    // PlayerNameOptionsPanel.ini; only apply the default position when
                    // the INI did not define one.
                    if (PlayerNameOptionsPanel.X == 0 && PlayerNameOptionsPanel.Y == 0)
                    {
                        PlayerNameOptionsPanel.X = PlayerOptionsPanel.ClientRectangle.Right - PlayerNameOptionsPanel.Width;
                        PlayerNameOptionsPanel.Y = PlayerOptionsPanel.ClientRectangle.Y;
                    }
                }

                // The lobby INI can always configure the panel and its children.
                ApplyPanelINIFromLobby(PlayerNameOptionsPanel);

                PlayerNameOptionsPanel.LoadDefaults(GameOptionsIni);
                PlayerNameOptionsPanel.Disable();

                PlayerNameOptionsPanel.OptionsChanged += PlayerNameOptions_OptionsChanged;
                PlayerNameOptionsPanel.SameNameDetected += PlayerNameOptionsPanel_SameNameDetected;
                btnPlayerNameOptionsOpen.LeftClick += BtnPlayerNameOptions_LeftClick;
            }
        }

        protected void BtnPlayerNameOptions_LeftClick(object sender, EventArgs e)
        {
            if (PlayerNameOptionsPanel.Enabled)
                PlayerNameOptionsPanel.Disable();
            else
                PlayerNameOptionsPanel.Enable();
        }

        protected virtual void PlayerNameOptions_OptionsChanged(object sender, EventArgs e)
        {
            BroadcastPlayerNameOptions();
        }

        private void PlayerNameOptionsPanel_SameNameDetected(object sender, List<string> duplicateNames)
        {
            AddNotice(string.Format("Duplicate player names detected: {0}. Multiplayer game may not work properly.".L10N("Client:Main:DuplicatePlayerNameWarning"), string.Join(", ", duplicateNames)), Color.Yellow);
        }

        protected virtual void BroadcastPlayerNameOptions() { }

        protected virtual void BroadcastPlayerOptions() { }

        protected virtual bool IsHostSender(string sender) => false;

        protected void ApplyPlayerNameOptions(string sender, string message)
        {
            if (PlayerNameOptionsPanel == null)
                return;

            bool isHostSender = IsHostSender(sender);
            bool wasAllowCustomNames = PlayerNameOptionsPanel.AllowCustomNames;
            bool isFirstHostMessage = isHostSender && !PlayerNameOptionsPanel.HasReceivedHostState;

            PlayerNameOptionsPanel.ApplyMessage(sender, isHostSender, message);

            // Notify non-host players when host toggles Allow Custom Names
            if (isHostSender && wasAllowCustomNames != PlayerNameOptionsPanel.AllowCustomNames)
            {
                AddNotice(PlayerNameOptionsPanel.AllowCustomNames
                    ? "The game host has enabled custom names.".L10N("Client:Main:HostEnabledCustomNames")
                    : "The game host has disabled custom names.".L10N("Client:Main:HostDisabledCustomNames"));
            }
            else if (isFirstHostMessage)
            {
                // On first join sync, notify the room member of the current master switch state
                AddNotice(PlayerNameOptionsPanel.AllowCustomNames
                    ? "The game host has enabled custom names.".L10N("Client:Main:HostEnabledCustomNames")
                    : "The game host has not enabled custom names.".L10N("Client:Main:HostNotEnabledCustomNames"));
            }

            PlayerNameOptionsPanel.UpdateLobbyName();
            var playerNames = Players.ConvertAll(p => p.Name);
            PlayerNameOptionsPanel.UpdateOtherPlayers(playerNames);
        }

        private void BtnAddAIQuick_LeftClick(object sender, EventArgs e)
        {
            if (!AllowPlayerOptionsChange())
                return;

            if (Players.Count + AIPlayers.Count >= MaxPlayerCount)
                return;

            AddAIPlayer();
        }

        private void BtnRemoveAIQuick_LeftClick(object sender, EventArgs e)
        {
            if (!AllowPlayerOptionsChange())
                return;

            if (AIPlayers.Count == 0)
                return;

            RemoveAIPlayer();
        }

        private void BtnAIQuickFillAll_LeftClick(object sender, EventArgs e)
        {
            if (!AllowPlayerOptionsChange())
                return;

            FillRemainingSlotsWithAI();
        }

        private void BtnAIQuickRemoveAll_LeftClick(object sender, EventArgs e)
        {
            if (!AllowPlayerOptionsChange())
                return;

            AIPlayers.Clear();
            UpdateFormatPainterPlayerCount();
            CopyPlayerDataToUI();
            BroadcastPlayerOptions();
        }

        private void AddAIPlayer()
        {
            AddAIPlayerInternal();
            UpdateFormatPainterPlayerCount();
            CopyPlayerDataToUI();
            BroadcastPlayerOptions();
        }

        private void AddAIPlayerInternal()
        {
            string[] aiNames = ProgramConstants.AI_PLAYER_NAMES.ToArray();
            int aiNameIndex = AIPlayers.Count % aiNames.Length;
            string aiName = aiNames[aiNameIndex];

            // Logical values: -1 means "Don't Set" (skip forcing this property); 0+ = real option index.
            int difficultyLevel = PlayerAIQuickOptionsPanel?.AIDifficultyLevel ?? 2;
            int sideIndex = PlayerAIQuickOptionsPanel?.AISideIndex ?? 0;
            int colorIndex = PlayerAIQuickOptionsPanel?.AIColorIndex ?? 0;
            int teamId = PlayerAIQuickOptionsPanel?.AITeamId ?? 0;

            // Apply per-AI randomization when the corresponding checkbox is checked.
            // Random must skip the leading "Don't Set" (logical -1) entry. For Side and Color, the
            // "Random" entry (logical 0) is also skipped because picking it would duplicate the
            // effect of the Random checkbox itself. Difficulty and Team have no "Random" entry,
            // so only "Don't Set" is skipped.
            if (PlayerAIQuickOptionsPanel != null)
            {
                // Difficulty dropdown layout: [Don't Set, Easy, Medium, Hard] → logical values [-1, 0, 1, 2]
                if (PlayerAIQuickOptionsPanel.RandomAIDifficulty && PlayerAIQuickOptionsPanel.DifficultyItemCount > 1)
                    difficultyLevel = random.Next(0, PlayerAIQuickOptionsPanel.DifficultyItemCount - 1);

                // Side dropdown layout: [Don't Set, Random, selectors..., sides...] → logical values [-1, 0, 1, ...]
                if (PlayerAIQuickOptionsPanel.RandomAISide)
                {
                    var sideIndices = PlayerAIQuickOptionsPanel.GetSideRandomIndices();
                    if (sideIndices.Count > 0)
                        sideIndex = sideIndices[random.Next(sideIndices.Count)] - 1;
                }

                // Color dropdown layout: [Don't Set, Random, color1, ...] → logical values [-1, 0, 1, ...]
                if (PlayerAIQuickOptionsPanel.RandomAIColor)
                {
                    var colorIndices = PlayerAIQuickOptionsPanel.GetColorRandomIndices();
                    if (colorIndices.Count > 0)
                        colorIndex = colorIndices[random.Next(colorIndices.Count)] - 1;
                }

                // Team dropdown layout: [Don't Set, -, A, B, ...] → logical values [-1, 0, 1, ...]
                if (PlayerAIQuickOptionsPanel.RandomAITeam && PlayerAIQuickOptionsPanel.TeamItemCount > 1)
                    teamId = random.Next(0, PlayerAIQuickOptionsPanel.TeamItemCount - 1);
            }

            int startingLocation = 0;
            bool autoAssignAIStarts = PlayerAIQuickOptionsPanel?.AutoAssignAIStarts ?? false;
            if (autoAssignAIStarts && GameModeMap != null)
            {
                var usedLocations = new HashSet<int>();
                foreach (PlayerInfo p in Players)
                    usedLocations.Add(p.StartingLocation);
                foreach (PlayerInfo ai in AIPlayers)
                    usedLocations.Add(ai.StartingLocation);

                foreach (int loc in GameModeMap.AllowedStartingLocations)
                {
                    if (!usedLocations.Contains(loc))
                    {
                        startingLocation = loc;
                        break;
                    }
                }
            }

            PlayerInfo aiPlayer = new PlayerInfo
            {
                Name = aiName,
                IsAI = true,
                StartingLocation = startingLocation,
                Index = Players.Count + AIPlayers.Count,
                // Keep the default SideId at 0 (Random). "Don't Set" in the AI quick
                // options means we do not force a side; the PlayerInfo default is used.
                SideId = 0
            };

            // Only apply properties that are not "Don't Set" (-1); leave the rest unchanged.
            if (difficultyLevel >= 0)
                aiPlayer.AILevel = difficultyLevel;
            if (sideIndex >= 0)
                aiPlayer.SideId = sideIndex;
            if (colorIndex >= 0)
                aiPlayer.ColorId = colorIndex;
            if (teamId >= 0)
                aiPlayer.TeamId = teamId;

            AIPlayers.Add(aiPlayer);
        }

        private void RemoveAIPlayer()
        {
            if (AIPlayers.Count > 0)
            {
                AIPlayers.RemoveAt(AIPlayers.Count - 1);
                UpdateFormatPainterPlayerCount();
                CopyPlayerDataToUI();
                BroadcastPlayerOptions();
            }
        }

        private void FillRemainingSlotsWithAI()
        {
            int remainingSlots = MaxPlayerCount - Players.Count - AIPlayers.Count;
            if (remainingSlots <= 0)
                return;

            for (int i = 0; i < remainingSlots; i++)
            {
                AddAIPlayerInternal();
            }

            UpdateFormatPainterPlayerCount();
            CopyPlayerDataToUI();
            BroadcastPlayerOptions();
        }

        private void InitializeGameOptionPresetUI()
        {
            btnSaveLoadGameOptions = FindChild<XNAClientButton>(nameof(btnSaveLoadGameOptions), optional: true);

            if (btnSaveLoadGameOptions != null)
            {
                loadOrSaveGameOptionPresetWindow = new LoadOrSaveGameOptionPresetWindow(WindowManager);
                loadOrSaveGameOptionPresetWindow.Name = nameof(loadOrSaveGameOptionPresetWindow);
                loadOrSaveGameOptionPresetWindow.PresetLoaded += (sender, s) => HandleGameOptionPresetLoadCommand(s);
                loadOrSaveGameOptionPresetWindow.PresetSaved += (sender, s) => HandleGameOptionPresetSaveCommand(s);
                loadOrSaveGameOptionPresetWindow.Disable();
                var loadConfigMenuItem = new XNAContextMenuItem()
                {
                    Text = "Load".L10N("Client:Main:ButtonLoad"),
                    SelectAction = () => loadOrSaveGameOptionPresetWindow.Show(true)
                };
                var saveConfigMenuItem = new XNAContextMenuItem()
                {
                    Text = "Save".L10N("Client:Main:ButtonSave"),
                    SelectAction = () => loadOrSaveGameOptionPresetWindow.Show(false)
                };

                loadSaveGameOptionsMenu = new XNAContextMenu(WindowManager);
                loadSaveGameOptionsMenu.Name = nameof(loadSaveGameOptionsMenu);
                loadSaveGameOptionsMenu.ClientRectangle = new Rectangle(0, 0, 75, 0);
                loadSaveGameOptionsMenu.Items.Add(loadConfigMenuItem);
                loadSaveGameOptionsMenu.Items.Add(saveConfigMenuItem);

                btnSaveLoadGameOptions.LeftClick += (sender, args) =>
                    loadSaveGameOptionsMenu.Open(GetCursorPoint());

                AddChild(loadSaveGameOptionsMenu);
                AddChild(loadOrSaveGameOptionPresetWindow);
            }
        }

        private void BtnMapSortAlphabetically_LeftClick(object sender, EventArgs e)
        {
            UserINISettings.Instance.MapSortState.Value = (int)btnMapSortAlphabetically.GetState();

            RefreshMapSortAlphabeticallyBtn();
            UserINISettings.Instance.SaveSettings();
            ListMaps();
        }

        private void RefreshMapSortAlphabeticallyBtn()
        {
            if (Enum.IsDefined(typeof(SortDirection), UserINISettings.Instance.MapSortState.Value))
                btnMapSortAlphabetically.SetState((SortDirection)UserINISettings.Instance.MapSortState.Value);
        }

        private void MapLoader_MapChanged(object sender, MapChangedEventArgs e)
        {
            WindowManager.AddCallback(() =>
            {
                switch (e.ChangeType)
                {
                    case MapChangeType.Added:
                        HandleMapAdded(e.Map);
                        break;
                    case MapChangeType.Updated:
                        HandleMapUpdated(e.Map, e.PreviousMapSHA1);
                        break;
                    case MapChangeType.Removed:
                        HandleMapRemoved(e.Map);
                        break;
                }
            }, null);
        }

        protected virtual void HandleMapAdded(Map addedMap)
        {
            RefreshGameModeFilter();

            if (ShouldShowMapInCurrentFilter(addedMap))
                ListMaps();
        }

        protected virtual void HandleMapUpdated(Map updatedMap, string previousSHA1)
        {
            // If the currently selected map was updated, refresh the UI
            if (Map != null && (Map.SHA1 == previousSHA1 || Map.SHA1 == updatedMap.SHA1))
            {
                // Find the new GameModeMap for the updated map
                var updatedGameModeMap = GameModeMaps
                    .FirstOrDefault(gmm => gmm.Map.SHA1 == updatedMap.SHA1);

                if (updatedGameModeMap != null)
                    ChangeMap(updatedGameModeMap);
            }

            RefreshGameModeFilter();
            ListMaps();
        }

        private void HandleMapRemoved(Map removedMap)
        {
            // If the currently selected map was removed, select a different one
            if (Map != null && Map.SHA1 == removedMap.SHA1)
            {
                var currentGameModeName = GameMode?.Name;
                var availableMaps = GameModeMaps
                    .Where(gmm => gmm.GameMode.Name == currentGameModeName)
                    .ToList();
                if (availableMaps.Any())
                {
                    ChangeMap(availableMaps.First());
                }
                else
                {
                    // No maps available for current game mode, change to a different one
                    var firstAvailableGameModeMap = GameModeMaps.FirstOrDefault();
                    if (firstAvailableGameModeMap != null)
                    {
                        ChangeMap(firstAvailableGameModeMap);
                        RefreshMapSelectionUI();
                    }
                }
            }

            RefreshGameModeFilter();
            ListMaps();
        }

        private bool ShouldShowMapInCurrentFilter(Map map)
        {
            if (map?.GameModes == null || gameModeMapFilter == null)
                return false;

            return map.GameModes.Any(gameModeName =>
            {
                var gameMode = MapLoader.GameModes.FirstOrDefault(gm => gm.Name == gameModeName);
                if (gameMode == null) return false;

                return gameModeMapFilter.GetGameModeMaps().Any(gmm =>
                    gmm.GameMode.Name == gameMode.Name && gmm.Map.SHA1 == map.SHA1);
            });
        }

        private static XNADropDownItem CreateGameFilterItem(string text, GameModeMapFilter filter)
        {
            return new XNADropDownItem
            {
                Text = text,
                Tag = filter
            };
        }

        protected bool IsFavoriteMapsSelected() => ddGameModeMapFilter.SelectedItem?.Text == FavoriteMapsLabel;

        private List<GameModeMap> GetFavoriteGameModeMaps() =>
            GameModeMaps.Where(gmm => gmm.IsFavorite).ToList();

        private Func<List<GameModeMap>> GetGameModeMaps(GameMode gm) => () =>
            GameModeMaps.Where(gmm => gmm.GameMode.Name == gm.Name).ToList();

        private void RefreshBtnPlayerExtraOptionsOpenTexture()
        {
            if (btnPlayerExtraOptionsOpen != null)
            {
                var textureName = GetPlayerExtraOptions().IsDefault() ? "optionsButton.png" : "optionsButtonActive.png";
                var hoverTextureName = GetPlayerExtraOptions().IsDefault() ? "optionsButton_c.png" : "optionsButtonActive_c.png";
                var hoverTexture = AssetLoader.AssetExists(hoverTextureName) ? AssetLoader.LoadTexture(hoverTextureName) : null;
                btnPlayerExtraOptionsOpen.IdleTexture = AssetLoader.LoadTexture(textureName);
                btnPlayerExtraOptionsOpen.HoverTexture = hoverTexture;
            }
        }

        protected void HandleGameOptionPresetSaveCommand(GameOptionPresetEventArgs e) => HandleGameOptionPresetSaveCommand(e.PresetName);

        protected void HandleGameOptionPresetSaveCommand(string presetName)
        {
            string error = AddGameOptionPreset(presetName);
            if (!string.IsNullOrEmpty(error))
                AddNotice(error);
        }

        protected void HandleGameOptionPresetLoadCommand(GameOptionPresetEventArgs e) => HandleGameOptionPresetLoadCommand(e.PresetName);

        protected void HandleGameOptionPresetLoadCommand(string presetName)
        {
            if (LoadGameOptionPreset(presetName))
                AddNotice("Game option preset loaded succesfully.".L10N("Client:Main:PresetLoaded"));
            else
                AddNotice(string.Format("Preset {0} not found!".L10N("Client:Main:PresetNotFound"), presetName));
        }

        protected void AddNotice(string message) => AddNotice(message, Color.White);

        protected abstract void AddNotice(string message, Color color);

        private void BtnPickRandomMap_LeftClick(object sender, EventArgs e) => PickRandomMap();

        private void TbMapSearch_InputReceived(object sender, EventArgs e) => ListMaps();

        private void TbMapSearch_RightClick(object sender, EventArgs e) => searchContextMenu.Open(GetCursorPoint());

        private void SetSearchAllGameModes(bool value)
        {
            searchAllGameModes = value;
            UserINISettings.Instance.SearchAllGameModes.Value = value;
            UserINISettings.Instance.SaveSettings();
            ListMaps();
        }

        private void Dropdown_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (disableGameOptionUpdateBroadcast)
                return;

            var dd = (GameLobbyDropDown)sender;
            dd.HostSelectedIndex = dd.SelectedIndex;
            OnGameOptionChanged();
        }

        private void Dropdown_CustomValueChanged(object sender, EventArgs e)
        {
            if (disableGameOptionUpdateBroadcast)
                return;

            var dd = (GameLobbyDropDown)sender;
            dd.HostCustomValue = dd.CustomValue;
            dd.HostUseCustomValue = dd.UseCustomValue;
            OnGameOptionChanged();
            BroadcastDropDownCustomValues();
        }

        protected virtual void BroadcastDropDownCustomValues() { }

        private void ChkBox_CheckedChanged(object sender, EventArgs e)
        {
            if (disableGameOptionUpdateBroadcast)
                return;

            var checkBox = (GameLobbyCheckBox)sender;
            checkBox.HostChecked = checkBox.Checked;
            OnGameOptionChanged();
        }

        private void TrackBar_ValueChanged(object sender, EventArgs e)
        {
            if (disableGameOptionUpdateBroadcast)
                return;

            var trackBar = (GameLobbyTrackbar)sender;
            trackBar.HostValue = trackBar.Value;
            OnGameOptionChanged();
        }

        private void TextBox_TextChanged(object sender, EventArgs e)
        {
            if (disableGameOptionUpdateBroadcast)
                return;

            var textBox = (GameLobbyTextBox)sender;
            textBox.HostText = textBox.Text;
            OnGameOptionChanged();
        }

        protected virtual void OnGameOptionChanged()
        {
            CheckDisallowedSides();
            CheckDisallowedColors();
            CopyPlayerDataToUI();

            btnLaunchGame.SetRank(GetRank());
        }

        protected void DdGameModeMapFilter_SelectedIndexChanged(object sender, EventArgs e)
        {
            gameModeMapFilter = ddGameModeMapFilter.SelectedItem.Tag as GameModeMapFilter;

            tbMapSearch.Text = string.Empty;
            tbMapSearch.OnSelectedChanged();

            ListMaps();

            if (lbGameModeMapList.SelectedIndex == -1)
            {
                lbGameModeMapList.SelectedIndex = 0; // Select default GameModeMap
                UpdateDifficultyDropdown();
            }
            else
            {
                ChangeMap(GameModeMap);
            }
        }

        protected void DdDifficulty_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (ddDifficulty.SelectedIndex >= 0)
                PreviousSelectedDifficulty = ddDifficulty.SelectedIndex;

            OnGameOptionChanged();
            SetMapLabels();
        }

        protected void BtnPlayerExtraOptions_LeftClick(object sender, EventArgs e)
        {
            if (PlayerExtraOptionsPanel.Enabled)
                PlayerExtraOptionsPanel.Disable();
            else
                PlayerExtraOptionsPanel.Enable();
        }

        protected virtual void ApplyPlayerExtraOptions(string sender, string message)
        {
            PlayerExtraOptions playerExtraOptions;
            try
            {
                playerExtraOptions = PlayerExtraOptions.FromMessage(message);
            }
            catch (Exception ex)
            {
                Logger.Log($"Ignoring invalid player extra options from {sender ?? "the host"}: {ex.Message}");
                return;
            }

            if (PlayerExtraOptionsPanel != null)
            {
                if (playerExtraOptions.IsForceRandomSides != PlayerExtraOptionsPanel.ForcedRandomSides)
                    AddPlayerExtraOptionForcedNotice(playerExtraOptions.IsForceRandomSides, "side selection".L10N("Client:Main:SideAsANoun"));

                if (playerExtraOptions.IsForceRandomColors != PlayerExtraOptionsPanel.ForcedRandomColors)
                    AddPlayerExtraOptionForcedNotice(playerExtraOptions.IsForceRandomColors, "color selection".L10N("Client:Main:ColorAsANoun"));

                if (playerExtraOptions.IsForceRandomStarts != PlayerExtraOptionsPanel.ForcedRandomStarts)
                    AddPlayerExtraOptionForcedNotice(playerExtraOptions.IsForceRandomStarts, "start selection".L10N("Client:Main:StartPositionAsANoun"));

                if (playerExtraOptions.IsForceNoTeams != PlayerExtraOptionsPanel.ForcedNoTeams)
                    AddPlayerExtraOptionForcedNotice(playerExtraOptions.IsForceNoTeams, "team selection".L10N("Client:Main:TeamAsANoun"));

                if (playerExtraOptions.IsUseTeamStartMappings != PlayerExtraOptionsPanel.UseTeamStartMappings)
                    AddPlayerExtraOptionForcedNotice(!playerExtraOptions.IsUseTeamStartMappings, "auto ally".L10N("Client:Main:AutoAllyAsANoun"));
            }

            SetPlayerExtraOptions(playerExtraOptions);
            UpdateMapPreviewBoxEnabledStatus();

            // Ensure non-host players immediately see forced options reflected
            // in the player option drop-downs after receiving host's settings.
            CopyPlayerDataToUI();
            RefreshBtnPlayerExtraOptionsOpenTexture();
        }

        private void AddPlayerExtraOptionForcedNotice(bool disabled, string type)
            => AddNotice(disabled ?
                string.Format("The game host has disabled {0}".L10N("Client:Main:HostDisableSection"), type) :
                string.Format("The game host has enabled {0}".L10N("Client:Main:HostEnableSection"), type));

        protected List<GameModeMap> GetSortedGameModeMaps()
        {
            var gameModeMaps = searchAllGameModes ? GameModeMaps.ToList() : gameModeMapFilter.GetGameModeMaps();

            // Only apply sort if the map list sort button is available.
            if (btnMapSortAlphabetically.Enabled && btnMapSortAlphabetically.Visible)
            {
                switch ((SortDirection)UserINISettings.Instance.MapSortState.Value)
                {
                    case SortDirection.Asc:
                        gameModeMaps = gameModeMaps.OrderBy(gmm => gmm.Map.Name).ToList();
                        break;
                    case SortDirection.Desc:
                        gameModeMaps = gameModeMaps.OrderByDescending(gmm => gmm.Map.Name).ToList();
                        break;
                }
            }

            return gameModeMaps;
        }

        protected void ListMaps()
        {
            lbGameModeMapList.SelectedIndexChanged -= LbGameModeMapList_SelectedIndexChanged;

            lbGameModeMapList.ClearItems();
            lbGameModeMapList.SetTopIndex(0);

            lbGameModeMapList.SelectedIndex = -1;

            int mapIndex = -1;

            var isFavoriteMapsSelected = IsFavoriteMapsSelected();
            var maps = GetSortedGameModeMaps();

            bool gameModeMapChanged = false;

            List<GameModeMap> filteredMaps;

            if (tbMapSearch.Text != tbMapSearch.Suggestion)
            {
                string search = tbMapSearch.Text.Trim();
                string[] searchWords = search.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                // Equals entire search string
                var exactMatches = maps.Where(gmm =>
                    gmm.Map.Name.Equals(search, StringComparison.CurrentCultureIgnoreCase) ||
                    gmm.Map.UntranslatedName.Equals(search, StringComparison.InvariantCultureIgnoreCase)).ToList();

                // Contains entire search string
                var substringMatches = maps.Except(exactMatches).Where(gmm =>
                    gmm.Map.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
                    gmm.Map.UntranslatedName.Contains(search, StringComparison.InvariantCultureIgnoreCase)).ToList();

                // Contains all search words. It matches with "AND" logic: Word1 AND Word2 AND Word3
                var multiWordMatches = maps.Except(exactMatches).Except(substringMatches).Where(gmm =>
                {
                    bool allInTranslated = searchWords.All(word =>
                        gmm.Map.Name.Contains(word, StringComparison.CurrentCultureIgnoreCase));

                    bool allInUntranslated = searchWords.All(word =>
                        gmm.Map.UntranslatedName.Contains(word, StringComparison.InvariantCultureIgnoreCase));

                    return allInTranslated || allInUntranslated;
                }).ToList();

                filteredMaps = [.. exactMatches, .. substringMatches, .. multiWordMatches];
            }
            else
            {
                filteredMaps = maps;
            }

            for (int i = 0; i < filteredMaps.Count; i++)
            {
                var gameModeMap = filteredMaps[i];

                XNAListBoxItem rankItem = new XNAListBoxItem();
                if (gameModeMap.IsCoop)
                {
                    // Note: StatisticsManager.Statistics must be initialized to call `HasBeatCoOpMap()`. This means StatisticsWindow must be initialized before any lobbies extending GameLobbyBase.
                    if (StatisticsManager.Instance.HasBeatCoOpMap(gameModeMap.Map.UntranslatedName, gameModeMap.GameMode.UntranslatedUIName))
                        rankItem.Texture = RankTextures[Math.Abs(2 - GetCurrentCoopDifficultyLevel()) + 1];
                    else
                        rankItem.Texture = RankTextures[0];
                }
                else
                    rankItem.Texture = RankTextures[GetDefaultMapRankIndex(gameModeMap) + 1];

                XNAListBoxItem mapNameItem = new XNAListBoxItem();
                var mapNameText = gameModeMap.Map.Name;
                if (isFavoriteMapsSelected || searchAllGameModes)
                    mapNameText += $" - {gameModeMap.GameMode.UIName}";

                mapNameItem.Text = Renderer.GetSafeString(mapNameText, lbGameModeMapList.FontIndex);

                if (gameModeMap.MultiplayerOnly && !isMultiplayer)
                    mapNameItem.TextColor = UISettings.ActiveSettings.DisabledItemColor;
                mapNameItem.Tag = gameModeMap;

                XNAListBoxItem[] mapInfoArray = {
                    rankItem,
                    mapNameItem,
                };

                lbGameModeMapList.AddItem(mapInfoArray);

                // Preserve the selected map
                if (gameModeMap == GameModeMap)
                {
                    mapIndex = i;
                    gameModeMapChanged = false;
                }

                if (mapIndex == -1 && (gameModeMap?.Map?.Equals(GameModeMap?.Map) ?? false))
                {
                    mapIndex = i;
                    gameModeMapChanged = true;
                }
            }

            if (mapIndex > -1)
            {
                lbGameModeMapList.SelectedIndex = mapIndex;
                while (mapIndex > lbGameModeMapList.LastIndex)
                    lbGameModeMapList.TopIndex++;
            }

            lbGameModeMapList.SelectedIndexChanged += LbGameModeMapList_SelectedIndexChanged;

            // Trigger the event manually to update GameModeMap
            if (gameModeMapChanged)
                LbGameModeMapList_SelectedIndexChanged();
        }

        protected int GetCurrentCoopDifficultyLevel()
        {
            var gameMode = GameModeMap?.GameMode;

            if (gameMode?.UseDifficultyDropDown != true || ddDifficulty == null || ddDifficulty.SelectedIndex < 0)
            {
                return GameModeMap?.CoopDifficultyLevel ?? 0;
            }

            return ddDifficulty.Items.Count - ddDifficulty.SelectedIndex - 1;
        }

        protected virtual void UpdateDifficultyDropdown()
        {
            bool enabled = GameModeMap?.GameMode?.UseDifficultyDropDown == true;

            if (ddDifficulty != null)
            {
                ddDifficulty.AllowDropDown = enabled;

                if (enabled && ddDifficulty.SelectedIndex < 0)
                    ddDifficulty.SelectedIndex = PreviousSelectedDifficulty;
                else if (!enabled)
                    ddDifficulty.SelectedIndex = -1;
            }

            if (lblDifficulty != null)
            {
                lblDifficulty.TextColor = enabled ? UISettings.ActiveSettings.TextColor : UISettings.ActiveSettings.DisabledItemColor;
            }
        }

        protected abstract int GetDefaultMapRankIndex(GameModeMap gameModeMap);

        private void LbGameModeMapList_RightClick(object sender, EventArgs e)
        {
            if (lbGameModeMapList.HoveredIndex < 0 || lbGameModeMapList.HoveredIndex >= lbGameModeMapList.ItemCount)
                return;

            lbGameModeMapList.SelectedIndex = lbGameModeMapList.HoveredIndex;

            if (!mapContextMenu.Items.Any(i => i.VisibilityChecker == null || i.VisibilityChecker()))
                return;

            toggleFavoriteItem.Text = GameModeMap.IsFavorite ? "Remove Favorite".L10N("Client:Main:RemoveFavorite") : "Add Favorite".L10N("Client:Main:AddFavorite");

            mapContextMenu.Open(GetCursorPoint());
        }

        private bool CanDeleteMap()
        {
            return Map != null && !Map.Official && !isMultiplayer;
        }

        private void DeleteMapConfirmation()
        {
            if (Map == null)
                return;

            var messageBox = XNAMessageBox.ShowYesNoDialog(WindowManager, "Delete Confirmation".L10N("Client:Main:DeleteMapConfirmTitle"),
                string.Format("Are you sure you wish to delete the custom map {0}?".L10N("Client:Main:DeleteMapConfirmText"), Map.Name));
            messageBox.YesClickedAction = DeleteSelectedMap;
        }

        private void ShowInFolder() => Map?.OpenContainingFolder();

        private void CopyMapNameToClipboard()
        {
            try
            {
                ClipboardService.SetText(Map?.Name);
            }
            catch (Exception)
            {
                XNAMessageBox.Show(WindowManager, "Error".L10N("Client:Main:Error"), "Unable to copy map name to clipboard.".L10N("Client:Main:ClipboardCopyMapNameFailed"));
            }
        }

        private void CopyOriginalMapNameToClipboard()
        {
            try
            {
                ClipboardService.SetText(Map?.UntranslatedName);
            }
            catch (Exception)
            {
                XNAMessageBox.Show(WindowManager, "Error".L10N("Client:Main:Error"), "Unable to copy map name to clipboard.".L10N("Client:Main:ClipboardCopyMapNameFailed"));
            }
        }

        private void MapPreviewBox_ToggleFavorite(object sender, EventArgs e) =>
            ToggleFavoriteMap();

        protected virtual void ToggleFavoriteMap()
        {
            if (GameModeMap != null)
            {
                GameModeMap.IsFavorite = UserINISettings.Instance.ToggleFavoriteMap(Map.SHA1, GameMode.Name, GameModeMap.IsFavorite);
                MapPreviewBox.RefreshFavoriteBtn();
            }
        }

        protected void RefreshForFavoriteMapRemoved()
        {
            if (!gameModeMapFilter.GetGameModeMaps().Any())
            {
                LoadDefaultGameModeMap();
                return;
            }

            ListMaps();
            if (IsFavoriteMapsSelected())
                lbGameModeMapList.SelectedIndex = 0; // the map was removed while viewing favorites
        }

        private void DeleteSelectedMap(XNAMessageBox messageBox)
        {
            try
            {
                // GameMode below is read from the pre-delete snapshot; resolve the surviving
                // map count by name against the post-delete snapshot that DeleteCustomMap publishes.
                string currentGameModeName = GameMode?.Name;
                MapLoader.DeleteCustomMap(GameModeMap);

                tbMapSearch.Text = string.Empty;
                bool currentGameModeHasMaps = GameModeMaps.Any(gmm => gmm.GameMode.Name == currentGameModeName);
                if (!currentGameModeHasMaps)
                {
                    // this will trigger another GameMode to be selected
                    GameModeMap = GameModeMaps.FirstOrDefault(gm => gm.GameMode.Maps.Count > 0);
                }
                else
                {
                    // this will trigger another Map to be selected
                    lbGameModeMapList.SelectedIndex = lbGameModeMapList.SelectedIndex == 0 ? 1 : lbGameModeMapList.SelectedIndex - 1;
                }

                ListMaps();
                ChangeMap(GameModeMap);
            }
            catch (IOException ex)
            {
                Logger.Log($"Deleting map {Map.BaseFilePath} failed! Message: {ex.ToString()}");
                XNAMessageBox.Show(WindowManager, "Deleting Map Failed".L10N("Client:Main:DeleteMapFailedTitle"),
                    "Deleting map failed! Reason:".L10N("Client:Main:DeleteMapFailedText") + " " + ex.Message);
            }
        }

        private void LbGameModeMapList_SelectedIndexChanged()
        {
            if (lbGameModeMapList.SelectedIndex < 0 || lbGameModeMapList.SelectedIndex >= lbGameModeMapList.ItemCount)
            {
                ChangeMap(null);
                return;
            }

            XNAListBoxItem item = lbGameModeMapList.GetItem(1, lbGameModeMapList.SelectedIndex);

            GameModeMap gameModeMap = (GameModeMap)item.Tag;

            ChangeMap(gameModeMap);
        }

        private void LbGameModeMapList_SelectedIndexChanged(object sender, EventArgs e)
            => LbGameModeMapList_SelectedIndexChanged();

        private void LbGameModeMapList_HoveredIndexChanged(object sender, EventArgs e)
        {
            if (lbGameModeMapList.HoveredIndex < 0 || lbGameModeMapList.HoveredIndex >= lbGameModeMapList.ItemCount)
            {
                mapListTooltip.Text = string.Empty;
                return;
            }

            var gmm = (GameModeMap)lbGameModeMapList.GetItem(1, lbGameModeMapList.HoveredIndex).Tag;

            if (gmm.Map.UntranslatedName != gmm.Map.Name)
                mapListTooltip.Text = "Original name:".L10N("Client:Main:OriginalMapName") + " " + gmm.Map.UntranslatedName;
            else
                mapListTooltip.Text = string.Empty;
        }

        private void PickRandomMap()
        {
            int totalPlayerCount = Players.Count(p => p.SideId < ddPlayerSides[0].Items.Count - 1)
                   + AIPlayers.Count;
            List<GameModeMap> gameModeMaps = GetRandomGameModeMaps(totalPlayerCount);
            if (gameModeMaps.Count < 1)
                return;

            int randomValue = random.Next(0, gameModeMaps.Count);
            GameModeMap = gameModeMaps[randomValue];
            Logger.Log("PickRandomMap: Rolled " + randomValue + " out of " + gameModeMaps.Count + ". Picked map: " + GameModeMap.Map.Name);

            ChangeMap(GameModeMap);
            tbMapSearch.Text = string.Empty;
            tbMapSearch.OnSelectedChanged();
            ListMaps();
        }

        private List<GameModeMap> GetRandomGameModeMaps(int playerCount)
        {
            List<GameModeMap> gameModeMaps = IsFavoriteMapsSelected()
                ? GetFavoriteGameModeMaps()
                : GameModeMaps.Where(gmm => gmm.GameMode.Name == GameMode?.Name).ToList();

            if (playerCount != 1)
            {
                gameModeMaps = gameModeMaps.Where(gmm => gmm.MaxPlayers == playerCount).ToList();

                if (gameModeMaps.Count < 1 && playerCount <= MAX_PLAYER_COUNT)
                    return GetRandomGameModeMaps(playerCount + 1);
            }

            return gameModeMaps;
        }

        /// <summary>
        /// Refreshes the game mode filter dropdown to include all current game modes.
        /// </summary>
        protected void RefreshGameModeFilter()
        {
            string currentSelection = ddGameModeMapFilter.SelectedItem?.Text;

            ddGameModeMapFilter.SelectedIndexChanged -= DdGameModeMapFilter_SelectedIndexChanged;
            ddGameModeMapFilter.Items.Clear();

            ddGameModeMapFilter.AddItem(CreateGameFilterItem(FavoriteMapsLabel, new GameModeMapFilter(GetFavoriteGameModeMaps)));
            foreach (GameMode gm in GameModeMaps.GameModes)
                ddGameModeMapFilter.AddItem(CreateGameFilterItem(gm.UIName, new GameModeMapFilter(GetGameModeMaps(gm))));

            int selectedIndex = ddGameModeMapFilter.Items.FindIndex(i => i.Text == currentSelection);
            ddGameModeMapFilter.SelectedIndex = selectedIndex >= 0 ? selectedIndex : 0;

            ddGameModeMapFilter.SelectedIndexChanged += DdGameModeMapFilter_SelectedIndexChanged;
            gameModeMapFilter = ddGameModeMapFilter.SelectedItem.Tag as GameModeMapFilter;
        }

        /// <summary>
        /// Refreshes the map selection UI to match the currently selected map
        /// and game mode.
        /// </summary>
        protected void RefreshMapSelectionUI()
        {
            if (GameMode == null)
                return;

            int gameModeMapFilterIndex = ddGameModeMapFilter.Items.FindIndex(i => i.Text == GameMode.UIName);

            if (gameModeMapFilterIndex == -1)
                return;

            if (ddGameModeMapFilter.SelectedIndex == gameModeMapFilterIndex)
                DdGameModeMapFilter_SelectedIndexChanged(this, EventArgs.Empty);

            ddGameModeMapFilter.SelectedIndex = gameModeMapFilterIndex;
        }

        protected void AddSideToDropDown(XNADropDown dd, string name, string? uiName = null, Texture2D? texture = null)
        {
            XNADropDownItem item = new()
            {
                Text = uiName ?? name.L10N($"INI:Sides:{name}"),
                Tag = name,
                Texture = texture ?? LoadTextureOrNull(name + "icon.png"),
            };
            dd.AddItem(item);
        }

        /// <summary>
        /// Initializes the player option drop-down controls.
        /// </summary>
        protected void InitPlayerOptionDropdowns()
        {
            ddPlayerNames = new XNAClientDropDown[MAX_PLAYER_COUNT];
            ddPlayerSides = new XNAClientDropDown[MAX_PLAYER_COUNT];
            ddPlayerColors = new XNAClientColorDropDown[MAX_PLAYER_COUNT];
            ddPlayerStarts = new XNAClientDropDown[MAX_PLAYER_COUNT];
            ddPlayerTeams = new XNAClientDropDown[MAX_PLAYER_COUNT];

            int playerOptionVecticalMargin = ConfigIni.GetIntValue(Name, "PlayerOptionVerticalMargin", PLAYER_OPTION_VERTICAL_MARGIN);
            int playerOptionHorizontalMargin = ConfigIni.GetIntValue(Name, "PlayerOptionHorizontalMargin", PLAYER_OPTION_HORIZONTAL_MARGIN);
            int playerOptionCaptionLocationY = ConfigIni.GetIntValue(Name, "PlayerOptionCaptionLocationY", PLAYER_OPTION_CAPTION_Y);
            int playerNameWidth = ConfigIni.GetIntValue(Name, "PlayerNameWidth", 136);
            int sideWidth = ConfigIni.GetIntValue(Name, "SideWidth", 91);
            int colorWidth = ConfigIni.GetIntValue(Name, "ColorWidth", 79);
            int startWidth = ConfigIni.GetIntValue(Name, "StartWidth", 49);
            int teamWidth = ConfigIni.GetIntValue(Name, "TeamWidth", 46);
            int locationX = ConfigIni.GetIntValue(Name, "PlayerOptionLocationX", 25);
            int locationY = ConfigIni.GetIntValue(Name, "PlayerOptionLocationY", 24);

            // InitPlayerOptionDropdowns(136, 91, 79, 49, 46, new Point(25, 24));

            string[] sides = ClientConfiguration.Instance.Sides.Split(',').ToArray();
            SideCount = sides.Length;

            // Rebuild random selector info (InitializePlayerAIQuickOptionsPanel may have already
            // populated RandomSelectors, so clear first to avoid duplicates).
            List<string> selectorNames = new();
            RandomSelectors.Clear();
            GetRandomSelectors(selectorNames, RandomSelectors);
            RandomSelectorCount = RandomSelectors.Count + 1;
            MapPreviewBox.RandomSelectorCount = RandomSelectorCount;

            string randomColor = GameOptionsIni.GetStringValue("General", "RandomColor", "255,255,255");

            for (int i = MAX_PLAYER_COUNT - 1; i > -1; i--)
            {
                var ddPlayerName = new XNAClientDropDown(WindowManager);
                ddPlayerName.Name = "ddPlayerName" + i;
                ddPlayerName.ClientRectangle = new Rectangle(locationX,
                    locationY + (DROP_DOWN_HEIGHT + playerOptionVecticalMargin) * i,
                    playerNameWidth, DROP_DOWN_HEIGHT);
                ddPlayerName.AddItem(String.Empty);
                ProgramConstants.AI_PLAYER_NAMES.ForEach(ddPlayerName.AddItem);
                ddPlayerName.AllowDropDown = true;
                ddPlayerName.SelectedIndexChanged += CopyPlayerDataFromUI;
                ddPlayerName.RightClick += MultiplayerName_RightClick;
                ddPlayerName.Tag = true;

                var ddPlayerSide = new XNAClientDropDown(WindowManager);
                ddPlayerSide.Name = "ddPlayerSide" + i;
                ddPlayerSide.ClientRectangle = new Rectangle(
                    ddPlayerName.Right + playerOptionHorizontalMargin,
                    ddPlayerName.Y, sideWidth, DROP_DOWN_HEIGHT);

                const string randomName = "Random";
                AddSideToDropDown(ddPlayerSide, randomName, randomName.L10N("Client:Sides:RandomSide"), LoadTextureOrNull("randomicon.png"));

                foreach (string randomSelector in selectorNames)
                    AddSideToDropDown(ddPlayerSide, randomSelector);
                foreach (string sideName in sides)
                    AddSideToDropDown(ddPlayerSide, sideName);

                ddPlayerSide.AllowDropDown = false;
                ddPlayerSide.SelectedIndexChanged += CopyPlayerDataFromUI;
                ddPlayerSide.Tag = true;

                var ddPlayerColor = new XNAClientColorDropDown(WindowManager);
                ddPlayerColor.Name = "ddPlayerColor" + i;
                ddPlayerColor.ClientRectangle = new Rectangle(
                    ddPlayerSide.Right + playerOptionHorizontalMargin,
                    ddPlayerName.Y, colorWidth, DROP_DOWN_HEIGHT);
                ddPlayerColor.AddItem("Random".L10N("Client:Main:RandomColor"), AssetLoader.GetColorFromString(randomColor));
                foreach (MultiplayerColor mpColor in MPColors)
                    ddPlayerColor.AddItem(mpColor.Name, mpColor.XnaColor);
                ddPlayerColor.AllowDropDown = false;
                ddPlayerColor.SelectedIndexChanged += CopyPlayerDataFromUI;
                ddPlayerColor.Tag = false;

                var ddPlayerTeam = new XNAClientDropDown(WindowManager);
                ddPlayerTeam.Name = "ddPlayerTeam" + i;
                ddPlayerTeam.ClientRectangle = new Rectangle(
                    ddPlayerColor.Right + playerOptionHorizontalMargin,
                    ddPlayerName.Y, teamWidth, DROP_DOWN_HEIGHT);
                ddPlayerTeam.AddItem("-");
                ProgramConstants.TEAMS.ForEach(ddPlayerTeam.AddItem);
                ddPlayerTeam.AllowDropDown = false;
                ddPlayerTeam.SelectedIndexChanged += CopyPlayerDataFromUI;
                ddPlayerTeam.Tag = true;

                var ddPlayerStart = new XNAClientDropDown(WindowManager);
                ddPlayerStart.Name = "ddPlayerStart" + i;
                ddPlayerStart.ClientRectangle = new Rectangle(
                    ddPlayerTeam.Right + playerOptionHorizontalMargin,
                    ddPlayerName.Y, startWidth, DROP_DOWN_HEIGHT);
                for (int j = 1; j <= MAX_PLAYER_COUNT; j++)
                    ddPlayerStart.AddItem(j.ToString());
                ddPlayerStart.AllowDropDown = false;
                ddPlayerStart.SelectedIndexChanged += CopyPlayerDataFromUI;
                ddPlayerStart.Visible = false;
                ddPlayerStart.Enabled = false;
                ddPlayerStart.Tag = true;

                ddPlayerNames[i] = ddPlayerName;
                ddPlayerSides[i] = ddPlayerSide;
                ddPlayerColors[i] = ddPlayerColor;
                ddPlayerStarts[i] = ddPlayerStart;
                ddPlayerTeams[i] = ddPlayerTeam;

                PlayerOptionsPanel.AddChild(ddPlayerName);
                PlayerOptionsPanel.AddChild(ddPlayerSide);
                PlayerOptionsPanel.AddChild(ddPlayerColor);
                PlayerOptionsPanel.AddChild(ddPlayerStart);
                PlayerOptionsPanel.AddChild(ddPlayerTeam);

                ReadINIForControl(ddPlayerName);
                ReadINIForControl(ddPlayerSide);
                ReadINIForControl(ddPlayerColor);
                ReadINIForControl(ddPlayerStart);
                ReadINIForControl(ddPlayerTeam);
            }

            var lblName = GeneratePlayerOptionCaption("lblName", "PLAYER".L10N("Client:Main:PlayerOptionPlayer"), ddPlayerNames[0].X, playerOptionCaptionLocationY);
            var lblSide = GeneratePlayerOptionCaption("lblSide", "SIDE".L10N("Client:Main:PlayerOptionSide"), ddPlayerSides[0].X, playerOptionCaptionLocationY);
            var lblColor = GeneratePlayerOptionCaption("lblColor", "COLOR".L10N("Client:Main:PlayerOptionColor"), ddPlayerColors[0].X, playerOptionCaptionLocationY);

            var lblStart = GeneratePlayerOptionCaption("lblStart", "START".L10N("Client:Main:PlayerOptionStart"), ddPlayerStarts[0].X, playerOptionCaptionLocationY);
            lblStart.Visible = false;

            var lblTeam = GeneratePlayerOptionCaption("lblTeam", "TEAM".L10N("Client:Main:PlayerOptionTeam"), ddPlayerTeams[0].X, playerOptionCaptionLocationY);

            ReadINIForControl(lblName);
            ReadINIForControl(lblSide);
            ReadINIForControl(lblColor);
            ReadINIForControl(lblStart);
            ReadINIForControl(lblTeam);

            btnPlayerExtraOptionsOpen = FindChild<XNAClientButton>(nameof(btnPlayerExtraOptionsOpen), optional: true);

            if (btnPlayerExtraOptionsOpen != null)
            {
                // The lobby INI can always configure the panel and its children.
                // Child controls are read from prefixed sections, so they work
                // both with and without independent panel INI files.
                PlayerExtraOptionsPanel = FindChild<PlayerExtraOptionsPanel>(nameof(PlayerExtraOptionsPanel));
                ApplyPanelINIFromLobby(PlayerExtraOptionsPanel);

                PlayerExtraOptionsPanel.LoadDefaults(GameOptionsIni);
                PlayerExtraOptionsPanel.Disable();
                PlayerExtraOptionsPanel.OptionsChanged += PlayerExtraOptions_OptionsChanged;
                btnPlayerExtraOptionsOpen.LeftClick += BtnPlayerExtraOptions_LeftClick;
            }

            CheckDisallowedSides();
        }

        private XNALabel GeneratePlayerOptionCaption(string name, string text, int x, int y)
        {
            var label = new XNALabel(WindowManager);
            label.Name = name;
            label.Text = text;
            label.FontIndex = 1;
            label.ClientRectangle = new Rectangle(x, y, 0, 0);
            PlayerOptionsPanel.AddChild(label);

            return label;
        }

        protected virtual void PlayerExtraOptions_OptionsChanged(object sender, EventArgs e)
        {
            var playerExtraOptions = GetPlayerExtraOptions();

            for (int i = 0; i < MAX_PLAYER_COUNT; i++)
            {
                var pInfo = GetPlayerInfoForIndex(i);

                // IsForceRandomSides
                if (pInfo != null && playerExtraOptions.IsForceRandomSides)
                    pInfo.SideId = 0;

                EnablePlayerOptionDropDown(ddPlayerSides[i], i, !playerExtraOptions.IsForceRandomSides);

                // IsForceNoTeams
                Debug.Assert(!playerExtraOptions.IsForceNoTeams || !GameModeMap.IsCoop, "Co-ops should not have force no teams enabled.");
                if (pInfo != null && playerExtraOptions.IsForceNoTeams)
                    pInfo.TeamId = 0;

                EnablePlayerOptionDropDown(ddPlayerTeams[i], i, !playerExtraOptions.IsForceNoTeams);

                // IsForceRandomColors
                if (pInfo != null && playerExtraOptions.IsForceRandomColors)
                    pInfo.ColorId = 0;

                EnablePlayerOptionDropDown(ddPlayerColors[i], i, !playerExtraOptions.IsForceRandomColors);

                // IsForceRandomStarts
                if (pInfo != null && playerExtraOptions.IsForceRandomStarts)
                    pInfo.StartingLocation = 0;

                EnablePlayerOptionDropDown(ddPlayerStarts[i], i, !playerExtraOptions.IsForceRandomStarts);
            }

            CopyPlayerDataToUI();
            RefreshBtnPlayerExtraOptionsOpenTexture();
        }

        private void EnablePlayerOptionDropDown(XNAClientDropDown clientDropDown, int playerIndex, bool enable)
        {
            var pInfo = GetPlayerInfoForIndex(playerIndex);
            var allowOtherPlayerOptionsChange = AllowPlayerOptionsChange() && pInfo != null;
            clientDropDown.AllowDropDown = enable && (allowOtherPlayerOptionsChange || pInfo?.Name == ProgramConstants.PLAYERNAME);
        }

        protected PlayerInfo GetPlayerInfoForIndex(int playerIndex)
        {
            if (playerIndex < Players.Count)
                return Players[playerIndex];

            if (playerIndex < Players.Count + AIPlayers.Count)
                return AIPlayers[playerIndex - Players.Count];

            return null;
        }

        protected PlayerExtraOptions GetPlayerExtraOptions() =>
            PlayerExtraOptionsPanel == null ? new PlayerExtraOptions() : PlayerExtraOptionsPanel.GetPlayerExtraOptions();

        protected void SetPlayerExtraOptions(PlayerExtraOptions playerExtraOptions) => PlayerExtraOptionsPanel?.SetPlayerExtraOptions(playerExtraOptions);

        protected string GetTeamMappingsError() => GetPlayerExtraOptions()?.GetTeamMappingsError();

        protected PlayerAIQuickOptions GetAIQuickOptions()
            => PlayerAIQuickOptionsPanel == null ? new PlayerAIQuickOptions() : PlayerAIQuickOptionsPanel.GetAIQuickOptions();

        protected void ApplyAIQuickOptions(string sender, string message)
        {
            var oldOptions = GetAIQuickOptions();
            var newOptions = PlayerAIQuickOptions.FromMessage(message);

            if (PlayerAIQuickOptionsPanel != null)
            {
                PlayerAIQuickOptionsPanel.SetAIQuickOptions(newOptions);

                // Notify about changes
                if (oldOptions.RandomDifficulty != newOptions.RandomDifficulty)
                    AddNotice(newOptions.RandomDifficulty
                        ? "The game host has enabled random AI difficulty.".L10N("Client:Main:HostEnabledRandomAIDifficulty")
                        : "The game host has disabled random AI difficulty.".L10N("Client:Main:HostDisabledRandomAIDifficulty"));
                if (oldOptions.RandomSide != newOptions.RandomSide)
                    AddNotice(newOptions.RandomSide
                        ? "The game host has enabled random AI side.".L10N("Client:Main:HostEnabledRandomAISide")
                        : "The game host has disabled random AI side.".L10N("Client:Main:HostDisabledRandomAISide"));
                if (oldOptions.RandomColor != newOptions.RandomColor)
                    AddNotice(newOptions.RandomColor
                        ? "The game host has enabled random AI color.".L10N("Client:Main:HostEnabledRandomAIColor")
                        : "The game host has disabled random AI color.".L10N("Client:Main:HostDisabledRandomAIColor"));
                if (oldOptions.RandomTeam != newOptions.RandomTeam)
                    AddNotice(newOptions.RandomTeam
                        ? "The game host has enabled random AI team.".L10N("Client:Main:HostEnabledRandomAITeam")
                        : "The game host has disabled random AI team.".L10N("Client:Main:HostDisabledRandomAITeam"));
                if (oldOptions.AutoAssignStarts != newOptions.AutoAssignStarts)
                    AddNotice(newOptions.AutoAssignStarts
                        ? "The game host has enabled auto-assign AI starts.".L10N("Client:Main:HostEnabledAutoAssignAIStarts")
                        : "The game host has disabled auto-assign AI starts.".L10N("Client:Main:HostDisabledAutoAssignAIStarts"));

                // Ensure the format-painter AI-player checkboxes stay in sync with
                // the actual AI player count after applying host's quick options.
                UpdateFormatPainterPlayerCount();
            }
        }

        protected virtual void BroadcastAIQuickOptions() { }

        protected virtual void PlayerAIQuickOptions_OptionsChanged(object sender, EventArgs e)
        {
            BroadcastAIQuickOptions();
        }

        private void PlayerAIQuickOptionsPanel_FormatPainterApplyRequested(object sender, List<int> selectedIndices)
        {
            if (!AllowPlayerOptionsChange() || selectedIndices == null || selectedIndices.Count == 0)
                return;

            var usedLocations = new HashSet<int>();
            foreach (PlayerInfo p in Players)
                usedLocations.Add(p.StartingLocation);

            bool autoAssignAIStarts = PlayerAIQuickOptionsPanel?.AutoAssignAIStarts ?? false;

            for (int i = 0; i < AIPlayers.Count; i++)
            {
                if (!selectedIndices.Contains(i))
                    continue;

                PlayerInfo aiPlayer = AIPlayers[i];

                int difficultyLevel = PlayerAIQuickOptionsPanel.AIDifficultyLevel;
                int sideIndex = PlayerAIQuickOptionsPanel.AISideIndex;
                int colorIndex = PlayerAIQuickOptionsPanel.AIColorIndex;
                int teamId = PlayerAIQuickOptionsPanel.AITeamId;

                if (PlayerAIQuickOptionsPanel.RandomAIDifficulty && PlayerAIQuickOptionsPanel.DifficultyItemCount > 1)
                    difficultyLevel = random.Next(0, PlayerAIQuickOptionsPanel.DifficultyItemCount - 1);
                if (PlayerAIQuickOptionsPanel.RandomAISide)
                {
                    var sideIndices = PlayerAIQuickOptionsPanel.GetSideRandomIndices();
                    if (sideIndices.Count > 0)
                        sideIndex = sideIndices[random.Next(sideIndices.Count)] - 1;
                }
                if (PlayerAIQuickOptionsPanel.RandomAIColor)
                {
                    var colorIndices = PlayerAIQuickOptionsPanel.GetColorRandomIndices();
                    if (colorIndices.Count > 0)
                        colorIndex = colorIndices[random.Next(colorIndices.Count)] - 1;
                }
                if (PlayerAIQuickOptionsPanel.RandomAITeam && PlayerAIQuickOptionsPanel.TeamItemCount > 1)
                    teamId = random.Next(0, PlayerAIQuickOptionsPanel.TeamItemCount - 1);

                if (difficultyLevel >= 0)
                    aiPlayer.AILevel = difficultyLevel;
                if (sideIndex >= 0)
                    aiPlayer.SideId = sideIndex;
                if (colorIndex >= 0)
                    aiPlayer.ColorId = colorIndex;
                if (teamId >= 0)
                    aiPlayer.TeamId = teamId;

                if (autoAssignAIStarts && GameModeMap != null)
                {
                    foreach (int loc in GameModeMap.AllowedStartingLocations)
                    {
                        if (!usedLocations.Contains(loc))
                        {
                            aiPlayer.StartingLocation = loc;
                            usedLocations.Add(loc);
                            break;
                        }
                    }
                }
            }

            CopyPlayerDataToUI();
            BroadcastPlayerOptions();
        }

        protected void UpdateFormatPainterPlayerCount()
        {
            PlayerAIQuickOptionsPanel?.UpdateFormatPainterPlayerCount(AIPlayers.Count);
        }

        private void PlayerAIQuickOptionsPanel_ResetRequested(object sender, EventArgs e)
        {
            if (!AllowPlayerOptionsChange())
                return;

            PlayerAIQuickOptionsPanel?.LoadDefaults(GameOptionsIni);
            BroadcastAIQuickOptions();
        }

        private Texture2D LoadTextureOrNull(string name) =>
            AssetLoader.AssetExists(name) ? AssetLoader.LoadTexture(name) : null;

        /// <summary>
        /// Loads random side selectors from GameOptions.ini.
        /// </summary>
        /// <param name="selectorNames">The UI names of random selectors.</param>
        /// <param name="selectorSides">The side IDs to choose from for the selectors.</param>
        private void GetRandomSelectors(List<string> selectorNames, List<int[]> selectorSides)
        {
            List<string> keys = GameOptionsIni.GetSectionKeys("RandomSelectors");

            if (keys == null)
                return;

            foreach (string randomSelector in keys)
            {
                List<int> randomSides = new List<int>();
                try
                {
                    string[] tmp = GameOptionsIni.GetStringListValue("RandomSelectors", randomSelector, string.Empty);
                    randomSides = Array.ConvertAll(tmp, int.Parse).ToList();
                    randomSides.RemoveAll(x => (x >= SideCount || x < 0));
                }
                catch (FormatException) { }

                if (randomSides.Count > 1)
                {
                    selectorNames.Add(randomSelector);
                    selectorSides.Add(randomSides.ToArray());
                }
            }
        }

        protected abstract void BtnLaunchGame_LeftClick(object sender, EventArgs e);

        protected abstract void BtnLeaveGame_LeftClick(object sender, EventArgs e);

        /// <summary>
        /// Updates Discord Rich Presence with actual information.
        /// </summary>
        /// <param name="resetTimer">Whether to restart the "Elapsed" timer or not</param>
        protected abstract void UpdateDiscordPresence(bool resetTimer = false);

        /// <summary>
        /// Resets Discord Rich Presence to default state.
        /// </summary>
        protected void ResetDiscordPresence() => discordHandler.UpdatePresence();

        protected void LoadDefaultGameModeMap()
        {
            if (ddGameModeMapFilter.Items.Count > 0)
            {
                ddGameModeMapFilter.SelectedIndex = GetDefaultGameModeMapFilterIndex();

                lbGameModeMapList.SelectedIndex = 0;
            }
        }

        protected int GetDefaultGameModeMapFilterIndex()
        {
            int firstNonEmptyFilter = ddGameModeMapFilter.Items.FindIndex(i => (i.Tag as GameModeMapFilter)?.Any() ?? false);
            if (firstNonEmptyFilter == -1)
                firstNonEmptyFilter = 0;

            return firstNonEmptyFilter;
        }

        protected GameModeMapFilter GetDefaultGameModeMapFilter()
        {
            return ddGameModeMapFilter.Items[GetDefaultGameModeMapFilterIndex()].Tag as GameModeMapFilter;
        }

        private int GetSpectatorSideIndex() => SideCount + RandomSelectorCount;

        /// <summary>
        /// Applies disallowed side indexes to the side option drop-downs
        /// and player options for human or computer players.
        /// </summary>
        protected void CheckDisallowedSidesForGroup(bool forHumanPlayers)
        {
            var playerInfos = forHumanPlayers ? Players : AIPlayers;

            foreach (PlayerInfo pInfo in playerInfos)
            {
                bool[] disallowedSideArray = GetDisallowedSidesForPlayer(pInfo);
                int defaultSide = 0;
                int allowedSideCount = disallowedSideArray.Count(b => b == false);
                var dd = ddPlayerSides[pInfo.Index];

                if (allowedSideCount == 1)
                {
                    // Disallow Random

                    for (int i = 0; i < disallowedSideArray.Length; i++)
                    {
                        if (!disallowedSideArray[i])
                            defaultSide = i + RandomSelectorCount;
                    }

                    for (int i = 0; i < RandomSelectorCount; i++)
                        dd.Items[i].Selectable = false;
                }
                else
                {
                    for (int i = 0; i < RandomSelectorCount; i++)
                        dd.Items[i].Selectable = true;
                }

                // Disable custom random groups if all or all except one of included sides are unavailable.
                int c = 0;
                foreach (int[] randomSides in RandomSelectors)
                {
                    int disableCount = 0;

                    foreach (int side in randomSides)
                    {
                        if (disallowedSideArray[side])
                            disableCount++;
                    }

                    bool disabled = disableCount >= randomSides.Length - 1;

                    dd.Items[1 + c].Selectable = !disabled;

                    if (pInfo.SideId == 1 + c && disabled)
                        pInfo.SideId = defaultSide;

                    c++;
                }

                // Go over the side array and either disable or enable the side
                // dropdown options depending on whether the side is available
                for (int i = 0; i < disallowedSideArray.Length; i++)
                {
                    bool disabled = disallowedSideArray[i];

                    if (disabled)
                    {
                        // Change the sides of players that use the disabled
                        // side to the default side
                        dd.Items[i + RandomSelectorCount].Selectable = false;

                        if (pInfo.SideId == i + RandomSelectorCount)
                            pInfo.SideId = defaultSide;
                    }
                    else
                    {
                        dd.Items[i + RandomSelectorCount].Selectable = true;
                    }
                }

                // If only 1 side is allowed, change the player's side to that
                if (allowedSideCount == 1 && pInfo.SideId == 0)
                    pInfo.SideId = defaultSide;

                if (GameModeMap != null && GameModeMap.CoopInfo != null)
                {
                    bool allowSpectator = forHumanPlayers && GameModeMap.IsCoop && GameModeMap.AllowCoopSpectators;

                    if (!allowSpectator && pInfo.SideId == GetSpectatorSideIndex())
                        pInfo.SideId = defaultSide;

                    if (dd.Items.Count > GetSpectatorSideIndex())
                        dd.Items[GetSpectatorSideIndex()].Selectable = allowSpectator;
                }
                else
                {
                    if (dd.Items.Count > SideCount + RandomSelectorCount)
                        dd.Items[SideCount + RandomSelectorCount].Selectable = true;
                }
            }
        }

        /// <summary>
        /// Applies disallowed side indexes to the side option drop-downs
        /// and player options.
        /// </summary>
        protected void CheckDisallowedSides()
        {
            CheckDisallowedSidesForGroup(forHumanPlayers: false);
            CheckDisallowedSidesForGroup(forHumanPlayers: true);
        }

        /// <summary>
        /// Applies disallowed color indexes to the color option drop-downs
        /// and player options for human or computer players.
        /// </summary>
        protected void CheckDisallowedColorsForGroup(bool forHumanPlayers)
        {
            var playerInfos = forHumanPlayers ? Players : AIPlayers;

            foreach (PlayerInfo pInfo in playerInfos)
            {
                List<int> disallowedColors = GetDisallowedColorsForPlayer(pInfo);
                var dd = ddPlayerColors[pInfo.Index];
                int allowedColorCount = MPColors.Count - disallowedColors.Count;
                int defaultColorId = 0;

                if (allowedColorCount == 1)
                {
                    for (int i = 0; i < MPColors.Count; i++)
                    {
                        if (!disallowedColors.Contains(i))
                        {
                            defaultColorId = i + 1;
                            break;
                        }
                    }
                }

                for (int i = 0; i < MPColors.Count; i++)
                {
                    bool disabled = disallowedColors.Contains(i);
                    dd.Items[i + 1].Selectable = !disabled;
                    dd.SetItemColorEnabled(i + 1, !disabled);

                    if (disabled && pInfo.ColorId == i + 1)
                        pInfo.ColorId = defaultColorId;
                }

                if (allowedColorCount == 1 && pInfo.ColorId == 0)
                    pInfo.ColorId = defaultColorId;
            }
        }

        /// <summary>
        /// Applies disallowed color indexes to the color option drop-downs
        /// and player options.
        /// </summary>
        protected void CheckDisallowedColors()
        {
            CheckDisallowedColorsForGroup(forHumanPlayers: false);
            CheckDisallowedColorsForGroup(forHumanPlayers: true);
        }

        /// <summary>
        /// Gets a list of side indexes that are disallowed for human or computer players.
        /// </summary>
        /// <returns>A list of disallowed side indexes.</returns>
        protected bool[] GetDisallowedSidesForGroup(bool forHumanPlayers)
        {
            var returnValue = GetDisallowedSides();
            var sides = forHumanPlayers ? GameMode?.DisallowedHumanPlayerSides : GameMode?.DisallowedComputerPlayerSides;
            if (sides != null)
            {
                foreach (int i in sides)
                    returnValue[i] = true;
            }

            return returnValue;
        }

        /// <summary>
        /// Gets a list of side indexes that are disallowed.
        /// </summary>
        /// <returns>A list of disallowed side indexes.</returns>
        protected bool[] GetDisallowedSides()
        {
            var returnValue = new bool[SideCount];

            if (GameModeMap != null && GameModeMap.CoopInfo != null)
            {
                // Co-Op map disallowed side logic

                foreach (int disallowedSideIndex in GameModeMap.CoopInfo.DisallowedPlayerSides)
                {
                    if (disallowedSideIndex >= 0 && disallowedSideIndex < SideCount)
                        returnValue[disallowedSideIndex] = true;
                }
            }

            if (GameMode != null)
            {
                foreach (int disallowedSideIndex in GameMode.DisallowedPlayerSides)
                {
                    if (disallowedSideIndex >= 0 && disallowedSideIndex < SideCount)
                        returnValue[disallowedSideIndex] = true;
                }
            }

            foreach (var checkBox in CheckBoxes)
                checkBox.ApplyDisallowedSideIndex(returnValue);

            return returnValue;
        }

        /// <summary>
        /// Gets a list of side indexes that are disallowed for the specified player,
        /// taking their selected starting location into account.
        /// </summary>
        /// <param name="pInfo">The player.</param>
        /// <returns>A list of disallowed side indexes.</returns>
        protected bool[] GetDisallowedSidesForPlayer(PlayerInfo pInfo)
        {
            bool[] returnValue = GetDisallowedSidesForGroup(!pInfo.IsAI);

            int startIndex = pInfo.StartingLocation - 1;
            if (startIndex < 0 || startIndex >= GameMode.START_LOCATION_COUNT)
                return returnValue;

            if (GameModeMap?.CoopInfo != null)
            {
                foreach (int disallowedSideIndex in GameModeMap.CoopInfo.DisallowedPlayerSidesByStart[startIndex])
                    returnValue[disallowedSideIndex] = true;
            }

            if (GameMode != null)
            {
                foreach (int disallowedSideIndex in GameMode.DisallowedPlayerSidesByStart[startIndex])
                    returnValue[disallowedSideIndex] = true;
            }

            return returnValue;
        }

        /// <summary>
        /// Gets a list of color indexes that are disallowed for the specified player,
        /// taking their selected starting location into account.
        /// </summary>
        /// <param name="pInfo">The player.</param>
        /// <returns>A list of disallowed color indexes.</returns>
        protected List<int> GetDisallowedColorsForPlayer(PlayerInfo pInfo)
        {
            var returnValue = new List<int>();

            if (GameModeMap?.CoopInfo != null)
                returnValue.AddRange(GameModeMap.CoopInfo.DisallowedPlayerColors);

            if (GameMode != null)
                returnValue.AddRange(GameMode.DisallowedPlayerColors);

            int startIndex = pInfo.StartingLocation - 1;
            if (startIndex < 0 || startIndex >= GameMode.START_LOCATION_COUNT)
                return returnValue.Distinct().ToList();

            if (GameModeMap?.CoopInfo != null)
                returnValue.AddRange(GameModeMap.CoopInfo.DisallowedPlayerColorsByStart[startIndex]);

            if (GameMode != null)
                returnValue.AddRange(GameMode.DisallowedPlayerColorsByStart[startIndex]);

            return returnValue.Distinct().ToList();
        }

        /// <summary>
        /// Gets a list of side indexes that are disallowed for a hypothetical starting location.
        /// </summary>
        /// <param name="startingLocation">The 1-based starting location.</param>
        /// <param name="forHumanPlayers">Whether to use human or AI disallowed sides.</param>
        /// <returns>A list of disallowed side indexes.</returns>
        protected bool[] GetDisallowedSidesForPlayer(int startingLocation, bool forHumanPlayers)
        {
            bool[] returnValue = GetDisallowedSidesForGroup(forHumanPlayers);

            int startIndex = startingLocation - 1;
            if (startIndex < 0 || startIndex >= GameMode.START_LOCATION_COUNT)
                return returnValue;

            if (GameModeMap?.CoopInfo != null)
            {
                foreach (int disallowedSideIndex in GameModeMap.CoopInfo.DisallowedPlayerSidesByStart[startIndex])
                    returnValue[disallowedSideIndex] = true;
            }

            if (GameMode != null)
            {
                foreach (int disallowedSideIndex in GameMode.DisallowedPlayerSidesByStart[startIndex])
                    returnValue[disallowedSideIndex] = true;
            }

            return returnValue;
        }

        /// <summary>
        /// Gets a list of color indexes that are disallowed for a hypothetical starting location.
        /// </summary>
        /// <param name="startingLocation">The 1-based starting location.</param>
        /// <returns>A list of disallowed color indexes.</returns>
        protected List<int> GetDisallowedColorsForPlayer(int startingLocation)
        {
            var returnValue = new List<int>();

            if (GameModeMap?.CoopInfo != null)
                returnValue.AddRange(GameModeMap.CoopInfo.DisallowedPlayerColors);

            if (GameMode != null)
                returnValue.AddRange(GameMode.DisallowedPlayerColors);

            int startIndex = startingLocation - 1;
            if (startIndex < 0 || startIndex >= GameMode.START_LOCATION_COUNT)
                return returnValue.Distinct().ToList();

            if (GameModeMap?.CoopInfo != null)
                returnValue.AddRange(GameModeMap.CoopInfo.DisallowedPlayerColorsByStart[startIndex]);

            if (GameMode != null)
                returnValue.AddRange(GameMode.DisallowedPlayerColorsByStart[startIndex]);

            return returnValue.Distinct().ToList();
        }

        /// <summary>
        /// Determines whether a side id is allowed for the specified player and starting location.
        /// </summary>
        /// <param name="sideId">The side id (0 = Random, 1..RandomSelectorCount = random selectors, etc.).</param>
        /// <param name="startingLocation">The 1-based starting location.</param>
        /// <param name="forHumanPlayers">Whether to use human or AI disallowed sides.</param>
        /// <returns>True if allowed, otherwise false.</returns>
        protected bool IsSideIdAllowedForPlayer(PlayerInfo player, int sideId, int startingLocation, bool forHumanPlayers)
        {
            if (sideId < 0 || sideId > SideCount + RandomSelectorCount)
                return false;

            bool isSpectator = sideId == GetSpectatorSideIndex();
            bool canSpectateCoop = forHumanPlayers && GameModeMap?.IsCoop == true && GameModeMap.AllowCoopSpectators;

            if (GameModeMap?.RequireStartingLocationForSideSelection == true &&
                !(GameModeMap.ForceRandomStartLocations || GetPlayerExtraOptions().IsForceRandomStarts) &&
                startingLocation == 0 && sideId != player.SideId &&
                !(canSpectateCoop && (IsPlayerSpectator(player) || (isSpectator && player.StartingLocation > 0))))
                return false;

            if (sideId == 0)
                return true;

            if (isSpectator)
                return GameModeMap?.IsCoop != true || canSpectateCoop;

            bool[] disallowedSides = GetDisallowedSidesForPlayer(startingLocation, forHumanPlayers);

            if (sideId <= RandomSelectorCount)
            {
                int[] randomSides = RandomSelectors[sideId - 1];
                return randomSides.Any(side => !disallowedSides[side]);
            }

            return !disallowedSides[sideId - RandomSelectorCount];
        }

        /// <summary>
        /// Determines whether a color id is allowed for the specified starting location.
        /// </summary>
        /// <param name="colorId">The color id (0 = Random).</param>
        /// <param name="startingLocation">The 1-based starting location.</param>
        /// <returns>True if allowed, otherwise false.</returns>
        protected bool IsColorIdAllowedForPlayer(int colorId, int startingLocation)
        {
            if (colorId == 0)
                return true;

            if (colorId < 0 || colorId > MPColors.Count)
                return false;

            List<int> disallowedColors = GetDisallowedColorsForPlayer(startingLocation);
            return !disallowedColors.Contains(colorId - 1);
        }

        /// <summary>
        /// Randomizes options of both human and AI players
        /// and returns the options as an array of PlayerHouseInfos.
        /// </summary>
        /// <returns>An array of PlayerHouseInfos.</returns>
        protected virtual PlayerHouseInfo[] Randomize(List<TeamStartMapping> teamStartMappings, Random pseudoRandom)
        {
            int totalPlayerCount = Players.Count + AIPlayers.Count;
            PlayerHouseInfo[] houseInfos = new PlayerHouseInfo[totalPlayerCount];

            for (int i = 0; i < totalPlayerCount; i++)
                houseInfos[i] = new PlayerHouseInfo();

            // Gather list of spectators
            for (int i = 0; i < Players.Count; i++)
                houseInfos[i].IsSpectator = Players[i].SideId == GetSpectatorSideIndex();

            // Gather list of available colors

            List<int> freeColors = new List<int>();

            for (int cId = 0; cId < MPColors.Count; cId++)
                freeColors.Add(cId);

            if (GameModeMap.CoopInfo != null)
            {
                foreach (int colorIndex in GameModeMap.CoopInfo.DisallowedPlayerColors)
                    freeColors.Remove(colorIndex);
            }

            foreach (PlayerInfo player in Players)
                freeColors.Remove(player.ColorId - 1); // The first color is Random

            foreach (PlayerInfo aiPlayer in AIPlayers)
                freeColors.Remove(aiPlayer.ColorId - 1);

            // Gather list of available starting locations

            List<int> freeStartingLocations = new List<int>();
            List<int> takenStartingLocations = new List<int>();

            foreach (int i in GameModeMap.AllowedStartingLocations)
                freeStartingLocations.Add(i - 1);

            for (int i = 0; i < Players.Count; i++)
            {
                if (!houseInfos[i].IsSpectator)
                {
                    freeStartingLocations.Remove(Players[i].StartingLocation - 1);
                    //takenStartingLocations.Add(Players[i].StartingLocation - 1);
                    // ^ Gives everyone with a selected location a completely random
                    // location in-game, because PlayerHouseInfo.RandomizeStart already
                    // fills the list itself
                }
            }

            for (int i = 0; i < AIPlayers.Count; i++)
                freeStartingLocations.Remove(AIPlayers[i].StartingLocation - 1);

            foreach (var teamStartMapping in teamStartMappings.Where(mapping => mapping.IsBlock))
                freeStartingLocations.Remove(teamStartMapping.StartingWaypoint);

            bool overrideGameRandomLocations = teamStartMappings.Any()
                || GameModeMap.AllowedStartingLocations.Max() > GameModeMap.MaxPlayers; // non-sequential AllowedStartingLocations

            // Randomize options

            for (int i = 0; i < totalPlayerCount; i++)
            {
                PlayerInfo pInfo;
                PlayerHouseInfo pHouseInfo = houseInfos[i];

                if (i < Players.Count)
                    pInfo = Players[i];
                else
                    pInfo = AIPlayers[i - Players.Count];

                int originalStartingLocation = pInfo.StartingLocation;

                // Resolve the starting location first, so side/color can respect the actual location.
                pHouseInfo.RandomizeStart(pInfo, pseudoRandom, freeStartingLocations, takenStartingLocations, overrideGameRandomLocations);

                int actualWaypoint = pHouseInfo.StartingWaypoint;
                if (actualWaypoint >= 0 && actualWaypoint < GameMode.START_LOCATION_COUNT)
                    pInfo.StartingLocation = actualWaypoint + 1;

                bool[] disallowedSides = GetDisallowedSidesForPlayer(pInfo);

                pHouseInfo.RandomizeSide(pInfo, SideCount, pseudoRandom, disallowedSides, RandomSelectors, RandomSelectorCount);

                List<int> disallowedColors = GetDisallowedColorsForPlayer(pInfo);
                List<int> playerFreeColors = freeColors.Where(c => !disallowedColors.Contains(c)).ToList();
                if (playerFreeColors.Count == 0)
                    playerFreeColors = freeColors;

                pHouseInfo.RandomizeColor(pInfo, playerFreeColors, MPColors, pseudoRandom);

                int actualColorId = MPColors.FindIndex(c => c.GameColorIndex == pHouseInfo.ColorIndex);
                if (actualColorId >= 0)
                    freeColors.Remove(actualColorId);

                pInfo.StartingLocation = originalStartingLocation;
            }

            return houseInfos;
        }

        /// <summary>
        /// Resolves every player's house, randomizing sides, colors and starting
        /// locations with the given generator.
        /// </summary>
        private PlayerHouseInfo[] ResolveHouses(List<TeamStartMapping> teamStartMappings, Random pseudoRandom)
        {
            if (GameModeMap.IsCoop)
            {
                foreach (PlayerInfo pInfo in Players)
                {
                    Debug.Assert(pInfo.TeamId == 1, "Co-ops should always set TeamId to 1 before lanching the game");
                    pInfo.TeamId = 1;
                }

                foreach (PlayerInfo pInfo in AIPlayers)
                {
                    Debug.Assert(pInfo.TeamId == 1, "Co-ops should always set TeamId to 1 before lanching the game");
                    pInfo.TeamId = 1;
                }
            }

            return Randomize(teamStartMappings, pseudoRandom);
        }

        private List<TeamStartMapping> GetTeamStartMappings()
        {
            if (PlayerExtraOptionsPanel == null)
                return new List<TeamStartMapping>(0);

            return PlayerExtraOptionsPanel.GetTeamStartMappings();
        }

        /// <summary>
        /// Resolves the extra houses of a co-op map, picking a side for each house
        /// whose side is random. Returns null when the map is not a co-op map.
        /// </summary>
        private CoopSetup ResolveCoopSetup(Random pseudoRandom)
        {
            if (!GameModeMap.IsCoop)
                return null;

            CoopHouse ResolveHouse(CoopHouseInfo house)
                => new(house.Side == -1 ? pseudoRandom.Next(0, SideCount) : house.Side, house.Color, house.StartingLocation);

            CoopMapInfo coopInfo = GameModeMap.CoopInfo;

            // Allies are resolved before enemies so that random sides come out the same on every client.
            List<CoopHouse> allyHouses = coopInfo.AllyHouses.Select(ResolveHouse).ToList();
            List<CoopHouse> enemyHouses = coopInfo.EnemyHouses.Select(ResolveHouse).ToList();

            return new CoopSetup
            {
                DifficultyLevel = GetCurrentCoopDifficultyLevel(),
                AllyHouses = allyHouses,
                EnemyHouses = enemyHouses,
            };
        }

        /// <summary>
        /// Builds the request that launches the game for the current lobby state.
        /// </summary>
        private MatchLaunchRequest BuildMatchRequest(PlayerHouseInfo[] houseInfos, List<TeamStartMapping> teamStartMappings,
            CoopSetup coopSetup, Dictionary<int, int> stackedStartingWaypoints, IniFile spawnMap)
        {
            int GetTeamId(PlayerInfo player, PlayerHouseInfo houseInfo)
            {
                if (player.TeamId > 0)
                    return player.TeamId;

                return teamStartMappings.Find(mapping => mapping.StartingWaypoint == houseInfo.StartingWaypoint)?.TeamId ?? 0;
            }

            int? GetStackedStartingWaypoint(int houseIndex)
                => stackedStartingWaypoints.TryGetValue(houseIndex, out int waypoint) ? waypoint : null;

            // Write the effective in-game names to spawn.ini. The lobby name is kept
            // as an identity copy because the "load game" check and the game loading
            // lobbies match players against it.
            bool useCustomNames = ClientConfiguration.Instance.UseCustomNameSyncSpawnIni;
            string localPlayerName = PlayerNameOptionsPanel?.GetEffectiveLocalName() ?? ProgramConstants.PLAYERNAME;

            var humans = new List<HumanHouse>(Players.Count);

            for (int pId = 0; pId < Players.Count; pId++)
            {
                PlayerInfo player = Players[pId];
                PlayerHouseInfo houseInfo = houseInfos[pId];
                string effectiveName = player.Name == ProgramConstants.PLAYERNAME
                    ? localPlayerName
                    : PlayerNameOptionsPanel?.GetEffectivePlayerName(player.Name) ?? player.Name;

                humans.Add(new HumanHouse
                {
                    Name = effectiveName,
                    LobbyName = useCustomNames && effectiveName != player.Name ? player.Name : string.Empty,
                    InternalSideIndex = houseInfo.InternalSideIndex,
                    ColorIndex = houseInfo.ColorIndex,
                    StartingWaypoint = houseInfo.StartingWaypoint,
                    StackedStartingWaypoint = GetStackedStartingWaypoint(pId),
                    TeamId = GetTeamId(player, houseInfo),
                    IsSpectator = houseInfo.IsSpectator,
                    IpAddress = player.Name == ProgramConstants.PLAYERNAME ? string.Empty : GetIPAddressForPlayer(player),
                    Port = player.Port,
                });
            }

            var aiHouses = new List<AIHouse>(AIPlayers.Count);

            for (int aiId = 0; aiId < AIPlayers.Count; aiId++)
            {
                PlayerInfo aiPlayer = AIPlayers[aiId];
                PlayerHouseInfo houseInfo = houseInfos[Players.Count + aiId];

                aiHouses.Add(new AIHouse
                {
                    InternalSideIndex = houseInfo.InternalSideIndex,
                    ColorIndex = houseInfo.ColorIndex,
                    StartingWaypoint = houseInfo.StartingWaypoint,
                    StackedStartingWaypoint = GetStackedStartingWaypoint(Players.Count + aiId),
                    TeamId = GetTeamId(aiPlayer, houseInfo),
                    HandicapLevel = aiPlayer.HouseHandicapAILevel,
                });
            }

            int localIndex = Players.FindIndex(c => c.Name == ProgramConstants.PLAYERNAME);
            List<SpawnOptionLayer> optionLayers = GetSpawnOptionLayers();

            // The spawner displays UIGameMode and UIMapName inside the game, where no
            // translation catalogue is available. Write the localized names there when
            // UseMapsTranslationSyncSpawnIni is enabled, otherwise fall back to the
            // untranslated values.
            bool localizeSpawnIniNames = ClientConfiguration.Instance.UseMapsTranslationSyncSpawnIni;

            return new MatchLaunchRequest
            {
                SpawnMap = spawnMap,
                LocalPlayerName = localPlayerName,
                LocalPlayerLobbyName = useCustomNames ? ProgramConstants.PLAYERNAME : string.Empty,
                Humans = humans,
                AIs = aiHouses,
                ColorOrder = MPColors.OrderBy(mpc => mpc.GameColorIndex).Select(mpc => mpc.GameColorIndex).ToList(),
                Seed = RandomSeed,
                UIGameMode = localizeSpawnIniNames ? GameMode.UIName : GameMode.UntranslatedUIName,
                UIGameModeOriginal = localizeSpawnIniNames ? GameMode.UntranslatedUIName : null,
                UIMapName = localizeSpawnIniNames ? Map.Name : Map.UntranslatedName,
                UIMapNameOriginal = localizeSpawnIniNames ? Map.UntranslatedName : null,
                // needed for translation in game loading lobbies
                MapID = Map.Official ? Map.BaseFilePath : null,
                CustomLoadScreen = LoadingScreenController.GetLoadScreenName(houseInfos[localIndex].InternalSideIndex.ToString()),
                CoachMode = GetPvPTeamCount() > 1,
                DisableAutoSurrender = GetGameType() == GameType.Coop,
                CoopDifficultyLevel = GetCurrentCoopDifficultyLevel(),
                Network = GetMatchNetwork(),
                OptionLayers = optionLayers,
                ExtraSections = GetMissionIniOptionSections(),
                CooperativeLoadScreenEnabled = Map.CooperativeLoadScreenEnabled,
                CooperativeLoadScreen = Map.CooperativeLoadScreen,
                CooperativeLoadScreenPallet = Map.CooperativeLoadScreenPallet,
                SpawnIniBriefing = ResolveSpawnIniBriefing(),
                MapSettings = new MatchMapSettings
                {
                    Credits = Map.Credits != -1 ? Map.Credits : null,
                    UnitCount = Map.UnitCount != -1 ? Map.UnitCount : null,
                    NeutralHouseColor = Map.NeutralHouseColor > -1 ? Map.NeutralHouseColor : null,
                    SpecialHouseColor = Map.SpecialHouseColor > -1 ? Map.SpecialHouseColor : null,
                    Bases = Map.Bases > -1 ? Convert.ToBoolean(Map.Bases) : null,
                },
                Coop = coopSetup,
                MapSHA1 = Map.SHA1,
                BroadcastedGameOptionValues = GetPackedGameOptionValuesString(),
                Recording = ReplayManager.CreateRecording(optionLayers, Map.UntranslatedName),
            };
        }

        /// <summary>
        /// Returns the map briefing to write into spawn.ini, or null when there is none.
        /// </summary>
        private string ResolveSpawnIniBriefing()
        {
            try
            {
                string briefing = Map?.SpawnIniBriefing;

                if (string.IsNullOrWhiteSpace(briefing) && Map != null)
                {
                    try
                    {
                        IniFile mapIni = Map.GetMapIni();
                        briefing = mapIni.GetStringValue("Basic", "SpawnIniBriefing", string.Empty).FromIniString();
                    }
                    catch (Exception ex)
                    {
                        Logger.Log("Could not read SpawnIniBriefing from map INI: " + ex.ToString());
                    }
                }

                return string.IsNullOrWhiteSpace(briefing) ? null : briefing;
            }
            catch (Exception ex)
            {
                Logger.Log("Failed to resolve spawnmap.ini Briefing: " + ex.ToString());
                return null;
            }
        }

        /// <summary>
        /// Returns the mission INI options forced by the game mode and the map as whole
        /// spawn.ini sections.
        /// </summary>
        private List<SpawnIniSection> GetMissionIniOptionSections()
        {
            var sections = new List<SpawnIniSection>();

            void AddOptions(IEnumerable<MissionIniOption> options)
            {
                foreach (MissionIniOption option in options)
                {
                    if (option.Direction != MissionIniOptionDirection.Spawn)
                        continue;

                    List<SpawnOption> spawnOptions = option.KeyValues
                        .Select(kv => new SpawnOption(kv.Key, kv.Value))
                        .ToList();

                    sections.Add(new SpawnIniSection(option.TargetSection, spawnOptions));
                }
            }

            AddOptions(GameMode.MissionIniOptions);
            AddOptions(Map.MissionIniOptions);

            return sections;
        }

        /// <summary>
        /// Returns the mod-defined spawn.ini settings in the order they are applied:
        /// the lobby's options, then the options forced globally, by the game mode and by the map.
        /// </summary>
        private List<SpawnOptionLayer> GetSpawnOptionLayers()
        {
            static List<SpawnOption> ToSpawnOptions(IEnumerable<KeyValuePair<string, string>> options)
                => options.Select(option => new SpawnOption(option.Key, option.Value)).ToList();

            var lobbyOptions = new List<SpawnOption>();

            foreach (IGameSessionSetting setting in CheckBoxes.Cast<IGameSessionSetting>()
                .Concat(DropDowns).Concat(TrackBars).Concat(TextBoxes))
                lobbyOptions.AddRange(setting.GetSpawnIniOptions());

            const string forcedOptionsSection = "ForcedSpawnIniOptions";
            List<string> forcedKeys = GameOptionsIni.GetSectionKeys(forcedOptionsSection) ?? new List<string>(0);
            List<SpawnOption> forcedOptions = forcedKeys
                .Select(key => new SpawnOption(key, GameOptionsIni.GetStringValue(forcedOptionsSection, key, string.Empty)))
                .ToList();

            return
            [
                new SpawnOptionLayer("Game options", lobbyOptions),
                new SpawnOptionLayer("GameOptions.ini [" + forcedOptionsSection + "]", forcedOptions),
                new SpawnOptionLayer("Game mode " + GameMode.Name, ToSpawnOptions(GameMode.GetForcedSpawnIniOptions())),
                new SpawnOptionLayer("Map " + Map.UntranslatedName, ToSpawnOptions(Map.GetForcedSpawnIniOptions())),
            ];
        }

        /// <summary>
        /// Returns the number of teams with human players in them.
        /// Does not count spectators and human players that don't have a team set.
        /// </summary>
        /// <returns>The number of human player teams in the game.</returns>
        private int GetPvPTeamCount()
        {
            int[] teamPlayerCounts = new int[4];
            int playerTeamCount = 0;

            foreach (PlayerInfo pInfo in Players)
            {
                if (pInfo.IsAI || IsPlayerSpectator(pInfo))
                    continue;

                if (pInfo.TeamId > 0)
                {
                    teamPlayerCounts[pInfo.TeamId - 1]++;
                    if (teamPlayerCounts[pInfo.TeamId - 1] == 2)
                        playerTeamCount++;
                }
            }

            return playerTeamCount;
        }

        /// <summary>
        /// Checks whether the specified player has selected Spectator as their side.
        /// </summary>
        /// <param name="pInfo">The player.</param>
        /// <returns>True if the player is a spectator, otherwise false.</returns>
        protected bool IsPlayerSpectator(PlayerInfo pInfo)
        {
            if (pInfo.SideId == GetSpectatorSideIndex())
                return true;

            return false;
        }

        protected virtual string GetIPAddressForPlayer(PlayerInfo player) => "0.0.0.0";

        /// <summary>
        /// Returns the network settings the game uses, or null for a local game.
        /// </summary>
        protected virtual MatchNetwork GetMatchNetwork() => null;

        private void InitializeMatchStatistics(PlayerHouseInfo[] houseInfos)
        {
            matchStatistics = new MatchStatistics(ProgramConstants.GAME_VERSION, UniqueGameID,
                Map.UntranslatedName, GameMode.UntranslatedUIName, Players.Count, GameModeMap.IsCoop);

            bool isValidForStar = true;
            foreach (GameLobbyCheckBox checkBox in CheckBoxes)
            {
                if (!checkBox.AllowScoring)
                {
                    isValidForStar = false;
                    break;
                }
            }
            foreach (GameLobbyDropDown dropDown in DropDowns)
            {
                if (!dropDown.AllowScoring)
                {
                    isValidForStar = false;
                    break;
                }
            }

            matchStatistics.IsValidForStar = isValidForStar;

            for (int pId = 0; pId < Players.Count; pId++)
            {
                PlayerInfo pInfo = Players[pId];
                matchStatistics.AddPlayer(pInfo.Name, pInfo.Name == ProgramConstants.PLAYERNAME,
                    false, pInfo.SideId == SideCount + RandomSelectorCount, houseInfos[pId].SideIndex + 1, pInfo.TeamId,
                    MPColors.FindIndex(c => c.GameColorIndex == houseInfos[pId].ColorIndex), 10);
            }

            for (int aiId = 0; aiId < AIPlayers.Count; aiId++)
            {
                var pHouseInfo = houseInfos[Players.Count + aiId];
                PlayerInfo aiInfo = AIPlayers[aiId];
                matchStatistics.AddPlayer("Computer", false, true, false,
                    pHouseInfo.SideIndex + 1, aiInfo.TeamId,
                    MPColors.FindIndex(c => c.GameColorIndex == pHouseInfo.ColorIndex),
                    aiInfo.AILevel);
            }
        }

        /// <summary>
        /// Builds the contents of spawnmap.ini and copies the map's supplemental files.
        /// </summary>
        /// <param name="stackedStartingWaypoints">The waypoints given to houses that share
        /// a starting location, by house index.</param>
        private IniFile BuildSpawnMap(PlayerHouseInfo[] houseInfos, Random pseudoRandom, out Dictionary<int, int> stackedStartingWaypoints)
        {
            DeleteSupplementalMapFiles();

            Logger.Log("Loading map INI from " + Map.CompleteFilePath);

            IniFile mapIni = Map.GetMapIni();

            IniFile globalCodeIni = new IniFile(SafePath.CombineFilePath(ProgramConstants.GamePath, "INI", "Map Code", "GlobalCode.ini"));

            foreach (IniFile iniFile in GameMode.GetMapRulesIniFiles(pseudoRandom))
                MapCodeHelper.ApplyMapCode(mapIni, iniFile);

            MapCodeHelper.ApplyMapCode(mapIni, globalCodeIni);

            GameMode.ApplyMissionIniOptionsToMapIni(mapIni);
            Map.ApplyMissionIniOptionsToMapIni(mapIni);

            if (isMultiplayer)
            {
                IniFile mpGlobalCodeIni = new IniFile(SafePath.CombineFilePath(ProgramConstants.GamePath, "INI", "Map Code", "MultiplayerGlobalCode.ini"));
                MapCodeHelper.ApplyMapCode(mapIni, mpGlobalCodeIni);
            }
            else
            {
                // Avoid writing the original filename to spawnmap.ini MP games, as it may vary between systems, e.g., when a host uploads a map while other players in game might download it with a diffrent filename.
                // This inconsistency can result in differing spawnmap.ini files among players, causing desyncs in CnCNet YR games.
                // Theoretically it can be useful for some singleplayer campaign tracking
                // But it isn't currently used by any CnCNet game or mod
                // The code below only applies to the single player case
                string mapIniFileName = Path.GetFileName(mapIni.FilePath);
                mapIni.SetStringValue("Basic", "OriginalFilename", mapIniFileName);
            }

            if (GameMode.UseDifficultyDropDown == true && ddDifficulty != null && ddDifficulty.SelectedIndex >= 0)
            { 
                var filePath = string.Empty;

                try
                {
                    filePath = ClientConfiguration.Instance.CoopDifficultyINIPaths[ddDifficulty.SelectedIndex];
                }
                catch (IndexOutOfRangeException)
                {
                    Logger.Log($"CoopDifficultyINIPaths does not contain file path for difficulty index {ddDifficulty.SelectedIndex}");
                }

                IniFile difficultyIni = new IniFile(filePath);
                MapCodeHelper.ApplyMapCode(mapIni, difficultyIni);
            }

            foreach (GameLobbyCheckBox checkBox in CheckBoxes)
                checkBox.ApplyMapCode(mapIni, GameMode);

            foreach (GameLobbyDropDown dropDown in DropDowns)
                dropDown.ApplyMapCode(mapIni, GameMode);

            foreach (GameLobbyTrackbar trackBar in TrackBars)
                trackBar.ApplyMapCode(mapIni, GameMode);

            foreach (GameLobbyTextBox textBox in TextBoxes)
                textBox.ApplyMapCode(mapIni, GameMode);

            mapIni.MoveSectionToFirst("MultiplayerDialogSettings"); // Required by YR

            CopySupplementalMapFiles(mapIni);

            stackedStartingWaypoints = ResolveStackedStartingLocations(mapIni, houseInfos);

            return mapIni;
        }

        /// <summary>
        /// Some mods require that .map files also have supplemental files copied over with the spawnmap.ini.
        /// 
        /// This function scans the directory containing the map file and looks for other files with the
        /// same base filename as the map file that are allowed by the client configuration.
        /// Those files are then copied to the game base path with the base filename of "spawnmap.EXT".
        /// </summary>
        /// <param name="mapIni"></param>
        private void CopySupplementalMapFiles(IniFile mapIni)
        {
            var mapFileInfo = new FileInfo(mapIni.FilePath);
            string mapFileBaseName = Path.GetFileNameWithoutExtension(mapFileInfo.Name);

            IEnumerable<string> supplementalMapFiles = GetSupplementalMapFiles(mapFileInfo.DirectoryName, mapFileBaseName).ToList();
            if (!supplementalMapFiles.Any())
                return;

            List<string> supplementalFileNames = new();
            foreach (string file in supplementalMapFiles)
            {
                try
                {
                    // Copy each supplemental file
                    string supplementalFileName = $"spawnmap{Path.GetExtension(file)}";
                    File.Copy(file, SafePath.CombineFilePath(ProgramConstants.GamePath, supplementalFileName), true);
                    supplementalFileNames.Add(supplementalFileName);
                }
                catch (Exception ex)
                {
                    string errorMessage = "Unable to copy supplemental map file".L10N("Client:Main:SupplementalFileCopyError") + $" {file}";
                    Logger.Log(errorMessage);
                    Logger.Log(ex.ToString());
                    XNAMessageBox.Show(WindowManager, "Error".L10N("Client:Main:Error"), errorMessage);

                }
            }

            // Write the supplemental map files to the INI (eventual spawnmap.ini)
            mapIni.SetStringValue("Basic", "SupplementalFiles", string.Join(",", supplementalFileNames));
        }

        /// <summary>
        /// Delete all supplemental map files from last spawn
        /// </summary>
        private void DeleteSupplementalMapFiles()
        {
            IEnumerable<string> supplementalMapFilePaths = GetSupplementalMapFiles(ProgramConstants.GamePath, "spawnmap").ToList();
            if (!supplementalMapFilePaths.Any())
                return;

            foreach (string supplementalMapFilename in supplementalMapFilePaths)
            {
                try
                {
                    File.Delete(supplementalMapFilename);
                }
                catch (Exception ex)
                {
                    string errorMessage = "Unable to delete supplemental map file".L10N("Client:Main:SupplementalFileDeleteError") + $" {supplementalMapFilename}";
                    Logger.Log(errorMessage);
                    Logger.Log(ex.ToString());
                    XNAMessageBox.Show(WindowManager, "Error".L10N("Client:Main:Error"), errorMessage);
                }
            }
        }

        private static IEnumerable<string> GetSupplementalMapFiles(string basePath, string baseFileName)
        {
            // Get the supplemental file names for allowable extensions
            var supplementalMapFileNames = ClientConfiguration.Instance.SupplementalMapFileExtensions
                .Select(ext => $"{baseFileName}.{ext}")
                .ToList();

            if (!supplementalMapFileNames.Any())
                return new List<string>();

            // Get full file paths for all possible supplemental files
            return Directory.GetFiles(basePath, $"{baseFileName}.*")
                .Where(f => supplementalMapFileNames.Contains(Path.GetFileName(f)));
        }

        /// <summary>
        /// Makes room on the map for houses that share a starting location.
        /// Returns the waypoint given to each such house, by house index.
        /// </summary>
        private Dictionary<int, int> ResolveStackedStartingLocations(IniFile mapIni, PlayerHouseInfo[] houseInfos)
        {
            var stackedStartingWaypoints = new Dictionary<int, int>();

            if (RemoveStartingLocations)
            {
                if (GameModeMap.EnforceMaxPlayers)
                    return stackedStartingWaypoints;

                // All random starting locations given by the game
                IniSection waypointSection = mapIni.GetSection("Waypoints");
                if (waypointSection == null)
                    return stackedStartingWaypoints;

                // TODO implement IniSection.RemoveKey in Rampastring.Tools, then
                // remove implementation that depends on internal implementation
                // of IniSection
                for (int i = 0; i <= 7; i++)
                {
                    int index = waypointSection.Keys.FindIndex(k => !string.IsNullOrEmpty(k.Key) && k.Key == i.ToString());
                    if (index > -1)
                        waypointSection.Keys.RemoveAt(index);
                }
            }

            // Multiple players cannot properly share the same starting location
            // without breaking the SpawnX house logic that pre-placed objects depend on

            // To work around this, we add new starting locations that just point
            // to the same cell coordinates as existing stacked starting locations
            // and make additional players in the same start loc start from the new
            // starting locations instead.

            // As an additional restriction, players can only start from waypoints 0 to 7.
            // That means that if the map already has too many starting waypoints,
            // we need to move existing (but un-occupied) starting waypoints to point
            // to the stacked locations so we can spawn the players there.


            // Check for stacked starting locations (locations with more than 1 player on it)
            bool[] startingLocationUsed = new bool[MAX_PLAYER_COUNT];
            bool stackedStartingLocations = false;
            foreach (PlayerHouseInfo houseInfo in houseInfos)
            {
                if (houseInfo.RealStartingWaypoint > -1)
                {
                    startingLocationUsed[houseInfo.RealStartingWaypoint] = true;

                    // If assigned starting waypoint is unknown while the real
                    // starting location is known, it means that
                    // the location is shared with another player
                    if (houseInfo.StartingWaypoint == -1)
                    {
                        stackedStartingLocations = true;
                    }
                }
            }

            // If any starting location is stacked, re-arrange all starting locations
            // so that unused starting locations are removed and made to point at used
            // starting locations
            if (!stackedStartingLocations)
                return stackedStartingWaypoints;

            // For each player, check if they're sharing the starting location
            // with someone else
            // If they are, find an unused waypoint and assign their
            // starting location to match that
            for (int pId = 0; pId < houseInfos.Length; pId++)
            {
                PlayerHouseInfo houseInfo = houseInfos[pId];

                if (houseInfo.RealStartingWaypoint > -1 &&
                    houseInfo.StartingWaypoint == -1)
                {
                    // Find first unused starting location index
                    int unusedLocation = -1;
                    for (int i = 0; i < startingLocationUsed.Length; i++)
                    {
                        if (!startingLocationUsed[i])
                        {
                            unusedLocation = i;
                            startingLocationUsed[i] = true;
                            break;
                        }
                    }

                    mapIni.SetIntValue("Waypoints", unusedLocation.ToString(),
                        mapIni.GetIntValue("Waypoints", houseInfo.RealStartingWaypoint.ToString(), 0));
                    stackedStartingWaypoints[pId] = unusedLocation;
                }
            }

            return stackedStartingWaypoints;
        }

        /// <summary>
        /// Builds the launch request, writes the spawn files, initializes statistics and
        /// starts the game process.
        /// </summary>
        protected virtual void StartGame()
        {
            // Every client draws from this generator in the same order, so the order of the calls below matters.
            Random pseudoRandom = new Random(RandomSeed);

            List<TeamStartMapping> teamStartMappings = GetTeamStartMappings();
            PlayerHouseInfo[] houseInfos = ResolveHouses(teamStartMappings, pseudoRandom);
            CoopSetup coopSetup = ResolveCoopSetup(pseudoRandom);
            InitializeMatchStatistics(houseInfos);
            IniFile spawnMap = BuildSpawnMap(houseInfos, pseudoRandom, out Dictionary<int, int> stackedStartingWaypoints);

            MatchLaunchRequest request = BuildMatchRequest(houseInfos, teamStartMappings, coopSetup, stackedStartingWaypoints, spawnMap);

            // Multiplayer matches can be saved, so keep their request until we know whether they were.
            DateTime launchedAt = DateTime.Now;

            if (isMultiplayer)
                SavedMatchStore.RecordLaunch(request);

            LaunchResult result = GameSessionManager.Launcher.Launch(request);

            if (result.Succeeded)
            {
                result.Session.WhenEnded(_ =>
                {
                    if (isMultiplayer)
                        SavedMatchStore.CompletePending(launchedAt);

                    GameProcessExited_Callback();
                });
            }
            else
            {
                LaunchErrorMessage.Show(WindowManager, result);

                if (isMultiplayer)
                    SavedMatchStore.CompletePending(launchedAt);

                // A game that didn't start is cleaned up as if it had exited.
                matchStatistics = null;
                GameProcessExited_Callback();
            }

            UpdateDiscordPresence(true);
        }

        /// <summary>Starts the game, showing a lobby notice instead of crashing the client if that fails.</summary>
        protected void StartGameOrShowError()
        {
            gameProcessExitQueued = false;

            try
            {
                StartGame();
            }
            catch (Exception ex)
            {
                HandleGameStartFailure(ex);
            }
        }

        private void HandleGameStartFailure(Exception ex)
        {
            Logger.Log($"Launching the game failed: {ex}");

            // A game process that started, or whose exit is already queued, runs GameProcessExited by itself.
            if (GameSessionManager.IsGameRunning || gameProcessExitQueued)
                return;

            // No match was played, so keep it out of the statistics.
            matchStatistics = null;
            GameProcessExited();

            AddNotice(string.Format("Failed to launch the game: {0}".L10N("Client:Main:GameLaunchFailed"), ex.Message), Color.Red);
        }

        private void GameProcessExited_Callback()
        {
            gameProcessExitQueued = true;
            AddCallback(new Action(GameProcessExited), null);
        }

        protected virtual void GameProcessExited()
        {
            Logger.Log("GameProcessExited: Parsing statistics.");

            matchStatistics?.ParseStatistics(ProgramConstants.GamePath, ClientConfiguration.Instance.LocalGame, false);

            Logger.Log("GameProcessExited: Adding match to statistics.");

            StatisticsManager.Instance.AddMatchAndSaveDatabase(true, matchStatistics);

            // Clear the saved match so a later call of this method without a new StartGame doesn't add it to the statistics database again
            matchStatistics = null;

            ClearReadyStatuses();

            CopyPlayerDataToUI();

            UpdateDiscordPresence(true);

            ReplayManager.Prune();
        }

        /// <summary>
        /// "Copies" player information from the UI to internal memory,
        /// applying users' player options changes.
        /// </summary>
        protected virtual void CopyPlayerDataFromUI(object sender, EventArgs e)
        {
            if (PlayerUpdatingInProgress)
                return;

            var senderDropDown = (XNADropDown)sender;
            if ((bool)senderDropDown.Tag)
                ClearReadyStatuses();

            var oldSideId = Players.Find(p => p.Name == ProgramConstants.PLAYERNAME)?.SideId;

            if (Players.Count > MAX_PLAYER_COUNT)
                throw new Exception($"Player count exceeds maximum of {MAX_PLAYER_COUNT}. How could this happen?");

            for (int pId = 0; pId < Players.Count; pId++)
            {
                PlayerInfo pInfo = Players[pId];

                pInfo.ColorId = ddPlayerColors[pId].SelectedIndex;
                pInfo.SideId = ddPlayerSides[pId].SelectedIndex;
                pInfo.StartingLocation = ddPlayerStarts[pId].SelectedIndex;
                pInfo.TeamId = ddPlayerTeams[pId].SelectedIndex;

                if (pInfo.SideId == SideCount + RandomSelectorCount)
                    pInfo.StartingLocation = 0;

                XNADropDown ddName = ddPlayerNames[pId];

                switch (ddName.SelectedIndex)
                {
                    case 0:
                        break;
                    case 1:
                        ddName.SelectedIndex = 0;
                        break;
                    case 2:
                        KickPlayer(pId);
                        break;
                    case 3:
                        BanPlayer(pId);
                        break;
                }
            }

            AIPlayers.Clear();
            for (int cmbId = Players.Count; cmbId < MAX_PLAYER_COUNT; cmbId++)
            {
                XNADropDown dd = ddPlayerNames[cmbId];
                dd.Items[0].Text = "-";

                if (dd.SelectedIndex < 1)
                    continue;

                PlayerInfo aiPlayer = new PlayerInfo
                {
                    Name = dd.Items[dd.SelectedIndex].Text,
                    AILevel = dd.SelectedIndex - 1,
                    SideId = Math.Max(ddPlayerSides[cmbId].SelectedIndex, 0),
                    ColorId = Math.Max(ddPlayerColors[cmbId].SelectedIndex, 0),
                    StartingLocation = Math.Max(ddPlayerStarts[cmbId].SelectedIndex, 0),
                    TeamId = Map != null && GameModeMap.IsCoop ? 1 : Math.Max(ddPlayerTeams[cmbId].SelectedIndex, 0),
                    IsAI = true
                };

                AIPlayers.Add(aiPlayer);
            }

            UpdateFormatPainterPlayerCount();
            CopyPlayerDataToUI();
            CheckDisallowedSides();
            CheckDisallowedColors();
            CopyPlayerDataToUI();
            btnLaunchGame.SetRank(GetRank());

            if (oldSideId != Players.Find(p => p.Name == ProgramConstants.PLAYERNAME)?.SideId)
                UpdateDiscordPresence();
        }

        /// <summary>
        /// Sets the ready status of all non-host human players to false.
        /// </summary>
        /// <param name="resetAutoReady">If set, players with autoready enabled are reset as well.</param>
        protected void ClearReadyStatuses(bool resetAutoReady = false)
        {
            for (int i = 1; i < Players.Count; i++)
            {
                if (resetAutoReady || !Players[i].AutoReady || Players[i].IsInGame)
                    Players[i].Ready = false;
            }
        }

        private bool CanRightClickMultiplayer(XNADropDownItem selectedPlayer)
        {
            return selectedPlayer != null &&
                   selectedPlayer.Text != ProgramConstants.PLAYERNAME &&
                   !ProgramConstants.AI_PLAYER_NAMES.Contains(selectedPlayer.Text);
        }

        private void MultiplayerName_RightClick(object sender, EventArgs e)
        {
            var selectedPlayer = ((XNADropDown)sender).SelectedItem;
            if (!CanRightClickMultiplayer(selectedPlayer))
                return;

            if (selectedPlayer == null ||
                selectedPlayer.Text == ProgramConstants.PLAYERNAME)
            {
                return;
            }

            MultiplayerNameRightClicked?.Invoke(this, new MultiplayerNameRightClickedEventArgs(selectedPlayer.Text));
        }

        /// <summary>
        /// Applies player information changes done in memory to the UI.
        /// </summary>
        protected virtual void CopyPlayerDataToUI()
        {
            PlayerUpdatingInProgress = true;

            bool allowOptionsChange = AllowPlayerOptionsChange();
            var playerExtraOptions = GetPlayerExtraOptions();
            bool requireStartingLocationForSideSelection = GameModeMap?.RequireStartingLocationForSideSelection == true &&
                !(GameModeMap.ForceRandomStartLocations || playerExtraOptions.IsForceRandomStarts);

            if (Players.Count > MAX_PLAYER_COUNT)
                throw new Exception($"Player count exceeds maximum of {MAX_PLAYER_COUNT}. How could this happen?");

            // Human players
            for (int pId = 0; pId < Players.Count; pId++)
            {
                PlayerInfo pInfo = Players[pId];

                pInfo.Index = pId;

                XNADropDown ddPlayerName = ddPlayerNames[pId];
                ddPlayerName.Items[0].Text = pInfo.Name;
                ddPlayerName.Items[1].Text = string.Empty;
                ddPlayerName.Items[2].Text = "Kick".L10N("Client:Main:Kick");
                ddPlayerName.Items[3].Text = "Ban".L10N("Client:Main:Ban");
                ddPlayerName.SelectedIndex = 0;
                ddPlayerName.AllowDropDown = false;

                bool allowPlayerOptionsChange = allowOptionsChange || pInfo.Name == ProgramConstants.PLAYERNAME;
                bool canChooseSide = !requireStartingLocationForSideSelection || pInfo.StartingLocation > 0 ||
                    (GameModeMap?.IsCoop == true && GameModeMap.AllowCoopSpectators && IsPlayerSpectator(pInfo));

                ddPlayerSides[pId].SelectedIndex = pInfo.SideId;
                ddPlayerSides[pId].AllowDropDown = !playerExtraOptions.IsForceRandomSides && allowPlayerOptionsChange && canChooseSide;

                ddPlayerColors[pId].SelectedIndex = pInfo.ColorId;
                ddPlayerColors[pId].AllowDropDown = !playerExtraOptions.IsForceRandomColors && allowPlayerOptionsChange;

                ddPlayerStarts[pId].SelectedIndex = pInfo.StartingLocation;

                ddPlayerTeams[pId].SelectedIndex = pInfo.TeamId;
                if (GameModeMap != null)
                {
                    ddPlayerTeams[pId].AllowDropDown = !playerExtraOptions.IsForceNoTeams && allowPlayerOptionsChange && !GameModeMap.IsCoop && !GameModeMap.ForceNoTeams;
                    ddPlayerStarts[pId].AllowDropDown = !playerExtraOptions.IsForceRandomStarts && allowPlayerOptionsChange && !GameModeMap.ForceRandomStartLocations;
                }
            }

            // AI players
            for (int aiId = 0; aiId < AIPlayers.Count; aiId++)
            {
                PlayerInfo aiInfo = AIPlayers[aiId];

                int index = Players.Count + aiId;
                bool canChooseSide = !requireStartingLocationForSideSelection || aiInfo.StartingLocation > 0;

                aiInfo.Index = index;

                XNADropDown ddPlayerName = ddPlayerNames[index];
                ddPlayerName.Items[0].Text = "-";
                ddPlayerName.Items[1].Text = ProgramConstants.AI_PLAYER_NAMES[0];
                ddPlayerName.Items[2].Text = ProgramConstants.AI_PLAYER_NAMES[1];
                ddPlayerName.Items[3].Text = ProgramConstants.AI_PLAYER_NAMES[2];
                ddPlayerName.SelectedIndex = 1 + aiInfo.AILevel;
                ddPlayerName.AllowDropDown = allowOptionsChange;

                ddPlayerSides[index].SelectedIndex = aiInfo.SideId;
                ddPlayerSides[index].AllowDropDown = !playerExtraOptions.IsForceRandomSides && allowOptionsChange && canChooseSide;

                ddPlayerColors[index].SelectedIndex = aiInfo.ColorId;
                ddPlayerColors[index].AllowDropDown = !playerExtraOptions.IsForceRandomColors && allowOptionsChange;

                ddPlayerStarts[index].SelectedIndex = aiInfo.StartingLocation;

                ddPlayerTeams[index].SelectedIndex = aiInfo.TeamId;

                if (GameModeMap != null)
                {
                    ddPlayerTeams[index].AllowDropDown = !playerExtraOptions.IsForceNoTeams && allowOptionsChange && !GameModeMap.IsCoop && !GameModeMap.ForceNoTeams;
                    ddPlayerStarts[index].AllowDropDown = !playerExtraOptions.IsForceRandomStarts && allowOptionsChange && !GameModeMap.ForceRandomStartLocations;
                }
            }

            // Unused player slots
            for (int ddIndex = Players.Count + AIPlayers.Count; ddIndex < MAX_PLAYER_COUNT; ddIndex++)
            {
                XNADropDown ddPlayerName = ddPlayerNames[ddIndex];
                ddPlayerName.AllowDropDown = false;
                ddPlayerName.Items[0].Text = string.Empty;
                ddPlayerName.Items[1].Text = ProgramConstants.AI_PLAYER_NAMES[0];
                ddPlayerName.Items[2].Text = ProgramConstants.AI_PLAYER_NAMES[1];
                ddPlayerName.Items[3].Text = ProgramConstants.AI_PLAYER_NAMES[2];
                ddPlayerName.SelectedIndex = 0;

                ddPlayerSides[ddIndex].SelectedIndex = -1;
                ddPlayerSides[ddIndex].AllowDropDown = false;

                ddPlayerColors[ddIndex].SelectedIndex = -1;
                ddPlayerColors[ddIndex].AllowDropDown = false;

                ddPlayerStarts[ddIndex].SelectedIndex = -1;
                ddPlayerStarts[ddIndex].AllowDropDown = false;

                ddPlayerTeams[ddIndex].SelectedIndex = -1;
                ddPlayerTeams[ddIndex].AllowDropDown = false;
            }

            if (allowOptionsChange && Players.Count + AIPlayers.Count < MAX_PLAYER_COUNT)
                ddPlayerNames[Players.Count + AIPlayers.Count].AllowDropDown = true;

            MapPreviewBox.UpdateStartingLocationTexts();
            UpdateMapPreviewBoxEnabledStatus();

            CheckDisallowedSides();

            PlayerUpdatingInProgress = false;

            PlayerNameOptionsPanel?.UpdateLobbyName();
            PlayerNameOptionsPanel?.UpdateOtherPlayers(Players.ConvertAll(p => p.Name));
        }

        /// <summary>
        /// Updates the enabled status of starting location selectors
        /// in the map preview box.
        /// </summary>
        protected abstract void UpdateMapPreviewBoxEnabledStatus();

        /// <summary>
        /// Override this in a derived class to kick players.
        /// </summary>
        /// <param name="playerIndex">The index of the player that should be kicked.</param>
        protected virtual void KickPlayer(int playerIndex)
        {
            // Do nothing by default
        }

        /// <summary>
        /// Override this in a derived class to ban players.
        /// </summary>
        /// <param name="playerIndex">The index of the player that should be banned.</param>
        protected virtual void BanPlayer(int playerIndex)
        {
            // Do nothing by default
        }

        /// <summary>
        /// Updates the map information labels such as name and author.
        /// </summary>
        protected virtual void SetMapLabels()
        {
            if (GameMode == null || Map == null)
            {
                lblMapName.Text = "Map: Unknown".L10N("Client:Main:MapUnknown");
                lblMapAuthor.Text = "By Unknown Author".L10N("Client:Main:AuthorByUnknown");
                lblGameMode.Text = "Game mode: Unknown".L10N("Client:Main:GameModeUnknown");
                lblMapSize.Text = "Size: Not available".L10N("Client:Main:MapSizeUnknown");
                return;
            }

            lblMapName.Text = "Map:".L10N("Client:Main:Map") + " " + Renderer.GetSafeString(Map.Name, lblMapName.FontIndex);
            lblMapAuthor.Text = "By".L10N("Client:Main:AuthorBy") + " " + Renderer.GetSafeString(Map.Author, lblMapAuthor.FontIndex);
            lblGameMode.Text = "Game mode:".L10N("Client:Main:GameModeLabel") + " " + GameMode.UIName;
            lblMapSize.Text = "Size:".L10N("Client:Main:MapSize") + " " + Map.GetSizeString();

            if (GameMode.UseDifficultyDropDown == true && ddDifficulty != null && ddDifficulty.SelectedIndex >= 0)
            {
                lblGameMode.Text += " (" + "Difficulty:".L10N("Client:Main:DifficultyLabel") + " " + ddDifficulty.SelectedItem.Text + ")";
            }
        }

        /// <summary>
        /// Changes the current map and game mode.
        /// </summary>
        /// <param name="gameModeMap">The new game mode map.</param>
        protected virtual void ChangeMap(GameModeMap gameModeMap)
        {
            GameModeMap = gameModeMap;

            _ = UpdateLaunchGameButtonStatus();

            SetMapLabels();

            if (GameMode == null || Map == null)
            {
                MapPreviewBox.GameModeMap = null;
                OnGameOptionChanged();
                UpdateDifficultyDropdown();
                return;
            }

            disableGameOptionUpdateBroadcast = true;

            // Clear forced options
            foreach (var ddGameOption in DropDowns)
                ddGameOption.AllowDropDown = true;

            foreach (var checkBox in CheckBoxes)
                checkBox.AllowChecking = true;

            UpdateDifficultyDropdown();

            // We could either pass the CheckBoxes and DropDowns of this class
            // to the Map and GameMode instances and let them apply their forced
            // options, or we could do it in this class with helper functions.
            // The second approach is probably clearer.

            // We use these temp lists to determine which options WERE NOT forced
            // by the map. We then return these to user-defined settings.
            // This prevents forced options from one map getting carried
            // to other maps.

            var checkBoxListClone = new List<GameLobbyCheckBox>(CheckBoxes);
            var dropDownListClone = new List<GameLobbyDropDown>(DropDowns);
            var trackBarListClone = new List<GameLobbyTrackbar>(TrackBars);
            var textBoxListClone = new List<GameLobbyTextBox>(TextBoxes);

            ApplyForcedCheckBoxOptions(checkBoxListClone, GameMode.ForcedCheckBoxValues);
            ApplyForcedCheckBoxOptions(checkBoxListClone, Map.ForcedCheckBoxValues);

            ApplyForcedDropDownOptions(dropDownListClone, GameMode.ForcedDropDownValues);
            ApplyForcedDropDownOptions(dropDownListClone, Map.ForcedDropDownValues);

            // Trackbar and text box forced options carry integer values, so they
            // share the ForcedDropDownValues lists with dropdowns; matching is
            // done by control name.
            ApplyForcedTrackBarOptions(trackBarListClone, GameMode.ForcedDropDownValues);
            ApplyForcedTrackBarOptions(trackBarListClone, Map.ForcedDropDownValues);

            ApplyForcedTextBoxOptions(textBoxListClone, GameMode.ForcedDropDownValues);
            ApplyForcedTextBoxOptions(textBoxListClone, Map.ForcedDropDownValues);

            foreach (var chkBox in checkBoxListClone)
                chkBox.Checked = chkBox.HostChecked;

            foreach (var dd in dropDownListClone)
                dd.SelectedIndex = dd.HostSelectedIndex;

            foreach (var trackBar in trackBarListClone)
            {
                trackBar.AllowChanges = true;
                trackBar.Value = trackBar.HostValue;
            }

            foreach (var textBox in textBoxListClone)
            {
                textBox.AllowChanges = true;
                textBox.Text = textBox.HostText;
            }

            // Enable all sides by default
            foreach (var ddSide in ddPlayerSides)
            {
                ddSide.Items.ForEach(item => item.Selectable = true);
            }

            // Enable all colors by default
            foreach (var ddColor in ddPlayerColors)
            {
                for (int i = 0; i < ddColor.Items.Count; i++)
                {
                    ddColor.Items[i].Selectable = true;
                    ddColor.SetItemColorEnabled(i, true);
                }
            }

            // Apply starting locations
            foreach (var ddStart in ddPlayerStarts)
            {
                ddStart.Items.Clear();

                ddStart.AddItem("???");

                int maxLocation = GameModeMap.MaxPlayers == 0 ? 0 : (GameModeMap.AllowedStartingLocations.Max() == GameModeMap.MaxPlayers ? GameModeMap.MaxPlayers : MAX_PLAYER_COUNT);
                for (int i = 1; i <= maxLocation; i++)
                {
                    if (GameModeMap.AllowedStartingLocations.Contains(i))
                        ddStart.AddItem(i.ToString());
                    else
                        ddStart.AddItem(new XNADropDownItem() { Text = i.ToString(), Selectable = false });
                }
            }


            // Check if AI players allowed
            bool AIAllowed = !GameModeMap.HumanPlayersOnly;
            foreach (var ddName in ddPlayerNames)
            {
                if (ddName.Items.Count > 3)
                {
                    ddName.Items[1].Selectable = AIAllowed;
                    ddName.Items[2].Selectable = AIAllowed;
                    ddName.Items[3].Selectable = AIAllowed;
                }
            }

            if (!AIAllowed) AIPlayers.Clear();
            IEnumerable<PlayerInfo> concatPlayerList = Players.Concat(AIPlayers).ToList();

            foreach (PlayerInfo pInfo in concatPlayerList)
            {
                if (!GameModeMap.AllowedStartingLocations.Contains(pInfo.StartingLocation) ||
                    GameModeMap.ForceRandomStartLocations)
                    pInfo.StartingLocation = 0;
                if (!GameModeMap.IsCoop && GameModeMap.ForceNoTeams)
                    pInfo.TeamId = 0;
            }


            if (GameModeMap.CoopInfo != null)
            {
                // Co-Op map disallowed color logic
                foreach (int disallowedColorIndex in GameModeMap.CoopInfo.DisallowedPlayerColors)
                {
                    if (disallowedColorIndex < 0 || disallowedColorIndex >= MPColors.Count)
                        continue;

                    foreach (var ddColor in ddPlayerColors)
                    {
                        ddColor.Items[disallowedColorIndex + 1].Selectable = false;
                        ddColor.SetItemColorEnabled(disallowedColorIndex + 1, false);
                    }

                    foreach (PlayerInfo pInfo in concatPlayerList)
                    {
                        if (pInfo.ColorId == disallowedColorIndex + 1)
                            pInfo.ColorId = 0;
                    }
                }

                // Force teams
                foreach (PlayerInfo pInfo in concatPlayerList)
                    pInfo.TeamId = 1;

                if (PlayerExtraOptionsPanel != null)
                {
                    PlayerExtraOptionsPanel.ForcedNoTeamsAllowChecking = false;
                    PlayerExtraOptionsPanel.ForcedNoTeams = false;

                    PlayerExtraOptionsPanel.UseTeamStartMappingsAllowChecking = false;
                    PlayerExtraOptionsPanel.UseTeamStartMappings = false;
                }
            }
            else
            {
                if (PlayerExtraOptionsPanel != null)
                {
                    PlayerExtraOptionsPanel.ForcedNoTeamsAllowChecking = true;
                    PlayerExtraOptionsPanel.UseTeamStartMappingsAllowChecking = true;
                }
            }

            OnGameOptionChanged();

            MapPreviewBox.GameModeMap = GameModeMap;
            CopyPlayerDataToUI();
            PlayerAIQuickOptionsPanel?.UpdateFormatPainterPlayerCount(AIPlayers.Count);

            disableGameOptionUpdateBroadcast = false;

            PlayerExtraOptionsPanel?.UpdateForGameModeMap(GameModeMap);
        }

        private void ApplyForcedCheckBoxOptions(List<GameLobbyCheckBox> optionList,
            List<KeyValuePair<string, bool>> forcedOptions)
        {
            foreach (KeyValuePair<string, bool> option in forcedOptions)
            {
                GameLobbyCheckBox checkBox = CheckBoxes.Find(chk => chk.Name == option.Key);
                if (checkBox != null)
                {
                    checkBox.Checked = option.Value;
                    checkBox.AllowChecking = false;
                    optionList.Remove(checkBox);
                }
            }
        }

        private void ApplyForcedDropDownOptions(List<GameLobbyDropDown> optionList,
            List<KeyValuePair<string, int>> forcedOptions)
        {
            foreach (KeyValuePair<string, int> option in forcedOptions)
            {
                GameLobbyDropDown dropDown = DropDowns.Find(dd => dd.Name == option.Key);
                if (dropDown != null)
                {
                    dropDown.SelectedIndex = option.Value;
                    dropDown.AllowDropDown = false;
                    optionList.Remove(dropDown);
                }
            }
        }

        private void ApplyForcedTrackBarOptions(List<GameLobbyTrackbar> optionList,
            List<KeyValuePair<string, int>> forcedOptions)
        {
            foreach (KeyValuePair<string, int> option in forcedOptions)
            {
                GameLobbyTrackbar trackBar = TrackBars.Find(tb => tb.Name == option.Key);
                if (trackBar != null)
                {
                    trackBar.Value = option.Value;
                    trackBar.AllowChanges = false;
                    optionList.Remove(trackBar);
                }
            }
        }

        private void ApplyForcedTextBoxOptions(List<GameLobbyTextBox> optionList,
            List<KeyValuePair<string, int>> forcedOptions)
        {
            foreach (KeyValuePair<string, int> option in forcedOptions)
            {
                GameLobbyTextBox textBox = TextBoxes.Find(tb => tb.Name == option.Key);
                if (textBox != null)
                {
                    textBox.Value = option.Value;
                    textBox.AllowChanges = false;
                    optionList.Remove(textBox);
                }
            }
        }

        protected string AILevelToName(int aiLevel)
        {
            return ProgramConstants.GetAILevelName(aiLevel);
        }

        protected GameType GetGameType()
        {
            int teamCount = GetPvPTeamCount();

            if (teamCount == 0)
                return GameType.FFA;

            if (teamCount == 1)
                return GameType.Coop;

            return GameType.TeamGame;
        }

        protected Rank GetRank()
        {
            if (GameMode == null || Map == null)
                return Rank.None;

            foreach (GameLobbyCheckBox checkBox in CheckBoxes)
            {
                if (!checkBox.AllowScoring)
                    return Rank.None;
            }

            foreach (GameLobbyDropDown dropDown in DropDowns)
            {
                if (!dropDown.AllowScoring)
                    return Rank.None;
            }

            PlayerInfo localPlayer = Players.Find(p => p.Name == ProgramConstants.PLAYERNAME);

            if (localPlayer == null)
                return Rank.None;

            if (IsPlayerSpectator(localPlayer))
                return Rank.None;

            // These variables are used by both the skirmish and multiplayer code paths
            int[] teamMemberCounts = new int[5];
            int lowestEnemyAILevel = 2;
            int highestAllyAILevel = 0;

            foreach (PlayerInfo aiPlayer in AIPlayers)
            {
                teamMemberCounts[aiPlayer.TeamId]++;

                if (aiPlayer.TeamId > 0 && aiPlayer.TeamId == localPlayer.TeamId)
                {
                    if (aiPlayer.AILevel > highestAllyAILevel)
                        highestAllyAILevel = aiPlayer.AILevel;
                }
                else
                {
                    if (aiPlayer.AILevel < lowestEnemyAILevel)
                        lowestEnemyAILevel = aiPlayer.AILevel;
                }
            }

            if (isMultiplayer)
            {
                if (Players.Count == 1)
                    return Rank.None;

                // PvP stars for 2-player and 3-player maps
                if (GameModeMap.MaxPlayers <= 3)
                {
                    List<PlayerInfo> filteredPlayers = Players.Where(p => !IsPlayerSpectator(p)).ToList();

                    if (AIPlayers.Count > 0)
                        return Rank.None;

                    if (filteredPlayers.Count != GameModeMap.MaxPlayers)
                        return Rank.None;

                    int localTeamIndex = localPlayer.TeamId;
                    if (localTeamIndex > 0 && filteredPlayers.Count(p => p.TeamId == localTeamIndex) > 1)
                        return Rank.None;

                    return Rank.Hard;
                }

                // Coop stars for maps with 4 or more players
                // See the code in StatisticsManager.GetRankForCoopMatch for the conditions

                if (Players.Find(p => IsPlayerSpectator(p)) != null)
                    return Rank.None;

                if (AIPlayers.Count == 0)
                    return Rank.None;

                if (Players.Find(p => p.TeamId != localPlayer.TeamId) != null)
                    return Rank.None;

                if (Players.Find(p => p.TeamId == 0) != null)
                    return Rank.None;

                if (AIPlayers.Find(p => p.TeamId == 0) != null)
                    return Rank.None;

                teamMemberCounts[localPlayer.TeamId] += Players.Count;

                if (lowestEnemyAILevel < highestAllyAILevel)
                {
                    // Check that the player's AI allies aren't stronger
                    return Rank.None;
                }

                // Check that all teams have at least as many players
                // as the human players' team
                int allyCount = teamMemberCounts[localPlayer.TeamId];

                for (int i = 1; i < 5; i++)
                {
                    if (i == localPlayer.TeamId)
                        continue;

                    if (teamMemberCounts[i] > 0)
                    {
                        if (teamMemberCounts[i] < allyCount)
                            return Rank.None;
                    }
                }

                return lowestEnemyAILevel + 1;
            }

            // *********
            // Skirmish!
            // *********

            if (AIPlayers.Count != GameModeMap.MaxPlayers - 1)
                return Rank.None;

            teamMemberCounts[localPlayer.TeamId]++;

            if (lowestEnemyAILevel < highestAllyAILevel)
            {
                // Check that the player's AI allies aren't stronger
                return Rank.None;
            }

            if (localPlayer.TeamId > 0)
            {
                // Check that all teams have at least as many players
                // as the local player's team
                int allyCount = teamMemberCounts[localPlayer.TeamId];

                for (int i = 1; i < 5; i++)
                {
                    if (i == localPlayer.TeamId)
                        continue;

                    if (teamMemberCounts[i] > 0)
                    {
                        if (teamMemberCounts[i] < allyCount)
                            return Rank.None;
                    }
                }

                // Check that there is a team other than the players' team that is at least as large
                bool pass = false;
                for (int i = 1; i < 5; i++)
                {
                    if (i == localPlayer.TeamId)
                        continue;

                    if (teamMemberCounts[i] >= allyCount)
                    {
                        pass = true;
                        break;
                    }
                }

                if (!pass)
                    return Rank.None;
            }

            return lowestEnemyAILevel + 1;
        }

        protected string AddGameOptionPreset(string name)
        {
            string error = GameOptionPreset.IsNameValid(name);
            if (!string.IsNullOrEmpty(error))
                return error;

            GameOptionPreset preset = new GameOptionPreset(name);
            foreach (GameLobbyCheckBox checkBox in CheckBoxes)
            {
                preset.AddCheckBoxValue(checkBox.Name, checkBox.Checked);
            }

            foreach (GameLobbyDropDown dropDown in DropDowns)
            {
                preset.AddDropDownValue(dropDown.Name, dropDown.SelectedIndex);
                if (!string.IsNullOrEmpty(dropDown.CustomValue))
                    preset.AddDropDownCustomValue(dropDown.Name, dropDown.CustomValue);
            }

            foreach (GameLobbyTrackbar trackBar in TrackBars)
                preset.AddTrackbarValue(trackBar.Name, trackBar.Value);

            foreach (GameLobbyTextBox textBox in TextBoxes)
            {
                // Only IntegerOnly text boxes can be stored in presets;
                // the preset file format cannot safely store arbitrary text.
                if (textBox.IntegerOnly)
                    preset.AddTextBoxValue(textBox.Name, textBox.Value);
            }

            GameOptionPresets.Instance.AddPreset(preset);
            return null;
        }

        public bool LoadGameOptionPreset(string name)
        {
            GameOptionPreset preset = GameOptionPresets.Instance.GetPreset(name);
            if (preset == null)
                return false;

            disableGameOptionUpdateBroadcast = true;

            var checkBoxValues = preset.GetCheckBoxValues();
            foreach (var kvp in checkBoxValues)
            {
                GameLobbyCheckBox checkBox = CheckBoxes.Find(c => c.Name == kvp.Key);
                if (checkBox != null && checkBox.AllowChanges && checkBox.AllowChecking)
                {
                    checkBox.Checked = kvp.Value;
                    checkBox.HostChecked = kvp.Value;
                }
            }

            var dropDownValues = preset.GetDropDownValues();
            foreach (var kvp in dropDownValues)
            {
                GameLobbyDropDown dropDown = DropDowns.Find(d => d.Name == kvp.Key);
                if (dropDown != null && dropDown.AllowDropDown)
                {
                    dropDown.SelectedIndex = kvp.Value;
                    dropDown.HostSelectedIndex = kvp.Value;
                }
            }

            var dropDownCustomValues = preset.GetDropDownCustomValues();
            foreach (var kvp in dropDownCustomValues)
            {
                GameLobbyDropDown dropDown = DropDowns.Find(d => d.Name == kvp.Key);
                if (dropDown != null)
                {
                    dropDown.CustomValue = kvp.Value;
                    dropDown.HostCustomValue = kvp.Value;
                }
            }

            var trackBarValues = preset.GetTrackbarValues();
            foreach (var kvp in trackBarValues)
            {
                GameLobbyTrackbar trackBar = TrackBars.Find(t => t.Name == kvp.Key);
                if (trackBar != null && trackBar.AllowChanges)
                {
                    trackBar.Value = kvp.Value;
                    trackBar.HostValue = kvp.Value;
                }
            }

            var textBoxValues = preset.GetTextBoxValues();
            foreach (var kvp in textBoxValues)
            {
                GameLobbyTextBox textBox = TextBoxes.Find(t => t.Name == kvp.Key);
                if (textBox != null && textBox.AllowChanges)
                {
                    textBox.Value = kvp.Value;
                    textBox.HostText = textBox.Text;
                }
            }

            disableGameOptionUpdateBroadcast = false;
            OnGameOptionChanged();
            return true;
        }

        /// <summary>
        /// Checks if launch game button can stay enabled or not and updates the state accordingly.
        /// </summary>
        /// <returns>True if launch game button is enabled, false if not.</returns>
        protected virtual bool UpdateLaunchGameButtonStatus()
        {
            return true;
        }

        protected abstract bool AllowPlayerOptionsChange();
    }
}
