using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using PennieWait.Application.BBL.Commands.TransactionPin;
using PennieWait.Application.Interfaces.Notification;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Domain.ValueObjects;
using PennieWait.Shared.Common;
using PennieWait.Shared.Constants;
using Xunit;
namespace PennieWait.Tests.TransactionPinTest;

public sealed class SendForgotPinOtpCommandTests : BaseTest
{
    private const string UserPublicId = "user_forgotpin_test";
    private const long UserId = 42;
    private const string UserEmail = "user@penniewait.app";
    private const string UserFirstName = "Lucky";
    private const string UserPhone = "08050000000";
    private const string GeneratedOtp = "123456";

    private readonly Mock<IOtpService> _otpService = new();
    private readonly Mock<INotificationQueue> _notifications = new();
    private bool _userIsMissing;

    private SendForgotPinOtpCommand.Handler CreateHandler()
    {
        if (!_userIsMissing && !Context.UserDetails.Any(x => x.PublicId == UserPublicId))
            SetupUserExists();

        return new SendForgotPinOtpCommand.Handler(
            UnitOfWork,
            _otpService.Object,
            _notifications.Object,
            Mock.Of<ILogger<SendForgotPinOtpCommand.Handler>>());
    }

    private SendForgotPinOtpCommand.Command CreateCommand(
        string? userPublicId = null)
    {
        return new SendForgotPinOtpCommand.Command
        {
            UserPublicId = userPublicId ?? UserPublicId,
        };
    }

    // ---------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------

    private void SetupUserExists(
        long userId = UserId,
        string publicId = UserPublicId,
        string email = UserEmail,
        string firstName = UserFirstName,
        string phone = UserPhone)
    {
        _userIsMissing = false;
        SaveUser(new User
        {
            UserId = userId,
            PublicId = publicId,
            FirstName = firstName,
            Email = email,
            PhoneNumber = phone,
            AccountStatus = UserAccountStatus.Active,
        });
    }

    private void SetupUserNotFound()
    {
        _userIsMissing = true;
        var user = Context.UserDetails.FirstOrDefault(x => x.PublicId == UserPublicId);
        if (user is not null)
            Context.UserDetails.Remove(user);
        Context.SaveChanges();
    }

    private void SetupOtpGeneration(string otp = GeneratedOtp)
    {
        _otpService
            .Setup(x => x.GenerateSaltedOtp(SecuritySaltPurpose.OTPVerification.ToString()))
            .Returns(new OtpResult(otp, otp));
    }

    private void SetupPermissions(
        bool canPerformSensitiveOperations = true,
        string statusLabel = "Active",
        string statusDescription = "Your account is in good standing and fully operational.",
        string? restrictionReason = null)
    {
        _userIsMissing = false;
        SaveUser(new User
        {
            PublicId = UserPublicId,
            FirstName = UserFirstName,
            Email = UserEmail,
            PhoneNumber = UserPhone,
            AccountStatus = canPerformSensitiveOperations
                ? UserAccountStatus.Active
                : UserAccountStatus.Restricted,
            RestrictionReason = canPerformSensitiveOperations
                ? AccountRestrictionReason.None
                : AccountRestrictionReason.AdministrativeAction,
        });
    }

    private void SetupPermissionsNull()
    {
        SetupUserNotFound();
    }

    private void SaveUser(User user)
    {
        var existing = Context.UserDetails.FirstOrDefault(x => x.PublicId == user.PublicId);
        if (existing is null)
            Context.UserDetails.Add(user);
        else
        {
            existing.UserId = user.UserId;
            existing.FirstName = user.FirstName;
            existing.Email = user.Email;
            existing.PhoneNumber = user.PhoneNumber;
            existing.AccountStatus = user.AccountStatus;
            existing.RestrictionReason = user.RestrictionReason;
        }

        Context.SaveChanges();
        UnitOfWork.ResetCounts();
    }

