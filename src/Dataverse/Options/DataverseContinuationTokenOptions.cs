namespace Mavrix.Common.Dataverse.Options
{
	/// <summary>
	/// Options for protected Dataverse continuation tokens.
	/// </summary>
	public sealed class DataverseContinuationTokenOptions
	{
		/// <summary>
		/// Gets or sets how long a continuation token stays valid after it is issued. Defaults to 5 minutes.
		/// </summary>
		public TimeSpan Lifetime { get; set; } = TimeSpan.FromMinutes(5);
	}
}
