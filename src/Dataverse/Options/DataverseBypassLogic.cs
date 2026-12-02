namespace Mavrix.Common.Dataverse.Options
{
	/// <summary>
	/// Custom Dataverse business logic that can be bypassed for a write request.
	/// </summary>
	[Flags]
	public enum DataverseBypassLogic
	{
		/// <summary>
		/// Do not bypass custom business logic.
		/// </summary>
		None = 0,

		/// <summary>
		/// Bypass synchronous custom business logic.
		/// </summary>
		CustomSync = 1,

		/// <summary>
		/// Bypass asynchronous custom business logic.
		/// </summary>
		CustomAsync = 2
	}
}
