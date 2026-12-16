using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Helpers;
using PennieWait.Application.Interfaces.Identity;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Domain.ValueObjects;
using PennieWait.Shared.Common;
using PennieWait.Shared.Common.Results;
using PennieWait.Shared.Constants;

namespace PennieWait.Application.BBL.Commands.Admin.UserCommand;

public sealed class AddUserCommand
{
    public sealed class Command : IRequest<BaseResult>
    {
        [JsonIgnore]
        public string UserPublicId { get; set; } = string.Empty;

        [Required, MinLength(3), MaxLength(100)]
        public string FirstName { get; init; } = string.Empty;

        [Required, MinLength(3), MaxLength(100)]
        [JsonPropertyName("lastname")]
        public string LastName { get; init; } = string.Empty;

        [Required, EmailAddress, MaxLength(100)]
        [JsonPropertyName("email")]
        public string Email { get; init; } = string.Empty;

        [Required, MaxLength(20)]
        [JsonPropertyName("phonenumber")]
        public string PhoneNumber { get; init; } = string.Empty;

        [Required, MinLength(8), MaxLength(256)]
        [JsonPropertyName("password")]
        public string Password { get; init; } = string.Empty;
    }

    public class Handler : IRequestHandler<Command, BaseResult>
    {
        private readonly IIdentityService _identityService;
        private readonly IUnitOfWork _unitOfWork;

        public Handler(
            IIdentityService identityService,
            IUnitOfWork unitOfWork)
            {
            _identityService = identityService;
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult> Handle(
            Command request,
            CancellationToken cancellationToken)
        {
            var firstName = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(
                request.FirstName.Trim().ToLower());

            var lastName = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(
                request.LastName.Trim().ToLower());

            var normalizedEmail = request.Email.Trim().ToLowerInvariant();
            var normalizedPhoneNumber = ExtensionHelpers.Normalize(request.PhoneNumber);

            if (normalizedPhoneNumber is null)
            {
                return new BaseResult(
                    HttpStatusCode.BadRequest,
                    "Please provide a valid Nigerian phone number.");
            }

            var existing = await _unitOfWork.Query<User>()
                .AsNoTracking()
                .Where(x => x.Email == normalizedEmail
                    || x.PhoneNumber == normalizedPhoneNumber)
                .Select(x => new { x.Email, x.PhoneNumber })
                .FirstOrDefaultAsync(cancellationToken);

            if (existing is not null)
            {
                if (existing.Email == normalizedEmail)
                {
                    return new BaseResult(
                        HttpStatusCode.Conflict, "Email is already in use.");
                }

                if (existing.PhoneNumber == normalizedPhoneNumber)
                {
                    return new BaseResult(
                        HttpStatusCode.Conflict, "Phone number is already in use.");
                }

                return new BaseResult(
                    HttpStatusCode.BadRequest,
                    "This BVN is already registered to another account.");
            }

            await using var tx = await _unitOfWork.BeginAtomicAsync(cancellationToken);

            var (success, errorMessage, userId) =
                await _identityService.AdminCreateUserAsync(
                    normalizedEmail,
                    normalizedPhoneNumber,
                    request.Password,
                    request.UserPublicId,
                    cancellationToken: cancellationToken
                    );

            if (!success)
            {
                return new BaseResult(
                    HttpStatusCode.BadRequest,
                    errorMessage);
            }

            var (roleSuccess, roleError) = await _identityService.AddToRoleAsync(
                userId,
                Roles.Admin,
                cancellationToken);

            if (!roleSuccess)
            {
                return new BaseResult(
                    HttpStatusCode.BadRequest,
                    roleError);
            }

            var publicId = userId.ToString("D4");

            var user = new User
            {
                UserId = userId,
                FirstName = firstName,
                LastName = lastName,
                Email = normalizedEmail,
                PhoneNumber = normalizedPhoneNumber,
                PublicId = publicId,
                ProfilePicture = DefaultProfilePictures.PickRandom(),
                Balance = Money.FromNaira(0),
                AccountStatus = UserAccountStatus.Active,
                OnboardingStage = OnboardingStage.Register,
            };

            await _unitOfWork.AddAsync(user, cancellationToken);

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return new BaseResult(
                HttpStatusCode.Created,
                "Account created successfully.");

        }
    }
}