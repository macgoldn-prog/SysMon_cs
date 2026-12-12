using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using sysmon.Data;
using sysmon.Domain;
using sysmon.Inputs;

namespace sysmon.Application;

public class AuthorisationService
{
    private readonly AppDbContext _objDbContext;

    public AuthorisationService(AppDbContext objDbContext)
    {
        _objDbContext = objDbContext;
    }

    public async Task<UserAccount?> AuthenticateAsync(LoginInput objInput)
    {
        string sNormalizedUsername = objInput.sUsername.Trim();

        UserAccount? objUser = await _objDbContext.lstUserAccounts
            .FirstOrDefaultAsync(x => x.sUsername == sNormalizedUsername && x.bIsActive);

        if (objUser is null)
        {
            return null;
        }

        if (!VerifyPassword(objInput.sPassword, objUser.sPasswordHash))
        {
            return null;
        }

        objUser.dtLastLoginAtUtc = DateTime.UtcNow;

        AuditLog objAudit = new AuditLog
        {
            eEventType = AuditEventType.UserLoggedIn,
            iPerformedByUserID = objUser.iID,
            dtRecordedAtUtc = DateTime.UtcNow,
            sDetails = $"User '{objUser.sUsername}' signed in."
        };

        _objDbContext.lstAuditLogs.Add(objAudit);
        await _objDbContext.SaveChangesAsync();

        return objUser;
    }

    public async Task<(bool bSuccess, string sErrorMessage, UserAccount? objCreatedUser)> RegisterAsync(RegisterInput objInput)
    {
        string sNormalizedUsername = objInput.sUsername.Trim();

        bool bUsernameTaken = await _objDbContext.lstUserAccounts
            .AnyAsync(x => x.sUsername == sNormalizedUsername);

        if (bUsernameTaken)
        {
            return (false, "That username is already taken.", null);
        }

        UserAccount objUser = new UserAccount
        {
            sUsername = sNormalizedUsername,
            sPasswordHash = HashPassword(objInput.sPassword),
            sRole = objInput.sRole.Trim(),
            bIsActive = true,
            dtCreatedAtUtc = DateTime.UtcNow
        };

        _objDbContext.lstUserAccounts.Add(objUser);
        await _objDbContext.SaveChangesAsync();

        AuditLog objAudit = new AuditLog
        {
            eEventType = AuditEventType.UserRegistered,
            iPerformedByUserID = objUser.iID,
            dtRecordedAtUtc = DateTime.UtcNow,
            sDetails = $"Registered account '{objUser.sUsername}' with role '{objUser.sRole}'."
        };

        _objDbContext.lstAuditLogs.Add(objAudit);
        await _objDbContext.SaveChangesAsync();

        return (true, string.Empty, objUser);
    }

    public async Task<UserAccount?> GetByIdAsync(int iUserID)
    {
        return await _objDbContext.lstUserAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.iID == iUserID);
    }

    private static string HashPassword(string sPassword)
    {
        byte[] arrSalt = RandomNumberGenerator.GetBytes(16);
        byte[] arrHash = Rfc2898DeriveBytes.Pbkdf2(
            sPassword,
            arrSalt,
            100_000,
            HashAlgorithmName.SHA256,
            32);

        return $"{Convert.ToBase64String(arrSalt)}:{Convert.ToBase64String(arrHash)}";
    }

    private static bool VerifyPassword(string sPassword, string sStoredHash)
    {
        string[] arrParts = sStoredHash.Split(':', StringSplitOptions.RemoveEmptyEntries);
        if (arrParts.Length != 2)
        {
            return false;
        }

        byte[] arrSalt = Convert.FromBase64String(arrParts[0]);
        byte[] arrExpectedHash = Convert.FromBase64String(arrParts[1]);
        byte[] arrActualHash = Rfc2898DeriveBytes.Pbkdf2(
            sPassword,
            arrSalt,
            100_000,
            HashAlgorithmName.SHA256,
            32);

        return CryptographicOperations.FixedTimeEquals(arrExpectedHash, arrActualHash);
    }
}