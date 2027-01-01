using System;
using System.Collections.Generic;

using ClientCore;
using ClientCore.Extensions;
using ClientCore.I18N;
using ClientCore.Launch;

using ClientGUI;

using DTAClient.Domain.Multiplayer;
using DTAClient.DXGUI.Multiplayer.GameLobby;

using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Generic;

/// <summary>
/// A text box game option for the game lobby or campaign.
/// Writes the entered text (or an integer value when IntegerOnly is enabled)
/// into spawn.ini.
/// </summary>
/// <remarks>
/// INI keys:
///   OptionName           - display name of the option (localizable).
///   SpawnIniOption       - the spawn.ini key to write the value into.
///   SpawnIniProject      - the spawn.ini section to write into (default: Settings).
///   SpawnIniValueCheck   - skip writing when the value is empty (default: false).
///   SpawnWriteCustom     - write the value into spawnmap.ini (map code)
///                          instead of spawn.ini (default: false).
///   DataWriteMode        - how the value is represented when written:
///                          STRING (default, the entered text),
///                          INDEX (the parsed integer value),
///                          BOOLEAN (1 when value > 0, otherwise 0),
///                          MAPCODE (no value is written; instead the INI file
///                          referenced by CustomIniPath is applied when the
///                          text box is not empty).
///   CustomIniPath        - INI file applied to spawnmap.ini when the text box
///                          is not empty (or to spawn.ini when
///                          CustomWriteSpawn=true). Works regardless of
///                          DataWriteMode, like GameSessionCheckBox.
///   CustomWriteSpawn     - apply CustomIniPath to spawn.ini instead of
///                          spawnmap.ini (default: false).
///   MapCodeModePath      - base directory prefix for CustomIniPath.
///   IntegerOnly          - restrict input to integer values (default: false).
///   MinValue / MaxValue  - value range for IntegerOnly (defaults: 0 / 100).
///   BroadcastToLobby     - include the value in the game list broadcast;
///                          requires IntegerOnly (default: false).
///   DefaultValue         - the default (and initial) text.
///   MaximumTextLength    - inherited from XNATextBox.
/// </remarks>
public class GameSessionTextBox : XNATextBox, IGameSessionSetting
{
    public enum TextBoxDataWriteMode
    {
        STRING,
        INDEX,
        BOOLEAN,
        MAPCODE,
    }

    public GameSessionTextBox(WindowManager windowManager) : base(windowManager) { }

    public string OptionName { get; private set; }

    // --- Game list / information panel display (mirrors GameSessionCheckBox) ---

    private const int DEFAULT_SORT_ORDER = 0;

    /// <summary>
    /// Whether an icon for this text box should be displayed in the game list.
    /// </summary>
    public bool ShowInGameList { get; private set; }

    /// <summary>
    /// Whether the icon should be displayed on the right side of the game list entry.
    /// Only applies if ShowInGameList is true.
    /// </summary>
    public bool ShowInGameListOnRight { get; private set; }

    /// <summary>
    /// Whether this text box should be displayed in the game information panel.
    /// </summary>
    public bool ShowInGameInformationPanel { get; private set; }

    /// <summary>
    /// If true, only the icon is displayed in the information panel,
    /// otherwise the icon is displayed with the option name and value.
    /// </summary>
    public bool ShowInGameInformationPanelAsIconOnly { get; private set; }

    /// <summary>
    /// The sort order of this text box's icon in the game list and information panel.
    /// Lower values appear first.
    /// </summary>
    public int SortOrder { get; private set; } = DEFAULT_SORT_ORDER;

    /// <summary>Icon displayed when the value is not zero.</summary>
    public string EnabledIcon { get; private set; }

    /// <summary>Icon displayed when the value is zero.</summary>
    public string DisabledIcon { get; private set; }

    private bool allowChanges = true;
    /// <summary>
    /// Whether the text can be edited. Setting this property also
    /// toggles <see cref="XNAControl.InputEnabled" />.
    /// </summary>
    public bool AllowChanges
    {
        get => allowChanges;
        set
        {
            allowChanges = value;
            InputEnabled = value;
        }
    }

