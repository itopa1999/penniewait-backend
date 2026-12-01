using System.Net;
using MediatR;
using Microsoft.Extensions.Logging;
using Moq;
using PennieWait.Application.BBL.Commands.Authentication;
using PennieWait.Application.BBL.Queries.Profile;
using PennieWait.Application.Interfaces.Notification;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Domain.ValueObjects;
using PennieWait.Shared.Common;
using Xunit;
using PennieWait.Shared.Common.Results;
namespace PennieWait.Tests.AuthenticationTest;

public sealed class RequestAccountDeletionTests : BaseTestWithPinChallenge
{
    private const string UserPublicId = "user_delete_test";
    private const string UserEmail = "user@penniewait.app";
    private const string UserFirstName = "Lucky";

    private readonly Mock<INotificationQueue> _notifications = new();
    private readonly Mock<IRefreshTokenService> _refreshTokenService = new();
    private readonly Mock<IMediator> _mediator = new();
    private decimal _mainBalanceNaira;
    private bool _seedUser = true;
    private string _userFirstName = UserFirstName;
    private string _userEmail = UserEmail;

    public RequestAccountDeletionTests()
    {
        SetupPinChallengeValid();
        SetupEligible();
        SetupRevokeSuccess();
    }

    private RequestAccountDeletion.Handler CreateHandler()
    {
        if (_seedUser &&
            !Context.UserDetails.Any(x => x.PublicId == UserPublicId))
        {
            Context.UserDetails.Add(new User
            {
                PublicId = UserPublicId,
                Email = _userEmail,
                FirstName = _userFirstName,
                Balance = Money.FromNaira(_mainBalanceNaira),
            });
            Context.SaveChanges();
            UnitOfWork.ResetCounts();
        }

        return new RequestAccountDeletion.Handler(
            _mediator.Object,
            UnitOfWork,
            PinChallenge.Object,
            _refreshTokenService.Object,
            _notifications.Object,
            Mock.Of<ILogger<RequestAccountDeletion.Handler>>());
    }

    private static RequestAccountDeletion.Command CreateCommand(
        string? userPublicId = null,
        string? reason = null)
    {
        return new RequestAccountDeletion.Command
        {
            UserPublicId = userPublicId ?? UserPublicId,
            Reason = reason,
        };
    }

    // ─── Setup helpers ─────────────────────────────────────

    private void SetupPinChallengeValid()
    {
        PinChallenge
            .Setup(x => x.ValidateAsync(
                It.IsAny<string>(),
                It.IsAny<PinChallengeType>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, string.Empty));
    }

