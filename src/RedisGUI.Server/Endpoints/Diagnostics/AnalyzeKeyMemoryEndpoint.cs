using System;
using System.Threading;
using DispatchWeave;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RedisGUI.Application.Redis.Queries.AnalyzeKeyMemory;
using RedisGUI.Infrastructure.Authorization;
using RedisGUI.Server.Abstraction;

namespace RedisGUI.Server.Endpoints.Redis;

/// <summary>Measures one incremental page for the memory analyzer.</summary>
public sealed class AnalyzeKeyMemoryEndpoint : IEndpoint
{
	public void MapEndpoint(IEndpointRouteBuilder routerBuilder)
	{
		routerBuilder.MapGet("connections/{connectionId:guid}/memory-analysis", async (Guid connectionId, string? pattern,
			int? database, string? cursor, int? count, IDispatcher sender, CancellationToken cancellationToken) =>
		{
			var query = new AnalyzeKeyMemoryQuery(connectionId, pattern ?? "*", database ?? 0, cursor, count ?? 100);
			return await sender.Send(query, cancellationToken)
				.Match(Results.Ok, error => error.ToProblemDetails());
		}).RequireAuthorization(Policies.Authenticated).WithName("AnalyzeKeyMemory").WithTags("Redis Diagnostics");
	}
}
