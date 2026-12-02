using Mavrix.Common.Dataverse.Batch;
using Mavrix.Common.Dataverse.DTO;
using Mavrix.Common.Dataverse.Options;
using System.Text.Json;

namespace Mavrix.Common.Dataverse.Testing
{
	/// <summary>
	/// A typed call recorded before serialization. Payload and options retain the supplied object references.
	/// </summary>
	/// <param name="Method">HTTP method representing create, update, upsert or delete.</param>
	/// <param name="TableType">The generic table type supplied by the caller.</param>
	/// <param name="Key">Record key, or null for creates.</param>
	/// <param name="Payload">Original payload, or null for deletes.</param>
	/// <param name="ContentId">Explicit content-id, if supplied.</param>
	/// <param name="Options">Per-operation options before merging with defaults.</param>
	public sealed record RecordedDataverseOperation(
		HttpMethod Method,
		Type TableType,
		DataverseKey? Key,
		DataverseTable? Payload,
		int? ContentId,
		DataverseWriteOptions? Options);

	/// <summary>
	/// Records typed calls and uses the real batch builder for serialization and option merging, without HTTP.
	/// </summary>
	/// <remarks>
	/// This is not a Dataverse emulator. It does not validate server rules or simulate transactions.
	/// Payloads are retained by reference, just as in the real builder; avoid mutating them after adding operations.
	/// Use a new recorder for each change set returned by a mocked batch service.
	/// </remarks>
	public sealed class RecordingDataverseChangeSet : IDataverseChangeSet
	{
		private readonly DataverseBatchBuilder _builder;
		private readonly List<RecordedDataverseOperation> _recordedOperations = [];

		/// <summary>
		/// Creates a recorder using the same serializer options and defaults as the application.
		/// </summary>
		/// <param name="jsonSerializerOptions">Production serializer configuration; no test-only defaults are substituted.</param>
		/// <param name="defaultOptions">Default write options for this change set.</param>
		public RecordingDataverseChangeSet(JsonSerializerOptions jsonSerializerOptions, DataverseWriteOptions? defaultOptions = null)
		{
			ArgumentNullException.ThrowIfNull(jsonSerializerOptions);
			_builder = new DataverseBatchBuilder(new RecordingExecutor(this, jsonSerializerOptions), jsonSerializerOptions, defaultOptions);
		}

		/// <summary>
		/// Gets typed calls in insertion order, including operations not yet executed.
		/// </summary>
		public IReadOnlyList<RecordedDataverseOperation> RecordedOperations => _recordedOperations.AsReadOnly();

		/// <inheritdoc />
		public IReadOnlyList<DataverseBatchOperation> Operations => _builder.Operations;

		/// <summary>
		/// Gets the number of execution attempts, including canceled and failed attempts.
		/// </summary>
		public int ExecutionCount { get; private set; }

		/// <summary>
		/// Gets the cancellation token supplied to the last execution attempt.
		/// </summary>
		public CancellationToken LastCancellationToken { get; private set; }

		/// <summary>
		/// Gets or sets the result returned by execution when no handler is configured.
		/// No operation successes or generated IDs are synthesized.
		/// </summary>
		public DataverseBatchResult Result { get; set; } = new();

		/// <summary>
		/// Gets or sets an execution callback for simulating results or failures. Cancellation is checked first.
		/// </summary>
		public Func<CancellationToken, ValueTask<DataverseBatchResult>>? ExecuteHandler { get; set; }

		/// <summary>
		/// Gets original create payloads for the specified generic table type in insertion order.
		/// </summary>
		public IEnumerable<TTable> Creates<TTable>() where TTable : DataverseTable =>
			Payloads<TTable>(HttpMethod.Post);

		/// <summary>
		/// Gets original update payloads for the specified generic table type in insertion order.
		/// </summary>
		public IEnumerable<TTable> Updates<TTable>() where TTable : DataverseTable =>
			Payloads<TTable>(HttpMethod.Patch);

		/// <summary>
		/// Gets original upsert payloads for the specified generic table type in insertion order.
		/// </summary>
		public IEnumerable<TTable> Upserts<TTable>() where TTable : DataverseTable =>
			Payloads<TTable>(HttpMethod.Put);

		/// <inheritdoc />
		public IDataverseChangeSet Create<TTable>(TTable payload, int? contentId = null, DataverseWriteOptions? options = null)
			where TTable : DataverseTable
		{
			_builder.Create(payload, contentId, options);
			_recordedOperations.Add(new(HttpMethod.Post, typeof(TTable), null, payload, contentId, options));
			return this;
		}

		/// <inheritdoc />
		public IDataverseChangeSet Update<TTable>(DataverseKey key, TTable payload, int? contentId = null, DataverseWriteOptions? options = null)
			where TTable : DataverseTable
		{
			_builder.Update(key, payload, contentId, options);
			_recordedOperations.Add(new(HttpMethod.Patch, typeof(TTable), key, payload, contentId, options));
			return this;
		}

		/// <inheritdoc />
		public IDataverseChangeSet Upsert<TTable>(DataverseKey key, TTable payload, int? contentId = null, DataverseWriteOptions? options = null)
			where TTable : DataverseTable
		{
			_builder.Upsert(key, payload, contentId, options);
			_recordedOperations.Add(new(HttpMethod.Put, typeof(TTable), key, payload, contentId, options));
			return this;
		}

		/// <inheritdoc />
		public IDataverseChangeSet Delete<TTable>(DataverseKey key, int? contentId = null, DataverseWriteOptions? options = null)
			where TTable : DataverseTable
		{
			_builder.Delete<TTable>(key, contentId, options);
			_recordedOperations.Add(new(HttpMethod.Delete, typeof(TTable), key, null, contentId, options));
			return this;
		}

		/// <inheritdoc />
		public ValueTask<DataverseBatchResult> ExecuteAsync(CancellationToken cancellationToken = default)
		{
			return _builder.ExecuteAsync(cancellationToken);
		}

		private ValueTask<DataverseBatchResult> ExecuteRecordedAsync(CancellationToken cancellationToken)
		{
			ExecutionCount++;
			LastCancellationToken = cancellationToken;
			cancellationToken.ThrowIfCancellationRequested();
			if (Operations.Count == 0)
			{
				throw new ArgumentException("At least one operation is required to execute a change set.");
			}

			return ExecuteHandler is { } handler ? handler(cancellationToken) : ValueTask.FromResult(Result);
		}

		private IEnumerable<TTable> Payloads<TTable>(HttpMethod method) where TTable : DataverseTable =>
			_recordedOperations
				.Where(operation => operation.Method == method && operation.TableType == typeof(TTable))
				.Select(operation => (TTable)operation.Payload!);

		private sealed class RecordingExecutor(RecordingDataverseChangeSet owner, JsonSerializerOptions jsonSerializerOptions) : IDataverseBatchService
		{
			public IDataverseChangeSet CreateChangeSet(DataverseWriteOptions? defaultOptions = null) =>
				new DataverseBatchBuilder(this, jsonSerializerOptions, defaultOptions);

			public ValueTask<DataverseBatchResult> ExecuteChangeSetAsync(IReadOnlyList<DataverseBatchOperation> operations, CancellationToken cancellationToken = default) =>
				owner.ExecuteRecordedAsync(cancellationToken);
		}
	}
}