    public bool AffectsSpawnIni
        => (SpawnIniEntryActive && !spawnWriteCustom) || (HasCustomIniPath && customWriteSpawn);

    public bool AffectsMapCode
        => (SpawnIniEntryActive && spawnWriteCustom) || (HasCustomIniPath && !customWriteSpawn);

    public bool AllowScoring => true;

    /// <summary>
    /// Whether this text box's value should be included in the game list broadcast.
    /// Only supported when <see cref="IntegerOnly"/> is enabled.
    /// </summary>
    public bool BroadcastToLobby { get; private set; }

    /// <summary>
    /// Whether the value is written into spawnmap.ini (map code) instead of spawn.ini.
    /// </summary>
    public bool SpawnWriteCustom => spawnWriteCustom;

    /// <summary>
    /// How the value is represented when written into the INI file.
    /// Non-STRING modes use the parsed integer value (see <see cref="Value"/>).
    /// </summary>
    public TextBoxDataWriteMode DataWriteMode { get; private set; }
        = TextBoxDataWriteMode.STRING;

    /// <summary>
    /// Whether the input is restricted to integer values within
    /// [<see cref="MinValue"/>, <see cref="MaxValue"/>].
    /// </summary>
    public bool IntegerOnly { get; private set; }

    public int MinValue { get; private set; } = 0;

    public int MaxValue { get; private set; } = 100;

    private string spawnIniOption;

    private string spawnIniProject = "Settings";

    private bool spawnIniValueCheck = false;

    private bool spawnWriteCustom = false;

    private bool dataWriteModeSetByUser = false;

    private string customIniPath;

    // MapCodeModePath：CustomIniPath 的基础目录前缀（对齐 GameSessionCheckBox）。
    private string mapCodeModePath;

    // CustomWriteSpawn：将 CustomIniPath 应用到 spawn.ini 而非 spawnmap.ini。
    private bool customWriteSpawn = false;

    /// <summary>
    /// Whether this text box can be used as a game list filter (All / On / Off
    /// based on whether the parsed value is not zero).
    /// </summary>
    public bool ShowInFilters { get; private set; }

    /// <summary>
    /// Whether the INI file referenced by CustomIniPath should be applied.
    /// A text box is considered enabled when its text is not empty.
    /// </summary>
    private bool IsEnabled => !string.IsNullOrWhiteSpace(Text);

    private bool HasCustomIniPath => !string.IsNullOrWhiteSpace(customIniPath);

    /// <summary>
    /// Whether the SpawnIniOption value should be written. In MAPCODE mode the
    /// file application replaces the value write, like GameSessionDropDown.
    /// </summary>
    private bool SpawnIniEntryActive
        => !string.IsNullOrWhiteSpace(spawnIniOption) && DataWriteMode != TextBoxDataWriteMode.MAPCODE;

    private string defaultText = string.Empty;

    private string previousValidText = string.Empty;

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
            case "SpawnIniValueCheck":
                spawnIniValueCheck = Conversions.BooleanFromString(value, false);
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
                if (value.ToUpper() == "INDEX")
                    DataWriteMode = TextBoxDataWriteMode.INDEX;
                else if (value.ToUpper() == "BOOLEAN")
                    DataWriteMode = TextBoxDataWriteMode.BOOLEAN;
                else if (value.ToUpper() == "MAPCODE")
                    DataWriteMode = TextBoxDataWriteMode.MAPCODE;
                else
                    DataWriteMode = TextBoxDataWriteMode.STRING;
                dataWriteModeSetByUser = true;
                return;
            case "IntegerOnly":
                IntegerOnly = Conversions.BooleanFromString(value, false);

                // Preserve the legacy behavior: integer-only text boxes write
                // their clamped integer value unless the author chose a mode
                // explicitly. Order-independent with the DataWriteMode key.
                if (!dataWriteModeSetByUser)
                    DataWriteMode = IntegerOnly ? TextBoxDataWriteMode.INDEX : TextBoxDataWriteMode.STRING;

