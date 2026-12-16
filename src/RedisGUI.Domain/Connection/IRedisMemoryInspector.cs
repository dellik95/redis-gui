using FluentResults;

namespace RedisGUI.Domain.Connection;

/// <summary>Reads key memory usage without loading values.</summary>
public interface IRedisMemoryInspector
{
	/// <summary>Returns null for keys whose memory usage is unavailable.</summary>
	Task<Result<IReadOnlyList<long?>>> ReadMemoryUsageAsync(RedisConnection connection, int database,
		IReadOnlyList<byte[]> keys, CancellationToken cancellationToken = default);
}
