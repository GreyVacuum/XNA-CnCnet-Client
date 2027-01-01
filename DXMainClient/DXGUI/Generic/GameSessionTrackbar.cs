using System;
using System.Collections.Generic;

using ClientCore.Extensions;
using ClientCore.I18N;
using ClientCore.Launch;

using ClientGUI;

using DTAClient.Domain.Multiplayer;
using DTAClient.DXGUI.Multiplayer.GameLobby;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic;

/// <summary>
/// A trackbar (slider) game option for the game lobby or campaign.
/// Writes the trackbar value (plus an optional offset) into spawn.ini.
/// </summary>
/// <remarks>
/// INI keys (in addition to the XNATrackbar keys MinValue / MaxValue / Value / ClickSound):
///   OptionName           - display name of the option (localizable).
///   SpawnIniOption       - the spawn.ini key to write the value into.
///   SpawnIniProject      - the spawn.ini section to write into (default: Settings).
///   SpawnIniValueOffset  - value written = trackbar value + offset (default: 0).
///   SpawnWriteCustom     - write the value into spawnmap.ini (map code)
///                          instead of spawn.ini (default: false).
///   DataWriteMode        - how the value is represented when written:
///                          INDEX (default, the trackbar value + SpawnIniValueOffset),
///                          BOOLEAN (1 when value > 0, otherwise 0),
///                          STRING (the raw trackbar value as text),
///                          MAPCODE (no value is written; instead the INI file
///                          referenced by CustomIniPath is applied when the
///                          trackbar value is not zero).
///   CustomIniPath        - INI file applied to spawnmap.ini when the value is
///                          not zero (or to spawn.ini when CustomWriteSpawn=true).
///                          Works regardless of DataWriteMode, like GameSessionCheckBox.
///   CustomWriteSpawn     - apply CustomIniPath to spawn.ini instead of
///                          spawnmap.ini (default: false).
///   MapCodeModePath      - base directory prefix for CustomIniPath.
///   Step                 - value change applied per mouse wheel step (default: 1).
///   ShowTicks            - draw tick marks on the track (default: false).
///   TickInterval         - draw one tick every N values (default: 1);
///                          tick count = (MaxValue - MinValue) / TickInterval + 1.
///   ShowValueLabel       - display the current value in a label below the
///                          trackbar (default: false; reserve ~16px of space).
///   ValueFormat          - format string for the value label ({0} = value).
///   BroadcastToLobby     - include the value in the game list broadcast (default: false).
///   DefaultValue         - the default (and initial) value of the trackbar.
/// </remarks>
public class GameSessionTrackbar : XNATrackbar, IGameSessionSetting
{
    public enum TrackbarDataWriteMode
    {
        INDEX,
        BOOLEAN,
        STRING,
        MAPCODE,
    }

    public GameSessionTrackbar(WindowManager windowManager) : base(windowManager) { }

    public string OptionName { get; private set; }

    // --- Game list / information panel display (mirrors GameSessionCheckBox) ---

    private const int DEFAULT_SORT_ORDER = 0;

    /// <summary>
    /// Whether an icon for this trackbar should be displayed in the game list.
    /// </summary>
    public bool ShowInGameList { get; private set; }

    /// <summary>
    /// Whether the icon should be displayed on the right side of the game list entry.
    /// Only applies if ShowInGameList is true.
    /// </summary>
    public bool ShowInGameListOnRight { get; private set; }

    /// <summary>
    /// Whether this trackbar should be displayed in the game information panel.
    /// </summary>
    public bool ShowInGameInformationPanel { get; private set; }

    /// <summary>
    /// If true, only the icon is displayed in the information panel,
    /// otherwise the icon is displayed with the option name and value.
    /// </summary>
    public bool ShowInGameInformationPanelAsIconOnly { get; private set; }

    /// <summary>
    /// The sort order of this trackbar's icon in the game list and information panel.
    /// Lower values appear first.
    /// </summary>
    public int SortOrder { get; private set; } = DEFAULT_SORT_ORDER;

    /// <summary>Icon displayed when the value is not zero.</summary>
    public string EnabledIcon { get; private set; }

    /// <summary>Icon displayed when the value is zero.</summary>
    public string DisabledIcon { get; private set; }

    public bool AllowChanges { get; set; } = true;

    public bool AffectsSpawnIni
        => (SpawnIniEntryActive && !spawnWriteCustom) || (HasCustomIniPath && customWriteSpawn);

