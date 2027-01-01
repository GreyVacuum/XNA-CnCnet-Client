using ClientCore;
using Rampastring.Tools;
using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

using DTAClient.DXGUI.Generic;

namespace DTAClient.DXGUI.Campaign;

public class CampaignTrackbar : GameSessionTrackbar
{
    public CampaignTrackbar(WindowManager windowManager) : base(windowManager) { }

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
                configView.TrackBars.Add(this);
                break;
            }

            parent = parent.Parent;
        }

        base.Initialize();
    }

    protected override void ParseControlINIAttribute(IniFile iniFile, string key, string value)
    {
        // SpawnWriteCustom / DataWriteMode=MAPCODE / CustomIniPath：
        // 均会写入或应用 map code，战役模式下必须开启 CopyMissionsToSpawnmapINI
        if (key.StartsWith("SpawnWriteCustom") && Conversions.BooleanFromString(value, false) &&
            !ClientConfiguration.Instance.CopyMissionsToSpawnmapINI)
            throw new ClientConfigurationException("SpawnWriteCustom is set to true, but " +
                "CopyMissionsToSpawnmapINI is disabled in client definitions. Values cannot be " +
                "written to map code. Please fix SpawnWriteCustom or enable CopyMissionsToSpawnmapINI! " +
                "Offending control: " + Name);

        if (key == "DataWriteMode" && value.ToUpper() == "MAPCODE" &&
            !ClientConfiguration.Instance.CopyMissionsToSpawnmapINI)
            throw new ClientConfigurationException("DataWriteMode=MAPCODE is set, but " +
                "CopyMissionsToSpawnmapINI is disabled in client definitions. INI files cannot be " +
                "applied to map code. Please fix DataWriteMode or enable CopyMissionsToSpawnmapINI! " +
                "Offending control: " + Name);

        if (key == "CustomIniPath" && !ClientConfiguration.Instance.CopyMissionsToSpawnmapINI)
            throw new ClientConfigurationException("CustomIniPath is set, but " +
                "CopyMissionsToSpawnmapINI is disabled in client definitions. INI files cannot be " +
                "applied to map code. Please fix CustomIniPath or enable CopyMissionsToSpawnmapINI! " +
                "Offending control: " + Name);

        switch (key)
        {
            case "ResetToDefaultOnGameExit":
                ResetToDefaultOnGameExit = Conversions.BooleanFromString(value, false);
                return;
        }

        base.ParseControlINIAttribute(iniFile, key, value);
    }
}
