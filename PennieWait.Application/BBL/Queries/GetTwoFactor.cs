
using System.Net;
using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Domain.Entities;
using PennieWait.Shared.Common.Results;

namespace PennieWait.Application.BBL.Queries;

public sealed class GetTwoFactor
{
    public sealed class Query : IRequest<BaseResult<GetTwoFactorDto>>
    {
        [JsonIgnore]
        public string UserPublicId { get; set; } = string.Empty;
    }

    public sealed class GetTwoFactorDto
    {
        public List<TwoFactorMethodDto> Methods { get; set; } = [];
    }

    public sealed class TwoFactorMethodDto
    {
        public string? Method { get; set; }
        public bool IsEnabled { get; set; }
    }

    public sealed class Handler(
        IUnitOfWork unitOfWork)
        : IRequestHandler<Query, BaseResult<GetTwoFactorDto>>
    {
        private readonly IUnitOfWork _unitOfWork = unitOfWork;

        public async Task<BaseResult<GetTwoFactorDto>> Handle(
            Query request,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.UserPublicId))
            {
                return new BaseResult<GetTwoFactorDto>(
                    HttpStatusCode.BadRequest,
                    "UserPublicId is required.");
            }

            var methods = await _unitOfWork.Query<TwoFactorAuth>()
                .AsNoTracking()
                .Where(x => x.UserPublicId == request.UserPublicId)
                .OrderBy(x => x.Method)
                .Select(x => new TwoFactorMethodDto
                {
                    Method = x.Method.ToString(),
                    IsEnabled = x.IsEnabled,
                })
                .ToListAsync(cancellationToken);

            var response = new GetTwoFactorDto
            {
                Methods = methods
            };

            return new BaseResult<GetTwoFactorDto>(
                HttpStatusCode.OK,
                "Two-factor authentication methods retrieved successfully.",
                response);
        }
    }
}
