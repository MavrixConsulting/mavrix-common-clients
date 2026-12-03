using Mavrix.Common.Dataverse.Clients;
using Mavrix.Common.Dataverse.DTO;
using Mavrix.Common.Dataverse.Options;
using Mavrix.Common.Dataverse.QueryBuilder;
using Mavrix.Common.Dataverse.Repositories;
using NSubstitute;
using System.Text.Json;
using Xunit;

namespace Mavrix.Common.Dataverse.Tests
{
	public class DataverseRepositoryTests
	{
		[Fact]
		public async Task CreateAsync_Forwards_Write_Options_And_Cancellation_Token()
		{
			var client = Substitute.For<IDataverseHttpClient>();
			var repository = new DataverseRepository<Account>(client, JsonSerializerOptions.Default);
			var options = new DataverseWriteOptions { BypassBusinessLogic = DataverseBypassLogic.CustomSync };
			using var cancellation = new CancellationTokenSource();

			await repository.CreateAsync(new Account(), options, cancellation.Token);

			await client.Received(1).CreateAsync("accounts", Arg.Any<HttpContent>(), options, cancellation.Token);
		}

		[Fact]
		public async Task DisassociateLinkEntityAsync_Deletes_Expected_Reference_Uri()
		{
			var client = Substitute.For<IDataverseHttpClient>();
			var repository = new DataverseRepository<Account>(client, JsonSerializerOptions.Default);
			var accountId = Guid.NewGuid();
			var contactId = Guid.NewGuid();

			await repository.DisassociateLinkEntityAsync(accountId, "contact_customer_accounts", contactId, cancellationToken: CancellationToken.None);

			await client.Received(1).DeleteAsync($"accounts({accountId})/contact_customer_accounts({contactId})/$ref", cancellationToken: CancellationToken.None);
		}

		[Fact]
		public async Task DownloadFileAsync_Requests_File_Column_Value_Uri()
		{
			var client = Substitute.For<IDataverseHttpClient>();
			var repository = new DataverseRepository<Account>(client, JsonSerializerOptions.Default);
			var accountId = Guid.NewGuid();

			await repository.DownloadFileAsync(accountId, "sample_filecolumn", cancellationToken: CancellationToken.None);

			await client.Received(1).DownloadFileAsync($"accounts({accountId})/sample_filecolumn/$value", cancellationToken: CancellationToken.None);
		}

		[Fact]
		public async Task GetPageAsync_Requests_Single_Page_For_Entity_Set()
		{
			var client = Substitute.For<IDataverseHttpClient>();
			var repository = new DataverseRepository<Account>(client, JsonSerializerOptions.Default);
			var options = new DataverseReadOptions { MaxPageSize = 100 };

			await repository.GetPageAsync(new DataverseQueryBuilder().Select("name"), options, CancellationToken.None);

			await client.Received(1).GetPageAsync<Account>("accounts?$select=name", options, CancellationToken.None);
		}

		[Fact]
		public async Task GetNextPageAsync_Forwards_Link_For_Entity_Set()
		{
			var client = CreateClient();
			var repository = new DataverseRepository<Account>(client, JsonSerializerOptions.Default);
			const string nextLink = "https://org.crm4.dynamics.com/api/data/v9.2/accounts?$select=name&$skiptoken=abc";

			await repository.GetNextPageAsync(nextLink, cancellationToken: CancellationToken.None);

			await client.Received(1).GetNextPageAsync<Account>(nextLink, cancellationToken: CancellationToken.None);
		}

		[Theory]
		[InlineData("https://org.crm4.dynamics.com/api/data/v9.2/contacts?$skiptoken=abc")]
		[InlineData("https://org.crm4.dynamics.com/api/data/v9.2/accounts(00000000-0000-0000-0000-000000000001)/contact_customer_accounts")]
		[InlineData("https://other.crm4.dynamics.com/api/data/v9.2/accounts?$skiptoken=abc")]
		[InlineData("not a link")]
		public async Task GetNextPageAsync_Rejects_Links_For_Other_Resources(string nextLink)
		{
			var client = CreateClient();
			var repository = new DataverseRepository<Account>(client, JsonSerializerOptions.Default);

			Assert.False(repository.IsNextLinkFor(nextLink));
			await Assert.ThrowsAsync<ArgumentException>(
				async () => await repository.GetNextPageAsync(nextLink, cancellationToken: CancellationToken.None));

			await client.DidNotReceiveWithAnyArgs().GetNextPageAsync<Account>(default!);
		}

		private static IDataverseHttpClient CreateClient()
		{
			var client = Substitute.For<IDataverseHttpClient>();
			client.ApiUrl.Returns("https://org.crm4.dynamics.com/api/data/v9.2");
			return client;
		}
	}
}
