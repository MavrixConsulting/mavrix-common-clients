namespace Mavrix.Common.Dataverse.DTO
{
	/// <summary>
	/// Represents a single page of records returned by Dataverse.
	/// </summary>
	/// <remarks>
	/// <see cref="NextLink"/> is the raw Dataverse <c>@odata.nextLink</c>. It contains the entity set, query and paging cookie,
	/// so protect it before handing it to external consumers.
	/// </remarks>
	/// <typeparam name="T">Type of the records on the page.</typeparam>
	/// <param name="Items">Records on this page.</param>
	/// <param name="NextLink">Absolute link to the next page, or <see langword="null"/> when this is the last page.</param>
	public sealed record DataversePage<T>(IReadOnlyList<T> Items, string? NextLink)
	{
		/// <summary>
		/// Gets a value indicating whether more pages are available.
		/// </summary>
		public bool HasMore => !string.IsNullOrEmpty(NextLink);
	}
}
