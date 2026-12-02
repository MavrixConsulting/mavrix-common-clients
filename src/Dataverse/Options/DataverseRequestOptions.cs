namespace Mavrix.Common.Dataverse.Options
{
	/// <summary>
	/// Base options for Dataverse requests.
	/// </summary>
	public abstract record DataverseRequestOptions
	{
		/// <summary>
		/// Gets the Microsoft Entra object ID of the caller to impersonate.
		/// </summary>
		public Guid? CallerObjectId { get; init; }

		/// <summary>
		/// Gets additional request headers not represented by typed options.
		/// </summary>
		public IReadOnlyDictionary<string, string>? AdditionalHeaders { get; init; }

		internal KeyValuePair<string, string>[] ToHeaders(IEnumerable<KeyValuePair<string, string>>? typedHeaders = null)
		{
			var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			var additionalHeaders = AdditionalHeaders;
			if (additionalHeaders is not null)
			{
				foreach (var header in additionalHeaders)
				{
					ArgumentException.ThrowIfNullOrWhiteSpace(header.Key);
					ValidateHeaderName(header.Key);
					ValidateHeaderValue(header.Value, header.Key);
					if (ReservedHeaderNames.Contains(header.Key) || header.Key.StartsWith("Content-", StringComparison.OrdinalIgnoreCase))
					{
						throw new ArgumentException($"The '{header.Key}' header is controlled by the Dataverse client or belongs on the request content, so it cannot be set in AdditionalHeaders.");
					}

					if (headers.ContainsKey(header.Key))
					{
						throw new ArgumentException($"AdditionalHeaders contains multiple values for '{header.Key}'.");
					}

					headers.Add(header.Key, header.Value);
				}
			}

			if (CallerObjectId is Guid callerObjectId)
			{
				if (callerObjectId == Guid.Empty)
				{
					throw new ArgumentException("CallerObjectId cannot be an empty GUID.");
				}

				AddTypedHeader(headers, "CallerObjectId", callerObjectId.ToString());
			}

			if (typedHeaders is not null)
			{
				foreach (var header in typedHeaders)
				{
					AddTypedHeader(headers, header.Key, header.Value);
				}
			}

			return headers.Select(header => new KeyValuePair<string, string>(header.Key, header.Value)).ToArray();
		}

		private static readonly HashSet<string> ReservedHeaderNames = new(StringComparer.OrdinalIgnoreCase)
		{
			"Authorization",
			"Content-Type",
			"Content-Length",
			"Content-Encoding",
			"Content-Language",
			"Content-Location",
			"Content-MD5",
			"Content-Range",
			"If-Match",
			"If-None-Match",
			"Connection",
			"Expect",
			"Host",
			"OData-MaxVersion",
			"OData-Version",
			"Proxy-Authorization",
			"TE",
			"Trailer",
			"Transfer-Encoding",
			"Upgrade"
		};

		private static void AddTypedHeader(Dictionary<string, string> headers, string name, string value)
		{
			ValidateHeaderName(name);
			ValidateHeaderValue(value, name);
			if (name.Equals("Prefer", StringComparison.OrdinalIgnoreCase) && headers.TryGetValue(name, out var existing))
			{
				headers[name] = $"{existing}, {value}";
				return;
			}

			if (headers.ContainsKey(name))
			{
				throw new ArgumentException($"The '{name}' header cannot be set both as a typed option and in AdditionalHeaders.");
			}

			headers[name] = value;
		}

		private static void ValidateHeaderValue(string value, string name)
		{
			ArgumentNullException.ThrowIfNull(value);
			if (value.Contains('\r') || value.Contains('\n'))
			{
				throw new ArgumentException($"The '{name}' header value cannot contain line breaks.");
			}
		}

		private static void ValidateHeaderName(string name)
		{
			if (name.Any(character => !char.IsAsciiLetterOrDigit(character) && !"!#$%&'*+-.^_`|~".Contains(character)))
			{
				throw new ArgumentException($"The '{name}' header name contains invalid characters.");
			}
		}
	}
}
