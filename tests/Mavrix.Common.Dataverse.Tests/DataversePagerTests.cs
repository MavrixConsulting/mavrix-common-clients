using Mavrix.Common.Dataverse.DTO;
using Mavrix.Common.Dataverse.Options;
using Mavrix.Common.Dataverse.Paging;
using Mavrix.Common.Dataverse.QueryBuilder;
using Mavrix.Common.Dataverse.Repositories;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace Mavrix.Common.Dataverse.Tests
{
	public class DataversePagerTests
	{
		private const string NextLink = "https://org.crm4.dynamics.com/api/data/v9.2/accounts?$select=name&$skiptoken=abc";
		private const string SetName = "accounts";

		private readonly DataverseContinuationTokenProtector _protector = CreateProtector(TimeSpan.FromMinutes(5));

		[Fact]
		public void Protector_Round_Trips_Within_Scope_And_Lifetime()
		{
			var token = _protector.Protect(SetName, "accounts?$select=name", NextLink);

			Assert.DoesNotContain("accounts", token, StringComparison.OrdinalIgnoreCase);
			Assert.True(_protector.TryUnprotect(SetName, "accounts?$select=name", token, out var nextLink));
			Assert.Equal(NextLink, nextLink);
		}

		[Fact]
		public void Protector_Rejects_Other_Purpose_Scope_And_Tampered_Tokens()
		{
			var token = _protector.Protect(SetName, "accounts?$select=name", NextLink);

			var middle = token.Length / 2;
			var tampered = string.Concat(token.AsSpan(0, middle), token[middle] == 'A' ? "B" : "A", token.AsSpan(middle + 1));

			Assert.False(_protector.TryUnprotect("contacts", "accounts?$select=name", token, out _));
			Assert.False(_protector.TryUnprotect(SetName, "accounts?$select=name,accountnumber", token, out _));
			Assert.False(_protector.TryUnprotect(SetName, "accounts?$select=name", tampered, out _));
			Assert.False(_protector.TryUnprotect(SetName, "accounts?$select=name", "not a token!", out var nextLink));
			Assert.Null(nextLink);
		}

		[Fact]
		public async Task Protector_Rejects_Expired_Tokens()
		{
			var protector = CreateProtector(TimeSpan.FromMilliseconds(1));
			var token = protector.Protect(SetName, "accounts?$select=name", NextLink);

			await Task.Delay(TimeSpan.FromMilliseconds(50));

			Assert.False(protector.TryUnprotect(SetName, "accounts?$select=name", token, out var nextLink));
			Assert.Null(nextLink);
		}

		[Fact]
		public async Task GetPageAsync_Without_Token_Returns_First_Page_With_Protected_Token()
		{
			var repository = CreateRepository();
			repository.GetPageAsync(Arg.Any<DataverseQueryBuilder>(), Arg.Any<DataverseReadOptions?>(), Arg.Any<CancellationToken>())
				.Returns(new DataversePage<Account>([new Account()], NextLink));
			var pager = new DataversePager<Account>(repository, _protector);

			var page = await pager.GetPageAsync(Query(), null, cancellationToken: CancellationToken.None);

			Assert.NotNull(page);
			Assert.Single(page.Items);
			Assert.NotNull(page.ContinuationToken);
			Assert.NotEqual(NextLink, page.ContinuationToken);
			Assert.True(_protector.TryUnprotect(SetName, "accounts?$select=name", page.ContinuationToken, out var nextLink));
			Assert.Equal(NextLink, nextLink);
		}

		[Fact]
		public async Task GetPageAsync_With_Token_Requests_Next_Page_And_Ends_On_Last_Page()
		{
			var repository = CreateRepository();
			var options = new DataverseReadOptions { MaxPageSize = 100 };
			repository.GetNextPageAsync(NextLink, options, Arg.Any<CancellationToken>())
				.Returns(new DataversePage<Account>([new Account()], null));
			var pager = new DataversePager<Account>(repository, _protector);
			var token = _protector.Protect(SetName, "accounts?$select=name", NextLink);

			var page = await pager.GetPageAsync(Query(), token, options, CancellationToken.None);

			Assert.NotNull(page);
			Assert.Single(page.Items);
			Assert.Null(page.ContinuationToken);
			Assert.False(page.HasMore);
		}

		[Fact]
		public async Task GetPageAsync_Returns_Null_For_Token_Issued_For_Another_Query()
		{
			var repository = CreateRepository();
			var pager = new DataversePager<Account>(repository, _protector);
			var token = _protector.Protect(SetName, "accounts?$select=name&$filter=statecode eq 1", NextLink);

			var page = await pager.GetPageAsync(Query(), token, cancellationToken: CancellationToken.None);

			Assert.Null(page);
			await repository.DidNotReceiveWithAnyArgs().GetNextPageAsync(default!);
		}

		[Fact]
		public async Task GetPageAsync_Returns_Null_When_Decrypted_Link_Is_Not_For_The_Entity_Set()
		{
			var repository = CreateRepository();
			repository.IsNextLinkFor(Arg.Any<string>()).Returns(false);
			var pager = new DataversePager<Account>(repository, _protector);
			var token = _protector.Protect(SetName, "accounts?$select=name", NextLink);

			var page = await pager.GetPageAsync(Query(), token, cancellationToken: CancellationToken.None);

			Assert.Null(page);
			await repository.DidNotReceiveWithAnyArgs().GetNextPageAsync(default!);
		}

		[Fact]
		public void AddDataverseContinuationTokens_Resolves_Pager_For_Registered_Repository()
		{
			var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
			services.AddSingleton(Substitute.For<IDataverseRepository<Account>>());
			services.AddDataverseContinuationTokens(options => options.Lifetime = TimeSpan.FromMinutes(1));

			using var provider = services.BuildServiceProvider();

			Assert.IsType<DataversePager<Account>>(provider.GetRequiredService<IDataversePager<Account>>());
		}

		private static DataverseQueryBuilder Query() => new DataverseQueryBuilder().Select("name");

		private static DataverseContinuationTokenProtector CreateProtector(TimeSpan lifetime) =>
			new(new EphemeralDataProtectionProvider(),
				Microsoft.Extensions.Options.Options.Create(new DataverseContinuationTokenOptions { Lifetime = lifetime }));

		private static IDataverseRepository<Account> CreateRepository()
		{
			var repository = Substitute.For<IDataverseRepository<Account>>();
			repository.IsNextLinkFor(NextLink).Returns(true);
			return repository;
		}
	}
}
