using Mavrix.Common.Dataverse.AuthenticationTokenProvider;
using Mavrix.Common.Dataverse.Batch;
using Mavrix.Common.Dataverse.Clients;
using Mavrix.Common.Dataverse.DTO;
using Mavrix.Common.Dataverse.Options;
using Mavrix.Common.Dataverse.Paging;
using Mavrix.Common.Dataverse.Repositories;
using Mavrix.Common.Dataverse.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using System.Text.Json;

namespace Mavrix.Common.Dataverse
{
	/// <summary>
	/// Extension methods for registering Dataverse clients, repositories, and related services.
	/// </summary>
	public static class ServiceCollectionExtensions
	{
		/// <summary>
		/// Registers the Dataverse HTTP client, token provider, serializer options, and retry policy.
		/// </summary>
		/// <remarks><c>Dataverse:BaseUrl</c> must be an absolute HTTP or HTTPS URL and is validated at host startup.</remarks>
		/// <param name="services">The service collection to add registrations to.</param>
		/// <param name="configuration">Configuration source containing Dataverse settings.</param>
		/// <param name="configureSerializer">Optional callback to customize serializer options.</param>
		/// <param name="useManagedIdentity">Whether to register the managed identity token provider.</param>
		/// <returns>The service collection for chaining.</returns>
		public static IServiceCollection AddDataverseClient(
			this IServiceCollection services, 
			ConfigurationManager configuration, 
			Action<JsonSerializerOptions>? configureSerializer = null,
			bool useManagedIdentity = true)
		{
			services.AddMemoryCache();

			if (useManagedIdentity)
			{
				services.TryAdd(ServiceDescriptor.Singleton<IAzureTokenProvider, ManagedIdentityTokenProvider>());
			}
			
			var section = configuration.GetSection(DataverseOptions.SectionName);
			ValidateDataverseOptionsOnStart(services.AddOptions<DataverseOptions>().Bind(section), section.Path);

			services.AddSingleton(sp =>
			{
				var configurators = sp.GetServices<IDataverseJsonSerializerOptionsConfigurator>();
				return DataverseJsonSerializerOptionsFactory.Create(configureSerializer, configurators);
			});

			services.AddHttpClient<IDataverseHttpClient, DataverseHttpClient>()
				.AddTooManyRequestRetryHandler();

			services.TryAddSingleton<IDataverseBatchService, DataverseBatchService>();

			return services;
		}

		/// <summary>
		/// Registers a keyed Dataverse HTTP client, batch service, and serializer options for one environment.
		/// </summary>
		/// <remarks>
		/// Requires <see cref="IConfiguration"/> in DI. Options are validated at host startup.
		/// A keyed token provider is used when registered; otherwise the shared token provider is used.
		/// Does not register an unkeyed client or batch service.
		/// </remarks>
		/// <param name="services">The service collection to add registrations to.</param>
		/// <param name="serviceKey">Non-empty key identifying the Dataverse environment.</param>
		/// <param name="configurationSectionPath">Configuration section path. Defaults to <c>{serviceKey}:Dataverse</c>.</param>
		/// <param name="configureSerializer">Optional callback to customize this environment's serializer options.</param>
		/// <param name="useManagedIdentity">Whether to register the shared managed identity token provider.</param>
		/// <returns>The service collection for chaining.</returns>
		public static IServiceCollection AddKeyedDataverseClient(
			this IServiceCollection services,
			string serviceKey,
			string? configurationSectionPath = null,
			Action<JsonSerializerOptions>? configureSerializer = null,
			bool useManagedIdentity = true)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
			var sectionPath = configurationSectionPath ?? $"{serviceKey}:{DataverseOptions.SectionName}";
			ArgumentException.ThrowIfNullOrWhiteSpace(sectionPath);

			if (services.Any(descriptor => descriptor.ServiceType == typeof(IDataverseHttpClient)
				&& descriptor.IsKeyedService && Equals(descriptor.ServiceKey, serviceKey)))
			{
				throw new ArgumentException($"A Dataverse client is already registered for key '{serviceKey}'.", nameof(serviceKey));
			}

			services.AddMemoryCache();
			if (useManagedIdentity)
			{
				services.TryAddSingleton<IAzureTokenProvider, ManagedIdentityTokenProvider>();
			}

			ValidateDataverseOptionsOnStart(
				services.AddOptions<DataverseOptions>(serviceKey).BindConfiguration(sectionPath), sectionPath);

			services.TryAddKeyedSingleton<JsonSerializerOptions>(serviceKey, (sp, _) =>
				DataverseJsonSerializerOptionsFactory.Create(
					configureSerializer, sp.GetServices<IDataverseJsonSerializerOptionsConfigurator>()));

