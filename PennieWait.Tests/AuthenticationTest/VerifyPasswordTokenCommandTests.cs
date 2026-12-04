using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using PennieWait.Application.BBL.Commands.Authentication;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Constants;
using Xunit;

namespace PennieWait.Tests.AuthenticationTest;

public sealed class VerifyPasswordTokenCommandTests : BaseTest
{
    private const string UserPublicId = "user_verify_token_test";
    private const long UserId = 42;

    private readonly Mock<IOtpService> _otpService = new();

    public VerifyPasswordTokenCommandTests()
    {
        _otpService
            .Setup(x => x.Hash(It.IsAny<string>(), It.IsAny<string>()))
            .Returns<string, string>((code, _) => code);
    }

    private VerifyPasswordTokenCommand.Handler CreateHandler()
    {
        return new VerifyPasswordTokenCommand.Handler(
            UnitOfWork,
            _otpService.Object,
            Mock.Of<ILogger<VerifyPasswordTokenCommand.Handler>>());
    }

    private VerifyPasswordTokenCommand.Command CreateCommand(
        string? userPublicId = null,
        string token = "123456")
    {
        return new VerifyPasswordTokenCommand.Command
        {
            UserPublicId = userPublicId ?? UserPublicId,
            Token = token
        };
    }

    private void SetupUserExists(
        long userId = UserId,
        string publicId = UserPublicId)
    {
        Context.UserDetails.Add(new User
        {
            UserId = userId,
            PublicId = publicId,
            Email = "user@penniewait.app",
            PhoneNumber = "08050000000",
            FirstName = "Lucky",
            LastName = "Starboy",
            OnboardingStage = OnboardingStage.Completed,
        });
        Context.SaveChanges();
    }

    private async Task<OtpVerification> SeedOtpAsync(
        string publicId,
        string code,
        string purpose,
        bool isUsed = false,
        DateTimeOffset? expiresAt = null,
        DateTimeOffset? usedAt = null,
        DateTimeOffset? createdAt = null)
    {
        var otp = new OtpVerification
        {
            UserPublicId = publicId,
            OtpCode = code,
            Purpose = purpose,
            IsUsed = isUsed,
            ExpiresAt = expiresAt ?? DateTimeOffset.UtcNow.AddMinutes(10),
            UsedAt = usedAt,
            CreatedAt = createdAt ?? DateTimeOffset.UtcNow,
        };

        await UnitOfWork.AddAsync(otp);
        await UnitOfWork.SaveChangesAsync();
        return otp;
    }

    // ---------------------------------------------------------
    // 1. Validation failures
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WithEmptyUserPublicId_ReturnsBadRequest()
    {
        var handler = CreateHandler();
        var command = CreateCommand(userPublicId: "");

        var result = await handler.Handle(command, default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0, UnitOfWork.BeginCount);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WithEmptyToken_ReturnsBadRequest()
    {
        var handler = CreateHandler();
        var command = CreateCommand(token: "");

        var result = await handler.Handle(command, default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WithTokenTooShort_ReturnsBadRequest()
    {
        var handler = CreateHandler();
        var command = CreateCommand(token: "12345");

        var result = await handler.Handle(command, default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WithTokenTooLong_ReturnsBadRequest()
    {
        var handler = CreateHandler();
        var command = CreateCommand(token: "1234567");

        var result = await handler.Handle(command, default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    // ---------------------------------------------------------
    // 2. User lookup
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WithUnknownUser_ReturnsBadRequest()
    {
        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal("User not found.", result.Message);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    // ---------------------------------------------------------
    // 3. OTP lookup — invalid / missing
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WithNoOtp_ReturnsBadRequest()
    {
        SetupUserExists();

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WithWrongOtp_ReturnsBadRequest()
    {
        SetupUserExists();
        await SeedOtpAsync(UserPublicId, "654321", OtpPurpose.PasswordReset);

        var handler = CreateHandler();
        var result = await handler.Handle(
            CreateCommand(token: "123456"),
            default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WithExpiredOtp_ReturnsBadRequest()
    {
        SetupUserExists();
        await SeedOtpAsync(
            UserPublicId,
            "123456",
            OtpPurpose.PasswordReset,
            expiresAt: DateTimeOffset.UtcNow.AddMinutes(-5));

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WithAlreadyUsedOtp_ReturnsBadRequest()
    {
        SetupUserExists();
        await SeedOtpAsync(
            UserPublicId,
            "123456",
            OtpPurpose.PasswordReset,
            isUsed: true,
            usedAt: DateTimeOffset.UtcNow.AddMinutes(-1));

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_DoesNotAcceptOtpFromDifferentPurpose()
    {
        SetupUserExists();
        await SeedOtpAsync(
            UserPublicId,
            "123456",
            OtpPurpose.AccountVerification);

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_DoesNotAcceptOtpFromDifferentUser()
    {
        SetupUserExists(publicId: UserPublicId);
        await SeedOtpAsync(
            "someone_else",
            "123456",
            OtpPurpose.PasswordReset);

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_UsesMostRecentOtp_WhenMultipleExist()
    {
        SetupUserExists();
        await SeedOtpAsync(UserPublicId, "111111", OtpPurpose.PasswordReset, createdAt: DateTimeOffset.UtcNow.AddMinutes(-5));
        await SeedOtpAsync(UserPublicId, "222222", OtpPurpose.PasswordReset, createdAt: DateTimeOffset.UtcNow);

        var handler = CreateHandler();
        var result = await handler.Handle(
            CreateCommand(token: "222222"),
            default);

        Assert.True(result.IsSuccess);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
    }

    // ---------------------------------------------------------
    // 4. Happy path
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WithValidOtp_ReturnsSuccess()
    {
        SetupUserExists();
        await SeedOtpAsync(UserPublicId, "123456", OtpPurpose.PasswordReset);

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.True(result.IsSuccess);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.NotNull(result.Data);
        Assert.True(result.Data!.IsVerified);
        Assert.Equal(UserPublicId, result.Data.UserPublicId);
        Assert.Equal(43, result.Data.ResetToken.Length);
        Assert.True(result.Data.ResetTokenExpiresAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Handle_WithValidOtp_MarksOtpAsUsed()
    {
        SetupUserExists();
        var otp = await SeedOtpAsync(
            UserPublicId,
            "123456",
            OtpPurpose.PasswordReset);

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var after = await Context.OtpVerifications
            .AsNoTracking()
            .FirstAsync(x => x.Id == otp.Id);

        Assert.True(after.IsUsed);
        Assert.NotNull(after.UsedAt);

        var resetAuthorization = await Context.OtpVerifications
            .AsNoTracking()
            .SingleAsync(x => x.UserPublicId == UserPublicId
                              && x.Purpose == OtpPurpose.PasswordResetAuthorization);
        Assert.False(resetAuthorization.IsUsed);
        Assert.True(resetAuthorization.ExpiresAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Handle_WithValidOtp_CommitsTransactionExactlyOnce()
    {
        SetupUserExists();
        await SeedOtpAsync(UserPublicId, "123456", OtpPurpose.PasswordReset);

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        Assert.Equal(1, UnitOfWork.BeginCount);
        Assert.Equal(1, UnitOfWork.CommitCount);
        Assert.Equal(0, UnitOfWork.RollbackCount);
    }
}