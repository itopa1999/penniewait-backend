using System.ComponentModel.DataAnnotations;
using System.Net;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries.Admin.FeedbackQuery;

public sealed class GetFeedback
{
    public sealed class Query : IRequest<BaseResult<BasePaginationResponse<GetFeedbackDto>>>
    {
        [Range(1, int.MaxValue)]
        public int Page { get; init; } = 1;

        [Range(1, 100)]
        public int PageSize { get; init; } = 20;

        [MaxLength(100)]
        public string? Search { get; init; }

        public bool? IsDone { get; init; }

        [Range(0, 5)]
        public int? Rating { get; init; }
    }

    public sealed class Handler : IRequestHandler<Query, BaseResult<BasePaginationResponse<GetFeedbackDto>>>
    {
        private readonly IUnitOfWork _unitOfWork;

        public Handler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResult<BasePaginationResponse<GetFeedbackDto>>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            var query = _unitOfWork.Query<Feedback>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .AsQueryable();

            if (request.IsDone.HasValue)
                query = query.Where(f => f.IsDone == request.IsDone.Value);

            if (request.Rating.HasValue)
                query = query.Where(f => f.Rating == request.Rating.Value);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim();
                query = query.Where(f =>
                    f.UserPublicId.Contains(search) ||
                    (f.Experience != null && f.Experience.Contains(search)) ||
                    (f.Improvements != null && f.Improvements.Contains(search)) ||
                    (f.Message != null && f.Message.Contains(search)));
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var rows = await query
                .OrderByDescending(f => f.CreatedAt)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(f => new
                {
                    f.Id,
                    f.UserPublicId,
                    f.Rating,
                    f.Experience,
                    f.Improvements,
                    f.Message,
                    f.IsDone,
                    f.CreatedAt,
                    f.ModifiedAt,
                    f.IsDeleted,
                    f.DeletedAt,
                    f.CreatedBy,
                    f.ModifiedBy,
                    f.DeletedBy,
                    User = _unitOfWork.Query<User>()
                        .AsNoTracking()
                        .IgnoreQueryFilters()
                        .Where(u => u.PublicId == f.UserPublicId)
                        .Select(u => new
                        {
                            u.FirstName,
                            u.OtherNames,
                            u.LastName,
                            u.Email
                        })
                        .FirstOrDefault()
                })
                .ToListAsync(cancellationToken);

            var items = rows
                .Select(f => new GetFeedbackDto
                {
                    Id = f.Id,
                    UserPublicId = f.UserPublicId,
                    UserFullName = f.User == null
                        ? string.Empty
                        : string.Join(" ", new[]
                        {
                            f.User.FirstName,
                            f.User.OtherNames,
                            f.User.LastName
                        }.Where(s => !string.IsNullOrWhiteSpace(s))),
                    UserEmail = f.User?.Email ?? string.Empty,
                    Rating = f.Rating,
                    Experience = f.Experience,
                    Improvements = f.Improvements,
                    Message = f.Message,
                    IsDone = f.IsDone,
                    CreatedAt = f.CreatedAt,
                    ModifiedAt = f.ModifiedAt,
                    IsDeleted = f.IsDeleted,
                    DeletedAt = f.DeletedAt,
                    CreatedBy = f.CreatedBy,
                    ModifiedBy = f.ModifiedBy,
                    DeletedBy = f.DeletedBy
                })
                .ToList();

            var response = new BasePaginationResponse<GetFeedbackDto>
            {
                Items = items,
                TotalCount = totalCount,
                Page = request.Page,
                PageSize = request.PageSize,
                TotalPages = request.PageSize > 0
                    ? (int)Math.Ceiling((double)totalCount / request.PageSize)
                    : 0
            };

            return new BaseResult<BasePaginationResponse<GetFeedbackDto>>(
                HttpStatusCode.OK,
                "Feedback retrieved successfully.",
                response);
        }
    }
}

public sealed class GetFeedbackDto
{
    public long Id { get; init; }
    public string UserPublicId { get; init; } = string.Empty;
    public string UserFullName { get; init; } = string.Empty;
    public string UserEmail { get; init; } = string.Empty;
    public int Rating { get; init; }
    public string? Experience { get; init; }
    public string? Improvements { get; init; }
    public string? Message { get; init; }
    public bool IsDone { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ModifiedAt { get; init; }
    public bool IsDeleted { get; init; }
    public DateTimeOffset? DeletedAt { get; init; }
    public string? CreatedBy { get; init; }
    public string? ModifiedBy { get; init; }
    public string? DeletedBy { get; init; }
}