using FluentResults;
using StackExchange.Redis;

namespace RedisGUI.Infrastructure.Redis.Services;

/// <summary>Reads memory usage for a bounded page of binary-safe Redis keys.</summary>
internal sealed class RedisMemoryInspector(
	IRedisConnectionManager connectionManager,
	ILogger<RedisMemoryInspector> logger,
	IRedisTopologyRegistry? topology = null) : IRedisMemoryInspector
{
	public async Task<Result<IReadOnlyList<long?>>> ReadMemoryUsageAsync(RedisConnection connection, int database,
		IReadOnlyList<byte[]> keys, CancellationToken cancellationToken = default)
	{
		var multiplexer = await connectionManager.GetConnectionAsync(connection, topology, cancellationToken);
		if (multiplexer.IsFailed) return Result.Fail<IReadOnlyList<long?>>(multiplexer.Errors);
		int targetDb = multiplexer.Value.IsCluster() ? 0 : database;
		var db = multiplexer.Value.GetDatabase(targetDb);
		var sizes = new long?[keys.Count];
		for (int i = 0; i < keys.Count; i++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			try
			{
				RedisResult value = await db.ExecuteAsync("MEMORY", ["USAGE", (RedisKey)keys[i]]).WaitAsync(cancellationToken);
				if (!value.IsNull) sizes[i] = (long)value;
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
			catch (Exception ex) { logger.LogDebug(ex, "Memory usage unavailable for a scanned Redis key"); }
		}
		return Result.Ok<IReadOnlyList<long?>>(sizes);
	}
}
