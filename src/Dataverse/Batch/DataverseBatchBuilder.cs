using Mavrix.Common.Dataverse.DTO;
using Mavrix.Common.Dataverse.Options;
using System.Text.Json;

namespace Mavrix.Common.Dataverse.Batch
{
	/// <summary>
	/// Fluent builder for composing Dataverse batch operations and executing them as a change set.
	/// </summary>
	/// <example>
	/// <code>
	/// var result = await batchService
	///     .CreateChangeSet()
	///     .Update(new DataverseKey("emailaddress1", "ada@example.com"), new Contact(), contentId: 1)
	///     .Create(new Account(), contentId: 2)
	///     .ExecuteAsync(cancellationToken);
	/// </code>
	/// </example>
	public sealed class DataverseBatchBuilder : IDataverseChangeSet
	{
		private readonly IDataverseBatchService _batchService;
		private readonly JsonSerializerOptions _jsonSerializerOptions;
		private readonly List<DataverseBatchOperation> _operations = [];
		private readonly DataverseWriteOptions? _defaultOperationOptions;

		/// <summary>
		/// Creates a change set using the supplied executor and serializer configuration.
		/// </summary>
		/// <param name="batchService">Service used when the change set is executed.</param>
		/// <param name="jsonSerializerOptions">Serializer configuration for operation payloads.</param>
		/// <param name="defaultOperationOptions">Default options applied to each operation.</param>
		public DataverseBatchBuilder(
			IDataverseBatchService batchService,
			JsonSerializerOptions jsonSerializerOptions,
			DataverseWriteOptions? defaultOperationOptions = null)
		{
			ArgumentNullException.ThrowIfNull(batchService);
			ArgumentNullException.ThrowIfNull(jsonSerializerOptions);

			_batchService = batchService;
			_jsonSerializerOptions = jsonSerializerOptions;
			_defaultOperationOptions = defaultOperationOptions is null
				? null
				: defaultOperationOptions with
				{
					BypassStepIds = defaultOperationOptions.BypassStepIds?.ToArray(),
					AdditionalHeaders = defaultOperationOptions.AdditionalHeaders is null
						? null
						: new Dictionary<string, string>(defaultOperationOptions.AdditionalHeaders, StringComparer.OrdinalIgnoreCase)
				};
		}

		/// <summary>
		/// Gets operations currently added to the change set in insertion order.
		/// </summary>
		public IReadOnlyList<DataverseBatchOperation> Operations => _operations.AsReadOnly();

		/// <summary>
		/// Adds a create operation to the change set.
		/// </summary>
		public DataverseBatchBuilder Create<TTable>(
			TTable payload,
			int? contentId = null,
			DataverseWriteOptions? options = null)
			where TTable : DataverseTable
		{
			_operations.Add(DataverseBatchOperation.Create(payload, _jsonSerializerOptions, contentId, MergeOptions(options)));
			return this;
		}

		/// <summary>
		/// Adds an update operation to the change set.
		/// </summary>
		public DataverseBatchBuilder Update<TTable>(
			DataverseKey key,
			TTable payload,
			int? contentId = null,
			DataverseWriteOptions? options = null)
			where TTable : DataverseTable
		{
			_operations.Add(DataverseBatchOperation.Update(key, payload, _jsonSerializerOptions, contentId, MergeOptions(options)));
			return this;
		}

		/// <summary>
		/// Adds an upsert operation to the change set.
		/// </summary>
		public DataverseBatchBuilder Upsert<TTable>(
			DataverseKey key,
			TTable payload,
			int? contentId = null,
			DataverseWriteOptions? options = null)
			where TTable : DataverseTable
		{
			_operations.Add(DataverseBatchOperation.Upsert(key, payload, _jsonSerializerOptions, contentId, MergeOptions(options)));
			return this;
		}

		/// <summary>
		/// Adds a delete operation to the change set.
		/// </summary>
		public DataverseBatchBuilder Delete<TTable>(
			DataverseKey key,
			int? contentId = null,
			DataverseWriteOptions? options = null)
			where TTable : DataverseTable
		{
			_operations.Add(DataverseBatchOperation.Delete<TTable>(key, contentId, MergeOptions(options)));
			return this;
		}

		private DataverseWriteOptions? MergeOptions(DataverseWriteOptions? options)
		{
			return DataverseWriteOptions.Merge(_defaultOperationOptions, options);
		}

		/// <summary>
		/// Executes the built operations as a Dataverse atomic change set.
		/// </summary>
		public ValueTask<DataverseBatchResult> ExecuteAsync(CancellationToken cancellationToken = default)
		{
			return _batchService.ExecuteChangeSetAsync(_operations, cancellationToken);
		}

		IDataverseChangeSet IDataverseChangeSet.Create<TTable>(TTable payload, int? contentId, DataverseWriteOptions? options)
		{
			return Create(payload, contentId, options);
		}

		IDataverseChangeSet IDataverseChangeSet.Update<TTable>(DataverseKey key, TTable payload, int? contentId, DataverseWriteOptions? options)
		{
			return Update(key, payload, contentId, options);
		}

		IDataverseChangeSet IDataverseChangeSet.Upsert<TTable>(DataverseKey key, TTable payload, int? contentId, DataverseWriteOptions? options)
		{
			return Upsert(key, payload, contentId, options);
		}

		IDataverseChangeSet IDataverseChangeSet.Delete<TTable>(DataverseKey key, int? contentId, DataverseWriteOptions? options)
		{
			return Delete<TTable>(key, contentId, options);
		}
	}
}
