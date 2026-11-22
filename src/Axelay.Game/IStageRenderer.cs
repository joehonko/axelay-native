using Axelay.Core.Stage;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Axelay.Game;

/// <summary>A stage's picture from the frame view: <see cref="StageRenderer"/> for the top view, <see cref="SideViewRenderer"/> for
/// the side view (the host picks by the session's stage).</summary>
public interface IStageRenderer : IDisposable
{
    /// <summary>Takes the frame view the next pictures show.</summary>
    void Update(StageFrameView view);

    /// <summary>Draws into <paramref name="area"/> of the current target (reference: the 256x224 picture scaled up with hard edges).</summary>
    void Draw(Rectangle area, bool reference);

    /// <summary>The reference picture (256x224).</summary>
    RenderTarget2D RenderReference();

    /// <summary>The native picture at that size; the caller disposes it.</summary>
    RenderTarget2D RenderNative(int width, int height);
}
