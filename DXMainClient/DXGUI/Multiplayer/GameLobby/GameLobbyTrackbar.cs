using DTAClient.DXGUI.Generic;

using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace DTAClient.DXGUI.Multiplayer.GameLobby;

public class GameLobbyTrackbar : GameSessionTrackbar
{
    public GameLobbyTrackbar(WindowManager windowManager) : base(windowManager) { }

    /// <summary>
    /// The last host-defined value for this trackbar.
    /// Defaults to the initial value after the trackbar has been initialized,
    /// but its value is only changed by user interaction.
    /// </summary>
    public int HostValue { get; set; }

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
                configView.TrackBars.Add(this);
                break;
            }

            parent = parent.Parent;
        }

        base.Initialize();

        HostValue = Value;
    }

    public override void OnLeftClick(InputEventArgs inputEventArgs)
    {
        if (!CanChangeByCurrentPlayer())
        {
            inputEventArgs.Handled = true;
            return;
        }

        base.OnLeftClick(inputEventArgs);
    }

    public override void OnMouseOnControl()
    {
        if (!CanChangeByCurrentPlayer())
            return;

        base.OnMouseOnControl();
    }

    public override void OnMouseScrolled(InputEventArgs inputEventArgs)
    {
        if (!CanChangeByCurrentPlayer())
            return;

        base.OnMouseScrolled(inputEventArgs);
    }

    private bool CanChangeByCurrentPlayer()
    {
        XNAControl current = Parent;
        while (current != null)
        {
            if (current is MultiplayerGameLobby multiplayerLobby)
                return multiplayerLobby.IsHost;

            current = current.Parent;
        }

        return true;
    }
}
