using ClientCore;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace ClientGUI.Settings
{
    /// <summary>
    /// Text box for setting string values in the user settings INI file.
    /// </summary>
    public class SettingTextBox : XNATextBox, IUserSetting
    {
        public SettingTextBox(WindowManager windowManager) : base(windowManager) { }

        public SettingTextBox(WindowManager windowManager, string defaultValue, string settingSection, string settingKey, bool restartRequired = false)
            : base(windowManager)
        {
            DefaultValue = defaultValue;
            SettingSection = settingSection;
            SettingKey = settingKey;
            RestartRequired = restartRequired;
        }

        public string DefaultValue { get; set; } = string.Empty;

        private string _settingSection;
        public string SettingSection
        {
            get => string.IsNullOrEmpty(_settingSection) ? defaultSection : _settingSection;
            set => _settingSection = value;
        }

        private string _settingKey;
        public string SettingKey
        {
            get => string.IsNullOrEmpty(_settingKey) ? $"{Name}{defaultKeySuffix}" : _settingKey;
            set => _settingKey = value;
        }

        public bool RestartRequired { get; set; }
        public bool ResetToDefaultOnGameExit { get; set; }

        protected string defaultSection = "CustomSettings";
        protected string defaultKeySuffix = "_Value";
        protected string originalState;

        protected override void ParseControlINIAttribute(IniFile iniFile, string key, string value)
        {
            switch (key)
            {
                case "DefaultValue":
                    DefaultValue = value ?? string.Empty;
                    Text = DefaultValue;
                    return;
                case "SettingSection":
                    SettingSection = string.IsNullOrEmpty(value) ? SettingSection : value;
                    return;
                case "SettingKey":
                    SettingKey = string.IsNullOrEmpty(value) ? SettingKey : value;
                    return;
                case "RestartRequired":
                    RestartRequired = Conversions.BooleanFromString(value, false);
                    return;
                case "ResetToDefaultOnGameExit":
                    ResetToDefaultOnGameExit = Conversions.BooleanFromString(value, false);
                    return;
            }

            base.ParseControlINIAttribute(iniFile, key, value);
        }

        public void Load()
        {
            Text = UserINISettings.Instance.GetValue(SettingSection, SettingKey, DefaultValue);
            originalState = Text;
        }

        public bool Save()
        {
            UserINISettings.Instance.SetValue(SettingSection, SettingKey, Text);

            return RestartRequired && (Text != originalState);
        }
    }
}
