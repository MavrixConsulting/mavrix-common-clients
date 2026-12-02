using Mavrix.Common.Dataverse.Options;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace Mavrix.Common.Dataverse.Paging
{
	/// <summary>
	/// Turns a Dataverse <c>@odata.nextLink</c> into an encrypted, tamper-proof and time-limited token that can be handed to
	/// external consumers, and back.
	/// </summary>
	public interface IDataverseContinuationTokenProtector
	{
		/// <summary>
		/// Protects <paramref name="nextLink"/> so it can only be unprotected for the same <paramref name="purpose"/> and <paramref name="scope"/>.
		/// </summary>
		/// <param name="purpose">Data Protection purpose, typically the Dataverse entity set name.</param>
		/// <param name="scope">Value the token is bound to within <paramref name="purpose"/>, for example the first-page query.</param>
		/// <param name="nextLink">Dataverse next link to protect.</param>
		/// <returns>An opaque, URL-safe token.</returns>
		string Protect(string purpose, string scope, string nextLink);

		/// <summary>
		/// Unprotects a token created by <see cref="Protect"/> for the same <paramref name="purpose"/> and <paramref name="scope"/>.
		/// </summary>
		/// <param name="purpose">Data Protection purpose the token must have been issued for.</param>
		/// <param name="scope">Value the token must be bound to.</param>
		/// <param name="token">Token to unprotect.</param>
		/// <param name="nextLink">The Dataverse next link when the token is valid.</param>
		/// <returns><see langword="false"/> when the token is malformed, changed, expired or was issued for another purpose or scope.</returns>
		bool TryUnprotect(string purpose, string scope, string token, [NotNullWhen(true)] out string? nextLink);
	}

	/// <summary>
	/// <see cref="IDataverseContinuationTokenProtector"/> based on ASP.NET Core Data Protection.
	/// </summary>
	/// <remarks>
	/// Tokens can be unprotected by every instance that shares the Data Protection key ring and application name. Configure both
	/// in the host when the application runs on more than one instance.
	/// </remarks>
	public sealed class DataverseContinuationTokenProtector : IDataverseContinuationTokenProtector
	{
		private readonly IDataProtectionProvider _dataProtectionProvider;
		private readonly TimeSpan _lifetime;

		/// <summary>
		/// Initializes a new instance of <see cref="DataverseContinuationTokenProtector"/>.
		/// </summary>
		/// <param name="dataProtectionProvider">Data Protection provider used to encrypt tokens.</param>
		/// <param name="options">Continuation token options.</param>
		public DataverseContinuationTokenProtector(IDataProtectionProvider dataProtectionProvider, IOptions<DataverseContinuationTokenOptions> options)
		{
			ArgumentNullException.ThrowIfNull(dataProtectionProvider);
			ArgumentNullException.ThrowIfNull(options);
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.Value.Lifetime, TimeSpan.Zero, nameof(options));

			_dataProtectionProvider = dataProtectionProvider;
			_lifetime = options.Value.Lifetime;
		}

		/// <inheritdoc />
		public string Protect(string purpose, string scope, string nextLink)
		{
			ArgumentException.ThrowIfNullOrEmpty(nextLink);

			return CreateProtector(purpose, scope).Protect(nextLink, _lifetime);
		}

		/// <inheritdoc />
		public bool TryUnprotect(string purpose, string scope, string token, [NotNullWhen(true)] out string? nextLink)
		{
			var protector = CreateProtector(purpose, scope);
			nextLink = null;

			if (string.IsNullOrEmpty(token))
			{
				return false;
			}

			try
			{
				nextLink = protector.Unprotect(token, out _);
				return true;
			}
			catch (Exception ex) when (ex is CryptographicException or FormatException)
			{
				return false;
			}
		}

		private ITimeLimitedDataProtector CreateProtector(string purpose, string scope)
		{
			ArgumentException.ThrowIfNullOrEmpty(purpose);
			ArgumentException.ThrowIfNullOrEmpty(scope);

			return _dataProtectionProvider.CreateProtector(purpose, scope).ToTimeLimitedDataProtector();
		}
	}
}
