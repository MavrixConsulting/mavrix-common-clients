namespace Mavrix.Common.Dataverse.DTO
{
	/// <summary>
	/// Represents a single page of records together with a protected token for the next page, safe to return to external consumers.
	/// </summary>
	/// <typeparam name="T">Type of the records on the page.</typeparam>
	/// <param name="Items">Records on this page.</param>
	/// <param name="ContinuationToken">Encrypted, time-limited token for the next page, or <see langword="null"/> when this is the last page.</param>
	public sealed record DataverseContinuationPage<T>(IReadOnlyList<T> Items, string? ContinuationToken)
	{
		/// <summary>
		/// Gets a value indicating whether more pages are available.
		/// </summary>
		public bool HasMore => ContinuationToken is not null;
	}
}
