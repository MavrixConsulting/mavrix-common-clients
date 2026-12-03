using Mavrix.Common.Dataverse.AuthenticationTokenProvider;
using Mavrix.Common.Dataverse.Batch;
using Mavrix.Common.Dataverse.Clients;
using Mavrix.Common.Dataverse.CustomAttributes;
using Mavrix.Common.Dataverse.DTO;
using Mavrix.Common.Dataverse.Options;
using Mavrix.Common.Dataverse.Paging;
using Mavrix.Common.Dataverse.QueryBuilder;
using Mavrix.Common.Dataverse.Repositories;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using System.Net;
using System.Text.Json;
using Xunit;

namespace Mavrix.Common.Dataverse.Tests
{
	public class ServiceCollectionExtensionsTests
	{
		[Fact]
		public async Task Keyed_Repositories_And_Batches_Use_Matching_Clients_Serializers_And_Credentials()
		{
			using var configuration = CreateConfiguration();
			var services = new ServiceCollection();
			services.AddSingleton<IConfiguration>(configuration);
			var sharedTokens = CreateTokenProvider("shared-token");
			var fbTokens = CreateTokenProvider("fb-token");
			services.AddSingleton(sharedTokens);
			services.AddKeyedSingleton<IAzureTokenProvider>("FB", fbTokens);
			services.AddKeyedDataverseClient("FB", configureSerializer: options => options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
			services.AddKeyedDataverseClient("AK");
			services.AddKeyedDataverseRepository<TestTable>("FB");
			services.AddKeyedDataverseRepository<TestTable>("AK");
			var fbHandler = new CaptureHandler();
			var akHandler = new CaptureHandler();
			services.AddHttpClient("Dataverse:FB").ConfigurePrimaryHttpMessageHandler(() => fbHandler);
			services.AddHttpClient("Dataverse:AK").ConfigurePrimaryHttpMessageHandler(() => akHandler);
			services.AddTransient<KeyedConsumer>();
			using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
			var consumer = provider.GetRequiredService<KeyedConsumer>();
			var akRepository = provider.GetRequiredKeyedService<IDataverseRepository<TestTable>>("AK");
			var akBatch = provider.GetRequiredKeyedService<IDataverseBatchService>("AK");

			await consumer.Repository.CreateAsync(new TestTable { Name = "FB record" });
			await consumer.Batch.CreateChangeSet().Create(new TestTable { Name = "FB batch" }).ExecuteAsync();
			await akRepository.CreateAsync(new TestTable { Name = "AK record" });
			await akBatch.CreateChangeSet().Create(new TestTable { Name = "AK batch" }).ExecuteAsync();

			Assert.Equal(2, fbHandler.Requests.Count);
			Assert.Equal(2, akHandler.Requests.Count);
			Assert.All(fbHandler.Requests, request =>
			{
				Assert.Equal("fb.crm4.dynamics.com", request.Uri.Host);
				Assert.Equal("Bearer fb-token", request.Authorization);
				Assert.Contains("\"name\":", request.Body);
			});
			Assert.All(akHandler.Requests, request =>
			{
				Assert.Equal("ak.crm4.dynamics.com", request.Uri.Host);
				Assert.Equal("Bearer shared-token", request.Authorization);
				Assert.Contains("\"Name\":", request.Body);
			});
			Assert.Equal("/api/data/v9.2/accounts", fbHandler.Requests[0].Uri.AbsolutePath);
			Assert.Equal("/api/data/v9.2/$batch", fbHandler.Requests[1].Uri.AbsolutePath);
			await fbTokens.Received(2).GetTokenAsync("https://fb.crm4.dynamics.com/.default", Arg.Any<CancellationToken>());
			await sharedTokens.Received(2).GetTokenAsync("https://ak.crm4.dynamics.com/.default", Arg.Any<CancellationToken>());
			Assert.Null(provider.GetService<IDataverseHttpClient>());
			Assert.Null(provider.GetService<IDataverseRepository<TestTable>>());
			Assert.Null(provider.GetService<IDataverseBatchService>());
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void Keyed_And_Unkeyed_Registrations_Are_Independent_Of_Registration_Order(bool keyedFirst)
		{
			using var configuration = CreateConfiguration();
			var services = new ServiceCollection();
			services.AddSingleton<IConfiguration>(configuration);
			services.AddSingleton(CreateTokenProvider("token"));
			if (keyedFirst)
			{
				services.AddKeyedDataverseClient("custom", configurationSectionPath: "FB:Dataverse",
					configureSerializer: options => options.WriteIndented = true);
			}
			services.AddDataverseClient(configuration, options => options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
			if (!keyedFirst)
			{
				services.AddKeyedDataverseClient("custom", configurationSectionPath: "FB:Dataverse",
					configureSerializer: options => options.WriteIndented = true);
			}
			services.AddDataverseRepository<TestTable>();
			services.AddKeyedDataverseRepository<TestTable>("custom");
			services.AddKeyedDataverseRepository<TestTable>("custom");
			using var provider = services.BuildServiceProvider();

			provider.GetRequiredService<IStartupValidator>().Validate();

			var repository = provider.GetRequiredService<IDataverseRepository<TestTable>>();
			var keyedRepository = provider.GetRequiredKeyedService<IDataverseRepository<TestTable>>("custom");
			Assert.True(repository.IsNextLinkFor("https://default.crm4.dynamics.com/api/data/v9.2/accounts?$skiptoken=x"));
			Assert.True(keyedRepository.IsNextLinkFor("https://fb.crm4.dynamics.com/api/data/v9.2/accounts?$skiptoken=x"));
			Assert.False(keyedRepository.IsNextLinkFor("https://default.crm4.dynamics.com/api/data/v9.2/accounts?$skiptoken=x"));
			Assert.Same(keyedRepository, provider.GetRequiredKeyedService<IDataverseRepository<TestTable>>("custom"));
			Assert.Single(provider.GetKeyedServices<IDataverseRepository<TestTable>>("custom"));
			Assert.NotNull(provider.GetRequiredService<IDataverseBatchService>());
			Assert.NotNull(provider.GetRequiredKeyedService<IDataverseBatchService>("custom"));
			Assert.True(provider.GetRequiredKeyedService<JsonSerializerOptions>("custom").WriteIndented);
			Assert.False(provider.GetRequiredService<JsonSerializerOptions>().WriteIndented);
			Assert.Same(JsonNamingPolicy.CamelCase, provider.GetRequiredService<JsonSerializerOptions>().PropertyNamingPolicy);
			Assert.Null(provider.GetRequiredKeyedService<JsonSerializerOptions>("custom").PropertyNamingPolicy);
		}

		[Theory]
		[InlineData(null, "Dataverse:BaseUrl is required.")]
		[InlineData(" ", "Dataverse:BaseUrl is required.")]
		[InlineData("not-a-url", "Dataverse:BaseUrl must be an absolute HTTP or HTTPS URL.")]
		[InlineData("ftp://primary.example.com", "Dataverse:BaseUrl must be an absolute HTTP or HTTPS URL.")]
		public void Invalid_Unkeyed_BaseUrl_Fails_Startup_Validation(string? baseUrl, string expectedFailure)
		{
			using var configuration = new ConfigurationManager();
			configuration["Dataverse:BaseUrl"] = baseUrl;
			var services = new ServiceCollection();
			services.AddDataverseClient(configuration);
			using var provider = services.BuildServiceProvider();

			var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

			Assert.Equal(string.Empty, error.OptionsName);
			Assert.Contains(expectedFailure, error.Failures);
		}

		[Theory]
		[InlineData(null)]
		[InlineData(" ")]
		[InlineData("not-a-url")]
		[InlineData("ftp://fb.example.com")]
		public void Invalid_Keyed_BaseUrl_Fails_Startup_Validation(string? baseUrl)
		{
			using var configuration = new ConfigurationManager();
			configuration["FB:Dataverse:BaseUrl"] = baseUrl;
			var services = new ServiceCollection();
			services.AddSingleton<IConfiguration>(configuration);
			services.AddKeyedDataverseClient("FB");
			using var provider = services.BuildServiceProvider();

			var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

			Assert.Equal("FB", error.OptionsName);
			Assert.Contains("FB:Dataverse:BaseUrl", error.Message);
		}

		[Fact]
		public void Duplicate_Client_Key_Is_Rejected_Without_Overwriting_Configuration()
		{
			var services = new ServiceCollection();
			services.AddKeyedDataverseClient("FB");

			Assert.Throws<ArgumentException>(() => services.AddKeyedDataverseClient("FB", "Other:Dataverse"));
		}

		[Fact]
		public void Keyed_Repository_Does_Not_Fall_Back_To_Unkeyed_Client()
		{
			var services = new ServiceCollection();
			services.AddSingleton(Substitute.For<IDataverseHttpClient>());
			services.AddSingleton(new JsonSerializerOptions());
			services.AddKeyedDataverseRepository<TestTable>("missing");
			using var provider = services.BuildServiceProvider();

			Assert.Throws<InvalidOperationException>(() => provider.GetRequiredKeyedService<IDataverseRepository<TestTable>>("missing"));
		}

		[Fact]
		public async Task Keyed_Pagers_Use_Matching_Repositories_And_Reject_Tokens_From_Another_Key()
		{
			const string nextLink = "https://shared.crm4.dynamics.com/api/data/v9.2/accounts?$skiptoken=x";
			var services = new ServiceCollection();
			services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
			var fbRepository = CreatePagedRepository(nextLink, "FB");
			var akRepository = CreatePagedRepository(nextLink, "AK");
			services.AddKeyedSingleton<IDataverseRepository<TestTable>>("FB", fbRepository);
			services.AddKeyedSingleton<IDataverseRepository<TestTable>>("AK", akRepository);
			services.AddKeyedDataverseContinuationTokens<TestTable>("FB", options => options.Lifetime = TimeSpan.FromMinutes(1));
			services.AddKeyedDataverseContinuationTokens<TestTable>("AK", options => options.Lifetime = TimeSpan.FromMinutes(2));
			using var provider = services.BuildServiceProvider();
			var fbPager = provider.GetRequiredKeyedService<IDataversePager<TestTable>>("FB");
			var akPager = provider.GetRequiredKeyedService<IDataversePager<TestTable>>("AK");
			var query = new DataverseQueryBuilder().Select("name");

			var fbPage = await fbPager.GetPageAsync(query, null);
			var akPage = await akPager.GetPageAsync(query, null);
			Assert.NotNull(fbPage);
			Assert.NotNull(akPage);
			Assert.Equal("FB", Assert.Single(fbPage.Items).Name);
			Assert.Equal("AK", Assert.Single(akPage.Items).Name);
			Assert.NotNull(fbPage.ContinuationToken);
			Assert.Null(await akPager.GetPageAsync(query, fbPage.ContinuationToken));
			await akRepository.DidNotReceiveWithAnyArgs().GetNextPageAsync(default!);
			Assert.NotNull(await fbPager.GetPageAsync(query, fbPage.ContinuationToken));
			await fbRepository.Received(1).GetNextPageAsync(nextLink, null, Arg.Any<CancellationToken>());
			var options = provider.GetRequiredService<IOptionsMonitor<DataverseContinuationTokenOptions>>();
			Assert.Equal(TimeSpan.FromMinutes(1), options.Get("FB").Lifetime);
			Assert.Equal(TimeSpan.FromMinutes(2), options.Get("AK").Lifetime);
		}

		[Theory]
		[InlineData(null)]
		[InlineData("")]
		[InlineData(" ")]
		public void Keyed_Registrations_Reject_Empty_Keys(string? key)
		{
			var services = new ServiceCollection();

			Assert.ThrowsAny<ArgumentException>(() => services.AddKeyedDataverseClient(key!));
			Assert.ThrowsAny<ArgumentException>(() => services.AddKeyedDataverseRepository<TestTable>(key!));
			Assert.ThrowsAny<ArgumentException>(() => services.AddKeyedDataverseContinuationTokens<TestTable>(key!));
		}

		private static ConfigurationManager CreateConfiguration()
		{
			var configuration = new ConfigurationManager();
			configuration["Dataverse:BaseUrl"] = "https://default.crm4.dynamics.com";
			configuration["FB:Dataverse:BaseUrl"] = "https://fb.crm4.dynamics.com";
			configuration["AK:Dataverse:BaseUrl"] = "https://ak.crm4.dynamics.com";
			return configuration;
		}

		private static IAzureTokenProvider CreateTokenProvider(string token)
		{
			var provider = Substitute.For<IAzureTokenProvider>();
			provider.GetTokenAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new ValueTask<string>(token));
			return provider;
		}

		private static IDataverseRepository<TestTable> CreatePagedRepository(string nextLink, string name)
		{
			var repository = Substitute.For<IDataverseRepository<TestTable>>();
			repository.GetPageAsync(Arg.Any<DataverseQueryBuilder>(), Arg.Any<DataverseReadOptions?>(), Arg.Any<CancellationToken>())
				.Returns(new DataversePage<TestTable>([new TestTable { Name = name }], nextLink));
			repository.IsNextLinkFor(nextLink).Returns(true);
			repository.GetNextPageAsync(nextLink, Arg.Any<DataverseReadOptions?>(), Arg.Any<CancellationToken>())
				.Returns(new DataversePage<TestTable>([], null));
			return repository;
		}

		public sealed class KeyedConsumer(
			[FromKeyedServices("FB")] IDataverseRepository<TestTable> repository,
			[FromKeyedServices("FB")] IDataverseBatchService batch)
		{
			public IDataverseRepository<TestTable> Repository { get; } = repository;
			public IDataverseBatchService Batch { get; } = batch;
		}

		[DataverseSetName("accounts")]
		public class TestTable : DataverseTable
		{
			public override Guid? Id { get; set; }
			public string? Name { get; set; }
		}

		private sealed record CapturedRequest(Uri Uri, string? Authorization, string Body);

		private sealed class CaptureHandler : HttpMessageHandler
		{
			public List<CapturedRequest> Requests { get; } = [];

			protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			{
				Requests.Add(new CapturedRequest(
					request.RequestUri!,
					request.Headers.Authorization?.ToString(),
					request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
				return new HttpResponseMessage(HttpStatusCode.NoContent) { Content = new StringContent("") };
			}
		}
	}
}