    private void SetupPinChallengeInvalid(string message = "PIN challenge expired.")
    {
        PinChallenge
            .Setup(x => x.ValidateAsync(
                It.IsAny<string>(),
                It.IsAny<PinChallengeType>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((false, message));
    }

    private void SetupUserFound(
        decimal mainBalanceNaira = 0m,
        string firstName = UserFirstName,
        string email = UserEmail)
    {
        _mainBalanceNaira = mainBalanceNaira;
        _userFirstName = firstName;
        _userEmail = email;
        _seedUser = true;
    }

    private void SetupUserNotFound()
    {
        _seedUser = false;
    }

    private void SetupEligible(bool canDelete = true)
    {
        var dto = new GetRequestForAccountDeletion.GetRequestForAccountDeletionDto
        {
            CanRequestAccountDeletion = canDelete,
        };

        _mediator
            .Setup(x => x.Send(
                It.IsAny<GetRequestForAccountDeletion.Query>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new BaseResult<GetRequestForAccountDeletion.GetRequestForAccountDeletionDto>(
                    HttpStatusCode.OK,
                    "Account deletion eligibility retrieved successfully.",
                    dto));
    }

    private void SetupEligibilityQueryFailed(
        HttpStatusCode status = HttpStatusCode.BadRequest,
        string message = "Eligibility failed.")
    {
        _mediator
            .Setup(x => x.Send(
                It.IsAny<GetRequestForAccountDeletion.Query>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new BaseResult<GetRequestForAccountDeletion.GetRequestForAccountDeletionDto>(
                    status,
                    message));
    }

    private void SetupRevokeSuccess(int revokedCount = 3)
    {
        _refreshTokenService
            .Setup(x => x.RevokeAllForUserAsync(
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(revokedCount);
    }

    private void SetupRevokeThrows(Exception exception)
    {
        _refreshTokenService
            .Setup(x => x.RevokeAllForUserAsync(
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(exception);
    }

    // ─────────────────────────────────────────────────────
    // 1. Happy path
    // ─────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_WithValidRequest_ReturnsSuccess()
    {
        var handler = CreateHandler();
        var result = await handler.Handle(CreateCommand(), default);

        Assert.True(result.IsSuccess);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal(
            "Your account deletion request has been submitted.",
            result.Message);
    }

    [Fact]
    public async Task Handle_WithValidRequest_ClosesTheAccount()
    {
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        var user = Context.UserDetails.Single(x => x.PublicId == UserPublicId);
        Assert.Equal(UserAccountStatus.Closed, user.AccountStatus);
        Assert.True(user.IsDeleted);
        Assert.Equal(AccountRestrictionReason.UserRequestedDeactivation, user.RestrictionReason);
    }

    [Fact]
    public async Task Handle_WithValidRequest_RevokesAllRefreshTokens()
    {
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _refreshTokenService.Verify(
            x => x.RevokeAllForUserAsync(
                UserPublicId,
                "Account closed",
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WithValidRequest_SendsInAppNotification()
    {
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _notifications.Verify(
            x => x.InAppNotificationAsync(
                UserPublicId,
                NotificationType.Account,
                "Account deletion confirmed",
                It.Is<string>(m => m.Contains("account has been closed")),
                "/",
                null,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WithValidRequest_QueuesEmailNotification()
    {
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _notifications.Verify(
            x => x.QueueNotificationEmail(
                UserFirstName,
                UserEmail,
                It.Is<string>(m =>
                    m.Contains("# Your PENNIEWAIT account has been closed") &&
                    m.Contains("**Thanks for trying PENNIEWAIT.**") &&
                    m.Contains("Your account is now closed successfully.")),
                "Your PENNIEWAIT account has been closed"),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WithCustomReason_IncludesReasonInDetails()
    {
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(reason: "privacy"), default);

        Assert.Contains(
            "privacy",
            Context.UserDetails.Single(x => x.PublicId == UserPublicId).RestrictionReasonDetails);
    }

    [Fact]
    public async Task Handle_WithNoReason_UsesDefaultDetails()
    {
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(reason: null), default);

        Assert.Equal(
            "User requested account deletion.",
            Context.UserDetails.Single(x => x.PublicId == UserPublicId).RestrictionReasonDetails);
    }

    // ─────────────────────────────────────────────────────
    // 2. User identity validation
    // ─────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_WithEmptyUserPublicId_ReturnsBadRequest()
    {
        var handler = CreateHandler();
        var result = await handler.Handle(
            CreateCommand(userPublicId: ""),
            default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal("User identity is required.", result.Message);
    }

    [Fact]
    public async Task Handle_WithEmptyUserPublicId_DoesNotValidatePin()
    {
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(userPublicId: ""), default);

        PinChallenge.Verify(
            x => x.ValidateAsync(
                It.IsAny<string>(),
                It.IsAny<PinChallengeType>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_WithEmptyUserPublicId_DoesNotCloseAccount()
    {
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(userPublicId: ""), default);

        Assert.Equal(
            UserAccountStatus.Active,
            Context.UserDetails.Single(x => x.PublicId == UserPublicId).AccountStatus);
    }

    // ─────────────────────────────────────────────────────
    // 3. PIN challenge
    // ─────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_WhenPinChallengeFails_ReturnsBadRequest()
    {
        SetupPinChallengeInvalid("PIN challenge expired.");
        var handler = CreateHandler();

        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal("PIN challenge expired.", result.Message);
    }

    [Fact]
    public async Task Handle_WhenPinChallengeFails_DoesNotLoadUser()
    {
        SetupPinChallengeInvalid();
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _mediator.Verify(
            x => x.Send(
                It.IsAny<GetRequestForAccountDeletion.Query>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_WhenPinChallengeFails_DoesNotCloseAccount()
    {
        SetupPinChallengeInvalid();
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        Assert.Equal(
            UserAccountStatus.Active,
            Context.UserDetails.Single(x => x.PublicId == UserPublicId).AccountStatus);
    }

    // ─────────────────────────────────────────────────────
    // 4. User lookup
    // ─────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_WhenUserNotFound_ReturnsNotFound()
    {
        SetupUserNotFound();
        var handler = CreateHandler();

        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);
        Assert.Equal("User not found.", result.Message);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_DoesNotQueryEligibility()
    {
        SetupUserNotFound();
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _mediator.Verify(
            x => x.Send(
                It.IsAny<GetRequestForAccountDeletion.Query>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    // ─────────────────────────────────────────────────────
    // 5. Main balance threshold
    // ─────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_WhenMainBalanceAboveThreshold_ReturnsBadRequest()
    {
        SetupUserFound(mainBalanceNaira: 101m);
        var handler = CreateHandler();

        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Contains("₦100", result.Message);
    }

    [Fact]
    public async Task Handle_WhenMainBalanceExactlyThreshold_Passes()
    {
        SetupUserFound(mainBalanceNaira: 100m);
        var handler = CreateHandler();

        var result = await handler.Handle(CreateCommand(), default);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Handle_WhenMainBalanceAboveThreshold_DoesNotQueryEligibility()
    {
        SetupUserFound(mainBalanceNaira: 500m);
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        _mediator.Verify(
            x => x.Send(
                It.IsAny<GetRequestForAccountDeletion.Query>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_WhenMainBalanceAboveThreshold_DoesNotCloseAccount()
    {
        SetupUserFound(mainBalanceNaira: 500m);
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        Assert.Equal(
            UserAccountStatus.Active,
            Context.UserDetails.Single(x => x.PublicId == UserPublicId).AccountStatus);
    }

    // ─────────────────────────────────────────────────────
    // 6. Eligibility
    // ─────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_WhenEligibilityQueryFails_ReturnsThatStatusCode()
    {
        SetupEligibilityQueryFailed(HttpStatusCode.NotFound, "Account not found.");
        var handler = CreateHandler();

        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
        Assert.Equal("Account not found.", result.Message);
    }

    [Fact]
    public async Task Handle_WhenNotEligible_ReturnsBadRequest()
    {
        SetupEligible(canDelete: false);
        var handler = CreateHandler();

        var result = await handler.Handle(CreateCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Contains("not eligible", result.Message);
    }

    [Fact]
    public async Task Handle_WhenNotEligible_DoesNotCloseAccount()
    {
        SetupEligible(canDelete: false);
        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        Assert.Equal(
            UserAccountStatus.Active,
            Context.UserDetails.Single(x => x.PublicId == UserPublicId).AccountStatus);
    }

    // ─────────────────────────────────────────────────────
    // 8. Refresh token revocation
    // ─────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_WhenRevokeThrows_PropagatesException()
    {
        SetupRevokeThrows(new InvalidOperationException("Cache down"));
        var handler = CreateHandler();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.Handle(CreateCommand(), default));
    }

    [Fact]
    public async Task Handle_WhenRevokeThrows_DoesNotSendNotification()
    {
        SetupRevokeThrows(new InvalidOperationException("Cache down"));
        var handler = CreateHandler();

        try { await handler.Handle(CreateCommand(), default); }
        catch (InvalidOperationException) { /* swallow */ }

        _notifications.Verify(
            x => x.InAppNotificationAsync(
                It.IsAny<string>(),
                It.IsAny<NotificationType>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    // ─────────────────────────────────────────────────────
    // 10. Ordering guarantees
    // ─────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_ClosesAccountBeforeRevokingTokensAndNotifying()
    {
        var calls = new List<string>();

        _refreshTokenService
            .Setup(x => x.RevokeAllForUserAsync(
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                Assert.Equal(
                    UserAccountStatus.Closed,
                    Context.UserDetails.Single(x => x.PublicId == UserPublicId).AccountStatus);
                calls.Add("revoke");
            })
            .ReturnsAsync(1);

        _notifications
            .Setup(x => x.InAppNotificationAsync(
                It.IsAny<string>(),
                It.IsAny<NotificationType>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("inapp"));

        _notifications
            .Setup(x => x.QueueNotificationEmail(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>()))
            .Callback(() => calls.Add("email"));

        var handler = CreateHandler();
        await handler.Handle(CreateCommand(), default);

        Assert.Equal(new[] { "revoke", "inapp", "email" }, calls);
    }
}