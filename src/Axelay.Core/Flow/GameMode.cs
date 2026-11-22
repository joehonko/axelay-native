namespace Axelay.Core.Flow;

/// <summary>
/// Which game the player chose (decision 0006). <see cref="Classic"/> is the original, exact: every replay test runs in it. <see cref="New"/>
/// may depart from the original (remixed content: boss rush, harder fire, ...), each departure a recorded decision. Core reads the mode
/// only through <see cref="GameFlow.PlayMode"/> (latched when a game starts), so classic code paths stay untouched.
/// </summary>
public enum GameMode
{
    Classic = 0,
    New = 1,
}
