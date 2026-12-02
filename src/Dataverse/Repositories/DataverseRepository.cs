using Mavrix.Common.Dataverse.Clients;
using Mavrix.Common.Dataverse.CustomAttributes;
using Mavrix.Common.Dataverse.DTO;
using Mavrix.Common.Dataverse.Options;
using Mavrix.Common.Dataverse.QueryBuilder;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mavrix.Common.Dataverse.Repositories
{
	/// <summary>
	/// Provides CRUD and relationship operations for a Dataverse entity set specified by <typeparamref name="T"/>.
	/// </summary>
	public class DataverseRepository<T> : IDataverseRepository<T> where T : DataverseTable
	{
		private readonly IDataverseHttpClient _client;
		private readonly string _setName;
		private readonly JsonSerializerOptions _jsonSerializerOptions;

		/// <summary>
		/// Initializes a repository for the Dataverse set determined by the <see cref="DataverseSetNameAttribute"/> on <typeparamref name="T"/>.
		/// </summary>
		/// <param name="client">Dataverse HTTP client used to issue requests.</param>
		/// <param name="jsonSerializerOptions">Serializer options applied to outgoing payloads.</param>
		public DataverseRepository(IDataverseHttpClient client, JsonSerializerOptions jsonSerializerOptions)
		{
			_client = client;
			_jsonSerializerOptions = jsonSerializerOptions;
			_setName = DataverseSetName.Get<T>();
		}

		/// <inheritdoc />
		public async ValueTask<Guid?> CreateAsync(T record, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default)
		{
			var content = JsonContent.Create(record, options: _jsonSerializerOptions);
			return await _client.CreateAsync(_setName, content, options, cancellationToken);
		}

		/// <inheritdoc />
		public async ValueTask<T?> GetAsync(Guid key, DataverseQueryBuilder? queryBuilder = null, DataverseReadOptions? options = null, CancellationToken cancellationToken = default)
		{
			return await GetAsync((DataverseKey)key, queryBuilder, options, cancellationToken);
		}

		/// <inheritdoc />
		public async ValueTask<T?> GetAsync(DataverseKey key, DataverseQueryBuilder? queryBuilder = null, DataverseReadOptions? options = null, CancellationToken cancellationToken = default)
		{
			var uri = (queryBuilder ?? new DataverseQueryBuilder()).Build(_setName, key);
			return await _client.GetAsync<T>(uri, options, cancellationToken);
		}

		/// <inheritdoc />
		public async IAsyncEnumerable<T> GetListAsync(DataverseQueryBuilder queryBuilder, DataverseReadOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
		{
			var uri = queryBuilder.Build(_setName);
			await foreach (var item in _client.GetListAsync<T>(uri, options, cancellationToken))
			{
				yield return item;
			}
		}

		/// <inheritdoc />
		public async ValueTask<DataversePage<T>> GetPageAsync(DataverseQueryBuilder queryBuilder, DataverseReadOptions? options = null, CancellationToken cancellationToken = default)
		{
			var uri = queryBuilder.Build(_setName);
			return await _client.GetPageAsync<T>(uri, options, cancellationToken);
		}

		/// <inheritdoc />
		public async ValueTask<DataversePage<T>> GetNextPageAsync(string nextLink, DataverseReadOptions? options = null, CancellationToken cancellationToken = default)
		{
			if (!IsNextLinkFor(nextLink))
			{
				throw new ArgumentException($"The next link does not point to {_setName} in this Dataverse environment.", nameof(nextLink));
			}

			return await _client.GetNextPageAsync<T>(nextLink, options, cancellationToken);
		}

		/// <inheritdoc />
		public bool IsNextLinkFor(string nextLink)
		{
			if (string.IsNullOrWhiteSpace(nextLink) || !Uri.TryCreate(nextLink, UriKind.Absolute, out var candidate))
			{
				return false;
			}

			var setUri = new Uri($"{_client.ApiUrl}/{_setName}");

			return string.IsNullOrEmpty(candidate.UserInfo)
				&& string.IsNullOrEmpty(candidate.Fragment)
				&& Uri.Compare(candidate, setUri, UriComponents.SchemeAndServer, UriFormat.UriEscaped, StringComparison.OrdinalIgnoreCase) == 0
				&& string.Equals(candidate.AbsolutePath, setUri.AbsolutePath, StringComparison.OrdinalIgnoreCase);
		}

		/// <inheritdoc />
		public async ValueTask<DataverseFile?> DownloadFileAsync(Guid key, string columnName, DataverseReadOptions? options = null, CancellationToken cancellationToken = default)
		{
			return await DownloadFileAsync((DataverseKey)key, columnName, options, cancellationToken);
		}

		/// <inheritdoc />
		public async ValueTask<DataverseFile?> DownloadFileAsync(DataverseKey key, string columnName, DataverseReadOptions? options = null, CancellationToken cancellationToken = default)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(columnName);

			var uri = $"{_setName}({key.KeyExpression})/{columnName}/$value";
			return await _client.DownloadFileAsync(uri, options, cancellationToken);
		}

		/// <inheritdoc />
		public async ValueTask UpdateAsync(Guid key, T record, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default)
		{
			await UpdateAsync((DataverseKey)key, record, options, cancellationToken);
		}

		/// <inheritdoc />
		public async ValueTask UpdateAsync(DataverseKey key, T record, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default)
		{
			var content = JsonContent.Create(record, options: _jsonSerializerOptions);
			var uri = $"{_setName}({key.KeyExpression})";
			await _client.UpdateAsync(uri, content, options, cancellationToken);
		}

		/// <inheritdoc />
		public async ValueTask UpsertAsync(Guid key, T record, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default)
		{
			await UpsertAsync((DataverseKey)key, record, options, cancellationToken);
		}

		/// <inheritdoc />
		public async ValueTask UpsertAsync(DataverseKey key, T record, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default)
		{
			var content = JsonContent.Create(record, options: _jsonSerializerOptions);
			var uri = $"{_setName}({key.KeyExpression})";
			await _client.UpsertAsync(uri, content, options, cancellationToken);
		}

		/// <inheritdoc />
		public async ValueTask DeleteAsync(Guid key, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default)
		{
			await DeleteAsync((DataverseKey)key, options, cancellationToken);
		}

		/// <inheritdoc />
		public async ValueTask DeleteAsync(DataverseKey key, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default)
		{
			var uri = $"{_setName}({key.KeyExpression})";
			await _client.DeleteAsync(uri, options, cancellationToken);
		}

		/// <inheritdoc />
		public async ValueTask AssociateLinkEntityAsync(Guid sourceKey, string relationshipName, string targetSetName, Guid targetKey, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default)
		{
			var uri = $"{_setName}({sourceKey})/{relationshipName}/$ref";
			var linkUri = $"{_client.ApiUrl}/{targetSetName}({targetKey})";
			var linkEntity = new LinkEntity { EntityId = linkUri };
			var content = JsonContent.Create(linkEntity, options: _jsonSerializerOptions);
			await _client.CreateAsync(uri, content, options, cancellationToken);
		}

		/// <summary>
		/// Represents a Dataverse reference payload pointing to a related entity.
		/// </summary>
		public class LinkEntity
		{
			/// <summary>
			/// Gets or sets the absolute OData identifier of the linked entity.
			/// </summary>
			[JsonPropertyName("@odata.id")]
			public string? EntityId { get; set; }
		}

		/// <inheritdoc />
		public async ValueTask DisassociateLinkEntityAsync(Guid sourceKey, string relationshipName, Guid targetKey, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default)
		{
			var uri = $"{_setName}({sourceKey})/{relationshipName}({targetKey})/$ref";
			await _client.DeleteAsync(uri, options, cancellationToken);
		}

		/// <inheritdoc />
		public async ValueTask RemoveReferenceValueAsync(Guid key, string propertyName, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default)
		{
			var uri = $"{_setName}({key})/{propertyName}/$ref";
			await _client.DeleteAsync(uri, options, cancellationToken);
		}
	}
}
