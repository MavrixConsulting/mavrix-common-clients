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
	public class DataverseHttpClientGetTests
	{
		[Fact]
		public async Task GetAsync_Returns_Null_When_Record_Does_Not_Exist()
		{
			var client = CreateClient(HttpStatusCode.NotFound, "{\"error\":{\"code\":\"0x80040217\",\"message\":\"account With Id = 00000000-0000-0000-0000-000000000001 Does Not Exist\"}}");

			var result = await client.GetAsync<object>("accounts(00000000-0000-0000-0000-000000000001)", cancellationToken: CancellationToken.None);

			Assert.Null(result);
		}

		[Fact]
		public async Task GetAsync_Throws_On_Other_Not_Found_Errors()
		{
			var client = CreateClient(HttpStatusCode.NotFound, "{\"error\":{\"code\":\"0x80060888\",\"message\":\"Resource not found for the segment 'acounts'.\"}}");

			var ex = await Assert.ThrowsAsync<DataverseHttpClient.DataverseException>(
				async () => await client.GetAsync<object>("acounts(00000000-0000-0000-0000-000000000001)", cancellationToken: CancellationToken.None));

			Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
			Assert.Equal("0x80060888", ex.ErrorCode);
		}

		private static IDataverseHttpClient CreateClient(HttpStatusCode statusCode, string body)
		{
			var response = new HttpResponseMessage(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
			var tokenProvider = Substitute.For<IAzureTokenProvider>();
			tokenProvider.GetTokenAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new ValueTask<string>("token"));
			var options = Microsoft.Extensions.Options.Options.Create(new DataverseOptions { BaseUrl = "https://org.crm4.dynamics.com" });
			return new DataverseHttpClient(NullLogger<DataverseHttpClient>.Instance, new HttpClient(new StubHandler(response)), options, tokenProvider);
		}

		private sealed class StubHandler(HttpResponseMessage response) : HttpMessageHandler
		{
			protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
				Task.FromResult(response);
		}
	}
}