    public bool AffectsMapCode
        => (SpawnIniEntryActive && spawnWriteCustom) || (HasCustomIniPath && !customWriteSpawn);

    public bool AllowScoring => true;

    /// <summary>
    /// How the value is represented when written into the INI file.
    /// </summary>
    public TrackbarDataWriteMode DataWriteMode { get; private set; }
        = TrackbarDataWriteMode.INDEX;

    /// <summary>
    /// Whether this trackbar's value should be included in the game list broadcast.
    /// </summary>
    public bool BroadcastToLobby { get; private set; }

    /// <summary>
    /// Whether the value is written into spawnmap.ini (map code) instead of spawn.ini.
    /// </summary>
    public bool SpawnWriteCustom => spawnWriteCustom;

    /// <summary>
    /// The value change applied per mouse wheel step.
    /// </summary>
    public int Step { get; private set; } = 1;

    private string spawnIniOption;

    private string spawnIniProject = "Settings";

    private int spawnIniValueOffset;

    private bool spawnWriteCustom = false;

    private string customIniPath;

    // MapCodeModePath：CustomIniPath 的基础目录前缀（对齐 GameSessionCheckBox）。
    private string mapCodeModePath;

    // CustomWriteSpawn：将 CustomIniPath 应用到 spawn.ini 而非 spawnmap.ini。
    private bool customWriteSpawn = false;

    private int defaultValue;

    /// <summary>
    /// Whether this trackbar can be used as a game list filter (All / On / Off
    /// based on whether the value is not zero).
    /// </summary>
    public bool ShowInFilters { get; private set; }

    /// <summary>
    /// Whether the INI file referenced by CustomIniPath should be applied.
    /// A trackbar is considered enabled when its value is not zero.
    /// </summary>
    private bool IsEnabled => Value != 0;

    private bool HasCustomIniPath => !string.IsNullOrWhiteSpace(customIniPath);

    /// <summary>
    /// Whether the SpawnIniOption value should be written. In MAPCODE mode the
    /// file application replaces the value write, like GameSessionDropDown.
    /// </summary>
    private bool SpawnIniEntryActive
        => !string.IsNullOrWhiteSpace(spawnIniOption) && DataWriteMode != TrackbarDataWriteMode.MAPCODE;

    protected override void ParseControlINIAttribute(IniFile iniFile, string key, string value)
    {
        // shorthand for localization function
        static string Localize(XNAControl control, string attributeName, string defaultValue, TranslationNotificationLevel notificationLevel = TranslationNotificationLevel.Default)
            => Translation.Instance.LookUp(control, attributeName, defaultValue, notificationLevel);

        switch (key)
        {
            case "OptionName":
                OptionName = Localize(this, "OptionName", value);
                return;
            case "SpawnIniOption":
                spawnIniOption = value;
                return;
            case "SpawnIniProject":
                spawnIniProject = value;
                return;
            case "SpawnIniValueOffset":
                spawnIniValueOffset = Conversions.IntFromString(value, 0);
                return;
            case "SpawnWriteCustom":
                spawnWriteCustom = Conversions.BooleanFromString(value, false);
                return;
            case "CustomIniPath":
                customIniPath = value;
                return;
            case "CustomWriteSpawn":
                customWriteSpawn = Conversions.BooleanFromString(value, false);
                return;
            case "MapCodeModePath":
                mapCodeModePath = value;
                return;
            case "DataWriteMode":
                if (value.ToUpper() == "BOOLEAN")
                    DataWriteMode = TrackbarDataWriteMode.BOOLEAN;
                else if (value.ToUpper() == "STRING")
                    DataWriteMode = TrackbarDataWriteMode.STRING;
                else if (value.ToUpper() == "MAPCODE")
                    DataWriteMode = TrackbarDataWriteMode.MAPCODE;
                else
                    DataWriteMode = TrackbarDataWriteMode.INDEX;
                return;
            case "Step":
                Step = Math.Max(1, Conversions.IntFromString(value, 1));
                return;
            case "BroadcastToLobby":
                BroadcastToLobby = Conversions.BooleanFromString(value, false);
                return;
            case "ShowInGameList":
                ShowInGameList = Conversions.BooleanFromString(value, false);
                return;
            case "ShowInGameListOnRight":
                ShowInGameListOnRight = Conversions.BooleanFromString(value, false);
                return;
            case "ShowInGameInformationPanel":
                ShowInGameInformationPanel = Conversions.BooleanFromString(value, false);
                return;
            case "ShowInGameInformationPanelAsIconOnly":
                ShowInGameInformationPanelAsIconOnly = Conversions.BooleanFromString(value, false);
                return;
            case "EnabledIcon":
                EnabledIcon = value;
                return;
            case "DisabledIcon":
                DisabledIcon = value;
                return;
            case "SortOrder":
                SortOrder = int.Parse(value);
                return;
            case "ShowInFilters":
                ShowInFilters = Conversions.BooleanFromString(value, false);
                return;
            case "DefaultValue":
                defaultValue = iniFile.GetIntValue(Name, key, 0);
                Value = defaultValue;
                return;
            case "Value":
                // XNATrackbar already parses this key; intercept it so that the
                // INI-specified value also becomes the default value.
                Value = iniFile.GetIntValue(Name, key, Value);
                defaultValue = Value;
                return;
        }

        base.ParseControlINIAttribute(iniFile, key, value);
    }

