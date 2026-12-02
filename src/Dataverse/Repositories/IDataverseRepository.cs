using Mavrix.Common.Dataverse.DTO;
using Mavrix.Common.Dataverse.Options;
using Mavrix.Common.Dataverse.QueryBuilder;

namespace Mavrix.Common.Dataverse.Repositories
{
	/// <summary>
	/// Defines CRUD and relationship operations for Dataverse entity sets.
	/// </summary>
	public interface IDataverseRepository<T> where T : DataverseTable
	{
		/// <summary>
		/// Creates a relationship between the source record and a target record in another set.
		/// </summary>
		/// <param name="sourceKey">Primary key of the source record.</param>
		/// <param name="relationshipName">Relationship logical name to traverse.</param>
		/// <param name="targetSetName">Target set logical name.</param>
		/// <param name="targetKey">Primary key of the target record.</param>
		/// <param name="options">Optional Dataverse write request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		ValueTask AssociateLinkEntityAsync(Guid sourceKey, string relationshipName, string targetSetName, Guid targetKey, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Creates a Dataverse record of type <typeparamref name="T"/>.
		/// </summary>
		/// <param name="record">Record payload to persist.</param>
		/// <param name="options">Optional Dataverse write request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		/// <returns>The identifier of the newly created record, when returned by Dataverse.</returns>
		ValueTask<Guid?> CreateAsync(T record, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Deletes a record from the Dataverse set.
		/// </summary>
		/// <param name="key">Primary key of the record to remove.</param>
		/// <param name="options">Optional Dataverse write request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		ValueTask DeleteAsync(Guid key, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Deletes a record from the Dataverse set.
		/// </summary>
		/// <param name="key">Dataverse key expression identifying the record to remove.</param>
		/// <param name="options">Optional Dataverse write request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		ValueTask DeleteAsync(DataverseKey key, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Removes the relationship between the source record and the specified target record.
		/// </summary>
		/// <param name="sourceKey">Primary key of the source record.</param>
		/// <param name="relationshipName">Relationship logical name.</param>
		/// <param name="targetKey">Primary key of the target record.</param>
		/// <param name="options">Optional Dataverse write request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		ValueTask DisassociateLinkEntityAsync(Guid sourceKey, string relationshipName, Guid targetKey, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Retrieves a single record by key using the provided query builder.
		/// </summary>
		/// <param name="key">Primary key identifying the record.</param>
		/// <param name="queryBuilder">Optional builder describing select and expand options.</param>
		/// <param name="options">Optional Dataverse read request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		/// <returns>The matching record or <c>null</c> when not found.</returns>
		ValueTask<T?> GetAsync(Guid key, DataverseQueryBuilder? queryBuilder = null, DataverseReadOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Retrieves a single record by key using the provided query builder.
		/// </summary>
		/// <param name="key">Dataverse key expression identifying the record.</param>
		/// <param name="queryBuilder">Optional builder describing select and expand options.</param>
		/// <param name="options">Optional Dataverse read request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		/// <returns>The matching record or <c>null</c> when not found.</returns>
		ValueTask<T?> GetAsync(DataverseKey key, DataverseQueryBuilder? queryBuilder = null, DataverseReadOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Streams records that satisfy the provided query definition.
		/// </summary>
		/// <param name="queryBuilder">Builder describing filters, selects, and pagination.</param>
		/// <param name="options">Optional Dataverse read request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		/// <returns>An async enumerable yielding each retrieved record.</returns>
		IAsyncEnumerable<T> GetListAsync(DataverseQueryBuilder queryBuilder, DataverseReadOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Retrieves the first page of records that satisfy the provided query definition, without following <c>@odata.nextLink</c>.
		/// </summary>
		/// <param name="queryBuilder">Builder describing filters, selects, and ordering.</param>
		/// <param name="options">Optional Dataverse read request options. Use <see cref="DataverseReadOptions.MaxPageSize"/> to control the page size.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		/// <returns>The records on the page and the link to the next page, if any.</returns>
		ValueTask<DataversePage<T>> GetPageAsync(DataverseQueryBuilder queryBuilder, DataverseReadOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Retrieves the page a <see cref="DataversePage{T}.NextLink"/> from a previous page points to, without following further links.
		/// </summary>
		/// <param name="nextLink">Absolute next link returned by a previous page of this repository.</param>
		/// <param name="options">Optional Dataverse read request options. Pass the same options as for the first page so page size and annotations stay consistent.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		/// <returns>The records on the page and the link to the next page, if any.</returns>
		/// <exception cref="ArgumentException">The link does not point to the entity set of <typeparamref name="T"/> in this Dataverse environment.</exception>
		ValueTask<DataversePage<T>> GetNextPageAsync(string nextLink, DataverseReadOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Determines whether <paramref name="nextLink"/> is a query on the entity set of <typeparamref name="T"/> in this Dataverse environment.
		/// </summary>
		/// <param name="nextLink">Absolute next link to validate.</param>
		/// <returns><see langword="true"/> when <see cref="GetNextPageAsync"/> accepts the link; otherwise <see langword="false"/>.</returns>
		bool IsNextLinkFor(string nextLink);
		/// <summary>
		/// Downloads the contents and metadata of a file column on the specified record.
		/// </summary>
		/// <param name="key">Primary key of the record containing the file.</param>
		/// <param name="columnName">Logical name of the file column.</param>
		/// <param name="options">Optional Dataverse read request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		/// <returns>The downloaded file, or <c>null</c> when the record or file does not exist. Dispose the result to release the underlying connection.</returns>
		ValueTask<DataverseFile?> DownloadFileAsync(Guid key, string columnName, DataverseReadOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Downloads the contents and metadata of a file column on the specified record.
		/// </summary>
		/// <param name="key">Dataverse key expression identifying the record containing the file.</param>
		/// <param name="columnName">Logical name of the file column.</param>
		/// <param name="options">Optional Dataverse read request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		/// <returns>The downloaded file, or <c>null</c> when the record or file does not exist. Dispose the result to release the underlying connection.</returns>
		ValueTask<DataverseFile?> DownloadFileAsync(DataverseKey key, string columnName, DataverseReadOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Updates an existing record identified by the supplied key.
		/// </summary>
		/// <param name="key">Primary key of the record to update.</param>
		/// <param name="record">Payload containing the updated fields.</param>
		/// <param name="options">Optional Dataverse write request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		ValueTask UpdateAsync(Guid key, T record, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Updates an existing record identified by the supplied key.
		/// </summary>
		/// <param name="key">Dataverse key expression of the record to update.</param>
		/// <param name="record">Payload containing the updated fields.</param>
		/// <param name="options">Optional Dataverse write request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		ValueTask UpdateAsync(DataverseKey key, T record, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Upserts a record, creating or updating it based on the provided key.
		/// </summary>
		/// <param name="key">Primary key used for the upsert target.</param>
		/// <param name="record">Payload to create or update.</param>
		/// <param name="options">Optional Dataverse write request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		ValueTask UpsertAsync(Guid key, T record, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Upserts a record, creating or updating it based on the provided key.
		/// </summary>
		/// <param name="key">Dataverse key expression used for the upsert target.</param>
		/// <param name="record">Payload to create or update.</param>
		/// <param name="options">Optional Dataverse write request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		ValueTask UpsertAsync(DataverseKey key, T record, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default);
		/// <summary>
		/// Removes the reference value from a lookup property on the specified record.
		/// </summary>
		/// <param name="key">Primary key of the record containing the reference.</param>
		/// <param name="propertyName">Lookup property name.</param>
		/// <param name="options">Optional Dataverse write request options.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		ValueTask RemoveReferenceValueAsync(Guid key, string propertyName, DataverseWriteOptions? options = null, CancellationToken cancellationToken = default);
	}
}
