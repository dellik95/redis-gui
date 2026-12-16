using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentResults;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RedisGUI.Domain.Connection;
using RedisGUI.Infrastructure.Redis.ConnectionManager;
using RedisGUI.Infrastructure.Redis.Services;
using StackExchange.Redis;

namespace RedisGUI.Infrastructure.Tests.Redis.Diagnostics;

[TestFixture]
public class RedisMemoryInspectorTests
{
	[TestCase("REDISGUI_TEST_REDIS", 1)]
	[TestCase("REDISGUI_TEST_CLUSTER", 0)]
	public async Task ReadsBinaryKeysOnTheirOwningRedisNode(string variable, int database)
	{
		var configuration = Environment.GetEnvironmentVariable(variable);
		if (string.IsNullOrEmpty(configuration)) Assert.Ignore($"Set {variable} to run this integration test.");
		using var mux = await ConnectionMultiplexer.ConnectAsync(configuration!);
		var manager = new Mock<IRedisConnectionManager>();
		manager.Setup(x => x.GetConnection(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Ok(mux));
		manager.Setup(x => x.GetConnection(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Ok(mux));
		var connection = new AnonymousRedisConnection(Guid.NewGuid(), new ConnectionName("Memory test"), new ConnectionHost("localhost"),
			new ConnectionPort(6379), new DatabaseNumber(0), ConnectionOwnerId.None());
		var prefix = Encoding.UTF8.GetBytes("redisgui-memory-test:" + Guid.NewGuid().ToString("N") + ":");
		byte[] key = [.. prefix, 0xff];
		byte[] missing = [.. prefix, 0xfe];
		var db = mux.GetDatabase(database);
		try
		{
			await db.StringSetAsync((RedisKey)key, new string('x', 1024));
			var inspector = new RedisMemoryInspector(manager.Object, NullLogger<RedisMemoryInspector>.Instance);
			var result = await inspector.ReadMemoryUsageAsync(connection, database, [key, missing]);
			Assert.That(result.IsSuccess, Is.True);
			Assert.That(result.Value[0], Is.GreaterThan(0));
			Assert.That(result.Value[1], Is.Null);
		}
		finally { await db.KeyDeleteAsync((RedisKey)key); }
	}
}
