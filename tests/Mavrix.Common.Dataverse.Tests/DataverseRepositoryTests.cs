using Mavrix.Common.Dataverse.Clients;
using Mavrix.Common.Dataverse.DTO;
using Mavrix.Common.Dataverse.Repositories;
using NSubstitute;
using System.Text.Json;
using Xunit;

namespace Mavrix.Common.Dataverse.Tests
{
	public class DataverseRepositoryTests
	{
		[Fact]
		public async Task DisassociateLinkEntityAsync_Deletes_Expected_Reference_Uri()
		{
			var client = Substitute.For<IDataverseHttpClient>();
			var repository = new DataverseRepository<Account>(client, JsonSerializerOptions.Default);
			var accountId = Guid.NewGuid();
			var contactId = Guid.NewGuid();

			await repository.DisassociateLinkEntityAsync(accountId, "contact_customer_accounts", contactId, CancellationToken.None);

			await client.Received(1).DeleteAsync($"accounts({accountId})/contact_customer_accounts({contactId})/$ref", CancellationToken.None);
		}

		[Fact]
		public async Task DownloadFileAsync_Requests_File_Column_Value_Uri()
		{
			var client = Substitute.For<IDataverseHttpClient>();
			var repository = new DataverseRepository<Account>(client, JsonSerializerOptions.Default);
			var accountId = Guid.NewGuid();

			await repository.DownloadFileAsync(accountId, "sample_filecolumn", CancellationToken.None);

			await client.Received(1).DownloadFileAsync($"accounts({accountId})/sample_filecolumn/$value", CancellationToken.None);
		}
	}
}
