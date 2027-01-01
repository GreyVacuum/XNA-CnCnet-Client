using ClientCore;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace ClientGUI.Settings
{
    /// <summary>
    /// Trackbar (slider) for setting integer values in the user settings INI file.
    /// </summary>
    public class SettingTrackbar : XNATrackbar, IUserSetting
    {
        public SettingTrackbar(WindowManager windowManager) : base(windowManager) { }

        public SettingTrackbar(WindowManager windowManager, int defaultValue, string settingSection, string settingKey, bool restartRequired = false)
            : base(windowManager)
        {
            DefaultValue = defaultValue;
            SettingSection = settingSection;
            SettingKey = settingKey;
            RestartRequired = restartRequired;
        }

        public int DefaultValue { get; set; }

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
        protected int originalState;

        protected override void ParseControlINIAttribute(IniFile iniFile, string key, string value)
        {
            switch (key)
            {
                case "DefaultValue":
                    DefaultValue = Conversions.IntFromString(value, 0);
                    Value = DefaultValue;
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
            Value = UserINISettings.Instance.GetValue(SettingSection, SettingKey, DefaultValue);
            originalState = Value;
        }

        public bool Save()
        {
            UserINISettings.Instance.SetValue(SettingSection, SettingKey, Value);

            return RestartRequired && (Value != originalState);
        }
    }
}
