using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PennieWait.Api.Configurations;
using PennieWait.Api.RateLimiting;
using PennieWait.Application.BBL.Commands.Admin;
using PennieWait.Application.BBL.Queries.Admin;
using static PennieWait.Application.BBL.Commands.Admin.CreateVirtualAccountForUserCommand;
using static PennieWait.Application.BBL.Commands.Admin.ToggleFeatureFlag;
using static PennieWait.Application.BBL.Queries.Admin.GetFeatureFlags;
using PennieWait.Shared.Common.Results;
using Asp.Versioning;
using PennieWait.Application.BBL.Queries.Admin.UserQuery;
using static PennieWait.Application.BBL.Queries.Admin.UserQuery.GetUsers;
using Microsoft.AspNetCore.Authorization;
using PennieWait.Shared.Constants;
using PennieWait.Api.Filters;
using PennieWait.Application.BBL.Queries.Admin.WalletQuery;
using static PennieWait.Application.BBL.Queries.Admin.WalletQuery.GetWallets;
using PennieWait.Domain.Enums;
using static PennieWait.Application.BBL.Queries.Admin.WalletQuery.GetWalletDetail;
using static PennieWait.Application.BBL.Queries.Admin.UserQuery.GetUserPayout;
using static PennieWait.Application.BBL.Queries.Admin.WalletQuery.GetWalletTransaction;
using static PennieWait.Application.BBL.Queries.AccountWallet.GetWalletPayouts;
using static PennieWait.Application.BBL.Queries.Admin.WalletQuery.GetWalletRule;
using static PennieWait.Application.BBL.Queries.Admin.WalletQuery.GetWalletRelease;
using static PennieWait.Application.BBL.Queries.Admin.WalletQuery.GetWalletRenewal;
using static PennieWait.Application.BBL.Queries.Admin.WalletQuery.GetWalletCircleDetail;
using PennieWait.Application.BBL.Queries.Admin.TransactionQuery;
using static PennieWait.Application.BBL.Queries.Admin.TransactionQuery.GetTransactionDetail;
using PennieWait.Application.BBL.Queries.Admin.BankQuery;
using static PennieWait.Application.BBL.Queries.Admin.BankQuery.GetBankDetails;
using PennieWait.Application.BBL.Queries.Admin.FeedbackQuery;
using PennieWait.Application.BBL.Queries.Admin.WalletCategoryQuery;
using static PennieWait.Application.BBL.Queries.Admin.WalletCategoryQuery.GetCategoryDetail;
using PennieWait.Application.BBL.Queries.Admin.WalletTemplateQuery;
using static PennieWait.Application.BBL.Queries.Admin.WalletTemplateQuery.GetWalletTemplateDetail;
using static PennieWait.Application.BBL.Queries.AccountWallet.ListWalletTemplatesQuery;
using static PennieWait.Application.BBL.Queries.Admin.DashboardQuery.GetDashboardOverview;
using PennieWait.Application.BBL.Queries.Admin.DashboardQuery;
using PennieWait.Application.BBL.Commands.Admin.UserCommand;
namespace PennieWait.Api.Controllers.V1.AdminController;

[ApiController]
[Authorize(Roles = Roles.AllAdmins)]
[Route("api/v{version:apiVersion}/admin")]
[ApiVersion("1.0")]
[ApiExplorerSettings(GroupName = "admin")] 
[RestrictPlatform(Platforms.Web, Platforms.Swagger)]

