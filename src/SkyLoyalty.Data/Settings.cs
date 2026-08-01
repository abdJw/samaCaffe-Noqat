namespace SkyLoyalty.Data;

/// <summary>
/// Contents of <c>config\settings.json</c>. Loaded on startup.
/// </summary>
public sealed record Settings(
    string DataRoot,
    string ShopWaNumber,
    string BranchId,
    AuthConfig? Auth = null,
    BackupConfig? Backup = null,
    RedemptionPolicy? Redemption = null);

/// <summary>
/// Cashier + manager accounts are username+password (used at login).
/// The manager PIN is a session-elevation shortcut (default 123456, rotatable).
/// All hashes are Base64 PBKDF2-SHA256 over a 16-byte salt (100k iters).
/// </summary>
public sealed record AuthConfig(
    UserAccount? Cashier,
    UserAccount? Manager,
    string? ManagerPinHash,
    string? ManagerPinSalt);

public sealed record UserAccount(
    string Username,
    string PasswordHash,
    string PasswordSalt);

public sealed record BackupConfig(
    string SecondaryPath,
    int DailyRetention = 30,
    int MonthlyRetention = 12);

public sealed record RedemptionPolicy(
    int ManagerPinThreshold = 200);
