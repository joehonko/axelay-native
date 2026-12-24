using Axelay.Core.Flow;
using Axelay.Core.Player;

namespace Axelay.Core.Tests;

/// <summary>The Konami logo's frame number stays inside the pack's four frames, also after an earlier logo was skipped part way.</summary>
public class LogoScreenTests
{
    [Fact]
    public void ALogoAfterASkippedOneStartsAtTheFirstFrames()
    {
        for (int skipAfter = 1; skipAfter < 700; skipAfter++)
        {
            var logo = new LogoScreen();
            ushort step = 0;
            logo.Reset();
            for (int i = 0; i < skipAfter && !logo.Done; i++) logo.Step(++step, Pad.None);   // skipped here: the flow just stops stepping it
            logo.Reset();
            while (logo.State <= 1)
            {
                logo.Step(++step, Pad.None);
                Assert.InRange(logo.View().Frame, -1, 3);
            }
        }
    }
}