public class AdminController(
    IMediator mediator) : BaseController
{
    private readonly IMediator _mediator = mediator;

    [HttpGet("dashboard-overview")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<DashboardOverviewDto>), (int)HttpStatusCode.OK)]
    public async Task<IActionResult> GetDashboard(
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(
            new GetDashboardOverview.Query(), cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("users")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BasePaginationResponse<UserListItemDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetUsers(
        [FromQuery] GetUsers.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("users-details")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<UserDetailsDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetUserDetails(
        [FromQuery] GetUserDetails.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("users-wallets")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BasePaginationResponse<UserDetailsDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetUserWallets(
        [FromQuery] GetUserWallets.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("users-bankaccounts")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BasePaginationResponse<UserDetailsDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetUserBankAccount(
        [FromQuery] GetUserBankAccount.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("users-transactions")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BasePaginationResponse<UserDetailsDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetUserTransactions(
        [FromQuery] GetUserTransactions.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("users-payouts")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BasePaginationResponse<UserPayoutDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetUserPayouts(
        [FromQuery] GetUserPayout.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("wallets")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BasePaginationResponse<GetWalletsDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWallets(
        [FromQuery] GetWallets.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("wallet-details")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<WalletDetailDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWallet(
        [FromQuery] GetWalletDetail.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("wallet-transactions")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BasePaginationResponse<WalletTransactionDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletTransactions(
        [FromQuery] GetWalletTransaction.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("wallet-payouts")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BasePaginationResponse<WalletPayoutDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletPayouts(
        [FromQuery] GetWalletPayout.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("wallet-rules")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<WalletRuleDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletRules(
        [FromQuery] GetWalletRule.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("wallet-releases")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<WalletReleasesDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletReleases(
        [FromQuery] GetWalletRelease.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("wallet-renewals")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<WalletRenewalDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletRenewals(
        [FromQuery] GetWalletRenewal.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("wallet-circle-details")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<WalletCircleDetailDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletCircleDetails(
        [FromQuery] GetWalletCircleDetail.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("wallet-circle-rounds")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<WalletCircleRoundsResponseDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletCircleRounds(
        [FromQuery] GetWalletCircleRound.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("wallet-circle-contributions")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<WalletCircleContributionsResponseDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletCircleContributions(
        [FromQuery] GetWalletCircleContributions.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("wallet-circle-members")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<WalletCircleMembersResponseDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletCircleMembers(
        [FromQuery] GetWalletCircleMember.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("wallet-trustees")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<WalletTrusteeListDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletTrustees(
        [FromQuery] GetWalletTrustee.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("wallet-trustee-requests")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<WalletReleaseRequestListDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletReleaseRequests(
        [FromQuery] GetWalletReleaseRequests.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("transactions")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BasePaginationResponse<GetTransactionsDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetTransactions(
        [FromQuery] GetTransactions.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("transaction-details")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<GetTransactionDetailDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetTransactionDetails(
        [FromQuery] GetTransactionDetail.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("banks")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BasePaginationResponse<GetBanksDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetBanks(
        [FromQuery] GetBanks.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("bank-details")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BankDetailsResponseDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetBankDetails(
        [FromQuery] GetBankDetails.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("feature-flags")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<List<FeatureFlagDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetAll(
        [FromQuery] GetFeatureFlags.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("feedbacks")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BasePaginationResponse<GetFeedbackDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetAllFeedbacks(
        [FromQuery] GetFeedback.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("categories")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<BasePaginationResponse<WalletCategoryDto>>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetAllWalletCategories(
        [FromQuery] GetCategory.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("category-details")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<GetCategoryDetailDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetCategoryDetail(
        [FromQuery] GetCategoryDetail.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }


    [HttpGet("templates")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<WalletTemplateDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletTemplates(
        [FromQuery] GetWalletTemplates.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("template-details")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<GetWalletTemplateDetailDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> GetWalletTemplateDetail(
        [FromQuery] GetWalletTemplateDetail.Query query,
        CancellationToken cancellationToken = default)
    {
        var result = await _mediator.Send(query, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpPost("create-user")]
    //[EnableRateLimiting(RateLimitPolicies.Write)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> CreateAdminUser(
        [FromBody] AddUserCommand.Command command,
        CancellationToken cancellationToken)
    {
        command.UserPublicId = UserPublicId ?? string.Empty;
        var result = await _mediator.Send(command, cancellationToken);
        return StatusCode((int)result.StatusCode, result);
    }

    

    [HttpPost("feature-flags/toggle")]
    //[EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [ProducesResponseType(typeof(BaseResult<ToggleFeatureFlagDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> Toggle(
        [FromQuery] long id,
        [FromQuery, Required] bool? isEnabled,
        CancellationToken cancellationToken = default)
    {
        var command = new ToggleFeatureFlag.Command
        {
            Id = id,
            IsEnabled = isEnabled!.Value,
        };

        var result = await _mediator.Send(command, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpPost("admin/virtual-accounts")]
    //[EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [ProducesResponseType(
        typeof(BaseResult<CreateVirtualAccountForUserResponseDto>),
        (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> CreateVirtualAccountForUser(
        [FromBody] CreateVirtualAccountForUserCommand.Command command,
        CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(command, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpPost("banks/refresh")]
    //[EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> RefreshBanks(
        CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new RefreshBanks.Command(),
            cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("get/users/{userPublicId}/roles")]
    //[EnableRateLimiting(RateLimitPolicies.Read)]
    [ProducesResponseType(typeof(BaseResult<GetUserRolesQuery.GetUserRolesResponseDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.NotFound)]
    public async Task<IActionResult> GetUserRoles(
        [FromRoute] string userPublicId,
        CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new GetUserRolesQuery.Query { UserPublicId = userPublicId },
            cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpPost("add/users/{userPublicId}/roles")]
    //[EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [ProducesResponseType(typeof(BaseResult<AddUserToRoleCommand.AssignRoleResponseDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> AddUserToRole(
        [FromRoute] string userPublicId,
        [FromBody] AddUserToRoleCommand.Command command,
        CancellationToken cancellationToken)
    {
        command.UserPublicId = userPublicId ?? string.Empty;
        var result = await _mediator.Send(command, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpDelete("remove/users/{userPublicId}/roles/{role}")]
    //[EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [ProducesResponseType(typeof(BaseResult<RemoveUserFromRoleCommand.AssignRoleResponseDto>), (int)HttpStatusCode.OK)]
    [ProducesResponseType(typeof(BaseResult), (int)HttpStatusCode.BadRequest)]
    public async Task<IActionResult> RemoveUserFromRole(
        [FromRoute] string userPublicId,
        [FromRoute] string role,
        CancellationToken cancellationToken)
    {
        var command = new RemoveUserFromRoleCommand.Command
        {
            UserPublicId = userPublicId,
            Role = role,
        };

        var result = await _mediator.Send(command, cancellationToken);

        return StatusCode((int)result.StatusCode, result);
    }

    [HttpGet("whoami")]
    public IActionResult WhoAmI()
    {
        return Ok(new
        {
            authenticated = User.Identity?.IsAuthenticated,
            roles = User.Claims
                .Where(c => c.Type == ClaimTypes.Role)
                .Select(c => c.Value)
                .ToArray(),
        });

    }
}