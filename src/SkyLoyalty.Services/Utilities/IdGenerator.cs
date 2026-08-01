using System.Globalization;

namespace SkyLoyalty.Services.Utilities;

/// <summary>
/// Sequential customer IDs like <c>C000142</c>. Not cryptographic — just a
/// stable, human-friendly key for the customers master file.
/// </summary>
public static class IdGenerator
{
    public static string NextCustomerId(int existingCount)
        => "C" + (existingCount + 1).ToString("D6", CultureInfo.InvariantCulture);
}
