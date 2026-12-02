namespace Mavrix.Common.Dataverse.Options
{
	/// <summary>
	/// Options that control how Dataverse read requests are sent.
	/// </summary>
	public sealed record DataverseReadOptions : DataverseRequestOptions
	{
		/// <summary>
		/// Gets the annotation names to include in the response, or <c>*</c> for all annotations.
		/// </summary>
		public string? IncludeAnnotations { get; init; }

		/// <summary>
		/// Gets the maximum number of rows requested per page.
		/// </summary>
		public int? MaxPageSize { get; init; }

		/// <summary>
		/// Gets a value indicating whether to request strong consistency for elastic table reads.
		/// </summary>
		public bool StrongConsistency { get; init; }

		internal KeyValuePair<string, string>[] GetHeaders()
		{
			if (MaxPageSize is <= 0 or > 5000)
			{
				throw new ArgumentOutOfRangeException(nameof(MaxPageSize), "Maximum page size must be between 1 and 5000.");
			}

			var preferValues = new List<string>();
			if (IncludeAnnotations is not null)
			{
				ArgumentException.ThrowIfNullOrWhiteSpace(IncludeAnnotations);
				preferValues.Add($"odata.include-annotations=\"{IncludeAnnotations.Replace("\"", "\\\"", StringComparison.Ordinal)}\"");
			}

			if (MaxPageSize is int maxPageSize)
			{
				preferValues.Add($"odata.maxpagesize={maxPageSize}");
			}

			IEnumerable<KeyValuePair<string, string>>? typedHeaders = preferValues.Count > 0
				? [new KeyValuePair<string, string>("Prefer", string.Join(", ", preferValues))]
				: null;

			if (StrongConsistency)
			{
				typedHeaders = (typedHeaders ?? []).Append(new KeyValuePair<string, string>("Consistency", "Strong"));
			}

			return ToHeaders(typedHeaders);
		}
	}
}
