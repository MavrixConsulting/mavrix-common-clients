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

		[Fact]
		public async Task GetPageAsync_Returns_Single_Page_And_Next_Link_Without_Following_It()
		{
			var handler = new RecordingHandler("{\"value\":[{\"name\":\"a\"},{\"name\":\"b\"}],\"@odata.nextLink\":\"https://org.crm4.dynamics.com/api/data/v9.2/accounts?$skiptoken=abc\"}");
			var client = CreateClient(handler);

			var page = await client.GetPageAsync<Item>("accounts?$select=name", new DataverseReadOptions { MaxPageSize = 2 }, CancellationToken.None);

			Assert.Equal(["a", "b"], page.Items.Select(i => i.Name));
			Assert.Equal("https://org.crm4.dynamics.com/api/data/v9.2/accounts?$skiptoken=abc", page.NextLink);
			Assert.True(page.HasMore);
			var request = Assert.Single(handler.Requests);
			Assert.Equal("https://org.crm4.dynamics.com/api/data/v9.2/accounts?$select=name", request.RequestUri!.ToString());
			Assert.Contains("odata.maxpagesize=2", request.Headers.GetValues("Prefer"));
		}

		[Fact]
		public async Task GetNextPageAsync_Requests_Next_Link_With_Read_Options()
		{
			var handler = new RecordingHandler("{\"value\":[{\"name\":\"c\"}]}");
			var client = CreateClient(handler);
			const string nextLink = "https://org.crm4.dynamics.com/api/data/v9.2/accounts?$select=name&$skiptoken=abc";

			var page = await client.GetNextPageAsync<Item>(nextLink, new DataverseReadOptions { MaxPageSize = 2 }, CancellationToken.None);

			Assert.Equal("c", Assert.Single(page.Items).Name);
			Assert.Null(page.NextLink);
			Assert.False(page.HasMore);
			var request = Assert.Single(handler.Requests);
			Assert.Equal(nextLink, request.RequestUri!.OriginalString);
			Assert.Contains("odata.maxpagesize=2", request.Headers.GetValues("Prefer"));
		}

		[Theory]
		[InlineData("https://evil.example.com/api/data/v9.2/accounts?$skiptoken=abc")]
		[InlineData("http://org.crm4.dynamics.com/api/data/v9.2/accounts?$skiptoken=abc")]
		[InlineData("https://user@org.crm4.dynamics.com/api/data/v9.2/accounts")]
		[InlineData("https://org.crm4.dynamics.com/api/data/v9.1/accounts")]
		[InlineData("https://org.crm4.dynamics.com/api/data/v9.2/../v9.1/accounts")]
		[InlineData("accounts?$skiptoken=abc")]
		public async Task GetNextPageAsync_Rejects_Links_Outside_The_Web_Api(string nextLink)
		{
			var handler = new RecordingHandler("{\"value\":[]}");
			var client = CreateClient(handler);

			await Assert.ThrowsAsync<ArgumentException>(
				async () => await client.GetNextPageAsync<Item>(nextLink, cancellationToken: CancellationToken.None));

			Assert.Empty(handler.Requests);
		}

		private static IDataverseHttpClient CreateClient(HttpStatusCode statusCode, string body)
		{
			var response = new HttpResponseMessage(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
			return CreateClient(new StubHandler(response));
		}

		private static IDataverseHttpClient CreateClient(HttpMessageHandler handler)
		{
			var tokenProvider = Substitute.For<IAzureTokenProvider>();
			tokenProvider.GetTokenAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new ValueTask<string>("token"));
			var options = Microsoft.Extensions.Options.Options.Create(new DataverseOptions { BaseUrl = "https://org.crm4.dynamics.com" });
			return new DataverseHttpClient(NullLogger<DataverseHttpClient>.Instance, new HttpClient(handler), options, tokenProvider);
		}

		private sealed record Item(string Name);

		private sealed class RecordingHandler(string body) : HttpMessageHandler
		{
			public List<HttpRequestMessage> Requests { get; } = [];

			protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			{
				Requests.Add(request);
				return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
			}
		}

		private sealed class StubHandler(HttpResponseMessage response) : HttpMessageHandler
		{
			protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
				Task.FromResult(response);
		}
	}
}
