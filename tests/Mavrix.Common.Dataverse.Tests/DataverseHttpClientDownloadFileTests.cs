using Mavrix.Common.Dataverse.AuthenticationTokenProvider;
using Mavrix.Common.Dataverse.Clients;
using Mavrix.Common.Dataverse.Options;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using System.Net;
using System.Text;
using Xunit;

namespace Mavrix.Common.Dataverse.Tests
{
	public class DataverseHttpClientDownloadFileTests
	{
		[Fact]
		public async Task DownloadFileAsync_Returns_Content_And_Header_Metadata()
		{
			var bytes = Encoding.UTF8.GetBytes("file contents");
			var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
			response.Headers.Add("x-ms-file-name", "template.docx");
			response.Headers.Add("x-ms-file-size", bytes.Length.ToString());
			response.Headers.Add("mimetype", "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
			var handler = new StubHandler(response);
			var client = CreateClient(handler);

			await using var file = await client.DownloadFileAsync("accounts(00000000-0000-0000-0000-000000000001)/sample_filecolumn/$value", cancellationToken: CancellationToken.None);

			Assert.NotNull(file);
			Assert.Equal("template.docx", file.FileName);
			Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", file.MimeType);
			Assert.Equal(bytes.Length, file.FileSize);
			Assert.Equal(bytes, await file.ReadAllBytesAsync(CancellationToken.None));
			Assert.Equal("https://org.crm4.dynamics.com/api/data/v9.2/accounts(00000000-0000-0000-0000-000000000001)/sample_filecolumn/$value", handler.RequestUri?.ToString());
		}

		[Fact]
		public async Task DownloadFileAsync_Returns_Null_When_Not_Found()
		{
			var response = new HttpResponseMessage(HttpStatusCode.NotFound)
			{
				Content = new StringContent("{\"error\":{\"code\":\"0x80040217\",\"message\":\"No file attachment found.\"}}", Encoding.UTF8, "application/json")
			};
			var client = CreateClient(new StubHandler(response));

			var file = await client.DownloadFileAsync("accounts(00000000-0000-0000-0000-000000000001)/sample_filecolumn/$value", cancellationToken: CancellationToken.None);

			Assert.Null(file);
		}

		private static IDataverseHttpClient CreateClient(HttpMessageHandler handler)
		{
			var tokenProvider = Substitute.For<IAzureTokenProvider>();
			tokenProvider.GetTokenAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new ValueTask<string>("token"));
			var options = Microsoft.Extensions.Options.Options.Create(new DataverseOptions { BaseUrl = "https://org.crm4.dynamics.com" });
			return new DataverseHttpClient(NullLogger<DataverseHttpClient>.Instance, new HttpClient(handler), options, tokenProvider);
		}

		private sealed class StubHandler(HttpResponseMessage response) : HttpMessageHandler
		{
			public Uri? RequestUri { get; private set; }

			protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			{
				RequestUri = request.RequestUri;
				return Task.FromResult(response);
			}
		}
	}
}