                ValidateBroadcastConfig();
                return;
            case "MinValue":
                MinValue = Conversions.IntFromString(value, MinValue);
                return;
            case "MaxValue":
                MaxValue = Conversions.IntFromString(value, MaxValue);
                return;
            case "BroadcastToLobby":
                BroadcastToLobby = Conversions.BooleanFromString(value, false);
                ValidateBroadcastConfig();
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
                defaultText = value ?? string.Empty;
                Text = defaultText;
                return;
            case "Text":
                // XNAControl already parses this key; intercept it so that the
                // INI-specified text also becomes the default text.
                Text = value ?? string.Empty;
                defaultText = Text;
                return;
        }

        base.ParseControlINIAttribute(iniFile, key, value);
    }

    private void ValidateBroadcastConfig()
    {
        if (BroadcastToLobby && !IntegerOnly)
            throw new ClientConfigurationException("BroadcastToLobby=true is only supported for GameSessionTextBox when IntegerOnly=true! " +
                "Offending control: " + Name);
    }

    public int Value
    {
        get
        {
            if (!IntegerOnly)
                return 0;

            if (int.TryParse(Text, out int result))
                return Math.Clamp(result, MinValue, MaxValue);

            // Empty or not-yet-valid intermediate input (e.g. just a minus sign):
            // clamp zero into the allowed range.
            return Math.Clamp(0, MinValue, MaxValue);
        }
        set
        {
            Text = IntegerOnly
                ? Math.Clamp(value, MinValue, MaxValue).ToString()
                : value.ToString();
        }
    }

    private string GetSpawnValue()
    {
        switch (DataWriteMode)
        {
            case TextBoxDataWriteMode.INDEX:
                return SpawnOptionLayer.FormatInt(Value);
            case TextBoxDataWriteMode.BOOLEAN:
                return SpawnOptionLayer.FormatBoolean(Value > 0);
            default:
                return Text;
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
        {
            string value = GetSpawnValue();

            if (!(spawnIniValueCheck && string.IsNullOrWhiteSpace(value)))
                options.Add(new SpawnOption(spawnIniOption, value, spawnIniProject));
        }

        if (HasCustomIniPath && customWriteSpawn)
            options.AddRange(GetCustomIniSpawnOptions());

        return options;
    }

    public void ApplyMapCode(IniFile mapIni, GameMode gameMode)
    {
        if (SpawnIniEntryActive && spawnWriteCustom)
        {
            string value = GetSpawnValue();

            if (!(spawnIniValueCheck && string.IsNullOrWhiteSpace(value)))
                mapIni.SetStringValue(spawnIniProject, spawnIniOption, value);
        }

        if (HasCustomIniPath && !customWriteSpawn && IsEnabled)
            MapCodeHelper.ApplyMapCode(mapIni, ResolveMapCodePath(customIniPath), gameMode);
    }

    /// <summary>
    /// Resets the text box to the text specified in the INI file.
    /// </summary>
    public void ResetToDefault()
    {
        if (!AllowChanges)
            throw new InvalidOperationException("Cannot reset to default when changes are not allowed.");

        Text = defaultText;
    }

    public override void Initialize()
    {
        base.Initialize();

        TextChanged += GameSessionTextBox_TextChanged;
        previousValidText = Text;
    }

    private void GameSessionTextBox_TextChanged(object sender, EventArgs e)
    {
        if (!IntegerOnly)
            return;

        string text = Text;

        if (text.Length == 0)
        {
            previousValidText = text;
            return;
        }

        bool valid = true;
        int startIndex = 0;

        if (text[0] == '-')
        {
            if (MinValue >= 0)
                valid = false;
            else
                startIndex = 1;
        }
        else if (text[0] == '+')
        {
            if (MaxValue <= 0)
                valid = false;
            else
                startIndex = 1;
        }

        if (valid)
        {
            for (int i = startIndex; i < text.Length; i++)
            {
                if (!char.IsDigit(text[i]))
                {
                    valid = false;
                    break;
                }
            }
        }

        // Only reject leading zeroes ("01"); "0" itself stays valid.
        if (valid && text.Length > startIndex + 1 && text[startIndex] == '0')
            valid = false;

        if (!valid)
        {
            Text = previousValidText;
            InputPosition = Math.Min(Text.Length, InputPosition);
            return;
        }

        previousValidText = text;
    }
}
