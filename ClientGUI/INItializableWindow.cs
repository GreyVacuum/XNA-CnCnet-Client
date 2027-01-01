using ClientCore;
using ClientCore.I18N;
using ClientCore.Extensions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace ClientGUI
{
    public class INItializableWindow : XNAPanel
    {
        public INItializableWindow(WindowManager windowManager) : base(windowManager)
        {
        }

        protected CCIniFile ConfigIni { get; private set; }

        /// <summary>
        /// Whether this window reads its own INI file during initialization.
        /// Derived windows can turn it off to let a parent window configure them
        /// from its own INI instead.
        /// </summary>
        protected bool ReadOwnINIFile { get; set; } = true;

        private bool hasCloseButton = false;
        private bool _initialized = false;

        /// <summary>
        /// If not null, the client will read an INI file with this name
        /// instead of the window's name.
        /// </summary>
        protected string IniNameOverride { get; set; }

        /// <summary>
        /// Optional external INI source. When set, the window is initialized from
        /// this INI file instead of loading <c>{Name}.ini</c> from the resource
        /// folders. This is used when an <see cref="INItializableWindow"/> is
        /// registered as an extra control from another window's INI (e.g. via the
        /// <c>[GameOptionsPanelExtraControls]</c> section), so that its
        /// <c>[Name]</c> section and <c>$CC</c> child controls can be declared in
        /// the same file that registers the window.
        /// </summary>
        public IniFile ExternalIniFile { get; set; }

        public T FindChild<T>(string childName, StringComparison comparisonType = StringComparison.Ordinal, bool optional = false, bool recursive = true) where T : XNAControl
            => ClientGUI.Extensions.XNAControlExtensions.FindChild<T>(this, childName, comparisonType, optional, recursive);

        public List<T> FindChildrenStartWith<T>(string prefix, StringComparison comparisonType = StringComparison.Ordinal, bool recursive = true) where T : XNAControl
            => ClientGUI.Extensions.XNAControlExtensions.FindChildrenStartWith<T>(this, prefix, comparisonType, recursive);

        /// <summary>
        /// Attempts to locate the ini config file for the current control.
        /// Only return a config path if it exists.
        /// </summary>
        /// <returns>The ini config file path</returns>
        protected string GetConfigPath()
        {
            string iniFileName = string.IsNullOrWhiteSpace(IniNameOverride) ? Name : IniNameOverride;

            string configIniPath = ProgramConstants.GetResourceIniPath(FormattableString.Invariant($"{iniFileName}.ini"));
            if (configIniPath != null)
                return configIniPath;

            if (iniFileName == Name)
                return null; // IniNameOverride must be null, no need to continue

            return ProgramConstants.GetResourceIniPath(FormattableString.Invariant($"{Name}.ini"));
        }

        public override void Initialize()
        {
            if (_initialized)
                throw new InvalidOperationException("INItializableWindow cannot be initialized twice.");

            if (!ReadOwnINIFile)
            {
                base.Initialize();
                return;
            }

            IniFile sourceIni = ExternalIniFile;

            if (sourceIni == null)
            {
                string configIniPath = GetConfigPath();

                if (string.IsNullOrEmpty(configIniPath))
                {
                    base.Initialize();
                    return;
                }

                sourceIni = new CCIniFile(configIniPath);
            }

            ConfigIni = sourceIni as CCIniFile;
            if (ConfigIni == null)
            {
                // The external source was not a CCIniFile (normally the host
                // window's INI is one); reload the same file from disk so that
                // the window always has a CCIniFile to work with.
                ConfigIni = new CCIniFile(sourceIni.FileName);
            }

            if (Parser.Instance == null)
                _ = new Parser(WindowManager); // Note: Parser.Instance will be set by calling new Parser()

            Parser.Instance.SetPrimaryControl(this);

            // First create full control tree from INI (including $CC children and extra controls)
            ReadINIForControl(this);
            ParseExtraControls();

            // Then process late attributes that may reference any control in the tree
            ReadLateAttributesForControl(this);

            base.Initialize();

            _initialized = true;
        }

        private void ParseExtraControls()
        {
            var section = ConfigIni.GetSection("$ExtraControls");

            if (section == null)
                return;

            foreach (var kvp in section.Keys)
            {
                if (!kvp.Key.StartsWith("$CC"))
                    continue;

                string[] parts = kvp.Value.Split(':');
                if (parts.Length != 2)
                    throw new ClientConfigurationException("Invalid $ExtraControl specified in " + Name + ": " + kvp.Value);

                if (!Children.Any(child => child.Name == parts[0]))
                {
                    var control = CreateChildControl(this, kvp.Value);
                    control.Name = parts[0];
                    control.DrawOrder = -Children.Count;
                    // Read attributes for the newly created extra control so its children get created too.
                    ReadINIForControl(control);
                    // Initialize the newly created control now that its subtree is built.
                    control.Initialize();

                    // Composite controls (e.g. XNAClientScrollPanel, MapPreviewBox) mount
                    // their sub-controls without initializing them, expecting the INI system
                    // to initialize the sub-controls (same as the $CC handling in
                    // ReadINIForControl). Without this, a composite control declared as an
                    // extra control would be left with uninitialized sub-controls.
                    if (control is ICompositeControl composite)
                    {
                        foreach (var sc in composite.SubControls)
                        {
                            ReadINIForControl(sc);
                            sc.Initialize();
                        }
                    }
                }
            }
        }

        protected override void ParseControlINIAttribute(IniFile iniFile, string key, string value)
        {
            if (key == "HasCloseButton")
                hasCloseButton = iniFile.GetBooleanValue(Name, key, hasCloseButton);

            base.ParseControlINIAttribute(iniFile, key, value);
        }

        /// <summary>
        /// 处理控件段的 $Include 指令，合并子ini文件中对应段的内容。
        /// 格式: $Include任意字数串=子ini路径
        /// 例如: $Include00=SpawnGameOptions.ini
        /// </summary>
        private void ProcessControlInclude(XNAControl control, IniSection section)
        {
            // 找出所有 $Include 开头的key
            var includeKeys = section.Keys
                .Where(kvp => kvp.Key.StartsWith("$Include"))
                .ToList();

            foreach (var includeKvp in includeKeys)
            {
                string includePath = includeKvp.Value;
                if (string.IsNullOrWhiteSpace(includePath))
                    continue;

                // 解析路径（支持 $THEME_DIR$ 变量）
                string resolvedPath = ResolveControlIncludePath(includePath);
                FileInfo includeFile = SafePath.GetFile(resolvedPath);

                if (!includeFile.Exists)
                {
                    Logger.Log($"{Name}: $Include file not found for control {control.Name}: {includeFile.FullName}");
                    continue;
                }

                // 加载子ini文件
                CCIniFile includeIni = new CCIniFile(includeFile.FullName);

                // 查找子ini中与控件同名的段
                var includeSection = includeIni.GetSection(control.Name);
                if (includeSection == null)
                {
                    Logger.Log($"{Name}: $Include file {includePath} does not contain section [{control.Name}]");
                    continue;
                }

                // 合并子ini段内容到当前段（子ini的内容覆盖当前段）
                foreach (var kvp in includeSection.Keys)
                {
                    // 移除已存在的同名key，添加新的
                    int existingIndex = section.Keys.FindIndex(k => k.Key == kvp.Key);
                    if (existingIndex >= 0)
                        section.Keys[existingIndex] = kvp;
                    else
                        section.Keys.Add(kvp);
                }
            }

            // 移除已处理的 $Include key，避免后续解析时出错
            section.Keys.RemoveAll(kvp => kvp.Key.StartsWith("$Include"));
        }

        /// <summary>
        /// 解析控件 $Include 路径，支持 $THEME_DIR$ 变量和相对路径。
        /// </summary>
        private string ResolveControlIncludePath(string includePath)
        {
            if (includePath.Contains("$THEME_DIR$"))
                return SafePath.GetFile(includePath.Replace("$THEME_DIR$", ProgramConstants.GetResourcePath())).FullName;

            // 相对于当前ini文件所在目录
            string currentDir = SafePath.GetFileDirectoryName(ConfigIni.FileName);
            return SafePath.CombineFilePath(currentDir, includePath);
        }

        protected void ReadINIForControl(XNAControl control)
            => ReadINIForControl(control, control.Name);

        /// <summary>
        /// Applies a specific INI section to the given control. Used for child
        /// controls that are configured through sections prefixed by their
        /// parent's name (for example [PlayerNameOptionsPanel_btnClose]) to
        /// avoid colliding with same-named controls of the hosting window.
        /// </summary>
        protected void ReadINIForControl(XNAControl control, string sectionName)
        {
            var section = ConfigIni.GetSection(sectionName);
            if (section == null)
                return;

            Parser.Instance.SetPrimaryControl(this);

            // 处理控件段的 $Include 指令，合并子ini内容
            ProcessControlInclude(control, section);

            // shorthand for localization function
            static string Localize(XNAControl control, string attributeName, string defaultValue, TranslationNotificationLevel notificationLevel = TranslationNotificationLevel.Default)
                => Translation.Instance.LookUp(control, attributeName, defaultValue, notificationLevel);

            foreach (var kvp in section.Keys)
            {
                if (kvp.Key.StartsWith("$CC"))
                {
                    var child = CreateChildControl(control, kvp.Value);
                    // recursively build child's subtree
                    ReadINIForControl(child);
                    // initialize child control once subtree is created
                    child.Initialize();

                    if (child is ICompositeControl composite)
                    {
                        foreach (var sc in composite.SubControls)
                        {
                            ReadINIForControl(sc);
                            sc.Initialize();
                        }
                    }

                    // NOTE: Do NOT process late attributes here.
                    // Late attributes (e.g. $Toggles/$Opens/$Exits) are processed
                    // once the full control tree for the window has been created
                    // by calling ReadLateAttributesForControl(this) from Initialize().
                }
                else if (kvp.Key == "$X")
                {
                    control.X = Parser.Instance.GetExprValue(
                        Localize(control, kvp.Key, kvp.Value, TranslationNotificationLevel.Verbose), control);
                }
                else if (kvp.Key == "$Y")
                {
                    control.Y = Parser.Instance.GetExprValue(
                        Localize(control, kvp.Key, kvp.Value, TranslationNotificationLevel.Verbose), control);
                }
                else if (kvp.Key == "$Width")
                {
                    control.Width = Parser.Instance.GetExprValue(
                        Localize(control, kvp.Key, kvp.Value, TranslationNotificationLevel.Verbose), control);
                }
                else if (kvp.Key == "$Height")
                {
                    control.Height = Parser.Instance.GetExprValue(
                        Localize(control, kvp.Key, kvp.Value, TranslationNotificationLevel.Verbose), control);
                }
                else if (kvp.Key == "$TextAnchor" && control is XNALabel)
                {
                    // TODO refactor these to be more object-oriented
                    ((XNALabel)control).TextAnchor = (LabelTextAnchorInfo)Enum.Parse(typeof(LabelTextAnchorInfo), kvp.Value);
                }
                else if (kvp.Key == "$AnchorPoint" && control is XNALabel)
                {
                    string[] parts = kvp.Value.Split(',');
                    if (parts.Length != 2)
                        throw new FormatException("Invalid format for AnchorPoint: " + kvp.Value);
                    ((XNALabel)control).AnchorPoint = new Vector2(Parser.Instance.GetExprValue(parts[0], control), Parser.Instance.GetExprValue(parts[1], control));
                }
                else if (kvp.Key == "$OverscrollMargin" && control is XNAScrollPanel scrollPanel)
                {
                    string[] parts = kvp.Value.Split(',');
                    (int X, int Y) values = parts
                        .Select(s => Parser.Instance.GetExprValue(s, control))
                        .ToArray().AsTuple2();
                    scrollPanel.OverscrollMargin = new(values.X, values.Y);
                }
                else if (kvp.Key == "$OverscrollMarginX" && control is XNAScrollPanel scrollPanel1)
                {
                    scrollPanel1.OverscrollMargin = scrollPanel1.OverscrollMargin with
                    {
                        X = Parser.Instance.GetExprValue(kvp.Value, control)
                    };
                }
                else if (kvp.Key == "$OverscrollMarginY" && control is XNAScrollPanel scrollPanel2)
                {
                    scrollPanel2.OverscrollMargin = scrollPanel2.OverscrollMargin with
                    {
                        Y = Parser.Instance.GetExprValue(kvp.Value, control)
                    };
                }
                else if (kvp.Key == "$LeftClickAction")
                {
                    if (kvp.Value == "Disable")
                        control.LeftClick += (s, e) => Disable();
                }
                else
                {
                    control.ParseINIAttribute(ConfigIni, kvp.Key, kvp.Value);
                }
            }
        }

        /// <summary>
        /// Applies the INI sections of the direct children of the given control
        /// from this window's own INI file. Intended for windows that create
        /// their child controls in code instead of declaring them with $CC.
        /// </summary>
        protected void ReadINIForControlChildren(XNAControl control)
        {
            if (ConfigIni == null)
                return;

            foreach (XNAControl child in control.Children)
                ReadINIForControl(child);
        }

        /// <summary>
        /// Reads a second set of attributes for a control's child controls.
        /// Enables linking controls to controls that are defined after them.
        /// </summary>
        private void ReadLateAttributesForControl(XNAControl control)
        {
            // Shared implementation with XNAWindowBase (see INIControlLinkHelper).
            INIControlLinkHelper.ReadLateAttributes(ConfigIni, control);
        }

        private XNAControl CreateChildControl(XNAControl parent, string keyValue)
        {
            string[] parts = keyValue.Split(new char[] { ':' }, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length != 2)
                throw new INIConfigException("Invalid child control definition " + keyValue);

            string childName = parts[0];
            if (string.IsNullOrEmpty(childName))
                throw new INIConfigException("Empty name in child control definition for " + parent.Name);

            XNAControl childControl = ClientGUICreator.GetXnaControl(parts[1]);

            // [ScrollPanelMods] (default: No): when the declared type is a plain
            // XNAPanel and its own INI section opts in via ScrollPanelMods=Yes,
            // transparently upgrade the panel to an XNAScrollPanel. The $CC child
            // controls declared in the same section are then mounted onto the scroll
            // panel's ContentPanel (see below) and the panel becomes scrollable once
            // its content overflows - the INI author needs neither a nested scroll
            // panel section nor a change of the registration type.
            // Note: only exact XNAPanel instances are upgraded; typed subclasses
            // (XNAWindowBase, XNAOptionsPanel, ...) keep their declared behavior.
            if (childControl.GetType() == typeof(XNAPanel)
                && ConfigIni != null
                && ConfigIni.GetBooleanValue(childName, "ScrollPanelMods", false))
            {
                childControl = new XNAScrollPanel(WindowManager);
            }

            if (Array.Exists(childName.ToCharArray(), c => !char.IsLetterOrDigit(c) && c != '_'))
                throw new INIConfigException("Names of INItializableWindow child controls must consist of letters, digits and underscores only. Offending name: " + parts[0]);

            childControl.Name = childName;

            // XNAScrollPanel hosts scrollbars and a content panel as its direct
            // children, so $CC child controls must be mounted onto its ContentPanel
            // rather than the scroll panel itself. ContentPanel is a protected field,
            // so it is accessed via reflection here.
            if (parent is XNAScrollPanel scrollPanel)
            {
                FieldInfo contentPanelField = typeof(XNAScrollPanel).GetField("ContentPanel",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (contentPanelField?.GetValue(scrollPanel) is XNAPanel contentPanel)
                {
                    contentPanel.AddChildWithoutInitialize(childControl);
                    return childControl;
                }
            }

            parent.AddChildWithoutInitialize(childControl);
            return childControl;
        }
    }
}
