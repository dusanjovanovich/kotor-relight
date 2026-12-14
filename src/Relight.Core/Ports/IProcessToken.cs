namespace Relight.Core.Ports;

/// <summary>
/// What Windows says about Relight's own process. An elevated run ("Run as administrator") may belong to
/// another account's profile (Windows 11's Administrator protection gives it one of its own), so the record
/// and backups it writes under %LOCALAPPDATA% would be where a later, normal run cannot find them.
/// </summary>
public interface IProcessToken
{
    /// <summary>The token's elevation type (TokenElevationType). <see cref="TokenElevation.Unknown"/> where it cannot be read or there is none (not Windows).</summary>
    TokenElevation Elevation { get; }
}

/// <summary>
/// Windows' TOKEN_ELEVATION_TYPE, plus Unknown. Only <see cref="Full"/> counts as elevated for Relight's refusals:
/// <see cref="Default"/> is a token without a linked one (UAC off, or the built-in Administrator account), whose
/// "elevated" run uses the same profile as every other run of that user (M5e audit M5).
/// </summary>
public enum TokenElevation
{
    /// <summary>The token could not be read, or there is no Windows token: nothing to refuse on.</summary>
    Unknown = 0,

    /// <summary>TokenElevationTypeDefault: no linked token (UAC off, a standard user, or the built-in Administrator).</summary>
    Default = 1,

    /// <summary>TokenElevationTypeFull: the elevated half of a split token ("Run as administrator" with UAC on).</summary>
    Full = 2,

    /// <summary>TokenElevationTypeLimited: the filtered half of a split token (an administrator's normal run).</summary>
    Limited = 3,
}
