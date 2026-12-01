using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using PennieWait.Application.BBL.Commands.Authentication;
using PennieWait.Application.Interfaces.Notification;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common;
using PennieWait.Shared.Constants;
using Xunit;
namespace PennieWait.Tests.AuthenticationTest;

public sealed class ForgotPasswordCommandTests : BaseTest
{
    private const string UserPublicId = "user_forgotpass_test";
    private const string UserEmail = "user@penniewait.app";
    private const string UserPhone = "08050000000";
    private const string GeneratedOtp = "123456";

    private readonly Mock<IOtpService> _otpService = new();
    private readonly Mock<INotificationQueue> _notifications = new();

    private ForgotPasswordCommand.Handler CreateHandler()
    {
        return new ForgotPasswordCommand.Handler(
            UnitOfWork,
            _otpService.Object,
            _notifications.Object,
            Mock.Of<ILogger<ForgotPasswordCommand.Handler>>());
    }

    private ForgotPasswordCommand.Command CreateCommand(string? email = UserEmail)
    {
        return new ForgotPasswordCommand.Command
        {
            Email = email,
        };
    }

    private void SetupUserExists(
        string publicId = UserPublicId,
        string? email = UserEmail,
        string? phone = UserPhone)
    {
        Context.UserDetails.Add(new User
        {
            UserId = 42,
            PublicId = publicId,
            Email = email ?? string.Empty,
            PhoneNumber = phone ?? string.Empty,
            FirstName = "Lucky",
            LastName = "Starboy",
            OnboardingStage = OnboardingStage.Completed,
        });
        Context.SaveChanges();
    }

    private void SetupAccountVerified(bool verified = true)
    {
        var user = Context.UserDetails.Single(x => x.PublicId == UserPublicId);
        user.EmailConfirmed = verified;
        user.PhoneNumberConfirmed = verified;
        Context.SaveChanges();
    }

    private void SetupOtpGeneration(string otp = GeneratedOtp)
    {
        _otpService
            .Setup(x => x.GenerateSaltedOtp(SecuritySaltPurpose.OTPVerification.ToString()))
            .Returns(new OtpResult(otp, otp));
    }

    // ---------------------------------------------------------
    // 1. Happy path
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WithVerifiedUser_SavesOtpRecord()
    {
        SetupUserExists();
        SetupAccountVerified();
        SetupOtpGeneration();

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.True(result.IsSuccess);

        var otp = await Context.OtpVerifications
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserPublicId == UserPublicId);

        Assert.NotNull(otp);
        Assert.Equal(GeneratedOtp, otp!.OtpCode);
        Assert.Equal(OtpPurpose.PasswordReset, otp.Purpose);
        Assert.False(otp.IsUsed);
        Assert.True(otp.ExpiresAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Handle_WithVerifiedUser_QueuesOtpDelivery()
    {
        SetupUserExists();
        SetupAccountVerified();
        SetupOtpGeneration();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _notifications.Verify(
            x => x.QueueForgotPasswordOtp(
                UserEmail,
                UserPhone,
                GeneratedOtp),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WithVerifiedUser_ReturnsSuccessWithUserPublicId()
    {
        SetupUserExists();
        SetupAccountVerified();
        SetupOtpGeneration();

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.Equal(UserPublicId, result.Data!.UserPublicId);
    }

    [Fact]
    public async Task Handle_WithVerifiedUser_CommitsTransactionExactlyOnce()
    {
        SetupUserExists();
        SetupAccountVerified();
        SetupOtpGeneration();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        Assert.Equal(1, UnitOfWork.BeginCount);
        Assert.Equal(1, UnitOfWork.CommitCount);
        Assert.Equal(0, UnitOfWork.RollbackCount);
    }

    // ---------------------------------------------------------
    // 2. Validation and security paths
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WithNoEmail_ReturnsBadRequest()
    {
        var handler = CreateHandler();

        var result = await handler.Handle(CreateCommand(email: null), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WithEmptyEmail_ReturnsBadRequest()
    {
        var handler = CreateHandler();

        var result = await handler.Handle(CreateCommand(email: "   "), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WithUnknownUser_ReturnsOkWithNeutralMessage()
    {
        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.True(result.IsSuccess);
        Assert.Equal(System.Net.HttpStatusCode.OK, result.StatusCode);
        Assert.Contains("If an account exists", result.Message);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WithUnknownUser_DoesNotQueueOtp()
    {
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _notifications.Verify(
            x => x.QueueForgotPasswordOtp(
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_WithUnknownUser_DoesNotCreateOtpRecord()
    {
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var anyOtp = await Context.OtpVerifications.AnyAsync();
        Assert.False(anyOtp);
    }

    [Fact]
    public async Task Handle_WithUnverifiedUser_ReturnsBadRequest()
    {
        SetupUserExists();
        SetupAccountVerified(verified: false);

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Contains("not verified", result.Message);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WithUnverifiedUser_DoesNotQueueOtp()
    {
        SetupUserExists();
        SetupAccountVerified(verified: false);

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _notifications.Verify(
            x => x.QueueForgotPasswordOtp(
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string>()),
            Times.Never);
    }
}