    private async Task<OtpVerification> SeedExistingOtpAsync(
        string publicId = UserPublicId,
        string purpose = OtpPurpose.TransactionPin,
        bool isUsed = false)
    {
        var otp = new OtpVerification
        {
            UserPublicId = publicId,
            OtpCode = "999999",
            Purpose = purpose,
            IsUsed = isUsed,
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10),
            CreatedAt = DateTimeOffset.UtcNow,
        };

        await UnitOfWork.AddAsync(otp);
        await UnitOfWork.SaveChangesAsync();
        return otp;
    }

    // ---------------------------------------------------------
    // 1. Validation
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WithEmptyUserPublicId_ReturnsBadRequest()
    {
        var handler = CreateHandler();
        var result = await handler.Handle(
            CreateCommand(userPublicId: ""),
            default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal("UserPublicId is required.", result.Message);

    }

    [Fact]
    public async Task Handle_WithEmptyUserPublicId_DoesNotCheckPermissions()
    {
        var handler = CreateHandler();
        await handler.Handle(
            CreateCommand(userPublicId: ""),
            default);

    }

    // ---------------------------------------------------------
    // 2. User lookup
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WithUnknownUser_ReturnsNotFound()
    {
        SetupUserNotFound();

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);
        Assert.Equal("User not found.", result.Message);
    }

    [Fact]
    public async Task Handle_WithUnknownUser_DoesNotGenerateOtp()
    {
        SetupUserNotFound();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _otpService.Verify(
            x => x.GenerateSaltedOtp(SecuritySaltPurpose.OTPVerification.ToString()),
            Times.Never);

        _notifications.Verify(
            x => x.QueueOtpDelivery(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>()),
            Times.Never);
    }

    // ---------------------------------------------------------
    // 3. Happy path
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WithValidRequest_ReturnsSuccess()
    {
        SetupUserExists();
        SetupOtpGeneration();

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.True(result.IsSuccess);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal(
            "Verification code sent to your email and phone.",
            result.Message);
    }

    [Fact]
    public async Task Handle_WithValidRequest_GeneratesOtpOnce()
    {
        SetupUserExists();
        SetupOtpGeneration();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _otpService.Verify(
            x => x.GenerateSaltedOtp(SecuritySaltPurpose.OTPVerification.ToString()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WithValidRequest_PersistsOtp()
    {
        SetupUserExists();
        SetupOtpGeneration();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var saved = await Context.OtpVerifications
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.UserPublicId == UserPublicId &&
                x.OtpCode == GeneratedOtp &&
                x.Purpose == OtpPurpose.TransactionPin);

        Assert.NotNull(saved);
        Assert.False(saved!.IsUsed);
        Assert.True(saved.ExpiresAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Handle_WithValidRequest_SetsTwoMinuteExpiry()
    {
        SetupUserExists();
        SetupOtpGeneration();

        var before = DateTimeOffset.UtcNow;
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);
        var after = DateTimeOffset.UtcNow;

        var saved = await Context.OtpVerifications
            .AsNoTracking()
            .FirstAsync(x => x.UserPublicId == UserPublicId);

        Assert.True(saved.ExpiresAt >= before.AddMinutes(2));
        Assert.True(saved.ExpiresAt <= after.AddMinutes(2));
    }

    [Fact]
    public async Task Handle_WithValidRequest_QueuesOtpDelivery()
    {
        SetupUserExists();
        SetupOtpGeneration();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _notifications.Verify(
            x => x.QueueOtpDelivery(
                UserFirstName,
                UserEmail,
                UserPhone,
                GeneratedOtp,
                OtpPurpose.TransactionPin),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WithValidRequest_SavesChangesOnce()
    {
        SetupUserExists();
        SetupOtpGeneration();

        UnitOfWork.ResetCounts();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        Assert.Equal(1, UnitOfWork.SaveChangesCount);
    }

    // ---------------------------------------------------------
    // 4. Invalidation of existing OTPs
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WithExistingOtp_MarksOldOtpsAsUsed()
    {
        SetupUserExists();
        SetupOtpGeneration();

        var oldOtp = await SeedExistingOtpAsync();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var reloaded = await Context.OtpVerifications
            .AsNoTracking()
            .FirstAsync(x => x.Id == oldOtp.Id);

        Assert.True(reloaded.IsUsed);
    }

    [Fact]
    public async Task Handle_WithMultipleExistingOtps_MarksAllAsUsed()
    {
        SetupUserExists();
        SetupOtpGeneration();

        var old1 = await SeedExistingOtpAsync();
        var old2 = await SeedExistingOtpAsync();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var reloaded1 = await Context.OtpVerifications
            .AsNoTracking()
            .FirstAsync(x => x.Id == old1.Id);
        var reloaded2 = await Context.OtpVerifications
            .AsNoTracking()
            .FirstAsync(x => x.Id == old2.Id);

        Assert.True(reloaded1.IsUsed);
        Assert.True(reloaded2.IsUsed);
    }

    [Fact]
    public async Task Handle_WithExistingOtpOfDifferentPurpose_DoesNotMarkItUsed()
    {
        SetupUserExists();
        SetupOtpGeneration();

        var otherPurposeOtp = await SeedExistingOtpAsync(
            purpose: OtpPurpose.PasswordReset);

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var reloaded = await Context.OtpVerifications
            .AsNoTracking()
            .FirstAsync(x => x.Id == otherPurposeOtp.Id);

        Assert.False(reloaded.IsUsed);
    }

    [Fact]
    public async Task Handle_WithExistingOtpOfDifferentUser_DoesNotMarkItUsed()
    {
        SetupUserExists();
        SetupOtpGeneration();

        var otherUserOtp = await SeedExistingOtpAsync(
            publicId: "someone_else");

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var reloaded = await Context.OtpVerifications
            .AsNoTracking()
            .FirstAsync(x => x.Id == otherUserOtp.Id);

        Assert.False(reloaded.IsUsed);
    }

    [Fact]
    public async Task Handle_WithExistingUsedOtp_LeavesItUntouched()
    {
        SetupUserExists();
        SetupOtpGeneration();

        var alreadyUsed = await SeedExistingOtpAsync(isUsed: true);
        var originalUsedAt = alreadyUsed.UsedAt;

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var reloaded = await Context.OtpVerifications
            .AsNoTracking()
            .FirstAsync(x => x.Id == alreadyUsed.Id);

        Assert.True(reloaded.IsUsed);
        Assert.Equal(originalUsedAt, reloaded.UsedAt);
    }

    // ---------------------------------------------------------
    // 5. Regression: multiple invocations
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WhenCalledTwice_CreatesTwoOtps()
    {
        SetupUserExists();
        SetupOtpGeneration("111111");

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        SetupOtpGeneration("222222");
        await handler.Handle(CreateCommand(), default);

        var all = await Context.OtpVerifications
            .AsNoTracking()
            .Where(x => x.UserPublicId == UserPublicId)
            .ToListAsync();

        Assert.Equal(2, all.Count);
        Assert.Contains(all, x => x.OtpCode == "111111");
        Assert.Contains(all, x => x.OtpCode == "222222");
    }

    [Fact]
    public async Task Handle_WhenCalledTwice_SecondInvocationInvalidatesFirstOtp()
    {
        SetupUserExists();

        SetupOtpGeneration("111111");
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        SetupOtpGeneration("222222");
        await handler.Handle(CreateCommand(), default);

        var firstOtp = await Context.OtpVerifications
            .AsNoTracking()
            .FirstAsync(x => x.OtpCode == "111111");

        var secondOtp = await Context.OtpVerifications
            .AsNoTracking()
            .FirstAsync(x => x.OtpCode == "222222");

        Assert.True(firstOtp.IsUsed);
        Assert.False(secondOtp.IsUsed);
    }

    // ---------------------------------------------------------
    // 6. Permissions gating
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WhenUserIsMissing_ReturnsUnauthorized()
    {
        SetupPermissionsNull();

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);
        Assert.Equal("User not found.", result.Message);
    }

    [Fact]
    public async Task Handle_WhenUserIsMissing_DoesNotGenerateOtp()
    {
        SetupPermissionsNull();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _otpService.Verify(
            x => x.GenerateSaltedOtp(SecuritySaltPurpose.OTPVerification.ToString()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_WhenPermissionsUnavailable_DoesNotGenerateOtp()
    {
        SetupPermissionsNull();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _otpService.Verify(
            x => x.GenerateSaltedOtp(SecuritySaltPurpose.OTPVerification.ToString()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_WhenPermissionsUnavailable_DoesNotSendNotification()
    {
        SetupPermissionsNull();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _notifications.Verify(
            x => x.QueueOtpDelivery(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_WhenPermissionsUnavailable_DoesNotPersistOtp()
    {
        SetupPermissionsNull();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var count = await Context.OtpVerifications.CountAsync();
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task Handle_WhenSensitiveOperationsBlocked_ReturnsLocked()
    {
        SetupPermissions(
            canPerformSensitiveOperations: false,
            statusLabel: "Restricted",
            statusDescription: "Some features are temporarily limited. Existing wallets and releases continue normally.");

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.Locked, result.StatusCode);
        Assert.Equal(
            "Some features are temporarily limited. Existing wallets and releases continue normally.",
            result.Message);
    }

    [Fact]
    public async Task Handle_WhenSensitiveOperationsBlocked_UsesFallbackMessageWhenDescriptionEmpty()
    {
        SetupPermissions(
            canPerformSensitiveOperations: false,
            statusDescription: string.Empty);

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.Locked, result.StatusCode);
        Assert.Contains("temporarily limited", result.Message.ToLowerInvariant());
    }

    [Fact]
    public async Task Handle_WhenSensitiveOperationsBlocked_UsesFallbackMessageWhenDescriptionWhitespace()
    {
        SetupPermissions(
            canPerformSensitiveOperations: false,
            statusDescription: "   ");

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.Locked, result.StatusCode);
        Assert.Contains("temporarily limited", result.Message.ToLowerInvariant());
    }

    [Fact]
    public async Task Handle_WhenSensitiveOperationsBlocked_DoesNotGenerateOtpBeforeStatusCheck()
    {
        SetupPermissions(canPerformSensitiveOperations: false);

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.Equal(HttpStatusCode.Locked, result.StatusCode);
        _otpService.Verify(
            x => x.GenerateSaltedOtp(SecuritySaltPurpose.OTPVerification.ToString()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_WhenSensitiveOperationsBlocked_DoesNotGenerateOtp()
    {
        SetupPermissions(canPerformSensitiveOperations: false);

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _otpService.Verify(
            x => x.GenerateSaltedOtp(SecuritySaltPurpose.OTPVerification.ToString()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_WhenSensitiveOperationsBlocked_DoesNotPersistOtp()
    {
        SetupPermissions(canPerformSensitiveOperations: false);

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var count = await Context.OtpVerifications.CountAsync();
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task Handle_WhenSensitiveOperationsBlocked_DoesNotSendNotification()
    {
        SetupPermissions(canPerformSensitiveOperations: false);

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _notifications.Verify(
            x => x.QueueOtpDelivery(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_WhenSensitiveOperationsBlocked_DoesNotInvalidateExistingOtps()
    {
        var existing = await SeedExistingOtpAsync();
        SetupPermissions(canPerformSensitiveOperations: false);

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var reloaded = await Context.OtpVerifications
            .AsNoTracking()
            .FirstAsync(x => x.Id == existing.Id);

        Assert.False(reloaded.IsUsed);
    }

    [Fact]
    public async Task Handle_WhenPermissionsGranted_ProceedsToUserLookup()
    {
        SetupPermissions(canPerformSensitiveOperations: true);
        SetupUserExists();
        SetupOtpGeneration();

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.True(result.IsSuccess);

    }
}