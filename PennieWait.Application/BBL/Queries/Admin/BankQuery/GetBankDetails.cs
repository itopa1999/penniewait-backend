using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.BankQuery;

public sealed class GetBankDetails
{
    public sealed class Query : IRequest<BaseResult<BankDetailsResponseDto>>
    {
        [Required]
        public long BankId { get; init; }
    }

    public sealed class BankDetailsResponseDto
    {
        public BankInfoDto Bank { get; init; } = new();
        public List<BankAccountUserDto> Users { get; init; } = new();
        public int TotalUsers { get; init; }
    }

    public sealed class BankInfoDto
    {
        public long Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string Slug { get; init; } = string.Empty;
        public string Code { get; init; } = string.Empty;
        public string? Ussd { get; init; }
        public string? Logo { get; init; }
        public bool IsActive { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset? ModifiedAt { get; init; }
        public bool IsDeleted { get; init; }
        public DateTimeOffset? DeletedAt { get; init; }
        public string? CreatedBy { get; init; }
        public string? ModifiedBy { get; init; }
        public string? DeletedBy { get; init; }
    }

    public sealed class BankAccountUserDto
    {
        public long BankAccountId { get; init; }
        public long UserId { get; init; }
        public string UserPublicId { get; init; } = string.Empty;
        public string FullName { get; init; } = string.Empty;
        public string Email { get; init; } = string.Empty;
        public string? PhoneNumber { get; init; }
        public string AccountNumber { get; init; } = string.Empty;
        public string AccountName { get; init; } = string.Empty;
        public bool IsDefault { get; init; }
        public bool ConsentGiven { get; init; }
        public string Status { get; init; } = string.Empty;
        public bool VerifiedAt { get; init; }
        public DateTimeOffset? VerifiedAtDate { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<BankDetailsResponseDto>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<BankDetailsResponseDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (request.BankId <= 0)
            {
                return new BaseResult<BankDetailsResponseDto>(
                    HttpStatusCode.BadRequest,
                    "Invalid bank ID.");
            }

            var bank = await _unitOfWork.Query<Bank>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(b => b.Id == request.BankId)
                .Select(b => new BankInfoDto
                {
                    Id = b.Id,
                    Name = b.Name,
                    Slug = b.Slug,
                    Code = b.Code,
                    Ussd = b.Ussd,
                    Logo = b.Logo,
                    IsActive = b.IsActive,
                    CreatedAt = b.CreatedAt,
                    ModifiedAt = b.ModifiedAt,
                    IsDeleted = b.IsDeleted,
                    DeletedAt = b.DeletedAt,
                    CreatedBy = b.CreatedBy,
                    ModifiedBy = b.ModifiedBy,
                    DeletedBy = b.DeletedBy
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (bank == null)
            {
                return new BaseResult<BankDetailsResponseDto>(
                    HttpStatusCode.NotFound,
                    "Bank not found.");
            }

            var users = await (
                from account in _unitOfWork.Query<BankAccount>()
                    .AsNoTracking()
                    .IgnoreQueryFilters()
                join user in _unitOfWork.Query<User>()
                    .AsNoTracking()
                    .IgnoreQueryFilters()
                    on account.UserPublicId equals user.PublicId into userGroup
                from user in userGroup.DefaultIfEmpty()
                where account.BankCode == bank.Code || account.BankName == bank.Name
                orderby account.CreatedAt descending
                select new
                {
                    account.Id,
                    account.UserPublicId,
                    account.AccountNumber,
                    account.AccountName,
                    account.IsDefault,
                    account.ConsentGiven,
                    account.Status,
                    account.VerifiedAt,
                    account.CreatedAt,
                    UserId = user != null ? user.Id : 0,
                    FirstName = user != null ? user.FirstName : null,
                    OtherNames = user != null ? user.OtherNames : null,
                    LastName = user != null ? user.LastName : null,
                    Email = user != null ? user.Email : null,
                    PhoneNumber = user != null ? user.PhoneNumber : null
                }
            ).ToListAsync(cancellationToken);

            var userDtos = users
                .Select(u => new BankAccountUserDto
                {
                    BankAccountId = u.Id,
                    UserId = u.UserId,
                    UserPublicId = u.UserPublicId,
                    FullName = string.Join(" ", new[]
                    {
                        u.FirstName,
                        u.OtherNames,
                        u.LastName
                    }.Where(s => !string.IsNullOrWhiteSpace(s))),
                    Email = u.Email ?? string.Empty,
                    PhoneNumber = u.PhoneNumber,
                    AccountNumber = u.AccountNumber,
                    AccountName = u.AccountName,
                    IsDefault = u.IsDefault,
                    ConsentGiven = u.ConsentGiven,
                    Status = u.Status.ToString(),
                    VerifiedAt = u.VerifiedAt.HasValue,
                    VerifiedAtDate = u.VerifiedAt,
                    CreatedAt = u.CreatedAt
                })
                .ToList();

            var response = new BankDetailsResponseDto
            {
                Bank = bank,
                Users = userDtos,
                TotalUsers = userDtos.Count
            };

            return new BaseResult<BankDetailsResponseDto>(
                HttpStatusCode.OK,
                "Bank details retrieved successfully.",
                response);
        }
    }
}