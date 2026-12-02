using Mavrix.Common.Dataverse.CustomAttributes;
using Mavrix.Common.Dataverse.DTO;
using Mavrix.Common.Dataverse.Options;
using Mavrix.Common.Dataverse.QueryBuilder;
using Mavrix.Common.Dataverse.Repositories;

namespace Mavrix.Common.Dataverse.Paging
{
	/// <summary>
	/// Retrieves Dataverse records one page at a time with protected continuation tokens that can be returned to external consumers.
	/// </summary>
	/// <typeparam name="T">The DTO type representing the Dataverse set.</typeparam>
	public interface IDataversePager<T> where T : DataverseTable
	{
		/// <summary>
		/// Retrieves the first page of <paramref name="queryBuilder"/> when <paramref name="continuationToken"/> is <see langword="null"/>,
		/// otherwise the page the token points to.
		/// </summary>
		/// <remarks>
		/// Tokens are bound to the entity set of <typeparamref name="T"/> and to the query built by <paramref name="queryBuilder"/>,
		/// so pass a builder that produces the same query for every page. A token issued for another table or query is rejected.
		/// </remarks>
		/// <param name="queryBuilder">Builder describing the first-page query.</param>
		/// <param name="continuationToken">Token from a previous page, or <see langword="null"/> for the first page.</param>
		/// <param name="options">Optional Dataverse read request options. Pass the same options for every page.</param>
		/// <param name="cancellationToken">Cancellation token for the request.</param>
		/// <returns>The page, or <see langword="null"/> when <paramref name="continuationToken"/> is malformed, changed, expired or issued for another query.</returns>
		ValueTask<DataverseContinuationPage<T>?> GetPageAsync(DataverseQueryBuilder queryBuilder, string? continuationToken, DataverseReadOptions? options = null, CancellationToken cancellationToken = default);
	}

	/// <summary>
	/// Default <see cref="IDataversePager{T}"/> built on <see cref="IDataverseRepository{T}"/> and <see cref="IDataverseContinuationTokenProtector"/>.
	/// </summary>
	/// <typeparam name="T">The DTO type representing the Dataverse set.</typeparam>
	/// <param name="repository">Repository used to read pages.</param>
	/// <param name="protector">Protector used to encrypt and validate continuation tokens.</param>
	public sealed class DataversePager<T>(IDataverseRepository<T> repository, IDataverseContinuationTokenProtector protector) : IDataversePager<T> where T : DataverseTable
	{
		private readonly string _setName = DataverseSetName.Get<T>();

		/// <inheritdoc />
		public async ValueTask<DataverseContinuationPage<T>?> GetPageAsync(DataverseQueryBuilder queryBuilder, string? continuationToken, DataverseReadOptions? options = null, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(queryBuilder);

			// The entity set name is the Data Protection purpose and the first-page query the sub-purpose,
			// so a token is only valid for this table and this exact query.
			var scope = queryBuilder.Build(_setName);

			DataversePage<T> page;
			if (continuationToken is null)
			{
				page = await repository.GetPageAsync(queryBuilder, options, cancellationToken);
			}
			else if (protector.TryUnprotect(_setName, scope, continuationToken, out var nextLink) && repository.IsNextLinkFor(nextLink))
			{
				page = await repository.GetNextPageAsync(nextLink, options, cancellationToken);
			}
			else
			{
				return null;
			}

			return new DataverseContinuationPage<T>(page.Items, page.HasMore ? protector.Protect(_setName, scope, page.NextLink!) : null);
		}
	}
}
