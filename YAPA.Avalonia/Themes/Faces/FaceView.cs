using System;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace YAPA.Avalonia.Themes.Faces;

/// <summary>
/// A themed timer layout. Its DataContext is a <see cref="TimerFace"/>; its colours and type come
/// from the theme's resources on its host. Faces size themselves: the width in their XAML, the
/// height from what they hold.
/// </summary>
public abstract class FaceView : UserControl
{
    // A subclass would otherwise look for a control theme of its own type and find none.
    protected override Type StyleKeyOverride => typeof(UserControl);

    /// <summary>Where the actions menu opens from when called by keyboard: the face's ⋯ button.</summary>
    public Control? MenuAnchor => this.FindControl<Control>("MenuButton");

    /// <summary>The face for a layout.</summary>
    public static FaceView For(FaceLayout layout) => layout switch
    {
        FaceLayout.Capsule => new CapsuleFace(),
        FaceLayout.Ring => new RingFace(),
        FaceLayout.Float => new FloatFace(),
        FaceLayout.Strip => new StripFace(),
        FaceLayout.Blocks => new BlocksFace(),
        FaceLayout.Terminal => new TerminalFace(),
        _ => new CardFace(),
    };
}

public partial class CardFace : FaceView
{
    public CardFace() => AvaloniaXamlLoader.Load(this);
}

public partial class CapsuleFace : FaceView
{
    public CapsuleFace() => AvaloniaXamlLoader.Load(this);
}

public partial class RingFace : FaceView
{
    public RingFace() => AvaloniaXamlLoader.Load(this);
}

public partial class FloatFace : FaceView
{
    public FloatFace() => AvaloniaXamlLoader.Load(this);
}

public partial class StripFace : FaceView
{
    public StripFace() => AvaloniaXamlLoader.Load(this);
}

public partial class BlocksFace : FaceView
{
    public BlocksFace() => AvaloniaXamlLoader.Load(this);
}

public partial class TerminalFace : FaceView
{
    public TerminalFace() => AvaloniaXamlLoader.Load(this);
}
