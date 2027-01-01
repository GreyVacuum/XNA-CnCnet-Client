using System;

using ClientCore;

using DTAClient.DXGUI.Generic;

using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Multiplayer.GameLobby;

public class GameLobbyTextBox : GameSessionTextBox
{
    public GameLobbyTextBox(WindowManager windowManager) : base(windowManager) { }

    /// <summary>
    /// The last host-defined text for this text box.
    /// Defaults to the initial text after the text box has been initialized,
    /// but its value is only changed by user interaction.
    /// </summary>
    public string HostText { get; set; } = string.Empty;

    public override void Initialize()
    {
        // Find the game lobby that this control belongs to and register ourselves as a game option.

        XNAControl parent = Parent;
        while (true)
        {
            if (parent == null)
                break;

            // oh no, we have a circular class reference here!
            if (parent is GameLobbyBase configView)
            {
                configView.TextBoxes.Add(this);
                break;
            }

            parent = parent.Parent;
        }

        // The multiplayer GO broadcast encodes the text box value as an integer,
        // so free-text boxes cannot be synchronized between lobby players.
        // Skirmish lobbies don't sync options, so free text is allowed there.
        if (!IntegerOnly && IsInMultiplayerLobby())
            throw new ClientConfigurationException(
                "GameLobbyTextBox requires IntegerOnly=true inside multiplayer lobbies so that its value can be synchronized between players! " +
                "Offending control: " + Name);

        base.Initialize();

        HostText = Text;
    }

    private bool IsInMultiplayerLobby()
    {
        XNAControl current = Parent;
        while (current != null)
        {
            if (current is MultiplayerGameLobby)
                return true;

            current = current.Parent;
        }

        return false;
    }
}
