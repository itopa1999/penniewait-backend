using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using PennieWait.Application.BBL.Commands.Authentication;
using PennieWait.Application.Interfaces.Identity;
using PennieWait.Application.Interfaces.Notification;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Shared.Common;
using PennieWait.Shared.Constants;
using Xunit;
namespace PennieWait.Tests.AuthenticationTest;

public sealed class RegisterCommandTests : BaseTest
{
    private const string FirstName = "Lucky";
    private const string LastName = "Starboy";
    private const string Email = "lucky@penniewait.app";
    private const string Phone = "08050000000";
    private const string NormalizedPhone = "+2348050000000";
    private const string Bvn = "12345678901";
    private const string Password = "ValidPass123!";
    private const string GeneratedOtp = "123456";
    private const long NewUserId = 100;

    private readonly Mock<IIdentityService> _identityService = new();
    private readonly Mock<IOtpService> _otpService = new();
    private readonly Mock<INotificationQueue> _notifications = new();
    private readonly SensitiveIdentifierHasher _hasher =
        new(Convert.ToBase64String(new byte[32]));

    private RegisterCommand.Handler CreateHandler()
    {
        return new RegisterCommand.Handler(
            _identityService.Object,
            UnitOfWork,
            _otpService.Object,
            _notifications.Object,
            _hasher,
            Mock.Of<ILogger<RegisterCommand.Handler>>());
    }

    private RegisterCommand.Command CreateCommand(
        string firstName = FirstName,
        string lastName = LastName,
        string email = Email,
        string phone = Phone,
        string password = Password,
        string bvn = Bvn)
    {
        return new RegisterCommand.Command
        {
            FirstName = firstName,
            LastName = lastName,
            Email = email,
            PhoneNumber = phone,
            Password = password,
            Bvn = bvn,
        };
    }

    private async Task SeedExistingUserAsync(
        string email = "existing@penniewait.app",
        string phone = "+2348010000000",
        string bvn = "10987654321")
    {
        await UnitOfWork.AddAsync(new User
        {
            UserId = 500,
            PublicId = "existing_user",
            Email = email,
            PhoneNumber = phone,
            FirstName = "Existing",
            LastName = "User",
            BvnHash = _hasher.Hash(
                bvn,
                SecuritySaltPurpose.BvnVerification.ToString()),
        });
        await UnitOfWork.SaveChangesAsync();
        UnitOfWork.ResetCounts();
    }

    private void SetupUserCreationSucceeds(long userId = NewUserId)
    {
        _identityService
            .Setup(x => x.CreateUserAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, string.Empty, userId));
    }

    private void SetupUserCreationFails(string error = "Password too weak")
    {
        _identityService
            .Setup(x => x.CreateUserAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((false, error, 0L));
    }

    private void SetupRoleAssignmentSucceeds()
    {
        _identityService
            .Setup(x => x.AddToRoleAsync(
                It.IsAny<long>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, string.Empty));
    }

    private void SetupRoleAssignmentFails(string error = "Role not found")
    {
        _identityService
            .Setup(x => x.AddToRoleAsync(
                It.IsAny<long>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((false, error));
    }

    private void SetupOtpGeneration(string otp = GeneratedOtp)
    {
        _otpService
            .Setup(x => x.GenerateSaltedOtp(SecuritySaltPurpose.OTPVerification.ToString()))
            .Returns(new OtpResult(otp, otp));
    }

    private void SetupHappyPath()
    {
        SetupUserCreationSucceeds();
        SetupRoleAssignmentSucceeds();
        SetupOtpGeneration();
    }

    // ---------------------------------------------------------
    // 1. Happy path
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WithValidRequest_ReturnsCreated()
    {
        SetupHappyPath();

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.True(result.IsSuccess);
        Assert.Equal(System.Net.HttpStatusCode.Created, result.StatusCode);
        Assert.Equal("Account created successfully.", result.Message);
    }

    [Fact]
    public async Task Handle_WithValidRequest_ReturnsUserDetails()
    {
        SetupHappyPath();

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.NotNull(result.Data);
        Assert.Equal(NewUserId.ToString("D4"), result.Data!.UserPublicId);
        Assert.Equal(Email, result.Data.Email);
        Assert.Equal("Lucky Starboy", result.Data.FullName);
    }

    [Fact]
    public async Task Handle_WithValidRequest_NormalizesNamesToTitleCase()
    {
        SetupHappyPath();

        var handler = CreateHandler();
        var result = await handler.Handle(
            CreateCommand(firstName: "LUCKY", lastName: "starboy"), default);

        Assert.NotNull(result.Data);
        Assert.Equal("Lucky Starboy", result.Data!.FullName);

        _identityService.Verify(
            x => x.CreateUserAsync(
                Email,
                NormalizedPhone,
                Password,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WithValidRequest_SavesOtpRecord()
    {
        SetupHappyPath();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var otp = await Context.OtpVerifications
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserPublicId == NewUserId.ToString("D4"));

        Assert.NotNull(otp);
        Assert.Equal(GeneratedOtp, otp!.OtpCode);
        Assert.Equal(OtpPurpose.AccountVerification, otp.Purpose);
        Assert.False(otp.IsUsed);
        Assert.True(otp.ExpiresAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Handle_WithValidRequest_QueuesOtpDelivery()
    {
        SetupHappyPath();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _notifications.Verify(
            x => x.QueueOtpDelivery(
                "Lucky",
                Email,
                NormalizedPhone,
                GeneratedOtp,
                It.IsAny<string>()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WithValidRequest_AssignsCustomerRole()
    {
        SetupHappyPath();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _identityService.Verify(
            x => x.AddToRoleAsync(NewUserId, Roles.Customer, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WithValidRequest_CommitsTransactionOnce()
    {
        SetupHappyPath();

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        Assert.Equal(1, UnitOfWork.BeginCount);
        Assert.Equal(1, UnitOfWork.CommitCount);
        Assert.Equal(0, UnitOfWork.RollbackCount);
    }

    // ---------------------------------------------------------
    // 2. Validation failures
    // ---------------------------------------------------------

    [Fact]
    public async Task Handle_WithInvalidPhone_ReturnsBadRequest()
    {
        var handler = CreateHandler();

        var result = await handler.Handle(
            CreateCommand(phone: "not-a-phone"), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Contains("valid Nigerian phone", result.Message);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WithExistingEmail_ReturnsConflict()
    {
        await SeedExistingUserAsync(email: Email);

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, result.StatusCode);
        Assert.Equal("Email is already in use.", result.Message);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WithExistingPhone_ReturnsConflict()
    {
        await SeedExistingUserAsync(phone: NormalizedPhone);

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, result.StatusCode);
        Assert.Equal("Phone number is already in use.", result.Message);
        Assert.Equal(0, UnitOfWork.BeginCount);
    }

    [Fact]
    public async Task Handle_WhenUserCreationFails_ReturnsBadRequest()
    {
        SetupUserCreationFails("Password does not meet requirements");

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal("Password does not meet requirements", result.Message);
        Assert.Equal(1, UnitOfWork.BeginCount);
        Assert.Equal(1, UnitOfWork.RollbackCount);
        Assert.Equal(0, UnitOfWork.CommitCount);
    }

    [Fact]
    public async Task Handle_WhenRoleAssignmentFails_ReturnsBadRequest()
    {
        SetupUserCreationSucceeds();
        SetupRoleAssignmentFails("Role assignment failed");

        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(1, UnitOfWork.BeginCount);
        Assert.Equal(1, UnitOfWork.RollbackCount);
        Assert.Equal(0, UnitOfWork.CommitCount);
    }
}