    // XNATrackbar.Value (int get/set) implicitly implements IGameSessionSetting.Value.

    private string GetSpawnValue()
    {
        switch (DataWriteMode)
        {
            case TrackbarDataWriteMode.BOOLEAN:
                return SpawnOptionLayer.FormatBoolean(Value > 0);
            case TrackbarDataWriteMode.STRING:
                return Value.ToString();
            default:
                return SpawnOptionLayer.FormatInt(Value + spawnIniValueOffset);
        }
    }

    /// <summary>
    /// 配置了 MapCodeModePath 时，将 CustomIniPath 解析为相对该基础目录的路径；
    /// 未配置时原样返回（兼容旧写法）。逻辑与 GameSessionCheckBox 一致。
    /// </summary>
    private string ResolveMapCodePath(string path)
    {
        if (string.IsNullOrWhiteSpace(mapCodeModePath) || string.IsNullOrWhiteSpace(path))
            return path;
        return mapCodeModePath.TrimEnd('/', '\\') + "/" + path;
    }

    /// <summary>
    /// 将 CustomIniPath 的内容展开为 spawn.ini 条目（CustomWriteSpawn=true 时）。
    /// </summary>
    private List<SpawnOption> GetCustomIniSpawnOptions()
    {
        var options = new List<SpawnOption>();

        if (!IsEnabled)
            return options;

        var customIniOptions = new IniFile();
        MapCodeHelper.ApplyMapCode(customIniOptions, ResolveMapCodePath(customIniPath), null);

        foreach (string sectionName in customIniOptions.GetSections())
        {
            IniSection section = customIniOptions.GetSection(sectionName);
            if (section == null)
                continue;

            foreach (var kvp in section.Keys)
                options.Add(new SpawnOption(kvp.Key, kvp.Value, sectionName));
        }

        return options;
    }

    public IReadOnlyList<SpawnOption> GetSpawnIniOptions()
    {
        var options = new List<SpawnOption>();

        if (SpawnIniEntryActive && !spawnWriteCustom)
            options.Add(new SpawnOption(spawnIniOption, GetSpawnValue(), spawnIniProject));

        if (HasCustomIniPath && customWriteSpawn)
            options.AddRange(GetCustomIniSpawnOptions());

        return options;
    }

    public void ApplyMapCode(IniFile mapIni, GameMode gameMode)
    {
        if (SpawnIniEntryActive && spawnWriteCustom)
            mapIni.SetStringValue(spawnIniProject, spawnIniOption, GetSpawnValue());

        if (HasCustomIniPath && !customWriteSpawn && IsEnabled)
            MapCodeHelper.ApplyMapCode(mapIni, ResolveMapCodePath(customIniPath), gameMode);
    }

    /// <summary>
    /// Resets the trackbar to the value specified in the INI file.
    /// </summary>
    public void ResetToDefault()
    {
        if (!AllowChanges)
            throw new InvalidOperationException("Cannot reset to default when changes are not allowed.");

        Value = defaultValue;
    }

    public override void OnLeftClick(InputEventArgs inputEventArgs)
    {
        if (!AllowChanges)
        {
            inputEventArgs.Handled = true;
            return;
        }

        base.OnLeftClick(inputEventArgs);
    }

    public override void OnMouseOnControl()
    {
        // Starting a drag changes the value, so disallow it when changes are locked.
        if (!AllowChanges)
            return;

        base.OnMouseOnControl();
    }

    public override void OnMouseScrolled(InputEventArgs inputEventArgs)
    {
        if (!AllowChanges)
            return;

        inputEventArgs.Handled = true;
        Value += Cursor.ScrollWheelValue > 0 ? Step : -Step;
    }
}
