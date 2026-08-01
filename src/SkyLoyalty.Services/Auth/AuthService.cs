using System.Security.Cryptography;
using System.Text;
using SkyLoyalty.Data;
using SkyLoyalty.Domain;

namespace SkyLoyalty.Services.Auth;

/// <summary>
/// Two auth surfaces:
///   • <see cref="Authenticate(string, string)"/> — username + password at login.
///   • <see cref="Authenticate(string)"/>          — manager PIN, elevates a
///                                                   cashier session in-place.
/// Everything is PBKDF2-SHA256 / 100k iterations, constant-time compared.
/// </summary>
public sealed class AuthService : IAuthService
{
    private readonly IAuthConfig _config;

    public AuthService(IAuthConfig config)
    {
        _config = config;
    }

    public LoginResult Authenticate(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            return LoginResult.Failed;
        }

        // Manager beats cashier if both usernames somehow match — safer default.
        if (IsMatch(_config.Manager, username, password))
        {
            return new LoginResult(Role.Manager, _config.Manager!.Username);
        }

        if (IsMatch(_config.Cashier, username, password))
        {
            return new LoginResult(Role.Cashier, _config.Cashier!.Username);
        }

        return LoginResult.Failed;
    }

    public Role Authenticate(string pin)
    {
        if (string.IsNullOrWhiteSpace(pin))
        {
            return Role.None;
        }

        if (CheckHash(pin, _config.ManagerPinHash, _config.ManagerPinSalt))
        {
            return Role.Manager;
        }

        return Role.None;
    }

    public static (string hash, string salt) HashCredential(string plaintext)
    {
        Span<byte> saltBytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(saltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            password: Encoding.UTF8.GetBytes(plaintext),
            salt: saltBytes,
            iterations: 100_000,
            hashAlgorithm: HashAlgorithmName.SHA256,
            outputLength: 32);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(saltBytes));
    }

    // Back-compat aliases.
    public static (string hash, string salt) HashPin(string pin) => HashCredential(pin);
    public static (string hash, string salt) HashPassword(string password) => HashCredential(password);

    private static bool IsMatch(UserAccount? account, string username, string password)
    {
        if (account is null) return false;
        if (!string.Equals(account.Username, username, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return CheckHash(password, account.PasswordHash, account.PasswordSalt);
    }

    private static bool CheckHash(string plaintext, string? storedHash, string? storedSalt)
    {
        if (string.IsNullOrEmpty(storedHash) || string.IsNullOrEmpty(storedSalt))
        {
            return false;
        }

        try
        {
            var salt = Convert.FromBase64String(storedSalt);
            var expected = Convert.FromBase64String(storedHash);
            var actual = Rfc2898DeriveBytes.Pbkdf2(
                password: Encoding.UTF8.GetBytes(plaintext),
                salt: salt,
                iterations: 100_000,
                hashAlgorithm: HashAlgorithmName.SHA256,
                outputLength: expected.Length);
            return CryptographicOperations.FixedTimeEquals(expected, actual);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

public sealed record LoginResult(Role Role, string OperatorLabel)
{
    public bool Success => Role != Role.None;
    public static LoginResult Failed { get; } = new(Role.None, string.Empty);
}

public interface IAuthConfig
{
    UserAccount? Cashier { get; }
    UserAccount? Manager { get; }
    string? ManagerPinHash { get; }
    string? ManagerPinSalt { get; }
}
