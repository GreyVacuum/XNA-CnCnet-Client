using System;

using ClientCore;

using DTAClient.DXGUI.Generic;

using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Campaign;

public class CampaignCheckBox : GameSessionCheckBox
{
    public CampaignCheckBox(WindowManager windowManager) : base (windowManager) { }
    
    public bool ResetToDefaultOnGameExit { get; private set; }

    public override void Initialize()
    {
        // Find the campaign selector that this control belongs to and register ourselves as a game option.

        XNAControl parent = Parent;
        while (true)
        {
            if (parent == null)
                break;

            // oh no, we have a circular class reference here!
            if (parent is CampaignSelector configView)
            {
                configView.CheckBoxes.Add(this);
                break;
            }

            parent = parent.Parent;
        }

        base.Initialize();
    }

    protected override void ParseControlINIAttribute(IniFile iniFile, string key, string value)
    {
        // SpawnWriteCustom / SpawnWriteCustomN：将 SpawnIni 条目写入 spawnmap.ini（map code），
        // 战役模式下必须开启 CopyMissionsToSpawnmapINI 才会生成 spawnmap.ini
        if (key.StartsWith("SpawnWriteCustom") && Conversions.BooleanFromString(value, false) &&
            !ClientConfiguration.Instance.CopyMissionsToSpawnmapINI)
        {
            throw new Exception($"Campaign settings can't affect map code if {nameof(ClientConfiguration.Instance.CopyMissionsToSpawnmapINI)} is disabled!\n\n"
                + $"Offending setting control: {Name}");
        }

        switch (key)
        {
            case "ResetToDefaultOnGameExit":
                ResetToDefaultOnGameExit = Conversions.BooleanFromString(value, false);
                return;

            case "CustomIniPath" when !ClientConfiguration.Instance.CopyMissionsToSpawnmapINI:
                throw new Exception($"Campaign settings can't affect map code if {nameof(ClientConfiguration.Instance.CopyMissionsToSpawnmapINI)} is disabled!\n\n"
                    + $"Offending setting control: {Name}");
        }
        
        base.ParseControlINIAttribute(iniFile, key, value);
    }
}