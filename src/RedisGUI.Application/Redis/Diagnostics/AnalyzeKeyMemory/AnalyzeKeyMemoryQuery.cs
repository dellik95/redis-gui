using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DispatchWeave;
using DispatchWeave.Results;
using FluentResults;
using FluentValidation;
using RedisGUI.Application.Core.Services;
using RedisGUI.Domain.Connection;

namespace RedisGUI.Application.Redis.Queries.AnalyzeKeyMemory;

/// <summary>Reads one bounded scan page of memory measurements.</summary>
public sealed record AnalyzeKeyMemoryQuery(Guid ConnectionId, string Pattern, int Database, string? Cursor, int Count)
	: IQuery<AnalyzeKeyMemoryPage>;

public sealed record KeyMemoryMeasurement(string Key, string KeyBase64, string Type, double? TtlSeconds, long? MemoryBytes);
public sealed record AnalyzeKeyMemoryPage(KeyMemoryMeasurement[] Keys, string? NextCursor, int MissingCount);

public sealed class AnalyzeKeyMemoryQueryValidator : AbstractValidator<AnalyzeKeyMemoryQuery>
{
	public AnalyzeKeyMemoryQueryValidator()
	{
		RuleFor(x => x.ConnectionId).NotEmpty();
		RuleFor(x => x.Pattern).NotEmpty().MaximumLength(1024);
		RuleFor(x => x.Database).InclusiveBetween(0, 15);
		RuleFor(x => x.Cursor).MaximumLength(8192);
		RuleFor(x => x.Count).InclusiveBetween(1, 100);
	}
}

internal sealed class AnalyzeKeyMemoryQueryHandler(IRedisConnectionRepository repository, IConnectionAccessService access,
	IRedisKeyService keys, IRedisMemoryInspector memory) : IQueryHandler<AnalyzeKeyMemoryQuery, AnalyzeKeyMemoryPage>
{
	public async Task<Result<AnalyzeKeyMemoryPage>> Handle(AnalyzeKeyMemoryQuery request, CancellationToken cancellationToken)
	{
		var connection = await repository.GetAuthorizedConnectionAsync(request.ConnectionId, access, cancellationToken);
		if (connection.IsFailed) return Result.Fail<AnalyzeKeyMemoryPage>(connection.Errors);
		var page = await keys.ScanKeysAsync(connection.Value, request.Pattern, request.Database, request.Cursor, request.Count, cancellationToken);
		if (page.IsFailed) return Result.Fail<AnalyzeKeyMemoryPage>(page.Errors);
		var raw = page.Value.Keys.Select(item => item.RawKey ?? Encoding.UTF8.GetBytes(item.Key)).ToArray();
		var sizes = await memory.ReadMemoryUsageAsync(connection.Value, request.Database, raw, cancellationToken);
		if (sizes.IsFailed) return Result.Fail<AnalyzeKeyMemoryPage>(sizes.Errors);
		var measured = page.Value.Keys.Select((item, index) => new KeyMemoryMeasurement(item.Key,
			Convert.ToBase64String(raw[index]), item.Type, item.TtlSeconds, sizes.Value[index])).ToArray();
		return Result.Ok(new AnalyzeKeyMemoryPage(measured, page.Value.NextCursor, page.Value.MissingCount));
	}
}
