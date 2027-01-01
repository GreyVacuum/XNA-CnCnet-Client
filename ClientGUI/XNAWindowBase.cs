using ClientCore;
using ClientCore.I18N;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;
using System;
using System.Linq;
using System.Collections.Generic;

namespace ClientGUI
{
    public class XNAWindowBase : XNAPanel
    {
        public XNAWindowBase(WindowManager windowManager) : base(windowManager)
        {
            PanelBackgroundDrawMode = PanelBackgroundImageDrawMode.TILED;
        }

        /// <summary>
        /// Whether this control parses its own <c>[Name]ExtraControls</c> section
        /// (and thus can host extra controls defined in the same INI file).
        /// Defaults to <c>false</c> in <see cref="XNAWindowBase"/>; <see cref="XNAOptionsPanel"/>
        /// defaults to <c>true</c>. Can be overridden per control via the
        /// <c>EnabledExtraControls</c> INI attribute (e.g. <c>[PhobosPanel]
        /// EnabledExtraControls=Yes</c>).
        /// </summary>
        public bool EnabledExtraControls { get; set; }

        protected override void ParseControlINIAttribute(IniFile iniFile, string key, string value)
        {
            switch (key)
            {
                case "EnabledExtraControls":
                    EnabledExtraControls = Conversions.BooleanFromString(value, EnabledExtraControls);
                    return;
            }

            base.ParseControlINIAttribute(iniFile, key, value);
        }

        protected virtual IEnumerable<XNAControl> GetChildrenForINIProcessing()
        {
            return Children;
        }

        protected virtual void ParseExtraControls(IniFile iniFile, string sectionName)
        {
            ParseExtraControlsFor(iniFile, this, sectionName);
        }

        /// <summary>
        /// Creates the controls defined in <paramref name="sectionName"/> and adds
        /// them to <paramref name="host"/>. Recursively processes each newly created
        /// control's own <c>[Name]ExtraControls</c> section, so extra controls can
        /// host their own extra controls (e.g. a custom <c>XNAPanel</c> registered
        /// via <c>[GameOptionsPanelExtraControls]</c> can have its children defined
        /// in <c>[PhobosPanelExtraControls]</c>).
        /// </summary>
        private void ParseExtraControlsFor(IniFile iniFile, XNAControl host, string sectionName)
        {
            var section = iniFile.GetSection(sectionName);

            if (section == null)
                return;

            foreach (var kvp in section.Keys)
            {
                string[] parts = kvp.Value.Split(':');
                if (parts.Length != 2)
                    throw new ClientConfigurationException("Invalid ExtraControl specified in " + host.Name + ": " + kvp.Value);

                // When the host is a scroll panel, the declared extra controls are
                // mounted onto its ContentPanel, so they must also be taken into
                // account by the duplicate-name check.
                IEnumerable<XNAControl> existingChildren = host is XNAScrollPanel existingHostPanel
                    ? existingHostPanel.GetChildrenForINIProcessing()
                    : host.Children;

                if (!existingChildren.Any(child => child.Name == parts[0]))
                {
                    XNAControl control = ClientGUICreator.GetXnaControl(parts[1]);

                    // [ScrollPanelMods] (default: No): when the declared type is a plain
                    // XNAPanel and its own INI section opts in via ScrollPanelMods=Yes,
                    // transparently upgrade the panel to an XNAScrollPanel. Same
                    // convention as the $CC handling in INItializableWindow.
                    if (control.GetType() == typeof(XNAPanel)
                        && iniFile.GetBooleanValue(parts[0], "ScrollPanelMods", false))
                        control = new XNAScrollPanel(WindowManager);

                    control.Name = parts[0];
                    control.DrawOrder = -host.Children.Count;

                    // An INItializableWindow normally loads its configuration from a
                    // dedicated {Name}.ini file. When it is registered as an extra
                    // control, initialize it from the host window's INI file instead,
                    // so its [Name] section and $CC child controls can be declared
                    // in the same file that registers the window.
                    if (control is INItializableWindow iniWindow)
                        iniWindow.ExternalIniFile = iniFile;

                    // A scroll panel host mounts its declared extra controls onto the
                    // ContentPanel, so they scroll together with the content instead of
                    // overlapping the scrollbars.
                    if (host is XNAScrollPanel contentHost)
                        contentHost.AddContentChild(control);
                    else
                        host.AddChild(control);

                    // Composite controls (e.g. XNAClientScrollPanel, MapPreviewBox) mount
                    // their sub-controls without initializing them, expecting the INI system
                    // to initialize the sub-controls (same as the $CC handling in
                    // INItializableWindow). Initialize them here for the window model,
                    // where attributes are applied later via ReadChildControlAttributes.
                    if (control is ICompositeControl composite)
                    {
                        foreach (var sc in composite.SubControls)
                            sc.Initialize();
                    }

                    // Recursively allow the new extra control to host its own
                    // extra controls via a [Name]ExtraControls section. Enabled
                    // by default for XNAOptionsPanel-derived controls (which
                    // already use the same mechanism); other control types
                    // (XNAPanel, INItializableWindow, ...) default to disabled
                    // and opt in via [Name]EnabledExtraControls=Yes.
                    bool extraControlsEnabled = iniFile.GetBooleanValue(
                        control.Name, "EnabledExtraControls", control is XNAOptionsPanel);

                    if (extraControlsEnabled)
                        ParseExtraControlsFor(iniFile, control, control.Name + "ExtraControls");
                }
            }
        }

