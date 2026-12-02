using Mavrix.Common.Dataverse.Clients;
using Mavrix.Common.Dataverse.DTO;
using Mavrix.Common.Dataverse.Options;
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
	}
}
