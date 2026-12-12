using Relight.Core.Games;

namespace Relight.Core.Ports;

/// <summary>Supplies the description of the game Relight works on.</summary>
public interface IGameProfileProvider
{
    /// <summary>The profile for KOTOR 1 on Steam.</summary>
    GameProfile Profile { get; }
}
