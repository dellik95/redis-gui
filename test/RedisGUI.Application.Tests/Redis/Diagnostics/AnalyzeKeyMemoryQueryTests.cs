using System;
using System.Threading;
using System.Threading.Tasks;
using FluentResults;
using Moq;
using RedisGUI.Application.Core.Services;
using RedisGUI.Application.Redis.Queries.AnalyzeKeyMemory;
using RedisGUI.Domain.Connection;
using RedisGUI.Shared.Primitives;

namespace RedisGUI.Application.Tests.Redis.Diagnostics;

[TestFixture]
public class AnalyzeKeyMemoryQueryTests
{
	[Test]
	public async Task Handle_ReturnsMeasuredAndUnavailableKeysFromSelectedDatabase()
	{
		var connection = RedisConnection.Create(new ConnectionName("Test"), new ConnectionHost("localhost"),
			new ConnectionPort(6379), new DatabaseNumber(0), ConnectionOwnerId.None()).Value;
		var repo = new Mock<IRedisConnectionRepository>();
		repo.Setup(x => x.GetConnectionByIdAsync(connection.Id, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Ok(connection));
		var access = new Mock<IConnectionAccessService>();
		access.Setup(x => x.CanAccessAsync(connection)).ReturnsAsync(true);
		var keys = new Mock<IRedisKeyService>();
		keys.Setup(x => x.ScanKeysAsync(connection, "user:*", 2, null, 100, It.IsAny<CancellationToken>()))
			.ReturnsAsync(Result.Ok(new RedisKeyScanPage([new("user:a", "String", 12, [0xff, 1]), new("user:b", "List", null, [2])], "next", 1)));
		var inspector = new Mock<IRedisMemoryInspector>();
		inspector.Setup(x => x.ReadMemoryUsageAsync(connection, 2, It.IsAny<System.Collections.Generic.IReadOnlyList<byte[]>>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(Result.Ok<System.Collections.Generic.IReadOnlyList<long?>>([100, null]));
		var handler = new AnalyzeKeyMemoryQueryHandler(repo.Object, access.Object, keys.Object, inspector.Object);
		var result = await handler.Handle(new AnalyzeKeyMemoryQuery(connection.Id, "user:*", 2, null, 100), CancellationToken.None);
		Assert.That(result.IsSuccess, Is.True);
		Assert.That(result.Value.Keys[0].KeyBase64, Is.EqualTo(Convert.ToBase64String([0xff, 1])));
		Assert.That(result.Value.Keys[0].MemoryBytes, Is.EqualTo(100));
		Assert.That(result.Value.Keys[1].MemoryBytes, Is.Null);
		Assert.That(result.Value.MissingCount, Is.EqualTo(1));
		Assert.That(result.Value.NextCursor, Is.EqualTo("next"));
	}

	[Test]
	public async Task Handle_DeniesAccessBeforeScanning()
	{
		var connection = RedisConnection.Create(new ConnectionName("Test"), new ConnectionHost("localhost"),
			new ConnectionPort(6379), new DatabaseNumber(0), ConnectionOwnerId.None()).Value;
		var repo = new Mock<IRedisConnectionRepository>();
		repo.Setup(x => x.GetConnectionByIdAsync(connection.Id, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Ok(connection));
		var keys = new Mock<IRedisKeyService>(MockBehavior.Strict);
		var inspector = new Mock<IRedisMemoryInspector>(MockBehavior.Strict);
		var result = await new AnalyzeKeyMemoryQueryHandler(repo.Object, Mock.Of<IConnectionAccessService>(), keys.Object, inspector.Object)
			.Handle(new AnalyzeKeyMemoryQuery(connection.Id, "*", 0, null, 100), CancellationToken.None);
		Assert.That(result.GetDomainError().Code, Is.EqualTo("Connection.Forbidden"));
	}
}