			var httpClientName = $"Dataverse:{serviceKey}";
			services.AddHttpClient(httpClientName)
				.AddTooManyRequestRetryHandler();

			services.AddKeyedTransient<IDataverseHttpClient>(serviceKey, (sp, _) =>
				new DataverseHttpClient(
					sp.GetRequiredService<ILogger<DataverseHttpClient>>(),
					sp.GetRequiredService<IHttpClientFactory>().CreateClient(httpClientName),
					Microsoft.Extensions.Options.Options.Create(sp.GetRequiredService<IOptionsMonitor<DataverseOptions>>().Get(serviceKey)),
					sp.GetKeyedService<IAzureTokenProvider>(serviceKey) ?? sp.GetRequiredService<IAzureTokenProvider>()));

			services.TryAddKeyedSingleton<IDataverseBatchService>(serviceKey, (sp, _) =>
				new DataverseBatchService(
					sp.GetRequiredKeyedService<IDataverseHttpClient>(serviceKey),
					sp.GetRequiredKeyedService<JsonSerializerOptions>(serviceKey)));

			return services;
		}

		private static void ValidateDataverseOptionsOnStart(OptionsBuilder<DataverseOptions> builder, string sectionPath)
		{
			builder
				.Validate(options => !string.IsNullOrWhiteSpace(options.BaseUrl), $"{sectionPath}:BaseUrl is required.")
				.Validate(options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri)
					&& (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp),
					$"{sectionPath}:BaseUrl must be an absolute HTTP or HTTPS URL.")
				.ValidateOnStart();
		}

		/// <summary>
		/// Adds default logging filters for Dataverse HTTP client noise reduction.
		/// </summary>
		/// <param name="builder">The logging builder to configure.</param>
		/// <returns>The logging builder for chaining.</returns>
		public static ILoggingBuilder AddDataverseDefaultLoggingSettings(this ILoggingBuilder builder)
		{
			builder.AddFilter("System.Net.Http.HttpClient.IDataverseHttpClient.LogicalHandler", LogLevel.Warning);
			builder.AddFilter("System.Net.Http.HttpClient.IDataverseHttpClient.ClientHandler", LogLevel.Warning);
			return builder;
		}

		/// <summary>
		/// Adds a retry handler for HTTP 429 (Too Many Requests) responses to the Dataverse client.
		/// </summary>
		/// <param name="builder">The HTTP client builder.</param>
		/// <returns>The resilience pipeline builder for further configuration.</returns>
		public static IHttpResiliencePipelineBuilder AddTooManyRequestRetryHandler(this IHttpClientBuilder builder)
		{
			return builder.AddResilienceHandler("default", static configure =>
			{
				configure.AddRetry(new Polly.Retry.RetryStrategyOptions<HttpResponseMessage>()
				{
					Delay = TimeSpan.FromSeconds(2),
					BackoffType = DelayBackoffType.Exponential,
					MaxRetryAttempts = 3,
					UseJitter = true,
					ShouldHandle = (response) => ValueTask.FromResult(response.Outcome.Result?.StatusCode == System.Net.HttpStatusCode.TooManyRequests),
					DelayGenerator = (response) => ValueTask.FromResult(response.Outcome.Result?.Headers?.RetryAfter?.Delta)
				});
			});
		}

		/// <summary>
		/// Registers a Dataverse repository for the specified entity type.
		/// </summary>
		/// <typeparam name="T">The DTO type representing the Dataverse set.</typeparam>
		/// <param name="services">The service collection to add registrations to.</param>
		/// <returns>The service collection for chaining.</returns>
		public static IServiceCollection AddDataverseRepository<T>(this IServiceCollection services) where T : DataverseTable
		{
			services.TryAdd(new ServiceDescriptor(typeof(IDataverseRepository<T>), sp =>
			{
				var client = sp.GetRequiredService<IDataverseHttpClient>();
				var options = sp.GetRequiredService<JsonSerializerOptions>();
				return new DataverseRepository<T>(client, options);
			}, ServiceLifetime.Singleton));
			return services;
		}

		/// <summary>
		/// Registers a singleton repository using the client and serializer options registered with the same key.
		/// </summary>
		/// <typeparam name="T">The DTO type representing the Dataverse set.</typeparam>
		/// <param name="services">The service collection to add registrations to.</param>
		/// <param name="serviceKey">Key passed to <see cref="AddKeyedDataverseClient"/>.</param>
		/// <returns>The service collection for chaining.</returns>
		public static IServiceCollection AddKeyedDataverseRepository<T>(this IServiceCollection services, string serviceKey)
			where T : DataverseTable
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
			services.TryAddKeyedSingleton<IDataverseRepository<T>>(serviceKey, (sp, _) =>
				new DataverseRepository<T>(
					sp.GetRequiredKeyedService<IDataverseHttpClient>(serviceKey),
					sp.GetRequiredKeyedService<JsonSerializerOptions>(serviceKey)));
			return services;
		}

		/// <summary>
		/// Registers <see cref="IDataverseContinuationTokenProtector"/> and <see cref="IDataversePager{T}"/> for every table with a registered repository.
		/// </summary>
		/// <remarks>
		/// Calls <c>services.AddDataProtection()</c>, which is safe to combine with the host's own Data Protection setup.
		/// When the application runs on more than one instance, configure a shared key ring and application name in the host so
		/// every instance accepts the same tokens.
		/// </remarks>
		/// <param name="services">The service collection to add registrations to.</param>
		/// <param name="configure">Optional callback to configure token options such as lifetime.</param>
		/// <returns>The service collection for chaining.</returns>
		public static IServiceCollection AddDataverseContinuationTokens(this IServiceCollection services, Action<DataverseContinuationTokenOptions>? configure = null)
		{
			var optionsBuilder = services.AddOptions<DataverseContinuationTokenOptions>();
			if (configure is not null)
			{
				optionsBuilder.Configure(configure);
			}
			optionsBuilder.Validate(options => options.Lifetime > TimeSpan.Zero, "Continuation token lifetime must be positive.");

			services.AddDataProtection();
			services.TryAddSingleton<IDataverseContinuationTokenProtector, DataverseContinuationTokenProtector>();
			services.TryAdd(ServiceDescriptor.Singleton(typeof(IDataversePager<>), typeof(DataversePager<>)));

			return services;
		}

		/// <summary>
		/// Registers a keyed pager for a table and a continuation token protector isolated to this service key.
		/// </summary>
		/// <remarks>
		/// Requires a repository registered with the same key. Token lifetime options are named by service key
		/// and shared by all pagers with that key. Data Protection key-ring configuration is shared with the host.
		/// </remarks>
		/// <typeparam name="T">The DTO type representing the Dataverse set.</typeparam>
		/// <param name="services">The service collection to add registrations to.</param>
		/// <param name="serviceKey">Key passed to <see cref="AddKeyedDataverseRepository{T}"/>.</param>
		/// <param name="configure">Optional callback to configure token options for this key, such as lifetime.</param>
		/// <returns>The service collection for chaining.</returns>
		public static IServiceCollection AddKeyedDataverseContinuationTokens<T>(
			this IServiceCollection services,
			string serviceKey,
			Action<DataverseContinuationTokenOptions>? configure = null)
			where T : DataverseTable
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
			var optionsBuilder = services.AddOptions<DataverseContinuationTokenOptions>(serviceKey);
			if (configure is not null)
			{
				optionsBuilder.Configure(configure);
			}
			optionsBuilder.Validate(options => options.Lifetime > TimeSpan.Zero, "Continuation token lifetime must be positive.");

			services.AddDataProtection();
			services.TryAddKeyedSingleton<IDataverseContinuationTokenProtector>(serviceKey, (sp, _) =>
				new DataverseContinuationTokenProtector(
					sp.GetRequiredService<IDataProtectionProvider>().CreateProtector("Mavrix.Common.Dataverse.Keyed", serviceKey),
					Microsoft.Extensions.Options.Options.Create(
						sp.GetRequiredService<IOptionsMonitor<DataverseContinuationTokenOptions>>().Get(serviceKey))));
			services.TryAddKeyedSingleton<IDataversePager<T>>(serviceKey, (sp, _) =>
				new DataversePager<T>(
					sp.GetRequiredKeyedService<IDataverseRepository<T>>(serviceKey),
					sp.GetRequiredKeyedService<IDataverseContinuationTokenProtector>(serviceKey)));
			return services;
		}

		/// <summary>
		/// Registers a JSON serializer options configurator for Dataverse serialization.
		/// </summary>
		/// <param name="services">The service collection to add registrations to.</param>
		/// <param name="configurator">Configurator instance to apply.</param>
		/// <returns>The service collection for chaining.</returns>
		public static IServiceCollection AddDataverseJsonSerializerConfigurator(this IServiceCollection services, IDataverseJsonSerializerOptionsConfigurator configurator)
		{
			services.AddSingleton(configurator);
			return services;
		}
	}
}
