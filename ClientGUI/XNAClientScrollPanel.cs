using System.Collections.Generic;
using System.Linq;

using Rampastring.XNAUI;
using Rampastring.XNAUI.XNAControls;

namespace ClientGUI;

public class XNAClientScrollPanel : XNAScrollPanel, ICompositeControl
{
    public IReadOnlyList<XNAControl> SubControls
        => [ContentPanel, HorizontalScrollBar, VerticalScrollBar, CornerPanel];

    public XNAClientScrollPanel(WindowManager windowManager) : base(windowManager) { }

    protected override void ComposeControls()
    {
        // This is needed for the control composition to work properly, as otherwise
        // the controls will be initialized twice via INItializableWindow system.
        // ContentPanel is already mounted (without initialization) in the
        // XNAScrollPanel constructor, so re-adding it here would throw
        // ("Child controls cannot be shared between controls"); only mount
        // the controls that are not part of the tree yet.
        if (!Children.Contains(ContentPanel))
            AddChildWithoutInitialize(ContentPanel);
        AddChildWithoutInitialize(HorizontalScrollBar);
        AddChildWithoutInitialize(VerticalScrollBar);
        AddChildWithoutInitialize(CornerPanel);
    }
}