        protected virtual void ReadChildControlAttributes(IniFile iniFile)
        {
            bool iniFeaturesEnabled = ClientConfiguration.Instance.AllowedAllAspectsWindowINItializable;

            if (iniFeaturesEnabled)
            {
                ProcessExpressionAttributes(iniFile, this);
            }

            foreach (XNAControl child in Children)
            {
                if (!(typeof(XNAWindowBase).IsAssignableFrom(child.GetType())))
                    child.GetAttributes(iniFile);
            }

            if (iniFeaturesEnabled)
            {
                ProcessExpressionAttributes(iniFile, this);
            }

            // Process late attributes ($Toggles / $Opens / $Exits and their indexed
            // variants $ToggleN / $OpenN / $ExitN) once the full control tree has
            // been built, so controls can link to controls defined after them.
            INIControlLinkHelper.ReadLateAttributes(iniFile, this);
        }

        private void ProcessExpressionAttributes(IniFile iniFile, XNAControl control)
        {
            if (Parser.Instance == null)
                _ = new Parser(WindowManager);

            Parser.Instance.SetPrimaryControl(this);

            ProcessControlExpressionAttributes(iniFile, control);
        }

        private static void ProcessControlExpressionAttributes(IniFile iniFile, XNAControl control)
        {
            var section = iniFile.GetSection(control.Name);
            if (section != null)
            {
                foreach (var kvp in section.Keys)
                {
                    switch (kvp.Key)
                    {
                        case "$X":
                            control.X = Parser.Instance.GetExprValue(
                                Translation.Instance.LookUp(control, kvp.Key, kvp.Value, TranslationNotificationLevel.Verbose), control);
                            break;
                        case "$Y":
                            control.Y = Parser.Instance.GetExprValue(
                                Translation.Instance.LookUp(control, kvp.Key, kvp.Value, TranslationNotificationLevel.Verbose), control);
                            break;
                        case "$Width":
                            control.Width = Parser.Instance.GetExprValue(
                                Translation.Instance.LookUp(control, kvp.Key, kvp.Value, TranslationNotificationLevel.Verbose), control);
                            break;
                        case "$Height":
                            control.Height = Parser.Instance.GetExprValue(
                                Translation.Instance.LookUp(control, kvp.Key, kvp.Value, TranslationNotificationLevel.Verbose), control);
                            break;
                        case "$TextAnchor":
                            if (control is XNALabel label)
                                label.TextAnchor = (LabelTextAnchorInfo)Enum.Parse(typeof(LabelTextAnchorInfo),
                                    Translation.Instance.LookUp(control, kvp.Key, kvp.Value, TranslationNotificationLevel.Verbose));
                            break;
                        case "$AnchorPoint":
                            if (control is XNALabel anchorLabel)
                            {
                                string[] parts = Translation.Instance.LookUp(control, kvp.Key, kvp.Value, TranslationNotificationLevel.Verbose).Split(',');
                                if (parts.Length != 2)
                                    throw new FormatException("Invalid format for AnchorPoint: " + kvp.Value);
                                anchorLabel.AnchorPoint = new Vector2(
                                    Parser.Instance.GetExprValue(parts[0], control),
                                    Parser.Instance.GetExprValue(parts[1], control));
                            }
                            break;
                        case "$LeftClickAction":
                            string actionValue = Translation.Instance.LookUp(control, kvp.Key, kvp.Value, TranslationNotificationLevel.Verbose);
                            if (actionValue == "Disable")
                                control.LeftClick += (s, e) => control.Disable();
                            break;
                    }
                }
            }

            IEnumerable<XNAControl> children;
            if (control is XNAOptionsPanel optionsPanel)
                children = optionsPanel.GetChildrenForINIProcessing();
            else if (control is XNAWindowBase windowBase)
                children = windowBase.GetChildrenForINIProcessing();
            else if (control is XNAScrollPanel scrollPanel)
                children = scrollPanel.GetChildrenForINIProcessing();
            else
                children = control.Children;

            foreach (var child in children)
                ProcessControlExpressionAttributes(iniFile, child);
        }

        protected virtual XNAControl CreateControl(GUICreator guiCreator, string controlTypeName, string controlName)
        {
            var control = guiCreator.CreateControl(WindowManager, controlTypeName);
            control.Name = controlName;
            control.DrawOrder = -Children.Count;
            AddChild(control);
            return control;
        }
    }
}
