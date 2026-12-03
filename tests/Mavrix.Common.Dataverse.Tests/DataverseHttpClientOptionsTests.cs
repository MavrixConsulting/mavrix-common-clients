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
	public class DataverseHttpClientOptionsTests
	{
		[Fact]
		public async Task GetAsync_Combines_Read_Options_And_Additional_Prefer_Header()
		{
			var handler = new CaptureHandler(new HttpResponseMessage(HttpStatusCode.OK)
			{
				Content = new StringContent("{\"name\":\"Ada\"}", Encoding.UTF8, "application/json")
			});
			var client = CreateClient(handler);

			await client.GetAsync<object>(
				"accounts(00000000-0000-0000-0000-000000000001)",
				new DataverseReadOptions
				{
					IncludeAnnotations = "*",
					MaxPageSize = 250,
					StrongConsistency = true,
					AdditionalHeaders = new Dictionary<string, string> { ["Prefer"] = "respond-async" }
				});

			Assert.Equal(
				"respond-async, odata.include-annotations=\"*\", odata.maxpagesize=250",
				handler.Headers["Prefer"]);
			Assert.Equal("Strong", handler.Headers["Consistency"]);
		}

		[Fact]
		public async Task Write_Options_Are_Sent_And_Update_IfMatch_Is_Preserved()
		{
			var handler = new CaptureHandler(new HttpResponseMessage(HttpStatusCode.NoContent));
			var client = CreateClient(handler);
			var options = new DataverseWriteOptions
			{
				BypassBusinessLogic = DataverseBypassLogic.CustomSync,
				CallerObjectId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
				Tag = "migration+sync & review",
				SuppressPowerAutomateFlows = true,
				SuppressDuplicateDetection = true,
				BypassStepIds = [Guid.Parse("22222222-2222-2222-2222-222222222222")]
			};

			await client.CreateAsync("accounts?$select=name", new StringContent("{}"), options);
			await client.UpdateAsync("accounts(00000000-0000-0000-0000-000000000001)", new StringContent("{}"), options);
			await client.UpsertAsync("accounts(00000000-0000-0000-0000-000000000002)", new StringContent("{}"), options);
			await client.DeleteAsync("accounts(00000000-0000-0000-0000-000000000003)", options);

			Assert.Equal("CustomSync", handler.Requests[0]["MSCRM.BypassBusinessLogicExecution"]);
			Assert.Equal("11111111-1111-1111-1111-111111111111", handler.Requests[0]["CallerObjectId"]);
			Assert.Equal("https://org.crm4.dynamics.com/api/data/v9.2/accounts?$select=name&tag=migration%2Bsync%20%26%20review", handler.RequestUris[0]);
			Assert.Equal("true", handler.Requests[0]["MSCRM.SuppressCallbackRegistrationExpanderJob"]);
			Assert.Equal("true", handler.Requests[0]["MSCRM.SuppressDuplicateDetection"]);
			Assert.Equal("22222222-2222-2222-2222-222222222222", handler.Requests[0]["MSCRM.BypassBusinessLogicExecutionStepIds"]);
			Assert.DoesNotContain("MSCRM.Tag", handler.Requests[0].Keys);
			Assert.Equal("https://org.crm4.dynamics.com/api/data/v9.2/accounts(00000000-0000-0000-0000-000000000001)?tag=migration%2Bsync%20%26%20review", handler.RequestUris[1]);
			Assert.Equal("*", handler.Requests[1]["If-Match"]);
			Assert.Equal("CustomSync", handler.Requests[1]["MSCRM.BypassBusinessLogicExecution"]);
			Assert.Equal("https://org.crm4.dynamics.com/api/data/v9.2/accounts(00000000-0000-0000-0000-000000000002)?tag=migration%2Bsync%20%26%20review", handler.RequestUris[2]);
			Assert.Equal("https://org.crm4.dynamics.com/api/data/v9.2/accounts(00000000-0000-0000-0000-000000000003)?tag=migration%2Bsync%20%26%20review", handler.RequestUris[3]);
		}

		[Fact]
		public async Task Additional_Headers_Cannot_Override_Client_Controlled_Headers()
		{
			var handler = new CaptureHandler(new HttpResponseMessage(HttpStatusCode.NoContent));
			var client = CreateClient(handler);

			await Assert.ThrowsAsync<ArgumentException>(() => client.UpdateAsync(
				"accounts(00000000-0000-0000-0000-000000000001)",
				new StringContent("{}"),
				new DataverseWriteOptions
				{
					AdditionalHeaders = new Dictionary<string, string> { ["If-Match"] = "unsafe" }
				}).AsTask());

			Assert.Empty(handler.Requests);
		}

		[Fact]
		public async Task Read_Options_Reject_Invalid_Page_Size()
		{
			var client = CreateClient(new CaptureHandler(new HttpResponseMessage(HttpStatusCode.OK)
			{
				Content = new StringContent("{}", Encoding.UTF8, "application/json")
			}));

			await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetAsync<object>(
				"accounts",
				new DataverseReadOptions { MaxPageSize = 0 }).AsTask());
		}

		private static IDataverseHttpClient CreateClient(HttpMessageHandler handler)
		{
			var tokenProvider = Substitute.For<IAzureTokenProvider>();
			tokenProvider.GetTokenAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
				.Returns(new ValueTask<string>("token"));
			var options = Microsoft.Extensions.Options.Options.Create(new DataverseOptions { BaseUrl = "https://org.crm4.dynamics.com" });
			return new DataverseHttpClient(NullLogger<DataverseHttpClient>.Instance, new HttpClient(handler), options, tokenProvider);
		}

		private sealed class CaptureHandler(HttpResponseMessage response) : HttpMessageHandler
		{
			public List<Dictionary<string, string>> Requests { get; } = [];
			public List<string> RequestUris { get; } = [];
			public Dictionary<string, string> Headers => Requests.Last();

			protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			{
				RequestUris.Add(request.RequestUri!.AbsoluteUri);
				IEnumerable<KeyValuePair<string, IEnumerable<string>>> requestHeaders = request.Headers;
				if (request.Content is not null)
				{
					requestHeaders = requestHeaders.Concat(request.Content.Headers);
				}

				var headers = requestHeaders
					.ToDictionary(header => header.Key, header => string.Join(", ", header.Value), StringComparer.OrdinalIgnoreCase);
				Requests.Add(headers);
				return Task.FromResult(response);
			}
		}
	}
}
